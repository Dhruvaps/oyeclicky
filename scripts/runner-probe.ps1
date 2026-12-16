param([switch]$Soak,[ValidateRange(30,300)][int]$Seconds=60)
$ErrorActionPreference='Stop'
$dir = Resolve-Path artifacts/win-x64
$probeArguments = if ($Soak) { '--runner-probe --runner-soak' } else { '--runner-probe' }
$env:OYE_SOAK_SECONDS = "$Seconds"
$app = Start-Process "$dir/OyeClicky.exe" -ArgumentList $probeArguments -WorkingDirectory $dir -PassThru
$limit = if ($Soak) { ($Seconds + 50) * 1000 } else { 45000 }
if (!$app.WaitForExit($limit)) {
    $app.Kill()
    throw 'Runner diagnostic timed out'
}
Write-Host "::notice::Runner exit $($app.ExitCode)"
if (Test-Path "$dir/probe.txt") {
    $lines = Get-Content "$dir/probe.txt"
    $metrics = $lines | Where-Object { $_ -match '^(Visual scene|Screen context crop|Clipboard |probe unavailable|Capture soak|idle |overlay |WGC |DXGI |Independent UIA)' }
    $metrics | Sort-Object { if ($_ -like 'Capture soak *') { 0 } else { 1 } } |
        ForEach-Object { Write-Host "::notice::$_" }
    $lines | Where-Object { $_ -notin $metrics } | Write-Host
    if ($env:GITHUB_STEP_SUMMARY) {
        Add-Content $env:GITHUB_STEP_SUMMARY '### Hosted Windows capture probe'
        $metrics | ForEach-Object { Add-Content $env:GITHUB_STEP_SUMMARY "- $_" }
    }
    if (!($lines -match '^Independent UIA highlight verified')) { throw 'No independent highlight verified' }
    if (!($lines -match '^Visual scene verified')) { throw 'Visual scene integration did not verify' }
    if ($lines -match '^Clipboard probe failed') { throw 'Clipboard integration did not verify' }
    if (!($lines -match '^Preview assigned=True')) { throw 'No preview verified' }
    if (!($lines -match '^Screen context crop verified')) { throw 'Target-window screenshot crop did not verify' }
    if ($Soak -and !($lines -match '^Capture soak ')) { throw 'Capture soak did not complete' }
    Remove-Item "$dir/probe.txt"
} else { throw 'No interactive runner measurements available' }
if ($app.ExitCode) { throw 'Runner launch failed' }
