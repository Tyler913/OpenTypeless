import Foundation
import Testing
@testable import TypelessCore

/// The recorder's decisions, by the cases shared with the Windows tests: whether the microphone delivers what it should,
/// which outputs are still to be put back, and which microphone stands in for the chosen one.
@Suite struct CaptureTests {
    private static func cases(_ name: String) throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/\(name)"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    @Test func captureWatchMatchesSharedCases() throws {
        let file = try Self.cases("capture-watch-cases.json")
        for item in file["cases"] as! [[String: Any]] {
            var watch = CaptureWatch(at: 0)
            var tick = 0
            var samples = 0
            var lastBlock: TimeInterval?
            var events: [String] = []
            for part in item["parts"] as! [[String: Any]] {
                let share = (part["share"] as! NSNumber).doubleValue
                if part["restart"] as? Bool == true { watch.restart(at: Double(tick) / 10) }
                for _ in 0..<Int(((part["seconds"] as! NSNumber).doubleValue * 10).rounded()) {
                    tick += 1
                    let now = Double(tick) / 10
                    if share > 0 {
                        samples += Int((1600 * share).rounded())
                        lastBlock = now
                    }
                    guard tick % 5 == 0, part["checks"] as? Bool != false else { continue }
                    let verdict = watch.check(at: now, samples: samples, lastBlock: lastBlock)
                    if verdict != .fine { events.append("\(now) \(verdict.rawValue)") }
                }
            }
            let expected = (item["events"] as! [[Any]]).map { "\(($0[0] as! NSNumber).doubleValue) \($0[1])" }
            #expect(events == expected, "\(item["name"]!)")
            let incomplete = expected.contains { $0.hasSuffix("incomplete") }
            #expect(watch.isIncomplete == incomplete, "\(item["name"]!)")
            #expect(watch.missesSome(lastBlock: lastBlock) == item["misses"] as? Bool ?? incomplete, "\(item["name"]!)")
        }
        for item in file["summaries"] as! [[String: Any]] {
            #expect(CaptureWatch.summary(samples: item["samples"] as! Int, elapsed: (item["elapsed"] as! NSNumber).doubleValue)
                    == item["expected"] as! String)
        }
    }

    @Test func outputChangesMatchSharedCases() throws {
        for item in try Self.cases("output-changes-cases.json")["cases"] as! [[String: Any]] {
            var list: [OutputChange] = []
            for step in item["steps"] as! [[String: Any]] {
                let lowered = (step["lowered"] as? NSNumber)?.floatValue
                if let device = step["change"] as? String {
                    list = OutputChanges.adding(OutputChange(deviceUID: device, volume: lowered == nil ? nil : 1, lowered: lowered), to: list)
                    continue
                }
                let there = step["undo"] as! [String]
                var undone: [String] = []
                list = OutputChanges.undoing(list, except: step["running"] as? String) { change in
                    guard there.contains(change.deviceUID) else { return false }
                    undone.append(change.deviceUID)
                    return true
                }
                #expect(undone == step["undone"] as! [String], "\(item["name"]!)")
                #expect(list.map(\.deviceUID) == step["left"] as! [String], "\(item["name"]!)")
                if let lowered { #expect(list.last?.lowered == lowered, "\(item["name"]!)") }
            }
        }
    }

    @Test func outputChangesReadWhatOlderVersionsSaved() throws {
        #expect(OutputChanges.stored(nil) == [])
        #expect(OutputChanges.stored(Data("nonsense".utf8)) == [])
        let single = Data(#"{"deviceUID":"speakers","volume":0.8,"lowered":0.24}"#.utf8)
        #expect(OutputChanges.stored(single) == [OutputChange(deviceUID: "speakers", volume: 0.8, lowered: 0.24)])
        let list = [OutputChange(deviceUID: "a"), OutputChange(deviceUID: "b", volume: 0.5)]
        #expect(OutputChanges.stored(try JSONEncoder().encode(list)) == list)
    }

    @Test func microphoneChoiceMatchesSharedCases() throws {
        let file = try Self.cases("microphone-choice-cases.json")
        for item in file["remember"] as! [[String: Any]] {
            #expect(MicrophoneChoice.remembering(item["chosen"] as! String, in: item["recent"] as! [String])
                    == item["expected"] as! [String], "\(item)")
        }
        for item in file["pick"] as! [[String: Any]] {
            let connected = item["connected"] as! [String]
            let picked = MicrophoneChoice.pick(chosen: item["chosen"] as? String, recent: item["recent"] as! [String],
                                               isConnected: connected.contains)
            #expect(picked == item["expected"] as? String, "\(item)")
        }
    }

    @Test func aStoppingMicrophoneLeavesNoPreRoll() {
        let sink = AudioSink()
        sink.end(keepsPreRoll: false)
        sink.deliver([1, 2, 3])
        #expect(sink.begin { _ in } == 0)
        sink.end()
        sink.deliver([4, 5])
        #expect(sink.begin { _ in } == 2)
    }

    @Test func aRecordingWrittenLaterIsTheSameFile() throws {
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        let writer = try WAVFileWriter(url: folder.appendingPathComponent("later.wav"), appendsLater: true)
        var samples: [Int16] = []
        for block in 0..<200 {
            let next = (0..<640).map { Int16(truncatingIfNeeded: block * 640 + $0) }
            samples += next
            writer.append(next)
        }
        // The header is right, with everything before it in the file, as soon as this is back.
        writer.closeLater()
        #expect(WAV.decodeSamples(try Data(contentsOf: writer.url)) == samples)
        #expect(writer.failure == nil)
    }
}
