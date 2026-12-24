// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The sides of a <see cref="Stage"/> with a sample as it stands (<see cref="ModeSamples"/>), inside a card that isn't its own: the
/// onboarding's example (WO-210), its two texts a size smaller than the stage's. A mode's pane has its sample in the stage that tries
/// it (<see cref="TryIt.ShowSample"/>). As macOS' <c>FixedModeSample</c>.
/// </summary>
internal sealed class FixedModeSample : Stage
{
    public FixedModeSample(string said, string got)
        : base(Ui.Text(said, TextRole.RowTitle, Sheet.SecondaryBrush, wrap: true), Ui.Text(got, TextRole.Reading, Sheet.PrimaryBrush, wrap: true), framed: false) { }
}
