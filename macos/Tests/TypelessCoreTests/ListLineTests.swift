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

    struct Break: Decodable {
        let text: String
        let pieces: [String]
    }

    struct Hint: Decodable {
        let text: String
        let hint: String
    }

    struct File: Decodable {
        let lines: [Line]
        let hints: [Hint]
        let captions: [Caption]
        let breaks: [Break]
    }

    /// testdata/list-line-cases.json, shared with the Windows tests.
    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/list-line-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    /// WO-197: a list's entry is made of the start of a long dictation; a short one is whole.
    @Test func anEntryTakesTheStart() {
        let short = "For the release:\n- Update the changelog"
        #expect(ListLine.start(of: short) == ListLine.of(short))
        let whole = String(repeating: "a", count: ListLine.startLength)
        #expect(ListLine.start(of: whole) == whole)
        #expect(ListLine.start(of: whole + "b") == whole)
        // Counted in code points, and never cut inside one.
        let faces = String(repeating: "\u{1F600}", count: ListLine.startLength)
        #expect(ListLine.start(of: faces) == faces)
        #expect(ListLine.start(of: faces + "b") == faces)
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

    /// WO-67: a caption breaks only at its ordinary spaces, between a label and its amount or after a "·".
    @Test func sharedBreaks() throws {
        let breaks = try Self.cases().breaks
        #expect(!breaks.isEmpty)
        for item in breaks {
            let caption = ListLine.wrappingBetweenItems(item.text)
            let pieces = caption.components(separatedBy: " ").map { piece in
                piece.replacingOccurrences(of: "\u{2060}", with: "")
                    .replacingOccurrences(of: "\u{00A0}", with: " ")
                    .replacingOccurrences(of: "\u{202F}", with: " ")
            }
            #expect(pieces == item.pieces, "“\(item.text)”")
        }
    }

    /// WO-182: the panel's hint breaks only after its "·".
    @Test func sharedHints() throws {
        let hints = try Self.cases().hints
        #expect(!hints.isEmpty)
        for item in hints {
            #expect(ListLine.onTwoLines(item.text) == item.hint, "“\(item.text)”")
        }
    }

    @Test func aBulletedListLosesItsBullets() {
        let line = ListLine.of("A few things for the release:\n- Update the changelog\n- Tag the build")
        #expect(!line.contains("- "))
        #expect(line == "A few things for the release: Update the changelog · Tag the build")
    }
}
