import Foundation
import Testing
@testable import TypelessCore

/// WO-179: Words' one list, its search and its ✕, the same on both platforms (testdata/word-list-cases.json).
@Suite struct WordListTests {
    struct Word: Decodable {
        let term: String
        let heardAs: [String]
    }

    struct Row: Decodable, Equatable {
        let term: String
        var replaces: String?
        var learned: Bool?
        var missing: Bool?
    }

    struct ListCase: Decodable {
        let name: String
        let vocabulary: [String]
        let learned: [Word]
        let rows: [Row]
        let counts: [String: Int]
    }

    struct Search: Decodable {
        let name: String
        let filter: String
        let query: String
        let terms: [String]
    }

    struct SearchList: Decodable {
        let vocabulary: [String]
        let learned: [Word]
    }

    struct Lists: Decodable, Equatable {
        let vocabulary: [String]
        let learned: [String]
        let forgotten: [String]
    }

    struct RemovalCase: Decodable {
        let name: String
        let vocabulary: [String]
        let learned: [String]
        let forgotten: [String]
        let remove: String
        let after: Lists
        let elapsed: Double
        let runOut: Bool?
    }

    struct LearningCase: Decodable {
        let name: String
        let vocabulary: [String]
        let learned: [String]
        let forgotten: [String]
        let corrections: [[String]]
        let after: Lists
        let added: [String]
    }

    struct File: Decodable {
        let segmentsFrom: Int
        let lists: [ListCase]
        let searches: [Search]
        let searchList: SearchList
        let removals: [RemovalCase]
        let learning: [LearningCase]
    }

    static let start = Date(timeIntervalSinceReferenceDate: 800_000_000)

    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/word-list-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    /// The learned words, a day apart, oldest first.
    static func learned(_ words: [Word]) -> [LearnedTerm] {
        words.enumerated().map { index, word in
            LearnedTerm(term: word.term, heardAs: word.heardAs, date: start.addingTimeInterval(Double(index) * 86_400))
        }
    }

    static func lists(_ words: WordList.Words) -> Lists {
        Lists(vocabulary: words.vocabulary, learned: words.learned.map(\.term), forgotten: words.forgotten.sorted())
    }

    @Test func rowsAndCounts() throws {
        let file = try Self.cases()
        #expect(WordList.segmentsFrom == file.segmentsFrom)
        #expect(!file.lists.isEmpty)
        for item in file.lists {
            let rows = WordList.rows(vocabulary: item.vocabulary, learned: Self.learned(item.learned))
            let actual = rows.map { row in
                Row(term: row.term, replaces: row.replaces, learned: row.learned != nil ? true : nil, missing: row.isMissing ? true : nil)
            }
            #expect(actual == item.rows, "\(item.name)")
            #expect(Set(rows.map(\.id)).count == rows.count, "\(item.name)")
            for filter in WordList.Filter.allCases {
                #expect(rows.filter { filter.keeps($0) }.count == item.counts[filter.rawValue], "\(item.name): \(filter.rawValue)")
            }
            // The line under the list says the same number as All, and how many aren't in use.
            let count = WordList.count(rows)
            #expect(count.words == item.counts["all"], "\(item.name)")
            #expect(count.notInUse == item.counts["notInUse"], "\(item.name)")
        }
    }

    @Test func searches() throws {
        let file = try Self.cases()
        let rows = WordList.rows(vocabulary: file.searchList.vocabulary, learned: Self.learned(file.searchList.learned))
        for item in file.searches {
            let filter = try #require(WordList.Filter(rawValue: item.filter))
            let shown = WordList.shown(rows, filter: filter, query: item.query)
            #expect(shown.map(\.term).sorted() == item.terms.sorted(), "\(item.name)")
            // In the list's order.
            #expect(rows.filter { shown.contains($0) } == shown, "\(item.name)")
        }
    }

    @Test func learns() throws {
        for item in try Self.cases().learning {
            var words = WordList.Words(vocabulary: item.vocabulary,
                                       learned: item.learned.map { LearnedTerm(term: $0, heardAs: ["x"], date: Self.start) },
                                       forgotten: Set(item.forgotten))
            let corrections = item.corrections.map { Correction(heard: $0[0], corrected: $0[1]) }
            let added = WordList.learn(corrections, into: &words, at: Self.start)
            #expect(Self.lists(words) == item.after, "\(item.name)")
            #expect(added == item.added, "\(item.name)")
            // Every misheard form is kept, but not one of a word that stays forgotten.
            let heard = words.learned.flatMap(\.heardAs)
            for correction in corrections {
                let key = correction.corrected.trimmingCharacters(in: .whitespaces).lowercased()
                #expect(heard.contains(correction.heard) != words.forgotten.contains(key), "\(item.name)")
            }
        }
    }

    @Test func removeClearsBothPlacesAndUndoRestoresBoth() throws {
        for item in try Self.cases().removals {
            let before = WordList.Words(vocabulary: item.vocabulary,
                                        learned: item.learned.map { LearnedTerm(term: $0, heardAs: ["x"], date: Self.start) },
                                        forgotten: Set(item.forgotten))
            var words = before
            let found = WordList.rows(vocabulary: words.vocabulary, learned: words.learned).first { $0.id == item.remove }
            let row = try #require(found, "\(item.name)")
            let taken = WordList.remove(row, from: &words, at: Self.start)
            let removal = try #require(taken, "\(item.name)")
            #expect(Self.lists(words) == item.after, "\(item.name)")
            // Pressed again, there is nothing left to remove.
            var again = words
            let none = WordList.remove(row, from: &again, at: Self.start) == nil
            #expect(none, "\(item.name)")

            let restored = WordList.restore(removal, to: &words, at: Self.start.addingTimeInterval(item.elapsed))
            if item.runOut == true {
                #expect(!restored, "\(item.name)")
                #expect(Self.lists(words) == item.after, "\(item.name)")
                continue
            }
            #expect(restored, "\(item.name)")
            #expect(words == before, "\(item.name)")
            // A second Undo has nothing to bring back.
            let second = WordList.restore(removal, to: &words, at: Self.start)
            #expect(!second, "\(item.name)")
        }
    }
}
