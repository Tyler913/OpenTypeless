import Foundation
import Testing
@testable import TypelessCore

/// testdata/snippet-variable-cases.json, shared with the Windows tests so both apps write the same text. Compared scalar
/// by scalar, as Windows compares strings.
@Suite struct SnippetVariableTests {
    private struct Entry: Decodable {
        let trigger: String
        let expansion: String
    }

    private struct VariableCase: Decodable {
        let id: String
        let expansion: String
        let language: String
        let now: String
        let clipboard: String?
        let expected: String
        let caretFromEnd: Int
    }

    private struct TextCase: Decodable {
        let id: String
        let text: String
        let snippets: [Entry]
        let now: String
        let language: String
        let clipboard: String?
        let expected: String
        let caretFromEnd: Int
        let readsClipboard: Bool
    }

    private struct CaretCase: Decodable {
        let id: String
        let inserted: String
        let expanded: String
        let caretFromEnd: Int
        let expected: Int?
    }

    private struct CaseFile: Decodable {
        let cases: [VariableCase]
        let texts: [TextCase]
        let caret: [CaretCase]
    }

    private static func fixture() throws -> Data {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        return try Data(contentsOf: root.appendingPathComponent("testdata/snippet-variable-cases.json"))
    }

    /// "2026-12-20T15:07", a wall-clock time.
    private static func moment(_ text: String) -> SnippetVariables.Moment {
        let parts = text.split(whereSeparator: { $0 == "-" || $0 == "T" || $0 == ":" }).compactMap { Int($0) }
        return SnippetVariables.Moment(year: parts[0], month: parts[1], day: parts[2], hour: parts[3], minute: parts[4])
    }

    private static func same(_ a: String, _ b: String) -> Bool {
        Array(a.unicodeScalars) == Array(b.unicodeScalars)
    }

    @Test func sharedCases() throws {
        let file = try JSONDecoder().decode(CaseFile.self, from: Self.fixture())
        #expect(file.cases.count >= 15)
        for c in file.cases {
            let result = SnippetVariables.expand(c.expansion, now: Self.moment(c.now), language: c.language, clipboard: c.clipboard)
            #expect(Self.same(result.text, c.expected), "\(c.id): \(result.text)")
            #expect(result.caretFromEnd == c.caretFromEnd, "\(c.id): caret \(result.caretFromEnd)")
        }
    }

    @Test func sharedTexts() throws {
        let file = try JSONDecoder().decode(CaseFile.self, from: Self.fixture())
        for c in file.texts {
            var reads = 0
            let clipboard = c.clipboard
            let context = SnippetVariables.Context(now: Self.moment(c.now), language: c.language, clipboard: {
                reads += 1
                return clipboard
            })
            let snippets = c.snippets.map { Snippet(trigger: $0.trigger, expansion: $0.expansion) }
            let result = SnippetExpander.expand(c.text, with: snippets, variables: context)
            #expect(Self.same(result.text, c.expected), "\(c.id): \(result.text)")
            #expect(result.caretFromEnd == c.caretFromEnd, "\(c.id): caret \(result.caretFromEnd)")
            #expect((reads > 0) == c.readsClipboard && reads <= 1, "\(c.id): clipboard read \(reads) times")
        }
    }

    @Test func sharedCarets() throws {
        let file = try JSONDecoder().decode(CaseFile.self, from: Self.fixture())
        for c in file.caret {
            let actual = SnippetVariables.caretInInserted(c.inserted, expanded: c.expanded, caretFromEnd: c.caretFromEnd)
            #expect(actual == c.expected, "\(c.id): \(String(describing: actual))")
        }
    }

    @Test func sharedSegments() throws {
        let root = try #require(try JSONSerialization.jsonObject(with: Self.fixture()) as? [String: Any])
        let cases = try #require(root["segments"] as? [[String: Any]])
        for c in cases {
            let expansion = try #require(c["expansion"] as? String)
            let expected = try #require(c["segments"] as? [[Any]]).map { ($0[0] as? String ?? "", $0[1] as? Bool ?? false) }
            let actual = SnippetVariables.segments(expansion)
            #expect(actual.map(\.text) == expected.map(\.0), "\(expansion)")
            #expect(actual.map(\.isVariable) == expected.map(\.1), "\(expansion)")
        }
        #expect(SnippetVariables.hasVariables("At {time}"))
        #expect(!SnippetVariables.hasVariables("{{time} {name}"))
    }

    /// WO-180: the editor's live line, with a word where the clipboard would go (shared with the Windows tests). It takes
    /// no way to read the clipboard, so its text can't come from there.
    @Test func previewsNeverReadTheClipboard() throws {
        let root = try #require(try JSONSerialization.jsonObject(with: Self.fixture()) as? [String: Any])
        let cases = try #require(root["previews"] as? [[String: Any]])
        #expect(cases.count >= 6)
        for c in cases {
            let id = c["id"] as? String ?? ""
            let expansion = try #require(c["expansion"] as? String)
            let now = try #require(c["now"] as? String)
            let language = try #require(c["language"] as? String)
            let word = try #require(c["clipboardWord"] as? String)
            let expected = try #require(c["expected"] as? String)
            let actual = SnippetVariables.preview(expansion, now: Self.moment(now), language: language, clipboardWord: word)
            #expect(Self.same(actual, expected), "\(id): \(actual)")
        }
    }

    /// WO-97: a preview's cut falls before a token, never inside it (shared with the Windows tests).
    @Test func sharedPreviewCuts() throws {
        let root = try #require(try JSONSerialization.jsonObject(with: Self.fixture()) as? [String: Any])
        let cases = try #require(root["previewCuts"] as? [[String: Any]])
        #expect(cases.count >= 6)
        for c in cases {
            let id = c["id"] as? String ?? ""
            let line = try #require(c["line"] as? String)
            let limit = try #require(c["limit"] as? Int)
            let expected = try #require(c["segments"] as? [[Any]]).map { ($0[0] as? String ?? "", $0[1] as? Bool ?? false) }
            let actual = SnippetVariables.previewSegments(line, limit: limit)
            #expect(actual.map(\.text) == expected.map(\.0), "\(id)")
            #expect(actual.map(\.isVariable) == expected.map(\.1), "\(id)")
        }
        #expect(SnippetVariables.previewLimit == 60)
    }

    /// Without variables the text is what the plain expansion gives, and the marker never reaches it.
    @Test func plainSnippetsAreUnchanged() {
        let snippets = [Snippet(trigger: "my email", expansion: "tyler@example.com"), Snippet(trigger: "sign off", expansion: "Best,\nTyler")]
        let context = SnippetVariables.Context(now: SnippetVariables.Moment(year: 2026, month: 12, day: 20, hour: 15, minute: 7),
                                               language: "en", clipboard: { Issue.record("clipboard read"); return nil })
        for text in ["Send it to my email, please.", "sign off.", "nothing", ""] {
            let result = SnippetExpander.expand(text, with: snippets, variables: context)
            #expect(Self.same(result.text, SnippetExpander.expand(text, with: snippets)) && result.caretFromEnd == 0)
        }
        let marker = String(SnippetVariables.marker)
        let marked = SnippetVariables.expand("a{cursor}" + marker + "b{clipboard}", now: SnippetVariables.Moment(year: 2026, month: 1, day: 1, hour: 0, minute: 0),
                                             language: "en", clipboard: marker)
        #expect(!marked.text.unicodeScalars.contains(SnippetVariables.marker))
    }

    @Test func weekdaysAreGregorian() {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "UTC")!
        var day = calendar.date(from: DateComponents(year: 1999, month: 12, day: 25, hour: 12))!
        let end = calendar.date(from: DateComponents(year: 2031, month: 1, day: 10))!
        while day < end {
            let moment = SnippetVariables.Moment.of(day, in: calendar.timeZone)
            #expect(moment.weekday == calendar.component(.weekday, from: day) - 1)
            day = calendar.date(byAdding: .day, value: 3, to: day)!
        }
    }
}
