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

- Expand **Advanced diagnostics** and enable **Highlight cursor**. Click **Preview monitor under cursor (2 s)** and move to a monitor showing non-sensitive content. Check the displayed process, title, resolution, backend and latency. The ring should stay visible on the desktop and be absent from the preview. Repeat on a second display at different scaling. The app requests one snapshot per click. DXGI is the fallback when WGC is unavailable.
- Record CPU, working set and ring updates/s while idle and moving. These are short process samples. For frame timing use a compositor tracing tool. Verify the earlier click-through and immediate toggle-off behavior again.
- Press **Ctrl+Alt+Esc** while a preview is pending, while listening and during playback. Verify capture does not appear, the ring disappears and audio stops. Check the panel for shortcut collisions.

## Enable speech on Windows

The executable runs without the models. For speech, review [model terms](DEPENDENCIES.md), then run the following in x64 PowerShell from the extracted app folder. The download is about 378 MB. From a checkout use `.\scripts\setup-voice.ps1` instead.

```powershell
.\setup-voice.ps1
.\OyeClicky.exe
```

The script checks SHA-256 before extracting into `%LOCALAPPDATA%\OyeClicky\models`. It preserves existing model directories. Allow desktop microphone access in Windows privacy settings. Hold **Ctrl+Alt+V**, speak a full English sentence, then release. Check partial text during speech and the final transcript. Change the letter and click **Set Ctrl+Alt+letter** to rebind. The microphone uses the Windows default input. Long pauses can finish a turn early.

Type two sentences into the transcript field or use recognized text. Click **Read aloud** and verify the default output plays both sentences. Hold PTT during playback to interrupt. Stop and close the app if a device is unavailable. Read aloud stays local. For model responses use the companion controls below.

For a local model regression from the repository after setup run `dotnet run --project Checks -c Release -- --voice "$env:LOCALAPPDATA\OyeClicky\models"`.

## AI companion

Extract all files including the codex subfolder. Reuse the existing local models if already installed. Click **Sign in with ChatGPT** and complete the official browser flow. Codex uses your account's access and usage limits. Check plan limits before accepting paid usage. No API key is required for this path.

- Type into the transcript field and press **Enter** or click **Ask Codex**. Reopen the app to continue the last saved thread. **New chat** starts a separate thread. Sign out disconnects this profile.
- Under **AI settings and permissions**, enable **Speak answers** and optionally **Submit completed push-to-talk commands**. The app waits for both the final transcript and key release, and saves this preference locally. With submission off, check or edit the transcript and press Enter.
- Enable sharing only for non-sensitive screens. Focus the target window before using push-to-talk. The app remembers the last external window for typed prompts. It sends a full monitor image and visible control labels when relevant. A model may request additional inspections. Keep the target visible and unobstructed.
- Select **Guide** for answers and highlights. **Review** asks permission before changing an app. **Assisted Drive** runs commands such as “Open Windows File Explorer,” “Switch to Chrome,” “Scroll down,” “Search for cars in a new Chrome tab,” and “Open Notepad and type Hello Dhruva” locally. These use the same outcome checks as reviewed actions. Routine model-planned actions within an authorized task can run without repeated approval. Sensitive actions still request confirmation. Desktop mode starts in Guide on every launch.
- Keep **Highlight cursor** off to test the independent AI highlight. It clears after eight seconds or when you stop the task. For a target behind OyeClicky or another window, move the covering window away before requesting a highlight.

### Interactive acceptance checklist

1. With a distinctive, non-sensitive window visible, ask “What is currently on my screen?” Check that the spoken answer describes a detail unique to that window.
2. Ask “Show me where the close button is.” Confirm the ring lands on the correct window control and no click occurs. Move the physical cursor away and check that the ring stays on Close.
3. With English Chrome installed, choose Assisted Drive and ask “Search for cars in a new Chrome tab.” Verify a new tab, correct results and unchanged original tabs. Browser language, consent pages, inaccessible controls and network challenges can prevent confirmation.
4. During a long reply hold the push-to-talk shortcut and say “Stop.” Verify playback and further actions stop. Repeat during a pending confirmation and test Ctrl+Alt+Esc without speaking.


### Laptop checks for this checkpoint

1. Open an existing Notepad window with unsaved text. Use Assisted Drive and say “Open Notepad and type Hello Dhruva.” Check the new tab or window, exact typed text, and existing document.
2. With a non-sensitive ChatGPT conversation visible, turn on screen sharing and ask “Show me where the Share button is in ChatGPT.” Keep the ChatGPT window unobstructed. Move the pointer to verify the highlight stays on the control. Try “Click that one” in Review mode and inspect the confirmation before proceeding.
3. During playback or a multi-step task, press push-to-talk and say “Stop.” Check that audio stops and no further action runs. Exercise Ctrl+Alt+Esc while an approval is pending. Release the key before starting another request.
4. Close and reopen OyeClicky and send a follow-up in the existing Codex chat. Capture elapsed times on the ultrawide and a second monitor. Report any recovery message and whether it started a separate thread.

Use **Export diagnostics** in **AI settings and permissions** after a failure. The rolling report excludes screenshots, conversation text and credentials. Select **Include last recognized transcript** only if that text is safe to share.


## Release candidate and Calculator acceptance

[Download v1.1.0-rc.1 for Windows x64](https://github.com/Dhruvaps/oyeclicky/releases/download/v1.1.0-rc.1/OyeClicky-win-x64.zip)

1. Extract the ZIP into a fresh directory. Launch the portable EXE or run .\install-windows.ps1 from that directory to create a per-user Start menu entry. Automatic staging is optional for an installed copy. Staging leaves the current copy running.
2. Select **Assisted Drive**. Say or type “Open Calculator and calculate 245 × 36.” Check the displayed 8820, the verified answer, and the absence of individual approval dialogs. The command can also use “two hundred and forty-five times thirty-six.” Verify a more open-ended task separately to exercise Codex's dynamic planner.
3. Retry Guide and Review. Guide leaves desktop controls unchanged. Review still confirms model-proposed changes. Try a sensitive action in a disposable test app and check that Assisted Drive asks before dispatch. Try spoken Stop with push-to-talk and Ctrl+Alt+Esc while an ordinary task is active.
4. **Codex token usage** fills in after a connected app-server reports counters. Exact local Calculator commands leave the cloud figures unchanged. **Hands-free** is off by default and submits recognized commands while enabled. It closes the microphone during playback or a task. Use push-to-talk or the emergency shortcut to interrupt during those periods.
5. Find **Hide to system tray** and the sign-in startup option under **Advanced diagnostics**. Hiding stops active listening and automation. Reopen from the tray icon. Use **Keep the companion above other windows** if you want a floating panel.
