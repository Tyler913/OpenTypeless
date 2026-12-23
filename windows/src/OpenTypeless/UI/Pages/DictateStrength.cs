// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The clean-up strength (round 11, after Wispr's and Superwhisper's levels shown as examples), on Dictate's page (WO-194;
/// Style's AI clean-up before): the four strengths side by side, and what the chosen one does in a line. What it does to one
/// sentence, said and inserted, the words it drops struck through in grey as History shows a change, is <see cref="Sample"/>,
/// which the page has at its top (WO-201). The strength's one home
/// (WO-98): Style, AI providers and Dictate's row show it, and Apps can override it. The sentences are fixed pairs
/// (<see cref="UiLines"/>), not a model's output. macOS: <c>DictateStrength</c>.
/// </summary>
internal sealed class DictateStrength : UserControl
{
    private static readonly PolishStrength[] Strengths = PolishStrengths.All;

    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SegmentedChoice _selector;
    /// <summary>
    /// The line and the finished sentence at every strength in one place, only the chosen one seen, so the card keeps its
    /// height as the strength changes (WO-180).
    /// </summary>
    private readonly TextBlock[] _lines = new TextBlock[Strengths.Length];
    private readonly TextBlock[] _results = new TextBlock[Strengths.Length];
    private readonly TextBlock _raw = Ui.Text("", TextRole.RowTitle, Sheet.SecondaryBrush, wrap: true);
    private PolishStrength? _shown;

    public DictateStrength()
    {
        IsTabStop = false;
        var title = Ui.Text(UiLines.StrengthTitle, TextRole.RowTitle, Sheet.PrimaryBrush);
        title.VerticalAlignment = VerticalAlignment.Center;
        var head = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Space.XS,
            Children = { title, new HelpTip(StrengthText.Help, UiLines.StrengthTitle) },
        };
        _selector = new SegmentedChoice(Strengths.Select(s => s.DisplayName()).ToList(),
            Math.Max(0, Array.IndexOf(Strengths, _settings.PolishStrength)), L("用 AI 整理文字", "Clean up with AI"))
        {
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        for (var i = 0; i < Strengths.Length; i++)
        {
            _lines[i] = Ui.Text(StrengthText.Line(Strengths[i]), TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
            _results[i] = Ui.Text(StrengthText.Result(Strengths[i]), TextRole.Reading, Sheet.PrimaryBrush, wrap: true);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_results[i], StrengthText.Line(Strengths[i]));
        }
        var line = new Grid();
        foreach (var text in _lines) line.Children.Add(text);
        Refresh();
        _selector.SelectionChanged = index =>
        {
            if (index < 0 || index >= Strengths.Length) return;
            var strength = Strengths[index];
            Show(strength);
            if (strength != _settings.PolishStrength) _settings.PolishStrength = strength;
        };
        Content = new StackPanel
        {
            Spacing = Space.M, Padding = new Thickness(0, Space.M, 0, Space.M),
            Children = { head, _selector, line },
        };
        var results = new Grid();
        foreach (var text in _results) results.Children.Add(text);
        Sample = new ModeSampleView(_raw, results);
    }

    /// <summary>The sentence as said, and as the chosen strength writes it.</summary>
    public ModeSampleView Sample { get; }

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
        StrengthText.Before(_raw, strength);
        for (var i = 0; i < Strengths.Length; i++)
        {
            var shown = Strengths[i] == strength;
            foreach (var text in new[] { _lines[i], _results[i] })
            {
                text.Opacity = shown ? 1 : 0;
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(text, shown
                    ? Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Content
                    : Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            }
        }
    }
}
