[CmdletBinding()]
param([string]$Root = (Join-Path $env:LOCALAPPDATA 'OyeClicky\models'))
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
New-Item -ItemType Directory -Force -Path $Root | Out-Null
function Install-VoiceModel([string]$Tag,[string]$File,[string]$Hash) {
    $work = Join-Path $Root ([guid]::NewGuid().ToString())
    New-Item -ItemType Directory -Path $work | Out-Null
    try {
        $path = Join-Path $work $File
        Write-Host "Downloading $File"
        Invoke-WebRequest "https://github.com/k2-fsa/sherpa-onnx/releases/download/$Tag/$File" -OutFile $path -UseBasicParsing
        if ((Get-FileHash $path -Algorithm SHA256).Hash -ne $Hash) { throw "Checksum failed for $File" }
        if ($File.EndsWith('.tar.bz2')) {
            tar.exe -xjf $path -C $work
            if ($LASTEXITCODE) { throw "Cannot extract $File" }
            $File=$File.Replace('.tar.bz2','')
        }
        $target=Join-Path $Root $File
        if (Test-Path $target) {
            Write-Host "Keeping existing $File"
        } else {
            Move-Item -LiteralPath (Join-Path $work $File) -Destination $target
        }
    } finally { Remove-Item -LiteralPath $work -Recurse -Force }
}
Install-VoiceModel asr-models silero_vad.onnx 9e2449e1087496d8d4caba907f23e0bd3f78d91fa552479bb9c23ac09cbb1fd6
Install-VoiceModel asr-models sherpa-onnx-streaming-zipformer-en-kroko-2025-08-06.tar.bz2 c8676e5ff9ac2a85296e53ee0fd4d5fb1db6770e7a7647166eeafe349ade6834
Install-VoiceModel tts-models kokoro-en-v0_19.tar.bz2 912804855a04745fa77a30be545b3f9a5d15c4d66db00b88cbcd4921df605ac7
Write-Host "Local models in $Root"
