import Foundation

/// The longest recording (General › Maximum recording), at whose end it stops and is transcribed as if the speaker had
/// stopped it. They're told a little before, or a long dictation ends in the middle of a sentence. The same as the Windows
/// `RecordingLimit`; checked against testdata/recording-limit-cases.json.
public enum RecordingLimit {
    /// How long before the end the capsule says so, and for how long, in seconds.
    public static let warning: TimeInterval = 60
    public static let shownFor: TimeInterval = 10

    /// The longest recording for the setting's `minutes`, in seconds.
    public static func seconds(minutes: Int) -> TimeInterval { TimeInterval(max(1, minutes)) * 60 }

    /// When in the recording the capsule says that it ends soon; nil when that would be as it starts.
    public static func warnsAt(minutes: Int) -> TimeInterval? {
        let limit = seconds(minutes: minutes)
        return limit > warning ? limit - warning : nil
    }
}
