// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The clean-up strength (round 11, after Wispr's and Superwhisper's levels shown as examples), on Dictate's page under its stage
/// (WO-194, WO-216): the four strengths side by side, and what the chosen one does in a line. What it does to one sentence is what
/// the stage shows. The strength's one home (WO-98): Words › You, AI providers and Dictate's row in the list show it, and Apps can
/// override it. macOS: <c>DictateStrength</c>.
/// </summary>
internal sealed class DictateStrength : UserControl
{
    private static readonly PolishStrength[] Strengths = PolishStrengths.All;

    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SegmentedChoice _selector;
    /// <summary>The line at every strength in one place, only the chosen one seen, so the card keeps its height as the strength changes (WO-180).</summary>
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
        };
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
        Content = new StackPanel { Spacing = Space.S, Padding = new Thickness(0, Space.XS, 0, Space.XS), Children = { _selector, line } };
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
}
