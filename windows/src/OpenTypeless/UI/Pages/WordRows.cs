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
/// A word as a sheet's row (WO-179, as macOS' WordRow): the word, under it what it replaces (WO-60) and when and from
/// what it was learned, and at its end the offer to always replace a misheard form, Add back for a learned word the
/// vocabulary lost, and ✕, the page's one <see cref="StylePage.RemoveButton"/>. Every row starts with the star of a word to always
/// get right (WO-196, WO-200), so all words stand on one edge; the row's menu (the menu key's too) has it as well.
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
    private readonly CardRow _card;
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
    private string? _starTip, _slotTip;

    public WordRow(Actions actions)
    {
        _actions = actions;
        // A background, so that a right-click anywhere on the row opens its menu.
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        ColumnSpacing = Space.S;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(IconSize.Medium) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        Remove = StylePage.RemoveButton("");
        Remove.Click += (_, _) => _actions.Remove(_word, Remove);
        _trailing.Children.Add(Remove);
        _card = new CardRow { Trailing = _trailing };
        SetColumn(_card, 1);

        Star = new ToggleButton
        {
            Content = _glyph,
            // The glyph stands at the text's edge, not its padding.
            Padding = new Thickness(0, Space.XS, 0, Space.XS),
            MinWidth = 0,
            MinHeight = 0,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        _slot = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Children = { Star } };
        // The star centres on the word and its line, as a mode's glyph does.
        _card.SizeChanged += (_, _) => ShortcutPage.CentreGlyph(_slot, _card);
        Children.Add(_slot);
        Children.Add(_card);

        PointerEntered += (_, _) => ShowStar(pointerOver: true);
        PointerExited += (_, _) => ShowStar(pointerOver: false);
        // Taken out from under the pointer, it isn't told that the pointer left.
        Unloaded += (_, _) => ShowStar(pointerOver: false);
        Star.GotFocus += (_, _) => ShowStar(_pointerOver);
        Star.LostFocus += (_, _) => ShowStar(_pointerOver);
        // Checked and Unchecked, which a screen reader's toggle raises too; the rows are drawn again once the button is done.
        Star.Checked += OnToggled;
        Star.Unchecked += OnToggled;

        _menu = new MenuFlyout { Items = { _item } };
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
        _card.Title = word.Term;
        _card.Subtitle = line;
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
        _slot.Visibility = word.IsMissing ? Visibility.Collapsed : Visibility.Visible;
        var menu = word.IsMissing ? null : _menu;
        if (!ReferenceEquals(ContextFlyout, menu)) ContextFlyout = menu;
        if (word.IsMissing) return;
        Star.IsChecked = word.IsStarred;
        Star.IsEnabled = canStar;
        AutomationProperties.SetName(Star, StylePage.StarName(name));
        AutomationProperties.SetHelpText(Star, canStar ? "" : NoStarLeft);
        _glyph.Foreground = word.IsStarred ? Brand.Theme("SheetAccentBrush", "AccentTextFillColorPrimaryBrush") : Sheet.SecondaryBrush;
        Ui.SetGlyph(_glyph, Glyphs.Star, filled: word.IsStarred);
        Tip(Star, ref _starTip, !canStar ? null
            : word.IsStarred ? L("总要写对这个词：已开启。点一下关闭", "Always get this right: on. Click to turn it off")
            : L("总要写对这个词", "Always get this right"));
        Tip(_slot, ref _slotTip, canStar ? null : NoStarLeft);
        ShowStar(_pointerOver);
        // A star can always be taken off, and put on while there's room.
        _item.IsChecked = word.IsStarred;
        _item.IsEnabled = canStar;
        if (canStar) _menu.Items.Remove(_full);
        else if (_menu.Items.Count == 1) _menu.Items.Add(_full);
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

    private void ShowStar(bool pointerOver)
    {
        _pointerOver = pointerOver;
        var shows = _word.IsStarred || pointerOver || Star.FocusState == FocusState.Keyboard || UISnapshots.FocusedStar == _word.Id;
        _glyph.Opacity = !shows ? 0 : _canStar ? 1 : 0.4;
    }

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
        // Between the offer and ✕; shaped here, as the row may have shaped its controls already.
        _trailing.Children.Insert(_trailing.Children.Count - 1, back);
        Sheet.Shape(back);
        return back;
    }
}

/// <summary>
/// A snippet as a row (round 9 §4.6): its trigger as a chip, an arrow, then what it inserts on one line, cut at the end,
/// and Edit and Delete. The same as macOS' SnippetRow. One row shows one snippet after another (WO-215), as <see cref="WordRow"/>.
/// </summary>
internal sealed class SnippetRow : Grid
{
    /// <summary>A chip's height (round 9 §4.6): the clean-up examples' and a snippet's trigger; as macOS.</summary>
    internal const double ChipHeight = 28;

    private readonly TextBlock _trigger = Ui.Text("", TextRole.Body);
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
        var arrow = Ui.Icon(Glyphs.ArrowRight, IconSize.Small, Ui.Tertiary);
        arrow.VerticalAlignment = VerticalAlignment.Center;
        _expansion.VerticalAlignment = VerticalAlignment.Center;
        _expansion.TextTrimming = TextTrimming.CharacterEllipsis;
        _expansion.MaxLines = 1;
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Space.XS, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Space.M, 0, 0, 0),
            Children = { pencil, Delete },
        };
        // A sheet's row (round 11): on the column's edges, the sheet's padding and height.
        Padding = new Thickness(0, Sheet.RowVerticalPadding, 0, Sheet.RowVerticalPadding); // spacing-exempt: the sheet's 5
        MinHeight = Sheet.RowMinHeight;
        ColumnSpacing = Space.S;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        SetColumn(arrow, 1);
        SetColumn(_expansion, 2);
        SetColumn(buttons, 3);
        Children.Add(chip);
        Children.Add(arrow);
        Children.Add(_expansion);
        Children.Add(buttons);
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
