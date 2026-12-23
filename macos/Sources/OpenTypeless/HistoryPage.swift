// design-tokens: strict
// design-spacing: strict
import AppKit
import SwiftUI
import TypelessCore
import UniformTypeIdentifiers

/// Every dictation, on the quiet sheet's page (round 11 §4: its colours, its plain title and type, hairlines for cards).
/// The head: the title with its "?", Export and Transcribe File… at its end (also by dropping files on the page). Under
/// it two panes: the list, newest first and grouped by day under quiet day labels, each entry its text over a line of its
/// time and length, a hairline on top of each, under a search field, with how many dictations there are, how much room
/// they take and how long recordings are kept at its foot; and, past a hairline, the selected dictation: its date and
/// facts, its text, and its actions on a bar floating over the text. The page keeps the sheets' column (round 11a) but in
/// a wide window (WO-99), and filter chips under the search show one kind (WO-99).
struct HistoryPage: View {
    @ObservedObject var history: HistoryStore
    @ObservedObject var settings: AppSettings
    let controller: SessionController
    @ObservedObject var files: FileTranscriber
    /// The dictation to open on (WO-219), and what tells that the page has: selected, with its comparison open.
    let wanted: HistoryEntryRequest?
    let taken: () -> Void
    @State private var selection: DictationRecord.ID?
    /// The request last taken, while its dictation is the one selected.
    @State private var opened: HistoryEntryRequest?
    @State private var storageBytes: Int64?
    @State private var query = ""
    /// The filter chip chosen under the search field (WO-99); nil for All. A snapshot can open on one.
    @State private var kindFilter: HistoryKind? = UISnapshots.historyKindFilter
    @State private var exporting = false
    @State private var exported = false
    @State private var exportFailure: String?
    @State private var picking = false
    @State private var dropTargeted = false
    /// What clean-up changed in each dictation shown, compared once while the page is open.
    @StateObject private var comparisons = CleanupComparisons()
    /// What the search field finds, searched off the main thread (WO-56).
    @StateObject private var search = HistorySearch()
    /// ⌘Z anywhere on the page while a delete can be undone, not only with the list focused (WO-79).
    @StateObject private var undoKeys = PageUndoKeys()
    /// What the list shows, worked out once per change (WO-109).
    @StateObject private var listState = HistoryListState()
    /// While the list and the detail go one at a time (WO-114), whether the detail is the one shown: a row clicked (or
    /// Return) shows it, "‹ History", Esc or ⌘[ the list again. A snapshot shows the detail.
    /// A snapshot opens on the detail at the minimum size, as a click on an entry does; `narrow-en-history-list.png`
    /// (WO-125) on the list.
    @State private var detailAlone = UISnapshots.active && !UISnapshots.historyListAlone

    var body: some View {
        // Counted and filtered once per change, not once per redraw (WO-109): the page sits in a `GeometryReader`, so a
        // live resize redraws it on every frame. The kinds are counted in one pass (WO-99), only when the records change,
        // and a chip whose last record has gone falls back to All. The selection is looked up by ID in what's shown.
        let shown = listState.memo.update(history.records, revision: history.revision, matches: search.matches,
                                          matchesRevision: search.revision, chosen: kindFilter)
        let counts = shown.counts
        let kind = shown.kind
        let records = shown.records
        // The sheets' frame (round 11a): `Sheet.columnMax` wide at most, centred, so History's title stands where every
        // settings page's does (`SheetPlacement`) at every width. The scaffold pads `Space.xxl`; the column below adds
        // the rest of `Sheet.padding`. In a window wider than `HistoryWidth.wideWindow` (WO-99) History drops that
        // column, as Mail does: the list gets `HistoryPaneLayout.wideList` and the detail the rest.
        GeometryReader { proxy in
        let wide = HistoryWidth.isWide(page: proxy.size.width)
        PageScaffold(page: .history, scrolls: false, maxWidth: wide ? nil : Sheet.columnMax + 2 * (Sheet.padding - Space.xxl),
                     showsTitle: false) {
            VStack(alignment: .leading, spacing: 0) {
                head(records)
                    .padding(.bottom, Sheet.titleBottom)
                if history.records.isEmpty {
                    emptyState
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                        // The last dictation deleted can still come back (WO-69).
                        .overlay(alignment: .bottom) {
                            undoNote
                                .padding(.bottom, Space.l)
                                .animation(Motion.reduced ? nil : Motion.quick, value: history.undoable?.id)
                        }
                } else {
                    let selected = selectedID(in: shown)
                    // WO-114: the list narrowed where the detail would be under 360, or the two one at a time.
                    // From the page's own width, not measured from the panes (WO-197): a measured width came a layout
                    // late, so opening the page and each step of a resize laid a long dictation out at two widths.
                    let panes = HistoryPaneLayout.panes(width: Double(HistoryWidth.panes(page: proxy.size.width)), wide: wide)
                    let alone = panes.oneAtATime && detailAlone && selected != nil
                    ZStack(alignment: .topLeading) {
                        if !panes.oneAtATime {
                            HistoryPanes(list: CGFloat(panes.list)) {
                                listPane(records, shown: shown, counts: counts, kind: kind, selected: selected,
                                         oneAtATime: false)
                                detailPane(shown, records: records, selected: selected, docked: panes.compact, alone: false)
                            }
                        } else if alone {
                            detailPane(shown, records: records, selected: selected, docked: true, alone: true)
                        } else {
                            listPane(records, shown: shown, counts: counts, kind: kind, selected: selected,
                                     oneAtATime: true)
                        }
                    }
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                    // Esc or ⌘[ (and the View menu's Back) go back to the list while the detail is shown alone.
                    .onExitCommand {
                        if alone { self.detailAlone = false }
                    }
                    .background {
                        if alone {
                            Button { self.detailAlone = false } label: { EmptyView() }
                                .keyboardShortcut("[", modifiers: .command)
                                .opacity(0)
                                .allowsHitTesting(false)
                                .accessibilityHidden(true)
                        }
                    }
                    .frame(maxHeight: .infinity)
                }
            }
            // The sheet's measures (round 11 §1): 40 in from the sides, the title 8 under the toolbar.
            .padding(.horizontal, Sheet.padding - Space.xxl)
            .padding(.top, Sheet.titleTop - Space.xl)
            .frame(maxHeight: .infinity, alignment: .top)
            .foregroundStyle(Sheet.primary, Sheet.secondary)
            .tint(Sheet.accent)
        }
        }
        // The sheet's page under the toolbar too (a colour as a background fills past the safe area by itself).
        .background(Sheet.page)
        .overlay {
            if dropTargeted {
                RoundedRectangle(cornerRadius: 14, style: .continuous)
                    .strokeBorder(Brand.ink, style: StrokeStyle(lineWidth: 2, dash: [6, 4]))
                    .background(RoundedRectangle(cornerRadius: 14, style: .continuous).fill(Brand.ink.opacity(0.06)))
                    .overlay(Label(L("松开即可转写音频或视频文件", "Drop audio or video files to transcribe them"), systemImage: "waveform")
                        .textStyle(.headline).foregroundStyle(Brand.ink))
                    .padding(12)
                    .allowsHitTesting(false)
            }
        }
        // Every file dropped at once is offered; the others are counted as skipped in the import sheet (WO-28).
        .dropDestination(for: URL.self) { urls, _ in
            let anyMedia = urls.contains(where: FileTranscriber.isMedia)
            files.offer(urls)
            return anyMedia
        } isTargeted: { dropTargeted = $0 }
        .fileImporter(isPresented: $picking, allowedContentTypes: FileTranscriber.contentTypes, allowsMultipleSelection: true) { result in
            if case let .success(urls) = result { files.offer(urls) }
        }
        .sheet(isPresented: Binding(get: { !files.offered.isEmpty }, set: { if !$0 { files.offered = [] } })) {
            FileImportSheet(urls: files.offered, skipped: files.skipped, settings: settings) {
                files.transcribe(files.offered, cleanUp: settings.fileCleanUp)
                // The newest record is the last file's: show it.
                selection = nil
            } cancel: {
                files.offered = []
            }
        }
        .onChange(of: settings.historyRetention) { history.applyRetention() }
        // The search's index follows the records (folding only what changed), from when the page opens, so the first
        // keystroke doesn't wait for every dictation to be folded.
        .onAppear {
            search.index(history.records)
            undoKeys.undo = {
                guard self.history.undoable != nil else { return false }
                self.undoDelete()
                return true
            }
            openEntry(wanted)
        }
        .modifier(HistoryEntryRequests(wanted: wanted, selection: selection,
                                       asked: { self.openEntry(self.wanted) },
                                       selected: { if self.selection != self.opened?.record { self.opened = nil } }))
        .pageUndoKeys(undoKeys)
        .onChange(of: history.records) {
            search.index(history.records)
            if search.isActive { search.find(query, debounced: false) }
        }
        .onChange(of: query) { search.find(query, debounced: true) }
        .task(id: history.changeCount) {
            storageBytes = await Task.detached { HistoryStore.storageBytes() }.value
        }
        .alert(L("导出失败", "Couldn't export"), isPresented: Binding(get: { exportFailure != nil }, set: { if !$0 { exportFailure = nil } })) {
            Button(L("好", "OK")) {}
        } message: {
            Text(exportFailure ?? "")
        }
    }

    /// Shows the dictation `request` asks for, its comparison open (WO-219): the search and the chip that may hide it go. One
    /// that has gone meanwhile leaves the page as it is.
    private func openEntry(_ request: HistoryEntryRequest?) {
        guard let request else { return }
        if history.records.contains(where: { $0.id == request.record }) {
            query = ""
            kindFilter = nil
            opened = request
            selection = request.record
            detailAlone = true
        }
        taken()
    }

    // MARK: Panes (WO-114)

    /// The list's pane: the search field, the chips, the list and its foot. One at a time, a click on a row shows the
    /// row's detail alone.
    private func listPane(_ records: [DictationRecord], shown: HistoryListMemo<DictationRecord>.Shown,
                          counts: [HistoryKind: Int], kind: HistoryKind?, selected: DictationRecord.ID?,
                          oneAtATime: Bool) -> some View {
        VStack(spacing: 0) {
            searchField
            kindChips(counts, selected: kind)
            list(records, selected: selected, opens: oneAtATime)
            storageFooter(shown)
        }
    }

    /// The selected dictation's pane. One dictation's detail crossfades into the next's (WO-20); with Reduce Motion it
    /// swaps. No card round it (round 11): a hairline down its leading edge parts it from the list, but for the detail
    /// shown `alone` (WO-114), which has "‹ History" at its top-left instead. `docked`: its action bar under its text.
    private func detailPane(_ shown: HistoryListMemo<DictationRecord>.Shown, records: [DictationRecord],
                            selected: DictationRecord.ID?, docked: Bool, alone: Bool) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            if alone {
                Button { self.detailAlone = false } label: {
                    Text(verbatim: "‹\u{00A0}" + SettingsPage.history.title)
                        .textStyle(.body)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(1)
                        .fitProbe("‹\u{00A0}" + SettingsPage.history.title, .body)
                }
                .buttonStyle(.plain)
                .pointerStyle(.link)
                .padding(.horizontal, Space.l)
                .padding(.top, Space.s)
                .accessibilityLabel(SettingsPage.history.title)
            }
            ZStack {
                if let selected, let record = shown.record(selected) {
                    HistoryDetail(record: record, controller: controller, history: history, files: files,
                                  comparisons: comparisons,
                                  delete: { self.deleteWithUndo(record, in: records) },
                                  select: { id in
                                      // A record the search or the chip hides: they go, so it shows.
                                      if !shown.contains(id) {
                                          self.query = ""
                                          self.kindFilter = nil
                                      }
                                      self.selection = id
                                  },
                                  docked: docked,
                                  opening: opened?.record == record.id ? opened : nil)
                        .id(record.id)
                        .transition(.opacity)
                } else {
                    Color.clear.frame(maxWidth: .infinity, maxHeight: .infinity)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .animation(Motion.reduced ? nil : Motion.standard, value: selected)
            // "Deleted dictation · Undo" just above the detail's floating bar (its 40 and the 16 under it),
            // while the delete can be undone (WO-69).
            .overlay(alignment: .bottom) {
                self.undoNote
                    .padding(.bottom, Space.l + FloatingActionBarMetrics.item + 2 * Space.xs + Space.s)
                    .animation(Motion.reduced ? nil : Motion.quick, value: self.history.undoable?.id)
            }
            .clipped()
        }
        .overlay(alignment: .leading) {
            if !alone {
                Rectangle().fill(Sheet.hairline).frame(width: 1).accessibilityHidden(true)
            }
        }
        // The detail's building blocks as the sheet draws them: its banners outlined, its divider a hairline.
        .environment(\.settingsCards, true)
    }

    // MARK: Toolbar

    /// What the page is for, behind the title's "?".
    private static var help: String { L("每次听写都会保存，失败的可以重试", "Every dictation is saved; failed ones can be retried") }

    /// The head, as a sheet's title row (round 11 §1): the title in `pageTitle` with its "?", Export and Transcribe File…
    /// at its end as the sheet's filled buttons. While History is empty neither shows: there's nothing to export, and the
    /// empty state holds Transcribe File…. How many dictations there are is at the list's foot.
    private func head(_ records: [DictationRecord]) -> some View {
        HStack(alignment: .center, spacing: Space.s) {
            Text(SettingsPage.history.title)
                .textStyle(.pageTitle)
                .foregroundStyle(Sheet.primary)
                .lineLimit(1)
                .accessibilityAddTraits(.isHeader)
            HelpTip(text: Self.help, topic: SettingsPage.history.title)
            Spacer(minLength: Space.m)
            // While History is empty the empty state's own Transcribe File… is the page's one action (round 11a).
            if !history.records.isEmpty {
                exportMenu(records)
                transcribeButton
                    .buttonStyle(SheetButtonStyle())
            }
        }
        .frame(minHeight: Space.xxl)
    }

    /// "128 dictations" ("1 dictation"), in the app's numbers.
    static func countLine(_ count: Int) -> String {
        count == 1 ? L("1 条听写", "1 dictation") : L("\(UsageFormat.count(count)) 条听写", "\(UsageFormat.count(count)) dictations")
    }

    /// "1 question", "3 questions", in the app's numbers.
    static func questionCountLine(_ count: Int) -> String {
        count == 1 ? L("1 个问题", "1 question") : L("\(UsageFormat.count(count)) 个问题", "\(UsageFormat.count(count)) questions")
    }

    /// The foot's count, each kind apart (WO-97): "6 dictations · 1 question", or one kind alone ("7 dictations",
    /// "2 questions"). A question isn't counted as a dictation.
    static func countLine(_ count: Int, questions: Int) -> String {
        let dictations = count - questions
        switch (dictations, questions) {
        case (_, 0): return countLine(dictations)
        case (0, _): return questionCountLine(questions)
        default: return countLine(dictations) + " · " + questionCountLine(questions)
        }
    }

    /// The foot's count of what the list shows (WO-99): under a chip, that kind's own words ("3 edits", "2 files"); under
    /// All or Dictations or Questions, `countLine(_:questions:)`. From the counts kept with the list (WO-109), not by
    /// going over the records again on every redraw.
    static func countLine(_ shown: HistoryListMemo<DictationRecord>.Shown) -> String {
        let count = shown.records.count
        let kind = shown.kind
        let n = UsageFormat.count(count)
        switch kind {
        case .edit?:
            return count == 1 ? L("1 次编辑", "1 edit") : L("\(n) 次编辑", "\(n) edits")
        case .translation?:
            return count == 1 ? L("1 条翻译", "1 translation") : L("\(n) 条翻译", "\(n) translations")
        case .file?:
            return count == 1 ? L("1 个文件", "1 file") : L("\(n) 个文件", "\(n) files")
        default:
            return countLine(count, questions: shown.shownCounts[.question] ?? 0)
        }
    }

    /// What History takes on disk, in the app's language ("90 KB", "90 Ko"); nil while it's being worked out, when the
    /// foot shows the count alone ("7 dictations", not "7 dictations · …", WO-85).
    private var sizeText: String? { storageBytes.map { LocalNumbers.current.bytes($0) } }

    /// Transcribe File…: the head's action, and the empty page's.
    private var transcribeButton: some View {
        Button { picking = true } label: {
            Label(L("转写文件…", "Transcribe file…"), systemImage: "doc.badge.plus").lineLimit(1)
        }
        .fixedSize()
        .help(L("转写语音备忘录、会议录音或视频（也可以直接拖到这里）",
                "Transcribe a voice memo, meeting recording or video (or drop it here)"))
    }

    /// The first run, built like `ContentUnavailableView`: the brand mark's bars, 72 pt in the tertiary colour, a `title2`
    /// title, the two lines, and the one action, Transcribe File…, centred on the page.
    private var emptyState: some View {
        VStack(spacing: Space.s) {
            VoiceBars(size: Self.emptySymbol, barColor: Color(nsColor: .tertiaryLabelColor),
                      caretColor: Color(nsColor: .tertiaryLabelColor))
                .frame(width: Self.emptySymbol, height: Self.emptySymbol)
                .padding(.bottom, Space.xs)
                .accessibilityHidden(true)
            Text(L("还没有听写记录", "No dictations yet"))
                .textStyle(.title2)
                .padding(.bottom, Space.xs)
            Text(L("按住 \(settings.hotkey.displayName) 说话，每次听写都会保存在这里。",
                   "Hold \(settings.hotkey.displayName) and talk. Every dictation is kept here."))
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
            Text(L("也可以把音频或视频文件拖到这里转写。", "You can also drop audio or video files here to transcribe them."))
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
            // 16 under the lines: the stack's 8 and 8 more.
            transcribeButton
                .buttonStyle(SheetButtonStyle())
                .padding(.top, Space.s)
        }
        .multilineTextAlignment(.center)
        // A real lower width, not a fixed size: a stack fixed to its ideal height at whatever width it's offered reports
        // the lines wrapped at almost no width as its minimum height, and a hosting view that honours that minimum
        // holds its window over 2000 pt tall (WO-18 review R1). The page around it gives it the height it needs.
        .frame(minWidth: 280, maxWidth: 420)
    }

    /// The empty state's mark, as on Windows (an empty state's own size, not one of the `IconSize` steps).
    private static let emptySymbol: CGFloat = 72

    /// The list's foot, 36 tall under a hairline: how many dictations there are and how much room History takes
    /// ("128 dictations · 90 KB"), and at its end how long recordings are kept, a quiet menu that changes it. The count
    /// and the size are the facts and always show whole (round 11a): where "Recordings: 1 month" doesn't fit beside them,
    /// the menu says "1 month" after a waveform, which keeps the subject (WO-52), and its tooltip says it in full.
    private func storageFooter(_ shown: HistoryListMemo<DictationRecord>.Shown) -> some View {
        // What the list shows, counted once (WO-99).
        let count = Self.countLine(shown)
        return VStack(spacing: 0) {
            SheetHairline()
            ViewThatFits(in: .horizontal) {
                footerRow(short: false, count: count, inAll: shown.isFiltered)
                footerRow(short: true, count: count, inAll: shown.isFiltered)
            }
            .frame(height: Self.footerHeight - 1)
        }
    }

    /// The foot's line, its retention menu labelled in full or, `short`, with the period alone.
    /// The size is all of History's: under a chip or a search, `inAll`, it says so ("3 edits · 111 KB in all", WO-104).
    private func footerRow(short: Bool, count: String, inAll: Bool) -> some View {
        HStack(spacing: Space.xs) {
            HStack(spacing: Space.xs) {
                Text(count)
                    .textStyle(.detail, numeric: true)
                if let sizeText {
                    Text(verbatim: "·").textStyle(.detail)
                    Text(inAll ? L("共 \(sizeText)", "\(sizeText) in all") : sizeText)
                        .textStyle(.detail, numeric: true)
                        .help(L("录音和转写占用的空间。每分钟录音约 1.9 MB；转写失败的录音会一直保留，方便重试。",
                                "Space used by recordings and transcripts. Recordings take about 1.9 MB per minute; failed dictations keep theirs so you can retry."))
                }
            }
            .foregroundStyle(Sheet.secondary)
            .lineLimit(1)
            .fixedSize()
            .layoutPriority(1)
            Spacer(minLength: Space.s)
            Menu {
                Picker(L("保留录音", "Keep recordings"), selection: $settings.historyRetention) {
                    ForEach(HistoryRetention.allCases) { Text($0.label).tag($0) }
                }
                .pickerStyle(.inline)
            } label: {
                // Caption in the secondary colour, as the size beside it: a borderless menu drew its title in
                // the text colour (round 9b judge).
                HStack(spacing: 2) {
                    if short {
                        Image(systemName: "waveform")
                            .font(.icon(IconSize.small))
                            .foregroundStyle(Sheet.secondary)
                            .padding(.trailing, 2)
                    }
                    Text(short ? settings.historyRetention.label : Self.retentionLine(settings.historyRetention))
                        .textStyle(.detail)
                        .foregroundStyle(Sheet.secondary)
                        .lineLimit(1)
                    Image(systemName: "chevron.down")
                        .font(.icon(IconSize.small))
                        .foregroundStyle(Sheet.secondary)
                }
                .contentShape(Rectangle())
            }
            .menuStyle(.button)
            .buttonStyle(.plain)
            .menuIndicator(.hidden)
            .fixedSize()
            .help(short ? Self.retentionLine(settings.historyRetention) : L("保留录音", "Keep recordings"))
            .accessibilityLabel(L("保留录音", "Keep recordings"))
            .accessibilityValue(settings.historyRetention.label)
        }
    }

    private static let footerHeight: CGFloat = 36

    /// "Recordings: 1 month" (Chinese: "录音保存 1 个月"); "Don't keep recordings" says itself.
    static func retentionLine(_ retention: HistoryRetention) -> String {
        if retention == .none { return retention.label }
        let label = retention.label
        return L("录音\(label)", "Recordings: \(label)")
    }

    /// ⌘F on this page (the settings window's Find…) puts the focus here, rather than in the sidebar's settings search.
    @FocusState private var searchFocused: Bool
    /// The list has the keyboard (WO-69): clicked, or ⌘↓ / Esc from the search field. ↑/↓ then move the selection.
    @FocusState private var listFocused: Bool

    private var searchField: some View {
        HStack(spacing: Space.s) {
            Image(systemName: "magnifyingglass").foregroundStyle(Sheet.secondary)
            TextField("", text: $query)
                .fieldPrompt(L("搜索听写内容", "Search dictations"), isEmpty: query.isEmpty, isLabel: true)
                .textFieldStyle(.plain)
                .focused($searchFocused)
                .onReceive(NotificationCenter.default.publisher(for: .historySearchFocus)) { _ in searchFocused = true }
                // Esc clears the search and gives the keyboard back to the list; ⌘↓ (or ↓) goes to the list (WO-69).
                .onExitCommand {
                    query = ""
                    listFocused = true
                }
                .onKeyPress(.downArrow, phases: .down) { _ in
                    listFocused = true
                    return .handled
                }
            if !query.isEmpty {
                Button { query = "" } label: { Image(systemName: "xmark.circle.fill") }
                    .buttonStyle(.plain)
                    .foregroundStyle(.tertiary)
            }
        }
        .font(TextStyle.body.font())
        .foregroundStyle(Sheet.primary)
        .padding(.horizontal, Space.m)
        // The sheet's field (round 11 §2): its fill and corners, a little taller than a row's control for a field you type in.
        .frame(height: Sheet.controlHeight + Space.xs)
        .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill))
        // On the title's edge, as the hairlines under it (round 11a).
        .padding(.bottom, Space.s)
    }

    /// Exports what the list shows: everything, or what the search found.
    private func exportMenu(_ records: [DictationRecord]) -> some View {
        Menu {
            Section(Self.exportTitle(count: records.count, searching: records.count != history.records.count)) {
                Button { export(records, as: .csv) } label: {
                    Label(L("CSV（可用 Excel 打开）…", "CSV (opens in Excel)…"), systemImage: "tablecells")
                }
                Button { export(records, as: .json) } label: {
                    Label { Text(verbatim: "JSON…") } icon: { Image(systemName: "curlybraces") }
                }
                Button { export(records, as: .markdown) } label: {
                    Label { Text(verbatim: "Markdown…") } icon: { Image(systemName: "doc.richtext") }
                }
            }
        } label: {
            // Labelled (round 9): "Export", a check once it's written.
            Label(exported ? L("已导出", "Exported") : L("导出", "Export"),
                  systemImage: exported ? "checkmark" : "square.and.arrow.up")
                .lineLimit(1)
        }
        .menuStyle(.button)
        .buttonStyle(SheetButtonStyle(popUp: true))
        .menuIndicator(.hidden)
        .fixedSize()
        .help(exported ? L("已导出", "Exported") : L("导出", "Export"))
        .accessibilityLabel(L("导出", "Export"))
        .disabled(records.isEmpty || exporting)
    }

    private static func exportTitle(count: Int, searching: Bool) -> String {
        let n = UsageFormat.count(count)
        if searching {
            return count == 1 ? L("导出搜索到的 1 条听写", "Export the 1 matching dictation") : L("导出搜索到的 \(n) 条听写", "Export the \(n) matching dictations")
        }
        return count == 1 ? L("导出 1 条听写", "Export 1 dictation") : L("导出全部 \(n) 条听写", "Export all \(n) dictations")
    }

    private func export(_ records: [DictationRecord], as format: HistoryExport.Format) {
        // What the list showed when Export was chosen, even if a dictation arrives while the save dialog is open.
        let entries = records.map(\.exportEntry)
        let name = Exports.fileName(L("OpenTypeless 历史记录", "OpenTypeless History"), date: Date(), extension: format.fileExtension)
        Exports.chooseDestination(name: name, type: format.contentType) { url in
            exporting = true
            Task {
                let failure = await Exports.write(to: url) { HistoryExport.data(entries, format: format) }
                exporting = false
                if let failure {
                    exportFailure = failure
                    return
                }
                exported = true
                try? await Task.sleep(for: .seconds(Motion.feedback))
                exported = false
            }
        }
    }

    // MARK: List

    /// The filter chips under the search field (WO-99): All, then each kind there is (Dictations, Questions, Edits,
    /// Translations, Files), wrapping onto a second line rather than cut. None while History holds one kind only. How
    /// many there are of each is in the chip's name and its tooltip; the foot counts what's shown. They combine with the
    /// search, and choosing the chip that is on goes back to All.
    @ViewBuilder private func kindChips(_ counts: [HistoryKind: Int], selected: HistoryKind?) -> some View {
        let kinds = HistoryKinds.chips(counts)
        if !kinds.isEmpty {
            ChipFlow(spacing: Space.xs, lineSpacing: Space.xs) {
                HistoryFilterChip(title: L("全部", "All"), count: history.records.count, selected: selected == nil) {
                    kindFilter = nil
                }
                ForEach(kinds, id: \.self) { kind in
                    HistoryFilterChip(title: kind.chipTitle, count: counts[kind] ?? 0, selected: selected == kind) {
                        kindFilter = selected == kind ? nil : kind
                    }
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.bottom, Space.s)
            .accessibilityElement(children: .contain)
            .accessibilityLabel(L("按类型筛选", "Filter by kind"))
        }
    }

    /// The dictation shown: the one picked while the list still shows it, else the newest. Looked up by ID (WO-109).
    private func selectedID(in shown: HistoryListMemo<DictationRecord>.Shown) -> DictationRecord.ID? {
        if let selection, shown.contains(selection) { return selection }
        // A snapshot of a particular dictation (`--history-long`, WO-64).
        if UISnapshots.active, let pinned = UISnapshots.historySelection, shown.contains(pinned) {
            return pinned
        }
        return shown.records.first?.id
    }

    fileprivate struct DaySection: Identifiable {
        let title: String
        var records: [DictationRecord]
        var id: String { title }
    }

    /// Records grouped by the day they were made, newest day first ("Today", "Yesterday", "Fri, Sep 26"). The calendar
    /// is asked once a day rather than once a record: with thousands of dictations that was most of a redraw (WO-56).
    fileprivate static func sections(of records: [DictationRecord]) -> [DaySection] {
        let calendar = Calendar.current
        var result: [DaySection] = []
        var currentDay: DateInterval?
        for record in records {
            if currentDay.map({ record.date >= $0.start && record.date < $0.end }) != true {
                let day = calendar.startOfDay(for: record.date)
                currentDay = calendar.dateInterval(of: .day, for: day) ?? DateInterval(start: day, duration: 24 * 60 * 60)
                result.append(DaySection(title: Self.dayTitle(day, calendar: calendar), records: []))
            }
            result[result.count - 1].records.append(record)
        }
        return result
    }

    static func dayTitle(_ day: Date, calendar: Calendar) -> String {
        if calendar.isDateInToday(day) { return L("今天", "Today") }
        if calendar.isDateInYesterday(day) { return L("昨天", "Yesterday") }
        let sameYear = calendar.isDate(day, equalTo: Date(), toGranularity: .year)
        let locale = Locale.app
        return sameYear
            ? day.formatted(.dateTime.weekday(.abbreviated).month(.abbreviated).day().locale(locale))
            : day.formatted(.dateTime.year().month(.abbreviated).day().locale(locale))
    }

    @ViewBuilder private func list(_ records: [DictationRecord], selected: DictationRecord.ID?, opens: Bool = false) -> some View {
        // Grouped once per change too, not on every frame of a resize (WO-109).
        let sections = listState.sections(of: records)
        if sections.isEmpty {
            Text(L("没有匹配的听写", "No matching dictations"))
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
        } else {
            ScrollViewReader { proxy in
                ScrollView {
                    LazyVStack(alignment: .leading, spacing: 0, pinnedViews: [.sectionHeaders]) {
                        ForEach(sections) { section in
                            Section {
                                // A hairline on top of every entry, the first's under the day's label, as a sheet's rows.
                                ForEach(section.records) { record in
                                    // The hairline on the column's edge; the entry's fill (selected, under the pointer)
                                    // reaches 8 past it on each side, as a sheet's landed row does (round 11a).
                                    VStack(spacing: 0) {
                                        SheetHairline()
                                        HistoryRow(record: record, progress: files.progress[record.id],
                                                   selected: record.id == selected) {
                                            selection = record.id
                                            // A click gives the list the keyboard, as a list's does (WO-69).
                                            listFocused = true
                                            // One at a time (WO-114), the click shows the dictation alone.
                                            if opens { detailAlone = true }
                                        }
                                            .padding(.horizontal, -Space.s)
                                    }
                                    .id(record.id)
                                }
                            } header: {
                                // A quiet label, as a sheet's section (round 11): 13 pt medium in the secondary colour.
                                Text(section.title)
                                    .textStyle(.sectionLabel)
                                    .foregroundStyle(Sheet.secondary)
                                    .lineLimit(1)
                                    .padding(.top, Space.l)
                                    .padding(.bottom, Sheet.labelGap)
                                    .frame(maxWidth: .infinity, alignment: .leading)
                                    // Over the entries' fill too, which reaches 8 past the column, as it scrolls under.
                                    .background(Sheet.page.padding(.horizontal, -Space.s))
                                    .accessibilityAddTraits(.isHeader)
                            }
                        }
                    }
                    // Room for an entry's fill 8 past the column on each side, inside the scroll view's clip; at the
                    // end, room for the last entry to clear the fade.
                    .padding(.horizontal, Space.s)
                    .padding(.bottom, Space.l)
                }
                // The entries fade out over the list's last 16 pt rather than end mid-line at the foot's hairline.
                .mask {
                    VStack(spacing: 0) {
                        Color.black
                        LinearGradient(colors: [.black, .clear], startPoint: .top, endPoint: .bottom)
                            .frame(height: Space.l)
                    }
                }
                .padding(.horizontal, -Space.s)
                .modifier(HistoryListKeys(records: records, selected: selected, focus: $listFocused,
                                          move: { id in
                                              self.selection = id
                                              proxy.scrollTo(id)
                                          },
                                          copy: { record in self.copy(record) },
                                          delete: { record in self.deleteWithUndo(record, in: records) },
                                          play: { record in self.play(record) },
                                          undo: { self.undoDelete() },
                                          open: opens ? { self.detailAlone = true } : nil))
                .onChange(of: opened) { if let opened { proxy.scrollTo(opened.record) } }
            }
        }
    }

    // MARK: Keyboard and Undo (WO-69)

    /// ⌘C on the list: the selected dictation's text, as its Copy button copies it.
    private func copy(_ record: DictationRecord) {
        // A question's answer (WO-97): what the bar's Copy copies too.
        guard !record.copiedText.isEmpty else { return }
        TextInserter.copyToClipboard(record.copiedText)
    }

    /// Space on the list: plays or pauses the selected dictation's recording, while no dictation is recording (the
    /// microphone would hear it).
    private func play(_ record: DictationRecord) {
        guard record.isPlayable, controller.state == .idle else { return }
        RecordingPlayer.shared.toggle(record)
    }

    /// Delete (the bar's button, ⌫ or ⌘⌫ on the list): the dictation goes at once, with "Deleted dictation · Undo"
    /// for `HistoryStore.undoSeconds`, and the one below it (or above, at the end) is selected. A file still being
    /// transcribed is cancelled first, from its own Cancel.
    private func deleteWithUndo(_ record: DictationRecord, in records: [DictationRecord]) {
        // Not the dictation still recording or processing (a retry included): its run would save it back (WO-79).
        guard !files.isActive(record.id), !controller.isWorking(on: record.id) else { return }
        var next: DictationRecord.ID?
        if let index = records.firstIndex(where: { $0.id == record.id }) {
            next = index + 1 < records.count ? records[index + 1].id : index > 0 ? records[index - 1].id : nil
        }
        history.deleteWithUndo(record)
        selection = next
        UndoNotes.announce(undoMessage)
    }

    /// Undo: the dictation deleted last comes back, record and recording, and is selected again. With several deletes
    /// pending, each Undo brings back one, newest first (WO-79).
    private func undoDelete() {
        if let record = history.undoDelete() { selection = record.id }
    }

    /// "Deleted dictation" while a delete can be undone; "Deleted 3 dictations" while several can (WO-79, WO-78).
    private var undoMessage: String {
        UndoNotes.deletedDictations(history.undoableCount)
    }

    /// The app's one Undo look (`UndoNote`, WO-78), "Deleted dictation · Undo", in the floating bar's glass.
    @ViewBuilder private var undoNote: some View {
        if history.undoable != nil || UISnapshots.historyDeleted {
            FloatingActionBar {
                UndoNote(message: undoMessage) { self.undoDelete() }
                    .padding(.horizontal, Space.s)
                    .frame(minHeight: FloatingActionBarMetrics.item)
            }
            .transition(.opacity)
        }
    }
}

/// History's list from the keyboard (WO-69), once it has the focus: ↑/↓ move the selection across the day sections and
/// scroll it into view, ⌥↑/⌥↓ (or ⌘↑/⌘↓, Home/End) go to the first or last dictation, ⌘C copies the selected one's
/// text, ⌫ / ⌘⌫ deletes it (with Undo; ⌘Z undoes), Space plays or pauses its recording, Return (one at a time,
/// WO-114) shows it alone.
private struct HistoryListKeys: ViewModifier {
    let records: [DictationRecord]
    let selected: DictationRecord.ID?
    let focus: FocusState<Bool>.Binding
    let move: (DictationRecord.ID) -> Void
    let copy: (DictationRecord) -> Void
    let delete: (DictationRecord) -> Void
    let play: (DictationRecord) -> Void
    let undo: () -> Void
    /// While the list and the detail go one at a time (WO-114): Return shows the selected dictation alone.
    var open: (() -> Void)? = nil

    private var record: DictationRecord? {
        guard let selected else { return nil }
        return records.first { $0.id == selected }
    }

    /// The dictation `offset` rows from the selected one, held at either end; the first when none is selected.
    private func step(_ offset: Int) -> DictationRecord.ID? {
        guard let selected, let index = records.firstIndex(where: { $0.id == selected }) else { return records.first?.id }
        return records[min(max(index + offset, 0), records.count - 1)].id
    }

    func body(content: Content) -> some View {
        content
            .focusable()
            .focused(focus)
            .focusEffectDisabled()
            .onKeyPress(keys: [.upArrow, .downArrow, .home, .end]) { press in
                let toEnd = press.modifiers.contains(.option) || press.modifiers.contains(.command)
                let target: DictationRecord.ID?
                switch press.key {
                case .home: target = records.first?.id
                case .end: target = records.last?.id
                case .upArrow: target = toEnd ? records.first?.id : step(-1)
                default: target = toEnd ? records.last?.id : step(1)
                }
                guard let target else { return .ignored }
                move(target)
                return .handled
            }
            .onKeyPress(keys: [.delete, .deleteForward], phases: .down) { _ in
                guard let record else { return .ignored }
                delete(record)
                return .handled
            }
            .onKeyPress(.space, phases: .down) { _ in
                guard let record else { return .ignored }
                play(record)
                return .handled
            }
            .onKeyPress(.return, phases: .down) { _ in
                guard record != nil, let open else { return .ignored }
                open()
                return .handled
            }
            // ⌘C and ⌘Z reach the list as the Edit menu's Copy and Undo; without the menu, as keys.
            .onCopyCommand {
                guard let record, !record.copiedText.isEmpty else { return [] }
                return [NSItemProvider(object: record.copiedText as NSString)]
            }
            .onKeyPress(keys: ["c", "z"], phases: .down) { press in
                guard press.modifiers.subtracting(.capsLock) == .command else { return .ignored }
                if press.key == "z" {
                    undo()
                } else if let record {
                    copy(record)
                }
                return .handled
            }
    }
}

/// The list and the detail side by side, 16 apart, no card round them (round 9): the list `list` wide, from
/// `HistoryPaneLayout` (320, less, down to 240, when the column is narrow, 36 % of it; 220 where the detail would be under
/// 360, WO-114; `wideList` in a wide window, WO-99), the detail the rest.
private struct HistoryPanes: Layout {
    var list: CGFloat

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        proposal.replacingUnspecifiedDimensions()
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == 2 else { return }
        let gap = Space.l
        let list = min(self.list, max(0, bounds.width - gap))
        subviews[0].place(at: CGPoint(x: bounds.minX, y: bounds.minY),
                          proposal: ProposedViewSize(width: list, height: bounds.height))
        subviews[1].place(at: CGPoint(x: bounds.minX + list + gap, y: bounds.minY),
                          proposal: ProposedViewSize(width: max(0, bounds.width - list - gap), height: bounds.height))
    }
}

/// A list entry: time, duration and a status badge when it isn't simply done, then the start of the text. A file
/// shows its name, and how far it has got while it's being transcribed.
private struct HistoryRow: View {
    let record: DictationRecord
    let progress: FileTranscription.Progress?
    let selected: Bool
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            VStack(alignment: .leading, spacing: 2) {
                if let name = record.sourceName, record.isFile {
                    Label(name, systemImage: "doc")
                        .textStyle(.detail)
                        .lineLimit(1)
                        .truncationMode(.middle)
                        .foregroundStyle(Sheet.secondary)
                }
                // The text is the entry (round 11, as Typeless' History): first, in the row's title style.
                if let progress {
                    Text(progress.label).textStyle(.body, numeric: true).foregroundStyle(Sheet.secondary).monospacedDigit()
                    FileProgressBar(progress: progress)
                } else {
                    Text(preview)
                        .textStyle(.body)
                        .lineLimit(2)
                        .multilineTextAlignment(.leading)
                        // A dictation's start is meant to be cut; an error or a status isn't (WO-72).
                        .fitProbe(preview, .body, expected: !record.outputText.isEmpty)
                        .foregroundStyle(record.outputText.isEmpty ? Sheet.secondary : Sheet.primary)
                }
                // Then, quietly: the time and the length, and a status when it isn't simply done.
                HStack(spacing: Space.xs) {
                    Text(record.date.appFormatted(time: .shortened))
                        .textStyle(.detail, numeric: true)
                    Text(verbatim: "·").textStyle(.detail)
                    Text(record.duration.durationLabel)
                        .textStyle(.detail, numeric: true)
                        .monospacedDigit()
                    // A question asked by voice (WO-75): its text is the question, its answer in the details.
                    if record.isAsk { QuestionBadge() }
                    if record.status != .done {
                        Circle().fill(record.status.color).frame(width: 6, height: 6).padding(.leading, Space.xs)
                        Text(record.status.label).textStyle(.detail).foregroundStyle(record.status.color)
                    }
                }
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
            }
            // The text on the column's edge, 8 in from the entry's fill, which the list sets 8 past it (round 11a).
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.s)
            .frame(maxWidth: .infinity, minHeight: Self.height, alignment: .leading)
            // The selected entry on the control's fill (round 11), no card.
            .background {
                if selected {
                    RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill)
                }
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(HoverButtonStyle(cornerRadius: Sheet.controlRadius))
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    static let height: CGFloat = 56

    private var preview: String {
        // A dictated list reads as its items, as on Home ("release: · Update the changelog · Tag the build").
        // Only its start: two lines show, and a list of long dictations isn't measured to their ends (WO-197).
        if !record.outputText.isEmpty { return ListLine.start(of: record.outputText) }
        switch record.status {
        case .recording: return L("正在录音…", "Recording…")
        case .processing: return L("正在处理…", "Processing…")
        default: return record.error ?? L("（没有文字）", "(no text)")
        }
    }
}

/// History's width (WO-99): past `wideWindow` (the window, sidebar included) the page drops the sheets' column and the
/// list and detail take the whole width, the detail's text at most `detailText` wide. As Windows.
enum HistoryWidth {
    static let wideWindow: CGFloat = 1300
    static let detailText: CGFloat = 760

    /// Whether a History page `width` wide is in a wide window: the page and the sidebar beside it.
    static func isWide(page width: CGFloat) -> Bool { width + SidebarMetrics.width > wideWindow }

    /// How wide the panes are on a page `width` wide (WO-197): the sheets' column at most, all of it in a wide window,
    /// less `Sheet.padding` either side. A page not laid out yet has room for two panes, so it doesn't open on one.
    static func panes(page width: CGFloat) -> CGFloat {
        guard width > 0 else { return Sheet.columnMax }
        let column = isWide(page: width) ? width : min(width, Sheet.columnMax + 2 * Sheet.padding)
        return max(0, column - 2 * Sheet.padding)
    }
}

extension HistoryKind {
    /// The kind's filter chip (WO-99).
    var chipTitle: String {
        switch self {
        case .dictation: return L("听写", "Dictations")
        case .question: return L("提问", "Questions")
        case .edit: return L("编辑", "Edits")
        case .translation: return L("翻译", "Translations")
        case .file: return L("文件", "Files")
        }
    }
}

/// A filter chip under History's search field (WO-99): its kind's name, on the control's fill, or inverted while it's
/// on. How many records it holds is in its name and its tooltip ("Questions: 3").
private struct HistoryFilterChip: View {
    let title: String
    let count: Int
    let selected: Bool
    let action: () -> Void

    static let height: CGFloat = 24

    private var name: String {
        let n = UsageFormat.count(count)
        return L("\(title)：\(n)", "\(title): \(n)")
    }

    var body: some View {
        Button(action: action) {
            Text(title)
                .textStyle(.detail)
                .lineLimit(1)
                .fixedSize()
                .fitProbe(title, .detail)
                .foregroundStyle(selected ? Sheet.page : Sheet.primary)
                .padding(.horizontal, Space.s + Space.xs)
                .frame(minHeight: Self.height)
                .background(Capsule().fill(selected ? Sheet.primary : Sheet.controlFill))
                .contentShape(Capsule())
        }
        .buttonStyle(HoverButtonStyle(cornerRadius: Self.height / 2))
        .help(name)
        .accessibilityLabel(name)
        .accessibilityAddTraits(selected ? .isSelected : [])
    }
}

/// One turn of a conversation in History's detail (WO-99): its number, its question on one line, the start of its answer
/// under it. The turn shown is on the selected entry's fill, and a click on another selects that one.
private struct ConversationTurn: View {
    let number: Int
    let record: DictationRecord
    let current: Bool
    let action: () -> Void

    private var question: String { record.rawText.isEmpty ? L("（没有文字）", "(no text)") : record.rawText.asListLine }

    private var answer: String {
        let line = (record.answer ?? "").asListLine
        if !line.isEmpty { return line }
        return record.error ?? L("（没有答案）", "(no answer)")
    }

    var body: some View {
        Button(action: action) {
            HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                Text(UsageFormat.count(number))
                    .textStyle(.detail, numeric: true)
                    .foregroundStyle(Sheet.secondary)
                    .frame(minWidth: Space.l, alignment: .trailing)
                VStack(alignment: .leading, spacing: 2) {
                    // Each on one line: the start of a question and of its answer (the turn opens the whole).
                    Text(question)
                        .textStyle(.body)
                        .lineLimit(1)
                        .fitProbe(question, .body, expected: true)
                        .foregroundStyle(Sheet.primary)
                    Text(answer)
                        .textStyle(.detail)
                        .lineLimit(1)
                        .fitProbe(answer, .detail, expected: true)
                        .foregroundStyle(Sheet.secondary)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.s)
            .background {
                if current {
                    RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill)
                }
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(HoverButtonStyle(cornerRadius: Sheet.controlRadius))
        .help(current ? L("当前问题", "Current question") : L("显示这个问题", "Show this question"))
        .accessibilityElement(children: .combine)
        .accessibilityValue(current ? L("当前问题", "Current question") : "")
        .accessibilityAddTraits(current ? .isSelected : [])
    }
}

/// The quiet "Question" badge on a History entry that is a question asked by voice (WO-75).
struct QuestionBadge: View {
    var body: some View {
        Label(L("提问", "Question"), systemImage: "questionmark.bubble")
            .labelStyle(.titleAndIcon)
            .textStyle(.detail)
            .foregroundStyle(Sheet.secondary)
            .padding(.horizontal, Space.xs)
            .overlay(Capsule().strokeBorder(Sheet.secondary.opacity(0.5), lineWidth: 1))
            .padding(.leading, Space.xs)
            .lineLimit(1)
            .fixedSize()
    }
}

/// The selected dictation: when, how long, how many words and what it cost; the text that went in; what was said before
/// snippets were expanded, and what clean-up changed (with the raw transcript a click away) when it was cleaned up,
/// behind disclosures; and the actions.
private struct HistoryDetail: View {
    let record: DictationRecord
    let controller: SessionController
    let history: HistoryStore
    @ObservedObject var files: FileTranscriber
    @ObservedObject var comparisons: CleanupComparisons
    /// Deletes this dictation, with Undo (the page's `deleteWithUndo`, WO-69).
    let delete: () -> Void
    /// Selects another record in the list: a follow-up's "Follow-up to:" chip selects the conversation's first question
    /// (WO-97).
    let select: (DictationRecord.ID) -> Void
    /// The action bar under the text's last line rather than floating over it (WO-114): the panes are compact (the list
    /// narrowed, or one at a time), where a floating bar covered the comparison.
    var docked = false
    /// The request it was opened by (WO-219): its comparison opens, whatever was left closed, and that isn't kept.
    var opening: HistoryEntryRequest?
    @State private var showSpoken = false
    @State private var showRaw = false
    /// The earlier versions a Redo kept (WO-142): always closed at first (WO-174), open in the picture that shows them.
    @State private var showVersions = UISnapshots.historyVersionsOpen
    /// The versions whose whole text shows, past `RedoVersions.foldedLines`, by `RedoVersions.display(_:).key` (WO-150,
    /// WO-164): when each was replaced and its text's length and hash, so a redo, which moves every version down one,
    /// never unfolds another one.
    @State private var unfoldedVersions: Set<String> = []
    /// A redo is running (`SessionController.redoing`): Use this version is dimmed until it's done (WO-150), as it would
    /// do nothing.
    @State private var redoRunning = false
    /// What clean-up changed, as it was left for the last dictation, on this computer (WO-174, `HistoryChangesOpen`).
    @State private var showChanges = HistoryChangesOpen.saved
    /// It's opening for `opening`, not by a click on it.
    @State private var openedForRequest = false
    /// A long comparison shows once the dictation's text is on screen (WO-174): at once in the snapshots, so a picture
    /// never catches it half-way.
    @State private var comparisonReady = UISnapshots.active
    @State private var cleanupView = CleanupView.changes
    @State private var copied = false
    @State private var savingRecording = false
    @State private var savedRecording = false
    @State private var saveFailure: String?
    /// Why the subtitles couldn't be saved (WO-153), shown in an alert.
    @State private var subtitleFailure: String?
    /// Why the text with timestamps couldn't be saved (WO-162), shown in an alert.
    @State private var textFailure: String?
    /// A long comparison's place, for the bar's "‹ 2 of 5 ›" (WO-93). Held, not observed: the bar's own view observes it.
    @State private var navigation = ChangeNavigation()

    /// Room under the text for the floating action bar, so the last line can scroll clear of it.
    private static let barClearance: CGFloat = 80
    /// The floating bar's band at the card's foot (its 40 and the 16 under it): masked out under the fade, so rows beside
    /// the narrower bar don't show at full contrast (round 11b).
    private static let barBand: CGFloat = 56
    /// How tall the text's fade at the card's foot is.
    private static let fade: CGFloat = 24
    /// The detail's column with its padding (WO-99): the text at most `HistoryWidth.detailText` wide.
    private static let column: CGFloat = HistoryWidth.detailText + 2 * Space.l

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            // The date in title2, the play control and any status at its end; the facts under it as chips.
            VStack(alignment: .leading, spacing: Space.s) {
                HStack(alignment: .center, spacing: Space.s) {
                    // The day and the time apart, so a narrow column shortens the day and never loses the time: first
                    // without the year, for a dictation of this year ("Dec 19 · 10:50 AM", round 11a), and only then
                    // cut (as on Windows).
                    ViewThatFits(in: .horizontal) {
                        dateLine(day: record.date.appFormatted(date: .abbreviated), separated: false, cut: false)
                        if let short = HistoryDetailDate.dayWithoutYear(record.date) {
                            dateLine(day: short, separated: true, cut: false)
                        }
                        dateLine(day: HistoryDetailDate.dayWithoutYear(record.date) ?? record.date.appFormatted(date: .abbreviated),
                                 separated: true, cut: true)
                    }
                    .textStyle(.title2)
                    .accessibilityElement(children: .combine)
                    .accessibilityAddTraits(.isHeader)
                    Spacer(minLength: Space.s)
                    if record.status != .done {
                        // A status as a sheet says one (round 11 §2): a dot and the word, no pill.
                        HStack(spacing: Space.xs) {
                            Circle().fill(record.status.color).frame(width: 6, height: 6)
                            Text(record.status.label).textStyle(.detail)
                        }
                        .foregroundStyle(record.status.color)
                        .accessibilityElement(children: .combine)
                    }
                    if record.isPlayable {
                        PlaybackControl(record: record, player: RecordingPlayer.shared, controller: controller)
                    }
                }
                // The facts as a quiet line (round 11): each a small symbol and its words in the secondary colour.
                ChipFlow(spacing: Space.m, lineSpacing: Space.xs) {
                    ForEach(Array(chips.enumerated()), id: \.offset) { _, chip in
                        let chipView = HStack(spacing: Space.xs) {
                            Image(systemName: chip.symbol)
                                .font(.icon(IconSize.small))
                                .accessibilityHidden(true)
                            // Underlined when it's a link (WO-97).
                            Text(chip.text).textStyle(.detail, numeric: true).lineLimit(1).underline(chip.opens != nil)
                        }
                        if let target = chip.opens {
                            // A follow-up's "Follow-up to: …" (WO-97): a link to the conversation's first question.
                            Button { select(target) } label: { chipView }
                                .buttonStyle(.plain)
                                .foregroundStyle(Sheet.secondary)
                                .pointerStyle(.link)
                                .help(L("显示第一个问题", "Show the first question"))
                                .accessibilityElement(children: .combine)
                                .accessibilityHint(L("显示第一个问题", "Show the first question"))
                        } else {
                            chipView
                                .foregroundStyle(Sheet.secondary)
                                .accessibilityElement(children: .combine)
                        }
                    }
                }
            }
            .padding(Space.l)
            // The text's column (WO-99): at most `HistoryWidth.detailText` wide, so lines stay readable in a wide window.
            .frame(maxWidth: Self.column, alignment: .leading)
            .frame(maxWidth: .infinity, alignment: .leading)

            CardDivider(inset: 0)

            // The reader lets a long comparison's Previous / Next scroll the detail to a change (WO-85).
            ScrollViewReader { proxy in
                ScrollView {
                    VStack(alignment: .leading, spacing: Space.l) {
                        if record.status == .cancelled {
                            Banner(symbol: "xmark.circle.fill", color: .gray,
                                   text: L("已取消，没有插入。这条会保留到 \(CancelPolicy.expiry(of: record.date).shortStamp)，之前可以复制或重新转写。",
                                           "Cancelled, so nothing was inserted. It's kept until \(CancelPolicy.expiry(of: record.date).shortStamp) to copy or re-transcribe.")) { EmptyView() }
                        }
                        if let name = record.sourceName, record.isFile {
                            Label(name, systemImage: "doc")
                                .textStyle(.detail)
                                .foregroundStyle(Sheet.secondary)
                                .textSelection(.enabled)
                        }
                        if let error = record.error {
                            Banner(symbol: "exclamationmark.triangle.fill", color: .orange, text: error) { EmptyView() }
                        } else if let fault = record.modeFault.flatMap({ ModeFault(rawValue: $0) }) {
                            // WO-205: what the capsule said when it went in, quieter than an error.
                            Banner(symbol: "exclamationmark.circle", color: .gray, text: fault.note(missing: record.modeMissing)) { EmptyView() }
                        }
                        if let progress = files.progress[record.id] {
                            VStack(alignment: .leading, spacing: 8) {
                                Text(progress.label).foregroundStyle(Sheet.secondary).monospacedDigit()
                                FileProgressBar(progress: progress)
                            }
                            .frame(maxWidth: .infinity, minHeight: 120)
                        } else if record.outputText.isEmpty && (record.status == .recording || record.status == .processing) {
                            HStack(spacing: 8) {
                                ProgressView().controlSize(.small)
                                Text(record.status == .recording ? L("正在录音…", "Recording…") : L("正在处理…", "Processing…"))
                                    .foregroundStyle(Sheet.secondary)
                            }
                            .frame(maxWidth: .infinity, minHeight: 120)
                        } else {
                            Text(record.outputText.isEmpty ? L("（没有文字）", "(no text)") : record.outputText)
                                .textStyle(.reading)
                                .foregroundStyle(record.outputText.isEmpty ? .secondary : .primary)
                                .textSelection(.enabled)
                                .frame(maxWidth: .infinity, alignment: .leading)
                            // A question's answer, as its card showed it (WO-75).
                            if record.isAsk, let answer = record.answer {
                                VStack(alignment: .leading, spacing: Space.xs) {
                                    // The heading, and a link that copies the question (WO-97): the bar's Copy and
                                    // ⌘C copy the answer as it came.
                                    HStack(alignment: .firstTextBaseline, spacing: Space.s) {
                                        Text(L("答案", "Answer"))
                                            .textStyle(.headline)
                                            .foregroundStyle(Sheet.secondary)
                                            .accessibilityAddTraits(.isHeader)
                                        Spacer(minLength: Space.s)
                                        Button(L("复制问题", "Copy question")) { TextInserter.copyToClipboard(record.outputText) }
                                            .buttonStyle(SheetLinkButtonStyle())
                                            .disabled(record.outputText.isEmpty)
                                    }
                                    // As the card draws it (WO-90): "--hard" kept whole, the command line monospaced.
                                    // Not selectable, as on the card: what's drawn carries word joiners, and a selection
                                    // would copy them into a terminal; Copy gives the answer as it came.
                                    Text(AskCardView.styled(answer, style: .reading))
                                        .textStyle(.reading)
                                        .frame(maxWidth: .infinity, alignment: .leading)
                                }
                            }
                            // The conversation it's part of (WO-99): every turn, oldest first, this one marked.
                            let turns = history.conversation(of: record)
                            if !turns.isEmpty { conversation(turns) }
                            // What clean-up changed, right under the text (WO-174); it stays as it was left.
                            if CleanupComparisons.applies(to: record) {
                                disclosure(RedoMenu.changesTitle(record), isExpanded: $showChanges) {
                                    if showChanges { cleanupChanges(proxy) }
                                }
                            } else if record.polishedText != nil, !record.rawText.isEmpty {
                                disclosure(L("原始转写", "Raw transcript"), text: record.rawText, isExpanded: $showRaw)
                            }
                            // What was said, before snippets replaced their triggers.
                            if record.insertedText != nil {
                                disclosure(L("快捷短语替换前", "Before snippets"), text: record.finalText, isExpanded: $showSpoken)
                            }
                            // The texts Redo replaced (WO-142, WO-136's "Before the redo" among them), newest first.
                            let versions = record.versions
                            if !versions.isEmpty {
                                disclosure(Self.versionsTitle(versions), isExpanded: $showVersions) {
                                    if showVersions { earlierVersions(versions, proxy: proxy) }
                                }
                            }
                            // Where the text went and where the wait after letting go of the key went (round 9b).
                            let details = HistoryDetails.rows(record.timing)
                            if !details.isEmpty { detailsList(details) }
                        }
                    }
                    .padding(Space.l)
                    // The text scrolls under the bar; its last line clears it. Docked, the bar is under the text, whose last
                    // line clears the fade alone (WO-191), as on Windows.
                    .padding(.bottom, docked ? Self.fade + Space.s - Space.l : Self.barClearance)
                    .frame(maxWidth: Self.column, alignment: .leading)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    // Its start, which Use this version scrolls to (WO-174).
                    .id(Self.topID)
                }
                // Where a long comparison's changed blocks are drawn is measured from here (WO-93).
                .coordinateSpace(.named(ChangeNavigation.space))
                // How tall the detail is and whether it's scrolled to its end, for the changed block at hand (WO-93).
                .onScrollGeometryChange(for: DetailScroll.self) { geometry in
                    DetailScroll(height: geometry.containerSize.height,
                                 atEnd: geometry.contentSize.height > geometry.containerSize.height + 1
                                     && geometry.visibleRect.maxY >= geometry.contentSize.height - 2)
                } action: { _, scroll in
                    self.navigation.scrolled(viewport: scroll.height, atEnd: scroll.atEnd)
                }
                // Lines fade out over the card's last 24 pt rather than meet the bar's edge (round 9b judge).
                .mask {
                    VStack(spacing: 0) {
                        Color.black
                        LinearGradient(colors: [.black, .clear], startPoint: .top, endPoint: .bottom)
                            .frame(height: Self.fade)
                        Color.clear.frame(height: docked ? 0 : Self.barBand)
                    }
                }
                // The actions float over the text's bottom edge (round 9), centred, 16 above the card's: Copy, Re-transcribe
                // (or Cancel), More (⋯: clean up again, translate, the recording), then Delete after a divider. Copy and
                // Re-transcribe keep their labels when they fit (round 9b: they do at the default size), else all are icons.
                .overlay(alignment: .bottom) {
                    if !docked { actionBar }
                }
            }
            // Compact (WO-114): under the text's last line, never over it, while the text scrolls.
            if docked {
                actionBar
                    .padding(.top, Space.s)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        // Compared off the main thread as the dictation is shown (and again if a retry changed its text), so a long
        // one doesn't hold up selecting it; kept by the page for the next time it's selected. Only while the comparison is
        // open, and after a moment on the dictation (WO-174): arrowing through several compares the last one alone.
        .task(id: ComparisonRequest(text: record.polishedText, open: showChanges)) {
            guard showChanges, CleanupComparisons.applies(to: record) else { return }
            if comparisons.outcome(for: record) == nil {
                try? await Task.sleep(for: ComparisonRequest.pause)
                guard !Task.isCancelled else { return }
                await comparisons.compare(record)
            } else {
                // Compared before: a long one still lets the text show first.
                try? await Task.sleep(for: ComparisonRequest.textFirst)
            }
            guard !Task.isCancelled else { return }
            comparisonReady = true
        }
        .onChange(of: showChanges) {
            if openedForRequest { openedForRequest = false } else { HistoryChangesOpen.saved = showChanges }
        }
        .onChange(of: opening, initial: true) {
            guard opening != nil, !showChanges else { return }
            openedForRequest = true
            showChanges = true
        }
        .alert(L("无法保存录音", "Couldn't save the recording"), isPresented: Binding(get: { saveFailure != nil }, set: { if !$0 { saveFailure = nil } })) {
            Button(L("好", "OK")) {}
        } message: {
            Text(saveFailure ?? "")
        }
        .alert(L("无法导出字幕", "Couldn't export the subtitles"), isPresented: Binding(get: { subtitleFailure != nil }, set: { if !$0 { subtitleFailure = nil } })) {
            Button(L("好", "OK")) {}
        } message: {
            Text(subtitleFailure ?? "")
        }
        .alert(L("无法导出文本", "Couldn't export the text"), isPresented: Binding(get: { textFailure != nil }, set: { if !$0 { textFailure = nil } })) {
            Button(L("好", "OK")) {}
        } message: {
            Text(textFailure ?? "")
        }
    }

    /// The action bar: "‹ 2 of 5 ›" while a long comparison shows, the actions, a divider and Delete, centred under the
    /// text's column (WO-99), 16 above the card's foot.
    private var actionBar: some View {
        FloatingActionBar {
            // "‹ 2 of 5 ›" first while a long comparison shows (WO-93), so its navigation stays on screen.
            ChangeNavigationItems(navigation: self.navigation)
            ViewThatFits(in: .horizontal) {
                self.actions(labelled: true)
                self.actions(labelled: false)
            }
            Divider().frame(height: Space.l)
            self.deleteButton
        }
        // As tall whatever it says (WO-197): docked, it takes its height from the text's, whose place in the changes it
        // shows, so it mustn't grow or shrink with that.
        .frame(height: FloatingActionBarMetrics.item + 2 * Space.xs)
        .padding(.horizontal, Space.l)
        .padding(.bottom, Space.l)
        // Centred under the text's column (WO-99), not the whole pane.
        .frame(maxWidth: Self.column)
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    /// The detail's date: the day and the time, " · " between them when the day is shortened; `cut` lets the day
    /// shorten with an ellipsis, the time never.
    private func dateLine(day: String, separated: Bool, cut: Bool) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: Space.xs) {
            Text(day)
                .lineLimit(1)
                .truncationMode(.tail)
                .fixedSize(horizontal: !cut, vertical: false)
            if separated { Text(verbatim: "·").accessibilityHidden(true) }
            Text(record.date.appFormatted(time: .shortened))
                .lineLimit(1)
                .fixedSize()
        }
    }

    // MARK: Actions

    /// The bar's actions but Delete: Copy and Re-transcribe (or Cancel) with their labels when `labelled`, else as icons
    /// with their labels as tooltips and accessible names (WO-20); More is an icon in both.
    private func actions(labelled: Bool) -> some View {
        HStack(spacing: Space.xs) {
            Button {
                // A question's answer (WO-97); the Answer section's link copies the question.
                TextInserter.copyToClipboard(record.copiedText)
                withAnimation(Motion.reduced ? nil : Motion.quick) { copied = true }
                Task {
                    try? await Task.sleep(for: .seconds(Motion.feedback))
                    withAnimation(Motion.reduced ? nil : Motion.quick) { copied = false }
                }
            } label: {
                Label {
                    Text(copyTitle)
                } icon: {
                    Image(systemName: copied ? "checkmark" : "doc.on.doc")
                        .contentTransition(.symbolEffect(.replace))
                }
            }
            .modifier(ActionLabel(labelled: labelled, name: copyName,
                                  help: record.copiesAnswer ? L("复制答案", "Copy answer") : nil))
            .disabled(record.copiedText.isEmpty)
            if files.isActive(record.id) {
                Button { files.cancel(record.id) } label: {
                    Label(L("取消", "Cancel"), systemImage: "xmark.circle")
                }
                .modifier(ActionLabel(labelled: labelled, name: L("取消", "Cancel")))
            } else if record.hasAudio, record.isFile {
                // A file goes back through the file queue: a long one mustn't hold up dictating.
                Button { files.retry(record) } label: {
                    Label(L("重新转写", "Re-transcribe"), systemImage: "arrow.clockwise")
                }
                .modifier(ActionLabel(labelled: labelled, name: L("重新转写", "Re-transcribe"),
                                      help: L("用保存的音频重新转写", "Transcribes the saved audio again")))
            } else if record.hasAudio, !record.isRequest {
                // An edit of a selection (or a question about one) can't be run again without it, and it isn't kept.
                Button { controller.retry(record, paste: false) } label: {
                    Label(L("重新转写", "Re-transcribe"), systemImage: "arrow.clockwise")
                }
                .modifier(ActionLabel(labelled: labelled, name: L("重新转写", "Re-transcribe"),
                                      help: L("完成后复制到剪贴板", "Copies the result to the clipboard")))
            }
            if RedoMenu.showsMore(record, modesOn: AppSettings.shared.customModes.contains(where: \.isOn)) {
                moreMenu
            }
        }
    }

    private var copyTitle: String { copied ? L("已复制", "Copied") : L("复制", "Copy") }
    /// Copy's tooltip and accessible name as an icon: "Copy answer" on a question (WO-97).
    private var copyName: String { record.copiesAnswer && !copied ? L("复制答案", "Copy answer") : copyTitle }

    /// More (⋯, round 9b), in `HistoryMenus.more`'s order (WO-163): a dictation's Clean up again › and Translate into ›
    /// (they copy the result) and As a mode ›, a file's As a mode ›; then Export › (a file's subtitles and text with
    /// timestamps, then the recording as WAV); then Show recording in Finder. An icon in every tier; a check for a moment
    /// once the recording is saved.
    private var moreMenu: some View {
        Menu {
            ForEach(Array(moreItems.enumerated()), id: \.offset) { _, item in
                moreEntry(item)
            }
        } label: {
            Label {
                Text(L("更多操作", "More actions"))
            } icon: {
                Image(systemName: savedRecording ? "checkmark" : "ellipsis")
                    .contentTransition(.symbolEffect(.replace))
            }
        }
        .modifier(ActionLabel(labelled: false, name: L("更多操作", "More actions")))
        .fixedSize()
    }

    /// The More menu's items for this record (WO-163), as Windows' are.
    private var moreItems: [HistoryMenuItem] {
        RedoMenu.more(record, modesOn: AppSettings.shared.customModes.contains(where: \.isOn))
    }

    /// A top-level item of the More menu.
    @ViewBuilder private func moreEntry(_ item: HistoryMenuItem) -> some View {
        switch item.id {
        case .cleanUpAgain:
            Menu(L("重新整理", "Clean up again")) {
                ForEach(PolishStrength.allCases) { strength in
                    Button(strength == .off ? L("原始转写", "Raw transcript") : strength.displayName) {
                        controller.redo(record, as: .cleanUp(strength))
                    }
                }
            }
        case .translateInto:
            Menu(L("翻译成", "Translate into")) {
                ForEach(TranslationLanguage.allCases, id: \.self) { language in
                    Button(language.nativeName) { controller.redo(record, as: .translate(TranslationTarget(language))) }
                }
            }
        case .asMode:
            RedoModeChoices(record: record, controller: controller)
        case .export:
            Menu(L("导出", "Export")) {
                ForEach(Array(item.children.enumerated()), id: \.offset) { _, child in
                    exportEntry(child)
                }
            }
        case .showRecording:
            Button(L("在访达中显示录音", "Show recording in Finder")) { revealRecording() }
        case .divider:
            Divider()
        default:
            exportEntry(item)
        }
    }

    /// An item of the More menu's Export › (WO-163): the timed exports come from the transcript, never a mode's rewrite.
    @ViewBuilder private func exportEntry(_ item: HistoryMenuItem) -> some View {
        switch item.id {
        case .timedNote:
            // A file transcribed before 3.21.0 kept no times: this says how to get them.
            Button(L("重新转写这个文件后才能导出带时间的格式", "Re-transcribe this file to get timed exports")) {}
                .disabled(true)
        case .subtitlesSrt:
            Button(L("字幕（SRT）…", "Subtitles (SRT)…")) { exportSubtitles(.srt) }
                .disabled(!item.enabled)
        case .subtitlesVtt:
            Button(L("字幕（VTT）…", "Subtitles (VTT)…")) { exportSubtitles(.vtt) }
                .disabled(!item.enabled)
        case .timestampedText:
            Button(L("带时间戳的文本…", "Text with timestamps…")) { exportTimestamped(.text) }
                .disabled(!item.enabled)
        case .timestampedMarkdown:
            Button(L("带时间戳的 Markdown…", "Markdown with timestamps…")) { exportTimestamped(.markdown) }
                .disabled(!item.enabled)
        case .saveRecording:
            Button(L("录音（WAV）…", "Recording (WAV)…")) { saveRecording() }
                // Still being written while it records; a copy then would stop part way.
                .disabled(savingRecording || record.status == .recording || record.status == .processing)
                .accessibilityLabel(L("将录音另存为…", "Save recording…"))
        case .divider:
            Divider()
        default:
            EmptyView()
        }
    }

    /// At the row's end in every tier. The dictation goes at once, recording too, with "Deleted dictation · Undo" over
    /// the bar for a few seconds instead of a confirmation (WO-69). The glyph is painted red itself (WO-52): through the
    /// button's role it came out near-white in the window's pictures, invisible on the bar in Light mode. Dimmed with
    /// the bar's other actions when it's off.
    private var deleteButton: some View {
        Button {
            delete()
        } label: {
            Image(systemName: "trash")
                .symbolRenderingMode(.monochrome)
                .foregroundStyle(Self.deleteRed)
        }
            .disabled(files.isActive(record.id) || controller.isWorking(on: record.id))
            .help(L("删除", "Delete"))
            .accessibilityLabel(L("删除", "Delete"))
            .fixedSize()
    }

    /// Delete's red: darker than the system red in Light mode (6:1 on the bar's white, the system red is 3.6:1), the
    /// system red in Dark mode.
    private static let deleteRed = Color.dynamic(light: 0xC4161C, dark: 0xFF453A)

    private func revealRecording() {
        NSWorkspace.shared.activateFileViewerSelecting([record.audioURL])
    }

    /// Saves a transcribed file's subtitles where the user chooses (WO-153), under the file's own name: cues from its
    /// transcript, never a mode's rewrite, timed by its chunks, made and written off the main thread.
    private func exportSubtitles(_ format: Subtitles.Format) {
        let times = record.chunkTimes ?? []
        let texts = record.chunkTexts
        let name = Exports.fileName(Subtitles.fileStem(record.sourceName), extension: format.fileExtension)
        Exports.chooseDestination(name: name, type: Exports.subtitleType(format)) { url in
            Task {
                let failure = await Exports.write(to: url) {
                    let cues = Subtitles.cues(chunks: times, texts: texts)
                    return Data((format == .srt ? Subtitles.srt(cues) : Subtitles.vtt(cues)).utf8)
                }
                if let failure { subtitleFailure = failure }
            }
        }
    }

    /// Saves a transcribed file's transcript as text or Markdown with a timestamp before each paragraph (WO-162), where the
    /// user chooses, under the file's own name: from its transcript, never a mode's rewrite, made and written off the main
    /// thread.
    private func exportTimestamped(_ format: Subtitles.TextFormat) {
        let times = record.chunkTimes ?? []
        let texts = record.chunkTexts
        let stem = Subtitles.fileStem(record.sourceName)
        let name = Exports.fileName(stem, extension: format.fileExtension)
        Exports.chooseDestination(name: name, type: Exports.timestampedType(format)) { url in
            Task {
                let failure = await Exports.write(to: url) {
                    let cues = Subtitles.cues(chunks: times, texts: texts)
                    return Data(Subtitles.timestamped(cues: cues, format: format, title: stem).utf8)
                }
                if let failure { textFailure = failure }
            }
        }
    }

    /// Copies the recording (16 kHz mono WAV) to where the user chooses.
    private func saveRecording() {
        let source = record.audioURL
        Exports.chooseDestination(name: Exports.fileName("OpenTypeless", date: record.date, time: true, extension: "wav"), type: .wav) { url in
            savingRecording = true
            Task {
                let failure = await Exports.copy(source, to: url)
                savingRecording = false
                if let failure {
                    saveFailure = failure
                    return
                }
                withAnimation(Motion.reduced ? nil : Motion.quick) { savedRecording = true }
                try? await Task.sleep(for: .seconds(Motion.feedback))
                withAnimation(Motion.reduced ? nil : Motion.quick) { savedRecording = false }
            }
        }
    }

    /// An earlier form of the text, folded away under `title`.
    private func disclosure(_ title: String, text: String, isExpanded: Binding<Bool>) -> some View {
        disclosure(title, isExpanded: isExpanded) { earlierText(text) }
    }

    /// `content`, folded away under `title`.
    private func disclosure<Content: View>(_ title: String, isExpanded: Binding<Bool>,
                                           @ViewBuilder content: () -> Content) -> some View {
        // Built here, not in DisclosureGroup's escaping closure, which can't capture the non-escaping `content`.
        let inner = content()
        return DisclosureGroup(isExpanded: isExpanded) {
            inner.padding(.top, Space.s)
        } label: {
            Text(title)
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
        }
    }

    /// "Details" (round 9b): the facts the chips leave out, as caption pairs in two columns, name and value.
    private func detailsList(_ rows: [HistoryDetails.Row]) -> some View {
        VStack(alignment: .leading, spacing: Space.s) {
            Text(L("详细信息", "Details"))
                .textStyle(.sectionLabel)
                .foregroundStyle(Sheet.secondary)
                .accessibilityAddTraits(.isHeader)
            Grid(alignment: .leading, horizontalSpacing: Space.m, verticalSpacing: Space.xs) {
                ForEach(rows) { row in
                    GridRow {
                        Text(row.name)
                            .textStyle(.detail)
                            .foregroundStyle(Sheet.secondary)
                        Text(row.value)
                            .textStyle(.detail, numeric: true)
                            .foregroundStyle(Sheet.primary)
                            .textSelection(.enabled)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    /// The identity of the detail's scrolled content, to scroll back to its start.
    private static let topID = "history-detail-top"

    /// "Earlier versions · 2 · last 10:52" (WO-174): how many, and when the newest was replaced, when that's known.
    private static func versionsTitle(_ versions: [EarlierVersion]) -> String {
        guard let last = versions.first?.at?.shortStamp else {
            return L("较早的版本 · \(versions.count)", "Earlier versions · \(versions.count)")
        }
        return L("较早的版本 · \(versions.count) · 最近 \(last)", "Earlier versions · \(versions.count) · last \(last)")
    }

    /// The earlier versions (WO-142), each in a light box: what made it and when, its text (folded at
    /// `RedoVersions.foldedLines` behind "Show all"), and Copy and Use this version under it. Use this version swaps it
    /// with the text the entry has, and copies it; nothing is pasted or sent. The detail then scrolls to its start, where
    /// that text is (WO-174).
    private func earlierVersions(_ versions: [EarlierVersion], proxy: ScrollViewProxy) -> some View {
        VStack(alignment: .leading, spacing: Space.s) {
            ForEach(Array(versions.enumerated()), id: \.offset) { index, version in
                earlierVersion(version, index: index, proxy: proxy)
            }
        }
        // A redo or Use this version changes the list: nothing stays unfolded (WO-150).
        .onChange(of: versions.count) { unfoldedVersions = [] }
        .onReceive(controller.$redoing) { redoRunning = $0 }
    }

    /// How high a version's whole text sits at most before it scrolls inside its box (WO-150): `RedoVersions.scrollLines`
    /// lines of body text.
    private static let versionScrollHeight: CGFloat = 17 * CGFloat(RedoVersions.scrollLines)

    private func earlierVersion(_ version: EarlierVersion, index: Int, proxy: ScrollViewProxy) -> some View {
        // One walk of the text that stops early, and a key that doesn't hold it (WO-164): a file's version can be 60,000
        // characters.
        let display = RedoVersions.display(version)
        let key = display.key
        let unfolded = unfoldedVersions.contains(key)
        let folded = display.folds && !unfolded
        // Shown in full, a long version scrolls in a box of its own rather than growing the detail by its whole text.
        let scrolls = unfolded && display.scrolls
        return VStack(alignment: .leading, spacing: Space.xs) {
            // The label and the time it was replaced, as one line that wraps whole if it must.
            Text(version.at.map { version.label + " · " + $0.shortStamp } ?? version.label)
                .textStyle(.headline)
                .foregroundStyle(Sheet.secondary)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityAddTraits(.isHeader)
            if scrolls {
                ScrollView(.vertical) {
                    versionText(version.text, folded: false)
                }
                .frame(height: Self.versionScrollHeight)
            } else {
                // Folded, only the start is laid out; the line limit still ends it with "…". Copy takes the whole text.
                versionText(folded ? display.preview : version.text, folded: folded)
            }
            HStack(spacing: Space.m) {
                Button(L("复制", "Copy")) { TextInserter.copyToClipboard(version.text) }
                    .buttonStyle(SheetLinkButtonStyle())
                    .disabled(version.text.isEmpty)
                Button(L("使用这个版本", "Use this version")) {
                    unfoldedVersions = []
                    controller.useVersion(index, of: record)
                    withAnimation(Motion.reduced ? nil : Motion.standard) { proxy.scrollTo(Self.topID, anchor: .top) }
                }
                .buttonStyle(SheetLinkButtonStyle())
                // A redo still out would write over it, so it would do nothing (WO-150): dimmed, and the tooltip says why.
                .disabled(redoRunning)
                .help(redoRunning ? L("请等重新整理完成", "Wait for the redo to finish") : "")
                if folded {
                    Button(L("显示全部", "Show all")) { unfoldedVersions.insert(key) }
                        .buttonStyle(SheetLinkButtonStyle())
                }
            }
            .padding(.top, Space.xs)
        }
        .padding(Space.m)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill))
    }

    /// A version's text: selectable, folded at `RedoVersions.foldedLines` when `folded`.
    private func versionText(_ text: String, folded: Bool) -> some View {
        Text(text)
            .textStyle(.body)
            .foregroundStyle(Sheet.primary)
            .textSelection(.enabled)
            .lineLimit(folded ? RedoVersions.foldedLines : nil)
            .fixedSize(horizontal: false, vertical: true)
            .textRect(text)
            .frame(maxWidth: .infinity, alignment: .leading)
    }

    /// A form of the text in a light box: selectable, and secondary to the text that went in.
    private func earlierText(_ text: String) -> some View {
        Text(text)
            .textStyle(.body)
            .foregroundStyle(Sheet.secondary)
            .textSelection(.enabled)
            .padding(Space.m)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill))
    }

    /// What clean-up changed, or the raw transcript: removed words struck through in grey, added or changed ones underlined
    /// on a light amber tint, everything else as it went in, and how many words changed under it. A long dictation
    /// (`CleanupDiff.BlockList.isLong`) shows only its changed paragraphs (`LongCleanupChanges`, WO-85); a shorter one
    /// shows whole, as before. `proxy` scrolls the detail to a change.
    @ViewBuilder private func cleanupChanges(_ proxy: ScrollViewProxy) -> some View {
        let compared = comparisons.outcome(for: record)
        let outcome = comparisonReady || compared?.isLong == false ? compared : nil
        let tooLong = outcome?.isTooLong ?? false
        VStack(alignment: .leading, spacing: Space.s) {
            // Neutral segments (round 11a): the system's segmented control took the sheet's green as its fill.
            SheetSegmented(RedoMenu.changesTitle(record),
                           selection: Binding(get: { tooLong ? .raw : cleanupView }, set: { cleanupView = $0 }),
                           options: [CleanupView.changes, .raw]) {
                $0 == .changes ? L("改动", "Changes") : L("原始转写", "Raw transcript")
            }
            // Nothing to compare when it's too long: the raw transcript is all there is.
            .disabled(tooLong)
            if tooLong {
                Text(L("内容太长，无法比较。请查看原始转写。", "Too long to compare. See the raw transcript."))
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
            }
            if tooLong || cleanupView == .raw {
                earlierText(record.rawText)
            } else if case let .compared(segments, blocks)? = outcome {
                if blocks.isLong, blocks.changes > 0 {
                    LongCleanupChanges(raw: record.rawText, cleaned: record.polishedText ?? "", blocks: blocks,
                                       proxy: proxy, navigation: navigation)
                        // Built again for other texts only, not each time the page is (WO-197).
                        .equatable()
                        // Its place in the changes, its opened lines and how many it shows are this dictation's.
                        .id(record.id)
                } else {
                    Text(CleanupComparisons.attributed(segments))
                        .textStyle(.reading)
                        .foregroundStyle(.primary)
                        .textSelection(.enabled)
                        .padding(Space.m)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill))
                        // The strike-through and tint are visual only: VoiceOver reads the text and then what changed.
                        .accessibilityLabel(CleanupComparisons.spoken(segments))
                }
                if let caption = CleanupComparisons.caption(segments) {
                    Text(caption)
                        .textStyle(.detail)
                        .foregroundStyle(Sheet.secondary)
                        .monospacedDigit()
                }
            } else {
                ProgressView().controlSize(.small).frame(maxWidth: .infinity, minHeight: 40)
            }
        }
    }

    /// "Conversation" under a question's answer (WO-99): each turn's question and the start of its answer on one line
    /// each, oldest first, numbered, the one shown on the selected entry's fill. A click on another selects it.
    private func conversation(_ turns: [DictationRecord]) -> some View {
        VStack(alignment: .leading, spacing: Space.xs) {
            Text(L("对话", "Conversation"))
                .textStyle(.headline)
                .foregroundStyle(Sheet.secondary)
                .accessibilityAddTraits(.isHeader)
            VStack(alignment: .leading, spacing: 0) {
                ForEach(Array(turns.enumerated()), id: \.element.id) { index, turn in
                    ConversationTurn(number: index + 1, record: turn, current: turn.id == record.id) {
                        if turn.id != self.record.id { self.select(turn.id) }
                    }
                }
            }
            // The entries' fill 8 past the text's edge, as the list's.
            .padding(.horizontal, -Space.s)
        }
        .accessibilityElement(children: .contain)
    }

    /// The facts as chips (round 9): "0:42", "123 words", "$0.0012" (the words said, not what snippets put in), then
    /// "Translation → English" for a translation dictation or "Edited a selection (240 characters)" for an edit, the app
    /// profile it was made with and the recommended strength that applied, if any, and "On-device (offline)" when the
    /// network was down for some of it.
    private var chips: [(text: String, symbol: String, opens: DictationRecord.ID?)] {
        var chips: [(text: String, symbol: String, opens: DictationRecord.ID?)] = [(record.duration.durationLabel, "clock", nil)]
        let words = WordCount.count(record.finalText)
        if words > 0 { chips.append((L("\(UsageFormat.count(words)) 字", "\(UsageFormat.count(words)) words"), "text.alignleft", nil)) }
        if let cost = record.cost { chips.append((UsageFormat.money(cost), "dollarsign.circle", nil)) }
        if let translation = record.translation {
            chips.append((L("翻译 → \(translation.displayName)", "Translation → \(translation.displayName)"), HomeMode.translate.symbol, nil))
        }
        if record.isCommand {
            let length = record.selectionLength.map { UsageFormat.count($0) } ?? "?"
            chips.append((L("编辑选中文字（\(length) 字符）", "Edited a selection (\(length) characters)"), "text.cursor", nil))
        }
        if record.isAsk {
            if let length = record.selectionLength.map({ UsageFormat.count($0) }) {
                chips.append((L("关于选中文字的提问（\(length) 字符）", "Question about a selection (\(length) characters)"),
                              "questionmark.bubble", nil))
            } else {
                chips.append((L("提问", "Question"), "questionmark.bubble", nil))
            }
            // A follow-up (WO-88): the conversation's first question, while History still has it. Not while the
            // conversation is shown under the answer, which says it already (WO-104): only for a follow-up left alone.
            if let thread = record.askThread, history.conversation(of: record).isEmpty {
                if let first = HistoryStore.shared.records.first(where: { $0.id == thread }) {
                    let question = first.rawText.count > 40 ? String(first.rawText.prefix(40)) + "…" : first.rawText
                    // A link to it (WO-97).
                    chips.append((L("追问：\(question)", "Follow-up to: \(question)"), "bubble.left.and.bubble.right", first.id))
                } else {
                    chips.append((L("追问", "Follow-up"), "bubble.left.and.bubble.right", nil))
                }
            }
        }
        // The custom mode it ran (WO-125), by the name it had then.
        if record.isCustom, let mode = record.customModeName { chips.append((mode, "sparkles", nil)) }
        if let profile = record.profileName { chips.append((profile, "app.badge", nil)) }
        if let kind = record.recommendation.flatMap(AppCategory.init(rawValue:)) {
            chips.append((L("推荐设置：\(kind.strength.displayName)", "Recommended: \(kind.strength.displayName)"), "wand.and.stars", nil))
        }
        // Recognised on this Mac while the network was down: Re-transcribe asks the provider again.
        if record.onDeviceChunks?.isEmpty == false { chips.append((L("设备端识别（离线）", "On-device (offline)"), "wifi.slash", nil)) }
        return chips
    }
}

/// "What clean-up changed" in a long dictation (WO-85): a line with how many changes there are, in how many of the
/// paragraphs; then, in the comparison's light box, the changed paragraphs (or the parts round their
/// changes) with what clean-up did marked as in a short one, the first sentence of the unchanged paragraph after each as
/// context in the secondary colour, and each run of unchanged paragraphs or sentences as one quiet line ("4 paragraphs
/// unchanged") that opens in place. At most `CleanupDiff.changedBlocksShown` changed blocks show at first, and "Show 12
/// more changes" adds as many again, so a dictation that changed throughout doesn't make the page as long as it.
/// The floating bar's ‹ › (WO-93; `ChangeNavigationItems`) and `[` / `]` anywhere in the window scroll the detail to
/// the changed block before or after the one at hand (`ChangeNavigation.current`: the last gone to, or the one nearest
/// the middle as the detail scrolls), and light it for `Motion.feedback`. As Windows.
private struct LongCleanupChanges: View, Equatable {
    /// The texts compared, which the blocks come from: the same texts, the same view.
    let raw: String
    let cleaned: String
    let blocks: CleanupDiff.BlockList
    let proxy: ScrollViewProxy
    /// Its place (WO-93): read and set here, shown by the bar; not observed, so scrolling doesn't redraw the blocks.
    let navigation: ChangeNavigation
    /// The block lit after Previous / Next, until it fades.
    @State private var lit: Int?
    /// Counts the goes, so an older one's fade doesn't put out a newer one's light.
    @State private var serial = 0
    /// The collapsed blocks opened in place.
    @State private var opened: Set<Int> = []
    /// How many changed blocks show (`CleanupDiff.shownCount`).
    @State private var changedShown = CleanupDiff.changedBlocksShown
    @StateObject private var keys = ChangeKeys()

    static func == (a: LongCleanupChanges, b: LongCleanupChanges) -> Bool {
        a.raw == b.raw && a.cleaned == b.cleaned
    }

    var body: some View {
        let shown = CleanupDiff.shownCount(blocks.items, changedBlocks: changedShown)
        VStack(alignment: .leading, spacing: Space.s) {
            summary.id(Self.summaryID)
            VStack(alignment: .leading, spacing: Space.m) {
                ForEach(0..<shown, id: \.self) { index in
                    block(index).id(Self.scrollID(index))
                }
                if shown < blocks.items.count { more(from: shown) }
            }
            .padding(Space.m)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill))
        }
        .background(ChangeKeysWindow(keys: keys))
        .onAppear {
            self.keys.step = { delta in self.step(delta) }
            self.keys.start()
            self.navigation.begin(self.blocks.items) { delta in self.step(delta) }
            // `history-long-next-<lang>.png`: as if Next had been pressed twice, the second change lit and held.
            if UISnapshots.historyNext {
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) {
                    let changed = self.changedIndices
                    if !changed.isEmpty { self.go(to: changed[min(1, changed.count - 1)]) }
                }
            }
            // `narrow-de-history-long.png` (WO-93): the summary line at the top of the detail, to show it wrap.
            if UISnapshots.historySummary {
                let proxy = self.proxy
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) {
                    proxy.scrollTo(Self.summaryID, anchor: .top)
                }
            }
        }
        .onDisappear {
            self.keys.stop()
            self.navigation.end()
        }
    }

    private static func scrollID(_ index: Int) -> String { "cleanup-block-\(index)" }
    private static let summaryID = "cleanup-summary"

    /// "12 changes in 9 of 14 paragraphs", wrapping where it doesn't fit; Previous and Next are on the floating bar
    /// (WO-93).
    private var summary: some View {
        Text(Self.summaryLine(blocks))
            .textStyle(.detail, numeric: true)
            .foregroundStyle(Sheet.secondary)
            .fixedSize(horizontal: false, vertical: true)
            .frame(maxWidth: .infinity, alignment: .leading)
    }

    @ViewBuilder private func block(_ index: Int) -> some View {
        let item = blocks.items[index]
        switch item.kind {
        case .changed:
            Text(CleanupComparisons.attributed(item.segments))
                .textStyle(.reading)
                .foregroundStyle(.primary)
                .textSelection(.enabled)
                .frame(maxWidth: .infinity, alignment: .leading)
                .background {
                    // Lit after Previous / Next, as a landing lights its row.
                    RoundedRectangle(cornerRadius: Radius.control, style: .continuous)
                        .fill(Brand.selection)
                        .padding(-Space.xs)
                        .opacity(lit == index ? 1 : 0)
                        .allowsHitTesting(false)
                        .accessibilityHidden(true)
                }
                // The strike-through and tint are visual only: VoiceOver reads the text and then what changed.
                .accessibilityLabel(CleanupComparisons.spoken(item.segments))
                // Where it's drawn in the detail, for the changed block nearest the middle (WO-93).
                .onGeometryChange(for: CGRect.self) { geometry in
                    geometry.frame(in: .named(ChangeNavigation.space))
                } action: { frame in
                    self.navigation.place(index, frame)
                }
        case .context:
            Text(item.segments.map(\.text).joined())
                .textStyle(.reading)
                .foregroundStyle(Sheet.secondary)
                .textSelection(.enabled)
                .frame(maxWidth: .infinity, alignment: .leading)
        case .collapsed:
            if opened.contains(index) {
                VStack(alignment: .leading, spacing: Space.m) {
                    ForEach(Array(item.texts.enumerated()), id: \.offset) { _, text in
                        Text(text)
                            .textStyle(.reading)
                            .foregroundStyle(Sheet.secondary)
                            .textSelection(.enabled)
                            .frame(maxWidth: .infinity, alignment: .leading)
                    }
                }
            } else {
                Button {
                    withAnimation(Motion.reduced ? nil : Motion.standard) { _ = self.opened.insert(index) }
                } label: {
                    HStack(spacing: Space.xs) {
                        Image(systemName: "chevron.right")
                            .font(.icon(IconSize.small))
                            .accessibilityHidden(true)
                        Text(Self.collapsedLine(item))
                            .textStyle(.detail, numeric: true)
                            .lineLimit(1)
                    }
                    .foregroundStyle(Sheet.secondary)
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .help(L("显示未改动的文字", "Show the unchanged text"))
            }
        }
    }

    /// "Show 12 more changes": as many changed blocks again.
    private func more(from shown: Int) -> some View {
        let left = blocks.changes - blocks.items[shown].firstChange
        return Button {
            self.changedShown += CleanupDiff.changedBlocksShown
        } label: {
            Text(left == 1 ? L("再显示 1 处改动", "Show 1 more change")
                           : L("再显示 \(UsageFormat.count(left)) 处改动", "Show \(UsageFormat.count(left)) more changes"))
                .textStyle(.detail, numeric: true)
                .foregroundStyle(Sheet.primary)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }

    /// The changed blocks' indices, in order.
    private var changedIndices: [Int] {
        blocks.items.indices.filter { blocks.items[$0].kind == .changed }
    }

    /// Goes to the changed block `delta` after the one at hand, held at both ends (`CleanupDiff.stepTarget`, WO-93):
    /// with none at hand, Next goes to the first and Previous to the last one shown, never past "Show N more".
    private func step(_ delta: Int) {
        let shown = CleanupDiff.shownCount(blocks.items, changedBlocks: changedShown)
        guard let target = CleanupDiff.stepTarget(blocks.items, current: navigation.current, delta: delta, shown: shown) else { return }
        go(to: target)
    }

    /// Shows the block (past the shown ones, as many more as "Show N more" adds), scrolls the detail to it once it's
    /// laid out, and lights it; the light fades after `Motion.feedback`, except in the snapshots, which hold it.
    private func go(to index: Int) {
        changedShown = CleanupDiff.changedShown(blocks.items, goingTo: index, from: changedShown)
        navigation.went(to: index)
        lit = index
        serial += 1
        let goes = serial
        let proxy = self.proxy
        DispatchQueue.main.async {
            withAnimation(Motion.reduced || UISnapshots.active ? nil : Motion.standard) {
                proxy.scrollTo(Self.scrollID(index), anchor: .center)
            }
        }
        guard !UISnapshots.active else { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + Motion.feedback) {
            guard self.serial == goes else { return }
            withAnimation(Motion.reduced ? nil : Motion.quick) { self.lit = nil }
        }
    }

    /// "12 changes in 9 of 14 paragraphs"; "3 changes" in a dictation of one long paragraph.
    static func summaryLine(_ blocks: CleanupDiff.BlockList) -> String {
        let n = UsageFormat.count(blocks.changes), p = UsageFormat.count(blocks.paragraphs)
        let c = UsageFormat.count(blocks.changedParagraphs)
        if blocks.paragraphs <= 1 {
            return blocks.changes == 1 ? L("1 处改动", "1 change") : L("\(n) 处改动", "\(n) changes")
        }
        if blocks.changes == 1 { return L("\(p) 段中有 1 段改动，共 1 处", "1 change in 1 of \(p) paragraphs") }
        if blocks.changedParagraphs == 1 {
            return L("\(p) 段中有 1 段改动，共 \(n) 处", "\(n) changes in 1 of \(p) paragraphs")
        }
        return L("\(p) 段中有 \(c) 段改动，共 \(n) 处", "\(n) changes in \(c) of \(p) paragraphs")
    }

    /// "4 paragraphs unchanged", "3 sentences unchanged".
    static func collapsedLine(_ block: CleanupDiff.Block) -> String {
        let n = UsageFormat.count(block.count)
        if block.sentences {
            return block.count == 1 ? L("1 句未改动", "1 sentence unchanged") : L("\(n) 句未改动", "\(n) sentences unchanged")
        }
        return block.count == 1 ? L("1 段未改动", "1 paragraph unchanged") : L("\(n) 段未改动", "\(n) paragraphs unchanged")
    }
}

/// `[` and `]` for Previous and Next change (WO-85) anywhere in History's window while a long comparison shows: a local
/// monitor, as the page's ⌘Z (`PageUndoKeys`). By the character typed, so a layout that types `[` with ⌥ works too;
/// not with ⌘ or ⌃. A text being edited (the search field) keeps them.
final class ChangeKeys: ObservableObject {
    /// The comparison's window (set by `ChangeKeysWindow`).
    fileprivate weak var window: NSWindow?
    /// Goes to the change before (-1) or after (1).
    var step: ((Int) -> Void)?
    private var monitor: Any?

    func start() {
        guard monitor == nil else { return }
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] event in
            guard let self else { return event }
            return self.handle(event)
        }
    }

    func stop() {
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = nil
    }

    private func handle(_ event: NSEvent) -> NSEvent? {
        guard let window, event.window === window,
              event.modifierFlags.intersection([.command, .control]).isEmpty,
              let key = event.characters, key == "[" || key == "]" else { return event }
        if let text = window.firstResponder as? NSTextView, text.isEditable { return event }
        guard let step else { return event }
        step(key == "]" ? 1 : -1)
        return nil
    }
}

/// Finds the window the comparison is in, for its `[` / `]`.
private struct ChangeKeysWindow: NSViewRepresentable {
    let keys: ChangeKeys

    func makeNSView(context: Context) -> Probe {
        let probe = Probe()
        probe.keys = keys
        return probe
    }

    func updateNSView(_ probe: Probe, context: Context) {
        probe.keys = keys
        if let window = probe.window { keys.window = window }
    }

    final class Probe: NSView {
        weak var keys: ChangeKeys?

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            if let window { keys?.window = window }
        }
    }
}

/// A long comparison's place (WO-93), shared by `LongCleanupChanges`, which goes to its changes, and the detail's
/// floating bar, which shows "‹ 2 of 5 ›" (`ChangeNavigationItems`) while one shows. `current` is the changed block
/// at hand: the one gone to last, or, as the detail scrolls, the one nearest its middle (`CleanupDiff.nearestChanged`).
/// One per detail, so per dictation. As Windows.
final class ChangeNavigation: ObservableObject {
    /// The coordinate space of the detail's scroll view, where the changed blocks are measured.
    static let space = "history-detail-scroll"

    /// How many changed blocks the comparison has while it shows; 0 when none shows (the bar shows nothing for it).
    @Published private(set) var count = 0
    /// The changed block at hand, by its index in the blocks; nil before any is gone to or scrolled to.
    @Published private(set) var current: Int?
    /// The comparison's Previous (-1) and Next (1), while it shows.
    private(set) var step: ((Int) -> Void)?
    private var items: [CleanupDiff.Block] = []
    /// Where each changed block shown is drawn, from the top of the detail's scroll view.
    private var frames: [Int: CGRect] = [:]
    private var viewport: CGFloat = 0
    private var atEnd = false
    /// Scrolling doesn't move `current` until then: a go's own scroll is under way.
    private var settling = Date.distantPast
    /// A `spot` is on its way.
    private var spotting = false

    /// The position of `current` among the changed blocks (from 0).
    var position: Int? { CleanupDiff.changedPosition(items, of: current) }

    /// A long comparison shows, with these blocks.
    func begin(_ items: [CleanupDiff.Block], step: @escaping (Int) -> Void) {
        self.items = items
        self.step = step
        frames = [:]
        current = nil
        count = items.reduce(0) { $0 + ($1.kind == .changed ? 1 : 0) }
        spotSoon()
    }

    /// It's gone (closed, the raw transcript chosen, or another dictation).
    func end() {
        items = []
        step = nil
        frames = [:]
        current = nil
        count = 0
    }

    /// Previous / Next went to the block at `index`; the scroll that follows doesn't move it.
    func went(to index: Int) {
        current = index
        settling = Date().addingTimeInterval(Motion.reduced || UISnapshots.active ? 0.1 : 0.6)
    }

    /// The changed block at `index` is drawn at `frame`.
    func place(_ index: Int, _ frame: CGRect) {
        frames[index] = frame
        spotSoon()
    }

    /// The detail is `viewport` tall, and scrolled to its end or not.
    func scrolled(viewport: CGFloat, atEnd: Bool) {
        self.viewport = viewport
        self.atEnd = atEnd
        spotSoon()
    }

    /// One `spot` for everything that moved in this turn of the main loop (WO-197), and after its layout, not in it: a
    /// layout reports each changed block apart, and part-way through some are where they were before.
    private func spotSoon() {
        guard count > 0, !spotting else { return }
        spotting = true
        DispatchQueue.main.async { [weak self] in
            guard let self else { return }
            self.spotting = false
            self.spot()
        }
    }

    /// The changed block nearest the detail's middle (the last on screen at its end) becomes `current`; none on
    /// screen keeps the one there was.
    private func spot() {
        guard count > 0, viewport > 0, Date() >= settling else { return }
        let placed = frames.map { CleanupDiff.BlockFrame(index: $0.key, top: Double($0.value.minY), bottom: Double($0.value.maxY)) }
        guard let nearest = CleanupDiff.nearestChanged(items, frames: placed, viewport: Double(viewport), atEnd: atEnd),
              nearest != current else { return }
        current = nearest
    }
}

/// How tall the detail's scroll view is, and whether it's scrolled to its end (WO-93).
private struct DetailScroll: Equatable {
    let height: CGFloat
    let atEnd: Bool
}

/// "‹ 2 of 5 ›" on History's floating bar while a long comparison shows (WO-93), before Copy and parted from it by a
/// divider: Previous, the changed block at hand among the changed blocks ("– of 5" before any), and Next. Each arrow
/// is off at its end; their tooltips name `[` and `]`. Nothing while no long comparison shows. As Windows.
private struct ChangeNavigationItems: View {
    @ObservedObject var navigation: ChangeNavigation

    var body: some View {
        if navigation.count > 0 {
            let position = navigation.position
            let count = navigation.count
            let at = position.map { UsageFormat.count($0 + 1) } ?? "–"
            let total = UsageFormat.count(count)
            Button { self.navigation.step?(-1) } label: {
                Image(systemName: "chevron.left").accessibilityHidden(true)
            }
            .disabled(position == 0)
            .help(L("上一处改动（[）", "Previous change ([)"))
            .accessibilityLabel(L("上一处", "Previous"))
            Text(L("\(at)/\(total)", "\(at) of \(total)"))
                .textStyle(.body, numeric: true)
                .lineLimit(1)
                .fixedSize()
                .accessibilityLabel(position == nil
                    ? (count == 1 ? L("共 1 段改动", "1 changed paragraph") : L("共 \(total) 段改动", "\(total) changed paragraphs"))
                    : L("第 \(at) 段改动，共 \(total) 段", "Changed paragraph \(at) of \(total)"))
            Button { self.navigation.step?(1) } label: {
                Image(systemName: "chevron.right").accessibilityHidden(true)
            }
            .disabled(position == count - 1)
            .help(L("下一处改动（]）", "Next change (])"))
            .accessibilityLabel(L("下一处", "Next"))
            Divider().frame(height: Space.l)
        }
    }
}

/// The detail's date when the full one doesn't fit (round 11a).
enum HistoryDetailDate {
    /// "Dec 19" ("19. Dez."), for a date in the current year; nil for an earlier year, which keeps its year.
    static func dayWithoutYear(_ date: Date, now: Date = Date(), calendar: Calendar = .current) -> String? {
        guard calendar.isDate(date, equalTo: now, toGranularity: .year) else { return nil }
        return date.formatted(.dateTime.month(.abbreviated).day().locale(Locale.app))
    }
}

/// The two views under "What clean-up changed".
private enum CleanupView: Hashable {
    case changes, raw
}

/// History's list as shown (WO-109): kept with the page, so a redraw that changes nothing reuses it. The records shown
/// are every dictation, or what the search found (see `HistorySearch`), under the chip in force. While a new search runs
/// the last one's finds stay; after a change to the records the search runs again at once, without the pause.
@MainActor private final class HistoryListState: ObservableObject {
    let memo = HistoryListMemo<DictationRecord>(id: \.id, kind: \.kind)
    /// The list's day sections, for the list as last filtered and the day it was grouped on ("Today" moves at midnight).
    private var grouped: (filterings: Int, today: Date, sections: [HistoryPage.DaySection])?

    /// `records` (what `memo` shows now) by day, grouped again only when the list or the day has changed.
    func sections(of records: [DictationRecord]) -> [HistoryPage.DaySection] {
        let today = Calendar.current.startOfDay(for: Date())
        if let grouped, grouped.filterings == memo.filterings, grouped.today == today { return grouped.sections }
        let sections = HistoryPage.sections(of: records)
        grouped = (filterings: memo.filterings, today: today, sections: sections)
        return sections
    }
}

/// History's search (WO-56): its index (`HistorySearchIndex`) is built and searched off the main thread, a search
/// waits for typing to pause (`debounce`), and a newer one cancels the one before. The main thread only filters the
/// records by the IDs found.
@MainActor private final class HistorySearch: ObservableObject {
    /// The IDs of the dictations the search found; nil while the field is empty (or before the first search answers).
    @Published private(set) var matches: Set<DictationRecord.ID>? {
        didSet { revision &+= 1 }
    }
    /// Bumped with each new set of finds, so History's list is filtered again only then (WO-109).
    private(set) var revision = 0
    /// The field holds a search.
    private(set) var isActive = false
    /// The latest index, or its build: each build starts from the one before it, so only what changed is folded again.
    private var indexing: Task<HistorySearchIndex, Never>?
    private var finding: Task<Void, Never>?

    /// How long typing pauses before the search runs.
    static let debounce: Duration = .milliseconds(120)

    /// Rebuilds the index for `records` off the main thread.
    func index(_ records: [DictationRecord]) {
        let previous = indexing
        indexing = Task.detached(priority: .utility) {
            let base = await previous?.value ?? HistorySearchIndex()
            return base.updated(records.map(HistorySearch.document))
        }
    }

    /// Searches for `query` (after the pause, when `debounced`), replacing any search still under way.
    func find(_ query: String, debounced: Bool) {
        finding?.cancel()
        let needle = query.trimmingCharacters(in: .whitespacesAndNewlines)
        isActive = !needle.isEmpty
        guard isActive else {
            // Cleared: everything at once.
            matches = nil
            return
        }
        let indexing = indexing
        finding = Task {
            if debounced {
                try? await Task.sleep(for: Self.debounce)
                guard !Task.isCancelled else { return }
            }
            guard let index = await indexing?.value else { return }
            let found = await Task.detached(priority: .userInitiated) { Set(index.matches(needle) ?? []) }.value
            guard !Task.isCancelled else { return }
            matches = found
        }
    }

    /// What a search looks in: what went in, the clean-up, the transcript, a file's name and a custom mode's (WO-125),
    /// each once.
    nonisolated static func document(_ record: DictationRecord) -> HistorySearchIndex.Document {
        var texts: [String] = []
        let modeName = record.isCustom ? record.customModeName ?? "" : ""
        for text in [record.outputText, record.finalText, record.rawText, record.sourceName ?? "", modeName]
        where !text.isEmpty && !texts.contains(text) {
            texts.append(text)
        }
        return HistorySearchIndex.Document(id: record.id, texts: texts)
    }
}

/// History asked to open on a dictation (WO-219), each time anew.
struct HistoryEntryRequest: Equatable {
    let record: DictationRecord.ID
    private let id = UUID()

    init(record: DictationRecord.ID) { self.record = record }
}

/// Follows what History is asked to open on, and what's selected (WO-219), out of the page's own long body.
private struct HistoryEntryRequests: ViewModifier {
    let wanted: HistoryEntryRequest?
    let selection: DictationRecord.ID?
    let asked: () -> Void
    let selected: () -> Void

    func body(content: Content) -> some View {
        content
            .onChange(of: wanted) { asked() }
            .onChange(of: selection) { selected() }
    }
}

/// Whether "What clean-up changed" is open in History's detail (WO-174): the same for every dictation, kept as it was last
/// left, open for someone who never touched it. How the window looks on this computer, not a setting: `SettingsTransfer`
/// doesn't list it, so it's in no settings file and isn't synced. The snapshots show it open and save nothing.
private enum HistoryChangesOpen {
    private static let key = "historyChangesOpen"

    static var saved: Bool {
        get { UISnapshots.active || UserDefaults.standard.object(forKey: key) as? Bool ?? true }
        set { if !UISnapshots.active { UserDefaults.standard.set(newValue, forKey: key) } }
    }
}

/// What the detail's comparison is waiting for: the text to compare, and whether it's open (WO-174).
private struct ComparisonRequest: Equatable {
    let text: String?
    let open: Bool

    /// How long a dictation is shown before it's compared: longer than a held arrow key stays on each.
    static let pause: Duration = .milliseconds(120)
    /// Time for the dictation's text to be drawn before a long comparison that's already worked out.
    static let textFirst: Duration = .milliseconds(20)
}

/// What clean-up changed in each dictation History shows (`CleanupDiff`), compared off the main thread the first time
/// it's shown and kept, by record, while the page is open.
/// Style's Try it (WO-187) draws its marks and says its counts the same way.
@MainActor final class CleanupComparisons: ObservableObject {
    enum Outcome: Sendable {
        /// The segments, and their blocks for a long dictation (WO-85), both worked out off the main thread.
        case compared([CleanupDiff.Segment], CleanupDiff.BlockList)
        /// Different over too long a stretch to compare (past `CleanupDiff.maxCells`: two texts of some 20,000 characters
        /// that differ throughout, rare).
        case tooLong

        var isTooLong: Bool {
            if case .tooLong = self { return true }
            return false
        }

        /// Takes a while to draw: a long dictation's blocks (WO-85), or the whole raw transcript of one too long to compare.
        var isLong: Bool {
            if case let .compared(_, blocks) = self { return blocks.isLong }
            return true
        }
    }

    /// The texts an outcome was found for: a retry can change a record's text and keep its ID.
    private struct Entry {
        let raw: String
        let cleaned: String
        let outcome: Outcome
    }

    @Published private var entries: [DictationRecord.ID: Entry] = [:]
    /// The snapshots' comparisons, each made once: a page is drawn many times for one picture (WO-197).
    private var pictured: [DictationRecord.ID: Entry] = [:]

    /// A dictation or file that clean-up changed. A translation or an edit of a selection isn't the transcript tidied
    /// up, so those keep the raw transcript alone.
    static func applies(to record: DictationRecord) -> Bool {
        guard let cleaned = record.polishedText else { return false }
        return !record.rawText.isEmpty && cleaned != record.rawText && record.translation == nil && !record.isRequest
    }

    /// The outcome for the record's current texts, nil until it's been compared. The snapshots compare at once, so
    /// the picture never catches it half-way.
    func outcome(for record: DictationRecord) -> Outcome? {
        guard let cleaned = record.polishedText else { return nil }
        if let entry = entries[record.id], entry.raw == record.rawText, entry.cleaned == cleaned { return entry.outcome }
        guard UISnapshots.active else { return nil }
        if let entry = pictured[record.id], entry.raw == record.rawText, entry.cleaned == cleaned { return entry.outcome }
        let outcome = Self.compare(record.rawText, cleaned)
        pictured[record.id] = Entry(raw: record.rawText, cleaned: cleaned, outcome: outcome)
        return outcome
    }

    /// Compares the record's texts off the main thread, unless that's been done.
    func compare(_ record: DictationRecord) async {
        guard let cleaned = record.polishedText, outcome(for: record) == nil else { return }
        let raw = record.rawText
        let outcome = await Task.detached(priority: .userInitiated) { Self.compare(raw, cleaned) }.value
        entries[record.id] = Entry(raw: raw, cleaned: cleaned, outcome: outcome)
    }

    nonisolated static func compare(_ raw: String, _ cleaned: String) -> Outcome {
        guard let segments = CleanupDiff.diff(raw: raw, cleaned: cleaned) else { return .tooLong }
        return .compared(segments, CleanupDiff.blocks(segments))
    }

    /// The cleaned-up text with what clean-up removed struck through in grey and what it added underlined on a light amber
    /// tint. A
    /// removed run that would touch the next one ("~~let's~~Let's") is followed by a plain space, on screen only
    /// (`gapAfter`).
    static func attributed(_ segments: [CleanupDiff.Segment]) -> AttributedString {
        var text = AttributedString()
        for index in segments.indices {
            let segment = segments[index]
            var run = AttributedString(segment.text)
            switch segment.kind {
            case .same:
                break
            case .removed:
                // The words struck, the spaces round them plain (round 13a: "~~um so ~~I" ran into the next word).
                let parts = CleanupDiff.strikeParts(segment.text)
                var body = AttributedString(parts.body)
                body[AttributeScopes.SwiftUIAttributes.ForegroundColorAttribute.self] = Sheet.secondary
                body[AttributeScopes.SwiftUIAttributes.StrikethroughStyleAttribute.self] = Text.LineStyle.single
                run = AttributedString(parts.lead) + body + AttributedString(parts.trail)
            case .added:
                // Amber, the voice colour, underlined: crimson read as an error (round 9 judge).
                run[AttributeScopes.SwiftUIAttributes.BackgroundColorAttribute.self] = Brand.voiceFill.opacity(0.18)
                run[AttributeScopes.SwiftUIAttributes.UnderlineStyleAttribute.self] = Text.LineStyle(pattern: .solid, color: Brand.voiceFill)
            }
            text.append(run)
            // Neither struck nor tinted: a new run with no attributes.
            if gapAfter(segments, index) { text.append(AttributedString(" ")) }
        }
        return text
    }

    /// Whether the removed run at `index` needs a space drawn after it: it doesn't end in whitespace and the run after
    /// it doesn't start with any, so the strike would run straight into the next word. Display only: `CleanupDiff`'s
    /// segments, the spoken summary and Copy stay as they are (the same rule on Windows). Not between two CJK
    /// characters (Han, kana, CJK punctuation), where Chinese and Japanese put no space.
    static func gapAfter(_ segments: [CleanupDiff.Segment], _ index: Int) -> Bool {
        guard index >= 0, index + 1 < segments.count, segments[index].kind == .removed,
              let last = segments[index].text.unicodeScalars.last,
              let first = segments[index + 1].text.unicodeScalars.first else { return false }
        if last.properties.isWhitespace || first.properties.isWhitespace { return false }
        return !(isCJK(last) && isCJK(first))
    }

    /// Han ideographs, kana (`WordCount`'s CJK word characters), CJK punctuation and full-width forms.
    private static func isCJK(_ scalar: Unicode.Scalar) -> Bool {
        WordCount.isCJKWordCharacter(scalar.value) || (0x3000...0x303F).contains(scalar.value)
            || (0xFF00...0xFFEF).contains(scalar.value)
    }

    /// The Changes view for VoiceOver: "I think we should go. Removed: Um, so, uh." (`CleanupDiff.spokenSummary`).
    static func spoken(_ segments: [CleanupDiff.Segment]) -> String {
        CleanupDiff.spokenSummary(segments,
                                  removed: { words in L("删去：\(words)。", "Removed: \(words).") },
                                  added: { words in L("新增：\(words)。", "Added: \(words).") },
                                  separator: L("、", ", "))
    }

    /// "Removed 4 words · added 1", counted as Home counts words (a Chinese character is one); nil when only
    /// whitespace changed.
    static func caption(_ segments: [CleanupDiff.Segment]) -> String? {
        guard CleanupDiff.hasChanges(segments) else { return nil }
        let (removed, added) = CleanupDiff.summary(segments)
        let r = UsageFormat.count(removed), a = UsageFormat.count(added)
        switch (removed, added) {
        case (0, 0): return L("字词没有改动，只改了标点和大小写", "No words changed, only punctuation and capitals")
        case (0, 1): return L("新增 1 字", "Added 1 word")
        case (0, _): return L("新增 \(a) 字", "Added \(a) words")
        case (1, 0): return L("删去 1 字", "Removed 1 word")
        case (_, 0): return L("删去 \(r) 字", "Removed \(r) words")
        case (1, _): return L("删去 1 字 · 新增 \(a) 字", "Removed 1 word · added \(a)")
        default: return L("删去 \(r) 字 · 新增 \(a) 字", "Removed \(r) words · added \(a)")
        }
    }
}

/// Plays the dictation's recording, and while it's playing or paused shows how far it has got. Selecting another
/// dictation or leaving History stops it.
private struct PlaybackControl: View {
    let record: DictationRecord
    @ObservedObject var player: RecordingPlayer
    @ObservedObject var controller: SessionController

    var body: some View {
        let current = player.recordID == record.id
        let playing = current && player.isPlaying
        HStack(spacing: Space.s) {
            if current {
                Text(verbatim: "\(Self.clock(player.elapsed)) / \(Self.clock(player.duration.rounded()))")
                    .textStyle(.caption, numeric: true)
                    .monospacedDigit()
                    .foregroundStyle(Sheet.secondary)
            }
            // A 32 pt circle (round 9).
            Button { player.toggle(record) } label: {
                Image(systemName: playing ? "pause.fill" : "play.fill")
                    .font(.icon(IconSize.regular))
                    .frame(width: Self.side, height: Self.side)
                    .background(Circle().fill(Brand.tile))
                    .contentShape(Circle())
            }
            .buttonStyle(.plain)
            // The microphone would hear it.
            .disabled(controller.state != .idle)
            .help(playing ? L("暂停", "Pause") : L("播放录音", "Play recording"))
            .accessibilityLabel(playing ? L("暂停", "Pause") : L("播放录音", "Play recording"))
        }
        .onDisappear { player.stop(recordID: record.id) }
        .alert(L("无法播放录音", "Couldn't play the recording"), isPresented: Binding(get: { player.failure != nil }, set: { if !$0 { player.failure = nil } })) {
            Button(L("好", "OK")) {}
        } message: {
            Text(player.failure ?? "")
        }
    }

    static let side: CGFloat = 32

    /// "0:07", "12:40": minutes and seconds, cut down to the second.
    static func clock(_ seconds: Double) -> String {
        let whole = max(0, Int(seconds))
        return String(format: "%d:%02d", whole / 60, whole % 60)
    }
}

/// How far a file being transcribed has got: a bar when that can be measured, a spinner otherwise.
private struct FileProgressBar: View {
    let progress: FileTranscription.Progress

    var body: some View {
        if let fraction = progress.fraction {
            ProgressView(value: fraction).progressViewStyle(.linear).controlSize(.small)
        } else {
            ProgressView().progressViewStyle(.linear).controlSize(.small)
        }
    }
}

/// Before files are transcribed: which ones and how long, what their speech-to-text should cost when the model has a
/// per-minute price, and whether to clean the text up.
private struct FileImportSheet: View {
    let urls: [URL]
    /// How many files that came with them aren't audio or video.
    let skipped: Int
    @ObservedObject var settings: AppSettings
    let start: () -> Void
    let cancel: () -> Void
    /// Each file's length, or why it can't be transcribed, once looked at.
    @State private var probes: [URL: Result<Double, FileTranscriptionError>] = [:]

    private var configured: Bool { settings.speechReady }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            Text(L("转写文件", "Transcribe files")).textStyle(.title2)
            Card {
                ScrollView {
                    VStack(spacing: 0) {
                        ForEach(Array(urls.enumerated()), id: \.offset) { index, url in
                            if index > 0 { CardDivider() }
                            row(url)
                        }
                    }
                }
                .frame(maxHeight: 200)
                .fixedSize(horizontal: false, vertical: true)
            }
            if skipped > 0 {
                Text(Self.skippedLine(skipped))
                    .textStyle(.caption)
                    .foregroundStyle(Brand.voice)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Text(estimate)
                .textStyle(.caption)
                .foregroundStyle(Sheet.secondary)
                .fixedSize(horizontal: false, vertical: true)
            Card {
                CardRow(title: L("整理文字", "Clean up text"),
                        subtitle: settings.cleansUp
                            ? L("用整理模型分段整理转写结果，另行计费", "Runs the transcript through the clean-up model, in parts (billed on top)")
                            : settings.polishEnabled ? L("文字整理还没有配置服务商", "Clean-up has no provider set up")
                            : L("文字整理已在设置里关闭", "Clean-up is turned off in Settings"),
                        isOn: Binding(get: { settings.cleansUp && settings.fileCleanUp }, set: { settings.fileCleanUp = $0 }))
                    .disabled(!settings.cleansUp)
            }
            if !configured {
                Banner(symbol: "exclamationmark.triangle.fill", color: .orange, text: settings.speechSetupMessage) { EmptyView() }
            }
            HStack {
                Text(L("结果保存在历史记录里，不会粘贴。", "The text is kept in History; nothing is pasted."))
                    .textStyle(.caption)
                    .foregroundStyle(Sheet.secondary)
                Spacer()
                Button(L("取消", "Cancel"), role: .cancel, action: cancel).keyboardShortcut(.cancelAction)
                Button(L("开始转写", "Transcribe"), action: start)
                    .keyboardShortcut(.defaultAction)
                    .disabled(!configured)
            }
        }
        .padding(20)
        .frame(width: 480)
        .task(id: urls) {
            for url in urls where probes[url] == nil {
                do {
                    probes[url] = .success(try await AudioFileDecoder.duration(of: url))
                } catch {
                    probes[url] = .failure(FileTranscriptionError.reading(error))
                }
            }
        }
    }

    private func row(_ url: URL) -> some View {
        HStack(spacing: Space.s) {
            Image(systemName: FileTranscriber.isVideo(url) ? "film" : "waveform").foregroundStyle(Sheet.secondary).frame(width: 18)
            Text(url.lastPathComponent).textStyle(.body).lineLimit(1).truncationMode(.middle)
            Spacer(minLength: 8)
            switch probes[url] {
            case nil:
                ProgressView().controlSize(.small)
            case let .success(seconds)?:
                Text(seconds.durationLabel).textStyle(.caption, numeric: true).monospacedDigit().foregroundStyle(Sheet.secondary)
            case let .failure(error)?:
                Text(error.localizedDescription).textStyle(.caption).foregroundStyle(Brand.voice).lineLimit(2)
            }
        }
        .padding(.horizontal, Space.m)
        .padding(.vertical, Space.s)
    }

    /// "2 files skipped: not audio or video", once for all of them.
    static func skippedLine(_ count: Int) -> String {
        count == 1 ? L("已跳过 1 个文件：不是音频或视频", "1 file skipped: not audio or video")
            : L("已跳过 \(count) 个文件：不是音频或视频", "\(count) files skipped: not audio or video")
    }

    /// "1 h 12 min in all; speech-to-text should cost about $0.43 (whisper-1 at $0.006/min). Silence isn't sent."
    private var estimate: String {
        guard probes.count == urls.count else { return L("正在读取文件长度…", "Reading how long the files are…") }
        let seconds = probes.values.reduce(0.0) { sum, probe in
            if case let .success(value) = probe { return sum + value }
            return sum
        }
        let total = UsageFormat.duration(seconds)
        if settings.speechEngine == .onDevice {
            return L("共 \(total)，在这台 Mac 上识别，不收费。", "\(total) in all, recognised on this Mac at no cost.")
        }
        let model = settings.sttModel
        let price = PriceStore.shared.price(settings.sttProvider, settings.sttModel)
        if let cost = FileTranscription.estimatedCost(seconds: seconds, price: price), let perMinute = price?.perMinute {
            let rate = UsageFormat.rate(perMinute)
            return L("共 \(total)，语音转文字预计约 \(UsageFormat.money(cost))（\(model) 每分钟 \(rate)）。静音部分不会发送。",
                     "\(total) in all; speech-to-text should cost about \(UsageFormat.money(cost)) (\(model) at \(rate)/min). Silence isn't sent.")
        }
        return L("共 \(total)。\(model) 没有按分钟的价格，无法预估费用。",
                 "\(total) in all. \(model) has no per-minute price, so the cost can't be estimated.")
    }
}


/// "Redo": the dictation's transcript cleaned up again at another strength, or translated, without transcribing the
/// recording again (see `SessionController.redo`). The result replaces the entry's text and goes to the clipboard. In
/// History's More menu (`HistoryDetail.moreEntry`) and the menu-bar panel's context menu (`RedoMenuItems`).
enum RedoMenu {
    /// A finished dictation with a transcript: not a transcribed file, nor an edit of a selection.
    static func applies(to record: DictationRecord) -> Bool {
        (record.status == .done || record.status == .polishFailed) && !record.isFile && !record.isRequest
            && !record.rawText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    /// Whether History's More menu (⋯) shows for the record (WO-150): `more` isn't empty (WO-163). Never an empty menu: a
    /// file with no saved audio while no mode is on has none. As Windows'.
    static func showsMore(_ record: DictationRecord, modesOn: Bool) -> Bool {
        !more(record, modesOn: modesOn).isEmpty
    }

    /// History's More menu for the record (WO-163), in the order both apps draw it: `HistoryMenus.more` with the record's
    /// facts. A file's timed exports (subtitles, text with timestamps) need the chunks' times (`chunkTimes`, WO-153), and
    /// come from the transcript, never from a mode's rewrite.
    static func more(_ record: DictationRecord, modesOn: Bool) -> [HistoryMenuItem] {
        HistoryMenus.more(isFile: record.isFile, hasTranscript: applies(to: record) || appliesAsMode(to: record),
                          modesOn: modesOn, hasTimes: !(record.chunkTimes ?? []).isEmpty, hasAudio: record.hasAudio)
    }

    /// A transcribed file that finished with a transcript (WO-145): its More menu has As a mode › only.
    static func appliesAsMode(to record: DictationRecord) -> Bool {
        (record.status == .done || record.status == .polishFailed) && record.isFile && !record.isRequest
            && hasTranscript(record)
    }

    /// Whether the record has a raw transcript a mode can run on (WO-136); a file's, one at most
    /// `CustomModes.fileTranscriptLimit` characters long (WO-145).
    static func hasTranscript(_ record: DictationRecord) -> Bool {
        !record.rawText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    /// Why a mode can't run on the record: a file's transcript past `CustomModes.fileTranscriptLimit` (WO-145); nil
    /// when it can.
    static func modeBlocked(_ record: DictationRecord) -> String? {
        record.isFile && hasTranscript(record) && !CustomModes.fitsFile(record.rawText) ? CustomModes.fileTooLong : nil
    }

    /// The title of the comparison of what went in with the transcript: "What “Email reply” changed" for a custom mode's
    /// record (WO-136, the name it was made with), "What clean-up changed" for any other. As Windows'.
    static func changesTitle(_ record: DictationRecord) -> String {
        if record.isCustom, let name = record.customModeName?.trimmingCharacters(in: .whitespacesAndNewlines), !name.isEmpty {
            return L("“\(name)”改了什么", "What “\(name)” changed")
        }
        return L("整理改了什么", "What clean-up changed")
    }
}

/// "As a mode ›" (WO-136): each of the speaker's modes that's on, by name; the record's raw transcript goes through it.
/// Hidden while no mode is on, disabled for a record with no transcript, and for a file whose transcript is too long
/// (WO-145), with the reason under it.
private struct RedoModeChoices: View {
    let record: DictationRecord
    let controller: SessionController
    /// Read for the modes that are on now, and redrawn when they change.
    @ObservedObject private var settings = AppSettings.shared
    /// A submenu in History's More menu; a section in the menu-bar panel's context menu.
    let asSection: Bool

    init(record: DictationRecord, controller: SessionController, asSection: Bool = false) {
        self.record = record
        self.controller = controller
        self.asSection = asSection
    }

    private var modes: [CustomMode] { settings.customModes.filter(\.isOn) }

    var body: some View {
        if !modes.isEmpty {
            if asSection {
                Section(L("用模式", "As a mode")) { items }
            } else {
                Menu(L("用模式", "As a mode")) { items }
                    .disabled(!runs)
                // A file's transcript too long for a mode (WO-145): the submenu is off, and this says why.
                if let blocked = RedoMenu.modeBlocked(record) {
                    Button(blocked) {}
                        .disabled(true)
                }
            }
        }
    }

    /// Whether a mode can run on the record now: it has a transcript, and a file's isn't too long.
    private var runs: Bool { RedoMenu.hasTranscript(record) && RedoMenu.modeBlocked(record) == nil }

    @ViewBuilder private var items: some View {
        ForEach(modes) { mode in
            Button(mode.name) { controller.redo(record, as: .mode(mode.id)) }
                .disabled(!runs)
        }
    }
}

/// An action of History's row with its label, or as its icon alone (WO-20). As an icon its label is the tooltip and the
/// accessible name; labelled, the tooltip is `help`, when there is one.
private struct ActionLabel: ViewModifier {
    let labelled: Bool
    let name: String
    var help: String? = nil

    @ViewBuilder
    func body(content: Content) -> some View {
        if !labelled {
            content
                .labelStyle(.iconOnly)
                .help(name)
                .accessibilityLabel(name)
        } else if let help {
            content.help(help)
        } else {
            content
        }
    }
}

/// The choices of `RedoMenu`, also in the context menu of the menu-bar panel's recent dictations.
struct RedoMenuItems: View {
    let record: DictationRecord
    let controller: SessionController

    var body: some View {
        Section(L("重新整理", "Clean up again")) {
            ForEach(PolishStrength.allCases) { strength in
                Button(strength == .off ? L("原始转写", "Raw transcript") : strength.displayName) {
                    controller.redo(record, as: .cleanUp(strength))
                }
            }
        }
        Section(L("翻译成", "Translate into")) {
            ForEach(TranslationLanguage.allCases, id: \.self) { language in
                Button(language.nativeName) { controller.redo(record, as: .translate(TranslationTarget(language))) }
            }
        }
        RedoModeChoices(record: record, controller: controller, asSection: true)
    }
}

/// The rows of History's "Details" (round 9b): where the text went and where the wait after letting go of the key went,
/// from what was measured (`DictationRecord.Timing`). The same rows, in the same order, on Windows.
enum HistoryDetails {
    struct Row: Identifiable {
        let name: String
        let value: String
        var id: String { name }
    }

    static func rows(_ timing: DictationRecord.Timing?) -> [Row] {
        guard let timing else { return [] }
        var rows: [Row] = []
        if let delivery = timing.delivery.flatMap(deliveryText) {
            rows.append(Row(name: L("去向", "Went to"), value: delivery))
        }
        if let delivered = timing.delivered {
            rows.append(Row(name: L("松键到出字", "Ready after"), value: seconds(delivered)))
        }
        if let transcription = timing.transcription {
            var value = seconds(transcription)
            if let backup = timing.transcriptionBackupChunks {
                value += backup == 1 ? L("（备用转写 1 段）", " (backup for 1 segment)") : L("（备用转写 \(backup) 段）", " (backup for \(backup) segments)")
            }
            rows.append(Row(name: L("转写", "Transcription"), value: value))
        }
        if let polish = timing.polish {
            var value = seconds(polish)
            if let first = timing.polishFirstToken {
                value += L("（首字 \(seconds(first))）", " (first token \(seconds(first)))")
            }
            if let early = timing.polishPartsEarly, let parts = timing.polishParts {
                value += L(" · \(early)/\(parts) 段提前开始整理", " · \(early) of \(parts) parts started early")
            }
            rows.append(Row(name: L("整理", "Clean-up"), value: value))
        }
        if let model = timing.polishModel {
            rows.append(Row(name: L("整理模型", "Clean-up model"),
                            value: timing.usedBackup == true ? L("\(model)（备用）", "\(model) (backup)") : model))
        }
        if timing.usedContext == true {
            rows.append(Row(name: L("上下文", "Context"), value: L("参考了光标附近的文字", "Text around the cursor")))
        }
        return rows
    }

    /// "Pasted at the cursor", "Typed into the Scratchpad", "Copied (no text field)", "Not pasted, on the clipboard".
    static func deliveryText(_ delivery: String) -> String? {
        switch delivery {
        case "pasted": return L("粘贴到光标处", "Pasted at the cursor")
        case "scratchpad": return L("写进了草稿本", "Typed into the Scratchpad")
        case "copied": return L("已复制（没有输入框）", "Copied (no text field)")
        case "failed": return L("没有粘贴上，已在剪贴板", "Not pasted, on the clipboard")
        default: return nil
        }
    }

    /// "1.2 s" ("1.2 秒"), as the timing summary writes it.
    static func seconds(_ value: Double) -> String {
        // In the UI language's digits, as the cost beside it ("0,9 s" in German; round 11b).
        LocalNumbers.current.decimal(value, digits: 1, minimumDigits: 1) + L(" 秒", " s")
    }
}
