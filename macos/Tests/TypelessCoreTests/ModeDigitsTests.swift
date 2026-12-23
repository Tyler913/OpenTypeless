import Foundation
import Testing
@testable import TypelessCore

/// WO-207: another mode while the speaker talks (testdata/mode-switch-cases.json, shared with Windows).
@Suite struct ModeDigitsTests {
    private static func cases() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/mode-switch-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    /// The modifiers' bits, as `CGEventFlags` has them.
    private static let bits: [String: UInt64] = ["shift": 0x20000, "control": 0x40000, "alt": 0x80000, "command": 0x100000]

    private static func modifiers(_ names: Any?) -> UInt64 {
        (names as? [String] ?? []).reduce(UInt64(0)) { $0 | (bits[$1] ?? 0) }
    }

    private static func modes(_ cases: [String: Any]) -> [CustomMode] {
        (cases["modes"] as! [[String: Any]]).map { mode in
            CustomMode(id: mode["id"] as! String, name: mode["id"] as! String,
                       instruction: mode["instruction"] as? String ?? "Rewrite it", isOn: mode["on"] as! Bool)
        }
    }

    @Test func whatIsKeptFromTheAppFollowsSharedCases() throws {
        let cases = try Self.cases()
        #expect((cases["combinationWindow"] as! NSNumber).doubleValue == ModeDigits.combinationWindow)
        let keys = cases["keys"] as! [String: [String: Any]]
        let takes = cases["takes"] as! [[String: Any]]
        #expect(takes.count >= 40)
        for item in takes {
            let name = item["name"] as! String
            let key = try #require(keys[item["key"] as! String])
            let run = try #require(ModeDigits.Run(rawValue: item["run"] as! String))
            let heldFor = (item["heldFor"] as? NSNumber)?.doubleValue
            let handsFree = ModeDigits.handsFreeModifiers(Self.modifiers(key["modifiers"]), isModifierOnly: key["modifierOnly"] as! Bool,
                                                          shift: Self.modifiers(["shift"]))
            let press = ModeDigits.Press(run: run, isStarting: item["starting"] as? Bool ?? false, keyHeld: heldFor != nil,
                                         heldFor: heldFor ?? 0, keyIsFree: key["free"] as! Bool,
                                         modifiers: Self.modifiers(item["modifiers"]), keyModifiers: Self.modifiers(key["brings"]),
                                         handsFreeModifiers: handsFree)
            let offered = item["offered"] as? Bool ?? true
            let expected = item["takes"] as! Bool
            #expect(ModeDigits.takes(press, offered: offered) == expected, "\(name)")
        }
    }

    /// Whatever is held, and however long: nothing is kept from the app between dictations or while a text is on its way.
    @Test func nothingIsKeptWhileNoDictationRuns() {
        let all = Array(Self.bits.values)
        let handsFree: [UInt64?] = [nil, all[0], all[1] | all[2]]
        for subset in 0..<16 {
            var modifiers: UInt64 = 0
            for index in all.indices where subset & (1 << index) != 0 { modifiers |= all[index] }
            for run in [ModeDigits.Run.idle, .other] {
                for held in [false, true] {
                    for own in handsFree {
                        let press = ModeDigits.Press(run: run, isStarting: false, keyHeld: held, heldFor: 10, keyIsFree: true,
                                                     modifiers: modifiers, keyModifiers: .max, handsFreeModifiers: own)
                        #expect(!ModeDigits.takes(press, offered: true), "\(press)")
                    }
                }
            }
        }
    }

    /// A digit with nothing held is the app's, in any state.
    @Test func aDigitOnItsOwnIsTheApps() {
        let shift = Self.modifiers(["shift"])
        for run in ModeDigits.Run.allCases {
            for names in [[], ["shift"], ["alt"], ["control", "shift"], ["command"]] {
                let own = Self.modifiers(names)
                let press = ModeDigits.Press(run: run, isStarting: true, keyHeld: false, heldFor: 0, keyIsFree: false,
                                             modifiers: 0, keyModifiers: own,
                                             handsFreeModifiers: ModeDigits.handsFreeModifiers(own, isModifierOnly: false, shift: shift))
                #expect(!ModeDigits.takes(press, offered: true), "\(press)")
            }
        }
    }

    @Test func digitsPickByPlaceInTheList() throws {
        let cases = try Self.cases()
        let modes = Self.modes(cases)
        for item in cases["picks"] as! [[String: Any]] {
            let picked = ModeDigits.picked(item["digit"] as! Int, modes: modes).map { $0.id ?? "dictation" }
            #expect(picked == item["picks"] as? String, "\(item)")
        }
        #expect(ModeDigits.digit(of: "mail", in: modes) == 1)
        #expect(ModeDigits.digit(of: "commit", in: modes) == 5)
        #expect(ModeDigits.digit(of: "gone", in: modes) == nil)
        #expect(ModeDigits.offered(isOn: true, modes: modes))
        #expect(!ModeDigits.offered(isOn: false, modes: modes))
        #expect(!ModeDigits.offered(isOn: true, modes: []))
        // Neither a mode that's off nor one without an instruction yet makes digits mean anything.
        #expect(!ModeDigits.offered(isOn: true, modes: modes.filter { $0.id == "off" || $0.id == "blank" }))
    }

    @Test func theDigitKeysAreTheTopRowsAndTheKeypads() {
        #expect(ModeDigits.keys.count == 14)
        for digit in 0...6 { #expect(ModeDigits.keys.values.filter { $0 == digit }.count == 2) }
        // kVK_ANSI_0…6 and kVK_ANSI_Keypad0…6.
        let topRow: [Int64] = [29, 18, 19, 20, 21, 23, 22]
        let keypad: [Int64] = [82, 83, 84, 85, 86, 87, 88]
        #expect(topRow.compactMap { ModeDigits.keys[$0] } == Array(0...6))
        #expect(keypad.compactMap { ModeDigits.keys[$0] } == Array(0...6))
    }

    /// Runs a deciding step; nil for one that decides nothing.
    private func decide(_ step: [String: Any], on session: inout DictationSession, modes: [CustomMode]) -> [SessionEffect]? {
        func time() -> TimeInterval { (step["at"] as! NSNumber).doubleValue }
        switch step["do"] as! String {
        case "hotkeyDown": return session.hotkeyDown()
        case "hotkeyUp": return session.hotkeyUp(at: time())
        case "stopHeld": return session.stopHeld(step["press"] as! Int)
        case "otherKey": return session.otherKey((step["key"] as! NSNumber).int64Value, at: time())
        case "digit": return session.digitDown(step["digit"] as! Int, modes: modes)
        case "escape": return session.escape(recordedSeconds: (step["seconds"] as! NSNumber).doubleValue)
        case "finishRequested": return session.finishRequested()
        case "startRequested": return session.startRequested()
        case "askDown": return session.askDown()
        case "askUp": return session.askUp(at: time())
        case "askRequested": return session.askRequested()
        case "modeDown": return session.modeDown(step["slot"] as! Int)
        case "modeUp": return session.modeUp(step["slot"] as! Int)
        default: return nil
        }
    }

    @Test func theModeThatStandsFollowsSharedCases() throws {
        let cases = try Self.cases()
        let list = cases["cases"] as! [[String: Any]]
        #expect(list.count >= 25)
        for item in list {
            let name = item["name"] as! String
            var modes = Self.modes(cases)
            var session = DictationSession()
            session.digitsHoldStop = item["digitsHoldStop"] as? Bool ?? false
            for (key, mode) in item["chords"] as? [String: String] ?? [:] {
                session.chords.register(try #require(Int64(key)), mode: try #require(RecordingMode(rawValue: mode)))
            }
            for (index, step) in (item["steps"] as! [[String: Any]]).enumerated() {
                let what = step["do"] as! String
                let place = "\(name), step \(index + 1) (\(what))"
                let effects = decide(step, on: &session, modes: modes)
                #expect(effects?.map(\.name) == step["effects"] as? [String], "\(place)")
                switch what {
                case "began":
                    session.began(pressedAt: (step["at"] as! NSNumber).doubleValue)
                    if let profile = step["profile"] as? String { session.switched(to: .dictation, ownMode: profile) }
                case "delete":
                    let id = step["id"] as! String
                    modes.removeAll { $0.id == id }
                case "off":
                    let id = step["id"] as! String
                    modes = modes.map { mode in
                        var changed = mode
                        if mode.id == id { changed.isOn = false }
                        return changed
                    }
                case "processing":
                    var used = session.mode.rawValue
                    if session.mode == .dictation, let own = session.ownMode { used = modes.contains { $0.id == own } ? own : "gone" }
                    #expect(used == step["used"] as! String, "\(place)")
                    session.processing()
                case "ended": session.ended()
                default: #expect(effects != nil, "unknown step in \(place)")
                }
                for effect in effects ?? [] {
                    if case let .runMode(id) = effect { session.switched(to: .dictation, ownMode: id) }
                    if case let .switchMode(mode) = effect { session.switched(to: mode) }
                }
                if let run = step["run"] as? String { #expect(session.digitRun.rawValue == run, "\(place)") }
                // A digit is the keyboard's to keep only while the session records on the dictation key.
                let records = session.phase == .recording && !session.mode.isHeldMode
                #expect((session.digitRun == .held || session.digitRun == .handsFree) == records, "\(place)")
            }
        }
    }
}
