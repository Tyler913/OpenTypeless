import Foundation

/// What a shortcut of its own can do; the dictation hotkey stays separate (see `HotkeyPress`). An
/// action fires as its keys go down, is ignored while a dictation is under way, and its keys are kept from the focused
/// app. None has a shortcut until the user records one. A new action is a new case here.
public enum ShortcutAction: String, CaseIterable, Sendable {
    /// Dictating with something else than the dictation key, which keeps working beside it: a mouse button (4.12, see
    /// `MouseButton`), or the key a mouse's button was told to press. Held and tapped as the dictation key is, and told to
    /// the session as that key (`DictationSession.hotkeyDown`, `hotkeyUp`).
    case dictate
    /// Puts the newest finished dictation at the cursor again (see `LastDictation`).
    case pasteLastDictation
    /// Brings up the Scratchpad, to dictate a note when there's no text field to dictate into.
    case openScratchpad
    /// Takes back the newest text put at a cursor, with the app's own Undo (see `InsertionUndo`).
    case undoLastInsertion
    /// Held like the hotkey to ask a question by voice, answered in a card above the capsule (see `AskCommand`). Unlike
    /// the others it isn't carried out as its keys go down: the session starts a recording (`DictationSession.askDown`)
    /// and ends it as they're let go of (`DictationSession.askUp`).
    case ask
    /// The six keys of the speaker's own modes (WO-124, see `CustomModes`), each bound to a mode in Settings by its slot:
    /// held like Ask's, they record what's said, and on release it goes to the clean-up model with the mode's instruction
    /// (`DictationSession.modeDown`, `modeUp`).
    case customMode1 = "mode1"
    case customMode2 = "mode2"
    case customMode3 = "mode3"
    case customMode4 = "mode4"
    case customMode5 = "mode5"
    case customMode6 = "mode6"

    /// Whether a modifier on its own can be this action's shortcut: Ask's (WO-105) and a custom mode's (WO-124), which are
    /// held like the dictation key, so a combination made with one (right ⌘ + Tab) is told apart as the dictation key's is
    /// (`DictationSession.askOtherKey`, `modeOtherKey`). The others fire as their keys go down, with every other shortcut
    /// that uses the modifier.
    public var allowsModifierOnly: Bool { self == .ask || customSlot != nil }

    /// The custom mode's slot this action is the key of, 1 to `CustomModes.limit`; nil for any other action.
    public var customSlot: Int? {
        switch self {
        case .customMode1: return 1
        case .customMode2: return 2
        case .customMode3: return 3
        case .customMode4: return 4
        case .customMode5: return 5
        case .customMode6: return 6
        case .dictate, .pasteLastDictation, .openScratchpad, .undoLastInsertion, .ask: return nil
        }
    }

    /// The key of custom mode slot `slot` (1 to 6); nil for any other number.
    public static func customMode(_ slot: Int) -> ShortcutAction? {
        allCases.first { $0.customSlot == slot }
    }

    /// Held like the dictation key rather than carried out as its keys go down: dictating itself, Ask's and a custom mode's.
    public var isHeld: Bool { self == .dictate || allowsModifierOnly }

    /// The actions listed under More shortcuts, carried out as their keys go down: every one but those held.
    public static var oneShot: [ShortcutAction] { allCases.filter { !$0.isHeld } }
}

/// A key and the modifiers held with it, in the platform's own codes (macOS: a virtual key code and `CGEventFlags` bits;
/// Windows: a virtual-key code and `HotkeyModifiers`), or a modifier key held on its own.
public struct KeyChord: Hashable, Sendable {
    public var keyCode: Int64
    /// Only the modifiers shortcuts are made of (⌃⌥⇧⌘, or Ctrl Alt Shift Win); none for a modifier on its own.
    public var modifiers: UInt64
    public var isModifierOnly: Bool

    public init(keyCode: Int64, modifiers: UInt64 = 0, isModifierOnly: Bool = false) {
        self.keyCode = keyCode
        self.modifiers = isModifierOnly ? 0 : modifiers
        self.isModifierOnly = isModifierOnly
    }
}

/// Why a key combination can't be an action's shortcut.
public enum ShortcutConflict: Equatable, Sendable {
    /// A modifier on its own would fire with every other shortcut that uses it.
    case modifierOnly
    /// Esc cancels a dictation (and is kept from the focused app meanwhile).
    case escape
    /// It's the dictation hotkey.
    case dictation
    /// It's already this action's shortcut.
    case action(ShortcutAction)
}

/// The shortcuts the user gave to actions, and which action a key going down fires.
public struct ShortcutMap: Equatable, Sendable {
    public private(set) var chords: [ShortcutAction: KeyChord]

    /// A modifier on its own never makes a shortcut here (see `ShortcutConflict.modifierOnly`), whatever was saved, but
    /// for Ask's (WO-105: right ⌘, Right Ctrl…), which is held like the dictation key and read as that key is.
    public init(_ chords: [ShortcutAction: KeyChord] = [:]) {
        self.chords = chords.filter { !$0.value.isModifierOnly || $0.key.allowsModifierOnly }
    }

    /// Ask's key when it's a modifier on its own (right ⌘…), which the hotkey monitor reads from the modifiers' own
    /// events, as it reads a modifier-only dictation key; nil otherwise.
    public var askModifierKey: Int64? {
        guard let chord = chords[.ask], chord.isModifierOnly else { return nil }
        return chord.keyCode
    }

    /// The custom modes' keys that are a modifier on their own (right ⌥…, WO-124), by key code, with their slot: read from
    /// the modifiers' own events, as Ask's is. Empty when there are none.
    public var modeModifierKeys: [Int64: Int] {
        var keys: [Int64: Int] = [:]
        for action in ShortcutAction.allCases {
            guard let slot = action.customSlot, let chord = chords[action], chord.isModifierOnly else { continue }
            keys[chord.keyCode] = slot
        }
        return keys
    }

    /// The held action (Ask, or a custom mode) whose key is the modifier `keyCode` on its own; nil for none.
    public func heldModifierAction(_ keyCode: Int64) -> ShortcutAction? {
        ShortcutAction.allCases.first { action in
            guard action.isHeld, let chord = chords[action] else { return false }
            return chord.isModifierOnly && chord.keyCode == keyCode
        }
    }

    public var isEmpty: Bool { chords.isEmpty }

    /// Whether any shortcut is a mouse button's (see `MouseButton`): only then are the mouse's buttons listened to.
    public var usesMouse: Bool { chords.values.contains { MouseButton.isMouse($0.keyCode) } }

    /// The action whose shortcut is this key with exactly these modifiers held (counting only those shortcuts are made
    /// of), if any: ⌃⌘V doesn't also fire on ⌃⌥⌘V.
    public func action(keyCode: Int64, modifiers: UInt64) -> ShortcutAction? {
        let pressed = KeyChord(keyCode: keyCode, modifiers: modifiers)
        return ShortcutAction.allCases.first { chords[$0] == pressed }
    }

    /// Why `chord` can't be the shortcut of `action`, or nil when it can. `dictation` is the dictation hotkey.
    public func conflict(_ chord: KeyChord, for action: ShortcutAction, dictation: KeyChord,
                         escapeKeyCode: Int64) -> ShortcutConflict? {
        if chord.isModifierOnly, !action.allowsModifierOnly { return .modifierOnly }
        if chord.keyCode == escapeKeyCode { return .escape }
        if chord == dictation { return .dictation }
        if let other = ShortcutAction.allCases.first(where: { $0 != action && chords[$0] == chord }) {
            return .action(other)
        }
        return nil
    }
}

/// A JSON object of entries by name saved as one value (the actions' shortcuts, by action name), read and changed one
/// entry at a time: an entry this version can't read (saved by a newer one, or damaged) neither hides the others nor is
/// lost when another one changes. The Windows app's settings file does the same with its JSON nodes.
public enum StoredEntries {
    /// Each entry of `data` that decodes as `T`, by name.
    public static func decode<T: Decodable>(_ data: Data?, as type: T.Type) -> [String: T] {
        var decoded: [String: T] = [:]
        for (name, value) in object(data) {
            // Only an object or an array can be serialised on its own (anything else would raise, not throw).
            guard JSONSerialization.isValidJSONObject(value),
                  let entry = try? JSONSerialization.data(withJSONObject: value),
                  let item = try? JSONDecoder().decode(T.self, from: entry) else { continue }
            decoded[name] = item
        }
        return decoded
    }

    /// `data` with the entry `name` replaced by `value` (removed when nil) and every other one as it was; `data` itself
    /// when `value` can't be encoded.
    public static func replacing<T: Encodable>(_ name: String, with value: T?, in data: Data?) -> Data? {
        var entries = object(data)
        if let value {
            guard let encoded = try? JSONEncoder().encode(value),
                  let entry = try? JSONSerialization.jsonObject(with: encoded) else { return data }
            entries[name] = entry
        } else {
            entries[name] = nil
        }
        guard JSONSerialization.isValidJSONObject(entries) else { return data }
        return try? JSONSerialization.data(withJSONObject: entries, options: [.sortedKeys])
    }

    private static func object(_ data: Data?) -> [String: Any] {
        data.flatMap { try? JSONSerialization.jsonObject(with: $0) as? [String: Any] } ?? [:]
    }
}

/// Which dictation "Paste last dictation" puts at the cursor again: the newest that finished with text. When the newest
/// one failed and its recording is saved, that one is re-sent instead and pasted once it's done, as the menu bar's
/// Retry does: what the user is after is what they said last, not the dictation before it.
public enum LastDictation {
    public struct Entry: Equatable, Sendable {
        public var kind: HistoryPruning.Kind
        /// Its text (cleaned up, or as transcribed) isn't empty.
        public var hasText: Bool
        public var hasAudio: Bool
        /// An edit of a selection by voice (see `SelectionCommand`), not a dictation: its text replaced a selection, and
        /// without that selection (which isn't kept) it can't be run again.
        public var isCommand: Bool
        /// A transcribed audio file, not a dictation: it's never pasted, and its retry belongs to the file transcriber
        /// (`FileTranscriber`), not to the dictation pipeline.
        public var isFile: Bool

        public init(kind: HistoryPruning.Kind, hasText: Bool, hasAudio: Bool, isCommand: Bool = false, isFile: Bool = false) {
            self.kind = kind
            self.hasText = hasText
            self.hasAudio = hasAudio
            self.isCommand = isCommand
            self.isFile = isFile
        }
    }

    public enum Choice: Equatable, Sendable {
        /// Paste the text of the entry at this index.
        case paste(Int)
        /// Re-send the recording of the entry at this index, and paste what comes back.
        case retry(Int)
        /// There's nothing to paste.
        case nothing
    }

    /// `entries` are newest first, as History keeps them. Passed over: dictations still under way, cancelled ones (the
    /// user threw them away with Esc), ones that heard no speech, failed ones whose recording is gone, edits of a
    /// selection by voice, and transcribed files (`FileTranscriber` owns those), finished or failed.
    public static func choose(_ entries: [Entry]) -> Choice {
        for (index, entry) in entries.enumerated() where !entry.isCommand && !entry.isFile {
            switch entry.kind {
            case .finished where entry.hasText: return .paste(index)
            case .failed where entry.hasAudio: return .retry(index)
            default: continue
            }
        }
        return .nothing
    }
}
