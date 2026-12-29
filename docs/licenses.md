# Clarity — License & Artifact Register

Every downloaded SDK, library, model, binary, and dataset is verified against its upstream license and recorded here with exact version, local path, and SHA-256 hash.

| Component | Week | Location | Version | License | Status | SHA-256 / Verification Notes |
|---|---|---|---|---|---|---|
| Portable `.NET 10 LTS SDK` (`win-x64`) | 1 | `tools\dotnet\` | Pending approval | MIT | Awaiting user OK | To be recorded upon download |
| `DeepFilterNet3` LADSPA DLL (`deep_filter_ladspa-0.5.6-x86_64-pc-windows-msvc.dll`) | 1 | `models\base\deepfilternet3\` | `0.5.6` | MIT OR Apache-2.0 | Awaiting user OK | Official Rikorose/DeepFilterNet release; SHA-256 to be recorded upon download |
| `NAudio` (+ subpackages) | 1 | `.cache\nuget\packages\` | `3.x` / `2.x` (pinned on restore) | MIT | Awaiting user OK | To be recorded upon `dotnet restore` |
| `CommunityToolkit.Mvvm` | 1 | `.cache\nuget\packages\` | `8.4.x` (pinned on restore) | MIT | Awaiting user OK | To be recorded upon `dotnet restore` |
| `xUnit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk` | 1 | `.cache\nuget\packages\` | Pinned on restore | Apache-2.0 / MIT | Awaiting user OK | To be recorded upon `dotnet restore` |
| `VB-CABLE Virtual Audio Device` | 1 | **Outside folder** (`C:\Program Files\VB\CABLE` + Windows driver store) | Latest `Driver_Pack45/46` | Donationware (free personal use; commercial/redistribution requires license) | Awaiting user OK | Planned external exception; installer not bundled in repo |
