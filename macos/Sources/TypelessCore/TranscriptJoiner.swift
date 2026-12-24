import Foundation

public enum TranscriptJoiner {
    /// Joins per-chunk transcripts. Chinese and Japanese text is concatenated directly; elsewhere (Latin letters,
    /// digits, Korean, which puts spaces between words) a space goes in, so "hello" + "world" doesn't become
    /// "helloworld". Chinese next to a Latin word or a number gets one too, as the clean-up writes it (`spacedFromLatin`).
    public static func join(_ parts: [String]) -> String { join(parts, japanese: isJapanese(parts)) }

    /// `join`, for parts of a text that is known to be Japanese or not.
    static func join(_ parts: [String], japanese: Bool) -> String {
        var result = ""
        var last: Unicode.Scalar?
        for raw in parts {
            let part = raw.trimmingCharacters(in: .whitespacesAndNewlines)
            let start = part.unicodeScalars.prefix(2)
            guard let first = start.first else { continue }
            if let before = last, needsSpace(between: before, and: first, then: start.dropFirst().first, japanese: japanese) {
                result += " "
            }
            result += part
            last = part.unicodeScalars.last
        }
        return result
    }

    private static func needsSpace(between a: Unicode.Scalar, and b: Unicode.Scalar, then next: Unicode.Scalar?,
                                   japanese: Bool) -> Bool {
        if joinsWithoutSpace(a) || joinsWithoutSpace(b) {
            if SnippetExpander.isLatinWord(b.value), spacedFromLatin(a.value, japanese: japanese) { return true }
            return SnippetExpander.isLatinWord(a.value) && spacedFromLatin(b.value, japanese: japanese)
        }
        if CharacterSet.whitespacesAndNewlines.contains(a) || opening.contains(a) { return false }
        // After sentence punctuation like "." or "," a space reads naturally in Latin text, and none goes in before it: only
        // before a mark that opens something ("Está listo. ¿Lo mandamos?"), which a straight quotation mark or a "#" does when
        // a word or a number follows ("see issue" + "#12").
        guard CharacterSet.punctuationCharacters.contains(b) else { return true }
        if opening.contains(b) { return true }
        guard b == "\"" || b == "#", let next else { return false }
        return Character(next).isLetter || Character(next).isNumber
    }

    private static let opening: Set<Unicode.Scalar> = ["¿", "¡", "(", "[", "“", "„", "«"]

    // MARK: Spaces next to Chinese and Japanese

    /// The one place that says whether a space belongs between a Chinese or Japanese character and the Latin word or the
    /// number beside it, for joined parts, words put right, snippets and text fitted to the cursor. Chinese gets one, as the
    /// clean-up prompt asks for ("用 SwiftUI 写 3 个页面"); Japanese doesn't ("Claudeにまとめてもらう"), so kana never do, nor
    /// kanji in a text that `isJapanese`.
    static func spacedFromLatin(_ character: UInt32, japanese: Bool) -> Bool { !japanese && isHan(character) }

    /// Whether the text these are pieces of is Japanese: it has kana, and no character that only Chinese writes, so a Chinese
    /// sentence with a Japanese word in it stays Chinese. Kanji alone can't be told from Chinese, and count as that.
    static func isJapanese(_ texts: [String]) -> Bool {
        var kana = false
        for text in texts {
            for scalar in text.unicodeScalars {
                if onlyChinese.contains(scalar) { return false }
                if isKana(scalar.value) { kana = true }
            }
        }
        return kana
    }

    /// Everyday characters of Chinese, simplified and traditional, that Japanese has no use for.
    private static let onlyChinese = Set("这這们們吗嗎呢吧么麼你妳您她很说說对對让讓给还沒".unicodeScalars)

    /// Han in every block, the supplementary planes too (𠮷).
    static func isHan(_ value: UInt32) -> Bool {
        switch value {
        case 0x3400...0x4DBF, 0x4E00...0x9FFF, 0xF900...0xFAFF, 0x20000...0x3FFFF: return true
        default: return false
        }
    }

    /// Kana, half-width ones too.
    static func isKana(_ value: UInt32) -> Bool {
        switch value {
        case 0x3040...0x30FF, 0x31F0...0x31FF, 0xFF66...0xFF9F, 0x1B000...0x1B16F: return true
        default: return false
        }
    }

    /// Script written without spaces between words: Han, kana, CJK punctuation and full-width forms. Not Hangul, unlike
    /// `isCJK`: Korean separates its words with spaces, so two Korean chunks need one between them.
    static func joinsWithoutSpace(_ s: Unicode.Scalar) -> Bool {
        isCJK(s) && !(0xAC00...0xD7AF).contains(s.value)
    }

    static func isCJK(_ s: Unicode.Scalar) -> Bool {
        switch s.value {
        case 0x3000...0x303F, // CJK punctuation
             0x3040...0x30FF, // Kana
             0x3400...0x4DBF, 0x4E00...0x9FFF, 0xF900...0xFAFF, // Han
             0xAC00...0xD7AF, // Hangul
             0xFF00...0xFFEF: // Full-width forms
            return true
        default:
            return false
        }
    }
}
