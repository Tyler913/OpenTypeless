import Testing
@testable import TypelessCore

/// Which key is pressed for ⌘V, ⌘C and ⌘Z, over layouts made up here: key code → what it gives with ⌘ held.
@Suite struct CommandKeysTests {
    private func codes(_ characters: [UInt16: String]) -> [UInt16?] {
        let keys = CommandKeys(characters)
        return [keys.keyCode(for: "z"), keys.keyCode(for: "c"), keys.keyCode(for: "v")]
    }

    @Test func aLayoutWithTheLettersAtTheirUSPlacesKeepsThem() {
        #expect(codes([6: "z", 7: "x", 8: "c", 9: "v", 12: "q", 13: "w"]) == [6, 8, 9])
        // Cyrillic, or "Dvorak - QWERTY ⌘": other letters typed, these under ⌘. Capitals are the same letters.
        #expect(codes([6: "Z", 8: "C", 9: "V"]) == [6, 8, 9])
    }

    @Test func aLetterElsewhereIsPressedWhereItIs() {
        // AZERTY: the US place of Z gives W, which would close the window.
        let azerty = CommandKeys([6: "w", 7: "x", 8: "c", 9: "v", 12: "a", 13: "z"])
        #expect(azerty.keyCode(for: "z") == 13)
        #expect(azerty.keyCode(for: "v") == 9)
        // QWERTZ.
        #expect(codes([6: "y", 8: "c", 9: "v", 16: "z"]) == [16, 8, 9])
        // Dvorak.
        #expect(codes([6: ";", 8: "j", 9: "k", 34: "c", 44: "z", 47: "v"]) == [44, 34, 47])
        // C and V the other way round, as on one Turkish layout: ⌘C mustn't be sent for ⌘V.
        #expect(codes([6: "j", 8: "v", 9: "c", 45: "z"]) == [45, 9, 8])
    }

    @Test func withSeveralKeysTheUSPlaceComesFirstThenTheLowest() {
        #expect(CommandKeys([4: "v", 9: "v", 50: "v"]).keyCode(for: "v") == 9)
        #expect(CommandKeys([50: "v", 9: "k", 4: "v"]).keyCode(for: "v") == 4)
    }

    @Test func aLetterNoKeyGivesIsAtItsUSPlace() {
        #expect(codes([:]) == [6, 8, 9])
        #expect(codes([6: "я", 8: "с", 9: "м"]) == [6, 8, 9])
    }

    @Test func theUsersOwnShortcutsAreReadTheSameWay() {
        let dvorak = CommandKeys([8: "j", 9: "k", 34: "c", 47: "v"])
        #expect(dvorak.isKey(47, for: "v"))
        #expect(!dvorak.isKey(9, for: "v")) // ⌘K there
        #expect(dvorak.isKey(34, for: "c"))
        #expect(!dvorak.isKey(8, for: "c"))
        // Any key that gives the letter, not only the one that would be pressed for it.
        let two = CommandKeys([4: "v", 9: "v"])
        #expect(two.isKey(4, for: "v") && two.isKey(9, for: "v"))
        #expect(CommandKeys().isKey(9, for: "v"))
        #expect(!CommandKeys().isKey(8, for: "v"))
    }
}
