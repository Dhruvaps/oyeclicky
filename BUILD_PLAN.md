# Build and validation order

1. Follow [WINDOWS.md](WINDOWS.md) to build the self-contained x64 application or launch the CI artifact.

2. Toggle the ring over a clickable test control. Check focus, click delivery, mixed DPI, negative monitor origins, toggle-off and process exit. Add hotkeys, structured diagnostics and Windows Graphics Capture with DXGI fallback. Verify overlay exclusion.
3. Test WASAPI loopback isolation, VAD, partial transcripts, barge-in and device changes. Compare recognizers using BENCHMARK_RESULTS.md.
4. Verify supported Codex sign-in, streamed responses and session continuation before sharing any approved visual context. Measure grounding against annotated controls.
5. Gate MCP tools and SendInput behind local policy. Test stale targets, denied actions, recovery and immediate cancellation.
6. Add searchable memory, deletion, settings, task monitor and tray controls. Run regression and stability gates.
7. Pin Velopack after compatibility checks. Validate install, update and uninstall in a clean Windows VM. Record signature state and SHA-256 before distributing OyeClicky-Setup.exe.

Linux cloud checks use bash build.sh with the SDK environment described in the saved startup instructions.
