using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole)
// design-spacing: strict (scripts/ci/test_design_tokens.py: paddings and spacings on the 4-pt grid)

/// <summary>
/// The head of a place with tabs (WO-217: Settings, Words): the place's name where every page's title stands, and its tabs at
/// the end of the line, the chosen one filled as <see cref="SegmentedChoice"/> fills its choice. A tab that fixes what still
/// stands in the way of a dictation has the sidebar's warning dot. It stays over the page as the page scrolls and as a tab is
/// chosen, so the tabs keep the keyboard focus and only the chosen tab's page is built. As macOS' <c>PlaceHead</c>.
/// </summary>
internal sealed class PlaceHead : UserControl
{
    /// <summary>The gap under the head's line; the rest of the gap to the first section is the page's own (<see cref="BelowHead"/>), which scrolls.</summary>
    private const double Bottom = Space.S;
    internal const double BelowHead = Sheet.TitleBottom - Bottom;
    private const double Dot = 8;

    private readonly Dictionary<SettingsPage, (Button Tab, TextBlock Text, Ellipse Dot)> _tabs = [];
    private SettingsPage _chosen;

    public SettingsPlace Place { get; }

    /// <param name="place">The place whose tabs these are.</param>
    /// <param name="select">Told the page of the tab clicked, unless it's the one shown.</param>
    public PlaceHead(SettingsPlace place, Action<SettingsPage> select)
    {
        Place = place;
        IsTabStop = false;
        var title = Ui.Text(place.Title(), TextRole.PageTitle, Sheet.PrimaryBrush);
        title.MaxLines = 1;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 };
        foreach (var page in place.Pages())
        {
            var text = Ui.Text(page.Title(), TextRole.Body);
            text.MaxLines = 1;
            var dot = new Ellipse
            {
                Width = Dot, Height = Dot, Fill = Brand.WarningBrush, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed,
            };
            var tab = new Button
            {
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { text, dot } },
                MinWidth = 0,
                MinHeight = 0,
                Height = Sheet.ControlHeight - 2,
                Padding = new Thickness(Space.M, 0, Space.M, 0),
                CornerRadius = new CornerRadius(0),
                BorderThickness = new Thickness(0),
            };
            AutomationProperties.SetName(tab, page.Title());
            // The page's one-line description, which Narrator reads with the other pages' titles.
            AutomationProperties.SetHelpText(tab, PageHue.Subtitle(page));
            tab.Click += (_, _) =>
            {
                if (page != _chosen) select(page);
            };
            _tabs[page] = (tab, text, dot);
            row.Children.Add(tab);
        }
        // 4.3: one flat bordered group, the chosen tab a plain selection fill.
        var track = new Border
        {
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            BorderBrush = Sheet.PanelBorderBrush,
            BorderThickness = new Thickness(1),
            Background = Sheet.SegmentTrackBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Child = row,
        };
        AutomationProperties.SetName(this, place.Title());
        Grid.SetColumn(track, 1);
        // On the frame of the pages under it (PageBase), so the tabs end where their cards do.
        var line = new Grid
        {
            ColumnSpacing = Space.M,
            MinHeight = Space.XXL,
            Padding = new Thickness(Sheet.Padding, Sheet.TitleTop, Sheet.Padding, Bottom),
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            Children = { title, track },
        };
        var host = new Grid { Background = Sheet.PageBrush, Children = { line } };
        host.SizeChanged += (_, e) =>
        {
            line.MaxWidth = PageBase.SheetWidth(e.NewSize.Width);
            // Both pages are in sight (4.0: Words and You side by side): nothing to choose.
            track.Visibility = PageBase.ShowsBothHalves(place, e.NewSize.Width) ? Visibility.Collapsed : Visibility.Visible;
        };
        Content = host;
        ActualThemeChanged += (_, _) => Apply();
    }

    /// <summary>The tab shown, and the pages that fix what still stands in the way of a dictation.</summary>
    public void Show(SettingsPage chosen, IReadOnlySet<SettingsPage> attention)
    {
        _chosen = chosen;
        foreach (var (page, (_, _, dot)) in _tabs)
        {
            dot.Visibility = attention.Contains(page) ? Visibility.Visible : Visibility.Collapsed;
        }
        Apply();
    }

    private void Apply()
    {
        foreach (var (page, (tab, text, dot)) in _tabs)
        {
            var chosen = page == _chosen;
            // 4.6: the chosen tab a neutral raised fill, as a segmented control's chosen segment.
            tab.Background = chosen ? Sheet.ChosenBrush : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            text.Foreground = chosen ? Sheet.OnChosenBrush : Sheet.SecondaryBrush;
            string[] status = [.. chosen ? new[] { L("已选择", "Selected") } : [],
                               .. dot.Visibility == Visibility.Visible ? new[] { L("需要处理", "Needs attention") } : []];
            AutomationProperties.SetItemStatus(tab, string.Join(", ", status));
        }
    }
}
