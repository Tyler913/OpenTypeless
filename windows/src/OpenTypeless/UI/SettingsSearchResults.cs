using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using TypelessCore;
using Windows.System;

namespace OpenTypeless.UI;

// design-spacing: strict (scripts/ci/test_design_tokens.py: paddings and spacings on the 4-pt grid)

/// <summary>
/// What the sidebar's search found, on a small panel of its own under the box: one line for each setting, its title and
/// then, quieter, where it is; the place and its icon only where they change, so five settings of one page say it once. The
/// first is chosen from the start and Enter opens it. Last, under a hairline, the same words looked for in History, which is
/// there when no setting matches too.
/// <para>
/// The panel is the <see cref="AutoSuggestBox"/>'s own pop-up: opening, closing, the click, Narrator and input methods are
/// the system's. Only its look, the room under the box and ↑ ↓ are ours.
/// </para>
/// </summary>
internal sealed class SettingsSearchResults
{
    /// <summary>The last row's: looks for <paramref name="Query"/> in History.</summary>
    public sealed record InHistory(string Query);

    /// <summary>
    /// The panel's width. The longest title there is with its place beside it in English; in a longer language the place is
    /// cut first, and the row's tooltip has it whole.
    /// </summary>
    private const double PanelWidth = 400;

    /// <summary>A row's height: one line with the room of a menu's.</summary>
    private const double RowHeight = 32;

    /// <summary>Between the box and the panel: the page's title beside the box ends above the panel's top edge.</summary>
    private const double Gap = Space.S;

    /// <summary>The corners of the chosen row's fill, inside the panel's <see cref="Radius.Overlay"/>.</summary>
    private const double FillRadius = 6;

    /// <summary>A title's most room: the panel's less its edge, the paddings, the icon and the gap after it.</summary>
    private const double TitleRoom = PanelWidth - 2 - 2 * Space.XS - 2 * Space.M - IconSize.Medium - Space.M;

    /// <summary>A row that can be chosen: its container in the list, its fill, and the parts that turn with the fill in high contrast.</summary>
    private sealed record Row(ListViewItem Item, Border Fill, List<FrameworkElement> Parts);

    private readonly AutoSuggestBox _box;
    /// <summary>The list in the box's pop-up; null until the box has its template.</summary>
    private ListView? _list;
    /// <summary>The panel the list is in, the pop-up's child.</summary>
    private Border? _panel;
    private List<Row> _rows = [];
    /// <summary>The pop-up opened over the box (the window at the foot of the screen), where the box turns its list upside down.</summary>
    private bool _above;

    public SettingsSearchResults(AutoSuggestBox box)
    {
        _box = box;
        // The box squares its own lower corners and the panel's upper ones where the two touch; these don't.
        AutoSuggestBoxHelper.SetKeepInteriorCornersSquare(box, false);
        box.Loaded += (_, _) => Attach();
        box.PreviewKeyDown += OnKey;
    }

    /// <summary>What the chosen row is called, for the announcement of the count: what Enter opens now.</summary>
    public string? ChosenName => Chosen is { } row ? AutomationProperties.GetName(row.Item) : null;

    /// <summary>
    /// The row Enter opens: the one the arrows chose, else the first. None is selected in the list until an arrow is pressed,
    /// as the box clears its list's selection at each letter typed.
    /// </summary>
    private Row? Chosen => _rows.FirstOrDefault(row => ReferenceEquals(row.Item, _list?.SelectedItem)) ?? _rows.FirstOrDefault();

    /// <summary>What a suggestion of the box stands for: a <see cref="SettingsIndex.Result"/> or an <see cref="InHistory"/>.</summary>
    public static object? Meaning(object? suggestion) => (suggestion as FrameworkElement)?.Tag;

    /// <summary>Lists what <paramref name="query"/> found and opens the panel.</summary>
    public void Show(string query, IReadOnlyList<SettingsIndex.Result> results)
    {
        Attach();
        List<object> items = [];
        _rows = [];
        if (results.Count == 0) items.Add(None(query));
        string? place = null;
        foreach (var result in results)
        {
            var names = result.Path != place;
            place = result.Path;
            Add(ResultRow(result, query, names));
        }
        Add(HistoryRow(query));
        Paint();
        // Before it opens, in the theme there is now.
        if (_panel != null && !Brand.HighContrast)
        {
            _panel.Background = Sheet.PanelBrush;
            _panel.BorderBrush = Sheet.PanelBorderBrush;
        }
        _box.ItemsSource = items;
        _box.IsSuggestionListOpen = true;

        void Add(Row row)
        {
            _rows.Add(row);
            items.Add(row.Item);
        }
    }

    public void Hide()
    {
        _rows = [];
        _box.ItemsSource = null;
        _box.IsSuggestionListOpen = false;
    }

    // MARK: - The panel

    /// <summary>Finds the box's own pop-up and its list, once it has them, and gives them the panel's look.</summary>
    private void Attach()
    {
        if (_panel != null) return;
        foreach (var popup in PageBase.Descendants<Popup>(_box))
        {
            if (popup.Child is not Border { Child: ListView list } panel) continue;
            _panel = panel;
            _list = list;
            // The box gives the panel its own width; a minimum width outranks it, and the panel grows to the right.
            panel.MinWidth = PanelWidth;
            panel.Padding = new Thickness(Space.XS);
            list.Margin = new Thickness(0);
            list.Padding = new Thickness(0);
            // The rows draw their own fill (Paint), the first one's too, which the list doesn't know as selected.
            foreach (var state in new[] { "Selected", "SelectedPointerOver", "SelectedPressed", "PointerOver", "Pressed" })
                list.Resources["ListViewItemBackground" + state] = new SolidColorBrush(Colors.Transparent);
            foreach (var state in new[] { "", "PointerOver", "Pressed", "Disabled" })
                list.Resources["ListViewItemSelectionIndicator" + state + "Brush"] = new SolidColorBrush(Colors.Transparent);
            list.SelectionChanged += (_, _) => Paint();
            Place(panel, above: false);
            // On which side of the box it opened is known only now.
            popup.Opened += (_, _) =>
            {
                _above = panel.TransformToVisual(_box).TransformPoint(new Windows.Foundation.Point(0, 0)).Y < 0;
                Place(panel, _above);
            };
            return;
        }
    }

    /// <summary>
    /// The room between the box and the panel. The box puts the panel at its text's edge, inside its own 1 px border, and
    /// leaves the panel's upper margin alone.
    /// </summary>
    private static void Place(Border panel, bool above) => panel.Margin = new Thickness(0, above ? -(Gap + 1) : Gap + 1, 0, 0);

    /// <summary>
    /// ↑ and ↓ go from the row that looks chosen, which at first is the first one; the box's own arrows would start over on it.
    /// They stop at either end, as on macOS. The choice is the list's selection, so Narrator says it and Enter submits it.
    /// </summary>
    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is not (VirtualKey.Up or VirtualKey.Down) || _list == null || !_box.IsSuggestionListOpen || Chosen is not { } chosen) return;
        e.Handled = true;
        var down = e.Key == VirtualKey.Down != _above;
        _list.SelectedItem = _rows[Math.Clamp(_rows.IndexOf(chosen) + (down ? 1 : -1), 0, _rows.Count - 1)].Item;
    }

    // MARK: - Rows

    private void Paint()
    {
        var chosen = Chosen;
        foreach (var row in _rows)
        {
            var on = ReferenceEquals(row, chosen);
            row.Fill.Background = !on ? new SolidColorBrush(Colors.Transparent)
                : Brand.HighContrast ? Palette.Theme("SystemColorHighlightColorBrush")
                : Brand.SelectionBrush(Brand.ThemeOf(_box));
            if (!Brand.HighContrast) continue;
            foreach (var part in row.Parts)
            {
                var ink = on ? Palette.Theme("SystemColorHighlightTextColorBrush") : Ui.Primary;
                if (part is TextBlock text) text.Foreground = ink;
                else if (part is IconElement icon) icon.Foreground = ink;
            }
        }
    }

    /// <summary>
    /// A setting, on one line: the letters typed heavier in its title, and after it where it is. With <paramref name="names"/>
    /// false the row above is from the same place: its icon and name aren't said again, but to Narrator and in the tooltip.
    /// </summary>
    private Row ResultRow(SettingsIndex.Result result, string query, bool names)
    {
        var page = SettingsPageInfo.Parse(result.Entry.Page) ?? SettingsPage.General;
        // The page's glyph, quiet as the sidebar's (WO-217); a place of one page has the sidebar's own.
        var icon = names ? Ui.Icon(page.IsTab() && page != SettingsPage.Words ? PageHue.Glyph(page) : page.Place().Glyph(), IconSize.Medium, Ui.Secondary) : null;
        var title = Ui.Text("", TextRole.Body);
        FoundRuns.Fill(title, result.Title, query, wordStarts: true);
        var place = names && result.Path.Length > 0 ? Ui.Text(result.Path, TextRole.Caption, Ui.Secondary) : null;
        return Line(icon, title, place, result.Path.Length > 0 ? $"{result.Title}, {result.Path}" : result.Title, result);
    }

    /// <summary>The way on to the dictations themselves, under a hairline.</summary>
    private Row HistoryRow(string query)
    {
        var name = Title(query);
        var title = Ui.Text(name, TextRole.Body);
        // The sign that it leads to another search, close to its words.
        var on = Ui.Text("›", TextRole.Body, Ui.Secondary);
        on.Margin = new Thickness(-Space.S, 0, 0, 0);
        title.MaxWidth = TitleRoom - Space.L;
        var row = Line(Ui.Icon(Glyphs.Search, IconSize.Medium, Ui.Secondary), title, on, name, new InHistory(query));
        row.Item.Content = new StackPanel { Children = { Rule(), row.Fill }, Tag = row.Item.Tag };
        return row;

        static Border Rule() => new()
        {
            Height = 1, Background = Sheet.HairlineBrush, Margin = new Thickness(Space.M, Space.XS, Space.M, Space.XS),
        };
    }

    /// <summary>"Search History for “…”", which the macOS sidebar's last row says too.</summary>
    private static string Title(string query) => L($"在历史记录中搜索「{query}」", $"Search History for “{query}”");

    /// <summary>"No settings match “…”", which can't be chosen.</summary>
    private static ListViewItem None(string query)
    {
        var text = Ui.Text(NoMatch(query), TextRole.Body, Ui.Secondary, wrap: true);
        text.Margin = new Thickness(Space.M, Space.XS, Space.M, Space.XS);
        text.VerticalAlignment = VerticalAlignment.Center;
        var item = Item(text, NoMatch(query), tag: null);
        item.MinHeight = RowHeight;
        item.IsEnabled = false;
        item.IsHitTestVisible = false;
        item.Resources["ListViewItemDisabledThemeOpacity"] = 1.0;
        return item;
    }

    public static string NoMatch(string query) => L($"没有符合「{query}」的设置", $"No settings match “{query}”");

    private Row Line(FontIcon? icon, TextBlock title, TextBlock? after, string name, object tag)
    {
        var line = new Grid
        {
            ColumnSpacing = Space.M,
            Padding = new Thickness(Space.M, 0, Space.M, 0),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(IconSize.Medium) },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
        };
        List<FrameworkElement> parts = [title];
        // Its own width before the place gets any: the place is cut first.
        if (double.IsInfinity(title.MaxWidth)) title.MaxWidth = TitleRoom;
        Grid.SetColumn(title, 1);
        if (icon != null) parts.Add(icon);
        if (after != null)
        {
            parts.Add(after);
            Grid.SetColumn(after, 2);
        }
        foreach (var part in parts)
        {
            part.VerticalAlignment = VerticalAlignment.Center;
            if (part is TextBlock text)
            {
                text.TextWrapping = TextWrapping.NoWrap;
                text.TextTrimming = TextTrimming.CharacterEllipsis;
            }
            line.Children.Add(part);
        }
        var fill = new Border { Child = line, Height = RowHeight, CornerRadius = new CornerRadius(FillRadius), Tag = tag };
        var item = Item(fill, name, tag);
        var row = new Row(item, fill, parts);
        fill.PointerEntered += (_, _) =>
        {
            if (!Brand.HighContrast && !ReferenceEquals(row, Chosen)) fill.Background = Sheet.ControlFillBrush;
        };
        fill.PointerExited += (_, _) => Paint();
        void Tip() => ToolTipService.SetToolTip(fill, title.IsTextTrimmed || after is { IsTextTrimmed: true } ? name : null);
        title.IsTextTrimmedChanged += (_, _) => Tip();
        if (after != null) after.IsTextTrimmedChanged += (_, _) => Tip();
        return row;
    }

    /// <summary>A row's container, nothing of its own round <paramref name="content"/>. Both carry the tag: a click gives the box the one, Enter the other.</summary>
    private static ListViewItem Item(FrameworkElement content, string name, object? tag)
    {
        var item = new ListViewItem
        {
            Content = content, Tag = tag,
            MinHeight = 0, Padding = new Thickness(0), Margin = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        AutomationProperties.SetName(item, name);
        return item;
    }
}
