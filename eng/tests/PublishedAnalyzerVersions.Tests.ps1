$ErrorActionPreference = 'Stop'
$check = Join-Path $PSScriptRoot '..\..\buildtools\checkpackages\check.ps1'

function dotnet {
    $global:LASTEXITCODE = 0
    '0.9.0'
}

function Invoke-WebRequest {
    param($Uri, [switch] $UseBasicParsing)
    $requests.Add($Uri)
    @{ StatusCode = if ($Uri -like '*fsharp.analyzers.testing*') { $httpStatus } else { 404 } }
}

foreach ($httpStatus in 404, 200, 503) {
    $requests = [Collections.Generic.List[string]]::new()
    $failed = $false
    try { & $check -project analyzers } catch { $failed = $true }
    if ($failed -ne ($httpStatus -ne 404)) {
        throw "Unexpected published-version result for HTTP $httpStatus."
    }
    if ($httpStatus -eq 404 -and ($requests.Count -ne 6 -or -not ($requests -like '*fsharp.analyzers.testing*'))) {
        throw 'The check must query every analyzer package.'
    }
}

Write-Host 'Published analyzer version checks passed.'
