# Measures how fast the OpenRGB server can push frames to one device.
# Sends N UpdateLEDs packets back-to-back, then a request/response (controller count); the server handles
# a client's packets in order, so the reply time ≈ time spent applying the N frames to the hardware.
param([int]$Device = 3, [int]$Leds = 102, [int]$Frames = 30, [int]$Port = 6742)

$client = New-Object System.Net.Sockets.TcpClient('127.0.0.1', $Port)
$stream = $client.GetStream()
function Send-Packet([uint32]$dev, [uint32]$id, [byte[]]$payload) {
    if (-not $payload) { $payload = [byte[]]@() }
    $ms = New-Object System.IO.MemoryStream; $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([byte[]][char[]]'ORGB'); $bw.Write($dev); $bw.Write($id); $bw.Write([uint32]$payload.Length); $bw.Write($payload)
    $b = $ms.ToArray(); $stream.Write($b, 0, $b.Length)
}
function Read-Exact([int]$n) { $buf = New-Object byte[] $n; $o = 0; while ($o -lt $n) { $r = $stream.Read($buf, $o, $n - $o); if ($r -le 0) { throw 'closed' }; $o += $r }; ,$buf }

Send-Packet $Device 1100 $null   # direct mode
$sw = [Diagnostics.Stopwatch]::StartNew()
for ($f = 0; $f -lt $Frames; $f++) {
    $ms = New-Object System.IO.MemoryStream; $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([uint32](6 + 4 * $Leds)); $bw.Write([uint16]$Leds)
    $hue = $f / $Frames
    for ($i = 0; $i -lt $Leds; $i++) { $bw.Write([byte](128 + 127 * [Math]::Sin(6.28 * ($hue + $i / $Leds)))); $bw.Write([byte]0); $bw.Write([byte](128 - 127 * [Math]::Sin(6.28 * ($hue + $i / $Leds)))); $bw.Write([byte]0) }
    Send-Packet $Device 1050 $ms.ToArray()
}
$sent = $sw.Elapsed.TotalMilliseconds
Send-Packet 0 0 $null
$h = Read-Exact 16; $size = [BitConverter]::ToUInt32($h, 12); [void](Read-Exact $size)
$total = $sw.Elapsed.TotalMilliseconds
$client.Close()
"Device $Device, $Leds LEDs, $Frames frames: queued in {0:N0} ms, applied in {1:N0} ms -> {2:N1} ms/frame (max ~{3:N0} fps)" -f $sent, $total, ($total / $Frames), (1000 * $Frames / $total)
