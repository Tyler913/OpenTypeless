namespace TypelessCore;

/// <summary>
/// A Logitech HID++ 2.0 message as it travels in a HID report: report ID, device index, feature index, function and software
/// ID, then parameters.
/// </summary>
internal sealed class LogitechPacket
{
    public const byte Short = 0x10;
    public const byte Long = 0x11;
    /// <summary>A device connected by itself (cable, Bluetooth), not through a receiver.</summary>
    public const byte Direct = 0xFF;

    public byte Device { get; private init; }
    public byte Feature { get; private init; }
    public byte Function { get; private init; }
    public byte Software { get; private init; }
    public byte[] Parameters { get; private init; } = [];

    public static LogitechPacket? Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) return null;
        var size = bytes[0] switch { Short => 7, Long => 20, _ => 0 };
        // Windows pads the buffer past the message. One cut short is never read.
        if (size == 0 || bytes.Length < size) return null;
        return new LogitechPacket
        {
            Device = bytes[1],
            Feature = bytes[2],
            Function = (byte)(bytes[3] >> 4),
            Software = (byte)(bytes[3] & 0x0F),
            Parameters = bytes[4..size].ToArray(),
        };
    }

    /// <summary>The request an error reply (HID++ 1.0's 0x8F, 2.0's 0xFF) turns down.</summary>
    public (byte Feature, byte Function, byte Software)? Rejected => Feature is 0x8F or 0xFF
        ? ((byte)(Function << 4 | Software), (byte)(Parameters[0] >> 4), (byte)(Parameters[0] & 0x0F))
        : null;

    /// <summary>Long ones carry the same, padded with zeros.</summary>
    public static byte[] Request(byte device, byte feature, byte function, byte software, ReadOnlySpan<byte> parameters, bool isLong)
    {
        var report = new byte[isLong ? 20 : 7];
        report[0] = isLong ? Long : Short;
        report[1] = device;
        report[2] = feature;
        report[3] = (byte)(function << 4 | software & 0x0F);
        parameters[..Math.Min(parameters.Length, report.Length - 4)].CopyTo(report.AsSpan(4));
        return report;
    }
}

/// <summary>
/// Listens to the buttons of Logitech mice that Logi Options+ has taken over ("diverted"): the system never hears of those,
/// and the mouse says them in HID++ reports, which every program listening gets. One session per channel (a receiver, a
/// cable, a Bluetooth connection), however its reports travel.
///
/// It only asks (which feature the buttons are, how many there are, what each is) and never changes the mouse or what Options+
/// made of it. From MasterKey, where it was tried on an MX Master 4 through a Logi Bolt receiver and over Bluetooth, on a Mac.
/// Used on one thread. The same on macOS.
/// </summary>
public sealed class LogitechButtonSession
{
    /// <summary>Whose questions these are: replies carry it back, so Options+'s own aren't taken for ours.</summary>
    internal const byte Software = 0x0E;
    internal const double Timeout = 2;
    internal const double RetryInterval = 2;
    private static readonly byte[] ButtonsFeature = [0x1B, 0x04];
    private const byte ReceiverConnection = 0x41;

    private enum Question { Feature, Count, Control }
    private sealed record Pending(Question Question, int Index, byte Feature, byte Function, double Expires);
    /// <summary>What's known of one device's buttons; it only counts once all were asked for.</summary>
    private sealed class Buttons(byte feature)
    {
        public byte Feature { get; } = feature;
        public int Count { get; set; }
        public HashSet<int> Controls { get; } = new();
    }

    private readonly byte[] _devices;
    private readonly bool _usesLongReports;
    private readonly Func<byte[], bool> _send;
    private readonly Dictionary<byte, Buttons> _known = new();
    private readonly Dictionary<byte, Buttons> _learning = new();
    private readonly Dictionary<byte, Pending> _pending = new();
    private readonly Dictionary<byte, double> _asked = new();
    private readonly Dictionary<byte, int> _timeouts = new();
    private readonly Dictionary<byte, HashSet<int>> _pressed = new();

    /// <summary>A button (by Logitech's control ID) went down or up, at the time given to <see cref="Receive"/>.</summary>
    public Action<int, bool, double>? OnButton;
    /// <summary>A device's buttons are known: how many it has.</summary>
    public Action<byte, int>? OnReady;

    /// <param name="isReceiver">Up to six devices may be behind it, as well as one connected by its cable.</param>
    /// <param name="send">Returns whether the request went out.</param>
    public LogitechButtonSession(bool isReceiver, bool usesLongReports, Func<byte[], bool> send)
    {
        _devices = isReceiver ? [1, 2, 3, 4, 5, 6, LogitechPacket.Direct] : [LogitechPacket.Direct];
        _usesLongReports = usesLongReports;
        _send = send;
    }

    /// <summary>Whether any device's buttons are known.</summary>
    public bool IsReady => _known.Count > 0;

    /// <summary>Asks every device it doesn't know yet for its buttons.</summary>
    public void Discover(double now)
    {
        foreach (var device in _devices)
        {
            if (!_known.ContainsKey(device)) Ask(device, now);
        }
    }

    /// <summary>To be called about once a second: a question that got no answer is given up, and asked twice more.</summary>
    public void Tick(double now)
    {
        foreach (var (device, request) in _pending.Where(pair => pair.Value.Expires <= now).ToList())
        {
            _pending.Remove(device);
            _learning.Remove(device);
            // An empty place at a receiver never answers the first question: it's asked again once something is heard from
            // there. One that answered before, or is the only device, is there, and only missed the question.
            if (request.Question == Question.Feature && _devices.Length > 1 && !_timeouts.ContainsKey(device)) continue;
            var count = _timeouts.GetValueOrDefault(device) + 1;
            _timeouts[device] = count;
            if (count >= 3) continue;
            _asked.Remove(device);
            Ask(device, now);
        }
    }

    /// <summary>The channel is gone: what was held is let go of.</summary>
    public void Stop(double now)
    {
        foreach (var device in _pressed.Keys.Order().ToList()) Update(device, [], now);
        _known.Clear();
        _learning.Clear();
        _pending.Clear();
    }

    public void Receive(ReadOnlySpan<byte> bytes, double now)
    {
        if (LogitechPacket.Parse(bytes) is not { } packet || !_devices.Contains(packet.Device)) return;
        var device = packet.Device;
        if (packet.Rejected is { } rejected)
        {
            if (rejected.Software == Software && _pending.TryGetValue(device, out var turnedDown)
                && turnedDown.Feature == rejected.Feature && turnedDown.Function == rejected.Function)
            {
                _pending.Remove(device);
                _learning.Remove(device);
            }
            return;
        }
        // The receiver says a device came or went (bit 6: it went). One that came may be another mouse in the same place, so
        // it's asked again; what's known counts until then, or the press that woke the mouse up would be lost.
        if (bytes[0] == LogitechPacket.Short && packet.Feature == ReceiverConnection)
        {
            if ((packet.Parameters[0] & 0x40) != 0) Update(device, [], now);
            else Ask(device, now);
            return;
        }
        if (packet.Software == Software)
        {
            if (_pending.TryGetValue(device, out var request) && request.Feature == packet.Feature && request.Function == packet.Function)
            {
                _pending.Remove(device);
                Answered(request, device, packet.Parameters, now);
            }
            return;
        }
        if (!_known.TryGetValue(device, out var buttons))
        {
            // Something it said, so it's there, awake now.
            if (device != LogitechPacket.Direct || _devices.Length == 1) Ask(device, now);
            return;
        }
        // The buttons' own event, not another program's question answered (software ID) or the pointer's moves (function 1).
        if (packet.Feature != buttons.Feature || packet.Function != 0 || packet.Software != 0 || packet.Parameters.Length < 8) return;
        var down = new HashSet<int>();
        for (var at = 0; at < 8; at += 2)
        {
            var control = packet.Parameters[at] << 8 | packet.Parameters[at + 1];
            if (buttons.Controls.Contains(control)) down.Add(control);
        }
        Update(device, down, now);
    }

    private void Update(byte device, HashSet<int> down, double now)
    {
        var before = _pressed.GetValueOrDefault(device) ?? [];
        if (down.Count == 0) _pressed.Remove(device);
        else _pressed[device] = down;
        foreach (var control in before.Except(down).Order().ToList()) OnButton?.Invoke(control, false, now);
        foreach (var control in down.Except(before).Order().ToList()) OnButton?.Invoke(control, true, now);
    }

    private void Ask(byte device, double now)
    {
        if (_pending.ContainsKey(device) || (_asked.TryGetValue(device, out var last) && now - last < RetryInterval)) return;
        _asked[device] = now;
        Request(Question.Feature, 0, device, 0, 0, ButtonsFeature, now);
    }

    private void Request(Question question, int index, byte device, byte feature, byte function, ReadOnlySpan<byte> parameters, double now)
    {
        _pending[device] = new Pending(question, index, feature, function, now + Timeout);
        if (_send(LogitechPacket.Request(device, feature, function, Software, parameters, _usesLongReports))) return;
        _pending.Remove(device);
        _learning.Remove(device);
    }

    private void Answered(Pending request, byte device, byte[] parameters, double now)
    {
        switch (request.Question)
        {
            case Question.Feature:
                // 0: this device (a keyboard, an older mouse) has no such buttons.
                if (parameters[0] == 0) return;
                _learning[device] = new Buttons(parameters[0]);
                Request(Question.Count, 0, device, parameters[0], 0, [], now);
                break;
            case Question.Count:
                if (!_learning.TryGetValue(device, out var counted) || parameters[0] is 0 or > 64) return;
                counted.Count = parameters[0];
                Request(Question.Control, 0, device, counted.Feature, 1, [0], now);
                break;
            default:
                // A short report has three parameters, too few to say what the control is.
                if (!_learning.TryGetValue(device, out var buttons) || parameters.Length < 5) return;
                var control = parameters[0] << 8 | parameters[1];
                // A mouse's own button (bit 0), not a key of a keyboard or one that's only there for software (bit 7).
                if ((parameters[4] & 0x81) == 0x01 && MouseButtons.LogitechCode(control) != null) buttons.Controls.Add(control);
                if (request.Index + 1 < buttons.Count)
                {
                    Request(Question.Control, request.Index + 1, device, buttons.Feature, 1, [(byte)(request.Index + 1)], now);
                    return;
                }
                _learning.Remove(device);
                _timeouts.Remove(device);
                if (buttons.Controls.Count == 0) return;
                _known[device] = buttons;
                OnReady?.Invoke(device, buttons.Controls.Count);
                break;
        }
    }
}
