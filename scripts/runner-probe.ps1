param([switch]$Soak)
$ErrorActionPreference='Stop'
$dir = Resolve-Path artifacts/win-x64
$probeArguments = if ($Soak) { '--runner-probe --runner-soak' } else { '--runner-probe' }
$app = Start-Process "$dir/OyeClicky.exe" -ArgumentList $probeArguments -WorkingDirectory $dir -PassThru
$limit = if ($Soak) { 100000 } else { 45000 }
if (!$app.WaitForExit($limit)) {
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
    if ($Soak -and !($lines -match '^Capture soak ')) { throw 'Capture soak did not complete' }
    Remove-Item "$dir/probe.txt"
} else { throw 'No interactive runner measurements available' }
if ($app.ExitCode) { throw 'Runner launch failed' }
