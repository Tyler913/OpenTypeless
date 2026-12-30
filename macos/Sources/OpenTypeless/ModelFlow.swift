// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - The two steps (4.4)

/// AI providers' stage: the two steps a dictation goes through, as two plain rows in one panel, each with its model, its
/// provider and Change (4.4: was a diagram, voice → model → model → cursor, which read as generated). Windows:
/// `PipelineStage`.
struct ModelFlow<Speech: View, CleanUp: View>: View {
    @ViewBuilder var speech: Speech
    @ViewBuilder var cleanUp: CleanUp

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            speech
            SheetHairline()
            cleanUp
        }
        .padding(.horizontal, Sheet.panelInset)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background { CardSurface() }
        .accessibilityElement(children: .contain)
    }
}

/// A step as a row: its name, then its model and provider in the secondary colour, a warning sign while the provider has
/// no key, and Change. What search calls Model in the step's section lands here.
struct FlowCard<Trailing: View>: View {
    /// The step's section in the settings index, and the row in it; nil: nothing lands here.
    let section: String
    var row: String? = nil
    let name: String
    let detail: String
    var help: String? = nil
    /// The step's provider has no key yet (`MissingKeysBanner` above asks for it).
    var missingKey = false
    @ViewBuilder var trailing: Trailing
    @Environment(\.settingsLanding) private var landing

    private var landsHere: Bool {
        row != nil && landing?.anchor.row == row && landing?.anchor.section == section
    }

    var body: some View {
        HStack(spacing: Space.m) {
            Text(section)
                .textStyle(.rowTitle)
                .foregroundStyle(Sheet.primary)
                .lineLimit(1)
                .fixedSize()
            HStack(spacing: Space.xs) {
                if missingKey {
                    Image(systemName: "exclamationmark.triangle.fill")
                        .font(.icon(IconSize.small))
                        .foregroundStyle(Brand.warning)
                        .help(L("需要 Key", "Needs a key"))
                        .accessibilityLabel(L("需要 Key", "Needs a key"))
                }
                Text(detail.isEmpty ? name : name + L("（", " (") + detail + L("）", ")"))
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
                    .truncationMode(.middle)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .help([name, help].compactMap { $0 }.joined(separator: "\n\n"))
            trailing.fixedSize()
        }
        .padding(.vertical, Space.s)
        .frame(maxWidth: .infinity, minHeight: 44)
        .accessibilityElement(children: .contain)
        .accessibilityLabel(section)
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))
    }
}
