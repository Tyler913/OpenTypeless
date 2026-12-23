// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import SwiftUI
import TypelessCore

// MARK: - Missing keys

/// The providers the steps use, and which of them have no key yet (WO-181). As Windows' `MissingKeys`.
enum MissingKeys {
    /// The providers a step uses, or either's backup while it's on, each once, speech to text's first.
    static func used(_ settings: AppSettings) -> [ProviderID] {
        let steps = [settings.sttProvider, settings.sttBackupProvider, settings.polishProvider, settings.polishBackupProvider]
        var ids: [ProviderID] = []
        for id in steps where settings.isInUse(id) && !ids.contains(id) { ids.append(id) }
        return ids
    }

    static func current(_ settings: AppSettings) -> [ProviderID] {
        used(settings).filter { !settings.isConfigured($0) }
    }
}

/// Above the steps while a provider they use has no key: where the key is pasted (WO-181). A line for each, "OpenRouter
/// needs a key to work" with the field, Paste and "Get a key ↗", on one row where the page has room and on two where it
/// hasn't. A key pasted (or typed, then Return) is saved and checked as the provider's Test does: "OpenRouter works" for
/// a moment and the line goes, or what went wrong, the field staying to paste another. A Fix (Home, the panel, the
/// launch) lands here, the field taking the focus; the provider's own row stays closed. The key is never drawn or
/// logged. As Windows' `MissingKeysBanner`.
struct MissingKeysBanner: View {
    @ObservedObject var settings: AppSettings
    @Environment(\.settingsLanding) private var landing
    /// What's typed and not saved yet.
    @State private var drafts: [ProviderID: String] = [:]
    @State private var checks: [ProviderID: Check] = [:]
    /// The key each provider's last check was about.
    @State private var checkedKeys: [ProviderID: String] = [:]
    /// Which check of a provider's is the newest: an older one's answer is dropped.
    @State private var serials: [ProviderID: Int] = [:]
    @FocusState private var focused: ProviderID?

    private enum Check: Equatable {
        case checking, works
        case failed(String)
    }

    /// This many characters at once are a paste, not typing.
    private static let pasteLength = 8
    private static let fieldWidth: CGFloat = 160
    private static var keyTitle: String { L("API Key", "API Key") }
    /// How long "OpenRouter works" stays.
    private static let worksTime: Duration = .seconds(1.6)

    /// Those without a key, and those whose key is being checked, just worked or didn't.
    private var ids: [ProviderID] {
        MissingKeys.used(settings).filter { !settings.isConfigured($0) || state($0) != nil }
    }

    /// How a provider's check stands, nil while its key is only missing: what was wrong with a key changed in the
    /// provider's own row since says nothing any more.
    private func state(_ id: ProviderID) -> Check? {
        if case .failed? = checks[id], settings.savedAPIKey(for: id) != checkedKeys[id] { return nil }
        return checks[id]
    }

    var body: some View {
        let ids = self.ids
        if !ids.isEmpty {
            let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
            let color = ids.allSatisfy { checks[$0] == .works } ? Sheet.accent : Brand.warning
            ViewThatFits(in: .horizontal) {
                rows(ids)
                stacked(ids)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.horizontal, Space.m)
            .padding(.vertical, Space.s)
            // The panel's fill, so the field reads as one.
            .background(shape.fill(Sheet.panel))
            .overlay(shape.strokeBorder(color.opacity(0.45), lineWidth: 1).allowsHitTesting(false))
            .onAppear { focusForLanding() }
            .onChange(of: landing?.serial) { focusForLanding() }
            .onChange(of: focused) { old, _ in
                // Typed and left without Return: saved and checked too.
                if let old { check(old, again: false) }
            }
        }
    }

    /// Each provider on one row, the fields in one column.
    private func rows(_ ids: [ProviderID]) -> some View {
        Grid(alignment: .leading, horizontalSpacing: Sheet.controlGap, verticalSpacing: Space.s) {
            ForEach(ids) { id in
                GridRow {
                    message(id).fixedSize()
                    field(id).frame(minWidth: Self.fieldWidth, idealWidth: Self.fieldWidth, maxWidth: .infinity)
                    HStack(spacing: Sheet.controlGap) {
                        paste(id)
                        keysLink(id)
                    }
                    .fixedSize()
                }
            }
        }
    }

    /// Where a row is too narrow: the message with the link, then the field with Paste.
    private func stacked(_ ids: [ProviderID]) -> some View {
        VStack(alignment: .leading, spacing: Space.m) {
            ForEach(ids) { id in
                VStack(alignment: .leading, spacing: Space.s) {
                    HStack(spacing: Sheet.controlGap) {
                        message(id)
                        Spacer(minLength: Space.s)
                        keysLink(id)
                    }
                    HStack(spacing: Sheet.controlGap) {
                        field(id)
                        paste(id)
                    }
                }
            }
        }
    }

    // MARK: A line's parts

    private func message(_ id: ProviderID) -> some View {
        let (symbol, color) = Self.mark(state(id))
        return HStack(spacing: Sheet.controlGap) {
            Image(systemName: symbol)
                .symbolRenderingMode(state(id) == nil ? SymbolRenderingMode.multicolor : SymbolRenderingMode.monochrome)
                .foregroundStyle(color)
                .font(.icon(IconSize.regular, weight: .semibold))
                .accessibilityHidden(true)
            Text(Self.text(id, state(id)))
                .textStyle(.body)
                .foregroundStyle(Sheet.primary)
                .fixedSize(horizontal: false, vertical: true)
        }
        .accessibilityElement(children: .combine)
        .modifier(LandingTarget(landing: landsOn(id) ? landing : nil, scrollID: SettingsLanding.sectionScrollID))
        // The identity a Fix scrolls to (`SetupIssue`): the provider's row has it once there's a key.
        .background { Color.clear.id(id.id) }
    }

    private func field(_ id: ProviderID) -> some View {
        SecureField(Self.keyTitle, text: draft(id), prompt: Text(id.keyPlaceholder).foregroundStyle(Sheet.secondary))
            .labelsHidden()
            .multilineTextAlignment(.leading)
            .sheetField()
            .focused($focused, equals: id)
            .onSubmit { check(id, again: true) }
            .disabled(checks[id] == .checking)
            .accessibilityLabel("\(id.displayName), \(Self.keyTitle)")
            .modifier(GoneOnceItWorks(works: checks[id] == .works))
    }

    private func paste(_ id: ProviderID) -> some View {
        Button(L("粘贴", "Paste")) {
            guard let text = NSPasteboard.general.string(forType: .string) else { return }
            drafts[id] = text.trimmingCharacters(in: .whitespacesAndNewlines)
            check(id, again: true)
        }
        .disabled(checks[id] == .checking)
        .modifier(GoneOnceItWorks(works: checks[id] == .works))
    }

    @ViewBuilder private func keysLink(_ id: ProviderID) -> some View {
        if let url = id.keysURL {
            Link(destination: url) {
                HStack(spacing: Space.xs) {
                    Text(L("获取 Key", "Get a key"))
                    Image(systemName: "arrow.up.right")
                        .font(.icon(IconSize.small, weight: .medium))
                        .accessibilityHidden(true)
                }
            }
            .buttonStyle(SheetLinkButtonStyle())
            .fixedSize()
            .help(url.absoluteString)
            .modifier(GoneOnceItWorks(works: checks[id] == .works))
        }
    }

    private static func mark(_ check: Check?) -> (symbol: String, color: Color) {
        switch check {
        case nil: return ("exclamationmark.triangle.fill", Brand.warning)
        case .checking?: return ("arrow.triangle.2.circlepath", Sheet.secondary)
        case .works?: return ("checkmark.circle.fill", Sheet.accent)
        case .failed?: return ("xmark.octagon.fill", .red)
        }
    }

    private static func text(_ id: ProviderID, _ check: Check?) -> String {
        let name = id.displayName
        switch check {
        case nil: return L("\(name) 需要 Key 才能用", "\(name) needs a key to work")
        case .checking?: return L("正在检查 \(name) 的 Key…", "Checking the \(name) key…")
        case .works?: return L("\(name) 可以用了", "\(name) works")
        case let .failed(reason)?: return "\(name): \(reason)"
        }
    }

    // MARK: Saving and checking

    private func draft(_ id: ProviderID) -> Binding<String> {
        Binding(get: { drafts[id] ?? "" }, set: { new in
            let old = drafts[id] ?? ""
            drafts[id] = new
            // ⌘V into the field is a paste as the button is.
            if new.count - old.count >= Self.pasteLength { check(id, again: true) }
        })
    }

    /// Saves what's in the provider's field and checks it, as the provider's Test does. `again`: also a key already
    /// checked (Return on one that failed, say for the network).
    private func check(_ id: ProviderID, again: Bool) {
        let key = (drafts[id] ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        guard !key.isEmpty, !UISnapshots.active, checks[id] != .checking else { return }
        if !again, checks[id] != nil, key == settings.savedAPIKey(for: id) { return }
        let serial = (serials[id] ?? 0) + 1
        serials[id] = serial
        // Before the key is saved: the line stays for the check's answer.
        checks[id] = .checking
        checkedKeys[id] = key
        settings.setAPIKey(key, for: id)
        guard let endpoint = settings.endpoint(for: id) else {
            checks[id] = nil
            return
        }
        Task {
            var answer = Check.works
            do {
                _ = try await APIClient(endpoint: endpoint).checkConnection()
            } catch {
                answer = .failed(APIError.from(error).localizedDescription)
            }
            guard serials[id] == serial else { return }
            // Changed or cleared in the provider's row meanwhile: this answer isn't about the key there is.
            guard settings.savedAPIKey(for: id) == key else {
                checks[id] = nil
                return
            }
            checks[id] = answer
            SettingsSearch.announce(Self.text(id, answer))
            guard answer == .works else { return }
            drafts[id] = nil
            try? await Task.sleep(for: Self.worksTime)
            guard serials[id] == serial else { return }
            withAnimation(Motion.reduced ? nil : Motion.standard) { checks[id] = nil }
        }
    }

    // MARK: Landing

    private func landsOn(_ id: ProviderID) -> Bool {
        landing?.anchor.page == .ai && landing?.anchor.section == id.displayName
    }

    /// A Fix for a provider without a key: its field takes the focus once the page is up.
    private func focusForLanding() {
        guard !UISnapshots.active, let id = ids.first(where: landsOn) else { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + SettingsLanding.scrollDelay) { focused = id }
    }
}

/// A line's controls while it says the key works: unseen, their room kept so the banner doesn't jump.
private struct GoneOnceItWorks: ViewModifier {
    let works: Bool

    func body(content: Content) -> some View {
        content.opacity(works ? 0 : 1).disabled(works).accessibilityHidden(works)
    }
}
