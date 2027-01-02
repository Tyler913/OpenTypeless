import AVFoundation
import Foundation
import Testing
@testable import TypelessCore

/// Files that aren't what they should be, and what a file does when it's held up: the shared cases, and the decoder with
/// sound that used to go missing without a word.
@Suite(.timeLimit(.minutes(1))) struct FileSurvivalTests {
    /// testdata/file-transcription-cases.json, shared with the Windows tests.
    private static func cases(_ section: String) throws -> [[String: Any]] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/file-transcription-cases.json"))
        return (try JSONSerialization.jsonObject(with: data) as! [String: Any])[section] as! [[String: Any]]
    }

    private static func int(_ value: Any?) -> Int { (value as! NSNumber).intValue }

    @Test func aLengthIsBelievedOnlyWhenTheFileCanHoldIt() throws {
        for item in try Self.cases("believable") {
            let seconds = (item["seconds"] as? NSNumber)?.doubleValue ?? Double(item["seconds"] as! String)!
            #expect(FileTranscription.believableSeconds(seconds, fileBytes: Int64(Self.int(item["bytes"])))
                == (item["expected"] as! NSNumber).doubleValue, "\(item)")
        }
    }

    @Test func aFileStopsWhenTheRestWouldFailToo() throws {
        for item in try Self.cases("giveUp") {
            let counts = ChunkCounts(answered: Self.int(item["answered"]), failed: Self.int(item["failed"]), outstanding: 0,
                                     refused: Self.int(item["refused"]), failureStreak: Self.int(item["streak"]),
                                     limited: Self.int(item["limited"]))
            #expect(FileTranscription.shouldGiveUp(counts) == item["expected"] as! Bool, "\(item)")
        }
    }

    @Test func savedTranscriptsAreReusedOnlyForTheSameLanguage() throws {
        for item in try Self.cases("reuse") {
            let layout = (item["layout"] as? String).map { $0 == "same" ? Chunker.layout : Chunker.layout - 1 }
            #expect(FileTranscription.reusesTranscripts(layout: layout, savedLanguage: item["saved"] as? String,
                                                        language: item["language"] as! String) == item["expected"] as! Bool, "\(item)")
        }
    }

    @Test func aTranscriptOfItsOwnIsNoStart() {
        let saved = [1: "the second.", 0: "The first,"]
        #expect(FileTranscription.isStart("", of: saved) && FileTranscription.isStart("The first, the second.", of: saved))
        // A finished transcript whose segments were cleared for another language, or that says more than they do.
        #expect(!FileTranscription.isStart("The first, the second.", of: [:]))
        #expect(!FileTranscription.isStart("The first, the second. The third.", of: saved))
    }

    @Test func theTracksAPlayerPlaysAreRead() throws {
        for item in try Self.cases("heard") {
            let tracks = (item["tracks"] as! [[Any]]).map { (id: Int32(Self.int($0[0])), isOn: $0[1] as! Bool) }
            let groups = (item["alternatives"] as! [[NSNumber]]).map { $0.map(\.int32Value) }
            #expect(AudioFileDecoder.heard(tracks, alternatives: groups) == (item["expected"] as! [NSNumber]).map(\.int32Value), "\(item)")
        }
    }

    @Test func channelsMixWithoutWrappingRound() throws {
        for item in try Self.cases("mixed") {
            let samples = (item["samples"] as! [NSNumber]).map(\.int16Value)
            #expect(AudioFileDecoder.mixedDown(samples, channels: Self.int(item["channels"]))
                == (item["expected"] as! [NSNumber]).map(\.int16Value), "\(item)")
        }
    }

    // MARK: Reading odd files

    private func scratch() throws -> URL {
        let dir = FileManager.default.temporaryDirectory.appendingPathComponent("opentypeless-odd-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir
    }

    private func decoded(_ url: URL) async throws -> [Int16] {
        var all: [Int16] = []
        try await AudioFileDecoder.decode(url) { all += $0 }
        return all
    }

    /// Two seconds of PCM with a tone on channel `only`, its header plain: how many channels, not what they are.
    private func wav(rate: Int, channels: Int, only: Int) -> Data {
        var samples = [Int16](repeating: 0, count: rate * 2 * channels)
        for i in 0..<(rate * 2) { samples[i * channels + only] = Int16(16_000 * sin(2 * .pi * 440 * Double(i) / Double(rate))) }
        let bytes = samples.count * 2
        var data = Data("RIFF".utf8)
        data.appendLE(UInt32(36 + bytes))
        data += Data("WAVEfmt ".utf8)
        data.appendLE(UInt32(16))
        data.appendLE(UInt16(1))
        data.appendLE(UInt16(channels))
        data.appendLE(UInt32(rate))
        data.appendLE(UInt32(rate * channels * 2))
        data.appendLE(UInt16(channels * 2))
        data.appendLE(UInt16(16))
        data += Data("data".utf8)
        data.appendLE(UInt32(bytes))
        return data + samples.withUnsafeBytes { Data($0) }
    }

    /// A field recorder's file: one channel for each microphone. Only the first was heard.
    @Test(arguments: [(8_000, 1, 0), (44_100, 2, 1), (48_000, 4, 3), (96_000, 6, 5), (48_000, 8, 2)])
    func everyChannelIsHeard(_ rate: Int, _ channels: Int, _ only: Int) async throws {
        let dir = try scratch()
        defer { try? FileManager.default.removeItem(at: dir) }
        let url = dir.appendingPathComponent("🎙️" + String(repeating: "长", count: 60) + ".wav")
        try wav(rate: rate, channels: channels, only: only).write(to: url)
        let samples = try await decoded(url)
        #expect(abs(samples.count - 2 * AudioFormat.sampleRate) < 160)
        #expect(AudioLevel.rms(samples) > 0.05)
    }

    /// An MP3 with a variable bit rate and no header to say how long it is counts as long as its first second suggests;
    /// only that much of it was read.
    @Test func anMP3IsReadToItsEnd() async throws {
        let dir = try scratch()
        defer { try? FileManager.default.removeItem(at: dir) }
        let url = dir.appendingPathComponent("vbr.mp3")
        var data = Data()
        // Empty frames: 320 kbit/s, then 32.
        for (kilobits, code, count) in [(320, UInt8(14), 400), (32, UInt8(1), 2_000)] {
            var frame = Data(count: 144 * kilobits * 1000 / 44_100)
            frame.replaceSubrange(0..<4, with: [0xFF, 0xFB, code << 4, 0xC4])
            for _ in 0..<count { data += frame }
        }
        try data.write(to: url)
        let whole = 2_400.0 * 1_152 / 44_100
        #expect(abs(try await AudioFileDecoder.duration(of: url) - whole) < 0.5)
        #expect(abs(AudioFormat.seconds(forSampleCount: try await decoded(url).count) - whole) < 0.5)
    }

    /// A recorded call has each side on its own track: the second one's text was missing.
    @Test(arguments: [true, false])
    func everyTrackThatIsOnIsHeard(_ second: Bool) async throws {
        let dir = try scratch()
        defer { try? FileManager.default.removeItem(at: dir) }
        let composition = AVMutableComposition()
        // A track is only there as long as its asset is.
        var assets: [AVURLAsset] = []
        let length = CMTime(value: 4, timescale: 1)
        for (index, name) in ["a.wav", "b.wav"].enumerated() {
            // The first speaks for two seconds, then the other.
            var samples = [Int16](repeating: 0, count: 64_000)
            for i in 0..<32_000 { samples[index * 32_000 + i] = Int16(12_000 * sin(Double(i) * 0.2)) }
            let url = dir.appendingPathComponent(name)
            try WAV.encode(samples: samples).write(to: url)
            let asset = AVURLAsset(url: url)
            let source = try #require(try await asset.loadTracks(withMediaType: .audio).first)
            let track = try #require(composition.addMutableTrack(withMediaType: .audio, preferredTrackID: kCMPersistentTrackID_Invalid))
            try track.insertTimeRange(CMTimeRange(start: .zero, duration: length), of: source, at: .zero)
            assets.append(asset)
            if index == 1 { track.isEnabled = second }
        }
        let movie = dir.appendingPathComponent("call.mov")
        let export = try #require(AVAssetExportSession(asset: composition, presetName: AVAssetExportPresetPassthrough))
        try await export.export(to: movie, as: .mov)
        #expect(assets.count == 2)
        let samples = try await decoded(movie)
        #expect(abs(samples.count - 64_000) < 160)
        #expect(AudioLevel.rms(Array(samples[2_000..<30_000])) > 0.1)
        #expect((AudioLevel.rms(Array(samples[34_000..<62_000])) > 0.1) == second)
    }

    // MARK: Past 4 GB

    @Test func aRecordingPastFourGigabytesHasAHeader() throws {
        // It was a crash as the file was closed: 37 hours of sound, or a few of a damaged file.
        let header = WAV.header(dataByteCount: 5_000_000_000)
        #expect(header.count == 44 && Array(header[40..<44]) == [255, 255, 255, 255] && Array(header[4..<8]) == [255, 255, 255, 255])
        #expect(WAV.soundBytes(declared: .max, from: 44, fileSize: 5_000_000_044) == 5_000_000_000)
        // Written by something that let the number start again from 0.
        #expect(WAV.soundBytes(declared: 705_032_704, from: 44, fileSize: 5_000_000_044) == 5_000_000_000)
        #expect(WAV.soundBytes(declared: 100, from: 44, fileSize: 200) == 100)
        #expect(WAV.soundBytes(declared: 0, from: 44, fileSize: 200) == 156)
        #expect(WAV.soundBytes(declared: 300, from: 44, fileSize: 200) == 156)
    }
}
