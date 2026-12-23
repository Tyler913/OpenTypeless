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

/// "Try it" (WO-178), the last thing under a mode's instruction and in Style's AI clean-up: a field with the last dictation
/// as it was said (`TrySample`), a button that runs it as a dictation would go (`SessionController.trial`), and under it the
/// text that came back, with the model that answered and how long it took. Nothing is sent before the button is pressed, and
/// nothing runs again by itself: a result made before the text, the instruction, the strength or a rule changed is grey and
/// says so. While it runs the button is Stop, Esc stops it (`isRunning` tells the editor, which goes back on Esc
/// otherwise), and so does leaving the page. Windows: `TryIt`.
struct TryIt: View {
    /// The mode tried; nil: the clean-up.
    private let mode: CustomMode?
    /// False while the page shows something that isn't kept, such as an instruction that's too long.
    private let isReady: Bool
    private let isRunning: Binding<Bool>
    @ObservedObject private var settings = AppSettings.shared
    @StateObject private var trial = TrialModel()
    @Environment(\.trialHost) private var host

    init(mode: CustomMode? = nil, isReady: Bool = true, isRunning: Binding<Bool> = .constant(false)) {
        self.mode = mode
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
        .onChange(of: trial.isRunning) { _, running in self.isRunning.wrappedValue = running }
        .onDisappear { self.trial.stop() }
    }

    private static var title: String { L("在这里试试", "Try it here") }

    private var heading: some View {
        HStack(spacing: Sheet.controlGap) {
            Text(Self.title).textStyle(.rowTitle).foregroundStyle(Sheet.primary)
            HelpTip(text: L("按听写的方式处理这段文字：开始时是你上一次听写的原话，可以修改。按下按钮才会发送。结果不会复制、插入或存进历史记录，费用计入本月花费。",
                            "Runs this text as a dictation would go. It starts with your last dictation as it was said, and you can change it. Nothing is sent until you press the button. The result isn't copied, inserted or kept in History; its cost counts in the month's spend."),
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

    private func result(_ shown: TrialModel.Shown) -> some View {
        let isStale = shown.recipe.map { $0 != self.recipe } ?? false
        return VStack(alignment: .leading, spacing: Space.xs) {
            Text(shown.answer.text)
                .textStyle(.reading)
                .foregroundStyle(isStale ? Sheet.secondary : Sheet.primary)
                .textSelection(.enabled)
                .fixedSize(horizontal: false, vertical: true)
            Text(isStale ? L("之后有改动——请再试一次", "Changed since — try again") : Self.line(shown))
                .textStyle(.detail)
                .foregroundStyle(Sheet.secondary)
                .fixedSize(horizontal: false, vertical: true)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    /// "gemini-3.1-flash-lite · 1.2 s": what ran and how long it took, and what a dictation would have had besides.
    private static func line(_ shown: TrialModel.Shown) -> String {
        var parts: [String] = []
        if let model = shown.answer.model, let provider = shown.answer.provider {
            parts.append(ModelsPage.shortName(model, provider))
            parts.append(HistoryDetails.seconds(shown.answer.seconds))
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
        if let mode { return request + [mode.instruction] }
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
    }

    /// The field is as tall as its text, from two lines to eight, then scrolls.
    nonisolated static let fieldLines: ClosedRange<Int> = 2...8

    /// What the pictures show as the result of a trial (`keys-mode-try-<lang>.png`, `style-try-<lang>.png`): no request is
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
            text = Self.sample?.text ?? UiLines.strengthSampleRaw
            shown = Self.sample?.shown
        } else {
            text = TrySample.text(HistoryStore.shared.records.lazy.map {
                TrySample.Candidate(status: $0.status.pruningKind, kind: $0.kind, transcript: $0.rawText)
            }, sample: UiLines.strengthSampleRaw)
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
            guard !Task.isCancelled, let self else { return }
            self.finish(outcome, recipe: recipe, context: mode?.context ?? .nothing)
        }
    }

    private func finish(_ outcome: Trial.Outcome, recipe: [String], context: ModeContext) {
        task = nil
        isRunning = false
        switch outcome {
        case let .answered(answer):
            shown = Shown(answer: answer, recipe: recipe, context: context)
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
