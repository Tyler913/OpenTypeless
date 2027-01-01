// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// What a row of Words' two lists is drawn on: no line between two of them, which ruled the page like a form, but a fill
/// under the one that's pointed at or has the keyboard, <see cref="Space.S"/> past its ends. As macOS' <c>ListRowGround</c>.
/// </summary>
internal static class ListRowGround
{
    /// <summary>The fill, behind everything else in <paramref name="row"/>, out of sight. None in high contrast, where the row's own controls say it.</summary>
    /// <param name="columns">How many columns the row has.</param>
    public static Border Lay(Grid row, int columns)
    {
        var fill = new Border
        {
            Background = Brand.HighContrast ? null : Brand.Theme("SheetControlFillHoverBrush", "SubtleFillColorSecondaryBrush"),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Margin = new Thickness(-Space.S - row.Padding.Left, 0, -Space.S - row.Padding.Right, 0),
            Opacity = 0,
            IsHitTestVisible = false,
        };
        Grid.SetColumnSpan(fill, columns);
        row.Children.Insert(0, fill);
        LeaveLine(row);
        return fill;
    }

    /// <summary>
    /// Takes away the hairline a <see cref="BoundedList"/> draws over <paramref name="item"/>: it's the other child of the
    /// grid the list put it in, known once the item is in the page.
    /// </summary>
    public static void LeaveLine(FrameworkElement item) => item.Loading += (_, _) =>
    {
        if (item.Parent is not Grid holder) return;
        foreach (var line in holder.Children.OfType<Microsoft.UI.Xaml.Shapes.Rectangle>()) line.Opacity = 0;
    };
}

/// <summary>
/// A word as a sheet's row (WO-179, as macOS' WordRow): the word, at the row's end what it replaces (WO-60) and when and from
/// what it was learned (4.0; under the word where they don't both fit), and there, while the row is pointed at or has the
/// keyboard, the offer to always replace a misheard form, Add back for a learned word the vocabulary lost, and ✕, the page's
/// one <see cref="StylePage.RemoveButton"/>. Every row starts with the star of a word to always
/// get right (WO-196, WO-200), in sight only while it's on or the row is pointed at, so what's read down the list is words; it
/// stands under the add field's +, and the words under what that says. The row's menu (the menu key's too) has it as well.
/// <para>
/// One row shows one word after another as the list is scrolled and filtered (WO-215, <see cref="BoundedList.LazyRow.Reuses"/>):
/// everything it says is said in <see cref="Show"/>, and what it does, it does to the word it shows then.
/// </para>
/// </summary>
internal sealed class WordRow : Grid
{
    /// <summary>What the page does with a word. The control is the one that was used, for where the focus goes.</summary>
    internal sealed record Actions(Action<WordList.Row, Control> Remove, Action<WordList.Row, bool, Control?> Star,
                                   Action<Correction> Replace, Action<WordList.Row, Control> AddBack);

    private readonly Actions _actions;
    /// <summary>A word's row is lower than a setting's (4.0), so more of them show.</summary>
    internal const double RowHeight = 32;
    private readonly WordLine _line;
    private readonly TextBlock _term = Ui.Text("", TextRole.RowTitle, Sheet.PrimaryBrush, wrap: true);
    private readonly TextBlock _detail = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
    private readonly MenuFlyoutItem _removeItem = new() { Text = L("移除", "Remove") };
    private readonly StackPanel _trailing = new() { Orientation = Orientation.Horizontal, Spacing = Space.S };
    /// <summary>The offer and Add back, made for the first word that has them: most have neither.</summary>
    private Button? _replace, _back;
    private readonly FontIcon _glyph = Ui.Icon(Glyphs.Star, IconSize.Regular, Sheet.SecondaryBrush);
    /// <summary>The star's place, which has the tooltip while the star is off: a button that's off shows none.</summary>
    private readonly Grid _slot;
    private readonly ToggleMenuFlyoutItem _item = new() { Text = L("总要写对这个词", "Always get this right") };
    private readonly MenuFlyoutItem _full = new() { Text = NoStarLeft, IsEnabled = false };
    private readonly MenuFlyout _menu;
    /// <summary>The word the menu was opened on, should the row show another before it's used.</summary>
    private WordList.Row? _menuWord;

    private WordList.Row _word = new("", null, null, IsMissing: false);
    private Correction? _proposal;
    private bool _canStar;
    private bool _pointerOver;
    private readonly Border _ground;
    private string? _starTip, _slotTip;

    public WordRow(Actions actions)
    {
        _actions = actions;
        // A background, so that a right-click anywhere on the row opens its menu.
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        ColumnSpacing = Space.S;
        Padding = new Thickness(Space.S, 0, 0, 0);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(IconSize.Medium) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        Remove = StylePage.RemoveButton("");
        Remove.Click += (_, _) => _actions.Remove(_word, Remove);
        _trailing.Children.Add(Remove);
        _line = new WordLine(_term, _detail, _trailing);
        SetColumn(_line, 1);
        MinHeight = RowHeight;

        Star = new ToggleButton
        {
            Content = _glyph,
            Padding = new Thickness(0, Space.XS, 0, Space.XS),
            MinWidth = 0,
            MinHeight = 0,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        _slot = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Children = { Star } };
        _slot.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(_slot);
        Children.Add(_line);
        _ground = ListRowGround.Lay(this, ColumnDefinitions.Count);

        PointerEntered += (_, _) => Point(true);
        PointerExited += (_, _) => Point(false);
        // Taken out from under the pointer, it isn't told that the pointer left.
        Unloaded += (_, _) => Point(false);
        GotFocus += (_, e) =>
        {
            _hasKeyboard = e.OriginalSource is Control { FocusState: FocusState.Keyboard or FocusState.Programmatic };
            ShowState();
        };
        LostFocus += (_, _) =>
        {
            _hasKeyboard = false;
            ShowState();
        };
        // Checked and Unchecked, which a screen reader's toggle raises too; the rows are drawn again once the button is done.
        Star.Checked += OnToggled;
        Star.Unchecked += OnToggled;

        _menu = new MenuFlyout { Items = { _item, _removeItem } };
        _removeItem.Click += (_, _) => _actions.Remove(_menuWord ?? _word, Remove);
        _menu.Opening += (_, _) => _menuWord = _word;
        _item.Click += (_, _) =>
        {
            var word = _menuWord ?? _word;
            _actions.Star(word, !word.IsStarred, null);
        };
    }

    /// <summary>The row's ✕.</summary>
    public Button Remove { get; }

    /// <summary>
    /// A word's star (WO-196, WO-200), a toggle for the pointer, the keyboard and a screen reader: filled while it's on, an
    /// outline while the pointer is over its row or the keyboard on it, otherwise out of sight and there all the same. Off,
    /// with the reason in its tooltip, once every star is taken.
    /// </summary>
    public ToggleButton Star { get; }

    /// <summary>Shows <paramref name="word"/>, <paramref name="line"/> under it.</summary>
    /// <param name="proposal">A misheard form it could always replace, offered as a button.</param>
    /// <param name="canStar">Whether its star does anything (<see cref="WordList.CanStar"/>).</param>
    public void Show(WordList.Row word, string? line, Correction? proposal, bool canStar)
    {
        _word = word;
        _proposal = proposal;
        _canStar = canStar;
        var name = new VocabularyEntry(word.Replaces, word.Term).Text;
        _term.Text = word.Term;
        _detail.Text = line ?? "";
        _detail.Visibility = string.IsNullOrEmpty(line) ? Visibility.Collapsed : Visibility.Visible;
        var remove = L($"移除 {name}", $"Remove {name}");
        AutomationProperties.SetName(Remove, remove);
        ToolTipService.SetToolTip(Remove, word.Learned == null ? remove : L("从词汇表删除，以后不再自动学习", "Remove from the vocabulary and never learn it again"));

        if (proposal != null) _replace ??= Replace();
        if (_replace != null)
        {
            _replace.Visibility = proposal != null ? Visibility.Visible : Visibility.Collapsed;
            if (proposal != null) Ui.Label(_replace, L($"以后总把“{proposal.Heard}”换成 {proposal.Corrected}", $"Always replace “{proposal.Heard}” with {proposal.Corrected}"));
        }
        if (word.IsMissing) _back ??= AddBack();
        if (_back != null) _back.Visibility = word.IsMissing ? Visibility.Visible : Visibility.Collapsed;

        // Not for a word the vocabulary doesn't hold, which the models aren't told: its column stays empty.
        _slot.Visibility = _item.Visibility = word.IsMissing ? Visibility.Collapsed : Visibility.Visible;
        if (!ReferenceEquals(ContextFlyout, _menu)) ContextFlyout = _menu;
        ShowState();
        if (word.IsMissing)
        {
            _menu.Items.Remove(_full);
            return;
        }
        Star.IsChecked = word.IsStarred;
        Star.IsEnabled = canStar;
        AutomationProperties.SetName(Star, StylePage.StarName(name));
        AutomationProperties.SetHelpText(Star, canStar ? "" : NoStarLeft);
        _glyph.Foreground = word.IsStarred ? Sheet.PrimaryBrush : Sheet.SecondaryBrush;
        Ui.SetGlyph(_glyph, Glyphs.Star, filled: word.IsStarred);
        Tip(Star, ref _starTip, !canStar ? null
            : word.IsStarred ? L("总要写对这个词：已开启。点一下关闭", "Always get this right: on. Click to turn it off")
            : L("总要写对这个词", "Always get this right"));
        Tip(_slot, ref _slotTip, canStar ? null : NoStarLeft);
        // A star can always be taken off, and put on while there's room.
        _item.IsChecked = word.IsStarred;
        _item.IsEnabled = canStar;
        if (canStar) _menu.Items.Remove(_full);
        else if (!_menu.Items.Contains(_full)) _menu.Items.Insert(1, _full);
    }

    /// <summary>Which it is of how many that show, on the row's first control: "12 of 1,000", for a screen reader.</summary>
    public void Place(int number, int count)
    {
        AutomationProperties.SetPositionInSet(Star, number);
        AutomationProperties.SetSizeOfSet(Star, count);
        // A word without a star says it on its ✕.
        AutomationProperties.SetPositionInSet(Remove, _word.IsMissing ? number : -1);
        AutomationProperties.SetSizeOfSet(Remove, _word.IsMissing ? count : -1);
    }

    /// <summary>Why a star can't be put on, in its tooltip and in the row's menu.</summary>
    private static string NoStarLeft => L($"最多 {WordList.StarLimit} 个词，先去掉一个的星标", $"{WordList.StarLimit} words at most: take a star off one first");

    private static void Tip(UIElement on, ref string? said, string? tip)
    {
        if (said == tip) return;
        said = tip;
        ToolTipService.SetToolTip(on, tip);
    }

    private void OnToggled(object sender, RoutedEventArgs e)
    {
        var word = _word;
        // Set by Show, not by anyone.
        if (Star.IsChecked == word.IsStarred) return;
        DispatcherQueue.TryEnqueue(() => _actions.Star(word, !word.IsStarred, Star));
    }

    private void Point(bool over)
    {
        _pointerOver = over;
        ShowState();
    }

    /// <summary>
    /// A star that's off shows, an outline, while the row is pointed at or has the keyboard, as the row's fill and its actions
    /// do. Out of sight it takes the keyboard and a screen reader all the same, but no click: a finger, which doesn't point
    /// first, would put on a star it can't see.
    /// </summary>
    private void ShowState()
    {
        var active = _pointerOver || _hasKeyboard || UISnapshots.FocusedStar == _word.Id;
        _glyph.Opacity = _word.IsStarred ? 1 : !active ? 0 : _canStar ? 1 : 0.3;
        _slot.IsHitTestVisible = active || _word.IsStarred;
        _ground.Opacity = active ? 1 : 0;
        _line.ShowsActions = active;
    }

    private bool _hasKeyboard;

    private Button Replace()
    {
        var replace = StylePage.IconButton(Glyphs.ArrowRight, "");
        replace.Click += (_, _) =>
        {
            if (_proposal is { } pair) _actions.Replace(pair);
        };
        _trailing.Children.Insert(0, replace);
        return replace;
    }

    private Button AddBack()
    {
        var back = new Button { Content = L("加回", "Add back"), VerticalAlignment = VerticalAlignment.Center };
        back.Click += (_, _) => _actions.AddBack(_word, back);
        // Between the offer and ✕.
        _trailing.Children.Insert(_trailing.Children.Count - 1, back);
        Sheet.Shape(back);
        return back;
    }
}

/// <summary>
/// What a word's row says and does (4.0): the word, what's known of it at the line's end, or under it where the two don't fit
/// beside each other, and the actions, which take the end while they show: the words are laid out for the width that leaves, so
/// none is laid out anew as the pointer comes and goes.
/// </summary>
internal sealed class WordLine : Panel
{
    private const double Gap = Space.L;
    private const double Edge = Space.XS;
    private readonly FrameworkElement _term, _detail, _actions;
    private bool _beside, _shows = true;

    public WordLine(FrameworkElement term, FrameworkElement detail, FrameworkElement actions)
    {
        (_term, _detail, _actions) = (term, detail, actions);
        foreach (var child in new UIElement[] { term, detail, actions }) Children.Add(child);
        ShowsActions = false;
    }

    /// <summary>Whether the actions are in sight; out of it they still take the keyboard, which brings them back, but no click.</summary>
    public bool ShowsActions
    {
        set
        {
            if (_shows == value) return;
            _shows = value;
            _actions.Opacity = value ? 1 : 0;
            _actions.IsHitTestVisible = value;
            InvalidateArrange();
        }
    }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : Sheet.SingleColumnMax;
        var free = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
        _actions.Measure(free);
        _term.Measure(free);
        _detail.Measure(free);
        var room = Math.Max(0, width - _actions.DesiredSize.Width - Space.S);
        var detail = Math.Ceiling(_detail.DesiredSize.Width);
        _beside = detail <= 0 || Math.Ceiling(_term.DesiredSize.Width) + Gap + detail <= room;
        if (!_beside || _term.DesiredSize.Width > room)
        {
            _term.Measure(new Windows.Foundation.Size(room, double.PositiveInfinity));
            _detail.Measure(new Windows.Foundation.Size(room, double.PositiveInfinity));
        }
        var words = _beside ? Math.Max(_term.DesiredSize.Height, _detail.DesiredSize.Height) : _term.DesiredSize.Height + _detail.DesiredSize.Height;
        return new Windows.Foundation.Size(width, Math.Max(words + 2 * Edge, _actions.DesiredSize.Height));
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        var (width, height) = (finalSize.Width, finalSize.Height);
        var actions = _actions.DesiredSize;
        var (term, detail) = (_term.DesiredSize, _detail.DesiredSize);
        _actions.Arrange(new Windows.Foundation.Rect(width - actions.Width, (height - actions.Height) / 2, actions.Width, actions.Height));
        if (_beside)
        {
            _term.Arrange(new Windows.Foundation.Rect(0, (height - term.Height) / 2, term.Width, term.Height));
            var end = _shows ? width - actions.Width - Space.S : width;
            _detail.Arrange(new Windows.Foundation.Rect(Math.Max(0, end - detail.Width), (height - detail.Height) / 2, detail.Width, detail.Height));
        }
        else
        {
            var top = (height - term.Height - detail.Height) / 2;
            _term.Arrange(new Windows.Foundation.Rect(0, top, term.Width, term.Height));
            _detail.Arrange(new Windows.Foundation.Rect(0, top + term.Height, detail.Width, detail.Height));
        }
        return finalSize;
    }
}

/// <summary>
/// A snippet as a row (round 9 §4.6): its trigger as a chip, then what it inserts on one line, cut at the end, and, while the
/// row is pointed at or has the keyboard (4.0), Edit and Delete. The same as macOS' SnippetRow. One row shows one snippet after another (WO-215), as <see cref="WordRow"/>.
/// </summary>
internal sealed class SnippetRow : Grid
{
    /// <summary>A chip's height (round 9 §4.6): the clean-up examples' and a snippet's trigger; as macOS.</summary>
    internal const double ChipHeight = 24;
    internal const double RowHeight = 36;

    private readonly TextBlock _trigger = Ui.Text("", TextRole.Detail);
    // A one-line preview by design (WO-84): its cut is expected, not one of the trims nobody meant. Its variables
    // (WO-94) as tokens.
    private readonly TextBlock _expansion = TrimAudit.Expected(Ui.Text("", TextRole.Body, Ui.Secondary));
    private Snippet _snippet = new();

    public SnippetRow(Action<Snippet> edit, Action<Snippet, Control> delete)
    {
        var pencil = StylePage.IconButton(Glyphs.Edit, L("编辑快捷短语", "Edit snippet"));
        pencil.Click += (_, _) => edit(_snippet);
        Delete = StylePage.RemoveButton(L("删除", "Delete"));
        Delete.Click += (_, _) => delete(_snippet, Delete);
        _trigger.VerticalAlignment = VerticalAlignment.Center;
        _trigger.TextTrimming = TextTrimming.CharacterEllipsis;
        _trigger.MaxLines = 1;
        _trigger.MaxWidth = 240; // a long trigger is cut with an ellipsis, leaving the expansion room
        // The trigger on the sheet's control fill (round 11), as its buttons and fields.
        var chip = new Border
        {
            Background = Sheet.ControlFillBrush,
            CornerRadius = new CornerRadius(ChipHeight / 2),
            Height = ChipHeight,
            Padding = new Thickness(Space.M, 0, Space.M, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _trigger,
        };
        _expansion.VerticalAlignment = VerticalAlignment.Center;
        _expansion.TextTrimming = TextTrimming.CharacterEllipsis;
        _expansion.MaxLines = 1;
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Space.XS, VerticalAlignment = VerticalAlignment.Center,
            Children = { pencil, Delete },
        };
        // On the column's edges, the chip at the left one.
        MinHeight = RowHeight;
        ColumnSpacing = Space.M;
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        SetColumn(_expansion, 1);
        SetColumn(buttons, 2);
        Children.Add(chip);
        Children.Add(_expansion);
        Children.Add(buttons);
        var ground = ListRowGround.Lay(this, ColumnDefinitions.Count);
        // They keep their room, so what's cut stays cut where it was.
        void Show(bool shows)
        {
            ground.Opacity = buttons.Opacity = shows ? 1 : 0;
            buttons.IsHitTestVisible = shows;
        }
        Show(false);
        PointerEntered += (_, _) => Show(true);
        PointerExited += (_, _) => Show(false);
        Unloaded += (_, _) => Show(false);
        GotFocus += (_, _) => Show(true);
        LostFocus += (_, _) => Show(false);
        // A click on the row opens it, for a finger too, which can't point; one on its buttons is theirs.
        buttons.Tapped += (_, e) => e.Handled = true;
        Tapped += (_, _) => edit(_snippet);
        var remove = new MenuFlyoutItem { Text = L("删除", "Delete") };
        remove.Click += (_, _) => delete(_snippet, Delete);
        ContextFlyout = new MenuFlyout { Items = { remove } };
    }

    /// <summary>The row's ✕.</summary>
    public Button Delete { get; }

    public void Show(Snippet snippet)
    {
        _snippet = snippet;
        _trigger.Text = snippet.Trigger;
        var line = StylePage.PreviewLine(snippet.Expansion);
        if (SnippetVariables.HasVariables(line)) StylePage.PreviewInlines(_expansion, line);
        else _expansion.Text = SnippetVariables.PreviewText(line);
        AutomationProperties.SetName(this, snippet.Trigger);
    }
}
