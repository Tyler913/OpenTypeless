using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace OpenTypeless.UI;

/// <summary>
/// A line of text beside an icon, a dot or a "?", where the text gives way with "…" when the room runs out (WO-191). A
/// horizontal StackPanel gives its children endless width, so a text in it never trims: it's cut off mid-letter instead.
/// scripts/ci's <c>test_trimmed_text_is_not_in_a_horizontal_stack</c> finds one that comes back.
/// </summary>
internal static class TextRow
{
    /// <summary><paramref name="lead"/>, then the text in the room that's left.</summary>
    public static Grid After(FrameworkElement lead, TextBlock text, double gap)
    {
        Grid.SetColumn(text, 1);
        return new Grid
        {
            ColumnSpacing = gap,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
            Children = { lead, text },
        };
    }

    /// <summary>
    /// The text, then <paramref name="tail"/> right after its last letter: the line is as wide as the two of them, and
    /// where that's too wide, the text gives way.
    /// </summary>
    public static Grid Before(TextBlock text, FrameworkElement? tail, double gap)
    {
        var row = new Grid
        {
            ColumnSpacing = tail is null ? 0 : gap,
            HorizontalAlignment = HorizontalAlignment.Left,
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            Children = { text },
        };
        if (tail is null) return row;
        Grid.SetColumn(tail, 1);
        row.Children.Add(tail);
        return row;
    }
}
