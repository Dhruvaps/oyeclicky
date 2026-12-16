$ErrorActionPreference='Stop'
$dir = Resolve-Path artifacts/win-x64
$app = Start-Process "$dir/OyeClicky.exe" -ArgumentList '--runner-probe' -WorkingDirectory $dir -PassThru
if (!$app.WaitForExit(45000)) {
    $app.Kill()
    throw 'Runner diagnostic timed out'
}
Write-Host "::notice::Runner exit $($app.ExitCode)"
if (Test-Path "$dir/probe.txt") {
    $lines = Get-Content "$dir/probe.txt"
    $lines | Where-Object { $_ -notmatch '^(resources|panel|marker|tools|activation|activated)$' } |
        ForEach-Object { Write-Host "::notice::$_" }
    if (!($lines -match '^Independent UIA highlight verified')) { throw 'No independent highlight verified' }
    if (!($lines -match '^Preview assigned=True')) { throw 'No preview verified' }
    Remove-Item "$dir/probe.txt"
} else { throw 'No interactive runner measurements available' }
if ($app.ExitCode) { throw 'Runner launch failed' }
