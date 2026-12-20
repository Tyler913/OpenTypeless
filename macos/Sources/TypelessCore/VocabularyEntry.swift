import Foundation

/// One entry of the vocabulary: a term, or a correction pair "heard → written" (WO-60) such as `TypeList → Typeless`
/// or `克劳德 → Claude`, which puts the written side in wherever the heard side comes out of a dictation, in code, after
/// the clean-up (or on the transcript when clean-up is off). Wispr Flow's dictionary, Aqua's Replacements and VoiceInk's
/// Word Replacements do the same; it fixes the names the speech model keeps getting wrong deterministically, instead of
/// hoping the clean-up follows a hint.
///
/// The vocabulary is still the comma-separated text it always was, so a plain term stays a plain term and every saved
/// vocabulary reads as before; an entry is a pair when it holds an arrow (→, ->, =>, ⇒) with text on both sides. The
/// written side is what speech-to-text and the clean-up get as the vocabulary (see `terms`), so the hints stay terms.
/// Same as Windows' `VocabularyEntry`.
public struct VocabularyEntry: Sendable, Equatable {
    /// What recognition writes instead, replaced by `term`; nil for a plain term.
    public let heard: String?
    /// The term, as it is written.
    public let term: String

    /// The arrows a pair may be typed with; it's stored and shown with the first.
    public static let arrows = ["→", "->", "=>", "⇒"]

    public init(heard: String?, term: String) {
        let heard = heard?.trimmingCharacters(in: .whitespacesAndNewlines)
        self.heard = heard?.isEmpty == false ? heard : nil
        self.term = term.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// An entry as it's typed or stored: "heard → written", or a term. An arrow with nothing on one side isn't a pair:
    /// the entry is a term, as typed.
    public init(_ text: String) {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        var first: Range<String.Index>?
        for arrow in Self.arrows {
            if let found = trimmed.range(of: arrow, options: .literal), first.map({ found.lowerBound < $0.lowerBound }) ?? true {
                first = found
            }
        }
        if let first {
            let heard = trimmed[..<first.lowerBound].trimmingCharacters(in: .whitespacesAndNewlines)
            let term = trimmed[first.upperBound...].trimmingCharacters(in: .whitespacesAndNewlines)
            if !heard.isEmpty, !term.isEmpty {
                self.heard = heard
                self.term = term
                return
            }
        }
        heard = nil
        term = trimmed
    }

    public var isPair: Bool { heard != nil }

    /// The entry as it's stored and shown: "TypeList → Typeless", or the term.
    public var text: String { heard.map { "\($0) → \(term)" } ?? term }

    /// The longer side in UTF-16 code units, which an import holds to `VocabularyTransfer.maxTermLength`.
    var longestSide: Int { max(term.utf16.count, heard?.utf16.count ?? 0) }

    /// An entry as it's stored: "TypeList -> Typeless" is "TypeList → Typeless".
    public static func normalized(_ text: String) -> String { VocabularyEntry(text).text }

    /// The terms of the entries, the written side of a pair, in order: the vocabulary speech-to-text and the clean-up get.
    public static func terms(_ entries: [String]) -> [String] {
        entries.map { VocabularyEntry($0).term }.filter { !$0.isEmpty }
    }

    /// The entries' pairs, in order, as corrections from the heard side to the written one.
    public static func pairs(_ entries: [String]) -> [Correction] {
        entries.compactMap { entry in
            let parsed = VocabularyEntry(entry)
            return parsed.heard.map { Correction(heard: $0, corrected: parsed.term) }
        }
    }

    /// `text` with each pair's heard side replaced by its written side, as written. The heard side is found the way a
    /// snippet's trigger is (`SnippetExpander`): in any case and in full- or half-width forms, as a whole word at a Latin
    /// edge but anywhere next to Chinese or Japanese (克劳德 is found in 我用克劳德写), with a space put in where Claude
    /// then meets Chinese, as the clean-up writes it. The longest heard side wins where two overlap, the text is searched
    /// once (a written side is never searched again), and the punctuation around a match stays. `count`: how many
    /// places changed.
    public static func replace(_ text: String, pairs: [Correction]) -> (text: String, count: Int) {
        guard !pairs.isEmpty, !text.isEmpty else { return (text, 0) }
        let snippets = pairs.map { Snippet(id: "", trigger: $0.heard, expansion: $0.corrected) }
        return SnippetExpander.substitute(text, snippets, asWords: true)
    }
}
