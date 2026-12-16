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

Record the commit, OS build, resolution and DPI. Enable **Highlight cursor** and check the ring follows the pointer across displays, allows clicks through to a test control, never steals focus, disappears when disabled and exits with the panel. Confirm placement at 3440x1440 and mixed scaling. Hosted CI covers compilation, packaged launch, fixture automation, prerecorded speech and capture probes. Physical-device checks cover the laptop microphone, mixed-DPI placement, presented frames and interaction.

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
- Enable sharing only for non-sensitive screens. Focus the target window before using push-to-talk. The app remembers the last external window for typed prompts. It shares a bounded set of relevant control labels and crops app-specific screenshots to the target window. Whole-screen requests keep the full monitor view. A model may request additional inspections. Keep the target visible and unobstructed.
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


## v1.2.0-rc.1 performance and drawing validation

Close the previous OyeClicky process, then run these commands in x64 PowerShell. The ZIP keeps the packaged executable, PRI files and sidecar directories together. The candidate is unsigned.

```powershell
$root = Join-Path $env:USERPROFILE 'Downloads\OyeClicky-v1.2.0-rc.1'
$zip = "$root.zip"
Invoke-WebRequest -Uri 'https://github.com/Dhruvaps/oyeclicky/releases/download/v1.2.0-rc.1/OyeClicky-win-x64.zip' -OutFile $zip
Get-FileHash -LiteralPath $zip -Algorithm SHA256
Expand-Archive -LiteralPath $zip -DestinationPath $root
Set-Location -LiteralPath $root
(Get-Item .\OyeClicky.exe).VersionInfo.ProductVersion
Start-Process -FilePath (Join-Path $root 'OyeClicky.exe') -WorkingDirectory $root
```

Select **Assisted Drive** under **AI settings and permissions**. Type or hold the push-to-talk shortcut and say each request. Record the app's verification and stage timings. Enable **Submit completed push-to-talk commands** to submit automatically when you release the key.

| Check | Command or action | Expected result |
|---|---|---|
| Warm Calculator | “Open Calculator and calculate 245 × 36” | Native Calculator shows 8820, OyeClicky verifies the display, task stays local and no approval opens. Repeat five times with Calculator already open. |
| Cold Calculator | Close Calculator, then repeat the command | Record activation separately from arithmetic, readiness, dispatch and verification. |
| Spoken arithmetic | “Open Calculator, then multiply two hundred and forty-five by thirty-six” | Same result and local path. |
| Scientific Calculator | “Calculate open bracket two plus three close bracket times four squared.” | Scientific mode shows 80. Also try “Calculate twenty percent of 150” for 30. |
| Typing speed | Use the PowerShell prompts below | Check exact Unicode in a new blank Notepad tab and confirm the original tab and clipboard are intact. |
| Permissions | Repeat Calculator in **Review**, then in **Guide** | Review asks once before executing. Guide gives the local answer without opening Calculator. |
| Stop | Say “Stop” and separately press **Ctrl+Alt+Esc** during active work | Speech, guidance and pending desktop actions stop. |

Generate 500 characters and a longer version for the clipboard path. Paste each printed prompt into OyeClicky's command field and press Enter. Set a recognizable plain-text clipboard value before submitting the second prompt, then check it with Get-Clipboard after completion. To exercise the fallback, leave a copied image on the clipboard before submitting the second prompt through speech or manual entry.

```powershell
$sample = 'Café पुणे 245 × 36  ' * 40
'Open Notepad and type ' + $sample.Substring(0, 500)
'Open Notepad and type ' + $sample.Substring(0, 650)
# Copy the longer prompt into OyeClicky's field first, then set the sentinel.
Set-Clipboard -Value 'OyeClicky clipboard sentinel'
# Submit the prompt, then run:
Get-Clipboard -Raw
```

Keep the relevant app visible and enable screen sharing before AI-guided annotations. Direct drawing edits and a rotating primitive run locally.

| Scenario | Command or control | What to verify |
|---|---|---|
| Accurate guidance | “Draw an arrow toward Chrome's Close button.” Then “Circle the Share button in ChatGPT.” | Correct real controls, no click, and click-through away from the panel. Move the target window to check tracking. |
| Multiple targets | “Highlight three visible buttons in this window with separate annotations.” | Three visible targets and readable labels. |
| Walkthrough | “Guide me through changing the Windows display scale one step at a time.” | Correct numbered step, spoken instruction and advancement after the requested state appears. |
| Diagrams | “Draw a flowchart explaining how a computer executes a program.” Repeat for a binary search tree insertion and a router with three connected clients. | Readable nodes, connectors and progressive animation. |
| 3D | “Draw a rotating 3D cube.” Then “Rotate the model 90 degrees around x.” Repeat with “Draw rotating 3D axes” if using Codex or “Draw a rotating 3D axes” for the local scene. | Rotation, projected geometry and axis labels. |
| Local edits | “Make the arrow thicker and change it to blue.” Then “Undo the previous drawing.” | Existing object changes and undo succeeds. |
| Speech and drawing | “Draw and explain a three-step CPU and GPU data transfer, revealing each step as you speak.” | Compare playback start to drawing steps, then use **Pause**, **Resume** and **Replay**. |
| Persistence | Under **Drawing**, use **Save → Editable drawing**, **Clear**, then **Open**. | Same scene reopens. Check PNG transparency, SVG paths and glTF geometry for supported exports. |
| Mixed DPI | Move the target from 3440×1440 to a display with a different scale and rerun the highlight and screenshot preview. | Arrow lands correctly and annotations are excluded from the screenshot. |
| Drawing input | Turn on **Draw with mouse**, add a pen stroke and a shape, and turn it off. | Input intercepts only in drawing mode, and clicks reach the underlying app afterward. |

For a live token comparison, repeat the same prompt and screen state in a fresh chat on each release and record input, cached input and output. Check that **Codex token usage** reports zero Codex tokens for the local Calculator request. Run a consented Indian English WAV corpus with the existing --voice-benchmark command and measure end-of-speech to first audible response on the laptop separately. To measure presentation, run a local compositor or PresentMon trace during a 60-second animated scene at 3440×1440. Record 2D, 3D and idle separately and repeat at mixed DPI. Run a two-hour session with repeated capture, model playback and drawing edits, and export redacted diagnostics if working set or handles keep increasing.

With the official PresentMon console executable on PATH, start the animation first, then record the app's presentation events. Repeat with the same window layout for a 2D animation.

```powershell
PresentMon.exe --process_name OyeClicky.exe --timed 60 --terminate_after_timed --output_file "$env:USERPROFILE\Downloads\OyeClicky-3D.csv"
Get-CimInstance Win32_OperatingSystem | Select-Object Caption, BuildNumber
Get-CimInstance Win32_VideoController | Select-Object Name, DriverVersion, CurrentHorizontalResolution, CurrentVerticalResolution
```

For the two-hour soak, leave this sampler running in a second PowerShell window while repeating the validation tasks. Stop it with Ctrl+C if the app exits early.

```powershell
$log = Join-Path $env:USERPROFILE 'Downloads\OyeClicky-soak.csv'
$until = (Get-Date).AddHours(2)
while ((Get-Date) -lt $until) {
    $p = Get-Process OyeClicky -ErrorAction SilentlyContinue | Select-Object -First 1
    if (!$p) { break }
    [pscustomobject]@{
        Time = (Get-Date).ToString('o')
        CpuSeconds = $p.CPU
        WorkingSetMiB = [math]::Round($p.WorkingSet64 / 1MB, 1)
        PrivateMiB = [math]::Round($p.PrivateMemorySize64 / 1MB, 1)
        Handles = $p.HandleCount
    } | Export-Csv -LiteralPath $log -Append -NoTypeInformation
    Start-Sleep -Seconds 5
}
```
