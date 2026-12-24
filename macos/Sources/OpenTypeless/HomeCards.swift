import AppKit
import SwiftUI
import TypelessCore

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes a TextStyle, symbols an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

// Home's cards under the stage (4.0, WO-218): Recent beside Activity with its four figures, and the strip of modes.
// Their widths are `HomeLayout`'s, shared with Windows.

// MARK: - The two columns

/// Recent beside Activity, both as tall as the taller, or Activity under Recent where the page is narrow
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
            subviews[0].place(at: CGPoint(x: bounds.minX, y: bounds.minY), anchor: .topLeading,
                              proposal: ProposedViewSize(width: recent, height: bounds.height))
            subviews[1].place(at: CGPoint(x: bounds.maxX - activity, y: bounds.minY), anchor: .topLeading,
                              proposal: ProposedViewSize(width: activity, height: bounds.height))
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

/// The measures the two cards share, so their rows' lines and titles sit alike.
private enum HomeCardMetrics {
    static let header: CGFloat = 40
    static let top: CGFloat = 4
    static let bottom: CGFloat = 8
    /// A row of Recent: two lines of text and the room round them.
    static let recentRow: CGFloat = 60
    /// A figure's row under the activity.
    static let figureRow: CGFloat = 54
}

/// One of the two cards: its title, what stands at the end of that line, and the content, set in from the card's sides by
/// each row itself (Recent's take the pointer from edge to edge).
private struct HomeSection<Trailing: View, Content: View>: View {
    let title: String
    @ViewBuilder var trailing: Trailing
    @ViewBuilder var content: Content

    var body: some View {
        Card {
            VStack(alignment: .leading, spacing: 0) {
                // Beside the title, or under it where the two don't fit on one line.
                ViewThatFits(in: .horizontal) {
                    HStack(spacing: Space.s) {
                        heading
                        Spacer(minLength: 0)
                        trailing.fixedSize()
                    }
                    .frame(height: HomeCardMetrics.header)
                    VStack(alignment: .leading, spacing: 0) {
                        heading
                        trailing
                    }
                    .padding(.vertical, Space.s)
                }
                .padding(.horizontal, Sheet.panelInset)
                content
            }
            .padding(.top, HomeCardMetrics.top)
            .padding(.bottom, HomeCardMetrics.bottom)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        }
    }

    private var heading: some View {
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
            Button(action: openHistory) { Text(SettingsPage.history.title) }
                .buttonStyle(SheetLinkButtonStyle(glyph: "chevron.right"))
        } content: {
            ForEach(Array(records.enumerated()), id: \.element.id) { index, record in
                SheetHairline().padding(.horizontal, Sheet.panelInset)
                Button { self.copy(record) } label: {
                    // As many as the card holds share its height; fewer keep to their own.
                    RecentRow(record: record, isNewest: index == 0, copied: self.copiedID == record.id,
                              fills: records.count == HomeLayout.recentRows)
                }
                .buttonStyle(HoverButtonStyle(cornerRadius: 0))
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

/// One of Recent's rows: its text, and at the end the time over the mode's name or the length, which Copy replaces under
/// the pointer and "Copied" after a click.
private struct RecentRow: View {
    let record: DictationRecord
    let isNewest: Bool
    let copied: Bool
    let fills: Bool
    @State private var hovering = false

    /// The end's least and most width: a time over a length, and "Yesterday 11:50 PM" whole.
    private static let endMin: CGFloat = 72
    private static let endMax: CGFloat = 120

    var body: some View {
        let text = record.outputText.asListLine
        HStack(spacing: Space.m) {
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
        .padding(.horizontal, Sheet.panelInset)
        .padding(.vertical, Space.s)
        .frame(maxWidth: .infinity, minHeight: HomeCardMetrics.recentRow, maxHeight: fills ? CGFloat.infinity : nil, alignment: .leading)
        .overlay(alignment: .leading) {
            if isNewest {
                // The newest stands at the caret, as the text it was.
                Capsule()
                    .fill(Brand.caret)
                    .frame(width: 2, height: 16)
                    .padding(.leading, Space.s)
                    .accessibilityHidden(true)
            }
        }
        .onHover { self.hovering = $0 }
    }

    private var end: some View {
        VStack(alignment: .trailing, spacing: 0) {
            Text(record.date.shortStamp)
                .textStyle(.detail, numeric: true)
                .fitProbe(record.date.shortStamp, .detail)
            Text(made ?? record.duration.durationLabel)
                .textStyle(.detail, numeric: true)
                .truncationMode(.tail)
        }
        .lineLimit(1)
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

/// The last weeks' activity and under it the four figures, a row each: words, speed, dictations, and the spend of the
/// chosen time.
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
        HomeSection(title: L("活跃度", "Activity")) {
            streakLine
        } content: {
            VStack(alignment: .leading, spacing: 0) {
                ActivityHeatmap(ledger: ledger, today: today)
                    .padding(.top, Space.xs)
                    .padding(.bottom, Space.s)
                FigureRow(title: L("总字数", "Words dictated"), value: UsageFormat.count(all.words),
                          line: L("本月 \(UsageFormat.count(month.words))", "\(UsageFormat.count(month.words)) this month"))
                    .help(L("今天 \(UsageFormat.count(todayTotals.words))", "\(UsageFormat.count(todayTotals.words)) today"))
                speedRow(all)
                FigureRow(title: L("听写次数", "Dictations"), value: UsageFormat.count(all.dictations),
                          line: L("今天 \(UsageFormat.count(todayTotals.dictations))",
                                  "\(UsageFormat.count(todayTotals.dictations)) today"))
                    .help(L("本月 \(UsageFormat.count(month.dictations))", "\(UsageFormat.count(month.dictations)) this month"))
                spendRow
            }
            .padding(.horizontal, Sheet.panelInset)
        }
    }

    /// "4-day streak · longest 13 days", or the longest alone while no streak runs.
    private var streakLine: some View {
        let streaks = ledger.streaks(today: today)
        let longest = L("最长连续 \(streaks.longest) 天", "Longest streak \(streaks.longest) days")
        let text = streaks.current > 0
            ? L("连续 \(streaks.current) 天", "\(streaks.current)-day streak") + " · " + L("最长 \(streaks.longest) 天", "longest \(streaks.longest) days")
            : longest
        return Text(text)
            .textStyle(.detail, numeric: true)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(1)
            .fitProbe(text, .detail)
    }

    private func speedRow(_ all: UsageTotals) -> some View {
        let value = all.speakingWordsPerMinute.map { L("\(Int($0.rounded())) 字/分钟", "\(Int($0.rounded())) wpm") } ?? "—"
        let line = all.speakingWordsPerMinute.map {
            let ratio = LocalNumbers.current.decimal($0 / Double(wpm), digits: 1)
            return L("是打字的 \(ratio) 倍", "\(ratio)× your typing speed")
        } ?? L("说几句就能算出来", "Dictate a little to see it")
        return FigureRow(title: L("说话速度", "Speaking speed"), value: value, line: line)
    }

    /// What it cost in the time chosen, and how that splits; with a monthly limit, how much of it this month has used.
    private var spendRow: some View {
        let totals = period.totals(in: ledger, today: today)
        let limit = period == .month ? settings.activeSpendLimit : nil
        let split = limit == nil && totals.cost > 0 ? SpendText.split(totals) : nil
        return FigureRow(title: L("花费", "Spend"), value: UsageFormat.spend(totals.cost), line: split) {
            HStack(spacing: Space.xs) {
                SpendPeriodMenu(period: $period)
                HelpTip(text: spendHelp, topic: L("花费", "Spend"))
            }
        } under: {
            if let limit { LimitBar(spent: totals.cost, limit: limit) }
        }
    }
}

/// Which time a spend counts: today, this month or all of it, as a quiet word with a chevron.
struct SpendPeriodMenu: View {
    @Binding var period: SpendPeriod

    var body: some View {
        Menu {
            Picker(L("花费", "Spend"), selection: $period) {
                ForEach(SpendPeriod.allCases, id: \.self) { Text($0.title).tag($0) }
            }
            .pickerStyle(.inline)
            .labelsHidden()
        } label: {
            Text(period.title)
        }
        .menuStyle(.button)
        .buttonStyle(SheetLinkButtonStyle(glyph: "chevron.down"))
        .menuIndicator(.hidden)
        .fixedSize()
        // The link's height is for the pointer; its line stays a line of text.
        .padding(.vertical, -Space.xs)
        .accessibilityLabel(L("花费", "Spend"))
        .accessibilityValue(period.title)
    }
}

enum SpendText {
    /// "Speech $2.12 · Clean-up $2.55": what the two steps cost of `totals`.
    static func split(_ totals: UsageTotals) -> String {
        L("转写 \(UsageFormat.spend(totals.transcriptionCost)) · 整理 \(UsageFormat.spend(totals.cleanupCost))",
          "Speech \(UsageFormat.spend(totals.transcriptionCost)) · Clean-up \(UsageFormat.spend(totals.cleanupCost))")
    }
}

/// A figure on a line of its own: what it counts with a line under it, and the figure at the end. `accessory` stands after
/// the title, `under` below the line.
struct FigureRow<Accessory: View, Under: View>: View {
    let title: String
    let value: String
    var line: String? = nil
    @ViewBuilder var accessory: Accessory
    @ViewBuilder var under: Under

    var body: some View {
        VStack(spacing: 0) {
            SheetHairline()
            HStack(spacing: Space.m) {
                VStack(alignment: .leading, spacing: 0) {
                    HStack(spacing: Space.s) {
                        Text(title)
                            .textStyle(.rowTitle)
                            .foregroundStyle(Sheet.primary)
                            .lineLimit(1)
                            .fitProbe(title, .rowTitle)
                        accessory
                    }
                    if let line {
                        Text(line)
                            .textStyle(.detail, numeric: true)
                            .foregroundStyle(Sheet.secondary)
                            .lineLimit(2)
                            .fixedSize(horizontal: false, vertical: true)
                            .fitProbe(line, .detail)
                    }
                    under
                }
                Spacer(minLength: 0)
                FigureText(value: value, style: .title2)
                    .fixedSize()
            }
            .padding(.vertical, Space.s)
            .frame(maxHeight: .infinity)
        }
        .frame(minHeight: HomeCardMetrics.figureRow)
        .accessibilityElement(children: Accessory.self == EmptyView.self ? .combine : .contain)
    }
}

extension FigureRow where Accessory == EmptyView, Under == EmptyView {
    init(title: String, value: String, line: String? = nil) {
        self.init(title: title, value: value, line: line, accessory: { EmptyView() }, under: { EmptyView() })
    }
}

// MARK: - The strip of modes

/// The modes at the page's foot (4.0): each with its icon and its key, the speaker's own that are on after the four of the
/// app. A click opens the mode in Modes. Up to six share the card's width, on two lines where one is too narrow; more than
/// six scroll sideways, half of the next one in sight (`HomeLayout.strip`).
struct ModeStrip: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    @Environment(\.settingsLanding) private var landing

    /// One mode: `pane` is what follows `modes/` in its link.
    struct Item: Identifiable {
        let pane: String
        let title: String
        let caption: String
        let symbol: String
        /// The speaker's own: its name may be cut, the app's may not.
        var isOwn = false
        var id: String { pane }
    }

    var body: some View {
        let items = self.items
        let need = ModeStripCell.need(items)
        Card {
            if items.count > HomeLayout.stripModes {
                GeometryReader { proxy in
                    let fit = HomeLayout.strip(width: Double(proxy.size.width), modes: items.count, need: need)
                    ScrollView(.horizontal) {
                        HStack(spacing: 0) {
                            ForEach(Array(items.enumerated()), id: \.element.id) { index, item in
                                self.cell(item, scrolls: true)
                                    .frame(width: CGFloat(fit.cell))
                                    .overlay(alignment: .leading) { if index > 0 { StripRule() } }
                            }
                        }
                    }
                    .scrollIndicators(.never)
                }
                .frame(height: StripLines.line)
                .clipShape(RoundedRectangle(cornerRadius: Theme.cardRadius, style: .continuous))
            } else {
                StripLines(count: items.count, need: need) {
                    ForEach(items) { self.cell($0, scrolls: false) }
                    ForEach(items) { _ in StripRule() }
                }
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

    private func cell(_ item: Item, scrolls: Bool) -> some View {
        ModeStripCell(item: item, probed: !scrolls) { self.open(item) }
    }

    private func open(_ item: Item) {
        if let anchor = SettingsAnchor.pane(item.pane, settings: settings) {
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
            Item(pane: "dictate", title: HomeMode.dictate.title, caption: key, symbol: HomeMode.dictate.symbol),
            Item(pane: "ask", title: HomeMode.ask.title, caption: settings.shortcut(for: .ask)?.displayName ?? HomeMode.setAKey,
                 symbol: HomeMode.ask.symbol),
            Item(pane: "edit", title: HomeMode.editSelection.title, caption: edit, symbol: HomeMode.editSelection.symbol),
            Item(pane: "translate", title: HomeMode.translate.title, caption: translate, symbol: HomeMode.translate.symbol),
        ]
        return builtIn + settings.customModes.filter(\.isOn).map { mode in
            Item(pane: mode.id, title: mode.name, caption: self.key(of: mode)?.displayName ?? HomeMode.setAKey,
                 symbol: Self.symbol(of: mode), isOwn: true)
        }
    }

    private func key(of mode: CustomMode) -> Hotkey? {
        guard let slot = settings.slot(of: mode.id), let action = ShortcutAction.customMode(slot) else { return nil }
        return settings.shortcut(for: action)
    }

    /// The icon of one of the speaker's modes.
    private static func symbol(of mode: CustomMode) -> String { ModeIcon.of(mode).symbol }
}

/// One mode of the strip: its icon, its name and its key.
private struct ModeStripCell: View {
    let item: ModeStrip.Item
    /// Whether its texts are checked for cuts in the pictures: not in a strip that scrolls, where the last is cut on purpose.
    let probed: Bool
    let open: () -> Void
    @Environment(\.settingsLanding) private var landing

    private static let icon: CGFloat = 20
    /// The longest name of the speaker's own that widens the cells; a longer one is cut, its whole in the tooltip.
    private static let ownNameMost: CGFloat = 128

    private var landsHere: Bool {
        landing?.anchor.page == .home && landing?.anchor.section == HomeMode.sectionTitle && landing?.anchor.row == item.title
    }

    var body: some View {
        Button(action: open) {
            HStack(spacing: Space.m) {
                Image(systemName: item.symbol)
                    .symbolVariant(.none)
                    .font(.icon(IconSize.medium))
                    .foregroundStyle(Sheet.secondary)
                    .frame(width: Self.icon, height: Self.icon)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 0) {
                    if probed {
                        title.fitProbe(item.title, .rowTitle, expected: item.isOwn)
                        caption.fitProbe(item.caption, .detail)
                    } else {
                        title
                        caption
                    }
                }
                Spacer(minLength: 0)
            }
            .padding(.leading, Sheet.panelInset - Space.xs)
            .padding(.trailing, Space.xs)
            .frame(maxWidth: .infinity, minHeight: StripLines.line - 2 * Space.xs)
        }
        .buttonStyle(HoverButtonStyle())
        .padding(Space.xs)
        .help(item.title)
        .accessibilityLabel(item.title)
        .accessibilityValue(item.caption)
        .accessibilityHint(SettingsPage.modes.title)
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))
    }

    private var title: some View {
        Text(item.title).textStyle(.rowTitle).foregroundStyle(Sheet.primary).lineLimit(1)
    }

    private var caption: some View {
        Text(item.caption).textStyle(.detail).foregroundStyle(Sheet.secondary).lineLimit(1)
    }

    /// The cell the longest of the names and keys needs.
    static func need(_ items: [ModeStrip.Item]) -> Double {
        let name = NSFont.systemFont(ofSize: TextStyle.rowTitle.size)
        let small = NSFont.systemFont(ofSize: TextStyle.detail.size)
        func width(_ text: String, _ font: NSFont) -> CGFloat {
            ceil((text as NSString).size(withAttributes: [.font: font]).width)
        }
        let widest = items.map { (item: ModeStrip.Item) -> CGFloat in
            let title = width(item.title, name)
            return max(item.isOwn ? min(ownNameMost, title) : title, width(item.caption, small))
        }.max() ?? 0
        return Double(Sheet.panelInset + icon + Space.m + widest + 2 * Space.xs + 2)
    }
}

/// The hairline before a mode of the strip.
private struct StripRule: View {
    var body: some View {
        Rectangle()
            .fill(Sheet.hairline)
            .frame(width: 1)
            .frame(maxHeight: 36)
            .accessibilityHidden(true)
    }
}

/// The strip's cells in one line or two, each as wide as the rest (`HomeLayout.strip`): `count` cells, then as many
/// hairlines, each placed before its cell but for the first of a line.
private struct StripLines: Layout {
    let count: Int
    let need: Double

    static let line: CGFloat = 64

    private func fit(_ width: CGFloat) -> HomeLayout.Strip {
        HomeLayout.strip(width: Double(width), modes: count, need: need)
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width.flatMap { $0.isFinite ? $0 : nil } ?? PageFrame.maxWidth
        let perRow = max(1, fit(width).perRow)
        return CGSize(width: width, height: CGFloat((count + perRow - 1) / perRow) * Self.line)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == 2 * count else { return }
        let split = fit(bounds.width)
        let cell = CGFloat(split.cell)
        for index in 0..<count {
            let column = index % split.perRow
            let x = bounds.minX + CGFloat(column) * cell
            let y = bounds.minY + CGFloat(index / split.perRow) * Self.line
            subviews[index].place(at: CGPoint(x: x, y: y), anchor: .topLeading,
                                  proposal: ProposedViewSize(width: cell, height: Self.line))
            // The first of a line has none: placed with no height, it draws nothing.
            subviews[count + index].place(at: CGPoint(x: x, y: y + Self.line / 2), anchor: .center,
                                          proposal: ProposedViewSize(width: 1, height: column == 0 ? 0 : Self.line))
        }
    }
}
