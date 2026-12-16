# Known issues

- Linux cannot generate Windows resources or exercise the WinUI dispatcher. The user confirmed launch and click-through on Windows. Mixed-DPI transitions and focus retention still need testing.
- The diagnostic timer requests 32 ms ticks. This is below the final 60 FPS target. No frame timings have been measured.
- Shortcut registration can conflict with other apps. If the stop shortcut cannot register, PTT is disabled. Desktop automation is unavailable.
- Voice uses the default audio endpoints. Native model initialization and the current synthesis operation can take time to return after cancellation. No echo canceller or hands-free mode is enabled.
- No installer exists. See STATUS.md for missing components.
