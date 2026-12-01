# Read-only: lists HID interfaces for a VID with usage page / usage / report lengths.
# Opens each device with zero access rights (no reads, no writes).
param([string]$Vid = '0B05')

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
public static class HidEnum {
    [StructLayout(LayoutKind.Sequential)]
    public struct HIDP_CAPS {
        public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices,
            NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices,
            NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
    }
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr tmpl);
    [DllImport("hid.dll")] public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr pd);
    [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr pd);
    [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr pd, ref HIDP_CAPS caps);
    // HIDP_VALUE_CAPS is 72 bytes; ReportID is the byte at offset 2.
    [DllImport("hid.dll")] public static extern int HidP_GetValueCaps(int reportType, byte[] caps, ref ushort len, IntPtr pd);
    [DllImport("hid.dll")] public static extern int HidP_GetButtonCaps(int reportType, byte[] caps, ref ushort len, IntPtr pd);
    static string Ids(IntPtr pd, int type) {
        var ids = new System.Collections.Generic.SortedSet<byte>();
        ushort n = 64; var buf = new byte[72 * 64];
        if (HidP_GetValueCaps(type, buf, ref n, pd) == 0x110000) for (int i = 0; i < n; i++) ids.Add(buf[i * 72 + 2]);
        n = 64; buf = new byte[72 * 64];
        if (HidP_GetButtonCaps(type, buf, ref n, pd) == 0x110000) for (int i = 0; i < n; i++) ids.Add(buf[i * 72 + 2]);
        var parts = new System.Collections.Generic.List<string>();
        foreach (var b in ids) parts.Add("0x" + b.ToString("X2"));
        return string.Join(",", parts);
    }
    public static string Caps(string path) {
        using (var h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) {
            if (h.IsInvalid) return "open failed (" + Marshal.GetLastWin32Error() + ")";
            IntPtr pd; if (!HidD_GetPreparsedData(h, out pd)) return "no preparsed data";
            var c = new HIDP_CAPS(); HidP_GetCaps(pd, ref c);
            string s = string.Format("UP=0x{0:X4} U=0x{1:X4} In={2}[{5}] Out={3}[{6}] Feat={4}[{7}]", c.UsagePage, c.Usage,
                c.InputReportByteLength, c.OutputReportByteLength, c.FeatureReportByteLength, Ids(pd, 0), Ids(pd, 1), Ids(pd, 2));
            HidD_FreePreparsedData(pd);
            return s;
        }
    }
}
'@

$guid = '{4d1e55b2-f16f-11cf-88cb-001111000030}'
Get-PnpDevice -PresentOnly -Class HIDClass, Mouse, Keyboard -ErrorAction SilentlyContinue |
    Where-Object { $_.InstanceId -match "^HID\\VID_$Vid" } |
    Sort-Object InstanceId |
    ForEach-Object {
        $path = '\\?\' + ($_.InstanceId -replace '\\', '#') + '#' + $guid
        $parent = (Get-PnpDeviceProperty -InstanceId $_.InstanceId -KeyName 'DEVPKEY_Device_Parent').Data
        $usbRoot = (Get-PnpDeviceProperty -InstanceId $parent -KeyName 'DEVPKEY_Device_Parent' -ErrorAction SilentlyContinue).Data
        $serial = if ($usbRoot) { ($usbRoot -split '\\')[-1] } else { '?' }
        '{0,-14} {1,-55} {2}' -f $serial, $_.InstanceId, [HidEnum]::Caps($path)
    }
