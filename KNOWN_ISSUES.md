# Known issues

- Linux cannot generate Windows resources or exercise the WinUI dispatcher. The user confirmed launch and click-through on Windows. Mixed-DPI transitions and focus retention still need testing.
- The diagnostic timer requests 32 ms ticks. This is below the final 60 FPS target. No frame timings have been measured.
- Shortcut registration can conflict with other apps. If the stop shortcut cannot register, PTT is disabled. Assisted Drive only skips approval for locally scoped routine actions. Some apps do not expose the necessary accessibility patterns. Uncertain results stop the task.
- Voice uses the default audio endpoints. Native model initialization and the current synthesis operation can take time to return after cancellation. No echo canceller or hands-free mode is enabled.
- No installer exists. See STATUS.md for missing components.
- This cloud network blocks live Codex turns. The user confirmed one live screen answer on the prior laptop build. Signed-in thread recovery after a restart and live Share highlighting remain to be retested.
- The search tool targets English Chrome and Google Search. Consent prompts, policy restrictions and network challenges can interrupt it. The browser test saw an intermittent failure before passing with the same tool implementation.
- The AI pointer supports fresh screenshot coordinates as well as UI Automation. The target must be visible. Visual-only clicking without an accessible control remains open.
- Hosted Calculator availability, physical mixed-DPI behavior and a long-duration laptop soak remain unverified.
- Native pointer drag is verified against a custom pointer control. The HTML drag-and-drop fixture did not deliver a verified drop.
- Modern Notepad tab selection and spoken interruption still need a laptop pass on the new build.
