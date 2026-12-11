param(
    # Only instances of this experimental hive are closed, so other hives (e.g. RoslynDev used by the Apex tests) keep running.
    [string] $RootSuffix = 'Exp'
)

# Matches both "/rootsuffix Exp" and "/rootSuffix:Exp", optionally quoted, case-insensitively.
$pattern = '/rootsuffix[\s:]+"?' + [regex]::Escape($RootSuffix) + '"?(\s|$)'

Get-CimInstance Win32_Process -Filter "Name = 'devenv.exe'" |
    Where-Object { $_.CommandLine -match $pattern } |
    ForEach-Object {
        Write-Host "Stopping devenv.exe (PID $($_.ProcessId)): $($_.CommandLine)"
        Stop-Process -Id $_.ProcessId -Force
    }
