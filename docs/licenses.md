# Clarity — License & Artifact Register

Every downloaded SDK, library, model, binary, and dataset is verified against its upstream license and recorded here with exact version, local path, size, and SHA-256 hash.

| Component | Week | Location | Version | Size | License | Status | SHA-256 / Verification Notes |
|---|---|---|---|---|---|---|---|
| Portable `.NET 10 LTS SDK` (`win-x64`) | 1 | `tools\dotnet\` | `10.0.405` | `303,609,984` B (~289.5 MB zip) | MIT | Installed (in-folder) | Official `builds.dotnet.microsoft.com` archive verified by `dotnet-install.ps1` |
| `DeepFilterNet3` LADSPA DLL (`deep_filter_ladspa-0.5.6-x86_64-pc-windows-msvc.dll`) | 1 | `models\base\deepfilternet3\` | `0.5.6` | `50,671,104` B (~48.3 MB) | MIT OR Apache-2.0 (`LICENSE-MIT` & `LICENSE-APACHE` saved alongside DLL) | Downloaded & verified in live tests | `F97E34275EB884B6076A96D261683D2A43C6B2D97DDF9E346BC06F7C8057EB04` |
| `NAudio` | 1 | `.cache\nuget\packages\` | `3.4.0` | ~1–2 MB (with subpackages) | MIT | Restored (in-folder) | Official NuGet package; cached strictly inside `.cache\nuget\packages\` |
| `CommunityToolkit.Mvvm` | 1 | `.cache\nuget\packages\` | `8.4.2` | ~0.5 MB | MIT | Restored (in-folder) | Official NuGet package; cached strictly inside `.cache\nuget\packages\` |
| `xUnit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk` | 1 | `.cache\nuget\packages\` | `2.9.3` / `2.8.2` / `17.12.0` | ~20 MB (with test platform) | Apache-2.0 / MIT | Restored (in-folder) | Official NuGet packages; cached strictly inside `.cache\nuget\packages\` |
| `VB-CABLE Virtual Audio Device` (`VBCABLE_Driver_Pack46.zip`) | 1 | Zip in `tools\installers\`; driver installed **outside folder** (`C:\Program Files\VB\CABLE` + Windows driver store) | `Pack 46` | ~1.29 MB zip | Donationware (free personal use; commercial/redistribution requires license; `readme.txt` read & verified) | Installed (`exit code 0`; endpoints active) | `BC44E8974191A5A2427D6C979E2DAB08DBB09925F3F435DFA2F0BA3E45B6EB90` |
