import AppKit
import Combine
import Foundation
import SystemConfiguration
import TypelessCore

/// Keeps the vocabulary (with its pairs), snippets, learned terms, modes, app settings and the You page the same on every
/// Mac and PC that points at one folder (WO-76): General › Settings file › Sync folder. Off until a folder is picked.
/// `SyncFolder` does the merge; this reads and writes the folder. It syncs at launch, 2 s after a change here, when the
/// folder changes (a file event on it) and every 5 minutes. A removal waits for its Undo to run out first (WO-78). The
/// file is read and written with file coordination (iCloud Drive), written whole to a temporary file and moved into
/// place, and never written over while it can't be got at (only in the cloud while offline, in use, no permission), however
/// long that lasts. One that was read and is no sync file (it may still be downloading) is left for
/// `SyncFolder.unreadableGrace`, then moved aside, kept, and written again; should it read after all later, it's merged in. What the folder held merged with this Mac's own entries (kept in
/// `sync-state.json`) is the new state, so a file that went missing or was damaged is rebuilt from any computer.
final class FolderSync: ObservableObject {
    static let shared = FolderSync()

    enum Status: Equatable {
        case off
        case syncing
        /// When, and what the last sync that changed something here changed (nil when none did lately).
        case synced(Date, SyncFolder.Changes?)
        /// iCloud Drive hasn't downloaded the file yet.
        case waitingForDownload
        /// The file is there but can't be read; tried again.
        case unreadable
        /// The file is from a newer version of the app.
        case newer
        case failed(String)
    }

    @Published private(set) var status: Status = .off
    /// The versions the last sync's entries keep beside a value that won (WO-86), newest first, without those chosen here
    /// (Use this, Dismiss) that the folder doesn't show as done yet.
    @Published private(set) var kept: [SyncFolder.KeptVersion] = []
    /// Each device's name, by its ID, as the sync file has them (WO-86).
    @Published private(set) var deviceNames: [String: String] = [:]

    private let settings = AppSettings.shared
    private var cancellables = Set<AnyCancellable>()
    private var pending: DispatchWorkItem?
    private var poll: Timer?
    private var watcher: DispatchSourceFileSystemObject?
    private var hold = SyncFolder.DeletionHold()
    private var unreadableSince: Date?
    private var running = false
    private var runAgain = false
    /// A sync is waiting for something other than a settings change (a file event, a removal's Undo), so it runs even
    /// when the settings it syncs haven't changed (WO-82; Windows' `_forced`).
    private var forced = false
    /// Which folder each run read: one that ends after the folder changed is dropped (WO-82).
    private var runs = SyncFolder.Runs()
    /// What this Mac held after the last sync, so a settings change that isn't one of these doesn't read the folder.
    private var lastSnapshot: SyncFolder.Snapshot?
    /// The last changes a sync made here, and when.
    private var lastChanges: (changes: SyncFolder.Changes, at: Date)?
    private var state: SyncFolder.Entries?
    /// The kept versions chosen here, by ID, with the `updatedAt` of the version listed; `dismiss` for a Dismiss, which the
    /// next sync stamps into the state (WO-86). One is done once its version has changed or gone.
    private var chosen: [String: (updatedAt: Int64, dismiss: Bool)] = [:]
    private let queue = DispatchQueue(label: "OpenTypeless.FolderSync", qos: .utility)

    private init() {}

    var folder: URL? {
        settings.syncFolder.isEmpty ? nil : URL(fileURLWithPath: settings.syncFolder, isDirectory: true)
    }

    /// This Mac's ID in the sync file.
    var device: String { settings.syncDevice }

    /// Use this (WO-86): the kept value takes the place of the one here, as a change made here, so it wins on every computer
    /// at the next sync. One this Mac can't hold (its list isn't synced) is dismissed instead.
    func use(_ version: SyncFolder.KeptVersion) {
        // The snapshot's sample list (WO-92: its buttons are drawn enabled) is never acted on.
        if UISnapshots.syncKeptSample != nil {
            AppLog.info("sync", "Use this on the snapshot's sample: nothing done")
            return
        }
        guard folder != nil else { return }
        let snapshot = settings.syncSnapshot()
        guard hasRoom(version) else { return }
        let live = SyncFolder.useKept(version, in: snapshot, platform: AppSettings.syncPlatform)
        guard live != snapshot else {
            dismiss(version)
            return
        }
        chosen[version.id] = (version.updatedAt, false)
        kept.removeAll { $0.id == version.id }
        settings.applySynced(live, over: snapshot)
        schedule()
    }

    /// Whether Use this has room for `version` (WO-199): not for a deleted mode while there are as many as there can be.
    func hasRoom(_ version: SyncFolder.KeptVersion) -> Bool {
        SyncFolder.hasRoom(version, in: SyncFolder.modeItems(settings.syncedModes), limit: settings.syncModeLimit)
    }

    /// Dismiss (WO-86): the kept value goes, here and on every computer at the next sync; the value stays as it is.
    func dismiss(_ version: SyncFolder.KeptVersion) {
        if UISnapshots.syncKeptSample != nil {
            AppLog.info("sync", "Dismiss on the snapshot's sample: nothing done")
            return
        }
        guard folder != nil else { return }
        chosen[version.id] = (version.updatedAt, true)
        kept.removeAll { $0.id == version.id }
        schedule()
    }

    /// The kept versions of `entries`, the choices made on them that are done forgotten, and the others' left out.
    private func refreshKept(_ entries: SyncFolder.Entries) {
        let all = SyncFolder.keptVersions(entries, platform: AppSettings.syncPlatform)
        var listed: [String: Int64] = [:]
        for version in all { listed[version.id] = version.updatedAt }
        chosen = chosen.filter { listed[$0.key] == $0.value.updatedAt }
        kept = all.filter { self.chosen[$0.id] == nil }
    }

    /// Called once, at launch.
    func start() {
        settings.objectWillChange
            .receive(on: RunLoop.main)
            .sink { [weak self] _ in self?.settingsChanged() }
            .store(in: &cancellables)
        restart()
    }

    /// Syncs through `url` from now on, starting afresh: what this Mac has joins what the folder has.
    func choose(_ url: URL) {
        settings.syncFolder = url.standardizedFileURL.path
        resetState()
        restart()
    }

    /// Stops syncing. The file in the folder stays, for the other computers.
    func stopSyncing() {
        settings.syncFolder = ""
        resetState()
        restart()
    }

    private func resetState() {
        state = [:]
        lastSnapshot = nil
        lastChanges = nil
        chosen = [:]
        kept = []
        deviceNames = [:]
        // On the queue the state is saved on, so a save still waiting there can't bring the old folder's state back.
        queue.async { try? FileManager.default.removeItem(at: Self.stateURL) }
    }

    private func restart() {
        // A run still reading the folder from before is dropped when it ends.
        runs.restart()
        forced = false
        watcher?.cancel()
        watcher = nil
        poll?.invalidate()
        poll = nil
        pending?.cancel()
        unreadableSince = nil
        hold = SyncFolder.DeletionHold()
        guard let folder else {
            status = .off
            return
        }
        watch(folder)
        poll = Timer.scheduledTimer(withTimeInterval: SyncFolder.pollInterval, repeats: true) { [weak self] _ in
            self?.syncNow()
        }
        // The folder's own events sync at once; the poll only catches what they missed, so it needn't be on the minute.
        poll?.tolerance = 30
        status = .syncing
        syncNow()
    }

    private func settingsChanged() {
        guard folder != nil else { return }
        schedule(onlyIfChanged: true)
    }

    /// Syncs after the debounce, or after `delay`. `onlyIfChanged`: a settings change; nothing is read when nothing
    /// synced changed.
    /// A forced sync (anything but a settings change) that this replaces still runs: a settings change within the
    /// debounce can't swallow a file event's sync (WO-82).
    private func schedule(after delay: TimeInterval = SyncFolder.debounce, onlyIfChanged: Bool = false) {
        guard folder != nil else { return }
        pending?.cancel()
        if !onlyIfChanged { forced = true }
        let item = DispatchWorkItem { [weak self] in
            guard let self else { return }
            let forced = self.forced
            self.forced = false
            if !forced, let last = self.lastSnapshot, last == self.settings.syncSnapshot() { return }
            self.syncNow()
        }
        pending = item
        DispatchQueue.main.asyncAfter(deadline: .now() + delay, execute: item)
    }

    /// A file event on the folder: something was added, renamed or removed in it.
    private func watch(_ folder: URL) {
        let descriptor = open(folder.path, O_EVTONLY)
        guard descriptor >= 0 else { return }
        let source = DispatchSource.makeFileSystemObjectSource(fileDescriptor: descriptor,
                                                               eventMask: [.write, .rename, .delete, .extend], queue: .main)
        source.setEventHandler { [weak self] in self?.schedule() }
        source.setCancelHandler { close(descriptor) }
        source.resume()
        watcher = source
    }

    /// Syncs now, on the main thread; the folder is read and written off it.
    func syncNow() {
        guard let folder else {
            status = .off
            return
        }
        if running {
            runAgain = true
            return
        }
        let state = loadedState()
        restoreLostModes(state)
        let snapshot = settings.syncSnapshot()
        let now = Date()
        // A Dismiss is a change made here: the entry stamped again without what it kept (WO-86), by the plan, and only if
        // the folder's entry is still the version listed (WO-92), so it never undoes a newer edit from another computer.
        // Passed to every run until that version is gone, so a run already under way when it was made can't lose it.
        let dismissals = chosen.filter { $0.value.dismiss }.mapValues { $0.updatedAt }
        // A removal that can still be undone waits until it can't (WO-78), so an undone one never leaves this Mac.
        let deletions = SyncFolder.localDeletions(snapshot, state: state, platform: AppSettings.syncPlatform)
        if let until = hold.update(deletions, now: now.timeIntervalSince1970, lifetime: UndoableRemovals.lifetime) {
            schedule(after: max(0.5, until - now.timeIntervalSince1970 + 0.5))
            return
        }
        running = true
        let device = settings.syncDevice
        let unreadableSince = self.unreadableSince
        let modeLimit = settings.syncModeLimit
        let ticket = runs.begin(folder.path)
        queue.async { [weak self] in
            let outcome = Self.run(folder: folder, snapshot: snapshot, state: state, device: device, dismissals: dismissals,
                                   modeLimit: modeLimit, unreadableSince: unreadableSince, now: Date())
            DispatchQueue.main.async { self?.finish(outcome, snapshot: snapshot, modeLimit: modeLimit, ticket: ticket) }
        }
    }

    /// Once, at the first sync since 3.23.0: the modes earlier syncs took off the apps' profiles (`SyncFolder.restoringModes`).
    private func restoreLostModes(_ state: SyncFolder.Entries) {
        guard !UserDefaults.standard.bool(forKey: "syncRestoredModes") else { return }
        let snapshot = settings.syncSnapshot()
        let restored = SyncFolder.restoringModes(snapshot, state: state)
        if restored != snapshot { settings.applySynced(restored, over: snapshot) }
        UserDefaults.standard.set(true, forKey: "syncRestoredModes")
    }

    private func finish(_ outcome: Outcome, snapshot: SyncFolder.Snapshot, modeLimit: Int, ticket: SyncFolder.Runs.Ticket) {
        running = false
        guard folder != nil else {
            status = .off
            return
        }
        guard runs.accepts(ticket, folder: folder?.path) else {
            // Read the folder synced before: its entries (tombstones too) aren't this one's. Nothing is kept; this
            // folder is synced afresh.
            runAgain = false
            syncNow()
            return
        }
        unreadableSince = outcome.unreadableSince
        if let plan = outcome.plan {
            // A blank mode made meanwhile takes a place of its own (WO-199).
            if settings.syncSnapshot() == snapshot, settings.syncModeLimit == modeLimit {
                settings.applySynced(plan.live, over: snapshot, joined: plan.joined)
                // Without the vocabulary terms and modes left out for the limit, so they aren't taken for removals next time.
                state = plan.state
                saveState(plan.state)
                refreshKept(plan.state)
                if let names = outcome.deviceNames { deviceNames = names }
                lastSnapshot = settings.syncSnapshot()
                if !plan.changes.isEmpty { lastChanges = (plan.changes, Date()) }
                if let error = outcome.error {
                    status = .failed(error)
                } else {
                    let recent = lastChanges.flatMap { Date().timeIntervalSince($0.at) < 3600 ? $0.changes : nil }
                    status = .synced(Date(), recent)
                }
                if !plan.changes.isEmpty {
                    AppLog.info("sync", "\(plan.changes.added) added, \(plan.changes.updated) updated, \(plan.changes.removed) removed, \(plan.changes.overLimit) over the limit, \(plan.changes.modesOverLimit) modes over theirs")
                }
            } else {
                // Changed here while the folder was read: merged again with the change.
                runAgain = true
            }
        } else {
            status = outcome.status
            if let error = outcome.error { AppLog.info("sync", "not synced: \(error)") }
        }
        if runAgain {
            runAgain = false
            schedule()
        }
    }

    // MARK: Off the main thread

    private struct Outcome {
        var plan: SyncFolder.Plan?
        var status: Status
        var error: String?
        var unreadableSince: Date?
        /// Each device's name, as the file has them now (WO-86).
        var deviceNames: [String: String]? = nil
    }

    /// The name this Mac goes by on the network ("Ada's MacBook Pro"), which the sync file keeps beside its ID so another
    /// computer can say where a kept version came from (WO-86). Nothing else about the Mac goes in.
    private static let computerName: String = (SCDynamicStoreCopyComputerName(nil, nil) as String?) ?? ""

    private static func run(folder: URL, snapshot: SyncFolder.Snapshot, state: SyncFolder.Entries, device: String,
                            dismissals: [String: Int64], modeLimit: Int, unreadableSince: Date?, now: Date) -> Outcome {
        let manager = FileManager.default
        var isFolder: ObjCBool = false
        guard manager.fileExists(atPath: folder.path, isDirectory: &isFolder), isFolder.boolValue else {
            return Outcome(status: .failed(L("找不到这个文件夹。", "The folder isn't there.")), error: "no folder",
                           unreadableSince: unreadableSince)
        }
        let names: [String]
        do {
            names = try manager.contentsOfDirectory(atPath: folder.path)
        } catch {
            return Outcome(status: .failed(error.localizedDescription), error: error.localizedDescription, unreadableSince: unreadableSince)
        }
        let mainURL = folder.appendingPathComponent(SyncFolder.fileName)
        var main: SyncFolder.File?
        var mainState = SyncFolder.FileState.missing
        var copies: [(url: URL, file: SyncFolder.File)] = []
        for name in names {
            let url = folder.appendingPathComponent(name)
            switch SyncFolder.kind(ofFileNamed: name) {
            case .main:
                (main, mainState) = read(url)
            case .conflict, .aside:
                if let file = read(url).file { copies.append((url, file)) }
            case .placeholder:
                // ".OpenTypeless-sync.json.icloud" stands for "OpenTypeless-sync.json": ask iCloud Drive for it.
                let real = folder.appendingPathComponent(String(name.dropFirst().dropLast(".icloud".count)))
                try? manager.startDownloadingUbiquitousItem(at: real)
                if mainState == .missing, real.lastPathComponent.lowercased() == SyncFolder.fileName.lowercased() { mainState = .away }
            case .other:
                break
            }
        }
        // iCloud Drive's own conflict versions of the file.
        let versions = NSFileVersion.unresolvedConflictVersionsOfItem(at: mainURL) ?? []
        var versionEntries: [SyncFolder.Entries] = []
        for version in versions {
            if let file = read(version.url).file { versionEntries.append(file.entries) }
        }
        switch SyncFolder.step(mainState, unreadableFor: unreadableSince.map { now.timeIntervalSince($0) }) {
        case .merge:
            break
        case .waitForDownload:
            return Outcome(status: .waitingForDownload, unreadableSince: nil)
        case .update:
            return Outcome(status: .newer, error: "newer file", unreadableSince: nil)
        case .waitToRead:
            // The grace runs from when it was first read and bad.
            return Outcome(status: .unreadable, error: "\(mainState.rawValue) file",
                           unreadableSince: mainState == .unreadable ? unreadableSince ?? now : nil)
        case .moveAside:
            let aside = folder.appendingPathComponent(SyncFolder.fileName + SyncFolder.asideSuffix + stamp(now))
            do {
                try manager.moveItem(at: mainURL, to: aside)
            } catch {
                return Outcome(status: .unreadable, error: error.localizedDescription, unreadableSince: unreadableSince)
            }
        }
        let remotes = (main.map { [$0.entries] } ?? []) + copies.map { $0.file.entries } + versionEntries
        let milliseconds = Int64((now.timeIntervalSince1970 * 1000).rounded())
        let plan = SyncFolder.plan(snapshot: snapshot, state: state, remotes: remotes, device: device,
                                   platform: AppSettings.syncPlatform, now: milliseconds, dismissals: dismissals, modeLimit: modeLimit)
        // This Mac's name beside its ID (WO-86), written once, or when it's renamed.
        // A newer version's own collections that only a copy has are kept too.
        let known = copies.reduce(into: main?.extra ?? [:]) { $0.merge($1.file.extra) { mine, _ in mine } }
        let extra = SyncFolder.namingDevice(known, device: device, name: computerName)
        let deviceNames = SyncFolder.deviceNames(extra)
        let renamed = deviceNames != SyncFolder.deviceNames(main?.extra ?? [:])
        let needsWrite = (main.map { !SyncFolder.sameEntries($0.entries, plan.entries) } ?? true) || renamed
            || known.count != main?.extra.count
        if needsWrite || !copies.isEmpty || !versions.isEmpty {
            let data = SyncFolder.encode(SyncFolder.File(entries: plan.entries, extra: extra))
            do {
                if needsWrite || main == nil { try write(data, to: mainURL) }
            } catch {
                // Merged here all the same: the next sync writes it.
                return Outcome(plan: plan, status: .failed(error.localizedDescription), error: error.localizedDescription,
                               unreadableSince: nil, deviceNames: SyncFolder.deviceNames(main?.extra ?? [:]))
            }
            // What the copies held is in the file now.
            for copy in copies { try? manager.removeItem(at: copy.url) }
            for version in versions { version.isResolved = true }
            if !versions.isEmpty { try? NSFileVersion.removeOtherVersionsOfItem(at: mainURL) }
        }
        return Outcome(plan: plan, status: .syncing, unreadableSince: nil, deviceNames: deviceNames)
    }

    /// What a file in the folder holds, or why it can't be merged. Off the main thread, as all of this: reading one that's only
    /// in the cloud has it downloaded, and waits for that.
    private static func read(_ url: URL) -> (file: SyncFolder.File?, state: SyncFolder.FileState) {
        var coordination: NSError?
        var data: Data?
        NSFileCoordinator(filePresenter: nil).coordinate(readingItemAt: url, options: [], error: &coordination) { readable in
            data = try? Data(contentsOf: readable)
        }
        guard let data else {
            guard isAway(url) else { return (nil, .unavailable) }
            // Offline, most likely: asked for, so it's here by the time a later sync looks.
            try? FileManager.default.startDownloadingUbiquitousItem(at: url)
            return (nil, .away)
        }
        switch SyncFolder.read(data) {
        case let .success(file): return (file, .readable)
        case .failure(.newer): return (nil, .newer)
        case .failure(.unreadable): return (nil, .unreadable)
        }
    }

    /// Whether what a file holds is only in the cloud: its name and size are here, its contents aren't (iCloud Drive or
    /// another file provider made room). Asking doesn't download it.
    private static func isAway(_ url: URL) -> Bool {
        var info = stat()
        if lstat(url.path, &info) == 0, info.st_flags & UInt32(SF_DATALESS) != 0 { return true }
        return (try? url.resourceValues(forKeys: [.ubiquitousItemDownloadingStatusKey]))?.ubiquitousItemDownloadingStatus == .notDownloaded
    }

    /// Written whole to a temporary file next to it, then swapped in, under file coordination.
    private static func write(_ data: Data, to url: URL) throws {
        var coordination: NSError?
        var failure: Error?
        NSFileCoordinator(filePresenter: nil).coordinate(writingItemAt: url, options: .forReplacing, error: &coordination) { target in
            let manager = FileManager.default
            let temporary = target.deletingLastPathComponent()
                .appendingPathComponent("." + target.lastPathComponent + "." + String(UUID().uuidString.prefix(8)) + ".tmp")
            do {
                try data.write(to: temporary)
                if manager.fileExists(atPath: target.path) {
                    _ = try manager.replaceItemAt(target, withItemAt: temporary)
                } else {
                    try manager.moveItem(at: temporary, to: target)
                }
            } catch {
                try? manager.removeItem(at: temporary)
                failure = error
            }
        }
        if let error = coordination ?? failure { throw error }
    }

    private static func stamp(_ date: Date) -> String {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.dateFormat = "yyyyMMdd-HHmmss"
        return formatter.string(from: date)
    }

    // MARK: This Mac's state

    private static var stateURL: URL { AppPaths.support.appendingPathComponent("sync-state.json") }

    private func loadedState() -> SyncFolder.Entries {
        if let state { return state }
        let url = Self.stateURL
        var loaded: SyncFolder.Entries = [:]
        if let data = try? Data(contentsOf: url) {
            if case let .success(file) = SyncFolder.read(data) {
                loaded = file.entries
            } else {
                // Unreadable: kept aside, and this Mac joins the folder afresh (nothing here is lost).
                SafeFile.moveAside(url)
            }
        }
        state = loaded
        return loaded
    }

    private func saveState(_ entries: SyncFolder.Entries) {
        let data = SyncFolder.encode(SyncFolder.File(entries: entries))
        queue.async { try? data.write(to: Self.stateURL, options: .atomic) }
    }
}
