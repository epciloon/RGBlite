# Registers the scheduled task "\RGBlight\OpenRGB Server" that runs OpenRGB's SDK server with
# highest privileges (needed for RAM lighting via PawnIO/SMBus). RGBlight starts and ends this task
# on demand, so no UAC prompt appears each time. The task has NO trigger: it never runs on its own.
# Remove with: Unregister-ScheduledTask -TaskPath '\RGBlight\' -TaskName 'OpenRGB Server'
# Must be run as Administrator.

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Write-Host "Run this script as Administrator." -ForegroundColor Red; Read-Host "Press Enter to close"; exit 1 }

$exe = Join-Path $PSScriptRoot 'OpenRGB\OpenRGB Windows 64-bit\OpenRGB.exe'
if (-not (Test-Path $exe)) { Write-Host "OpenRGB.exe not found: $exe" -ForegroundColor Red; Read-Host "Press Enter to close"; exit 1 }

# Stop any OpenRGB instance from this copy (e.g. a manually started elevated test server) so RGBlight can take over.
Get-Process OpenRGB -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | ForEach-Object {
    Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue; Write-Host "Stopped running OpenRGB ($($_.Id))"
}

$user = "$env:USERDOMAIN\$env:USERNAME"
$action = New-ScheduledTaskAction -Execute $exe -Argument '--server --noautoconnect --server-port 6742' -WorkingDirectory (Split-Path $exe)
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -Hidden

Register-ScheduledTask -TaskPath '\RGBlight\' -TaskName 'OpenRGB Server' -Action $action -Principal $principal -Settings $settings `
    -Description 'OpenRGB SDK server for RGBlight (elevated for RAM/SMBus access). Started on demand by RGBlight.' -Force | Out-Null

$t = Get-ScheduledTask -TaskPath '\RGBlight\' -TaskName 'OpenRGB Server' -ErrorAction SilentlyContinue
if ($t) { Write-Host "Task registered: \RGBlight\OpenRGB Server  (user $user, highest privileges, no trigger)" -ForegroundColor Green }
else { Write-Host "Task registration failed." -ForegroundColor Red }
Read-Host "Press Enter to close"
