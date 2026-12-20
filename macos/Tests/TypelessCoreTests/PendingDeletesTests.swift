import Foundation
import Testing
@testable import TypelessCore

/// WO-79: History's deletes wait in a stack, each with its own deadline, so a second delete (or a held Delete key)
/// never makes an earlier one final. The same cases on Windows.
@Suite struct PendingDeletesTests {
    struct Step: Decodable {
        let delete: String?
        let at: Double?
        /// Present (`hasUndo`) for an Undo step; its value is the ID expected back, nil for none.
        let undo: String?
        let hasUndo: Bool
        let expire: Double?
        let purged: [String]?
        let quit: [String]?
        let pending: [String]?

        enum CodingKeys: String, CodingKey { case delete, at, undo, expire, purged, quit, pending }

        init(from decoder: Decoder) throws {
            let container = try decoder.container(keyedBy: CodingKeys.self)
            delete = try container.decodeIfPresent(String.self, forKey: .delete)
            at = try container.decodeIfPresent(Double.self, forKey: .at)
            hasUndo = container.contains(.undo)
            undo = try container.decodeIfPresent(String.self, forKey: .undo)
            expire = try container.decodeIfPresent(Double.self, forKey: .expire)
            purged = try container.decodeIfPresent([String].self, forKey: .purged)
            quit = try container.decodeIfPresent([String].self, forKey: .quit)
            pending = try container.decodeIfPresent([String].self, forKey: .pending)
        }
    }

    struct Case: Decodable {
        let name: String
        let steps: [Step]
    }

    struct File: Decodable {
        let lifetime: Double
        let cases: [Case]
    }

    /// testdata/pending-delete-cases.json, shared with the Windows tests.
    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/pending-delete-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    private static let start = Date(timeIntervalSinceReferenceDate: 800_000_000)

    @Test func sharedCases() throws {
        let file = try Self.cases()
        #expect(!file.cases.isEmpty)
        for item in file.cases {
            var stack = PendingDeletes<String>(lifetime: file.lifetime)
            for (number, step) in item.steps.enumerated() {
                let place = "\(item.name), step \(number + 1)"
                if let id = step.delete {
                    stack.push("record " + id, id: id, at: Self.start.addingTimeInterval(step.at ?? 0))
                } else if step.hasUndo {
                    let entry = stack.popNewest()
                    #expect(entry?.id == step.undo, "\(place): undid \(entry?.id ?? "nothing")")
                    if let entry { #expect(entry.item == "record " + entry.id, "\(place)") }
                } else if let at = step.expire {
                    let purged = stack.expire(at: Self.start.addingTimeInterval(at)).map(\.id)
                    #expect(purged == (step.purged ?? []), "\(place): purged \(purged)")
                } else if let quit = step.quit {
                    let all = stack.removeAll().map(\.id)
                    #expect(all == quit, "\(place): quit \(all)")
                } else {
                    Issue.record("\(place): unknown step")
                }
                if let pending = step.pending {
                    let ids = stack.entries.map(\.id)
                    #expect(ids == pending, "\(place): pending \(ids)")
                    #expect(stack.count == ids.count, "\(place)")
                    #expect(stack.newest?.id == ids.last, "\(place)")
                }
            }
        }
    }

    @Test func nextDeadlineIsTheEarliest() {
        var stack = PendingDeletes<String>(lifetime: 8)
        #expect(stack.nextDeadline == nil)
        stack.push("a", id: "a", at: Self.start)
        stack.push("b", id: "b", at: Self.start.addingTimeInterval(3))
        #expect(stack.nextDeadline == Self.start.addingTimeInterval(8))
        _ = stack.expire(at: Self.start.addingTimeInterval(8))
        #expect(stack.nextDeadline == Self.start.addingTimeInterval(11))
    }

    private func temporaryFolder() throws -> URL {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent("pendingdeletes-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        return url
    }

    private func dictation(in sessions: URL, _ id: String, audio: [UInt8]) throws -> URL {
        let folder = sessions.appendingPathComponent(id, isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try Data("{\"id\":\"\(id)\"}".utf8).write(to: folder.appendingPathComponent("session.json"))
        try Data(audio).write(to: folder.appendingPathComponent("audio.wav"))
        return folder
    }

    /// History's delete and Undo as the store does them: into the trash and onto the stack, back newest first.
    @Test func twoDeletesTwoUndosBothComeBackWithTheirAudio() throws {
        let root = try temporaryFolder()
        defer { try? FileManager.default.removeItem(at: root) }
        let sessions = root.appendingPathComponent("Sessions", isDirectory: true)
        let trash = HistoryTrash(folder: root.appendingPathComponent("Trash", isDirectory: true))
        var stack = PendingDeletes<URL>(lifetime: 8)
        let a = try dictation(in: sessions, "a", audio: [1, 2, 3])
        let b = try dictation(in: sessions, "b", audio: [4, 5, 6])
        #expect(trash.put(a))
        stack.push(a, id: "a", at: Self.start)
        #expect(trash.put(b))
        stack.push(b, id: "b", at: Self.start.addingTimeInterval(0.3))
        let early = stack.expire(at: Self.start.addingTimeInterval(0.3))
        #expect(early.isEmpty)

        let newest = stack.popNewest()
        let first = try #require(newest)
        #expect(first.id == "b")
        #expect(trash.restore(first.id, to: first.item))
        let older = stack.popNewest()
        let second = try #require(older)
        #expect(second.id == "a")
        #expect(trash.restore(second.id, to: second.item))

        #expect(try Data(contentsOf: a.appendingPathComponent("audio.wav")) == Data([1, 2, 3]))
        #expect(try Data(contentsOf: b.appendingPathComponent("audio.wav")) == Data([4, 5, 6]))
        #expect(try String(contentsOf: a.appendingPathComponent("session.json"), encoding: .utf8) == "{\"id\":\"a\"}")
        #expect(try String(contentsOf: b.appendingPathComponent("session.json"), encoding: .utf8) == "{\"id\":\"b\"}")
    }

    @Test func theFirstsExpiryDoesntPurgeTheSecond() throws {
        let root = try temporaryFolder()
        defer { try? FileManager.default.removeItem(at: root) }
        let sessions = root.appendingPathComponent("Sessions", isDirectory: true)
        let trash = HistoryTrash(folder: root.appendingPathComponent("Trash", isDirectory: true))
        var stack = PendingDeletes<URL>(lifetime: 8)
        let a = try dictation(in: sessions, "a", audio: [1, 2, 3])
        let b = try dictation(in: sessions, "b", audio: [4, 5, 6])
        #expect(trash.put(a))
        stack.push(a, id: "a", at: Self.start)
        #expect(trash.put(b))
        stack.push(b, id: "b", at: Self.start.addingTimeInterval(2))

        for entry in stack.expire(at: Self.start.addingTimeInterval(8)) { trash.purge(entry.id) }
        #expect(!trash.contains("a"))
        #expect(trash.contains("b"))

        let popped = stack.popNewest()
        let undone = try #require(popped)
        #expect(undone.id == "b")
        #expect(trash.restore(undone.id, to: undone.item))
        #expect(try Data(contentsOf: b.appendingPathComponent("audio.wav")) == Data([4, 5, 6]))
        #expect(!FileManager.default.fileExists(atPath: a.path))

        // Both expire: both purged.
        let c = try dictation(in: sessions, "c", audio: [7])
        let d = try dictation(in: sessions, "d", audio: [8])
        #expect(trash.put(c))
        stack.push(c, id: "c", at: Self.start.addingTimeInterval(20))
        #expect(trash.put(d))
        stack.push(d, id: "d", at: Self.start.addingTimeInterval(21))
        for entry in stack.expire(at: Self.start.addingTimeInterval(40)) { trash.purge(entry.id) }
        #expect(!trash.contains("c"))
        #expect(!trash.contains("d"))
        #expect(stack.isEmpty)
    }
    /// WO-78: one page's stack across its lists (Vocabulary & Style's three feet). A foot's Undo takes the newest of its
    /// own list; ⌘Z (no filter) the newest of the page; each keeps its deadline.
    @Test func aNewestPerListAndOneForThePage() {
        var stack = PendingDeletes<String>(lifetime: UndoableRemovals.lifetime)
        stack.push("vocabulary", id: "a", at: Self.start)
        stack.push("snippets", id: "b", at: Self.start.addingTimeInterval(1))
        stack.push("vocabulary", id: "c", at: Self.start.addingTimeInterval(2))
        let fromVocabulary = stack.popNewest { $0 == "vocabulary" }
        #expect(fromVocabulary?.id == "c")
        #expect(stack.entries.map(\.id) == ["a", "b"])
        let fromLearned = stack.popNewest { $0 == "learned" }
        #expect(fromLearned == nil)
        let fromPage = stack.popNewest()
        #expect(fromPage?.id == "b")
        #expect(stack.nextDeadline == Self.start.addingTimeInterval(UndoableRemovals.lifetime))
        let last = stack.popNewest { $0 == "vocabulary" }
        #expect(last?.id == "a")
        #expect(stack.isEmpty)
    }

    /// WO-78: every page's Undo lasts the same: the foot, History (its stack's lifetime) and Providers.
    @Test func oneUndoLifetime() {
        #expect(UndoableRemovals.lifetime == 10)
        #expect(PendingRemovals.undoWindow == UndoableRemovals.lifetime)
    }
}
