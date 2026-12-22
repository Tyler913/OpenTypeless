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
    /// For Learn my style's "On Style ›" (WO-105): it lands there.
    @ObservedObject var navigation: SettingsNavigation
    @StateObject private var recorder = HotkeyRecorder()
    /// Records the actions' shortcuts; `recordingAction` says whose.
    @StateObject private var actionRecorder = HotkeyRecorder()
    @State private var recordingAction: ShortcutAction?
    /// Whether the dictation key is held down now, so its chip can show it: live proof the key works.
    @StateObject private var held = HeldKeyWatcher()
    /// The Modes card's chord rows (Ask's, Edit selection's, Translate's and the custom modes'), which stack their keys
    /// together or not at all (WO-123).
    @StateObject private var modeFamily = RowFamily()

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

    var body: some View {
        // Round 11: a quiet sheet in two columns. WO-105: the left column is the keys and the modes, the family Home shows
        // (one name each, Home's): the dictation key, then Modes, a row per mode with its glyph, a line of what it does,
        // its keys and its switch, its options folded under it. The right column is how the key works, Finish and send
        // (the send key and Press Return together) and the other shortcuts. Links went to General. One column below
        // `Sheet.twoColumnsFrom`, left first. No hero: the dictation key is the first row.
        PageScaffold(page: .keys, wide: true) {
            SheetColumns {
                dictationSection
                if let message = recorder.message { warning(message) }
                modesSection
                // Ask's refusals under the section its row is in (WO-98), the other actions' under theirs.
                if recordingAction == .ask, let message = actionRecorder.message { warning(message) }
                if shadowsCommonShortcut {
                    warning(L("这个组合会在所有应用里覆盖同名的系统快捷键。", "This combination overrides the same shortcut in every app."))
                }
            } right: {
                usageSection
                sendSection
                actionsSection
                if recordingAction != .ask, let message = actionRecorder.message { warning(message) }
            }
        }
        .onAppear {
            held.hotkey = settings.hotkey
            held.start()
        }
        .onChange(of: settings.hotkey) { held.hotkey = settings.hotkey }
        .onDisappear {
            recorder.stop()
            actionRecorder.stop()
            held.stop()
        }
    }

    /// A refused shortcut or a clash, flat under the section it's about.
    private func warning(_ text: String) -> some View {
        Banner(symbol: "exclamationmark.triangle.fill", color: .orange, text: text) { EmptyView() }
    }

    // MARK: The shortcuts (left)

    /// The dictation key as the section's first row (round 11: the round 9 hero flattened): its keys as a chip that opens
    /// the ready-made keys, Record and (once changed) Reset before it, always in sight (round 11a: they showed only under
    /// the pointer). Under it the ready-made keys side by side, one click each, as 2.15.0's key caps were. Then, with Fn,
    /// the emoji-picker hint.
    private var dictationSection: some View {
        let hotkey = settings.hotkey
        let recording = recorder.isRecording
        var actions: [RowAction] = []
        if recording {
            actions.append(RowAction(title: L("取消", "Cancel")) { recorder.stop() })
        } else {
            actions.append(RowAction(title: L("录制", "Record"), label: L("录制快捷键", "Record shortcut")) { recordHotkey() })
            if hotkey != .fn {
                actions.append(RowAction(title: L("恢复默认", "Reset")) {
                    recorder.stop()
                    settings.hotkey = .fn
                })
            }
        }
        // What the key can be, under the section that sets it (round 13a: it hung under How it works).
        return CardSection(title: L("听写快捷键", "Dictation shortcut"),
                           footer: L("可以是单个修饰键（如 Fn、右 ⌘），也可以是组合键（如 ⌥ Space、F5）",
                                     "A single modifier (Fn, right ⌘…) or a combination (⌥ Space, F5…)")) {
            ShortcutRow(title: L("开始听写", "Start dictating"), actions: actions, revealed: true) {
                if recording {
                    RecordingChip()
                } else {
                    keyMenu
                }
            }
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
        }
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

    // MARK: The modes (left, WO-105)

    /// The modes as Home lists them, under Home's names (`HomeMode`), but Dictate, which is the section above: Ask, Edit
    /// selection, Translate, Live preview, and Learn my style as a link to Style, where it's set. Each mode's options are
    /// folded under its row.
    private var modesSection: some View {
        let hotkey = settings.hotkey
        return CardSection(title: HomeMode.sectionTitle) {
            askRow
            CardDivider()
            // One click to a key for Ask, as for the dictation key (WO-105), set in under Ask's name.
            CardRow(title: L("常用按键", "Common keys")) { askPresetPicker }
                .padding(.leading, ModeRowMetrics.textInset)
            CardDivider()
            ModeRow(mode: .editSelection,
                    line: L("选中文字，按住按键说出怎么改", "Select text, hold the keys and say how to change it"),
                    isOn: $settings.commandModeEnabled, foldRows: [L("切换键", "Switch key")],
                    family: modeFamily.member("editSelection")) {
                Chord(keys: hotkey.keyCaps + [settings.commandChord.keyCap])
            } fold: {
                commandModeOptions
            }
            CardDivider()
            ModeRow(mode: .translate,
                    line: L("说任何语言，插入的是翻译", "Speak any language; the translation goes in"),
                    isOn: $settings.translationEnabled,
                    foldRows: [L("翻译成", "Translate into"), L("语言", "Language"), L("切换键", "Switch key")],
                    family: modeFamily.member("translate")) {
                Chord(keys: hotkey.keyCaps + [settings.translationChord.keyCap], result: translationTarget)
            } fold: {
                translationOptions
            }
            CardDivider()
            ModeRow(mode: .livePreview,
                    line: L("测试版：说话时在录音条里显示识别到的文字", "Beta: show words in the capsule as you speak"),
                    help: L("说话时在录音条上方显示识别到的文字，由这台 Mac 本地识别。只是预览：插入的文字仍然来自语音转文字服务商。第一次使用会下载对应语言的语音模型。",
                            "Shows what you're saying above the capsule as you talk, recognised on this Mac. Only a preview: the inserted text still comes from your speech-to-text provider. The first time, macOS downloads a speech model for your language."),
                    isOn: $settings.livePreview) {
                EmptyView()
            } fold: {
                EmptyView()
            }
            CardDivider()
            // Set on Style, with what it learned (WO-100): a link there, not a second switch.
            ModeRow(mode: .learnStyle, line: L("从你发出的文字中学习", "From what you send")) {
                Button(L("在「风格」页 ›", "On Style ›")) { navigation.land(on: HomeMode.anchor(.learnStyle)) }
                    .buttonStyle(SheetLinkButtonStyle(style: .body))
                    .fixedSize()
            } fold: {
                EmptyView()
            }
        }
    }

    /// Ask (WO-98: a mode beside dictation): its key as a chip, Record and Clear always in sight before it, as the
    /// dictation key's are.
    private var askRow: some View {
        let recording = actionRecorder.isRecording && recordingAction == .ask
        let shortcut = settings.shortcut(for: .ask)
        return ModeRow(mode: .ask, line: ShortcutAction.ask.rowLine ?? "", help: ShortcutAction.ask.subtitle,
                       family: modeFamily.member("ask")) {
            HStack(spacing: Sheet.controlGap) {
                if recording {
                    Button(L("取消", "Cancel")) { actionRecorder.stop() }
                        .buttonStyle(SheetLinkButtonStyle())
                } else {
                    Button(L("录制", "Record")) { record(.ask) }
                        .buttonStyle(SheetLinkButtonStyle())
                        .accessibilityLabel(L("录制快捷键", "Record shortcut"))
                    if shortcut != nil {
                        Button(L("清除", "Clear")) { settings.setShortcut(nil, for: .ask) }
                            .buttonStyle(SheetLinkButtonStyle())
                            .accessibilityLabel(L("清除快捷键", "Clear shortcut"))
                    }
                }
                ShortcutChip(caps: shortcut?.keyCaps, recording: recording) {
                    if recording { actionRecorder.stop() } else { record(.ask) }
                }
            }
        } fold: {
            EmptyView()
        }
    }

    /// The ready-made keys for Ask (WO-105), as the dictation key's: right ⌘ · right ⌥ · right ⌃, leaving out the one the
    /// dictation key is. One click sets it; none is selected while Ask has another key, or none.
    private var askPresetPicker: some View {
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
        return SheetSegmented(L("常用按键", "Common keys"), selection: chosen, options: Array(presets.indices)) { index in
            presets[index].displayName
        }
        .fixedSize()
    }

    /// Ask's ready-made keys: the dictation key's, without Fn (the emoji picker's key, and the dictation key's default).
    static let askPresets: [Hotkey] = [.rightCommand, .rightOption, .rightControl]

    /// Edit selection's options (its fold): the key pressed with the dictation key, then what the mode does.
    @ViewBuilder private var commandModeOptions: some View {
        let chord = settings.commandChord
        CardRow(title: L("切换键", "Switch key"),
                subtitle: settings.commandChordClashes ? L("和「翻译」的切换键相同，请换一个", "Translate uses this key too — pick another") : nil,
                help: L("按住听写快捷键时按下它（左右两边都可以）", "Pressed while you hold the dictation shortcut (either side)")) {
            SheetPopUp(title: L("切换键", "Switch key"), selection: $settings.commandChord, value: chord.label) {
                ForEach(TranslationChord.allCases, id: \.self) { Text($0.label).tag($0) }
            }
        }
        CardDivider()
        ModeHelp(text: L("选中任意应用里的文字，按住听写快捷键时再按一下 \(chord.label)，说出怎么改（“正式一点”“翻译成英文”“修正语法”），松开后选中的文字就会被替换，可以用撤销恢复。问关于它的问题（“这是什么意思”），答案会显示并复制。没有选中文字时什么都不会改；密码框和终端不会被读取。",
                         "Select text in any app, hold the dictation shortcut and press \(chord.label) too, and say how to change it (“more formal”, “translate to English”, “fix the grammar”): when you let go, the selection is replaced, and Undo brings it back. Ask about it (“what does this mean”) and the answer is shown and copied. Nothing changes when no text is selected; password fields and terminals are never read.")
                     + "\n\n" + L("想问任何问题（选没选中文字都行），用「提问」，它有自己的按键。",
                                   "To ask about anything, selected or not, use Ask (its own key)."))
    }

    /// Translate's options (its fold): the language translations go into (one typed in for Other…), the key pressed with
    /// the dictation key, then what the mode does.
    @ViewBuilder private var translationOptions: some View {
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
                TextField(L("语言", "Language"), text: $settings.translationOtherLanguage, prompt: Text(L("语言", "Language")))
                    .labelsHidden()
                    .multilineTextAlignment(.leading)
                    .sheetField()
                    // As the model ID field: 180 from the default window up, down to 140 below it.
                    .containerRelativeFrame(.horizontal) { page, _ in
                        CGFloat(WindowLayout.fieldWidth(pageWidth: page, minimum: 140, maximum: 180))
                    }
            }
        }
        CardDivider()
        CardRow(title: L("切换键", "Switch key"),
                help: L("按住听写快捷键时按下它（左右两边都可以）",
                        "Pressed while you hold the dictation shortcut (either side)")) {
            SheetPopUp(title: L("切换键", "Switch key"), selection: $settings.translationChord, value: settings.translationChord.label) {
                ForEach(TranslationChord.allCases, id: \.self) { Text($0.label).tag($0) }
            }
        }
        CardDivider()
        ModeHelp(text: L("说什么语言都可以，插入的是翻译。只需一次模型请求，和整理一样快；翻译不可用时，会改为插入整理后的原文。",
                         "Speak in any language; what goes in is the translation. It takes one model request, as quick as a clean-up. When the translation can't be used, the cleaned-up original goes in instead."))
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
        return ShortcutRow(icon: Self.symbol(for: action), title: action.title, subtitle: action.rowLine, help: action.subtitle,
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
                actionRecorder.message = conflict.message
            } else {
                settings.setShortcut(recorded, for: action)
            }
        }
        actionRecorder.start()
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

    // MARK: How it works and the options (right)

    /// How the dictation key works, as a legend: hold, tap, Esc, each with its keys at the row's end. (What the round 9
    /// hero said in a line, and its "?" at length.) What the key can be is the Dictation shortcut section's footer.
    private var usageSection: some View {
        let caps = settings.hotkey.keyCaps
        return CardSection(title: L("用法", "How it works")) {
            CardRow(title: L("按住说话", "Hold to talk"),
                    subtitle: L("按住快捷键说话，松开后自动整理并插入到光标处", "Hold the shortcut while you speak; release to clean up and insert")) {
                KeyCaps(caps: caps).accessibilityHidden(true)
            }
            CardDivider()
            CardRow(title: L("轻点一下：免手持", "Tap once: hands-free"), subtitle: tapOnceLine) {
                KeyCaps(caps: caps).accessibilityHidden(true)
            }
            CardDivider()
            CardRow(title: L("Esc 取消", "Esc to cancel"),
                    subtitle: L("录音或处理过程中随时取消", "Cancel any time while recording or processing")) {
                KeyCaps(caps: ["esc"]).accessibilityHidden(true)
            }
        }
    }

    /// Tap once's line (WO-123): with the pause stop on (WO-115), that a pause ends it too, with the setting's value.
    private var tapOnceLine: String {
        let pause = SilenceStop.choice(settings.handsFreePause)
        guard pause > 0 else { return L("适合长段口述，说完再按一次结束", "For long dictation — press again when done") }
        let seconds = SilenceStop.title(pause)
        return L("适合长段口述，说完再按一次或停顿 \(seconds) 结束", "For long dictation — press again, or pause \(seconds), when done")
    }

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
        case .scratchpad: return L("打开草稿本", "Open the Scratchpad")
        case .settings: return L("打开设置", "Open Settings")
        case nil: return link
        }
    }
}

/// A mode's row in Keys & modes' Modes section (WO-105): its glyph in the hue of its Home tile, its name as Home shows it
/// with a line of what it does (its "?" with the rest), and at its end its keys, its switch and, for a mode with options,
/// a chevron that opens them in a fold under the row, set in to the name. Turning the switch on opens the fold; so does a
/// landing on a row in it (search, a deep link), which names the mode as the row's section. A landing on the mode's own
/// row (Home's tile) lights the row.
private struct ModeRow<Trailing: View, Fold: View>: View {
    let mode: HomeMode
    let line: String
    var help: String?
    var isOn: Binding<Bool>?
    /// The titles of the rows in the fold, so a landing on one opens it; nil for a mode with no fold.
    var foldRows: [String]?
    /// The chord rows' family (WO-123): they stack their keys together; nil for a row on its own (Live preview, Learn my
    /// style).
    var family: RowFamilyMember?
    let trailing: Trailing
    let fold: Fold
    @State private var open: Bool
    @Environment(\.settingsLanding) private var landing

    init(mode: HomeMode, line: String, help: String? = nil, isOn: Binding<Bool>? = nil, foldRows: [String]? = nil,
         family: RowFamilyMember? = nil, @ViewBuilder trailing: () -> Trailing, @ViewBuilder fold: () -> Fold) {
        self.mode = mode
        self.line = line
        self.help = help
        self.isOn = isOn
        self.foldRows = foldRows
        self.family = family
        self.trailing = trailing()
        self.fold = fold()
        _open = State(initialValue: foldRows != nil && ModeRowMetrics.openInSnapshots == mode)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            // The glyph centres on the name and line (`rowText`), also when the keys, switch and chevron stack under the
            // line (WO-110), not on the whole row.
            HStack(alignment: .rowText, spacing: Space.m) {
                Image(systemName: ModeRowMetrics.symbol(mode))
                    .symbolVariant(.none)
                    .font(.icon(IconSize.medium))
                    .foregroundStyle(PageHue.color(mode.page))
                    .frame(width: IconSize.large)
                    .accessibilityHidden(true)
                // The line wraps whole, and the keys, switch and chevron keep their own size (3.16.0: "Fn" stood as
                // "F / n" and the lines were cut in German and French); where the name can't have its room beside them,
                // or the line would get less than `RowFit.lineMin` (WO-110), they go under the line, at the text's
                // leading edge, `Space.s` below (`RowLayout`).
                // WO-123: stacked, the keys stay at the text's edge and the switch and chevron go to the row's trailing
                // edge (`ControlsSpread`), in one column with every other switch in the card; a switch with no fold
                // keeps the chevron's room after it, so it ends where the others do.
                CardRow(title: mode.title, subtitle: line, help: help, wrapsDetail: true) {
                    ControlsSpread(gap: Sheet.controlGap) {
                        HStack(spacing: Sheet.controlGap) { trailing }
                            .fixedSize()
                        HStack(spacing: Sheet.controlGap) {
                            if let isOn { RowSwitch(title: mode.title, isOn: isOn) }
                            if foldRows != nil {
                                chevron
                            } else if isOn != nil {
                                Color.clear
                                    .frame(width: IconSize.medium, height: IconSize.medium)
                                    .accessibilityHidden(true)
                            }
                        }
                        .fixedSize()
                        .layoutValue(key: SpreadEnd.self, value: true)
                    }
                }
                .environment(\.rowFamily, family)
            }
            if open, foldRows != nil {
                CardDivider()
                // Its rows are found under the mode's name (the settings index's "keys/Translate/Switch key"): two
                // folds have a Switch key.
                VStack(alignment: .leading, spacing: 0) { fold }
                    .padding(.leading, ModeRowMetrics.textInset)
                    .environment(\.landingSection, mode.title)
            }
        }
        .onChange(of: isOn?.wrappedValue) { _, on in
            guard on == true, foldRows != nil, !open else { return }
            withAnimation(Motion.reduced ? nil : Motion.quick) { open = true }
        }
        .onAppear { openForLanding() }
        .onChange(of: landing?.serial) { openForLanding() }
        .onDisappear {
            if let family = self.family { family.family.remove(family.id) }
        }
    }

    /// The chevron that opens and closes the fold, turning as a disclosure's does.
    private var chevron: some View {
        Button {
            withAnimation(Motion.reduced ? nil : Motion.quick) { open.toggle() }
        } label: {
            Image(systemName: "chevron.right")
                .font(.icon(IconSize.small, weight: .semibold))
                .foregroundStyle(.secondary)
                .rotationEffect(.degrees(open ? 90 : 0))
                .frame(width: IconSize.medium, height: IconSize.medium)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help(open ? L("收起", "Collapse") : L("展开", "Expand"))
        .accessibilityLabel(L("\(mode.title)的选项", "\(mode.title) options"))
        .accessibilityValue(open ? L("已展开", "Expanded") : L("已收起", "Collapsed"))
    }

    /// A landing on a row in the fold (its section is the mode's name) opens it, before the page scrolls to the row.
    private func openForLanding() {
        guard let row = landing?.anchor.row, landing?.anchor.section == mode.title, foldRows?.contains(row) == true else { return }
        open = true
    }
}

/// What the mode rows share (WO-105).
enum ModeRowMetrics {
    /// Where a mode's name starts: past its glyph and the gap. Its fold's rows, and Ask's Common keys, are set in by it.
    static let textInset: CGFloat = IconSize.large + Space.m

    /// The mode whose fold the snapshots open (`keys-modes-open-<lang>.png`); nil: every fold closed, as at first.
    nonisolated(unsafe) static var openInSnapshots: HomeMode?

    /// The row's glyph: the tile's (Translate's outline bubble, as Home draws it).
    static func symbol(_ mode: HomeMode) -> String {
        mode == .translate ? "character.bubble" : mode.symbol
    }
}

/// What a mode does, said in full at the end of its fold (WO-105: it was the section's "?"): the detail size, secondary,
/// wrapping, on the rows' vertical rhythm.
private struct ModeHelp: View {
    let text: String

    var body: some View {
        Text(text)
            .textStyle(.detail)
            .foregroundStyle(Sheet.secondary)
            .fixedSize(horizontal: false, vertical: true)
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.vertical, RowMetrics.sheetVerticalPadding)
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
