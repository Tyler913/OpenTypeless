using System.Runtime.InteropServices;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// The app's last crash by Windows' own event log, which every user may read: asked for as the diagnostics are copied, never
/// at launch. .NET's reader for it is a package of its own; this is the little of it that's needed.
/// </summary>
internal static class CrashEvents
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    /// <summary>The newest of the last 30 days; null when there is none. A log that can't be read, or takes too long, is said as such.</summary>
    public static Diagnostics.Crash? Last()
    {
        try
        {
            // The click that copies the report waits for it, so not for ever.
            var read = Task.Run(() => Read());
            if (read.Wait(Limit)) return read.Result;
        }
        catch (Exception) { }
        return new Diagnostics.Crash { Exception = "unknown, the event log couldn't be read" };
    }

    private static Diagnostics.Crash? Read()
    {
        const string query = "*[System[Provider[@Name='Application Error'] and (EventID=1000) and TimeCreated[timediff(@SystemTime) <= 2592000000]]"
                             + " and EventData[Data='OpenTypeless.exe']]";
        var results = EvtQuery(0, "Application", query, EvtQueryChannelPath | EvtQueryReverseDirection);
        if (results == 0) throw new System.ComponentModel.Win32Exception();
        try
        {
            var events = new nint[1];
            while (EvtNext(results, 1, events, 1000, 0, out var count) && count == 1)
            {
                try
                {
                    if (Xml(events[0]) is { } xml && CrashEvent.Parse(xml, "OpenTypeless.exe") is { } crash) return crash;
                }
                finally
                {
                    EvtClose(events[0]);
                }
            }
            return null;
        }
        finally
        {
            EvtClose(results);
        }
    }

    private static string? Xml(nint entry)
    {
        EvtRender(0, entry, EvtRenderEventXml, 0, null, out var bytes, out _);
        // An entry is 2 KB or so.
        if (bytes is <= 0 or > 1_000_000) return null;
        var buffer = new char[bytes / 2 + 1];
        if (!EvtRender(0, entry, EvtRenderEventXml, buffer.Length * 2, buffer, out _, out _)) return null;
        return new string(buffer).TrimEnd('\0');
    }

    private const int EvtQueryChannelPath = 0x1;
    private const int EvtQueryReverseDirection = 0x200;
    private const int EvtRenderEventXml = 1;

    [DllImport("wevtapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint EvtQuery(nint session, string path, string query, int flags);

    [DllImport("wevtapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EvtNext(nint results, int size, [Out] nint[] events, int timeout, int flags, out int returned);

    [DllImport("wevtapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EvtRender(nint context, nint fragment, int flags, int bufferBytes, [Out] char[]? buffer, out int usedBytes, out int properties);

    [DllImport("wevtapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EvtClose(nint handle);
}
