import Foundation
import Testing
@testable import TypelessCore

/// WO-54: where the sections that close a two-column page go, the same on both platforms.
@Suite struct ColumnBalanceTests {
    struct Case: Decodable {
        let name: String
        let left: Double
        let right: Double
        let closing: [Double]
        let gap: Double
        let lanes: [Int]
        let ends: [Double]
    }

    struct File: Decodable {
        let cases: [Case]
    }

    /// testdata/column-balance-cases.json, shared with the Windows tests.
    static func cases() throws -> [Case] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/column-balance-cases.json"))
        return try JSONDecoder().decode(File.self, from: data).cases
    }

    @Test func sharedCases() throws {
        let cases = try Self.cases()
        #expect(!cases.isEmpty)
        for item in cases {
            #expect(ColumnBalance.lanes(left: item.left, right: item.right, closing: item.closing, gap: item.gap) == item.lanes,
                    "\(item.name)")
            let ends = ColumnBalance.ends(left: item.left, right: item.right, closing: item.closing, gap: item.gap)
            #expect([ends.left, ends.right] == item.ends, "\(item.name)")
        }
    }
}
