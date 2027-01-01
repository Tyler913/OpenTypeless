// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The clean-up strength, the first row of how Dictate runs (WO-194, WO-216): its name with its "?", the four strengths side by
/// side at the end, and under them what the chosen one does in a line. What it does to one sentence is what the stage shows. The
/// strength's one home (WO-98): Words › You, AI providers and Dictate's row in the list show it, and Apps can override it. macOS:
/// <c>DictateStrength</c>.
/// </summary>
internal sealed class DictateStrength : UserControl
{
    private static readonly PolishStrength[] Strengths = PolishStrengths.All;

    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SegmentedChoice _selector;
    /// <summary>The line at every strength in one place, only the chosen one seen, so the row keeps its height as the strength changes (WO-180).</summary>
    private readonly TextBlock[] _lines = new TextBlock[Strengths.Length];
    private PolishStrength? _shown;

    /// <summary>Told as a strength is chosen here, before the page draws itself again.</summary>
    public Action? Changed { get; set; }

    public DictateStrength()
    {
        IsTabStop = false;
        _selector = new SegmentedChoice(Strengths.Select(s => s.DisplayName()).ToList(),
            Math.Max(0, Array.IndexOf(Strengths, _settings.PolishStrength)), L("用 AI 整理文字", "Clean up with AI"))
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var title = new TitleLine(Ui.Text(UiLines.StrengthTitle, TextRole.RowTitle, Sheet.PrimaryBrush)) { Help = StrengthText.Help };
        for (var i = 0; i < Strengths.Length; i++) _lines[i] = Ui.Text(StrengthText.Line(Strengths[i]), TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
        var line = new Grid();
        foreach (var text in _lines) line.Children.Add(text);
        Refresh();
        _selector.SelectionChanged = index =>
        {
            if (index < 0 || index >= Strengths.Length) return;
            var strength = Strengths[index];
            Show(strength);
            if (strength != _settings.PolishStrength) _settings.PolishStrength = strength;
            Changed?.Invoke();
        };
        Content = new StrengthLines(title, _selector, line) { Margin = new Thickness(0, Space.S, 0, Space.S) };
    }

    /// <summary>Follows the setting, which the panel changes too.</summary>
    public void Refresh()
    {
        var strength = _settings.PolishStrength;
        _selector.Selected = Math.Max(0, Array.IndexOf(Strengths, strength));
        Show(strength);
    }

    private void Show(PolishStrength strength)
    {
        if (_shown == strength) return;
        _shown = strength;
        for (var i = 0; i < Strengths.Length; i++)
        {
            var shown = Strengths[i] == strength;
            _lines[i].Opacity = shown ? 1 : 0;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(_lines[i], shown
                ? Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Content
                : Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        }
    }

    /// <summary>The title with the strengths at its line's end, or where the two don't fit the strengths under it; the line under both, the row's whole width.</summary>
    private sealed class StrengthLines : Panel
    {
        private readonly TitleLine _title;
        private readonly SegmentedChoice _choice;
        private readonly Grid _line;
        private bool _under;

        public StrengthLines(TitleLine title, SegmentedChoice choice, Grid line)
        {
            (_title, _choice, _line) = (title, choice, line);
            Children.Add(title);
            Children.Add(choice);
            Children.Add(line);
        }

        /// <summary>The height of the title's line, and what parts the line from what's over it.</summary>
        private double Head => Math.Max(_title.DesiredSize.Height, _choice.DesiredSize.Height);
        private double LineGap => _under ? Space.S : 2;

        protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
        {
            var all = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
            _title.Measure(all);
            _choice.Measure(all);
            var wanted = _title.DesiredSize.Width + Space.L + _choice.DesiredSize.Width;
            var width = double.IsFinite(availableSize.Width) ? availableSize.Width : wanted;
            _under = wanted > width;
            _line.Measure(new Windows.Foundation.Size(width, double.PositiveInfinity));
            var head = _under ? _title.DesiredSize.Height + Space.S + _choice.DesiredSize.Height : Head;
            return new Windows.Foundation.Size(width, head + LineGap + _line.DesiredSize.Height);
        }

        protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
        {
            var (title, choice) = (_title.DesiredSize, _choice.DesiredSize);
            var head = _under ? title.Height + Space.S + choice.Height : Head;
            _title.Arrange(new Windows.Foundation.Rect(0, _under ? 0 : Math.Round((Head - title.Height) / 2), title.Width, title.Height));
            _choice.Arrange(_under
                ? new Windows.Foundation.Rect(0, title.Height + Space.S, choice.Width, choice.Height)
                : new Windows.Foundation.Rect(Math.Max(0, finalSize.Width - choice.Width), Math.Round((Head - choice.Height) / 2), choice.Width, choice.Height));
            _line.Arrange(new Windows.Foundation.Rect(0, head + LineGap, finalSize.Width, _line.DesiredSize.Height));
            return finalSize;
        }
    }
}
