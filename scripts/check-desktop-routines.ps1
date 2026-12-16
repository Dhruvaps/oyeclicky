$ErrorActionPreference = 'Stop'
$apps = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Applications'
$calculator = Get-ChildItem -LiteralPath $apps -ErrorAction SilentlyContinue |
    Where-Object { $_.PSChildName -like 'Microsoft.WindowsCalculator_*' } | Select-Object -First 1
$installed = $null -ne $calculator
Write-Host "::notice::Windows Calculator registered=$installed"

# Windows apps may outlive their launchers and hold inherited log handles.
# Wait on the test process itself and collect its output from files.
$stdout = Join-Path $env:RUNNER_TEMP 'oye-desktop-check.out'
$stderr = Join-Path $env:RUNNER_TEMP 'oye-desktop-check.err'
$dotnet = (Get-Command dotnet).Source
$test = Start-Process -FilePath $dotnet -PassThru -NoNewWindow `
    -ArgumentList "Checks/bin/Release/net10.0/Checks.dll --desktop $installed" `
    -RedirectStandardOutput $stdout -RedirectStandardError $stderr
$finished = $test.WaitForExit(65000)
if (!$finished) { $test.Kill() }
Get-Content $stdout, $stderr | ForEach-Object { Write-Host "::notice::$_" }
if (!$finished -or $test.ExitCode) { throw 'Desktop routines failed or timed out' }
