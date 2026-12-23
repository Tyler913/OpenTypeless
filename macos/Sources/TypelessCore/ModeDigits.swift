import Foundation

/// Another mode while the speaker talks (WO-207): 1 to 6 give the running dictation one of the speaker's own modes, by its
/// place in their list, and 0 plain dictation. What was said already counts: the whole dictation is finished in the mode
/// that stands when the recording ends (`DictationSession.ownMode`).
///
/// The digits are kept from the app in front only while `takes` says so, which is never between dictations. They are the
/// dictation key's: held, or in a hands-free recording held again (or a key combination's own modifiers), so a digit
/// typed on its own is always the app's. The same as Windows' `ModeDigits`; both test suites read
/// `testdata/mode-switch-cases.json`.
public enum ModeDigits {
    /// What the keyboard is to know about the dictation.
    public enum Run: String, CaseIterable, Equatable, Sendable {
        /// None: the dictation key would start one.
        case idle
        /// Recording for as long as the dictation key is held.
        case held
        /// Recording hands-free.
        case handsFree
        /// Nothing a digit could change: a question or a mode recorded on a key of its own, or a text on its way.
        case other
        /// Over, by a press of the dictation key that hasn't been let go of yet: a digit with it came too late to change the
        /// dictation, and mustn't type into the text either.
        case ended
    }

    /// The digits' key codes, the top row's and the keypad's. By place on the keyboard, so AZERTY's "é" is 2.
    public static let keys: [Int64: Int] = [
        29: 0, 18: 1, 19: 2, 20: 3, 21: 4, 23: 5, 22: 6,
        82: 0, 83: 1, 84: 2, 85: 3, 86: 4, 87: 5, 88: 6,
    ]

    /// A digit this soon after the dictation key went down, when that key is a modifier, is a key combination (AltGr + 0,
    /// "@" on a French keyboard; right ⌘ + 2, a tab) and nobody has spoken yet: it's the app's, as it always was. The same
    /// as the send key's.
    public static let combinationWindow = SendKey.combinationWindow

    /// Whether digits mean anything at all: switched on in Settings, and there's a mode to pick.
    public static func offered(isOn: Bool, modes: [CustomMode]) -> Bool {
        isOn && modes.contains(where: canRun)
    }

    /// The digit that picks the mode `id` (its place in the list, 1 to 6); nil when it isn't there.
    public static func digit(of id: String, in modes: [CustomMode]) -> Int? {
        modes.prefix(CustomModes.limit).firstIndex { $0.id == id }.map { $0 + 1 }
    }

    /// What a digit picks.
    public enum Pick: Equatable, Sendable {
        case dictation
        case mode(CustomMode)

        /// The mode's `id`; nil for plain dictation.
        public var id: String? {
            guard case let .mode(mode) = self else { return nil }
            return mode.id
        }
    }

    /// What `digit` picks of `modes`; nil when there's no such mode, or it's off or has no instruction yet: the dictation
    /// stays as it is.
    public static func picked(_ digit: Int, modes: [CustomMode]) -> Pick? {
        if digit == 0 { return .dictation }
        guard (1...CustomModes.limit).contains(digit), digit <= modes.count else { return nil }
        let mode = modes[digit - 1]
        return canRun(mode) ? .mode(mode) : nil
    }

    private static func canRun(_ mode: CustomMode) -> Bool {
        mode.isOn && !CustomModes.trimmedInstruction(mode.instruction).isEmpty
    }

    /// The modifiers a digit is pressed with in a hands-free recording, for a dictation key that is a combination: its own
    /// (⌥ of ⌥Space). nil when the key itself is held again instead: a modifier on its own, a key without modifiers (F5), or
    /// one with ⇧ alone (`shift`), whose digits are characters.
    public static func handsFreeModifiers(_ modifiers: UInt64, isModifierOnly: Bool, shift: UInt64) -> UInt64? {
        isModifierOnly || modifiers & ~shift == 0 ? nil : modifiers
    }

    /// A digit going down, and what's held with it.
    public struct Press: Equatable, Sendable {
        public var run: Run
        /// The dictation key's press hasn't been answered yet: the microphone may take a second to open. Only then does a
        /// held key without a dictation count as one.
        public var isStarting: Bool
        /// The dictation key is down.
        public var keyHeld: Bool
        /// How long it has been, in seconds.
        public var heldFor: TimeInterval
        /// Holding it makes no combination with a digit: a key that isn't a modifier, or Fn.
        public var keyIsFree: Bool
        /// The modifiers held (those shortcuts are made of), without a chord's that's kept from the app.
        public var modifiers: UInt64
        /// Those the dictation key brings.
        public var keyModifiers: UInt64
        /// See `handsFreeModifiers(_:isModifierOnly:shift:)`.
        public var handsFreeModifiers: UInt64?

        public init(run: Run, isStarting: Bool, keyHeld: Bool, heldFor: TimeInterval, keyIsFree: Bool, modifiers: UInt64,
                    keyModifiers: UInt64, handsFreeModifiers: UInt64?) {
            self.run = run
            self.isStarting = isStarting
            self.keyHeld = keyHeld
            self.heldFor = heldFor
            self.keyIsFree = keyIsFree
            self.modifiers = modifiers
            self.keyModifiers = keyModifiers
            self.handsFreeModifiers = handsFreeModifiers
        }
    }

    /// Whether the digit is the dictation's, and kept from the app in front. All of 0 to 6 are while digits are `offered`,
    /// one without a mode too: a slip shouldn't type into the text.
    public static func takes(_ press: Press, offered: Bool) -> Bool {
        guard offered else { return false }
        if press.keyHeld {
            // Another modifier makes it another shortcut: ⇧⌘4 is a screenshot.
            guard press.modifiers & ~press.keyModifiers == 0 else { return false }
            switch press.run {
            // The key held again, after the tap that made it hands-free: this can only be about the dictation.
            // Nor can a digit with the press that has just ended it.
            case .handsFree, .ended: return true
            case .held: return press.keyIsFree || press.heldFor >= combinationWindow
            case .idle: return press.isStarting && (press.keyIsFree || press.heldFor >= combinationWindow)
            case .other: return false
            }
        }
        return press.run == .handsFree && press.handsFreeModifiers == press.modifiers
    }
}
