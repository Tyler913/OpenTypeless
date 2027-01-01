import Foundation
import Testing
@testable import TypelessCore

/// WO-111: one name for a translation target. A listed language in the UI language's name wherever a sentence, a chord
/// or the panel says it; the panel's target as one unbreakable run with its arrow. The same on both platforms.
@Suite struct TranslationNameTests {
    struct NameCase: Decodable {
        let ui: String
        let target: String
        let name: String
    }

    struct TargetCase: Decodable {
        let name: String
        let id: String
        let ui: String
        let localized: String
        let display: String
    }

    struct RunCase: Decodable {
        let text: String
        let run: String
    }

    struct CaptionCase: Decodable {
        let keys: String
        let name: String
        let caption: String
    }

    struct PanelCase: Decodable {
        let ui: String
        let id: String
        let ends: [String]
        let room: Int
        let target: String
        let end: String
    }

    struct File: Decodable {
        let names: [NameCase]
        let targets: [TargetCase]
        let unbreakable: [RunCase]
        let captions: [CaptionCase]
        let panel: [PanelCase]
    }

    /// testdata/translation-name-cases.json, shared with the Windows tests.
    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/translation-name-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    @Test func names() throws {
        let file = try Self.cases()
        // Every listed language in every UI language.
        #expect(file.names.count == TranslationLanguage.allCases.count * AppLanguage.supported.count)
        for item in file.names {
            let ui = try #require(AppLanguage(rawValue: item.ui), "\(item.ui)")
            let language = try #require(TranslationLanguage(rawValue: item.target), "\(item.target)")
            #expect(language.localizedName(in: ui) == item.name, "\(item.ui) \(item.target)")
        }
    }

    @Test func targets() throws {
        for item in try Self.cases().targets {
            let ui = try #require(AppLanguage(rawValue: item.ui), "\(item.ui)")
            let target = try #require(TranslationTarget(item.id), "\(item.name)")
            #expect(target.localizedName(in: ui) == item.localized, "\(item.name)")
            #expect(target.displayName == item.display, "\(item.name)")
        }
    }

    @Test func unbreakableAndCaptions() throws {
        let file = try Self.cases()
        for item in file.unbreakable {
            #expect(TranslationTarget.unbreakable(item.text) == item.run, "\(item.text)")
        }
        for item in file.captions {
            #expect(TranslationTarget.chordCaption(keys: item.keys, into: item.name) == item.caption, "\(item.name)")
        }
    }

    /// Translate's row in the panel says what has room there (WO-204).
    @Test func thePanelsWordsFit() throws {
        for item in try Self.cases().panel {
            let ui = try #require(AppLanguage(rawValue: item.ui), "\(item.ui)")
            let target = try #require(TranslationTarget(item.id), "\(item.id)")
            let words = target.panelWords(ends: item.ends, in: ui) { name, end in
                (name + end).unicodeScalars.filter { $0 != "\u{2060}" }.count <= item.room
            }
            #expect(words.target == item.target, "\(item.ui) \(item.id)")
            #expect(words.end == item.end, "\(item.ui) \(item.id)")
        }
    }
}
