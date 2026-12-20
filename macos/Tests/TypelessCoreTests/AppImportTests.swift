import Foundation
import Testing
@testable import TypelessCore

/// WO-62: other dictation apps' exports read the same way on both platforms (testdata/app-import-cases.json).
@Suite struct AppImportTests {
    private struct SnippetCase: Decodable {
        let trigger: String
        let expansion: String
    }

    private struct Expected: Decodable {
        let entries: [String]
        let snippets: [SnippetCase]
        let unusable: Int
        let unreadable: Int
    }

    private struct ReadCase: Decodable {
        let source: String
        let file: String?
        let fileExtension: String?
        let input: String?
        let expected: Expected?

        private enum CodingKeys: String, CodingKey {
            case source, file, input, expected
            case fileExtension = "extension"
        }
    }

    private struct PlanCase: Decodable {
        let existing: [SnippetCase]
        let imported: [SnippetCase]
        let added: [String]
        let known: Int
        let conflicting: Int
        let tooLong: Int
    }

    private struct CaseFile: Decodable {
        let reads: [ReadCase]
        let snippetPlans: [PlanCase]
    }

    private static var testData: URL {
        URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("testdata")
    }

    private static func fixture() throws -> CaseFile {
        let data = try Data(contentsOf: testData.appendingPathComponent("app-import-cases.json"))
        return try JSONDecoder().decode(CaseFile.self, from: data)
    }

    private static func snippets(_ cases: [SnippetCase]) -> [Snippet] {
        cases.map { Snippet(trigger: $0.trigger, expansion: $0.expansion) }
    }

    @Test func readsMatchSharedCases() throws {
        for item in try Self.fixture().reads {
            let text: String
            let fileExtension: String
            if let file = item.file {
                // The file's bytes, decoded the way the import decodes a picked file.
                let url = Self.testData.appendingPathComponent("app-import").appendingPathComponent(file)
                text = try #require(VocabularyTransfer.decode(try Data(contentsOf: url)))
                fileExtension = url.pathExtension
            } else {
                text = item.input ?? ""
                fileExtension = item.fileExtension ?? ""
            }
            let source = try #require(AppImport.Source(rawValue: item.source))
            let read = AppImport.read(text, fileExtension: fileExtension, source: source)
            guard let expected = item.expected else {
                #expect(read == nil, "\(item.source) \(item.file ?? item.input ?? "")")
                continue
            }
            let file = try #require(read, "\(item.source) \(item.file ?? item.input ?? "")")
            #expect(file.entries == expected.entries)
            #expect(file.snippets.map(\.trigger) == expected.snippets.map(\.trigger))
            #expect(file.snippets.map(\.expansion) == expected.snippets.map(\.expansion))
            #expect(file.unusable == expected.unusable)
            #expect(file.unreadable == expected.unreadable)
        }
    }

    @Test func snippetPlansMatchSharedCases() throws {
        for item in try Self.fixture().snippetPlans {
            let plan = AppImport.plan(snippets: Self.snippets(item.imported), existing: Self.snippets(item.existing))
            #expect(plan.added.map(\.trigger) == item.added)
            #expect(plan.known == item.known)
            #expect(plan.conflicting == item.conflicting)
            #expect(plan.tooLong == item.tooLong)
        }
    }

    @Test func importedPairsPlanLikeTheVocabulary() throws {
        // A Wispr Flow dictionary into a vocabulary that already has one of its pairs, typed with another arrow.
        let read = try #require(AppImport.read("Whisper Flow,Wispr Flow\nTypeList,Typeless\n", fileExtension: "csv", source: .wisprFlow))
        let plan = VocabularyTransfer.plan(read.entries, existing: ["typelist -> typeless"])
        #expect(plan.added == ["Whisper Flow → Wispr Flow"])
        #expect(plan.known == 1)
    }
}
