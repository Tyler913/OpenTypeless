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

public enum SettingsPage { Home, General, Shortcut, Providers, Models, Style, Apps, History }

public static class SettingsPageInfo
{
    public static readonly SettingsPage[] All =
        [SettingsPage.Home, SettingsPage.General, SettingsPage.Shortcut, SettingsPage.Providers, SettingsPage.Models, SettingsPage.Style, SettingsPage.Apps,
         SettingsPage.History];

    /// <summary>The sidebar, top to bottom: what you come back to look at, then how dictation behaves, then the services behind it.</summary>
    public static readonly SettingsPage[][] Groups =
    [
        [SettingsPage.Home, SettingsPage.History],
        [SettingsPage.General, SettingsPage.Shortcut, SettingsPage.Style, SettingsPage.Apps],
        [SettingsPage.Providers, SettingsPage.Models],
    ];

    public static string RawValue(this SettingsPage page) => page.ToString().ToLowerInvariant();

    public static SettingsPage? Parse(string? raw) => All.Cast<SettingsPage?>().FirstOrDefault(p => p!.Value.RawValue() == raw);

    public static string Title(this SettingsPage page) => page switch
    {
        SettingsPage.Home => L("主页", "Home"),
        SettingsPage.General => L("通用", "General"),
        SettingsPage.Shortcut => L("快捷键", "Shortcut"),
        SettingsPage.Providers => L("服务商", "Providers"),
        SettingsPage.Models => L("模型", "Models"),
        SettingsPage.Style => L("词汇与风格", "Vocabulary & Style"),
        SettingsPage.Apps => L("应用", "Apps"),
        _ => L("历史记录", "History"),
    };

    public static string Glyph(this SettingsPage page) => page switch
    {
        SettingsPage.Home => Glyphs.Home,
        SettingsPage.General => Glyphs.Settings,
        SettingsPage.Shortcut => Glyphs.Keyboard,
        SettingsPage.Providers => Glyphs.Key,
        SettingsPage.Models => Glyphs.Component,
        SettingsPage.Style => Glyphs.Font,
        SettingsPage.Apps => Glyphs.AllApps,
        _ => Glyphs.History,
    };
}

/// <summary>
/// Where a search result, a Fix or the launch lands (WO-22): a page, a section on it and a row in that section, by the
/// titles the page shows (in the UI language, as <c>L(…)</c> gives them, so the settings index's pairs and the pages'
/// agree). A section that isn't a <see cref="CardSection"/>, such as a provider's card, is found by its heading's text.
/// </summary>
public sealed record SettingsAnchor(SettingsPage Page, string Section, string? Row = null);

/// <summary>
/// The page's title, with an explanation behind a "?" and controls for the whole page at its end, above the (optionally
/// scrolling) content. Shared by every page.
/// </summary>
public abstract class PageBase : UserControl
{
    /// <summary>
    /// How wide a page of settings gets, margins included: a column of 720 for the sections (WO-32, the same as macOS'
    /// <c>Theme.formWidth</c>), centred in a wide window; past this, rows only put more space between a title and its control.
    /// </summary>
    private const double FormWidth = 720 + 2 * 36;

    /// <summary>The content of a page that scrolls: its sections, 24 apart (WO-32), as on macOS.</summary>
    protected readonly StackPanel Body = new() { Spacing = Space.XL };
    /// <summary>The content of a page that doesn't: it's given the height left under the title (a stack would let it grow without end).</summary>
    protected readonly Grid Fill = new();
    private readonly ContentPresenter _accessory = new() { VerticalAlignment = VerticalAlignment.Center };
    /// <summary>The title row, and the stack it heads on a page that scrolls (where a masthead can take its place).</summary>
    private readonly Grid _header;
    private readonly StackPanel? _stack;
    private readonly string? _help;

    /// <summary>Which page this is: the settings window lands on the page it already shows without building it again (WO-26).</summary>
    public SettingsPage PageId { get; }

    /// <param name="page">The page.</param>
    /// <param name="help">What the title's "?" explains.</param>
    /// <param name="scrolls">Whether the content scrolls.</param>
    /// <param name="formWidth">Whether the content stops at <see cref="FormWidth"/>, rather than filling the window for pages that have use for the room.</param>
    /// <param name="maxWidth">A width of the page's own to stop at, margins included (Home's).</param>
    /// <param name="showsTitle">False for a page that opens on a headline of its own (Home).</param>
    protected PageBase(SettingsPage page, string? help = null, bool scrolls = true, bool formWidth = true, double? maxWidth = null,
                       bool showsTitle = true)
    {
        PageId = page;
        var title = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Space.S,
            // The Title role: Windows' TitleTextBlockStyle, as Settings' page titles.
            Children = { Ui.Text(page.Title(), TextRole.Title) },
        };
        if (help != null) title.Children.Add(new HelpTip(help, page.Title()));
        _help = help;
        var header = _header = new Grid { ColumnSpacing = 12 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(title);
        Grid.SetColumn(_accessory, 1);
        header.Children.Add(_accessory);
        if (scrolls)
        {
            // 20 from the title to the first section's, as macOS' title stands over its cards.
            var stack = _stack = new StackPanel { Spacing = 20, Padding = new Thickness(36, showsTitle ? Space.S : Space.L, 36, 36) };
            if (showsTitle) stack.Children.Add(header);
            stack.Children.Add(Body);
            if (maxWidth is { } width) stack.MaxWidth = width;
            else if (formWidth) stack.MaxWidth = FormWidth;
            // In a grid so that the width limit centres it.
            Content = new ScrollViewer { Content = new Grid { Children = { stack } }, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
        else
        {
            var grid = new Grid { Padding = new Thickness(36, Space.S, 36, 28), RowSpacing = 20 };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(Fill, 1);
            grid.Children.Add(header);
            grid.Children.Add(Fill);
            Content = grid;
        }
        Unloaded += (_, _) => OnClosed();
    }

    /// <summary>Controls for the whole page, at the end of the title (or of the masthead, once it has one).</summary>
    protected UIElement? Accessory { set => _accessory.Content = value; }

    /// <summary>
    /// The page's description for its masthead (round 9, <see cref="Masthead"/>): set on a page that scrolls, the page
    /// opens on the masthead (the page's hue tile, its title and this line, the accessory at its end) in place of the
    /// title row, 28 under the title bar and scrolling with the page. <see cref="PageHue.Subtitle"/> gives each page's
    /// line. Unset keeps the title row; pages opt in one by one.
    /// </summary>
    protected string MastheadSubtitle
    {
        set
        {
            if (_stack == null) return;
            var index = _stack.Children.IndexOf(_header);
            if (index < 0) return;
            _header.Children.Remove(_accessory);
            _stack.Children.RemoveAt(index);
            var masthead = Masthead.Make(PageId, value, _accessory, _help);
            // 28 under the title bar (the stack's own top padding gives 8 of it), and 24 to the first card (the stack's 20 and 4).
            masthead.Margin = new Thickness(0, Space.L + Space.XS, 0, Space.XS);
            _stack.Children.Insert(index, masthead);
        }
    }

    /// <summary>Called when the page leaves the window (navigation, language change, window hidden).</summary>
    protected virtual void OnClosed() { }

    /// <summary>
    /// Lands on <paramref name="section"/>, or on <paramref name="row"/> in it, once the page is laid out: scrolls it to
    /// the middle, lights it with the soft selection (<see cref="LandingHighlight"/>; held when <paramref name="hold"/>,
    /// as in the snapshots) and gives the row's control the keyboard focus, which Narrator reads with the row's title. Only
    /// when nothing took the focus (a section with no control, a disabled one) does Narrator hear "Section, Row" instead,
    /// so a landing is said once, not twice (WO-26). A row the page doesn't show now (a setting that appears only with
    /// another on) lands on its section.
    /// </summary>
    public void Land(string section, string? row = null, bool hold = false)
    {
        if (IsLoaded)
        {
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => LandNow(section, row, hold));
            return;
        }
        void OnLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnLoaded;
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => LandNow(section, row, hold));
        }
        Loaded += OnLoaded;
    }

    /// <summary>
    /// Before a landing looks for its row: a page opens what hides the row (a folded group, WO-29) and says so, and the
    /// landing looks again once that's laid out.
    /// </summary>
    protected virtual bool RevealForLanding(string section, string? row) => false;

    private void LandNow(string section, string? row, bool hold)
    {
        if (RevealForLanding(section, row))
        {
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => LandNow(section, row, hold));
            return;
        }
        UpdateLayout();
        var cards = Descendants<CardSection>(this).Where(s => s.Visibility == Visibility.Visible && s.Title == section).ToList();
        var rows = row == null ? null
            : cards.SelectMany(s => Descendants<CardRow>(s)).FirstOrDefault(r => r.Title == row && IsShown(r));
        FrameworkElement? target;
        Control? focus = null;
        if (rows != null)
        {
            rows.Land(hold);
            target = rows;
            focus = rows.TrailingControl;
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
        target.StartBringIntoView(new BringIntoViewOptions
        {
            VerticalAlignmentRatio = 0.5,
            AnimationDesired = !Motion.Reduced && !UISnapshots.Active,
        });
        if (!UISnapshots.Active && !focused) Announce(this, rows != null ? $"{section}, {row}" : section);
    }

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
