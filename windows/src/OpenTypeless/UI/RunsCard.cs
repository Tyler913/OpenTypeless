// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Shapes;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// "How it runs" (4.0, WO-218a): a card of settings rows, two and two beside each other in a card at least
/// <see cref="StageLayout.SideBySideFrom"/> wide, one under the other in a narrower one (<see cref="RunsLayout"/>). Between two
/// lines each row has its own hairline, so the gap between the columns stays open; a wide row's runs across. A row left without a
/// second one takes the line. A hidden row is as if it weren't there. The rows are what a <see cref="CardSection"/> takes, in the
/// sheet's look. As macOS' <c>RunsCard</c>.
/// </summary>
/// <example>
/// <code>
/// var runs = new RunsCard { Title = L("怎么运行", "How it runs") };
/// runs.Add(KeyRow());
/// runs.Add(ModelRow);
/// runs.Add(_apps, wide: true);
/// </code>
/// A search result lands on its rows as on any section's: they're in its <see cref="CardSection"/>.
/// </example>
internal sealed class RunsCard : UserControl
{
    private readonly RunsLines _lines = new();

    public RunsCard()
    {
        IsTabStop = false;
        Section = new CardSection();
        Section.Body.Add(_lines);
        Content = Section;
    }

    /// <summary>The section it's made of, for its title, its "?" and a landing on it.</summary>
    public CardSection Section { get; }

    public string Title { get => Section.Title; set => Section.Title = value; }

    public string? Help { get => Section.Help; set => Section.Help = value; }

    /// <summary>
    /// Adds a row on a line of its own, as on every other card (4.10: two side by side, one with a second line and one
    /// without, never lined up); not <paramref name="wide"/>, beside the next such row where there's room.
    /// </summary>
    public void Add(FrameworkElement row, bool wide = true) => _lines.Add(row, wide);
}

/// <summary>The rows on their lines (<see cref="RunsLayout.Lines"/>), <see cref="StageLayout.Gap"/> between two of them; the two are as tall as the taller.</summary>
internal sealed class RunsLines : Panel
{
    private readonly List<(Grid Holder, Rectangle Line, bool Wide)> _rows = [];
    /// <summary>Where each row stands, as last measured.</summary>
    private readonly List<(Grid Holder, Windows.Foundation.Rect Place)> _places = [];

    public void Add(FrameworkElement row, bool wide)
    {
        CardRow.UseSheetLook(row);
        var line = new Rectangle { Height = 1, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Fill = Sheet.HairlineBrush };
        var holder = new Grid { Children = { row, line }, Visibility = row.Visibility };
        row.VerticalAlignment = VerticalAlignment.Center;
        // A row that's hidden takes its place and its hairline with it.
        row.RegisterPropertyChangedCallback(VisibilityProperty, (sender, _) => holder.Visibility = ((UIElement)sender).Visibility);
        _rows.Add((holder, line, wide));
        Children.Add(holder);
    }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : Sheet.SingleColumnMax;
        var shown = _rows.Where(row => row.Holder.Visibility == Visibility.Visible).ToList();
        _places.Clear();
        var y = 0.0;
        foreach (var line in RunsLayout.Lines(shown.Select(row => row.Wide).ToList(), width))
        {
            var column = line.Length == 2 ? Math.Max(0, (width - StageLayout.Gap) / 2) : width;
            var tall = 0.0;
            foreach (var index in line)
            {
                shown[index].Holder.Measure(new Windows.Foundation.Size(column, double.PositiveInfinity));
                tall = Math.Max(tall, shown[index].Holder.DesiredSize.Height);
            }
            for (var place = 0; place < line.Length; place++)
            {
                var (holder, rule, _) = shown[line[place]];
                // None over the first line: the panel's edge is above it. Its look alone, so it asks for no other layout.
                rule.Opacity = y > 0 ? 1 : 0;
                _places.Add((holder, new Windows.Foundation.Rect(place * (column + StageLayout.Gap), y, column, tall)));
            }
            y += tall;
        }
        return new Windows.Foundation.Size(width, y);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        foreach (var (holder, place) in _places) holder.Arrange(place);
        return finalSize;
    }
}
