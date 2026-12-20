import AppKit
import Combine
import Foundation
import TypelessCore

/// Keeps the vocabulary (with its pairs), snippets, learned terms, app settings and clean-up preferences the same on every
/// Mac and PC that points at one folder (WO-76): General › Settings file › Sync folder. Off until a folder is picked.
/// `SyncFolder` does the merge; this reads and writes the folder. It syncs at launch, 2 s after a change here, when the
/// folder changes (a file event on it) and every 5 minutes. A removal waits for its Undo to run out first (WO-78). The
/// file is read and written with file coordination (iCloud Drive), written whole to a temporary file and moved into
/// place, and never written over while it can't be read (it may still be downloading); after `SyncFolder.unreadableGrace`
/// it's moved aside, kept, and written again. What the folder held merged with this Mac's own entries (kept in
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
    private let queue = DispatchQueue(label: "OpenTypeless.FolderSync", qos: .utility)

    private init() {}

    var folder: URL? {
        settings.syncFolder.isEmpty ? nil : URL(fileURLWithPath: settings.syncFolder, isDirectory: true)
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
        let snapshot = settings.syncSnapshot()
        let state = loadedState()
        // A removal that can still be undone waits until it can't (WO-78), so an undone one never leaves this Mac.
        let now = Date()
        let deletions = SyncFolder.localDeletions(snapshot, state: state, platform: AppSettings.syncPlatform)
        if let until = hold.update(deletions, now: now.timeIntervalSince1970, lifetime: UndoableRemovals.lifetime) {
            schedule(after: max(0.5, until - now.timeIntervalSince1970 + 0.5))
            return
        }
        running = true
        let device = settings.syncDevice
        let unreadableSince = self.unreadableSince
        let ticket = runs.begin(folder.path)
        queue.async { [weak self] in
            let outcome = Self.run(folder: folder, snapshot: snapshot, state: state, device: device,
                                   unreadableSince: unreadableSince, now: Date())
            DispatchQueue.main.async { self?.finish(outcome, snapshot: snapshot, ticket: ticket) }
        }
    }

    private func finish(_ outcome: Outcome, snapshot: SyncFolder.Snapshot, ticket: SyncFolder.Runs.Ticket) {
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
            if settings.syncSnapshot() == snapshot {
                settings.applySynced(plan.live, over: snapshot)
                // Without the vocabulary terms left out for the limit, so they aren't taken for removals next time.
                state = plan.state
                saveState(plan.state)
                lastSnapshot = settings.syncSnapshot()
                if !plan.changes.isEmpty { lastChanges = (plan.changes, Date()) }
                if let error = outcome.error {
                    status = .failed(error)
                } else {
                    let recent = lastChanges.flatMap { Date().timeIntervalSince($0.at) < 3600 ? $0.changes : nil }
                    status = .synced(Date(), recent)
                }
                if !plan.changes.isEmpty {
                    AppLog.info("sync", "\(plan.changes.added) added, \(plan.changes.updated) updated, \(plan.changes.removed) removed, \(plan.changes.overLimit) over the limit")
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
    }

    private static func run(folder: URL, snapshot: SyncFolder.Snapshot, state: SyncFolder.Entries, device: String,
                            unreadableSince: Date?, now: Date) -> Outcome {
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
        var mainProblem: SyncFolder.ReadError?
        var mainIsPlaceholder = false
        var copies: [(url: URL, file: SyncFolder.File)] = []
        for name in names {
            let url = folder.appendingPathComponent(name)
            switch SyncFolder.kind(ofFileNamed: name) {
            case .main:
                switch read(url) {
                case let .success(file): main = file
                case let .failure(problem): mainProblem = problem
                }
            case .conflict:
                if case let .success(file) = read(url) { copies.append((url, file)) }
            case .placeholder:
                // ".OpenTypeless-sync.json.icloud" stands for "OpenTypeless-sync.json": ask iCloud Drive for it.
                let real = folder.appendingPathComponent(String(name.dropFirst().dropLast(".icloud".count)))
                try? manager.startDownloadingUbiquitousItem(at: real)
                if real.lastPathComponent.lowercased() == SyncFolder.fileName.lowercased() { mainIsPlaceholder = true }
            case .other:
                break
            }
        }
        // iCloud Drive's own conflict versions of the file.
        let versions = NSFileVersion.unresolvedConflictVersionsOfItem(at: mainURL) ?? []
        var versionEntries: [SyncFolder.Entries] = []
        for version in versions {
            if case let .success(file) = read(version.url) { versionEntries.append(file.entries) }
        }
        if main == nil, mainProblem == nil, mainIsPlaceholder {
            return Outcome(status: .waitingForDownload, unreadableSince: nil)
        }
        var since = unreadableSince
        switch mainProblem {
        case .newer?:
            return Outcome(status: .newer, error: "newer file", unreadableSince: nil)
        case .unreadable?:
            // Left alone for a while: it may be half downloaded. Then kept aside and written again.
            let first = since ?? now
            guard now.timeIntervalSince(first) >= SyncFolder.unreadableGrace else {
                return Outcome(status: .unreadable, error: "unreadable file", unreadableSince: first)
            }
            let aside = folder.appendingPathComponent(SyncFolder.fileName + ".unreadable-" + stamp(now))
            do {
                try manager.moveItem(at: mainURL, to: aside)
            } catch {
                return Outcome(status: .unreadable, error: error.localizedDescription, unreadableSince: first)
            }
            since = nil
        case nil:
            since = nil
        }
        let remotes = (main.map { [$0.entries] } ?? []) + copies.map { $0.file.entries } + versionEntries
        let milliseconds = Int64((now.timeIntervalSince1970 * 1000).rounded())
        let plan = SyncFolder.plan(snapshot: snapshot, state: state, remotes: remotes, device: device,
                                   platform: AppSettings.syncPlatform, now: milliseconds)
        let needsWrite = main.map { !SyncFolder.sameEntries($0.entries, plan.entries) } ?? true
        if needsWrite || !copies.isEmpty || !versions.isEmpty {
            let data = SyncFolder.encode(SyncFolder.File(entries: plan.entries, extra: main?.extra ?? [:]))
            do {
                if needsWrite || main == nil { try write(data, to: mainURL) }
            } catch {
                // Merged here all the same: the next sync writes it.
                return Outcome(plan: plan, status: .failed(error.localizedDescription), error: error.localizedDescription,
                               unreadableSince: since)
            }
            // What the copies held is in the file now.
            for copy in copies { try? manager.removeItem(at: copy.url) }
            for version in versions { version.isResolved = true }
            if !versions.isEmpty { try? NSFileVersion.removeOtherVersionsOfItem(at: mainURL) }
        }
        return Outcome(plan: plan, status: .syncing, unreadableSince: since)
    }

    private static func read(_ url: URL) -> Result<SyncFolder.File, SyncFolder.ReadError> {
        var coordination: NSError?
        var data: Data?
        NSFileCoordinator(filePresenter: nil).coordinate(readingItemAt: url, options: [], error: &coordination) { readable in
            data = try? Data(contentsOf: readable)
        }
        guard let data else { return .failure(.unreadable) }
        return SyncFolder.read(data)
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
