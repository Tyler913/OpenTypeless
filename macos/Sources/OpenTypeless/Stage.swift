// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - The stage (4.0, WO-218a)

/// The words over the stage's two sides.
enum StageLabel {
    static var said: String { L("你说的", "What you say") }
    static var got: String { L("你得到的", "What you get") }
    /// Edit selection's said side, which starts with the text selected.
    static var selected: String { L("选中的文字和你说的", "What you select and say") }
}

/// What was asked before what stands on the stage, and its answer (Ask's page): a line of its own over the two sides' words, so
/// each answer starts where its question does.
struct StageTurn: Equatable {
    let said: String
    let got: String
}

/// What the stage shows on its written side.
enum StageState: Equatable {
    /// Something that stands there by itself: a mode's sample, the newest dictation. No result's line, no actions.
    case sample
    /// A trial is under way: what stood there stays, dimmed, and the hint gives its place to a spinner.
    case running
    /// What came back, with its line ("gemini-3.1-flash-lite · 1.2 s · $0.0004") and what can be done with it.
    case result
    /// Nothing came back: why, in what's written's place.
    case error(String)
}

/// The app's one picture of what it does, the first thing on a page: what you say on the left and warm, what you get on the
/// right and clear. The voice's amber bars stand over what's said and the crimson caret over what's written, the app's own
/// marks in what they mean everywhere, and nothing else on the page is amber or crimson. The foot has the button and the
/// hint under what's said, the result's line and its actions under what's written. In a card narrower than
/// `StageLayout.sideBySideFrom` what's said stands over what's written, each with its own foot. It's a card of its own: don't
/// put it in a `CardSection`'s rows, but over them (`CardSection(lead:)`) or by itself. Windows: `Stage`.
///
/// A sample:
///
///     Stage { StageSaid(sample.said) } got: { StageText(sample.got) }
///
/// Try it, whose said side is a field:
///
///     Stage(state: trial.state, hint: L("改几个字再试", "Change a few words"), line: trial.line, note: trial.fault) {
///         StageField(text: $trial.text, label: L("在这里试试", "Try it here"))
///     } got: {
///         StageText(trial.text ?? sample.got, isStale: trial.isStale)
///     } button: {
///         Button(L("试一下", "Try it")) { self.run() }.buttonStyle(StageButtonStyle())
///     } actions: {
///         CopyResult(text: trial.answer)
///     }
struct Stage<Said: View, Got: View, Control: View, Actions: View>: View {
    let state: StageState
    /// False inside a card that isn't the stage's own (the onboarding's example): no card, no wash and no padding, the two
    /// sides one over the other and close, as the card's other lines.
    let framed: Bool
    let saidLabel: String
    let gotLabel: String
    /// A line beside the button: what to do with this. Nil: none.
    let hint: String?
    /// The result's line: what answered, how long it took, what it cost. Shown with a result, and dimmed while one runs.
    let line: String?
    /// What may be wrong with the result, under it with the warning triangle ("Check: 45 is missing").
    let note: String?
    /// The question and answer before this one. Nil: none.
    let earlier: StageTurn?
    let said: Said
    let got: Got
    let control: Control
    let actions: Actions

    init(state: StageState = .sample, framed: Bool = true, saidLabel: String = StageLabel.said, gotLabel: String = StageLabel.got,
         hint: String? = nil, line: String? = nil, note: String? = nil, earlier: StageTurn? = nil,
         @ViewBuilder said: () -> Said, @ViewBuilder got: () -> Got,
         @ViewBuilder button: () -> Control, @ViewBuilder actions: () -> Actions) {
        self.state = state
        self.framed = framed
        self.saidLabel = saidLabel
        self.gotLabel = gotLabel
        self.hint = hint
        self.line = line
        self.note = note
        self.earlier = earlier
        self.said = said()
        self.got = got()
        self.control = button()
        self.actions = actions()
    }

    private var isRunning: Bool { state == .running }

    var body: some View {
        if framed {
            sides
                .padding(.horizontal, Sheet.panelInset)
                .padding(.top, Sheet.panelInset)
                .padding(.bottom, Space.l)
                .background { StageWash().clipShape(RoundedRectangle(cornerRadius: Sheet.panelRadius, style: .continuous)) }
                .background { CardSurface() }
        } else {
            sides.padding(.vertical, Space.m)
        }
    }

    /// Eight views always, for `StageSides`: the heading, what came before, the words and the foot of each side.
    private var sides: some View {
        StageSides(framed: framed) {
            StageHeading(label: saidLabel, height: headingHeight, ruled: framed) { VoiceMark() }
            HStack(spacing: 0) { if let earlier { StageSaid(earlier.said) } else { nothing } }
            VStack(alignment: .leading, spacing: Space.xs) { said }
                .frame(maxWidth: .infinity, alignment: .topLeading)
                .accessibilityElement(children: .contain)
                .accessibilityLabel(saidLabel)
            HStack(spacing: 0) { if hasSaidFoot { saidFoot } else { nothing } }
            StageHeading(label: gotLabel, height: headingHeight, ruled: false) { CaretMark() }
            HStack(spacing: 0) { if let earlier { StageText(earlier.got) } else { nothing } }
            VStack(alignment: .leading, spacing: Space.m) { written }
                .frame(maxWidth: .infinity, alignment: .topLeading)
                .accessibilityElement(children: .contain)
                .accessibilityLabel(gotLabel)
            HStack(spacing: 0) { if hasGotFoot { gotFoot } else { nothing } }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private var hasSaidFoot: Bool { hint != nil || isRunning || Control.self != EmptyView.self }
    private var hasGotFoot: Bool { state == .result || (isRunning && line != nil) }
    /// A foot that isn't there: a view of no size, so there are always eight.
    private var nothing: some View { Color.clear.frame(width: 0, height: 0).accessibilityHidden(true) }

    private var headingHeight: CGFloat { framed ? 20 : Space.l }

    /// What's written, or why nothing is.
    @ViewBuilder private var written: some View {
        if case let .error(reason) = state {
            StageNote(text: reason)
        } else {
            got
                .opacity(isRunning ? 0.5 : 1)
                .animation(Motion.reduced ? nil : Motion.quick, value: isRunning)
            if let note, state == .result { StageNote(text: note) }
        }
    }

    // MARK: The foot

    /// The button with the hint beside it, under it where there's no room for the hint on one line.
    private var saidFoot: some View {
        ViewThatFits(in: .horizontal) {
            HStack(spacing: Space.m) {
                control
                hintLine.fixedSize()
            }
            VStack(alignment: .leading, spacing: Space.s) {
                control
                hintLine
            }
        }
    }

    /// The hint; while a trial runs a spinner in its place, so nothing beside it moves.
    @ViewBuilder private var hintLine: some View {
        if let hint {
            Text(hint)
                .textStyle(.detail)
                .foregroundStyle(Sheet.secondary)
                .fixedSize(horizontal: false, vertical: true)
                .opacity(isRunning ? 0 : 1)
                .overlay(alignment: .leading) {
                    if isRunning { ProgressView().controlSize(.small) }
                }
        } else if isRunning {
            ProgressView().controlSize(.small)
        }
    }

    /// The result's line with its actions at the end, over them where they don't fit beside it.
    private var gotFoot: some View {
        ViewThatFits(in: .horizontal) {
            HStack(spacing: Space.l) {
                lineText.fixedSize()
                Spacer(minLength: 0)
                HStack(spacing: Space.l) { actions }.fixedSize()
            }
            VStack(alignment: .leading, spacing: Space.s) {
                lineText
                HStack(spacing: Space.l) { actions }
            }
        }
        .frame(minHeight: Sheet.controlHeight)
        .opacity(isRunning ? 0.5 : 1)
        .disabled(isRunning)
    }

    @ViewBuilder private var lineText: some View {
        if let line {
            Text(line)
                .textStyle(.detail, numeric: true)
                .foregroundStyle(Sheet.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
    }
}

extension Stage where Control == EmptyView, Actions == EmptyView {
    /// A stage that only shows: a sample, with no foot unless it has a `hint`.
    init(framed: Bool = true, saidLabel: String = StageLabel.said, gotLabel: String = StageLabel.got, hint: String? = nil,
         @ViewBuilder said: () -> Said, @ViewBuilder got: () -> Got) {
        self.init(state: .sample, framed: framed, saidLabel: saidLabel, gotLabel: gotLabel, hint: hint, said: said, got: got,
                  button: { EmptyView() }, actions: { EmptyView() })
    }
}

/// The stage's two sides beside each other, or one over the other where the card is narrow (`StageLayout`). Eight views: the
/// heading, what came before, the words and the foot of what's said, then of what's written. One with nothing in it takes no
/// room. Beside each other the feet stand on one line under the taller side; one over the other each stands under its own words.
private struct StageSides: Layout {
    let framed: Bool

    private struct Placed {
        var frames: [CGRect] = []
        var height: CGFloat = 0
    }

    private func height(_ view: LayoutSubview, _ width: CGFloat) -> CGFloat {
        view.sizeThatFits(ProposedViewSize(width: width, height: nil)).height
    }

    private func placed(_ subviews: Subviews, width: CGFloat) -> Placed {
        let split = StageLayout.sides(content: Double(width))
        guard framed, split.sideBySide else { return stacked(subviews, width: width) }
        let said = CGFloat(split.said), got = CGFloat(split.got), gap = CGFloat(StageLayout.gap)
        // The rule after "What you say" runs on to just before the caret.
        let widths: [CGFloat] = [said + gap - Space.s, said, said, said, got, got, got, got]
        let heights: [CGFloat] = (0..<8).map { height(subviews[$0], widths[$0]) }
        // A row's two views start on one line, and the next row under the taller of them.
        let rows: [CGFloat] = (0..<4).map { max(heights[$0], heights[$0 + 4]) }
        let before = rows[0] + Space.s
        let words = before + (rows[1] > 0 ? rows[1] + Space.l : 0)
        let foot = words + rows[2] + 20
        let tops: [CGFloat] = [0, before, words, foot]
        let frames = (0..<8).map { (index: Int) -> CGRect in
            let x: CGFloat = index < 4 ? 0 : said + gap
            return CGRect(x: x, y: tops[index % 4], width: widths[index], height: heights[index])
        }
        return Placed(frames: frames, height: rows[3] > 0 ? foot + rows[3] : words + rows[2])
    }

    private func stacked(_ subviews: Subviews, width: CGFloat) -> Placed {
        // Over each view: a heading's room from the side before it, the words' from their heading or what came before them, a
        // foot's from its words.
        let heading: CGFloat = framed ? Space.s : Space.xs
        let foot: CGFloat = framed ? Space.m : Space.s
        let side: CGFloat = framed ? 20 : Space.m
        var result = Placed()
        for index in 0..<8 {
            let tall = height(subviews[index], width)
            let gap: CGFloat
            switch index % 4 {
            case 0: gap = index == 0 ? 0 : side
            case 1: gap = heading
            case 2: gap = result.frames[index - 1].height > 0 ? Space.m : heading
            default: gap = foot
            }
            let top = tall > 0 ? result.height + gap : result.height
            result.frames.append(CGRect(x: 0, y: top, width: width, height: tall))
            result.height = top + tall
        }
        return result
    }

    private func width(_ proposal: ProposedViewSize) -> CGFloat {
        guard let width = proposal.width, width.isFinite else { return CGFloat(StageLayout.sideBySideFrom) - 2 * Sheet.panelInset }
        return max(0, width)
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        guard subviews.count == 8 else { return .zero }
        let width = self.width(proposal)
        return CGSize(width: width, height: placed(subviews, width: width).height)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == 8 else { return }
        for (index, frame) in placed(subviews, width: bounds.width).frames.enumerated() {
            subviews[index].place(at: CGPoint(x: bounds.minX + frame.minX, y: bounds.minY + frame.minY), anchor: .topLeading,
                                  proposal: ProposedViewSize(width: frame.width, height: frame.height))
        }
    }
}

/// A side's mark and name; what's said has a hairline after it that runs on to the caret. Seen only: the side's words have
/// its name for VoiceOver.
private struct StageHeading<Mark: View>: View {
    let label: String
    let height: CGFloat
    let ruled: Bool
    @ViewBuilder var mark: Mark

    var body: some View {
        HStack(spacing: Space.s) {
            mark
            Text(label)
                .textStyle(.detail)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .fixedSize()
                .fitProbe(label, .detail)
            if ruled { SheetHairline().padding(.leading, Space.xs) }
        }
        .frame(maxWidth: .infinity, minHeight: height, alignment: .leading)
        .accessibilityHidden(true)
    }
}

/// The logo's three bars of a voice, in amber.
private struct VoiceMark: View {
    private static let bars: [CGFloat] = [7, 14, 10]

    var body: some View {
        HStack(spacing: 2) { // spacing-exempt: a glyph, not a layout
            ForEach(Self.bars, id: \.self) { height in
                Capsule().fill(Brand.voiceFill).frame(width: 3, height: height)
            }
        }
    }
}

/// The logo's caret, in crimson.
private struct CaretMark: View {
    var body: some View {
        Capsule().fill(Brand.caret).frame(width: 2, height: 16)
    }
}

/// The voice colour's wash (`stage.tint`), from the top-leading corner of the stage and of Home's band: in Light a linear
/// wash, 40 % of it halfway and clear at 60 % of the width; in Dark a round glow at 12 %, clear 45 % of the width out from the
/// corner (round 9b: a linear wash over the dark card read as an olive-brown film).
struct StageWash: View {
    @Environment(\.colorScheme) private var colorScheme

    /// The Dark glow's strength against the token's own (12 % of 14 %), and how far it reaches, as a share of the width.
    private static let darkGlow: Double = 0.12 / 0.14
    private static let darkReach: CGFloat = 0.45

    var body: some View {
        wash.allowsHitTesting(false).accessibilityHidden(true)
    }

    @ViewBuilder private var wash: some View {
        if colorScheme == .dark {
            GeometryReader { proxy in
                RadialGradient(colors: [Brand.stageTint.opacity(Self.darkGlow), Brand.stageTint.opacity(0)],
                               center: .topLeading, startRadius: 0,
                               endRadius: max(1, proxy.size.width * Self.darkReach))
            }
        } else {
            // 40 % of it halfway: a shorter, steeper ramp, as Windows draws it (where one long ramp showed bands).
            LinearGradient(stops: [Gradient.Stop(color: Brand.stageTint, location: 0),
                                   Gradient.Stop(color: Brand.stageTint.opacity(0.4), location: 0.5),
                                   Gradient.Stop(color: Brand.stageTint.opacity(0), location: 1)],
                           startPoint: .topLeading, endPoint: UnitPoint(x: 0.6, y: 0.5))
        }
    }
}

// MARK: - What stands on it

/// What's said, as it stands on the stage: quiet, in the reading size.
struct StageSaid: View {
    let text: String

    init(_ text: String) { self.text = text }

    var body: some View {
        Text(text)
            .textStyle(.reading)
            .foregroundStyle(Sheet.secondary)
            .textSelection(.enabled)
            .fixedSize(horizontal: false, vertical: true)
    }
}

/// What's said, to change in place (Try it): the same text in the same place as `StageSaid`, with a fill and an edge round it
/// only while it's pointed at or typed in. As tall as its text within `lines`, then it scrolls.
///
///     StageField(text: $trial.text, label: L("在这里试试", "Try it here"))
struct StageField: View {
    @Binding var text: String
    /// What VoiceOver says for it.
    let label: String
    var placeholder = ""
    var lines: ClosedRange<Int> = 2...8
    /// It takes the keyboard as it appears; never in the pictures.
    var takesFocus = false
    /// The text's colour: what's said is quiet; a text that's there to be read (an own mode's instruction) isn't.
    var ink: Color = Sheet.secondary

    var body: some View {
        NoteEditor(text: $text, placeholder: placeholder, height: 0, fadesEdges: true, fitLines: lines, takesFocus: takesFocus,
                   onStage: true)
            .foregroundStyle(ink)
            // Its text on the side's edges, the fill round it past them: the field's own inset, and the text view's 5 pt.
            .padding(.horizontal, -(Space.s + 5)) // spacing-exempt: the text view's line fragment padding
            .padding(.vertical, -Space.s)
            .accessibilityLabel(label)
    }
}

/// What came out, the largest running text in the app: selectable, up to twelve lines, then it scrolls. `isStale`: made before
/// something changed, so it's quiet (say so in the stage's `line`).
struct StageText: View {
    let text: Text
    let isStale: Bool

    init(_ text: String, isStale: Bool = false) {
        self.text = Text(text)
        self.isStale = isStale
    }

    /// With marks of its own: what clean-up added, underlined (Dictate's page).
    init(marked text: AttributedString, isStale: Bool = false) {
        self.text = Text(text)
        self.isStale = isStale
    }

    var body: some View {
        BoundedText(text: text, style: .stage)
            .foregroundStyle(isStale ? Sheet.secondary : Sheet.primary)
    }
}

/// Something to look at, under what's written or in its place: the warning's triangle and the words in full ink.
private struct StageNote: View {
    let text: String

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.s) {
            Image(systemName: "exclamationmark.triangle.fill")
                .font(.icon(IconSize.small))
                .foregroundStyle(Brand.warning)
                .accessibilityHidden(true)
            Text(text)
                .textStyle(.body)
                .foregroundStyle(Sheet.primary)
                .textSelection(.enabled)
                .fixedSize(horizontal: false, vertical: true)
        }
    }
}

/// The stage's one button, "Try it": ink, the height and corners of a sheet's buttons. Windows: `Stage.InkButton`.
struct StageButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        StageButtonBody(configuration: configuration)
    }

    private struct StageButtonBody: View {
        let configuration: Configuration
        @Environment(\.isEnabled) private var isEnabled
        @State private var hovering = false

        var body: some View {
            let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
            let strength: Double = configuration.isPressed ? 0.8 : hovering ? 0.9 : 1
            configuration.label
                .textStyle(.headline)
                .lineLimit(1)
                .foregroundStyle(Brand.onInk)
                .padding(.horizontal, Space.l)
                .frame(height: Sheet.controlHeight)
                .background(shape.fill(Brand.ink.opacity(strength)))
                .contentShape(shape)
                .fixedSize()
                .opacity(isEnabled ? 1 : 0.4)
                .onHover { self.hovering = $0 }
        }
    }
}
