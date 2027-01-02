import AppKit
import CryptoKit
import Security
import TypelessCore

/// Keeps the app up to date from GitHub Releases.
///
/// Checks shortly after launch and then once a day, downloads a newer zip in the background, and installs it
/// when the user clicks Restart to update: the new bundle is unpacked and verified next to the running one, and a
/// small helper swaps it into place once the app has quit, then opens it again. Nothing is installed while a
/// dictation is being recorded or processed.
///
/// With **Install automatically** on (4.13, off by default) it also installs by itself, without a window, at the moments
/// `SilentUpdate` allows: right after login, or once the Mac has been left alone. The release list is read again just
/// before, so a release withdrawn meanwhile isn't installed.
///
/// Safety checks before anything is replaced: the zip's SHA-256 must match the digest GitHub publishes, the unpacked
/// app must carry the same bundle ID and the expected version with a valid signature, and, when this copy is signed
/// with a certificate rather than ad hoc, the new one must be signed with that same certificate. One that needs a newer
/// macOS than this Mac has is passed over (`NeedsNewerSystem`): put in place, it couldn't open.
@MainActor
final class Updater: ObservableObject {
    static let shared = Updater()

    enum Phase: Equatable {
        case idle
        case checking
        case upToDate
        /// A newer version exists but can't be installed from inside the app (see `manualReason`).
        case available
        case downloading(Double)
        /// Downloaded and verified; installs on Restart to update.
        case ready
        case installing
        case failed(String)
    }

    @Published private(set) var phase: Phase = .idle
    @Published private(set) var update: AvailableUpdate?
    /// Why the found update has to be downloaded by hand, if it does.
    @Published private(set) var manualReason: String?
    /// Restart to update was clicked during a dictation; it installs as soon as that finishes.
    @Published private(set) var installPending = false
    @Published private(set) var lastChecked: Date? = UserDefaults.standard.object(forKey: Keys.lastCheck) as? Date

    /// Set by the app delegate: true while no dictation is being recorded or processed.
    var canInstallNow: @MainActor () -> Bool = { true }
    /// Set by the app delegate: a dictation, a question or a file being transcribed, which a silent install waits out.
    var isBusy: @MainActor () -> Bool = { false }
    /// Set by the app delegate: one of the app's windows, or its panel, is open.
    var hasOpenWindow: @MainActor () -> Bool = { false }

    /// The app was opened again by an install nobody asked for, so it opens no window.
    private(set) var relaunchedSilently = false
    /// The version such an install brought, until Home has said so once.
    @Published private(set) var updatedTo: AppVersion?

    let currentVersion: AppVersion? = (Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String).flatMap(AppVersion.init)

    private enum Keys {
        static let lastCheck = "lastUpdateCheck"
        static let skipped = "skippedUpdateVersion"
        /// The version being installed when the app quit, to tell after the restart whether it worked.
        static let installing = "installingUpdateVersion"
        /// When that install began, if nobody clicked for it.
        static let silentSince = "silentUpdateSince"
        /// How often a version failed to install by itself (`SilentUpdate.failures`).
        static let failures = "silentUpdateFailures"
        static let updatedTo = "silentlyUpdatedTo"
        /// Downloads that need a newer macOS (`UpdateCheck.needingNewerSystem`).
        static let needingNewerSystem = "updatesNeedingNewerSystem"
    }

    /// The downloaded app is fine, but not for this Mac's macOS.
    private struct NeedsNewerSystem: Error {
        let minimum: AppVersion
    }

    private static let system: AppVersion = {
        let version = ProcessInfo.processInfo.operatingSystemVersion
        return AppVersion("\(version.majorVersion).\(version.minorVersion).\(version.patchVersion)")!
    }()

    private var stagedApp: URL?
    private var timer: Timer?
    private var work: Task<Void, Never>?
    private var silentTimer: Timer?
    /// When the app opened at login; nil when it was opened some other way.
    private var loginLaunch: Date?
    private var lastSilentTick = Date()
    private var lastSilentTry: Date?
    /// A release list of this Mac's own, in the test of a whole update.
    private let testFeed = UpdateCheck.testFeed(ProcessInfo.processInfo.environment["OPENTYPELESS_UPDATE_FEED"])

    /// Under test, the launch opens no window either: one would hold the install off.
    var isUnderTest: Bool { testFeed != nil }

    private init() {}

    private var installsByItself: Bool { AppSettings.shared.autoCheckUpdates && AppSettings.shared.autoInstallUpdates }

    /// The update that's ready failed to install by itself as often as it's tried: it takes a click now.
    var gaveUpInstalling: Bool {
        guard let update else { return false }
        return silentFailures(of: update.version) >= SilentUpdate.maxFailures
    }

    private func silentFailures(of version: AppVersion) -> Int {
        SilentUpdate.failures(stored: UserDefaults.standard.string(forKey: Keys.failures) ?? "", of: version)
    }

    /// A copy built from source and run straight out of `.build` has nothing to update.
    var isDevelopmentBuild: Bool {
        currentVersion == nil || !Bundle.main.bundlePath.hasSuffix(".app") || Bundle.main.bundlePath.contains("/.build/")
    }

    var currentVersionText: String { currentVersion?.description ?? L("开发版本", "development build") }

    /// `~/Library/Caches/OpenTypeless/Updates`: downloads, the unpacked app and the install helper.
    private var updatesDirectory: URL {
        FileManager.default.urls(for: .cachesDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("OpenTypeless/Updates", isDirectory: true)
    }

    // MARK: Schedule

    func start(atLogin: Bool) {
        guard !isDevelopmentBuild else { return }
        cleanUp(keepingNewer: installsByItself)
        reportPreviousInstall()
        if atLogin || testFeed != nil { loginLaunch = Date() }
        Task { @MainActor [weak self] in
            try? await Task.sleep(for: .seconds(10))
            self?.checkIfDue(launch: true)
            // The network may not be up yet at login, or a dictation under way: tried again while it's still "at login".
            while let self, self.installsByItself, let since = self.sinceLogin, since < SilentUpdate.loginWindow {
                try? await Task.sleep(for: .seconds(20))
                if case .failed = self.phase { self.checkIfDue(launch: true) } else { self.considerSilentInstall() }
            }
        }
        silentTimer = Timer.scheduledTimer(withTimeInterval: 300, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.silentTick() }
        }
        silentTimer?.tolerance = 60
        timer = Timer.scheduledTimer(withTimeInterval: 3600, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.checkIfDue(launch: false) }
        }
    }

    private func checkIfDue(launch: Bool) {
        guard AppSettings.shared.autoCheckUpdates, work == nil else { return }
        switch phase {
        case .idle, .upToDate, .failed: break
        // With Install automatically on, a newer version takes the place of one that's still waiting.
        case .ready where installsByItself: break
        default: return
        }
        let due = launch || lastChecked.map { Date().timeIntervalSince($0) >= 24 * 3600 } ?? true
        if due { check(userInitiated: false) }
    }

    /// Downloads an earlier launch left: all of them, or, `keepingNewer`, those no newer than this copy.
    private func cleanUp(keepingNewer: Bool) {
        let fm = FileManager.default
        guard keepingNewer, let currentVersion else {
            try? fm.removeItem(at: updatesDirectory)
            return
        }
        for item in (try? fm.contentsOfDirectory(at: updatesDirectory, includingPropertiesForKeys: nil)) ?? [] {
            if let version = AppVersion(item.lastPathComponent), version > currentVersion { continue }
            try? fm.removeItem(at: item)
        }
    }

    /// After an install restart: if the version didn't change, the helper couldn't swap the app.
    private func reportPreviousInstall() {
        let defaults = UserDefaults.standard
        updatedTo = defaults.string(forKey: Keys.updatedTo).flatMap(AppVersion.init).flatMap { $0 == currentVersion ? $0 : nil }
        let silentSince = defaults.object(forKey: Keys.silentSince) as? Date
        defaults.removeObject(forKey: Keys.silentSince)
        guard let raw = defaults.string(forKey: Keys.installing) else { return }
        defaults.removeObject(forKey: Keys.installing)
        if let silentSince, let target = AppVersion(raw), let currentVersion {
            relaunchedSilently = Date().timeIntervalSince(silentSince) < SilentUpdate.quietRelaunch
            if currentVersion < target {
                let stored = defaults.string(forKey: Keys.failures) ?? ""
                defaults.set(SilentUpdate.addingFailure(stored: stored, of: target), forKey: Keys.failures)
                AppLog.info("update", "\(target) didn't install by itself, \(silentFailures(of: target)) time(s)")
            } else {
                defaults.removeObject(forKey: Keys.failures)
                defaults.set(currentVersion.description, forKey: Keys.updatedTo)
                updatedTo = currentVersion
                AppLog.info("update", "updated to \(currentVersion) by itself")
            }
            return
        }
        if let target = AppVersion(raw), let currentVersion, currentVersion < target {
            phase = .failed(L("没能安装 \(target)，已继续使用 \(currentVersion)", "Couldn't install \(target); still on \(currentVersion)"))
        }
    }

    /// A phase, an update and a notice for the UI snapshots to draw.
    func showSample(_ phase: Phase, update: AvailableUpdate? = nil, updatedTo: AppVersion? = nil) {
        self.phase = phase
        self.update = update
        self.updatedTo = updatedTo
    }

    /// Home has said which version came by itself: it isn't said again.
    func updatedNoticeSeen() {
        UserDefaults.standard.removeObject(forKey: Keys.updatedTo)
        updatedTo = nil
    }

    // MARK: Installing by itself

    private var sinceLogin: TimeInterval? { loginLaunch.map { Date().timeIntervalSince($0) } }

    private func silentTick() {
        let gap = Date().timeIntervalSince(lastSilentTick)
        lastSilentTick = Date()
        // The Mac slept: whoever woke it is about to use it, though no key has been pressed yet.
        guard gap < 660 else { return }
        considerSilentInstall()
    }

    private func silentDecision(for update: AvailableUpdate) -> SilentUpdate.Decision {
        // Any event at all: kCGAnyInputEventType, which Swift has no name for.
        let idle = CGEventType(rawValue: ~0).map { CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: $0) } ?? 0
        return SilentUpdate.decide(enabled: installsByItself, publishedAt: update.publishedAt, now: Date(),
                                   failures: silentFailures(of: update.version), busy: isBusy(), windowOpen: hasOpenWindow(),
                                   idle: idle, sinceLogin: sinceLogin)
    }

    /// Installs the update that's ready if this is a moment for it. `listed`: the release list, read just now, still has it;
    /// otherwise it's read first.
    private func considerSilentInstall(listed: Bool = false) {
        guard phase == .ready, work == nil, let update, silentDecision(for: update) == .install else { return }
        if listed {
            AppLog.info("update", "installing \(update.version) by itself")
            install(silently: true)
        } else if sinceLogin.map({ $0 < SilentUpdate.loginWindow }) ?? false
                    || lastSilentTry.map({ Date().timeIntervalSince($0) >= 1800 }) ?? true {
            lastSilentTry = Date()
            check(userInitiated: false)
        }
    }

    // MARK: Check and download

    func checkNow() { check(userInitiated: true) }

    private func check(userInitiated: Bool) {
        guard work == nil, let currentVersion else { return }
        // An update that's ready stays so while a later one is looked for and fetched, and when that fails.
        let quiet = phase == .ready
        if !quiet { phase = .checking }
        work = Task {
            let listed = await lookForUpdate(userInitiated: userInitiated, quiet: quiet, currentVersion: currentVersion)
            work = nil
            if listed, !userInitiated { considerSilentInstall(listed: true) }
        }
    }

    /// Whether the release list was read and what it asks for done.
    private func lookForUpdate(userInitiated: Bool, quiet: Bool, currentVersion: AppVersion) async -> Bool {
        do {
            let releases = try await UpdateCheck.fetchReleases(from: testFeed ?? UpdateCheck.releasesURL)
            lastChecked = Date()
            UserDefaults.standard.set(lastChecked, forKey: Keys.lastCheck)
            let skipped = UserDefaults.standard.string(forKey: Keys.skipped).flatMap(AppVersion.init)
            let needing = UpdateCheck.needingNewerSystem(stored: UserDefaults.standard.string(forKey: Keys.needingNewerSystem) ?? "",
                                                         system: Self.system)
            let found: AvailableUpdate?
            if installsByItself, !userInitiated {
                found = SilentUpdate.pick(in: releases, platform: UpdateCheck.macOSPlatform, current: currentVersion,
                                          skipped: skipped, now: Date(), without: needing)
            } else {
                let newest = UpdateCheck.newest(in: releases, platform: UpdateCheck.macOSPlatform, current: currentVersion, without: needing)
                found = userInitiated || newest?.version != skipped ? newest : nil
            }
            // Installed or skipped with a click meanwhile.
            if quiet, phase != .ready { return false }
            guard let found else {
                update = nil
                stagedApp = nil
                installPending = false
                phase = .upToDate
                AppLog.info("update", "check: up to date")
                return true
            }
            if quiet, found.version == update?.version, found.sha256 == update?.sha256 {
                update = found
                return true
            }
            // The same version uploaded again takes the place of the one that's ready, so that one is let go first.
            if quiet, found.version != update?.version, installBlocker(for: found) == nil {
                AppLog.info("update", "check: \(found.version) instead of \(update?.version.description ?? "")")
                guard try await download(found, quiet: true) else {
                    // Installing the earlier version, or skipping it, was clicked meanwhile.
                    guard phase == .ready else { return false }
                    return await lookForUpdate(userInitiated: userInitiated, quiet: true, currentVersion: currentVersion)
                }
                return phase == .ready
            }
            stagedApp = nil
            update = found
            AppLog.info("update", "check: \(found.version) available")
            manualReason = installBlocker(for: found)
            if manualReason != nil {
                phase = .available
                return true
            }
            guard try await download(found, quiet: false) else {
                // An earlier release may still be newer than this copy and run here.
                return await lookForUpdate(userInitiated: userInitiated, quiet: false, currentVersion: currentVersion)
            }
            return true
        } catch {
            AppLog.info("update", "check failed: \(AppLog.kind(of: error))")
            var shown = !quiet
            if case .downloading = phase { shown = true }
            if shown { phase = .failed(APIError.from(error).localizedDescription) }
            return false
        }
    }

    /// Why `update` can't be installed in place, or nil if it can.
    private func installBlocker(for update: AvailableUpdate) -> String? {
        let path = Bundle.main.bundlePath
        let folder = (path as NSString).deletingLastPathComponent
        if isDevelopmentBuild { return L("开发版本不会自动更新", "Development builds don't update themselves") }
        if update.sha256 == nil { return L("GitHub 没有提供这个文件的校验值", "GitHub published no checksum for this download") }
        if path.contains("/AppTranslocation/") {
            return L("macOS 正在从临时位置运行 OpenTypeless，请先把它移到“应用程序”文件夹",
                     "macOS is running OpenTypeless from a temporary location; move it to Applications first")
        }
        if !FileManager.default.isWritableFile(atPath: folder) || !FileManager.default.isWritableFile(atPath: path) {
            return L("没有权限替换 \(folder) 中的 OpenTypeless", "No permission to replace OpenTypeless in \(folder)")
        }
        return nil
    }

    /// `quiet`: an earlier version is ready and stays so until this one is, so no progress is shown. False when it needs a newer
    /// macOS: that's noted, and the next look passes it over.
    private func download(_ update: AvailableUpdate, quiet: Bool) async throws -> Bool {
        let fm = FileManager.default
        let folder = updatesDirectory.appendingPathComponent(update.version.description, isDirectory: true)
        let unpacked = folder.appendingPathComponent("unpacked", isDirectory: true)
        let app = unpacked.appendingPathComponent("OpenTypeless.app", isDirectory: true)
        // Which zip the unpacked app came from: one an earlier launch unpacked is used again, its signature checked anew.
        let origin = folder.appendingPathComponent("sha256")
        if installsByItself, let sha256 = update.sha256, (try? String(contentsOf: origin, encoding: .utf8)) == sha256,
           (try? Self.verify(app, version: update.version)) != nil {
            stage(app, of: update)
            return true
        }
        try? fm.removeItem(at: folder)
        try fm.createDirectory(at: folder, withIntermediateDirectories: true)
        if !quiet { phase = .downloading(0) }

        let zip = folder.appendingPathComponent(update.assetName)
        try await fetch(update.downloadURL, to: zip)
        let hash = try await Task.detached { try Self.sha256(of: zip) }.value
        guard hash == update.sha256 else {
            throw APIError.badResponse(L("下载的文件校验失败", "the download doesn't match its published checksum"))
        }

        try await Self.run("/usr/bin/ditto", ["-x", "-k", zip.path, unpacked.path])
        do {
            try Self.verify(app, version: update.version)
        } catch let needs as NeedsNewerSystem {
            AppLog.info("update", "\(update.version) needs macOS \(needs.minimum), this is \(Self.system): not offered")
            let stored = UserDefaults.standard.string(forKey: Keys.needingNewerSystem) ?? ""
            UserDefaults.standard.set(UpdateCheck.addingMinimum(needs.minimum, of: hash, to: stored), forKey: Keys.needingNewerSystem)
            try? fm.removeItem(at: folder)
            return false
        }
        try? fm.removeItem(at: zip)
        try? hash.write(to: origin, atomically: true, encoding: .utf8)
        // Installing the earlier version, or skipping it, was clicked meanwhile.
        if quiet, phase != .ready { return true }
        stage(app, of: update)
        return true
    }

    private func stage(_ app: URL, of update: AvailableUpdate) {
        let before = self.update?.version
        self.update = update
        stagedApp = app
        phase = .ready
        if let before, before != update.version {
            try? FileManager.default.removeItem(at: updatesDirectory.appendingPathComponent(before.description, isDirectory: true))
        }
    }

    private func fetch(_ url: URL, to destination: URL) async throws {
        var observation: NSKeyValueObservation?
        defer { observation?.invalidate() }
        try await withCheckedThrowingContinuation { (continuation: CheckedContinuation<Void, Error>) in
            let task = URLSession.shared.downloadTask(with: url) { location, response, error in
                if let error { return continuation.resume(throwing: error) }
                guard let location, let http = response as? HTTPURLResponse else {
                    return continuation.resume(throwing: APIError.badResponse("no HTTP response"))
                }
                guard http.statusCode == 200 else {
                    return continuation.resume(throwing: APIError.http(status: http.statusCode, message: url.lastPathComponent))
                }
                // The temporary file is deleted when this handler returns.
                do {
                    try FileManager.default.moveItem(at: location, to: destination)
                    continuation.resume()
                } catch {
                    continuation.resume(throwing: error)
                }
            }
            var lastPercent = -1
            observation = task.progress.observe(\.fractionCompleted) { progress, _ in
                let percent = Int(progress.fractionCompleted * 100)
                guard percent != lastPercent else { return }
                lastPercent = percent
                Task { @MainActor [weak self] in
                    // Read here rather than handed over: these hops needn't run in the order they were made, and an older
                    // one running last would put the percentage back.
                    if case .downloading = self?.phase { self?.phase = .downloading(progress.fractionCompleted) }
                }
            }
            task.resume()
        }
    }

    // MARK: Install

    var isReady: Bool { phase == .ready }

    /// Quits, swaps in the new version and opens it. During a dictation, waits until it has finished.
    func installAndRelaunch() {
        guard phase == .ready, stagedApp != nil, update != nil else { return }
        guard canInstallNow() else {
            installPending = true
            return
        }
        install(silently: false)
    }

    private func install(silently: Bool) {
        guard let stagedApp, let update else { return }
        installPending = false
        let copied = SettingsBackups.copyBeforeUpdate()
        do {
            let script = updatesDirectory.appendingPathComponent("install.sh")
            try Self.installScript.write(to: script, atomically: true, encoding: .utf8)
            let helper = Process()
            helper.executableURL = URL(fileURLWithPath: "/bin/zsh")
            helper.arguments = [script.path, String(ProcessInfo.processInfo.processIdentifier),
                                Bundle.main.bundlePath, stagedApp.path, updatesDirectory.path] + (silently ? ["-g"] : [])
            helper.standardInput = FileHandle.nullDevice
            helper.standardOutput = FileHandle.nullDevice
            helper.standardError = FileHandle.nullDevice
            try helper.run()
        } catch {
            phase = .failed(L("无法启动安装：", "Couldn't start the install: ") + error.localizedDescription)
            return
        }
        UserDefaults.standard.set(update.version.description, forKey: Keys.installing)
        if silently {
            UserDefaults.standard.set(Date(), forKey: Keys.silentSince)
        } else {
            UserDefaults.standard.removeObject(forKey: Keys.silentSince)
        }
        phase = .installing
        // A few milliseconds; a disk that hangs doesn't hold up the update.
        _ = copied.wait(timeout: .now() + 2)
        NSApp.terminate(nil)
    }

    /// Called whenever a dictation finishes.
    func sessionBecameIdle() {
        if installPending { installAndRelaunch() }
    }

    /// Nothing is in flight, so the found version can be skipped.
    var canSkip: Bool { update != nil && (phase == .available || phase == .ready) }

    /// Stops offering this version; a manual check still shows it.
    func skipUpdate() {
        guard canSkip, let update else { return }
        UserDefaults.standard.set(update.version.description, forKey: Keys.skipped)
        self.update = nil
        stagedApp = nil
        installPending = false
        manualReason = nil
        phase = .upToDate
        try? FileManager.default.removeItem(at: updatesDirectory)
    }

    /// Waits for the app to quit, swaps the bundles (putting the old one back if that fails) and opens the result: in the
    /// background (`-g`) when nobody asked for it.
    private static let installScript = """
    #!/bin/zsh
    pid=$1 target=$2 new=$3 work=$4 background=$5
    for _ in {1..150}; do kill -0 "$pid" 2>/dev/null || break; sleep 0.2; done
    kill -0 "$pid" 2>/dev/null && exit 1
    old="$work/previous.app"
    rm -rf "$old"
    if mv "$target" "$old"; then
        if mv "$new" "$target"; then
            rm -rf "$old"
        else
            rm -rf "$target"
            mv "$old" "$target"
        fi
    fi
    xattr -dr com.apple.quarantine "$target" 2>/dev/null
    open ${background:+-g} "$target"
    """

    // MARK: Verification

    nonisolated static func sha256(of url: URL) throws -> String {
        let handle = try FileHandle(forReadingFrom: url)
        defer { try? handle.close() }
        var hasher = SHA256()
        while let chunk = try handle.read(upToCount: 1 << 20), !chunk.isEmpty { hasher.update(data: chunk) }
        return hasher.finalize().map { String(format: "%02x", $0) }.joined()
    }

    /// Same app, expected version, intact signature, and the same signing certificate as this copy (unless ad hoc); and then
    /// whether it runs on this macOS, which is believed only of an app that passed the rest.
    private static func verify(_ app: URL, version: AppVersion) throws {
        let reject = { (reason: String) in APIError.badResponse(L("下载的 app 无效：", "the downloaded app is invalid: ") + reason) }
        guard let info = NSDictionary(contentsOf: app.appendingPathComponent("Contents/Info.plist")) else {
            throw reject("no Info.plist")
        }
        guard info["CFBundleIdentifier"] as? String == Bundle.main.bundleIdentifier else { throw reject("bundle ID") }
        guard (info["CFBundleShortVersionString"] as? String).flatMap(AppVersion.init) == version else { throw reject("version") }

        var code: SecStaticCode?
        guard SecStaticCodeCreateWithPath(app as CFURL, [], &code) == errSecSuccess, let code else { throw reject("signature") }
        let flags = SecCSFlags(rawValue: UInt32(kSecCSCheckAllArchitectures) | UInt32(kSecCSCheckNestedCode) | UInt32(kSecCSStrictValidate))
        let status = SecStaticCodeCheckValidity(code, flags, ownRequirement())
        if status == errSecCSReqFailed {
            throw reject(L("签名证书与当前版本不同", "it is signed with a different certificate than this copy"))
        }
        guard status == errSecSuccess else { throw reject("signature (\(status))") }
        if let minimum = (info["LSMinimumSystemVersion"] as? String).flatMap(AppVersion.init), minimum > system {
            throw NeedsNewerSystem(minimum: minimum)
        }
    }

    /// This copy's designated requirement, which names its signing certificate. Nil when signed ad hoc: that
    /// requirement is a hash of this exact build, which no other version can match.
    private static func ownRequirement() -> SecRequirement? {
        var code: SecCode?
        var staticCode: SecStaticCode?
        var info: CFDictionary?
        guard SecCodeCopySelf([], &code) == errSecSuccess, let code,
              SecCodeCopyStaticCode(code, [], &staticCode) == errSecSuccess, let staticCode,
              SecCodeCopySigningInformation(staticCode, SecCSFlags(rawValue: UInt32(kSecCSSigningInformation)), &info) == errSecSuccess,
              let dict = info as? [String: Any] else { return nil }
        let signatureFlags = (dict[kSecCodeInfoFlags as String] as? NSNumber)?.uint32Value ?? 0
        guard signatureFlags & SecCodeSignatureFlags.adhoc.rawValue == 0,
              dict[kSecCodeInfoCertificates as String] != nil else { return nil }
        var requirement: SecRequirement?
        guard SecCodeCopyDesignatedRequirement(staticCode, [], &requirement) == errSecSuccess else { return nil }
        return requirement
    }

    private static func run(_ tool: String, _ arguments: [String]) async throws {
        try await withCheckedThrowingContinuation { (continuation: CheckedContinuation<Void, Error>) in
            let process = Process()
            process.executableURL = URL(fileURLWithPath: tool)
            process.arguments = arguments
            process.standardOutput = FileHandle.nullDevice
            process.standardError = FileHandle.nullDevice
            process.terminationHandler = { process in
                if process.terminationStatus == 0 {
                    continuation.resume()
                } else {
                    continuation.resume(throwing: APIError.badResponse("\(tool) exited with \(process.terminationStatus)"))
                }
            }
            do { try process.run() } catch { continuation.resume(throwing: error) }
        }
    }
}
