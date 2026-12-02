using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Native;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;
using Windows.Graphics;

namespace OpenTypeless.UI;

/// <summary>The settings window: a Mica window with a sidebar of eight pages, kept alive while hidden.</summary>
public sealed partial class SettingsWindow : Window
{
    private readonly SessionController _controller;
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly DispatcherQueueTimer _refresh;
    private SettingsPage _page = SettingsPage.Home;
    private AppLanguage _language;
    private bool _allowClose;

    public nint Hwnd { get; }

    public SettingsWindow(SessionController controller)
    {
        _controller = controller;
        InitializeComponent();
        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarArea);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = Scaled(860);
            presenter.PreferredMinimumHeight = Scaled(540);
        }
        AppWindow.Resize(new SizeInt32(Scaled(960), Scaled(660)));
        Center();

        // Closing only hides: the window, its page and its state are kept, like the macOS settings window.
        AppWindow.Closing += (_, e) =>
        {
            if (_allowClose) return;
            e.Cancel = true;
            Hide();
        };

        _language = Localization.Resolved;
        _settings.PropertyChanged += OnSettingsChanged;
        _refresh = DispatcherQueue.CreateTimer();
        _refresh.Interval = TimeSpan.FromSeconds(1.5);
        _refresh.Tick += (_, _) => UpdateSetupBadges();
        BuildNavigation();
    }

    public bool IsVisible => AppWindow.IsVisible;

    public void Show(SettingsPage? page = null)
    {
        if (page is { } p) Navigate(p);
        else if (PageHost.Content == null) Navigate(_page);
        AppWindow.Show();
        Activate();
        ForegroundHelper.Bring(Hwnd);
        // Programmatic focus on the selected page's item: no keyboard focus rectangle on the first item.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
            () => (Nav.SelectedItem as Control)?.Focus(FocusState.Programmatic));
        _refresh.Start();
        UpdateSetupBadges();
    }

    public void Hide()
    {
        _refresh.Stop();
        AppWindow.Hide();
        _pageRequest++; // a page a click asked for just before isn't built for a hidden window
        PageHost.Content = null; // lets pages stop timers and recorders, like SwiftUI's onDisappear
    }

    public void CloseForExit()
    {
        // A tick after Close would change the sidebar of a torn-down window (E_UNEXPECTED, and the process ends).
        _refresh.Stop();
        _allowClose = true;
        _settings.PropertyChanged -= OnSettingsChanged;
        Close();
    }

    public void Navigate(SettingsPage page)
    {
        _page = page;
        var item = Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => (SettingsPage)i.Tag == page);
        if (item != null && !ReferenceEquals(Nav.SelectedItem, item))
        {
            _navigating = true;
            try
            {
                Nav.SelectedItem = item; // raises SelectionChanged → ShowPage
            }
            finally
            {
                _navigating = false;
            }
        }
        else
        {
            ShowPage(page);
        }
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem { Tag: SettingsPage page })
        {
            _page = page;
            if (_navigating)
            {
                ShowPage(page);
            }
            else
            {
                // A click in the sidebar: the selection moves on this frame and the page, which takes a moment to
                // build, follows on the next, rather than the click showing nothing until the page is ready.
                var request = ++_pageRequest;
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
                {
                    if (request == _pageRequest && _page == page) ShowPage(page);
                });
            }
        }
        UpdateNavigationIcons();
    }

    /// <summary>Set while <see cref="Navigate"/> selects a page, which is shown at once.</summary>
    private bool _navigating;
    /// <summary>Counts sidebar clicks, so only the last of several quick ones builds its page.</summary>
    private int _pageRequest;

    private void ShowPage(SettingsPage page)
    {
        _pageRequest++;
        PageHost.Content = page switch
        {
            SettingsPage.Home => new HomePage(this),
            SettingsPage.General => new GeneralPage(),
            SettingsPage.Shortcut => new ShortcutPage(this),
            SettingsPage.Providers => new ProvidersPage(),
            SettingsPage.Models => new ModelsPage(this, _controller),
            SettingsPage.Style => new StylePage(this),
            SettingsPage.Apps => new AppsPage(this),
            _ => new HistoryPage(this, _controller),
        };
    }

    private void BuildNavigation()
    {
        Nav.MenuItems.Clear();
        // In groups with a line between them, without headings: eight pages don't need naming twice.
        foreach (var group in SettingsPageInfo.Groups)
        {
            if (Nav.MenuItems.Count > 0) Nav.MenuItems.Add(new NavigationViewItemSeparator());
            foreach (var page in group)
            {
                var item = new NavigationViewItem
                {
                    Tag = page,
                    Content = page.Title(),
                    // The icon box is 16 px: the 16 px drawing, unscaled.
                    Icon = Ui.Icon(page.Glyph(), IconSize.Medium),
                };
                Nav.MenuItems.Add(item);
            }
        }
        UpdateNavigationIcons();
        UpdateSetupBadges();
    }

    /// <summary>The selected page's icon is filled and the others regular, as in Fluent apps.</summary>
    private void UpdateNavigationIcons()
    {
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>())
        {
            if (item is { Tag: SettingsPage page, Icon: FontIcon icon })
                Ui.SetGlyph(icon, page.Glyph(), filled: ReferenceEquals(item, Nav.SelectedItem));
        }
    }

    /// <summary>
    /// A warning dot at the end of each page that fixes what still stands in the way of a dictation (a missing key, or
    /// with on-device recognition its model; microphone permission): the list Home and the tray panel show.
    /// </summary>
    private void UpdateSetupBadges()
    {
        var pages = SetupIssues.Current(_settings).Select(issue => issue.Page).ToHashSet();
        var name = L("需要处理", "Needs attention");
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>())
        {
            if (item.Tag is not SettingsPage page) continue;
            var needed = pages.Contains(page);
            if (needed && item.InfoBadge == null)
            {
                // An InfoBadge with neither a value nor an icon is a dot; the attention style sizes it as Fluent's.
                var badge = new InfoBadge { Background = Brand.WarningBrush };
                if (Palette.Resource<Style?>("AttentionDotInfoBadgeStyle", null) is { } style) badge.Style = style;
                AutomationProperties.SetName(badge, name);
                item.InfoBadge = badge;
                AutomationProperties.SetItemStatus(item, name);
            }
            else if (!needed && item.InfoBadge != null)
            {
                item.InfoBadge = null;
                AutomationProperties.SetItemStatus(item, "");
            }
        }
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (Localization.Resolved != _language)
            {
                // Rebuild everything when the UI language changes so every L(…) string refreshes.
                _language = Localization.Resolved;
                var page = _page;
                BuildNavigation();
                PageHost.Content = null;
                Navigate(page);
            }
            UpdateSetupBadges();
        });
    }

    private int Scaled(double dips) => (int)Math.Round(dips * Win32.GetDpiForWindow(Hwnd) / 96.0);

    private void Center()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var size = AppWindow.Size;
        AppWindow.Move(new PointInt32(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2));
    }
}

public static class ForegroundHelper
{
    /// <summary>
    /// Brings a window to the front even when the request comes from the global hotkey rather than a click on
    /// our own UI (Windows otherwise only flashes the taskbar button).
    /// </summary>
    public static void Bring(nint hwnd)
    {
        if (Win32.GetForegroundWindow() == hwnd) return;
        if (Win32.SetForegroundWindow(hwnd)) return;
        // A synthetic Alt press lifts the foreground lock for this process. It's released only after the switch,
        // so the previous app never sees a lone Alt tap (which would open its menu bar).
        const ushort VK_MENU = 0x12;
        var size = System.Runtime.InteropServices.Marshal.SizeOf<Win32.INPUT>();
        Win32.SendInput(1, [Win32.Key(VK_MENU, up: false)], size);
        Win32.SetForegroundWindow(hwnd);
        Win32.SendInput(1, [Win32.Key(VK_MENU, up: true)], size);
    }
}
