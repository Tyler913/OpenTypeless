import AppKit
import SwiftUI
import TypelessCore

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes a TextStyle, symbols an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

// Home's sections under the stage (4.0, WO-218): Recent beside the four figures with the list of modes under them.
// Their widths are `HomeLayout`'s, shared with Windows. 4.6.1: no panels; a header over each and 24 between them.

// MARK: - The two columns

/// Recent beside Activity, each as tall as its own content, or Activity under Recent where the page is narrow
/// (`HomeLayout.columns`). One view alone has the whole width.
struct HomeColumns: Layout {
    private func columns(_ width: CGFloat, _ subviews: Subviews) -> HomeLayout.Columns {
        guard subviews.count == 2 else {
            return HomeLayout.Columns(recent: Double(width), activity: Double(width), sideBySide: false)
        }
        return HomeLayout.columns(width: Double(width))
    }

    private func height(_ view: LayoutSubview, _ width: CGFloat) -> CGFloat {
        view.sizeThatFits(ProposedViewSize(width: width, height: nil)).height
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width.flatMap { $0.isFinite ? $0 : nil } ?? PageFrame.maxWidth
        let split = columns(width, subviews)
        if split.sideBySide {
            let tallest = max(height(subviews[0], CGFloat(split.recent)), height(subviews[1], CGFloat(split.activity)))
            return CGSize(width: width, height: tallest)
        }
        let heights = subviews.map { self.height($0, width) }
        let gaps = CGFloat(HomeLayout.gap) * CGFloat(max(0, heights.count - 1))
        return CGSize(width: width, height: heights.reduce(0, +) + gaps)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let split = columns(bounds.width, subviews)
        if split.sideBySide {
            let recent = CGFloat(split.recent), activity = CGFloat(split.activity)
            // Each at its own height, from the top (4.5 stretched Activity to Recent's and left it 60 % empty).
            subviews[0].place(at: CGPoint(x: bounds.minX, y: bounds.minY), anchor: .topLeading,
                              proposal: ProposedViewSize(width: recent, height: height(subviews[0], recent)))
            subviews[1].place(at: CGPoint(x: bounds.maxX - activity, y: bounds.minY), anchor: .topLeading,
                              proposal: ProposedViewSize(width: activity, height: height(subviews[1], activity)))
            return
        }
        var y = bounds.minY
        for subview in subviews {
            let tall = height(subview, bounds.width)
            subview.place(at: CGPoint(x: bounds.minX, y: y), anchor: .topLeading,
                          proposal: ProposedViewSize(width: bounds.width, height: tall))
            y += tall + CGFloat(HomeLayout.gap)
        }
    }
}

/// The measures the sections share, so their rows' lines and titles sit alike.
enum HomeCardMetrics {
    static let header: CGFloat = 32
    /// A row's text in from its hover's edge; the list is pulled out by as much, so the text stands on the page's edge.
    static let rowInset: CGFloat = Space.s
    /// A row of the figures, and of the modes: one line and the room round it.
    static let figureRow: CGFloat = 36
}

/// One of Home's sections (4.6.1: no panel): its title on the page's edge, what stands at the end of that line, then the
/// rows, a hairline over each. The rows' hover reaches `rowInset` past the text on both sides.
struct HomeSection<Trailing: View, Content: View>: View {
    let title: String
    @ViewBuilder var trailing: Trailing
    @ViewBuilder var content: Content

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            // Beside the title, or under it where the two don't fit on one line.
            ViewThatFits(in: .horizontal) {
                HStack(spacing: Space.s) {
                    heading(title)
                    Spacer(minLength: 0)
                    trailing.fixedSize()
                }
                .frame(height: HomeCardMetrics.header)
                VStack(alignment: .leading, spacing: 0) {
                    heading(title)
                    trailing
                }
                .padding(.bottom, Space.s)
            }
            VStack(alignment: .leading, spacing: 0) { content }
                .padding(.horizontal, -HomeCardMetrics.rowInset)
        }
        .frame(maxWidth: .infinity, alignment: .topLeading)
    }

    private func heading(_ title: String) -> some View {
        Text(title)
            .font(TextStyle.rowTitle.font().weight(.semibold)) // a weight variant of rowTitle, never another size
            .foregroundStyle(Sheet.primary)
            .lineLimit(1)
            .fixedSize()
            .accessibilityAddTraits(.isHeader)
    }
}

// MARK: - Recent

/// The last few dictations, up to two lines of each, the newest at the caret: when it was said, and the mode that wrote it
/// or how long it took. A click copies one; History has the rest.
struct RecentCard: View {
    let records: [DictationRecord]
    let openHistory: () -> Void
    @State private var copiedID: String?

    var body: some View {
        HomeSection(title: L("最近", "Recent")) {
            if !records.isEmpty {
                Button(action: openHistory) { Text(SettingsPage.history.title) }
                    .buttonStyle(SheetLinkButtonStyle())
            }
        } content: {
            if records.isEmpty {
                // 4.8: before the first dictation, one quiet line, so the page doesn't stop under the modes.
                SheetHairline().padding(.horizontal, HomeCardMetrics.rowInset)
                Text(L("还没有听写记录", "No dictations yet"))
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .padding(.horizontal, HomeCardMetrics.rowInset)
                    .padding(.vertical, Space.s)
            }
            ForEach(Array(records.enumerated()), id: \.element.id) { index, record in
                SheetHairline().padding(.horizontal, HomeCardMetrics.rowInset)
                Button { self.copy(record) } label: {
                    // 4.8: each row as tall as its text (a one-line row was as tall as a two-line one).
                    RecentRow(record: record, isNewest: index == 0, copied: self.copiedID == record.id)
                }
                .buttonStyle(HoverButtonStyle(cornerRadius: Radius.control))
                .help(L("点击复制", "Click to copy"))
            }
        }
    }

    private func copy(_ record: DictationRecord) {
        TextInserter.copyToClipboard(record.outputText)
        copiedID = record.id
        // One feedback timing everywhere (WO-20): the check holds as long as History's "Copied".
        DispatchQueue.main.asyncAfter(deadline: .now() + Motion.feedback) {
            if self.copiedID == record.id { self.copiedID = nil }
        }
    }
}

/// One of Recent's rows: its text, and at the end one line, the time and the mode's name or the length ("7:38 PM, 12s"),
/// which Copy replaces under the pointer and "Copied" after a click.
private struct RecentRow: View {
    let record: DictationRecord
    let isNewest: Bool
    let copied: Bool
    @State private var hovering = false

    /// The end's least and most width: "7:38 PM, 12s", and "Yesterday 11:50 PM, 1:35" whole.
    private static let endMin: CGFloat = 72
    private static let endMax: CGFloat = 200

    var body: some View {
        let text = record.outputText.asListLine
        // The time on the first line's baseline (4.8: was centred on the row).
        HStack(alignment: .firstTextBaseline, spacing: Space.m) {
            Text(text)
                .textStyle(.rowTitle)
                .lineSpacing(Space.xs)
                .foregroundStyle(Sheet.primary)
                .multilineTextAlignment(.leading)
                .lineLimit(2)
                .truncationMode(.tail)
                // A dictation's start: meant to be cut (WO-72).
                .fitProbe(text, .rowTitle, expected: true)
                .frame(maxWidth: .infinity, alignment: .leading)
            ZStack(alignment: .trailing) {
                end.opacity(copied || hovering ? 0 : 1)
                Label(copied ? L("已复制", "Copied") : L("复制", "Copy"), systemImage: copied ? "checkmark" : "doc.on.doc")
                    .labelStyle(.titleAndIcon)
                    .textStyle(.detail)
                    .foregroundStyle(copied ? Sheet.primary : Sheet.secondary)
                    .lineLimit(1)
                    .fixedSize()
                    .opacity(copied || hovering ? 1 : 0)
                    .accessibilityHidden(true)
            }
            .animation(Motion.reduced ? nil : Motion.quick, value: copied || hovering)
        }
        .padding(.horizontal, HomeCardMetrics.rowInset)
        .padding(.vertical, Space.s)
        .frame(maxWidth: .infinity, alignment: .leading)
        .onHover { self.hovering = $0 }
    }

    /// "7:38 PM, 12s" on one line (4.6.1: was the time over the length).
    private var end: some View {
        let line = record.date.shortStamp + ListLine.itemSeparator + (made ?? record.duration.durationLabel)
        return Text(line)
            .textStyle(.detail, numeric: true)
            .lineLimit(1)
            .truncationMode(.tail)
            // A mode's own name may be cut; the time and a length never are.
            .fitProbe(line, .detail, numeric: true, expected: made != nil)
            .foregroundStyle(Sheet.secondary)
            .frame(minWidth: Self.endMin, maxWidth: Self.endMax, alignment: .trailing)
            .fixedSize(horizontal: true, vertical: false)
    }

    /// The mode that made it, where one ran: one of the speaker's own by its name, or Ask, Edit selection or Translate.
    private var made: String? {
        if record.isCustom { return record.customModeName }
        if record.isAsk { return HomeMode.ask.title }
        if record.isCommand { return HomeMode.editSelection.title }
        return record.translation == nil ? nil : HomeMode.translate.title
    }
}

// MARK: - Activity and the figures

/// The four figures as plain rows, the name on the left and the value on the right in secondary text, as a System
/// Settings list says them (4.6: no big numbers; was a 2 × 2 grid): words, speed, dictations, and the spend of the time the
/// pop-up button chooses. Each row's own line is its tooltip.
struct ActivityCard: View {
    @ObservedObject var settings: AppSettings
    let ledger: UsageLedger
    let today: CalendarDay
    let wpm: Int
    let spendHelp: String
    @State private var period = SpendPeriod.month

    var body: some View {
        let all = ledger.totals()
        let todayTotals = ledger.today(today)
        let month = ledger.month(today)
        // 4.6.1: a header as every section has, so its rows start level with Recent's.
        HomeSection(title: L("使用记录", "Activity")) {
            EmptyView()
        } content: {
            VStack(alignment: .leading, spacing: 0) {
                SheetHairline().padding(.horizontal, HomeCardMetrics.rowInset)
                FigureRow(title: L("总字数", "Words dictated"), value: UsageFormat.count(all.words),
                          line: L("本月 \(UsageFormat.count(month.words))", "\(UsageFormat.count(month.words)) this month"))
                SheetHairline().padding(.horizontal, HomeCardMetrics.rowInset)
                speedRow(all)
                SheetHairline().padding(.horizontal, HomeCardMetrics.rowInset)
                FigureRow(title: L("听写次数", "Dictations"), value: UsageFormat.count(all.dictations),
                          line: L("今天 \(UsageFormat.count(todayTotals.dictations))",
                                  "\(UsageFormat.count(todayTotals.dictations)) today"))
                SheetHairline().padding(.horizontal, HomeCardMetrics.rowInset)
                spendRow
            }
            .frame(maxWidth: .infinity, alignment: .topLeading)
        }
    }

    private func speedRow(_ all: UsageTotals) -> some View {
        let value = all.speakingWordsPerMinute.map { L("\(Int($0.rounded())) 字/分钟", "\(Int($0.rounded())) wpm") } ?? "—"
        // This month's speed beside the overall one (4.1: "1.5× your typing speed" read like a sales line).
        let month = ledger.month(today).speakingWordsPerMinute
        let line = all.speakingWordsPerMinute == nil
            ? L("听写几次后显示", "Shows after a few dictations")
            : month.map { L("本月 \(Int($0.rounded()))", "\(Int($0.rounded())) this month") }
        return FigureRow(title: L("说话速度", "Speaking speed"), value: value, line: line)
    }

    /// What it cost in the time chosen, and how that splits; with a monthly limit, how much of it this month has used. How
    /// a spend is counted is in its tooltip (4.6: no "?").
    private var spendRow: some View {
        let totals = period.totals(in: ledger, today: today)
        let limit = period == .month ? settings.activeSpendLimit : nil
        let split = limit == nil && totals.cost > 0 ? SpendText.split(totals) : nil
        let line = [split, spendHelp].compactMap { $0 }.joined(separator: "\n\n")
        return FigureRow(title: L("花费", "Spend"), value: UsageFormat.spend(totals.cost), line: line) {
            SpendPeriodMenu(period: $period)
        } under: {
            if let limit { LimitBar(spent: totals.cost, limit: limit) }
        }
    }
}

/// Which time a spend counts: today, this month or all of it, as a plain pop-up button (4.6: was a link with a chevron).
struct SpendPeriodMenu: View {
    @Binding var period: SpendPeriod

    var body: some View {
        Picker(L("花费", "Spend"), selection: $period) {
            ForEach(SpendPeriod.allCases, id: \.self) { Text($0.title).tag($0) }
        }
        .pickerStyle(.menu)
        .labelsHidden()
        .controlSize(.small)
        .fixedSize()
        .accessibilityLabel(L("花费", "Spend"))
    }
}

enum SpendText {
    /// "Speech $2.12, Clean-up $2.55": what the two steps cost of `totals`.
    static func split(_ totals: UsageTotals) -> String {
        L("转写 \(UsageFormat.spend(totals.transcriptionCost))，整理 \(UsageFormat.spend(totals.cleanupCost))",
          "Speech \(UsageFormat.spend(totals.transcriptionCost)), Clean-up \(UsageFormat.spend(totals.cleanupCost))")
    }
}

/// One of the four figures as a row: what it counts on the left, `accessory` after it, the value on the right in
/// secondary text, `under` below the row. The row's `line` (this month, today) is its tooltip.
struct FigureRow<Accessory: View, Under: View>: View {
    let title: String
    let value: String
    var line: String? = nil
    @ViewBuilder var accessory: Accessory
    @ViewBuilder var under: Under

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            HStack(spacing: Space.s) {
                Text(title)
                    .textStyle(.rowTitle)
                    .foregroundStyle(Sheet.primary)
                    .lineLimit(1)
                    .fitProbe(title, .rowTitle)
                accessory
                Spacer(minLength: Space.s)
                Text(value)
                    .textStyle(.rowTitle, numeric: true)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
                    .fixedSize()
            }
            .frame(minHeight: HomeCardMetrics.figureRow - 2 * Space.s)
            under
        }
        .padding(.horizontal, HomeCardMetrics.rowInset)
        .padding(.vertical, Space.s)
        .frame(maxWidth: .infinity, alignment: .topLeading)
        .contentShape(Rectangle())
        .help(line ?? "")
        .accessibilityElement(children: Accessory.self == EmptyView.self ? .combine : .contain)
    }
}

extension FigureRow where Accessory == EmptyView, Under == EmptyView {
    init(title: String, value: String, line: String? = nil) {
        self.init(title: title, value: value, line: line, accessory: { EmptyView() }, under: { EmptyView() })
    }
}

// MARK: - The modes

/// The modes (4.0): each with its key, the speaker's own that are on after the four of the app. One plain row a mode, its
/// name on the left in the regular weight and its key or "Off" on the right, as the menu-bar panel lists them (4.6: was a
/// strip of cells). Under the figures once there are dictations (4.6.1), at the page's foot before. A click opens the
/// mode in Modes.
struct ModeStrip: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    @Environment(\.settingsLanding) private var landing

    /// One mode: `pane` is what follows `modes/` in its link.
    struct Item: Identifiable {
        let pane: String
        let title: String
        let caption: String
        /// The speaker's own: its name may be cut, the app's may not.
        var isOwn = false
        var id: String { pane }
    }

    var body: some View {
        let items = self.items
        HomeSection(title: HomeMode.sectionTitle) {
            EmptyView()
        } content: {
            ForEach(items) { item in
                SheetHairline().padding(.horizontal, HomeCardMetrics.rowInset)
                ModeStripRow(item: item) { self.open(item) }
            }
        }
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.sectionScrollID))
        .accessibilityElement(children: .contain)
        .accessibilityLabel(HomeMode.sectionTitle)
    }

    /// A landing on Home's modes, with none of them named.
    private var landsHere: Bool {
        landing?.anchor.page == .home && landing?.anchor.section == HomeMode.sectionTitle && landing?.anchor.row == nil
    }

    private func open(_ item: Item) {
        if let anchor = SettingsAnchor.pane("modes/" + item.pane, settings: settings) {
            navigation.land(on: anchor)
        } else {
            navigation.page = .modes
        }
    }

    private var items: [Item] {
        let off = L("关", "Off")
        let key = settings.hotkey.displayName
        let edit = settings.commandModeEnabled ? key + " + " + settings.commandChord.keyCap : off
        let translate = settings.translationEnabled ? key + " + " + settings.translationChord.keyCap : off
        let builtIn = [
            Item(pane: "dictate", title: HomeMode.dictate.title, caption: key),
            Item(pane: "ask", title: HomeMode.ask.title, caption: settings.shortcut(for: .ask)?.displayName ?? HomeMode.setAKey),
            Item(pane: "edit", title: HomeMode.editSelection.title, caption: edit),
            Item(pane: "translate", title: HomeMode.translate.title, caption: translate),
        ]
        return builtIn + settings.customModes.filter(\.isOn).map { mode in
            Item(pane: mode.id, title: mode.name, caption: self.key(of: mode)?.displayName ?? HomeMode.setAKey, isOwn: true)
        }
    }

    private func key(of mode: CustomMode) -> Hotkey? {
        guard let slot = settings.slot(of: mode.id), let action = ShortcutAction.customMode(slot) else { return nil }
        return settings.shortcut(for: action)
    }
}

/// One mode's row: its name, and its key at the end in secondary text.
private struct ModeStripRow: View {
    let item: ModeStrip.Item
    let open: () -> Void
    @Environment(\.settingsLanding) private var landing

    private var landsHere: Bool {
        landing?.anchor.page == .home && landing?.anchor.section == HomeMode.sectionTitle && landing?.anchor.row == item.title
    }

    var body: some View {
        Button(action: open) {
            HStack(spacing: Space.m) {
                // Regular in every language and whether it's on or off: the value at the end says which (4.6.1).
                Text(item.title)
                    .textStyle(.rowTitle)
                    .fontWeight(.regular)
                    .foregroundStyle(Sheet.primary)
                    .lineLimit(1)
                    .truncationMode(.tail)
                    .fitProbe(item.title, .rowTitle, expected: item.isOwn)
                Spacer(minLength: Space.m)
                Text(item.caption)
                    .textStyle(.rowTitle, numeric: true)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
                    .fixedSize()
                    .fitProbe(item.caption, .rowTitle, numeric: true)
            }
            .padding(.horizontal, HomeCardMetrics.rowInset)
            .padding(.vertical, Space.s)
            .frame(maxWidth: .infinity, minHeight: HomeCardMetrics.figureRow, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(HoverButtonStyle(cornerRadius: Radius.control))
        .help(item.title)
        .accessibilityLabel(item.title)
        .accessibilityValue(item.caption)
        .accessibilityHint(SettingsPage.modes.title)
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))
    }
}
