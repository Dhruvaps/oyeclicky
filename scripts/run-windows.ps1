param([switch]$NoBuild)
$ErrorActionPreference = 'Stop'
if (!$NoBuild) { & "$PSScriptRoot\setup-windows.ps1" }
$dir = Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts\win-x64'
Start-Process -FilePath "$dir\OyeClicky.exe" -WorkingDirectory $dir
