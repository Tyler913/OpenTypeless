// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace OpenTypeless.UI;

/// <summary>
/// AI providers' stage (4.4): the two steps a dictation goes through, as two plain rows in one panel with a hairline
/// between them, each with its model, its provider and Change (was a diagram, voice → model → model → cursor). As macOS'
/// <c>ModelFlow</c>.
/// </summary>
internal sealed class PipelineStage : UserControl
{
    public PipelineStage(ModelCard speech, ModelCard cleanUp)
    {
        IsTabStop = false;
        var line = new Rectangle { Height = 1, Fill = Sheet.HairlineBrush, IsHitTestVisible = false };
        AutomationProperties.SetAccessibilityView(line, AccessibilityView.Raw);
        Content = new Border
        {
            Background = Sheet.PanelBrush,
            BorderBrush = Sheet.PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Sheet.PanelRadius),
            Padding = new Thickness(Sheet.PanelInset, 0, Sheet.PanelInset, 0),
            Child = new StackPanel { Children = { speech, line, cleanUp } },
        };
    }
}

/// <summary>
/// A step on <see cref="PipelineStage"/> as a row: its name, its model and provider in the secondary colour (a warning sign
/// while the provider has no key), and Change at its end. A landing on the step's Model lights it (<see cref="Land"/>).
/// </summary>
internal sealed class ModelCard : UserControl
{
    private readonly TextBlock _step = Ui.Text("", TextRole.RowTitle, Sheet.PrimaryBrush);
    private readonly TextBlock _line = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
    private readonly FontIcon _warning = Ui.Icon(Glyphs.Warning, IconSize.Small, Brand.WarningBrush, filled: true);
    private readonly ModelChip _change;
    private readonly Grid _box;
    private LandingHighlight? _highlight;

    public ModelCard(ModelChip change)
    {
        IsTabStop = false;
        _change = change;
        _step.MaxLines = 1;
        _step.VerticalAlignment = VerticalAlignment.Center;
        _line.MaxLines = 1;
        _line.TextTrimming = TextTrimming.CharacterEllipsis;
        _line.VerticalAlignment = VerticalAlignment.Center;
        _warning.VerticalAlignment = VerticalAlignment.Center;
        _warning.Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(_warning, L("需要 Key", "Needs a key"));
        ToolTipService.SetToolTip(_warning, L("需要 Key", "Needs a key"));
        change.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_warning, 1);
        Grid.SetColumn(_line, 2);
        Grid.SetColumn(change, 3);
        var row = new Grid
        {
            ColumnSpacing = Space.M,
            MinHeight = 44,
            Padding = new Thickness(0, Space.S, 0, Space.S),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { _step, _warning, _line, change },
        };
        _box = new Grid { Children = { row } };
        Content = _box;
    }

    /// <param name="step">The step's name.</param>
    /// <param name="name">The model's short name.</param>
    /// <param name="provider">The step's provider, or what it does instead; empty: the name alone.</param>
    /// <param name="whole">The model's whole ID, for the line's tooltip.</param>
    /// <param name="missingKey">The provider has no key yet: a warning sign before the model.</param>
    /// <param name="changes">Whether there's a model to change here (not with on-device recognition).</param>
    public void Show(string step, string name, string provider, string? whole = null, bool missingKey = false, bool changes = true)
    {
        _step.Text = step;
        _line.Text = provider.Length == 0 ? name : name + L("（", " (") + provider + L("）", ")");
        ToolTipService.SetToolTip(_line, string.IsNullOrEmpty(whole) ? null : whole);
        _warning.Visibility = missingKey ? Visibility.Visible : Visibility.Collapsed;
        _change.Visibility = changes ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Lights the row with the soft selection, as a landed row is.</summary>
    public void Land(bool hold)
    {
        if (_highlight == null)
        {
            _highlight = new LandingHighlight(new Thickness(-Space.S, 0, -Space.S, 0), Card.Radius);
            _box.Children.Insert(0, _highlight.Fill);
        }
        _highlight.Light(hold);
    }
}
