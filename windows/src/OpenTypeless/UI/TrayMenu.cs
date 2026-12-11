using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Input;
using OpenTypeless.Native;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;
using Windows.Graphics;

// design-tokens: strict

namespace OpenTypeless.UI;

/// <summary>
/// The tray icon's secondary-click menu: the panel's commands as a native WinUI <see cref="MenuFlyout"/> (Fluent look,
/// the theme, Narrator), as Windows' own tray icons and every well-made tray utility have one. Built fresh each time, so
/// its titles follow the language and its enabling the state.
/// <para>
/// A flyout needs a XAML root, and the tray icon has none: it's shown from a one-pixel, tool-window host at the click
/// point that is brought to the front first (so the menu closes when the user clicks elsewhere, as a Win32 tray menu
/// does after <c>SetForegroundWindow</c>), as a windowed popup that may leave the host's bounds
/// (<see cref="FlyoutBase.ShouldConstrainToRootBounds"/> false), and hidden again when the flyout closes.
/// </para>
/// </summary>
public sealed class TrayMenu
{
    private readonly SessionController _controller;
    private readonly Action<SettingsPage?> _openSettings;
    private readonly Action _quit;
    private Window? _host;
    private Grid? _root;
    private MenuFlyout? _flyout;

    public TrayMenu(SessionController controller, Action<SettingsPage?> openSettings, Action quit)
    {
        _controller = controller;
        _openSettings = openSettings;
        _quit = quit;
    }

    /// <summary>Shows the menu at <paramref name="point"/> (screen, physical pixels), opening away from the taskbar.</summary>
    public void Show(Win32.POINT point)
    {
        _flyout?.Hide();
        // Where "Paste last dictation" goes: read before the host takes the front, by the panel's own rule.
        var windowBefore = PopoverWindow.WindowBeforeTray();
        var host = Host();
        host.AppWindow.MoveAndResize(new RectInt32(point.X, point.Y, 1, 1));
        host.AppWindow.Show();
        host.Activate();
        ForegroundHelper.Bring(WinRT.Interop.WindowNative.GetWindowHandle(host));

        var flyout = Build(windowBefore);
        _flyout = flyout;
        var options = new FlyoutShowOptions
        {
            Position = new Windows.Foundation.Point(0, 0),
            Placement = Placement(point),
            ShowMode = FlyoutShowMode.Standard,
        };
        void Open()
        {
            // A newer right-click may have replaced it meanwhile.
            if (_flyout == flyout && _root != null) flyout.ShowAt(_root, options);
        }
        // The first time, the host's content has to be in the window before a flyout can find its XAML root.
        if (_root is { IsLoaded: true, XamlRoot: not null }) Open();
        else host.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, Open);
    }

    /// <summary>The panel's footer, in its order and with its titles, and Paste last and Undo last enabled under its rules.</summary>
    private MenuFlyout Build(nint windowBefore)
    {
        var idle = _controller.State == SessionPhase.Idle;
        var flyout = new MenuFlyout { ShouldConstrainToRootBounds = false };
        flyout.Items.Add(Item(L("设置", "Settings"), () => _openSettings(null)));
        flyout.Items.Add(Item(L("历史", "History"), () => _openSettings(SettingsPage.History)));
        flyout.Items.Add(Item(L("草稿本", "Scratchpad"), ScratchpadWindow.Open));
        // Into the window that was in front before the click; given the front back first, as the panel's Dismiss does.
        flyout.Items.Add(Item(ShortcutAction.PasteLastDictation.Title(), () =>
        {
            GiveBack(windowBefore);
            _controller.PasteLastDictation(null, windowBefore);
        }, enabled: idle && HistoryStore.Shared.Records.Count > 0));
        flyout.Items.Add(Item(ShortcutAction.UndoLastInsertion.Title(), () =>
        {
            GiveBack(windowBefore);
            _controller.UndoLastInsertion(null);
        }, enabled: idle && _controller.LastInsertion != null));
        flyout.Items.Add(new MenuFlyoutSeparator());
        flyout.Items.Add(Item(L("退出 OpenTypeless", "Quit OpenTypeless"), _quit));
        flyout.Closed += (_, _) =>
        {
            if (_flyout == flyout) _flyout = null;
            // Hidden once no newer menu is open in it.
            if (_flyout == null) _host?.AppWindow.Hide();
        };
        return flyout;
    }

    /// <summary>A command: no key accelerators, since the shortcuts are global and the panel shows them.</summary>
    private MenuFlyoutItem Item(string title, Action action, bool enabled = true)
    {
        var item = new MenuFlyoutItem { Text = title, IsEnabled = enabled };
        item.Click += (_, _) =>
        {
            _flyout?.Hide();
            _host?.AppWindow.Hide();
            action();
        };
        return item;
    }

    /// <summary>The host leaves the front to the window that had it, so a paste or an undo reaches it.</summary>
    private static void GiveBack(nint window)
    {
        if (window != 0) Win32.SetForegroundWindow(window);
    }

    /// <summary>Above the point from a bottom taskbar (the usual place), below it from a top one, beside it from a side one.</summary>
    private static FlyoutPlacementMode Placement(Win32.POINT point)
    {
        var (work, monitor, _) = WindowHelpers.MonitorAt(point);
        if (work.Top > monitor.Top) return FlyoutPlacementMode.BottomEdgeAlignedRight;
        if (work.Left > monitor.Left) return FlyoutPlacementMode.RightEdgeAlignedBottom;
        if (work.Right < monitor.Right) return FlyoutPlacementMode.LeftEdgeAlignedBottom;
        return FlyoutPlacementMode.TopEdgeAlignedRight;
    }

    /// <summary>The host window, made once: chrome-less, on top, out of the taskbar and Alt+Tab, a tool window.</summary>
    private Window Host()
    {
        if (_host != null) return _host;
        _root = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        var host = new Window { Title = "OpenTypeless", Content = _root };
        WindowHelpers.MakeFloating(host);
        if (host.AppWindow.Presenter is OverlappedPresenter presenter) presenter.SetBorderAndTitleBar(false, false);
        WindowHelpers.AddExtendedStyle(WinRT.Interop.WindowNative.GetWindowHandle(host), Win32.WS_EX_TOOLWINDOW);
        host.AppWindow.Closing += (_, e) =>
        {
            // Alt+F4 on the host only closes the menu; the host stays for the next one.
            e.Cancel = true;
            _flyout?.Hide();
            host.AppWindow.Hide();
        };
        // Another app came to the front: the menu goes, as a Win32 tray menu does. The menu's own popup may take the
        // activation from the host, so only a window of another process counts.
        host.Activated += (_, e) =>
        {
            if (e.WindowActivationState != WindowActivationState.Deactivated || _flyout == null) return;
            host.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                var front = Win32.GetForegroundWindow();
                Win32.GetWindowThreadProcessId(front, out var owner);
                if (owner != (uint)Environment.ProcessId) _flyout?.Hide();
            });
        };
        _host = host;
        return host;
    }
}
