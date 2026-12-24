using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using OpenTypeless.Native;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;
using Windows.Graphics;

namespace OpenTypeless.UI;

// design-spacing: strict (scripts/ci/test_design_tokens.py: paddings and spacings on the 4-pt grid)

/// <summary>
/// Where an opening of the settings window came from, for its app.log line (<c>settings-open from=…</c>): the tray
/// panel, the tray icon's menu, the app launched again (Start, Explorer: the Dock's counterpart), a link or a request from
/// inside the app (opentypeless://, a Fix), or the launch itself. The same names as on macOS.
/// </summary>
public enum SettingsOpenSource { Popover, Menu, Dock, Link, Launch }

/// <summary>The settings window: a Mica window with a sidebar of nine pages in four groups, kept alive while hidden.</summary>
public sealed partial class SettingsWindow : Window
{
    private readonly SessionController _controller;
    private readonly AppSettings _settings = AppSettings.Shared;

    /// <summary>The speaker's own modes' names, which settings search finds too (WO-125).</summary>
    private List<string> ModeNames() => _settings.CustomModes.Select(mode => mode.Name).ToList();
    private readonly DispatcherQueueTimer _refresh;
    /// <summary>The result count's announcement, waiting for typing to pause (<see cref="AnnounceDelay"/>).</summary>
    private readonly DispatcherQueueTimer _announce;
    private SettingsPage _page = SettingsPage.Home;
    private AppLanguage _language;
    private bool _allowClose;
    /// <summary>
    /// Find a setting (WO-22): the sidebar's search box, under the app's name. Its suggestions are the settings index's
    /// results (SettingsIndex), each its title over "Page › Section"; Enter or a click opens one, landing on it.
    /// </summary>
    private readonly AutoSuggestBox _search = new()
    {
        // The small icon size, as the search glyph in Windows' own boxes (WO-26).
        QueryIcon = Ui.Icon(Glyphs.Search, IconSize.Small),
        // The suggestions are views, not text: arrowing through them leaves what was typed in the box.
        UpdateTextOnSelect = false,
    };

    /// <summary>
    /// How wide the suggestions are, at least, from the box's left edge (WO-26): the box is the sidebar's width, which
    /// broke a result's title and path over several lines. The longest titles and paths in the settings index fit on one
    /// line each at this width (the report gives their measured widths); a longer one ends in an ellipsis, and its
    /// suggestion's tooltip gives it whole.
    /// </summary>
    private const double ResultsWidth = 432;

    /// <summary>How long after the last keystroke the result count is said: each keystroke's own announcement cut off Narrator's echo of the letter typed.</summary>
    private static readonly TimeSpan AnnounceDelay = TimeSpan.FromMilliseconds(300);

    public nint Hwnd { get; }

    /// <summary>The models a mode's picker has listed (WO-171), kept while the window is open.</summary>
    internal ModelLists ModelLists { get; } = new();
    /// <summary>The session a trial runs on (<see cref="TryIt"/>, WO-178).</summary>
    internal SessionController Controller => _controller;

    public SettingsWindow(SessionController controller)
    {
        _controller = controller;
        _status = StatusChip(out _statusDot, out _statusText);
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
        // As on macOS (3.0): 1180 × 760, wide enough that the settings pages open in their two columns, less on a screen
        // whose work area can't hold it, never below the minimum (860 × 540); centred, title bar on screen.
        WindowHelpers.SizeToWorkArea(this, Hwnd, 1180, 760, 860, 540);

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
        _announce = DispatcherQueue.CreateTimer();
        _announce.Interval = AnnounceDelay;
        _announce.IsRepeating = false;
        _announce.Tick += (timer, _) =>
        {
            timer.Stop();
            AnnounceResults();
        };
        BuildNavigation();
        // The status chip at the sidebar's foot (round 9): it follows the session's state as it changes. Under it the
        // app's version and its links (3.0: About moved here from General, as macOS has it).
        Nav.PaneFooter = new StackPanel { Children = { _status, AboutLine() } };
        _status.Click += (_, _) =>
        {
            if (!Shows(SettingsPage.Home)) Navigate(SettingsPage.Home);
        };
        // WO-177: a click on the page that's shown already changes no selection; Keys & modes goes back to its rows from a
        // mode's page, and the other pages do nothing.
        Nav.ItemInvoked += (_, args) =>
        {
            if (args.InvokedItemContainer is NavigationViewItem { Tag: SettingsPage page } && Shows(page) && PageHost.Content is ShortcutPage keys)
                keys.BackToRows();
        };
        _status.ActualThemeChanged += (_, _) => UpdateStatusChip(force: true);
        _controller.StateChanged += OnStateChanged;

        // Find a setting, in the sidebar under the app's name (WO-22); Ctrl+F gives it the focus (on History, History's
        // own search box takes it). Ctrl+1…9 open the pages (BuildNavigation).
        _search.TextChanged += OnSearchTextChanged;
        _search.QuerySubmitted += OnSearchSubmitted;
        _search.Loaded += (_, _) => WidenSuggestions();
        Nav.AutoSuggestBox = _search;
        if (Content is UIElement root)
        {
            var find = new KeyboardAccelerator { Key = Windows.System.VirtualKey.F, Modifiers = Windows.System.VirtualKeyModifiers.Control };
            find.Invoked += OnFind;
            root.KeyboardAccelerators.Add(find);
            root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        }
    }

    /// <summary>Closed for good (<see cref="CloseForExit"/>): its AppWindow is gone, so nothing in it is visible.</summary>
    private bool _exited;

    public bool IsVisible => !_exited && AppWindow is { IsVisible: true };

    /// <summary>
    /// Shows the window, on <paramref name="page"/> if one is given (else the page it showed last). On a page that fixes a
    /// current setup issue (the launch, the tray panel's Fix), it lands on the fix (<see cref="SetupIssues.Anchor"/>);
    /// <paramref name="landsOnIssue"/> false opens the page as a sidebar click does.
    /// <para>
    /// One step, as on macOS (WO-28): the page shown already isn't built again, the window is shown and activated only
    /// when it isn't the window in front already, and the sidebar's item takes the focus only then, so the NavigationView
    /// isn't selected or focused again on an activation. One app.log line per opening (<paramref name="from"/>).
    /// </para>
    /// </summary>
    public void Show(SettingsPage? page = null, bool landsOnIssue = true, SettingsOpenSource from = SettingsOpenSource.Link)
    {
        // Building the window and its page is the UI thread's step (see AppLog.Step), for the hang watch.
        using (AppLog.During("settings.open")) ShowNow(page, landsOnIssue, from, null);
    }

    /// <summary>
    /// Shows the window landed on <paramref name="anchor"/> (WO-104: the tray panel's Fix and Ask's "Set a key", as Home's
    /// land), in the same one step as <see cref="Show(SettingsPage?, bool, SettingsOpenSource)"/>.
    /// </summary>
    public void Show(SettingsAnchor anchor, SettingsOpenSource from)
    {
        using (AppLog.During("settings.open")) ShowNow(anchor.Page, false, from, anchor);
    }

    private void ShowNow(SettingsPage? page, bool landsOnIssue, SettingsOpenSource from, SettingsAnchor? landing)
    {
        // An opening, not a page switch in the window already in front.
        var opening = !AppWindow.IsVisible || Win32.GetForegroundWindow() != Hwnd;
        if (opening) AppLog.Info("settings", "settings-open from=" + from.ToString().ToLowerInvariant());
        if (landing is not null)
        {
            Land(landing);
        }
        else if (page is { } p)
        {
            if (landsOnIssue && !UISnapshots.Active && SetupIssues.Anchor(_settings, p) is { } anchor) Land(anchor);
            else if (!Shows(p)) Navigate(p);
        }
        else if (PageHost.Content == null) Navigate(_page);
        if (opening)
        {
            AppWindow.Show();
            Activate();
            ForegroundHelper.Bring(Hwnd);
            // Programmatic focus on the selected page's item: no keyboard focus rectangle on the first item.
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
                () => (Nav.SelectedItem as Control)?.Focus(FocusState.Programmatic));
        }
        _refresh.Start();
        UpdateSetupBadges();
    }

    public void Hide()
    {
        _refresh.Stop();
        AppWindow.Hide();
        _pageRequest++; // a page a click asked for just before isn't built for a hidden window
        Origin = null;
        SetPage(null); // lets pages stop timers and recorders, like SwiftUI's onDisappear
        ModelLists.Forget();
        ClearSearch();
    }

    public void CloseForExit()
    {
        // A tick after Close would change the sidebar of a torn-down window (E_UNEXPECTED, and the process ends).
        _refresh.Stop();
        _allowClose = true;
        _settings.PropertyChanged -= OnSettingsChanged;
        _controller.StateChanged -= OnStateChanged;
        SetPage(null);
        _exited = true;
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

    /// <summary>
    /// Opens the anchor's page and lands on its section or row: scrolled to the middle, lit with the soft selection for a
    /// moment (held in the snapshots), its control focused (<see cref="PageBase.Land"/>). A sidebar click never lands.
    /// On the page already shown, it lands there, scrolling from where the page is, without building it again (WO-26).
    /// </summary>
    public void Land(SettingsAnchor anchor)
    {
        Origin = null;
        LandOn(anchor, null);
    }

    /// <summary>
    /// Lands on a mode's page (WO-194) from the page shown, which its Back returns to, on <paramref name="returningTo"/>. As
    /// macOS'.
    /// </summary>
    public void Land(SettingsAnchor anchor, SettingsAnchor returningTo)
    {
        Origin = anchor.Page == SettingsPage.Keys && PageHost.Content is PageBase { PageId: not SettingsPage.Keys } from
            ? new PageOrigin(from.PageId, from.ScrollOffset, returningTo) : null;
        LandOn(anchor, null);
    }

    /// <summary>History, shown already, on the dictation <paramref name="record"/>, its comparison open (WO-219).</summary>
    public void ShowInHistory(string record) => (PageHost.Content as HistoryPage)?.OpenEntry(record);

    /// <summary>Back to the page a mode's page was opened from, as it was left.</summary>
    internal void GoBack(PageOrigin origin)
    {
        Origin = null;
        LandOn(origin.Row, origin.Offset);
    }

    private void LandOn(SettingsAnchor anchor, double? offset)
    {
        Landing = anchor;
        try
        {
            if (!Shows(anchor.Page)) Navigate(anchor.Page);
        }
        finally
        {
            Landing = null;
        }
        (PageHost.Content as PageBase)?.Land(anchor, hold: UISnapshots.Active, offset);
    }

    /// <summary>
    /// Where the mode's page shown was opened from; null: from Keys &amp; modes' rows, or from outside the pages (search, the
    /// tray panel), which goes back to them.
    /// </summary>
    internal PageOrigin? Origin { get; private set; }

    /// <summary>A mode's page is opened from Keys &amp; modes' own rows: Back is theirs.</summary>
    internal void ForgetOrigin() => Origin = null;

    /// <summary>The landing a page is being built for, so Keys &amp; modes opens on the mode's page it's on rather than on its rows first.</summary>
    internal SettingsAnchor? Landing { get; private set; }

    /// <summary>The page shown (UIMeasure).</summary>
    internal PageBase? Page => PageHost.Content as PageBase;

    /// <summary>Whether <paramref name="page"/> is the page selected and shown now, built and in the window.</summary>
    private bool Shows(SettingsPage page) => _page == page && PageHost.Content is PageBase { PageId: var shown } && shown == page;

    /// <summary>What the search box suggests for <paramref name="text"/>: the matching settings, or a line saying none match.</summary>
    internal void ShowResults(string text)
    {
        var query = text.Trim();
        _announce.Stop();
        if (query.Length == 0)
        {
            _search.ItemsSource = null;
            _search.IsSuggestionListOpen = false;
            return;
        }
        var results = SettingsIndex.Search(text, Localization.Resolved, modes: ModeNames());
        var items = new List<object>();
        if (results.Count == 0)
        {
            var none = Ui.Text(L($"没有符合「{query}」的设置", $"No settings match “{query}”"), TextRole.Body, Ui.Secondary, wrap: true);
            none.IsHitTestVisible = false;
            items.Add(none);
        }
        foreach (var result in results) items.Add(SuggestionView(result));
        _search.ItemsSource = items;
        WidenSuggestions();
        _search.IsSuggestionListOpen = true;
        if (!UISnapshots.Active) _announce.Start();
    }

    /// <summary>
    /// "{n} settings found", or that none match, once typing pauses (<see cref="AnnounceDelay"/> after the last change),
    /// in its turn rather than over what Narrator is saying, so it never cuts off the echo of a letter. Arrowing through
    /// the suggestions is said by the box itself, at once.
    /// </summary>
    private void AnnounceResults()
    {
        var query = _search.Text.Trim();
        if (query.Length == 0 || UISnapshots.Active) return;
        var count = SettingsIndex.Search(_search.Text, Localization.Resolved, modes: ModeNames()).Count;
        PageBase.Announce(_search, count switch
        {
            0 => L($"没有符合「{query}」的设置", $"No settings match “{query}”"),
            1 => L("找到 1 个设置", "1 setting found"),
            _ => L($"找到 {count} 个设置", $"{count} settings found"),
        }, important: false);
    }

    /// <summary>
    /// Gives the suggestions' panel (the child of the box's own popup) and the list in it at least <see cref="ResultsWidth"/>:
    /// the box sizes them to its own width, and a minimum width outranks a width in layout, so the panel keeps its left
    /// edge under the box's and grows to the right, over the page. If the box's template has no popup there, nothing
    /// changes and each line ends in an ellipsis instead (<see cref="SuggestionView"/>).
    /// </summary>
    private void WidenSuggestions()
    {
        foreach (var popup in PageBase.Descendants<Microsoft.UI.Xaml.Controls.Primitives.Popup>(_search))
        {
            if (popup.Child is not FrameworkElement panel) continue;
            panel.MinWidth = Math.Max(panel.MinWidth, ResultsWidth);
            // The list inside, less the panel's own border and padding, in case the box sizes the list rather than the panel.
            var inset = panel is Border border
                ? border.BorderThickness.Left + border.BorderThickness.Right + border.Padding.Left + border.Padding.Right
                : 0;
            foreach (var list in PageBase.Descendants<ListView>(panel)) list.MinWidth = Math.Max(list.MinWidth, ResultsWidth - inset);
        }
    }

    /// <summary>
    /// A suggestion: the page's icon, the setting's title, and "Page › Section" under it in the secondary colour, each on
    /// one line (WO-26). A line too long for the suggestions' width ends in an ellipsis, and the suggestion's tooltip then
    /// gives the title and path whole.
    /// </summary>
    private static FrameworkElement SuggestionView(SettingsIndex.Result result)
    {
        var page = SettingsPageInfo.Parse(result.Entry.Page) ?? SettingsPage.General;
        var title = OneLine(Ui.Text(result.Title, TextRole.Body));
        var path = result.Path.Length > 0 ? OneLine(Ui.Text(result.Path, TextRole.Caption, Ui.Secondary)) : null;
        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { title } };
        if (path != null) text.Children.Add(path);
        // The page's glyph in its hue, as in the sidebar (round 9).
        var icon = Ui.Icon(PageHue.Glyph(page), IconSize.Medium,
                           page == SettingsPage.Home && !Brand.HighContrast ? Ui.Secondary : PageHue.Brush(page));
        icon.VerticalAlignment = VerticalAlignment.Center;
        var view = new Grid { ColumnSpacing = Space.M, Padding = new Thickness(0, Space.XS, 0, Space.XS), Tag = result };
        view.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        view.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(text, 1);
        view.Children.Add(icon);
        view.Children.Add(text);
        var name = result.Path.Length > 0 ? $"{result.Title}, {result.Path}" : result.Title;
        AutomationProperties.SetName(view, name);
        void UpdateTip() => ToolTipService.SetToolTip(view, title.IsTextTrimmed || path is { IsTextTrimmed: true } ? name : null);
        title.IsTextTrimmedChanged += (_, _) => UpdateTip();
        if (path != null) path.IsTextTrimmedChanged += (_, _) => UpdateTip();
        return view;
    }

    /// <summary><paramref name="block"/> on one line, ending in an ellipsis where it doesn't fit.</summary>
    private static TextBlock OneLine(TextBlock block)
    {
        block.TextWrapping = TextWrapping.NoWrap;
        block.TextTrimming = TextTrimming.CharacterEllipsis;
        return block;
    }

    private void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput) ShowResults(sender.Text);
    }

    /// <summary>Enter, or a click on a suggestion: opens the one chosen, or else the best match.</summary>
    private void OnSearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var result = (args.ChosenSuggestion as FrameworkElement)?.Tag as SettingsIndex.Result
                     ?? SettingsIndex.Search(args.QueryText, Localization.Resolved, modes: ModeNames()).FirstOrDefault();
        if (result == null || SettingsPageInfo.Parse(result.Entry.Page) is not { } page) return;
        ClearSearch();
        if (result.SectionTitle is { } section) Land(new SettingsAnchor(page, section, result.RowTitle));
        else Navigate(page);
    }

    /// <summary>The snapshots' search: <paramref name="text"/> typed in the box, its suggestions open (UISnapshots).</summary>
    internal void SearchForSnapshot(string text)
    {
        _search.Focus(FocusState.Programmatic);
        _search.Text = text;
        ShowResults(text);
    }

    internal void ClearSearch()
    {
        _announce.Stop();
        _search.Text = "";
        _search.ItemsSource = null;
        _search.IsSuggestionListOpen = false;
    }

    /// <summary>Ctrl+F: the search box takes the focus; on History, History's own search box does.</summary>
    private void OnFind(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (_page == SettingsPage.History && _search.Text.Trim().Length == 0 && PageHost.Content is HistoryPage history)
            history.FocusSearch();
        else
            _search.Focus(FocusState.Keyboard);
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
        if (page != SettingsPage.Keys) Origin = null;
        SetPage(page switch
        {
            SettingsPage.Home => new HomePage(this, _controller),
            SettingsPage.Keys => new ShortcutPage(this),
            SettingsPage.Recording => new GeneralPage(this, SettingsPage.Recording),
            SettingsPage.Words => new StylePage(this, SettingsPage.Words),
            SettingsPage.Style => new StylePage(this, SettingsPage.Style),
            SettingsPage.AI => new AIProvidersPage(this, _controller),
            SettingsPage.General => new GeneralPage(this, SettingsPage.General),
            SettingsPage.Apps => new AppsPage(this),
            _ => new HistoryPage(this, _controller),
        });
    }

    /// <summary>
    /// Puts <paramref name="page"/> in, the page shown before closed first (<see cref="PageBase.Close"/>): one replaced
    /// before it was loaded gets no Unloaded of its own.
    /// </summary>
    private void SetPage(PageBase? page)
    {
        (PageHost.Content as PageBase)?.Close();
        PageHost.Content = page;
    }

    private void BuildNavigation()
    {
        Nav.MenuItems.Clear();
        // In groups (WO-100, WO-103): Home and History; Dictation under its small label; then AI providers and General,
        // apart by the group gap alone, as macOS separates its groups.
        var number = 0;
        for (var index = 0; index < SettingsPageInfo.Groups.Length; index++)
        {
            var group = SettingsPageInfo.Groups[index];
            if (index > 0) Nav.MenuItems.Add(GroupHeader(SettingsPageInfo.GroupTitle(index)));
            foreach (var page in group)
            {
                var item = new NavigationViewItem
                {
                    Tag = page,
                    Content = page.Title(),
                    // The icon box is 16 px: the 16 px drawing, unscaled; in the page's hue (UpdateNavigationIcons).
                    Icon = Ui.Icon(PageHue.Glyph(page), IconSize.Medium),
                    // Its Ctrl+number in the tooltip (WO-22).
                    KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Auto,
                };
                // Ctrl+1…9 in the sidebar's order: opens the page as a click does, without landing anywhere; on the
                // page already shown, nothing happens (it isn't built again, WO-26).
                var accelerator = new KeyboardAccelerator
                {
                    Key = (Windows.System.VirtualKey)((int)Windows.System.VirtualKey.Number1 + number++),
                    Modifiers = Windows.System.VirtualKeyModifiers.Control,
                };
                accelerator.Invoked += (_, e) =>
                {
                    e.Handled = true;
                    if (!Shows(page)) Navigate(page);
                };
                item.KeyboardAccelerators.Add(accelerator);
                Nav.MenuItems.Add(item);
            }
        }
        var find = L("查找设置", "Find a setting");
        _search.PlaceholderText = find;
        AutomationProperties.SetName(_search, find);
        ClearSearch();
        UpdateNavigationIcons();
        UpdateSetupBadges();
    }

    /// <summary>
    /// The pages' glyphs in their hues (round 9, <see cref="PageHue"/>), as Windows 11 Settings colours its navigation, with
    /// no tile: the selected page's filled and the others regular, as in Fluent apps. Home's in the text colour, as it has
    /// no hue; in high contrast, every glyph in the system's button text colour.
    /// </summary>
    private void UpdateNavigationIcons()
    {
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>())
        {
            if (item is not { Tag: SettingsPage page, Icon: FontIcon icon }) continue;
            Ui.SetGlyph(icon, PageHue.Glyph(page), filled: ReferenceEquals(item, Nav.SelectedItem));
            icon.Foreground = page == SettingsPage.Home && !Brand.HighContrast ? Ui.Primary : PageHue.Brush(page);
        }
    }

    /// <summary>
    /// The status chip at the sidebar's foot (round 9, as on macOS): a capsule 28 tall, the subtle fill, a dot and one line.
    /// An ink dot and "Ready · Right Alt" at rest, amber and "Recording", crimson and "Processing", the warning dot and
    /// "Needs setup" while something stands in the way of a dictation. A click opens Home.
    /// </summary>
    private readonly Button _status;
    private readonly Microsoft.UI.Xaml.Shapes.Ellipse _statusDot;
    private readonly TextBlock _statusText;
    /// <summary>What the chip shows now; it's changed only when this changes (no redraw on an activation or a keystroke).</summary>
    private string? _statusKey;

    private static Button StatusChip(out Microsoft.UI.Xaml.Shapes.Ellipse dot, out TextBlock text)
    {
        dot = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = StatusDot, Height = StatusDot, VerticalAlignment = VerticalAlignment.Center };
        text = Ui.Text("", TextRole.Body, Ui.Secondary);
        text.MaxLines = 1;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.VerticalAlignment = VerticalAlignment.Center;
        return new Button
        {
            Content = TextRow.After(dot, text, Space.S),
            Height = StatusHeight,
            CornerRadius = new CornerRadius(StatusHeight / 2),
            Padding = new Thickness(Space.M, 0, Space.M, 0),
            // 4 above and below (WO-103), as macOS's 4 between the chip and the About line, so the pages fit over it.
            Margin = new Thickness(Space.M, Space.XS, Space.M, Space.XS),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            BorderThickness = new Thickness(0),
            Background = Palette.Theme("SubtleFillColorSecondaryBrush"),
        };
    }

    /// <summary>
    /// A group's label in the sidebar (WO-103), or with no <paramref name="title"/> the gap alone before a group: as macOS's
    /// <c>Section</c> header, small (the Caption role) and secondary, its text on the items' text edge, its row
    /// <see cref="GroupLabelHeight"/> tall with the text at its foot. The header's own template drew the title in 14 px
    /// semibold, in the items' colour, on a 40 px row, so it read as one more page; this one shows its content as given.
    /// </summary>
    private static NavigationViewItemHeader GroupHeader(string? title)
    {
        var header = new NavigationViewItemHeader
        {
            Template = GroupHeaderTemplate,
            Height = title is null ? GroupGap : GroupLabelHeight,
            MinHeight = 0,
        };
        if (title is null) return header;
        var label = Ui.Text(title, TextRole.Caption, Ui.Secondary);
        label.MaxLines = 1;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.VerticalAlignment = VerticalAlignment.Bottom;
        label.Margin = new Thickness(ItemTextInset, 0, Space.M, Space.XS);
        header.Content = label;
        return header;
    }

    /// <summary>A header that shows its content as it is, filling its row (<see cref="GroupHeader"/>).</summary>
    private static ControlTemplate GroupHeaderTemplate => (ControlTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='NavigationViewItemHeader'>" +
        "<ContentPresenter Content='{TemplateBinding Content}' HorizontalAlignment='Stretch' VerticalAlignment='Stretch' />" +
        "</ControlTemplate>");

    /// <summary>A group label's row (WO-103): at most 28, as macOS's section header sits over its items.</summary>
    private const double GroupLabelHeight = 28;
    /// <summary>The gap before a group with no label (WO-103).</summary>
    private const double GroupGap = Space.M;
    /// <summary>
    /// Where an item's text starts, from the pane's edge: the item's 4 px margin, its icon column (the compact pane's 48
    /// less 8) and its content's 4 px margin (the NavigationViewItem template's NavigationViewItemButtonMargin,
    /// SmallerIconWidth and NavigationViewItemContentPresenterMargin).
    /// </summary>
    private const double ItemTextInset = 48;

    /// <summary>
    /// The sidebar's last line (3.0, as on macOS): "OpenTypeless 3.0.0" (open source, MIT, in its tooltip) and three quiet
    /// icon buttons, the project on GitHub, every release and a new issue (<see cref="ProjectLinks"/>).
    /// </summary>
    private static Grid AboutLine()
    {
        var version = Ui.Text($"OpenTypeless {Updater.Shared.CurrentVersion}", TextRole.Caption, Ui.Secondary);
        version.MaxLines = 1;
        version.TextTrimming = TextTrimming.CharacterEllipsis;
        version.VerticalAlignment = VerticalAlignment.Center;
        version.Margin = new Thickness(Space.M, 0, 0, 0);
        ToolTipService.SetToolTip(version, UiLines.OpenSourceLicence);
        var github = new Image { Width = IconSize.Regular, Height = IconSize.Regular, Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform };
        void LoadGitHub()
        {
            var dark = Brand.ThemeOf(github) == ElementTheme.Dark;
            github.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri($"ms-appx:///Assets/Logos/github{(dark ? "-dark" : "")}.png"));
        }
        LoadGitHub();
        github.ActualThemeChanged += (_, _) => LoadGitHub();
        var links = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            // The links touch (each has its own hover square), as on macOS, so the version line keeps its room.
            Spacing = 0,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                AboutLink(github, L("项目主页", "Project page"), L("开源，MIT 许可证", "Open source, MIT licence"), ProjectLinks.Repository),
                AboutLink(Ui.Icon(Glyphs.News, IconSize.Regular, Ui.Secondary), L("所有版本", "All releases"),
                          L("每个版本及其改动", "Every version and what changed"), ProjectLinks.Releases),
                AboutLink(Ui.Icon(Glyphs.Message, IconSize.Regular, Ui.Secondary), L("报告问题", "Report an issue"),
                          L("先在「关于与诊断」里复制诊断信息", "Copy diagnostics first, under About & diagnostics"), ProjectLinks.NewIssue),
            },
        };
        var line = new Grid
        {
            Height = StatusHeight,
            // 8 from the sidebar's foot, as on macOS (WO-103).
            Margin = new Thickness(Space.M, 0, Space.M, Space.S),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        Grid.SetColumn(links, 1);
        line.Children.Add(version);
        line.Children.Add(links);
        return line;
    }

    /// <summary>One of the sidebar's links: an icon on a subtle square under the pointer, its title as the tooltip and Narrator's name.</summary>
    private static Button AboutLink(UIElement icon, string title, string help, Uri url)
    {
        var link = new Button
        {
            Content = icon,
            Width = AboutLinkSide,
            Height = AboutLinkSide,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
            CornerRadius = Card.Radius,
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        link.Click += (_, _) => Updater.OpenInBrowser(url);
        ToolTipService.SetToolTip(link, title + " · " + help);
        AutomationProperties.SetName(link, title);
        AutomationProperties.SetHelpText(link, help);
        return link;
    }

    private const double AboutLinkSide = 24;

    /// <summary>The session's state changed (on any thread): the chip, on the UI thread, unless the window is closing for good.</summary>
    private void OnStateChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        if (!_allowClose) UpdateStatusChip();
    });

    private const double StatusHeight = 28;
    private const double StatusDot = 8;

    /// <summary>Sets the chip's dot and line from the session's state and the setup issues, when they say something new.</summary>
    private void UpdateStatusChip(bool force = false)
    {
        var (text, brush, kind) = _controller.State switch
        {
            SessionPhase.Recording => (L("录音中", "Recording"), Brand.VoiceFillBrush, "recording"),
            SessionPhase.Processing => (L("处理中", "Processing"), Brand.CaretBrush, "processing"),
            _ when SetupIssues.Current(_settings).Count > 0 => (MetaChip.NeedsSetupText, Brand.WarningBrush, "setup"),
            _ => (MetaChip.ReadyText(_settings.Hotkey.DisplayName), Brand.InkBrush, "ready"),
        };
        var key = kind + "\u001F" + text;
        if (!force && key == _statusKey) return;
        _statusKey = key;
        _statusText.Text = text;
        _statusDot.Fill = brush;
        AutomationProperties.SetName(_status, text);
        AutomationProperties.SetLiveSetting(_status, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        ToolTipService.SetToolTip(_status, SettingsPage.Home.Title());
    }

    /// <summary>
    /// A warning dot at the end of each page that fixes what still stands in the way of a dictation (a missing key, or
    /// with on-device recognition its model; microphone permission): the list Home and the tray panel show.
    /// </summary>
    private void UpdateSetupBadges()
    {
        UpdateStatusChip();
        var pages = SetupIssues.Current(_settings).Select(issue => issue.Page).ToHashSet();
        var name = L("需要处理", "Needs attention");
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>())
        {
            if (item.Tag is not SettingsPage page) continue;
            var needed = pages.Contains(page);
            if (needed && item.InfoBadge == null)
            {
                // An InfoBadge with neither a value nor an icon is a dot. The attention style places it as Fluent's, and
                // its own size makes it 8 × 8 as the status chip's dot and macOS' sidebar dot (WO-67: Fluent's 4 px dot
                // was barely visible).
                var badge = new InfoBadge { Background = Brand.WarningBrush };
                if (Palette.Resource<Style?>("AttentionDotInfoBadgeStyle", null) is { } style) badge.Style = style;
                badge.Width = StatusDot;
                badge.Height = StatusDot;
                badge.MinWidth = StatusDot;
                badge.MinHeight = StatusDot;
                badge.CornerRadius = new CornerRadius(StatusDot / 2);
                badge.VerticalAlignment = VerticalAlignment.Center;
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
                SetPage(null);
                Navigate(page);
            }
            UpdateSetupBadges();
        });
    }

    private int Scaled(double dips) => (int)Math.Round(dips * Win32.GetDpiForWindow(Hwnd) / 96.0);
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
