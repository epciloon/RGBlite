# Stops ASUS Armoury Crate / Aura components from starting with Windows.
# - Services: start type -> Manual (NOT uninstalled, NOT disabled). Running ones are stopped.
# - Scheduled tasks: disabled (re-enable with restore-asus-autostart.ps1).
# A backup of the original settings is written first; restore-asus-autostart.ps1 reverts everything.
# Gigabyte (GCC / EasyTuneEngineService, fan control) is intentionally NOT touched.
# Must be run as Administrator.

$ErrorActionPreference = 'Continue'
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Write-Host "Run this script as Administrator." -ForegroundColor Red; Read-Host "Press Enter to close"; exit 1 }

$services = @(
    'ArmouryCrateService', 'LightingService', 'ROG Live Service', 'GameSDK Service',
    'AsusROGLSLService', 'SONiXDDRService', 'asComSvc', 'AsusCertService'
)
$tasks = @(
    @{ Path = '\ASUS\'; Name = 'ArmourySocketServer' },
    @{ Path = '\ASUS\'; Name = 'AcPowerNotification' },
    @{ Path = '\ASUS\'; Name = 'P508PowerAgent_sdk' }
)

# ---- backup ---------------------------------------------------------------------------------
$backupDir = Join-Path $PSScriptRoot 'backups'
New-Item -ItemType Directory -Force $backupDir | Out-Null
$backupFile = Join-Path $backupDir ("asus-autostart-{0:yyyyMMdd-HHmmss}.json" -f (Get-Date))

$backup = [ordered]@{ Created = (Get-Date).ToString('s'); Services = @(); Tasks = @() }
foreach ($s in $services) {
    $svc = Get-CimInstance Win32_Service -Filter "Name='$s'" -ErrorAction SilentlyContinue
    if (-not $svc) { continue }
    $delayed = (Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Services\$s" -Name DelayedAutostart -ErrorAction SilentlyContinue).DelayedAutostart
    $backup.Services += [ordered]@{ Name = $s; StartMode = $svc.StartMode; DelayedAutoStart = [bool]$delayed; WasRunning = ($svc.State -eq 'Running') }
}
foreach ($t in $tasks) {
    $task = Get-ScheduledTask -TaskPath $t.Path -TaskName $t.Name -ErrorAction SilentlyContinue
    if ($task) { $backup.Tasks += [ordered]@{ Path = $t.Path; Name = $t.Name; State = $task.State.ToString() } }
}
$backup | ConvertTo-Json -Depth 4 | Set-Content -Path $backupFile -Encoding utf8
Write-Host "Backup saved: $backupFile" -ForegroundColor Cyan
Write-Host ""

# ---- apply ----------------------------------------------------------------------------------
foreach ($s in $backup.Services) {
    try {
        Set-Service -Name $s.Name -StartupType Manual -ErrorAction Stop
        Write-Host ("SERVICE  {0,-22} {1} -> Manual" -f $s.Name, $s.StartMode)
        if ($s.WasRunning) {
            Stop-Service -Name $s.Name -Force -ErrorAction Stop
            Write-Host ("         {0,-22} stopped" -f $s.Name)
        }
    } catch { Write-Host ("FAILED   {0}: {1}" -f $s.Name, $_.Exception.Message) -ForegroundColor Yellow }
}
foreach ($t in $backup.Tasks) {
    try {
        Stop-ScheduledTask -TaskPath $t.Path -TaskName $t.Name -ErrorAction SilentlyContinue
        Disable-ScheduledTask -TaskPath $t.Path -TaskName $t.Name -ErrorAction Stop | Out-Null
        Write-Host ("TASK     {0}{1} disabled" -f $t.Path, $t.Name)
    } catch { Write-Host ("FAILED   task {0}: {1}" -f $t.Name, $_.Exception.Message) -ForegroundColor Yellow }
}
# Leftover ASUS user-session helpers started by the services
Get-Process -Name 'asus_framework', 'ArmouryCrate.UserSessionHelper', 'ArmourySocketServer', 'ArmourySwAgent', 'AacAmbientLighting', 'AcPowerNotification' -ErrorAction SilentlyContinue |
    ForEach-Object { try { Stop-Process -Id $_.Id -Force -ErrorAction Stop; Write-Host "KILLED   $($_.ProcessName) ($($_.Id))" } catch {} }

Write-Host ""
Write-Host "Done. To undo: run restore-asus-autostart.ps1 as Administrator." -ForegroundColor Green
Read-Host "Press Enter to close"
