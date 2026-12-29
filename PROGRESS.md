# Clarity — Progress & Chat Handoff

**Last updated:** 2026-12-29  
**Current Milestone:** **Week 2 Training Studio ready for user testing.**
**Architecture Reference:** [ARCHITECTURE.md](ARCHITECTURE.md) (Approved v1.0)

---

## Completed Milestones

### Week 1 — Foundation + Clarity Microphone (VB-CABLE) + Clean Mode (DeepFilterNet3)
- **Status:** Built, self-reviewed, automated tests passing (**14/14**), real end-to-end latency measured (**105.7–128.9 ms**), crash isolation & CPU/RAM verified. **User approved moving to Week 2. Manual checks are recorded separately below.**
- **What Was Built (All inside `D:\Antigravity\Voice Project`, except approved VB-CABLE driver):**
  - Portable `.NET 10.0.405` LTS SDK in `tools\dotnet\`, session isolation in `tools\env.ps1`, `nuget.config`, `.gitignore`, and portable launcher `tools\run-clarity.ps1`.
  - 6-project C# solution (`src\Clarity.sln`): `Clarity.Core`, `Clarity.Audio`, `Clarity.Speech`, `Clarity.AudioHost`, `Clarity.App`, `Clarity.Tests` (**0 warnings, 0 errors** in Release).
  - **Real `DeepFilterNet3` integration** via official precompiled `deep_filter_ladspa-0.5.6-x86_64-pc-windows-msvc.dll` (`MIT OR Apache-2.0`, stored in `models\base\deepfilternet3\`, SHA-256 logged in `docs\licenses.md`).
  - Full Clean Mode DSP chain (`48 kHz` mono, zero allocations/frame): `80 Hz` High-Pass → DeepFilterNet3 Neural Denoise → Clarity EQ (`280 Hz` cut + `3200 Hz` presence) → **Quiet/Shy Voice Lift** (gated upward compressor) → **Loud/Angry Peak Protection** (downward compressor + `2 ms` lookahead `-1.0 dBFS` brickwall limiter) → click-free `10 ms` Bypass crossfade.
  - Crash-isolated 2-process runtime: `Clarity.AudioHost` (Named Pipe IPC + shared-memory PCM tap + auto mic reconnect + feedback-loop guard) + `Clarity.App` (WPF Mic Dashboard with live Input/Output/LUFS/Quiet-Lift/Limiter meters, Quiet-to-Confident projection badge, built-in **Measure End-to-End Delay** button, and global `Ctrl+Alt+B` Bypass hotkey).
  - **Safety invariant enforced:** `LiveRepairEnabled` is always `false` on startup (`SettingsStore` strips/overrides any saved `true`).
  - **VB-CABLE Pack 46** installed cleanly (`exit code 0`), leaving default speakers and mic untouched.

### Key Measured Results (Week 1)
- **Automated Tests (`dotnet test -c Release`):** `14 / 14 PASSED`
- **DeepFilterNet3 Noise Suppression:** `40.32 dB` pause noise reduction; `20.00 ms` exact algorithmic delay; `21.94 ms` full Clean DSP delay; `0.21–0.32 ms` paced call latency (`2.47–3.13 ms` raw compute / 10 ms frame).
- **Real End-to-End Delay (Mic WASAPI + DeepFilterNet3 + Clean DSP + WASAPI Render + factory VB-CABLE):** **`105.65 – 128.94 ms`** (median **`~120 ms`**; Bypass baseline alone without DSP was `79.8 – 93.2 ms`).
  - **Recommendation:** Keep `45 ms` as an aspirational stretch target (unreachable with stock VB-CABLE because VB-CABLE + WASAPI alone is `~80 ms`), and adopt **`≤ 150 ms`** as the realistic Clean Mode limit for factory VB-CABLE (within ITU-T G.114 interactive call transparency).
- **Crash Isolation & Resources:** Force-killing `Clarity.App.exe` left `Clarity.AudioHost.exe` running cleanly at **`0.12%` total CPU** (`2.0%` of 1 core) and **`122.2 MB` Working Set RAM** (`55 MB` private).

### Week 1 follow-up and verification

- The WPF redesign and blue waveform icon are included in Git commit `ede4da1`. Start and Stop, the input level, status and mic name are on the main screen. Devices, Voice, Testing and health, and General are in Settings.
- Release tests passed 14/14 after the redesign. Debug and Release app builds succeeded after adding the icon. WPF rendering checks covered 100%, 125%, 150% and 200% scaling.
- Windows subsequently reported microphone access allowed and listed "Clarity Microphone (VB-Audio Virtual Cable)". A short hardware check used Microphone (2.0 Camera) and CABLE Input. Both meters responded, the delay test measured 117.3 ms, and the sample showed zero overruns and underruns. The bypass command, voice reset and stop worked.
- **Not verified** — the 30+ minute Google Meet call, including normal, quiet and loud speech, background noise, volume, perceived delay, uninterrupted audio and Ctrl+Alt+B while Meet has focus. No user results were reported.
- **Not verified** — sustained post-fix hardware stability, audible continuity during a UI crash, manual UI sign-off, switching between physical monitors at different scales, and any other unreported user checks. Process survival and brief measurements alone cannot establish call quality.

## Week 2 — Training Studio

**Implemented and awaiting three user sessions.** The approved files are installed locally. The [license register](docs/licenses.md) records their hashes and the [test log](docs/weekly-test-log.md) records results and limitations. No Week 3 work has started.

- Open Settings → Training Studio. There are 32 editable prompts across English, Cebuano, Tagalog and mixed speech. The guide suggests underrepresented language and voice combinations. Sessions include normal, quiet and projected speech.
- The Studio captures 48 kHz mono directly from the selected physical microphone. It leaves Week 1 processing unchanged. Silero VAD and CAM++ support quality checks and speaker matching. Estimates include pitch, integrated loudness, spectral balance and syllable rate. The checks cannot verify the spoken words.
- Playback, transactional redo, deletion and progress are available. User-bound DPAPI protects audio, metadata and voiceprints before they reach SQLite. The database is `user-data\default\recordings\clarity.db`. Playback is in memory.
- Release build clean. Two final runs passed 20/20 tests each. Six final warm ten-second benchmarks took 216.2–258.7 ms. Earlier slower results and one non-repeating DeepFilterNet timing warning are in the log.
- **Not verified** — audible playback, accuracy on labelled real speech, speaker matching across the user's languages and delivery styles, sustained performance and all manual session results. See the [user test instructions](README.md#training-studio-week-2). Stop here for user verification.
