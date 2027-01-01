// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole)
// design-spacing: strict (scripts/ci/test_design_tokens.py: paddings and spacings on the 4-pt grid)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace OpenTypeless.UI;

/// <summary>
/// What needs setting up before a dictation works, the same in the tray panel, the onboarding and Home (WO-191): the glyph
/// in the warning colour, the text (wrapping when it must) and the action, on a clear yellow at 14 % (4.10: the
/// glyph's own dark gold, thinned out, was khaki) with an edge of it, as macOS' banner draws it. An InfoBar has a stronger yellow of its own, a black glyph, and in German put its
/// button on a line of its own.
/// </summary>
internal static class WarningNotice
{
    /// <summary>The notice's ground and its edge: the dark theme's warning yellow in both, thin.</summary>
    private const double Ground = 0.14;
    private const double Edge = 0.45;

    /// <param name="below">The action stands under the text rather than at the line's end: the onboarding, where it's the step's next move.</param>
    public static Border Make(string glyph, string text, FrameworkElement action, bool below = false)
    {
        var icon = Ui.Icon(glyph, IconSize.Medium, Brand.WarningFillBrush, filled: true);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var message = Ui.Text(text, TextRole.Body, wrap: true);
        message.VerticalAlignment = VerticalAlignment.Center;
        action.VerticalAlignment = VerticalAlignment.Center;
        if (action is Button button)
        {
            // White with an edge: the sheet's grey fill is mud on the yellow.
            Sheet.Shape(button);
            if (Sheet.OnPageResources() is { } white)
            {
                button.Resources.MergedDictionaries.Add(white);
                button.BorderThickness = new Thickness(1);
            }
        }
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
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Sheet.PanelRadius),
            Padding = below ? new Thickness(Space.L, Space.M, Space.L, Space.M) : new Thickness(Space.M, Space.S, Space.S, Space.S),
            Child = grid,
        };
        void Paint()
        {
            box.Background = Brand.HighContrast ? Palette.Theme("ControlFillColorSecondaryBrush") : new SolidColorBrush(Brand.Rgb(Brand.Warning.Dark, Ground));
            box.BorderBrush = Brand.HighContrast ? Palette.Theme("CardStrokeColorDefaultBrush")
                : new SolidColorBrush(Brand.Rgb(Brand.Warning.Dark, Brand.ThemeOf(box) == ElementTheme.Dark ? Edge / 2 : Edge));
            icon.Foreground = Brand.WarningFillBrush;
        }
        Paint();
        // The theme is the window's: it's known once the box is in it.
        box.Loaded += (_, _) => Paint();
        box.ActualThemeChanged += (_, _) => Paint();
        return box;
    }
}
