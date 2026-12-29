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

## Week 2 — Training Studio

The user approved these eight files on 2026-12-29. The sizes matched the public metadata. The SHA-256 values below were computed locally after download for subsequent integrity checks. See [the preparation script](../tools/prepare-studio.ps1) for the exact sources. Running it with `-Offline` checks all eight files and the extracted DLLs without network access.

| File | Bytes | License and version notes | SHA-256 |
|---|---:|---|---|
| `microsoft.data.sqlite.core.10.0.8.nupkg` | 208178 | MIT | `DC31E393411CFABF62134176A649C5C60993BAB4472EF863C0E44A48EB335656` |
| `org.k2fsa.sherpa.onnx.1.12.14.nupkg` | 136671 | Apache-2.0 | `9E3C1B13CCE55E94A04F7A5DA91E1862FC672DD4791DF0A535A175B2ED80966E` |
| `org.k2fsa.sherpa.onnx.runtime.win-x64.1.12.14.nupkg` | 5916855 | Apache-2.0, bundled ONNX Runtime MIT | `9081E8A0C5E6CBAF20D3A8E847C72977E5D423085ADF779437EEB71E200C45BF` |
| `sqlitepclraw.core.2.1.11.nupkg` | 36180 | Apache-2.0 | `B3F7F112862535FF5CD82E0766E78CCCF081BE98958835654A983B7A90741976` |
| `sqlitepclraw.provider.winsqlite3.2.1.11.nupkg` | 31150 | Apache-2.0 | `100FF501124785B50A381D8FA6BD23943493D48E112B453AB2761CE892B1464F` |
| `system.memory.4.6.3.nupkg` | 192935 | MIT | `26078AEB758C9AE985E8BF851F973026061DA6A5EB4837204D0C2D2204C72955` |
| `silero_vad.onnx` | 2327524 | MIT, v6.2 | `1A153A22F4509E292A94E67D6F9B85E8DEB25B4988682B7E174C65279D8788E3` |
| `campplus.onnx` | 28281139 | Apache-2.0, asset 766772606 | `E6AF4D4C444F3DAB01D991BB9B7D5AF98EB979E329F6C8880A19D5553561ED25` |

- The six NuGet archives are in `.cache/w2/`. The SQLite packages use the local NuGet cache and the Windows system SQLite provider. .NET 10 already supplies System.Memory, so its archive is cached only.
- The sherpa-onnx managed library and native x64 DLLs are extracted into `tools/libs/sherpa-onnx/1.12.14/`. Only those three files are copied to the app output. The [ONNX Runtime license](https://github.com/microsoft/onnxruntime/blob/main/LICENSE) is MIT.
- [Silero VAD](https://github.com/snakers4/silero-vad/tree/v6.2) is in `models/base/silero-vad/`. [CAM++](https://www.modelscope.cn/models/damo/speech_campplus_sv_zh-cn_16k-common) is the [sherpa-onnx ONNX export](https://github.com/k2-fsa/sherpa-onnx/releases/tag/speaker-recongition-models) named `3dspeaker_speech_campplus_sv_zh-cn_16k-common.onnx`, stored as `models/base/speaker-id/campplus.onnx`.
- Windows DPAPI, Windows SQLite and the installed Windows desktop speech voices used in tests are OS components. No new drivers or system installers were used.
