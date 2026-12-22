import Foundation
import Testing
@testable import TypelessCore

/// WO-115: a hands-free dictation ends itself after a pause; the same rule on both platforms.
@Suite struct SilenceStopTests {
    struct Run: Decodable {
        let levels: [Float]
        let repeatCount: Int?

        enum CodingKeys: String, CodingKey {
            case levels
            case repeatCount = "repeat"
        }
    }

    struct Case: Decodable {
        let name: String
        let after: Double
        let runs: [Run]
        let stopsAt: Int?
        let finishingAt: Int?

        var levels: [Float] {
            runs.flatMap { run in Array(repeating: run.levels, count: run.repeatCount ?? 1).flatMap { $0 } }
        }
    }

    struct ChoiceCase: Decodable {
        let stored: Int
        let choice: Int
    }

    struct StopFramesCase: Decodable {
        let seconds: Double
        let frames: Int
    }

    struct File: Decodable {
        let choices: [ChoiceCase]
        let stopFrames: [StopFramesCase]
        let cases: [Case]
    }

    /// testdata/silence-stop-cases.json, shared with the Windows tests.
    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/silence-stop-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    @Test func choicesAndStopFrames() throws {
        let file = try Self.cases()
        #expect(SilenceStop.choices == [0, 2, 3, 5])
        for item in file.choices {
            #expect(SilenceStop.choice(item.stored) == item.choice, "\(item.stored)")
        }
        for item in file.stopFrames {
            #expect(SilenceStop.stopFrames(after: item.seconds) == item.frames, "\(item.seconds)")
        }
        #expect(abs(SilenceStop.frameSeconds - 0.03) < 1e-9)
    }

    @Test func stopsAfterThePauseOnly() throws {
        let file = try Self.cases()
        #expect(!file.cases.isEmpty)
        for item in file.cases {
            let levels = item.levels
            var stopsAt: Int?
            var finishingAt: Int?
            let watch = SilenceWatch(seconds: item.after)
            for frame in levels.indices {
                let stops = SilenceStop.shouldStop(levels: levels, frame: frame, after: item.after)
                let ring = SilenceStop.finishing(levels: levels, frame: frame, after: item.after)
                let expected: SilenceWatch.Status = stops ? .stop : (ring.map { SilenceWatch.Status.finishing($0) } ?? .listening)
                #expect(watch.append(level: levels[frame]) == expected, "\(item.name): frame \(frame)")
                if ring != nil, finishingAt == nil { finishingAt = frame }
                if stops {
                    #expect(ring == 1, "\(item.name)")
                    stopsAt = frame
                    break
                }
            }
            #expect(stopsAt == item.stopsAt, "\(item.name)")
            #expect(finishingAt == item.finishingAt, "\(item.name)")
        }
    }

    @Test func watchFramesTheAudio() {
        // 1.2 s of a loud tone, then silence, in 640-sample blocks (40 ms, as the capture delivers them): the stop comes
        // 2 s (67 frames) after the tone's last frame, whatever the blocks' size.
        var samples = [Int16](repeating: 0, count: AudioFormat.sampleRate * 5)
        let tone = 40 * VoiceActivity.frameSamples
        for index in 0..<tone { samples[index] = Int16(6000 * sin(0.2 * Double(index))) }
        let watch = SilenceWatch(seconds: 2)
        var stoppedAfter: Int?
        var start = 0
        while start < samples.count, stoppedAfter == nil {
            let end = min(start + 640, samples.count)
            if watch.append(Array(samples[start..<end])) == .stop { stoppedAfter = end }
            start = end
        }
        let stopSample = (40 + 67) * VoiceActivity.frameSamples
        #expect(stoppedAfter.map { $0 >= stopSample && $0 <= stopSample + 640 } == true)
        #expect(SilenceStop.framesLeft(levels: [0.05, 0.001], frame: 1, after: 0) == nil)
        #expect(SilenceStop.framesLeft(levels: [], frame: 0, after: 2) == nil)
    }
}
