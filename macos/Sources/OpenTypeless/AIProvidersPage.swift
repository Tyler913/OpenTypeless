// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - AI providers

/// AI providers (WO-100), the Models and Providers pages as one, since each pointed at the other: under the title the
/// month's spend in a line that lands on Spending (WO-107, `SpendSummaryLine`), the two steps
/// (speech to text, clean-up: `ModelsPage`, under the banner where a missing key is pasted), then Providers
/// (`ProvidersPage`: yours, and More providers folded), then Spending, which covers the whole pipeline: four sections
/// (WO-181). One column (WO-101, `SettingsPage.Layout.single`), its bounded lists at full width; Add provider at the
/// title's end opens More providers. A Fix or search result for either part lands here. As Windows' `AIProvidersPage`.
struct AIProvidersPage: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    let controller: SessionController
    /// The providers part's state, here so Add provider at the title and the list share it.
    @StateObject private var providers = ProvidersModel()

    var body: some View {
        PageScaffold(page: .ai, help: ProvidersPage.help) {
            ProvidersAddButton(settings: settings, model: providers, navigation: navigation)
        } content: {
            // What this month cost and whether a limit is set, under the title, landing on Spending (WO-107).
            SpendSummaryLine(settings: settings, navigation: navigation)
            ModelsPage(settings: settings, navigation: navigation, controller: controller)
            ProvidersPage(settings: settings, navigation: navigation, model: providers)
            SpendLimitSection(settings: settings)
        }
    }
}
