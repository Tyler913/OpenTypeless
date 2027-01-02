import Foundation
import Testing
@testable import TypelessCore

/// Random saves, deletions and quits through `WriteQueue`, to a disk that is slow and fails (docs/DESIGN.md §Persistence).
/// Windows runs the same (`WriteQueueRandomTests.cs`).
@Suite struct WriteQueueRandomTests {
    @Test func noFileIsOlderThanItsLastSaveAndNoneIsGivenUpSilently() async {
        await RandomRuns.check(1500, atOnce: 8) { random, steps in
            WritingWorld(random: random, steps: steps).run()
        }
    }
}

/// The disk, and what was asked of it. Each save's bytes are its number.
private final class WritingWorld: @unchecked Sendable {
    private static let paths = ["a/session.json", "a/other.json", "b/session.json", "ab/session.json", "usage.json"]
    private static let delays: [TimeInterval] = [0.0003, 0.001]

    private let lock = NSLock()
    private var random: SeededRandom
    private let steps: Steps
    private let trouble: Int
    private var files: [String: Int] = [:]
    private var tries: [Int: Int] = [:]
    /// The saves of each file, and the newest one that still counts.
    private var saves: [String: [Int]] = [:]
    private var newest: [String: Int] = [:]
    /// What was the newest save of a file when one was reported as given up.
    private var reported: [String: Int] = [:]
    /// The saves under a folder that was cancelled since: none of them may be written any more.
    private var cancelled: Set<Int> = []
    private var problem: String?

    init(random: SeededRandom, steps: Steps) {
        self.random = random
        self.steps = steps
        trouble = self.random.pick([0, 30, 70, 100])
    }

    private func draw<T>(_ body: (inout SeededRandom) -> T) -> T { lock.withLock { body(&random) } }
    private func path(_ url: URL) -> String { String(url.path.dropFirst("/disk/".count)) }

    private func write(_ url: URL, _ data: Data) throws {
        let number = Int(String(decoding: data, as: UTF8.self))!, path = path(url)
        let (wait, fails) = lock.withLock { () -> (UInt32, Bool) in
            tries[number, default: 0] += 1
            if tries[number]! > 1 + Self.delays.count { problem = "save \(number) is tried \(tries[number]!) times" }
            if cancelled.contains(number) { problem = "save \(number) is written to \(path) after its folder was cancelled" }
            return (random.pick([0, 0, 50, 400]), random.chance(trouble))
        }
        if wait > 0 { usleep(wait) }
        if fails { throw CocoaError(.fileWriteOutOfSpace) }
        lock.withLock {
            if let now = files[path], now > number { problem = "\(path) goes back from save \(now) to \(number)" }
            if cancelled.contains(number) { problem = "save \(number) lands in \(path) after its folder was cancelled" }
            files[path] = number
        }
    }

    func run() -> String? {
        steps.note("\(trouble)% of the writes fail")
        let queue = WriteQueue(write: { [self] in try write($0, $1) }, retryDelays: Self.delays,
                               onFailure: { [self] url, _ in lock.withLock { reported[path(url)] = newest[path(url)] } })
        var number = 0
        for _ in 0..<(3 + draw { $0.below(25) }) {
            switch draw({ $0.below(10) }) {
            case 0..<6:
                let path = draw { $0.pick(Self.paths) }
                number += 1
                steps.note("save \(number) to \(path)")
                lock.withLock {
                    newest[path] = number
                    saves[path, default: []].append(number)
                }
                queue.enqueue(Data(String(number).utf8), to: URL(fileURLWithPath: "/disk/" + path))
            case 6:
                let folder = draw { $0.pick(["a", "b"]) }
                steps.note("\(folder) is deleted")
                queue.cancel(under: URL(fileURLWithPath: "/disk/" + folder), timeout: 60)
                lock.withLock {
                    for path in Self.paths where path.hasPrefix(folder + "/") {
                        cancelled.formUnion(saves[path] ?? [])
                        files[path] = nil
                        newest[path] = nil
                    }
                }
            case 7:
                let timeout = draw { $0.pick([0, 0.001, 60]) }
                steps.note("flush for \(timeout) s")
                if queue.flush(timeout: timeout), let problem = unsaved() { return "flushed, but " + problem }
            default: usleep(draw { $0.pick([10, 300, 2000]) })
            }
        }
        steps.note("quit")
        if !queue.flush(timeout: 60) { return "the last flush gives up" }
        if queue.pendingCount != 0 { return "flushed, with \(queue.pendingCount) waiting" }
        return lock.withLock { problem } ?? unsaved()
    }

    /// A file that isn't what was last saved to it, with nothing said.
    private func unsaved() -> String? {
        lock.withLock {
            newest.first { files[$0.key] != $0.value && reported[$0.key] != $0.value }
                .map { "\($0.key) is save \(files[$0.key] ?? 0), not \($0.value), and nobody is told" }
        }
    }
}
