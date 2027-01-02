import Foundation

public enum AudioFormat {
    /// Everything downstream works on 16 kHz mono signed 16-bit PCM.
    public static let sampleRate = 16_000
    public static let bytesPerSample = 2

    public static func seconds(forSampleCount count: Int) -> Double {
        Double(count) / Double(sampleRate)
    }

    public static func sampleCount(forSeconds seconds: Double) -> Int {
        Int(seconds * Double(sampleRate))
    }
}

public enum WAV {
    /// 44-byte canonical RIFF header followed by little-endian PCM16 samples.
    public static func encode(samples: [Int16], sampleRate: Int = AudioFormat.sampleRate) -> Data {
        var data = header(dataByteCount: samples.count * 2, sampleRate: sampleRate)
        data.reserveCapacity(44 + samples.count * 2)
        samples.withUnsafeBufferPointer { buffer in
            // Apple Silicon and Intel are both little-endian, so the raw buffer is already in WAV order.
            data.append(UnsafeBufferPointer(start: UnsafeRawPointer(buffer.baseAddress!)
                .assumingMemoryBound(to: UInt8.self), count: buffer.count * 2))
        }
        return data
    }

    public static func header(dataByteCount: Int, sampleRate: Int = AudioFormat.sampleRate) -> Data {
        let channels: UInt16 = 1
        let bitsPerSample: UInt16 = 16
        let byteRate = UInt32(sampleRate) * UInt32(channels) * UInt32(bitsPerSample) / 8
        let blockAlign = channels * bitsPerSample / 8

        var data = Data(capacity: 44)
        data.append(contentsOf: Array("RIFF".utf8))
        data.appendLE(size(36 + dataByteCount))
        data.append(contentsOf: Array("WAVE".utf8))
        data.append(contentsOf: Array("fmt ".utf8))
        data.appendLE(UInt32(16))
        data.appendLE(UInt16(1)) // PCM
        data.appendLE(channels)
        data.appendLE(UInt32(sampleRate))
        data.appendLE(byteRate)
        data.appendLE(blockAlign)
        data.appendLE(bitsPerSample)
        data.append(contentsOf: Array("data".utf8))
        data.appendLE(size(dataByteCount))
        return data
    }

    /// `bytes` as a WAV's header can say it: past 4 GB (37 hours) it can't, and 0xFFFFFFFF stands for "the rest of the file",
    /// as streaming writers put it.
    static func size(_ bytes: Int) -> UInt32 { UInt32(clamping: bytes) }

    /// How many bytes of samples there are from `body` on in a file of `fileSize` whose header says `declared`: that many,
    /// or the rest of the file where the header can't be right. It says 0 in a recording that was never finalized (the app
    /// quit or crashed mid-way), 0xFFFFFFFF from a streaming writer, more than there is in a file that was cut off, and in
    /// one past 4 GB what was left over when the number started again from 0.
    static func soundBytes(declared: UInt32, from body: Int, fileSize: Int) -> Int {
        let isKnown = declared != 0 && declared != UInt32.max && body + Int(declared) <= fileSize && fileSize <= Int(UInt32.max)
        return isKnown ? Int(declared) : fileSize - body
    }

    /// Reads PCM16 mono samples back out of a canonical WAV (as written by `encode` / `WAVFileWriter`).
    public static func decodeSamples(_ data: Data) -> [Int16]? {
        guard data.count >= 44,
              data.prefix(4) == Data("RIFF".utf8),
              data.subdata(in: 8..<12) == Data("WAVE".utf8) else { return nil }
        // Walk chunks to find "data" so files with extra chunks (e.g. from `afconvert`) still work.
        var offset = 12
        while offset + 8 <= data.count {
            let id = data.subdata(in: offset..<(offset + 4))
            let declared = data.readLE32(at: offset + 4)
            let size = Int(declared)
            let body = offset + 8
            if id == Data("data".utf8) {
                let count = soundBytes(declared: declared, from: body, fileSize: data.count) / 2
                var samples = [Int16](repeating: 0, count: count)
                _ = samples.withUnsafeMutableBytes { dest in
                    data.copyBytes(to: dest, from: body..<(body + count * 2))
                }
                return samples
            }
            offset = body + size + (size % 2)
        }
        return nil
    }
}

/// Streams samples to disk as they arrive so a crash mid-recording never loses audio.
public final class WAVFileWriter {
    /// nil when the file couldn't be made (see `init(url:failure:)`).
    private let handle: FileHandle?
    private var dataBytes = 0
    public let url: URL
    private var firstFailure: Error?
    /// Where the writing happens when appending mustn't wait for it; nil when it happens on the spot.
    private let queue: DispatchQueue?
    /// Nothing that was said reached the file, for want of room or permission: what there is of it is no recording.
    public var isEmptyHanded: Bool { onQueue { firstFailure != nil && dataBytes == 0 } }
    /// The first write that failed (the disk filled up, the drive went away). Nothing more is written after it: the
    /// dictation goes on from the audio in memory, and the file keeps what reached it.
    public var failure: Error? { onQueue { firstFailure } }

    /// `appendsLater`: for a recording, whose samples come on the audio thread: a disk that stalls (one waking up, a
    /// network volume, a full cache) would hold that thread up, and the microphone's buffers would be lost meanwhile. Each
    /// block is then written by a queue of the file's own, in order, and everything else here waits for what's queued.
    public init(url: URL, appendsLater: Bool = false) throws {
        self.url = url
        queue = appendsLater ? DispatchQueue(label: "OpenTypeless.recordingFile", qos: .userInitiated) : nil
        // On a full disk it can be there without the header.
        guard FileManager.default.createFile(atPath: url.path, contents: WAV.header(dataByteCount: 0)) else {
            throw CocoaError(.fileWriteUnknown, userInfo: [NSFilePathErrorKey: url.path])
        }
        let handle = try FileHandle(forWritingTo: url)
        try handle.seekToEnd()
        self.handle = handle
    }

    /// Stands in for a file that couldn't be made, so a dictation goes on without one: everything given to it is dropped.
    public init(url: URL, failure: Error) {
        self.url = url
        firstFailure = failure
        queue = nil
        handle = nil
    }

    private func onQueue<T>(_ work: () -> T) -> T {
        if let queue { return queue.sync(execute: work) }
        return work()
    }

    public func append(_ samples: [Int16]) {
        guard !samples.isEmpty else { return }
        if let queue { queue.async { self.write(samples) } } else { write(samples) }
    }

    private func write(_ samples: [Int16]) {
        guard firstFailure == nil, let handle else { return }
        let bytes = samples.withUnsafeBytes { Data($0) }
        // The throwing calls: the old `write(_:)` raises an Objective-C exception on a full disk, which kills the app.
        do {
            try handle.write(contentsOf: bytes)
            dataBytes += bytes.count
        } catch {
            firstFailure = error
        }
    }

    /// Patches the RIFF/data sizes so the file is valid. Safe to call more than once.
    public func finalize() {
        onQueue {
            writeSizes()
            do {
                try handle?.synchronize()
            } catch {
                if firstFailure == nil { firstFailure = error }
            }
        }
    }

    /// The sizes in the header, as far as the file has got.
    private func writeSizes() {
        guard let handle else { return }
        do {
            try handle.seek(toOffset: 4)
            try handle.write(contentsOf: Data(le: WAV.size(36 + dataBytes)))
            try handle.seek(toOffset: 40)
            try handle.write(contentsOf: Data(le: WAV.size(dataBytes)))
            try handle.seekToEnd()
        } catch {
            // The header keeps saying 0 bytes, which `WAV.decodeSamples` reads as "to the end of the file".
            if firstFailure == nil { firstFailure = error }
        }
    }

    public func close() {
        finalize()
        try? handle?.close()
    }

    /// `close` without holding up the caller (WO-208): the header is right once this returns, but waiting for the disk to
    /// take the file, and letting go of it, happen on another thread. Nothing is appended after it.
    public func closeLater() {
        onQueue { writeSizes() }
        guard let handle else { return }
        DispatchQueue.global(qos: .utility).async {
            try? handle.synchronize()
            try? handle.close()
        }
    }
}

/// Reads a 16 kHz mono PCM16 WAV (as `WAVFileWriter` writes it) a block at a time, so a recording an hour long is never
/// all in memory: a transcribed file's recording is handed to the pipeline this way (see FileTranscription).
public final class WAVFileReader {
    public enum ReadError: Error, Equatable {
        /// Not a WAV, or not 16 kHz mono 16-bit PCM.
        case unsupportedFormat
    }

    /// How many samples the file holds.
    public let sampleCount: Int
    private let handle: FileHandle
    private var remaining: Int

    public init(url: URL) throws {
        handle = try FileHandle(forReadingFrom: url)
        do {
            let fileSize = Int(try handle.seekToEnd())
            try handle.seek(toOffset: 0)
            guard let riff = try handle.read(upToCount: 12), riff.count == 12,
                  riff.prefix(4) == Data("RIFF".utf8), riff.subdata(in: 8..<12) == Data("WAVE".utf8)
            else { throw ReadError.unsupportedFormat }
            // Walks the chunks to "data", checking "fmt " on the way (files from other writers carry extra chunks).
            var offset = 12
            var formatOK = false
            var dataBytes: Int?
            while offset + 8 <= fileSize {
                try handle.seek(toOffset: UInt64(offset))
                guard let header = try handle.read(upToCount: 8), header.count == 8 else { break }
                let declared = header.readLE32(at: 4)
                let body = offset + 8
                if header.prefix(4) == Data("fmt ".utf8) {
                    guard let format = try handle.read(upToCount: 16), format.count == 16 else { break }
                    let tag = UInt16(format[0]) | UInt16(format[1]) << 8
                    let channels = UInt16(format[2]) | UInt16(format[3]) << 8
                    let rate = format.readLE32(at: 4)
                    let bits = UInt16(format[14]) | UInt16(format[15]) << 8
                    // 1 = PCM; 0xFFFE = WAVE_FORMAT_EXTENSIBLE, which some writers use for plain PCM too.
                    formatOK = (tag == 1 || tag == 0xFFFE) && channels == 1 && rate == UInt32(AudioFormat.sampleRate) && bits == 16
                } else if header.prefix(4) == Data("data".utf8) {
                    dataBytes = WAV.soundBytes(declared: declared, from: body, fileSize: fileSize)
                    break
                }
                offset = body + Int(declared) + Int(declared % 2)
            }
            guard formatOK, let dataBytes else { throw ReadError.unsupportedFormat }
            remaining = dataBytes - dataBytes % 2
            sampleCount = remaining / 2
        } catch {
            try? handle.close()
            throw error
        }
    }

    deinit { try? handle.close() }

    /// The next block of at most `maxSamples` samples; nil once the whole file has been read.
    public func read(maxSamples: Int) throws -> [Int16]? {
        guard remaining > 0 else { return nil }
        let wanted = min(remaining, max(1, maxSamples) * 2)
        guard let data = try handle.read(upToCount: wanted), data.count >= 2 else {
            remaining = 0
            return nil
        }
        remaining -= data.count
        var samples = [Int16](repeating: 0, count: data.count / 2)
        _ = samples.withUnsafeMutableBytes { data.copyBytes(to: $0, count: $0.count) }
        return samples
    }
}

extension Data {
    mutating func appendLE<T: FixedWidthInteger>(_ value: T) {
        append(Data(le: value))
    }

    init<T: FixedWidthInteger>(le value: T) {
        var little = value.littleEndian
        self = Swift.withUnsafeBytes(of: &little) { Data($0) }
    }

    func readLE32(at offset: Int) -> UInt32 {
        var value: UInt32 = 0
        for i in 0..<4 { value |= UInt32(self[self.startIndex + offset + i]) << (8 * i) }
        return value
    }
}
