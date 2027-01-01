// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace OpenTypeless.UI;

/// <summary>
/// AI providers' stage (4.0, WO-218): the way your voice takes, on the stage's own wash. The voice's amber bars, the model that
/// writes it down, the one that cleans it up, and the crimson caret, with a line between each two. Beside each other where the
/// card is at least <see cref="PipelinePath.AcrossFrom"/> wide; in a narrower one the two models stand one over the other between the
/// voice and the caret. As macOS' <c>PipelineStage</c>.
/// </summary>
internal sealed class PipelineStage : UserControl
{
    public PipelineStage(ModelCard speech, ModelCard cleanUp)
    {
        IsTabStop = false;
        const double tall = 26;
        var voice = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, HorizontalAlignment = HorizontalAlignment.Center }; // spacing-exempt: the logo's gap at this size
        foreach (var height in new[] { tall / 2, tall, 17 }) voice.Children.Add(Bar(5, height, Brand.VoiceFillBrush));
        Content = new Border
        {
            Background = Sheet.PanelBrush,
            BorderBrush = Sheet.PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Sheet.PanelRadius),
            Child = new Grid
            {
                Children =
                {
                    StageWash.Make(Sheet.PanelRadius - 1),
                    new PipelinePath(End(voice, L("你的声音", "Your voice")), speech, cleanUp, End(Bar(4, tall, Brand.CaretBrush), L("光标处", "At the cursor")))
                    {
                        Margin = new Thickness(Space.XL, Sheet.PanelInset, Space.XL, Sheet.PanelInset),
                    },
                },
            },
        };
    }

    private static Rectangle Bar(double width, double height, Brush fill) => new()
    {
        Width = width, Height = height, RadiusX = width / 2, RadiusY = width / 2, Fill = fill,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>One end of the way: its mark, as tall as the other's, and its name under it.</summary>
    private static StackPanel End(FrameworkElement mark, string name)
    {
        AutomationProperties.SetAccessibilityView(mark, AccessibilityView.Raw);
        var label = Ui.Text(name, TextRole.Detail, Sheet.SecondaryBrush);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return new StackPanel { Spacing = Space.S, Children = { mark, label } };
    }
}

/// <summary>
/// A step's model on <see cref="PipelineStage"/>: its mark, its short name, the step and its provider under it, and Change at its
/// end. A landing on the step's Model lights it (<see cref="Land"/>).
/// </summary>
internal sealed class ModelCard : UserControl
{
    private const double Corner = Sheet.ControlRadius;
    private readonly Border _mark = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _name = Ui.Text("", TextRole.RowTitle, Sheet.PrimaryBrush);
    private readonly TextBlock _line = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
    private readonly ModelChip _change;
    private readonly Grid _box;
    private LandingHighlight? _highlight;

    public ModelCard(ModelChip change)
    {
        IsTabStop = false;
        _change = change;
        _name.MaxLines = 1;
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        AutomationProperties.SetAccessibilityView(_mark, AccessibilityView.Raw);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _name, _line } };
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(change, 2);
        var row = new Grid
        {
            ColumnSpacing = Space.M,
            MinHeight = 48,
            Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { _mark, texts, change },
        };
        _box = new Grid { Children = { row } };
        // No box of its own (4.10): the stage is one already, and the lines of the way say where a step begins.
        Content = _box;
    }

    /// <param name="mark">The model's mark.</param>
    /// <param name="name">The model's short name.</param>
    /// <param name="line">The step and its provider, or what the step does instead.</param>
    /// <param name="whole">The model's whole ID, for the name's tooltip.</param>
    /// <param name="off">The step doesn't run: the mark stands back.</param>
    /// <param name="changes">Whether there's a model to change here (not with on-device recognition).</param>
    public void Show(FrameworkElement mark, string name, string line, string? whole = null, bool off = false, bool changes = true)
    {
        mark.Opacity = off ? 0.5 : 1;
        _mark.Child = mark;
        _name.Text = name;
        _name.Foreground = off ? Sheet.SecondaryBrush : Sheet.PrimaryBrush;
        _line.Text = TypelessCore.ListLine.WrappingBetweenItems(line);
        ToolTipService.SetToolTip(_name, string.IsNullOrEmpty(whole) ? null : whole);
        _change.Visibility = changes ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Lights the card with the soft selection, as a landed row is.</summary>
    public void Land(bool hold)
    {
        if (_highlight == null)
        {
            _highlight = new LandingHighlight(new Thickness(0), new CornerRadius(Corner));
            _box.Children.Insert(0, _highlight.Fill);
        }
        _highlight.Light(hold);
    }
}

/// <summary>The voice, the two models and the caret on their way, and the lines between them.</summary>
internal sealed class PipelinePath : Panel
{
    /// <summary>The narrowest way with everything on one line; under it the models stand one over the other.</summary>
    public const double AcrossFrom = 760;
    /// <summary>The least room for a line between two of them, and how far it stops before each.</summary>
    private const double LineRoom = 32;
    private const double LineInset = Space.S;
    private const double Hairline = 1;
    private const double MostModel = 340;
    /// <summary>A model's mark, which the way goes through.</summary>
    private const double Mark = 28;

    private readonly FrameworkElement _voice, _speech, _cleanUp, _caret;
    private readonly Rectangle[] _lines = [Line(), Line(), Line()];
    private bool _across;
    private double _model;

    public PipelinePath(FrameworkElement voice, FrameworkElement speech, FrameworkElement cleanUp, FrameworkElement caret)
    {
        (_voice, _speech, _cleanUp, _caret) = (voice, speech, cleanUp, caret);
        foreach (var element in new UIElement[] { voice, _lines[0], speech, _lines[1], cleanUp, _lines[2], caret }) Children.Add(element);
    }

    private static Rectangle Line()
    {
        var line = new Rectangle { Fill = Sheet.HairlineBrush, IsHitTestVisible = false };
        AutomationProperties.SetAccessibilityView(line, AccessibilityView.Raw);
        return line;
    }

    /// <summary>The two ends' names are of any length: both take the wider's room, so the models stand in the middle.</summary>
    private double EndWidth => Math.Max(_voice.DesiredSize.Width, _caret.DesiredSize.Width);

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : AcrossFrom;
        var free = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
        _voice.Measure(free);
        _caret.Measure(free);
        _across = width >= AcrossFrom;
        _model = _across
            ? Math.Min(MostModel, Math.Floor((width - 2 * EndWidth - 3 * LineRoom) / 2))
            : Math.Max(0, width - 2 * EndWidth - 2 * LineRoom);
        var model = new Windows.Foundation.Size(_model, double.PositiveInfinity);
        _speech.Measure(model);
        _cleanUp.Measure(model);
        foreach (var line in _lines) line.Measure(free);
        var tall = Math.Max(_speech.DesiredSize.Height, _cleanUp.DesiredSize.Height);
        var ends = Math.Max(_voice.DesiredSize.Height, _caret.DesiredSize.Height);
        // 124 tall with the card's insets, as drawn.
        return new Windows.Foundation.Size(width, _across ? Math.Max(82, Math.Max(tall, ends)) : 2 * tall + Space.XL);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        var (width, height, end) = (finalSize.Width, finalSize.Height, EndWidth);
        var tall = Math.Max(_speech.DesiredSize.Height, _cleanUp.DesiredSize.Height);
        void End(FrameworkElement element, double left, double middle) =>
            element.Arrange(new Windows.Foundation.Rect(left, middle - element.DesiredSize.Height / 2, end, element.DesiredSize.Height));
        void Across(Rectangle line, double from, double to, double y) =>
            line.Arrange(new Windows.Foundation.Rect(from + LineInset, Math.Round(y), Math.Max(0, to - from - 2 * LineInset), Hairline));
        if (_across)
        {
            var room = (width - 2 * end - 2 * _model) / 3;
            var middle = height / 2;
            var first = Math.Round(end + room);
            var second = Math.Round(end + 2 * room + _model);
            End(_voice, 0, middle);
            End(_caret, width - end, middle);
            _speech.Arrange(new Windows.Foundation.Rect(first, Math.Round(middle - tall / 2), _model, tall));
            _cleanUp.Arrange(new Windows.Foundation.Rect(second, Math.Round(middle - tall / 2), _model, tall));
            Across(_lines[0], end, first, middle);
            Across(_lines[1], first + _model, second, middle);
            Across(_lines[2], second + _model, width - end, middle);
            return finalSize;
        }
        var left = Math.Round((width - _model) / 2);
        var under = tall + Space.XL;
        _speech.Arrange(new Windows.Foundation.Rect(left, 0, _model, tall));
        _cleanUp.Arrange(new Windows.Foundation.Rect(left, under, _model, tall));
        // The voice beside the first model, the caret beside the second: the way goes down between them.
        End(_voice, 0, tall / 2);
        End(_caret, width - end, under + tall / 2);
        Across(_lines[0], end, left, tall / 2);
        // From the first model's mark down to the second's.
        var (from, to) = (tall / 2 + Mark / 2 + Space.XS, under + tall / 2 - Mark / 2 - Space.XS);
        _lines[1].Arrange(new Windows.Foundation.Rect(Math.Round(left + Space.S + Mark / 2), from, Hairline, Math.Max(0, to - from)));
        Across(_lines[2], left + _model, width - end, under + tall / 2);
        return finalSize;
    }
}
