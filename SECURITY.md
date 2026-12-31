# Security Policy

## Supported Versions

The .NET support policy, including supported versions, is on the [.NET and .NET Core Support Policy page](https://dotnet.microsoft.com/platform/support/policy/dotnet-core).

## Reporting a Vulnerability

**Please do not open issues on GitHub for anything you think might have a security implication.**

Report security issues privately to the Microsoft Security Response Center (MSRC) through the [MSRC Researcher Portal](https://msrc.microsoft.com/report/vulnerability/new). You should receive a response within 24 hours. More information is in the MSRC [report an issue and submission guidelines](https://www.microsoft.com/en-us/msrc/faqs-report-an-issue).

Reports through MSRC may qualify for the [Microsoft .NET Bounty Program](https://aka.ms/corebounty).

## Trust model of the F# tools

The F# compiler, F# Interactive, and the F# editor tools work on behalf of the developer who runs them. Like MSBuild and the .NET SDK ([which also treat their inputs as trusted](https://learn.microsoft.com/visualstudio/msbuild/msbuild-security-best-practices)), they treat their inputs as trusted:

- Source files, scripts, and project files.
- Referenced assemblies and type providers ([which run code in the editor](https://learn.microsoft.com/dotnet/fsharp/tutorials/type-providers/type-provider-security)).
- NuGet packages and package sources, including `#r "nuget: ..."` in F# Interactive.
- Command-line options and environment variables.

These inputs can run code on your machine, even when an editor only opens a project or folder. Build, run, or open only code and packages from sources you trust.

MSRC [defines a security vulnerability](https://www.microsoft.com/en-us/msrc/definition-of-a-security-vulnerability) as a weakness that, when exploited, harms confidentiality, integrity, or availability. Because the inputs are trusted, the cases below are usually bugs, not vulnerabilities. Please report them as [normal issues](https://github.com/dotnet/fsharp/issues/new/choose) if they affect real code:

- A trusted input runs code, reads or writes files, or uses the network, with the permissions of the user who runs the tool.
- Compiling or checking your own code makes the tools crash, hang, or use too much memory, stack, or CPU. This includes very large or deeply nested generated code. See [why large inputs can overflow the stack](docs/large-inputs-and-stack-overflows.md).
- An attack that needs control of your files, project, packages, package sources, or environment, and gains nothing more.

A service that compiles or runs untrusted code with the F# compiler service or F# Interactive must isolate it and limit its resources.

Please report privately, for example:

- A way to bypass a trust prompt or restriction, such as the type provider trust check.
- FSharp.Core or compiled code that is unsafe when it processes untrusted data at run time.
- Access beyond the permissions of the user who runs the tool.

If you are not sure, report privately.
