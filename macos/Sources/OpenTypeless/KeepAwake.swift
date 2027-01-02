import Foundation
import TypelessCore

/// Keeps the Mac, and while recording its display, from going to sleep on its own. A long hands-free dictation touches no
/// key: the display slept, the Mac locked, and the recording was dropped or its text not pasted. While the text is on its
/// way only the Mac stays awake. Follows the session's phase, so every way a dictation ends lets go of it.
@MainActor
final class KeepAwake {
    private var activity: NSObjectProtocol?

    func follow(_ phase: DictationSession.Phase) {
        let options: ProcessInfo.ActivityOptions?
        switch phase {
        case .idle: options = nil
        case .recording: options = [.userInitiated, .idleDisplaySleepDisabled]
        case .processing: options = .userInitiated
        }
        // The new one first, so the Mac is never free to sleep in between.
        let next = options.map { ProcessInfo.processInfo.beginActivity(options: $0, reason: "Dictating") }
        if let activity { ProcessInfo.processInfo.endActivity(activity) }
        activity = next
    }
}
