import Foundation
import Testing
@testable import TypelessCore

/// WO-68: Undo for a removal puts the item back at its old index, for 8 s; the same on both platforms.
@Suite struct UndoableRemovalTests {
    struct Case: Decodable {
        let name: String
        let list: [String]
        let remove: Int
        let removed: String?
        let after: [String]?
        let elapsed: Double?
        let restored: [String]?
        let index: Int?
    }

    struct File: Decodable {
        let lifetime: Double
        let cases: [Case]
    }

    /// testdata/undoable-removal-cases.json, shared with the Windows tests.
    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/undoable-removal-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    @Test func removeAndUndo() throws {
        let file = try Self.cases()
        #expect(!file.cases.isEmpty)
        #expect(UndoableRemovals.lifetime == file.lifetime)
        let start = Date(timeIntervalSinceReferenceDate: 800_000_000)
        for item in file.cases {
            var list = item.list
            let removal = UndoableRemoval<String>.remove(at: item.remove, from: &list, at: start)
            #expect(removal?.item == item.removed, "\(item.name)")
            guard let removal else {
                #expect(list == item.list, "\(item.name): unchanged")
                continue
            }
            #expect(removal.index == item.remove, "\(item.name)")
            var current = item.after ?? list
            let before = current
            let index = removal.restore(into: &current, at: start.addingTimeInterval(item.elapsed ?? 0))
            if let restored = item.restored {
                #expect(current == restored, "\(item.name): \(current)")
                #expect(index == item.index, "\(item.name)")
            } else {
                #expect(index == nil, "\(item.name)")
                #expect(current == before, "\(item.name): unchanged")
            }
        }
    }

    @Test func removeWhere() {
        var list = ["Figma", "Neovim", "Slack"]
        let removal = UndoableRemoval<String>.remove(from: &list) { $0.lowercased() == "neovim" }
        #expect(list == ["Figma", "Slack"])
        #expect(removal?.index == 1)
        let none = UndoableRemoval<String>.remove(from: &list) { $0 == "Zig" }
        #expect(none == nil)
        // The same item, by another test of sameness: a term differing in case is the term.
        var back = ["Figma", "NEOVIM", "Slack"]
        let again = removal?.restore(into: &back) { $0.lowercased() == $1.lowercased() }
        #expect(again == nil)
        #expect(back == ["Figma", "NEOVIM", "Slack"])
    }
}
