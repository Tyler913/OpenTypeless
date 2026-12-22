import Foundation
import Testing
@testable import TypelessCore

/// The settings window's search: what a query finds, in which order, in every UI language.
@Suite struct SettingsIndexTests {
    /// testdata/settings-search-cases.json, shared with the Windows tests so both apps find the same settings.
    static func cases() throws -> [[String: Any]] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/settings-search-cases.json"))
        let object = try JSONSerialization.jsonObject(with: data) as! [String: Any]
        return object["cases"] as! [[String: Any]]
    }

    @Test func searchFollowsSharedCases() throws {
        let cases = try Self.cases()
        #expect(cases.count >= 24)
        for item in cases {
            let name = item["name"] as! String
            let language = AppLanguage(rawValue: item["language"] as! String)!
            // A case that names no platform holds on both.
            let platforms = (item["platform"] as? String).map { [SettingsIndex.Platform(rawValue: $0)!] } ?? [.macOS, .windows]
            for platform in platforms {
                let results = SettingsIndex.search(item["query"] as! String, language: language, platform: platform,
                                                   modes: item["modes"] as? [String] ?? [])
                #expect(results.first?.entry.key == item["first"] as? String, "\(name) on \(platform)")
                if let title = item["title"] as? String {
                    #expect(results.first?.title == title, "\(name) on \(platform)")
                }
                if let count = item["count"] as? Int {
                    #expect(results.count == count, "\(name) on \(platform): \(results.map(\.entry.key))")
                }
                if let least = item["minCount"] as? Int {
                    #expect(results.count >= least, "\(name) on \(platform): \(results.map(\.entry.key))")
                }
            }
        }
    }

    @Test func resultsAreInTheUILanguageWithTheirPlace() {
        let english = SettingsIndex.search("mic", language: .en).first
        // The permission row shows as what it is (WO-104), beside the Microphone section; it lands by its own title.
        #expect(english?.title == "Microphone permission")
        #expect(english?.rowTitle == "Microphone")
        #expect(english?.path == "Recording & text › Permissions")
        let chinese = SettingsIndex.search("mic", language: .zh).first
        #expect(chinese?.title == "麦克风权限")
        #expect(chinese?.path == "录音与文字 › 权限")
        let section = SettingsIndex.search("snippets", language: .en).first
        #expect(section?.title == "Snippets")
        #expect(section?.path == "Words")
        #expect(SettingsIndex.search("history", language: .en).first?.path == "")
    }

    @Test func everyEntryHasAPageAndTheRightTitles() {
        let pages = Set(SettingsIndex.entries.filter { $0.kind == .page }.map(\.page))
        #expect(pages == ["home", "history", "keys", "recording", "words", "style", "apps", "ai", "general"])
        for entry in SettingsIndex.entries {
            #expect(pages.contains(entry.page), "\(entry.key)")
            switch entry.kind {
            case .page: #expect(entry.pageTitle != nil && entry.section == nil && entry.row == nil, "\(entry.key)")
            case .section: #expect(entry.section != nil && entry.row == nil, "\(entry.key)")
            case .row: #expect(entry.section != nil && entry.row != nil, "\(entry.key)")
            }
        }
    }

    @Test func normalisingFoldsCaseAccentsAndWidth() {
        #expect(String(String.UnicodeScalarView(SettingsIndex.normalized("Périphérique"))) == "peripherique")
        #expect(String(String.UnicodeScalarView(SettingsIndex.normalized("ＭＩＣ"))) == "mic")
    }
}
