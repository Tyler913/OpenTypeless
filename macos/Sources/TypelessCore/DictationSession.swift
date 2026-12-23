import Foundation

/// What a recording is for: plain dictation, a translation (see `TranslationTarget`), or an edit of the text selected
/// in the app in front (see `SelectionCommand`), which the translation and command chords (see `ModeChords`) switch it
/// to while recording; or a question asked by voice (see `AskCommand`), which only the Ask shortcut starts (see
/// `DictationSession.askDown`), and nothing switches a recording to or from; or one of the speaker's own modes (WO-124,
/// see `CustomModes`), which only its key starts (`DictationSession.modeDown`), its slot in `customSlot`.
public enum RecordingMode: String, CaseIterable, Equatable, Sendable {
    case dictation
    case translate
    case command
    case ask
    case custom

    /// Recorded while a key of its own is held, not the dictation key: a question's or a custom mode's. No chord switches
    /// it, and the dictation key's release doesn't end it.
    public var isHeldMode: Bool { self == .ask || self == .custom }
}

/// What the app is to do next about a dictation, as `DictationSession` decides it. The app carries each out with the
/// microphone, the capsule, History and the paste; the session only says which, and in what order.
public enum SessionEffect: Equatable, Sendable {
    /// Open the microphone and start a dictation; the app reports `DictationSession.began` once it is recording
    /// (nothing, when it couldn't start).
    case startRecording
    /// Stop recording and process what was said, or throw it away as an accidental tap
    /// (`DictationSession.isAccidental`).
    case finishRecording
    /// The running recording becomes this mode's, while that mode is still switched on; the app reports
    /// `DictationSession.switched` when it did.
    case switchMode(RecordingMode)
    /// The running recording becomes the speaker's own mode with this `CustomMode.id`, or (nil) plain dictation, picked
    /// with a digit (WO-207, see `ModeDigits`); the app reports `DictationSession.switched`.
    case runMode(String?)
    /// The dictation key was pressed again in a hands-free recording that digits could still go on in (WO-221): it ends as the
    /// key comes up, and the app counts its wait from now (`TranscriptionPipeline.stopPressed`).
    case stopPressed
    /// A digit came with that press: the recording goes on as if it hadn't been.
    case stopTakenBack
    /// Stop without inserting anything: a recording is thrown away, a dictation being processed keeps what was
    /// transcribed, as cancelled. Silently: without "Cancelled" in the capsule.
    case cancel(silently: Bool)
    /// Esc on a long recording: stop and insert nothing, but keep it (see `CancelPolicy`).
    case keepCancelled
    /// The "Paste last dictation" that was waiting has been dropped, and does nothing more.
    case pasteLastDropped
    /// Carry out an action's shortcut.
    case perform(ShortcutAction)

    /// The effect by name, the same on both platforms (`testdata/session-cases.json` and the session log).
    public var name: String {
        switch self {
        case .startRecording: return "startRecording"
        case .finishRecording: return "finishRecording"
        case let .switchMode(mode): return "switchMode:\(mode.rawValue)"
        case let .runMode(id): return "runMode:\(id ?? RecordingMode.dictation.rawValue)"
        case .stopPressed: return "stopPressed"
        case .stopTakenBack: return "stopTakenBack"
        case let .cancel(silently): return silently ? "cancel:silently" : "cancel"
        case .keepCancelled: return "keepCancelled"
        case .pasteLastDropped: return "pasteLastDropped"
        case let .perform(action): return "perform:\(action.rawValue)"
        }
    }
}

/// Where one dictation stands, and what each key, click and system event does to it: the decisions of the app's
/// `SessionController`, without the microphone, the capsule, History or the paste, so both apps make them the same way
/// and `testdata/session-cases.json` can check them.
///
/// The app tells it what happened (`hotkeyDown`, `escape`, `locked`…) and carries out the effects it answers with, in
/// order. What the app alone can know it reports as it happens: that the microphone opened (`began`), that a recording
/// is being processed (`processing`), that the dictation is over (`ended`). Nothing here waits, reads a clock or
/// touches the system: every time and length comes in with the call.
public struct DictationSession: Sendable {
    public enum Phase: String, CaseIterable, Equatable, Sendable {
        case idle
        case recording
        case processing
    }

    public private(set) var phase: Phase = .idle
    /// Which dictation is current: bumped whenever one ends or is cancelled, so work still out for an earlier one (its
    /// paste, its Return, its reset) can tell it's no longer wanted and leaves the next dictation alone.
    public private(set) var generation = 0
    /// When the hotkey went down, by the key event's own time (see `HotkeyPress`).
    public private(set) var pressedAt: TimeInterval?
    public private(set) var handsFree = false
    /// The next recording starts hands-free: a link asked for it (see `startRequested`), and no key will be let go of.
    private var startsHandsFree = false
    /// The next recording is a question (see `askDown`, `askRequested`).
    private var startsAsk = false
    /// The next recording is the custom mode of this slot's (see `modeDown`).
    private var startsCustom: Int?
    /// The slot (1 to 6) of the custom mode the running recording is for (WO-124); nil for any other.
    public private(set) var customSlot: Int?
    /// What the running recording is for; plain dictation at every start.
    public private(set) var mode: RecordingMode = .dictation
    /// The speaker's own mode (`CustomMode.id`) a recording made with the dictation key is finished in: the one the app's
    /// profile runs (WO-135), or the one picked last with a digit (WO-207); nil for the clean-up. `mode` is `dictation`
    /// meanwhile: the key's release ends it as any dictation.
    public private(set) var ownMode: String?
    /// Digits pick modes (`ModeDigits.offered`), and in a hands-free recording they're pressed with the dictation key held
    /// again: its press then ends the recording only as it's let go of, or once it was held for `stopHoldLimit`, and not
    /// when a digit came with it (WO-207).
    public var digitsHoldStop = false
    /// How long the dictation key, held again in a hands-free recording, waits for a digit, in seconds: held longer, it
    /// means stop, and the recording ends without waiting for the release (see `stopHeld`).
    public static let stopHoldLimit: TimeInterval = 1
    /// The dictation key is held again in a hands-free recording, which ends as it's let go of (see `digitsHoldStop`).
    private var stopWaits = false
    /// Counts those presses.
    private var stopPresses = 0
    /// A digit came with it: the recording goes on.
    private var digitCame = false
    /// A press of the dictation key ended the recording, and it hasn't been let go of: a digit with it was meant for the
    /// dictation, and mustn't land in the text (`ModeDigits.Run.ended`).
    private var endedByPress = false
    /// The send key that ended this recording (see `SendKey`): pressed in the app once the text is pasted there, for
    /// this dictation only. Off unless it was pressed.
    public private(set) var sendKey: SendKey = .off
    /// Between the screen locking (or sleep) and unlocking.
    public private(set) var isLocked = false
    /// False when retrying from History, once the screen locked, or when the key was let go of in an app with other
    /// settings: the result goes to the clipboard instead.
    public private(set) var deliversByPaste = true
    /// Why `deliversByPaste` is false, for whether the text is also kept in the Scratchpad (see `ScratchpadCapture`).
    public private(set) var noPasteReason: ScratchpadCapture.Outcome = .fromHistory
    /// The "Paste last dictation" waiting for its keys to be let go, or pasting, by its number. A new dictation, Esc or
    /// the screen locking drops it (nil), and what it still had to do is left undone.
    public private(set) var pendingPasteLast: Int?
    private var pasteLastCount = 0
    /// Second keys that switch the recording's mode while the hotkey is held (see `ModeChords`).
    public var chords = ModeChords<RecordingMode>()

    public init() {}

    // MARK: - What happened

    /// The dictation hotkey went down. Between dictations it starts one, and whoever pressed it is at the keyboard: the
    /// screen is unlocked, whatever notification was missed, and a "Paste last dictation" still waiting gives way. In a
    /// hands-free recording it ends it. Otherwise (held down already, or the last dictation still being processed)
    /// nothing.
    public mutating func hotkeyDown() -> [SessionEffect] {
        endedByPress = false
        switch phase {
        case .idle:
            isLocked = false
            startsHandsFree = false
            startsAsk = false
            startsCustom = nil
            return dropPasteLast() + [.startRecording]
        case .recording where handsFree:
            guard digitsHoldStop, !mode.isHeldMode else {
                endedByPress = true
                return [.finishRecording]
            }
            stopWaits = true
            stopPresses += 1
            digitCame = false
            return [.stopPressed]
        case .recording, .processing:
            return []
        }
    }

    /// The press that waits, in a hands-free recording, for a digit or its release, by its number; nil when none does. The
    /// app reports it with `stopHeld` once it has waited for `stopHoldLimit`.
    public var waitingStop: Int? { stopWaits ? stopPresses : nil }

    /// The dictation key has been held for `stopHoldLimit` since the press `press`: without a digit so far, it means stop.
    /// Nothing when it was let go of meanwhile, or the recording ended some other way.
    public mutating func stopHeld(_ press: Int) -> [SessionEffect] {
        guard phase == .recording, stopWaits, press == stopPresses, !digitCame else { return [] }
        stopWaits = false
        endedByPress = true
        return [.finishRecording]
    }

    /// The dictation hotkey was let go of at `time`: a tap makes the recording hands-free, a hold ends it, and so does
    /// letting go of it when it was held again hands-free (see `digitsHoldStop`). A question's recording goes by the Ask
    /// shortcut's keys instead (see `askUp`). Told at every release, whatever the phase.
    public mutating func hotkeyUp(at time: TimeInterval) -> [SessionEffect] {
        endedByPress = false
        if stopWaits {
            stopWaits = false
            return phase == .recording && !digitCame ? [.finishRecording] : []
        }
        guard phase == .recording, !mode.isHeldMode, !handsFree, let pressedAt else { return [] }
        if HotkeyPress.isTap(pressedAt: pressedAt, releasedAt: time) {
            handsFree = true
            return []
        }
        return [.finishRecording]
    }

    /// Another key went down at `time` while recording: a registered chord switches the recording's mode (not to the
    /// one it has); otherwise, soon after the press, it makes a key combination with the hotkey, which isn't a
    /// dictation.
    public mutating func otherKey(_ keyCode: Int64, at time: TimeInterval) -> [SessionEffect] {
        // A question is asked on its own shortcut, not with the hotkey held: there's no chord, nor a combination with it.
        guard phase == .recording, !mode.isHeldMode, let pressedAt else { return [] }
        // The key held again to end a hands-free recording, and no digit so far: it ends now, before that key does anything
        // in the app in front, as it did when the press itself ended it.
        if stopWaits {
            guard !digitCame else { return [] }
            stopWaits = false
            return [.finishRecording]
        }
        switch chords.otherKey(keyCode, pressedAt: pressedAt, at: time, handsFree: handsFree) {
        case let .switchMode(newMode): return newMode == mode ? [] : [.switchMode(newMode)]
        case .cancel: return [.cancel(silently: true)]
        case .ignore: return []
        }
    }

    /// A digit went down that the keyboard kept for the dictation (WO-207, see `ModeDigits.takes`): the recording becomes
    /// that one's of `modes`, or with 0 plain dictation, whatever it was before. Nothing for the mode it has, for a digit
    /// without a mode that can run, and for a recording on a key of its own.
    public mutating func digitDown(_ digit: Int, modes: [CustomMode]) -> [SessionEffect] {
        guard phase == .recording, !mode.isHeldMode else { return [] }
        var effects: [SessionEffect] = []
        if stopWaits, !digitCame {
            digitCame = true
            effects.append(.stopTakenBack)
        }
        if let pick = ModeDigits.picked(digit, modes: modes), mode != .dictation || pick.id != ownMode {
            effects.append(.runMode(pick.id))
        }
        return effects
    }

    /// What the keyboard is to know about the dictation, for the digits.
    public var digitRun: ModeDigits.Run {
        switch phase {
        case .idle: return endedByPress ? .ended : .idle
        case .processing: return endedByPress ? .ended : .other
        case .recording: return mode.isHeldMode ? .other : handsFree ? .handsFree : .held
        }
    }

    /// A link asked for a dictation (see `AppLink`): between dictations one starts as with the hotkey, hands-free from the
    /// start, since no key will be let go of. Not while the screen is locked, nor while one is under way.
    public mutating func startRequested() -> [SessionEffect] {
        guard phase == .idle, !isLocked else { return [] }
        startsHandsFree = true
        startsAsk = false
        startsCustom = nil
        return dropPasteLast() + [.startRecording]
    }

    // MARK: - Asking by voice

    /// The Ask shortcut went down (see `AskCommand`): it works as the hotkey does, for a question. Between dictations it
    /// starts one, which is a question once it records (see `began`); in a question being recorded hands-free it ends it.
    /// Otherwise nothing: not while a dictation is recorded or processed, whose recording it can't turn into a question.
    public mutating func askDown() -> [SessionEffect] {
        switch phase {
        case .idle:
            isLocked = false
            startsHandsFree = false
            startsAsk = true
            startsCustom = nil
            return dropPasteLast() + [.startRecording]
        case .recording where handsFree && mode == .ask:
            return [.finishRecording]
        case .recording, .processing:
            return []
        }
    }

    /// The Ask shortcut was let go of at `time`: a tap makes the question's recording hands-free, a hold ends it.
    public mutating func askUp(at time: TimeInterval) -> [SessionEffect] {
        guard phase == .recording, mode == .ask, !handsFree, let pressedAt else { return [] }
        if HotkeyPress.isTap(pressedAt: pressedAt, releasedAt: time) {
            handsFree = true
            return []
        }
        return [.finishRecording]
    }

    /// Another key went down at `time` while the Ask shortcut, a modifier on its own (right ⌘…, WO-105), is held: soon
    /// after its press it makes a key combination (right ⌘ + Tab), which isn't a question, and the recording stops as if
    /// it never started, as with the dictation key (`HotkeyPress.isCombo`). Not once the question is recorded hands-free.
    public func askOtherKey(at time: TimeInterval) -> [SessionEffect] {
        guard phase == .recording, mode == .ask, !handsFree, let pressedAt else { return [] }
        return HotkeyPress.isCombo(pressedAt: pressedAt, otherKeyAt: time) ? [.cancel(silently: true)] : []
    }

    /// A question was asked for with no key to let go of (the menu-bar panel's Ask tile): between dictations one starts,
    /// hands-free. Not while the screen is locked, nor while one is under way.
    public mutating func askRequested() -> [SessionEffect] {
        guard phase == .idle, !isLocked else { return [] }
        startsHandsFree = true
        startsAsk = true
        startsCustom = nil
        return dropPasteLast() + [.startRecording]
    }

    // MARK: - The speaker's own modes

    /// The key of the custom mode in `slot` went down (WO-124): as Ask's does, between dictations it starts a recording,
    /// which is that mode's once it records (see `began`). Otherwise nothing: not while anything is recorded or processed.
    /// A custom mode is never hands-free: it's held while speaking, as its release sends it.
    public mutating func modeDown(_ slot: Int) -> [SessionEffect] {
        guard phase == .idle else { return [] }
        isLocked = false
        startsHandsFree = false
        startsAsk = false
        startsCustom = slot
        return dropPasteLast() + [.startRecording]
    }

    /// The key of the custom mode in `slot` was let go of: the recording ends, and goes to the model with the mode's
    /// instruction (one too short is thrown away as an accidental tap, `isAccidental`). Another slot's key, nothing.
    public func modeUp(_ slot: Int) -> [SessionEffect] {
        guard phase == .recording, mode == .custom, customSlot == slot else { return [] }
        return [.finishRecording]
    }

    /// Another key went down at `time` while the custom mode's key in `slot`, a modifier on its own, is held: soon after
    /// its press it makes a key combination, and the recording stops as if it never started, as with Ask's key.
    public func modeOtherKey(_ slot: Int, at time: TimeInterval) -> [SessionEffect] {
        guard phase == .recording, mode == .custom, customSlot == slot, let pressedAt else { return [] }
        return HotkeyPress.isCombo(pressedAt: pressedAt, otherKeyAt: time) ? [.cancel(silently: true)] : []
    }

    /// The recording is to end as letting go of the key would end it: the capsule's ↑, the longest recording reached,
    /// or the microphone gone.
    public func finishRequested() -> [SessionEffect] {
        phase == .recording ? [.finishRecording] : []
    }

    /// The send key went down while recording (`key`: the one chosen in Settings): the recording ends, and that key is
    /// pressed in the app once the text is in.
    public mutating func sendKeyDown(_ key: SendKey) -> [SessionEffect] {
        guard phase == .recording, key != .off else { return [] }
        sendKey = key
        return [.finishRecording]
    }

    /// Esc, or the capsule's ✕. `recordedSeconds`: how long the recording is so far, the pre-roll aside.
    public mutating func escape(recordedSeconds: Double) -> [SessionEffect] {
        switch phase {
        case .idle:
            return dropPasteLast()
        case .recording where CancelPolicy.keeps(recordedSeconds: recordedSeconds):
            return [.keepCancelled]
        case .recording, .processing:
            return [.cancel(silently: false)]
        }
    }

    /// The screen locked, or the computer is going to sleep. A recording stops as with Esc (a long one is kept), so the
    /// microphone isn't left open on the lock screen; a dictation being processed goes to the clipboard instead of
    /// into whatever has focus afterwards; a "Paste last dictation" still waiting is dropped.
    public mutating func locked(recordedSeconds: Double) -> [SessionEffect] {
        isLocked = true
        let dropped = dropPasteLast()
        switch phase {
        case .idle:
            return dropped
        case .recording:
            return dropped + escape(recordedSeconds: recordedSeconds)
        case .processing:
            deliverToClipboard(because: .locked)
            return dropped
        }
    }

    /// The screen was unlocked. False when it wasn't locked, and nothing changes.
    public mutating func unlocked() -> Bool {
        guard isLocked else { return false }
        isLocked = false
        return true
    }

    /// An action's shortcut was pressed: only between dictations. Ask is held like the hotkey, not carried out on its
    /// own (see `askDown`): nothing here.
    public func actionPressed(_ action: ShortcutAction) -> [SessionEffect] {
        phase == .idle && !action.isHeld ? [.perform(action)] : []
    }

    /// Command mode found the selection can't be edited, for the dictation that was `generation`: while that one is
    /// still recording, in command mode, it stops as if it never started.
    public func selectionRefused(generation: Int) -> [SessionEffect] {
        isCurrent(generation) && phase == .recording && mode == .command ? [.cancel(silently: true)] : []
    }

    // MARK: - What the app reports

    /// The microphone is open and the dictation is recording, its hotkey pressed at `pressedAt`.
    public mutating func began(pressedAt: TimeInterval) {
        phase = .recording
        self.pressedAt = pressedAt
        handsFree = startsHandsFree
        startsHandsFree = false
        sendKey = .off
        mode = startsAsk ? .ask : startsCustom != nil ? .custom : .dictation
        customSlot = startsAsk ? nil : startsCustom
        ownMode = nil
        stopWaits = false
        endedByPress = false
        startsAsk = false
        startsCustom = nil
        deliversByPaste = true
    }

    /// The running recording is `mode`'s from now on; a dictation's, the speaker's own mode `ownMode`'s (nil: the clean-up).
    public mutating func switched(to mode: RecordingMode, ownMode: String? = nil) {
        self.mode = mode
        self.ownMode = mode == .dictation ? ownMode : nil
    }

    /// The recording has ended and is being transcribed.
    public mutating func processing() {
        phase = .processing
    }

    /// A saved dictation is being run again, as `mode`. `paste`: whether its text goes to the cursor, or (from History)
    /// to the clipboard.
    public mutating func retrying(paste: Bool, mode: RecordingMode) {
        deliversByPaste = paste
        noPasteReason = .fromHistory
        phase = .processing
        self.mode = mode
    }

    /// This dictation's text goes to the clipboard, not to the cursor.
    public mutating func deliverToClipboard(because reason: ScratchpadCapture.Outcome) {
        deliversByPaste = false
        noPasteReason = reason
    }

    /// The dictation is over: delivered, failed, cancelled or thrown away. Work still out for it isn't current any more.
    public mutating func ended() {
        generation += 1
        phase = .idle
        pressedAt = nil
        handsFree = false
        startsHandsFree = false
        startsAsk = false
        startsCustom = nil
        customSlot = nil
        ownMode = nil
        stopWaits = false
        sendKey = .off
        mode = .dictation
    }

    /// Whether `generation` is still the dictation under way (or, between dictations, the one to come).
    public func isCurrent(_ generation: Int) -> Bool {
        generation == self.generation
    }

    // MARK: - An accidental tap

    /// A recording shorter than this was a slip of the finger: it's thrown away, with no entry in History.
    public static let accidentalSeconds: Double = 0.4

    /// `recordedSeconds`: how long the recording is, the pre-roll aside.
    public static func isAccidental(recordedSeconds: Double) -> Bool {
        recordedSeconds < accidentalSeconds
    }

    // MARK: - Paste last dictation

    /// A "Paste last dictation" was asked for: its number, or nil while a dictation is under way or another one is
    /// still waiting.
    public mutating func beginPasteLast() -> Int? {
        guard phase == .idle, pendingPasteLast == nil else { return nil }
        pasteLastCount += 1
        pendingPasteLast = pasteLastCount
        return pasteLastCount
    }

    /// The "Paste last dictation" `id` has done what it was going to.
    public mutating func endPasteLast(_ id: Int) {
        if pendingPasteLast == id { pendingPasteLast = nil }
    }

    /// Whether the "Paste last dictation" `id` is still wanted: not dropped, no dictation under way, the screen unlocked.
    public func pasteLastIsCurrent(_ id: Int) -> Bool {
        pendingPasteLast == id && phase == .idle && !isLocked
    }

    private mutating func dropPasteLast() -> [SessionEffect] {
        guard pendingPasteLast != nil else { return [] }
        pendingPasteLast = nil
        return [.pasteLastDropped]
    }
}
