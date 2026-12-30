// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole)
// design-spacing: strict (scripts/ci/test_design_tokens.py: paddings and spacings on the 4-pt grid)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace OpenTypeless.UI;

/// <summary>
/// What needs setting up before a dictation works, the same in the tray panel, the onboarding and Home (WO-191): the glyph
/// in the warning colour, the text (wrapping when it must) and the action, on a neutral ground with the card's hairline
/// (the onboarding's, <c>below</c>: on that colour at 12 %), as macOS' banner draws it. An InfoBar has a stronger yellow of its own, a black glyph, and in German put its
/// button on a line of its own.
/// </summary>
internal static class WarningNotice
{
    /// <summary>How much of the warning colour the onboarding notice's ground is.</summary>
    private const double Ground = 0.12;

    /// <param name="below">The action stands under the text rather than at the line's end: the onboarding, where it's the step's next move.</param>
    public static Border Make(string glyph, string text, FrameworkElement action, bool below = false)
    {
        var icon = Ui.Icon(glyph, IconSize.Medium, Brand.WarningBrush, filled: true);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var message = Ui.Text(text, TextRole.Body, wrap: true);
        message.VerticalAlignment = VerticalAlignment.Center;
        action.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid { ColumnSpacing = Space.S };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(icon);
        Grid.SetColumn(message, 1);
        grid.Children.Add(message);
        if (below)
        {
            grid.RowSpacing = Space.S;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(action, 1);
            Grid.SetColumn(action, 1);
        }
        else
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(action, 2);
        }
        grid.Children.Add(action);
        var box = new Border
        {
            BorderBrush = Palette.Theme("CardStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Radius.Overlay),
            Padding = below ? new Thickness(Space.L, Space.M, Space.L, Space.M) : new Thickness(Space.M, Space.S, Space.S, Space.S),
            Child = grid,
        };
        void Paint()
        {
            // 4.3: a neutral ground in the panel and on Home, as macOS' banner; the onboarding's step keeps the tint.
            box.Background = Brand.HighContrast || !below ? Palette.Theme("ControlFillColorSecondaryBrush") : Brand.Brush(Brand.Warning, Brand.ThemeOf(box), Ground);
            icon.Foreground = Brand.WarningBrush;
        }
        Paint();
        // The theme is the window's: it's known once the box is in it.
        box.Loaded += (_, _) => Paint();
        box.ActualThemeChanged += (_, _) => Paint();
        return box;
    }
}
