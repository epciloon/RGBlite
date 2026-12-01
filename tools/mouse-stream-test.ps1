# Streams non-persistent static colors (hue sweep) to the Keris II Origin and measures timing.
# Uses only 0x51 0x28 (set zone, RAM only). Never sends save (0x50 0x03).
param(
    [string]$InstanceId = 'HID\VID_0B05&PID_1ACE&MI_02&COL03\8&28DCEFD&0&0002',
    [int]$Seconds = 8,
    [int]$Fps = 20
)

# Loads the HidIo2 class (defined in hid-query.ps1) without sending anything.
if (-not ('HidIo2' -as [type])) {
    $src = Get-Content (Join-Path $PSScriptRoot 'hid-query.ps1') -Raw
    $cs = [regex]::Match($src, "(?s)@'\r?\n(.*?)\r?\n'@").Groups[1].Value
    Add-Type -TypeDefinition $cs
}

function HsvToRgb([double]$h) {
    $i = [int][Math]::Floor($h * 6) % 6; $f = $h * 6 - [Math]::Floor($h * 6)
    $q = [byte](255 * (1 - $f)); $t = [byte](255 * $f)
    switch ($i) { 0 { 255, $t, 0 } 1 { $q, 255, 0 } 2 { 0, 255, $t } 3 { 0, $q, 255 } 4 { $t, 0, 255 } 5 { 255, 0, $q } }
}

$path = '\\?\' + ($InstanceId -replace '\\', '#') + '#{4d1e55b2-f16f-11cf-88cb-001111000030}'
$dev = New-Object HidIo2 $path
$frames = $Seconds * $Fps; $interval = 1000.0 / $Fps
$times = New-Object System.Collections.Generic.List[double]
$noReply = 0; $sw = [Diagnostics.Stopwatch]::StartNew()
try {
    while ($null -ne $dev.Read(64, 30)) { }
    for ($n = 0; $n -lt $frames; $n++) {
        $rgb = HsvToRgb (($n / [double]$frames) * 2 % 1)    # two full hue cycles
        $buf = New-Object byte[] 64
        $buf[0] = 0x03; $buf[1] = 0x51; $buf[2] = 0x28; $buf[3] = 0x03; $buf[5] = 0x00; $buf[6] = 100
        $buf[7] = $rgb[0]; $buf[8] = $rgb[1]; $buf[9] = $rgb[2]
        $t0 = $sw.Elapsed.TotalMilliseconds
        [void]$dev.Write($buf, 500)
        if ($null -eq $dev.Read(64, 100)) { $noReply++ }
        $times.Add($sw.Elapsed.TotalMilliseconds - $t0)
        $wait = ($n + 1) * $interval - $sw.Elapsed.TotalMilliseconds
        if ($wait -gt 0) { Start-Sleep -Milliseconds ([int]$wait) }
    }
} finally { $dev.Dispose() }
$s = $times | Measure-Object -Average -Maximum -Minimum
"Frames: $frames in {0:N1}s (target {1} fps)" -f ($sw.Elapsed.TotalSeconds), $Fps
"Round-trip ms: avg {0:N1}, min {1:N1}, max {2:N1}; no reply: {3}" -f $s.Average, $s.Minimum, $s.Maximum, $noReply
