[CmdletBinding()]
param([switch]$CI)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT' -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64') {
    throw 'Use x64 PowerShell on Windows.'
}
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $sdk = (Get-Content global.json -Raw | ConvertFrom-Json).sdk.version
    $local = Join-Path $env:LOCALAPPDATA 'OyeClicky\dotnet'
    if (!$CI -and (Test-Path "$local\dotnet.exe")) { $env:Path = "$local;$env:Path" }
    if (!(Get-Command dotnet -ErrorAction SilentlyContinue) -or
        !((dotnet --list-sdks) -match "^$([regex]::Escape($sdk)) ")) {
        if ($CI) { throw "setup-dotnet did not install $sdk" }
        $metadata = Invoke-RestMethod 'https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json'
        $file = $metadata.releases.sdks | Where-Object version -eq $sdk |
            ForEach-Object { $_.files } | Where-Object rid -eq 'win-x64' |
            Where-Object url -like '*.zip' | Select-Object -First 1
        if (!$file -or $file.url -notlike 'https://builds.dotnet.microsoft.com/*') { throw 'Missing official SDK zip' }
        $zip = Join-Path $env:TEMP ("dotnet-" + [guid]::NewGuid() + ".zip")
        try {
            Invoke-WebRequest $file.url -OutFile $zip -UseBasicParsing
            if ((Get-FileHash $zip -Algorithm SHA512).Hash -ne $file.hash) { throw 'SDK checksum mismatch' }
            Expand-Archive $zip -DestinationPath $local -Force
        } finally { if (Test-Path $zip) { Remove-Item $zip } }
        $env:Path = "$local;$env:Path"
        $env:DOTNET_ROOT = $local
    }
    if ((dotnet --version) -ne $sdk) { throw "Expected SDK $sdk" }
    Write-Output "Using .NET SDK $sdk"
    dotnet msbuild -version
    if ($LASTEXITCODE) { throw 'MSBuild unavailable' }
    dotnet restore OyeClicky.slnx --locked-mode
    if ($LASTEXITCODE) { throw 'Restore failed' }
    $assets = Get-Content Desktop/obj/project.assets.json -Raw | ConvertFrom-Json
    $packages = ($assets.packageFolders.PSObject.Properties.Name | Select-Object -First 1)
    foreach ($id in 'Microsoft.Windows.SDK.BuildTools','Microsoft.WindowsAppSDK','Microsoft.WindowsAppSDK.WinUI') {
        $entry = $assets.libraries.PSObject.Properties | Where-Object { $_.Name -like "$id/*" } | Select-Object -First 1
        if (!$entry) { throw "Missing $id" }
        $directory = Join-Path $packages $entry.Value.path
        if (!(Test-Path $directory)) { throw "Missing $directory" }
        Write-Output $entry.Name
        if ($id -eq 'Microsoft.WindowsAppSDK.WinUI') { $winui = $directory }
        if ($id -eq 'Microsoft.Windows.SDK.BuildTools') {
            $pri = Get-ChildItem $directory -Recurse -Filter makepri.exe |
                Where-Object { $_.Directory.Name -eq 'x64' } | Select-Object -First 1
            if (!$pri) { throw 'Windows SDK MakePri missing' }
            & $pri.FullName /? | Out-Null
            if ($LASTEXITCODE) { throw 'MakePri failed' }
            Write-Output $pri.FullName
        }
    }
    dotnet build OyeClicky.slnx -c Release --no-restore
    if ($LASTEXITCODE) { throw 'Windows build failed' }
    dotnet run --project Checks -c Release --no-build
    if ($LASTEXITCODE) { throw 'Checks failed' }
    $out = Join-Path $PWD "artifacts\win-x64"
    dotnet publish Desktop/Desktop.csproj -c Release --no-restore -o $out
    if ($LASTEXITCODE) { throw 'Publish failed' }
    $controls = 'Microsoft.UI.Xaml.Controls.pri'
    if (!(Test-Path "$out/$controls")) {
        Copy-Item "$winui/runtimes-framework/win-x64/native/$controls" $out
    }
    $index = dotnet msbuild Desktop/Desktop.csproj -p:Configuration=Release -getProperty:ProjectPriFileName
    if ($LASTEXITCODE -or !$index -or $index -notlike '*.pri') { throw 'Cannot determine project PRI name' }
    $source = dotnet msbuild Desktop/Desktop.csproj -p:Configuration=Release -getProperty:ProjectPriFullPath
    if ($LASTEXITCODE -or !(Test-Path $source -PathType Leaf)) { throw "No generated index at $source" }
    Copy-Item -LiteralPath $source -Destination "$out\$index" -Force
    $dump = Join-Path $PWD 'artifacts\resource-index.xml'
    & $pri.FullName dump /if "$out\$index" /of $dump /o
    if ($LASTEXITCODE -or !(Select-String -Path $dump -Pattern 'PanelTitle' -Quiet)) {
        throw "MakePri failed to verify PanelTitle in $index"
    }
    Write-Output "Windows resources: $index contains PanelTitle"
    foreach ($name in 'OyeClicky.exe','Microsoft.UI.Xaml.dll','coreclr.dll','sherpa-onnx-c-api.dll','onnxruntime.dll',$index) {
        if (!(Test-Path "$out\$name" -PathType Leaf)) { throw "Missing $name" }
    }
    Copy-Item "$packages/interop.uiautomationclient/10.19041.0/LICENSE.txt" "$out/LICENSE-UIAutomation.txt" -Force
    $codex = Join-Path $out 'codex'
    & "$PSScriptRoot/setup-codex.ps1" -Destination $codex
    $profileDir = Join-Path $env:TEMP ("oye-protocol-" + [guid]::NewGuid())
    dotnet run --project Checks -c Release --no-build -- --protocol "$codex/codex-x86_64-pc-windows-msvc.exe" $profileDir
    if ($LASTEXITCODE) { throw 'Codex protocol failed' }
    Copy-Item "$PSScriptRoot/setup-voice.ps1" $out -Force
    Copy-Item "$PSScriptRoot/install-windows.ps1" $out -Force
    Copy-Item "$PSScriptRoot/update-windows.ps1" $out -Force
    if ($CI) { & "$out/update-windows.ps1" -VerifyVersionRules }
    if ($CI) {
        $installRoot = Join-Path $env:RUNNER_TEMP ("OyeClicky-install-" + [guid]::NewGuid().ToString('N'))
        $links = Join-Path $installRoot 'Shortcuts'
        $first = & "$out/install-windows.ps1" -InstallRoot $installRoot -ShortcutDirectory $links
        $next = & "$out/install-windows.ps1" -InstallRoot $installRoot -ShortcutDirectory $links
        $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $links 'OyeClicky.lnk'))
        if ($first -ne $next -or $shortcut.TargetPath -ne $first -or !(Test-Path -LiteralPath $first -PathType Leaf)) {
            throw 'Per-user Windows installer verification failed.'
        }
        Write-Output 'Per-user installer, repeat install and shortcut checks passed'
    }
} finally { Pop-Location }
