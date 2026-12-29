// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Composition
open System.Threading

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Text
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.SignatureHelp

open Microsoft.VisualStudio.Shell

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.EditorServices
open FSharp.Compiler.Symbols
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text
open FSharp.Compiler.Text.Position
open FSharp.Compiler.Text.Range
open FSharp.Compiler.Tokenization
open CancellableTasks

type SignatureHelpParameterInfo =
    {
        ParameterName: string
        IsOptional: bool
        CanonicalTypeTextForSorting: string
        Documentation: ResizeArray<RoslynTaggedText>
        DisplayParts: ResizeArray<RoslynTaggedText>
    }

type SignatureHelpItem =
    {
        HasParamArrayArg: bool
        Documentation: ResizeArray<RoslynTaggedText>
        PrefixParts: RoslynTaggedText[]
        SeparatorParts: RoslynTaggedText[]
        SuffixParts: RoslynTaggedText[]
        Parameters: SignatureHelpParameterInfo[]
        MainDescription: ResizeArray<RoslynTaggedText>
    }

type CurrentSignatureHelpSessionKind =
    | FunctionApplication
    | MethodCall

type SignatureHelpData =
    {
        SignatureHelpItems: SignatureHelpItem[]
        ApplicableSpan: TextSpan
        ArgumentIndex: int
        ArgumentCount: int
        ArgumentName: string option
        SelectedItemIndex: int option
        CurrentSignatureHelpSessionKind: CurrentSignatureHelpSessionKind
    }

[<Shared>]
[<Export(typeof<IFSharpSignatureHelpProvider>)>]
type internal FSharpSignatureHelpProvider [<ImportingConstructor>] (serviceProvider: SVsServiceProvider, editorOptions: EditorOptions) =

    let documentationBuilder =
        XmlDocumentation.CreateDocumentationBuilder(serviceProvider.XMLMemberIndexService)

    static let oneColAfter (lp: LinePosition) = LinePosition(lp.Line, lp.Character + 1)

    static let oneColBefore (lp: LinePosition) =
        LinePosition(lp.Line, max 0 (lp.Character - 1))

    static let unconvertibleTypeNames =
        set [ "System.Boolean"; "System.Char"; "System.String" ]

    static let primitiveTypeNames =
        unconvertibleTypeNames
        + set
            [
                "System.SByte"
                "System.Byte"
                "System.Int16"
                "System.UInt16"
                "System.Int32"
                "System.UInt32"
                "System.Int64"
                "System.UInt64"
                "System.IntPtr"
                "System.UIntPtr"
                "System.Single"
                "System.Double"
                "System.Decimal"
            ]

    static let fsharpPrimitiveAbbreviations =
        [
            "bool", "System.Boolean"
            "char", "System.Char"
            "string", "System.String"
            "sbyte", "System.SByte"
            "int8", "System.SByte"
            "byte", "System.Byte"
            "uint8", "System.Byte"
            "int16", "System.Int16"
            "uint16", "System.UInt16"
            "int", "System.Int32"
            "int32", "System.Int32"
            "uint", "System.UInt32"
            "uint32", "System.UInt32"
            "int64", "System.Int64"
            "uint64", "System.UInt64"
            "nativeint", "System.IntPtr"
            "unativeint", "System.UIntPtr"
            "float32", "System.Single"
            "single", "System.Single"
            "float", "System.Double"
            "double", "System.Double"
            "decimal", "System.Decimal"
        ]
        |> List.map (fun (abbrev, name) -> $"Microsoft.FSharp.Core.{abbrev}", name)
        |> Map.ofList

    static let fsharpArraySuffix = " Microsoft.FSharp.Core.array"

    /// "System.Boolean" for "Microsoft.FSharp.Core.bool Microsoft.FSharp.Core.array".
    static let paramArrayElementTypeName (arrayTypeName: string) =
        if arrayTypeName.EndsWith(fsharpArraySuffix, StringComparison.Ordinal) then
            let elementTypeName =
                arrayTypeName.Substring(0, arrayTypeName.Length - fsharpArraySuffix.Length)

            fsharpPrimitiveAbbreviations
            |> Map.tryFind elementTypeName
            |> Option.defaultValue elementTypeName
            |> ValueSome
        else
            ValueNone

    static let typeFullName (ty: FSharpType) =
        let ty = ty.StripAbbreviations()

        if ty.HasTypeDefinition then
            ty.TypeDefinition.TryFullName
        else
            None

    /// False only when the argument is a primitive that no conversion turns into the primitive parameter type.
    static let argumentTypeMayFit (argTypeName: string) (paramTypeName: string) =
        argTypeName = paramTypeName
        || not (
            primitiveTypeNames.Contains argTypeName
            && primitiveTypeNames.Contains paramTypeName
        )
        || not (
            unconvertibleTypeNames.Contains argTypeName
            || unconvertibleTypeNames.Contains paramTypeName
        )

    let mutable possibleCurrentSignatureHelpSessionKind = None

    static member internal ProvideMethodsAsyncAux
        (
            caretLinePos: LinePosition,
            caretLineColumn: int,
            paramLocations: ParameterLocations,
            checkFileResults: FSharpCheckFileResults,
            documentationBuilder: IDocumentationBuilder,
            sourceText: SourceText,
            caretPosition: int,
            triggerIsTypedChar: char option,
            editorOptions: EditorOptions
        ) =
        asyncMaybe {
            let textLines = sourceText.Lines
            let names = paramLocations.LongId
            let lidEnd = paramLocations.LongIdEndLocation

            let methodGroup =
                checkFileResults.GetMethods(lidEnd.Line, lidEnd.Column, "", Some names)

            let methods = methodGroup.Methods

            do! Option.guard (methods.Length > 0 && not (methodGroup.MethodName.EndsWith("> )")))

            let isStaticArgTip =
                let parenLine, parenCol = Position.toZ paramLocations.OpenParenLocation
                assert (parenLine < textLines.Count)
                let parenLineText = sourceText.GetSubText(textLines.[parenLine].Span)
                parenCol < parenLineText.Length && parenLineText.[parenCol] = '<'

            let parametersOf (m: MethodGroupItem) =
                if isStaticArgTip then m.StaticParameters else m.Parameters

            let filteredMethods =
                [|
                    for m in methods do
                        if
                            (isStaticArgTip && m.StaticParameters.Length > 0)
                            || (not isStaticArgTip && m.HasParameters)
                        then // need to distinguish TP<...>(...)  angle brackets tip from parens tip
                            m
                |]

            do! Option.guard (filteredMethods.Length > 0)

            let posToLinePosition pos =
                let (l, c) = Position.toZ pos
                let result = LinePosition(l, c)

                let lastPosInDocument =
                    textLines.GetLinePosition(textLines.[textLines.Count - 1].End)

                if lastPosInDocument.CompareTo(result) > 0 then
                    result
                else
                    lastPosInDocument

            let startPos = paramLocations.LongIdStartLocation |> posToLinePosition

            let endPos =
                let last =
                    paramLocations.TupleEndLocations.[paramLocations.TupleEndLocations.Length - 1]
                    |> posToLinePosition

                (if paramLocations.IsThereACloseParen then
                     oneColBefore last
                 else
                     last)

            assert (startPos.CompareTo(endPos) <= 0)

            let applicableSpan = textLines.GetTextSpan(LinePositionSpan(startPos, endPos))

            let startOfArgs =
                paramLocations.OpenParenLocation |> posToLinePosition |> oneColAfter

            let tupleEnds =
                [|
                    startOfArgs
                    for i in 0 .. paramLocations.TupleEndLocations.Length - 2 do
                        paramLocations.TupleEndLocations.[i] |> posToLinePosition
                    endPos
                |]

            // If we are pressing "(" or "<" or ",", then only pop up the info if this is one of the actual, real detected positions in the detected promptable call
            //
            // For example the last "(" in
            //    List.map (fun a -> (
            // should not result in a prompt.
            //
            // Likewise the last "," in
            //    Console.WriteLine( [(1,
            // should not result in a prompt, whereas this one will:
            //    Console.WriteLine( [(1,2)],
            match triggerIsTypedChar with
            | Some('<' | '(' | ',') when not (tupleEnds |> Array.exists (fun lp -> lp.Character = caretLineColumn)) -> return! None // comma or paren at wrong location = remove help display
            | _ ->

                // Compute the argument index by working out where the caret is between the various commas.
                let argumentIndex =
                    let computedTextSpans =
                        tupleEnds
                        |> Array.pairwise
                        |> Array.map (fun (lp1, lp2) -> textLines.GetTextSpan(LinePositionSpan(lp1, lp2)))

                    match (computedTextSpans |> Array.tryFindIndex (fun t -> t.Contains(caretPosition))) with
                    | None ->
                        // Because 'TextSpan.Contains' only succeeds if 'TextSpan.Start <= caretPosition < TextSpan.End' is true,
                        // we need to check if the caret is at the very last position in the TextSpan.
                        //
                        // We default to 0, which is the first argument, if the caret position was nowhere to be found.
                        if computedTextSpans.[computedTextSpans.Length - 1].End = caretPosition then
                            computedTextSpans.Length - 1
                        else
                            0
                    | Some n -> n

                let argumentCount =
                    match paramLocations.TupleEndLocations.Length with
                    | 1 when caretLinePos.Character = startOfArgs.Character -> 0 // count "WriteLine(" as zero arguments
                    | n -> n

                // Compute the current argument name if it is named.
                let namedArgumentName =
                    if argumentIndex < paramLocations.NamedParamNames.Length then
                        paramLocations.NamedParamNames.[argumentIndex]
                    else
                        None

                let selectedItemIndex =
                    let namedArgs = paramLocations.NamedParamNames |> Array.choose id
                    let isNamed name = Array.contains name namedArgs

                    // "WriteLine(|42)" displays zero arguments but still passes one.
                    let suppliedArgCount = max argumentCount paramLocations.ArgumentLocations.Length

                    let positionalArgCount =
                        paramLocations.NamedParamNames
                        |> Array.tryFindIndex Option.isSome
                        |> Option.defaultValue suppliedArgCount

                    let acceptsArgumentShape (m: MethodGroupItem) =
                        let parameters = parametersOf m
                        let paramNames = parameters |> Array.map _.ParameterName

                        let paramArrayIndex =
                            match Array.tryLast paramNames with
                            | Some last when m.HasParamArrayArg && not (isNamed last) -> parameters.Length - 1
                            | _ -> -1

                        if
                            (paramArrayIndex >= 0 || suppliedArgCount <= parameters.Length)
                            && namedArgs
                               |> Array.forall (fun name ->
                                   match Array.tryFindIndex ((=) name) paramNames with
                                   | Some i -> i >= positionalArgCount
                                   | None -> false)
                        then
                            ValueSome(struct (parameters, paramArrayIndex))
                        else
                            ValueNone

                    let candidates =
                        methods
                        |> Array.indexed
                        |> Array.choose (fun (i, m) ->
                            match acceptsArgumentShape m with
                            | ValueSome shape -> Some(i, shape)
                            | ValueNone -> None)

                    match candidates with
                    | [||] -> None
                    | [| i, _ |] -> Some i
                    | _ ->
                        let positionalArgTypeNames =
                            paramLocations.ArgumentLocations
                            |> Array.filter (fun a -> not a.IsNamedArgument)
                            |> Array.map (fun a -> checkFileResults.TryGetCapturedType a.ArgumentRange |> Option.bind typeFullName)

                        let score (struct (parameters: MethodGroupItemParameter[], paramArrayIndex)) =
                            let isRequired i (p: MethodGroupItemParameter) =
                                not p.IsOptional && i <> paramArrayIndex

                            let paramTypeNameAt i =
                                if paramArrayIndex >= 0 && i >= paramArrayIndex then
                                    paramArrayElementTypeName parameters[paramArrayIndex].CanonicalTypeTextForSorting
                                elif i < parameters.Length then
                                    ValueSome parameters[i].CanonicalTypeTextForSorting
                                else
                                    ValueNone

                            let knownArgParamTypeNames =
                                positionalArgTypeNames
                                |> Array.indexed
                                |> Array.choose (fun (i, argTypeName) ->
                                    match argTypeName, paramTypeNameAt i with
                                    | Some argTypeName, ValueSome paramTypeName -> Some(argTypeName, paramTypeName)
                                    | _ -> None)

                            let argTypesFit =
                                knownArgParamTypeNames
                                |> Array.forall (fun (argTypeName, paramTypeName) -> argumentTypeMayFit argTypeName paramTypeName)

                            let requiredParamsCovered =
                                parameters
                                |> Array.indexed
                                |> Array.forall (fun (i, p) -> not (isRequired i p) || i < positionalArgCount || isNamed p.ParameterName)

                            let positionalArgsFillRequiredOnly =
                                positionalArgCount
                                <= (parameters
                                    |> Array.indexed
                                    |> Array.sumBy (fun (i, p) -> if isRequired i p then 1 else 0))

                            let exactTypeMatches =
                                knownArgParamTypeNames |> Array.sumBy (fun (a, p) -> if a = p then 1 else 0)

                            struct (argTypesFit, requiredParamsCovered, positionalArgsFillRequiredOnly, exactTypeMatches)

                        candidates |> Array.maxBy (snd >> score) |> fst |> Some

                let results =
                    [|
                        for method in methods do
                            let mainDescription = ResizeArray()
                            let documentation = ResizeArray()

                            XmlDocumentation.BuildMethodOverloadTipText(
                                documentationBuilder,
                                RoslynHelpers.CollectTaggedText mainDescription,
                                RoslynHelpers.CollectTaggedText documentation,
                                method.Description,
                                false,
                                editorOptions.QuickInfo.ShowRemarks
                            )

                            let parameters =
                                [|
                                    for p in parametersOf method do
                                        let doc = ResizeArray()
                                        let parts = ResizeArray()

                                        XmlDocumentation.BuildMethodParamText(
                                            documentationBuilder,
                                            RoslynHelpers.CollectTaggedText doc,
                                            method.XmlDoc,
                                            p.ParameterName,
                                            editorOptions.QuickInfo.ShowRemarks
                                        )

                                        p.Display.Parts |> Seq.iter (RoslynHelpers.CollectTaggedText parts)

                                        {
                                            ParameterName = p.ParameterName
                                            IsOptional = p.IsOptional
                                            CanonicalTypeTextForSorting = p.CanonicalTypeTextForSorting
                                            Documentation = doc
                                            DisplayParts = parts
                                        }
                                |]

                            let prefixParts =
                                [|
                                    RoslynTaggedText(TextTags.Method, methodGroup.MethodName)
                                    RoslynTaggedText(TextTags.Punctuation, (if isStaticArgTip then "<" else "("))
                                |]

                            let separatorParts =
                                [|
                                    RoslynTaggedText(TextTags.Punctuation, ",")
                                    RoslynTaggedText(TextTags.Space, " ")
                                |]

                            let suffixParts =
                                [|
                                    RoslynTaggedText(TextTags.Punctuation, (if isStaticArgTip then ">" else ")"))
                                |]

                            {
                                HasParamArrayArg = method.HasParamArrayArg
                                Documentation = documentation
                                PrefixParts = prefixParts
                                SeparatorParts = separatorParts
                                SuffixParts = suffixParts
                                Parameters = parameters
                                MainDescription = mainDescription
                            }
                    |]

                let data =
                    {
                        SignatureHelpItems = results
                        ApplicableSpan = applicableSpan
                        ArgumentIndex = argumentIndex
                        ArgumentCount = argumentCount
                        ArgumentName = namedArgumentName
                        SelectedItemIndex = selectedItemIndex
                        CurrentSignatureHelpSessionKind = MethodCall
                    }

                return! Some data
        }

    static member internal ProvideParametersAsyncAux
        (
            parseResults: FSharpParseFileResults,
            checkFileResults: FSharpCheckFileResults,
            documentId: DocumentId,
            defines: string list,
            langVersion: string option,
            documentationBuilder: IDocumentationBuilder,
            sourceText: SourceText,
            caretPosition: int,
            adjustedColumnInSource: int,
            filePath: string,
            editorOptions: EditorOptions
        ) =
        asyncMaybe {
            let textLine = sourceText.Lines.GetLineFromPosition(adjustedColumnInSource)
            let textLinePos = sourceText.Lines.GetLinePosition(adjustedColumnInSource)
            let textLineText = textLine.ToString()
            let pos = mkPos (Line.fromZ textLinePos.Line) textLinePos.Character
            let textLinePos = sourceText.Lines.GetLinePosition(adjustedColumnInSource)
            let fcsTextLineNumber = Line.fromZ textLinePos.Line

            let! possibleApplicableSymbolEndColumn =
                maybe {
                    if parseResults.IsPosContainedInApplication pos then
                        let! funcRange = parseResults.TryRangeOfFunctionOrMethodBeingApplied pos
                        let! funcSpan = RoslynHelpers.TryFSharpRangeToTextSpan(sourceText, funcRange)
                        return funcSpan.End
                    else
                        return adjustedColumnInSource
                }

            let! ct = Async.CancellationToken |> liftAsync

            let! lexerSymbol =
                Tokenizer.getSymbolAtPosition (
                    documentId,
                    sourceText,
                    possibleApplicableSymbolEndColumn,
                    filePath,
                    defines,
                    SymbolLookupKind.Greedy,
                    false,
                    false,
                    langVersion,
                    ct
                )

            let! symbolUse =
                checkFileResults.GetSymbolUseAtLocation(
                    fcsTextLineNumber,
                    lexerSymbol.Ident.idRange.EndColumn,
                    textLineText,
                    lexerSymbol.FullIsland
                )

            let isValid (mfv: FSharpMemberOrFunctionOrValue) =
                not (PrettyNaming.IsOperatorDisplayName mfv.DisplayName)
                && not mfv.IsProperty
                && mfv.CurriedParameterGroups.Count > 0

            match symbolUse.Symbol with
            | :? FSharpMemberOrFunctionOrValue as mfv when isValid mfv ->
                let tooltip =
                    checkFileResults.GetToolTip(
                        fcsTextLineNumber,
                        lexerSymbol.Ident.idRange.EndColumn,
                        textLineText,
                        lexerSymbol.FullIsland,
                        FSharpTokenTag.IDENT
                    )

                match tooltip with
                | ToolTipText []
                | ToolTipText [ ToolTipElement.None ] -> return! None
                | _ ->
                    let possiblePipelineIdent =
                        parseResults.TryIdentOfPipelineContainingPosAndNumArgsApplied symbolUse.Range.Start

                    let numArgsAlreadyAppliedViaPipeline =
                        match possiblePipelineIdent with
                        | None -> 0
                        | Some(_, numArgsApplied) -> numArgsApplied

                    let definedArgs = mfv.CurriedParameterGroups |> Array.ofSeq

                    let numDefinedArgs = definedArgs.Length

                    let curriedArgsInSource =
                        parseResults.GetAllArgumentsForFunctionApplicationAtPosition symbolUse.Range.Start
                        |> Option.defaultValue []
                        |> Array.ofList

                    do! Option.guard (numDefinedArgs >= curriedArgsInSource.Length)

                    (*
                       Calculate the argument index for fun and profit! It's a doozy...

                       Firstly, we need to use the caret position unlike before.

                       If the caret position is exactly in range of an existing argument, pick its index.

                       The rest answers the question of, "what is the NEXT index to show?", because
                       when you're not cycling through parameters with the caret, you're typing,
                       and you want to know what the next argument should be.

                       A possibility is you've deleted a parameter and want to enter a new one that
                       corresponds to the argument you're "at". We need to find the correct next index.
                       This could also correspond to an existing argument application. Buuuuuut that's okay.
                       If you want the "used to be 3rd arg, but is now 2nd arg" to remain, when you cycle
                       past the "now 2nd arg", it will calculate the 3rd arg as the next argument.

                       If none of that applies, then we apply the magic of arithmetic
                       to find the next index if we're not at the max defined args for the application.
                       Otherwise, we're outa here!
                   *)
                    let! argumentIndex =
                        let caretTextLinePos = sourceText.Lines.GetLinePosition(caretPosition)
                        let caretPos = mkPos (Line.fromZ caretTextLinePos.Line) caretTextLinePos.Character

                        let possibleExactIndex =
                            curriedArgsInSource
                            |> Array.tryFindIndex (fun argRange -> rangeContainsPos argRange caretPos)

                        match possibleExactIndex with
                        | Some index -> Some index
                        | None ->
                            let possibleNextIndex =
                                curriedArgsInSource
                                |> Array.tryFindIndex (fun argRange -> Position.posGeq argRange.Start caretPos)

                            match possibleNextIndex with
                            | Some index -> Some index
                            | None ->
                                if numDefinedArgs - numArgsAlreadyAppliedViaPipeline > curriedArgsInSource.Length then
                                    Some(numDefinedArgs - (numDefinedArgs - curriedArgsInSource.Length))
                                else
                                    None

                    let mainDescription, documentation, typeParameterMap, usage, exceptions =
                        ResizeArray(), ResizeArray(), ResizeArray(), ResizeArray(), ResizeArray()

                    XmlDocumentation.BuildDataTipText(
                        documentationBuilder,
                        mainDescription.Add,
                        documentation.Add,
                        typeParameterMap.Add,
                        usage.Add,
                        exceptions.Add,
                        tooltip,
                        editorOptions.QuickInfo.ShowRemarks
                    )

                    let fsharpDocs =
                        RoslynHelpers.joinWithLineBreaks [ documentation; typeParameterMap; usage; exceptions ]

                    let docs = ResizeArray()
                    fsharpDocs |> Seq.iter (RoslynHelpers.CollectTaggedText docs)

                    let parts = ResizeArray()
                    mainDescription |> Seq.iter (RoslynHelpers.CollectTaggedText parts)

                    let displayArgs = ResizeArray()

                    // Offset by 1 here until we support reverse indexes in this codebase
                    definedArgs.[.. definedArgs.Length - 1 - numArgsAlreadyAppliedViaPipeline]
                    |> Array.iteri (fun index argument ->
                        let tt = ResizeArray()

                        if argument.Count = 1 then
                            let argument = argument.[0]
                            let typeText = argument.Type.FormatRichText symbolUse.DisplayContext
                            typeText.Parts |> Seq.iter (RoslynHelpers.CollectTaggedText tt)

                            let name =
                                let displayName = argument.DisplayName

                                if String.IsNullOrWhiteSpace displayName then
                                    "arg" + string index
                                else
                                    displayName

                            let display =
                                [|
                                    RoslynTaggedText(TextTags.Local, name)
                                    RoslynTaggedText(TextTags.Punctuation, ":")
                                    RoslynTaggedText(TextTags.Space, " ")
                                |]
                                |> ResizeArray

                            if argument.Type.IsFunctionType then
                                display.Add(RoslynTaggedText(TextTags.Punctuation, "("))

                            display.AddRange(tt)

                            if argument.Type.IsFunctionType then
                                display.Add(RoslynTaggedText(TextTags.Punctuation, ")"))

                            let info =
                                {
                                    ParameterName = name
                                    IsOptional = false
                                    CanonicalTypeTextForSorting = name
                                    Documentation = ResizeArray()
                                    DisplayParts = display
                                }

                            displayArgs.Add(info)
                        else
                            let display = ResizeArray()
                            display.Add(RoslynTaggedText(TextTags.Punctuation, "("))

                            let separatorParts =
                                [|
                                    RoslynTaggedText(TextTags.Space, " ")
                                    RoslynTaggedText(TextTags.Operator, "*")
                                    RoslynTaggedText(TextTags.Space, " ")
                                |]

                            let mutable first = true

                            argument
                            |> Seq.iteri (fun index arg ->
                                if first then
                                    first <- false
                                else
                                    display.AddRange(separatorParts)

                                let tt = ResizeArray()

                                let typeText = arg.Type.FormatRichText symbolUse.DisplayContext
                                typeText.Parts |> Seq.iter (RoslynHelpers.CollectTaggedText tt)

                                let name =
                                    if String.IsNullOrWhiteSpace(arg.DisplayName) then
                                        "arg" + string index
                                    else
                                        arg.DisplayName

                                let namePart =
                                    [|
                                        RoslynTaggedText(TextTags.Local, name)
                                        RoslynTaggedText(TextTags.Punctuation, ":")
                                        RoslynTaggedText(TextTags.Space, " ")
                                    |]

                                display.AddRange(namePart)

                                if arg.Type.IsFunctionType then
                                    display.Add(RoslynTaggedText(TextTags.Punctuation, "("))

                                display.AddRange(tt)

                                if arg.Type.IsFunctionType then
                                    display.Add(RoslynTaggedText(TextTags.Punctuation, ")")))

                            display.Add(RoslynTaggedText(TextTags.Punctuation, ")"))

                            let info =
                                {
                                    ParameterName = "" // No name here, since it's a tuple of arguments has no name in the F# symbol info
                                    IsOptional = false
                                    CanonicalTypeTextForSorting = ""
                                    Documentation = ResizeArray()
                                    DisplayParts = display
                                }

                            displayArgs.Add(info))

                    do! Option.guard (displayArgs.Count > 0)

                    let prefixParts =
                        [|
                            if mfv.IsMember then
                                RoslynTaggedText(TextTags.Keyword, "member")
                            else
                                RoslynTaggedText(TextTags.Keyword, "val")
                            RoslynTaggedText(TextTags.Space, " ")
                            RoslynTaggedText(TextTags.Method, mfv.DisplayName)
                            RoslynTaggedText(TextTags.Punctuation, ":")
                            RoslynTaggedText(TextTags.Space, " ")
                        |]

                    let separatorParts =
                        [|
                            RoslynTaggedText(TextTags.Space, " ")
                            RoslynTaggedText(TextTags.Operator, "->")
                            RoslynTaggedText(TextTags.Space, " ")
                        |]

                    let sigHelpItem =
                        {
                            HasParamArrayArg = false
                            Documentation = docs
                            PrefixParts = prefixParts
                            SeparatorParts = separatorParts
                            SuffixParts = [||]
                            Parameters = displayArgs.ToArray()
                            MainDescription = ResizeArray()
                        }

                    let! symbolSpan = RoslynHelpers.TryFSharpRangeToTextSpan(sourceText, symbolUse.Range)

                    let data =
                        {
                            SignatureHelpItems = [| sigHelpItem |]
                            ApplicableSpan = TextSpan(symbolSpan.End, caretPosition - symbolSpan.End)
                            ArgumentIndex = argumentIndex
                            ArgumentCount = displayArgs.Count
                            ArgumentName = None
                            SelectedItemIndex = None
                            CurrentSignatureHelpSessionKind = FunctionApplication
                        }

                    return! Some data
            | _ -> return! None
        }

    static member ProvideSignatureHelp
        (
            document: Document,
            defines: string list,
            langVersion: string option,
            documentationBuilder: IDocumentationBuilder,
            caretPosition: int,
            triggerTypedChar: char option,
            possibleCurrentSignatureHelpSessionKind: CurrentSignatureHelpSessionKind option,
            editorOptions: EditorOptions
        ) =
        asyncMaybe {

            let! parseResults, checkFileResults =
                document.GetFSharpParseAndCheckResultsAsync("ProvideSignatureHelp")
                |> CancellableTask.start CancellationToken.None
                |> Async.AwaitTask
                |> liftAsync

            let! sourceText = document.GetTextAsync() |> liftTaskAsync

            let textLines = sourceText.Lines
            let caretLinePos = textLines.GetLinePosition(caretPosition)
            let caretLineColumn = caretLinePos.Character

            let adjustedColumnInSource =
                let rec loop pos =
                    if pos = 0 then
                        pos
                    else
                        let nextPos = pos - 1

                        if not (Char.IsWhiteSpace sourceText[nextPos]) then
                            pos
                        else
                            loop nextPos

                loop (caretPosition - 1)

            let adjustedColumnChar = sourceText.[adjustedColumnInSource]

            match triggerTypedChar, possibleCurrentSignatureHelpSessionKind with
            // Generally ' ' indicates a function application, but it's also used commonly after a comma in a method call.
            // This means that the adjusted position relative to the caret could be a ',' or a '(' or '<',
            // which would mean we're already inside of a method call - not a function argument. So we bail if that's the case.
            | Some ' ', _ when
                adjustedColumnChar <> ','
                && adjustedColumnChar <> '('
                && adjustedColumnChar <> '<'
                ->
                return!
                    FSharpSignatureHelpProvider.ProvideParametersAsyncAux(
                        parseResults,
                        checkFileResults,
                        document.Id,
                        defines,
                        langVersion,
                        documentationBuilder,
                        sourceText,
                        caretPosition,
                        adjustedColumnInSource,
                        document.FilePath,
                        editorOptions
                    )
            | _, Some FunctionApplication when
                adjustedColumnChar <> ','
                && adjustedColumnChar <> '('
                && adjustedColumnChar <> '<'
                ->
                return!
                    FSharpSignatureHelpProvider.ProvideParametersAsyncAux(
                        parseResults,
                        checkFileResults,
                        document.Id,
                        defines,
                        langVersion,
                        documentationBuilder,
                        sourceText,
                        caretPosition,
                        adjustedColumnInSource,
                        document.FilePath,
                        editorOptions
                    )
            | _ ->
                let! paramInfoLocations = parseResults.FindParameterLocations(Position.fromZ caretLinePos.Line caretLineColumn)

                return!
                    FSharpSignatureHelpProvider.ProvideMethodsAsyncAux(
                        caretLinePos,
                        caretLineColumn,
                        paramInfoLocations,
                        checkFileResults,
                        documentationBuilder,
                        sourceText,
                        caretPosition,
                        triggerTypedChar,
                        editorOptions
                    )
        }

    interface IFSharpSignatureHelpProvider with
        member _.IsTriggerCharacter(c) =
            c = '(' || c = '<' || c = ',' || c = ' '

        member _.IsRetriggerCharacter(c) = c = ')' || c = '>' || c = '='

        member _.GetItemsAsync(document, position, triggerInfo, cancellationToken) =
            asyncMaybe {
                let defines, langVersion = document.GetFsharpParsingOptions()

                let triggerTypedChar =
                    if
                        triggerInfo.TriggerCharacter.HasValue
                        && triggerInfo.TriggerReason = FSharpSignatureHelpTriggerReason.TypeCharCommand
                    then
                        Some triggerInfo.TriggerCharacter.Value
                    else
                        None

                let doWork () =
                    async {
                        let! signatureHelpDataOpt =
                            FSharpSignatureHelpProvider.ProvideSignatureHelp(
                                document,
                                defines,
                                Some langVersion,
                                documentationBuilder,
                                position,
                                triggerTypedChar,
                                possibleCurrentSignatureHelpSessionKind,
                                editorOptions
                            )

                        match signatureHelpDataOpt with
                        | None ->
                            possibleCurrentSignatureHelpSessionKind <- None
                            return None
                        | Some signatureHelpData ->
                            let items =
                                signatureHelpData.SignatureHelpItems
                                |> Array.map (fun item ->
                                    let parameters =
                                        item.Parameters
                                        |> Array.map (fun paramInfo ->
                                            FSharpSignatureHelpParameter(
                                                paramInfo.ParameterName,
                                                paramInfo.IsOptional,
                                                documentationFactory = (fun _ -> paramInfo.Documentation :> seq<_>),
                                                displayParts = paramInfo.DisplayParts
                                            ))

                                    FSharpSignatureHelpItem(
                                        isVariadic = item.HasParamArrayArg,
                                        documentationFactory = (fun _ -> item.Documentation :> seq<_>),
                                        prefixParts = item.PrefixParts,
                                        separatorParts = item.SeparatorParts,
                                        suffixParts = item.SuffixParts,
                                        parameters = parameters,
                                        descriptionParts = item.MainDescription
                                    ))

                            match signatureHelpData.CurrentSignatureHelpSessionKind with
                            | MethodCall -> possibleCurrentSignatureHelpSessionKind <- Some MethodCall
                            | FunctionApplication -> possibleCurrentSignatureHelpSessionKind <- Some FunctionApplication

                            return
                                FSharpSignatureHelpItems(
                                    items,
                                    signatureHelpData.ApplicableSpan,
                                    signatureHelpData.ArgumentIndex,
                                    signatureHelpData.ArgumentCount,
                                    Option.toObj signatureHelpData.ArgumentName,
                                    selectedItem = Option.toNullable signatureHelpData.SelectedItemIndex
                                )
                                |> Some
                    }

                return! doWork ()
            }
            |> Async.map Option.toObj
            |> RoslynHelpers.StartAsyncAsTask cancellationToken
