using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RGBlight.Core;

/// <summary>
/// Waits accurate to about a millisecond. Normal Windows waits are rounded to ~16 ms steps, which makes
/// moving light effects judder.
/// </summary>
public sealed class PreciseTimer : WaitHandle
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeWaitHandle CreateWaitableTimerExW(IntPtr attr, IntPtr name, uint flags, uint access);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetWaitableTimer(SafeWaitHandle h, ref long due, int period, IntPtr cb, IntPtr arg, bool resume);

    private readonly WaitHandle[] _both;

    /// <param name="wake">Setting this ends a wait early.</param>
    public PreciseTimer(WaitHandle wake)
    {
        var h = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, 0x2 /* high resolution */, 0x1F0003);
        if (h.IsInvalid) h = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, 0, 0x1F0003);
        SafeWaitHandle = h;
        _both = new[] { this, wake };
    }

    /// <summary>Returns true when the time is up, false when woken early.</summary>
    public bool Wait(double ms)
    {
        if (ms <= 0) return true;
        long due = -(long)(ms * 10_000);
        SetWaitableTimer(SafeWaitHandle, ref due, 0, IntPtr.Zero, IntPtr.Zero, false);
        return WaitAny(_both) == 0;
    }
}
