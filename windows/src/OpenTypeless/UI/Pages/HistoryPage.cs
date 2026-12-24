using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Shapes;
using OpenTypeless.Audio;
using OpenTypeless.Input;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole, icons an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

/// <summary>
/// Every dictation, on the quiet sheet's page (round 11 §4: its colours, its plain title and type, hairlines for cards).
/// The head: the title with its "?", Export and Transcribe File… at its end (also by dropping files on the page). Under it
/// two panes: the list, newest first and grouped by day under quiet day labels, each entry its text over a line of its
/// time and length, a hairline on top of each, under a search box, with how many dictations there are, how much room they
/// take and how long recordings are kept at its foot; and, past a hairline, the selected dictation: its date and facts,
/// its text, and its actions on a bar floating over the text. The page keeps the sheets' column (round 11a) but in a wide
/// window (WO-99), and filter chips under the search show one kind (WO-99). As macOS.
/// </summary>
public sealed class HistoryPage : PageBase
{
    /// <summary>
    /// The list's share of the panes (after the 16 between them), and the narrowest and widest it gets (round 9: 320 wide,
    /// down to 240 in a narrow window), the same on macOS.
    /// </summary>
    private const double ListShare = 0.36, MinListWidth = 240, MaxListWidth = 320;
    /// <summary>
    /// History's width (WO-99): in a window wider than <see cref="WideWindow"/> the page drops the sheets' frame, the list
    /// is <see cref="WideListWidth"/> and the detail the rest, its text at most <see cref="DetailTextWidth"/> wide. As macOS.
    /// </summary>
    internal const double WideWindow = 1300;
    private const double WideListWidth = 340, DetailTextWidth = 760;
    /// <summary>The detail's column with its padding: the text at most <see cref="DetailTextWidth"/> wide.</summary>
    private const double DetailColumn = DetailTextWidth + 2 * Space.L;
    /// <summary>A filter chip's height (WO-99), as macOS.</summary>
    private const double ChipHeight = 24;
    /// <summary>The list's foot: how much room History takes and how long recordings are kept.</summary>
    private const double FooterHeight = 36;
    /// <summary>A list row's least height.</summary>
    private const double RowHeight = 56;
    /// <summary>Room under the detail's text for the floating action bar, so the last line can scroll clear of it.</summary>
    private const double BarClearance = 80;
    /// <summary>The floating bar's band at the detail's foot (its 40 and the 16 under it), solid page under the fade, so
    /// rows beside the narrower bar don't show at full contrast (round 11b).</summary>
    private const double BarBand = 56;
    /// <summary>How tall the fade over the detail's foot is, and the list's, as on macOS.</summary>
    private const double DetailFade = 24, ListFade = 16;

    /// <summary>
    /// A fade into the sheet's page, <paramref name="height"/> tall at the foot of what it's laid over, so text ends in it
    /// rather than mid-glyph at an edge (round 9c and 11a, as macOS's masks). Drawn again when the theme changes.
    /// </summary>
    private static Rectangle PageFade(double height, double solid = 0)
    {
        var fade = new Rectangle { Height = height + solid, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false };
        void Paint()
        {
            var page = Brand.Of(Sheet.Page, Brand.ThemeOf(fade));
            fade.Fill = new Microsoft.UI.Xaml.Media.LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0),
                EndPoint = new Windows.Foundation.Point(0, 1),
                GradientStops =
                {
                    new Microsoft.UI.Xaml.Media.GradientStop { Color = Windows.UI.Color.FromArgb(0, page.R, page.G, page.B), Offset = 0 },
                    new Microsoft.UI.Xaml.Media.GradientStop { Color = page, Offset = height / (height + solid) },
                    new Microsoft.UI.Xaml.Media.GradientStop { Color = page, Offset = 1 },
                },
            };
        }
        fade.Loaded += (_, _) => Paint();
        fade.ActualThemeChanged += (_, _) => Paint();
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(fade, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return fade;
    }

    /// <summary>The list's width for panes <paramref name="width"/> wide: 36 % of what the 16 between them leaves, within 240 and 320.</summary>
    internal static double ListWidth(double width) => Math.Clamp(Math.Round((width - Space.L) * ListShare), MinListWidth, MaxListWidth);

    /// <summary>
    /// The panes for <paramref name="width"/> (WO-114, <see cref="HistoryPaneLayout"/>): the list narrowed to 220 where
    /// the detail would be under 360, or the two one at a time where it still would.
    /// </summary>
    internal static HistoryPaneLayout.Panes PanesFor(double width, bool wide) => HistoryPaneLayout.For(width, wide);

    /// <summary>The list's width for panes <paramref name="width"/> wide, in a wide window (WO-99) or not.</summary>
    internal static double ListWidth(double width, bool wide) => wide ? WideListWidth : ListWidth(width);

    /// <summary>The page is in a window wider than <see cref="WideWindow"/> (WO-99).</summary>
    private bool Wide => XamlRoot is { } root && root.Size.Width > WideWindow;

    private readonly HistoryStore _history = HistoryStore.Shared;
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SettingsWindow _window;
    private readonly SessionController _controller;
    /// <summary>Its icon and "Export" (round 9: labelled).</summary>
    private readonly DropDownButton _export = new();
    private readonly FontIcon _exportIcon = Ui.Icon(Glyphs.Export, IconSize.Regular);
    private bool _exporting;
    private readonly FileTranscriber _files;
    private readonly AutoSuggestBox _search = new()
    {
        PlaceholderText = L("搜索听写内容", "Search dictations"),
        QueryIcon = Ui.Icon(Glyphs.Search, 12),
        Margin = new Thickness(0, 0, 0, Space.S), // on the title's edge, as the hairlines under it (round 11a), as on macOS
        CornerRadius = new CornerRadius(Sheet.ControlRadius),
    };
    /// <summary>How many dictations there are and how much room History takes ("128 dictations · 90 KB"), at the list's foot.</summary>
    private readonly TextBlock _storage = Ui.Text("…", TextRole.Detail, Sheet.SecondaryBrush);
    /// <summary>How much room History takes ("90 KB"), once it's been measured.</summary>
    private string _size = "…";
    /// <summary>"Recordings: 1 month" at the end of the list's foot, opening the choices.</summary>
    private readonly TextBlock _retention = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
    /// <summary>The waveform before "1 month" in the foot's short form, which keeps the subject (WO-52).</summary>
    private readonly FontIcon _retentionIcon = Ui.Icon(Glyphs.Speech, IconSize.Small, Sheet.SecondaryBrush);
    private readonly ContentControl _content = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };
    private readonly DispatcherQueueTimer _searchDelay;
    /// <summary>
    /// The search's index (WO-56), or its build: each build starts from the one before it, off the UI thread, so only what
    /// changed is folded again, and a search runs over it off the UI thread too.
    /// </summary>
    private Task<HistorySearchIndex> _indexing = Task.FromResult(HistorySearchIndex.Empty);
    /// <summary>The IDs of the dictations the search found; null while the box is empty (or before the first search answers).</summary>
    private HashSet<string>? _matches;
    /// <summary>Counts the searches, so one that answers after a newer one started is dropped.</summary>
    private int _searchGeneration;
    private bool _closed;
    /// <summary>
    /// The list is bound to <see cref="_entries"/> and updated in place, so only the rows on screen exist, a new or
    /// changed dictation redraws just its row, and the list keeps its scroll position and selection.
    /// </summary>
    private readonly ListView _list;
    private ObservableCollection<Entry> _entries = [];
    private readonly Border _listHost = new();
    private readonly TextBlock _noMatches = Ui.Text(L("没有匹配的听写", "No matching dictations"), TextRole.RowTitle, Sheet.SecondaryBrush);
    /// <summary>The filter chip chosen under the search box (WO-99); null for All. A snapshot can open on one.</summary>
    private HistoryKind? _kindFilter = UISnapshots.HistoryKindFilter;
    /// <summary>How many records of each kind there are, counted at each change of the history (WO-99).</summary>
    /// <summary>What the list shows, worked out once per change of the records, the search's finds or the chip (WO-109).</summary>
    private readonly HistoryListMemo<DictationRecord> _memo = new(r => r.Id, r => r.Kind);
    /// <summary>The filter chips under the search box (WO-99), built again when the kinds or the chosen one change.</summary>
    private readonly ChipPanel _chips = new() { Spacing = Space.XS, LineSpacing = Space.XS, Margin = new Thickness(0, 0, 0, Space.S) };
    /// <summary>What the chips were built for, so they're only built again when that changes.</summary>
    private string? _chipsShown;
    /// <summary>The page's frame (the sheets' column, InstallHead), which a wide window lets go of (WO-99).</summary>
    private Grid? _frame;
    /// <summary>
    /// One dictation's detail crossfades into the next's (WO-20): a content transition with no offset, so opacity only.
    /// The same dictation rebuilt (its status moved on) and Animation effects off swap at once (<see cref="ShowDetail"/>).
    /// </summary>
    private readonly ContentControl _detailHost = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
        ContentTransitions = new Microsoft.UI.Xaml.Media.Animation.TransitionCollection
        {
            new Microsoft.UI.Xaml.Media.Animation.ContentThemeTransition { HorizontalOffset = 0, VerticalOffset = 0 },
        },
    };
    /// <summary>The dictation <see cref="_detailHost"/> shows, to crossfade only when another one comes in.</summary>
    private string? _detailId;
    /// <summary>
    /// The list and the detail side by side, 16 apart, no card round them; the head above is built once, so typing in the
    /// search box survives new dictations arriving.
    /// </summary>
    private readonly Grid _panes = new() { ColumnSpacing = Space.L };
    /// <summary>The list's pane (the search, the chips, the list and its foot), which gives way to the detail in a narrow window (WO-114).</summary>
    private readonly Grid _listPane = new();
    /// <summary>The panes as the page's width last laid them out (WO-114).</summary>
    private HistoryPaneLayout.Panes _layout = new(MaxListWidth, false, false);
    /// <summary>
    /// While the list and the detail go one at a time (WO-114), whether the detail is the one shown: a row clicked shows
    /// it, "‹ History", Esc or Alt+Left the list again. A snapshot shows the detail.
    /// </summary>
    // A snapshot opens on the detail at the minimum size, as a click on an entry does; narrow-en-history-list.png (WO-125)
    // on the list.
    private bool _detailAlone = UISnapshots.Active && !UISnapshots.HistoryListAlone;
    /// <summary>"‹ History" at the detail's top-left while it's shown alone (WO-114).</summary>
    private readonly HyperlinkButton _back = new() { Padding = new Thickness(0), MinHeight = 0, Visibility = Visibility.Collapsed };
    /// <summary>
    /// Puts the shown detail's action bar under its text (true: narrowed or one at a time, WO-114, so it never covers the
    /// text) or floating over the text's foot (false, as at the default and wide sizes). Set by each detail built.
    /// </summary>
    private Action<bool>? _dockBar;
    /// <summary>The selected dictation, with no card round it (round 11): a hairline down its left edge parts it from the list.</summary>
    private readonly Border _detailCard = new() { BorderBrush = Sheet.HairlineBrush, BorderThickness = new Thickness(1, 0, 0, 0) };
    /// <summary>Set while the page itself changes the list, whose selection changes then aren't the user's.</summary>
    private bool _syncing;
    /// <summary>
    /// "Deleted dictation · Undo" just above the detail's floating bar while the last delete can be undone (WO-69), in
    /// the bar's acrylic; the empty state builds its own (<see cref="UndoBar"/>).
    /// </summary>
    private readonly Border _undoBar;
    /// <summary>The bar's Undo, the app's one look (WO-78): "Deleted dictation", or "Deleted 3 dictations" while several can come back (WO-79).</summary>
    private readonly UndoNote _undoNote;
    /// <summary>A dialog is open (one at a time: a second ShowAsync while one is open would throw).</summary>
    private bool _confirming;
    private string? _selection;
    /// <summary>The dictation opened from the capsule's note (WO-219): its comparison is open, whatever was left closed, until another is shown.</summary>
    private string? _opened;
    /// <summary>What the detail was built from, so it's only rebuilt when that changes.</summary>
    private (DictationRecord? Record, bool HasAudio, bool Idle, FileTranscription.Progress? Progress)? _shownDetail;
    /// <summary>The detail's progress line and bar while its file is under way, moved on in place as the file gets further.</summary>
    private (TextBlock Label, ProgressBar Bar)? _detailProgress;
    /// <summary>
    /// What clean-up changed in each dictation shown, by record: compared off the UI thread the first time it's shown and
    /// kept while the page is open, with the texts it was compared for (a retry can change them and keep the ID). Null
    /// segments: too long to compare.
    /// </summary>
    private readonly Dictionary<string, (string Raw, string Cleaned, Task<Compared?> Result)> _comparisons = [];

    /// <summary>Ctrl+F on History (WO-22): its own search box takes the keyboard focus, rather than the settings search.</summary>
    public void FocusSearch() => _search.Focus(FocusState.Keyboard);

    public HistoryPage(SettingsWindow window, SessionController controller)
        : base(SettingsPage.History, help: L("每次听写都会保存，失败的可以重试", "Every dictation is saved; failed ones can be retried"), scrolls: false, formWidth: false)
    {
        _window = window;
        _controller = controller;
        _files = controller.Files;
        // The sheet's control colours (round 11): its buttons, pop-ups and the search box filled and borderless, before
        // they're laid out. (History isn't a settings sheet, so the page itself doesn't add them.)
        if (Sheet.PageResources() is { } sheet) Resources.MergedDictionaries.Add(sheet);
        _list = new ListView
        {
            SelectionMode = ListViewSelectionMode.Single,
            // At the end, room for the last entry to clear the fade at the list's foot.
            Padding = new Thickness(0, 4, 0, Space.L),
            // An empty holder; each row's content is filled in when it comes on screen (OnContainerContentChanging).
            ItemTemplate = (DataTemplate)XamlReader.Load(
                "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><Border/></DataTemplate>"),
        };
        _list.ContainerContentChanging += OnContainerContentChanging;
        _list.SelectionChanged += OnSelectionChanged;
        InstallListKeys();
        InstallUndoKeys();
        InstallChangeKeys();
        // The selected entry on the control's fill (round 11), no card; its corners are set on each row.
        var selectedFill = Sheet.ControlFillBrush;
        _list.Resources["ListViewItemBackgroundSelected"] = selectedFill;
        _list.Resources["ListViewItemBackgroundSelectedPointerOver"] = selectedFill;
        _list.Resources["ListViewItemBackgroundSelectedPressed"] = selectedFill;
        // The list 12 past the column on each side: an entry's fill, which the item draws 4 inside it, then reaches 8
        // past the hairlines, which stand on the title's edge (round 11a, as a sheet's landed row; RowInset).
        _list.Margin = new Thickness(-RowInset, 0, -RowInset, 0);
        _noMatches.HorizontalAlignment = HorizontalAlignment.Center;
        _noMatches.VerticalAlignment = VerticalAlignment.Center;
        var listPane = _listPane;
        listPane.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        listPane.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        listPane.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        listPane.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        listPane.Children.Add(_search);
        // The filter chips under the search box (WO-99).
        Grid.SetRow(_chips, 1);
        listPane.Children.Add(_chips);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_chips, L("按类型筛选", "Filter by kind"));
        Grid.SetRow(_listHost, 2);
        listPane.Children.Add(_listHost);
        // The entries fade out over the list's last 16 px rather than end mid-line at the foot's hairline (round 11a), over
        // the whole list, its fill's 12 past the column too.
        var listFade = PageFade(ListFade);
        listFade.Margin = new Thickness(-RowInset, 0, -RowInset, 0);
        Grid.SetRow(listFade, 2);
        listPane.Children.Add(listFade);
        var footer = Footer();
        Grid.SetRow(footer, 3);
        listPane.Children.Add(footer);
        _undoBar = UndoBar(out _undoNote);
        // Over the detail's bar (its 40 and the 16 under it) and 8 above it.
        _undoBar.Margin = new Thickness(Space.L, 0, Space.L, BarBand + Space.S);
        // "‹ History" over the detail while it's shown alone (WO-114); the detail and its Undo under it.
        _back.Content = Ui.Text("‹\u00A0" + SettingsPage.History.Title(), TextRole.Body, Sheet.SecondaryBrush);
        _back.Margin = new Thickness(Space.L, Space.S, Space.L, 0);
        _back.HorizontalAlignment = HorizontalAlignment.Left;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_back, SettingsPage.History.Title());
        _back.Click += (_, _) => ShowList();
        var detailBody = new Grid { Children = { _detailHost, _undoBar } };
        Grid.SetRow(detailBody, 1);
        var detailPane = new Grid { Children = { _back, detailBody } };
        detailPane.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        detailPane.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _detailCard.Child = detailPane;
        RefreshUndo();
        _panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(MaxListWidth) });
        _panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _panes.Children.Add(listPane);
        Grid.SetColumn(_detailCard, 1);
        _panes.Children.Add(_detailCard);
        // The list follows the panes' width (only the columns change, not the panes, so this doesn't loop, and only where the
        // layout is another, WO-197): narrowed, or
        // one at a time with the detail, where the detail would be too narrow to read (WO-114).
        _panes.SizeChanged += (_, e) => ApplyPanes(e.NewSize.Width);
        // One at a time, a click on a row shows its detail; Esc or Alt+Left (or the mouse's Back) shows the list again.
        _list.Tapped += (_, e) =>
        {
            if (_layout.OneAtATime && e.OriginalSource is DependencyObject source && IsInEntry(source)) ShowDetailAlone();
        };
        KeyDown += (_, e) =>
        {
            if (!_layout.OneAtATime || !_detailAlone) return;
            if (e.Key is Windows.System.VirtualKey.Escape or Windows.System.VirtualKey.GoBack)
            {
                ShowList();
                e.Handled = true;
            }
        };
        var back = new Microsoft.UI.Xaml.Input.KeyboardAccelerator
        {
            Key = Windows.System.VirtualKey.Left,
            Modifiers = Windows.System.VirtualKeyModifiers.Menu,
        };
        back.Invoked += (_, e) =>
        {
            if (!_layout.OneAtATime || !_detailAlone) return;
            ShowList();
            e.Handled = true;
        };
        KeyboardAccelerators.Add(back);
        // A wide window lets go of the sheets' frame (WO-99); the page's own size follows the window's, not the frame's,
        // so this doesn't loop.
        SizeChanged += (_, _) => FitWidth();

        InstallHead();
        Fill.Children.Add(_content);
        // A new search rebuilds the whole list, so a burst of typing does that once, when it pauses (WO-56: 120 ms, as on macOS).
        _searchDelay = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _searchDelay.Interval = TimeSpan.FromMilliseconds(120);
        _searchDelay.IsRepeating = false;
        _searchDelay.Tick += (_, _) => _ = RunSearch(rebuild: true);
        _search.TextChanged += (_, _) =>
        {
            _searchDelay.Stop();
            _searchDelay.Start();
        };
        // Esc in the search box clears it and gives the keyboard back to the list (WO-69), as on macOS.
        _search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Escape) return;
            _search.Text = "";
            FocusSelectedEntry();
            e.Handled = true;
        };
        _history.Changed += OnHistoryChanged;
        _files.Changed += Update;
        // Audio and video files dropped anywhere on the page are offered for transcribing.
        AllowDrop = true;
        // A background (the sheet's page, InstallHead), so a drop over the page's empty space reaches it too.
        if (Content is Panel { Background: null } root) root.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        DragOver += OnDragOver;
        Drop += OnDrop;
        Reindex();
        Render();
    }

    protected override void OnClosed()
    {
        _closed = true;
        _searchDelay.Stop();
        RecordingPlayer.Shared.Stop();
        _history.Changed -= OnHistoryChanged;
        _files.Changed -= Update;
    }

    private void OnHistoryChanged()
    {
        RefreshUndo();
        Reindex();
        Update();
        // A search finds the new and changed dictations at once, without the pause.
        if (_search.Text.Trim().Length > 0) _ = RunSearch(rebuild: false);
        RefreshStorage();
    }

    // MARK: Head

    /// <summary>What the page is for, behind the title's "?".</summary>
    private static string Help => L("每次听写都会保存，失败的可以重试", "Every dictation is saved; failed ones can be retried");

    /// <summary>
    /// The sheets' page frame (round 11a): at most as wide as theirs, centred; in it the sheet's measures (round 11 §1),
    /// 40 in from the sides, the title 8 under the title bar and 28 over the list; the head in place of the plain title
    /// row; and the sheet's page colour behind the whole content area.
    /// </summary>
    private void InstallHead()
    {
        RefreshStorage();
        if (Content is not Grid root) return;
        // The sheets' frame (round 11a): at most the column and its two margins, centred, so History's title stands where
        // every settings page's does at every width (PageBase.SheetFrameWidth).
        root.MaxWidth = SheetFrameWidth;
        _frame = root;
        root.Padding = new Thickness(Sheet.Padding, Sheet.TitleTop, Sheet.Padding, 28);
        root.RowSpacing = Sheet.TitleBottom;
        if (root.Children.Count > 0 && root.Children[0] is FrameworkElement title && Grid.GetRow(title) == 0) root.Children.Remove(title);
        root.Children.Insert(0, Head());
        Content = null;
        Content = new Grid { Background = Sheet.PageBrush, Children = { root } };
    }

    /// <summary>
    /// In a window wider than <see cref="WideWindow"/> (WO-99) History takes the whole width, as Mail and Outlook do: the
    /// sheets' frame goes, the list is <see cref="WideListWidth"/> and the detail takes the rest. Narrow and default
    /// sizes keep the frame.
    /// </summary>
    private void FitWidth()
    {
        if (_frame is not { } frame) return;
        var wide = Wide;
        var maxWidth = wide ? double.PositiveInfinity : SheetFrameWidth;
        // The panes' width follows, and their SizeChanged the list's column (ShowPanes).
        if (frame.MaxWidth != maxWidth) frame.MaxWidth = maxWidth;
    }

    /// <summary>
    /// The head, as a sheet's title row (round 11 §1): the title in <see cref="TextRole.PageTitle"/> with its "?", Export
    /// and Transcribe File… at its end as the sheet's filled buttons. While History is empty only Transcribe File… shows:
    /// there's nothing to export. How many dictations there are is at the list's foot.
    /// </summary>
    private Grid Head()
    {
        var title = Ui.Text(SettingsPage.History.Title(), TextRole.PageTitle, Sheet.PrimaryBrush);
        title.MaxLines = 1;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        var left = TextRow.Before(title, new HelpTip(Help, SettingsPage.History.Title()) { VerticalAlignment = VerticalAlignment.Center }, Space.S);
        left.VerticalAlignment = VerticalAlignment.Center;
        var export = ExportButton();
        var transcribe = _headTranscribe = TranscribeButton();
        Sheet.Shape(export);
        Sheet.Shape(transcribe);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, VerticalAlignment = VerticalAlignment.Center,
            Children = { export, transcribe },
        };
        Grid.SetColumn(actions, 1);
        return new Grid
        {
            MinHeight = Space.XXL,
            ColumnSpacing = Space.M,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { left, actions },
        };
    }

    /// <summary>"128 dictations · 90 KB" at the list's foot (round 11: the count moved there from under the title).</summary>
    private void UpdateSubtitle()
    {
        var count = _history.Records.Count;
        // What the list shows (WO-99): the search's finds under the chip that's on.
        // The size is all of History's: under a chip or a search it says so ("3 edits · 111 KB in all", WO-104).
        var shown = Shown;
        var size = shown.IsFiltered ? L($"共 {_size}", $"{_size} in all") : _size;
        _storage.Text = count > 0 ? $"{CountLine(shown)} · {size}" : _size;
        FitFooter();
    }

    /// <summary>
    /// The foot's count of what the list shows (WO-99): under a chip, that kind's own words ("3 edits", "2 files"); under
    /// All, Dictations or Questions, <see cref="CountLine(int, int)"/>. From the counts kept with the list (WO-109), not by
    /// going over the records again. As macOS.
    /// </summary>
    internal static string CountLine(HistoryListMemo<DictationRecord>.Shown shown)
    {
        var count = shown.Records.Count;
        var n = UsageFormat.Count(count);
        return shown.Kind switch
        {
            HistoryKind.Edit => count == 1 ? L("1 次编辑", "1 edit") : L($"{n} 次编辑", $"{n} edits"),
            HistoryKind.Translation => count == 1 ? L("1 条翻译", "1 translation") : L($"{n} 条翻译", $"{n} translations"),
            HistoryKind.File => count == 1 ? L("1 个文件", "1 file") : L($"{n} 个文件", $"{n} files"),
            _ => CountLine(count, shown.ShownCounts.GetValueOrDefault(HistoryKind.Question)),
        };
    }

    /// <summary>"128 dictations" ("1 dictation"), in the app's numbers.</summary>
    internal static string CountLine(int count)
    {
        var n = UsageFormat.Count(count);
        return count == 1 ? L("1 条听写", "1 dictation") : L($"{n} 条听写", $"{n} dictations");
    }

    /// <summary>"1 question", "3 questions", in the app's numbers.</summary>
    internal static string QuestionCountLine(int count)
    {
        var n = UsageFormat.Count(count);
        return count == 1 ? L("1 个问题", "1 question") : L($"{n} 个问题", $"{n} questions");
    }

    /// <summary>
    /// The foot's count, each kind apart (WO-97): "6 dictations · 1 question", or one kind alone ("7 dictations",
    /// "2 questions"). A question isn't counted as a dictation. As macOS.
    /// </summary>
    internal static string CountLine(int count, int questions)
    {
        var dictations = count - questions;
        if (questions == 0) return CountLine(dictations);
        if (dictations == 0) return QuestionCountLine(questions);
        return CountLine(dictations) + " · " + QuestionCountLine(questions);
    }

    /// <summary>Transcribe File…: the head's action, and the empty page's.</summary>
    private Button TranscribeButton()
    {
        var transcribe = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Space.S,
                Children = { Ui.Icon(Glyphs.OpenFile, IconSize.Regular), Ui.Text(L("转写文件…", "Transcribe file…"), TextRole.RowTitle) },
            },
        };
        ToolTipService.SetToolTip(transcribe, L("转写语音备忘录、会议录音或视频（也可以直接拖到这里）",
                                                "Transcribe a voice memo, meeting recording or video (or drop it here)"));
        transcribe.Click += async (_, _) => await PickFiles();
        return transcribe;
    }

    /// <summary>The head's Transcribe File…, hidden while History is empty, whose empty state holds its own (round 11a).</summary>
    private Button? _headTranscribe;

    /// <summary>
    /// Shows or hides the head's actions, Export and Transcribe File…: hidden while History is empty, when there's nothing
    /// to export and the empty state's Transcribe File… is the page's one action (round 11a).
    /// </summary>
    private void ShowToolbarExtras(bool show)
    {
        _export.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (_headTranscribe != null) _headTranscribe.Visibility = _export.Visibility;
        UpdateSubtitle();
    }

    /// <summary>
    /// The list's foot, 36 tall under a hairline: how many dictations there are and how much room History takes ("128
    /// dictations · 90 KB"), and at its end how long recordings are kept, a quiet menu that changes it (no fill or border
    /// until the pointer is over it). The count and the size are the facts and always show whole (round 11a): where
    /// "Recordings: 1 month" doesn't fit beside them, the menu says "1 month" after a waveform (<see cref="FitFooter"/>,
    /// WO-52), its name "Keep recordings" and its tooltip the whole line. On the title's edge, as the hairlines above it.
    /// </summary>
    private Grid Footer()
    {
        var hairline = new Rectangle { Height = 1, Fill = Sheet.HairlineBrush, VerticalAlignment = VerticalAlignment.Top };
        _storage.VerticalAlignment = VerticalAlignment.Center;
        _storage.MaxLines = 1;
        _storage.TextTrimming = TextTrimming.CharacterEllipsis;
        ToolTipService.SetToolTip(_storage, L("录音和转写占用的空间。每分钟录音约 1.9 MB；转写失败的录音会一直保留，方便重试。",
                                              "Space used by recordings and transcripts. Recordings take about 1.9 MB per minute; failed dictations keep theirs so you can retry."));
        var retention = _retentionButton = RetentionButton();
        retention.VerticalAlignment = VerticalAlignment.Center;
        retention.HorizontalAlignment = HorizontalAlignment.Right;
        ToolTipService.SetToolTip(retention, L("保留录音", "Keep recordings"));
        var row = _footerRow = new Grid
        {
            ColumnSpacing = Space.S, VerticalAlignment = VerticalAlignment.Center,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
            Children = { _storage },
        };
        Grid.SetColumn(retention, 1);
        row.Children.Add(retention);
        row.SizeChanged += (_, _) => FitFooter();
        return new Grid { Height = FooterHeight, Children = { hairline, row } };
    }

    private Grid? _footerRow;
    private DropDownButton? _retentionButton;

    /// <summary>
    /// The retention menu's words for the foot's width: "Recordings: 1 month" where it fits beside the count and the size,
    /// else "1 month" (round 11a, as macOS's ViewThatFits). Measured again when the foot's width or either text changes.
    /// </summary>
    private void FitFooter()
    {
        if (_footerRow is not { ActualWidth: > 0 } row || _retentionButton is not { } button) return;
        var unbounded = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
        _retention.Text = RetentionLine(_settings.HistoryRetention);
        _retentionIcon.Visibility = Visibility.Collapsed;
        ToolTipService.SetToolTip(button, L("保留录音", "Keep recordings"));
        _storage.Measure(unbounded);
        button.Measure(unbounded);
        if (_storage.DesiredSize.Width + row.ColumnSpacing + button.DesiredSize.Width > row.ActualWidth)
        {
            // The short form keeps its subject: a waveform before "1 month", the whole line on its tooltip (WO-52).
            _retention.Text = _settings.HistoryRetention.Label();
            _retentionIcon.Visibility = Visibility.Visible;
            ToolTipService.SetToolTip(button, RetentionLine(_settings.HistoryRetention));
        }
    }

    /// <summary>"Recordings: 1 month" (Chinese: "录音保存 1 个月"); "Don't keep recordings" says itself.</summary>
    internal static string RetentionLine(HistoryRetention retention)
    {
        if (retention == HistoryRetention.None) return retention.Label();
        var label = retention.Label();
        return L($"录音{label}", $"Recordings: {label}");
    }

    /// <summary>How long recordings are kept, opening the choices.</summary>
    private DropDownButton RetentionButton()
    {
        _retention.Text = RetentionLine(_settings.HistoryRetention);
        _retentionIcon.VerticalAlignment = VerticalAlignment.Center;
        _retentionIcon.Visibility = Visibility.Collapsed;
        _retention.VerticalAlignment = VerticalAlignment.Center;
        var button = new DropDownButton
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { _retentionIcon, _retention } },
            Padding = new Thickness(Space.XS, 2, Space.XS, 2),
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        Ui.Label(button, L("保留录音", "Keep recordings"));
        var flyout = new MenuFlyout();
        // Filled as it opens, with the setting as it is then.
        flyout.Opening += (_, _) =>
        {
            flyout.Items.Clear();
            flyout.Items.Add(new MenuFlyoutItem { Text = L("保留录音", "Keep recordings"), IsEnabled = false });
            flyout.Items.Add(new MenuFlyoutSeparator());
            foreach (var option in HistoryRetentionExtensions.All)
            {
                var item = new ToggleMenuFlyoutItem { Text = option.Label(), IsChecked = option == _settings.HistoryRetention };
                item.Click += (_, _) =>
                {
                    if (option == _settings.HistoryRetention) return;
                    _settings.HistoryRetention = option;
                    FitFooter();
                    _history.ApplyRetention();
                    RefreshStorage();
                };
                flyout.Items.Add(item);
            }
        };
        button.Flyout = flyout;
        return button;
    }

    /// <summary>Exports what the list shows: everything, or what the search found.</summary>
    private DropDownButton ExportButton()
    {
        _exportIcon.VerticalAlignment = VerticalAlignment.Center;
        _export.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Space.S,
            Children = { _exportIcon, Ui.Text(L("导出", "Export"), TextRole.RowTitle) },
        };
        Ui.Label(_export, L("导出", "Export"));
        var flyout = new MenuFlyout();
        // Filled as it opens, with the list as it is then.
        flyout.Opening += (_, _) =>
        {
            var records = Filtered;
            flyout.Items.Clear();
            flyout.Items.Add(new MenuFlyoutItem { Text = ExportTitle(records.Count, searching: records.Count != _history.Records.Count), IsEnabled = false });
            flyout.Items.Add(new MenuFlyoutSeparator());
            (HistoryExport.Format Format, string Text, string Glyph)[] choices =
            [
                (HistoryExport.Format.Csv, L("CSV（可用 Excel 打开）…", "CSV (opens in Excel)…"), Glyphs.List),
                (HistoryExport.Format.Json, "JSON…", Glyphs.Code),
                (HistoryExport.Format.Markdown, "Markdown…", Glyphs.Page),
            ];
            foreach (var (format, text, glyph) in choices)
            {
                var item = new MenuFlyoutItem { Text = text, Icon = Ui.Icon(glyph, IconSize.Regular) };
                item.Click += async (_, _) => await Export(records, format);
                flyout.Items.Add(item);
            }
        };
        _export.Flyout = flyout;
        return _export;
    }

    private static string ExportTitle(int count, bool searching)
    {
        var n = UsageFormat.Count(count);
        if (searching)
        {
            return count == 1 ? L("导出搜索到的 1 条听写", "Export the 1 matching dictation") : L($"导出搜索到的 {n} 条听写", $"Export the {n} matching dictations");
        }
        return count == 1 ? L("导出 1 条听写", "Export 1 dictation") : L($"导出全部 {n} 条听写", $"Export all {n} dictations");
    }

    private async Task Export(List<DictationRecord> records, HistoryExport.Format format)
    {
        if (_exporting) return;
        // What the list showed when Export was chosen, even if a dictation arrives while the save dialog is open.
        var entries = records.Select(r => r.ExportEntry()).ToList();
        _exporting = true;
        _export.IsEnabled = false;
        bool saved;
        try
        {
            var typeLabel = format switch
            {
                HistoryExport.Format.Csv => "CSV (UTF-8)",
                HistoryExport.Format.Json => "JSON",
                _ => "Markdown",
            };
            saved = await Exports.Save(this, _window.Hwnd, Exports.FileName(L("OpenTypeless 历史记录", "OpenTypeless History"), DateTimeOffset.Now),
                                       typeLabel, format.FileExtension(), () => HistoryExport.Data(entries, format), L("导出失败", "Couldn't export"));
        }
        finally
        {
            _exporting = false;
            _export.IsEnabled = Filtered.Count > 0;
        }
        if (!saved) return;
        Ui.SetGlyph(_exportIcon, Glyphs.CheckMark);
        await Task.Delay(Motion.Feedback);
        Ui.SetGlyph(_exportIcon, Glyphs.Export);
    }

    /// <summary>Recomputes the space history takes (off the UI thread).</summary>
    private async void RefreshStorage()
    {
        var bytes = await Task.Run(HistoryStore.StorageBytes);
        // In the app's language ("90 KB", "90 Ko"), as on macOS.
        _size = LocalNumbers.Current.Bytes(bytes);
        UpdateSubtitle();
    }

    // MARK: List

    /// <summary>
    /// What the list shows: every dictation, or what the search found (see <see cref="RunSearch"/>). While a new search runs
    /// the last one's finds stay; after a change to the history the search runs again at once.
    /// </summary>
    /// <remarks>
    /// Kept, with the kinds' counts and an index by ID, and worked out again only when the history's revision, the search's
    /// finds or the chip change (WO-109), however often a refresh asks. Not to be changed: the next ask may hand it out again.
    /// </remarks>
    private List<DictationRecord> Filtered => Shown.Records;

    /// <summary>The list as shown, its counts and its index by ID (WO-109).</summary>
    private HistoryListMemo<DictationRecord>.Shown Shown => _memo.Update(_history.Records, _history.Revision, _matches, _kindFilter);

    /// <summary>The chip in force (WO-99): the one chosen while its kind still has records, else null (All).</summary>
    private HistoryKind? KindFilter => Shown.Kind;

    /// <summary>
    /// The filter chips under the search box (WO-99): All, then each kind there is (Dictations, Questions, Edits,
    /// Translations, Files), wrapping onto a second line rather than cut. None while History holds one kind only. How many
    /// there are of each is in the chip's name and its tooltip; the foot counts what's shown. They combine with the
    /// search, and choosing the chip that is on goes back to All. Built again only when the kinds, their counts or the
    /// chosen one change. As macOS.
    /// </summary>
    private void RefreshChips()
    {
        var shown = Shown;
        var counts = shown.Counts;
        var kinds = HistoryKinds.Chips(counts);
        var selected = shown.Kind;
        var key = string.Join(",", kinds.Select(k => $"{k}:{counts.GetValueOrDefault(k)}")) + $"|{selected}|{_history.Records.Count}";
        if (key == _chipsShown) return;
        _chipsShown = key;
        _chips.Children.Clear();
        _chips.Visibility = kinds.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (kinds.Count == 0) return;
        _chips.Children.Add(FilterChip(L("全部", "All"), _history.Records.Count, selected == null, () => ChooseKind(null)));
        foreach (var kind in kinds)
        {
            var chosen = kind;
            _chips.Children.Add(FilterChip(ChipTitle(kind), counts.GetValueOrDefault(kind), selected == kind,
                                           () => ChooseKind(selected == chosen ? null : chosen)));
        }
    }

    /// <summary>Shows the records of <paramref name="kind"/> only (null: all of them), from the top.</summary>
    private void ChooseKind(HistoryKind? kind)
    {
        _kindFilter = kind;
        Render();
    }

    /// <summary>A kind's filter chip (WO-99).</summary>
    internal static string ChipTitle(HistoryKind kind) => kind switch
    {
        HistoryKind.Dictation => L("听写", "Dictations"),
        HistoryKind.Question => L("提问", "Questions"),
        HistoryKind.Edit => L("编辑", "Edits"),
        HistoryKind.Translation => L("翻译", "Translations"),
        _ => L("文件", "Files"),
    };

    /// <summary>
    /// A filter chip (WO-99): its kind's name on the control's fill, inverted while it's on. Its name and tooltip say how
    /// many records it holds ("Questions: 3"). As macOS.
    /// </summary>
    private static Button FilterChip(string title, int count, bool selected, Action choose)
    {
        var n = UsageFormat.Count(count);
        var name = L($"{title}：{n}", $"{title}: {n}");
        var label = Ui.Text(title, TextRole.Detail, selected ? Sheet.PageBrush : Sheet.PrimaryBrush);
        label.MaxLines = 1;
        label.VerticalAlignment = VerticalAlignment.Center;
        var chip = new Button
        {
            Content = label,
            MinHeight = ChipHeight,
            MinWidth = 0,
            Padding = new Thickness(Space.M, 0, Space.M, 0),
            CornerRadius = new CornerRadius(ChipHeight / 2),
            BorderThickness = new Thickness(0),
            Background = selected ? Sheet.PrimaryBrush : Sheet.ControlFillBrush,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        if (selected)
        {
            // On, it keeps its inverted fill under the pointer too.
            chip.Resources["ButtonBackgroundPointerOver"] = Sheet.PrimaryBrush;
            chip.Resources["ButtonBackgroundPressed"] = Sheet.PrimaryBrush;
            chip.Resources["ButtonForegroundPointerOver"] = Sheet.PageBrush;
            chip.Resources["ButtonForegroundPressed"] = Sheet.PageBrush;
        }
        ToolTipService.SetToolTip(chip, name);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, name);
        if (selected) Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(chip, L("已选中", "Selected"));
        chip.Click += (_, _) => choose();
        return chip;
    }

    /// <summary>Rebuilds the search's index for the history as it is now, off the UI thread.</summary>
    private void Reindex()
    {
        var documents = _history.Records.Select(SearchDocument).ToList();
        Task<HistorySearchIndex>? previous = _indexing;
        _indexing = Task.Run(async () =>
        {
            var basis = await previous!;
            // Let go of the build before, so the chain of builds doesn't keep every index alive.
            previous = null;
            return basis.Updated(documents);
        });
    }

    /// <summary>
    /// What a search looks in: what went in, the clean-up, the transcript, a file's name and a custom mode's (WO-125),
    /// each once.
    /// </summary>
    private static HistorySearchIndex.Document SearchDocument(DictationRecord record)
    {
        var texts = new List<string>(5);
        var modeName = record.IsCustom ? record.CustomModeName ?? "" : "";
        foreach (var text in new[] { record.OutputText, record.FinalText, record.RawText, record.SourceName ?? "", modeName })
        {
            if (text.Length > 0 && !texts.Contains(text)) texts.Add(text);
        }
        return new HistorySearchIndex.Document(record.Id, texts);
    }

    /// <summary>
    /// Searches for what the box holds, off the UI thread, then shows what it found: the list from scratch for a new
    /// search (<paramref name="rebuild"/>), or changed in place after a change to the history. A search that answers after
    /// a newer one started is dropped; an empty box shows everything.
    /// </summary>
    private async Task RunSearch(bool rebuild)
    {
        var generation = ++_searchGeneration;
        var needle = _search.Text.Trim();
        HashSet<string>? found = null;
        if (needle.Length > 0)
        {
            var indexing = _indexing;
            found = await Task.Run(async () => (await indexing).Matches(needle)?.ToHashSet(StringComparer.Ordinal));
            if (generation != _searchGeneration || _closed) return;
        }
        _matches = found;
        if (rebuild) Render(); else Update();
    }

    /// <summary>"Today", "Yesterday", "Fri, Sep 26" (with the year when it isn't this year).</summary>
    private static string DayTitle(DateTime day)
    {
        var today = DateTime.Today;
        if (day == today) return L("今天", "Today");
        if (day == today.AddDays(-1)) return L("昨天", "Yesterday");
        var dates = Formatting.DateCulture.DateTimeFormat;
        if (day.Year != today.Year) return day.ToString(dates.ShortDatePattern, dates);
        var weekday = dates.AbbreviatedDayNames[(int)day.DayOfWeek];
        var monthDay = day.ToString(dates.MonthDayPattern.Replace("MMMM", "MMM"), dates);
        return L($"{monthDay} {weekday}", $"{weekday}, {monthDay}");
    }

    /// <summary>Shows the history from scratch: when the page opens and when the search changes.</summary>
    private void Render()
    {
        if (_history.Records.Count == 0)
        {
            ShowEmpty();
            return;
        }
        RefreshChips();
        var records = Filtered;
        ShowToolbarExtras(true);
        _listHost.Child = records.Count == 0 ? _noMatches : (UIElement)_list;
        _export.IsEnabled = records.Count > 0 && !_exporting;
        _syncing = true;
        _entries = new ObservableCollection<Entry>(Entries(records));
        _list.ItemsSource = _entries;
        _syncing = false;
        _content.Content = _panes;
        SelectAndShow();
    }

    /// <summary>Brings the list up to date after a change to the history, changing only the entries that differ.</summary>
    private void Update()
    {
        if (_history.Records.Count == 0 || !ReferenceEquals(_content.Content, _panes))
        {
            Render();
            return;
        }
        RefreshChips();
        var records = Filtered;
        UpdateSubtitle();
        _listHost.Child = records.Count == 0 ? _noMatches : (UIElement)_list;
        _export.IsEnabled = records.Count > 0 && !_exporting;
        var wanted = Entries(records);
        _syncing = true;
        if (Math.Abs(wanted.Count - _entries.Count) > LargeChange)
        {
            // The rest of the history read in after launch (WO-56): thousands of inserts one at a time would each tell the
            // list; a new collection tells it once.
            _entries = new ObservableCollection<Entry>(wanted);
            _list.ItemsSource = _entries;
        }
        else
        {
            Sync(_entries, wanted);
        }
        _syncing = false;
        SelectAndShow();
    }

    /// <summary>More entries than this coming or going at once replace the list's collection rather than change it in place.</summary>
    private const int LargeChange = 200;

    /// <summary>
    /// The first run, built like Windows' and macOS' empty states: the brand mark's bars, 72 px in the tertiary colour, a
    /// Title2 title, the two lines and the one action, Transcribe File…, centred on the page.
    /// </summary>
    private void ShowEmpty()
    {
        _export.IsEnabled = false;
        ShowToolbarExtras(false);
        _shownDetail = null;
        _detailProgress = null;
        _detailHost.Content = null;
        _detailId = null;
        _syncing = true;
        _entries = [];
        _list.ItemsSource = _entries;
        _syncing = false;
        var hotkey = _settings.Hotkey.DisplayName;
        // Every line centred under the icon, wrapped ones too.
        static TextBlock Line(TextBlock text)
        {
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.TextAlignment = TextAlignment.Center;
            return text;
        }
        var icon = new VoiceBars
        {
            TileSize = EmptySymbol, BarBrush = Ui.Tertiary, CaretBrush = Ui.Tertiary,
            Width = EmptySymbol, Height = EmptySymbol,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        icon.Margin = new Thickness(0, 0, 0, Space.XS);
        var title = Line(Ui.Text(L("还没有听写记录", "No dictations yet"), TextRole.Title2));
        title.Margin = new Thickness(0, 0, 0, Space.XS);
        var action = TranscribeButton();
        Sheet.Shape(action);
        action.HorizontalAlignment = HorizontalAlignment.Center;
        // 16 under the lines: the panel's 8 and 8 more.
        action.Margin = new Thickness(0, Space.S, 0, 0);
        _content.Content = new StackPanel
        {
            Spacing = Space.S, MaxWidth = 420,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                icon,
                title,
                Line(Ui.Text(L($"按住 {hotkey} 说话，每次听写都会保存在这里。", $"Hold {hotkey} and talk. Every dictation is kept here."),
                             TextRole.Body, Sheet.SecondaryBrush, wrap: true)),
                Line(Ui.Text(L("也可以把音频或视频文件拖到这里转写。", "You can also drop audio or video files here to transcribe them."),
                             TextRole.Body, Sheet.SecondaryBrush, wrap: true)),
                action,
            },
        };
        // The last dictation deleted can still come back (WO-69): its Undo at the foot of the page, until it expires
        // (History's change then builds this again without it).
        if (ShowsUndo && _content.Content is FrameworkElement empty)
        {
            var undo = UndoBar(out _);
            undo.Margin = new Thickness(0, 0, 0, Space.L);
            _content.Content = new Grid { Children = { empty, undo } };
        }
    }

    /// <summary>The empty state's mark, as on macOS (an empty state's own size, not one of the IconSize steps).</summary>
    private const double EmptySymbol = 72;

    /// <summary>Selects the dictation the user picked, or the newest one when it's gone (or none was picked), and shows it.</summary>
    private void SelectAndShow()
    {
        // Looked up by ID in what the list shows (WO-109), not by going over it.
        var shown = Shown;
        // A snapshot of a particular dictation (--history-long, WO-64) in place of the newest.
        var pinned = UISnapshots.Active ? UISnapshots.HistorySelection : null;
        var selectedId = _selection != null && shown.Contains(_selection) ? _selection
            : pinned != null && shown.Contains(pinned) ? pinned
            : shown.Records.FirstOrDefault()?.Id;
        var entry = selectedId == null ? null : EntryFor(selectedId, shown.PositionOf(selectedId));
        if (!ReferenceEquals(_list.SelectedItem, entry))
        {
            _syncing = true;
            _list.SelectedItem = entry;
            _syncing = false;
        }
        ShowDetail(entry?.Record);
    }

    /// <summary>
    /// The list's entry for the record <paramref name="id"/>, the <paramref name="position"/>th shown: the entries are the
    /// records in order with a day's label before each day, so it's at that place plus the labels before it. Looked for
    /// from there (WO-109), and over the whole list only if the entries aren't the list shown.
    /// </summary>
    private Entry? EntryFor(string id, int position)
    {
        for (var i = Math.Max(position, 0); i < _entries.Count; i++)
        {
            if (_entries[i].Record?.Id == id) return _entries[i];
        }
        return _entries.FirstOrDefault(e => e.Record?.Id == id);
    }

    // MARK: Keyboard and Undo (WO-69)

    /// <summary>
    /// The list from the keyboard while it has the focus (WO-69), besides what a ListView does itself (↑/↓, Home/End,
    /// Page Up/Down): Delete or Backspace deletes the selected dictation (with Undo; Ctrl+Z undoes, page-wide, see
    /// <see cref="InstallUndoKeys"/>), Ctrl+C copies its text, Space plays or pauses its recording. Read before the list's
    /// items see the key (Space would select), and only while the focus is in the list, so Ctrl+C in the search box or in
    /// the detail's text copies what is selected there. A key held down repeats: only its first press counts for Delete
    /// and Backspace, or holding it would delete a run of dictations (WO-79).
    /// </summary>
    private void InstallListKeys()
    {
        _list.PreviewKeyDown += (_, e) =>
        {
            if (_list.SelectedItem is not Entry { Record: { } selected }) return;
            var control = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control)
                .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            switch (e.Key)
            {
                case Windows.System.VirtualKey.Delete or Windows.System.VirtualKey.Back:
                    // The key's auto-repeat: taken, and nothing deleted.
                    if (!e.KeyStatus.WasKeyDown) DeleteWithUndo(selected);
                    e.Handled = true;
                    break;
                case Windows.System.VirtualKey.C when control:
                    // A question's answer (WO-97): what the bar's Copy copies too.
                    if (selected.CopiedText.Length > 0) TextInserter.CopyToClipboard(selected.CopiedText);
                    e.Handled = true;
                    break;
                case Windows.System.VirtualKey.Space when !control:
                    Play(selected);
                    e.Handled = true;
                    break;
                case Windows.System.VirtualKey.Enter when _layout.OneAtATime:
                    // One at a time (WO-114): Enter opens the selected dictation, as a click does.
                    ShowDetailAlone();
                    e.Handled = true;
                    break;
            }
        };
    }

    /// <summary>
    /// Ctrl+Z anywhere on the page while a delete can be undone (WO-79), not only with the list focused: after the detail
    /// bar's Delete button too. Read on the way down to the focused element, so only one Undo runs per press; a text box
    /// with the focus keeps Ctrl+Z for its own typing, as the Undo foot's does, and a held Ctrl+Z undoes once.
    /// </summary>
    private void InstallUndoKeys() => PageUndoKeys.Attach(this, () => _history.Undoable is not null, () => UndoDelete());

    /// <summary>Space on the list: plays or pauses the recording, while no dictation is recording (the microphone would hear it).</summary>
    private void Play(DictationRecord record)
    {
        if (!record.IsPlayable || _controller.State != SessionPhase.Idle || XamlRoot == null) return;
        if (RecordingPlayer.Shared.Toggle(record)) return;
        _ = Exports.ShowDialog(XamlRoot, L("无法播放录音", "Couldn't play the recording"),
                               L("录音文件已损坏或无法读取。", "The recording is damaged or can't be read."));
    }

    /// <summary>
    /// Delete (the bar's button, Delete or Backspace on the list): the dictation goes at once, with "Dictation deleted ·
    /// Undo" for <see cref="HistoryStore.UndoTime"/>, and the one below it (or above, at the end) is selected. A file
    /// still being transcribed is cancelled first, from its own Cancel.
    /// </summary>
    private void DeleteWithUndo(DictationRecord record)
    {
        // Not the dictation still recording or processing (a retry included): its run would save it back (WO-79).
        if (_files.IsActive(record.Id) || _controller.IsWorkingOn(record.Id)) return;
        var records = Filtered;
        var index = records.FindIndex(r => r.Id == record.Id);
        _selection = index < 0 ? null
            : index + 1 < records.Count ? records[index + 1].Id
            : index > 0 ? records[index - 1].Id : null;
        var listHadFocus = _list.FocusState != FocusState.Unfocused || IsFocusWithin(_list);
        // WO-83: from the bar's Delete too, the focus goes to the dictation selected now, not back to the sidebar.
        var pageHadFocus = listHadFocus || IsFocusWithin(this);
        var how = listHadFocus ? FocusState.Keyboard : UndoFoot.HowFocused(null, XamlRoot);
        _history.DeleteWithUndo(record);
        UndoNotes.Announce(this, UndoMessage);
        if (pageHadFocus) DispatcherQueue.TryEnqueue(() => FocusSelectedEntry(how));
    }

    /// <summary>
    /// Undo: the dictation deleted last comes back, record and recording, and is selected again. With several deletes
    /// pending, each Undo brings back one, newest first (WO-79).
    /// </summary>
    private bool UndoDelete()
    {
        if (_history.Undoable is not { } deleted) return false;
        // Selected before the store tells the page, so the list comes back with it selected.
        _selection = deleted.Id;
        // WO-83: the focus goes to the dictation brought back (Ctrl+Z, or the bar's Undo), as after a delete.
        var pageHadFocus = IsFocusWithin(this);
        var how = UndoFoot.HowFocused(null, XamlRoot);
        var restored = _history.UndoDelete() != null;
        if (restored && pageHadFocus) DispatcherQueue.TryEnqueue(() => FocusSelectedEntry(how));
        return restored;
    }

    /// <summary>The selected entry takes the focus (the keyboard's by default), so the arrows go on from it.</summary>
    private void FocusSelectedEntry() => FocusSelectedEntry(FocusState.Keyboard);

    private void FocusSelectedEntry(FocusState how)
    {
        if (_closed || !ReferenceEquals(_listHost.Child, _list)) return;
        if (_list.SelectedItem is { } item && _list.ContainerFromItem(item) is ListViewItem container)
        {
            container.Focus(how);
        }
        else
        {
            _list.Focus(how);
        }
    }

    /// <summary>
    /// Lays the panes out for <paramref name="width"/> (WO-114): the list at its width beside the detail, or, one at a time,
    /// the list or the detail across the whole width. The detail's bar docks under its text whenever the panes are compact.
    /// </summary>
    private void ApplyPanes(double width)
    {
        var layout = PanesFor(width, Wide);
        var compactChanged = layout.Compact != _layout.Compact;
        _layout = layout;
        ShowPanes();
        if (compactChanged) _dockBar?.Invoke(layout.Compact);
    }

    /// <summary>Shows the panes as <see cref="_layout"/> and <see cref="_detailAlone"/> say.</summary>
    private void ShowPanes()
    {
        var alone = _layout.OneAtATime;
        var detailOnly = alone && _detailAlone;
        var listOnly = alone && !_detailAlone;
        // At the ordinary widths the list's share is the grid's own to work out (WO-197), as HistoryPaneLayout does: a width
        // set here, after the panes were laid out, laid a long dictation out twice at each step of a resize.
        var shares = !alone && !_layout.Compact && _layout.List <= MaxListWidth;
        var listColumn = shares ? new GridLength(ListShare, GridUnitType.Star)
            : !alone ? new GridLength(_layout.List) : detailOnly ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        var detailColumn = listOnly ? new GridLength(0) : new GridLength(shares ? 1 - ListShare : 1, GridUnitType.Star);
        var least = shares ? MinListWidth : 0;
        var most = shares ? MaxListWidth : double.PositiveInfinity;
        if (_panes.ColumnDefinitions[0].MinWidth != least) _panes.ColumnDefinitions[0].MinWidth = least;
        if (_panes.ColumnDefinitions[0].MaxWidth != most) _panes.ColumnDefinitions[0].MaxWidth = most;
        if (!_panes.ColumnDefinitions[0].Width.Equals(listColumn)) _panes.ColumnDefinitions[0].Width = listColumn;
        if (!_panes.ColumnDefinitions[1].Width.Equals(detailColumn)) _panes.ColumnDefinitions[1].Width = detailColumn;
        var spacing = alone ? 0 : Space.L;
        if (_panes.ColumnSpacing != spacing) _panes.ColumnSpacing = spacing;
        _listPane.Visibility = detailOnly ? Visibility.Collapsed : Visibility.Visible;
        _detailCard.Visibility = listOnly ? Visibility.Collapsed : Visibility.Visible;
        _back.Visibility = detailOnly ? Visibility.Visible : Visibility.Collapsed;
        // Alone, the detail has no list beside it to be parted from.
        _detailCard.BorderThickness = new Thickness(alone ? 0 : 1, 0, 0, 0);
    }

    /// <summary>One at a time (WO-114): the selected dictation across the whole width, "‹ History" at its top-left.</summary>
    private void ShowDetailAlone()
    {
        if (!_layout.OneAtATime || _detailAlone || _list.SelectedItem is not Entry { Record: not null }) return;
        _detailAlone = true;
        ShowPanes();
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_closed && _back.Visibility == Visibility.Visible) _back.Focus(FocusState.Programmatic);
        });
    }

    /// <summary>One at a time (WO-114): back to the list, its selected entry focused.</summary>
    private void ShowList()
    {
        if (!_detailAlone) return;
        _detailAlone = false;
        ShowPanes();
        DispatcherQueue.TryEnqueue(() => FocusSelectedEntry());
    }

    /// <summary>Whether <paramref name="source"/> is inside one of the list's rows (not its scroll bar or empty space).</summary>
    private static bool IsInEntry(DependencyObject source)
    {
        for (var node = source; node != null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
        {
            if (node is ListViewItem { Content: Entry { Record: not null } }) return true;
            if (node is ListView) return false;
        }
        return false;
    }

    /// <summary>Whether the keyboard focus is on <paramref name="element"/> or inside it.</summary>
    private bool IsFocusWithin(DependencyObject element)
    {
        if (XamlRoot == null) return false;
        for (var node = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(XamlRoot) as DependencyObject; node != null;
             node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
        {
            if (ReferenceEquals(node, element)) return true;
        }
        return false;
    }

    /// <summary>"Deleted dictation", or "Deleted 3 dictations" while several deletes can be undone (WO-79, WO-78).</summary>
    private string UndoMessage => UndoNotes.DeletedDictations(_history.UndoableCount);

    /// <summary>
    /// "Deleted dictation · Undo", the app's one Undo look (<see cref="UndoNote"/>, WO-78), in the floating bar's acrylic,
    /// hidden until a delete can be undone.
    /// </summary>
    private Border UndoBar(out UndoNote note)
    {
        note = new UndoNote(UndoMessage, () => UndoDelete())
        {
            MinHeight = Sheet.ControlHeight,
            Margin = new Thickness(Space.S, 0, Space.S, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var bar = FloatingActionBar.Make(Array.Empty<ICommandBarElement>());
        bar.Child = note;
        bar.HorizontalAlignment = HorizontalAlignment.Center;
        bar.VerticalAlignment = VerticalAlignment.Bottom;
        return bar;
    }

    /// <summary>Whether a delete can be undone now (or a snapshot shows that it can).</summary>
    private bool ShowsUndo => _history.Undoable != null || UISnapshots.HistoryDeleted;

    private void RefreshUndo()
    {
        _undoNote.Message = UndoMessage;
        _undoBar.Visibility = ShowsUndo ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Opens on the dictation <paramref name="id"/>, its comparison open (WO-219), also where the list and the detail go one
    /// at a time. One that has gone meanwhile leaves the page as it is.
    /// </summary>
    public void OpenEntry(string id)
    {
        if (_history.Records.All(r => r.Id != id)) return;
        _opened = id;
        // Shown already, it's built again with its comparison open.
        _shownDetail = null;
        _detailAlone = true;
        SelectRecord(id);
        ShowPanes();
        // The page may only just have been built: its list scrolls once it's laid out.
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_closed && _list.SelectedItem is { } item) _list.ScrollIntoView(item);
        });
    }

    /// <summary>
    /// Selects the record <paramref name="id"/> and shows it: a follow-up's chip selects the conversation's first question
    /// (WO-97). A record the search hides clears the search first, so it shows.
    /// </summary>
    private void SelectRecord(string id)
    {
        if (_history.Records.FirstOrDefault(r => r.Id == id) is not { } target) return;
        _selection = id;
        var hiddenByChip = KindFilter is { } kind && target.Kind != kind;
        if ((_matches is { } matches && !matches.Contains(id)) || hiddenByChip)
        {
            // A record the search or the chip hides (WO-99): they go, so it shows.
            _searchDelay.Stop();
            _searchGeneration++;
            _search.Text = "";
            _matches = null;
            _kindFilter = null;
            Render();
        }
        else
        {
            SelectAndShow();
        }
        if (_list.IsLoaded && _list.SelectedItem is { } item) _list.ScrollIntoView(item);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _list.SelectedItem is not Entry { Record: { } record }) return;
        _selection = record.Id;
        ShowDetail(record);
    }

    private void ShowDetail(DictationRecord? record)
    {
        // Rebuilt when the record changed (records are replaced, not edited), lost its recording, the retry button's
        // state would differ, or its file has got further.
        (DictationRecord? Record, bool HasAudio, bool Idle, FileTranscription.Progress? Progress) shown =
            (record, record?.HasAudio ?? false, _controller.State == SessionPhase.Idle,
             record == null ? null : _files.Progress(record.Id));
        if (_shownDetail == shown) return;
        // Only the file's progress moved: the line and bar are updated, not the whole detail rebuilt (no flicker).
        if (_shownDetail is { } before && ReferenceEquals(before.Record, shown.Record) && before.HasAudio == shown.HasAudio
            && before.Idle == shown.Idle && before.Progress != null && shown.Progress is { } moved && _detailProgress is { } line)
        {
            _shownDetail = shown;
            line.Label.Text = moved.Label;
            line.Bar.IsIndeterminate = moved.Fraction == null;
            line.Bar.Value = moved.Fraction ?? 0;
            return;
        }
        _shownDetail = shown;
        if (_opened != record?.Id) _opened = null;
        _detailProgress = null;
        // Its control goes with the detail it was in: another dictation selected, or none left.
        if (RecordingPlayer.Shared.RecordId is { } playing && playing != record?.Id) RecordingPlayer.Shared.Stop();
        var animate = record != null && record.Id != _detailId && !Motion.Reduced;
        _detailId = record?.Id;
        var transitions = _detailHost.ContentTransitions;
        if (!animate) _detailHost.ContentTransitions = null;
        _detailHost.Content = record == null ? null : Detail(record);
        if (!animate) _detailHost.ContentTransitions = transitions;
    }

    /// <summary>An item in the list: a day's header, or a dictation under it.</summary>
    private sealed class Entry
    {
        public string Key { get; }
        /// <summary>The header's text ("Today", "Fri, Sep 26"); null for a dictation.</summary>
        public string? Title { get; }
        public DictationRecord? Record { get; }
        /// <summary>How far a file being transcribed has got.</summary>
        public FileTranscription.Progress? Progress { get; }

        private Entry(string key, string? title, DictationRecord? record, FileTranscription.Progress? progress = null)
        {
            Key = key;
            Title = title;
            Record = record;
            Progress = progress;
        }

        public static Entry Header(DateTime day) => new("day " + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), DayTitle(day), null);

        public static Entry Of(DictationRecord record, FileTranscription.Progress? progress) => new(record.Id, null, record, progress);

        /// <summary>Looks the same on screen. The store replaces a record when it's updated, so a changed one is a new object.</summary>
        public bool LooksLike(Entry other) => ReferenceEquals(Record, other.Record) && Title == other.Title && Equals(Progress, other.Progress);
    }

    /// <summary>The records with a header before each day's first one.</summary>
    private List<Entry> Entries(List<DictationRecord> records)
    {
        var entries = new List<Entry>(records.Count + 32);
        DateTime? currentDay = null;
        foreach (var record in records)
        {
            var day = record.Date.LocalDateTime.Date;
            if (day != currentDay)
            {
                currentDay = day;
                entries.Add(Entry.Header(day));
            }
            entries.Add(Entry.Of(record, _files.Progress(record.Id)));
        }
        return entries;
    }

    /// <summary>
    /// Turns <paramref name="entries"/> into <paramref name="wanted"/> one insert, removal or replacement at a time:
    /// a new dictation is one insert, an update one replacement, and the rest of the list is left alone.
    /// </summary>
    private static void Sync(ObservableCollection<Entry> entries, List<Entry> wanted)
    {
        for (var i = 0; i < wanted.Count; i++)
        {
            var entry = wanted[i];
            if (i >= entries.Count || entries[i].Key != entry.Key)
            {
                var found = -1;
                for (var j = i + 1; j < entries.Count; j++)
                {
                    if (entries[j].Key == entry.Key)
                    {
                        found = j;
                        break;
                    }
                }
                if (found < 0)
                {
                    entries.Insert(i, entry);
                    continue;
                }
                // Whatever sits before it in the list is no longer wanted there.
                for (var j = found - 1; j >= i; j--) entries.RemoveAt(j);
            }
            if (!entries[i].LooksLike(entry)) entries[i] = entry;
        }
        while (entries.Count > wanted.Count) entries.RemoveAt(entries.Count - 1);
    }

    /// <summary>A list row's corners: the selected entry's fill has the sheet control's (round 11).</summary>
    private const double RowRadius = Sheet.ControlRadius;
    /// <summary>
    /// How far the list reaches past the column on each side, and its hairlines, day labels and text stand in from its
    /// edges, so they line up with the title (round 11a): the 8 that the entry's fill reaches past them and the 4 that
    /// a list item draws its fill in from its own edges.
    /// </summary>
    private const double RowInset = Space.M;

    /// <summary>Fills a row as it comes on screen. Rows are reused for other entries, so each one sets everything it needs.</summary>
    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.Item is not Entry entry || args.ItemContainer.ContentTemplateRoot is not Border holder) return;
        var container = args.ItemContainer;
        if (entry.Record is { } record)
        {
            container.ClearValue(UIElement.IsHitTestVisibleProperty);
            container.ClearValue(Control.IsTabStopProperty);
            // The row's own padding inside its holder, so the hairline on its top (round 11, as a sheet's rows; the
            // first's under the day's label) runs the row's whole width.
            container.Padding = new Thickness(0);
            container.MinHeight = RowHeight;
            container.CornerRadius = new CornerRadius(RowRadius);
            holder.BorderBrush = Sheet.HairlineBrush;
            holder.BorderThickness = new Thickness(0, 1, 0, 0);
            // The hairline and the text on the column's edge, clear of the fill's rounded corners (round 11a).
            holder.Margin = new Thickness(RowInset, 0, RowInset, 0);
            holder.Padding = new Thickness(0);
            holder.Child = Row(record, entry.Progress);
        }
        else
        {
            // A day's quiet label between the rows (round 11, as a sheet's section label); it can't be selected or focused.
            container.IsHitTestVisible = false;
            container.IsTabStop = false;
            container.MinHeight = 0;
            container.ClearValue(Control.CornerRadiusProperty);
            container.Padding = new Thickness(0, Space.L, 0, Sheet.LabelGap);
            holder.BorderThickness = new Thickness(0);
            holder.Margin = new Thickness(RowInset, 0, RowInset, 0);
            holder.Padding = new Thickness(0);
            var label = Ui.Text(entry.Title ?? "", TextRole.SectionLabel, Sheet.SecondaryBrush);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(label, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
            holder.Child = label;
        }
        args.Handled = true;
    }

    /// <summary>
    /// <paramref name="content"/>, folded away under <paramref name="title"/>: a light toggle (a chevron and the title)
    /// rather than a bordered expander, which weighed more than the text it hid.
    /// </summary>
    /// <param name="opened">Told each time it opens or closes, and at first if it starts open: fills a content that's only made while it's open.</param>
    internal static StackPanel Disclosure(string title, FrameworkElement content, bool expanded = false, Action<bool>? opened = null)
    {
        var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Small, Sheet.SecondaryBrush);
        var turn = new Microsoft.UI.Xaml.Media.RotateTransform();
        chevron.RenderTransform = turn;
        chevron.RenderTransformOrigin = new global::Windows.Foundation.Point(0.5, 0.5);
        var toggle = new HyperlinkButton
        {
            Padding = new Thickness(Space.XS),
            Margin = new Thickness(-Space.XS, 0, 0, 0),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Space.S,
                Children = { chevron, Ui.Text(title, TextRole.RowTitle, Sheet.SecondaryBrush) },
            },
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle, title);
        content.Margin = new Thickness(0, Space.XS, 0, 0);
        void Show(bool open)
        {
            opened?.Invoke(open);
            content.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            turn.Angle = open ? 90 : 0;
        }
        Show(expanded);
        toggle.Click += (_, _) => Show(content.Visibility != Visibility.Visible);
        return new StackPanel { Children = { toggle, content } };
    }

    /// <summary>"Earlier versions · 2 · last 10:52" (WO-174): how many, and when the newest was replaced, when that's known.</summary>
    private static string VersionsTitle(List<EarlierVersion> versions) =>
        versions[0].At is { } at && Formatting.ShortStamp(at) is var last
            ? L($"较早的版本 · {versions.Count} · 最近 {last}", $"Earlier versions · {versions.Count} · last {last}")
            : L($"较早的版本 · {versions.Count}", $"Earlier versions · {versions.Count}");

    /// <summary>
    /// The earlier versions (WO-142), each in a light box: what made it and when, its text (folded at
    /// <see cref="RedoVersions.FoldedLines"/> behind "Show all"), and Copy and Use this version under it. Use this version
    /// swaps it with the text the entry has, and copies it; nothing is pasted or sent.
    /// </summary>
    private StackPanel EarlierVersions(DictationRecord record, List<EarlierVersion> versions)
    {
        var list = new StackPanel { Spacing = Space.S };
        for (var i = 0; i < versions.Count; i++)
        {
            var version = versions[i];
            var index = i;
            var heading = Ui.Text(version.At is { } at ? version.Label + " · " + Formatting.ShortStamp(at) : version.Label,
                                  TextRole.Headline, Sheet.SecondaryBrush, wrap: true);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level4);
            // One walk of the text that stops early (WO-164): a file's version can be 60,000 characters, and there are 3.
            var display = RedoVersions.Display(version);
            var folds = display.Folds;
            var content = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                MaxLines = folds ? RedoVersions.FoldedLines : 0,
                TextTrimming = folds ? TextTrimming.CharacterEllipsis : TextTrimming.None,
            };
            Ui.Style(content, TextRole.Body);
            content.Foreground = Sheet.PrimaryBrush;
            // Folded, only the start is laid out; the line limit still ends it with "…". Copy takes the whole text.
            content.Text = folds ? display.Preview : version.Text;
            content.IsTextSelectionEnabled = true;
            var copy = Sheet.Link(L("复制", "Copy"), () => TextInserter.CopyToClipboard(version.Text));
            copy.IsEnabled = version.Text.Length > 0;
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.M, Children = { copy } };
            // Said in place of the row for a moment when Use this version is clicked while a redo runs (WO-150): the redo
            // would write over it, and Redoing has no change event to dim the button by.
            var wait = Ui.Text(L("请等重新整理完成", "Wait for the redo to finish"), TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
            wait.Visibility = Visibility.Collapsed;
            var use = Sheet.Link(L("使用这个版本", "Use this version"), () =>
            {
                if (_controller.Redoing)
                {
                    _ = SayWaitForTheRedo(actions, wait);
                    return;
                }
                _controller.UseVersion(index, record);
            });
            actions.Children.Add(use);
            // One cell, so the row is as high as before while the note is hidden.
            var actionRow = new Grid { Margin = new Thickness(0, Space.XS, 0, 0), Children = { actions, wait } };
            var body = new StackPanel { Spacing = Space.XS, Children = { heading, content, actionRow } };
            if (folds)
            {
                Button? showAll = null;
                showAll = Sheet.Link(L("显示全部", "Show all"), () =>
                {
                    content.MaxLines = 0;
                    content.TextTrimming = TextTrimming.None;
                    content.Text = version.Text;
                    // Shown in full, a long version scrolls in a box of its own rather than growing the detail by its whole
                    // text (WO-150): a file's can be 60,000 characters.
                    if (display.Scrolls && body.Children.IndexOf(content) is var place and >= 0)
                    {
                        body.Children.RemoveAt(place);
                        body.Children.Insert(place, new ScrollViewer
                        {
                            Content = content,
                            MaxHeight = VersionScrollHeight,
                            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                        });
                    }
                    if (showAll != null) showAll.Visibility = Visibility.Collapsed;
                });
                actions.Children.Add(showAll);
            }
            list.Children.Add(Box(body));
        }
        return list;
    }

    /// <summary>
    /// How high a version's whole text sits at most before it scrolls inside its box (WO-150):
    /// <see cref="RedoVersions.ScrollLines"/> lines of body text.
    /// </summary>
    private const double VersionScrollHeight = 20 * RedoVersions.ScrollLines;

    /// <summary>
    /// "Wait for the redo to finish" in place of a version's row of actions for two seconds (WO-150): Use this version was
    /// clicked while a redo runs, and does nothing then. The detail is drawn again once the redo's answer is in.
    /// </summary>
    private static async Task SayWaitForTheRedo(FrameworkElement actions, FrameworkElement wait)
    {
        if (wait.Visibility == Visibility.Visible) return;
        actions.Visibility = Visibility.Collapsed;
        wait.Visibility = Visibility.Visible;
        await Task.Delay(TimeSpan.FromSeconds(2));
        wait.Visibility = Visibility.Collapsed;
        actions.Visibility = Visibility.Visible;
    }

    /// <summary>A form of the text in a light box: selectable, and secondary to the text that went in.</summary>
    private static Border EarlierText(string text)
    {
        var content = Ui.Text(text, TextRole.RowTitle, Sheet.SecondaryBrush, wrap: true);
        content.IsTextSelectionEnabled = true;
        return Box(content);
    }

    private static Border Box(FrameworkElement content) => new()
    {
        Child = content,
        Padding = new Thickness(Space.M),
        CornerRadius = new CornerRadius(Sheet.ControlRadius),
        Background = Sheet.ControlFillBrush,
    };

    /// <summary>"Details" (round 9b): the facts the chips leave out, as caption pairs in two columns, name and value.</summary>
    private static StackPanel DetailsList(List<HistoryDetails.Row> rows)
    {
        var heading = Ui.Text(L("详细信息", "Details"), TextRole.SectionLabel, Sheet.SecondaryBrush);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3);
        var grid = new Grid { ColumnSpacing = Space.M, RowSpacing = Space.XS };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < rows.Count; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = Ui.Text(rows[i].Name, TextRole.Detail, Sheet.SecondaryBrush);
            var value = Ui.Text(rows[i].Value, TextRole.Detail, Sheet.PrimaryBrush, wrap: true);
            value.IsTextSelectionEnabled = true;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(value, rows[i].Name + ": " + rows[i].Value);
            Grid.SetRow(name, i);
            Grid.SetRow(value, i);
            Grid.SetColumn(value, 1);
            grid.Children.Add(name);
            grid.Children.Add(value);
        }
        return new StackPanel { Spacing = Space.S, Children = { heading, grid } };
    }

    /// <summary>
    /// The culture's long date without the weekday, the month abbreviated, as macOS's abbreviated date: "MMM d, yyyy"
    /// (en-US), "d. MMM yyyy" (de-DE), "yyyy年M月d日" (zh-CN); the short date if that leaves no day, month and year. The
    /// tray panel's rule (PopoverWindow).
    /// </summary>
    /// <summary>The culture's month and day with the month abbreviated ("MMM d", "d. MMM", "M月d日"): a date of this year, short.</summary>
    private static string DayMonthPattern(DateTimeFormatInfo dates) =>
        dates.MonthDayPattern.Replace("MMMM", "MMM", StringComparison.Ordinal);

    private static string DayMonthYearPattern(DateTimeFormatInfo dates)
    {
        var pattern = System.Text.RegularExpressions.Regex.Replace(dates.LongDatePattern, @"\s*dddd[\s,，、]*|[\s,，、]*dddd", "").Trim();
        return pattern.Contains('d') && pattern.Contains('M') && pattern.Contains('y')
            ? pattern.Replace("MMMM", "MMM", StringComparison.Ordinal)
            : dates.ShortDatePattern;
    }

    /// <summary>
    /// A dictation or file that clean-up changed. A translation or an edit of a selection isn't the transcript tidied up,
    /// so those keep the raw transcript alone.
    /// </summary>
    private static bool ShowsCleanupChanges(DictationRecord record) =>
        record.PolishedText is { } cleaned && record.RawText.Length > 0 && !string.Equals(cleaned, record.RawText, StringComparison.Ordinal)
        && record.Translation == null && !record.IsRequest;

    /// <summary>What a comparison found: its segments, and their blocks for a long dictation (WO-85), both worked out off the UI thread.</summary>
    private sealed record Compared(List<CleanupDiff.Segment> Segments, CleanupDiff.BlockList Blocks)
    {
        public static Compared? Of(string raw, string cleaned) =>
            CleanupDiff.Diff(raw, cleaned) is { } segments ? new Compared(segments, CleanupDiff.Blocks(segments)) : null;
    }

    /// <summary>The comparison for the record's current texts if it's been started, else null.</summary>
    private Task<Compared?>? KnownComparison(DictationRecord record) =>
        _comparisons.TryGetValue(record.Id, out var known) && known.Raw == record.RawText && known.Cleaned == (record.PolishedText ?? "")
            ? known.Result : null;

    /// <summary>The comparison for the record's current texts, started off the UI thread unless it's been done.</summary>
    private Task<Compared?> Comparison(DictationRecord record)
    {
        if (KnownComparison(record) is { } known) return known;
        var raw = record.RawText;
        var cleaned = record.PolishedText ?? "";
        // The snapshots compare at once, so the picture never catches it half-way.
        var result = UISnapshots.Active ? Task.FromResult(Compared.Of(raw, cleaned)) : Task.Run(() => Compared.Of(raw, cleaned));
        _comparisons[record.Id] = (raw, cleaned, result);
        return result;
    }

    /// <summary>
    /// How long a dictation is shown before it's compared (WO-174): longer than a held arrow key stays on each, so arrowing
    /// through several compares the last one alone.
    /// </summary>
    private static readonly TimeSpan ComparePause = TimeSpan.FromMilliseconds(120);

    /// <summary>
    /// "What clean-up changed" folded away under its title (WO-174): open or closed as it was left for the last dictation, on
    /// this computer (<see cref="AppSettings.HistoryChangesOpen"/>). It's compared and drawn only while it's open: the
    /// dictation's text shows at once, and the comparison follows.
    /// </summary>
    private StackPanel CleanupChanges(DictationRecord record, ChangeNavigation navigation)
    {
        var title = RedoMenu.ChangesTitle(record);
        var holder = new Border();
        // The snapshots show it open and save nothing.
        var starts = UISnapshots.Active || AppSettings.Shared.HistoryChangesOpen || _opened == record.Id;
        var first = true;
        return Disclosure(title, holder, starts, open =>
        {
            holder.Child = open ? CleanupChangesView(record, navigation) : null;
            if (!first) _opened = null;
            if (!first && !UISnapshots.Active) AppSettings.Shared.HistoryChangesOpen = open;
            first = false;
        });
    }

    /// <summary>
    /// What clean-up changed, or the raw transcript, under a two-way selector: removed words struck through in grey,
    /// added or changed ones on a light caret tint, everything else as it went in, and how many words changed under it.
    /// </summary>
    private StackPanel CleanupChangesView(DictationRecord record, ChangeNavigation navigation)
    {
        // The settings pages' segments, as macOS has here (WO-191): the underlined tabs were the only ones in the app.
        const int changesIndex = 0, rawIndex = 1;
        var selector = new SegmentedChoice([L("改动", "Changes"), L("原始转写", "Raw transcript")], changesIndex, RedoMenu.ChangesTitle(record))
        {
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var shown = new Border();
        // The comparison, once it's worked out and the dictation's text has had its turn to be drawn.
        Task<Compared?>? ready = null;
        var rendering = false;
        void Render()
        {
            if (rendering) return;
            rendering = true;
            try
            {
                if (selector.Selected == rawIndex && ready is not { IsCompletedSuccessfully: true, Result: null })
                {
                    shown.Child = EarlierText(record.RawText);
                }
                else if (ready == null)
                {
                    shown.Child = new ProgressRing { IsActive = true, Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Left };
                }
                else if (!ready.IsCompletedSuccessfully || ready.Result is not { } compared)
                {
                    // Nothing to compare when it's too long (past CleanupDiff.MaxCells: two texts of some 20,000 characters
                    // that differ throughout, rare): the raw transcript is all there is.
                    selector.Selected = rawIndex;
                    selector.IsEnabled = false;
                    shown.Child = new StackPanel
                    {
                        Spacing = Space.S,
                        Children =
                        {
                            Ui.Text(L("内容太长，无法比较。请查看原始转写。", "Too long to compare. See the raw transcript."),
                                    TextRole.Detail, Sheet.SecondaryBrush, wrap: true),
                            EarlierText(record.RawText),
                        },
                    };
                }
                else
                {
                    shown.Child = compared.Blocks.IsLong && compared.Blocks.Changes > 0
                        ? LongChangesView(compared.Segments, compared.Blocks, navigation)
                        : ChangesView(compared.Segments);
                }
            }
            finally
            {
                rendering = false;
            }
        }
        selector.SelectionChanged = _ => Render();
        // A picture is taken with it drawn; a short one that's been compared before shows with the text, with no flicker.
        if (UISnapshots.Active) ready = Comparison(record);
        else if (KnownComparison(record) is { IsCompletedSuccessfully: true } known && known.Result is { Blocks.IsLong: false }) ready = known;
        Render();
        var view = new StackPanel { Spacing = Space.S, Children = { selector, shown } };
        view.Loaded += (_, _) =>
        {
            if (ready == null) _ = RenderWhenCompared();
        };
        return view;

        async Task RenderWhenCompared()
        {
            var comparison = KnownComparison(record);
            // The text is drawn first; and only a dictation that stays selected for a moment is compared.
            await Task.Delay(comparison is { IsCompleted: true } ? TimeSpan.FromMilliseconds(20) : ComparePause);
            // Gone already (another dictation, or closed); it starts again if it comes back.
            if (ready != null || !view.IsLoaded) return;
            comparison ??= Comparison(record);
            try
            {
                await comparison;
            }
            catch (Exception error)
            {
                AppLog.Debug("history", "couldn't compare the transcript with the cleaned-up text: " + error.Message);
            }
            // Gone meanwhile: nothing is drawn for it.
            if (ready != null || !view.IsLoaded) return;
            ready = comparison;
            Render();
        }
    }

    /// <summary>
    /// The segments in the reading style, selectable, with "Removed 4 words · added 1" under them. A removed run that
    /// would touch the next one ("~~let's~~Let's") is followed by a plain space, on screen only (<see cref="GapAfter"/>).
    /// </summary>
    private static FrameworkElement ChangesView(List<CleanupDiff.Segment> segments)
    {
        var view = new StackPanel { Spacing = Space.S, Children = { Box(ChangesText(segments)) } };
        if (CleanupCaption(segments) is { } caption) view.Children.Add(Ui.Text(caption, TextRole.Detail, Sheet.SecondaryBrush, wrap: true));
        return view;
    }

    /// <summary>
    /// The segments in the reading style, selectable: removed words struck through in grey, added ones underlined on an
    /// amber tint, with Narrator's summary as its name. The short comparison's text, and each changed block's in a long one.
    /// </summary>
    internal static TextBlock ChangesText(IReadOnlyList<CleanupDiff.Segment> segments)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        Ui.Style(text, TextRole.Reading);
        var added = new List<(int Start, int Length)>();
        var offset = 0;
        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            if (segment.Kind == CleanupDiff.Kind.Removed)
            {
                AddStruck(text.Inlines, segment.Text, Ui.Secondary);
            }
            else
            {
                var run = new Microsoft.UI.Xaml.Documents.Run { Text = segment.Text };
                if (segment.Kind == CleanupDiff.Kind.Added)
                {
                    // Underlined on an amber tint: crimson read as an error (round 9 judge).
                    run.TextDecorations = global::Windows.UI.Text.TextDecorations.Underline;
                    added.Add((offset, segment.Text.Length));
                }
                text.Inlines.Add(run);
            }
            offset += segment.Text.Length;
            if (GapAfter(segments, i))
            {
                // Neither struck nor tinted, and counted in the highlighter's offsets after it.
                text.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = " " });
                offset += 1;
            }
        }
        if (added.Count > 0)
        {
            // A Run has no background, so the added text is marked by a highlighter over its character ranges.
            // The text colour set as well: without it WinUI draws highlighted text near-black, unreadable on the dark
            // tint (round 9b judge).
            var highlighter = new Microsoft.UI.Xaml.Documents.TextHighlighter
            {
                Background = AddedTint(Brand.ThemeOf(text)),
                Foreground = AddedText(Brand.ThemeOf(text)),
            };
            foreach (var (start, length) in added)
            {
                highlighter.Ranges.Add(new Microsoft.UI.Xaml.Documents.TextRange { StartIndex = start, Length = length });
            }
            text.TextHighlighters.Add(highlighter);
            // The tint and the text colour are fixed colours, so they're swapped when the theme changes while the page is open.
            text.ActualThemeChanged += (_, _) =>
            {
                highlighter.Background = AddedTint(Brand.ThemeOf(text));
                highlighter.Foreground = AddedText(Brand.ThemeOf(text));
            };
        }
        // The strike-through and tint are visual only: Narrator reads the text and then what changed.
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(text, SpokenChanges(segments));
        return text;
    }

    /// <summary>
    /// <c>[</c> / <c>]</c> on History, and the snapshots' Next (WO-85): goes to the change before (-1) or after (1) in the
    /// long comparison on screen; null while none is. Set and read on the UI thread only.
    /// </summary>
    internal static Action<int>? ChangeStep { get; private set; }

    /// <summary>
    /// A long comparison's place (WO-93), shared by <see cref="LongChangesView"/>, which goes to its changes, and the
    /// detail's floating bar, which shows "‹ 2 of 5 ›" while one shows. <see cref="Current"/> is the changed block at
    /// hand: the one gone to last, or, as the detail scrolls, the one nearest its middle
    /// (<see cref="CleanupDiff.NearestChanged"/>). One per detail, so per dictation; used on the UI thread only. As macOS.
    /// </summary>
    private sealed class ChangeNavigation
    {
        private IReadOnlyList<CleanupDiff.Block> _items = [];
        private Func<IEnumerable<(int Index, FrameworkElement View)>>? _views;
        private object? _owner;
        private ScrollViewer? _scroll;
        /// <summary>Scrolling doesn't move <see cref="Current"/> until then: a go's own scroll is under way.</summary>
        private DateTime _settling = DateTime.MinValue;
        /// <summary>A <see cref="Spot"/> is on its way.</summary>
        private bool _spotting;

        /// <summary>How many changed blocks the comparison has while it shows; 0 when none shows.</summary>
        public int Count { get; private set; }

        /// <summary>The changed block at hand, by its index in the blocks; -1 before any is gone to or scrolled to.</summary>
        public int Current { get; private set; } = -1;

        /// <summary>The position of <see cref="Current"/> among the changed blocks (from 0), -1 for none.</summary>
        public int Position => CleanupDiff.ChangedPosition(_items, Current);

        /// <summary>The comparison's Previous (-1) and Next (1), while it shows.</summary>
        public Action<int>? Step { get; private set; }

        /// <summary>The comparison showed or went, or the place changed.</summary>
        public event Action? Changed;

        /// <summary>The detail's scroll viewer, watched for the changed block nearest its middle.</summary>
        public void Attach(ScrollViewer scroll)
        {
            _scroll = scroll;
            scroll.ViewChanged += (_, _) => SpotSoon();
            scroll.SizeChanged += (_, _) => SpotSoon();
        }

        /// <summary>
        /// One <see cref="Spot"/> for all that moved in this turn of the UI thread (WO-197), and after its layout, not in
        /// it: what it says goes on the bar, which is laid out with the text.
        /// </summary>
        private void SpotSoon()
        {
            if (_spotting || Count == 0 || _scroll is not { } scroll) return;
            _spotting = scroll.DispatcherQueue.TryEnqueue(() =>
            {
                _spotting = false;
                Spot();
            });
        }

        /// <summary>A long comparison shows, with these blocks; <paramref name="views"/> gives its changed blocks shown.</summary>
        public void Begin(IReadOnlyList<CleanupDiff.Block> items, Action<int> step, Func<IEnumerable<(int Index, FrameworkElement View)>> views)
        {
            _items = items;
            _views = views;
            _owner = step;
            Step = step;
            Current = -1;
            Count = items.Count(block => block.Kind == CleanupDiff.BlockKind.Changed);
            Changed?.Invoke();
            // Once it's laid out, where the detail is.
            _scroll?.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, Spot);
        }

        /// <summary>
        /// It's gone (closed, the raw transcript chosen, or rebuilt), if it's the one that began last: a new one's Loaded
        /// may come before the old one's Unloaded.
        /// </summary>
        public void End(Action<int> step)
        {
            if (!ReferenceEquals(_owner, step)) return;
            _items = [];
            _views = null;
            _owner = null;
            Step = null;
            Current = -1;
            Count = 0;
            Changed?.Invoke();
        }

        /// <summary>Previous / Next went to the block at <paramref name="index"/>; the scroll that follows doesn't move it.</summary>
        public void Went(int index)
        {
            Current = index;
            _settling = DateTime.UtcNow + TimeSpan.FromMilliseconds(Motion.Reduced || UISnapshots.Active ? 100 : 600);
            Changed?.Invoke();
        }

        /// <summary>
        /// The changed block nearest the detail's middle (the last on screen at its end) becomes <see cref="Current"/>;
        /// none on screen keeps the one there was.
        /// </summary>
        private void Spot()
        {
            if (Count == 0 || _scroll is not { } scroll || _views is not { } views || DateTime.UtcNow < _settling) return;
            var viewport = scroll.ViewportHeight;
            if (viewport <= 0) return;
            var atEnd = scroll.ScrollableHeight > 1 && scroll.VerticalOffset >= scroll.ScrollableHeight - 2;
            var frames = new List<CleanupDiff.BlockFrame>();
            foreach (var (index, view) in views())
            {
                if (view.XamlRoot == null || view.ActualHeight <= 0) continue;
                try
                {
                    var top = view.TransformToVisual(scroll).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
                    frames.Add(new CleanupDiff.BlockFrame(index, top, top + view.ActualHeight));
                }
                catch (Exception)
                {
                    // Not in the scroll viewer's tree (yet): left out.
                }
            }
            var nearest = CleanupDiff.NearestChanged(_items, frames, viewport, atEnd);
            if (nearest < 0 || nearest == Current) return;
            Current = nearest;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// <c>[</c> and <c>]</c> anywhere on the page while a long comparison shows: Previous and Next change. By the
    /// character typed, so a layout that types <c>[</c> with AltGr works too; a text box with the focus (the search box)
    /// keeps them, as it keeps Ctrl+Z.
    /// </summary>
    private void InstallChangeKeys()
    {
        CharacterReceived += (_, e) =>
        {
            if (e.Character is not ('[' or ']') || ChangeStep is not { } step) return;
            if (XamlRoot != null && Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(XamlRoot) is TextBox or RichEditBox or PasswordBox) return;
            e.Handled = true;
            step(e.Character == ']' ? 1 : -1);
        };
    }

    /// <summary>
    /// "What clean-up changed" in a long dictation (WO-85): a line with how many changes there are, in how many of the
    /// paragraphs, wrapping where it doesn't fit; then, in the comparison's light box, the changed paragraphs (or the parts round
    /// their changes) marked as in a short one, the first sentence of the unchanged paragraph after each as context in
    /// the secondary colour, and each run of unchanged paragraphs or sentences as one quiet line ("4 paragraphs
    /// unchanged") that opens in place. At most <see cref="CleanupDiff.ChangedBlocksShown"/> changed blocks show at
    /// first, and "Show 12 more changes" adds as many again, so a dictation that changed throughout doesn't make the page
    /// as long as it. The floating bar's ‹ › (WO-93, <see cref="ChangeNavigation"/>) and <c>[</c> / <c>]</c>
    /// (<see cref="InstallChangeKeys"/>) scroll the detail to the changed block before or after the one at hand (the last
    /// gone to, or the one nearest the middle as the detail scrolls), and light it for <see cref="Motion.Feedback"/>. As
    /// macOS.
    /// </summary>
    private static FrameworkElement LongChangesView(List<CleanupDiff.Segment> segments, CleanupDiff.BlockList blocks,
                                                    ChangeNavigation navigation)
    {
        var items = blocks.Items;
        var changedIndices = Enumerable.Range(0, items.Count).Where(k => items[k].Kind == CleanupDiff.BlockKind.Changed).ToList();
        var column = new StackPanel { Spacing = Space.M };
        var views = new FrameworkElement[items.Count];
        var changedShown = CleanupDiff.ChangedBlocksShown;
        var shownCount = 0;
        Border? lit = null;
        var serial = 0;
        Button? more = null;

        // The summary alone, wrapping (WO-93): Previous and Next are on the floating bar, so it never runs past the detail.
        var summary = Ui.Text(SummaryLine(blocks), TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
        ShowUpTo(CleanupDiff.ShownCount(items, changedShown));

        var view = new StackPanel { Spacing = Space.S, Children = { summary, Box(column) } };
        if (CleanupCaption(segments) is { } caption) view.Children.Add(Ui.Text(caption, TextRole.Detail, Sheet.SecondaryBrush, wrap: true));
        Action<int> registered = Step;
        view.Loaded += (_, _) =>
        {
            ChangeStep = registered;
            navigation.Begin(items, registered, ShownChanged);
            // history-long-next-<lang>.png: as if Next had been pressed twice, the second change lit and held.
            if (UISnapshots.HistoryNext && changedIndices.Count > 0) Go(changedIndices[Math.Min(1, changedIndices.Count - 1)]);
            // narrow-de-history-long.png (WO-93): the summary line at the top of the detail, to show it wrap.
            if (UISnapshots.HistorySummary)
            {
                summary.DispatcherQueue.TryEnqueue(() => summary.StartBringIntoView(new BringIntoViewOptions
                {
                    VerticalAlignmentRatio = 0,
                    AnimationDesired = false,
                }));
            }
        };
        view.Unloaded += (_, _) =>
        {
            if (ReferenceEquals(ChangeStep, registered)) ChangeStep = null;
            navigation.End(registered);
        };
        return view;

        // The changed blocks shown and their views, for the one nearest the detail's middle.
        IEnumerable<(int Index, FrameworkElement View)> ShownChanged()
        {
            foreach (var k in changedIndices)
            {
                if (k >= shownCount) yield break;
                if (views[k] is { } shownView) yield return (k, shownView);
            }
        }

        // Adds the blocks up to `count`, then "Show 12 more changes" if any are left.
        void ShowUpTo(int count)
        {
            if (more != null)
            {
                column.Children.Remove(more);
                more = null;
            }
            for (var at = shownCount; at < count; at++)
            {
                views[at] = BlockView(at);
                column.Children.Add(views[at]);
            }
            shownCount = Math.Max(shownCount, count);
            if (shownCount >= items.Count) return;
            var left = blocks.Changes - items[shownCount].FirstChange;
            more = Sheet.Link(left == 1 ? L("再显示 1 处改动", "Show 1 more change")
                                        : L($"再显示 {UsageFormat.Count(left)} 处改动", $"Show {UsageFormat.Count(left)} more changes"), () =>
            {
                changedShown += CleanupDiff.ChangedBlocksShown;
                ShowUpTo(CleanupDiff.ShownCount(items, changedShown));
            });
            column.Children.Add(more);
        }

        FrameworkElement BlockView(int at)
        {
            var block = items[at];
            switch (block.Kind)
            {
                case CleanupDiff.BlockKind.Changed:
                    // Lit after Previous / Next, as a landing lights its row: the soft selection reaches 4 past the text.
                    return new Border
                    {
                        Child = ChangesText(block.Segments),
                        Padding = new Thickness(Space.XS),
                        Margin = new Thickness(-Space.XS),
                        CornerRadius = new CornerRadius(Sheet.ControlRadius),
                        Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
                    };
                case CleanupDiff.BlockKind.Context:
                    var context = Ui.Text(string.Concat(block.Segments.Select(part => part.Text)), TextRole.Reading, Sheet.SecondaryBrush, wrap: true);
                    context.IsTextSelectionEnabled = true;
                    return context;
                default:
                    var glyph = Ui.Icon(Glyphs.ChevronRight, IconSize.Small, Sheet.SecondaryBrush);
                    glyph.VerticalAlignment = VerticalAlignment.Center;
                    var line = Ui.Text(CollapsedLine(block), TextRole.Detail, Sheet.SecondaryBrush);
                    line.VerticalAlignment = VerticalAlignment.Center;
                    var opener = new Button
                    {
                        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { glyph, line } },
                        Padding = new Thickness(Space.XS, 0, Space.XS, 0),
                        Margin = new Thickness(-Space.XS, 0, -Space.XS, 0),
                        MinWidth = 0,
                        MinHeight = Sheet.ControlHeight,
                        Height = Sheet.ControlHeight,
                        CornerRadius = new CornerRadius(Sheet.ControlRadius),
                        Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
                        BorderThickness = new Thickness(0),
                        HorizontalAlignment = HorizontalAlignment.Left,
                    };
                    ToolTipService.SetToolTip(opener, L("显示未改动的文字", "Show the unchanged text"));
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(opener, CollapsedLine(block));
                    opener.Click += (_, _) =>
                    {
                        var opened = new StackPanel { Spacing = Space.M };
                        foreach (var paragraph in block.Texts)
                        {
                            var unchanged = Ui.Text(paragraph, TextRole.Reading, Sheet.SecondaryBrush, wrap: true);
                            unchanged.IsTextSelectionEnabled = true;
                            opened.Children.Add(unchanged);
                        }
                        var place = column.Children.IndexOf(opener);
                        if (place < 0) return;
                        column.Children[place] = opened;
                        views[at] = opened;
                    };
                    return opener;
            }
        }

        // The changed block `delta` after the one at hand, held at both ends (CleanupDiff.StepTarget, WO-93): with none
        // at hand, Next goes to the first and Previous to the last one shown, never past "Show N more".
        void Step(int delta)
        {
            var target = CleanupDiff.StepTarget(items, navigation.Current, delta, shownCount);
            if (target >= 0) Go(target);
        }

        // Shows the block (past the shown ones, as many more as "Show N more" adds), scrolls the detail to it once it's
        // laid out, and lights it; the light fades after Motion.Feedback, except in the snapshots, which hold it.
        void Go(int target)
        {
            var wanted = CleanupDiff.ChangedShown(items, target, changedShown);
            if (wanted > changedShown)
            {
                changedShown = wanted;
                ShowUpTo(CleanupDiff.ShownCount(items, changedShown));
            }
            navigation.Went(target);
            if (lit != null) lit.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            if (views[target] is not Border border) return;
            lit = border;
            border.Background = Brand.SelectionBrush(Brand.ThemeOf(border));
            var goes = ++serial;
            var queue = border.DispatcherQueue;
            queue.TryEnqueue(() => border.StartBringIntoView(new BringIntoViewOptions
            {
                VerticalAlignmentRatio = 0.5,
                AnimationDesired = !Motion.Reduced && !UISnapshots.Active,
            }));
            if (UISnapshots.Active) return;
            var fade = queue.CreateTimer();
            fade.Interval = Motion.Feedback;
            fade.IsRepeating = false;
            fade.Tick += (timer, _) =>
            {
                timer.Stop();
                if (serial != goes || !ReferenceEquals(lit, border)) return;
                border.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
                lit = null;
            };
            fade.Start();
        }
    }

    /// <summary>"12 changes in 9 of 14 paragraphs"; "3 changes" in a dictation of one long paragraph. As macOS.</summary>
    private static string SummaryLine(CleanupDiff.BlockList blocks)
    {
        var n = UsageFormat.Count(blocks.Changes);
        var p = UsageFormat.Count(blocks.Paragraphs);
        var c = UsageFormat.Count(blocks.ChangedParagraphs);
        if (blocks.Paragraphs <= 1) return blocks.Changes == 1 ? L("1 处改动", "1 change") : L($"{n} 处改动", $"{n} changes");
        if (blocks.Changes == 1) return L($"{p} 段中有 1 段改动，共 1 处", $"1 change in 1 of {p} paragraphs");
        if (blocks.ChangedParagraphs == 1) return L($"{p} 段中有 1 段改动，共 {n} 处", $"{n} changes in 1 of {p} paragraphs");
        return L($"{p} 段中有 {c} 段改动，共 {n} 处", $"{n} changes in {c} of {p} paragraphs");
    }

    /// <summary>"4 paragraphs unchanged", "3 sentences unchanged". As macOS.</summary>
    private static string CollapsedLine(CleanupDiff.Block block)
    {
        var n = UsageFormat.Count(block.Count);
        if (block.Sentences) return block.Count == 1 ? L("1 句未改动", "1 sentence unchanged") : L($"{n} 句未改动", $"{n} sentences unchanged");
        return block.Count == 1 ? L("1 段未改动", "1 paragraph unchanged") : L($"{n} 段未改动", $"{n} paragraphs unchanged");
    }

    /// <summary>
    /// A removed run as runs: its words struck through in <paramref name="foreground"/>, the whitespace it starts and
    /// ends with plain (<see cref="CleanupDiff.StrikeParts"/>; round 13a: "~~um so ~~I" ran into the next word). The
    /// same characters as the run, so offsets after it don't move. As macOS' attributed text.
    /// </summary>
    internal static void AddStruck(Microsoft.UI.Xaml.Documents.InlineCollection inlines, string text, Microsoft.UI.Xaml.Media.Brush foreground)
    {
        var (lead, body, trail) = CleanupDiff.StrikeParts(text);
        if (lead.Length > 0) inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = lead });
        if (body.Length > 0)
        {
            inlines.Add(new Microsoft.UI.Xaml.Documents.Run
            {
                Text = body,
                Foreground = foreground,
                TextDecorations = global::Windows.UI.Text.TextDecorations.Strikethrough,
            });
        }
        if (trail.Length > 0) inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = trail });
    }

    /// <summary>
    /// Whether the removed run <paramref name="index"/> needs a space drawn after it: it doesn't end in whitespace and
    /// the run after it doesn't start with any, so the strike would run straight into the next word. Display only:
    /// <see cref="CleanupDiff"/>'s segments, the spoken summary and Copy stay as they are (the same rule on macOS). Not
    /// between two CJK characters (Han, kana, CJK punctuation), where Chinese and Japanese put no space.
    /// </summary>
    internal static bool GapAfter(IReadOnlyList<CleanupDiff.Segment> segments, int index)
    {
        if (index < 0 || index + 1 >= segments.Count || segments[index].Kind != CleanupDiff.Kind.Removed) return false;
        var removed = segments[index].Text;
        var next = segments[index + 1].Text;
        if (removed.Length == 0 || next.Length == 0) return false;
        // A broken surrogate decodes as U+FFFD rather than throwing.
        System.Text.Rune.DecodeLastFromUtf16(removed, out var last, out _);
        System.Text.Rune.DecodeFromUtf16(next, out var first, out _);
        if (System.Text.Rune.IsWhiteSpace(last) || System.Text.Rune.IsWhiteSpace(first)) return false;
        return !(IsCjk(last) && IsCjk(first));
    }

    /// <summary>Han ideographs, kana (<see cref="WordCount"/>'s CJK word characters), CJK punctuation and full-width forms.</summary>
    private static bool IsCjk(System.Text.Rune rune) =>
        WordCount.IsCjkWordCharacter(rune.Value) || rune.Value is >= 0x3000 and <= 0x303F or >= 0xFF00 and <= 0xFFEF;

    /// <summary>
    /// The text colour on that tint: Fluent's primary text, white in Dark and black at 89.4 % in Light
    /// (TextFillColorPrimary), for the theme the text is drawn in rather than the app's.
    /// </summary>
    private static Microsoft.UI.Xaml.Media.SolidColorBrush AddedText(ElementTheme theme) =>
        new(theme == ElementTheme.Dark ? Brand.Rgb(0xFFFFFF) : Brand.Rgb(0x000000, 0.894));

    /// <summary>The voice colour (amber) at 18 %: what clean-up added or changed, underlined as well.</summary>
    private static Microsoft.UI.Xaml.Media.SolidColorBrush AddedTint(ElementTheme theme) =>
        new(Brand.Rgb(theme == ElementTheme.Dark ? Brand.VoiceFill.Dark : Brand.VoiceFill.Light, 0.18));

    /// <summary>The Changes view for Narrator: "I think we should go. Removed: Um, so, uh." (<see cref="CleanupDiff.SpokenSummary"/>).</summary>
    private static string SpokenChanges(IReadOnlyList<CleanupDiff.Segment> segments) =>
        CleanupDiff.SpokenSummary(segments,
                                  words => L($"删去：{words}。", $"Removed: {words}."),
                                  words => L($"新增：{words}。", $"Added: {words}."),
                                  L("、", ", "));

    /// <summary>"Removed 4 words · added 1", counted as Home counts words (a Chinese character is one); null when only whitespace changed.</summary>
    internal static string? CleanupCaption(List<CleanupDiff.Segment> segments)
    {
        if (!CleanupDiff.HasChanges(segments)) return null;
        var (removed, added) = CleanupDiff.Summary(segments);
        var r = UsageFormat.Count(removed);
        var a = UsageFormat.Count(added);
        return (removed, added) switch
        {
            (0, 0) => L("字词没有改动，只改了标点和大小写", "No words changed, only punctuation and capitals"),
            (0, 1) => L("新增 1 字", "Added 1 word"),
            (0, _) => L($"新增 {a} 字", $"Added {a} words"),
            (1, 0) => L("删去 1 字", "Removed 1 word"),
            (_, 0) => L($"删去 {r} 字", $"Removed {r} words"),
            (1, _) => L($"删去 1 字 · 新增 {a} 字", $"Removed 1 word · added {a}"),
            _ => L($"删去 {r} 字 · 新增 {a} 字", $"Removed {r} words · added {a}"),
        };
    }

    private static string Preview(DictationRecord record)
    {
        // A dictated list reads as its items, as on Home ("release: · Update the changelog · Tag the build").
        // Only its start: two lines show, and a list of long dictations isn't measured to their ends (WO-197).
        if (record.OutputText.Length > 0) return ListLine.StartOf(record.OutputText);
        return record.Status switch
        {
            DictationStatus.Recording => L("正在录音…", "Recording…"),
            DictationStatus.Processing => L("正在处理…", "Processing…"),
            _ => record.Error ?? L("（没有文字）", "(no text)"),
        };
    }

    /// <summary>
    /// A list entry (round 11, as Typeless' History): the text first, in the row title's role, then quietly its time and
    /// length, and a status when it isn't simply done. A file shows its name above it, and how far it has got while it's
    /// being transcribed in place of the text.
    /// </summary>
    private static FrameworkElement Row(DictationRecord record, FileTranscription.Progress? progress)
    {
        var meta = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Space.XS,
            Children =
            {
                Ui.Text(record.Date.ToLocalTime().ToString("t", Formatting.DateCulture), TextRole.Detail, Sheet.SecondaryBrush),
                Ui.Text("·", TextRole.Detail, Sheet.SecondaryBrush),
                Ui.Text(Formatting.DurationLabel(record.Duration), TextRole.Detail, Sheet.SecondaryBrush),
            },
        };
        // A question asked by voice (WO-75): its text is the question, its answer in the details.
        if (record.IsAsk) meta.Children.Add(QuestionBadge());
        if (record.Status != DictationStatus.Done)
        {
            meta.Children.Add(new Ellipse
            {
                Width = 6, Height = 6, Fill = Palette.Brush(record.Status.Tint()), VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(Space.XS, 0, 0, 0),
            });
            meta.Children.Add(Ui.Text(record.Status.Label(), TextRole.Detail, Palette.Brush(record.Status.Tint())));
        }

        var row = new StackPanel { Spacing = 2, Padding = new Thickness(0, Space.S, 0, Space.S) };
        if (record.IsFile && record.SourceName is { } name) row.Children.Add(FileName(name));
        if (progress != null)
        {
            row.Children.Add(Ui.Text(progress.Label, TextRole.RowTitle, Sheet.SecondaryBrush));
            row.Children.Add(FileProgressBar(progress));
        }
        else
        {
            var text = Ui.Text(Preview(record), TextRole.RowTitle, record.OutputText.Length == 0 ? Sheet.SecondaryBrush : Sheet.PrimaryBrush, wrap: true);
            text.MaxLines = 2;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            // A dictation's start is meant to be cut; an error or a status isn't (WO-72: trimmed.txt lists it apart).
            if (record.OutputText.Length > 0) TrimAudit.Expected(text);
            row.Children.Add(text);
        }
        row.Children.Add(meta);
        return row;
    }

    /// <summary>The name of the file a record was transcribed from, after a file icon.</summary>
    private static FrameworkElement FileName(string name)
    {
        var text = Ui.Text(name, TextRole.Detail, Sheet.SecondaryBrush);
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.MaxLines = 1;
        ToolTipService.SetToolTip(text, name);
        return TextRow.After(Ui.Icon(Glyphs.Page, IconSize.Small, Sheet.SecondaryBrush), text, Space.S);
    }

    /// <summary>How far a file being transcribed has got: a bar when that can be measured, moving dots otherwise.</summary>
    private static ProgressBar FileProgressBar(FileTranscription.Progress progress) => new()
    {
        Minimum = 0,
        Maximum = 1,
        Value = progress.Fraction ?? 0,
        IsIndeterminate = progress.Fraction == null,
    };

    /// <summary>The quiet "Question" badge on a History entry that is a question asked by voice (WO-75), as on macOS.</summary>
    private static FrameworkElement QuestionBadge()
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS };
        var glyph = Ui.Icon(Glyphs.Help, IconSize.Small, Sheet.SecondaryBrush);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        content.Children.Add(glyph);
        content.Children.Add(Ui.Text(L("提问", "Question"), TextRole.Detail, Sheet.SecondaryBrush));
        return new Border
        {
            Child = content, BorderBrush = Sheet.SecondaryBrush, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Sheet.ControlRadius), Padding = new Thickness(Space.XS, 0, Space.XS, 0),
            Margin = new Thickness(Space.XS, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        };
    }

    // MARK: Detail

    /// <summary>
    /// The selected dictation: when, how long, how many words and what it cost; the text that went in; what was said before
    /// snippets were expanded, and what clean-up changed (with the raw transcript a click away) when it was cleaned up,
    /// behind disclosures; and the actions.
    /// </summary>
    /// <summary>
    /// <paramref name="content"/> in the detail's text column (WO-99): the pane's width up to <see cref="DetailColumn"/>,
    /// from its left edge; what's left of a wide pane stays empty.
    /// </summary>
    private static Grid TextColumn(FrameworkElement content)
    {
        var column = new Grid();
        column.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = DetailColumn });
        column.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        column.Children.Add(content);
        return column;
    }

    /// <summary>
    /// "Conversation" under a question's answer (WO-99): each turn's question and the start of its answer on one line
    /// each, oldest first, numbered, the one shown on the selected entry's fill. A click on another selects it. As macOS.
    /// </summary>
    private FrameworkElement Conversation(DictationRecord current, List<DictationRecord> turns)
    {
        var section = new StackPanel { Spacing = Space.XS };
        var heading = Ui.Text(L("对话", "Conversation"), TextRole.Headline, Sheet.SecondaryBrush);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3);
        section.Children.Add(heading);
        // The entries' fill 8 past the text's edge, as the list's.
        var list = new StackPanel { Margin = new Thickness(-Space.S, 0, -Space.S, 0) };
        for (var i = 0; i < turns.Count; i++) list.Children.Add(ConversationTurn(i + 1, turns[i], turns[i].Id == current.Id));
        section.Children.Add(list);
        return section;
    }

    /// <summary>One turn of a conversation (WO-99): its number, its question on one line, the start of its answer under it.</summary>
    private FrameworkElement ConversationTurn(int number, DictationRecord turn, bool current)
    {
        var questionText = turn.RawText.Length == 0 ? L("（没有文字）", "(no text)") : ListLine.Of(turn.RawText);
        var answerLine = ListLine.Of(turn.Answer ?? "");
        if (answerLine.Length == 0) answerLine = turn.Error ?? L("（没有答案）", "(no answer)");
        var numeral = Ui.Text(UsageFormat.Count(number), TextRole.Detail, Sheet.SecondaryBrush);
        numeral.MinWidth = Space.L;
        numeral.TextAlignment = TextAlignment.Right;
        // Each on one line: the start of a question and of its answer (the turn opens the whole).
        var question = TrimAudit.Expected(Ui.Text(questionText, TextRole.Body, Sheet.PrimaryBrush));
        question.MaxLines = 1;
        question.TextTrimming = TextTrimming.CharacterEllipsis;
        var answer = TrimAudit.Expected(Ui.Text(answerLine, TextRole.Detail, Sheet.SecondaryBrush));
        answer.MaxLines = 1;
        answer.TextTrimming = TextTrimming.CharacterEllipsis;
        var texts = new StackPanel { Spacing = 2, Children = { question, answer } };
        var row = new Grid { ColumnSpacing = Space.S };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(numeral);
        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);
        var marker = current ? L("当前问题", "Current question") : L("显示这个问题", "Show this question");
        var button = new Button
        {
            Content = row,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(Space.S),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            BorderThickness = new Thickness(0),
            // The turn shown on the selected entry's fill; the others quiet until the pointer is over them.
            Background = current ? Sheet.ControlFillBrush : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        ToolTipService.SetToolTip(button, marker);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"{UsageFormat.Count(number)}. {questionText}");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(button, answerLine);
        if (current) Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(button, marker);
        var id = turn.Id;
        if (!current) button.Click += (_, _) => SelectRecord(id);
        return button;
    }

    private FrameworkElement Detail(DictationRecord record)
    {
        // The facts as chips (round 9): the duration, the words said (not what snippets put in), the cost, then a
        // translation or an edit, the app profile it was made with and the recommended strength that applied, if any,
        // and "On-device (offline)" when the network was down for some of it.
        var chips = new List<(string Text, string Glyph)> { (Formatting.DurationLabel(record.Duration), Glyphs.Timer) };
        // A follow-up's "Follow-up to: …" chip opens the conversation's first question (WO-97).
        string? followUpChip = null, followUpTarget = null;
        // The conversation it's part of (WO-99), shown under the answer; found once.
        var turns = _history.Conversation(record);
        var words = WordCount.Count(record.FinalText);
        if (words > 0) chips.Add((L($"{UsageFormat.Count(words)} 字", $"{UsageFormat.Count(words)} words"), Glyphs.Paragraph));
        if (record.Cost is { } cost) chips.Add((UsageFormat.Money(cost), Glyphs.Money));
        if (record.Translation is { } translation) chips.Add((L($"翻译 → {translation.DisplayName}", $"Translation → {translation.DisplayName}"), Glyphs.Translate));
        if (record.IsCommand)
        {
            var length = record.SelectionLength is { } count ? UsageFormat.Count(count) : "?";
            chips.Add((L($"编辑选中文字（{length} 字符）", $"Edited a selection ({length} characters)"), Glyphs.Edit));
        }
        if (record.IsAsk)
        {
            chips.Add(record.SelectionLength is { } asked
                ? (L($"关于选中文字的提问（{UsageFormat.Count(asked)} 字符）", $"Question about a selection ({UsageFormat.Count(asked)} characters)"), Glyphs.Help)
                : (L("提问", "Question"), Glyphs.Help));
            // A follow-up (WO-88): the conversation's first question, while History still has it. Not while the
            // conversation is shown under the answer, which says it already (WO-104): only for a follow-up left alone.
            if (record.AskThread is { } root && turns.Count == 0)
            {
                if (_history.Records.FirstOrDefault(r => r.Id == root) is { } first)
                {
                    // Cut by text element, as macOS counts characters (WO-97): an emoji is never split.
                    var question = TextMetrics.CharacterCount(first.RawText) > 40
                        ? new System.Globalization.StringInfo(first.RawText).SubstringByTextElements(0, 40) + "…"
                        : first.RawText;
                    followUpChip = L($"追问：{question}", $"Follow-up to: {question}");
                    followUpTarget = first.Id;
                    chips.Add((followUpChip, Glyphs.Message));
                }
                else
                {
                    chips.Add((L("追问", "Follow-up"), Glyphs.Message));
                }
            }
        }
        // The custom mode it ran (WO-125), by the name it had then.
        if (record.IsCustom && record.CustomModeName is { } mode) chips.Add((mode, Glyphs.Sparkle));
        if (record.ProfileName is { } profile) chips.Add((profile, Glyphs.AllApps));
        if (AppCategories.From(record.Recommendation) is { } kind)
        {
            var strength = kind.Strength().DisplayName();
            chips.Add((L($"推荐设置：{strength}", $"Recommended: {strength}"), Glyphs.Wand));
        }
        // Recognised on this PC while the network was down: Re-transcribe asks the provider again.
        if (record.OnDeviceChunks is { Count: > 0 }) chips.Add((L("本机识别（离线）", "On-device (offline)"), Glyphs.Cloud));

        // The date in Title2, any status and the play control at its end; the facts under it as chips. As macOS's
        // abbreviated date ("Dec 14, 2026", no weekday), then the time, apart: a narrow card shortens the day and never
        // loses the time (round 9b judge: the long date cut the time off at every size).
        var culture = Formatting.DateCulture;
        var local = record.Date.ToLocalTime();
        var fullDay = local.ToString(DayMonthYearPattern(culture.DateTimeFormat), culture);
        var time = local.ToString("t", culture);
        // Where the whole date doesn't fit, a date of this year drops its year before it's ever cut ("Dec 19 · 10:50 AM",
        // round 11a, as macOS).
        var shortDay = local.Year == DateTime.Now.Year ? local.ToString(DayMonthPattern(culture.DateTimeFormat), culture) : null;
        var day = Ui.Text(fullDay, TextRole.Title2);
        day.MaxLines = 1;
        day.TextTrimming = TextTrimming.CharacterEllipsis;
        var clock = Ui.Text(time, TextRole.Title2);
        clock.MaxLines = 1;
        clock.Margin = new Thickness(Space.XS, 0, 0, 0);
        var date = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            Children = { day, clock },
        };
        // The day gets what the time leaves of the column.
        var dateColumn = new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { date } };
        dateColumn.SizeChanged += (_, e) =>
        {
            var unbounded = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
            day.Text = fullDay;
            clock.Text = time;
            day.MaxWidth = double.PositiveInfinity;
            day.Measure(unbounded);
            clock.Measure(unbounded);
            if (shortDay != null && day.DesiredSize.Width + clock.DesiredSize.Width > e.NewSize.Width)
            {
                day.Text = shortDay;
                clock.Text = "· " + time;
                clock.Measure(unbounded);
            }
            day.MaxWidth = Math.Max(0, e.NewSize.Width - clock.DesiredSize.Width);
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(date, fullDay + " " + time);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(date, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        var trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, VerticalAlignment = VerticalAlignment.Center };
        if (record.Status != DictationStatus.Done)
        {
            // A status as a sheet says one (round 11 §2): a dot and the word, no pill.
            var tint = Palette.Brush(record.Status.Tint());
            var status = Ui.Text(record.Status.Label(), TextRole.Detail, tint);
            status.VerticalAlignment = VerticalAlignment.Center;
            trailing.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Space.XS, VerticalAlignment = VerticalAlignment.Center,
                Children = { new Ellipse { Width = 6, Height = 6, Fill = tint, VerticalAlignment = VerticalAlignment.Center }, status },
            });
        }
        if (record.IsPlayable) trailing.Children.Add(PlaybackControl(record));
        // The facts as a quiet line (round 11): each a small glyph and its words in the secondary colour.
        var facts = new ChipPanel { Spacing = Space.M, LineSpacing = Space.XS };
        foreach (var (text, glyph) in chips)
        {
            var icon = Ui.Icon(glyph, IconSize.Small, Sheet.SecondaryBrush);
            icon.VerticalAlignment = VerticalAlignment.Center;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            var fact = Ui.Text(text, TextRole.Detail, Sheet.SecondaryBrush);
            fact.VerticalAlignment = VerticalAlignment.Center;
            var chip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { icon, fact } };
            if (followUpTarget is { } target && ReferenceEquals(text, followUpChip))
            {
                // A link to the conversation's first question (WO-97): underlined, a hand over it, selected on a click.
                fact.TextDecorations = Windows.UI.Text.TextDecorations.Underline;
                var link = new HyperlinkButton
                {
                    Content = chip, Padding = new Thickness(0), MinWidth = 0, MinHeight = 0, Foreground = Sheet.SecondaryBrush,
                };
                ToolTipService.SetToolTip(link, L("显示第一个问题", "Show the first question"));
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(link, text);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(link, L("显示第一个问题", "Show the first question"));
                link.Click += (_, _) => SelectRecord(target);
                facts.Children.Add(link);
                continue;
            }
            facts.Children.Add(chip);
        }
        var header = new Grid
        {
            Padding = new Thickness(Space.L),
            ColumnSpacing = Space.S,
            RowSpacing = Space.S,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
            },
        };
        header.Children.Add(dateColumn);
        Grid.SetColumn(trailing, 1);
        header.Children.Add(trailing);
        Grid.SetRow(facts, 1);
        Grid.SetColumnSpan(facts, 2);
        header.Children.Add(facts);

        // The text scrolls under the floating bar; its last line clears it.
        var body = new StackPanel { Spacing = Space.L, Padding = new Thickness(Space.L, Space.L, Space.L, Space.L + BarClearance) };
        // A long comparison's place, for the bar's "‹ 2 of 5 ›" (WO-93).
        var navigation = new ChangeNavigation();
        if (record.Status == DictationStatus.Cancelled)
        {
            var until = Formatting.ShortStamp(CancelPolicy.Expiry(record.Date));
            body.Children.Add(new NoticeBar(Glyphs.ErrorBadge, Tint.Gray,
                L($"已取消，没有插入。这条会保留到 {until}，之前可以复制或重新转写。",
                  $"Cancelled, so nothing was inserted. It's kept until {until} to copy or re-transcribe.")));
        }
        if (record.IsFile && record.SourceName is { } name) body.Children.Add(FileName(name));
        if (record.Error is { } error) body.Children.Add(new NoticeBar(Glyphs.Warning, Tint.Orange, error));
        // WO-205: what the capsule said when it went in, quieter than an error.
        else if (ModeAnswerCheck.Parse(record.ModeFault) is { } fault) body.Children.Add(new NoticeBar(Glyphs.Warning, Tint.Gray, fault.Note(record.ModeMissing)));
        if (_files.Progress(record.Id) is { } progress)
        {
            var label = Ui.Text(progress.Label, TextRole.RowTitle, Sheet.SecondaryBrush);
            var bar = FileProgressBar(progress);
            _detailProgress = (label, bar);
            body.Children.Add(new StackPanel { Spacing = 8, Margin = new Thickness(0, 40, 0, 40), Children = { label, bar } });
        }
        else if (record.OutputText.Length == 0 && record.Status is DictationStatus.Recording or DictationStatus.Processing)
        {
            body.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 40, 0, 40),
                Children =
                {
                    new ProgressRing { IsActive = true, Width = 16, Height = 16 },
                    Ui.Text(record.Status == DictationStatus.Recording ? L("正在录音…", "Recording…") : L("正在处理…", "Processing…"),
                            TextRole.RowTitle, Sheet.SecondaryBrush),
                },
            });
        }
        else
        {
            var text = Ui.Text(record.OutputText.Length == 0 ? L("（没有文字）", "(no text)") : record.OutputText, TextRole.Reading,
                               record.OutputText.Length == 0 ? Sheet.SecondaryBrush : Sheet.PrimaryBrush, wrap: true);
            text.IsTextSelectionEnabled = true;
            body.Children.Add(text);
            // A question's answer, as its card showed it (WO-75).
            if (record.IsAsk && record.Answer is { } answer)
            {
                var answered = new StackPanel { Spacing = Space.XS };
                // The heading, and a Copy that copies the answer as it came (WO-90).
                var answerHeader = new Grid { ColumnSpacing = Space.S };
                answerHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                answerHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var heading = Ui.Text(L("答案", "Answer"), TextRole.Headline, Sheet.SecondaryBrush);
                heading.VerticalAlignment = VerticalAlignment.Center;
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3);
                answerHeader.Children.Add(heading);
                // A link that copies the question (WO-97): the bar's Copy and Ctrl+C copy the answer as it came.
                var question = record.OutputText;
                var copyQuestion = Sheet.Link(L("复制问题", "Copy question"), () => TextInserter.CopyToClipboard(question));
                copyQuestion.IsEnabled = question.Length > 0;
                Grid.SetColumn(copyQuestion, 1);
                answerHeader.Children.Add(copyQuestion);
                answered.Children.Add(answerHeader);
                // As the card draws it (WO-90): "--hard" kept whole, the command line monospaced. Not selectable, as on
                // the card: what's drawn carries word joiners, and a selection would copy them into a terminal; Copy
                // gives the answer as it came.
                var reply = Ui.Text("", TextRole.Reading, Sheet.PrimaryBrush, wrap: true);
                AskCardWindow.ShowStyled(reply, answer);
                answered.Children.Add(reply);
                body.Children.Add(answered);
            }
            // The conversation it's part of (WO-99): every turn, oldest first, this one marked.
            if (turns.Count > 0) body.Children.Add(Conversation(record, turns));
            // What clean-up changed, right under the text (WO-174).
            if (ShowsCleanupChanges(record))
            {
                body.Children.Add(CleanupChanges(record, navigation));
            }
            else if (record.PolishedText != null && record.RawText.Length > 0)
            {
                body.Children.Add(Disclosure(L("原始转写", "Raw transcript"), EarlierText(record.RawText)));
            }
            // What was said, before snippets replaced their triggers.
            if (record.InsertedText != null) body.Children.Add(Disclosure(L("快捷短语替换前", "Before snippets"), EarlierText(record.FinalText)));
            // The texts Redo replaced (WO-142, WO-136's "Before the redo" among them), newest first: always closed at first
            // (WO-174), open in the picture that shows them. Using one draws the detail again, from its top.
            var versions = record.Versions;
            if (versions.Count > 0)
            {
                var holder = new Border();
                body.Children.Add(Disclosure(VersionsTitle(versions), holder, UISnapshots.HistoryVersionsOpen,
                                             open => { if (open) holder.Child ??= EarlierVersions(record, versions); }));
            }
            // Where the text went and where the wait after letting go of the key went (round 9b).
            var details = HistoryDetails.Rows(record.Timing);
            if (details.Count > 0) body.Children.Add(DetailsList(details));
        }

        // The actions float over the text's bottom edge (round 9), centred, 16 above the card's: Copy, Re-transcribe (or
        // Cancel), More (⋯: clean up again, translate, the recording), then Delete after a divider, as quiet buttons in
        // the bar's acrylic (round 9b judge: bordered buttons in a bordered bar, stretched across the pane). Copy and
        // Re-transcribe keep their labels when they fit (they do at the default size), otherwise every action is an icon
        // (WO-20); the bar is never wider than the pane less 16 either side.
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS };
        var leading = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS };
        var labelledActions = new List<RowAction>();
        // Whether the labels show, the width the actions want labelled with Copy's label as it is and as "Copied"
        // (measured once), the room the bar leaves them, and whether the copy confirmation shows: as macOS's
        // ViewThatFits, the choice is made again while "Copied" shows, so the confirmation never clips the bar.
        bool? labelled = null;
        var labelledWidth = 0.0;
        var copiedWidth = 0.0;
        var measured = false;
        var copying = false;
        var room = 0.0;
        var copyIcon = Ui.Icon(Glyphs.Copy, IconSize.Medium);
        // On a question it copies the answer (WO-97), and its tooltip says so.
        var copyAction = RowAction.Make(copyIcon, L("复制", "Copy"), help: record.CopiesAnswer ? L("复制答案", "Copy answer") : null,
                                        out var copyContent);
        var copy = new Button { Content = copyContent, IsEnabled = record.CopiedText.Length > 0 };
        FloatingActionBar.Quiet(copy);
        copyAction.Attach(copy);
        copy.Click += async (_, _) =>
        {
            TextInserter.CopyToClipboard(record.CopiedText);
            copying = true;
            copyAction.Rename(L("已复制", "Copied"));
            Ui.SetGlyph(copyIcon, Glyphs.CheckMark);
            ChooseLabels();
            // One feedback timing everywhere (WO-20).
            await Task.Delay(Motion.Feedback);
            copying = false;
            copyAction.Rename(L("复制", "Copy"));
            Ui.SetGlyph(copyIcon, Glyphs.Copy);
            ChooseLabels();
        };
        labelledActions.Add(copyAction);
        leading.Children.Add(copy);
        var active = _files.IsActive(record.Id);
        if (active)
        {
            var cancelAction = RowAction.Make(Ui.Icon(Glyphs.Cancel, IconSize.Medium), L("取消", "Cancel"), help: null, out var cancelContent);
            var cancel = new Button { Content = cancelContent };
            FloatingActionBar.Quiet(cancel);
            cancelAction.Attach(cancel);
            cancel.Click += (_, _) => _files.Cancel(record.Id);
            labelledActions.Add(cancelAction);
            leading.Children.Add(cancel);
        }
        else if (record.HasAudio && record.IsFile)
        {
            // A file goes back through the file queue: a long one mustn't hold up dictating.
            var againAction = RowAction.Make(Ui.Icon(Glyphs.Refresh, IconSize.Medium), L("重新转写", "Re-transcribe"),
                                             L("用保存的音频重新转写", "Transcribes the saved audio again"), out var againContent);
            var again = new Button { Content = againContent };
            FloatingActionBar.Quiet(again);
            againAction.Attach(again);
            again.Click += (_, _) => _files.Retry(record);
            labelledActions.Add(againAction);
            leading.Children.Add(again);
        }
        // An edit of a selection can't be run again without its selection, which isn't kept.
        if (record.HasAudio && !active && !record.IsFile && !record.IsRequest)
        {
            var retryAction = RowAction.Make(Ui.Icon(Glyphs.Refresh, IconSize.Medium), L("重新转写", "Re-transcribe"),
                                             L("完成后复制到剪贴板", "Copies the result to the clipboard"), out var retryContent);
            var retry = new Button { Content = retryContent, IsEnabled = _controller.State == SessionPhase.Idle };
            FloatingActionBar.Quiet(retry);
            retryAction.Attach(retry);
            retry.Click += (_, _) => _controller.Retry(record, paste: false);
            labelledActions.Add(retryAction);
            leading.Children.Add(retry);
        }
        // More (⋯, round 9b), in HistoryMenus' order (WO-163), as on macOS: a dictation's Clean up again › and Translate
        // into › (they copy the result) and As a mode ›, a file's As a mode ›; then Export › (a file's subtitles and text
        // with timestamps, then the recording as WAV); then Show recording in File Explorer.
        var moreItems = RedoMenu.More(record, modesOn: _settings.CustomModes.Any(m => m.IsOn), active: active);
        if (moreItems.Count > 0)
        {
            // An icon in both tiers; a check for a moment once the recording is saved.
            var moreName = L("更多操作", "More actions");
            // Windows' own "more" glyph (Segoe Fluent Icons, a FontIcon's default font): the app's icon font has none.
            var moreIcon = new FontIcon { Glyph = "\uE712", FontSize = IconSize.Medium };
            var savedIcon = Ui.Icon(Glyphs.CheckMark, IconSize.Medium);
            savedIcon.Visibility = Visibility.Collapsed;
            var menu = new MenuFlyout();
            void ShowSaved(bool saved)
            {
                moreIcon.Visibility = saved ? Visibility.Collapsed : Visibility.Visible;
                savedIcon.Visibility = saved ? Visibility.Visible : Visibility.Collapsed;
            }
            foreach (var entry in moreItems)
            {
                foreach (var flyoutItem in MoreEntries(record, entry, ShowSaved)) menu.Items.Add(flyoutItem);
            }
            var more = new Button { Content = new Grid { Children = { moreIcon, savedIcon } }, Flyout = menu };
            FloatingActionBar.Quiet(more);
            more.Padding = RowAction.ButtonPadding;
            Ui.Label(more, moreName);
            leading.Children.Add(more);
        }
        void ApplyLabels(bool show)
        {
            foreach (var action in labelledActions) action.SetLabelled(show);
        }
        double MeasureLabelled()
        {
            ApplyLabels(true);
            leading.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            return leading.DesiredSize.Width;
        }
        void ChooseLabels()
        {
            if (!measured) return;
            var width = copying ? copiedWidth : labelledWidth;
            // Labelled again only with 2 DIP to spare, so a width right at the boundary doesn't flicker between the two.
            var next = room >= width + (labelled == false ? 2 : 0);
            if (next == labelled) return;
            labelled = next;
            ApplyLabels(next);
            leading.InvalidateMeasure();
        }
        // "‹ 2 of 5 ›" first while a long comparison shows (WO-93), so its navigation stays on screen: Previous, the changed
        // block at hand among the changed blocks ("– of 5" before any), Next, and a divider before Copy. Each arrow is off
        // at its end; their tooltips name [ and ].
        var changePrevious = new Button { Content = new FontIcon { Glyph = "\uE76B", FontSize = IconSize.Medium } };
        FloatingActionBar.Quiet(changePrevious);
        changePrevious.Padding = RowAction.ButtonPadding;
        Ui.Label(changePrevious, L("上一处", "Previous"));
        ToolTipService.SetToolTip(changePrevious, L("上一处改动（[）", "Previous change ([)"));
        changePrevious.Click += (_, _) => navigation.Step?.Invoke(-1);
        var changeNext = new Button { Content = new FontIcon { Glyph = "\uE76C", FontSize = IconSize.Medium } };
        FloatingActionBar.Quiet(changeNext);
        changeNext.Padding = RowAction.ButtonPadding;
        Ui.Label(changeNext, L("下一处", "Next"));
        ToolTipService.SetToolTip(changeNext, L("下一处改动（]）", "Next change (])"));
        changeNext.Click += (_, _) => navigation.Step?.Invoke(1);
        var changePlace = Ui.Text("", TextRole.Body);
        changePlace.MaxLines = 1;
        changePlace.VerticalAlignment = VerticalAlignment.Center;
        changePlace.Margin = new Thickness(Space.XS, 0, Space.XS, 0);
        var changeDivider = new Rectangle
        {
            Width = 1,
            Height = Space.L,
            Fill = Palette.Theme("DividerStrokeColorDefaultBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Space.XS, 0, Space.XS, 0),
        };
        var changeItems = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Space.XS,
            Visibility = Visibility.Collapsed,
            Children = { changePrevious, changePlace, changeNext, changeDivider },
        };
        buttons.Children.Add(changeItems);
        buttons.Children.Add(leading);
        var delete = new Button
        {
            Content = Ui.Icon(Glyphs.Delete, IconSize.Medium, Palette.Brush(Tint.Red)),
            // Nor while it's the dictation being recorded or processed (WO-79).
            IsEnabled = !active && !_controller.IsWorkingOn(record.Id),
        };
        FloatingActionBar.Quiet(delete);
        delete.Padding = RowAction.ButtonPadding;
        Ui.Label(delete, L("删除", "Delete"));
        // At once, recording too, with "Deleted dictation · Undo" over the bar instead of a confirmation (WO-69).
        delete.Click += (_, _) => DeleteWithUndo(record);
        var separator = new Rectangle
        {
            Width = 1,
            Height = Space.L,
            Fill = Palette.Theme("DividerStrokeColorDefaultBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Space.XS, 0, Space.XS, 0),
        };
        buttons.Children.Add(separator);
        buttons.Children.Add(delete);
        // The bar: FloatingActionBar's acrylic, corners and shadow, centred over the text and sized to its buttons.
        var floating = FloatingActionBar.Make(Array.Empty<ICommandBarElement>());
        floating.Child = buttons;
        floating.HorizontalAlignment = HorizontalAlignment.Center;
        floating.Margin = new Thickness(Space.L, 0, Space.L, Space.L);

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        // The bar's own row under the text, while it's docked (WO-114).
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        // The text's column (WO-99): at most DetailTextWidth wide, so lines stay readable in a wide window.
        layout.Children.Add(TextColumn(header));
        var topDivider = new Rectangle { Height = 1, Fill = Sheet.HairlineBrush, IsHitTestVisible = false };
        Grid.SetRow(topDivider, 1);
        layout.Children.Add(topDivider);
        var scroll = new ScrollViewer { Content = TextColumn(body), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        // As it scrolls, the changed block nearest its middle becomes the one at hand (WO-93).
        navigation.Attach(scroll);
        Grid.SetRow(scroll, 2);
        layout.Children.Add(scroll);
        // Lines fade out over the detail's last 24 px rather than meet the window's edge mid-glyph (round 9c, as macOS's
        // mask): a gradient into the sheet's page over the text's foot, under the bar.
        var fade = PageFade(DetailFade, BarBand);
        Grid.SetRow(fade, 2);
        layout.Children.Add(fade);
        // Docked, the text ends above the bar, so the fade alone stands there (WO-191: a line was cut through its middle).
        var dockedFade = PageFade(DetailFade);
        Grid.SetRow(dockedFade, 2);
        layout.Children.Add(dockedFade);
        // Centred under the text's column (WO-99), not the whole pane.
        var barHost = TextColumn(floating);
        barHost.VerticalAlignment = VerticalAlignment.Bottom;
        Grid.SetRow(barHost, 2);
        layout.Children.Add(barHost);
        // Narrowed or one at a time (WO-114), the bar sits under the text's last line, never over it, while the text
        // scrolls; at the default and wide sizes it floats over the text's foot as before.
        _dockBar = docked =>
        {
            Grid.SetRow(barHost, docked ? 3 : 2);
            fade.Visibility = docked ? Visibility.Collapsed : Visibility.Visible;
            dockedFade.Visibility = docked ? Visibility.Visible : Visibility.Collapsed;
            // Scrolled to its end, the last line stands clear of the fade.
            body.Padding = new Thickness(Space.L, Space.L, Space.L, docked ? DetailFade + Space.S : Space.L + BarClearance);
            floating.Margin = new Thickness(Space.L, docked ? Space.S : 0, Space.L, Space.L);
        };
        _dockBar(_layout.Compact);
        // The labels are chosen from the room the card leaves the bar: what the actions want labelled is measured once,
        // the first time the card is laid out (this detail is rebuilt for another dictation or language), never per pixel.
        var barWidth = 0.0;
        layout.SizeChanged += (_, e) =>
        {
            if (!measured)
            {
                measured = true;
                // With "Copy", and with "Copied", the label the confirmation shows for 1.5 s.
                labelledWidth = MeasureLabelled();
                // As tall without its labels (WO-197): docked, the bar takes its height from the text's, whose place in the
                // changes it shows, so it mustn't grow or shrink with that.
                leading.MinHeight = leading.DesiredSize.Height;
                copyAction.Rename(L("已复制", "Copied"));
                copiedWidth = MeasureLabelled();
                if (!copying) copyAction.Rename(L("复制", "Copy"));
                // Measuring left the labels shown: make the choice below apply one again.
                labelled = null;
            }
            barWidth = Math.Min(e.NewSize.Width, DetailColumn);
            FitBar();
        };
        navigation.Changed += ShowPlace;
        return layout;

        // The room the bar leaves the actions: the card's width less 16 either side and the bar's own chrome (its padding
        // and border, "‹ 2 of 5 ›" while it shows, the separator with its margins, Delete and the spacing).
        void FitBar()
        {
            if (!measured) return;
            var unbounded = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
            separator.Measure(unbounded);
            delete.Measure(unbounded);
            changeItems.Measure(unbounded);
            var placeWidth = changeItems.Visibility == Visibility.Visible ? changeItems.DesiredSize.Width + buttons.Spacing : 0;
            var chrome = floating.Padding.Left + floating.Padding.Right + floating.BorderThickness.Left + floating.BorderThickness.Right
                         + separator.DesiredSize.Width + delete.DesiredSize.Width + 2 * buttons.Spacing + placeWidth;
            var widest = Math.Max(0, barWidth - 2 * Space.L);
            floating.MaxWidth = widest;
            room = widest - chrome;
            ChooseLabels();
        }

        // "‹ 2 of 5 ›" as the comparison shows, goes or scrolls (WO-93).
        void ShowPlace()
        {
            var count = navigation.Count;
            changeItems.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (count > 0)
            {
                var position = navigation.Position;
                var at = position >= 0 ? UsageFormat.Count(position + 1) : "–";
                var total = UsageFormat.Count(count);
                changePlace.Text = L($"{at}/{total}", $"{at} of {total}");
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(changePlace, position < 0
                    ? (count == 1 ? L("共 1 段改动", "1 changed paragraph") : L($"共 {total} 段改动", $"{total} changed paragraphs"))
                    : L($"第 {at} 段改动，共 {total} 段", $"Changed paragraph {at} of {total}"));
                changePrevious.IsEnabled = position != 0;
                changeNext.IsEnabled = position != count - 1;
            }
            FitBar();
        }
    }

    /// <summary>
    /// One of the detail's actions as History's row tiers it (WO-20): an icon and a label the row can hide. Its accessible
    /// name is always its label; its tooltip is its help while labelled, and its label once only the icon shows.
    /// </summary>
    private sealed class RowAction
    {
        private readonly TextBlock _label;
        private readonly string? _help;
        private FrameworkElement? _element;
        private bool _labelled = true;

        private RowAction(TextBlock label, string? help)
        {
            _label = label;
            _help = help;
        }

        /// <summary>The content of an action's button, icon then label, and the action; <see cref="Attach"/> it to the button.</summary>
        public static RowAction Make(FontIcon icon, string label, string? help, out StackPanel content)
        {
            var text = Ui.Text(label, TextRole.Body);
            // A margin rather than the panel's spacing, so the icon alone has no gap after it.
            text.Margin = new Thickness(Space.XS, 0, 0, 0);
            content = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, text } };
            return new RowAction(text, help);
        }

        /// <summary>
        /// An action's padding, labelled or not: 8 either side rather than a text button's 11 (ButtonPadding), so at the
        /// default window size Copy and Re-transcribe keep their labels (round-4 visual note 1), and an icon alone is a
        /// square-ish button.
        /// </summary>
        public static Thickness ButtonPadding => new(Space.S, 5, Space.S, 6);

        public void Attach(FrameworkElement element)
        {
            _element = element;
            if (element is Control control) control.Padding = ButtonPadding;
            Update();
        }

        /// <summary>"Copy" becoming "Copied" and back.</summary>
        public void Rename(string label)
        {
            _label.Text = label;
            Update();
        }

        public void SetLabelled(bool labelled)
        {
            if (_labelled == labelled) return;
            _labelled = labelled;
            _label.Visibility = labelled ? Visibility.Visible : Visibility.Collapsed;
            Update();
        }

        private void Update()
        {
            if (_element == null) return;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_element, _label.Text);
            ToolTipService.SetToolTip(_element, _labelled ? _help : _label.Text);
        }
    }

    /// <summary>
    /// Plays the dictation's recording, and while it's playing or paused shows how far it has got. Selecting another
    /// dictation or leaving History stops it.
    /// </summary>
    private FrameworkElement PlaybackControl(DictationRecord record)
    {
        var player = RecordingPlayer.Shared;
        var time = Ui.Text("", TextRole.Caption, Ui.Secondary);
        time.VerticalAlignment = VerticalAlignment.Center;
        var icon = Ui.Icon(Glyphs.Play, IconSize.Regular, filled: true);
        // The microphone would hear it. A 32 px circle (round 9).
        var button = new Button
        {
            Content = icon,
            IsEnabled = _controller.State == SessionPhase.Idle,
            Width = PlaySide,
            Height = PlaySide,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(PlaySide / 2),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { time, button } };
        void Refresh()
        {
            var current = player.RecordId == record.Id;
            var playing = current && player.IsPlaying;
            time.Visibility = current ? Visibility.Visible : Visibility.Collapsed;
            if (current) time.Text = $"{Clock(player.Elapsed)} / {Clock(Math.Round(player.Duration))}";
            Ui.SetGlyph(icon, playing ? Glyphs.Pause : Glyphs.Play, filled: true);
            Ui.Label(button, playing ? L("暂停", "Pause") : L("播放录音", "Play recording"));
        }
        button.Click += async (_, _) =>
        {
            if (player.Toggle(record)) return;
            await Exports.ShowDialog(XamlRoot, L("无法播放录音", "Couldn't play the recording"),
                                     L("录音文件已损坏或无法读取。", "The recording is damaged or can't be read."));
        };
        panel.Loaded += (_, _) =>
        {
            player.Changed -= Refresh;
            player.Changed += Refresh;
            Refresh();
        };
        panel.Unloaded += (_, _) => player.Changed -= Refresh;
        Refresh();
        return panel;
    }

    /// <summary>The play control's side.</summary>
    private const double PlaySide = 32;

    /// <summary>"0:07", "12:40": minutes and seconds, cut down to the second.</summary>
    private static string Clock(double seconds)
    {
        var whole = Math.Max(0, (int)seconds);
        return $"{whole / 60}:{whole % 60:00}";
    }

    /// <summary>
    /// The More menu's items for one of <see cref="RedoMenu.More"/>'s (WO-163), made new each time (an item has one parent).
    /// <paramref name="showSaved"/> shows the check on the ⋯ button for a moment once the recording is saved.
    /// </summary>
    private IEnumerable<MenuFlyoutItemBase> MoreEntries(DictationRecord record, HistoryMenuItem entry, Action<bool> showSaved)
    {
        switch (entry.Id)
        {
            case HistoryMenus.Id.CleanUpAgain:
                return [RedoMenu.CleanUpItem(record, _controller)];
            case HistoryMenus.Id.TranslateInto:
                return [RedoMenu.TranslateItem(record, _controller)];
            case HistoryMenus.Id.AsMode:
                return RedoMenu.ModeItems(record, _controller).ToList();
            case HistoryMenus.Id.Export:
                var export = new MenuFlyoutSubItem { Text = L("导出", "Export") };
                foreach (var child in entry.Children)
                {
                    foreach (var childItem in MoreEntries(record, child, showSaved)) export.Items.Add(childItem);
                }
                return [export];
            case HistoryMenus.Id.TimedNote:
                // A file transcribed before 3.21.0 kept no times: this says how to get them.
                return [new MenuFlyoutItem { Text = L("重新转写这个文件后才能导出带时间的格式", "Re-transcribe this file to get timed exports"), IsEnabled = false }];
            case HistoryMenus.Id.SubtitlesSrt:
            case HistoryMenus.Id.SubtitlesVtt:
                var format = entry.Id == HistoryMenus.Id.SubtitlesSrt ? Subtitles.Format.Srt : Subtitles.Format.Vtt;
                var subtitles = new MenuFlyoutItem
                {
                    Text = format == Subtitles.Format.Srt ? L("字幕（SRT）…", "Subtitles (SRT)…") : L("字幕（VTT）…", "Subtitles (VTT)…"),
                    IsEnabled = entry.Enabled,
                };
                subtitles.Click += (_, _) => _ = ExportSubtitles(record, format);
                return [subtitles];
            case HistoryMenus.Id.TimestampedText:
            case HistoryMenus.Id.TimestampedMarkdown:
                var textFormat = entry.Id == HistoryMenus.Id.TimestampedText ? Subtitles.TextFormat.Text : Subtitles.TextFormat.Markdown;
                var timed = new MenuFlyoutItem
                {
                    Text = textFormat == Subtitles.TextFormat.Text ? L("带时间戳的文本…", "Text with timestamps…") : L("带时间戳的 Markdown…", "Markdown with timestamps…"),
                    IsEnabled = entry.Enabled,
                };
                timed.Click += (_, _) => _ = ExportTimestamped(record, textFormat);
                return [timed];
            case HistoryMenus.Id.SaveRecording:
                var save = new MenuFlyoutItem
                {
                    Text = L("录音（WAV）…", "Recording (WAV)…"),
                    // Still being written while it records; a copy then would stop part way.
                    IsEnabled = record.Status is not (DictationStatus.Recording or DictationStatus.Processing),
                };
                // The item's old name, for a screen reader and UI Automation.
                Ui.Label(save, L("将录音另存为…", "Save recording…"));
                save.Click += async (_, _) => await SaveRecording(record, showSaved);
                return [save];
            case HistoryMenus.Id.ShowRecording:
                var reveal = new MenuFlyoutItem { Text = L("在文件资源管理器中显示录音", "Show recording in File Explorer") };
                reveal.Click += (_, _) => RevealRecording(record);
                return [reveal];
            case HistoryMenus.Id.Divider:
                return [new MenuFlyoutSeparator()];
            default:
                return [];
        }
    }

    /// <summary>
    /// Saves a transcribed file's transcript as text or Markdown with a timestamp before each paragraph (WO-162), where the
    /// user chooses, under the file's own name: from its transcript, never a mode's rewrite, made and written off the UI
    /// thread. UTF-8 with no BOM, "\n" line ends.
    /// </summary>
    private async Task ExportTimestamped(DictationRecord record, Subtitles.TextFormat format)
    {
        var times = record.ChunkTimes ?? new List<ChunkTime>();
        var texts = new Dictionary<int, string>(record.ChunkTexts);
        var stem = Subtitles.FileStem(record.SourceName);
        await Exports.Save(this, _window.Hwnd, stem, format == Subtitles.TextFormat.Text ? L("纯文本", "Plain text") : "Markdown",
                           Subtitles.Extension(format), () =>
                           {
                               var cues = Subtitles.Cues(times, texts);
                               return new System.Text.UTF8Encoding(false).GetBytes(Subtitles.Timestamped(cues, format, stem));
                           },
                           L("无法导出文本", "Couldn't export the text"));
    }

    private static void RevealRecording(DictationRecord record) => Process.Start("explorer.exe", $"/select,\"{record.AudioPath}\"");

    /// <summary>
    /// Saves a transcribed file's subtitles where the user chooses (WO-153), under the file's own name: cues from its
    /// transcript, never a mode's rewrite, timed by its chunks, made and written off the UI thread. UTF-8 with no BOM.
    /// </summary>
    private async Task ExportSubtitles(DictationRecord record, Subtitles.Format format)
    {
        var times = record.ChunkTimes ?? new List<ChunkTime>();
        var texts = new Dictionary<int, string>(record.ChunkTexts);
        await Exports.Save(this, _window.Hwnd, Subtitles.FileStem(record.SourceName), format == Subtitles.Format.Srt ? "SRT" : "WebVTT",
                           Subtitles.Extension(format), () =>
                           {
                               var cues = Subtitles.Cues(times, texts);
                               return new System.Text.UTF8Encoding(false).GetBytes(format == Subtitles.Format.Srt ? Subtitles.Srt(cues) : Subtitles.Vtt(cues));
                           },
                           L("无法导出字幕", "Couldn't export the subtitles"));
    }

    /// <summary>Copies the recording (16 kHz mono WAV) to where the user chooses; <paramref name="showSaved"/> shows a check for a moment.</summary>
    private async Task SaveRecording(DictationRecord record, Action<bool> showSaved)
    {
        var saved = await Exports.Copy(this, _window.Hwnd, Exports.FileName("OpenTypeless", record.Date, time: true), "WAV", "wav",
                                       record.AudioPath, L("无法保存录音", "Couldn't save the recording"));
        if (!saved) return;
        showSaved(true);
        await Task.Delay(Motion.Feedback);
        showSaved(false);
    }

    // MARK: Transcribing files

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = L("松开即可转写音频或视频文件", "Drop audio or video files to transcribe them");
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var deferral = e.GetDeferral();
        IReadOnlyList<IStorageItem> items;
        try
        {
            items = await e.DataView.GetStorageItemsAsync();
        }
        catch (Exception error)
        {
            AppLog.Debug("files", "couldn't read the dropped files: " + error.Message);
            return;
        }
        finally
        {
            deferral.Complete();
        }
        await OfferFiles(items.Where(item => item.IsOfType(StorageItemTypes.File)).Select(item => item.Path));
    }

    private async Task PickFiles()
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary, ViewMode = PickerViewMode.List };
        foreach (var extension in AudioLoader.Extensions) picker.FileTypeFilter.Add(extension);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _window.Hwnd);
        IReadOnlyList<StorageFile> files;
        try
        {
            files = await picker.PickMultipleFilesAsync();
        }
        catch (Exception error)
        {
            AppLog.Debug("files", "the file picker failed: " + error.Message);
            return;
        }
        await OfferFiles(files.Select(file => file.Path));
    }

    /// <summary>
    /// Before files are transcribed: which ones and how long, what their speech-to-text should cost when the model has a
    /// per-minute price, and whether to clean the text up. Transcribes the audio and video files among
    /// <paramref name="paths"/> if the user goes ahead.
    /// </summary>
    private async Task OfferFiles(IEnumerable<string> paths)
    {
        // Every file dropped or picked at once; the ones that aren't audio or video are said once, as a count (WO-28).
        var files = paths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var media = files.Where(AudioLoader.IsMedia).ToList();
        var skipped = files.Count - media.Count;
        if (media.Count == 0 || _confirming || XamlRoot == null) return;
        if (files.Count > 1) AppLog.Info("files", $"offered {media.Count}, skipped {skipped}");
        _confirming = true;
        try
        {
            var issue = SpeechModel.SetupIssue(_settings);
            var configured = issue == null;
            var cleansUp = _settings.CleansUp;
            var list = new StackPanel();
            var durations = new Dictionary<string, TextBlock>();
            foreach (var path in media)
            {
                if (list.Children.Count > 0) list.Children.Add(new CardDivider());
                var name = Ui.Text(System.IO.Path.GetFileName(path), TextRole.Body);
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                var length = Ui.Text("…", TextRole.Caption, Ui.Secondary);
                length.HorizontalAlignment = HorizontalAlignment.Right;
                durations[path] = length;
                var row = new Grid { ColumnSpacing = Space.S, Padding = new Thickness(Space.M, Space.S, Space.M, Space.S) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(Ui.Icon(AudioLoader.IsVideo(path) ? Glyphs.Video : Glyphs.Volume, 13, Ui.Secondary));
                Grid.SetColumn(name, 1);
                row.Children.Add(name);
                Grid.SetColumn(length, 2);
                row.Children.Add(length);
                list.Children.Add(row);
            }
            var estimate = Ui.Text(L("正在读取文件长度…", "Reading how long the files are…"), TextRole.Caption, Ui.Secondary, wrap: true);
            var skippedLine = skipped > 0 ? Ui.Text(SkippedLine(skipped), TextRole.Caption, Palette.Brush(Tint.Orange), wrap: true) : null;
            var cleanUp = new ToggleSwitch
            {
                IsOn = cleansUp && _settings.FileCleanUp, IsEnabled = cleansUp,
                OnContent = "", OffContent = "", MinWidth = 0,
            };
            var content = new StackPanel
            {
                Spacing = Space.L, Width = 440,
                Children =
                {
                    Card.Make(new ScrollViewer { Content = list, MaxHeight = 200, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }),
                    estimate,
                    Card.Make(new CardRow
                    {
                        Glyph = Glyphs.Paragraph, Title = L("整理文字", "Clean up text"),
                        Subtitle = cleansUp
                            ? L("用整理模型分段整理转写结果，另行计费", "Runs the transcript through the clean-up model, in parts (billed on top)")
                            : _settings.PolishEnabled
                                ? L("文字整理还没有配置服务商", "Clean-up has no provider set up")
                                : L("文字整理已在设置里关闭", "Clean-up is turned off in Settings"),
                        Trailing = cleanUp,
                    }),
                },
            };
            // Under the files, above the estimate, as on macOS.
            if (skippedLine != null) content.Children.Insert(1, skippedLine);
            if (issue is { } missing) content.Children.Add(new NoticeBar(Glyphs.Warning, Tint.Orange, missing.Message));
            content.Children.Add(Ui.Text(L("结果保存在历史记录里，不会粘贴。", "The text is kept in History; nothing is pasted."), TextRole.Caption,
                                         Ui.Secondary, wrap: true));
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = L("转写文件", "Transcribe files"),
                Content = content,
                PrimaryButtonText = L("开始转写", "Transcribe"),
                CloseButtonText = L("取消", "Cancel"),
                DefaultButton = ContentDialogButton.Primary,
                IsPrimaryButtonEnabled = configured,
            };
            if (Application.Current.Resources.TryGetValue("DefaultContentDialogStyle", out var style) && style is Style dialogStyle)
            {
                dialog.Style = dialogStyle;
            }
            _ = Probe();
            ContentDialogResult result;
            try
            {
                result = await dialog.ShowAsync();
            }
            catch (Exception error)
            {
                // Another dialog already open in this window: the files are simply not offered.
                AppLog.Debug("files", "the import dialog couldn't open: " + error.Message);
                return;
            }
            if (result != ContentDialogResult.Primary) return;
            if (cleansUp) _settings.FileCleanUp = cleanUp.IsOn;
            // The newest record is the last file's: show it.
            _selection = null;
            _files.Transcribe(media, cleansUp && _settings.FileCleanUp);

            // Each file's length, or why it can't be transcribed, then the estimate for them all.
            async Task Probe()
            {
                var seconds = 0.0;
                foreach (var path in media)
                {
                    try
                    {
                        // Off the UI thread: opening a file can take a while (a network drive, a large video).
                        var length = await Task.Run(() => AudioLoader.Duration(path));
                        seconds += length;
                        durations[path].Text = length > 0 ? Formatting.DurationLabel(length) : "";
                    }
                    catch (Exception error)
                    {
                        durations[path].Text = FileTranscriptionException.Reading(error).Message;
                        durations[path].Foreground = Palette.Brush(Tint.Orange);
                        durations[path].TextWrapping = TextWrapping.Wrap;
                        durations[path].MaxWidth = 220;
                    }
                }
                estimate.Text = Estimate(seconds);
            }
        }
        finally
        {
            _confirming = false;
        }
    }

    /// <summary>"2 files skipped: not audio or video", once for all of them.</summary>
    private static string SkippedLine(int count) => count == 1
        ? L("已跳过 1 个文件：不是音频或视频", "1 file skipped: not audio or video")
        : L($"已跳过 {count} 个文件：不是音频或视频", $"{count} files skipped: not audio or video");

    /// <summary>"1 h 12 min in all; speech-to-text should cost about $0.43 (whisper-1 at $0.006/min). Silence isn't sent."</summary>
    private string Estimate(double seconds)
    {
        var total = UsageFormat.Duration(seconds);
        if (_settings.SpeechEngine == SpeechEngine.OnDevice)
        {
            return L($"共 {total}，在这台电脑上识别，不收费。静音部分会跳过。", $"{total} in all, recognised on this PC for free. Silence is skipped.");
        }
        var model = _settings.SttModel;
        var price = PriceStore.Shared.Price(_settings.SttProvider, _settings.SttModel);
        if (FileTranscription.EstimatedCost(seconds, price) is { } cost && price?.PerMinute is { } perMinute)
        {
            var rate = UsageFormat.Rate(perMinute);
            var money = UsageFormat.Money(cost);
            return L($"共 {total}，语音转文字预计约 {money}（{model} 每分钟 {rate}）。静音部分不会发送。",
                     $"{total} in all; speech-to-text should cost about {money} ({model} at {rate}/min). Silence isn't sent.");
        }
        return L($"共 {total}。{model} 没有按分钟的价格，无法预估费用。",
                 $"{total} in all. {model} has no per-minute price, so the cost can't be estimated.");
    }
}

/// <summary>
/// The rows of History's "Details" (round 9b): where the text went and where the wait after letting go of the key went,
/// from what was measured (<see cref="DictationTiming"/>). The same rows, in the same order, on macOS.
/// </summary>
internal static class HistoryDetails
{
    internal sealed record Row(string Name, string Value);

    public static List<Row> Rows(DictationTiming? timing)
    {
        var rows = new List<Row>();
        if (timing == null) return rows;
        if (timing.Delivery is { } delivery && DeliveryText(delivery) is { } went) rows.Add(new Row(L("去向", "Went to"), went));
        if (timing.Delivered is { } delivered) rows.Add(new Row(L("松键到出字", "Ready after"), Seconds(delivered)));
        if (timing.Transcription is { } transcription)
        {
            var value = Seconds(transcription);
            if (timing.TranscriptionBackupChunks is { } backup)
            {
                value += backup == 1 ? L("（备用转写 1 段）", " (backup for 1 segment)") : L($"（备用转写 {backup} 段）", $" (backup for {backup} segments)");
            }
            rows.Add(new Row(L("转写", "Transcription"), value));
        }
        if (timing.Polish is { } polish)
        {
            var value = Seconds(polish);
            if (timing.PolishFirstToken is { } first) value += L($"（首字 {Seconds(first)}）", $" (first token {Seconds(first)})");
            if (timing.PolishPartsEarly is { } early && timing.PolishParts is { } parts)
            {
                value += L($" · {early}/{parts} 段提前开始整理", $" · {early} of {parts} parts started early");
            }
            rows.Add(new Row(L("整理", "Clean-up"), value));
        }
        if (timing.PolishModel is { } model)
        {
            rows.Add(new Row(L("整理模型", "Clean-up model"), timing.UsedBackup == true ? L($"{model}（备用）", $"{model} (backup)") : model));
        }
        if (timing.UsedContext == true) rows.Add(new Row(L("上下文", "Context"), L("参考了光标附近的文字", "Text around the cursor")));
        return rows;
    }

    /// <summary>"Pasted at the cursor", "Typed into the Scratchpad", "Copied (no text field)", "Not pasted, on the clipboard".</summary>
    internal static string? DeliveryText(string delivery) => delivery switch
    {
        "pasted" => L("粘贴到光标处", "Pasted at the cursor"),
        "scratchpad" => L("写进了草稿本", "Typed into the Scratchpad"),
        "copied" => L("已复制（没有输入框）", "Copied (no text field)"),
        "failed" => L("没有粘贴上，已在剪贴板", "Not pasted, on the clipboard"),
        _ => null,
    };

    /// <summary>"1.2 s" ("1.2 秒"), as the timing summary writes it.</summary>
    // In the UI language's digits, as the cost beside it ("0,9 s" in German; round 11b).
    internal static string Seconds(double value) => LocalNumbers.Current.Decimal(value, 1, 1) + L(" 秒", " s");
}
