using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole)
// design-spacing: strict (scripts/ci/test_design_tokens.py: paddings and spacings on the 4-pt grid)

/// <summary>
/// A row of segments (<see cref="Sheet.ShapeSegment"/>) on its track, and behind them all the one white thumb, under the chosen
/// one: <see cref="SegmentedChoice"/>, a place's tabs, the panel's Clean-up. When another is pressed the thumb slides there over
/// <see cref="Motion.Choice"/>; when the choice comes from elsewhere it's simply there. As macOS' <c>segmentTrack</c>.
/// </summary>
internal sealed class SegmentTrack : Grid
{
    private readonly Panel _row;
    private readonly Border _thumb = new()
    {
        HorizontalAlignment = HorizontalAlignment.Left,
        BorderThickness = new Thickness(1),
        BackgroundSizing = BackgroundSizing.OuterBorderEdge,
        CornerRadius = new CornerRadius(Sheet.ControlRadius - 2),
        IsHitTestVisible = false,
        Visibility = Visibility.Collapsed,
    };
    private Button? _chosen;

    /// <param name="row">The panel the segments stand in, with all of them in it.</param>
    public SegmentTrack(Panel row)
    {
        _row = row;
        Padding = new Thickness(2);
        CornerRadius = new CornerRadius(Sheet.ControlRadius);
        VerticalAlignment = VerticalAlignment.Center;
        Children.Add(_thumb);
        Children.Add(row);
        ElementCompositionPreview.SetIsTranslationEnabled(_thumb, true);
        // The thumb stands where the chosen segment was laid out, and again when a width changes (a warning dot, a resize).
        row.SizeChanged += (_, _) => Place();
        foreach (var segment in Segments)
        {
            segment.SizeChanged += (_, _) => Place();
            segment.IsEnabledChanged += (_, _) => Place();
        }
        ActualThemeChanged += (_, _) => Paint();
        Paint();
    }

    private IEnumerable<Button> Segments => _row.Children.OfType<Button>();

    /// <summary>
    /// Puts the thumb under <paramref name="chosen"/>, or nowhere for null. <paramref name="pressed"/>: it was pressed, so the
    /// thumb slides there, unless it isn't on screen yet, animations are off, or a picture is taken.
    /// </summary>
    public void Choose(Button? chosen, bool pressed = false)
    {
        if (ReferenceEquals(chosen, _chosen)) return;
        var from = _thumb.Visibility == Visibility.Visible ? (Left: _thumb.Margin.Left, _thumb.Width) : default;
        _chosen = chosen;
        Paint();
        Place();
        if (pressed && from.Width > 0 && _thumb.Visibility == Visibility.Visible && IsLoaded && !Motion.Reduced && !UISnapshots.Active) Slide(from.Left, from.Width);
    }

    /// <summary>The thumb's fill and edge, the words of the chosen one in ink, and the fill each of the others has under the pointer.</summary>
    private void Paint()
    {
        Background = Sheet.TrackBrush;
        _thumb.Background = Sheet.ThumbBrush;
        _thumb.BorderBrush = Brand.HighContrast ? Palette.Theme("ControlStrongStrokeColorDefaultBrush") : new SolidColorBrush(Color.FromArgb(0x12, 0, 0, 0));
        foreach (var segment in Segments)
        {
            var chosen = ReferenceEquals(segment, _chosen);
            // App.xaml's SheetSegmentStyle shows it faintly, and only under the pointer; the system's own button would fill with it.
            segment.Background = chosen || Brand.HighContrast ? new SolidColorBrush(Colors.Transparent) : Sheet.PrimaryBrush;
            segment.Foreground = chosen ? Sheet.PrimaryBrush : Sheet.SecondaryBrush;
        }
    }

    private void Place()
    {
        if (_chosen is not { ActualWidth: > 0 } chosen)
        {
            _thumb.Visibility = Visibility.Collapsed;
            return;
        }
        _thumb.Margin = new Thickness(chosen.ActualOffset.X, 0, 0, 0);
        _thumb.Width = chosen.ActualWidth;
        // As faint as its words while it can't be pressed.
        _thumb.Opacity = chosen.IsEnabled ? 1 : 0.4;
        _thumb.Visibility = Visibility.Visible;
    }

    /// <summary>From where it stood to where it stands, and from that segment's width to this one's: drawn so, while the layout is the new one from the start.</summary>
    private void Slide(double left, double width)
    {
        var visual = ElementCompositionPreview.GetElementVisual(_thumb);
        var compositor = visual.Compositor;
        var decelerate = Motion.Decelerate(compositor);
        var move = compositor.CreateVector3KeyFrameAnimation();
        move.InsertKeyFrame(0f, new Vector3((float)(left - _thumb.Margin.Left), 0, 0));
        move.InsertKeyFrame(1f, Vector3.Zero, decelerate);
        move.Duration = Motion.Choice;
        visual.StartAnimation("Translation", move);
        var widen = compositor.CreateScalarKeyFrameAnimation();
        widen.InsertKeyFrame(0f, (float)(width / _thumb.Width));
        widen.InsertKeyFrame(1f, 1f, decelerate);
        widen.Duration = Motion.Choice;
        visual.StartAnimation("Scale.X", widen);
    }
}
