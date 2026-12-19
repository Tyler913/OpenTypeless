import Foundation
import Testing
@testable import TypelessCore

/// WO-51: what a long settings list keeps while its search field holds text, the same on both platforms.
@Suite struct ListFilterTests {
    struct Case: Decodable {
        let text: String
        let query: String
        let matches: Bool
    }

    struct File: Decodable {
        let cases: [Case]
    }

    /// testdata/list-filter-cases.json, shared with the Windows tests.
    static func cases() throws -> [Case] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/list-filter-cases.json"))
        return try JSONDecoder().decode(File.self, from: data).cases
    }

    @Test func sharedCases() throws {
        let cases = try Self.cases()
        #expect(!cases.isEmpty)
        for item in cases {
            #expect(ListFilter.matches(item.text, query: item.query) == item.matches, "“\(item.text)” / “\(item.query)”")
        }
    }

    @Test func filterKeepsTheOrderAndAnEmptyQueryKeepsAll() {
        let names = ["OpenAI", "Groq", "Open WebUI", "DeepSeek"]
        #expect(ListFilter.filter(names, query: "  ") { $0 } == names)
        #expect(ListFilter.filter(names, query: "open") { $0 } == ["OpenAI", "Open WebUI"])
        #expect(ListFilter.filter(names, query: "zzz") { $0 }.isEmpty)
    }
}
