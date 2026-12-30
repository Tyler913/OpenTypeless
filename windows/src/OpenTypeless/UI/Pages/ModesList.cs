// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;
using TypelessCore;
using Windows.System;

namespace OpenTypeless.UI;

/// <summary>What a row of Modes' list shows.</summary>
/// <param name="Key">The mode's ID, or one of <see cref="ModesList"/>'s keys.</param>
/// <param name="Line">What it does, one line under its name; null: the name alone.</param>
/// <param name="End">At the end of the name's line: its keys, or "Off".</param>
/// <param name="ShortEnd">The same where a row of its family has no room for <paramref name="End"/> ("+ Ctrl", beside the dictation key's own row).</param>
/// <param name="IsOwn">One of the speaker's own, which can be dragged among them.</param>
internal sealed record ModeEntry(string Key, string Glyph, string Name, string? Line = null, string End = "", string? ShortEnd = null, bool IsOwn = false,
                                 string? Tip = null, bool IsOff = false);

/// <summary>
/// The left of Modes (4.0, WO-216): the page's title and one list, the built-in modes, "Your modes · 3 / 6" with the speaker's own,
/// New mode, and Keys at its foot. A click, or an arrow key, chooses (<see cref="Chosen"/>); New mode isn't chosen, it opens its
/// chooser (<see cref="NewMode"/>). The speaker's own are dragged into another order (<see cref="Placed"/>), which their … menu
/// does too. The page says what the rows show (<see cref="Show"/>): only a list with other rows is made again. As macOS'
/// <c>ModesList</c>.
/// </summary>
internal sealed class ModesList : UserControl
{
    public const string NewKey = "+new";
    public const string KeysKey = "+keys";
    private const string HeadingKey = "+heading";

    /// <summary>A mode's row, and one with a name alone.</summary>
    private const double RowHeight = 50;
    private const double ShortRowHeight = 40;
    private const double HeadingHeight = 40;
    /// <summary>How far a row's content is set in: 12 from its fill, which the item draws 4 inside itself.</summary>
    private const double RowInset = Space.L;
    /// <summary>The room at the list's top and foot, inside it.</summary>
    private const double Ends = Space.S;

    private sealed class Row
    {
        public required ListViewItem Item { get; init; }
        public required ModeEntry Entry { get; set; }
        public required FontIcon Icon { get; init; }
        public required TextBlock Name { get; init; }
        public required TextBlock Line { get; init; }
        public required TextBlock End { get; init; }
    }

    private readonly ListView _list;
    private readonly List<Row> _rows = [];
    private TextBlock _count = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
    /// <summary>Where a dragged mode will stand.</summary>
    private readonly Rectangle _mark = new()
    {
        Height = 2, Fill = Brand.InkBrush, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Visibility = Visibility.Collapsed,
        Margin = new Thickness(Space.L, 0, Space.L, 0),
    };
    private string _chosen = "";
    private string? _dragged;
    /// <summary>The list changes the choice itself: it isn't the user's.</summary>
    private bool _syncing;
    /// <summary>An arrow key moved the focus: the row it comes to is chosen.</summary>
    private bool _byArrow;

    /// <summary>Told the key of the row chosen by a click or a key.</summary>
    public Action<string>? Chosen { get; set; }
    /// <summary>Told that the chosen row was clicked, or Enter pressed on it: the way to the detail where it's shown alone.</summary>
    public Action? Opened { get; set; }
    /// <summary>New mode was pressed; its row, to open the chooser beside.</summary>
    public Action<FrameworkElement>? NewMode { get; set; }
    /// <summary>A mode of the speaker's own was dropped at this place among them (0 the first).</summary>
    public Action<string, int>? Placed { get; set; }
    /// <summary>Whether a mode of the speaker's own may be dragged: one with no instruction yet has no place to keep.</summary>
    public Func<string, bool>? CanPlace { get; set; }
    /// <summary>The menu of a mode of the speaker's own, by its ID.</summary>
    public Func<string, MenuFlyout>? MenuOf { get; set; }

    /// <param name="foot">What stands under the list: "Removed … · Undo".</param>
    public ModesList(FrameworkElement foot)
    {
        IsTabStop = false;
        var title = Ui.Text(SettingsPage.Modes.Title(), TextRole.PageTitle, Sheet.PrimaryBrush);
        title.MaxLines = 1;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        AutomationProperties.SetHelpText(title, PageHue.Subtitle(SettingsPage.Modes));
        _list = new ListView
        {
            SelectionMode = ListViewSelectionMode.Single,
            // New mode is a row the arrows come to and pass: a row is chosen as it gets the focus from them, but that one.
            SingleSelectionFollowsFocus = false,
            CanDragItems = true,
            AllowDrop = true,
            Padding = new Thickness(0, Ends, 0, Ends),
            // The rows' fill, which each item draws 4 inside itself, on the column's edges.
            Margin = new Thickness(-Space.XS, 0, -Space.XS, 0),
        };
        AutomationProperties.SetName(_list, SettingsPage.Modes.Title());
        // The chosen row on the sidebar's soft selection (round 10), not a card; per theme, so it follows a switch.
        foreach (var theme in new[] { ElementTheme.Light, ElementTheme.Dark })
        {
            var themed = new ResourceDictionary();
            foreach (var key in new[] { "ListViewItemBackgroundSelected", "ListViewItemBackgroundSelectedPointerOver", "ListViewItemBackgroundSelectedPressed" })
                themed[key] = Brand.SelectionBrush(theme);
            _list.Resources.ThemeDictionaries[theme.ToString()] = themed;
        }
        _list.SelectionChanged += OnSelectionChanged;
        _list.PreviewKeyDown += OnKey;
        _list.PreviewKeyUp += (_, _) => _byArrow = false;
        _list.GettingFocus += OnGettingFocus;
        _list.Tapped += (_, e) =>
        {
            if (RowOf(e.OriginalSource as DependencyObject) is not { } row) return;
            // The tap may come before the choice it makes.
            DispatcherQueue.TryEnqueue(() =>
            {
                if (row.Entry.Key == _chosen) Opened?.Invoke();
            });
        };
        _list.DragItemsStarting += OnDragStarting;
        _list.DragOver += OnDragOver;
        _list.DragLeave += (_, _) => _mark.Visibility = Visibility.Collapsed;
        _list.Drop += OnDrop;
        _list.DragItemsCompleted += (_, _) =>
        {
            _dragged = null;
            _mark.Visibility = Visibility.Collapsed;
        };
        _list.SizeChanged += (_, _) => PlaceKeys();

        var body = new Grid { Children = { _list, _mark } };
        Grid.SetRow(body, 1);
        Grid.SetRow(foot, 2);
        foot.Margin = new Thickness(Space.M, 0, Space.S, 0);
        Content = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = GridLength.Auto },
            },
            Children =
            {
                new Grid { Height = ModePage.HeadHeight, Margin = new Thickness(Space.M, 0, Space.M, Space.S), Children = { title } },
                body, foot,
            },
        };
    }

    /// <summary>
    /// Its page is left. The list is a drop target and a drag source, which WinUI registers outside the page's own tree, and
    /// its rows are elements put in as items: it lets go of both, so nothing native holds the rows, or the page through them.
    /// </summary>
    public void Close()
    {
        _list.SelectionChanged -= OnSelectionChanged;
        _list.DragItemsStarting -= OnDragStarting;
        _list.DragOver -= OnDragOver;
        _list.Drop -= OnDrop;
        _list.CanDragItems = false;
        _list.AllowDrop = false;
        _list.Items.Clear();
        _rows.Clear();
    }

    // MARK: What it shows

    /// <summary>
    /// Shows <paramref name="builtIn"/>, then <paramref name="own"/> under their heading, New mode and Keys, with
    /// <paramref name="chosen"/> chosen. Rows that are the same ones as before only change their words.
    /// </summary>
    public void Show(IReadOnlyList<ModeEntry> builtIn, IReadOnlyList<ModeEntry> own, string chosen)
    {
        var full = own.Count >= CustomModes.Limit;
        _count.Text = $"{own.Count} / {CustomModes.Limit}";
        ModeEntry[] entries =
        [
            .. builtIn, .. own,
            new(NewKey, Glyphs.Add, L("新建模式", "New mode"), full ? CustomModeProblem.Full.Message() : null, IsOff: full),
            new(KeysKey, Glyphs.Keyboard, KeysTitle),
        ];
        _syncing = true;
        try
        {
            if (!_rows.Select(row => row.Entry.Key).SequenceEqual(entries.Select(entry => entry.Key))) Make(entries);
            Fit(builtIn, own);
            for (var i = 0; i < entries.Length; i++) Fill(_rows[i], entries[i]);
            _chosen = chosen;
            Select();
        }
        finally
        {
            _syncing = false;
        }
        PlaceKeys();
    }

    public static string KeysTitle => L("按键", "Keys");

    private void Make(IReadOnlyList<ModeEntry> entries)
    {
        var focused = _rows.Any(row => row.Item.FocusState != FocusState.Unfocused);
        _list.Items.Clear();
        _rows.Clear();
        var heading = true;
        foreach (var entry in entries)
        {
            // Over the first of the speaker's own, or over New mode where there's none.
            if (heading && (entry.IsOwn || entry.Key == NewKey))
            {
                _list.Items.Add(Heading());
                heading = false;
            }
            var row = MakeRow(entry);
            _rows.Add(row);
            _list.Items.Add(row.Item);
        }
        if (focused) DispatcherQueue.TryEnqueue(() => FocusChosen());
    }

    /// <summary>"Your modes · 3 / 6", no choice and no stop for the keyboard.</summary>
    private ListViewItem Heading()
    {
        var name = Ui.Text(L("自定义模式", "Custom modes"), TextRole.SectionLabel, Sheet.SecondaryBrush);
        // A new one each time: the last is still the old heading's child, though its Parent is null once that's out of the list.
        _count = Ui.Text(_count.Text, TextRole.Detail, Sheet.SecondaryBrush);
        name.VerticalAlignment = _count.VerticalAlignment = VerticalAlignment.Bottom;
        AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level2);
        Grid.SetColumn(_count, 1);
        var item = Item(HeadingKey, HeadingHeight, new Grid
        {
            VerticalAlignment = VerticalAlignment.Stretch, Padding = new Thickness(0, 0, 0, Space.S),
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            Children = { name, _count },
        });
        item.VerticalContentAlignment = VerticalAlignment.Stretch;
        item.IsHitTestVisible = false;
        item.IsTabStop = false;
        return item;
    }

    private static ListViewItem Item(string key, double height, FrameworkElement content) => new()
    {
        Tag = key,
        Content = content,
        Padding = new Thickness(RowInset, 0, RowInset, 0),
        MinWidth = 0,
        MinHeight = 0,
        Height = height,
        CornerRadius = new CornerRadius(Sheet.ControlRadius),
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Center,
    };

    private Row MakeRow(ModeEntry entry)
    {
        var icon = Ui.Icon(entry.Glyph, IconSize.Medium, Sheet.SecondaryBrush);
        icon.Width = IconSize.Large;
        icon.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        var name = OneLine(TextRole.Body, Sheet.PrimaryBrush);
        var line = OneLine(TextRole.Detail, Sheet.SecondaryBrush);
        var end = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
        end.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(end, 1);
        Grid.SetRow(line, 1);
        Grid.SetColumnSpan(line, 2);
        var texts = new Grid
        {
            ColumnSpacing = Space.S, VerticalAlignment = VerticalAlignment.Center,
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } },
            Children = { name, end, line },
        };
        Grid.SetColumn(texts, 1);
        var item = Item(entry.Key, RowHeight, new Grid
        {
            ColumnSpacing = Space.M,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
            Children = { icon, texts },
        });
        var key = entry.Key;
        item.GotFocus += (_, _) =>
        {
            if (_byArrow && key != NewKey) _list.SelectedItem = item;
        };
        if (entry.IsOwn) item.ContextFlyout = MenuOf?.Invoke(key);
        return new Row { Item = item, Entry = entry, Icon = icon, Name = name, Line = line, End = end };
    }

    private static TextBlock OneLine(TextRole role, Microsoft.UI.Xaml.Media.Brush brush)
    {
        // A line that's cut is whole in the row's tooltip.
        var text = TrimAudit.Expected(Ui.Text("", role, brush));
        text.MaxLines = 1;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        return text;
    }

    /// <summary>Whether the names of each family leave room for the whole keys; else all of the family have the short ones, so they stay one column.</summary>
    private bool _wholeBuiltIn = true;
    private bool _wholeOwn = true;

    private void Fit(IReadOnlyList<ModeEntry> builtIn, IReadOnlyList<ModeEntry> own)
    {
        // What a row at the list's ordinary width has for the name, the gap and the keys: its 232, less the inset, the icon and
        // its gap, a pixel spare.
        const double room = 232 + 2 * Space.XS - 2 * RowInset - IconSize.Large - Space.M - Space.S - 1;
        if (_rows.Count == 0) return;
        var (name, end) = (_rows[0].Name, _rows[0].End);
        var weight = name.FontWeight;
        name.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        bool Whole(IEnumerable<ModeEntry> entries) => entries.All(entry => entry.ShortEnd is null || TextFit.Width(name, entry.Name) + TextFit.Width(end, entry.End) <= room);
        _wholeBuiltIn = Whole(builtIn);
        _wholeOwn = Whole(own);
        name.FontWeight = weight;
    }

    private void Fill(Row row, ModeEntry entry)
    {
        var whole = entry.IsOwn ? _wholeOwn : _wholeBuiltIn;
        row.Entry = entry;
        Ui.SetGlyph(row.Icon, entry.Glyph);
        row.Name.Text = entry.Name;
        row.Line.Text = entry.Line ?? "";
        row.Line.Visibility = string.IsNullOrEmpty(entry.Line) ? Visibility.Collapsed : Visibility.Visible;
        row.End.Text = whole ? entry.End : entry.ShortEnd ?? entry.End;
        row.Item.Height = Tall(entry);
        // New mode with six of them; the reason is its line.
        var off = entry.Key == NewKey && entry.IsOff;
        row.Item.IsEnabled = !off;
        row.Item.Opacity = off ? 0.55 : 1;
        string[] tip = [entry.End.Length > 0 && entry.End != row.End.Text ? entry.Name + ListLine.ItemSeparator + entry.End : entry.Name, .. new[] { entry.Line, entry.Tip }.OfType<string>()];
        ToolTipService.SetToolTip(row.Item, tip.Length > 1 ? string.Join("\n", tip) : null);
        AutomationProperties.SetName(row.Item, entry.End.Length > 0 ? $"{entry.Name}, {entry.End}" : entry.Name);
        AutomationProperties.SetHelpText(row.Item, entry.Line ?? "");
    }

    private static double Tall(ModeEntry entry) => string.IsNullOrEmpty(entry.Line) ? ShortRowHeight : RowHeight;

    /// <summary>Keys stands at the list's foot while there's room under the modes, else after them. The rows have their heights from the start, so this follows the list's own size alone.</summary>
    private void PlaceKeys()
    {
        if (_rows.Count == 0 || _rows[^1].Entry.Key != KeysKey) return;
        var spare = _list.ActualHeight - 2 * Ends - HeadingHeight - _rows.Sum(row => Tall(row.Entry));
        var margin = new Thickness(0, Math.Max(Space.S, Math.Floor(spare)), 0, 0);
        if (_rows[^1].Item.Margin != margin) _rows[^1].Item.Margin = margin;
    }

    // MARK: The choice

    private Row? RowFor(string key) => _rows.FirstOrDefault(row => row.Entry.Key == key);

    /// <summary>A row by its key: New mode's, for its chooser.</summary>
    public FrameworkElement? ItemFor(string key) => RowFor(key)?.Item;

    private Row? RowOf(DependencyObject? source)
    {
        for (var node = source; node is not null and not ListView; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
        {
            if (node is ListViewItem item) return _rows.FirstOrDefault(row => ReferenceEquals(row.Item, item));
        }
        return null;
    }

    /// <summary>The chosen row's look and the list's own idea of it.</summary>
    private void Select()
    {
        foreach (var row in _rows)
        {
            var chosen = row.Entry.Key == _chosen;
            row.Name.FontWeight = chosen ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
            row.Name.Foreground = row.Entry.Key == NewKey ? Sheet.SecondaryBrush : Sheet.PrimaryBrush;
            row.Icon.Foreground = chosen ? Sheet.PrimaryBrush : Sheet.SecondaryBrush;
            if (chosen && !ReferenceEquals(_list.SelectedItem, row.Item)) _list.SelectedItem = row.Item;
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        var key = (_list.SelectedItem as ListViewItem)?.Tag as string;
        if (key is null || key is NewKey or HeadingKey)
        {
            // New mode is pressed, not chosen, and one is always chosen: once this change is over the choice goes back.
            DispatcherQueue.TryEnqueue(() =>
            {
                _syncing = true;
                Select();
                _syncing = false;
                if (key == NewKey) PressNew();
            });
            return;
        }
        if (key == _chosen) return;
        _chosen = key;
        _syncing = true;
        Select();
        _syncing = false;
        Chosen?.Invoke(key);
    }

    private void PressNew()
    {
        if (RowFor(NewKey) is { Item.IsEnabled: true } row) NewMode?.Invoke(row.Item);
    }

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Up or VirtualKey.Down or VirtualKey.Home or VirtualKey.End or VirtualKey.PageUp or VirtualKey.PageDown:
                _byArrow = true;
                break;
            case VirtualKey.Enter:
                if (RowOf(e.OriginalSource as DependencyObject) is not { } row) return;
                e.Handled = true;
                if (row.Entry.Key == NewKey) PressNew();
                else if (row.Entry.Key != _chosen) _list.SelectedItem = row.Item;
                else Opened?.Invoke();
                break;
        }
    }

    /// <summary>Tab into the list comes to the chosen row, wherever the list was left.</summary>
    private void OnGettingFocus(UIElement sender, GettingFocusEventArgs e)
    {
        if (e.FocusState != FocusState.Keyboard || RowOf(e.OldFocusedElement) is not null) return;
        if (RowFor(_chosen) is { } row && !ReferenceEquals(e.NewFocusedElement, row.Item)) e.TrySetNewFocusedElement(row.Item);
    }

    /// <summary>The chosen row takes the keyboard and comes into view.</summary>
    public void FocusChosen(FocusState how = FocusState.Programmatic) => FocusRow(_chosen, how);

    public void FocusRow(string key, FocusState how = FocusState.Programmatic)
    {
        if (RowFor(key) is not { } row) return;
        _list.ScrollIntoView(row.Item);
        row.Item.Focus(how);
    }

    // MARK: Dragging the speaker's own

    /// <summary>What a drag carries, for this list alone: nothing another app could take.</summary>
    private const string DragFormat = "OpenTypeless.Mode";

    private void OnDragStarting(object sender, DragItemsStartingEventArgs e)
    {
        if (e.Items.FirstOrDefault() is not ListViewItem { Tag: string key } || RowFor(key) is not { Entry.IsOwn: true } || _rows.Count(row => row.Entry.IsOwn) < 2
            || CanPlace?.Invoke(key) == false)
        {
            e.Cancel = true;
            return;
        }
        _dragged = key;
        e.Data.SetData(DragFormat, key);
        e.Data.RequestedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
    }

    /// <summary>Where the dragged mode would stand among the speaker's own with the pointer at <paramref name="y"/>, and the height of the line that says so.</summary>
    private (int Place, double Line)? Target(double y)
    {
        var place = 0;
        double? line = null;
        foreach (var row in _rows.Where(row => row.Entry.IsOwn))
        {
            var top = row.Item.TransformToVisual(_list).TransformPoint(default).Y;
            line ??= top;
            if (y <= top + row.Item.ActualHeight / 2) break;
            line = top + row.Item.ActualHeight;
            if (row.Entry.Key != _dragged) place++;
        }
        return line is { } at ? (place, at) : null;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (_dragged is null || Target(e.GetPosition(_list).Y) is not { } target) return;
        e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
        e.DragUIOverride.IsCaptionVisible = false;
        e.DragUIOverride.IsGlyphVisible = false;
        e.Handled = true;
        _mark.Margin = new Thickness(Space.L, Math.Max(0, Math.Round(target.Line) - 1), Space.L, 0);
        _mark.Visibility = Visibility.Visible;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        _mark.Visibility = Visibility.Collapsed;
        if (_dragged is not { } key || Target(e.GetPosition(_list).Y) is not { } target) return;
        _dragged = null;
        e.Handled = true;
        // Once the drag is over: the list may be made again.
        DispatcherQueue.TryEnqueue(() => Placed?.Invoke(key, target.Place));
    }
}

/// <summary>The app's drawing of each <see cref="ModeIcon"/>. As macOS' symbols.</summary>
internal static class ModeIconGlyphs
{
    public static string Glyph(this ModeIcon icon) => icon switch
    {
        ModeIcon.Dictate => Glyphs.Microphone,
        ModeIcon.Ask => Glyphs.Help,
        ModeIcon.Edit => Glyphs.Edit,
        ModeIcon.Translate => Glyphs.Translate,
        ModeIcon.Mail => Glyphs.Mail,
        ModeIcon.Points => Glyphs.List,
        ModeIcon.Notes => Glyphs.Notes,
        ModeIcon.Formal => Glyphs.Briefcase,
        ModeIcon.Prompt => Glyphs.Prompt,
        ModeIcon.Code => Glyphs.Code,
        _ => Glyphs.Compose,
    };
}
