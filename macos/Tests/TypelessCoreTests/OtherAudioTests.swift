import Foundation
import Testing
@testable import TypelessCore

/// Other audio while recording (WO-61): the choice read from the old mute switch, and what each platform does.
@Suite struct OtherAudioTests {
    /// testdata/other-audio-cases.json, shared with the Windows tests so both apps read the settings the same way.
    static func cases() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/other-audio-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    private func choice(_ value: Any?) -> OtherAudio? { (value as? String).flatMap(OtherAudio.init(rawValue:)) }

    private func number(_ value: Any?) -> Float { (value as! NSNumber).floatValue }

    @Test func itsLineSaysOnlyWhatTheChoiceDoes() {
        // WO-184: nothing for the choices whose name says it all.
        #expect(OtherAudio.keepPlaying.line == nil)
        #expect(OtherAudio.mute.line == nil)
        #expect(OtherAudio.lower.line?.contains("30") == true)
        #expect(OtherAudio.pause.line != nil)
        #expect(OtherAudio.lower.line != OtherAudio.pause.line)
    }

    @Test func storedMatchesSharedCases() throws {
        for item in try Self.cases()["stored"] as! [[String: Any]] {
            let stored = OtherAudio.stored(muteSwitch: item["muteSwitch"] as! Bool, choice: item["choice"] as? String)
            #expect(stored == choice(item["expected"]), "\(item)")
            #expect(stored.muteSwitch == item["writesSwitch"] as! Bool, "\(item)")
        }
    }

    @Test func oldMuteSwitchBecomesMute() {
        #expect(OtherAudio.stored(muteSwitch: true, choice: nil) == .mute)
        #expect(OtherAudio.stored(muteSwitch: false, choice: nil) == .keepPlaying)
    }

    @Test func everyChoiceRoundTrips() {
        for item in OtherAudio.choices(canPause: true) {
            #expect(OtherAudio(rawValue: item.rawValue) == item)
            // Saved as the app saves it: the switch and the choice next to it.
            #expect(OtherAudio.stored(muteSwitch: item.muteSwitch, choice: item.rawValue) == item)
        }
    }

    @Test func availableMatchesSharedCases() throws {
        for item in try Self.cases()["available"] as! [[String: Any]] {
            let mapped = try #require(choice(item["choice"])).available(canPause: item["canPause"] as! Bool)
            #expect(mapped == choice(item["expected"]), "\(item)")
        }
    }

    @Test func choicesMatchSharedCases() throws {
        for item in try Self.cases()["choices"] as! [[String: Any]] {
            #expect(OtherAudio.choices(canPause: item["canPause"] as! Bool).map(\.rawValue) == item["expected"] as! [String], "\(item)")
        }
    }

    @Test func loweringMatchesSharedCases() throws {
        for item in try Self.cases()["lowered"] as! [[String: Any]] {
            #expect(abs(OtherAudio.lowered(from: number(item["volume"])) - number(item["expected"])) < 1e-6, "\(item)")
        }
        for item in try Self.cases()["stillLowered"] as! [[String: Any]] {
            let still = OtherAudio.isStillLowered(current: number(item["current"]), lowered: number(item["lowered"]))
            #expect(still == item["expected"] as! Bool, "\(item)")
        }
    }
}
