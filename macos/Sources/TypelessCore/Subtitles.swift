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

    public init(start: Int, end: Int, text: String) {
        self.start = start
        self.end = end
        self.text = text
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
    /// The shortest a cue shows, in milliseconds: a later one starts no earlier than its end.
    public static let minMilliseconds = 1000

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
    /// or only spaces, has none.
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
            var cueLines: [[Line]] = []
            for sentence in Self.sentences(pieces) { cueLines += Self.blocks(sentence, limit: limit) }
            let weights = cueLines.map { block in block.reduce(0) { $0 + $1.width } }
            let total = weights.reduce(0, +)
            let start = milliseconds(chunk.start)
            let span = max(0, milliseconds(chunk.end) - start)
            var before = 0
            for (i, block) in cueLines.enumerated() {
                var cueStart = start + span * before / total
                before += weights[i]
                var cueEnd = start + span * before / total
                cueStart = max(cueStart, previousEnd)
                cueEnd = min(cueEnd, cueStart + maxMilliseconds)
                cueEnd = max(cueEnd, cueStart + minMilliseconds)
                result.append(SubtitleCue(start: cueStart, end: cueEnd, text: block.map(\.text).joined(separator: "\n")))
                previousEnd = cueEnd
            }
        }
        return result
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

    /// A line of a cue and how many characters it has.
    private struct Line {
        let text: String
        let width: Int
    }

    /// `text` cut into what a line may break between: words at spaces, and each Chinese or Japanese character (and CJK
    /// punctuation) on its own. Characters are user-perceived characters (Swift's `Character`, Windows' text elements).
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

    /// A sentence's lines of at most `limit` characters, filled in turn, in cues of `maxLines`. Punctuation on its own
    /// never starts a line: it stays at the end of the line before, past the limit.
    private static func blocks(_ sentence: [Unit], limit: Int) -> [[Line]] {
        var lines: [Line] = []
        var line = ""
        var width = 0
        for unit in sentence {
            var gap = width > 0 && unit.spaceBefore ? 1 : 0
            if width > 0, width + gap + unit.width > limit, !allIn(unit.text, hanging) {
                lines.append(Line(text: line, width: width))
                line = ""
                width = 0
                gap = 0
            }
            if gap > 0 { line += " " }
            line += unit.text
            width += gap + unit.width
        }
        if width > 0 { lines.append(Line(text: line, width: width)) }
        return stride(from: 0, to: lines.count, by: maxLines).map { first in
            Array(lines[first..<min(first + maxLines, lines.count)])
        }
    }

    private static let closers: Set<Character> = ["\"", "'", "”", "’", ")", "]", "}", "」", "』", "）", "》", "〉", "】"]
    private static let terminators: Set<Character> = [".", "!", "?", "…", "。", "！", "？"]
    /// What never starts a line on its own: closers, sentence ends and commas.
    private static let hanging: Set<Character> = closers.union(terminators).union([",", ";", ":", "，", "、", "；", "："])

    private static func endsSentence(_ unit: String) -> Bool {
        var characters = Array(unit)
        while let last = characters.last, closers.contains(last) { characters.removeLast() }
        guard let last = characters.last else { return false }
        return terminators.contains(last)
    }

    private static func allIn(_ text: String, _ set: Set<Character>) -> Bool {
        !text.isEmpty && text.allSatisfy { set.contains($0) }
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
