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
                if let path = item["path"] as? String {
                    #expect(results.first?.path == path, "\(name) on \(platform)")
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
        #expect(english?.path == "Settings › Recording & text")
        let chinese = SettingsIndex.search("mic", language: .zh).first
        #expect(chinese?.title == "麦克风权限")
        #expect(chinese?.path == "设置 › 录音与文字")
        let section = SettingsIndex.search("snippets", language: .en).first
        #expect(section?.title == "Snippets")
        #expect(section?.path == "Words")
        #expect(SettingsIndex.search("history", language: .en).first?.path == "")
    }

    @Test func everyEntryHasAPageAndTheRightTitles() {
        let pages = Set(SettingsIndex.entries.filter { $0.kind == .page }.map(\.page))
        #expect(pages == Set(SettingsPages.all))
        for entry in SettingsIndex.entries {
            #expect(pages.contains(entry.page), "\(entry.key)")
            switch entry.kind {
            case .page: #expect(entry.pageTitle != nil && entry.section == nil && entry.row == nil, "\(entry.key)")
            case .section: #expect(entry.section != nil && entry.row == nil, "\(entry.key)")
            case .row: #expect(entry.section != nil && entry.row != nil, "\(entry.key)")
            }
        }
    }

    /// WO-168: a message that sends people to "Settings → a page" names one that exists, by its own name in every
    /// language; the two about links name the page their switch is on. (Links moved to General, and both still said
    /// "Keys & modes".)
    @Test func messagesNamePagesThatExist() throws {
        let sends = "in Settings → "
        let pages = SettingsIndex.entries.filter { $0.kind == .page }
        func named(_ english: String) -> SettingsIndex.Entry? {
            guard let range = english.range(of: sends) else { return nil }
            let rest = String(english[range.upperBound...])
            return pages.filter { rest.hasPrefix($0.pageTitle?.en ?? "?") }
                .max { ($0.pageTitle?.en.count ?? 0) < ($1.pageTitle?.en.count ?? 0) }
        }
        // As the app's code writes them: L("中文", "English").
        let sources = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("Sources/OpenTypeless")
        let call = #/L\("([^"]*)",\s*"([^"]*in Settings → [^"]*)"\)/#
        var links: [String] = []
        var found = 0
        for name in try FileManager.default.subpathsOfDirectory(atPath: sources.path) where name.hasSuffix(".swift") {
            let code = try String(contentsOf: sources.appendingPathComponent(name), encoding: .utf8)
            guard code.contains(sends) else { continue }
            for match in code.matches(of: call) {
                let chinese = String(match.output.1), english = String(match.output.2)
                found += 1
                let page = try #require(named(english), "\(english): no such page")
                let title = try #require(page.pageTitle)
                #expect(chinese.contains(title.zh), "\(chinese)")
                if english.hasPrefix("Links ") { links.append(page.page) }
            }
        }
        #expect(found >= 3)
        let row = try #require(SettingsIndex.entries.first { $0.row?.en == "Let links start dictation" })
        #expect(links == [row.page, row.page])
        // And in the other languages.
        let keys = Translations.table.keys.filter { $0.contains(sends) }
        #expect(keys.count >= 4)
        for key in keys {
            let page = try #require(named(key), "\(key): no such page")
            let title = try #require(page.pageTitle)
            for (code, text) in Translations.table[key] ?? [:] {
                let language = try #require(AppLanguage(rawValue: code))
                #expect(text.contains(title.text(in: language)), "\(code): “\(text)” doesn't say “\(title.text(in: language))”")
            }
        }
    }

    @Test func normalisingFoldsCaseAccentsAndWidth() {
        #expect(String(String.UnicodeScalarView(SettingsIndex.normalized("Périphérique"))) == "peripherique")
        #expect(String(String.UnicodeScalarView(SettingsIndex.normalized("ＭＩＣ"))) == "mic")
    }
}
