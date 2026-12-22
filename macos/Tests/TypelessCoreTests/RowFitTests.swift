import Foundation
import Testing
@testable import TypelessCore

/// WO-63: the words a row title never breaks inside, and when a row's control goes under its title; the same on both
/// platforms.
@Suite struct RowFitTests {
    struct WordCase: Decodable {
        let text: String
        let words: [String]
        let widest: String
    }

    struct NeedCase: Decodable {
        let name: String
        let title: Double
        let word: Double
        let need: Double
    }

    struct StackCase: Decodable {
        let name: String
        let width: Double
        let lead: Double
        let trailing: Double
        let need: Double
        let stacks: Bool
    }

    struct LineStackCase: Decodable {
        let name: String
        let width: Double
        let lead: Double
        let trailing: Double
        let need: Double
        let lineNeed: Double
        let stacks: Bool
    }

    struct BreakCase: Decodable {
        let name: String
        let word: Double
        let line: Double
        let breaks: Bool
    }

    struct File: Decodable {
        let words: [WordCase]
        let need: [NeedCase]
        let stacks: [StackCase]
        let lineStacks: [LineStackCase]
        let breaks: [BreakCase]
    }

    /// testdata/row-fit-cases.json, shared with the Windows tests.
    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/row-fit-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    @Test func words() throws {
        let file = try Self.cases()
        #expect(!file.words.isEmpty)
        for item in file.words {
            #expect(RowFit.words(item.text) == item.words, "\(item.text)")
            #expect(RowFit.widestWord(item.text) == item.widest, "\(item.text)")
        }
    }

    @Test func needStacksAndBreaks() throws {
        let file = try Self.cases()
        for item in file.need {
            #expect(RowFit.titleNeed(title: item.title, word: item.word) == item.need, "\(item.name)")
        }
        for item in file.stacks {
            #expect(RowFit.stacks(width: item.width, lead: item.lead, trailing: item.trailing, need: item.need) == item.stacks,
                    "\(item.name)")
        }
        for item in file.lineStacks {
            #expect(RowFit.stacks(width: item.width, lead: item.lead, trailing: item.trailing, need: item.need,
                                  lineNeed: item.lineNeed) == item.stacks, "\(item.name)")
        }
        #expect(RowFit.lineMin == 240)
        for item in file.breaks {
            #expect(RowFit.breaksWord(word: item.word, lineWidth: item.line) == item.breaks, "\(item.name)")
        }
        #expect(!RowFit.stacks(width: .infinity, lead: 0, trailing: 400, need: 120))
    }
}
