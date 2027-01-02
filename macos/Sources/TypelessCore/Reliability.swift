import Foundation

/// How dictations went lately, for the copied diagnostics (docs/DESIGN.md §Diagnostics): counts and waits worked out from
/// History when the report is made, never at launch. The same as the Windows app's (`Reliability.cs`), with shared cases in
/// `testdata/reliability-cases.json`.
public enum Reliability {
    /// The spans reported, in days.
    public static let spans = [7, 30]

    /// Who ran a saved dictation again (`DictationRecord.Timing.rerun`). Stored, so a name never changes.
    public enum Rerun: String, Sendable {
        /// Re-transcribe.
        case user
        /// A failed dictation sent again once what was wrong had passed (`AutoRetry`).
        case itself
    }

    /// One History record as it counts here: its kind, states and times, never its text.
    public struct Entry: Sendable {
        public var epochMilliseconds: Int64
        public var kind: HistoryKind
        /// The record's status by its stored name.
        public var status: String
        public var hasText: Bool
        /// What a failed one's `AutoRetry.Mark` says; nil without one.
        public var cause: String?
        /// `Diagnostics.errorKind` of a failed one's error, never the message.
        public var errorKind: String?
        public var delivery: String?
        /// Key release → the text ready, in seconds.
        public var wait: Double?
        /// `Rerun`'s raw value; nil for a dictation's own run.
        public var rerun: String?

        public init(epochMilliseconds: Int64, kind: HistoryKind, status: String, hasText: Bool, cause: String? = nil,
                    errorKind: String? = nil, delivery: String? = nil, wait: Double? = nil, rerun: String? = nil) {
            self.epochMilliseconds = epochMilliseconds
            self.kind = kind
            self.status = status
            self.hasText = hasText
            self.cause = cause
            self.errorKind = errorKind
            self.delivery = delivery
            self.wait = wait
            self.rerun = rerun
        }
    }

    public struct Failure: Equatable, Sendable {
        public var cause: String
        public var count: Int

        public init(cause: String, count: Int) {
            self.cause = cause
            self.count = count
        }
    }

    public struct Figures: Equatable, Sendable {
        public var days: Int
        /// Done, or inserted without its clean-up.
        public var finished = 0
        /// Of those, the ones that failed first and got their text with nobody asking.
        public var recovered = 0
        /// Of those, the ones whose clean-up failed.
        public var withoutCleanup = 0
        /// Of those, the ones left on the clipboard: nowhere to paste, or the paste didn't land.
        public var copied = 0
        /// Failed and still so, the most frequent cause first.
        public var failures: [Failure] = []
        public var medianWait: Double?
        public var slowWait: Double?

        public init(days: Int) { self.days = days }
    }

    /// Entries from before this (epoch milliseconds) count in no span.
    public static func oldest(nowMilliseconds now: Int64) -> Int64 {
        now - Int64(spans.max() ?? 0) * 86_400_000
    }

    /// The figures of each span. Dictations and translations only: a question, an edit or a file ends another way.
    public static func figures<S: Sequence>(_ entries: S, nowMilliseconds now: Int64) -> [Figures] where S.Element == Entry {
        let dictations = entries.filter { $0.kind == .dictation || $0.kind == .translation }
        return spans.map { days in
            let from = now - Int64(days) * 86_400_000
            return figures(dictations.lazy.filter { $0.epochMilliseconds > from }, days: days)
        }
    }

    private static func figures<S: Sequence>(_ entries: S, days: Int) -> Figures where S.Element == Entry {
        var figures = Figures(days: days)
        var failures: [String: Int] = [:]
        var waits: [Double] = []
        for entry in entries {
            switch entry.status {
            case "done", "polishFailed":
                figures.finished += 1
                if entry.status == "polishFailed" { figures.withoutCleanup += 1 }
                if entry.rerun == Rerun.itself.rawValue, entry.hasText { figures.recovered += 1 }
                // A run again says nothing of the wait after the key, and its text may be wanted on the clipboard.
                guard entry.rerun == nil else { continue }
                if entry.delivery == "copied" || entry.delivery == "failed" { figures.copied += 1 }
                if let wait = entry.wait, wait.isFinite, wait >= 0 { waits.append(wait) }
            case "failed":
                failures[cause(of: entry), default: 0] += 1
            default:
                // Under way, or stopped by the user.
                continue
            }
        }
        figures.failures = failures.map { Failure(cause: $0.key, count: $0.value) }
            .sorted { $0.count != $1.count ? $0.count > $1.count : $0.cause < $1.cause }
        waits.sort()
        figures.medianWait = percentile(50, of: waits)
        figures.slowWait = percentile(95, of: waits)
        return figures
    }

    /// Only names known here: the record's file could say anything.
    private static func cause(of entry: Entry) -> String {
        if let cause = entry.cause, AutoRetry.Cause(rawValue: cause) != nil { return cause }
        return entry.errorKind ?? "error"
    }

    /// The nearest rank: a wait somebody had, the same on both platforms.
    private static func percentile(_ percent: Int, of sorted: [Double]) -> Double? {
        sorted.isEmpty ? nil : sorted[(percent * sorted.count + 99) / 100 - 1]
    }

    /// `last 7 days: 42 finished, 1 recovered by themselves, …`, as the report says it.
    public static func line(_ figures: Figures) -> String {
        let failed = figures.failures.reduce(0) { $0 + $1.count }
        let causes = figures.failures.map { $0.cause + " × " + String($0.count) }.joined(separator: ", ")
        var wait = "no wait measured"
        if let median = figures.medianWait, let slow = figures.slowWait {
            wait = "release to text " + Diagnostics.seconds(median) + " median, " + Diagnostics.seconds(slow) + " 95th percentile"
        }
        return "last " + String(figures.days) + " days: " + String(figures.finished) + " finished, "
            + String(figures.recovered) + " recovered by themselves, "
            + String(failed) + " failed" + (causes.isEmpty ? "" : " (" + causes + ")") + ", "
            + String(figures.withoutCleanup) + " without clean-up, "
            + String(figures.copied) + " copied instead of pasted, " + wait
    }
}
