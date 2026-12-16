# Known issues

- Linux cannot generate Windows resources or exercise the WinUI dispatcher. The user confirmed launch and click-through on Windows. Mixed-DPI transitions and focus retention still need testing.
- The overlay requests 16 ms ticks and avoids repositioning at rest. True presented FPS on the physical display remains unmeasured.
- Shortcut registration can conflict with other apps. If the stop shortcut cannot register, PTT is disabled. Assisted Drive only skips approval for locally scoped routine actions. Some apps do not expose the necessary accessibility patterns. Uncertain results stop the task.
- Voice uses the default audio endpoints. Native model initialization and the current synthesis operation can take time to return after cancellation. Hands-free is optional and defaults off. The microphone pauses during output or an active task. Echo cancellation and hands-free interruption are still open.
- The packaged per-user installer and opt-in release staging preserve earlier copies. The EXE and scripts are unsigned.
- This cloud network blocks live Codex turns. The user confirmed one live screen answer on the prior laptop build. Signed-in recovery and Share highlighting passed the user’s prior laptop build. Recheck them with the release candidate.
- The search tool targets English Chrome and Google Search. Consent prompts, policy restrictions and network challenges can interrupt it. The browser test saw an intermittent failure before passing with the same tool implementation.
- The AI pointer supports fresh screenshot coordinates as well as UI Automation. The target must be visible. Visual-only clicking without an accessible control remains open.
- Hosted Calculator availability, physical mixed-DPI behavior and a long-duration laptop soak remain unverified.
- Native pointer drag is verified against a custom pointer control. The HTML drag-and-drop fixture did not deliver a verified drop.
- Modern Notepad and spoken Stop passed the user’s prior laptop build. Calculator arithmetic, hands-free timing, tray behavior and startup on the release candidate still require physical testing.
