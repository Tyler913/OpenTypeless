// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import Combine
import SwiftUI
import TypelessCore
import UniformTypeIdentifiers

// MARK: - Providers

/// The providers that are set up (in use, or with a key or address of their own), then the rest under their groups (what
/// they do), a row each with Add, as Internet Accounts lists what you could add; Add provider at the end of the title
/// has the same, for a long page.
struct ProvidersPage: View {
    @ObservedObject var settings: AppSettings
    @State private var expanded: Set<ProviderID> = []
    /// Shown since the page opened, so a provider whose key was just cleared doesn't vanish under the pointer.
    @State private var shown: Set<ProviderID> = []

    var body: some View {
        PageScaffold(page: .providers,
                     help: L("填写 API Key。语音转文字和文字整理可以使用不同的服务商。",
                             "Add API keys. Speech-to-text and clean-up can use different providers.")
                         + "\n\n" + L("上面的卡片是已经设置的服务商：点开可以填写 Key 和接口地址、测试或移除。下面按用途列出其他服务商，点「添加」即可加入，也可以用顶部的「添加服务商」。",
                                       "The cards are the providers you've set up: open one to enter its key and address, test it or remove it. The others are listed under them by what they do: Add puts one on the page, as does Add provider at the top.")
                         + "\n\n" + L("Key 只保存在这台 Mac 上，存放在只有你的账户能读取的文件里。",
                                       "Keys stay on this Mac, in a file only your account can read.")) {
            if !available.isEmpty { addMenu }
        } content: {
            // The providers set up, a card each, closer together than the sections under them (WO-35): one group.
            if !listed.isEmpty {
                VStack(alignment: .leading, spacing: Space.m) {
                    ForEach(listed) { id in
                        ProviderCard(settings: settings, id: id, expanded: Binding(
                            get: { expanded.contains(id) },
                            set: { if $0 { expanded.insert(id) } else { expanded.remove(id) } }
                        ), onRemove: {
                            shown.remove(id)
                            expanded.remove(id)
                        })
                        // Home's Fix lands on a provider's card by this identity (`SetupIssue`).
                        .id(id.id)
                    }
                }
            }
            // The providers not set up yet, under the ones that are: a section for each group with any left, in the Add
            // menu's order, each provider a row with its mark and Add. The group's title says what they do.
            ForEach(ProviderGroup.allCases, id: \.self) { group in
                let ids = available.filter { $0.group == group }
                if !ids.isEmpty {
                    CardSection(title: group.title) {
                        ForEach(Array(ids.enumerated()), id: \.element) { index, id in
                            if index > 0 { CardDivider() }
                            ProviderAddRow(id: id) { add(id) }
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

    private var listed: [ProviderID] {
        ProviderID.allCases.filter { shown.contains($0) || settings.isSetUp($0) }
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
    }
}

/// A provider's mark (WO-35): the name's first character on a row's icon tile (`RowIcon`'s size, radius and fill, the
/// letter in the secondary ink as a row's symbol is), so a provider's card and row line up with every other settings row.
/// Hidden from VoiceOver: the name beside it is read.
private struct ProviderMark: View {
    let id: ProviderID

    var body: some View {
        Text(Self.letter(id.displayName))
            .textStyle(.headline)
            .foregroundStyle(.secondary)
            .frame(width: RowMetrics.iconSide, height: RowMetrics.iconSide)
            .background(RoundedRectangle(cornerRadius: Radius.tile, style: .continuous).fill(Brand.tile))
            .accessibilityHidden(true)
    }

    /// The name's first character, upper-cased where that stays one character (as the Apps page's monogram takes it).
    static func letter(_ name: String) -> String {
        guard let first = name.trimmingCharacters(in: .whitespacesAndNewlines).first else { return "?" }
        let letter = String(first)
        let upper = letter.uppercased()
        return upper.count == 1 ? upper : letter
    }
}

/// A provider not set up yet, as a settings row (`CardRow`'s measures): its mark on the icon tile, its name (with a line
/// for the local ones, which need no key) and Add.
private struct ProviderAddRow: View {
    let id: ProviderID
    let add: () -> Void

    var body: some View {
        HStack(spacing: 0) {
            ProviderMark(id: id).padding(.trailing, RowMetrics.iconGap)
            VStack(alignment: .leading, spacing: 2) {
                Text(id.displayName).textStyle(.body)
                // The group says what the others do; "no key" is what sets a local one apart.
                if id.isLocal {
                    Text(L("运行在这台电脑上，不需要 API Key", "Runs on this computer; no API key needed"))
                        .textStyle(.caption)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            Spacer(minLength: Space.m)
            Button(L("添加", "Add"), action: add)
                .rowButton()
                .accessibilityLabel(L("添加 \(id.displayName)", "Add \(id.displayName)"))
        }
        .padding(.horizontal, RowMetrics.inset)
        .padding(.vertical, RowMetrics.verticalPadding)
        .frame(minHeight: id.isLocal ? RowMetrics.minHeightWithSubtitle : RowMetrics.minHeight)
    }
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

/// A provider that's set up (WO-35): its header row (the mark on its tile, the name, what it's used for, a pill while it
/// has no key, the chevron) and, open, its fields on one label column under the name, then a footer row with the link to
/// its keys and Remove and Test, a hairline at the text's edge between the three.
private struct ProviderCard: View {
    @ObservedObject var settings: AppSettings
    let id: ProviderID
    @Binding var expanded: Bool
    /// Called once Remove has taken the provider off the page.
    var onRemove: () -> Void = {}
    @State private var testResult: (ok: Bool, text: String, color: Color)?
    @State private var testing = false

    var body: some View {
        Card {
            Button { withAnimation(Motion.reduced ? nil : Motion.quick) { expanded.toggle() } } label: {
                HStack(spacing: 0) {
                    ProviderMark(id: id).padding(.trailing, RowMetrics.iconGap)
                    VStack(alignment: .leading, spacing: 2) {
                        Text(id.displayName).textStyle(.headline)
                        Text(usage).textStyle(.caption).foregroundStyle(.secondary)
                    }
                    Spacer(minLength: Space.m)
                    // Nothing to say once the provider works; only a missing key gets a pill.
                    if !settings.isConfigured(id) {
                        StatusPill(text: L("未配置", "Not set"), color: .secondary)
                            .padding(.trailing, Space.m)
                    }
                    // The fold's chevron, as Models' groups draw theirs.
                    Image(systemName: "chevron.right")
                        .font(.icon(IconSize.small, weight: .semibold))
                        .foregroundStyle(.secondary)
                        .rotationEffect(.degrees(expanded ? 90 : 0))
                        .frame(width: IconSize.medium, height: IconSize.medium)
                }
                .padding(.horizontal, RowMetrics.inset)
                .padding(.vertical, RowMetrics.verticalPadding)
                .frame(minHeight: RowMetrics.minHeightWithSubtitle)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityValue(expanded ? L("已展开", "Expanded") : L("已收起", "Collapsed"))

            if expanded {
                CardDivider()
                fields
                    .padding(.leading, RowMetrics.textInset)
                    .padding(.trailing, RowMetrics.inset)
                    .padding(.vertical, Space.m)
                CardDivider()
                footer
                    .padding(.leading, RowMetrics.textInset)
                    .padding(.trailing, RowMetrics.inset)
                    .padding(.vertical, RowMetrics.verticalPadding)
                    .frame(minHeight: RowMetrics.minHeight)
            }
        }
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
            .disabled(settings.isInUse(id))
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
