// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - How it runs (4.0, WO-218a)

/// "How it runs": a card of settings rows, two and two beside each other in a card at least `StageLayout.sideBySideFrom` wide,
/// one under the other in a narrower one (`RunsLayout`). Between two lines each row has its own hairline, so the gap between the
/// columns stays open; a `wide` row's runs across. A row left without a second one takes the line. The rows are what a
/// `CardSection` takes, so a search result lands on them as before; leave the `CardDivider`s out. Windows: `RunsCard`.
///
///     RunsCard(landingSection: mode.title) {
///         RunsRow { CardRow(title: L("按键", "Key")) { key } }
///         RunsRow { CardRow(title: L("模型", "Model")) { model } }
///         RunsRow(wide: true) { ModeAppsRow(settings: settings, mode: mode) { self.openApps() } }
///     }
struct RunsCard<Rows: View>: View {
    var title: String = ModePageText.runs
    var help: String? = nil
    /// The section name its rows are landed on under, when it isn't the title.
    var landingSection: String? = nil
    @ViewBuilder var rows: Rows

    var body: some View {
        CardSection(title: title, help: help, landingSection: landingSection) {
            RunsLines { rows }
                // Every row has a hairline on its top edge; the first line's stand 1 pt over the rows' top, cut off here. The
                // sides and the foot aren't cut: a landing's fill reaches past a row.
                .mask {
                    Rectangle().padding(EdgeInsets(top: 0, leading: -Sheet.panelInset, bottom: -Space.xs, trailing: -Sheet.panelInset))
                }
        }
    }
}

/// A row of a `RunsCard`: a `CardRow`, or anything else (a row with a note under it: put both in a `VStack(spacing: 0)`).
/// `wide`: on a line of its own, as on every other card (4.10: two side by side, one with a second line and one without,
/// never lined up); off, beside the next such row where there's room.
struct RunsRow<Content: View>: View {
    var wide = true
    @ViewBuilder var content: Content

    var body: some View {
        VStack(spacing: 0) {
            SheetHairline()
            VStack(alignment: .leading, spacing: 0) { content }
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
        }
        .layoutValue(key: RunsWide.self, value: wide)
    }
}

private struct RunsWide: LayoutValueKey {
    static let defaultValue = false
}

/// The rows on their lines (`RunsLayout.lines`), `StageLayout.gap` between two of them; the two are as tall as the taller.
private struct RunsLines: Layout {
    /// The first line's hairline, over the rows' top.
    private static let hidden: CGFloat = 1

    private struct Placed {
        var frames: [(index: Int, frame: CGRect)] = []
        var height: CGFloat = 0
    }

    private func placed(_ subviews: Subviews, width: CGFloat) -> Placed {
        let gap = CGFloat(StageLayout.gap)
        var result = Placed(frames: [], height: -Self.hidden)
        for line in RunsLayout.lines(wide: subviews.map { $0[RunsWide.self] }, content: Double(width)) {
            let column = line.count == 2 ? max(0, (width - gap) / 2) : width
            let tall = line.map { subviews[$0].sizeThatFits(ProposedViewSize(width: column, height: nil)).height }.max() ?? 0
            for (place, index) in line.enumerated() {
                let x = CGFloat(place) * (column + gap)
                result.frames.append((index: index, frame: CGRect(x: x, y: result.height, width: column, height: tall)))
            }
            result.height += tall
        }
        result.height = max(0, result.height)
        return result
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width.flatMap { $0.isFinite ? max(0, $0) : nil } ?? Sheet.singleColumnMax
        return CGSize(width: width, height: placed(subviews, width: width).height)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        for item in placed(subviews, width: bounds.width).frames {
            subviews[item.index].place(at: CGPoint(x: bounds.minX + item.frame.minX, y: bounds.minY + item.frame.minY),
                                       anchor: .topLeading,
                                       proposal: ProposedViewSize(width: item.frame.width, height: item.frame.height))
        }
    }
}
