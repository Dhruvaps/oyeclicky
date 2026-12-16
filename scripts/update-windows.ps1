[CmdletBinding()]
param([switch]$CheckOnly,[switch]$VerifyVersionRules)
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'

function Get-OyeVersion([string]$Text) {
    if ($Text -notmatch '^v?(?<core>\d+\.\d+\.\d+)(?:-rc\.(?<candidate>\d{1,5}))?(?:\+[0-9A-Za-z.]+)?$') { return $null }
    $candidate = if ($Matches.candidate) { [int]$Matches.candidate } else { [int]::MaxValue }
    [version]("$($Matches.core).$candidate")
}

if ($VerifyVersionRules) {
    if ((Get-OyeVersion 'v1.1.0-rc.2') -le (Get-OyeVersion '1.1.0-rc.1+abc123') -or
        (Get-OyeVersion 'v1.1.0') -le (Get-OyeVersion 'v1.1.0-rc.2') -or
        $null -ne (Get-OyeVersion 'other-release')) { throw 'Update version verification failed.' }
    'Update release ordering checks passed'
    return
}

if (!(Test-Path -LiteralPath (Join-Path $PSScriptRoot '.oyeclicky-install'))) {
    throw 'Install OyeClicky before staging updates.'
}
$program = Join-Path $PSScriptRoot 'OyeClicky.exe'
$current=Get-OyeVersion ([Diagnostics.FileVersionInfo]::GetVersionInfo($program).ProductVersion)
if ($null -eq $current) { throw 'Installed version could not be identified.' }
[Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
$headers=@{'User-Agent'='OyeClicky Windows updater';'Accept'='application/vnd.github+json'}
$releases=Invoke-RestMethod -Uri 'https://api.github.com/repos/Dhruvaps/oyeclicky/releases?per_page=30' -Headers $headers -TimeoutSec 25
$candidates = foreach($release in $releases) {
    if ($release.draft) { continue }
    $version=Get-OyeVersion $release.tag_name
    if ($null -eq $version -or $version -le $current) { continue }
    $asset=$release.assets | Where-Object {$_.name -eq 'OyeClicky-win-x64.zip'} | Select-Object -First 1
    if (!$asset -or $asset.digest -notmatch '^sha256:[a-f0-9]{64}$' -or $asset.size -lt 1 -or $asset.size -gt 1GB) { continue }
    $url="https://github.com/Dhruvaps/oyeclicky/releases/download/$($release.tag_name)/OyeClicky-win-x64.zip"
    if ($asset.browser_download_url -cne $url) { continue }
    [pscustomobject]@{Version=$version; Tag=$release.tag_name; Asset=$asset; Url=$url}
}
$update=$candidates | Sort-Object Version -Descending | Select-Object -First 1
if (!$update) { 'No newer verified OyeClicky release was found.'; return }
if ($CheckOnly) { "Update $($update.Tag) is available."; return }

$work=Join-Path $env:TEMP ('OyeClicky-update-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $archive=Join-Path $work 'candidate.zip'
    $package=Join-Path $work 'package'
    Invoke-WebRequest -Uri $update.Url -OutFile $archive -UseBasicParsing -TimeoutSec 120
    if ((Get-Item -LiteralPath $archive).Length -ne $update.Asset.size -or
        ('sha256:'+(Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash) -ne $update.Asset.digest) {
        throw 'Published update checksum mismatch.'
    }
    Expand-Archive -LiteralPath $archive -DestinationPath $package
    $newProgram=Join-Path $package 'OyeClicky.exe'
    $reported=Get-OyeVersion ([Diagnostics.FileVersionInfo]::GetVersionInfo($newProgram).ProductVersion)
    if ($reported -ne $update.Version) { throw 'Update version did not match release metadata.' }
    $root=Split-Path -Parent $PSScriptRoot
    $installed=& (Join-Path $PSScriptRoot 'install-windows.ps1') -PackageDirectory $package -InstallRoot $root
    $startup=Get-ItemProperty -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name OyeClicky -ErrorAction SilentlyContinue
    if ($startup.OyeClicky -ceq ('"'+$program+'" --startup')) {
        Set-ItemProperty -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name OyeClicky -Value ('"'+$installed+'" --startup')
    }
    "Staged $($update.Tag). Quit and relaunch from the Start menu to use it."
} finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}
