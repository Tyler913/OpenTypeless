// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import SwiftUI
import TypelessCore

// MARK: - Try it (WO-178, 4.0)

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

/// What a trial runs what was said as (`SessionController.trial`): each of the five kinds of mode.
enum TrialKind {
    case cleanUp
    case mode(CustomMode)
    /// `earlier`: the questions before this one, oldest first.
    case ask(earlier: [AskTurn])
    /// `selection`: the text selected, which is changed or asked about.
    case edit(selection: String)
    case translate(TranslationTarget)
}

/// Whose stage it is.
enum TrialSubject {
    case dictate, ask, edit
    /// Into the language with this code, or the name typed for another.
    case translate(String)
    case own(CustomMode)

    var ownMode: CustomMode? {
        if case let .own(mode) = self { return mode }
        return nil
    }

    var isDictate: Bool {
        if case .dictate = self { return true }
        return false
    }

    var isEdit: Bool {
        if case .edit = self { return true }
        return false
    }

    var isAsk: Bool {
        if case .ask = self { return true }
        return false
    }
}

/// "Try it" in the stage at the top of every mode's pane (WO-178; 4.0: all five kinds). What's said is a field, which starts with
/// the mode's sample (Edit selection has a second one over it, the text selected), and the sample's result stands on the right.
/// The button runs it as a dictation would go (`SessionController.trial`), and what came back takes the sample's place, with the
/// model that answered, how long it took and what it cost under it, Copy, and for a mode of the speaker's own "Use as example"
/// (WO-195). Nothing is sent before the button is pressed, and nothing runs again by itself: a result made before the text, the
/// instruction, the strength or a rule changed is grey and says so. The last result stays, dimmed, while another is on its way, so
/// the page doesn't jump. While it runs the button is Stop, Esc stops it, and so does leaving the pane. Windows: `ModeStage`.
struct ModeStage: View {
    let subject: TrialSubject
    @ObservedObject var trial: TrialModel
    /// False while the pane shows something that isn't kept, such as an instruction that's too long.
    var isReady = true
    @ObservedObject private var settings = AppSettings.shared
    /// What's said is being typed in, on Dictate's pane, where it otherwise stands with what clean-up drops struck through.
    @State private var types = false
    /// "Change a few words" was pressed: the field shows before anything was tried.
    @State private var opened = false
    @Environment(\.trialHost) private var host
    @Environment(\.settingsLanding) private var landing

    init(_ subject: TrialSubject, trial: TrialModel, isReady: Bool = true) {
        self.subject = subject
        self.trial = trial
        self.isReady = isReady
    }

    var body: some View {
        content
        // 4.5: in from the column's sides as the sections' rows are, so the field's fill stays inside the column. Compact,
        // a line of the head's, on its edge.
        .padding(.horizontal, isCompact ? 0 : Sheet.panelInset)
        .modifier(LandingTarget(landing: landsHere, scrollID: SettingsLanding.rowScrollID))
        .background { if trial.isRunning { EscapeKey { self.trial.stop() }.accessibilityHidden(true) } }
        .onChange(of: trial.text) { _, text in
            let cut = TrySample.cut(text)
            if cut.count != text.count { self.trial.text = cut }
        }
        .onChange(of: trial.selected) { _, text in
            let cut = TrySample.cut(text)
            if cut.count != text.count { self.trial.selected = cut }
        }
        .onChange(of: trial.isRunning) { _, running in
            // What came back stands with its changes marked.
            if !running { self.types = false }
        }
        .onDisappear { self.trial.stop() }
    }

    /// 4.5: before anything is tried the page shows the button alone, no sample sentence (the demo is the onboarding's and
    /// History's); what's said and what's written appear with a trial, a text put in, or "Change a few words".
    private var isCompact: Bool {
        !opened && trial.isSample && trial.shown == nil && !trial.isRunning && trial.problem == nil
    }

    @ViewBuilder private var content: some View {
        if isCompact {
            // 4.6: links on the line under the pane's description, not a row of its own with a button (it floated).
            HStack(spacing: Space.l) {
                // 4.7: with no key only the key's link (a disabled Try it beside it read as a second, paler link).
                if lacksKey {
                    keyLink
                } else {
                    Button(L("试一下", "Try it")) { self.start() }
                        .buttonStyle(SheetLinkButtonStyle())
                        .fixedSize()
                        .disabled(!canRun)
                        .help(Self.help)
                    Button(L("改几个字再试", "Change a few words")) {
                        self.opened = true
                        if self.subject.isDictate { self.types = true }
                    }
                    .buttonStyle(SheetLinkButtonStyle())
                    .fixedSize()
                }
                Spacer(minLength: 0)
            }
            // Up to the description, the head's own spacing under it (the head ends `Space.l` lower).
            .padding(.top, -(Space.l - Space.xs))
        } else {
            // 4.4: no panel of its own on a mode's page; what's said over what's written, close, as a block of the page. 4.5:
            // the button under what's written, so the two sides stand together.
            Stage(state: state, framed: false, saidLabel: saidLabel, gotLabel: subject.isAsk ? L("回答", "Answer") : StageLabel.got,
                  hint: hint, line: line, note: note, earlier: trial.earlier, footLast: true) {
                said
            } got: {
                got
            } button: {
                button
            } actions: {
                if let shown = trial.shown {
                    if let mode = subject.ownMode { useAsExample(shown, mode) }
                    CopyResult(text: shown.answer.text)
                }
            }
        }
    }

    static var title: String { L("试用", "Try it out") }

    /// Search's "Try it here" (Dictate's).
    private var landsHere: SettingsLanding? {
        guard subject.isDictate, let landing, landing.anchor.section == HomeMode.dictate.title,
              landing.anchor.row == Self.title else { return nil }
        return landing
    }

    // MARK: What's said

    private var saidLabel: String {
        switch subject {
        case .ask: return L("问题", "What you ask")
        case .edit: return StageLabel.selected
        case .dictate, .translate, .own: return StageLabel.said
        }
    }

    @ViewBuilder private var said: some View {
        if subject.isEdit {
            StageField(text: $trial.selected, label: L("选中的文字", "Selected text"), lines: 1...6, ink: Sheet.primary)
                .background {
                    // As a selection in a text, with the field's own fill and edge over it.
                    RoundedRectangle(cornerRadius: Space.xs, style: .continuous)
                        .fill(Brand.selection)
                        .padding(.horizontal, -Space.xs)
                }
                .padding(.top, Space.s)
                .padding(.bottom, Space.m)
        }
        if let struck, !types {
            Button { self.types = true } label: {
                Text(struck)
                    .textStyle(.reading)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: .infinity, alignment: .topLeading)
                    .contentShape(Rectangle())
                    // Where the field's text stands, so nothing moves as it's clicked into.
                    .padding(.vertical, Space.s)
            }
            .buttonStyle(.plain)
            .accessibilityLabel(Self.title)
            .accessibilityValue(trial.text)
        } else {
            // 4.5: the field's fill reaches 8 pt past its text; this keeps it 4 pt under the label, off the label.
            StageField(text: $trial.text, label: Self.title, lines: TrialModel.fieldLines, takesFocus: types)
                .padding(.vertical, Space.s)
        }
    }

    /// Dictate's sentence with the words clean-up drops struck through: the sample's at the strength chosen, or what the result
    /// shown was made of; nil once either is out of date, and on the other panes, where the result is a rewrite.
    private var struck: AttributedString? {
        guard subject.isDictate, trial.problem == nil else { return nil }
        if let shown = trial.shown {
            guard !isStale, !shown.changes.isEmpty else { return nil }
            return TrialMarks.struck(shown.changes)
        }
        return trial.isSample ? StrengthText.before(settings.polishStrength) : nil
    }

    // MARK: What came of it

    @ViewBuilder private var got: some View {
        if let shown = trial.shown {
            result(shown)
        } else if subject.isDictate, trial.sample != nil {
            strengthSample
        } else if let sample = trial.sample {
            StageText(sample.got, isStale: !trial.isSample)
        } else {
            Text(L("试用后，结果显示在这里。", "The result shows here."))
                .textStyle(.reading)
                .foregroundStyle(Sheet.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
    }

    @ViewBuilder private func result(_ shown: TrialModel.Shown) -> some View {
        if subject.isDictate, !isStale, CleanupDiff.hasChanges(shown.changes) {
            StageText(marked: TrialMarks.added(shown.changes))
                // The marks are visual only: VoiceOver reads the text and then what changed.
                .accessibilityElement(children: .ignore)
                .accessibilityLabel(CleanupComparisons.spoken(shown.changes))
            if let caption = CleanupComparisons.caption(shown.changes) {
                Text(caption)
                    .textStyle(.detail, numeric: true)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        } else {
            StageText(shown.answer.text, isStale: isStale)
        }
    }

    /// What the strength chosen makes of the sample, as tall as the tallest of the four, so the stage keeps its height as the
    /// strength changes (WO-180).
    private var strengthSample: some View {
        ZStack(alignment: .topLeading) {
            ForEach(PolishStrength.allCases) { strength in
                strengthResult(strength).hidden().accessibilityHidden(true)
            }
            strengthResult(settings.polishStrength)
                .foregroundStyle(trial.isSample ? Sheet.primary : Sheet.secondary)
                .textSelection(.enabled)
        }
    }

    private func strengthResult(_ strength: PolishStrength) -> some View {
        Text(StrengthText.result(strength))
            .textStyle(.stage)
            .fixedSize(horizontal: false, vertical: true)
    }

    // MARK: The foot

    private var state: StageState {
        if trial.isRunning { return .running }
        if let problem = trial.problem { return .error(problem) }
        return trial.shown == nil ? .sample : .result
    }

    /// The result was made before something it depends on changed. In the pictures it never is.
    private var isStale: Bool {
        guard !trial.isRunning, let made = trial.shown?.recipe else { return false }
        return made != recipe
    }

    /// "Change a few words"; the counter near the most a trial takes. No hint beside the way to a missing key.
    private var hint: String? {
        if lacksKey { return nil }
        let count = max(trial.text.count, subject.isEdit ? trial.selected.count : 0)
        return CustomModeText.counter(count, limit: TrySample.limit, from: 1_800) ?? L("改几个字再试", "Change a few words")
    }

    /// The button, and why it's off when it's for want of a key, which opens the provider's card.
    @ViewBuilder private var button: some View {
        HStack(spacing: Space.m) {
            Button(trial.isRunning ? L("停止", "Stop") : L("试一下", "Try it")) {
                if self.trial.isRunning { self.trial.stop() } else { self.start() }
            }
            .buttonStyle(StageButtonStyle())
            .disabled(!trial.isRunning && !canRun)
            .help(Self.help)
            if lacksKey { keyLink }
        }
    }

    private static var help: String {
        L("按下按钮才会发送。结果不会插入，也不会存进历史记录，点「复制」才会复制；费用计入本月花费。",
          "Nothing is sent until you press the button. The result isn't inserted or kept in History, and it's copied only when you press Copy; its cost counts in the month's spend.")
    }

    private var keyLink: some View {
        let provider = settings.polishProvider.displayName
        return Button { self.openProvider() } label: {
            Text(L("\(provider) 还没有配置 API Key", "\(provider) has no API key yet") + " ›")
                .lineLimit(2)
                .multilineTextAlignment(.leading)
                .fixedSize(horizontal: false, vertical: true)
        }
        .buttonStyle(SheetLinkButtonStyle())
    }

    /// Under a result: what ran, or that something changed since.
    private var line: String? {
        guard let shown = trial.shown else { return nil }
        return isStale ? L("已修改，再试一次", "Changed. Try again") : Self.line(shown)
    }

    /// WO-205: what the capsule would say after a dictation.
    private var note: String? {
        guard !isStale, let answer = trial.shown?.answer else { return nil }
        return answer.fault?.note(missing: answer.missing)
    }

    /// Makes what was said and what came out an example of the mode, to correct where the examples are (WO-195). Off, its
    /// tooltip says why.
    private func useAsExample(_ shown: TrialModel.Shown, _ mode: CustomMode) -> some View {
        let example = ModeExample(said: shown.said ?? trial.text, wanted: shown.answer.text)
        let refusal = ModeExamples.refusal(of: example, beside: mode.examples ?? [])
        // The tooltip is the row's, so it's there while the button is off.
        return HStack(spacing: 0) {
            Button(L("用作示例", "Use as example")) { ModeExamplesText.use(example, for: mode.id, in: self.settings) }
                .buttonStyle(SheetLinkButtonStyle())
                .fixedSize(horizontal: true, vertical: false)
                .disabled(refusal != nil || trial.isRunning)
                .accessibilityHint(refusal?.message ?? "")
        }
        .contentShape(Rectangle())
        .help(refusal?.message ?? L("把原话和结果加为示例，可再修改", "Adds the original and this result as an example to edit"))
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
        return parts.joined(separator: ListLine.itemSeparator)
    }

    // MARK: Running it

    /// Whether there's a request to make at all: with the clean-up off the text goes in as it was said.
    private var asks: Bool { !subject.isDictate || settings.polishStrength != .off }

    private var lacksKey: Bool {
        guard asks, !UISnapshots.active || TrialModel.picture == nil else { return false }
        return settings.polishEndpoint == nil || !settings.isConfigured(settings.polishProvider)
    }

    private var canRun: Bool {
        isReady && host != nil && kind != nil && !lacksKey && !Self.isBlank(trial.text)
            && !(subject.isEdit && Self.isBlank(trial.selected))
    }

    private static func isBlank(_ text: String) -> Bool {
        text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    /// What it runs as; nil for a translation into a language that isn't named yet.
    private var kind: TrialKind? {
        switch subject {
        case .dictate: return .cleanUp
        case .ask: return .ask(earlier: trial.earlier.map { [AskTurn(question: $0.said, answer: $0.got)] } ?? [])
        case .edit: return .edit(selection: trial.selected)
        case let .translate(language): return TranslationTarget(language).map { .translate($0) }
        case let .own(mode): return .mode(mode)
        }
    }

    /// What the result depends on that can change on the page. Kept in memory only.
    private var recipe: [String] {
        let dictation = settings.globalDictationSettings
        let own = subject.ownMode.flatMap { CustomModes.model(of: $0, provider: self.settings.polishProvider) }
        let request = [trial.text, settings.polishProvider.rawValue, own ?? settings.polishModel, dictation.language]
        switch subject {
        case let .own(mode):
            let about = settings.aboutMe
            let examples = ModeExamples.sent(mode.examples ?? []).flatMap { [$0.said, $0.wanted] }
            return request + [mode.instruction, about.name, about.signOff, about.work] + examples
        case .ask:
            return request + [trial.earlier?.said ?? "", dictation.extraInstructions]
        case .edit:
            return request + [trial.selected, dictation.extraInstructions]
        case let .translate(language):
            return request + [language, dictation.extraInstructions]
        case .dictate:
            return request + [dictation.effectiveStrength.rawValue, dictation.extraInstructions]
        }
    }

    private func start() {
        guard canRun, let kind, let host else { return }
        trial.run(kind, recipe: recipe, with: host.controller)
    }

    private func openProvider() {
        let provider = settings.polishProvider
        host?.navigation.land(on: SettingsAnchor(page: .ai, section: provider.displayName, scrollID: provider.id))
    }
}

/// What clean-up changed, on the stage's two sides (WO-187, 4.0; a fold under the result before): what it dropped is struck
/// through where it was said, what it added underlined where it's written. Quieter than History's comparison, which has both in
/// one text.
enum TrialMarks {
    static func struck(_ segments: [CleanupDiff.Segment]) -> AttributedString {
        segments.filter { $0.kind != .added }.reduce(into: AttributedString()) { text, segment in
            guard segment.kind == .removed else { return text.append(AttributedString(segment.text)) }
            // The words struck, the spaces round them plain (round 13a).
            let parts = CleanupDiff.strikeParts(segment.text)
            var body = AttributedString(parts.body)
            body[AttributeScopes.SwiftUIAttributes.StrikethroughStyleAttribute.self] = Text.LineStyle.single
            text.append(AttributedString(parts.lead) + body + AttributedString(parts.trail))
        }
    }

    static func added(_ segments: [CleanupDiff.Segment]) -> AttributedString {
        segments.filter { $0.kind != .removed }.reduce(into: AttributedString()) { text, segment in
            var run = AttributedString(segment.text)
            if segment.kind == .added {
                run[AttributeScopes.SwiftUIAttributes.UnderlineStyleAttribute.self] = Text.LineStyle(pattern: .solid, color: Brand.caret)
            }
            text.append(run)
        }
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

/// Esc, for as long as it's in the window, wherever the page's focus is: what a trial under way is stopped with. A local monitor,
/// as `PageUndoKeys`, so it sees Esc before a text field takes it, and before a list and its detail go back on it. Esc stays with an
/// input method composing, a search field, and any popover or menu, which has a window of its own.
private struct EscapeKey: NSViewRepresentable {
    let action: () -> Void

    func makeNSView(context: Context) -> Probe { Probe() }

    func updateNSView(_ probe: Probe, context: Context) { probe.action = action }

    static func dismantleNSView(_ probe: Probe, coordinator: ()) { probe.stop() }

    final class Probe: NSView {
        var action: () -> Void = {}
        private var monitor: Any?

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            stop()
            guard window != nil, !UISnapshots.active else { return }
            monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] event in
                guard let self, event.window === self.window, self.isEscape(event) else { return event }
                self.action()
                return nil
            }
        }

        func stop() {
            if let monitor { NSEvent.removeMonitor(monitor) }
            monitor = nil
        }

        private func isEscape(_ event: NSEvent) -> Bool {
            let modifiers = event.modifierFlags.intersection(.deviceIndependentFlagsMask).subtracting([.capsLock, .numericPad, .function])
            guard event.keyCode == 53, modifiers.isEmpty else { return false }
            guard let text = window?.firstResponder as? NSTextView else { return true }
            return !text.hasMarkedText() && !(text.delegate is NSSearchField)
        }
    }
}

/// One pane's trial: its texts, the one under way, and what the last one gave. All of it goes with the pane.
@MainActor
final class TrialModel: ObservableObject {
    struct Shown {
        let answer: Trial.Answer
        /// What it was made with (`ModeStage.recipe`); nil in the pictures, where it's never out of date.
        let recipe: [String]?
        /// What the mode takes in a dictation and a trial doesn't read.
        let context: ModeContext
        /// The clean-up's result compared with what was said (WO-187), worked out off the main thread; empty for a mode's.
        var changes: [CleanupDiff.Segment] = []
        /// The text it was run on, which "Use as example" takes (WO-195); nil in the pictures, where it's the field's.
        var said: String? = nil
    }

    /// The field is as tall as its text up to eight lines, then scrolls.
    nonisolated static let fieldLines: ClosedRange<Int> = 1...8

    /// What the pictures show as the result of a trial (`modes-try-<lang>.png`, `modes-dictate-<lang>.png`): no request is
    /// made for them.
    nonisolated(unsafe) static var picture: (text: String, shown: Shown)?

    @Published var text: String
    /// Edit selection: the text selected.
    @Published var selected: String
    /// Ask: the question before this one, and its answer.
    @Published private(set) var earlier: StageTurn?
    /// What stands on the stage before the first trial; nil: nothing of its own to show.
    @Published private(set) var sample: ModeSample?
    @Published private(set) var isRunning = false
    @Published private(set) var shown: Shown?
    /// Why the last one gave nothing.
    @Published private(set) var problem: String?
    private var task: Task<Void, Never>?

    /// Starts with `sample`; without one (a mode of the speaker's own that has no example) with their last dictation.
    init(_ sample: ModeSample?, after earlier: ModeSample? = nil) {
        self.sample = sample
        self.earlier = earlier.map { StageTurn(said: $0.said, got: $0.got) }
        selected = sample?.selected ?? ""
        if UISnapshots.active {
            // The pictures don't depend on what History holds.
            text = Self.picture?.text ?? sample?.said ?? UiLines.trialSampleRaw
            shown = Self.picture?.shown
        } else {
            text = sample?.said ?? Self.lastDictation
        }
    }

    /// The sample stands as it was: what's on the right is what comes of what's on the left.
    var isSample: Bool {
        guard let sample else { return false }
        return text == sample.said && selected == sample.selected ?? ""
    }

    /// Another sample for the same pane (Translate, into another language); what was typed or tried stays.
    func show(_ new: ModeSample) {
        let untouched = isSample
        sample = new
        guard untouched, shown == nil, !isRunning else { return }
        text = new.said
        selected = new.selected ?? ""
    }

    /// Puts `said` in the field, alone: no sample, no question before it, no result.
    func fill(_ said: String, selected: String = "") {
        stop()
        sample = nil
        earlier = nil
        shown = nil
        problem = nil
        text = said
        self.selected = selected
    }

    // MARK: The speaker's own words (WO-178)

    /// The last dictation as it was said, or the page's own sentence while there's none.
    static var lastDictation: String { TrySample.text(candidates, sample: UiLines.trialSampleRaw) }

    static var useLastTitle: String { L("用上一次听写", "Use last dictation") }

    /// What went in for it, which is what one would select and change.
    static var lastInsertion: String { TrySample.selection(candidates, sample: ModeSamples.edit.selected ?? "") }

    /// Whether History has a dictation to start with.
    static var hasDictation: Bool { !TrySample.text(candidates, sample: "").isEmpty }

    private static var candidates: some Sequence<TrySample.Candidate> {
        HistoryStore.shared.records.lazy.map {
            TrySample.Candidate(status: $0.status.pruningKind, kind: $0.kind, transcript: $0.rawText, text: $0.outputText)
        }
    }

    // MARK: Running

    func run(_ kind: TrialKind, recipe: [String], with controller: SessionController) {
        guard !isRunning else { return }
        isRunning = true
        problem = nil
        let said = text
        task = Task { [weak self] in
            let outcome = await controller.trial(said, as: kind)
            // Stopped, or the pane is gone: another one may be under way.
            guard !Task.isCancelled else { return }
            var changes: [CleanupDiff.Segment] = []
            if case .cleanUp = kind, case let .answered(answer) = outcome { changes = await Self.changes(from: said, to: answer.text) }
            guard !Task.isCancelled, let self else { return }
            self.finish(outcome, of: said, recipe: recipe, context: Self.context(of: kind), changes: changes)
        }
    }

    private static func context(of kind: TrialKind) -> ModeContext {
        if case let .mode(mode) = kind { return mode.context ?? .nothing }
        return .nothing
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
