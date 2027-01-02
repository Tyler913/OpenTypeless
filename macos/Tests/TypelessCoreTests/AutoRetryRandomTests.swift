import Foundation
import Testing
@testable import TypelessCore

/// Random days for `AutoRetry`: dictations that fail, a network that comes and goes, a provider that asks to be left alone,
/// quits and dictations in between, the app carrying out what it's told (docs/DESIGN.md §Failed dictations by themselves).
/// Windows runs the same (`AutoRetryRandomTests.cs`).
@Suite struct AutoRetryRandomTests {
    @Test func aFailedDictationIsSentAgainSoonButNeverTooOften() {
        RandomRuns.check(4000) { random, steps in
            var day = RetryDay(random: random, steps: steps)
            return day.run()
        }
    }
}

private struct RetryDay {
    private struct Dictation {
        var date: Date
        var mark: AutoRetry.Mark?
        /// When it was sent by itself.
        var sent: [Date] = []
    }

    private var random: SeededRandom
    private let steps: Steps
    private var now = Date(timeIntervalSinceReferenceDate: 800_000_000)
    private let start = Date(timeIntervalSinceReferenceDate: 800_000_000)
    private var dictations: [Dictation] = []
    private var conditions: AutoRetry.Conditions
    private var problem: String?

    init(random: SeededRandom, steps: Steps) {
        self.random = random
        self.steps = steps
        conditions = AutoRetry.Conditions(networkDown: false, networkBackAt: start, freeSince: start, overLimit: false)
    }

    mutating func run() -> String? {
        for _ in 0..<(5 + random.below(40)) where problem == nil {
            happens()
            let until = now.addingTimeInterval(random.pick([2, 30, 90, 400, 2000, 9000, 40_000]))
            work(until: until)
            now = max(now, until)
        }
        return problem
    }

    private mutating func fail(_ what: String) { if problem == nil { problem = what } }

    private mutating func happens() {
        switch random.below(8) {
        case 0..<3:
            guard conditions.freeSince != nil else { return }
            dictations.append(Dictation(date: now))
            conditions.freeSince = now
            failed(dictations.count - 1)
        case 3:
            conditions.networkDown.toggle()
            if !conditions.networkDown { conditions.networkBackAt = now }
            steps.note("\(stamp) the network is \(conditions.networkDown ? "gone" : "back")")
        case 4:
            conditions.freeSince = conditions.freeSince == nil ? now : nil
            steps.note("\(stamp) a dictation \(conditions.freeSince == nil ? "begins" : "ends")")
        case 5: conditions.overLimit = random.chance(20)
        case 6:
            steps.note("\(stamp) the app starts anew")
            conditions.networkBackAt = now
            conditions.freeSince = now
        default: break
        }
    }

    private mutating func failed(_ index: Int) {
        let errors: [APIError] = [.network("gone"), .timeout(seconds: 10), .http(status: 503, message: ""),
                                  .http(status: 429, message: "", retryAfter: 600), .http(status: 429, message: ""),
                                  .http(status: 401, message: ""), .cancelled]
        let number = random.below(errors.count)
        dictations[index].mark = AutoRetry.mark(errors: [errors[number]], before: dictations[index].mark, now: now)
        steps.note("\(stamp) dictation \(index) fails: \(errors[number])")
        if (dictations[index].mark != nil) != (number < 5) { fail("whether time mends \(errors[number]) is got wrong") }
    }

    /// The app asks whenever something changed, and again when it was told to.
    private mutating func work(until: Date) {
        for _ in 0..<200 where problem == nil {
            let marked = dictations.indices.filter { dictations[$0].mark != nil }
            let entries = marked.map { AutoRetry.Entry(date: dictations[$0].date, mark: dictations[$0].mark!) }
            switch AutoRetry.next(entries, now: now, conditions) {
            case let .run(index):
                guard entries.indices.contains(index) else { return fail("no such entry") }
                send(marked[index])
            case let .wait(date):
                guard date > now else { return fail("waits for \(date.timeIntervalSince(now)) s") }
                if date > until { return }
                now = date
                // What it waited for has come, unless an entry has grown too old meanwhile.
                let isOld = entries.contains { now.timeIntervalSince($0.date) >= AutoRetry.maxAge }
                if case .run = AutoRetry.next(entries, now: now, conditions) {} else if !isOld { fail("nothing happens at the time it waited for") }
            case .nothing:
                let waits = entries.contains { $0.mark.tries < AutoRetry.maxTries && now.timeIntervalSince($0.date) < AutoRetry.maxAge }
                if waits, !conditions.networkDown, !conditions.overLimit, conditions.freeSince != nil { fail("a dictation is forgotten") }
                return
            }
        }
        fail("sent without end")
    }

    private mutating func send(_ index: Int) {
        let dictation = dictations[index], mark = dictation.mark!
        steps.note("\(stamp) dictation \(index) is sent by itself")
        if conditions.networkDown { fail("sent without a network") }
        if conditions.overLimit { fail("sent over the spend limit") }
        if conditions.freeSince.map({ now.timeIntervalSince($0) < AutoRetry.quiet }) ?? true { fail("sent while dictating, or right after") }
        if now.timeIntervalSince(dictation.date) >= AutoRetry.maxAge { fail("sent though it's more than a day old") }
        if let notBefore = mark.notBefore, now < notBefore { fail("sent before the provider wants to hear of it") }
        if now.timeIntervalSince(conditions.networkBackAt) < AutoRetry.settle { fail("sent before the network has settled") }
        if let last = dictation.sent.last, now.timeIntervalSince(last) < AutoRetry.shortestGap { fail("sent again after \(now.timeIntervalSince(last)) s") }
        // Its gap, unless the network was what it waited for.
        let networkIsBack = conditions.networkBackAt > mark.failedAt && ["network", "timeout"].contains(mark.cause)
        if !networkIsBack, now.timeIntervalSince(mark.failedAt) < AutoRetry.gaps[mark.tries] { fail("sent before its gap is over") }
        dictations[index].sent.append(now)
        dictations[index].mark!.tries += 1
        if dictations[index].sent.count > AutoRetry.maxTries { fail("sent by itself \(dictations[index].sent.count) times") }
        now = now.addingTimeInterval(random.pick([1, 3, 20]))
        if random.chance(60) { return failed(index) }
        dictations[index].mark = nil
        steps.note("\(stamp) dictation \(index) has its text")
    }

    private var stamp: String { "\(Int(now.timeIntervalSince(start))) s:" }
}
