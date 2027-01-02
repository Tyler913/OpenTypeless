using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using TypelessCore;

namespace OpenTypeless.Input;

/// <summary>
/// Hears the buttons Logi Options+ took over from a Logitech mouse, which Windows never gets (see
/// <see cref="LogitechButtonSession"/>): on the HID interface of a Logi receiver, of a cabled mouse, or of one over Bluetooth.
/// Shared with Options+, and only asked, never changed. macOS: the same, with Logitech's Bluetooth service instead of the last.
///
/// On only while a mouse button is a shortcut or one is being recorded (<see cref="SetWanted"/>). Everything happens under
/// one lock, on the thread pool; the buttons go to the hotkey monitor's own thread.
/// </summary>
internal sealed partial class LogitechMouse
{
    public static LogitechMouse Shared { get; } = new();

    /// <summary>A button (its <see cref="MouseButtons"/> code) went down or up, in seconds on the <see cref="Environment.TickCount64"/> clock.</summary>
    public Action<int, bool, double>? OnButton;
    /// <summary>The mice heard from, for <c>--mouse-probe</c>.</summary>
    public Action<string>? OnStatus;

    /// <summary>Ticks of a second between looks for a mouse plugged in or connected since.</summary>
    private const int ScanTicks = 3;
    /// <summary>A button just recorded is wanted again in a moment: finding the mice takes a second or two.</summary>
    private const int StopTicks = 5;

    private readonly object _gate = new();
    private readonly Dictionary<string, Channel> _channels = new();
    /// <summary>Logitech interfaces that say nothing of buttons, so they're only looked into once.</summary>
    private readonly HashSet<string> _passedOver = new();
    private Timer? _timer;
    private volatile bool _wanted;
    private int _ticks;
    private int _unwantedTicks;

    private static double Now => Environment.TickCount64 / 1000.0;

    /// <summary>
    /// Any thread, and at once: the hook thread calls it, which mustn't wait for a look at the devices, or the pointer would
    /// stand still meanwhile.
    /// </summary>
    public void SetWanted(bool wanted)
    {
        _wanted = wanted;
        if (!wanted) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            lock (_gate)
            {
                _unwantedTicks = 0;
                if (!_wanted || _timer != null) return;
                _ticks = 0;
                _timer = new Timer(_ => Tick(), null, 0, 1000);
            }
        });
    }

    private void Tick()
    {
        lock (_gate)
        {
            if (_timer == null) return;
            if (_wanted) _unwantedTicks = 0;
            else if (++_unwantedTicks >= StopTicks)
            {
                _timer.Dispose();
                _timer = null;
                foreach (var channel in _channels.Values.ToList()) Close(channel);
                _passedOver.Clear();
                return;
            }
            try
            {
                if (_ticks++ % ScanTicks == 0) Scan();
                var now = Now;
                foreach (var channel in _channels.Values.ToList()) channel.Session?.Tick(now);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
                Say($"look failed: {error.Message}");
            }
        }
    }

    private void Say(string text)
    {
        Services.AppLog.Info("hotkey", "logitech: " + text);
        OnStatus?.Invoke(text);
    }

    private sealed class Channel(string path, string device, FileStream stream, int reportLength)
    {
        public string Path { get; } = path;
        /// <summary>The same for all of a receiver's interfaces (Windows makes one of each kind of report).</summary>
        public string Device { get; } = device;
        public FileStream Stream { get; } = stream;
        public int ReportLength { get; } = reportLength;
        /// <summary>On the interface for long reports, which asks; the one for short ones only listens for it.</summary>
        public LogitechButtonSession? Session { get; set; }
    }

    private void Scan()
    {
        var paths = Hid.Interfaces().Where(path => path.Contains("046d", StringComparison.OrdinalIgnoreCase)).ToHashSet();
        _passedOver.IntersectWith(paths);
        foreach (var gone in _channels.Values.Where(channel => !paths.Contains(channel.Path)).ToList()) Close(gone);
        foreach (var path in paths)
        {
            if (_channels.ContainsKey(path) || _passedOver.Contains(path)) continue;
            if (Open(path) is { } channel) _channels[path] = channel;
            else _passedOver.Add(path);
        }
    }

    private Channel? Open(string path)
    {
        var handle = Hid.Open(path);
        if (handle.IsInvalid)
        {
            // The mouse's and a keyboard's own interfaces belong to Windows.
            handle.Dispose();
            return null;
        }
        // A receiver's and a cabled mouse's reports are on page 0xFF00, one kind an interface; over Bluetooth there are only
        // long ones, on 0xFF43.
        var caps = Hid.Capabilities(handle);
        var isBluetooth = caps is { UsagePage: 0xFF43 };
        var isLong = caps is { InputReportByteLength: 20, OutputReportByteLength: 20 } && (isBluetooth || caps is { UsagePage: 0xFF00, Usage: 2 });
        var isShort = caps is { UsagePage: 0xFF00, Usage: 1, InputReportByteLength: 7 };
        if (!isLong && !isShort)
        {
            handle.Dispose();
            return null;
        }
        var stream = new FileStream(handle, FileAccess.ReadWrite, bufferSize: 0, isAsync: true);
        var channel = new Channel(path, InterfaceNumber().Replace(path, "#$1#"), stream, caps.InputReportByteLength);
        if (isLong)
        {
            var name = isBluetooth ? "Bluetooth mouse" : "receiver or cabled mouse";
            channel.Session = new LogitechButtonSession(isReceiver: !isBluetooth, usesLongReports: true, report => Send(channel, report))
            {
                OnButton = (control, down, time) =>
                {
                    if (MouseButtons.LogitechCode(control) is { } code) OnButton?.Invoke(code, down, time);
                },
                OnReady = (_, count) => Say($"{name} ready, {count} buttons"),
            };
            Say($"{name} found");
        }
        _ = Read(channel);
        channel.Session?.Discover(Now);
        return channel;
    }

    private static bool Send(Channel channel, byte[] report)
    {
        try
        {
            // A device that's gone fails the read too, which closes the channel.
            _ = channel.Stream.WriteAsync(report).AsTask().ContinueWith(task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted);
            return true;
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task Read(Channel channel)
    {
        var buffer = new byte[channel.ReportLength];
        try
        {
            while (true)
            {
                var count = await channel.Stream.ReadAsync(buffer).ConfigureAwait(false);
                if (count == 0) break;
                lock (_gate)
                {
                    var session = channel.Session ?? _channels.Values.FirstOrDefault(other => other.Session != null && other.Device == channel.Device)?.Session;
                    session?.Receive(buffer.AsSpan(0, count), Now);
                }
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or OperationCanceledException or UnauthorizedAccessException)
        {
            // Unplugged, switched off, or closed here.
        }
        lock (_gate)
        {
            if (_channels.GetValueOrDefault(channel.Path) == channel) Close(channel);
        }
    }

    private void Close(Channel channel)
    {
        _channels.Remove(channel.Path);
        channel.Stream.Dispose();
        if (channel.Session is not { } session) return;
        session.Stop(Now);
        Say("gone");
    }

    /// <summary>What tells a device's interfaces apart in their paths: "&amp;col02" and the last "&amp;0001" before the "#".</summary>
    [GeneratedRegex("&col[0-9a-f]+#([^#]*)&[0-9a-f]{4}#", RegexOptions.IgnoreCase)]
    private static partial Regex InterfaceNumber();

    private static class Hid
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Caps
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ_WRITE = 3;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        private const int HIDP_STATUS_SUCCESS = 0x00110000;
        private const int CR_SUCCESS = 0;
        private const int CR_BUFFER_SMALL = 0x1A;

        /// <summary>The paths of every HID interface there is now.</summary>
        public static IEnumerable<string> Interfaces()
        {
            HidD_GetHidGuid(out var guid);
            while (true)
            {
                if (CM_Get_Device_Interface_List_Size(out var length, ref guid, null, 0) != CR_SUCCESS) return [];
                var buffer = new char[length];
                // One more came in between: asked again.
                var result = CM_Get_Device_Interface_List(ref guid, null, buffer, length, 0);
                if (result == CR_BUFFER_SMALL) continue;
                return result == CR_SUCCESS ? new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries) : [];
            }
        }

        public static SafeFileHandle Open(string path) =>
            CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ_WRITE, 0, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, 0);

        public static Caps Capabilities(SafeFileHandle handle)
        {
            if (!HidD_GetPreparsedData(handle, out var data)) return default;
            try { return HidP_GetCaps(data, out var caps) == HIDP_STATUS_SUCCESS ? caps : default; }
            finally { HidD_FreePreparsedData(data); }
        }

        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid guid);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out nint data);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_FreePreparsedData(nint data);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(nint data, out Caps caps);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_Device_Interface_List_SizeW")]
        private static extern int CM_Get_Device_Interface_List_Size(out uint length, ref Guid guid, string? device, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_Device_Interface_ListW")]
        private static extern int CM_Get_Device_Interface_List(ref Guid guid, string? device, [Out] char[] buffer, uint length, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateFileW", SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    }
}
