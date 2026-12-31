@echo off
setlocal
for %%P in ("%~dp0..\..\..") do set "repo=%%~fP"
set "feed=%repo%\artifacts\packages\%~1\Dependency\Shipping"
set "authoring="
set "core="
for %%P in ("%feed%\FSharp.Analyzers.Authoring.*.nupkg") do set "authoring=%%~nP"
for %%P in ("%feed%\FSharp.Core.*.nupkg") do set "core=%%~nP"
if not defined authoring exit /b 1
if not defined core exit /b 1
set "AnalyzerContractsVersion=%authoring:FSharp.Analyzers.Authoring.=%"
set "FSharpCoreImplicitPackageVersion=%core:FSharp.Core.=%"
set "RestoreAdditionalProjectSources=%feed%"
set "BUILDING_USING_DOTNET="
rem CI agents that already have the SDK use the dotnet on PATH, without a repository .dotnet folder.
set "dotnet=%repo%\.dotnet\dotnet.exe"
if not exist "%dotnet%" set "dotnet=dotnet"
rem Each build reuses the package version, so restore it fresh.
if exist "%~dp0packages" rd /s /q "%~dp0packages"
"%dotnet%" test --project "%~dp0Tests\Tests.fsproj" -c %~1 || exit /b 1
"%dotnet%" build "%~dp0Consumer\Consumer.fsproj" -c %~1 "-p:RepositoryRoot=%repo%"
exit /b %errorlevel%
