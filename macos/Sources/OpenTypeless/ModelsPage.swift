// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import Combine
import SwiftUI
import TypelessCore
import UniformTypeIdentifiers

// MARK: - Models

/// The two steps on top of AI providers (WO-100; the Models page before). On the stage (4.0) the way from your voice to the
/// cursor with the model of each step on it (`ModelFlow`: the maker's mark, the model's short name, its step and provider,
/// Change opening the picker); under it a section for each step's everyday settings, everything else (hosts, prices to enter,
/// speech's backup, offline recognition) folded under the step's More options, whose line says what they are. The providers
/// the steps use without a key are asked for theirs in a banner above the stage (`MissingKeysBanner`). Providers and Spending
/// follow (`AIProvidersPage`).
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
    /// Whether speech to text's and clean-up's More options are open: closed when the page opens, what they hold said in
    /// the summary instead, until the chevron, the backup's switch or a landing on a row inside opens them.
    @State private var sttMoreOpen: Bool? = nil
    @State private var polishMoreOpen: Bool? = nil

    private var sttMoreShown: Bool { sttMoreOpen ?? false }
    private var polishMoreShown: Bool { polishMoreOpen ?? false }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xl) {
            // The providers the steps use with no key yet: where each key is pasted, above the steps (WO-181).
            MissingKeysBanner(settings: settings)
            ModelFlow {
                speechCard
                cleanUpCard
            }
            SheetPairs {
                speechSection
                cleanUpSection
            }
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
            // Turning the backup on keeps the fold open, to show what it will use.
            if settings.polishBackupEnabled { polishMoreOpen = true }
        }
        .onChange(of: settings.sttBackupEnabled) {
            if settings.sttBackupEnabled { sttMoreOpen = true }
        }
        .onAppear { openForLanding() }
        .onChange(of: navigation.landing?.serial) { openForLanding() }
    }

    // MARK: The stage

    @ViewBuilder private var speechCard: some View {
        if settings.speechEngine == .onDevice {
            // On-device is an engine beside the providers: no model to change, no key, price or backup.
            FlowCard(section: Self.speechTitle, name: L("设备端", "On-device"), detail: Self.speechTitle) {
                SymbolMark(symbol: "laptopcomputer")
            } trailing: {
                EmptyView()
            }
        } else {
            FlowCard(section: Self.speechTitle, row: Self.modelTitle, name: Self.shortName(settings.sttModel, settings.sttProvider),
                     detail: "\(Self.speechTitle)\u{00A0}· \(settings.sttProvider.displayName)", help: speechModelHelp) {
                ProviderMark.view(model: settings.sttModel, provider: settings.sttProvider, size: StepMetrics.markSide)
            } trailing: {
                ModelChange(provider: settings.sttProvider, options: ProviderID.allCases.filter(\.supportsSTT),
                            settings: settings, model: $settings.sttModel, models: sttModels, speech: true) { settings.selectSTTProvider($0) }
            }
        }
    }

    /// The model stays in view while clean-up is off (keeping its value), and says so under its name.
    private var cleanUpCard: some View {
        let state = settings.polishEnabled ? settings.polishProvider.displayName : PolishStrength.off.displayName
        return FlowCard(section: Self.cleanUpTitle, row: Self.modelTitle,
                        name: Self.shortName(settings.polishModel, settings.polishProvider),
                        detail: "\(Self.cleanUpTitle)\u{00A0}· \(state)", help: cleanUpModelHelp) {
            ProviderMark.view(model: settings.polishModel, provider: settings.polishProvider, size: StepMetrics.markSide)
                .opacity(settings.polishEnabled ? 1 : 0.5)
        } trailing: {
            ModelChange(provider: settings.polishProvider, options: ProviderID.allCases.filter(\.supportsChat),
                        settings: settings, model: $settings.polishModel, models: chatModels) { settings.selectPolishProvider($0) }
        }
    }

    /// What the speech model takes of the vocabulary, and where its price comes from.
    private var speechModelHelp: String? {
        PriceText.joined(
            VocabularyHints.style(provider: settings.sttProvider, model: settings.sttModel) != nil
                ? L("词汇表会作为拼写提示发给这个模型", "The vocabulary goes to this model as spelling hints")
                : L("这个模型不接收词汇提示，词汇表只用于文字整理", "This model takes no vocabulary hints; your vocabulary is used in clean-up only"),
            PriceText.help(prices.catalog, provider: settings.sttProvider))
    }

    private var cleanUpModelHelp: String? {
        PriceText.joined(
            settings.polishProvider.minimisesReasoning
                ? L("推理会自动关闭或降到最低，以减少延迟", "Reasoning is turned off or minimised for speed") : nil,
            PriceText.help(prices.catalog, provider: settings.polishProvider))
    }

    /// Whether both steps' folds are closed: their panels then end on one line.
    private var isEven: Bool { !sttMoreShown && !polishMoreShown }

    // MARK: Speech to text

    private var speechSection: some View {
        CardSection(title: Self.speechTitle,
                    help: PriceText.joined(L("长语音会在停顿处自动切成 ≤28 秒的片段，边录边转，每片失败会自动重试。",
                                             "Long recordings are split at pauses into ≤28 s segments that are transcribed while you talk, each retried on failure."),
                                           settings.speechEngine == .onDevice ? nil : speechModelHelp),
                    fills: isEven) {
            CardRow(icon: "waveform.circle", title: Self.whereTitle,
                    help: L("「这台 Mac」用 macOS 自带的语音识别在这台 Mac 上转写：不需要 API Key，录音不会离开电脑。第一次用某种语言时会先下载它的语音模型。文字整理仍然用下面的服务商；没有配置时，文字按识别结果直接插入。",
                            "On this Mac uses the speech recognition built into macOS: no API key, and your recording never leaves it. A language's speech model is downloaded the first time you use it. Clean-up still uses its provider below; without one, the text goes in as recognised.")) {
                SheetPopUp(title: Self.whereTitle, selection: $settings.speechEngine, value: whereName) {
                    Text(Self.onlineName).tag(SpeechEngine.provider)
                    Text(Self.thisMacName).tag(SpeechEngine.onDevice)
                }
            }
            if settings.speechEngine == .onDevice {
                // Only while it needs noticing (downloading, failed, no model for the language), its hairline above it.
                OnDeviceModelRow(locale: onDeviceLocale, icon: "arrow.down.circle")
            }
            CardDivider()
            CardRow(icon: "character.bubble", title: L("说话语言", "Spoken language"),
                    help: L("固定语言可以提高准确率；中英混说请选自动", "Fixing it can help accuracy; use Auto for mixed speech")) {
                SheetPopUp(title: L("说话语言", "Spoken language"), selection: $settings.sttLanguage, value: languageName) {
                    Text(L("自动检测", "Auto-detect")).tag("")
                    ForEach(AppLanguage.supported) { language in
                        Text(Self.languageLabel(language)).tag(language.rawValue)
                    }
                }
            }
            if settings.speechEngine == .provider {
                CardDivider()
                sttMore
            }
        }
    }

    /// Speech to text's More options, folded under one row: OpenRouter's host (or the price to enter for another
    /// provider), the backup asked when a segment is slow or fails, and on-device recognition standing in while offline,
    /// with its model's download.
    @ViewBuilder private var sttMore: some View {
        FoldRow(icon: "slider.horizontal.3", title: Self.moreTitle, summary: sttMoreSummary,
                help: L("请求太慢或失败时，同时请求备用服务商；断网时，在本机识别。", "A backup provider for when a request is slow or fails, and on-device recognition while the network is down."),
                isOpen: Binding(get: { sttMoreShown }, set: { sttMoreOpen = $0 })) {
            EmptyView()
        }
        if sttMoreShown {
            Group {
                if settings.sttProvider == .openrouter {
                    // Only when the model has more than one host; its hairline with it.
                    SpeechHostRow(settings: settings, model: settings.sttModel)
                } else {
                    CardDivider()
                    PriceRow(settings: settings, provider: settings.sttProvider, model: settings.sttModel, speech: true)
                }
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

    // MARK: Clean-up

    private var cleanUpSection: some View {
        // What clean-up does and where its strength lives, as Speech to text's ⓘ says how it transcribes (round 13a).
        CardSection(title: Self.cleanUpTitle,
                    help: PriceText.joined(L("说完后，语言模型会先整理文字再插入：补好标点，去掉口头禅和改口，需要时分段、整理成列表，意思不变。改动多少由整理强度决定，在「模式」的「听写」里设置；某个应用还可以在「应用」页单独设置。",
                                             "After speech to text, a language model tidies the text before it goes in: punctuation, fillers and false starts, and paragraphs or lists where they help, keeping your meaning. How much it changes is its strength, set under Dictate in Modes; an app can have its own on the Apps page."),
                                           cleanUpModelHelp),
                    fills: isEven) {
            // The strength's one home is Dictate's page (WO-194): here its value, on a button that lands there (WO-181).
            CardRow(icon: "square.and.pencil", title: L("整理强度", "Strength"), help: StrengthText.help) {
                SetElsewhere(title: L("整理强度", "Strength"), value: settings.polishStrength.displayName, place: UiLines.strengthHome) {
                    self.navigation.land(on: UiLines.strengthAnchor,
                                         returningTo: SettingsAnchor(page: .ai, section: Self.cleanUpTitle, row: L("整理强度", "Strength")))
                }
            }
            // Off: the backup, the host and the price are hidden, and keep their values.
            if settings.polishEnabled {
                CardDivider()
                CardRow(title: Self.backupTitle,
                        help: L("首选模型 \(hedgeDelayLabel) 内还没开始输出、或请求失败时，同时请求备用模型，用先出字的那个",
                                "If the main model hasn't started answering within \(hedgeDelayLabel), or fails, the backup is asked too and the first to answer wins")) {
                    BackupMenu(isOn: $settings.polishBackupEnabled,
                               name: Self.shortName(settings.polishBackupModel, settings.polishBackupProvider)) {
                        self.settings.polishBackupEnabled = true
                        self.polishMoreOpen = true
                    }
                }
                CardDivider()
                polishMore
            }
        }
    }

    /// Clean-up's More options, folded under one row as speech to text's are: OpenRouter's host (or the price to enter for
    /// another provider), then what the backup uses while it's on (its switch is the pop-up over them).
    @ViewBuilder private var polishMore: some View {
        FoldRow(icon: "slider.horizontal.3", title: Self.moreTitle, summary: polishMoreSummary,
                isOpen: Binding(get: { polishMoreShown }, set: { polishMoreOpen = $0 })) {
            EmptyView()
        }
        if polishMoreShown {
            Group {
                if settings.polishProvider == .openrouter {
                    HostRow(settings: settings, model: settings.polishModel, dividerInset: FoldIndent.divider)
                } else {
                    CardDivider(inset: FoldIndent.divider)
                    PriceRow(settings: settings, provider: settings.polishProvider, model: settings.polishModel, speech: false)
                }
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

    // MARK: Titles and lines

    static var speechTitle: String { L("语音转文字", "Speech to text") }
    static var cleanUpTitle: String { L("文字整理", "Clean-up") }
    static var modelTitle: String { L("模型", "Model") }
    static var moreTitle: String { L("更多选项", "More options") }
    static var backupTitle: String { L("太慢或失败时用备用", "Backup when slow or failing") }

    /// A clean-up model's price when one is known: OpenRouter's live one, or the one entered for another provider's.
    private func price(_ provider: ProviderID, _ model: String) -> String? {
        PriceText.caption(prices.catalog, provider: provider, model: model, speech: false)
            ?? PriceText.entered(settings, provider: provider, model: model, speech: false)
    }

    /// Where speech becomes text (WO-181; "Engine" before): with a provider online, or on this Mac.
    static var whereTitle: String { L("在哪里转写", "Where it runs") }
    private static var onlineName: String { L("在线服务商", "Online") }
    private static var thisMacName: String { L("这台 Mac", "On this Mac") }

    private var whereName: String { settings.speechEngine == .onDevice ? Self.thisMacName : Self.onlineName }

    private static func languageLabel(_ language: AppLanguage) -> String {
        language == .zh ? "中文" : language.nativeName
    }

    private var languageName: String {
        AppLanguage.supported.first { $0.rawValue == settings.sttLanguage }.map(Self.languageLabel) ?? L("自动检测", "Auto-detect")
    }

    /// More options' line while closed: the backup's model or "No backup", then on-device recognition while offline.
    private var sttMoreSummary: String {
        var parts = [settings.sttBackupEnabled
            ? L("备用：\(Self.shortName(settings.sttBackupModel, settings.sttBackupProvider))",
                "Backup: \(Self.shortName(settings.sttBackupModel, settings.sttBackupProvider))")
            : L("无备用", "No backup")]
        if settings.onDeviceWhenOffline {
            parts.append(offlineModelMissing
                ? L("离线识别需下载语音模型", "Offline needs the speech model")
                : L("离线时用设备端识别", "On-device when offline"))
        }
        return parts.joined(separator: " · ")
    }

    /// Clean-up's More options while closed: who runs the model and what it costs ("Automatic host · In $0.25 · Out $1.50 /
    /// 1M tokens"), or for another provider's model its price, or that it has none yet.
    private var polishMoreSummary: String {
        let price = self.price(settings.polishProvider, settings.polishModel)
        guard settings.polishProvider == .openrouter else { return price ?? PriceText.none }
        let host = settings.openRouterHost(for: settings.polishModel).map { L("托管方：\($0)", "Host: \($0)") }
            ?? L("自动选择托管方", "Automatic host")
        return [host, price].compactMap { $0 }.joined(separator: " · ")
    }

    /// The model's short name, the last part of its ID ("mai-transcribe-2" for "microsoft/mai-transcribe-2"), or the
    /// provider's name while there's none.
    nonisolated static func shortName(_ model: String, _ provider: ProviderID) -> String {
        let trimmed = model.trimmingCharacters(in: .whitespaces)
        guard let last = trimmed.split(separator: "/").last, !last.isEmpty else { return provider.displayName }
        return String(last)
    }

    /// The rows inside each More options, by title: a landing on one of them opens its fold first, then lights the row.
    private static var sttMoreRows: Set<String> {
        [L("托管方", "Host"), L("价格", "Price"), backupTitle, L("备用服务商", "Backup provider"), L("备用模型 ID", "Backup model ID"),
         L("离线时用设备端识别", "Use on-device recognition when offline"), L("语音模型", "Speech model")]
    }

    private static var polishMoreRows: Set<String> {
        [L("托管方", "Host"), L("价格", "Price"), L("备用服务商", "Backup provider"), L("备用模型 ID", "Backup model ID")]
    }

    /// Opens the fold a landing's row is in: a search result inside a closed fold shows its row.
    private func openForLanding() {
        guard let anchor = navigation.landing?.anchor, anchor.page == .ai, let row = anchor.row else { return }
        if anchor.section == Self.speechTitle, Self.sttMoreRows.contains(row) { sttMoreOpen = true }
        if anchor.section == Self.cleanUpTitle, Self.polishMoreRows.contains(row) { polishMoreOpen = true }
    }

    private var hedgeDelayLabel: String {
        HedgedPolish.defaultHedgeDelay.formatted(.number.precision(.fractionLength(0...2))) + L(" 秒", " s")
    }

    private func loadModels(_ id: ProviderID, speech: Bool) async -> [APIClient.ModelInfo] {
        await Self.models(of: id, speech: speech, settings: settings)
    }

    /// The models `id` lists for a step, as this page's pickers list them; a mode's picker (WO-171, `ModelLists`) lists the
    /// clean-up provider's from here too, so there's one list.
    static func models(of id: ProviderID, speech: Bool, settings: AppSettings) async -> [APIClient.ModelInfo] {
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

// MARK: A step's model (round 11 §4)

private enum StepMetrics {
    /// A step's mark: a provider's monogram, or a symbol on the control fill.
    static let markSide: CGFloat = 28
}

/// The backup of clean-up as its row's pop-up: none, or the model it uses, and a way to choose another (its provider and
/// its model stand under More options, which that opens).
private struct BackupMenu: View {
    @Binding var isOn: Bool
    let name: String
    let choose: () -> Void

    var body: some View {
        let none = L("无备用", "No backup")
        let value = isOn ? name : none
        Menu {
            Picker(ModelsPage.backupTitle, selection: $isOn) {
                Text(none).tag(false)
                Text(name).tag(true)
            }
            .pickerStyle(.inline)
            .labelsHidden()
            Divider()
            Button(L("选择备用模型…", "Choose the backup…"), action: choose)
        } label: {
            Text(value).lineLimit(1).truncationMode(.middle)
        }
        .menuStyle(.button)
        .buttonStyle(SheetButtonStyle(popUp: true))
        .menuIndicator(.hidden)
        .fixedSize()
        .textRect(value, insets: EdgeInsets(top: 0, leading: 10, bottom: 0, trailing: 2 * Space.s + IconSize.small))
        .help(value)
        .accessibilityLabel(ModelsPage.backupTitle)
        .accessibilityValue(value)
    }
}

/// A step's Change (round 11, in place of round 9b's chip): a sheet button that opens `ModelPicker`, which holds the
/// provider, the provider's models and a field for any model ID. Its tooltip is the whole ID the row shortens.
private struct ModelChange: View {
    let provider: ProviderID
    let options: [ProviderID]
    @ObservedObject var settings: AppSettings
    @Binding var model: String
    let models: [APIClient.ModelInfo]
    /// The speech step's: its models have no price per token and none used lately (WO-189).
    var speech = false
    let onSelect: (ProviderID) -> Void
    @State private var open = false

    var body: some View {
        Button(L("更换", "Change")) { open.toggle() }
            .help(model.trimmingCharacters(in: .whitespaces).isEmpty ? provider.displayName : "\(provider.displayName) · \(model)")
            .accessibilityLabel(L("模型", "Model"))
            .accessibilityValue("\(provider.displayName), \(model)")
            .accessibilityHint(L("选择服务商和模型", "Choose the provider and the model"))
            .popover(isPresented: $open, arrowEdge: .bottom) {
                // A provider picked here keeps it open, on that provider's models.
                ModelPicker(model: $model, provider: speech ? nil : provider, models: models, close: { open = false }) {
                    HStack(spacing: Space.s) {
                        Text(L("服务商", "Provider")).textStyle(.body).foregroundStyle(.secondary)
                        Spacer(minLength: Space.s)
                        ProviderPicker(selection: provider, options: options, settings: settings, onSelect: onSelect)
                    }
                }
            }
    }
}

/// A step's mark when it isn't a provider's: a symbol on the sheet's control fill, the size of a provider's mark.
private struct SymbolMark: View {
    let symbol: String

    var body: some View {
        Image(systemName: symbol)
            .font(.icon(IconSize.medium))
            .foregroundStyle(Sheet.secondary)
            .frame(width: StepMetrics.markSide, height: StepMetrics.markSide)
            .background(RoundedRectangle(cornerRadius: Radius.tile, style: .continuous).fill(Sheet.controlFill))
            .accessibilityHidden(true)
    }
}

extension View {
    /// A text field on a sheet (round 11 §2): no border, the control fill, 26 tall with the control's corners, the text in
    /// the row's size. `width` is the text's own, inside the field's padding; `lead`: more room before it. What it
    /// says while it's empty is a `fieldPrompt` before this one (WO-223).
    func sheetField(width: CGFloat? = nil, lead: CGFloat = 0) -> some View {
        textFieldStyle(.plain)
            .textStyle(.body)
            .foregroundStyle(Sheet.primary)
            .frame(width: width)
            .padding(.leading, lead)
            .padding(.horizontal, Space.s)
            .frame(height: Sheet.controlHeight)
            .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill))
    }
}

/// The speech model of the recognizer on this Mac for the spoken language: shown only while it needs noticing (being
/// downloaded, failed to download, or no model for the language); fetched as soon as on-device is picked. A row of the
/// card (WO-35), "Speech model" with what's happening under it and the progress or Retry at its end, and its hairline
/// with it, only while it shows: above it inside a fold, below it under Where it runs.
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
/// Inside More options' fold, so without an icon, its hairline above it.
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

/// An OpenRouter model's price as the caption under it, and where that price comes from (WO-29). Other providers' prices
/// are entered in a row of their own (`PriceRow`, under More options); once entered, a clean-up model's shows under it.
private enum PriceText {
    /// Said where a model of another provider's has no price entered.
    static var none: String { L("还没填价格", "No price entered yet") }

    /// The price entered for a provider other than OpenRouter's clean-up model, as OpenRouter's caption says it; nil for
    /// a speech model (its price is per minute, entered under More options) or none entered.
    static func entered(_ settings: AppSettings, provider: ProviderID, model: String, speech: Bool) -> String? {
        guard provider != .openrouter, !speech,
              let price = settings.customPrice(provider, model.trimmingCharacters(in: .whitespaces)),
              let input = price.inputPerMillion, let output = price.outputPerMillion else { return nil }
        let inText = UsageFormat.rate(input)
        let outText = UsageFormat.rate(output)
        return L("输入 \(inText) · 输出 \(outText) / 百万 token", "In \(inText) · Out \(outText) / 1M tokens")
    }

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
    /// The model's name, where the rows are a list of prices (Spending); Price beside the model itself.
    var title = L("价格", "Price")

    /// A price's figure inside its field (round 11: the sheet's filled field, 8 of padding each side).
    static let fieldWidth: CGFloat = 56

    var body: some View {
        CardRow(title: title, help: subtitle) {
            if provider == .openrouter {
                Text(openRouterPrice).textStyle(.detail).foregroundStyle(Sheet.secondary)
            } else if speech {
                HStack(spacing: Space.xs) {
                    field(\.perMinute)
                    Text(L("美元/分钟", "$/min")).textStyle(.detail).foregroundStyle(Sheet.secondary)
                }
                .disabled(trimmedModel.isEmpty)
            } else {
                HStack(spacing: Space.xs) {
                    Text(L("输入", "In")).textStyle(.detail).foregroundStyle(Sheet.secondary)
                    field(\.inputPerMillion)
                    Text(L("输出", "Out")).textStyle(.detail).foregroundStyle(Sheet.secondary)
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
        PriceText.caption(prices.catalog, provider: provider, model: model, speech: speech)
            ?? (speech ? L("按实际扣费", "As billed") : "—")
    }

    private func field(_ keyPath: WritableKeyPath<ModelPrice, Double?>) -> some View {
        TextField("", value: Binding<Double?>(
            get: { settings.customPrice(provider, model)?[keyPath: keyPath] },
            set: { value in
                var price = settings.customPrice(provider, model) ?? ModelPrice()
                price[keyPath: keyPath] = value.map { max(0, $0) }
                settings.setCustomPrice(provider, model, price)
            }
        ), format: .number.precision(.fractionLength(0...6)))
        .fieldPrompt("$", isEmpty: settings.customPrice(provider, model)?[keyPath: keyPath] == nil, isLabel: true,
                     alignment: .trailing)
        .multilineTextAlignment(.trailing)
        .sheetField(width: PriceRow.fieldWidth)
    }
}

/// Spending: what this month has cost with its two steps, the monthly limit (off by default; when on, a reminder in the
/// capsule as this month's spend nears it and when it reaches it, `SpendLimit`; it never stops a dictation), and the prices
/// it's counted with. Windows: `SpendLimitSection`.
struct SpendLimitSection: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var usage = UsageStore.shared
    @Environment(\.settingsLanding) private var landing
    @State private var pricesOpen = false

    var body: some View {
        CardSection(title: Self.title, fills: !pricesOpen) {
            CardRow(title: L("本月", "This month"), subtitle: month.cost > 0 ? SpendText.split(month) : nil) {
                FigureText(value: UsageFormat.spend(month.cost), style: .title2).fixedSize()
            }
            CardDivider()
            // What it does is in its "?": a reminder only, never a stop.
            CardRow(title: L("每月花费上限", "Monthly spending limit"),
                    subtitle: L("到达时提醒，不中断听写", "Reminds at the limit; never stops dictation"), help: Self.help) {
                HStack(spacing: Space.m) {
                    if settings.spendLimitEnabled { limitField }
                    RowSwitch(title: L("每月花费上限", "Monthly spending limit"), isOn: $settings.spendLimitEnabled)
                }
            }
            // This month against the limit, a thin bar under its row (round 9 §4.9).
            if settings.spendLimitEnabled, settings.monthlySpendLimit > 0 {
                ProgressView(value: min(month.cost / settings.monthlySpendLimit, 1))
                    .progressViewStyle(.linear)
                    .tint(month.cost >= settings.monthlySpendLimit ? Brand.warning : Sheet.accent)
                    .padding(.bottom, Space.s)
                    .accessibilityLabel(spentLine)
            }
            if !priced.isEmpty {
                CardDivider()
                FoldRow(title: L("价格", "Prices"), summary: pricesLine, isOpen: $pricesOpen) { EmptyView() }
                if pricesOpen {
                    ForEach(priced) { model in
                        CardDivider(inset: FoldIndent.divider)
                        PriceRow(settings: settings, provider: model.provider, model: model.model, speech: model.speech,
                                 title: ModelsPage.shortName(model.model, model.provider))
                    }
                    .padding(.leading, FoldIndent.rows)
                }
            }
        }
    }

    static var title: String { L("花费", "Spending") }

    /// A model a step uses, whose price stands under Prices.
    private struct Priced: Identifiable {
        let provider: ProviderID
        let model: String
        let speech: Bool
        var id: String { "\(provider.rawValue)|\(model)|\(speech)" }
    }

    /// The models in use online, each once: speech to text's and its backup, clean-up's and its backup.
    private var priced: [Priced] {
        var models: [Priced] = []
        func add(_ provider: ProviderID, _ model: String, speech: Bool) {
            let item = Priced(provider: provider, model: model, speech: speech)
            if !models.contains(where: { $0.id == item.id }) { models.append(item) }
        }
        if settings.speechEngine == .provider {
            add(settings.sttProvider, settings.sttModel, speech: true)
            if settings.sttBackupEnabled { add(settings.sttBackupProvider, settings.sttBackupModel, speech: true) }
        }
        if settings.polishEnabled {
            add(settings.polishProvider, settings.polishModel, speech: false)
            if settings.polishBackupEnabled { add(settings.polishBackupProvider, settings.polishBackupModel, speech: false) }
        }
        return models
    }

    /// Prices while it's closed: the first model in use that has none, which its requests are left out of the spend for;
    /// else where they come from.
    private var pricesLine: String {
        let missing = priced.first { model in
            guard model.provider != .openrouter else { return false }
            let price = settings.customPrice(model.provider, model.model.trimmingCharacters(in: .whitespaces))
            return model.speech ? price?.perMinute == nil : price?.inputPerMillion == nil || price?.outputPerMillion == nil
        }
        if let missing {
            let name = ModelsPage.shortName(missing.model, missing.provider)
            return L("\(name) 还没有价格，没有计入花费", "\(name) has no price, so it isn't counted")
        }
        return L("OpenRouter 的价格实时更新，其他服务商的自己填", "OpenRouter's are live; you enter other providers'")
    }

    /// The limit, its unit inside the field. What search calls Limit lands on it.
    private var limitField: some View {
        HStack(spacing: Space.xs) {
            TextField("", value: Binding<Double>(
                get: { settings.monthlySpendLimit },
                set: { settings.monthlySpendLimit = $0.isFinite ? max(0, $0) : 0 }
            ), format: .number.precision(.fractionLength(0...2)))
            // It always holds a number at rest; cleared to type another, it shows the "$".
            .fieldPrompt("$", isEmpty: false, isLabel: true, alignment: .trailing)
            .multilineTextAlignment(.trailing)
            .textFieldStyle(.plain)
            .textStyle(.body)
            .foregroundStyle(Sheet.primary)
            .frame(width: Self.limitWidth)
            .accessibilityLabel(L("上限", "Limit"))
            Text(L("美元/月", "$/month")).textStyle(.detail).foregroundStyle(Sheet.secondary).fixedSize()
        }
        .padding(.horizontal, Space.s)
        .frame(height: Sheet.controlHeight)
        .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill))
        .modifier(LandingTarget(landing: landsOnLimit ? landing : nil, scrollID: SettingsLanding.rowScrollID))
    }

    private static let limitWidth: CGFloat = 40

    private var landsOnLimit: Bool {
        landing?.anchor.section == Self.title && landing?.anchor.row == L("上限", "Limit")
    }

    private var month: UsageTotals { usage.ledger.month(CalendarDay(Date())) }

    /// What this month has cost so far, against the limit.
    private var spentLine: String {
        let spent = UsageFormat.money(month.cost)
        return L("本月已花费 \(spent)", "\(spent) spent this month")
    }

    static var help: String {
        let percent = Int((SpendLimit.warningFraction * 100).rounded())
        return L("本月花费到上限的 \(percent)% 时提醒一次，到上限时再提醒一次，在听写后的录音浮窗里。只是提醒，不会停止或取消听写。只计入知道价格的请求：OpenRouter 的请求，以及在本页填了价格的其他服务商的模型。按本地时间的自然月计算，每月 1 日重新开始；调高上限后，提醒也会重新开始。",
                 "You're reminded in the capsule after a dictation once this month's spend reaches \(percent)% of the limit, and again when it reaches the limit. It's only a reminder: no dictation is stopped or cancelled. Only requests with a known price count: OpenRouter's, and other providers' models you've entered a price for on this page. Months follow your local time and start over on the 1st, and so do the reminders when you raise the limit.")
    }
}
