import Foundation
import Testing
@testable import TypelessCore

/// 4.0: the questions on Ask's page, the same on both platforms (testdata/asked-lately-cases.json).
@Suite struct AskedLatelyTests {
    struct Record: Decodable {
        let id: String
        let status: String
        let kind: String
        let question: String
        let answer: String?
    }

    struct Case: Decodable {
        let name: String
        let kept: Bool
        let records: [Record]
        let expected: [[String]]
    }

    struct File: Decodable { let cases: [Case] }

    private static func status(_ name: String) -> HistoryPruning.Kind {
        switch name {
        case "finished": return .finished
        case "failed": return .failed
        case "cancelled": return .cancelled
        default: return .inProgress
        }
    }

    @Test func questionsFollowSharedCases() throws {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/asked-lately-cases.json"))
        let cases = try JSONDecoder().decode(File.self, from: data).cases
        #expect(!cases.isEmpty)
        for item in cases {
            let records = try item.records.map { record in
                AskedLately.Candidate(id: record.id, status: Self.status(record.status), kind: try #require(HistoryKind(rawValue: record.kind)),
                                      question: record.question, answer: record.answer, date: Date(timeIntervalSince1970: 0))
            }
            let shown = AskedLately.questions(records, isKept: item.kept).map { [$0.id, $0.question, $0.answer] }
            #expect(shown == item.expected, "\(item.name)")
        }
    }

    @Test func threeExamplesInEveryLanguage() {
        for language in AppLanguage.supported {
            inLanguage(language) {
                #expect(Set(AskedLately.examples).count == 3, "\(language)")
            }
        }
    }
}
