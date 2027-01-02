// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - The way of a dictation (4.0)

/// AI providers' stage: the way from your voice to the cursor, with the two models it goes through on it, on one line at every
/// width: what gives way in a narrow window is the line between them, then the end of a long name. Each model is a button that
/// opens its picker. Two cards always. Windows: `PipelineStage`.
struct ModelFlow<Cards: View>: View {
    @ViewBuilder var cards: Cards

    var body: some View {
        ModelFlowLayout {
            FlowVoice().flowEnd(L("你的声音", "Your voice"))
            FlowCaret().flowEnd(L("光标处", "At the cursor"))
            cards
            FlowLine(from: Brand.voiceFill, to: FlowLine.plain)
            FlowLine(from: FlowLine.plain, to: FlowLine.plain)
            FlowLine(from: FlowLine.plain, to: Brand.caret)
        }
        .padding(Sheet.panelInset)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background { StageWash().clipShape(RoundedRectangle(cornerRadius: Sheet.panelRadius, style: .continuous)) }
        .background { CardSurface() }
        .accessibilityElement(children: .contain)
    }
}

private extension View {
    /// An end of the way: a mark that says by itself what it is, its name in the tooltip and for VoiceOver.
    func flowEnd(_ label: String) -> some View {
        contentShape(Rectangle())
            .help(label)
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(label)
    }
}

/// The logo's voice bars, in amber.
private struct FlowVoice: View {
    private static let bars: [CGFloat] = [13, 26, 17]

    var body: some View {
        HStack(spacing: 3) { // spacing-exempt: a glyph, not a layout
            ForEach(Self.bars, id: \.self) { height in
                Capsule().fill(Brand.voiceFill).frame(width: 5, height: height)
            }
        }
    }
}

/// The logo's text cursor, in crimson.
private struct FlowCaret: View {
    var body: some View {
        ZStack {
            Rectangle().frame(width: 4, height: 24)
            VStack(spacing: 0) {
                Capsule().frame(width: 12, height: 4)
                Spacer(minLength: 0)
                Capsule().frame(width: 12, height: 4)
            }
        }
        .foregroundStyle(Brand.caret)
        .frame(width: 12, height: 26)
    }
}

/// A stretch of the way: it leaves the voice in its amber and comes to the cursor in its crimson.
private struct FlowLine: View {
    let from: Color
    let to: Color

    static let plain = Color.primary.opacity(0.16)

    var body: some View {
        Capsule()
            .fill(LinearGradient(colors: [from, to], startPoint: .leading, endPoint: .trailing))
            .frame(height: 2)
            .accessibilityHidden(true)
    }
}

/// Seven views: the two ends, the two cards and the three lines between them, on one line. The cards are as wide as each other,
/// at most `cardMax`, and the lines share the rest, at least `lineMin` each.
private struct ModelFlowLayout: Layout {
    private static let cardMax: CGFloat = 312
    private static let lineMin: CGFloat = 12
    private static let gap = Space.s

    private struct Measured {
        var ends: [CGSize] = []
        var card: CGFloat = 0
        var line: CGFloat = 0
        var height: CGFloat = 0
    }

    private func measure(_ width: CGFloat, _ subviews: Subviews) -> Measured {
        var measured = Measured()
        measured.ends = [subviews[0], subviews[1]].map { $0.sizeThatFits(.unspecified) }
        // What's left beside the two ends and the gaps round the three lines.
        let room = width - measured.ends[0].width - measured.ends[1].width - 6 * Self.gap
        measured.card = max(0, min(Self.cardMax, ((room - 3 * Self.lineMin) / 2).rounded(.down)))
        measured.line = max(0, (room - 2 * measured.card) / 3)
        let offered = ProposedViewSize(width: measured.card, height: nil)
        // One height for the two, so their edges stand on one line.
        measured.height = [subviews[2], subviews[3]].map { $0.sizeThatFits(offered).height }.max() ?? 0
        return measured
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width.flatMap { $0.isFinite ? $0 : nil } ?? Sheet.columnMax
        guard subviews.count == 7 else { return CGSize(width: width, height: 0) }
        let measured = measure(width, subviews)
        return CGSize(width: width, height: max(measured.height, measured.ends[0].height, measured.ends[1].height))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == 7 else { return }
        let measured = measure(bounds.width, subviews)
        var x = bounds.minX
        func place(_ index: Int, _ size: CGSize) {
            subviews[index].place(at: CGPoint(x: x, y: bounds.midY), anchor: .leading, proposal: ProposedViewSize(size))
            x += size.width + Self.gap
        }
        let card = CGSize(width: measured.card, height: measured.height)
        let line = CGSize(width: measured.line, height: 2)
        place(0, measured.ends[0])
        place(4, line)
        place(2, card)
        place(5, line)
        place(3, card)
        place(6, line)
        place(1, measured.ends[1])
    }
}

/// A model on the way: its mark, its short name, and its step with its provider under it, or the step alone where there's no room
/// for both. All of it is the button that opens `picker`; without one (`FlowCard(…)` on this Mac's own recognition) there's
/// nothing to choose. What search calls Model in the step's section lands here.
struct FlowCard<Mark: View, Picker: View>: View {
    /// The step's section in the settings index, and the row in it; nil: nothing lands here.
    let section: String
    var row: String? = nil
    let name: String
    /// Who runs the step; nil: the step alone says it.
    var provider: String? = nil
    /// The model's whole ID, and what else there is to know of it: the tooltip's.
    var help: String? = nil
    /// What VoiceOver says is chosen.
    var value = ""
    @ViewBuilder var mark: Mark
    /// What a click opens, told how to close it.
    @ViewBuilder var picker: (_ close: @escaping () -> Void) -> Picker
    @State private var open = false
    @Environment(\.settingsLanding) private var landing

    private var landsHere: Bool {
        row != nil && landing?.anchor.row == row && landing?.anchor.section == section
    }

    var body: some View {
        Group {
            if Picker.self == EmptyView.self {
                face(opens: false)
                    .background(FlowCardGround(fill: Sheet.controlFill))
                    .help(help ?? name)
                    .accessibilityElement(children: .combine)
            } else {
                Button { open.toggle() } label: { face(opens: true) }
                    .buttonStyle(FlowCardButtonStyle(isOpen: open))
                    .help(help ?? name)
                    .accessibilityLabel("\(section), \(L("模型", "Model"))")
                    .accessibilityValue(value)
                    .accessibilityHint(L("选择服务商和模型", "Choose the provider and the model"))
                    .popover(isPresented: $open, arrowEdge: .bottom) { picker { open = false } }
            }
        }
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))
    }

    private func face(opens: Bool) -> some View {
        HStack(spacing: Space.s) {
            mark
            VStack(alignment: .leading, spacing: 0) {
                Text(name)
                    .textStyle(.rowTitle)
                    .foregroundStyle(Sheet.primary)
                    .lineLimit(1)
                    .truncationMode(.middle)
                if let provider {
                    ViewThatFits(in: .horizontal) {
                        // Not shown where it's too long, so it's never seen cut.
                        line("\(section)\u{00A0}· \(provider)", gives: true)
                        line(section)
                    }
                } else {
                    line(section)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            if opens {
                Image(systemName: "chevron.down")
                    .font(.icon(IconSize.small, weight: .semibold))
                    .imageScale(.small)
                    .foregroundStyle(Sheet.secondary)
                    .accessibilityHidden(true)
            }
        }
        .padding(.leading, Space.m)
        .padding(.trailing, Space.s)
        .frame(maxWidth: .infinity, minHeight: 56, maxHeight: .infinity)
        .contentShape(Rectangle())
    }

    private func line(_ text: String, gives: Bool = false) -> some View {
        Text(text)
            .textStyle(.detail)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(1)
            .fitProbe(text, .detail, expected: gives)
    }
}

extension FlowCard where Picker == EmptyView {
    init(section: String, name: String, @ViewBuilder mark: () -> Mark) {
        self.init(section: section, name: name, mark: mark, picker: { _ in EmptyView() })
    }
}

private struct FlowCardGround: View {
    let fill: Color

    var body: some View {
        RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(fill)
    }
}

/// A model's button: the sheet's control fill, stronger under the pointer and while its picker is open.
private struct FlowCardButtonStyle: ButtonStyle {
    let isOpen: Bool

    func makeBody(configuration: Configuration) -> some View {
        FlowCardBody(configuration: configuration, isOpen: isOpen)
    }

    private struct FlowCardBody: View {
        let configuration: Configuration
        let isOpen: Bool
        @State private var hovering = false

        var body: some View {
            configuration.label
                .background(FlowCardGround(fill: hovering || isOpen || configuration.isPressed ? Sheet.controlFillHover : Sheet.controlFill))
                .onHover { hovering = $0 }
        }
    }
}
