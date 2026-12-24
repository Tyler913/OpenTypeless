// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import Combine
import SwiftUI
import TypelessCore
import UniformTypeIdentifiers

// MARK: - Shortcut

/// Records a new hotkey from the settings window. Local event monitors run on the main thread.
final class HotkeyRecorder: ObservableObject {
    @Published var isRecording = false
    @Published var message: String?
    var onRecorded: ((Hotkey) -> Void)?
    /// False for an action's shortcut, which fires as its keys go down: a modifier on its own would fire with every
    /// other shortcut that uses it.
    var allowsModifierOnly = true

    private var monitor: Any?
    private var observers: [NSObjectProtocol] = []
    private var pendingModifier: Int64?
    private var sawKeyDown = false

    func start() {
        guard !isRecording else { return }
        isRecording = true
        message = nil
        pendingModifier = nil
        HotkeyMonitor.shared.isSuspended = true
        monitor = NSEvent.addLocalMonitorForEvents(matching: [.keyDown, .flagsChanged]) { [weak self] event in
            self?.handle(event) ?? event
        }
        // The dictation shortcut is off while recording, so recording mustn't outlive the settings window (whose page
        // also stops it on disappearing), nor go on while another app is in front, where no key would ever reach it.
        let center = NotificationCenter.default
        observers = [center.addObserver(forName: NSApplication.didResignActiveNotification, object: nil, queue: .main) { [weak self] _ in
            self?.stop()
        }]
        if let window = NSApp.keyWindow {
            observers.append(center.addObserver(forName: NSWindow.willCloseNotification, object: window, queue: .main) { [weak self] _ in
                self?.stop()
            })
        }
    }

    func stop() {
        // A page has two recorders (the dictation hotkey's, the actions'): stopping the idle one mustn't switch the
        // dictation shortcut back on while the other is recording.
        guard isRecording else { return }
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = nil
        observers.forEach(NotificationCenter.default.removeObserver)
        observers = []
        isRecording = false
        HotkeyMonitor.shared.isSuspended = false
    }

    private static func nsFlag(for keyCode: Int64) -> NSEvent.ModifierFlags {
        switch keyCode {
        case 54, 55: return .command
        case 58, 61: return .option
        case 59, 62: return .control
        case 56, 60: return .shift
        case 63: return .function
        default: return []
        }
    }

    private func handle(_ event: NSEvent) -> NSEvent? {
        let code = Int64(event.keyCode)
        if event.type == .flagsChanged {
            guard Hotkey.modifierKeys[code] != nil else { return nil }
            if event.modifierFlags.contains(Self.nsFlag(for: code)) {
                pendingModifier = code
                sawKeyDown = false
            } else if pendingModifier == code, !sawKeyDown {
                if allowsModifierOnly {
                    finish(Hotkey(keyCode: code, isModifierOnly: true))
                } else {
                    message = ShortcutConflict.modifierOnly.message
                }
            }
            return nil
        }

        sawKeyDown = true
        let mods = event.modifierFlags.intersection([.command, .option, .control, .shift])
        if code == 53, mods.isEmpty { stop(); return nil }
        if mods.isEmpty, Hotkey.functionKeys[code] == nil {
            message = allowsModifierOnly
                ? L("单独的字母键会影响正常打字，请搭配 ⌃ ⌥ ⇧ ⌘ 使用，或者只按一个修饰键 / F1–F20。",
                    "A plain key would break normal typing — combine it with ⌃ ⌥ ⇧ ⌘, or press a single modifier / F1–F20.")
                : L("单独的字母键会影响正常打字，请搭配 ⌃ ⌥ ⇧ ⌘ 使用，或者用 F1–F20。",
                    "A plain key would break normal typing — combine it with ⌃ ⌥ ⇧ ⌘, or use F1–F20.")
            return nil
        }
        var flags: CGEventFlags = []
        if mods.contains(.command) { flags.insert(.maskCommand) }
        if mods.contains(.option) { flags.insert(.maskAlternate) }
        if mods.contains(.control) { flags.insert(.maskControl) }
        if mods.contains(.shift) { flags.insert(.maskShift) }
        finish(Hotkey(keyCode: code, modifiers: flags.rawValue, isModifierOnly: false,
                      keyLabel: Hotkey.label(forKeyCode: code, characters: event.charactersIgnoringModifiers)))
        return nil
    }

    private func finish(_ hotkey: Hotkey) {
        stop()
        onRecorded?(hotkey)
    }
}

struct ShortcutPage: View {
    @ObservedObject var settings: AppSettings
    /// The landings, which close a mode's editor; and the way back from it, which is one.
    @ObservedObject var navigation: SettingsNavigation
    @StateObject private var recorder = HotkeyRecorder()
    /// Records the actions' shortcuts; `recordingAction` says whose.
    @StateObject private var actionRecorder = HotkeyRecorder()
    @State private var recordingAction: ShortcutAction?
    /// Whether the dictation key is held down now, so its chip can show it: live proof the key works.
    @StateObject private var held = HeldKeyWatcher()
    /// The Modes card's own rows (Ask's, Edit selection's and Translate's), which stack their keys together or not at all
    /// (WO-123).
    @StateObject private var modeFamily = RowFamily()
    /// The speaker's modes' rows (WO-133): a family of their own, so their switches line up with each other.
    @StateObject private var customFamily = RowFamily()
    /// Undo for a deleted mode of the speaker's own (WO-125), in the Modes card's foot.
    @ObservedObject private var undo = UndoFootModel.keys
    /// The mode of the speaker's own whose editor is in the page's place (WO-170); nil: the page, or `opened`.
    @State private var editing: ModeEdited?
    /// The built-in mode whose page is in the page's place (WO-194).
    @State private var opened: HomeMode?
    /// How far the rows were scrolled when one of them was opened; nil: it was opened from elsewhere.
    @State private var rowsOffset: CGFloat?
    /// Dictate's trial is running: Esc stops it before it goes back.
    @State private var tries = false
    /// The row that has the keyboard focus after its page closed: a mode's ID (`rowID` of a built-in one), or `Self.newMode`.
    @FocusState private var focusedRow: String?
    /// New mode's chooser is open (WO-188).
    @State private var choosesMode = false

    /// A mode whose editor is open, and whether it was just made.
    private struct ModeEdited: Equatable {
        let id: String
        var isNew = false
        /// The mode as it was made, when it was made blank (WO-188): left without an instruction, it isn't kept.
        var blank: CustomMode?
    }

    /// The modes with a page of their own besides the speaker's, in the Modes card's order.
    private static let builtIn: [HomeMode] = [.dictate, .ask, .editSelection, .translate]

    /// On the rows, or on the mode's page a landing asks for (Home's tiles, search, AI providers' and Style's strength), so the
    /// rows don't show first.
    init(settings: AppSettings, navigation: SettingsNavigation) {
        self.settings = settings
        self.navigation = navigation
        let anchor = navigation.landing?.anchor
        _opened = State(initialValue: anchor.flatMap { Self.builtInMode(for: $0) })
        _editing = State(initialValue: anchor.flatMap { Self.ownMode(for: $0, in: settings) } ?? Self.editedInSnapshots)
    }

    /// The built-in mode whose page `anchor` is on: its section is the mode's name. The mode's row is in Modes.
    private static func builtInMode(for anchor: SettingsAnchor) -> HomeMode? {
        guard anchor.page == .modes else { return nil }
        return builtIn.first { $0.title == anchor.section }
    }

    /// The speaker's own mode whose editor `anchor` opens.
    private static func ownMode(for anchor: SettingsAnchor, in settings: AppSettings) -> ModeEdited? {
        guard anchor.page == .modes, anchor.opens, let name = anchor.row else { return nil }
        return settings.customModes.first { $0.name == name }.map { ModeEdited(id: $0.id) }
    }

    /// A built-in mode's row, as `focusedRow` names it.
    private static func rowID(_ mode: HomeMode) -> String { "builtIn.\(mode)" }

    /// The mode the pictures open the editor of.
    private static var editedInSnapshots: ModeEdited? {
        guard let name = ModeRowMetrics.openCustomInSnapshots else { return nil }
        return AppSettings.shared.customModes.first { $0.name == name }.map { ModeEdited(id: $0.id) }
    }

    /// A warning when the dictation hotkey takes the send key's presses (see `SendKey.isTaken`).
    private var sendKeyWarning: String? {
        let hotkey = settings.hotkey
        guard settings.sendKey.isTaken(byHotkeyKey: hotkey.keyCode, isModifierOnly: hotkey.isModifierOnly, codes: SendKey.codes) else {
            return nil
        }
        return L("听写快捷键也用到了这个键，录音时会先被当作听写快捷键，发送键就不起作用了。请换一个发送键或快捷键。",
                 "Your dictation shortcut uses this key too, and while recording it's read as the shortcut first, so the send key won't work. Pick another send key or shortcut.")
    }

    /// Whether the dictation key or an action's shortcut takes a shortcut every app knows.
    private var shadowsCommonShortcut: Bool {
        settings.hotkey.shadowsCommonShortcut
            || ShortcutAction.allCases.contains(where: { settings.shortcut(for: $0)?.shadowsCommonShortcut == true })
    }

    private static var shadowsText: String {
        L("这个组合会在所有应用里覆盖同名的系统快捷键。", "This combination overrides the same shortcut in every app.")
    }

    var body: some View {
        Group {
            if let editing, let mode = settings.customMode(id: editing.id) {
                editor(mode, isNew: editing.isNew).id(editing.id)
            } else if let opened {
                builtInPage(opened).id(opened)
            } else {
                keysPage
            }
        }
        .undoFootKeys(undo)
        .onAppear {
            held.hotkey = settings.hotkey
            held.start()
        }
        .onChange(of: settings.hotkey) { held.hotkey = settings.hotkey }
        // A landing is on a mode's page, or on the page's rows (search, the way back), which closes the one that's open.
        .onChange(of: navigation.landing?.serial) {
            guard let anchor = self.navigation.landing?.anchor, anchor.page == .modes else { return }
            _ = self.settleBlank()
            self.rowsOffset = nil
            self.editing = Self.ownMode(for: anchor, in: self.settings)
            self.opened = Self.builtInMode(for: anchor)
        }
        // WO-177: a click on the page's own name in the sidebar goes back to its rows.
        .onChange(of: navigation.clicksOnShownPage) { self.closeShown() }
        .onChange(of: editing) { self.stopRecording() }
        .onChange(of: opened) {
            self.stopRecording()
            self.tries = false
        }
        .onDisappear {
            recorder.stop()
            actionRecorder.stop()
            held.stop()
            // A blank mode left by way of the sidebar (WO-188): the page opens on its rows next time, so nothing is.
            if self.settleBlank() { self.editing = nil }
        }
    }

    /// A key being recorded, and what was wrong with the last one, stay on the page they're on.
    private func stopRecording() {
        recorder.stop()
        recorder.message = nil
        actionRecorder.stop()
        actionRecorder.message = nil
    }

    /// Round 11: a quiet sheet in two columns. WO-169: the left column is the keys, the right one the modes. Left, the
    /// dictation key with how it works as its foot, then Finish and send (the send key and Press Return together) and the
    /// other shortcuts, which stay there however many modes there are. Right, one Modes card, the family Home shows (one
    /// name each, Home's): the built-in ones, Dictate first, each with its keys, its switch and a › to its page (WO-194), then
    /// the speaker's own, and New mode. Below `Sheet.twoColumnsFrom` one column: the dictation key, the modes,
    /// Finish and send, the other shortcuts.
    private var keysPage: some View {
        PageScaffold(page: .modes, wide: true) {
            SheetColumns {
                dictationSection
                if let message = recorder.message { warning(message) }
                if shadowsCommonShortcut {
                    warning(Self.shadowsText)
                }
            } right: {
                modesSection
                // Ask's refusals under the card its row is in (WO-98), the other actions' under theirs. A custom mode's
                // are said under its row, or in its editor's Key row (WO-125).
                if recordingAction == .ask, let message = actionRecorder.message { warning(message) }
            } last: {
                sendSection
                    .staysInLeftColumn()
                VStack(alignment: .leading, spacing: Space.xl) {
                    actionsSection
                    if recordingAction?.isHeld != true, let message = actionRecorder.message { warning(message) }
                }
                .staysInLeftColumn()
            }
            .overlayPreferenceValue(NewModeRowBounds.self) { row in self.sampleChooser(beside: row) }
        }
    }

    // MARK: A mode's page (WO-170, WO-194)

    /// The page a mode's page goes back to: the one it was opened from, or this one's rows.
    private var backTo: String { (navigation.origin?.page ?? .modes).title }

    private func editor(_ mode: CustomMode, isNew: Bool) -> some View {
        let action = settings.slot(of: mode.id).flatMap { ShortcutAction.customMode($0) }
        let recording = action != nil && actionRecorder.isRecording && recordingAction == action
        return ModeEditor(settings: settings, navigation: navigation, mode: mode, isNew: isNew, recordsKey: recording, backTo: backTo,
                          back: { self.closeEditor(of: mode) }, delete: { self.deleteMode(mode) }) {
            if let action { modeKeyControls(action, recording: recording) }
        } problem: {
            if let message = refusal(of: action) {
                Text(message).textStyle(.detail).foregroundStyle(Brand.warning)
                    .fixedSize(horizontal: false, vertical: true)
                    .padding(.bottom, RowMetrics.sheetVerticalPadding)
            }
        }
    }

    private func open(_ mode: CustomMode, isNew: Bool = false, blank: Bool = false) {
        undo.endNote()
        rowsOffset = navigation.scroll.offset
        navigation.forgetOrigin()
        editing = ModeEdited(id: mode.id, isNew: isNew, blank: blank ? mode : nil)
    }

    /// The editor of a mode made blank is left (WO-188): with an instruction typed the mode is kept; without one it goes, true
    /// here. What else was set for it (its name, its key, an app) can be undone; one nothing was done with goes in silence.
    private func settleBlank() -> Bool {
        guard let blank = editing?.blank, let now = settings.customMode(id: blank.id) else { return false }
        // One that isn't valid waits as it was typed.
        let typed = ModeEditorMetrics.drafts.draft(of: now.id)?.instruction ?? now.instruction
        guard !ModeList.keepsBlank(instruction: typed) else {
            settings.finishCustomMode(now.id)
            return false
        }
        let runsInApps = !ModeApps.apps(of: now.id, in: settings.appProfiles).isEmpty
        guard let removed = settings.deleteCustomMode(now.id) else { return false }
        if now != blank || removed.key != nil || runsInApps {
            offerUndo(of: removed, name: now.name)
        } else {
            undo.endNote()
        }
        return true
    }

    /// Back from the editor, to the page it was opened from; here, to its row: lit a moment, where it was, with VoiceOver on it
    /// and the keyboard's focus on its ›. From a blank one that isn't kept, to New mode. `toRows`: to this page's rows,
    /// wherever it was opened from.
    private func closeEditor(of mode: CustomMode, toRows: Bool = false) {
        let gone = settleBlank()
        if !toRows, let origin = navigation.origin { return navigation.goBack(to: origin) }
        editing = nil
        if gone {
            if let rowsOffset { navigation.scroll.restore(rowsOffset) }
            return focus(Self.newMode)
        }
        landOnRow(settings.customMode(id: mode.id)?.name ?? mode.name)
        focus(mode.id)
    }

    private func open(_ mode: HomeMode) {
        undo.endNote()
        rowsOffset = navigation.scroll.offset
        navigation.forgetOrigin()
        opened = mode
    }

    /// As `closeEditor`, for a built-in mode.
    private func close(_ mode: HomeMode, toRows: Bool = false) {
        if !toRows, let origin = navigation.origin { return navigation.goBack(to: origin) }
        opened = nil
        landOnRow(mode.title)
        focus(Self.rowID(mode))
    }

    /// Back to the rows from whatever is in their place.
    private func closeShown() {
        if let editing, let mode = settings.customMode(id: editing.id) {
            closeEditor(of: mode, toRows: true)
        } else if let opened {
            close(opened, toRows: true)
        }
    }

    /// Lands on a mode's row: the page as it was left where the row was opened, else scrolled to it.
    private func landOnRow(_ row: String) {
        navigation.land(on: SettingsAnchor(page: .modes, section: HomeMode.sectionTitle, row: row), scrolls: rowsOffset == nil)
        if let rowsOffset { navigation.scroll.restore(rowsOffset) }
        rowsOffset = nil
    }

    /// Gives `row` the keyboard's focus once the page is back in its place.
    private func focus(_ row: String) {
        DispatchQueue.main.async { self.focusedRow = row }
    }

    /// Why the key just recorded for `action`, a custom mode's, was refused; nil when it wasn't.
    private func refusal(of action: ShortcutAction?) -> String? {
        action != nil && recordingAction == action ? actionRecorder.message : nil
    }

    /// A refused shortcut or a clash, flat under the section it's about.
    private func warning(_ text: String) -> some View {
        Banner(symbol: "exclamationmark.triangle.fill", color: .orange, text: text) { EmptyView() }
    }

    // MARK: The shortcuts (left)

    /// The dictation key as the section's first row (round 11: the round 9 hero flattened): its keys as a chip that opens
    /// the ready-made keys, Record and (once changed) Reset before it, always in sight (round 11a: they showed only under
    /// the pointer). Under it the ready-made keys side by side, one click each, as 2.15.0's key caps were. Then, with Fn,
    /// the emoji-picker hint; and how the key works as the card's foot (WO-169).
    private var dictationSection: some View {
        let hotkey = settings.hotkey
        return CardSection(title: L("听写快捷键", "Dictation shortcut")) {
            dictationKeyRow(L("开始听写", "Start dictating"))
            CardDivider()
            CardRow(title: L("常用按键", "Common keys")) { presetPicker }
            if hotkey == .fn {
                // A hint about the Fn key, on the section that picks it. Windows puts its AltGr note under this section.
                CardDivider()
                CardRow(icon: "globe", title: L("轻点 Fn 可能会弹出表情面板", "Tapping Fn may open the emoji picker"),
                        help: L("建议把「系统设置 → 键盘 → 按下 🌐 键时」设为「不执行任何操作」，避免轻点 Fn 时弹出表情面板。",
                                "Set System Settings → Keyboard → “Press 🌐 key to” → “Do Nothing”, so tapping Fn doesn’t open the emoji picker.")) {
                    Button(L("打开键盘设置", "Keyboard Settings")) { Permissions.openKeyboardSettings() }
                        .buttonStyle(SheetLinkButtonStyle())
                }
            }
            CardDivider()
            howItWorks
        }
    }

    /// The dictation key, set here and on Dictate's page (WO-194), under the name each gives it.
    private func dictationKeyRow(_ title: String) -> some View {
        let recording = recorder.isRecording
        var actions: [RowAction] = []
        if recording {
            actions.append(RowAction(title: L("取消", "Cancel")) { self.recorder.stop() })
        } else {
            actions.append(RowAction(title: L("录制", "Record"), label: L("录制快捷键", "Record shortcut")) { self.recordHotkey() })
            if settings.hotkey != .fn {
                actions.append(RowAction(title: L("恢复默认", "Reset")) {
                    self.recorder.stop()
                    self.settings.hotkey = .fn
                })
            }
        }
        // What the key can be, behind the row's "?" (WO-169: it was a line under the card).
        return ShortcutRow(title: title,
                           help: L("可以是单个修饰键（如 Fn、右 ⌘），也可以是组合键（如 ⌥ Space、F5）",
                                   "A single modifier (Fn, right ⌘…) or a combination (⌥ Space, F5…)"),
                           actions: actions, revealed: true) {
            if recording {
                RecordingChip()
            } else {
                keyMenu
            }
        }
    }

    /// How the dictation key works, in a line at the card's foot (WO-169: it was a section of three rows): hold, tap and
    /// Esc, with their key caps, and each said in full behind the "?". Home's "How it works ›" and search land on it as on
    /// the section it was.
    private var howItWorks: some View {
        let title = L("用法", "How it works")
        let landing = navigation.landing.flatMap { $0.anchor.section == title ? $0 : nil }
        let ways = L("按住说话", "Hold to talk") + " · " + L("轻点免手持", "Tap for hands-free")
        return ChipFlow(spacing: Space.m, lineSpacing: Space.xs) {
            HStack(spacing: Space.s) {
                KeyCaps(caps: settings.hotkey.keyCaps).fixedSize().accessibilityHidden(true)
                Text(ways)
                    .textStyle(.detail)
                    .fixedSize(horizontal: false, vertical: true)
                    .fitProbe(ways, .detail)
            }
            HStack(spacing: Space.s) {
                KeyCaps(caps: ["esc"]).fixedSize()
                Text(L("取消", "Cancel")).textStyle(.detail)
            }
            .accessibilityElement(children: .combine)
            HelpTip(text: Self.howItWorksHelp(tapOnce: tapOnceLine), topic: title)
        }
        .foregroundStyle(Sheet.secondary)
        .frame(maxWidth: .infinity, minHeight: RowMetrics.sheetMinHeight - 2 * RowMetrics.sheetVerticalPadding, alignment: .leading)
        .padding(.vertical, RowMetrics.sheetVerticalPadding)
        .modifier(LandingTarget(landing: landing, scrollID: SettingsLanding.sectionScrollID))
    }

    /// Hold, tap and Esc in full, a paragraph each.
    private static func howItWorksHelp(tapOnce: String) -> String {
        let hold = L("按住说话", "Hold to talk") + "\n"
            + L("按住快捷键说话，松开后自动整理并插入到光标处", "Hold the shortcut while you speak; release to clean up and insert")
        let tap = L("轻点一下：免手持", "Tap once: hands-free") + "\n" + tapOnce
        let esc = L("Esc 取消", "Esc to cancel") + "\n" + L("录音或处理过程中随时取消", "Cancel any time while recording or processing")
        return [hold, tap, esc].joined(separator: "\n\n")
    }

    /// Tap once's line (WO-123): with the pause stop on (WO-115), that a pause ends it too, with the setting's value.
    private var tapOnceLine: String {
        let pause = SilenceStop.choice(settings.handsFreePause)
        guard pause > 0 else { return L("适合长段口述，说完再按一次结束", "For long dictation — press again when done") }
        let seconds = SilenceStop.title(pause)
        return L("适合长段口述，说完再按一次或停顿 \(seconds) 结束", "For long dictation — press again, or pause \(seconds), when done")
    }

    /// The dictation key's chip: its keys, filled as a pop-up; a click opens the ready-made keys (and a recorded one) to
    /// pick from, and Record shortcut. While the key is held, an amber edge round it.
    private var keyMenu: some View {
        let hotkey = settings.hotkey
        let choices = Hotkey.presets + (Hotkey.presets.contains(hotkey) ? [] : [hotkey])
        let chosen = Binding<Int>(
            get: { choices.firstIndex(of: settings.hotkey) ?? 0 },
            set: { index in
                guard choices.indices.contains(index), choices[index] != settings.hotkey else { return }
                recorder.stop()
                setHotkey(choices[index])
            })
        return Menu {
            Picker(L("听写快捷键", "Dictation shortcut"), selection: chosen) {
                ForEach(choices.indices, id: \.self) { index in
                    Text(choices[index].displayName).tag(index)
                }
            }
            .pickerStyle(.inline)
            .labelsHidden()
            Divider()
            Button(L("录制快捷键", "Record shortcut")) { recordHotkey() }
        } label: {
            KeyCaps(caps: hotkey.keyCaps)
        }
        .menuStyle(.button)
        .buttonStyle(SheetButtonStyle(popUp: true))
        .menuIndicator(.hidden)
        .fixedSize()
        .overlay {
            RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
                .strokeBorder(Brand.voice, lineWidth: 1)
                .opacity(held.isHeld ? 1 : 0)
                .animation(Motion.reduced ? nil : Motion.quick, value: held.isHeld)
                .allowsHitTesting(false)
                .accessibilityHidden(true)
        }
        .help(hotkey.displayName)
        .accessibilityLabel(L("听写快捷键", "Dictation shortcut"))
        .accessibilityValue(hotkey.displayName)
    }

    /// The ready-made dictation keys side by side (Fn · Right ⌘ · Right ⌥ · Right ⌃), the chosen one selected; none is
    /// while a recorded key is in use. One click picks one.
    private var presetPicker: some View {
        let presets = Hotkey.presets
        let chosen = Binding<Int>(
            get: { presets.firstIndex(of: settings.hotkey) ?? -1 },
            set: { index in
                guard presets.indices.contains(index), presets[index] != settings.hotkey else { return }
                recorder.stop()
                setHotkey(presets[index])
            })
        // The sheet's own segments, as Send key's below (round 11b): the system's segmented picker drew a grey selection.
        return SheetSegmented(L("常用按键", "Common keys"), selection: chosen, options: Array(presets.indices)) { index in
            presets[index].displayName
        }
        .fixedSize()
    }

    /// Records a new dictation key. An action's keys would start a dictation instead, and the action would never fire.
    private func recordHotkey() {
        actionRecorder.stop()
        recorder.onRecorded = { recorded in
            self.setHotkey(recorded)
        }
        recorder.start()
    }

    /// Makes `hotkey` the dictation key, unless an action's shortcut is the same keys (Ask's key may be a modifier on its
    /// own, WO-105): that action would never fire, and the reason is shown instead.
    private func setHotkey(_ hotkey: Hotkey) {
        let map = settings.recordedShortcutMap
        let taken = hotkey.isModifierOnly
            ? map.heldModifierAction(hotkey.keyCode)
            : map.action(keyCode: hotkey.chord.keyCode, modifiers: hotkey.chord.modifiers)
        if let taken {
            recorder.message = ShortcutConflict.action(taken).message
        } else {
            recorder.message = nil
            settings.hotkey = hotkey
        }
    }

    /// The actions with a shortcut of their own, a row each, as the dictation key's. Ask is beside Start dictating.
    private var actionsSection: some View {
        CardSection(title: L("更多快捷键", "More shortcuts"),
                    help: L("在两次听写之间按下时生效。可以是 ⌃ ⌥ ⇧ ⌘ 组合键（如 ⌃⌘V），也可以是 F1–F20。",
                            "They work between dictations. Use a combination with ⌃ ⌥ ⇧ ⌘ (⌃⌘V…) or F1–F20.")) {
            ForEach(Array(Self.moreActions.enumerated()), id: \.element) { index, action in
                if index > 0 { CardDivider() }
                actionRow(action)
            }
        }
    }

    /// The actions under More shortcuts: every one but Ask, which is a mode of its own (WO-98).
    private static let moreActions = ShortcutAction.oneShot

    // MARK: The modes (right, WO-105, WO-169)

    /// The modes as Home lists them, under Home's names (`HomeMode`), but Live preview (Recording & text) and Learn my style
    /// (Style), which are set where they work: Dictate, Ask, Edit selection and Translate, each with a › to its page; then the
    /// speaker's own modes under a quiet heading, New mode (with the examples under it while there are none, WO-188), and the
    /// foot that undoes a deleted one.
    private var modesSection: some View {
        CardSection(title: HomeMode.sectionTitle) {
            builtInRows
            CardDivider()
            yourModesHeading
            ForEach(settings.customModes) { custom in
                customModeRow(custom)
                CardDivider()
            }
            newModeRow
            starters
            UndoFoot(model: undo, list: Self.modesUndoList)
        }
    }

    @ViewBuilder private var builtInRows: some View {
        let keyCaps = settings.hotkey.keyCaps
        builtInRow(.dictate, line: strengthLine) { KeyCaps(caps: keyCaps) }
        CardDivider()
        // Ask (WO-98) has no switch: it's on while it has a key, whose chip opens the ready-made ones (WO-169).
        builtInRow(.ask) { askKeyControls }
        CardDivider()
        builtInRow(.editSelection, isOn: $settings.commandModeEnabled) {
            Chord(keys: keyCaps + [settings.commandChord.keyCap])
        }
        CardDivider()
        builtInRow(.translate, line: "→ " + translationTarget, isOn: $settings.translationEnabled) {
            Chord(keys: keyCaps + [settings.translationChord.keyCap])
        }
    }

    /// A built-in mode's row: its glyph, its name with at most one line of what it's set to, its keys, its switch and a › to
    /// its page, which a click anywhere else on the row opens too.
    private func builtInRow<Keys: View>(_ mode: HomeMode, line: String? = nil, isOn: Binding<Bool>? = nil,
                                        @ViewBuilder keys: () -> Keys) -> some View {
        let id = Self.rowID(mode)
        return ModeLine(title: mode.title, symbol: ModeRowMetrics.symbol(mode), page: mode.page, line: line, isOn: isOn,
                        family: modeFamily.member(id),
                        end: .opens(focus: $focusedRow, row: id, action: { self.open(mode) })) {
            keys()
        }
        .onDisappear { self.modeFamily.remove(id) }
    }

    /// Dictate's line: "Standard clean-up".
    private var strengthLine: String {
        guard settings.polishStrength != .off else { return L("不整理", "No clean-up") }
        let strength = settings.polishStrength.displayName
        return L("整理：\(strength)", "\(strength) clean-up")
    }

    // MARK: The speaker's own modes (WO-125)

    /// "Your modes · 3 of 6" over the speaker's modes, a quiet heading inside the card (WO-169: they were a section of their
    /// own), with the help WO-125 wrote. With no modes, one line of what a mode is under it. "Your modes" in search and the
    /// panel lands here.
    private var yourModesHeading: some View {
        let count = settings.customModes.count
        let name = L("你的模式", "Your modes")
        let title = count == 0 ? name : L("你的模式 · \(count) / \(CustomModes.limit)", "Your modes · \(count) of \(CustomModes.limit)")
        let landing = navigation.landing.flatMap { $0.anchor.section == HomeMode.sectionTitle && $0.anchor.row == name ? $0 : nil }
        return VStack(alignment: .leading, spacing: Space.xs) {
            HStack(spacing: Space.xs) {
                Text(title)
                    .textStyle(.sectionLabel)
                    .foregroundStyle(Sheet.secondary)
                    .accessibilityAddTraits(.isHeader)
                HelpTip(text: L("你自己的模式按你写的指令改写你说的话：按住它的按键说话，松开后结果插入到光标处。指令会和你说的话一起发给整理模型。",
                                "A mode of your own rewrites what you say as your instruction asks: hold its key and speak, and the result goes in at the cursor. The instruction is sent with what you say to the clean-up model."),
                        topic: name)
            }
            if count == 0 {
                Text(L("你自己的模式会按你的要求改写你说的话，有自己的按键。", "A mode of your own rewrites what you say the way you ask, with a key of its own."))
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.top, Space.m)
        .padding(.bottom, Space.xs)
        .modifier(LandingTarget(landing: landing, scrollID: SettingsLanding.rowScrollID))
    }

    /// The name of the modes' list for its Undo foot.
    static let modesUndoList = "modes"
    /// New mode's row, as `focusedRow` names it.
    private static let newMode = "new"

    /// A custom mode's row (WO-169): `sparkles` in the page's hue, the name, the apps it runs in under it when there are any,
    /// its key's chip, its switch and a ›. A click anywhere else on it, or on the ›, opens its editor (WO-170). Its context
    /// menu, and VoiceOver's actions on the ›, move it up and down (WO-188) and duplicate it (WO-202).
    private func customModeRow(_ custom: CustomMode) -> some View {
        let action = settings.slot(of: custom.id).flatMap { ShortcutAction.customMode($0) }
        let recording = action != nil && actionRecorder.isRecording && recordingAction == action
        let shortcut = action.flatMap { settings.shortcut(for: $0) }
        let id = custom.id
        let actions = self.moves(of: custom) + [duplicate(custom)]
        let isOn = Binding<Bool>(get: { self.settings.customMode(id: id)?.isOn ?? false },
                                 set: { self.settings.setCustomMode(id, on: $0) })
        return VStack(alignment: .leading, spacing: 0) {
            ModeLine(title: custom.name, symbol: "sparkles", page: .modes, line: appsLine(custom), cutsLine: true, isOn: isOn,
                     family: customFamily.member(id),
                     end: .opens(focus: $focusedRow, row: id, action: { self.open(custom) }), actions: actions) {
                ShortcutChip(caps: shortcut?.keyCaps, recording: recording) {
                    if recording { self.actionRecorder.stop() } else if let action { self.record(action) }
                }
            }
            if let message = refusal(of: action) {
                Text(message)
                    .textStyle(.detail)
                    .foregroundStyle(Brand.warning)
                    .fixedSize(horizontal: false, vertical: true)
                    .padding(.leading, ModeRowMetrics.textInset)
                    .padding(.bottom, RowMetrics.sheetVerticalPadding)
            }
        }
        .contextMenu {
            ForEach(actions) { item in
                Button(item.title, action: item.perform).disabled(item.refusal != nil)
                if let refusal = item.refusal { Text(refusal) }
            }
        }
        .onDisappear { self.customFamily.remove(id) }
        .id(id)
    }

    /// Move up and Move down (WO-188), each only where the mode can go.
    private func moves(of custom: CustomMode) -> [RowAction] {
        var moves: [RowAction] = []
        let modes = settings.customModes
        if ModeList.canMove(custom.id, by: -1, in: modes) {
            moves.append(RowAction(title: L("上移", "Move up")) { self.move(custom, by: -1) })
        }
        if ModeList.canMove(custom.id, by: 1, in: modes) {
            moves.append(RowAction(title: L("下移", "Move down")) { self.move(custom, by: 1) })
        }
        return moves
    }

    /// Duplicate (WO-202): a copy right after the mode, everything it has but its key, on its row once it's there. Off, with the
    /// reason, while there are as many modes as there can be.
    private func duplicate(_ custom: CustomMode) -> RowAction {
        let refusal = settings.customModes.count < CustomModes.limit ? nil : CustomModes.Problem.full.message
        return RowAction(title: L("创建副本", "Duplicate"), refusal: refusal) {
            if let refusal { return UndoNotes.say(refusal) }
            let copy = withAnimation(Motion.reduced ? nil : Motion.quick) { self.settings.duplicateCustomMode(custom.id) }
            guard let made = copy else { return }
            self.focus(made.id)
            UndoNotes.say(L("已添加副本“\(made.name)”", "“\(made.name)” added as a copy"))
        }
    }

    /// Moves a mode in the list, which the panel, Apps and History's menu follow; VoiceOver says where it is now.
    private func move(_ custom: CustomMode, by steps: Int) {
        let moved = withAnimation(Motion.reduced ? nil : Motion.quick) { self.settings.moveCustomMode(custom.id, by: steps) }
        guard moved, let place = settings.customModes.firstIndex(where: { $0.id == custom.id }) else { return }
        let count = settings.customModes.count
        UndoNotes.say(L("“\(custom.name)”现在是第 \(place + 1) 个，共 \(count) 个", "“\(custom.name)” is now \(place + 1) of \(count)"))
    }

    /// "In Mail, Outlook": where a mode runs by itself, on its row (WO-169); nil while no app has it, or while it's off.
    private func appsLine(_ custom: CustomMode) -> String? {
        let named = ModeApps.shown(ModeApps.apps(of: custom.id, in: settings.appProfiles), limit: ModeApps.namedLimit)
        guard custom.isOn, !named.apps.isEmpty else { return nil }
        let names = named.apps.map(\.name).joined(separator: L("、", ", "))
        return named.more == 0 ? L("在 \(names) 中", "In \(names)")
            : L("在 \(names) 和另外 \(named.more) 个应用中", "In \(names) and \(named.more) more")
    }

    /// A custom mode's key in its editor: Record while it has none, Clear while it has one, before the chip, which records a
    /// new one.
    @ViewBuilder
    private func modeKeyControls(_ action: ShortcutAction, recording: Bool) -> some View {
        let shortcut = settings.shortcut(for: action)
        HStack(spacing: Sheet.controlGap) {
            if recording {
                Button(L("取消", "Cancel")) { self.actionRecorder.stop() }
                    .buttonStyle(SheetLinkButtonStyle())
            } else if shortcut == nil {
                Button(L("录制", "Record")) { self.record(action) }
                    .buttonStyle(SheetLinkButtonStyle())
                    .accessibilityLabel(L("录制快捷键", "Record shortcut"))
            } else {
                Button(L("清除", "Clear")) { self.settings.setShortcut(nil, for: action) }
                    .buttonStyle(SheetLinkButtonStyle())
                    .accessibilityLabel(L("清除快捷键", "Clear shortcut"))
            }
            ShortcutChip(caps: shortcut?.keyCaps, recording: recording) {
                if recording { self.actionRecorder.stop() } else { self.record(action) }
            }
        }
        .fixedSize()
    }

    /// New mode (WO-188): beside modes of the speaker's own it opens a small chooser, a blank one or an example, and nothing is
    /// made until one is picked; with none, the examples are rows under it and it opens a blank one. With 6 modes, "6 of 6
    /// modes", off.
    private var newModeRow: some View {
        let count = settings.customModes.count
        let full = count >= CustomModes.limit
        let title = full ? L("\(count) / \(CustomModes.limit) 个模式", "\(count) of \(CustomModes.limit) modes") : L("新建模式", "New mode")
        let line = full ? CustomModes.Problem.full.message : L("从示例开始，或从空白开始", "Start from an example, or a blank one")
        let end: ModeLineEnd
        if full {
            end = .none
        } else if count == 0 {
            end = .opens(focus: $focusedRow, row: Self.newMode, action: { self.makeBlankMode() })
        } else {
            end = .chooses(focus: $focusedRow, row: Self.newMode, action: { self.choosesMode = true })
        }
        return ModeLine(title: title, symbol: "plus", page: .modes, line: line, end: end) { EmptyView() }
        .opacity(full ? 0.55 : 1)
        .popover(isPresented: $choosesMode, arrowEdge: .bottom) { modeChooser }
        .anchorPreference(key: NewModeRowBounds.self, value: .bounds) { Optional($0) }
        .id("newMode-\(full)")
    }

    /// A blank mode, then the examples, one that's already a mode marked. Picking one closes it and opens the editor.
    private var modeChooser: some View {
        ModeChooser(examples: ModeList.examples(CustomModes.starters, beside: settings.customModes)) { example in
            self.choosesMode = false
            // Once the popover has let go of the keyboard, which the editor's name takes.
            DispatchQueue.main.async {
                if let example { self.makeMode(name: example.name, instruction: example.instruction) } else { self.makeBlankMode() }
            }
        }
    }

    /// The chooser as its picture shows it (`modes-new-mode-en.png`): in the page, beside its row, since a popover is a window of
    /// its own that no picture holds.
    @ViewBuilder private func sampleChooser(beside row: Anchor<CGRect>?) -> some View {
        if UISnapshots.active, ModeRowMetrics.choosesInSnapshots, let row {
            GeometryReader { page in
                let bounds = page[row]
                let shape = RoundedRectangle(cornerRadius: Sheet.panelRadius, style: .continuous)
                modeChooser
                    .background(shape.fill(Sheet.panel))
                    .overlay(shape.strokeBorder(Sheet.panelBorder, lineWidth: 1))
                    .shadow(color: .black.opacity(0.2), radius: 12, y: 4)
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(width: ModeChooser.width, height: bounds.maxY, alignment: .bottom)
                    .offset(x: max(0, bounds.minX - ModeChooser.width - Space.m))
            }
        }
    }

    /// The examples under New mode while the speaker has no mode yet, a row each with what it makes; a click makes a mode
    /// from one and opens its editor. Beside modes of their own they're in New mode's chooser (WO-188).
    @ViewBuilder private var starters: some View {
        if settings.customModes.isEmpty {
            ForEach(CustomModes.starters, id: \.name) { starter in
                CardDivider()
                StarterRow(name: starter.name, line: starter.line, instruction: starter.instruction) {
                    self.makeMode(name: starter.name, instruction: starter.instruction)
                }
            }
        }
    }

    /// Makes a blank mode and opens its editor on an empty instruction. It isn't one of the speaker's until it has one
    /// (`settleBlank`); until then it's kept nowhere but here, on an instruction of ours.
    private func makeBlankMode() {
        guard let made = settings.addCustomMode(name: ModeList.freeName(L("我的模式", "My mode"), beside: settings.customModes),
                                                instruction: L("把我说的话整理好。", "Tidy up what I said."), unfinished: true) else { return }
        // The editor shows what waits: an instruction not written yet.
        let empty = CustomModes.edited(made, name: made.name, instruction: "", existing: settings.customModes)
        ModeEditorMetrics.drafts.note(empty, name: made.name, instruction: "")
        open(made, isNew: true, blank: true)
    }

    /// Makes a mode from an example, under a name no other mode has, and opens its editor.
    private func makeMode(name: String, instruction: String) {
        guard let made = settings.addCustomMode(name: ModeList.freeName(name, beside: settings.customModes),
                                                instruction: instruction) else { return }
        open(made, isNew: true)
    }

    /// Deletes a mode, with Undo in the card's foot, as Words' rows are undone; back to the page, New mode focused.
    private func deleteMode(_ custom: CustomMode) {
        actionRecorder.stop()
        editing = nil
        guard let removed = settings.deleteCustomMode(custom.id) else { return }
        offerUndo(of: removed, name: custom.name)
        focus(Self.newMode)
    }

    /// "Removed “Email reply” · Undo" in the card's foot.
    private func offerUndo(of removed: AppSettings.CustomModeRemoval, name: String) {
        let store = settings
        undo.offer(UndoNotes.removed(name), in: Self.modesUndoList) {
            _ = store.restoreCustomMode(removed)
        }
    }

    /// Ask's key as a chip that opens the ready-made keys, Record shortcut and Clear, on its row and on its page.
    @ViewBuilder private var askKeyControls: some View {
        if actionRecorder.isRecording, recordingAction == .ask {
            HStack(spacing: Sheet.controlGap) {
                Button(L("取消", "Cancel")) { actionRecorder.stop() }
                    .buttonStyle(SheetLinkButtonStyle())
                ShortcutChip(caps: nil, recording: true) { actionRecorder.stop() }
            }
        } else {
            askKeyMenu
        }
    }

    /// Ask's key: its keys (or "Not set") filled as a pop-up. The ready-made keys (WO-105) are the dictation key's: right ⌘ ·
    /// right ⌥ · right ⌃, leaving out the one the dictation key is; none is ticked while Ask has another key, or none.
    private var askKeyMenu: some View {
        let shortcut = settings.shortcut(for: .ask)
        let presets = Self.askPresets.filter { $0 != settings.hotkey }
        let chosen = Binding<Int>(
            get: { presets.firstIndex(of: settings.shortcut(for: .ask) ?? .fn) ?? -1 },
            set: { index in
                guard presets.indices.contains(index) else { return }
                actionRecorder.stop()
                recordingAction = .ask
                if let conflict = settings.recordedShortcutMap.conflict(presets[index].chord, for: .ask, dictation: settings.hotkey.chord,
                                                                escapeKeyCode: 53) {
                    actionRecorder.message = conflict.message
                } else {
                    actionRecorder.message = nil
                    settings.setShortcut(presets[index], for: .ask)
                }
            })
        let value = shortcut?.displayName ?? L("未设置", "Not set")
        return Menu {
            Picker(L("提问", "Ask"), selection: chosen) {
                ForEach(presets.indices, id: \.self) { index in
                    Text(presets[index].displayName).tag(index)
                }
            }
            .pickerStyle(.inline)
            .labelsHidden()
            Divider()
            Button(L("录制快捷键", "Record shortcut")) { record(.ask) }
            if shortcut != nil {
                Button(L("清除快捷键", "Clear shortcut")) { settings.setShortcut(nil, for: .ask) }
            }
        } label: {
            if let shortcut { KeyCaps(caps: shortcut.keyCaps) } else { Text(value) }
        }
        .menuStyle(.button)
        .buttonStyle(SheetButtonStyle(popUp: true))
        .menuIndicator(.hidden)
        .fixedSize()
        .help(value)
        .accessibilityLabel(L("「提问」的按键", "Ask's key"))
        .accessibilityValue(value)
    }

    /// Ask's ready-made keys: the dictation key's, without Fn (the emoji picker's key, and the dictation key's default).
    static let askPresets: [Hotkey] = [.rightCommand, .rightOption, .rightControl]

    // MARK: The built-in modes' pages (WO-194)

    @ViewBuilder private func builtInPage(_ mode: HomeMode) -> some View {
        switch mode {
        case .dictate: dictatePage
        case .ask: askPage
        case .editSelection: editPage
        case .translate: translatePage
        case .livePreview, .learnStyle: EmptyView()
        }
    }

    private func runsSection<Rows: View>(_ mode: HomeMode, @ViewBuilder rows: () -> Rows) -> some View {
        CardSection(title: ModePageText.runs, landingSection: mode.title, content: rows)
    }

    /// The left side of Ask, Edit selection and Translate (WO-201): the mode's sample, how it's used in one line, then
    /// `rows`; what else there is to know (`help`) is in the "?" beside the heading.
    private func doesSection<Rows: View>(_ mode: HomeMode, sample: ModeSample, use: String, help: String,
                                         @ViewBuilder rows: () -> Rows) -> some View {
        let more = rows()
        return CardSection(title: ModePageText.does, help: help, landingSection: mode.title,
                           lead: AnyView(FixedModeSample(sample: sample).padding(.bottom, Space.l))) {
            ModeUse(line: use)
            more
        }
    }

    /// A refused key, or one that takes a shortcut every app knows, under its row.
    @ViewBuilder private func keyNote(_ text: String?) -> some View {
        if let text {
            Text(text)
                .textStyle(.detail)
                .foregroundStyle(Brand.warning)
                .fixedSize(horizontal: false, vertical: true)
                .padding(.bottom, RowMetrics.sheetVerticalPadding)
        }
    }

    /// Dictate: its sample, the strengths and a trial on the left; on the right its key (the Dictation shortcut's
    /// control), the model that cleans up, set on AI providers, and the way to About me and the writing style.
    private var dictatePage: some View {
        ModePage(title: HomeMode.dictate.title, backTo: backTo, yieldsEscape: recorder.isRecording || tries,
                 back: { self.close(.dictate) }) {
            DictateStrength(settings: settings, isRunning: $tries)
        } runs: {
            runsSection(.dictate) {
                dictationKeyRow(L("按键", "Key"))
                keyNote(recorder.message)
                if settings.hotkey.shadowsCommonShortcut { keyNote(Self.shadowsText) }
                CardDivider()
                modelRow(L("整理模型", "Clean-up model"), isAsked: settings.polishStrength != .off)
                CardDivider()
                HStack(spacing: 0) {
                    Button(L("你的偏好和风格", "Your preferences and style") + " ›") { self.navigation.page = .you }
                        .buttonStyle(SheetLinkButtonStyle())
                    Spacer(minLength: 0)
                }
                .frame(minHeight: RowMetrics.sheetMinHeight)
            }
        }
    }

    /// The clean-up's model, which answers in every built-in mode (WO-201), and the way to where it's set. `title`: "Clean-up
    /// model" in Dictate alone; the others clean nothing up (WO-223). `isAsked`: false for Dictate while clean-up is off.
    private func modelRow(_ title: String = L("模型", "Model"), isAsked: Bool = true) -> some View {
        let provider = settings.polishProvider
        let model = ModelsPage.shortName(settings.polishModel, provider)
        let line = isAsked ? "\(model) · \(provider.displayName)" : L("关闭整理时不使用", "Not used while clean-up is off")
        return CardRow(title: title, subtitle: line, detailBelow: true) {
            Button(SettingsPage.ai.title + " ›") {
                self.navigation.land(on: SettingsAnchor(page: .ai, section: ModelsPage.cleanUpTitle, row: ModelsPage.modelTitle))
            }
            .buttonStyle(SheetLinkButtonStyle())
        }
    }

    private var askPage: some View {
        ModePage(title: HomeMode.ask.title, backTo: backTo, yieldsEscape: actionRecorder.isRecording,
                 back: { self.close(.ask) }) {
            doesSection(.ask, sample: ModeSamples.ask, use: askLine, help: ShortcutAction.ask.subtitle) { EmptyView() }
        } runs: {
            runsSection(.ask) {
                CardRow(title: L("按键", "Key")) { askKeyControls }
                keyNote(refusal(of: .ask))
                CardDivider()
                modelRow()
            }
        }
    }

    /// How Ask is used, with its key while it has one.
    private var askLine: String {
        guard let key = settings.shortcut(for: .ask)?.displayName else {
            return L("设一个按键，按住它说出问题，答案显示在胶囊上方。", "Set a key, hold it and ask a question; the answer shows above the capsule.")
        }
        return L("按住 \(key) 说出问题，答案显示在胶囊上方。", "Hold \(key) and ask a question; the answer shows above the capsule.")
    }

    private var editPage: some View {
        let chord = settings.commandChord
        let key = settings.hotkey.displayName
        return ModePage(title: HomeMode.editSelection.title, backTo: backTo, back: { self.close(.editSelection) }) {
            doesSection(.editSelection, sample: ModeSamples.edit,
                        use: L("选中文字，按住 \(key) 再按一下 \(chord.label)，说出怎么改。",
                               "Select text, hold \(key), press \(chord.label), and say how to change it."),
                        help: Self.editHelp) { EmptyView() }
        } runs: {
            runsSection(.editSelection) {
                CardRow(title: L("开", "On"), isOn: $settings.commandModeEnabled)
                CardDivider()
                CardRow(title: L("切换键", "Switch key"),
                        subtitle: settings.commandChordClashes ? L("和「翻译」的切换键相同，请换一个", "Translate uses this key too — pick another") : nil,
                        help: Self.switchKeyHelp, detailBelow: true) {
                    SheetPopUp(title: L("切换键", "Switch key"), selection: $settings.commandChord, value: chord.label) {
                        ForEach(TranslationChord.allCases, id: \.self) { Text($0.label).tag($0) }
                    }
                }
                CardDivider()
                modelRow()
            }
        }
    }

    private static var switchKeyHelp: String {
        L("按住听写快捷键时按下它（左右两边都可以）", "Pressed while you hold the dictation shortcut (either side)")
    }

    private static var editHelp: String {
        L("比如说“正式一点”“翻译成英文”或“修正语法”，松开后选中的文字就会被替换，可以用撤销恢复。问关于它的问题（“这是什么意思”），答案会显示并复制。没有选中文字时什么都不会改；密码框和终端不会被读取。",
          "Say for example “more formal”, “translate to English” or “fix the grammar”: when you let go, the selection is replaced, and Undo brings it back. Ask about it (“what does this mean”) and the answer is shown and copied. Nothing changes when no text is selected; password fields and terminals are never read.")
            + "\n\n" + L("想问任何问题（选没选中文字都行），用「提问」，它有自己的按键。",
                          "To ask about anything, selected or not, use Ask (its own key).")
    }

    /// Translate: the language translations go into on the left (one typed in for Other…), with what the mode does; its switch
    /// and the key pressed with the dictation key on the right.
    private var translatePage: some View {
        let chord = settings.translationChord
        let key = settings.hotkey.displayName
        return ModePage(title: HomeMode.translate.title, backTo: backTo, back: { self.close(.translate) }) {
            doesSection(.translate, sample: ModeSamples.translation(into: translationLanguageID),
                        use: L("按住 \(key) 再按一下 \(chord.label)，然后说话；插入的是翻译。",
                               "Hold \(key), press \(chord.label), and speak; the translation goes in."),
                        help: L("说什么语言都可以。只需一次模型请求，和整理一样快；翻译不可用时，会改为插入整理后的原文。",
                                "Speak in any language. It takes one model request, as quick as a clean-up. When the translation can't be used, the cleaned-up original goes in instead.")) {
                CardDivider()
                translationLanguageRows
            }
        } runs: {
            runsSection(.translate) {
                CardRow(title: L("开", "On"), isOn: $settings.translationEnabled)
                CardDivider()
                CardRow(title: L("切换键", "Switch key"), help: Self.switchKeyHelp) {
                    SheetPopUp(title: L("切换键", "Switch key"), selection: $settings.translationChord, value: chord.label) {
                        ForEach(TranslationChord.allCases, id: \.self) { Text($0.label).tag($0) }
                    }
                }
                CardDivider()
                modelRow()
            }
        }
    }

    @ViewBuilder private var translationLanguageRows: some View {
        CardRow(title: L("翻译成", "Translate into")) {
            SheetPopUp(title: L("翻译成", "Translate into"), selection: $settings.translationLanguage, value: chosenLanguage) {
                ForEach(TranslationLanguage.allCases, id: \.self) { Text($0.nativeName).tag($0.rawValue) }
                Text(L("其他…", "Other…")).tag(AppSettings.otherTranslationLanguage)
            }
        }
        if settings.translationLanguage == AppSettings.otherTranslationLanguage {
            CardDivider()
            CardRow(title: L("语言", "Language"),
                    help: L("用它的名字，比如 Italiano、繁體中文、Tiếng Việt",
                            "By its name: Italiano, 繁體中文, Tiếng Việt…")) {
                TextField("", text: $settings.translationOtherLanguage)
                    .fieldPrompt(L("语言", "Language"), isEmpty: settings.translationOtherLanguage.isEmpty, isLabel: true)
                    .multilineTextAlignment(.leading)
                    .sheetField()
                    // As the model ID field: 180 from the default window up, down to 140 below it.
                    .containerRelativeFrame(.horizontal) { page, _ in
                        CGFloat(WindowLayout.fieldWidth(pageWidth: page, minimum: 140, maximum: 180))
                    }
            }
        }
    }

    /// The language chosen in Translate into's pop-up, closed: its name in the app's language (WO-111, the chord's and
    /// Links' name), with a capital as it stands alone ("Anglais"); Other… for one typed in. The list keeps each
    /// language's own name.
    private var chosenLanguage: String {
        if settings.translationLanguage == AppSettings.otherTranslationLanguage { return L("其他…", "Other…") }
        guard let language = TranslationLanguage(rawValue: settings.translationLanguage) else { return settings.translationLanguage }
        let name = language.localizedName()
        return name.prefix(1).uppercased() + name.dropFirst()
    }

    /// The language translations go into as `TranslationTarget` takes it: a listed one's code, or the name typed for another.
    private var translationLanguageID: String {
        settings.translationLanguage == AppSettings.otherTranslationLanguage ? settings.translationOtherLanguage : settings.translationLanguage
    }

    /// The language translations go into, in the app's language (WO-111: "→ Englisch", as the panel says it); another
    /// language by the name typed for it.
    private var translationTarget: String {
        if settings.translationLanguage == AppSettings.otherTranslationLanguage {
            let name = settings.translationOtherLanguage.trimmingCharacters(in: .whitespaces)
            return name.isEmpty ? L("其他…", "Other…") : name
        }
        return TranslationLanguage(rawValue: settings.translationLanguage)?.localizedName() ?? settings.translationLanguage
    }

    /// An action and its shortcut (Raycast's and Superwhisper's recorders): the keys as a chip, or a dim "Not set"; a
    /// click on it, or Record, records a new one ("Press the new shortcut…" on an amber edge, Esc or a second click to
    /// stop), and Clear takes it off.
    private func actionRow(_ action: ShortcutAction) -> some View {
        let recording = actionRecorder.isRecording && recordingAction == action
        let shortcut = settings.shortcut(for: action)
        var actions: [RowAction] = []
        if recording {
            actions.append(RowAction(title: L("取消", "Cancel")) { actionRecorder.stop() })
        } else {
            actions.append(RowAction(title: L("录制", "Record"), label: L("录制快捷键", "Record shortcut")) { record(action) })
            if shortcut != nil {
                actions.append(RowAction(title: L("清除", "Clear"), label: L("清除快捷键", "Clear shortcut")) {
                    settings.setShortcut(nil, for: action)
                })
            }
        }
        return ShortcutRow(icon: Self.symbol(for: action), title: action.title, help: action.subtitle,
                           actions: actions,
                           revealed: recording) {
            ShortcutChip(caps: shortcut?.keyCaps, recording: recording) {
                if recording { actionRecorder.stop() } else { record(action) }
            }
        }
    }

    /// Records `action`'s shortcut; one that clashes (see `ShortcutConflict`) is refused, with the reason shown.
    private func record(_ action: ShortcutAction) {
        recorder.stop()
        recordingAction = action
        // Ask's key may be a modifier on its own (WO-105), held like the dictation key; the others fire as they go down.
        actionRecorder.allowsModifierOnly = action.allowsModifierOnly
        actionRecorder.onRecorded = { recorded in
            if let conflict = settings.recordedShortcutMap.conflict(recorded.chord, for: action, dictation: settings.hotkey.chord,
                                                            escapeKeyCode: 53) {
                actionRecorder.message = self.message(for: conflict, recording: action)
            } else {
                settings.setShortcut(recorded, for: action)
            }
        }
        actionRecorder.start()
    }

    /// What a refused key says: a custom mode's, under its row or in its editor's Key row, by whose key it is ("Already Ask's key", WO-125);
    /// an action's taken by a custom mode, by the mode's name; the rest as before.
    private func message(for conflict: ShortcutConflict, recording action: ShortcutAction) -> String {
        let named: (ShortcutAction) -> String = { other in
            other.customSlot.flatMap { self.settings.customMode(slot: $0)?.name } ?? other.title
        }
        if action.customSlot != nil {
            switch conflict {
            case .dictation: return L("已是听写的按键", "Already the dictation key")
            case .action(.ask): return L("已是「提问」的按键", "Already Ask's key")
            case let .action(other): return L("已是「\(named(other))」的按键", "Already “\(named(other))”'s key")
            case .modifierOnly, .escape: return conflict.message
            }
        }
        if case let .action(other) = conflict, other.customSlot != nil {
            return L("已被「\(named(other))」使用，请换一个。", "Already used by “\(named(other))” — pick another.")
        }
        return conflict.message
    }

    /// The symbol an action's row would lead with: not drawn on a sheet, kept for search and VoiceOver (Windows: the same
    /// meaning in `ShortcutPage.ActionGlyph`).
    private static func symbol(for action: ShortcutAction) -> String {
        switch action {
        case .pasteLastDictation: return "doc.on.clipboard"
        case .openScratchpad: return "note.text"
        case .undoLastInsertion: return "arrow.uturn.backward"
        case .ask: return "questionmark.bubble"
        case .customMode1, .customMode2, .customMode3, .customMode4, .customMode5, .customMode6: return "sparkles"
        }
    }

    // MARK: Finish and send (left)

    /// Finish and send (WO-105: one job, one place): the send key, then Press Return after inserting (from Recording &
    /// text), which the send key takes over from while one is set, and the row says so.
    private var sendSection: some View {
        CardSection(title: L("说完即发送", "Finish and send"), footer: sendKeyWarning) {
            CardRow(icon: "paperplane", title: L("发送键", "Send key"),
                    help: L("录音时按下它会结束听写，文字插入后再在同一个应用里按一次这个键把它发出去。免手持时可以一步说完并发送。",
                            "Press it while recording to end the dictation; once the text is in, the same key is pressed in that app to send it. Hands-free, that ends and sends in one go.")
                        + "\n\n" + L("只在文字粘贴进录音时所在的应用后才按；文字只复制到剪贴板、按了 Esc 或锁屏时不会发送。",
                                      "Only pressed once the text is pasted into the app you were dictating in: not when it only goes to the clipboard, after Esc, or once the screen locks.")) {
                // The four choices side by side, the keys as they're drawn on the key caps; the full name in the tooltip
                // and for VoiceOver. Windows: Off · Enter · Shift + Enter · Ctrl + Enter.
                // The sheet's neutral segments (round 11a), not the system's green-filled ones.
                SheetSegmented(L("发送键", "Send key"), selection: $settings.sendKey, options: SendKey.allCases,
                               spoken: { $0.title }) { Self.sendKeyFace($0) }
                .help(settings.sendKey.title)
            }
            CardDivider()
            CardRow(icon: "return", title: L("插入后自动回车", "Press Return after inserting"),
                    subtitle: L("用发送键结束时，改为按发送键", "When you end with the send key, it's pressed instead"),
                    help: L("文字粘贴进去后自动按一次回车，在聊天框或给 AI 写提示词时直接发送。文字只复制到剪贴板时不会按。",
                            "Presses Return once the text is pasted, so a chat message or AI prompt is sent right away. Not pressed when the text only goes to the clipboard."),
                    isOn: $settings.pressEnterAfterInsert)
        }
    }

    /// A send key's face in the segmented control: Off, or its keys as the key caps draw them ("⇧↩").
    private static func sendKeyFace(_ key: SendKey) -> String {
        switch key {
        case .off: return key.title
        case .enter: return "↩"
        case .shiftEnter: return "⇧↩"
        case .commandEnter: return "⌘↩"
        }
    }
}

/// A quiet text action at a shortcut row's end ("Record", "Reset", "Clear"): its words, what VoiceOver says for it when
/// that's longer, and what it does.
private struct RowAction: Identifiable {
    let title: String
    var label: String? = nil
    /// Why it can't be done now: off in a menu with this under it, and said when VoiceOver asks for it (WO-202).
    var refusal: String? = nil
    let perform: () -> Void

    var id: String { title }
}

/// A shortcut as a sheet row (round 11): its title and, at its end, its keys as a chip with its quiet text actions before
/// it. The actions show while the pointer is over the row, or always when `revealed` (the dictation key's, and an
/// action's while recording, Cancel); out of sight they're still there for the keyboard and VoiceOver.
private struct ShortcutRow<Chip: View>: View {
    var icon: String? = nil
    let title: String
    var subtitle: String? = nil
    var help: String? = nil
    let actions: [RowAction]
    var revealed = false
    @ViewBuilder var chip: Chip
    @State private var hovering = false

    var body: some View {
        let shown = hovering || revealed
        CardRow(icon: icon, title: title, subtitle: subtitle, help: help) {
            HStack(spacing: 0) {
                // Out of sight, the actions take no room (WO-123: "Letzte Einfügung widerrufen" wrapped beside 150 points
                // of hidden Record and Clear), so the title takes all the chip leaves; they're still there for VoiceOver.
                if !actions.isEmpty {
                    HStack(spacing: Sheet.controlGap) {
                        ForEach(actions) { action in
                            Button(action.title, action: action.perform)
                                .buttonStyle(SheetLinkButtonStyle())
                                .accessibilityLabel(action.label ?? action.title)
                        }
                    }
                    .padding(.trailing, Sheet.controlGap)
                    .fixedSize()
                    .frame(width: shown ? nil : 0, alignment: .trailing)
                    .clipped()
                    .opacity(shown ? 1 : 0)
                    .allowsHitTesting(shown)
                }
                chip
            }
            .animation(Motion.reduced ? nil : Motion.quick, value: hovering)
        }
        .onHover { self.hovering = $0 }
    }
}

/// opentypeless:// links (see `AppLink`): whether they may open the microphone, and, folded away under one row, each
/// one with what it does, to copy into Shortcuts, a launcher, a script or a Stream Deck. The fold is a row like the
/// Models page's groups (WO-32): its icon and title, the links' count and a chevron at its end that opens and closes it;
/// Windows folds the same rows the same way (`FoldGroup`).
struct LinksSection: View {
    @ObservedObject var settings: AppSettings
    @State private var copied: String?
    /// The links' list, closed until opened. In the UI snapshots, closed too, as a user first sees it, but for the
    /// picture that shows it (`links-*` of General, where the section is since WO-105; `SnapshotFolds`, WO-104).
    @State private var linksOpen = false
    @Environment(\.settingsCards) private var onSheet
    /// How long a copy button shows its ✓ (the shared motion.feedback token, as Windows').
    private static let copiedFeedback: TimeInterval = Motion.feedback

    /// Spelled out, since the UI snapshots (another file) make one too: a memberwise init can't be relied on to be
    /// visible there with private state in the struct.
    init(settings: AppSettings) {
        self.settings = settings
    }

    var body: some View {
        let title = L("用于快捷指令和脚本的链接", "Links for Shortcuts and scripts")
        CardSection(title: L("链接", "Links"),
                    help: L("在快捷指令、启动器、脚本或 Stream Deck 里打开这些链接，OpenTypeless 就会做对应的事。",
                            "Open these links from Shortcuts, a launcher, a script or a Stream Deck, and OpenTypeless does what they say.")) {
            CardRow(icon: "mic", title: L("允许链接开始听写", "Let links start dictation"),
                    help: L("打开后，链接可以开始听写，也可以粘贴、撤销或重做上一条。任何网页都能放这样的链接，所以默认关闭；停止、取消、草稿本和设置始终可用。",
                            "Lets links start a dictation, and paste, undo or redo the last one. Any web page can offer such a link, so it's off until you turn it on. Stop, cancel, Scratchpad and Settings always work."),
                    isOn: $settings.linksStartDictation)
            CardDivider()
            CardRow(icon: "chevron.left.forwardslash.chevron.right", title: title) {
                HStack(spacing: Space.m) {
                    Text(String(AppLink.examples.count))
                        .textStyle(.body)
                        .monospacedDigit()
                        .foregroundStyle(.secondary)
                    Button {
                        withAnimation(Motion.reduced ? nil : Motion.quick) { linksOpen.toggle() }
                    } label: {
                        Image(systemName: "chevron.right")
                            .font(.icon(IconSize.small, weight: .semibold))
                            .foregroundStyle(.secondary)
                            .rotationEffect(.degrees(linksOpen ? 90 : 0))
                            .frame(width: IconSize.medium, height: IconSize.medium)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .help(linksOpen ? L("收起", "Collapse") : L("展开", "Expand"))
                    .accessibilityLabel(title)
                    .accessibilityValue(linksOpen ? L("已展开", "Expanded") : L("已收起", "Collapsed"))
                }
            }
            if linksOpen {
                CardDivider()
                // Set in under the fold's title, a hairline between them.
                VStack(alignment: .leading, spacing: 0) {
                    ForEach(Array(AppLink.examples.enumerated()), id: \.element) { index, link in
                        if index > 0 { CardDivider(inset: 0) }
                        row(link)
                    }
                }
                // On a sheet (round 11) set in by the fold's indent, to the column's end, as every folded group's rows.
                .padding(.leading, onSheet ? FoldIndent.rows : RowMetrics.textInset)
                .padding(.trailing, onSheet ? 0 : RowMetrics.inset)
            }
        }
        // The snapshots open it for the pictures that show it, and close it again (WO-104).
        .onReceive(SnapshotFolds.shared.$open) { open in
            if UISnapshots.active, linksOpen != open { linksOpen = open }
        }
    }

    /// A link: what it does, the link under it (monospaced, selectable, wrapping anywhere it must), and its copy button,
    /// named after what it does so VoiceOver tells the ten apart.
    private func row(_ link: String) -> some View {
        let summary = Self.summary(of: link)
        return HStack(alignment: .center, spacing: Space.m) {
            VStack(alignment: .leading, spacing: 2) {
                Text(summary)
                    .textStyle(.body)
                    .foregroundStyle(.primary)
                    .fixedSize(horizontal: false, vertical: true)
                Text(link)
                    .textStyle(onSheet ? .detail : .caption)
                    .monospaced()
                    .foregroundStyle(.secondary)
                    .textSelection(.enabled)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: Space.m)
            Button {
                NSPasteboard.general.clearContents()
                NSPasteboard.general.setString(link, forType: .string)
                copied = link
                DispatchQueue.main.asyncAfter(deadline: .now() + Self.copiedFeedback) {
                    if copied == link { copied = nil }
                }
            } label: {
                Image(systemName: copied == link ? "checkmark" : "doc.on.doc").frame(width: IconSize.medium)
            }
            // Borderless (round 9): ten bordered boxes down the list were the heaviest thing on the page.
            .buttonStyle(.borderless)
            .foregroundStyle(.secondary)
            .help(L("复制链接", "Copy link"))
            .accessibilityLabel(L("复制链接：\(summary)", "Copy link: \(summary)"))
        }
        // CardRow's own padding and height outside a form; a sheet's row's on a sheet.
        .padding(.vertical, onSheet ? RowMetrics.sheetVerticalPadding : RowMetrics.verticalPadding)
        .frame(minHeight: onSheet ? RowMetrics.sheetMinHeight : RowMetrics.minHeightWithSubtitle)
    }

    /// What `link` does, in a few words.
    static func summary(of link: String) -> String {
        switch AppLink(link) {
        case .start: return L("开始听写", "Start dictating")
        case .toggle: return L("开始或结束听写", "Start or finish dictating")
        case .stop: return L("结束听写并插入", "Finish and insert")
        case .cancel: return L("取消听写", "Cancel the dictation")
        case .pasteLast: return ShortcutAction.pasteLastDictation.title
        case .undoLast: return ShortcutAction.undoLastInsertion.title
        case let .redoLast(.cleanUp(strength)):
            return L("用「\(strength.displayName)」重新整理上一条", "Clean up the last dictation again: \(strength.displayName)")
        case let .redoLast(.translate(target)):
            // In the app's language, as the chord and the panel name it (WO-111: "… en anglais", not "en English").
            return L("把上一条翻译成\(target.localizedName())", "Translate the last dictation into \(target.localizedName())")
        case let .redoLast(.mode(name)):
            // WO-136: one of your modes, by its name or ID.
            return L("用“\(name)”重新整理上一条", "Redo the last dictation as “\(name)”")
        case .scratchpad: return L("打开草稿本", "Open the Scratchpad")
        case .settings: return L("打开设置", "Open Settings")
        case nil: return link
        }
    }
}

/// What stands at the end of a mode's row, after its switch.
private enum ModeLineEnd {
    /// Nothing, and no room kept.
    case none
    /// A › that opens a page of its own, as a click anywhere else on the row does. `row` has the keyboard's focus while
    /// `focus` is it.
    case opens(focus: FocusState<String?>.Binding, row: String, action: () -> Void)
    /// As `opens`, a chooser on the row: a chevron that points down (New mode's, WO-188).
    case chooses(focus: FocusState<String?>.Binding, row: String, action: () -> Void)
}

/// Where New mode's row stands in the page, for the picture of its chooser (WO-188).
private struct NewModeRowBounds: PreferenceKey {
    static var defaultValue: Anchor<CGRect>? { nil }

    static func reduce(value: inout Anchor<CGRect>?, nextValue: () -> Anchor<CGRect>?) {
        value = value ?? nextValue()
    }
}

/// A mode's row in Modes' Modes card (WO-105, WO-169): its glyph, its name with one quiet line under it only when
/// there's something to say, and at its end its keys, its switch and what opens it. The glyph
/// centres on the name and line (`rowText`), also when the controls stack under them (WO-110), not on the whole row.
private struct ModeLine<Trailing: View>: View {
    let title: String
    let symbol: String
    /// The page whose hue the glyph takes.
    let page: SettingsPage
    var line: String?
    /// The line is one line, cut with "…" (a custom mode's apps); otherwise it wraps whole.
    var cutsLine = false
    var isOn: Binding<Bool>?
    /// The rows that decide together whether their controls stack (WO-123); nil for a row on its own.
    var family: RowFamilyMember?
    var end: ModeLineEnd = .none
    /// What VoiceOver can also do with the row, on its ›.
    var actions: [RowAction] = []
    @ViewBuilder var trailing: Trailing
    @State private var hovering = false

    /// The row opens a page or a chooser: a click on it does, and it lights under the pointer.
    private var opens: (() -> Void)? {
        switch end {
        case let .opens(_, _, action), let .chooses(_, _, action): return action
        case .none: return nil
        }
    }

    var body: some View {
        if let opens {
            row
                .background {
                    RoundedRectangle(cornerRadius: Radius.control, style: .continuous)
                        .fill(Sheet.controlFill)
                        .padding(.horizontal, -Space.s)
                        .opacity(hovering ? 0.6 : 0)
                        .animation(Motion.reduced ? nil : Motion.quick, value: hovering)
                }
                .contentShape(Rectangle())
                .onTapGesture(perform: opens)
                .onHover { self.hovering = $0 }
        } else {
            row
        }
    }

    private var row: some View {
        HStack(alignment: .rowText, spacing: Space.m) {
            Image(systemName: symbol)
                .symbolVariant(.none)
                .font(.icon(IconSize.medium))
                .foregroundStyle(PageHue.color(page))
                .frame(width: IconSize.large)
                .accessibilityHidden(true)
                // Over the row's landing selection, which reaches back over it (`landingLead`, WO-133).
                .zIndex(1)
            // The keys, switch and chevron keep their own size (3.16.0: "Fn" stood as "F / n"); where the name can't have
            // its room beside them they go under it, at the text's leading edge (`RowLayout`), the switch and chevron at
            // the row's trailing edge (`ControlsSpread`, WO-123), in one column with every other switch in the card.
            CardRow(title: title, subtitle: line, wrapsDetail: !cutsLine, cutsDetail: cutsLine) {
                ControlsSpread(gap: Sheet.controlGap) {
                    HStack(spacing: Sheet.controlGap) { trailing }
                        .fixedSize()
                    HStack(spacing: Sheet.controlGap) { switchAndEnd }
                        .fixedSize()
                        .layoutValue(key: SpreadEnd.self, value: true)
                }
            }
            .environment(\.rowFamily, family)
            // WO-133: a landing's selection starts at the card's inner edge, the glyph inside it.
            .environment(\.landingLead, ModeRowMetrics.textInset)
        }
    }

    @ViewBuilder private var switchAndEnd: some View {
        if let isOn { RowSwitch(title: title, isOn: isOn) }
        switch end {
        case .none:
            EmptyView()
        case let .opens(focus, row, action):
            Button(action: action) { chevron.contentShape(Rectangle()) }
                .buttonStyle(.plain)
                .focused(focus, equals: row)
                .accessibilityLabel(title)
                .accessibilityHint(L("打开它的页面", "Opens its page"))
                .accessibilityActions {
                    ForEach(actions) { action in Button(action.title, action: action.perform) }
                }
        case let .chooses(focus, row, action):
            Button(action: action) { chevron.rotationEffect(.degrees(90)).contentShape(Rectangle()) }
                .buttonStyle(.plain)
                .focused(focus, equals: row)
                .accessibilityLabel(title)
                .accessibilityHint(line ?? "")
        }
    }

    private var chevron: some View {
        Image(systemName: "chevron.right")
            .font(.icon(IconSize.small, weight: .semibold))
            .foregroundStyle(.secondary)
            .frame(width: IconSize.medium, height: IconSize.medium)
    }
}

/// What the mode rows share (WO-105).
enum ModeRowMetrics {
    /// Where a mode's name starts: past its glyph and the gap.
    static let textInset: CGFloat = IconSize.large + Space.m

    /// The custom mode, by name, whose editor the snapshots open (`modes-custom-mode-edit-en.png`, WO-170); nil: none.
    nonisolated(unsafe) static var openCustomInSnapshots: String?
    /// The picture that shows New mode's chooser (`modes-new-mode-en.png`, WO-188).
    nonisolated(unsafe) static var choosesInSnapshots = false

    /// The row's glyph: the tile's (Translate's outline bubble, as Home draws it).
    static func symbol(_ mode: HomeMode) -> String {
        mode == .translate ? "character.bubble" : mode.symbol
    }
}

extension View {
    /// A one-line text field on a sheet (round 11 §2), as Style's: plain text on the control fill, 26 tall, the
    /// control's corners, no border.
    fileprivate func sheetField() -> some View {
        textFieldStyle(.plain)
            .textStyle(.body)
            .padding(.horizontal, Space.s)
            .frame(height: Sheet.controlHeight)
            .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill))
    }
}

/// The dictation key's chip while a new one is being recorded: "Press the new shortcut…" on the control fill, an amber
/// edge round it, as the capsule marks a recording.
private struct RecordingChip: View {
    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
        Text(L("请按下新的快捷键…", "Press the new shortcut…"))
            .textStyle(.detail)
            .foregroundStyle(Sheet.primary)
            .lineLimit(1)
            .padding(.horizontal, Space.m)
            .frame(height: Sheet.controlHeight)
            .background(shape.fill(Sheet.controlFill))
            .overlay(shape.strokeBorder(Brand.voice, lineWidth: 1))
            .help(L("Esc 取消", "Esc to cancel"))
    }
}

/// An action's shortcut as a chip at its row's end (round 11): its keys on the control fill, or a dim "Not set" in a
/// dashed hairline; while recording, "Press the new shortcut…" on an amber edge. 26 tall, as the sheet's controls.
private struct ShortcutChip: View {
    let caps: [String]?
    let recording: Bool
    let action: () -> Void

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
        let unset = caps == nil && !recording
        Button(action: action) {
            Group {
                if recording {
                    Text(L("请按下新的快捷键…", "Press the new shortcut…")).textStyle(.detail).lineLimit(1)
                } else if let caps {
                    KeyCaps(caps: caps)
                } else {
                    Text(L("未设置", "Not set")).textStyle(.body).foregroundStyle(Sheet.secondary)
                }
            }
            .padding(.horizontal, recording || unset ? Space.m : Space.xs)
            .frame(height: Sheet.controlHeight)
            .background(shape.fill(unset ? Color.clear : Sheet.controlFill))
            .overlay(
                shape.strokeBorder(recording ? Brand.voice : unset ? Sheet.hairline : Color.clear,
                                   style: StrokeStyle(lineWidth: 1, dash: unset ? [3, 2] : [CGFloat]()))
            )
            .contentShape(shape)
        }
        .buttonStyle(.plain)
        // Its own size, always (WO-110): beside a long title the title wraps, never the chip ("Non…" for "Non défini").
        .fixedSize()
        .help(recording ? L("Esc 取消", "Esc to cancel") : L("录制快捷键", "Record shortcut"))
        .accessibilityLabel(L("录制快捷键", "Record shortcut"))
        .accessibilityValue(caps?.joined(separator: " ") ?? L("未设置", "Not set"))
    }
}

/// Whether the dictation shortcut's own key is held down now, read 20 times a second from the keyboard's state while the
/// page is up (`Hotkey.isHeld`): the key's chip lights with it, live proof the key works. A modifier on its own only; a
/// combination's key isn't followed. Never in the snapshots.
private final class HeldKeyWatcher: ObservableObject {
    @Published private(set) var isHeld = false
    var hotkey = Hotkey.fn
    private var timer: Timer?

    func start() {
        guard timer == nil, !UISnapshots.active else { return }
        let timer = Timer(timeInterval: 0.05, repeats: true) { [weak self] _ in self?.poll() }
        RunLoop.main.add(timer, forMode: .common)
        self.timer = timer
    }

    func stop() {
        timer?.invalidate()
        timer = nil
        if isHeld { isHeld = false }
    }

    private func poll() {
        let down = hotkey.isModifierOnly && hotkey.isHeld(in: CGEventSource.flagsState(.hidSystemState))
        if down != isHeld { isHeld = down }
    }
}

// MARK: - The speaker's own modes (WO-125)

/// What a custom mode's row and editor say about its text.
enum CustomModeText {
    /// "20 / 24": shown once `count` reaches `from`, so a short name or instruction has no number beside it.
    static func counter(_ count: Int, limit: Int, from: Int) -> String? {
        guard count >= from else { return nil }
        let numbers = LocalNumbers.current
        return "\(numbers.count(count)) / \(numbers.count(limit))"
    }

    /// A mode's context's name in its editor's pop-up (WO-152). As Windows'.
    static func contextName(_ context: ModeContext) -> String {
        switch context {
        case .nothing: return L("无", "Nothing")
        case .selection: return L("选中的文字", "Selected text")
        case .clipboard: return L("剪贴板", "Clipboard")
        }
    }

    /// The Context row's help (WO-152, WO-157): where the text goes, and when it's read.
    static var contextHelp: String {
        L("选中的文字或剪贴板里的文字会和指令一起发给整理服务商（设置了备用服务商时也发给它），只作参考。它在你开始听写时读取，边说边切换到这个模式时则在那一刻读取；重新整理时不发送。",
          "The selected text or the clipboard's text goes to the clean-up provider (and its backup, when one is set) with the instruction, as reference. It's read as you start dictating, or as you switch to this mode while you speak; a redo sends none.")
    }

    /// The "While you speak" row's help (WO-207): what the digit does, and whose switch it is. `keys`: "Right ⌥ + 2".
    static func digitHelp(_ keys: String) -> String {
        L("开始说话后按 \(keys)：已经说的话也算，整段听写都按这个模式完成。把数字换成 0，就回到普通听写。这个开关对你的所有模式生效；关掉后，数字键仍归前面的应用。",
          "Start speaking, then press \(keys): what you said already counts, and the whole dictation is finished in this mode. With 0 for the number it's plain dictation again. The switch is for all your modes; off, the numbers stay with the app in front.")
    }

    /// The Model row's help (WO-161).
    static var modelHelp: String {
        L("这个模式的请求用的模型。它必须是整理服务商提供的模型。",
          "The model this mode's requests use. It must be one the clean-up provider has.")
    }
}

/// A starter as a row (WO-169), while the speaker has no mode yet: its name, what it makes in a line (WO-202), and a plus.
/// The whole row is the button.
private struct StarterRow: View {
    let name: String
    let line: String
    /// All of what it asks for, in the tooltip.
    let instruction: String
    let make: () -> Void
    @State private var hovering = false

    var body: some View {
        Button(action: make) {
            HStack(spacing: Space.m) {
                Image(systemName: "sparkles")
                    .font(.icon(IconSize.medium))
                    .foregroundStyle(Sheet.secondary)
                    .frame(width: IconSize.large)
                VStack(alignment: .leading, spacing: 0) {
                    Text(name).textStyle(.rowTitle).foregroundStyle(Sheet.primary).lineLimit(1)
                    Text(line)
                        .textStyle(.detail)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(1)
                        .truncationMode(.tail)
                        .fitProbe(line, .detail)
                }
                Spacer(minLength: 0)
                Image(systemName: "plus")
                    .font(.icon(IconSize.small, weight: .semibold))
                    .foregroundStyle(hovering ? Sheet.primary : Sheet.secondary)
                    .frame(width: IconSize.medium, height: IconSize.medium)
            }
            .padding(.vertical, RowMetrics.sheetVerticalPadding)
            .frame(maxWidth: .infinity, minHeight: RowMetrics.sheetMinHeight, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .onHover { self.hovering = $0 }
        .help(instruction)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(L("新建「\(name)」", "New “\(name)”"))
        .accessibilityHint(line)
        .accessibilityAddTraits(.isButton)
        .accessibilityAction(.default, make)
    }
}

/// What New mode offers beside modes of the speaker's own (WO-188, in a popover on its row; the examples were tiles on the
/// page for good before): a blank mode, then the examples, a line of what each makes under its name (WO-202). One that's a mode
/// already says "Added" and can't be picked. Nothing is made until `pick` has one (nil: a blank mode).
private struct ModeChooser: View {
    static let width: CGFloat = 340

    let examples: [ModeList.Example]
    let pick: (ModeList.Example?) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            ChooserRow(symbol: "plus", title: L("空白模式", "Blank mode"), line: L("自己写指令", "Write the instruction yourself"), isAdded: false) {
                self.pick(nil)
            }
            SheetHairline().padding(Space.xs)
            ForEach(examples) { example in
                ChooserRow(symbol: "sparkles", title: example.name, line: example.line,
                           tip: example.instruction, isAdded: example.isAdded) {
                    self.pick(example)
                }
            }
        }
        .padding(Space.s)
        .frame(width: Self.width)
        .accessibilityElement(children: .contain)
        .accessibilityLabel(L("新建模式", "New mode"))
    }
}

/// A row of the chooser: its glyph, its name and one line, lit under the pointer; the whole row is the button.
private struct ChooserRow: View {
    let symbol: String
    let title: String
    let line: String
    /// The tooltip, when it isn't the line: an example's whole instruction.
    var tip: String? = nil
    let isAdded: Bool
    let pick: () -> Void
    @State private var hovering = false

    var body: some View {
        Button(action: pick) {
            HStack(spacing: Space.s) {
                Image(systemName: symbol)
                    .font(.icon(IconSize.medium))
                    .foregroundStyle(isAdded ? Sheet.secondary : PageHue.color(.modes))
                    .frame(width: IconSize.large)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 0) {
                    Text(title).textStyle(.rowTitle).foregroundStyle(isAdded ? Sheet.secondary : Sheet.primary).lineLimit(1)
                    Text(line)
                        .textStyle(.detail)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(1)
                        .truncationMode(.tail)
                        .fitProbe(line, .detail)
                }
                Spacer(minLength: 0)
                if isAdded {
                    Text(L("已添加", "Added")).textStyle(.detail).foregroundStyle(Sheet.secondary).fixedSize()
                }
            }
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.xs)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background {
                RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
                    .fill(Sheet.controlFill)
                    .opacity(hovering && !isAdded ? 1 : 0)
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .allowsHitTesting(!isAdded)
        .disabled(isAdded)
        .onHover { self.hovering = $0 }
        .help(tip ?? line)
        .accessibilityLabel(title)
        .accessibilityValue(isAdded ? L("已添加", "Added") : line)
    }
}
