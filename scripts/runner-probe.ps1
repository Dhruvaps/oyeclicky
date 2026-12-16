$ErrorActionPreference='Stop'
$dir = Resolve-Path artifacts/win-x64
$app = Start-Process "$dir/OyeClicky.exe" -ArgumentList '--runner-probe' -WorkingDirectory $dir -PassThru
if (!$app.WaitForExit(45000)) {
    $app.Kill()
    throw 'Runner diagnostic timed out'
}
Write-Host "::notice::Runner exit $($app.ExitCode)"
if (Test-Path "$dir/probe.txt") {
    Get-Content "$dir/probe.txt" | ForEach-Object { Write-Host "::notice::$_" }
    Remove-Item "$dir/probe.txt"
} else { throw 'No interactive runner measurements available' }
if ($app.ExitCode) { throw 'Runner launch failed' }
