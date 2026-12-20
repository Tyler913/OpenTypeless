import Foundation
import Testing
@testable import TypelessCore

/// WO-64: a bounded list's edge cuts a row, so it says there is more; the same on both platforms.
@Suite struct ListCutTests {
    struct Case: Decodable {
        let name: String
        let rows: [Double]
        let max: Double
        let height: Double
    }

    struct File: Decodable {
        let cases: [Case]
    }

    /// testdata/list-cut-cases.json, shared with the Windows tests.
    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/list-cut-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    @Test func heights() throws {
        let file = try Self.cases()
        #expect(!file.cases.isEmpty)
        for item in file.cases {
            let height = ListCut.height(rows: item.rows, maxHeight: item.max)
            #expect(abs(height - item.height) < 0.01, "\(item.name): \(height)")
            #expect(height <= item.max + 0.01)
        }
    }
}
