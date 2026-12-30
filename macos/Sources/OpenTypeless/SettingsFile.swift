import AppKit
import SwiftUI
import TypelessCore
import UniformTypeIdentifiers

/// Settings, vocabulary, snippets and app profiles written to a file and read back (see `SettingsTransfer`), to move to
/// another Mac or PC or keep a copy. API keys never go in the file: they stay in the Keychain.
enum SettingsFile {
    static let platform = "macOS"

    /// The settings kept as JSON data in UserDefaults; the others are kept as they read in JSON (a dictionary, a list, a
    /// string, a number).
    private static let dataKeys: Set<String> = ["learnedVocabulary", "snippets", "modelPrices", "shortcuts", "appProfiles",
                                                "hotkeyV2", "customModes"]

    /// The file for what's set now. Settings still at their default aren't stored, so they aren't in it either: reading
    /// it leaves those as they are wherever it's read.
    static func export(version: String) -> Data {
        let defaults = UserDefaults.standard
        var values: [String: Any] = [:]
        for name in Array(SettingsTransfer.shared.keys) + Array(SettingsTransfer.samePlatform.keys) {
            guard let value = defaults.object(forKey: name) else { continue }
            if dataKeys.contains(name) {
                guard let data = value as? Data, !data.isEmpty,
                      let json = try? JSONSerialization.jsonObject(with: data, options: [.fragmentsAllowed]) else { continue }
                values[name] = json
            } else {
                values[name] = value
            }
        }
        return SettingsTransfer.export(values, platform: platform, appVersion: version)
    }

    /// A settings file is a few hundred KB at most; anything bigger was picked by mistake and reads as no settings file,
    /// as on Windows.
    static let maxImportBytes = 20_000_000

    /// The plan in the file at `url`, read and parsed on the calling thread (off the main one: see
    /// `SettingsFileSection`); nil when it can't be read, is too big, or isn't a settings file.
    static func read(_ url: URL) -> SettingsTransfer.Plan? {
        let size = (try? FileManager.default.attributesOfItem(atPath: url.path)[.size] as? NSNumber)?.intValue ?? 0
        guard size <= maxImportBytes, let data = try? Data(contentsOf: url), data.count <= maxImportBytes else { return nil }
        return try? SettingsTransfer.read(data, platform: platform)
    }

    /// Writes what `plan` holds, setting by setting; one this app can't read (a snippet list in another shape) is left as
    /// it is and named in the answer.
    @MainActor
    static func apply(_ plan: SettingsTransfer.Plan, to settings: AppSettings) -> [String] {
        let defaults = UserDefaults.standard
        var refused: [String] = []
        for (name, value) in plan.values {
            if dataKeys.contains(name) {
                guard let data = try? JSONSerialization.data(withJSONObject: value, options: [.fragmentsAllowed]),
                      reads(data, as: name) else {
                    refused.append(name)
                    continue
                }
                defaults.set(data, forKey: name)
            } else {
                defaults.set(value, forKey: name)
            }
        }
        settings.reloadStoredSettings()
        return refused.sorted()
    }

    /// Whether this app reads `data` as setting `name`.
    private static func reads(_ data: Data, as name: String) -> Bool {
        let decoder = JSONDecoder()
        switch name {
        case "learnedVocabulary": return (try? decoder.decode([LearnedTerm].self, from: data)) != nil
        case "snippets": return (try? JSONSerialization.jsonObject(with: data)) is [Any]
        case "modelPrices": return (try? decoder.decode([String: ModelPrice].self, from: data)) != nil
        case "shortcuts": return (try? JSONSerialization.jsonObject(with: data)) is [String: Any]
        case "appProfiles": return AppProfile.list(from: data) != nil
        case "hotkeyV2": return (try? decoder.decode(Hotkey.self, from: data)) != nil
        // Already kept to `CustomModes.limit` by `SettingsTransfer.read`.
        case "customModes": return (try? JSONSerialization.jsonObject(with: data)) is [Any]
        default: return false
        }
    }
}

/// A plan handed back from the read off the main thread (see `SettingsFileSection`). Its values are plain JSON values,
/// read once and not shared.
private struct ImportedPlan: @unchecked Sendable {
    let plan: SettingsTransfer.Plan?
}

/// The file Export writes.
struct SettingsFileDocument: FileDocument {
    static var readableContentTypes: [UTType] { [.json] }
    var data: Data

    init(data: Data) { self.data = data }

    init(configuration: ReadConfiguration) throws {
        data = configuration.file.regularFileContents ?? Data()
    }

    func fileWrapper(configuration: WriteConfiguration) throws -> FileWrapper {
        FileWrapper(regularFileWithContents: data)
    }
}

/// General → "Settings file": export to a file, import from one, with what importing replaces said first.
struct SettingsFileSection: View {
    @ObservedObject var settings: AppSettings
    @State private var exporting = false
    @State private var importing = false
    @State private var document = SettingsFileDocument(data: Data())
    @State private var pending: SettingsTransfer.Plan?
    @State private var message: String?

    var body: some View {
        CardSection(title: L("设置文件", "Settings file"), footer: message) {
            CardRow(icon: "square.and.arrow.up", title: L("导出或导入设置", "Export or import settings"),
                    help: L("把设置、词汇表、快捷短语和应用设置存成一个文件，可以在另一台 Mac 或 PC 上导入。API 密钥不会写进文件。",
                            "Saves your settings, vocabulary, snippets and app settings to a file you can import on another Mac or PC. API keys are never in the file.")) {
                // Import, then Export, as on Windows and in the mockup; never compressed (round 11a: in a column the
                // buttons lost their last letters, "Exportiere…"), the title wraps instead.
                HStack(spacing: Sheet.controlGap) {
                    Button(L("导入…", "Import…")) { importing = true }
                    Button(L("导出…", "Export…")) {
                        document = SettingsFileDocument(data: SettingsFile.export(version: Updater.shared.currentVersion?.description ?? "dev"))
                        exporting = true
                    }
                }
                .rowButton()
                .fixedSize()
            }
            CardDivider()
            SyncFolderRow()
        }
        .fileExporter(isPresented: $exporting, document: document, contentType: .json,
                      defaultFilename: "OpenTypeless settings") { result in
            if case let .failure(error) = result { message = L("未能导出：", "Couldn't export: ") + error.localizedDescription }
            else { message = L("已导出。", "Exported.") }
        }
        .fileImporter(isPresented: $importing, allowedContentTypes: [.json]) { result in
            read(result)
        }
        .confirmationDialog(L("用这个文件替换设置？", "Replace your settings with this file?"),
                            isPresented: Binding(get: { pending != nil }, set: { if !$0 { pending = nil } })) {
            Button(L("导入", "Import")) {
                if let plan = pending { apply(plan) }
                pending = nil
            }
            Button(L("取消", "Cancel"), role: .cancel) { pending = nil }
        } message: {
            if let plan = pending { Text(summary(of: plan)) }
        }
    }

    private func read(_ result: Result<URL, Error>) {
        switch result {
        case let .failure(error):
            message = L("未能读取：", "Couldn't read it: ") + error.localizedDescription
        case let .success(url):
            // Read and parsed off the main thread (a file on a slow network share, or a big one picked by mistake);
            // the answer is shown here, on it.
            Task { @MainActor in
                let scoped = url.startAccessingSecurityScopedResource()
                let outcome = await Task.detached(priority: .userInitiated) { ImportedPlan(plan: SettingsFile.read(url)) }.value
                if scoped { url.stopAccessingSecurityScopedResource() }
                guard let plan = outcome.plan else {
                    message = L("这不是 OpenTypeless 的设置文件。", "That isn't an OpenTypeless settings file.")
                    return
                }
                guard !plan.values.isEmpty else {
                    message = L("这个文件里没有可以导入的设置。", "There's nothing in that file to import.")
                    return
                }
                pending = plan
            }
        }
    }

    private func summary(of plan: SettingsTransfer.Plan) -> String {
        var lines = [L("文件里的 \(plan.values.count) 项设置会替换现在的。API 密钥不受影响。",
                       "The \(plan.values.count) settings in the file replace yours. API keys stay as they are.")]
        if plan.otherPlatform {
            lines.append(L("这个文件来自 \(plan.platform)：快捷键和应用设置保持不变。",
                           "This file is from \(plan.platform): shortcuts and app settings stay as they are."))
        }
        if plan.droppedModes > 0 { lines.append(Self.droppedModesLine(plan.droppedModes)) }
        return lines.joined(separator: "\n\n")
    }

    /// The import's line for the file's custom modes left out (WO-124): past the 6 a Mac keeps, or not a mode.
    static func droppedModesLine(_ count: Int) -> String {
        L("文件里有 \(count) 个自定义模式没有导入：最多只能有 \(CustomModes.limit) 个。",
          "\(count) of the file's own modes weren't imported: you can have \(CustomModes.limit) at most.")
    }

    private func apply(_ plan: SettingsTransfer.Plan) {
        let refused = SettingsFile.apply(plan, to: settings)
        let skipped = plan.skipped.count + refused.count
        message = skipped == 0
            ? L("已导入 \(plan.values.count) 项设置。", "Imported \(plan.values.count) settings.")
            : L("已导入 \(plan.values.count - refused.count) 项设置，\(skipped) 项读不懂，保持不变。",
                "Imported \(plan.values.count - refused.count) settings; \(skipped) couldn't be read and stay as they are.")
        if plan.droppedModes > 0 { message = (message ?? "") + " " + Self.droppedModesLine(plan.droppedModes) }
    }
}

/// General › Settings file › Sync folder (WO-76): the folder picked, and how the last sync went, under the title and the
/// buttons, across the row (WO-89), with Review… among the buttons while older versions are kept.
struct SyncFolderRow: View {
    @ObservedObject private var sync = FolderSync.shared
    @ObservedObject private var settings = AppSettings.shared
    /// The list of kept versions is open (WO-86).
    @State private var showingKept = false

    var body: some View {
        // Redrawn every 30 s, so "Synced 2 min ago" stays true.
        TimelineView(.periodic(from: .now, by: 30)) { context in
            CardRow(icon: "arrow.triangle.2.circlepath", title: L("同步文件夹", "Sync folder"),
                    subtitle: subtitle(at: context.date),
                    help: L("在每台 Mac 和 PC 上选同一个文件夹（iCloud 云盘、OneDrive、Dropbox…）。以下内容在各台电脑间逐条合并、保持一致：\n• 词汇：词汇表、纠正对、星标、学到的和忘记的词\n• 快捷短语\n• 模式：示例、模型与顺序\n• 应用设置\n• 个人：整理规则、写作风格说明、个人信息（名字、落款、工作）\n模式的按键只保存在各自的电脑上。API 密钥不会写入这个文件夹。",
                            "Pick the same folder (iCloud Drive, OneDrive, Dropbox…) on each Mac and PC. These stay the same on all of them, merged entry by entry:\n• Words: vocabulary, corrections, stars, learned and forgotten terms\n• Snippets\n• Modes: examples, model and order\n• App settings\n• Personal: clean-up rules, writing style note, personal info (name, sign-off, work)\nA mode’s key stays on its computer. API keys are never written to the folder."),
                    showsHelp: true,
                    detailBelow: true,
                    detailHelp: detailHelp(at: context.date)) {
                HStack(spacing: Sheet.controlGap) {
                    if folder != nil {
                        // The list of kept versions (WO-86), while there are any (WO-89: a button, not a link in the line).
                        if keptShown {
                            Button(L("查看…", "Review…")) { self.showingKept = true }
                                .help(Self.keptLine(kept.count))
                        }
                        Button(L("停止同步", "Stop Syncing")) { sync.stopSyncing() }
                        Button(L("更换文件夹…", "Change Folder…")) { choose() }
                    } else {
                        Button(L("选择文件夹…", "Choose Folder…")) { choose() }
                    }
                }
                .rowButton()
                .fixedSize()
            }
        }
        .sheet(isPresented: $showingKept) {
            KeptVersionsSheet { self.showingKept = false }
        }
    }

    /// The versions the last sync kept (WO-86), or the snapshot's sample.
    private var kept: [SyncFolder.KeptVersion] { UISnapshots.syncKeptSample?.versions ?? sync.kept }

    /// Whether the last sync went well and kept any older versions (WO-86): Review… shows, and the line counts them.
    private var keptShown: Bool {
        guard folder != nil, !kept.isEmpty, case .synced = UISnapshots.syncSample?.status ?? sync.status else { return false }
        return true
    }

    /// "1 older version kept", "3 older versions kept".
    static func keptLine(_ count: Int) -> String {
        count == 1 ? L("保留了 1 个旧版本", "1 older version kept") : L("保留了 \(count) 个旧版本", "\(count) older versions kept")
    }

    private func choose() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.allowsMultipleSelection = false
        panel.prompt = L("同步到这里", "Sync Here")
        panel.message = L("每台电脑选同一个文件夹，比如 iCloud 云盘里的。",
                          "Pick the same folder on each of your computers, such as one in iCloud Drive.")
        let iCloud = FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/Mobile Documents/com~apple~CloudDocs", isDirectory: true)
        if let current = folder {
            panel.directoryURL = current
        } else if FileManager.default.fileExists(atPath: iCloud.path) {
            panel.directoryURL = iCloud
        }
        guard panel.runModal() == .OK, let url = panel.url else { return }
        sync.choose(url)
    }

    /// The folder synced through, or the snapshot's sample (WO-84).
    private var folder: URL? { UISnapshots.syncSample?.folder ?? sync.folder }

    /// The folder, then how the last sync went: "iCloud Drive/OpenTypeless · Synced 2 min ago: 3 added, 1 updated".
    /// Off, what it shares (WO-84).
    private func subtitle(at now: Date) -> String? {
        guard let folder else {
            return L("在多台电脑间同步词汇、快捷短语、模式、应用设置和风格，不含密钥。",
                     "Syncs words, snippets, modes, app settings and style between computers. No keys.")
        }
        let place = Self.displayPath(folder)
        guard let line = Self.statusLine(UISnapshots.syncSample?.status ?? sync.status, now: now) else { return place }
        // "… · 1 older version kept" (WO-86), which Review… opens.
        return place + ListLine.itemSeparator + line + (keptShown ? ListLine.itemSeparator + Self.keptLine(kept.count) : "")
    }

    /// The line's tooltip: the same with the folder's full path (WO-89).
    private func detailHelp(at now: Date) -> String? {
        guard let folder, let line = subtitle(at: now) else { return nil }
        let place = Self.displayPath(folder)
        guard line.hasPrefix(place) else { return line }
        return folder.path + line.dropFirst(place.count)
    }

    static func displayPath(_ folder: URL) -> String {
        let iCloud = FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/Mobile Documents/com~apple~CloudDocs").path
        let path = folder.path
        if path == iCloud { return "iCloud Drive" }
        if path.hasPrefix(iCloud + "/") { return "iCloud Drive/" + path.dropFirst(iCloud.count + 1) }
        return (path as NSString).abbreviatingWithTildeInPath
    }

    static func statusLine(_ status: FolderSync.Status, now: Date) -> String? {
        switch status {
        case .off:
            return nil
        case .syncing:
            return L("正在同步…", "Syncing…")
        case .waitingForDownload:
            return L("正在等 iCloud 云盘下载同步文件…", "Waiting for iCloud Drive to download the sync file…")
        case .unreadable:
            return L("同步文件暂时读不了（可能还没下载完），稍后再试。", "Can't read the sync file yet (it may still be downloading); trying again.")
        case .newer:
            return L("同步文件来自更新版本的 OpenTypeless。更新这个 App 才能继续同步。",
                     "The sync file is from a newer version of OpenTypeless. Update this app to keep syncing.")
        case let .failed(reason):
            return L("未能同步：\(reason)", "Couldn't sync: \(reason)")
        case let .synced(at, changes):
            let minutes = Int(max(0, now.timeIntervalSince(at)) / 60)
            let time = at.formatted(date: .omitted, time: .shortened)
            let when = minutes < 1 ? L("刚刚已同步", "Synced just now")
                : minutes < 60 ? L("\(minutes) 分钟前已同步", "Synced \(minutes) min ago")
                : L("已于 \(time) 同步", "Synced at \(time)")
            guard let changes, !changes.isEmpty else { return when }
            var parts: [String] = []
            if changes.added > 0 { parts.append(L("新增 \(changes.added) 项", "\(changes.added) added")) }
            if changes.updated > 0 { parts.append(L("更新 \(changes.updated) 项", "\(changes.updated) updated")) }
            if changes.removed > 0 { parts.append(L("移除 \(changes.removed) 项", "\(changes.removed) removed")) }
            if changes.overLimit == 1 {
                parts.append(L("1 个词超出词汇表上限，未添加", "1 term over the limit not added"))
            } else if changes.overLimit > 1 {
                parts.append(L("\(changes.overLimit) 个词超出词汇表上限，未添加", "\(changes.overLimit) terms over the limit not added"))
            }
            // WO-199: they stay in the folder, and come once there's room.
            let modes = changes.modesOverLimit
            if modes == 1 {
                parts.append(L("1 个模式超出上限（最多 \(CustomModes.limit) 个），未添加", "1 mode over the limit of \(CustomModes.limit) not added"))
            } else if modes > 1 {
                parts.append(L("\(modes) 个模式超出上限（最多 \(CustomModes.limit) 个），未添加",
                               "\(modes) modes over the limit of \(CustomModes.limit) not added"))
            }
            let list = parts.joined(separator: L("、", ", "))
            return L("\(when)：\(list)", "\(when): \(list)")
        }
    }
}
