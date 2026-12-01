# Restarts the ASUS / Gigabyte RGB services stopped by stop-vendor-rgb.ps1.
# (Rebooting does the same.) Must be run as Administrator.

$services = 'ArmouryCrateService','LightingService','ROG Live Service','GameSDK Service','EasyTuneEngineService'
foreach ($s in $services) {
    try { Start-Service -Name $s -ErrorAction Stop; "STARTED service: $s" }
    catch { "FAILED service: $s -> $($_.Exception.Message)" }
}
""
Read-Host "Done. Press Enter to close"
