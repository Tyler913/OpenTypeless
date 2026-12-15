// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import Combine
import SwiftUI
import TypelessCore
import UniformTypeIdentifiers

// MARK: - Providers

/// Your providers (round 9 §4.8: OpenRouter first, marked Recommended until it has a key or is added, then every one set
/// up: in use, or with a key or address of its own), a card each, under a title with a chip counting the ones connected;
/// then "Add a provider", the rest as compact tiles under their groups (what they do), each tile one Add button. Add
/// provider at the end of the masthead has the same, for a long page (round 9b: the chip left the masthead, whose line
/// it cut).
struct ProvidersPage: View {
    @ObservedObject var settings: AppSettings
    @State private var expanded: Set<ProviderID> = []
    /// Shown since the page opened, so a provider whose key was just cleared doesn't vanish under the pointer.
    @State private var shown: Set<ProviderID> = []
    /// The provider just added, whose key field takes the focus as its card opens.
    @State private var justAdded: ProviderID?

    var body: some View {
        PageScaffold(page: .providers,
                     help: L("填写 API Key。语音转文字和文字整理可以使用不同的服务商。",
                             "Add API keys. Speech-to-text and clean-up can use different providers.")
                         + "\n\n" + L("上面的卡片是已经设置的服务商：点开可以填写 Key 和接口地址、测试或移除。下面按用途列出其他服务商，点「添加」即可加入，也可以用顶部的「添加服务商」。",
                                       "The cards are the providers you've set up: open one to enter its key and address, test it or remove it. The others are listed under them by what they do: Add puts one on the page, as does Add provider at the top.")
                         + "\n\n" + L("Key 只保存在这台 Mac 上，存放在只有你的账户能读取的文件里。",
                                       "Keys stay on this Mac, in a file only your account can read."),
                     masthead: PageHue.subtitle(.providers)) {
            if !available.isEmpty { addMenu }
        } content: {
            // The hero: your providers, a card each, closer together than the sections under them (WO-35), the count of
            // those connected at the end of their title.
            VStack(alignment: .leading, spacing: Space.s) {
                HStack(spacing: Space.s) {
                    SectionTitle(title: Self.yourProvidersTitle)
                    Spacer(minLength: Space.m)
                    MetaChip(text: UiLines.connectedCount("\(connectedCount)"), symbol: "checkmark.circle.fill")
                }
                VStack(alignment: .leading, spacing: Space.m) {
                    ForEach(listed) { id in
                        ProviderCard(settings: settings, id: id, expanded: Binding(
                            get: { expanded.contains(id) },
                            set: { if $0 { expanded.insert(id) } else { expanded.remove(id) } }
                        ), focusKey: justAdded == id, onRemove: {
                            shown.remove(id)
                            expanded.remove(id)
                        })
                        // Home's Fix and the Models page's Add key land on a provider's card by this identity (`SetupIssue`).
                        .id(id.id)
                    }
                }
            }
            // The providers not set up yet: a compact tile each, three to a row, under a caption for each group with any
            // left, in the Add menu's order. The caption says what they do.
            if !available.isEmpty {
                VStack(alignment: .leading, spacing: Space.s) {
                    SectionTitle(title: UiLines.addProvider)
                    ForEach(ProviderGroup.allCases, id: \.self) { group in
                        let ids = available.filter { $0.group == group }
                        if !ids.isEmpty {
                            Text(group.title)
                                .font(TextStyle.caption.font().weight(.semibold)) // a weight variant of caption, never another size
                                .foregroundStyle(.secondary)
                                .padding(.leading, RowMetrics.inset)
                                .padding(.top, Space.xs)
                                .accessibilityAddTraits(.isHeader)
                            LazyVGrid(columns: [GridItem(.adaptive(minimum: ProviderTile.minWidth), spacing: Space.m)],
                                      alignment: .leading, spacing: Space.m) {
                                ForEach(ids) { id in
                                    ProviderTile(id: id) { add(id) }
                                }
                            }
                        }
                    }
                }
            }
        }
        .onAppear {
            expanded = [settings.sttProvider, settings.polishProvider]
            shown = Set(ProviderID.allCases.filter(settings.isSetUp))
        }
    }

    static var yourProvidersTitle: String { L("你的服务商", "Your providers") }

    /// OpenRouter always (the one we recommend), then every provider set up or shown since the page opened.
    private var listed: [ProviderID] {
        ProviderID.allCases.filter { $0 == .openrouter || shown.contains($0) || settings.isSetUp($0) }
    }

    /// The providers listed that work: set up, and with what they need (a key, an address).
    private var connectedCount: Int {
        listed.filter { settings.isSetUp($0) && settings.isConfigured($0) }.count
    }

    /// The providers not on the page yet, in the Add menu's order: by what they do, then as listed.
    private var available: [ProviderID] {
        ProviderGroup.allCases.flatMap { group in
            ProviderID.allCases.filter { $0.group == group && !listed.contains($0) }
        }
    }

    private var addMenu: some View {
        Menu {
            ForEach(ProviderGroup.allCases, id: \.self) { group in
                let ids = available.filter { $0.group == group }
                if !ids.isEmpty {
                    Section(group.title) {
                        ForEach(ids) { id in
                            Button(id.displayName) { add(id) }
                        }
                    }
                }
            }
        } label: {
            Label(L("添加服务商", "Add provider"), systemImage: "plus")
        }
        .fixedSize()
    }

    private func add(_ id: ProviderID) {
        settings.addProvider(id)
        shown.insert(id)
        expanded.insert(id)
        justAdded = id
    }
}

/// A provider not set up yet, as a compact tile (round 9 §4.8), the whole tile one Add button (round 9b): at least 56 tall
/// on the card's fill, its mark at 28, its name in full on up to two lines (with "No key needed" for the local ones: the
/// group says what the others do) and a plus at its end, which fills while the pointer is over the tile.
private struct ProviderTile: View {
    let id: ProviderID
    let add: () -> Void
    @State private var hovering = false

    /// The narrowest a tile gets: three to a row in the page's column, two in a narrow window.
    static let minWidth: CGFloat = 180
    static let height: CGFloat = 56

    var body: some View {
        Button(action: add) {
            Card {
                HStack(spacing: Space.s) {
                    ProviderMark.view(id, size: 28)
                    VStack(alignment: .leading, spacing: 2) {
                        Text(id.displayName)
                            .textStyle(.body)
                            .foregroundStyle(.primary)
                            .lineLimit(2)
                            .multilineTextAlignment(.leading)
                            .fixedSize(horizontal: false, vertical: true)
                        if id.isLocal {
                            Text(L("不需要 Key", "No key needed")).textStyle(.caption).foregroundStyle(.secondary).lineLimit(1)
                        }
                    }
                    Spacer(minLength: Space.xs)
                    Image(systemName: hovering ? "plus.circle.fill" : "plus.circle")
                        .font(.icon(IconSize.medium))
                        .foregroundStyle(Brand.ink)
                        .accessibilityHidden(true)
                }
                .padding(.horizontal, Space.m)
                .padding(.vertical, Space.s)
                .frame(maxWidth: .infinity, minHeight: Self.height, alignment: .leading)
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .onHover { hovering = $0 }
        .help(Self.addLabel(id))
        .accessibilityLabel(Self.addLabel(id))
    }

    /// "Add DeepSeek": the tile's name for VoiceOver and its tooltip.
    static func addLabel(_ id: ProviderID) -> String { L("添加 \(id.displayName)", "Add \(id.displayName)") }
}

extension ProviderGroup {
    /// The heading of the providers of this group, in the Add menu and over their rows on the page.
    var title: String {
        switch self {
        case .both: return L("语音转文字和文字整理", "Speech-to-text and clean-up")
        case .chat: return L("文字整理", "Clean-up")
        case .speech: return L("语音转文字", "Speech to text")
        case .local: return L("本机或自建服务", "On this computer or your own server")
        }
    }
}

/// A provider that's connected (round 9 §4.8): its header row, 64 tall (its mark at 40 on its hue, the name in title3,
/// what it's used for and its key, masked, a status chip, the chevron) and, open, its fields on one label column under
/// the name, then a footer row with the link to its keys and Remove and Test, a hairline at the text's edge between the
/// three.
private struct ProviderCard: View {
    @ObservedObject var settings: AppSettings
    let id: ProviderID
    @Binding var expanded: Bool
    /// The provider was just added: its key field takes the focus as the card opens.
    var focusKey = false
    /// Called once Remove has taken the provider off the page.
    var onRemove: () -> Void = {}
    @State private var testResult: (ok: Bool, text: String, color: Color)?
    @State private var testing = false
    @FocusState private var keyFocused: Bool

    var body: some View {
        Card {
            Button { withAnimation(Motion.reduced ? nil : Motion.quick) { expanded.toggle() } } label: {
                HStack(spacing: 0) {
                    ProviderMark.view(id, size: ProviderCardMetrics.markSide).padding(.trailing, Space.m)
                    VStack(alignment: .leading, spacing: 2) {
                        Text(id.displayName).textStyle(.title3)
                        Text(subtitle).textStyle(.caption).foregroundStyle(.secondary).lineLimit(1)
                    }
                    Spacer(minLength: Space.m)
                    status.padding(.trailing, Space.m)
                    // The fold's chevron, as Models' groups draw theirs.
                    Image(systemName: "chevron.right")
                        .font(.icon(IconSize.small, weight: .semibold))
                        .foregroundStyle(.secondary)
                        .rotationEffect(.degrees(expanded ? 90 : 0))
                        .frame(width: IconSize.medium, height: IconSize.medium)
                }
                .padding(.horizontal, RowMetrics.inset)
                .padding(.vertical, Space.m)
                .frame(minHeight: ProviderCardMetrics.headerHeight)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityValue(expanded ? L("已展开", "Expanded") : L("已收起", "Collapsed"))

            if expanded {
                CardDivider()
                fields
                    .padding(.leading, ProviderCardMetrics.textInset)
                    .padding(.trailing, RowMetrics.inset)
                    .padding(.vertical, Space.m)
                CardDivider()
                footer
                    .padding(.leading, ProviderCardMetrics.textInset)
                    .padding(.trailing, RowMetrics.inset)
                    .padding(.vertical, RowMetrics.verticalPadding)
                    .frame(minHeight: RowMetrics.minHeight)
            }
        }
    }

    /// Where the provider stands: Recommended (OpenRouter, the default, until it has a key or the user adds it: it counts
    /// as set up while a step uses it, so `isSetUp` never let the chip show), Not set (a provider the user added, still
    /// without its key), Failing (after a failed test) or Connected.
    @ViewBuilder private var status: some View {
        if !settings.isConfigured(id) {
            if id == .openrouter, settings.apiKey(for: id).isEmpty, !settings.addedProviders.contains(id.rawValue) {
                MetaChip(text: L("推荐", "Recommended"), symbol: "star.fill", symbolColor: Brand.ink)
            } else {
                MetaChip(text: L("未配置", "Not set"), symbol: "circle.fill", symbolColor: .orange)
            }
        } else if let testResult, !testResult.ok {
            MetaChip(text: UiLines.failing, symbol: "xmark.octagon.fill", symbolColor: .red)
        } else {
            MetaChip(text: L("已连接", "Connected"), symbol: "checkmark")
        }
    }

    /// What the provider is used for, then its key, masked ("sk-or-v1-…a1b2").
    private var subtitle: String {
        guard let key = ProviderKey.masked(settings.apiKey(for: id)) else { return usage }
        return "\(usage) · \(key)"
    }

    /// The key and the address, their labels on one column, and the environment variable's note under the key's field.
    private var fields: some View {
        VStack(alignment: .leading, spacing: Space.m) {
            FieldRow(label: L("API Key", "API Key")) {
                SecureField(id.keyPlaceholder, text: Binding(
                    get: { settings.savedAPIKey(for: id) },
                    set: { settings.setAPIKey($0, for: id) }
                ), prompt: Text(id.keyPlaceholder))
                .labelsHidden()
                .multilineTextAlignment(.leading)
                .textFieldStyle(.roundedBorder)
                .focused($keyFocused)
                .onAppear {
                    // A provider just added opens with its key field ready to paste into.
                    if focusKey { DispatchQueue.main.async { keyFocused = true } }
                }
                Button(L("粘贴", "Paste")) {
                    if let text = NSPasteboard.general.string(forType: .string) { settings.setAPIKey(text, for: id) }
                }
                .rowButton()
            }
            if id == .openrouter, AppSettings.openRouterKeyFromEnvironment != nil {
                FieldRow(label: nil) {
                    Text(L("正在使用环境变量 OPENROUTER_API_KEY 中的 Key；没有设置这个变量时才用这里保存的 Key",
                           "Using the key in the OPENROUTER_API_KEY environment variable; the key saved here is used when it isn't set"))
                        .textStyle(.caption)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            FieldRow(label: L("接口地址", "Base URL")) {
                TextField(id == .custom ? "http://localhost:8000/v1" : id.defaultBaseURL, text: Binding(
                    get: { settings.baseURL(for: id) },
                    set: { settings.setBaseURL($0, for: id) }
                ), prompt: Text(id == .custom ? "http://localhost:8000/v1" : id.defaultBaseURL))
                .labelsHidden()
                .multilineTextAlignment(.leading)
                .textFieldStyle(.roundedBorder)
                .font(TextStyle.body.font().monospaced())
                if id != .custom, settings.baseURL(for: id) != id.defaultBaseURL {
                    Button(L("恢复默认", "Reset")) { settings.setBaseURL(id.defaultBaseURL, for: id) }
                        .rowButton()
                }
            }
        }
    }

    /// Where to get a key (or what the provider needs instead), the test's result, Remove and Test.
    private var footer: some View {
        HStack(spacing: Space.m) {
            if let url = id.keysURL {
                Link(destination: url) {
                    Label(L("获取 API Key", "Get an API key"), systemImage: "arrow.up.right.square")
                        .textStyle(.body)
                        .foregroundStyle(Brand.ink)
                }
                // An ink link (not the system accent), recognisable by its ↗ glyph, as in the onboarding.
                .tint(Brand.ink)
            } else {
                Text(id.isLocal
                     ? L("运行在这台电脑上，不需要 API Key", "Runs on this computer; no API key needed")
                     : L("任何兼容 OpenAI 接口的服务：/audio/transcriptions 与 /chat/completions",
                         "Any OpenAI-compatible server: /audio/transcriptions and /chat/completions"))
                    .textStyle(.caption).foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: Space.s)
            if let testResult {
                Label(testResult.text, systemImage: testResult.ok ? "checkmark.circle.fill" : "xmark.octagon.fill")
                    .textStyle(.caption)
                    .foregroundStyle(testResult.color)
                    .lineLimit(2)
                    .help(testResult.text)
            }
            // A provider a step uses stays: switch the step to another one first.
            Button(L("移除", "Remove"), role: .destructive) {
                settings.removeProvider(id)
                onRemove()
            }
            .rowButton()
            // OpenRouter stays listed: with nothing set up there's nothing to remove.
            .disabled(settings.isInUse(id) || !settings.isSetUp(id))
            .help(settings.isInUse(id)
                  ? L("正在使用，先在「模型」里换成别的服务商", "In use: choose another provider under Models first")
                  : L("移除这个服务商和它的 API Key", "Removes this provider and its API key"))
            Button(testing ? L("测试中…", "Testing…") : L("测试连接", "Test")) { test() }
                .rowButton()
                .help(L("检查 API Key，并测三次往返延迟取中位数", "Checks the API key and times three round trips (median)"))
                .disabled(testing || settings.endpoint(for: id) == nil)
        }
    }

    /// The line under the name: what the provider is used for now, or else what it can do here.
    private var usage: String {
        let stt = settings.speechEngine == .provider && settings.sttProvider == id
        let chat = settings.polishEnabled && settings.polishProvider == id
        switch (stt, chat) {
        case (true, true): return L("用于语音转文字和文字整理", "Used for speech-to-text and clean-up")
        case (true, false): return L("用于语音转文字", "Used for speech-to-text")
        case (false, true): return L("用于文字整理", "Used for clean-up")
        case (false, false):
            if id.supportsSTT && id.supportsChat { return L("可用于语音转文字和文字整理", "Can do speech-to-text and clean-up") }
            return id.supportsSTT ? L("仅语音转文字", "Speech-to-text only") : L("仅文字整理", "Clean-up only")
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

/// A provider's field and what goes with it (Paste, Reset) beside its label; nil `label` keeps the label column empty, for
/// a note under the field above.
private struct FieldRow<Content: View>: View {
    let label: String?
    @ViewBuilder var content: Content

    /// Every FieldRow's label: each row's label column is as wide as the widest of them in the current language, never
    /// under 96, so the fields start in line and no label is cut.
    static var labels: [String] { [L("API Key", "API Key"), L("接口地址", "Base URL")] }

    var body: some View {
        HStack(spacing: Space.s) {
            ZStack(alignment: .leading) {
                ForEach(Self.labels, id: \.self) { Text($0).hidden() }
                if let label { Text(label).foregroundStyle(.secondary) }
            }
            .textStyle(.body)
            .lineLimit(1)
            .fixedSize()
            .frame(minWidth: 96, alignment: .leading)
            .accessibilityHidden(label == nil)
            content
        }
    }
}

private enum ProviderCardMetrics {
    /// A connected provider's mark (round 9 §4.8).
    static let markSide: CGFloat = 40
    /// Its header row.
    static let headerHeight: CGFloat = 64
    /// Where its fields and footer start: under the name, past the mark and its gap.
    static let textInset: CGFloat = RowMetrics.inset + markSide + Space.m
}

/// A key as the card shows it, never whole: its prefix up to the last "-" in its first ten characters ("sk-or-v1-"), then
/// its last four ("sk-or-v1-…a1b2"); a short key shows only dots. The same on Windows.
enum ProviderKey {
    static func masked(_ key: String) -> String? {
        let trimmed = key.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        guard trimmed.count >= 12 else { return "••••" }
        let head = String(trimmed.prefix(10))
        let prefix = head.lastIndex(of: "-").map { String(head[...$0]) } ?? ""
        return prefix + "…" + String(trimmed.suffix(4))
    }
}
