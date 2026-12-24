using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Services;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole)
// design-spacing: strict (scripts/ci/test_design_tokens.py: paddings and spacings on the 4-pt grid)

/// <summary>
/// The settings window's pages (WO-100, WO-217): their raw values are <see cref="TypelessCore.SettingsPages.All"/>, a tab's
/// after its place's ("settings/ai"). What the sidebar lists is <see cref="SettingsPlace"/>.
/// </summary>
public enum SettingsPage { Home, History, Modes, Words, You, Apps, General, Recording, AI }

/// <summary>
/// The sidebar's places, top to bottom (WO-217): what you come back to look at, then what shapes your text, then the app
/// itself. Settings has three pages and Words two, as tabs in the place's head (<see cref="PlaceHead"/>).
/// </summary>
public enum SettingsPlace { Home, History, Modes, Words, Apps, Settings }

/// <summary>How a settings page lays its sections out (WO-101): two columns only where its halves are peers.</summary>
public enum PageLayout
{
    /// <summary>Home and History, which lay out their own content.</summary>
    Own,
    /// <summary>Two groups of similar height side by side (<see cref="SheetColumns"/>), one column when the window is narrow.</summary>
    TwoColumn,
    /// <summary>One column of at most <see cref="Sheet.SinglePageMax"/>, centred, its bounded lists at full width.</summary>
    Single,
}

public static class SettingsPlaceInfo
{
    public static readonly SettingsPlace[] All =
        [SettingsPlace.Home, SettingsPlace.History, SettingsPlace.Modes, SettingsPlace.Words, SettingsPlace.Apps, SettingsPlace.Settings];

    /// <summary>The place's pages, in its tabs' order.</summary>
    public static IReadOnlyList<SettingsPage> Pages(this SettingsPlace place) => place switch
    {
        SettingsPlace.Home => [SettingsPage.Home],
        SettingsPlace.History => [SettingsPage.History],
        SettingsPlace.Modes => [SettingsPage.Modes],
        SettingsPlace.Words => [SettingsPage.Words, SettingsPage.You],
        SettingsPlace.Apps => [SettingsPage.Apps],
        _ => [SettingsPage.General, SettingsPage.Recording, SettingsPage.AI],
    };

    public static string Title(this SettingsPlace place) =>
        place == SettingsPlace.Settings ? L("设置", "Settings") : place.Pages()[0].Title();

    /// <summary>The place's Fluent glyph in the sidebar.</summary>
    public static string Glyph(this SettingsPlace place) => place switch
    {
        SettingsPlace.Home => Glyphs.Home,
        SettingsPlace.History => Glyphs.History,
        SettingsPlace.Modes => Glyphs.Layers,
        SettingsPlace.Words => Glyphs.Dictionary,
        SettingsPlace.Apps => Glyphs.AllApps,
        _ => Glyphs.Options,
    };
}

public static class SettingsPageInfo
{
    public static readonly SettingsPage[] All =
        [SettingsPage.Home, SettingsPage.History, SettingsPage.Modes, SettingsPage.Words, SettingsPage.You, SettingsPage.Apps,
         SettingsPage.General, SettingsPage.Recording, SettingsPage.AI];

    public static string RawValue(this SettingsPage page) => page switch
    {
        SettingsPage.You => "words/you",
        SettingsPage.General => "settings/general",
        SettingsPage.Recording => "settings/recording",
        SettingsPage.AI => "settings/ai",
        _ => page.ToString().ToLowerInvariant(),
    };

    /// <summary>The page's name in a picture's: "settings-ai" in <c>default-en-settings-ai.png</c>. As macOS' <c>SettingsPage.id</c>.</summary>
    public static string PictureName(this SettingsPage page) => page.RawValue().Replace('/', '-');

    /// <summary>The place of the sidebar the page is in.</summary>
    public static SettingsPlace Place(this SettingsPage page) => page switch
    {
        SettingsPage.Home => SettingsPlace.Home,
        SettingsPage.History => SettingsPlace.History,
        SettingsPage.Modes => SettingsPlace.Modes,
        SettingsPage.Words or SettingsPage.You => SettingsPlace.Words,
        SettingsPage.Apps => SettingsPlace.Apps,
        _ => SettingsPlace.Settings,
    };

    /// <summary>Whether the page is one of its place's tabs: <see cref="PlaceHead"/> has its title then, not the page.</summary>
    public static bool IsTab(this SettingsPage page) => page.Place().Pages().Count > 1;

    /// <summary>
    /// The page <paramref name="raw"/> names: today's raw value, or a name an earlier version used
    /// (<see cref="TypelessCore.SettingsPages.Page"/>).
    /// </summary>
    public static SettingsPage? Parse(string? raw) =>
        TypelessCore.SettingsPages.Page(raw) is { } page ? All.Cast<SettingsPage?>().FirstOrDefault(p => p!.Value.RawValue() == page) : null;

    public static string Title(this SettingsPage page) => page switch
    {
        SettingsPage.Home => L("主页", "Home"),
        SettingsPage.Modes => L("模式", "Modes"),
        SettingsPage.Words => L("词汇", "Words"),
        SettingsPage.You => L("你", "You"),
        SettingsPage.Apps => L("应用", "Apps"),
        SettingsPage.General => L("通用", "General"),
        SettingsPage.Recording => L("录音与文字", "Recording & text"),
        SettingsPage.AI => L("AI 服务商", "AI providers"),
        _ => L("历史记录", "History"),
    };

    /// <summary>How the page lays its sections out (WO-101): Modes, Settings' three and Words beside You in two columns, the other settings pages in one.</summary>
    public static PageLayout Layout(this SettingsPage page) => page switch
    {
        SettingsPage.Modes or SettingsPage.Words or SettingsPage.You or SettingsPage.Recording or SettingsPage.General or SettingsPage.AI => PageLayout.TwoColumn,
        SettingsPage.Home or SettingsPage.History => PageLayout.Own,
        _ => PageLayout.Single,
    };
}

/// <summary>
/// Where a search result, a Fix or the launch lands (WO-22): a page, a section on it and a row in that section, by the
/// titles the page shows (in the UI language, as <c>L(…)</c> gives them, so the settings index's pairs and the pages'
/// agree). A section that isn't a <see cref="CardSection"/>, such as a provider's card, is found by its heading's text.
/// <paramref name="Opens"/>: the row's own page rather than the row (one of the speaker's modes, from Home's tile or the
/// panel, WO-194).
/// </summary>
public sealed record SettingsAnchor(SettingsPage Page, string Section, string? Row = null, bool Opens = false)
{
    /// <summary>
    /// Where <c>modes/&lt;pane&gt;</c> leads (WO-217): a built-in mode's page, the keys, or the editor of the speaker's mode
    /// with that ID; null for a name with no pane, or a mode there isn't (Modes opens then). As macOS' <c>pane</c>.
    /// </summary>
    internal static SettingsAnchor? Pane(string? raw, AppSettings settings) => TypelessCore.SettingsPages.ModePane(raw) switch
    {
        null => null,
        "dictate" => HomeMode.Dictate.Anchor(),
        "ask" => HomeMode.Ask.Anchor(),
        "edit" => HomeMode.EditSelection.Anchor(),
        "translate" => HomeMode.Translate.Anchor(),
        "keys" => new SettingsAnchor(SettingsPage.Modes, L("听写快捷键", "Dictation shortcut")),
        var pane => settings.CustomModes.FirstOrDefault(mode => string.Equals(mode.Id, pane, StringComparison.OrdinalIgnoreCase)) is { } custom
            ? new SettingsAnchor(SettingsPage.Modes, HomeModes.SectionTitle, custom.Name, Opens: true) : null,
    };
}

/// <summary>
/// The page a mode's page was opened from, other than Modes itself (WO-194): Back returns to it, scrolled as it
/// was left, on the row it was opened from. As macOS' <c>PageOrigin</c>.
/// </summary>
public sealed record PageOrigin(SettingsPage Page, double Offset, SettingsAnchor Row);

/// <summary>
/// The page's title, with an explanation behind a "?" and controls for the whole page at its end, above the (optionally
/// scrolling) content. Shared by every page. A settings page (<see cref="IsSheet"/>) is a quiet sheet (round 11,
/// <see cref="Sheet"/>): on <see cref="Sheet.Page"/>, a plain title in <see cref="TextRole.PageTitle"/>
/// <see cref="Sheet.TitleTop"/> under the title bar and <see cref="Sheet.TitleBottom"/> above the first section, the
/// content <see cref="Sheet.Padding"/> in from the sides, and the system controls re-keyed to the sheet's colours
/// (<see cref="Sheet.PageResources"/>). Home keeps its own page; History its own list, under the same title.
/// </summary>
public abstract class PageBase : UserControl
{
    /// <summary>
    /// How wide a page of one column gets, margins included: <see cref="Sheet.SingleColumnMax"/> for the sections; past
    /// this, rows only put more space between a title and its control.
    /// </summary>
    private const double FormWidth = Sheet.SingleColumnMax + 2 * Sheet.Padding;

    /// <summary>
    /// The sheets' page frame, margins included (round 11a): <see cref="Sheet.ColumnMax"/> and <see cref="Sheet.Padding"/>
    /// either side, centred. Every sheet and History start their column at its left edge, so a page's title stands in
    /// the same place on every page at every width; a page of one column takes the frame's left
    /// <see cref="Sheet.SingleColumnMax"/> (<see cref="UseColumns"/> gives a page of two the whole frame). As macOS's
    /// <c>SheetPlacement</c>.
    /// </summary>
    internal const double SheetFrameWidth = Sheet.ColumnMax + 2 * Sheet.Padding;

    /// <summary>A page of one column's frame, margins included (WO-101): <see cref="Sheet.SinglePageMax"/>, centred.</summary>
    internal const double SinglePageFrameWidth = Sheet.SinglePageMax + 2 * Sheet.Padding;

    /// <summary>The content of a page that scrolls: its sections, 24 apart (WO-32), as on macOS.</summary>
    protected readonly StackPanel Body = new() { Spacing = Space.XL };
    /// <summary>The content of a page that doesn't: it's given the height left under the title (a stack would let it grow without end).</summary>
    protected readonly Grid Fill = new();
    private readonly ContentPresenter _accessory = new() { VerticalAlignment = VerticalAlignment.Center };
    /// <summary>The title row, and the stack it heads on a page that scrolls.</summary>
    private readonly Grid _header;
    private readonly TextBlock _titleText;
    private readonly StackPanel? _stack;

    /// <summary>Which page this is: the settings window lands on the page it already shows without building it again (WO-26).</summary>
    public SettingsPage PageId { get; }

    /// <summary>
    /// Whether the page is a quiet sheet (round 11): every settings page (Modes, Words, You, Apps and Settings'
    /// three), not Home or History. The shared rows, sections and controls take the sheet's look on it.
    /// </summary>
    public bool IsSheet => PageId is not (SettingsPage.Home or SettingsPage.History);

    /// <param name="page">The page.</param>
    /// <param name="help">What the title's "?" explains.</param>
    /// <param name="scrolls">Whether the content scrolls.</param>
    /// <param name="formWidth">Whether the content stops at <see cref="FormWidth"/>, rather than filling the window for pages that have use for the room.</param>
    /// <param name="maxWidth">A width of the page's own to stop at, margins included (Home's).</param>
    /// <param name="showsTitle">False for a page that opens on a headline of its own (Home).</param>
    /// <param name="embedded">
    /// A part of another page (WO-100: AI providers holds what were the Models and Providers pages): no title and no
    /// scroller of its own, its sections laid out in the page that holds it (<see cref="DetachAccessory"/>,
    /// <see cref="RevealPart"/>).
    /// </param>
    protected PageBase(SettingsPage page, string? help = null, bool scrolls = true, bool formWidth = true, double? maxWidth = null,
                       bool showsTitle = true, bool embedded = false)
    {
        _embedded = embedded;
        PageId = page;
        // Before the page's controls are made, so their templates find the sheet's brushes.
        if (IsSheet && Sheet.PageResources() is { } resources) Resources.MergedDictionaries.Add(resources);
        // The plain title (round 11): 24 px semibold, the page's "?" beside it, one line.
        _titleText = Ui.Text(page.Title(), TextRole.PageTitle, IsSheet ? Sheet.PrimaryBrush : null);
        _titleText.MaxLines = 1;
        _titleText.TextTrimming = TextTrimming.CharacterEllipsis;
        _titleText.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(_titleText, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        // The page's one-line description (round 9's masthead line), which Narrator reads with the title; the page's "?"
        // holds the rest. As macOS's VoiceOver hint.
        var description = PageHue.Subtitle(page);
        if (description.Length > 0) Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_titleText, description);
        var title = _titleRow = TextRow.Before(_titleText, help != null ? new HelpTip(help, page.Title()) : null, Space.S);
        var header = _header = new Grid { ColumnSpacing = 12, MinHeight = Space.XXL };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(title);
        Grid.SetColumn(_accessory, 1);
        header.Children.Add(_accessory);
        if (embedded)
        {
            // Its sections straight in the page that holds it, which scrolls them and frames them.
            Content = Body;
        }
        else if (scrolls)
        {
            // On a sheet the title 8 under the title bar and 28 over the first section (round 11 §1), 40 in from the
            // sides; Home the same sides, its band 16 under the title bar.
            var stack = _stack = IsSheet
                ? new StackPanel
                {
                    Spacing = Sheet.TitleBottom,
                    Padding = new Thickness(Sheet.Padding, Sheet.TitleTop, Sheet.Padding, Sheet.Padding),
                }
                : new StackPanel { Spacing = 20, Padding = new Thickness(Sheet.Padding, showsTitle ? Space.S : Space.L, Sheet.Padding, Space.XL) };
            var sheetFrame = formWidth && IsSheet && maxWidth == null;
            // On a tab the place's head over the page has the title (PlaceHead), and the rest of the gap under it is here.
            if (page.IsTab()) stack.Padding = new Thickness(Sheet.Padding, PlaceHead.BelowHead, Sheet.Padding, Sheet.Padding);
            else if (showsTitle) stack.Children.Add(sheetFrame ? Held(header) : header);
            stack.Children.Add(sheetFrame ? Held(Body) : Body);
            if (maxWidth is { } width) stack.MaxWidth = width;
            else if (sheetFrame && page.IsTab())
            {
                // As wide as the head over it (WO-217: the tabs and the cards end on one line, and nothing jumps from one tab
                // to the next).
                stack.MaxWidth = SheetFrameWidth;
                OneColumn(false);
            }
            else if (sheetFrame && page.Layout() == PageLayout.Single)
            {
                // WO-101: a page of one column (its halves weren't peers) is at most SinglePageMax wide and centred, its
                // title row and its bounded lists as wide as the column.
                stack.MaxWidth = SinglePageFrameWidth;
                OneColumn(false);
            }
            else if (sheetFrame)
            {
                // One left edge on every two-column page (round 11a): the frame of the two-column pages, this page's one
                // column in its left part until its columns are laid out, its title row as wide as the column.
                stack.MaxWidth = SheetFrameWidth;
                OneColumn(true);
            }
            else if (formWidth) stack.MaxWidth = FormWidth;
            // In a grid so that the width limit centres it.
            var host = new Grid { Children = { stack } };
            // 3.0: where two columns don't fit, the frame narrows to the one column and centres it, so its margins match
            // on both sides (as macOS' SheetPlacement).
            if (sheetFrame && (page.Layout() != PageLayout.Single || page.IsTab())) host.SizeChanged += (_, e) => FitFrame(e.NewSize.Width);
            // The sheet's page colour on the scroller (a UserControl draws no background of its own), so it fills the
            // content area under a short page too.
            Content = new ScrollViewer
            {
                Content = host, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = IsSheet ? Sheet.PageBrush : null,
            };
        }
        else
        {
            // History's list keeps its own margins under the sheet's title.
            var side = IsSheet ? Sheet.Padding : 36;
            var grid = new Grid { Padding = new Thickness(side, Sheet.TitleTop, side, 28), RowSpacing = 20, Background = IsSheet ? Sheet.PageBrush : null };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(Fill, 1);
            grid.Children.Add(header);
            grid.Children.Add(Fill);
            Content = grid;
        }
        Unloaded += (_, _) => Close();
    }

    private bool _closed;

    /// <summary>
    /// The page leaves the window: <see cref="OnClosed"/>, once. The window calls it as it puts another page in, since a
    /// page replaced before it was loaded gets no Unloaded and would go on listening to the settings, and to its timers,
    /// in a window that may be closed by then (0xC000027B in the snapshots, a Home timer after the window closed).
    /// </summary>
    internal void Close()
    {
        if (_closed) return;
        _closed = true;
        OnClosed();
    }

    /// <summary>Controls for the whole page, at the end of the title: one quiet action (round 11 §1).</summary>
    protected UIElement? Accessory { set => _accessory.Content = value; }

    /// <summary>Whether the page is a part of another (see the constructor's <c>embedded</c>).</summary>
    private readonly bool _embedded;

    /// <summary>
    /// An embedded page's title controls, taken out of its own (unshown) title row for the page that holds it to show at
    /// the end of its title; what the part puts there later shows there too.
    /// </summary>
    internal UIElement DetachAccessory()
    {
        _header.Children.Remove(_accessory);
        return _accessory;
    }

    /// <summary>
    /// "‹ Modes" where the title stands (WO-170: a page shown in this one's place, a mode's editor), as tall as
    /// the title's line, so what's under it starts where every page does; <paramref name="back"/> null puts the title back.
    /// Returns the button, for the page to focus. As macOS' <c>PageBack</c>.
    /// </summary>
    /// <remarks><paramref name="place"/>: the shown page's own name beside it (WO-187: the mode's), its title from then on;
    /// <see cref="NameBack"/> changes it.</remarks>
    protected Button? ShowBack(string title, Action? back, string place = "")
    {
        if (_backRow != null) _header.Children.Remove(_backRow);
        // An element has one parent: the button goes into the next row's grid new each time.
        _backRow = null;
        _place = null;
        _titleRow.Visibility = back == null ? Visibility.Visible : Visibility.Collapsed;
        _accessory.Visibility = _titleRow.Visibility;
        if (back == null) return null;
        // The font has the chevron that points right: turned round here.
        var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Regular, Sheet.SecondaryBrush);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        chevron.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        chevron.RenderTransform = new RotateTransform { Angle = 180 };
        var label = Ui.Text(title, TextRole.Headline, Sheet.SecondaryBrush);
        label.VerticalAlignment = VerticalAlignment.Center;
        var button = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { chevron, label } },
            Padding = new Thickness(Space.XS, 0, Space.XS, 0),
            Margin = new Thickness(-Space.XS, 0, 0, 0),
            MinWidth = 0,
            MinHeight = Space.XXL,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, title);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(button, L("返回", "Back"));
        ToolTipService.SetToolTip(button, L("返回", "Back"));
        button.Click += (_, _) => back();
        // The name takes the room the way back leaves, and is cut first where there isn't enough (whole in its tooltip).
        var name = _place = Ui.Text("", TextRole.PageTitle, Sheet.PrimaryBrush);
        name.MaxLines = 1;
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(name, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        name.VerticalAlignment = VerticalAlignment.Center;
        var shift = new TranslateTransform();
        button.RenderTransform = shift;
        Grid.SetColumn(name, 1);
        _backRow = new Grid
        {
            ColumnSpacing = Space.M,
            MinHeight = Space.XXL,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
            Children = { button, name },
        };
        // Both are centred in the row: the way back goes down to the name's baseline, as the fonts there are have it.
        var row = _backRow;
        row.SizeChanged += (_, _) =>
        {
            if (name.ActualHeight <= 0) return;
            var at = label.TransformToVisual(row).TransformPoint(default).Y - shift.Y + label.BaselineOffset;
            shift.Y = Math.Round(name.ActualOffset.Y + name.BaselineOffset - at);
        };
        NameBack(place);
        _header.Children.Add(_backRow);
        return button;
    }

    /// <summary>The shown page's name beside the way back (WO-187), as it's typed in a mode's editor.</summary>
    protected void NameBack(string place)
    {
        if (_place is not { } name) return;
        name.Text = place;
        name.Visibility = place.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ToolTipService.SetToolTip(name, place.Length > 0 ? place : null);
    }

    /// <summary>The title and its "?", which <see cref="ShowBack"/> takes the place of.</summary>
    private readonly Grid _titleRow;
    /// <summary>"‹ Modes" with the shown page's name (<see cref="_place"/>), while a page is shown in this one's place.</summary>
    private Grid? _backRow;
    private TextBlock? _place;

    /// <summary>A landing's <see cref="RevealForLanding"/>, asked of an embedded page by the page that holds it.</summary>
    internal bool RevealPart(string section, string? row) => RevealForLanding(section, row);

    /// <summary>
    /// Lays the page's sections out in two columns (<see cref="SheetColumns"/>) on a wide window, and lets the page grow
    /// to <see cref="Sheet.ColumnMax"/> for them. Put after any section already in <see cref="Body"/>.
    /// </summary>
    protected void UseColumns(SheetColumns columns)
    {
        // WO-101: a page of one column (or a part of one) lays its sections one under the other at its full width.
        if (_embedded || PageId.Layout() == PageLayout.Single)
        {
            columns.Single = true;
            Body.Children.Add(columns);
            return;
        }
        UseFrame(columns);
    }

    /// <summary>
    /// Gives <paramref name="content"/> the frame of a page of two columns: up to <see cref="Sheet.ColumnMax"/> wide where
    /// two columns fit, one column's width below that (a mode's editor, WO-170, lays out two sides of its own).
    /// </summary>
    protected void UseFrame(FrameworkElement content)
    {
        _usesColumns = true;
        if (_stack != null) _stack.MaxWidth = SheetFrameWidth;
        OneColumn(false);
        Body.Children.Add(content);
        if (_stack?.Parent is Grid { ActualWidth: > 0 } host) FitFrame(host.ActualWidth);
    }

    /// <summary>Whether the page lays its sections out in two columns (<see cref="UseColumns"/>).</summary>
    private bool _usesColumns;

    /// <summary>
    /// The sheet's frame for a content area <paramref name="width"/> wide: the two-column frame where two columns fit
    /// (<see cref="Sheet.TwoColumnsFrom"/>), else one column of at most <see cref="Sheet.SingleColumnMax"/>, centred.
    /// </summary>
    private void FitFrame(double width)
    {
        if (_stack == null || width <= 0) return;
        var two = width - 2 * Sheet.Padding >= Sheet.TwoColumnsFrom;
        _stack.MaxWidth = SheetWidth(width);
        OneColumn(!PageId.IsTab() && (!_usesColumns || !two));
    }

    /// <summary>The sheet's frame for a content area <paramref name="width"/> wide, margins included (<see cref="FitFrame"/>), which a place's head takes too.</summary>
    internal static double SheetWidth(double width) =>
        width - 2 * Sheet.Padding >= Sheet.TwoColumnsFrom ? SheetFrameWidth : Sheet.SingleColumnMax + 2 * Sheet.Padding;

    /// <summary>
    /// Whether a place's two pages stand beside each other in a content area <paramref name="width"/> wide (4.0: Words and You), so
    /// the head has no tabs and the page has both halves. Where two columns don't fit they're tabs.
    /// </summary>
    internal static bool ShowsBothHalves(SettingsPlace place, double width) =>
        place == SettingsPlace.Words && width - 2 * Sheet.Padding >= Sheet.TwoColumnsFrom;

    /// <summary>The columns that hold the title row and the sections on a sheet to one column (<see cref="Held"/>).</summary>
    private readonly List<ColumnDefinition> _columnLimits = [];

    /// <summary>
    /// <paramref name="part"/> in a grid of one column that <see cref="OneColumn"/> limits: a star column with a most
    /// width stays at the grid's left edge and keeps its whole width (an element's own MaxWidth would centre it, and a
    /// left alignment would shrink it to what its content asks for).
    /// </summary>
    private Grid Held(FrameworkElement part)
    {
        var column = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
        _columnLimits.Add(column);
        return new Grid { ColumnDefinitions = { column }, Children = { part } };
    }

    /// <summary>
    /// Holds the title row and the sections to one column, <see cref="Sheet.SingleColumnMax"/> wide at the frame's left
    /// edge (<paramref name="single"/>), or lets them fill the frame, for a page of two columns.
    /// </summary>
    private void OneColumn(bool single)
    {
        foreach (var column in _columnLimits) column.MaxWidth = single ? Sheet.SingleColumnMax : double.PositiveInfinity;
    }

    /// <summary>Called when the page leaves the window (navigation, language change, window hidden).</summary>
    protected virtual void OnClosed() { }

    /// <summary>
    /// Lands on <paramref name="section"/>, or on <paramref name="row"/> in it, once the page is laid out: scrolls it to
    /// the middle, lights it with the soft selection (<see cref="LandingHighlight"/>; held when <paramref name="hold"/>,
    /// as in the snapshots) and gives the row's control the keyboard focus, which Narrator reads with the row's title. Only
    /// when nothing took the focus (a section with no control, a disabled one) does Narrator hear "Section, Row" instead,
    /// so a landing is said once, not twice (WO-26). A row the page doesn't show now (a setting that appears only with
    /// another on) lands on its section. With <paramref name="offset"/>, the way back to a page (WO-194), the page stands
    /// scrolled that far instead.
    /// </summary>
    public void Land(SettingsAnchor anchor, bool hold = false, double? offset = null)
    {
        if (IsLoaded)
        {
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => LandNow(anchor, hold, offset));
            return;
        }
        void OnLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnLoaded;
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => LandNow(anchor, hold, offset));
        }
        Loaded += OnLoaded;
    }

    /// <summary>
    /// Before a landing looks for its row: a page opens what hides the row (a folded group, WO-29) and says so, and the
    /// landing looks again once that's laid out.
    /// </summary>
    protected virtual bool RevealForLanding(string section, string? row) => false;

    /// <summary>
    /// A landing on something that isn't a titled section or row (Home's mode tiles, WO-98): the page brings it into view
    /// and focuses it itself, and says it did; otherwise the section and row are looked for as usual.
    /// </summary>
    protected virtual bool LandOnOwn(SettingsAnchor anchor, double? offset) => false;

    /// <summary>How far the page is scrolled.</summary>
    internal double ScrollOffset => (Content as ScrollViewer)?.VerticalOffset ?? 0;

    /// <summary>Scrolls the page to <paramref name="offset"/>, or as far as it goes, at once.</summary>
    protected void ScrollTo(double offset)
    {
        if (Content is not ScrollViewer scroller) return;
        UpdateLayout();
        scroller.ChangeView(null, offset, null, true);
        scroller.UpdateLayout();
    }

    private void LandNow(SettingsAnchor anchor, bool hold, double? offset)
    {
        var (_, section, row, _) = anchor;
        if (offset is { } left) ScrollTo(left);
        if (LandOnOwn(anchor, offset)) return;
        if (RevealForLanding(section, row))
        {
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => LandNow(anchor, hold, offset));
            return;
        }
        UpdateLayout();
        var cards = Descendants<CardSection>(this).Where(s => s.Visibility == Visibility.Visible && s.Title == section).ToList();
        // A named part of a card is a section too (4.0: You's About me).
        var part = Descendants<CardPart>(this).FirstOrDefault(p => p.Section == section && IsShown(p));
        var places = part == null ? cards.Cast<FrameworkElement>().ToList() : [part];
        var rows = row == null ? null
            : places.SelectMany(s => Descendants<CardRow>(s)).FirstOrDefault(r => r.Title == row && IsShown(r));
        // A setting that is a link in another row (About's links, round 11): the row that holds it lights, the link takes the focus.
        var link = rows != null || row == null ? null
            : places.SelectMany(s => Descendants<Control>(s)).FirstOrDefault(c => LandingRow.Get(c) == row && IsShown(c));
        FrameworkElement? target;
        Control? focus = null;
        if (rows != null)
        {
            rows.Land(hold);
            target = rows;
            focus = rows.TrailingControl;
        }
        else if (link != null)
        {
            var host = Ancestor<CardRow>(link);
            host?.Land(hold);
            if (host == null) part?.Land(hold);
            target = (FrameworkElement?)host ?? link;
            focus = link;
        }
        else if (part != null)
        {
            part.Land(hold);
            target = part.Head;
            focus = Descendants<Control>(part).FirstOrDefault(c => c.IsTabStop && c.IsEnabled && IsShown(c) && Ancestor<HelpTip>(c) == null);
        }
        else if (cards.FirstOrDefault() is { } card)
        {
            card.Land(hold);
            target = card.Heading;
            focus = Descendants<CardRow>(card).FirstOrDefault(IsShown)?.TrailingControl;
        }
        else
        {
            // A card of the page's own, such as a provider's: its heading's text, and the card that holds it.
            var heading = Descendants<TextBlock>(this).FirstOrDefault(t => t.Text == section && IsShown(t));
            target = heading == null ? null : (FrameworkElement?)Ancestor<UserControl>(heading) ?? heading;
            if (target != null) focus = Descendants<Control>(target).FirstOrDefault(c => c.IsTabStop && c.IsEnabled && IsShown(c));
        }
        if (target == null) return;
        // The focus first: focusing scrolls too, and the middle is where it should end up.
        var focused = !UISnapshots.Active && focus != null && focus.IsEnabled && focus.Focus(FocusState.Programmatic);
        if (offset is null) Centre(target);
        if (!UISnapshots.Active && !focused) Announce(this, rows != null || link != null ? $"{section}, {row}" : section);
    }

    /// <summary>Brings <paramref name="element"/> to the middle of the page.</summary>
    protected static void Centre(UIElement element) => element.StartBringIntoView(new BringIntoViewOptions
    {
        VerticalAlignmentRatio = 0.5,
        AnimationDesired = !Motion.Reduced && !UISnapshots.Active,
    });

    /// <summary>Whether <paramref name="element"/> and everything above it on the page is visible.</summary>
    private bool IsShown(FrameworkElement element)
    {
        for (DependencyObject? node = element; node != null && !ReferenceEquals(node, this); node = VisualTreeHelper.GetParent(node))
        {
            if (node is UIElement { Visibility: Visibility.Collapsed }) return false;
        }
        return true;
    }

    /// <summary>Every element of type <typeparamref name="T"/> under <paramref name="root"/> in the visual tree, depth first, in order.</summary>
    internal static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }

    /// <summary>The nearest element of type <typeparamref name="T"/> above <paramref name="element"/> on this page.</summary>
    private T? Ancestor<T>(DependencyObject element) where T : DependencyObject
    {
        for (var node = VisualTreeHelper.GetParent(element); node != null && !ReferenceEquals(node, this); node = VisualTreeHelper.GetParent(node))
        {
            if (node is T found) return found;
        }
        return null;
    }

    /// <summary>
    /// Has Narrator say <paramref name="text"/>, whatever has the focus: a UI Automation notification, as the capsule's
    /// (HudWindow.Announce). <paramref name="important"/> says it at once, over what Narrator is saying; otherwise it's
    /// said in its turn (a result count, which shouldn't cut off the letter just typed). Never worth an error over.
    /// </summary>
    public static void Announce(FrameworkElement from, string text, bool important = true)
    {
        try
        {
            var peer = FrameworkElementAutomationPeer.FromElement(from) ?? FrameworkElementAutomationPeer.CreatePeerForElement(from);
            peer?.RaiseNotificationEvent(AutomationNotificationKind.Other,
                                         important ? AutomationNotificationProcessing.ImportantMostRecent : AutomationNotificationProcessing.MostRecent,
                                         text, "OpenTypeless.Settings");
        }
        catch (Exception e)
        {
            AppLog.Debug("settings", $"no announcement: {e.Message}");
        }
    }
}

/// <summary>
/// A setting the settings search knows as a row but that is drawn as a control in another row (round 11: About's links
/// in its one row): <see cref="PageBase.Land"/> finds it by this title, lights the row that holds it and focuses it.
/// </summary>
public static class LandingRow
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DependencyObject, string> Rows = new();

    public static void Set(DependencyObject element, string row) => Rows.AddOrUpdate(element, row);

    public static string? Get(DependencyObject element) => Rows.TryGetValue(element, out var row) ? row : null;
}

public static class StatusStyle
{
    public static string Label(this DictationStatus status) => status switch
    {
        DictationStatus.Done => L("完成", "Done"),
        DictationStatus.PolishFailed => L("未整理", "Not cleaned up"),
        DictationStatus.Failed => L("失败", "Failed"),
        DictationStatus.Cancelled => L("已取消", "Cancelled"),
        _ => L("进行中", "In progress"),
    };

    public static Tint Tint(this DictationStatus status) => status switch
    {
        DictationStatus.Done => UI.Tint.Green,
        DictationStatus.PolishFailed => UI.Tint.Orange,
        DictationStatus.Failed => UI.Tint.Red,
        DictationStatus.Cancelled => UI.Tint.Gray,
        // As macOS: amber while the voice is taken, crimson while it's being worked on (DESIGN.md).
        DictationStatus.Recording => UI.Tint.Voice,
        _ => UI.Tint.Caret,
    };
}

/// <summary>
/// A sheet page's two columns (round 11 §1): from <see cref="Sheet.TwoColumnsFrom"/> wide up, two equal columns
/// <see cref="Sheet.Gutter"/> apart, each a stack of whole sections <see cref="Space.XL"/> apart (a section never splits);
/// below it, one column of at most <see cref="Sheet.SingleColumnMax"/>, the left column's sections and then the right's.
/// It re-flows as its width changes (it's a panel: every layout pass measures it again). The sections are its children in
/// reading order, left then right, so the keyboard and Narrator go down the left column and then the right in both
/// layouts. A hidden section takes no room and no gap. <see cref="Last"/> (optional) holds sections that close the page:
/// when two columns stand, each goes under whichever column ends higher, measured (the left on a tie;
/// <see cref="TypelessCore.ColumnBalance"/>, WO-54), so the columns end together rather than one leaving a hole; in one
/// column they come after the right column's, so they end the page rather than its middle (round 11a). They come last in
/// reading order too.
/// </summary>
/// <example><code>
/// var columns = new SheetColumns();
/// columns.Left.Add(permissions); columns.Left.Add(inserting);
/// columns.Right.Add(recording); columns.Right.Add(preferences);
/// columns.Last.Add(about);   // optional: under the shorter column; last of all in one column
/// UseColumns(columns);   // on a PageBase
/// </code></example>
public sealed class SheetColumns : Panel
{
    private readonly List<UIElement> _left = [];
    private readonly List<UIElement> _right = [];
    private readonly List<UIElement> _last = [];

    public SheetColumns()
    {
        Left = new Column(this, _left);
        Right = new Column(this, _right);
        Last = new Column(this, _last);
    }

    /// <summary>The left column's sections, top to bottom.</summary>
    public Column Left { get; }
    /// <summary>The right column's sections, top to bottom.</summary>
    public Column Right { get; }
    /// <summary>The sections that close the page, top to bottom: each under the shorter column in two columns, last in one.</summary>
    public Column Last { get; }

    /// <summary>The sections of <see cref="Last"/> that always stand in the left column when two stand (WO-169).</summary>
    private readonly HashSet<UIElement> _staysLeft = [];

    /// <summary>
    /// A section of <see cref="Last"/> that stands under the left column's sections when two columns stand, whichever ends
    /// higher (WO-169: Keys &amp; modes' Finish and send and More shortcuts, which belong with the keys). In one column it
    /// closes the page, after the right column's sections, as any closing section. As macOS' <c>staysInLeftColumn</c>.
    /// </summary>
    public void StaysInLeftColumn(UIElement section)
    {
        _staysLeft.Add(section);
        InvalidateMeasure();
    }

    /// <summary>The sections in one column, top to bottom: the left column's, the right column's, then the closing ones.</summary>
    private IEnumerable<UIElement> OneColumnOrder() => _left.Concat(_right).Concat(_last);

    /// <summary>The sections of <see cref="Last"/> that always stand in the right column when two stand (4.0).</summary>
    private readonly HashSet<UIElement> _staysRight = [];

    /// <summary>As <see cref="StaysInLeftColumn"/>, under the right column's sections (4.0: AI providers' Spending, beside Providers).</summary>
    public void StaysInRightColumn(UIElement section)
    {
        _staysRight.Add(section);
        InvalidateMeasure();
    }

    /// <summary>
    /// The second sections of the two columns start on one line while the first ones differ by less than
    /// <see cref="EvenMost"/> (4.0): a line that wraps in one of them would set the labels under them a few pixels off.
    /// Where one is really taller (a fold is open), the columns run on their own.
    /// </summary>
    public bool EvensFirst { get; init; }

    private const double EvenMost = 40;

    /// <summary>What <see cref="EvensFirst"/> adds after each column's first section.</summary>
    private (double Left, double Right) Evened(List<UIElement> left, List<UIElement> right)
    {
        if (!EvensFirst) return (0, 0);
        static UIElement? First(List<UIElement> items) => items.FirstOrDefault(item => item.Visibility == Visibility.Visible);
        if (First(left) is not { } one || First(right) is not { } other) return (0, 0);
        var over = one.DesiredSize.Height - other.DesiredSize.Height;
        return Math.Abs(over) >= EvenMost ? (0, 0) : (Math.Max(0, -over), Math.Max(0, over));
    }

    /// <summary>Whether it's showing two columns (the width it was last laid out at).</summary>
    public bool IsTwoColumns { get; private set; }

    /// <summary>
    /// The two columns' heights as last laid out, closing sections included (WO-101: the snapshots write them to
    /// layout.txt, and check_snapshots.py fails a page whose taller column is over <see cref="Sheet.ColumnRatioMax"/> its
    /// shorter); null in one column.
    /// </summary>
    public (double Left, double Right)? ColumnHeights { get; private set; }

    /// <summary>One column's sections: adding one puts it in the panel too, after the column's others.</summary>
    public sealed class Column
    {
        private readonly SheetColumns _owner;
        private readonly List<UIElement> _items;

        internal Column(SheetColumns owner, List<UIElement> items)
        {
            _owner = owner;
            _items = items;
        }

        public IReadOnlyList<UIElement> Items => _items;

        public void Add(UIElement section)
        {
            _items.Add(section);
            _owner.Reorder();
        }

        public void Remove(UIElement section)
        {
            if (_items.Remove(section)) _owner.Children.Remove(section);
        }
    }

    /// <summary>The children in reading order: the one-column order (<see cref="OneColumnOrder"/>), which is the left
    /// column's, then the right's, then the closing ones.</summary>
    private void Reorder()
    {
        var order = OneColumnOrder().ToList();
        for (var i = 0; i < order.Count; i++)
        {
            var index = Children.IndexOf(order[i]);
            if (index == i) continue;
            if (index >= 0) Children.RemoveAt(index);
            Children.Insert(i, order[i]);
        }
    }

    /// <summary>
    /// Never two columns (WO-101): the sections one under the other at the panel's whole width, on a page laid out in one
    /// column (<see cref="PageLayout.Single"/>), whose frame already holds it to <see cref="Sheet.SinglePageMax"/>.
    /// </summary>
    public bool Single { get; set; }

    private bool TwoColumnsAt(double width) => !Single && !double.IsInfinity(width) && width >= Sheet.TwoColumnsFrom;

    /// <summary>The right column's own width, the left one taking the rest (4.0: Words beside You); null: the two are equal.</summary>
    public double? RightWidth { get; init; }

    private double WidthOfColumn(double width, bool two, bool right = false) =>
        two ? right && RightWidth is { } own ? own : Math.Max(0, RightWidth is { } other ? width - Sheet.Gutter - other : (width - Sheet.Gutter) / 2)
        : double.IsInfinity(width) ? (Single ? Sheet.SinglePageMax : Sheet.SingleColumnMax)
        : Single ? width : Math.Min(width, Sheet.SingleColumnMax);

    /// <summary>The stack height of <paramref name="items"/> as measured (their desired heights, <see cref="Space.XL"/> between the visible ones).</summary>
    private static double Stack(IEnumerable<UIElement> items, double afterFirst = 0)
    {
        var height = 0.0;
        var any = false;
        foreach (var item in items)
        {
            if (item.Visibility != Visibility.Visible) continue;
            if (any)
            {
                height += Space.XL + afterFirst;
                afterFirst = 0;
            }
            height += item.DesiredSize.Height;
            any = true;
        }
        return height;
    }

    /// <summary>
    /// The two columns' sections when two stand: each column's own, the closing ones that stay in the left one
    /// (<see cref="StaysInLeftColumn"/>), then each other closing section under the column that ends higher as measured
    /// (<see cref="TypelessCore.ColumnBalance"/>). Reads the desired sizes of the last measure.
    /// </summary>
    private (List<UIElement> Left, List<UIElement> Right) SplitLast()
    {
        var left = new List<UIElement>(_left.Concat(_last.Where(_staysLeft.Contains)));
        var right = new List<UIElement>(_right.Concat(_last.Where(_staysRight.Contains)));
        var free = _last.Where(item => !_staysLeft.Contains(item) && !_staysRight.Contains(item)).ToList();
        var closing = free.Select(item => item.Visibility == Visibility.Visible ? item.DesiredSize.Height : 0).ToList();
        var lanes = TypelessCore.ColumnBalance.Lanes(Stack(left), Stack(right), closing, Space.XL);
        for (var i = 0; i < free.Count; i++) (lanes[i] == 1 ? right : left).Add(free[i]);
        return (left, right);
    }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var two = TwoColumnsAt(availableSize.Width);
        var column = WidthOfColumn(availableSize.Width, two);
        var narrow = WidthOfColumn(availableSize.Width, two, right: true);
        foreach (var child in Children)
            child.Measure(new Windows.Foundation.Size(two && _right.Contains(child) ? narrow : column, double.PositiveInfinity));
        double height;
        if (two)
        {
            var (left, right) = SplitLast();
            var even = Evened(left, right);
            height = Math.Max(Stack(left, even.Left), Stack(right, even.Right));
        }
        else
        {
            height = Stack(OneColumnOrder());
        }
        var width = two ? availableSize.Width : column;
        return new Windows.Foundation.Size(double.IsInfinity(width) ? column : width, height);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        var two = IsTwoColumns = TwoColumnsAt(finalSize.Width);
        var column = WidthOfColumn(finalSize.Width, two);
        void Lay(IEnumerable<UIElement> items, double x, double width, double afterFirst = 0)
        {
            var y = 0.0;
            var any = false;
            foreach (var item in items)
            {
                if (item.Visibility != Visibility.Visible)
                {
                    item.Arrange(new Windows.Foundation.Rect(x, y, 0, 0));
                    continue;
                }
                if (any)
                {
                    y += Space.XL + afterFirst;
                    afterFirst = 0;
                }
                item.Arrange(new Windows.Foundation.Rect(x, y, width, item.DesiredSize.Height));
                y += item.DesiredSize.Height;
                any = true;
            }
        }
        if (two)
        {
            var (left, right) = SplitLast();
            var even = Evened(left, right);
            Lay(left, 0, column, even.Left);
            Lay(right, column + Sheet.Gutter, WidthOfColumn(finalSize.Width, two, right: true), even.Right);
            ColumnHeights = (Stack(left, even.Left), Stack(right, even.Right));
        }
        else
        {
            Lay(OneColumnOrder(), 0, column);
            ColumnHeights = null;
        }
        return finalSize;
    }
}
