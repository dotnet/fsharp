// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Test

open FSharp.Compiler.Interactive.Shell
open FSharp.Compiler.IO
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Text
open FSharp.Test.Utilities
open FSharp.Test.ScriptHelpers
open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CSharp
open Xunit
open System
open System.Collections.Immutable
open System.IO
open System.Text
open System.Text.RegularExpressions
open System.Reflection
open System.Reflection.Emit
open System.Reflection.Metadata
open System.Reflection.Metadata.Ecma335
open System.Reflection.PortableExecutable

open FSharp.Test.CompilerAssertHelpers
open TestFramework

open System.Runtime.CompilerServices
open System.Runtime.InteropServices

module rec Compiler =
    let shouldUpdateBaselines =
        Environment.GetEnvironmentVariable("TEST_UPDATE_BSL") <> null

    let private baselineFailureMessage (expectedFile: string) (outFile: string) (diff: string) =
        $"""Baseline mismatch for {expectedFile}
to update the baseline:
$ cp {outFile} {expectedFile}
to compare:
$ code --diff {outFile} {expectedFile}
(or set TEST_UPDATE_BSL=1 and re-run to update the baseline automatically)
{diff}"""

    let private baselineOutputFile (expectedFile: string) =
        if Path.GetExtension(expectedFile) = ".bsl" then
            Path.ChangeExtension(expectedFile, ".out")
        else
            expectedFile + ".out"

    let checkBaselineWith (compare: string -> string -> string option) (expected: string) (expectedFile: string) =
        let outFile = baselineOutputFile expectedFile
        let baselineContent =
            if FileSystem.FileExistsShim expectedFile then File.ReadAllText expectedFile else ""
        let diff = compare baselineContent expected

        match diff with
        | None ->
            if FileSystem.FileExistsShim outFile then
                FileSystem.FileDeleteShim outFile
        | Some diff ->
            Directory.CreateDirectory(Path.GetDirectoryName expectedFile) |> ignore
            if shouldUpdateBaselines then
                if FileSystem.FileExistsShim outFile then
                    FileSystem.FileDeleteShim outFile
                File.WriteAllText(expectedFile, expected)
            else
                File.WriteAllText(outFile, expected)

            Assert.True(false, baselineFailureMessage expectedFile outFile diff)

    let checkBaseline (expected: string) (expectedFile: string) =
        let compare fileContent produced =
            let e = normalizeNewlines fileContent
            let a = normalizeNewlines produced
            if e = a then None else Some $"Expected:\n{e}\nActual:\n{a}"
        checkBaselineWith compare expected expectedFile

    [<AutoOpen>]
    type SourceUtilities () =
        static member getCurrentMethodName([<CallerMemberName; Optional; DefaultParameterValue("")>] memberName: string) = memberName

    type BaselineFile =
        {
            BslSource: string
            Content: string option
        }

    type Baseline =
        {
            SourceFilename: string option
            FSBaseline: BaselineFile
            ILBaseline: BaselineFile
        }

    type TestType =
        | Text of string
        | Path of string

    type CompilationUnit =
        | FS of FSharpCompilationSource
        | CS of CSharpCompilationSource
        | IL of ILCompilationSource

        override this.ToString() = match this with | FS fs -> fs.ToString() | _ -> (sprintf "%A" this)

        member this.OutputDirectory =
            let toString diOpt =
                match diOpt: DirectoryInfo option with
                | Some di -> di.FullName
                | None -> ""
            match this with
            | FS fs -> fs.OutputDirectory |> toString
            | CS cs -> cs.OutputDirectory |> toString
            | _ -> raise (Exception "Not supported for this compilation type")

        member this.WithStaticLink(staticLink: bool) = match this with | FS fs -> FS { fs with StaticLink = staticLink } | cu -> cu

    type FSharpCompilationSource =
        { Source:           SourceCodeFileKind
          AdditionalSources:SourceCodeFileKind list
          Baseline:         Baseline option
          Options:          string list
          OutputType:       CompileOutput
          OutputDirectory:  DirectoryInfo option
          Name:             string option
          IgnoreWarnings:   bool
          References:       CompilationUnit list
          TargetFramework:  TargetFramework
          StaticLink:       bool
        }

        member this.CreateOutputDirectory() =
            match this.OutputDirectory with
            | Some d -> d.Create()
            | None -> ()

        member this.FullName =
            match this.OutputDirectory, this.Name with
            | Some directory, Some name -> Some(Path.Combine(directory.FullName, name))
            | None, _ -> this.Name
            | _ -> None

        member this.OutputFileName =
            match this.FullName, this.OutputType with
            | Some fullName, CompileOutput.Library -> Some (Path.ChangeExtension(fullName, ".dll"))
            | Some fullName, CompileOutput.Exe -> Some (Path.ChangeExtension(fullName, ".exe"))
            | _ -> None

        override this.ToString() = match this.Name with | Some n -> n | _ -> (sprintf "%A" this)

    type CSharpCompilationSource =
        {
            Source:          SourceCodeFileKind
            LangVersion:     CSharpLanguageVersion
            TargetFramework: TargetFramework
            OutputType:      CompileOutput
            OutputDirectory: DirectoryInfo option
            Name:            string option
            References:      CompilationUnit list
        }

    type ILCompilationSource =
        {
            Source:     TestType
            References: CompilationUnit list
        }

    type ErrorType = Error of int | Warning of int | Information of int | Hidden of int

    type SymbolType =
        | MemberOrFunctionOrValue of string
        | Entity of string
        | GenericParameter of string
        | Parameter of string
        | StaticParameter of string
        | ActivePatternCase of string
        | UnionCase of string
        | Field of string

        member this.FullName () =
            match this with
            | MemberOrFunctionOrValue fullname
            | Entity fullname
            | GenericParameter fullname
            | Parameter fullname
            | StaticParameter fullname
            | ActivePatternCase fullname
            | UnionCase fullname
            | Field fullname -> fullname

    let mapDiagnosticSeverity severity errorNumber =
        match severity with
        | FSharpDiagnosticSeverity.Hidden -> Hidden errorNumber
        | FSharpDiagnosticSeverity.Info -> Information errorNumber
        | FSharpDiagnosticSeverity.Warning -> Warning errorNumber
        | FSharpDiagnosticSeverity.Error -> Error errorNumber

    type Line = Line of int
    type Col = Col of int

    type Range =
        { StartLine:   int
          StartColumn: int
          EndLine:     int
          EndColumn:   int }

    type Disposable (dispose : unit -> unit) =
        interface IDisposable with
            member this.Dispose() =
                dispose()

    type ErrorInfo =
        { Error:   ErrorType
          Range:   Range
          NativeRange : FSharp.Compiler.Text.range
          Message: string
          SubCategory: string }

// This type is used either for the output of the compiler (typically in CompilationResult coming from 'compile')
// or for the output of the code generated by the compiler (in CompilationResult coming from 'run')

    type EvalOutput =
        { Result: Result<FsiValue option, exn>
          StdOut: string
          StdErr: string }

    type RunOutput =
        | EvalOutput of EvalOutput
        | ExecutionOutput of ExecutionOutput

    type SourceCodeFileName = string

    type CompilationOutput =
        { OutputPath:    string option
          Dependencies:  string list
          Adjust:        int
          Diagnostics:   ErrorInfo list
          PerFileErrors: (SourceCodeFileName * ErrorInfo) list
          Output:        RunOutput option
          Compilation:   CompilationUnit }

    [<RequireQualifiedAccess>]
    type CompilationResult =
        | Success of CompilationOutput
        | Failure of CompilationOutput
        with
            member this.Output = match this with Success o | Failure o -> o
            member this.RunOutput = this.Output.Output
            member this.Compilation = this.Output.Compilation
            member this.OutputPath = this.Output.OutputPath

    type ExecutionPlatform =
        | Anycpu = 0
        | AnyCpu32bitPreferred = 1
        | X86 = 2
        | Itanium = 3
        | X64 = 4
        | Arm = 5
        | Arm64 = 6

    let public defaultOptions : string list = ["--realsig+"]

    let normalizePathSeparator (text:string) = text.Replace(@"\", "/")

    let normalizeName name =
        let invalidPathChars = Array.concat [Path.GetInvalidPathChars(); [| ':'; '\\'; '/'; ' '; '.' |]]
        let result = invalidPathChars |> Array.fold(fun (acc:string) (c:char) -> acc.Replace(string(c), "_")) name
        result

    let readFileOrDefault (path: string): string option =
        match FileSystem.FileExistsShim(path) with
        | true -> Some (File.ReadAllText path)
        | _ -> None

    let createCompilationUnit sourceBaselineSuffix ilBaselineSuffixes directoryPath filename =

        let outputDirectoryPath = createTemporaryDirectory().FullName
        let sourceFilePath = normalizePathSeparator (directoryPath ++ filename)
        let fsBslFilePath = sourceFilePath + sourceBaselineSuffix + ".err.bsl"
        let ilBslFilePath =
            let ilBslPaths = [|
                for baselineSuffix in ilBaselineSuffixes do
#if NETCOREAPP
                    yield sourceFilePath + baselineSuffix + ".il.netcore.bsl"
#else
                    yield sourceFilePath + baselineSuffix + ".il.net472.bsl"
#endif
                    yield sourceFilePath + baselineSuffix + ".il.bsl"
                |]

            let findBaseline =
                ilBslPaths
                |> Array.tryPick(fun p -> if File.Exists(p) then Some p else None)
            match findBaseline with
            | Some s -> s
            | None -> sourceFilePath + sourceBaselineSuffix + ".il.bsl"

        let fsBslSource = readFileOrDefault fsBslFilePath
        let ilBslSource = readFileOrDefault ilBslFilePath

        {   Source            = SourceCodeFileKind.Create(sourceFilePath)
            AdditionalSources = []
            Baseline          =
                Some
                    {
                        SourceFilename = Some sourceFilePath
                        FSBaseline = { BslSource = fsBslFilePath; Content = fsBslSource }
                        ILBaseline = { BslSource = ilBslFilePath; Content = ilBslSource }
                    }
            Options           = Compiler.defaultOptions
            OutputType        = Library
            Name              = Some filename
            IgnoreWarnings    = false
            References        = []
            OutputDirectory   = Some (DirectoryInfo(outputDirectoryPath))
            TargetFramework   = TargetFramework.Current
            StaticLink        = false
            } |> FS

    /// For all files specified in the specified directory, whose name can be found in includedFiles
    /// create a compilation with all baselines correctly when set
    let createCompilationUnitForFiles baselineSuffix directoryPath includedFiles =

        if not (Directory.Exists(directoryPath)) then
            failwith (sprintf "Directory does not exist: \"%s\"." directoryPath)

        let allFiles : string[] = Directory.GetFiles(directoryPath, "*.fs")

        let filteredFiles =
            match includedFiles |> Array.map (fun f -> normalizePathSeparator (directoryPath ++ f)) with
                | [||] -> allFiles
                | incl -> incl

        let fsFiles = filteredFiles |> Array.map Path.GetFileName

        if fsFiles |> Array.length < 1 then
            failwith (sprintf "No required files found in \"%s\".\nAll files: %A.\nIncludes:%A." directoryPath allFiles includedFiles)

        for f in filteredFiles do
            if not <| FileSystem.FileExistsShim(f) then
                failwithf "Requested file \"%s\" not found.\nAll files: %A.\nIncludes:%A." f allFiles includedFiles

        let results =
            fsFiles
            |> Array.map (fun fs -> (createCompilationUnit baselineSuffix [baselineSuffix] directoryPath fs) :> obj)
            |> Seq.map (fun c -> [| c |])

        results

    let getTestOutputDirectory dir testCaseName extraDirectory =
        // If the executing assembly has 'artifacts\bin' in it's path then we are operating normally in the CI or dev tests
        // Thus the output directory will be in a subdirectory below where we are executing.
        // The subdirectory will be relative to the source directory containing the test source file,
        // E.g
        //    When the source code is in:
        //        $(repo-root)\tests\FSharp.Compiler.ComponentTests\Conformance\PseudoCustomAttributes
        //    and the test is running in the FSharp.Compiler.ComponentTeststest library
        //    The output directory will be:
        //        artifacts\bin\FSharp.Compiler.ComponentTests\$(Flavour)\$(TargetFramework)\tests\FSharp.Compiler.ComponentTests\Conformance\PseudoCustomAttributes
        //
        //    If we can't find anything then we execute in the directory containing the source
        //
        try
            let testlibraryLocation = normalizePathSeparator (Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location))
            let pos = testlibraryLocation.IndexOf("artifacts/bin",StringComparison.OrdinalIgnoreCase)
            if pos > 0 then
                // Running under CI or dev build
                let testRoot = Path.Combine(testlibraryLocation.Substring(0, pos), @"tests/")
                let testSourceDirectory =
                    let dirInfo = normalizePathSeparator (Path.GetFullPath(dir))
                    let testPaths = dirInfo.Replace(testRoot, "").Split('/')
                    testPaths[0] <- "tests"
                    Path.Combine(testPaths)
                let n = Path.Combine(testlibraryLocation, testSourceDirectory.Trim('/'), normalizeName testCaseName, extraDirectory)
                let outputDirectory = new DirectoryInfo(n)
                Some outputDirectory
            else
                raise (new InvalidOperationException($"Failed to find the test output directory:\nTest Library Location: '{testlibraryLocation}'\n Pos: {pos}"))
                None

        with | e ->
            raise (new InvalidOperationException($" '{e.Message}'.  Can't get the location of the executing assembly"))

    // Not very safe version of reading stuff from file, but we want to fail fast for now if anything goes wrong.
    let private getSource (src: TestType) : string =
        match src with
        | Text t -> t
        | Path p ->
            use stream = FileSystem.OpenFileForReadShim(p)
            stream.ReadAllText()

    // Load the source file from the path
    let loadSourceFromFile path = getSource(TestType.Path path)

    let fsFromString (source: SourceCodeFileKind): FSharpCompilationSource =
        source.GetSourceText |> Option.iter (Range.setTestSource source.GetSourceFileName)

        {
            Source            = source
            AdditionalSources = []
            Baseline          = None
            Options           = defaultOptions
            OutputType        = Library
            OutputDirectory   = None
            Name              = None
            IgnoreWarnings    = false
            References        = []
            TargetFramework   = TargetFramework.Current
            StaticLink        = false
        }

    let private csFromString (source: SourceCodeFileKind) : CSharpCompilationSource =
        {
            Source          = source
            LangVersion     = CSharpLanguageVersion.CSharp9
            TargetFramework = TargetFramework.Current
            OutputType      = Library
            OutputDirectory = None
            Name            = None
            References      = []
        }

    let private fromFSharpDiagnostic (errors: FSharpDiagnostic[]) : (SourceCodeFileName * ErrorInfo) list =
        let toErrorInfo (e: FSharpDiagnostic) : SourceCodeFileName * ErrorInfo =
            // Every diagnostic assertion in the test suite doubles as a check that classifying message
            // parts doesn't change the message itself. See docs/rich-diagnostics.md.
            if e.RichMessage.Text <> e.Message then
                failwith $"Rich message text doesn't match the message.\nMessage: %A{e.Message}\nParts:\n%s{dumpRichText e.RichMessage}"

            let errorNumber = e.ErrorNumber
            let severity = e.Severity
            let error =
                match severity with
                | FSharpDiagnosticSeverity.Warning -> Warning errorNumber
                | FSharpDiagnosticSeverity.Error -> Error errorNumber
                | FSharpDiagnosticSeverity.Info -> Information errorNumber
                | FSharpDiagnosticSeverity.Hidden -> Hidden errorNumber

            e.FileName |> Path.GetFileName,
            { Error   = error
              NativeRange = e.Range
              SubCategory = e.Subcategory
              Range   =
                  { StartLine   = e.StartLine
                    StartColumn = e.StartColumn
                    EndLine     = e.EndLine
                    EndColumn   = e.EndColumn }
              Message = e.Message }

        errors
        |> List.ofArray
        |> List.map toErrorInfo

    let private fromFSharpDiagnosticDistinct (errors: ErrorInfo[]) : (SourceCodeFileName * ErrorInfo) list =
        let errors = fromFSharpDiagnosticDistinct errors
        errors
        |> List.distinctBy (fun (name, ei) -> name, ei.NativeRange.Start, ei.NativeRange.StartColumn, ei.NativeRange.End, ei.NativeRange.EndColumn, ei.Message)

    let private partitionErrors diagnostics = diagnostics |> List.partition (fun e -> match e.Error with Error _ -> true | _ -> false)

    let private getErrors diagnostics = diagnostics |> List.filter (fun e -> match e.Error with Error _ -> true | _ -> false)

    let private getWarnings diagnostics = diagnostics |> List.filter (fun e -> match e.Error with Warning _ -> true | _ -> false)

    let private adjustRange (range: Range) (adjust: int) : Range =
        {
            StartLine   = range.StartLine   - adjust
            StartColumn = range.StartColumn + 1
            EndLine     = range.EndLine     - adjust
            EndColumn   = range.EndColumn   + 1
        }

    let FsxSourceCode source =
        SourceCodeFileKind.Fsx({FileName="test.fsx"; SourceText=Some source})

    let Source source =
        SourceCodeFileKind.Create("test.fs", source)

    let SourceFromPath path =
        SourceCodeFileKind.Create(path)

    let FsiSource source =
        SourceCodeFileKind.Fsi({FileName="test.fsi"; SourceText=Some source })

    let FsSource source =
        SourceCodeFileKind.Fs({FileName="test.fs"; SourceText=Some source })

    let FsSourceWithFileName name source =
        SourceCodeFileKind.Fs({FileName=name; SourceText=Some source })

    let CsSource source =
        SourceCodeFileKind.Cs({FileName="test.cs"; SourceText=Some source })

    let CsFromPath (path: string) : CompilationUnit =
        csFromString (SourceFromPath path)
        |> CS
        |> withName (Path.GetFileNameWithoutExtension(path))

    let Fsx (source: string) : CompilationUnit =
        fsFromString (FsxSourceCode source) |> FS

    let FsxFromPath (path: string) : CompilationUnit =
        fsFromString (SourceFromPath path) |> FS

    let Fs (source: string) : CompilationUnit =
        fsFromString (FsSource source) |> FS

    let Fsi (source: string) : CompilationUnit =
        fsFromString (FsiSource source) |> FS

    let FSharp (source: string) : CompilationUnit =
        Fs source

    let FSharpWithFileName name (source: string) : CompilationUnit =
        fsFromString (SourceCodeFileKind.Fs({FileName=name; SourceText=Some source }))
        |> FS

    let FsFromPath (path: string) : CompilationUnit =
        fsFromString (SourceFromPath path)
        |> FS
        |> withName (Path.GetFileNameWithoutExtension(path))

    let FSharpWithInputAndOutputPath (src: string) (inputFilePath: string) (outputFilePath: string) : CompilationUnit =
        let compileDirectory = Path.GetDirectoryName(outputFilePath)
        let name = Path.GetFileName(outputFilePath)
        {
            Source            = SourceCodeFileKind.Create(inputFilePath, src)
            AdditionalSources = []
            Baseline          = None
            Options           = defaultOptions
            OutputType        = Library
            OutputDirectory   = Some(DirectoryInfo(compileDirectory))
            Name              = Some name
            IgnoreWarnings    = false
            References        = []
            TargetFramework   = TargetFramework.Current
            StaticLink        = false
        } |> FS

    let CSharp (source: string) : CompilationUnit =
        csFromString (SourceCodeFileKind.Fs({FileName="test.cs"; SourceText=Some source })) |> CS

    let CSharpFromPath (path: string) : CompilationUnit =
        csFromString (SourceFromPath path) |> CS

    let asFs (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS { Source = SourceCodeFileKind.Fsi _} -> cUnit
        | FS src -> FS {src with Source=SourceCodeFileKind.Fs({FileName=src.Source.GetSourceFileName; SourceText=src.Source.GetSourceText})}
        | _ -> failwith "Only F# compilation can be of type Fs."

    let asFsi (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS src -> FS {src with Source=SourceCodeFileKind.Fsi({FileName=src.Source.GetSourceFileName; SourceText=src.Source.GetSourceText})}
        | _ -> failwith "Only F# compilation can be of type Fsi."

    let asFsx (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS src -> FS {src with Source=SourceCodeFileKind.Fsx({FileName=src.Source.GetSourceFileName; SourceText=src.Source.GetSourceText})}
        | _ -> failwith "Only F# compilation can be of type Fsx."

    let withName (name: string) (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS src -> FS { src with Name = Some name }
        | CS src -> CS { src with Name = Some name }
        | IL _ -> failwith "IL Compilation cannot be named."

    let withFileName (name: string) (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS compilationSource -> FS { compilationSource with Source = compilationSource.Source.WithFileName(name) }
        | CS cSharpCompilationSource -> CS { cSharpCompilationSource with Source = cSharpCompilationSource.Source.WithFileName(name) }
        | IL _ -> failwith "IL Compilation cannot be named."

    let withReferenceFSharpCompilerService (cUnit: CompilationUnit) : CompilationUnit =
        // Compute the location of the FSharp.Compiler.Service dll that matches the target framework used to build this test assembly
        let compilerServiceAssemblyLocation =
            typeof<FSharp.Compiler.Text.Range>.Assembly.Location
        withOptionsHelper [ $"-r:{compilerServiceAssemblyLocation}" ] "withReferenceFSharpCompilerService is only supported for F#" cUnit

    let withReferences (references: CompilationUnit list) (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS fs -> FS { fs with References = fs.References @ references }
        | CS cs -> CS { cs with References = cs.References @ references }
        | IL _ -> failwith "References are not supported in IL"

    let withStaticLink (references: CompilationUnit list) (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS fs -> FS { fs with References = fs.References @ references }
        | CS cs -> CS { cs with References = cs.References @ references }
        | IL _ -> failwith "References are not supported in IL"

    let withAdditionalSourceFiles (additionalSources: SourceCodeFileKind list) (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS fs -> FS { fs with AdditionalSources = fs.AdditionalSources @ additionalSources }
        | CS _ ->  failwith "References are not supported in C#"
        | IL _ ->  failwith "References are not supported in IL"

    let withAdditionalSourceFile (additionalSource: SourceCodeFileKind) (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS fs -> FS { fs with AdditionalSources = fs.AdditionalSources @ [additionalSource]}
        | CS _ ->  failwith "References are not supported in C#"
        | IL _ ->  failwith "References are not supported in IL"

    let private withOptionsHelper (options: string list) (message:string) (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS fs -> FS { fs with Options = fs.Options @ options }
        | _ -> failwith message

    let withCodepage (codepage:string) (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ $"--codepage:{codepage}" ] "codepage is only supported on F#" cUnit

    let withDebug (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--debug+" ] "debug+ is only supported on F#" cUnit

    let withNoDebug (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--debug-" ] "debug- is only supported on F#" cUnit

    let withOptions (options: string list) (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper options "withOptions is only supported for F#" cUnit

    let withOptionsString (options: string) (cUnit: CompilationUnit) : CompilationUnit =
        let options = if String.IsNullOrWhiteSpace options then [] else (options.Split([|';'|])) |> Array.toList
        withOptionsHelper options "withOptionsString is only supported for F#" cUnit

    let withOutputDirectory (path: DirectoryInfo option) (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS fs -> FS { fs with OutputDirectory = path }
        | CS cs -> CS { cs with OutputDirectory = path }
        | _ -> failwith "withOutputDirectory is only supported on F# and C#"

    let withCheckNulls (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper ["--checknulls+"] "checknulls is only supported in F#" cUnit

    let withBufferWidth (width: int)(cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ $"--bufferwidth:{width}" ] "withBufferWidth is only supported on F#" cUnit

    let withDefines (defines: string list) (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper (defines |> List.map(fun define -> $"--define:{define}")) "withDefines is only supported on F#" cUnit

    let withErrorRanges (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--test:ErrorRanges" ] "withErrorRanges is only supported on F#" cUnit

    let withLangVersion80 (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--langversion:8.0" ] "withLangVersion80 is only supported on F#" cUnit


    let withLangVersion90 (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--langversion:9.0" ] "withLangVersion90 is only supported on F#" cUnit

    let withLangVersion10 (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--langversion:10.0" ] "withLangVersion10 is only supported on F#" cUnit

    let withLangVersion11 (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--langversion:11.0" ] "withLangVersion11 is only supported on F#" cUnit

    let withLangVersionPreview (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--langversion:preview" ] "withLangVersionPreview is only supported on F#" cUnit

    let withLangVersion (version: string) (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ $"--langversion:{version}" ] "withLangVersion is only supported on F#" cUnit

    let withAssemblyVersion (version:string) (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ $"--version:{version}" ] "withAssemblyVersion is only supported on F#" cUnit

    let withWarnOn warning (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ $"--warnon:{warning}" ] "withWarnOn is only supported for F#" cUnit

    let withNoWarn warning (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ $"--nowarn:{warning}" ] "withNoWarn is only supported for F#" cUnit

    let withNoOptimize (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--optimize-" ] "withNoOptimize is only supported for F#" cUnit

    let withOptimize (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--optimize+" ] "withOptimize is only supported for F#" cUnit

    let withOptimization (optimization: bool) (cUnit: CompilationUnit) : CompilationUnit =
        let option = if optimization then "--optimize+" else "--optimize-"
        withOptionsHelper [ option ] "withOptimization is only supported for F#" cUnit

    let withFullPdb(cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--debug:full" ] "withFullPdb is only supported for F#" cUnit

    let withPdbOnly(cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--debug:pdbonly" ] "withPdbOnly is only supported for F#" cUnit

    let withPortablePdb(cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--debug:portable" ] "withPortablePdb is only supported for F#" cUnit

    let withEmbeddedPdb(cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--debug:embedded" ] "withEmbeddedPdb is only supported for F#" cUnit

    let withEmbedAllSource(cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--embed+" ] "withEmbedAllSource is only supported for F#" cUnit

    let withEmbedNoSource(cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--embed-" ] "withEmbedNoSource is only supported for F#" cUnit

    let withEmbedSourceFiles(cUnit: CompilationUnit) files : CompilationUnit =
        withOptionsHelper [ $"--embed:{files}" ] "withEmbedSourceFiles is only supported for F#" cUnit

    /// Turns on checks that check integrity of XML doc comments
    let withXmlCommentChecking (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--warnon:3390" ] "withXmlCommentChecking is only supported for F#" cUnit

    /// Turns on checks that force the documentation of all parameters
    let withXmlCommentStrictParamChecking (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--warnon:3391" ] "withXmlCommentChecking is only supported for F#" cUnit

    /// Only include optimization information essential for implementing inlined constructs. Inhibits cross-module inlining but improves binary compatibility.
    let withNoOptimizationData (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--nooptimizationdata" ] "withNoOptimizationData is only supported for F#" cUnit

    /// Don't add a resource to the generated assembly containing F#-specific metadata
    let withNoInterfaceData (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ "--nointerfacedata" ] "withNoInterfaceData is only supported for F#" cUnit

    //--refonly[+|-]
    let withRefOnly (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ $"--refonly+" ] "withRefOnly is only supported for F#" cUnit

    //--refonly[+|-]
    let withNoRefOnly (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ $"--refonly-" ] "withRefOnly is only supported for F#" cUnit

    //--refout:<file>                          Produce a reference assembly with the specified file path.
    let withRefOut (name:string) (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ $"--refout:{name}" ] "withNoInterfaceData is only supported for F#" cUnit

    let withCSharpLanguageVersion (ver: CSharpLanguageVersion) (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | CS cs -> CS { cs with LangVersion = ver }
        | _ -> failwith "Only supported in C#"

    let withCSharpLanguageVersionPreview =
        withCSharpLanguageVersion CSharpLanguageVersion.Preview

    let withOutputType (outputType : CompileOutput) (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS x -> FS { x with OutputType = outputType }
        | CS x -> CS { x with OutputType = outputType }
        | _ -> failwith "TODO: Implement where applicable."

    let withRealInternalSignatureOff (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS fs -> FS { fs with Options = fs.Options @ ["--realsig-"] }
        | _ -> failwith "withRealInternalSignatureOff only supported by f#"

    let withRealInternalSignatureOn (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS fs -> FS { fs with Options = fs.Options @ ["--realsig+"] }
        | _ -> failwith "withRealInternalSignatureOn only supported by f#"

    let withRealInternalSignature (realSig: bool) (cUnit: CompilationUnit) : CompilationUnit  =
        if realSig then
            cUnit |>  withRealInternalSignatureOn
        else
            cUnit |>  withRealInternalSignatureOff

    let asExe (cUnit: CompilationUnit) : CompilationUnit =
        withOutputType CompileOutput.Exe cUnit

    let asLibrary (cUnit: CompilationUnit) : CompilationUnit =
        withOutputType CompileOutput.Library cUnit

    let asModule (cUnit: CompilationUnit) : CompilationUnit =
        withOutputType CompileOutput.Module cUnit

    let asNetStandard20 (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS fs -> FS { fs with TargetFramework = TargetFramework.NetStandard20 }
        | CS cs -> CS { cs with TargetFramework = TargetFramework.NetStandard20 }
        | IL _ ->  failwith "References are not supported in IL"

    /// Compile against the current BCL but reference the shipped .NETCoreApp FSharp.Core (e.g. net10.0)
    /// instead of the netstandard2.1 build, so tests can exercise its .NETCoreApp-only surface.
    /// Execution runs in a new process (dotnet app.dll) with that FSharp.Core copied beside the app;
    /// external file references (withReferences) are not copied, so keep such snippets self-contained.
    let withFSharpCoreShippedNet (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS fs -> FS { fs with TargetFramework = TargetFramework.FSharpCoreShippedNet }
        | CS _ | IL _ -> failwith "withFSharpCoreShippedNet is only supported for F# compilations"

    let withPlatform (platform:ExecutionPlatform) (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS _ ->
            let p =
                match platform with
                | ExecutionPlatform.Anycpu -> "anycpu"
                | ExecutionPlatform.AnyCpu32bitPreferred -> "anycpu32bitpreferred"
                | ExecutionPlatform.Itanium -> "Itanium"
                | ExecutionPlatform.X64 -> "x64"
                | ExecutionPlatform.X86 -> "x86"
                | ExecutionPlatform.Arm -> "arm"
                | ExecutionPlatform.Arm64 -> "arm64"
                | _ -> failwith $"Unknown value for ExecutionPlatform: {platform}"

            withOptionsHelper [ $"--platform:{p}" ] "withPlatform is only supported for F#" cUnit
        | _ -> failwith "TODO: Implement ignorewarnings for the rest."

    let ignoreWarnings (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS fs -> FS { fs with IgnoreWarnings = true }
        | _ -> failwith "TODO: Implement ignorewarnings for the rest."

    let withCulture culture (cUnit: CompilationUnit) : CompilationUnit =
        withOptionsHelper [ $"--preferreduilang:%s{culture}" ] "preferreduilang is only supported for F#" cUnit

    let rec private asMetadataReference (cUnit: CompilationUnit) reference =
        let ignoreWarnings =
            match cUnit with
            | FS fs -> fs.IgnoreWarnings
            | _ -> false
        match reference with
        | CompilationReference (cmpl, _) ->
            let result = compileFSharpCompilation cmpl ignoreWarnings cUnit
            match result with
            | CompilationResult.Failure f ->
                let message = sprintf "Operation failed (expected to succeed).\n All errors:\n%A" (f.Diagnostics)
                failwith message
            | CompilationResult.Success s ->
                match s.OutputPath with
                    | None -> failwith "Operation didn't produce any output!"
                    | Some p -> p |> MetadataReference.CreateFromFile
        | TestCompilationReference cmpl ->
            let outputDirectory = createTemporaryDirectory()
            let tmp = cmpl.EmitToDirectory outputDirectory
            tmp |> MetadataReference.CreateFromFile

    let private processReferences (references: CompilationUnit list) defaultOutputDirectory =
        let rec loop acc = function
            | [] -> List.rev acc
            | x::xs ->
                match x with
                | FS fs ->
                    let refs = loop [] fs.References
                    let options = fs.Options |> List.toArray
                    let name = defaultArg fs.Name null
                    let outDir =
                        match fs.OutputDirectory with
                        | Some outputDirectory -> outputDirectory
                        | _ -> defaultOutputDirectory
                    let cmpl =
                        CompilationReference.CreateFSharp(Compilation.CreateFromSources([fs.Source] @ fs.AdditionalSources, fs.OutputType, options, fs.TargetFramework, refs, name, outDir), fs.StaticLink)
                    loop (cmpl::acc) xs

                | CS cs ->
                    let refs = loop [] cs.References
                    let name = defaultArg cs.Name null
                    let metadataReferences = List.map (asMetadataReference x) refs
                    let cmpl =
                        CompilationUtil.CreateCSharpCompilation(cs.Source, cs.LangVersion, cs.TargetFramework, additionalReferences = metadataReferences.ToImmutableArray().As<PortableExecutableReference>(), name = name)
                        |> CompilationReference.Create
                    loop (cmpl::acc) xs

                | IL _ -> failwith "TODO: Process references for IL"
        loop [] references

    let private compileFSharpCompilation compilation ignoreWarnings (cUnit: CompilationUnit) : CompilationResult =

        use capture = new TestConsole.ExecutionCapture()

        let ((err: FSharpDiagnostic[], exn, outputFilePath: string), deps) =
            CompilerAssert.CompileRaw(compilation, ignoreWarnings)

        // Create and stash the console output
        let diagnostics = err |> fromFSharpDiagnostic

        let outcome = exn |> Option.map Failure |> Option.defaultValue NoExitCode

        let result = {
            OutputPath    = None
            Dependencies  = deps
            Adjust        = 0
            PerFileErrors = diagnostics
            Diagnostics   = diagnostics |> List.map snd
            Output        = Some (RunOutput.ExecutionOutput { Outcome = outcome; StdOut = capture.OutText; StdErr = capture.ErrorText })
            Compilation   = cUnit
        }

        let (errors, warnings) = partitionErrors result.Diagnostics

        // Treat warnings as errors if "IgnoreWarnings" is false
        if errors.Length > 0 || (warnings.Length > 0 && not ignoreWarnings) then
            CompilationResult.Failure result
        else
            CompilationResult.Success { result with OutputPath = Some outputFilePath }

    let private compileFSharp (fs: FSharpCompilationSource) : CompilationResult =
        let output = fs.OutputType
        let options = fs.Options |> Array.ofList
        let name = defaultArg fs.Name null
        let outputDirectory =
            match fs.OutputDirectory with
            | Some di -> di
            | None -> createTemporaryDirectory()
        let references = processReferences fs.References outputDirectory
        let compilation = Compilation.CreateFromSources([fs.Source] @ fs.AdditionalSources, output, options, fs.TargetFramework, references, name, outputDirectory)
        compileFSharpCompilation compilation fs.IgnoreWarnings (FS fs)

    let toErrorInfo (d: Diagnostic) =
        let span = d.Location.GetMappedLineSpan().Span
        let number = d.Id |> Seq.where Char.IsDigit |> String.Concat |> int

        { Error =
            match d.Severity with
            | DiagnosticSeverity.Error -> Error
            | DiagnosticSeverity.Warning -> Warning
            | DiagnosticSeverity.Info -> Information
            | DiagnosticSeverity.Hidden -> Hidden
            | x -> failwith $"Unknown severity {x}"
            |> (|>) number
          Range =
            { StartLine = span.Start.Line
              StartColumn = span.Start.Character
              EndLine = span.End.Line
              EndColumn = span.End.Character }
          NativeRange = Unchecked.defaultof<_>
          SubCategory = ""
          Message = d.GetMessage() }

    let private compileCSharpCompilation (compilation: CSharpCompilation) csSource (filePath : string) dependencies : CompilationResult =
        let cmplResult = compilation.Emit filePath
        let result =
            { OutputPath   = None
              Dependencies = dependencies
              Adjust       = 0
              Diagnostics  = cmplResult.Diagnostics |> Seq.map toErrorInfo |> Seq.toList
              PerFileErrors= List.empty // Not needed for C# testing for now. Implement when needed
              Output       = None
              Compilation  = CS csSource }

        if cmplResult.Success then
            CompilationResult.Success { result with OutputPath  = Some filePath }
        else
            CompilationResult.Failure result

    let private compileCSharp (csSource: CSharpCompilationSource) : CompilationResult =

        let source = csSource.Source.GetSourceText |> Option.defaultValue ""
        let name = defaultArg csSource.Name (getTemporaryFileName())

        let outputDirectory =
            match csSource.OutputDirectory with
            | Some di -> di
            | None -> createTemporaryDirectory()

        let additionalReferences =
            processReferences csSource.References outputDirectory
            |> List.map (asMetadataReference (CS csSource))

        let additionalMetadataReferences = additionalReferences.ToImmutableArray().As<MetadataReference>()

        let additionalReferencePaths = [for r in additionalReferences -> r.FilePath]

        let references = TargetFrameworkUtil.getReferences csSource.TargetFramework

        let lv = CSharpLanguageVersion.toLanguageVersion csSource.LangVersion

        let outputKind, extension =
            match csSource.OutputType with
            | Exe -> OutputKind.ConsoleApplication, "exe"
            | Library -> OutputKind.DynamicallyLinkedLibrary, "dll"
            | Module -> OutputKind.NetModule, "mod"

        let cmpl =
          CSharpCompilation.Create(
            name,
            [ CSharpSyntaxTree.ParseText (source, CSharpParseOptions lv) ],
            references.As<MetadataReference>().AddRange additionalMetadataReferences,
            CSharpCompilationOptions outputKind)

        let filename = Path.ChangeExtension(cmpl.AssemblyName, extension)
        let filePath = Path.Combine(outputDirectory.FullName, filename)

        compileCSharpCompilation cmpl csSource filePath additionalReferencePaths

    let compile (cUnit: CompilationUnit) : CompilationResult =
        match cUnit with
        | FS fs -> compileFSharp fs
        | CS cs -> compileCSharp cs
        | _ -> failwith "TODO"

    let private getAssemblyInBytes (result: CompilationResult) =
        match result with
        | CompilationResult.Success output ->
            match output.OutputPath with
            | Some filePath -> File.ReadAllBytes(filePath)
            | _ -> failwith "Output path not found."
        | _ ->
            failwith "Compilation has errors."

    let getAssembly = getAssemblyInBytes >> Assembly.Load

    let withPeReader func compilationResult =
        let bytes = getAssemblyInBytes compilationResult
        use reader = new PEReader(bytes.ToImmutableArray())
        func reader

    let withMetadataReader func =
        withPeReader (fun reader -> reader.GetMetadataReader() |> func)

    let compileGuid cUnit =
        cUnit
        |> compile
        |> shouldSucceed
        |> withMetadataReader (fun reader -> reader.GetModuleDefinition().Mvid |> reader.GetGuid)

    let compileAssembly cUnit =
        cUnit
        |> compile
        |> shouldSucceed
        |> getAssembly

    let private parseFSharp (fsSource: FSharpCompilationSource) : CompilationResult =
        let source = fsSource.Source.GetSourceText |> Option.defaultValue ""
        let fileName = fsSource.Source.ChangeExtension.GetSourceFileName
        let parseResults = CompilerAssert.Parse(source, fileName = fileName)
        let failed = parseResults.ParseHadErrors
        let diagnostics =  parseResults.Diagnostics |> fromFSharpDiagnostic
        let result =
            { OutputPath   = None
              Dependencies = []
              Adjust       = 0
              Diagnostics  = diagnostics |> List.map snd
              PerFileErrors= diagnostics
              Output       = None
              Compilation  = FS fsSource }

        if failed then
            CompilationResult.Failure result
        else
            CompilationResult.Success result

    let parse (cUnit: CompilationUnit) : CompilationResult =
        match cUnit with
        | FS fs -> parseFSharp fs
        | _ -> failwith "Parsing only supported for F#."

    let private typecheckFSharpSourceAndReturnErrors (fsSource: FSharpCompilationSource) : FSharpDiagnostic [] =
        let source =
            match fsSource.Source.GetSourceText with
            | None -> File.ReadAllText(fsSource.Source.GetSourceFileName)
            | Some text -> text
        let options = fsSource.Options |> Array.ofList
        let (err: FSharpDiagnostic []) = CompilerAssert.TypeCheckWithOptionsAndName options (fsSource.Name |> Option.defaultValue "test.fs") source
        err

    let private typecheckFSharpSource (fsSource: FSharpCompilationSource) : CompilationResult =
        let (err: FSharpDiagnostic []) = typecheckFSharpSourceAndReturnErrors fsSource
        let diagnostics = err |> fromFSharpDiagnostic
        let result =
            { OutputPath   = None
              Dependencies = []
              Adjust       = 0
              Diagnostics  = diagnostics |> List.map snd
              PerFileErrors= diagnostics
              Output       = None
              Compilation  = FS fsSource }
        let (errors, warnings) = partitionErrors result.Diagnostics

        // Treat warnings as errors if "IgnoreWarnings" is false;
        if errors.Length > 0 || (warnings.Length > 0 && not fsSource.IgnoreWarnings) then
            CompilationResult.Failure result
        else
            CompilationResult.Success result

    let private typecheckFSharp (fsSource: FSharpCompilationSource) : CompilationResult =
        match fsSource.Source with
        | _ -> typecheckFSharpSource fsSource

    let typecheck (cUnit: CompilationUnit) : CompilationResult =
        match cUnit with
        | FS fs -> typecheckFSharp fs
        | _ -> failwith "Typecheck only supports F#"

    let typecheckResults (cUnit: CompilationUnit) : FSharp.Compiler.CodeAnalysis.FSharpCheckFileResults =
        match cUnit with
        | FS fsSource ->
            let source = fsSource.Source.GetSourceText |> Option.defaultValue ""
            let fileName = fsSource.Source.ChangeExtension.GetSourceFileName

            let references =
                let outputDirectory =
                    match fsSource.OutputDirectory with
                    | Some di -> di
                    | None -> createTemporaryDirectory()
                let references = processReferences fsSource.References outputDirectory
                if references.IsEmpty then
                    Array.empty
                else
                    outputDirectory.Create()
                    // Note that only the references are relevant here
                    let compilation = Compilation.Compilation([], CompileOutput.Exe,Array.empty, TargetFramework.Current, references, None, None)
                    evaluateReferences outputDirectory fsSource.IgnoreWarnings compilation
                    |> fst

            let options =
                [|
                    yield! fsSource.Options |> Array.ofList
                    yield! references
                |]
            CompilerAssert.TypeCheck(options, fileName, source)
        | _ -> failwith "Typecheck only supports F#"

    let typecheckProject enablePartialTypeChecking useTransparentCompiler (cUnit: CompilationUnit) : FSharp.Compiler.CodeAnalysis.FSharpCheckProjectResults =
        match cUnit with
        | FS fsSource ->
            let options = fsSource.Options |> Array.ofList
            let sourceFiles =
                [| yield (fsSource.Source.GetSourceFileName, fsSource.Source.GetSourceText)
                   yield!
                    fsSource.AdditionalSources
                    |> List.map (fun source -> source.GetSourceFileName, source.GetSourceText) |]

            let getSourceText =
                let project = Map.ofArray sourceFiles
                fun (name: string) ->
                    Map.tryFind name project
                    |> Option.bind (Option.map SourceText.ofString)
                    |> async.Return

            let sourceFiles = Array.map fst sourceFiles

            CompilerAssert.TypeCheckProject(options, sourceFiles, getSourceText, enablePartialTypeChecking, useTransparentCompiler)
        | _ -> failwith "Typecheck only supports F#"

    let run (result: CompilationResult) : CompilationResult =
        match result with
        | CompilationResult.Failure f -> failwith (sprintf "Compilation should be successful in order to run.\n Errors: %A" (f.Diagnostics))
        | CompilationResult.Success s ->
            match s.OutputPath with
            | None -> failwith "Compilation didn't produce any output. Unable to run. (Did you forget to set output type to Exe?)"
            | Some p ->
                let isFsx =
                    match s.Compilation with
                    | FS fs ->
                        match fs.Source with
                        | SourceCodeFileKind.Fsx _ -> true
                        | _ -> false
                    | _ -> false
                let useShippedNetFSharpCore =
                    match s.Compilation with
                    | FS fs -> fs.TargetFramework = TargetFramework.FSharpCoreShippedNet
                    | _ -> false
                if useShippedNetFSharpCore then
                    File.Copy(TargetFrameworkUtil.shippedNetFSharpCorePath.Value, Path.Combine(Path.GetDirectoryName p, "FSharp.Core.dll"), overwrite = true)
                let output = CompilerAssert.ExecuteAndReturnResult (p, isFsx, s.Dependencies, useShippedNetFSharpCore)
                let executionResult = { s with Output = Some (ExecutionOutput output) }
                match output.Outcome with
                | Failure _ -> CompilationResult.Failure executionResult
                // Shipped-net runs execute a new process, so surface a non-zero exit code as failure (in-process runs keep prior behaviour).
                | ExitCode n when n <> 0 && useShippedNetFSharpCore -> CompilationResult.Failure executionResult
                | _  -> CompilationResult.Success executionResult

    let compileAndRun = compile >> run

    let compileExeAndRun = asExe >> compileAndRun

    let private processScriptResults fs (evalResult: Result<FsiValue option, exn>, err: FSharpDiagnostic[]) outputWritten errorsWritten =
        let perFileDiagnostics = err |> fromFSharpDiagnostic
        let diagnostics = perFileDiagnostics |> List.map snd
        let (errors, warnings) = partitionErrors diagnostics
        let result =
            { OutputPath   = None
              Dependencies = []
              Adjust       = 0
              Diagnostics  = if fs.IgnoreWarnings then errors else diagnostics
              PerFileErrors = perFileDiagnostics
              Output       = Some (EvalOutput ({Result = evalResult; StdOut = outputWritten; StdErr = errorsWritten}))
              Compilation  = FS fs }

        let evalError = match evalResult with Ok _ -> false | _ -> true
        if evalError || errors.Length > 0 || (warnings.Length > 0 && not fs.IgnoreWarnings) then
            CompilationResult.Failure result
        else
            CompilationResult.Success result


    let private evalFSharp (fs: FSharpCompilationSource) (script:FSharpScript) : CompilationResult =
        let source = fs.Source.GetSourceText |> Option.defaultWith fs.Source.LoadSourceText
        use capture = new TestConsole.ExecutionCapture()
        let result = script.Eval(source)
        let outputWritten, errorsWritten = capture.OutText, capture.ErrorText
        processScriptResults fs result outputWritten errorsWritten

    let private evalScriptFromDisk (fs: FSharpCompilationSource) (script:FSharpScript) : CompilationResult =

        let fileNames =
            (fs.Source :: fs.AdditionalSources)
            |> List.map (fun x -> x.GetSourceFileName)
            |> List.map (sprintf " @\"%s\"")
            |> String.Concat

        use capture = new TestConsole.ExecutionCapture()
        let result = script.Eval("#load " + fileNames)
        let outputWritten, errorsWritten = capture.OutText, capture.ErrorText
        processScriptResults fs result outputWritten errorsWritten

    let eval (cUnit: CompilationUnit) : CompilationResult =
        match cUnit with
        | FS fs ->
            let options = fs.Options |> Array.ofList
            use script = new FSharpScript(additionalArgs=options)
            evalFSharp fs script
        | _ -> failwith "Script evaluation is only supported for F#."

    let internal sessionCache =
        Collections.Concurrent.ConcurrentDictionary<Set<string> * LangVersion, FSharpScript>()

    let internal createSessionWithShadowedExit args version =
        let script = new FSharpScript(additionalArgs=args,quiet=true,langVersion=version)
        script.ApplyExitShadowing()
        script

    let getIsolatedSessionForEval args version =
        createSessionWithShadowedExit args version

    let getSessionForEval args version =
        let key = Set args, version
        match sessionCache.TryGetValue(key) with
        | true, script -> script
        | _ ->
            let script = createSessionWithShadowedExit args version
            sessionCache.TryAdd(key, script) |> ignore
            script

    let evalInSharedSession (script:FSharpScript) (cUnit: CompilationUnit)  : CompilationResult =
        match cUnit with
        | FS fs -> evalFSharp fs script
        | _ -> failwith "Script evaluation is only supported for F#."

    let evalScriptFromDiskInSharedSession (script:FSharpScript) (cUnit: CompilationUnit) : CompilationResult =
        match cUnit with
        | FS fs -> evalScriptFromDisk fs script
        | _ -> failwith "Script evaluation is only supported for F#."

    let runFsi (cUnit: CompilationUnit) : CompilationResult =
        match cUnit with
        | FS fs ->
            let source = fs.Source.GetSourceText |> Option.defaultWith fs.Source.LoadSourceText
            let name = fs.Name |> Option.defaultValue "unnamed"
            let options = fs.Options |> Array.ofList
            let outputDirectory =
                match fs.OutputDirectory with
                | Some di -> di
                | None -> createTemporaryDirectory()
            outputDirectory.Create()

            let references = processReferences fs.References outputDirectory
            let cmpl = Compilation.Create(fs.Source, fs.OutputType, options, fs.TargetFramework, references, name, outputDirectory)
            let _compilationRefs, _deps = evaluateReferences outputDirectory fs.IgnoreWarnings cmpl
            let options =
                let opts = new ResizeArray<string>(fs.Options)

                // For every built reference add a -I path so that fsi can find it easily
                for reference in references do
                    match reference with
                    | CompilationReference( cmpl, _) ->
                        match cmpl with
                        | Compilation(_sources, _outputType, _options, _targetFramework, _references, _name, outputDirectory) ->
                            if outputDirectory.IsSome then
                                opts.Add($"-I:\"{(outputDirectory.Value.FullName)}\"")
                    | _ -> ()
                opts.ToArray()
            let errors, stdOut, stdErr = CompilerAssert.RunScriptWithOptionsAndReturnResult options source

            let mkResult output =
              { OutputPath   = None
                Dependencies = []
                Adjust       = 0
                Diagnostics  = []
                PerFileErrors= []
                Output       = Some output
                Compilation  = cUnit }

            if errors.Count = 0 then
                let output =
                    ExecutionOutput { Outcome = NoExitCode; StdOut = stdOut; StdErr = stdErr }
                CompilationResult.Success (mkResult output)
            else
                let err = (errors |> String.concat "\n").Replace("\r\n","\n")
                let output =
                    ExecutionOutput {Outcome = NoExitCode; StdOut = String.Empty; StdErr = err }
                CompilationResult.Failure (mkResult output)

        | _ -> failwith "FSI running only supports F#."


    /// Turn our ErrorInfo back into a genuine FSharpDiagnostic
    let private toFSharpDiagnostic (ei: ErrorInfo) : FSharpDiagnostic =

        // extract severity and error number
        let (severity, code) =
            match ei.Error with
            | Error n       -> FSharpDiagnosticSeverity.Error,       n
            | Warning n     -> FSharpDiagnosticSeverity.Warning,     n
            | Information n -> FSharpDiagnosticSeverity.Info,        n
            | Hidden n      -> FSharpDiagnosticSeverity.Hidden,      n

        // Create exactly the diagnostic the compiler would have produced
        FSharpDiagnostic.Create(
            severity,
            ei.Message,
            code,
            ei.NativeRange,
            ei.SubCategory
        )

    let formatDiagnostic (diag: FSharpDiagnostic) : string =
        let filename = System.IO.Path.GetFileName diag.FileName
        let range = diag.Range
        let severity =
            match diag.Severity with
            | FSharpDiagnosticSeverity.Error -> "error"
            | FSharpDiagnosticSeverity.Warning -> "warning"
            | FSharpDiagnosticSeverity.Info -> "info"
            | FSharpDiagnosticSeverity.Hidden -> "hidden"

        // produce familiar compiler-style output
        $"{filename} ({range.StartLine},{range.StartColumn + 1})-({range.EndLine},{range.EndColumn + 1}) {diag.Subcategory} {severity} {diag.Message}"

    /// After compile, rebuild and print FSharpDiagnostic[] exactly as before,
    /// then diff against your existing .err.bsl files (few lines will shift).
    let verifyBaseline (cResult: CompilationResult) : CompilationResult =
        // 1) Grab the ErrorInfo list from the compilation result
        let errorInfos =
            match cResult with
            | CompilationResult.Success o
            | CompilationResult.Failure o -> o.Diagnostics

        // 2) Convert to FSharpDiagnostic[] and format with "%A"
        let formattedActual =
            errorInfos
            |> List.map toFSharpDiagnostic
            |> List.toArray
            |> Array.map formatDiagnostic
            |> String.concat "\n"
            |> normalizeNewlines

        // 3) Load the old baseline text
        let fsSource =
            match cResult with
            | CompilationResult.Success o
            | CompilationResult.Failure o ->
                match o.Compilation with
                | FS fs -> fs
                | _     -> failwith "verifyBaseline only supports F#"
        // 4) Compare or update
        checkBaseline formattedActual fsSource.Baseline.Value.FSBaseline.BslSource

        // 5) Return the original result for fluent chaining
        cResult

    let private doILCheck func (il: string list) result =
        match result with
        | CompilationResult.Success s ->
            match s.OutputPath with
            | None -> failwith "Operation didn't produce any output!"
            | Some p -> func p il
        | CompilationResult.Failure f -> failwith $"Result should be \"Success\" in order to get IL. Failure: {Environment.NewLine}{f}"

    let verifyILContains expected result : CompilationResult =
        match result with
        | CompilationResult.Success s ->
            match s.OutputPath with
            | None -> failwith "Operation didn't produce any output!"
            | Some p ->
                match ILChecker.verifyILAndReturnActual [] p expected with
                | true, _, _ -> result
                | false, errorMsg, _actualIL -> failwith $"IL verification failed:\n{errorMsg}"
        | CompilationResult.Failure f ->
            printfn "Failure:"
            printfn $"{f}"
            failwith $"Result should be \"Success\" in order to get IL."

    let verifyIL = doILCheck ILChecker.checkIL

    let verifyILPresent = doILCheck ILChecker.checkILPresent

    let verifyILNotPresent = doILCheck ILChecker.checkILNotPresent

    /// Verifies that the compiled assembly contains an assembly reference whose name starts with the given prefix.
    let verifyAssemblyReference (prefix: string) (result: CompilationResult) : CompilationResult =
        match result with
        | CompilationResult.Success s ->
            match s.OutputPath with
            | None -> failwith "Operation didn't produce any output!"
            | Some p ->
                let bytes = File.ReadAllBytes(p)
                use peReader = new PEReader(bytes.ToImmutableArray())
                let mdReader = peReader.GetMetadataReader()
                let refs =
                    [ for h in mdReader.AssemblyReferences do
                        mdReader.GetString(mdReader.GetAssemblyReference(h).Name) ]
                if refs |> List.exists (fun name -> name.StartsWith(prefix, StringComparison.Ordinal)) then
                    result
                else
                    failwith $"Expected assembly reference starting with '{prefix}'. Found: %A{refs}"
        | CompilationResult.Failure f ->
            printfn "Failure:"
            printfn $"{f}"
            failwith "Result should be \"Success\" in order to verify assembly references."

    let verifyILBinary (il: string list) (dll: string)= ILChecker.checkIL dll il

    let private verifyFSILBaseline (baseline: Baseline) (result: CompilationOutput) : unit =
        match result.OutputPath with
        | None -> failwith "Operation didn't produce any output!"
        | Some p ->
            let expectedIL =
                match baseline.ILBaseline.Content with
                | Some b -> b
                | None ->  String.Empty
            let success, errorMsg, actualIL = ILChecker.verifyILAndReturnActual [] p [expectedIL]

            let compare _ _ = if success then None else Some errorMsg
            checkBaselineWith compare actualIL baseline.ILBaseline.BslSource

    let verifyILBaseline (compilationResult: CompilationResult) : CompilationResult =
        match compilationResult with
        | CompilationResult.Success output ->
            match output.Compilation with
            | FS fs ->
                match fs.Baseline with
                | Some baseline ->
                    verifyFSILBaseline baseline output
                    compilationResult
                | None ->
                    failwith "verifyILBaselineResult: No baseline attached to the F# source."
            | _ -> failwith "verifyILBaselineResult: Only F# CompilationResult supported."
        | CompilationResult.Failure f ->
            match f.Compilation with
            | FS _ -> compilationResult
            | _ -> failwith "verifyILBaselineResult: Only F# CompilationResult supported."

    let verifyBaselines = verifyBaseline >> verifyILBaseline

    let normalizeNewlines output =
        let regex = new Regex("(\r\n|\r|\n)", RegexOptions.Singleline ||| RegexOptions.ExplicitCapture)
        let result = regex.Replace(output, System.Environment.NewLine)
        result

    let regexStrip output pattern flags =
        let regex = new Regex(pattern, flags)
        let result = regex.Replace(output, "")
        result

    let stripEnvironment output =
        let pattern = @"(---------------------------------------------------------------(\r\n|\r|\n)).*(\n---------------------------------------------------------------(\r\n|\r|\n))"
        let result = regexStrip output pattern (RegexOptions.Singleline ||| RegexOptions.ExplicitCapture)
        result

    let stripVersion output =
        let pattern = @"(Microsoft \(R\) (.*) version (.*) F# (.*))"
        let result = regexStrip output pattern (RegexOptions.Multiline ||| RegexOptions.ExplicitCapture)
        result

    let getOutput (cResult: CompilationResult) : string option =
        let result =
            match cResult  with
            | CompilationResult.Failure f -> failwith $"Build failure: {f}"
            | CompilationResult.Success output ->
                match output.Output with
                | Some (EvalOutput _) -> None
                | Some (ExecutionOutput eo) ->
                    match eo.StdOut with
                    | null -> None
                    | output -> Some (stripVersion (stripEnvironment (normalizeNewlines output)))
                | None -> None
        result

    let verifyOutput (expected: string) (cResult: CompilationResult) : CompilationResult =
        match getOutput cResult with
        | None -> cResult
        | Some actual ->
            let expected = stripVersion (normalizeNewlines expected)
            if expected <> actual then
                failwith $"""Output does not match expected:{Environment.NewLine}{expected}{Environment.NewLine}Actual:{Environment.NewLine}{actual}{Environment.NewLine}"""
            else
                cResult

    let verifyOutputWithBaseline path =
        verifyOutput (File.ReadAllText(path).Replace(@"\r\n", Environment.NewLine))

    let verifyOutputContains (expected: string array) (cResult: CompilationResult) : CompilationResult =
        match getOutput cResult with
        | None -> cResult
        | Some actual ->
            for item in expected do
                if not(actual.Contains(item)) then
                    failwith $"""Output does not match expected:{Environment.NewLine}{item}{Environment.NewLine}Actual:{Environment.NewLine}{actual}{Environment.NewLine}"""
            cResult

    let verifyNotInOutput (expected: string) (cResult: CompilationResult) : CompilationResult =
        match getOutput cResult with
        | None -> cResult
        | Some actual ->
            if actual.Contains(expected) then
                failwith $"""Output should not contain:{Environment.NewLine}{expected}{Environment.NewLine}Actual:{Environment.NewLine}{actual}{Environment.NewLine}"""
            else
                cResult

    type ImportScope = { Kind: ImportDefinitionKind; Name: string }

    type PdbVerificationOption =
    | VerifyImportScopes of ImportScope list list
    | VerifySequencePoints of (Line * Col * Line * Col) list
    | VerifyMethodSequencePoints of methodName: string * expectedPoints: (Line * Col * Line * Col) list
    /// All sequence points of a method in IL order, with the file name of each point's document.
    /// A hidden point has the span (0xfeefee, 0) - (0xfeefee, 0).
    | VerifyMethodSequencePointDocuments of methodName: string * expectedPoints: (string * Line * Col * Line * Col) list
    | VerifyMethodSequencePointsInRange of methodName: string * startLine: Line * endLine: Line
    | VerifyDocuments of string list
    | VerifySequencePointsInSameMethod of lines: Line list
    | VerifyNoDebuggerHiddenOnMethodWithLine of line: Line
    | VerifyRuntimeAsyncMethodSequencePointsInSource of sourceFileName: string * startLine: int * endLine: int
    | Dummy of unit

    let private verifyPdbFormat (reader: MetadataReader) compilationType =
        if reader.MetadataVersion <> "PDB v1.0" then
            failwith $"Invalid PDB file version. Expected: \"PDB v1.0\"; Got {reader.MetadataVersion}"

        if reader.MetadataKind <> MetadataKind.Ecma335 then
            failwith $"Invalid metadata kind detected. Expected {MetadataKind.Ecma335}; Got {reader.MetadataKind}"

        // This should not happen, just a sanity check:
        if reader.IsAssembly then
            failwith $"Unexpected PDB type, expected `IsAssembly` to be `false`."

        let shouldHaveEntryPoint = (compilationType = CompileOutput.Exe)

        // Sanity check, we want to verify, that Entrypoint is non-nil, if we are building "Exe" target.
        if reader.DebugMetadataHeader.EntryPoint.IsNil && shouldHaveEntryPoint then
            failwith $"EntryPoint expected to be {shouldHaveEntryPoint}, but was {reader.DebugMetadataHeader.EntryPoint.IsNil}"

    let private verifyPdbImportTables (reader: MetadataReader) (scopes: ImportScope list list) =
        // There always should be 2 import scopes - 1 empty "root" one, and one flattened table of imports for current scope.
        if reader.ImportScopes.Count < 2 then
            failwith $"Expected to have at least 2 import scopes, but found {reader.ImportScopes.Count}."

        // Sanity check: explicitly test that first import scope is indeed an empty one (i.e. there are no imports).
        let rootScope = reader.ImportScopes.ToImmutableArray().Item(0) |> reader.GetImportScope

        let rootScopeImportsLength = rootScope.GetImports().ToImmutableArray().Length

        if rootScopeImportsLength <> 0 then
            failwith $"Expected root scope to have 0 imports, but got {rootScopeImportsLength}."

        let pdbScopes = [ for import in reader.ImportScopes -> reader.GetImportScope import ] |> List.skip 1 |> List.rev

        if pdbScopes.Length <> scopes.Length then
            failwith $"Expected import scopes amount is {scopes.Length}, but got {pdbScopes.Length}."

        for (pdbScope, expectedScope) in List.zip pdbScopes scopes do
            let imports = [ for import in pdbScope.GetImports() ->
                            match import.Kind with
                            | ImportDefinitionKind.ImportNamespace ->
                                let targetNamespaceBlob = import.TargetNamespace
                                let targetNamespaceBytes = reader.GetBlobBytes(targetNamespaceBlob)
                                let name = Encoding.UTF8.GetString(targetNamespaceBytes, 0, targetNamespaceBytes.Length)
                                Some { Kind = import.Kind; Name = name }
                            | _ -> None ] |> List.filter Option.isSome |> List.map Option.get

            if expectedScope.Length <> imports.Length then
                failwith $"Expected imports amount is {expectedScope.Length}, but got {imports.Length}\nExpected:\n%A{expectedScope}\nActual:%A{imports}"

            if expectedScope <> imports then
                failwith $"Expected imports are different from PDB.\nExpected:\n%A{expectedScope}\nActual:%A{imports}"

    let private getMethodDebugInfos (assemblyReader: MetadataReader) (pdbReader: MetadataReader) =
        [ for typeDefHandle in assemblyReader.TypeDefinitions do
            let td = assemblyReader.GetTypeDefinition typeDefHandle
            let typeName = assemblyReader.GetString td.Name
            for methodHandle in td.GetMethods() do
                let md = assemblyReader.GetMethodDefinition methodHandle
                let methodName = assemblyReader.GetString md.Name
                let rowNumber = System.Reflection.Metadata.Ecma335.MetadataTokens.GetRowNumber methodHandle
                let debugInfoHandle = System.Reflection.Metadata.Ecma335.MetadataTokens.MethodDebugInformationHandle rowNumber
                let debugInfo = pdbReader.GetMethodDebugInformation debugInfoHandle
                yield typeName, methodName, methodHandle, debugInfo ]

    let private namedMethodDebugInfos (assemblyPath: string) (pdbReader: MetadataReader) (methodName: string) =
        use peStream = File.OpenRead(assemblyPath)
        use peReader = new PEReader(peStream)
        let methods =
            getMethodDebugInfos (peReader.GetMetadataReader()) pdbReader
            |> List.filter (fun (_, name, _, _) -> name = methodName)

        if methods.IsEmpty then
            failwith (sprintf "Method '%s' not found in assembly '%s'" methodName assemblyPath)

        methods

    let private getMethodSequencePoints (assemblyPath: string) (pdbReader: MetadataReader) (methodName: string) =
        let methods = namedMethodDebugInfos assemblyPath pdbReader methodName

        [ for _, _, _, debugInfo in methods do
            yield!
                debugInfo.GetSequencePoints()
                |> Seq.filter (fun sp -> not sp.IsHidden)
                |> Seq.sortBy (fun sp -> sp.Offset)
                |> Seq.map (fun sp -> (Line sp.StartLine, Col sp.StartColumn, Line sp.EndLine, Col sp.EndColumn))
                |> Seq.toList ]

    let private verifyMethodSequencePoints (assemblyPath: string) (reader: MetadataReader) (methodName: string) (expectedSequencePoints: (Line * Col * Line * Col) list) =
        let actualPoints = getMethodSequencePoints assemblyPath reader methodName
        if actualPoints <> expectedSequencePoints then
            failwith (sprintf "Expected method '%s' sequence points are different from PDB.\nExpected: %A\nActual: %A" methodName expectedSequencePoints actualPoints)

    let private verifyMethodSequencePointDocuments (assemblyPath: string) (pdbReader: MetadataReader) (methodName: string) (expectedPoints: (string * Line * Col * Line * Col) list) =
        let methods = namedMethodDebugInfos assemblyPath pdbReader methodName

        let actualPoints =
            [ for _, _, _, debugInfo in methods do
                for sp in debugInfo.GetSequencePoints() do
                    let document = Path.GetFileName(pdbReader.GetString (pdbReader.GetDocument sp.Document).Name)
                    yield (document, Line sp.StartLine, Col sp.StartColumn, Line sp.EndLine, Col sp.EndColumn) ]

        if actualPoints <> expectedPoints then
            failwith (sprintf "Expected method '%s' sequence point documents are different from PDB.\nExpected: %A\nActual: %A" methodName expectedPoints actualPoints)

    let private verifyMethodSequencePointsInRange (assemblyPath: string) (reader: MetadataReader) (methodName: string) (Line startLine) (Line endLine) =
        let actualPoints = getMethodSequencePoints assemblyPath reader methodName
        let outOfRange =
            actualPoints
            |> List.filter (fun (Line sl, _, Line el, _) -> sl < startLine || el > endLine)
        if not outOfRange.IsEmpty then
            failwith (sprintf "Method '%s' has sequence points outside range [%d-%d]:\n%A\nAll points: %A" methodName startLine endLine outOfRange actualPoints)
        if actualPoints.IsEmpty then
            failwith (sprintf "Method '%s' has no non-hidden sequence points" methodName)

    let private verifyRuntimeAsyncMethodSequencePointsInSource
        (assemblyPath: string)
        (pdbReader: MetadataReader)
        (sourceFileName: string)
        (startLine: int)
        (endLine: int)
        =
        use peStream = File.OpenRead(assemblyPath)
        use peReader = new PEReader(peStream)
        let assemblyReader = peReader.GetMetadataReader()
        let asyncBit = 0x2000

        let methods =
            getMethodDebugInfos assemblyReader pdbReader
            |> List.choose (fun (typeName, methodName, methodHandle, debugInfo) ->
                let method = assemblyReader.GetMethodDefinition methodHandle
                let isRuntimeAsync = (int method.ImplAttributes &&& asyncBit) <> 0

                let points =
                    debugInfo.GetSequencePoints()
                    |> Seq.filter (fun point -> not point.IsHidden)
                    |> Seq.toList

                let hasSourcePoint =
                    points
                    |> List.exists (fun point ->
                        let document = pdbReader.GetDocument point.Document
                        let documentName = pdbReader.GetString document.Name
                        String.Equals(Path.GetFileName(documentName), sourceFileName, StringComparison.OrdinalIgnoreCase)
                        && point.StartLine >= startLine
                        && point.EndLine <= endLine)

                if isRuntimeAsync && hasSourcePoint then
                    Some(typeName, methodName, points)
                else
                    None)

        if methods.Length <> 1 then
            let names = methods |> List.map (fun (typeName, methodName, _) -> $"{typeName}.{methodName}")
            failwith $"Expected exactly one runtime-async method with a point in {sourceFileName}:{startLine}-{endLine}, found {methods.Length}: {names}"

        let typeName, methodName, points = methods.Head

        let invalidPoints =
            points
            |> List.filter (fun point ->
                let document = pdbReader.GetDocument point.Document
                let documentName = pdbReader.GetString document.Name

                not (
                    String.Equals(Path.GetFileName(documentName), sourceFileName, StringComparison.OrdinalIgnoreCase)
                    && point.StartLine >= startLine
                    && point.EndLine <= endLine
                ))

        if not invalidPoints.IsEmpty then
            let actual =
                invalidPoints
                |> List.map (fun point ->
                    let document = pdbReader.GetDocument point.Document
                    let documentName = pdbReader.GetString document.Name
                    $"{Path.GetFileName(documentName)}:{point.StartLine},{point.StartColumn}-{point.EndLine},{point.EndColumn}")
                |> String.concat "; "

            failwith
                $"Runtime-async method {typeName}.{methodName} has sequence points outside {sourceFileName}:{startLine}-{endLine}: {actual}"

    let private verifySequencePoints (reader: MetadataReader) expectedSequencePoints =
        let sequencePoints =
            [ for sp in reader.MethodDebugInformation do
                let mdi = reader.GetMethodDebugInformation sp
                yield! mdi.GetSequencePoints() ]
            |> List.sortBy (fun sp -> sp.StartLine)
            |> List.map (fun sp -> (Line sp.StartLine, Col sp.StartColumn, Line sp.EndLine, Col sp.EndColumn) )

        if sequencePoints <> expectedSequencePoints then
            failwith $"Expected sequence points are different from PDB.\nExpected: %A{expectedSequencePoints}\nActual: %A{sequencePoints}"

    let private verifyDocuments (reader: MetadataReader) expectedDocuments =
        let documents =
            [ for doc in reader.Documents do
                if not doc.IsNil then
                    let di = reader.GetDocument doc
                    let nmh = di.Name
                    if not nmh.IsNil then
                        let name = reader.GetString nmh
                        name ]
            |> List.sort

        let expectedDocuments = expectedDocuments |> List.sort

        if documents <> expectedDocuments then
            failwith $"Expected documents are different from PDB.\nExpected: %A{expectedDocuments}\nActual: %A{documents}"

    let private verifySequencePointsInSameMethod (assemblyPath: string) (pdbReader: MetadataReader) (lines: Line list) =
        use peStream = File.OpenRead(assemblyPath)
        use peReader = new PEReader(peStream)
        let assemblyReader = peReader.GetMetadataReader()

        // Build a map: line -> list of (typeName, methodName) that have a non-hidden SP covering that line
        let lineToMethods =
            [ for typeDef in assemblyReader.TypeDefinitions do
                let td = assemblyReader.GetTypeDefinition(typeDef)
                let typeName = assemblyReader.GetString(td.Name)
                for methodHandle in td.GetMethods() do
                    let md = assemblyReader.GetMethodDefinition(methodHandle)
                    let methodName = assemblyReader.GetString(md.Name)
                    let rowNumber = Ecma335.MetadataTokens.GetRowNumber(methodHandle)
                    let debugInfoHandle = Ecma335.MetadataTokens.MethodDebugInformationHandle(rowNumber)
                    let debugInfo = pdbReader.GetMethodDebugInformation(debugInfoHandle)
                    for sp in debugInfo.GetSequencePoints() do
                        if not sp.IsHidden then
                            for (Line targetLine) in lines do
                                if sp.StartLine <= targetLine && sp.EndLine >= targetLine then
                                    yield (targetLine, sprintf "%s.%s" typeName methodName) ]
            |> List.groupBy fst
            |> List.map (fun (line, entries) -> (line, entries |> List.map snd |> List.distinct))

        // Check all requested lines are found
        let missingLines = lines |> List.filter (fun (Line l) -> lineToMethods |> List.exists (fun (ln, _) -> ln = l) |> not)
        if not missingLines.IsEmpty then
            let allMethodInfo =
                [ for typeDef in assemblyReader.TypeDefinitions do
                    let td = assemblyReader.GetTypeDefinition(typeDef)
                    let typeName = assemblyReader.GetString(td.Name)
                    for methodHandle in td.GetMethods() do
                        let md = assemblyReader.GetMethodDefinition(methodHandle)
                        let methodName = assemblyReader.GetString(md.Name)
                        let rowNumber = Ecma335.MetadataTokens.GetRowNumber(methodHandle)
                        let debugInfoHandle = Ecma335.MetadataTokens.MethodDebugInformationHandle(rowNumber)
                        let debugInfo = pdbReader.GetMethodDebugInformation(debugInfoHandle)
                        let pts = debugInfo.GetSequencePoints() |> Seq.filter (fun sp -> not sp.IsHidden) |> Seq.toList
                        if pts.Length > 0 then
                            let ptStrs = pts |> List.map (fun sp -> sprintf "L%d,C%d-L%d,C%d" sp.StartLine sp.StartColumn sp.EndLine sp.EndColumn)
                            yield sprintf "  %s.%s: %s" typeName methodName (String.concat "; " ptStrs) ]
            failwith (sprintf "Lines %A have NO non-hidden sequence points.\nAll methods with SPs:\n%s" missingLines (String.concat "\n" allMethodInfo))

        // Check all lines map to the SAME method
        let allMethods = lineToMethods |> List.collect snd |> List.distinct
        if allMethods.Length > 1 then
            let detail = lineToMethods |> List.map (fun (l, ms) -> sprintf "  Line %d -> %s" l (String.concat ", " ms)) |> String.concat "\n"
            failwith (sprintf "Sequence points for lines are in DIFFERENT methods (expected all in same method):\n%s" detail)

    let private verifyNoDebuggerHiddenOnMethodWithLine (assemblyPath: string) (pdbReader: MetadataReader) (Line targetLine) =
        use peStream = File.OpenRead(assemblyPath)
        use peReader = new PEReader(peStream)
        let assemblyReader = peReader.GetMetadataReader()

        let jmcSuppressingAttrs = [
            "System.Runtime.CompilerServices.CompilerGeneratedAttribute"
            "System.Diagnostics.DebuggerNonUserCodeAttribute"
            "System.Diagnostics.DebuggerHiddenAttribute"
        ]

        let methodsWithLine =
            [ for typeDef in assemblyReader.TypeDefinitions do
                let td = assemblyReader.GetTypeDefinition(typeDef)
                let typeName = assemblyReader.GetString(td.Name)
                for methodHandle in td.GetMethods() do
                    let md = assemblyReader.GetMethodDefinition(methodHandle)
                    let methodName = assemblyReader.GetString(md.Name)
                    let rowNumber = Ecma335.MetadataTokens.GetRowNumber(methodHandle)
                    let debugInfoHandle = Ecma335.MetadataTokens.MethodDebugInformationHandle(rowNumber)
                    let debugInfo = pdbReader.GetMethodDebugInformation(debugInfoHandle)
                    let hasLine = debugInfo.GetSequencePoints() |> Seq.exists (fun sp -> not sp.IsHidden && sp.StartLine <= targetLine && sp.EndLine >= targetLine)
                    if hasLine then
                        // Check method attributes
                        let methodAttrs =
                            [ for cah in md.GetCustomAttributes() do
                                let ca = assemblyReader.GetCustomAttribute(cah)
                                match ca.Constructor.Kind with
                                | HandleKind.MemberReference ->
                                    let mr = assemblyReader.GetMemberReference(System.Reflection.Metadata.MemberReferenceHandle.op_Explicit ca.Constructor)
                                    let declType = mr.Parent
                                    match declType.Kind with
                                    | HandleKind.TypeReference ->
                                        let tr = assemblyReader.GetTypeReference(System.Reflection.Metadata.TypeReferenceHandle.op_Explicit declType)
                                        let ns = assemblyReader.GetString(tr.Namespace)
                                        let name = assemblyReader.GetString(tr.Name)
                                        yield sprintf "%s.%s" ns name
                                    | _ -> ()
                                | _ -> () ]
                        // Check containing type attributes
                        let typeAttrs =
                            [ for cah in td.GetCustomAttributes() do
                                let ca = assemblyReader.GetCustomAttribute(cah)
                                match ca.Constructor.Kind with
                                | HandleKind.MemberReference ->
                                    let mr = assemblyReader.GetMemberReference(System.Reflection.Metadata.MemberReferenceHandle.op_Explicit ca.Constructor)
                                    let declType = mr.Parent
                                    match declType.Kind with
                                    | HandleKind.TypeReference ->
                                        let tr = assemblyReader.GetTypeReference(System.Reflection.Metadata.TypeReferenceHandle.op_Explicit declType)
                                        let ns = assemblyReader.GetString(tr.Namespace)
                                        let name = assemblyReader.GetString(tr.Name)
                                        yield sprintf "%s.%s" ns name
                                    | _ -> ()
                                | _ -> () ]
                        let isSpecialName = md.Attributes.HasFlag(System.Reflection.MethodAttributes.SpecialName)
                        yield (typeName, methodName, methodAttrs, typeAttrs, isSpecialName) ]

        if methodsWithLine.IsEmpty then
            failwith (sprintf "No method has a sequence point at line %d" targetLine)

        let problems = ResizeArray<string>()
        for (typeName, methodName, methodAttrs, typeAttrs, isSpecialName) in methodsWithLine do
            let getShortName (s: string) = let idx = s.LastIndexOf('.') in if idx >= 0 then s.Substring(idx + 1) else s
            let badMethodAttrs = methodAttrs |> List.filter (fun a -> jmcSuppressingAttrs |> List.exists (fun j -> a.Contains(getShortName j)))
            let badTypeAttrs = typeAttrs |> List.filter (fun a -> jmcSuppressingAttrs |> List.exists (fun j -> a.Contains(getShortName j)))
            if not badMethodAttrs.IsEmpty then
                problems.Add(sprintf "Method %s.%s has JMC-suppressing attrs: %A" typeName methodName badMethodAttrs)
            if not badTypeAttrs.IsEmpty then
                problems.Add(sprintf "Type %s containing method %s has JMC-suppressing attrs: %A" typeName methodName badTypeAttrs)
            if isSpecialName then
                problems.Add(sprintf "Method %s.%s has .specialname flag (may affect JMC)" typeName methodName)
            // Report for informational purposes
            if typeName.Contains("StartupCode") || typeName.Contains("$") then
                problems.Add(sprintf "Method %s.%s is in a $-prefixed/StartupCode type (may affect JMC heuristics)" typeName methodName)

        if problems.Count > 0 then
            failwith (sprintf "H4/JMC issues found for line %d:\n%s" targetLine (String.concat "\n" (problems |> Seq.toList)))

    let private verifyPdbOptions optOutputPath reader options =
        let outputPath = Path.GetDirectoryName(optOutputPath |> Option.defaultValue ".")
        for option in options do
            match option with
            | VerifyImportScopes scopes -> verifyPdbImportTables reader scopes
            | VerifySequencePoints sp -> verifySequencePoints reader sp
            | VerifyMethodSequencePoints(methodName, sp) ->
                verifyMethodSequencePoints (optOutputPath |> Option.defaultValue "") reader methodName sp
            | VerifyMethodSequencePointDocuments(methodName, points) ->
                verifyMethodSequencePointDocuments (optOutputPath |> Option.defaultValue "") reader methodName points
            | VerifyMethodSequencePointsInRange(methodName, startLine, endLine) ->
                verifyMethodSequencePointsInRange (optOutputPath |> Option.defaultValue "") reader methodName startLine endLine
            | VerifyDocuments docs -> verifyDocuments reader (docs |> List.map(fun doc -> Path.Combine(outputPath, doc)))
            | VerifySequencePointsInSameMethod lines ->
                verifySequencePointsInSameMethod (optOutputPath |> Option.defaultValue "") reader lines
            | VerifyNoDebuggerHiddenOnMethodWithLine line ->
                verifyNoDebuggerHiddenOnMethodWithLine (optOutputPath |> Option.defaultValue "") reader line
            | VerifyRuntimeAsyncMethodSequencePointsInSource(sourceFileName, startLine, endLine) ->
                verifyRuntimeAsyncMethodSequencePointsInSource
                    (optOutputPath |> Option.defaultValue "")
                    reader
                    sourceFileName
                    startLine
                    endLine
            | _ -> failwith $"Unknown verification option: {option.ToString()}"

    module private Il =
        // Keyed by the encoded opcode value: one-byte ops as 0x00-0xFF, two-byte (0xFE-prefixed) as 0xFExx.
        let private opsByValue =
            dict [ for f in typeof<OpCodes>.GetFields(BindingFlags.Public ||| BindingFlags.Static) do
                       match f.GetValue null with
                       | :? OpCode as op -> yield (int op.Value &&& 0xffff), op
                       | _ -> () ]

        // TypeDef/TypeRef names; "" for anything else (e.g. TypeSpec).
        let private declaringTypeName qualified (mdReader: MetadataReader) (handle: EntityHandle) =
            if handle.IsNil then ""
            else
                let row = MetadataTokens.GetRowNumber handle
                let name (ns: StringHandle) (nm: StringHandle) =
                    let ns, nm = mdReader.GetString ns, mdReader.GetString nm
                    if qualified && ns <> "" then ns + "." + nm else nm
                match handle.Kind with
                | HandleKind.TypeDefinition ->
                    let td = mdReader.GetTypeDefinition(MetadataTokens.TypeDefinitionHandle row)
                    name td.Namespace td.Name
                | HandleKind.TypeReference ->
                    let tr = mdReader.GetTypeReference(MetadataTokens.TypeReferenceHandle row)
                    name tr.Namespace tr.Name
                | _ -> ""

        let rec private tokenName qualified (mdReader: MetadataReader) (token: int) =
            let handle = MetadataTokens.EntityHandle token
            let row = MetadataTokens.GetRowNumber handle
            // Qualify members with their declaring type so closure/continuation creation is visible.
            let qualify ty nm = if ty = "" then nm else ty + "::" + nm
            match handle.Kind with
            | HandleKind.MethodDefinition ->
                let md = mdReader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle row)
                qualify (declaringTypeName qualified mdReader (TypeDefinitionHandle.op_Implicit (md.GetDeclaringType()))) (mdReader.GetString md.Name)
            | HandleKind.MemberReference ->
                let mr = mdReader.GetMemberReference(MetadataTokens.MemberReferenceHandle row)
                qualify (declaringTypeName qualified mdReader mr.Parent) (mdReader.GetString mr.Name)
            | HandleKind.FieldDefinition ->
                let fd = mdReader.GetFieldDefinition(MetadataTokens.FieldDefinitionHandle row)
                qualify (declaringTypeName qualified mdReader (TypeDefinitionHandle.op_Implicit (fd.GetDeclaringType()))) (mdReader.GetString fd.Name)
            | HandleKind.TypeReference -> mdReader.GetString (mdReader.GetTypeReference(MetadataTokens.TypeReferenceHandle row)).Name
            | HandleKind.TypeDefinition -> mdReader.GetString (mdReader.GetTypeDefinition(MetadataTokens.TypeDefinitionHandle row)).Name
            | HandleKind.MethodSpecification -> tokenName qualified mdReader (MetadataTokens.GetToken (mdReader.GetMethodSpecification(MetadataTokens.MethodSpecificationHandle row)).Method)
            | _ -> sprintf "0x%08x" token

        let decodeMethodILWithNames qualified (mdReader: MetadataReader) (bytes: byte[]) =
            [ let mutable pos = 0
              while pos < bytes.Length do
                  let offset = pos
                  let b0 = int bytes.[pos]
                  pos <- pos + 1
                  let key = if b0 = 0xFE then (let b1 = int bytes.[pos] in pos <- pos + 1; 0xFE00 ||| b1) else b0
                  let op = opsByValue.[key]
                  let operand = pos
                  let next size = pos <- operand + size
                  let text =
                      match op.OperandType with
                      | OperandType.InlineNone -> next 0; ""
                      | OperandType.ShortInlineBrTarget -> next 1; sprintf " IL_%04x" (operand + 1 + int (sbyte bytes.[operand]))
                      | OperandType.InlineBrTarget -> next 4; sprintf " IL_%04x" (operand + 4 + BitConverter.ToInt32(bytes, operand))
                      | OperandType.ShortInlineI -> next 1; sprintf " %d" (sbyte bytes.[operand])
                      | OperandType.InlineI -> next 4; sprintf " %d" (BitConverter.ToInt32(bytes, operand))
                      | OperandType.InlineI8 -> next 8; sprintf " %d" (BitConverter.ToInt64(bytes, operand))
                      | OperandType.ShortInlineR -> next 4; sprintf " %f" (BitConverter.ToSingle(bytes, operand))
                      | OperandType.InlineR -> next 8; sprintf " %f" (BitConverter.ToDouble(bytes, operand))
                      | OperandType.ShortInlineVar -> next 1; sprintf " %d" (int bytes.[operand])
                      | OperandType.InlineVar -> next 2; sprintf " %d" (int (BitConverter.ToUInt16(bytes, operand)))
                      | OperandType.InlineString -> next 4; sprintf " \"%s\"" (mdReader.GetUserString(MetadataTokens.UserStringHandle(BitConverter.ToInt32(bytes, operand))))
                      | OperandType.InlineSwitch -> next (4 + 4 * BitConverter.ToInt32(bytes, operand)); sprintf " (%d targets)" (BitConverter.ToInt32(bytes, operand))
                      | _ -> next 4; " " + tokenName qualified mdReader (BitConverter.ToInt32(bytes, operand))
                  yield offset, op.Name + text ]

        let decodeMethodIL mdReader bytes = decodeMethodILWithNames false mdReader bytes

    let verifyRuntimeAsyncExceptionRegions (expectedMethods: (string * bool) list) (result: CompilationResult) =
        let assemblyPath =
            match result with
            | CompilationResult.Success r -> r.OutputPath |> Option.defaultWith (fun () -> failwith "Compilation produced no output.")
            | CompilationResult.Failure f -> failwith $"Compilation failed: {f}"

        use stream = File.OpenRead assemblyPath
        use peReader = new PEReader(stream)
        let reader = peReader.GetMetadataReader()
        let inspected = Collections.Generic.Dictionary<string, bool>(StringComparer.Ordinal)
        let problems = ResizeArray<string>()
        for handle in reader.MethodDefinitions do
            let method = reader.GetMethodDefinition handle
            if method.RelativeVirtualAddress <> 0 then
                let declaringType = reader.GetTypeDefinition(method.GetDeclaringType())
                let name = $"{reader.GetString declaringType.Name}::{reader.GetString method.Name}"
                let body = peReader.GetMethodBody method.RelativeVirtualAddress
                let inHandler offset (region: ExceptionRegion) =
                    region.HandlerOffset <= offset && offset < region.HandlerOffset + region.HandlerLength
                let mutable hasAwait = false
                for offset, instruction in Il.decodeMethodILWithNames true reader (body.GetILBytes()) do
                    let isSuspension =
                        match instruction with
                        | "call System.Runtime.CompilerServices.AsyncHelpers::Await"
                        | "call System.Runtime.CompilerServices.AsyncHelpers::AwaitAwaiter"
                        | "call System.Runtime.CompilerServices.AsyncHelpers::UnsafeAwaitAwaiter" -> true
                        | _ -> false
                    hasAwait <- hasAwait || isSuspension
                    let orphan =
                        instruction = "rethrow"
                        && not (body.ExceptionRegions |> Seq.exists (fun region ->
                            (region.Kind = ExceptionRegionKind.Catch || region.Kind = ExceptionRegionKind.Filter)
                            && inHandler offset region))
                    let forbiddenAwait =
                        isSuspension
                        && (body.ExceptionRegions |> Seq.exists (fun region ->
                            inHandler offset region
                            || (region.Kind = ExceptionRegionKind.Filter && region.FilterOffset <= offset && offset < region.HandlerOffset)))
                    if orphan || forbiddenAwait then
                        let reason = if orphan then "orphan rethrow" else "suspension in exception handler/filter"
                        let regions =
                            body.ExceptionRegions
                            |> Seq.map (fun r -> r.Kind, r.TryOffset, r.TryLength, r.HandlerOffset, r.HandlerLength, r.FilterOffset)
                            |> Seq.toList
                        problems.Add($"{name}: {reason} at IL_%04x{offset}; regions (kind, try offset/length, handler offset/length, filter offset): %A{regions}")
                inspected.[name] <- hasAwait && (int method.ImplAttributes &&& 0x2000) <> 0
        for name, requiresAwait in expectedMethods do
            match inspected.TryGetValue name with
            | false, _ -> problems.Add($"Missing probe method body: {name}")
            | true, false when requiresAwait -> problems.Add($"Missing runtime-async body with suspension in {name}")
            | _ -> ()
        if problems.Count <> 0 then
            failwith (String.concat "\n" problems)
        result

    let private formatSequencePoints (source: string) (assemblyPath: string) (pdbReader: MetadataReader) =
        let normalizedSource = source.Replace("\r\n", "\n").Replace("\r", "\n")
        let lines = normalizedSource.Split('\n')

        let textOf (sp: SequencePoint) =
            let sb = StringBuilder()
            for lineNo in sp.StartLine .. sp.EndLine do
                if lineNo >= 1 && lineNo <= lines.Length then
                    let line = lines.[lineNo - 1]
                    let startCol = if lineNo = sp.StartLine then sp.StartColumn - 1 else 0
                    let endCol = if lineNo = sp.EndLine then sp.EndColumn - 1 else line.Length
                    let startCol = max 0 (min startCol line.Length)
                    let endCol = max startCol (min endCol line.Length)
                    sb.Append(line.Substring(startCol, endCol - startCol)).Append(' ') |> ignore
            Regex.Replace(sb.ToString().Trim(), @"\s+", " ")

        use peStream = File.OpenRead assemblyPath
        use peReader = new PEReader(peStream)
        let mdReader = peReader.GetMetadataReader()

        let sb = StringBuilder()
        for typeName, methodName, methodHandle, debugInfo in getMethodDebugInfos mdReader pdbReader do
            let points = debugInfo.GetSequencePoints() |> Seq.sortBy (fun sp -> sp.Offset) |> Seq.toList
            if not points.IsEmpty then
                let md = mdReader.GetMethodDefinition methodHandle
                let instructions =
                    if md.RelativeVirtualAddress = 0 then []
                    else Il.decodeMethodIL mdReader ((peReader.GetMethodBody md.RelativeVirtualAddress).GetILBytes())

                sb.AppendLine($"{typeName}::{methodName}") |> ignore
                points |> List.iteri (fun i sp ->
                    let nextOffset = if i + 1 < points.Length then points.[i + 1].Offset else Int32.MaxValue
                    if sp.IsHidden then
                        sb.AppendLine("  <hidden>") |> ignore
                    else
                        sb.AppendLine(sprintf "  (%d,%d-%d,%d)  %s" sp.StartLine sp.StartColumn sp.EndLine sp.EndColumn (textOf sp)) |> ignore
                    for offset, text in instructions do
                        if offset >= sp.Offset && offset < nextOffset then
                            sb.AppendLine(sprintf "    IL_%04x:  %s" offset text) |> ignore
                    sb.AppendLine() |> ignore)

        normalizedSource.Trim() + "\n" + String.replicate 80 "-" + "\n\n" + sb.ToString().Trim() + "\n"

    let verifySequencePointsBaseline (source: string) (baselineFilePath: string) (result: CompilationResult) : CompilationResult =
        match result with
        | CompilationResult.Success r ->
            match r.OutputPath with
            | Some assemblyPath ->
                use fileStream = File.OpenRead(Path.ChangeExtension(assemblyPath, ".pdb"))
                use provider = MetadataReaderProvider.FromPortablePdbStream fileStream
                checkBaseline (formatSequencePoints source assemblyPath (provider.GetMetadataReader())) baselineFilePath
                result
            | None -> failwith "Operation didn't produce any output!"
        | CompilationResult.Failure f -> failwith $"Compilation failed: {f}"

    let private verifyPortablePdb (result: CompilationOutput) options : unit =
        match result.OutputPath with
        | Some assemblyPath ->
            let pdbPath = Path.ChangeExtension(assemblyPath, ".pdb")
            if not (FileSystem.FileExistsShim pdbPath) then
                failwith $"PDB file does not exists: {pdbPath}"

            use fileStream = File.OpenRead pdbPath;
            use provider = MetadataReaderProvider.FromPortablePdbStream fileStream
            let reader = provider.GetMetadataReader()
            let compilationType =
                match result.Compilation with
                | FS r -> r.OutputType
                | _ -> failwith "Only F# compilations are supported when verifying PDBs."

            verifyPdbFormat reader compilationType
            verifyPdbOptions result.OutputPath reader options
        | _ -> failwith "Output path is not set, please make sure compilation was successful."

        ()

    let verifyPdb (options: PdbVerificationOption list) (result: CompilationResult) : CompilationResult =
        match result with
        | CompilationResult.Success r -> verifyPortablePdb r options
        | _ -> failwith "Result should be \"Success\" in order to verify PDB."

        result

    let verifyHasPdb (result: CompilationResult): unit =
        let verifyPdbExists r =
            match r.OutputPath with
            | Some assemblyPath ->
                let pdbPath = Path.ChangeExtension(assemblyPath, ".pdb")
                if not (FileSystem.FileExistsShim pdbPath) then
                    failwith $"PDB file does not exists: {pdbPath}"
            | _ -> failwith "Output path is not set, please make sure compilation was successful."
        match result with
        | CompilationResult.Success r -> verifyPdbExists r
        | _ -> failwith "Result should be \"Success\" in order to verify PDB."

    let verifyNoPdb (result: CompilationResult): unit =
        let verifyPdbNotExists r =
            match r.OutputPath with
            | Some assemblyPath ->
                let pdbPath = Path.ChangeExtension(assemblyPath, ".pdb")
                if FileSystem.FileExistsShim pdbPath then
                    failwith $"PDB file exists: {pdbPath}"
            | _ -> failwith "Output path is not set, please make sure compilation was successful."
        match result with
        | CompilationResult.Success r -> verifyPdbNotExists r
        | _ -> failwith "Result should be \"Success\" in order to verify PDB."

    [<AutoOpen>]
    module Assertions =
        let private getErrorNumber (error: ErrorType) : int =
            match error with
            | Error e | Warning e | Information e | Hidden e -> e

        let private getErrorInfo (info: ErrorInfo) : string =
            sprintf "%A %A" info.Error info.Message

        let private assertErrorsLength (source: ErrorInfo list) (expected: 'a list) : unit =
            if (List.length source) <> (List.length expected) then
                failwith (sprintf "Expected list of issues differ from compilation result:\nExpected:\n %A\nActual:\n %A" expected (List.map getErrorInfo source))
            ()

        let private assertErrorMessages (source: ErrorInfo list) (expected: string list) : unit =
            for exp in expected do
                if not (List.exists (fun (el: ErrorInfo) ->
                    let msg = el.Message
                    msg = exp) source) then
                    failwith (sprintf "Mismatch in error message, expected '%A' was not found during compilation.\nAll errors:\n%A" exp (List.map getErrorInfo source))
            assertErrorsLength source expected

        let private assertErrorNumbers (source: ErrorInfo list) (expected: int list) : unit =
            for exp in expected do
                if not (List.exists (fun (el: ErrorInfo) -> (getErrorNumber el.Error) = exp) source) then
                    failwith (sprintf "Mismatch in ErrorNumber, expected '%A' was not found during compilation.\nAll errors:\n%A" exp (List.map getErrorInfo source))

        let consequtiveWhiteSpaceTrimmer = new Regex(@"(\r\n|\n|\ |\t)(\ )+")
        let trimExtraSpaces s = consequtiveWhiteSpaceTrimmer.Replace(s,"$1")

        let private assertErrors (what: string) libAdjust (source: ErrorInfo list) (expected: ErrorInfo list) : unit =

            // (Error 67, Line 14, Col 3, Line 14, Col 24, "This type test or downcast will always hold")
            let errorMessage error =
                let { Error = err; Range = range; Message = message } = error
                let message = trimExtraSpaces message
                let errorType =
                    match err with
                    | ErrorType.Error n -> $"Error {n}"
                    | ErrorType.Warning n-> $"Warning {n}"
                    | ErrorType.Hidden n-> $"Hidden {n}"
                    | ErrorType.Information n-> $"Information {n}"
                $"""({errorType}, Line {range.StartLine}, Col {range.StartColumn}, Line {range.EndLine}, Col {range.EndColumn}, "{message}")""".Replace("\r\n", "\n")

            let expectedErrors = expected |> List.map (fun error -> errorMessage error)
            let expectedErrorsAsStr = expectedErrors |> String.concat ";\n" |> sprintf "[%s]"
            let sourceErrors = source |> List.distinctBy (fun ei -> ei.Range.StartLine, ei.Range.StartColumn, ei.Range.EndLine, ei.Range.EndColumn, ei.Message) |> List.map (fun error -> errorMessage { error with Range = adjustRange error.Range libAdjust })
            let sourceErrorsAsStr = sourceErrors |> String.concat ";\n" |> sprintf "[%s]"

            let inline checkEqual k a b =
             if a <> b then
                 failwith $"%s{what}: Mismatch in %s{k}, expected '%A{a}', got '%A{b}'.\nAll errors:\n%s{sourceErrorsAsStr}\nExpected errors:\n%s{expectedErrorsAsStr}"

            // For lists longer than 100 errors:
            expectedErrors |> List.iter System.Diagnostics.Debug.WriteLine

            // TODO: Check all "categories", collect all results and print all together.
            checkEqual "Errors count" expectedErrors.Length sourceErrors.Length

            (sourceErrors, expectedErrors)
            ||> List.iter2 (fun actual expected ->
                try Assert.Equal(expected, actual)
                with | _ -> failwith $"%s{what}:\nactual:\n  %s{actual}\nexpected:\n  %s{expected}")

        let adjust (adjust: int) (result: CompilationResult) : CompilationResult =
            match result with
            | CompilationResult.Success s -> CompilationResult.Success { s with Adjust = adjust }
            | CompilationResult.Failure f -> CompilationResult.Failure { f with Adjust = adjust }

        let shouldSucceed (result: CompilationResult) : CompilationResult =
            match result with
            | CompilationResult.Success _ -> result
            | CompilationResult.Failure r ->
                let messages = r.Diagnostics |> List.map (fun e -> $"%A{e}") |> String.concat ";\n"
                let diagnostics = $"All errors:\n{messages}"

                eprintfn $"\n{diagnostics}"

                match r.Output with
                | Some (EvalOutput { Result = Result.Error ex })
                | Some (ExecutionOutput {Outcome = Failure ex }) ->
                    failwithf $"Eval or Execution has failed (expected to succeed): %A{ex}\n{diagnostics}"
                | _ ->

                    failwithf $"Operation failed (expected to succeed).\n{diagnostics} \n OUTPUTs: %A{r.Output}"

        let shouldFail (result: CompilationResult) : CompilationResult =
            match result with
            | CompilationResult.Success _ -> failwith "Operation succeeded (expected to fail)."
            | CompilationResult.Failure _ -> result

        let private assertResultsCategory (what: string) (selector: CompilationOutput -> ErrorInfo list) (expected: ErrorInfo list) (result: CompilationResult) : CompilationResult =
            match result with
            | CompilationResult.Success r
            | CompilationResult.Failure r ->
                assertErrors what r.Adjust (selector r) expected
            result

        let private withResultsIgnoreNativeRange (expectedResults: ErrorInfo list) result : CompilationResult =
            assertResultsCategory "Results" (fun r -> r.Diagnostics) expectedResults result

        let private withResultIgnoreNativeRange (expectedResult: ErrorInfo ) (result: CompilationResult) : CompilationResult =
            withResultsIgnoreNativeRange [expectedResult] result

        let private convertExpectedsToErrorInfos(expected: (ErrorType * Line * Col * Line * Col * string) list): ErrorInfo list = [
            for e in expected do
                let (error, Line startLine, Col startCol, Line endLine, Col endCol, message) = e
                {
                    Error = error
                    Range = {
                        StartLine   = startLine
                        StartColumn = startCol
                        EndLine     = endLine
                        EndColumn   = endCol
                    }
                    NativeRange = Unchecked.defaultof<_>
                    SubCategory = ""
                    Message     = message
                }
            ]

        let private convertDiagnosticsToErrorInfos (diagnostics: FSharpDiagnostic[]) : ErrorInfo list =
            diagnostics
            |> Array.map (fun diagnostic ->
                let errorType =
                    match diagnostic.Severity with
                    | FSharpDiagnosticSeverity.Error -> Error diagnostic.ErrorNumber
                    | FSharpDiagnosticSeverity.Warning -> Warning diagnostic.ErrorNumber
                    | FSharpDiagnosticSeverity.Info -> Information diagnostic.ErrorNumber
                    | FSharpDiagnosticSeverity.Hidden -> Hidden diagnostic.ErrorNumber
                {
                    Error = errorType
                    Range = {
                        StartLine = diagnostic.StartLine
                        StartColumn = diagnostic.StartColumn
                        EndLine = diagnostic.EndLine
                        EndColumn = diagnostic.EndColumn
                    }
                    NativeRange = diagnostic.Range
                    Message = diagnostic.Message
                    SubCategory = diagnostic.Subcategory
                }) |> Array.toList

        let withDiagnostics expected (result: CompilationResult) : CompilationResult =
            withResultsIgnoreNativeRange (convertExpectedsToErrorInfos expected) result

        let withSingleDiagnostic (expected: (ErrorType * Line * Col * Line * Col * string)) (result: CompilationResult) : CompilationResult =
            withDiagnostics [expected] result

        let withErrors (expectedErrors: ErrorInfo list) (result: CompilationResult) : CompilationResult =
            assertResultsCategory "Errors" (fun r -> getErrors r.Diagnostics) expectedErrors result

        let withError (expectedError: ErrorInfo) (result: CompilationResult) : CompilationResult =
            withErrors [expectedError] result

        type Assert =
            static member WithDiagnostics(libAdjust, result, expected) =
                assertErrors "Results" libAdjust (convertDiagnosticsToErrorInfos result) (convertExpectedsToErrorInfos expected)

        module StructuredResultsAsserts =
            type SimpleErrorInfo =
                { Error:   ErrorType
                  Range:   Range
                  Message: string }

            let withResults (expectedResults: SimpleErrorInfo list) result : CompilationResult =
                let mappedResults = expectedResults |> List.map (fun s -> { Error = s.Error;Range = s.Range;  Message = s.Message; NativeRange = Unchecked.defaultof<_>; SubCategory = ""})
                Compiler.Assertions.withResultsIgnoreNativeRange mappedResults result

            let withResult (expectedResult: SimpleErrorInfo ) (result: CompilationResult) : CompilationResult =
                withResults [expectedResult] result

        module TextBasedDiagnosticAsserts =
            open FSharp.Compiler.Text.Range

            let private messageAndNumber errorType=
                match errorType with
                | ErrorType.Error n -> "error",n
                | ErrorType.Warning n-> "warning",n
                | ErrorType.Hidden n
                | ErrorType.Information n-> "info",n

            let normalizeNewLines (s:string) = s.Replace("\r\n","\n").Replace("\n",Environment.NewLine)

            let private renderToString (cr:CompilationResult) =
                [ for (file,err) in cr.Output.PerFileErrors do
                    let m = err.NativeRange
                    let file = file.Replace("/", "\\")
                    let severity,no = messageAndNumber err.Error
                    let adjustedMessage = err.Message |> normalizeNewLines
                    let location =
                        if  (equals m range0) || (equals m rangeStartup) || (equals m rangeCmdArgs) then
                            ""
                        else
                            // The baseline .bsl files use 1-based notation for columns, hence the +1's
                            sprintf "%s(%d,%d,%d,%d):" file m.StartLine (m.StartColumn+1) m.EndLine (m.EndColumn+1)
                    Environment.NewLine + $"{location} {err.SubCategory} {severity} FS%04d{no}: {adjustedMessage}" + Environment.NewLine
                ]
                |> String.Concat

            let withResultsMatchingFile (path:string) (result:CompilationResult) =
                let compare fileContent produced =
                    Assert.shouldBeSameMultilineStringSets (normalizeNewLines fileContent) produced
                checkBaselineWith compare (renderToString result) path
                result

        let checkCodes (expected: int list) (selector: CompilationOutput -> ErrorInfo list) (result: CompilationResult) : CompilationResult =
            match result with
            | CompilationResult.Success r
            | CompilationResult.Failure r ->
                assertErrorNumbers (selector r) expected
            result

        let withErrorCodes (expectedCodes: int list) (result: CompilationResult) : CompilationResult =
            checkCodes expectedCodes (fun r -> getErrors r.Diagnostics) result

        let withErrorCode (expectedCode: int) (result: CompilationResult) : CompilationResult =
            withErrorCodes [expectedCode] result

        let withWarnings (expectedWarnings: ErrorInfo list) (result: CompilationResult) : CompilationResult =
            assertResultsCategory "Warnings" (fun r -> getWarnings r.Diagnostics) expectedWarnings result

        let withWarning (expectedWarning: ErrorInfo) (result: CompilationResult) : CompilationResult =
            withWarnings [expectedWarning] result

        let withWarningCodes (expectedCodes: int list) (result: CompilationResult) : CompilationResult =
            checkCodes expectedCodes (fun r -> getWarnings r.Diagnostics) result

        let withWarningCode (expectedCode: int) (result: CompilationResult) : CompilationResult =
            withWarningCodes [expectedCode] result

        let private checkErrorMessages (messages: string list) (selector: CompilationOutput -> ErrorInfo list) (result: CompilationResult) : CompilationResult =
            match result with
            | CompilationResult.Success r
            | CompilationResult.Failure r -> assertErrorMessages (selector r) messages
            result

        let private diagnosticMatches (pattern: string) (diagnostics: ErrorInfo list) : bool =
            diagnostics |> List.exists (fun d -> Regex.IsMatch(d.Message, pattern))

        let withDiagnosticMessage (message: string) (result: CompilationResult) : CompilationResult =
            let messages = [for d in result.Output.Diagnostics -> d.Message]
            if not (messages |> List.exists ((=) message)) then
                failwith $"Message:\n{message}\n\nwas not found. All diagnostic messages:\n{messages}"
            result

        let withDiagnosticMessageMatches (pattern: string) (result: CompilationResult) : CompilationResult =
            match result with
            | CompilationResult.Success r
            | CompilationResult.Failure r ->
                if not <| diagnosticMatches pattern r.Diagnostics then
                    failwithf "Expected diagnostic message pattern was not found in compilation diagnostics.\nDiagnostics:\n%A" r.Diagnostics
            result

        let withDiagnosticMessageDoesntMatch (pattern: string) (result: CompilationResult) : CompilationResult =
            match result with
            | CompilationResult.Success r
            | CompilationResult.Failure r ->
                if diagnosticMatches pattern r.Diagnostics then
                    failwith "Diagnostic message pattern was not expected, but was present."
            result

        let withMessages (messages: string list) (result: CompilationResult) : CompilationResult =
            checkErrorMessages messages (fun r -> r.Diagnostics) result

        let withMessage (message: string) (result: CompilationResult) : CompilationResult =
            withMessages [message] result

        let withErrorMessages (messages: string list) (result: CompilationResult) : CompilationResult =
            checkErrorMessages messages (fun r -> getErrors r.Diagnostics) result

        let withErrorMessage (message: string) (result: CompilationResult) : CompilationResult =
            withErrorMessages [message] result

        let withWarningMessages (messages: string list) (result: CompilationResult) : CompilationResult =
            checkErrorMessages messages (fun r -> getWarnings r.Diagnostics) result

        let withWarningMessage (message: string) (result: CompilationResult) : CompilationResult =
            withWarningMessages [message] result

        let withExitCode (expectedExitCode: int) (result: CompilationResult) : CompilationResult =
            match result.RunOutput with
            | None -> failwith "Execution output is missing, cannot check exit code."
            | Some o ->
                match o with
                | ExecutionOutput {Outcome = ExitCode exitCode} -> Assert.Equal(expectedExitCode, exitCode)
                | _ -> failwith "Cannot check exit code on this run result."
            result

        [<RequireQualifiedAccess>]
        type MatchStyle = | Standard | Wildcards | RegexPatterns

        let private getMatch (input: string) (pattern: string) (matchStyle: MatchStyle) =
            // Escape special characters and replace wildcards with regex equivalents
            match matchStyle with
            | MatchStyle.Wildcards ->
                let input = input.Replace("\r\n", "\n")
                let pattern = $"""^{Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".")}$"""
                let m = Regex(pattern, RegexOptions.Multiline).Match(input)
                if m.Success then
                    m.Index
                else
                    -1
            | MatchStyle.RegexPatterns ->
                let input = input.Replace("\r\n", "\n")
                let m = Regex(pattern, RegexOptions.Multiline).Match(input)
                if m.Success then
                    m.Index
                else
                    -1
            | MatchStyle.Standard ->
                input.IndexOf(pattern)

        let private checkOutputInOrderCore matchStyle (category: string) (substrings: string list) (selector: ExecutionOutput -> string) (result: CompilationResult) : CompilationResult =
            match result.RunOutput with
            | None ->
                printfn "Execution output is missing cannot check \"%A\"" category
                failwith "Execution output is missing."
            | Some o ->
                match o with
                | ExecutionOutput e ->
                    let input = selector e
                    let mutable searchPos = 0
                    for substring in substrings do
                        match getMatch (input.Substring(searchPos)) substring matchStyle with
                        | -1 -> failwith (sprintf "\nThe following substring:\n    %A\nwas not found in the %A\nOutput:\n    %A" substring category input)
                        | pos -> searchPos <- pos + substring.Length
                | _ -> failwith "Cannot check output on this run result."
            result

        let private checkMatchedOutputInOrder matchStyle category substrings selector result =
            checkOutputInOrderCore matchStyle category substrings selector result

        let private checkOutputInOrder category substrings selector result =
            checkMatchedOutputInOrder MatchStyle.Standard category substrings selector result

        let withOutputContainsAllInOrder (substrings: string list) (result: CompilationResult) : CompilationResult =
            checkOutputInOrder "STDERR/STDOUT" substrings (fun o -> o.StdOut + "\n" + o.StdErr) result

        let withStdOutContains (substring: string) (result: CompilationResult) : CompilationResult =
            checkOutputInOrder "STDOUT" [substring] (fun o -> o.StdOut)  result

        let withStdOutContainsAllInOrder (substrings: string list) (result: CompilationResult) : CompilationResult =
            checkOutputInOrder "STDOUT" substrings (fun o -> o.StdOut) result

        let withStdErrContainsAllInOrder (substrings: string list) (result: CompilationResult) : CompilationResult =
            checkOutputInOrder "STDERR" substrings (fun o -> o.StdErr) result

        let withStdErrContains (substring: string) (result: CompilationResult) : CompilationResult =
            checkOutputInOrder "STDERR" [substring] (fun o -> o.StdErr) result

        let private checkOutputInOrderWithWildcards category substrings selector result =
            checkOutputInOrderCore MatchStyle.Wildcards category substrings selector result

        let private checkOutputInOrderWithRegexPatterns category substrings selector result =
            checkOutputInOrderCore MatchStyle.RegexPatterns category substrings selector result

        let withOutputContainsAllInOrderWithWildcards (substrings: string list) (result: CompilationResult) : CompilationResult =
            checkOutputInOrderWithWildcards "STDERR/STDOUT" substrings (fun o -> o.StdOut + "\n" + o.StdErr) result

        let withStdOutContainsWithWildcards (substring: string) (result: CompilationResult) : CompilationResult =
            checkOutputInOrderWithWildcards "STDOUT" [substring] (fun o -> o.StdOut)  result

        let withStdOutContainsAllInOrderWithWildcards (substrings: string list) (result: CompilationResult) : CompilationResult =
            checkOutputInOrderWithWildcards "STDOUT" substrings (fun o -> o.StdOut) result

        let withStdErrContainsAllInOrderWithWildcards (substrings: string list) (result: CompilationResult) : CompilationResult =
            checkOutputInOrderWithWildcards "STDERR" substrings (fun o -> o.StdErr) result

        let withStdErrContainsWithWildcards (substring: string) (result: CompilationResult) : CompilationResult =
            checkOutputInOrderWithWildcards "STDERR" [substring] (fun o -> o.StdErr) result

        let withOutputContainsAllInOrderWithRegexPatterns (substrings: string list) (result: CompilationResult) : CompilationResult =
            checkOutputInOrderWithRegexPatterns "STDERR/STDOUT" substrings (fun o -> o.StdOut + "\n" + o.StdErr) result

        let withStdOutContainsWithRegexPatterns (substring: string) (result: CompilationResult) : CompilationResult =
            checkOutputInOrderWithRegexPatterns "STDOUT" [substring] (fun o -> o.StdOut)  result

        let withStdOutContainsAllInOrderWithRegexPatterns (substrings: string list) (result: CompilationResult) : CompilationResult =
            checkOutputInOrderWithRegexPatterns "STDOUT" substrings (fun o -> o.StdOut) result

        let withStdErrContainsAllInOrderWithRegexPatterns (substrings: string list) (result: CompilationResult) : CompilationResult =
            checkOutputInOrderWithRegexPatterns "STDERR" substrings (fun o -> o.StdErr) result

        let withStdErrContainsWithRegexPatterns (substring: string) (result: CompilationResult) : CompilationResult =
            checkOutputInOrderWithRegexPatterns "STDERR" [substring] (fun o -> o.StdErr) result

        let private assertEvalOutput (selector: FsiValue -> 'T) (value: 'T) (result: CompilationResult) : CompilationResult =
            match result.RunOutput with
            | None -> failwith "Execution output is missing cannot check value."
            | Some (EvalOutput output) ->
                match output.Result with
                | Ok (Some e) -> Assert.Equal<'T>(value, (selector e))
                | Ok None -> failwith "Cannot assert value of evaluation, since it is None."
                | Result.Error ex -> raise ex
            | Some _ -> failwith "Only 'eval' output is supported."
            result

        // TODO: Need to support for:
        // STDIN, to test completions
        // Contains
        // Cancellation
        let withEvalValueEquals (value: 'T) (result: CompilationResult) : CompilationResult =
            assertEvalOutput (fun (x: FsiValue) -> x.ReflectionValue :?> 'T) value result

        let withEvalTypeEquals t (result: CompilationResult) : CompilationResult =
            assertEvalOutput (fun (x: FsiValue) -> x.ReflectionType) t result

    let signatureText (pageWidth: int option) (checkResults: FSharp.Compiler.CodeAnalysis.FSharpCheckFileResults) =
        checkResults.GenerateSignature(?pageWidth = pageWidth)
        |> Option.defaultWith (fun _ -> failwith "Unable to generate signature text.")

    let signaturesShouldContain (expected: string) cUnit =
        let text =
            cUnit
            |> typecheckResults
            |> signatureText None

        let actual =
            text.ToString().Split('\n')
            |> Array.map (fun s -> s.TrimEnd(' ', '\r'))
            |> Array.filter (fun s -> s.Length > 0)

        if not (actual |> Array.contains expected) then
            printfn $"The following signature:\n%s{expected}\n\nwas not found in:"
            actual |> Array.iter (printfn "%s")
            failwith "Expected signature was not found."

    let private printSignaturesImpl pageWidth cUnit  =
        cUnit
        |> typecheckResults
        |> signatureText pageWidth
        |> string
        |> fun s ->
            s.Replace("\r", "").Split('\n')
            |> Array.map (fun line -> line.TrimEnd())
            |> String.concat "\n"

    let printSignatures cUnit = printSignaturesImpl None cUnit
    let printSignaturesWith pageWidth cUnit = printSignaturesImpl (Some pageWidth) cUnit

    let getImpliedSignatureHash cUnit =
        let tcResults = cUnit |> typecheckResults
        let hash = tcResults.CalculateSignatureHash()
        match hash with
        | Some h -> h
        | None -> failwith "Implied signature hash returned 'None' which should not happen"

    let withXmlDoc (cUnit: CompilationUnit) : CompilationUnit =
        match cUnit with
        | FS fs ->
            let outputDir = fs.OutputDirectory |> Option.defaultWith createTemporaryDirectory
            let xmlPath = Path.Combine(outputDir.FullName, (defaultArg fs.Name "output") + ".xml")
            cUnit |> withOutputDirectory (Some outputDir) |> withOptions [ $"--doc:{xmlPath}" ]
        | _ -> failwith "withXmlDoc is only supported for F#"

    /// Result type for CLI subprocess execution (runFsiProcess / runFscProcess).
    type ProcessResult = { ExitCode: int; StdOut: string; StdErr: string }

    /// Quote an argument that contains whitespace so the child process's command line
    /// parser sees it as a single token. Arguments routinely embed paths with spaces,
    /// e.g. a temp directory under "C:\Users\First Last", or the .NET Framework
    /// reference assemblies under "C:\Program Files (x86)".
    let private quoteArg (arg: string) =
        if arg |> Seq.exists Char.IsWhiteSpace && not (arg.StartsWith("\"", StringComparison.Ordinal)) then
            "\"" + arg + "\""
        else
            arg

    /// Run an F# tool (FSI or FSC) as a subprocess. Shared helper for runFsiProcess / runFscProcess.
    let private runToolProcess (toolPath: string) (args: string list) : ProcessResult =
        let quotedArgs = args |> List.map quoteArg |> String.concat " "
#if NETCOREAPP
        let exe = TestFramework.initialConfig.DotNetExe
        let arguments = quoteArg toolPath + " " + quotedArgs
#else
        let exe = toolPath
        let arguments = quotedArgs
#endif
        let exitCode, stdout, stderr = Commands.executeProcess exe arguments (Directory.GetCurrentDirectory())
        { ExitCode = exitCode; StdOut = stdout; StdErr = stderr }

    /// Run FSI as a subprocess with the given arguments. For CLI-level tests only (--help, exit codes, etc.).
    let runFsiProcess (args: string list) : ProcessResult =
        runToolProcess TestFramework.initialConfig.FSI args

    /// Run FSC as a subprocess with the given arguments. For CLI-level tests only (missing files, exit codes, etc.).
    /// Long argument lists go through a response file, as the Windows command line is limited to 32767 characters.
    let runFscProcess (args: string list) : ProcessResult =
        if args |> List.sumBy (fun arg -> arg.Length + 3) > 16000 then
            let responseFile = Path.Combine(Path.GetTempPath(), Path.ChangeExtension(Path.GetRandomFileName(), ".rsp"))
            File.WriteAllLines(responseFile, args)

            try
                runToolProcess TestFramework.initialConfig.FSC [ "@" + responseFile ]
            finally
                File.Delete responseFile
        else
            runToolProcess TestFramework.initialConfig.FSC args

    let compileLibrary name options source =
        FSharp source
        |> asLibrary
        |> withName name
        |> withOptions options
        |> compile
        |> shouldSucceed
        |> fun result -> result.Output.OutputPath.Value

    /// Compiles an analyzer library against FSharp.Analyzers.Contracts and returns its path.
    let compileAnalyzerWithOptions name options source =
        compileLibrary name ("-r:" + typeof<FSharp.Analyzers.AnalyzerExportAttribute>.Assembly.Location :: options) source

    let compileAnalyzer name source = compileAnalyzerWithOptions name [] source

    let compileAnalyzerModule name body =
        compileAnalyzer name ($"module {name}\nopen FSharp.Analyzers\n" + body)

    let compileCapturedMetadataAnalyzer nodeType fileExpression =
        compileAnalyzerModule "CapturedMetadataAnalyzer" $"""
[<AnalyzerExport>]
let register () =
    analyzer [ rule "CAP0001" {{
        onTyped (fun (c: Context<{nodeType}>) ->
            let file = {fileExpression}
            if file.SymbolUses.IsEmpty || file.OpenDeclarations.IsEmpty then failwith "Missing captured metadata"
            c.Report "Captured")
    }} ]
"""

    let parseAndCheckFileWith (checker: FSharp.Compiler.CodeAnalysis.FSharpChecker) file version (text: ISourceText) options =
        match checker.ParseAndCheckFileInProject(file, version, text, options) |> Async.RunSynchronouslyImmediate with
        | parsed, FSharp.Compiler.CodeAnalysis.FSharpCheckFileAnswer.Succeeded result -> parsed, result
        | _ -> failwith $"Check aborted for {file} at version {version}"

    /// Compile-and-run a compilation unit that depends on a FSharp.Core attribute
    /// which may not yet be shipped in the SDK's NuGet package.
    /// When the attribute is present, compiles and runs expecting success.
    /// When absent, expects compilation failure with error 39 (undefined type).
    let compileAndRunOrExpectMissingAttribute (fsharpCoreTypeName: string) (cu: CompilationUnit) =
        if
            not (
                isNull (
                    typeof<RequireQualifiedAccessAttribute>.Assembly.GetType(fsharpCoreTypeName)
                )
            )
        then
            cu |> compileAndRun |> shouldSucceed |> ignore
        else
            cu |> compile |> shouldFail |> withErrorCode 39 |> ignore
