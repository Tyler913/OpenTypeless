import Foundation
import Testing
@testable import TypelessCore

/// Where a search's rows hold what was typed, the same on both platforms.
@Suite struct FoundTextTests {
    struct Case: Decodable {
        let text: String
        let query: String
        let wordStarts: Bool
        let found: String?
    }

    struct File: Decodable {
        let cases: [Case]
    }

    /// testdata/found-text-cases.json, shared with the Windows tests.
    static func cases() throws -> [Case] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/found-text-cases.json"))
        return try JSONDecoder().decode(File.self, from: data).cases
    }

    @Test func sharedCases() throws {
        let cases = try Self.cases()
        #expect(!cases.isEmpty)
        for item in cases {
            let range = FoundText.range(of: item.query, in: item.text, wordStarts: item.wordStarts)
            #expect(range.map { String(item.text[$0]) } == item.found, "“\(item.text)” / “\(item.query)”")
        }
    }
}
