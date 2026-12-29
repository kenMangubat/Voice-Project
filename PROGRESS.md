# Clarity — Progress & Chat Handoff

**Last updated:** 2026-12-29  
**Current Milestone:** **Week 1 Complete — Awaiting User Verification & Approval before starting Week 2**  
**Architecture Reference:** [ARCHITECTURE.md](ARCHITECTURE.md) (Approved v1.0)

---

## Completed Milestones

### Week 1 — Foundation + Clarity Microphone (VB-CABLE) + Clean Mode (DeepFilterNet3)
- **Status:** Built, self-reviewed, automated tests passing (**14/14**), real end-to-end latency measured (**105.7–128.9 ms**), crash isolation & CPU/RAM verified. **Stopped at Week 1 Milestone Gate awaiting user test & Google Meet approval.**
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

### Open Items / Pending User Checks Before Week 2
1. **Windows Microphone Privacy:** Currently set to **`Deny`** (`HKCU\...\ConsentStore\microphone`), which blocked re-running the post-fix live hardware soak test (`0x80070005`). Once re-enabled by the user, re-run **Measure End-to-End Delay** inside Clarity and verify `0` buffer underruns on live mic input.
2. **Rename VB-CABLE Endpoint:** Rename `CABLE Output (VB-Audio Virtual Cable)` → **`Clarity Microphone`** in Windows Sound Settings.
3. **Real Google Meet Test:** Verify Clarity Microphone in Google Meet (quiet/shy, normal, and loud/emphatic voice + `Ctrl+Alt+B` bypass).

---

## Next Steps (Start ONLY After User Approves Week 1)

### Week 2 — Training Studio & Multi-Range Voice Recording (Must-Have 3)
1. **Before downloading anything for Week 2**, present the Week 2 Download Approval List (exact versions, sizes, licenses inside `D:\Antigravity\Voice Project`):
   - `Microsoft.Data.Sqlite` (MIT)
   - `org.k2fsa.sherpa.onnx` + `win-x64` runtime (Apache-2.0) + `3D-Speaker CAM++` / `WeSpeaker` speaker-embedding ONNX (Apache-2.0 / CC-BY-4.0) for DPAPI-encrypted enrolled-speaker verification
   - `Silero VAD v6` ONNX (MIT) for smart silence/truncation QA
2. Build SQLite database (`user-data\<profile>\clarity.db`), DPAPI speaker enrollment, English + **BisTaglish (English + Cebuano + Tagalog)** prompt library, Recording QA (SNR, clipping, truncation, enrolled-speaker check), Vocal-Range Analyzer (LUFS, F0 pitch, spectral tilt, syllable rate), and the Acoustic Coverage Readiness Grid UI in `Clarity.App`.
3. Stop at end of Week 2 with automated tests, laptop speed measurements, and user recording session verification.
