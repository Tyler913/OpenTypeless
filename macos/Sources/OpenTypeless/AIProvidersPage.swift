// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - AI providers

/// AI providers (WO-100), the Models and Providers pages as one, since each pointed at the other: under the title the
/// month's spend in a line that lands on Spending (WO-107, `SpendSummaryLine`), the two steps
/// (speech to text, clean-up: `ModelsPage`), then your providers and Add a provider (`ProvidersPage`, folded), then Spending,
/// which covers the whole pipeline. One column (WO-101, `SettingsPage.Layout.single`), its bounded lists at full width;
/// Add provider at the title's end. A Fix, Add key or search result for either part lands here. As Windows'
/// `AIProvidersPage`.
struct AIProvidersPage: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    let controller: SessionController
    /// The providers part's state, here so Add provider at the title and the list share it.
    @StateObject private var providers = ProvidersModel()

    var body: some View {
        PageScaffold(page: .ai, help: ProvidersPage.help) {
            ProvidersAddMenu(settings: settings, model: providers)
        } content: {
            // What this month cost and whether a limit is set, under the title, landing on Spending (WO-107).
            SpendSummaryLine(settings: settings, navigation: navigation)
            ModelsPage(settings: settings, navigation: navigation, controller: controller)
            ProvidersPage(settings: settings, navigation: navigation, model: providers)
            SpendLimitSection(settings: settings)
        }
    }
}
