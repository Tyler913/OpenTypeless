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

    private struct Folded: Sendable {
        let texts: [String]
        let bytes: [UInt8]
    }

    /// Folded texts by ID, with the texts they were folded from: a rebuild reuses the ones that didn't change.
    private var folded: [String: Folded] = [:]
    /// The documents' IDs, in their order.
    private var ids: [String] = []
    /// Every document's folded texts in UTF-8, each followed by a 0 (which nothing typed contains).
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
        var total = 0
        var entries: [Folded] = []
        entries.reserveCapacity(documents.count)
        for document in documents {
            let entry: Folded
            if let known = folded[document.id] ?? next.folded[document.id], known.texts == document.texts {
                entry = known
            } else {
                entry = Folded(texts: document.texts, bytes: Self.fold(document.texts.joined(separator: Self.fieldSeparator)))
            }
            next.folded[document.id] = entry
            next.ids.append(document.id)
            next.starts.append(total)
            total += entry.bytes.count + 1
            entries.append(entry)
        }
        next.buffer.reserveCapacity(total)
        for entry in entries {
            next.buffer.append(contentsOf: entry.bytes)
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
                guard let base = haystack.baseAddress, let patternBase = pattern.baseAddress else { return }
                var offset = 0
                while offset < haystack.count,
                      let hit = memmem(base + offset, haystack.count - offset, patternBase, pattern.count) {
                    let document = documentIndex(at: base.distance(to: UnsafeRawPointer(hit)))
                    found.append(ids[document])
                    // On to the next document: one hit is enough.
                    offset = document + 1 < starts.count ? starts[document + 1] : haystack.count
                }
            }
        }
        return found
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
    static let fieldSeparator = "\u{1F}"

    /// `text` compatibility-decomposed, in lower case, without accents (non-spacing marks), each run of white space a
    /// single space, in UTF-8: "Café\n  Crème" → "cafe creme". As the settings search folds (`SettingsIndex`), with the
    /// common scripts' letters let through without looking up their category, which is most of the time spent.
    public static func fold(_ text: String) -> [UInt8] {
        var bytes: [UInt8] = []
        bytes.reserveCapacity(text.utf8.count)
        var lastWasSpace = false
        for scalar in text.decomposedStringWithCompatibilityMapping.lowercased().unicodeScalars {
            let value = scalar.value
            if value < 0x80 {
                // ASCII: its white space by hand, every other character as it is.
                if value == 0x20 || (value >= 0x09 && value <= 0x0D) {
                    if !lastWasSpace { bytes.append(0x20) }
                    lastWasSpace = true
                } else {
                    bytes.append(UInt8(value))
                    lastWasSpace = false
                }
                continue
            }
            // CJK ideographs and Hangul syllables are neither marks nor white space.
            let plainLetter = (0x4E00...0x9FFF).contains(value) || (0xAC00...0xD7AF).contains(value)
            if !plainLetter {
                if scalar.properties.generalCategory == .nonspacingMark { continue }
                if scalar.properties.isWhitespace {
                    if !lastWasSpace { bytes.append(0x20) }
                    lastWasSpace = true
                    continue
                }
            }
            UTF8.encode(scalar) { bytes.append($0) }
            lastWasSpace = false
        }
        return bytes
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
