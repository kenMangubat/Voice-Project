# Clarity — Weekly Test & Measurement Log

Every milestone records real executed tests, measured hardware numbers on the target laptop (`Intel i5-1240P, 16 GB RAM, Iris Xe, Windows 11 Pro`), and explicit notes on anything that failed or was not tested.

---

## Week 1 — Clarity Microphone + Clean Mode (DeepFilterNet3)

- **Status:** Pending Week 1 download/install approval
- **Automated Tests (`dotnet test`):** _Not yet run_
- **Measured End-to-End Latency Breakdown:**
  - Stretch target: `45 ms` (not a pass/fail gate)
  - WASAPI Capture + Clean DSP + DeepFilterNet3 LL + WASAPI Render + VB-CABLE Loopback: _To be measured_
  - Recommended realistic limit: _To be determined from measurements_
- **CPU & RAM Usage:** _To be measured_
- **Crash-Isolation Test (`Clarity.App` killed while `Clarity.AudioHost` runs):** _Not yet run_
- **Google Meet Acceptance Test:** _Pending user test_
- **Failures / Untested Items:** _None recorded yet_
