# Temporarily stops ASUS / Gigabyte RGB software so OpenRGB can access the devices.
# Nothing is uninstalled or disabled: a reboot (or start-vendor-rgb.ps1) brings everything back.
# Must be run as Administrator.

$services  = 'ArmouryCrateService','LightingService','ROG Live Service','GameSDK Service','EasyTuneEngineService'
$processes = 'GCC','asus_framework','ArmouryCrate.UserSessionHelper','ArmourySocketServer','ArmourySwAgent','AacAmbientLighting'

foreach ($s in $services) {
    try { Stop-Service -Name $s -Force -ErrorAction Stop; "STOPPED service: $s" }
    catch { "FAILED service: $s -> $($_.Exception.Message)" }
}
foreach ($p in $processes) {
    $procs = Get-Process -Name $p -ErrorAction SilentlyContinue
    if (-not $procs) { "NOT RUNNING: $p"; continue }
    foreach ($pr in $procs) {
        try { Stop-Process -Id $pr.Id -Force -ErrorAction Stop; "KILLED: $p ($($pr.Id))" }
        catch { "FAILED: $p ($($pr.Id)) -> $($_.Exception.Message)" }
    }
}
""
Read-Host "Done. Press Enter to close"
