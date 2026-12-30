import Foundation

/// What stands on Words' stage (4.0, WO-218): how words of the list are heard and what's written for them, up to three, or
/// with no misheard form in the list yet an example of the app's own. The same as Windows (`WordSample`), with shared cases in
/// `testdata/word-sample-cases.json`.
public struct WordSample: Equatable, Sendable {
    /// A piece of what's written; `isWord`: a word the list puts right, which is underlined.
    public struct Run: Equatable, Sendable {
        public let text: String
        public let isWord: Bool

        public init(_ text: String, isWord: Bool) {
            self.text = text
            self.isWord = isWord
        }
    }

    /// What was heard.
    public let said: String
    /// What's written.
    public let got: [Run]

    /// At most this many words, each no longer than this (nor what was heard for it), so they stand on a line.
    static let most = 3
    static let longest = 24
    static let separator = " · "

    /// The sample for the page's rows, in their order: a pair says what it replaces, a learned word what it was last heard as.
    public static func of(_ rows: [WordList.Row]) -> WordSample {
        var said: [String] = []
        var got: [Run] = []
        for row in rows where said.count < most && !row.isMissing {
            guard let heard = row.replaces ?? row.learned?.heardAs.last, !heard.isEmpty, heard != row.term,
                  heard.count <= longest, row.term.count <= longest else { continue }
            if !got.isEmpty { got.append(Run(separator, isWord: false)) }
            said.append(heard)
            got.append(Run(row.term, isWord: true))
        }
        return said.isEmpty ? example : WordSample(said: said.joined(separator: separator), got: got)
    }

    /// The sample as one plain line (4.4, under Words' title): each heard form and its word, "story book → Storybook,
    /// type list → Typeless"; the app's example as its two words. Windows: `WordSample.Line`.
    public var line: String {
        if said == Self.example.said { return L("克劳德 → Claude，get hub → GitHub", "cloud → Claude, get hub → GitHub") }
        let heard = said.components(separatedBy: Self.separator)
        let words = got.filter(\.isWord).map(\.text)
        guard heard.count == words.count, got.count == 2 * words.count - 1 else { return said + " → " + got.map(\.text).joined() }
        return zip(heard, words).map { "\($0) → \($1)" }.joined(separator: ListLine.itemSeparator)
    }

    /// The app's own example, whose words are in the vocabulary a new user starts with.
    public static var example: WordSample {
        WordSample(said: L("让克劳德在 get hub 上开一个 PR", "ask cloud to open the pull request on get hub"),
                   got: marked(L("让 Claude 在 GitHub 上开一个 PR。", "Ask Claude to open the pull request on GitHub."),
                               words: ["Claude", "GitHub"]))
    }

    /// `text` cut into its runs, the first place of each of `words` marked.
    static func marked(_ text: String, words: [String]) -> [Run] {
        let places = words.compactMap { text.range(of: $0) }.sorted { $0.lowerBound < $1.lowerBound }
        var runs: [Run] = []
        var from = text.startIndex
        for place in places where place.lowerBound >= from {
            if place.lowerBound > from { runs.append(Run(String(text[from..<place.lowerBound]), isWord: false)) }
            runs.append(Run(String(text[place]), isWord: true))
            from = place.upperBound
        }
        if from < text.endIndex { runs.append(Run(String(text[from...]), isWord: false)) }
        return runs
    }
}
