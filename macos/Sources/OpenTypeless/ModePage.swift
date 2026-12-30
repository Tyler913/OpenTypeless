// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - What the modes' panes share (WO-194, 4.0)

/// The name over how a mode runs (`RunsCard`).
enum ModePageText {
    static var runs: String { L("运行方式", "How it runs") }
}

/// The clean-up strength, on Dictate's pane where a mode of the speaker's own has its instruction: the four side by side, and
/// what the chosen one does in a line; the stage over it shows it on a sentence. The strength's one home (WO-98): Style, AI
/// providers and this mode's row show it, and Apps can override it. Windows: `DictateStrength`.
struct DictateStrength: View {
    @ObservedObject var settings: AppSettings
    @Environment(\.settingsLanding) private var landing

    var body: some View {
        CardSection(title: UiLines.strengthTitle, help: StrengthText.help, landingSection: HomeMode.dictate.title) {
            strength(settings.polishStrength)
                .padding(.vertical, Space.xs)
                .modifier(LandingTarget(landing: landsHere, scrollID: SettingsLanding.rowScrollID))
        }
        // Round 10: one control and its line need no panel; the title, the segments and the line stand on the page.
        .environment(\.bareSections, true)
    }

    /// Search's "Clean-up strength", and the ways here from Style and AI providers.
    private var landsHere: SettingsLanding? {
        guard let landing, landing.anchor.section == HomeMode.dictate.title,
              landing.anchor.row == UiLines.strengthTitle else { return nil }
        return landing
    }

    private func strength(_ strength: PolishStrength) -> some View {
        VStack(alignment: .leading, spacing: Space.s) {
            // The sheet's neutral segments (round 11a), not the system's green-filled ones.
            SheetSegmented(L("用 AI 整理文字", "Clean up with AI"), selection: $settings.polishStrength, options: PolishStrength.allCases) { $0.displayName }
            // As tall as the tallest of the four, so the card keeps its height as the strength changes (WO-180).
            ZStack(alignment: .topLeading) {
                ForEach(PolishStrength.allCases) { other in
                    line(other).hidden().accessibilityHidden(true)
                }
                line(strength)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private func line(_ strength: PolishStrength) -> some View {
        Text(StrengthText.line(strength))
            .textStyle(.detail)
            .foregroundStyle(Sheet.secondary)
            .fixedSize(horizontal: false, vertical: true)
    }
}

/// A setting that's set on another page: its value, as a button with a › that opens that page (AI providers' Strength row,
/// Style's Clean-up strength).
struct SetElsewhere: View {
    let title: String
    let value: String
    /// Where it's set, for the tooltip and VoiceOver.
    let place: String
    let open: () -> Void

    var body: some View {
        Button(action: open) {
            HStack(spacing: Space.xs) {
                Text(value)
                Image(systemName: "chevron.right")
                    .font(.icon(IconSize.small, weight: .semibold))
                    .imageScale(.small)
                    .foregroundStyle(Sheet.secondary)
                    .accessibilityHidden(true)
            }
        }
        .help(place)
        .accessibilityLabel(title)
        .accessibilityValue(value)
        .accessibilityHint(place)
    }
}
