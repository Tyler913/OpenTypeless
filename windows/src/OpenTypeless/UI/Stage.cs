// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>What the stage shows on its written side.</summary>
internal enum StageState
{
    /// <summary>Something that stands there by itself: a mode's sample, the newest dictation. No result's line, no actions.</summary>
    Sample,
    /// <summary>A trial is under way: what stood there stays, dimmed, and the hint gives its place to a spinner.</summary>
    Running,
    /// <summary>What came back, with its line ("gemini-3.1-flash-lite · 1.2 s · $0.0004") and what can be done with it.</summary>
    Result,
    /// <summary>Nothing came back: why (<see cref="Stage.Problem"/>), in what's written's place.</summary>
    Error,
}

/// <summary>
/// The app's one picture of what it does (4.0, WO-218a), the first thing on a page: what you say on the left and warm, what
/// you get on the right and clear. The voice's amber bars stand over what's said and the crimson caret over what's written, the
/// app's own marks in what they mean everywhere, and nothing else on the page is amber or crimson. The foot has the button and
/// the hint under what's said, the result's line and its actions under what's written. In a card narrower than
/// <see cref="StageLayout.SideBySideFrom"/> what's said stands over what's written, each with its own foot. It's a card of its
/// own: don't put it among a <see cref="CardSection"/>'s rows, but over them (<see cref="CardSection.Lead"/>) or by itself. As
/// macOS' <c>Stage</c>.
/// </summary>
/// <example>
/// A sample:
/// <code>
/// var stage = new Stage(Stage.Said(sample.Said), Stage.Text(sample.Got));
/// </code>
/// Try it, whose said side is a field:
/// <code>
/// _field = Stage.Field(sample.Said, L("在这里试试", "Try it here"));
/// _got = Stage.Text(sample.Got);
/// _stage = new Stage(_field, Stage.Bounded(_got), button: Stage.InkButton(L("试一下", "Try it"), Run), actions: [use, copy])
/// {
///     Hint = L("改几个字再试", "Change a few words"),
/// };
/// _stage.State = StageState.Running;                                    // the button pressed
/// _got.Text = answer.Text;                                              // and what came back
/// _stage.Line = "gemini-3.1-flash-lite · 1.2 s · $0.0004";
/// _stage.Note = fault;                                                  // "Check: 45 is missing", or null
/// _stage.State = StageState.Result;
/// </code>
/// </example>
internal class Stage : UserControl
{
    private readonly TextBlock _saidLabel = Ui.Text(SaidLabel, TextRole.Detail, Sheet.SecondaryBrush);
    private readonly TextBlock _gotLabel = Ui.Text(GotLabel, TextRole.Detail, Sheet.SecondaryBrush);
    private readonly TextBlock _hint = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
    private readonly ProgressRing _ring = new()
    {
        IsActive = false, Width = Space.L, Height = Space.L, MinWidth = 0, MinHeight = 0,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly TextBlock _line = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
    private readonly TextBlock _problem = Ui.Text("", TextRole.Body, Sheet.PrimaryBrush, wrap: true);
    private readonly TextBlock _note = Ui.Text("", TextRole.Body, Sheet.PrimaryBrush, wrap: true);
    /// <summary>The question before this one and its answer (<see cref="Earlier"/>), collapsed while there's none.</summary>
    private readonly TextBlock _earlierSaid = Said("");
    private readonly TextBlock _earlierGot = Text("");
    private readonly FrameworkElement _got;
    private readonly Grid _problemRow;
    private readonly Grid _noteRow;
    private readonly Grid _hintHolder;
    private FrameworkElement? _instead;
    private readonly FootPanel _gotFoot;
    private StageState _state = StageState.Sample;

    public static string SaidLabel => L("你说的", "What you say");
    public static string GotLabel => L("你得到的", "What you get");
    /// <summary>Edit selection's said side, which starts with the text selected.</summary>
    public static string SelectedLabel => L("选中的文字和你说的", "What you select and say");

    /// <summary>
    /// A stage of <paramref name="said"/> and <paramref name="got"/>.
    /// <paramref name="said"/> null: what's written alone, the whole width of the card (a dictation that went in as it was said).
    /// </summary>
    public Stage(FrameworkElement? said, FrameworkElement got, Button? button = null,
                 IReadOnlyList<FrameworkElement>? actions = null)
    {
        IsTabStop = false;
        _got = got;
        _earlierSaid.Visibility = _earlierGot.Visibility = Visibility.Collapsed;
        _hintHolder = new Grid { Children = { _hint, _ring } };
        _problem.IsTextSelectionEnabled = _note.IsTextSelectionEnabled = true;
        _problemRow = Noted(_problem);
        _noteRow = Noted(_note);
        var written = new StackPanel { Spacing = Space.M, Children = { got, _noteRow, _problemRow } };
        FrameworkElement? done = null;
        if (actions is { Count: > 0 })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.L };
            foreach (var action in actions) row.Children.Add(action);
            done = row;
        }
        _gotFoot = new FootPanel(_line, done, Space.L, spreads: true);
        const double heading = 20;
        var sides = new StageSides(
            Heading(_saidLabel, heading, true, Bar(3, 7, Brand.VoiceFillBrush), Bar(3, 14, Brand.VoiceFillBrush), Bar(3, 10, Brand.VoiceFillBrush)),
            _earlierSaid,
            said ?? new Border { Visibility = Visibility.Collapsed },
            new FootPanel(button, _hintHolder, Space.M, spreads: false),
            Heading(_gotLabel, heading, false, Bar(2, 16, Brand.CaretBrush)),
            _earlierGot,
            written,
            _gotFoot);
        if (said is null) sides.SaidIsShown = false;
        // Windows keeps a hairline round it, as round every panel (App.xaml).
        sides.Margin = new Thickness(Sheet.PanelInset, Sheet.PanelInset, Sheet.PanelInset, Space.L);
        Content = new Border
        {
            Background = Sheet.PanelBrush,
            BorderBrush = Sheet.PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Sheet.PanelRadius),
            Child = new Grid { Children = { StageWash.Make(Sheet.PanelRadius - 1), sides } },
        };
        Apply();
    }

    /// <summary>The name over what's said: <see cref="SaidLabel"/>, or <see cref="SelectedLabel"/>.</summary>
    public string SaidTitle { set => _saidLabel.Text = value; }

    /// <summary>The name over what's written: <see cref="GotLabel"/>, "Answer" (Ask), or "Written" (Words).</summary>
    public string GotTitle { set => _gotLabel.Text = value; }

    /// <summary>
    /// What was asked before what stands on the stage, and its answer (Ask's page): a line of its own over the two sides' words, so
    /// each answer starts where its question does. Null: none.
    /// </summary>
    public (string Said, string Got)? Earlier
    {
        set
        {
            _earlierSaid.Text = value?.Said ?? "";
            _earlierGot.Text = value?.Got ?? "";
            _earlierSaid.Visibility = _earlierGot.Visibility = Shown(value is not null);
        }
    }

    /// <summary>Something to press where the hint stands, instead of it ("Groq has no API key yet ›"). Null: the hint.</summary>
    public FrameworkElement? InsteadOfHint
    {
        set
        {
            if (ReferenceEquals(_instead, value)) return;
            if (_instead is { } before) _hintHolder.Children.Remove(before);
            _instead = value;
            if (value is not null) _hintHolder.Children.Add(value);
            Apply();
        }
    }

    /// <summary>A line beside the button: what to do with this. Null: none.</summary>
    public string? Hint
    {
        set
        {
            _hint.Text = value ?? "";
            Apply();
        }
    }

    /// <summary>The result's line: what answered, how long it took, what it cost. Shown with a result, and dimmed while one runs.</summary>
    public string? Line
    {
        set
        {
            _line.Text = value ?? "";
            Apply();
        }
    }

    /// <summary>What may be wrong with the result, under it with the warning triangle ("Check: 45 is missing"). Null: nothing.</summary>
    public string? Note
    {
        set
        {
            _note.Text = value ?? "";
            Apply();
        }
    }

    /// <summary>Why nothing came back, shown in <see cref="StageState.Error"/>.</summary>
    public string? Problem
    {
        set
        {
            _problem.Text = value ?? "";
            Apply();
        }
    }

    public StageState State
    {
        get => _state;
        set
        {
            if (_state == value) return;
            _state = value;
            Apply();
        }
    }

    private void Apply()
    {
        var running = _state == StageState.Running;
        var line = _line.Text.Length > 0;
        _got.Visibility = Shown(_state != StageState.Error);
        _got.Opacity = running ? 0.5 : 1;
        _problemRow.Visibility = Shown(_state == StageState.Error);
        _noteRow.Visibility = Shown(_state == StageState.Result && _note.Text.Length > 0);
        // The hint keeps its place under the spinner, so nothing beside it moves.
        _hintHolder.Visibility = Shown(_hint.Text.Length > 0 || _instead is not null || running);
        _hint.Opacity = running ? 0 : 1;
        _hint.Visibility = Shown(_instead is null);
        if (_instead is { } instead) instead.Visibility = Shown(!running);
        _ring.IsActive = running;
        _ring.Visibility = Shown(running);
        _line.Visibility = Shown(line);
        _gotFoot.Visibility = Shown(_state == StageState.Result || (running && line));
        _gotFoot.Opacity = running ? 0.5 : 1;
        _gotFoot.IsHitTestVisible = !running;
    }

    private static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>A side's mark and name; what's said has a hairline after it (<paramref name="ruled"/>) that runs on to the caret beside it, and none where the sides stand one over the other.</summary>
    private static Grid Heading(TextBlock label, double height, bool ruled, params Rectangle[] bars)
    {
        var mark = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        foreach (var bar in bars) mark.Children.Add(bar);
        label.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(label, 1);
        var heading = new Grid
        {
            MinHeight = height, ColumnSpacing = Space.S,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
            Children = { mark, label },
        };
        if (!ruled) return heading;
        var rule = new Rectangle
        {
            Height = 1, Fill = Sheet.HairlineBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Space.XS, 0, 0, 0),
        };
        Grid.SetColumn(rule, 2);
        heading.Children.Add(rule);
        return heading;
    }

    /// <summary>One stroke of the logo: a voice's bar, or the caret.</summary>
    private static Rectangle Bar(double width, double height, Brush fill) => new()
    {
        Width = width, Height = height, RadiusX = width / 2, RadiusY = width / 2, Fill = fill, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Something to look at: the warning's triangle and the words in full ink.</summary>
    private static Grid Noted(TextBlock text)
    {
        var mark = Ui.Icon(Glyphs.Warning, IconSize.Regular, Brand.WarningBrush);
        mark.VerticalAlignment = VerticalAlignment.Top;
        mark.Margin = new Thickness(0, Space.XS, 0, 0);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(mark, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        Grid.SetColumn(text, 1);
        return new Grid
        {
            ColumnSpacing = Space.S, Visibility = Visibility.Collapsed,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
            Children = { mark, text },
        };
    }

    // MARK: What stands on it

    /// <summary>What's said, as it stands on the stage: quiet, in the reading size. macOS: <c>StageSaid</c>.</summary>
    public static TextBlock Said(string text)
    {
        var said = Ui.Text(text, TextRole.Reading, Sheet.SecondaryBrush, wrap: true);
        said.IsTextSelectionEnabled = true;
        return said;
    }

    /// <summary>
    /// What came out, the largest running text in the app: selectable. Made before something changed (stale), give it
    /// <see cref="Sheet.SecondaryBrush"/> and say so in <see cref="Line"/>. A text that may be long goes in
    /// <see cref="Bounded"/>. macOS: <c>StageText</c>.
    /// </summary>
    public static TextBlock Text(string text)
    {
        var got = Ui.Text(text, TextRole.Stage, Sheet.PrimaryBrush, wrap: true);
        got.IsTextSelectionEnabled = true;
        return got;
    }

    /// <summary><paramref name="text"/>, up to twelve lines tall, then it scrolls.</summary>
    public static ScrollViewer Bounded(TextBlock text) => new()
    {
        Content = text,
        MaxHeight = 12 * 29,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        IsTabStop = false,
    };

    /// <summary>
    /// What's said, to change in place (Try it): the same text in the same place as <see cref="Said"/>, with a fill round it only
    /// while it's pointed at or typed in. Two lines tall to eight, then it scrolls. <paramref name="name"/>: what Narrator says
    /// for it. macOS: <c>StageField</c>.
    /// </summary>
    public static TextBox Field(string text, string name)
    {
        const double line = 20;
        var field = new TextBox
        {
            // AcceptsReturn and TextWrapping before Text (WO-131): a TextBox that is single-line when its Text is set keeps
            // only the first line.
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Text = text,
            FontSize = Ui.SizeOf(TextRole.Reading),
            Foreground = Sheet.SecondaryBrush,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(Space.S),
            // Its text on the side's edges, the fill round it past them.
            Margin = new Thickness(-Space.S),
            MinHeight = 2 * line + 2 * Space.S,
            MaxHeight = 8 * line + 2 * Space.S,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(field, ScrollBarVisibility.Auto);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(field, name);
        Bare(field, Sheet.Secondary);
        return field;
    }

    /// <summary>
    /// A field that looks like the text in it, <paramref name="ink"/> its colour: a fill only while it's pointed at or typed in (what's
    /// said on the stage, a mode's name and instruction), and with <paramref name="large"/> only while it's pointed at, as a fill
    /// that size reads as a grey slab and the caret says enough. High contrast keeps the system's own edge and colours.
    /// </summary>
    internal static void Bare(TextBox field, (uint Light, uint Dark) ink, bool large = false)
    {
        if (Brand.HighContrast)
        {
            field.ClearValue(Control.BorderThicknessProperty);
            field.ClearValue(Control.ForegroundProperty);
            return;
        }
        foreach (var (key, theme) in new[] { ("Light", ElementTheme.Light), ("Dark", ElementTheme.Dark) })
        {
            var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            var touched = new SolidColorBrush(Brand.Of(Brand.Ink, theme)) { Opacity = 0.05 };
            var text = new SolidColorBrush(Brand.Of(ink, theme));
            field.Resources.ThemeDictionaries[key] = new ResourceDictionary
            {
                ["TextControlBackground"] = clear,
                ["TextControlBackgroundPointerOver"] = touched,
                ["TextControlBackgroundFocused"] = large ? clear : touched,
                // The focused state sets an edge of its own, over the field's.
                ["TextControlBorderBrushFocused"] = clear,
                ["TextControlBorderThemeThicknessFocused"] = new Thickness(0),
                ["TextControlForeground"] = text,
                ["TextControlForegroundPointerOver"] = text,
                ["TextControlForegroundFocused"] = text,
            };
        }
    }

    /// <summary>The stage's one button, "Try it": ink, the height and corners of a sheet's buttons. macOS: <c>StageButtonStyle</c>.</summary>
    public static Button InkButton(string text, Action click)
    {
        var button = new Button
        {
            Content = text,
            // The app's accent is ink (App.xaml).
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            MinHeight = Sheet.ControlHeight,
            Height = Sheet.ControlHeight,
            FontSize = Ui.SizeOf(TextRole.RowTitle),
            Padding = new Thickness(Space.L, 0, Space.L, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.Click += (_, _) => click();
        return button;
    }
}

/// <summary>
/// Where the amber wash used to be (4.1: a warm gradient on every hero card made the app look generated). An empty, clear
/// layer, so the places that stacked the wash under their content need no change. As macOS' <c>StageWash</c>.
/// </summary>
internal static class StageWash
{
    public static Border Make(double corner) =>
        new() { IsHitTestVisible = false, CornerRadius = new CornerRadius(Math.Max(0, corner)) };
}

/// <summary>
/// The stage's two sides beside each other, or one over the other where the card is narrow (<see cref="StageLayout"/>): the
/// heading, what came before, the words and the foot of what's said, then of what's written. One with nothing in it takes no room.
/// Beside each other the feet stand on one line under the taller side; one over the other each stands under its own words.
/// </summary>
internal sealed class StageSides : Panel
{
    /// <summary>A side's parts: the heading, what came before, the words, the foot.</summary>
    private const int Rows = 4;
    /// <summary>How much higher the first baseline of <see cref="TextRole.Reading"/> is in its line than <see cref="TextRole.Stage"/>'s.</summary>
    private const double FirstLineDrop = 5;
    private readonly Windows.Foundation.Rect[] _places = new Windows.Foundation.Rect[2 * Rows];
    private bool _saidIsShown = true;

    /// <summary>False: what's written alone, across the whole width.</summary>
    public bool SaidIsShown
    {
        set
        {
            _saidIsShown = value;
            for (var i = 0; i < Rows; i++) Children[i].Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public StageSides(params FrameworkElement[] parts)
    {
        foreach (var part in parts) Children.Add(part);
    }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : StageLayout.SideBySideFrom - 2 * StageLayout.Inset;
        var split = StageLayout.For(width);
        return new Windows.Foundation.Size(width, _saidIsShown && split.SideBySide ? Beside(split) : Stacked(width));
    }

    private double Tall(int index, double width)
    {
        var child = Children[index];
        child.Measure(new Windows.Foundation.Size(Math.Max(0, width), double.PositiveInfinity));
        return child.Visibility == Visibility.Visible ? child.DesiredSize.Height : 0;
    }

    private double Beside(StageLayout.Sides split)
    {
        // The rule after "What you say" runs on to just before the caret.
        double Width(int index) => index == 0 ? split.Said + StageLayout.Gap - Space.S : index < Rows ? split.Said : split.Got;
        var heights = new double[2 * Rows];
        for (var i = 0; i < heights.Length; i++) heights[i] = Tall(i, Width(i));
        // What's said is set smaller than what's written: a little lower, so their first lines stand on one baseline.
        double Drop(int index) => index is 1 or 2 && heights[index] > 0 ? FirstLineDrop : 0;
        // A row's two parts start on one line, and the next row under the taller of them.
        double Row(int row) => Math.Max(heights[row] + Drop(row), heights[row + Rows]);
        var before = Row(0) + Space.S;
        var words = before + (Row(1) > 0 ? Row(1) + Space.L : 0);
        var foot = words + Row(2) + 20;
        double[] tops = [0, before, words, foot];
        for (var i = 0; i < heights.Length; i++) _places[i] = new(i < Rows ? 0 : split.Said + StageLayout.Gap, tops[i % Rows] + Drop(i), Width(i), heights[i]);
        return Row(3) > 0 ? foot + Row(3) : foot - 20;
    }

    private double Stacked(double width)
    {
        const double side = 20;
        var y = 0.0;
        for (var i = 0; i < _places.Length; i++)
        {
            var across = width;
            if (i == 0)
            {
                // What's said has no caret beside it here: its heading is as wide as its words, which leaves its line no room.
                Children[i].Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                across = Math.Min(width, Math.Ceiling(Children[i].DesiredSize.Width));
            }
            var tall = Tall(i, across);
            if (tall > 0)
            {
                // Over each part: a heading's room from the side before it, the words' from their heading or what came before
                // them, a foot's from its words.
                y += (i % Rows) switch
                {
                    0 => y == 0 ? 0 : side,
                    1 => Space.S,
                    2 => _places[i - 1].Height > 0 ? Space.M : Space.S,
                    _ => Space.M,
                };
            }
            _places[i] = new(0, y, across, tall);
            y += tall;
        }
        return y;
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        for (var i = 0; i < Children.Count; i++) Children[i].Arrange(_places[i]);
        return finalSize;
    }
}

/// <summary>
/// A side's foot: <paramref name="first"/> and <paramref name="second"/> beside each other, <paramref name="gap"/> apart, or the
/// second under the first where there's no room for both on one line. <paramref name="spreads"/>: the second at the far end.
/// </summary>
internal sealed class FootPanel : Panel
{
    private readonly FrameworkElement? _first;
    private readonly FrameworkElement? _second;
    private readonly double _gap;
    private readonly bool _spreads;
    private bool _beside = true;

    public FootPanel(FrameworkElement? first, FrameworkElement? second, double gap, bool spreads)
    {
        _first = first;
        _second = second;
        _gap = gap;
        _spreads = spreads;
        if (first is not null) Children.Add(first);
        if (second is not null) Children.Add(second);
    }

    private static bool Shows(FrameworkElement? element) => element is { Visibility: Visibility.Visible };

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var whole = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
        _first?.Measure(whole);
        _second?.Measure(whole);
        var (first, second) = (Shows(_first), Shows(_second));
        if (!first && !second) return new Windows.Foundation.Size(0, 0);
        // Half a pixel's slack: a text measured whole is set on one line in the width it asked for.
        var wide = (first ? _first!.DesiredSize.Width : 0) + (second ? _second!.DesiredSize.Width : 0) + (first && second ? _gap : 0);
        _beside = wide <= availableSize.Width + 0.5;
        if (!_beside)
        {
            var line = new Windows.Foundation.Size(availableSize.Width, double.PositiveInfinity);
            _first?.Measure(line);
            _second?.Measure(line);
        }
        var (a, b) = (first ? _first!.DesiredSize.Height : 0, second ? _second!.DesiredSize.Height : 0);
        var tall = _beside ? Math.Max(a, b) : a + b + (first && second ? Space.S : 0);
        return new Windows.Foundation.Size(_beside && !_spreads ? wide : Math.Max(0, availableSize.Width), Math.Max(Sheet.ControlHeight, tall));
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        var (first, second) = (Shows(_first), Shows(_second));
        var y = 0.0;
        var x = 0.0;
        if (first)
        {
            var size = _first!.DesiredSize;
            _first.Arrange(new(0, _beside ? (finalSize.Height - size.Height) / 2 : 0, Math.Min(size.Width, finalSize.Width), size.Height));
            x = size.Width + _gap;
            y = size.Height + Space.S;
        }
        if (second)
        {
            var size = _second!.DesiredSize;
            if (_beside && _spreads) x = Math.Max(x, finalSize.Width - size.Width);
            _second.Arrange(_beside ? new(x, (finalSize.Height - size.Height) / 2, size.Width, size.Height)
                                    : new(0, y, Math.Min(size.Width, finalSize.Width), size.Height));
        }
        return finalSize;
    }
}
