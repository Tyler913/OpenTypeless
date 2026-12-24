// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - The way of a dictation (4.0)

/// AI providers' stage: the way from your voice to the cursor, with the two models it goes through as cards on it, each
/// with Change. Beside each other where the page has room, one under the other where it hasn't. Two cards always. Windows:
/// `ModelFlow`.
struct ModelFlow<Cards: View>: View {
    @ViewBuilder var cards: Cards

    var body: some View {
        ModelFlowLayout {
            FlowEnd(label: L("你的声音", "Your voice")) { FlowVoice() }
            FlowEnd(label: L("光标处", "At the cursor")) { Capsule().fill(Brand.caret).frame(width: 4, height: 26) }
            cards
            FlowLine()
            FlowLine()
            FlowLine()
        }
        .padding(.horizontal, Space.xl)
        .padding(.vertical, Space.xl)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background { StageWash().clipShape(RoundedRectangle(cornerRadius: Sheet.panelRadius, style: .continuous)) }
        .background { CardSurface() }
        .accessibilityElement(children: .contain)
    }
}

/// An end of the way: its mark, and its name under it.
private struct FlowEnd<Mark: View>: View {
    let label: String
    @ViewBuilder var mark: Mark

    var body: some View {
        VStack(spacing: Space.s) {
            mark.frame(height: 26).accessibilityHidden(true)
            Text(label)
                .textStyle(.detail)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .fixedSize()
                .fitProbe(label, .detail)
        }
        .accessibilityElement(children: .combine)
    }
}

/// The logo's voice bars, in amber.
private struct FlowVoice: View {
    private static let bars: [CGFloat] = [13, 25, 17]

    var body: some View {
        HStack(spacing: 3) { // spacing-exempt: a glyph, not a layout
            ForEach(Self.bars, id: \.self) { height in
                Capsule().fill(Brand.voiceFill).frame(width: 5, height: height)
            }
        }
    }
}

private struct FlowLine: View {
    var body: some View {
        Rectangle().fill(Sheet.hairline).frame(height: 1).accessibilityHidden(true)
    }
}

/// Seven views: the two ends, the two cards and the three lines between them. On one line the cards are as wide as each
/// other, at most `cardMax`, and the lines share the rest. Where the cards would be narrower than `cardMin`, the ends stand
/// at the two ends of a first line with one line between them, and the cards under it, one over the other.
private struct ModelFlowLayout: Layout {
    private static let cardMin: CGFloat = 260
    private static let cardMax: CGFloat = 312
    private static let lineMin: CGFloat = 16

    private struct Measured {
        var isWide = false
        var ends: [CGSize] = []
        var card: CGFloat = 0
        var cardHeights: [CGFloat] = []
        var height: CGFloat = 0
    }

    private func measure(_ width: CGFloat, _ subviews: Subviews) -> Measured {
        var measured = Measured()
        measured.ends = [subviews[0], subviews[1]].map { $0.sizeThatFits(.unspecified) }
        let ends = measured.ends[0].width + measured.ends[1].width
        let room = (width - ends - 3 * (Self.lineMin + 2 * Space.m)) / 2
        measured.isWide = room >= Self.cardMin
        measured.card = measured.isWide ? min(Self.cardMax, room.rounded(.down)) : width
        let offered = ProposedViewSize(width: measured.card, height: nil)
        measured.cardHeights = [subviews[2], subviews[3]].map { $0.sizeThatFits(offered).height }
        let end = max(measured.ends[0].height, measured.ends[1].height)
        let cards = measured.cardHeights
        if measured.isWide {
            // One height for the two, so their edges stand on one line.
            let tallest = max(cards[0], cards[1])
            measured.cardHeights = [tallest, tallest]
            measured.height = max(end, tallest)
        } else {
            measured.height = end + Space.l + cards[0] + Space.s + cards[1]
        }
        return measured
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width.flatMap { $0.isFinite ? $0 : nil } ?? Sheet.columnMax
        guard subviews.count == 7 else { return CGSize(width: width, height: 0) }
        return CGSize(width: width, height: measure(width, subviews).height)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == 7 else { return }
        let measured = measure(bounds.width, subviews)
        let first = measured.ends[0]
        let last = measured.ends[1]
        if measured.isWide {
            let line = max(0, (bounds.width - first.width - last.width - 2 * measured.card - 6 * Space.m) / 3)
            var x = bounds.minX
            place(subviews[0], x: x, y: bounds.midY, size: first)
            x += first.width + Space.m
            for index in 0..<2 {
                place(subviews[4 + index], x: x, y: bounds.midY, size: CGSize(width: line, height: 1))
                x += line + Space.m
                place(subviews[2 + index], x: x, y: bounds.midY, size: CGSize(width: measured.card, height: measured.cardHeights[index]))
                x += measured.card + Space.m
            }
            place(subviews[6], x: x, y: bounds.midY, size: CGSize(width: line, height: 1))
            place(subviews[1], x: bounds.maxX - last.width, y: bounds.midY, size: last)
        } else {
            let end = max(first.height, last.height)
            let middle = bounds.minY + end / 2
            place(subviews[0], x: bounds.minX, y: middle, size: first)
            place(subviews[1], x: bounds.maxX - last.width, y: middle, size: last)
            let line = max(0, bounds.width - first.width - last.width - 2 * Space.m)
            place(subviews[4], x: bounds.minX + first.width + Space.m, y: middle, size: CGSize(width: line, height: 1))
            // The other two have nothing to join here.
            for index in 5..<7 {
                place(subviews[index], x: bounds.minX, y: middle, size: .zero)
            }
            var y = bounds.minY + end + Space.l
            for index in 0..<2 {
                let height = measured.cardHeights[index]
                place(subviews[2 + index], x: bounds.minX, y: y + height / 2, size: CGSize(width: measured.card, height: height))
                y += height + Space.s
            }
        }
    }

    /// `y` is the view's middle.
    private func place(_ subview: LayoutSubview, x: CGFloat, y: CGFloat, size: CGSize) {
        subview.place(at: CGPoint(x: x, y: y), anchor: .leading, proposal: ProposedViewSize(size))
    }
}

/// A model on the way: its mark, its short name with its step and its provider under it, and Change. What search calls
/// Model in the step's section lands here.
struct FlowCard<Mark: View, Trailing: View>: View {
    /// The step's section in the settings index, and the row in it; nil: nothing lands here.
    let section: String
    var row: String? = nil
    let name: String
    let detail: String
    var help: String? = nil
    @ViewBuilder var mark: Mark
    @ViewBuilder var trailing: Trailing
    @Environment(\.settingsLanding) private var landing

    private var landsHere: Bool {
        row != nil && landing?.anchor.row == row && landing?.anchor.section == section
    }

    var body: some View {
        HStack(spacing: Space.m) {
            mark
            VStack(alignment: .leading, spacing: 0) {
                Text(name)
                    .textStyle(.rowTitle)
                    .foregroundStyle(Sheet.primary)
                    .lineLimit(1)
                    .truncationMode(.middle)
                Text(detail)
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                    .fitProbe(detail, .detail)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .help([name, help].compactMap { $0 }.joined(separator: "\n\n"))
            trailing.fixedSize()
        }
        .padding(.horizontal, Space.m)
        .padding(.vertical, Space.s)
        .frame(maxWidth: .infinity, minHeight: 64, maxHeight: .infinity)
        .background { CardSurface(radius: Radius.control + Space.xs) }
        .accessibilityElement(children: .contain)
        .accessibilityLabel(section)
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))
    }
}
