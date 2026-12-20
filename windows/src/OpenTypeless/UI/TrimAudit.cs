using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace OpenTypeless.UI;

/// <summary>
/// Texts that are meant to be cut off (WO-72): a dictation's preview in a list (Home's and the panel's Recent rows,
/// History's rows, the HUD's live preview) shows the start of something far longer. The snapshot run's
/// <c>trimmed.txt</c> writes those with a third column, <c>expected</c>, and run_snapshots.py lists them apart, so the
/// dozens of previews per scenario no longer hide the trims nobody meant. The mark is an attached property, so it lives
/// on the text block itself and costs nothing outside a snapshot run.
/// </summary>
public static class TrimAudit
{
    public static readonly DependencyProperty ExpectedProperty =
        DependencyProperty.RegisterAttached("Expected", typeof(bool), typeof(TrimAudit), new PropertyMetadata(false));

    /// <summary>Marks <paramref name="block"/> as meant to be cut off, and returns it.</summary>
    public static TextBlock Expected(TextBlock block)
    {
        block.SetValue(ExpectedProperty, true);
        return block;
    }

    /// <summary>Whether <paramref name="block"/> is meant to be cut off (<see cref="Expected"/>).</summary>
    public static bool IsExpected(TextBlock block) => block.GetValue(ExpectedProperty) is true;
}
