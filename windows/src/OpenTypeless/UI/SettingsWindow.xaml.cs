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

/// <summary>The settings window: a Mica window with a sidebar of six places (WO-217), kept alive while hidden.</summary>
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
        _status = Foot(out _statusDot, out _statusText, out _version);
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
        // One native subscription for the window's life, passed on as a managed event: a page that listened to the
        // AppWindow itself was held from native code by its handler, so every Home left behind stayed (CI, Dec 30).
        AppWindow.Changed += (_, args) => WindowChanged?.Invoke(args);

        _language = Localization.Resolved;
        _settings.PropertyChanged += OnSettingsChanged;
        // Owned timers: one ticking into the window itself would keep a released window alive (OwnedTimer).
        _refresh = OwnedTimer.Create(DispatcherQueue, this, static (window, _) => window.UpdateSetupBadges());
        _refresh.Interval = TimeSpan.FromSeconds(1.5);
        _announce = OwnedTimer.Create(DispatcherQueue, this, static (window, timer) =>
        {
            timer.Stop();
            window.AnnounceResults();
        });
        _announce.Interval = AnnounceDelay;
        _announce.IsRepeating = false;
        BuildNavigation();
        // The status and the version at the sidebar's foot (round 9, WO-217): it follows the session's state as it changes.
        Nav.PaneFooter = _status;
        _status.Click += (_, _) => OpenStatus();
        _status.SizeChanged += (_, _) => FitVersion();
        // A click on the page that's shown already changes no selection; where Modes shows a mode alone its list comes back
        // (WO-177), and the other pages do nothing.
        Nav.ItemInvoked += (_, args) =>
        {
            if (args.InvokedItemContainer is NavigationViewItem { Tag: SettingsPlace place } && _page.Place() == place && PageHost.Content is ShortcutPage keys)
                keys.ShowList();
        };
        _status.ActualThemeChanged += (_, _) => UpdateStatus(force: true);
        _controller.StateChanged += OnStateChanged;

        // Find a setting, in the sidebar under the app's name (WO-22); Ctrl+K gives it the focus (WO-217), and so does Ctrl+F
        // but on History, whose own search box takes it. Ctrl+1…6 open the places (BuildNavigation).
        _search.TextChanged += OnSearchTextChanged;
        _search.QuerySubmitted += OnSearchSubmitted;
        _search.Loaded += (_, _) => WidenSuggestions();
        Sheet.ShapeField(_search);
        Nav.AutoSuggestBox = _search;
        PaintLayer();
        Layer.ActualThemeChanged += (_, _) => PaintLayer();
        if (Content is UIElement root)
        {
            var find = new KeyboardAccelerator { Key = Windows.System.VirtualKey.F, Modifiers = Windows.System.VirtualKeyModifiers.Control };
            find.Invoked += OnFind;
            root.KeyboardAccelerators.Add(find);
            var search = new KeyboardAccelerator { Key = Windows.System.VirtualKey.K, Modifiers = Windows.System.VirtualKeyModifiers.Control };
            search.Invoked += (_, e) =>
            {
                e.Handled = true;
                _search.Focus(FocusState.Keyboard);
            };
            root.KeyboardAccelerators.Add(search);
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

    /// <summary>The window was hidden (closed by the user, or by a step that hides it); App releases it a while later.</summary>
    public event Action? Hidden;

    /// <summary>The AppWindow changed (shown, hidden, minimised, moved): for pages, which mustn't listen to it themselves.</summary>
    public event Action<Microsoft.UI.Windowing.AppWindowChangedEventArgs>? WindowChanged;

    public void Hide()
    {
        Hidden?.Invoke();
        _refresh.Stop();
        AppWindow.Hide();
        _pageRequest++; // a page a click asked for just before isn't built for a hidden window
        SetPage(null); // lets pages stop timers and recorders, like SwiftUI's onDisappear
        ModelLists.Forget();
        ClearSearch();
    }

    public void CloseForExit()
    {
        // A tick after Close would change the sidebar of a torn-down window (E_UNEXPECTED, and the process ends).
        _refresh.Stop();
        _announce.Stop();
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
        var item = Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => i.Tag is SettingsPlace place && place == page.Place());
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
        Landing = anchor;
        try
        {
            if (!Shows(anchor.Page)) Navigate(anchor.Page);
        }
        finally
        {
            Landing = null;
        }
        (PageHost.Content as PageBase)?.Land(anchor, hold: UISnapshots.Active);
    }

    /// <summary>Lands as <see cref="Land(SettingsAnchor)"/> does: no page has a way back since Modes is one view (WO-216). For Home's tiles.</summary>
    public void Land(SettingsAnchor anchor, SettingsAnchor returningTo) => Land(anchor);

    /// <summary>History, shown already, on the dictation <paramref name="record"/>, its comparison open (WO-219).</summary>
    public void ShowInHistory(string record) => (PageHost.Content as HistoryPage)?.OpenEntry(record);

    /// <summary>Opens History with <paramref name="text"/> in its own search (<see cref="HistoryPage.Find"/>).</summary>
    internal void SearchHistory(string text)
    {
        if (!Shows(SettingsPage.History)) Navigate(SettingsPage.History);
        (PageHost.Content as HistoryPage)?.Find(text);
    }

    /// <summary>The landing a page is being built for, so Modes opens on the mode it's on rather than on another first.</summary>
    internal SettingsAnchor? Landing { get; private set; }

    /// <summary>The page shown (UIMeasure).</summary>
    internal PageBase? Page => PageHost.Content as PageBase;

    /// <summary>Whether <paramref name="page"/> is the page selected and shown now, built and in the window.</summary>
    private bool Shows(SettingsPage page) => PageHost.Content is PageBase shown && shown.PageId == _page && shown.Holds(page);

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
        // The page's glyph, quiet as the sidebar's (WO-217); a place of one page has the sidebar's own.
        var icon = Ui.Icon(page.IsTab() && page != SettingsPage.Words ? PageHue.Glyph(page) : page.Place().Glyph(), IconSize.Medium, Ui.Secondary);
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

    /// <summary>The sheet the pages stand on (4.10): every page's ground, with a hairline and a rounded corner where it meets the title bar and the sidebar.</summary>
    private void PaintLayer()
    {
        Layer.Background = Sheet.PageBrush;
        Layer.BorderBrush = Sheet.PanelBorderBrush;
        Layer.BorderThickness = new Thickness(1, 1, 0, 0);
        Layer.CornerRadius = new CornerRadius(Radius.Overlay, 0, 0, 0);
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
        if (args.SelectedItem is NavigationViewItem { Tag: SettingsPlace place })
        {
            // A click opens the place's first tab; Navigate has set the page already.
            if (_page.Place() != place) _page = place.Pages()[0];
            var page = _page;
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

    /// <summary>The room a page has now (0 before the window is first laid out).</summary>
    internal double PageWidth => PageHost.ActualWidth;

    private void ShowPage(SettingsPage page)
    {
        _pageRequest++;
        ShowHead(page);
        SetPage(page switch
        {
            SettingsPage.Home => new HomePage(this, _controller),
            SettingsPage.Modes => new ShortcutPage(this),
            SettingsPage.Recording => new GeneralPage(this, SettingsPage.Recording),
            SettingsPage.Words => new StylePage(this, SettingsPage.Words),
            SettingsPage.You => new StylePage(this, SettingsPage.You),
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

    /// <summary>The pages that fix what still stands in the way of a dictation, as <see cref="UpdateSetupBadges"/> last found them.</summary>
    private HashSet<SettingsPage> _attention = [];

    /// <summary>
    /// The head with the place's tabs over <paramref name="page"/> (<see cref="PlaceHead"/>), none for a place of one page. The
    /// head of the place shown already stays, so the tab clicked keeps the focus.
    /// </summary>
    private void ShowHead(SettingsPage page)
    {
        if (!page.IsTab())
        {
            HeadHost.Content = null;
            return;
        }
        if (HeadHost.Content is not PlaceHead head || head.Place != page.Place())
        {
            head = new PlaceHead(page.Place(), Navigate);
            HeadHost.Content = head;
        }
        head.Show(page, _attention);
    }

    private void BuildNavigation()
    {
        Nav.MenuItems.Clear();
        HeadHost.Content = null; // in another language, its next page makes it again
        var number = 0;
        foreach (var place in SettingsPlaceInfo.All)
        {
            var item = new NavigationViewItem
            {
                Tag = place,
                Content = place.Title(),
                // The icon box is 16 px: the 16 px drawing, unscaled (UpdateNavigationIcons).
                Icon = Ui.Icon(place.Glyph(), IconSize.Medium),
                // Its Ctrl+number in the tooltip (WO-22).
                KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Auto,
            };
            // Ctrl+1…6 in the sidebar's order: opens the place as a click does, without landing anywhere; on the place
            // already shown, nothing happens (its page isn't built again, WO-26).
            var accelerator = new KeyboardAccelerator
            {
                Key = (Windows.System.VirtualKey)((int)Windows.System.VirtualKey.Number1 + number++),
                Modifiers = Windows.System.VirtualKeyModifiers.Control,
            };
            accelerator.Invoked += (_, e) =>
            {
                e.Handled = true;
                if (_page.Place() != place || !Shows(_page)) Navigate(place.Pages()[0]);
            };
            item.KeyboardAccelerators.Add(accelerator);
            Nav.MenuItems.Add(item);
        }
        // Its shortcut in the empty box, as macOS shows ⌘K at its end (WO-217).
        _search.PlaceholderText = L("搜索", "Search") + " · Ctrl+K";
        AutomationProperties.SetName(_search, L("查找设置", "Find a setting"));
        ClearSearch();
        UpdateNavigationIcons();
        UpdateSetupBadges();
    }

    /// <summary>
    /// The places' glyphs (WO-217): quiet, with no hue of their own, since amber and crimson say what's said and what's
    /// written; the chosen place's filled and in the text colour, the others regular and secondary, as in Fluent apps.
    /// </summary>
    private void UpdateNavigationIcons()
    {
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>())
        {
            if (item is not { Tag: SettingsPlace place, Icon: FontIcon icon }) continue;
            var chosen = ReferenceEquals(item, Nav.SelectedItem);
            Ui.SetGlyph(icon, place.Glyph(), filled: chosen);
            icon.Foreground = chosen ? Ui.Primary : Ui.Secondary;
        }
    }

    /// <summary>
    /// The sidebar's foot (WO-217, where the status chip and the About line were): a dot, the state and the version on one
    /// line. An ink dot and "Ready · Right Alt" at rest, amber and "Recording", crimson and "Processing", the warning dot and
    /// "Needs setup" while something stands in the way of a dictation, which a click leads to then; otherwise it opens Home.
    /// The app's mark is in the title bar; the project's links are on General, in About &amp; diagnostics.
    /// </summary>
    private readonly Button _status;
    private readonly Microsoft.UI.Xaml.Shapes.Ellipse _statusDot;
    private readonly TextBlock _statusText;
    private readonly TextBlock _version;
    /// <summary>What the foot shows now; it's changed only when this changes (no redraw on an activation or a keystroke).</summary>
    private string? _statusKey;

    private static Button Foot(out Microsoft.UI.Xaml.Shapes.Ellipse dot, out TextBlock text, out TextBlock version)
    {
        dot = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = StatusDot, Height = StatusDot, VerticalAlignment = VerticalAlignment.Center };
        text = Ui.Text("", TextRole.Caption, Ui.Secondary);
        text.MaxLines = 1;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.VerticalAlignment = VerticalAlignment.Center;
        version = Ui.Text(Updater.Shared.CurrentVersion.ToString(), TextRole.Caption, Ui.Secondary);
        version.MaxLines = 1;
        version.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(text, 1);
        Grid.SetColumn(version, 2);
        return new Button
        {
            Content = new Grid
            {
                ColumnSpacing = Space.S,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                    new ColumnDefinition { Width = GridLength.Auto },
                },
                Children = { dot, text, version },
            },
            Height = FootHeight,
            CornerRadius = Card.Radius,
            Padding = new Thickness(FootPadding, 0, FootPadding, 0),
            // 8 from the sidebar's foot, as on macOS (WO-103).
            Margin = new Thickness(Space.S, Space.XS, Space.S, Space.S),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            BorderThickness = new Thickness(0),
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
    }

    /// <summary>The version stands beside the state only where both fit whole: a long state ("Configuration requise") has the line.</summary>
    private void FitVersion()
    {
        var room = _status.ActualWidth - 2 * FootPadding;
        if (room <= 0) return;
        double Width(string text)
        {
            var probe = Ui.Text(text, TextRole.Caption);
            probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            return Math.Ceiling(probe.DesiredSize.Width);
        }
        var fits = StatusDot + Space.S + Width(_statusText.Text) + Space.S + Width(_version.Text) <= room;
        var visibility = fits ? Visibility.Visible : Visibility.Collapsed;
        if (_version.Visibility != visibility) _version.Visibility = visibility;
    }

    /// <summary>A click on the foot: to what still stands in the way of a dictation, else to Home.</summary>
    private void OpenStatus()
    {
        if (SetupIssues.Current(_settings) is [var issue, ..])
        {
            if (SetupIssues.Anchor(_settings, issue.Page) is { } anchor) Land(anchor);
            else if (!Shows(issue.Page)) Navigate(issue.Page);
        }
        else if (!Shows(SettingsPage.Home)) Navigate(SettingsPage.Home);
    }

    /// <summary>The session's state changed (on any thread): the foot, on the UI thread, unless the window is closing for good.</summary>
    private void OnStateChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        if (!_allowClose) UpdateStatus();
    });

    private const double FootHeight = 32;
    private const double FootPadding = Space.M;
    private const double StatusDot = 8;

    /// <summary>Sets the foot's dot and line from the session's state and the setup issues, when they say something new.</summary>
    private void UpdateStatus(bool force = false)
    {
        var (text, brush, kind) = _controller.State switch
        {
            SessionPhase.Recording => (L("录音中", "Recording"), Brand.VoiceFillBrush, "recording"),
            SessionPhase.Processing => (L("处理中", "Processing"), Brand.CaretBrush, "processing"),
            _ when SetupIssues.Current(_settings).Count > 0 => (MetaChip.NeedsSetupText, Brand.WarningFillBrush, "setup"),
            _ => (MetaChip.ReadyText(_settings.Hotkey.DisplayName), Brand.InkBrush, "ready"),
        };
        var key = kind + "\u001F" + text;
        if (!force && key == _statusKey) return;
        _statusKey = key;
        _statusText.Text = text;
        _statusDot.Fill = brush;
        AutomationProperties.SetName(_status, text);
        AutomationProperties.SetLiveSetting(_status, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        AutomationProperties.SetHelpText(_status, $"OpenTypeless {_version.Text}");
        ToolTipService.SetToolTip(_status, $"OpenTypeless {_version.Text} · {UiLines.OpenSourceLicence}");
        FitVersion();
    }

    /// <summary>
    /// A warning dot at the end of each place, and on each of its tabs, with the page that fixes what still stands in the way of a dictation (a missing key, or
    /// with on-device recognition its model; microphone permission): the list Home and the tray panel show.
    /// </summary>
    private void UpdateSetupBadges()
    {
        UpdateStatus();
        _attention = SetupIssues.Current(_settings).Select(issue => issue.Page).ToHashSet();
        if (HeadHost.Content is PlaceHead head) head.Show(_page, _attention);
        var name = L("需要处理", "Needs attention");
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>())
        {
            if (item.Tag is not SettingsPlace place) continue;
            var needed = _attention.Any(page => page.Place() == place);
            if (needed && item.InfoBadge == null)
            {
                // An InfoBadge with neither a value nor an icon is a dot. The attention style places it as Fluent's, and
                // its own size makes it 8 × 8 as the foot's dot and macOS' sidebar dot (WO-67: Fluent's 4 px dot
                // was barely visible).
                var badge = new InfoBadge { Background = Brand.WarningFillBrush };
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
