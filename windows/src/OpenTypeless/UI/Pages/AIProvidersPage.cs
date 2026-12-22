// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using OpenTypeless.Session;

namespace OpenTypeless.UI;

/// <summary>
/// AI providers (WO-100), the Models and Providers pages as one, since each pointed at the other: the two steps on top
/// (speech to text, clean-up: <see cref="ModelsPage"/>), then your providers and Add a provider (<see cref="ProvidersPage"/>),
/// then Spending, which covers the whole pipeline. One column (WO-101, <see cref="PageLayout.Single"/>), its bounded lists
/// at full width; Add provider at the title's end, as macOS' <c>AIProvidersPage</c>. A Fix, Add key or search result for
/// either part lands here: each part opens what hides its row first (<see cref="PageBase.RevealPart"/>).
/// </summary>
public sealed class AIProvidersPage : PageBase
{
    private readonly ModelsPage _models;
    private readonly ProvidersPage _providers;

    public AIProvidersPage(SettingsWindow window, SessionController controller) : base(SettingsPage.AI, help: ProvidersPage.Help)
    {
        _models = new ModelsPage(window, controller);
        _providers = new ProvidersPage(window);
        Body.Children.Add(_models);
        Body.Children.Add(_providers);
        Body.Children.Add(_models.Closing);
        Accessory = _providers.DetachAccessory();
    }

    protected override bool RevealForLanding(string section, string? row) =>
        _models.RevealPart(section, row) || _providers.RevealPart(section, row);

    protected override void OnClosed()
    {
        _models.Close();
        _providers.Close();
    }
}
