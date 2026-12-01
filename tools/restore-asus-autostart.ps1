# Reverts disable-asus-autostart.ps1 using its backup file (latest one by default).
# Must be run as Administrator.
param([string]$BackupFile)

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Write-Host "Run this script as Administrator." -ForegroundColor Red; Read-Host "Press Enter to close"; exit 1 }

if (-not $BackupFile) {
    $BackupFile = Get-ChildItem (Join-Path $PSScriptRoot 'backups') -Filter 'asus-autostart-*.json' -ErrorAction SilentlyContinue |
        Sort-Object Name | Select-Object -Last 1 -ExpandProperty FullName
}
if (-not $BackupFile -or -not (Test-Path $BackupFile)) { Write-Host "No backup file found." -ForegroundColor Red; Read-Host "Press Enter to close"; exit 1 }
Write-Host "Restoring from $BackupFile" -ForegroundColor Cyan
$b = Get-Content $BackupFile -Raw | ConvertFrom-Json

foreach ($s in $b.Services) {
    $mode = switch ($s.StartMode) { 'Auto' { if ($s.DelayedAutoStart) { 'delayed-auto' } else { 'auto' } } 'Manual' { 'demand' } 'Disabled' { 'disabled' } default { 'demand' } }
    & sc.exe config "$($s.Name)" start= $mode | Out-Null
    Write-Host ("SERVICE  {0,-22} -> {1}" -f $s.Name, $mode)
    if ($s.WasRunning) { try { Start-Service -Name $s.Name -ErrorAction Stop; Write-Host "         started" } catch { Write-Host "         start failed: $($_.Exception.Message)" -ForegroundColor Yellow } }
}
foreach ($t in $b.Tasks) {
    if ($t.State -ne 'Disabled') {
        try { Enable-ScheduledTask -TaskPath $t.Path -TaskName $t.Name -ErrorAction Stop | Out-Null; Write-Host "TASK     $($t.Path)$($t.Name) enabled" }
        catch { Write-Host "FAILED   task $($t.Name): $($_.Exception.Message)" -ForegroundColor Yellow }
    }
}
Write-Host ""
Write-Host "Done." -ForegroundColor Green
Read-Host "Press Enter to close"
