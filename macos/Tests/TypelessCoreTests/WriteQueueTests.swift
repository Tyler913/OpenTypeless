import Foundation
import Testing
@testable import TypelessCore

/// History and the usage ledger are written off the main thread by one queue: the newest bytes win, a deleted folder
/// gets no write after it, everything is written at quit, and one failing write doesn't stop the others. The Windows
/// suite has the same cases.
@Suite struct WriteQueueTests {
    /// What the queue wrote, in order.
    private final class Recorder: @unchecked Sendable {
        private let lock = NSLock()
        private var writes: [(name: String, text: String)] = []
        private var failedNames: [String] = []

        func wrote(_ url: URL, _ data: Data) {
            lock.withLock { writes.append((url.lastPathComponent, String(decoding: data, as: UTF8.self))) }
        }

        func noteFailure(_ url: URL) { lock.withLock { failedNames.append(url.lastPathComponent) } }

        func texts(of name: String) -> [String] { lock.withLock { writes.filter { $0.name == name }.map { $0.text } } }
        var names: [String] { lock.withLock { writes.map { $0.name } } }
        var failures: [String] { lock.withLock { failedNames } }
    }

    private struct Refused: Error {}

    /// A queue whose write of a file named "gate" waits until `gate` is signalled, so writes asked for meanwhile wait too.
    private func gatedQueue(_ recorder: Recorder, _ gate: DispatchSemaphore) -> WriteQueue {
        WriteQueue(write: { url, data in
            if url.lastPathComponent == "gate" { gate.wait() }
            if url.lastPathComponent.hasPrefix("bad") { throw Refused() }
            recorder.wrote(url, data)
        }, retryDelays: [], onFailure: { url, _ in recorder.noteFailure(url) })
    }

    private func temporaryFolder() throws -> URL {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent("writequeue-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        return url
    }

    @Test func theNewestBytesForAFileWin() {
        let recorder = Recorder()
        let gate = DispatchSemaphore(value: 0)
        let queue = gatedQueue(recorder, gate)
        let folder = URL(fileURLWithPath: "/tmp/writequeue-\(UUID().uuidString)")
        queue.enqueue(Data("g".utf8), to: folder.appendingPathComponent("gate"))
        for text in ["first", "second", "third"] {
            queue.enqueue(Data(text.utf8), to: folder.appendingPathComponent("session.json"))
        }
        gate.signal()
        #expect(queue.flush())
        #expect(recorder.texts(of: "session.json") == ["third"])
    }

    @Test func cancelDropsWhatWaitsUnderAFolder() {
        let recorder = Recorder()
        let gate = DispatchSemaphore(value: 0)
        let queue = gatedQueue(recorder, gate)
        let sessions = URL(fileURLWithPath: "/tmp/writequeue-\(UUID().uuidString)")
        let deleted = sessions.appendingPathComponent("20261211-101500-AB12", isDirectory: true)
        let kept = sessions.appendingPathComponent("20261211-101500-AB123", isDirectory: true)
        queue.enqueue(Data("g".utf8), to: sessions.appendingPathComponent("gate"))
        queue.enqueue(Data("deleted".utf8), to: deleted.appendingPathComponent("session.json"))
        queue.enqueue(Data("kept".utf8), to: kept.appendingPathComponent("record.json"))
        queue.cancel(under: deleted)
        gate.signal()
        #expect(queue.flush())
        #expect(recorder.texts(of: "session.json").isEmpty)
        // A folder whose name only starts the same isn't under it.
        #expect(recorder.texts(of: "record.json") == ["kept"])
    }

    @Test func flushWritesEverythingToDisk() throws {
        let folder = try temporaryFolder()
        defer { try? FileManager.default.removeItem(at: folder) }
        let queue = WriteQueue()
        let names = ["usage.json", "a.json", "b.json"]
        for name in names { queue.enqueue(Data(name.utf8), to: folder.appendingPathComponent(name)) }
        #expect(queue.flush())
        #expect(queue.pendingCount == 0)
        for name in names {
            #expect(try String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8) == name)
        }
        // Written atomically: nothing but the files is left in the folder.
        #expect(try Set(FileManager.default.contentsOfDirectory(atPath: folder.path)) == Set(names))
    }

    @Test func aFailingWriteIsReportedAndTheQueueGoesOn() {
        let recorder = Recorder()
        let queue = gatedQueue(recorder, DispatchSemaphore(value: 0))
        let folder = URL(fileURLWithPath: "/tmp/writequeue-\(UUID().uuidString)")
        queue.enqueue(Data("x".utf8), to: folder.appendingPathComponent("bad.json"))
        queue.enqueue(Data("y".utf8), to: folder.appendingPathComponent("good.json"))
        #expect(queue.flush())
        #expect(recorder.failures == ["bad.json"])
        #expect(recorder.names == ["good.json"])
        // And later writes still go through.
        queue.enqueue(Data("z".utf8), to: folder.appendingPathComponent("good.json"))
        #expect(queue.flush())
        #expect(recorder.texts(of: "good.json") == ["y", "z"])
    }

    @Test func theLedgerIsSavedThroughTheQueue() throws {
        let folder = try temporaryFolder()
        defer { try? FileManager.default.removeItem(at: folder) }
        let file = folder.appendingPathComponent("usage.json")
        var ledger = UsageLedger()
        ledger.addDictation(on: CalendarDay(year: 2026, month: 12, day: 11), words: 12, seconds: 4)
        let queue = WriteQueue()
        ledger.save(to: file, through: queue)
        #expect(queue.flush())
        #expect(try Data(contentsOf: file) == ledger.jsonData())
    }
}

/// A write that fails (an indexer holds the file, the disk is full) is tried again. The Windows suite has the same cases.
@Suite struct WriteQueueRetryTests {
    private struct Refused: Error {}

    /// A disk that refuses the first `refusals` writes, and what it was asked to write.
    private final class Disk: @unchecked Sendable {
        private let lock = NSLock()
        private var refusals: Int
        private var asked: [String] = []
        private var kept: [String] = []
        private var gaveUp = 0
        /// Signalled at each refusal the queue goes on from.
        let retried = DispatchSemaphore(value: 0)

        init(refusals: Int) { self.refusals = refusals }

        func write(_ data: Data) throws {
            try lock.withLock {
                let text = String(decoding: data, as: UTF8.self)
                asked.append(text)
                if refusals > 0 {
                    refusals -= 1
                    throw Refused()
                }
                kept.append(text)
            }
        }

        func noteGivenUp() { lock.withLock { gaveUp += 1 } }

        var tries: [String] { lock.withLock { asked } }
        var written: [String] { lock.withLock { kept } }
        var givenUp: Int { lock.withLock { gaveUp } }
    }

    private func queue(_ disk: Disk, delays: [TimeInterval]) -> WriteQueue {
        WriteQueue(write: { _, data in try disk.write(data) }, retryDelays: delays,
                   onRetry: { _, _ in disk.retried.signal() }, onFailure: { _, _ in disk.noteGivenUp() })
    }

    private let folder = URL(fileURLWithPath: "/tmp/writequeue-\(UUID().uuidString)")
    private var file: URL { folder.appendingPathComponent("session.json") }

    /// Waits for `condition`, a minute at most (CI's runner can be busy for a while).
    private func wait(_ condition: () -> Bool) {
        let end = Date(timeIntervalSinceNow: 60)
        while !condition(), Date() < end { usleep(5_000) }
    }

    @Test func aWriteThatFailsTwiceGoesInOnTheThirdTry() {
        let disk = Disk(refusals: 2)
        let queue = queue(disk, delays: [0.02, 0.02, 0.02])
        queue.enqueue(Data("done".utf8), to: file)
        wait { !disk.written.isEmpty }
        #expect(disk.tries == ["done", "done", "done"])
        #expect(disk.written == ["done"])
        #expect(disk.givenUp == 0)
        #expect(queue.flush())
    }

    @Test func flushTriesAgainWithinItsTime() {
        let disk = Disk(refusals: 2)
        // Longer than Flush has: its last try is as its time ends.
        let queue = queue(disk, delays: [0.05, 30])
        queue.enqueue(Data("done".utf8), to: file)
        #expect(queue.flush(timeout: 0.5))
        #expect(disk.written == ["done"])
    }

    @Test func flushEndsInTimeWhenNothingHelps() {
        let disk = Disk(refusals: .max)
        let queue = queue(disk, delays: [0.05, 30, 30, 30])
        queue.enqueue(Data("done".utf8), to: file)
        let start = Date()
        #expect(!queue.flush(timeout: 0.3))
        #expect(Date().timeIntervalSince(start) < 5)
        #expect(queue.pendingCount == 1)
    }

    @Test func oneThatNeverGoesInIsGivenUpOnce() {
        let disk = Disk(refusals: .max)
        let queue = queue(disk, delays: [0.01, 0.01])
        queue.enqueue(Data("done".utf8), to: file)
        wait { disk.givenUp > 0 }
        #expect(disk.tries.count == 3)
        #expect(disk.givenUp == 1)
        #expect(queue.pendingCount == 0)
        #expect(queue.flush())
    }

    @Test func cancelDropsAFailedWriteToo() {
        let disk = Disk(refusals: 1)
        let queue = queue(disk, delays: [30])
        queue.enqueue(Data("deleted".utf8), to: file)
        disk.retried.wait()
        queue.cancel(under: folder)
        #expect(queue.pendingCount == 0)
        // Flush would try at once what's still there.
        #expect(queue.flush())
        #expect(disk.tries == ["deleted"])
    }

    @Test func oneCancelledWhileBeingWrittenIsNotTriedAgain() {
        let disk = Disk(refusals: 1)
        let started = DispatchSemaphore(value: 0)
        let gate = DispatchSemaphore(value: 0)
        let queue = WriteQueue(write: { _, data in
            started.signal()
            gate.wait()
            try disk.write(data)
        }, retryDelays: [0], onFailure: { _, _ in disk.noteGivenUp() })
        queue.enqueue(Data("deleted".utf8), to: file)
        started.wait()
        queue.cancel(under: folder, timeout: 0)
        gate.signal()
        #expect(queue.flush())
        #expect(disk.tries == ["deleted"])
        #expect(disk.givenUp == 0)
    }

    @Test func newerBytesTakeAFailedWritesPlace() {
        let disk = Disk(refusals: 1)
        let queue = queue(disk, delays: [30])
        queue.enqueue(Data("recording".utf8), to: file)
        disk.retried.wait()
        queue.enqueue(Data("done".utf8), to: file)
        #expect(queue.flush())
        #expect(disk.tries == ["recording", "done"])
        #expect(disk.written == ["done"])
    }
}
