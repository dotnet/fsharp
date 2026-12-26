// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Interactive

open System
open System.Diagnostics
open System.IO
open System.IO.Pipes
open System.Runtime.ExceptionServices
open System.Security.Principal
open System.Text.RegularExpressions
open System.Threading

/// The process of the F# language server that checks the input of the window.
module internal LanguageServerProcess =

    let private overrideVariable = "FSHARP_LANGUAGE_SERVER_PATH"

    let private fileName = "FSharp.Compiler.LanguageServer.dll"

    /// Laid out by Microsoft.FSharp.Compiler.MSBuild.csproj and VisualFSharpDebug.csproj.
    let private bundledRelativePath = Path.Combine("Tools", "LanguageServer", fileName)

    let private existing path =
        if File.Exists path then ValueSome path else ValueNone

    let private tryFindBundled () =
        match Path.GetDirectoryName(typeof<FsiCandidate>.Assembly.Location) with
        | null -> ValueNone
        | directory -> existing (Path.Combine(directory, bundledRelativePath))

    let private outputOfDotnetAsync (host: string) arguments workingDirectory (cancellationToken: CancellationToken) =
        backgroundTask {
            use dotnet =
                new Process(
                    StartInfo =
                        ProcessStartInfo(
                            FileName = host,
                            Arguments = arguments,
                            WorkingDirectory = workingDirectory,
                            UseShellExecute = false,
                            CreateNoWindow = true,
                            RedirectStandardOutput = true
                        )
                )

            dotnet.Start() |> ignore
            use _ = cancellationToken.Register(fun () -> SessionProcess.kill dotnet)
            let! output = dotnet.StandardOutput.ReadToEndAsync()
            dotnet.WaitForExit()
            return if dotnet.ExitCode = 0 then output.Trim() else ""
        }

    /// The server beside the fsi that `dotnet fsi` runs in this directory.
    let private tryFindInSdkAsync workingDirectory cancellationToken =
        backgroundTask {
            try
                let host = FsiLocator.findDotnetHost ()
                let! version = outputOfDotnetAsync host "--version" workingDirectory cancellationToken
                let! sdks = outputOfDotnetAsync host "--list-sdks" workingDirectory cancellationToken

                // "11.0.100 [C:\Program Files\dotnet\sdk]". `paths` in global.json can name other folders than the one of the host.
                let sdk =
                    Regex.Match(sdks, $@"^{Regex.Escape version} \[(.+)\]\r?$", RegexOptions.Multiline)

                return
                    if sdk.Success then
                        existing (Path.Combine(sdk.Groups[1].Value, version, "FSharp", fileName))
                    else
                        ValueNone
            with _ ->
                // There is no .NET SDK.
                return ValueNone
        }

    /// The installed servers, the preferred one first: the one of the SDK, as for fsi, then the one of Visual Studio.
    let findAsync workingDirectory cancellationToken =
        backgroundTask {
            match Environment.GetEnvironmentVariable overrideVariable with
            | NonNull path when File.Exists path -> return [ path ]
            | _ ->
                let! sdk = tryFindInSdkAsync workingDirectory cancellationToken

                return
                    [
                        yield! ValueOption.toList sdk
                        yield! ValueOption.toList (tryFindBundled ())
                    ]
        }

    let private createPipe pipeName =
        let security = PipeSecurity()
        use user = WindowsIdentity.GetCurrent()
        security.AddAccessRule(PipeAccessRule(nonNull user.User, PipeAccessRights.FullControl, Security.AccessControl.AccessControlType.Allow))
        new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security)

    /// Starts the server and returns the pipe to it. The server exits when the pipe closes. Standard output would
    /// not do for the messages: packages and type providers can write to it.
    let private connectAsync (serverPath: string) (cancellationToken: CancellationToken) =
        backgroundTask {
            let pipeName = $"FSharpLanguageServer.{Guid.NewGuid():N}"
            let pipe = createPipe pipeName

            let server =
                new Process(
                    StartInfo =
                        ProcessStartInfo(
                            FileName = FsiLocator.hostFor serverPath,
                            Arguments = $"exec --roll-forward Major \"{serverPath}\" --pipe={pipeName}",
                            UseShellExecute = false,
                            CreateNoWindow = true
                        ),
                    EnableRaisingEvents = true
                )

            // Before Start: Exited is not raised for handlers added after the exit.
            use exitedDuringConnect = new CancellationTokenSource()
            server.Exited.Add(fun _ -> SessionProcess.quietly exitedDuringConnect.Cancel)

            try
                server.Start() |> ignore

                use connectCancellation =
                    CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, exitedDuringConnect.Token)

                do! pipe.WaitForConnectionAsync connectCancellation.Token
                return pipe
            with e ->
                pipe.Dispose()

                if exitedDuringConnect.IsCancellationRequested then
                    raise (InvalidOperationException($"The F# language server ({serverPath}) exited with code {server.ExitCode}.", e))

                SessionProcess.kill server
                ExceptionDispatchInfo.Capture(e).Throw()
                return pipe
        }

    /// Starts the first of the installed servers that runs and returns the pipe to it.
    let startAsync workingDirectory cancellationToken =
        backgroundTask {
            let! installed = findAsync workingDirectory cancellationToken
            let mutable remaining = installed
            let mutable started = ValueNone

            while started.IsNone do
                match remaining with
                | [] -> raise (FileNotFoundException "The F# language server is not installed.")
                | server :: others ->
                    remaining <- others

                    try
                        let! pipe = connectAsync server cancellationToken
                        started <- ValueSome pipe
                    with _ when not others.IsEmpty && not cancellationToken.IsCancellationRequested ->
                        ()

            return started.Value
        }
