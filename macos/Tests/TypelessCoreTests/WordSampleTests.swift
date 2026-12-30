import Foundation
import Testing
@testable import TypelessCore

/// Words' stage (WO-218); the same cases on Windows.
@Suite struct WordSampleTests {
    struct Word: Decodable {
        let term: String
        let heardAs: [String]
    }

    struct Sample: Decodable {
        let name: String
        let vocabulary: [String]
        let learned: [Word]
        let said: String?
        let got: String?
        let line: String?
    }

    struct Marked: Decodable {
        let text: String
        let words: [String]
        let got: String
    }

    struct File: Decodable {
        let samples: [Sample]
        let marked: [Marked]
    }

    static func file() throws -> File {
        let url = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().appending(path: "testdata/word-sample-cases.json")
        return try JSONDecoder().decode(File.self, from: Data(contentsOf: url))
    }

    static func written(_ runs: [WordSample.Run]) -> String {
        runs.map { $0.isWord ? "[\($0.text)]" : $0.text }.joined()
    }

    @Test func theStageShowsWhatTheListPutsRight() throws {
        for item in try Self.file().samples {
            let learned = item.learned.map { LearnedTerm(term: $0.term, heardAs: $0.heardAs, date: Date(timeIntervalSince1970: 0)) }
            let sample = WordSample.of(WordList.rows(vocabulary: item.vocabulary, learned: learned))
            if let said = item.said, let got = item.got {
                #expect(sample.said == said, "\(item.name)")
                #expect(Self.written(sample.got) == got, "\(item.name)")
                if let line = item.line { #expect(sample.line == line, "\(item.name)") }
            } else {
                #expect(sample == WordSample.example, "\(item.name)")
                #expect(sample.got.filter(\.isWord).map(\.text) == ["Claude", "GitHub"], "\(item.name)")
            }
        }
    }

    @Test func aTextIsCutIntoItsRuns() throws {
        for item in try Self.file().marked {
            #expect(Self.written(WordSample.marked(item.text, words: item.words)) == item.got, "\(item.text)")
        }
    }
}
