# Installs or updates RGBlite in "C:\Program Files\RGBlite" (also used for every update).
#  1. Builds a Release copy as the normal user (publish\RGBlite in the repo).
#  2. Asks for admin once (UAC) and then:
#     - stops the running app and OpenRGB server,
#     - copies the app and the OpenRGB portable copy (tools\OpenRGB) to Program Files,
#     - registers the scheduled tasks \RGBlite\OpenRGB Server (elevated, no trigger, started on demand by the app)
#       and \RGBlite\Autostart (logon, not elevated), removes the old \RGBlight\ tasks,
#     - adds a Start menu shortcut and starts the app.
# Settings stay in %USERPROFILE%\.rgblite (copied once from .rgblight by the app). Remove with tools\uninstall.ps1.
param([switch]$Elevated)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$stage = Join-Path $repo 'publish\RGBlite'
$dest = Join-Path $env:ProgramFiles 'RGBlite'
$openRgbSrc = Join-Path $PSScriptRoot 'OpenRGB\OpenRGB Windows 64-bit'
$logFile = Join-Path $repo 'publish\install.log'

if (-not $Elevated) {
    $dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
    if (-not $dotnet) { $dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe' }
    Write-Host "Building RGBlite (Release)..."
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    & $dotnet publish (Join-Path $repo 'src\RGBlight') -c Release -r win-x64 --self-contained false -o $stage -nologo -v q
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path (Join-Path $stage 'RGBlite.exe'))) { Write-Host "Build failed." -ForegroundColor Red; exit 1 }
    if (-not (Test-Path (Join-Path $openRgbSrc 'OpenRGB.exe'))) { Write-Host "OpenRGB.exe not found: $openRgbSrc" -ForegroundColor Red; exit 1 }

    Write-Host "Installing (administrator permission needed)..."
    try {
        $p = Start-Process powershell.exe -Verb RunAs -Wait -PassThru `
            -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-Elevated'
    } catch { Write-Host "Administrator permission was not given; nothing changed." -ForegroundColor Yellow; exit 2 }
    if (Test-Path $logFile) { Get-Content $logFile | Where-Object { $_ -notmatch '^\*{5,}|^(Windows PowerShell|Start time|End time|Username|RunAs User|Configuration Name|Machine|Host Application|Process ID|PSVersion|PSEdition|PSCompatibleVersions|BuildVersion|CLRVersion|WSManStackVersion|PSRemotingProtocolVersion|SerializationVersion)' } }
    exit $p.ExitCode
}

# ---------------- elevated part ----------------
Start-Transcript -Path $logFile -Force | Out-Null
$code = 0
# Native tools write to stderr; with Stop that would throw in Windows PowerShell 5.1.
function Invoke-Schtasks { $ErrorActionPreference = 'Continue'; schtasks.exe @args 2>&1 | Out-Null; $LASTEXITCODE }
try {
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $isAdmin) { throw "Not running as administrator." }

    # Stop the app (old and new name) and the OpenRGB server so the files can be replaced.
    Get-Process RGBlite, RGBlight -ErrorAction SilentlyContinue | ForEach-Object { Stop-Process -Id $_.Id -Force; Write-Host "Stopped $($_.ProcessName) ($($_.Id))" }
    foreach ($t in '\RGBlite\OpenRGB Server', '\RGBlight\OpenRGB Server') { $null = Invoke-Schtasks /End /TN $t }
    $openRgbDest = Join-Path $dest 'OpenRGB'
    Get-Process OpenRGB -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$openRgbSrc*" -or $_.Path -like "$openRgbDest*" } |
        ForEach-Object { Stop-Process -Id $_.Id -Force; Write-Host "Stopped OpenRGB ($($_.Id))" }
    Start-Sleep -Seconds 2

    # Copy files. /MIR removes files that are no longer part of the build; the OpenRGB folder is mirrored separately.
    robocopy $stage $dest /MIR /XD OpenRGB /R:3 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copying the app failed (robocopy $LASTEXITCODE)." }
    robocopy $openRgbSrc $openRgbDest /MIR /R:3 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copying OpenRGB failed (robocopy $LASTEXITCODE)." }
    Write-Host "Files copied to $dest"

    $exe = Join-Path $dest 'RGBlite.exe'
    $openRgbExe = Join-Path $openRgbDest 'OpenRGB.exe'
    $user = "$env:USERDOMAIN\$env:USERNAME"

    # OpenRGB SDK server, elevated for RAM lighting (PawnIO/SMBus). No trigger: the app starts and ends it.
    $action = New-ScheduledTaskAction -Execute $openRgbExe -Argument '--server --noautoconnect --server-port 6742' -WorkingDirectory $openRgbDest
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Highest
    $settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -Hidden
    Register-ScheduledTask -TaskPath '\RGBlite\' -TaskName 'OpenRGB Server' -Action $action -Principal $principal -Settings $settings `
        -Description 'OpenRGB SDK server for RGBlite (elevated for RAM/SMBus access). Started on demand by RGBlite.' -Force -ErrorAction Stop | Out-Null

    # Logon task (not elevated). The app's "start with Windows" setting decides whether it stays open.
    $action = New-ScheduledTaskAction -Execute $exe -Argument '--autostart' -WorkingDirectory $dest
    $trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
    $trigger.Delay = 'PT5S'
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
    # Priority 5: the task default (7) would run the app at below-normal priority.
    $settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -Priority 5
    Register-ScheduledTask -TaskPath '\RGBlite\' -TaskName 'Autostart' -Action $action -Trigger $trigger -Principal $principal -Settings $settings `
        -Description 'Starts RGBlite at logon (not elevated).' -Force -ErrorAction Stop | Out-Null
    Write-Host "Tasks registered: \RGBlite\OpenRGB Server, \RGBlite\Autostart"

    # Old tasks from before the rename.
    $old = Get-ScheduledTask -TaskPath '\RGBlight\' -ErrorAction SilentlyContinue
    if ($old) {
        $old | Unregister-ScheduledTask -Confirm:$false
        try { $svc = New-Object -ComObject Schedule.Service; $svc.Connect(); $svc.GetFolder('\').DeleteFolder('RGBlight', 0) } catch { }
        Write-Host "Removed old \RGBlight\ tasks"
    }

    # Start menu shortcut (opening it while the app runs just shows its window).
    $lnk = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\RGBlite.lnk'
    $sc = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk)
    $sc.TargetPath = $exe; $sc.WorkingDirectory = $dest; $sc.IconLocation = "$exe,0"; $sc.Description = 'RGBlite'
    $sc.Save()
    Write-Host "Start menu shortcut: RGBlite"

    # Start the app as the normal user through its logon task.
    if ((Invoke-Schtasks /Run /TN '\RGBlite\Autostart') -ne 0) { throw "Starting the app failed." }
    Write-Host "RGBlite started. Installed in $dest" -ForegroundColor Green
}
catch { Write-Host "ERROR: $($_.Exception.Message)" -ForegroundColor Red; $code = 1 }
Stop-Transcript | Out-Null
Start-Sleep -Seconds 3
exit $code
