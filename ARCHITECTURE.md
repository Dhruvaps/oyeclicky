# OyeClicky

Core maps normalized capture coordinates to physical monitor pixels and scales logical dimensions. Checks runs deterministic assertions without desktop dependencies. Desktop is an unpackaged x64 WinUI 3 process. Its dispatcher polls the cursor while highlighting is enabled. A second window uses a Win32 ring region, layered transparency and no activation. The manifest requests per-monitor V2 awareness.

## Companion execution

Core launches the official app-server over stdio, initializes the account, starts or resumes a thread, and receives structured turns. Only answer phrases stream to the speech queue. An action waits for a complete proposal. Desktop allows at most eight steps per request. Controls are scoped to the observed window and resolved again before use. Native UI Automation invokes controls, replaces editable values and scrolls. Chrome keyboard input uses SendInput after focus checks. The bounded browser test runs separately from the shipped executable.

The local Codex profile holds session data. OyeClicky retains the current thread ID. See SECURITY.md for permission boundaries and WINDOWS.md for the acceptance procedure.

## Voice and remaining work

A cancellable turn owns bounded audio queues, and partial transcripts. WASAPI feeds Silero and streaming Zipformer. Only committed provider text goes to chunked Kokoro playback. A new turn cancels generation and flushes playback. Measure echo suppression before enabling hands-free use.

Keep capture and UI Automation local by default. Treat model tool requests as proposals. A local executor must check consent, revalidate target identity and verify postconditions before advancing. Application-owned SQLite history and Credential Manager integration remain future work.

## Local commands and guidance

A bounded parser recognizes explicit app launches, switching, scrolling, Chrome searches and opening a blank Notepad document to type. Guide provides visual guidance, Review asks before a change, and Assisted Drive executes these locally parsed requests directly. The model-based executor applies the policy below. Each step checks its own result before reporting success.

A push-to-talk submission waits for both a finalized transcript and key release. The transcript stays visible, and the turn can be consumed only once. Local Stop and the emergency hotkey cancel pending work. Speech names remain as recognized so an ambiguous app or control can be resolved against current desktop context.

Guidance shows a timed highlight with cursor tracking off. UI Automation proposals use current control IDs, bounds and parent labels. A screenshot-only proposal supplies fractions across the captured monitor. OyeClicky checks its age, monitor geometry and target visibility before mapping the point to desktop pixels. Duplicate snapshots within a request reuse the image already sent to Codex.


## Conversation recovery and window context

The app-server thread ID is saved through atomic replacement. A missing rollout or missing thread can start a replacement thread once before speech or desktop dispatch. If a turn has begun speaking or a desktop action has been dispatched, the app clears the stale thread and ends the task so it cannot repeat effects. Normal app-server shutdown closes stdin before falling back to process termination.

The executor can discover and rank desktop windows, observe a window without activating it, or activate a validated window identity. UI Automation supplies the compact initial control context. A screenshot is captured on demand when accessible labels are insufficient or a request concerns visual content. Independent capture and accessibility inspection can run concurrently. Exact JPEG hashes deduplicate captures within a turn. A recent UI Automation highlight can ground a follow-up after control identity is resolved again.

The procedure bounds the number of proposal steps and records a dispatch ledger so the same mutation against the same control is not sent twice within a request. Guide never mutates windows. Assisted Drive creates a fresh authorization for each user request. The host derives identity from the actual window handle, process, title, control and browser origin. Routine model steps can execute with authorization from the request or a single approved scope. Sensitive actions require their own confirmation. A scope ends when the target materially changes, the task finishes or either stop control cancels the request. Desktop actions verify a relevant observed state change where Windows exposes one. Uncertain outcomes end the task.

## Diagnostic journal

Two bounded rotating JSONL files record typed events, timing, operation IDs, selected control types and HRESULTs. The journal API accepts numbers and known event types. Logs exclude screenshots, transcript text, titles, thread IDs and auth material. Diagnostic export can optionally include the last transcript retained in memory. The waveform shows microphone amplitude and updates only while recording.


## Release candidate distribution

The user-scope installer copies the packaged build into a versioned LocalAppData directory, verifies the copied executable hash and creates a Start menu shortcut. Older versions stay in place. The optional updater runs the installed script, checks official GitHub release metadata for a strictly newer asset, verifies its published digest and version, and stages it through the existing installer. The running process remains in place until the user relaunches it. Startup and automatic staging are independent opt-ins. Windows execution policy still applies.

The cloud path listens for official app-server token events. The dashboard renders reported counters and indicates when no stats have arrived. Repeated accessibility and window lists are omitted if the same thread already received them. Recovery starts with the full context. Local Calculator routing verifies its own display and never queries Codex.

## v1.3.0-rc.1 Liquid-Glass UI, Model Studio and Drawing Lifecycle

`ProviderRouter` (`Core/AiProvider.cs`) and `ProviderSettings` (`Desktop/ProviderSettings.cs`) support `Strict` and `Smart` routing across official `CodexClient`, auto-detected local `FreeLLMAPI` (`http://127.0.0.1:31415/v1`), local `Ollama`, and DPAPI-protected `OpenAI-compatible` endpoints across five roles (`Conversation`, `Visual`, `Automation`, `Reasoning`, `Drawing`). `VisualOverlay` manages automatic 2-second fade-out cleanup for temporary guidance and post-narration explanation scenes while preserving manual and pinned drawings, and `LiquidGlass` (`Desktop/LiquidGlass.cs`) provides `DesktopAcrylicBackdrop` cards and a 7-state Voice Orb.
