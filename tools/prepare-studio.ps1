# Restore only the approved Week 2 assets. No network requests when already present.
[CmdletBinding()]
param([switch]$Offline)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Confirm-StudioFile($relative, $url, $length, $digest) {
    $file = Join-Path $root $relative
    if (!(Test-Path -LiteralPath $file)) {
        if ($Offline) { throw "Missing $relative" }
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $file) | Out-Null
        curl.exe --retry 2 -fsSL $url -o "$file.partial"
        if ($LASTEXITCODE -ne 0 -or (Get-FileHash "$file.partial").Hash -ne $digest) {
            throw "Download or hash check failed for $relative"
        }
        Move-Item -LiteralPath "$file.partial" -Destination $file
    }
    if ((Get-Item -LiteralPath $file).Length -ne $length -or (Get-FileHash $file).Hash -ne $digest) {
        throw "Unexpected file at $relative"
    }
}
Confirm-StudioFile '.cache/w2/microsoft.data.sqlite.core.10.0.8.nupkg' 'https://api.nuget.org/v3-flatcontainer/microsoft.data.sqlite.core/10.0.8/microsoft.data.sqlite.core.10.0.8.nupkg' 208178 'DC31E393411CFABF62134176A649C5C60993BAB4472EF863C0E44A48EB335656'
Confirm-StudioFile '.cache/w2/org.k2fsa.sherpa.onnx.1.12.14.nupkg' 'https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx/1.12.14/org.k2fsa.sherpa.onnx.1.12.14.nupkg' 136671 '9E3C1B13CCE55E94A04F7A5DA91E1862FC672DD4791DF0A535A175B2ED80966E'
Confirm-StudioFile '.cache/w2/org.k2fsa.sherpa.onnx.runtime.win-x64.1.12.14.nupkg' 'https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx.runtime.win-x64/1.12.14/org.k2fsa.sherpa.onnx.runtime.win-x64.1.12.14.nupkg' 5916855 '9081E8A0C5E6CBAF20D3A8E847C72977E5D423085ADF779437EEB71E200C45BF'
Confirm-StudioFile '.cache/w2/sqlitepclraw.core.2.1.11.nupkg' 'https://api.nuget.org/v3-flatcontainer/sqlitepclraw.core/2.1.11/sqlitepclraw.core.2.1.11.nupkg' 36180 'B3F7F112862535FF5CD82E0766E78CCCF081BE98958835654A983B7A90741976'
Confirm-StudioFile '.cache/w2/sqlitepclraw.provider.winsqlite3.2.1.11.nupkg' 'https://api.nuget.org/v3-flatcontainer/sqlitepclraw.provider.winsqlite3/2.1.11/sqlitepclraw.provider.winsqlite3.2.1.11.nupkg' 31150 '100FF501124785B50A381D8FA6BD23943493D48E112B453AB2761CE892B1464F'
Confirm-StudioFile '.cache/w2/system.memory.4.6.3.nupkg' 'https://api.nuget.org/v3-flatcontainer/system.memory/4.6.3/system.memory.4.6.3.nupkg' 192935 '26078AEB758C9AE985E8BF851F973026061DA6A5EB4837204D0C2D2204C72955'
Confirm-StudioFile 'models/base/silero-vad/silero_vad.onnx' 'https://raw.githubusercontent.com/snakers4/silero-vad/v6.2/src/silero_vad/data/silero_vad.onnx' 2327524 '1A153A22F4509E292A94E67D6F9B85E8DEB25B4988682B7E174C65279D8788E3'
Confirm-StudioFile 'models/base/speaker-id/campplus.onnx' 'https://github.com/k2-fsa/sherpa-onnx/releases/download/speaker-recongition-models/3dspeaker_speech_campplus_sv_zh-cn_16k-common.onnx' 28281139 'E6AF4D4C444F3DAB01D991BB9B7D5AF98EB979E329F6C8880A19D5553561ED25'

Add-Type -AssemblyName System.IO.Compression.FileSystem
$dir = Join-Path $root 'tools/libs/sherpa-onnx/1.12.14'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
function Restore-StudioDll($package, $entry) {
    $zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $root ".cache/w2/$package.1.12.14.nupkg"))
    try {
        $item = $zip.GetEntry($entry)
        $dest = Join-Path $dir $item.Name
        $stream = $item.Open()
        try { $expected = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
        if (!(Test-Path -LiteralPath $dest)) {
            [IO.Compression.ZipFileExtensions]::ExtractToFile($item, $dest)
        }
        if ((Get-FileHash $dest).Hash -ne $expected) { throw "Unexpected binary $dest" }
    } finally { $zip.Dispose() }
}
Restore-StudioDll 'org.k2fsa.sherpa.onnx' 'lib/net8.0/sherpa-onnx.dll'
Restore-StudioDll 'org.k2fsa.sherpa.onnx.runtime.win-x64' 'runtimes/win-x64/native/onnxruntime.dll'
Restore-StudioDll 'org.k2fsa.sherpa.onnx.runtime.win-x64' 'runtimes/win-x64/native/sherpa-onnx-c-api.dll'
Write-Output 'Week 2 files verified.'
