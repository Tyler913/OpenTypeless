import AppKit
import Combine
import SwiftUI
import TypelessCore

// design-tokens: strict
// design-spacing: strict

/// The panel shown when clicking the menu-bar icon (round 9 §4.10; 4.10: on the settings pages' ground, each part a white card
/// on it, the hold card in the capsule's near-black at the head of them). Top to bottom: the header (the app, Settings), the
/// hold card (how to dictate or what's under way, the live line, today's figures), what needs fixing, the last three
/// dictations (WO-193: the part used most, so it's right under the status), the four actions and your modes, this month's
/// spend, Clean-up's strengths, and a band of commands. It says each thing once: the state only on the hold card (round
/// 9b judge: a header pill said "Recording" a second time), what needs fixing only in its banner.
struct MenuPopoverView: View {
    @ObservedObject var controller: SessionController
    @ObservedObject var settings = AppSettings.shared
    @ObservedObject var history = HistoryStore.shared
    @ObservedObject var updater = Updater.shared
    @ObservedObject var permissions = PermissionsMonitor.shared
    @ObservedObject var usage = UsageStore.shared
    /// The app in front, for the Your modes tile's "● Runs in Mail" (WO-154, WO-204).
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
        VStack(spacing: 0) {
            // One box, the hold card; the rest stands on the panel itself, told apart by its labels and the room between,
            // every part's left edge the hold card's (4.10: a card for each part was boxes all the way down).
            VStack(alignment: .leading, spacing: Space.l) {
                VStack(alignment: .leading, spacing: Space.s) {
                    header
                    holdCard
                }
                warnings
                if hasRecent { recent }
                modes
                spendModule
                PanelCleanUpRow(strength: $settings.polishStrength)
            }
            .padding(.top, Space.s)
            .padding([.horizontal, .bottom], Space.l)
            // The commands in a band along the bottom, under a hairline.
            band
                .padding(Space.s)
                .overlay(alignment: .top) { Rectangle().fill(Sheet.hairline).frame(height: 1).accessibilityHidden(true) }
        }
        .frame(width: StatusPopover.width)
        // The settings cards' white, past the content's edges too, so the popover's arrow has it.
        .background { Sheet.panel.padding(-Space.xxxl) }
        .id(settings.appLanguage)
    }

    // MARK: Sections

    /// The app's tile and name, and Settings at the end (round 9: the gear moved here from the commands). The state is
    /// the hold card's, just under it: amber bars while recording, the crimson caret and ring while processing.
    private var header: some View {
        HStack(spacing: Space.s) {
            AppTile(size: PanelMetrics.appTile)
            Text("OpenTypeless").textStyle(.headline)
            Spacer(minLength: Space.s)
            Button { openSettings(nil) } label: {
                Image(systemName: "gearshape")
                    .font(.icon(IconSize.medium))
                    .foregroundStyle(Sheet.secondary)
                    .frame(width: PanelMetrics.bandButton, height: PanelMetrics.bandButton)
                    .contentShape(Rectangle())
            }
            .buttonStyle(HoverButtonStyle(cornerRadius: Radius.control))
            // Its glyph on the hold card's edge.
            .padding(.trailing, -Space.s)
            .help(L("设置", "Settings"))
            .accessibilityLabel(L("设置", "Settings"))
        }
        .frame(minHeight: PanelMetrics.header)
    }

    /// What the app is doing, on the capsule's near-black (4.10: it was one grey card among the others): the app's mark in a
    /// circle, coloured by the state (white at rest, amber bars while recording, a crimson caret and ring while processing), how to dictate and the live
    /// line (`PanelLiveLine`); under a hairline, today's figures.
    ///
    /// WO-182: it's as tall in every state, so nothing under it moves under the pointer when a recording starts: every
    /// line it can show is laid out in it, hidden, and what's true now stands in the middle of that.
    private var holdCard: some View {
        VStack(spacing: 0) {
            HStack(spacing: Space.m) {
                StatusMark(state: state, still: snapshotState != nil)
                ZStack(alignment: .leading) {
                    ForEach(PanelLiveLine.every(key: settings.hotkey.displayName), id: \.self) { line in
                        VStack(alignment: .leading, spacing: Space.xs) {
                            holdTitle
                            PanelLiveLine.text(line)
                        }
                        .hidden()
                        .accessibilityHidden(true)
                    }
                    VStack(alignment: .leading, spacing: Space.xs) {
                        stateTitle
                        PanelLiveLine(state: state, controller: controller, key: settings.hotkey.displayName,
                                      still: snapshotState != nil)
                    }
                    .accessibilityElement(children: .combine)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            .padding(Space.l)
            Rectangle().fill(HUDColors.stroke).frame(height: 1).padding(.horizontal, Space.l).accessibilityHidden(true)
            todayLine
                .padding(.horizontal, Space.l)
                .padding(.vertical, Space.s)
                .accessibilityElement(children: .combine)
        }
        .foregroundStyle(Sheet.primary)
        // Dark whatever the mode: its text and key caps take their dark values from it.
        .environment(\.colorScheme, .dark)
        .background {
            let shape = RoundedRectangle(cornerRadius: Sheet.panelRadius, style: .continuous)
            shape.fill(Sheet.hero).overlay(shape.strokeBorder(HUDColors.stroke, lineWidth: 1))
        }
    }

    /// "Hold Fn and speak". Space.s each side of the keycap, so it reads as a key in the sentence rather than crowding it.
    private var holdTitle: some View {
        HStack(spacing: Space.s) {
            Text(L("按住", "Hold"))
            KeyCaps(caps: settings.hotkey.keyCaps)
            Text(L("说话", "and speak"))
        }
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

    /// Today's figures at the hold card's foot: "Today" and, at its end, "433 words · 1 min saved" (round 9: on the hold card,
    /// in place of a row of their own), or that there are none yet, so the card is as tall before the day's first dictation
    /// as after it (WO-182).
    private var todayLine: some View {
        let wpm = Double(min(300, max(10, settings.typingWordsPerMinute)))
        let summary = UsageFormat.today(usage.ledger.today(CalendarDay(Date())), wordsPerMinute: wpm)
        return HStack(spacing: Space.s) {
            Text(summary == nil ? L("今天还没有听写", "No dictations yet today") : L("今天", "Today"))
                .textStyle(.caption)
                .foregroundStyle(Sheet.secondary)
            Spacer(minLength: 0)
            if let summary {
                Text(summary).textStyle(.caption, numeric: true).foregroundStyle(Sheet.primary)
            }
        }
        .lineLimit(1)
    }

    /// The four actions two by two, in Home's order (`HomeMode.panel`, WO-106: one list for both): Ask, which asks or
    /// lands on its key, and Edit selection, Translate and Live preview, which switch on and off with a click. A tile
    /// that's on has its glyph on solid ink. Then your own modes.
    private var modes: some View {
        let tiles = HomeMode.panel
        return VStack(alignment: .leading, spacing: Space.xs) {
            PanelPartLabel(title: HomeMode.sectionTitle, hint: nil)
            ForEach(Array(stride(from: 0, to: tiles.count, by: 2)), id: \.self) { start in
                HStack(spacing: Space.s) {
                    ForEach(tiles[start..<min(start + 2, tiles.count)], id: \.self) { mode in
                        modeTile(mode)
                    }
                }
                // Each row as tall as its taller tile, when a title takes two lines.
                .fixedSize(horizontal: false, vertical: true)
                .padding(.horizontal, -Space.s)
            }
            yourModes.padding(.horizontal, -Space.s)
        }
    }

    /// The speaker's own modes across the panel. With none made, "New mode" in a row (WO-182: a tile saying "Your
    /// modes · 0" took as much room as a mode); with some made but none on, one tile (WO-125), "Your modes · 3". Both open
    /// Modes › Modes. WO-154: with some on, a small list of them, in the speaker's order and at most `CustomModes.limit`, so
    /// it's bounded (`PanelModeList`): each row the mode's name, on up to two lines, and its key as
    /// Modes shows it, a click opening the mode's page there. On the title's line, "● Runs in Mail" when the
    /// app in front has a profile whose mode runs (`AppProfile.frontMode`), and that mode's row has the same dot (WO-160).
    /// WO-193: at most three rows (`PanelModeList.shown`), then "All modes ›" landing on Modes › Modes.
    @ViewBuilder private var yourModes: some View {
        let count = settings.customModes.count
        let title = L("你的模式", "Your modes") + " · " + LocalNumbers.current.count(count)
        let rows = PanelModeList.rows(modes: settings.customModes, slots: settings.customModeSlots)
        if count == 0 {
            newModeLine
        } else if rows.isEmpty {
            PanelModeTile(title: title, caption: L("在「模式」里设置", "Set in Modes"), symbol: "square.and.pencil", page: .modes,
                          isOn: false, switches: false) {
                openLanded(Self.yourModesAnchor)
            }
            .fixedSize(horizontal: false, vertical: true)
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

    /// "New mode" as a row under the tiles: a plus in a circle as theirs and a chevron at the end.
    private var newModeLine: some View {
        let title = L("新建模式", "New mode")
        return Button { openLanded(Self.yourModesAnchor) } label: {
            HStack(spacing: Space.s) {
                PanelGlyph(symbol: "plus", color: Brand.ink)
                Text(title)
                    .textStyle(.body)
                    .foregroundStyle(Sheet.primary)
                    .lineLimit(1)
                    .fitProbe(title, .body)
                Spacer(minLength: 0)
                Image(systemName: "chevron.right")
                    .font(.icon(IconSize.small, weight: .semibold))
                    .imageScale(.small)
                    .foregroundStyle(Sheet.secondary)
            }
            .padding(.horizontal, Space.s)
            .frame(maxWidth: .infinity, minHeight: PanelMetrics.headRow, alignment: .leading)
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
        SettingsAnchor(page: .modes, section: HomeMode.sectionTitle, row: L("你的模式", "Your modes"))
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

    /// A tile of the four: Ask's, or a mode's switch.
    @ViewBuilder private func modeTile(_ mode: HomeMode) -> some View {
        if mode == .ask {
            askTile
        } else {
            let setting = mode.setting(settings)
            PanelModeTile(title: mode.title, caption: panelCaption(mode), symbol: mode.symbol, page: mode.page,
                          isOn: setting?.wrappedValue ?? false, whole: mode == .translate ? translationCaption : nil) {
                if let setting { setting.wrappedValue.toggle() }
            }
        }
    }

    /// A switch's caption: Translate's keys and language, Edit selection's chord, a mode's fixed line.
    private func panelCaption(_ mode: HomeMode) -> String {
        switch mode {
        case .translate: return shortTranslationCaption
        case .editSelection: return settings.hotkey.displayName + " + " + settings.commandChord.keyCap
        default: return mode.fixedCaption ?? ""
        }
    }

    /// Ask, the first of the four (WO-98: a mode, not a hidden shortcut): its keys, and a click asks
    /// hands-free, the recording ending with the Ask key or the capsule's ↑ and the answer in its card (see
    /// `SessionController.askRequested`). With no key yet, "Set a key" opens Ask's page in Modes, as Home's
    /// tile does (WO-104, WO-194).
    /// Never "on": it's an action, so it keeps the off fill.
    private var askTile: some View {
        let action = ShortcutAction.ask
        let keys = settings.shortcut(for: action)
        return PanelModeTile(title: HomeMode.ask.title, caption: keys?.displayName ?? HomeMode.setAKey,
                             symbol: HomeMode.ask.symbol, page: HomeMode.ask.page, isOn: false, switches: false) {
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

    /// `translationCaption`, or what fits one line of the tile (WO-204: "+ ⇧ → Englisch"); the tooltip has all of it.
    private var shortTranslationCaption: String {
        let id = settings.translationLanguage == AppSettings.otherTranslationLanguage
            ? settings.translationOtherLanguage : settings.translationLanguage
        guard let target = TranslationTarget(id) else { return translationCaption }
        let chord = settings.translationChord.keyCap
        let tile: CGFloat = (StatusPopover.width - 2 * Space.l + Space.s) / 2
        let room: CGFloat = tile - 2 * Space.s - PanelMetrics.glyphCircle - Space.s
        let font = NSFont.systemFont(ofSize: TextStyle.caption.size)
        return target.panelCaption(keys: settings.hotkey.displayName + " + " + chord, chord: chord) { text in
            // A point for rounding.
            (text as NSString).size(withAttributes: [.font: font]).width + 1 <= room
        }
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
        }
    }

    /// Opens the settings window landed on `anchor`; the page alone where the panel was given no way to land.
    private func openLanded(_ anchor: SettingsAnchor) {
        if let openSettingsAt { openSettingsAt(anchor) } else { openSettings(anchor.page) }
    }

    private var hasRecent: Bool { history.records.contains { !$0.outputText.isEmpty } }

    @ViewBuilder private var warnings: some View {
        let items = setupIssues
        if !items.isEmpty || failedRecord != nil || updater.update != nil {
            VStack(spacing: Space.s) {
                ForEach(items, id: \.text) { item in
                    // The triangle in the system's own yellow (multicolor) on a wash of it (`Banner`), with Fix as an ink
                    // button (round 9b judge: a grey card with a grey mini button read as disabled).
                    Banner(symbol: "exclamationmark.triangle.fill", color: Brand.warning, text: item.text) {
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
            PanelPartLabel(title: L("最近", "Recent"), hint: records.isEmpty ? nil : L("点击复制", "Click to copy"))
            VStack(spacing: 0) {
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
            // The rows' hover fill reaches past their text, which stands on the panel's edge line.
            .padding(.horizontal, -Space.s)
        }
    }

    /// The commands, as a band of icon buttons (round 9, the same on both platforms): History, Scratchpad, Paste last
    /// dictation and Undo last insertion together at the start, Quit alone at the end. Each is named by its tooltip (with
    /// its shortcut, when it has one) and for VoiceOver; the status item's right-click menu still lists them by name.
    /// Every glyph is an outline: Paste last is the bare clipboard here (round 9b judge: `doc.on.clipboard` drew heavy).
    private var band: some View {
        HStack(spacing: Space.xs) {
            BandButton(symbol: "clock", title: L("历史", "History")) { openSettings(.history) }
            BandButton(symbol: ShortcutAction.openScratchpad.symbol, title: L("草稿本", "Scratchpad"),
                       shortcut: settings.shortcut(for: .openScratchpad)?.displayName) {
                close()
                ScratchpadWindowController.shared.show()
            }
            pasteLastButton
            undoLastButton
            Spacer(minLength: Space.s)
            BandButton(symbol: "power", title: L("退出 OpenTypeless", "Quit OpenTypeless")) { NSApp.terminate(nil) }
        }
    }

    /// Puts the newest dictation at the cursor of the app that had focus before the panel opened (see
    /// `SessionController.pasteLastDictation`); its tooltip shows the shortcut, when there is one.
    private var pasteLastButton: some View {
        let action = ShortcutAction.pasteLastDictation
        return BandButton(symbol: "clipboard", title: action.title, shortcut: settings.shortcut(for: action)?.displayName) {
            close()
            controller.pasteLastDictation(releasing: nil)
        }
        .disabled(state != .idle || history.records.isEmpty)
    }

    /// Takes back what the last dictation put at the cursor of the app that had focus before the panel opened (see
    /// `SessionController.undoLastInsertion`).
    private var undoLastButton: some View {
        let action = ShortcutAction.undoLastInsertion
        return BandButton(symbol: action.symbol, title: action.title, shortcut: settings.shortcut(for: action)?.displayName) {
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
    static let header: CGFloat = 32
    static let appTile: CGFloat = 22
    static let bandButton: CGFloat = 32
    static let modeTile: CGFloat = 48
    /// The circle a tile's glyph stands in, and the glyphs' column of the rows under the tiles.
    static let glyphCircle: CGFloat = 28
    /// A row of Recent and of Your modes.
    static let row: CGFloat = 32
    /// A row with a circle in it: New mode, Your modes.
    static let headRow: CGFloat = 40
    static let holdMark: CGFloat = 40
    static let recentRows = 3
}

/// The name of a part of the panel over it ("Recent", "Clean-up"), and at the line's end what it may say about it.
private struct PanelPartLabel: View {
    let title: String
    let hint: String?

    var body: some View {
        HStack(spacing: Space.s) {
            Text(title).font(TextStyle.caption.font().weight(.semibold)) // a weight variant of caption, never another size
            Spacer(minLength: 0)
            if let hint { Text(hint).textStyle(.caption) }
        }
        .foregroundStyle(Sheet.secondary)
    }
}

/// A glyph in a circle of the panel: solid ink with the glyph filled on it where what it's for is on, else a pale grey.
private struct PanelGlyph: View {
    let symbol: String
    let color: Color
    var isOn = false

    var body: some View {
        Image(systemName: symbol)
            .symbolVariant(isOn ? .fill : .none)
            .font(.icon(IconSize.medium))
            .foregroundStyle(isOn ? Brand.onInk : color)
            .frame(width: PanelMetrics.glyphCircle, height: PanelMetrics.glyphCircle)
            .background(Circle().fill(isOn ? Brand.ink : Brand.tile))
            .accessibilityHidden(true)
    }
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

    static var rest: String { L("轻点一下进入免手持 · Esc 取消", "Tap once for hands-free · Esc to cancel") }

    /// "Release to finish · Esc to cancel"; hands-free "Tap Fn to finish · Esc to cancel".
    static func recording(handsFree: Bool, key: String) -> String {
        let finish = handsFree ? L("轻点 \(key) 结束", "Tap \(key) to finish") : L("松开结束", "Release to finish")
        return finish + " · " + L("Esc 取消", "Esc to cancel")
    }

    /// "Transcribing… · Esc to cancel", then "Cleaning up… · Esc to cancel".
    static func processing(cleaningUp: Bool) -> String {
        (cleaningUp ? L("正在整理…", "Cleaning up…") : L("正在转写…", "Transcribing…")) + " · " + L("Esc 取消", "Esc to cancel")
    }
}

/// Clean-up across the panel (WO-182): its name as a label, as Recent's, and its four strengths on a track of segments under
/// it, one click each, the same setting as Style's (`AppSettings.polishStrength`).
private struct PanelCleanUpRow: View {
    @Binding var strength: PolishStrength

    var body: some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            PanelPartLabel(title: L("整理", "Clean-up"), hint: nil)
                .accessibilityHidden(true) // the group's own label
            segments
        }
        .accessibilityElement(children: .contain)
        .accessibilityLabel(L("整理", "Clean-up"))
    }

    /// The four, drawn as the settings pages' segments (`SheetSegmented`) and as wide as the row gives them.
    private var segments: some View {
        PanelSegmentRow(padding: Space.s, spacing: 2) {
            ForEach(PolishStrength.allCases) { option in
                segment(option)
            }
        }
        .segmentTrack()
    }

    private func segment(_ option: PolishStrength) -> some View {
        let chosen = option == strength
        return Button { strength = option } label: {
            Text(option.displayName)
                .textStyle(.detail)
                .foregroundStyle(chosen ? Sheet.primary : Sheet.secondary)
                .lineLimit(1)
                .fitProbe(option.displayName, .detail)
                .frame(maxWidth: .infinity)
                .frame(height: Sheet.controlHeight - 4)
                .background {
                    if chosen { SegmentThumb() }
                }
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

/// The panel's Your modes with modes on (WO-154): "Your modes · 3" with the sparkles in
/// Modes' hue (a click opens Modes › Modes, as the tile with none does), at its end "● Runs in Mail" when
/// the app in front runs a mode ("In Mail: Email reply" under it when that mode has no row here), then one row a
/// mode: its name and its keys (or "Not set"). Each row is a click to that mode's row in Modes. The tile is as tall as its rows, of which there are at most `PanelModeList.most`;
/// with more modes, "All modes ›" under them (WO-193; a click opens Modes › Modes, as the title does); the
/// row of the mode the app in front runs has the legend's small dot in the glyph's column, so it adds no height.
private struct YourModesList: View {
    let title: String
    let rows: [PanelModeRow]
    /// There are more modes on than `rows`: "All modes ›" stands under them.
    let hasMore: Bool
    let front: String?
    /// The ID of the mode the front line names, whose row has the dot; nil with no line.
    let marked: String?
    /// The app the front line names, for the marked row's "Runs in Mail".
    let markedApp: String?
    /// Lands on the mode's row; nil for the list itself.
    let open: (CustomMode?) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            Button { self.open(nil) } label: {
                HStack(spacing: Space.s) {
                    PanelGlyph(symbol: "square.and.pencil", color: HueGlyph.color(.modes))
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
                .frame(minHeight: PanelMetrics.headRow)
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
                    .padding(.leading, Space.s + PanelMetrics.glyphCircle + Space.s)
                    .padding(.trailing, Space.s)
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

    /// "● Runs in Mail" at the end of the title's line: what the dot on a row below says (WO-204; it was a line of its own,
    /// "In Mail: Email reply", which said the row's name again). The row's own label says it for VoiceOver.
    private func legend(_ app: String) -> some View {
        let text = L("在「\(app)」里运行", "Runs in \(app)")
        return HStack(spacing: Space.xs) {
            dot
            Text(text)
                .textStyle(.caption)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .truncationMode(.tail)
                .fitProbe(text, .caption)
        }
        .accessibilityHidden(true)
    }

    private var dot: some View { Circle().fill(HueGlyph.color(.modes)).frame(width: 6, height: 6) }

    /// "All modes ›", at the rows' text edge: a click to Modes › Modes.
    private var allButton: some View {
        let title = L("全部模式", "All modes")
        let text = title + "\u{00A0}›"
        return Button { self.open(nil) } label: {
            HStack(spacing: Space.s) {
                Text(text)
                    .textStyle(.caption)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
                    .fitProbe(text, .caption)
                    .padding(.leading, PanelMetrics.glyphCircle + Space.s)
                Spacer(minLength: 0)
            }
            .padding(.horizontal, Space.s)
            .frame(maxWidth: .infinity, minHeight: PanelMetrics.row, alignment: .leading)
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
                // The glyph's column: the dot for the mode the app in front runs, empty otherwise.
                ZStack {
                    if isMarked {
                        dot
                    }
                }
                .frame(width: PanelMetrics.glyphCircle)
                .accessibilityHidden(true)
                // Whole, on up to two lines: a name is at most 24 characters (`CustomModes.nameLimit`).
                Text(mode.name)
                    .textStyle(.body)
                    .foregroundStyle(.primary)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                    .fitProbe(mode.name, .body)
                Spacer(minLength: Space.s)
                if let keys {
                    KeyCaps(caps: keys).fixedSize()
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
            .frame(maxWidth: .infinity, minHeight: PanelMetrics.row, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(HoverButtonStyle())
        .accessibilityLabel(mode.name)
        .accessibilityValue(isMarked ? runsHere + ", " + keyText : keyText)
        .help(isMarked ? mode.name + " · " + runsHere : mode.name)
    }
}

/// A mode tile of the panel (round 9): a click switches the mode on or off.
private struct PanelModeTile: View {
    let title: String
    let caption: String
    let symbol: String
    let page: SettingsPage
    let isOn: Bool
    /// Whether it's a switch (On or Off for VoiceOver); an action (Ask) is not.
    var switches = true
    /// The whole caption, for the tooltip and VoiceOver, where the tile says less of it (WO-204).
    var whole: String? = nil
    let toggle: () -> Void

    var body: some View {
        Button(action: toggle) {
            PanelModeTileFace(title: title, caption: caption, symbol: symbol, page: page, isOn: isOn)
        }
        .buttonStyle(.plain)
        .frame(maxWidth: .infinity)
        .accessibilityLabel(title)
        .accessibilityValue(switches ? (isOn ? L("开", "On") : L("关", "Off")) : "")
        .accessibilityHint(whole ?? caption)
        .accessibilityAddTraits(isOn ? .isSelected : [])
        // The whole caption, should its second line still cut it.
        .help(whole ?? caption)
    }
}

/// What a mode tile shows: its glyph in a circle, the title in `body` on up to two lines (round 9b judge: "Auswahl bear…" in
/// German), the state or chord in `caption`; at least 48 tall, growing with a title of two lines. On, the circle is solid
/// ink and the glyph on it filled and white, as the sidebar's chosen place (4.10: a faint grey and a tiny check barely told
/// it from the others); off, the circle is a pale grey. No ring: a 1.5-pt ink ring read as the keyboard focus (round 13b
/// SF-12, WO-64). With Increase Contrast on, the ring comes back.
private struct PanelModeTileFace: View {
    let title: String
    let caption: String
    let symbol: String
    let page: SettingsPage
    let isOn: Bool
    @State private var hovering = false
    @Environment(\.colorSchemeContrast) private var contrast

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
        HStack(spacing: Space.s) {
            PanelGlyph(symbol: symbol, color: HueGlyph.color(page), isOn: isOn)
            VStack(alignment: .leading, spacing: 0) {
                Text(title)
                    .textStyle(.body)
                    .foregroundStyle(.primary)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                    .fitProbe(title, .body)
                // A second line when the caption needs one (round 13c SF-10: "Pendant que vo…"), the row growing with it.
                Text(caption)
                    .textStyle(.caption)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                    .fitProbe(caption, .caption)
            }
            // No Spacer after it (the frame below leads): its spacing took 8 of the room the caption is chosen for
            // (`shortTranslationCaption`), and "Fn + ⇧ → Englisch" stood on two lines (WO-223).
        }
        .padding(.horizontal, Space.s)
        .padding(.vertical, Space.xs)
        .frame(maxWidth: .infinity, minHeight: PanelMetrics.modeTile, maxHeight: .infinity, alignment: .leading)
        .background { if hovering { shape.fill(Sheet.controlFill) } }
        .overlay {
            if isOn, contrast == .increased {
                shape.strokeBorder(Brand.ink, lineWidth: 1.5).allowsHitTesting(false)
            }
        }
        .contentShape(shape)
        .onHover { hovering = $0 }
    }
}

/// An icon button of the panel's band: a 16 pt outline symbol in a 32 × 32 target, highlighted under the pointer, named
/// by its tooltip (with the shortcut, when there is one) and for VoiceOver; disabled, it fades to 40 %.
private struct BandButton: View {
    let symbol: String
    let title: String
    var shortcut: String? = nil
    let action: () -> Void
    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        Button(action: action) {
            Image(systemName: symbol)
                .font(.icon(IconSize.medium))
                .foregroundStyle(Sheet.secondary)
                .frame(width: PanelMetrics.bandButton, height: PanelMetrics.bandButton)
                .opacity(isEnabled ? 1 : 0.4)
                .contentShape(Rectangle())
        }
        .buttonStyle(HoverButtonStyle(cornerRadius: Radius.control))
        .help(shortcut.map { "\(title) (\($0))" } ?? title)
        .accessibilityLabel(title)
    }
}

/// The hold card's mark: the brand's voice bars and caret (`VoiceBars`) in a pale circle. At rest all ink (white there); while
/// recording the bars are amber and breathe; while processing the caret is crimson and a crimson arc turns round the
/// circle once every 1.2 s. With Reduce Motion nothing moves: the bars stay still and the arc stands at 30 %.
private struct StatusMark: View {
    let state: SessionController.State
    /// Held still whatever Reduce Motion says: the snapshots' frames.
    var still = false

    var body: some View {
        // A fresh view per state, so each one starts its own motion as it appears.
        Group {
            switch state {
            case .idle: Mark(bars: Brand.ink, caret: Brand.ink, pulsing: false, ring: false, forcedStill: still)
            case .recording: Mark(bars: Brand.voiceFill, caret: Brand.ink, pulsing: true, ring: false, forcedStill: still)
            case .processing: Mark(bars: Brand.ink, caret: Brand.caret, pulsing: false, ring: true, forcedStill: still)
            }
        }
        .frame(width: PanelMetrics.holdMark, height: PanelMetrics.holdMark)
        .accessibilityHidden(true)
    }

    private struct Mark: View {
        let bars: Color
        let caret: Color
        let pulsing: Bool
        let ring: Bool
        let forcedStill: Bool
        @State private var moving = false

        var body: some View {
            let still = Motion.reduced || forcedStill
            ZStack {
                Circle().fill(HUDColors.stroke)
                VoiceBars(size: 26, barColor: bars, caretColor: caret)
                    .opacity(pulsing && moving ? 0.55 : 1)
                if ring {
                    Circle()
                        .inset(by: 1)
                        .trim(from: 0, to: 0.3)
                        .stroke(Brand.caret, style: StrokeStyle(lineWidth: 2, lineCap: .round))
                        .rotationEffect(.degrees(moving ? 270 : -90))
                }
            }
            .onAppear {
                guard !still else { return }
                if pulsing {
                    withAnimation(Motion.standard.repeatForever(autoreverses: true)) { moving = true }
                } else if ring {
                    withAnimation(.linear(duration: 1.2).repeatForever(autoreverses: false)) { moving = true }
                }
            }
        }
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
        return shown + "\n" + meta.joined(separator: " · ")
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
        .frame(maxWidth: .infinity, minHeight: PanelMetrics.row, alignment: .leading)
        .onHover { hovering = $0 }
    }
}
