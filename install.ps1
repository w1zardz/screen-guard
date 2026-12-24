param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "ScreenGuard"),
    [string]$UsbHubMonitorMatch = "",
    [switch]$NoStart
)

$ErrorActionPreference = "Stop"

Stop-ScheduledTask -TaskName "ScreenGuard_Tray" -ErrorAction SilentlyContinue
Get-Process ScreenGuard -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
for ($i = 0; $i -lt 30; $i++) {
    if (-not (Get-Process ScreenGuard -ErrorAction SilentlyContinue)) { break }
    Start-Sleep -Milliseconds 200
}

& (Join-Path $PSScriptRoot "build.ps1") -OutDir $InstallDir
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}
Copy-Item (Join-Path $PSScriptRoot "src\ScreenGuard.cs") (Join-Path $InstallDir "ScreenGuard.cs") -Force

$exe = Join-Path $InstallDir "ScreenGuard.exe"
$cfgPath = Join-Path $InstallDir "config.ini"

if ($UsbHubMonitorMatch -ne "") {
    if (Test-Path $cfgPath) {
        $lines = Get-Content $cfgPath
        $updated = $false
        $out = @()
        foreach ($l in $lines) {
            if ($l -match '^UsbHubMonitorMatch=') {
                $out += "UsbHubMonitorMatch=$UsbHubMonitorMatch"
                $updated = $true
            } else {
                $out += $l
            }
        }
        if (-not $updated) { $out += "UsbHubMonitorMatch=$UsbHubMonitorMatch" }
        Set-Content -Path $cfgPath -Value $out -Encoding UTF8
    } else {
        Set-Content -Path $cfgPath -Value @(
            "TimeoutMinutes=5"
            "SafeUsbHubMode=1"
            "UsbHubMonitorMatch=$UsbHubMonitorMatch"
            "IgnoreFullscreen=0"
            "AutoReOffWhenAgentsWake=1"
            "KeepSystemAwake=1"
            "Paused=0"
        ) -Encoding UTF8
    }
}

# Startup shortcut
$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) "ScreenGuard.lnk"
$ws = New-Object -ComObject WScript.Shell
$sc = $ws.CreateShortcut($lnk)
$sc.TargetPath = $exe
$sc.WorkingDirectory = $InstallDir
$sc.Description = "ScreenGuard - turn off monitors only when user is away"
$sc.Save()

# Scheduled task for clean interactive background launch
$taskName = "ScreenGuard_Tray"
$action = New-ScheduledTaskAction -Execute $exe -WorkingDirectory $InstallDir
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Settings $settings -Force | Out-Null

if (-not $NoStart) {
    Start-ScheduledTask -TaskName $taskName
    Start-Sleep -Seconds 2
    Get-Process ScreenGuard -ErrorAction SilentlyContinue | Select-Object Id,SessionId,ProcessName,StartTime
}

Write-Host "Installed ScreenGuard to $InstallDir"
