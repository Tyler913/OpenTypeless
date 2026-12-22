import Foundation
import Testing
@testable import TypelessCore

/// Action shortcuts: which action a key fires, which shortcuts are refused, and what "Paste last dictation" pastes.
@Suite struct ShortcutsTests {
    // macOS codes: V is 9, Esc 53, Space 49; ⌃ 0x40000, ⌥ 0x80000, ⌘ 0x100000.
    private let control: UInt64 = 0x40000, option: UInt64 = 0x80000, command: UInt64 = 0x100000
    private var pasteChord: KeyChord { KeyChord(keyCode: 9, modifiers: control | command) }
    private let fn = KeyChord(keyCode: 63, isModifierOnly: true)

    @Test func aKeyFiresTheActionWithExactlyItsModifiers() {
        let map = ShortcutMap([.pasteLastDictation: pasteChord])
        #expect(map.action(keyCode: 9, modifiers: control | command) == .pasteLastDictation)
        #expect(map.action(keyCode: 9, modifiers: command) == nil) // ⌘V stays the app's own paste
        #expect(map.action(keyCode: 9, modifiers: control | option | command) == nil)
        #expect(map.action(keyCode: 8, modifiers: control | command) == nil)
        #expect(ShortcutMap().action(keyCode: 9, modifiers: control | command) == nil)
    }

    @Test func aFunctionKeyAloneCanBeAShortcut() {
        let map = ShortcutMap([.pasteLastDictation: KeyChord(keyCode: 97)]) // F6
        #expect(map.action(keyCode: 97, modifiers: 0) == .pasteLastDictation)
        #expect(map.action(keyCode: 97, modifiers: command) == nil)
    }

    @Test func aModifierOnItsOwnNeverFires() {
        let map = ShortcutMap([.pasteLastDictation: KeyChord(keyCode: 54, isModifierOnly: true)])
        #expect(map.isEmpty)
        #expect(map.action(keyCode: 54, modifiers: 0) == nil)
        // A modifier on its own carries no modifiers to compare.
        #expect(KeyChord(keyCode: 54, modifiers: command, isModifierOnly: true).modifiers == 0)
    }

    @Test func asksKeyCanBeAModifierOnItsOwn() {
        let rightCommand = KeyChord(keyCode: 54, isModifierOnly: true)
        let map = ShortcutMap([.ask: rightCommand, .pasteLastDictation: KeyChord(keyCode: 61, isModifierOnly: true)])
        #expect(map.chords == [.ask: rightCommand])
        #expect(map.askModifierKey == 54)
        // It never fires as an action's key going down: the monitor reads it from the modifiers' own events.
        #expect(map.action(keyCode: 54, modifiers: 0) == nil)
        #expect(ShortcutMap([.ask: pasteChord]).askModifierKey == nil)
        #expect(ShortcutMap().conflict(rightCommand, for: .ask, dictation: fn, escapeKeyCode: 53) == nil)
        #expect(ShortcutMap().conflict(rightCommand, for: .ask, dictation: rightCommand, escapeKeyCode: 53) == .dictation)
        #expect(ShortcutMap().conflict(rightCommand, for: .openScratchpad, dictation: fn, escapeKeyCode: 53) == .modifierOnly)
    }

    @Test func shortcutsThatClashAreRefused() {
        let map = ShortcutMap()
        #expect(map.conflict(pasteChord, for: .pasteLastDictation, dictation: fn, escapeKeyCode: 53) == nil)
        #expect(map.conflict(KeyChord(keyCode: 55, isModifierOnly: true), for: .pasteLastDictation, dictation: fn,
                             escapeKeyCode: 53) == .modifierOnly)
        #expect(map.conflict(KeyChord(keyCode: 53, modifiers: command), for: .pasteLastDictation, dictation: fn,
                             escapeKeyCode: 53) == .escape)
        let optionSpace = KeyChord(keyCode: 49, modifiers: option)
        #expect(map.conflict(optionSpace, for: .pasteLastDictation, dictation: optionSpace, escapeKeyCode: 53) == .dictation)
        // The same key with other modifiers is a different shortcut.
        #expect(map.conflict(KeyChord(keyCode: 49, modifiers: option | command), for: .pasteLastDictation,
                             dictation: optionSpace, escapeKeyCode: 53) == nil)
        // Recording an action's own shortcut again is fine.
        let set = ShortcutMap([.pasteLastDictation: pasteChord])
        #expect(set.conflict(pasteChord, for: .pasteLastDictation, dictation: fn, escapeKeyCode: 53) == nil)
    }

    private struct Saved: Codable, Equatable {
        var keyCode: Int64
        var modifiers: UInt64 = 0
    }

    private func json(_ data: Data?) -> [String: Any] {
        (try? JSONSerialization.jsonObject(with: data ?? Data()) as? [String: Any]) ?? [:]
    }

    @Test func storedEntriesAreReadOneByOne() {
        let data = Data(#"{"pasteLastDictation": {"keyCode": 9, "modifiers": 1310720}, "broken": 7, "other": {"x": 1}}"#.utf8)
        // The damaged entry and the one of another shape don't hide the one that can be read.
        #expect(StoredEntries.decode(data, as: Saved.self) == ["pasteLastDictation": Saved(keyCode: 9, modifiers: 1_310_720)])
        #expect(StoredEntries.decode(nil, as: Saved.self).isEmpty)
        #expect(StoredEntries.decode(Data("not json".utf8), as: Saved.self).isEmpty)
    }

    @Test func changingOneStoredEntryKeepsTheOthersAsTheyWere() {
        let data = Data(#"{"pasteLastDictation": {"keyCode": 9}, "newerAction": {"keyCode": 1, "fromTheFuture": true}, "broken": 7}"#.utf8)
        let changed = StoredEntries.replacing("pasteLastDictation", with: Saved(keyCode: 97), in: data)
        let object = json(changed)
        #expect(object["broken"] as? Int == 7)
        #expect((object["newerAction"] as? [String: Any])?["fromTheFuture"] as? Bool == true)
        #expect(StoredEntries.decode(changed, as: Saved.self)["pasteLastDictation"] == Saved(keyCode: 97))

        let cleared = StoredEntries.replacing("pasteLastDictation", with: Saved?.none, in: changed)
        #expect(json(cleared)["pasteLastDictation"] == nil)
        #expect(json(cleared).count == 2)
        // Nothing saved yet, or something unreadable: a new object.
        #expect(StoredEntries.decode(StoredEntries.replacing("a", with: Saved(keyCode: 1), in: nil), as: Saved.self) == ["a": Saved(keyCode: 1)])
        #expect(json(StoredEntries.replacing("a", with: Saved(keyCode: 1), in: Data("[1]".utf8))).count == 1)
    }

    private func entry(_ kind: HistoryPruning.Kind, text: Bool = true, audio: Bool = true) -> LastDictation.Entry {
        LastDictation.Entry(kind: kind, hasText: text, hasAudio: audio)
    }

    @Test func pastesTheNewestFinishedDictation() {
        #expect(LastDictation.choose([entry(.finished), entry(.finished)]) == .paste(0))
        // Under way, cancelled with Esc, or no speech heard: passed over.
        #expect(LastDictation.choose([entry(.inProgress), entry(.cancelled), entry(.finished, text: false),
                                      entry(.finished)]) == .paste(3))
        #expect(LastDictation.choose([]) == .nothing)
        #expect(LastDictation.choose([entry(.cancelled), entry(.finished, text: false)]) == .nothing)
    }

    @Test func aFailedNewestDictationIsRetriedInstead() {
        #expect(LastDictation.choose([entry(.failed), entry(.finished)]) == .retry(0))
        #expect(LastDictation.choose([entry(.cancelled), entry(.failed, text: false)]) == .retry(1))
        // Its recording is gone: the newest finished one instead.
        #expect(LastDictation.choose([entry(.failed, audio: false), entry(.finished)]) == .paste(1))
        // An older failure doesn't stand in the way of a newer dictation that worked.
        #expect(LastDictation.choose([entry(.finished), entry(.failed)]) == .paste(0))
    }

    /// testdata/last-dictation-cases.json, shared with the Windows tests so both apps paste the same entry.
    static func lastDictationCases() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/last-dictation-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    private static func kind(_ raw: String) -> HistoryPruning.Kind? {
        switch raw {
        case "inProgress": return .inProgress
        case "finished": return .finished
        case "failed": return .failed
        case "cancelled": return .cancelled
        default: return nil
        }
    }

    private static func expected(_ value: Any?) -> LastDictation.Choice? {
        if let word = value as? String { return word == "nothing" ? .nothing : nil }
        guard let choice = value as? [String: Any] else { return nil }
        if let index = choice["paste"] as? Int { return .paste(index) }
        if let index = choice["retry"] as? Int { return .retry(index) }
        return nil
    }

    @Test func lastDictationMatchesSharedCases() throws {
        let cases = try Self.lastDictationCases()["cases"] as! [[String: Any]]
        #expect(cases.count >= 10)
        for item in cases {
            let name = item["name"] as! String
            var entries: [LastDictation.Entry] = []
            for entry in item["entries"] as! [[String: Any]] {
                let kind = try #require(Self.kind(entry["kind"] as! String), "\(name)")
                entries.append(LastDictation.Entry(kind: kind, hasText: entry["hasText"] as! Bool,
                                                   hasAudio: entry["hasAudio"] as! Bool,
                                                   isCommand: entry["isCommand"] as! Bool, isFile: entry["isFile"] as! Bool))
            }
            let want = try #require(Self.expected(item["expected"]), "\(name)")
            #expect(LastDictation.choose(entries) == want, "\(name)")
        }
    }

    @Test func aTranscribedFileIsNeverPastedOrRetried() {
        func transcribed(_ kind: HistoryPruning.Kind) -> LastDictation.Entry {
            LastDictation.Entry(kind: kind, hasText: true, hasAudio: true, isFile: true)
        }
        #expect(LastDictation.choose([transcribed(.finished), transcribed(.failed)]) == .nothing)
        #expect(LastDictation.choose([transcribed(.failed), transcribed(.finished), entry(.finished)]) == .paste(2))
        // Files aren't dictations by default.
        #expect(!entry(.finished).isFile)
    }
}
