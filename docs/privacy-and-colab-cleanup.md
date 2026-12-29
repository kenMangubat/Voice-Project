# Clarity — Privacy, Containment & Cloud Cleanup Policy

## Local-Only Data Guarantee
- All settings (`user-data\settings.json`), recordings (`user-data\<profile>\recordings\`), pronunciation bank clips (`user-data\<profile>\bank\`), SQLite database (`clarity.db`), and personal voice models (`models\user\<profile>\`) live strictly inside `D:\Antigravity\Voice Project\`.
- Clarity never writes configuration, caches, or recordings to `%APPDATA%` or `%LOCALAPPDATA%`.
- Clarity collects zero telemetry.
- `.gitignore` excludes `user-data/`, `models/`, `tools/`, `.cache/`, `.tmp/`, and all raw audio/model files so your recordings cannot be accidentally committed to Git.

## Voice Identity Safety
- Clean Mode (Week 1) uses 100% your real voice (DSP + DeepFilterNet3 noise suppression only).
- Experimental Live Repair (Week 4, gated behind all 4 Must-Haves passing) is **always OFF by default** at startup and in meetings (`SettingsStore` actively overrides any saved `liveRepairEnabled = true` back to `false` on load).
- Local speaker voiceprints and trained personal models (Weeks 2–4) are encrypted at rest with Windows DPAPI tied to your Windows user account.

## Google Colab Cleanup Checklist (Week 4, Only If Colab Training Is Run)
1. Upload your encrypted training bundle only to Colab's ephemeral `/content/` runtime disk (avoid persistent Drive storage whenever possible).
2. Download the trained model artifact back into `models\user\<profile>\` and verify it passes the local Own-Voice Gate.
3. In Google Colab, select **Runtime → Disconnect and delete runtime** so `/content/` is wiped immediately.
4. If Google Drive was mounted temporarily, delete the uploaded zip and empty **Google Drive Trash**.
