[CmdletBinding()]
param(
    [string]$InstallRoot = (Join-Path $env:LOCALAPPDATA 'Programs\OyeClicky'),
    [string]$ShortcutDirectory = (Join-Path ([Environment]::GetFolderPath('Programs')) 'OyeClicky'),
    [string]$PackageDirectory = $PSScriptRoot,
    [switch]$NoShortcut
)
$ErrorActionPreference = 'Stop'
if ([Environment]::OSVersion.Platform -ne 'Win32NT' -or ![Environment]::Is64BitOperatingSystem) {
    throw 'The OyeClicky package requires 64-bit Windows.'
}
$source = [IO.Path]::GetFullPath($PackageDirectory)
$root = [IO.Path]::GetFullPath($InstallRoot)
if ($source -eq $root -or $root.StartsWith($source.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose an installation directory outside the extracted package.'
}
$program = Join-Path $source 'OyeClicky.exe'
if (!(Test-Path -LiteralPath $program -PathType Leaf) -or
    !(Test-Path -LiteralPath (Join-Path $source 'codex\codex-x86_64-pc-windows-msvc.exe') -PathType Leaf)) {
    throw 'Extract the complete Windows x64 ZIP before running this installer.'
}
$hash = (Get-FileHash -LiteralPath $program -Algorithm SHA256).Hash
$version = ([Diagnostics.FileVersionInfo]::GetVersionInfo($program).ProductVersion -replace '[^0-9A-Za-z._-]', '-')
$version = if ($version) { $version.Trim('.') } else { 'portable' }
$destination = Join-Path $root ("$version-" + $hash.Substring(0, 12))
$installedProgram = Join-Path $destination 'OyeClicky.exe'
$manifest = Join-Path $destination '.oyeclicky-install'
if ($source.TrimEnd('\') -eq $destination.TrimEnd('\')) {
    throw 'Run the installer from a separately extracted package.'
}
New-Item -ItemType Directory -Force -Path $root | Out-Null
if (!(Test-Path -LiteralPath $destination)) {
    $stage = Join-Path $root ('.stage-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $stage | Out-Null
    try {
        Get-ChildItem -LiteralPath $source -Force | ForEach-Object {
            Copy-Item -LiteralPath $_.FullName -Destination $stage -Recurse -Force
        }
        $stagedHash = (Get-FileHash -LiteralPath (Join-Path $stage 'OyeClicky.exe') -Algorithm SHA256).Hash
        if ($stagedHash -ne $hash) { throw 'Copied application checksum mismatch.' }
        Set-Content -LiteralPath (Join-Path $stage '.oyeclicky-install') -Value $hash
        Move-Item -LiteralPath $stage -Destination $destination
    } finally {
        if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    }
} elseif (!(Test-Path -LiteralPath $manifest) -or (Get-Content -LiteralPath $manifest -Raw).Trim() -ne $hash -or
    (Get-FileHash -LiteralPath $installedProgram -Algorithm SHA256).Hash -ne $hash) {
    throw 'An existing installation did not match this package.'
}
if (!$NoShortcut) {
    New-Item -ItemType Directory -Force -Path $ShortcutDirectory | Out-Null
    $shell = New-Object -ComObject WScript.Shell
    $stagedLink = Join-Path $ShortcutDirectory ('.OyeClicky-' + [guid]::NewGuid().ToString('N') + '.lnk')
    try {
        $shortcut = $shell.CreateShortcut($stagedLink)
        $shortcut.TargetPath = $installedProgram
        $shortcut.WorkingDirectory = $destination
        $shortcut.Description = 'OyeClicky desktop companion'
        $shortcut.Save()
        Move-Item -LiteralPath $stagedLink -Destination (Join-Path $ShortcutDirectory 'OyeClicky.lnk') -Force
    } finally {
        if (Test-Path -LiteralPath $stagedLink) { Remove-Item -LiteralPath $stagedLink }
    }
}
Write-Host "Installed OyeClicky at $installedProgram"
Write-Output $installedProgram
