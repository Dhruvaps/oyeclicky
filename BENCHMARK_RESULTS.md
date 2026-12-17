# Benchmark protocol

Geometry checks and physical grounding use separate measurement protocols.

Use the specified Ryzen 6800H, 16 GB, RTX 3050 Ti 4 GB host at 3440×1440. Record OS, drivers, app versions, display scaling, model hashes, power mode and network conditions. Compare OyeClicky and HeyClicky on the same clean profile, alternating order across three runs. Keep cold starts separate.

- Use a 10 by 10 grid of labeled buttons. Place centers at ((column + 0.5) × 344, (row + 0.5) × 144) for zero-based indices. Give each button a 100 by 48 pixel hit box. Request each index once per run. Count the first indicated point within bounds in five seconds as a hit. Target at least 95%.
- Use disposable files for ten tasks per run. Open Notepad, enter a fixed sentence, select it, copy it, paste into a second document, save it, reopen it, find a word, zoom in and close. Reset each starting state independently. Verify via file contents or accessibility state within 30 seconds. Count timeouts as failures. Target at least 90%.
- Freeze and hash a consented WAV corpus and reference transcripts. Replay identical PCM to Zipformer, Parakeet and Whisper. Report word error rate, first partial when available and finalization latency separately. Record end of speech to first audible response and command to verified local result. Report median and p95 against 1–2 s and under 500 ms respectively.
- Sample process-tree CPU and working set every second for five idle minutes with models unloaded. Target mean CPU below 2% of total capacity and RAM below 300 MB. Measure presented frames during pointer motion against 60 FPS. Repeat the task sequence for two hours and record crashes, stalls and resource growth.

## Windows hosted runner sample

[Run 49702856157](https://github.com/Dhruvaps/oyeclicky/actions/runs/49702856157), commit cc5079b. One hosted windows-2025 run without loaded speech models. After 1.5 seconds of warmup the five-second sample used 0.16% CPU normalized by logical processor count. Final process working set was 110.9 MiB. The ring loop completed 18.3 position updates per second over three seconds. The first 1024×768 WGC frame took 204 ms including initialization and CPU copy, excluding presentation. Position updates are not compositor FPS. These measurements do not establish any laptop, sustained workload or comparison targets.

[Run 49703278188](https://github.com/Dhruvaps/oyeclicky/actions/runs/49703278188), commit 4d4cad9. Same hosted runner protocol. Idle CPU averaged 0.08% over 5.01 s, working set ended at 111.1 MiB, and the ring loop ran at 21.0 updates/s. WGC acquired the first 1024×768 frame in 249 ms. The preview control reported a 253×190 layout. A direct DXGI duplication call then acquired a 1024×768 frame in 44 ms and assigned it to the preview. These single samples were taken sequentially and cannot establish relative backend performance.


## Desktop command checkpoint

The hosted Windows run at 3aff7d0 sampled 0.23% average CPU over 5.00 seconds, 130.2 MiB working set, and 24.0 ring updates per second. The first 1024×768 frame took 208 ms with WGC and 39 ms with DXGI in successive samples. These are measurements from the hosted runner. Laptop input latency, physical ultrawide performance and presented frame rate remain unmeasured. [Windows run](https://github.com/Dhruvaps/oyeclicky/actions/runs/49732819423)


## Paced ASR fixture

The unchanged recognition model ran on the Linux cloud host with two Kokoro-generated English reference utterances fed in 32 ms blocks. It recognized all ten reference words. The nine-word sentence produced its first partial at 1,468 ms and final result at 3,419 ms from feed start. The one-word Stop produced a final at 1,402 ms and no partial. This exercises ASR timing and accuracy on a small generated fixture. It cannot establish microphone-to-command latency or Indian English word error rate.

To run a corpus, convert each recording to 16 kHz, mono, PCM16 WAV and create a JSON array with `file` and `reference` for each recording. Run `dotnet Checks/bin/Release/net10.0/Checks.dll --voice-benchmark <models> <manifest.json>` from the repository after a Release build. Paths may be relative to the manifest. Omit the manifest to run the generated smoke benchmark. It reports edit counts and timings without printing actual transcript text. Use the same consented Indian English clips before and after changing the recognizer.

## Reliability checkpoint

The consolidated `da7e7a8` Windows build showed 0.23% idle CPU and 127.8 MiB working set over a five-second hosted sample. It recorded 17.6 marker updates per second and one 1024×768 acquisition at 852 ms with WGC and 33 ms with DXGI. This does not establish target laptop latency or compositor FPS. [Windows build](https://github.com/Dhruvaps/oyeclicky/actions/runs/49737734098)

The separate capture soak measured the preceding `839668d` build with the same capture path. During 61.6 seconds, it acquired and previewed 27 frames and exited cleanly. Process working set started at 156.5 MiB, peaked at 160.2 MiB, and ended at 154.2 MiB. Idle CPU before capture was 0.47%. The short test provides a memory sample under repeated capture. Multi-hour growth, presented frame rate, real microphone timing and GPU usage on the laptop remain unmeasured. [Hosted capture soak](https://github.com/Dhruvaps/oyeclicky/actions/runs/49738104512)


## v1.1.0-rc.1

The final hosted Windows build at abe26fe sampled 0.16% idle CPU and 128.6 MiB working set over five seconds. The moving cursor probe observed 27.8 marker position updates per second, with a requested 16 ms cadence. Actual presented FPS and the physical 60 FPS target remain unverified. WGC and DXGI first-frame samples were 254 ms and 27 ms at 1024×768.

The alternating WGC and DXGI probe previewed 97 frames over 181.1 seconds. Working set was 162.4 MiB at start, 172.3 MiB peak and 95.5 MiB at finish. Private memory was 67.7 MiB at start and 60.8 MiB at finish. Handles started at 1,014, reached 1,076, 1,099 and 1,115 at the quarter checkpoints, and ended at 1,114. Explicit collection in the probe reduced that to 1,111 handles and 54.6 MiB private memory. The counts leveled late in the short run. This does not establish that handles remain bounded over a long session. [Windows measurements](https://github.com/Dhruvaps/oyeclicky/actions/runs/49862037737)

The paced, generated English speech fixture on Linux recognized all ten reference words again. The longer phrase's first partial arrived 1,460 ms from feed start. The one-word Stop produced its final at 1,386 ms. The fixture supplies no Indian English accent accuracy, physical microphone latency, or cloud response timing.


## v1.3.0-rc.1 local Windows 3440×1440 checkpoint

- `setup-windows.ps1`: `0 Warning(s), 0 Error(s)`, `71` regression checks passed, `Checks --protocol` passed (`codex-cli 0.178.0`).
- `runner-probe.ps1` on native `3440×1440` Windows: `DXGI 3440×1440` acquisition `59 ms`, `WGC 3440×1440` acquisition `212 ms`, screen context crop `3440×1440` to `520×680` verified, `33.8` overlay updates/s (`exclusion set True`), visual scene dispatch `38.7 ms`, `16.3` drawing surface updates/s (`3.34%` CPU, `318.8 MiB`, click-through, export, undo/redo, stop, and desktop pixels verified), and `0.06%` idle CPU (`5.00 s`, `319.0 MiB` working set).

## Post-v1.2.0-rc.1 local Windows 3440×1440 checkpoint

- `Checks --performance`: 70 regression checks passed; spoken arithmetic `0.092 ms` cold, `0.009 ms` median, `0.012 ms` p95; accessibility context `17,727 → 4,347` bytes (`40/160` controls).
- `runner-probe.ps1` on native `3440×1440` Windows: `DXGI 3440×1440` acquisition `62 ms`, `WGC 3440×1440` acquisition `268 ms`, screen context crop `3440×1440` to `500×620` verified, `34.3` overlay updates/s (`exclusion set True`), visual scene dispatch `41.8 ms`, `16.8` drawing surface updates/s (`3.56%` CPU, `297.4 MiB`, click-through, export, undo/redo, stop, and desktop pixels verified), and `0.04%` idle CPU (`5.01 s`, `297.6 MiB` working set). Clipboard probe skipped locally because the live desktop clipboard was busy.

## v1.2.0-rc.1

Published from `1217ddd` ([Release](https://github.com/Dhruvaps/oyeclicky/releases/tag/v1.2.0-rc.1) · [Windows build `49877418406`](https://github.com/Dhruvaps/oyeclicky/actions/runs/49877418406) · [Browser & desktop CI `49877416306`](https://github.com/Dhruvaps/oyeclicky/actions/runs/49877416306) · [Update check `49966263085`](https://github.com/Dhruvaps/oyeclicky/actions/runs/49966263085)). The user reported 17 of 18 prior-candidate laptop acceptance passes. Calculator was slow and requested an extra scope approval. The user also flagged typing throughput. The reported Codex example used 23,332 input tokens with 22,184 cached, and 30 output tokens.

| Measurement | Result | Scope |
|---|---:|---|
| Spoken arithmetic first timed parse and evaluation | 0.096 ms | After the regression suite on Linux, excludes Windows |
| Spoken arithmetic median and p95 | 0.008 ms and 0.013 ms | 249 warm parses of the same expression |
| Serialized accessibility context | 17,727 → 4,347 bytes | 160 → 40 fixture controls, with the requested Share target retained |
| Unambiguous local calculation | 0 Codex calls | Local routing, with native display readback before desktop success |

The context fixture measures a 75.5% reduction in serialized bytes. Cloud token usage depends on the model, cache, session history and screenshot selection. A matched live before/after token and first-response benchmark still needs an authenticated session. Physical microphone timing, Indian English accuracy, real Calculator startup, mixed-DPI accuracy and presented frame rate require the laptop. [Reproduction instructions](WINDOWS.md)

Across two hosted Windows browser integration runs (`49876532582` and `49877416306`), the isolated Chrome Calculator fixture verified `8820` in `161.2 ms` (`77.7 ms` readiness, `0.2 ms` dispatch, `81.4 ms` verification) and `386.8 ms` (`186.8 ms` readiness, `0.3 ms` dispatch, `197.1 ms` verification), compared with `1,922.3 ms` and `4,973.0 ms` for seven verified UI Automation clicks. Microsoft Calculator is absent from the hosted image.

| 500 Unicode code units (`49876532582` / `49877416306`) | Per-character calls | One native batch |
|---|---:|---:|
| Native input dispatch | 35.7 ms / 67.8 ms | 5.3 ms / 11.0 ms |
| Browser processing from first to last DOM input event | 289.4 ms / 647.0 ms | 327.9 ms / 765.0 ms |
| Verification after dispatch | 300.9 ms / 669.6 ms | 334.1 ms / 780.0 ms |

Batched dispatch reduced native input dispatch time in both runs, while full Chrome DOM processing and verified readback remained above 200 ms. A separate Notepad command on `49877416306` took `381.7 ms` editor ready, `1.6 ms` dispatch, and `212.7 ms` verify (`333.0 ms` / `1.0 ms` / `91.9 ms` on `49876532582`).

On `49877418406` (`1217ddd`), the hosted Windows probe measured `0.23%` idle CPU (`5.00 s`) and `280.1 MiB` working set, `28.0 updates/s` overlay cursor tracking (`exclusion set True`), `517 ms` WGC 1024×768 acquisition, and `16.8 drawing surface updates/s` (`38.6 ms` dispatch, `12.24%` CPU, `288.8 MiB`, desktop pixels, click-through, export, undo/redo, and Stop verified). Hosted drawing surface updates are distinct from presented GPU frames. The 180.8 s capture soak previewed 97 frames with working set `210.1 MiB` start, `213.1 MiB` peak, and `106.5 MiB` final, private memory `89.3 → 72.9 MiB`, and handles `1,075 → 1,156` (`1,111`, `1,141`, `1,157` at quarters). Clipboard stage and unique-marker restoration passed.

The paced speech benchmark reran the real local voice models and recognized all ten words in two generated English references (Kokoro `24000 Hz, 67203 samples` -> Zipformer final `106 blocks` and local Stop recognized on `49877418406`; `1,465 ms` partial / `3,398 ms` final and `1,392 ms` Stop on the paced Linux fixture). Its generated English audio gives no measured Indian English word error rate or live microphone latency.

An authenticated synthetic Codex request could not complete in this cloud because the inference proxy returned HTTP CONNECT 403. No live token reduction or first-response latency is available for this candidate. The matching model-response benchmark requires the signed-in Windows laptop.
