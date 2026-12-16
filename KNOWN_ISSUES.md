# Known issues

- Linux cannot generate Windows resources or exercise the WinUI dispatcher. Windows App Runtime activation, transparency, DPI transitions and focus behavior remain untested.
- The diagnostic timer requests 32 ms ticks. This is below the final 60 FPS target. No frame timings have been measured.
- The diagnostic has no global emergency hotkey. It cannot execute desktop actions.
- No installer exists. See STATUS.md for missing components.
