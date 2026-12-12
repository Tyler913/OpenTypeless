import AppKit
import SwiftUI
import TypelessCore

// design-tokens: strict
// design-spacing: strict

/// The panel shown when clicking the menu-bar icon. It says each thing once: the header's pill only while recording or
/// processing, what needs fixing only in its banner, and the app's own mark as its status.
struct MenuPopoverView: View {
    @ObservedObject var controller: SessionController
    @ObservedObject var settings = AppSettings.shared
    @ObservedObject var history = HistoryStore.shared
    @ObservedObject var updater = Updater.shared
    @ObservedObject var permissions = PermissionsMonitor.shared
    @ObservedObject var usage = UsageStore.shared
    /// Opens the settings window on a page; it closes the panel itself, at once, first (WO-28).
    let openSettings: (SettingsPage?) -> Void
    let close: () -> Void
    /// Snapshots only (`UISnapshots`): the state to draw instead of the controller's, held still as with Reduce Motion,
    /// so CI sees the recording and processing looks. Nil in the app.
    var snapshotState: SessionController.State? = nil
    @State private var copiedID: String?

    private var state: SessionController.State { snapshotState ?? controller.state }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.m) {
            header
            statusModule
            todayLine
            spendModule
            warnings
            if hasRecent {
                Divider()
                recent
            }
            Divider()
            footer
        }
        .padding(Space.m)
        .frame(width: 340)
        .id(settings.appLanguage)
    }

    // MARK: Sections

    private var header: some View {
        HStack(spacing: Space.s) {
            AppTile(size: 30)
            Text("OpenTypeless").textStyle(.headline)
            Spacer()
            // A pill only while something is under way; what needs setting up is said once, by its banner below.
            switch state {
            case .idle: EmptyView()
            case .recording: StatusPill(text: L("录音中", "Recording"), color: Brand.voice)
            case .processing: StatusPill(text: L("处理中", "Processing"), color: Brand.caret)
            }
        }
    }

    /// What the app is doing, as a Control Center module: the app's mark in a neutral circle, coloured by the state
    /// (ink at rest, amber bars while recording, a crimson caret and ring while processing), and how to dictate.
    private var statusModule: some View {
        HStack(spacing: Space.m) {
            StatusMark(state: state, still: snapshotState != nil)
            VStack(alignment: .leading, spacing: Space.xs) {
                switch state {
                case .idle:
                    // Space.s each side of the keycap, so it reads as a key in the sentence rather than crowding it.
                    HStack(spacing: Space.s) {
                        Text(L("按住", "Hold"))
                        KeyCaps(caps: settings.hotkey.keyCaps)
                        Text(L("说话", "and speak"))
                    }
                    .textStyle(.headline)
                case .recording:
                    Text(L("录音中", "Recording")).textStyle(.headline)
                case .processing:
                    Text(L("处理中", "Processing")).textStyle(.headline)
                }
                Text(L("轻点一下进入免手持 · Esc 取消", "Tap once for hands-free · Esc to cancel"))
                    .textStyle(.caption)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
            }
            .accessibilityElement(children: .combine)
            Spacer(minLength: 0)
        }
        .padding(Space.m)
        .background(RoundedRectangle(cornerRadius: Radius.card, style: .continuous).fill(Color.primary.opacity(0.05)))
    }

    /// Today in one line, once there has been a dictation today: the words and the time they saved. Text, not a chart, so
    /// the panel stays as short as a menu.
    @ViewBuilder private var todayLine: some View {
        let wpm = Double(min(300, max(10, settings.typingWordsPerMinute)))
        if let summary = UsageFormat.today(usage.ledger.today(CalendarDay(Date())), wordsPerMinute: wpm) {
            HStack(spacing: Space.s) {
                Text(L("今天", "Today"))
                    .font(TextStyle.caption.font().weight(.semibold)) // a weight variant of caption, as "Recent"
                    .foregroundStyle(.secondary)
                Spacer(minLength: Space.s)
                Text(summary)
                    .textStyle(.caption, numeric: true)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }
            .padding(.horizontal, Space.s) // the Recent rows' inset, so the label and the rows' text share one edge
            .accessibilityElement(children: .combine)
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
            .padding(.horizontal, Space.m)
            .padding(.vertical, Space.s)
            .background(RoundedRectangle(cornerRadius: Radius.card, style: .continuous).fill(Color.primary.opacity(0.05)))
        }
    }

    private var hasRecent: Bool { history.records.contains { !$0.outputText.isEmpty } }

    @ViewBuilder private var warnings: some View {
        let items = setupIssues
        if !items.isEmpty || failedRecord != nil || updater.update != nil {
            VStack(spacing: Space.s) {
                ForEach(items, id: \.text) { item in
                    // The triangle in the system's own yellow (multicolor, see `Banner`).
                    Banner(symbol: "exclamationmark.triangle.fill", color: Brand.warning, text: item.text) {
                        Button(L("设置", "Fix")) { openSettings(item.page) }.controlSize(.small)
                    }
                }
                if let failed = failedRecord {
                    Banner(symbol: "arrow.clockwise.circle.fill", color: .red,
                           text: L("上一次转写失败（\(failed.duration.durationLabel) 录音已保存）",
                                   "Last dictation failed (\(failed.duration.durationLabel) recording saved)")) {
                        Button(L("重试", "Retry")) { close(); controller.retry(failed, paste: true) }.controlSize(.small)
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

    @ViewBuilder private var recent: some View {
        let records = Array(history.records.filter { !$0.outputText.isEmpty }.prefix(5))
        VStack(alignment: .leading, spacing: Space.xs) {
            HStack {
                Text(L("最近", "Recent"))
                    .font(TextStyle.caption.font().weight(.semibold)) // a weight variant of caption, never another size
                    .foregroundStyle(.secondary)
                Spacer()
                if !records.isEmpty {
                    Text(L("点击复制", "Click to copy")).textStyle(.caption).foregroundStyle(.tertiary)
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

    /// The panel's commands, as rows like a menu-bar extra's (Wi-Fi, Bluetooth): an outline symbol and a title.
    private var footer: some View {
        VStack(spacing: 0) {
            MenuRow(symbol: "gearshape", title: L("设置", "Settings")) { openSettings(nil) }
            MenuRow(symbol: "clock", title: L("历史", "History")) { openSettings(.history) }
            MenuRow(symbol: ShortcutAction.openScratchpad.symbol, title: L("草稿本", "Scratchpad"),
                    shortcut: settings.shortcut(for: .openScratchpad)?.displayName) {
                close()
                ScratchpadWindowController.shared.show()
            }
            pasteLastButton
            undoLastButton
            Divider().padding(.vertical, Space.xs)
            MenuRow(symbol: "power", title: L("退出 OpenTypeless", "Quit OpenTypeless")) { NSApp.terminate(nil) }
        }
    }

    /// Puts the newest dictation at the cursor of the app that had focus before the panel opened (see
    /// `SessionController.pasteLastDictation`); its tooltip shows the shortcut, when there is one.
    private var pasteLastButton: some View {
        let action = ShortcutAction.pasteLastDictation
        return MenuRow(symbol: action.symbol, title: action.title, shortcut: settings.shortcut(for: action)?.displayName) {
            close()
            controller.pasteLastDictation(releasing: nil)
        }
        .disabled(state != .idle || history.records.isEmpty)
    }

    /// Takes back what the last dictation put at the cursor of the app that had focus before the panel opened (see
    /// `SessionController.undoLastInsertion`).
    private var undoLastButton: some View {
        let action = ShortcutAction.undoLastInsertion
        return MenuRow(symbol: action.symbol, title: action.title, shortcut: settings.shortcut(for: action)?.displayName) {
            close()
            controller.undoLastInsertion(releasing: nil)
        }
        .disabled(state != .idle || controller.lastInsertion == nil)
    }

    // MARK: Helpers

    private var setupIssues: [SetupIssue] { SetupIssue.current(settings: settings, permissions: permissions) }

    /// The last dictation, when it failed. A transcribed file is retried from History instead: its text is never pasted.
    private var failedRecord: DictationRecord? {
        // An edit of a selection can't be run again without its selection.
        guard state == .idle, let last = history.records.first, !last.isFile,
              last.status == .failed, last.hasAudio, !last.isCommand else { return nil }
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

/// The status module's mark: the brand's voice bars and caret (`VoiceBars`) in a neutral circle. At rest all ink; while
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
        .frame(width: 34, height: 34)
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
                Circle().fill(Color.primary.opacity(0.07))
                VoiceBars(size: 22, barColor: bars, caretColor: caret)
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

    /// The row's short stamp in the app's language (see `Locale.app`): "9:04 PM", "Yesterday", "Wed", "Dec 4",
    /// "Dec 25, 2025"; in German "21:04", "Gestern", "Mi.", "4. Dez.", in Chinese "21:04", "昨天", "周三", "12月4日".
    static func stamp(of date: Date, now: Date = Date()) -> String {
        let stamp = RecentStamp(date, now: now, calendar: .current)
        switch stamp.kind {
        case .time: return date.appFormatted(time: .shortened)
        case .yesterday: return L("昨天", "Yesterday")
        case .weekday: return date.formatted(.dateTime.weekday(.abbreviated).locale(.app))
        case .monthDay: return date.formatted(.dateTime.month(.abbreviated).day().locale(.app))
        case .monthDayYear: return date.formatted(.dateTime.year().month(.abbreviated).day().locale(.app))
        }
    }

    var body: some View {
        let glyph = copied || hovering
        HStack(spacing: Space.s) {
            Text(record.outputText.onOneLine)
                .textStyle(.body)
                .lineLimit(1)
                .truncationMode(.tail)
                .foregroundStyle(.primary)
                .frame(maxWidth: .infinity, alignment: .leading)
            ZStack(alignment: .trailing) {
                Text(Self.stamp(of: record.date))
                    .textStyle(.caption, numeric: true)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
                    .opacity(glyph ? 0 : 1)
                Image(systemName: copied ? "checkmark.circle.fill" : "doc.on.doc")
                    .font(.icon(IconSize.small))
                    .contentTransition(.symbolEffect(.replace))
                    .animation(Motion.reduced ? nil : Motion.quick, value: copied)
                    .foregroundStyle(copied ? Color.green : Color.secondary)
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

/// A command in the panel, as in a menu: an outline symbol, its title, and its shortcut at the end, highlighted under the
/// pointer.
private struct MenuRow: View {
    let symbol: String
    let title: String
    var shortcut: String? = nil
    let action: () -> Void
    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        Button(action: action) {
            HStack(spacing: Space.s) {
                Image(systemName: symbol)
                    .font(.icon(IconSize.regular))
                    .foregroundStyle(.secondary)
                    .frame(width: 20, height: 20)
                Text(title).textStyle(.body)
                Spacer(minLength: Space.s)
                if let shortcut {
                    Text(shortcut).textStyle(.caption).foregroundStyle(.tertiary)
                }
            }
            .opacity(isEnabled ? 1 : 0.45)
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.xs)
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .buttonStyle(HoverButtonStyle(cornerRadius: 7))
    }
}
