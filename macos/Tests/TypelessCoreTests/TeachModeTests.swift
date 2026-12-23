import Foundation
import Testing
@testable import TypelessCore

/// WO-210: when Home offers "Teach a mode", the same on both platforms (testdata/teach-mode-cases.json).
@Suite struct TeachModeTests {
    struct OfferCase: Decodable {
        let name: String
        let dictations: Int
        let modes: Int
        let settled: Bool
        let notice: Bool
        let expected: Bool
    }

    struct File: Decodable {
        let offers: [OfferCase]
    }

    @Test func offersFollowSharedCases() throws {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/teach-mode-cases.json"))
        let cases = try JSONDecoder().decode(File.self, from: data).offers
        #expect(!cases.isEmpty)
        for item in cases {
            let offered = TeachMode.isOffered(dictations: item.dictations, modes: item.modes, settled: item.settled, hasNotice: item.notice)
            #expect(offered == item.expected, "\(item.name)")
        }
    }
}
