// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - Try it (WO-178)

/// What a trial needs of the settings window: the session that runs it, and the way to AI providers.
struct TrialHost {
    let controller: SessionController
    let navigation: SettingsNavigation
}

private struct TrialHostKey: EnvironmentKey {
    static let defaultValue: TrialHost? = nil
}

extension EnvironmentValues {
    /// Set on every settings page (`SettingsDetailView`); nil elsewhere, where a trial can't run.
    var trialHost: TrialHost? {
        get { self[TrialHostKey.self] }
        set { self[TrialHostKey.self] = newValue }
    }
}

/// "Try it" (WO-178), the last thing under a mode's instruction and on Dictate's page: a field with the last dictation
/// as it was said (`TrySample`), a button that runs it as a dictation would go (`SessionController.trial`), and under it the
/// text that came back in a quiet box with Copy (WO-187) and, for a mode, "Use as example" (WO-195), with the model that answered, how long it took and what it cost
/// under it, and on Style what clean-up changed, folded. Nothing is sent before the button is pressed, and nothing runs
/// again by itself: a result made before the text, the instruction, the strength or a rule changed is grey and says so.
/// The last result stays, dimmed, while another is on its way, so the page doesn't jump. While it runs the button is Stop,
/// Esc stops it (`isRunning` tells the editor, which goes back on Esc otherwise), and so does leaving the page. Windows:
/// `TryIt`.
struct TryIt: View {
    /// The mode tried; nil: the clean-up.
    private let mode: CustomMode?
    /// False while the page shows something that isn't kept, such as an instruction that's too long.
    private let isReady: Bool
    private let isRunning: Binding<Bool>
    /// Told what was said and what came back, each time a trial has a result (WO-201: a mode without an example shows its last
    /// one at the top of its page).
    private let answered: ((ModeExample) -> Void)?
    @ObservedObject private var settings = AppSettings.shared
    @StateObject private var trial = TrialModel()
    @Environment(\.trialHost) private var host

    init(mode: CustomMode? = nil, isReady: Bool = true, isRunning: Binding<Bool> = .constant(false),
         answered: ((ModeExample) -> Void)? = nil) {
        self.mode = mode
        self.answered = answered
        self.isReady = isReady
        self.isRunning = isRunning
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            CardDivider()
            VStack(alignment: .leading, spacing: Space.s) {
                heading
                NoteEditor(text: $trial.text, placeholder: "", height: 0, fadesEdges: true, fitLines: TrialModel.fieldLines)
                    .accessibilityLabel(Self.title)
                controls
                if let problem = trial.problem {
                    Text(problem).textStyle(.detail).foregroundStyle(Brand.warning)
                        .fixedSize(horizontal: false, vertical: true)
                }
                if let shown = trial.shown { result(shown) }
            }
            .padding(.vertical, Space.m)
        }
        .background { if trial.isRunning { StopKey { self.trial.stop() } } }
        .onChange(of: trial.text) { _, text in
            let cut = TrySample.cut(text)
            if cut.count != text.count { self.trial.text = cut }
        }
        .onChange(of: trial.isRunning) { _, running in
            self.isRunning.wrappedValue = running
            // It has just ended, and what it gave is in already.
            if !running, let shown = trial.shown, let said = shown.said {
                self.answered?(ModeExample(said: said, wanted: shown.answer.text))
            }
        }
        .onDisappear { self.trial.stop() }
    }

    private static var title: String { L("在这里试试", "Try it here") }

    private var heading: some View {
        HStack(spacing: Sheet.controlGap) {
            Text(Self.title).textStyle(.rowTitle).foregroundStyle(Sheet.primary)
            HelpTip(text: L("按听写的方式处理这段文字：开始时是你上一次听写的原话，可以修改。按下按钮才会发送。结果不会插入，也不会存进历史记录，点「复制」才会复制；费用计入本月花费。",
                            "Runs this text as a dictation would go. It starts with your last dictation as it was said, and you can change it. Nothing is sent until you press the button. The result isn't inserted or kept in History, and it's copied only when you press Copy; its cost counts in the month's spend."),
                    topic: Self.title)
            Spacer(minLength: 0)
            if let counter = CustomModeText.counter(trial.text.count, limit: TrySample.limit, from: 1_800) {
                Text(counter).textStyle(.detail, numeric: true).foregroundStyle(Sheet.secondary)
            }
        }
    }

    /// The button, and why it's off when it's for want of a key, which opens the provider's card.
    private var controls: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            HStack(spacing: Sheet.controlGap) {
                Button(trial.isRunning ? L("停止", "Stop") : L("试一下", "Try it")) {
                    if self.trial.isRunning { self.trial.stop() } else { self.start() }
                }
                .buttonStyle(SheetButtonStyle())
                .disabled(!trial.isRunning && !canRun)
                if trial.isRunning { ProgressView().controlSize(.small) }
                Spacer(minLength: 0)
            }
            if lacksKey {
                let provider = settings.polishProvider.displayName
                Button(L("\(provider) 还没有配置 API Key", "\(provider) has no API key yet") + " ›") { self.openProvider() }
                    .buttonStyle(SheetLinkButtonStyle())
            }
        }
    }

    /// The result in a box like History's, `Space.m` under the button, Copy at its top right and one line under it (WO-187).
    private func result(_ shown: TrialModel.Shown) -> some View {
        let isStale = !trial.isRunning && (shown.recipe.map { $0 != self.recipe } ?? false)
        return VStack(alignment: .leading, spacing: Space.s) {
            box(shown, isStale: isStale).modifier(ResultBox())
            // WO-205: what the capsule would say after a dictation.
            if !isStale, let fault = shown.answer.fault {
                Text(fault.note(missing: shown.answer.missing)).textStyle(.detail).foregroundStyle(Brand.warning)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Text(isStale ? L("之后有改动——请再试一次", "Changed since — try again") : Self.line(shown))
                .textStyle(.detail)
                .foregroundStyle(Sheet.secondary)
                .fixedSize(horizontal: false, vertical: true)
            // A mode's result is a rewrite, so there's nothing to compare word by word.
            if mode == nil, CleanupDiff.hasChanges(shown.changes) { TrialChanges(segments: shown.changes) }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.top, Space.xs)
        .opacity(trial.isRunning ? 0.5 : 1)
        .animation(Motion.reduced ? nil : Motion.quick, value: trial.isRunning)
    }

    /// The text, and what can be done with it: Copy beside it; for a mode "Use as example" too, both over the text, which
    /// keeps the box's width.
    @ViewBuilder private func box(_ shown: TrialModel.Shown, isStale: Bool) -> some View {
        let text = BoundedText(text: Text(shown.answer.text)).foregroundStyle(isStale ? Sheet.secondary : Sheet.primary)
        if let mode {
            VStack(alignment: .leading, spacing: Space.s) {
                HStack(spacing: Space.l) {
                    Spacer(minLength: 0)
                    useAsExample(shown, mode)
                    CopyResult(text: shown.answer.text)
                }
                text
            }
        } else {
            HStack(alignment: .firstTextBaseline, spacing: Space.m) {
                text
                CopyResult(text: shown.answer.text)
            }
        }
    }

    /// Makes what was said and what came out an example of the mode, to correct where the examples are (WO-195). Off, its
    /// tooltip says why.
    private func useAsExample(_ shown: TrialModel.Shown, _ mode: CustomMode) -> some View {
        let example = ModeExample(said: shown.said ?? trial.text, wanted: shown.answer.text)
        let refusal = ModeExamples.refusal(of: example, beside: mode.examples ?? [])
        // The tooltip is the row's, so it's there while the button is off.
        return HStack(spacing: 0) {
            Button(L("用作示例", "Use as example")) { ModeExamplesSection.use(example, for: mode.id, in: self.settings) }
                .buttonStyle(SheetLinkButtonStyle())
                .frame(height: Space.l)
                .fixedSize(horizontal: true, vertical: false)
                .disabled(refusal != nil || trial.isRunning)
                .accessibilityHint(refusal?.message ?? "")
        }
        .contentShape(Rectangle())
        .help(refusal?.message ?? L("把这段原话和结果加为示例，你可以再修改", "Adds what was said and this result as an example, for you to correct"))
    }

    /// "gemini-3.1-flash-lite · 1.2 s · $0.0004": what ran, how long it took and what it cost where that's known, and what a
    /// dictation would have had besides.
    private static func line(_ shown: TrialModel.Shown) -> String {
        var parts: [String] = []
        if let model = shown.answer.model, let provider = shown.answer.provider {
            parts.append(ModelsPage.shortName(model, provider))
            parts.append(HistoryDetails.seconds(shown.answer.seconds))
            if let cost = shown.answer.cost { parts.append(UsageFormat.money(cost)) }
        } else {
            parts.append(L("原话", "As said"))
        }
        if shown.answer.isPartial { parts.append(L("部分未整理", "Partly without clean-up")) }
        switch shown.context {
        case .selection: parts.append(L("试用时没有选中的文字", "Tried without the selected text"))
        case .clipboard: parts.append(L("试用时没有剪贴板内容", "Tried without the clipboard"))
        case .nothing: break
        }
        return parts.joined(separator: " · ")
    }

    // MARK: Running it

    /// Whether there's a request to make at all: with the clean-up off the text goes in as it was said.
    private var asks: Bool { mode != nil || settings.polishStrength != .off }

    private var lacksKey: Bool {
        guard asks, TrialModel.sample == nil else { return false }
        return settings.polishEndpoint == nil || !settings.isConfigured(settings.polishProvider)
    }

    private var canRun: Bool {
        isReady && host != nil && !lacksKey && !trial.text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    /// What the result depends on that can change on the page. Kept in memory only.
    private var recipe: [String] {
        let dictation = settings.globalDictationSettings
        let own = mode.flatMap { CustomModes.model(of: $0, provider: self.settings.polishProvider) }
        let request = [trial.text, settings.polishProvider.rawValue, own ?? settings.polishModel, dictation.language]
        if let mode {
            let about = settings.aboutMe
            let examples = ModeExamples.sent(mode.examples ?? []).flatMap { [$0.said, $0.wanted] }
            return request + [mode.instruction, about.name, about.signOff, about.work] + examples
        }
        return request + [dictation.effectiveStrength.rawValue, dictation.extraInstructions]
    }

    private func start() {
        guard canRun, let host else { return }
        trial.run(mode, recipe: recipe, with: host.controller)
    }

    private func openProvider() {
        let provider = settings.polishProvider
        host?.navigation.land(on: SettingsAnchor(page: .ai, section: provider.displayName, scrollID: provider.id))
    }
}

/// A quiet box like History's, on the sheet's control fill.
private struct ResultBox: ViewModifier {
    func body(content: Content) -> some View {
        content
            .padding(Space.m)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill))
    }
}

/// A result's text, selectable, as tall as it is up to `lines` lines, then it scrolls, fading at each edge it's scrolled
/// past. The height comes from the same text, hidden, in the same layout pass (as `EditorHeight`), so it's right on the
/// first frame.
struct BoundedText: View {
    let text: Text
    var style: TextStyle = .reading
    @State private var edges = ScrollEdges()

    static let lines = 12

    var body: some View {
        text
            .textStyle(style)
            .lineLimit(Self.lines)
            .fixedSize(horizontal: false, vertical: true)
            .frame(maxWidth: .infinity, alignment: .topLeading)
            .hidden()
            .accessibilityHidden(true)
            .overlay(alignment: .topLeading) {
                ViewThatFits(in: .vertical) {
                    whole
                    scrolling
                }
            }
    }

    private var whole: some View {
        text
            .textStyle(style)
            .textSelection(.enabled)
            .fixedSize(horizontal: false, vertical: true)
            .frame(maxWidth: .infinity, alignment: .topLeading)
    }

    private var scrolling: some View {
        ScrollView(.vertical) { whole }
            .scrollBounceBehavior(.basedOnSize)
            .onScrollGeometryChange(for: ScrollEdges.self) { geometry in
                let offset = geometry.contentOffset.y + geometry.contentInsets.top
                return ScrollEdges(top: offset > 1, bottom: offset + geometry.containerSize.height < geometry.contentSize.height - 1)
            } action: { _, new in
                self.edges = new
            }
            .mask { fade }
    }

    private var fade: some View {
        VStack(spacing: 0) {
            LinearGradient(colors: [edges.top ? Color.clear : Color.black, Color.black], startPoint: .top, endPoint: .bottom)
                .frame(height: AskCardView.fadeHeight)
            Color.black
            LinearGradient(colors: [Color.black, edges.bottom ? Color.clear : Color.black], startPoint: .top, endPoint: .bottom)
                .frame(height: AskCardView.fadeHeight)
        }
    }
}

/// Copy, a quiet link that says "Copied" for a moment; as wide as the longer of the two, so the text beside it doesn't move.
struct CopyResult: View {
    let text: String
    @State private var copied = false

    var body: some View {
        Button {
            TextInserter.copyToClipboard(self.text)
            self.copied = true
            Task {
                try? await Task.sleep(for: .seconds(Motion.feedback))
                self.copied = false
            }
        } label: {
            ZStack(alignment: .trailing) {
                Text(L("复制", "Copy")).opacity(copied ? 0 : 1)
                Text(L("已复制", "Copied")).opacity(copied ? 1 : 0)
            }
        }
        .buttonStyle(SheetLinkButtonStyle())
        // No taller than a line, so the box's text starts where its padding says.
        .frame(height: Space.l)
        .fixedSize(horizontal: true, vertical: false)
        .accessibilityLabel(copied ? L("已复制", "Copied") : L("复制", "Copy"))
    }
}

/// What clean-up changed (WO-187): the result with History's marks, folded until it's asked for; the pictures show it open,
/// as History's.
private struct TrialChanges: View {
    let segments: [CleanupDiff.Segment]
    @State private var isOpen = UISnapshots.active

    var body: some View {
        DisclosureGroup(isExpanded: $isOpen) {
            VStack(alignment: .leading, spacing: Space.s) {
                BoundedText(text: Text(CleanupComparisons.attributed(segments)))
                    .foregroundStyle(Sheet.primary)
                    // The strike-through and tint are visual only: VoiceOver reads the text and then what changed.
                    .accessibilityElement(children: .ignore)
                    .accessibilityLabel(CleanupComparisons.spoken(segments))
                    .modifier(ResultBox())
                if let caption = CleanupComparisons.caption(segments) {
                    Text(caption)
                        .textStyle(.detail)
                        .foregroundStyle(Sheet.secondary)
                        .monospacedDigit()
                }
            }
            .padding(.top, Space.s)
        } label: {
            Text(L("整理改了什么", "What clean-up changed"))
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
        }
    }
}

/// Esc stops the trial, wherever the page's focus is.
private struct StopKey: View {
    let action: () -> Void

    var body: some View {
        BackKeys(yieldsEscape: false, onlyEscape: true, action: action).accessibilityHidden(true)
    }
}

/// One page's trial: its text, the one under way, and what the last one gave. All of it goes with the page.
@MainActor
final class TrialModel: ObservableObject {
    struct Shown {
        let answer: Trial.Answer
        /// What it was made with (`TryIt.recipe`); nil in the pictures, where it's never out of date.
        let recipe: [String]?
        /// What the mode takes in a dictation and a trial doesn't read.
        let context: ModeContext
        /// The clean-up's result compared with what was said (WO-187), worked out off the main thread; empty for a mode's.
        var changes: [CleanupDiff.Segment] = []
        /// The text it was run on, which "Use as example" takes (WO-195); nil in the pictures, where it's the field's.
        var said: String? = nil
    }

    /// The field is as tall as its text, from two lines to eight, then scrolls.
    nonisolated static let fieldLines: ClosedRange<Int> = 2...8

    /// What the pictures show as the result of a trial (`modes-mode-try-<lang>.png`, `modes-dictate-<lang>.png`): no request is
    /// made for them.
    nonisolated(unsafe) static var sample: (text: String, shown: Shown)?

    @Published var text: String
    @Published private(set) var isRunning = false
    @Published private(set) var shown: Shown?
    /// Why the last one gave nothing.
    @Published private(set) var problem: String?
    private var task: Task<Void, Never>?

    init() {
        if UISnapshots.active {
            // The pictures don't depend on what History holds.
            text = Self.sample?.text ?? UiLines.trialSampleRaw
            shown = Self.sample?.shown
        } else {
            text = TrySample.text(HistoryStore.shared.records.lazy.map {
                TrySample.Candidate(status: $0.status.pruningKind, kind: $0.kind, transcript: $0.rawText)
            }, sample: UiLines.trialSampleRaw)
        }
    }

    func run(_ mode: CustomMode?, recipe: [String], with controller: SessionController) {
        guard !isRunning else { return }
        isRunning = true
        problem = nil
        let said = text
        task = Task { [weak self] in
            let outcome = await controller.trial(said, mode: mode)
            // Stopped, or the page is gone: another one may be under way.
            guard !Task.isCancelled else { return }
            var changes: [CleanupDiff.Segment] = []
            if mode == nil, case let .answered(answer) = outcome { changes = await Self.changes(from: said, to: answer.text) }
            guard !Task.isCancelled, let self else { return }
            self.finish(outcome, of: said, recipe: recipe, context: mode?.context ?? .nothing, changes: changes)
        }
    }

    /// History's comparison, which is bounded (`CleanupDiff.maxCells`); empty when it's too long to compare.
    private static func changes(from said: String, to cleaned: String) async -> [CleanupDiff.Segment] {
        await Task.detached(priority: .userInitiated) { CleanupDiff.diff(raw: said, cleaned: cleaned) ?? [] }.value
    }

    private func finish(_ outcome: Trial.Outcome, of said: String, recipe: [String], context: ModeContext,
                        changes: [CleanupDiff.Segment]) {
        task = nil
        isRunning = false
        switch outcome {
        case let .answered(answer):
            shown = Shown(answer: answer, recipe: recipe, context: context, changes: changes, said: said)
            UndoNotes.say(answer.text)
        case let .failed(reason):
            shown = nil
            problem = reason
            UndoNotes.say(reason)
        case .stopped:
            break
        }
    }

    /// Stops the one under way, if any. The result before it stays.
    func stop() {
        guard isRunning else { return }
        task?.cancel()
        task = nil
        isRunning = false
    }
}
