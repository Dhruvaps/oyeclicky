# OyeClicky status

## v1.3.0-rc.1 candidate

- **Text generation & native input**: `Routine.Parse` distinguishes literal typing from generative prompts (such as `"Open Notepad and type a 200-word paragraph about AI"`). `WindowsTools.Act` supports replacing existing `TextPattern` documents via `Ctrl+A` + `ClipboardPaste` (`>= 64` chars), chunked `SendInput` Unicode batching (32-char batches) to prevent dropped/repeated keys in modern tabbed Notepad, and bounded `documentText` inspection.
- **Provider routing & Model Studio**: `ProviderRouter` and `ProviderSettings` auto-detect FreeLLMAPI's configured port (`http://127.0.0.1:31415/v1` from `%APPDATA%\FreeLLMAPI\config.json`), remove the `codexSignedIn || true` bypass, add `Strict` vs `Smart` routing modes, 5 task roles, model discovery (`/v1/models`, `/api/tags`), connection latency testing, and per-provider token/latency reporting (`tokens unavailable` when unreported).
- **Drawing lifecycle & compound 3D**: Temporary UI guidance and explanation scenes fade out and auto-clear after the configurable cleanup delay (default `2.0 s`, after narration finishes), while manual/pinned drawings persist. `VisualScene.LocalCommand` supports compound 3D modifications (`"Rotate the cube 90 degrees and switch to wireframe mode"`).
- **Liquid-Glass UI & Companion**: Native `DesktopAcrylicBackdrop`, translucent glass cards, animated 7-state Voice Orb (`Idle`, `Listening`, `Thinking`, `Speaking`, `Executing`, `Drawing`, `Error`), compact floating voice mode, and permitted routine apps (`TaskAuthorization`).
- **Local Windows 3440×1440 validation**: `setup-windows.ps1` built `v1.3.0-rc.1` with `0 Warning(s), 0 Error(s)`, passed all `71` regression checks, `Checks --protocol` (`codex-cli 0.178.0`), and `runner-probe.ps1` (`DXGI 59 ms`, `WGC 212 ms`, `33.8` overlay updates/s, `16.3` drawing surface updates/s, `0.06%` idle CPU, `319.0 MiB`). Visual UI inspected at `520×680`.

## Post-v1.2.0-rc.1 development checkpoint

Building on `v1.2.0-rc.1` (`1217ddd`), main now adds:
- **Advanced visual intelligence**: `callout`, `badge`, `plot` (safe mathematical expression evaluator), `physics` (real-time `projectile`, `pendulum`, `spring`, `orbit`, `collision` simulations), `mesh` (`.obj` and embedded `.gltf` 3D model import), multi-point `curved` paths, `flow`/`bounce` animations, per-phrase speech cue synchronization (`AdvanceSpeech`), and expanded local voice/toolbar controls (`zoom in/out`, `wireframe/solid`, `orthographic/perspective`, `next/previous step`).
- **Performance optimizations**: Cached D3D11/WinRT `IDirect3DDevice` across `Capture.Snapshot` calls and zero-copy `IBufferByteAccess` transfer in `LayeredDrawingSurface`.
- **Configurable AI providers**: `ProviderRouter` and `ProviderSettings` preserving official `CodexClient` while adding optional local `Ollama` (with model discovery), local `FreeLLMAPI` (free-tier proxy), and authorized `OpenAI-compatible` endpoints (DPAPI-encrypted key storage), role-based routing (`Conversation`, `Visual`, `Automation`), capability-aware automatic fallback, and per-provider usage tracking.
- **Everyday companion UX**: Compact floating voice-first mode (`420×300`) and live privacy/mode indicator badge.
- **Local Windows validation**: `setup-windows.ps1` built with 0 warnings and 0 errors, passed 70/70 regression checks, `Checks --protocol` with `codex-cli 0.178.0`, and `runner-probe.ps1` on native `3440×1440` Windows (`DXGI 62 ms`, `WGC 268 ms`, `34.3` overlay updates/s, `16.8` drawing surface updates/s, `0.04%` idle CPU).

## v1.2.0-rc.1 release candidate

The consolidated unsigned Windows x64 release candidate is published from `1217ddd` (`1217dddc5422ff55892de4bcae4f7c5f7c016308`). The release ZIP is 312,145,431 bytes with SHA-256 `8de7522a15abad5b29bb675a97ea4bf0ace8bed7aeb606a456fcf0e43f354be9`. [Release](https://github.com/Dhruvaps/oyeclicky/releases/tag/v1.2.0-rc.1) · [Download](https://github.com/Dhruvaps/oyeclicky/releases/download/v1.2.0-rc.1/OyeClicky-win-x64.zip) · [Publish run](https://github.com/Dhruvaps/oyeclicky/actions/runs/49958022508)

Hosted Windows x64 CI (`49877418406`) and browser/desktop integration (`49877416306`) both passed on `1217ddd`, and published update integration (`49966263085`) verified discovering `v1.2.0-rc.1` from the official GitHub release feed and staging it side-by-side alongside a running `v1.1.0-rc.1` process without modifying the running executable. [Windows build](https://github.com/Dhruvaps/oyeclicky/actions/runs/49877418406) · [Desktop integration](https://github.com/Dhruvaps/oyeclicky/actions/runs/49877416306) · [Update integration](https://github.com/Dhruvaps/oyeclicky/actions/runs/49966263085)

- **Verified on hosted Windows (`1217ddd`)**: All 66 regression checks (including the original 57), conversation recovery and no-replay checks, clipboard stage and unique-marker ownership restoration, Kokoro-to-Zipformer local speech and Stop recognition, WGC/DXGI capture (`517 ms` WGC 1024×768 sample) and 180.8 s soak, and the visual drawing probe (transparent desktop pixels, click-through, capture exclusion, export, undo/redo, and Stop cleanup).
- **Still requires physical laptop validation**: Native Microsoft Calculator startup/result verification/no redundant approvals (absent from hosted image; Chrome Calculator fixture verified `8820`), live Codex token counts and first-response latency (cloud proxy returned HTTP CONNECT 403), physical 60 FPS GPU presentation vs hosted surface updates (`16.8` drawing surface updates/s, `28.0` overlay updates/s), mixed-DPI grounding, live speech and visual walkthroughs, Indian English WER, and long-duration stability. General 3D model imports, physics demonstrations, and per-phrase narration synchronization remain unfinished. [Laptop instructions](WINDOWS.md) · [Benchmarks](BENCHMARK_RESULTS.md)

## Laptop acceptance for v1.1.0-rc.1

The user reported 17 of 18 passes on the physical Windows laptop. Calculator was slow and asked for additional task authorization. Typing throughput also needs improvement.

## v1.1.0-rc.1 task authorization

The consolidated unsigned release contains the Windows x64 ZIP, the per-user installer and the optional updater. It was built from abe26fe. The release ZIP is 312,074,890 bytes with SHA-256 500a28debc9e9a5d3cd8d739b45a1b7889f809be43e4c43ddaa364ae2e3dec7d. [Release](https://github.com/Dhruvaps/oyeclicky/releases/tag/v1.1.0-rc.1) · [Download](https://github.com/Dhruvaps/oyeclicky/releases/download/v1.1.0-rc.1/OyeClicky-win-x64.zip)

Hosted Windows installed a previous version, found this release on the real GitHub feed, downloaded and verified the ZIP, and staged the new version alongside the running older process. The running version's file stayed unchanged. [Published update integration](https://github.com/Dhruvaps/oyeclicky/actions/runs/49863648763)

The Windows x64 release candidate at abe26fe keeps the native executor, Guide and Review modes, spoken Stop and Ctrl+Alt+Esc. Assisted Drive grants ordinary work from the current request or a single approval for an additional scope. It rechecks the target window, process, control and browser page before dispatch. Sensitive actions retain individual confirmation. The journal records decisions, consent, dispatch and scope revocation without recording request text or credentials.

57 regression checks passed. Windows integration calculated 245 × 36 through both scoped UI Automation clicks and native Calculator keystrokes, reading 8820 back from a real test window without per-button approval. It also checked Explorer, Notepad, Chrome, spoken Stop recognition, thread recovery, both capture backends, and installation. Microsoft's Calculator package is absent from the hosted Windows image. The acceptance prompt still needs a physical test in the native Calculator app. Hosted shell CI verified per-user startup registration and removal, plus tray hide and restore through its native callback. [Windows build](https://github.com/Dhruvaps/oyeclicky/actions/runs/49862037737) · [Desktop integration](https://github.com/Dhruvaps/oyeclicky/actions/runs/49862034811) · [Shell integration](https://github.com/Dhruvaps/oyeclicky/actions/runs/49862283668)

The candidate adds Codex-reported token counters, unchanged-context reuse, overlapping speech synthesis and playback, opt-in hands-free listening, spoken number forms including lakh and crore in the local Calculator route, a floating panel option, animated guidance, tray and startup controls, a per-user installer and opt-in side-by-side release staging. Neither the model weights nor the base Codex sign-in architecture changed. The installer and build are unsigned.

Physical validation still includes live Codex token figures, hands-free audio, the native Calculator acceptance and presented frame rate. The cloud proxy denies live Codex inference. Indian English word error rate and extended hardware stability remain unmeasured. The 181-second hosted capture run passed but retained more handles than at the start, with the counts leveling near the end. [Laptop instructions](WINDOWS.md) · [Benchmarks](BENCHMARK_RESULTS.md)

## Physical laptop acceptance at da7e7a8

The user confirmed all six retests passed on the physical Windows laptop. Notepad typing, ChatGPT Share highlighting, spoken Stop, conversation recovery, contextual follow-up and complex automation form the working baseline. During Calculator use, repeated approvals for individual digits exposed the next usability issue.

## Reliability and desktop companion build

The unsigned Windows x64 artifact at `da7e7a8` passed Windows compilation, launch and exit, 51 regression checks, real app-server missing-thread recovery, sign-in handoff, both capture backends, one minute of repeated preview capture, independent UI Automation highlighting, and local speech and cancellation tests. SHA-256 `de70573cd9075fe996f324b9db4cf1c7326c5707207ae890ee75ef56fcecc4dd`. [Download](https://github.com/Dhruvaps/oyeclicky/actions/runs/49737734098/artifacts/16970443274) · [Windows CI](https://github.com/Dhruvaps/oyeclicky/actions/runs/49737734098)

The same build passed isolated Chrome and desktop integration. Windows verified Explorer launch, Notepad readback, detection of an unavailable window, activation of a discovered Chrome window, the Close control, shortcut focus changes, editable field contents, an accessible result without a title change, double-click, a custom-control drag and cancellation while the mouse button was held. It also verified scrolling, a new Chrome tab and Google results. The hosted image lacks the Windows Calculator package. Native HTML drag-and-drop did not verify an outcome in its initial fixture and remains a separate gap. [Desktop integration](https://github.com/Dhruvaps/oyeclicky/actions/runs/49737733027)

The compact panel includes an expandable conversation view, collapsible advanced diagnostics, a recording waveform and locally saved system, light and dark theme choices. Assisted Drive checks selected model-proposed opens, named-window switches and scrolling against the user request. Clicks, typing, drag and arbitrary shortcuts require review. Screen observations begin with accessibility when useful, and capture an image when the named control has no matching label or the model requests visual context.

The six physical retests above supersede the earlier open acceptance items. Connected Codex testing from this cloud host is blocked by HTTP 403. Calculator arithmetic, broader visual-only interaction, opt-in hands-free mode, system tray, installer and update infrastructure, true presented FPS, Indian English WER, and a long-duration laptop soak remain open. The paced ASR harness and the hosted soak are documented. The separate soak ran for 61.6 seconds and previewed 27 frames, with working set ending at 154.2 MiB after a 160.2 MiB peak. [Benchmarks](BENCHMARK_RESULTS.md) · [Windows instructions](WINDOWS.md)

## Laptop acceptance at 3aff7d0

The user confirmed File Explorer launch, Calculator launch, a Chrome search in a new tab, AI highlighting of Chrome's Close button, and a live answer about the actual screen. The live answer described the ChatGPT conversation, checklist, Calculator position and value, and current OyeClicky mode. The same laptop run failed to enter Notepad text. ChatGPT Share highlighting and spoken Stop during an active task still need retesting. Starting a new chat temporarily cleared a missing-rollout error.

## Desktop commands and independent guidance

The unsigned Windows x64 checkpoint at `3aff7d0` passed Windows CI. It includes one-shot push-to-talk submission on key release, Enter for typed commands, an independent AI highlight, and Guide, Review and Assisted Drive. Automatic execution is limited to explicit, locally parsed routines. Model-proposed desktop mutations still require review. [Download the ZIP](https://github.com/Dhruvaps/oyeclicky/actions/runs/49732819423/artifacts/16967889469) · [Windows CI](https://github.com/Dhruvaps/oyeclicky/actions/runs/49732819423)

Windows verified 44 regression checks, official Codex sign-in handoff, the local speech round trip and spoken Stop, native capture and preview, placement and removal of a highlight on a real UI Automation control with cursor tracking off, and clean process exit. The artifact SHA-256 is `d97609c21e015f8857d838c8ba14d4f2e8b18dcdf915f2db4f2b7802193da0f7`.

The companion code at `3aff7d0` also passed the hosted desktop integration suite. The runner opened Explorer, resolved and activated the test Chrome window, resolved the real Close control, verified UI Automation edit, click and scroll outcomes, opened a blank Chrome tab and verified Google results for “cars.” Cancelling before submission left the new tab unchanged. Notepad accepted “Hello Dhruva.” in a blank document and the app read the result back. The hosted image lacked the Windows Calculator AppX package, so Calculator launch requires the laptop. The follow-up suite also verified the local scroll command and the unavailable-window recovery path. [Desktop integration](https://github.com/Dhruvaps/oyeclicky/actions/runs/49732966113)

The cloud proxy still returns HTTP 403 for live Codex requests. Screen Q&A, live model selection of the Share and Close buttons, conversation follow-ups and connected speech latency need a signed-in Windows session. Physical microphone and hotkey behavior, interruption during an active task and mixed-DPI placement need retesting on the laptop. Screenshot coordinates and app-name parsing were tested separately. ASR weights are unchanged. The planner can use UI labels to resolve ambiguous spoken terms and the transcript remains available for editing.

The current checkpoint supports a bounded set of routine desktop operations. Arbitrary-app automation, double-click and drag verification, optional hands-free mode, tray, personality and voice options, installer and updates remain open.

## Previous companion test build

[Windows run 49709241991](https://github.com/Dhruvaps/oyeclicky/actions/runs/49709241991) passed at 9655a37. [Download unsigned x64 ZIP](https://github.com/Dhruvaps/oyeclicky/actions/runs/49709241991/artifacts/16958393310) (310,024,889 bytes). SHA-256 `438835171c49edbc0e0d1588bce561cd83ed5ec0806650be00cd49f5c9b3d0b2`. See [Windows instructions](WINDOWS.md).

All 33 regression checks passed. Hosted Windows verified launch and exit, official Codex protocol and browser sign-in URL generation with an isolated profile, 27 UI Automation controls, hotkey registration, both capture backends, model speech round trip, interruption checks and local recognition of synthesized Stop. The official client is bundled. Speech models remain separate.

| Acceptance | Evidence and remaining work |
|---|---|
| A. Screen Q&A | Real monitor capture and speech synthesis passed separately. Live vision response pending. |
| B. Pointing | Real Close control resolved in Chrome. Model choice and visible pointer accuracy pending. |
| C. Chrome search | Direct integration test verified the search. Voice-to-model planning and confirmation sequence pending. |
| D. Stop | Local spoken command matching and cancellation tests passed. Test physical interruption during playback and desktop actions. |

The cloud proxy denied the live Codex endpoint. A connected laptop sign-in and real model turns are still required. No synthetic model responses were substituted.

## Laptop baseline at 4d4cad9

The user confirmed real microphone recognition of “Search for cars on new tab in Chrome” on Windows. Reported CPU was 0.2% and RAM was 326.9 MiB. This was a spot reading during validation. Recognition did not establish browser execution. Preserve the earlier user-confirmed cursor tracking, click-through and toggle-off behavior.

## Speech baseline artifact

[Run 49703278188](https://github.com/Dhruvaps/oyeclicky/actions/runs/49703278188) passed at 4d4cad9. [Download the unsigned x64 ZIP](https://github.com/Dhruvaps/oyeclicky/actions/runs/49703278188/artifacts/16956846405) and follow [WINDOWS.md](WINDOWS.md) for local speech setup. SHA-256 `ebd9473ed9facc7e6e0849d4d54ded34ad9f83a1b6763d774b9389d43fc6830a`.

Windows CI passed 25 regression checks, the real model round trip and cancellation checks. WinUI launched and exited cleanly. Both shortcuts registered, a foreground handle resolved, and Windows accepted the marker exclusion request. WGC and directly invoked DXGI both supplied frames to the preview. Automatic failover on a real WGC failure remains untested. See [measurements](BENCHMARK_RESULTS.md).

## Initial setup

The remote advertised no refs. The initial checkout had no commits or existing files. This Linux x64 host exposes 5 CPUs and a 32 GiB memory limit. The requested Windows machine and D drive were unavailable.

## Verified here

- Microsoft .NET 10.0.405 SDK archive matched the release metadata SHA-512. Locked restore succeeded twice.
- Release execution of Checks passed all 10 cases for monitor mapping, invalid inputs, DPI scaling and overflow.
- The Desktop Compile target generated OyeClicky.dll containing the cursor interop implementation.
- Reference repository metadata and installed package declarations are recorded in DEPENDENCIES.md. Documentation and redistribution review remain incomplete.

## Windows validation

See [WINDOWS.md](WINDOWS.md) for CI downloads and local setup. All 15 mapping checks passed locally including five inverse mapping tests. Linux checks compile managed code only. Windows run 49698475940 built the solution, passed all 15 checks and published locally on the runner. Pre-upload checks found no published app index even after querying the project-specific PRI name. The panel title now uses a RESW resource. Setup copies the generated project index and checks PanelTitle via MakePri dump. [Windows x64 run 49699134554](https://github.com/Dhruvaps/oyeclicky/actions/runs/49699134554) passed on f950cf9. All 15 checks passed, MakePri confirmed PanelTitle in OyeClicky.pri, and GitHub stored the [unsigned x64 artifact](https://github.com/Dhruvaps/oyeclicky/actions/runs/49699134554/artifacts/16954986258) (89,963,776 bytes). CI did not launch the UI.

## Interactive Windows validation

The user launched the diagnostic on their laptop and confirmed smooth cursor tracking, normal click-through and immediate ring removal when toggled off. The screenshot showed 96 DPI. Frame rate, mixed-DPI transitions and focus retention remain unmeasured.

## Remaining checks

Check mixed DPI, foreground title accuracy, visual marker exclusion, shortcut delivery, real WASAPI input and playback, cancellation latency and ultrawide performance on the laptop. These checks refer to the speech baseline. Companion changes are tracked separately.

## Capture and controls milestone

Managed compilation and 21 local checks passed. Added WGC snapshots, DXGI duplication on the matching output, rotation handling, per-monitor DPI lookup, marker exclusion, foreground process and title, global hold and stop keys, and live process metrics. The original ring rendering code remains in place. The earlier laptop confirmation applies only to the original build. New capture, exclusion, mixed DPI, hotkeys, latency and resource readings require interactive verification. Updates per second count ring position updates, not frames presented.

## Voice milestone

Windows run 49701015091 built the capture milestone and passed 21 checks. The subsequent voice changes passed 25 local regression checks and managed compilation. With checksum-verified models, a Linux CPU test synthesized a sentence with Kokoro, detected speech and silence using Silero, produced two partial Zipformer transcripts, and recognized the complete sentence after extending final decoder padding. WASAPI recording, playback, interruption and Windows UI behavior need laptop testing. Models are installed separately by setup-voice.ps1.

Windows run 49701603862 passed the model test but its optional launch probe exited early (0xC000027B). Avoid that artifact. UI controls now initialize during launch and the scroll container owns the panel from creation. The workflow now requires process launch and records managed launch exceptions on the runner.

Windows run 49702856157 resolved the launch failure after adding WinUI framework metadata and ensuring the controls PRI was available. The hosted runner launched, registered marker exclusion, acquired a WGC frame and exited cleanly. Silence, active ASR cancellation, pre-cancellation and Kokoro phrase cancellation were tested alongside the complete sentence regression. See BENCHMARK_RESULTS.md for scope.

## Companion implementation

The original laptop baseline is preserved in fe5cb18. Managed compilation and 33 checks passed locally. The official app-server handshake succeeded in an isolated signed-out profile. The cloud session also recognized an existing ChatGPT sign-in and created a thread. The first model turn timed out while reconnecting and this cloud proxy denied the Codex service with HTTP 403. No live conversation, vision, AI-directed action or spoken answer has been verified. Browser sign-in and interactive A–D remain pending.

[Browser integration run 49708817479](https://github.com/Dhruvaps/oyeclicky/actions/runs/49708817479) used an isolated Chrome profile. It verified the real Close control at (983,30), typed and clicked on a local form, verified scrolling, opened a new tab, and verified Google results for “cars” through UI Automation. This exercised the Windows tools directly, independently of the model and confirmation UI. The test exposed an ANSI/Unicode title mismatch which was fixed in both native window readers. Local tests also confirmed that Kokoro audio for “Stop” passed through the recognizer to the stop matcher, and the isolated Codex client returned its official HTTPS sign-in URL.
