using System.Globalization;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using TypelessCore;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole, icons an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

/// <summary>
/// Home's strip (4.0, WO-218): every mode that can run, its icon, its name and its keys, in one panel at the page's foot, equal
/// cells with a hairline between them; a click opens the mode's page. As many across as keep every name and key whole on
/// at most two lines; more modes than that stand in rows of nearly the same length (six in two threes, seven in four and
/// three), so none is out of sight. As macOS' <c>ModeStrip</c>.
/// </summary>
internal sealed class ModeStrip : UserControl
{
    /// <param name="Title">The mode's name, which a landing finds it by.</param>
    /// <param name="Keys">Its keys, "Off", or what it asks for.</param>
    /// <param name="Whole">All there is to say of it (the keys with the language they translate into): its tooltip.</param>
    public sealed record Cell(string Title, string Glyph, string Keys, string Whole, Action Open, bool IsOff = false);

    private readonly Dictionary<string, Button> _buttons = [];

    public ModeStrip(IReadOnlyList<Cell> cells)
    {
        IsTabStop = false;
        var name = Ui.Text("", TextRole.Body);
        var keys = Ui.Text("", TextRole.Caption);
        var widest = cells.Select(cell => Math.Max(TwoLineWidth(name, cell.Title), TwoLineWidth(keys, cell.Keys))).DefaultIfEmpty(0).Max();
        var strip = new StripPanel(Sheet.PanelInset + IconSize.Medium + Space.S + widest + Space.XS);
        foreach (var cell in cells)
        {
            var button = Make(cell);
            _buttons.TryAdd(cell.Title, button);
            strip.Add(button);
        }
        var card = HomePage.HomeCard(strip);
        AutomationProperties.SetName(this, HomeModes.SectionTitle);
        AutomationProperties.SetLandmarkType(this, AutomationLandmarkType.Navigation);
        Content = card;
    }

    /// <summary>The cell of the mode named <paramref name="title"/>, for a landing on it.</summary>
    public Button? Named(string title) => _buttons.GetValueOrDefault(title);

    private static Button Make(Cell cell)
    {
        var icon = Ui.Icon(cell.Glyph, IconSize.Medium, Ui.Secondary);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var name = Line(cell.Title, TextRole.Body, null);
        var keys = Line(cell.Keys, TextRole.Caption, Ui.Secondary);
        // One that's off stands back; its state is in words under its name.
        if (cell.IsOff) name.Foreground = Ui.Secondary;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, keys } };
        Grid.SetColumn(words, 1);
        var button = new Button
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(Sheet.PanelInset, Space.S, Space.XS, Space.S),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new Grid
            {
                ColumnSpacing = Space.S,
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

        static TextBlock Line(string text, TextRole role, Brush? brush)
        {
            var line = Ui.Text(text, role, brush);
            line.MaxLines = 2;
            line.TextWrapping = TextWrapping.WrapWholeWords;
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            return line;
        }
    }

    /// <summary>
    /// The narrowest width that holds <paramref name="text"/> on at most two lines without breaking a word: of every cut
    /// at a space, the wider of its two lines, the least of them (a text with no space: all of it), with a pixel or two
    /// for rounding.
    /// </summary>
    internal static double TwoLineWidth(TextBlock like, string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2) return Math.Ceiling(TextFit.Width(like, text)) + 2;
        var best = double.MaxValue;
        for (var cut = 1; cut < words.Length; cut++)
        {
            var first = Math.Ceiling(TextFit.Width(like, string.Join(' ', words[..cut])));
            var second = Math.Ceiling(TextFit.Width(like, string.Join(' ', words[cut..])));
            best = Math.Min(best, Math.Max(first, second));
        }
        return best + 2;
    }

    /// <summary>The cells in their rows, with the hairlines between them.</summary>
    private sealed class StripPanel(double leastCell) : Panel
    {
        private const double RowHeight = 64;
        private const double Hairline = 1;
        private readonly List<Button> _cells = [];
        /// <summary>One before each cell but the first: upright inside a row, lying over the first of a row.</summary>
        private readonly List<Microsoft.UI.Xaml.Shapes.Rectangle> _rules = [];
        private double[] _rows = [];
        private int _columns = 1;

        public void Add(Button cell)
        {
            if (_cells.Count > 0)
            {
                var rule = new Microsoft.UI.Xaml.Shapes.Rectangle { Fill = Palette.Theme("DividerStrokeColorDefaultBrush") };
                AutomationProperties.SetAccessibilityView(rule, AccessibilityView.Raw);
                _rules.Add(rule);
                Children.Add(rule);
            }
            _cells.Add(cell);
            Children.Add(cell);
        }

        protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
        {
            var width = double.IsFinite(availableSize.Width) ? availableSize.Width : leastCell * _cells.Count;
            _columns = HomeLayout.Strip(width, _cells.Count, leastCell).PerRow;
            var cellWidth = width / _columns;
            _rows = Enumerable.Repeat(RowHeight, (_cells.Count + _columns - 1) / _columns).ToArray();
            for (var i = 0; i < _cells.Count; i++)
            {
                _cells[i].Measure(new Windows.Foundation.Size(cellWidth, double.PositiveInfinity));
                _rows[i / _columns] = Math.Max(_rows[i / _columns], _cells[i].DesiredSize.Height);
            }
            foreach (var rule in _rules) rule.Measure(new Windows.Foundation.Size(width, RowHeight));
            return new Windows.Foundation.Size(width, _rows.Sum());
        }

        protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
        {
            var cellWidth = finalSize.Width / _columns;
            double top = 0;
            for (var i = 0; i < _cells.Count; i++)
            {
                var column = i % _columns;
                if (i > 0 && column == 0) top += _rows[i / _columns - 1];
                var height = _rows[i / _columns];
                var left = Math.Round(column * cellWidth);
                _cells[i].Arrange(new Windows.Foundation.Rect(left, top, Math.Round((column + 1) * cellWidth) - left, height));
                if (i == 0) continue;
                _rules[i - 1].Arrange(column == 0
                    ? new Windows.Foundation.Rect(Sheet.PanelInset, top, Math.Max(0, finalSize.Width - 2 * Sheet.PanelInset), Hairline)
                    : new Windows.Foundation.Rect(left, top + Space.M, Hairline, Math.Max(0, height - 2 * Space.M)));
            }
            return finalSize;
        }
    }
}

/// <summary>
/// Many small shapes of one colour as one element: Home's activity squares and 30-day bars were a Border or a Rectangle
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
