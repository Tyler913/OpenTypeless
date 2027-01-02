import SwiftUI
import TypelessCore

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes a TextStyle, symbols an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

/// The first page. In use it's four parts: the band (`InUseStage`), the one card, with how to dictate, the time dictating
/// saved, the last 30 days drawn as the voice they were, and four figures; Recent, the log of the last dictations, open on the
/// page (`RecentLog`); beside it Activity, a square a day (`ActivityPart`); and Modes, each with the key that starts it (`ModeStrip`). At the size the window opens at all of it is
/// in sight. Before the first dictation it's the same page, waiting (`FirstDayStage`): the card has somewhere to try the key and
/// the setup checklist, and Recent says what will stand there.
struct HomePage: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    /// The dictation session, whose state the bars over the box to try the key in show (breathing while recording, the crimson
    /// caret while processing). Without one they stay at rest.
    var controller: SessionController? = nil
    @ObservedObject var usage = UsageStore.shared
    @ObservedObject var prices = PriceStore.shared
    @ObservedObject var history = HistoryStore.shared
    @ObservedObject private var permissions = PermissionsMonitor.shared
    @ObservedObject private var updater = Updater.shared
    /// Whether the page opened before the first dictation. Its first card then stays while the page is up, so the words of a
    /// first dictation stay where they were said, and all that comes is their row under Recent. The figures wait for the next
    /// visit.
    @State private var openedEmpty: Bool?

    var body: some View {
        let ledger = usage.ledger
        let today = CalendarDay(Date())
        let wpm = min(300, max(10, settings.typingWordsPerMinute))

        // One page frame with History (WO-39): the same centred column, the same width.
        PageScaffold(page: .home, maxWidth: PageFrame.maxWidth, showsTitle: false) {
            VStack(alignment: .leading, spacing: Sheet.partGap) {
                if ledger.isEmpty || openedEmpty == true {
                    StageBand {
                        FirstDayStage(settings: settings, controller: controller, items: checklist(ledger: ledger))
                    }
                    recent(isFirst: ledger.isEmpty)
                } else {
                    inUse(ledger: ledger, today: today, wpm: wpm)
                }
                modes
            }
            // Filling the column, its content on the leading edge as before.
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .onAppear { if openedEmpty == nil { openedEmpty = usage.ledger.isEmpty } }
        .task { prices.refreshIfStale(maxAge: 60 * 60) }
    }

    /// The modes under their heading, whose link opens Modes.
    private var modes: some View {
        VStack(alignment: .leading, spacing: 0) {
            PartHeading(title: HomeMode.sectionTitle, trailing: L("全部模式", "All modes")) { self.navigation.page = .modes }
            ModeStrip(settings: settings, navigation: navigation)
        }
    }

    /// The log of the last dictations. `isFirst`: there hasn't been one.
    private func recent(isFirst: Bool) -> some View {
        let records = Array(history.records.lazy.filter { !$0.outputText.isEmpty }.prefix(HomeLayout.mostEntries))
        return RecentLog(records: records, isFirst: isFirst) { self.navigation.page = .history }
    }

    /// The page in use: the band with what has to be seen first, the log, and once the offer to teach a mode. The modes follow.
    @ViewBuilder
    private func inUse(ledger: UsageLedger, today: CalendarDay, wpm: Int) -> some View {
        let all = ledger.totals()
        VStack(alignment: .leading, spacing: Space.l) {
            // What still stands in the way of a dictation, each with the page that fixes it (before the first dictation the
            // checklist says it).
            ForEach(SetupIssue.current(settings: settings, permissions: permissions)) { issue in
                Banner(symbol: "exclamationmark.triangle.fill", color: Brand.warning, text: issue.text) {
                    Button(L("设置", "Fix")) { fix(issue) }
                        .controlSize(.small)
                }
            }
            // Once after an update that installed by itself (4.13): the page gone, it isn't said again.
            if let version = updater.updatedTo {
                Banner(symbol: "checkmark.circle.fill", color: Sheet.accent, text: L("已更新到 \(version)", "Updated to \(version)")) {
                    Button(L("发布说明", "Release notes")) { NSWorkspace.shared.open(UpdateCheck.pageURL(of: version)) }
                        .controlSize(.small)
                }
                .onDisappear { updater.updatedNoticeSeen() }
            }
            StageBand {
                InUseStage(settings: settings, navigation: navigation, ledger: ledger, today: today, wpm: wpm, spendHelp: spendHelp)
            }
            if all.unpriced > 0 {
                Banner(symbol: "exclamationmark.triangle.fill", color: Brand.warning,
                       text: L("有 \(all.unpriced) 次请求的模型没有价格，没有计入花费。",
                               "\(all.unpriced) requests used a model with no price, so they aren't in the spend.")) {
                    Button(L("设置价格", "Set prices")) { navigation.page = .ai }.controlSize(.small)
                }
            }
        }
        LogAndActivity {
            recent(isFirst: false)
            ActivityPart(ledger: ledger, today: today)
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

/// Home's one card, at least 172 tall, with the stage's ground (`StageWash`).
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

/// "Hold [Fn] and speak": how to dictate, with the shortcut's keys as they are on the keyboard: in `title` with the large cap
/// before the first dictation (`leads`), and in use a quiet line over the figures, where the time saved leads, with the
/// hands-free and Esc hint as its tooltip and VoiceOver hint (WO-33).
private struct HotkeyLine: View {
    @ObservedObject var settings: AppSettings
    var leads = false

    /// What else the key does. The first card says it at its foot.
    static var also: String { L("轻点一下进入免手持 · Esc 取消", "Tap once for hands-free · Esc to cancel") }

    var body: some View {
        let hint = leads ? "" : Self.also
        HStack(spacing: Space.s) {
            Text(L("按住", "Hold"))
            KeyCaps(caps: settings.hotkey.keyCaps, large: leads)
            Text(L("说话", "and speak"))
        }
        .textStyle(leads ? .title : .headline)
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
        .foregroundStyle(Sheet.secondary)
        .fixedSize()
    }
}

/// How to dictate, with Open Scratchpad at its end: the top of the card, before the first dictation (`leads`) and after.
private struct HeadLine: View {
    @ObservedObject var settings: AppSettings
    var leads = false

    var body: some View {
        HStack(spacing: Space.m) {
            HotkeyLine(settings: settings, leads: leads)
            Spacer(minLength: 0)
            ScratchpadButton()
        }
        .frame(minHeight: 28)
    }
}

/// The band in use. Everything in it stands on four columns (`BandColumns`): how to dictate across the top with Open Scratchpad
/// at its end; the time saved in the first column and the chart over the other three; then, under a hairline, a figure to a
/// column. On a narrow page the time saved keeps its own width and the figures stand two and two; narrower still, the chart
/// stands under the time saved.
private struct InUseStage: View {
    @ObservedObject var settings: AppSettings
    let navigation: SettingsNavigation
    let ledger: UsageLedger
    let today: CalendarDay
    let wpm: Int
    let spendHelp: String

    var body: some View {
        let all = ledger.totals()
        VStack(alignment: .leading, spacing: Space.l) {
            HeadLine(settings: settings)
            BandColumns {
                saved(all)
                BandChart(navigation: navigation, ledger: ledger, today: today)
                SheetHairline()
                WordsFigure(all: all, today: ledger.today(today), month: ledger.month(today))
                SpeedFigure(all: all, month: ledger.month(today))
                DictationsFigure(all: all, today: ledger.today(today), month: ledger.month(today))
                SpendFigure(settings: settings, ledger: ledger, today: today, help: spendHelp)
            }
        }
    }

    /// "Time saved" and its "?" (the rule it's counted by, WO-30) over the figure in `hero`, a size smaller where its column is
    /// narrower than it.
    private func saved(_ all: UsageTotals) -> some View {
        let words = UsageFormat.count(all.words)
        let typing = UsageFormat.duration(all.typingSeconds(wordsPerMinute: Double(wpm)))
        let help: String? = all.words > 0
            ? L("按每分钟 \(wpm) 字打出这 \(words) 个字要 \(typing)，节省的时间要减去听写花掉的全部时间：说话，再加上等文字出来。打字速度可以在「通用」里修改。",
                "Typing these \(words) words at \(wpm) wpm would take \(typing); time saved takes away the whole time dictating took, speaking and then waiting for the text. Change the typing speed under General.")
            : nil
        let title = L("节省的时间", "Time saved")
        let value = UsageFormat.duration(all.savedSeconds(wordsPerMinute: Double(wpm)))
        return VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: Space.xs) {
                Text(title)
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .fitProbe(title, .detail)
                if let help { HelpTip(text: help, topic: title) }
            }
            ViewThatFits(in: .horizontal) {
                FigureText(value: value, style: .hero)
                FigureText(value: value, style: .title)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}

/// The card before the first dictation, with the used one's outline, so that nothing has to go away later: how to dictate across
/// the top, with Open Scratchpad at its end; then where the key is tried (`TryField`, no box of its own: the words land on the
/// card, under the voice's bars) with the setup checklist beside it past a hairline, or over it where the used card's figures
/// stand two and two; and at the foot what else the key does.
private struct FirstDayStage: View {
    @ObservedObject var settings: AppSettings
    let controller: SessionController?
    let items: [SetupChecklist.Item]

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xl) {
            VStack(alignment: .leading, spacing: Space.s) {
                HeadLine(settings: settings, leads: true)
                Text(UiLines.firstRunLine)
                    .textStyle(.body)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            FirstDayColumns {
                TryField(controller: controller)
                Rectangle().fill(Sheet.hairline)
                SetupChecklist(items: items)
            }
            HStack(alignment: .firstTextBaseline, spacing: Space.l) {
                Text(HotkeyLine.also)
                    .fixedSize(horizontal: false, vertical: true)
                    .help(L("适合长段口述，说完再按一次结束", "For long dictation — press again when done") + "\n"
                          + L("录音或处理过程中随时取消", "Cancel any time while recording or processing"))
                Spacer(minLength: 0)
                Text(L("这里只用来试一试", "This field is only for trying"))
                    .lineLimit(1)
                    .fixedSize()
            }
            .textStyle(.caption)
            .foregroundStyle(Sheet.secondary)
        }
    }
}

/// The first card's middle, for three views in this order: where the key is tried, a hairline, and the checklist. Side by side, or
/// the checklist over the other where the used card's figures stand two and two (`HomeLayout.isAbreast`). A layout rather than
/// two stacks to choose from, so the box keeps its words and its caret while the window is made narrower.
private struct FirstDayColumns: Layout {
    private static let checklist: CGFloat = 280

    private func frames(_ subviews: Subviews, width: CGFloat) -> [CGRect] {
        guard subviews.count == 3 else { return [] }
        func height(_ index: Int, _ width: CGFloat) -> CGFloat {
            subviews[index].sizeThatFits(ProposedViewSize(width: width, height: nil)).height
        }
        if HomeLayout.isAbreast(width: Double(width + 2 * Sheet.panelInset)) {
            let list = width - Self.checklist
            let rule = list - Space.xl - 1
            let field = rule - Space.xxl
            let tall = max(height(0, field), height(2, Self.checklist))
            return [CGRect(x: 0, y: 0, width: field, height: tall), CGRect(x: rule, y: 0, width: 1, height: tall),
                    CGRect(x: list, y: 0, width: Self.checklist, height: tall)]
        }
        let list = height(2, width)
        let rule = list + Space.l
        let field = rule + 1 + Space.xl
        return [CGRect(x: 0, y: field, width: width, height: height(0, width)), CGRect(x: 0, y: rule, width: width, height: 1),
                CGRect(x: 0, y: 0, width: width, height: list)]
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width.flatMap { $0.isFinite ? $0 : nil } ?? PageFrame.maxWidth
        return CGSize(width: width, height: frames(subviews, width: width).map(\.maxY).max() ?? 0)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        for (subview, frame) in zip(subviews, frames(subviews, width: bounds.width)) {
            subview.place(at: CGPoint(x: bounds.minX + frame.minX, y: bounds.minY + frame.minY), anchor: .topLeading,
                          proposal: ProposedViewSize(width: frame.width, height: frame.height))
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
        Card {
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

/// Where the key is tried before the first dictation: click in it, hold the key and speak, and the words land here, at the stage's
/// size. It has no box of its own (as `StageField`): the card is the box, and the whole of this part of it takes the click, with a
/// faint fill while it's pointed at or typed in. What's in it lives only as long as the page.
private struct TryField: View {
    /// The session whose state the bars show; nil keeps them at rest.
    let controller: SessionController?
    @State private var text = ""
    @State private var offeredFocus = false
    @State private var hovering = false
    @FocusState private var focused: Bool
    @Environment(\.controlActiveState) private var activeState
    @Environment(\.colorSchemeContrast) private var contrast

    /// The least height, its fill's reach past the text left out.
    private static let least: CGFloat = 132

    var body: some View {
        let field = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
        VStack(alignment: .leading, spacing: Space.m) {
            if let controller {
                LiveTryMark(controller: controller)
            } else {
                TryMark(state: .idle)
            }
            // No scroller: a mouse user's always-visible one drew an empty track in the empty box. Text longer than the box still
            // scrolls with the wheel or trackpad, and with the caret.
            TextEditor(text: $text)
                .textStyle(.stage)
                .foregroundStyle(Sheet.primary)
                .scrollContentBackground(.hidden)
                .scrollIndicators(.never)
                .focused($focused)
                .modifier(EditorEdgeFade())
                .modifier(EditorHeight(height: 0, fitLines: 3...8, text: text, style: .stage, inset: 0))
                // The text view sets its first character 5 pt in from its edge (the line fragment padding).
                .modifier(FieldPrompt(prompt: L("点这里试一试", "Click here and try it"), isEmpty: text.isEmpty, alignment: .topLeading,
                                      insets: EdgeInsets(top: 0, leading: 5, bottom: 0, trailing: 0), style: .stage, wraps: true))
                .accessibilityLabel(L("在这里试试", "Try it here"))
                .padding(.horizontal, -5) // spacing-exempt: the text view's line fragment padding
        }
        .frame(maxWidth: .infinity, minHeight: Self.least, maxHeight: .infinity, alignment: .topLeading)
        // Its text on the card's edges, the fill round it past them. None while it's typed in: a fill this size reads as a grey
        // slab, and the caret says enough.
        .background {
            field.fill(Brand.ink.opacity(hovering && !focused ? 0.05 : 0))
                .overlay { if contrast == .increased { field.strokeBorder(Sheet.secondary, lineWidth: 1) } }
                .padding(-Space.s)
        }
        .contentShape(Rectangle())
        .onTapGesture { self.focused = true }
        .onHover { self.hovering = $0 }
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

/// The bars over the box, following the session as it changes.
private struct LiveTryMark: View {
    @ObservedObject var controller: SessionController

    var body: some View {
        TryMark(state: controller.state)
    }
}

/// The voice's three bars in its amber, half the size the onboarding opens with: still at rest, breathing while a dictation is
/// recording, and with the crimson caret after them while it's processed. With Reduce Motion nothing moves.
private struct TryMark: View {
    let state: SessionController.State

    var body: some View {
        // A fresh view per state, so the breathing starts (and stops) with the recording.
        Group {
            switch state {
            case .idle: Face(breathing: false, waits: false)
            case .recording: Face(breathing: true, waits: false)
            case .processing: Face(breathing: false, waits: true)
            }
        }
        .accessibilityHidden(true)
    }

    private struct Face: View {
        let breathing: Bool
        /// The text is being made: the caret stands where it will come.
        let waits: Bool
        @State private var dimmed = false

        private static let bars: [CGFloat] = [11, 21, 15]

        var body: some View {
            HStack(spacing: 3) { // spacing-exempt: a glyph, not a layout
                ForEach(Self.bars, id: \.self) { height in
                    Capsule().fill(Brand.voiceFill).frame(width: 5, height: height)
                }
                if waits {
                    Capsule().fill(Brand.caret).frame(width: CGFloat(HomeLayout.caretWidth), height: 21)
                }
            }
            .frame(height: 21)
            .opacity(breathing && dimmed ? 0.55 : 1)
            .onAppear {
                guard breathing, !Motion.reduced else { return }
                withAnimation(Motion.standard.repeatForever(autoreverses: true)) { dimmed = true }
            }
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

/// The log and the activity: side by side on a page with room for both (`HomeLayout.activityBesideFrom`), the activity as wide as
/// its sixteen weeks; narrower, one over the other. As Windows' `HomePage.LogAndActivity`.
private struct LogAndActivity: Layout {
    private func frames(_ subviews: Subviews, width: CGFloat) -> [CGRect] {
        func height(_ view: LayoutSubview, _ width: CGFloat) -> CGFloat {
            view.sizeThatFits(ProposedViewSize(width: width, height: nil)).height
        }
        guard subviews.count == 2 else { return [] }
        if width >= CGFloat(HomeLayout.activityBesideFrom) {
            let activity = CGFloat(HomeLayout.activityWidth)
            let log = width - activity - CGFloat(HomeLayout.activityGap)
            return [CGRect(x: 0, y: 0, width: log, height: height(subviews[0], log)),
                    CGRect(x: width - activity, y: 0, width: activity, height: height(subviews[1], activity))]
        }
        let log = height(subviews[0], width)
        return [CGRect(x: 0, y: 0, width: width, height: log),
                CGRect(x: 0, y: log + Sheet.partGap, width: width, height: height(subviews[1], width))]
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width.flatMap { $0.isFinite ? $0 : nil } ?? PageFrame.maxWidth
        return CGSize(width: width, height: frames(subviews, width: width).map(\.maxY).max() ?? 0)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        for (subview, frame) in zip(subviews, frames(subviews, width: bounds.width)) {
            subview.place(at: CGPoint(x: bounds.minX + frame.minX, y: bounds.minY + frame.minY), anchor: .topLeading,
                          proposal: ProposedViewSize(width: frame.width, height: frame.height))
        }
    }
}

/// The days of the last weeks, a square each, open on the page under their heading, and what the shades mean.
private struct ActivityPart: View {
    let ledger: UsageLedger
    let today: CalendarDay

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            PartHeading(title: L("使用记录", "Activity"))
            ActivityHeatmap(ledger: ledger, today: today)
            legend.padding(.top, CGFloat(HomeLayout.legendGap))
        }
    }

    /// "Less ▢▢▢▢▢ More". The grid's own summary says it for VoiceOver.
    private var legend: some View {
        HStack(spacing: Space.xs) {
            Text(L("少", "Less"))
            HStack(spacing: CGFloat(HomeLayout.squareGap)) {
                ForEach(0..<5) { level in
                    RoundedRectangle(cornerRadius: 2.5).fill(ActivityHeatmap.shade(level)).frame(width: 10, height: 10)
                }
            }
            Text(L("多", "More"))
        }
        .textStyle(.caption)
        .foregroundStyle(Sheet.secondary)
        .lineLimit(1)
        .frame(height: CGFloat(HomeLayout.legendHeight))
        .frame(maxWidth: .infinity, alignment: .trailing)
        .accessibilityHidden(true)
    }
}

/// The last weeks, one column per week, one square per day, shaded in ink by how much was dictated, today's square ringed. The
/// width chooses the weeks, 16 or more, and the squares fill it (`HomeLayout.activity`).
struct ActivityHeatmap: View {
    let ledger: UsageLedger
    let today: CalendarDay
    /// The square under the pointer, whose day is shown in a bubble right away (`DayBubble`).
    @State private var hovered: Spot?
    /// The width the grid has, weekday labels included; until it's measured, what it has beside the log.
    @State private var width = CGFloat(HomeLayout.activityWidth)
    /// Whether the pointer is over the grid, which shows its "?".
    @State private var pointerInside = false

    private struct Spot: Equatable {
        let week: Int
        let day: Int
    }

    private let gap = CGFloat(HomeLayout.squareGap)
    /// The weekday labels' column, the gap after it included.
    private let labelWidth = CGFloat(HomeLayout.labelWidth)
    private let monthRow = CGFloat(HomeLayout.monthRow)

    var body: some View {
        let fit = HomeLayout.activity(width: Double(width))
        let cell = CGFloat(fit.square)
        let firstWeekday = Calendar.current.firstWeekday - 1
        let columns = ledger.heatmap(today: today, weeks: fit.weeks, firstWeekday: firstWeekday)
        let labels = DayLabels(AppLanguage.resolved)
        let summary = Self.summary(ActivitySummary(columns))
        // minWidth 0: the grid never widens its frame, so the width measured below is the part's, not the grid's.
        // Clipped, so the one frame before the recount stays in the part.
        grid(columns, cell: cell, firstWeekday: firstWeekday, labels: labels)
            .frame(minWidth: 0, maxWidth: .infinity, alignment: .leading)
            .frame(height: CGFloat(HomeLayout.gridHeight(square: fit.square)), alignment: .top)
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
        let y = monthRow + CGFloat(spot.day) * (cell + gap)
        let text = Self.tooltip(item.date, words: item.words, dictations: item.dictations, labels: labels)
        return DayBubble(text: text, x: x, width: width, top: y, bottom: y + cell, below: spot.day < 3)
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

    /// Empty days a faint neutral, busier days a ramp of ink.
    static func shade(_ level: Int) -> Color {
        switch level {
        case 0: return Color.primary.opacity(0.07)
        // 4.1: a grey ramp in ink, not amber: a wall of orange squares shouted. Amber stays for the voice itself (the bars of
        // the last 30 days, recording).
        case 1: return Brand.ink.opacity(0.14)
        case 2: return Brand.ink.opacity(0.28)
        case 3: return Brand.ink.opacity(0.48)
        default: return Brand.ink.opacity(0.72)
        }
    }

    /// "Dec 4: 3 dictations · 512 words", for a day of the chart or the grid.
    static func tooltip(_ day: CalendarDay, words count: Int, dictations: Int, labels: DayLabels) -> String {
        let date = labels.date(day)
        guard dictations > 0 else { return L("\(date)：没有听写", "\(date): no dictation") }
        let words = UsageFormat.count(count)
        return dictations == 1
            ? L("\(date)：1 次听写 · \(words) 字", "\(date): 1 dictation · \(words) words")
            : L("\(date)：\(dictations) 次听写 · \(words) 字", "\(date): \(dictations) dictations · \(words) words")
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
