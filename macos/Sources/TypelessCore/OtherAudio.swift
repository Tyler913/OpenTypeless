import Foundation

/// What happens to other apps' sound while recording (General › While recording › Other audio, WO-61): it plays on,
/// is lowered, the speakers are muted, or what's playing is paused and then resumed. Every choice is undone when the
/// recording stops, however it stops.
public enum OtherAudio: String, CaseIterable, Sendable, Identifiable {
    case keepPlaying = "keep"
    case lower
    case mute
    /// Windows only: macOS gives other apps no public way to see what's playing (see `OutputMute`).
    case pause

    public var id: String { rawValue }

    /// The share of the volume that's left when lowered.
    public static let loweredVolume: Float = 0.3

    /// The choices this platform offers, in menu order.
    public static func choices(canPause: Bool) -> [OtherAudio] {
        canPause ? [.keepPlaying, .lower, .mute, .pause] : [.keepPlaying, .lower, .mute]
    }

    /// The choice saved as the old on/off switch (`muteWhileRecording`, which older versions read and write) and the
    /// choice next to it (`otherAudio`, only this version's). The switch decides whether: off is `.keepPlaying`; on is
    /// the choice, or `.mute` (what the switch always meant) when there is none, it's one this version doesn't know or
    /// it says keep playing (an older version turned the switch on). So a setting from before the menu becomes Mute.
    public static func stored(muteSwitch: Bool, choice: String?) -> OtherAudio {
        guard muteSwitch else { return .keepPlaying }
        guard let known = choice.flatMap(OtherAudio.init(rawValue:)), known != .keepPlaying else { return .mute }
        return known
    }

    /// The old switch's value for this choice, so an older version still silences the sound in some way.
    public var muteSwitch: Bool { self != .keepPlaying }

    /// What's done on this platform: Pause, saved on Windows and read on a Mac (from a settings file), mutes instead.
    public func available(canPause: Bool) -> OtherAudio {
        self == .pause && !canPause ? .mute : self
    }

    /// The volume to lower `volume` (0…1) to.
    public static func lowered(from volume: Float) -> Float {
        max(0, min(1, volume)) * loweredVolume
    }

    /// Whether the volume is still the one it was lowered to, so restoring it won't undo a change the speaker made
    /// meanwhile (the volume keys pressed while recording). `lowered` is what the output read back after lowering, so the
    /// tolerance only covers float rounding: one Windows volume-key step is 0.02.
    public static func isStillLowered(current: Float, lowered: Float) -> Bool {
        abs(current - lowered) < 0.005
    }

    /// Its name in the menu.
    public var title: String {
        switch self {
        case .keepPlaying: return L("继续播放", "Keep playing")
        case .lower: return L("调低音量", "Lower volume")
        case .mute: return L("静音", "Mute")
        case .pause: return L("暂停", "Pause")
        }
    }

    /// The line under the row while it's chosen (WO-184): what its name leaves out, how far it's lowered and what's
    /// paused; nil for the choices whose name says it all.
    public var line: String? {
        switch self {
        case .keepPlaying, .mute: return nil
        case .lower: return L("说话时降到 30%", "To 30% while you speak")
        case .pause: return L("音量弹出框里的应用", "Apps in the volume flyout")
        }
    }
}
