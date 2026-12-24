// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// AI providers (WO-100), the Models and Providers pages as one, since each pointed at the other: at its top
/// the month's spend, which lands on Spending (WO-107, <see cref="SpendLine"/>), with Add provider at the line's end; the two steps (speech to text,
/// clean-up: <see cref="ModelsPage"/>, over them the keys they miss, each pasted there, WO-181), then Providers
/// (<see cref="ProvidersPage"/>: yours, and the rest folded under More providers), then Spending, which covers the whole
/// pipeline. One column (WO-101, <see cref="PageLayout.Single"/>), its bounded lists
/// at full width; Add provider opens More providers, as macOS' <c>AIProvidersPage</c>. A Fix, Add key or search result for
/// either part lands here: each part opens what hides its row first (<see cref="PageBase.RevealPart"/>).
/// </summary>
public sealed class AIProvidersPage : PageBase
{
    private readonly SettingsWindow _window;
    private readonly ModelsPage _models;
    private readonly ProvidersPage _providers;
    private readonly AppSettings _settings = AppSettings.Shared;
    /// <summary>Where the spend line goes, empty before the first priced dictation.</summary>
    private readonly ContentControl _spend = new() { HorizontalContentAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private string? _spendShown;

    public AIProvidersPage(SettingsWindow window, SessionController controller) : base(SettingsPage.AI)
    {
        _window = window;
        _models = new ModelsPage(window, controller);
        _providers = new ProvidersPage(window);
        // The page's own line under the tabs (WO-217): the spend, and at its end the providers' "?" and Add provider.
        var help = new HelpTip(ProvidersPage.Help, SettingsPage.AI.Title()) { VerticalAlignment = VerticalAlignment.Center };
        var add = new ContentControl { Content = _providers.DetachAccessory(), VerticalAlignment = VerticalAlignment.Center, IsTabStop = false };
        Grid.SetColumn(help, 1);
        Grid.SetColumn(add, 2);
        Body.Children.Add(new Grid
        {
            ColumnSpacing = Space.S,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { _spend, help, add },
        });
        Body.Children.Add(_models);
        Body.Children.Add(_providers);
        Body.Children.Add(_models.Closing);
        RefreshSpend();
        UsageStore.Shared.Changed += OnUsageChanged;
        _settings.PropertyChanged += OnSettingsChanged;
    }

    /// <summary>A Fix for a provider without a key lands on the banner that asks for it, not on the provider's row (WO-181).</summary>
    protected override bool LandOnOwn(SettingsAnchor anchor, double? offset) => anchor.Row == null && _models.LandOnMissingKey(anchor.Section);

    protected override bool RevealForLanding(string section, string? row) =>
        _models.RevealPart(section, row) || _providers.RevealPart(section, row);

    protected override void OnClosed()
    {
        UsageStore.Shared.Changed -= OnUsageChanged;
        _settings.PropertyChanged -= OnSettingsChanged;
        _models.Close();
        _providers.Close();
    }

    /// <summary>The usage changed (from any thread): the line follows.</summary>
    private void OnUsageChanged() => DispatcherQueue.TryEnqueue(RefreshSpend);

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(AppSettings.SpendLimitEnabled) or nameof(AppSettings.MonthlySpendLimit))
        {
            DispatcherQueue.TryEnqueue(RefreshSpend);
        }
    }

    /// <summary>
    /// "This month $0.41 · No limit ›", or "This month · Limit $5, $0.41 used ›" while a limit is set (WO-107): a link
    /// that lands on Spending. The month's figure is Home's "This month" (<see cref="UsageStore"/>'s ledger). Not shown
    /// before the first priced dictation. Drawn again only when its text changes. As macOS' <c>SpendSummaryLine</c>.
    /// </summary>
    private void RefreshSpend()
    {
        var ledger = UsageStore.Shared.Ledger;
        var text = ledger.Totals().Cost > 0 ? SpendLine(ledger.Month(UsageStore.Today).Cost, _settings.ActiveSpendLimit) : null;
        if (text == _spendShown) return;
        _spendShown = text;
        _spend.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        if (text == null)
        {
            _spend.Content = null;
            return;
        }
        // Its text on the column's edge (the link's hit area reaches 4 past it).
        var link = Sheet.Link(text, () => _window.Land(new SettingsAnchor(SettingsPage.AI, L("花费", "Spending"))));
        var hint = L("查看花费和每月上限", "See the spending and the monthly limit");
        ToolTipService.SetToolTip(link, hint);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(link, hint);
        _spend.Content = link;
    }

    internal static string SpendLine(double month, double? limit)
    {
        var spent = UsageFormat.Spend(month);
        if (limit is not { } cap) return L($"本月 {spent} · 未设上限 ›", $"This month {spent} · No limit ›");
        var capText = UsageFormat.Spend(cap);
        return L($"本月 · 上限 {capText}，已用 {spent} ›", $"This month · Limit {capText}, {spent} used ›");
    }
}
