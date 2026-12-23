using System.Diagnostics;
using OpenTypeless.Native;
using TypelessCore;

namespace OpenTypeless.Input;

/// <summary>
/// Which website the browser in front is on (WO-209), for its settings: asked as a recording starts, only when
/// <see cref="WebSite.Asks"/> says so, and once more before Enter is pressed because of a website's settings. Read through UI Automation, off the UI thread, within <see cref="WebSite.Deadline"/>;
/// nothing waits for it, and where the browser gives nothing (or not in time) the answer is null. The address is brought
/// down to its host where it's read, and nothing here logs either.
/// </summary>
internal static class SiteReader
{
    private static Task? _read;

    /// <summary>
    /// The host of the page in the foreground window; null when it can't be told in time, or while an earlier read is still
    /// out (a browser that hangs never piles them up). UI thread only.
    /// </summary>
    public static async Task<string?> Host()
    {
        var window = Win32.GetForegroundWindow();
        if (window == 0 || _read is { IsCompleted: false }) return null;
        Win32.GetWindowThreadProcessId(window, out var process);
        var clock = Stopwatch.StartNew();
        bool Allowed() => clock.Elapsed.TotalSeconds < WebSite.Deadline;
        var read = Task.Run(() => WebSite.Host(UIAutomation.PageAddress(window, process, Allowed)));
        _read = read;
        var done = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(WebSite.Deadline)));
        return done == read && read.IsCompletedSuccessfully ? read.Result : null;
    }
}
