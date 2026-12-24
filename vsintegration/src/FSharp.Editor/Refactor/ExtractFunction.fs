// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Collections.Generic
open System.Composition
open System.Threading
open System.Threading.Tasks

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CodeActions
open Microsoft.CodeAnalysis.CodeRefactorings
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor.Telemetry
open Microsoft.VisualStudio.Shell
open Microsoft.VisualStudio.Shell.Interop

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Symbols
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text

open RefactoringHelpers
open CancellableTasks

[<RequireQualifiedAccess>]
module private FunctionExtraction =

    [<NoComparison; NoEquality>]
    type Parameter =
        {
            Name: string
            Type: string
            Value: FSharpMemberOrFunctionOrValue
            Declaration: range
            Uses: range list
        }

    [<NoComparison; NoEquality>]
    type Captures =
        {
            Parameters: Parameter list
            UsesThis: bool
            UsesStructThis: bool
            UsesBase: bool
            TypeParameterDeclarations: range list
            MethodNameEnds: HashSet<pos>
        }

    let private tryEnclosingDeclaration (path: SyntaxVisitorPath) =
        path
        |> Seq.tryFindV (function
            | SyntaxNode.SynMemberDefn(SynMemberDefn.Member _ | SynMemberDefn.LetBindings _)
            | SyntaxNode.SynModule(SynModuleDecl.Let _ | SynModuleDecl.Expr _) -> true
            | _ -> false)

    let tryTargetInDeclaration (sourceText: SourceText) (parseTree: ParsedInput) (selection: TextSpan) =
        trySelectedTarget sourceText parseTree selection
        |> ValueOption.bind (fun target ->
            tryEnclosingDeclaration target.Path
            |> ValueOption.map (fun declaration -> struct (target, declaration)))

    let private tryEntityOf (fullType: FSharpType) =
        let stripped = fullType.StripAbbreviations()

        if stripped.HasTypeDefinition then
            ValueSome stripped.TypeDefinition
        else
            ValueNone

    let private isByRefLike (fullType: FSharpType) =
        tryEntityOf fullType
        |> ValueOption.exists (fun entity ->
            entity.IsByRef
            || entity.Attributes
               |> Seq.exists (fun attribute ->
                   String.Equals(attribute.AttributeType.CompiledName, "IsByRefLikeAttribute", StringComparison.Ordinal)))

    let private isStruct (fullType: FSharpType) =
        tryEntityOf fullType
        |> ValueOption.exists (fun entity -> entity.IsByRef || entity.IsValueType)

    // A class other than these three is a reference type, and so is every subtype of it.
    let private isReferenceBound (fullType: FSharpType) =
        tryEntityOf fullType
        |> ValueOption.exists (fun entity ->
            entity.IsClass
            && (match entity.TryFullName with
                | Some("System.Object" | "System.ValueType" | "System.Enum") -> false
                | _ -> true))

    // A type parameter may be a struct unless a constraint excludes it.
    let private mayBeStruct (fullType: FSharpType) =
        let stripped = fullType.StripAbbreviations()

        if stripped.IsGenericParameter then
            stripped.GenericParameter.Constraints
            |> Seq.exists (fun parameterConstraint ->
                parameterConstraint.IsReferenceTypeConstraint
                || parameterConstraint.IsSupportsNullConstraint
                || (parameterConstraint.IsCoercesToConstraint
                    && isReferenceBound parameterConstraint.CoercesToTarget))
            |> not
        else
            isStruct fullType

    let private (|CapturedLocal|_|) (selection: range) (scope: range) (symbol: FSharpSymbol) =
        match symbol with
        | :? FSharpMemberOrFunctionOrValue as value when not value.IsModuleValueOrMember ->
            match symbol.DeclarationLocation with
            | Some declaration when
                Range.rangeContainsRange scope declaration
                && not (Range.rangeContainsRange selection declaration)
                ->
                Some(value, declaration)
            | _ -> None
        | _ -> None

    let private (|TypeParameterDeclaredOutside|_|) (selection: range) (symbol: FSharpSymbol) =
        match symbol with
        | :? FSharpGenericParameter ->
            symbol.DeclarationLocation
            |> Option.filter (fun declaration -> not (Range.rangeContainsRange selection declaration))
        | _ -> None

    let private tryAddParameter
        (parameters: Dictionary<range, Parameter>)
        (value: FSharpMemberOrFunctionOrValue)
        (symbolUse: FSharpSymbolUse)
        (declaration: range)
        =
        match parameters.TryGetValue declaration, value.FullTypeSafe with
        | (true, parameter), _ ->
            parameters[declaration] <-
                { parameter with
                    Uses = symbolUse.Range :: parameter.Uses
                }

            true
        | (false, _), Some fullType when not (isByRefLike fullType) && value.GenericParameters.Count = 0 ->
            parameters[declaration] <-
                {
                    Name = value.DisplayName
                    Type = fullType.FormatWithConstraints symbolUse.DisplayContext
                    Value = value
                    Declaration = declaration
                    Uses = [ symbolUse.Range ]
                }

            true
        | _ -> false

    let private firstUse (parameter: Parameter) =
        parameter.Uses
        |> List.map (fun m -> struct (m.StartLine, m.StartColumn))
        |> List.min

    let tryCaptures (checkResults: FSharpCheckFileResults) (selection: range) (scope: range) (cancellationToken: CancellationToken) =
        let parameters = Dictionary<range, Parameter>(Range.comparer)
        let typeParameterDeclarations = ResizeArray<range>()
        let methodNameEnds = HashSet<pos>()
        let mutable usesThis = false
        let mutable usesStructThis = false
        let mutable usesBase = false
        let mutable capturable = true

        let usesInSelection =
            checkResults.GetAllUsesOfAllSymbolsInFile cancellationToken
            |> Seq.filter (fun symbolUse ->
                not symbolUse.IsFromDefinition
                && Range.rangeContainsRange selection symbolUse.Range)

        for symbolUse in usesInSelection do
            match symbolUse.Symbol with
            | :? FSharpMemberOrFunctionOrValue as value when value.IsMemberThisValue || value.IsConstructorThisValue ->
                usesThis <- true
                usesStructThis <- usesStructThis || (value.FullTypeSafe |> Option.exists isStruct)
            | :? FSharpMemberOrFunctionOrValue as value when value.IsBaseValue -> usesBase <- true
            | CapturedLocal selection scope (value, declaration) ->
                capturable <- capturable && tryAddParameter parameters value symbolUse declaration
            | :? FSharpMemberOrFunctionOrValue as value when value.IsMember -> methodNameEnds.Add symbolUse.Range.End |> ignore
            | TypeParameterDeclaredOutside selection declaration -> typeParameterDeclarations.Add declaration
            | _ -> ()

        if capturable then
            ValueSome
                {
                    Parameters = parameters.Values |> Seq.sortBy firstUse |> Seq.toList
                    UsesThis = usesThis
                    UsesStructThis = usesStructThis
                    UsesBase = usesBase
                    TypeParameterDeclarations = Seq.toList typeParameterDeclarations
                    MethodNameEnds = methodNameEnds
                }
        else
            ValueNone

    let mutableCapturedByClosure (checkResults: FSharpCheckFileResults) (declaration: SyntaxNode) (parameters: Parameter list) =
        let delayed =
            (ResizeArray<range>(), [ declaration ])
            ||> SyntaxNodes.fold (fun delayed _ node ->
                match node with
                | SyntaxNode.SynExpr(SynExpr.Lambda(range = m) | SynExpr.DotLambda(range = m) | SynExpr.MatchLambda(range = m) | SynExpr.Lazy(
                    range = m) | SynExpr.ObjExpr(range = m) | SynExpr.ComputationExpr(range = m)) -> delayed.Add m
                | SyntaxNode.SynBinding(SynBinding(headPat = SynPat.LongIdent(argPats = SynArgPats.Pats(_ :: _))) as binding) ->
                    delayed.Add binding.RangeOfBindingWithRhs
                | _ -> ()

                delayed)

        let capturedBy (parameter: Parameter) (code: range) (symbolUse: FSharpSymbolUse) =
            Range.rangeContainsRange code symbolUse.Range
            && not (Range.rangeContainsRange code parameter.Declaration)

        parameters
        |> List.exists (fun parameter ->
            parameter.Value.IsMutable
            && checkResults.GetUsesOfSymbolInFile parameter.Value
               |> Array.exists (fun symbolUse -> delayed |> Seq.exists (fun code -> capturedBy parameter code symbolUse)))

    let assignsCapturedValue (expr: SynExpr) (parameters: Parameter list) =
        let assigned =
            (HashSet<pos>(), [ SyntaxNode.SynExpr expr ])
            ||> SyntaxNodes.fold (fun positions _ node ->
                match node with
                | SyntaxNode.SynExpr(SynExpr.LongIdentSet(longDotId = SynLongIdent(id = [ ident ])))
                | SyntaxNode.SynExpr(SynExpr.Set(targetExpr = SynExpr.Ident ident)) -> positions.Add ident.idRange.Start |> ignore
                | _ -> ()

                positions)

        parameters
        |> List.exists (fun parameter -> parameter.Uses |> List.exists (fun m -> assigned.Contains m.Start))

    // Neither parentheses nor a type annotation make a copy of a local.
    let rec private withoutParenthesesAndTypes (expr: SynExpr) =
        match expr with
        | SynExpr.Paren(expr = inner)
        | SynExpr.Typed(expr = inner) -> withoutParenthesesAndTypes inner
        | _ -> expr

    // The local whose member, field or element the expression reaches.
    let rec private tryReceiver (expr: SynExpr) =
        match withoutParenthesesAndTypes expr with
        | SynExpr.Ident ident
        | SynExpr.LongIdent(longDotId = SynLongIdent(id = ident :: _)) -> ValueSome ident
        | SynExpr.DotGet(expr = inner)
        | SynExpr.DotIndexedGet(objectExpr = inner)
        | SynExpr.App(flag = ExprAtomicFlag.Atomic; funcExpr = inner; argExpr = SynExpr.ArrayOrListComputed _) -> tryReceiver inner
        | _ -> ValueNone

    // A parameter is a copy: the address of a mutable local cannot be taken through it, and a struct member writes to the copy.
    let mutatesParameterCopy (expr: SynExpr) (parameters: Parameter list) =
        let addressed = HashSet<pos>()
        let receivers = HashSet<pos>()

        ((), [ SyntaxNode.SynExpr expr ])
        ||> SyntaxNodes.fold (fun () _ node ->
            match node with
            | SyntaxNode.SynExpr(SynExpr.AddressOf(expr = operand)) ->
                match withoutParenthesesAndTypes operand with
                | SynExpr.Ident head -> addressed.Add head.idRange.Start |> ignore
                | _ -> ()
            | SyntaxNode.SynExpr(SynExpr.LongIdent(longDotId = SynLongIdent(id = head :: _ :: _)))
            | SyntaxNode.SynExpr(SynExpr.LongIdentSet(longDotId = SynLongIdent(id = head :: _ :: _)))
            | SyntaxNode.SynExpr(SynExpr.NamedIndexedPropertySet(longDotId = SynLongIdent(id = head :: _ :: _))) ->
                receivers.Add head.idRange.Start |> ignore
            | SyntaxNode.SynExpr(SynExpr.DotGet(expr = receiver))
            | SyntaxNode.SynExpr(SynExpr.DotSet(targetExpr = receiver))
            | SyntaxNode.SynExpr(SynExpr.DotIndexedGet(objectExpr = receiver))
            | SyntaxNode.SynExpr(SynExpr.DotIndexedSet(objectExpr = receiver))
            | SyntaxNode.SynExpr(SynExpr.DotNamedIndexedPropertySet(targetExpr = receiver))
            | SyntaxNode.SynExpr(SynExpr.App(flag = ExprAtomicFlag.Atomic; funcExpr = receiver; argExpr = SynExpr.ArrayOrListComputed _)) ->
                tryReceiver receiver
                |> ValueOption.iter (fun head -> receivers.Add head.idRange.Start |> ignore)
            | _ -> ())

        let isUsedIn (positions: HashSet<pos>) (parameter: Parameter) =
            parameter.Uses |> List.exists (fun m -> positions.Contains m.Start)

        parameters
        |> List.exists (fun parameter ->
            parameter.Value.IsMutable
            && (isUsedIn addressed parameter
                || (parameter.Value.FullTypeSafe |> Option.exists mayBeStruct
                    && isUsedIn receivers parameter)))

    // `reraise ()` compiles only inside its handler.
    let rethrowsOutsideHandler (expr: SynExpr) =
        let handlers = ResizeArray<range>()
        let rethrows = ResizeArray<range>()

        ((), [ SyntaxNode.SynExpr expr ])
        ||> SyntaxNodes.fold (fun () _ node ->
            match node with
            | SyntaxNode.SynExpr(SynExpr.TryWith(withCases = clauses)) -> handlers.AddRange(clauses |> List.map _.Range)
            | SyntaxNode.SynExpr(SynExpr.Ident ident) when String.Equals(ident.idText, "reraise", StringComparison.Ordinal) ->
                rethrows.Add ident.idRange
            | _ -> ())

        rethrows
        |> Seq.exists (fun rethrow -> not (handlers |> Seq.exists (fun handler -> Range.rangeContainsRange handler rethrow)))

    let private identifiersIn (argument: SynExpr) =
        (ResizeArray<pos>(), [ SyntaxNode.SynExpr argument ])
        ||> SyntaxNodes.fold (fun positions _ node ->
            match node with
            | SyntaxNode.SynExpr(SynExpr.Ident ident) -> positions.Add ident.idRange.Start
            | _ -> ()

            positions)

    let positionsNeedingType (expr: SynExpr) (methodNameEnds: HashSet<pos>) =
        (HashSet<pos>(), [ SyntaxNode.SynExpr expr ])
        ||> SyntaxNodes.fold (fun positions _ node ->
            match node with
            // Method resolution needs the types of everything in its arguments.
            | SyntaxNode.SynExpr(SynExpr.App(funcExpr = method; argExpr = argument)) when methodNameEnds.Contains method.Range.End ->
                positions.UnionWith(identifiersIn argument)
            | SyntaxNode.SynExpr(SynExpr.LongIdent(longDotId = SynLongIdent(id = head :: _ :: _))) ->
                positions.Add head.idRange.Start |> ignore
            | SyntaxNode.SynExpr(SynExpr.DotGet(expr = receiver))
            | SyntaxNode.SynExpr(SynExpr.DotIndexedGet(objectExpr = receiver))
            | SyntaxNode.SynExpr(SynExpr.App(flag = ExprAtomicFlag.Atomic; funcExpr = receiver; argExpr = SynExpr.ArrayOrListComputed _))
            | SyntaxNode.SynExpr(SynExpr.App(isInfix = false; funcExpr = SynExpr.App(isInfix = true; argExpr = receiver)))
            | SyntaxNode.SynExpr(SynExpr.App(isInfix = false; funcExpr = SynExpr.App(isInfix = true); argExpr = receiver)) ->
                match withoutParenthesesAndTypes receiver with
                | SynExpr.Ident head -> positions.Add head.idRange.Start |> ignore
                | _ -> ()
            | _ -> ()

            positions)

    let private curried (annotate: Parameter -> bool) (parameter: Parameter) =
        if annotate parameter then
            $"({parameter.Name}: {parameter.Type})"
        else
            parameter.Name

    let private tupled (annotate: Parameter -> bool) (parameter: Parameter) =
        if annotate parameter then
            $"{parameter.Name}: {parameter.Type}"
        else
            parameter.Name

    let private never (_: Parameter) = false

    let private curriedParameters (annotate: Parameter -> bool) (parameters: Parameter list) =
        if parameters.IsEmpty then
            "()"
        else
            parameters |> List.map (curried annotate) |> String.concat " "

    let private tupledParameters (annotate: Parameter -> bool) (parameters: Parameter list) =
        let declarations = parameters |> List.map (tupled annotate) |> String.concat ", "
        $"({declarations})"

    let private callNeedsParentheses (target: ExtractionTarget) =
        match target.Expr, target.Path with
        | SynExpr.Paren _, _ when target.Replaced = target.Extracted -> false
        | _, SyntaxNode.SynExpr(SynExpr.App _ | SynExpr.DotGet _ | SynExpr.DotIndexedGet _ | SynExpr.TypeApp _) :: _ -> true
        | expr,
          SyntaxNode.SynExpr(SynExpr.DotSet(targetExpr = receiver) | SynExpr.DotIndexedSet(objectExpr = receiver) | SynExpr.DotNamedIndexedPropertySet(
              targetExpr = receiver)) :: _ -> obj.ReferenceEquals(expr, receiver)
        | _ -> false

    let private isInRecursiveModuleLet (path: SyntaxVisitorPath) =
        path
        |> List.exists (function
            | SyntaxNode.SynModule(SynModuleDecl.Let(isRecursive = true)) -> true
            | _ -> false)

    let private isPrivate (binding: SynBinding) =
        match binding with
        | SynBinding(accessibility = Some(SynAccess.Private _))
        | SynBinding(headPat = SynPat.LongIdent(accessibility = Some(SynAccess.Private _)))
        | SynBinding(headPat = SynPat.Named(accessibility = Some(SynAccess.Private _))) -> true
        | _ -> false

    let rec private isInExposedInline (path: SyntaxVisitorPath) =
        match path with
        | [] -> false
        | SyntaxNode.SynBinding(SynBinding(isInline = isInline) as binding) :: (SyntaxNode.SynModule _ | SyntaxNode.SynMemberDefn _) :: _ ->
            isInline && not (isPrivate binding)
        | _ :: rest -> isInExposedInline rest

    let private bindsName (name: string) (binding: SynBinding) =
        (false, [ SyntaxNode.SynBinding binding ])
        ||> SyntaxNodes.fold (fun found _ node ->
            match node with
            | SyntaxNode.SynPat(SynPat.Named(ident = SynIdent(ident, _)))
            | SyntaxNode.SynPat(SynPat.LongIdent(longDotId = SynLongIdent(id = [ ident ]))) ->
                found || String.Equals(ident.idText, name, StringComparison.Ordinal)
            | _ -> found)

    let private tryEnclosingMember (path: SyntaxVisitorPath) =
        let rec loop (path: SyntaxVisitorPath) =
            match path with
            | SyntaxNode.SynMemberDefn(SynMemberDefn.Member(memberDefn = binding; range = memberRange)) :: SyntaxNode.SynTypeDefn(SynTypeDefn(
                typeInfo = info)) :: _ -> ValueSome(struct (binding, memberRange, info))
            | (SyntaxNode.SynMemberDefn(SynMemberDefn.Interface _) | SyntaxNode.SynExpr(SynExpr.ObjExpr _)) :: _
            | [] -> ValueNone
            | _ :: rest -> loop rest

        loop path

    let private tryMemberCallee (binding: SynBinding) (info: SynComponentInfo) =
        match binding, info with
        | SynBinding(headPat = SynPat.LongIdent(longDotId = SynLongIdent(id = [ self; _ ]))), _ when
            not (self.idText.StartsWith("_", StringComparison.Ordinal))
            && not (bindsName self.idText binding)
            ->
            let self = PrettyNaming.NormalizeIdentifierBackticks self.idText

            ValueSome
                struct {|
                    Declaration = $"member private {self}."
                    Receiver = self
                |}
        | SynBinding(headPat = SynPat.LongIdent(longDotId = SynLongIdent(id = [ _ ]))), SynComponentInfo(typeParams = None) ->
            ValueSome
                struct {|
                    Declaration = "static member private "
                    Receiver = PrettyNaming.NormalizeIdentifierBackticks (List.last info.LongIdent).idText
                |}
        | _ -> ValueNone

    let private tryDeclareAfterMember (extraction: Extraction) (memberRange: range) (header: string) (call: string) =
        let sourceText = extraction.SourceText
        let lastLine = sourceText.Lines[Line.toZ memberRange.EndLine]

        // A type written on one line has its member to the right of the line's indentation.
        let indent = memberRange.StartColumn

        tryDeclaration extraction header (indent + extraction.IndentSize)
        |> ValueOption.map (fun declaration ->
            let insertion =
                if lastLine.EndIncludingLineBreak > lastLine.End then
                    TextChange(TextSpan(lastLine.EndIncludingLineBreak, 0), $"{padding indent}{declaration}{extraction.LineBreak}")
                else
                    TextChange(TextSpan(lastLine.End, 0), $"{extraction.LineBreak}{padding indent}{declaration}")

            [ TextChange(extraction.Target.Replaced, call); insertion ])

    let private closureCannotCapture (captures: Captures) =
        captures.UsesBase || captures.UsesStructThis

    let private returnTypeOf (extraction: Extraction) =
        match tryFunctionTypeText extraction.CheckResults extraction.Target with
        | ValueSome functionType -> $" : {functionType}"
        | ValueNone -> ""

    let private curriedFunction (extraction: Extraction) (captures: Captures) (annotate: Parameter -> bool) (returnType: string) =
        let name = uniqueName "extractedFunction" extraction.Names
        let application = $"{name} {curriedParameters never captures.Parameters}"

        struct {|
            Header = $"{name} {curriedParameters annotate captures.Parameters}{returnType}"
            Call =
                if callNeedsParentheses extraction.Target then
                    $"({application})"
                else
                    application
        |}

    let private localFunctionChanges (extraction: Extraction) (captures: Captures) (annotate: Parameter -> bool) (returnType: string) =
        match anchorsOf extraction.Target.Expr extraction.Target.Path with
        | anchor :: _ when not (closureCannotCapture captures) ->
            let newFunction = curriedFunction extraction captures annotate returnType
            tryDeclareInFront extraction anchor $"let {newFunction.Header}" newFunction.Call
        | _ -> ValueNone

    let private moduleFunctionChanges (extraction: Extraction) (captures: Captures) (annotate: Parameter -> bool) (returnType: string) =
        let path = extraction.Target.Path

        if
            captures.UsesThis
            || captures.UsesBase
            || isInExposedInline path
            || not captures.TypeParameterDeclarations.IsEmpty
            || isInRecursiveModuleLet path
        then
            ValueNone
        else
            let newFunction = curriedFunction extraction captures annotate returnType
            tryDeclareInFrontOfModuleLet extraction [] $"let private {newFunction.Header}" newFunction.Call

    let private privateMemberChanges (extraction: Extraction) (captures: Captures) (annotate: Parameter -> bool) (returnType: string) =
        let declaresNoneOf (memberRange: range) =
            captures.TypeParameterDeclarations
            |> List.forall (fun declaration -> not (Range.rangeContainsRange memberRange declaration))

        match tryEnclosingMember extraction.Target.Path with
        | ValueSome(struct (binding, memberRange, info)) when not (isInExposedInline extraction.Target.Path) && declaresNoneOf memberRange ->
            tryMemberCallee binding info
            |> ValueOption.bind (fun callee ->
                let name = uniqueName "ExtractedMethod" extraction.Names

                let header =
                    $"{callee.Declaration}{name}{tupledParameters annotate captures.Parameters}{returnType}"

                let call = $"{callee.Receiver}.{name}{tupledParameters never captures.Parameters}"
                tryDeclareAfterMember extraction memberRange header call)
        | _ -> ValueNone

    let private annotationOf (setting: ParameterAnnotationSetting) (needingType: HashSet<pos>) (parameter: Parameter) =
        match setting with
        | ParameterAnnotationSetting.Always -> true
        | ParameterAnnotationSetting.WhenNeeded -> parameter.Uses |> List.exists (fun m -> needingType.Contains m.Start)
        | ParameterAnnotationSetting.Never -> false

    let private errorsOf (document: Document) (userOpName: string) =
        cancellableTask {
            let! parseResults, checkResults = document.GetFSharpParseAndCheckResultsAsync userOpName

            return
                Seq.append parseResults.Diagnostics checkResults.Diagnostics
                |> Seq.filter (fun diagnostic -> diagnostic.Severity = FSharpDiagnosticSeverity.Error)
                |> Seq.countBy _.ErrorNumber
                |> dict
        }

    let private addsNoErrors (original: IDictionary<int, int>) (converted: IDictionary<int, int>) =
        converted
        |> Seq.forall (fun (KeyValue(number, count)) ->
            match original.TryGetValue number with
            | true, originalCount -> count <= originalCount
            | _ -> false)

    // A `let rec` inside a task would not compile to a static state machine.
    let rec private tryFirstAsync (predicate: 'T -> CancellableTask<bool>) (items: 'T list) : CancellableTask<'T voption> =
        cancellableTask {
            match items with
            | [] -> return ValueNone
            | item :: rest ->
                let! found = predicate item

                if found then
                    return ValueSome item
                else
                    return! tryFirstAsync predicate rest
        }

    type private ReportFailureOperation(message: string) =
        inherit CodeActionOperation()

        override _.Title = message

        override _.Apply(_: Workspace, _: CancellationToken) =
            VsShellUtilities.ShowMessageBox(
                ServiceProvider.GlobalProvider,
                message,
                null,
                OLEMSGICON.OLEMSGICON_WARNING,
                OLEMSGBUTTON.OLEMSGBUTTON_OK,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST
            )
            |> ignore

    /// Applies the first of the candidates that type checks. Only this document changes, so the checker can tell.
    type private ExtractionAction
        (
            extraction: Extraction,
            title: string,
            kind: string,
            preferred: TextChange list,
            alternatives: Lazy<TextChange list list>,
            unverified: TextChange list voption
        ) =
        inherit CodeAction()

        override _.Title = title

        override _.EquivalenceKey = title

        override _.ComputeOperationsAsync(cancellationToken: CancellationToken) : Task<IEnumerable<CodeActionOperation>> =
            cancellableTask {
                TelemetryReporter.ReportSingleEvent(
                    TelemetryEvents.RefactoringActivated,
                    [| "name", box extraction.Provider; "kind", box kind |]
                )

                let document = extraction.Context.Document

                let changedBy (changes: TextChange list) =
                    document.WithText(extraction.SourceText.WithChanges changes)

                let! originalErrors = errorsOf document extraction.Provider

                let typeChecks (changes: TextChange list) =
                    cancellableTask {
                        let! errors = errorsOf (changedBy changes) extraction.Provider
                        return addsNoErrors originalErrors errors
                    }

                let! preferredChecks = typeChecks preferred

                let! checkedChanges =
                    if preferredChecks then
                        CancellableTask.singleton (ValueSome preferred)
                    else
                        tryFirstAsync typeChecks alternatives.Value

                let operation: CodeActionOperation =
                    match checkedChanges |> ValueOption.orElse unverified with
                    | ValueSome changes -> ApplyChangesOperation((changedBy changes).Project.Solution)
                    | ValueNone -> ReportFailureOperation(SR.ExtractionNotApplied())

                return Seq.singleton operation
            }
            |> CancellableTask.start cancellationToken

    // The type the selection has where it is, which the new function may not infer on its own.
    // The checker may record there the function the selection is the body of, so its results are candidates too.
    let private resultTypesOf (extraction: Extraction) =
        let m = extraction.Target.Expr.Range

        // Applications are recorded at synthetic ranges, which have no display context of their own.
        let displayContext () =
            extraction.CheckResults.TryGetCapturedDisplayContext m
            |> Option.orElseWith (fun () ->
                extraction.CheckResults.GetAllUsesOfAllSymbolsInFile extraction.Context.CancellationToken
                |> Seq.tryFind (fun symbolUse -> Range.rangeContainsRange m symbolUse.Range)
                |> Option.map _.DisplayContext)
            |> Option.defaultValue FSharpDisplayContext.Empty

        let rec resultsOf (ty: FSharpType) =
            [
                ty
                let stripped = ty.StripAbbreviations()

                if stripped.IsFunctionType then
                    yield! resultsOf stripped.GenericArguments[1]
            ]

        match extraction.CheckResults.TryGetCapturedType m with
        | Some ty ->
            let context = displayContext ()

            resultsOf ty
            |> List.filter (hasInferredTypeVariable >> not)
            |> List.map (fun result -> $" : {result.Format context}")
        | None -> []

    let offer (extraction: Extraction) (declaration: SyntaxNode) (setting: ParameterAnnotationSetting) =
        let target = extraction.Target

        let selection =
            RoslynHelpers.TextSpanToFSharpRange(extraction.Context.Document.FilePath, target.Extracted, extraction.SourceText)

        match tryCaptures extraction.CheckResults selection declaration.Range extraction.Context.CancellationToken with
        | ValueSome captures when
            not (assignsCapturedValue target.Expr captures.Parameters)
            && not (mutableCapturedByClosure extraction.CheckResults declaration captures.Parameters)
            && not (mutatesParameterCopy target.Expr captures.Parameters)
            && not (rethrowsOutsideHandler target.Expr)
            ->
            let annotate =
                annotationOf setting (positionsNeedingType target.Expr captures.MethodNameEnds)

            // Under Never the parameters are left to inference, even where that does not type check.
            let annotateForFallback: Parameter -> bool =
                match setting with
                | ParameterAnnotationSetting.Never -> never
                | _ -> fun _ -> true

            let returnType = returnTypeOf extraction
            let resultTypes = lazy (resultTypesOf extraction)

            let register (title: string) (kind: string) (changes: (Parameter -> bool) -> string -> TextChange list voption) =
                match changes annotate returnType with
                | ValueSome preferred ->
                    let unverified =
                        match setting with
                        | ParameterAnnotationSetting.Never -> ValueSome preferred
                        | _ -> ValueNone

                    let alternatives =
                        lazy
                            ([
                                for candidate in returnType :: resultTypes.Value do
                                    yield! changes annotateForFallback candidate |> ValueOption.toList
                             ]
                             |> List.distinct
                             |> List.filter ((<>) preferred))

                    extraction.Context.RegisterRefactoring(ExtractionAction(extraction, title, kind, preferred, alternatives, unverified))
                | ValueNone -> ()

            register (SR.ExtractToLocalFunction()) "local" (localFunctionChanges extraction captures)
            register (SR.ExtractToModuleFunction()) "module" (moduleFunctionChanges extraction captures)
            register (SR.ExtractToPrivateMember()) "member" (privateMemberChanges extraction captures)
        | _ -> ()

[<ExportCodeRefactoringProvider(FSharpConstants.FSharpLanguageName, Name = "ExtractFunction"); Shared>]
type internal FSharpExtractFunctionRefactoring [<ImportingConstructor>] () =
    inherit CodeRefactoringProvider()

    override _.ComputeRefactoringsAsync context =
        cancellableTask {
            let document = context.Document

            if not document.IsFSharpSignatureFile then
                let! sourceText = document.GetTextAsync context.CancellationToken
                let! parseResults = document.GetFSharpParseResultsAsync(nameof FSharpExtractFunctionRefactoring)
                let parseTree = parseResults.ParseTree

                match FunctionExtraction.tryTargetInDeclaration sourceText parseTree context.Span with
                | ValueNone -> ()
                | ValueSome(struct (target, declaration)) ->
                    let! extraction = prepareExtraction context (nameof FSharpExtractFunctionRefactoring) sourceText parseTree target
                    FunctionExtraction.offer extraction declaration document.Project.FSharpExtractFunctionParameterAnnotations
        }
        |> CancellableTask.startAsTask context.CancellationToken
