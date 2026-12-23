import SwiftUI
import TypelessCore

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes a TextStyle, symbols an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

/// The first page (round 9, "Ember Stage" §4.2). In use it opens on the stage band: how to dictate, the time dictating
/// saved in hero figures and the last 30 days beside it. Under it, four stat tiles (words, speed, dictations, this
/// month's spend with the rest of the spend a click away), a year of activity (round 10: right under the tiles, so the
/// default window shows the whole grid without scrolling), the last few dictations, and the four modes as switches.
/// Before the first dictation the band holds the setup checklist instead of figures, and a box to try the key in, how
/// the key works and the modes follow; the activity grid waits for the first dictation.
struct HomePage: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    /// The dictation session, whose state the Try-it card's mark shows (amber while recording, the crimson caret while
    /// processing). Without one the mark stays at rest.
    var controller: SessionController? = nil
    @ObservedObject var usage = UsageStore.shared
    @ObservedObject var prices = PriceStore.shared
    @ObservedObject var history = HistoryStore.shared
    @ObservedObject private var permissions = PermissionsMonitor.shared
    /// Whether the page opened before the first dictation. The box to try the key in then stays while the page is up,
    /// so the words of a first dictation into it stay in sight as the figures appear under it.
    @State private var openedEmpty: Bool?
    /// Whether the window is wide (`HistoryWidth.wideWindow`, WO-106): Home then drops its 960 column.
    @State private var wide = false

    var body: some View {
        let ledger = usage.ledger
        let today = CalendarDay(Date())
        let wpm = min(300, max(10, settings.typingWordsPerMinute))

        // One page frame with History (WO-39): the same centred column, the same width, the title at the same place. In a
        // window wider than History's `HistoryWidth.wideWindow` (WO-106) Home drops that column as History does: the hero,
        // the figures, the modes and the rest stand in a centred column of at most `PageFrame.wideMaxWidth`: the modes'
        // tiles share the cards' edges (3.16.0: across the page's width they stood outside them and, six across, cut
        // German and French), as many across as each gets its `minCell`. Measured as a flag that changes only across the
        // threshold, not with a `GeometryReader`, so a live resize doesn't work out the figures again on every frame
        // (WO-109's lesson).
        PageScaffold(page: .home, maxWidth: wide ? nil : PageFrame.maxWidth, showsTitle: false) {
            VStack(alignment: .leading, spacing: Space.l) {
                if ledger.isEmpty {
                    StageBand {
                        FirstRunStage(settings: settings, items: checklist(ledger: ledger))
                    }
                } else {
                    // What still stands in the way of a dictation, each with the page that fixes it (before the first
                    // dictation the checklist says it).
                    ForEach(SetupIssue.current(settings: settings, permissions: permissions)) { issue in
                        Banner(symbol: "exclamationmark.triangle.fill", color: Brand.warning, text: issue.text) {
                            Button(L("设置", "Fix")) { fix(issue) }
                                .controlSize(.small)
                        }
                    }
                }
                // Before the first dictation: somewhere to try the key right here, and what it does.
                if ledger.isEmpty || openedEmpty == true {
                    TryItCard(hotkey: settings.hotkey.displayName, controller: controller)
                }
                if ledger.isEmpty {
                    DictationTips(layout: .columns)
                } else {
                    inUse(ledger: ledger, today: today, wpm: wpm)
                }
                ModesRow(settings: settings, navigation: navigation, legend: !ledger.isEmpty)
            }
            // Filling the column, its content on the leading edge as before; centred in a wide window.
            .frame(maxWidth: .infinity, alignment: .leading)
            .frame(maxWidth: wide ? PageFrame.wideMaxWidth : .infinity)
            .frame(maxWidth: .infinity)
        }
        .onGeometryChange(for: Bool.self) { HistoryWidth.isWide(page: $0.size.width) } action: { self.wide = $0 }
        .onAppear { if openedEmpty == nil { openedEmpty = usage.ledger.isEmpty } }
        .task { prices.refreshIfStale(maxAge: 60 * 60) }
    }

    /// The page in use: the stage band, the four stat tiles, the activity grid, the recent dictations, and the unpriced
    /// requests' notice. The modes follow.
    @ViewBuilder
    private func inUse(ledger: UsageLedger, today: CalendarDay, wpm: Int) -> some View {
        let all = ledger.totals()
        let todayTotals = ledger.today(today)
        let month = ledger.month(today)
        let streaks = ledger.streaks(today: today)
        // Words per day over the last 30 days, oldest first: the last is today.
        let trend = (0..<TrendChart.days).map { ledger.day(today.adding(days: $0 - (TrendChart.days - 1)))?.words ?? 0 }
        StageBand {
            InUseStage(settings: settings, all: all, wpm: wpm, trend: trend)
        }
        // 3.0 (the owner's ask): the four figures and the activity grid share one row, cut at the golden ratio, the
        // figures two by two in the smaller part on the left, the grid in the larger on the right; one under the other
        // (the figures as a strip) where the row is too narrow. The legend at the grid's header's end (§4.2).
        GoldenRow {
            StatTiles(settings: settings, navigation: navigation, all: all, todayTotals: todayTotals, month: month,
                      wpm: wpm, spendHelp: spendHelp)
            SectionCard(title: L("活跃度", "Activity"), caption: Self.streakLine(streaks)) {
                ActivityLegend()
            } content: {
                // As tall as the figures beside it. WO-139: the grid Space.m under the title (the header's Space.s and
                // Space.xs more), its squares as big as the card's height allows (WO-172); any height left over goes under
                // the grid, not above it (3.19.0 centred it, a ~50 pt band over the months).
                ActivityHeatmap(ledger: ledger, today: today)
                    .padding(.horizontal, Space.l)
                    .padding(.top, Space.xs)
                    .padding(.bottom, Space.l)
            }
        }
        if offersMode(dictations: all.dictations, unpriced: all.unpriced) {
            TeachModeRow { takeUpMode() } close: { settleMode() }
        }
        RecentDictations(history: history, navigation: navigation)
        if all.unpriced > 0 {
            Banner(symbol: "exclamationmark.triangle.fill", color: Brand.warning,
                   text: L("有 \(all.unpriced) 次请求的模型没有价格，没有计入花费。",
                           "\(all.unpriced) requests used a model with no price, so they aren't in the spend.")) {
                Button(L("设置价格", "Set prices")) { navigation.page = .ai }.controlSize(.small)
            }
        }
    }

    /// Whether the page offers "Teach a mode" (WO-210, `TeachMode`): never beside its notices, and in the pictures only where
    /// one shows it.
    private func offersMode(dictations: Int, unpriced: Int) -> Bool {
        let settled = UISnapshots.active ? !UISnapshots.teachesMode : settings.teachModeSettled
        let hasNotice = unpriced > 0 || !SetupIssue.current(settings: settings, permissions: permissions).isEmpty
        return TeachMode.isOffered(dictations: dictations, modes: settings.customModes.count, settled: settled, hasNotice: hasNotice)
    }

    /// Taken up: to Keys & modes › Your modes, where the examples and a blank one wait. It isn't offered again.
    private func takeUpMode() {
        settings.teachModeSettled = true
        navigation.land(on: SettingsAnchor(page: .keys, section: HomeMode.sectionTitle, row: L("你的模式", "Your modes")))
    }

    /// Closed: it isn't offered again.
    private func settleMode() {
        withAnimation(Motion.reduced ? nil : Motion.quick) { settings.teachModeSettled = true }
    }

    /// "7-day streak · Longest streak 31 days", or the longest alone while no streak runs: the activity card's caption.
    static func streakLine(_ streaks: (current: Int, longest: Int)) -> String {
        let longest = L("最长连续 \(streaks.longest) 天", "Longest streak \(streaks.longest) days")
        guard streaks.current > 0 else { return longest }
        return L("连续 \(streaks.current) 天", "\(streaks.current)-day streak") + " · " + longest
    }

    private func fix(_ issue: SetupIssue) {
        if let anchor = issue.anchor { navigation.land(on: anchor) } else { navigation.page = issue.page }
    }

    /// The first-run checklist (round 9): the setup issues that block a dictation, each with its Fix or Grant…, done
    /// once it's solved, and the first dictation. The key's step names the provider while it blocks ("No API key for
    /// OpenRouter", as 2.14.1 said), so it's plain which key is meant.
    private func checklist(ledger: UsageLedger) -> [SetupChecklist.Item] {
        let issues = SetupIssue.current(settings: settings, permissions: permissions)
        func item(_ step: SetupStep, issue: SetupIssue?) -> SetupChecklist.Item {
            var action: (() -> Void)? = nil
            if let issue { action = { fix(issue) } }
            let title = (step == .apiKey ? issue?.text : nil) ?? step.title
            return SetupChecklist.Item(id: "\(step)", title: title, state: issue == nil ? .done : .blocking,
                                       actionTitle: step.actionTitle, action: action)
        }
        return [
            item(.apiKey, issue: issues.first { $0.kind == .apiKey }),
            item(.microphone, issue: issues.first { $0.kind == .microphone }),
            item(.accessibility, issue: issues.first { $0.kind == .accessibility }),
            SetupChecklist.Item(id: "\(SetupStep.firstDictation)", title: SetupStep.firstDictation.title,
                                state: ledger.isEmpty ? .todo : .done),
        ]
    }

    private var spendHelp: String {
        let catalog = prices.catalog
        let updated = catalog.isEmpty ? L("还没有下载", "not downloaded yet") : catalog.fetchedAt.shortStamp
        return L("OpenRouter 按每次请求实际扣费计算（价格表更新于 \(updated)）。其他服务商按你在「AI 服务商」里填写的价格计算。",
                 "OpenRouter requests count what OpenRouter billed for them (price list updated \(updated)). Other providers use the prices you set under AI providers.")
    }
}

/// The page frame Home and History share (WO-39): a column at most this wide (960, the design's Home column), centred in
/// a wide window, with the scaffold's 32 pt margins, so a page's title stands at the same place on both and switching
/// pages doesn't move it.
enum PageFrame {
    static let maxWidth: CGFloat = 960
    /// Home's column in a wide window (WO-106): the hero, the figures and the modes at most this wide, centred.
    static let wideMaxWidth: CGFloat = 1200
    /// Under this content width Home's tiles go two by two, and the 30-day bars move under the hero figure.
    static let narrow: CGFloat = 760
}

extension HomeMode {
    /// The menu-bar panel's modes (WO-106): Home's list, in Home's order, less Dictate (the key itself, said at the
    /// panel's head) and Learn my style (it learns over days: nothing to switch on the way to a dictation). The panel
    /// adds Clean-up after them, a quick switch of its strength: not a mode, but the one setting that changes every
    /// dictation's text, so it's the one a user flips on the way to one ("Polished for this mail").
    static var panel: [HomeMode] { allCases.filter { $0 != .dictate && $0 != .learnStyle } }

    /// The setting a mode's switch is: the same property its row binds; none for Dictate and Ask (their key is the
    /// setting). Home's tiles and the panel's.
    @MainActor func setting(_ settings: AppSettings) -> Binding<Bool>? {
        switch self {
        case .dictate, .ask: return nil
        case .translate: return Binding(get: { settings.translationEnabled }, set: { settings.translationEnabled = $0 })
        case .editSelection: return Binding(get: { settings.commandModeEnabled }, set: { settings.commandModeEnabled = $0 })
        case .livePreview: return Binding(get: { settings.livePreview }, set: { settings.livePreview = $0 })
        case .learnStyle:
            // As the row does when it's turned off: what was kept for learning goes.
            return Binding(get: { settings.learnStyle }, set: { on in
                settings.learnStyle = on
                if !on { StyleLearner.shared.switchedOff() }
            })
        }
    }
}

/// What still stands between the user and a dictation, the page that fixes it, and where on that page (the row a Fix
/// lands on: the permission's, the provider's card). Home and the menu-bar panel show the same list.
struct SetupIssue: Identifiable {
    /// Which step of the first-run checklist the issue is.
    enum Kind { case apiKey, accessibility, microphone }

    let text: String
    let page: SettingsPage
    var anchor: SettingsAnchor? = nil
    var kind: Kind = .apiKey

    var id: String { text }

    @MainActor
    static func current(settings: AppSettings, permissions: PermissionsMonitor) -> [SetupIssue] {
        var issues: [SetupIssue] = []
        if !settings.speechReady {
            let provider = settings.sttProvider
            issues.append(SetupIssue(text: L("还没有配置 \(provider.displayName) 的 API Key", "No API key for \(provider.displayName)"),
                                     page: .ai,
                                     // The card, by the identity AI providers lists it with (`ProviderID.id`).
                                     anchor: SettingsAnchor(page: .ai, section: provider.displayName, scrollID: provider.id),
                                     kind: .apiKey))
        }
        let permissionsSection = L("权限", "Permissions")
        if !permissions.accessibilityGranted {
            issues.append(SetupIssue(text: L("需要辅助功能权限", "Accessibility permission needed"), page: .recording,
                                     anchor: SettingsAnchor(page: .recording, section: permissionsSection,
                                                            row: L("辅助功能", "Accessibility")),
                                     kind: .accessibility))
        }
        if !permissions.microphoneGranted {
            issues.append(SetupIssue(text: L("需要麦克风权限", "Microphone permission needed"), page: .recording,
                                     anchor: SettingsAnchor(page: .recording, section: permissionsSection,
                                                            row: L("麦克风", "Microphone")),
                                     kind: .microphone))
        }
        return issues
    }
}

// MARK: - Stage band

/// Home's stage band (round 9): the first card, at least 176 tall, with the voice colour's wash (`stage.tint`) from its
/// top-leading corner: in Light a linear wash, 40 % of it halfway and clear at 60 % of its width; in Dark a round glow at 12 %, clear 45 % of
/// the width out from the corner (round 9b: a linear wash over the dark card read as an olive-brown film).
private struct StageBand<Content: View>: View {
    @ViewBuilder var content: Content
    @Environment(\.colorScheme) private var colorScheme

    static var minHeight: CGFloat { 176 }
    /// The Dark glow's strength against the token's own (12 % of 14 %). Computed: a generic type has no stored statics.
    private static var darkGlow: Double { 0.12 / 0.14 }
    /// How far out the Dark glow reaches, as a share of the band's width.
    private static var darkReach: CGFloat { 0.45 }

    var body: some View {
        Card {
            content
                .padding(FeatureCardMetrics.padding)
                .frame(maxWidth: .infinity, minHeight: Self.minHeight, alignment: .topLeading)
                .background { wash.accessibilityHidden(true) }
                .clipShape(RoundedRectangle(cornerRadius: Theme.cardRadius, style: .continuous))
        }
    }

    @ViewBuilder private var wash: some View {
        if colorScheme == .dark {
            GeometryReader { proxy in
                RadialGradient(colors: [Brand.stageTint.opacity(Self.darkGlow), Brand.stageTint.opacity(0)],
                               center: .topLeading, startRadius: 0,
                               endRadius: max(1, proxy.size.width * Self.darkReach))
            }
        } else {
            // 40 % of it halfway: a shorter, steeper ramp, as Windows draws it (where one long ramp showed bands).
            LinearGradient(stops: [Gradient.Stop(color: Brand.stageTint, location: 0),
                                   Gradient.Stop(color: Brand.stageTint.opacity(0.4), location: 0.5),
                                   Gradient.Stop(color: Brand.stageTint.opacity(0), location: 1)],
                           startPoint: .topLeading, endPoint: UnitPoint(x: 0.6, y: 0.5))
        }
    }
}

/// "Hold [Fn] and speak": how to dictate, with the shortcut's keys as they are on the keyboard. The hands-free and Esc
/// hint is its tooltip and VoiceOver hint (WO-33).
private struct HotkeyLine: View {
    @ObservedObject var settings: AppSettings
    var style: TextStyle = .title2

    var body: some View {
        let hint = L("轻点一下进入免手持 · Esc 取消", "Tap once for hands-free · Esc to cancel")
        HStack(spacing: Space.s) {
            Text(L("按住", "Hold"))
            KeyCaps(caps: settings.hotkey.keyCaps, large: true)
            Text(L("说话", "and speak"))
        }
        .textStyle(style)
        .lineLimit(1)
        .minimumScaleFactor(0.7)
        .help(hint)
        .accessibilityElement(children: .combine)
        .accessibilityAddTraits(.isHeader)
        .accessibilityHint(hint)
    }
}

/// Open Scratchpad, as a borderless button with its glyph: the band's top-trailing corner.
private struct ScratchpadButton: View {
    var body: some View {
        Button { ScratchpadWindowController.shared.show() } label: {
            Label(L("打开草稿本", "Open Scratchpad"), systemImage: ShortcutAction.openScratchpad.symbol)
                .lineLimit(1)
        }
        .buttonStyle(.borderless)
        .fixedSize()
    }
}

/// The band in use: the hotkey line, "Time saved" with its "?" over the hero figure and the caret rule; the last 30 days
/// as bars on the right (under the figure when the band is narrow), Open Scratchpad above them.
private struct InUseStage: View {
    @ObservedObject var settings: AppSettings
    let all: UsageTotals
    let wpm: Int
    let trend: [Int]

    var body: some View {
        // Wide: the figure and the bars side by side; narrow (the window near its minimum, a long figure): the bars under
        // the figure.
        ViewThatFits(in: .horizontal) {
            HStack(alignment: .top, spacing: Space.xl) {
                VStack(alignment: .leading, spacing: Space.m) {
                    HotkeyLine(settings: settings)
                    hero
                }
                .fixedSize(horizontal: true, vertical: false)
                // The bars take the room the figure leaves, 320 to 560 wide (round 9b: at 1600 the band had 420 pt of
                // nothing between them), against the trailing edge.
                VStack(alignment: .trailing, spacing: Space.s) {
                    ScratchpadButton()
                    Spacer(minLength: 0)
                    TrendChart(words: trend)
                        .frame(minWidth: TrendChart.width, maxWidth: TrendChart.maxWidth)
                }
                .frame(maxWidth: .infinity, alignment: .trailing)
            }
            VStack(alignment: .leading, spacing: Space.m) {
                HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                    HotkeyLine(settings: settings)
                    Spacer(minLength: Space.s)
                    ScratchpadButton()
                }
                hero
                // Narrow: as wide as the band, up to 560.
                TrendChart(words: trend)
                    .frame(maxWidth: TrendChart.maxWidth)
            }
        }
    }

    /// "Time saved" and its "?" (the rule it's counted by, WO-30), the figure in `hero`, and the caret rule under it,
    /// which blinks twice the first time Home appears in a session.
    private var hero: some View {
        let words = UsageFormat.count(all.words)
        let typing = UsageFormat.duration(all.typingSeconds(wordsPerMinute: Double(wpm)))
        let help: String? = all.words > 0
            ? L("按每分钟 \(wpm) 字打出这 \(words) 个字要 \(typing)，节省的时间要减去听写花掉的全部时间：说话，再加上等文字出来。打字速度可以在「通用」里修改。",
                "Typing these \(words) words at \(wpm) wpm would take \(typing); time saved takes away the whole time dictating took, speaking and then waiting for the text. Change the typing speed under General.")
            : nil
        let title = L("节省的时间", "Time saved")
        return VStack(alignment: .leading, spacing: Space.xs) {
            HStack(spacing: Space.xs) {
                Text(title)
                    .textStyle(.caption)
                    .foregroundStyle(Sheet.secondary)
                if let help { HelpTip(text: help, topic: title) }
            }
            FigureText(value: UsageFormat.duration(all.savedSeconds(wordsPerMinute: Double(wpm))), style: .hero)
                .minimumScaleFactor(0.5)
            CaretRule()
        }
    }
}

/// The caret rule, 24 × 3 under the hero figure: the mark's caret laid on its side. On Home's first appearance in a
/// session it blinks twice (0.53 s on, 0.53 s off, as a text caret), then stays; with Reduce Motion it just stays.
private struct CaretRule: View {
    @State private var visible = true

    var body: some View {
        Capsule()
            .fill(Brand.caret)
            .frame(width: Space.xl, height: 3)
            .opacity(visible ? 1 : 0)
            .padding(.top, Space.xs)
            .accessibilityHidden(true)
            .onAppear {
                guard !CaretBlink.done, !Motion.reduced, !UISnapshots.active else { return }
                CaretBlink.done = true
                for step in 1...4 {
                    DispatchQueue.main.asyncAfter(deadline: .now() + CaretBlink.interval * Double(step)) {
                        visible = step % 2 == 0
                    }
                }
            }
    }
}

/// Whether the caret rule has blinked in this session, and how long each half of a blink lasts.
private enum CaretBlink {
    static var done = false
    static let interval = 0.53
}

/// The band before the first dictation: the hotkey line in `title`, what happens when you let go, Open Scratchpad; the
/// setup checklist on the right (under it when narrow).
private struct FirstRunStage: View {
    @ObservedObject var settings: AppSettings
    let items: [SetupChecklist.Item]

    var body: some View {
        // Side by side wherever the hotkey line and a 300 wide intro fit beside the checklist (round 9b: the line on one
        // long row stacked the checklist under it even at the default size); stacked otherwise, the line full width.
        ViewThatFits(in: .horizontal) {
            HStack(alignment: .top, spacing: Space.xl) {
                intro(lineWidth: Self.lineWidth)
                    .fixedSize(horizontal: true, vertical: false)
                Spacer(minLength: 0)
                SetupChecklist(items: items)
                    .frame(width: Self.checklistWidth)
            }
            VStack(alignment: .leading, spacing: Space.l) {
                intro(lineWidth: nil)
                SetupChecklist(items: items)
            }
        }
    }

    static let checklistWidth: CGFloat = 300
    /// The intro's line beside the checklist: it wraps at this width.
    static let lineWidth: CGFloat = 300

    /// The hotkey line, the line under it (wrapping at `lineWidth` when one is given) and Open Scratchpad.
    private func intro(lineWidth: CGFloat?) -> some View {
        VStack(alignment: .leading, spacing: Space.s) {
            HotkeyLine(settings: settings, style: .title)
            Text(UiLines.firstRunLine)
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
                .fixedSize(horizontal: false, vertical: true)
                .frame(width: lineWidth, alignment: .leading)
            ScratchpadButton()
                .padding(.top, Space.s)
        }
    }
}

// MARK: - Stat tiles

/// Two views side by side, cut at the golden ratio (3.0): the first takes 1 / φ² of the width (38.2 %), the second the
/// rest, both as tall as the taller; one under the other, full width, under `GoldenRow.sideBySideFrom`. Windows:
/// `HomePage.GoldenRow`.
struct GoldenRow: Layout {
    var spacing: CGFloat = Space.l
    /// Under this width the two stack.
    static let sideBySideFrom: CGFloat = 720
    /// φ² = 2.618: the first part is the width over it.
    static let goldenSquare: CGFloat = 2.618

    static func widths(_ width: CGFloat, spacing: CGFloat) -> (first: CGFloat, second: CGFloat) {
        let inner = max(0, width - spacing)
        let first = (inner / goldenSquare).rounded()
        return (first, inner - first)
    }

    private func sideBySide(_ width: CGFloat, _ subviews: Subviews) -> Bool {
        subviews.count == 2 && width >= Self.sideBySideFrom
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width.flatMap { $0.isFinite ? $0 : nil } ?? PageFrame.maxWidth
        if sideBySide(width, subviews) {
            let (first, second) = Self.widths(width, spacing: spacing)
            let height = max(subviews[0].sizeThatFits(ProposedViewSize(width: first, height: nil)).height,
                             subviews[1].sizeThatFits(ProposedViewSize(width: second, height: nil)).height)
            return CGSize(width: width, height: height)
        }
        let heights = subviews.map { $0.sizeThatFits(ProposedViewSize(width: width, height: nil)).height }
        return CGSize(width: width, height: heights.reduce(0, +) + spacing * CGFloat(max(0, heights.count - 1)))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        if sideBySide(bounds.width, subviews) {
            let (first, second) = Self.widths(bounds.width, spacing: spacing)
            subviews[0].place(at: CGPoint(x: bounds.minX, y: bounds.minY), anchor: .topLeading,
                              proposal: ProposedViewSize(width: first, height: bounds.height))
            subviews[1].place(at: CGPoint(x: bounds.minX + first + spacing, y: bounds.minY), anchor: .topLeading,
                              proposal: ProposedViewSize(width: second, height: bounds.height))
            return
        }
        var y = bounds.minY
        for subview in subviews {
            let height = subview.sizeThatFits(ProposedViewSize(width: bounds.width, height: nil)).height
            subview.place(at: CGPoint(x: bounds.minX, y: y), anchor: .topLeading,
                          proposal: ProposedViewSize(width: bounds.width, height: height))
            y += height + spacing
        }
    }
}

/// The tiles side by side in as many columns as fit, at most `RowFit.tileMostColumns` (WO-132), full rows first (six:
/// 3 across; eight or twelve: 4), none narrower than `minCell` more than two across (WO-63: a mode title that two lines
/// can't hold), two across under `PageFrame.narrow`; each row as tall as its tallest, 16 apart. The columns share the whole
/// width, so the grid always runs to the column's right edge, as the cards above it do (3.18.0 capped the tiles at 320
/// and left a hole at wide). Windows: `HomePage.TileGrid`, and both count with `RowFit.tileColumns`.
private struct TileGrid: Layout {
    var spacing: CGFloat = Space.l
    /// The narrowest a tile may be more than two across; 0 for no floor.
    var minCell: CGFloat = 0

    private func columns(_ width: CGFloat, count: Int) -> Int {
        RowFit.tileColumns(width: Double(width), count: count, minTile: Double(minCell))
    }

    private func cellWidth(_ width: CGFloat, columns: Int) -> CGFloat {
        max(0, (width - spacing * CGFloat(columns - 1)) / CGFloat(columns))
    }

    private func rowHeights(width: CGFloat, subviews: Subviews) -> [CGFloat] {
        let count = columns(width, count: subviews.count)
        let cell = cellWidth(width, columns: count)
        var heights: [CGFloat] = []
        for index in subviews.indices {
            let height = subviews[index].sizeThatFits(ProposedViewSize(width: cell, height: nil)).height
            if index % count == 0 {
                heights.append(height)
            } else {
                heights[heights.count - 1] = max(heights[heights.count - 1], height)
            }
        }
        return heights
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width ?? PageFrame.maxWidth
        let heights = rowHeights(width: width, subviews: subviews)
        return CGSize(width: width, height: heights.reduce(0, +) + spacing * CGFloat(max(0, heights.count - 1)))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let count = columns(bounds.width, count: subviews.count)
        let cell = cellWidth(bounds.width, columns: count)
        let left = bounds.minX
        let heights = rowHeights(width: bounds.width, subviews: subviews)
        var y = bounds.minY
        for index in subviews.indices {
            let row = index / count
            let column = index % count
            if column == 0, row > 0 { y += heights[row - 1] + spacing }
            subviews[index].place(at: CGPoint(x: left + CGFloat(column) * (cell + spacing), y: y), anchor: .topLeading,
                                  proposal: ProposedViewSize(width: cell, height: heights[row]))
        }
    }
}

/// Words dictated, speaking speed, dictations and this month's spend (round 9): one figure each, its line under it.
/// This month's opens the rest of the spend (today, the month's split, all time, the price list's date) on a click, a
/// chevron after its label saying so; the monthly limit's bar is under its figure while a limit is set. Four tiles from
/// `PageFrame.narrow` up; under it one card with the four side by side between hairlines (round 9b: two by two, each
/// tile two-thirds empty, the grid cost 240 pt of the default window for four numbers).
private struct StatTiles: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    let all: UsageTotals
    let todayTotals: UsageTotals
    let month: UsageTotals
    let wpm: Int
    let spendHelp: String
    @State private var showsSpend = false
    /// The width the tiles have, which picks the tiles or the strip.
    @State private var width: CGFloat = PageFrame.maxWidth

    var body: some View {
        Group {
            // 3.0: two by two beside the activity grid (`GoldenRow`); a strip of four across a narrow page; the four
            // tiles across a wide one with nothing beside them.
            if width < StatTilesMetrics.gridUnder { grid } else if width < PageFrame.narrow { strip } else { tiles }
        }
        .frame(maxHeight: .infinity, alignment: .top)
        .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { width = $0 }
    }

    /// The four two by two in one card, a hairline between the columns and between the rows, the card as tall as the
    /// row it stands in (`GoldenRow`).
    private var grid: some View {
        Card {
            VStack(spacing: 0) {
                HStack(alignment: .top, spacing: 0) {
                    StatColumn(label: wordsLabel, value: wordsValue, trend: wordsTrend)
                        .help(wordsHelp)
                    StripRule()
                    StatColumn(label: speedLabel, value: speedValue, trend: speedTrend)
                }
                .frame(maxHeight: .infinity)
                GridRule()
                HStack(alignment: .top, spacing: 0) {
                    StatColumn(label: dictationsLabel, value: dictationsValue, trend: dictationsTrend)
                        .help(dictationsHelp)
                    StripRule()
                    spendButton {
                        StatColumn(label: monthLabel, value: monthValue, trend: monthTrend, opens: true) { limitBar }
                    }
                }
                .frame(maxHeight: .infinity)
            }
        }
        .frame(maxHeight: .infinity)
    }

    private var tiles: some View {
        TileGrid {
            StatTile(label: wordsLabel, value: wordsValue, trend: wordsTrend)
                .help(wordsHelp)
            StatTile(label: speedLabel, value: speedValue, trend: speedTrend)
            StatTile(label: dictationsLabel, value: dictationsValue, trend: dictationsTrend)
                .help(dictationsHelp)
            spendButton {
                StatTile(label: monthLabel, value: monthValue, trend: monthTrend) { limitBar }
                    .overlay(alignment: .topTrailing) {
                        OpensChevron().padding(Space.l)
                    }
            }
        }
    }

    private var strip: some View {
        Card {
            HStack(alignment: .top, spacing: 0) {
                StatColumn(label: wordsLabel, value: wordsValue, trend: wordsTrend)
                    .help(wordsHelp)
                StripRule()
                StatColumn(label: speedLabel, value: speedValue, trend: speedTrend)
                StripRule()
                StatColumn(label: dictationsLabel, value: dictationsValue, trend: dictationsTrend)
                    .help(dictationsHelp)
                StripRule()
                spendButton {
                    StatColumn(label: monthLabel, value: monthValue, trend: monthTrend, opens: true) { limitBar }
                }
            }
            .fixedSize(horizontal: false, vertical: true)
        }
    }

    /// This month's tile or column as the button that opens the rest of the spend.
    private func spendButton<TileLabel: View>(@ViewBuilder label: () -> TileLabel) -> some View {
        Button { showsSpend.toggle() } label: {
            label().contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .help(L("花费", "Spend"))
        .accessibilityHint(L("花费", "Spend"))
        .popover(isPresented: $showsSpend, arrowEdge: .bottom) {
            SpendDetails(today: todayTotals, month: month, all: all, limit: settings.activeSpendLimit, help: spendHelp) {
                showsSpend = false
                navigation.page = .ai
            }
        }
    }

    @ViewBuilder private var limitBar: some View {
        if let limit = settings.activeSpendLimit { LimitBar(spent: month.cost, limit: limit) }
    }

    // The four figures, the same in the tiles and the strip.

    private var wordsLabel: String { L("总字数", "Words dictated") }
    private var wordsValue: String { UsageFormat.count(all.words) }
    /// The month's words; today's are the tooltip (WO-52: "today" is the Dictations tile's line).
    private var wordsTrend: String {
        L("本月 \(UsageFormat.count(month.words))", "\(UsageFormat.count(month.words)) this month")
    }
    private var wordsHelp: String {
        L("今天 \(UsageFormat.count(todayTotals.words))", "\(UsageFormat.count(todayTotals.words)) today")
    }

    private var speedLabel: String { L("说话速度", "Speaking speed") }
    private var speedValue: String {
        all.speakingWordsPerMinute.map { L("\(Int($0.rounded())) 字/分钟", "\(Int($0.rounded())) wpm") } ?? "—"
    }
    private var speedTrend: String {
        all.speakingWordsPerMinute.map {
            let ratio = LocalNumbers.current.decimal($0 / Double(wpm), digits: 1)
            return L("是打字的 \(ratio) 倍", "\(ratio)× your typing speed")
        } ?? L("说几句就能算出来", "Dictate a little to see it")
    }

    private var dictationsLabel: String { L("听写次数", "Dictations") }
    private var dictationsValue: String { UsageFormat.count(all.dictations) }
    /// Today's dictations; the month's are the tooltip. The streak is the Activity card's caption alone (WO-52: it was
    /// said twice).
    private var dictationsTrend: String {
        L("今天 \(UsageFormat.count(todayTotals.dictations))", "\(UsageFormat.count(todayTotals.dictations)) today")
    }
    private var dictationsHelp: String {
        L("本月 \(UsageFormat.count(month.dictations))", "\(UsageFormat.count(month.dictations)) this month")
    }

    private var monthLabel: String { L("本月", "This month") }
    private var monthValue: String { UsageFormat.spend(month.cost) }
    private var monthTrend: String? {
        // Two lines where one is too narrow, broken after the "·" only (WO-52: it ended in "Clean-u…").
        settings.activeSpendLimit == nil && month.cost > 0 ? ListLine.wrappingBetweenItems(SpendSplit.text(month)) : nil
    }
}

/// A figure in the stat strip: the stat tile's label, figure, line and accessory, without a card of its own, a quarter
/// of the strip's width. `opens` puts a chevron after the label (This month, which opens the spend).
private struct StatColumn<Accessory: View>: View {
    let label: String
    let value: String
    var trend: String? = nil
    var opens = false
    @ViewBuilder var accessory: Accessory

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            HStack(spacing: Space.xs) {
                Text(label).textStyle(.caption).foregroundStyle(Sheet.secondary).lineLimit(1)
                if opens { OpensChevron() }
            }
            StatFigure(value: value)
            if let trend {
                // Up to two lines (WO-52: "1.5× your typing…" and "Speech $0.19 · Cl…" were cut two by two); the
                // spend's split three (WO-63: "Voix 0,23 $US · Nettoyage 0,14 $US" needs them four across at 860).
                Text(trend).textStyle(.caption).foregroundStyle(Sheet.secondary)
                    .lineLimit(opens ? 3 : 2)
                    .fixedSize(horizontal: false, vertical: true)
            }
            accessory
        }
        .padding(Space.l)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .accessibilityElement(children: .combine)
    }
}

extension StatColumn where Accessory == EmptyView {
    init(label: String, value: String, trend: String? = nil) {
        self.init(label: label, value: value, trend: trend) { EmptyView() }
    }
}

/// A stat column's figure (WO-113): a number and its unit word on one line where they fit ("146 Wörter/Min."); where
/// they don't, the unit goes under the number, whole, rather than being cut ("Wörter/M…" at the minimum in German). A
/// figure that's all number, or numbers and units mixed ("0,41 $"), stays one line scaled down whole, as before. The same
/// rule as Windows' `StatFigure` in HomePage.cs.
private struct StatFigure: View {
    let value: String

    var body: some View {
        let runs = FigureRuns.split(value)
        let unit = runs.count == 2 && runs[0].isNumber && !runs[1].isNumber
            ? runs[1].text.trimmingCharacters(in: .whitespaces) : ""
        if unit.isEmpty {
            FigureText(value: value, style: .stat)
                .minimumScaleFactor(0.6)
        } else {
            ViewThatFits(in: .horizontal) {
                FigureText(value: value, style: .stat)
                VStack(alignment: .leading, spacing: 0) {
                    FigureText(value: runs[0].text, style: .stat)
                        .minimumScaleFactor(0.6)
                    // The font after the probe, so its hidden copies are measured in it too.
                    Text(unit)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(1)
                        .fitProbe(unit, nil)
                        .font(TextStyle.stat.unitFont)
                }
                .accessibilityElement(children: .ignore)
                .accessibilityLabel(value)
            }
        }
    }
}

/// The stat tiles' widths (3.0): under `gridUnder` (beside the activity grid) they stand two by two.
enum StatTilesMetrics {
    static let gridUnder: CGFloat = 480
}

/// The hairline between the two rows of the two-by-two figures, inset from the card's sides.
private struct GridRule: View {
    var body: some View {
        Rectangle()
            .fill(Theme.hairline)
            .frame(height: 1)
            .padding(.horizontal, Space.l)
            .accessibilityHidden(true)
    }
}

/// The hairline between two of the strip's figures, inset from the card's top and bottom.
private struct StripRule: View {
    var body: some View {
        Rectangle()
            .fill(Theme.hairline)
            .frame(width: 1)
            .frame(maxHeight: .infinity)
            .padding(.vertical, Space.l)
            .accessibilityHidden(true)
    }
}

/// The small chevron after This month's label: it opens the rest of the spend.
private struct OpensChevron: View {
    var body: some View {
        Image(systemName: "chevron.down")
            .font(.icon(IconSize.small, weight: .semibold))
            .foregroundStyle(Sheet.secondary)
            .accessibilityHidden(true)
    }
}

/// The spend in full, in This month's popover: the Spend card's three rows (today, this month with its split or the
/// limit's bar, all time), how the amounts are counted, and the requests no price covered with Set prices.
private struct SpendDetails: View {
    let today: UsageTotals
    let month: UsageTotals
    let all: UsageTotals
    let limit: Double?
    let help: String
    let setPrices: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            Text(L("花费", "Spend"))
                .textStyle(.headline)
                .accessibilityAddTraits(.isHeader)
            SpendSummary(today: today, month: month, all: all, limit: limit)
                .fixedSize(horizontal: false, vertical: true)
            Text(help)
                .textStyle(.caption)
                .foregroundStyle(Sheet.secondary)
                .fixedSize(horizontal: false, vertical: true)
            if all.unpriced > 0 {
                HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                    Text(L("有 \(all.unpriced) 次请求的模型没有价格，没有计入花费。",
                           "\(all.unpriced) requests used a model with no price, so they aren't in the spend."))
                        .textStyle(.caption)
                        .foregroundStyle(Sheet.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                    Spacer(minLength: Space.s)
                    Button(L("设置价格", "Set prices"), action: setPrices).controlSize(.small)
                }
            }
        }
        .padding(Space.l)
        .frame(width: Self.width, alignment: .leading)
    }

    static let width: CGFloat = 300
}

// MARK: - Modes

/// "Teach a mode" (WO-210), once, to someone who dictates and has no mode of their own (`TeachMode`): a quiet row that looks
/// like the modes' tiles, the rest of it opening Keys & modes › Your modes, and ✕ at its end. Windows: `HomePage.TeachRow`.
private struct TeachModeRow: View {
    let open: () -> Void
    let close: () -> Void

    var body: some View {
        let title = L("教一个你自己的模式", "Teach a mode")
        let line = L("告诉它怎么改写你的话，比如“写成回复邮件”，再给它一个按键。",
                     "Say how to rewrite your words, such as “reply as an email”, and give it a key of its own.")
        HomeCard {
            HStack(spacing: Space.m) {
                Button(action: open) {
                    HStack(spacing: Space.m) {
                        Image(systemName: "sparkles")
                            .font(.icon(IconSize.large))
                            .foregroundStyle(PageHue.color(.keys))
                            .frame(width: IconSize.hero, height: IconSize.hero)
                            .accessibilityHidden(true)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(title)
                                .textStyle(.headline)
                                .fixedSize(horizontal: false, vertical: true)
                                .fitProbe(title, .headline)
                            Text(line)
                                .textStyle(.caption)
                                .foregroundStyle(Sheet.secondary)
                                .fixedSize(horizontal: false, vertical: true)
                                .fitProbe(line, .caption)
                        }
                        Spacer(minLength: 0)
                        Image(systemName: "chevron.right")
                            .font(.icon(IconSize.small, weight: .semibold))
                            .foregroundStyle(Sheet.secondary)
                            .accessibilityHidden(true)
                    }
                    .padding(.vertical, Space.m)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel(title)
                .accessibilityValue(line)
                RemoveButton(label: L("不再显示", "Don't show again"), action: close)
            }
            .padding(.horizontal, Space.l)
        }
    }
}

/// The six modes (round 9 §4.2; WO-98: Dictate and Ask too, the family the Shortcut page sets) under their title, a
/// section title as Recent's and Activity's are (round 9b: a grey caption outside any card read as an orphan): each
/// tile's switch is the setting itself, and the rest of the tile (its "›") opens the mode's page (WO-194), whose Back comes
/// back here. Ask without a key says "Set a key"; its page sets one. In use, the dictation key's legend
/// follows in one line (WO-98: the three-part legend is the Shortcut page's How it works, shown in full once).
private struct ModesRow: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    /// Whether the one-line legend follows the tiles (after the first dictation; before it, the tips say it in full).
    var legend = false

    var body: some View {
        // Every tile one width, the narrowest that keeps each title and caption whole on two lines (3.16.0).
        // WO-125: each of the speaker's own modes that's on is a tile after the built-ins, in the same grid.
        let custom = settings.customModes.filter(\.isOn)
        let minCell = ModeTile.minWidth(titles: HomeMode.allCases.map(\.title) + custom.map(\.name),
                                        captions: HomeMode.allCases.map { self.caption($0) } + custom.map { self.caption($0) })
        VStack(alignment: .leading, spacing: Space.s) {
            Text(HomeMode.sectionTitle)
                .textStyle(.headline)
                .foregroundStyle(.primary)
                .accessibilityAddTraits(.isHeader)
            TileGrid(minCell: minCell) {
                ForEach(HomeMode.allCases, id: \.self) { mode in
                    ModeTile(title: mode.title, caption: caption(mode), page: mode.page, symbol: mode.symbol,
                             isOn: binding(mode)) {
                        self.open(anchor(mode), from: mode.title)
                    }
                }
                ForEach(custom) { mode in
                    ModeTile(title: mode.name, caption: caption(mode), page: .keys, symbol: "sparkles") {
                        self.open(SettingsAnchor(page: .keys, section: HomeMode.sectionTitle, row: mode.name, opens: true), from: mode.name)
                    }
                }
            }
            if legend { legendLine }
        }
    }

    /// Lands on what a tile opens; Back from a mode's page comes back to the tile (WO-194).
    private func open(_ anchor: SettingsAnchor, from tile: String) {
        navigation.land(on: anchor, returningTo: SettingsAnchor(page: .home, section: HomeMode.sectionTitle, row: tile))
    }

    /// "Hold Fn to talk · tap for hands-free · Esc cancels · How it works ›": the three tips in a line, and the link to
    /// the Shortcut page's How it works, where they're said in full.
    private var legendLine: some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.xs) {
            Text(L("按住 \(settings.hotkey.displayName) 说话 · 轻点进入免手持 · Esc 取消",
                   "Hold \(settings.hotkey.displayName) to talk · tap for hands-free · Esc cancels") + " ·")
                .textStyle(.caption)
                .foregroundStyle(Sheet.secondary)
                .fixedSize(horizontal: false, vertical: true)
            Button(L("用法 ›", "How it works ›")) {
                navigation.land(on: SettingsAnchor(page: .keys, section: L("用法", "How it works")))
            }
            .buttonStyle(.link)
            .font(TextStyle.caption.font())
            .fixedSize()
        }
        .padding(.top, Space.xs)
    }

    /// A custom mode's tile's caption: "Hold ⌃⌥1", or "Set a key" while its slot has none (WO-125).
    private func caption(_ mode: CustomMode) -> String {
        guard let key = settings.slot(of: mode.id).flatMap({ ShortcutAction.customMode($0) }).flatMap({ settings.shortcut(for: $0) }) else {
            return HomeMode.setAKey
        }
        return L("按住 \(key.displayName)", "Hold \(key.displayName)")
    }

    /// "Hold Fn" for Dictate, Ask's keys (or "Set a key"), "Fn + ⇧ → English" for Translate (the language, localised, once
    /// translation is on), "Fn + ⌃" for Edit selection, the fixed line for the others.
    private func caption(_ mode: HomeMode) -> String {
        if let fixed = mode.fixedCaption { return fixed }
        let key = settings.hotkey.displayName
        switch mode {
        case .dictate:
            return L("按住 \(key)", "Hold \(key)")
        case .ask:
            return settings.shortcut(for: .ask)?.displayName ?? HomeMode.setAKey
        case .translate:
            let chord = key + " + " + settings.translationChord.keyCap
            // The target named in the app's language and kept whole, as the panel and Keys & modes name it (WO-111).
            return settings.translationTarget.map { TranslationTarget.chordCaption(keys: chord, into: $0.localizedName()) } ?? chord
        default:
            return key + " + " + settings.commandChord.keyCap
        }
    }

    /// The setting the switch is: the same property its row binds; none for Dictate and Ask. The panel's too (WO-106).
    private func binding(_ mode: HomeMode) -> Binding<Bool>? {
        mode.setting(settings)
    }

    /// Where the tile lands (the settings index's titles).
    private func anchor(_ mode: HomeMode) -> SettingsAnchor {
        HomeMode.anchor(mode)
    }
}

extension HomeMode {
    /// Where a mode's tile lands (the settings index's titles): on the mode's own page in Keys & modes (WO-194), whose section
    /// is the name the tile shows; Live preview's is a row in Recording & text's While recording (WO-169).
    static func anchor(_ mode: HomeMode) -> SettingsAnchor {
        switch mode {
        case .dictate, .ask, .editSelection, .translate:
            return SettingsAnchor(page: .keys, section: mode.title)
        case .livePreview:
            return SettingsAnchor(page: .recording, section: L("录音时", "While recording"), row: mode.title)
        case .learnStyle:
            return SettingsAnchor(page: .style, section: L("写作风格", "Writing style"),
                                  row: L("学习我的写作风格", "Learn my writing style"))
        }
    }
}

/// Before the first dictation, a box to try the key in, right on Home: click in it, hold the key and speak, and the
/// words land here. What's typed or said in it lives only as long as the page. The page's hero until then: the
/// onboarding's amber wash over its top, and the brand mark before its title showing what the key is doing.
private struct TryItCard: View {
    /// The shortcut's name, for the hint inside the empty box.
    let hotkey: String
    /// The session whose state the mark shows; nil keeps it at rest.
    let controller: SessionController?
    @State private var text = ""
    @State private var offeredFocus = false
    @FocusState private var focused: Bool
    @Environment(\.controlActiveState) private var activeState
    @Environment(\.colorScheme) private var colorScheme

    var body: some View {
        let field = RoundedRectangle(cornerRadius: Radius.control, style: .continuous)
        HomeCard {
            VStack(alignment: .leading, spacing: Space.m) {
                HStack(alignment: .center, spacing: Space.s) {
                    if let controller {
                        LiveTryItMark(controller: controller)
                    } else {
                        TryItMark(state: .idle)
                    }
                    Text(L("在这里试试", "Try it here"))
                        .textStyle(.headline)
                        .accessibilityAddTraits(.isHeader)
                    Spacer(minLength: Space.s)
                    Text(L("这里的内容不会保存", "Nothing here is saved"))
                        .textStyle(.caption)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(1)
                        .minimumScaleFactor(0.8)
                }
                ZStack(alignment: .topLeading) {
                    // No scroller: a mouse user's always-visible one drew an empty track in the empty box. Text longer
                    // than the box still scrolls with the wheel or trackpad, and with the caret.
                    TextEditor(text: $text)
                        .textStyle(.reading)
                        .scrollContentBackground(.hidden)
                        .scrollIndicators(.never)
                        .focused($focused)
                        .padding(Space.s)
                        .accessibilityLabel(L("在这里试试", "Try it here"))
                    if text.isEmpty {
                        // The text view sets its first character 5 pt in from its edge (the line fragment padding).
                        Text(L("点这里，按住 \(hotkey) 说一句话", "Click here, hold \(hotkey) and say something"))
                            .textStyle(.reading)
                            .foregroundStyle(.tertiary)
                            .padding(.leading, Space.s + 5) // spacing-exempt: lines up with the text view's first character, 5 pt in (its line fragment padding)
                            .padding(.top, Space.s)
                            .allowsHitTesting(false)
                            .accessibilityHidden(true)
                    }
                }
                .frame(height: 120)
                .background(field.fill(Color(nsColor: .textBackgroundColor)))
                // The text-field look: a 1 pt hairline at rest; focused, a 1.5 pt ink ring at 35 % and a 3 pt halo of ink
                // at 8 % outside it, an invitation rather than the grey border that read as disabled.
                .overlay(field.strokeBorder(focused ? Brand.ink.opacity(0.35) : Color.primary.opacity(0.10),
                                            lineWidth: focused ? 1.5 : 1))
                .background {
                    if focused {
                        RoundedRectangle(cornerRadius: Radius.control + 3, style: .continuous)
                            .fill(Brand.ink.opacity(0.08))
                            .padding(-3) // spacing-exempt: the halo's 3 pt stroke, just outside the field
                    }
                }
                .animation(Motion.quick, value: focused)
            }
            .padding(Space.l)
            .frame(maxWidth: .infinity, alignment: .leading)
            // The onboarding's wash: the voice colour at 7 % (6 % in Dark), fading to clear over the card's top 120 pt.
            .background(alignment: .top) {
                LinearGradient(colors: [Brand.voiceFill.opacity(colorScheme == .dark ? 0.06 : 0.07), Brand.voiceFill.opacity(0)],
                               startPoint: .top, endPoint: .bottom)
                    .frame(height: 120)
                    .accessibilityHidden(true)
            }
            .clipShape(RoundedRectangle(cornerRadius: HomeLook.cardRadius, style: .continuous))
        }
        // Ready to speak into as Home first appears, but only in a window the user is working in: focus is never taken
        // from another app.
        .onAppear(perform: focusIfKey)
        .onChange(of: activeState) { focusIfKey() }
    }

    private func focusIfKey() {
        guard !offeredFocus, activeState == .key else { return }
        offeredFocus = true
        focused = true
    }
}

/// The Try-it card's mark, following the session as it changes.
private struct LiveTryItMark: View {
    @ObservedObject var controller: SessionController

    var body: some View {
        TryItMark(state: controller.state)
    }
}

/// The brand mark (`VoiceBars`, 24 pt) in a 32 pt neutral circle, as the menu-bar panel's status mark draws it but
/// without its ring: ink at rest; the bars amber and breathing while a dictation is recording; the caret crimson while
/// it's processed. With Reduce Motion nothing moves.
private struct TryItMark: View {
    let state: SessionController.State

    var body: some View {
        // A fresh view per state, so the breathing starts (and stops) with the recording.
        Group {
            switch state {
            case .idle: Face(bars: Brand.ink, caret: Brand.ink, breathing: false)
            case .recording: Face(bars: Brand.voiceFill, caret: Brand.ink, breathing: true)
            case .processing: Face(bars: Brand.ink, caret: Brand.caret, breathing: false)
            }
        }
        .frame(width: Space.xxl, height: Space.xxl)
        .accessibilityHidden(true)
    }

    private struct Face: View {
        let bars: Color
        let caret: Color
        let breathing: Bool
        @State private var dimmed = false

        var body: some View {
            ZStack {
                Circle().fill(Color.primary.opacity(0.07))
                VoiceBars(size: IconSize.hero, barColor: bars, caretColor: caret)
                    .opacity(breathing && dimmed ? 0.55 : 1)
            }
            .onAppear {
                guard breathing, !Motion.reduced else { return }
                withAnimation(Motion.standard.repeatForever(autoreverses: true)) { dimmed = true }
            }
        }
    }
}

/// What the dictation key does: hold it, tap it, and Esc. As three rows (the onboarding ends on this card), or as three
/// columns side by side (Home's first run).
struct DictationTips: View {
    enum Layout {
        case rows
        case columns
    }

    var layout: Layout = .rows

    /// The columns' titles as measured, by index: each title stands as tall as the tallest, so a title that wraps to two
    /// lines (a narrow window, a long language) doesn't drop its caption below the others' (WO-54).
    @State private var titleHeights: [Int: CGFloat] = [:]
    /// The card's width as laid out, for `columnsFit`.
    @State private var width: CGFloat = 0

    private struct Tip {
        let symbol: String
        /// The outline symbol, for the columns.
        let outline: String
        let title: String
        let subtitle: String
    }

    private var tips: [Tip] {
        [
            Tip(symbol: "mic.fill", outline: "mic", title: L("按住说话", "Hold to talk"),
                subtitle: L("按住快捷键说话，松开后自动整理并插入到光标处",
                            "Hold the shortcut while you speak; release to clean up and insert")),
            Tip(symbol: "hand.tap.fill", outline: "hand.tap", title: L("轻点一下：免手持", "Tap once: hands-free"),
                subtitle: L("适合长段口述，说完再按一次结束", "For long dictation — press again when done")),
            Tip(symbol: "escape", outline: "escape", title: L("Esc 取消", "Esc to cancel"),
                subtitle: L("录音或处理过程中随时取消", "Cancel any time while recording or processing")),
        ]
    }

    var body: some View {
        switch layout {
        case .rows:
            Card {
                ForEach(Array(tips.enumerated()), id: \.offset) { index, tip in
                    if index > 0 { CardDivider(inset: 50) }
                    CardRow(icon: tip.symbol, title: tip.title, subtitle: tip.subtitle) { EmptyView() }
                }
            }
        case .columns:
            HomeCard {
                Group {
                    if self.columnsFit {
                        self.columns
                    } else {
                        self.stacked
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { self.width = $0 }
            }
        }
    }

    /// Whether the three tips stand side by side: each column keeps `RowFit.columnMin` for its text after its padding
    /// and the hairlines (3.17.0: at the minimum, a German line four lines deep in a 130-wide column). Where they don't,
    /// they stack. The same rule as Windows' `TipsPanel`. Not yet measured, side by side.
    private var columnsFit: Bool {
        RowFit.columnsFit(width: Double(self.width), count: self.tips.count, inset: Double(Space.l), divider: 1)
    }

    /// Side by side, divided by hairlines; the titles as tall as the tallest, so the lines start level (WO-54).
    private var columns: some View {
        HStack(alignment: .top, spacing: 0) {
            ForEach(Array(self.tips.enumerated()), id: \.offset) { index, tip in
                if index > 0 {
                    Rectangle()
                        .fill(Theme.hairline)
                        .frame(width: 1)
                        .frame(maxHeight: .infinity)
                        .padding(.vertical, Space.l)
                }
                self.tipView(tip, index: index, level: true)
                    .padding(Space.l)
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            }
        }
        .fixedSize(horizontal: false, vertical: true)
    }

    /// One under another, the full width, between hairlines (as Windows' `TipsPanel` stacks them).
    private var stacked: some View {
        VStack(alignment: .leading, spacing: 0) {
            ForEach(Array(self.tips.enumerated()), id: \.offset) { index, tip in
                if index > 0 {
                    Rectangle()
                        .fill(Theme.hairline)
                        .frame(height: 1)
                        .padding(.vertical, Space.m)
                        .padding(.horizontal, Space.l)
                }
                self.tipView(tip, index: index, level: false)
                    .padding(.horizontal, Space.l)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
        .padding(.vertical, Space.l)
    }

    /// A tip: the outline icon in ink, the title and the line under it. `level`: the title as tall as the tallest
    /// (side by side).
    private func tipView(_ tip: Tip, index: Int, level: Bool) -> some View {
        VStack(alignment: .leading, spacing: Space.s) {
            Image(systemName: tip.outline)
                .font(.icon(IconSize.large))
                .foregroundStyle(Brand.ink)
                .frame(height: IconSize.hero, alignment: .leading)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(tip.title)
                    .textStyle(.headline)
                    .fixedSize(horizontal: false, vertical: true)
                    .onGeometryChange(for: CGFloat.self) { $0.size.height } action: { self.titleHeights[index] = $0 }
                    .frame(minHeight: level ? (self.titleHeights.values.max() ?? 0) : 0, alignment: .topLeading)
                Text(tip.subtitle)
                    .textStyle(.caption)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .accessibilityElement(children: .combine)
    }
}

/// Home's own look: the settings cards' radius (round 9).
private enum HomeLook {
    static let cardRadius: CGFloat = Theme.cardRadius
}

/// A card on Home: the raised settings card (round 9: `surface.card` with a hairline and, in Light, `shadow.card`, on the
/// canvas).
private struct HomeCard<Content: View>: View {
    @ViewBuilder var content: Content

    var body: some View {
        Card { content }
    }
}

/// The last 30 days as bars, one a day ending today, scaled to the busiest of them, as Screen Time draws a week: a day
/// with words in the heatmap's middle amber (`heat2`), today in full amber (its top shade), a day without a 2 pt stub so
/// the baseline reads, and a dashed line at the average of the days with words. No numbers on the chart; "Last 30 days"
/// under it. The numbers are written here rather than as design tokens (WO-16): 72 pt tall in a column of 320 to 560 pt
/// (round 9's stage band; round 9b lets it take the room the hero figure leaves), 3 pt gaps, bars at most 16 pt wide
/// with a 1.5 pt radius.
private struct TrendChart: View {
    /// Words per day, oldest first; the last is today.
    let words: [Int]

    static let days = 30
    /// The chart's least column in the stage band, beside the figure.
    static let width: CGFloat = 320
    /// The widest it grows, beside the figure in a wide band or under it in a narrow one.
    static let maxWidth: CGFloat = 560
    private static let height: CGFloat = 72
    private static let gap: CGFloat = 3
    private static let maxBar: CGFloat = 16
    private static let radius: CGFloat = 1.5
    private static let stub: CGFloat = 2

    var body: some View {
        VStack(alignment: .trailing, spacing: Space.xs) {
            GeometryReader { proxy in
                bars(width: proxy.size.width)
            }
            .frame(height: Self.height)
            Text(L("最近 30 天", "Last 30 days"))
                .textStyle(.caption)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
        }
        // One element for VoiceOver, as the heatmap speaks its summary.
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(summary)
    }

    /// "Last 30 days: 18,240 words, 412 today".
    private var summary: String {
        let total = UsageFormat.count(words.reduce(0, +))
        let today = UsageFormat.count(words.last ?? 0)
        return L("最近 30 天：\(total) 字，今天 \(today) 字", "Last 30 days: \(total) words, \(today) today")
    }

    /// The bars, each (width − 29 × 3) / 30 wide up to 16 pt and then set against the trailing edge, with the average
    /// line across them.
    private func bars(width: CGFloat) -> some View {
        let count = max(1, words.count)
        let bar = max(1, min(Self.maxBar, (width - Self.gap * CGFloat(count - 1)) / CGFloat(count)))
        let span = bar * CGFloat(count) + Self.gap * CGFloat(count - 1)
        let busiest = max(1, words.max() ?? 0)
        let active = words.filter { $0 > 0 }
        let average = active.isEmpty ? 0 : CGFloat(active.reduce(0, +)) / CGFloat(active.count)
        let averageHeight = Self.height * average / CGFloat(busiest)
        return ZStack(alignment: .bottomTrailing) {
            HStack(alignment: .bottom, spacing: Self.gap) {
                ForEach(Array(words.enumerated()), id: \.offset) { index, value in
                    RoundedRectangle(cornerRadius: Self.radius, style: .continuous)
                        .fill(Self.fill(value, today: index == words.count - 1))
                        .frame(width: bar, height: Self.barHeight(value, busiest: busiest))
                }
            }
            if average > 0 {
                AverageLine()
                    .stroke(Color.secondary.opacity(0.5), style: StrokeStyle(lineWidth: 1, dash: [3, 3]))
                    .frame(width: span, height: 1)
                    .offset(y: 0.5 - averageHeight)
            }
        }
        .frame(width: max(0, width), height: Self.height, alignment: .bottomTrailing)
    }

    private static func barHeight(_ words: Int, busiest: Int) -> CGFloat {
        words > 0 ? max(stub, (height * CGFloat(words) / CGFloat(busiest)).rounded()) : stub
    }

    private static func fill(_ words: Int, today: Bool) -> Color {
        if words <= 0 { return Color(nsColor: .quaternarySystemFill) }
        return today ? Brand.voiceFill : Brand.heat2
    }

    /// A horizontal line through the middle of its frame.
    private struct AverageLine: Shape {
        func path(in rect: CGRect) -> Path {
            var path = Path()
            path.move(to: CGPoint(x: rect.minX, y: rect.midY))
            path.addLine(to: CGPoint(x: rect.maxX, y: rect.midY))
            return path
        }
    }
}

/// The last few dictations (round 10: under the activity grid, which the default window shows first), a line each: the text,
/// then when it was said and how long it took. A click copies one; History has the rest.
private struct RecentDictations: View {
    @ObservedObject var history: HistoryStore
    @ObservedObject var navigation: SettingsNavigation
    @State private var copiedID: String?

    static let rows = 5

    var body: some View {
        let records = Array(history.records.lazy.filter { !$0.outputText.isEmpty }.prefix(Self.rows))
        if !records.isEmpty {
            SectionCard(title: L("最近", "Recent")) {
                Button { navigation.page = .history } label: {
                    HStack(spacing: Space.xs) {
                        Text(SettingsPage.history.title).textStyle(.body)
                        Image(systemName: "chevron.right").font(.icon(IconSize.small, weight: .semibold))
                    }
                    .foregroundStyle(Sheet.secondary)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
            } content: {
                ForEach(Array(records.enumerated()), id: \.element.id) { index, record in
                    if index > 0 {
                        // Inset on both sides, as the rows' text is (WO-39).
                        Rectangle().fill(Theme.hairline).frame(height: 1).padding(.horizontal, Space.l)
                    }
                    Button { copy(record) } label: {
                        RecentDictationRow(record: record, copied: copiedID == record.id)
                    }
                    .buttonStyle(HoverButtonStyle(cornerRadius: 0))
                    .help(L("点击复制", "Click to copy"))
                }
                Color.clear.frame(height: Space.s) // room under the last row, clear of the 12 pt corners
            }
            .clipShape(RoundedRectangle(cornerRadius: HomeLook.cardRadius, style: .continuous))
        }
    }

    private func copy(_ record: DictationRecord) {
        TextInserter.copyToClipboard(record.outputText)
        copiedID = record.id
        // One feedback timing everywhere (WO-20): the check holds as long as History's "Copied".
        DispatchQueue.main.asyncAfter(deadline: .now() + Motion.feedback) {
            if copiedID == record.id { copiedID = nil }
        }
    }
}

/// One row, 44 tall: the text in `body`; at the end when it was said and how long it took in `caption`, which the copy
/// glyph replaces under the pointer and turns into a check once copied.
private struct RecentDictationRow: View {
    let record: DictationRecord
    let copied: Bool
    @State private var hovering = false

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.s) {
            Text(record.outputText.asListLine)
                .textStyle(.body)
                .foregroundStyle(.primary)
                .lineLimit(1)
                .truncationMode(.tail)
                // A dictation's start: meant to be cut (WO-72).
                .fitProbe(record.outputText.asListLine, .body, expected: true)
                .frame(maxWidth: .infinity, alignment: .leading)
            ZStack(alignment: .trailing) {
                Text("\(record.date.shortStamp) · \(record.duration.durationLabel)")
                    .textStyle(.caption, numeric: true)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
                    .fixedSize()
                    .opacity(copied || hovering ? 0 : 1)
                Label(copied ? L("已复制", "Copied") : L("复制", "Copy"), systemImage: copied ? "checkmark" : "doc.on.doc")
                    .labelStyle(.titleAndIcon)
                    .textStyle(.caption)
                    .foregroundStyle(copied ? Color.green : Sheet.secondary)
                    .lineLimit(1)
                    .fixedSize()
                    .opacity(copied || hovering ? 1 : 0)
                    .accessibilityHidden(true)
            }
            .animation(Motion.reduced ? nil : Motion.quick, value: copied || hovering)
        }
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.m)
        .frame(maxWidth: .infinity, minHeight: Self.height, alignment: .leading)
        .onHover { hovering = $0 }
    }

    static let height: CGFloat = 44
}

/// The Spend card (WO-33): a list of three rows evenly spaced down the card, Today, This month and All time, hairlines
/// between them, so the card has no hole whatever its height. The month is the one emphasised: its amount in `title2`,
/// under it how it splits between speech and clean-up as a thin two-colour bar with a one-line legend, or the monthly
/// limit's bar while one is set (the legend stays). Today's and all time's split are on their rows' tooltips. Every
/// figure the card showed is still here.
private struct SpendSummary: View {
    let today: UsageTotals
    let month: UsageTotals
    let all: UsageTotals
    /// The monthly spending limit, while one is set.
    let limit: Double?

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            SpendRow(title: L("今天", "Today"), totals: today)
            rowGap
            MonthSpend(totals: month, limit: limit)
            rowGap
            SpendRow(title: L("累计", "All time"), totals: all)
        }
        .padding(.horizontal, Space.l)
        .padding(.top, Space.xs)
        .padding(.bottom, Space.l)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }

    /// The room between two rows, a hairline in its middle: the rows share whatever height the card has (as tall as
    /// the activity grid beside it), at least 8 pt apart.
    private var rowGap: some View {
        VStack(spacing: 0) {
            Spacer(minLength: Space.xs)
            Rectangle().fill(Theme.hairline).frame(height: 1)
            Spacer(minLength: Space.xs)
        }
        .accessibilityHidden(true)
    }
}

/// The two colours of the month's split: speech in the voice colour, clean-up in ink at half strength.
private enum SpendSplit {
    static let speech = Brand.voiceFill
    static let cleanup = Brand.ink.opacity(0.5)

    /// "Speech $2.12 · Clean-up $2.55": what the two steps cost of `totals`.
    static func text(_ totals: UsageTotals) -> String {
        L("转写 \(UsageFormat.spend(totals.transcriptionCost)) · 整理 \(UsageFormat.spend(totals.cleanupCost))",
          "Speech \(UsageFormat.spend(totals.transcriptionCost)) · Clean-up \(UsageFormat.spend(totals.cleanupCost))")
    }
}

/// Today's or all time's row: the label in the secondary colour, the amount at the end, the split on a tooltip.
private struct SpendRow: View {
    let title: String
    let totals: UsageTotals

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.s) {
            Text(title)
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .minimumScaleFactor(0.8)
            Spacer(minLength: 0)
            Text(UsageFormat.spend(totals.cost))
                .textStyle(.body, numeric: true)
                .lineLimit(1)
                .fixedSize()
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .contentShape(Rectangle())
        .help(totals.cost > 0 ? SpendSplit.text(totals) : "")
        .accessibilityElement(children: .combine)
    }
}

/// This month's row, the emphasised one: label and amount, then the limit's bar while a limit is set or else the
/// split as a bar, and the split's legend.
private struct MonthSpend: View {
    let totals: UsageTotals
    /// The monthly spending limit: how much of it is spent, as a bar.
    let limit: Double?

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            // Label and amount on one line when both fit whole; in a narrow card (the window at its minimum, a long
            // label such as "В этом месяце") the amount goes under the label instead of either being cut or shrunk.
            ViewThatFits(in: .horizontal) {
                HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                    label.fixedSize()
                    Spacer(minLength: 0)
                    amount.fixedSize()
                }
                VStack(alignment: .leading, spacing: 0) {
                    label.fixedSize(horizontal: false, vertical: true)
                    amount
                }
            }
            .accessibilityElement(children: .combine)
            if let limit {
                LimitBar(spent: totals.cost, limit: limit)
            } else if totals.cost > 0 {
                SplitBar(totals: totals)
            }
            if totals.cost > 0 { SplitLegend(totals: totals) }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private var label: some View {
        Text(L("本月", "This month")).textStyle(.body).foregroundStyle(Sheet.secondary)
    }

    /// Never below 0.8 of its size: an amount too long even for a line of its own (a five-figure total) shrinks a
    /// little rather than being cut.
    private var amount: some View {
        Text(UsageFormat.spend(totals.cost))
            .textStyle(.title2, numeric: true)
            .lineLimit(1)
            .minimumScaleFactor(0.8)
    }
}

/// The month's split as one thin bar, 4 pt tall: speech's share in the voice colour, clean-up's in ink, 2 pt apart.
private struct SplitBar: View {
    let totals: UsageTotals

    var body: some View {
        GeometryReader { proxy in
            let speech = max(0, totals.transcriptionCost)
            let cleanup = max(0, totals.cleanupCost)
            let gap: CGFloat = speech > 0 && cleanup > 0 ? 2 : 0
            let share = speech + cleanup > 0 ? CGFloat(speech / (speech + cleanup)) : 0
            HStack(spacing: gap) {
                Capsule().fill(SpendSplit.speech)
                    .frame(width: max(0, (proxy.size.width - gap) * share))
                Capsule().fill(SpendSplit.cleanup)
            }
        }
        .frame(height: 4)
        .accessibilityHidden(true)
    }
}

/// The split bar's legend: a dot in each colour before what that step cost, on one line, or one under the other
/// where the card is too narrow for both.
private struct SplitLegend: View {
    let totals: UsageTotals

    var body: some View {
        ViewThatFits(in: .horizontal) {
            HStack(spacing: Space.m) {
                speech
                cleanup
            }
            VStack(alignment: .leading, spacing: 2) {
                speech
                cleanup
            }
        }
    }

    private var speech: some View {
        item(SpendSplit.speech, L("转写", "Speech"), totals.transcriptionCost)
    }

    private var cleanup: some View {
        item(SpendSplit.cleanup, L("整理", "Clean-up"), totals.cleanupCost)
    }

    private func item(_ color: Color, _ title: String, _ cost: Double) -> some View {
        HStack(spacing: Space.xs) {
            Circle().fill(color).frame(width: 6, height: 6).accessibilityHidden(true)
            Text(title + " " + UsageFormat.spend(cost))
                .textStyle(.caption, numeric: true)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .fixedSize()
        }
        .accessibilityElement(children: .combine)
    }
}

/// This month's spend against the monthly limit: a bar in ink that turns orange at the reminder's share and red at the
/// limit (attention colours, not the brand's), and how much of the limit that is. The menu-bar panel shows the same.
struct LimitBar: View {
    let spent: Double
    let limit: Double

    var body: some View {
        let level = SpendLimit.level(spent: spent, limit: limit)
        let percent = SpendLimit.percent(spent: spent, limit: limit)
        let cap = UsageFormat.money(limit)
        VStack(alignment: .leading, spacing: Space.xs) {
            ProgressView(value: SpendLimit.progress(spent: spent, limit: limit))
                .progressViewStyle(.linear)
                .controlSize(.small)
                .tint(level == .reached ? Color.red : level == .warning ? Color.orange : Brand.ink)
            Text(L("上限 \(cap) 的 \(percent)%", "\(percent)% of your \(cap) limit"))
                .textStyle(.caption)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .minimumScaleFactor(0.8)
        }
        .accessibilityElement(children: .combine)
    }
}

/// A card that opens on its own title (with a "?", a caption after it, and something at the trailing end such as a
/// link), then its content, stretching to the height it's given.
private struct SectionCard<Trailing: View, Content: View>: View {
    let title: String
    var help: String? = nil
    /// A line in `caption` after the title, such as what the empty activity grid is for.
    var caption: String? = nil
    @ViewBuilder var trailing: Trailing
    @ViewBuilder var content: Content

    var body: some View {
        HomeCard {
            VStack(alignment: .leading, spacing: 0) {
                HStack(alignment: .firstTextBaseline, spacing: Space.xs) {
                    Text(title)
                        .textStyle(.headline)
                        .lineLimit(1)
                        .layoutPriority(1)
                        .accessibilityAddTraits(.isHeader)
                    if let help { HelpTip(text: help, topic: title) }
                    if let caption {
                        Text(caption)
                            .textStyle(.caption)
                            .foregroundStyle(Sheet.secondary)
                            .fixedSize(horizontal: false, vertical: true)
                            .padding(.leading, Space.xs)
                    }
                    Spacer(minLength: Space.s)
                    trailing
                }
                .padding(.horizontal, Space.l)
                .padding(.top, Space.l)
                .padding(.bottom, Space.s)
                content
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        }
    }
}

extension SectionCard where Trailing == EmptyView {
    init(title: String, help: String? = nil, caption: String? = nil, @ViewBuilder content: () -> Content) {
        self.init(title: title, help: help, caption: caption, trailing: { EmptyView() }, content: content)
    }
}

/// GitHub-style grid of the last weeks: one column per week, one square per day, shaded in amber (the voice colour) by
/// how much was dictated, today's square ringed in crimson (the caret: "you are here"). The card's height chooses the
/// square and its width the weeks, up to a year, so the grid fills the card (WO-139, WO-172, `RowFit.activityGrid`), at
/// the top of the room it's given.
struct ActivityHeatmap: View {
    let ledger: UsageLedger
    let today: CalendarDay
    /// The square under the pointer, whose day is shown in a bubble right away (tooltips take a second and are
    /// easy to miss on squares this small).
    @State private var hovered: Spot?
    /// The width the grid has, weekday labels included.
    @State private var width: CGFloat = 0
    /// The height the card gives the grid, the month row included (WO-139); 0 until it's measured.
    @State private var height: CGFloat = 0
    /// Whether the pointer is over the grid, which shows its "?".
    @State private var pointerInside = false

    private struct Spot: Equatable {
        let week: Int
        let day: Int
    }

    /// The grid's sizes (`RowFit`'s, shared with Windows): the gap and the least square, which the legend uses too.
    enum Metrics {
        static let gap = CGFloat(RowFit.activityGap)
        static let minCell = CGFloat(RowFit.activityMinCell)
    }

    private var gap: CGFloat { Metrics.gap }
    /// The weekday labels' column, the gap after it included.
    private let labelWidth = CGFloat(RowFit.activityLabelWidth)
    private let monthRow: CGFloat = Space.l

    var body: some View {
        // WO-172: the height chooses the square (11 to 18), then as many weeks as fit the width, 4 to 53, and the square
        // is stretched, not rounded, so the grid reaches the card's trailing edge (round 9b) within the height.
        let metrics = RowFit.activityGrid(width: Double(width), height: Double(height), monthRow: Double(monthRow))
        let cell = CGFloat(metrics.cell)
        // What it asks for: its squares as the width gives them, at most 14 (3.19.0's), so stacked under the figures it's
        // as it was, and beside them it never makes the row taller than it was; the figures' height may give it more.
        let ideal = CGFloat(RowFit.activityIdealHeight(width: Double(width), monthRow: Double(monthRow)))
        let firstWeekday = Calendar.current.firstWeekday - 1
        let columns = ledger.heatmap(today: today, weeks: metrics.weeks, firstWeekday: firstWeekday)
        let labels = DayLabels(AppLanguage.resolved)
        let summary = Self.summary(ActivitySummary(columns))
        VStack(alignment: .leading, spacing: Space.s) {
            // minWidth 0: the grid never widens its frame, so the width measured below is the card's, not the grid's.
            // Without it a narrower window kept the old count of weeks, which overflowed the card and pushed the
            // newest weeks out of sight on the right. Clipped, so the one frame before the recount stays in the card.
            grid(columns, cell: cell, firstWeekday: firstWeekday, labels: labels)
                .frame(minWidth: 0, maxWidth: .infinity, alignment: .leading)
                .frame(height: monthRow + 7 * cell + 6 * gap, alignment: .top)
                .clipped()
                .overlay(alignment: .topLeading) {
                    if let hovered, columns.indices.contains(hovered.week) {
                        bubble(for: columns[hovered.week][hovered.day], at: hovered, cell: cell, labels: labels)
                    }
                }
                .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { width = $0 }
                // One element for VoiceOver, the summary, instead of an unlabelled square per day.
                .accessibilityElement(children: .ignore)
                .accessibilityLabel(summary)
                // The same summary for the keyboard, the grid itself can't take focus: a "?" in the grid's empty
                // top-leading corner, over the weekday labels, shown while the pointer is over the grid like a row's.
                // The legend is in the card's header (`ActivityLegend`).
                .overlay(alignment: .topLeading) {
                    HelpTip(text: summary, topic: L("活跃度", "Activity"), revealed: pointerInside)
                        .frame(height: monthRow - gap)
                }
        }
        // The room the card gives it, the grid at its top (WO-139): measured for the next layout's square.
        .frame(minHeight: ideal, idealHeight: ideal, maxHeight: .infinity, alignment: .top)
        .onGeometryChange(for: CGFloat.self) { $0.size.height } action: { height = $0 }
        .onHover { pointerInside = $0 }
    }

    /// "Activity, last 22 weeks: 141 dictations on 63 days; most on Tuesday": what the grid shows, for VoiceOver and
    /// the "?" (`ActivitySummary`).
    static func summary(_ summary: ActivitySummary) -> String {
        let weeks = UsageFormat.count(summary.weeks)
        let total = UsageFormat.count(summary.dictations)
        let days = UsageFormat.count(summary.days)
        var text: String
        if summary.dictations == 0 {
            text = L("活跃度，最近 \(weeks) 周：还没有听写", "Activity, last \(weeks) weeks: no dictations yet")
        } else if summary.dictations == 1 {
            text = L("活跃度，最近 \(weeks) 周：1 天，1 次听写", "Activity, last \(weeks) weeks: 1 dictation on 1 day")
        } else if summary.days == 1 {
            text = L("活跃度，最近 \(weeks) 周：1 天，\(total) 次听写", "Activity, last \(weeks) weeks: \(total) dictations on 1 day")
        } else {
            text = L("活跃度，最近 \(weeks) 周：\(days) 天，\(total) 次听写",
                     "Activity, last \(weeks) weeks: \(total) dictations on \(days) days")
        }
        if let weekday = summary.busiestWeekday {
            let formatter = DateFormatter()
            formatter.calendar = Calendar(identifier: .gregorian)
            formatter.locale = AppLanguage.resolved.locale
            let name = formatter.standaloneWeekdaySymbols[weekday]
            text += L("；\(name)最多", "; most on \(name)")
        }
        return text
    }

    private func grid(_ columns: [[HeatmapCell]], cell: CGFloat, firstWeekday: Int, labels: DayLabels) -> some View {
        let months = monthLabels(columns, labels: labels)
        return HStack(alignment: .top, spacing: gap) {
            VStack(alignment: .leading, spacing: gap) {
                Color.clear.frame(height: monthRow - gap)
                ForEach(0..<7) { row in
                    Text(row % 2 == 1 ? labels.weekday((firstWeekday + row) % 7) : "")
                        .textStyle(.caption)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(1)
                        .fixedSize()
                        .frame(height: cell)
                }
            }
            .frame(width: labelWidth - gap, alignment: .leading)
            ForEach(columns.indices, id: \.self) { week in
                VStack(alignment: .leading, spacing: gap) {
                    Text(months[week] ?? "")
                        .textStyle(.caption)
                        .foregroundStyle(Sheet.secondary)
                        .fixedSize()
                        .frame(width: cell, height: monthRow - gap, alignment: .topLeading)
                    ForEach(0..<7) { day in
                        let item = columns[week][day]
                        RoundedRectangle(cornerRadius: cell / 4)
                            .fill(item.isFuture ? Color.clear : Self.shade(item.level))
                            // Today: a 1.5 pt crimson ring inside the square, whatever its shade.
                            .overlay {
                                if item.date == today {
                                    RoundedRectangle(cornerRadius: cell / 4).strokeBorder(Brand.caret, lineWidth: 1.5)
                                }
                            }
                            .frame(width: cell, height: cell)
                            .onHover { inside in
                                let spot = Spot(week: week, day: day)
                                if inside, !item.isFuture { hovered = spot } else if hovered == spot { hovered = nil }
                            }
                    }
                }
            }
        }
    }

    /// The hovered day's date, dictations and words, above the square (below it in the top rows).
    private func bubble(for item: HeatmapCell, at spot: Spot, cell: CGFloat, labels: DayLabels) -> some View {
        let x = labelWidth + CGFloat(spot.week) * (cell + gap) + cell / 2
        let y = monthRow + CGFloat(spot.day) * (cell + gap) + cell / 2
        let shape = RoundedRectangle(cornerRadius: Radius.control, style: .continuous)
        return Text(Self.tooltip(item, labels: labels))
            .font(TextStyle.caption.font().weight(.medium)) // a weight variant of caption, never another size
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.xs)
            .background(shape.fill(.regularMaterial))
            .overlay(shape.strokeBorder(Color.primary.opacity(0.1)))
            .shadow(color: .black.opacity(0.15), radius: 4, y: 1)
            .fixedSize()
            .position(x: min(max(x, 95), max(95, width - 95)), y: spot.day < 3 ? y + 22 : y - 22)
            .allowsHitTesting(false)
    }

    /// Month names above the first week that starts in that month, the current month's too once it has two columns
    /// (WO-39: data ran to Dec 13 under a last label of "Nov").
    private func monthLabels(_ columns: [[HeatmapCell]], labels names: DayLabels) -> [Int: String] {
        var labels: [Int: String] = [:]
        var lastMonth = -1
        for (week, column) in columns.enumerated() {
            let first = column[0].date
            guard first.month != lastMonth, week <= columns.count - 2 else { continue }
            if lastMonth != -1 || first.day <= 7 { labels[week] = names.month(first.month) }
            lastMonth = first.month
        }
        return labels
    }

    /// Empty days a faint neutral, busier days the amber ramp (`heat1`…`heat3`, opaque so they stay amber in Dark mode)
    /// up to the voice colour itself. The legend draws the same five.
    static func shade(_ level: Int) -> Color {
        switch level {
        case 0: return Color.primary.opacity(0.07)
        case 1: return Brand.heat1
        case 2: return Brand.heat2
        case 3: return Brand.heat3
        default: return Brand.voiceFill
        }
    }

    static func tooltip(_ item: HeatmapCell, labels: DayLabels) -> String {
        let date = labels.date(item.date)
        guard item.dictations > 0 else { return L("\(date)：没有听写", "\(date): no dictation") }
        let words = UsageFormat.count(item.words)
        return item.dictations == 1
            ? L("\(date)：1 次听写 · \(words) 字", "\(date): 1 dictation · \(words) words")
            : L("\(date)：\(item.dictations) 次听写 · \(words) 字", "\(date): \(item.dictations) dictations · \(words) words")
    }
}

/// The activity grid's legend, in its card's header: "Less", the five shades, "More", in squares of the grid's least
/// size.
private struct ActivityLegend: View {
    private let cell = ActivityHeatmap.Metrics.minCell
    private let gap = ActivityHeatmap.Metrics.gap

    var body: some View {
        HStack(spacing: gap) {
            Text(L("少", "Less")).textStyle(.caption).foregroundStyle(Sheet.secondary).padding(.trailing, gap)
            ForEach(0..<5) { level in
                RoundedRectangle(cornerRadius: cell / 4).fill(ActivityHeatmap.shade(level)).frame(width: cell, height: cell)
            }
            Text(L("多", "More")).textStyle(.caption).foregroundStyle(Sheet.secondary).padding(.leading, gap)
        }
        .fixedSize()
        .accessibilityHidden(true)
    }
}

/// Heatmap labels in the UI language: "Sep" / "9月", "Mon" / "周一", "Sep 28" / "9月28日".
struct DayLabels {
    private let formatter = DateFormatter()

    init(_ language: AppLanguage) {
        formatter.calendar = Calendar(identifier: .gregorian)
        formatter.locale = language.locale
        formatter.setLocalizedDateFormatFromTemplate("MMMd")
    }

    func month(_ month: Int) -> String { formatter.shortStandaloneMonthSymbols[month - 1] }

    func weekday(_ weekday: Int) -> String { formatter.shortStandaloneWeekdaySymbols[weekday] }

    func date(_ day: CalendarDay) -> String {
        let noon = DateComponents(year: day.year, month: day.month, day: day.day, hour: 12)
        return formatter.calendar.date(from: noon).map(formatter.string) ?? day.description
    }
}
