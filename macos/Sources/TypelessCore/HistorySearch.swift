import Foundation

/// History's search over every dictation kept (WO-56): text is kept forever, so a daily user has thousands. Each
/// dictation's texts are folded once (compatibility-decomposed, lower case, without accents, white space as single
/// spaces, as the settings search compares them) and laid end to end in one buffer, so a keystroke is one scan of that
/// buffer rather than three case-insensitive comparisons per dictation. Built and searched off the main thread; a
/// rebuild after a change folds only the dictations whose texts changed. The same on Windows (`HistorySearchIndex`).
public struct HistorySearchIndex: Sendable {
    /// One dictation: its ID and the texts a search looks in (what went in, the clean-up, the transcript, a file's name).
    public struct Document: Sendable, Equatable {
        public let id: String
        public let texts: [String]

        public init(id: String, texts: [String]) {
            self.id = id
            self.texts = texts
        }
    }

    /// Where a document's folded texts are in `buffer`, with the texts they were folded from.
    private struct Folded: Sendable {
        let texts: [String]
        let range: Range<Int>
    }

    /// Each document's place in `buffer` by ID: a rebuild copies the ones whose texts didn't change rather than fold
    /// them again.
    private var folded: [String: Folded] = [:]
    /// The documents' IDs, in their order.
    private var ids: [String] = []
    /// Every document's folded texts in UTF-8, each followed by a 0 (which nothing typed contains). Each is held only
    /// here, once.
    private var buffer: [UInt8] = []
    /// Where each document starts in `buffer`.
    private var starts: [Int] = []

    public init() {}

    /// How many documents it holds.
    public var count: Int { ids.count }

    /// An index of `documents`, in their order, folding only those whose texts aren't already folded here.
    public func updated(_ documents: [Document]) -> HistorySearchIndex {
        var next = HistorySearchIndex()
        next.folded.reserveCapacity(documents.count)
        next.ids.reserveCapacity(documents.count)
        next.starts.reserveCapacity(documents.count)
        next.buffer.reserveCapacity(buffer.count + buffer.count / 8)
        for document in documents {
            let start = next.buffer.count
            if let known = folded[document.id], known.texts == document.texts {
                next.buffer.append(contentsOf: buffer[known.range])
            } else {
                // Each text folded straight into the buffer, the separator between them: the same bytes as folding
                // them joined, since the separator is plain ASCII and ends a run of white space.
                for (number, text) in document.texts.enumerated() {
                    if number > 0 { next.buffer.append(Self.fieldSeparatorByte) }
                    Self.fold(text, into: &next.buffer)
                }
            }
            next.folded[document.id] = Folded(texts: document.texts, range: start..<next.buffer.count)
            next.ids.append(document.id)
            next.starts.append(start)
            next.buffer.append(0)
        }
        return next
    }

    /// The IDs of the documents that hold `query` (folded the same way), in the documents' order; nil when it's blank.
    public func matches(_ query: String) -> [String]? {
        let needle = Self.fold(query.trimmingCharacters(in: .whitespacesAndNewlines))
        guard !needle.isEmpty else { return nil }
        var found: [String] = []
        buffer.withUnsafeBytes { haystack in
            needle.withUnsafeBytes { pattern in
                var offset = 0
                while offset < haystack.count, let hit = Self.find(pattern, in: haystack, from: offset) {
                    let document = self.documentIndex(at: hit)
                    found.append(self.ids[document])
                    // On to the next document: one hit is enough.
                    offset = document + 1 < self.starts.count ? self.starts[document + 1] : haystack.count
                }
            }
        }
        return found
    }

    /// Where `needle` first is in `haystack` at or after `offset`. Not `memmem`: Apple's is a byte-by-byte loop, about
    /// 7 times slower over History's buffer than this (WO-64), which is what .NET's `IndexOf` does: 16 positions at a
    /// time, the needle's first byte compared there and its last byte `needle.count - 1` further on, and only where
    /// both agree the whole needle.
    static func find(_ needle: UnsafeRawBufferPointer, in haystack: UnsafeRawBufferPointer, from offset: Int) -> Int? {
        let length = needle.count
        guard length > 0, offset >= 0, haystack.count - offset >= length,
              let base = haystack.baseAddress, let pattern = needle.baseAddress else { return nil }
        let first = pattern.load(as: UInt8.self)
        if length == 1 {
            guard let hit = memchr(base + offset, Int32(first), haystack.count - offset) else { return nil }
            return base.distance(to: UnsafeRawPointer(hit))
        }
        let last = pattern.load(fromByteOffset: length - 1, as: UInt8.self)
        // The last place the needle can start.
        let end = haystack.count - length
        let firsts = SIMD16<UInt8>(repeating: first)
        let lasts = SIMD16<UInt8>(repeating: last)
        var position = offset
        // Both loads stay in the buffer: at the last block, position is at most end - 15, so the second load's last
        // byte is at most end + length - 1, the buffer's last.
        while position + 16 <= end + 1 {
            let heads = base.loadUnaligned(fromByteOffset: position, as: SIMD16<UInt8>.self)
            let tails = base.loadUnaligned(fromByteOffset: position + length - 1, as: SIMD16<UInt8>.self)
            let both = (heads .== firsts) .& (tails .== lasts)
            // The mask's 16 lanes as two words, rather than `any(both)`, which needn't compile to one instruction.
            let words = unsafeBitCast(both, to: SIMD2<UInt64>.self)
            if words[0] | words[1] != 0 {
                for lane in 0..<16 where both[lane] {
                    if memcmp(base + position + lane, pattern, length) == 0 { return position + lane }
                }
            }
            position += 16
        }
        while position <= end {
            if base.load(fromByteOffset: position, as: UInt8.self) == first,
               memcmp(base + position, pattern, length) == 0 {
                return position
            }
            position += 1
        }
        return nil
    }

    /// The document whose bytes include `position`: the last one starting at or before it.
    private func documentIndex(at position: Int) -> Int {
        var low = 0, high = starts.count - 1
        while low < high {
            let middle = (low + high + 1) / 2
            if starts[middle] <= position { low = middle } else { high = middle - 1 }
        }
        return low
    }

    /// Between a document's texts: a control character nothing typed contains, so a query can't match across two.
    static let fieldSeparatorByte: UInt8 = 0x1F

    /// `text` compatibility-decomposed, in lower case, without accents (non-spacing marks), each run of white space a
    /// single space, in UTF-8: "Café\n  Crème" → "cafe creme". As the settings search folds (`SettingsIndex`).
    public static func fold(_ text: String) -> [UInt8] {
        var bytes: [UInt8] = []
        bytes.reserveCapacity(text.utf8.count)
        fold(text, into: &bytes)
        return bytes
    }

    /// `fold(text)` appended to `bytes`.
    ///
    /// Most of what is dictated is ASCII, CJK ideographs and their punctuation, which decomposition and lower case leave
    /// as they are (or, for full-width forms, map to ASCII). Those are folded here one by one; only the runs of other
    /// characters go through Foundation's decomposition and lower case, which were most of the time an index took
    /// (WO-64). The result is the same as folding the whole text at once: every character folded here is a starter
    /// (combining class 0), so decomposition never reorders across it, and lower case maps each character on its own.
    static func fold(_ text: String, into bytes: inout [UInt8]) {
        // No reserveCapacity here: called once per text on the same growing buffer, it would reallocate every time.
        var lastWasSpace = false
        let scalars = text.unicodeScalars
        // Where the run of characters still to be folded by Foundation starts, if one is open.
        var pending: String.UnicodeScalarView.Index?
        var index = scalars.startIndex
        while index != scalars.endIndex {
            let value = scalars[index].value
            var ascii: UInt32?
            if value < 0x80 {
                ascii = value
            } else if value >= 0xFF01, value <= 0xFF5E {
                // Full-width ASCII: its compatibility decomposition is the ASCII character 0xFEE0 below.
                ascii = value - 0xFEE0
            } else if !isKeptAsIs(value) {
                if pending == nil { pending = index }
                index = scalars.index(after: index)
                continue
            }
            if let start = pending {
                foldSlowly(String(String.UnicodeScalarView(scalars[start..<index])), into: &bytes, lastWasSpace: &lastWasSpace)
                pending = nil
            }
            if let ascii {
                appendASCII(ascii >= 0x41 && ascii <= 0x5A ? ascii + 0x20 : ascii, to: &bytes, lastWasSpace: &lastWasSpace)
            } else {
                // Between U+0800 and U+FFFF: three bytes of UTF-8.
                bytes.append(UInt8(0xE0 | (value >> 12)))
                bytes.append(UInt8(0x80 | ((value >> 6) & 0x3F)))
                bytes.append(UInt8(0x80 | (value & 0x3F)))
                lastWasSpace = false
            }
            index = scalars.index(after: index)
        }
        if let start = pending {
            foldSlowly(String(String.UnicodeScalarView(scalars[start...])), into: &bytes, lastWasSpace: &lastWasSpace)
        }
    }

    /// Characters that decomposition and lower case leave as they are and that are neither marks nor white space
    /// (checked against Unicode's data): CJK ideographs, CJK punctuation and brackets, dashes and quotation marks.
    private static func isKeptAsIs(_ value: UInt32) -> Bool {
        switch value {
        case 0x4E00...0x9FFF, 0x3001...0x3003, 0x3008...0x3011, 0x3014...0x301F, 0x2013...0x2016, 0x2018...0x2023:
            return true
        default:
            return false
        }
    }

    /// An ASCII character, already in lower case: its white space by hand, every other character as it is.
    @inline(__always)
    private static func appendASCII(_ value: UInt32, to bytes: inout [UInt8], lastWasSpace: inout Bool) {
        if value == 0x20 || (value >= 0x09 && value <= 0x0D) {
            if !lastWasSpace { bytes.append(0x20) }
            lastWasSpace = true
        } else {
            bytes.append(UInt8(value))
            lastWasSpace = false
        }
    }

    /// `run` decomposed and in lower case by Foundation, then without marks and with its white space as single spaces.
    private static func foldSlowly(_ run: String, into bytes: inout [UInt8], lastWasSpace: inout Bool) {
        for scalar in run.decomposedStringWithCompatibilityMapping.lowercased().unicodeScalars {
            let value = scalar.value
            if value < 0x80 {
                appendASCII(value, to: &bytes, lastWasSpace: &lastWasSpace)
                continue
            }
            if scalar.properties.generalCategory == .nonspacingMark { continue }
            if scalar.properties.isWhitespace {
                if !lastWasSpace { bytes.append(0x20) }
                lastWasSpace = true
                continue
            }
            UTF8.encode(scalar) { bytes.append($0) }
            lastWasSpace = false
        }
    }
}

/// How History reads its dictations at launch without holding up the main thread (WO-56): the newest
/// `firstPage` there, so the window, the panel and Paste Last have them at once, and the rest on a background thread,
/// spread over the cores. Record IDs, and so their folders' names, start with the local time
/// (`yyyyMMdd-HHmmss-XXXX`), so the newest sort last by name. The same on Windows (`HistoryLoading`).
public enum HistoryLoading {
    /// How many of the newest dictations are read on the main thread at launch: History's first screens and more.
    public static let firstPage = 200

    /// `names` newest first (by name, see above), cut after the first `first`.
    public static func split(_ names: [String], first: Int = firstPage) -> (first: [String], others: [String]) {
        let ordered = names.sorted(by: >)
        let cut = min(first, ordered.count)
        return (Array(ordered[..<cut]), Array(ordered[cut...]))
    }

    /// `load` of every item, spread over the cores, in the items' order. `load` must be safe to call from several
    /// threads at once (reading and decoding a file is).
    public static func concurrentMap<T>(_ items: [String], _ load: (String) -> T?) -> [T?] {
        guard items.count > 1 else { return items.map(load) }
        var results = [T?](repeating: nil, count: items.count)
        let lanes = min(items.count, max(1, ProcessInfo.processInfo.activeProcessorCount) * 2)
        results.withUnsafeMutableBufferPointer { buffer in
            let output = buffer
            DispatchQueue.concurrentPerform(iterations: lanes) { lane in
                // Interleaved, so each lane gets old and new, large and small alike.
                var index = lane
                while index < items.count {
                    output[index] = load(items[index])
                    index += lanes
                }
            }
        }
        return results
    }
}
