using System.Runtime.InteropServices;

namespace PadMorph.Core;

/// <summary>
/// Sub-millisecond waits without raising the global Windows timer resolution
/// (so it does not cost battery or performance to the rest of the PC).
/// </summary>
internal sealed class HiResTimer : IDisposable
{
    private const uint CREATE_WAITABLE_TIMER_HIGH_RESOLUTION = 0x2;
    private const uint TIMER_ALL_ACCESS = 0x1F0003;
    private readonly IntPtr _h;

    public HiResTimer()
    {
        _h = CreateWaitableTimerExW(IntPtr.Zero, null, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
        if (_h == IntPtr.Zero) // Windows older than 10 1803
            _h = CreateWaitableTimerExW(IntPtr.Zero, null, 0, TIMER_ALL_ACCESS);
    }

    public void Wait(double milliseconds)
    {
        long due = -(long)(milliseconds * 10_000); // relative, 100 ns units
        if (SetWaitableTimer(_h, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
            WaitForSingleObject(_h, 0xFFFFFFFF);
        else
            Thread.Sleep(1);
    }

    public void Dispose() => CloseHandle(_h);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWaitableTimerExW(IntPtr attr, string? name, uint flags, uint access);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetWaitableTimer(IntPtr h, ref long due, int period, IntPtr cb, IntPtr arg, bool resume);
    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr h);
}
