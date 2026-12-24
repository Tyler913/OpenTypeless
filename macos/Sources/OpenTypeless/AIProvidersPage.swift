// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - AI providers

/// AI providers (WO-100), the Models and Providers pages as one, since each pointed at the other: at its top the month's
/// spend, which lands on Spending (WO-107, `SpendSummaryLine`), with Add provider at the line's end; the two steps
/// (speech to text, clean-up: `ModelsPage`, under the banner where a missing key is pasted), then Providers
/// (`ProvidersPage`: yours, and More providers folded), then Spending, which covers the whole pipeline: four sections
/// (WO-181). One column (WO-101, `SettingsPage.Layout.single`), its bounded lists at full width; Add provider
/// opens More providers. A Fix or search result for either part lands here. As Windows' `AIProvidersPage`.
struct AIProvidersPage: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    let controller: SessionController
    /// The providers part's state, here so Add provider at the top and the list share it.
    @StateObject private var providers = ProvidersModel()

    var body: some View {
        PageScaffold(page: .ai) {
            // The page's own line under the tabs (WO-217): what this month cost and whether a limit is set, landing on
            // Spending (WO-107), and Add provider with the "?" at its end.
            HStack(spacing: Space.s) {
                SpendSummaryLine(settings: settings, navigation: navigation)
                Spacer(minLength: Space.m)
                HelpTip(text: ProvidersPage.help, topic: SettingsPage.ai.title)
                ProvidersAddButton(settings: settings, model: providers, navigation: navigation)
            }
            ModelsPage(settings: settings, navigation: navigation, controller: controller)
            ProvidersPage(settings: settings, navigation: navigation, model: providers)
            SpendLimitSection(settings: settings)
        }
    }
}
