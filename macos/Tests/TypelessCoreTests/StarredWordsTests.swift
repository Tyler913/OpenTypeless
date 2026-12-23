import Foundation
import Testing
@testable import TypelessCore

/// WO-196: the words to always get right, the same on both platforms (testdata/starred-words-cases.json).
@Suite struct StarredWordsTests {
    struct KeptCase: Decodable {
        let name: String
        let stored: [String]
        let vocabulary: [String]
        let stars: [String]
    }

    struct RowsCase: Decodable {
        let name: String
        let vocabulary: [String]
        let learned: [String]
        let starred: [String]
        let rows: [String]
        let starredRows: Int
    }

    struct HintsCase: Decodable {
        let name: String
        let starred: [String]
        let vocabulary: [String]
        let terms: [String]
        let hints: [String]
    }

    struct ToggleCase: Decodable {
        let name: String
        let vocabulary: [String]
        let learned: [String]
        let starred: [String]
        let row: String
        let on: Bool
        let after: [String]?
    }

    struct PlaceCase: Decodable {
        let name: String
        let vocabulary: [String]
        let learned: [String]
        let starred: [String]
        let row: String
        let on: Bool
        let rows: [String]
        let star: String?
    }

    struct RemovalCase: Decodable {
        let name: String
        let vocabulary: [String]
        let learned: [String]
        let starred: [String]
        let remove: String
        let after: [String]
        let starredMeanwhile: [String]
        let elapsed: Double
        let restored: [String]
    }

    struct File: Decodable {
        let limit: Int
        let kept: [KeptCase]
        let rows: [RowsCase]
        let hints: [HintsCase]
        let toggles: [ToggleCase]
        let places: [PlaceCase]
        let removals: [RemovalCase]
    }

    static let start = Date(timeIntervalSinceReferenceDate: 800_000_000)

    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/starred-words-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    static func learned(_ terms: [String]) -> [LearnedTerm] {
        terms.enumerated().map { index, term in
            LearnedTerm(term: term, heardAs: ["x"], date: start.addingTimeInterval(Double(index) * 86_400))
        }
    }

    @Test func keepsTheOnesTheVocabularyHolds() throws {
        let file = try Self.cases()
        #expect(WordList.starLimit == file.limit)
        #expect(!file.kept.isEmpty)
        for item in file.kept {
            #expect(WordList.stars(item.stored, in: item.vocabulary) == item.stars, "\(item.name)")
        }
    }

    @Test func standFirstInTheList() throws {
        for item in try Self.cases().rows {
            let rows = WordList.rows(vocabulary: item.vocabulary, learned: Self.learned(item.learned), starred: item.starred)
            #expect(rows.map(\.id) == item.rows, "\(item.name)")
            let first = rows.prefix(while: { $0.isStarred }).count
            let all = rows.filter { $0.isStarred }.count
            #expect(first == item.starredRows, "\(item.name)")
            #expect(all == item.starredRows, "\(item.name)")
        }
    }

    @Test func comeFirstInTheHints() throws {
        for item in try Self.cases().hints {
            let hints = VocabularyHints.starredFirst(item.starred, vocabulary: item.vocabulary, terms: item.terms)
            #expect(hints == item.hints, "\(item.name)")
        }
        // The last of a long vocabulary is among the hundred a model takes.
        let words = (1...300).map { "Word\($0)" }
        #expect(!VocabularyHints.terms(words).contains("Word300"))
        let first = VocabularyHints.terms(VocabularyHints.starredFirst(["word300"], vocabulary: words, terms: words)).prefix(2)
        #expect(Array(first) == ["Word300", "Word1"])
    }

    @Test func aStarIsPutOnAndTakenOff() throws {
        for item in try Self.cases().toggles {
            let rows = WordList.rows(vocabulary: item.vocabulary, learned: Self.learned(item.learned), starred: item.starred)
            let row = try #require(rows.first(where: { $0.id == item.row }), "\(item.name)")
            #expect(WordList.starring(row, item.on, in: item.starred) == item.after, "\(item.name)")
        }
    }

    @Test func aWordMovesAndTheListStaysAsItIs() throws {
        let cases = try Self.cases().places
        #expect(cases.count >= 6)
        for item in cases {
            func rows(_ stars: [String]) -> [WordList.Row] {
                WordList.rows(vocabulary: item.vocabulary, learned: Self.learned(item.learned), starred: stars)
            }
            let before = rows(item.starred)
            let place = try #require(before.firstIndex(where: { $0.id == item.row }), "\(item.name)")
            #expect(WordList.canStar(before[place], hasRoom: item.starred.count < WordList.starLimit), "\(item.name)")
            let starring = WordList.starring(before[place], item.on, in: item.starred)
            let stars = try #require(starring, "\(item.name)")
            let after = rows(stars)
            #expect(after.map(\.id) == item.rows, "\(item.name)")
            let next = WordList.starAt(place, in: after, hasRoom: stars.count < WordList.starLimit)
            #expect(next?.id == item.star, "\(item.name)")
            // One word goes elsewhere, and the others keep their order.
            #expect(before.map(\.id).filter { $0 != item.row } == after.map(\.id).filter { $0 != item.row }, "\(item.name)")
        }
        #expect(WordList.starAt(3, in: [], hasRoom: true) == nil)
    }

    @Test func goesWithItsWordAndComesBackWithUndo() throws {
        for item in try Self.cases().removals {
            var words = WordList.Words(vocabulary: item.vocabulary, learned: Self.learned(item.learned), forgotten: [],
                                       starred: item.starred)
            let rows = WordList.rows(vocabulary: words.vocabulary, learned: words.learned, starred: words.starred)
            let row = try #require(rows.first(where: { $0.id == item.remove }), "\(item.name)")
            let removed = WordList.remove(row, from: &words, at: Self.start)
            let removal = try #require(removed, "\(item.name)")
            #expect(words.starred == item.after, "\(item.name)")
            words.starred += item.starredMeanwhile
            WordList.restore(removal, to: &words, at: Self.start.addingTimeInterval(item.elapsed))
            #expect(words.starred == item.restored, "\(item.name)")
        }
    }
}
