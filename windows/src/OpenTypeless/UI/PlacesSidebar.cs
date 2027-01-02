using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.System;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole)
// design-spacing: strict (scripts/ci/test_design_tokens.py: paddings and spacings on the 4-pt grid)

/// <summary>
/// The settings window's sidebar (docs/DESIGN-LANGUAGE.md): the search, the six places, and at its foot what the app is
/// doing while that's something to say. All three stand between the same two edges, their icons in one column and their words
/// in the next. Drawn by us as on macOS; the list under it is the system's, so the arrows, Narrator and the focus are too.
/// </summary>
internal sealed class PlacesSidebar : UserControl
{
    public const double SidebarWidth = 208;
    /// <summary>Between two places' fills.</summary>
    private const double RowGap = 4;
    private const double Dot = 8;

    private sealed record Row(SettingsPlace Place, ListViewItem Item, Border Fill, FontIcon Icon, TextBlock Name, Ellipse Warning);

    private readonly ListView _list = new()
    {
        SelectionMode = ListViewSelectionMode.Single,
        Padding = new Thickness(0),
        Margin = new Thickness(0, Space.M - RowGap / 2, 0, 0),
        // Nothing flies in, neither as the window opens nor in another language.
        ItemContainerTransitions = [],
    };
    private readonly List<Row> _rows = [];
    private Row? _hovered;
    private readonly Ellipse _dot = new() { Width = Dot, Height = Dot, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _status = Sheet.Lift(Ui.Text("", TextRole.Detail));
    private readonly Button _foot;
    /// <summary>A place is being chosen from code, which the window knows already.</summary>
    private bool _choosing;

    /// <summary>A place was chosen here, by a click or an arrow key.</summary>
    public event Action<SettingsPlace>? Chosen;
    /// <summary>The place shown already was clicked.</summary>
    public event Action<SettingsPlace>? ChosenAgain;
    /// <summary>A place's Ctrl+number.</summary>
    public event Action<SettingsPlace>? Called;
    public event Action? StatusClicked;

    public PlacesSidebar(FrameworkElement search)
    {
        IsTabStop = false;
        Width = SidebarWidth;
        foreach (var state in new[] { "", "PointerOver", "Pressed", "Selected", "SelectedPointerOver", "SelectedPressed" })
            _list.Resources["ListViewItemBackground" + state] = new SolidColorBrush(Colors.Transparent);
        foreach (var state in new[] { "", "PointerOver", "Pressed", "Disabled" })
            _list.Resources["ListViewItemSelectionIndicator" + state + "Brush"] = new SolidColorBrush(Colors.Transparent);
        ScrollViewer.SetHorizontalScrollMode(_list, ScrollMode.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(_list, ScrollBarVisibility.Hidden);
        _list.SelectionChanged += (_, _) =>
        {
            Paint();
            if (!_choosing && _list.SelectedItem is ListViewItem { Tag: SettingsPlace place }) Chosen?.Invoke(place);
        };

        _status.MaxLines = 1;
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(_status, 1);
        _foot = new Button
        {
            Content = new Grid
            {
                ColumnSpacing = NameGap,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = new GridLength(IconSize.Medium) },
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                },
                Children = { _dot, _status },
            },
            Height = Sheet.SearchHeight,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Padding = new Thickness(Space.M, 0, Space.M, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Colors.Transparent),
        };
        AutomationProperties.SetLiveSetting(_foot, AutomationLiveSetting.Polite);
        _foot.Click += (_, _) => StatusClicked?.Invoke();
        Grid.SetRow(_list, 1);
        Grid.SetRow(_foot, 2);
        Content = new Grid
        {
            Padding = new Thickness(Space.S, Space.M, Space.S, Space.S),
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = GridLength.Auto },
            },
            Children = { search, _list, _foot },
        };
        ActualThemeChanged += (_, _) => Paint();
        ShowStatus(null, null);
    }

    /// <summary>Between an icon and its name: the names start where the search's words do.</summary>
    private const double NameGap = Sheet.SearchText - Space.M - IconSize.Medium;

    /// <summary>The places in the language there is now, with none chosen.</summary>
    public void Build()
    {
        _rows.Clear();
        _list.Items.Clear();
        foreach (var place in SettingsPlaceInfo.All)
        {
            var row = MakeRow(place, _rows.Count);
            _rows.Add(row);
            _list.Items.Add(row.Item);
        }
        Paint();
    }

    private Row MakeRow(SettingsPlace place, int index)
    {
        var icon = Ui.Icon(place.Glyph(), IconSize.Medium);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var name = Sheet.Lift(Ui.Text(place.Title(), TextRole.Body));
        name.MaxLines = 1;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var warning = new Ellipse
        {
            Width = Dot, Height = Dot, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed,
        };
        Grid.SetColumn(name, 1);
        Grid.SetColumn(warning, 2);
        var fill = new Border
        {
            Height = Sheet.SearchHeight,
            Margin = new Thickness(0, RowGap / 2, 0, RowGap / 2),
            Padding = new Thickness(Space.M, 0, Space.M, 0),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Child = new Grid
            {
                ColumnSpacing = NameGap,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = new GridLength(IconSize.Medium) },
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                    new ColumnDefinition { Width = GridLength.Auto },
                },
                Children = { icon, name, warning },
            },
        };
        var item = new ListViewItem
        {
            Content = fill, Tag = place,
            MinHeight = 0, Padding = new Thickness(0), Margin = new Thickness(0),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            FocusVisualMargin = new Thickness(0, RowGap / 2, 0, RowGap / 2),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            // Its Ctrl+number in the tooltip (WO-22).
            KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Auto,
        };
        AutomationProperties.SetName(item, place.Title());
        var row = new Row(place, item, fill, icon, name, warning);
        item.PointerEntered += (_, _) =>
        {
            _hovered = row;
            Paint();
        };
        item.PointerExited += (_, _) =>
        {
            if (ReferenceEquals(_hovered, row)) _hovered = null;
            Paint();
        };
        item.Tapped += (_, _) => ChosenAgain?.Invoke(place);
        // Ctrl+1…6 in the sidebar's order.
        var accelerator = new KeyboardAccelerator { Key = (VirtualKey)((int)VirtualKey.Number1 + index), Modifiers = VirtualKeyModifiers.Control };
        accelerator.Invoked += (_, e) =>
        {
            e.Handled = true;
            Called?.Invoke(place);
        };
        item.KeyboardAccelerators.Add(accelerator);
        return row;
    }

    /// <summary>Chooses <paramref name="place"/>, telling nobody.</summary>
    public void Choose(SettingsPlace place)
    {
        if (_rows.FirstOrDefault(row => row.Place == place) is not { } row || ReferenceEquals(_list.SelectedItem, row.Item)) return;
        _choosing = true;
        try
        {
            _list.SelectedItem = row.Item;
        }
        finally
        {
            _choosing = false;
        }
        Paint();
    }

    /// <summary>The chosen place takes the focus, with no rectangle round it.</summary>
    public void FocusChosen() => (_list.SelectedItem as Control)?.Focus(FocusState.Programmatic);

    /// <summary>A warning dot at the end of each place that fixes what still stands in the way of a dictation.</summary>
    public void Warn(Func<SettingsPlace, bool> needed)
    {
        foreach (var row in _rows)
        {
            var shown = needed(row.Place);
            row.Warning.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetItemStatus(row.Item, shown ? L("需要处理", "Needs attention") : "");
        }
    }

    /// <summary>
    /// What the foot says: nothing at rest, where it keeps its place and can't be seen, pressed or read (the app being ready is
    /// no news, and its version is on Settings › General).
    /// </summary>
    public void ShowStatus(string? text, Brush? dot)
    {
        var shown = text != null;
        if (text != null) _status.Text = text;
        if (dot != null) _dot.Fill = dot;
        _status.Foreground = Ui.Secondary;
        _foot.Opacity = shown ? 1 : 0;
        _foot.IsHitTestVisible = shown;
        _foot.IsTabStop = shown;
        AutomationProperties.SetAccessibilityView(_foot, shown ? AccessibilityView.Content : AccessibilityView.Raw);
        AutomationProperties.SetName(_foot, text ?? "");
        ToolTipService.SetToolTip(_foot, text);
    }

    /// <summary>The last place's row and the foot, for the snapshots' check that the one never runs into the other.</summary>
    internal (FrameworkElement? Last, FrameworkElement Foot) Ends => (_rows.LastOrDefault()?.Item, _foot);

    /// <summary>
    /// The chosen place on the soft grey, its icon filled and in ink, its words in ink; the others quiet, with a fainter grey
    /// under the pointer. High contrast takes the system's highlight.
    /// </summary>
    private void Paint()
    {
        var theme = Brand.ThemeOf(this);
        foreach (var row in _rows)
        {
            var chosen = ReferenceEquals(row.Item, _list.SelectedItem);
            var highlighted = chosen && Brand.HighContrast;
            row.Fill.Background = highlighted ? Palette.Theme("SystemColorHighlightColorBrush")
                : chosen ? Brand.SelectionBrush(theme)
                : ReferenceEquals(row, _hovered) && !Brand.HighContrast ? new SolidColorBrush(Brand.Rgb(theme == ElementTheme.Dark ? 0xFFFFFFu : 0x2C2C30u, 0.05))
                : new SolidColorBrush(Colors.Transparent);
            Ui.SetGlyph(row.Icon, row.Place.Glyph(), filled: chosen);
            var ink = highlighted ? Palette.Theme("SystemColorHighlightTextColorBrush") : Sheet.PrimaryBrush;
            row.Icon.Foreground = chosen ? ink : Sheet.SecondaryBrush;
            row.Name.Foreground = ink;
            row.Warning.Fill = Brand.WarningFillBrush;
        }
        _status.Foreground = Ui.Secondary;
    }
}
