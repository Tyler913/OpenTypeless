import Foundation
import TypelessCore

/// Keeps copies of the settings in `backups` in the data folder (see `SettingsBackup`): looked at a minute after launch and
/// then hourly, which makes at most one a day, and before an update installs. All of it off the main thread; a copy not made
/// yet at quit is made after the next launch.
@MainActor
enum SettingsBackups {
    nonisolated private static let queue = DispatchQueue(label: "OpenTypeless.SettingsBackups", qos: .utility)
    private static var timer: Timer?

    static func start() {
        guard timer == nil else { return }
        let hourly = Timer(fire: Date(timeIntervalSinceNow: 60), interval: 60 * 60, repeats: true) { _ in
            Task { @MainActor in copy(beforeUpdate: false) }
        }
        hourly.tolerance = 60
        RunLoop.main.add(hourly, forMode: .common)
        timer = hourly
    }

    /// A copy of what's set now, if that's not in the last one. The installer waits for it a moment.
    static func copyBeforeUpdate() -> DispatchWorkItem { copy(beforeUpdate: true) }

    @discardableResult
    private static func copy(beforeUpdate: Bool) -> DispatchWorkItem {
        let version = Updater.shared.currentVersion?.description ?? "dev"
        let work = DispatchWorkItem { write(beforeUpdate: beforeUpdate, version: version) }
        queue.async(execute: work)
        return work
    }

    /// On `queue`. The defaults are safe to read there.
    nonisolated private static func write(beforeUpdate: Bool, version: String) {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.dateFormat = "yyyy-MM-dd-HHmmss"
        do {
            let outcome = try SettingsBackup.copy(to: AppPaths.support.appendingPathComponent("backups", isDirectory: true),
                                                  now: formatter.string(from: Date()), beforeUpdate: beforeUpdate) {
                SettingsFile.export(version: version)
            }
            if case let .copied(name) = outcome { AppLog.info("backup", "settings copied to \(name)\(beforeUpdate ? ", before an update" : "")") }
        } catch {
            // Tried again in an hour.
            let failure = error as NSError
            AppLog.info("backup", "couldn't copy the settings (\(failure.domain) \(failure.code))")
        }
    }
}
