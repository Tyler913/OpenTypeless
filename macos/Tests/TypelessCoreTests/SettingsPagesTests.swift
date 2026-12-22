import Foundation
import Testing
@testable import TypelessCore

/// The settings window's pages since 3.15 (WO-100): links, old names, and that no setting was lost
/// (SettingsPagesTests.cs reads the same cases).
@Suite struct SettingsPagesTests {
    struct Link: Decodable {
        let link: String
        let page: String?
    }

    struct Move: Decodable {
        let old: String
        let new: String
        let platform: String
    }

    struct Cases: Decodable {
        let pages: [String]
        let links: [Link]
        let moves: [Move]
    }

    static func cases() throws -> Cases {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/settings-page-cases.json"))
        return try JSONDecoder().decode(Cases.self, from: data)
    }

    @Test func thePagesAreTheSidebarsAndTheIndexHasEach() throws {
        let cases = try Self.cases()
        #expect(cases.pages == SettingsPages.all)
        #expect(SettingsIndex.entries.filter { $0.kind == .page }.map(\.page) == cases.pages)
    }

    @Test func linksOpenTheNewPages() throws {
        for item in try Self.cases().links {
            #expect(AppLink.settingsPage(item.link) == item.page, "\(item.link)")
        }
        // Every old name lands on a page there is.
        for page in SettingsPages.renamed.values { #expect(SettingsPages.all.contains(page)) }
    }

    @Test func everySettingOfTheOldIndexHasAHome() throws {
        let moves = try Self.cases().moves
        #expect(moves.count >= 90)
        for move in moves {
            let platform = SettingsIndex.Platform(rawValue: move.platform)
            #expect(SettingsIndex.entries.contains { $0.key == move.new && $0.platform == platform }, "\(move.old) → \(move.new)")
            // The old page, if it's gone, is one of the renamed ones.
            let oldPage = String(move.old.split(separator: "/").first ?? "")
            #expect(SettingsPages.all.contains(oldPage) || SettingsPages.renamed[oldPage] != nil, "\(move.old)")
        }
        // Each entry is listed once, and the new index only adds.
        #expect(Set(moves.map { "\($0.old)|\($0.platform)" }).count == moves.count)
        #expect(SettingsIndex.entries.count >= moves.count)
    }
}
