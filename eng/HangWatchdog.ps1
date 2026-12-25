# Captures a heap dump and all managed stacks of any test host from artifacts\bin that runs longer than
# -MinutesBeforeDump. MTP --hangdump only fires when no test completes within its timeout, so it misses
# hangs outside a running test. Output goes to artifacts\log\<configuration>, which is published even
# when the job is canceled.
param(
    [Parameter(Mandatory = $true)][string] $RepoRoot,
    [string] $Configuration = "Release",
    [int] $MinutesBeforeDump = 30
)

$binDir = Join-Path $RepoRoot "artifacts\bin"
$logDir = Join-Path $RepoRoot "artifacts\log\$Configuration"
$dotnet = Join-Path $RepoRoot ".dotnet\dotnet.exe"
$captured = @{}

while ($true) {
    Start-Sleep -Seconds 60
    $hosts = Get-Process -ErrorAction SilentlyContinue | Where-Object {
        try { $_.Path -and $_.Path.StartsWith($binDir, [StringComparison]::OrdinalIgnoreCase) } catch { $false }
    }

    foreach ($p in $hosts) {
        if ($captured.ContainsKey($p.Id) -or ((Get-Date) - $p.StartTime).TotalMinutes -lt $MinutesBeforeDump) { continue }
        $captured[$p.Id] = $true

        New-Item -ItemType Directory -Force $logDir | Out-Null
        $name = "hang-$($p.ProcessName)-$($p.Id)"
        $dump = Join-Path $logDir "$name.dmp"
        Push-Location $RepoRoot
        try {
            & $dotnet tool restore *> (Join-Path $logDir "$name.restore.txt")
            & $dotnet tool run dotnet-dump collect -p $p.Id --type Heap -o $dump *> (Join-Path $logDir "$name.collect.txt")
            & $dotnet tool run dotnet-dump analyze $dump -c "clrthreads" -c "clrstack -all" -c "exit" *> (Join-Path $logDir "$name.stacks.txt")
        }
        finally {
            Pop-Location
        }
    }
}
