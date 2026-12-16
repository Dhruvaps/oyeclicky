param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$version = 'rust-v0.178.0'
$exe = 'codex-x86_64-pc-windows-msvc.exe'
$zip = Join-Path $env:TEMP ("oyeclicky-codex-" + [guid]::NewGuid() + ".zip")
try {
    Invoke-WebRequest "https://github.com/openai/codex/releases/download/$version/$exe.zip" -OutFile $zip -UseBasicParsing
    if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne '643ded08193b3212796d5674532ddc4d0b0ea070c7a1148f694ab60acb3ff675') {
        throw 'Codex checksum mismatch'
    }
    Expand-Archive -LiteralPath $zip -DestinationPath $Destination -Force
    $license = Join-Path $Destination 'LICENSE-Codex'
    Invoke-WebRequest "https://raw.githubusercontent.com/openai/codex/$version/LICENSE" -OutFile $license -UseBasicParsing
    if ((Get-FileHash $license -Algorithm SHA256).Hash -ne 'd17f227e4df5da1600391338865ce0f3055211760a36688f816941d58232d8dc') {
        throw 'Codex license checksum mismatch'
    }
    & "$Destination/$exe" --version
    if ($LASTEXITCODE) { throw 'Codex binary failed to launch' }
} finally { if (Test-Path $zip) { Remove-Item -LiteralPath $zip } }
