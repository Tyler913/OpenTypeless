import Foundation

/// Secure Input (what a password field turns on) held by another app: no key listener hears the keyboard meanwhile, so the
/// shortcut is dead for no reason anyone can see. An app that forgets to let go of it leaves it so for hours. Looked at
/// every few seconds with the event taps (`HotkeyTaps`), and kept to times and counts: which app it was isn't asked. Windows
/// has nothing like it.
public struct SecureInputWatch: Sendable {
    /// Held for less than this it isn't mentioned: a password typed is no fault, and would fill the log.
    public static let shortest: TimeInterval = 2.5

    /// Since when it's held, as first seen; nil while it isn't.
    private var since: TimeInterval?
    private var isSaid = false
    /// How often it was held for a while since the launch, and how long in all, without the time still running.
    private var times = 0
    private var seconds: TimeInterval = 0

    public init() {}

    /// A look at `now` (the system's uptime, which doesn't count sleep). The line for the log, when there's something to say.
    public mutating func look(isHeld: Bool, now: TimeInterval) -> String? {
        guard isHeld else {
            defer {
                since = nil
                isSaid = false
            }
            guard let since, isSaid else { return nil }
            seconds += now - since
            return "another app let go of Secure Input after " + Self.whole(now - since) + " s"
        }
        guard let since else {
            self.since = now
            return nil
        }
        guard !isSaid, now - since >= Self.shortest else { return nil }
        isSaid = true
        times += 1
        return "another app holds Secure Input: keys may not reach the shortcut"
    }

    /// What the report says of it: `not held now, 2 times since launch (75 s in all)`.
    public func summary(now: TimeInterval) -> String {
        let running = since.flatMap { isSaid ? now - $0 : nil }
        let state = running.map { "held by another app for " + Self.whole($0) + " s now" } ?? "not held now"
        guard times > 0 else { return state }
        return state + ", " + String(times) + (times == 1 ? " time" : " times") + " since launch ("
            + Self.whole(seconds + (running ?? 0)) + " s in all)"
    }

    private static func whole(_ seconds: TimeInterval) -> String { String(Int(max(0, seconds).rounded())) }
}
