import Foundation

/// When a microphone kept ready between dictations ("Keep microphone ready") may be opened again after it stopped.
///
/// A warm recorder that keeps losing its input (AirPods hopping between the Mac and an iPhone, say) used to be rebuilt,
/// or opened again, on every change: each start and stop of the audio engine ran on the main thread, where it could take
/// a second or more with a Bluetooth device in the middle of switching, and the app's keyboard tap waited on it, so the
/// whole Mac stuttered until the app was quit. Now the warm microphone stops when its input changes and stays off for a
/// moment (long enough for a headset that is connecting to settle), and for longer each time it stops again soon after
/// being opened. One that then runs for a while without trouble starts again from the shortest pause. A dictation
/// opens the microphone as usual meanwhile: only keeping it open in between waits.
public struct WarmMicrophoneBackoff {
    /// How long it stays off after each stop in a row.
    public static let pauses: [TimeInterval] = [2, 10, 30, 120, 300]
    /// A warm microphone that ran this long before it stopped was fine until then: the next pause is the shortest again.
    public static let stableAfter: TimeInterval = 120

    private var stops = 0
    private var startedAt: TimeInterval?
    /// Until when the warm microphone stays off, if it's paused.
    public private(set) var pausedUntil: TimeInterval?

    public init() {}

    /// Whether the warm microphone may be opened now.
    public func mayStart(at now: TimeInterval) -> Bool {
        guard let pausedUntil else { return true }
        return now >= pausedUntil
    }

    /// The warm microphone was opened.
    public mutating func started(at now: TimeInterval) {
        startedAt = now
        pausedUntil = nil
    }

    /// The warm microphone stopped (its input changed, or it couldn't be opened): how long it now stays off.
    @discardableResult
    public mutating func failed(at now: TimeInterval) -> TimeInterval {
        if let startedAt, now - startedAt >= Self.stableAfter { stops = 0 }
        let pause = Self.pauses[min(stops, Self.pauses.count - 1)]
        stops += 1
        startedAt = nil
        pausedUntil = now + pause
        return pause
    }

    /// The choice changed (another input, or the setting turned off and on): earlier failures don't count.
    public mutating func reset() {
        stops = 0
        startedAt = nil
        pausedUntil = nil
    }
}
