# Windows 11 x64

## Launch a CI build

1. Sign in to GitHub and open [Windows x64 runs](https://github.com/Dhruvaps/oyeclicky/actions/workflows/windows.yml). Select a green push run on main and check its commit.
2. Under **Artifacts**, click **OyeClicky-win-x64**. Extract the entire ZIP into a new folder, for example `D:\OyeClicky-build`. Keep the DLLs, PRI files and subdirectories together.
3. Open that folder and double-click **OyeClicky.exe**. This is an unsigned, unpackaged Windows diagnostic. The build bundles .NET and Windows App SDK libraries. Use an up-to-date Windows 11 x64 system with the Microsoft Visual C++ x64 runtime. If Windows blocks launch, verify the source and organization policy before proceeding.

## Develop locally

With Git and x64 PowerShell, clone once into an empty destination.

```powershell
git clone https://github.com/Dhruvaps/oyeclicky.git D:\OyeClicky
Set-Location D:\OyeClicky
.\scripts\setup-windows.ps1
.\scripts\run-windows.ps1 -NoBuild
```

For an existing checkout start with Set-Location. Close the diagnostic before rebuilding with `.\scripts\run-windows.ps1`. Setup uses the pinned SDK or downloads a SHA-512-verified Microsoft SDK into the current user's LocalAppData directory. The SDK supplies MSBuild. Locked NuGet restore supplies Windows SDK BuildTools including MakePri and the Windows App SDK. Internet access is required on first setup. Output goes to `artifacts\win-x64`.

## Interactive checks still required

Record the commit, OS build, resolution and DPI. Enable **Highlight cursor** and check the ring follows the pointer across displays, allows clicks through to a test control, never steals focus, disappears when disabled and exits with the panel. Confirm placement at 3440x1440 and mixed scaling. CI checks math, build and publish outputs only. Microphone, capture, GPU inference and automation each require separate implementation and interactive tests.

## Test capture and controls

- Enable **Highlight cursor**. Click **Preview monitor under cursor (2 s)** and move to a monitor showing non-sensitive content. Check the displayed process, title, resolution, backend and latency. The ring should stay visible on the desktop and be absent from the preview. Repeat on a second display at different scaling. The app requests one snapshot per click. DXGI is the fallback when WGC is unavailable.
- Record CPU, working set and ring updates/s while idle and moving. These are short process samples. For frame timing use a compositor tracing tool. Verify the earlier click-through and immediate toggle-off behavior again.
- Press **Ctrl+Alt+Esc** while a preview is pending, while listening and during playback. Verify capture does not appear, the ring disappears and audio stops. Check the panel for shortcut collisions.

## Enable speech on Windows

The executable runs without the models. For speech, review [model terms](DEPENDENCIES.md), then run the following in x64 PowerShell from the extracted app folder. The download is about 378 MB. From a checkout use `.\scripts\setup-voice.ps1` instead.

```powershell
.\setup-voice.ps1
.\OyeClicky.exe
```

The script checks SHA-256 before extracting into `%LOCALAPPDATA%\OyeClicky\models`. It preserves existing model directories. Allow desktop microphone access in Windows privacy settings. Hold **Ctrl+Alt+V**, speak a full English sentence, then release. Check partial text during speech and the final transcript. Change the letter and click **Set Ctrl+Alt+letter** to rebind. The microphone uses the Windows default input. Long pauses can finish a turn early.

Type two sentences into the transcript field or use recognized text. Click **Read aloud** and verify the default output plays both sentences. Hold PTT during playback to interrupt. Stop and close the app if a device is unavailable. This diagnostic reads supplied text locally and does not answer questions.

For a local model regression from the repository after setup run `dotnet run --project Checks -c Release -- --voice "$env:LOCALAPPDATA\OyeClicky\models"`.
