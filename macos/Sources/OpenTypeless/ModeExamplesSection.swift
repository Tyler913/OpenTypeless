// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import SwiftUI
import TypelessCore

// MARK: - A mode's examples (WO-195)

/// What teaches a mode besides its instruction, at the foot of the instruction's card: folded, but for its Undo, until the link
/// at the end of the instruction's line opens it (`ModeExamplesText.link`; 4.0). Open, each pair is what's said and what's
/// wanted for it, saved with the mode as it's typed (`ModeExamples`), and a ✕ with Undo; a mode with none starts on a blank one.
/// "Use as example" on the stage (`ModeStage`) adds one, which opens the fold and takes the keyboard to what's wanted, to
/// correct it. Windows: `ModeExamplesSection`.
struct ModeExamplesSection: View {
    @ObservedObject var settings: AppSettings
    /// The mode as it's kept now.
    let mode: CustomMode
    @ObservedObject private var undo = UndoFootModel.keys
    @State private var pairs: [Pair]
    @Binding var isOpen: Bool
    /// The pair that takes the keyboard as it appears, and in which field.
    @State private var fresh: (id: UUID, field: ModeExamples.Field)?

    /// A pair on the page: a blank one isn't kept until something is typed in it.
    private struct Pair: Identifiable {
        let id = UUID()
        var example: ModeExample
    }

    init(settings: AppSettings, mode: CustomMode, isOpen: Binding<Bool>) {
        self.settings = settings
        self.mode = mode
        _pairs = State(initialValue: (mode.examples ?? []).map { Pair(example: $0) })
        _isOpen = isOpen
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            if isOpen {
                CardDivider()
                list.padding(.vertical, Space.m)
            }
            UndoFoot(model: undo, list: ModeExamplesText.undoList(mode.id))
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .onChange(of: mode.examples) { _, kept in self.follow(kept ?? []) }
        .onChange(of: isOpen) { _, opened in
            if opened, self.pairs.isEmpty { self.add() }
        }
    }

    private var list: some View {
        VStack(alignment: .leading, spacing: Space.l) {
            ForEach(pairs) { pair in
                ModeExampleFields(example: pair.example, focus: fresh?.id == pair.id ? fresh?.field : nil,
                                  changed: { self.change(pair.id, to: $0) }, remove: { self.remove(pair.id) })
            }
            if pairs.count < ModeExamples.limit { addRow }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private var addRow: some View {
        HStack(spacing: Sheet.controlGap) {
            Button(L("添加示例", "Add an example")) { self.add() }
                .buttonStyle(SheetLinkButtonStyle(style: .body))
            HelpTip(text: ModeExamplesText.help, topic: ModeExamplesText.title)
            Spacer(minLength: 0)
        }
    }

    // MARK: Keeping them

    private func add() {
        guard pairs.count < ModeExamples.limit else { return }
        let pair = Pair(example: ModeExample())
        fresh = (id: pair.id, field: .said)
        pairs.append(pair)
        isOpen = true
        forgetRemovalWithoutRoom()
    }

    private func change(_ id: UUID, to example: ModeExample) {
        guard let index = pairs.firstIndex(where: { $0.id == id }) else { return }
        pairs[index].example = example
        save()
    }

    private func remove(_ id: UUID) {
        guard let index = pairs.firstIndex(where: { $0.id == id }) else { return }
        // Where it stands among those that are kept, which a blank one isn't.
        let place = ModeExamples.kept(pairs[..<index].map(\.example)).count
        let removed = ModeExamples.kept([pairs[index].example]).first
        pairs.remove(at: index)
        save()
        guard let removed else { return }
        let settings = self.settings, modeID = mode.id
        undo.offer(L("已移除示例", "Removed example"), in: ModeExamplesText.undoList(modeID)) {
            guard var current = settings.customMode(id: modeID),
                  let back = ModeExamples.inserting(removed, at: place, in: current.examples ?? []) else { return }
            current.examples = back
            settings.updateCustomMode(current)
        }
    }

    private func save() {
        guard var current = settings.customMode(id: mode.id) else { return }
        let examples = CustomModes.keptExamples(pairs.map(\.example))
        guard current.examples != examples else { return }
        current.examples = examples
        settings.updateCustomMode(current)
    }

    /// The mode's examples changed: by what was typed here, or by Undo, a trial or an import, which the page then shows. A
    /// pair that's still there keeps its fields as they are, and a blank one stays while there's room.
    private func follow(_ kept: [ModeExample]) {
        guard ModeExamples.kept(pairs.map(\.example)) != kept else { return }
        let grew = kept.count > ModeExamples.kept(pairs.map(\.example)).count
        var old = pairs
        var next: [Pair] = kept.map { example in
            if let index = old.firstIndex(where: { ModeExamples.kept([$0.example]) == [example] }) { return old.remove(at: index) }
            return Pair(example: example)
        }
        for blank in old where next.count < ModeExamples.limit && ModeExamples.kept([blank.example]).isEmpty { next.append(blank) }
        if let used = ModeExamplesMetrics.used, let pair = next.last(where: { $0.example == used }) {
            fresh = (id: pair.id, field: .wanted)
        }
        ModeExamplesMetrics.used = nil
        pairs = next
        if grew { isOpen = true }
        forgetRemovalWithoutRoom()
    }

    /// With three pairs there's no room for one removed before: Undo no longer offers what it couldn't do.
    private func forgetRemovalWithoutRoom() {
        guard pairs.count >= ModeExamples.limit, undo.current(in: ModeExamplesText.undoList(mode.id)) != nil else { return }
        undo.edited()
    }
}

/// A pair's two fields, each with its name, a counter near its limit, and the first with the pair's ✕; under them, while
/// one is empty, that the pair isn't used yet (WO-203). What's typed is the view's own until it's handed on, so taking the
/// pair away can't pull its text from under a field.
private struct ModeExampleFields: View {
    /// The field that takes the keyboard as the pair appears.
    let focus: ModeExamples.Field?
    let changed: (ModeExample) -> Void
    let remove: () -> Void
    @State private var said: String
    @State private var wanted: String

    init(example: ModeExample, focus: ModeExamples.Field?, changed: @escaping (ModeExample) -> Void, remove: @escaping () -> Void) {
        self.focus = focus
        self.changed = changed
        self.remove = remove
        _said = State(initialValue: example.said)
        _wanted = State(initialValue: example.wanted)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            head(.said, count: said.count) {
                RemoveButton(label: L("移除示例", "Remove example"), action: remove)
            }
            field(.said, $said)
            head(.wanted, count: wanted.count) { EmptyView() }
                .padding(.top, Space.xs)
            field(.wanted, $wanted)
            if let missing = ModeExamples.missing(ModeExample(said: said, wanted: wanted)) {
                Text(ModeExamplesText.unused(missing))
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .background { if focus != nil, !UISnapshots.active { ScrollsIntoView().accessibilityHidden(true) } }
        .accessibilityElement(children: .contain)
        .accessibilityLabel(L("示例", "Example"))
    }

    private func head(_ field: ModeExamples.Field, count: Int, @ViewBuilder trailing: () -> some View) -> some View {
        HStack(spacing: Sheet.controlGap) {
            Text(ModeExamplesText.name(field)).textStyle(.detail).foregroundStyle(Sheet.secondary)
            Spacer(minLength: 0)
            if let counter = CustomModeText.counter(count, limit: field.limit, from: field.limit * 3 / 4) {
                Text(counter).textStyle(.detail, numeric: true).foregroundStyle(Sheet.secondary)
            }
            trailing()
        }
    }

    private func field(_ field: ModeExamples.Field, _ text: Binding<String>) -> some View {
        NoteEditor(text: text, placeholder: "", height: 0, fadesEdges: true, fitLines: ModeExamplesMetrics.fieldLines,
                   takesFocus: focus == field)
            .accessibilityLabel(ModeExamplesText.name(field))
            .onChange(of: text.wrappedValue) { _, new in
                let typed = ModeExamples.typed(new, field)
                // Cut, the field changes once more, and that's kept.
                if typed != new {
                    text.wrappedValue = typed
                } else {
                    self.changed(ModeExample(said: self.said, wanted: self.wanted))
                }
            }
    }
}

/// Scrolls the page to what it's behind, once it's in the window and laid out: a pair added by a button further down.
private struct ScrollsIntoView: NSViewRepresentable {
    func makeNSView(context: Context) -> Probe { Probe() }
    func updateNSView(_ probe: Probe, context: Context) {}

    final class Probe: NSView {
        private var isDone = false

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            guard window != nil, !isDone else { return }
            isDone = true
            // After the fold has opened.
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.1) { [weak self] in
                guard let self, self.window != nil else { return }
                self.scrollToVisible(self.bounds)
            }
        }
    }
}

/// The section's words, and what the stage's Use as example does.
enum ModeExamplesText {
    static var title: String { L("示例", "Examples") }

    /// The link that opens and closes them: "Examples (2)", "Add an example" with none.
    static func link(_ count: Int) -> String { count == 0 ? L("添加示例", "Add an example") : heading(count) }

    /// "Examples · 2".
    static func heading(_ count: Int) -> String {
        let number = LocalNumbers.current.count(count)
        return L("示例（\(number)）", "Examples (\(number))")
    }

    static func name(_ field: ModeExamples.Field) -> String {
        switch field {
        case .said: return L("原话", "As said")
        case .wanted: return L("写成", "Written")
        }
    }

    /// Under a pair with one field filled (WO-203): a request carries it once the other is too.
    static func unused(_ missing: ModeExamples.Field) -> String {
        let field = name(missing)
        return L("填好「\(field)」后才会用到这个示例。", "Not used until “\(field)” is filled in too.")
    }

    static var help: String {
        L("示例比指令更直观：原话是什么，应该写成什么。最多 3 个。两栏都填写的示例会随指令发给整理服务商，用来示范格式和语气。",
          "An example shows what an instruction can only describe: what was said, and what should be written for it. Up to 3. Those with both fields filled go to the clean-up provider with the instruction, to show the form and the tone.")
    }

    /// The list its Undo is offered in, one a mode.
    static func undoList(_ modeID: String) -> String { "examples-" + modeID }

    /// Adds `example`, a trial's, to the mode with `id`; the page's section opens it (`follow`).
    @MainActor static func use(_ example: ModeExample, for id: String, in settings: AppSettings) {
        guard var current = settings.customMode(id: id),
              ModeExamples.refusal(of: example, beside: current.examples ?? []) == nil,
              let pair = ModeExamples.kept([example]).first else { return }
        ModeExamplesMetrics.used = pair
        current.examples = (current.examples ?? []) + [pair]
        settings.updateCustomMode(current)
    }
}

enum ModeExamplesMetrics {
    /// A field is as tall as its text, from two lines to six, then scrolls.
    static let fieldLines: ClosedRange<Int> = 2...6

    /// The pictures show the fold open (`modes-mode-examples-en.png`).
    nonisolated(unsafe) static var opensInSnapshots = false
    /// The pair a trial's result was just made into, for the page to open it. Main thread only; in memory only.
    nonisolated(unsafe) static var used: ModeExample?
}
