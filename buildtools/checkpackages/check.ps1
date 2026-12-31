# ENTRY POINT MAIN()
Param(
    [Parameter(Mandatory=$True)]
    [String] $project
)
if ($project -eq 'analyzers') {
    $version = & dotnet msbuild "$PSScriptRoot\..\..\eng\Versions.props" -nologo -getProperty:AnalyzerContractsVersionPrefix
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read the analyzer package version.' }
    foreach ($name in 'Contracts', 'Authoring', 'Cli', 'BannedApi', 'PublicApi', 'Testing') {
        $id = "fsharp.analyzers.$name".ToLowerInvariant()
        $uri = "https://api.nuget.org/v3-flatcontainer/$id/$version/$id.nuspec"
        try { $status = [int] (Invoke-WebRequest -Uri $uri -UseBasicParsing).StatusCode }
        catch {
            if ([int] $_.Exception.Response.StatusCode -ne 404) { throw }
            $status = 404
        }
        if ($status -eq 200) { throw "$id $version is already published. Bump AnalyzerContractsVersionPrefix." }
        if ($status -ne 404) { throw "Cannot check $id $version. HTTP $status." }
        Write-Host "$id $version is not published."
    }
    return
}

& dotnet restore $project 2>$null

if ($LASTEXITCODE -eq 0)
{
    $package = Get-Content -Path .\Version.txt
    Write-Error "
        Package restore succeeded for '${package}', expected to fail.
        This usually means that the package has been already published.
        Please, bump the version to fix this failure." -ErrorAction Stop
} else {
    exit 0
}
