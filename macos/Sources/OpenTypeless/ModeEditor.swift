// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import SwiftUI
import TypelessCore

// MARK: - A mode's editor (WO-170)

/// What a mode of the speaker's own does and where it runs, on the page every mode has (`ModePage`, WO-194; WO-170: it was
/// a fold in a column), its name beside the way back (WO-187). On the left its sample (`OwnModeSample`,
/// WO-201), the name, with a counter from 20 / 24, and the instruction in a box 12 lines tall, with a counter from 1,200 / 1,500 and a link to Style's About me (WO-186), and a trial of it (`TryIt`, WO-178); on the right
/// whether it's on, its key (`key`, the page's own recorder), the apps it runs in (`ModeApps`), its context (WO-152), its
/// model (WO-171), and Delete, which the page's list can undo. Each field is kept by itself as it's typed (`CustomModes.edited`, WO-177); one that isn't valid says
/// why under it, stays as it was in the mode, and waits as it was typed for the editor to come back to it
/// (`ModeEditorMetrics.drafts`): the page's foot says so once as the editor is left. Esc, ⌘[ and a mouse's back button go back too. Windows:
/// `ModeEditor`.
struct ModeEditor<Key: View, KeyProblem: View>: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    @ObservedObject private var lists: ModelLists
    /// The mode as it's kept now.
    let mode: CustomMode
    /// Just made: its name takes the keyboard, all of it selected to type over.
    let isNew: Bool
    /// Its key is being recorded: Esc is the recorder's.
    let recordsKey: Bool
    /// The page it goes back to, by its title.
    let backTo: String
    let back: () -> Void
    let delete: () -> Void
    let key: Key
    let keyProblem: KeyProblem
    @State private var name: String
    @State private var instruction: String
    @State private var picksModel = false
    /// A trial of the mode is under way (WO-178): Esc stops it before it goes back.
    @State private var tries = false
    /// What the last trial gave while the page is open (WO-201), for the sample at its top.
    @State private var trial: ModeExample?
    /// The sample of the starter the mode was made from, while its instruction is still the starter's as the page opens; it
    /// stays as the instruction is changed.
    @State private var starterSample: ModeSample?
    @FocusState private var nameFocused: Bool

    init(settings: AppSettings, navigation: SettingsNavigation, mode: CustomMode, isNew: Bool, recordsKey: Bool,
         backTo: String, back: @escaping () -> Void, delete: @escaping () -> Void, @ViewBuilder key: () -> Key,
         @ViewBuilder problem: () -> KeyProblem) {
        self.settings = settings
        self.navigation = navigation
        self.lists = navigation.modelLists
        self.mode = mode
        self.isNew = isNew
        self.recordsKey = recordsKey
        self.backTo = backTo
        self.back = back
        self.delete = delete
        self.key = key()
        self.keyProblem = problem()
        let draft = ModeEditorMetrics.drafts.draft(of: mode.id)
        _name = State(initialValue: draft?.name ?? mode.name)
        _instruction = State(initialValue: draft?.instruction ?? mode.instruction)
        _starterSample = State(initialValue: ModeSamples.starter(for: draft?.instruction ?? mode.instruction))
    }

    var body: some View {
        ModePage(title: place, backTo: backTo, yieldsEscape: recordsKey || tries, back: back) {
            textSection
        } runs: {
            optionsSection
                .overlay(alignment: .topLeading) { samplePicker }
        }
        // The sync folder brought another computer's edit (WO-199): a field that shows what was kept shows it, and one
        // that's being typed in stays as it is.
        .onChange(of: mode.name) { old, new in if Self.shows(self.name, old) { self.name = new } }
        .onChange(of: mode.instruction) { old, new in if Self.shows(self.instruction, old) { self.instruction = new } }
        .onDisappear { self.sayWhatWasKept() }
        .onAppear {
            // What waited may be valid by now: the mode that had the name is gone.
            if ModeEditorMetrics.drafts.draft(of: mode.id) != nil { self.save() }
            guard isNew, !UISnapshots.active else { return }
            DispatchQueue.main.async { self.nameFocused = true }
        }
    }

    /// The page's title beside the way back (WO-187): the name as it's typed.
    private var place: String {
        let typed = name.trimmingCharacters(in: .whitespacesAndNewlines)
        return typed.isEmpty ? L("新建模式", "New mode") : typed
    }

    /// Whether a field has the text that was kept, but for the spaces around it.
    private static func shows(_ field: String, _ kept: String) -> Bool {
        field.trimmingCharacters(in: .whitespacesAndNewlines) == kept
    }

    // MARK: What it does

    private var textSection: some View {
        let edit = CustomModes.edited(mode, name: name, instruction: instruction, existing: settings.customModes)
        return CardSection(title: ModePageText.does) {
            OwnModeSample(sample: ModeSamples.own(examples: mode.examples, trial: trial, starter: starterSample),
                          scroll: navigation.scroll)
            CardRow(title: L("名称", "Name"), growsTrailing: true) {
                HStack(spacing: Sheet.controlGap) {
                    if let counter = CustomModeText.counter(name.count, limit: CustomModes.nameLimit, from: 20) {
                        Text(counter).textStyle(.detail, numeric: true).foregroundStyle(Sheet.secondary).fixedSize()
                    }
                    TextField("", text: $name)
                        .sheetField()
                        .frame(minWidth: ModeEditorMetrics.nameMin, idealWidth: ModeEditorMetrics.nameMin,
                               maxWidth: ModeEditorMetrics.nameMax)
                        .focused($nameFocused)
                        .accessibilityLabel(L("名称", "Name"))
                        .onChange(of: name) { self.save() }
                }
            }
            if let problem = edit.nameProblem {
                reason(problem).padding(.bottom, RowMetrics.sheetVerticalPadding)
            }
            CardDivider()
            VStack(alignment: .leading, spacing: Space.s) {
                HStack(spacing: Sheet.controlGap) {
                    Text(L("指令", "Instruction")).textStyle(.rowTitle).foregroundStyle(Sheet.primary)
                    Spacer(minLength: 0)
                    if let counter = CustomModeText.counter(instruction.count, limit: CustomModes.instructionLimit, from: 1_200) {
                        Text(counter).textStyle(.detail, numeric: true).foregroundStyle(Sheet.secondary)
                    }
                    // Who is speaking, which the instruction can call for (WO-186); no taller than the label.
                    Button(AboutMeText.link(settings.aboutMe).title) { self.navigation.land(on: AboutMeText.anchor) }
                        .buttonStyle(SheetLinkButtonStyle())
                        .frame(height: Space.l)
                        .help(AboutMeText.link(settings.aboutMe).help)
                }
                // The text fades at the edges it's scrolled past (WO-133). The box is always as tall as its most lines, so
                // the page doesn't move under the hands that type in it.
                NoteEditor(text: $instruction,
                           placeholder: L("例如：把我说的话写成一封回复邮件", "For example: turn what I said into a reply email"),
                           height: 0, fadesEdges: true, fitLines: ModeEditorMetrics.instructionLines)
                    .accessibilityLabel(L("指令", "Instruction"))
                    .onChange(of: instruction) { self.save() }
                if let problem = edit.instructionProblem { reason(problem) }
                ModeExamplesSection(settings: settings, mode: mode)
            }
            .padding(.top, RowMetrics.sheetVerticalPadding)
            .padding(.bottom, Space.m)
            TryIt(mode: mode, isReady: edit.instructionProblem == nil, isRunning: $tries) { self.trial = $0 }
        }
    }

    /// Why a field isn't kept, under it.
    private func reason(_ problem: CustomModes.Problem) -> some View {
        Text(problem.message).textStyle(.detail).foregroundStyle(Brand.warning)
            .fixedSize(horizontal: false, vertical: true)
    }

    // MARK: How it runs

    private var optionsSection: some View {
        CardSection(title: ModePageText.runs) {
            CardRow(title: L("开", "On"), isOn: isOn)
            CardDivider()
            CardRow(title: L("按键", "Key"), help: L("按住说话，松开后运行这个模式", "Hold to speak; let go to run the mode")) { key }
            keyProblem
            digitRow
            CardDivider()
            ModeAppsRow(settings: settings, mode: mode) { self.navigation.page = .apps }
            CardDivider()
            CardRow(title: L("上下文", "Context"), help: CustomModeText.contextHelp) {
                SheetPopUp(title: L("上下文", "Context"), selection: context, value: CustomModeText.contextName(context.wrappedValue)) {
                    ForEach(ModeContext.allCases, id: \.self) { choice in
                        Text(CustomModeText.contextName(choice)).tag(choice)
                    }
                }
            }
            CardDivider()
            modelRow
            CardDivider()
            HStack(spacing: 0) {
                Button(L("删除模式", "Delete mode")) { self.delete() }
                    .buttonStyle(SheetLinkButtonStyle())
                Spacer(minLength: 0)
            }
            .frame(minHeight: RowMetrics.sheetMinHeight)
        }
    }

    /// The keys that switch a running dictation to this mode (WO-207, `ModeDigits`): the dictation key, or a combination's
    /// modifiers, and the mode's place in the list; and the switch for all the modes, since such keys may mean something
    /// elsewhere (right ⌘ + 2, a tab).
    @ViewBuilder private var digitRow: some View {
        if let digit = ModeDigits.digit(of: mode.id, in: settings.customModes) {
            let caps = settings.hotkey.digitCaps(digit)
            CardDivider()
            CardRow(title: L("说话时", "While you speak"), help: CustomModeText.digitHelp(caps.joined(separator: " "))) {
                HStack(spacing: Space.m) {
                    KeyCaps(caps: caps).fixedSize().opacity(settings.modeDigits ? 1 : 0.5)
                    RowSwitch(title: L("说话时", "While you speak"), isOn: $settings.modeDigits)
                }
            }
        }
    }

    private var isOn: Binding<Bool> {
        let id = mode.id
        return Binding(get: { self.settings.customMode(id: id)?.isOn ?? false }, set: { self.settings.setCustomMode(id, on: $0) })
    }

    /// The context chosen (WO-152); "Nothing" is kept as none, as a mode from before it.
    private var context: Binding<ModeContext> {
        Binding(get: { self.mode.context ?? .nothing }, set: { choice in
            self.change { $0.context = choice == .nothing ? nil : choice }
        })
    }

    // MARK: The model (WO-171)

    /// The model's row: what the mode uses, short, and under it the whole ID, the clean-up's model, or whose model it is
    /// when the clean-up's provider is another now (WO-166).
    private var modelRow: some View {
        let choice = ModeModel(mode: mode, cleanUp: settings.polishModel, provider: settings.polishProvider)
        return VStack(alignment: .leading, spacing: 0) {
            CardRow(title: L("模型", "Model"), subtitle: choice.detail, help: CustomModeText.modelHelp, detailBelow: true) {
                Button { self.picksModel = true } label: {
                    Text(choice.value)
                        .truncationMode(.tail)
                        .fitProbe(choice.value, .body)
                }
                .buttonStyle(SheetButtonStyle(popUp: true))
                .frame(maxWidth: ModeEditorMetrics.modelMax, alignment: .trailing)
                .help(choice.id)
                .accessibilityLabel(L("模型", "Model"))
                .accessibilityValue(choice.value)
                .popover(isPresented: $picksModel, arrowEdge: .bottom) { modelPicker }
            }
            if let note = choice.note {
                Text(note)
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .padding(.bottom, RowMetrics.sheetVerticalPadding)
            }
        }
    }

    /// The clean-up provider's models, searched (`ModelPicker`), "Same as clean-up" over them. They're fetched as it opens.
    private var modelPicker: some View {
        let provider = settings.polishProvider
        let choice = ModeModel(mode: mode, cleanUp: settings.polishModel, provider: provider)
        let model = Binding<String>(get: { choice.applies ? choice.id : "" }, set: { self.choose($0) })
        let loading = lists.isLoading(provider, settings: settings)
        return ModelPicker(model: model, provider: provider, models: lists.models(of: provider, settings: settings),
                           emptyNote: loading ? L("正在获取模型…", "Getting the models…")
                               : L("填写 API Key 后可浏览模型", "Add an API key to browse models"),
                           close: { self.picksModel = false }) {
            ModelPickerRow(title: ModeModel.sameAsCleanUp, detail: ModelsPage.shortName(settings.polishModel, provider),
                           checked: !choice.applies) {
                self.choose(nil)
                self.picksModel = false
            }
        }
        .task(id: provider) { await self.lists.load(provider, settings: self.settings) }
    }

    /// Keeps the model chosen from the clean-up's provider; nil: the clean-up's own.
    private func choose(_ model: String?) {
        guard let current = settings.customMode(id: mode.id) else { return }
        let chosen = CustomModes.choosing(model, from: settings.polishProvider, for: current)
        guard chosen != current else { return }
        _ = settings.updateCustomMode(chosen)
    }

    /// The picker as the pictures show it (`keys-mode-model-picker-en.png`): in the page, beside its row, since a popover is
    /// a window of its own that no picture holds.
    @ViewBuilder private var samplePicker: some View {
        if UISnapshots.active, ModeEditorMetrics.showsPickerInSnapshots {
            let shape = RoundedRectangle(cornerRadius: Sheet.panelRadius, style: .continuous)
            modelPicker
                .background(shape.fill(Sheet.panel))
                .overlay(shape.strokeBorder(Sheet.panelBorder, lineWidth: 1))
                .shadow(color: .black.opacity(0.2), radius: 12, y: 4)
                .offset(x: -(ModelPickerMetrics.width + Space.m), y: Space.xxxl)
        }
    }

    // MARK: Keeping it

    /// Changes the mode as it's kept now, when `change` changes anything.
    private func change(_ change: (inout CustomMode) -> Void) {
        guard let current = settings.customMode(id: mode.id) else { return }
        var changed = current
        change(&changed)
        guard changed != current else { return }
        _ = settings.updateCustomMode(changed)
    }

    /// Keeps what was typed, each field by itself; one that isn't valid waits in `ModeEditorMetrics.drafts` (WO-177).
    private func save() {
        guard let current = settings.customMode(id: mode.id) else { return }
        let edit = CustomModes.edited(current, name: name, instruction: instruction, existing: settings.customModes)
        ModeEditorMetrics.drafts.note(edit, name: name, instruction: instruction)
        guard edit.mode != current else { return }
        _ = settings.updateCustomMode(edit.mode)
    }

    /// The editor is left with a field that couldn't be kept: the page's foot says what the mode still has. Not for a mode
    /// that's gone.
    private func sayWhatWasKept() {
        guard let kept = settings.customMode(id: mode.id), let line = ModeEditorMetrics.drafts.keptLine(kept) else { return }
        UndoFootModel.keys.tell(line, in: ShortcutPage.modesUndoList)
    }
}

enum ModeEditorMetrics {
    /// The instruction's box is always this many lines tall, then scrolls.
    static let instructionLines: ClosedRange<Int> = 12...12
    /// The name's field, beside its label: room for `CustomModes.nameLimit` characters.
    static let nameMin: CGFloat = 200
    static let nameMax: CGFloat = 240
    /// The widest the model's button gets; a longer name is cut at its end, whole in the tooltip and the line under it.
    static let modelMax: CGFloat = 220

    /// The pictures open the model's picker (`keys-mode-model-picker-en.png`).
    nonisolated(unsafe) static var showsPickerInSnapshots = false
    /// What was typed in the modes' editors and couldn't be kept (WO-177), for as long as the app runs. Main thread only.
    nonisolated(unsafe) static var drafts = ModeDrafts()
}

// MARK: Where it runs

/// "Runs in": the apps whose profile names the mode (`ModeApps`), each a chip with a ✕ that sets the app back to the
/// clean-up and changes nothing else in its profile, at most six and then "and 2 more ›", which opens Apps. Add app offers the
/// apps that already have a profile, one that runs another mode saying so, and "Another app…" the ones Apps' own Add app does
/// (`AppChooser`, WO-177): the one chosen gets a profile with this mode and nothing else changed.
private struct ModeAppsRow: View {
    @ObservedObject var settings: AppSettings
    let mode: CustomMode
    let openApps: () -> Void

    var body: some View {
        let apps = ModeApps.apps(of: mode.id, in: settings.appProfiles)
        let shown = ModeApps.shown(apps, limit: ModeApps.shownLimit)
        VStack(alignment: .leading, spacing: 0) {
            CardRow(title: L("运行于", "Runs in"), subtitle: apps.isEmpty ? Self.explanation : nil,
                    help: apps.isEmpty ? nil : Self.explanation, detailBelow: true) {
                addMenu
            }
            if !apps.isEmpty {
                ChipFlow {
                    ForEach(shown.apps) { app in
                        ModeAppChip(name: app.name) { self.remove(app.id) }
                    }
                    if shown.more > 0 {
                        Button(L("还有 \(shown.more) 个", "and \(shown.more) more") + " ›", action: openApps)
                            .buttonStyle(SheetLinkButtonStyle(style: .body))
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.bottom, Space.m)
            }
        }
    }

    private static var explanation: String {
        L("在这里的应用里，听写快捷键会运行这个模式，而不是整理。", "In the apps here, the dictation shortcut runs this mode instead of the clean-up.")
    }

    private var addMenu: some View {
        let candidates = ModeApps.candidates(for: mode.id, in: settings.appProfiles, modes: settings.customModes)
        return Menu {
            ForEach(candidates) { app in
                Button(app.now.map { L("\(app.name) · 现在是「\($0)」", "\(app.name) · now \($0)") } ?? app.name) { self.add(app.id) }
            }
            if !candidates.isEmpty { Divider() }
            Button(L("其他应用…", "Another app…")) { self.chooseAnother() }
        } label: {
            Text(L("添加应用", "Add app"))
        }
        .menuStyle(.button)
        .buttonStyle(SheetButtonStyle(popUp: true))
        .menuIndicator(.hidden)
        .fixedSize()
    }

    private func add(_ profileID: String) {
        apply(ModeApps.adding(mode.id, to: profileID, in: settings.appProfiles))
    }

    /// Apps' chooser, once this menu has closed.
    private func chooseAnother() {
        DispatchQueue.main.async {
            AppChooser.show(taken: self.settings.appProfiles) { bundleID, name in
                // The file panel may outlive the mode.
                guard self.settings.customMode(id: self.mode.id) != nil else { return }
                UndoFootModel.apps.edited()
                self.add(self.settings.addAppProfile(bundleID: bundleID, name: name).id)
            }
        }
    }

    private func remove(_ profileID: String) {
        apply(ModeApps.removing(mode.id, from: profileID, in: settings.appProfiles))
    }

    /// Keeps a changed profile, as an edit on Apps does: a removal there can no longer be undone over it.
    private func apply(_ profile: AppProfile?) {
        guard let profile else { return }
        UndoFootModel.apps.edited()
        settings.updateAppProfile(profile)
    }
}

/// An app the mode runs in: its name and a ✕.
private struct ModeAppChip: View {
    let name: String
    let remove: () -> Void

    var body: some View {
        HStack(spacing: Space.xs) {
            Text(name)
                .textStyle(.body)
                .foregroundStyle(Sheet.primary)
                .lineLimit(1)
                .truncationMode(.tail)
                .fitProbe(name, .body)
            Button(action: remove) {
                Image(systemName: "xmark")
                    .font(.icon(IconSize.small, weight: .semibold))
                    .foregroundStyle(Sheet.secondary)
                    .frame(width: IconSize.medium, height: IconSize.medium)
                    .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .help(L("从「\(name)」移除", "Remove from \(name)"))
            .accessibilityLabel(L("从「\(name)」移除", "Remove from \(name)"))
        }
        .padding(.leading, Space.m)
        .padding(.trailing, Space.s)
        .frame(height: StyleChipMetrics.height)
        .background(Capsule().fill(Sheet.controlFill))
    }
}

// MARK: Its model

/// What a mode's Model row says (WO-171): the model it uses, short, the whole of it or the clean-up's under it, and, when
/// its model is another provider's than the clean-up's now (WO-166), that it runs on the clean-up's. Windows: `ModeModel`.
struct ModeModel {
    /// The mode's own model's ID, or the clean-up's while it has none.
    let id: String
    /// The row's value: "Same as clean-up", or the model's name without its provider.
    let value: String
    /// The line under it: the clean-up's model, or the whole ID when the value leaves something out.
    let detail: String?
    /// Why the mode's own model isn't used now; nil when it is.
    let note: String?
    /// The mode's own model is the clean-up provider's, so its requests ask for it; otherwise the clean-up's model runs, and
    /// the picker ticks "Same as clean-up" (WO-177).
    let applies: Bool

    static var sameAsCleanUp: String { L("与整理相同", "Same as clean-up") }

    init(mode: CustomMode, cleanUp: String, provider: ProviderID) {
        guard let own = CustomModes.keptModel(mode.model) else {
            id = cleanUp
            value = Self.sameAsCleanUp
            detail = ModelsPage.shortName(cleanUp, provider)
            note = nil
            applies = false
            return
        }
        let short = ModelsPage.shortName(own, provider)
        id = own
        value = short
        applies = CustomModes.model(of: mode, provider: provider) != nil
        if applies {
            detail = short == own ? nil : own
            note = nil
        } else {
            let theirs = mode.modelProvider.map { ProviderID(rawValue: $0)?.displayName ?? $0 } ?? ""
            detail = nil
            note = L("\(own) 是 \(theirs) 的模型。整理现在用 \(provider.displayName)，所以这个模式用整理的模型。",
                     "\(own) is \(theirs)'s. Clean-up uses \(provider.displayName) now, so this mode uses the clean-up's model.")
        }
    }
}

// MARK: - Going back

/// Esc, ⌘[ and a mouse's back button take a page shown in another's place back (WO-170). A local monitor, as `PageUndoKeys`,
/// so it sees Esc before a text field takes it. Esc stays with what needs it: a shortcut being recorded (`yieldsEscape`), an
/// input method composing, a search field, and any popover or menu, which has a window of its own. `onlyEscape`: Esc alone,
/// for what it stops (`TryIt`).
struct BackKeys: NSViewRepresentable {
    let yieldsEscape: Bool
    var onlyEscape = false
    let action: () -> Void

    func makeNSView(context: Context) -> Probe { Probe() }

    func updateNSView(_ probe: Probe, context: Context) {
        probe.yieldsEscape = yieldsEscape
        probe.onlyEscape = onlyEscape
        probe.action = action
    }

    static func dismantleNSView(_ probe: Probe, coordinator: ()) { probe.stop() }

    final class Probe: NSView {
        var yieldsEscape = false
        var onlyEscape = false
        var action: () -> Void = {}
        private var monitor: Any?

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            stop()
            guard window != nil, !UISnapshots.active else { return }
            monitor = NSEvent.addLocalMonitorForEvents(matching: [.keyDown, .otherMouseDown]) { [weak self] event in
                guard let self, event.window === self.window, self.goesBack(event) else { return event }
                self.action()
                return nil
            }
        }

        func stop() {
            if let monitor { NSEvent.removeMonitor(monitor) }
            monitor = nil
        }

        private func goesBack(_ event: NSEvent) -> Bool {
            if event.type == .otherMouseDown { return event.buttonNumber == 3 && !onlyEscape }
            let modifiers = event.modifierFlags.intersection(.deviceIndependentFlagsMask).subtracting([.capsLock, .numericPad, .function])
            // By the character, as ⌘Z: layouts move the bracket around.
            if modifiers == .command { return !onlyEscape && event.charactersIgnoringModifiers == "[" }
            guard event.keyCode == 53, modifiers.isEmpty, !yieldsEscape else { return false }
            guard let text = window?.firstResponder as? NSTextView else { return true }
            return !text.hasMarkedText() && !(text.delegate is NSSearchField)
        }
    }
}
