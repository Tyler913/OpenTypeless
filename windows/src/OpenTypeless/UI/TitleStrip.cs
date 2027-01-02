using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole)
// design-spacing: strict (scripts/ci/test_design_tokens.py: paddings and spacings on the 4-pt grid)

/// <summary>
/// The top of a window with a sidebar (Settings, the Scratchpad): the app's mark over the sidebar's icons and the window's
/// name over its rows' names, on whatever the window has under it. The caption buttons, dragging and the double click are
/// the system's (<see cref="Window.SetTitleBar"/>). Dimmed while another window is in front.
/// </summary>
internal sealed class TitleStrip : Grid
{
    /// <summary>The system's caption buttons' height.</summary>
    public const double StripHeight = 32;

    public TitleStrip(Window window, string name)
    {
        Height = StripHeight;
        // Clear, not empty: all of it can be dragged.
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var mark = new Image
        {
            Source = new BitmapImage(new Uri("ms-appx:///Assets/AppIcon.png")) { DecodePixelWidth = 48 },
            Width = IconSize.Medium,
            Height = IconSize.Medium,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetAccessibilityView(mark, AccessibilityView.Raw);
        var title = Sheet.Lift(Ui.Text(name, TextRole.Caption, Sheet.PrimaryBrush));
        var line = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Sheet.SearchText - Space.M - IconSize.Medium,
            Margin = new Thickness(Space.S + Space.M, 0, 0, 0),
            Children = { mark, title },
        };
        Children.Add(line);
        ActualThemeChanged += (_, _) => title.Foreground = Sheet.PrimaryBrush;
        // The window keeps the handler, not the strip before it: a strip built again in another language replaces this one.
        var own = new WeakReference<StackPanel>(line);
        void Dim(object sender, WindowActivatedEventArgs e)
        {
            if (own.TryGetTarget(out var shown)) shown.Opacity = e.WindowActivationState == WindowActivationState.Deactivated ? 0.5 : 1;
            else window.Activated -= Dim;
        }
        window.Activated += Dim;
    }
}
