// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - How it runs (4.0, WO-218a)

/// "How it runs": a card of settings rows, one under the other, a hairline between two of them. The rows are what a `CardSection`
/// takes, so a search result lands on them as on any section's; leave the `CardDivider`s out. Windows: `RunsCard`.
///
///     RunsCard(landingSection: mode.title) {
///         RunsRow { CardRow(title: L("按键", "Key")) { key } }
///         RunsRow { RunsValueRow(title: L("模型", "Model"), value: model) { self.openModels() } }
///     }
struct RunsCard<Rows: View>: View {
    var title: String = ModePageText.runs
    var help: String? = nil
    /// The section name its rows are landed on under, when it isn't the title.
    var landingSection: String? = nil
    @ViewBuilder var rows: Rows

    var body: some View {
        CardSection(title: title, help: help, landingSection: landingSection) {
            VStack(spacing: 0) { rows }
                .padding(.top, -1)
                // Every row has a hairline on its top edge; the first one's stands 1 pt over the rows' top, cut off here. The
                // sides and the foot aren't cut: a landing's fill reaches past a row.
                .mask {
                    Rectangle().padding(EdgeInsets(top: 0, leading: -Sheet.panelInset, bottom: -Space.xs, trailing: -Sheet.panelInset))
                }
        }
    }
}

/// A row of a `RunsCard`: a `CardRow`, or anything else (a row with a note under it: put both in a `VStack(spacing: 0)`).
struct RunsRow<Content: View>: View {
    @ViewBuilder var content: Content

    var body: some View {
        VStack(spacing: 0) {
            SheetHairline()
            VStack(alignment: .leading, spacing: 0) { content }
                .frame(maxWidth: .infinity, alignment: .leading)
        }
    }
}

/// A row of "How it runs" whose setting is chosen somewhere else, or from a list of its own: its title, its value at the end in
/// the secondary colour, and a chevron, to the right for another page, down for a list. The whole row is the button, as in System
/// Settings, so the values of the card end on one line. Where the two don't fit beside each other the value stands under the
/// title. Windows: `RunsValueRow`.
struct RunsValueRow: View {
    let title: String
    var value: String? = nil
    /// A name (a model's, the speaker's own), which may be cut at its end: the tooltip has it whole.
    var isName = false
    var tip: String? = nil
    var opensList = false
    let action: () -> Void
    @Environment(\.settingsLanding) private var landing
    @Environment(\.landingSection) private var section
    @State private var hovering = false

    private var landsHere: Bool { landing?.anchor.row == title && landing?.anchor.section == section }

    var body: some View {
        Button(action: action) {
            HStack(spacing: Space.s) {
                words
                Image(systemName: opensList ? "chevron.down" : "chevron.right")
                    .font(.icon(IconSize.small, weight: .semibold))
                    .imageScale(.small)
                    .foregroundStyle(Sheet.secondary)
                    .accessibilityHidden(true)
            }
            .padding(.vertical, RowMetrics.sheetVerticalPadding)
            .frame(maxWidth: .infinity, minHeight: RowMetrics.sheetMinHeight, alignment: .leading)
            .background {
                // Past the row's ends, as a landing's.
                RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
                    .fill(Sheet.controlFill)
                    .padding(.horizontal, -Space.s)
                    .opacity(hovering ? 0.6 : 0)
                    .animation(Motion.reduced ? nil : Motion.quick, value: hovering)
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .onHover { self.hovering = $0 }
        .help(tooltip)
        .accessibilityLabel(title)
        .accessibilityValue(value ?? "")
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))
    }

    private var tooltip: String {
        [isName ? value : nil, tip].compactMap { $0 }.joined(separator: "\n")
    }

    private var name: some View {
        Text(title)
            .textStyle(.rowTitle)
            .foregroundStyle(Sheet.primary)
            .lineLimit(1)
            .fitProbe(title, .rowTitle)
    }

    private func said(_ value: String) -> some View {
        Text(value)
            .textStyle(.rowTitle)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(1)
            .truncationMode(.tail)
            .fitProbe(value, .rowTitle, expected: isName)
    }

    @ViewBuilder private var words: some View {
        if let value {
            ViewThatFits(in: .horizontal) {
                HStack(alignment: .firstTextBaseline, spacing: 0) {
                    name
                    Spacer(minLength: Space.l)
                    said(value)
                }
                VStack(alignment: .leading, spacing: 0) {
                    name
                    said(value)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        } else {
            name.frame(maxWidth: .infinity, alignment: .leading)
        }
    }
}
