// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import SwiftUI
import TypelessCore

// MARK: - A mode of the speaker's own (WO-170, 4.0)

/// The pane of a mode of the speaker's own (`ModePane`): its name, which is typed in where it stands, its switch and its …; the
/// stage it's tried on, its instruction, as tall as its text, with its examples and About me at the end of that line; and how it
/// runs: its key (`key`, the page's own recorder), the keys that switch to it while speaking, its context (WO-152), its model
/// (WO-171) and the apps it runs in (`ModeApps`). Each field is kept by itself as it's typed (`CustomModes.edited`, WO-177); one
/// that isn't valid says why under it, stays as it was in the mode, and waits as it was typed for the pane to come back to it
/// (`ModeEditorMetrics.drafts`): the list's foot says so once as the pane is left. Windows: `ModeEditor`.
struct ModeEditor<Key: View, KeyProblem: View>: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    @ObservedObject private var lists: ModelLists
    /// The mode as it's kept now.
    let mode: CustomMode
    /// Just made: its name takes the keyboard, all of it selected to type over.
    let isNew: Bool
    /// What its … does besides Delete: move it, copy it.
    let actions: [RowAction]
    let delete: () -> Void
    let key: Key
    let keyProblem: KeyProblem
    @State private var name: String
    @State private var instruction: String
    @State private var picksModel = false
    @State private var showsExamples: Bool
    @State private var hoversName = false
    /// What the stage starts with: the mode's first example, else the sample of the starter it was made from.
    private let sample: ModeSample?
    @FocusState private var nameFocused: Bool

    init(settings: AppSettings, navigation: SettingsNavigation, mode: CustomMode, isNew: Bool, actions: [RowAction],
         delete: @escaping () -> Void, @ViewBuilder key: () -> Key, @ViewBuilder problem: () -> KeyProblem) {
        self.settings = settings
        self.navigation = navigation
        self.lists = navigation.modelLists
        self.mode = mode
        self.isNew = isNew
        self.actions = actions
        self.delete = delete
        self.key = key()
        self.keyProblem = problem()
        self.sample = ModeSamples.tried(examples: mode.examples, starter: ModeSamples.starter(of: mode))
        let draft = ModeEditorMetrics.drafts.draft(of: mode.id)
        _name = State(initialValue: draft?.name ?? mode.name)
        _instruction = State(initialValue: draft?.instruction ?? mode.instruction)
        _showsExamples = State(initialValue: UISnapshots.active && ModeExamplesMetrics.opensInSnapshots)
    }

    private var edit: CustomModes.Edit {
        CustomModes.edited(mode, name: name, instruction: instruction, existing: settings.customModes)
    }

    var body: some View {
        let edit = self.edit
        let sample = self.sample
        WithTrial({ TrialModel(sample) }) { trial in
            ModePane(topic: mode.name, use: use) {
                nameField(problem: edit.nameProblem)
            } controls: {
                RowSwitch(title: mode.name, isOn: isOn)
                menu(trial)
            } content: {
                ModeStage(.own(mode), trial: trial, isReady: edit.instructionProblem == nil)
                instructionCard(problem: edit.instructionProblem)
                runs
            }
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

    /// Whether a field has the text that was kept, but for the spaces around it.
    private static func shows(_ field: String, _ kept: String) -> Bool {
        field.trimmingCharacters(in: .whitespacesAndNewlines) == kept
    }

    // MARK: Its name

    /// How it's used now: with the digit while speaking, or with its own key, or that it has neither yet.
    private var use: String {
        guard mode.isOn else { return L("已关闭：按键和应用都不会运行它。", "It's off: neither its keys nor its apps run it.") }
        let hold = settings.hotkey.displayName
        if settings.modeDigits, let digit = ModeDigits.digit(of: mode.id, in: settings.customModes) {
            return L("按住 \(hold) 说话时按 \(digit)，这一段就按这个模式写。",
                     "Hold \(hold) and speak, press \(digit), and the text is written this way.")
        }
        let slot = settings.slot(of: mode.id).flatMap { ShortcutAction.customMode($0) }
        if let own = slot.flatMap({ settings.shortcut(for: $0)?.displayName }) {
            return L("按住 \(own) 说话，松开后按这个模式写好并插入。",
                     "Hold \(own) and speak; let go, and the text goes in, written this way.")
        }
        return L("设置一个按键，或选择使用它的应用。", "Set a key, or an app that uses it.")
    }

    /// The name where a built-in mode's stands, a field as soon as it's pointed at; why it isn't kept under it.
    private func nameField(problem: CustomModes.Problem?) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(alignment: .center, spacing: Space.s) {
                TextField("", text: $name)
                    .textFieldStyle(.plain)
                    .textStyle(.pageTitle)
                    .foregroundStyle(Sheet.primary)
                    .focused($nameFocused)
                    .onSubmit { self.nameFocused = false }
                    .accessibilityLabel(L("名称", "Name"))
                    .onChange(of: name) { self.save() }
                    .textRect(name)
                    .padding(.horizontal, Space.s)
                    .frame(height: Space.xxl)
                    .background {
                        RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
                            .fill(Sheet.controlFill)
                            .opacity(nameFocused || hoversName ? 1 : 0)
                    }
                    // Its text on the pane's edge, the fill round it past it.
                    .padding(.leading, -Space.s)
                    .onHover { self.hoversName = $0 }
                    .help(L("点按改名", "Click to rename"))
                    .modifier(ModeNameLanding(title: mode.name, landing: navigation.landing))
                if let counter = CustomModeText.counter(name.count, limit: CustomModes.nameLimit, from: 20) {
                    Text(counter).textStyle(.detail, numeric: true).foregroundStyle(Sheet.secondary).fixedSize()
                }
            }
            if let problem { reason(problem) }
        }
    }

    private func menu(_ trial: TrialModel) -> some View {
        ModeMenu {
            Button(TrialModel.useLastTitle) { trial.fill(TrialModel.lastDictation) }.disabled(!TrialModel.hasDictation)
            Divider()
            ForEach(actions) { action in
                Button(action.title, action: action.perform).disabled(action.refusal != nil)
                if let refusal = action.refusal { Text(refusal) }
            }
            Divider()
            Button(L("删除模式", "Delete mode")) { self.delete() }
        }
    }

    // MARK: Its instruction

    private func instructionCard(problem: CustomModes.Problem?) -> some View {
        ModePaneCard(title: L("指令", "Instruction")) {
            HStack(spacing: Space.l) {
                Button(ModeExamplesText.link(mode.examples?.count ?? 0) + " ›") { self.showsExamples.toggle() }
                    .help(ModeExamplesText.help)
                    .accessibilityValue(showsExamples ? L("已展开", "Expanded") : L("已收起", "Collapsed"))
                // Who is speaking, which the instruction can call for (WO-186).
                Button(AboutMeText.link(settings.aboutMe).title) { self.navigation.land(on: AboutMeText.anchor) }
                    .help(AboutMeText.link(settings.aboutMe).help)
            }
            .buttonStyle(SheetLinkButtonStyle())
            .fixedSize()
            // No taller than the title.
            .frame(height: Space.l)
        } content: {
            StageField(text: $instruction, label: L("指令", "Instruction"),
                       placeholder: L("例如：把我说的话写成一封回复邮件", "For example: turn what I said into a reply email"),
                       lines: ModeEditorMetrics.instructionLines, ink: Sheet.primary)
                .onChange(of: instruction) { self.save() }
                .padding(.vertical, Space.m)
            if let problem { reason(problem).padding(.bottom, Space.s) }
            if let counter = CustomModeText.counter(instruction.count, limit: CustomModes.instructionLimit, from: 1_200) {
                Text(counter)
                    .textStyle(.detail, numeric: true)
                    .foregroundStyle(Sheet.secondary)
                    .frame(maxWidth: .infinity, alignment: .trailing)
                    .padding(.bottom, Space.s)
            }
            ModeExamplesSection(settings: settings, mode: mode, isOpen: $showsExamples)
        }
    }

    /// Why a field isn't kept, under it.
    private func reason(_ problem: CustomModes.Problem) -> some View {
        Text(problem.message).textStyle(.detail).foregroundStyle(Brand.warning)
            .fixedSize(horizontal: false, vertical: true)
    }

    // MARK: How it runs

    private var runs: some View {
        RunsCard {
            RunsRow {
                CardRow(title: L("按键", "Key"), help: L("按住说话，松开后运行这个模式", "Hold to speak; let go to run the mode")) { key }
                keyProblem
            }
            digitRow
            RunsRow {
                CardRow(title: L("上下文", "Context"), help: CustomModeText.contextHelp) {
                    SheetPopUp(title: L("上下文", "Context"), selection: context, value: CustomModeText.contextName(context.wrappedValue)) {
                        ForEach(ModeContext.allCases, id: \.self) { choice in
                            Text(CustomModeText.contextName(choice)).tag(choice)
                        }
                    }
                }
            }
            RunsRow { modelRow }
            RunsRow(wide: true) { ModeAppsRow(settings: settings, mode: mode) { self.navigation.page = .apps } }
        }
        .overlay(alignment: .topTrailing) { samplePicker }
    }

    /// The keys that switch a running dictation to this mode (WO-207, `ModeDigits`): the dictation key, or a combination's
    /// modifiers, and the mode's place in the list; and the switch for all the modes, since such keys may mean something
    /// elsewhere (right ⌘ + 2, a tab).
    @ViewBuilder private var digitRow: some View {
        if let digit = ModeDigits.digit(of: mode.id, in: settings.customModes) {
            let caps = settings.hotkey.digitCaps(digit)
            RunsRow {
                CardRow(title: L("说话时", "While you speak"), help: CustomModeText.digitHelp(caps.joined(separator: " + "))) {
                    HStack(spacing: Space.m) {
                        // 4.5: the keys as text in one field ("Fn 1"), no key caps.
                        ShortcutFace(caps: caps).opacity(settings.modeDigits ? 1 : 0.5)
                        RowSwitch(title: L("说话时", "While you speak"), isOn: $settings.modeDigits)
                    }
                    .fixedSize()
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

    /// The picker as the pictures show it (`modes-mode-model-picker-en.png`): in the page, beside its row, since a popover is
    /// a window of its own that no picture holds.
    @ViewBuilder private var samplePicker: some View {
        if UISnapshots.active, ModeEditorMetrics.showsPickerInSnapshots {
            let shape = RoundedRectangle(cornerRadius: Sheet.panelRadius, style: .continuous)
            modelPicker
                .background(shape.fill(Sheet.panel))
                .overlay(shape.strokeBorder(Sheet.panelBorder, lineWidth: 1))
                .shadow(color: .black.opacity(0.2), radius: 12, y: 4)
                // Over the card, its foot where the row's button is.
                .fixedSize()
                .alignmentGuide(.top) { $0[.bottom] }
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
    /// The instruction is as tall as its text from two lines to twelve, then it scrolls.
    static let instructionLines: ClosedRange<Int> = 2...12
    /// The widest the model's button gets; a longer name is cut at its end, whole in the tooltip and the line under it.
    static let modelMax: CGFloat = 220

    /// The pictures open the model's picker (`modes-mode-model-picker-en.png`).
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
                Button(app.now.map { L("\(app.name)（现在是「\($0)」）", "\(app.name) (now \($0))") } ?? app.name) { self.add(app.id) }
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
        .background(ControlSurface(radius: Radius.tile))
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
