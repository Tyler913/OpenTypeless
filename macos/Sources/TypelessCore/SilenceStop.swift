import Foundation

/// Ends a hands-free dictation by itself once the speaker has stopped talking (WO-115: Recording & text › While recording
/// › "End hands-free after a pause"). Measured on VoiceActivity's 30 ms frames with its threshold, over the last
/// `windowFrames` (about 10 s) of them:
///
/// - **Speech** is a run of frames above the threshold, gaps of up to `gapFrames` (90 ms) between them, with at least
///   `speechFrames` (240 ms) of them above it and at least half of the run above it. A breath or music under the
///   threshold never counts; a cough or a key's click is above it but too short, and typing is too sparse.
/// - **The pause** is counted from the end of the last speech. Nothing is counted before the first speech, so it never
///   stops before anything has been said.
/// - **While a frame is above the threshold** (speaking again, or a noise that may turn out to be speech) the count is
///   held: there's no stop, and the capsule's "Finishing…" goes. A noise that turns out too short to be speech doesn't
///   restart the count.
///
/// The same as the Windows `SilenceStop`; checked against testdata/silence-stop-cases.json.
public enum SilenceStop {
    /// The pauses offered, in seconds, in menu order; 0 is Off, the default.
    public static let choices = [0, 2, 3, 5]
    /// A frame's length in seconds (VoiceActivity's 480 samples at 16 kHz: 0.03).
    public static let frameSeconds = Double(VoiceActivity.frameSamples) / Double(AudioFormat.sampleRate)
    /// The frames the rule looks back over, threshold included: about 10 s, more than the longest pause and a word.
    public static let windowFrames = 334
    /// The frames above the threshold that make speech: 240 ms.
    public static let speechFrames = 8
    /// The most frames under the threshold inside one run of speech: 90 ms.
    public static let gapFrames = 3
    /// The last stretch of the pause, in frames (about 1 s), during which the capsule shows "Finishing…" and its ring.
    public static let finishingFrames = 33

    /// The pause saved as `stored` seconds, as one of `choices`: anything else (an older or newer value) is Off.
    public static func choice(_ stored: Int) -> Int {
        choices.contains(stored) ? stored : 0
    }

    /// How a choice reads in the menu: "Off", "2 s", ….
    public static func title(_ seconds: Int) -> String {
        seconds == 0 ? L("关", "Off") : L("\(seconds) 秒", "\(seconds) s")
    }

    /// The frames of silence that end a dictation after a pause of `seconds`: the first whole frame at or past it.
    public static func stopFrames(after seconds: Double) -> Int {
        let milliseconds = Int((seconds * 1000).rounded())
        let frameMilliseconds = VoiceActivity.frameSamples * 1000 / AudioFormat.sampleRate
        return (milliseconds + frameMilliseconds - 1) / frameMilliseconds
    }

    /// The frames still to go at `frame` before the dictation stops (0: stop now), given every frame's level up to it,
    /// for a pause of `seconds`. Nil when nothing is counting: Off, no speech yet, or `frame` is above the threshold.
    public static func framesLeft(levels: [Float], frame: Int, after seconds: Double) -> Int? {
        guard seconds > 0, frame >= 0, frame < levels.count else { return nil }
        let window = Array(levels[max(0, frame + 1 - windowFrames)...frame])
        let threshold = VoiceActivity.threshold(window)
        guard let last = window.last, last <= threshold else { return nil }
        var speechEnd: Int?
        var runStart = 0, runEnd = 0, voiced = 0
        for (index, level) in window.enumerated() where level > threshold {
            if voiced == 0 || index - runEnd > gapFrames {
                runStart = index
                voiced = 0
            }
            voiced += 1
            runEnd = index + 1
            if voiced >= speechFrames, 2 * voiced >= runEnd - runStart { speechEnd = runEnd }
        }
        guard let speechEnd else { return nil }
        return max(0, stopFrames(after: seconds) - (window.count - speechEnd))
    }

    /// Whether the dictation stops at `frame` (see `framesLeft`).
    public static func shouldStop(levels: [Float], frame: Int, after seconds: Double) -> Bool {
        framesLeft(levels: levels, frame: frame, after: seconds) == 0
    }

    /// How far the capsule's closing ring has got at `frame` (0…1, 1 as it stops) while "Finishing…" shows, in the last
    /// `finishingFrames` of the pause; nil before that, or while nothing is counting.
    public static func finishing(levels: [Float], frame: Int, after seconds: Double) -> Double? {
        guard let left = framesLeft(levels: levels, frame: frame, after: seconds), left <= finishingFrames else { return nil }
        return Double(finishingFrames - left) / Double(finishingFrames)
    }
}

/// Follows a recording 30 ms at a time and says, after each frame, where `SilenceStop` stands: counting quietly,
/// "Finishing…" with its ring, or stop. Keeps only the frames the rule looks at. Not thread-safe: the session feeds it
/// from the audio sink's handler, which runs under the sink's lock.
public final class SilenceWatch: @unchecked Sendable {
    public enum Status: Equatable, Sendable {
        /// Nothing to show: no speech yet, speaking, or the pause is still short.
        case listening
        /// The last second of the pause: the ring's progress, 0…1.
        case finishing(Double)
        /// The pause is long enough: the dictation ends.
        case stop
    }

    /// The pause in seconds (one of `SilenceStop.choices`, not 0).
    public let seconds: Double
    public private(set) var status: Status = .listening
    private var levels: [Float] = []
    private var partial: [Int16] = []

    public init(seconds: Double) {
        self.seconds = seconds
        levels.reserveCapacity(SilenceStop.windowFrames + 1)
        partial.reserveCapacity(VoiceActivity.frameSamples)
    }

    /// Takes the next block of audio; returns the status after its last whole frame.
    @discardableResult
    public func append(_ samples: [Int16]) -> Status {
        var rest = samples[...]
        while !rest.isEmpty {
            let take = min(rest.count, VoiceActivity.frameSamples - partial.count)
            partial.append(contentsOf: rest.prefix(take))
            rest = rest.dropFirst(take)
            guard partial.count == VoiceActivity.frameSamples else { break }
            append(level: AudioLevel.rms(partial))
            partial.removeAll(keepingCapacity: true)
        }
        return status
    }

    /// Takes the next frame's level; returns the status after it.
    @discardableResult
    public func append(level: Float) -> Status {
        levels.append(level)
        if levels.count > SilenceStop.windowFrames { levels.removeFirst(levels.count - SilenceStop.windowFrames) }
        // As `SilenceStop.shouldStop` and `finishing` say, from one look at the frames.
        switch SilenceStop.framesLeft(levels: levels, frame: levels.count - 1, after: seconds) {
        case 0?:
            status = .stop
        case let left? where left <= SilenceStop.finishingFrames:
            status = .finishing(Double(SilenceStop.finishingFrames - left) / Double(SilenceStop.finishingFrames))
        default:
            status = .listening
        }
        return status
    }
}
