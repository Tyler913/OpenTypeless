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
    /// Whether the dictation key is held down now, so the hero's key can show it (round 9 §4.5).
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

    /// How the shortcut works, and what it can be.
    private var hotkeyHelp: String {
        [L("按住快捷键说话，松开后自动整理并插入到光标处", "Hold the shortcut while you speak; release to clean up and insert"),
         L("轻点一下：免手持", "Tap once: hands-free") + "\n" + L("适合长段口述，说完再按一次结束", "For long dictation — press again when done"),
         L("Esc 取消", "Esc to cancel") + "\n" + L("录音或处理过程中随时取消", "Cancel any time while recording or processing"),
         L("可以是单个修饰键（如 Fn、右 ⌘），也可以是组合键（如 ⌥ Space、F5）", "A single modifier (Fn, right ⌘…) or a combination (⌥ Space, F5…)")]
            .joined(separator: "\n\n")
    }

    var body: some View {
        let hotkey = settings.hotkey
        PageScaffold(page: .shortcut, masthead: PageHue.subtitle(.shortcut)) {
            // The page's hero (round 9 §4.5): the dictation key as a row of large keys, the chosen one in ink with a check
            // (and down while it's held), a recorded shortcut as a key of its own after them; Record shortcut under them,
            // and how the key works in one line.
            CardSection(title: L("听写快捷键", "Dictation shortcut"), help: hotkeyHelp) {
                VStack(spacing: Space.l) {
                    HStack(spacing: Space.m) {
                        ForEach(Hotkey.presets.indices, id: \.self) { index in
                            keyButton(Hotkey.presets[index], selected: hotkey == Hotkey.presets[index])
                        }
                        if !Hotkey.presets.contains(hotkey) {
                            keyButton(hotkey, selected: true)
                        }
                    }
                    .accessibilityElement(children: .contain)
                    .accessibilityLabel(L("听写快捷键", "Dictation shortcut"))
                    if recorder.isRecording {
                        HStack(spacing: Space.m) {
                            RecordingPlaceholder()
                            Text(L("请按下新的快捷键…", "Press the new shortcut…")).textStyle(.body)
                            Button(L("取消", "Cancel")) { recorder.stop() }.rowButton()
                        }
                    } else {
                        Button(L("录制快捷键", "Record shortcut")) {
                            actionRecorder.stop()
                            recorder.onRecorded = { recorded in
                                // An action's keys would start a dictation instead, and the action would never fire.
                                if !recorded.isModifierOnly,
                                   let taken = settings.shortcutMap.action(keyCode: recorded.chord.keyCode,
                                                                           modifiers: recorded.chord.modifiers) {
                                    recorder.message = ShortcutConflict.action(taken).message
                                } else {
                                    settings.hotkey = recorded
                                }
                            }
                            recorder.start()
                        }
                        .rowButton()
                    }
                    if let message = recorder.message {
                        Text(message)
                            .textStyle(.caption)
                            .foregroundStyle(.orange)
                            .multilineTextAlignment(.center)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    Text(L("按住说话", "Hold to talk") + " · " + L("轻点一下进入免手持 · Esc 取消", "Tap once for hands-free · Esc to cancel"))
                        .textStyle(.caption)
                        .foregroundStyle(.secondary)
                        .multilineTextAlignment(.center)
                        .fixedSize(horizontal: false, vertical: true)
                }
                .frame(maxWidth: .infinity)
                .padding(FeatureCardMetrics.padding)
                if hotkey == .fn {
                    // A hint about the Fn key, on the card that picks it (round-9 judge: a grey banner at the page's
                    // foot, far from the key, on a page of white cards). Windows puts its AltGr note under this card.
                    CardDivider()
                    CardRow(icon: "globe", title: L("轻点 Fn 可能会弹出表情面板", "Tapping Fn may open the emoji picker"),
                            help: L("建议把「系统设置 → 键盘 → 按下 🌐 键时」设为「不执行任何操作」，避免轻点 Fn 时弹出表情面板。",
                                    "Set System Settings → Keyboard → “Press 🌐 key to” → “Do Nothing”, so tapping Fn doesn’t open the emoji picker.")) {
                        Button(L("打开键盘设置", "Keyboard Settings")) { Permissions.openKeyboardSettings() }.rowButton()
                    }
                }
            }

            CommandModeSection(settings: settings)

            CardSection(title: L("说完即发送", "Finish and send"), footer: sendKeyWarning) {
                CardRow(icon: "paperplane", title: L("发送键", "Send key"),
                        help: L("录音时按下它会结束听写，文字插入后再在同一个应用里按一次这个键把它发出去。免手持时可以一步说完并发送。",
                                "Press it while recording to end the dictation; once the text is in, the same key is pressed in that app to send it. Hands-free, that ends and sends in one go.")
                            + "\n\n" + L("只在文字粘贴进录音时所在的应用后才按；文字只复制到剪贴板、按了 Esc 或锁屏时不会发送。",
                                          "Only pressed once the text is pasted into the app you were dictating in: not when it only goes to the clipboard, after Esc, or once the screen locks.")) {
                    // The four choices side by side (round 9 §4.5), the keys as they're drawn on the key caps; the full
                    // name in the tooltip and for VoiceOver. Windows: Off · Enter · Shift + Enter · Ctrl + Enter.
                    Picker(L("发送键", "Send key"), selection: $settings.sendKey) {
                        ForEach(SendKey.allCases, id: \.self) { key in
                            Text(Self.sendKeyFace(key))
                                .accessibilityLabel(key.title)
                                .tag(key)
                        }
                    }
                    .pickerStyle(.segmented)
                    .labelsHidden()
                    .frame(width: PickerWidth.long)
                    .help(settings.sendKey.title)
                }
            }

            CardSection(title: L("更多快捷键", "More shortcuts"),
                        help: L("在两次听写之间按下时生效。可以是 ⌃ ⌥ ⇧ ⌘ 组合键（如 ⌃⌘V），也可以是 F1–F20。",
                                "They work between dictations. Use a combination with ⌃ ⌥ ⇧ ⌘ (⌃⌘V…) or F1–F20.")) {
                ForEach(Array(ShortcutAction.allCases.enumerated()), id: \.element) { index, action in
                    if index > 0 { CardDivider() }
                    actionRow(action)
                }
            }
            if let message = actionRecorder.message {
                Banner(symbol: "exclamationmark.triangle.fill", color: .orange, text: message) { EmptyView() }
            }

            LinksSection(settings: settings)

            if hotkey.shadowsCommonShortcut
                || ShortcutAction.allCases.contains(where: { settings.shortcut(for: $0)?.shadowsCommonShortcut == true }) {
                Banner(symbol: "exclamationmark.triangle.fill", color: .orange,
                       text: L("这个组合会在所有应用里覆盖同名的系统快捷键。", "This combination overrides the same shortcut in every app.")) {
                    EmptyView()
                }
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

    /// One of the hero's keys: a click makes it the dictation shortcut. VoiceOver reads its full name, "selected" on the
    /// chosen one.
    private func keyButton(_ key: Hotkey, selected: Bool) -> some View {
        let face = Self.face(of: key)
        return Button {
            guard key != settings.hotkey else { return }
            recorder.stop()
            settings.hotkey = key
        } label: {
            HeroKey(text: face.text, detail: face.detail, selected: selected, held: selected && held.isHeld)
        }
        .buttonStyle(.plain)
        .help(key.displayName)
        .accessibilityLabel(key.displayName)
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    /// A key's face on the hero: a modifier's symbol over which side it is ("⌘" over "Right"), so no language has to
    /// put "Right" and the key's name in its own order; Fn alone; a recorded combination as it's written ("⌥ Space").
    private static func face(of key: Hotkey) -> (text: String, detail: String?) {
        guard key.isModifierOnly else { return (key.displayName, nil) }
        let right = L("右", "Right")
        let left = L("左", "Left")
        switch key.keyCode {
        case 54: return ("⌘", right)
        case 55: return ("⌘", left)
        case 61: return ("⌥", right)
        case 58: return ("⌥", left)
        case 62: return ("⌃", right)
        case 59: return ("⌃", left)
        case 60: return ("⇧", right)
        case 56: return ("⇧", left)
        default: return (key.displayName, nil)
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

    /// The symbol an action's row leads with (Windows: the same meaning in `ShortcutPage.ActionGlyph`).
    private static func symbol(for action: ShortcutAction) -> String {
        switch action {
        case .pasteLastDictation: return "doc.on.clipboard"
        case .openScratchpad: return "note.text"
        case .undoLastInsertion: return "arrow.uturn.backward"
        }
    }

    /// An action and its shortcut as a chip (round 9 §4.5, as Raycast's recorder): the keys, or a dim "Not set"; a click
    /// records a new one ("Press the new shortcut…" on an amber edge, Esc or a second click to stop), and a ✕ clears it.
    private func actionRow(_ action: ShortcutAction) -> some View {
        let recording = actionRecorder.isRecording && recordingAction == action
        let shortcut = settings.shortcut(for: action)
        return CardRow(icon: Self.symbol(for: action), title: action.title, help: action.subtitle) {
            HStack(spacing: Space.s) {
                if let shortcut, !recording {
                    Button { settings.setShortcut(nil, for: action) } label: { Image(systemName: "xmark.circle.fill") }
                        .buttonStyle(.plain)
                        .foregroundStyle(.secondary)
                        .help(L("清除快捷键", "Clear shortcut"))
                        .accessibilityLabel(L("清除快捷键", "Clear shortcut"))
                }
                ShortcutChip(caps: shortcut?.keyCaps, recording: recording) {
                    if recording { actionRecorder.stop() } else { record(action) }
                }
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
}

/// opentypeless:// links (see `AppLink`): whether they may open the microphone, and, folded away under one row, each
/// one with what it does, to copy into Shortcuts, a launcher, a script or a Stream Deck. The fold is a row like the
/// Models page's groups (WO-32): its icon and title, the links' count and a chevron at its end that opens and closes it;
/// Windows folds the same rows the same way (`FoldGroup`).
struct LinksSection: View {
    @ObservedObject var settings: AppSettings
    @State private var copied: String?
    /// The links' list, closed until opened (open in the UI snapshots, so CI sees it).
    @State private var linksOpen = UISnapshots.active
    @Environment(\.inSettingsForm) private var inForm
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
                // Set in under the fold's title, a hairline between them; in a grouped form (which lays this out as one
                // row of its own, with no separators or padding between the views in it) the rows draw a card's.
                VStack(alignment: .leading, spacing: 0) {
                    ForEach(Array(AppLink.examples.enumerated()), id: \.element) { index, link in
                        if index > 0 { CardDivider(inset: 0) }
                        row(link)
                    }
                }
                .environment(\.inSettingsForm, false)
                .padding(.leading, inForm ? Space.l : RowMetrics.textInset)
                .padding(.trailing, inForm ? 0 : RowMetrics.inset)
            }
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
                    .fixedSize(horizontal: false, vertical: true)
                Text(link)
                    .textStyle(.caption)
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
        // CardRow's own padding and height outside a form.
        .padding(.vertical, RowMetrics.verticalPadding)
        .frame(minHeight: RowMetrics.minHeightWithSubtitle)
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
                            "Select text in any app, hold the dictation shortcut and press \(chord.label) too, and say how to change it (“more formal”, “translate to English”, “fix the grammar”): when you let go, the selection is replaced, and Undo brings it back. Ask about it (“what does this mean”) and the answer is shown and copied. Nothing changes when no text is selected; password fields and terminals are never read.")) {
            CardRow(icon: "wand.and.stars", title: L("编辑模式", "Command mode"), isOn: $settings.commandModeEnabled)
            if settings.commandModeEnabled {
                CardDivider()
                CardRow(icon: "shift", title: L("切换键", "Switch key"),
                        subtitle: settings.commandChordClashes ? L("和翻译模式的切换键相同，请换一个", "Translation mode uses this key too — pick another") : nil,
                        help: L("按住听写快捷键时按下它（左右两边都可以）", "Pressed while you hold the dictation shortcut (either side)")) {
                    HStack(spacing: Space.m) {
                        // What the key makes, in keys: the dictation key and this one ("Fn + ⌃").
                        Chord(keys: settings.hotkey.keyCaps + [chord.keyCap])
                        Picker(L("切换键", "Switch key"), selection: $settings.commandChord) {
                            ForEach(TranslationChord.allCases, id: \.self) { Text($0.label).tag($0) }
                        }
                        .labelsHidden()
                        .frame(maxWidth: .infinity, alignment: .trailing)
                        .frame(width: PickerWidth.short)
                    }
                }
            }
        }
    }
}

private struct RecordingPlaceholder: View {
    @State private var pulse = false

    var body: some View {
        RoundedRectangle(cornerRadius: 10, style: .continuous)
            .strokeBorder(Brand.ink, style: StrokeStyle(lineWidth: 2, dash: [6, 4]))
            .frame(width: 96, height: 38)
            .overlay(Circle().fill(.red).frame(width: 10, height: 10).opacity(pulse ? 1 : 0.3))
            .onAppear { withAnimation(.easeInOut(duration: 0.7).repeatForever()) { pulse = true } }
    }
}

/// A shortcut as a chip at a row's end (round 9 §4.5): its keys on the neutral tile, or a dim "Not set" in a dashed
/// outline; while recording, "Press the new shortcut…" on an amber edge. One width with the page's short pickers.
private struct ShortcutChip: View {
    let caps: [String]?
    let recording: Bool
    let action: () -> Void

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.control, style: .continuous)
        let unset = caps == nil && !recording
        Button(action: action) {
            Group {
                if recording {
                    Text(L("请按下新的快捷键…", "Press the new shortcut…")).textStyle(.caption).lineLimit(1)
                } else if let caps {
                    KeyCaps(caps: caps)
                } else {
                    Text(L("未设置", "Not set")).textStyle(.body).foregroundStyle(.secondary)
                }
            }
            .padding(.horizontal, Space.s)
            .frame(minWidth: PickerWidth.short, minHeight: Space.xxl - Space.xs)
            .background(shape.fill(unset ? Color.clear : Brand.tile))
            .overlay(
                shape.strokeBorder(recording ? Brand.voice : Color.primary.opacity(unset ? 0.18 : 0.08),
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

/// The two widths a picker at a row's end takes (round 9 §4.0).
private enum PickerWidth {
    static let short: CGFloat = 160
    static let long: CGFloat = 280
}

/// One of the hero's large keys (round 9 §4.5; round-9 judge: a ring alone read as a focus ring, and the four keys
/// looked alike). At rest, a plain `KeyCapLarge`. The chosen key is filled in ink with its labels in `onInk`, sitting on
/// its lip, with a ✓ badge on its top-right corner. While it's held, it drops onto its lip with the voice's amber over
/// its face (`voiceFill` at 25 %, a 1 pt `voice` edge), the badge kept. Windows: `ShortcutPage.HeroKey`.
private struct HeroKey: View {
    let text: String
    let detail: String?
    let selected: Bool
    let held: Bool

    /// The ✓ badge's side.
    private static let badgeSide: CGFloat = 16

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.keycapLarge, style: .continuous)
        KeyCapLarge(text: text, detail: detail, state: held ? .pressed : .idle)
            .overlay {
                if selected && !held {
                    VStack(spacing: 2) {
                        Text(text).textStyle(.title3).lineLimit(1).minimumScaleFactor(0.7)
                        if let detail {
                            Text(detail).textStyle(.caption).lineLimit(1).opacity(0.75)
                        }
                    }
                    .foregroundStyle(Brand.onInk)
                    .padding(.horizontal, Space.s)
                    .frame(width: KeyCapLargeMetrics.width, height: KeyCapLargeMetrics.height)
                    .background(shape.fill(Brand.ink))
                    .accessibilityHidden(true)
                } else if held {
                    shape.fill(Brand.voiceFill.opacity(0.25))
                        .overlay(shape.strokeBorder(Brand.voice, lineWidth: 1))
                        .offset(y: 2)
                        .allowsHitTesting(false)
                        .accessibilityHidden(true)
                }
            }
            .overlay(alignment: .topTrailing) {
                if selected {
                    Image(systemName: "checkmark")
                        .font(.icon(IconSize.small, weight: .bold))
                        .imageScale(.small)
                        .foregroundStyle(Brand.ink)
                        .frame(width: Self.badgeSide, height: Self.badgeSide)
                        .background(Circle().fill(Brand.onInk))
                        .overlay(Circle().strokeBorder(Brand.ink, lineWidth: 1.5))
                        .offset(x: Self.badgeSide / 3, y: -Self.badgeSide / 3 + (held ? 2 : 0))
                        .accessibilityHidden(true)
                }
            }
            .animation(Motion.reduced ? nil : Motion.quick, value: held)
            .animation(Motion.reduced ? nil : Motion.quick, value: selected)
    }
}

/// Whether the dictation shortcut's own key is held down now, read 20 times a second from the keyboard's state while the
/// page is up (`Hotkey.isHeld`): the hero's key goes down with it, live proof the key works. A modifier on its own
/// only; a combination's key isn't followed. Never in the snapshots.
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
