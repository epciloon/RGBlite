# Removes RGBlite from "C:\Program Files\RGBlite": stops it, removes the \RGBlite\ scheduled tasks,
# the program folder and the Start menu shortcut. Settings in %USERPROFILE%\.rgblite are kept.
# Must be run as Administrator.

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Write-Host "Run this script as Administrator." -ForegroundColor Red; Read-Host "Press Enter to close"; exit 1 }

$dest = Join-Path $env:ProgramFiles 'RGBlite'
Get-Process RGBlite -ErrorAction SilentlyContinue | Stop-Process -Force
cmd /c 'schtasks /End /TN "\RGBlite\OpenRGB Server" >nul 2>&1'
Get-Process OpenRGB -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$dest*" } | Stop-Process -Force
Start-Sleep -Seconds 2

Get-ScheduledTask -TaskPath '\RGBlite\' -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$false
try { $svc = New-Object -ComObject Schedule.Service; $svc.Connect(); $svc.GetFolder('\').DeleteFolder('RGBlite', 0) } catch { }
Remove-Item (Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\RGBlite.lnk') -ErrorAction SilentlyContinue
if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
Write-Host "RGBlite removed. Settings kept in $env:USERPROFILE\.rgblite" -ForegroundColor Green
Read-Host "Press Enter to close"
