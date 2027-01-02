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
    static let modifierKeys: [Int64: CGEventFlags] = [
        54: .maskCommand, 55: .maskCommand,
        58: .maskAlternate, 61: .maskAlternate,
        59: .maskControl, 62: .maskControl,
        56: .maskShift, 60: .maskShift,
        63: .maskSecondaryFn,
    ]

    static let functionKeys: [Int64: String] = [
        122: "F1", 120: "F2", 99: "F3", 118: "F4", 96: "F5", 97: "F6", 98: "F7", 100: "F8",
        101: "F9", 109: "F10", 103: "F11", 111: "F12", 105: "F13", 107: "F14", 113: "F15",
        106: "F16", 64: "F17", 79: "F18", 80: "F19", 90: "F20",
    ]

    static let namedKeys: [Int64: String] = [
        49: "Space", 36: "↩", 48: "⇥", 51: "⌫", 117: "⌦", 123: "←", 124: "→", 125: "↓", 126: "↑",
        115: "↖", 119: "↘", 116: "⇞", 121: "⇟",
    ]

    /// keyCode → the device-dependent flags (NX_DEVICELCMDKEYMASK…) of its own key and of the same modifier's other key.
    static let sideFlags: [Int64: (own: UInt64, other: UInt64)] = [
        55: (0x08, 0x10), 54: (0x10, 0x08), // left / right ⌘
        58: (0x20, 0x40), 61: (0x40, 0x20), // left / right ⌥
        59: (0x01, 0x2000), 62: (0x2000, 0x01), // left / right ⌃
        56: (0x02, 0x04), 60: (0x04, 0x02), // left / right ⇧
    ]

    var modifierFlag: CGEventFlags { Hotkey.modifierKeys[keyCode] ?? [] }

    /// As shortcuts are compared (see `ShortcutMap`).
    var chord: KeyChord {
        KeyChord(keyCode: keyCode, modifiers: CGEventFlags(rawValue: modifiers).intersection(Hotkey.comboModifiers).rawValue,
                 isModifierOnly: isModifierOnly)
    }

    /// The modifiers (of those shortcuts are made of) that are down while it's held: a modifier on its own is one of them
    /// (Fn isn't), a combination brings its own.
    var heldModifiers: UInt64 {
        (isModifierOnly ? modifierFlag : CGEventFlags(rawValue: modifiers)).intersection(Hotkey.comboModifiers).rawValue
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

    /// Whether a modifier-only hotkey's own key is down in `flags`. The shared ⌘ flag stays on while the other ⌘ is
    /// held, so with Right ⌘ as the hotkey and Left ⌘ down, letting go of Right ⌘ would go unseen: the side's own bit
    /// tells. Keys posted by software sometimes carry only the shared flag; then that is all there is to go by.
    func isHeld(in flags: CGEventFlags) -> Bool {
        guard flags.contains(modifierFlag) else { return false }
        guard let side = Hotkey.sideFlags[keyCode] else { return true } // Fn has no sides
        let raw = flags.rawValue
        return raw & side.own != 0 || raw & (side.own | side.other) == 0
    }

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
    /// Return (36) and the keypad's Enter (76, also Fn+Return on a laptop), with ⇧ and ⌘ as `CGEventFlags`.
    static let codes = SendKeyCodes(returnKeys: [36, 76], shift: CGEventFlags.maskShift.rawValue,
                                    command: CGEventFlags.maskCommand.rawValue)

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
/// The press, release and other-key callbacks get the key event's own time (`ProcessInfo.systemUptime` clock),
/// see `HotkeyPress`.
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
    /// interrupt a command-line AI tool or close a dialog. Main thread only, like the tap.
    var swallowsEscape = false

    /// The "Finish and send" key while a dictation is recording, off otherwise (see `SendKey`): it then ends the
    /// recording, and is kept from the focused app, which would send what's there before the text is in. Main thread
    /// only, like the tap.
    var recordingSendKey: SendKey = .off

    /// The shortcuts of actions besides dictating. Their keys are always kept from the focused app, whatever the
    /// session makes of them. Main thread only, like the tap.
    var shortcuts = ShortcutMap() {
        didSet { updateButtonListening() }
    }

    /// While a shortcut is being recorded: told of every mouse button going down but the left and the right one, by its
    /// `MouseButton` code, with the modifiers held. They're kept from the focused app.
    var mouseRecorder: ((Int64, CGEventFlags) -> Void)? {
        didSet { updateButtonListening() }
    }

    /// Keys that switch the recording's mode while the hotkey is held (see `ModeChords`); kept from the focused app then.
    var modeChordKeys: Set<Int64> = []

    /// Whether 0 to 6 pick a mode while a dictation runs (WO-207, `ModeDigits.offered`).
    var modeDigitsOffered = false

    /// What the dictation is doing, as the session says it at every change (`DictationSession.digitRun`): the digits are
    /// kept from the focused app only while it records. Main thread only, like the tap.
    var dictationRun: ModeDigits.Run = .idle

    /// The hotkey went down and the session hasn't had its press yet (see `ModeDigits.Press.isStarting`).
    private var pressWaits = false

    /// How many key-downs (auto-repeats too) went through to the focused app, not counting the ones this app posts itself:
    /// a key typed while a selection is being edited may have changed it (see `SelectedText.InputMark`). Main thread
    /// only, like the tap.
    private(set) var keysLetThrough = 0

    var hotkey: Hotkey = .fn {
        didSet { forgetHotkey() }
    }

    /// Set while the settings window records a new hotkey.
    var isSuspended = false {
        didSet { forgetHotkey() }
    }

    private(set) var isRunning = false
    private var tap: EventTap?
    /// The permission there was when the taps were made (see `EventTapHealth`).
    private var tapAccess = InputAccess.none
    /// The taps were made again and are still off: said in the log once, not at every look.
    private var isTapFailing = false
    private var retryTimer: Timer?
    /// Checks every few seconds that macOS hasn't turned the tap off without a `tapDisabledBy…` event (see `checkTap`).
    private var healthTimer: Timer?
    private var isDown = false
    /// The key or mouse button of the second way to dictate (`ShortcutAction.dictate`) while it's held.
    private var dictateHeldKey: Int64?
    /// Which of the two pressed what the session was last told of: the other one, pressed meanwhile, is nothing new, and
    /// only the same one's release ends it.
    private enum Presser { case hotkey, dictate }
    private var presser: Presser?
    /// When the hotkey last went down, by the key event's own time.
    private var pressedAt: TimeInterval = 0
    /// An Esc key-down was swallowed: its auto-repeats and its key-up are swallowed too, even once the dictation has
    /// ended, so the focused app never sees half a key press.
    private var escapeSwallowed = false
    /// Keys whose key-down was swallowed as an action's shortcut or a mode chord: their auto-repeats and key-up go too.
    private var swallowedKeys: Set<Int64> = []
    /// The key of the Ask shortcut while it's held: its release ends the question's recording (see `onAskRelease`).
    private var askHeldKey: Int64?
    /// The slot and key of a custom mode's shortcut while it's held (WO-124): its release ends the recording.
    private var modeHeld: (slot: Int, key: Int64)?
    /// Modifiers whose press was swallowed as a mode chord: their release goes too, and until then they're taken out of
    /// the flags of every event let through, mouse events included (see `SuppressedModifiers`).
    private var suppressedModifiers = SuppressedModifiers()
    /// Mouse events go through this tap only while a modifier is suppressed, to have their flags cleared of it: there's
    /// nothing to do with them otherwise, and a tap on every mouse move would be the main thread's to keep up with.
    private var mouseTap: EventTap?
    /// The mouse's buttons go through this tap while one of them is a shortcut, or one is being recorded (see
    /// `updateButtonListening`); only presses and releases, and drags with a button held, so never a mere move.
    private var buttonTap: EventTap?
    private var buttons = MouseButtonTracker()
    /// Buttons whose press was swallowed: their release goes too.
    private var swallowedButtons: Set<Int64> = []

    /// Starts the tap, retrying every 2 s until Accessibility permission is granted.
    func start() {
        guard !isRunning else { return }
        retryTimer?.invalidate()
        if installTap() { return }
        retryTimer = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] timer in
            if self?.installTap() == true { timer.invalidate() }
        }
    }

    private func installTap() -> Bool {
        // Asked first: without it a tap isn't made, or worse, is made and then holds up every key (see `checkTap`).
        let access = Permissions.inputAccess
        guard access != .none else { return false }
        guard let tap = EventTap(
            [.flagsChanged, .keyDown, .keyUp],
            refcon: Unmanaged.passUnretained(self).toOpaque(),
            callback: { _, type, event, refcon in
                guard let refcon else { return Unmanaged.passUnretained(event) }
                let monitor = Unmanaged<HotkeyMonitor>.fromOpaque(refcon).takeUnretainedValue()
                if monitor.handle(type: type, event: event) { return nil }
                if type == .keyDown, event.getIntegerValueField(.eventSourceUserData) != TextInserter.eventSignature {
                    monitor.keysLetThrough &+= 1
                }
                monitor.stripSuppressedModifiers(from: event, type: type)
                return Unmanaged.passUnretained(event)
            }
        ) else { return false }

        self.tap = tap
        tapAccess = access
        tap.enable(true)
        installMouseTap()
        installButtonTap()
        isRunning = true
        if !isTapFailing {
            AppLog.info("hotkey", "event tap installed" + (access == .chosenApps ? " (chosen apps only: no key may reach it)" : ""))
        }
        // Made again after an outage: whatever was let go of meanwhile (nothing, at launch).
        resyncAfterOutage()
        resyncButtons()
        healthTimer?.invalidate()
        healthTimer = Timer.scheduledTimer(withTimeInterval: Self.healthInterval, repeats: true) { [weak self] _ in
            self?.checkTap(reason: nil)
        }
        // A second either way changes nothing for a check every few seconds, and lets the wake share others' (a wake and
        // an unlock still check at once).
        healthTimer?.tolerance = 1
        return true
    }

    /// How often `checkTap` runs on its own.
    static let healthInterval: TimeInterval = 3

    /// Sees to the taps (`EventTapHealth`). Turns one macOS has turned off back on: macOS sends `tapDisabledByTimeout` when
    /// it does, but only once the main thread takes events again, and not at all after some wakes and fast user switches:
    /// then every key on the Mac would go by unseen and the hotkey would look dead. One that stays off is made again. And
    /// once the permission is taken away they're all taken down at once: an active tap nobody may answer for holds up
    /// every key and click on the Mac. On the main thread, every `healthInterval`, and after a wake, an unlock or a
    /// change to the permission's list (`reason`, for the log).
    func checkTap(reason: String?) {
        guard isRunning, let tap else { return }
        let after = reason.map { " after " + $0 } ?? ""
        switch EventTapHealth.step(access: Permissions.inputAccess, madeWith: tapAccess, isEnabled: tap.isEnabled) {
        case .leave:
            guard areSideTapsOn(after: after) else { return rebuildTaps("a mouse event tap stays off" + after) }
            if isTapFailing { AppLog.info("hotkey", "event taps are on again") }
            isTapFailing = false
        case .enable:
            tap.enable(true)
            guard EventTapHealth.afterEnabling(isEnabled: tap.isEnabled) == .leave else {
                return rebuildTaps("event tap stays off" + after)
            }
            AppLog.info("hotkey", "event tap was off without notice" + after + ", re-enabled")
            resyncAfterOutage()
        case .rebuild:
            rebuildTaps("permission changed" + after)
        case .remove:
            AppLog.info("hotkey", "no permission any more" + after + ", event taps removed")
            removeTaps()
            letGoOfEverything()
            start()
        }
    }

    /// The taps taken down and made again; `start` goes on trying when they can't be made now. Never from a tap's own
    /// callback, which still needs its port.
    private func rebuildTaps(_ why: String) {
        if !isTapFailing { AppLog.info("hotkey", why + ", made again") }
        isTapFailing = true
        removeTaps()
        start()
        if !isRunning { letGoOfEverything() }
    }

    /// Disabled, off the run loop and invalidated: a tap that's only disabled still stands in the events' way.
    private func removeTaps() {
        healthTimer?.invalidate()
        healthTimer = nil
        for tap in [tap, mouseTap, buttonTap] { tap?.remove() }
        tap = nil
        mouseTap = nil
        buttonTap = nil
        isRunning = false
    }

    /// Nothing will tell of a release now: what's held counts as let go of, or a recording would go on as if its key were
    /// still down.
    private func letGoOfEverything() {
        let now = ProcessInfo.processInfo.systemUptime
        swallowedKeys = []
        swallowedButtons = []
        escapeSwallowed = false
        suppressedModifiers = SuppressedModifiers()
        // A button heard from Logitech's own reports is still followed there.
        for code in buttons.lost(.system) { letGo(of: code, at: now) }
        for key in [dictateHeldKey, askHeldKey, modeHeld?.key].compactMap({ $0 }) where !MouseButton.isMouse(key) {
            letGo(of: key, at: now)
        }
        guard isDown else { return }
        isDown = false
        AppLog.info("hotkey", "released: its key can't be followed any more")
        fireRelease(at: now, by: .hotkey)
    }

    /// A tap was told that macOS turned it off: on again at once, where it may listen. Returns whether it's on; if not,
    /// `checkTap` sees to it right after this callback.
    private func turnBackOn(_ tap: EventTap?, why: String) -> Bool {
        if Permissions.inputAccess != .none, let tap {
            tap.enable(true)
            if tap.isEnabled { return true }
        }
        DispatchQueue.main.async { [weak self] in self?.checkTap(reason: why) }
        return false
    }

    /// The tap that clears suppressed modifiers from mouse events (a ⇧-click extends a selection, ⇧-scrolling goes
    /// sideways), off until a modifier is suppressed. Without it (not created), only the key events' flags are cleared.
    private func installMouseTap() {
        mouseTap = EventTap(
            [.leftMouseDown, .leftMouseUp, .leftMouseDragged, .rightMouseDown, .rightMouseUp, .rightMouseDragged,
             .otherMouseDown, .otherMouseUp, .otherMouseDragged, .mouseMoved, .scrollWheel],
            refcon: Unmanaged.passUnretained(self).toOpaque(),
            callback: { _, type, event, refcon in
                if let refcon {
                    Unmanaged<HotkeyMonitor>.fromOpaque(refcon).takeUnretainedValue()
                        .stripSuppressedModifiers(from: event, type: type)
                }
                return Unmanaged.passUnretained(event)
            }
        )
        mouseTap?.enable(false)
    }

    /// Clears the suppressed modifiers from an event let through; turns the mouse tap back on when macOS turned it off
    /// while one is still suppressed.
    private func stripSuppressedModifiers(from event: CGEvent, type: CGEventType) {
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
            // Turning it off here says so too.
            if !suppressedModifiers.isEmpty { _ = turnBackOn(mouseTap, why: "the mouse's tap was turned off") }
            return
        }
        guard !suppressedModifiers.isEmpty else { return }
        event.flags = CGEventFlags(rawValue: suppressedModifiers.strip(event.flags.rawValue))
    }

    /// The mouse tap is on exactly while a modifier is suppressed.
    private func updateMouseTap() {
        guard let mouseTap else { return }
        let wanted = !suppressedModifiers.isEmpty
        if mouseTap.isEnabled != wanted { mouseTap.enable(wanted) }
    }

    /// Returns true when the event should be swallowed.
    private func handle(type: CGEventType, event: CGEvent) -> Bool {
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
            // The system disables slow taps; turn it straight back on.
            let why = type == .tapDisabledByTimeout ? "timeout" : "user input"
            if turnBackOn(tap, why: why) {
                HotkeyLog.debug("⚠️ event tap was disabled by macOS (\(why)) — re-enabled")
                AppLog.info("hotkey", "event tap disabled by macOS (\(why)), re-enabled")
                resyncAfterOutage()
            }
            return false
        }
        // Keys this app posts itself (a paste's ⌘V, ⌘C, Return) are never the hotkey or a shortcut, even when one is set
        // to the same keys, and leave the bookkeeping of the user's own keys alone.
        if event.getIntegerValueField(.eventSourceUserData) == TextInserter.eventSignature { return false }
        let keyCode = event.getIntegerValueField(.keyboardEventKeycode)
        // A held action's shortcut let go of: told whatever else happened meanwhile (its key-up is swallowed below as the
        // rest of its press).
        if type == .keyUp { letGo(of: keyCode, at: Self.time(of: event)) }
        // First of all: whatever changed since a press was swallowed (a shortcut being recorded, the hotkey or the mode
        // chords changed in Settings), the rest of it is swallowed too, or the focused app gets half a key press.
        if let swallowed = restOfSwallowedPress(type: type, keyCode: keyCode, event: event) { return swallowed }
        if isSuspended {
            if type == .keyDown, keepsFromApp(keyCode, event: event) { return true }
            if type == .flagsChanged, keyCode == hotkey.keyCode {
                HotkeyLog.debug("ignored \(Hotkey.modifierName(keyCode)) — recording a new shortcut")
                AppLog.info("hotkey", "ignored: recording a new shortcut")
            }
            return false
        }

        switch type {
        case .flagsChanged:
            // Ask's key, a modifier on its own (WO-105), between dictations; with the hotkey held it's a mode chord, if
            // it's one, as before.
            if keyCode != hotkey.keyCode, keyCode == shortcuts.askModifierKey, !isDictationHeld || !modeChordKeys.contains(keyCode) {
                handleAskModifier(keyCode, event: event)
                return false
            }
            // A custom mode's key, a modifier on its own (WO-124), read as Ask's is.
            if keyCode != hotkey.keyCode, let slot = shortcuts.modeModifierKeys[keyCode],
               !isDictationHeld || !modeChordKeys.contains(keyCode) {
                handleModeModifier(slot, keyCode, event: event)
                return false
            }
            if keyCode != hotkey.keyCode, modeChordKeys.contains(keyCode) { return handleModifierChord(keyCode, event: event) }
            guard hotkey.isModifierOnly, keyCode == hotkey.keyCode else { return false }
            let down = hotkey.isHeld(in: event.flags)
            if down != isDown {
                isDown = down
                HotkeyLog.debug("\(hotkey.displayName) \(down ? "down" : "up") · \(HotkeyLog.describe(event))")
                let time = Self.time(of: event)
                AppLog.info("hotkey", down ? "press" : "release")
                if down { firePress(at: time, by: .hotkey) } else { fireRelease(at: time, by: .hotkey) }
            } else {
                HotkeyLog.debug("\(hotkey.displayName) \(down ? "down" : "up") repeated, ignored · \(HotkeyLog.describe(event))")
                AppLog.info("hotkey", "ignored: \(down ? "press" : "release") repeated")
            }
            return false

        case .keyDown:
            if !hotkey.isModifierOnly, keyCode == hotkey.keyCode {
                let flags = event.flags.intersection(Hotkey.comboModifiers)
                let wanted = CGEventFlags(rawValue: hotkey.modifiers).intersection(Hotkey.comboModifiers)
                if flags == wanted || isDown {
                    if !isDown, event.getIntegerValueField(.keyboardEventAutorepeat) == 0 {
                        isDown = true
                        // Also swallowed: its key-up, should the hotkey change or recording a new one start first.
                        swallowedKeys.insert(keyCode)
                        HotkeyLog.debug("\(hotkey.displayName) down · \(HotkeyLog.describe(event))")
                        AppLog.info("hotkey", "press")
                        firePress(at: Self.time(of: event), by: .hotkey)
                    }
                    return true
                }
            }
            let repeated = event.getIntegerValueField(.keyboardEventAutorepeat) != 0
            // A new press: a key-up missed meanwhile (while recording a shortcut, say) mustn't swallow this one's.
            if !repeated { swallowedKeys.remove(keyCode) }
            // Before a combination with a modifier-only hotkey below, which could cancel the dictation instead. Not right
            // with the hotkey, though: Fn+Return, say, is left as it was.
            if !repeated,
               recordingSendKey.matches(keyCode: keyCode, modifiers: event.flags.intersection(Hotkey.comboModifiers).rawValue,
                                        hotkeyModifiers: heldModifiers, codes: SendKey.codes),
               !(isDictationHeld && SendKey.isCombination(hotkeyPressedAt: pressedAt, at: Self.time(of: event))) {
                HotkeyLog.debug("send key · \(HotkeyLog.describe(event))")
                AppLog.info("hotkey", "send key")
                fire(onSendKey, step: "hotkey.send")
                swallowedKeys.insert(keyCode)
                return true
            }
            // Another mode for the running dictation (WO-207). Before a combination with the hotkey, which would cancel it, and
            // an action's shortcut on the same keys, which does nothing while a dictation runs. A new press only: the focused
            // app has seen a repeating one go down, and must see it come up.
            if !repeated, let digit = ModeDigits.keys[keyCode], takesModeDigit(event) {
                HotkeyLog.debug("mode digit \(digit) with \(hotkey.displayName) · \(HotkeyLog.describe(event))")
                AppLog.info("hotkey", "mode digit \(digit)")
                fire(onModeDigit, slot: digit, at: Self.time(of: event), step: "hotkey.mode-digit")
                swallowedKeys.insert(keyCode)
                return true
            }
            // Ask's key, a modifier on its own, held with its flag on this key: a combination with it, not a question.
            if !repeated, let held = askHeldKey, held != keyCode, let flag = Hotkey.modifierKeys[held], event.flags.contains(flag) {
                HotkeyLog.debug("combo key (code \(keyCode)) with Ask's key · \(HotkeyLog.describe(event))")
                AppLog.info("hotkey", "other key with Ask's key held")
                fire(onAskOtherKey, at: Self.time(of: event), step: "shortcut.ask.other")
            }
            if !repeated, let held = modeHeld, held.key != keyCode, let flag = Hotkey.modifierKeys[held.key],
               event.flags.contains(flag) {
                AppLog.info("hotkey", "other key with mode \(held.slot)'s key held")
                fire(onModeOtherKey, slot: held.slot, at: Self.time(of: event), step: "shortcut.mode.other")
            }
            if keyCode == 53 { // Escape
                if repeated { return false } // one swallowed went above
                // Only while a dictation is under way: every Esc typed otherwise isn't worth a line.
                if swallowsEscape { AppLog.info("hotkey", "escape") }
                fire(onEscape, step: "hotkey.escape")
                escapeSwallowed = swallowsEscape
                return escapeSwallowed || keepsFromApp(keyCode, event: event)
            } else if isDown, hotkey.isModifierOnly {
                // A real combo (Fn+F1, right ⌘+Tab…) carries the hotkey's modifier flag on the key event.
                // Keys injected by other apps at the same moment — e.g. Logi Options+ sending its own
                // shortcut for the mouse button that MasterKey turns into Fn — don't, and must not cancel.
                if event.flags.contains(hotkey.modifierFlag) {
                    HotkeyLog.debug("combo key (code \(keyCode)) with \(hotkey.displayName) · \(HotkeyLog.describe(event))")
                    AppLog.info("hotkey", "other key with the hotkey held")
                    fire(onOtherKey, key: keyCode, at: Self.time(of: event))
                    if modeChordKeys.contains(keyCode) {
                        swallowedKeys.insert(keyCode)
                        return true
                    }
                } else {
                    HotkeyLog.debug("ignored key (code \(keyCode)) without \(hotkey.displayName) flag · \(HotkeyLog.describe(event))")
                    AppLog.info("hotkey", "ignored: a key without the hotkey's flag (sent by another app)")
                }
            } else if isDictationHeld, modeChordKeys.contains(keyCode), !repeated {
                // A key-combination hotkey, or a mouse button, held: other keys are left alone, as they always were, but a chord counts.
                HotkeyLog.debug("chord key (code \(keyCode)) with \(hotkey.displayName)")
                AppLog.info("hotkey", "chord key \(keyCode)")
                fire(onOtherKey, key: keyCode, at: Self.time(of: event))
                swallowedKeys.insert(keyCode)
                return true
            }
            // After the combo above, which cancels a dictation the shortcut's modifier may have just started.
            if let action = shortcuts.action(keyCode: keyCode, modifiers: event.flags.intersection(Hotkey.comboModifiers).rawValue) {
                if !repeated {
                    HotkeyLog.debug("\(action.rawValue) shortcut · \(HotkeyLog.describe(event))")
                    perform(action, key: keyCode, at: Self.time(of: event))
                }
                swallowedKeys.insert(keyCode)
                return true
            }
            // Reported above when it makes a combination (which cancels the dictation), but not let through either.
            return keepsFromApp(keyCode, event: event)

        case .keyUp:
            if !hotkey.isModifierOnly, keyCode == hotkey.keyCode, isDown {
                isDown = false
                swallowedKeys.remove(keyCode)
                HotkeyLog.debug("\(hotkey.displayName) up")
                AppLog.info("hotkey", "release")
                fireRelease(at: Self.time(of: event), by: .hotkey)
                return true
            }
            return false

        default:
            return false
        }
    }

    /// Whether a digit going down is the dictation's (WO-207, see `ModeDigits.takes`). With a modifier as the hotkey it
    /// carries that modifier's flag, unless another app sent it.
    private func takesModeDigit(_ event: CGEvent) -> Bool {
        // Between dictations, nothing more is asked of the system.
        guard modeDigitsOffered, dictationRun != .idle || pressWaits else { return false }
        var held = isDown
        if isDown, hotkey.isModifierOnly {
            guard hotkey.isHeld(in: event.flags) else { return false }
        } else if isDown {
            // Its release may have been missed: a digit typed on its own is the app's.
            let key = CGKeyCode(hotkey.keyCode)
            held = CGEventSource.keyState(.hidSystemState, key: key) || CGEventSource.keyState(.combinedSessionState, key: key)
        }
        let byHotkey = held
        if dictateHeldKey != nil { held = true }
        let flags = CGEventFlags(rawValue: suppressedModifiers.strip(event.flags.rawValue)).intersection(Hotkey.comboModifiers)
        let press = ModeDigits.Press(run: dictationRun, isStarting: pressWaits, keyHeld: held,
                                     heldFor: Self.time(of: event) - pressedAt,
                                     keyIsFree: !byHotkey || !hotkey.isModifierOnly || hotkey.modifierFlag == .maskSecondaryFn,
                                     modifiers: flags.rawValue, keyModifiers: byHotkey ? hotkey.heldModifiers : heldModifiers,
                                     handsFreeModifiers: hotkey.digitModifiers)
        return ModeDigits.takes(press, offered: modeDigitsOffered)
    }

    /// A key going down while a suppressed modifier is held: swallowed, its repeats and release with it, since it would
    /// reach the app without that modifier's flags, as another shortcut (see `HotkeyPress.keepsFromApp`).
    private func keepsFromApp(_ keyCode: Int64, event: CGEvent) -> Bool {
        guard HotkeyPress.keepsFromApp(keyCode, isRepeat: event.getIntegerValueField(.keyboardEventAutorepeat) != 0,
                                       isModifier: Hotkey.modifierKeys[keyCode] != nil, chordKeys: modeChordKeys,
                                       chordModifierSwallowed: !suppressedModifiers.isEmpty) else { return false }
        HotkeyLog.debug("key (code \(keyCode)) kept from the app while a chord modifier is held · \(HotkeyLog.describe(event))")
        swallowedKeys.insert(keyCode)
        return true
    }

    /// A shortcut's key or mouse button went down: what's held (dictating, a question, a mode) starts, and its release is
    /// followed too; anything else is carried out.
    private func perform(_ action: ShortcutAction, key: Int64, at time: TimeInterval) {
        AppLog.info("hotkey", "shortcut \(action.rawValue)" + (MouseButton.isMouse(key) ? " (mouse)" : ""))
        if action == .dictate {
            dictateHeldKey = key
            firePress(at: time, by: .dictate)
        } else if action == .ask {
            // Held like the hotkey: its release is followed too.
            askHeldKey = key
            fire(onAskPress, at: time, step: "shortcut.ask.press")
        } else if let slot = action.customSlot {
            // A custom mode's key: held as Ask's is (WO-124).
            modeHeld = (slot: slot, key: key)
            fire(onModePress, slot: slot, at: time, step: "shortcut.mode.press")
        } else {
            fire(onAction, action)
        }
    }

    /// A key or mouse button was let go of: what it holds, if anything, ends.
    private func letGo(of key: Int64, at time: TimeInterval) {
        if dictateHeldKey == key {
            dictateHeldKey = nil
            AppLog.info("hotkey", "dictate release")
            fireRelease(at: time, by: .dictate)
        }
        if askHeldKey == key {
            askHeldKey = nil
            HotkeyLog.debug("ask shortcut up")
            AppLog.info("hotkey", "ask release")
            fire(onAskRelease, at: time, step: "shortcut.ask.release")
        }
        if let held = modeHeld, held.key == key {
            modeHeld = nil
            AppLog.info("hotkey", "mode \(held.slot) release")
            fire(onModeRelease, slot: held.slot, at: time, step: "shortcut.mode.release")
        }
    }

    /// The dictation key, or the other way to dictate, is held.
    private var isDictationHeld: Bool { isDown || dictateHeldKey != nil }

    /// The modifiers that come with what's held to dictate.
    private var heldModifiers: UInt64 {
        (isDown ? hotkey.heldModifiers : 0) | (dictateHeldKey != nil ? shortcuts.chords[.dictate]?.modifiers ?? 0 : 0)
    }

    private func forgetHotkey() {
        isDown = false
        if presser == .hotkey { presser = nil }
    }

    // MARK: Mouse buttons

    /// The tap for the mouse's buttons, off until one is a shortcut.
    private func installButtonTap() {
        guard let tap = EventTap(
            [.otherMouseDown, .otherMouseUp, .otherMouseDragged],
            refcon: Unmanaged.passUnretained(self).toOpaque(),
            callback: { _, type, event, refcon in
                guard let refcon else { return Unmanaged.passUnretained(event) }
                let monitor = Unmanaged<HotkeyMonitor>.fromOpaque(refcon).takeUnretainedValue()
                return monitor.handleButton(type: type, event: event) ? nil : Unmanaged.passUnretained(event)
            }
        ) else {
            AppLog.info("hotkey", "no event tap for mouse buttons")
            return
        }
        buttonTap = tap
        tap.enable(false)
        updateButtonListening()
    }

    private var isButtonWanted: Bool { shortcuts.usesMouse || mouseRecorder != nil }

    /// Also while a button whose press was swallowed is still down: the app in front would get its release alone, which
    /// takes a browser back.
    private var hearsButtons: Bool { isButtonWanted || !swallowedButtons.isEmpty }

    /// Listens to the mouse's buttons, the system's and Logitech's own, exactly while one is a shortcut or is being recorded.
    private func updateButtonListening() {
        let wanted = isButtonWanted
        let hears = hearsButtons
        if let buttonTap, buttonTap.isEnabled != hears { buttonTap.enable(hears) }
        // The releases of any held now go by unseen; none of them holds anything.
        if !hears { _ = buttons.lost(.system) }
        if wanted, LogitechMouse.shared.onButton == nil {
            LogitechMouse.shared.onButton = { [weak self] code, down, time in
                _ = self?.mouseButton(code, down: down, from: .logitech,
                                      flags: CGEventSource.flagsState(.combinedSessionState), at: time)
            }
        }
        LogitechMouse.shared.isWanted = wanted
    }

    /// As `checkTap` does for the keys: a tap of the mouse's that macOS turned off without a word goes back on. Returns
    /// false when one that's wanted stays off.
    private func areSideTapsOn(after: String) -> Bool {
        if let mouseTap, !suppressedModifiers.isEmpty {
            updateMouseTap()
            if !mouseTap.isEnabled { return false }
        }
        guard let buttonTap, hearsButtons, !buttonTap.isEnabled else { return true }
        buttonTap.enable(true)
        guard buttonTap.isEnabled else { return false }
        AppLog.info("hotkey", "mouse button tap was off without notice" + after + ", re-enabled")
        resyncButtons()
        return true
    }

    /// Returns true when the event should be swallowed.
    private func handleButton(type: CGEventType, event: CGEvent) -> Bool {
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
            // Turning it off here says so too.
            if hearsButtons, turnBackOn(buttonTap, why: "the mouse buttons' tap was turned off") { resyncButtons() }
            return false
        }
        guard event.getIntegerValueField(.eventSourceUserData) != TextInserter.eventSignature,
              let code = MouseButton.code(number: Int(event.getIntegerValueField(.mouseEventButtonNumber)) + 1) else { return false }
        if type == .otherMouseDragged {
            // The app never saw the button go down: to it, the pointer only moves.
            if swallowedButtons.contains(code) { event.type = .mouseMoved }
            return false
        }
        return mouseButton(code, down: type == .otherMouseDown, from: .system, flags: event.flags, at: Self.time(of: event))
    }

    /// A mouse button went down or up. Returns whether its event, when it has one, should be swallowed.
    private func mouseButton(_ code: Int64, down: Bool, from source: MouseButtonTracker.Source, flags: CGEventFlags,
                             at time: TimeInterval) -> Bool {
        let outcome = buttons.note(code, down: down, from: source, at: time)
        guard down else {
            if outcome == .release { letGo(of: code, at: time) }
            guard source == .system, swallowedButtons.remove(code) != nil else { return false }
            if swallowedButtons.isEmpty { updateButtonListening() }
            return true
        }
        if let mouseRecorder {
            if source == .system { swallowedButtons.insert(code) }
            if outcome == .press { DispatchQueue.main.async { mouseRecorder(code, flags) } }
            return true
        }
        if isSuspended { return false }
        let modifiers = CGEventFlags(rawValue: suppressedModifiers.strip(flags.rawValue)).intersection(Hotkey.comboModifiers)
        guard let action = shortcuts.action(keyCode: code, modifiers: modifiers.rawValue) else { return false }
        if source == .system { swallowedButtons.insert(code) }
        if outcome == .press { perform(action, key: code, at: time) }
        return true
    }

    /// While the buttons' tap was off a release may have gone by: a button that's up by now gets it.
    private func resyncButtons() {
        for code in buttons.held(by: .system) {
            guard let number = MouseButton.number(of: code), let button = CGMouseButton(rawValue: UInt32(number - 1)),
                  !CGEventSource.buttonState(.hidSystemState, button: button) else { continue }
            _ = mouseButton(code, down: false, from: .system, flags: [], at: ProcessInfo.processInfo.systemUptime)
        }
    }

    /// The auto-repeats and release of a key whose press was swallowed, and the release of a suppressed modifier: true
    /// (swallowed). nil for any other event, including a new press of a suppressed modifier, whose last release went by
    /// while the tap was off: it's no longer suppressed, and is read as any press.
    private func restOfSwallowedPress(type: CGEventType, keyCode: Int64, event: CGEvent) -> Bool? {
        switch type {
        case .flagsChanged:
            guard suppressedModifiers.contains(keyCode) else { return nil }
            suppressedModifiers.remove(keyCode)
            updateMouseTap()
            return Hotkey(keyCode: keyCode, isModifierOnly: true).isHeld(in: event.flags) ? nil : true
        case .keyDown:
            guard event.getIntegerValueField(.keyboardEventAutorepeat) != 0 else { return nil }
            if keyCode == 53, escapeSwallowed { return true }
            return swallowedKeys.contains(keyCode) ? true : nil
        case .keyUp:
            if keyCode == 53, escapeSwallowed {
                escapeSwallowed = false
                return true
            }
            // The key-combination hotkey's own release is read below.
            if !hotkey.isModifierOnly, keyCode == hotkey.keyCode, isDown { return nil }
            return swallowedKeys.remove(keyCode) != nil ? true : nil
        default:
            return nil
        }
    }

    /// A modifier registered as a mode chord (Shift, for translation) went down or up. Pressed while the hotkey is held,
    /// it switches the recording's mode, and its press and release are kept from the focused app, where Shift on its own
    /// would switch a Chinese or Japanese input method between its own letters and English; until it's let go, it's
    /// suppressed from the flags of everything else (see `suppressedModifiers`). Otherwise it's an ordinary modifier. Its
    /// own side's flag says which way it went (see `Hotkey.isHeld`); a suppressed one's release was read above.
    private func handleModifierChord(_ keyCode: Int64, event: CGEvent) -> Bool {
        guard isDictationHeld, Hotkey(keyCode: keyCode, isModifierOnly: true).isHeld(in: event.flags) else { return false }
        HotkeyLog.debug("chord key (code \(keyCode)) with \(hotkey.displayName) · \(HotkeyLog.describe(event))")
        AppLog.info("hotkey", "chord key \(keyCode)")
        fire(onOtherKey, key: keyCode, at: Self.time(of: event))
        suppressedModifiers.insert(keyCode)
        updateMouseTap()
        return true
    }

    /// Ask's key, a modifier on its own (WO-105), went down or up: held like a modifier-only hotkey, its press starts a
    /// question and its release ends it. Let through to the focused app, as a modifier-only hotkey is. Its own side's
    /// flag says which way it went (see `Hotkey.isHeld`).
    private func handleAskModifier(_ keyCode: Int64, event: CGEvent) {
        let down = Hotkey(keyCode: keyCode, isModifierOnly: true).isHeld(in: event.flags)
        if down, askHeldKey == nil {
            askHeldKey = keyCode
            HotkeyLog.debug("ask key down · \(HotkeyLog.describe(event))")
            AppLog.info("hotkey", "ask press")
            fire(onAskPress, at: Self.time(of: event), step: "shortcut.ask.press")
        } else if !down, askHeldKey == keyCode {
            askHeldKey = nil
            HotkeyLog.debug("ask key up")
            AppLog.info("hotkey", "ask release")
            fire(onAskRelease, at: Self.time(of: event), step: "shortcut.ask.release")
        }
    }

    /// A custom mode's key, a modifier on its own (WO-124), went down or up: read as Ask's is (see `handleAskModifier`).
    private func handleModeModifier(_ slot: Int, _ keyCode: Int64, event: CGEvent) {
        let down = Hotkey(keyCode: keyCode, isModifierOnly: true).isHeld(in: event.flags)
        if down, modeHeld == nil {
            modeHeld = (slot: slot, key: keyCode)
            AppLog.info("hotkey", "mode \(slot) press")
            fire(onModePress, slot: slot, at: Self.time(of: event), step: "shortcut.mode.press")
        } else if !down, let held = modeHeld, held.key == keyCode {
            modeHeld = nil
            AppLog.info("hotkey", "mode \(held.slot) release")
            fire(onModeRelease, slot: held.slot, at: Self.time(of: event), step: "shortcut.mode.release")
        }
    }

    /// While the tap was off its events were lost, the hotkey's release among them: a hotkey still marked down that no
    /// longer is gets its release now, or the recording would go on as if the key were held. Swallowed presses let go of
    /// meanwhile are forgotten, and a suppressed modifier no longer held is no longer cleared from what goes through.
    private func resyncAfterOutage() {
        suppressedModifiers.keepHeld(in: CGEventSource.flagsState(.hidSystemState).rawValue)
        updateMouseTap()
        swallowedKeys = swallowedKeys.filter { CGEventSource.keyState(.hidSystemState, key: CGKeyCode($0)) }
        if escapeSwallowed, !CGEventSource.keyState(.hidSystemState, key: 53) { escapeSwallowed = false }
        // A mouse button's release comes from elsewhere (see `resyncButtons`).
        if let held = dictateHeldKey, !MouseButton.isMouse(held), !CGEventSource.keyState(.hidSystemState, key: CGKeyCode(held)) {
            letGo(of: held, at: ProcessInfo.processInfo.systemUptime)
        }
        if let held = askHeldKey, !MouseButton.isMouse(held), !CGEventSource.keyState(.hidSystemState, key: CGKeyCode(held)) {
            askHeldKey = nil
            AppLog.info("hotkey", "ask release missed while the tap was off, released now")
            fire(onAskRelease, at: ProcessInfo.processInfo.systemUptime, step: "shortcut.ask.release")
        }
        if let held = modeHeld, !MouseButton.isMouse(held.key), !CGEventSource.keyState(.hidSystemState, key: CGKeyCode(held.key)) {
            modeHeld = nil
            AppLog.info("hotkey", "mode release missed while the tap was off, released now")
            fire(onModeRelease, slot: held.slot, at: ProcessInfo.processInfo.systemUptime, step: "shortcut.mode.release")
        }
        guard isDown, !isSuspended else { return }
        let held = hotkey.isModifierOnly
            ? hotkey.isHeld(in: CGEventSource.flagsState(.hidSystemState))
            : CGEventSource.keyState(.hidSystemState, key: CGKeyCode(hotkey.keyCode))
        guard !held else { return }
        isDown = false
        HotkeyLog.debug("\(hotkey.displayName) was released while the tap was off — released now")
        AppLog.info("hotkey", "release missed while the tap was off, released now")
        fireRelease(at: ProcessInfo.processInfo.systemUptime, by: .hotkey)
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

    /// When the key event happened, on the `ProcessInfo.systemUptime` clock (NSEvent converts the event's stamp).
    private static func time(of event: CGEvent) -> TimeInterval {
        HotkeyPress.eventTime(NSEvent(cgEvent: event)?.timestamp ?? 0, now: ProcessInfo.processInfo.systemUptime)
    }

    // The callbacks run on the main thread a moment after the tap returns, each marked as the main thread's step (see
    // `AppLog.step`): a press that hangs the app (starting the microphone, say) is named by the hang watch.

    private func fire(_ callback: (() -> Void)?, step: String) {
        DispatchQueue.main.async { AppLog.during(step) { callback?() } }
    }

    /// The press of the hotkey, or of the other way to dictate, and once the session has had it, that it has. Nothing while
    /// the other one is held: one press at a time.
    private func firePress(at time: TimeInterval, by key: Presser) {
        guard presser == nil else {
            AppLog.info("hotkey", "ignored: already held the other way")
            return
        }
        presser = key
        pressedAt = time
        pressWaits = true
        fire(onPress, at: time, step: "hotkey.press")
        DispatchQueue.main.async { self.pressWaits = false }
    }

    private func fireRelease(at time: TimeInterval, by key: Presser) {
        guard presser == key else { return }
        presser = nil
        fire(onRelease, at: time, step: "hotkey.release")
    }

    private func fire(_ callback: ((TimeInterval) -> Void)?, at time: TimeInterval, step: String) {
        DispatchQueue.main.async { AppLog.during(step) { callback?(time) } }
    }

    private func fire(_ callback: ((Int64, TimeInterval) -> Void)?, key: Int64, at time: TimeInterval) {
        DispatchQueue.main.async { AppLog.during("hotkey.other-key") { callback?(key, time) } }
    }

    private func fire(_ callback: ((Int, TimeInterval) -> Void)?, slot: Int, at time: TimeInterval, step: String) {
        DispatchQueue.main.async { AppLog.during(step) { callback?(slot, time) } }
    }

    private func fire(_ callback: ((ShortcutAction) -> Void)?, _ action: ShortcutAction) {
        DispatchQueue.main.async { AppLog.during("shortcut." + action.rawValue) { callback?(action) } }
    }
}

/// An active event tap of this login session, heard on the main run loop, with its source, so it can be taken down whole.
private struct EventTap {
    private let port: CFMachPort
    private let source: CFRunLoopSource?

    /// nil when macOS doesn't let the app have one.
    init?(_ types: [CGEventType], refcon: UnsafeMutableRawPointer, callback: CGEventTapCallBack) {
        guard let port = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .headInsertEventTap, options: .defaultTap,
                                           eventsOfInterest: types.reduce(CGEventMask(0)) { $0 | (1 << $1.rawValue) },
                                           callback: callback, userInfo: refcon) else { return nil }
        self.port = port
        source = CFMachPortCreateRunLoopSource(kCFAllocatorDefault, port, 0)
        CFRunLoopAddSource(CFRunLoopGetMain(), source, .commonModes)
    }

    var isEnabled: Bool { CGEvent.tapIsEnabled(tap: port) }

    func enable(_ on: Bool) { CGEvent.tapEnable(tap: port, enable: on) }

    func remove() {
        enable(false)
        CFRunLoopRemoveSource(CFRunLoopGetMain(), source, .commonModes)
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
