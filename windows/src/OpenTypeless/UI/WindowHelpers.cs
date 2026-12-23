using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Native;

namespace OpenTypeless.UI;

/// <summary>
/// Mica that stays "active" even when the window never takes focus: the stock backdrop falls back to a flat colour
/// whenever its window is inactive, which a non-activating HUD always is. Where Mica isn't supported (Windows 10) it's
/// Desktop Acrylic instead, kept active the same way.
/// </summary>
public sealed class ActiveMicaBackdrop : SystemBackdrop
{
    private MicaController? _mica;
    private DesktopAcrylicController? _acrylic;
    private SystemBackdropConfiguration? _configuration;
    private ElementTheme? _theme;

    /// <summary>
    /// Follows a switch between light and dark made while the window exists (the window passes on its content's
    /// ActualThemeChanged). The controller watches its configuration, so changing the theme there is enough.
    /// </summary>
    public void SetTheme(ElementTheme theme)
    {
        _theme = theme;
        if (_configuration != null) _configuration.Theme = BackdropTheme(theme);
    }

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(target, xamlRoot);
        _configuration = new SystemBackdropConfiguration
        {
            IsInputActive = true,
            Theme = BackdropTheme(_theme ?? (xamlRoot.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default),
        };
        if (MicaController.IsSupported())
        {
            _mica = new MicaController { Kind = MicaKind.Base };
            _mica.AddSystemBackdropTarget(target);
            _mica.SetSystemBackdropConfiguration(_configuration);
        }
        else
        {
            _acrylic = new DesktopAcrylicController { Kind = DesktopAcrylicKind.Thin };
            _acrylic.AddSystemBackdropTarget(target);
            _acrylic.SetSystemBackdropConfiguration(_configuration);
        }
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
    {
        base.OnTargetDisconnected(target);
        _mica?.RemoveSystemBackdropTarget(target);
        _mica?.Dispose();
        _mica = null;
        _acrylic?.RemoveSystemBackdropTarget(target);
        _acrylic?.Dispose();
        _acrylic = null;
        _configuration = null;
    }

    private static SystemBackdropTheme BackdropTheme(ElementTheme theme) => theme switch
    {
        ElementTheme.Dark => SystemBackdropTheme.Dark,
        ElementTheme.Light => SystemBackdropTheme.Light,
        _ => Application.Current.RequestedTheme == ApplicationTheme.Dark ? SystemBackdropTheme.Dark : SystemBackdropTheme.Light,
    };
}

public static class WindowHelpers
{
    /// <summary>A chrome-less, always-on-top window that doesn't appear in the taskbar or Alt+Tab.</summary>
    /// <param name="window">The window, just made.</param>
    /// <param name="border">
    /// Whether it keeps the frame of a window. Without, it's what a context menu's window is: a line of one pixel, and nothing
    /// else round it. Never <c>SetBorderAndTitleBar(false, false)</c>: with it the Windows App SDK releases its title bar's
    /// buttons twice, which writes to memory that isn't its own any more, and the app may crash much later
    /// (microsoft/WindowsAppSDK, issue 6981; seen with scripts/ci/run_snapshots.py --page-heap).
    /// </param>
    public static void MakeFloating(Window window, bool border = true)
    {
        if (!border)
        {
            var menu = OverlappedPresenter.CreateForContextMenu();
            menu.IsAlwaysOnTop = true;
            window.AppWindow.SetPresenter(menu);
        }
        else if (window.AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(true, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }
        window.AppWindow.IsShownInSwitchers = false;
        Floating.Add(window);
        window.Closed += (_, _) => Floating.Remove(window);
    }

    /// <summary>The floating windows made so far. They're only ever hidden, so they're all still there as the app quits.</summary>
    private static readonly List<Window> Floating = [];

    /// <summary>The app is quitting: a window that turns its closing into hiding lets itself be closed.</summary>
    public static bool Quits { get; private set; }

    /// <summary>
    /// Closes the panel, the capsule and the other floating windows, last thing before the app exits. One left open is still
    /// told that its content is disconnected once XAML has freed what listens to that, and the app crashes as it ends.
    /// </summary>
    public static void CloseFloating()
    {
        Quits = true;
        foreach (var window in Floating.ToArray())
        {
            try
            {
                window.Close();
            }
            catch (System.Runtime.InteropServices.COMException error)
            {
                Services.AppLog.Debug("window", $"not closed at quit: 0x{error.HResult:X8}");
            }
        }
    }

    public static double Scale(nint hwnd) => Win32.GetDpiForWindow(hwnd) / 96.0;

    /// <summary>The room a first size leaves free on each side of the work area, in DIPs.</summary>
    private const double WorkAreaMargin = 32;

    /// <summary>
    /// Gives a window its first size, <paramref name="width"/> × <paramref name="height"/> DIPs, or less where its
    /// screen's work area is smaller (leaving 32 DIPs free each way), but never less than the minimum, and centres it.
    /// A 1366 × 768 screen at 125 % has a work area about 614 DIPs high, less than the settings window's 660.
    /// </summary>
    public static void SizeToWorkArea(Window window, nint hwnd, double width, double height, double minWidth, double minHeight)
    {
        var appWindow = window.AppWindow;
        var area = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var scale = Scale(hwnd);
        int Fit(double wanted, double minimum, int room) =>
            (int)Math.Round(Math.Max(minimum * scale, Math.Min(wanted * scale, room - 2 * WorkAreaMargin * scale)));
        appWindow.Resize(new Windows.Graphics.SizeInt32(Fit(width, minWidth, area.Width), Fit(height, minHeight, area.Height)));
        CenterInWorkArea(appWindow);
    }

    /// <summary>
    /// Centres a window in its screen's work area. One larger than the work area starts at its top left corner instead,
    /// so the title bar is always on the screen (a negative offset put it above the top).
    /// </summary>
    public static void CenterInWorkArea(AppWindow appWindow)
    {
        var area = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var size = appWindow.Size;
        appWindow.Move(new Windows.Graphics.PointInt32(area.X + Math.Max(0, (area.Width - size.Width) / 2),
                                                       area.Y + Math.Max(0, (area.Height - size.Height) / 2)));
    }

    /// <summary>
    /// Places a window so its *client area* covers <paramref name="client"/> (physical pixels). AppWindow sizes
    /// include the frame and its invisible resize borders, which would otherwise eat into the content.
    /// </summary>
    public static void PlaceClient(Window window, Windows.Graphics.RectInt32 client)
    {
        var appWindow = window.AppWindow;
        var dx = Math.Max(0, appWindow.Size.Width - appWindow.ClientSize.Width);
        var dy = Math.Max(0, appWindow.Size.Height - appWindow.ClientSize.Height);
        appWindow.MoveAndResize(new Windows.Graphics.RectInt32(client.X - dx / 2, client.Y - dy / 2, client.Width + dx, client.Height + dy));
    }

    public static void AddExtendedStyle(nint hwnd, long style)
    {
        var current = (long)Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE);
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, (nint)(current | style));
    }

    /// <summary>The work area and DPI scale of the monitor under the mouse pointer.</summary>
    public static (Win32.RECT Work, Win32.RECT Monitor, double Scale) MonitorAtCursor()
    {
        Win32.GetCursorPos(out var point);
        return MonitorAt(point);
    }

    public static (Win32.RECT Work, Win32.RECT Monitor, double Scale) MonitorAt(Win32.POINT point) =>
        MonitorInfo(Win32.MonitorFromPoint(point, Win32.MONITOR_DEFAULTTONEAREST));

    /// <summary>Every monitor's work area, whole area and DPI scale, in physical pixels.</summary>
    public static List<(Win32.RECT Work, Win32.RECT Monitor, double Scale)> Monitors()
    {
        var monitors = new List<(Win32.RECT Work, Win32.RECT Monitor, double Scale)>();
        Win32.EnumDisplayMonitors(0, 0, (nint monitor, nint dc, ref Win32.RECT area, nint data) =>
        {
            monitors.Add(MonitorInfo(monitor));
            return true;
        }, 0);
        return monitors;
    }

    private static (Win32.RECT Work, Win32.RECT Monitor, double Scale) MonitorInfo(nint monitor)
    {
        var info = new Win32.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFO>() };
        Win32.GetMonitorInfo(monitor, ref info);
        var dpi = Win32.GetDpiForMonitor(monitor, 0, out var x, out _) == 0 ? x : 96u;
        return (info.rcWork, info.rcMonitor, dpi / 96.0);
    }
}
