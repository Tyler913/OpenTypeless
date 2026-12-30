// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

/// Picks a model (WO-171: AI providers' steps and a mode's editor share it; round 9b's chip picker before): what stands
/// over the models (`header`: the provider's pop-up, or a mode's "Same as clean-up"), a field that searches the models or
/// takes any model ID, and the list, bounded, the current model ticked; Return takes the model that's meant
/// (`ModelChoices.entered`), and "Use '…'" at the list's end what's typed as it is. WO-189: the clean-up models used lately stand over the others, and a row says the model's short name,
/// its maker's mark and its price; the whole ID is in its tooltip. As Windows' `ModelPicker`.
struct ModelPicker<Header: View>: View {
    /// The current model's ID; "" for none of its own.
    @Binding var model: String
    /// The clean-up's provider, for its models' prices and those used lately; nil for a speech step, which has neither.
    let provider: ProviderID?
    let models: [APIClient.ModelInfo]
    /// What the list says while it has no models.
    let emptyNote: String
    let close: () -> Void
    let header: Header
    @State private var query = ""
    /// Worked out as the picker opens and when the models come in, not as it draws.
    @State private var facts = Facts()
    @FocusState private var queryFocused: Bool
    @ObservedObject private var prices = PriceStore.shared

    /// What the list needs to know of its models beside themselves.
    private struct Facts {
        /// The models used lately, newest first (`ModelChoices.recent`).
        var recent: [String] = []
        /// The short names that don't tell two of the models apart (`ModelChoices.sharedNames`).
        var sharedNames: Set<String> = []
    }

    /// Spelled out, since two other files make one: a memberwise init can't be relied on to be visible there with private
    /// state in the struct.
    init(model: Binding<String>, provider: ProviderID?, models: [APIClient.ModelInfo],
         emptyNote: String = L("填写 API Key 后可浏览模型", "Add an API key to browse models"),
         close: @escaping () -> Void, @ViewBuilder header: () -> Header) {
        _model = model
        self.provider = provider
        self.models = models
        self.emptyNote = emptyNote
        self.close = close
        self.header = header()
    }

    var body: some View {
        let facts = UISnapshots.active ? currentFacts() : self.facts
        let shown = ModelChoices.sections(models, recent: facts.recent, query: typed == current ? "" : typed)
        let priced = models.contains { price($0.id) != nil }
        return VStack(alignment: .leading, spacing: Space.s) {
            header
            TextField("", text: $query)
                .fieldPrompt(L("搜索或输入模型 ID", "Search or type a model ID"), isEmpty: query.isEmpty, isLabel: true)
                .multilineTextAlignment(.leading)
                // The sheet's field (WO-223), as every other one: the system's bordered one can't say where its text stands.
                .sheetField()
                .overlay(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
                    .strokeBorder(Sheet.accent.opacity(queryFocused ? 0.6 : 0), lineWidth: 1))
                .focused($queryFocused)
                .onSubmit { use(ModelChoices.entered(typed, current: current, models: models, recent: facts.recent)) }
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    if models.isEmpty {
                        Text(emptyNote)
                            .textStyle(.caption)
                            .foregroundStyle(.secondary)
                            .padding(.horizontal, Space.s)
                            .frame(minHeight: ModelPickerMetrics.rowHeight)
                    }
                    if !shown.recent.isEmpty {
                        ModelPickerHeading(title: L("最近用过", "Used lately"), note: priced ? Self.priceNote : nil)
                        ForEach(shown.recent, id: \.self) { row($0, facts.sharedNames) }
                    }
                    if headsOthers(shown, priced: priced) {
                        ModelPickerHeading(title: shown.recent.isEmpty ? L("模型列表", "Models") : L("其他模型", "Other models"),
                                           note: priced && shown.recent.isEmpty ? Self.priceNote : nil)
                    }
                    ForEach(shown.others, id: \.self) { row($0, facts.sharedNames) }
                    if let custom {
                        ModelPickerRow(title: L("使用「\(custom)」", "Use “\(custom)”"), checked: false) { use(custom) }
                    }
                }
            }
            .frame(height: min(ModelPickerMetrics.listHeight, CGFloat(rowCount(shown, priced: priced)) * ModelPickerMetrics.rowHeight))
        }
        .padding(Space.m)
        .frame(width: ModelPickerMetrics.width)
        .onAppear {
            query = current
            // `facts` alone is the body's constant.
            self.facts = currentFacts()
            // A picture draws no caret in the field, which would blink from one run to the next.
            guard !UISnapshots.active else { return }
            DispatchQueue.main.async { queryFocused = true }
        }
        // They came in, or a provider was picked in the header.
        .onChange(of: models) { self.facts = currentFacts() }
    }

    private func row(_ id: String, _ sharedNames: Set<String>) -> some View {
        ModelChoiceRow(id: id, name: ModelChoices.rowName(id, shared: sharedNames), price: price(id), checked: id == current) {
            use(id)
        }
    }

    /// What a row's price is of, at the end of the first heading.
    private static var priceNote: String { L("输入 / 输出，每百万 token", "In / out per 1M tokens") }

    /// The provider's price for a model, as AI providers says it; nil when it isn't known.
    private func price(_ id: String) -> ModelPrice? {
        guard let provider else { return nil }
        if ModelLists.sample != nil { return ModelLists.samplePrice(id) }
        return prices.price(provider, id)
    }

    /// The history keeps the model each dictation's clean-up used, a mode's own included, but not the provider: of those,
    /// the ones this provider lists.
    private func currentFacts() -> Facts {
        guard provider != nil else { return Facts(sharedNames: ModelChoices.sharedNames(models)) }
        if ModelLists.sample != nil {
            return Facts(recent: ModelLists.sampleRecent, sharedNames: ModelChoices.sharedNames(models))
        }
        // A backup that stepped in isn't a model that was chosen.
        let used = HistoryStore.shared.records.prefix(ModelChoices.recordsRead).lazy
            .map { record in record.timing?.usedBackup == true ? nil : record.timing?.polishModel }
        return Facts(recent: ModelChoices.recent(used, models: models), sharedNames: ModelChoices.sharedNames(models))
    }

    private var current: String { model.trimmingCharacters(in: .whitespaces) }
    private var typed: String { query.trimmingCharacters(in: .whitespaces) }

    /// What's typed, when it isn't the current model or one listed: the list's last row takes it as it is.
    private var custom: String? {
        guard !typed.isEmpty, typed != current, !models.contains(where: { $0.id == typed }) else { return nil }
        return typed
    }

    /// Whether the models not used lately have a heading: under those that were, or to say what the prices are of.
    private func headsOthers(_ shown: ModelChoices.Sections, priced: Bool) -> Bool {
        !shown.others.isEmpty && (priced || !shown.recent.isEmpty)
    }

    private func rowCount(_ shown: ModelChoices.Sections, priced: Bool) -> Int {
        let headings = (shown.recent.isEmpty ? 0 : 1) + (headsOthers(shown, priced: priced) ? 1 : 0)
        return max(1, shown.count + headings + (custom == nil ? 0 : 1) + (models.isEmpty ? 1 : 0))
    }

    private func use(_ id: String) {
        guard !id.isEmpty else { return }
        model = id
        close()
    }
}

enum ModelPickerMetrics {
    /// Room for a long short name beside its price.
    static let width: CGFloat = 400
    static let rowHeight: CGFloat = 28
    /// The list's most, ten rows; more scroll.
    static let listHeight: CGFloat = 280
    /// A maker's mark in a row; its room is kept where there's none, so the names line up.
    static let markSide: CGFloat = 20
}

/// What stands over some of the picker's models: "Used lately" and, at the end of the first, what a price is of.
private struct ModelPickerHeading: View {
    let title: String
    let note: String?

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.s) {
            Text(title).textStyle(.detail).accessibilityAddTraits(.isHeader)
            Spacer(minLength: Space.s)
            if let note { Text(note).textStyle(.caption) }
        }
        .foregroundStyle(.secondary)
        .lineLimit(1)
        .padding(.horizontal, Space.s)
        .frame(maxWidth: .infinity, minHeight: ModelPickerMetrics.rowHeight, alignment: .leading)
    }
}

/// One of the provider's models (WO-189): a tick while it's the choice, its maker's mark when there is one, its name (cut in
/// its middle, where its ends tell models apart) and what it costs, in and out. The whole ID is in the tooltip and, with
/// the price in full, said by VoiceOver. The mark is looked up as the row is drawn, so only for those on screen.
private struct ModelChoiceRow: View {
    let id: String
    let name: String
    let price: ModelPrice?
    let checked: Bool
    let action: () -> Void

    var body: some View {
        let cost = ModelChoices.priceLine(price)
        return Button(action: action) {
            HStack(spacing: Space.s) {
                Image(systemName: "checkmark")
                    .font(.icon(IconSize.small, weight: .semibold))
                    .foregroundStyle(Brand.ink)
                    .opacity(checked ? 1 : 0)
                mark.frame(width: ModelPickerMetrics.markSide, height: ModelPickerMetrics.markSide)
                Text(name).textStyle(.body).lineLimit(1).truncationMode(.middle)
                Spacer(minLength: Space.s)
                if let short = ModelChoices.price(price) {
                    Text(short).textStyle(.caption, numeric: true).foregroundStyle(.secondary).lineLimit(1).fixedSize()
                }
            }
            .padding(.horizontal, Space.s)
            .frame(maxWidth: .infinity, minHeight: ModelPickerMetrics.rowHeight, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help(cost.map { id + "\n" + $0 } ?? id)
        .accessibilityLabel(name == id ? id : "\(name), \(id)")
        .accessibilityValue(cost ?? "")
        .accessibilityAddTraits(checked ? AccessibilityTraits.isSelected : AccessibilityTraits())
    }

    @ViewBuilder private var mark: some View {
        if let logo = ModelLogo.forModel(id), let image = LogoImages.image(logo) {
            LogoTile(image: image, size: ModelPickerMetrics.markSide)
        } else {
            Color.clear
        }
    }
}

/// A row of the picker's header: a tick while it's the choice, its title and, for a mode's "Same as clean-up", the model that is under it.
struct ModelPickerRow: View {
    let title: String
    var detail: String? = nil
    let checked: Bool
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: Space.s) {
                Image(systemName: "checkmark")
                    .font(.icon(IconSize.small, weight: .semibold))
                    .foregroundStyle(Brand.ink)
                    .opacity(checked ? 1 : 0)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 0) {
                    Text(title).textStyle(.body).lineLimit(1).truncationMode(.middle)
                    if let detail {
                        Text(detail).textStyle(.caption).foregroundStyle(.secondary).lineLimit(1).truncationMode(.tail)
                    }
                }
                Spacer(minLength: 0)
            }
            .padding(.horizontal, Space.s)
            .frame(maxWidth: .infinity, minHeight: ModelPickerMetrics.rowHeight, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(checked ? AccessibilityTraits.isSelected : AccessibilityTraits())
    }
}

/// The clean-up providers' models as a mode's picker lists them (WO-171): fetched when the picker opens, not with the
/// editor, and kept while Settings is open (`SettingsNavigation.reset` forgets them as the window closes). A list that came
/// back empty (no key, no network) is asked for again the next time.
@MainActor
final class ModelLists: ObservableObject {
    /// The list for a provider as it's set up now; nil while it isn't in.
    @Published private var lists: [String: [APIClient.ModelInfo]] = [:]
    /// The provider being asked, by the same key.
    @Published private var loading: Set<String> = []
    /// How often the lists were forgotten: one asked for before that isn't kept when it comes (WO-177).
    private var forgotten = 0

    /// What the pictures list in place of a provider's models (`modes-mode-model-picker-en.png`); nil otherwise.
    static var sample: [APIClient.ModelInfo]?
    /// With `sample`: those used lately, and what one costs. OpenAI's have none, as a model whose price isn't known.
    static let sampleRecent = ["google/gemini-sample-1-flash-lite", "anthropic/claude-sample-2", "openai/gpt-sample-3-mini"]

    static func samplePrice(_ id: String) -> ModelPrice? {
        if id.hasPrefix("google/") { return ModelPrice(inputPerMillion: 0.25, outputPerMillion: 1.5) }
        return id.hasPrefix("anthropic/") ? ModelPrice(inputPerMillion: 3, outputPerMillion: 15) : nil
    }

    /// A provider as it's set up: its name, where it is and whether it has a key, never the key.
    private static func key(_ provider: ProviderID, _ settings: AppSettings) -> String {
        "\(provider.rawValue)|\(settings.baseURL(for: provider))|\(settings.apiKey(for: provider).count)"
    }

    func models(of provider: ProviderID, settings: AppSettings) -> [APIClient.ModelInfo] {
        Self.sample ?? lists[Self.key(provider, settings)] ?? []
    }

    func isLoading(_ provider: ProviderID, settings: AppSettings) -> Bool {
        loading.contains(Self.key(provider, settings))
    }

    func load(_ provider: ProviderID, settings: AppSettings) async {
        let key = Self.key(provider, settings)
        guard lists[key] == nil, !loading.contains(key) else { return }
        loading.insert(key)
        let asked = forgotten
        let models = await ModelsPage.models(of: provider, speech: false, settings: settings)
        guard asked == forgotten else { return }
        loading.remove(key)
        if !models.isEmpty { lists[key] = models }
    }

    func forget() {
        forgotten += 1
        if !loading.isEmpty { loading = [] }
        if !lists.isEmpty { lists = [:] }
    }
}
