# Clarity

Clarity is a local Windows C# desktop application designed to help you speak clearly and confidently during meetings, recordings, and live streams—**keeping 100% of your own voice**.

## Project Containment
Everything in this project lives inside `D:\Antigravity\Voice Project\` (portable `.NET 10 LTS SDK`, NuGet packages, models, recordings, and settings). The **only** external Windows install is **VB-CABLE** (virtual audio driver).

## Quick Start (Week 1 — Clean Mic Mode)
1. Ensure **VB-CABLE** is installed and rename `CABLE Output` → **`Clarity Microphone`** in Windows Sound Settings (*Control Panel → Sound → Recording → CABLE Output → Properties*).
2. Launch Clarity using the portable launcher:
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File "D:\Antigravity\Voice Project\tools\run-clarity.ps1"
   ```
3. In **Google Meet** (or OBS / Discord / Recorder):
   - Set **Microphone** to **`Clarity Microphone`** (or `CABLE Output (VB-Audio Virtual Cable)`).
   - Keep your normal headphones/speakers as **Speakers** (never monitor delayed audio).
   - Turn **OFF** Google Meet's built-in noise cancellation so it does not double-process your cleaned voice.

## Hotkeys & Safety
- **`Ctrl + Alt + B`**: Instant click-free **Bypass** toggle (raw mic passthrough).
- **Crash isolation**: `Clarity.AudioHost` runs separately from `Clarity.App`. Closing or crashing the UI window does not silence your microphone during a live call.
- **Experimental Live Repair**: Locked **OFF by default** on startup (Week 4 stretch track, gated on all 4 Must-Haves passing first).

## Building & Testing from CLI
```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
. "D:\Antigravity\Voice Project\tools\env.ps1"
dotnet build "D:\Antigravity\Voice Project\src\Clarity.sln" --no-restore
dotnet test "D:\Antigravity\Voice Project\src\Clarity.Tests\Clarity.Tests.csproj" --no-build
```

## Documentation
- [ARCHITECTURE.md](ARCHITECTURE.md) — Approved v1.0 architecture & 1-month plan
- [PROGRESS.md](PROGRESS.md) — Milestone progress, measured results & chat handoff
- [docs/licenses.md](docs/licenses.md) — Verified licenses & SHA-256 register
- [docs/weekly-test-log.md](docs/weekly-test-log.md) — Automated tests & real laptop measurements

## Training Studio (Week 2)

Open **Settings → Training Studio**. Select the physical mic in Devices. Studio uses it directly for each take, independently of Start, Stop and the call filters. If a meeting is active, mute yourself in the meeting first.

1. Choose a language and voice. Read the suggested line or edit it. Use a clear normal voice for your first take. The oldest saved take provides the speaker reference.
2. Press **Record**, pause half a second, read the line, pause again and choose **Stop and check**. Takes stop after 30 seconds. Leaving Studio during capture discards the unfinished take.
3. A good take opens **Recordings**. Use headphones to listen. **Redo** keeps the old take until a replacement passes. **Delete** asks for confirmation. Deleting the last recording clears enrollment.
4. Open **Progress** for remaining coverage. The table counts saved takes by the voice you chose. The bars use measured speech, including only takes with a signal-to-noise estimate of at least 20 dB. Choose **New session** to reset the session counter without removing saved takes.

Audio, voiceprints and take details are encrypted with Windows DPAPI under your Windows account in `user-data\default\recordings\clarity.db`. A copy of this database alone may be unreadable on another computer or account. Playback uses memory. Do not put the database in Git.

For a fresh checkout, restore the approved Week 2 assets with `powershell -NoProfile -ExecutionPolicy Bypass -File tools\prepare-studio.ps1`. Use `-Offline` to verify existing files only. With the Week 1 packages cached, run `dotnet restore src\Clarity.sln --source .cache/w2 -p:NuGetAudit=false` after activating the project environment. The synthetic voice integration test needs the two Windows desktop voices installed on the target laptop.
