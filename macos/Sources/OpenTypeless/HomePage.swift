import SwiftUI
import TypelessCore

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes a TextStyle, symbols an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

/// The first page (4.0, WO-218). In use it opens on the stage: how to dictate, the time dictating saved and the last 30 days.
/// Under it stand the last few dictations beside the activity of the last weeks with the four figures (`HomeColumns`), and
/// at the foot the strip of modes, each with its key, which open in Modes (`ModeStrip`). At the size the window opens at
/// all of it is in sight. Before the first dictation the stage holds the setup checklist, and a box to try the key in, how
/// the key works and the strip follow.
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

        // One page frame with History (WO-39): the same centred column, the same width. In a window wider than History's
        // `HistoryWidth.wideWindow` (WO-106) the column grows to `PageFrame.wideMaxWidth`. Measured as a flag that changes
        // only across the threshold, so a live resize doesn't work out the figures again on every frame (WO-109's lesson).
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
                ModeStrip(settings: settings, navigation: navigation)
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

    /// The page in use: the stage, a notice of requests no price covers, the recent dictations beside the activity, and once
    /// the offer to teach a mode. The strip of modes follows.
    @ViewBuilder
    private func inUse(ledger: UsageLedger, today: CalendarDay, wpm: Int) -> some View {
        let all = ledger.totals()
        // Words per day over the last 30 days, oldest first: the last is today.
        let trend = (0..<TrendChart.days).map { ledger.day(today.adding(days: $0 - (TrendChart.days - 1)))?.words ?? 0 }
        let recent = Array(history.records.lazy.filter { !$0.outputText.isEmpty }.prefix(HomeLayout.recentRows))
        StageBand {
            InUseStage(settings: settings, all: all, wpm: wpm, trend: trend)
        }
        if all.unpriced > 0 {
            Banner(symbol: "exclamationmark.triangle.fill", color: Brand.warning,
                   text: L("有 \(all.unpriced) 次请求的模型没有价格，没有计入花费。",
                           "\(all.unpriced) requests used a model with no price, so they aren't in the spend.")) {
                Button(L("设置价格", "Set prices")) { navigation.page = .ai }.controlSize(.small)
            }
        }
        // With nothing in History (it's off, or was cleared) the activity has the page's width.
        HomeColumns {
            if !recent.isEmpty { RecentCard(records: recent) { self.navigation.page = .history } }
            ActivityCard(settings: settings, ledger: ledger, today: today, wpm: wpm, spendHelp: spendHelp)
        }
        if offersMode(dictations: all.dictations, unpriced: all.unpriced) {
            TeachModeRow { takeUpMode() } close: { settleMode() }
        }
    }

    /// Whether the page offers "Teach a mode" (WO-210, `TeachMode`): never beside its notices, and in the pictures only where
    /// one shows it.
    private func offersMode(dictations: Int, unpriced: Int) -> Bool {
        let settled = UISnapshots.active ? !UISnapshots.teachesMode : settings.teachModeSettled
        let hasNotice = unpriced > 0 || !SetupIssue.current(settings: settings, permissions: permissions).isEmpty
        return TeachMode.isOffered(dictations: dictations, modes: settings.customModes.count, settled: settled, hasNotice: hasNotice)
    }

    /// Taken up: to Modes › Your modes, where the examples and a blank one wait. It isn't offered again.
    private func takeUpMode() {
        settings.teachModeSettled = true
        navigation.land(on: SettingsAnchor(page: .modes, section: HomeMode.sectionTitle, row: L("你的模式", "Your modes")))
    }

    /// Closed: it isn't offered again.
    private func settleMode() {
        withAnimation(Motion.reduced ? nil : Motion.quick) { settings.teachModeSettled = true }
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
    /// Home's column in a wide window (WO-106): at most this wide, centred.
    static let wideMaxWidth: CGFloat = 1200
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

/// Home's stage: the first card, at least 172 tall, with the voice colour's wash from its top-leading corner
/// (`StageWash`).
private struct StageBand<Content: View>: View {
    @ViewBuilder var content: Content

    static var minHeight: CGFloat { 172 }

    var body: some View {
        Card {
            content
                .padding(FeatureCardMetrics.padding)
                .frame(maxWidth: .infinity, minHeight: Self.minHeight, alignment: .topLeading)
                .background { StageWash() }
                .clipShape(RoundedRectangle(cornerRadius: Theme.cardRadius, style: .continuous))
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
            InlineKeys(caps: settings.hotkey.keyCaps)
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

/// The shortcut's keys inside a sentence ("Hold [Fn] and speak"): the keys' names in the line's own font, in a thin
/// outline, like a key in a menu or a manual, not a raised key. Windows: `HomePage.InlineKeys`.
struct InlineKeys: View {
    let caps: [String]

    var body: some View {
        Text(caps.joined(separator: " "))
            .fontWeight(.medium)
            .lineLimit(1)
            .fixedSize()
            .padding(.horizontal, Space.xs + 1) // spacing-exempt: optical inset in a hairline box
            .overlay(RoundedRectangle(cornerRadius: Space.xs, style: .continuous).strokeBorder(Color.primary.opacity(0.25), lineWidth: 1))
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

/// The band in use: the hotkey line, "Time saved" with its "?" over the hero figure; the last 30 days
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

    /// "Time saved" and its "?" (the rule it's counted by, WO-30) over the figure in `hero`.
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
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                if let help { HelpTip(text: help, topic: title) }
            }
            FigureText(value: UsageFormat.duration(all.savedSeconds(wordsPerMinute: Double(wpm))), style: .hero)
                .minimumScaleFactor(0.5)
        }
    }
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

// MARK: - Modes

/// "Teach a mode" (WO-210), once, to someone who dictates and has no mode of their own (`TeachMode`): a quiet row that looks
/// like the modes' tiles, the rest of it opening Modes › Your modes, and ✕ at its end. Windows: `HomePage.TeachRow`.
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
                        Image(systemName: "square.and.pencil")
                            .font(.icon(IconSize.large))
                            .foregroundStyle(Sheet.secondary)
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

extension HomeMode {
    /// Where a mode's tile lands (the settings index's titles): on the mode's own page in Modes (WO-194), whose section
    /// is the name the tile shows; Live preview's is a row in Recording & text's While recording (WO-169).
    static func anchor(_ mode: HomeMode) -> SettingsAnchor {
        switch mode {
        case .dictate, .ask, .editSelection, .translate:
            return SettingsAnchor(page: .modes, section: mode.title)
        case .livePreview:
            return SettingsAnchor(page: .recording, section: L("录音时", "While recording"), row: mode.title)
        case .learnStyle:
            return SettingsAnchor(page: .you, section: L("写作风格", "Writing style"),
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
                // No scroller: a mouse user's always-visible one drew an empty track in the empty box. Text longer
                // than the box still scrolls with the wheel or trackpad, and with the caret.
                TextEditor(text: $text)
                    .textStyle(.reading)
                    .scrollContentBackground(.hidden)
                    .scrollIndicators(.never)
                    .focused($focused)
                    .padding(Space.s)
                    // The text view sets its first character 5 pt in from its edge (the line fragment padding).
                    .modifier(FieldPrompt(prompt: L("点这里，按住 \(hotkey) 说一句话", "Click here, hold \(hotkey) and say something"),
                                          isEmpty: text.isEmpty, alignment: .topLeading,
                                          insets: EdgeInsets(top: Space.s, leading: Space.s + 5, bottom: 0, trailing: Space.s),
                                          style: .reading, wraps: true))
                    .accessibilityLabel(L("在这里试试", "Try it here"))
                    .frame(height: 120)
                    .background(field.fill(Sheet.controlFill))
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
            .clipShape(RoundedRectangle(cornerRadius: Theme.cardRadius, style: .continuous))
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
                .textStyle(.detail)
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
        return today ? Brand.voiceFill : ActivityHeatmap.shade(2)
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

/// The activity of the last weeks: one column per week, one square per day, shaded in amber (the voice colour) by how much
/// was dictated, today's square ringed in ink. The width it's given chooses the weeks, 16 or more, and the squares fill it
/// (`HomeLayout.activity`).
struct ActivityHeatmap: View {
    let ledger: UsageLedger
    let today: CalendarDay
    /// The square under the pointer, whose day is shown in a bubble right away (tooltips take a second and are
    /// easy to miss on squares this small).
    @State private var hovered: Spot?
    /// The width the grid has, weekday labels included; until it's measured, what the card beside Recent gives it.
    @State private var width = CGFloat(HomeLayout.activityWidth) - 2 * Sheet.panelInset
    /// Whether the pointer is over the grid, which shows its "?".
    @State private var pointerInside = false

    private struct Spot: Equatable {
        let week: Int
        let day: Int
    }

    private let gap = CGFloat(HomeLayout.squareGap)
    /// The weekday labels' column, the gap after it included.
    private let labelWidth = CGFloat(HomeLayout.labelWidth)
    private let monthRow: CGFloat = 20

    var body: some View {
        let fit = HomeLayout.activity(width: Double(width))
        let cell = CGFloat(fit.square)
        let firstWeekday = Calendar.current.firstWeekday - 1
        let columns = ledger.heatmap(today: today, weeks: fit.weeks, firstWeekday: firstWeekday)
        let labels = DayLabels(AppLanguage.resolved)
        let summary = Self.summary(ActivitySummary(columns))
        // minWidth 0: the grid never widens its frame, so the width measured below is the card's, not the grid's. Clipped,
        // so the one frame before the recount stays in the card.
        grid(columns, cell: cell, firstWeekday: firstWeekday, labels: labels)
            .frame(minWidth: 0, maxWidth: .infinity, alignment: .leading)
            .frame(height: monthRow + 7 * cell + 6 * gap, alignment: .top)
            .clipped()
            .overlay(alignment: .topLeading) {
                if let hovered, columns.indices.contains(hovered.week) {
                    bubble(for: columns[hovered.week][hovered.day], at: hovered, cell: cell, labels: labels)
                }
            }
            .onGeometryChange(for: CGFloat.self) { $0.size.width } action: { self.width = $0 }
            // One element for VoiceOver, the summary, instead of an unlabelled square per day.
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(summary)
            // The same for the keyboard, since the grid itself can't take focus, and what the shades mean: a "?" in the
            // grid's empty top-leading corner, over the weekday labels, shown while the pointer is over the grid.
            .overlay(alignment: .topLeading) {
                HelpTip(text: summary + "\n" + L("颜色越深，说得越多。", "The stronger the colour, the more you dictated."),
                        topic: L("使用记录", "Activity"), revealed: pointerInside)
                    .frame(height: monthRow - gap)
            }
            .onHover { self.pointerInside = $0 }
    }

    /// "Activity, last 22 weeks: 141 dictations on 63 days; most on Tuesday": what the grid shows, for VoiceOver and
    /// the "?" (`ActivitySummary`).
    static func summary(_ summary: ActivitySummary) -> String {
        let weeks = UsageFormat.count(summary.weeks)
        let total = UsageFormat.count(summary.dictations)
        let days = UsageFormat.count(summary.days)
        var text: String
        if summary.dictations == 0 {
            text = L("使用记录，最近 \(weeks) 周：还没有听写", "Activity, last \(weeks) weeks: no dictations yet")
        } else if summary.dictations == 1 {
            text = L("使用记录，最近 \(weeks) 周：1 天，1 次听写", "Activity, last \(weeks) weeks: 1 dictation on 1 day")
        } else if summary.days == 1 {
            text = L("使用记录，最近 \(weeks) 周：1 天，\(total) 次听写", "Activity, last \(weeks) weeks: \(total) dictations on 1 day")
        } else {
            text = L("使用记录，最近 \(weeks) 周：\(days) 天，\(total) 次听写",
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
                            // Today: a 1.5 pt ring of ink inside the square, whatever its shade.
                            .overlay {
                                if item.date == today {
                                    RoundedRectangle(cornerRadius: cell / 4).strokeBorder(Sheet.primary, lineWidth: 1.5)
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
        // 4.1: a grey ramp in ink, not amber; a wall of orange squares was one of the app's loudest generated tells.
        // Amber stays for the voice itself (today's bar in the 30-day chart, recording).
        case 1: return Brand.ink.opacity(0.14)
        case 2: return Brand.ink.opacity(0.28)
        case 3: return Brand.ink.opacity(0.48)
        default: return Brand.ink.opacity(0.72)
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
