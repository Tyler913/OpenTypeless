// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - AI providers

/// AI providers (WO-100), the Models and Providers pages as one, since each pointed at the other. The two steps first: their
/// models on the stage, their settings beside each other under it (`ModelsPage`, with the banner where a missing key is
/// pasted over it); then Providers (`ProvidersPage`: yours, and Add provider with the rest folded) beside Spending, which
/// covers the whole pipeline. Each pair starts on one line where two columns fit, else one column (4.0). A Fix or search
/// result for either part lands here. As Windows' `AIProvidersPage`.
struct AIProvidersPage: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    let controller: SessionController
    /// The providers part's state, kept while the page is open.
    @StateObject private var providers = ProvidersModel()

    var body: some View {
        PageScaffold(page: .ai) {
            ModelsPage(settings: settings, navigation: navigation, controller: controller)
            SheetPairs {
                ProvidersPage(settings: settings, navigation: navigation, model: providers)
                SpendLimitSection(settings: settings)
            }
        }
    }
}
