#if canImport(AVFoundation)
import AVFoundation
import Foundation

/// Reads the sound of an audio or video file (m4a, mp3, wav, aiff, caf, mp4, mov… whatever AVFoundation plays) as
/// 16 kHz mono 16-bit samples, a block at a time: the app writes them to the record's recording as they come, so an hour
/// of audio is never all in memory, and the command line's `--transcribe-file` collects them (`load`). What's read is what
/// a player plays: of several audio tracks those that are switched on (`heard`), mixed, with their channels, down to one.
public enum AudioFileDecoder {
    /// The file's length in seconds, once it's known to have an audio track AVFoundation can open; otherwise why not
    /// (a `FileTranscriptionError`).
    public static func duration(of url: URL) async throws -> Double {
        let (asset, _) = try await audioTracks(of: url)
        let seconds = (try? await asset.load(.duration))?.seconds ?? 0
        let bytes = (try? url.resourceValues(forKeys: [.fileSizeKey]))?.fileSize ?? 0
        return FileTranscription.believableSeconds(seconds, fileBytes: Int64(bytes))
    }

    /// Which of a file's audio tracks a player plays at once, by their IDs: those switched on, but only the first of any
    /// that stand in for each other (`alternatives`: a film's languages). A screen recording has the microphone and the
    /// computer's sound side by side, and reading only the first left out whoever spoke on the other. The first track when
    /// none is on.
    static func heard(_ tracks: [(id: Int32, isOn: Bool)], alternatives: [[Int32]]) -> [Int32] {
        var heard: [Int32] = []
        for track in tracks where track.isOn {
            let replaced = alternatives.contains { group in group.contains(track.id) && heard.contains(where: group.contains) }
            if !replaced { heard.append(track.id) }
        }
        return heard.isEmpty ? tracks.prefix(1).map(\.id) : heard
    }

    /// `samples` with `channels` channels side by side, mixed down to one the way AVFoundation mixes stereo: no speaker
    /// gets much softer, however many microphones there were.
    static func mixedDown(_ samples: [Int16], channels: Int) -> [Int16] {
        guard channels > 1 else { return samples }
        let share = 1 / Double(channels).squareRoot()
        return (0..<(samples.count / channels)).map { frame in
            let sum = samples[(frame * channels)..<((frame + 1) * channels)].reduce(0) { $0 + Int($1) }
            return Int16(max(-32_768, min(32_767, (Double(sum) * share).rounded())))
        }
    }

    /// Hands the whole sound of `url` to `onSamples`, a block of a few thousand samples at a time, and returns how many
    /// samples there were. Throws a `FileTranscriptionError` when the file can't be read (or what `onSamples` threw),
    /// and `CancellationError` when the task is cancelled.
    @discardableResult
    public static func decode(_ url: URL, onSamples: ([Int16]) throws -> Void) async throws -> Int {
        let (asset, tracks) = try await audioTracks(of: url)
        let reader: AVAssetReader
        do {
            reader = try AVAssetReader(asset: asset)
        } catch {
            throw FileTranscriptionError.reading(error)
        }
        // Converted to mono by AVFoundation, except channels nobody said the places of (a field recorder's, one per
        // microphone): of those it would take the first and drop the others.
        let apart = tracks.count == 1 ? try await unplacedChannels(tracks[0]) : 1
        var layout = AudioChannelLayout()
        layout.mChannelLayoutTag = apart > 1 ? kAudioChannelLayoutTag_DiscreteInOrder | UInt32(apart) : kAudioChannelLayoutTag_Mono
        let settings: [String: Any] = [
            AVFormatIDKey: kAudioFormatLinearPCM,
            AVSampleRateKey: AudioFormat.sampleRate,
            AVNumberOfChannelsKey: apart,
            AVChannelLayoutKey: Data(bytes: &layout, count: MemoryLayout<AudioChannelLayout>.size),
            AVLinearPCMBitDepthKey: 16,
            AVLinearPCMIsFloatKey: false,
            AVLinearPCMIsBigEndianKey: false,
            AVLinearPCMIsNonInterleaved: false,
        ]
        let output = tracks.count == 1 ? AVAssetReaderTrackOutput(track: tracks[0], outputSettings: settings)
            : AVAssetReaderAudioMixOutput(audioTracks: tracks, audioSettings: settings)
        output.alwaysCopiesSampleData = false
        guard reader.canAdd(output) else { throw FileTranscriptionError.unsupported(nil) }
        reader.add(output)
        let reading = Reading(reader: reader, output: output)
        guard await reading.start() else {
            throw FileTranscriptionError.reading(reader.error ?? CocoaError(.fileReadUnknown))
        }
        var total = 0
        do {
            while true {
                try Task.checkCancellation()
                guard let block = try await reading.next() else { break }
                guard !block.isEmpty else { continue }
                let mono = mixedDown(block, channels: apart)
                try onSamples(mono)
                total += mono.count
            }
        } catch {
            reading.cancel()
            throw error
        }
        if reader.status == .failed {
            // Its drive went away, or it was deleted: not a damaged file, as AVFoundation puts it.
            guard FileManager.default.fileExists(atPath: url.path) else { throw FileTranscriptionError.notFound }
            throw FileTranscriptionError.reading(reader.error ?? CocoaError(.fileReadUnknown))
        }
        try Task.checkCancellation()
        return total
    }

    /// An AVAssetReader asked on a queue of its own. Asking it for the next block holds the thread until the block is
    /// decoded, and AVFoundation may need Swift concurrency's shared threads to get there: asked from one of those, a few
    /// files read at once can take every one of them and never finish (CI's three-core runners did). So the reading
    /// happens here, and the task only waits for it.
    private final class Reading: @unchecked Sendable {
        private let reader: AVAssetReader
        private let output: AVAssetReaderOutput
        private let queue = DispatchQueue(label: "OpenTypeless.AudioFileDecoder")

        init(reader: AVAssetReader, output: AVAssetReaderOutput) {
            self.reader = reader
            self.output = output
        }

        func start() async -> Bool {
            await withCheckedContinuation { continuation in
                queue.async { continuation.resume(returning: self.reader.startReading()) }
            }
        }

        /// The next block of samples (empty when a buffer had none), or nil at the end. Cancelling the task cancels the
        /// reading, which lets a decoder that hangs go, so Cancel always ends a file's reading.
        func next() async throws -> [Int16]? {
            try await withTaskCancellationHandler {
                try await nextBlock()
            } onCancel: {
                reader.cancelReading()
            }
        }

        private func nextBlock() async throws -> [Int16]? {
            try await withCheckedThrowingContinuation { continuation in
                queue.async {
                    guard let buffer = self.output.copyNextSampleBuffer() else { return continuation.resume(returning: nil) }
                    guard let block = CMSampleBufferGetDataBuffer(buffer) else { return continuation.resume(returning: []) }
                    var samples = [Int16](repeating: 0, count: CMBlockBufferGetDataLength(block) / 2)
                    guard !samples.isEmpty else { return continuation.resume(returning: []) }
                    let status = samples.withUnsafeMutableBytes {
                        CMBlockBufferCopyDataBytes(block, atOffset: 0, dataLength: $0.count, destination: $0.baseAddress!)
                    }
                    if status == kCMBlockBufferNoErr {
                        continuation.resume(returning: samples)
                    } else {
                        continuation.resume(throwing: FileTranscriptionError.unsupported(nil))
                    }
                }
            }
        }

        func cancel() {
            queue.async { self.reader.cancelReading() }
        }
    }

    /// The whole sound of `url` at once, for the command line (the app streams it with `decode`).
    public static func load(_ url: URL) async throws -> [Int16] {
        var samples: [Int16] = []
        try await decode(url) { samples.append(contentsOf: $0) }
        return samples
    }

    /// The file's audio tracks a player plays (see `heard`). A file AVFoundation opens with tracks but none of them audio
    /// (a silent video) has no audio track; one it opens with no tracks at all, or not at all, isn't a media file it can
    /// read; a copy-protected one can't be read either, and says so.
    private static func audioTracks(of url: URL) async throws -> (AVURLAsset, [AVAssetTrack]) {
        try checkReadable(url)
        // Precise, or an MP3 with a variable bit rate that doesn't say how long it is counts as long as its first second
        // suggests, and is only read that far: of one of 219 s, 31 were.
        let asset = AVURLAsset(url: url, options: [AVURLAssetPreferPreciseDurationAndTimingKey: true])
        do {
            let all = try await asset.load(.tracks)
            let audio = try await asset.loadTracks(withMediaType: .audio)
            guard !audio.isEmpty else {
                throw all.isEmpty ? FileTranscriptionError.unsupported(nil) : FileTranscriptionError.noAudioTrack
            }
            // Bought music and rented films: AVAssetReader can't read them, and would only say it failed.
            if try await asset.load(.hasProtectedContent) { throw FileTranscriptionError.protected }
            guard audio.count > 1 else { return (asset, audio) }
            var switches: [(id: Int32, isOn: Bool)] = []
            for track in audio { switches.append((id: track.trackID, isOn: try await track.load(.isEnabled))) }
            let groups = try await asset.load(.trackGroups).map { $0.trackIDs.map(\.int32Value) }
            let ids = heard(switches, alternatives: groups)
            return (asset, audio.filter { ids.contains($0.trackID) })
        } catch {
            throw FileTranscriptionError.reading(error)
        }
    }

    /// How many channels `track` has when there are more than two and the file doesn't say what they are (left, centre…);
    /// 1 when AVFoundation can mix them.
    private static func unplacedChannels(_ track: AVAssetTrack) async throws -> Int {
        guard let format = try? await track.load(.formatDescriptions).first,
              let channels = CMAudioFormatDescriptionGetStreamBasicDescription(format)?.pointee.mChannelsPerFrame,
              channels > 2, channels <= 64 else { return 1 }
        var size = 0
        guard let layout = CMAudioFormatDescriptionGetChannelLayout(format, sizeOut: &size), size > 0 else { return Int(channels) }
        let tag = layout.pointee.mChannelLayoutTag
        let isPlaced = tag & 0xFFFF_0000 != kAudioChannelLayoutTag_DiscreteInOrder & 0xFFFF_0000
            && tag & 0xFFFF_0000 != kAudioChannelLayoutTag_Unknown & 0xFFFF_0000
            && !(tag == kAudioChannelLayoutTag_UseChannelBitmap && layout.pointee.mChannelBitmap.rawValue == 0)
        return isPlaced ? 1 : Int(channels)
    }

    /// Tells a missing file and one the user may not read apart from a damaged one, which AVFoundation doesn't.
    private static func checkReadable(_ url: URL) throws {
        guard FileManager.default.fileExists(atPath: url.path) else { throw FileTranscriptionError.notFound }
        do {
            try FileHandle(forReadingFrom: url).close()
        } catch {
            throw FileTranscriptionError.reading(error)
        }
    }
}
#endif
