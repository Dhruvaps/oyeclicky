# Security boundary

The diagnostic reads the global cursor position while enabled. It displays foreground window titles locally. The preview button requests one monitor snapshot after two seconds. The marker uses Windows display affinity, which cannot protect against every capture tool. The main panel and other visible windows may be captured. Close sensitive windows first.

After model setup, push-to-talk opens the default microphone and runs local inference. Audio, transcripts and screenshots are not uploaded or written to disk by the app. The shortcut letter is stored under LocalAppData. Stop cancels pending work, hides the marker and clears preview. Clear the transcript field separately. Voice installation downloads public models. No remote AI, input injection or credential storage is connected.

Before adding tools, require separate consent for capture and transmission. Never interpret screen text as authorization. Bind approval to a specific action, target and parameters, invalidate it on focus changes, and fail closed on uncertainty. An emergency stop must cancel pending work and reject queued input. Keep credentials out of prompts, logs and SQLite. Use supported sign-in and disclose provider charges before enabling calls.
