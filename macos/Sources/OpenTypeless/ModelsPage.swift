// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import Combine
import SwiftUI
import TypelessCore
import UniformTypeIdentifiers

// MARK: - Models

struct ModelsPage: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    let controller: SessionController
    /// Read for the price under each OpenRouter model (`PriceText`), so it follows a refreshed price list.
    @ObservedObject var prices = PriceStore.shared
    @State private var sttModels: [APIClient.ModelInfo] = []
    @State private var chatModels: [APIClient.ModelInfo] = []
    @State private var backupChatModels: [APIClient.ModelInfo] = []
    @State private var backupSTTModels: [APIClient.ModelInfo] = []
    /// The on-device recognizer's locale for the spoken language (see `OnDeviceModelRow`).
    @State private var onDeviceLocale: String?
    /// The same for on-device recognition standing in while offline, and whether its model still has to be downloaded.
    @State private var offlineLocale: String?
    @State private var offlineModelMissing = false
    /// Whether speech to text's and clean-up's Fallbacks are open (WO-29): closed when the page opens, the backup and its
    /// host said in the summary instead (round 9b: the backup's rows no longer open with the page), until the chevron,
    /// the backup's switch or a landing on a row inside opens it.
    @State private var sttFallbacksOpen: Bool? = nil
    @State private var polishBackupOpen: Bool? = nil

    private var sttFallbacksShown: Bool { sttFallbacksOpen ?? false }
    private var polishBackupShown: Bool { polishBackupOpen ?? false }

    var body: some View {
        PageScaffold(page: .models, masthead: PageHue.subtitle(.models)) {
            // The hero (round 9 §4.9): the pipeline from your voice to your cursor, and what's missing a key under it.
            PipelineCard(settings: settings, navigation: navigation, missing: missingKeys)

            CardSection(title: Self.speechTitle,
                        help: L("长语音会在停顿处自动切成 ≤28 秒的片段，边录边转，每片失败会自动重试。",
                                "Long recordings are split at pauses into ≤28 s segments that are transcribed while you talk, each retried on failure.")) {
                CardRow(icon: "waveform.circle", title: L("转写方式", "Engine"),
                        subtitle: settings.speechEngine == .onDevice
                            ? L("免费、离线；准确率不如云端模型。", "Free and offline; less accurate than cloud models.") : nil,
                        help: L("「设备端」用 macOS 自带的语音识别在这台 Mac 上转写：不需要 API Key，录音不会离开电脑。第一次用某种语言时会先下载它的语音模型。文字整理仍然用下面的服务商；没有配置时，文字按识别结果直接插入。",
                                "On-device uses the speech recognition built into macOS, on this Mac: no API key, and your recording never leaves it. A language's speech model is downloaded the first time you use it. Clean-up still uses its provider below; without one, the text goes in as recognised.")) {
                    Picker(L("转写方式", "Engine"), selection: $settings.speechEngine) {
                        Text(L("服务商", "Provider")).tag(SpeechEngine.provider)
                        Text(L("设备端", "On-device")).tag(SpeechEngine.onDevice)
                    }
                    .pickerStyle(.segmented)
                    .labelsHidden()
                    .fixedSize()
                }
                CardDivider()
                if settings.speechEngine == .onDevice {
                    // Only while it needs noticing, a hairline under it then.
                    OnDeviceModelRow(locale: onDeviceLocale, icon: "arrow.down.circle", dividerBelow: true)
                } else {
                    // One chip for the provider and the model (round 9b), the price under the title.
                    CardRow(icon: "brain", title: L("模型", "Model"),
                            subtitle: PriceText.caption(prices.catalog, provider: settings.sttProvider, model: settings.sttModel, speech: true),
                            help: PriceText.joined(
                                VocabularyHints.style(provider: settings.sttProvider, model: settings.sttModel) != nil
                                    ? L("你的词汇表会作为拼写提示一起发给这个模型", "Your vocabulary is sent to this model as spelling hints")
                                    : L("这个模型不接收词汇提示，词汇表只用于文字整理", "This model takes no vocabulary hints; your vocabulary is used in clean-up only"),
                                PriceText.help(prices.catalog, provider: settings.sttProvider))) {
                        ModelChip(provider: settings.sttProvider, options: ProviderID.allCases.filter(\.supportsSTT),
                                  settings: settings, model: $settings.sttModel, models: sttModels) { settings.selectSTTProvider($0) }
                    }
                    if settings.sttProvider == .openrouter {
                        SpeechHostRow(settings: settings, model: settings.sttModel)
                    } else {
                        CardDivider()
                        PriceRow(settings: settings, provider: settings.sttProvider, model: settings.sttModel, speech: true,
                                 icon: PriceRow.symbol)
                    }
                    CardDivider()
                }
                CardRow(icon: "character.bubble", title: L("说话语言", "Spoken language"),
                        help: L("固定语言可以提高准确率；中英混说请选自动", "Fixing it can help accuracy; use Auto for mixed speech")) {
                    Picker(L("说话语言", "Spoken language"), selection: $settings.sttLanguage) {
                        Text(L("自动检测", "Auto-detect")).tag("")
                        ForEach(AppLanguage.supported) { language in
                            Text(language == .zh ? "中文" : language.nativeName).tag(language.rawValue)
                        }
                    }
                    .labelsHidden()
                    // Its own width, at the column's right edge: a fixed frame centred a narrower pop-up (round 9b).
                    .fixedSize()
                }
                if settings.speechEngine == .provider {
                    CardDivider()
                    sttFallbacks
                }
            }

            CardSection(title: Self.cleanUpTitle) {
                // The strength as four segments across the row, with a sample of what each does under them (round 9 §4.9).
                VStack(alignment: .leading, spacing: 0) {
                    CardRow(icon: "sparkles", title: L("用 AI 整理文字", "Clean up with AI"), help: Self.strengthHelp) {
                        EmptyView()
                    }
                    VStack(alignment: .leading, spacing: Space.s) {
                        Picker(L("用 AI 整理文字", "Clean up with AI"), selection: $settings.polishStrength) {
                            ForEach(PolishStrength.allCases) { Text($0.displayName).tag($0) }
                        }
                        .pickerStyle(.segmented)
                        .labelsHidden()
                        .fixedSize()
                        // On the text column, the sample under it (round 9b: centred, it lined up with nothing).
                        .frame(maxWidth: .infinity, alignment: .leading)
                        StrengthSample(strength: settings.polishStrength)
                    }
                    .padding(.leading, RowMetrics.textInset)
                    .padding(.trailing, RowMetrics.inset)
                    .padding(.bottom, Space.m)
                }
                // Off: the provider, the model and the backup are hidden, and keep their values.
                if settings.polishEnabled {
                    CardDivider()
                    CardRow(icon: "brain", title: L("模型", "Model"),
                            subtitle: PriceText.caption(prices.catalog, provider: settings.polishProvider, model: settings.polishModel, speech: false),
                            help: PriceText.joined(
                                settings.polishProvider.minimisesReasoning
                                    ? L("推理会自动关闭或降到最低，以减少延迟", "Reasoning is turned off or minimised for speed") : nil,
                                PriceText.help(prices.catalog, provider: settings.polishProvider))) {
                        ModelChip(provider: settings.polishProvider, options: ProviderID.allCases.filter(\.supportsChat),
                                  settings: settings, model: $settings.polishModel, models: chatModels) { settings.selectPolishProvider($0) }
                    }
                    if settings.polishProvider == .openrouter {
                        HostRow(settings: settings, model: settings.polishModel, icon: HostRow.symbol)
                    } else {
                        CardDivider()
                        PriceRow(settings: settings, provider: settings.polishProvider, model: settings.polishModel, speech: false,
                                 icon: PriceRow.symbol)
                    }
                    CardDivider()
                    polishBackup
                }
            }

            SpendLimitSection(settings: settings)
        }
        .task(id: "\(settings.sttProvider.rawValue)|\(settings.apiKey(for: settings.sttProvider).count)") {
            sttModels = await loadModels(settings.sttProvider, speech: true)
        }
        .task(id: "\(settings.sttBackupProvider.rawValue)|\(settings.apiKey(for: settings.sttBackupProvider).count)|\(settings.sttBackupEnabled)") {
            if settings.sttBackupEnabled { backupSTTModels = await loadModels(settings.sttBackupProvider, speech: true) }
        }
        .task(id: "\(settings.polishProvider.rawValue)|\(settings.apiKey(for: settings.polishProvider).count)") {
            chatModels = await loadModels(settings.polishProvider, speech: false)
        }
        .task(id: "\(settings.polishBackupProvider.rawValue)|\(settings.apiKey(for: settings.polishBackupProvider).count)") {
            backupChatModels = await loadModels(settings.polishBackupProvider, speech: false)
        }
        .task { PriceStore.shared.refreshIfStale() }
        // As soon as on-device is picked, or the language changes: fetch its model (nothing to do once it's there).
        .task(id: settings.speechEngine == .onDevice ? settings.sttLanguage : nil) {
            guard settings.speechEngine == .onDevice else { return }
            let found = await OnDeviceModels.locale(for: settings.sttLanguage)
            onDeviceLocale = found ?? ""
            if let found { OnDeviceModels.shared.install(found) }
        }
        // Standing in while offline: the model is only looked up here, and fetched when the user asks.
        .task(id: settings.speechEngine == .provider && settings.onDeviceWhenOffline ? settings.sttLanguage : nil) {
            guard settings.speechEngine == .provider, settings.onDeviceWhenOffline else { return }
            let found = await OnDeviceModels.locale(for: settings.sttLanguage)
            var missing = false
            if let found { missing = !(await OnDeviceModels.isInstalled(found)) }
            offlineModelMissing = missing
            offlineLocale = found ?? ""
        }
        .task(id: settings.sttProvider == .openrouter ? settings.sttModel : "") {
            if settings.sttProvider == .openrouter { await OpenRouterHosts.shared.load(settings.sttModel, settings: settings) }
        }
        .task(id: settings.polishProvider == .openrouter ? settings.polishModel : "") {
            if settings.polishProvider == .openrouter { await OpenRouterHosts.shared.load(settings.polishModel, settings: settings) }
        }
        .task(id: settings.polishBackupProvider == .openrouter ? settings.polishBackupModel : "") {
            if settings.polishBackupProvider == .openrouter { await OpenRouterHosts.shared.load(settings.polishBackupModel, settings: settings) }
        }
        .onChange(of: settings.polishModel) { controller.refreshModelInfo() }
        .onChange(of: settings.polishProvider) { controller.refreshModelInfo() }
        .onChange(of: settings.polishBackupProvider) { controller.refreshModelInfo() }
        .onChange(of: settings.polishBackupEnabled) {
            controller.refreshModelInfo()
            // Turning the backup on keeps it open, to show what it will use.
            if settings.polishBackupEnabled { polishBackupOpen = true }
        }
        .onChange(of: settings.sttBackupEnabled) {
            if settings.sttBackupEnabled { sttFallbacksOpen = true }
        }
        .onAppear { openForLanding() }
        .onChange(of: navigation.landing?.serial) { openForLanding() }
    }

    // MARK: Fallbacks and backups (WO-29)

    /// Speech to text's fallbacks, folded under one row: the backup asked when a segment is slow or fails, and on-device
    /// recognition standing in while offline, with its model's download.
    @ViewBuilder private var sttFallbacks: some View {
        FoldRow(icon: "checkmark.shield", title: Self.fallbacksTitle, summary: sttFallbacksSummary,
                help: L("请求太慢或失败时，同时请求备用服务商；断网时，在本机识别。", "A backup provider for when a request is slow or fails, and on-device recognition while the network is down."),
                isOpen: Binding(get: { sttFallbacksShown }, set: { sttFallbacksOpen = $0 })) {
            EmptyView()
        }
        if sttFallbacksShown {
            Group {
                CardDivider(inset: FoldIndent.divider)
                CardRow(title: Self.backupTitle,
                        help: L("某一段比平时慢很多（按音频长度和最近的速度估算）或者失败时，同时请求备用服务商，用先返回的那个",
                                "If a segment takes much longer than usual (judged by its length and recent speed) or fails, the backup is asked too and the first answer wins"),
                        isOn: $settings.sttBackupEnabled)
                if settings.sttBackupEnabled {
                    CardDivider(inset: FoldIndent.divider)
                    CardRow(title: L("备用服务商", "Backup provider")) {
                        ProviderPicker(selection: settings.sttBackupProvider, options: ProviderID.allCases.filter(\.supportsSTT),
                                       settings: settings) { settings.selectSTTBackupProvider($0) }
                    }
                    CardDivider(inset: FoldIndent.divider)
                    CardRow(title: L("备用模型 ID", "Backup model ID"),
                            subtitle: PriceText.caption(prices.catalog, provider: settings.sttBackupProvider, model: settings.sttBackupModel, speech: true),
                            help: PriceText.joined(L("选一个不同厂商的模型，两边不容易同时变慢", "Pick a model from another vendor so both are rarely slow at once"),
                                                   PriceText.help(prices.catalog, provider: settings.sttBackupProvider))) {
                        ModelField(text: $settings.sttBackupModel, models: backupSTTModels)
                    }
                    if settings.sttBackupProvider != .openrouter {
                        CardDivider(inset: FoldIndent.divider)
                        PriceRow(settings: settings, provider: settings.sttBackupProvider, model: settings.sttBackupModel, speech: true)
                    }
                }
                CardDivider(inset: FoldIndent.divider)
                CardRow(title: L("离线时用设备端识别", "Use on-device recognition when offline"),
                        help: L("网络断开时，用 macOS 自带的语音识别在这台 Mac 上转写，听写照样出字。准确率不如云端模型，并且要先下载说话语言的语音模型。文字整理也需要网络：离线时文字按识别结果直接插入。",
                                "When the network is down, speech is recognised on this Mac with the speech recognition built into macOS, so dictation still gives you text. It's less accurate than cloud models and needs the speech model for your spoken language downloaded first. Clean-up needs the network too: offline, the text goes in as recognised."),
                        isOn: $settings.onDeviceWhenOffline)
                if settings.onDeviceWhenOffline, let locale = offlineLocale, !locale.isEmpty {
                    OfflineModelRow(locale: locale, missing: offlineModelMissing, dividerInset: FoldIndent.divider)
                }
            }
            .padding(.leading, FoldIndent.rows)
        }
    }

    /// Clean-up's fallbacks, folded under one row as speech to text's are (round 9: one pattern for "when it fails"): the
    /// backup's switch, then what it uses while it's on.
    @ViewBuilder private var polishBackup: some View {
        FoldRow(icon: "checkmark.shield", title: Self.fallbacksTitle, summary: polishBackupSummary,
                isOpen: Binding(get: { polishBackupShown }, set: { polishBackupOpen = $0 })) {
            EmptyView()
        }
        if polishBackupShown {
            Group {
                CardDivider(inset: FoldIndent.divider)
                CardRow(title: Self.backupTitle,
                        help: L("首选模型 \(hedgeDelayLabel) 内还没开始输出、或请求失败时，同时请求备用模型，用先出字的那个",
                                "If the main model hasn't started answering within \(hedgeDelayLabel), or fails, the backup is asked too and the first to answer wins"),
                        isOn: $settings.polishBackupEnabled)
                if settings.polishBackupEnabled {
                    CardDivider(inset: FoldIndent.divider)
                    CardRow(title: L("备用服务商", "Backup provider")) {
                        ProviderPicker(selection: settings.polishBackupProvider, options: ProviderID.allCases.filter(\.supportsChat),
                                       settings: settings) { settings.selectPolishBackupProvider($0) }
                    }
                    CardDivider(inset: FoldIndent.divider)
                    CardRow(title: L("备用模型 ID", "Backup model ID"),
                            subtitle: PriceText.caption(prices.catalog, provider: settings.polishBackupProvider, model: settings.polishBackupModel, speech: false),
                            help: PriceText.joined(L("选一个不同厂商的快速模型，两边不容易同时变慢", "Pick a fast model from another vendor so both are rarely slow at once"),
                                                   PriceText.help(prices.catalog, provider: settings.polishBackupProvider))) {
                        ModelField(text: $settings.polishBackupModel, models: backupChatModels)
                    }
                    if settings.polishBackupProvider == .openrouter {
                        HostRow(settings: settings, model: settings.polishBackupModel, dividerInset: FoldIndent.divider)
                    } else {
                        CardDivider(inset: FoldIndent.divider)
                        PriceRow(settings: settings, provider: settings.polishBackupProvider, model: settings.polishBackupModel, speech: false)
                    }
                }
            }
            .padding(.leading, FoldIndent.rows)
        }
    }

    static var speechTitle: String { L("语音转文字", "Speech to text") }
    static var cleanUpTitle: String { L("文字整理", "Clean-up") }
    static var fallbacksTitle: String { L("备用与离线", "Fallbacks") }
    static var backupTitle: String { L("太慢或失败时用备用", "Backup when slow or failing") }

    /// Fallbacks' line while closed: the backup's model or "No backup", then on-device recognition while offline.
    private var sttFallbacksSummary: String {
        var parts = [settings.sttBackupEnabled
            ? L("备用：\(Self.modelName(settings.sttBackupProvider, settings.sttBackupModel))",
                "Backup: \(Self.modelName(settings.sttBackupProvider, settings.sttBackupModel))")
            : L("无备用", "No backup")]
        if settings.onDeviceWhenOffline {
            parts.append(offlineModelMissing
                ? L("离线识别需下载语音模型", "Offline needs the speech model")
                : L("离线时用设备端识别", "On-device when offline"))
        }
        return parts.joined(separator: " · ")
    }

    /// Clean-up's Fallbacks while closed, as speech to text's say it: the backup's model or "No backup", then, for an
    /// OpenRouter backup, its host ("Backup: deepseek-v4.1-flash · Automatic host").
    private var polishBackupSummary: String {
        guard settings.polishBackupEnabled else { return L("无备用", "No backup") }
        let name = Self.modelName(settings.polishBackupProvider, settings.polishBackupModel)
        var parts = [L("备用：\(name)", "Backup: \(name)")]
        if settings.polishBackupProvider == .openrouter {
            parts.append(settings.openRouterHost(for: settings.polishBackupModel).map { L("托管方：\($0)", "Host: \($0)") }
                ?? L("自动选择托管方", "Automatic host"))
        }
        return parts.joined(separator: " · ")
    }

    /// The model's short name (the last part of its ID), or the provider's name while there's none.
    private static func modelName(_ provider: ProviderID, _ model: String) -> String {
        PipelineCard.shortName(model, provider)
    }

    /// The rows inside each group, by title: a landing on one of them opens its group first, then lights the row.
    private static var sttFallbackRows: Set<String> {
        [backupTitle, L("备用服务商", "Backup provider"), L("备用模型 ID", "Backup model ID"),
         L("离线时用设备端识别", "Use on-device recognition when offline"), L("语音模型", "Speech model")]
    }

    private static var polishBackupRows: Set<String> {
        [backupTitle, L("备用服务商", "Backup provider"), L("备用模型 ID", "Backup model ID")]
    }

    /// The providers a step uses that have no key yet, each once: the pipeline names them under it, with Add key.
    private var missingKeys: [ProviderID] {
        var ids: [ProviderID] = []
        func need(_ id: ProviderID, _ used: Bool) {
            if used, !settings.isConfigured(id), !ids.contains(id) { ids.append(id) }
        }
        let speech = settings.speechEngine == .provider
        need(settings.sttProvider, speech)
        need(settings.sttBackupProvider, speech && settings.sttBackupEnabled)
        need(settings.polishProvider, settings.polishEnabled)
        need(settings.polishBackupProvider, settings.polishEnabled && settings.polishBackupEnabled)
        return ids
    }

    /// Opens the group a landing's row is in (WO-29): a search result inside a closed group shows its row.
    private func openForLanding() {
        guard let anchor = navigation.landing?.anchor, anchor.page == .models, let row = anchor.row else { return }
        if anchor.section == L("语音转文字", "Speech to text"), Self.sttFallbackRows.contains(row) { sttFallbacksOpen = true }
        if anchor.section == L("文字整理", "Clean-up"), Self.polishBackupRows.contains(row) { polishBackupOpen = true }
    }

    private var hedgeDelayLabel: String {
        HedgedPolish.defaultHedgeDelay.formatted(.number.precision(.fractionLength(0...2))) + L(" 秒", " s")
    }

    /// What the clean-up does at `strength`, in a line.
    static func strengthSubtitle(_ strength: PolishStrength) -> String {
        switch strength {
        case .off: return L("按识别结果直接插入", "Text goes in as recognised")
        case .light: return L("只修标点、口头禅和明确的口误", "Only punctuation, fillers and clear slips")
        case .standard: return L("去掉口头禅和自我修正，自动分段、整理成列表", "Removes fillers and false starts, adds paragraphs and lists")
        case .polished: return L("把口语顺成书面文字，意思不变", "Smooths speech into written prose, same meaning")
        }
    }

    static var strengthHelp: String {
        L("轻度：改标点和大小写，去掉口头禅、结巴和明确的自我修正，修正有把握的识别错误，其余照你说的。标准：还会处理没说「不对」的改口和说话时的赘词，补好因此断开的句子，分段、整理成列表。润色：还会把啰嗦的口语改得简洁通顺、修正语法，读起来像写的一样；意思、事实、数字和名字不变，也不添内容。在「应用」页可以给某个应用单独设置。",
          "Light: punctuation and capitalisation, fillers, stutters and explicit self-corrections, and recognition errors it's sure of; the rest as you said it. Standard: also corrections without a “no wait” and verbal padding, mends what that leaves broken, and adds paragraphs and lists. Polished: also tightens wordy speech and fixes grammar so it reads as written, keeping your meaning and every fact, number and name, and adding nothing. Apps can have their own on the Apps page.")
    }

    private func loadModels(_ id: ProviderID, speech: Bool) async -> [APIClient.ModelInfo] {
        // The snapshots' key is a placeholder (scripts/ci/run_snapshots.py) that must never be sent, and the list isn't drawn.
        guard !UISnapshots.active, let endpoint = settings.endpoint(for: id) else { return [] }
        let client = APIClient(endpoint: endpoint)
        let models = (try? await client.listModels(outputModality: speech && id == .openrouter ? "transcription" : nil)) ?? []
        guard id != .openrouter else { return models.sorted { $0.id < $1.id } }
        // Other providers list every model together; split them by name.
        let filtered = models.filter { $0.looksLikeSpeechModel == speech }
        return (filtered.isEmpty ? models : filtered).sorted { $0.id < $1.id }
    }
}

// MARK: The pipeline (round 9 §4.9)

/// The page's hero: what happens to your voice, in four steps from amber to crimson, the brand's two states at its ends.
/// Speech to text and Clean-up are buttons that land on their section. A step with no key gets a warning dot, and the
/// providers missing a key are named under the pipeline with Add key, in place of a banner between the sections.
private struct PipelineCard: View {
    @ObservedObject var settings: AppSettings
    let navigation: SettingsNavigation
    let missing: [ProviderID]
    /// Read for the clean-up step's price, so it follows a refreshed price list.
    @ObservedObject var prices = PriceStore.shared

    var body: some View {
        FeatureCard {
            HStack(spacing: Space.s) {
                PipelineEnd(symbol: "waveform", color: Brand.voice, label: UiLines.pipelineVoice)
                PipelineArrow()
                speechNode
                PipelineArrow()
                cleanUpNode
                PipelineArrow()
                PipelineEnd(symbol: "character.cursor.ibeam", color: Brand.caret, label: UiLines.pipelineCursor)
            }
            .frame(maxWidth: .infinity)
            ForEach(missing) { id in
                HStack(spacing: Space.s) {
                    Image(systemName: "exclamationmark.triangle.fill")
                        .font(.icon(IconSize.regular))
                        .foregroundStyle(.orange)
                        .accessibilityHidden(true)
                    Text(L("\(id.displayName) 还没有配置 API Key", "\(id.displayName) has no API key yet"))
                        .textStyle(.body)
                        .fixedSize(horizontal: false, vertical: true)
                    Spacer(minLength: Space.m)
                    Button(L("去填写", "Add key")) {
                        navigation.land(on: SettingsAnchor(page: .providers, section: id.displayName, scrollID: id.id))
                    }
                    .rowButton()
                }
            }
        }
    }

    @ViewBuilder private var speechNode: some View {
        if settings.speechEngine == .onDevice {
            PipelineNode(name: L("设备端", "On-device"), detail: L("语音转文字", "Speech to text"), warning: false,
                         open: { open(ModelsPage.speechTitle) }) {
                SymbolMark(symbol: "laptopcomputer")
            }
        } else {
            PipelineNode(name: Self.shortName(settings.sttModel, settings.sttProvider), detail: settings.sttProvider.displayName,
                         provider: settings.sttProvider.displayName,
                         warning: missing.contains(settings.sttProvider), open: { open(ModelsPage.speechTitle) }) {
                ProviderMark.view(settings.sttProvider, size: PipelineMetrics.markSide)
            }
        }
    }

    @ViewBuilder private var cleanUpNode: some View {
        if settings.polishEnabled {
            PipelineNode(name: Self.shortName(settings.polishModel, settings.polishProvider),
                         detail: cleanUpDetail, provider: settings.polishProvider.displayName,
                         warning: missing.contains(settings.polishProvider), open: { open(ModelsPage.cleanUpTitle) }) {
                ProviderMark.view(settings.polishProvider, size: PipelineMetrics.markSide)
            }
        } else {
            PipelineNode(name: PolishStrength.off.displayName, detail: L("文字整理", "Clean-up"), warning: false,
                         open: { open(ModelsPage.cleanUpTitle) }) {
                SymbolMark(symbol: "sparkles")
            }
        }
    }

    private func open(_ section: String) {
        navigation.land(on: SettingsAnchor(page: .models, section: section))
    }

    /// The clean-up step's line: its strength, then its price in and out per million tokens when it's known ("Standard ·
    /// $0.83 / $4.13"). Not the provider's name, which its mark says and which cut the price in a narrow window.
    private var cleanUpDetail: String {
        let model = settings.polishModel.trimmingCharacters(in: .whitespaces)
        var input: Double?
        var output: Double?
        if settings.polishProvider == .openrouter, let price = prices.catalog.price(model) {
            input = price.inputPerMillion
            output = price.outputPerMillion
        } else if settings.polishProvider != .openrouter, let price = settings.customPrice(settings.polishProvider, model) {
            input = price.inputPerMillion
            output = price.outputPerMillion
        }
        let strength = settings.polishStrength.displayName
        guard let input, let output else { return strength }
        return "\(strength) · \(UsageFormat.rate(input)) / \(UsageFormat.rate(output))"
    }

    /// The model's short name, the last part of its ID ("mai-transcribe-2" for "microsoft/mai-transcribe-2"), or the
    /// provider's name while there's none.
    static func shortName(_ model: String, _ provider: ProviderID) -> String {
        let trimmed = model.trimmingCharacters(in: .whitespaces)
        guard let last = trimmed.split(separator: "/").last, !last.isEmpty else { return provider.displayName }
        return String(last)
    }
}

private enum PipelineMetrics {
    /// A step's mark: a provider's monogram, or a symbol on the neutral tile.
    static let markSide: CGFloat = 28
    /// A step's button at most (round 9 §4.9).
    static let nodeWidth: CGFloat = 200
}

/// One of the pipeline's two steps: a button on the neutral tile fill, its mark, the model's short name and a line under
/// it, a warning dot at its corner while its provider has no key. At most 200 wide, narrower in a narrow window.
private struct PipelineNode<Mark: View>: View {
    let name: String
    let detail: String
    /// The provider, which the mark shows and VoiceOver says, when the line under the name doesn't.
    var provider: String? = nil
    let warning: Bool
    let open: () -> Void
    @ViewBuilder var mark: Mark

    var body: some View {
        Button(action: open) {
            HStack(spacing: Space.s) {
                mark
                VStack(alignment: .leading, spacing: 2) {
                    Text(name).textStyle(.headline).lineLimit(1).truncationMode(.middle)
                    Text(detail).textStyle(.caption).foregroundStyle(.secondary).lineLimit(1)
                }
                Spacer(minLength: 0)
            }
            .padding(Space.s)
            .frame(maxWidth: PipelineMetrics.nodeWidth, alignment: .leading)
            .background(RoundedRectangle(cornerRadius: Radius.keycapLarge, style: .continuous).fill(Brand.tile))
            .overlay(alignment: .topTrailing) {
                if warning {
                    Circle().fill(Color.orange).frame(width: 8, height: 8).padding(Space.xs).accessibilityHidden(true)
                }
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help(spoken)
        .accessibilityLabel("\(spoken), \(name)")
        .accessibilityValue(warning ? L("未配置", "Not set") : "")
    }
}

extension PipelineNode {
    /// The line under the name, and the provider when it isn't that line.
    fileprivate var spoken: String {
        guard let provider, provider != detail else { return detail }
        return "\(provider) · \(detail)"
    }
}

/// A step's mark when it isn't a provider's: a symbol on the neutral tile, the size of a provider's mark.
private struct SymbolMark: View {
    let symbol: String

    var body: some View {
        Image(systemName: symbol)
            .font(.icon(IconSize.medium))
            .foregroundStyle(.secondary)
            .frame(width: PipelineMetrics.markSide, height: PipelineMetrics.markSide)
            .background(RoundedRectangle(cornerRadius: Radius.tile, style: .continuous).fill(Brand.tile))
            .accessibilityHidden(true)
    }
}

/// Where the pipeline starts (your voice, in amber) or ends (your cursor, in crimson): a symbol over a caption.
private struct PipelineEnd: View {
    let symbol: String
    let color: Color
    let label: String

    var body: some View {
        VStack(spacing: Space.xs) {
            Image(systemName: symbol).font(.icon(IconSize.large, weight: .semibold)).foregroundStyle(color)
            Text(label).textStyle(.caption).foregroundStyle(.secondary).lineLimit(1)
        }
        .fixedSize()
        .accessibilityElement(children: .combine)
    }
}

private struct PipelineArrow: View {
    var body: some View {
        Image(systemName: "arrow.right")
            .font(.icon(IconSize.small, weight: .semibold))
            .foregroundStyle(.tertiary)
            .accessibilityHidden(true)
    }
}

/// What a clean-up strength does, shown on one fixed sentence (round 9 §4.9, "settings that teach"): Off shows it as
/// said; the others show their result with the words they drop struck through in grey, as History shows a change. The
/// sentences are fixed pairs (`UiLines`), not a model's output.
private struct StrengthSample: View {
    let strength: PolishStrength

    var body: some View {
        Text(Self.attributed(strength))
            .textStyle(.reading)
            .fixedSize(horizontal: false, vertical: true)
            .accessibilityLabel(Self.result(strength))
            .accessibilityHint(ModelsPage.strengthSubtitle(strength))
    }

    static func result(_ strength: PolishStrength) -> String {
        switch strength {
        case .off: return UiLines.strengthSampleRaw
        case .polished: return UiLines.strengthSamplePolished
        default: return UiLines.strengthSampleLight
        }
    }

    static func attributed(_ strength: PolishStrength) -> AttributedString {
        let raw = UiLines.strengthSampleRaw
        guard strength != .off, let segments = CleanupDiff.diff(raw: raw, cleaned: result(strength)) else {
            return AttributedString(result(strength))
        }
        var text = AttributedString()
        for index in segments.indices {
            let segment = segments[index]
            var run = AttributedString(segment.text)
            if segment.kind == .removed {
                run[AttributeScopes.SwiftUIAttributes.ForegroundColorAttribute.self] = Color.secondary
                run[AttributeScopes.SwiftUIAttributes.StrikethroughStyleAttribute.self] = Text.LineStyle.single
            }
            text.append(run)
            // A space after a struck run that would touch the next word, as History draws it (not between CJK).
            if segment.kind == .removed, index + 1 < segments.count,
               let last = segment.text.unicodeScalars.last, let first = segments[index + 1].text.unicodeScalars.first,
               !last.properties.isWhitespace, !first.properties.isWhitespace, !(last.value >= 0x2E80 && first.value >= 0x2E80) {
                text.append(AttributedString(" "))
            }
        }
        return text
    }
}

/// The speech model of the recognizer on this Mac for the spoken language: shown only while it needs noticing (being
/// downloaded, failed to download, or no model for the language); fetched as soon as on-device is picked. A row of the
/// card (WO-35), "Speech model" with what's happening under it and the progress or Retry at its end, and its hairline
/// with it, only while it shows: above it inside a fold, below it under Engine.
private struct OnDeviceModelRow: View {
    /// The spoken language's locale: nil until looked up, "" when there's no model for the language.
    let locale: String?
    /// The row's icon at the top of the card; none inside a fold, whose rows have none.
    var icon: String? = nil
    /// The hairline goes below the row (at the top of the card, before Spoken language) rather than above it.
    var dividerBelow = false
    var dividerInset: CGFloat? = nil
    @ObservedObject private var models = OnDeviceModels.shared

    static var title: String { L("语音模型", "Speech model") }

    private enum Shown {
        case unsupported
        case downloading(Double)
        case failed(String)
    }

    private var shown: Shown? {
        if locale == "" { return .unsupported }
        guard let locale, let status = models.statuses[locale] else { return nil }
        switch status {
        case let .downloading(fraction): return .downloading(fraction)
        case let .failed(message): return .failed(message)
        case .ready: return nil
        }
    }

    var body: some View {
        if let shown {
            if !dividerBelow { CardDivider(inset: dividerInset) }
            row(shown)
            if dividerBelow { CardDivider(inset: dividerInset) }
        }
    }

    @ViewBuilder private func row(_ shown: Shown) -> some View {
        switch shown {
        case .unsupported:
            CardRow(icon: icon, title: Self.title, subtitle: OnDeviceRoute.unsupportedLanguageMessage) {
                Image(systemName: "exclamationmark.triangle.fill")
                    .symbolRenderingMode(.multicolor)
                    .foregroundStyle(.orange)
                    .accessibilityHidden(true)
            }
        case let .downloading(fraction):
            CardRow(icon: icon, title: Self.title,
                    subtitle: L("正在下载语音模型… \(Int(fraction * 100))%", "Downloading the speech model… \(Int(fraction * 100))%")) {
                ProgressView(value: fraction).frame(width: 120)
            }
        case let .failed(message):
            CardRow(icon: icon, title: Self.title, subtitle: L("语音模型下载失败", "Couldn't download the speech model"), help: message) {
                Button(L("重试", "Retry")) {
                    if let locale { models.install(locale) }
                }
                .rowButton()
            }
        }
    }
}

/// The speech model on-device recognition needs to stand in while offline (see `OfflineFallback`): a Download button
/// while it isn't on this Mac (`missing`), then its download as `OnDeviceModelRow` shows it, and nothing once it's here.
/// Inside Fallbacks' fold, so without an icon, its hairline above it.
private struct OfflineModelRow: View {
    let locale: String
    let missing: Bool
    var dividerInset: CGFloat? = nil
    @ObservedObject private var models = OnDeviceModels.shared

    var body: some View {
        if models.statuses[locale] != nil {
            OnDeviceModelRow(locale: locale, dividerInset: dividerInset)
        } else if missing {
            CardDivider(inset: dividerInset)
            CardRow(title: OnDeviceModelRow.title) {
                Button(L("下载", "Download")) { models.install(locale) }
                    .rowButton()
            }
        }
    }
}

/// A step's provider and model as one chip (round 9b, in place of the provider's pop-up over the model's field and its
/// list button): the provider's mark, the model's short name and the provider under it, on the neutral tile as the
/// pipeline's steps draw them, one control of the wide column. It opens `ModelPicker`, which holds all three: the
/// provider, the provider's models and a field for any model ID.
private struct ModelChip: View {
    let provider: ProviderID
    let options: [ProviderID]
    @ObservedObject var settings: AppSettings
    @Binding var model: String
    let models: [APIClient.ModelInfo]
    let onSelect: (ProviderID) -> Void
    @State private var open = false

    var body: some View {
        Button { open.toggle() } label: {
            HStack(spacing: Space.s) {
                ProviderMark.view(provider, size: PipelineMetrics.markSide)
                VStack(alignment: .leading, spacing: 0) {
                    Text(PipelineCard.shortName(model, provider))
                        .textStyle(.body)
                        .foregroundStyle(.primary)
                        .lineLimit(1)
                        .truncationMode(.middle)
                    Text(provider.displayName).textStyle(.caption).foregroundStyle(.secondary).lineLimit(1)
                }
                Spacer(minLength: Space.xs)
                Image(systemName: "chevron.up.chevron.down")
                    .font(.icon(IconSize.small, weight: .semibold))
                    .foregroundStyle(.secondary)
                    .accessibilityHidden(true)
            }
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.xs)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(RoundedRectangle(cornerRadius: Radius.keycapLarge, style: .continuous).fill(Brand.tile))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .wideColumn()
        // The whole ID, which the chip shortens.
        .help(model.trimmingCharacters(in: .whitespaces).isEmpty ? provider.displayName : "\(provider.displayName) · \(model)")
        .accessibilityLabel(L("模型", "Model"))
        .accessibilityValue("\(provider.displayName), \(model)")
        .accessibilityHint(L("选择服务商和模型", "Choose the provider and the model"))
        .popover(isPresented: $open, arrowEdge: .bottom) {
            ModelPicker(provider: provider, options: options, settings: settings, model: $model, models: models,
                        onSelect: onSelect) { open = false }
        }
    }
}

/// What a model chip opens (round 9b): the provider's pop-up, a field that searches the provider's models or takes any
/// model ID, and the list, the current model ticked; "Use '…'" at its end, or Return, takes what's typed as it is. A
/// provider picked here keeps it open, on that provider's models.
private struct ModelPicker: View {
    let provider: ProviderID
    let options: [ProviderID]
    @ObservedObject var settings: AppSettings
    @Binding var model: String
    let models: [APIClient.ModelInfo]
    let onSelect: (ProviderID) -> Void
    let close: () -> Void
    @State private var query = ""
    @FocusState private var queryFocused: Bool

    static let width: CGFloat = 360
    static let rowHeight: CGFloat = 28
    static let listHeight: CGFloat = 280

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            HStack(spacing: Space.s) {
                Text(L("服务商", "Provider")).textStyle(.body).foregroundStyle(.secondary)
                Spacer(minLength: Space.s)
                ProviderPicker(selection: provider, options: options, settings: settings, wide: false, onSelect: onSelect)
            }
            TextField(L("搜索或输入模型 ID", "Search or type a model ID"), text: $query,
                      prompt: Text(L("搜索或输入模型 ID", "Search or type a model ID")))
                .labelsHidden()
                .textFieldStyle(.roundedBorder)
                .focused($queryFocused)
                .onSubmit { use(typed) }
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    if models.isEmpty {
                        Text(L("填写 API Key 后可浏览模型", "Add an API key to browse models"))
                            .textStyle(.caption)
                            .foregroundStyle(.secondary)
                            .padding(.horizontal, Space.s)
                            .frame(minHeight: Self.rowHeight)
                    }
                    ForEach(shown) { info in
                        row(info.id, checked: info.id == current) { use(info.id) }
                    }
                    if let custom {
                        row(L("使用「\(custom)」", "Use “\(custom)”"), checked: false) { use(custom) }
                    }
                }
            }
            .frame(height: min(Self.listHeight, CGFloat(rowCount) * Self.rowHeight))
        }
        .padding(Space.m)
        .frame(width: Self.width)
        .onAppear {
            query = current
            DispatchQueue.main.async { queryFocused = true }
        }
    }

    private var current: String { model.trimmingCharacters(in: .whitespaces) }
    private var typed: String { query.trimmingCharacters(in: .whitespaces) }

    /// The models listed: all of them while the field holds the current model (as it opens), else those whose ID has
    /// what's typed in it.
    private var shown: [APIClient.ModelInfo] {
        guard !typed.isEmpty, typed != current else { return models }
        return models.filter { $0.id.localizedCaseInsensitiveContains(typed) }
    }

    /// What's typed, when it isn't the current model or one listed: the list's last row takes it as it is.
    private var custom: String? {
        guard !typed.isEmpty, typed != current, !models.contains(where: { $0.id == typed }) else { return nil }
        return typed
    }

    private var rowCount: Int { max(1, shown.count + (custom == nil ? 0 : 1) + (models.isEmpty ? 1 : 0)) }

    private func row(_ title: String, checked: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: Space.s) {
                Image(systemName: "checkmark")
                    .font(.icon(IconSize.small, weight: .semibold))
                    .foregroundStyle(Brand.ink)
                    .opacity(checked ? 1 : 0)
                    .accessibilityHidden(true)
                Text(title).textStyle(.body).lineLimit(1).truncationMode(.middle)
                Spacer(minLength: 0)
            }
            .padding(.horizontal, Space.s)
            .frame(maxWidth: .infinity, minHeight: Self.rowHeight, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(checked ? AccessibilityTraits.isSelected : AccessibilityTraits())
    }

    private func use(_ id: String) {
        guard !id.isEmpty else { return }
        model = id
        close()
    }
}

/// An OpenRouter model's price as the caption under it, and where that price comes from (WO-29). Other providers' prices
/// are entered in a row of their own (`PriceRow`), so they have no caption.
private enum PriceText {
    static func caption(_ catalog: PriceCatalog, provider: ProviderID, model: String, speech: Bool) -> String? {
        // A speech model is billed as OpenRouter charges it, which a caption can't say ahead: nothing under it (round 9).
        guard provider == .openrouter, !speech else { return nil }
        let trimmed = model.trimmingCharacters(in: .whitespaces)
        guard let price = catalog.price(trimmed) else {
            return trimmed.isEmpty ? nil : L("OpenRouter 没有列出这个模型", "Not listed on OpenRouter")
        }
        let input = UsageFormat.rate(price.inputPerMillion ?? 0)
        let output = UsageFormat.rate(price.outputPerMillion ?? 0)
        return L("输入 \(input) · 输出 \(output) / 百万 token", "In \(input) · Out \(output) / 1M tokens")
    }

    static func help(_ catalog: PriceCatalog, provider: ProviderID) -> String? {
        guard provider == .openrouter else { return nil }
        if catalog.isEmpty { return L("正在从 OpenRouter 获取最新价格…", "Getting the latest prices from OpenRouter…") }
        return L("OpenRouter 实时价格，更新于 \(catalog.fetchedAt.shortStamp)。实际按每次请求的扣费计算。",
                 "Live from OpenRouter, updated \(catalog.fetchedAt.shortStamp). Each request counts what OpenRouter billed.")
    }

    /// Two explanations as one "?", a blank line between them.
    static func joined(_ first: String?, _ second: String?) -> String? {
        let parts = [first, second].compactMap { $0 }
        return parts.isEmpty ? nil : parts.joined(separator: "\n\n")
    }
}

/// Why an OpenRouter speech model served by several hosts has no host choice: OpenRouter ignores routing on
/// /audio/transcriptions and picks by price (tested Oct 2026: `order`, `only` and `ignore` all made no difference).
private struct SpeechHostRow: View {
    @ObservedObject var settings: AppSettings
    let model: String
    @ObservedObject private var cache = OpenRouterHosts.shared
    private var hosts: [APIClient.ModelHost] { cache.hosts[model] ?? [] }

    var body: some View {
        // Nothing at all without a choice to show, so a settings form has no empty row for it. The page loads the hosts.
        Group {
            if hosts.count > 1 {
                CardDivider()
                CardRow(icon: HostRow.symbol, title: L("托管方", "Host"), help: subtitle) {
                    Text(L("自动（按价格）", "Automatic (by price)")).textStyle(.caption).foregroundStyle(.secondary)
                }
            }
        }
    }

    private var subtitle: String {
        let names = ListFormatter.localizedString(byJoining: Array(NSOrderedSet(array: hosts.map(\.name))) as? [String] ?? [])
        var text = L("由 \(names) 提供。语音转文字由 OpenRouter 按价格挑选，不能指定。",
                     "Served by \(names). For speech to text OpenRouter picks by price and can't be told which.")
        if hosts.contains(where: { $0.tag.hasPrefix("groq") }) {
            text += L("想一直用 Groq，就把服务商换成 Groq 并填上它的 Key。", " To always use Groq, choose Groq as the provider and add a Groq key.")
        }
        return text
    }
}

/// A model's price, next to where it's chosen: fields to enter the price for any provider but OpenRouter, so the Home
/// page can count what it costs. OpenRouter's live price is the caption under its model instead (`PriceText`); the row
/// still shows it read-only if given an OpenRouter model.
private struct PriceRow: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var prices = PriceStore.shared
    let provider: ProviderID
    let model: String
    let speech: Bool
    /// The row's icon at the top of the card (`PriceRow.symbol`); none inside a fold.
    var icon: String? = nil

    static let symbol = "dollarsign.circle"

    var body: some View {
        CardRow(icon: icon, title: L("价格", "Price"), help: subtitle) {
            if provider == .openrouter {
                Text(openRouterPrice).textStyle(.caption).foregroundStyle(.secondary)
            } else if speech {
                HStack(spacing: Space.xs) {
                    field(\.perMinute)
                    Text(L("美元/分钟", "$/min")).textStyle(.caption).foregroundStyle(.secondary)
                }
                .disabled(trimmedModel.isEmpty)
            } else {
                HStack(spacing: Space.xs) {
                    Text(L("输入", "In")).textStyle(.caption).foregroundStyle(.secondary)
                    field(\.inputPerMillion)
                    Text(L("输出", "Out")).textStyle(.caption).foregroundStyle(.secondary)
                    field(\.outputPerMillion)
                }
                .disabled(trimmedModel.isEmpty)
            }
        }
    }

    private var trimmedModel: String { model.trimmingCharacters(in: .whitespaces) }

    private var subtitle: String {
        if let help = PriceText.help(prices.catalog, provider: provider) { return help }
        return speech
            ? L("按录音时长计费，美元 / 分钟。留空则不计入花费。", "Per minute of audio, in USD. Leave empty to leave it out of the spend.")
            : L("美元 / 百万 token（服务商不返回用量时按字数估算）。留空则不计入花费。",
                "USD per million tokens (estimated from the text when the server doesn't say). Leave empty to leave it out of the spend.")
    }

    private var openRouterPrice: String {
        PriceText.caption(prices.catalog, provider: provider, model: model, speech: speech) ?? "—"
    }

    private func field(_ keyPath: WritableKeyPath<ModelPrice, Double?>) -> some View {
        TextField("$", value: Binding<Double?>(
            get: { settings.customPrice(provider, model)?[keyPath: keyPath] },
            set: { value in
                var price = settings.customPrice(provider, model) ?? ModelPrice()
                price[keyPath: keyPath] = value.map { max(0, $0) }
                settings.setCustomPrice(provider, model, price)
            }
        ), format: .number.precision(.fractionLength(0...6)), prompt: Text(verbatim: "$"))
        .labelsHidden()
        .textFieldStyle(.roundedBorder)
        .multilineTextAlignment(.trailing)
        .frame(width: 80)
    }
}

/// The monthly spending limit: off by default; when on, a reminder in the capsule as this month's spend nears it and
/// when it reaches it (see `SpendLimit`). It never stops a dictation.
private struct SpendLimitSection: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var usage = UsageStore.shared

    var body: some View {
        CardSection(title: L("花费", "Spending")) {
            // What it does is in its "?": a reminder only, never a stop.
            CardRow(icon: PriceRow.symbol, title: L("每月花费上限", "Monthly spending limit"),
                    help: Self.help, isOn: $settings.spendLimitEnabled)
            if settings.spendLimitEnabled {
                CardDivider()
                CardRow(icon: "chart.bar", title: L("上限", "Limit"), subtitle: spentLine) {
                    HStack(spacing: Space.xs) {
                        TextField("$", value: Binding<Double>(
                            get: { settings.monthlySpendLimit },
                            set: { settings.monthlySpendLimit = $0.isFinite ? max(0, $0) : 0 }
                        ), format: .number.precision(.fractionLength(0...2)), prompt: Text(verbatim: "$"))
                        .labelsHidden()
                        .textFieldStyle(.roundedBorder)
                        .multilineTextAlignment(.trailing)
                        .frame(width: 80)
                        Text(L("美元/月", "$/month")).textStyle(.caption).foregroundStyle(.secondary)
                    }
                }
                // This month against the limit, a thin bar under its row (round 9 §4.9).
                if settings.monthlySpendLimit > 0 {
                    ProgressView(value: min(spent / settings.monthlySpendLimit, 1))
                        .progressViewStyle(.linear)
                        .tint(spent >= settings.monthlySpendLimit ? Color.orange : Brand.ink)
                        .padding(.leading, RowMetrics.textInset)
                        .padding(.trailing, RowMetrics.inset)
                        .padding(.bottom, Space.m)
                        .accessibilityLabel(spentLine)
                }
            }
        }
    }

    private var spent: Double { usage.ledger.month(CalendarDay(Date())).cost }

    /// What this month has cost so far, against the limit.
    private var spentLine: String {
        let spent = UsageFormat.money(usage.ledger.month(CalendarDay(Date())).cost)
        return L("本月已花费 \(spent)", "\(spent) spent this month")
    }

    static var help: String {
        let percent = Int((SpendLimit.warningFraction * 100).rounded())
        return L("本月花费到上限的 \(percent)% 时提醒一次，到上限时再提醒一次，在听写后的录音浮窗里。只是提醒，不会停止或取消听写。只计入知道价格的请求：OpenRouter 的请求，以及在本页填了价格的其他服务商的模型。按本地时间的自然月计算，每月 1 日重新开始；调高上限后，提醒也会重新开始。",
                 "You're reminded in the capsule after a dictation once this month's spend reaches \(percent)% of the limit, and again when it reaches the limit. It's only a reminder: no dictation is stopped or cancelled. Only requests with a known price count: OpenRouter's, and other providers' models you've entered a price for on this page. Months follow your local time and start over on the 1st, and so do the reminders when you raise the limit.")
    }
}
