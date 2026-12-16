# Build and validation order

1. On Windows 11 x64 use the .NET 10.0.405 SDK, Visual Studio with WinUI tools and the matching x64 Windows App Runtime 1.8. From D:\OyeClicky run the commands below in order, stopping on any failure.

       dotnet restore OyeClicky.slnx --locked-mode
       dotnet run --project Checks -c Release --no-restore
       dotnet build OyeClicky.slnx -c Release --no-restore
       dotnet run --project Desktop -c Release --no-build

2. Toggle the ring over a clickable test control. Check focus, click delivery, mixed DPI, negative monitor origins, toggle-off and process exit. Add hotkeys, structured diagnostics and Windows Graphics Capture with DXGI fallback. Verify overlay exclusion.
3. Test WASAPI loopback isolation, VAD, partial transcripts, barge-in and device changes. Compare recognizers using BENCHMARK_RESULTS.md.
4. Verify supported Codex sign-in, streamed responses and session continuation before sharing any approved visual context. Measure grounding against annotated controls.
5. Gate MCP tools and SendInput behind local policy. Test stale targets, denied actions, recovery and immediate cancellation.
6. Add searchable memory, deletion, settings, task monitor and tray controls. Run regression and stability gates.
7. Pin Velopack after compatibility checks. Validate install, update and uninstall in a clean Windows VM. Record signature state and SHA-256 before distributing OyeClicky-Setup.exe.

Linux cloud checks use bash build.sh with the SDK environment described in the saved startup instructions.
