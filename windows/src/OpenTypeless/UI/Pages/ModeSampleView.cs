// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The face of a mode's page, the first thing under "What it does" on all five kinds of page (WO-201): what's said, quiet,
/// beside the voice's amber bars, and under it what comes out, larger and in full ink, at the caret; a hairline runs from one
/// mark down to the other. The marks are the app's own (<see cref="Brand.VoiceFillBrush"/>, <see cref="Brand.CaretBrush"/>),
/// in what they mean everywhere: a voice, and text landing. As macOS' <c>ModeSampleView</c>.
/// </summary>
internal class ModeSampleView : UserControl
{
    private const double MarkWidth = 16;
    /// <summary>A label's line, and the marks beside it.</summary>
    private const double LabelHeight = 16;

    private readonly TextBlock _saidLabel = Ui.Text(SaidLabel, TextRole.Detail, Sheet.SecondaryBrush);

    public static string SaidLabel => L("你说的", "What you say");
    public static string GotLabel => L("你得到的", "What you get");
    /// <summary>Edit selection's first part, which starts with the text selected.</summary>
    public static string SelectedLabel => L("选中的文字和你说的", "What you select and say");

    public ModeSampleView(FrameworkElement said, FrameworkElement got)
    {
        IsTabStop = false;
        var gotLabel = Ui.Text(GotLabel, TextRole.Detail, Sheet.SecondaryBrush);
        foreach (var label in new[] { _saidLabel, gotLabel })
        {
            label.MinHeight = LabelHeight;
            Grid.SetColumn(label, 1);
        }
        said.Margin = new Thickness(0, Space.XS, 0, 0);
        got.Margin = new Thickness(0, Space.XS, 0, 0);
        Grid.SetColumn(said, 1);
        Grid.SetRow(said, 1);
        Grid.SetRow(gotLabel, 3);
        Grid.SetColumn(got, 1);
        Grid.SetRow(got, 4);
        // The logo's three bars of a voice, and its caret.
        var voice = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 2, Height = LabelHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children = { Bar(6, Brand.VoiceFillBrush), Bar(12, Brand.VoiceFillBrush), Bar(8, Brand.VoiceFillBrush) },
        };
        var caret = Bar(14, Brand.CaretBrush);
        Grid.SetRow(caret, 3);
        var thread = new Rectangle
        {
            Width = 1, Fill = Sheet.SecondaryBrush, Opacity = 0.3, VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, Space.XS, 0, Space.XS),
        };
        Grid.SetRow(thread, 1);
        Grid.SetRowSpan(thread, 2);
        Content = new Grid
        {
            ColumnSpacing = Space.M,
            Padding = new Thickness(0, Space.M, 0, Space.M),
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(MarkWidth) }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = new GridLength(Space.M) },
                new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto },
            },
            Children = { thread, voice, _saidLabel, said, caret, gotLabel, got },
        };
    }

    /// <summary>The label over what's said: <see cref="SaidLabel"/>, or <see cref="SelectedLabel"/>.</summary>
    protected void Label(string text) => _saidLabel.Text = text;

    private static Rectangle Bar(double height, Brush fill) => new()
    {
        Width = 2, Height = height, RadiusX = 1, RadiusY = 1, Fill = fill,
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
    };
}

/// <summary>
/// A <see cref="ModeSampleView"/> for a sample as it stands (<see cref="ModeSamples"/>): the built-in modes' whole, on as many
/// lines as it takes; a mode of the speaker's own (<c>isOwn</c>) with what's said on one line and the result on a few, each
/// line cut with "…" by itself (<see cref="ModeSamples.Lines"/>), so the top of its page stays a face and a sign-off shows, and
/// no sample at all while there's none. As macOS'
/// <c>FixedModeSample</c> and <c>OwnModeSample</c>.
/// </summary>
internal sealed class FixedModeSample : ModeSampleView
{
    private readonly TextBlock _selected;
    private readonly Grid _selection;
    private readonly TextBlock _said;
    /// <summary>The result, a text a line.</summary>
    private readonly StackPanel _got;
    private readonly bool _isOwn;
    private ModeSample? _shown;

    public FixedModeSample(bool isOwn = false) : this(isOwn,
        Ui.Text("", TextRole.RowTitle, Sheet.PrimaryBrush, wrap: true), new Grid(),
        Ui.Text("", TextRole.RowTitle, Sheet.SecondaryBrush, wrap: true), new StackPanel()) { }

    private FixedModeSample(bool isOwn, TextBlock selected, Grid selection, TextBlock said, StackPanel got)
        : base(new StackPanel { Spacing = Space.XS, Children = { selection, said } }, got)
    {
        _isOwn = isOwn;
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
        TrimAudit.Expected(_said).MaxLines = 1;
        _said.TextTrimming = TextTrimming.CharacterEllipsis;
    }

    /// <summary>Sets the result: whole in one text, or a mode's own line by line.</summary>
    private void ShowResult(string got)
    {
        _got.Children.Clear();
        if (!_isOwn)
        {
            _got.Children.Add(Ui.Text(got, TextRole.Reading, Sheet.PrimaryBrush, wrap: true));
            return;
        }
        foreach (var line in ModeSamples.Lines(got))
        {
            var text = TrimAudit.Expected(Ui.Text(line.Text, TextRole.Reading, Sheet.PrimaryBrush, wrap: true));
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
            Label(sample.Selected is null ? SaidLabel : SelectedLabel);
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

    private double Tall => Visibility == Visibility.Visible ? ActualHeight : 0;

    /// <summary>The page's.</summary>
    private ScrollViewer? Scroller()
    {
        DependencyObject? above = VisualTreeHelper.GetParent(this);
        while (above is not null and not ScrollViewer) above = VisualTreeHelper.GetParent(above);
        return above as ScrollViewer;
    }
}
