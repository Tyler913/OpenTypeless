import Foundation

/// macOS's modifier keys by key code, and the flags (raw `CGEventFlags`) that say they're down.
public enum MacModifiers {
    public static let shift: UInt64 = 0x20000
    public static let control: UInt64 = 0x40000
    public static let option: UInt64 = 0x80000
    public static let command: UInt64 = 0x100000
    public static let fn: UInt64 = 0x800000
    /// Those shortcuts are made of.
    public static let combo = shift | control | option | command

    /// keyCode → the flag it toggles, for keys usable on their own.
    public static let keys: [Int64: UInt64] = {
        var keys = SuppressedModifiers.sides.mapValues(\.shared)
        keys[63] = fn
        return keys
    }()

    /// Whether the modifier `keyCode` itself is down in `flags`. The shared ⌘ flag stays on while the other ⌘ is held, so
    /// with Right ⌘ as the hotkey and Left ⌘ down, letting go of Right ⌘ would go unseen: the side's own bit tells. Keys
    /// posted by software sometimes carry only the shared flag; then that is all there is to go by.
    public static func isHeld(_ keyCode: Int64, in flags: UInt64) -> Bool {
        let flag = keys[keyCode] ?? 0
        guard flags & flag == flag else { return false }
        guard let side = SuppressedModifiers.sides[keyCode] else { return true } // Fn has no sides
        return flags & side.own != 0 || flags & (side.own | side.other) == 0
    }
}

/// A key's event as the event tap hears it.
public struct KeyEvent: Equatable, Sendable {
    public enum Kind: Sendable {
        case down
        case up
        /// A modifier went down or up; the flags say which.
        case modifier
    }

    public var kind: Kind
    public var key: Int64
    /// Raw `CGEventFlags`.
    public var flags: UInt64
    public var isRepeat: Bool
    /// The event's own time (see `HotkeyPress.eventTime`).
    public var at: TimeInterval

    public init(_ kind: Kind, _ key: Int64, flags: UInt64 = 0, isRepeat: Bool = false, at: TimeInterval) {
        self.kind = kind
        self.key = key
        self.flags = flags
        self.isRepeat = isRepeat
        self.at = at
    }
}

/// What the app is told of the keys and the mouse's buttons, each with the event's own time.
public enum HotkeyEvent: Equatable, Sendable {
    case press(TimeInterval)
    case release(TimeInterval)
    case otherKey(Int64, TimeInterval)
    case escape
    case sendKey
    case action(ShortcutAction)
    case askPress(TimeInterval)
    case askRelease(TimeInterval)
    case askOtherKey(TimeInterval)
    case modePress(Int, TimeInterval)
    case modeRelease(Int, TimeInterval)
    case modeOtherKey(Int, TimeInterval)
    case modeDigit(Int, TimeInterval)
    /// A mouse button while a shortcut is being recorded, with the flags it came with.
    case recorded(Int64, flags: UInt64)
}

/// Reads the keyboard's and the mouse buttons' events for the hotkey and the shortcuts: which are kept from the app in
/// front, and what the app is told. Pure, without a clock or a system call of its own, so that it can run on the event
/// taps' thread and never has to ask the main thread anything (`HotkeyDesk` holds it, behind a lock).
///
/// It knows two things. What's held is its own: every event changes it at once, in the order they come. What the session
/// is doing is the main thread's, which publishes each change here and may be late with it while it's busy; so what the
/// app was told and hasn't taken in yet (`waiting`) counts as well, where the answer can't wait for it.
public struct HotkeyReader {
    // MARK: What the main thread publishes

    /// The dictation key.
    public var hotkey = KeyChord(keyCode: 63, isModifierOnly: true) {
        didSet { forgetHotkey(oldValue) }
    }

    /// The shortcuts of actions besides dictating. Their keys are always kept from the focused app, whatever the session
    /// makes of them.
    public var shortcuts = ShortcutMap() {
        didSet { settleButtons() }
    }

    /// Keys that switch the recording's mode while the hotkey is held (see `ModeChords`); kept from the focused app then.
    public var modeChordKeys: Set<Int64> = []

    /// Whether 0 to 6 pick a mode while a dictation runs (`ModeDigits.offered`).
    public var modeDigitsOffered = false

    /// What the dictation is doing (`DictationSession.digitRun`).
    public var dictationRun: ModeDigits.Run = .idle

    /// Esc stops something that shows, and is kept from the focused app.
    public var swallowsEscape = false

    /// The "Finish and send" key as it's set, and while a dictation is recording (off otherwise).
    public var sendKey: SendKey = .off
    public var recordingSendKey: SendKey = .off

    /// A new shortcut is being recorded: the hotkey and the shortcuts do nothing.
    public var isSuspended = false {
        didSet { forgetHotkey(hotkey) }
    }

    /// The mouse's buttons are being recorded as well: told of, and kept from the focused app.
    public var recordsButtons = false {
        didSet { settleButtons() }
    }

    // MARK: What's held

    private var isDown = false
    /// The key or mouse button of the second way to dictate (`ShortcutAction.dictate`) while it's held.
    private var dictateHeldKey: Int64?
    /// Which of the two pressed what the session was last told of: the other one, pressed meanwhile, is nothing new, and
    /// only the same one's release ends it.
    private enum Presser { case hotkey, dictate, former }
    private var presser: Presser?
    /// The key of a hotkey that was changed or switched off while it was held: its release still ends what its press began.
    private var formerKey: Int64?
    /// When the hotkey last went down.
    private var pressedAt: TimeInterval = 0
    /// An Esc key-down was swallowed: its auto-repeats and its key-up are swallowed too, even once the dictation has
    /// ended, so the focused app never sees half a key press.
    private var escapeSwallowed = false
    /// Keys whose key-down was swallowed: their auto-repeats and key-up go too.
    private var swallowedKeys: Set<Int64> = []
    /// The key of the Ask shortcut while it's held: its release ends the question's recording.
    private var askHeldKey: Int64?
    /// The slot and key of a custom mode's shortcut while it's held: its release ends the recording.
    private var modeHeld: (slot: Int, key: Int64)?
    /// Modifiers whose press was swallowed as a mode chord: their release goes too, and until then they're taken out of
    /// the flags of every event let through, mouse events included.
    private var suppressedModifiers = SuppressedModifiers()
    private var buttons = MouseButtonTracker()
    /// Buttons whose press was swallowed: their release goes too.
    private var swallowedButtons: Set<Int64> = []

    /// How many key-downs (auto-repeats too) went through to the focused app.
    public private(set) var keysLetThrough = 0

    // MARK: What the app is told

    /// Something the app is told, by a number of its own.
    public struct Told: Equatable, Sendable {
        public let number: Int
        public let event: HotkeyEvent
        /// Once the session has it, no dictation is being recorded any more.
        let endsRecording: Bool
    }

    /// Told and not taken in yet, oldest first: the main thread may be busy.
    public private(set) var waiting: [Told] = []
    private var lastNumber = 0
    /// New since `takeNew`, to be passed on in this order.
    private var fresh: [Told] = []
    /// Lines for the log since `takeNotes`: names and states, never which other key was typed.
    private var notes: [String] = []

    public init() {}

    public mutating func takeNew() -> [Told] {
        guard !fresh.isEmpty else { return [] }
        defer { fresh = [] }
        return fresh
    }

    public mutating func takeNotes() -> [String] {
        guard !notes.isEmpty else { return [] }
        defer { notes = [] }
        return notes
    }

    /// The app took it in.
    public mutating func had(_ told: Told) { waiting.removeAll { $0.number == told.number } }

    private mutating func tell(_ event: HotkeyEvent, endsRecording: Bool = false) {
        lastNumber += 1
        let told = Told(number: lastNumber, event: event, endsRecording: endsRecording)
        waiting.append(told)
        fresh.append(told)
    }

    private mutating func note(_ line: String) { notes.append(line) }

    private var waitingPresses: Int {
        waiting.reduce(0) { if case .press = $1.event { return $0 + 1 } else { return $0 } }
    }

    /// Esc is the app's that started something, from the press on: a microphone may take a second to open.
    private var keepsEscape: Bool {
        swallowsEscape || waiting.contains {
            switch $0.event {
            case .press, .askPress, .modePress: return true
            default: return false
            }
        }
    }

    /// The send key as it stands once the session has taken in what it was told: on from the press that starts a
    /// dictation, and off from what ends one, or a Return just after would be kept from the app for nothing.
    private var sendKeyNow: SendKey {
        if waiting.contains(where: \.endsRecording) { return .off }
        if recordingSendKey != .off { return recordingSendKey }
        return dictationRun == .idle && waitingPresses == 1 ? sendKey : .off
    }

    // MARK: The taps

    /// Mouse events have to be cleared of a suppressed modifier: there's nothing to do with them otherwise.
    public var wantsMouse: Bool { !suppressedModifiers.isEmpty }

    /// The mouse's buttons are listened to: while one is a shortcut or is being recorded, and while one whose press was
    /// swallowed is still down: the app in front would get its release alone, which takes a browser back.
    public var wantsButtons: Bool { shortcuts.usesMouse || recordsButtons || !swallowedButtons.isEmpty }

    /// The flags of an event let through, without the suppressed modifiers; nil when they stay as they are.
    public func flags(_ flags: UInt64) -> UInt64? {
        suppressedModifiers.isEmpty ? nil : suppressedModifiers.strip(flags)
    }

    /// Nothing listens to the buttons any more: the releases of any held now go by unseen; none of them holds anything.
    private mutating func settleButtons() {
        if !wantsButtons { _ = buttons.lost(.system) }
    }

    // MARK: Keys

    /// Returns true when the event should be swallowed. `isKeyDown`: whether the system has a key down now.
    public mutating func key(_ event: KeyEvent, isKeyDown: (Int64) -> Bool) -> Bool {
        let swallowed = read(event, isKeyDown: isKeyDown)
        if !swallowed, event.kind == .down { keysLetThrough &+= 1 }
        return swallowed
    }

    private mutating func read(_ event: KeyEvent, isKeyDown: (Int64) -> Bool) -> Bool {
        let key = event.key
        // What a key holds ends as it's let go of, whatever else happened meanwhile: a shortcut being recorded, the
        // shortcuts changed, another key held. (Its key-up is swallowed below as the rest of its press.)
        if event.kind == .up || event.kind == .modifier && !MacModifiers.isHeld(key, in: event.flags) { letGo(of: key, at: event.at) }
        // First of all: whatever changed since a press was swallowed (a shortcut being recorded, the hotkey or the mode
        // chords changed in Settings), the rest of it is swallowed too, or the focused app gets half a key press.
        if let swallowed = restOfSwallowedPress(event) { return swallowed }
        if isSuspended {
            if event.kind == .down, keepsFromApp(event) { return true }
            if event.kind == .modifier, key == hotkey.keyCode { note("ignored: recording a new shortcut") }
            return false
        }
        switch event.kind {
        case .modifier: return readModifier(event)
        case .down: return readDown(event, isKeyDown: isKeyDown)
        case .up:
            guard !hotkey.isModifierOnly, key == hotkey.keyCode, isDown else { return false }
            isDown = false
            swallowedKeys.remove(key)
            note("release")
            tellRelease(at: event.at, by: .hotkey)
            return true
        }
    }

    private mutating func readModifier(_ event: KeyEvent) -> Bool {
        let key = event.key
        if key != hotkey.keyCode {
            // Ask's key, a modifier on its own (WO-105), between dictations; with the hotkey held it's a mode chord, if
            // it's one, as before.
            let isChord = modeChordKeys.contains(key)
            if key == shortcuts.askModifierKey, !isDictationHeld || !isChord {
                readAskModifier(event)
                return false
            }
            // A custom mode's key, a modifier on its own (WO-124), read as Ask's is.
            if let slot = shortcuts.modeModifierKeys[key], !isDictationHeld || !isChord {
                readModeModifier(slot, event)
                return false
            }
            return isChord && readModifierChord(event)
        }
        guard hotkey.isModifierOnly else { return false }
        let down = MacModifiers.isHeld(key, in: event.flags)
        guard down != isDown else {
            note("ignored: \(down ? "press" : "release") repeated")
            return false
        }
        isDown = down
        note(down ? "press" : "release")
        if down { tellPress(at: event.at, by: .hotkey) } else { tellRelease(at: event.at, by: .hotkey) }
        return false
    }

    private mutating func readDown(_ event: KeyEvent, isKeyDown: (Int64) -> Bool) -> Bool {
        let key = event.key
        let modifiers = event.flags & MacModifiers.combo
        if !hotkey.isModifierOnly, key == hotkey.keyCode, modifiers == hotkey.modifiers & MacModifiers.combo || isDown {
            if !isDown, !event.isRepeat {
                isDown = true
                // Also swallowed: its key-up, should the hotkey change or recording a new one start first.
                swallowedKeys.insert(key)
                note("press")
                tellPress(at: event.at, by: .hotkey)
            }
            return true
        }
        // A new press: a key-up missed meanwhile (while recording a shortcut, say) mustn't swallow this one's.
        if !event.isRepeat { swallowedKeys.remove(key) }
        // Before a combination with a modifier-only hotkey below, which could cancel the dictation instead. Not right
        // with the hotkey, though: Fn+Return, say, is left as it was.
        if !event.isRepeat,
           sendKeyNow.matches(keyCode: key, modifiers: modifiers, hotkeyModifiers: heldModifiers, codes: Self.sendKeyCodes),
           !(isDictationHeld && SendKey.isCombination(hotkeyPressedAt: pressedAt, at: event.at)) {
            note("send key")
            tell(.sendKey)
            swallowedKeys.insert(key)
            return true
        }
        // Another mode for the running dictation (WO-207). Before a combination with the hotkey, which would cancel it, and
        // an action's shortcut on the same keys, which does nothing while a dictation runs. A new press only: the focused
        // app has seen a repeating one go down, and must see it come up.
        if !event.isRepeat, let digit = ModeDigits.keys[key], takesModeDigit(event, isKeyDown: isKeyDown) {
            note("mode digit \(digit)")
            tell(.modeDigit(digit, event.at))
            swallowedKeys.insert(key)
            return true
        }
        // Ask's key, a modifier on its own, held with its flag on this key: a combination with it, not a question.
        if !event.isRepeat, let held = askHeldKey, held != key, hasFlag(of: held, event) {
            note("other key with Ask's key held")
            tell(.askOtherKey(event.at))
        }
        if !event.isRepeat, let held = modeHeld, held.key != key, hasFlag(of: held.key, event) {
            note("other key with mode \(held.slot)'s key held")
            tell(.modeOtherKey(held.slot, event.at))
        }
        if key == Self.escape {
            if event.isRepeat { return false } // one swallowed went above
            // Only while a dictation is under way: every Esc typed otherwise isn't worth a line.
            escapeSwallowed = keepsEscape
            if escapeSwallowed { note("escape") }
            tell(.escape, endsRecording: escapeSwallowed)
            return escapeSwallowed || keepsFromApp(event)
        } else if isDown, hotkey.isModifierOnly {
            // A real combo (Fn+F1, right ⌘+Tab…) carries the hotkey's modifier flag on the key event.
            // Keys injected by other apps at the same moment — e.g. Logi Options+ sending its own
            // shortcut for the mouse button that MasterKey turns into Fn — don't, and must not cancel.
            let flag = MacModifiers.keys[hotkey.keyCode] ?? 0
            if event.flags & flag == flag {
                note("other key with the hotkey held")
                tell(.otherKey(key, event.at))
                if modeChordKeys.contains(key) {
                    swallowedKeys.insert(key)
                    return true
                }
            } else {
                note("ignored: a key without the hotkey's flag (sent by another app)")
            }
        } else if isDictationHeld, modeChordKeys.contains(key), !event.isRepeat {
            // A key-combination hotkey, or a mouse button, held: other keys are left alone, as they always were, but a chord counts.
            note("chord key \(key)")
            tell(.otherKey(key, event.at))
            swallowedKeys.insert(key)
            return true
        }
        // After the combo above, which cancels a dictation the shortcut's modifier may have just started.
        // A new press only: ⌘⌥A went through, and ⌘ let go of first leaves ⌥A repeating, whose key-up the app has to see.
        if !event.isRepeat, let action = shortcuts.action(keyCode: key, modifiers: modifiers) {
            perform(action, key: key, at: event.at)
            swallowedKeys.insert(key)
            return true
        }
        // Reported above when it makes a combination (which cancels the dictation), but not let through either.
        return keepsFromApp(event)
    }

    private static let escape: Int64 = 53
    /// Return (36) and the keypad's Enter (76, also Fn+Return on a laptop).
    public static let sendKeyCodes = SendKeyCodes(returnKeys: [36, 76], shift: MacModifiers.shift, command: MacModifiers.command)

    private func hasFlag(of modifier: Int64, _ event: KeyEvent) -> Bool {
        MacModifiers.keys[modifier].map { event.flags & $0 == $0 } ?? false
    }

    /// Whether a digit going down is the dictation's (WO-207, see `ModeDigits.takes`). With a modifier as the hotkey it
    /// carries that modifier's flag, unless another app sent it.
    private func takesModeDigit(_ event: KeyEvent, isKeyDown: (Int64) -> Bool) -> Bool {
        let isStarting = waitingPresses > 0
        // Between dictations, nothing more is asked of the system.
        guard modeDigitsOffered, dictationRun != .idle || isStarting else { return false }
        var held = isDown
        if isDown, hotkey.isModifierOnly {
            guard MacModifiers.isHeld(hotkey.keyCode, in: event.flags) else { return false }
        } else if isDown {
            // Its release may have been missed: a digit typed on its own is the app's.
            held = isKeyDown(hotkey.keyCode)
        }
        let byHotkey = held
        if dictateHeldKey != nil { held = true }
        let press = ModeDigits.Press(run: dictationRun, isStarting: isStarting, keyHeld: held, heldFor: event.at - pressedAt,
                                     keyIsFree: !byHotkey || !hotkey.isModifierOnly || MacModifiers.keys[hotkey.keyCode] == MacModifiers.fn,
                                     modifiers: suppressedModifiers.strip(event.flags) & MacModifiers.combo,
                                     keyModifiers: byHotkey ? hotkeyModifiers : heldModifiers,
                                     handsFreeModifiers: ModeDigits.handsFreeModifiers(hotkey.modifiers, isModifierOnly: hotkey.isModifierOnly,
                                                                                       shift: MacModifiers.shift))
        return ModeDigits.takes(press, offered: modeDigitsOffered)
    }

    /// A key going down while a suppressed modifier is held: swallowed, its repeats and release with it, since it would
    /// reach the app without that modifier's flags, as another shortcut (see `HotkeyPress.keepsFromApp`).
    private mutating func keepsFromApp(_ event: KeyEvent) -> Bool {
        guard HotkeyPress.keepsFromApp(event.key, isRepeat: event.isRepeat, isModifier: MacModifiers.keys[event.key] != nil,
                                       chordKeys: modeChordKeys, chordModifierSwallowed: !suppressedModifiers.isEmpty) else { return false }
        swallowedKeys.insert(event.key)
        return true
    }

    /// The auto-repeats and release of a key whose press was swallowed, and the release of a suppressed modifier: true
    /// (swallowed). nil for any other event, including a new press of a suppressed modifier, whose last release went by
    /// while the tap was off: it's no longer suppressed, and is read as any press.
    private mutating func restOfSwallowedPress(_ event: KeyEvent) -> Bool? {
        let key = event.key
        switch event.kind {
        case .modifier:
            guard suppressedModifiers.contains(key) else { return nil }
            suppressedModifiers.remove(key)
            return MacModifiers.isHeld(key, in: event.flags) ? nil : true
        case .down:
            guard event.isRepeat else { return nil }
            if key == Self.escape, escapeSwallowed { return true }
            return swallowedKeys.contains(key) ? true : nil
        case .up:
            if key == Self.escape, escapeSwallowed {
                escapeSwallowed = false
                return true
            }
            // The key-combination hotkey's own release is read afterwards.
            if !hotkey.isModifierOnly, key == hotkey.keyCode, isDown { return nil }
            return swallowedKeys.remove(key) != nil ? true : nil
        }
    }

    // MARK: Modifiers

    /// A modifier registered as a mode chord (Shift, for translation) went down or up. Pressed while the hotkey is held,
    /// it switches the recording's mode, and its press and release are kept from the focused app, where Shift on its own
    /// would switch a Chinese or Japanese input method between its own letters and English; until it's let go, it's
    /// suppressed from the flags of everything else (see `suppressedModifiers`). Otherwise it's an ordinary modifier. Its
    /// own side's flag says which way it went; a suppressed one's release was read before.
    private mutating func readModifierChord(_ event: KeyEvent) -> Bool {
        guard isDictationHeld, MacModifiers.isHeld(event.key, in: event.flags) else { return false }
        note("chord key \(event.key)")
        tell(.otherKey(event.key, event.at))
        suppressedModifiers.insert(event.key)
        return true
    }

    /// Ask's key, a modifier on its own (WO-105), went down or up: held like a modifier-only hotkey, its press starts a
    /// question and its release, read before (`letGo`), ends it. Let through to the focused app, as a modifier-only hotkey is.
    private mutating func readAskModifier(_ event: KeyEvent) {
        guard MacModifiers.isHeld(event.key, in: event.flags), isFree(askHeldKey, for: event.key, at: event.at) else { return }
        askHeldKey = event.key
        note("ask press")
        tell(.askPress(event.at))
    }

    /// A custom mode's key, a modifier on its own (WO-124), went down or up: read as Ask's is.
    private mutating func readModeModifier(_ slot: Int, _ event: KeyEvent) {
        guard MacModifiers.isHeld(event.key, in: event.flags), isFree(modeHeld?.key, for: event.key, at: event.at) else { return }
        modeHeld = (slot: slot, key: event.key)
        note("mode \(slot) press")
        tell(.modePress(slot, event.at))
    }

    // MARK: What's held

    /// A shortcut's key or mouse button went down: what's held (dictating, a question, a mode) starts, and its release is
    /// followed too; anything else is carried out.
    private mutating func perform(_ action: ShortcutAction, key: Int64, at time: TimeInterval) {
        note("shortcut \(action.rawValue)" + (MouseButton.isMouse(key) ? " (mouse)" : ""))
        if action == .dictate {
            guard isFree(dictateHeldKey, for: key, at: time) else { return }
            dictateHeldKey = key
            tellPress(at: time, by: .dictate)
        } else if action == .ask {
            guard isFree(askHeldKey, for: key, at: time) else { return }
            askHeldKey = key
            tell(.askPress(time))
        } else if let slot = action.customSlot {
            guard isFree(modeHeld?.key, for: key, at: time) else { return }
            modeHeld = (slot: slot, key: key)
            tell(.modePress(slot, time))
        } else {
            tell(.action(action))
        }
    }

    /// Whether `key` may hold what `held` holds so far. One press at a time, as with the hotkey: followed instead of the
    /// first, its release would be told and the first's wouldn't, and the recording would go on (one mode's key pressed
    /// with another's held, or a shortcut changed while it's held). Once that recording is over (Esc), `held` makes way.
    private mutating func isFree(_ held: Int64?, for key: Int64, at time: TimeInterval) -> Bool {
        guard let held, held != key else { return true }
        guard dictationRun == .idle, waiting.isEmpty else {
            note("ignored: another key is held for the same")
            return false
        }
        letGo(of: held, at: time)
        return true
    }

    /// A key or mouse button was let go of: what it holds, if anything, ends.
    private mutating func letGo(of key: Int64, at time: TimeInterval) {
        if formerKey == key {
            formerKey = nil
            note("release of the hotkey as it was")
            tellRelease(at: time, by: .former)
        }
        if dictateHeldKey == key {
            dictateHeldKey = nil
            note("dictate release")
            tellRelease(at: time, by: .dictate)
        }
        if askHeldKey == key {
            askHeldKey = nil
            note("ask release")
            tell(.askRelease(time))
        }
        if let held = modeHeld, held.key == key {
            modeHeld = nil
            note("mode \(held.slot) release")
            tell(.modeRelease(held.slot, time), endsRecording: true)
        }
    }

    /// The press of the hotkey, or of the other way to dictate. Nothing while the other one is held: one press at a time.
    private mutating func tellPress(at time: TimeInterval, by key: Presser) {
        guard presser == nil else { return note("ignored: already held the other way") }
        presser = key
        pressedAt = time
        tell(.press(time), endsRecording: dictationRun == .handsFree)
    }

    private mutating func tellRelease(at time: TimeInterval, by key: Presser) {
        guard presser == key else { return }
        presser = nil
        tell(.release(time), endsRecording: !HotkeyPress.isTap(pressedAt: pressedAt, releasedAt: time))
    }

    /// The dictation key, or the other way to dictate, is held.
    private var isDictationHeld: Bool { isDown || dictateHeldKey != nil }

    /// The modifiers the dictation key brings while it's held: a modifier on its own is one of them (Fn isn't), a
    /// combination brings its own.
    private var hotkeyModifiers: UInt64 {
        (hotkey.isModifierOnly ? MacModifiers.keys[hotkey.keyCode] ?? 0 : hotkey.modifiers) & MacModifiers.combo
    }

    /// The modifiers that come with what's held to dictate.
    private var heldModifiers: UInt64 {
        (isDown ? hotkeyModifiers : 0) | (dictateHeldKey != nil ? shortcuts.chords[.dictate]?.modifiers ?? 0 : 0)
    }

    /// The hotkey is another one, or off while a shortcut is recorded. A press the session hasn't had yet was most likely
    /// meant for what changed it, and isn't told; one that ends a recording is. What the press already began goes on until
    /// its key (`former`'s) is let go of.
    private mutating func forgetHotkey(_ former: KeyChord) {
        isDown = false
        guard presser == .hotkey else { return }
        if let press = waiting.last(where: { if case .press = $0.event { return true } else { return false } }), !press.endsRecording {
            presser = nil
            waiting.removeAll { $0.number == press.number }
            note("press dropped: the shortcut changed before it was read")
        } else {
            presser = .former
            formerKey = former.keyCode
        }
    }

    // MARK: Mouse buttons

    /// A mouse button went down or up. Returns whether its event, when it has one, should be swallowed.
    public mutating func button(_ code: Int64, down: Bool, from source: MouseButtonTracker.Source, flags: UInt64,
                                at time: TimeInterval) -> Bool {
        let outcome = buttons.note(code, down: down, from: source, at: time)
        guard down else {
            if outcome == .release { letGo(of: code, at: time) }
            guard source == .system, swallowedButtons.remove(code) != nil else { return false }
            settleButtons()
            return true
        }
        if recordsButtons {
            if source == .system { swallowedButtons.insert(code) }
            if outcome == .press { tell(.recorded(code, flags: flags)) }
            return true
        }
        if isSuspended { return false }
        let modifiers = suppressedModifiers.strip(flags) & MacModifiers.combo
        guard let action = shortcuts.action(keyCode: code, modifiers: modifiers) else { return false }
        if source == .system { swallowedButtons.insert(code) }
        if outcome == .press { perform(action, key: code, at: time) }
        return true
    }

    /// Whether the app in front never saw the button go down: to it, a drag is only the pointer moving.
    public func isSwallowed(button code: Int64) -> Bool { swallowedButtons.contains(code) }

    // MARK: After an outage

    /// While the keys' tap was off its events were lost, the hotkey's release among them: a hotkey still marked down that no
    /// longer is gets its release now, or the recording would go on as if the key were held. Swallowed presses let go of
    /// meanwhile are forgotten, and a suppressed modifier no longer held is no longer cleared from what goes through.
    /// `flags` and `isKeyDown`: the keyboard as it is now.
    public mutating func keysMissed(flags: UInt64, isKeyDown: (Int64) -> Bool, now: TimeInterval) {
        suppressedModifiers.keepHeld(in: flags)
        swallowedKeys = swallowedKeys.filter(isKeyDown)
        if escapeSwallowed, !isKeyDown(Self.escape) { escapeSwallowed = false }
        // A mouse button's release comes from elsewhere (see `buttonsMissed`).
        for key in [dictateHeldKey, askHeldKey, modeHeld?.key, formerKey].compactMap({ $0 }) where !MouseButton.isMouse(key) && !isKeyDown(key) {
            letGo(of: key, at: now)
        }
        guard isDown, !isSuspended else { return }
        guard !(hotkey.isModifierOnly ? MacModifiers.isHeld(hotkey.keyCode, in: flags) : isKeyDown(hotkey.keyCode)) else { return }
        isDown = false
        note("release missed while the tap was off, released now")
        tellRelease(at: now, by: .hotkey)
    }

    /// While the buttons' tap was off a release may have gone by: a button that's up by now gets it.
    public mutating func buttonsMissed(isButtonDown: (Int) -> Bool, now: TimeInterval) {
        for code in buttons.held(by: .system) {
            guard let number = MouseButton.number(of: code), !isButtonDown(number) else { continue }
            _ = button(code, down: false, from: .system, flags: 0, at: now)
        }
    }

    /// Nothing will tell of a release now: what's held counts as let go of, or a recording would go on as if its key were
    /// still down.
    public mutating func letGoOfEverything(now: TimeInterval) {
        swallowedKeys = []
        swallowedButtons = []
        escapeSwallowed = false
        suppressedModifiers = SuppressedModifiers()
        // A button heard from Logitech's own reports is still followed there.
        for code in buttons.lost(.system) { letGo(of: code, at: now) }
        for key in [dictateHeldKey, askHeldKey, modeHeld?.key, formerKey].compactMap({ $0 }) where !MouseButton.isMouse(key) {
            letGo(of: key, at: now)
        }
        guard isDown else { return }
        isDown = false
        note("released: its key can't be followed any more")
        tellRelease(at: now, by: .hotkey)
    }
}
