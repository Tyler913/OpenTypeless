import AppKit
import Foundation
import TypelessCore

/// `app.log` in the data folder, always on (docs/DESIGN.md §Diagnostics): one line per event, written off the main
/// thread, never throwing, moved to `app.1.log` at 1 MB. Only names, IDs, numbers, states and error kinds go in, never
/// anything dictated, typed, selected or copied, nor a key, a window title or a file name; every line is redacted on
/// top of that (see `Diagnostics.logLine`). The unified-log `Logger` calls stay as they were, at debug level.
///
/// Also the unclean-exit marker: a `running` file written at launch and removed on a normal quit. Found at the next
/// launch, it means that run ended some other way: it is kept as `unclean-exit` for the Updates section's footer and the
/// report until diagnostics are copied or 7 days pass.
enum AppLog {
    private static let queue = DispatchQueue(label: "local.opentypeless.app.log", qos: .utility)

    static var fileURL: URL { AppPaths.support.appendingPathComponent("app.log") }
    private static var oldURL: URL { AppPaths.support.appendingPathComponent("app.1.log") }
    private static var runningURL: URL { AppPaths.support.appendingPathComponent("running") }
    private static var uncleanURL: URL { AppPaths.support.appendingPathComponent("unclean-exit") }

    /// Set by the app delegate: shows the capsule's "Copied" after the report goes on the clipboard.
    @MainActor static var showCopied: (() -> Void)?

    static var nowMilliseconds: Int64 { Int64((Date().timeIntervalSince1970 * 1000).rounded(.down)) }

    /// One event. Only ever pass names, IDs, numbers, states and `kind(of:)`, never text the user wrote or said.
    static func info(_ category: String, _ message: String) {
        let ms = nowMilliseconds
        queue.async { append(Diagnostics.logLine(epochMilliseconds: ms, category: category, message: message)) }
    }

    /// What went wrong, without the error's message: `http 429`, `timeout`, `offline (noConnection)`.
    static func kind(of error: Error) -> String {
        switch APIError.from(error) {
        case let .http(status, _): return "http \(status)"
        case .network: return "network"
        case let .offline(failure, _): return "offline (\(failure.rawValue))"
        case .timeout: return "timeout"
        case .badResponse: return "bad response"
        case .cancelled: return "cancelled"
        case .missingAPIKey: return "no key"
        case .unavailable: return "unavailable on this Mac"
        case .recognition: return "on-device recognition"
        }
    }

    private static func append(_ line: String) {
        let data = Data((line + "\n").utf8)
        let manager = FileManager.default
        let url = fileURL
        let size = ((try? manager.attributesOfItem(atPath: url.path))?[.size] as? NSNumber)?.intValue ?? 0
        if size > 0, size + data.count > Diagnostics.maxLogBytes {
            try? manager.removeItem(at: oldURL)
            try? manager.moveItem(at: url, to: oldURL)
        }
        guard let handle = FileHandle(forWritingAtPath: url.path) else {
            manager.createFile(atPath: url.path, contents: data, attributes: [.posixPermissions: 0o600])
            return
        }
        defer { try? handle.close() }
        do {
            try handle.seekToEnd()
            try handle.write(contentsOf: data)
        } catch {
            // A full disk or a folder gone: the log is best effort.
        }
    }

    /// `app.1.log` and `app.log`'s lines, oldest first, once every line logged so far is written.
    static func lines() -> [String] {
        queue.sync {
            [oldURL, fileURL].flatMap { url -> [String] in
                guard let text = try? String(contentsOf: url, encoding: .utf8) else { return [] }
                return text.split(separator: "\n").map(String.init)
            }
        }
    }

    // MARK: - Launch and quit

    /// At launch: a `running` marker left by the previous run means it didn't quit normally; then this run's marker.
    @MainActor static func launched() {
        if let text = try? String(contentsOf: runningURL, encoding: .utf8), var exit = Diagnostics.parseMarker(text) {
            if exit.detail == nil, let report = newestCrashReport(since: exit.epochMilliseconds) {
                exit = Diagnostics.UncleanExit(epochMilliseconds: report.time, detail: report.name)
            }
            try? Diagnostics.markerText(exit).write(to: uncleanURL, atomically: true, encoding: .utf8)
            info("app", "quit unexpectedly: \(Diagnostics.timestamp(epochMilliseconds: exit.epochMilliseconds))"
                 + (exit.detail.map { ", " + $0 } ?? ""))
        }
        try? Diagnostics.markerText(.init(epochMilliseconds: nowMilliseconds)).write(to: runningURL, atomically: true, encoding: .utf8)
        let bundle = Bundle.main.infoDictionary
        let version = ProcessInfo.processInfo.operatingSystemVersion
        info("app", "launch \(bundle?["CFBundleShortVersionString"] as? String ?? "dev") (\(bundle?["CFBundleVersion"] as? String ?? "-")), "
                  + "macOS \(version.majorVersion).\(version.minorVersion).\(version.patchVersion), \(architecture)")
        DiagnosticsState.shared.refresh()
    }

    /// A normal quit: the last line is written before the marker goes.
    static func quit() {
        let line = Diagnostics.logLine(epochMilliseconds: nowMilliseconds, category: "app", message: "quit")
        queue.sync { append(line) }
        try? FileManager.default.removeItem(at: runningURL)
    }

    static var architecture: String {
        #if arch(arm64)
        return "arm64"
        #else
        return "x86_64"
        #endif
    }

    /// The newest `OpenTypeless-*.ips` in ~/Library/Logs/DiagnosticReports written since `ms`: its name only, never read.
    private static func newestCrashReport(since ms: Int64) -> (name: String, time: Int64)? {
        let folder = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Logs/DiagnosticReports")
        let urls = (try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: [.contentModificationDateKey])) ?? []
        return urls.compactMap { url -> (name: String, time: Int64)? in
            let name = url.lastPathComponent
            guard name.hasPrefix("OpenTypeless-"), url.pathExtension == "ips",
                  let date = (try? url.resourceValues(forKeys: [.contentModificationDateKey]))?.contentModificationDate else { return nil }
            let time = Int64((date.timeIntervalSince1970 * 1000).rounded(.down))
            return time >= ms ? (name, time) : nil
        }
        .max { $0.time < $1.time }
    }

    // MARK: - The unclean exit and the report

    /// The last unclean exit, while it is still shown.
    static func uncleanExit() -> Diagnostics.UncleanExit? {
        guard let text = try? String(contentsOf: uncleanURL, encoding: .utf8), let exit = Diagnostics.parseMarker(text) else { return nil }
        guard Diagnostics.uncleanExitVisible(exit, nowMilliseconds: nowMilliseconds) else {
            try? FileManager.default.removeItem(at: uncleanURL)
            return nil
        }
        return exit
    }

    fileprivate static func forgetUncleanExit() {
        try? FileManager.default.removeItem(at: uncleanURL)
    }

    /// The Copy diagnostics report: settings by name, whether each key is set (never the key), permissions, the newest
    /// dictations' status and timings (never their text), and the end of `app.log`.
    @MainActor static func report() -> String {
        let settings = AppSettings.shared
        let bundle = Bundle.main.infoDictionary
        let version = ProcessInfo.processInfo.operatingSystemVersion
        var input = Diagnostics.Input()
        input.generated = Diagnostics.timestamp(epochMilliseconds: nowMilliseconds)
        input.appVersion = bundle?["CFBundleShortVersionString"] as? String ?? "dev"
        input.build = bundle?["CFBundleVersion"] as? String ?? ""
        input.os = "macOS \(version.majorVersion).\(version.minorVersion).\(version.patchVersion)"
        input.architecture = architecture
        input.uiLanguage = AppLanguage.resolved.rawValue
        input.speechEngine = settings.speechEngine.rawValue
        input.sttProvider = settings.sttProvider.rawValue
        input.sttModel = settings.sttModel
        input.sttKeySet = !settings.apiKey(for: settings.sttProvider).isEmpty
        input.cleanupEnabled = settings.polishEnabled
        input.cleanupProvider = settings.polishProvider.rawValue
        input.cleanupModel = settings.polishModel
        input.cleanupKeySet = !settings.apiKey(for: settings.polishProvider).isEmpty
        input.hotkey = settings.hotkey.displayName
        input.permissions = [
            Diagnostics.Permission(name: "microphone", state: Permissions.microphoneGranted ? "granted" : "not granted"),
            Diagnostics.Permission(name: "accessibility", state: Permissions.accessibilityGranted ? "granted" : "not granted"),
        ]
        input.uncleanExit = uncleanExit()
        input.dictations = HistoryStore.shared.records.prefix(Diagnostics.reportDictations).map { record in
            Diagnostics.Dictation(
                id: record.id, status: record.status.rawValue, duration: record.duration,
                transcription: record.timing?.transcription, transcriptionBackupChunks: record.timing?.transcriptionBackupChunks,
                polishFirstToken: record.timing?.polishFirstToken, polish: record.timing?.polish,
                polishModel: record.timing?.polishModel, usedBackup: record.timing?.usedBackup == true,
                delivered: record.timing?.delivered, delivery: record.timing?.delivery,
                errorKind: Diagnostics.errorKind(record.error))
        }
        input.log = lines()
        input.home = NSHomeDirectory()
        return Diagnostics.report(input)
    }
}

/// What the Updates section shows of diagnostics: the unclean exit, until the report is copied.
@MainActor final class DiagnosticsState: ObservableObject {
    static let shared = DiagnosticsState()

    /// When the app last quit unexpectedly, while that is still shown.
    @Published private(set) var uncleanExit: Date?

    func refresh() {
        uncleanExit = AppLog.uncleanExit().map { Date(timeIntervalSince1970: TimeInterval($0.epochMilliseconds) / 1000) }
    }

    /// Puts the report on the clipboard; the capsule says "Copied", and the unclean exit has been reported.
    func copyReport() {
        let report = AppLog.report()
        TextInserter.copyToClipboard(report)
        AppLog.info("app", "diagnostics copied")
        AppLog.forgetUncleanExit()
        refresh()
        AppLog.showCopied?()
    }

    func showLog() {
        NSWorkspace.shared.activateFileViewerSelecting([AppLog.fileURL])
    }
}
