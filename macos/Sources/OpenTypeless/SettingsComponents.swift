// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import Combine
import SwiftUI
import TypelessCore
import UniformTypeIdentifiers

// Helpers the settings pages share (WO-37 split SettingsPages.swift into one file per page): the fold of a group of
// rows, the provider picker, the model ID field with its browse menu, OpenRouter's host row, and small formatting
// extensions History, Home and the menu-bar panel use too.

/// How a folded group's rows sit under its header. On a sheet (round 11 §1) they are set in 16 (`Sheet.foldIndent`) with
/// the same hairlines as every row, starting at the indent (the padded rows' own edge: a sheet's `CardDivider` takes no
/// inset). Only the settings pages fold rows, and they are all sheets.
enum FoldIndent {
    /// The rows' leading padding.
    static let rows = Sheet.foldIndent
    /// A hairline's inset inside the padded rows: none, it starts at the indent.
    static let divider: CGFloat = 0
}

/// The header of a group of settings folded under one row (WO-29): its icon and title, a one-line summary while it's
/// closed, what else the row holds (a switch), and a chevron that opens and closes the group, turning as a disclosure's
/// does.
struct FoldRow<Trailing: View>: View {
    var icon: String? = nil
    let title: String
    let summary: String
    var help: String? = nil
    @Binding var isOpen: Bool
    @ViewBuilder var trailing: Trailing

    var body: some View {
        CardRow(icon: icon, title: title, subtitle: isOpen ? nil : summary, help: help) {
            HStack(spacing: Space.m) {
                trailing
                Button {
                    withAnimation(Motion.reduced ? nil : Motion.quick) { isOpen.toggle() }
                } label: {
                    Image(systemName: "chevron.right")
                        .font(.icon(IconSize.small, weight: .semibold))
                        .foregroundStyle(.secondary)
                        .rotationEffect(.degrees(isOpen ? 90 : 0))
                        .frame(width: IconSize.medium, height: IconSize.medium)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .help(isOpen ? L("收起", "Collapse") : L("展开", "Expand"))
                .accessibilityLabel(title)
                .accessibilityValue(isOpen ? L("已展开", "Expanded") : L("已收起", "Collapsed"))
            }
        }
    }
}

/// The two widths of a control in a row's trailing column (round 9 §4.0), so the column has one left edge per kind: 160
/// for short values (Off/On, languages, strengths), 280 for model IDs, hosts and providers.
enum ColumnWidth {
    static let short: CGFloat = 160
    static let wide: CGFloat = 280
    /// The narrowest a wide control gets, at the window's minimum.
    static let wideMinimum: CGFloat = 210
    /// The widest an address field gets beside a short title (WO-63; Windows' `ColumnWidth.Address`).
    static let address: CGFloat = 360
}

extension View {
    /// A wide control of a row's trailing column (`ColumnWidth.wide`): 280 from the default page width up, narrower by
    /// what the page loses below it, down to `ColumnWidth.wideMinimum`, so the row's title keeps its room. The container
    /// is the page's scroll view. A model's field with its list button, its provider's pop-up and a host's pop-up all take
    /// this width, so they line up on both edges.
    func wideColumn() -> some View {
        containerRelativeFrame(.horizontal) { page, _ in
            CGFloat(WindowLayout.fieldWidth(pageWidth: Double(page), minimum: Double(ColumnWidth.wideMinimum),
                                            maximum: Double(ColumnWidth.wide)))
        }
    }
}

/// A provider's or a model maker's mark (3.0, the owner's ask): the company's own logo (`ModelLogo`, drawn from LobeHub's
/// MIT icon set by `scripts/make_logos.py`) on a small neutral tile with a hairline edge, the same tile for every mark so
/// a list of them reads as one. A provider with no logo in the set (Deepgram) has a glyph for what it does (a waveform,
/// round 13a: "Dg" was the one monogram among real marks) on the same tile; Custom, any server of the user's own, a
/// glyph ("</>"), as On-device has. The letters stay for a provider that has neither. A model's mark goes by the model's name ("claude-…" is
/// Anthropic's whoever serves it), else its provider's. The same as Windows' `ProviderMark`.
enum ProviderMark {
    static func letters(_ id: ProviderID) -> String {
        switch id {
        case .openrouter: return "OR"
        case .openai: return "OA"
        case .groq: return "Gq"
        case .siliconflow: return "SF"
        case .deepseek: return "DS"
        case .gemini: return "Gm"
        case .anthropic: return "An"
        case .mistral: return "Mi"
        case .xai: return "xA"
        case .dashscope: return "Qw"
        case .zhipu: return "Zh"
        case .moonshot: return "Ki"
        case .volcengine: return "Db"
        case .deepgram: return "Dg"
        case .elevenlabs: return "EL"
        case .ollama: return "Ol"
        case .lmstudio: return "LM"
        case .custom: return "C"
        }
    }

    /// The provider's own mark at `size`, or its letters (Custom's glyph) where the set has none.
    @ViewBuilder static func view(_ id: ProviderID, size: CGFloat) -> some View {
        if let logo = ModelLogo.forProvider(id), let image = LogoImages.image(logo) {
            LogoTile(image: image, size: size)
        } else if id == .custom {
            GlyphMark(symbol: "chevron.left.forwardslash.chevron.right", size: size)
        } else if id == .deepgram {
            // Not in the set: a glyph for what it does (speech to text), not "Dg" among real marks (round 13a).
            GlyphMark(symbol: "waveform", size: size)
        } else {
            MarkTile(size: size) {
                Text(letters(id))
                    .font(.system(size: size * 0.42, weight: .semibold)) // token-exempt: icon (a mark's letters scale with its tile)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
            }
        }
    }

    /// A model's mark: its maker's by its name (`ModelLogo.forModel`), else its provider's.
    @ViewBuilder static func view(model: String, provider: ProviderID, size: CGFloat) -> some View {
        if let logo = ModelLogo.forModel(model), let image = LogoImages.image(logo) {
            LogoTile(image: image, size: size)
        } else {
            view(provider, size: size)
        }
    }
}

/// The marks in the app's Resources/Logos (vector PDFs), loaded once each; a one-colour mark is a template, drawn in the
/// text colour. Nil where the file isn't there (a build run from source without the bundle): the letters stand in. Only
/// views ask, on the main thread; the lock keeps the cache whole should anything else.
enum LogoImages {
    private static var cache: [String: NSImage] = [:]
    private static let lock = NSLock()

    static func image(_ logo: String) -> NSImage? {
        lock.lock()
        defer { lock.unlock() }
        if let image = cache[logo] { return image }
        guard let url = Bundle.main.url(forResource: logo, withExtension: "pdf", subdirectory: "Logos"),
              let image = NSImage(contentsOf: url) else { return nil }
        image.isTemplate = ModelLogo.monochrome.contains(logo)
        cache[logo] = image
        return image
    }
}

/// The neutral tile every mark stands on: the sheet's page colour with the panel's edge, its corners a quarter of its side.
struct MarkTile<Content: View>: View {
    let size: CGFloat
    @ViewBuilder var content: Content

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: (size / 4).rounded(), style: .continuous)
        content
            .frame(width: size, height: size)
            .background(shape.fill(Sheet.page))
            .overlay(shape.strokeBorder(Sheet.panelBorder, lineWidth: 1))
            .accessibilityHidden(true)
    }
}

/// A logo at 62 % of its tile, a one-colour one in the sheet's primary ink.
struct LogoTile: View {
    let image: NSImage
    let size: CGFloat

    var body: some View {
        MarkTile(size: size) {
            Image(nsImage: image)
                .resizable()
                .renderingMode(image.isTemplate ? .template : .original)
                .interpolation(.high)
                .aspectRatio(contentMode: .fit)
                .foregroundStyle(Sheet.primary)
                .frame(width: (size * 0.62).rounded(), height: (size * 0.62).rounded())
        }
    }
}

/// A mark that is a glyph, not letters (Custom, On-device): the symbol in secondary ink on the marks' neutral tile.
struct GlyphMark: View {
    let symbol: String
    var size: CGFloat = RowMetrics.iconSide

    var body: some View {
        MarkTile(size: size) {
            Image(systemName: symbol)
                .font(.icon(IconSize.medium))
                .foregroundStyle(Sheet.secondary)
        }
    }
}

/// A step's provider as the sheet's pop-up: in a fold's Backup provider row and in the model picker a step's Change opens.
/// It takes its own width at a row's end (round 11 §2).
struct ProviderPicker: View {
    let selection: ProviderID
    let options: [ProviderID]
    @ObservedObject var settings: AppSettings
    let onSelect: (ProviderID) -> Void

    var body: some View {
        // The providers set up on the Providers page first; the others, which need a key, after them.
        let setUp = options.filter { $0 == selection || settings.isSetUp($0) }
        let others = options.filter { !setUp.contains($0) }
        // The sheet's pop-up (round 11 §2).
        return SheetPopUp(title: L("服务商", "Provider"), selection: Binding(get: { selection }, set: onSelect),
                          value: selection.displayName) {
            ForEach(setUp) { id in item(id) }
            if !others.isEmpty {
                Divider()
                ForEach(others) { id in item(id) }
            }
        }
    }

    private func item(_ id: ProviderID) -> some View {
        Text(id == selection || settings.isConfigured(id) ? id.displayName : id.displayName + L("（未配置）", " (not set)"))
            .tag(id)
    }
}

/// The hosts OpenRouter serves each model from, looked up by the Models page as its models change.
@MainActor
final class OpenRouterHosts: ObservableObject {
    static let shared = OpenRouterHosts()
    @Published private(set) var hosts: [String: [APIClient.ModelHost]] = [:]

    func load(_ model: String, settings: AppSettings) async {
        guard let endpoint = settings.endpoint(for: .openrouter) else { return }
        hosts[model] = (try? await APIClient(endpoint: endpoint).listHosts(model: model)) ?? []
    }
}

/// Which company serves an OpenRouter clean-up model: whichever answers fastest, or one the user picks. Shown only when
/// the model has more than one host (or one was picked before).
struct HostRow: View {
    @ObservedObject var settings: AppSettings
    let model: String
    /// The row's icon at the top of the card (`HostRow.symbol`); none inside a fold.
    var icon: String? = nil
    /// Its hairline's inset: the default, or a fold's (`FoldIndent.divider`).
    var dividerInset: CGFloat? = nil
    @ObservedObject private var cache = OpenRouterHosts.shared

    static let symbol = "server.rack"
    private var hosts: [APIClient.ModelHost] { cache.hosts[model] ?? [] }

    var body: some View {
        // Nothing at all without a choice to show, so a settings form has no empty row for it. The page loads the hosts.
        Group {
            if hosts.count > 1 || chosen != nil {
                CardDivider(inset: dividerInset)
                CardRow(icon: icon, title: L("托管方", "Host"), help: subtitle) {
                    // The sheet's pop-up (round 11 §2): the host's name on it, each host's price and uptime in the menu.
                    SheetPopUp(title: L("托管方", "Host"), selection: Binding(
                        get: { chosen },
                        set: { settings.setOpenRouterHost($0, for: model) }
                    ), value: chosen.map { label($0) } ?? automatic) {
                        Text(automatic).tag(String?.none)
                        Divider()
                        if let chosen, !hosts.contains(where: { $0.tag == chosen }) {
                            Text(chosen).tag(String?.some(chosen))
                        }
                        ForEach(hosts) { host in
                            Text(detail(host)).tag(String?.some(host.tag))
                        }
                    }
                }
            }
        }
    }

    private var chosen: String? { settings.openRouterHost(for: model) }
    private var automatic: String { L("自动（最快）", "Automatic (fastest)") }

    private var subtitle: String {
        guard let chosen else {
            return L("OpenRouter 选当下延迟最低的托管方", "OpenRouter uses whichever host is answering fastest")
        }
        return L("先请求 \(label(chosen))；它出错或不可用时，OpenRouter 自动换最快的另一家",
                 "\(label(chosen)) is asked first; if it errors or is down, OpenRouter falls back to the fastest other host")
    }

    /// "DeepInfra · turbo" for the tag "deepinfra/turbo".
    private func label(_ tag: String) -> String {
        guard let host = hosts.first(where: { $0.tag == tag }) else { return tag }
        let variant = tag.split(separator: "/", maxSplits: 1).dropFirst().first.map { " · \($0)" } ?? ""
        return host.name + variant
    }

    /// "DeepInfra · turbo — $0.15 / 1M in · 98% up"
    private func detail(_ host: APIClient.ModelHost) -> String {
        var parts: [String] = []
        if let price = host.inputPrice { parts.append(L("输入 \(UsageFormat.rate(price * 1_000_000)) / 百万", "\(UsageFormat.rate(price * 1_000_000)) / 1M in")) }
        if let uptime = host.uptime, uptime < 99.5 { parts.append(L("可用率 \(Int(uptime))%", "\(Int(uptime))% up")) }
        return label(host.tag) + (parts.isEmpty ? "" : " — " + parts.joined(separator: " · "))
    }
}

/// Free-text model ID with a browse menu of the provider's models (grouped by vendor when long). The field and its button
/// are one control of the wide column (`wideColumn()`, round 9 §4.0), so they line up with the provider's pop-up above.
struct ModelField: View {
    @Binding var text: String
    let models: [APIClient.ModelInfo]

    var body: some View {
        HStack(spacing: Space.s) {
            TextField(L("模型 ID", "Model ID"), text: $text, prompt: Text(L("模型 ID", "Model ID")))
                .labelsHidden()
                .multilineTextAlignment(.leading)
                // The sheet's filled field (round 11 §2, `sheetField`).
                .sheetField()
                .frame(maxWidth: .infinity)
            ModelMenu(models: models, language: AppLanguage.resolved) { text = $0 }
                .equatable()
        }
        .wideColumn()
    }
}

/// The browse menu. OpenRouter lists hundreds of models, and the Models page redraws on every key typed into any of
/// its fields: compared by the models it lists, the menu is only built again when they change.
struct ModelMenu: View, Equatable {
    let models: [APIClient.ModelInfo]
    /// Its one string is in the UI language.
    let language: AppLanguage
    let pick: (String) -> Void

    static func == (a: ModelMenu, b: ModelMenu) -> Bool {
        a.language == b.language && a.models.count == b.models.count
            && zip(a.models, b.models).allSatisfy { $0.id == $1.id }
    }

    var body: some View {
        Menu {
            if models.isEmpty {
                Text(L("填写 API Key 后可浏览模型", "Add an API key to browse models"))
            } else if models.count > 40 {
                ForEach(groups, id: \.0) { vendor, items in
                    Menu(vendor) {
                        ForEach(items) { model in Button(model.id) { pick(model.id) } }
                    }
                }
            } else {
                ForEach(models) { model in Button(model.id) { pick(model.id) } }
            }
        } label: {
            Image(systemName: "list.bullet")
        }
        .menuStyle(.borderlessButton)
        .menuIndicator(.hidden)
        .fixedSize()
        .help(L("浏览可用模型", "Browse models"))
    }

    private var groups: [(String, [APIClient.ModelInfo])] {
        let grouped = Dictionary(grouping: models) { $0.id.split(separator: "/").first.map(String.init) ?? $0.id }
        return grouped.keys.sorted().map { ($0, grouped[$0]!) }
    }
}

extension DictationRecord.Status {
    var label: String {
        switch self {
        case .done: return L("完成", "Done")
        case .polishFailed: return L("未整理", "Not cleaned up")
        case .failed: return L("失败", "Failed")
        case .cancelled: return L("已取消", "Cancelled")
        case .recording, .processing: return L("进行中", "In progress")
        }
    }

    var color: Color {
        switch self {
        case .done: return .green
        case .polishFailed: return .orange
        case .failed: return .red
        case .cancelled: return .gray
        // The brand's state roles (DESIGN.md): amber while the voice is taken, crimson while it's being worked on,
        // as the menu-bar pill.
        case .recording: return Brand.voice
        case .processing: return Brand.caret
        }
    }
}

extension Double {
    var durationLabel: String {
        let seconds = Int(self.rounded())
        return seconds >= 60 ? String(format: "%d:%02d", seconds / 60, seconds % 60) : "\(seconds)s"
    }
}

/// A choice of a few options as segments on a sheet (round 11a judge, History must-fix 3), drawn as Windows draws its
/// `SegmentedChoice`: the options side by side on the control fill, the chosen one raised on the card's fill and edge
/// in the primary colour, the others in the secondary. Neutral, not the system's segmented control, which takes the
/// sheet's green as its fill (white on green, 2.5:1 in Dark). Each segment is a button; VoiceOver hears the group's
/// name, each segment's and which is selected.
///
///     SheetSegmented(L("用 AI 整理文字", "Clean up with AI"), selection: $settings.polishStrength,
///                    options: PolishStrength.allCases) { $0.displayName }
struct SheetSegmented<Value: Hashable>: View {
    let title: String
    @Binding var selection: Value
    let options: [Value]
    /// What a segment shows.
    let face: (Value) -> String
    /// What VoiceOver says for a segment, when its face is a symbol ("⇧↩"); its face otherwise.
    var spoken: ((Value) -> String)? = nil

    init(_ title: String, selection: Binding<Value>, options: [Value], spoken: ((Value) -> String)? = nil,
         face: @escaping (Value) -> String) {
        self.title = title
        _selection = selection
        self.options = options
        self.spoken = spoken
        self.face = face
    }

    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        HStack(spacing: 2) {
            ForEach(options, id: \.self) { option in
                let chosen = option == selection
                Button { selection = option } label: {
                    Text(face(option))
                        .textStyle(.body)
                        .foregroundStyle(chosen ? Sheet.primary : Sheet.secondary)
                        .lineLimit(1)
                        .padding(.horizontal, Space.m)
                        .frame(height: Sheet.controlHeight - 4)
                        .background {
                            if chosen {
                                let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius - 2, style: .continuous)
                                shape.fill(Surface.card).overlay(shape.strokeBorder(Theme.cardBorder, lineWidth: 1))
                            }
                        }
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel(spoken?(option) ?? face(option))
                .accessibilityAddTraits(chosen ? .isSelected : [])
            }
        }
        .padding(2)
        .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill))
        .opacity(isEnabled ? 1 : 0.5)
        .fixedSize()
        .accessibilityElement(children: .contain)
        .accessibilityLabel(title)
    }
}

/// What a clean-up strength does, for the Models page's Clean up with AI row and Vocabulary & Style's AI clean-up section
/// alike: a line, the "?" that explains every strength, and one fixed sentence (round 9 §4.9, "settings that teach") as
/// said (Off) or as it goes in, the words it drops struck through in the sheet's secondary colour as History shows a
/// change. The sentences are fixed pairs (`UiLines`), not a model's output. As Windows' `StrengthText`.
enum StrengthText {
    /// What the clean-up does at `strength`, in a line.
    static func line(_ strength: PolishStrength) -> String {
        switch strength {
        case .off: return L("按识别结果直接插入", "Text goes in as recognised")
        case .light: return L("只修标点、口头禅和明确的口误", "Only punctuation, fillers and clear slips")
        case .standard: return L("去掉口头禅和自我修正，自动分段、整理成列表", "Removes fillers and false starts, adds paragraphs and lists")
        case .polished: return L("把口语顺成书面文字，意思不变", "Smooths speech into written prose, same meaning")
        }
    }

    static var help: String {
        L("轻度：改标点和大小写，去掉口头禅、结巴和明确的自我修正，修正有把握的识别错误，其余照你说的。标准：还会处理没说「不对」的改口和说话时的赘词，补好因此断开的句子，分段、整理成列表。润色：还会把啰嗦的口语改得简洁通顺、修正语法，读起来像写的一样；意思、事实、数字和名字不变，也不添内容。在「应用」页可以给某个应用单独设置。",
          "Light: punctuation and capitalisation, fillers, stutters and explicit self-corrections, and recognition errors it's sure of; the rest as you said it. Standard: also corrections without a “no wait” and verbal padding, mends what that leaves broken, and adds paragraphs and lists. Polished: also tightens wordy speech and fixes grammar so it reads as written, keeping your meaning and every fact, number and name, and adding nothing. Apps can have their own on the Apps page.")
    }

    /// The sample sentence as it goes in at `strength`.
    static func result(_ strength: PolishStrength) -> String {
        switch strength {
        case .off: return UiLines.strengthSampleRaw
        case .light: return UiLines.strengthSampleLight
        case .standard: return UiLines.strengthSampleStandard
        case .polished: return UiLines.strengthSamplePolished
        }
    }

    /// The result with the words it drops struck through in the secondary colour; Off, the sentence as said.
    static func attributed(_ strength: PolishStrength) -> AttributedString {
        let raw = UiLines.strengthSampleRaw
        guard strength != .off, let segments = CleanupDiff.diff(raw: raw, cleaned: result(strength), ignoringCase: true) else {
            return AttributedString(result(strength))
        }
        var text = AttributedString()
        for index in segments.indices {
            let segment = segments[index]
            var run = AttributedString(segment.text)
            if segment.kind == .removed {
                // The words struck, the spaces round them plain, as History draws them.
                let parts = CleanupDiff.strikeParts(segment.text)
                var body = AttributedString(parts.body)
                body[AttributeScopes.SwiftUIAttributes.ForegroundColorAttribute.self] = Sheet.secondary
                body[AttributeScopes.SwiftUIAttributes.StrikethroughStyleAttribute.self] = Text.LineStyle.single
                run = AttributedString(parts.lead) + body + AttributedString(parts.trail)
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
