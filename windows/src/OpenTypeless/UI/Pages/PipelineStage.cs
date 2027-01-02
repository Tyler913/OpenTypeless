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
/// AI providers' stage (4.0, WO-218): the way your voice takes, on one line at every width. The voice's amber bars, the model that
/// writes it down, the one that cleans it up, and the crimson cursor, with a line between each two: what gives way in a narrow
/// window is the lines, then the end of a long name. Each model is a button that opens its picker. As macOS' <c>ModelFlow</c>.
/// </summary>
internal sealed class PipelineStage : UserControl
{
    private const double Tall = 26;

    public PipelineStage(ModelCard speech, ModelCard cleanUp)
    {
        IsTabStop = false;
        var voice = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 }; // spacing-exempt: the logo's gap at this size
        foreach (var height in new[] { Tall / 2, Tall, 17 }) voice.Children.Add(Bar(5, height, Brand.VoiceFillBrush));
        // The logo's text cursor: a stem with an arm across each of its ends.
        var (top, stem, bottom) = (Bar(12, 4, Brand.CaretBrush), Bar(4, Tall, Brand.CaretBrush), Bar(12, 4, Brand.CaretBrush));
        top.VerticalAlignment = VerticalAlignment.Top;
        bottom.VerticalAlignment = VerticalAlignment.Bottom;
        var caret = new Grid { Width = 12, Height = Tall, Children = { stem, top, bottom } };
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
                    new PipelinePath(End(voice, L("你的声音", "Your voice")), speech, cleanUp, End(caret, L("光标处", "At the cursor")))
                    {
                        Margin = new Thickness(Sheet.PanelInset),
                    },
                },
            },
        };
    }

    private static Rectangle Bar(double width, double height, Brush fill)
    {
        var round = Math.Min(width, height) / 2;
        return new Rectangle
        {
            Width = width, Height = height, RadiusX = round, RadiusY = round, Fill = fill,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
    }

    /// <summary>An end of the way: a mark that says by itself what it is, its name in the tooltip and for Narrator.</summary>
    private static ContentControl End(Panel mark, string name)
    {
        // So that all of it counts for the tooltip, not only the bars.
        mark.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        AutomationProperties.SetAccessibilityView(mark, AccessibilityView.Raw);
        var end = new ContentControl { Content = mark, IsTabStop = false };
        AutomationProperties.SetName(end, name);
        ToolTipService.SetToolTip(end, name);
        return end;
    }
}

/// <summary>
/// A step's model on <see cref="PipelineStage"/>: its mark, its short name, and the step with its provider under it, all of it the
/// button that opens the picker (<see cref="ModelChip"/>). Where there's no model to choose (on-device recognition) it's the same
/// face on the same fill, not a button. A landing on the step's Model lights it (<see cref="Land"/>).
/// </summary>
internal sealed class ModelCard : UserControl
{
    private readonly ModelFace _face = new(opens: true);
    private readonly ModelFace _still = new(opens: false);
    private readonly Border _plain;
    private readonly ModelChip _change;
    private readonly Grid _box;
    private LandingHighlight? _highlight;

    public ModelCard(ModelChip change)
    {
        IsTabStop = false;
        _change = change;
        change.Wear(_face);
        _plain = new Border { Background = Sheet.ControlFillBrush, CornerRadius = new CornerRadius(Sheet.ControlRadius), Child = _still };
        _box = new Grid { Children = { _plain, change } };
        Content = _box;
    }

    /// <param name="mark">The model's mark.</param>
    /// <param name="name">The model's short name.</param>
    /// <param name="step">The step.</param>
    /// <param name="provider">Who runs it, or that it's off; null: the step alone says it.</param>
    /// <param name="off">The step doesn't run: the mark stands back.</param>
    /// <param name="changes">Whether there's a model to change here (not with on-device recognition).</param>
    public void Show(FrameworkElement mark, string name, string step, string? provider = null, bool off = false, bool changes = true)
    {
        (changes ? _face : _still).Show(mark, name, step, provider, off);
        _plain.Visibility = changes ? Visibility.Collapsed : Visibility.Visible;
        _change.Visibility = changes ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Lights the card with the soft selection, as a landed row is.</summary>
    public void Land(bool hold)
    {
        if (_highlight == null)
        {
            // Round the card, which has a fill of its own.
            _highlight = new LandingHighlight(new Thickness(-Space.XS), new CornerRadius(Sheet.ControlRadius + Space.XS));
            _box.Children.Insert(0, _highlight.Fill);
        }
        _highlight.Light(hold);
    }
}

/// <summary>What a <see cref="ModelCard"/> shows: the mark, the name over the step, and a small "⌄" where a click opens the picker.</summary>
internal sealed class ModelFace : Grid
{
    /// <summary>As tall as macOS' card.</summary>
    public const double Tall = 56;
    private readonly Border _mark = new() { VerticalAlignment = VerticalAlignment.Center };
    // The whole name is the tooltip's.
    private readonly TextBlock _name = TrimAudit.Expected(Ui.Text("", TextRole.RowTitle, Sheet.PrimaryBrush));
    private readonly TextBlock _line = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
    private readonly Grid _texts;
    private string _step = "", _whole = "";

    public ModelFace(bool opens)
    {
        Height = Tall;
        Padding = new Thickness(Space.M, 0, Space.M, 0);
        ColumnSpacing = Space.S;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _name.MaxLines = 1;
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        _line.MaxLines = 1;
        _line.TextTrimming = TextTrimming.CharacterEllipsis;
        AutomationProperties.SetAccessibilityView(_mark, AccessibilityView.Raw);
        // A grid, so that the width to fit is the column's and not the texts' own.
        _texts = new Grid
        {
            VerticalAlignment = VerticalAlignment.Center,
            RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } },
            Children = { _name, _line },
        };
        SetRow(_line, 1);
        SetColumn(_texts, 1);
        _texts.SizeChanged += (_, _) => Fit();
        Children.Add(_mark);
        Children.Add(_texts);
        if (!opens) return;
        var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Small, Sheet.SecondaryBrush);
        chevron.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        chevron.RenderTransform = new RotateTransform { Angle = 90 };
        chevron.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(chevron, 2);
        Children.Add(chevron);
    }

    public void Show(FrameworkElement mark, string name, string step, string? provider, bool off)
    {
        mark.Opacity = off ? 0.5 : 1;
        _mark.Child = mark;
        _name.Text = name;
        _name.Foreground = off ? Sheet.SecondaryBrush : Sheet.PrimaryBrush;
        _step = step;
        _whole = provider == null ? step : $"{step} · {provider}";
        Fit();
    }

    /// <summary>The step with its provider, or the step alone where there's no room for both.</summary>
    private void Fit()
    {
        var room = _texts.ActualWidth;
        _line.Text = room <= 0 || TextFit.Width(_line, _whole) <= room ? _whole : _step;
    }
}

/// <summary>The voice, the two models and the cursor on their way, and the lines between them.</summary>
internal sealed class PipelinePath : Panel
{
    /// <summary>The least a line is, and the room round each.</summary>
    private const double LeastLine = 16;
    private const double Gap = Space.S;
    private const double Thick = 2;
    private const double MostModel = 312;

    private readonly FrameworkElement _voice, _speech, _cleanUp, _caret;
    private readonly Rectangle[] _lines = [Line(), Line(), Line()];
    private double _model, _line;

    public PipelinePath(FrameworkElement voice, FrameworkElement speech, FrameworkElement cleanUp, FrameworkElement caret)
    {
        (_voice, _speech, _cleanUp, _caret) = (voice, speech, cleanUp, caret);
        foreach (var element in new UIElement[] { voice, _lines[0], speech, _lines[1], cleanUp, _lines[2], caret }) Children.Add(element);
        // The colours are the theme's: a gradient's stops don't follow it by themselves.
        Loaded += (_, _) => Paint();
        ActualThemeChanged += (_, _) => Paint();
    }

    private static Rectangle Line()
    {
        var line = new Rectangle { RadiusX = Thick / 2, RadiusY = Thick / 2, IsHitTestVisible = false };
        AutomationProperties.SetAccessibilityView(line, AccessibilityView.Raw);
        return line;
    }

    /// <summary>The way leaves the voice in its amber and comes to the cursor in its crimson.</summary>
    private void Paint()
    {
        if (Brand.HighContrast)
        {
            foreach (var line in _lines) line.Fill = Ui.Primary;
            return;
        }
        var theme = Brand.ThemeOf(this);
        var plain = Brand.Rgb(theme == ElementTheme.Dark ? Brand.Ink.Dark : Brand.Ink.Light, 0.16);
        Brush Across(Windows.UI.Color from, Windows.UI.Color to) => new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0.5),
            EndPoint = new Windows.Foundation.Point(1, 0.5),
            GradientStops = { new GradientStop { Color = from, Offset = 0 }, new GradientStop { Color = to, Offset = 1 } },
        };
        _lines[0].Fill = Across(Brand.Of(Brand.VoiceFill, theme), plain);
        _lines[1].Fill = new SolidColorBrush(plain);
        _lines[2].Fill = Across(plain, Brand.Of(Brand.Caret, theme));
    }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : HomePage.NarrowWidth;
        var free = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
        _voice.Measure(free);
        _caret.Measure(free);
        // What's left beside the two ends and the gaps round the three lines.
        var room = width - _voice.DesiredSize.Width - _caret.DesiredSize.Width - 6 * Gap;
        _model = Math.Max(0, Math.Min(MostModel, Math.Floor((room - 3 * LeastLine) / 2)));
        _line = Math.Max(0, (room - 2 * _model) / 3);
        var model = new Windows.Foundation.Size(_model, double.PositiveInfinity);
        _speech.Measure(model);
        _cleanUp.Measure(model);
        foreach (var line in _lines) line.Measure(free);
        return new Windows.Foundation.Size(width, Children.Max(child => child.DesiredSize.Height));
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        double x = 0;
        void Put(FrameworkElement element, double width, double height)
        {
            element.Arrange(new Windows.Foundation.Rect(Math.Round(x), Math.Round((finalSize.Height - height) / 2), width, height));
            x += width + Gap;
        }
        Put(_voice, _voice.DesiredSize.Width, _voice.DesiredSize.Height);
        Put(_lines[0], _line, Thick);
        Put(_speech, _model, _speech.DesiredSize.Height);
        Put(_lines[1], _line, Thick);
        Put(_cleanUp, _model, _cleanUp.DesiredSize.Height);
        Put(_lines[2], _line, Thick);
        Put(_caret, _caret.DesiredSize.Width, _caret.DesiredSize.Height);
        return finalSize;
    }
}
