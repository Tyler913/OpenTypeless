import Foundation
import Testing
@testable import TypelessCore

/// Mouse buttons as shortcut keys (testdata/mouse-button-cases.json, shared with Windows).
@Suite struct MouseButtonTests {
    private static func cases() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/mouse-button-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    private static func time(_ value: Any?) -> TimeInterval { (value as! NSNumber).doubleValue }

    @Test func codesFollowSharedCases() throws {
        let cases = try Self.cases()
        for item in cases["codes"] as! [[String: Any]] {
            let name = item["name"] as! String
            let expected = (item["code"] as? NSNumber)?.int64Value
            if let number = item["number"] as? Int {
                #expect(MouseButton.code(number: number) == expected, "\(name)")
                if let expected { #expect(MouseButton.number(of: expected) == number && MouseButton.isMouse(expected), "\(name)") }
            } else {
                let id = UInt16(item["logitech"] as! Int)
                #expect(MouseButton.code(logitechControl: id) == expected, "\(name)")
                if let expected, MouseButton.number(of: expected) == nil {
                    #expect(MouseButton.logitechControl(of: expected) == id && MouseButton.isMouse(expected), "\(name)")
                }
            }
        }
        for code in cases["notMouse"] as! [NSNumber] {
            #expect(MouseButton.number(of: code.int64Value) == nil && MouseButton.logitechControl(of: code.int64Value) == nil, "\(code)")
        }
    }

    @Test func oneClickSeenTwiceIsOne() throws {
        for item in try Self.cases()["tracker"] as! [[String: Any]] {
            var tracker = MouseButtonTracker()
            for (index, step) in (item["steps"] as! [[String: Any]]).enumerated() {
                let name = "\(item["name"]!), step \(index + 1)"
                if let lost = step["lost"] as? String {
                    let codes = tracker.lost(try #require(MouseButtonTracker.Source(rawValue: lost)))
                    #expect(codes == (step["codes"] as! [NSNumber]).map(\.int64Value), "\(name)")
                    continue
                }
                let outcome = tracker.note((step["code"] as! NSNumber).int64Value, down: step["down"] as! Bool,
                                           from: try #require(MouseButtonTracker.Source(rawValue: step["from"] as! String)),
                                           at: Self.time(step["at"]))
                #expect(outcome.rawValue == step["is"] as! String, "\(name)")
            }
        }
    }

    /// A pretend HID++ device: it answers what the session asks, as a mouse does.
    private final class Pretend {
        struct Device { var feature: UInt8; var controls: [[Int]]; var asleep: Bool }
        var devices: [UInt8: Device] = [:]
        var answers: [[UInt8]] = []
        let isLong: Bool

        init(_ item: [String: Any]) {
            isLong = item["long"] as! Bool
            for (place, device) in item["devices"] as! [String: [String: Any]] { devices[UInt8(place)!] = Self.device(device) }
        }

        static func device(_ item: [String: Any]) -> Device {
            Device(feature: UInt8(item["feature"] as! Int), controls: item["controls"] as! [[Int]], asleep: item["asleep"] as? Bool ?? false)
        }

        func hear(_ report: [UInt8]) -> Bool {
            #expect(report.count == (isLong ? 20 : 7) && report[0] == (isLong ? 0x11 : 0x10))
            guard let device = devices[report[1]] else {
                // A receiver turns down a question to an empty place.
                answers.append([0x10, report[1], 0x8F, report[2], report[3], 0x08, 0])
                return true
            }
            if device.asleep { return true }
            var answer = Array(report.prefix(4))
            answer[0] = 0x11
            switch (report[2], report[3] >> 4) {
            case (0, 0):
                #expect(Array(report[4..<6]) == [0x1B, 0x04])
                answer.append(device.feature)
            case (device.feature, 0): answer.append(UInt8(device.controls.count))
            case (device.feature, 1):
                let control = device.controls[Int(report[4])]
                answer += [UInt8(control[0] >> 8), UInt8(control[0] & 0xFF), 0, 0, UInt8(control[1])]
            default: Issue.record("Only questions may be asked, not \(report)")
            }
            answers.append(answer + Array(repeating: 0, count: 20 - answer.count))
            return true
        }
    }

    private static func bytes(_ text: String) -> [UInt8] {
        text.split(separator: " ").map { UInt8($0, radix: 16)! }
    }

    @Test func logitechButtonsFollowSharedCases() throws {
        for item in try Self.cases()["logitech"] as! [[String: Any]] {
            let pretend = Pretend(item)
            let session = LogitechButtonSession(isReceiver: item["receiver"] as! Bool, usesLongReports: pretend.isLong) { pretend.hear($0) }
            var events: [String] = []
            var known: [String: Int] = [:]
            session.onButton = { control, down, _ in events.append("\(control) \(down)") }
            session.onReady = { known["\($0)"] = $1 }
            for (index, step) in (item["steps"] as! [[String: Any]]).enumerated() {
                let name = "\(item["name"]!), step \(index + 1)"
                events = []
                var now: TimeInterval = 0
                if let at = step["discover"] { now = Self.time(at); session.discover(at: now) }
                if let at = step["tick"] { now = Self.time(at); session.tick(at: now) }
                if let at = step["stop"] { now = Self.time(at); session.stop(at: now) }
                if let place = step["wake"] as? String { pretend.devices[UInt8(place)!]?.asleep = false }
                if let place = step["sleep"] as? String { pretend.devices[UInt8(place)!]?.asleep = true }
                if let place = step["replace"] as? String { pretend.devices[UInt8(place)!] = Pretend.device(step["with"] as! [String: Any]) }
                if let text = step["receive"] as? String {
                    now = Self.time(step["at"])
                    let report = Self.bytes(text)
                    // Padded past the message's end, as some transports do.
                    session.receive(report + Array(repeating: 0, count: 64 - report.count), at: now)
                }
                if let text = step["raw"] as? String { session.receive(Self.bytes(text), at: Self.time(step["at"])) }
                while !pretend.answers.isEmpty { session.receive(pretend.answers.removeFirst(), at: now) }
                if let expected = step["events"] as? [[Any]] {
                    #expect(events == expected.map { "\($0[0]) \($0[1] as! Bool)" }, "\(name)")
                }
                if let expected = step["known"] as? [String: Int] { #expect(known == expected, "\(name)") }
            }
        }
    }

    @Test func bluetoothValuesAreLongReportsWithoutTheirStart() throws {
        let value: [UInt8] = [0x0D, 0x00, 0x00, 0xC3] + Array(repeating: 0, count: 14)
        let report = try #require(LogitechBluetooth.report(from: value))
        #expect(report == [0x11, 0xFF] + value)
        #expect(LogitechBluetooth.value(from: report) == value)
        #expect(LogitechBluetooth.report(from: Array(value.dropLast())) == nil)
        #expect(LogitechBluetooth.value(from: [0x10, 0xFF, 0, 0x0E, 0x1B, 0x04, 0]) == nil)
    }

    /// A button is a shortcut like any: with modifiers or not, one action's at a time.
    @Test func aButtonIsAShortcutLikeAnyOther() {
        let back = KeyChord(keyCode: MouseButton.back)
        let map = ShortcutMap([.dictate: back, .ask: KeyChord(keyCode: MouseButton.back, modifiers: 0x20000)])
        #expect(map.usesMouse)
        #expect(!ShortcutMap([.ask: KeyChord(keyCode: 105)]).usesMouse)
        #expect(map.action(keyCode: MouseButton.back, modifiers: 0) == .dictate)
        #expect(map.action(keyCode: MouseButton.back, modifiers: 0x20000) == .ask)
        #expect(map.action(keyCode: MouseButton.back, modifiers: 0x40000) == nil)
        let fn = KeyChord(keyCode: 63, isModifierOnly: true)
        #expect(map.conflict(back, for: .openScratchpad, dictation: fn, escapeKeyCode: 53) == .action(.dictate))
        #expect(map.conflict(back, for: .dictate, dictation: fn, escapeKeyCode: 53) == nil)
        #expect(ShortcutMap().conflict(fn, for: .dictate, dictation: fn, escapeKeyCode: 53) == .modifierOnly)
        #expect(ShortcutAction.dictate.isHeld && !ShortcutAction.oneShot.contains(.dictate))
    }
}
