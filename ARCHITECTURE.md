# OyeClicky

Core maps normalized capture coordinates to physical monitor pixels and scales logical dimensions. Checks runs deterministic assertions without desktop dependencies. Desktop is an unpackaged x64 WinUI 3 process. Its dispatcher polls the cursor while highlighting is enabled. A second window uses a Win32 ring region, layered transparency and no activation. The manifest requests per-monitor V2 awareness.

## Companion execution

Core launches the official app-server over stdio, initializes the account, starts or resumes a thread, and receives structured turns. Only answer phrases stream to the speech queue. An action waits for a complete proposal. Desktop allows at most eight steps per request. Controls are scoped to the observed window and resolved again before use. Native UI Automation invokes controls, replaces editable values and scrolls. Chrome keyboard input uses SendInput after focus checks. The bounded browser test runs separately from the shipped executable.

The local Codex profile holds session data. OyeClicky retains the current thread ID. See SECURITY.md for permission boundaries and WINDOWS.md for the acceptance procedure.

## Voice and remaining work

A cancellable turn owns bounded audio queues, and partial transcripts. WASAPI feeds Silero and streaming Zipformer. Only committed provider text goes to chunked Kokoro playback. A new turn cancels generation and flushes playback. Measure echo suppression before enabling hands-free use.

Keep capture and UI Automation local by default. Treat model tool requests as proposals. A local executor must check consent, revalidate target identity and verify postconditions before advancing. Application-owned SQLite history and Credential Manager integration remain future work.

## Local commands and guidance

A bounded parser recognizes explicit app launches, switching, scrolling, Chrome searches and opening a blank Notepad document to type. Guide provides visual guidance, Review asks before a change, and Assisted Drive executes these locally parsed requests directly. Other proposed changes still require review. Each step checks its own result before reporting success.

A push-to-talk submission waits for both a finalized transcript and key release. The transcript stays visible, and the turn can be consumed only once. Local Stop and the emergency hotkey cancel pending work. Speech names remain as recognized so an ambiguous app or control can be resolved against current desktop context.

Guidance shows a timed highlight with cursor tracking off. UI Automation proposals use current control IDs, bounds and parent labels. A screenshot-only proposal supplies fractions across the captured monitor. OyeClicky checks its age, monitor geometry and target visibility before mapping the point to desktop pixels. Duplicate snapshots within a request reuse the image already sent to Codex.
