# Registers the logon task "\RGBlight\Autostart" that starts RGBlight (NOT elevated) 5 s after this user logs on.
# Also removes the old Run-key entry, which Windows ignored on this machine.
# Remove with: Unregister-ScheduledTask -TaskPath '\RGBlight\' -TaskName 'Autostart'
# Must be run as Administrator.

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Write-Host "Run this script as Administrator." -ForegroundColor Red; Read-Host "Press Enter to close"; exit 1 }

$exe = Join-Path (Split-Path $PSScriptRoot) 'src\RGBlight\bin\Debug\net8.0-windows\RGBlight.exe'
if (-not (Test-Path $exe)) { Write-Host "RGBlight.exe not found: $exe" -ForegroundColor Red; Read-Host "Press Enter to close"; exit 1 }

$user = "$env:USERDOMAIN\$env:USERNAME"
$action = New-ScheduledTaskAction -Execute $exe -Argument '--autostart' -WorkingDirectory (Split-Path $exe)
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
$trigger.Delay = 'PT5S'
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
# Priority 5: the task default (7) would run the app at below-normal priority.
$settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -Priority 5
Register-ScheduledTask -TaskPath '\RGBlight\' -TaskName 'Autostart' -Action $action -Trigger $trigger -Principal $principal -Settings $settings `
    -Description 'Starts RGBlight at logon (not elevated).' -Force | Out-Null

if (Get-ScheduledTask -TaskPath '\RGBlight\' -TaskName 'Autostart' -ErrorAction SilentlyContinue) {
    Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name RGBlight -ErrorAction SilentlyContinue
    Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' -Name RGBlight -ErrorAction SilentlyContinue
    Write-Host "Task registered: \RGBlight\Autostart" -ForegroundColor Green
} else { Write-Host "Task registration failed." -ForegroundColor Red }
Read-Host "Press Enter to close"
