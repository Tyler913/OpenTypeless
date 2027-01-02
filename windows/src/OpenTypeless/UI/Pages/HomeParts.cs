using System.Globalization;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole, icons an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

/// <summary>
/// What a day of the weeks says under the pointer, in a bubble at it right away: a tooltip takes a second, and is easy
/// to miss on a square this small. It lies over the grid and takes no pointer.
/// </summary>
internal sealed class DayBubble : Canvas
{
    private const double Gap = 6;
    private Border? _bubble;
    private TextBlock? _text;

    public DayBubble() => IsHitTestVisible = false;

    /// <summary>At the middle <paramref name="x"/> of the day's mark, over its <paramref name="top"/> or <paramref name="below"/> its bottom.</summary>
    public void Show(string text, double x, double top, double bottom, bool below)
    {
        if (_bubble is null || _text is null)
        {
            _text = Ui.Text("", TextRole.Caption);
            _text.FontWeight = Microsoft.UI.Text.FontWeights.Medium;
            _bubble = new Border
            {
                Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
                CornerRadius = new CornerRadius(Radius.Overlay),
                BorderThickness = new Thickness(1),
                Child = _text,
            };
            Children.Add(_bubble);
        }
        _bubble.Background = Palette.Resource<Brush>("AcrylicInAppFillColorDefaultBrush", Palette.Theme("CardBackgroundFillColorDefaultBrush"));
        _bubble.BorderBrush = Palette.Resource<Brush>("SurfaceStrokeColorFlyoutBrush", Palette.Theme("CardStrokeColorDefaultBrush"));
        _text.Text = text;
        _bubble.Visibility = Visibility.Visible;
        _bubble.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = _bubble.DesiredSize;
        SetLeft(_bubble, Math.Clamp(x - size.Width / 2, 0, Math.Max(0, ActualWidth - size.Width)));
        SetTop(_bubble, below ? bottom + Gap : top - size.Height - Gap);
    }

    public void Hide()
    {
        if (_bubble != null) _bubble.Visibility = Visibility.Collapsed;
    }
}

/// <summary>
/// Home's modes: every one that can run, its icon, its name and its keys under it, open on the page in equal columns; a click
/// opens the mode's page. As many across as keep every name and key whole on its line; more modes than that stand in rows of
/// nearly the same length (six in two threes, seven in four and three), so none is out of sight. As macOS' <c>ModeStrip</c>.
/// </summary>
internal sealed class ModeStrip : UserControl
{
    /// <param name="Title">The mode's name, which a landing finds it by.</param>
    /// <param name="Keys">Its keys, "Off", or what it asks for.</param>
    /// <param name="Whole">All there is to say of it (the keys with the language they translate into): its tooltip.</param>
    /// <param name="IsOwn">The speaker's own: its name may be cut, the app's may not.</param>
    public sealed record Cell(string Title, string Glyph, string Keys, string Whole, Action Open, bool IsOff = false, bool IsOwn = false);

    /// <summary>The longest name of the speaker's own that widens the cells; a longer one is cut, its whole in the tooltip.</summary>
    private const double OwnNameMost = 128;
    private readonly Dictionary<string, Button> _buttons = [];

    public ModeStrip(IReadOnlyList<Cell> cells)
    {
        IsTabStop = false;
        var name = Ui.Text("", TextRole.Body);
        var keys = Ui.Text("", TextRole.Caption);
        double Needs(Cell cell)
        {
            var title = TextFit.Width(name, cell.Title);
            return Math.Max(cell.IsOwn ? Math.Min(OwnNameMost, title) : title, TextFit.Width(keys, cell.Keys));
        }
        // With a pixel or two for rounding.
        var widest = Math.Ceiling(cells.Select(Needs).DefaultIfEmpty(0).Max()) + 2;
        var strip = new StripPanel(Space.S + IconSize.Medium + Space.M + widest + Space.S)
        {
            // The cells' hover reaches past the page's edge, where the first icon stands.
            Margin = new Thickness(-Space.S, 0, -Space.S, 0),
        };
        foreach (var cell in cells)
        {
            var button = Make(cell);
            _buttons.TryAdd(cell.Title, button);
            strip.Add(button);
        }
        AutomationProperties.SetName(this, HomeModes.SectionTitle);
        AutomationProperties.SetLandmarkType(this, AutomationLandmarkType.Navigation);
        Content = strip;
    }

    /// <summary>The cell of the mode named <paramref name="title"/>, for a landing on it.</summary>
    public Button? Named(string title) => _buttons.GetValueOrDefault(title);

    private static Button Make(Cell cell)
    {
        var icon = Ui.Icon(cell.Glyph, IconSize.Medium, Ui.Secondary);
        icon.VerticalAlignment = VerticalAlignment.Center;
        // One that's off stands back; its state is in words under its name.
        var name = Ui.Text(cell.Title, TextRole.Body, cell.IsOff ? Ui.Secondary : Sheet.PrimaryBrush);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        if (cell.IsOwn) TrimAudit.Expected(name);
        var keys = Ui.Text(cell.Keys, TextRole.Caption, Ui.Secondary);
        keys.TextTrimming = TextTrimming.CharacterEllipsis;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, keys } };
        Grid.SetColumn(words, 1);
        var button = new Button
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new Grid
            {
                ColumnSpacing = Space.M,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                },
                Children = { icon, words },
            },
        };
        AutomationProperties.SetName(button, cell.Title);
        AutomationProperties.SetFullDescription(button, cell.IsOff ? cell.Keys : cell.Whole);
        ToolTipService.SetToolTip(button, cell.Whole);
        button.Click += (_, _) => cell.Open();
        return button;
    }

    /// <summary>The cells in their rows, with no card and no lines; the columns hold them together.</summary>
    private sealed class StripPanel(double leastCell) : Panel
    {
        private const double RowHeight = 48;
        private readonly List<Button> _cells = [];
        private int _columns = 1;

        public void Add(Button cell)
        {
            _cells.Add(cell);
            Children.Add(cell);
        }

        protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
        {
            var width = double.IsFinite(availableSize.Width) ? availableSize.Width : leastCell * _cells.Count;
            _columns = HomeLayout.Strip(width, _cells.Count, leastCell).PerRow;
            foreach (var cell in _cells) cell.Measure(new Windows.Foundation.Size(width / _columns, RowHeight));
            return new Windows.Foundation.Size(width, RowHeight * ((_cells.Count + _columns - 1) / _columns));
        }

        protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
        {
            var width = finalSize.Width / _columns;
            for (var i = 0; i < _cells.Count; i++)
            {
                var column = i % _columns;
                var left = Math.Round(column * width);
                _cells[i].Arrange(new Windows.Foundation.Rect(left, i / _columns * RowHeight, Math.Round((column + 1) * width) - left, RowHeight));
            }
            return finalSize;
        }
    }
}

/// <summary>
/// Many small shapes of one colour as one element: the weeks' squares were a Border or a Rectangle
/// each, with a brush of its own, and made most of what Home allocated as it opened (4.0).
/// </summary>
internal static class ShapeRun
{
    /// <summary>The rectangles, their corners rounded by <paramref name="radius"/>, filled with <paramref name="fill"/>; null for none.</summary>
    public static Microsoft.UI.Xaml.Shapes.Path? Rounded(IEnumerable<Windows.Foundation.Rect> shapes, double radius, Brush fill)
    {
        var data = new StringBuilder();
        foreach (var shape in shapes)
        {
            var r = Math.Min(radius, Math.Min(shape.Width, shape.Height) / 2);
            var (across, down) = (shape.Width - 2 * r, shape.Height - 2 * r);
            data.Append(CultureInfo.InvariantCulture,
                        $"M{shape.X + r:0.###},{shape.Y:0.###}h{across:0.###}a{r:0.###},{r:0.###} 0 0 1 {r:0.###},{r:0.###}v{down:0.###}a{r:0.###},{r:0.###} 0 0 1 -{r:0.###},{r:0.###}h-{across:0.###}a{r:0.###},{r:0.###} 0 0 1 -{r:0.###},-{r:0.###}v-{down:0.###}a{r:0.###},{r:0.###} 0 0 1 {r:0.###},-{r:0.###}z");
        }
        if (data.Length == 0) return null;
        var path = (Microsoft.UI.Xaml.Shapes.Path)Microsoft.UI.Xaml.Markup.XamlReader.Load(
            $"<Path xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Data=\"{data}\"/>");
        path.Fill = fill;
        path.IsHitTestVisible = false;
        return path;
    }
}
