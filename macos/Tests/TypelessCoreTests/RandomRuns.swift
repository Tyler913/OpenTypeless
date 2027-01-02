import Foundation
import Testing

/// Random sequences of events over the state machines, as Dropbox tests its sync engine: each comes from a seed of its
/// own, so one that breaks a promise is run again with
///
///     OPENTYPELESS_RANDOM_SEED=<seed> swift test --filter <the suite>
///
/// which also prints its steps. The seeds are always the same, so CI says the same of the same code; more of them with
/// OPENTYPELESS_RANDOM_TIMES=100 (times the usual number). Windows has the same (`RandomRuns.cs`).
enum RandomRuns {
    private static let environment = ProcessInfo.processInfo.environment
    static let seed = environment["OPENTYPELESS_RANDOM_SEED"].flatMap { UInt64($0) }
    static let times = max(1, environment["OPENTYPELESS_RANDOM_TIMES"].flatMap { Int($0) } ?? 1)

    /// The seeds of one test: `usual` of them, or the one asked for.
    static func seeds(_ usual: Int) -> [UInt64] {
        seed.map { [$0] } ?? (1...UInt64(usual * times)).map { $0 }
    }

    /// Runs `body` once per seed. It notes its steps and returns what went wrong, if anything. Of the sequences that break a
    /// promise the shortest is told, with its steps.
    static func check(_ usual: Int, _ body: (inout SeededRandom, Steps) -> String?) {
        var broken: [Broken] = []
        for seed in seeds(usual) {
            let steps = Steps()
            var random = SeededRandom(seed: seed)
            guard let problem = autoreleasepool(invoking: { body(&random, steps) }) else { continue }
            broken.append(Broken(seed: seed, problem: problem, steps: steps.lines))
        }
        report(broken)
    }

    /// The same for what runs on threads of its own, several at once. The seed brings back the events and the answers, not
    /// which thread comes first: one that breaks a promise only now and then is run many times over.
    static func check(_ usual: Int, atOnce: Int, _ body: @escaping @Sendable (SeededRandom, Steps) async -> String?) async {
        let times = seed == nil ? 1 : 200
        var waiting = seeds(usual).flatMap { Array(repeating: $0, count: times) }.makeIterator()
        var broken: [Broken] = []
        await withTaskGroup(of: Broken?.self) { group in
            func start() {
                guard let seed = waiting.next() else { return }
                group.addTask {
                    let steps = Steps()
                    return await body(SeededRandom(seed: seed), steps).map { Broken(seed: seed, problem: $0, steps: steps.lines) }
                }
            }
            for _ in 0..<atOnce { start() }
            for await one in group {
                if let one { broken.append(one) }
                start()
            }
        }
        report(broken)
    }

    private struct Broken: Sendable {
        let seed: UInt64
        let problem: String
        let steps: [String]
    }

    private static func report(_ broken: [Broken]) {
        guard let shortest = broken.min(by: { $0.steps.count < $1.steps.count }) else { return }
        Issue.record("\(broken.count) sequences broke a promise. Seed \(shortest.seed): \(shortest.problem)\n  \(shortest.steps.joined(separator: "\n  "))")
    }
}

/// What a sequence did, for the one that is told.
final class Steps: @unchecked Sendable {
    private let lock = NSLock()
    private var noted: [String] = []
    var lines: [String] { lock.withLock { noted } }
    func note(_ line: @autoclosure () -> String) {
        let line = line()
        lock.withLock { noted.append(line) }
    }
}

/// SplitMix64: the same numbers from the same seed, here and on Windows.
struct SeededRandom: RandomNumberGenerator {
    private var state: UInt64

    init(seed: UInt64) { state = seed &* 0x9E37_79B9_7F4A_7C15 }

    mutating func next() -> UInt64 {
        state &+= 0x9E37_79B9_7F4A_7C15
        var z = state
        z = (z ^ (z >> 30)) &* 0xBF58_476D_1CE4_E5B9
        z = (z ^ (z >> 27)) &* 0x94D0_49BB_1331_11EB
        return z ^ (z >> 31)
    }

    /// 0 up to `count`, without it.
    mutating func below(_ count: Int) -> Int { Int(next() % UInt64(count)) }
    mutating func chance(_ percent: Int) -> Bool { below(100) < percent }
    mutating func pick<T>(_ items: [T]) -> T { items[below(items.count)] }
}
