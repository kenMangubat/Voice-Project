# Clarity — Weekly Test & Measurement Log

Every milestone records real executed tests, measured hardware numbers on the target laptop (`Intel i5-1240P, 16 GB RAM, Iris Xe, Windows 11 Pro`), and explicit notes on anything that failed or was not tested.

---

## Week 1 — Clarity Microphone (VB-CABLE) + Clean Mode (DeepFilterNet3)

- **Date:** 2026-12-29
- **Build:** `dotnet build src\Clarity.sln -c Release` → **0 Warnings, 0 Errors** (6 projects on portable `.NET 10.0.405` LTS inside `tools\dotnet\`)
- **Automated Tests (`dotnet test -c Release`):** **14 / 14 PASSED**
  1. `RingBuffer_Wraparound_PreservesExactSamples` — PASS
  2. `RingBuffer_OverrunAndUnderrun_AreCountedWithoutBlocking` — PASS
  3. `RingBuffer_ReadWrite_AllocatesZeroBytes` — PASS (`0` bytes allocated over 500 write/read cycles)
  4. `SharedMemoryAudioTap_RoundTripsPcmSamples` — PASS
  5. `RingBufferWaveProvider_48kTo44100_HasZeroUnderrunsAndZeroDriftOverFiveSeconds` — PASS (`0` underruns, `0` overruns over 500 ticks)
  6. `HighPassFilter_Attenuates30HzRumble_Preserves1000HzVoice` — PASS
  7. `QuietLift_BoostsQuiet36dBfsTone_DoesNotBoostLoud16dBfsTone_DoesNotBoostSilence` — PASS
  8. `BrickwallLimiter_CapsPlus6dBfsBurst_BelowMinus1dBfs_WithZeroNaN` — PASS
  9. `CleanDspChain_ZeroAllocations_InSteadyState_AndClickFreeBypassCrossfade` — PASS (`0` bytes allocated in steady state; smooth bypass crossfade)
  10. `SettingsStore_StaysInsideProjectFolder_AndEnforcesLiveRepairOffOnLoad` — PASS (rejects tampered `liveRepairEnabled: true`)
  11. `FolderIsolation_NoClarityDataWrittenToAppData` — PASS
  12. `AudioHostIpc_NamedPipe_HandlesStatusBypassSettingsAndShutdown` — PASS
  13. `DeepFilterNet3_LoadsOfficialDll_SuppressesNoise_AndRunsFasterThanRealTime` — PASS (**40.32 dB** noise reduction in pause, speech RMS preserved at `0.0639`, `0` underruns, `0.324 ms` paced call time per 10 ms frame)
  14. `LatencyMeasurer_DspChainDelay_MeasuresRealAlgorithmicDelay` — PASS (**20.00 ms** DeepFilterNet3 algorithmic delay, **21.94 ms** full Clean DSP chain delay, **0.8969** probe correlation, `0` underruns)

### Measured End-to-End Latency Breakdown (Real Hardware + VB-CABLE Pack 46)
Measured across 6 real loopback runs (`CABLE Input` → VB-CABLE kernel driver → `CABLE Output`, factory-default VB-CABLE buffer):

| Stage | Measured Value | Notes |
|---|---|---|
| Physical Mic WASAPI Capture Period | `~10.0 ms` | Windows shared-mode default period |
| Windows WASAPI Render + VB-CABLE Factory Buffer + Capture (Bypass Baseline Loopback) | `69.8 – 83.1 ms` (median `~77 ms`) | Measured with all DSP bypassed (`BypassBaselineMs` incl. mic = `79.8 – 93.2 ms`) |
| DeepFilterNet3 Algorithmic Delay (v0.5.6 LADSPA LL model) | `20.00 ms` | Measured directly via cross-correlation (`corr = 0.8969`) |
| Clean Mode Brickwall Limiter Lookahead | `+1.94 ms` (~`2.0 ms`) | Transparent zero-overshoot peak protection |
| Live Clean Mode + DeepFilterNet3 Total Delta over Bypass | `+25.8 – +40.1 ms` | `20 ms` DFN3 + `2 ms` limiter + `0–1` scheduling frame |
| **Measured Total End-to-End Delay (Factory VB-CABLE)** | **`105.65 – 128.94 ms`** (median `~120 ms`) | 6 successful runs (`105.65`, `118.90`, `119.50`, `120.62`, `128.42`, `128.52`, `128.94 ms`) |
| DeepFilterNet3 CPU Compute | `2.47 – 3.13 ms` raw / `0.21 – 0.32 ms` paced call per `10 ms` frame | `~2%` of 1 core (~`0.12%` total machine CPU) |

- **Stretch Target (`45 ms`) Evaluation & Recommendation:**
  - The `45 ms` stretch target is **not achievable** with factory-default VB-CABLE + Windows shared-mode WASAPI + DeepFilterNet3, because Windows WASAPI + factory VB-CABLE *alone* (even with all DSP bypassed) measures **`79.8 – 93.2 ms`**.
  - **Recommended realistic Clean Mode limit:** **`≤ 150 ms`** with factory-default VB-CABLE (comfortably within ITU-T G.114's `150 ms` transparent interactive voice limit for Google Meet, with zero manual driver tuning needed).
  - *(Optional user tweak: lowering VB-CABLE Control Panel `Max Latency` from `7168` to `2048` samples can shave ~25–35 ms off VB-CABLE's baseline if you ever want ~80–95 ms.)*

### Crash-Isolation & Resource Metrics (`Clarity.AudioHost` + `Clarity.App`)
- Launched `Clarity.AudioHost.exe` and `Clarity.App.exe`, forcefully killed `Clarity.App.exe` (`Stop-Process -Force`):
  - `Clarity.AudioHost.exe` remained alive and responsive for the full 15-second post-crash soak (`1,501 frames` processed).
  - **Sustained CPU:** **`0.12%` total machine CPU** (`2.0%` of 1 core) — well below `≤ 8%` budget.
  - **Memory:** **`122.2 MB` Working Set** (`55.0 MB` private) — well below `≤ 250 MB` budget.
  - Clean `--shutdown` exited cleanly (`HasExited = True`).

### Self-Review Audit & Bugs Found/Fixed Before Handoff
1. **Fixed (Crash):** Unloading `deep_filter_ladspa.dll` via `NativeLibrary.Free` while Rust's internal worker/logger threads exited caused a native test-host crash → cached native library handle for process lifetime.
2. **Fixed (Latency/Glitches):** Windows default 15.6 ms timer tick + thread priority inversion (`Highest`/`Pro Audio` starving the DLL's internal Rust worker thread) caused DeepFilterNet3 underrun warnings and +10 ms buffer bumps → added `timeBeginPeriod(1)`, balanced `AboveNormal` priority, and real-time-paced warm-up (`0` underrun warnings now).
3. **Fixed (Audio Glitches):** Initial live soak test revealed a 2-sample/frame resampler drift bug at `48 kHz → 44.1 kHz` and missing pre-fill (`533` underruns), plus Bluetooth `Headset (SIBYL)` disconnect leaving `IsRunning = true` → implemented exact phase-continuous resampler (`0` underruns verified over 500 frames in unit test), 20 ms jitter pre-fill, automatic mic reconnect on disconnect, `DeviceState.Active` check, and `Start()` rollback on failure.
4. **Fixed (Routing):** VB-CABLE Pack 46 registers both `CABLE In 16ch` and `CABLE Input` → fixed auto-selection to strongly prefer standard 2-channel `CABLE Input`.
5. **Fixed (UX Diagnostics):** Translated Windows `0x80070005` (`E_ACCESSDENIED`) into a clear Windows Microphone Privacy instruction.

### What Failed or Was Not Yet Tested (Honest Reporting)
1. **Post-fix live hardware soak & loopback re-check blocked by Windows Microphone Privacy:** After the first soak test (`06:18 UTC`), Windows Microphone Privacy (`HKCU\...\ConsentStore\microphone`) returned **`Deny`**, causing WASAPI Capture (`0x80070005`) to fail on subsequent automated runs. The 48 kHz → 44.1 kHz zero-underrun fix is verified in automated unit tests, and VB-CABLE end-to-end latency was measured 6+ times before `Deny` activated, **but the post-fix live mic zero-underrun soak test has not yet been re-executed on live hardware**. Re-enabling Windows Microphone access lets you verify it immediately in your Week 1 test!
2. **Manual user tests pending:** Renaming `CABLE Output` → **`Clarity Microphone`** in Windows Sound Settings, interactive UI visual check, `Ctrl+Alt+B` global hotkey test while Chrome/Meet has focus, and the **real Google Meet call test** (quiet/shy, normal, and loud/emphatic speech).

### Week 1 follow-up after the UI redesign

Windows later allowed microphone access and reported the renamed Clarity Microphone endpoint. A short live check registered both meters, 117.3 ms delay and zero buffer overruns or underruns in the sample. The bypass command, voice reset and Stop worked. All 14 automated tests passed after the redesign.

**Not verified** — a sustained post-fix soak, audible continuity through a crash, manual UI and multi-monitor checks, global bypass with Meet focused, and the 30+ minute Google Meet call across all three voice levels. The user approved Week 1 without reporting those results.

## Week 2 — Training Studio, 2026-12-29

- The Release solution build produced zero warnings and zero errors. Two final runs passed 20/20 tests each, including all 14 Week 1 tests. One DeepFilterNet underrun warning appeared during the first concurrent run. It did not recur in the second. This does not establish long-call stability.
- The guide test exercised all 12 language and delivery combinations, the next suggestion after removing a take and measured coverage. Reference tones at 110, 223 and 420 Hz passed the ±3 Hz pitch check. A 1 kHz tone passed the ±1 LU level check. These are tone tests. Accuracy against independently labelled real speech remains unverified.
- Actual Silero and CAM++ inference ran on offline Windows synthetic speech. The initial 0.35 speaker cutoff accepted a different voice. Different-voice scores were about 0.36–0.41, same voice with changed words about 0.91. At 0.50 the test rejected the other speaker and accepted different words and reduced volume from the original speaker. Two synthetic voices cannot validate this setting for the user. No transcription or exact sentence matching is performed.
- Tests covered empty audio, noise, speech with added noise, clipped samples and cut edges. Storage checks covered user-bound DPAPI, reading back PCM samples, absence of representative plaintext sequences in SQLite, a rejected redo, rollback on a missing replacement, successful replacement and deletion including enrollment removal.
- Studio capture received 106,080 samples at 48 kHz from Microphone (2.0 Camera) in a separate in-memory check. The playback endpoint completed 0.5 s of silence. No test used the user's speech as enrollment. Audible quality needs user review.
- A ten-second synthetic clip took 1061–1157 ms in the initial run and 283–338 ms on a subsequent run. After parallelizing speaker and range analysis, the final two runs took 226.8, 231.7, 216.2, 224.3, 258.7 and 241.0 ms. These include the reference lookup, analysis, encryption, transactional replacement and small library reload. All six final samples met the 300 ms target. Cold model load, rendering, larger libraries and sustained load are outside that measurement.
- Offscreen WPF checks covered recording prompts, compact layout, progress, the waveform for an encrypted synthetic take and cancelling a redo. The sandbox lacked a usable Windows profile for DPAPI and SAPI. The successful checks used the normal Windows account and isolated test data.
- **Awaiting the user** — three short sessions with real English, Cebuano, Tagalog and mixed speech across normal, quiet and projected voices. Check audible playback, appropriate rejection, progress, redo and delete. No Week 3 work started.
