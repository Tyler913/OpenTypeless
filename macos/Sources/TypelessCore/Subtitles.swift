import Foundation

/// Where one chunk of a transcribed file is in its recording, in seconds (WO-153): kept on the History entry so its
/// transcript can be timed as subtitles. The same as the Windows app's.
public struct ChunkTime: Codable, Equatable, Sendable {
    /// The chunk's index, as its transcript is keyed in the entry's chunk texts.
    public var index: Int
    public var start: Double
    public var end: Double

    public init(index: Int, start: Double, end: Double) {
        self.index = index
        self.start = start
        self.end = end
    }
}

/// One subtitle: from `start` to `end` in milliseconds, its lines joined by "\n".
public struct SubtitleCue: Equatable, Sendable {
    public let start: Int
    public let end: Int
    public let text: String
    /// The index of the chunk it's from (WO-162: a paragraph of the timed text starts at a new chunk).
    public let chunk: Int
    /// Whether it ends a sentence (WO-162: where a long paragraph may end).
    public let endsSentence: Bool

    public init(start: Int, end: Int, text: String, chunk: Int = 0, endsSentence: Bool = false) {
        self.start = start
        self.end = end
        self.text = text
        self.chunk = chunk
        self.endsSentence = endsSentence
    }
}

/// Subtitles (SRT and WebVTT) from a transcribed file's chunks (WO-153): each chunk's transcript is split at sentence ends
/// into cues of at most `maxLines` lines of `lineLimit` characters (`cjkLineLimit` for Chinese and Japanese, split by
/// characters), each timed by its share of its chunk's time, by characters, at most `maxMilliseconds` and at least
/// `minMilliseconds` long, never overlapping. Byte for byte the same as Windows', checked by
/// `testdata/subtitle-cases.json`.
public enum Subtitles {
    /// Characters a line holds at most (a word longer than this has a line of its own).
    public static let lineLimit = 42
    /// Characters a line holds at most in Chinese, Japanese or Korean text.
    public static let cjkLineLimit = 16
    /// Lines a cue holds at most.
    public static let maxLines = 2
    /// The longest a cue shows, in milliseconds.
    public static let maxMilliseconds = 7000
    /// The shortest a cue shows, in milliseconds: a later one starts no earlier than its end. A cue isn't drawn out past
    /// its chunk's end by more than this (WO-159).
    public static let minMilliseconds = 1000
    /// The shortest a cue shows where the drift bound leaves less than `minMilliseconds` (WO-159).
    public static let floorMilliseconds = 500

    public enum Format: Sendable {
        case srt, vtt

        /// "srt" or "vtt".
        public var fileExtension: String {
            switch self {
            case .srt: return "srt"
            case .vtt: return "vtt"
            }
        }
    }

    /// A pipeline's chunk positions (`TranscriptionPipeline.chunkTimes`) as the entry keeps them, by index.
    public static func times(_ positions: [Int: (start: Double, end: Double)]) -> [ChunkTime] {
        positions.keys.sorted().compactMap { index in
            positions[index].map { ChunkTime(index: index, start: $0.start, end: $0.end) }
        }
    }

    /// The name a file's subtitles are saved under, without its extension: the source file's name without its own
    /// ("Interview.m4a" → "Interview"); "OpenTypeless" when it has none.
    public static func fileStem(_ sourceName: String?) -> String {
        let name = (sourceName ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        var stem = name
        if let dot = name.lastIndex(of: "."), dot > name.startIndex {
            stem = String(name[..<dot]).trimmingCharacters(in: .whitespacesAndNewlines)
        }
        return stem.isEmpty ? "OpenTypeless" : stem
    }

    /// The cues of the chunks whose transcript is in `texts` (by chunk index), in the chunks' order. A chunk with no text,
    /// or only spaces, has none. Each chunk's cues are made in this order (WO-159), as Windows':
    /// 1. its sentences, each cut into cues of at most `maxLines` lines;
    /// 2. each cue's share of the chunk's time, by characters;
    /// 3. a cue whose share is under `minMilliseconds` joins the next cue of the chunk (the last one, the cue before it)
    ///    when their words re-flowed fit in `maxLines` lines, and the shares are taken again, until no short cue can join;
    /// 4. each cue starts at its share's start or the end of the cue before, whichever is later (cues never overlap), and
    ///    ends at its share's end, or `minMilliseconds` after it starts if that's later, but at most `maxMilliseconds`
    ///    after it starts;
    /// 5. the drift bound: no cue ends more than `minMilliseconds` after its chunk's end, less `floorMilliseconds` for
    ///    each cue of the chunk after it, so each of those still has its floor;
    /// 6. the floor: a cue is never shorter than `floorMilliseconds`. Where the bound and the floor can't both hold (a
    ///    tiny chunk with long text after a full one), the floor wins.
    public static func cues(chunks: [ChunkTime], texts: [Int: String]) -> [SubtitleCue] {
        var result: [SubtitleCue] = []
        var previousEnd = 0
        // Sorted by index, those with the same index kept in order (as Windows' OrderBy).
        let ordered = chunks.enumerated().sorted { a, b in
            a.element.index != b.element.index ? a.element.index < b.element.index : a.offset < b.offset
        }.map(\.element)
        for chunk in ordered {
            guard let text = texts[chunk.index] else { continue }
            let pieces = Self.units(text)
            if pieces.isEmpty { continue }
            let limit = isCJK(text) ? cjkLineLimit : lineLimit
            var blocks: [Block] = []
            for sentence in Self.sentences(pieces) { blocks += Self.blocks(sentence, limit: limit) }
            let start = milliseconds(chunk.start)
            let span = max(0, milliseconds(chunk.end) - start)
            blocks = Self.joined(blocks, span: span, limit: limit)
            let bound = start + span + minMilliseconds
            let total = blocks.reduce(0) { $0 + $1.weight }
            var before = 0
            for (i, block) in blocks.enumerated() {
                var cueStart = start + span * before / total
                before += block.weight
                let shareEnd = start + span * before / total
                cueStart = max(cueStart, previousEnd)
                let latest = bound - floorMilliseconds * (blocks.count - 1 - i)
                var cueEnd = max(shareEnd, cueStart + minMilliseconds)
                cueEnd = min(min(cueEnd, cueStart + maxMilliseconds), latest)
                cueEnd = max(cueEnd, cueStart + floorMilliseconds)
                result.append(SubtitleCue(start: cueStart, end: cueEnd, text: block.lines.map(\.text).joined(separator: "\n"),
                                          chunk: chunk.index, endsSentence: block.endsSentence))
                previousEnd = cueEnd
            }
        }
        return result
    }

    /// A chunk's cues with its short ones joined (step 3 of `cues`): the first cue whose share of `span` is under
    /// `minMilliseconds` and can join, joins, and the shares are taken again, until none can.
    private static func joined(_ chunkBlocks: [Block], span: Int, limit: Int) -> [Block] {
        var blocks = chunkBlocks
        var joinedOne = true
        while joinedOne {
            joinedOne = false
            let total = blocks.reduce(0) { $0 + $1.weight }
            var before = 0
            for i in blocks.indices {
                let shareStart = span * before / total
                before += blocks[i].weight
                let shareEnd = span * before / total
                if shareEnd - shareStart >= minMilliseconds { continue }
                // The next cue; the last cue joins the one before it.
                let first = i + 1 < blocks.count ? i : i - 1
                if first < 0 { continue }
                let units = blocks[first].units + blocks[first + 1].units
                let lines = Self.layout(units, limit: limit)
                if lines.count > maxLines { continue }
                blocks[first] = Block(units: units, lines: lines, endsSentence: blocks[first + 1].endsSentence)
                blocks.remove(at: first + 1)
                joinedOne = true
                break
            }
        }
        return blocks
    }

    /// SubRip: numbered cues, "00:01:02,500 --> 00:01:04,000", a blank line between; "\n" line ends, no BOM.
    public static func srt(_ cues: [SubtitleCue]) -> String {
        var text = ""
        for (i, cue) in cues.enumerated() {
            if i > 0 { text += "\n" }
            text += String(i + 1) + "\n"
            text += timestamp(cue.start, separator: ",") + " --> " + timestamp(cue.end, separator: ",") + "\n"
            // An arrow in the text would read as a timing line.
            text += cue.text.replacingOccurrences(of: "-->", with: "->") + "\n"
        }
        return text
    }

    /// WebVTT: the "WEBVTT" header, then cues "00:01:02.500 --> 00:01:04.000", a blank line before each; "\n" line ends.
    public static func vtt(_ cues: [SubtitleCue]) -> String {
        var text = "WEBVTT\n"
        for cue in cues {
            text += "\n"
            text += timestamp(cue.start, separator: ".") + " --> " + timestamp(cue.end, separator: ".") + "\n"
            // WebVTT reads "&", "<" and ">" as markup.
            text += cue.text.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;")
                .replacingOccurrences(of: ">", with: "&gt;") + "\n"
        }
        return text
    }

    /// The text exports with timestamps (WO-162): plain text, or Markdown.
    public enum TextFormat: Sendable {
        case text, markdown

        /// "txt" or "md".
        public var fileExtension: String {
            switch self {
            case .text: return "txt"
            case .markdown: return "md"
            }
        }
    }

    /// A paragraph of the timed text ends at a sentence end once it spans this many seconds (WO-162).
    public static let paragraphSeconds = 30

    /// The transcript as text with a timestamp before each paragraph (WO-162), from `cues`. A paragraph starts at a new
    /// chunk, or after a cue that ends a sentence once the paragraph spans `paragraphSeconds` or more (from its first
    /// cue's start to that cue's end). Each is "[hh:mm:ss] " (its first cue's start, cut down to the second) and its cues'
    /// text, lines and cues joined by a space (none next to a Chinese or Japanese character).
    /// `.text`: the paragraphs with a blank line between, "" with none.
    /// `.markdown`: "# `title`", then each paragraph as "**[hh:mm:ss]** text" after a blank line, with \ ` * _ [ ] #
    /// escaped by "\". "\n" line ends, no BOM. Byte for byte as Windows'.
    public static func timestamped(cues: [SubtitleCue], format: TextFormat, title: String) -> String {
        var paragraphs: [(start: Int, text: String)] = []
        var start = 0
        var text = ""
        var previous = ""
        var chunk = 0
        for cue in cues {
            if !text.isEmpty, cue.chunk != chunk {
                paragraphs.append((start: start, text: text))
                text = ""
            }
            if text.isEmpty { start = cue.start }
            for piece in cue.text.split(separator: "\n") {
                let line = String(piece)
                if !text.isEmpty, spaced(previous, line) { text += " " }
                text += line
                previous = line
            }
            chunk = cue.chunk
            if cue.endsSentence, cue.end - start >= paragraphSeconds * 1000, !text.isEmpty {
                paragraphs.append((start: start, text: text))
                text = ""
            }
        }
        if !text.isEmpty { paragraphs.append((start: start, text: text)) }
        var result = ""
        switch format {
        case .text:
            for (i, paragraph) in paragraphs.enumerated() {
                if i > 0 { result += "\n" }
                result += "[" + clock(paragraph.start) + "] " + paragraph.text + "\n"
            }
        case .markdown:
            result = "# " + escapeMarkdown(title) + "\n"
            for paragraph in paragraphs {
                result += "\n**[" + clock(paragraph.start) + "]** " + escapeMarkdown(paragraph.text) + "\n"
            }
        }
        return result
    }

    /// "01:02:03": hours (two digits at least), minutes and seconds, cut down to the second.
    public static func clock(_ milliseconds: Int) -> String {
        let value = max(0, milliseconds)
        return pad(value / 3_600_000, 2) + ":" + pad(value / 60_000 % 60, 2) + ":" + pad(value / 1000 % 60, 2)
    }

    /// Whether a space goes between `before` and `after`: not next to a Chinese or Japanese character.
    private static func spaced(_ before: String, _ after: String) -> Bool {
        guard let last = before.last, let first = after.first else { return false }
        return !breaksAnywhere(last) && !breaksAnywhere(first)
    }

    private static let markdownSpecials: Set<Unicode.Scalar> = ["\\", "`", "*", "_", "[", "]", "#"]

    /// `text` with Markdown's \ ` * _ [ ] # escaped by "\".
    public static func escapeMarkdown(_ text: String) -> String {
        var result = String.UnicodeScalarView()
        for scalar in text.unicodeScalars {
            if markdownSpecials.contains(scalar) { result.append("\\") }
            result.append(scalar)
        }
        return String(result)
    }

    /// "01:02:03,456": hours (two digits at least), minutes, seconds, then `separator` and milliseconds.
    public static func timestamp(_ milliseconds: Int, separator: String) -> String {
        let value = max(0, milliseconds)
        return pad(value / 3_600_000, 2) + ":" + pad(value / 60_000 % 60, 2) + ":" + pad(value / 1000 % 60, 2)
            + separator + pad(value % 1000, 3)
    }

    private static func pad(_ value: Int, _ width: Int) -> String {
        let digits = String(value)
        return String(repeating: "0", count: max(0, width - digits.count)) + digits
    }

    /// Seconds as whole milliseconds, halves away from zero, as Windows rounds them; 0 for a negative or non-finite one.
    private static func milliseconds(_ seconds: Double) -> Int {
        guard seconds.isFinite, seconds > 0 else { return 0 }
        return Int((seconds * 1000).rounded(.toNearestOrAwayFromZero))
    }

    /// A word, or one Chinese or Japanese character, with whether a space came before it.
    private struct Unit {
        let text: String
        let width: Int
        let spaceBefore: Bool
    }

    /// A line of a cue, how many characters it has and how many units it holds.
    private struct Line {
        let text: String
        let width: Int
        let units: Int
    }

    /// A cue being made: its units, their lines, and whether it ends its sentence.
    private struct Block {
        let units: [Unit]
        let lines: [Line]
        let endsSentence: Bool

        /// Its characters, spaces between words counted: what its share of the chunk's time goes by.
        var weight: Int { lines.reduce(0) { $0 + $1.width } }
    }

    /// `text` cut into what a line may break between: words at spaces, and each Chinese or Japanese character (and CJK
    /// punctuation) on its own. Characters are user-perceived characters (Swift's `Character`, Windows' `Graphemes`).
    private static func units(_ text: String) -> [Unit] {
        var units: [Unit] = []
        var word = ""
        var width = 0
        var wordSpace = false
        var space = false
        for character in text {
            if isSpace(character) {
                if width > 0 { units.append(Unit(text: word, width: width, spaceBefore: wordSpace)) }
                word = ""
                width = 0
                space = true
            } else if breaksAnywhere(character) {
                if width > 0 { units.append(Unit(text: word, width: width, spaceBefore: wordSpace)) }
                word = ""
                width = 0
                units.append(Unit(text: String(character), width: 1, spaceBefore: space))
                space = false
            } else {
                if width == 0 {
                    wordSpace = space
                    space = false
                }
                word.append(character)
                width += 1
            }
        }
        if width > 0 { units.append(Unit(text: word, width: width, spaceBefore: wordSpace)) }
        return units
    }

    /// The units in sentences: one ends after a unit that ends in . ! ? … 。！？ (closing quotes and brackets aside), which
    /// go with it.
    private static func sentences(_ units: [Unit]) -> [[Unit]] {
        var sentences: [[Unit]] = []
        var current: [Unit] = []
        for unit in units {
            // A closing quote or bracket after a sentence's end belongs to that sentence.
            if current.isEmpty, !sentences.isEmpty, allIn(unit.text, closers) {
                sentences[sentences.count - 1].append(unit)
                continue
            }
            current.append(unit)
            if endsSentence(unit.text) {
                sentences.append(current)
                current = []
            }
        }
        if !current.isEmpty { sentences.append(current) }
        return sentences
    }

    /// A sentence in cues of at most `maxLines` of its lines (`layout`); the last ends the sentence.
    private static func blocks(_ sentence: [Unit], limit: Int) -> [Block] {
        let lines = layout(sentence, limit: limit)
        var result: [Block] = []
        var used = 0
        for first in stride(from: 0, to: lines.count, by: maxLines) {
            let count = min(maxLines, lines.count - first)
            let take = lines[first..<(first + count)].reduce(0) { $0 + $1.units }
            result.append(Block(units: Array(sentence[used..<(used + take)]), lines: Array(lines[first..<(first + count)]),
                                endsSentence: first + count >= lines.count))
            used += take
        }
        return result
    }

    /// `units` in lines of at most `limit` characters, filled in turn, with how many units each holds. Punctuation on its
    /// own never starts a line: it stays at the end of the line before, past the limit.
    private static func layout(_ units: [Unit], limit: Int) -> [Line] {
        var lines: [Line] = []
        var line = ""
        var width = 0
        var count = 0
        for unit in units {
            var gap = width > 0 && unit.spaceBefore ? 1 : 0
            if width > 0, width + gap + unit.width > limit, !allIn(unit.text, hanging) {
                lines.append(Line(text: line, width: width, units: count))
                line = ""
                width = 0
                count = 0
                gap = 0
            }
            if gap > 0 { line += " " }
            line += unit.text
            width += gap + unit.width
            count += 1
        }
        if width > 0 { lines.append(Line(text: line, width: width, units: count)) }
        return lines
    }

    // Tested on a character's first scalar, so "?" with a variation selector after it (?︎) ends a sentence as "?" does,
    // the same as Windows (WO-159).
    private static let closers: Set<UInt32> = scalars("\"'”’)]}」』）》〉】")
    private static let terminators: Set<UInt32> = scalars(".!?…。！？")
    /// What never starts a line on its own: closers, sentence ends and commas.
    private static let hanging: Set<UInt32> = closers.union(terminators).union(scalars(",;:，、；："))

    private static func scalars(_ text: String) -> Set<UInt32> {
        Set(text.unicodeScalars.map(\.value))
    }

    private static func endsSentence(_ unit: String) -> Bool {
        var characters = Array(unit)
        while let last = characters.last, closers.contains(scalar(last)) { characters.removeLast() }
        guard let last = characters.last else { return false }
        return terminators.contains(scalar(last))
    }

    private static func allIn(_ text: String, _ set: Set<UInt32>) -> Bool {
        !text.isEmpty && text.allSatisfy { set.contains(scalar($0)) }
    }

    /// More than half the text's characters (spaces aside) are Chinese, Japanese or Korean.
    private static func isCJK(_ text: String) -> Bool {
        var wide = 0
        var all = 0
        for character in text where !isSpace(character) {
            all += 1
            if isWide(scalar(character)) { wide += 1 }
        }
        return wide * 2 > all
    }

    private static func isSpace(_ character: Character) -> Bool {
        character.unicodeScalars.allSatisfy { $0.properties.isWhitespace }
    }

    private static func scalar(_ character: Character) -> UInt32 {
        character.unicodeScalars.first?.value ?? 0
    }

    /// A line may break before and after it: a Chinese or Japanese character or CJK punctuation (Korean breaks at spaces).
    private static func breaksAnywhere(_ character: Character) -> Bool {
        let value = scalar(character)
        return isWide(value) && !isHangul(value)
    }

    /// A CJK ideograph, kana, hangul, CJK punctuation or a full-width form.
    private static func isWide(_ value: UInt32) -> Bool {
        (0x1100...0x11FF).contains(value) || (0x2E80...0x2FDF).contains(value) || (0x3000...0x31FF).contains(value)
            || (0x3400...0x4DBF).contains(value) || (0x4E00...0x9FFF).contains(value) || (0xAC00...0xD7AF).contains(value)
            || (0xF900...0xFAFF).contains(value) || (0xFF00...0xFFEF).contains(value) || (0x20000...0x3FFFF).contains(value)
    }

    private static func isHangul(_ value: UInt32) -> Bool {
        (0x1100...0x11FF).contains(value) || (0x3130...0x318F).contains(value) || (0xAC00...0xD7AF).contains(value)
    }
}
