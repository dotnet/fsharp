#
# This script controls the F# build process. This encompasess everything from build, testing to
# publishing of NuGet packages. The intent is to structure it to allow for a simple flow of logic
# between the following phases:
#
#   - restore
#   - build
#   - sign
#   - pack
#   - test
#   - publish
#
# Each of these phases has a separate command which can be executed independently. For instance
# it's fine to call `build.ps1 -build -testDesktop` followed by repeated calls to
# `.\build.ps1 -testDesktop`.

[CmdletBinding(PositionalBinding = $false)]
param (
    [string][Alias('c')]$configuration = "Debug",
    [string][Alias('v')]$verbosity = "m",
    [string]$msbuildEngine = "vs",

    # Actions
    [switch][Alias('r')]$restore,
    [switch]$noRestore,
    [switch][Alias('b')]$build,
    [switch]$rebuild,
    [switch]$sign,
    [switch]$noSign,
    [switch]$pack,
    [switch]$publish,
    [switch]$launch,
    [switch]$help,

    # Options
    [switch][Alias('proto')]$bootstrap,
    [string]$bootstrapConfiguration = "Proto",
    [string]$bootstrapTfm = "",
    [string]$fsharpNetCoreProductTfm = "",
    [switch][Alias('bl')]$binaryLog = $true,
    [switch][Alias('nobl')]$excludeCIBinaryLog = $false,
    [switch][Alias('nolog')]$noBinaryLog = $false,
    [switch]$ci,
    [switch]$official,
    [switch]$procdump,
    [switch]$deployExtensions,
    [switch]$prepareMachine,
    [bool][Alias('mt')]$msbuildMultiThreaded = $true,
    [bool]$nodeReuse = $false,
    [switch]$useGlobalNuGetCache = $true,
    [switch]$dontUseGlobalNuGetCache = $false,
    [switch]$warnAsError = $true,
    [string]$warnNotAsError = "",
    [switch][Alias('test')]$testDesktop,
    [string]$testDesktopBatch = "",
    [switch]$testCoreClr,
    [switch]$testUsingModules,
    [switch]$testCambridge,
    [switch]$testCompiler,
    [switch]$testCompilerService,
    [switch]$testCompilerComponentTests,
    [switch]$testFSharpCore,
    [switch]$testIntegration,
    [switch]$testScripting,
    [switch]$testVs,
    [switch]$testApex,
    [switch]$testAll,
    [switch]$testAllButIntegration,
    [switch]$testAllButIntegrationAndAot,
    [switch]$testpack,
    [switch]$testAOT,
    [switch]$testEditor,
    [switch]$testHotReload,
    [string]$officialSkipTests = "false",
    [switch]$noVisualStudio,
    [switch][Alias('pb')]$productBuild,
    [switch]$fromVMR,
    [switch]$skipBuild,
    [switch]$compressAllMetadata,
    [switch]$buildnorealsig = $true,
    [switch]$verifypackageshipstatus = $false,
    [parameter(ValueFromRemainingArguments = $true)][string[]]$properties)

Set-StrictMode -version 2.0
$ErrorActionPreference = "Stop"

$BuildCategory = ""
$BuildMessage = ""
$bootstrapMultiThreaded = !$PSBoundParameters.ContainsKey('msbuildMultiThreaded') -or $msbuildMultiThreaded

$desktopTargetFramework = "net472"
# Read product TFM from centralized source of truth via MSBuild
$coreclrTargetFramework = (& $PSScriptRoot/common/dotnet.ps1 msbuild $PSScriptRoot/TargetFrameworks.props --getProperty:FSharpNetCoreProductTargetFramework).Trim()

# Set defaults for bootstrapTfm and fsharpNetCoreProductTfm if not provided
if ($bootstrapTfm -eq "") {
    $bootstrapTfm = $coreclrTargetFramework
}
if ($fsharpNetCoreProductTfm -eq "") {
    $fsharpNetCoreProductTfm = $coreclrTargetFramework
}

function Print-Usage() {
    Write-Host "Common settings:"
    Write-Host "  -configuration <value>        Build configuration: 'Debug' or 'Release' (short: -c)"
    Write-Host "  -verbosity <value>            Msbuild verbosity: q[uiet], m[inimal], n[ormal], d[etailed], and diag[nostic]"
    Write-Host "  -deployExtensions             Deploy built vsixes"
    Write-Host "  -binaryLog                    Create MSBuild binary log (short: -bl)"
    Write-Host "  -noLog                        Turn off logging (short: -nolog)"
    Write-Host "  -excludeCIBinaryLog           When running on CI, allow no binary log (short: -nobl)"
    Write-Host ""
    Write-Host "Actions:"
    Write-Host "  -restore                      Restore packages (short: -r)"
    Write-Host "  -norestore                    Don't restore packages"
    Write-Host "  -build                        Build main solution (short: -b)"
    Write-Host "  -rebuild                      Rebuild main solution"
    Write-Host "  -pack                         Build NuGet packages, VS insertion manifests and installer"
    Write-Host "  -sign                         Sign our binaries"
    Write-Host "  -publish                      Publish build artifacts (e.g. symbols)"
    Write-Host "  -launch                       Launch Visual Studio in developer hive"
    Write-Host "  -help                         Print help and exit"
    Write-Host ""
    Write-Host "Test actions"
    Write-Host "  -testAll                      Run all tests"
    Write-Host "  -testAllButIntegration        Run all but integration tests"
    Write-Host "  -testAllButIntegrationAndAot  Run all but integration and AOT tests"
    Write-Host "  -testCambridge                Run Cambridge tests"
    Write-Host "  -testCompiler                 Run FSharpCompiler unit tests"
    Write-Host "  -testCompilerService          Run FSharpCompilerService unit tests"
    Write-Host "  -testCompilerComponentTests   Run FSharpCompilerService component tests"
    Write-Host "  -testDesktop                  Run tests against full .NET Framework"
    Write-Host "  -testDesktopBatch <1|2|3>       Run a specific batch of the desktop test split (implies -testDesktop)"
    Write-Host "  -testCoreClr                  Run tests against CoreCLR"
    Write-Host "  -testUsingModules             Run aggregate tests concurrently from already-built modules"
    Write-Host "  -testFSharpCore               Run FSharpCore unit tests"
    Write-Host "  -testIntegration              Run F# integration tests"
    Write-Host "  -testScripting                Run Scripting tests"
    Write-Host "  -testVs                       Run F# editor unit tests"
    Write-Host "  -testApex                     Run F# Apex VS integration tests (requires -deployExtensions)"
    Write-Host "  -testpack                     Verify built packages"
    Write-Host "  -testAOT                      Run AOT/Trimming tests"
    Write-Host "  -testEditor                   Run VS Editor tests"
    Write-Host "  -testHotReload                Run the hot reload demo smoke test"
    Write-Host "  -officialSkipTests <bool>     Set to 'true' to skip running tests"
    Write-Host ""
    Write-Host "Advanced settings:"
    Write-Host "  -ci                           Set when running on CI server"
    Write-Host "  -official                     Set when building an official build"
    Write-Host "  -bootstrap                    Build using a bootstrap compiler"
    Write-Host "  -msbuildEngine <value>        Msbuild engine to use to run build ('dotnet', 'vs', or unspecified)."
    Write-Host "  -procdump                     Monitor test runs with procdump"
    Write-Host "  -prepareMachine               Prepare machine for CI run, clean up processes after build"
    Write-Host "  -msbuildMultiThreaded <value> Sets MSBuild's multi-threaded mode, i.e. the -mt switch ('1' or '0') (short: -mt)"
    Write-Host "  -nodeReuse <value>            Sets nodereuse msbuild parameter ('1' or '0')"
    Write-Host "  -dontUseGlobalNuGetCache      Do not use the global NuGet cache"
    Write-Host "  -noVisualStudio               Only build fsc and fsi as .NET Core applications. No Visual Studio required. '-configuration', '-verbosity', '-norestore', '-rebuild' are supported."
    Write-Host "  -productBuild                 Build the repository in product-build mode."
    Write-Host "  -fromVMR                      Set when building from within the VMR."
    Write-Host "  -skipbuild                    Skip building product"
    Write-Host "  -compressAllMetadata          Build product with compressed metadata"
    Write-Host "  -buildnorealsig               Build product with realsig- (default use realsig+, where necessary)"
    Write-Host "  -verifypackageshipstatus      Verify whether the packages we are building have already shipped to nuget"
    Write-Host "  -warnNotAsError <codes>       Suppress specific warnings from being treated as errors (semi-colon delimited)"
    Write-Host ""
    Write-Host "Command line arguments starting with '/p:' are passed through to MSBuild."
}

function Invoke-HotReloadDemoSmokeTest([string] $dotnetExe) {
    if ($script:HotReloadDemoSmokeTestExecuted) {
        return
    }

    $demoDirectory = Join-Path $RepoRoot "tests/projects/HotReloadDemo/HotReloadDemoApp"
    if (-not (Test-Path $demoDirectory)) {
        Write-Verbose "Hot reload demo directory not found; skipping smoke test."
        $script:HotReloadDemoSmokeTestExecuted = $True
        return
    }

    Write-Host "Running hot reload demo smoke test..."

    $previousValue = [System.Environment]::GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES", "Process")
    $output = @()
    $exitCode = 0
    try {
        [System.Environment]::SetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES", "debug", "Process")

        Push-Location $demoDirectory
        try {
            $output = & $dotnetExe run -- --scripted 2>&1
            $exitCode = $LASTEXITCODE
        }
        finally {
            Pop-Location
        }
    }
    finally {
        [System.Environment]::SetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES", $previousValue, "Process")
    }

    $output | ForEach-Object { Write-Host $_ }

    if ($exitCode -ne 0) {
        throw "Hot reload demo smoke test failed with exit code $exitCode"
    }

    if (-not ($output -match "Scripted run succeeded: emitted")) {
        throw "Hot reload demo smoke test did not report success marker"
    }

    $script:HotReloadDemoSmokeTestExecuted = $True
}

# Process the command line arguments and establish defaults for the values which are not
# specified.
function Process-Arguments() {
    if ($help -or (($properties -ne $null) -and ($properties.Contains("/help") -or $properties.Contains("/?")))) {
        Print-Usage
        exit 0
    }

    if ($dontUseGlobalNugetCache -or $ci) {
        $script:useGlobalNugetCache = $False
    }

    $script:HotReloadDemoSmokeTestExecuted = $False

    if ($testAll) {
        $script:testDesktop = $True
        $script:testCoreClr = $True
        $script:testIntegration = $True
        $script:testVs = $True
        $script:testAOT = $True
    }

    if ($testAllButIntegration) {
        $script:testDesktop = $True
        $script:testCoreClr = $True
        $script:testIntegration = $False
        $script:testVs = $True
        $script:testAOT = $True
    }

    if($testAllButIntegrationAndAot) {
        $script:testDesktop = $True
        $script:testCoreClr = $True
        $script:testIntegration = $False
        $script:testVs = $True
        $script:testEditor = $True
    }

    if($script:testVs) {
        $script:testEditor = $True
    }

    if ($script:testDesktopBatch -ne "") {
        $script:testDesktop = $True
    }

    if ([System.Boolean]::Parse($script:officialSkipTests)) {
        $script:testAll = $False
        $script:testAllButIntegration = $False
        $script:testAllButIntegrationAndAot = $False
        $script:testCambridge = $False
        $script:testCompiler = $False
        $script:testCompilerService = $False
        $script:testDesktop = $False
        $script:testCoreClr = $False
        $script:testFSharpCore = $False
        $script:testIntegration = $False
        $script:testVs = $False
        $script:testpack = $False
        $script:testAOT = $False
        $script:verifypackageshipstatus = $True
    }

    if ($noRestore) {
        $script:restore = $False;
    }

    if ($noSign) {
        $script:sign = $False;
    }

    if ($testpack) {
        $script:pack = $True;
    }

    if ($noBinaryLog) {
        $script:binaryLog = $False;
    }

    if ($compressAllMetadata) {
        $script:compressAllMetadata = $True;
    }

    if ($buildnorealsig) {
        $script:buildnorealsig = $True
        $env:FSHARP_REALSIG="false"
    }
    else {
        $script:buildnorealsig = $False
        $env:FSHARP_REALSIG="true"
    }
    if ($verifypackageshipstatus) {
        $script:verifypackageshipstatus = $True;
    }

    if ($testAOT) {
        $script:pack = $True;
    }

    foreach ($property in $properties) {
        if (!$property.StartsWith("/p:", "InvariantCultureIgnoreCase") -and !$property.StartsWith("/clp:", "InvariantCultureIgnoreCase")) {
            Write-Host "Invalid argument: $property"
            Print-Usage
            exit 1
        }
    }
}

function Update-Arguments() {
    if ($script:noVisualStudio) {
        $script:bootstrapTfm = $script:coreclrTargetFramework
        $script:msbuildEngine = "dotnet"
    }

    if ($bootstrapTfm -eq $script:coreclrTargetFramework) {
        if (-Not (Test-Path "$ArtifactsDir\Bootstrap\fsc\fsc.runtimeconfig.json")) {
            $script:bootstrap = $True
        }
    }
    else {
        if (-Not (Test-Path "$ArtifactsDir\Bootstrap\fsc\fsc.exe") -or (Test-Path "$ArtifactsDir\Bootstrap\fsc\fsc.runtimeconfig.json")) {
            $script:bootstrap = $True
        }
    }
}


function BuildSolution([string] $solutionName, $packSolution) {
    Write-Host "${solutionName}:"

    $bl = if ($binaryLog) { "/bl:" + (Join-Path $LogDir "Build.$solutionName.binlog") } else { "" }
    $projects = Join-Path $RepoRoot $solutionName
    $officialBuildId = if ($official) { $env:BUILD_BUILDNUMBER } else { "" }
    $toolsetBuildProj = InitializeToolset
    $quietRestore = !$ci
    $testTargetFrameworks = if ($testCoreClr) { $script:coreclrTargetFramework } else { "" }

    # Do not set the property to true explicitly, since that would override value projects might set.
    $suppressExtensionDeployment = if (!$deployExtensions) { "/p:DeployExtension=false" } else { "" }

    $BUILDING_USING_DOTNET_ORIG = $env:BUILDING_USING_DOTNET

    $env:BUILDING_USING_DOTNET="false"

    $pack = if ($packSolution -eq $False) {""} else {$pack}

    $msbuildWarnNotAsError = if ($warnAsError -and $warnNotAsError -ne "") { "/warnNotAsError:$warnNotAsError" } else { "" }

    MSBuild $toolsetBuildProj `
        $bl `
        /p:Configuration=$configuration `
        /p:Projects=$projects `
        /p:RepoRoot=$RepoRoot `
        /p:Restore=$restore `
        /p:Build=$build `
        /p:DotNetBuild=$productBuild `
        /p:DotNetBuildFromVMR=$fromVMR `
        /p:Rebuild=$rebuild `
        /p:Pack=$pack `
        /p:Sign=$sign `
        /p:Publish=$publish `
        /p:ContinuousIntegrationBuild=$ci `
        /p:OfficialBuildId=$officialBuildId `
        /p:QuietRestore=$quietRestore `
        /p:QuietRestoreBinaryLog=$binaryLog `
        /p:TestTargetFrameworks=$testTargetFrameworks `
        /p:CompressAllMetadata=$CompressAllMetadata `
        /p:BuildNoRealsig=$buildnorealsig `
        /v:$verbosity `
        $suppressExtensionDeployment `
        @properties `
        $msbuildWarnNotAsError

    $env:BUILDING_USING_DOTNET=$BUILDING_USING_DOTNET_ORIG
}

function TestAndAddToPath([string] $testPath) {
    if (Test-Path $testPath) {
        $env:PATH = "$testPath;$env:PATH"
        Write-Host "Added [$testPath] to the path."
    }
}

function UpdatePath() {
    # add highest framework dir
    $subdir = ""
    foreach ($child in Get-ChildItem "$env:WINDIR\Microsoft.NET\Framework\v4.0.?????") {
        $subdir = $child
    }
    TestAndAddToPath $subdir

    # add windows SDK dir for ildasm.exe
    foreach ($child in Get-ChildItem "${env:ProgramFiles(x86)}\Microsoft SDKs\Windows\v10.0A\bin\NETFX 4.* Tools") {
        $subdir = $child
    }
    TestAndAddToPath $subdir

    TestAndAddToPath "$ArtifactsDir\bin\fsc\$configuration\$script:desktopTargetFramework"
    TestAndAddToPath "$ArtifactsDir\bin\fsiAnyCpu\$configuration\$script:desktopTargetFramework"
}

function VerifyAssemblyVersionsAndSymbols() {
    $assemblyVerCheckPath = Join-Path $ArtifactsDir "Bootstrap\AssemblyCheck\AssemblyCheck.dll"

    # Only verify versions on CI or official build
    if ($ci -or $official) {
        $dotnetPath = InitializeDotNetCli
        $dotnetExe = Join-Path $dotnetPath "dotnet.exe"
        Exec-Console $dotnetExe """$assemblyVerCheckPath"" ""$ArtifactsDir"""
    }
}

function TestUsingMSBuild([string] $testProject, [string] $targetFramework, [string] $settings = "") {

    $dotnetPath = InitializeDotNetCli
    $dotnetExe = Join-Path $dotnetPath "dotnet.exe"
    $projectName = [System.IO.Path]::GetFileNameWithoutExtension($testProject)

    $testResultsDir = "$ArtifactsDir\TestResults\$configuration"
    $testBinLogPath = "$LogDir\${projectName}_$targetFramework.binlog"

    # MTP requires --solution flag for .sln/.slnx files
    $testTarget = if ($testProject.EndsWith('.sln') -or $testProject.EndsWith('.slnx')) { "--solution ""$testProject""" } else { "--project ""$testProject""" }

    # Xunit XML report via XunitXml.TestLogger with CI-friendly filenames
    $jobName = if ($env:SYSTEM_JOBNAME) { $env:SYSTEM_JOBNAME } else { "local" }
    $xunitLogFileName = "{assembly}.{framework}.${jobName}.xml"
    $reportArgs = "--report-spekt-xunit --report-spekt-xunit-filename ""$xunitLogFileName"""

    $test_args = "test $testTarget -c $configuration -f $targetFramework $reportArgs --results-directory ""$testResultsDir"" /bl:""$testBinLogPath"""
    # MTP HangDump extension replaces VSTest --blame-hang-timeout
    $test_args += " --hangdump --hangdump-timeout 5m --hangdump-type Full"

    if (-not $noVisualStudio -or $norestore) {
        $test_args += " --no-restore"
    }

    if (-not $noVisualStudio) {
        $test_args += " --no-build"
    }

    $test_args += " $settings"

    Write-Host("$test_args")

    Exec-Console $dotnetExe $test_args
}

# Runs the Apex VS integration tests. These are a classic MSTest (VSTest) project, NOT part of the
# repo's Microsoft.Testing.Platform 'dotnet test' path, and they drive a real VS instance via the Apex
# UI-automation framework — so they are launched with vstest.console.exe (from the installed VS).
# The project is intentionally excluded from VisualFSharp.slnx (its dependencies must version-match the
# VS it drives), so this builds it explicitly. It also must match a specific VS version
# (MicrosoftTestApexVisualStudioVersion); if the installed VS does not match, the run is skipped rather
# than producing confusing Apex/VS-mismatch failures. The F# VSIX must be deployed into the RoslynDev
# hive first (build with -deployExtensions); Apex launches devenv /rootsuffix RoslynDev.

# ===== BEGIN Apex CI diagnostics helpers (Phase 2, TEMPORARY — revert once the CI hang is understood) =====
# On CI the Apex host failed with "Timed out ... trying get running object": devenv started but never
# registered its DTE automation object in the ROT. These helpers (a) make sure devenv has an interactive
# console desktop (the usual reason DTE never registers) and (b) collect the RoslynDev-hive logs so we can
# tell an interactive-desktop problem apart from an F# VSIX / package load failure.
function Capture-ApexScreenshot([string] $path) {
    # Returns $true only if a screenshot could be taken, which implies an interactive desktop is attached.
    try {
        Add-Type -AssemblyName System.Windows.Forms -ErrorAction Stop
        Add-Type -AssemblyName System.Drawing -ErrorAction Stop
        $bounds = [System.Windows.Forms.SystemInformation]::VirtualScreen
        $bmp = New-Object System.Drawing.Bitmap $bounds.Width, $bounds.Height
        $gfx = [System.Drawing.Graphics]::FromImage($bmp)
        try {
            $gfx.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
            $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
            Write-Host "Captured screenshot to '$path'."
            return $true
        } finally {
            $gfx.Dispose(); $bmp.Dispose()
        }
    } catch {
        Write-Host "Screenshot capture failed (no interactive desktop?): $($_.Exception.Message)"
        return $false
    }
}

function Prepare-ApexInteractiveSession([string] $screenshotPath) {
    # Mirrors dotnet/roslyn's Setup-IntegrationTestRun: if the desktop is not interactive, reconnect the
    # session to the console so devenv can publish its DTE automation object; then minimize other windows.
    if (-not (Capture-ApexScreenshot $screenshotPath)) {
        Write-Host "No interactive desktop detected; attempting to reconnect the session to the console."
        try {
            $quserItems = ((quser $env:USERNAME | Select-Object -Skip 1) -split '\s+')
            $sessionId = $quserItems[2]
            if ($sessionId -eq 'Disc') { $sessionId = $quserItems[1] }
            Write-Host "tscon $sessionId /dest:console"
            tscon $sessionId /dest:console
            Start-Sleep -Seconds 3
            [void](Capture-ApexScreenshot $screenshotPath)
        } catch {
            Write-Host "##vso[task.logissue type=warning]Failed to reconnect session to console: $($_.Exception.Message)"
        }
    }

    try {
        (New-Object -ComObject "Shell.Application").MinimizeAll()
    } catch {
        Write-Host "MinimizeAll failed: $($_.Exception.Message)"
    }
}

function Collect-ApexDiagnostics([string] $screenshotPath, [string] $destination) {
    # After-run screenshot plus the RoslynDev experimental-hive logs. ActivityLog.xml records whether the
    # F# package failed to load; ComponentModelCache\*.err records MEF composition failures.
    [void](Capture-ApexScreenshot $screenshotPath)

    $roamingVs = Join-Path $env:USERPROFILE "AppData\Roaming\Microsoft\VisualStudio"
    $localVs   = Join-Path $env:USERPROFILE "AppData\Local\Microsoft\VisualStudio"

    if (Test-Path $roamingVs) {
        foreach ($hiveDir in @(Get-ChildItem -Path $roamingVs -Directory -Filter "*RoslynDev" -ErrorAction SilentlyContinue)) {
            foreach ($name in @("ActivityLog.xml", "ActivityLog.xsl")) {
                $src = Join-Path $hiveDir.FullName $name
                if (Test-Path $src) {
                    Copy-Item $src (Join-Path $destination "$($hiveDir.Name)-$name") -Force -ErrorAction SilentlyContinue
                    Write-Host "Collected $src"
                }
            }
        }
    }
    if (Test-Path $localVs) {
        foreach ($hiveDir in @(Get-ChildItem -Path $localVs -Directory -Filter "*RoslynDev" -ErrorAction SilentlyContinue)) {
            $mefErr = Join-Path $hiveDir.FullName "ComponentModelCache\Microsoft.VisualStudio.Default.err"
            if (Test-Path $mefErr) {
                Copy-Item $mefErr (Join-Path $destination "$($hiveDir.Name)-Microsoft.VisualStudio.Default.err") -Force -ErrorAction SilentlyContinue
                Write-Host "Collected $mefErr"
            }
        }
    }
}
# ===== END Apex CI diagnostics helpers (Phase 2) =====

function TestApexUsingVSTest([string] $targetFramework) {
    $projectName = "FSharp.Editor.Apex.IntegrationTests"
    $apexProject = Join-Path $RepoRoot "vsintegration\tests\$projectName\$projectName.csproj"

    # Create the results directory up-front so the CI 'publish test logs' step never fails on a missing
    # path, even when the run is skipped below (a marker file records the skip reason).
    $testResultsDir = "$ArtifactsDir\TestResults\$configuration"
    Create-Directory $testResultsDir

    # The Apex package (MicrosoftTestApexVisualStudioVersion) is pinned to a VS 18.x build. Because the
    # installed VS differs by machine (CI's image trails a dev's local install and they rarely share the
    # same minor), gate on the MAJOR version by default so any VS 18.x can run the tests; set
    # FSHARP_APEX_VS_VERSION to a stricter prefix (e.g. "18.9") to force an exact minor.
    $expectedVsVersion = if (${env:FSHARP_APEX_VS_VERSION}) { ${env:FSHARP_APEX_VS_VERSION} } else { "18" }

    # Determine which VS will run the tests, and gate on its version. An explicit
    # VisualStudio.InstallationUnderTest.Path override is trusted (gate skipped); otherwise enumerate
    # ALL installed VS instances (not just the latest) and pick one whose version starts with the target
    # prefix, skipping the run if none match rather than producing confusing Apex/VS-mismatch errors.
    $overridePath = ${env:VisualStudio.InstallationUnderTest.Path}
    if ($overridePath) {
        Write-Host "Using explicit VisualStudio.InstallationUnderTest.Path=$overridePath (VS version gate skipped)."
        $vsDir = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $overridePath))
    }
    else {
        $vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
        # Query the properties separately (parallel arrays in a stable order) instead of parsing
        # `-format json`: Windows PowerShell 5.1's ConvertFrom-Json mishandles vswhere's multi-instance
        # JSON array (it collapses the instances into one object with array-valued properties), which
        # would make every version comparison fail. Build.ps1 runs under Windows PowerShell 5.1.
        $versions = @()
        $paths = @()
        $names = @()
        if (Test-Path $vswhere) {
            $versions = @(& $vswhere -all -prerelease -products * -property installationVersion)
            $paths    = @(& $vswhere -all -prerelease -products * -property installationPath)
            $names    = @(& $vswhere -all -prerelease -products * -property displayName)
        }
        $found = $versions -join ', '

        # Print the full VS inventory for diagnostics (helps explain a skip on CI). Always logged.
        Write-Host "Visual Studio instances found by vswhere ($($versions.Count)) [vswhere: $vswhere]:"
        if ($versions.Count -eq 0) {
            Write-Host "  (none)"
        }
        for ($k = 0; $k -lt $versions.Count; $k++) {
            $mm = ($versions[$k] -split '\.')[0..1] -join '.'
            $hasIde = Test-Path (Join-Path $paths[$k] "Common7\IDE\devenv.exe")
            $name = if ($k -lt $names.Count) { $names[$k] } else { "" }
            Write-Host ("  [{0}] version={1} (major.minor {2}) devenv={3} name='{4}' path={5}" -f $k, $versions[$k], $mm, $hasIde, $name, $paths[$k])
        }

        # Among installs whose version starts with the target prefix (major, or an explicit major.minor)
        # and that actually have an IDE (devenv.exe — excludes Build Tools / incomplete installs), pick
        # the LOWEST version: it is closest to the pinned Apex minor, and "Apex older than VS" is the
        # safer cross-minor direction than the reverse.
        $vsDir = $null
        $selectedVersion = $null
        $versionMatchPath = $null
        $candidates = for ($k = 0; $k -lt $versions.Count; $k++) {
            if ($versions[$k] -like "$expectedVsVersion.*") {
                [PSCustomObject]@{ Version = $versions[$k]; Path = $paths[$k] }
            }
        }
        $candidates = @($candidates | Sort-Object { [version]$_.Version })
        foreach ($c in $candidates) {
            if (-not $versionMatchPath) { $versionMatchPath = $c.Path }
            if (Test-Path (Join-Path $c.Path "Common7\IDE\devenv.exe")) {
                $vsDir = $c.Path.TrimEnd("\")
                $selectedVersion = $c.Version
                break
            }
        }

        if (-not $vsDir) {
            if ($versionMatchPath) {
                Write-Host "##vso[task.logissue type=warning]Found VS $expectedVsVersion ($versionMatchPath) but no devenv.exe under Common7\IDE (incomplete install, Build Tools, or a VS update in progress); skipping Apex integration tests (non-gating)."
                Write-Host "Skipping Apex tests: VS $expectedVsVersion present but devenv.exe missing at [$versionMatchPath]. If VS was updating, retry once it finishes."
            }
            else {
                Write-Host "##vso[task.logissue type=warning]No installed VS matches the Apex target $expectedVsVersion (found: $found); skipping Apex integration tests (non-gating)."
                Write-Host "Skipping Apex tests: no VS $expectedVsVersion found among installs [$found]. Set FSHARP_APEX_VS_VERSION or VisualStudio.InstallationUnderTest.Path to run against a different install."
            }
            Set-Content -Path (Join-Path $testResultsDir "apex-tests-skipped.txt") -Value "Apex integration tests skipped: no usable VS matching target $expectedVsVersion (installed: $found)."
            return
        }
        Write-Host "Selected VS $selectedVersion at '$vsDir' for the Apex tests (target $expectedVsVersion)."
        # This process env var propagates to the child vstest.console -> testhost -> Apex processes.
        ${env:VisualStudio.InstallationUnderTest.Path} = Join-Path $vsDir "Common7\IDE\devenv.exe"
    }

    $vstestConsole = @(
        (Join-Path $vsDir "Common7\IDE\CommonExtensions\Microsoft\TestWindow\vstest.console.exe"),
        (Join-Path $vsDir "Common7\IDE\Extensions\TestPlatform\vstest.console.exe")
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $vstestConsole) {
        throw "vstest.console.exe not found under '$vsDir' (looked in CommonExtensions\Microsoft\TestWindow and Extensions\TestPlatform)."
    }

    # Build the Apex test project explicitly (it is intentionally excluded from VisualFSharp.slnx).
    $dotnetPath = InitializeDotNetCli
    $dotnetExe = Join-Path $dotnetPath "dotnet.exe"
    $buildBinLog = "$LogDir\${projectName}_$targetFramework.binlog"
    Exec-Console $dotnetExe "build `"$apexProject`" -c $configuration /bl:`"$buildBinLog`""

    $testAssembly = Join-Path $ArtifactsDir "bin\$projectName\$configuration\$targetFramework\$projectName.dll"
    if (-not (Test-Path $testAssembly)) {
        throw "Apex test assembly not found at '$testAssembly' after build."
    }

    $jobName = if ($env:SYSTEM_JOBNAME) { $env:SYSTEM_JOBNAME } else { "local" }
    $trxFileName = "$projectName.$targetFramework.$jobName.trx"

    $vstestArgs = @(
        $testAssembly,
        "/Platform:x64",
        "/Framework:.NETFramework,Version=v4.7.2",
        "/logger:trx;LogFileName=$trxFileName",
        "/ResultsDirectory:$testResultsDir"
    )

    Write-Host "$vstestConsole $($vstestArgs -join ' ')"

    # ===== BEGIN Apex CI diagnostics (Phase 2, TEMPORARY — revert once the CI hang is understood) =====
    if ($ci) {
        Prepare-ApexInteractiveSession (Join-Path $testResultsDir "apex-before-run.png")
    }
    # ===== END Apex CI diagnostics (Phase 2) =====

    & $vstestConsole @vstestArgs
    $vstestExitCode = $LASTEXITCODE

    # ===== BEGIN Apex CI diagnostics (Phase 2, TEMPORARY — revert once the CI hang is understood) =====
    if ($ci) {
        Collect-ApexDiagnostics (Join-Path $testResultsDir "apex-after-run.png") $testResultsDir
    }
    # ===== END Apex CI diagnostics (Phase 2) =====

    # This leg is non-gating (signal only): a test failure must NOT fail the build. Surface it as a
    # warning and let the published TRX / Tests tab carry the signal. Genuine infra errors (missing
    # assembly / vstest.console) already threw above and remain hard failures.
    if ($vstestExitCode -ne 0) {
        Write-Host "##vso[task.logissue type=warning]Apex integration tests reported failures (vstest.console exit code $vstestExitCode). This leg is non-gating; see the published TRX and the Tests tab."
        Write-Host "Apex tests exit code $vstestExitCode (non-gating; not failing the build)."
    }
}

function TestFromManifest([string] $platform, [string] $selection = "--all") {
    $dotnetPath = InitializeDotNetCli
    $dotnetExe = Join-Path $dotnetPath "dotnet.exe"
    $splitScript = Join-Path $RepoRoot "eng\tests\TestSplit.fsx"
    $splitOutput = & $dotnetExe fsi $splitScript $selection $platform
    if ($LASTEXITCODE -ne 0) { throw "TestSplit.fsx failed with exit code $LASTEXITCODE" }
    $targetFramework = if ($platform -eq "desktop") { $script:desktopTargetFramework } else { $script:coreclrTargetFramework }
    $matchCount = 0
    foreach ($line in $splitOutput) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        if ($line -notmatch '^dotnet test (\S+) --no-build -c Release(?:\s+(.*))?$') {
            throw "Unexpected TestSplit.fsx output: $line"
        }
        $projPath = Join-Path $RepoRoot ($Matches[1] -replace '/', '\')
        $settings = if ($Matches[2]) { $Matches[2].Trim() } else { "" }
        TestUsingMSBuild -testProject $projPath -targetFramework $targetFramework -settings $settings
        $matchCount++
    }
    if ($matchCount -eq 0) { throw "No test commands parsed from TestSplit.fsx output" }
}

function TestUsingModules([string] $platform) {
    $dotnetPath = InitializeDotNetCli
    $dotnetExe = Join-Path $dotnetPath "dotnet.exe"
    $splitScript = Join-Path $RepoRoot "eng\tests\TestSplit.fsx"
    $splitOutput = & $dotnetExe fsi $splitScript --all $platform
    if ($LASTEXITCODE -ne 0) { throw "TestSplit.fsx failed with exit code $LASTEXITCODE" }
    $targetFramework = if ($platform -eq "desktop") { $script:desktopTargetFramework } else { $script:coreclrTargetFramework }
    $extension = if ($platform -eq "desktop") { "exe" } else { "dll" }
    $moduleRoot = Join-Path $ArtifactsDir "bin"
    $modules = @(foreach ($line in $splitOutput) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        if ($line -notmatch '^dotnet test (\S+) --no-build -c Release$') {
            throw "Unexpected TestSplit.fsx output: $line"
        }
        $projectName = [System.IO.Path]::GetFileNameWithoutExtension($Matches[1])
        $module = "$projectName\$configuration\$targetFramework\$projectName.$extension"
        if (-not (Test-Path -LiteralPath (Join-Path $moduleRoot $module) -PathType Leaf)) {
            throw "Test module not found: $(Join-Path $moduleRoot $module)"
        }
        $module
    })
    if ($modules.Count -eq 0) { throw "No test commands parsed from TestSplit.fsx output" }

    $testResultsDir = "$ArtifactsDir\TestResults\$configuration"
    $jobName = if ($env:SYSTEM_JOBNAME) { $env:SYSTEM_JOBNAME } else { "local" }
    $test_args = "test --test-modules ""$($modules -join ';')"" --root-directory ""$moduleRoot"""
    $test_args += " --report-spekt-xunit --report-spekt-xunit-filename ""{assembly}.{framework}.${jobName}.xml"""
    $test_args += " --results-directory ""$testResultsDir"" --hangdump --hangdump-timeout 5m --hangdump-type Full"

    Write-Host $test_args
    Exec-Console $dotnetExe $test_args
}

function Prepare-TempDir() {
    Copy-Item (Join-Path $RepoRoot "tests\Resources\Directory.Build.props") $TempDir
    Copy-Item (Join-Path $RepoRoot "tests\Resources\Directory.Build.targets") $TempDir
}

function DownloadDotnetFrameworkSdk() {
    $dlTempPath = [System.IO.Path]::GetTempPath()
    $dlRandomFile = [System.IO.Path]::GetRandomFileName()
    $net48Dir = Join-Path $dlTempPath $dlRandomFile
    Create-Directory $net48Dir

    $net48Exe = Join-Path $net48Dir "ndp48-devpack-enu.exe"
    $dlLogFilePath = Join-Path $LogDir "dotnet48.install.log"
    Invoke-WebRequest "https://go.microsoft.com/fwlink/?linkid=2088517" -OutFile $net48Exe

    Write-Host "Exec-Console $net48Exe /install /quiet /norestart /log $dlLogFilePath"
    Exec-Console $net48Exe "/install /quiet /norestart /log $dlLogFilePath"
}

function Test-IsAdmin {
    ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole] "Administrator")
}

function TryDownloadDotnetFrameworkSdk() {
    # If we are not running as admin user, don't bother grabbing ndp sdk -- since we don't need sn.exe
    $isAdmin = Test-IsAdmin
    Write-Host "TryDownloadDotnetFrameworkSdk -- Test-IsAdmin = '$isAdmin'"
    if ($isAdmin -eq $true) {
        # Get program files(x86) location
        if (${env:ProgramFiles(x86)} -eq $null) {
            $programFiles = $env:ProgramFiles
        }
        else {
            $programFiles = ${env:ProgramFiles(x86)}
        }

        # Get windowsSDK location for x86
        $windowsSDK_ExecutablePath_x86 = $env:WindowsSDK_ExecutablePath_x86
        $newWindowsSDK_ExecutablePath_x86 = Join-Path "$programFiles" "Microsoft SDKs\Windows\v10.0A\bin\NETFX 4.8 Tools"

        if ($windowsSDK_ExecutablePath_x86 -eq $null) {
            $snPathX86 = Join-Path $newWindowsSDK_ExecutablePath_x86 "sn.exe"
        }
        else {
            $snPathX86 = Join-Path $windowsSDK_ExecutablePath_x86 "sn.exe"
            $snPathX86Exists = Test-Path $snPathX86 -PathType Leaf
            if ($snPathX86Exists -ne $true) {
                $windowsSDK_ExecutablePath_x86 = null
                $snPathX86 = Join-Path $newWindowsSDK_ExecutablePath_x86 "sn.exe"
            }
        }

        $windowsSDK_ExecutablePath_x64 = $env:WindowsSDK_ExecutablePath_x64
        $newWindowsSDK_ExecutablePath_x64 = Join-Path "$programFiles" "Microsoft SDKs\Windows\v10.0A\bin\NETFX 4.8 Tools\x64"

        if ($windowsSDK_ExecutablePath_x64 -eq $null) {
            $snPathX64 = Join-Path $newWindowsSDK_ExecutablePath_x64 "sn.exe"
        }
        else {
            $snPathX64 = Join-Path $windowsSDK_ExecutablePath_x64 "sn.exe"
            $snPathX64Exists = Test-Path $snPathX64 -PathType Leaf
            if ($snPathX64Exists -ne $true) {
                $windowsSDK_ExecutablePath_x86 = null
                $snPathX64 = Join-Path $newWindowsSDK_ExecutablePath_x64 "sn.exe"
            }
        }

        $snPathX86Exists = Test-Path $snPathX86 -PathType Leaf
        Write-Host "pre-dl snPathX86Exists : $snPathX86Exists - '$snPathX86'"
        if ($snPathX86Exists -ne $true) {
            DownloadDotnetFrameworkSdk
        }

        $snPathX86Exists = Test-Path $snPathX86 -PathType Leaf
        if ($snPathX86Exists -eq $true) {
            if ($windowsSDK_ExecutablePath_x86 -ne $newWindowsSDK_ExecutablePath_x86) {
                $windowsSDK_ExecutablePath_x86 = $newWindowsSDK_ExecutablePath_x86
                # x86 environment variable
                Write-Host "set WindowsSDK_ExecutablePath_x86=$WindowsSDK_ExecutablePath_x86"
                [System.Environment]::SetEnvironmentVariable("WindowsSDK_ExecutablePath_x86", "$newWindowsSDK_ExecutablePath_x86", [System.EnvironmentVariableTarget]::Machine)
                $env:WindowsSDK_ExecutablePath_x86 = $newWindowsSDK_ExecutablePath_x86
            }
        }

        # Also update environment variable for x64
        $snPathX64Exists = Test-Path $snPathX64 -PathType Leaf
        if ($snPathX64Exists -eq $true) {
            if ($windowsSDK_ExecutablePath_x64 -ne $newWindowsSDK_ExecutablePath_x64) {
                $windowsSDK_ExecutablePath_x64 = $newWindowsSDK_ExecutablePath_x64
                # x64 environment variable
                Write-Host "set WindowsSDK_ExecutablePath_x64=$WindowsSDK_ExecutablePath_x64"
                [System.Environment]::SetEnvironmentVariable("WindowsSDK_ExecutablePath_x64", "$newWindowsSDK_ExecutablePath_x64", [System.EnvironmentVariableTarget]::Machine)
                $env:WindowsSDK_ExecutablePath_x64 = $newWindowsSDK_ExecutablePath_x64
            }
        }
    }
}

function EnablePreviewSdks() {
    if ($msbuildEngine -eq "dotnet" -or (Test-Path variable:global:_MSBuildExe)) {
        return
    }
    $vsInfo = LocateVisualStudio
    if ($vsInfo -eq $null) {
        # Preview SDKs are allowed when no Visual Studio instance is installed
        return
    }

    $vsId = $vsInfo.instanceId
    $vsMajorVersion = $vsInfo.installationVersion.Split('.')[0]

    $instanceDir = Join-Path ${env:USERPROFILE} "AppData\Local\Microsoft\VisualStudio\$vsMajorVersion.0_$vsId"
    Create-Directory $instanceDir
    $sdkFile = Join-Path $instanceDir "sdk.txt"
    'UsePreviews=True' | Set-Content $sdkFile
}

try {
    $script:BuildCategory = "Build"
    $script:BuildMessage = "Failure preparing build"

    [System.Environment]::SetEnvironmentVariable('DOTNET_ROLL_FORWARD_TO_PRERELEASE', '1', [System.EnvironmentVariableTarget]::User)


    Process-Arguments

    . (Join-Path $PSScriptRoot "build-utils.ps1")

    Update-Arguments

    Push-Location $RepoRoot

    Get-ChildItem ENV: | Sort-Object Name
    Write-Host ""

    if($env:NativeToolsOnMachine) {
        $variable:NativeToolsOnMachine = $env:NativeToolsOnMachine
    }

    if ($ci) {
        Prepare-TempDir
        EnablePreviewSdks
    }

    $buildTool = InitializeBuildTool
    $toolsetBuildProj = InitializeToolset
    TryDownloadDotnetFrameworkSdk

    $nativeTools = InitializeNativeTools

    $dotnetPath = InitializeDotNetCli
    $env:DOTNET_ROOT = "$dotnetPath"
    $dotnetExecutableName = "dotnet"
    if ([System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::Windows)) {
        $dotnetExecutableName = "dotnet.exe"
    }
    $dotnetExe = Join-Path $dotnetPath $dotnetExecutableName
    Get-Item -Path Env:

    if ($bootstrap) {
        $script:BuildMessage = "Failure building bootstrap compiler"
        $bootstrapDir = Make-BootstrapBuild -msbuildMultiThreaded $bootstrapMultiThreaded
    }

    $script:BuildMessage = "Failure building product"
    if ($restore -or $build -or $rebuild -or $pack -or $sign -or $publish -and -not $skipBuild -and -not $productBuild) {
        $originalSignValue = $sign
        $originalPublishValue = $publish
        if ($msbuildEngine -eq "dotnet") {
            # Building FSharp.slnx and VisualFSharp.slnx with .NET Core MSBuild
            # don't produce any artifacts to sign. Skip signing in this case.
            $sign = $False
        }
        if ($noVisualStudio) {
            BuildSolution "FSharp.slnx" $False
        }
        else {
            # vsixes do not count as publishing artifacts from Arcade perspective, and arcade publish.proj is failing when it encounters 0 items to publish.
            $publish = $False
            BuildSolution "VisualFSharp.slnx" $False
        }
        $sign = $originalSignValue
        $publish = $originalPublishValue
    }

    # When building in product build mode, only build the compiler solution.
    if ($pack -or $productBuild) {
        $properties_storage = $properties
        BuildSolution "src\Microsoft.FSharp.Compiler\Microsoft.FSharp.Compiler.fsproj" $True
        $properties = $properties_storage
    }

    if ($build) {
        VerifyAssemblyVersionsAndSymbols
    }

    $script:BuildCategory = "Test"
    $script:BuildMessage = "Failure running tests"

    if ($testCoreClr) {
        if ($testUsingModules) {
            TestUsingModules -platform coreclr
        } else {
            TestFromManifest -platform coreclr
        }
    }

    if ($testDesktop) {
        if ($testDesktopBatch -ne "") {
            TestFromManifest -platform desktop -selection $testDesktopBatch
        } elseif ($testUsingModules) {
            TestUsingModules -platform desktop
        } else {
            TestFromManifest -platform desktop
        }
    }

    if ($testHotReload) {
        Invoke-HotReloadDemoSmokeTest $dotnetExe
    }

    if ($testFSharpCore) {
        TestUsingMSBuild -testProject "$RepoRoot\tests\FSharp.Core.UnitTests\FSharp.Core.UnitTests.fsproj" -targetFramework $script:coreclrTargetFramework
        TestUsingMSBuild -testProject "$RepoRoot\tests\FSharp.Core.UnitTests\FSharp.Core.UnitTests.fsproj" -targetFramework $script:desktopTargetFramework
    }

    if ($testCompiler) {
        TestUsingMSBuild -testProject "$RepoRoot\tests\FSharp.Compiler.ComponentTests\FSharp.Compiler.ComponentTests.fsproj" -targetFramework $script:coreclrTargetFramework
        TestUsingMSBuild -testProject "$RepoRoot\tests\FSharp.Compiler.ComponentTests\FSharp.Compiler.ComponentTests.fsproj" -targetFramework $script:desktopTargetFramework
        TestUsingMSBuild -testProject "$RepoRoot\tests\FSharp.Compiler.Service.Tests\FSharp.Compiler.Service.Tests.fsproj" -targetFramework $script:coreclrTargetFramework
        TestUsingMSBuild -testProject "$RepoRoot\tests\FSharp.Compiler.Service.Tests\FSharp.Compiler.Service.Tests.fsproj" -targetFramework $script:desktopTargetFramework
    }


    if ($testCompilerComponentTests) {
        TestUsingMSBuild -testProject "$RepoRoot\tests\FSharp.Compiler.ComponentTests\FSharp.Compiler.ComponentTests.fsproj" -targetFramework $script:coreclrTargetFramework
        TestUsingMSBuild -testProject "$RepoRoot\tests\FSharp.Compiler.ComponentTests\FSharp.Compiler.ComponentTests.fsproj" -targetFramework $script:desktopTargetFramework
    }


    if ($testCompilerService) {
        TestUsingMSBuild -testProject "$RepoRoot\tests\FSharp.Compiler.Service.Tests\FSharp.Compiler.Service.Tests.fsproj" -targetFramework $script:coreclrTargetFramework
        TestUsingMSBuild -testProject "$RepoRoot\tests\FSharp.Compiler.Service.Tests\FSharp.Compiler.Service.Tests.fsproj" -targetFramework $script:desktopTargetFramework
    }

    if ($testCambridge) {
        TestUsingMSBuild -testProject "$RepoRoot\tests\fsharp\FSharpSuite.Tests.fsproj" -targetFramework $script:coreclrTargetFramework
        TestUsingMSBuild -testProject "$RepoRoot\tests\fsharp\FSharpSuite.Tests.fsproj" -targetFramework $script:desktopTargetFramework
    }

    if ($testScripting) {
        TestUsingMSBuild -testProject "$RepoRoot\tests\FSharp.Compiler.Private.Scripting.UnitTests\FSharp.Compiler.Private.Scripting.UnitTests.fsproj" -targetFramework $script:coreclrTargetFramework
        TestUsingMSBuild -testProject "$RepoRoot\tests\FSharp.Compiler.Private.Scripting.UnitTests\FSharp.Compiler.Private.Scripting.UnitTests.fsproj" -targetFramework $script:desktopTargetFramework
    }

    if ($testEditor -and -not $noVisualStudio) {
        TestUsingMSBuild -testProject "$RepoRoot\vsintegration\tests\FSharp.Editor.Tests\FSharp.Editor.Tests.fsproj" -targetFramework $script:desktopTargetFramework
    }

    if ($testVs -and -not $noVisualStudio) {
        TestUsingMSBuild -testProject "$RepoRoot\vsintegration\tests\UnitTests\VisualFSharp.UnitTests.fsproj" -targetFramework $script:desktopTargetFramework
    }

    if ($testIntegration) {
        TestUsingMSBuild -testProject "$RepoRoot\vsintegration\tests\FSharp.Editor.IntegrationTests\FSharp.Editor.IntegrationTests.csproj" -targetFramework $script:desktopTargetFramework
    }

    if ($testApex) {
        TestApexUsingVSTest -targetFramework $script:desktopTargetFramework
    }

    if ($testAOT) {
        Push-Location "$RepoRoot\tests\AheadOfTime"
        ./check.ps1
        Pop-Location
    }

    # verify nupkgs have access to the source code
    $nupkgtestFailed = $false
    if ($testpack) {
        # Fetch soucelink test
        $dotnetPath = InitializeDotNetCli
        $dotnetExe = Join-Path $dotnetPath "dotnet.exe"
        $dotnettoolsPath = Join-Path $RepoRoot "\.tools\"
        $sourcelink = Join-Path $dotnettoolsPath "sourcelink.exe"
        try {
            $out = New-Item -Path $dotnettoolsPath -ItemType Directory -Force
            Exec-Console $dotnetExe "tool install sourcelink --tool-path $dotnettoolsPath"
        }
        catch {
            Write-Host "Already installed is not a problem"
        }

        $nupkgs = @(Get-ChildItem "$artifactsDir\packages\$configuration\Shipping\*.nupkg" -recurse)
        $nupkgs | Foreach {
            Exec-Console """$sourcelink"" test ""$_"""
            if (-not $?) { $nupkgtestFailed = $true }
        }
    }
    if ($nupkgtestFailed) {
        throw "Error Verifying nupkgs have access to the source code"
    }

    $verifypackageshipstatusFailed = $false
    if ($verifypackageshipstatus) {
        $dotnetPath = InitializeDotNetCli
        $dotnetExe = Join-Path $dotnetPath "dotnet.exe"

        Write-Host "================================================================================================================================"
        Write-Host "The error messages below are expected = They mean that FSharp.Core and FSharp.Compiler.Service are not yet published "
        Write-Host "================================================================================================================================"
        $exitCode = Exec-Process "$dotnetExe" "restore $RepoRoot\buildtools\checkpackages\FSharp.Compiler.Service_notshipped.fsproj"
        if ($exitCode -eq 0) {
            Write-Host -ForegroundColor Red "Command succeeded but was expected to fail: this means that the fsharp.compiler.service nuget package is already published"
            Write-Host -ForegroundColor Red "Modify the version number of FSharp.Compiler.Service to be published"
            $verifypackageshipstatusFailed = $True
        }

        $exitCode = Exec-Process "$dotnetExe" "restore $RepoRoot\buildtools\checkpackages\FSharp.Core_notshipped.fsproj"
        if ($exitCode -eq 0) {
            Write-Host -ForegroundColor Red "Command succeeded but was expected to fail: this means that the fsharp.core nuget package is already published"
            Write-Host -ForegroundColor Red "Modify the version number of FSharp.Compiler.Service to be published"
            $verifypackageshipstatusFailed = $True
        }
        if (-not $verifypackageshipstatusFailed)
        {
            Write-Host "================================================================================================================================"
            Write-Host "The error messages above are expected = They mean that FSharp.Core and FSharp.Compiler.Service are not yet published "
            Write-Host "================================================================================================================================"
        }
        else
        {
            throw "Error Verifying shipping status of shipping nupkgs"
        }
    }

    ExitWithExitCode 0
}
catch {
    Write-Host $_
    Write-Host $_.Exception
    Write-Host $_.ScriptStackTrace
    Write-PipelineTelemetryError -Category $script:BuildCategory -Message $script:BuildMessage
    ExitWithExitCode 1
}
finally {
    Pop-Location
}
