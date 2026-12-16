# Security boundary

The diagnostic reads the global cursor position while enabled. It has no AI connection, audio or screen recorder, input injection or credential store. Disable highlighting or close the panel to stop polling.

Before adding tools, require separate consent for capture and transmission. Never interpret screen text as authorization. Bind approval to a specific action, target and parameters, invalidate it on focus changes, and fail closed on uncertainty. An emergency stop must cancel pending work and reject queued input. Keep credentials out of prompts, logs and SQLite. Use supported sign-in and disclose provider charges before enabling calls.
