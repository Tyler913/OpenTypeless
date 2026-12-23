// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - A mode's page (WO-194)

/// The page every mode opens, the built-in ones and the speaker's own (`ModeEditor`), in Keys & modes' place: the way back
/// and the mode's name where the title stands, what the mode does on the left and how it runs on the right, one under the
/// other where the page is narrow. Esc, ⌘[ and a mouse's back button go back too; Esc stays with what needs it
/// (`yieldsEscape`). Windows: `ModePage`.
struct ModePage<Does: View, Runs: View>: View {
    /// The mode's name.
    let title: String
    let back: PageBack
    let yieldsEscape: Bool
    let does: Does
    let runs: Runs

    /// `place` is the title of the page `back` goes to.
    init(title: String, backTo place: String, yieldsEscape: Bool = false, back: @escaping () -> Void,
         @ViewBuilder does: () -> Does, @ViewBuilder runs: () -> Runs) {
        self.title = title
        self.back = PageBack(title: place, place: title, action: back)
        self.yieldsEscape = yieldsEscape
        self.does = does()
        self.runs = runs()
    }

    var body: some View {
        PageScaffold(page: .keys, wide: true, back: back) {
            ModeColumns {
                VStack(alignment: .leading, spacing: Space.xl) { does }
                VStack(alignment: .leading, spacing: Space.xl) { runs }
            }
        }
        .background(BackKeys(yieldsEscape: yieldsEscape, action: back.action).accessibilityHidden(true))
    }
}

/// The names of the page's two sides.
enum ModePageText {
    static var does: String { L("做什么", "What it does") }
    static var runs: String { L("怎么运行", "How it runs") }
}

/// The page's two sides: what the mode does, about 60 %, beside how it runs; under `Sheet.twoColumnsFrom` one under the
/// other, what it does first. Windows: `ModePage.Columns`.
struct ModeColumns: Layout {
    /// The left side's share of two (what the mode does); the rest is how it runs.
    static let doesShare: CGFloat = 0.58

    /// Each side's width, and whether they stand side by side, for a width offered.
    private func sides(_ width: CGFloat) -> (does: CGFloat, runs: CGFloat, sideBySide: Bool) {
        guard width >= Sheet.twoColumnsFrom else { return (width, width, false) }
        let does = ((width - Sheet.gutter) * Self.doesShare).rounded()
        return (does, width - Sheet.gutter - does, true)
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        guard subviews.count == 2 else { return .zero }
        let width = proposal.width.flatMap { $0.isFinite ? $0 : nil } ?? Sheet.columnMax
        let sides = self.sides(width)
        let does = subviews[0].sizeThatFits(ProposedViewSize(width: sides.does, height: nil)).height
        let runs = subviews[1].sizeThatFits(ProposedViewSize(width: sides.runs, height: nil)).height
        return CGSize(width: width, height: sides.sideBySide ? max(does, runs) : does + Space.xl + runs)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == 2 else { return }
        let sides = self.sides(bounds.width)
        let does = ProposedViewSize(width: sides.does, height: nil)
        subviews[0].place(at: bounds.origin, anchor: .topLeading, proposal: does)
        let corner = sides.sideBySide
            ? CGPoint(x: bounds.minX + sides.does + Sheet.gutter, y: bounds.minY)
            : CGPoint(x: bounds.minX, y: bounds.minY + subviews[0].sizeThatFits(does).height + Space.xl)
        subviews[1].place(at: corner, anchor: .topLeading, proposal: ProposedViewSize(width: sides.runs, height: nil))
    }
}

/// How a built-in mode is used: one line in the rows' own size, first on its page's left side, and under it what the mode does
/// in full, in the quiet one.
struct ModeUse: View {
    var line: String? = nil
    var help: String? = nil

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            if let line {
                Text(line)
                    .textStyle(.body)
                    .foregroundStyle(Sheet.primary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            if let help {
                Text(help)
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.vertical, Space.m)
    }
}

// MARK: - Dictate's left side

/// What Dictate does with what was said (WO-194; Style's AI clean-up before): the clean-up strength, the four side by side,
/// what the chosen one does in a line, and what it does to one sentence, said and inserted, the words it drops struck through
/// in grey as History shows a change; then a trial of it (`TryIt`, WO-178). The strength's one home (WO-98): Style, AI
/// providers and this mode's row show it, and Apps can override it. The sentences are fixed pairs (`UiLines`), not a model's
/// output. Windows: `DictateStrength`.
struct DictateStrength: View {
    @ObservedObject var settings: AppSettings
    /// The trial is running: Esc stops it before it goes back.
    let isRunning: Binding<Bool>
    @Environment(\.settingsLanding) private var landing

    var body: some View {
        CardSection(title: ModePageText.does, landingSection: HomeMode.dictate.title) {
            strength(settings.polishStrength)
                .padding(.vertical, Space.m)
                .modifier(LandingTarget(landing: landsOn(UiLines.strengthTitle), scrollID: SettingsLanding.rowScrollID))
            TryIt(isRunning: isRunning)
                .modifier(LandingTarget(landing: landsOn(L("在这里试试", "Try it here")), scrollID: SettingsLanding.rowScrollID))
        }
    }

    /// The landing, when it's on `row` of this page.
    private func landsOn(_ row: String) -> SettingsLanding? {
        guard let landing, landing.anchor.section == HomeMode.dictate.title, landing.anchor.row == row else { return nil }
        return landing
    }

    private func strength(_ strength: PolishStrength) -> some View {
        VStack(alignment: .leading, spacing: Space.m) {
            HStack(spacing: Space.xs) {
                Text(UiLines.strengthTitle).textStyle(.rowTitle).foregroundStyle(Sheet.primary)
                HelpTip(text: StrengthText.help, topic: UiLines.strengthTitle)
            }
            // The sheet's neutral segments (round 11a), not the system's green-filled ones.
            SheetSegmented(L("用 AI 整理文字", "Clean up with AI"), selection: $settings.polishStrength,
                           options: PolishStrength.allCases) { $0.displayName }
            steady(strength) {
                Text(StrengthText.line($0))
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            example(strength)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private func example(_ strength: PolishStrength) -> some View {
        Grid(alignment: .leadingFirstTextBaseline, horizontalSpacing: Space.m, verticalSpacing: Space.s) {
            GridRow {
                Text(L("原话", "Before")).textStyle(.detail).foregroundStyle(Sheet.secondary)
                Text(StrengthText.before(strength))
                    .textStyle(.body)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityLabel(UiLines.strengthSampleRaw)
            }
            GridRow {
                Text(L("整理后", "After")).textStyle(.detail).foregroundStyle(Sheet.secondary)
                // The finished sentence alone, a size larger (WO-180).
                steady(strength) {
                    Text(StrengthText.result($0))
                        .textStyle(.reading)
                        .foregroundStyle(Sheet.primary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
        }
        .accessibilityElement(children: .contain)
    }

    /// A text at `strength`, as tall as the tallest of the four, so the card keeps its height as the strength changes
    /// (WO-180).
    private func steady<Line: View>(_ strength: PolishStrength, @ViewBuilder line: @escaping (PolishStrength) -> Line) -> some View {
        ZStack(alignment: .topLeading) {
            ForEach(PolishStrength.allCases) { other in
                line(other).hidden().accessibilityHidden(true)
            }
            line(strength)
        }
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
