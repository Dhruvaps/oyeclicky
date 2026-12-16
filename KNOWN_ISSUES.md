# Known issues

- Linux cannot generate Windows resources or exercise the WinUI dispatcher. The user confirmed launch and click-through on Windows. Mixed-DPI transitions and focus retention still need testing.
- The diagnostic timer requests 32 ms ticks. This is below the final 60 FPS target. No frame timings have been measured.
- Shortcut registration can conflict with other apps. If the stop shortcut cannot register, PTT is disabled. Desktop changes require approval. Some apps do not expose the necessary accessibility patterns. Uncertain results stop the task.
- Voice uses the default audio endpoints. Native model initialization and the current synthesis operation can take time to return after cancellation. No echo canceller or hands-free mode is enabled.
- No installer exists. See STATUS.md for missing components.
- Live Codex turns were blocked by this cloud network. Browser sign-in, thread recall and model-directed A–D tests remain to be verified on a connected Windows machine.
- The search tool targets English Chrome and Google Search. Consent prompts, policy restrictions and network challenges can interrupt it. The browser test saw an intermittent failure before passing with the same tool implementation.
- The AI pointer requires a currently visible UI Automation control. There is no free-form visual clicking fallback. The assistant panel can obscure other windows.
