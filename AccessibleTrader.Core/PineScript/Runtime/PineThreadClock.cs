using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AccessibleTrader.Core.PineScript.Runtime;

/// <summary>
/// The processor time the calling thread has used. A script's time limits count this rather than the
/// clock on the wall, so a script gets the same answer on a busy computer as on a quiet one: time the
/// thread spends waiting for a core, or paused while another thread collects, is not the script's.
/// Linux and macOS read <c>CLOCK_THREAD_CPUTIME_ID</c>, Windows <c>GetThreadTimes</c>; anywhere else, or
/// when the call fails, the wall clock (<see cref="Stopwatch"/>), which is what the limits counted before.
/// A run never awaits, so it stays on one thread from start to end.
/// </summary>
internal static class PineThreadClock
{
    private const int LinuxThreadCpuClock = 3;
    private const int MacThreadCpuClock = 16;

    private enum Source { Wall, Posix, Windows }

    private static readonly Source Kind = Probe();

    /// <summary>True when <see cref="Now"/> reads the thread's processor time, false on the wall-clock fallback.</summary>
    public static bool CountsProcessorTime => Kind != Source.Wall;

    public static TimeSpan Now() => Kind switch
    {
        Source.Posix => Posix(),
        Source.Windows => Windows(),
        _ => Stopwatch.GetElapsedTime(0),
    };

    private static Source Probe()
    {
        try
        {
            if (!Environment.Is64BitProcess) return Source.Wall;
            if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            {
                Posix();
                return Source.Posix;
            }
            if (OperatingSystem.IsWindows())
            {
                Windows();
                return Source.Windows;
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
        }
        return Source.Wall;
    }

    private static TimeSpan Posix()
    {
        int clock = OperatingSystem.IsMacOS() ? MacThreadCpuClock : LinuxThreadCpuClock;
        if (clock_gettime(clock, out var ts) != 0) throw new InvalidOperationException("clock_gettime failed");
        return TimeSpan.FromTicks(ts.Seconds * TimeSpan.TicksPerSecond + ts.Nanoseconds / 100);
    }

    private static TimeSpan Windows()
    {
        if (!GetThreadTimes(GetCurrentThread(), out _, out _, out long kernel, out long user))
            throw new InvalidOperationException("GetThreadTimes failed");
        // FILETIME counts 100-nanosecond units, a TimeSpan tick.
        return TimeSpan.FromTicks(kernel + user);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TimeSpec
    {
        public long Seconds;
        public long Nanoseconds;
    }

    [DllImport("libc", EntryPoint = "clock_gettime")]
    private static extern int clock_gettime(int clockId, out TimeSpec time);

    [DllImport("kernel32")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetThreadTimes(IntPtr thread, out long creation, out long exit, out long kernel, out long user);
}
