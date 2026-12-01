# Calibration helper: paints an OpenRGB device's LEDs in blocks of N with distinct colors (SDK protocol v0).
# Usage: argb-blocks.ps1 -Device 2 -ZoneSizes 24,40,8,1 -Zone 1 -Block 8
# All LEDs outside the chosen zone are set to dim white so the zone under test stands out.
param(
    [int]$Device = 2,
    [int[]]$ZoneSizes = @(24, 40, 8, 1),
    [int]$Zone = 1,
    [int]$Block = 8,
    [int]$Port = 6742,
    [int]$FirstColor = 0      # palette index of the first block (0 red, 1 green, 2 blue, 3 white, 4 yellow …)
)

$palette = @(
    @(255, 0, 0), @(0, 255, 0), @(0, 0, 255), @(255, 255, 255), @(255, 200, 0),
    @(255, 0, 255), @(0, 255, 255), @(255, 80, 0)
)

$client = New-Object System.Net.Sockets.TcpClient('127.0.0.1', $Port)
$stream = $client.GetStream()
function Send-Packet([uint32]$dev, [uint32]$id, [byte[]]$payload) {
    if (-not $payload) { $payload = [byte[]]@() }
    $ms = New-Object System.IO.MemoryStream; $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([byte[]][char[]]'ORGB'); $bw.Write($dev); $bw.Write($id); $bw.Write([uint32]$payload.Length); $bw.Write($payload)
    $b = $ms.ToArray(); $stream.Write($b, 0, $b.Length); $stream.Flush()
}

Send-Packet $Device 1100 $null   # SETCUSTOMMODE (direct)
Start-Sleep -Milliseconds 200

$total = ($ZoneSizes | Measure-Object -Sum).Sum
$start = ($ZoneSizes | Select-Object -First $Zone | Measure-Object -Sum).Sum
$ms = New-Object System.IO.MemoryStream; $bw = New-Object System.IO.BinaryWriter($ms)
$bw.Write([uint32](4 + 2 + 4 * $total)); $bw.Write([uint16]$total)
for ($i = 0; $i -lt $total; $i++) {
    if ($i -ge $start -and $i -lt $start + $ZoneSizes[$Zone]) {
        $c = $palette[([Math]::Floor(($i - $start) / $Block) + $FirstColor) % $palette.Count]
    } else { $c = @(20, 20, 20) }
    $bw.Write([byte]$c[0]); $bw.Write([byte]$c[1]); $bw.Write([byte]$c[2]); $bw.Write([byte]0)
}
Send-Packet $Device 1050 $ms.ToArray()   # UPDATELEDS
Start-Sleep -Milliseconds 300
$client.Close()
"Zone $Zone (LEDs $start..$($start + $ZoneSizes[$Zone] - 1)) painted in blocks of $Block"
