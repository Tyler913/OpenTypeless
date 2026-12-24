import Foundation
import Testing
@testable import TypelessCore

/// The settings window's places and pages (WO-100, WO-217): links, old names, and that no setting was lost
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
        /// The row or section is under another title now (WO-105); otherwise only its page changed.
        let renamed: Bool?
    }

    /// A row of 4.0's plan (docs/evolution/research/4.0/README.md) and where it is now.
    struct Planned: Decodable {
        let row: String
        let now: String
        let platform: String
    }

    struct Cases: Decodable {
        let places: [String]
        let pages: [String]
        let plan: [Planned]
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
        #expect(cases.places == SettingsPages.places)
        #expect(cases.pages == SettingsPages.all)
        #expect(cases.places.flatMap { SettingsPages.tabs(of: $0) } == cases.pages)
        #expect(SettingsIndex.entries.filter { $0.kind == .page }.map(\.page) == cases.pages)
    }

    @Test func linksOpenTheNewPages() throws {
        for item in try Self.cases().links {
            #expect(AppLink.settingsPage(item.link) == item.page, "\(item.link)")
        }
        // Every old name lands on a page there is.
        for (old, new) in SettingsPages.renamed {
            #expect(SettingsPages.all.contains(new) || new == "modes/keys", "\(old)")
            #expect(SettingsPages.page(old).map { SettingsPages.all.contains($0) } == true, "\(old)")
        }
        #expect(SettingsPages.page("modes/ask") == "modes" && SettingsPages.modePane("modes/ask") == "ask")
        #expect(SettingsPages.page("keys") == "modes" && SettingsPages.modePane("keys") == "keys")
        #expect(SettingsPages.modePane("modes") == nil && SettingsPages.modePane("words") == nil)
    }

    /// Every row of 4.0's plan is somewhere: an entry of the index on its platform, on a page there is.
    @Test func everyRowOfThePlanHasAPlace() throws {
        let plan = try Self.cases().plan
        #expect(plan.count >= 60)
        for item in plan {
            #expect(SettingsIndex.entries.contains { $0.key == item.now && ($0.platform == .both || $0.platform.rawValue == item.platform) },
                    "\(item.row): \(item.now)")
        }
        #expect(Set(plan.map(\.row)).count == plan.count)
    }

    /// What a key names after its page: "Permissions/Microphone" of "settings/recording/Permissions/Microphone".
    private static func tail(_ key: String) -> String {
        let page = SettingsPages.all.filter { key == $0 || key.hasPrefix($0 + "/") }.max { $0.count < $1.count }
            ?? String(key.prefix { $0 != "/" })
        return String(key.dropFirst(page.count + 1))
    }

    @Test func everySettingOfTheOldIndexHasAHome() throws {
        let moves = try Self.cases().moves
        #expect(moves.count >= 200)
        for move in moves {
            let platform = SettingsIndex.Platform(rawValue: move.platform)
            #expect(SettingsIndex.entries.contains { $0.key == move.new && $0.platform == platform }, "\(move.old) → \(move.new)")
            // The old page, if it's gone, is one of the renamed ones.
            let oldPage = String(move.old.split(separator: "/").first ?? "")
            #expect(SettingsPages.all.contains(oldPage) || SettingsPages.renamed[oldPage] != nil, "\(move.old)")
            // Only the page changed, unless the case says the row is under another title now (as SettingsPagesTests.cs).
            if move.old.contains("/"), move.renamed == nil {
                #expect(Self.tail(move.old) == Self.tail(move.new).replacingOccurrences(of: "Live preview/", with: "While recording/"),
                        "\(move.old) → \(move.new)")
            }
        }
        // Each entry is listed once (the 3.14 index's, the 3.15 rows WO-105 moved, the 3.25 index's), and the places they went are
        // entries of the index, each counted once.
        #expect(Set(moves.map { "\($0.old)|\($0.platform)" }).count == moves.count)
        #expect(SettingsIndex.entries.count >= Set(moves.map { "\($0.new)|\($0.platform)" }).count)
    }
}
