import Foundation

/// Tells speech from pauses on 30 ms frames: to trim the silence off both ends of the audio sent for transcription,
/// and to notice while recording that the speaker has stopped (see `PauseTracker`).
///
/// A frame is speech when its RMS is above `threshold`: twice the level of the quietest tenth of the frames (the
/// room's noise), but never below 0.004, the level silent chunks are skipped under, and never above 0.008 (about
/// −42 dBFS, well under quiet speech). So a noisy room still has pauses, and a softly spoken word is never taken for one.
public enum VoiceActivity {
    public static let frameSamples = 480 // 30 ms
    public static let minimumThreshold: Float = 0.004
    public static let maximumThreshold: Float = 0.008
    /// Audio kept around the speech when trimming, so soft onsets and word endings survive.
    public static let paddingSeconds = 0.3

    /// The RMS of each 30 ms frame; a shorter last frame counts too.
    public static func frameLevels(_ samples: [Int16]) -> [Float] {
        stride(from: 0, to: samples.count, by: frameSamples).map { start in
            AudioLevel.rms(samples[start..<min(start + frameSamples, samples.count)])
        }
    }

    /// The level above which a frame is speech, given the levels of the frames around it.
    public static func threshold(_ levels: [Float]) -> Float {
        guard !levels.isEmpty else { return minimumThreshold }
        return min(max(2 * floor(levels), minimumThreshold), maximumThreshold)
    }

    /// The level of the quietest tenth of the frames: the room's noise. 0 without any.
    static func floor(_ levels: [Float]) -> Float {
        guard !levels.isEmpty else { return 0 }
        var copy = levels
        return nthSmallest(&copy, copy.count / 10)
    }

    /// How long a noise has to go on evenly to be taken for one: no word is held so level for a second.
    private static let steadyFrames = 34
    /// What a sound as loud as the room adds to the room's level (√2): nothing in a steady noise stands out even that much.
    private static let steadyRatio: Float = 1.414

    /// Whether `samples` are an even noise and nothing else (a fan, hiss), which models make text up from. Stricter than not
    /// being speech by `threshold`, which somebody speaking softly in a noisy room can stay under all along: here every
    /// frame is about as loud as the quietest ones, in the sound as it is and in its treble (the difference from sample to
    /// sample), where a voice stands out over a rumble. What can't be told apart isn't steady.
    public static func isSteadyNoise(_ samples: [Int16]) -> Bool {
        let frames = samples.count / frameSamples
        guard frames >= steadyFrames else { return false }
        var levels: [Float] = []
        levels.reserveCapacity(frames)
        for frame in 0..<frames {
            let level = AudioLevel.rms(samples[frame * frameSamples..<(frame + 1) * frameSamples])
            // Nearly every chunk leaves here, at its first word.
            guard level <= maximumThreshold else { return false }
            levels.append(level)
        }
        guard levels.allSatisfy({ [threshold = threshold(levels)] in $0 <= threshold }), isSteady(levels) else { return false }
        var treble = [Int16](repeating: 0, count: frames * frameSamples)
        for i in 1..<treble.count { treble[i] = Int16(clamping: Int(samples[i]) - Int(samples[i - 1])) }
        return isSteady(frameLevels(treble))
    }

    private static func isSteady(_ levels: [Float]) -> Bool {
        let floor = floor(levels)
        return floor > 0 && levels.allSatisfy { $0 <= steadyRatio * floor }
    }

    /// The value sorting would put at `k`, found by selection instead (reorders `values`): the pause tracker asks for
    /// the threshold on every 40 ms block of the audio thread, and sorting every level was most of that thread's time.
    private static func nthSmallest(_ values: inout [Float], _ k: Int) -> Float {
        var lo = 0, hi = values.count - 1
        while lo < hi {
            let pivot = values[(lo + hi) / 2]
            var i = lo, j = hi
            while i <= j {
                while values[i] < pivot { i += 1 }
                while values[j] > pivot { j -= 1 }
                if i <= j {
                    values.swapAt(i, j)
                    i += 1
                    j -= 1
                }
            }
            if k <= j { hi = j } else if k >= i { lo = i } else { return values[k] }
        }
        return values[k]
    }

    /// Where the speech in `samples` starts and ends, widened by `padding` seconds on each side: all of it when no
    /// frame is speech.
    public static func speechBounds(_ samples: [Int16], padding: Double = paddingSeconds) -> (start: Int, end: Int) {
        let levels = frameLevels(samples)
        let threshold = threshold(levels)
        guard let first = levels.firstIndex(where: { $0 > threshold }),
              let last = levels.lastIndex(where: { $0 > threshold }) else { return (0, samples.count) }
        let pad = AudioFormat.sampleCount(forSeconds: padding)
        return (max(0, first * frameSamples - pad), min(samples.count, (last + 1) * frameSamples + pad))
    }

    /// Whether any frame of `samples` that ends before the last `ignored` samples is speech. At the end of a recording,
    /// the moment before the key was let go (its click, a breath) isn't something said.
    /// `pressedAt`: where the dictation key went down to stop, in samples: its click isn't something said either (see
    /// `isKeyClick`).
    public static func containsSpeech(_ samples: [Int16], ignoringLast ignored: Int = 0, pressedAt: Int? = nil) -> Bool {
        let levels = frameLevels(samples)
        let threshold = threshold(levels)
        let counted = min(levels.count, max(0, samples.count - ignored) / frameSamples)
        let press = pressedAt.map { $0 / frameSamples }
        return (0..<counted).contains { levels[$0] > threshold && !isKeyClick(levels, threshold: threshold, frame: $0, press: press) }
    }

    /// A key's click is no longer than this many frames (60 ms); a syllable is. Kept short on purpose: a click that lasts longer
    /// only has the end sent again, a word taken for one would be lost.
    private static let clickFrames = 2
    /// A click starts within this many frames of the press being told (180 ms): the microphone hands its audio over up to
    /// 0.1 s later.
    private static let clickWindowFrames = 6

    /// Whether the loud frame `frame` is the click of a key that went down in frame `press` (WO-221): a short sound by itself
    /// that starts as the key goes down. What was being said already, or is said on, isn't.
    static func isKeyClick(_ levels: [Float], threshold: Float, frame: Int, press: Int?) -> Bool {
        guard let press else { return false }
        // More than that around the press is something said, however it's broken up.
        let first = min(levels.count, max(0, press))
        let last = max(first, min(levels.count, press + clickWindowFrames))
        guard levels[first..<last].filter({ $0 > threshold }).count <= clickFrames else { return false }
        var start = frame
        var end = frame + 1
        while start > 0, levels[start - 1] > threshold, end - start <= clickFrames { start -= 1 }
        while end < levels.count, levels[end] > threshold, end - start <= clickFrames { end += 1 }
        return end - start <= clickFrames && start >= press && start < press + clickWindowFrames
    }
}

/// Follows the live audio 30 ms at a time, to tell when the speaker last spoke and whether they spoke again after a
/// given point. Positions are sample offsets from the start of the recording. Not thread-safe.
public final class PauseTracker {
    private var levels: [Float] = []
    /// The frame `levels[0]` belongs to: frames before it (the chunks already cut) are forgotten.
    private var firstFrame = 0
    private var partial: [Int16] = []

    public init() {
        partial.reserveCapacity(VoiceActivity.frameSamples)
    }

    /// Samples appended so far.
    public var sampleCount: Int { (firstFrame + levels.count) * VoiceActivity.frameSamples + partial.count }

    public func append(_ samples: [Int16]) {
        var rest = samples[...]
        while !rest.isEmpty {
            let take = min(rest.count, VoiceActivity.frameSamples - partial.count)
            partial.append(contentsOf: rest.prefix(take))
            rest = rest.dropFirst(take)
            guard partial.count == VoiceActivity.frameSamples else { break }
            levels.append(AudioLevel.rms(partial))
            partial.removeAll(keepingCapacity: true)
        }
    }

    /// Forgets the frames that end at or before `sample`, so only the audio not yet cut into a chunk counts.
    public func forget(before sample: Int) {
        let drop = min(levels.count, sample / VoiceActivity.frameSamples - firstFrame)
        guard drop > 0 else { return }
        levels.removeFirst(drop)
        firstFrame += drop
    }

    /// Where the last frame of speech ends, or nil while there has been none. With `pressedAt`, where the dictation key went
    /// down to stop, its click isn't speech (see `VoiceActivity.isKeyClick`).
    public func lastSpeechEnd(pressedAt: Int? = nil) -> Int? {
        let threshold = VoiceActivity.threshold(levels)
        let press = frame(of: pressedAt)
        let spoken = levels.indices.last {
            levels[$0] > threshold && !VoiceActivity.isKeyClick(levels, threshold: threshold, frame: $0, press: press)
        }
        guard let last = spoken else { return nil }
        return (firstFrame + last + 1) * VoiceActivity.frameSamples
    }

    /// Whether any audio after `sample` is speech, the frame straddling it included. With `end`, only the frames that end
    /// by then count: the last moment of a recording (the key's click as it's let go, a breath) can be left out.
    /// `pressedAt`: as for `lastSpeechEnd`.
    public func speechAfter(_ sample: Int, before end: Int? = nil, pressedAt: Int? = nil) -> Bool {
        let threshold = VoiceActivity.threshold(levels)
        let from = max(0, sample / VoiceActivity.frameSamples - firstFrame)
        let to = min(levels.count, end.map { $0 / VoiceActivity.frameSamples - firstFrame } ?? levels.count)
        let press = frame(of: pressedAt)
        return from < to && (from..<to).contains {
            levels[$0] > threshold && !VoiceActivity.isKeyClick(levels, threshold: threshold, frame: $0, press: press)
        }
    }

    /// The place in `levels` of the frame `sample` is in; negative for one forgotten.
    private func frame(of sample: Int?) -> Int? { sample.map { $0 / VoiceActivity.frameSamples - firstFrame } }
}

/// Notices a recording that hears nothing: a muted microphone, a virtual device, AirPods asleep. When no level has risen
/// above the voice-activity floor (`VoiceActivity.minimumThreshold`) `wait` seconds after the recording started, the
/// capsule says so; it stops saying so at the first level above the floor, and once anything has been heard it never
/// says so again in that recording (a pause to think isn't a silent microphone). Times are seconds from the start of
/// the recording. The same as the Windows `NoSoundWatch`; checked against testdata/voice-activity-cases.json.
public struct NoSoundWatch: Equatable {
    public static let wait = 3.0
    public static let floor = VoiceActivity.minimumThreshold

    public enum Change: Equatable {
        case shown, cleared
    }

    /// Whether the "no sound" notice shows.
    public private(set) var isShowing = false
    private var heard = false

    public init() {}

    /// The input's name as the one-line notice shows it (WO-70): first simplified, then up to `limit` characters, a longer
    /// one shortened in the middle, so the start and the end that tell devices apart both stay. Simplified means the
    /// generic words of a Windows endpoint go ("Microphone (Realtek(R) Audio)" is "Realtek Audio"; also "Microphone
    /// Array (…)", "Headset Microphone (…)", "Mikrofon (…)"), and so do "(R)", "(TM)", "®" and "™". The same as the
    /// Windows `NoSoundWatch.DisplayName`; checked against testdata/voice-activity-cases.json ("displayName").
    public static func displayName(_ device: String, limit: Int = 32) -> String {
        let simplified = simplifiedName(device)
        let name = simplified.isEmpty ? device : simplified
        guard name.count > limit, limit > 2 else { return name }
        let head = limit / 2
        return String(name.prefix(head)) + "…" + String(name.suffix(limit - head - 1))
    }

    /// The generic words a device's name is wrapped in, longest first, so "Microphone Array (X)" isn't read as
    /// "Microphone" followed by "Array (X)".
    static let genericNames = ["Headset Microphone", "Headsetmikrofon", "Microphone Array", "Mikrofonarray", "Microphone",
                               "Mikrofon"]

    static func simplifiedName(_ device: String) -> String {
        var name = device.trimmingCharacters(in: .whitespaces)
        for generic in genericNames {
            guard let range = name.range(of: generic, options: [.anchored, .caseInsensitive]) else { continue }
            let rest = name[range.upperBound...].trimmingCharacters(in: .whitespaces)
            if rest.count > 2, rest.hasPrefix("("), rest.hasSuffix(")") {
                let inner = String(rest.dropFirst().dropLast()).trimmingCharacters(in: .whitespaces)
                if !inner.isEmpty { name = inner }
            }
            break
        }
        for mark in ["(R)", "(TM)", "®", "™"] {
            name = name.replacingOccurrences(of: mark, with: "", options: .caseInsensitive)
        }
        return name.split(separator: " ", omittingEmptySubsequences: true).joined(separator: " ")
    }

    /// Takes the level of a block of audio delivered `time` seconds in, or only the time (`level` nil: a check by the
    /// clock, for a microphone that delivers nothing at all). Says when the notice should show or go.
    public mutating func update(level: Float?, at time: Double) -> Change? {
        if let level, level > Self.floor {
            heard = true
            guard isShowing else { return nil }
            isShowing = false
            return .cleared
        }
        guard !heard, !isShowing, time >= Self.wait else { return nil }
        isShowing = true
        return .shown
    }
}
