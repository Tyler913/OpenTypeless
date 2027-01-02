import Foundation

/// When an update may install by itself, without a click or a window (4.13). Only with **Install automatically** on, which
/// is off by default: with it off, the app downloads an update and waits for Restart to update, as before.
///
/// An update installs by itself once its release is a day old (a release withdrawn in that day never reaches anyone this
/// way), right after the app opened at login or once nobody has touched the computer for half an hour, and never over a
/// dictation, a question, a file being transcribed or an open window. One that failed twice is left to the user.
/// Windows: `SilentUpdate.cs`; testdata/silent-update-cases.json keeps both the same.
public enum SilentUpdate {
    /// How long a release has been out before it installs by itself.
    public static let minimumAge: TimeInterval = 24 * 3600
    /// How long the keyboard and the mouse have been left alone.
    public static let idleTime: TimeInterval = 30 * 60
    /// How long after the app opened at login an update installs without waiting for that.
    public static let loginWindow: TimeInterval = 3 * 60
    /// How many times one version is tried.
    public static let maxFailures = 2
    /// How long after a silent install started the app that opens again keeps quiet. Later, the user opened it.
    public static let quietRelaunch: TimeInterval = 10 * 60

    public enum Decision: String, Sendable {
        case install
        /// The switch is off.
        case off
        /// It failed twice: only Restart to update installs it now.
        case failed
        /// Its release isn't a day old, or GitHub didn't say when it was published.
        case tooNew
        /// A dictation, a question or a file being transcribed.
        case busy
        case windowOpen
        /// Someone is at the computer.
        case inUse
    }

    /// `sinceLogin`: how long ago the app opened at login, nil when it was opened some other way.
    public static func decide(enabled: Bool, publishedAt: Date?, now: Date, failures: Int, busy: Bool, windowOpen: Bool,
                              idle: TimeInterval, sinceLogin: TimeInterval?) -> Decision {
        guard enabled else { return .off }
        guard failures < maxFailures else { return .failed }
        guard isOldEnough(publishedAt, now: now) else { return .tooNew }
        guard !busy else { return .busy }
        guard !windowOpen else { return .windowOpen }
        if let sinceLogin, sinceLogin <= loginWindow { return .install }
        return idle >= idleTime ? .install : .inUse
    }

    static func isOldEnough(_ publishedAt: Date?, now: Date) -> Bool {
        publishedAt.map { now.timeIntervalSince($0) >= minimumAge } ?? false
    }

    /// The update an automatic check goes for with the switch on: the newest that is a day old, so a project that releases
    /// every day doesn't put the install off for ever; or else the newest there is, which waits for its day. Not the version
    /// the user skipped, nor, by itself, one older than that; nor one of `without` (`UpdateCheck.newest`).
    public static func pick(in releases: [GitHubRelease], platform: String, current: AppVersion, skipped: AppVersion?,
                            now: Date, without: Set<String> = []) -> AvailableUpdate? {
        let old = releases.filter { isOldEnough($0.publishedAt, now: now) }
        let from = max(current, skipped ?? current)
        if let update = UpdateCheck.newest(in: old, platform: platform, current: from, without: without) { return update }
        let newest = UpdateCheck.newest(in: releases, platform: platform, current: current, without: without)
        return newest?.version == skipped ? nil : newest
    }

    /// How often installing a version by itself failed, as it's saved: `4.13.0:1`.
    public static func failures(stored: String, of version: AppVersion) -> Int {
        let parts = stored.split(separator: ":", omittingEmptySubsequences: false)
        guard parts.count == 2, AppVersion(String(parts[0])) == version, let count = Int(parts[1]), count > 0 else { return 0 }
        return count
    }

    /// What's saved after one more failure. Another version starts over.
    public static func addingFailure(stored: String, of version: AppVersion) -> String {
        "\(version):\(failures(stored: stored, of: version) + 1)"
    }
}
