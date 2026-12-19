import Foundation

/// What clean-up changed: the transcript as spoken against the cleaned-up text, token by token, for History's
/// "What clean-up changed". Tokens are whitespace runs, single Chinese characters and kana (as `WordCount` counts them),
/// words (letters, marks and digits, with ' ’ - inside them) and any other single character. The tokens both texts start
/// and end with are left out of the table, and the rest is a longest common subsequence, so a small fix to a long
/// dictation stays cheap. Two whitespace runs always count as the same token: a line break the clean-up put in for a
/// list isn't a change of words.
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

    /// The largest table the comparison builds (cells, after the shared start and end are left out): about 8 MB.
    public static let maxCells = 2_000_000

    /// The segments that turn `raw` into `cleaned`: the non-removed texts joined are `cleaned` exactly, and the
    /// non-added ones are `raw` but for whitespace. Nil when the texts differ over too long a stretch to compare
    /// (`maxCells`). With `ignoringCase`, a word that only changed its capitals ("so" → "So") is the same word, shown
    /// as the cleaned-up text has it (the strength samples; History shows a capital as a change).
    public static func diff(raw: String, cleaned: String, ignoringCase: Bool = false) -> [Segment]? {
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
        // lcs[i, j]: the longest common subsequence of the middles' suffixes from i and j.
        let width = columns + 1
        var lcs = [Int32](repeating: 0, count: (rows + 1) * width)
        var i = rows - 1
        while i >= 0 {
            var j = columns - 1
            while j >= 0 {
                lcs[i * width + j] = x[start + i] == y[start + j]
                    ? lcs[(i + 1) * width + j + 1] + 1
                    : max(lcs[(i + 1) * width + j], lcs[i * width + j + 1])
                j -= 1
            }
            i -= 1
        }
        var p = 0, q = 0
        while p < rows, q < columns {
            if x[start + p] == y[start + q] {
                segments.append(Segment(.same, b[start + q]))
                p += 1
                q += 1
            } else if lcs[(p + 1) * width + q] >= lcs[p * width + q + 1] {
                segments.append(Segment(.removed, a[start + p]))
                p += 1
            } else {
                segments.append(Segment(.added, b[start + q]))
                q += 1
            }
        }
        while p < rows {
            segments.append(Segment(.removed, a[start + p]))
            p += 1
        }
        while q < columns {
            segments.append(Segment(.added, b[start + q]))
            q += 1
        }
        for k in (m - end)..<m { segments.append(Segment(.same, b[k])) }
        return tidy(merge(segments))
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
