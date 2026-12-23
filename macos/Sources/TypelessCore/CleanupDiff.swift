import Foundation

/// What clean-up changed: the transcript as spoken against the cleaned-up text, token by token, for History's
/// "What clean-up changed". Tokens are whitespace runs, single Chinese characters and kana (as `WordCount` counts them),
/// words (letters, marks and digits, with ' ’ - inside them) and any other single character. The tokens both texts start
/// and end with are left out, and the rest is a longest common subsequence, so a small fix to a long dictation stays
/// cheap, and a long rewrite is compared in parts in little memory (`tableCells`). Two whitespace runs always count as
/// the same token: a line break the clean-up put in for a list isn't a change of words.
/// The Windows twin (windows/src/TypelessCore/CleanupDiff.cs) is the same code line by line; both run
/// testdata/cleanup-diff-cases.json. Tokens are compared scalar by scalar, as Windows compares strings, not by Swift's
/// canonical equivalence: a decomposed accent the clean-up composed is a change.
public enum CleanupDiff {
    public enum Kind: Sendable {
        case same, removed, added
    }

    /// A run of text that both have (`same`), only the transcript has, or only the cleaned-up text has.
    public struct Segment: Sendable {
        public let kind: Kind
        public let text: String

        public init(_ kind: Kind, _ text: String) {
            self.kind = kind
            self.text = text
        }
    }

    /// The largest table the comparison builds whole (cells, after the shared start and end are left out): about 8 MB.
    /// Texts that differ over more than this are split in half, again and again, until each part fits (`align`), so the
    /// memory stays this table and two rows the length of the cleaned-up text.
    public static let tableCells = 2_000_000

    /// The most cells compared (rows × columns, after the shared start and end are left out): two texts of 20,000
    /// Chinese characters each that differ throughout, about a second on a laptop, off the main thread. Past it the texts
    /// differ over too long a stretch to be worth reading as changes, and the comparison stops before it starts.
    public static let maxCells = 400_000_000

    /// The segments that turn `raw` into `cleaned`: the non-removed texts joined are `cleaned` exactly, and the
    /// non-added ones are `raw` but for whitespace. Nil when the texts differ over too long a stretch to compare
    /// (`maxCells`). With `ignoringCase`, a word that only changed its capitals ("so" → "So") is the same word, shown
    /// as the cleaned-up text has it (the strength samples; History shows a capital as a change).
    public static func diff(raw: String, cleaned: String, ignoringCase: Bool = false) -> [Segment]? {
        diff(raw: raw, cleaned: cleaned, ignoringCase: ignoringCase, tableCells: tableCells)
    }

    /// `diff(raw:cleaned:ignoringCase:)` with the largest table built whole as given (the tests split smaller ones).
    static func diff(raw: String, cleaned: String, ignoringCase: Bool, tableCells: Int) -> [Segment]? {
        let a = tokens(raw)
        let b = tokens(cleaned)
        // Each distinct token as a number, every whitespace run as 0, so comparing tokens is comparing numbers.
        var table: [[UInt32]: Int] = [:]
        let x = ids(a, &table, ignoringCase)
        let y = ids(b, &table, ignoringCase)
        let n = a.count, m = b.count
        var start = 0
        while start < n, start < m, x[start] == y[start] { start += 1 }
        var end = 0
        while end < n - start, end < m - start, x[n - 1 - end] == y[m - 1 - end] { end += 1 }
        let rows = n - start - end, columns = m - start - end
        if rows * columns > maxCells { return nil }

        var segments: [Segment] = []
        segments.reserveCapacity(rows + columns + 2)
        // The shared start and end take their text from the cleaned-up side (they differ at most in whitespace).
        for k in 0..<start { segments.append(Segment(.same, b[k])) }
        align(a, b, x, y, start, start + rows, start, start + columns, tableCells, &segments)
        for k in (m - end)..<m { segments.append(Segment(.same, b[k])) }
        return tidy(merge(segments))
    }

    /// The changes between tokens `i0..<i1` of the transcript and `j0..<j1` of the cleaned-up text. A part that fits a
    /// table of `tableCells` (or is one token long) is compared whole (`table`); a larger one is split at its middle row
    /// where the two halves together keep the most tokens, the first such column, and each half is compared the same way
    /// (Hirschberg's split): about twice the work of the whole table, in two rows of memory.
    private static func align(_ a: [String], _ b: [String], _ x: [Int], _ y: [Int], _ i0: Int, _ i1: Int, _ j0: Int,
                              _ j1: Int, _ tableCells: Int, _ segments: inout [Segment]) {
        if (i1 - i0) * (j1 - j0) <= tableCells || i1 - i0 < 2 {
            table(a, b, x, y, i0, i1, j0, j1, &segments)
            return
        }
        let mid = i0 + (i1 - i0) / 2
        let width = j1 - j0
        // forward[j]: the longest common subsequence of the transcript's i0..<mid and the cleaned-up text's j0..<j0+j.
        var forward = [Int32](repeating: 0, count: width + 1)
        for i in i0..<mid {
            var diagonal: Int32 = 0
            var j = 1
            while j <= width {
                let above = forward[j]
                forward[j] = x[i] == y[j0 + j - 1] ? diagonal + 1 : max(above, forward[j - 1])
                diagonal = above
                j += 1
            }
        }
        // backward[j]: the longest common subsequence of the transcript's mid..<i1 and the cleaned-up text's j0+j..<j1.
        var backward = [Int32](repeating: 0, count: width + 1)
        var i = i1 - 1
        while i >= mid {
            var diagonal: Int32 = 0
            var j = width - 1
            while j >= 0 {
                let below = backward[j]
                backward[j] = x[i] == y[j0 + j] ? diagonal + 1 : max(below, backward[j + 1])
                diagonal = below
                j -= 1
            }
            i -= 1
        }
        // The first column keeps removals ahead of additions, as the table does when it can go either way.
        var split = 0, best: Int32 = -1
        for j in 0...width {
            if forward[j] + backward[j] > best {
                best = forward[j] + backward[j]
                split = j
            }
        }
        align(a, b, x, y, i0, mid, j0, j0 + split, tableCells, &segments)
        align(a, b, x, y, mid, i1, j0 + split, j1, tableCells, &segments)
    }

    /// The changes between two parts of the texts (as `align`), from the whole table of the longest common subsequence.
    private static func table(_ a: [String], _ b: [String], _ x: [Int], _ y: [Int], _ i0: Int, _ i1: Int, _ j0: Int,
                              _ j1: Int, _ segments: inout [Segment]) {
        let rows = i1 - i0, columns = j1 - j0
        // lcs[i, j]: the longest common subsequence of the parts' suffixes from i and j.
        let width = columns + 1
        var lcs = [Int32](repeating: 0, count: (rows + 1) * width)
        var i = rows - 1
        while i >= 0 {
            var j = columns - 1
            while j >= 0 {
                lcs[i * width + j] = x[i0 + i] == y[j0 + j]
                    ? lcs[(i + 1) * width + j + 1] + 1
                    : max(lcs[(i + 1) * width + j], lcs[i * width + j + 1])
                j -= 1
            }
            i -= 1
        }
        var p = 0, q = 0
        while p < rows, q < columns {
            if x[i0 + p] == y[j0 + q] {
                segments.append(Segment(.same, b[j0 + q]))
                p += 1
                q += 1
            } else if lcs[(p + 1) * width + q] >= lcs[p * width + q + 1] {
                segments.append(Segment(.removed, a[i0 + p]))
                p += 1
            } else {
                segments.append(Segment(.added, b[j0 + q]))
                q += 1
            }
        }
        while p < rows {
            segments.append(Segment(.removed, a[i0 + p]))
            p += 1
        }
        while q < columns {
            segments.append(Segment(.added, b[j0 + q]))
            q += 1
        }
    }

    /// The words clean-up removed and added, counted as `WordCount` counts them (a Chinese character or kana is a
    /// word), for "Removed 4 words · added 1". A word that only changed its capitals or how its accents are encoded
    /// within one change ("hello" → "Hello") is neither: that's the "only punctuation and capitals" case.
    public static func summary(_ segments: [Segment]) -> (removedWords: Int, addedWords: Int) {
        var removed = 0, added = 0
        var index = 0
        while index < segments.count {
            if segments[index].kind == .same {
                index += 1
                continue
            }
            // One change: the removed and added segments between two unchanged ones.
            var removedText = ""
            var addedText = ""
            while index < segments.count, segments[index].kind != .same {
                if segments[index].kind == .removed {
                    removedText += segments[index].text
                } else {
                    addedText += segments[index].text
                }
                index += 1
            }
            let matched = matchedWords(removedText, addedText)
            removed += max(0, WordCount.count(removedText) - matched)
            added += max(0, WordCount.count(addedText) - matched)
        }
        return (removed, added)
    }

    /// The most words "Removed: …" and "Added: …" each list before an ellipsis, so a rewrite isn't read out twice.
    public static let spokenWordCap = 12

    /// What clean-up changed, for the ear: the cleaned-up text, then the words it removed and the words it added, as
    /// "I think we should go. Removed: Um, so, uh." The strike-through is visual only, so this is the Changes view's
    /// accessible label. `removed` and `added` turn a list ("um, uh") into a translated sentence; `separator` joins the
    /// words. Words are listed in order, Chinese characters and kana in a row as one; a word that only changed its
    /// capitals or accent encoding within one change isn't listed (as `summary` doesn't count it); each list stops at
    /// `spokenWordCap` words and an ellipsis.
    public static func spokenSummary(_ segments: [Segment], removed: (String) -> String, added: (String) -> String,
                                     separator: String = ", ") -> String {
        var removedWords: [String] = []
        var addedWords: [String] = []
        var index = 0
        while index < segments.count {
            if segments[index].kind == .same {
                index += 1
                continue
            }
            // One change: the removed and added segments between two unchanged ones.
            var removedText = ""
            var addedText = ""
            while index < segments.count, segments[index].kind != .same {
                if segments[index].kind == .removed {
                    removedText += segments[index].text
                } else {
                    addedText += segments[index].text
                }
                index += 1
            }
            var left = spokenWords(removedText)
            var right = spokenWords(addedText)
            var keys = left.map(spokenKey)
            var kept: [String] = []
            for word in right {
                if let match = keys.firstIndex(of: spokenKey(word)) {
                    keys.remove(at: match)
                    left.remove(at: match)
                } else {
                    kept.append(word)
                }
            }
            right = kept
            removedWords += left
            addedWords += right
        }
        let text = segments.filter { $0.kind != .removed }.map(\.text).joined()
        var parts: [String] = []
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        if !trimmed.unicodeScalars.isEmpty { parts.append(trimmed) }
        if !removedWords.isEmpty { parts.append(removed(spokenList(removedWords, separator))) }
        if !addedWords.isEmpty { parts.append(added(spokenList(addedWords, separator))) }
        return parts.joined(separator: " ")
    }

    /// The words of `text` in order, Chinese characters and kana next to each other as one ("那个嗯").
    static func spokenWords(_ text: String) -> [String] {
        var words: [String] = []
        var joinsLast = false
        for token in tokens(text) {
            guard let first = token.unicodeScalars.first else { continue }
            let cjk = WordCount.isCJKWordCharacter(first.value)
            if !cjk, !isWordScalar(first) {
                joinsLast = false
                continue
            }
            if cjk, joinsLast {
                words[words.count - 1] += token
            } else {
                words.append(token)
            }
            joinsLast = cjk
        }
        return words
    }

    /// A word for matching, as `matchedWords` matches: composed, lower case, a Chinese run character by character.
    private static func spokenKey(_ word: String) -> [UInt32] {
        Array(wordKeys(word).joined(separator: [0]))
    }

    private static func spokenList(_ words: [String], _ separator: String) -> String {
        if words.count <= spokenWordCap { return words.joined(separator: separator) }
        return (words.prefix(spokenWordCap) + ["\u{2026}"]).joined(separator: separator)
    }

    /// Whether anything but whitespace differs, so there's something to show.
    public static func hasChanges(_ segments: [Segment]) -> Bool {
        segments.contains { $0.kind != .same }
    }

    /// A removed run split for drawing: the whitespace it starts and ends with, and what's struck between them
    /// ("um so " → "", "um so", " "), so a strike-through covers the words and stops before the space that separates
    /// them from the next word. Whitespace inside is struck with the words; a run of only whitespace is all `lead`.
    /// Display only: the segments themselves are unchanged. The same on Windows.
    public static func strikeParts(_ text: String) -> (lead: String, body: String, trail: String) {
        let scalars = text.unicodeScalars
        guard let first = scalars.firstIndex(where: { !$0.properties.isWhitespace }),
              let last = scalars.lastIndex(where: { !$0.properties.isWhitespace }) else { return (text, "", "") }
        let end = scalars.index(after: last)
        return (String(scalars[..<first]), String(scalars[first..<end]), String(scalars[end...]))
    }

    /// `raw` exactly as said, in runs, the words `cleaned` drops marked struck (WO-180, Style's Before line): the
    /// whitespace between two struck words is struck with them, the whitespace round a struck run isn't. A word that only
    /// changed its capitals stays. The runs joined are `raw`; one plain run when the texts can't be compared. The same on
    /// Windows, with shared cases in testdata/cleanup-diff-cases.json (`struck`).
    public static func struckRuns(raw: String, cleaned: String) -> [(text: String, isStruck: Bool)] {
        guard !raw.isEmpty else { return [] }
        guard let segments = diff(raw: raw, cleaned: cleaned, ignoringCase: true) else { return [(raw, false)] }
        // Whether each scalar of `raw` that isn't whitespace is struck: the non-added segments are `raw` but for whitespace.
        var flags: [Bool] = []
        for segment in segments where segment.kind != .added {
            for scalar in segment.text.unicodeScalars where !scalar.properties.isWhitespace {
                flags.append(segment.kind == .removed)
            }
        }
        let scalars = Array(raw.unicodeScalars)
        guard flags.count == scalars.filter({ !$0.properties.isWhitespace }).count else { return [(raw, false)] }
        var runs: [(text: String, isStruck: Bool)] = []
        var text = String.UnicodeScalarView()
        var isStruck = false
        var next = 0
        for scalar in scalars {
            let struck = scalar.properties.isWhitespace
                ? next > 0 && next < flags.count && flags[next - 1] && flags[next]
                : flags[next]
            if !scalar.properties.isWhitespace { next += 1 }
            if struck != isStruck, !text.isEmpty {
                runs.append((String(text), isStruck))
                text = String.UnicodeScalarView()
            }
            isStruck = struck
            text.append(scalar)
        }
        runs.append((String(text), isStruck))
        return runs
    }

    /// The texts as tokens, in order: a whitespace run, a Chinese character or kana, a word (letters, marks and digits,
    /// with ' ’ - between two of them), or any other single character.
    static func tokens(_ text: String) -> [String] {
        let scalars = Array(text.unicodeScalars)
        var tokens: [String] = []
        var index = 0
        while index < scalars.count {
            let scalar = scalars[index]
            var token = String.UnicodeScalarView()
            if scalar.properties.isWhitespace {
                while index < scalars.count, scalars[index].properties.isWhitespace {
                    token.append(scalars[index])
                    index += 1
                }
            } else if WordCount.isCJKWordCharacter(scalar.value) {
                token.append(scalar)
                index += 1
            } else if isWordScalar(scalar) {
                while index < scalars.count {
                    let current = scalars[index]
                    if isWordScalar(current) {
                        token.append(current)
                        index += 1
                    } else if isJoiner(current), index + 1 < scalars.count, isWordScalar(scalars[index + 1]) {
                        // Inside a word: "don't", "it’s", "e-mail".
                        token.append(current)
                        index += 1
                    } else {
                        break
                    }
                }
            } else {
                token.append(scalar)
                index += 1
            }
            tokens.append(String(token))
        }
        return tokens
    }

    /// A letter, mark or digit that isn't a Chinese character or kana (those are tokens of their own).
    private static func isWordScalar(_ scalar: Unicode.Scalar) -> Bool {
        !WordCount.isCJKWordCharacter(scalar.value) && WordCount.isWordCharacter(scalar)
    }

    private static func isJoiner(_ scalar: Unicode.Scalar) -> Bool {
        scalar.value == 0x27 || scalar.value == 0x2019 || scalar.value == 0x2D
    }

    private static func isWhitespace(_ token: String) -> Bool {
        !token.unicodeScalars.isEmpty && token.unicodeScalars.allSatisfy { $0.properties.isWhitespace }
    }

    private static func ids(_ tokens: [String], _ table: inout [[UInt32]: Int], _ ignoringCase: Bool) -> [Int] {
        var result = [Int](repeating: 0, count: tokens.count)
        for i in tokens.indices {
            if isWhitespace(tokens[i]) { continue }
            let key = ignoringCase ? lowerKey(tokens[i]) : tokens[i].unicodeScalars.map(\.value)
            if let id = table[key] {
                result[i] = id
            } else {
                let id = table.count + 1
                table[key] = id
                result[i] = id
            }
        }
        return result
    }

    /// Joins neighbours of the same kind.
    private static func merge(_ segments: [Segment]) -> [Segment] {
        var result: [Segment] = []
        result.reserveCapacity(segments.count)
        for segment in segments {
            if segment.text.unicodeScalars.isEmpty { continue }
            if let last = result.last, last.kind == segment.kind {
                result[result.count - 1] = Segment(last.kind, last.text + segment.text)
            } else {
                result.append(segment)
            }
        }
        return result
    }

    /// Whitespace alone isn't shown as a change: added whitespace becomes the same as around it, and removed whitespace
    /// is left out, so what isn't struck through reads exactly as the cleaned-up text, without struck-out spaces.
    private static func tidy(_ segments: [Segment]) -> [Segment] {
        var tidied: [Segment] = []
        tidied.reserveCapacity(segments.count)
        for segment in segments {
            if segment.kind == .same || !isWhitespace(segment.text) {
                tidied.append(segment)
            } else if segment.kind == .added {
                tidied.append(Segment(.same, segment.text))
            }
        }
        return merge(tidied)
    }

    /// How many words of `removed` come back in `added` but for capitals and accent encoding.
    private static func matchedWords(_ removed: String, _ added: String) -> Int {
        if removed.unicodeScalars.isEmpty || added.unicodeScalars.isEmpty { return 0 }
        var left: [[UInt32]: Int] = [:]
        for key in wordKeys(removed) { left[key, default: 0] += 1 }
        var matched = 0
        for key in wordKeys(added) {
            if let count = left[key], count > 0 {
                left[key] = count - 1
                matched += 1
            }
        }
        return matched
    }

    /// The word tokens of `text`, composed (NFC) and in lower case, scalar by scalar.
    private static func wordKeys(_ text: String) -> [[UInt32]] {
        var keys: [[UInt32]] = []
        for token in tokens(text) {
            guard let first = token.unicodeScalars.first else { continue }
            if !WordCount.isCJKWordCharacter(first.value), !isWordScalar(first) { continue }
            keys.append(lowerKey(token))
        }
        return keys
    }

    /// A token composed (NFC) and in lower case, scalar by scalar.
    private static func lowerKey(_ token: String) -> [UInt32] {
        var key: [UInt32] = []
        for scalar in token.precomposedStringWithCanonicalMapping.unicodeScalars {
            // Unicode's full lower-case mapping (Windows maps İ the same way by hand).
            if scalar.value == 0x130 {
                key += [0x69, 0x307]
            } else {
                key += scalar.properties.lowercaseMapping.unicodeScalars.map(\.value)
            }
        }
        return key
    }
}

// MARK: Long dictations (WO-85)

extension CleanupDiff {
    /// A dictation of more paragraphs than this (or more words than `longWords`) shows only what changed.
    public static let longParagraphs = 3

    /// A dictation of more words than this (as `WordCount` counts them) shows only what changed.
    public static let longWords = 400

    /// A changed paragraph of more sentences than this shows only the sentences round its changes; a shorter one shows
    /// whole, as a paragraph reads best.
    public static let longSentences = 8

    /// Inside a long changed paragraph (`longSentences`), a run of unchanged sentences collapses when it holds at least this many, after the
    /// one that follows a change (kept as context). A single sentence stays: its line would be as long as it.
    public static let collapsedSentences = 2

    /// A part of a long dictation's "What clean-up changed": a changed paragraph, or the part of one round its changes
    /// (`changed`); the first sentence of the unchanged paragraph after a change (`context`); or a run of unchanged
    /// paragraphs or sentences, as one quiet line that opens in place (`collapsed`).
    public enum BlockKind: Sendable {
        case changed, context, collapsed
    }

    /// One block. `segments`: a changed block's segments, or a context block's sentence as one same segment. `texts`: a
    /// collapsed block's paragraphs (or its sentences, as one text, when `sentences`), to show when it's opened; `count`
    /// how many paragraphs or sentences it holds. `firstChange`: the number of a changed block's first change in the
    /// whole dictation (from 0), and `changes` how many it holds.
    public struct Block: Sendable {
        public let kind: BlockKind
        public let segments: [Segment]
        public let texts: [String]
        public let count: Int
        public let sentences: Bool
        public let firstChange: Int
        public let changes: Int
    }

    /// A dictation's blocks, with how many changes there are (runs of removed and added segments between unchanged
    /// ones), in how many paragraphs, of how many, for "12 changes in 9 of 14 paragraphs". `isLong`: more than
    /// `longParagraphs` paragraphs or `longWords` words, so History shows the blocks; a shorter one shows its segments
    /// whole, as before.
    public struct BlockList: Sendable {
        public let items: [Block]
        public let changes: Int
        public let changedParagraphs: Int
        public let paragraphs: Int
        public let isLong: Bool
    }

    /// The segments as blocks (WO-85). Paragraphs are parted by whitespace with a line break in it, in the unchanged
    /// text (the cleaned-up text's breaks; a break clean-up took out joins two). An unchanged paragraph run collapses
    /// into one block; after a change, the first sentence of the run's first paragraph goes before it as context (and
    /// is the whole run when that paragraph is that one sentence). A changed paragraph shows whole; one of more than
    /// `longSentences` sentences is shown but for its runs of unchanged sentences: each keeps the sentence after a
    /// change, and the rest collapse when they are at least `collapsedSentences`. Linear in the segments' length. The same on Windows; both run
    /// testdata/diff-blocks-cases.json.
    public static func blocks(_ segments: [Segment]) -> BlockList {
        let parts = paragraphs(segments)
        let words = WordCount.count(segments.filter { $0.kind != .removed }.map(\.text).joined())
        let isLong = parts.count > longParagraphs || words > longWords
        var blocks: [Block] = []
        var changes = 0
        var changedParagraphs = 0
        var run: [String] = []
        var afterChange = false
        func flush() {
            if run.isEmpty { return }
            if afterChange {
                let sentence = firstSentence(run[0])
                blocks.append(Block(kind: .context, segments: [Segment(.same, sentence)], texts: [], count: 0,
                                    sentences: false, firstChange: changes, changes: 0))
                if run.count == 1, sentence.unicodeScalars.elementsEqual(run[0].unicodeScalars) {
                    run = []
                    return
                }
            }
            blocks.append(Block(kind: .collapsed, segments: [], texts: run, count: run.count, sentences: false,
                                firstChange: changes, changes: 0))
            run = []
        }
        for part in parts {
            if changeCount(part) == 0 {
                run.append(part.map(\.text).joined())
                continue
            }
            flush()
            changedParagraphs += 1
            let sentences = self.sentences(part)
            let changed = sentences.map { changeCount($0) > 0 }
            // Shown: a changed sentence, the one after it, and a run of unchanged ones too short to collapse.
            var shown = [Bool](repeating: false, count: sentences.count)
            let whole = sentences.count <= longSentences
            for i in sentences.indices { shown[i] = whole || changed[i] || (i > 0 && changed[i - 1]) }
            var piece: [Segment] = []
            var index = 0
            while index < sentences.count {
                if shown[index] {
                    piece += sentences[index]
                    index += 1
                    continue
                }
                var end = index
                while end < sentences.count, !shown[end] { end += 1 }
                if end - index < collapsedSentences {
                    for k in index..<end { piece += sentences[k] }
                    index = end
                    continue
                }
                if !piece.isEmpty {
                    changes += addChanged(&blocks, piece, changes)
                    piece = []
                }
                var hidden = ""
                for k in index..<end {
                    for segment in sentences[k] { hidden += segment.text }
                }
                blocks.append(Block(kind: .collapsed, segments: [], texts: [hidden], count: end - index, sentences: true,
                                    firstChange: changes, changes: 0))
                index = end
            }
            if !piece.isEmpty { changes += addChanged(&blocks, piece, changes) }
            afterChange = true
        }
        flush()
        return BlockList(items: blocks, changes: changes, changedParagraphs: changedParagraphs, paragraphs: parts.count,
                         isLong: isLong)
    }

    /// Adds a changed block of `piece`'s segments, joined; returns how many changes it holds.
    private static func addChanged(_ blocks: inout [Block], _ piece: [Segment], _ firstChange: Int) -> Int {
        let merged = merge(piece)
        let count = changeCount(merged)
        blocks.append(Block(kind: .changed, segments: merged, texts: [], count: 1, sentences: false,
                            firstChange: firstChange, changes: count))
        return count
    }

    /// How many changed blocks a long comparison shows at first, and how many more each "Show more changes" adds, so the
    /// page never grows with a dictation that changed throughout (WO-85).
    public static let changedBlocksShown = 40

    /// How many of `items` show while `changedBlocks` changed blocks may: up to the first changed block past them (the
    /// context and the collapse line after the last one stay), or all.
    public static func shownCount(_ items: [Block], changedBlocks: Int) -> Int {
        var seen = 0
        for index in items.indices where items[index].kind == .changed {
            if seen == max(changedBlocks, 0) { return index }
            seen += 1
        }
        return items.count
    }

    /// The index of the changed block holding change `number` (from 0), nil when none does.
    public static func blockIndex(_ items: [Block], change number: Int) -> Int? {
        items.firstIndex { block in
            block.kind == .changed && number >= block.firstChange && number < block.firstChange + block.changes
        }
    }

    /// How many changed blocks there are in `items` up to and including `index`: what `shownCount` needs to show it.
    public static func changedBlocks(_ items: [Block], through index: Int) -> Int {
        guard !items.isEmpty else { return 0 }
        return items[0...min(max(index, 0), items.count - 1)].reduce(0) { $0 + ($1.kind == .changed ? 1 : 0) }
    }

    /// Where Previous (`delta` -1) or Next (1) goes from the changed block at `current` (WO-93): the changed block
    /// before or after it, held at both ends. With no `current` (nothing gone to or scrolled to yet), Next goes to the
    /// first changed block and Previous to the last one among the first `shown` blocks, so it never opens every changed
    /// block at once. Nil when nothing changed. As Windows; testdata/diff-navigation-cases.json.
    public static func stepTarget(_ items: [Block], current: Int?, delta: Int, shown: Int) -> Int? {
        let changed = items.indices.filter { items[$0].kind == .changed }
        guard let first = changed.first else { return nil }
        if let current, let at = changed.firstIndex(of: current) {
            return changed[min(max(at + delta, 0), changed.count - 1)]
        }
        if delta > 0 { return first }
        return changed.last { $0 < shown } ?? first
    }

    /// How many changed blocks may show once the block at `target` is gone to: as many as now, or as many more as each
    /// "Show more changes" adds until it's among them (WO-93).
    public static func changedShown(_ items: [Block], goingTo target: Int, from changedShown: Int) -> Int {
        let needed = changedBlocks(items, through: target)
        var shown = max(changedShown, 0)
        while shown < needed { shown += changedBlocksShown }
        return shown
    }

    /// The position of the changed block at `index` among the changed blocks (from 0), nil when it isn't one.
    public static func changedPosition(_ items: [Block], of index: Int?) -> Int? {
        guard let index, items.indices.contains(index), items[index].kind == .changed else { return nil }
        return changedBlocks(items, through: index) - 1
    }

    /// Where a changed block is drawn, top and bottom, from the top of the scroll view showing it.
    public struct BlockFrame: Sendable {
        public let index: Int
        public let top: Double
        public let bottom: Double

        public init(index: Int, top: Double, bottom: Double) {
            self.index = index
            self.top = top
            self.bottom = bottom
        }
    }

    /// The changed block the scrolled detail is at (WO-93): of the changed blocks on screen (any part between 0 and
    /// `viewport`), the one nearest the middle (0 off it when it spans the middle; the earlier on a tie), or the last of
    /// them when the detail is scrolled to its end (`atEnd`), where the last can't reach the middle. Nil when none is on
    /// screen. As Windows; testdata/diff-navigation-cases.json.
    public static func nearestChanged(_ items: [Block], frames: [BlockFrame], viewport: Double, atEnd: Bool) -> Int? {
        let visible = frames
            .filter { items.indices.contains($0.index) && items[$0.index].kind == .changed }
            .filter { $0.bottom > 0 && $0.top < viewport }
            .sorted { $0.index < $1.index }
        guard !visible.isEmpty else { return nil }
        if atEnd { return visible.last?.index }
        let middle = viewport / 2
        var best: (index: Int, distance: Double)?
        for frame in visible {
            let distance = frame.top <= middle && middle <= frame.bottom ? 0 : min(abs(frame.top - middle), abs(frame.bottom - middle))
            if best == nil || distance < best!.distance { best = (frame.index, distance) }
        }
        return best?.index
    }

    /// How many changes the segments hold: runs of removed and added segments between unchanged ones.
    public static func changeCount(_ segments: [Segment]) -> Int {
        var count = 0
        for i in segments.indices where segments[i].kind != .same && (i == 0 || segments[i - 1].kind == .same) {
            count += 1
        }
        return count
    }

    /// The segments in paragraphs: an unchanged segment is cut at each whitespace run with a line break in it, which
    /// belongs to neither side. A paragraph is never empty.
    public static func paragraphs(_ segments: [Segment]) -> [[Segment]] {
        var result: [[Segment]] = []
        var current: [Segment] = []
        for segment in segments {
            if segment.kind != .same {
                current.append(segment)
                continue
            }
            let scalars = Array(segment.text.unicodeScalars)
            var start = 0
            var index = 0
            while index < scalars.count {
                if !scalars[index].properties.isWhitespace {
                    index += 1
                    continue
                }
                var end = index
                var breaks = false
                while end < scalars.count, scalars[end].properties.isWhitespace {
                    if isLineBreak(scalars[end]) { breaks = true }
                    end += 1
                }
                if breaks {
                    if index > start { current.append(Segment(.same, join(scalars, start, index))) }
                    if !current.isEmpty { result.append(current) }
                    current = []
                    start = end
                }
                index = end
            }
            if scalars.count > start { current.append(Segment(.same, join(scalars, start, scalars.count))) }
        }
        if !current.isEmpty { result.append(current) }
        return result
    }

    /// A paragraph's segments in sentences: an unchanged segment is cut after each sentence end (`sentenceEnd`), the
    /// whitespace after it going with the sentence it ends. A sentence is never empty.
    public static func sentences(_ paragraph: [Segment]) -> [[Segment]] {
        var result: [[Segment]] = []
        var current: [Segment] = []
        for position in paragraph.indices {
            let segment = paragraph[position]
            if segment.kind != .same {
                current.append(segment)
                continue
            }
            let scalars = Array(segment.text.unicodeScalars)
            let open = position + 1 < paragraph.count
            var start = 0
            var index = 0
            while index < scalars.count {
                let end = sentenceEnd(scalars, index, open)
                if end < 0 {
                    index += 1
                    continue
                }
                current.append(Segment(.same, join(scalars, start, end)))
                result.append(current)
                current = []
                start = end
                index = end
            }
            if scalars.count > start { current.append(Segment(.same, join(scalars, start, scalars.count))) }
        }
        if !current.isEmpty { result.append(current) }
        return result
    }

    /// A paragraph's first sentence, for context: up to its first sentence end, without the whitespace after it; the
    /// whole paragraph when it has no other.
    public static func firstSentence(_ paragraph: String) -> String {
        let scalars = Array(paragraph.unicodeScalars)
        for index in scalars.indices {
            let end = sentenceEnd(scalars, index, false)
            if end < 0 { continue }
            var rest = end
            while rest < scalars.count, scalars[rest].properties.isWhitespace { rest += 1 }
            if rest == scalars.count { return paragraph }
            var stop = end
            while stop > 0, scalars[stop - 1].properties.isWhitespace { stop -= 1 }
            return join(scalars, 0, stop)
        }
        return paragraph
    }

    /// Where a sentence ending at `index` stops, or -1: a . ! ? … (or Chinese 。！？) with any closing quotes and
    /// brackets after it, then whitespace (taken with it) or, after a Chinese end, anything. Not at the text's end
    /// (nothing follows to part from), unless it's `open` (another segment follows) and the end is Chinese; and not
    /// "3.5".
    private static func sentenceEnd(_ scalars: [Unicode.Scalar], _ index: Int, _ open: Bool) -> Int {
        let value = scalars[index].value
        let wide = value == 0x3002 || value == 0xFF01 || value == 0xFF1F
        if !wide, value != 0x2E, value != 0x21, value != 0x3F, value != 0x2026 { return -1 }
        var end = index + 1
        while end < scalars.count, isCloser(scalars[end].value) { end += 1 }
        if end == scalars.count { return open && wide ? end : -1 }
        if scalars[end].properties.isWhitespace {
            while end < scalars.count, scalars[end].properties.isWhitespace { end += 1 }
            return end
        }
        return wide ? end : -1
    }

    private static func isCloser(_ value: UInt32) -> Bool {
        [0x22, 0x27, 0x29, 0x5D, 0x201D, 0x2019, 0xBB, 0x203A, 0x300D, 0x300F, 0xFF09].contains(value)
    }

    private static func isLineBreak(_ scalar: Unicode.Scalar) -> Bool {
        [0x0A, 0x0B, 0x0C, 0x0D, 0x85, 0x2028, 0x2029].contains(scalar.value)
    }

    private static func join(_ scalars: [Unicode.Scalar], _ start: Int, _ end: Int) -> String {
        var view = String.UnicodeScalarView()
        view.append(contentsOf: scalars[start..<end])
        return String(view)
    }
}
