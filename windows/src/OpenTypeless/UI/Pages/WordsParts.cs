// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Shapes;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The stage of Words (4.0, WO-218): how words of the list are heard and what's written for them (<see cref="WordSample"/>), each
/// word over a crimson line. As macOS' <c>WordsStage</c>.
/// </summary>
internal sealed class WordsStage : UserControl
{
    private readonly TextBlock _said = Stage.Said("");
    private readonly MarkedText _got = new();
    private string? _shown;

    public WordsStage()
    {
        IsTabStop = false;
        Content = new Stage(_said, _got) { SaidTitle = L("听到", "Heard"), GotTitle = L("写成", "Written") };
    }

    /// <summary>Shows <paramref name="sample"/>; the one that's there stays as it is.</summary>
    public void Show(WordSample sample)
    {
        var key = sample.Said + "\n" + string.Concat(sample.Got.Select(run => run.Text));
        if (key == _shown) return;
        _shown = key;
        _said.Text = sample.Said;
        _got.Show(sample.Got);
    }
}

/// <summary>What's written on a stage (<see cref="Stage.Text"/>) with its words marked: each over a crimson line.</summary>
internal sealed class MarkedText : Panel
{
    /// <summary>The line's height, how far under the words' baseline it is, and how strong.</summary>
    private const double Thickness = 2;
    private const double UnderBaseline = 5;
    private const double Strength = 0.55;

    private readonly TextBlock _text = Stage.Text("");
    private readonly List<(Run Run, Rectangle Line)> _marks = [];

    public MarkedText()
    {
        Children.Add(_text);
        // Where the words are is known once the text is in the page.
        Loaded += (_, _) => InvalidateArrange();
    }

    public void Show(IReadOnlyList<WordSample.Run> runs)
    {
        foreach (var (_, line) in _marks) Children.Remove(line);
        _marks.Clear();
        _text.Inlines.Clear();
        foreach (var piece in runs)
        {
            // A marked word stays on one line: its spaces and hyphens don't break.
            var run = new Run { Text = piece.IsWord ? piece.Text.Replace(' ', '\u00A0').Replace('-', '\u2011') : piece.Text };
            _text.Inlines.Add(run);
            if (!piece.IsWord) continue;
            var line = new Rectangle { Fill = Brand.CaretBrush, Opacity = Strength, RadiusX = 1, RadiusY = 1, IsHitTestVisible = false };
            AutomationProperties.SetAccessibilityView(line, AccessibilityView.Raw);
            _marks.Add((run, line));
            Children.Add(line);
        }
        InvalidateMeasure();
    }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        _text.Measure(availableSize);
        foreach (var (_, line) in _marks) line.Measure(availableSize);
        return _text.DesiredSize;
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        _text.Arrange(new Windows.Foundation.Rect(default, finalSize));
        foreach (var (run, line) in _marks) line.Arrange(Under(run));
        return finalSize;
    }

    /// <summary>The line under <paramref name="run"/>; none where its place can't be told, or where it runs over two lines after all.</summary>
    private Windows.Foundation.Rect Under(Run run)
    {
        try
        {
            var start = run.ContentStart.GetCharacterRect(LogicalDirection.Forward);
            var end = run.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
            if (start.IsEmpty || end.IsEmpty || start.Height <= 0 || Math.Abs(start.Top - end.Top) > 1) return default;
            // The lines are all as tall as the first, whose baseline the block tells.
            var top = Math.Floor(start.Top / _text.LineHeight + 0.01) * _text.LineHeight;
            return new Windows.Foundation.Rect(start.Left, Math.Round(top + _text.BaselineOffset + UnderBaseline), Math.Max(0, end.Right - start.Left), Thickness);
        }
        catch (Exception e)
        {
            AppLog.Debug("words", $"no mark: {e.Message}");
            return default;
        }
    }
}

/// <summary>
/// The vocabulary's first line (4.0): the field that adds and finds, and at its end which words show. The second goes under the
/// first where the field wouldn't have <paramref name="least"/> left for its prompt.
/// </summary>
internal sealed class FindLine(double least) : Panel
{
    private const double Gap = Space.M;
    private bool _beside;

    private static bool Shows(UIElement element) => element.Visibility == Visibility.Visible && element.DesiredSize.Width > 0;

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : Sheet.SingleColumnMax;
        var (field, end) = (Children[0], Children[1]);
        end.Measure(new Windows.Foundation.Size(width, double.PositiveInfinity));
        var shows = Shows(end);
        _beside = !shows || width - Gap - end.DesiredSize.Width >= least;
        field.Measure(new Windows.Foundation.Size(shows && _beside ? width - Gap - end.DesiredSize.Width : width, double.PositiveInfinity));
        var height = !shows ? field.DesiredSize.Height
            : _beside ? Math.Max(field.DesiredSize.Height, end.DesiredSize.Height)
            : field.DesiredSize.Height + Space.S + end.DesiredSize.Height;
        return new Windows.Foundation.Size(width, height);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        var (field, end) = (Children[0], Children[1]);
        var (width, height) = (finalSize.Width, finalSize.Height);
        if (!Shows(end))
        {
            field.Arrange(new Windows.Foundation.Rect(0, 0, width, height));
            end.Arrange(default);
            return finalSize;
        }
        var side = end.DesiredSize;
        if (_beside)
        {
            var tall = field.DesiredSize.Height;
            field.Arrange(new Windows.Foundation.Rect(0, (height - tall) / 2, Math.Max(0, width - Gap - side.Width), tall));
            end.Arrange(new Windows.Foundation.Rect(width - side.Width, (height - side.Height) / 2, side.Width, side.Height));
        }
        else
        {
            field.Arrange(new Windows.Foundation.Rect(0, 0, width, field.DesiredSize.Height));
            end.Arrange(new Windows.Foundation.Rect(0, height - side.Height, side.Width, side.Height));
        }
        return finalSize;
    }
}

/// <summary>
/// Two short rows on one line, each as wide as it needs, the second at the line's end (4.0: the vocabulary's two ways to learn a
/// spelling); one under the other with a hairline between them where they don't both fit.
/// </summary>
internal sealed class PairLine : Panel
{
    private readonly CardRow _first, _second;
    private readonly Rectangle _line = new() { Height = 1, Fill = Sheet.HairlineBrush, IsHitTestVisible = false };
    private bool _beside;

    public PairLine(CardRow first, CardRow second)
    {
        (_first, _second) = (first, second);
        Children.Add(first);
        Children.Add(_line);
        Children.Add(second);
    }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : Sheet.SingleColumnMax;
        var free = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
        _first.Measure(free);
        _second.Measure(free);
        // A pixel each for rounding, so a title that fits isn't wrapped.
        var (first, second) = (Math.Ceiling(_first.DesiredSize.Width) + 1, Math.Ceiling(_second.DesiredSize.Width) + 1);
        _beside = first + Space.XL + second <= width;
        _first.Measure(new Windows.Foundation.Size(_beside ? first : width, double.PositiveInfinity));
        _second.Measure(new Windows.Foundation.Size(_beside ? second : width, double.PositiveInfinity));
        _line.Measure(new Windows.Foundation.Size(width, 1));
        var (one, two) = (_first.DesiredSize.Height, _second.DesiredSize.Height);
        return new Windows.Foundation.Size(width, _beside ? Math.Max(one, two) : one + two);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        var width = finalSize.Width;
        if (_beside)
        {
            var second = Math.Ceiling(_second.DesiredSize.Width);
            _first.Arrange(new Windows.Foundation.Rect(0, 0, Math.Ceiling(_first.DesiredSize.Width), finalSize.Height));
            _second.Arrange(new Windows.Foundation.Rect(width - second, 0, second, finalSize.Height));
            _line.Arrange(default);
        }
        else
        {
            var under = _first.DesiredSize.Height;
            _first.Arrange(new Windows.Foundation.Rect(0, 0, width, under));
            _line.Arrange(new Windows.Foundation.Rect(0, under, width, 1));
            _second.Arrange(new Windows.Foundation.Rect(0, under, width, _second.DesiredSize.Height));
        }
        return finalSize;
    }
}

/// <summary>
/// A named part of a card (4.0: You has three), which settings search and links land on as they do on a section
/// (<see cref="PageBase.Land"/>): its name in the headline's weight, what's at the end of its line, and what's under it.
/// </summary>
internal sealed class CardPart : UserControl
{
    private readonly TitleLine _title;
    private readonly Grid _head;
    private LandingHighlight? _highlight;

    /// <param name="section">The name search and links know it by.</param>
    /// <param name="title">The name it shows, if another.</param>
    /// <param name="trailing">What's at the end of its line: its switch.</param>
    /// <param name="help">Its "?".</param>
    /// <param name="content">What's under the line.</param>
    public CardPart(string section, UIElement content, string? title = null, FrameworkElement? trailing = null, string? help = null)
    {
        IsTabStop = false;
        Section = section;
        _title = new TitleLine(Ui.Text(title ?? section, TextRole.Headline, Sheet.PrimaryBrush)) { Help = help, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetHeadingLevel(_title.Label, AutomationHeadingLevel.Level3);
        _head = new Grid
        {
            MinHeight = 40, // metric: the picture's 40
            ColumnSpacing = Sheet.ControlGap,
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            Children = { _title },
        };
        if (trailing != null)
        {
            trailing.VerticalAlignment = VerticalAlignment.Center;
            if (trailing is Control control) Sheet.Shape(control);
            if (trailing is ToggleSwitch toggle) CardRow.AlignSwitchEdge(toggle);
            Grid.SetColumn(trailing, 1);
            _head.Children.Add(trailing);
        }
        Content = new StackPanel { Padding = new Thickness(0, Space.XS, 0, Space.M), Children = { _head, content } };
    }

    public string Section { get; }

    public FrameworkElement Head => _head;

    public void Land(bool hold)
    {
        if (_highlight == null)
        {
            _highlight = new LandingHighlight(new Thickness(-Space.S, Space.XS, -Space.S, Space.XS), Card.Radius);
            Grid.SetColumnSpan(_highlight.Fill, 2);
            _head.Children.Insert(0, _highlight.Fill);
        }
        _highlight.Light(hold);
    }
}

/// <summary>
/// A short form (4.0: About me): each name before its field, all fields on one edge, or over it where the fields wouldn't have
/// <paramref name="least"/> left. Its children go name, field, name, field.
/// </summary>
internal sealed class FormRows(double least) : Panel
{
    private const double Gap = Space.M;
    private double _names;
    private bool _beside;

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : Sheet.SingleColumnMax;
        _names = 0;
        for (var i = 0; i < Children.Count; i += 2)
        {
            Children[i].Measure(new Windows.Foundation.Size(width, double.PositiveInfinity));
            _names = Math.Max(_names, Children[i].DesiredSize.Width);
        }
        _beside = width - _names - Gap >= least;
        var field = _beside ? width - _names - Gap : width;
        var height = 0.0;
        for (var i = 0; i + 1 < Children.Count; i += 2)
        {
            Children[i + 1].Measure(new Windows.Foundation.Size(field, double.PositiveInfinity));
            var (name, tall) = (Children[i].DesiredSize.Height, Children[i + 1].DesiredSize.Height);
            height += (i > 0 ? Space.S : 0) + (_beside ? Math.Max(Sheet.ControlHeight, tall) : name + Space.XS + tall);
        }
        return new Windows.Foundation.Size(width, height);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        var y = 0.0;
        for (var i = 0; i + 1 < Children.Count; i += 2)
        {
            if (i > 0) y += Space.S;
            var (name, tall) = (Children[i].DesiredSize.Height, Children[i + 1].DesiredSize.Height);
            if (_beside)
            {
                // The name on the field's first line.
                Children[i].Arrange(new Windows.Foundation.Rect(0, y + (Sheet.ControlHeight - name) / 2, _names, name));
                Children[i + 1].Arrange(new Windows.Foundation.Rect(_names + Gap, y, Math.Max(0, finalSize.Width - _names - Gap), tall));
                y += Math.Max(Sheet.ControlHeight, tall);
            }
            else
            {
                Children[i].Arrange(new Windows.Foundation.Rect(0, y, finalSize.Width, name));
                Children[i + 1].Arrange(new Windows.Foundation.Rect(0, y + name + Space.XS, finalSize.Width, tall));
                y += name + Space.XS + tall;
            }
        }
        return finalSize;
    }
}
