import Foundation

/// API keys that couldn't be read at launch (something held the file, or its permissions were off for a moment), or couldn't
/// be saved (the disk was full): the app runs on what it has, saves nothing over what it couldn't read, and tries again after
/// each of `delay`'s waits. What was changed meanwhile goes on top of what was saved. Windows reads its settings file again
/// the same way (`LateRead`); here the settings are the system's to keep.
public enum LateRead {
    private static let seconds: [TimeInterval] = [2, 5, 10, 30]

    /// How long to wait before the next try, after `tries` that failed: soon at first, then once a minute.
    public static func delay(after tries: Int) -> TimeInterval {
        seconds.indices.contains(tries) ? seconds[tries] : 60
    }

    /// The saved keys with the changes made while they couldn't be read: each one's new key, "" for one cleared.
    public static func keys(_ saved: [String: String], changes: [String: String]) -> [String: String] {
        saved.merging(changes) { _, changed in changed }.filter { !$0.value.isEmpty }
    }
}
