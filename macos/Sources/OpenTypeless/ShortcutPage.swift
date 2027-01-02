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
    /// False for the dictation key: a mouse button has a row of its own, so that the key goes on working beside it.
    var allowsMouse = true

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
        // Every button of every mouse, also one the system doesn't hear (see `LogitechMouse`).
        HotkeyMonitor.shared.mouseRecorder = { [weak self] code, flags in self?.handleMouse(code, flags: flags) }
        // Without Accessibility there's no event tap, and the buttons come here.
        monitor = NSEvent.addLocalMonitorForEvents(matching: [.keyDown, .flagsChanged, .otherMouseDown]) { [weak self] event in
            guard event.type == .otherMouseDown else { return self?.handle(event) ?? event }
            guard let self, let code = MouseButton.code(number: event.buttonNumber + 1) else { return event }
            self.handleMouse(code, flags: event.cgEvent?.flags ?? [])
            return nil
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
        HotkeyMonitor.shared.mouseRecorder = nil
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

    private func handleMouse(_ code: Int64, flags: CGEventFlags) {
        guard isRecording else { return }
        sawKeyDown = true
        guard allowsMouse else {
            message = L("鼠标的按键请在下面的「鼠标按键」里录制，键盘快捷键会继续可用。",
                        "Record a mouse button under “Mouse button” below; the keyboard shortcut then keeps working too.")
            return
        }
        finish(.mouse(code, modifiers: flags.intersection(Hotkey.comboModifiers).rawValue))
    }

    private func finish(_ hotkey: Hotkey) {
        stop()
        onRecorded?(hotkey)
    }
}

/// Modes (4.0, WO-216): one view, as History: the modes in a list (the built-in ones, the speaker's own, New mode, and the keys
/// at its foot), the chosen one's pane beside it, or in its place where the window is narrow (`ListDetail`). Only the chosen
/// one's pane is built. The keys themselves are set here, in the panes and on Keys. Windows: `ShortcutPage`.
struct ShortcutPage: View {
    @ObservedObject var settings: AppSettings
    /// The landings, which choose a mode.
    @ObservedObject var navigation: SettingsNavigation
    @StateObject private var recorder = HotkeyRecorder()
    /// Records the actions' shortcuts; `recordingAction` says whose.
    @StateObject private var actionRecorder = HotkeyRecorder()
    @State private var recordingAction: ShortcutAction?
    /// Whether the dictation key is held down now, so its chip can show it: live proof the key works.
    @StateObject private var held = HeldKeyWatcher()
    /// What macOS has to allow before a Logitech mouse's own buttons are heard.
    @ObservedObject private var logitech = LogitechMouse.shared
    /// Undo for a deleted mode of the speaker's own (WO-125), at the end of the list.
    @ObservedObject private var undo = UndoFootModel.keys
    /// What's chosen in the list; `shown` is what's there of it.
    @State private var pick: ModePick
    /// Where the list and the pane go one at a time, whether it's the pane.
    @State private var detailAlone: Bool
    /// The mode just made, while it's the one chosen.
    @State private var fresh: Fresh?
    /// New mode's chooser is open (WO-188).
    @State private var choosesMode = false
    /// The mode being dragged.
    @State private var drag: ModeDrag?
    @FocusState private var listFocused: Bool

    /// A mode just made: its name takes the keyboard.
    private struct Fresh: Equatable {
        let id: String
        /// The mode as it was made, when it was made blank (WO-188): left without an instruction, it isn't kept.
        var blank: CustomMode?
    }

    /// A mode of the speaker's own on its way to another place in the list.
    private struct ModeDrag: Equatable {
        let id: String
        let from: Int
        var offset: CGFloat

        /// The place it would take if it were let go now, among `count`.
        func place(among count: Int) -> Int {
            min(max(from + Int((offset / ModeListMetrics.row).rounded()), 0), max(0, count - 1))
        }
    }

    /// On what a landing asks for (Home, search, a link, AI providers' and Style's strength), else on what was chosen last while
    /// the app runs, else on Dictate.
    init(settings: AppSettings, navigation: SettingsNavigation) {
        self.settings = settings
        self.navigation = navigation
        let landed = navigation.landing.flatMap { ModePick.of($0.anchor, in: settings) }
        let last = UISnapshots.active ? nil : navigation.modePick
        let yours = navigation.landing.flatMap { ModePick.besideYourModes($0.anchor, in: settings) }
        _pick = State(initialValue: landed ?? yours ?? last ?? .builtIn(.dictate))
        _detailAlone = State(initialValue: landed != nil)
    }

    /// What's chosen, or Dictate once the mode chosen is gone (another computer deleted it).
    private var shown: ModePick {
        if case let .own(id) = pick, settings.customMode(id: id) == nil { return .builtIn(.dictate) }
        return pick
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
        GeometryReader { page in
            let width = page.size.width
            let panes = ListDetailFrame.panes(page: width, list: ListDetailLayout.modes)
            // The title in the place of every page's; the pane goes on to the window's edge, so its scroller stands there.
            let margin: CGFloat = max(Sheet.padding, (width - HistoryWidth.panes(page: width)) / 2)
            let alone = ListDetailFrame.isAlone(panes, detailAlone: detailAlone, hasChoice: true)
            ListDetail(panes: panes, title: SettingsPage.modes.title, hasChoice: true, detailAlone: $detailAlone,
                       onBack: { self.leavePane() }) {
                list(oneAtATime: panes.oneAtATime)
                    .padding(.trailing, panes.oneAtATime ? margin - ModeListMetrics.inset : 0)
            } detail: {
                detail
                    .environment(\.modePanePlace, ModePanePlace(isAlone: alone, trailing: margin))
            }
            .padding(.leading, margin - (alone ? Space.l : ModeListMetrics.inset))
            // A click on the page's own name in the sidebar shows the list again where the pane is alone.
            .onChange(of: navigation.clicksOnShownPage) {
                if alone { self.leavePane() }
                self.detailAlone = false
            }
            .overlayPreferenceValue(NewModeRowBounds.self) { row in self.sampleChooser(beside: row) }
        }
        .modifier(ModesSheet())
        .undoFootKeys(undo)
        .onAppear {
            held.hotkey = settings.hotkey
            held.start()
            if let anchor = navigation.landing?.anchor { self.opensChooser(for: anchor) }
        }
        .onChange(of: settings.hotkey) { held.hotkey = settings.hotkey }
        .onChange(of: navigation.landing?.serial) {
            guard let anchor = self.navigation.landing?.anchor, anchor.page == .modes else { return }
            self.land(on: anchor)
        }
        // The list changed under a drag (the sync folder): it starts again from where the rows are now.
        .onChange(of: settings.customModes.map(\.id)) { self.drag = nil }
        .onDisappear {
            recorder.stop()
            actionRecorder.stop()
            held.stop()
            // A blank mode left by way of the sidebar (WO-188).
            self.settleBlank()
        }
    }

    // MARK: What's chosen

    /// Shows `new` in the pane. `opens`: also where it takes the list's place (a click; the arrow keys stay in the list).
    private func choose(_ new: ModePick, opens: Bool = true) {
        if new != shown {
            stopRecording()
            settleBlank()
            fresh = nil
            keep(new)
        }
        if opens { detailAlone = true }
    }

    private func keep(_ new: ModePick) {
        pick = new
        navigation.modePick = new
    }

    /// A landing chooses the mode it's on; one on the list (its heading, New mode) shows the list.
    private func land(on anchor: SettingsAnchor) {
        if let landed = ModePick.of(anchor, in: settings) { return choose(landed) }
        if let yours = ModePick.besideYourModes(anchor, in: settings) { choose(yours, opens: false) }
        detailAlone = false
        opensChooser(for: anchor)
    }

    /// New mode, found by search or in the panel: its chooser, once the page is up.
    private func opensChooser(for anchor: SettingsAnchor) {
        guard !UISnapshots.active, anchor.page == .modes, anchor.section == HomeMode.sectionTitle, anchor.row == Self.newModeTitle,
              settings.customModes.count < CustomModes.limit else { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + SettingsLanding.scrollDelay + Motion.choiceDuration) {
            self.choosesMode = true
        }
    }

    /// A key being recorded, and what was wrong with the last one, stay on the pane they're on.
    private func stopRecording() {
        recorder.stop()
        recorder.message = nil
        actionRecorder.stop()
        actionRecorder.message = nil
    }

    /// The pane is left for the list, where they go one at a time.
    private func leavePane() {
        stopRecording()
        settleBlank()
    }

    private func added(_ mode: CustomMode, blank: Bool = false) {
        undo.endNote()
        choose(.own(mode.id))
        fresh = Fresh(id: mode.id, blank: blank ? mode : nil)
    }

    /// A mode made blank is left (WO-188): with an instruction typed the mode is kept; without one it goes. What else was set
    /// for it (its name, its key, an app) can be undone; one nothing was done with goes in silence.
    private func settleBlank() {
        guard let blank = fresh?.blank, let now = settings.customMode(id: blank.id) else { return }
        fresh = nil
        // One that isn't valid waits as it was typed.
        let typed = ModeEditorMetrics.drafts.draft(of: now.id)?.instruction ?? now.instruction
        guard !ModeList.keepsBlank(instruction: typed) else { return settings.finishCustomMode(now.id) }
        let runsInApps = !ModeApps.apps(of: now.id, in: settings.appProfiles).isEmpty
        guard let removed = settings.deleteCustomMode(now.id) else { return }
        if now != blank || removed.key != nil || runsInApps {
            offerUndo(of: removed, name: now.name)
        } else {
            undo.endNote()
        }
    }

    // MARK: The pane

    /// One mode's pane, and only that one; the next crossfades in (`Motion.choice`).
    private var detail: some View {
        let shown = self.shown
        return ZStack {
            pane(shown)
                .id(shown)
                .transition(.opacity)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .animation(Motion.choice, value: shown)
    }

    @ViewBuilder private func pane(_ shown: ModePick) -> some View {
        switch shown {
        case let .builtIn(mode): builtInPane(mode)
        case let .own(id): if let mode = settings.customMode(id: id) { ownPane(mode) }
        case .keys: keysPane
        }
    }

    /// The dictation key with how it works, Finish and send (the send key and Press Return together) and the other shortcuts.
    private var keysPane: some View {
        ModePane(ModePick.keysTitle, controls: { EmptyView() }) {
            dictationSection
            if let message = recorder.message { warning(message) }
            if shadowsCommonShortcut { warning(Self.shadowsText) }
            sendSection
            actionsSection
            if recordingAction?.isHeld != true, let message = actionRecorder.message { warning(message) }
        }
    }

    private func ownPane(_ mode: CustomMode) -> some View {
        let action = settings.slot(of: mode.id).flatMap { ShortcutAction.customMode($0) }
        let recording = action != nil && actionRecorder.isRecording && recordingAction == action
        return ModeEditor(settings: settings, navigation: navigation, mode: mode, isNew: fresh?.id == mode.id,
                          actions: self.moves(of: mode) + [duplicate(mode)], delete: { self.deleteMode(mode) }) {
            if let action { modeKeyControls(action, recording: recording) }
        } problem: {
            keyNote(refusal(of: action))
        }
    }

    /// Why the key just recorded for `action`, a custom mode's, was refused; nil when it wasn't.
    private func refusal(of action: ShortcutAction?) -> String? {
        action != nil && recordingAction == action ? actionRecorder.message : nil
    }

    /// A refused shortcut or a clash, flat under the section it's about.
    private func warning(_ text: String) -> some View {
        Banner(symbol: "exclamationmark.triangle.fill", color: .orange, text: text) { EmptyView() }
    }

    // MARK: The shortcuts

    /// The dictation key as the section's first row (round 11: the round 9 hero flattened): its keys as a chip that opens
    /// the ready-made keys, Record and (once changed) Reset. Under it the ready-made keys side by side, one click each, as 2.15.0's key caps were. Then, with Fn,
    /// the emoji-picker hint; and how the key works as the card's foot (WO-169).
    private var dictationSection: some View {
        let hotkey = settings.hotkey
        return CardSection(title: L("听写快捷键", "Dictation shortcut")) {
            dictationKeyRow(L("开始听写", "Start dictating"))
            CardDivider()
            CardRow(title: L("常用按键", "Common keys")) { presetPicker }
            CardDivider()
            mouseButtonRow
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

    /// The mouse button that dictates beside the key (4.12), with what stands in its way under it: a button that's taken, one
    /// that isn't heard, or a permission for a Logitech mouse's.
    @ViewBuilder private var mouseButtonRow: some View {
        actionRow(.dictate)
        if actionRecorder.isRecording, recordingAction == .dictate {
            keyNote(L("请按一下鼠标的侧键、中键或拇指键。没有反应的话，先在鼠标自带的软件里把这个键设为「不执行任何操作」，或者设为 F13 这样的按键。",
                      "Press a side, middle or thumb button. If nothing happens, set that button to “Do nothing” in the mouse's own software first, or to a key such as F13."),
                    color: Sheet.secondary)
        } else {
            keyNote(refusal(of: .dictate))
        }
        if logitech.blocked.contains(.bluetooth) {
            CardDivider()
            CardRow(icon: "computermouse", title: L("允许使用蓝牙", "Allow Bluetooth"),
                    help: L("罗技鼠标通过蓝牙连接时，Logi Options+ 接管的按键只能从蓝牙读取。OpenTypeless 只读取按键，不更改鼠标的设置。",
                            "With a Logitech mouse connected over Bluetooth, the buttons Logi Options+ has taken over can only be read there. OpenTypeless only reads them and never changes the mouse's settings.")) {
                Button(L("打开蓝牙设置", "Bluetooth Settings")) { Permissions.openBluetoothSettings() }
                    .buttonStyle(SheetLinkButtonStyle())
            }
        }
        if logitech.blocked.contains(.inputMonitoring) {
            CardDivider()
            CardRow(icon: "computermouse", title: L("允许输入监控", "Allow Input Monitoring"),
                    help: L("罗技接收器上的鼠标，被 Logi Options+ 接管的按键要有「输入监控」权限才能读取。OpenTypeless 只读取按键，不更改鼠标的设置。",
                            "With a Logitech receiver, reading the buttons Logi Options+ has taken over needs Input Monitoring. OpenTypeless only reads them and never changes the mouse's settings.")) {
                Button(L("打开输入监控设置", "Input Monitoring Settings")) { Permissions.openInputMonitoringSettings() }
                    .buttonStyle(SheetLinkButtonStyle())
            }
        }
    }

    /// The dictation key on Dictate's pane: its chip, whose menu has the ready-made keys and Record.
    private var dictationKeyControls: some View {
        HStack(spacing: Sheet.controlGap) {
            if recorder.isRecording {
                Button(L("取消", "Cancel")) { self.recorder.stop() }
                    .buttonStyle(SheetLinkButtonStyle())
                RecordingChip()
            } else {
                keyMenu
            }
        }
        .fixedSize()
    }

    private static var dictationKeyHelp: String {
        L("可以是单个修饰键（如 Fn、右 ⌘），也可以是组合键（如 ⌥ Space、F5）",
          "A single modifier (Fn, right ⌘…) or a combination (⌥ Space, F5…)")
    }

    /// The dictation key on Keys.
    private func dictationKeyRow(_ title: String) -> some View {
        let recording = recorder.isRecording
        var actions: [RowAction] = []
        if recording {
            actions.append(RowAction(title: L("取消", "Cancel")) { self.recorder.stop() })
        }
        // Record and Reset are in the key's own menu (4.10): beside it they said twice what the chip does.
        // What the key can be, behind the row's "?" (WO-169: it was a line under the card).
        return ShortcutRow(title: title,
                           help: Self.dictationKeyHelp,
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
            if hotkey != .fn {
                Button(L("恢复默认", "Reset")) {
                    recorder.stop()
                    settings.hotkey = .fn
                }
            }
        } label: {
            KeyCaps(caps: hotkey.keyCaps)
        }
        .menuStyle(.button)
        .buttonStyle(SheetButtonStyle(popUp: true, keys: true))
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
        recorder.allowsMouse = false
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

    // MARK: The list (4.0)

    private static var newModeTitle: String { L("新建模式", "New mode") }

    /// The rows the arrow keys go through, in the list's order.
    private var picks: [ModePick] {
        ModePick.builtInModes.map { ModePick.builtIn($0) } + settings.customModes.map { ModePick.own($0.id) } + [.keys]
    }

    /// The page's title and the modes, which scroll, with the keys under them, always in sight.
    private func list(oneAtATime: Bool) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            ScrollViewReader { proxy in
                ScrollView {
                    VStack(alignment: .leading, spacing: 0) {
                        pageTitle
                        builtInRows
                        yourModesHeading
                        ownRows
                        newModeRow
                        UndoFoot(model: undo, list: Self.modesUndoList)
                            .padding(.horizontal, ModeListMetrics.inset)
                    }
                    // Room for the chosen row's shadow, which the scroll view would cut.
                    .padding(.horizontal, Space.xs)
                    .padding(.bottom, Space.s)
                }
                .padding(.horizontal, -Space.xs)
                .onAppear { self.reveal(proxy) }
                .onChange(of: shown) { self.reveal(proxy) }
                .modifier(LandingScroll(proxy: proxy))
            }
            ModeListRow(symbol: "keyboard", title: ModePick.keysTitle, isChosen: shown == .keys) { self.click(.keys) }
                .padding(.vertical, Space.s)
        }
        .modifier(ListDetailKeys(ids: { self.picks }, selected: shown, focus: $listFocused,
                                 move: { self.choose($0, opens: false) },
                                 open: oneAtATime ? { self.detailAlone = true } : nil))
        .accessibilityElement(children: .contain)
        .accessibilityLabel(SettingsPage.modes.title)
    }

    /// Keeps the chosen row in sight: the arrows, a landing, a mode just made.
    private func reveal(_ proxy: ScrollViewProxy) {
        let shown = self.shown
        DispatchQueue.main.async { proxy.scrollTo(shown) }
    }

    private func click(_ row: ModePick) {
        choose(row)
        listFocused = true
    }

    private var pageTitle: some View {
        Text(SettingsPage.modes.title)
            .textStyle(.pageTitle)
            .foregroundStyle(Sheet.primary)
            .lineLimit(1)
            .accessibilityAddTraits(.isHeader)
            .accessibilityHint(PageHue.subtitle(.modes))
            .frame(minHeight: Space.xxl)
            .padding(.horizontal, ModeListMetrics.inset)
            .padding(.top, Sheet.titleTop)
            .padding(.bottom, Space.m)
    }

    /// The built-in modes, each with a line of what it's set to and its keys.
    private var builtInRows: some View {
        ForEach(ModePick.builtInModes, id: \.self) { mode in
            let row = ModePick.builtIn(mode)
            ModeListRow(symbol: ModeRowMetrics.symbol(mode), title: mode.title, line: line(of: mode), key: key(of: mode),
                        isChosen: shown == row) { self.click(row) }
                .id(row)
        }
    }

    private func line(of mode: HomeMode) -> String? {
        switch mode {
        case .dictate: return strengthLine
        case .ask: return L("答案显示在胶囊上方", "Answers above the capsule")
        case .editSelection: return L("说出怎么改", "Say how to change it")
        case .translate: return "→ " + translationTarget
        case .livePreview, .learnStyle: return nil
        }
    }

    /// A built-in mode's keys in a few signs, or that it's off.
    private func key(of mode: HomeMode) -> String? {
        let hold = settings.hotkey.keyCaps
        let off = L("关", "Off")
        switch mode {
        case .dictate: return settings.hotkey.displayName
        case .ask: return settings.shortcut(for: .ask)?.displayName ?? L("未设置", "Not set")
        case .editSelection: return settings.commandModeEnabled ? (hold + [settings.commandChord.keyCap]).joined(separator: " ") : off
        case .translate: return settings.translationEnabled ? (hold + [settings.translationChord.keyCap]).joined(separator: " ") : off
        case .livePreview, .learnStyle: return nil
        }
    }

    /// Dictate's line: "Standard clean-up".
    private var strengthLine: String {
        guard settings.polishStrength != .off else { return L("不整理", "No clean-up") }
        let strength = settings.polishStrength.displayName
        return L("整理：\(strength)", "\(strength) clean-up")
    }

    // MARK: The speaker's own modes (WO-125)

    /// "Your modes" and how many of the six there are, with the help WO-125 wrote; with none, what a mode is in a sentence.
    /// "Your modes" in search and the panel lands here.
    private var yourModesHeading: some View {
        let count = settings.customModes.count
        let name = L("你的模式", "Your modes")
        let landing = navigation.landing.flatMap { $0.anchor.section == HomeMode.sectionTitle && $0.anchor.row == name ? $0 : nil }
        return VStack(alignment: .leading, spacing: Space.xs) {
            HStack(alignment: .firstTextBaseline, spacing: Space.xs) {
                Text(name)
                    .textStyle(.sectionLabel)
                    .foregroundStyle(Sheet.primary)
                    .accessibilityAddTraits(.isHeader)
                HelpTip(text: L("你自己的模式按你写的指令改写你说的话：按住它的按键说话，松开后结果插入到光标处。指令会和你说的话一起发给整理模型。",
                                "A mode of your own rewrites what you say as your instruction asks: hold its key and speak, and the result goes in at the cursor. The instruction is sent with what you say to the clean-up model."),
                        topic: name)
                Spacer(minLength: 0)
                if count > 0 {
                    Text(verbatim: "\(count) / \(CustomModes.limit)")
                        .textStyle(.detail, numeric: true)
                        .foregroundStyle(Sheet.secondary)
                }
            }
            if count == 0 {
                Text(L("你自己的模式会按你的要求改写你说的话，有自己的按键。", "A mode of your own rewrites what you say the way you ask, with a key of its own."))
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        // A heading is no taller than its letters: the landing's light has room over and under them.
        .padding(.vertical, Space.xs)
        .modifier(LandingTarget(landing: landing, scrollID: SettingsLanding.rowScrollID))
        .padding(.horizontal, ModeListMetrics.inset)
        .padding(.top, Space.l)
        .padding(.bottom, Space.xs)
    }

    /// The name of the modes' list for its Undo foot.
    static let modesUndoList = "modes"

    private var ownRows: some View {
        let modes = settings.customModes
        return ForEach(Array(modes.enumerated()), id: \.element.id) { index, mode in
            self.ownRow(mode, at: index, of: modes.count)
        }
    }

    /// One of the speaker's modes: dragged to another place, or moved, copied and deleted from its context menu (and VoiceOver's
    /// actions), as from the … of its pane.
    private func ownRow(_ mode: CustomMode, at index: Int, of count: Int) -> some View {
        let row = ModePick.own(mode.id)
        let place = drag?.place(among: count)
        let isDragged = drag?.id == mode.id
        let actions = self.moves(of: mode) + [duplicate(mode)]
        return ModeListRow(symbol: ModeIcon.of(mode).symbol, title: mode.name, line: ModeList.line(of: mode), key: ownKey(of: mode),
                           isChosen: shown == row) { self.click(row) }
            .contextMenu {
                ForEach(actions) { action in
                    Button(action.title, action: action.perform).disabled(action.refusal != nil)
                }
                Divider()
                Button(L("删除模式", "Delete mode")) { self.deleteMode(mode) }
            }
            .accessibilityActions {
                ForEach(actions) { action in Button(action.title, action: action.perform) }
                Button(L("删除模式", "Delete mode")) { self.deleteMode(mode) }
            }
            .offset(y: shift(of: index, among: count))
            .animation(isDragged || Motion.reduced ? nil : Motion.quick, value: place)
            .zIndex(isDragged ? 1 : 0)
            .gesture(dragging(mode, from: index))
            .id(row)
    }

    /// The keys that run one of the speaker's modes in a few signs: the ones that switch to it while speaking, else its own.
    private func ownKey(of mode: CustomMode) -> String? {
        guard mode.isOn else { return L("关", "Off") }
        if settings.modeDigits, let digit = ModeDigits.digit(of: mode.id, in: settings.customModes) {
            return settings.hotkey.digitCaps(digit).joined(separator: " ")
        }
        return settings.slot(of: mode.id).flatMap { ShortcutAction.customMode($0) }.flatMap { settings.shortcut(for: $0)?.displayName }
    }

    // MARK: Dragging the order (4.0)

    /// How far a row stands from its place while one is dragged: the dragged one follows the pointer within the list, and those
    /// it passed make room.
    private func shift(of index: Int, among count: Int) -> CGFloat {
        guard let drag else { return 0 }
        let row = ModeListMetrics.row
        if index == drag.from { return min(max(drag.offset, -CGFloat(drag.from) * row), CGFloat(count - 1 - drag.from) * row) }
        let place = drag.place(among: count)
        if index > drag.from, index <= place { return -row }
        if index < drag.from, index >= place { return row }
        return 0
    }

    private func dragging(_ mode: CustomMode, from index: Int) -> some Gesture {
        DragGesture(minimumDistance: 5, coordinateSpace: .global)
            .onChanged { value in
                self.drag = ModeDrag(id: mode.id, from: index, offset: value.translation.height)
            }
            .onEnded { _ in self.drop(mode) }
    }

    /// Lets the dragged mode go where it is: the rows stand there already, so the new order comes without a motion.
    private func drop(_ mode: CustomMode) {
        guard let drag else { return }
        let place = drag.place(among: settings.customModes.count)
        var still = Transaction()
        still.disablesAnimations = true
        let moved = withTransaction(still) {
            self.drag = nil
            return self.settings.moveCustomMode(mode.id, to: place)
        }
        if moved { sayPlace(of: mode) }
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

    /// Duplicate (WO-202): a copy right after the mode, everything it has but its key, chosen once it's there. Off, with the
    /// reason, while there are as many modes as there can be.
    private func duplicate(_ custom: CustomMode) -> RowAction {
        let refusal = settings.customModes.count < CustomModes.limit ? nil : CustomModes.Problem.full.message
        return RowAction(title: L("创建副本", "Duplicate"), refusal: refusal) {
            if let refusal { return UndoNotes.say(refusal) }
            let copy = withAnimation(Motion.reduced ? nil : Motion.quick) { self.settings.duplicateCustomMode(custom.id) }
            guard let made = copy else { return }
            self.choose(.own(made.id), opens: false)
            UndoNotes.say(L("已添加副本“\(made.name)”", "“\(made.name)” added as a copy"))
        }
    }

    /// Moves a mode in the list, which the panel, Apps and History's menu follow.
    private func move(_ custom: CustomMode, by steps: Int) {
        let moved = withAnimation(Motion.reduced ? nil : Motion.quick) { self.settings.moveCustomMode(custom.id, by: steps) }
        if moved { sayPlace(of: custom) }
    }

    /// VoiceOver says where a mode is now.
    private func sayPlace(of custom: CustomMode) {
        guard let place = settings.customModes.firstIndex(where: { $0.id == custom.id }) else { return }
        let count = settings.customModes.count
        UndoNotes.say(L("“\(custom.name)”现在是第 \(place + 1) 个，共 \(count) 个", "“\(custom.name)” is now \(place + 1) of \(count)"))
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

    /// New mode (WO-188): a small chooser beside it, a blank one or an example, and nothing is made until one is picked. With 6
    /// modes it's off and says so.
    private var newModeRow: some View {
        let full = settings.customModes.count >= CustomModes.limit
        let problem = full ? CustomModes.Problem.full.message : nil
        let landing = navigation.landing.flatMap {
            $0.anchor.section == HomeMode.sectionTitle && $0.anchor.row == Self.newModeTitle ? $0 : nil
        }
        // A button of its own: the arrows pass it by, since it's no mode, and Tab comes to it.
        return Button { self.choosesMode = true } label: {
            ModeListRow(symbol: "plus", title: Self.newModeTitle, line: problem, isQuiet: true)
        }
            .buttonStyle(ModeListButtonStyle())
            .focusEffectDisabled(false)
            .accessibilityLabel(Self.newModeTitle)
            .accessibilityValue(problem ?? "")
            .disabled(full)
            .help(problem ?? L("从示例开始，或从空白开始", "Start from an example, or a blank one"))
            .popover(isPresented: $choosesMode, arrowEdge: .trailing) { modeChooser }
            .anchorPreference(key: NewModeRowBounds.self, value: .bounds) { Optional($0) }
            .modifier(LandingTarget(landing: landing, scrollID: SettingsLanding.rowScrollID))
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

    /// The chooser as its picture shows it (`modes-new-en.png`): in the page, beside its row, since a popover is a window of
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
                    .offset(x: bounds.maxX + Space.m)
            }
        }
    }

    /// Makes a blank mode and chooses it, on an empty instruction. It isn't one of the speaker's until it has one
    /// (`settleBlank`); until then it's kept nowhere but here, on an instruction of ours.
    private func makeBlankMode() {
        guard let made = settings.addCustomMode(name: ModeList.freeName(L("我的模式", "My mode"), beside: settings.customModes),
                                                instruction: L("把我说的话整理好。", "Tidy up what I said."), unfinished: true) else { return }
        // The editor shows what waits: an instruction not written yet.
        let empty = CustomModes.edited(made, name: made.name, instruction: "", existing: settings.customModes)
        ModeEditorMetrics.drafts.note(empty, name: made.name, instruction: "")
        added(made, blank: true)
    }

    /// Makes a mode from an example, under a name no other mode has, and chooses it.
    private func makeMode(name: String, instruction: String) {
        guard let made = settings.addCustomMode(name: ModeList.freeName(name, beside: settings.customModes),
                                                instruction: instruction) else { return }
        added(made)
    }

    /// Deletes a mode, with Undo at the end of the list, as Words' rows are undone; the next one, or the one before the last, is
    /// chosen, and where the pane was alone the list is shown.
    private func deleteMode(_ custom: CustomMode) {
        let place = settings.customModes.firstIndex { $0.id == custom.id } ?? 0
        let isShown = shown == .own(custom.id)
        if isShown {
            stopRecording()
            fresh = nil
        }
        guard let removed = settings.deleteCustomMode(custom.id) else { return }
        if isShown {
            let left = settings.customModes
            let next = left.indices.contains(place) ? left[place] : left.last
            keep(next.map { ModePick.own($0.id) } ?? .builtIn(.dictate))
            detailAlone = false
        }
        offerUndo(of: removed, name: custom.name)
        listFocused = true
    }

    /// "Removed “Email reply” · Undo" at the end of the list.
    private func offerUndo(of removed: AppSettings.CustomModeRemoval, name: String) {
        let store = settings
        undo.offer(UndoNotes.removed(name), in: Self.modesUndoList) {
            _ = store.restoreCustomMode(removed)
        }
    }

    /// Ask's key as a chip that opens the ready-made keys, Record shortcut and Clear.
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
        .buttonStyle(SheetButtonStyle(popUp: true, keys: shortcut != nil))
        .menuIndicator(.hidden)
        .fixedSize()
        .help(value)
        .accessibilityLabel(L("「提问」的按键", "Ask's key"))
        .accessibilityValue(value)
    }

    /// Ask's ready-made keys: the dictation key's, without Fn (the emoji picker's key, and the dictation key's default).
    static let askPresets: [Hotkey] = [.rightCommand, .rightOption, .rightControl]

    // MARK: The built-in modes' panes (WO-194, 4.0)

    @ViewBuilder private func builtInPane(_ mode: HomeMode) -> some View {
        switch mode {
        case .dictate: dictatePane
        case .ask: askPane
        case .editSelection: editPane
        case .translate: translatePane
        case .livePreview, .learnStyle: EmptyView()
        }
    }

    /// A refused key, or one that takes a shortcut every app knows, under its row.
    @ViewBuilder private func keyNote(_ text: String?, color: Color = Brand.warning) -> some View {
        if let text {
            Text(text)
                .textStyle(.detail)
                .foregroundStyle(color)
                .fixedSize(horizontal: false, vertical: true)
                .padding(.bottom, RowMetrics.sheetVerticalPadding)
        }
    }

    /// The … of a built-in mode: `fill` puts the last dictation on the stage; and the way to the keys.
    private func builtInMenu(fill: (() -> Void)? = nil) -> some View {
        ModeMenu {
            if let fill {
                Button(TrialModel.useLastTitle, action: fill).disabled(!TrialModel.hasDictation)
                Divider()
            }
            Button(ModePick.keysTitle) { self.choose(.keys) }
        }
    }

    /// Dictate: its stage at the strength chosen, and how it runs: the strength, its key, the model that cleans up, set on AI
    /// providers, and the way to About me and the writing style.
    private var dictatePane: some View {
        let key = settings.hotkey.displayName
        return WithTrial({ TrialModel(ModeSample(said: UiLines.strengthSampleRaw, got: UiLines.strengthSampleStandard)) }) { trial in
            ModePane(HomeMode.dictate.title,
                     use: L("按住 \(key) 说话，松开后整理好的文字插入到光标处。",
                            "Hold \(key) and speak; let go, and the text goes in at the cursor, cleaned up."),
                     controls: { self.builtInMenu { trial.fill(TrialModel.lastDictation) } }) {
                ModeStage(.dictate, trial: trial)
                dictateRuns
            }
        }
    }

    private var dictateRuns: some View {
        RunsCard(landingSection: HomeMode.dictate.title) {
            RunsRow { DictateStrength(settings: settings) }
            RunsRow {
                CardRow(title: L("按键", "Key"), help: Self.dictationKeyHelp) { dictationKeyControls }
                keyNote(recorder.message ?? (settings.hotkey.shadowsCommonShortcut ? Self.shadowsText : nil))
            }
            RunsRow { modelRow(L("整理模型", "Clean-up model"), isAsked: settings.polishStrength != .off) }
            RunsRow {
                RunsValueRow(title: L("你的偏好和风格", "Your preferences and style")) { self.navigation.page = .you }
            }
        }
    }

    /// The clean-up's model, which answers in every built-in mode (WO-201), and the way to where it's set. `title`: "Clean-up
    /// model" in Dictate alone; the others clean nothing up (WO-223). `isAsked`: false for Dictate while clean-up is off.
    private func modelRow(_ title: String = L("模型", "Model"), isAsked: Bool = true) -> some View {
        let provider = settings.polishProvider
        let model = ModelsPage.shortName(settings.polishModel, provider)
        let line = isAsked ? "\(model) · \(provider.displayName)" : L("关闭整理时不使用", "Not used while clean-up is off")
        return RunsValueRow(title: title, value: line, isName: isAsked, tip: SettingsPage.ai.title) {
            self.navigation.land(on: SettingsAnchor(page: .ai, section: ModelsPage.cleanUpTitle, row: ModelsPage.modelTitle))
        }
    }

    /// Ask: its stage, a second question after the first; what was asked lately; and how it runs.
    private var askPane: some View {
        WithTrial({ TrialModel(ModeSamples.askNext, after: ModeSamples.ask) }) { trial in
            ModePane(HomeMode.ask.title, use: askLine, help: ShortcutAction.ask.subtitle, controls: { self.builtInMenu() }) {
                ModeStage(.ask, trial: trial)
                AskedLatelyCard(openHistory: { self.navigation.page = .history }, open: { id in
                    self.navigation.page = .history
                    self.navigation.historyEntry = HistoryEntryRequest(record: id)
                }, ask: { trial.fill($0) })
                askRuns
            }
        }
    }

    private var askRuns: some View {
        RunsCard(landingSection: HomeMode.ask.title) {
            RunsRow {
                CardRow(title: L("按键", "Key")) { askKeyControls }
                keyNote(refusal(of: .ask))
            }
            RunsRow { modelRow() }
            RunsRow { aboutMeRow }
            RunsRow {
                CardRow(title: L("选中的文字", "Selected text"),
                        help: L("提问时如果选中了文字，问题就是关于它的；选中的文字会一起发给整理服务商，不会被替换。",
                                "When some text is selected as you ask, the question is about it: it goes to the clean-up provider with the question, and is never replaced.")) {
                    Text(L("有选中就一起问", "Goes with the question")).textStyle(.rowTitle).foregroundStyle(Sheet.secondary)
                }
            }
        }
    }

    /// Who is asking, and the way to where it's set.
    private var aboutMeRow: some View {
        let about = settings.aboutMe
        let who = [about.name, about.work].filter { !$0.isEmpty }.joined(separator: " · ")
        let value = !who.isEmpty ? who : about.signs ? L("已填写", "Filled in") : L("填写你的名字", "Add your name")
        return RunsValueRow(title: AboutMeText.heading, value: value, isName: !who.isEmpty, tip: AboutMeText.link(about).help) {
            self.navigation.land(on: AboutMeText.anchor)
        }
    }

    /// How Ask is used, with its key while it has one.
    private var askLine: String {
        guard let key = settings.shortcut(for: .ask)?.displayName else {
            return L("设一个按键，按住它说出问题，答案显示在胶囊上方。", "Set a key, hold it and ask a question; the answer shows above the capsule.")
        }
        return L("按住 \(key) 说出问题，答案显示在胶囊上方。可以接着追问。",
                 "Hold \(key) and ask; the answer shows above the capsule. You can follow up.")
    }

    /// Edit selection: its stage with a text selected and how to change it, its switch, and the key pressed with the dictation key.
    private var editPane: some View {
        let chord = settings.commandChord
        let key = settings.hotkey.displayName
        return WithTrial({ TrialModel(ModeSamples.edit) }) { trial in
            ModePane(HomeMode.editSelection.title,
                     use: L("选中文字，按住 \(key) 再按一下 \(chord.label)，说出怎么改。",
                            "Select text, hold \(key), press \(chord.label), and say how to change it."),
                     help: Self.editHelp, controls: {
                         RowSwitch(title: HomeMode.editSelection.title, isOn: $settings.commandModeEnabled)
                         self.builtInMenu { trial.fill(ModeSamples.edit.said, selected: TrialModel.lastInsertion) }
                     }) {
                ModeStage(.edit, trial: trial)
                RunsCard(landingSection: HomeMode.editSelection.title) {
                    RunsRow {
                        switchKeyRow($settings.commandChord,
                                     clash: settings.commandChordClashes ? L("和「翻译」的切换键相同，请换一个", "Translate uses this key too — pick another") : nil)
                    }
                    RunsRow { modelRow() }
                }
            }
        }
    }

    /// The key pressed while the dictation key is held, Edit selection's or Translate's.
    private func switchKeyRow(_ chord: Binding<TranslationChord>, clash: String? = nil) -> some View {
        CardRow(title: L("切换键", "Switch key"), subtitle: clash, help: Self.switchKeyHelp, detailBelow: true) {
            SheetPopUp(title: L("切换键", "Switch key"), selection: chord, value: chord.wrappedValue.label) {
                ForEach(TranslationChord.allCases, id: \.self) { Text($0.label).tag($0) }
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

    /// Translate: its stage with a sentence and its translation, its switch, the language translations go into (one typed in for
    /// Other…) and the key pressed with the dictation key.
    private var translatePane: some View {
        let chord = settings.translationChord
        let key = settings.hotkey.displayName
        let language = translationLanguageID
        return WithTrial({ TrialModel(ModeSamples.translation(into: language)) }) { trial in
            ModePane(HomeMode.translate.title,
                     use: L("按住 \(key) 再按一下 \(chord.label)，然后说话；插入的是翻译。",
                            "Hold \(key), press \(chord.label), and speak; the translation goes in."),
                     help: L("说什么语言都可以。只需一次模型请求，和整理一样快；翻译不可用时，会改为插入整理后的原文。",
                             "Speak in any language. It takes one model request, as quick as a clean-up. When the translation can't be used, the cleaned-up original goes in instead."),
                     controls: {
                         RowSwitch(title: HomeMode.translate.title, isOn: $settings.translationEnabled)
                         self.builtInMenu { trial.fill(TrialModel.lastDictation) }
                     }) {
                ModeStage(.translate(language), trial: trial)
                    .onChange(of: language) { _, new in trial.show(ModeSamples.translation(into: new)) }
                translateRuns
            }
        }
    }

    private var translateRuns: some View {
        RunsCard(landingSection: HomeMode.translate.title) {
            RunsRow {
                CardRow(title: L("翻译成", "Translate into")) {
                    SheetPopUp(title: L("翻译成", "Translate into"), selection: $settings.translationLanguage, value: chosenLanguage) {
                        ForEach(TranslationLanguage.allCases, id: \.self) { Text($0.nativeName).tag($0.rawValue) }
                        Text(L("其他…", "Other…")).tag(AppSettings.otherTranslationLanguage)
                    }
                }
            }
            if settings.translationLanguage == AppSettings.otherTranslationLanguage {
                RunsRow { otherLanguageRow }
            }
            RunsRow { switchKeyRow($settings.translationChord) }
            RunsRow { modelRow() }
        }
    }

    private var otherLanguageRow: some View {
        CardRow(title: L("语言", "Language"),
                help: L("用它的名字，比如 Italiano、繁體中文、Tiếng Việt",
                        "By its name: Italiano, 繁體中文, Tiếng Việt…")) {
            TextField("", text: $settings.translationOtherLanguage)
                .fieldPrompt(L("语言", "Language"), isEmpty: settings.translationOtherLanguage.isEmpty, isLabel: true)
                .multilineTextAlignment(.leading)
                .sheetField()
                .frame(width: 160)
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
        case .dictate: return "computermouse"
        case .pasteLastDictation: return "doc.on.clipboard"
        case .openScratchpad: return "note.text"
        case .undoLastInsertion: return "arrow.uturn.backward"
        case .ask: return "questionmark.bubble"
        case .customMode1, .customMode2, .customMode3, .customMode4, .customMode5, .customMode6: return "square.and.pencil"
        }
    }

    // MARK: Finish and send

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

/// A quiet text action at a shortcut row's end ("Record", "Reset", "Clear") or in a mode's menu: its words, what VoiceOver says for it when
/// that's longer, and what it does.
struct RowAction: Identifiable {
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

/// Where New mode's row stands in the page, for the picture of its chooser (WO-188).
private struct NewModeRowBounds: PreferenceKey {
    static var defaultValue: Anchor<CGRect>? { nil }

    static func reduce(value: inout Anchor<CGRect>?, nextValue: () -> Anchor<CGRect>?) {
        value = value ?? nextValue()
    }
}

/// What Modes, Home and the onboarding share of the built-in modes' look.
enum ModeRowMetrics {
    /// The picture that shows New mode's chooser (`modes-new-<lang>.png`, WO-188).
    nonisolated(unsafe) static var choosesInSnapshots = false

    /// A mode's outline (Translate's bubble, as Home draws it).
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
            .sheetFieldGround()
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
    @State private var hovering = false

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
            // Key caps are keys already: nothing behind them but the hover fill (4.10).
            .background(shape.fill(recording ? Sheet.controlFill : hovering ? Sheet.controlFillHover : Color.clear))
            .overlay(
                shape.strokeBorder(recording ? Brand.voice : unset ? Sheet.hairline : Color.clear,
                                   style: StrokeStyle(lineWidth: 1, dash: unset ? [3, 2] : [CGFloat]()))
            )
            .contentShape(shape)
            .onHover { self.hovering = $0 }
        }
        .buttonStyle(.plain)
        .padding(.trailing, recording || unset ? 0 : -Space.xs)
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

/// What New mode offers (WO-188, in a popover on its row): a blank mode, then the examples, a line of what each makes under its name (WO-202). One that's a mode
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
                ChooserRow(symbol: Self.symbol(of: example), title: example.name, line: example.line,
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

    /// The outline the mode will have in the list.
    private static func symbol(of example: ModeList.Example) -> String {
        let starter = CustomModes.starters.first { $0.name == example.name }
        return (starter.flatMap { ModeIcon.icon(starter: $0.id) } ?? .own).symbol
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
                    .foregroundStyle(isAdded ? Sheet.secondary : Sheet.primary)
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
