import Foundation
import Testing
@testable import TypelessCore

/// History's long dictations (WO-85): a comparison's segments as changed, context and collapsed blocks.
@Suite struct DiffBlocksTests {
    private struct BlockCase: Decodable {
        let kind: String
        let segments: [[String]]?
        let firstChange: Int?
        let changes: Int?
        let text: String?
        let count: Int?
        let unit: String?
        let texts: [String]?
    }

    private struct Case: Decodable {
        let name: String
        let segments: [[String]]
        let repetition: [Int]?
        let long: Bool
        let blocks: [BlockCase]?
        let kinds: [String]?
        let changes: Int
        let changedParagraphs: Int
        let paragraphs: Int

        private enum CodingKeys: String, CodingKey {
            case name, segments, long, blocks, kinds, changes, changedParagraphs, paragraphs
            case repetition = "repeat"
        }
    }

    private struct CaseFile: Decodable {
        let cases: [Case]
    }

    /// testdata/diff-blocks-cases.json, shared with the Windows tests so both apps show the same blocks.
    private static func cases() throws -> [Case] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/diff-blocks-cases.json"))
        return try JSONDecoder().decode(CaseFile.self, from: data).cases
    }

    private static func kind(_ name: String) -> CleanupDiff.Kind {
        switch name {
        case "removed": return .removed
        case "added": return .added
        default: return .same
        }
    }

    private static func name(_ kind: CleanupDiff.Kind) -> String {
        switch kind {
        case .same: return "same"
        case .removed: return "removed"
        case .added: return "added"
        }
    }

    private static func name(_ kind: CleanupDiff.BlockKind) -> String {
        switch kind {
        case .changed: return "changed"
        case .context: return "context"
        case .collapsed: return "collapsed"
        }
    }

    /// A case's segments, the one "repeat" names repeated.
    private static func segments(_ c: Case) -> [CleanupDiff.Segment] {
        var segments = c.segments.map { CleanupDiff.Segment(kind($0[0]), $0[1]) }
        if let repetition = c.repetition {
            let index = repetition[0]
            segments[index] = CleanupDiff.Segment(segments[index].kind,
                                                  String(repeating: segments[index].text, count: repetition[1]))
        }
        return segments
    }

    /// A block as one line, for comparing and for a readable failure (as the Windows tests write it).
    private static func describe(_ block: CleanupDiff.Block) -> String {
        switch block.kind {
        case .changed:
            let parts = block.segments.map { "\(name($0.kind)):\($0.text)" }.joined(separator: " | ")
            return "changed@\(block.firstChange)×\(block.changes)[\(parts)]"
        case .context:
            return "context[\(block.segments.map(\.text).joined())]"
        case .collapsed:
            return "collapsed \(block.count) \(block.sentences ? "sentences" : "paragraphs")[\(block.texts.joined(separator: " | "))]"
        }
    }

    private static func describe(_ block: BlockCase) -> String {
        switch block.kind {
        case "changed":
            let parts = (block.segments ?? []).map { "\($0[0]):\($0[1])" }.joined(separator: " | ")
            return "changed@\(block.firstChange ?? -1)×\(block.changes ?? -1)[\(parts)]"
        case "context":
            return "context[\(block.text ?? "")]"
        default:
            return "collapsed \(block.count ?? -1) \(block.unit ?? "")[\((block.texts ?? []).joined(separator: " | "))]"
        }
    }

    /// A string as its scalars, so strings compare as Windows compares them, not by canonical equivalence.
    private static func scalars(_ text: String) -> [UInt32] {
        text.unicodeScalars.map(\.value)
    }

    @Test func sharedCases() throws {
        let cases = try Self.cases()
        #expect(cases.count >= 12)
        for c in cases {
            let segments = Self.segments(c)
            let result = CleanupDiff.blocks(segments)
            #expect(result.isLong == c.long, "\(c.name): long \(result.isLong)")
            #expect(result.changes == c.changes, "\(c.name): \(result.changes) changes")
            #expect(result.changedParagraphs == c.changedParagraphs, "\(c.name): \(result.changedParagraphs) changed paragraphs")
            #expect(result.paragraphs == c.paragraphs, "\(c.name): \(result.paragraphs) paragraphs")
            if let blocks = c.blocks {
                let wanted = blocks.map { Self.scalars(Self.describe($0)) }
                let actual = result.items.map { Self.scalars(Self.describe($0)) }
                #expect(wanted == actual,
                        "\(c.name): got \(result.items.map(Self.describe).joined(separator: "\n"))")
            } else {
                #expect(result.items.map { Self.name($0.kind) } == (c.kinds ?? []), "\(c.name)")
            }
            // No change is lost: the changed blocks hold every removed and added segment, in order, and number their
            // changes in turn.
            var next = 0
            for block in result.items where block.kind == .changed {
                #expect(block.firstChange == next, "\(c.name): a block's first change is \(block.firstChange), not \(next)")
                next += block.changes
            }
            #expect(next == result.changes, "\(c.name)")
            let wanted = segments.filter { $0.kind != .same }.map { Self.scalars("\(Self.name($0.kind)):\($0.text)") }
            let shown = result.items.filter { $0.kind == .changed }.flatMap(\.segments).filter { $0.kind != .same }
                .map { Self.scalars("\(Self.name($0.kind)):\($0.text)") }
            #expect(wanted == shown, "\(c.name): a change isn't in the changed blocks")
        }
    }

    @Test func firstSentences() {
        #expect(CleanupDiff.firstSentence("One. Two.") == "One.")
        #expect(CleanupDiff.firstSentence("One.  ") == "One.  ")
        #expect(CleanupDiff.firstSentence("No end at all") == "No end at all")
        #expect(CleanupDiff.firstSentence("第一句。第二句。") == "第一句。")
        #expect(CleanupDiff.firstSentence("Is it? Yes.") == "Is it?")
        #expect(CleanupDiff.firstSentence("Pi is 3.14 today. More.") == "Pi is 3.14 today.")
    }

    @Test func changesAreCountedAsRuns() {
        #expect(CleanupDiff.changeCount([CleanupDiff.Segment(.same, "a")]) == 0)
        #expect(CleanupDiff.changeCount([CleanupDiff.Segment(.removed, "a"), CleanupDiff.Segment(.added, "b")]) == 1)
        #expect(CleanupDiff.changeCount([CleanupDiff.Segment(.removed, "a"), CleanupDiff.Segment(.same, " "),
                                         CleanupDiff.Segment(.added, "b")]) == 2)
    }

    /// 3,000 words in 60 paragraphs with a filler in every fifth, compared and cut into blocks well inside the diff's own
    /// budget (as Windows).
    @Test func longDictationsAreCutQuickly() throws {
        var raw: [String] = []
        var cleaned: [String] = []
        for p in 0..<60 {
            let words = (0..<50).map { "w\(p)x\($0)" }.joined(separator: " ")
            cleaned.append("Paragraph \(p). \(words).")
            raw.append(p % 5 == 0 ? "Um, paragraph \(p). \(words)." : "Paragraph \(p). \(words).")
        }
        let segments = try #require(CleanupDiff.diff(raw: raw.joined(separator: "\n\n"), cleaned: cleaned.joined(separator: "\n\n")))
        let start = Date()
        let result = CleanupDiff.blocks(segments)
        let elapsed = Date().timeIntervalSince(start)
        #expect(result.isLong)
        #expect(result.paragraphs == 60)
        #expect(result.changedParagraphs == 12)
        #expect(result.changes == 12)
        // Every changed paragraph, its context and its collapse line: 36 blocks, not 60 paragraphs again.
        #expect(result.items.count == 36)
        #expect(elapsed < 0.5, "\(elapsed) s")
    }

    /// A comparison that changed in many places shows its first changed blocks and grows only on request, and a change
    /// is found by its number (Previous / Next). As Windows.
    @Test func shownBlocksAreBoundedAndChangesAreFound() throws {
        var raw: [String] = []
        var cleaned: [String] = []
        for p in 0..<60 {
            let words = (0..<50).map { "w\(p)x\($0)" }.joined(separator: " ")
            cleaned.append("Paragraph \(p). \(words).")
            raw.append(p % 5 == 0 ? "Um, paragraph \(p). \(words)." : "Paragraph \(p). \(words).")
        }
        let segments = try #require(CleanupDiff.diff(raw: raw.joined(separator: "\n\n"), cleaned: cleaned.joined(separator: "\n\n")))
        let items = CleanupDiff.blocks(segments).items
        #expect(CleanupDiff.shownCount(items, changedBlocks: 0) == 0)
        #expect(CleanupDiff.shownCount(items, changedBlocks: 1) == 3)
        #expect(CleanupDiff.shownCount(items, changedBlocks: 12) == 36)
        #expect(CleanupDiff.shownCount(items, changedBlocks: CleanupDiff.changedBlocksShown) == 36)
        #expect(CleanupDiff.blockIndex(items, change: 0) == 0)
        #expect(CleanupDiff.blockIndex(items, change: 5) == 15)
        #expect(CleanupDiff.blockIndex(items, change: 12) == nil)
        #expect(CleanupDiff.changedBlocks(items, through: 15) == 6)
        #expect(CleanupDiff.changedBlocks(items, through: 14) == 5)
        #expect(CleanupDiff.changedBlocks(items, through: 99) == 12)
        #expect(CleanupDiff.changedBlocks([], through: 3) == 0)
    }
}
