// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import Combine
import SwiftUI
import TypelessCore
import UniformTypeIdentifiers

// MARK: - Providers

/// What the providers part of AI providers keeps while the page is open (WO-100: held by `AIProvidersPage`, so Add
/// provider at the page's title and the list share it): the rows open, the providers shown since the page opened, so a
/// provider whose key was just cleared doesn't vanish under the pointer, and the one just added, whose key field takes the
/// focus as its row opens.
final class ProvidersModel: ObservableObject {
    @Published var expanded: Set<ProviderID> = []
    @Published var shown: Set<ProviderID> = []
    @Published var justAdded: ProviderID?
    /// Add a provider's list, folded by default (WO-107: the title's Add provider adds directly). Open in the crowded
    /// snapshot, so CI sees the bounded list; a landing on the section opens it.
    @Published var addOpen = false

    /// OpenRouter always (the one we recommend), then every provider set up or shown since the page opened, and those
    /// just removed whose Undo still stands, in their place.
    func listed(_ settings: AppSettings) -> [ProviderID] {
        ProviderID.allCases.filter {
            $0 == .openrouter || shown.contains($0) || settings.isSetUp($0) || settings.isPendingRemoval($0)
                || UISnapshots.removedProvider == $0
        }
    }

    /// The providers not on the page yet, in the Add menu's order: by what they do, then as listed.
    func available(_ settings: AppSettings) -> [ProviderID] {
        let listed = listed(settings)
        return ProviderGroup.allCases.flatMap { group in
            ProviderID.allCases.filter { $0.group == group && !listed.contains($0) }
        }
    }

    func add(_ id: ProviderID, settings: AppSettings) {
        settings.addProvider(id)
        shown.insert(id)
        expanded.insert(id)
        justAdded = id
    }
}

/// Add provider at AI providers' title (round 11 §1: the page's one quiet action): the providers not on the page yet, by
/// what they do. Nothing when every one is.
struct ProvidersAddMenu: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var model: ProvidersModel

    var body: some View {
        let available = model.available(settings)
        if !available.isEmpty {
            Menu {
                ForEach(ProviderGroup.allCases, id: \.self) { group in
                    let ids = available.filter { $0.group == group }
                    if !ids.isEmpty {
                        Section(group.title) {
                            ForEach(ids) { id in
                                Button(id.displayName) { model.add(id, settings: settings) }
                            }
                        }
                    }
                }
            } label: {
                Label(L("添加服务商", "Add provider"), systemImage: "plus")
            }
            .menuStyle(.button)
            .buttonStyle(SheetButtonStyle())
            .menuIndicator(.hidden)
            .fixedSize()
        }
    }
}

/// Your providers, the providers part of AI providers (WO-100; its own page before), in one column (round 11 §4): a list
/// of rows, one per provider (its mark, its name, what it's used for under it, and where it stands at the end: Key …a1b2,
/// Add key, Recommended or Failing); a row opens in place to its key, its address and Test. The cloud providers set up
/// (OpenRouter first, the one we recommend, then every one in use or with a key or address of its own), then those on
/// this computer or your own server with on-device recognition and the local ones to add, then the rest under Add a
/// provider, a row each with Add. Add provider at the page's title has the same (`ProvidersAddMenu`).
struct ProvidersPage: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    @ObservedObject var model: ProvidersModel
    /// ⌘Z on the page brings back the provider removed last (WO-79).
    @StateObject private var undoKeys = PageUndoKeys()

    /// The page's "?" (AI providers takes it).
    static var help: String {
        L("填写 API Key。语音转文字和文字整理可以使用不同的服务商。",
          "Add API keys. Speech to text and clean-up can use different providers.")
            + "\n\n" + L("上面列出已经设置的服务商：点开一个可以填写 Key 和接口地址、测试或移除。其他服务商在「添加服务商」下，点「添加」即可加入，也可以用顶部的「添加服务商」。",
                          "Your providers are listed first: open one to enter its key and address, test it or remove it. The others are under Add a provider: Add puts one on the page, as does Add provider at the top.")
            + "\n\n" + L("Key 只保存在这台 Mac 上，存放在只有你的账户能读取的文件里。",
                          "Keys stay on this Mac, in a file only your account can read.")
    }

    var body: some View {
        let listed = model.listed(settings)
        let available = model.available(settings)
        VStack(alignment: .leading, spacing: Space.xl) {
            // WO-51: every list on the page scrolls inside its panel past a few rows, with a search field over it, so
            // the page keeps its proportions however many providers there are. Yours open in place: room for one open.
            CardSection(title: Self.yourProvidersTitle) {
                BoundedList(items: listed.filter { $0.group != .local }, searchPrompt: Self.searchPrompt,
                            searchKey: Self.searchText, maxHeight: BoundedListMetrics.tallMaxHeight,
                            reveal: model.justAdded?.id) { id in
                    providerRow(id)
                }
            }
            // On this computer or your own server: on-device recognition, the local providers set up, then the local ones
            // not set up yet, a row each with Add (round 11a N2: local is its own section, Add rows included).
            CardSection(title: ProviderGroup.local.title) {
                OnDeviceRow(settings: settings, navigation: navigation)
                let local = listed.filter { $0.group == .local }
                if !local.isEmpty {
                    CardDivider()
                    rows(local)
                }
                addRows(available.filter { $0.group == .local }, afterFirst: true)
            }
            // The cloud providers not set up yet, a row each with Add, in the Add menu's order; what each does under its name.
            // Folded under one row with their count (WO-107), since the title's Add provider adds them too.
            let cloud = available.filter { $0.group != .local }
            if !cloud.isEmpty {
                CardSection(title: UiLines.addProvider) {
                    FoldRow(icon: "plus.circle", title: Self.moreTitle(cloud.count), summary: Self.moreSummary(cloud),
                            isOpen: $model.addOpen) {
                        EmptyView()
                    }
                    if model.addOpen {
                        CardDivider()
                        BoundedList(items: cloud, searchPrompt: Self.searchPrompt, searchKey: Self.searchText) { id in
                            AddProviderRow(id: id) { model.add(id, settings: settings) }
                        }
                        // Set in by the fold's indent, as every folded group's rows.
                        .padding(.leading, FoldIndent.rows)
                    }
                }
            }
        }
        .onAppear {
            // The crowded snapshot (WO-51) lists more as if they'd been added; nothing is saved.
            model.shown = Set(ProviderID.allCases.filter(settings.isSetUp)).union(UISnapshots.crowdedProviders)
            if !UISnapshots.crowdedProviders.isEmpty { model.addOpen = true }
            // Open only what needs a key now: a provider a step uses that has none (round 11: a quiet list).
            model.expanded = Set([settings.sttProvider, settings.polishProvider].filter { settings.isInUse($0) && !settings.isConfigured($0) })
            openForLanding()
            let appSettings = self.settings
            let providers = self.model
            undoKeys.undo = {
                guard let id = appSettings.newestPendingRemoval else { return false }
                appSettings.undoRemoval(id)
                providers.shown.insert(id)
                return true
            }
        }
        .pageUndoKeys(undoKeys)
        .onChange(of: landing?.serial) { openForLanding() }
    }

    @Environment(\.settingsLanding) private var landing

    static var yourProvidersTitle: String { L("你的服务商", "Your providers") }

    /// Add a provider's fold (WO-107): "14 more providers".
    static func moreTitle(_ count: Int) -> String {
        count == 1 ? L("另有 1 个服务商", "1 more provider") : L("另有 \(count) 个服务商", "\(count) more providers")
    }

    /// The fold's line while it's closed: the first few names ("OpenAI · Groq · Gemini · …").
    static func moreSummary(_ ids: [ProviderID]) -> String {
        let names = ids.prefix(3).map(\.displayName)
        return (names + (ids.count > 3 ? ["…"] : [])).joined(separator: " · ")
    }

    /// What a list's search field finds a provider by: its name, what it does and its identifier.
    static func searchText(_ id: ProviderID) -> String {
        "\(id.displayName) \(id.group.title) \(id.rawValue)"
    }

    static var searchPrompt: String { L("搜索服务商", "Search providers") }

    /// The rows of `ids`, a hairline between them.
    @ViewBuilder private func rows(_ ids: [ProviderID]) -> some View {
        ForEach(Array(ids.enumerated()), id: \.element) { index, id in
            if index > 0 { CardDivider() }
            providerRow(id)
        }
    }

    /// A provider set up, opening in place; one just removed, "Removed “OpenRouter” · Undo" in its place until Undo runs
    /// out (WO-71, WO-78). The `providers-removed-<lang>.png` snapshot shows one as removed without removing anything.
    @ViewBuilder private func providerRow(_ id: ProviderID) -> some View {
        if settings.isPendingRemoval(id) || UISnapshots.removedProvider == id {
            RemovedProviderRow(id: id) {
                settings.undoRemoval(id)
                model.shown.insert(id)
            }
            .id(id.id)
        } else {
            ProviderRow(settings: settings, id: id, expanded: Binding(
                get: { model.expanded.contains(id) },
                set: { if $0 { model.expanded.insert(id) } else { model.expanded.remove(id) } }
            ), focusKey: model.justAdded == id, onRemove: {
                // Stays open, so Undo brings it back as it was.
                model.shown.remove(id)
                if model.justAdded == id { model.justAdded = nil }
                UndoNotes.announce(RemovedProviderRow.text(id))
            })
            // Home's Fix and the clean-up step's Add key land on a provider's row by this identity (`SetupIssue`).
            .id(id.id)
        }
    }

    /// A row with Add for each of `ids`, a hairline between them (and above the first, `afterFirst`, below other rows).
    @ViewBuilder private func addRows(_ ids: [ProviderID], afterFirst: Bool) -> some View {
        ForEach(Array(ids.enumerated()), id: \.element) { index, id in
            if index > 0 || afterFirst { CardDivider() }
            AddProviderRow(id: id) { model.add(id, settings: settings) }
        }
    }

    /// A landing on a provider (Home's Fix, the steps' Add key: the provider's name as the section) opens its row; one on
    /// Add a provider (search) opens its fold.
    private func openForLanding() {
        if let anchor = landing?.anchor, anchor.page == .ai, anchor.section == UiLines.addProvider { model.addOpen = true }
        guard let anchor = landing?.anchor, anchor.page == .ai,
              let id = ProviderID.allCases.first(where: { $0.displayName == anchor.section }) else { return }
        model.shown.insert(id)
        model.expanded.insert(id)
    }
}

extension ProviderGroup {
    /// The heading of the providers of this group, in the Add menu, and what a provider not set up yet does.
    var title: String {
        switch self {
        case .both: return L("语音转文字和文字整理", "Speech to text and clean-up")
        case .chat: return L("文字整理", "Clean-up")
        case .speech: return L("语音转文字", "Speech to text")
        case .local: return L("本机或自建服务", "On this computer or your own server")
        }
    }
}

private enum ProviderRowMetrics {
    /// A provider's mark in its row (round 11: a row of the sheet, not round 9's 40 pt card header).
    static let markSide: CGFloat = 28
}

/// A provider set up (round 11 §4): a sheet's row that opens and closes as a whole, its mark, its name, what it's used
/// for under it, where it stands at its end and the fold's chevron; open, its key, its address and
/// a row of actions (where to get a key, the test's result, Remove, Test) set in under it as a fold's rows are.
private struct ProviderRow: View {
    @ObservedObject var settings: AppSettings
    let id: ProviderID
    @Binding var expanded: Bool
    /// The provider was just added: its key field takes the focus as the row opens.
    var focusKey = false
    /// Called once Remove has taken the provider off the page.
    var onRemove: () -> Void = {}
    @State private var testResult: (ok: Bool, text: String, color: Color)?
    @State private var testing = false
    @FocusState private var keyFocused: Bool
    @FocusState private var addressFocused: Bool
    /// The saved key is being changed: its field is drawn in place of the masked face (WO-71).
    @State private var editingKey = false
    /// The open fold's width and the wider of its two titles (API Key, Base URL), which the fields' one width comes from.
    @State private var foldWidth: CGFloat = 0
    @State private var titleWidth: CGFloat = 0
    @Environment(\.settingsLanding) private var landing

    /// A landing on this provider: its name as the section, no row.
    private var landsHere: Bool { landing?.anchor.page == .ai && landing?.anchor.section == id.displayName }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            Button { withAnimation(Motion.reduced ? nil : Motion.quick) { expanded.toggle() } } label: {
                HStack(spacing: Space.m) {
                    ProviderMark.view(id, size: ProviderRowMetrics.markSide)
                    VStack(alignment: .leading, spacing: 0) {
                        Text(id.displayName).textStyle(.body).foregroundStyle(Sheet.primary)
                        // Up to two lines (WO-63): "Used for speech to text and clean-up" was cut at 1180.
                        Text(usage).textStyle(.detail).foregroundStyle(Sheet.secondary)
                            .lineLimit(2).fixedSize(horizontal: false, vertical: true)
                    }
                    Spacer(minLength: Space.l)
                    status
                    Image(systemName: "chevron.right")
                        .font(.icon(IconSize.small, weight: .semibold))
                        .foregroundStyle(Sheet.secondary)
                        .rotationEffect(.degrees(expanded ? 90 : 0))
                        .frame(width: IconSize.medium, height: IconSize.medium)
                        .accessibilityHidden(true)
                }
                .padding(.vertical, Space.s)
                .frame(minHeight: RowMetrics.sheetMinHeight)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityValue(expanded ? L("已展开", "Expanded") : L("已收起", "Collapsed"))
            .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))

            if expanded {
                VStack(alignment: .leading, spacing: 0) {
                    CardDivider()
                    keyRow
                    CardDivider()
                    addressRow
                    CardDivider()
                    actions
                }
                .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { self.foldWidth = $0 }
                .background(alignment: .topLeading) {
                    // The two titles on one line each, measured and never drawn.
                    VStack(alignment: .leading, spacing: 0) {
                        Text(Self.keyTitle).textStyle(.rowTitle).lineLimit(1).fixedSize()
                        Text(Self.addressTitle).textStyle(.rowTitle).lineLimit(1).fixedSize()
                    }
                    .fixedSize()
                    .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { self.titleWidth = $0 }
                    .hidden()
                    .accessibilityHidden(true)
                }
                .padding(.leading, FoldIndent.rows)
            }
        }
    }

    /// Where the provider stands: Recommended (OpenRouter, the default, until it has a key or the user adds it), Add key
    /// (a provider that needs a key and has none), Not set (Custom without its address), Failing (after a failed test),
    /// Key set, or No key for one that needs none.
    @ViewBuilder private var status: some View {
        if !settings.isConfigured(id) {
            if id == .openrouter, settings.apiKey(for: id).isEmpty, !settings.addedProviders.contains(id.rawValue) {
                SheetStatus(text: L("推荐", "Recommended"), symbol: "star")
            } else if id.requiresKey {
                TintedStatus(text: L("去填写", "Add key"), symbol: "exclamationmark.triangle.fill", color: Brand.warning)
            } else {
                SheetStatus(text: L("未配置", "Not set"), symbol: nil)
            }
        } else if let testResult, !testResult.ok {
            TintedStatus(text: UiLines.failing, symbol: "xmark.octagon.fill", color: .red)
        } else if id.requiresKey {
            // The key's last four stand in the status, not under the name (round 11a M1): "✓ Key …a1b2".
            if let tail = ProviderKey.tail(settings.apiKey(for: id)) {
                SheetStatus(text: L("Key \(tail)", "Key \(tail)"))
                    .accessibilityLabel(L("已填写 Key", "Key set"))
            } else {
                SheetStatus(text: L("已填写 Key", "Key set"))
            }
        } else {
            SheetStatus(text: L("不用 Key", "No key"))
        }
    }

    static var keyTitle: String { L("API Key", "API Key") }
    static var addressTitle: String { L("接口地址", "Base URL") }

    /// The key's and the address's one width (WO-71: they had two edges and two widths in one group): what the open fold
    /// leaves beside the wider of the two titles, between the wide column's minimum and `ColumnWidth.address`. Both rows
    /// end at the fold's edge, so they share their leading edge too. The same on Windows.
    private var fieldWidth: CGFloat {
        guard foldWidth > 0 else { return ColumnWidth.wide }
        return min(ColumnWidth.address, max(ColumnWidth.wideMinimum, (foldWidth - Space.l - titleWidth).rounded(.down)))
    }

    /// The key: at rest, a saved one as "•••• 3f9a" in the text colour with a Saved check (WO-71), which a click turns
    /// back into the field; with none saved, the empty field asks to paste one ("Paste your API key"), never key-like
    /// text. The key itself is never drawn whole.
    private var keyRow: some View {
        let masked = KeyMask.masked(settings.savedAPIKey(for: id))
        return CardRow(title: Self.keyTitle,
                       subtitle: id == .openrouter && AppSettings.openRouterKeyFromEnvironment != nil
                           ? L("正在使用环境变量 OPENROUTER_API_KEY 中的 Key；没有设置这个变量时才用这里保存的 Key",
                               "Using the key in the OPENROUTER_API_KEY environment variable; the key saved here is used when it isn't set")
                           : nil) {
            HStack(spacing: Sheet.controlGap) {
                if let masked, !editingKey {
                    savedKeyFace(masked)
                } else {
                    SecureField(id.keyPlaceholder, text: Binding(
                        get: { settings.savedAPIKey(for: id) },
                        set: { settings.setAPIKey($0, for: id) }
                    ), prompt: Text(id.keyPlaceholder))
                    .labelsHidden()
                    .multilineTextAlignment(.leading)
                    .sheetField()
                    .focused($keyFocused)
                    .onAppear {
                        // A provider just added opens with its key field ready to paste into; a saved key being changed too.
                        if focusKey || editingKey { DispatchQueue.main.async { self.keyFocused = true } }
                    }
                    // Typed into, the field stays a field (a first letter mustn't turn it into the face); left, the
                    // face comes back over what's saved.
                    .onChange(of: keyFocused) { _, focused in
                        self.editingKey = focused
                    }
                }
                Button(L("粘贴", "Paste")) {
                    if let text = NSPasteboard.general.string(forType: .string) {
                        settings.setAPIKey(text, for: id)
                        self.editingKey = false
                    }
                }
            }
            .frame(width: fieldWidth)
        }
    }

    /// A saved key at rest, drawn as the field is (its fill, height and corners): its last four, and Saved at the end.
    private func savedKeyFace(_ masked: String) -> some View {
        Button {
            self.editingKey = true
        } label: {
            HStack(spacing: Space.s) {
                Text(verbatim: masked)
                    .textStyle(.body)
                    .foregroundStyle(Sheet.primary)
                    .lineLimit(1)
                Spacer(minLength: Space.xs)
                HStack(spacing: Space.xs) {
                    Image(systemName: "checkmark")
                        .font(.icon(IconSize.small, weight: .medium))
                    Text(L("已保存", "Saved")).textStyle(.detail).lineLimit(1)
                }
                .foregroundStyle(Sheet.secondary)
                .fixedSize()
            }
            .padding(.horizontal, Space.s)
            .frame(maxWidth: .infinity, alignment: .leading)
            .frame(height: Sheet.controlHeight)
            .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help(L("点按可更换 Key", "Click to change the key"))
        .accessibilityLabel(Self.keyTitle)
        .accessibilityValue(L("已保存", "Saved"))
        .accessibilityHint(L("点按可更换 Key", "Click to change the key"))
    }

    /// The address, and at rest (not being edited) its value drawn over the field cut in the middle where it doesn't fit,
    /// "https://openrou…/api/v1" (round 13a: in German at the narrow width the field clipped it mid-glyph). The field's
    /// own text is clear meanwhile and comes back with the focus, so a click edits as ever; the face lets clicks through
    /// and VoiceOver reads the field. The whole address in the tooltip. Windows draws the same face, cut at the end.
    private var addressRow: some View {
        let address = settings.baseURL(for: id)
        let atRest = !addressFocused && !address.isEmpty
        let font = TextStyle.detail.font().monospaced()
        return CardRow(title: Self.addressTitle) {
            HStack(spacing: Sheet.controlGap) {
                TextField(id == .custom ? "http://localhost:8000/v1" : id.defaultBaseURL, text: Binding(
                    get: { settings.baseURL(for: id) },
                    set: { settings.setBaseURL($0, for: id) }
                ), prompt: Text(id == .custom ? "http://localhost:8000/v1" : id.defaultBaseURL))
                .labelsHidden()
                .multilineTextAlignment(.leading)
                // Monospaced at the detail size, so the address reads no heavier than the key beside it (round 11a N5).
                .font(font)
                .foregroundStyle(atRest ? Color.clear : Sheet.primary)
                .focused($addressFocused)
                .sheetField()
                .overlay(alignment: .leading) {
                    if atRest {
                        Text(verbatim: address)
                            .font(font)
                            .foregroundStyle(Sheet.primary)
                            .lineLimit(1)
                            .truncationMode(.middle)
                            .padding(.horizontal, Space.s)
                            .allowsHitTesting(false)
                            .accessibilityHidden(true)
                    }
                }
                .help(address)
                if id != .custom, settings.baseURL(for: id) != id.defaultBaseURL {
                    Button(L("恢复默认", "Reset")) { settings.setBaseURL(id.defaultBaseURL, for: id) }
                }
            }
            // The key's width and edge (WO-71): as wide as the fold allows beside the wider title, up to 360 (WO-63: the
            // default address whole from 1180 up), at least the wide column's minimum.
            .frame(width: fieldWidth)
        }
    }

    /// Where to get a key (or what the provider needs instead), the test's result, Remove and Test.
    private var actions: some View {
        HStack(spacing: Sheet.controlGap) {
            if let url = id.keysURL {
                // A text link, as Remove and Windows draw it (round 11a M2): not the section's filled button.
                Link(destination: url) {
                    Label {
                        Text(L("获取 API Key", "Get an API key"))
                    } icon: {
                        Image(systemName: "arrow.up.right")
                            .font(.icon(IconSize.small, weight: .medium))
                            .foregroundStyle(Sheet.secondary)
                    }
                }
                .buttonStyle(SheetLinkButtonStyle(style: .detail))
                .help(url.absoluteString)
            } else {
                Text(id.isLocal
                     ? L("运行在这台电脑上，不需要 API Key", "Runs on this computer; no API key needed")
                     : L("任何兼容 OpenAI 接口的服务：/audio/transcriptions 与 /chat/completions",
                         "Any OpenAI-compatible server: /audio/transcriptions and /chat/completions"))
                    .textStyle(.detail).foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: Space.s)
            if let testResult {
                Label(testResult.text, systemImage: testResult.ok ? "checkmark.circle.fill" : "xmark.octagon.fill")
                    .textStyle(.detail)
                    .foregroundStyle(testResult.color)
                    .lineLimit(2)
                    .help(testResult.text)
            }
            // A provider a step uses stays: switch the step to another one first. Undo stands for 10 s in the row's place,
            // and only then is the key deleted (WO-71).
            Button(L("移除", "Remove"), role: .destructive) {
                settings.removeProvider(id)
                if settings.isPendingRemoval(id) { onRemove() }
            }
            .buttonStyle(SheetLinkButtonStyle(style: .body))
            // OpenRouter stays listed: with nothing set up there's nothing to remove.
            .disabled(settings.isInUse(id) || !settings.isSetUp(id))
            .help(settings.isInUse(id)
                  ? L("正在使用，先在上面换成别的服务商", "In use: choose another provider above first")
                  : L("移除这个服务商和它的 API Key", "Removes this provider and its API key"))
            .accessibilityHint(L("10 秒内可以撤销", "You can undo this for 10 seconds"))
            Button(testing ? L("测试中…", "Testing…") : L("测试连接", "Test")) { test() }
                .help(L("检查 API Key，并测三次往返延迟取中位数", "Checks the API key and times three round trips (median)"))
                .disabled(testing || settings.endpoint(for: id) == nil)
        }
        .padding(.vertical, RowMetrics.sheetVerticalPadding)
        .frame(minHeight: RowMetrics.sheetMinHeight)
    }

    /// The line under the name: what the provider is used for now, or else what it can do here.
    private var usage: String {
        let stt = settings.speechEngine == .provider && settings.sttProvider == id
        let chat = settings.polishEnabled && settings.polishProvider == id
        switch (stt, chat) {
        case (true, true): return L("用于语音转文字和文字整理", "Used for speech to text and clean-up")
        case (true, false): return L("用于语音转文字", "Used for speech to text")
        case (false, true): return L("用于文字整理", "Used for clean-up")
        case (false, false):
            if id.supportsSTT && id.supportsChat { return L("可用于语音转文字和文字整理", "Can do speech to text and clean-up") }
            return id.supportsSTT ? L("仅语音转文字", "Speech to text only") : L("仅文字整理", "Clean-up only")
        }
    }

    private func test() {
        guard let endpoint = settings.endpoint(for: id) else { return }
        testing = true
        testResult = nil
        Task {
            defer { testing = false }
            do {
                // Three round trips; the median latency shows how quickly this provider answers from here.
                let check = try await APIClient(endpoint: endpoint).checkConnection()
                let color: Color = switch check.speed {
                case .fast: .green
                case .fine: .orange
                case .slow: .red
                }
                testResult = (true, check.summary, color)
            } catch {
                testResult = (false, APIError.from(error).localizedDescription, .red)
            }
        }
    }
}

/// A provider just removed (WO-71), in its row's place for `PendingRemovals.undoWindow` (10 s): the app's one Undo look
/// (`UndoNote`, WO-78), "Removed “OpenRouter” · Undo", the arrow in the marks' column so the message starts where the
/// names do. Undo brings the provider back with its key and address (nothing saved had changed); then it goes. Windows
/// draws the same.
private struct RemovedProviderRow: View {
    let id: ProviderID
    let undo: () -> Void

    static func text(_ id: ProviderID) -> String { UndoNotes.removed(id.displayName) }

    var body: some View {
        HStack(spacing: 0) {
            UndoNote(message: Self.text(id), iconWidth: ProviderRowMetrics.markSide, iconGap: Space.m, undo: undo)
            Spacer(minLength: Space.l)
        }
        .padding(.vertical, Space.s)
        .frame(minHeight: RowMetrics.sheetMinHeight)
        .accessibilityElement(children: .contain)
    }
}

/// A status that needs noticing (Add key, Failing): `SheetStatus`'s shape in the state's colour.
private struct TintedStatus: View {
    let text: String
    let symbol: String
    let color: Color

    var body: some View {
        HStack(spacing: Space.xs) {
            Image(systemName: symbol)
                .font(.icon(IconSize.small, weight: .medium))
                .accessibilityHidden(true)
            Text(text).textStyle(.body).lineLimit(1)
        }
        .foregroundStyle(color)
        .fixedSize()
        .accessibilityElement(children: .combine)
    }
}

/// On-device recognition, first under On this computer or your own server: the speech recognition built into macOS, no
/// key and no provider to set up. It says whether speech to text uses it, and "Speech to text ›" goes up to where it's
/// chosen (Engine), on the same page since WO-100.
private struct OnDeviceRow: View {
    @ObservedObject var settings: AppSettings
    let navigation: SettingsNavigation

    var body: some View {
        HStack(spacing: Space.m) {
            GlyphMark(symbol: "laptopcomputer", size: ProviderRowMetrics.markSide)
            VStack(alignment: .leading, spacing: 0) {
                Text(L("设备端", "On-device")).textStyle(.body).foregroundStyle(Sheet.primary)
                Text(settings.speechEngine == .onDevice
                     ? L("用于语音转文字", "Used for speech to text")
                     : L("免费、离线；准确率不如云端模型。", "Free and offline; less accurate than cloud models."))
                    .textStyle(.detail).foregroundStyle(Sheet.secondary)
                    .lineLimit(2).fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: Space.l)
            // "Speech to text ›": the chevron says it goes elsewhere (round 13a: a bare word read as a status). As Windows.
            Button {
                navigation.land(on: SettingsAnchor(page: .ai, section: L("语音转文字", "Speech to text"),
                                                   row: L("转写方式", "Engine")))
            } label: {
                HStack(spacing: Space.xs) {
                    Text(L("语音转文字", "Speech to text"))
                    Image(systemName: "chevron.right")
                        .font(.icon(IconSize.small, weight: .semibold))
                        .imageScale(.small)
                        .accessibilityHidden(true)
                }
            }
            .buttonStyle(SheetLinkButtonStyle(style: .body))
            .accessibilityLabel(L("语音转文字", "Speech to text"))
            .help(L("转写方式", "Engine"))
        }
        .padding(.vertical, Space.s)
        .frame(minHeight: RowMetrics.sheetMinHeight)
        .accessibilityElement(children: .contain)
    }
}

/// A provider not set up yet (round 11: a sheet's row in place of round 9's tile): its mark, its name, what it does under
/// it, and Add at its end. The whole row is the button and Add is quiet text that brightens on hover (round 11a N1: no
/// column of filled pills beside the coloured marks).
private struct AddProviderRow: View {
    let id: ProviderID
    let add: () -> Void
    @State private var hovering = false

    var body: some View {
        Button(action: add) {
            HStack(spacing: Space.m) {
                ProviderMark.view(id, size: ProviderRowMetrics.markSide)
                VStack(alignment: .leading, spacing: 0) {
                    Text(id.displayName).textStyle(.body).foregroundStyle(Sheet.primary)
                    Text(Self.line(id)).textStyle(.detail).foregroundStyle(Sheet.secondary)
                        .lineLimit(2).fixedSize(horizontal: false, vertical: true)
                }
                Spacer(minLength: Space.l)
                Label(L("添加", "Add"), systemImage: "plus")
                    .labelStyle(.titleAndIcon)
                    .textStyle(.body)
                    .foregroundStyle(hovering ? Sheet.primary : Sheet.secondary)
                    .fixedSize()
            }
            .padding(.vertical, Space.s)
            .frame(minHeight: RowMetrics.sheetMinHeight)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .onHover { hovering = $0 }
        .accessibilityLabel(Self.addLabel(id))
    }

    /// What it does: its group for a cloud provider; under On this computer or your own server, where it runs.
    static func line(_ id: ProviderID) -> String {
        if id.isLocal { return L("运行在这台电脑上，不需要 API Key", "Runs on this computer; no API key needed") }
        if id.group == .local { return L("任何兼容 OpenAI 接口的服务", "Any OpenAI-compatible server") }
        return id.group.title
    }

    /// "Add DeepSeek": the button's name for VoiceOver.
    static func addLabel(_ id: ProviderID) -> String { L("添加 \(id.displayName)", "Add \(id.displayName)") }
}

/// A key as a set-up provider's status shows it, never whole: its last four ("…a1b2"); a short key shows only dots.
/// The same on Windows.
enum ProviderKey {
    static func tail(_ key: String) -> String? {
        let trimmed = key.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        guard trimmed.count >= 12 else { return "••••" }
        return "…" + String(trimmed.suffix(4))
    }
}
