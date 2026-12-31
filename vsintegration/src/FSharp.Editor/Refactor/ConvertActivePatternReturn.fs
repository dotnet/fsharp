// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Composition

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CodeActions
open Microsoft.CodeAnalysis.CodeRefactorings
open Microsoft.CodeAnalysis.Text

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Features
open FSharp.Compiler.Symbols
open FSharp.Compiler.Syntax
open FSharp.Compiler.SyntaxTrivia
open FSharp.Compiler.Text

open CancellableTasks

[<RequireQualifiedAccess>]
module private ActivePatternReturnConversion =

    [<RequireQualifiedAccess; NoComparison; NoEquality>]
    type Annotation =
        | Absent
        | Head of Ident
        | Unsupported

    [<NoComparison; NoEquality>]
    type Target =
        {
            Name: Ident
            IsStruct: bool
            Cases: Ident list
            Raises: Ident list
            Annotation: Annotation
            StructAttribute: struct (SynAttributeList * SynAttribute) voption
            Keyword: SynLeadingKeyword
            IsModuleLevel: bool
        }

    let private spanOf (sourceText: SourceText) (m: range) =
        RoslynHelpers.FSharpRangeToTextSpan(sourceText, m)

    let private entityFullNameOf (symbol: FSharpSymbol) =
        match symbol with
        | :? FSharpUnionCase as case -> case.DeclaringEntity.TryFullName
        | :? FSharpMemberOrFunctionOrValue as value -> value.DeclaringEntity |> Option.bind _.TryFullName
        | :? FSharpEntity as entity when entity.IsFSharpAbbreviation && entity.AbbreviatedType.HasTypeDefinition ->
            entity.AbbreviatedType.TypeDefinition.TryFullName
        | :? FSharpEntity as entity -> entity.TryFullName
        | _ -> None

    let isOfFSharpCoreEntity
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (entityFullName: string)
        (longIdent: Ident list)
        =
        match List.tryLast longIdent with
        | None -> false
        | Some ident ->
            let line = sourceText.Lines[Line.toZ ident.idRange.EndLine].ToString()
            let names = longIdent |> List.map _.idText

            match checkResults.GetSymbolUseAtLocation(ident.idRange.EndLine, ident.idRange.EndColumn, line, names) with
            | None -> false
            | Some symbolUse ->
                match entityFullNameOf symbolUse.Symbol with
                | Some name ->
                    (String.Equals(name, entityFullName, StringComparison.Ordinal)
                     // The checker records the module for the type in `Option<int>`.
                     || String.Equals(entityFullName, "Microsoft.FSharp.Core.FSharpOption`1", StringComparison.Ordinal)
                        && String.Equals(name, "Microsoft.FSharp.Core.OptionModule", StringComparison.Ordinal))
                    && String.Equals(symbolUse.Symbol.Assembly.SimpleName, "FSharp.Core", StringComparison.Ordinal)
                | None -> false

    let private optionTypeNameOf (isStruct: bool) =
        if isStruct then
            "Microsoft.FSharp.Core.FSharpValueOption`1"
        else
            "Microsoft.FSharp.Core.FSharpOption`1"

    let existingNamesAreFSharpCore (isFSharpCore: string -> Ident list -> bool) (target: Target) =
        let optionType = optionTypeNameOf target.IsStruct

        target.Cases |> List.forall (fun case -> isFSharpCore optionType [ case ])
        && target.Raises
           |> List.forall (fun raise ->
               isFSharpCore "Microsoft.FSharp.Core.Operators" [ raise ]
               || isFSharpCore "Microsoft.FSharp.Core.ExtraTopLevelOperators" [ raise ])
        && (match target.Annotation with
            | Annotation.Head head -> isFSharpCore optionType [ head ]
            | Annotation.Absent
            | Annotation.Unsupported -> true)

    let withoutNonFSharpCoreStructAttribute (isFSharpCore: string -> Ident list -> bool) (target: Target) =
        { target with
            StructAttribute =
                target.StructAttribute
                |> ValueOption.filter (fun struct (_, attribute) ->
                    isFSharpCore "Microsoft.FSharp.Core.StructAttribute" attribute.TypeName.LongIdent)
        }

    let private structnessOfName (name: string) =
        match name with
        | "Some"
        | "None"
        | "option"
        | "Option" -> ValueSome false
        | "ValueSome"
        | "ValueNone"
        | "voption"
        | "ValueOption" -> ValueSome true
        | _ -> ValueNone

    let private toggleValuePrefix (isStruct: bool) (name: string) =
        let prefix = if Char.IsLower name[0] then "v" else "Value"

        if isStruct then
            name.Substring prefix.Length
        else
            prefix + name

    let writtenNamesAreFSharpCore (checkResults: FSharpCheckFileResults) (target: Target) =
        let fsharpCore =
            checkResults.ProjectContext.GetReferencedAssemblies()
            |> List.tryFind (fun assembly -> String.Equals(assembly.SimpleName, "FSharp.Core", StringComparison.Ordinal))

        let tryEntity (name: string) =
            fsharpCore
            |> Option.bind (fun assembly -> assembly.Contents.FindEntityByPath [ "Microsoft"; "FSharp"; "Core"; name ])

        let resolvesAt (m: range) (symbol: FSharpSymbol) =
            checkResults.IsRelativeNameResolvableFromSymbol(m.Start, [], symbol)

        let writtenOptionType =
            if target.IsStruct then
                "FSharpOption`1"
            else
                "FSharpValueOption`1"

        let casesResolve =
            match tryEntity writtenOptionType with
            | Some optionType ->
                target.Cases
                |> List.forall (fun case ->
                    let name = toggleValuePrefix target.IsStruct case.idText

                    optionType.UnionCases
                    |> Seq.exists (fun unionCase ->
                        String.Equals(unionCase.Name, name, StringComparison.Ordinal)
                        && resolvesAt case.idRange unionCase))
            | None -> false

        let attributeResolves =
            target.IsStruct
            || not target.IsModuleLevel
            || (match tryEntity "StructAttribute" with
                | Some attribute -> resolvesAt target.Keyword.Range attribute
                | None -> false)

        casesResolve && attributeResolves

    /// Whether the pattern may be taken as a function in any project that sees it: a match site uses its case, not the function.
    let mayBeUsedAsFunction (document: Document) (checkResults: FSharpCheckFileResults) (target: Target) =
        cancellableTask {
            let m = target.Name.idRange

            let isDefinition (symbolUse: FSharpSymbolUse) =
                symbolUse.IsFromDefinition
                && (symbolUse.Symbol :? FSharpMemberOrFunctionOrValue)
                && (Range.rangeContainsRange symbolUse.Range m
                    || Range.rangeContainsRange m symbolUse.Range)

            match checkResults.GetAllUsesOfAllSymbolsInFile() |> Seq.tryFindV isDefinition with
            | ValueNone -> return false
            | ValueSome definition ->
                let! cancellationToken = CancellableTask.getCancellationToken ()
                let solution = document.Project.Solution

                let projects =
                    [
                        yield document.Project

                        yield!
                            solution.GetProjectDependencyGraph().GetProjectsThatTransitivelyDependOnThisProject document.Project.Id
                            |> Seq.map solution.GetProject
                    ]

                // C# can call a function compiled under another name, and the F# checker does not see those calls.
                let isRenamedInCompiledCode =
                    match definition.Symbol with
                    | :? FSharpMemberOrFunctionOrValue as value ->
                        not (String.Equals(value.CompiledName, value.LogicalName, StringComparison.Ordinal))
                    | _ -> false

                if
                    isRenamedInCompiledCode
                    && projects |> List.exists (fun project -> not project.IsFSharp)
                then
                    return true
                else
                    // The reference index lists no use of a pattern as a function, so the files that write its case are
                    // checked: the whole name can be written with spaces, as in `(| Even |_|)`.
                    let caseName =
                        target.Name.idText.Split([| '|' |], StringSplitOptions.RemoveEmptyEntries)[0]

                    let mutable isUsed = false

                    for project in projects |> List.filter _.IsFSharp do
                        for candidate in project.Documents do
                            if not isUsed then
                                let! text = candidate.GetTextAsync cancellationToken

                                if text.ToString().IndexOf(caseName, StringComparison.Ordinal) >= 0 then
                                    let! _, results = candidate.GetFSharpParseAndCheckResultsAsync(nameof isOfFSharpCoreEntity)

                                    isUsed <-
                                        results.GetUsesOfSymbolInFile(definition.Symbol, cancellationToken = cancellationToken)
                                        |> Array.exists (fun symbolUse ->
                                            candidate.Id <> document.Id
                                            || not (
                                                Range.rangeContainsRange symbolUse.Range m
                                                || Range.rangeContainsRange m symbolUse.Range
                                            ))

                    return isUsed
        }

    let private errorCount (checkResults: FSharpCheckFileResults) =
        checkResults.Diagnostics
        |> Seq.filter (fun diagnostic -> diagnostic.Severity = FSharpDiagnosticSeverity.Error)
        |> Seq.length

    let private raisingFunctions =
        set
            [
                "failwith"
                "failwithf"
                "invalidArg"
                "invalidOp"
                "nullArg"
                "raise"
                "reraise"
            ]

    let private isSingleCasePartialActivePattern (name: Ident) =
        match name.idText.Split([| '|' |], StringSplitOptions.RemoveEmptyEntries) with
        | [| _; "_" |] -> name.idText.StartsWith("|", StringComparison.Ordinal)
        | _ -> false

    let rec private resultLeaves (expr: SynExpr) =
        [
            match expr with
            | SynExpr.Paren(expr = inner) -> yield! resultLeaves inner
            | SynExpr.IfThenElse(thenExpr = thenExpr; elseExpr = Some elseExpr) ->
                yield! resultLeaves thenExpr
                yield! resultLeaves elseExpr
            | SynExpr.Match(clauses = clauses)
            | SynExpr.MatchLambda(matchClauses = clauses) ->
                for SynMatchClause(resultExpr = result) in clauses do
                    yield! resultLeaves result
            | SynExpr.TryWith(tryExpr = tryExpr; withCases = clauses) ->
                yield! resultLeaves tryExpr

                for SynMatchClause(resultExpr = result) in clauses do
                    yield! resultLeaves result
            | SynExpr.TryFinally(tryExpr = body)
            | SynExpr.Sequential(expr2 = body)
            | SynExpr.Lambda(parsedData = Some(_, body)) -> yield! resultLeaves body
            | SynExpr.LetOrUse letOrUse when not letOrUse.IsBang -> yield! resultLeaves letOrUse.Body
            | _ -> expr
        ]

    let rec private applicationHead (expr: SynExpr) =
        match expr with
        | SynExpr.Ident ident -> ValueSome ident
        | SynExpr.App(isInfix = false; funcExpr = funcExpr) -> applicationHead funcExpr
        | _ -> ValueNone

    let private tryOptionCasesOfOneKind (body: SynExpr) =
        let heads = resultLeaves body |> List.map applicationHead

        let isRecognized head =
            match head with
            | ValueSome(head: Ident) -> (structnessOfName head.idText).IsSome || raisingFunctions.Contains head.idText
            | ValueNone -> false

        let cases =
            heads
            |> List.choose (function
                | ValueSome head when (structnessOfName head.idText).IsSome -> Some head
                | _ -> None)

        match cases with
        | first :: _ when List.forall isRecognized heads ->
            let structness = structnessOfName first.idText

            let raises =
                heads
                |> List.choose (function
                    | ValueSome head when raisingFunctions.Contains head.idText -> Some head
                    | _ -> None)

            if cases |> List.forall (fun case -> structnessOfName case.idText = structness) then
                structness |> ValueOption.map (fun isStruct -> struct (isStruct, cases, raises))
            else
                ValueNone
        | _ -> ValueNone

    let private annotationOf (isStruct: bool) (returnInfo: SynBindingReturnInfo option) =
        match returnInfo with
        | None -> Annotation.Absent
        | Some(SynBindingReturnInfo(typeName = SynType.App(typeName = SynType.LongIdent(SynLongIdent(id = [ head ]))))) when
            structnessOfName head.idText = ValueSome isStruct
            ->
            Annotation.Head head
        | Some _ -> Annotation.Unsupported

    let private isReturnStruct (attribute: SynAttribute) =
        match attribute.Target, List.tryLast attribute.TypeName.LongIdent with
        | Some target, Some name ->
            String.Equals(target.idText, "return", StringComparison.Ordinal)
            && (String.Equals(name.idText, "Struct", StringComparison.Ordinal)
                || String.Equals(name.idText, "StructAttribute", StringComparison.Ordinal))
        | _ -> false

    let private tryReturnStructAttribute (attributes: SynAttributes) =
        attributes
        |> Seq.tryPickV (fun list ->
            list.Attributes
            |> Seq.tryFindV isReturnStruct
            |> ValueOption.map (fun attribute -> struct (list, attribute)))

    let private isOnBindingHeader (caret: pos) (attributes: SynAttributes) (keyword: SynLeadingKeyword) (headPat: SynPat) =
        let start =
            (keyword.Range.Start, attributes)
            ||> List.fold (fun start list ->
                if Position.posGeq start list.Range.Start then
                    list.Range.Start
                else
                    start)

        Position.posGeq caret start && Position.posGeq headPat.Range.End caret

    let tryTarget (caret: pos) (parseTree: ParsedInput) =
        (ValueNone, parseTree)
        ||> ParsedInput.fold (fun found path node ->
            match found, node with
            | ValueNone,
              SyntaxNode.SynBinding(SynBinding(
                  attributes = attributes
                  headPat = SynPat.LongIdent(longDotId = SynLongIdent(id = [ name ])) as headPat
                  returnInfo = returnInfo
                  expr = body
                  trivia = trivia)) when
                isSingleCasePartialActivePattern name
                && isOnBindingHeader caret attributes trivia.LeadingKeyword headPat
                ->
                let body =
                    match returnInfo, body with
                    | Some _, SynExpr.Typed(expr = inner) -> inner
                    | _ -> body

                match trivia.LeadingKeyword, tryOptionCasesOfOneKind body with
                | (SynLeadingKeyword.Let _ | SynLeadingKeyword.LetRec _ | SynLeadingKeyword.And _),
                  ValueSome(struct (isStruct, cases, raises)) ->
                    let structAttribute = tryReturnStructAttribute attributes

                    match annotationOf isStruct returnInfo with
                    | Annotation.Unsupported -> ValueNone
                    | _ when not isStruct && structAttribute.IsSome -> ValueNone
                    | annotation ->
                        ValueSome
                            {
                                Name = name
                                IsStruct = isStruct
                                Cases = cases
                                Raises = raises
                                Annotation = annotation
                                StructAttribute = structAttribute
                                Keyword = trivia.LeadingKeyword
                                IsModuleLevel =
                                    match path with
                                    | SyntaxNode.SynModule(SynModuleDecl.Let _) :: _ -> true
                                    | _ -> false
                            }
                | _ -> ValueNone
            | _ -> found)

    let private lineBreakOf (sourceText: SourceText) (line: TextLine) =
        match line.EndIncludingLineBreak - line.End with
        | 0 -> Environment.NewLine
        | length -> sourceText.ToString(TextSpan(line.End, length))

    let private renamed (sourceText: SourceText) (isStruct: bool) (ident: Ident) =
        TextChange(spanOf sourceText ident.idRange, toggleValuePrefix isStruct ident.idText)

    let private structAttributeInsertion (sourceText: SourceText) (target: Target) =
        let keyword = target.Keyword.Range
        let line = sourceText.Lines[Line.toZ keyword.StartLine]
        let indent = sourceText.ToString(TextSpan(line.Start, keyword.StartColumn))

        match target.Keyword with
        | SynLeadingKeyword.Let _
        | SynLeadingKeyword.LetRec _ when String.IsNullOrWhiteSpace indent ->
            TextChange(TextSpan(line.Start, 0), $"{indent}[<return: Struct>]{lineBreakOf sourceText line}")
        | _ -> TextChange(TextSpan((spanOf sourceText keyword).End, 0), " [<return: Struct>]")

    let private attributeRemoval (sourceText: SourceText) (list: SynAttributeList) (attribute: SynAttribute) =
        match list.Attributes with
        | [ _ ] ->
            let listSpan = spanOf sourceText list.Range
            let firstLine = sourceText.Lines.GetLineFromPosition listSpan.Start
            let lastLine = sourceText.Lines.GetLineFromPosition listSpan.End

            let before =
                sourceText.ToString(TextSpan.FromBounds(firstLine.Start, listSpan.Start))

            let after = sourceText.ToString(TextSpan.FromBounds(listSpan.End, lastLine.End))

            if String.IsNullOrWhiteSpace before && String.IsNullOrWhiteSpace after then
                TextSpan.FromBounds(firstLine.Start, lastLine.EndIncludingLineBreak)
            else
                TextSpan(listSpan.Start, listSpan.Length + after.Length - after.TrimStart().Length)
        | attributes ->
            let index =
                attributes
                |> List.findIndex (fun other -> obj.ReferenceEquals(other, attribute))

            let attributeSpan = spanOf sourceText attribute.Range

            if index + 1 < attributes.Length then
                TextSpan.FromBounds(attributeSpan.Start, (spanOf sourceText (List.item (index + 1) attributes).Range).Start)
            else
                TextSpan.FromBounds((spanOf sourceText (List.item (index - 1) attributes).Range).End, attributeSpan.End)

    let changes (sourceText: SourceText) (target: Target) =
        [
            for case in target.Cases do
                renamed sourceText target.IsStruct case

            match target.Annotation with
            | Annotation.Head head -> renamed sourceText target.IsStruct head
            | Annotation.Absent
            | Annotation.Unsupported -> ()

            match target.IsStruct, target.StructAttribute with
            | false, _ when target.IsModuleLevel -> structAttributeInsertion sourceText target
            | true, ValueSome(struct (list, attribute)) -> TextChange(attributeRemoval sourceText list attribute, "")
            | _ -> ()
        ]
        |> List.sortBy _.Span.Start

    let private positionAfter (changes: TextChange list) (position: int) =
        (position, changes)
        ||> List.fold (fun moved change ->
            if change.Span.End <= position then
                moved + change.NewText.Length - change.Span.Length
            else
                moved)

    // A written name can bind to anything in scope, such as an alias an `open` brings in, which only the checker knows.
    // An alias like `type voption<'T> = 'T list voption` can even check, and change the types the pattern takes.
    let convertedFileChecks
        (document: Document)
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (target: Target)
        (edits: TextChange list)
        =
        cancellableTask {
            let converted = sourceText.WithChanges edits
            let! _, convertedResults = document.WithText(converted).GetFSharpParseAndCheckResultsAsync(nameof isOfFSharpCoreEntity)

            let isAnnotationFSharpCore =
                match target.Annotation with
                | Annotation.Head head ->
                    let name = toggleValuePrefix target.IsStruct head.idText
                    let start = positionAfter edits (spanOf sourceText head.idRange).Start
                    let span = TextSpan(start, name.Length)

                    let written =
                        Ident(name, RoslynHelpers.TextSpanToFSharpRange(document.FilePath, span, converted))

                    isOfFSharpCoreEntity convertedResults converted (optionTypeNameOf (not target.IsStruct)) [ written ]
                | Annotation.Absent
                | Annotation.Unsupported -> true

            return isAnnotationFSharpCore && errorCount convertedResults <= errorCount checkResults
        }

[<ExportCodeRefactoringProvider(FSharpConstants.FSharpLanguageName, Name = "ConvertActivePatternReturn"); Shared>]
type internal FSharpConvertActivePatternReturnRefactoring [<ImportingConstructor>] () =
    inherit CodeRefactoringProvider()

    static let hasSignatureFile (document: Document) =
        let signaturePath = document.FilePath + "i"

        document.Project.Documents
        |> Seq.exists (fun d -> String.Equals(d.FilePath, signaturePath, StringComparison.OrdinalIgnoreCase))

    override _.ComputeRefactoringsAsync context =
        cancellableTask {
            let document = context.Document

            if not document.IsFSharpSignatureFile then
                let! cancellationToken = CancellableTask.getCancellationToken ()
                let! sourceText = document.GetTextAsync cancellationToken
                let! parseResults = document.GetFSharpParseResultsAsync(nameof FSharpConvertActivePatternReturnRefactoring)

                let caret =
                    let linePosition = sourceText.Lines.GetLinePosition context.Span.Start
                    Position.mkPos (Line.fromZ linePosition.Line) linePosition.Character

                match ActivePatternReturnConversion.tryTarget caret parseResults.ParseTree with
                | ValueSome target when not (hasSignatureFile document) ->
                    let! _, langVersion = document.GetFsharpParsingOptionsAsync(nameof FSharpConvertActivePatternReturnRefactoring)

                    let isSupported =
                        target.IsStruct
                        || target.IsModuleLevel
                        || LanguageVersion(langVersion).SupportsFeature
                            LanguageFeature.BooleanReturningAndReturnTypeDirectedPartialActivePattern

                    if isSupported then
                        let! _, checkResults =
                            document.GetFSharpParseAndCheckResultsAsync(nameof FSharpConvertActivePatternReturnRefactoring)

                        let isFSharpCore =
                            ActivePatternReturnConversion.isOfFSharpCoreEntity checkResults sourceText

                        let target =
                            ActivePatternReturnConversion.withoutNonFSharpCoreStructAttribute isFSharpCore target

                        if
                            ActivePatternReturnConversion.existingNamesAreFSharpCore isFSharpCore target
                            && ActivePatternReturnConversion.writtenNamesAreFSharpCore checkResults target
                        then
                            let! mayBeUsedAsFunction = ActivePatternReturnConversion.mayBeUsedAsFunction document checkResults target

                            if not mayBeUsedAsFunction then
                                let edits = ActivePatternReturnConversion.changes sourceText target

                                let! convertedFileChecks =
                                    ActivePatternReturnConversion.convertedFileChecks document checkResults sourceText target edits

                                if convertedFileChecks then
                                    let title =
                                        if target.IsStruct then
                                            SR.UseOptionActivePatternReturn()
                                        else
                                            SR.UseStructActivePatternReturn()

                                    let changedDocument =
                                        cancellableTask { return document.WithText(sourceText.WithChanges edits) }

                                    context.RegisterRefactoring(CodeAction.Create(title, changedDocument, title))
                | _ -> ()
        }
        |> CancellableTask.startAsTask context.CancellationToken
