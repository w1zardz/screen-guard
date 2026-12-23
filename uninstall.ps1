param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "ScreenGuard")
)

$ErrorActionPreference = "Stop"

$exe = Join-Path $InstallDir "ScreenGuard.exe"
if (Test-Path $exe) {
    try { & $exe --on-now | Out-Null } catch {}
    Start-Sleep -Milliseconds 500
}

Get-Process ScreenGuard -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

Unregister-ScheduledTask -TaskName "ScreenGuard_Tray" -Confirm:$false -ErrorAction SilentlyContinue

$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) "ScreenGuard.lnk"
if (Test-Path $lnk) { Remove-Item $lnk -Force }

if (Test-Path $InstallDir) {
    Remove-Item $InstallDir -Recurse -Force
}

Write-Host "ScreenGuard uninstalled."
