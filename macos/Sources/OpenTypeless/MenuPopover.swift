import AppKit
import Combine
import SwiftUI
import TypelessCore

// design-tokens: strict
// design-spacing: strict

/// The panel shown when clicking the menu-bar icon (round 9 §4.10). Top to bottom: the hold card (how to dictate or what's
/// under way, the live line, today's figures) with Settings at its end (4.6: no header), what needs fixing, the last three
/// dictations (WO-193: the part used most, so it's right under the status), the four actions, your modes and Clean-up's
/// strengths, this month's spend, and a band of commands. It says each thing once: the state only on the hold card (round
/// 9b judge: a header pill said "Recording" a second time), what needs fixing only in its banner. 4.4: one list, a
/// hairline between its groups, no grey sub-panels.
struct MenuPopoverView: View {
    @ObservedObject var controller: SessionController
    @ObservedObject var settings = AppSettings.shared
    @ObservedObject var history = HistoryStore.shared
    @ObservedObject var updater = Updater.shared
    @ObservedObject var permissions = PermissionsMonitor.shared
    @ObservedObject var usage = UsageStore.shared
    /// The app in front, for the Your modes tile's "Runs in Mail" (WO-154, WO-204).
    @ObservedObject var frontApp = PanelFrontApp.shared
    /// Opens the settings window on a page; it closes the panel itself, at once, first (WO-28).
    let openSettings: (SettingsPage?) -> Void
    let close: () -> Void
    /// Opens the settings window landed on a setting (WO-104: Ask's "Set a key", a Fix), as Home's tiles and Fix land;
    /// it closes the panel itself first, as `openSettings` does. With none given, the page alone opens.
    var openSettingsAt: ((SettingsAnchor) -> Void)? = nil
    /// Snapshots only (`UISnapshots`): the state to draw instead of the controller's, held still as with Reduce Motion,
    /// so CI sees the recording and processing looks. Nil in the app.
    var snapshotState: SessionController.State? = nil
    @State private var copiedID: String?

    private var state: SessionController.State { snapshotState ?? controller.state }

    var body: some View {
        // 4.4: one list, a hairline between its groups (was a stack of grey sub-panels).
        VStack(alignment: .leading, spacing: Space.s) {
            top
            warnings
            Divider()
            if hasRecent {
                recent
                Divider()
            }
            // A group, so the stack stays within ten views.
            Group {
                modes
                Divider()
                yourModes
                Divider()
                PanelCleanUpRow(strength: $settings.polishStrength)
                spendModule
            }
            Divider()
            band
        }
        .padding([.top, .horizontal], Space.m)
        .padding(.bottom, Space.s)
        .frame(width: StatusPopover.width)
        .id(settings.appLanguage)
    }

    // MARK: Sections

    /// The hold card first, Settings at its end (round 9: the gear moved up from the commands; 4.6: the app's tile and name
    /// over it went, a generated panel's header).
    private var top: some View {
        HStack(alignment: .top, spacing: Space.s) {
            holdCard
            Button { openSettings(nil) } label: {
                Image(systemName: "gearshape")
                    .font(.icon(IconSize.medium))
                    .foregroundStyle(Sheet.secondary)
                    .frame(width: PanelMetrics.bandButton, height: PanelMetrics.bandButton)
                    .contentShape(Rectangle())
            }
            .buttonStyle(HoverButtonStyle(cornerRadius: Radius.control))
            .help(L("设置", "Settings"))
            .accessibilityLabel(L("设置", "Settings"))
        }
    }

    /// What the app is doing: how to dictate (or "Recording 0:07", "Processing"), the live line (`PanelLiveLine`) and
    /// today's figures, as plain lines (4.4: no grey module, no mark in a circle).
    ///
    /// WO-182: it's as tall in every state, so nothing under it moves under the pointer when a recording starts: every
    /// line it can show is laid out in it, hidden, and what's true now stands in the middle of that.
    private var holdCard: some View {
        HStack(spacing: Space.m) {
            ZStack(alignment: .leading) {
                ForEach(PanelLiveLine.every(key: settings.hotkey.displayName), id: \.self) { line in
                    VStack(alignment: .leading, spacing: Space.xs) {
                        holdTitle
                        PanelLiveLine.text(line)
                        todayLine
                    }
                    .hidden()
                    .accessibilityHidden(true)
                }
                VStack(alignment: .leading, spacing: Space.xs) {
                    stateTitle
                    PanelLiveLine(state: state, controller: controller, key: settings.hotkey.displayName,
                                  still: snapshotState != nil)
                    todayLine
                }
                .accessibilityElement(children: .combine)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .padding(.horizontal, Space.s)
        .padding(.vertical, Space.xs)
    }

    /// "Hold Fn and speak", the key in semibold in the sentence, one plain space beside it.
    private var holdTitle: some View {
        InlineKeys.sentence(settings.hotkey.keyCaps)
            .textStyle(.headline)
    }

    /// The hold card's title: how to dictate, "Recording 0:07", or "Processing", each as tall as the row with the keycap.
    private var stateTitle: some View {
        ZStack(alignment: .leading) {
            if state != .idle { holdTitle.hidden().accessibilityHidden(true) }
            switch state {
            case .idle: holdTitle
            case .recording: PanelRecordingTitle(still: snapshotState != nil)
            case .processing: Text(L("处理中", "Processing")).textStyle(.headline)
            }
        }
    }

    /// Today's figures: "Today · 433 words · 1 min saved" (round 9: on the hold card, in place of a row of their own), or
    /// that there are none yet, so the card is as tall before the day's first dictation as after it (WO-182).
    private var todayLine: some View {
        let wpm = Double(min(300, max(10, settings.typingWordsPerMinute)))
        let summary = UsageFormat.today(usage.ledger.today(CalendarDay(Date())), wordsPerMinute: wpm)
        let text = summary.map { L("今天：", "Today: ") + $0 } ?? L("今天还没有听写", "No dictations yet today")
        return Text(text)
            .textStyle(.caption, numeric: true)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(1)
    }

    /// The four actions as rows, in Home's order (`HomeMode.panel`, WO-106: one list for both): Ask, which asks or lands on
    /// its key, and Edit selection, Translate and Live preview, which switch on and off with a click (4.4: was a grid of
    /// tiles). A row starts at the panel's margin, as Clean-up; at its end its keys, or On or Off, and a check while it's on.
    private var modes: some View {
        VStack(spacing: 1) {
            ForEach(HomeMode.panel, id: \.self) { mode in
                modeRow(mode)
            }
        }
    }

    /// The speaker's own modes across the panel. With none made, a quiet line, "New mode ›" (WO-182: a tile saying "Your
    /// modes · 0" took as much room as a mode); with some made but none on, one tile (WO-125), "Your modes · 3". Both open
    /// Modes › Modes. WO-154: with some on, a small list of them, in the speaker's order and at most `CustomModes.limit`, so
    /// it's bounded (`PanelModeList`): each row the mode's name, on up to two lines, and its key as
    /// Modes shows it, a click opening the mode's page there. On the title's line, "Runs in Mail" when the
    /// app in front has a profile whose mode runs (`AppProfile.frontMode`), and that mode's row has a check (WO-160).
    /// WO-193: at most three rows (`PanelModeList.shown`), then "All modes ›" landing on Modes › Modes.
    @ViewBuilder private var yourModes: some View {
        let count = settings.customModes.count
        let title = L("自定义模式（\(LocalNumbers.current.count(count))）", "Custom modes (\(LocalNumbers.current.count(count)))")
        let rows = PanelModeList.rows(modes: settings.customModes, slots: settings.customModeSlots)
        if count == 0 {
            newModeLine
        } else if rows.isEmpty {
            PanelSwitchRow(title: title, value: L("在「模式」里设置", "Set in Modes"), switches: false, checks: false) {
                openLanded(Self.yourModesAnchor)
            }
        } else {
            let shown = PanelModeList.shown(count: rows.count)
            let front = frontMode
            YourModesList(title: title, rows: rows.prefix(shown.rows).map(panelRow), hasMore: shown.more > 0,
                          front: front.map(Self.frontLine), marked: front?.mode.id, markedApp: front?.appName) { mode in
                if let mode {
                    self.openLanded(SettingsAnchor(page: .modes, section: HomeMode.sectionTitle, row: mode.name, opens: true))
                } else {
                    self.openLanded(Self.yourModesAnchor)
                }
            }
        }
    }

    /// "New mode ›" on its own quiet line, in the secondary colour with no fill until the pointer is over it.
    private var newModeLine: some View {
        let title = L("新建模式", "New mode")
        return Button { openLanded(Self.yourModesAnchor) } label: {
            HStack(spacing: 0) {
                Text(title + "\u{00A0}›")
                    .textStyle(.caption)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
                    .fitProbe(title + "\u{00A0}›", .caption)
                Spacer(minLength: 0)
            }
            .padding(.horizontal, Space.s) // the rows' own inset
            .padding(.vertical, Space.xs)
            .contentShape(Rectangle())
        }
        .buttonStyle(HoverButtonStyle())
        .accessibilityLabel(title)
        .help(L("在「模式」里设置", "Set in Modes"))
    }

    /// A mode's row in the Your modes list: the mode and its key's caps, nil when its slot has no key.
    private func panelRow(_ mode: CustomMode) -> PanelModeRow {
        var keys: [String]? = nil
        if let slot = settings.slot(of: mode.id), let action = ShortcutAction.customMode(slot),
           let hotkey = settings.shortcut(for: action) {
            keys = hotkey.keyCaps
        }
        return PanelModeRow(mode: mode, keys: keys)
    }

    /// Modes › Modes › Your modes, where the tile lands (WO-125).
    private static var yourModesAnchor: SettingsAnchor {
        SettingsAnchor(page: .modes, section: HomeMode.sectionTitle, row: L("自定义模式", "Custom modes"))
    }

    /// What the dictation key runs in the app in front (WO-154), when its profile's mode runs; nil otherwise. In the
    /// snapshots the app in front is the sample Mail profile's, so the pictures show the line.
    private var frontMode: AppProfile.FrontModeLine? {
        let app = UISnapshots.active ? PanelFrontApp.inSnapshots : frontApp.bundleID
        return AppProfile.frontMode(profiles: settings.appProfiles, modes: settings.customModes, app: app)
    }

    /// "In Mail: Email reply" (WO-154), the line over the rows for `line`.
    private static func frontLine(_ line: AppProfile.FrontModeLine) -> String {
        let name = line.appName
        let mode = line.mode.name
        return L("在「\(name)」里：\(mode)", "In \(name): \(mode)")
    }

    /// A row of the four: Ask's, or a mode's switch.
    @ViewBuilder private func modeRow(_ mode: HomeMode) -> some View {
        if mode == .ask {
            askRow
        } else {
            let setting = mode.setting(settings)
            let isOn = setting?.wrappedValue ?? false
            PanelSwitchRow(title: mode.title, value: rowValue(mode, isOn: isOn), isOn: isOn, help: panelHelp(mode)) {
                if let setting { setting.wrappedValue.toggle() }
            }
        }
    }

    /// What a switch says at its end: its keys (Translate's with its language), or for one without keys "On" or "Off".
    private func rowValue(_ mode: HomeMode, isOn: Bool) -> String {
        switch mode {
        case .translate: return translationCaption
        case .editSelection: return settings.hotkey.displayName + " + " + settings.commandChord.keyCap
        default: return isOn ? L("开", "On") : L("关", "Off")
        }
    }

    /// A switch's tooltip: Translate's keys and language, Edit selection's chord, a mode's fixed line.
    private func panelHelp(_ mode: HomeMode) -> String {
        switch mode {
        case .translate: return translationCaption
        case .editSelection: return settings.hotkey.displayName + " + " + settings.commandChord.keyCap
        default: return mode.fixedCaption ?? ""
        }
    }

    /// Ask, the first of the four (WO-98: a mode, not a hidden shortcut): its keys, and a click asks
    /// hands-free, the recording ending with the Ask key or the capsule's ↑ and the answer in its card (see
    /// `SessionController.askRequested`). With no key yet, "Set a key" opens Ask's page in Modes, as Home's
    /// tile does (WO-104, WO-194).
    /// Never "on": it's an action, so it keeps the off fill.
    private var askRow: some View {
        let action = ShortcutAction.ask
        let keys = settings.shortcut(for: action)
        return PanelSwitchRow(title: HomeMode.ask.title, value: keys?.displayName ?? HomeMode.setAKey, switches: false) {
            if keys != nil {
                close()
                controller.askRequested()
            } else {
                openLanded(HomeMode.anchor(.ask))
            }
        }
        .disabled(keys != nil && state != .idle)
    }

    /// "Fn + ⇧ → Englisch": the keys first, as Home and Edit selection show them (WO-70), then where a translation goes,
    /// whether the mode is on or off (the tile's fill says which), the language named in the app's language
    /// ("→ Englisch", "→ 英语"; round 9b judge), one name with Modes and Links (WO-111:
    /// `TranslationTarget.localizedName`). The target is one unbreakable run and "→" stays with it, so a line breaks only
    /// inside the keys ("Fn + ⇧ / → Englisch", never "Fn + ⇧ → / Englisch"; `TranslationTarget.chordCaption`). The keys
    /// alone when no language is set.
    private var translationCaption: String {
        let keys = settings.hotkey.displayName + " + " + settings.translationChord.keyCap
        let id = settings.translationLanguage == AppSettings.otherTranslationLanguage
            ? settings.translationOtherLanguage : settings.translationLanguage
        guard let target = TranslationTarget(id) else { return keys }
        return TranslationTarget.chordCaption(keys: keys, into: target.localizedName())
    }

    /// This month's spend against the monthly limit, while one is set (see `SpendLimit`): the amount, and the same bar
    /// as on Home.
    @ViewBuilder private var spendModule: some View {
        if let month = usage.monthlySpend {
            VStack(alignment: .leading, spacing: Space.s) {
                HStack(alignment: .firstTextBaseline) {
                    Text(L("本月花费", "Spent this month")).textStyle(.body)
                    Spacer(minLength: Space.s)
                    Text(UsageFormat.spend(month.spent)).textStyle(.headline, numeric: true)
                }
                LimitBar(spent: month.spent, limit: month.limit)
            }
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.xs)
        }
    }

    /// Opens the settings window landed on `anchor`; the page alone where the panel was given no way to land.
    private func openLanded(_ anchor: SettingsAnchor) {
        if let openSettingsAt { openSettingsAt(anchor) } else { openSettings(anchor.page) }
    }

    private var hasRecent: Bool { history.records.contains { !$0.outputText.isEmpty } }

    /// 4.5: the missing key in a few words, so it stands on one line beside Fix in the panel's width; Home keeps the sentence.
    private static func short(_ item: SetupIssue, _ settings: AppSettings) -> String {
        guard item.kind == .apiKey else { return item.text }
        let name = settings.sttProvider.displayName
        return L("未配置 \(name) Key", "No \(name) key")
    }

    @ViewBuilder private var warnings: some View {
        let items = setupIssues
        if !items.isEmpty || failedRecord != nil || updater.update != nil {
            VStack(spacing: Space.s) {
                ForEach(items, id: \.text) { item in
                    // The triangle in the system's own yellow (multicolor, see `Banner`) on the banner's neutral fill
                    // (4.3: no amber wash), with Fix as an ink button so it doesn't read as disabled.
                    Banner(symbol: "exclamationmark.triangle.fill", color: Brand.warning, text: Self.short(item, settings)) {
                        // Lands on the setting that fixes it, as Home's Fix does (WO-104).
                        Button(L("设置", "Fix")) {
                            if let anchor = item.anchor { openLanded(anchor) } else { openSettings(item.page) }
                        }
                            .buttonStyle(InkButtonStyle(prominent: false, large: false))
                            .fixedSize()
                    }
                }
                if let failed = failedRecord {
                    Banner(symbol: "arrow.clockwise.circle.fill", color: .red,
                           text: L("上一次转写失败（\(failed.duration.durationLabel) 录音已保存）",
                                   "Last dictation failed (\(failed.duration.durationLabel) recording saved)")) {
                        Button(L("重试", "Retry")) { close(); controller.retry(failed, paste: true) }
                            .controlSize(.small)
                            .disabled(state != .idle)
                    }
                }
                updateBanner
            }
        }
    }

    /// A downloaded update, or one that has to be downloaded by hand.
    @ViewBuilder private var updateBanner: some View {
        if let update = updater.update {
            let version = update.version.description
            if updater.isReady {
                Banner(symbol: "arrow.down.circle.fill", color: .blue,
                       text: updater.installPending ? L("听写结束后自动更新到 \(version)", "Updates to \(version) after this dictation")
                                                    : L("新版本 \(version) 已就绪", "Version \(version) is ready")) {
                    Button(L("重启更新", "Restart to update")) { updater.installAndRelaunch() }
                        .controlSize(.small)
                        .disabled(updater.installPending)
                }
            } else if updater.phase == .available {
                Banner(symbol: "arrow.down.circle.fill", color: .blue, text: L("有新版本 \(version)", "Version \(version) is available")) {
                    Button(L("下载", "Download")) { close(); NSWorkspace.shared.open(update.pageURL) }.controlSize(.small)
                }
            }
        }
    }

    /// The last three dictations (round 9: three, was five), each a click to copy.
    @ViewBuilder private var recent: some View {
        let records = Array(history.records.filter { !$0.outputText.isEmpty }.prefix(PanelMetrics.recentRows))
        VStack(alignment: .leading, spacing: Space.xs) {
            HStack {
                Text(L("最近", "Recent"))
                    .font(TextStyle.caption.font().weight(.semibold)) // a weight variant of caption, never another size
                    .foregroundStyle(Sheet.secondary)
                Spacer()
                if !records.isEmpty {
                    Text(L("点击复制", "Click to copy")).textStyle(.caption).foregroundStyle(Sheet.secondary)
                }
            }
            .padding(.horizontal, Space.s) // the rows' own inset: the label's edge is the rows' text's edge
            VStack(spacing: 1) {
                ForEach(records) { record in
                    Button { copy(record) } label: { RecentRow(record: record, copied: copiedID == record.id) }
                        .buttonStyle(HoverButtonStyle())
                        // The whole dictation, when, how long and in which app profile: the row shows one line of it.
                        .help(RecentRow.detail(of: record))
                        .accessibilityLabel(Text(RecentRow.detail(of: record)))
                        .contextMenu {
                            if RedoMenu.applies(to: record) {
                                RedoMenuItems(record: record, controller: controller)
                            }
                        }
                }
            }
        }
    }

    /// The commands along the bottom (round 9, the same on both platforms): History, Scratchpad, Paste last dictation and
    /// Undo last insertion together at the start, Quit alone at the end. 4.7: short words, as a menu's footer has them (a
    /// row of five bare glyphs with a power button read as generated); where the words don't fit the panel's width (a long
    /// language), the outline glyphs. Each is named in full by its tooltip (with its shortcut, when it has one) and for
    /// VoiceOver; the status item's right-click menu still lists them by name.
    private var band: some View {
        ViewThatFits(in: .horizontal) {
            bandRow(words: true)
            bandRow(words: false)
        }
    }

    private func bandRow(words: Bool) -> some View {
        // 4.8: no gap between buttons, so the words stand 16 pt apart (each pads 8 pt a side), secondary, as a menu's footer.
        HStack(spacing: 0) {
            BandButton(symbol: "clock", title: L("历史", "History"), label: words ? L("历史", "History") : nil) {
                openSettings(.history)
            }
            BandButton(symbol: ShortcutAction.openScratchpad.symbol, title: L("草稿本", "Scratchpad"),
                       label: words ? L("草稿本", "Scratchpad") : nil,
                       shortcut: settings.shortcut(for: .openScratchpad)?.displayName) {
                close()
                ScratchpadWindowController.shared.show()
            }
            pasteLastButton(words: words)
            undoLastButton(words: words)
            Spacer(minLength: Space.s)
            BandButton(symbol: "power", title: L("退出 OpenTypeless", "Quit OpenTypeless"), label: words ? L("退出", "Quit") : nil) {
                NSApp.terminate(nil)
            }
        }
    }

    /// Puts the newest dictation at the cursor of the app that had focus before the panel opened (see
    /// `SessionController.pasteLastDictation`); its tooltip shows the shortcut, when there is one.
    private func pasteLastButton(words: Bool) -> some View {
        let action = ShortcutAction.pasteLastDictation
        return BandButton(symbol: "clipboard", title: action.title, label: words ? L("粘贴", "Paste") : nil,
                          shortcut: settings.shortcut(for: action)?.displayName) {
            close()
            controller.pasteLastDictation(releasing: nil)
        }
        .disabled(state != .idle || history.records.isEmpty)
    }

    /// Takes back what the last dictation put at the cursor of the app that had focus before the panel opened (see
    /// `SessionController.undoLastInsertion`).
    private func undoLastButton(words: Bool) -> some View {
        let action = ShortcutAction.undoLastInsertion
        return BandButton(symbol: action.symbol, title: action.title, label: words ? L("撤销", "Undo") : nil,
                          shortcut: settings.shortcut(for: action)?.displayName) {
            close()
            controller.undoLastInsertion(releasing: nil)
        }
        .disabled(state != .idle || controller.lastInsertion == nil)
    }

    // MARK: Helpers

    private var setupIssues: [SetupIssue] { SetupIssue.current(settings: settings, permissions: permissions) }

    /// The last dictation, when it failed. A transcribed file is retried from History instead: its text is never pasted.
    /// While the next one is under way the notice stays, its Retry off, so the panel doesn't shrink as it starts (WO-182).
    private var failedRecord: DictationRecord? {
        let finished = state == .idle ? history.records.first
            : history.records.first { $0.status != .recording && $0.status != .processing }
        // An edit of a selection can't be run again without its selection.
        guard let last = finished, !last.isFile,
              last.status == .failed, last.hasAudio, !last.isRequest else { return nil }
        return last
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

/// The panel's sizes (round 9 §4.10).
enum PanelMetrics {
    static let bandButton: CGFloat = 32
    /// A worded command's height (4.7), a menu item's.
    static let wordButton: CGFloat = 24
    /// The leading check column of a mode or switch row (4.8), as a menu's.
    static let checkColumn: CGFloat = 16
    static let recentRows = 3
}

/// When the recording under way started, for the panel's live line: set as the session starts recording, whether or not
/// the panel is open (the panel's view is made at launch and kept, but only drawn while it's open).
@MainActor
final class PanelClock {
    static let shared = PanelClock()
    private(set) var recordingSince: Date?
    private var watch: AnyCancellable?

    /// Starts following `controller`'s state, once.
    func follow(_ controller: SessionController) {
        guard watch == nil else { return }
        watch = controller.$state.sink { [weak self] state in
            guard let self else { return }
            if state == .recording {
                if self.recordingSince == nil { self.recordingSince = Date() }
            } else {
                self.recordingSince = nil
            }
        }
    }
}

/// The hold card's title while recording: "Recording 0:07" in the voice's amber, as the bars beside it, and the time so far
/// in tabular figures (WO-182: beside the title, so the live line under it is as short as at rest). It reads the clock
/// four times a second, without the panel watching it.
private struct PanelRecordingTitle: View {
    let still: Bool

    var body: some View {
        if still {
            title(elapsed: 7)
        } else {
            TimelineView(.periodic(from: .now, by: 0.25)) { context in
                let since = PanelClock.shared.recordingSince
                title(elapsed: since.map { context.date.timeIntervalSince($0) })
            }
        }
    }

    private func title(elapsed: TimeInterval?) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.s) {
            Text(L("录音中", "Recording")).textStyle(.headline).foregroundStyle(Brand.voice)
            if let elapsed {
                Text(Self.clock(elapsed)).textStyle(.headline, numeric: true).foregroundStyle(Sheet.secondary)
            }
        }
        .lineLimit(1)
    }

    /// "0:07", "12:40".
    static func clock(_ elapsed: TimeInterval) -> String {
        let seconds = max(0, Int(elapsed))
        return "\(seconds / 60):" + String(format: "%02d", seconds % 60)
    }
}

/// The hold card's live line (round 9 judge, must-fix): it says what's true now. At rest how a tap starts hands-free;
/// while recording how to finish ("Release to finish", or "Tap Fn to finish" hands-free); while processing the real stage
/// ("Transcribing…", then "Cleaning up…"). Esc cancels in each. Recording and processing read the stage four times a
/// second, without the panel watching it. It's never scaled: it takes a second line when it needs one, and breaks after
/// its "·" (WO-182, `ListLine.onTwoLines`).
private struct PanelLiveLine: View {
    let state: SessionController.State
    let controller: SessionController
    let key: String
    let still: Bool

    var body: some View {
        switch state {
        case .idle:
            Self.text(Self.rest)
        case .recording:
            if still {
                Self.text(Self.recording(handsFree: false, key: key))
            } else {
                TimelineView(.periodic(from: .now, by: 0.25)) { _ in
                    Self.text(Self.recording(handsFree: controller.isHandsFree, key: key))
                }
            }
        case .processing:
            if still {
                Self.text(Self.processing(cleaningUp: false))
            } else {
                TimelineView(.periodic(from: .now, by: 0.25)) { _ in
                    Self.text(Self.processing(cleaningUp: controller.hud.model.bar.isCleaningUp))
                }
            }
        }
    }

    static func text(_ line: String) -> some View {
        let wrapping = ListLine.onTwoLines(line)
        return Text(wrapping)
            .textStyle(.caption)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(2)
            .fixedSize(horizontal: false, vertical: true)
            .fitProbe(wrapping, .caption)
    }

    /// Every line it can show, for the hold card's height.
    static func every(key: String) -> [String] {
        [rest, recording(handsFree: false, key: key), recording(handsFree: true, key: key), processing(cleaningUp: false),
         processing(cleaningUp: true)]
    }

    static var rest: String { L("轻点进入免手持，Esc 取消", "Tap for hands-free, Esc to cancel") }

    /// "Release to finish, Esc to cancel"; hands-free "Tap Fn to finish, Esc to cancel".
    static func recording(handsFree: Bool, key: String) -> String {
        let finish = handsFree ? L("轻点 \(key) 结束", "Tap \(key) to finish") : L("松开结束", "Release to finish")
        return finish + ListLine.itemSeparator + L("Esc 取消", "Esc to cancel")
    }

    /// "Transcribing… · Esc to cancel", then "Cleaning up… · Esc to cancel".
    static func processing(cleaningUp: Bool) -> String {
        (cleaningUp ? L("正在整理…", "Cleaning up…") : L("正在转写…", "Transcribing…")) + ListLine.itemSeparator + L("Esc 取消", "Esc to cancel")
    }
}

/// Clean-up across the panel (WO-182): its name and its four strengths as segments, one click each, the same setting as
/// Style's (`AppSettings.polishStrength`). The segments stand beside the name where they fit and under it where they
/// don't (German, French).
private struct PanelCleanUpRow: View {
    @Binding var strength: PolishStrength

    var body: some View {
        ViewThatFits(in: .horizontal) {
            HStack(spacing: Space.s) {
                name
                Spacer(minLength: Space.s)
                segments.fixedSize()
            }
            VStack(alignment: .leading, spacing: Space.s) {
                name
                segments
            }
        }
        .padding(.horizontal, Space.s)
        .padding(.vertical, Space.xs)
        .frame(maxWidth: .infinity, alignment: .leading)
        .accessibilityElement(children: .contain)
        .accessibilityLabel(L("整理", "Clean-up"))
    }

    private var name: some View {
        Text(L("整理", "Clean-up")).textStyle(.body).lineLimit(1)
        .fixedSize()
        .accessibilityHidden(true) // the group's own label
    }

    /// The four, drawn as the settings pages' segments (`SheetSegmented`) and as wide as the row gives them.
    private var segments: some View {
        PanelSegmentRow(padding: Space.s, spacing: 0) {
            ForEach(PolishStrength.allCases) { option in
                segment(option)
            }
        }
        .background(ControlSurface(fill: Sheet.segmentTrack))
        .clipShape(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).strokeBorder(Sheet.panelBorder, lineWidth: 1))
    }

    private func segment(_ option: PolishStrength) -> some View {
        let chosen = option == strength
        return Button { strength = option } label: {
            Text(option.displayName)
                .textStyle(.detail)
                .lineLimit(1)
                .fitProbe(option.displayName, .detail)
                .frame(maxWidth: .infinity)
                .frame(height: Sheet.controlHeight)
                .modifier(ChosenSegment(chosen: chosen))
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help(StrengthText.line(option))
        .accessibilityLabel(option.displayName)
        .accessibilityHint(StrengthText.line(option))
        .accessibilityAddTraits(chosen ? .isSelected : [])
    }
}

/// Segments side by side, each as wide as its text and an equal share of the room left (WO-182), so four words of very
/// different lengths fill one row. With no width given each text has `padding` on both sides.
private struct PanelSegmentRow: Layout {
    let padding: CGFloat
    let spacing: CGFloat

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let sizes = subviews.map { $0.sizeThatFits(.unspecified) }
        let texts = sizes.map(\.width).reduce(0, +) + spacing * CGFloat(max(0, sizes.count - 1))
        let own = texts + 2 * padding * CGFloat(sizes.count)
        let height = sizes.map(\.height).max() ?? 0
        guard let width = proposal.width, width.isFinite else { return CGSize(width: own, height: height) }
        return CGSize(width: max(texts, width), height: height)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard !subviews.isEmpty else { return }
        let widths = subviews.map { $0.sizeThatFits(.unspecified).width }
        let texts = widths.reduce(0, +) + spacing * CGFloat(widths.count - 1)
        let share = (bounds.width - texts) / CGFloat(widths.count)
        var x = bounds.minX
        for (subview, width) in zip(subviews, widths) {
            let given = max(0, width + share)
            subview.place(at: CGPoint(x: x, y: bounds.minY), proposal: ProposedViewSize(width: given, height: bounds.height))
            x += given + spacing
        }
    }
}

/// The app in front other than this one (WO-154), by bundle ID, for the panel's "In Mail: Email reply": the last app
/// activated that isn't OpenTypeless, as the panel's Paste last dictation goes to the app that had focus before it
/// opened. Nil until one is known.
///
/// Every switch between apps is noted, but only published while the panel is open: the panel's view is kept from launch
/// and watches this, so publishing each Cmd-Tab would have it work out its body for nothing all day. Opening it publishes
/// the app noted last first.
@MainActor
final class PanelFrontApp: ObservableObject {
    static let shared = PanelFrontApp()
    /// The app in front in the snapshots: the sample Mail profile's (`UISnapshots.sampleAppProfiles`), which runs Email
    /// reply in the seeded scenarios, so `popover-*.png` show the line.
    nonisolated static let inSnapshots = "com.apple.mail"
    @Published private(set) var bundleID: String?
    /// The last app activated that isn't this one, published or not.
    private var latest: String?
    /// The panel is open (or opening): changes are published as they come.
    private var shown = false
    private var observer: NSObjectProtocol?

    private init() {
        latest = PanelFrontApp.other(NSWorkspace.shared.frontmostApplication)
        bundleID = latest
        observer = NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didActivateApplicationNotification,
                                                                     object: nil, queue: .main) { [weak self] note in
            let app = note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication
            MainActor.assumeIsolated {
                guard let self, let id = PanelFrontApp.other(app) else { return }
                self.latest = id
                if self.shown, self.bundleID != id { self.bundleID = id }
            }
        }
    }

    /// The panel opens (before it's measured) or has closed.
    func setShown(_ shown: Bool) {
        self.shown = shown
        if shown, bundleID != latest { bundleID = latest }
    }

    /// The app's bundle ID; nil for this app or one without an ID.
    private static func other(_ app: NSRunningApplication?) -> String? {
        guard let app, app.processIdentifier != ProcessInfo.processInfo.processIdentifier else { return nil }
        return app.bundleIdentifier
    }
}

/// A row of the panel's Your modes list (WO-154): the mode, and its key's caps (nil: no key yet).
private struct PanelModeRow: Identifiable {
    let mode: CustomMode
    let keys: [String]?
    var id: String { mode.id }
}

/// The panel's Your modes section with modes on (WO-154): "Your modes (3)" as plain words (a click opens Modes › Modes), at
/// its end "Runs in Mail" when the app in front runs a mode ("In Mail: Email reply" under it when that mode has no row here),
/// then one row a mode: its name and its keys (or "Not set"). Each row is a click to that mode's row in Modes; at most
/// `PanelModeList.most`, with "All modes ›" under them when there are more (WO-193). 4.8: the row of the mode the app in front
/// runs has a check in a leading column, as a menu marks its item.
private struct YourModesList: View {
    let title: String
    let rows: [PanelModeRow]
    /// There are more modes on than `rows`: "All modes ›" stands under them.
    let hasMore: Bool
    let front: String?
    /// The ID of the mode the front line names, whose row has the check; nil with no line.
    let marked: String?
    /// The app the front line names, for the marked row's "Runs in Mail".
    let markedApp: String?
    /// Lands on the mode's row; nil for the list itself.
    let open: (CustomMode?) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            Button { self.open(nil) } label: {
                // 4.7: the header's words alone (no pencil), at the rows' edge.
                HStack(spacing: Space.s) {
                    Text(title)
                        .textStyle(.body)
                        .foregroundStyle(.primary)
                        .lineLimit(1)
                        .fitProbe(title, .body)
                        .layoutPriority(1)
                    Spacer(minLength: 0)
                    if isMarkedShown, let markedApp { legend(markedApp) }
                }
                .padding(.horizontal, Space.s)
                .padding(.vertical, Space.xs)
                .contentShape(Rectangle())
            }
            .buttonStyle(HoverButtonStyle())
            .accessibilityLabel(title)
            .help(L("在「模式」里设置", "Set in Modes"))
            if let front, !isMarkedShown {
                // Under the title, at the rows' text edge: what the app in front runs, when no row shows it.
                Text(front)
                    .textStyle(.caption)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                    .fitProbe(front, .caption)
                    .padding(.horizontal, Space.s)
            }
            VStack(spacing: 1) {
                ForEach(rows) { row in
                    rowButton(row.mode, keys: row.keys)
                }
                if hasMore {
                    allButton
                }
            }
        }
    }

    /// Whether the mode that the app in front runs has a row here.
    private var isMarkedShown: Bool { rows.contains { $0.id == marked } }

    /// "Runs in Mail" at the end of the title's line, plain secondary text: what the check on a row below says (WO-204; 4.7:
    /// no bullet). The row's own label says it for VoiceOver.
    private func legend(_ app: String) -> some View {
        let text = L("在「\(app)」里运行", "Runs in \(app)")
        return Text(text)
            .textStyle(.caption)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(1)
            .truncationMode(.tail)
            .fitProbe(text, .caption)
            .accessibilityHidden(true)
    }

    /// "All modes ›", at the rows' text edge: a click to Modes › Modes.
    private var allButton: some View {
        let title = L("全部模式", "All modes")
        let text = title + "\u{00A0}›"
        return Button { self.open(nil) } label: {
            HStack(spacing: Space.s) {
                MenuCheck(isOn: false) // at the names' edge
                Text(text)
                    .textStyle(.caption)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
                    .fitProbe(text, .caption)
                Spacer(minLength: 0)
            }
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.xs)
            .frame(maxWidth: .infinity, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(HoverButtonStyle())
        .accessibilityLabel(title)
        .help(L("在「模式」里设置", "Set in Modes"))
    }

    private func rowButton(_ mode: CustomMode, keys: [String]?) -> some View {
        let keyText = keys.map { $0.joined(separator: " + ") } ?? L("未设置", "Not set")
        let isMarked = marked != nil && marked == mode.id
        let app = markedApp ?? ""
        let runsHere = L("在「\(app)」里运行", "Runs in \(app)")
        return Button { self.open(mode) } label: {
            HStack(spacing: Space.s) {
                // 4.8: the check in a leading column, as a menu marks its item; the keys stay at the end.
                MenuCheck(isOn: isMarked)
                // Whole, on up to two lines: a name is at most 24 characters (`CustomModes.nameLimit`).
                Text(mode.name)
                    .textStyle(.body)
                    .foregroundStyle(.primary)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                    .fitProbe(mode.name, .body)
                Spacer(minLength: Space.s)
                if let keys {
                    // Plain text, as a menu shows a shortcut (4.3: no boxed caps).
                    Text(keys.joined())
                        .textStyle(.caption)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(1)
                        .fixedSize()
                } else {
                    Text(L("未设置", "Not set"))
                        .textStyle(.caption)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(1)
                        .fixedSize()
                }
            }
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.xs)
            .frame(maxWidth: .infinity, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(HoverButtonStyle())
        .accessibilityLabel(mode.name)
        .accessibilityValue(isMarked ? runsHere + ", " + keyText : keyText)
        .help(isMarked ? mode.name + ListLine.itemSeparator + runsHere : mode.name)
    }
}

/// A row of the panel's modes (4.4, in place of round 9's tiles): the name, and at its end one secondary word, the state
/// or the keys. A switch that's on has a check in the leading column in the accent; a click switches it,
/// or for an action (Ask) runs it.
private struct PanelSwitchRow: View {
    let title: String
    let value: String
    var isOn = false
    /// Whether it's a switch (On or Off for VoiceOver); an action (Ask) is not.
    var switches = true
    /// The tooltip, where the row says less.
    var help: String? = nil
    /// Whether it has the leading check column (the Custom modes count row, a heading, has none).
    var checks = true
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: Space.s) {
                // 4.8: the check in a leading column, as a menu's (round 10 judge); the value stays right-aligned.
                if checks { MenuCheck(isOn: isOn) }
                Text(title)
                    .textStyle(.body)
                    .foregroundStyle(.primary)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                    .fitProbe(title, .body)
                    .layoutPriority(1)
                Spacer(minLength: Space.s)
                Text(value)
                    .textStyle(.caption)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
                    .truncationMode(.middle)
                    .fitProbe(value, .caption)
            }
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.xs)
            .frame(maxWidth: .infinity, minHeight: 28, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(HoverButtonStyle())
        .accessibilityLabel(title)
        .accessibilityValue(switches ? (isOn ? L("开", "On") : L("关", "Off")) : value)
        .accessibilityHint(help ?? "")
        .accessibilityAddTraits(isOn ? .isSelected : [])
        .help(help ?? value)
    }
}

/// A menu's leading check column: the check where `isOn`, else empty room so the names line up.
private struct MenuCheck: View {
    let isOn: Bool

    var body: some View {
        Image(systemName: "checkmark")
            .font(.icon(IconSize.small, weight: .semibold))
            .foregroundStyle(Sheet.accent)
            .frame(width: PanelMetrics.checkColumn, alignment: .leading)
            .opacity(isOn ? 1 : 0)
            .accessibilityHidden(true)
    }
}

/// A command of the panel's band: a short word (4.7), or where the words don't fit a 16 pt outline symbol in a 32 × 32 target, highlighted under the pointer, named
/// by its tooltip (with the shortcut, when there is one) and for VoiceOver; disabled, it fades to 40 %.
private struct BandButton: View {
    let symbol: String
    let title: String
    /// 4.7: a short word in place of the symbol (the tooltip keeps `title`).
    var label: String? = nil
    var shortcut: String? = nil
    let action: () -> Void
    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        Button(action: action) {
            Group {
                if let label {
                    Text(label)
                        .textStyle(.caption)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(1)
                        .fixedSize()
                        .padding(.horizontal, Space.s)
                        .frame(height: PanelMetrics.wordButton)
                } else {
                    Image(systemName: symbol)
                        .font(.icon(IconSize.medium))
                        .foregroundStyle(Sheet.secondary)
                        .frame(width: PanelMetrics.bandButton, height: PanelMetrics.bandButton)
                }
            }
            .opacity(isEnabled ? 1 : 0.4)
            .contentShape(Rectangle())
        }
        .buttonStyle(HoverButtonStyle(cornerRadius: Radius.control))
        .help(shortcut.map { "\(title) (\($0))" } ?? title)
        .accessibilityLabel(title)
    }
}

extension RecentStamp {
    /// A row's short stamp in the app's language (see `Locale.app`): "9:04 PM", "Yesterday", "Wed", "Dec 4",
    /// "Dec 25, 2025"; in German "21:04", "Gestern", "Mi.", "4. Dez.", in Chinese "21:04", "昨天", "周三", "12月4日". The panel's
    /// Recent and Ask's Asked lately (4.0).
    static func text(of date: Date, now: Date = Date()) -> String {
        let stamp = RecentStamp(date, now: now, calendar: .current)
        switch stamp.kind {
        case .time: return date.appFormatted(time: .shortened)
        case .yesterday: return L("昨天", "Yesterday")
        case .weekday: return date.formatted(.dateTime.weekday(.abbreviated).locale(.app))
        case .monthDay: return date.formatted(.dateTime.month(.abbreviated).day().locale(.app))
        case .monthDayYear: return date.formatted(.dateTime.year().month(.abbreviated).day().locale(.app))
        }
    }
}

/// A dictation in one line, Maccy-dense: its text truncated at the end and a short stamp at the trailing edge
/// (`RecentStamp`: the time today, "Yesterday", the weekday this week, else the date), so the text keeps the room. Under
/// the pointer (and once copied) the stamp gives way to the copy glyph (and then the check): "Click to copy" says it for
/// every row, and the tooltip has the full date and time.
private struct RecentRow: View {
    let record: DictationRecord
    let copied: Bool
    @State private var hovering = false

    /// The row's tooltip and VoiceOver label: the text (its first 300 characters), then the date, the length and the app
    /// profile, when one applied.
    static func detail(of record: DictationRecord) -> String {
        let text = record.outputText.trimmingCharacters(in: .whitespacesAndNewlines)
        let shown = text.count > 300 ? String(text.prefix(300)) + "…" : text
        var meta = [record.date.appFormatted(date: .abbreviated, time: .shortened), record.duration.durationLabel]
        if let profile = record.profileName { meta.append(profile) }
        return shown + "\n" + meta.joined(separator: ListLine.itemSeparator)
    }

    var body: some View {
        let glyph = copied || hovering
        HStack(spacing: Space.s) {
            Text(record.outputText.asListLine)
                .textStyle(.body)
                .lineLimit(1)
                .truncationMode(.tail)
                // A dictation's start: meant to be cut (WO-72).
                .fitProbe(record.outputText.asListLine, .body, expected: true)
                .foregroundStyle(.primary)
                .frame(maxWidth: .infinity, alignment: .leading)
            ZStack(alignment: .trailing) {
                Text(RecentStamp.text(of: record.date))
                    .textStyle(.caption, numeric: true)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
                    .opacity(glyph ? 0 : 1)
                Image(systemName: copied ? "checkmark.circle.fill" : "doc.on.doc")
                    .font(.icon(IconSize.small))
                    .contentTransition(.symbolEffect(.replace))
                    .animation(Motion.reduced ? nil : Motion.quick, value: copied)
                    .foregroundStyle(copied ? Color.green : Sheet.secondary)
                    .opacity(glyph ? 1 : 0)
            }
            .fixedSize()
        }
        .padding(.horizontal, Space.s)
        .padding(.vertical, Space.xs)
        .frame(maxWidth: .infinity, minHeight: 28, alignment: .leading)
        .onHover { hovering = $0 }
    }
}
