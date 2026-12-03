# Measures how long one full LampArray frame takes on the keyboard, using only the standard HID
# LampMultiUpdate report (volatile colors; nothing is saved). RGBlight and OpenRGB must be closed.
param([string]$Match = '^HID\\VID_0B05&PID_1ACE&MI_04', [int]$Frames = 60)

Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Diagnostics; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
public static class LampSpeed {
 [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern SafeFileHandle CreateFile(string n, uint a, uint s, IntPtr sa, uint d, uint f, IntPtr t);
 [DllImport("hid.dll", SetLastError=true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int l);
 [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr pd);
 [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr pd);
 [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int type, byte[] caps, ref ushort n, IntPtr pd);
 [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint p);
 public static SafeFileHandle Open(string p) { var h = CreateFile(p, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h.IsInvalid) throw new Exception("open " + Marshal.GetLastWin32Error()); return h; }
 // report id -> collection usage (0x50 = LampMultiUpdateReport)
 public static Dictionary<byte,int> Reports(SafeFileHandle h) { var r = new Dictionary<byte,int>(); IntPtr pd; HidD_GetPreparsedData(h, out pd); ushort n = 64; var c = new byte[72*64]; HidP_GetValueCaps(2, c, ref n, pd); for (int i=0;i<n;i++) r[c[i*72+2]] = BitConverter.ToUInt16(c, i*72+8); HidD_FreePreparsedData(pd); return r; }
 static void Hue(double h, out byte r, out byte g, out byte b) { h -= Math.Floor(h); double x = h*6; r=(byte)(255*Math.Max(0,Math.Min(1,Math.Abs(x-3)-1))); g=(byte)(255*Math.Max(0,Math.Min(1,2-Math.Abs(x-2)))); b=(byte)(255*Math.Max(0,Math.Min(1,2-Math.Abs(x-4)))); }
 public static double[] Run(SafeFileHandle h, byte id, int lamps, int frames, int paceMs) {
  timeBeginPeriod(1); var res = new double[frames]; var sw = Stopwatch.StartNew();
  for (int f=0; f<frames; f++) {
   double t0 = sw.Elapsed.TotalMilliseconds;
   for (int s=0; s<lamps; s+=8) { var b = new byte[51]; int n = Math.Min(8, lamps-s); b[0]=id; b[1]=(byte)n; b[2]=(byte)(s+8>=lamps?1:0);
    for (int i=0;i<n;i++) { b[3+i*2]=(byte)(s+i); byte r,g,bl; Hue((s+i)/102.0 - f/60.0, out r, out g, out bl); b[19+i*4]=r; b[20+i*4]=g; b[21+i*4]=bl; b[22+i*4]=255; }
    if (!HidD_SetFeature(h, b, 51)) throw new Exception("set " + Marshal.GetLastWin32Error()); }
   res[f] = sw.Elapsed.TotalMilliseconds - t0;
   while (paceMs > 0 && sw.Elapsed.TotalMilliseconds - t0 < paceMs) System.Threading.Thread.Sleep(1);
  } return res; }
}
'@
$id = (Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -match $Match } | Select-Object -First 1).InstanceId
$h = [LampSpeed]::Open('\\?\' + ($id -replace '\\', '#') + '#{4d1e55b2-f16f-11cf-88cb-001111000030}')
$rep = [LampSpeed]::Reports($h)
"Reports: " + (($rep.Keys | Sort-Object | ForEach-Object { '{0}=0x{1:X2}' -f $_, $rep[$_] }) -join '  ')
$multi = $rep.Keys | Where-Object { $rep[$_] -eq 0x50 } | Select-Object -First 1
if (-not $multi) { 'LampMultiUpdate report not found - nothing sent'; $h.Close(); return }
foreach ($pace in 0, 33, 50) {
    $t = [LampSpeed]::Run($h, $multi, 102, $Frames, $pace)
    $s = $t | Sort-Object
    "pace {0,2} ms: per frame median {1:N1}  min {2:N1}  p95 {3:N1}  max {4:N1} ms" -f $pace, $s[[int]($s.Count / 2)], $s[0], $s[[int]($s.Count * 0.95) - 1], $s[-1]
}
$h.Close()
