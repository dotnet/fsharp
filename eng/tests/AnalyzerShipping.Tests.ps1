param(
    [string] $Configuration = 'Release',
    [switch] $SkipPackages
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = (Resolve-Path "$PSScriptRoot\..\..").Path
$dotnet = Join-Path $root '.dotnet\dotnet.exe'
if ($env:OS -ne 'Windows_NT' -or -not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
$failures = [Collections.Generic.List[string]]::new()
$product = Join-Path $root 'src\Microsoft.FSharp.Compiler\Microsoft.FSharp.Compiler.fsproj'
$output = & $dotnet msbuild $product -nologo -p:DISABLE_ARCADE=false -p:FSHARPCORE_USE_PACKAGE=false -p:DotNetBuild=true -p:DotNetBuildSourceOnly=true -getItem:DependentProjects,ProjectReference
if ($LASTEXITCODE -ne 0) { throw 'Cannot evaluate the product package graph.' }
$items = ($output | ConvertFrom-Json).Items
$dependentProjects = $items.DependentProjects.Filename
$restoredProjects = ($items.ProjectReference | Where-Object { $_.PSObject.Properties['ReferenceOutputAssembly'] -and $_.ReferenceOutputAssembly -eq 'false' }).Filename

foreach ($name in 'Contracts', 'Authoring', 'Cli', 'BannedApi', 'PublicApi', 'Testing') {
    $id = "FSharp.Analyzers.$name"
    if ($id -notin $dependentProjects) { $failures.Add("The product build omits $id.") }
    if ($id -notin $restoredProjects) { $failures.Add("The initial product restore omits $id.") }
    $project = Join-Path $root "src\$id\$id.fsproj"
    $output = & $dotnet msbuild $project -nologo "-p:Configuration=$Configuration" -p:DISABLE_ARCADE=false -p:FSHARPCORE_USE_PACKAGE=false -getProperty:VersionPrefix,AnalyzerContractsVersionPrefix,PackageReadmeFile,TargetFramework,FSMajorVersion,FSMinorVersion
    if ($LASTEXITCODE -ne 0) { throw "Cannot evaluate $project" }
    $properties = ($output | ConvertFrom-Json).Properties
    if ($properties.VersionPrefix -ne $properties.AnalyzerContractsVersionPrefix) {
        $failures.Add("$id must use the analyzer package version.")
    }
    if ($properties.PackageReadmeFile -ne 'README.md') {
        $failures.Add("$id must declare its package readme.")
    }
    if ($SkipPackages) { continue }

    $packages = Get-ChildItem "$root\artifacts\packages\$Configuration\Dependency\Shipping" -Filter "$id.*.nupkg" -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -notlike '*.symbols.nupkg' }
    $package = $packages | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $package) {
        $failures.Add("$id package is missing.")
        continue
    }
    foreach ($kind in 'Release', 'PreRelease') {
        if (-not (Get-ChildItem "$root\artifacts\packages\$Configuration\Dependency\$kind" -Filter "$id.$($properties.VersionPrefix)*.nupkg" -ErrorAction SilentlyContinue)) {
            $failures.Add("$id has no $kind package.")
        }
    }
    $zip = [IO.Compression.ZipFile]::OpenRead($package.FullName)
    try {
        $files = @($zip.Entries.FullName)
        if ($name -eq 'Cli' -and ($files -match '/(AssemblyCheck|fslex|fsyacc)(\.|$)|/SkipVerifyEmbeddedPdb\.txt$')) {
            $failures.Add('The CLI package contains compiler build helpers.')
        }
        $reader = [IO.StreamReader]::new($zip.GetEntry("$id.nuspec").Open())
        try { $nuspec = [xml] $reader.ReadToEnd() } finally { $reader.Dispose() }
        $metadata = $nuspec.package.metadata
        $dependencyNodes = $metadata.SelectNodes('.//*[local-name()="dependency"]')
        $dependencies = @($dependencyNodes | ForEach-Object id)
        if ($name -eq 'Authoring' -and ($dependencies -join ';') -ne 'FSharp.Analyzers.Contracts') {
            $failures.Add('Authoring must depend only on analyzer contracts.')
        }
        $coreFloor = "$($properties.FSMajorVersion).$($properties.FSMinorVersion).100"
        if ($name -eq 'Contracts' -and ($dependencyNodes | Where-Object id -eq 'FSharp.Core').version -ne $coreFloor) {
            $failures.Add("Contracts must depend on FSharp.Core $coreFloor or later.")
        }
        if ($name -in 'BannedApi', 'PublicApi' -and
            $null -eq $metadata.SelectSingleNode('*[local-name()="developmentDependency" and text()="true"]')) {
            $failures.Add("$id must be a development dependency.")
        }
        if ($name -eq 'Testing') {
            $ranges = @{}
            foreach ($dependency in $dependencyNodes) {
                $ranges[$dependency.id] = $dependency.version
            }
            $fcs = Get-ChildItem "$root\artifacts\packages\$Configuration\Dependency\Shipping" -Filter 'FSharp.Compiler.Service.*.nupkg' |
                Where-Object { $_.Name -notlike '*.symbols.nupkg' } |
                Sort-Object LastWriteTime -Descending | Select-Object -First 1
            $exact = { param($range, $version) $range -in "[$version]", "[$version, $version]" }
            if (-not $fcs -or -not (& $exact $ranges['FSharp.Analyzers.Contracts'] $metadata.version) -or
                -not (& $exact $ranges['FSharp.Compiler.Service'] $fcs.BaseName.Substring('FSharp.Compiler.Service.'.Length))) {
                $failures.Add('Testing must depend on the exact build versions of FCS and analyzer contracts.')
            }
            if ($dependencies | Where-Object { $_ -notin 'FSharp.Analyzers.Contracts', 'FSharp.Compiler.Service', 'FSharp.Core' }) {
                $failures.Add('Testing has unexpected package dependencies.')
            }
        }
        if (($metadata.version -split '-')[0] -ne $properties.VersionPrefix) {
            $failures.Add("$id has the wrong package version.")
        }
        foreach ($file in @('README.md', "$($metadata.icon)")) {
            if ($file -notin $files) { $failures.Add("$id omits $file.") }
        }
        if ($metadata.license.InnerText -ne 'MIT' -or -not $metadata.repository.url -or -not $metadata.description) {
            $failures.Add("$id has incomplete package metadata.")
        }
        $required = switch ($name) {
            Contracts { 'lib/netstandard2.0/FSharp.Analyzers.Contracts.dll' }
            Authoring { 'build/FSharp.Analyzers.Authoring.targets'; 'buildMultiTargeting/FSharp.Analyzers.Authoring.targets'; 'skills/port-roslyn-analyzer/SKILL.md'; 'lib/netstandard2.0/_._' }
            Testing { 'lib/netstandard2.0/FSharp.Analyzers.Testing.dll'; 'lib/netstandard2.0/FSharp.Analyzers.Testing.xml' }
            Cli {
                $tools = "tools/$($properties.TargetFramework)/any"
                "$tools/DotnetToolSettings.xml"
                "$tools/FSharp.Analyzers.Cli.dll"
                "$tools/FSharp.Analyzers.Contracts.dll"
                "$tools/FSharp.Compiler.Service.dll"
                "$tools/FSharp.Core.dll"
                "$tools/FSharp.Analyzers.Cli.deps.json"
                "$tools/FSharp.Analyzers.Cli.runtimeconfig.json"
            }
            default { "analyzers/dotnet/fs/$id.dll" }
        }
        foreach ($file in $required) {
            if ($file -notin $files) { $failures.Add("$id omits $file.") }
        }
        Write-Host "$($package.Name): $($files.Count) files"
    }
    finally { $zip.Dispose() }
}


if ($env:OS -eq 'Windows_NT') {
    $setup = Join-Path $root 'setup\Swix\Microsoft.FSharp.Compiler.MSBuild\Microsoft.FSharp.Compiler.MSBuild.csproj'
    $swr = & $dotnet msbuild $setup -nologo -t:PrepareForBuild,_GenerateSwrFile "-p:Configuration=$Configuration" -p:DISABLE_ARCADE=false -getProperty:_SwrFilePath
    if ($LASTEXITCODE -ne 0) { throw 'Cannot generate the desktop compiler install manifest.' }
    $section = [regex]::Match((Get-Content $swr -Raw), '(?ms)^folder "InstallDir:Common7\\IDE\\CommonExtensions\\Microsoft\\FSharp\\Tools"\r?\n(.*?)(?=^folder|\z)').Groups[1].Value
    if ($section -notmatch 'source="[^"]*\\FSharp\.Analyzers\.Contracts\.dll"') {
        $failures.Add('The desktop compiler install omits analyzer contracts.')
    }
}

if ($failures.Count) { throw ($failures -join [Environment]::NewLine) }
Write-Host 'Analyzer shipping checks passed.'
