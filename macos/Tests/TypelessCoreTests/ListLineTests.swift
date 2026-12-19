import Foundation
import Testing
@testable import TypelessCore

/// WO-52: a dictation on one line for a list, and a caption that wraps only between its items, the same on both platforms.
@Suite struct ListLineTests {
    struct Line: Decodable {
        let text: String
        let line: String
    }

    struct Caption: Decodable {
        let text: String
        let caption: String
    }

    struct File: Decodable {
        let lines: [Line]
        let captions: [Caption]
    }

    /// testdata/list-line-cases.json, shared with the Windows tests.
    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/list-line-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    @Test func sharedLines() throws {
        let lines = try Self.cases().lines
        #expect(!lines.isEmpty)
        for item in lines {
            #expect(ListLine.of(item.text) == item.line, "“\(item.text)”")
        }
    }

    @Test func sharedCaptions() throws {
        let captions = try Self.cases().captions
        #expect(!captions.isEmpty)
        for item in captions {
            #expect(ListLine.wrappingBetweenItems(item.text) == item.caption, "“\(item.text)”")
        }
    }

    @Test func aBulletedListLosesItsBullets() {
        let line = ListLine.of("A few things for the release:\n- Update the changelog\n- Tag the build")
        #expect(!line.contains("- "))
        #expect(line == "A few things for the release: · Update the changelog · Tag the build")
    }
}
