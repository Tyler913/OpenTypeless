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
    /// <summary>The screen was locked or the PC is going to sleep (which of them, for the log).</summary>
    public event Action<string>? Locked;
    /// <summary>This session was unlocked again, or woke from sleep without being locked.</summary>
    public event Action? Unlocked;
    /// <summary>Between this session locking and unlocking (Windows locks it as it sleeps when sign-in is required).</summary>
    private bool _sessionLocked;

    public nint Hwnd { get; }

    private const uint CallbackMessage = Win32.WM_APP + 1;
    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint WM_DPICHANGED = 0x02E0;
    private const uint WM_DISPLAYCHANGE = 0x007E;
    private static readonly Guid IconGuid = new("7f1e2c4a-4b1d-4d6e-9a53-0e3c5a1f7b21");

    private readonly uint _taskbarCreated = Win32.RegisterWindowMessage("TaskbarCreated");
    private readonly Win32.WNDPROC _wndProc; // kept alive for the window's lifetime
    private TypelessCore.SessionPhase _state = TypelessCore.SessionPhase.Idle;
    private nint _icon;
    private bool _added;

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
        Update(Win32.NIM_MODIFY);
    }

    /// <summary>Screen rectangle of the icon (physical pixels), or null if the shell can't tell.</summary>
    public Win32.RECT? IconRect()
    {
        var id = new Win32.NOTIFYICONIDENTIFIER { cbSize = Marshal.SizeOf<Win32.NOTIFYICONIDENTIFIER>(), hWnd = Hwnd, uID = 1 };
        return Win32.Shell_NotifyIconGetRect(ref id, out var rect) == 0 ? rect : null;
    }

    private void Add()
    {
        _added = Update(Win32.NIM_ADD);
        if (_added)
        {
            var data = Data();
            data.uVersion = Win32.NOTIFYICON_VERSION_4;
            Win32.Shell_NotifyIcon(Win32.NIM_SETVERSION, ref data);
        }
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
        if (msg == Win32.WM_WTSSESSION_CHANGE && (int)wParam == Win32.WTS_SESSION_LOCK)
        {
            _sessionLocked = true;
            Services.AppLog.Info("system", "session locked");
            Locked?.Invoke("screen locked");
        }
        if (msg == Win32.WM_WTSSESSION_CHANGE && (int)wParam == Win32.WTS_SESSION_UNLOCK)
        {
            _sessionLocked = false;
            Services.AppLog.Info("system", "session unlocked");
            Unlocked?.Invoke();
        }
        // Waking without the sign-in screen (it isn't required after sleep) brings no unlock: the resume is the unlock.
        if (msg == Win32.WM_POWERBROADCAST && (int)wParam == Win32.PBT_APMRESUMEAUTOMATIC && !_sessionLocked) Unlocked?.Invoke();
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
        // WM_ENDSESSION: Windows is signing out or shutting down and ends the app; that's a normal quit, not a crash. History
        // and the usage ledger still waiting are written first (two seconds at most).
        if (msg == 0x0016 && wParam != 0) { Services.StallWatch.Shared.Stop(); Services.AppDataWrites.Queue.Flush(); Services.AppLog.Quit("session ended"); }
        if (Input.TextInserter.HandleClipboardMessage(hwnd, msg, wParam)) return 0;
        if (msg is WM_SETTINGCHANGE or WM_DPICHANGED or WM_DISPLAYCHANGE)
        {
            Update(Win32.NIM_MODIFY); // light/dark taskbar or scale changed
        }
        return Win32.DefWindowProc(hwnd, msg, wParam, lParam);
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
/// Monochrome tray glyphs drawn with antialiased signed-distance shapes, the same three the mac app's menu bar shows:
/// idle (the app's mark, its voice bars at half strength and its caret solid), recording (a filled circle with the
/// mark cut out), processing (the mark, smaller, inside a thin ring; the mac app draws the same geometry in
/// <c>Logo.menuBarImage(state:)</c>).
/// </summary>
public static class TrayGlyphs
{
    public static nint Render(TypelessCore.SessionPhase state, int size, bool lightTaskbar)
    {
        var pixels = new uint[size * size];
        var ink = lightTaskbar ? 0x000000u : 0xFFFFFFu;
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
                        covered += Ink(state, u, v);
                    }
                }
                var alpha = (uint)Math.Round(covered * 255 / (samples * samples));
                // BGRA with straight (non-premultiplied) alpha, as icons expect.
                pixels[y * size + x] = alpha == 0 ? 0 : (alpha << 24) | ink;
            }
        }
        return CreateIcon(pixels, size);
    }

    /// <summary>How much ink (0…1) the glyph for <paramref name="state"/> puts at (u, v).</summary>
    private static double Ink(TypelessCore.SessionPhase state, double u, double v)
    {
        switch (state)
        {
            case TypelessCore.SessionPhase.Recording:
                // Filled disc with the mark knocked out.
                return Distance(u, v, 0.5, 0.5) <= 0.47 && Mark(u, v, 0.56) == 0 ? 1 : 0;
            case TypelessCore.SessionPhase.Processing:
                // A ring of radius 0.41 and 0.11 wide round the mark with its caret 0.56 tall (the recording disc's size):
                // the two never touch, so the ring is solid ink and the mark keeps its half-strength bars.
                var ring = Math.Abs(Distance(u, v, 0.5, 0.5) - 0.41) <= 0.055;
                return ring ? 1 : Mark(u, v, 0.56);
            default:
                return Mark(u, v, 0.88);
        }
    }

    /// <summary>
    /// The app's mark (<see cref="Logo"/>) centred in the icon with its caret <paramref name="height"/> tall: 1 on the
    /// caret, 0.5 on a voice bar, 0 elsewhere.
    /// </summary>
    private static double Mark(double u, double v, double height)
    {
        // Back to tile units, with the mark's centre on the icon's centre.
        var scale = height / Logo.Caret.Height;
        var x = Logo.CenterX + (u - 0.5) / scale;
        var y = 0.5 + (v - 0.5) / scale;
        if (InCapsule(x, y, Logo.Caret)) return 1;
        foreach (var bar in Logo.Bars)
        {
            if (InCapsule(x, y, bar)) return 0.5;
        }
        return 0;
    }

    /// <summary>Whether (x, y) is on a bar of the mark: a vertical capsule centred on y = 0.5.</summary>
    private static bool InCapsule(double x, double y, (double X, double Height) item)
    {
        var radius = Logo.Stroke / 2;
        var dy = Math.Max(0, Math.Abs(y - 0.5) - (item.Height / 2 - radius));
        return (x - item.X) * (x - item.X) + dy * dy <= radius * radius;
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
