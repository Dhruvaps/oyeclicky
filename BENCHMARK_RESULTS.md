# Benchmark protocol

No comparative measurements yet. The 10 geometry checks are separate from grounding accuracy.

Use the specified Ryzen 6800H, 16 GB, RTX 3050 Ti 4 GB host at 3440×1440. Record OS, drivers, app versions, display scaling, model hashes, power mode and network conditions. Compare OyeClicky and HeyClicky on the same clean profile, alternating order across three runs. Keep cold starts separate.

- Use a 10 by 10 grid of labeled buttons. Place centers at ((column + 0.5) × 344, (row + 0.5) × 144) for zero-based indices. Give each button a 100 by 48 pixel hit box. Request each index once per run. Count the first indicated point within bounds in five seconds as a hit. Target at least 95%.
- Use disposable files for ten tasks per run. Open Notepad, enter a fixed sentence, select it, copy it, paste into a second document, save it, reopen it, find a word, zoom in and close. Reset each starting state independently. Verify via file contents or accessibility state within 30 seconds. Count timeouts as failures. Target at least 90%.
- Freeze and hash a consented WAV corpus and reference transcripts. Replay identical PCM to Zipformer, Parakeet and Whisper. Report word error rate, first partial when available and finalization latency separately. Record end of speech to first audible response and command to verified local result. Report median and p95 against 1–2 s and under 500 ms respectively.
- Sample process-tree CPU and working set every second for five idle minutes with models unloaded. Target mean CPU below 2% of total capacity and RAM below 300 MB. Measure presented frames during pointer motion against 60 FPS. Repeat the task sequence for two hours and record crashes, stalls and resource growth.
