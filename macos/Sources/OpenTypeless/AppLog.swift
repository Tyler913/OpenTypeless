import AppKit
import Foundation
import TypelessCore

/// The app's log, always on (docs/DESIGN.md §Diagnostics): a file a day in the data folder's `logs` folder
/// (`logs/app-2026-12-19.log`, named for the local day), kept 7 days, one line per event, written off the main thread on
/// a queue of its own (so a hung main thread can still be written about), never throwing. A day's file stops at 5 MB with
/// one line saying so, so a runaway loop can't fill the disk. Only names, IDs, numbers, states and error kinds go in,
/// never anything dictated, typed, selected or copied, nor a key, a window title or a file name; every line is redacted
/// on top of that (see `Diagnostics.logLine`). The unified-log `Logger` calls stay as they were, at debug level.
///
/// Also the unclean-exit marker: a `running` file written at launch and removed on a normal quit, its "last responsive"
/// time refreshed while the main thread answers `StallWatch`'s pings. Found at the next launch, it means that run ended
/// some other way: it is kept as `unclean-exit` for the Updates section's footer and the report until diagnostics are
/// copied or 7 days pass.
///
/// And the main thread's breadcrumb (`step`, `during`): what it is doing now, which the hang watch names when the main
/// thread stops answering.
enum AppLog {
    private static let queue = DispatchQueue(label: "local.opentypeless.app.log", qos: .utility)

    /// The folder of daily files; Show log reveals today's file in it.
    static var folderURL: URL { AppPaths.support.appendingPathComponent(Diagnostics.logFolder, isDirectory: true) }
    /// Today's file (by the local day), the one being written.
    static var fileURL: URL { folderURL.appendingPathComponent(Diagnostics.logFileName(day: day(nowMilliseconds))) }
    private static var runningURL: URL { AppPaths.support.appendingPathComponent("running") }
    private static var uncleanURL: URL { AppPaths.support.appendingPathComponent("unclean-exit") }

    /// Set by the app delegate: shows the capsule's "Copied" after the report goes on the clipboard.
    @MainActor static var showCopied: (() -> Void)?

    static var nowMilliseconds: Int64 { Int64((Date().timeIntervalSince1970 * 1000).rounded(.down)) }

    /// The local day of `ms`, with the offset (summer time included) of that moment.
    private static func day(_ ms: Int64) -> String {
        let offset = TimeZone.current.secondsFromGMT(for: Date(timeIntervalSince1970: TimeInterval(ms) / 1000))
        return Diagnostics.logDay(epochMilliseconds: ms, utcOffsetSeconds: offset)
    }

    /// One event. Only ever pass names, IDs, numbers, states and `kind(of:)`, never text the user wrote or said. Any
    /// thread; never waits for the main thread.
    static func info(_ category: String, _ message: String) {
        let ms = nowMilliseconds
        queue.async { append(Diagnostics.logLine(epochMilliseconds: ms, category: category, message: message), at: ms) }
    }

    // MARK: - Breadcrumbs

    /// What the main thread is doing now, with when it started (system uptime), for the hang watch. Behind a lock: set on
    /// the main thread, read on the watch's queue.
    private final class Breadcrumb: @unchecked Sendable {
        private let lock = NSLock()
        private var current: (name: String, since: TimeInterval)?

        func swap(_ name: String?) -> (name: String, since: TimeInterval)? {
            lock.withLock {
                let previous = current
                current = name.map { ($0, ProcessInfo.processInfo.systemUptime) }
                return previous
            }
        }

        func restore(_ previous: (name: String, since: TimeInterval)?) { lock.withLock { current = previous } }

        var value: (name: String, since: TimeInterval)? { lock.withLock { current } }
    }

    private static let breadcrumb = Breadcrumb()

    /// Marks what the main thread does from now on (`"audio.start"`, `"paste"`), or that it's done (`nil`), so that if it
    /// stops answering, the hang watch's "[perf] main thread not responding for 10 s (doing: audio.start for 12 s)" says
    /// where. A short dotted name, never text, a title or a file name. Cheap (a lock): fine around anything that might
    /// block, not inside per-key loops. Meant for the main thread; across an `await` the step stays set while the main
    /// thread runs other work, so mark the synchronous stretch (or use `during`).
    static func step(_ name: String?) {
        _ = breadcrumb.swap(name)
    }

    /// Runs `body` with `name` as the main thread's step, then puts back the step there was before (so they nest).
    @discardableResult
    static func during<T>(_ name: String, _ body: () throws -> T) rethrows -> T {
        let previous = breadcrumb.swap(name)
        defer { breadcrumb.restore(previous) }
        return try body()
    }

    /// The main thread's step now and for how long (seconds), for the hang watch; nil when none is marked.
    static var currentStep: (name: String, seconds: TimeInterval)? {
        breadcrumb.value.map { ($0.name, ProcessInfo.processInfo.systemUptime - $0.since) }
    }

    /// What went wrong, without the error's message: `http 429`, `timeout`, `offline (noConnection)`.
    static func kind(of error: Error) -> String {
        APIError.from(error).logKind
    }

    // MARK: - Writing (on `queue` only)

    /// The day `currentSize` and `fullNoted` are for, nil before the first line.
    nonisolated(unsafe) private static var currentDay: String?
    nonisolated(unsafe) private static var currentSize = 0
    /// The day's file reached the cap and said so: nothing more is written to it.
    nonisolated(unsafe) private static var fullNoted = false
    /// The `running` marker as written last, so the heartbeat keeps its launch time.
    nonisolated(unsafe) private static var marker: Diagnostics.UncleanExit?

    private static func append(_ line: String, at ms: Int64) {
        let manager = FileManager.default
        let today = day(ms)
        if today != currentDay {
            // The first line of a day (or of this run): yesterday's files past the 7 days go.
            prepareFolder()
            currentDay = today
            let url = folderURL.appendingPathComponent(Diagnostics.logFileName(day: today))
            currentSize = ((try? manager.attributesOfItem(atPath: url.path))?[.size] as? NSNumber)?.intValue ?? 0
            fullNoted = false
        }
        let data = Data((line + "\n").utf8)
        switch Diagnostics.logWrite(fileBytes: currentSize, lineBytes: data.count, noted: fullNoted) {
        case .nothing:
            return
        case .line:
            write(data, day: today)
        case .fullNote:
            fullNoted = true
            let note = Diagnostics.logLine(epochMilliseconds: ms, category: "app", message: Diagnostics.logFullMessage)
            write(Data((note + "\n").utf8), day: today)
        }
    }

    private static func write(_ data: Data, day: String) {
        let manager = FileManager.default
        let url = folderURL.appendingPathComponent(Diagnostics.logFileName(day: day))
        currentSize += data.count
        guard let handle = FileHandle(forWritingAtPath: url.path) else {
            if !manager.createFile(atPath: url.path, contents: data, attributes: [.posixPermissions: 0o600]) {
                // The folder went away meanwhile.
                try? manager.createDirectory(at: folderURL, withIntermediateDirectories: true)
                manager.createFile(atPath: url.path, contents: data, attributes: [.posixPermissions: 0o600])
            }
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

    /// Makes the `logs` folder; the first time, moves the single `app.log` (and `app.1.log`) of earlier versions into it
    /// as the file of the day it was last written, so their lines go into the report and age out with the rest. Then
    /// deletes the daily files older than 7 days.
    private static func prepareFolder() {
        let manager = FileManager.default
        let folder = folderURL
        if !manager.fileExists(atPath: folder.path) {
            try? manager.createDirectory(at: folder, withIntermediateDirectories: true)
            let support = AppPaths.support
            let old = [support.appendingPathComponent("app.1.log"), support.appendingPathComponent("app.log")]
                .filter { manager.fileExists(atPath: $0.path) }
            if let newest = old.last {
                let written = (try? newest.resourceValues(forKeys: [.contentModificationDateKey]))?.contentModificationDate ?? Date()
                let name = Diagnostics.logFileName(day: day(Int64(written.timeIntervalSince1970 * 1000)))
                var joined = Data()
                for url in old { joined.append((try? Data(contentsOf: url)) ?? Data()) }
                if manager.createFile(atPath: folder.appendingPathComponent(name).path, contents: joined,
                                      attributes: [.posixPermissions: 0o600]) {
                    old.forEach { try? manager.removeItem(at: $0) }
                }
            }
        }
        let names = (try? manager.contentsOfDirectory(atPath: folder.path)) ?? []
        let now = nowMilliseconds
        let offset = TimeZone.current.secondsFromGMT(for: Date(timeIntervalSince1970: TimeInterval(now) / 1000))
        for name in Diagnostics.expiredLogFiles(names, nowMilliseconds: now, utcOffsetSeconds: offset) {
            try? manager.removeItem(at: folder.appendingPathComponent(name))
        }
    }

    /// The log's last `count` lines across the daily files, oldest first, once every line logged so far is written. Reads
    /// from today's file back only as far as it needs.
    static func lines(last count: Int = Diagnostics.reportLogLines) -> [String] {
        queue.sync {
            let names = ((try? FileManager.default.contentsOfDirectory(atPath: folderURL.path)) ?? [])
                .filter { Diagnostics.logDay(fileName: $0) != nil }
                .sorted(by: >)
            var tail: [String] = []
            for name in names where tail.count < count {
                guard let text = try? String(contentsOf: folderURL.appendingPathComponent(name), encoding: .utf8) else { continue }
                tail = text.split(separator: "\n").map(String.init) + tail
            }
            return Array(tail.suffix(count))
        }
    }

    // MARK: - Launch and quit

    /// At launch: a `running` marker left by the previous run means it didn't quit normally; then this run's marker.
    @MainActor static func launched() {
        if let text = try? String(contentsOf: runningURL, encoding: .utf8), var exit = Diagnostics.parseMarker(text) {
            if exit.detail == nil, let report = newestCrashReport(since: exit.epochMilliseconds) {
                // A crash: its report names it, and its time is when that run was last alive.
                exit.detail = report.name
                exit.lastResponsive = max(exit.lastResponsive ?? report.time, report.time)
            }
            try? Diagnostics.markerText(exit).write(to: uncleanURL, atomically: true, encoding: .utf8)
            info("app", "quit unexpectedly: " + Diagnostics.uncleanExitSummary(exit))
        }
        let launch = Diagnostics.UncleanExit(epochMilliseconds: nowMilliseconds)
        queue.sync {
            marker = launch
            try? Diagnostics.markerText(launch).write(to: runningURL, atomically: true, encoding: .utf8)
        }
        let bundle = Bundle.main.infoDictionary
        let version = ProcessInfo.processInfo.operatingSystemVersion
        info("app", "launch \(bundle?["CFBundleShortVersionString"] as? String ?? "dev") (\(bundle?["CFBundleVersion"] as? String ?? "-")), "
                  + "macOS \(version.majorVersion).\(version.minorVersion).\(version.patchVersion), \(architecture)")
        DiagnosticsState.shared.refresh()
    }

    /// The main thread answered (from `StallWatch`, on its queue, at most every 30 s): the marker's "last responsive" time
    /// moves on, so a force-quit after a hang says when the hang began rather than when the app was launched. Written on
    /// the log's queue; never touches the main thread.
    static func responsive() {
        let ms = nowMilliseconds
        queue.async {
            guard var current = marker else { return }
            current.lastResponsive = ms
            marker = current
            try? Diagnostics.markerText(current).write(to: runningURL, atomically: true, encoding: .utf8)
        }
    }

    /// A normal quit: the last line is written before the marker goes.
    static func quit() {
        let ms = nowMilliseconds
        let line = Diagnostics.logLine(epochMilliseconds: ms, category: "app", message: "quit")
        queue.sync {
            append(line, at: ms)
            marker = nil
            try? FileManager.default.removeItem(at: runningURL)
        }
    }

    static var architecture: String {
        #if arch(arm64)
        return "arm64"
        #else
        return "x86_64"
        #endif
    }

    /// The newest `OpenTypeless-*.ips` written since `ms`: its name only, not read at launch.
    private static func newestCrashReport(since ms: Int64) -> (name: String, time: Int64)? {
        crashReports(since: ms).first.map { ($0.url.lastPathComponent, $0.time) }
    }

    /// Those in ~/Library/Logs/DiagnosticReports written since `ms`, newest first.
    private static func crashReports(since ms: Int64) -> [(url: URL, time: Int64)] {
        let folder = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Logs/DiagnosticReports")
        let urls = (try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: [.contentModificationDateKey])) ?? []
        return urls.compactMap { url -> (url: URL, time: Int64)? in
            guard url.lastPathComponent.hasPrefix("OpenTypeless-"), url.pathExtension == "ips",
                  let date = (try? url.resourceValues(forKeys: [.contentModificationDateKey]))?.contentModificationDate else { return nil }
            let time = Int64((date.timeIntervalSince1970 * 1000).rounded(.down))
            return time >= ms ? (url, time) : nil
        }
        .sorted { $0.time > $1.time }
    }

    /// The last crash of the last 30 days, read from the app's own newest report (see `CrashReport`) as the diagnostics are
    /// copied; from the one before where the newest can't be read.
    private static func lastCrash() -> Diagnostics.Crash? {
        for report in crashReports(since: nowMilliseconds - 30 * 86_400_000).prefix(3) {
            guard let size = (try? report.url.resourceValues(forKeys: [.fileSizeKey]))?.fileSize, size <= CrashReport.maxBytes,
                  let data = try? Data(contentsOf: report.url),
                  var crash = CrashReport.parse(data, process: "OpenTypeless") else { continue }
            crash.epochMilliseconds = report.time
            return crash
        }
        return nil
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
    /// dictations' status and timings (never their text), and the end of the log (the last 400 lines, across days).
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
        input.retiringModels = PriceStore.shared.retiringModels
        input.hotkey = settings.hotkey.displayName
        input.permissions = Permissions.summary
        input.secureInput = SecureInput.summary
        input.uncleanExit = uncleanExit()
        input.crash = lastCrash()
        input.reliability = reliability()
        input.historyKept = settings.historyRetention.rawValue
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

    /// How dictations went lately; empty until all of History is read.
    @MainActor private static func reliability() -> [Reliability.Figures] {
        guard HistoryStore.shared.isLoaded else { return [] }
        let now = nowMilliseconds, oldest = Reliability.oldest(nowMilliseconds: now)
        let entries = HistoryStore.shared.records.lazy.compactMap { record -> Reliability.Entry? in
            let ms = Int64((record.date.timeIntervalSince1970 * 1000).rounded(.down))
            guard ms > oldest else { return nil }
            return Reliability.Entry(
                epochMilliseconds: ms, kind: record.kind, status: record.status.rawValue, hasText: !record.outputText.isEmpty,
                cause: record.failure?.cause, errorKind: record.status == .failed ? Diagnostics.errorKind(record.error) : nil,
                delivery: record.timing?.delivery, wait: record.timing?.delivered, rerun: record.timing?.rerun)
        }
        return Reliability.figures(entries, nowMilliseconds: now)
    }
}

/// What the Updates section shows of diagnostics: the unclean exit, until the report is copied.
@MainActor final class DiagnosticsState: ObservableObject {
    static let shared = DiagnosticsState()

    /// When the app last quit unexpectedly, while that is still shown.
    @Published private(set) var uncleanExit: Date?

    func refresh() {
        uncleanExit = AppLog.uncleanExit().map { Date(timeIntervalSince1970: TimeInterval($0.endedAround) / 1000) }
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

    /// Reveals today's file in the `logs` folder (writing a line first if today has none yet, so there's a file to show).
    func showLog() {
        if !FileManager.default.fileExists(atPath: AppLog.fileURL.path) {
            AppLog.info("app", "log shown")
            _ = AppLog.lines(last: 0)
        }
        NSWorkspace.shared.activateFileViewerSelecting([AppLog.fileURL])
    }
}
