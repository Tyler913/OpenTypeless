import Foundation

/// Which key gives a letter while ⌘ is held, in one keyboard layout: for pressing ⌘V, ⌘C and ⌘Z for the user, and for
/// telling them in what the user presses. A key event names a key by its place, and an app reads ⌘ with it through the
/// layout: the place of a US keyboard's Z is W on AZERTY, so a ⌘Z sent there closes the window.
///
/// What counts is the letter under ⌘, not the one typed: "Dvorak - QWERTY ⌘" goes back to QWERTY for shortcuts, and the
/// Cyrillic, Greek and Hebrew layouts give Latin letters there.
public struct CommandKeys: Sendable, Equatable {
    /// The places of a US keyboard, where a letter is looked for first, and what's used when no key gives it.
    public static let qwerty: [Character: UInt16] = ["z": 6, "c": 8, "v": 9]

    /// Key code → what the key gives with ⌘ held.
    private let characters: [UInt16: String]

    /// With an empty table (the layout can't be read) every letter is at its QWERTY place.
    public init(_ characters: [UInt16: String] = [:]) {
        self.characters = characters.mapValues { $0.lowercased() }
    }

    /// The key to press for ⌘ and `letter` (one of `qwerty`'s): the US place when it gives the letter, otherwise the first
    /// key that does, and the US place again when none does.
    public func keyCode(for letter: Character) -> UInt16? {
        let wanted = String(letter)
        let place = Self.qwerty[letter]
        if let place, characters[place] == wanted { return place }
        return characters.filter { $0.value == wanted }.keys.min() ?? place
    }

    /// Whether the key at `keyCode`, pressed with ⌘, is ⌘ and `letter`.
    public func isKey(_ keyCode: UInt16, for letter: Character) -> Bool {
        characters[keyCode] == String(letter) || self.keyCode(for: letter) == keyCode
    }
}
