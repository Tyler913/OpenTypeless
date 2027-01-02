using System.Runtime.InteropServices;
using Microsoft.Win32;
using OpenTypeless.Native;
using OpenTypeless.Session;

namespace OpenTypeless.UI;

/// <summary>
/// The notification-area icon: the Windows counterpart of the macOS menu-bar status item.
/// A hidden top-level window receives its clicks (and doubles as the clipboard owner, rendering pasted text on
/// request); it is top-level rather
/// than message-only so it also hears "TaskbarCreated" when Explorer restarts, and re-adds the icon, and the
/// broadcast that the PC is going to sleep.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    /// <summary>Clicked (or Enter / Space on the focused icon) with the icon's screen rectangle, for anchoring the popover.</summary>
    public event Action<Win32.RECT>? Clicked;
    /// <summary>
    /// The secondary click, Shift+F10 or the Menu key on the focused icon, with the screen point (physical pixels) to
    /// show the command menu at (see <see cref="TrayMenu"/>).
    /// </summary>
    public event Action<Win32.POINT>? ContextMenuRequested;
    /// <summary>The PC is going to sleep (for <see cref="Services.StallWatch"/>, which pauses).</summary>
    public event Action? Suspending;
    /// <summary>The PC woke from sleep (for <see cref="Services.StallWatch"/>, which resumes).</summary>
    public event Action? Resumed;
    /// <summary>The screen was locked, the session disconnected, or the PC is going to sleep (which of them, for the log).</summary>
    public event Action<string>? Locked;
    /// <summary>This session was unlocked again, or connected again or woke from sleep without being locked.</summary>
    public event Action? Unlocked;
    /// <summary>Whether someone is at this session (Windows locks it as it sleeps when sign-in is required).</summary>
    private readonly TypelessCore.SessionAway _away = new();

    public nint Hwnd { get; }

    private const uint CallbackMessage = Win32.WM_APP + 1;
    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint WM_DPICHANGED = 0x02E0;
    private const uint WM_DISPLAYCHANGE = 0x007E;

    private readonly uint _taskbarCreated = Win32.RegisterWindowMessage("TaskbarCreated");
    private readonly Win32.WNDPROC _wndProc; // kept alive for the window's lifetime
    private TypelessCore.SessionPhase _state = TypelessCore.SessionPhase.Idle;
    private nint _icon;
    private bool _added;

    /// <summary>The timer on <see cref="Hwnd"/> that adds the icon again, and how often it still will.</summary>
    private const nuint AddTimer = 1;
    private const uint AddIntervalMs = 3000;
    private const int AddAttempts = 100;
    private int _addAttemptsLeft;

    public TrayIcon()
    {
        _wndProc = WndProc;
        var instance = Win32.GetModuleHandle(null);
        var windowClass = new Win32.WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<Win32.WNDCLASSEX>(),
            lpfnWndProc = _wndProc,
            hInstance = instance,
            lpszClassName = "OpenTypelessTrayWindow",
        };
        var atom = Win32.RegisterClassEx(ref windowClass);
        var registerError = Marshal.GetLastWin32Error();
        Hwnd = Win32.CreateWindowEx(Win32.WS_EX_TOOLWINDOW, "OpenTypelessTrayWindow", "OpenTypeless", unchecked((long)0x80000000) /* WS_POPUP */,
                                    0, 0, 0, 0, 0, 0, instance, 0);
        Services.AppLog.Debug("tray", $"class atom {atom} (error {registerError}), window {Hwnd} (error {Marshal.GetLastWin32Error()})");
        // Lock and unlock of this session (WM_WTSSESSION_CHANGE); sleep arrives as WM_POWERBROADCAST to every top-level window.
        if (!Win32.WTSRegisterSessionNotification(Hwnd, Win32.NOTIFY_FOR_THIS_SESSION))
        {
            Services.AppLog.Debug("tray", $"can't hear the screen lock (error {Marshal.GetLastWin32Error()})");
        }
        Add();
    }

    public void SetState(TypelessCore.SessionPhase state)
    {
        _state = state;
        Refresh();
    }

    /// <summary>Screen rectangle of the icon (physical pixels), or null if the shell can't tell.</summary>
    public Win32.RECT? IconRect()
    {
        var id = new Win32.NOTIFYICONIDENTIFIER { cbSize = Marshal.SizeOf<Win32.NOTIFYICONIDENTIFIER>(), hWnd = Hwnd, uID = 1 };
        return Win32.Shell_NotifyIconGetRect(ref id, out var rect) == 0 ? rect : null;
    }

    /// <summary>
    /// Adds the icon. Explorer, busy at sign-in, may be too slow to answer, which fails as if it had said no: then it's tried
    /// again every three seconds, for five minutes. After that "TaskbarCreated" brings it, or the next change of state.
    /// </summary>
    private void Add()
    {
        if (TryAdd()) StopAdding(); else AddSoon();
    }

    private bool TryAdd()
    {
        // An icon a slow Explorer did add after all can't be added twice, only changed.
        _added = Update(Win32.NIM_ADD) || Update(Win32.NIM_MODIFY);
        if (!_added) return false;
        var data = Data();
        data.uVersion = Win32.NOTIFYICON_VERSION_4;
        Win32.Shell_NotifyIcon(Win32.NIM_SETVERSION, ref data);
        return true;
    }

    /// <summary>The icon as it is now; one Explorer no longer knows is added again.</summary>
    private void Refresh()
    {
        if (!_added || !Update(Win32.NIM_MODIFY)) AddSoon();
    }

    private void AddSoon()
    {
        if (_addAttemptsLeft > 0) return; // already trying
        Services.AppLog.Info("tray", "icon not there, trying again");
        _addAttemptsLeft = AddAttempts;
        Win32.SetTimer(Hwnd, AddTimer, AddIntervalMs, 0);
    }

    private void StopAdding()
    {
        _addAttemptsLeft = 0;
        Win32.KillTimer(Hwnd, AddTimer);
    }

    private void AddAgain()
    {
        _addAttemptsLeft--;
        // Not asked while there's no taskbar or it doesn't answer: the UI thread would wait for it, seconds each time.
        var taskbar = Win32.FindWindow("Shell_TrayWnd", null);
        var added = taskbar != 0 && !Win32.IsHungAppWindow(taskbar) && TryAdd();
        if (added) Services.AppLog.Info("tray", "icon added");
        if (added || _addAttemptsLeft <= 0) StopAdding();
    }

    private bool Update(uint message)
    {
        var old = _icon;
        _icon = TrayGlyphs.Render(_state, IconSize(), TaskbarIsLight());
        var data = Data();
        var ok = Win32.Shell_NotifyIcon(message, ref data);
        if (old != 0) Win32.DestroyIcon(old);
        return ok;
    }

    private Win32.NOTIFYICONDATA Data() => new()
    {
        cbSize = Marshal.SizeOf<Win32.NOTIFYICONDATA>(),
        hWnd = Hwnd,
        uID = 1,
        uFlags = Win32.NIF_MESSAGE | Win32.NIF_ICON | Win32.NIF_TIP | Win32.NIF_SHOWTIP,
        uCallbackMessage = CallbackMessage,
        hIcon = _icon,
        szTip = "OpenTypeless",
        szInfo = "",
        szInfoTitle = "",
    };

    private static int IconSize()
    {
        var monitor = Win32.MonitorFromPoint(new Win32.POINT(), Win32.MONITOR_DEFAULTTONEAREST);
        var dpi = Win32.GetDpiForMonitor(monitor, 0, out var x, out _) == 0 ? x : 96u;
        return Win32.GetSystemMetricsForDpi(Win32.SM_CXSMICON, dpi);
    }

    private static bool TaskbarIsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int value && value != 0;
    }

    private nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == CallbackMessage)
        {
            // NOTIFYICON_VERSION_4: the event is in the low word of lParam.
            var e = (uint)(lParam & 0xFFFF);
            if (e is Win32.NIN_SELECT or Win32.NIN_KEYSELECT)
            {
                var rect = IconRect() ?? CursorRect();
                Clicked?.Invoke(rect);
            }
            else if (e == Win32.WM_CONTEXTMENU)
            {
                // NOTIFYICON_VERSION_4: the anchor (the pointer, or the icon for the keyboard) is in wParam, x then y.
                var point = new Win32.POINT { X = (short)(wParam & 0xFFFF), Y = (short)((wParam >> 16) & 0xFFFF) };
                ContextMenuRequested?.Invoke(point);
            }
            return 0;
        }
        if (msg == _taskbarCreated)
        {
            Add(); // Explorer restarted
            return 0;
        }
        if (msg == Win32.WM_TIMER && (nuint)wParam == AddTimer)
        {
            AddAgain();
            return 0;
        }
        if (msg == Win32.WM_WTSSESSION_CHANGE)
        {
            switch ((int)wParam)
            {
                case Win32.WTS_SESSION_LOCK:
                    SessionChanged(TypelessCore.SessionAway.Event.Locked, "session locked", "screen locked");
                    break;
                case Win32.WTS_SESSION_UNLOCK:
                    SessionChanged(TypelessCore.SessionAway.Event.Unlocked, "session unlocked");
                    break;
                // Another user switched to, or the remote desktop closed: it may bring no lock, and a recording would go on.
                case Win32.WTS_CONSOLE_DISCONNECT or Win32.WTS_REMOTE_DISCONNECT:
                    SessionChanged(TypelessCore.SessionAway.Event.Disconnected, "session disconnected", "session disconnected");
                    break;
                case Win32.WTS_CONSOLE_CONNECT or Win32.WTS_REMOTE_CONNECT:
                    SessionChanged(TypelessCore.SessionAway.Event.Connected, "session connected");
                    break;
            }
        }
        if (msg == Win32.WM_POWERBROADCAST && (int)wParam == Win32.PBT_APMRESUMEAUTOMATIC) SessionChanged(TypelessCore.SessionAway.Event.Woke);
        if (msg == Win32.WM_POWERBROADCAST && (int)wParam == Win32.PBT_APMRESUMEAUTOMATIC)
        {
            Services.AppLog.Info("system", "wake");
            Resumed?.Invoke();
        }
        if (msg == Win32.WM_POWERBROADCAST && (int)wParam == Win32.PBT_APMSUSPEND)
        {
            Services.AppLog.Info("system", "sleep");
            Locked?.Invoke("going to sleep");
            Suspending?.Invoke();
        }
        // WM_ENDSESSION: Windows is signing out or shutting down and ends the app; that's a normal quit, not a crash. What's
        // still waiting is written first, as at a quit: the Scratchpad's last keystrokes, the settings, History and the usage
        // ledger (two seconds at most for each of the two queues).
        if (msg == 0x0016 && wParam != 0)
        {
            Services.StallWatch.Shared.Stop();
            Services.CrashRestarter.Stop();
            Services.GuardedDispatch.Run("session-end.scratchpad", Services.ScratchpadStore.SavePending);
            Services.GuardedDispatch.Run("session-end.settings", Services.AppSettings.Shared.Flush);
            Services.AppDataWrites.Queue.Flush();
            Services.AppLog.Quit("session ended");
        }
        if (Input.TextInserter.HandleClipboardMessage(hwnd, msg, wParam)) return 0;
        if (msg is WM_SETTINGCHANGE or WM_DPICHANGED or WM_DISPLAYCHANGE)
        {
            Refresh(); // light/dark taskbar or scale changed
        }
        return Win32.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    /// <summary>Someone left this session or came back to it: the recording, the microphone and the hotkey go by that.</summary>
    /// <param name="log">The line in the log, if it has one of its own here.</param>
    /// <param name="reason">Why a recording is stopped, for the log.</param>
    private void SessionChanged(TypelessCore.SessionAway.Event what, string? log = null, string reason = "")
    {
        if (log != null) Services.AppLog.Info("system", log);
        switch (_away.Note(what))
        {
            case TypelessCore.SessionAway.Change.Away:
                Locked?.Invoke(reason);
                break;
            case TypelessCore.SessionAway.Change.Back:
                Unlocked?.Invoke();
                break;
        }
    }

    private static Win32.RECT CursorRect()
    {
        Win32.GetCursorPos(out var p);
        return new Win32.RECT { Left = p.X, Top = p.Y, Right = p.X, Bottom = p.Y };
    }

    public void Dispose()
    {
        if (_added)
        {
            var data = Data();
            Win32.Shell_NotifyIcon(Win32.NIM_DELETE, ref data);
            _added = false;
        }
        if (_icon != 0) Win32.DestroyIcon(_icon);
        _icon = 0;
        Win32.WTSUnRegisterSessionNotification(Hwnd);
        Win32.DestroyWindow(Hwnd);
    }
}

/// <summary>
/// Monochrome tray glyphs drawn with antialiased shapes, the same three the mac app's menu bar shows
/// (<c>Logo.menuBarImage(state:)</c>). What you speak into changes shape round the same bars and cursor: at rest the
/// icon's key, at half strength with the bars cut out of it; recording, a filled disc with the glyph cut out;
/// processing, a ring round the glyph.
/// </summary>
public static class TrayGlyphs
{
    public static nint Render(TypelessCore.SessionPhase state, int size, bool lightTaskbar)
    {
        var pixels = new uint[size * size];
        var ink = lightTaskbar ? 0x000000u : 0xFFFFFFu;
        var key = new KeyMark(size);
        const int samples = 4;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var covered = 0.0;
                for (var sy = 0; sy < samples; sy++)
                {
                    for (var sx = 0; sx < samples; sx++)
                    {
                        // Normalised coordinates in 0…1 across the icon.
                        var u = (x + (sx + 0.5) / samples) / size;
                        var v = (y + (sy + 0.5) / samples) / size;
                        covered += state is TypelessCore.SessionPhase.Recording or TypelessCore.SessionPhase.Processing ? Ink(state, u, v) : key.Ink(u * size, v * size);
                    }
                }
                var alpha = (uint)Math.Round(covered * 255 / (samples * samples));
                // BGRA with straight (non-premultiplied) alpha, as icons expect.
                pixels[y * size + x] = alpha == 0 ? 0 : (alpha << 24) | ink;
            }
        }
        return CreateIcon(pixels, size);
    }

    /// <summary>How much ink (0…1) the disc or the ring puts at (u, v), in 0…1 across the icon.</summary>
    private static double Ink(TypelessCore.SessionPhase state, double u, double v)
    {
        var distance = Distance(u, v, 0.5, 0.5);
        if (state == TypelessCore.SessionPhase.Recording) return distance <= 0.47 && Glyph(u, v, 0.54) == 0 ? 1 : 0;
        // A ring of radius 0.41 and 0.11 wide; the glyph in it is small enough that the two never touch.
        return Math.Abs(distance - 0.41) <= 0.055 ? 1 : Glyph(u, v, 0.46);
    }

    /// <summary>
    /// The glyph (<see cref="Logo"/>) centred in the icon with its cursor <paramref name="height"/> tall: 1 on the
    /// cursor, 0.5 on a voice bar, 0 elsewhere.
    /// </summary>
    private static double Glyph(double u, double v, double height)
    {
        // Back to the glyph's units, with its centre on the icon's centre.
        var caret = Logo.Caret;
        var scale = height / caret.Height;
        var x = Logo.CenterX + (u - 0.5) / scale;
        var y = 0.5 + (v - 0.5) / scale;
        var (left, top, bottom) = (caret.X - caret.Arm / 2, 0.5 - caret.Height / 2, 0.5 + caret.Height / 2);
        if (InBox(x, y, left, top, caret.Arm, caret.ArmHeight, caret.ArmHeight / 2)
            || InBox(x, y, left, bottom - caret.ArmHeight, caret.Arm, caret.ArmHeight, caret.ArmHeight / 2)
            || InBox(x, y, caret.X - Logo.Stroke / 2, top, Logo.Stroke, caret.Height, 0)) return 1;
        foreach (var bar in Logo.Bars)
        {
            if (InBox(x, y, bar.X - Logo.Stroke / 2, 0.5 - bar.Height / 2, Logo.Stroke, bar.Height, Logo.Stroke / 2)) return 0.5;
        }
        return 0;
    }

    /// <summary>Whether (x, y) is in a rectangle with round corners.</summary>
    private static bool InBox(double x, double y, double left, double top, double width, double height, double radius)
    {
        radius = Math.Min(radius, Math.Min(width, height) / 2);
        var dx = Math.Abs(x - left - width / 2) - width / 2 + radius;
        var dy = Math.Abs(y - top - height / 2) - height / 2 + radius;
        return Math.Max(dx, 0) * Math.Max(dx, 0) + Math.Max(dy, 0) * Math.Max(dy, 0) <= radius * radius && Math.Max(dx, dy) <= radius;
    }

    /// <summary>
    /// The one-colour icon (docs/brand/mark-mono.svg) laid out on the pixels of a <c>size</c> px icon: the key, its bars
    /// and the cursor start and end on whole pixels, so 16 px stays sharp. The numbers are the artwork's (748 tall).
    /// </summary>
    private readonly struct KeyMark
    {
        private readonly double _left, _top, _height, _keyWidth, _keyTop, _keyHeight, _keyRadius;
        private readonly double _barsLeft, _barWidth, _pitch, _stemLeft, _stem, _arm, _armHeight;
        private readonly double[] _bars;

        public KeyMark(int size)
        {
            // Small icons use every row they have; from 21 px on there is room for a margin.
            var small = size <= 20;
            var height = small ? size : (int)Math.Round(size * 0.94) / 2 * 2;
            var scale = height / 748.0;
            int Px(double units, int least = 1) => Math.Max(least, (int)Math.Round(units * scale));
            var width = Math.Min(size, Px(684) + (small ? 1 : 0));
            var (stemLeft, stem) = (Px(432), Px(88, 2));
            var arm = Px(236, stem + 2);
            if ((arm - stem) % 2 != 0) arm++;
            var keyTop = Px(148);
            var keyHeight = height - 2 * keyTop;
            var barsLeft = Px(85);
            var bar = Px(66);
            // A pixel at least between two bars, and between the last and the cursor.
            while (bar > 1 && barsLeft + 2 * Math.Max(bar + 1, Px(102)) + bar >= stemLeft) bar--;
            _bars = new double[3];
            double[] heights = [140, 270, 184];
            for (var i = 0; i < 3; i++)
            {
                var h = Px(heights[i], bar);
                _bars[i] = (keyHeight - h) % 2 == 0 ? h : h + 1;
            }
            (_left, _top, _height) = ((size - width) / 2, (size - height) / 2, height);
            (_keyWidth, _keyTop, _keyHeight, _keyRadius) = (width, keyTop, keyHeight, 150 * scale);
            (_barsLeft, _barWidth, _pitch) = (barsLeft, bar, Math.Max(bar + 1, Px(102)));
            (_stemLeft, _stem, _arm, _armHeight) = (stemLeft, stem, arm, Px(70));
        }

        /// <summary>How much ink at (x, y), in pixels: 1 on the cursor, 0.5 on the key, 0 on its bars and elsewhere.</summary>
        public double Ink(double x, double y)
        {
            x -= _left;
            y -= _top;
            var armLeft = _stemLeft - (_arm - _stem) / 2;
            if (InBox(x, y, armLeft, 0, _arm, _armHeight, _armHeight / 2)
                || InBox(x, y, armLeft, _height - _armHeight, _arm, _armHeight, _armHeight / 2)
                || InBox(x, y, _stemLeft, _armHeight / 2, _stem, _height - _armHeight, 0)) return 1;
            if (!InBox(x, y, 0, _keyTop, _keyWidth, _keyHeight, _keyRadius)) return 0;
            for (var i = 0; i < _bars.Length; i++)
            {
                if (InBox(x, y, _barsLeft + i * _pitch, _keyTop + (_keyHeight - _bars[i]) / 2, _barWidth, _bars[i], _barWidth / 2)) return 0;
            }
            return 0.5;
        }
    }

    private static double Distance(double u, double v, double cx, double cy) => Math.Sqrt((u - cx) * (u - cx) + (v - cy) * (v - cy));

    private static nint CreateIcon(uint[] pixels, int size)
    {
        var header = new Win32.BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<Win32.BITMAPINFOHEADER>(),
            biWidth = size,
            biHeight = -size, // top-down
            biPlanes = 1,
            biBitCount = 32,
        };
        var color = Win32.CreateDIBSection(0, ref header, 0, out var bits, 0, 0);
        Marshal.Copy(Array.ConvertAll(pixels, p => unchecked((int)p)), 0, bits, pixels.Length);
        var mask = Win32.CreateBitmap(size, size, 1, 1, 0);
        var info = new Win32.ICONINFO { fIcon = true, hbmColor = color, hbmMask = mask };
        var icon = Win32.CreateIconIndirect(ref info);
        Win32.DeleteObject(color);
        Win32.DeleteObject(mask);
        return icon;
    }
}
