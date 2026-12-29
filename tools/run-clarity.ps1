# Clarity — Portable Launcher
# Activates the project-local environment and launches Clarity.App (which auto-starts Clarity.AudioHost).

$ErrorActionPreference = "Stop"
$ProjectRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot "env.ps1")

$appExe = Join-Path $ProjectRoot "src\Clarity.App\bin\Release\net10.0-windows\Clarity.App.exe"
if (-not (Test-Path -LiteralPath $appExe)) {
    $appExe = Join-Path $ProjectRoot "src\Clarity.App\bin\Debug\net10.0-windows\Clarity.App.exe"
}

if (-not (Test-Path -LiteralPath $appExe)) {
    Write-Host "Building Clarity solution first..." -ForegroundColor Yellow
    dotnet build (Join-Path $ProjectRoot "src\Clarity.sln") --no-restore
    $appExe = Join-Path $ProjectRoot "src\Clarity.App\bin\Debug\net10.0-windows\Clarity.App.exe"
}

Write-Host "Launching Clarity from $appExe ..." -ForegroundColor Cyan
Start-Process -FilePath $appExe -WorkingDirectory (Split-Path -Parent $appExe)
