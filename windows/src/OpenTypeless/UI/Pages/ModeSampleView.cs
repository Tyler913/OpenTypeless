// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The <see cref="Stage"/> with a sample as it stands (<see cref="ModeSamples"/>), the first thing on all five kinds of mode page
/// (WO-201, 4.0): the built-in modes' whole, on as many lines as it takes; a mode of the speaker's own (<c>isOwn</c>) with
/// what's said on three lines at most and the result on a few, each line cut with "…" by itself (<see cref="ModeSamples.Lines"/>),
/// so the top of its page stays a face and a sign-off shows, and no sample at all while there's none. <c>framed</c>: as the
/// stage's; without a card of its own the two texts are a size smaller. As macOS' <c>FixedModeSample</c> and <c>OwnModeSample</c>.
/// </summary>
internal sealed class FixedModeSample : Stage
{
    private readonly TextBlock _selected;
    private readonly Grid _selection;
    private readonly TextBlock _said;
    /// <summary>The result, a text a line.</summary>
    private readonly StackPanel _got;
    private readonly bool _isOwn;
    private readonly TextRole _gotRole;
    private ModeSample? _shown;

    public FixedModeSample(bool isOwn = false, bool framed = true) : this(isOwn, framed,
        Ui.Text("", framed ? TextRole.Reading : TextRole.RowTitle, Sheet.PrimaryBrush, wrap: true), new Grid(),
        Ui.Text("", framed ? TextRole.Reading : TextRole.RowTitle, Sheet.SecondaryBrush, wrap: true), new StackPanel()) { }

    private FixedModeSample(bool isOwn, bool framed, TextBlock selected, Grid selection, TextBlock said, StackPanel got)
        : base(new StackPanel { Spacing = Space.XS, Children = { selection, said } }, got, framed)
    {
        _isOwn = isOwn;
        _gotRole = framed ? TextRole.Stage : TextRole.Reading;
        _selected = selected;
        _selection = selection;
        _said = said;
        _got = got;
        // The text selected, over the soft selection, as it looks in the app in front.
        var fill = new Border { CornerRadius = new CornerRadius(Space.XS), Margin = new Thickness(-Space.XS, 0, -Space.XS, 0) };
        fill.Loaded += (_, _) => fill.Background = Brand.SelectionBrush(Brand.ThemeOf(fill));
        fill.ActualThemeChanged += (_, _) => fill.Background = Brand.SelectionBrush(Brand.ThemeOf(fill));
        _selection.HorizontalAlignment = HorizontalAlignment.Left;
        _selection.Children.Add(fill);
        _selection.Children.Add(_selected);
        if (!isOwn) return;
        TrimAudit.Expected(_said).MaxLines = 3;
        _said.TextTrimming = TextTrimming.CharacterEllipsis;
    }

    /// <summary>Sets the result: whole in one text, or a mode's own line by line.</summary>
    private void ShowResult(string got)
    {
        _got.Children.Clear();
        if (!_isOwn)
        {
            _got.Children.Add(Ui.Text(got, _gotRole, Sheet.PrimaryBrush, wrap: true));
            return;
        }
        foreach (var line in ModeSamples.Lines(got))
        {
            var text = TrimAudit.Expected(Ui.Text(line.Text, _gotRole, Sheet.PrimaryBrush, wrap: true));
            text.MaxLines = line.Limit;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTipService.SetToolTip(text, got);
            _got.Children.Add(text);
        }
    }

    /// <summary>
    /// Shows <paramref name="sample"/>; null, nothing. A mode's own changes under the hands that type an example or run a trial
    /// further down, so the page is scrolled by as much as its height changed and what they work on stays where it is.
    /// </summary>
    public void Show(ModeSample? sample)
    {
        if (_shown == sample && (sample is not null || Visibility == Visibility.Collapsed)) return;
        var scroller = _isOwn && IsLoaded && !UISnapshots.Active ? Scroller() : null;
        var offset = scroller?.VerticalOffset ?? 0;
        var height = Tall;
        _shown = sample;
        Visibility = sample is null ? Visibility.Collapsed : Visibility.Visible;
        if (sample is not null)
        {
            SaidTitle = sample.Selected is null ? SaidLabel : SelectedLabel;
            _selected.Text = sample.Selected ?? "";
            _selection.Visibility = sample.Selected is null ? Visibility.Collapsed : Visibility.Visible;
            _said.Text = sample.Said;
            ShowResult(sample.Got);
            if (_isOwn) ToolTipService.SetToolTip(_said, sample.Said);
        }
        if (scroller is null) return;
        scroller.UpdateLayout();
        var grown = Tall - height;
        if (Math.Abs(grown) >= 1) scroller.ChangeView(null, Math.Max(0, offset + grown), null, true);
    }

    /// <summary>How much of the page it takes, the room under it too.</summary>
    private double Tall => Visibility == Visibility.Visible ? ActualHeight + Space.L : 0;

    /// <summary>The page's.</summary>
    private ScrollViewer? Scroller()
    {
        DependencyObject? above = VisualTreeHelper.GetParent(this);
        while (above is not null and not ScrollViewer) above = VisualTreeHelper.GetParent(above);
        return above as ScrollViewer;
    }
}
