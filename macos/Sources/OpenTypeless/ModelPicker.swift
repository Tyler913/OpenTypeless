// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

/// Picks a model (WO-171: AI providers' steps and a mode's editor share it; round 9b's chip picker before): what stands
/// over the models (`header`: the provider's pop-up, or a mode's "Same as clean-up"), a field that searches the models or
/// takes any model ID, and the list, bounded, the current model ticked; "Use '…'" at its end, or Return, takes what's
/// typed as it is. As Windows' `ModelPicker`.
struct ModelPicker<Header: View>: View {
    /// The current model's ID; "" for none of its own.
    @Binding var model: String
    let models: [APIClient.ModelInfo]
    /// What the list says while it has no models.
    let emptyNote: String
    let close: () -> Void
    let header: Header
    @State private var query = ""
    @FocusState private var queryFocused: Bool

    /// Spelled out, since two other files make one: a memberwise init can't be relied on to be visible there with private
    /// state in the struct.
    init(model: Binding<String>, models: [APIClient.ModelInfo],
         emptyNote: String = L("填写 API Key 后可浏览模型", "Add an API key to browse models"),
         close: @escaping () -> Void, @ViewBuilder header: () -> Header) {
        _model = model
        self.models = models
        self.emptyNote = emptyNote
        self.close = close
        self.header = header()
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            header
            TextField(L("搜索或输入模型 ID", "Search or type a model ID"), text: $query,
                      prompt: Text(L("搜索或输入模型 ID", "Search or type a model ID")))
                .labelsHidden()
                .textFieldStyle(.roundedBorder)
                .focused($queryFocused)
                .onSubmit { use(typed) }
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    if models.isEmpty {
                        Text(emptyNote)
                            .textStyle(.caption)
                            .foregroundStyle(.secondary)
                            .padding(.horizontal, Space.s)
                            .frame(minHeight: ModelPickerMetrics.rowHeight)
                    }
                    ForEach(shown) { info in
                        ModelPickerRow(title: info.id, checked: info.id == current) { use(info.id) }
                    }
                    if let custom {
                        ModelPickerRow(title: L("使用「\(custom)」", "Use “\(custom)”"), checked: false) { use(custom) }
                    }
                }
            }
            .frame(height: min(ModelPickerMetrics.listHeight, CGFloat(rowCount) * ModelPickerMetrics.rowHeight))
        }
        .padding(Space.m)
        .frame(width: ModelPickerMetrics.width)
        .onAppear {
            query = current
            // A picture draws no caret in the field, which would blink from one run to the next.
            guard !UISnapshots.active else { return }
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

    private func use(_ id: String) {
        guard !id.isEmpty else { return }
        model = id
        close()
    }
}

enum ModelPickerMetrics {
    static let width: CGFloat = 360
    static let rowHeight: CGFloat = 28
    /// The list's most, ten rows; more scroll.
    static let listHeight: CGFloat = 280
}

/// A row of the picker: a tick while it's the choice, its title (an ID is cut in its middle, where its ends tell models
/// apart) and, for a mode's "Same as clean-up", the model that is under it.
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

    /// What the pictures list in place of a provider's models (`keys-mode-model-picker-en.png`); nil otherwise.
    static var sample: [APIClient.ModelInfo]?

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
