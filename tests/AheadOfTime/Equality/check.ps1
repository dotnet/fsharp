Write-Host "Publish and Execute: net9.0 - Equality"

$build_output = dotnet publish -restore -c release -f:net9.0 $(Join-Path $PSScriptRoot Equality.fsproj)

# Checking that the build succeeded
if ($LASTEXITCODE -ne 0)
{
    Write-Error "Build failed with exit code ${LASTEXITCODE}"
    Write-Error "${build_output}" -ErrorAction Stop
}

# Invoke directly: Start-Process -Wait -PassThru intermittently throws "process has exited" on Windows PowerShell.
$output = & $(Join-Path $PSScriptRoot bin\release\net9.0\win-x64\publish\Equality.exe)
$output | Set-Content $(Join-Path $PSScriptRoot output.txt)

# Checking that the test passed
$expected = "All tests passed"
if ($LASTEXITCODE -ne 0)
{
    Write-Error "Test failed with exit code ${LASTEXITCODE}" -ErrorAction Stop
}
if ($output -eq $expected)
{
    Write-Host "Test passed"
}
else
{
    Write-Error "Test failed with unexpected output:`nExpected:`n`t${expected}`nActual`n`t${output}" -ErrorAction Stop
}
