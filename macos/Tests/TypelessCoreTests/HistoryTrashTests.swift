import Foundation
import Testing
@testable import TypelessCore

/// History's delete with Undo (WO-69): the dictation's folder waits in the trash, Undo brings back its record and its
/// recording, and an Undo that expires (or a quit, or the next launch) deletes the files. The same cases on Windows.
@Suite struct HistoryTrashTests {
    private func temporaryFolder() throws -> URL {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent("historytrash-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        return url
    }

    /// A dictation's folder as History writes it: its record and its recording.
    private func dictation(in sessions: URL, _ id: String) throws -> URL {
        let folder = sessions.appendingPathComponent(id, isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try Data("{\"id\":\"\(id)\"}".utf8).write(to: folder.appendingPathComponent("session.json"))
        try Data([1, 2, 3, 4]).write(to: folder.appendingPathComponent("audio.wav"))
        return folder
    }

    private func exists(_ url: URL) -> Bool { FileManager.default.fileExists(atPath: url.path) }

    @Test func deleteThenUndoRestoresTheRecordAndItsAudio() throws {
        let root = try temporaryFolder()
        defer { try? FileManager.default.removeItem(at: root) }
        let sessions = root.appendingPathComponent("Sessions", isDirectory: true)
        let folder = try dictation(in: sessions, "20261220-101500-AB12")
        let trash = HistoryTrash(folder: root.appendingPathComponent("Trash", isDirectory: true))
        #expect(trash.put(folder))
        #expect(!exists(folder))
        #expect(trash.contains("20261220-101500-AB12"))
        #expect(exists(trash.location(of: "20261220-101500-AB12").appendingPathComponent("audio.wav")))

        #expect(trash.restore("20261220-101500-AB12", to: folder))
        #expect(try Data(contentsOf: folder.appendingPathComponent("audio.wav")) == Data([1, 2, 3, 4]))
        #expect(try String(contentsOf: folder.appendingPathComponent("session.json"), encoding: .utf8) == "{\"id\":\"20261220-101500-AB12\"}")
        #expect(!trash.contains("20261220-101500-AB12"))
        // Nothing left to bring back a second time.
        #expect(!trash.restore("20261220-101500-AB12", to: folder))
    }

    @Test func anExpiredDeleteRemovesTheFiles() throws {
        let root = try temporaryFolder()
        defer { try? FileManager.default.removeItem(at: root) }
        let sessions = root.appendingPathComponent("Sessions", isDirectory: true)
        let folder = try dictation(in: sessions, "a")
        let trash = HistoryTrash(folder: root.appendingPathComponent("Trash", isDirectory: true))
        #expect(trash.put(folder))
        trash.purge("a")
        #expect(!trash.contains("a"))
        #expect(!exists(folder))
        #expect(!trash.restore("a", to: folder))
        #expect(!exists(folder))
    }

    @Test func quitOrLaunchEmptiesTheTrashAndLeavesHistoryAlone() throws {
        let root = try temporaryFolder()
        defer { try? FileManager.default.removeItem(at: root) }
        let sessions = root.appendingPathComponent("Sessions", isDirectory: true)
        let trash = HistoryTrash(folder: root.appendingPathComponent("Trash", isDirectory: true))
        let first = try dictation(in: sessions, "a")
        let second = try dictation(in: sessions, "b")
        #expect(trash.put(first))
        #expect(trash.put(second))
        let kept = try dictation(in: sessions, "c")
        trash.empty()
        #expect(try FileManager.default.contentsOfDirectory(atPath: trash.folder.path).isEmpty)
        #expect(exists(kept.appendingPathComponent("audio.wav")))
        // A trash that was never made is nothing to empty.
        HistoryTrash(folder: root.appendingPathComponent("None", isDirectory: true)).empty()
    }

    @Test func nothingToMoveIsRefusedAndALaterDeleteOfTheSameNameReplacesTheEarlier() throws {
        let root = try temporaryFolder()
        defer { try? FileManager.default.removeItem(at: root) }
        let sessions = root.appendingPathComponent("Sessions", isDirectory: true)
        let trash = HistoryTrash(folder: root.appendingPathComponent("Trash", isDirectory: true))
        #expect(!trash.put(sessions.appendingPathComponent("missing", isDirectory: true)))
        let folder = try dictation(in: sessions, "a")
        #expect(trash.put(folder))
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try Data("second".utf8).write(to: folder.appendingPathComponent("session.json"))
        #expect(trash.put(folder))
        #expect(try String(contentsOf: trash.location(of: "a").appendingPathComponent("session.json"), encoding: .utf8) == "second")
        #expect(!exists(trash.location(of: "a").appendingPathComponent("audio.wav")))
    }

    @Test func undoIntoAFolderMadeAgainKeepsWhatItHasAndAddsWhatItLacks() throws {
        let root = try temporaryFolder()
        defer { try? FileManager.default.removeItem(at: root) }
        let sessions = root.appendingPathComponent("Sessions", isDirectory: true)
        let folder = try dictation(in: sessions, "a")
        let trash = HistoryTrash(folder: root.appendingPathComponent("Trash", isDirectory: true))
        #expect(trash.put(folder))
        // A late save of the record made the folder again.
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try Data("newer".utf8).write(to: folder.appendingPathComponent("session.json"))
        #expect(trash.restore("a", to: folder))
        #expect(try String(contentsOf: folder.appendingPathComponent("session.json"), encoding: .utf8) == "newer")
        #expect(try Data(contentsOf: folder.appendingPathComponent("audio.wav")) == Data([1, 2, 3, 4]))
        #expect(!trash.contains("a"))
    }
}
