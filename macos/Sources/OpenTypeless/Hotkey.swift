import AppKit
import os
import CoreGraphics
import TypelessCore

/// The dictation trigger: either a single modifier key held on its own (Fn, right ⌘ …) or a
/// key combination (⌥Space, ⌃⇧D, F5 …).
struct Hotkey: Codable, Equatable {
    var keyCode: Int64
    /// Required modifiers for a combination (subset of `Hotkey.comboModifiers`, raw `CGEventFlags`).
    var modifiers: UInt64 = 0
    var isModifierOnly: Bool
    /// Key name captured when recording a combination ("Space", "D", "F5").
    var keyLabel: String = ""

    static let fn = Hotkey(keyCode: 63, isModifierOnly: true)
    static let rightCommand = Hotkey(keyCode: 54, isModifierOnly: true)
    static let rightOption = Hotkey(keyCode: 61, isModifierOnly: true)
    static let rightControl = Hotkey(keyCode: 62, isModifierOnly: true)
    static let presets: [Hotkey] = [.fn, .rightCommand, .rightOption, .rightControl]

    static let comboModifiers: CGEventFlags = [.maskCommand, .maskAlternate, .maskControl, .maskShift]

    /// keyCode → the flag it toggles, for keys usable on their own.
    static let modifierKeys = MacModifiers.keys.mapValues(CGEventFlags.init(rawValue:))

    static let functionKeys: [Int64: String] = [
        122: "F1", 120: "F2", 99: "F3", 118: "F4", 96: "F5", 97: "F6", 98: "F7", 100: "F8",
        101: "F9", 109: "F10", 103: "F11", 111: "F12", 105: "F13", 107: "F14", 113: "F15",
        106: "F16", 64: "F17", 79: "F18", 80: "F19", 90: "F20",
    ]

    static let namedKeys: [Int64: String] = [
        49: "Space", 36: "↩", 48: "⇥", 51: "⌫", 117: "⌦", 123: "←", 124: "→", 125: "↓", 126: "↑",
        115: "↖", 119: "↘", 116: "⇞", 121: "⇟",
    ]

    var modifierFlag: CGEventFlags { Hotkey.modifierKeys[keyCode] ?? [] }

    /// As shortcuts are compared (see `ShortcutMap`).
    var chord: KeyChord {
        KeyChord(keyCode: keyCode, modifiers: CGEventFlags(rawValue: modifiers).intersection(Hotkey.comboModifiers).rawValue,
                 isModifierOnly: isModifierOnly)
    }

    /// The modifiers a digit is pressed with in a hands-free recording, to pick a mode (WO-207); nil when this key itself
    /// is held again (see `ModeDigits.handsFreeModifiers`).
    var digitModifiers: UInt64? {
        ModeDigits.handsFreeModifiers(chord.modifiers, isModifierOnly: isModifierOnly, shift: CGEventFlags.maskShift.rawValue)
    }

    /// The keys that pick the mode `digit` stands for while this key's dictation runs (WO-207), as key caps: "Right ⌥ 2",
    /// or a combination's modifiers, which work held and hands-free, "⌥ 2".
    func digitCaps(_ digit: Int) -> [String] {
        (digitModifiers == nil ? keyCaps : Array(keyCaps.dropLast())) + ["\(digit)"]
    }

    /// Whether a modifier-only hotkey's own key is down in `flags` (see `MacModifiers.isHeld`).
    func isHeld(in flags: CGEventFlags) -> Bool { MacModifiers.isHeld(keyCode, in: flags.rawValue) }

    /// Pieces shown as separate key caps, e.g. ["⌥", "Space"] or ["Fn"].
    var keyCaps: [String] {
        if isModifierOnly { return [Hotkey.modifierName(keyCode)] }
        let flags = CGEventFlags(rawValue: modifiers)
        var caps: [String] = []
        if flags.contains(.maskControl) { caps.append("⌃") }
        if flags.contains(.maskAlternate) { caps.append("⌥") }
        if flags.contains(.maskShift) { caps.append("⇧") }
        if flags.contains(.maskCommand) { caps.append("⌘") }
        caps.append(MouseButton.isMouse(keyCode) ? Hotkey.mouseName(keyCode) : keyLabel)
        return caps
    }

    var displayName: String { keyCaps.joined(separator: isModifierOnly ? "" : " ") }

    /// ⌘+letter combos shadow everyday shortcuts (copy, paste…) system-wide.
    var shadowsCommonShortcut: Bool {
        !isModifierOnly && CGEventFlags(rawValue: modifiers).intersection(Hotkey.comboModifiers) == .maskCommand
    }

    static func modifierName(_ keyCode: Int64) -> String {
        let left = L("左", "Left ")
        let right = L("右", "Right ")
        switch keyCode {
        case 63: return "Fn"
        case 54: return right + "⌘"
        case 55: return left + "⌘"
        case 61: return right + "⌥"
        case 58: return left + "⌥"
        case 62: return right + "⌃"
        case 59: return left + "⌃"
        case 60: return right + "⇧"
        case 56: return left + "⇧"
        default: return "?"
        }
    }

    /// A mouse button as a shortcut (4.12, see `MouseButton`), with the modifiers held with it.
    static func mouse(_ code: Int64, modifiers: UInt64 = 0) -> Hotkey {
        Hotkey(keyCode: code, modifiers: modifiers, isModifierOnly: false)
    }

    /// A mouse button's name, in the app's language whatever it was when the button was recorded.
    static func mouseName(_ code: Int64) -> String {
        if let number = MouseButton.number(of: code) {
            return number == 3 ? L("鼠标中键", "Middle button") : L("鼠标 \(number)", "Mouse \(number)")
        }
        switch MouseButton.logitechControl(of: code) {
        case MouseButton.gestureControl?: return L("拇指键", "Thumb button")
        case MouseButton.wheelModeControl?: return L("滚轮模式键", "Wheel mode button")
        case let control?: return L("罗技按键 \(Int(control))", "Logitech button \(Int(control))")
        case nil: return "?"
        }
    }

    static func label(forKeyCode keyCode: Int64, characters: String?) -> String {
        if let name = functionKeys[keyCode] ?? namedKeys[keyCode] { return name }
        let chars = (characters ?? "").trimmingCharacters(in: .whitespacesAndNewlines).uppercased()
        return chars.isEmpty ? "#\(keyCode)" : chars
    }
}

extension ShortcutAction {
    var title: String {
        switch self {
        case .dictate: return L("鼠标按键", "Mouse button")
        case .pasteLastDictation: return L("粘贴上一次听写", "Paste last dictation")
        case .openScratchpad: return L("打开草稿本", "Open Scratchpad")
        case .undoLastInsertion: return L("撤销上一次插入", "Undo last insertion")
        case .ask: return L("提问", "Ask")
        // The slot's own name; Modes shows the mode's (WO-124).
        case .customMode1, .customMode2, .customMode3, .customMode4, .customMode5, .customMode6:
            return L("自定义模式 \(customSlot ?? 0)", "Custom mode \(customSlot ?? 0)")
        }
    }

    var subtitle: String {
        switch self {
        case .dictate:
            return L("在这里录制鼠标的侧键、中键或拇指键：和听写快捷键一样，按住说话，点一下免手持，再点一下结束。键盘快捷键照常可用。这个键原来的功能（比如后退）会停用。也可以录制鼠标软件让按键发出的组合键，比如 F13。",
                     "Record a side, middle or thumb button of your mouse. It works as the dictation shortcut does: hold it to talk, or click once to go hands-free and again to finish. The keyboard shortcut keeps working. What the button did before (going back, say) stops. A key your mouse's software makes the button press, such as F13, can be recorded too.")
        case .pasteLastDictation:
            return L("把最近一次听写的文字再插入到光标处；如果它转写失败了，会先重新转写",
                     "Inserts your latest dictation at the cursor again; if it failed, it's transcribed again first")
        case .openScratchpad:
            return L("打开一页新笔记，可以直接对着它听写；没有地方输入时的听写也存在这里",
                     "Opens a fresh note to dictate into; dictations with nowhere to go are kept here too")
        case .undoLastInsertion:
            return L("用这个 App 自己的撤销，删掉刚插入的那段文字；五分钟内、在同一个 App 里、文字没被改过时才会撤销",
                     "Takes back the text that just went in, with the app's own Undo: within five minutes, in the same app, while it's unchanged")
        case .ask:
            return L("答案可以插入、复制或存进草稿本，不会自动插入。选中文字时，问的是这段文字。",
                     "Insert the answer, copy it or keep it in the Scratchpad; nothing goes in on its own. With text selected, the question is about that text.")
        case .customMode1, .customMode2, .customMode3, .customMode4, .customMode5, .customMode6:
            return L("按住说话，松开后按这个模式的指令改写，插入到光标处",
                     "Hold it and speak; on release it's rewritten as the mode's instruction asks and goes in at the cursor")
        }
    }

    var symbol: String {
        switch self {
        case .dictate: return "computermouse"
        case .pasteLastDictation: return "doc.on.clipboard"
        case .openScratchpad: return "square.and.pencil"
        case .undoLastInsertion: return "arrow.uturn.backward"
        case .ask: return "questionmark.bubble"
        case .customMode1, .customMode2, .customMode3, .customMode4, .customMode5, .customMode6: return "square.and.pencil"
        }
    }
}

extension TranslationChord {
    /// Its key cap, as the shortcut page shows it next to the hotkey's.
    var keyCap: String {
        switch self {
        case .shift: return "⇧"
        case .control: return "⌃"
        case .alt: return "⌥"
        }
    }

    /// As Settings names it.
    var label: String {
        switch self {
        case .shift: return "⇧ Shift"
        case .control: return "⌃ Control"
        case .alt: return "⌥ Option"
        }
    }
}

extension SendKey {
    /// Return and the keypad's Enter, with ⇧ and ⌘ as `CGEventFlags`.
    static let codes = HotkeyReader.sendKeyCodes

    /// Its keys, as a shortcut is shown and waited on (see `HotkeyMonitor.waitForRelease`); nil when off.
    var hotkey: Hotkey? {
        modifiers(Self.codes).map { Hotkey(keyCode: 36, modifiers: $0, isModifierOnly: false, keyLabel: "Return") }
    }

    /// The modifiers it's pressed with in the focused app.
    var flags: CGEventFlags {
        CGEventFlags(rawValue: modifiers(Self.codes) ?? 0)
    }

    var title: String {
        hotkey?.displayName ?? L("关闭", "Off")
    }
}

extension ShortcutConflict {
    var message: String {
        switch self {
        case .modifierOnly:
            return L("单独的修饰键不能用作这个快捷键，请再加一个键。", "A modifier on its own can't be used here — add a key to it.")
        case .escape:
            return L("Esc 用来取消听写，请换一个键。", "Esc cancels a dictation — pick another key.")
        case .dictation:
            return L("这是听写快捷键，请换一个。", "That's the dictation shortcut — pick another.")
        case let .action(other):
            return L("已被「\(other.title)」使用，请换一个。", "Already used by “\(other.title)” — pick another.")
        }
    }
}

/// Listens globally for the configured hotkey via a CGEventTap.
///
/// Uses a default (active) tap because that only needs Accessibility permission, which the app needs
/// anyway for pasting; a listen-only tap would also require Input Monitoring. Everything is passed
/// through untouched except the keystrokes of a key-combination hotkey, which are swallowed so that
/// e.g. ⌥Space doesn't also type a character into the focused app, Esc while a dictation is under way, the keys of an
/// action's shortcut or of a mode chord, the send key while recording, and the digits that pick another mode while a
/// dictation runs (WO-207, `ModeDigits.takes`). A mouse button that is a shortcut (4.12, `MouseButton`) is heard through a
/// tap of its own, on only while there is one, or from `LogitechMouse`, and is kept from the focused app too.
///
/// Every key on the Mac waits for an active tap's answer, so the taps are heard on a thread of their own (`HotkeyTaps`),
/// which decides from what's published to the core's `HotkeyDesk` and never waits for the main thread. This is the main
/// thread's side: what it sets here is published at once, and its callbacks run on the main thread, in the order things
/// happened, as soon as it gets to them.
///
/// The press, release and other-key callbacks get the key event's own time (`ProcessInfo.systemUptime` clock),
/// see `HotkeyPress`. Main thread only.
final class HotkeyMonitor {
    static let shared = HotkeyMonitor()

    var onPress: ((TimeInterval) -> Void)?
    var onRelease: ((TimeInterval) -> Void)?
    /// Another key went down while the hotkey was held, by its key code: with a modifier-only hotkey any key (e.g.
    /// Fn+F1 for brightness), with a key combination only a mode chord (see `modeChordKeys`). A modifier only counts as
    /// a mode chord.
    var onOtherKey: ((Int64, TimeInterval) -> Void)?
    var onEscape: (() -> Void)?
    /// An action's shortcut went down (see `shortcuts`); not Ask's, which is held like the hotkey (see `onAskPress`).
    var onAction: ((ShortcutAction) -> Void)?
    /// The Ask shortcut went down, and was let go of (see `ShortcutAction.ask`), by the key event's own time.
    var onAskPress: ((TimeInterval) -> Void)?
    var onAskRelease: ((TimeInterval) -> Void)?
    /// Another key went down while Ask's key, a modifier on its own (right ⌘…, WO-105), was held with its flag: a key
    /// combination with it (right ⌘ + Tab), by the key event's own time (see `DictationSession.askOtherKey`).
    var onAskOtherKey: ((TimeInterval) -> Void)?
    /// A custom mode's key went down, and was let go of, by its slot (1 to 6) and the key event's own time; another key
    /// went down while it, a modifier on its own, was held with its flag (WO-124: held as Ask's is).
    var onModePress: ((Int, TimeInterval) -> Void)?
    var onModeRelease: ((Int, TimeInterval) -> Void)?
    var onModeOtherKey: ((Int, TimeInterval) -> Void)?
    /// A digit that picks a mode went down while a dictation runs (WO-207): 0 to 6, by the key event's own time.
    var onModeDigit: ((Int, TimeInterval) -> Void)?
    /// The send key went down while recording (see `recordingSendKey`).
    var onSendKey: (() -> Void)?

    /// Set while a dictation is recording or processing, a question's card is up or a redo's capsule shows
    /// (`SessionController.keepsEscape`): Esc then stops that and is kept from the focused app, where it would also
    /// interrupt a command-line AI tool or close a dialog.
    var swallowsEscape = false {
        didSet { desk.update { $0.swallowsEscape = swallowsEscape } }
    }

    /// The "Finish and send" key while a dictation is recording, off otherwise (see `SendKey`): it then ends the
    /// recording, and is kept from the focused app, which would send what's there before the text is in.
    var recordingSendKey: SendKey = .off {
        didSet { desk.update { $0.recordingSendKey = recordingSendKey } }
    }

    /// That key as it's set, whatever is going on: it counts from the press that starts a dictation, which the main
    /// thread may take a moment to read.
    var sendKey: SendKey = .off {
        didSet { desk.update { $0.sendKey = sendKey } }
    }

    /// The shortcuts of actions besides dictating. Their keys are always kept from the focused app, whatever the
    /// session makes of them.
    var shortcuts = ShortcutMap() {
        didSet {
            desk.update { $0.shortcuts = shortcuts }
            updateButtonListening()
        }
    }

    /// While a shortcut is being recorded: told of every mouse button going down but the left and the right one, by its
    /// `MouseButton` code, with the modifiers held. They're kept from the focused app.
    var mouseRecorder: ((Int64, CGEventFlags) -> Void)? {
        didSet {
            desk.update { $0.recordsButtons = mouseRecorder != nil }
            updateButtonListening()
        }
    }

    /// Keys that switch the recording's mode while the hotkey is held (see `ModeChords`); kept from the focused app then.
    var modeChordKeys: Set<Int64> = [] {
        didSet { desk.update { $0.modeChordKeys = modeChordKeys } }
    }

    /// Whether 0 to 6 pick a mode while a dictation runs (WO-207, `ModeDigits.offered`).
    var modeDigitsOffered = false {
        didSet { desk.update { $0.modeDigitsOffered = modeDigitsOffered } }
    }

    /// What the dictation is doing, as the session says it at every change (`DictationSession.digitRun`): the digits are
    /// kept from the focused app only while it records.
    var dictationRun: ModeDigits.Run = .idle {
        didSet { desk.update { $0.dictationRun = dictationRun } }
    }

    var hotkey: Hotkey = .fn {
        didSet { desk.update { $0.hotkey = hotkey.chord } }
    }

    /// Set while the settings window records a new hotkey.
    var isSuspended = false {
        didSet { desk.update { $0.isSuspended = isSuspended } }
    }

    /// How many key-downs (auto-repeats too) went through to the focused app, not counting the ones this app posts itself:
    /// a key typed while a selection is being edited may have changed it (see `SelectedText.InputMark`).
    var keysLetThrough: Int { desk.keysLetThrough }

    /// The taps are there.
    var isRunning: Bool { taps.isRunning }

    private let desk: HotkeyDesk
    private let taps: HotkeyTaps

    private init() {
        desk = HotkeyDesk { AppLog.info("hotkey", $0) }
        taps = HotkeyTaps(desk: desk)
        desk.receive = { [unowned self] event in self.carryOut(event) }
    }

    /// Starts the taps, tried again every 2 s until Accessibility permission is granted.
    func start() { taps.start() }

    /// Sees to the taps now, as it's done every few seconds anyway: after a wake, an unlock or a change to the
    /// permission's list (`reason`, for the log).
    func checkTap(reason: String) { taps.look(after: reason) }

    /// Listens to the mouse's buttons, the system's and Logitech's own, exactly while one is a shortcut or is being recorded.
    private func updateButtonListening() {
        taps.update()
        let wanted = shortcuts.usesMouse || mouseRecorder != nil
        if wanted, LogitechMouse.shared.onButton == nil {
            LogitechMouse.shared.onButton = { [weak self] code, down, time in
                _ = self?.desk.button(code, down: down, from: .logitech,
                                      flags: CGEventSource.flagsState(.combinedSessionState).rawValue, at: time)
            }
        }
        LogitechMouse.shared.isWanted = wanted
    }

    /// On the main thread, each marked as its step (see `AppLog.step`): a press that hangs the app (starting the
    /// microphone, say) is named by the hang watch.
    private func carryOut(_ event: HotkeyEvent) {
        switch event {
        case let .press(time): AppLog.during("hotkey.press") { onPress?(time) }
        case let .release(time): AppLog.during("hotkey.release") { onRelease?(time) }
        case let .otherKey(key, time): AppLog.during("hotkey.other-key") { onOtherKey?(key, time) }
        case .escape: AppLog.during("hotkey.escape") { onEscape?() }
        case .sendKey: AppLog.during("hotkey.send") { onSendKey?() }
        case let .action(action): AppLog.during("shortcut." + action.rawValue) { onAction?(action) }
        case let .askPress(time): AppLog.during("shortcut.ask.press") { onAskPress?(time) }
        case let .askRelease(time): AppLog.during("shortcut.ask.release") { onAskRelease?(time) }
        case let .askOtherKey(time): AppLog.during("shortcut.ask.other") { onAskOtherKey?(time) }
        case let .modePress(slot, time): AppLog.during("shortcut.mode.press") { onModePress?(slot, time) }
        case let .modeRelease(slot, time): AppLog.during("shortcut.mode.release") { onModeRelease?(slot, time) }
        case let .modeOtherKey(slot, time): AppLog.during("shortcut.mode.other") { onModeOtherKey?(slot, time) }
        case let .modeDigit(digit, time): AppLog.during("hotkey.mode-digit") { onModeDigit?(digit, time) }
        case let .recorded(code, flags): mouseRecorder?(code, CGEventFlags(rawValue: flags))
        }
    }

    /// Waits until none of `shortcut`'s keys is physically held any more (its key, and any of ⌃⌥⇧⌘), so that what is
    /// sent next isn't read together with them: a posted ⌘V carries its own flags, but some apps go by the modifiers
    /// held at the time. A modifier on its own (the dictation hotkey, Fn say) is its key; a mouse button changes no key, so
    /// it isn't waited for. Returns false when they're
    /// still held after `timeout`.
    static func waitForRelease(of shortcut: Hotkey, timeout: TimeInterval = 3) async -> Bool {
        let deadline = ProcessInfo.processInfo.systemUptime + timeout
        while !Task.isCancelled {
            let flags = CGEventSource.flagsState(.hidSystemState)
            let modifiers = flags.intersection(Hotkey.comboModifiers)
            let keyHeld = shortcut.isModifierOnly
                ? shortcut.isHeld(in: flags)
                : !MouseButton.isMouse(shortcut.keyCode) && CGEventSource.keyState(.hidSystemState, key: CGKeyCode(shortcut.keyCode))
            if modifiers.isEmpty, !keyHeld { return true }
            if ProcessInfo.processInfo.systemUptime >= deadline { return false }
            try? await Task.sleep(nanoseconds: 20_000_000)
        }
        return false
    }
}

/// The event taps, on a thread of their own. What a tap does with an event is `HotkeyDesk`'s to say; here they're made, kept
/// on and taken down. The taps and everything about them belong to that thread. The permission is asked for on a queue
/// beside it, since the system may take its time to answer, and not on the main thread, which may be busy: an active tap
/// has to go as soon as the permission does.
private final class HotkeyTaps: @unchecked Sendable {
    private let desk: HotkeyDesk
    private let thread = RunLoopThread(name: "OpenTypeless.Hotkey")

    /// The looks at the taps, one at a time.
    private let watch = DispatchQueue(label: "OpenTypeless.HotkeyTaps", qos: .userInitiated)
    private let timer: DispatchSourceTimer
    /// How often the taps are looked at on their own, and how often making them is tried while there are none.
    private static let healthInterval: TimeInterval = 3
    private static let retryInterval: TimeInterval = 2

    private let running = OSAllocatedUnfairLock(initialState: false)
    var isRunning: Bool { running.withLock { $0 } }

    // On the taps' thread only, from here on.

    private var isStarted = false
    private var keyTap: EventTap?
    /// Mouse events go through this tap only while a modifier is suppressed, to have their flags cleared of it (a ⇧-click
    /// extends a selection, ⇧-scrolling goes sideways): there's nothing to do with them otherwise.
    private var mouseTap: EventTap?
    /// The mouse's buttons go through this tap while one of them is a shortcut, or one is being recorded; only presses and
    /// releases, and drags with a button held, so never a mere move.
    private var buttonTap: EventTap?
    /// What the mouse's taps were last turned on or off for.
    private var wants = HotkeyDesk.Wants()
    /// The permission there was when the taps were made (see `EventTapHealth`).
    private var access = InputAccess.none
    /// The taps were made again and are still off: said in the log once, not at every look.
    private var isFailing = false

    init(desk: HotkeyDesk) {
        self.desk = desk
        timer = DispatchSource.makeTimerSource(queue: watch)
        timer.setEventHandler { [weak self] in self?.askAndSee(.onItsOwn) }
    }

    /// Makes the taps, before it returns when the permission is there.
    func start() {
        let access = Permissions.inputAccess
        thread.performAndWait {
            guard !self.isStarted else { return }
            self.isStarted = true
            self.install(access)
            self.timer.activate()
        }
    }

    /// The desk may want something else of the mouse's taps now.
    func update() {
        thread.perform { self.apply(self.desk.wants) }
    }

    /// Why the taps are looked at.
    private enum Reason {
        case onItsOwn
        /// Something happened after which they may be off.
        case after(String)
        /// macOS said that it turned one off.
        case turnedOff(String)
    }

    func look(after reason: String) {
        watch.async { self.askAndSee(.after(reason)) }
    }

    private func askAndSee(_ reason: Reason) {
        let access = Permissions.inputAccess
        thread.perform { self.see(access, reason) }
        // After the taps, which mustn't wait for it. With every tap in order, another app may still keep the keys from them.
        SecureInput.look()
    }

    /// Sees to the taps (`EventTapHealth`). Turns one macOS has turned off back on: macOS sends `tapDisabledByTimeout` when
    /// it does, but not at all after some wakes and fast user switches: then every key on the Mac would go by unseen and
    /// the hotkey would look dead. One that stays off is made again. And once the permission is taken away they're all
    /// taken down at once: an active tap nobody may answer for holds up every key and click on the Mac.
    private func see(_ access: InputAccess, _ reason: Reason) {
        guard isStarted else { return }
        guard let keyTap else { return install(access) }
        var after = ""
        if case let .after(what) = reason { after = " after " + what }
        switch EventTapHealth.step(access: access, madeWith: self.access, isEnabled: keyTap.isEnabled) {
        case .leave:
            guard areSideTapsOn(after: after) else { return rebuild(access, "a mouse event tap stays off" + after) }
            if isFailing { AppLog.info("hotkey", "event taps are on again") }
            isFailing = false
        case .enable:
            keyTap.enable(true)
            guard EventTapHealth.afterEnabling(isEnabled: keyTap.isEnabled) == .leave else {
                return rebuild(access, "event tap stays off" + after)
            }
            if case let .turnedOff(why) = reason {
                AppLog.info("hotkey", "event tap disabled by macOS (\(why)), re-enabled")
            } else {
                AppLog.info("hotkey", "event tap was off without notice" + after + ", re-enabled")
            }
            catchUpOnKeys()
            _ = areSideTapsOn(after: after)
        case .rebuild:
            rebuild(access, "permission changed" + after)
        case .remove:
            AppLog.info("hotkey", "no permission any more" + after + ", event taps removed")
            remove()
            desk.update { $0.letGoOfEverything(now: Self.now) }
        }
    }

    private func install(_ access: InputAccess) {
        defer { schedule() }
        // Without the permission a tap isn't made, or worse, is made and then holds up every key.
        guard access != .none, let tap = EventTap([.flagsChanged, .keyDown, .keyUp], on: thread.runLoop, refcon: context, callback: { _, type, event, refcon in
            HotkeyTaps.passing(event, refcon) { $0.key(type, event) }
        }) else { return }
        keyTap = tap
        self.access = access
        tap.enable(true)
        // Without it (not created), only the key events' flags are cleared.
        mouseTap = EventTap([.leftMouseDown, .leftMouseUp, .leftMouseDragged, .rightMouseDown, .rightMouseUp, .rightMouseDragged,
                             .otherMouseDown, .otherMouseUp, .otherMouseDragged, .mouseMoved, .scrollWheel],
                            on: thread.runLoop, refcon: context, callback: { _, type, event, refcon in
            HotkeyTaps.passing(event, refcon) { $0.mouse(type, event) }
        })
        buttonTap = EventTap([.otherMouseDown, .otherMouseUp, .otherMouseDragged], on: thread.runLoop, refcon: context, callback: { _, type, event, refcon in
            HotkeyTaps.passing(event, refcon) { $0.button(type, event) }
        })
        if buttonTap == nil { AppLog.info("hotkey", "no event tap for mouse buttons") }
        mouseTap?.enable(false)
        buttonTap?.enable(false)
        running.withLock { $0 = true }
        if !isFailing {
            AppLog.info("hotkey", "event tap installed" + (access == .chosenApps ? " (chosen apps only: no key may reach it)" : ""))
        }
        // Made again after an outage: whatever was let go of meanwhile (nothing, at launch).
        catchUpOnKeys()
        catchUpOnButtons()
        apply(desk.wants)
    }

    /// The taps taken down and made again; when they can't be made now, it's tried again. Never from a tap's own callback,
    /// which still needs its port.
    private func rebuild(_ access: InputAccess, _ why: String) {
        if !isFailing { AppLog.info("hotkey", why + ", made again") }
        isFailing = true
        remove()
        install(access)
        if keyTap == nil { desk.update { $0.letGoOfEverything(now: Self.now) } }
    }

    /// Disabled, off the run loop and invalidated: a tap that's only disabled still stands in the events' way.
    private func remove() {
        for tap in [keyTap, mouseTap, buttonTap] { tap?.remove() }
        keyTap = nil
        mouseTap = nil
        buttonTap = nil
        wants = HotkeyDesk.Wants()
        running.withLock { $0 = false }
        schedule()
    }

    private func schedule() {
        let interval = keyTap == nil ? Self.retryInterval : Self.healthInterval
        // A second either way changes nothing for a check every few seconds, and lets the wake share others' (a wake and
        // an unlock still check at once).
        timer.schedule(deadline: .now() + interval, repeating: interval, leeway: .seconds(1))
    }

    /// The mouse's taps are on exactly while there's something for them to do.
    private func apply(_ wants: HotkeyDesk.Wants) {
        self.wants = wants
        if let mouseTap, mouseTap.isEnabled != wants.mouse { mouseTap.enable(wants.mouse) }
        if let buttonTap, buttonTap.isEnabled != wants.buttons { buttonTap.enable(wants.buttons) }
    }

    /// As `see` does for the keys: a tap of the mouse's that macOS turned off goes back on. Returns false when one that's
    /// wanted stays off.
    private func areSideTapsOn(after: String) -> Bool {
        let wants = desk.wants
        let wasOff = wants.buttons && buttonTap?.isEnabled == false
        apply(wants)
        if wants.mouse, mouseTap?.isEnabled == false { return false }
        guard wasOff else { return true }
        guard buttonTap?.isEnabled == true else { return false }
        AppLog.info("hotkey", "mouse button tap was off" + after + ", re-enabled")
        catchUpOnButtons()
        return true
    }

    /// The keys' events were lost for a while.
    private func catchUpOnKeys() {
        desk.update {
            $0.keysMissed(flags: CGEventSource.flagsState(.hidSystemState).rawValue,
                          isKeyDown: { CGEventSource.keyState(.hidSystemState, key: CGKeyCode($0)) }, now: Self.now)
        }
        apply(desk.wants)
    }

    private func catchUpOnButtons() {
        desk.update {
            $0.buttonsMissed(isButtonDown: { number in
                CGMouseButton(rawValue: UInt32(number - 1)).map { CGEventSource.buttonState(.hidSystemState, button: $0) } ?? true
            }, now: Self.now)
        }
        apply(desk.wants)
    }

    private static var now: TimeInterval { ProcessInfo.processInfo.systemUptime }

    // MARK: Events

    // Every key, and while they're on every click and move, on the Mac waits for these: nothing in them may wait for the
    // main thread, another process or a file, nor use AppKit, which may ask for the main thread.

    private var context: UnsafeMutableRawPointer { Unmanaged.passUnretained(self).toOpaque() }

    /// `event` as it goes on: nil when `isSwallowed` says so.
    private static func passing(_ event: CGEvent, _ refcon: UnsafeMutableRawPointer?,
                                _ isSwallowed: (HotkeyTaps) -> Bool) -> Unmanaged<CGEvent>? {
        guard let refcon else { return Unmanaged.passUnretained(event) }
        let taps = Unmanaged<HotkeyTaps>.fromOpaque(refcon).takeUnretainedValue()
        return autoreleasepool { isSwallowed(taps) } ? nil : Unmanaged.passUnretained(event)
    }

    /// macOS turned a tap off, because it was slow or the user's input said so: on again, where it may listen. Turning
    /// one off here says so too, so only one that's wanted counts.
    private func isTurnedOff(_ type: CGEventType, isWanted: Bool) -> Bool {
        guard type == .tapDisabledByTimeout || type == .tapDisabledByUserInput else { return false }
        if isWanted {
            let why = type == .tapDisabledByTimeout ? "timeout" : "user input"
            watch.async { self.askAndSee(.turnedOff(why)) }
        }
        return true
    }

    private func key(_ type: CGEventType, _ event: CGEvent) -> Bool {
        if isTurnedOff(type, isWanted: true) { return false }
        // Keys this app posts itself (a paste's ⌘V, ⌘C, Return) are never the hotkey or a shortcut, even when one is set
        // to the same keys, and leave the bookkeeping of the user's own keys alone.
        if event.getIntegerValueField(.eventSourceUserData) == TextInserter.eventSignature {
            clearFlags(of: event)
            return false
        }
        let kind: KeyEvent.Kind = type == .keyDown ? .down : type == .keyUp ? .up : .modifier
        let key = KeyEvent(kind, event.getIntegerValueField(.keyboardEventKeycode), flags: event.flags.rawValue,
                           isRepeat: event.getIntegerValueField(.keyboardEventAutorepeat) != 0, at: Self.time(of: event))
        let answer = desk.key(key) {
            CGEventSource.keyState(.hidSystemState, key: CGKeyCode($0)) || CGEventSource.keyState(.combinedSessionState, key: CGKeyCode($0))
        }
        if answer.isTold || answer.isSwallowed {
            HotkeyLog.debug("key \(key.key) \(kind)\(answer.isSwallowed ? ", kept from the app" : "") · \(HotkeyLog.describe(event))")
        }
        return carryOut(answer, on: event)
    }

    private func mouse(_ type: CGEventType, _ event: CGEvent) -> Bool {
        if !isTurnedOff(type, isWanted: desk.wants.mouse) { clearFlags(of: event) }
        return false
    }

    private func button(_ type: CGEventType, _ event: CGEvent) -> Bool {
        if isTurnedOff(type, isWanted: desk.wants.buttons) { return false }
        guard event.getIntegerValueField(.eventSourceUserData) != TextInserter.eventSignature,
              let code = MouseButton.code(number: Int(event.getIntegerValueField(.mouseEventButtonNumber)) + 1) else { return false }
        if type == .otherMouseDragged {
            // The app never saw the button go down: to it, the pointer only moves.
            if desk.isSwallowed(button: code) { event.type = .mouseMoved }
            return false
        }
        let answer = desk.button(code, down: type == .otherMouseDown, from: .system, flags: event.flags.rawValue, at: Self.time(of: event))
        return carryOut(answer, on: event)
    }

    private func carryOut(_ answer: HotkeyDesk.Answer, on event: CGEvent) -> Bool {
        if answer.wants != wants { apply(answer.wants) }
        if let flags = answer.flags { event.flags = CGEventFlags(rawValue: flags) }
        return answer.isSwallowed
    }

    private func clearFlags(of event: CGEvent) {
        if let flags = desk.flags(event.flags.rawValue) { event.flags = CGEventFlags(rawValue: flags) }
    }

    /// When the event happened, on the `ProcessInfo.systemUptime` clock.
    private static func time(of event: CGEvent) -> TimeInterval {
        HotkeyPress.eventTime(stamp: event.timestamp, secondsPerTick: MachTime.secondsPerTick, now: now)
    }
}

/// The clock of the system's own stamps (`mach_absolute_time`), which `ProcessInfo.systemUptime` counts in seconds.
enum MachTime {
    static let secondsPerTick: Double = {
        var timebase = mach_timebase_info_data_t()
        mach_timebase_info(&timebase)
        return Double(timebase.numer) / Double(max(timebase.denom, 1)) / 1e9
    }()
}

/// An active event tap of this login session, heard on `runLoop`, with its source, so it can be taken down whole.
private struct EventTap {
    private let port: CFMachPort
    private let source: CFRunLoopSource?
    private let runLoop: CFRunLoop

    /// nil when macOS doesn't let the app have one.
    init?(_ types: [CGEventType], on runLoop: CFRunLoop, refcon: UnsafeMutableRawPointer, callback: CGEventTapCallBack) {
        guard let port = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .headInsertEventTap, options: .defaultTap,
                                           eventsOfInterest: types.reduce(CGEventMask(0)) { $0 | (1 << $1.rawValue) },
                                           callback: callback, userInfo: refcon) else { return nil }
        self.port = port
        self.runLoop = runLoop
        source = CFMachPortCreateRunLoopSource(kCFAllocatorDefault, port, 0)
        CFRunLoopAddSource(runLoop, source, .commonModes)
    }

    var isEnabled: Bool { CGEvent.tapIsEnabled(tap: port) }

    func enable(_ on: Bool) { CGEvent.tapEnable(tap: port, enable: on) }

    func remove() {
        enable(false)
        CFRunLoopRemoveSource(runLoop, source, .commonModes)
        CFMachPortInvalidate(port)
    }
}

/// Debug-level log of hotkey events (not persisted; view with
/// `log stream --level debug --predicate 'subsystem == "local.opentypeless.app"'`). The text is only built while debug
/// messages are being collected: building it means looking up the sending app (`describe`) inside the event tap, which
/// every key on the Mac waits for.
enum HotkeyLog {
    private static let log = OSLog(subsystem: "local.opentypeless.app", category: "hotkey")
    private static let logger = Logger(log)

    static func debug(_ text: @autoclosure () -> String) {
        guard log.isEnabled(type: .debug) else { return }
        let message = text()
        logger.debug("\(message, privacy: .public)")
    }

    static func describe(_ event: CGEvent) -> String {
        let pid = event.getIntegerValueField(.eventSourceUnixProcessID)
        let name = pid > 0 ? (NSRunningApplication(processIdentifier: pid_t(pid))?.localizedName ?? "pid \(pid)") : "HID"
        return String(format: "flags=0x%llx from %@", event.flags.rawValue, name)
    }
}
