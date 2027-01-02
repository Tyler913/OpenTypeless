import Foundation

/// Whether the microphone delivers what the clock says it should. A stream can stop with no error, or hand over only part
/// of the audio (AirPods on Windows have kept a third of it), and the dictation then reads as if it were complete.
///
/// Asked now and then while a dictation records, with how many samples have come in all and when the last block came.
/// Bad is no block for `stall` seconds, or under `share` of the samples due over the last `window`. The first time it
/// answers `reopen`; bad again after that is `incomplete`, said once, and the speaker is told at the end. Not taken for a
/// fault: a microphone that's slow to start (nothing is counted before its first block, which may take `firstBlock`), a
/// short pause, and the computer sleeping or this check being held up (two checks more than `gap` apart start over).
public struct CaptureWatch {
    public enum Verdict: String, Equatable, Sendable {
        case fine
        /// Open the microphone again.
        case reopen
        /// It was opened again and still isn't delivering.
        case incomplete
    }

    /// How long the first block may take after the microphone was opened (again).
    public static let firstBlock: TimeInterval = 4
    public static let stall: TimeInterval = 1.5
    public static let window: TimeInterval = 5
    public static let share = 0.7
    public static let gap: TimeInterval = 2

    private var begun: TimeInterval
    private var lastCheck: TimeInterval
    /// The samples there were at each check, from the newest one at least `window` ago.
    private var marks: [(time: TimeInterval, samples: Int)] = []
    public private(set) var reopened = false
    public private(set) var isIncomplete = false

    /// `now`: a monotonic time in seconds, as everywhere here.
    public init(at now: TimeInterval) {
        begun = now
        lastCheck = now
    }

    /// The microphone was opened again for another reason (the route changed): its time starts over.
    public mutating func restart(at now: TimeInterval) {
        begun = now
        lastCheck = now
        marks = []
    }

    public mutating func check(at now: TimeInterval, samples: Int, lastBlock: TimeInterval?) -> Verdict {
        guard !isIncomplete else { return .fine }
        guard now - lastCheck <= Self.gap else {
            restart(at: now)
            return .fine
        }
        lastCheck = now
        guard let lastBlock, lastBlock >= begun else {
            return now - begun >= Self.firstBlock ? bad(at: now) : .fine
        }
        if now - lastBlock >= Self.stall { return bad(at: now) }
        marks.append((time: now, samples: samples))
        while marks.count > 1, now - marks[1].time >= Self.window { marks.removeFirst() }
        let elapsed = now - marks[0].time
        guard elapsed >= Self.window else { return .fine }
        let due = elapsed * Double(AudioFormat.sampleRate)
        return Double(samples - marks[0].samples) < due * Self.share ? bad(at: now) : .fine
    }

    /// Whether a recording that ends now lacks some of what was said: it was found incomplete, or the microphone was opened
    /// again and nothing has come from it since.
    public func missesSome(lastBlock: TimeInterval?) -> Bool {
        isIncomplete || (reopened && (lastBlock ?? -.infinity) < begun)
    }

    private mutating func bad(at now: TimeInterval) -> Verdict {
        if reopened {
            isIncomplete = true
            return .incomplete
        }
        reopened = true
        restart(at: now)
        return .reopen
    }

    /// The log's line at the end of a recording: `12.3 s of 12.5 s (98%)`.
    public static func summary(samples: Int, elapsed: TimeInterval) -> String {
        let delivered = AudioFormat.seconds(forSampleCount: samples)
        let share = elapsed > 0 ? Int((delivered / elapsed * 100).rounded()) : 100
        return String(format: "%.1f s of %.1f s (%d%%)", delivered, elapsed, share)
    }
}
