// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The clean-up strength (round 11, after Wispr's and Superwhisper's levels shown as examples), on Dictate's page (WO-194;
/// Style's AI clean-up before): the four strengths side by side, what the chosen one does in a line, and what it does to one
/// sentence, said and inserted, the words it drops struck through in grey as History shows a change. The strength's one home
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
            Children = { head, _selector, line, Example() },
        };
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

    /// <summary>The sentence before and after.</summary>
    private Grid Example()
    {
        var after = new Grid();
        foreach (var text in _results) after.Children.Add(text);
        var beforeLabel = Ui.Text(L("原话", "Before"), TextRole.Detail, Sheet.SecondaryBrush);
        var afterLabel = Ui.Text(L("整理后", "After"), TextRole.Detail, Sheet.SecondaryBrush);
        Grid.SetColumn(_raw, 1);
        Grid.SetRow(afterLabel, 1);
        Grid.SetRow(after, 1);
        Grid.SetColumn(after, 1);
        // The labels on the sentences' first baselines (the sentences are in a larger size), as macOS.
        void AlignLabels()
        {
            Ui.AlignFirstBaseline(beforeLabel, _raw);
            Ui.AlignFirstBaseline(afterLabel, _results[0]);
        }
        _raw.SizeChanged += (_, _) => AlignLabels();
        after.SizeChanged += (_, _) => AlignLabels();
        beforeLabel.SizeChanged += (_, _) => AlignLabels();
        afterLabel.SizeChanged += (_, _) => AlignLabels();
        return new Grid
        {
            ColumnSpacing = Space.M,
            RowSpacing = Space.S,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
            RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } },
            Children = { beforeLabel, _raw, afterLabel, after },
        };
    }
}
