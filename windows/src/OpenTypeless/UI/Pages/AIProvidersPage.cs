// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using OpenTypeless.Session;

namespace OpenTypeless.UI;

/// <summary>
/// AI providers (WO-100; laid out by 4.0, WO-218): the stage with the way your voice takes and the keys its steps miss over it
/// (<see cref="ModelsPage"/>), then the two steps beside each other, and under them Providers (<see cref="ProvidersPage"/>)
/// beside Spending. In one column speech to text, clean-up, Providers, Spending. A Fix, Add key or search result for either
/// part lands here: each part opens what hides its row first (<see cref="PageBase.RevealPart"/>). As macOS'
/// <c>AIProvidersPage</c>.
/// </summary>
public sealed class AIProvidersPage : PageBase
{
    private readonly ModelsPage _models;
    private readonly ProvidersPage _providers;

    public AIProvidersPage(SettingsWindow window, SessionController controller) : base(SettingsPage.AI)
    {
        _models = new ModelsPage(window, controller);
        _providers = new ProvidersPage(window);
        Body.Children.Add(_models);
        var columns = new SheetColumns { EvensFirst = true };
        columns.Left.Add(_models.Speech);
        columns.Right.Add(_models.CleanUp);
        columns.Last.Add(_providers);
        columns.Last.Add(_models.Spending);
        columns.StaysInLeftColumn(_providers);
        columns.StaysInRightColumn(_models.Spending);
        UseColumns(columns);
    }

    /// <summary>
    /// A Fix for a provider without a key lands on the banner that asks for it, not on the provider's row (WO-181), a step's Model
    /// on its card of the stage, and a row of 3.x on the one that has it now.
    /// </summary>
    protected override bool LandOnOwn(SettingsAnchor anchor, double? offset)
    {
        if (anchor.Row == null) return _models.LandOnMissingKey(anchor.Section);
        if (_models.LandOnModel(anchor.Section, anchor.Row, hold: UISnapshots.Active)) return true;
        var row = ModelsPage.RowNow(anchor.Section, ProvidersPage.RowNow(anchor.Section, anchor.Row));
        if (row == anchor.Row) return false;
        Land(anchor with { Row = row }, UISnapshots.Active, offset);
        return true;
    }

    protected override bool RevealForLanding(string section, string? row) =>
        _models.RevealPart(section, row) || _providers.RevealPart(section, row);

    protected override void OnClosed()
    {
        _models.Close();
        _providers.Close();
    }
}
