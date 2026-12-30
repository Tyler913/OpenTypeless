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
/// Home's modes (4.0, WO-218): every mode that can run, one plain row each in a panel at the page's foot, its name on the
/// left and its keys at the end in the secondary colour, as the tray panel lists them (4.6: was a strip of cells with
/// upright hairlines between them); a click opens the mode's page. As macOS' <c>ModeStrip</c>.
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
        var rows = new StackPanel { Padding = new Thickness(0, Space.XS, 0, Space.XS) };
        foreach (var cell in cells)
        {
            if (rows.Children.Count > 0)
            {
                var rule = new CardDivider { Inset = Sheet.PanelInset, Margin = new Thickness(0, 0, Sheet.PanelInset, 0) };
                AutomationProperties.SetAccessibilityView(rule, AccessibilityView.Raw);
                rows.Children.Add(rule);
            }
            var button = Make(cell);
            _buttons.TryAdd(cell.Title, button);
            rows.Children.Add(button);
        }
        var card = HomePage.HomeCard(rows);
        AutomationProperties.SetName(this, HomeModes.SectionTitle);
        AutomationProperties.SetLandmarkType(this, AutomationLandmarkType.Navigation);
        Content = card;
    }

    /// <summary>The row of the mode named <paramref name="title"/>, for a landing on it.</summary>
    public Button? Named(string title) => _buttons.GetValueOrDefault(title);

    private static Button Make(Cell cell)
    {
        var name = Ui.Text(cell.Title, TextRole.Body);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.VerticalAlignment = VerticalAlignment.Center;
        // One that's off stands back; its state is in words at its end.
        if (cell.IsOff) name.Foreground = Ui.Secondary;
        var keys = Ui.Text(cell.Keys, TextRole.Body, Ui.Secondary);
        keys.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(keys, 1);
        var line = new Grid { ColumnSpacing = Space.M, Children = { name, keys } };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var button = new Button
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            MinHeight = HomePage.FigureRowHeight,
            Padding = new Thickness(Sheet.PanelInset, Space.XS, Sheet.PanelInset, Space.XS),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = line,
        };
        AutomationProperties.SetName(button, cell.Title);
        AutomationProperties.SetFullDescription(button, cell.IsOff ? cell.Keys : cell.Whole);
        ToolTipService.SetToolTip(button, cell.Whole);
        button.Click += (_, _) => cell.Open();
        return button;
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
