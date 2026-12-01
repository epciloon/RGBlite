# Sends ONE output report to a HID collection and prints any input reports received.
# Intended for read-only query commands (e.g. get version). Do not use for save/flash commands.
param(
    [Parameter(Mandatory)] [string]$InstanceId,   # HID\VID_...&COLxx\...
    [Parameter(Mandatory)] [byte[]]$Report,       # first byte = report ID; padded to output length
    [int]$TimeoutMs = 300,
    [int]$MaxReplies = 4,
    [int]$Length = 64                              # output report length incl. report ID (65 for wired 1C0C)
)

if (-not ('HidIo2' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;
public sealed class HidIo2 : IDisposable {
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ReadFile(SafeFileHandle h, byte[] buf, int len, IntPtr read, ref NativeOverlapped ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteFile(SafeFileHandle h, byte[] buf, int len, IntPtr written, ref NativeOverlapped ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetOverlappedResult(SafeFileHandle h, ref NativeOverlapped ov, out int n, bool wait);
    [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle h, IntPtr ov);

    SafeFileHandle h;
    public HidIo2(string path) {
        h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        if (h.IsInvalid) throw new Exception("CreateFile failed: " + Marshal.GetLastWin32Error());
    }
    bool Io(bool write, byte[] buf, int timeoutMs, out int n) {
        n = 0;
        using (var ev = new ManualResetEvent(false)) {
            var ov = new NativeOverlapped(); ov.EventHandle = ev.SafeWaitHandle.DangerousGetHandle();
            bool ok = write ? WriteFile(h, buf, buf.Length, IntPtr.Zero, ref ov) : ReadFile(h, buf, buf.Length, IntPtr.Zero, ref ov);
            if (!ok && Marshal.GetLastWin32Error() != 997) throw new Exception((write ? "WriteFile" : "ReadFile") + " failed: " + Marshal.GetLastWin32Error());
            if (!ev.WaitOne(timeoutMs)) { CancelIoEx(h, IntPtr.Zero); GetOverlappedResult(h, ref ov, out n, true); n = 0; return false; }
            return GetOverlappedResult(h, ref ov, out n, false);
        }
    }
    public bool Write(byte[] buf, int timeoutMs) { int n; return Io(true, buf, timeoutMs, out n); }
    public byte[] Read(int len, int timeoutMs) { var b = new byte[len]; int n; return Io(false, b, timeoutMs, out n) && n > 0 ? b : null; }
    public void Dispose() { h.Dispose(); }
}
'@
}

$guid = '{4d1e55b2-f16f-11cf-88cb-001111000030}'
$path = '\\?\' + ($InstanceId -replace '\\', '#') + '#' + $guid
$len = $Length
$dev = New-Object HidIo2 $path
try {
    $drained = 0
    while ($drained -lt 20 -and $null -ne $dev.Read($len, 30)) { $drained++ }
    if ($drained) { "(drained $drained pending input reports)" }
    $buf = New-Object byte[] $len
    [Array]::Copy($Report, $buf, [Math]::Min($Report.Length, $len))
    "TX: " + (($buf[0..15] | ForEach-Object { $_.ToString('X2') }) -join ' ') + ' ...'
    if (-not $dev.Write($buf, 1000)) { "TX: write timed out"; return }
    for ($i = 0; $i -lt $MaxReplies; $i++) {
        $r = $dev.Read($len, $TimeoutMs)
        if ($null -eq $r) { if ($i -eq 0) { "RX: (no reply)" }; break }
        "RX: " + (($r[0..31] | ForEach-Object { $_.ToString('X2') }) -join ' ')
    }
} finally { $dev.Dispose() }
