<#
.SYNOPSIS
    Registers (or removes) the daily Clipper98 autonomous run in Windows Task Scheduler.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Register-AutonomousTask.ps1
    powershell -ExecutionPolicy Bypass -File .\Register-AutonomousTask.ps1 -Time 06:00
    powershell -ExecutionPolicy Bypass -File .\Register-AutonomousTask.ps1 -DryRun
    powershell -ExecutionPolicy Bypass -File .\Register-AutonomousTask.ps1 -Unregister
#>
[CmdletBinding()]
param(
    [string]$TaskName = "Clipper98-Autonomous",
    [string]$Time = "06:00",
    [switch]$Unregister,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$batFile = Join-Path $repoRoot "run_autonomous.bat"

if ($Unregister) {
    if ($DryRun) {
        Write-Host "[DryRun] Would unregister scheduled task '$TaskName'."
        return
    }
    $existing = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
    if ($existing) {
        Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
        Write-Host "Unregistered scheduled task '$TaskName'."
    } else {
        Write-Host "Scheduled task '$TaskName' does not exist."
    }
    return
}

if (-not (Test-Path -LiteralPath $batFile)) {
    throw "run_autonomous.bat not found next to this script: $batFile"
}

$startTime = [datetime]::ParseExact($Time, "HH:mm", [Globalization.CultureInfo]::InvariantCulture)
$action = New-ScheduledTaskAction -Execute "cmd.exe" -Argument "/c `"$batFile`"" -WorkingDirectory $repoRoot
$trigger = New-ScheduledTaskTrigger -Daily -At $startTime
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Hours 12)

if ($DryRun) {
    Write-Host "[DryRun] Would register scheduled task '$TaskName':"
    Write-Host "  Action : cmd.exe /c `"$batFile`" (working dir $repoRoot)"
    Write-Host "  Trigger: Daily at $($startTime.ToString('HH:mm'))"
    Write-Host "  Settings: StartWhenAvailable, 12h limit"
    return
}

Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Settings $settings `
    -Description "Clipper98 autonomous research -> render -> upload (run_autonomous.bat)" -Force | Out-Null
Write-Host "Registered scheduled task '$TaskName' (daily at $($startTime.ToString('HH:mm')))."
Write-Host "Run manually:  Start-ScheduledTask -TaskName '$TaskName'"
Write-Host "Remove:        powershell -File .\Register-AutonomousTask.ps1 -Unregister"
