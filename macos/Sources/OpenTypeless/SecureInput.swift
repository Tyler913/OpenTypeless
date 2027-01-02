import CoreGraphics
import Foundation
import os
import TypelessCore

/// Whether another app holds Secure Input, for the log and the diagnostics (see `SecureInputWatch`).
enum SecureInput {
    private static let watch = OSAllocatedUnfairLock(initialState: SecureInputWatch())

    /// Any thread but one that events wait for: the window server is asked.
    static func look() {
        let isHeld = isHeldByAnotherApp
        let line = watch.withLock { $0.look(isHeld: isHeld, now: ProcessInfo.processInfo.systemUptime) }
        if let line { AppLog.info("hotkey", line) }
    }

    static var summary: String { watch.withLock { $0.summary(now: ProcessInfo.processInfo.systemUptime) } }

    /// The session's own word for it, which says whose process it is, so that a key typed into this app's own field doesn't
    /// count. Carbon's `IsSecureEventInputEnabled` doesn't say, and isn't for other threads than the main one (its header).
    /// Behind a locked screen it's the login window that holds it, and nobody presses the shortcut.
    private static var isHeldByAnotherApp: Bool {
        guard let session = CGSessionCopyCurrentDictionary() as? [String: Any],
              let holder = (session["kCGSSessionSecureInputPID"] as? NSNumber)?.int32Value else { return false }
        return holder != getpid() && session["CGSSessionScreenIsLocked"] as? Bool != true
            && session["kCGSSessionOnConsoleKey"] as? Bool != false
    }
}
