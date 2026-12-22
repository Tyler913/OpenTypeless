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
    @StateObject private var recorder = HotkeyRecorder()
    /// Records the actions' shortcuts; `recordingAction` says whose.
    @StateObject private var actionRecorder = HotkeyRecorder()
    @State private var recordingAction: ShortcutAction?
    /// Whether the dictation key is held down now, so its chip can show it: live proof the key works.
    @StateObject private var held = HeldKeyWatcher()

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
        // Round 11: a quiet sheet in two columns. Left, the shortcuts: a row for each, its keys as a chip at the end and
        // Record / Reset / Clear as quiet text before it; the edit-by-voice key under them. Right, how the key works and
        // the options. Then the other modes (WO-100): Translation and Live preview, each under the column that ends
        // higher. One column below `Sheet.twoColumnsFrom`, left first. No hero: the dictation key is the first row.
        PageScaffold(page: .keys, wide: true) {
            SheetColumns {
                dictationSection
                if let message = recorder.message { warning(message) }
                // Ask's refusals under the section its row is in (WO-98), the other actions' under theirs.
                if recordingAction == .ask, let message = actionRecorder.message { warning(message) }
                actionsSection
                if recordingAction != .ask, let message = actionRecorder.message { warning(message) }
                CommandModeSection(settings: settings)
                if shadowsCommonShortcut {
                    warning(L("这个组合会在所有应用里覆盖同名的系统快捷键。", "This combination overrides the same shortcut in every app."))
                }
            } right: {
                usageSection
                sendSection
                LinksSection(settings: settings)
            } last: {
                TranslationSection(settings: settings)
                LivePreviewSection(settings: settings)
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
            // Ask is a mode beside dictation (WO-98), not one of the More shortcuts: its key and what it does, after the
            // dictation key's own rows.
            CardDivider()
            actionRow(.ask)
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
                settings.hotkey = choices[index]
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
                settings.hotkey = presets[index]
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
            if !recorded.isModifierOnly,
               let taken = settings.shortcutMap.action(keyCode: recorded.chord.keyCode, modifiers: recorded.chord.modifiers) {
                recorder.message = ShortcutConflict.action(taken).message
            } else {
                settings.hotkey = recorded
            }
        }
        recorder.start()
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
    private static let moreActions = ShortcutAction.allCases.filter { $0 != .ask }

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
        actionRecorder.allowsModifierOnly = false
        actionRecorder.onRecorded = { recorded in
            if let conflict = settings.shortcutMap.conflict(recorded.chord, for: action, dictation: settings.hotkey.chord,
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
            CardRow(title: L("轻点一下：免手持", "Tap once: hands-free"),
                    subtitle: L("适合长段口述，说完再按一次结束", "For long dictation — press again when done")) {
                KeyCaps(caps: caps).accessibilityHidden(true)
            }
            CardDivider()
            CardRow(title: L("Esc 取消", "Esc to cancel"),
                    subtitle: L("录音或处理过程中随时取消", "Cancel any time while recording or processing")) {
                KeyCaps(caps: ["esc"]).accessibilityHidden(true)
            }
        }
    }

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
        CardRow(icon: icon, title: title, subtitle: subtitle, help: help) {
            HStack(spacing: Sheet.controlGap) {
                ForEach(actions) { action in
                    Button(action.title, action: action.perform)
                        .buttonStyle(SheetLinkButtonStyle())
                        .accessibilityLabel(action.label ?? action.title)
                        .opacity(hovering || revealed ? 1 : 0)
                }
                chip
            }
            .animation(Motion.reduced ? nil : Motion.quick, value: hovering)
        }
        .onHover { hovering = $0 }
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
    /// pictures that show it (`bottom-*`, `links-*`; `SnapshotFolds`, WO-104).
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
            return L("把上一条翻译成\(target.displayName)", "Translate the last dictation into \(target.displayName)")
        case .scratchpad: return L("打开草稿本", "Open the Scratchpad")
        case .settings: return L("打开设置", "Open Settings")
        case nil: return link
        }
    }
}

/// Command mode: on or off, and the key that, pressed while the dictation shortcut is held, makes the recording an
/// instruction for the text selected in the app in front (see `SelectionCommand`).
private struct CommandModeSection: View {
    @ObservedObject var settings: AppSettings

    var body: some View {
        let chord = settings.commandChord
        CardSection(title: L("用语音编辑选中的文字", "Edit selected text by voice"),
                    help: L("选中任意应用里的文字，按住听写快捷键时再按一下 \(chord.label)，说出怎么改（“正式一点”“翻译成英文”“修正语法”），松开后选中的文字就会被替换，可以用撤销恢复。问关于它的问题（“这是什么意思”），答案会显示并复制。没有选中文字时什么都不会改；密码框和终端不会被读取。",
                            "Select text in any app, hold the dictation shortcut and press \(chord.label) too, and say how to change it (“more formal”, “translate to English”, “fix the grammar”): when you let go, the selection is replaced, and Undo brings it back. Ask about it (“what does this mean”) and the answer is shown and copied. Nothing changes when no text is selected; password fields and terminals are never read.")
                        + "\n\n" + L("想问任何问题（选没选中文字都行），用「提问」，它有自己的按键。",
                                      "To ask about anything, selected or not, use Ask (its own key).")) {
            CardRow(icon: "wand.and.stars", title: L("编辑模式", "Command mode"), isOn: $settings.commandModeEnabled)
            if settings.commandModeEnabled {
                CardDivider()
                CardRow(icon: "shift", title: L("切换键", "Switch key"),
                        subtitle: settings.commandChordClashes ? L("和翻译模式的切换键相同，请换一个", "Translation mode uses this key too — pick another") : nil,
                        help: L("按住听写快捷键时按下它（左右两边都可以）", "Pressed while you hold the dictation shortcut (either side)")) {
                    HStack(spacing: Sheet.controlGap) {
                        // What the key makes, in keys: the dictation key and this one ("Fn + ⌃").
                        Chord(keys: settings.hotkey.keyCaps + [chord.keyCap])
                        SheetPopUp(title: L("切换键", "Switch key"), selection: $settings.commandChord, value: chord.label) {
                            ForEach(TranslationChord.allCases, id: \.self) { Text($0.label).tag($0) }
                        }
                    }
                }
            }
        }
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
