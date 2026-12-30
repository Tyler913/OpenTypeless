// design-tokens: strict
// design-spacing: strict
import SwiftUI
import TypelessCore

/// General › Sync folder › Review… (WO-86, WO-89): the versions a conflict kept beside the value that won, newest first. Each says
/// what it is, what this Mac has and what was kept from where, with Use this (the kept value becomes a change made here,
/// so it wins on every computer at the next sync) and Dismiss (the kept value goes everywhere; the value stays). At most
/// `SyncFolder.keptListLimit` are listed, then "and 12 more". The list scrolls inside a fixed height, so the sheet stays
/// the same size however many there are. The same on Windows (`KeptVersionsDialog`).
struct KeptVersionsSheet: View {
    @ObservedObject private var sync = FolderSync.shared
    let close: () -> Void

    init(close: @escaping () -> Void) {
        self.close = close
    }

    /// The list's height: about four versions, then it scrolls.
    static let listHeight: CGFloat = 280
    static let width: CGFloat = 560

    private var versions: [SyncFolder.KeptVersion] { UISnapshots.syncKeptSample?.versions ?? sync.kept }
    private var names: [String: String] { UISnapshots.syncKeptSample?.names ?? sync.deviceNames }
    private var device: String { UISnapshots.syncKeptSample?.device ?? sync.device }
    private var listed: [SyncFolder.KeptVersion] { SyncFolder.listedKept(versions).listed }
    private var more: Int { SyncFolder.listedKept(versions).more }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.l) {
            VStack(alignment: .leading, spacing: Space.xs) {
                Text(L("保留的旧版本", "Older versions kept")).textStyle(.title2)
                Text(L("两台电脑在同步前改了同一项时，较新的改动生效，另一个版本保留在这里。用它，或者忽略它。",
                       "When two computers changed the same thing before they synced, the newer change won and the other was kept here. Use it, or dismiss it."))
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Card {
                ScrollView {
                    LazyVStack(alignment: .leading, spacing: 0) {
                        ForEach(listed) { version in
                            if version.id != listed.first?.id { CardDivider() }
                            row(version)
                        }
                        if more > 0 {
                            CardDivider()
                            Text(L("还有 \(more) 个", "and \(more) more"))
                                .textStyle(.detail)
                                .foregroundStyle(Sheet.secondary)
                                .padding(.horizontal, Space.m)
                                .padding(.vertical, Space.s)
                        }
                        if listed.isEmpty {
                            Text(L("没有保留的旧版本了。", "No older versions are kept now."))
                                .textStyle(.detail)
                                .foregroundStyle(Sheet.secondary)
                                .padding(Space.m)
                        }
                    }
                }
                .frame(height: Self.listHeight)
            }
            HStack {
                Spacer()
                Button(L("完成", "Done"), action: close).keyboardShortcut(.defaultAction)
            }
        }
        .padding(Space.xl)
        .frame(width: Self.width)
    }

    private func row(_ version: SyncFolder.KeptVersion) -> some View {
        let hasRoom = UISnapshots.syncKeptSample != nil || sync.hasRoom(version)
        return HStack(alignment: .center, spacing: Space.m) {
            VStack(alignment: .leading, spacing: 2) {
                Text(Self.title(version)).textStyle(.headline).lineLimit(1).truncationMode(.tail)
                Text(Self.hereLine(version))
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                Text(Self.keptLine(version, names: names, device: device))
                    .textStyle(.detail)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            // Enabled in the snapshot's sample too, so the picture looks as the sheet does (WO-92); `FolderSync.use` and
            // `dismiss` do nothing while the sample is set.
            // A deleted mode needs room to come back (WO-199).
            Button(L("用这个", "Use this")) { self.sync.use(version) }
                .disabled(!hasRoom)
                .help(hasRoom ? "" : CustomModes.Problem.full.message)
            Button(L("忽略", "Dismiss")) { self.sync.dismiss(version) }
        }
        .padding(.horizontal, Space.m)
        .padding(.vertical, Space.s)
    }

    /// "Snippet “addr”", "Writing style note".
    static func title(_ version: SyncFolder.KeptVersion) -> String {
        let name = version.name
        switch version.collection {
        case "vocabulary": return L("词汇“\(name)”", "Term “\(name)”")
        case "learned": return L("学到的词“\(name)”", "Learned term “\(name)”")
        case "forgotten": return L("忘记的词“\(name)”", "Forgotten term “\(name)”")
        case "starred": return StarredWordsText.name(name)
        case "snippets": return L("快捷短语“\(name)”", "Snippet “\(name)”")
        case "profiles": return L("应用设置“\(name)”", "App setting “\(name)”")
        case "sites": return L("网站设置“\(name)”", "Website setting “\(name)”")
        case "modes": return L("模式“\(name)”", "Mode “\(name)”")
        case "settings":
            return name == "styleNote" ? L("写作风格说明", "Writing style note") : L("整理规则", "Clean-up rules")
        case "aboutMe":
            // The card's name with its field's (WO-186).
            guard let field = AboutMe.Field(rawValue: name) else { return AboutMeText.heading }
            return AboutMeText.heading + L("：", ": ") + AboutMeText.title(field)
        default: return name
        }
    }

    /// A value as the list shows it: in quotation marks, or "(empty)".
    static func shown(_ text: String) -> String {
        text.isEmpty ? L("（空）", "(empty)") : L("“\(text)”", "“\(text)”")
    }

    /// "This Mac: “12 Oak St”", "This Mac: removed".
    static func hereLine(_ version: SyncFolder.KeptVersion) -> String {
        guard let here = SyncFolder.keptTexts(version).here else { return L("这台 Mac：已移除", "This Mac: removed") }
        let text = shown(here)
        return L("这台 Mac：\(text)", "This Mac: \(text)")
    }

    /// "Kept from Office-PC: “12 Oak Street”"; from this Mac (what it had when it joined), or from a computer the file
    /// doesn't name.
    static func keptLine(_ version: SyncFolder.KeptVersion, names: [String: String], device: String) -> String {
        let text = shown(SyncFolder.keptTexts(version).kept)
        if version.device == device { return L("保留自这台 Mac：\(text)", "Kept from this Mac: \(text)") }
        guard let name = names[version.device] else { return L("保留自另一台电脑：\(text)", "Kept from another computer: \(text)") }
        return L("保留自 \(name)：\(text)", "Kept from \(name): \(text)")
    }
}
