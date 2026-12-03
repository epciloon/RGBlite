# Streams a moving rainbow to the Scope II 96 over the Omni receiver with the ASUS direct command
# (02 C0 81 count 00, then led R G B; max 14 LEDs per packet) and measures the time per full frame.
# Volatile only: the save command (50 55) is never sent. RGBlight and OpenRGB must be closed.
param([int]$Seconds = 8)

if (Get-Process RGBlight, OpenRGB -ErrorAction SilentlyContinue) { 'RGBlight/OpenRGB is running - nothing sent.'; return }
Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Diagnostics; using System.Runtime.InteropServices; using System.Threading; using Microsoft.Win32.SafeHandles;
public static class KbDirect {
 [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern SafeFileHandle CreateFile(string n, uint a, uint s, IntPtr sa, uint d, uint f, IntPtr t);
 [DllImport("kernel32.dll", SetLastError=true)] static extern bool ReadFile(SafeFileHandle h, IntPtr b, int l, IntPtr r, IntPtr ov);
 [DllImport("kernel32.dll", SetLastError=true)] static extern bool WriteFile(SafeFileHandle h, IntPtr b, int l, IntPtr r, IntPtr ov);
 [DllImport("kernel32.dll", SetLastError=true)] static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr ov, out int n, bool w);
 [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle h, IntPtr ov);
 [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint p);
 static bool Io(SafeFileHandle h, bool write, byte[] buf, int ms) {
  IntPtr mem = Marshal.AllocHGlobal(buf.Length), ov = Marshal.AllocHGlobal(32);
  using (var ev = new ManualResetEvent(false)) { try {
   for (int i=0;i<32;i++) Marshal.WriteByte(ov, i, 0);
   Marshal.WriteIntPtr(ov, 24, ev.SafeWaitHandle.DangerousGetHandle());
   if (write) Marshal.Copy(buf, 0, mem, buf.Length);
   bool ok = write ? WriteFile(h, mem, buf.Length, IntPtr.Zero, ov) : ReadFile(h, mem, buf.Length, IntPtr.Zero, ov);
   if (!ok && Marshal.GetLastWin32Error() != 997) throw new Exception("io " + Marshal.GetLastWin32Error());
   int n; if (!ev.WaitOne(ms)) { CancelIoEx(h, ov); GetOverlappedResult(h, ov, out n, true); return false; }
   if (!GetOverlappedResult(h, ov, out n, false)) return false;
   if (!write) Marshal.Copy(mem, buf, 0, buf.Length);
   return true;
  } finally { Marshal.FreeHGlobal(mem); Marshal.FreeHGlobal(ov); } } }
 static void Hue(double h, out byte r, out byte g, out byte b) { h -= Math.Floor(h); double x=h*6; r=(byte)(255*Math.Max(0,Math.Min(1,Math.Abs(x-3)-1))); g=(byte)(255*Math.Max(0,Math.Min(1,2-Math.Abs(x-2)))); b=(byte)(255*Math.Max(0,Math.Min(1,2-Math.Abs(x-4)))); }
 public static string Run(string path, byte[] ids, int seconds, int paceMs) {
  timeBeginPeriod(1);
  using (var h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero)) {
   if (h.IsInvalid) return "open failed " + Marshal.GetLastWin32Error();
   for (int i=0; i<20 && Io(h, false, new byte[64], 20); i++) {}
   var t = new List<double>(); int lost=0, refused=0, packets=0; var sw = Stopwatch.StartNew();
   while (sw.Elapsed.TotalSeconds < seconds) {
    double t0 = sw.Elapsed.TotalMilliseconds;
    for (int s=0; s<ids.Length; s+=14) {
     int n = Math.Min(14, ids.Length-s); var b = new byte[64]; b[0]=2; b[1]=0xC0; b[2]=0x81; b[3]=(byte)n;
     for (int i=0;i<n;i++) { byte id=ids[s+i], r,g,bl; Hue((id>>3)/19.0 - sw.Elapsed.TotalSeconds*0.25, out r, out g, out bl); b[5+i*4]=id; b[6+i*4]=r; b[7+i*4]=g; b[8+i*4]=bl; }
     packets++; if (!Io(h, true, b, 300)) { lost++; continue; }
     var rx = new byte[64]; if (!Io(h, false, rx, 100)) lost++; else if (rx[1]==0xFF && rx[2]==0xAA) refused++;
    }
    t.Add(sw.Elapsed.TotalMilliseconds - t0);
    while (paceMs>0 && sw.Elapsed.TotalMilliseconds - t0 < paceMs) Thread.Sleep(1);
   }
   t.Sort(); int c=t.Count;
   return string.Format("frames {0} ({1:F1} fps)  per frame ms: median {2:F1}  p95 {3:F1}  max {4:F1}   packets {5}, no reply {6}, refused {7}", c, c/sw.Elapsed.TotalSeconds, t[c/2], t[(int)(c*0.95)], t[c-1], packets, lost, refused);
  } }
}
'@
$ids = [byte[]](0x00,0x08,0x10,0x18,0x20,0x28,0x30,0x38,0x40,0x48,0x50,0x58,0x60,0x68,0x70,0x78,0x80,
    0x01,0x09,0x11,0x19,0x21,0x29,0x31,0x39,0x41,0x49,0x51,0x59,0x61,0x69,0x79,0x81,0x89,0x91,
    0x02,0x0A,0x12,0x1A,0x22,0x2A,0x32,0x3A,0x42,0x4A,0x52,0x5A,0x62,0x7A,0x82,0x8A,0x92,
    0x03,0x0B,0x13,0x1B,0x23,0x2B,0x33,0x3B,0x43,0x4B,0x53,0x5B,0x63,0x6B,0x7B,0x83,0x8B,
    0x04,0x0C,0x14,0x1C,0x24,0x2C,0x34,0x3C,0x44,0x4C,0x54,0x5C,0x64,0x74,0x7C,0x84,0x8C,0x94,
    0x05,0x0D,0x15,0x2D,0x35,0x3D,0x55,0x5D,0x65,0x6D,0x75,0x7D,0x85,0x8D)
$id = (Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -match '^HID\\VID_0B05&PID_1ACE&MI_02&COL02\\8&5314984' }).InstanceId
if (-not $id) { 'Keyboard receiver not found - nothing sent.'; return }
$path = '\\?\' + ($id -replace '\\', '#') + '#{4d1e55b2-f16f-11cf-88cb-001111000030}'
"LEDs: $($ids.Count)"
"unpaced : " + [KbDirect]::Run($path, $ids, $Seconds, 0)
"paced 33: " + [KbDirect]::Run($path, $ids, $Seconds, 33)
