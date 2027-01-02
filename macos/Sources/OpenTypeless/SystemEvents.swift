import AppKit

/// Writes the Mac's sleep, wake, screen lock and unlock, and fast user switching into the log (docs/DESIGN.md
/// §Diagnostics): a hang or a dead hotkey right after a wake is a pattern worth seeing. One line each, the event's name
/// only (what a lock or a switched user does to a dictation is `SessionController.systemLocked`'s). The hotkey's tap is checked again after a wake or an unlock (`HotkeyMonitor.checkTap`), since macOS may have
/// turned it off meanwhile without telling it.
@MainActor
enum SystemEvents {
    private static var observers: [NSObjectProtocol] = []

    static func start() {
        guard observers.isEmpty, !CommandLine.arguments.contains("--snapshot-ui") else { return }
        let workspace = NSWorkspace.shared.notificationCenter
        let events: [(Notification.Name, String)] = [
            (NSWorkspace.willSleepNotification, "sleep"),
            (NSWorkspace.didWakeNotification, "wake"),
            (NSWorkspace.screensDidSleepNotification, "screens sleep"),
            (NSWorkspace.screensDidWakeNotification, "screens wake"),
            (NSWorkspace.sessionDidResignActiveNotification, "session inactive (user switched)"),
            (NSWorkspace.sessionDidBecomeActiveNotification, "session active"),
        ]
        for (name, label) in events {
            observers.append(workspace.addObserver(forName: name, object: nil, queue: .main) { _ in
                AppLog.info("system", label)
                if label == "wake" || label == "session active" {
                    HotkeyMonitor.shared.checkTap(reason: label)
                }
            })
        }
        // The lock screen has no NSWorkspace notification; these distributed ones are what the system posts.
        let distributed = DistributedNotificationCenter.default()
        observers.append(distributed.addObserver(forName: Notification.Name("com.apple.screenIsLocked"), object: nil,
                                                 queue: .main) { _ in AppLog.info("system", "screen locked") })
        observers.append(distributed.addObserver(forName: Notification.Name("com.apple.screenIsUnlocked"), object: nil,
                                                 queue: .main) { _ in
            AppLog.info("system", "screen unlocked")
            HotkeyMonitor.shared.checkTap(reason: "unlock")
        })
        // An app was let in or out under Accessibility: should it be this one, out, its taps mustn't wait for the next look,
        // with the keyboard held up meanwhile. Posted around the change, so looked at now and a moment later.
        observers.append(distributed.addObserver(forName: Notification.Name("com.apple.accessibility.api"), object: nil,
                                                 queue: .main) { _ in
            for delay in [0, 0.3, 1] {
                DispatchQueue.main.asyncAfter(deadline: .now() + delay) {
                    HotkeyMonitor.shared.checkTap(reason: "a change under Accessibility")
                }
            }
        })
    }
}
