using System.Runtime.InteropServices;

namespace OpenTypeless.Services;

/// <summary>
/// The CPU time (user and kernel) of the thread that asks, for the measurements: the UI thread's, which draws the capsule,
/// and the capture thread's, which <see cref="Audio.AudioRecorder"/> keeps as it ends (<see cref="LastCapture"/>).
/// </summary>
internal static class ThreadCpu
{
    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentThread();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetThreadTimes(nint thread, out long creation, out long exit, out long kernel, out long user);

    /// <summary>The calling thread's CPU time so far; zero when Windows doesn't say.</summary>
    public static TimeSpan Current() =>
        GetThreadTimes(GetCurrentThread(), out _, out _, out var kernel, out var user) ? TimeSpan.FromTicks(kernel + user) : TimeSpan.Zero;

    private static long _lastCapture;

    /// <summary>What the last capture thread to end used, all of its life.</summary>
    public static TimeSpan LastCapture => TimeSpan.FromTicks(Interlocked.Read(ref _lastCapture));

    /// <summary>Called by a capture thread as it ends.</summary>
    public static void CaptureEnded() => Interlocked.Exchange(ref _lastCapture, Current().Ticks);
}
