# Clarity — Session-Local Environment Isolation Script
# Dot-source this before running dotnet or Python commands:
#   . "D:\Antigravity\Voice Project\tools\env.ps1"
#
# Keeps all SDK paths, NuGet caches, model caches, and temp files strictly
# inside D:\Antigravity\Voice Project without modifying system-wide variables.

$ErrorActionPreference = "Stop"

$ProjectRoot = Split-Path -Parent $PSScriptRoot
$ToolsDir    = Join-Path $ProjectRoot "tools"
$DotnetDir   = Join-Path $ToolsDir "dotnet"
$CacheDir    = Join-Path $ProjectRoot ".cache"
$TmpDir      = Join-Path $ProjectRoot ".tmp"

$dirs = @(
    $DotnetDir,
    (Join-Path $CacheDir "dotnet"),
    (Join-Path $CacheDir "nuget\packages"),
    (Join-Path $CacheDir "nuget\http-cache"),
    (Join-Path $CacheDir "nuget\plugins-cache"),
    (Join-Path $CacheDir "uv"),
    (Join-Path $CacheDir "hf"),
    (Join-Path $CacheDir "xdg"),
    $TmpDir
)

foreach ($d in $dirs) {
    if (-not (Test-Path -LiteralPath $d)) {
        New-Item -ItemType Directory -Path $d -Force | Out-Null
    }
}

$env:CLARITY_ROOT              = $ProjectRoot
$env:DOTNET_ROOT               = $DotnetDir
$env:DOTNET_CLI_HOME           = Join-Path $CacheDir "dotnet"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
$env:DOTNET_NOLOGO             = "1"
$env:DOTNET_MULTILEVEL_LOOKUP  = "0"

$env:NUGET_PACKAGES            = Join-Path $CacheDir "nuget\packages"
$env:NUGET_HTTP_CACHE_PATH     = Join-Path $CacheDir "nuget\http-cache"
$env:NUGET_PLUGINS_CACHE_PATH  = Join-Path $CacheDir "nuget\plugins-cache"
$env:NUGET_SCRATCH             = Join-Path $TmpDir "nuget-scratch"

$env:UV_CACHE_DIR              = Join-Path $CacheDir "uv"
$env:UV_PYTHON_INSTALL_DIR     = Join-Path $ToolsDir "python"
$env:UV_TOOL_DIR               = Join-Path $ToolsDir "uv-tools"
$env:UV_PYTHON_PREFERENCE      = "only-managed"

$env:HF_HOME                   = Join-Path $CacheDir "hf"
$env:XDG_CACHE_HOME            = Join-Path $CacheDir "xdg"

$env:TEMP                      = $TmpDir
$env:TMP                       = $TmpDir

if ($env:PATH -notlike "$DotnetDir;*") {
    $env:PATH = "$DotnetDir;$env:PATH"
}

Write-Host "Clarity isolated environment active -> $ProjectRoot" -ForegroundColor Green
