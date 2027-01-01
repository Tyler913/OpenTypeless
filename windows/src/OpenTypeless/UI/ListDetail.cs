// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TypelessCore;
using Windows.System;

namespace OpenTypeless.UI;

/// <summary>
/// A list beside what's chosen in it, with a hairline between them; where there's no room for both
/// (<see cref="ListDetailLayout"/>), one at a time: the list, or the detail alone with "‹ History" at its top-left. Then Esc,
/// Alt+Left or the mouse's Back show the list again. History's and Modes' frame (4.0, WO-218a; History's before). As macOS'
/// <c>ListDetail</c>. The list has its own keys (<see cref="ListView"/>); Enter on a row is the page's to pass on
/// (<see cref="ShowDetail"/>), as a click is. As a <c>plane</c> (History) the detail is a sheet of paper, the panel's white
/// from the top of the page to the window's right and bottom edge, and the list keeps the page's margin by itself.
/// </summary>
/// <example>
/// <code>
/// _frame = new ListDetail(_listPane, _detailPane, SettingsPage.Modes.Title(), ListDetailLayout.Modes)
/// {
///     HasChoice = () => _list.SelectedItem is ModeEntry,
///     FocusList = () => FocusSelected(FocusState.Keyboard),
/// };
/// _frame.InstallKeys(this);
/// _list.Tapped += (_, e) => { if (IsInEntry(e.OriginalSource)) _frame.ShowDetail(); };
/// // What was chosen comes in over 180 ms:
/// _list.SelectionChanged += (_, _) => { Build(_detailPane); Motion.ShowChoice(_detailPane); };
/// </code>
/// </example>
internal sealed class ListDetail : Grid
{
    /// <summary>In a window wider than this the page has no frame round it, and the list is its widest (WO-99). As macOS' <c>HistoryWidth</c>.</summary>
    public const double WideWindow = 1300;

    private readonly ListDetailLayout.ListWidths _widths;
    private readonly FrameworkElement _list;
    private readonly bool _plane;
    /// <summary>The detail, with no card round it (round 11): a hairline down its left edge parts it from the list.</summary>
    private readonly Border _detail = new() { BorderBrush = Sheet.HairlineBrush, BorderThickness = new Thickness(1, 0, 0, 0) };
    /// <summary>"‹ History" at the detail's top-left while it's shown alone (WO-114).</summary>
    private readonly HyperlinkButton _back = new() { Padding = new Thickness(0), MinHeight = 0, Visibility = Visibility.Collapsed };
    private bool _detailAlone;

    /// <param name="title">The page's name, on the way back to the list.</param>
    /// <param name="widths"><see cref="ListDetailLayout.History"/> or <see cref="ListDetailLayout.Modes"/>.</param>
    /// <param name="plane">The detail stands on a white plane that runs to the window's edges; the page gives no margins then.</param>
    public ListDetail(FrameworkElement list, FrameworkElement detail, string title, ListDetailLayout.ListWidths widths, bool plane = false)
    {
        _list = list;
        _plane = plane;
        _widths = widths;
        Panes = new ListDetailLayout.Panes(widths.Widest, false, false);
        ColumnSpacing = ListDetailLayout.Gap;
        _back.Content = Ui.Text("‹\u00A0" + title, TextRole.Body, Sheet.SecondaryBrush);
        _back.Margin = plane ? new Thickness(Sheet.Padding, Space.M, Sheet.Padding, 0) : new Thickness(Space.L, Space.S, Space.L, 0);
        _back.HorizontalAlignment = HorizontalAlignment.Left;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_back, title);
        _back.Click += (_, _) => ShowList();
        SetRow(detail, 1);
        _detail.Child = new Grid
        {
            RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = new GridLength(1, GridUnitType.Star) } },
            Children = { _back, detail },
        };
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths.Widest) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (plane)
        {
            _detail.Background = Sheet.PanelBrush;
            // The page's right margin, which the plane covers and a list alone keeps.
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Sheet.Padding) });
            SetColumnSpan(_detail, 2);
        }
        Children.Add(list);
        SetColumn(_detail, 1);
        Children.Add(_detail);
        // The list follows the panes' width (only the columns change, not the panes, so this doesn't loop, and only where the
        // layout is another, WO-197).
        // A plane's page has no margins of its own: what's laid out is the width between them, as on any page.
        SizeChanged += (_, e) => Apply(Math.Max(0, e.NewSize.Width - (plane ? 2 * Sheet.Padding : 0)));
    }

    /// <summary>The panes as the width last laid them out.</summary>
    public ListDetailLayout.Panes Panes { get; private set; }

    /// <summary>How far the way back stands in from the detail's side, on its text's edge.</summary>
    public double BackInset { init => _back.Margin = new Thickness(value, Space.S, Space.L, 0); }

    /// <summary>Whether there's something to show in the detail: with nothing chosen the list stays.</summary>
    public Func<bool> HasChoice { get; set; } = () => true;

    /// <summary>Gives the chosen row the keyboard, as the list comes back.</summary>
    public Action? FocusList { get; set; }

    /// <summary>Whether Esc is something else's now: a key being recorded.</summary>
    public Func<bool>? TakesEscape { get; set; }

    /// <summary>As the way back to the list is taken: what the detail was in the middle of ends.</summary>
    public Action? Returning { get; set; }

    /// <summary>
    /// While they go one at a time, whether the detail is the one shown. Setting it moves no focus: for the page's start, and
    /// what it's asked to open; <see cref="ShowDetail"/> and <see cref="ShowList"/> are for what the user does.
    /// </summary>
    public bool DetailAlone
    {
        get => _detailAlone;
        set
        {
            _detailAlone = value;
            Show();
        }
    }

    /// <summary>One at a time: what's chosen across the whole width, the way back focused. Nothing while there's room for both.</summary>
    public void ShowDetail()
    {
        if (!Panes.OneAtATime || _detailAlone || !HasChoice()) return;
        DetailAlone = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (IsLoaded && _back.Visibility == Visibility.Visible) _back.Focus(FocusState.Programmatic);
        });
    }

    /// <summary>One at a time: back to the list, its chosen row focused.</summary>
    public void ShowList()
    {
        if (!_detailAlone) return;
        if (Panes.OneAtATime) Returning?.Invoke();
        DetailAlone = false;
        DispatcherQueue.TryEnqueue(() => FocusList?.Invoke());
    }

    /// <summary>Esc, Alt+Left and the mouse's Back, anywhere on <paramref name="page"/>, while the detail is shown alone.</summary>
    public void InstallKeys(UIElement page)
    {
        page.KeyDown += (_, e) =>
        {
            if (e.Handled || !Panes.OneAtATime || !_detailAlone) return;
            if (e.Key is not (VirtualKey.Escape or VirtualKey.GoBack) || TakesEscape?.Invoke() == true) return;
            ShowList();
            e.Handled = true;
        };
        var back = new KeyboardAccelerator { Key = VirtualKey.Left, Modifiers = VirtualKeyModifiers.Menu };
        back.Invoked += (_, e) =>
        {
            if (!Panes.OneAtATime || !_detailAlone) return;
            ShowList();
            e.Handled = true;
        };
        page.KeyboardAccelerators.Add(back);
        // Handled or not: a field takes the press before the page sees it.
        page.AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            if (!Panes.OneAtATime || !_detailAlone || !e.GetCurrentPoint(page).Properties.IsXButton1Pressed) return;
            ShowList();
            e.Handled = true;
        }), true);
    }

    /// <summary>Lays the panes out for <paramref name="width"/>: the list at its width beside the detail, or one of them across it.</summary>
    private void Apply(double width)
    {
        var panes = ListDetailLayout.For(width, XamlRoot is { } root && root.Size.Width > WideWindow, _widths);
        Panes = panes;
        Show();
    }

    /// <summary>Shows the panes as <see cref="Panes"/> and <see cref="DetailAlone"/> say.</summary>
    private void Show()
    {
        var alone = Panes.OneAtATime;
        var detailOnly = alone && _detailAlone;
        var listOnly = alone && !_detailAlone;
        // At the ordinary widths a list that's a share of the panes is the grid's own to work out (WO-197), as ListDetailLayout
        // does: a width set here, after the panes were laid out, laid a long dictation out twice at each step of a resize.
        var shares = _widths.Share > 0 && !alone && !Panes.Compact && Panes.List <= _widths.Widest;
        var listColumn = shares ? new GridLength(_widths.Share, GridUnitType.Star)
            : !alone ? new GridLength(Panes.List) : detailOnly ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        var detailColumn = listOnly ? new GridLength(0) : new GridLength(shares ? 1 - _widths.Share : 1, GridUnitType.Star);
        var least = shares ? _widths.Narrowest : 0;
        var most = shares ? _widths.Widest : double.PositiveInfinity;
        var (first, second) = (ColumnDefinitions[0], ColumnDefinitions[1]);
        if (first.MinWidth != least) first.MinWidth = least;
        if (first.MaxWidth != most) first.MaxWidth = most;
        if (!first.Width.Equals(listColumn)) first.Width = listColumn;
        if (!second.Width.Equals(detailColumn)) second.Width = detailColumn;
        var spacing = alone ? 0 : ListDetailLayout.Gap;
        if (ColumnSpacing != spacing) ColumnSpacing = spacing;
        if (_plane)
        {
            // The list on the page's margin; alone, the plane fills the page.
            var padding = new Thickness(detailOnly ? 0 : Sheet.Padding, 0, 0, 0);
            if (Padding != padding) Padding = padding;
            // With the gap before it, the last column is the page's margin.
            var margin = new GridLength(Sheet.Padding - spacing);
            if (!ColumnDefinitions[2].Width.Equals(margin)) ColumnDefinitions[2].Width = margin;
        }
        _list.Visibility = detailOnly ? Visibility.Collapsed : Visibility.Visible;
        _detail.Visibility = listOnly ? Visibility.Collapsed : Visibility.Visible;
        _back.Visibility = detailOnly ? Visibility.Visible : Visibility.Collapsed;
        // Alone, the detail has no list beside it to be parted from.
        _detail.BorderThickness = new Thickness(alone ? 0 : 1, 0, 0, 0);
    }
}
