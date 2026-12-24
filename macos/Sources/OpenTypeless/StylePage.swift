// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import Combine
import SwiftUI
import TypelessCore
import UniformTypeIdentifiers

// MARK: - Style

/// The place Words (4.0, WO-218): on the stage what its words put right, under it the vocabulary and the snippets on the left
/// and You on the right (`WordsHalves`). Where there's no room for two halves, Words and You are its tabs, a page each
/// (WO-217), and this draws the one chosen. As Windows' `StylePage`.
struct StylePage: View {
    enum Part { case words, style }

    @ObservedObject var settings: AppSettings
    let part: Part
    /// An imported file's terms (and, from another app, snippets), waiting for the user to confirm what it adds.
    @State private var pendingImport: VocabularyImport?
    @State private var notice: Notice?
    @State private var exported = false
    /// The vocabulary's rows as last worked out: the stage and the list show the same ones.
    @State private var made = MadeRows()
    /// The page's Undo for its removals (WO-68, WO-78), in the foot of the list the term, learned term or snippet left.
    /// It outlives the page: leaving it doesn't end an Undo, only its time does (`UndoFootModel`).
    @ObservedObject private var undo: UndoFootModel

    init(settings: AppSettings, part: Part) {
        self.settings = settings
        self.part = part
        // The `crowded-<lang>-words-undo.png` snapshot shows the foot after one removal.
        undo = UISnapshots.undoSample.map { UndoFootModel(sample: UndoNotes.removed($0.name), in: $0.list) } ?? .style
    }

    private struct VocabularyImport {
        let terms: [String]
        var snippets: [Snippet] = []
        /// The confirmation's title and its preview: what's new, what's already there, what's left out.
        let title: String
        let message: String
    }

    private struct Notice {
        let title: String
        let message: String
    }

    /// Whether Words and You stand side by side in a detail area `width` wide: the tabs are gone then (`PlaceHead`).
    static func isWide(_ width: CGFloat) -> Bool {
        SheetPlacement(width: width).column >= Sheet.twoColumnsFrom
    }

    var body: some View {
        GeometryReader { outer in
            let wide = Self.isWide(outer.size.width)
            PageScaffold(page: part == .words ? .words : .you) {
                if wide || part == .words { WordStage(sample: WordSample.of(rows.rows)) }
                if wide {
                    WordsHalves {
                        words(most: Self.listMost(outer.size.height))
                        CardSection(title: L("你", "You"), fills: true) { YouCard(settings: settings) }
                    }
                } else if part == .words {
                    words(most: Self.listMost(outer.size.height))
                } else {
                    SheetPanel { YouCard(settings: settings) }
                }
            }
        }
        .undoFootKeys(undo)
        .alert(pendingImport?.title ?? "",
               isPresented: Binding(get: { pendingImport != nil }, set: { if !$0 { pendingImport = nil } }),
               presenting: pendingImport) { pending in
            Button(L("导入", "Import")) {
                undo.edited()
                if !pending.terms.isEmpty { settings.importVocabulary(pending.terms) }
                if !pending.snippets.isEmpty { settings.importSnippets(pending.snippets) }
            }
            Button(L("取消", "Cancel"), role: .cancel) {}
        } message: { pending in
            Text(pending.message)
        }
    }

    /// The most the vocabulary's list shows on a page `height` tall before it scrolls: at the size the window opens at seven
    /// rows and a half, with the snippets under it still in sight; a taller window shows more.
    private static func listMost(_ height: CGFloat) -> CGFloat {
        min(BoundedListMetrics.tallMaxHeight, max(7.5 * WordRow.height, height - 431))
    }

    private var rows: MadeRows.Made {
        made.current(vocabulary: settings.vocabulary, learned: settings.learnedTerms, starred: settings.storedStars) {
            settings.vocabularyList
        }
    }

    /// The vocabulary, and the snippets under it.
    private func words(most: CGFloat) -> some View {
        VStack(alignment: .leading, spacing: Space.xl) {
            CardSection(title: L("词汇表", "Vocabulary"),
                        help: L("用逗号或换行分隔，比如人名、产品名、项目名。支持的语音模型会把它们当作拼写提示，整理时也会按这里的写法纠正识别错误。写成「TypeList → Typeless」，以后识别出左边的词就一律换成右边的写法。",
                                "Comma- or line-separated: names, products, projects. Speech-to-text models that take them get these as spelling hints, and clean-up uses these spellings to fix recognition errors. Write “TypeList → Typeless” to always replace what was heard with your spelling.") + "\n\n"
                            + StarredWordsText.help,
                        accessory: AnyView(transferLinks)) {
                VocabularyList(settings: settings, undo: undo, made: made, maxHeight: most)
                CardDivider()
                spellingRows
            }
            SnippetSection(settings: settings, undo: undo)
        }
    }

    /// The two ways spelling is picked up besides the list (WO-179), on one line under it, or a row each where they don't fit.
    private var spellingRows: some View {
        ViewThatFits(in: .horizontal) {
            HStack(spacing: Space.l) {
                SpellingSwitch(title: L("从我的修改中学习", "Learn from my corrections"), help: Self.learnHelp, isOn: $settings.learnFromEdits)
                Spacer(minLength: 0)
                SpellingSwitch(title: L("参考光标附近的文字拼写名字", "Use text around the cursor to spell names"),
                               shown: L("参考光标附近的文字", "Use text around the cursor"), help: Self.contextHelp,
                               isOn: $settings.useCursorContext)
            }
            VStack(alignment: .leading, spacing: 0) {
                CardRow(title: L("从我的修改中学习", "Learn from my corrections"), help: Self.learnHelp, isOn: $settings.learnFromEdits)
                CardDivider()
                CardRow(title: L("参考光标附近的文字拼写名字", "Use text around the cursor to spell names"), help: Self.contextHelp,
                        isOn: $settings.useCursorContext)
            }
        }
    }

    private static var contextHelp: String {
        L("开始录音时，读取你正在输入的文本框里光标前后最多 1500 个字符，连同转写一起发给文字整理模型，只用来把你说到的名字和术语拼成那里的写法，不会把其中的内容抄进你的文字。密码框永远不会读取，这些文字也不会保存在历史记录里。",
          "When recording starts, up to 1,500 characters around your cursor in the field you're dictating into are read and sent with the transcript to your clean-up models, only so that the names and terms you say are spelled the way they appear there. Nothing from it is copied into your text. Password fields are never read, and the text isn't kept in History.")
    }

    private static var learnHelp: String {
        L("粘贴后如果你改了某个识别错的词（比如把 TypeList 改成 Typeless），离开输入框或发送后会自动把它加进词汇表。能读取的输入框直接比较前后内容；读不到的（微信、Firefox、Electron 应用等）会跟随你粘贴后的按键，但用中文、日文、韩文输入法打的字跟随不了。只学发音相近的改动，不学改写、改数字和普通词替换。一切都在本机完成。",
          "If you fix a misrecognised word after pasting (say TypeList → Typeless), it's added to the vocabulary once you leave the field or send. Where the field can be read, its text is compared; where it can't (WeChat, Firefox, Electron apps…), the keys you press after the paste are followed, though not text typed with a Chinese, Japanese or Korean input method. Only sound-alike fixes are learned, never rewrites, changed numbers or ordinary word swaps. All of it stays on this Mac.")
    }

    // MARK: Import and export

    /// Import and Export, at the end of the vocabulary's title line.
    private var transferLinks: some View {
        HStack(spacing: Space.l) {
            // A menu, as Export's: a word list, or what another dictation app exported (WO-62).
            Menu {
                Button(L("词表（CSV 或文本）…", "Word list (CSV or text)…")) { importVocabulary() }
                Divider()
                ForEach(AppImport.Source.allCases, id: \.self) { source in
                    let name = source.name
                    Button(L("从 \(name) 导入…", "From \(name)…")) { self.importFromApp(source) }
                }
            } label: {
                Text(L("导入", "Import"))
            }
            .menuStyle(.button)
            .buttonStyle(SheetLinkButtonStyle(glyph: "chevron.down"))
            .menuIndicator(.hidden)
            .fixedSize()
            .help(L("从词表文件，或 Wispr Flow、VoiceInk、Aqua Voice 导出的文件添加词汇和快捷短语。保存前会先列出哪些是新的、哪些已经有了、哪些没有导入。Typeless 没有导出功能：为它准备的词表 CSV 可以当作词表文件导入。",
                    "Add terms and snippets from a word list, or from what Wispr Flow, VoiceInk or Aqua Voice export. Before anything is saved, you see what's new, what you already have and what's left out. Typeless has no export: a word-list CSV made for it imports as a word list."))
            Menu {
                Button(L("CSV（含学到的误听写法）…", "CSV (with how learned terms were misheard)…")) { exportVocabulary(csv: true) }
                Button(L("纯文本（每行一个词）…", "Plain text (one term per line)…")) { exportVocabulary(csv: false) }
            } label: {
                Text(exported ? L("已导出", "Exported") : L("导出", "Export"))
            }
            // Its chevron says there's a choice of format, as Windows' Export shows one.
            .menuStyle(.button)
            .buttonStyle(SheetLinkButtonStyle(glyph: "chevron.down"))
            .menuIndicator(.hidden)
            .fixedSize()
            .disabled(settings.vocabulary.isEmpty)
        }
        // On the buttons rather than the page, which already has the import confirmation: one alert per view.
        .alert(notice?.title ?? "", isPresented: Binding(get: { notice != nil }, set: { if !$0 { notice = nil } }), presenting: notice) { _ in
            Button(L("好", "OK")) {}
        } message: { notice in
            Text(notice.message)
        }
    }

    /// Reads the file, then asks before adding what's new to the vocabulary.
    private func importVocabulary() {
        Exports.chooseFile(types: VocabularyTransfer.importExtensions.compactMap { UTType(filenameExtension: $0) }) { url in
            Task {
                switch await Exports.readVocabulary(url) {
                case let .failure(error):
                    notice = Notice(title: L("无法导入", "Couldn't import"), message: error.message)
                case let .success(terms):
                    let plan = VocabularyTransfer.plan(terms, existing: settings.vocabularyList)
                    if terms.isEmpty {
                        notice = Notice(title: L("文件里没有词", "No terms in this file"),
                                        message: L("每行一个词，或用逗号分隔；CSV 文件取第一列。",
                                                   "Put one term per line or separate them with commas; from a CSV file, the first column is used."))
                    } else if plan.added.isEmpty {
                        // Nothing to add, but importing still means the user wants these terms (see importVocabulary).
                        settings.importVocabulary(terms)
                        let message: String
                        if plan.tooLong + plan.overLimit + plan.sameHeard > 0 {
                            message = Self.importSummary(plan)
                        } else if plan.known == 1 {
                            message = L("文件里的词已经在词汇表里了。", "The term in the file is already in your vocabulary.")
                        } else {
                            message = L("文件里的 \(plan.known) 个词都已经在词汇表里了。", "All \(plan.known) terms in the file are already in your vocabulary.")
                        }
                        notice = Notice(title: L("没有新词可导入", "Nothing new to import"), message: message)
                    } else {
                        pendingImport = VocabularyImport(terms: terms, title: Self.importTitle(plan.added.count), message: Self.importSummary(plan))
                    }
                }
            }
        }
    }

    /// Reads another app's export (WO-62), then shows what it adds to the vocabulary and the snippets, what's already
    /// there and what's left out, and saves only when the user says Import. The same as Windows' ImportFromApp.
    private func importFromApp(_ source: AppImport.Source) {
        Exports.chooseFile(types: source.extensions.compactMap { UTType(filenameExtension: $0) }) { url in
            Task {
                switch await Exports.readAppImport(url, source: source) {
                case let .failure(error):
                    self.notice = Notice(title: L("无法导入", "Couldn't import"), message: error.message)
                case let .success(file):
                    if file.isEmpty {
                        self.notice = Notice(title: L("文件里没有可导入的内容", "Nothing to import in this file"), message: Exports.appImportHint(source))
                        return
                    }
                    let terms = VocabularyTransfer.plan(file.entries, existing: self.settings.vocabularyList)
                    let snippets = AppImport.plan(snippets: file.snippets, existing: self.settings.snippets)
                    let summary = Self.appImportSummary(file, terms: terms, snippets: snippets)
                    if terms.added.isEmpty && snippets.added.isEmpty {
                        // Nothing to add, but importing still means the user wants these terms (see importVocabulary).
                        if !file.entries.isEmpty { self.settings.importVocabulary(file.entries) }
                        self.notice = Notice(title: L("没有新词可导入", "Nothing new to import"), message: summary)
                    } else {
                        let name = source.name
                        self.pendingImport = VocabularyImport(terms: file.entries, snippets: file.snippets,
                                                              title: L("从 \(name) 导入？", "Import from \(name)?"), message: summary)
                    }
                }
            }
        }
    }

    /// The preview of another app's export: the new terms (the first few) and what's left out of the vocabulary, the new
    /// snippets and what's left out of them, and the entries the file held that couldn't be taken. As Windows'
    /// AppImportSummary.
    static func appImportSummary(_ file: AppImport.File, terms: VocabularyTransfer.ImportPlan, snippets: AppImport.SnippetPlan) -> String {
        var parts: [String] = []
        if !file.entries.isEmpty {
            parts.append(L("词汇表：\(terms.added.count) 个新词条", "Vocabulary: \(terms.added.count) new"))
            let vocabulary = importSummary(terms)
            if !vocabulary.isEmpty { parts.append(vocabulary) }
        }
        if !file.snippets.isEmpty {
            parts.append(L("快捷短语：\(snippets.added.count) 个新的", "Snippets: \(snippets.added.count) new"))
            if !snippets.added.isEmpty {
                parts.append(snippets.added.prefix(10).map { "“\($0.trigger)”" }.joined(separator: L("、", ", ")) + (snippets.added.count > 10 ? "…" : ""))
            }
            if snippets.known > 0 { parts.append(L("已经有的快捷短语：\(snippets.known)", "Already in your snippets: \(snippets.known)")) }
            if snippets.conflicting > 0 {
                parts.append(L("触发词和你已有的快捷短语相同，保留你的，没有导入：\(snippets.conflicting)",
                               "Left out, a snippet of yours has the same trigger (yours is kept): \(snippets.conflicting)"))
            }
            if snippets.tooLong > 0 {
                let trigger = SnippetExpander.maxTriggerLength, text = SnippetExpander.maxExpansionLength
                parts.append(L("触发词超过 \(trigger) 个字符或内容超过 \(text) 个字符，没有导入：\(snippets.tooLong)",
                               "Left out, a trigger over \(trigger) or a text over \(text) characters: \(snippets.tooLong)"))
            }
        }
        if file.unusable > 0 {
            parts.append(L("含逗号、换行或箭头，词汇表放不下，没有导入：\(file.unusable)",
                           "Left out, holding a comma, line break or arrow, which the vocabulary can't keep: \(file.unusable)"))
        }
        if file.unreadable > 0 { parts.append(L("无法读取，没有导入：\(file.unreadable)", "Left out, couldn't be read: \(file.unreadable)")) }
        return parts.joined(separator: "\n\n")
    }

    private func exportVocabulary(csv: Bool) {
        let terms = settings.vocabularyForExport
        let name = Exports.fileName(L("OpenTypeless 词汇表", "OpenTypeless Vocabulary"), extension: csv ? "csv" : "txt")
        Exports.chooseDestination(name: name, type: csv ? .commaSeparatedText : .plainText) { url in
            Task {
                if let failure = await Exports.write(to: url, { VocabularyTransfer.data(terms, csv: csv) }) {
                    notice = Notice(title: L("导出失败", "Couldn't export"), message: failure)
                    return
                }
                exported = true
                try? await Task.sleep(nanoseconds: 1_500_000_000)
                exported = false
            }
        }
    }

    private static func importTitle(_ count: Int) -> String {
        count == 1 ? L("导入 1 个新词？", "Import 1 new term?") : L("导入 \(count) 个新词？", "Import \(count) new terms?")
    }

    /// The first few new terms, what's left out and why, and how many of the file's terms are already in the vocabulary.
    static func importSummary(_ plan: VocabularyTransfer.ImportPlan) -> String {
        var parts: [String] = []
        if !plan.added.isEmpty {
            parts.append(plan.added.prefix(10).joined(separator: L("、", ", ")) + (plan.added.count > 10 ? "…" : ""))
        }
        let length = VocabularyTransfer.maxTermLength, limit = VocabularyTransfer.maxTerms
        if plan.tooLong == 1 {
            parts.append(L("有 1 个条目超过 \(length) 个字符，没有导入。", "1 entry longer than \(length) characters is left out."))
        } else if plan.tooLong > 1 {
            parts.append(L("有 \(plan.tooLong) 个条目超过 \(length) 个字符，没有导入。", "\(plan.tooLong) entries longer than \(length) characters are left out."))
        }
        if plan.overLimit == 1 {
            parts.append(L("词汇表最多 \(limit) 个词，另有 1 个没有导入。", "The vocabulary holds up to \(limit) terms, so 1 more is left out."))
        } else if plan.overLimit > 1 {
            parts.append(L("词汇表最多 \(limit) 个词，另有 \(plan.overLimit) 个没有导入。", "The vocabulary holds up to \(limit) terms, so \(plan.overLimit) more are left out."))
        }
        if plan.sameHeard > 0 {
            parts.append(L("同一个听到的说法已经有纠正，保留你的，没有导入：\(plan.sameHeard)",
                           "Left out, the same heard form is already corrected (yours is kept): \(plan.sameHeard)"))
        }
        if plan.known == 1 {
            parts.append(L("另有 1 个已经在词汇表里。", "1 more is already in your vocabulary."))
        } else if plan.known > 1 {
            parts.append(L("另有 \(plan.known) 个已经在词汇表里。", "\(plan.known) more are already in your vocabulary."))
        }
        return parts.joined(separator: "\n\n")
    }
}

extension View {
    /// A one-line text field on a sheet (round 11 §2): plain text on the control fill, 26 tall, the control's corners, no
    /// border.
    fileprivate func sheetField() -> some View {
        textFieldStyle(.plain)
            .textStyle(.body)
            .padding(.horizontal, Space.s)
            .frame(height: Sheet.controlHeight)
            .background(RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous).fill(Sheet.controlFill))
    }
}

/// A multi-line field in a card's row, with a hint inside it while it's empty (none when `placeholder` is empty). The
/// field look Home's Try-it box has: a 1 pt hairline at rest; while it has the focus, a 1.5 pt ink ring at 35 % and a
/// 3 pt halo of ink at 8 % outside it. No scroller until the text overflows (`OverlayScrollers`). Its place in the card is
/// the caller's (WO-34): the rows' inset all round when it's alone in a card, the rows' text inset under the row it
/// belongs to. As `paper` (round 9 §4.6, the clean-up preferences), it has no field of its own: the card is the sheet,
/// the text in the reading size, with no fill, edge or ring; the caret shows the focus, as on a page of Notes. On a quiet
/// sheet (round 11), which has no card to be the paper, every one is a field on the sheet's control fill, with the
/// control's corners and no edge at rest; the ink ring and halo while it has the focus.
struct NoteEditor: View {
    @Binding var text: String
    let placeholder: String
    let height: CGFloat
    var paper = false
    /// The height while the field is empty and not being typed in, if it's shorter then (round-9b judge: the clean-up
    /// preferences' empty sheet was a tall blank card). It grows to `height` as it takes the focus.
    var collapsedHeight: CGFloat? = nil
    /// Where the caret and selection are, when the page needs them: a snippet's Variables put a token there (WO-97).
    var selection: Binding<TextSelection?>? = nil
    /// The text fades at the edges it's scrolled past (WO-133, `EditorEdgeFade`): a custom mode's instruction, as the
    /// HUD's long answer fades.
    var fadesEdges = false
    /// The field's height follows its text (WO-137): as tall as the text at the field's width, at least the range's lower
    /// bound in lines and at most its upper one, then it scrolls. `height` is then unused. A custom mode's instruction.
    var fitLines: ClosedRange<Int>? = nil
    /// It takes the keyboard as it appears (an example just added, WO-195); never in the pictures.
    var takesFocus = false
    /// On the stage (4.0, `StageField`): in the reading size and the quiet colour of what's said, with a fill and an edge only
    /// while it's pointed at or typed in.
    var onStage = false
    @FocusState private var focused: Bool
    @State private var hovering = false
    @Environment(\.settingsCards) private var onSheet

    /// The height now: `collapsedHeight` while empty and unfocused, else `height`.
    private var currentHeight: CGFloat {
        if let collapsedHeight, text.isEmpty, !focused { return collapsedHeight }
        return height
    }

    var body: some View {
        let radius = onSheet ? Sheet.controlRadius : Radius.control
        let field = RoundedRectangle(cornerRadius: radius, style: .continuous)
        let paper = self.paper && !onSheet
        let stageFill = Brand.ink.opacity(hovering || focused ? 0.05 : 0)
        let fill = onStage ? stageFill : onSheet ? Sheet.controlFill : paper ? Color.clear : Color(nsColor: .textBackgroundColor)
        let rest = onSheet || onStage || paper ? Color.clear : Color.primary.opacity(0.10)
        let style: TextStyle = paper || onStage ? .reading : .body
        let inset: CGFloat = paper ? 0 : Space.s
        editor
            .textStyle(style)
            .scrollContentBackground(.hidden)
            .focused($focused)
            .background(OverlayScrollers(focused: focused).accessibilityHidden(true))
            .modifier(EditorEdgeFade(enabled: fadesEdges))
            .padding(inset)
            .modifier(EditorHeight(height: currentHeight, fitLines: fitLines, text: text, style: style, inset: inset))
            // Its first line, for the snapshots' ink check (WO-176).
            .textRect(text, insets: EdgeInsets(top: inset, leading: inset, bottom: 0, trailing: inset), line: Space.xl)
            .background(field.fill(fill))
            // The text view sets its first character 5 pt in from its edge (the line fragment padding).
            .modifier(FieldPrompt(prompt: placeholder, isEmpty: text.isEmpty, alignment: .topLeading,
                                  insets: EdgeInsets(top: inset, leading: inset + 5, bottom: 0, trailing: inset),
                                  style: style, wraps: true))
            .overlay(field.strokeBorder(paper ? Color.clear : focused ? Brand.ink.opacity(0.35) : rest,
                                        lineWidth: focused ? 1.5 : 1))
            .overlay(
                // The halo, just outside the field.
                RoundedRectangle(cornerRadius: radius + 3, style: .continuous)
                    .strokeBorder(Brand.ink.opacity(focused && !paper ? 0.08 : 0), lineWidth: 3)
                    .padding(-3) // spacing-exempt: the halo's 3 pt stroke, just outside the field
                    .allowsHitTesting(false)
            )
            .animation(Motion.reduced ? nil : Motion.quick, value: focused)
            .animation(Motion.reduced ? nil : Motion.quick, value: currentHeight)
            .onHover { inside in if self.onStage { self.hovering = inside } }
            .onAppear {
                guard takesFocus, !UISnapshots.active else { return }
                DispatchQueue.main.async { self.focused = true }
            }
    }

    /// The text view, with its selection bound when the page wants it.
    @ViewBuilder private var editor: some View {
        if let selection {
            TextEditor(text: $text, selection: selection)
        } else {
            TextEditor(text: $text)
        }
    }
}

/// Examples of clean-up preferences under the field, as chips: clicking one adds its line to the text (on a line of its
/// own after what's there). One already in the text isn't offered. The same as Windows' `InstructionExamples`.
struct InstructionExamples: View {
    @Binding var text: String

    /// The examples, in the app's language: the clean-up model reads them as they're written.
    static var examples: [String] {
        [L("不要使用列表", "Never use bullet lists"),
         L("保留我的口语语气", "Keep my casual tone"),
         L("英文术语保持小写", "Keep technical terms lowercase")]
    }

    var body: some View {
        let offered = Self.examples.filter { !text.contains($0) }
        if !offered.isEmpty {
            ChipFlow {
                ForEach(offered, id: \.self) { example in
                    Button { add(example) } label: {
                        HStack(spacing: Space.xs) {
                            Image(systemName: "plus")
                                .font(.icon(IconSize.small, weight: .semibold))
                                .foregroundStyle(.secondary)
                            Text(example).textStyle(.body).lineLimit(1)
                        }
                        .padding(.horizontal, Space.m)
                        .frame(height: StyleChipMetrics.height)
                        // The sheet's control fill (round 11), as its buttons and fields.
                        .background(Capsule().fill(Sheet.controlFill))
                        .contentShape(Capsule())
                    }
                    .buttonStyle(.plain)
                    .accessibilityLabel(L("添加「\(example)」", "Add “\(example)”"))
                }
            }
        }
    }

    /// Adds `example` on a line of its own after what's already there.
    private func add(_ example: String) {
        let kept = text.trimmingCharacters(in: .whitespacesAndNewlines)
        text = kept.isEmpty ? example : kept + "\n" + example
    }
}

/// The page's chips (§4.6): 28 tall, capsules, as Windows' `ChipHeight`.
enum StyleChipMetrics {
    static let height: CGFloat = 28
}

/// Shows a text editor's scroller only while there's something to scroll to. SwiftUI's `TextEditor` sits in an
/// `NSScrollView` that, for a mouse user (legacy scrollers), draws a scroller's track all the time, even round an empty
/// box. Used as the editor's background, so it has the editor's frame: the text view's scroll view under its centre is
/// the editor's, and is set to hide its scrollers when the text fits and to use overlay scrollers when it doesn't.
private struct OverlayScrollers: NSViewRepresentable {
    /// The editor's focus: a change sets the scroll view again, after SwiftUI's own update of it.
    let focused: Bool

    func makeNSView(context: Context) -> Probe { Probe() }

    func updateNSView(_ probe: Probe, context: Context) { probe.apply() }

    final class Probe: NSView {
        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            apply()
        }

        override func setFrameSize(_ newSize: NSSize) {
            super.setFrameSize(newSize)
            apply()
        }

        /// On the next turn of the run loop, once the editor is laid out.
        func apply() {
            DispatchQueue.main.async { [weak self] in
                guard let self, let window = self.window, self.bounds.width > 0, self.bounds.height > 0 else { return }
                let frame = self.convert(self.bounds, to: nil)
                guard let scroll = Self.textScrollView(in: window.contentView, at: NSPoint(x: frame.midX, y: frame.midY))
                else { return }
                if !scroll.autohidesScrollers { scroll.autohidesScrollers = true }
                if scroll.scrollerStyle != .overlay { scroll.scrollerStyle = .overlay }
            }
        }

        /// The first scroll view of a text view whose frame holds `point` (in window coordinates).
        private static func textScrollView(in view: NSView?, at point: NSPoint) -> NSScrollView? {
            guard let view else { return nil }
            for subview in view.subviews where !subview.isHidden {
                if let scroll = subview as? NSScrollView, scroll.documentView is NSTextView,
                   scroll.convert(scroll.bounds, to: nil).contains(point) {
                    return scroll
                }
                if let found = textScrollView(in: subview, at: point) { return found }
            }
            return nil
        }
    }
}

/// Words' rows and what's counted of them, worked out again only when the words change (WO-190). Written while the page is
/// drawn, which is why it's an object no view observes.
private final class MadeRows {
    struct Made {
        var rows: [WordList.Row] = []
        var counts: [WordList.Filter: Int] = [:]
        /// How many of the rows are learned words the vocabulary doesn't hold.
        var notInUse = 0
        /// How many of the rows have a star (WO-196).
        var stars = 0
        /// The vocabulary's pairs (`pairKey`), which a learned word's row doesn't offer again.
        var pairs: Set<String> = []
    }

    private var vocabulary: String?
    private var learned: [LearnedTerm] = []
    private var starred: [String] = []
    private var made = Made()

    func current(vocabulary: String, learned: [LearnedTerm], starred: [String], read: () -> [String]) -> Made {
        if self.vocabulary == vocabulary, self.learned == learned, self.starred == starred { return made }
        let entries = read()
        let rows = WordList.rows(vocabulary: entries, learned: learned, starred: starred)
        var counts: [WordList.Filter: Int] = [:]
        for filter in WordList.Filter.allCases { counts[filter] = rows.filter { filter.keeps($0) }.count }
        self.vocabulary = vocabulary
        self.learned = learned
        self.starred = starred
        made = Made(rows: rows, counts: counts, notInUse: WordList.count(rows).notInUse, stars: rows.filter(\.isStarred).count,
                    pairs: Set(VocabularyEntry.pairs(entries).map(MadeRows.pairKey)))
        return made
    }

    static func pairKey(_ pair: Correction) -> String {
        "\(pair.heard.lowercased())\u{0}\(pair.corrected.lowercased())"
    }
}

/// The page's one list of words (WO-179; the vocabulary and "Learned" were two lists of the same words): a field at the
/// top that adds what's typed on Return (a pasted list is split at commas, 、 and line breaks) and meanwhile finds the words
/// like it, beside it the segments All, Learned and Replacements once there are enough, then a line for each word, newest
/// first, in a list that scrolls inside the panel (WO-51). What the rows are is `WordList`'s. The vocabulary's stored value
/// stays the comma-separated string the prompts and `VocabularyHints` read, and the learned words stay apart, as do the
/// ones to always get right (WO-196), which stand first; adding goes through `importVocabulary`, so duplicates and
/// over-long terms are left out as an import leaves them out. Windows: `StylePage.RenderTerms`.
///
/// A keystroke in the field draws this view again and nothing else of the page: the rows are worked out once (`MadeRows`),
/// all as tall as each other (`BoundedList.rowHeight`), and a row that stays isn't drawn again (`WordRow` is `Equatable`).
private struct VocabularyList: View {
    @ObservedObject var settings: AppSettings
    /// The page's Undo foot (WO-68).
    @ObservedObject var undo: UndoFootModel
    let made: MadeRows
    let maxHeight: CGFloat
    @State private var entry = ""
    @State private var filter = WordList.Filter.all
    @State private var message: String?
    @FocusState private var fieldFocused: Bool
    /// The word whose star, or whose ✕ (`WordRow.removeFocus`), has the keyboard's focus, by its row's ID (WO-200).
    @FocusState private var focusedStar: String?

    var body: some View {
        let made = madeNow
        let rows = made.rows
        let shown = inSight(rows)
        VStack(alignment: .leading, spacing: Space.xs) {
            HStack(spacing: Space.m) {
                addField
                if rows.count >= WordList.segmentsFrom {
                    WordSegments(filter: $filter, counts: made.counts).equatable()
                }
            }
            if let message {
                Text(message)
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .padding(.vertical, Space.s)
        BoundedList(items: shown, maxHeight: maxHeight, divided: true, held: rows.count, rowHeight: WordRow.height) { row in
            WordRow(row: row, hasStarRoom: made.stars < WordList.starLimit,
                    focus: WordRow.focus(of: row.id, in: self.focusedStar), focusedStar: self.$focusedStar,
                    proposal: { self.proposal(for: row) }, onStar: { self.star(row, $0) },
                    onRemove: { self.remove(row) }, onAddBack: { self.add([row.term]) },
                    onReplace: { pair in
                        self.undo.edited()
                        self.settings.addReplacement(heard: pair.heard, term: pair.corrected)
                    })
                .equatable()
        }
        if let line = lineUnder(rows, shown: shown, notInUse: made.notInUse) {
            CardDivider()
            Text(line)
                .textStyle(.detail)
                .foregroundStyle(Sheet.secondary)
                .fixedSize(horizontal: false, vertical: true)
                .padding(.vertical, RowMetrics.sheetVerticalPadding)
                .frame(maxWidth: .infinity, minHeight: WordRow.height, alignment: .leading)
        }
        UndoFoot(model: undo, list: UndoLists.vocabulary)
    }

    /// The page's rows as the words are now.
    private var madeNow: MadeRows.Made {
        made.current(vocabulary: settings.vocabulary, learned: settings.learnedTerms, starred: settings.storedStars) {
            settings.vocabularyList
        }
    }

    /// The rows in sight: the segment's that are like what's typed.
    private func inSight(_ rows: [WordList.Row]) -> [WordList.Row] {
        WordList.shown(rows, filter: rows.count >= WordList.segmentsFrom ? filter : .all, query: entry)
    }

    /// Puts a word's star on or takes it off. The word goes to its new place and the list stays scrolled as it is; so does
    /// the keyboard, when it was on the star: on the row that's now at that place (`WordList.starAt`), not away with the word.
    private func star(_ row: WordList.Row, _ on: Bool) {
        let place = focusedStar == row.id ? inSight(madeNow.rows).firstIndex(where: { $0.id == row.id }) : nil
        undo.edited()
        settings.star(row, on)
        guard let place else { return }
        DispatchQueue.main.async {
            let made = self.madeNow
            self.focusedStar = WordList.starAt(place, in: self.inSight(made.rows), hasRoom: made.stars < WordList.starLimit)?.id
        }
    }

    /// What's said under the rows: with no words at all, what will stand here (WO-210); with none in sight, why; else how
    /// many the vocabulary doesn't hold, so nothing uses them.
    private func lineUnder(_ rows: [WordList.Row], shown: [WordList.Row], notInUse: Int) -> String? {
        if rows.isEmpty, WordList.query(entry).isEmpty {
            return L("你添加的词，以及从你的修改里学到的词，都会列在这里。", "The words you add, and those learned from your corrections, are listed here.")
        }
        if shown.isEmpty { return Self.nothing(in: rows, query: entry) }
        return notInUse == 0 ? nil : L("\(notInUse) 个没有在用", "\(notInUse) not in use")
    }

    /// What the list says when it shows no row: what Return does with a word it doesn't have, or that this segment has
    /// none. Nil with no words at all (`lineUnder`).
    private static func nothing(in rows: [WordList.Row], query: String) -> String? {
        let typed = WordList.query(query)
        if typed.isEmpty { return rows.isEmpty ? nil : L("这里还没有词", "No words here yet") }
        guard WordList.shown(rows, filter: .all, query: typed).isEmpty else { return L("这里没有匹配的词", "No match here") }
        return L("没有匹配的词。按回车添加“\(typed)”", "No match. Return adds “\(typed)”")
    }

    /// The field across the row, on the sheet's control fill: a + and the text, an accent ring while it has the focus.
    private var addField: some View {
        let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
        let prompt = L("添加或查找词…", "Add or find a word…")
        return HStack(spacing: Space.s) {
            Image(systemName: "plus")
                .font(.icon(IconSize.small, weight: .semibold))
                .foregroundStyle(Sheet.secondary)
                .accessibilityHidden(true)
            TextField("", text: $entry)
                .fieldPrompt(prompt, isEmpty: entry.isEmpty, isLabel: true)
                .textFieldStyle(.plain)
                .textStyle(.body)
                .multilineTextAlignment(.leading)
                .focused($fieldFocused)
                .onSubmit { addTyped() }
                .onExitCommand { entry = "" }
                .onChange(of: entry) {
                    // A typed separator ends the term, as a chip field does, and a pasted list goes in at once.
                    if entry.contains(where: Self.isSeparator) { addTyped() }
                }
        }
        .padding(.horizontal, Space.m)
        .frame(maxWidth: .infinity, minHeight: Sheet.controlHeight, alignment: .leading)
        .background(shape.fill(Sheet.controlFill))
        .overlay(shape.strokeBorder(Sheet.accent.opacity(fieldFocused ? 0.6 : 0), lineWidth: 1))
        .contentShape(shape)
        .onTapGesture { fieldFocused = true }
        .animation(Motion.reduced ? nil : Motion.quick, value: fieldFocused)
    }

    static func isSeparator(_ character: Character) -> Bool {
        character == "," || character == "，" || character == "、" || character.isNewline
    }

    /// The terms in what was typed or pasted, split the way the vocabulary is plus the ideographic comma.
    static func terms(in text: String) -> [String] {
        text.split(whereSeparator: isSeparator)
            .map { $0.trimmingCharacters(in: .whitespaces) }
            .filter { !$0.isEmpty }
    }

    /// Adds what's in the field, and shows every word again, so the ones just added are in sight.
    private func addTyped() {
        let terms = Self.terms(in: entry)
        if !terms.isEmpty { filter = .all }
        add(terms)
    }

    /// Adds what was typed, or a learned word the vocabulary lost (Add back), and empties the field.
    private func add(_ terms: [String]) {
        entry = ""
        guard !terms.isEmpty else { return }
        undo.edited()
        let plan = settings.importVocabulary(terms)
        // What couldn't go in is said under the field; the field keeps nothing either way.
        var leftOut = plan
        leftOut.added = []
        leftOut.known = 0
        message = plan.tooLong + plan.overLimit + plan.sameHeard > 0 ? StylePage.importSummary(leftOut) : nil
    }

    /// Removes the word from wherever it's kept, with Undo in the list's foot (WO-68), which puts all of it back.
    private func remove(_ row: WordList.Row) {
        let settings = self.settings
        guard let removal = settings.removeWord(row) else { return }
        message = nil
        undo.offer(UndoNotes.removed(removal.term), in: UndoLists.vocabulary) { _ = settings.restoreWord(removal) }
    }

    /// WO-60: the newest of a learned word's misheard forms that could always be replaced by it, unless the vocabulary
    /// already has that pair. Asked for as the pointer comes over the row: it asks the system's spelling checker about each
    /// form, which was much of what the page took to open and of every keystroke.
    private func proposal(for row: WordList.Row) -> Correction? {
        guard let learned = row.learned, !row.isMissing else { return nil }
        let pairs = madeNow.pairs
        return learned.heardAs.reversed().lazy
            .compactMap { CorrectionLearner.proposedPair(heard: $0, term: learned.term, isCommonWord: EditWatcher.isCommonWord) }
            .first { !pairs.contains(MadeRows.pairKey($0)) }
    }
}

/// The segments beside the field: "All 61", "Learned 15", "Replacements 2". Drawn again only when what they say changes.
private struct WordSegments: View, Equatable {
    @Binding var filter: WordList.Filter
    let counts: [WordList.Filter: Int]

    static func == (a: WordSegments, b: WordSegments) -> Bool {
        a.filter == b.filter && a.counts == b.counts
    }

    var body: some View {
        SheetSegmented(L("显示哪些词", "Words shown"), selection: $filter, options: WordList.Filter.allCases) { option in
            Self.name(option) + " " + UsageFormat.count(self.counts[option] ?? 0)
        }
    }

    private static func name(_ filter: WordList.Filter) -> String {
        switch filter {
        case .all: return L("全部", "All")
        case .learned: return L("学到的", "Learned")
        case .replacements: return L("替换", "Replacements")
        }
    }
}

/// The one delete glyph of the page (WO-63: the snippets had a filled ⊗ beside the vocabulary's ✕): a
/// small semibold ✕ in a 16 pt square, hit anywhere in it.
struct RemoveGlyph: View {
    var body: some View {
        Image(systemName: "xmark")
            .font(.icon(IconSize.small, weight: .semibold))
            .frame(width: IconSize.medium, height: IconSize.medium)
            .contentShape(Rectangle())
    }
}

/// The page's one ✕ button (WO-68): the same on every list, in the secondary glyph colour at rest (4.5:1 on the sheet)
/// and the primary one while the pointer is over it. As Windows' RemoveButton.
struct RemoveButton: View {
    let label: String
    /// The tooltip, where it says more than the button's name.
    var help: String? = nil
    let action: () -> Void
    @State private var hovering = false

    var body: some View {
        Button(action: action) { RemoveGlyph() }
            .buttonStyle(.plain)
            .foregroundStyle(hovering ? Sheet.primary : Sheet.secondary)
            .onHover { hovering = $0 }
            .animation(Motion.reduced ? nil : Motion.quick, value: hovering)
            .help(help ?? label)
            .accessibilityLabel(label)
    }
}

/// The lists of the page that offer Undo, by the name their foot is given (WO-68).
private enum UndoLists {
    static let vocabulary = "vocabulary"
    static let snippets = "snippets"
}

/// The words of WO-196: a word to always get right, on its row, in its menu and in the list of kept versions.
enum StarredWordsText {
    /// The row menu's item.
    static var title: String { L("总要写对这个词", "Always get this right") }

    /// The star's name: "Always get “Mira” right".
    static func name(_ word: String) -> String { L("总要写对“\(word)”", "Always get “\(word)” right") }

    /// The star's tooltip.
    static var starred: String { L("总要写对这个词：已开启。点一下关闭", "Always get this right: on. Click to turn it off") }

    /// Under the menu's item, when every star is taken.
    static var full: String {
        let limit = WordList.starLimit
        return L("最多 \(limit) 个词，先去掉一个的星标", "\(limit) words at most: take a star off one first")
    }

    /// After the vocabulary's own help.
    static var help: String {
        let limit = WordList.starLimit
        return L("语音模型大约只收 100 个提示。给最重要的词点上星标（「总要写对这个词」），它们就排在最前面，最多 \(limit) 个。",
                 "Speech models take about a hundred hints. Star the words that matter most (“Always get this right”) to put them first, up to \(limit).")
    }
}

/// A word on a line of its own (4.0; it was a row of two lines): its star, the word, and at the end what's known of it, what it
/// replaces (WO-60) and when and from what it was learned. While the pointer is over the row, or the keyboard on it, the
/// end has what can be done instead: always replace a misheard form, Add back for a learned word the vocabulary lost, and
/// ✕; the row's menu and VoiceOver's actions have them too. The star of a word to always get right (WO-196, WO-200) is
/// filled, and an outline otherwise. As Windows' `StylePage.TermRow`.
private struct WordRow: View, Equatable {
    /// What of a row has the keyboard.
    enum Focus { case star, remove }

    let row: WordList.Row
    /// Whether one more word can have a star.
    let hasStarRoom: Bool
    let focus: Focus?
    let focusedStar: FocusState<String?>.Binding
    /// A misheard form that could always be replaced by the word (WO-60), offered as a button.
    let proposal: () -> Correction?
    let onStar: (Bool) -> Void
    let onRemove: () -> Void
    let onAddBack: () -> Void
    let onReplace: (Correction) -> Void
    @State private var hovering = false
    /// `proposal`'s answer, asked for once the pointer comes.
    @State private var offered: Correction?

    /// Every row's height, the hairline over it included.
    static let height: CGFloat = 37

    /// What the focus's ID is while the row's ✕ has it.
    static func removeFocus(_ id: String) -> String { id + "\u{0}remove" }

    static func focus(of id: String, in focused: String?) -> Focus? {
        guard let focused else { return nil }
        return focused == id ? .star : focused == removeFocus(id) ? .remove : nil
    }

    init(row: WordList.Row, hasStarRoom: Bool, focus: Focus?, focusedStar: FocusState<String?>.Binding,
         proposal: @escaping () -> Correction?, onStar: @escaping (Bool) -> Void, onRemove: @escaping () -> Void,
         onAddBack: @escaping () -> Void, onReplace: @escaping (Correction) -> Void) {
        self.row = row
        self.hasStarRoom = hasStarRoom
        self.focus = focus
        self.focusedStar = focusedStar
        self.proposal = proposal
        self.onStar = onStar
        self.onRemove = onRemove
        self.onAddBack = onAddBack
        self.onReplace = onReplace
    }

    /// The closures do the same for the same word, so a row is drawn again only when the word or its star's state changes.
    static func == (a: WordRow, b: WordRow) -> Bool {
        a.row == b.row && a.hasStarRoom == b.hasStarRoom && a.focus == b.focus
    }

    /// The pointer is over the row, or the keyboard on it (or a snapshot shows it so).
    private var isPointedAt: Bool { hovering || focus != nil || UISnapshots.focusedStar == row.id }

    var body: some View {
        HStack(spacing: Space.m) {
            if row.isMissing {
                // No star: the models aren't told the word. Its column stays.
                Color.clear.frame(width: IconSize.medium, height: IconSize.medium).accessibilityHidden(true)
            } else {
                star
            }
            word
            Spacer(minLength: 0)
            if isPointedAt { actions } else if let line { note(line) }
        }
        .contentShape(Rectangle())
        .onHover { inside in
            if inside { self.offer() }
            self.hovering = inside
        }
        .onChange(of: focus) { _, now in if now != nil { self.offer() } }
        .contextMenu { menu }
    }

    private var word: some View {
        Text(row.term)
            .textStyle(.rowTitle)
            .foregroundStyle(row.isMissing ? Sheet.secondary : Sheet.primary)
            .lineLimit(1)
            .truncationMode(.middle)
            // At most 60 characters; one the row has no room for is whole in the tooltip.
            .fitProbe(row.term, .rowTitle, expected: true)
            .help(row.term)
            .layoutPriority(1)
            .accessibilityHint(line ?? "")
            .accessibilityAction(named: Text(row.isMissing ? L("加回", "Add back") : L("移除 \(name)", "Remove \(name)"))) {
                if self.row.isMissing { self.onAddBack() } else { self.onRemove() }
            }
    }

    private func note(_ line: String) -> some View {
        Text(line)
            .textStyle(.detail)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(1)
            .truncationMode(.tail)
            // The word goes first; the note is whole in the tooltip.
            .fitProbe(line, .detail, expected: true)
            .help(line)
            .accessibilityHidden(true)
    }

    /// The star, a toggle: a click or Space puts it on or takes it off.
    private var star: some View {
        Button { onStar(!row.isStarred) } label: {
            Image(systemName: row.isStarred ? "star.fill" : "star")
                .font(.icon(IconSize.regular))
                .foregroundStyle(row.isStarred ? Sheet.primary : Sheet.secondary.opacity(isPointedAt ? 1 : 0.55))
                .frame(width: IconSize.medium, height: IconSize.medium)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .disabled(!canToggleStar)
        .focused(focusedStar, equals: row.id)
        .help(row.isStarred ? StarredWordsText.starred : canToggleStar ? StarredWordsText.title : StarredWordsText.full)
        .accessibilityRepresentation {
            Toggle(StarredWordsText.name(name), isOn: isStarred)
                .disabled(!canToggleStar)
                .accessibilityHint(canToggleStar ? "" : StarredWordsText.full)
        }
    }

    private var isStarred: Binding<Bool> { Binding(get: { self.row.isStarred }, set: { self.onStar($0) }) }

    private var actions: some View {
        HStack(spacing: Space.m) {
            if let offered {
                let label = Self.replaceLabel(offered)
                Button { self.replace(offered) } label: { Image(systemName: "arrow.right.circle") }
                    .buttonStyle(.plain)
                    .foregroundStyle(Sheet.secondary)
                    .help(label)
                    .accessibilityLabel(label)
            }
            if row.isMissing {
                Button(L("加回", "Add back"), action: onAddBack).buttonStyle(SheetLinkButtonStyle())
            }
            RemoveButton(label: L("移除 \(name)", "Remove \(name)"),
                         help: row.learned == nil ? nil : L("从词汇表删除，以后不再自动学习", "Remove from the vocabulary and never learn it again"),
                         action: onRemove)
                .focused(focusedStar, equals: Self.removeFocus(row.id))
        }
        .fixedSize()
    }

    /// The row's menu: Always get this right, with its check mark while the word has its star (nothing for a word the
    /// vocabulary doesn't hold, which the models aren't told), and what the row's end does.
    @ViewBuilder private var menu: some View {
        if row.isMissing {
            Button(L("加回", "Add back"), action: onAddBack)
        } else {
            Toggle(StarredWordsText.title, isOn: isStarred)
                .disabled(!canToggleStar)
            if !canToggleStar { Text(StarredWordsText.full) }
        }
        if let offered { Button(Self.replaceLabel(offered)) { self.replace(offered) } }
        Divider()
        Button(L("移除 \(name)", "Remove \(name)"), action: onRemove)
    }

    private func offer() {
        if offered == nil { offered = proposal() }
    }

    private func replace(_ pair: Correction) {
        onReplace(pair)
        offered = nil
    }

    private static func replaceLabel(_ pair: Correction) -> String {
        L("以后总把“\(pair.heard)”换成 \(pair.corrected)", "Always replace “\(pair.heard)” with \(pair.corrected)")
    }

    /// A star can always be taken off, and put on while there's room.
    private var canToggleStar: Bool { WordList.canStar(row, hasRoom: hasStarRoom) }

    /// The word as the vocabulary writes it, a pair with what it replaces.
    private var name: String { VocabularyEntry(heard: row.replaces, term: row.term).text }

    /// "replaces “TypeList”", "learned Dec 10 · heard as “storybook one”", "always right" for a word with a star and nothing
    /// else to say; nil for any other the user added.
    private var line: String? {
        var parts: [String] = []
        if let replaces = row.replaces { parts.append(L("替换“\(replaces)”", "replaces “\(replaces)”")) }
        if let learned = row.learned {
            let day = Self.day(learned.date)
            parts.append(row.isMissing ? L("不在词汇表里", "not in the vocabulary") : L("\(day)学到", "learned \(day)"))
            if !learned.heardAs.isEmpty {
                parts.append(L("听成了 ", "heard as ") + learned.heardAs.map { "“\($0)”" }.joined(separator: L("、", ", ")))
            }
        }
        if parts.isEmpty { return row.isStarred ? L("总要写对", "always right") : nil }
        return parts.joined(separator: " · ")
    }

    /// "Dec 10", with the year when it isn't this one's.
    private static func day(_ date: Date) -> String {
        let calendar = Calendar.current
        guard calendar.component(.year, from: date) == calendar.component(.year, from: Date()) else {
            return date.formatted(.dateTime.year().month(.abbreviated).day().locale(.app))
        }
        return date.formatted(.dateTime.month(.abbreviated).day().locale(.app))
    }
}

/// The snippets (WO-34): a row for each, opening into an editor in place, and a new one's editor at the end; Add snippet
/// stands at the title's end. The rows are a bounded list (WO-51).
private struct SnippetSection: View {
    @ObservedObject var settings: AppSettings
    /// The page's Undo foot (WO-68).
    @ObservedObject var undo: UndoFootModel
    /// The snippet open in the editor; a new one isn't in the list until it's saved. `style-snippets-<lang>.png` (WO-94)
    /// opens its sample.
    @State private var editing: Snippet? = UISnapshots.snippetEditing

    /// A new snippet is being written (it isn't in the list yet).
    private var addingNew: Bool {
        guard let editing else { return false }
        return !settings.snippets.contains { $0.id == editing.id }
    }

    var body: some View {
        CardSection(title: L("快捷短语", "Snippets"),
                    help: L("说出触发词，插入时会换成你写好的内容，一字不改，句子中间说也行。触发词会作为词汇提示交给语音识别和整理，让它原样保留。最好选一个平时不会说的说法，免得误替换。",
                            "Say a trigger and the text you wrote goes in instead, word for word, even mid-sentence. Triggers go to speech-to-text and clean-up as vocabulary, so they come through intact. Pick a phrase you wouldn't otherwise say, so it isn't replaced by accident."),
                    accessory: AnyView(addLink), fills: true) {
            rows
        }
    }

    private var addLink: some View {
        Button(L("添加快捷短语", "Add snippet")) {
            undo.edited()
            editing = Snippet(trigger: "", expansion: "")
        }
        .buttonStyle(SheetLinkButtonStyle(leading: "plus"))
        .disabled(addingNew)
    }

    @ViewBuilder private var rows: some View {
        if settings.snippets.isEmpty, !addingNew {
            CardRow(title: L("还没有快捷短语", "No snippets yet"),
                    subtitle: L("例如：说「我的邮箱」，插入 name@example.com", "For example, say “my email” to insert name@example.com")) {
                EmptyView()
            }
        }
        // WO-51: the snippets in a list that scrolls inside the panel past a few rows, with room for one open editor and
        // a search field over it once there are enough.
        BoundedList(items: settings.snippets, searchPrompt: L("搜索快捷短语", "Search snippets"),
                    searchKey: { "\($0.trigger) \($0.expansion)" }, maxHeight: BoundedListMetrics.tallMaxHeight,
                    reveal: editing?.id) { snippet in
            if editing?.id == snippet.id {
                // An editor is a panel of its own, not a row, under the same hairline.
                SnippetEditor(settings: settings, snippet: snippet, undo: undo) { editing = nil }
            } else {
                // A snippet's row leads with its trigger as a chip.
                SnippetRow(snippet: snippet, onEdit: { editing = snippet }, onDelete: {
                    if editing?.id == snippet.id { editing = nil }
                    // WO-68: back with Undo, at its place.
                    guard let removal = settings.deleteSnippet(snippet) else { return }
                    let store = self.settings
                    self.undo.offer(UndoNotes.removed(snippet.trigger), in: UndoLists.snippets) { _ = store.restoreSnippet(removal) }
                })
            }
        }
        UndoFoot(model: undo, list: UndoLists.snippets)
        if let editing, addingNew {
            if !settings.snippets.isEmpty { CardDivider() }
            SnippetEditor(settings: settings, snippet: editing, undo: undo) { self.editing = nil }
        }
    }
}

/// A snippet as a row (round 9 §4.6): its trigger as a chip, then what it inserts on one line, cut at the end, and Edit and
/// Delete while the pointer is over it. Clicking the row edits it too. The same as Windows' `SnippetRow`.
private struct SnippetRow: View {
    let snippet: Snippet
    let onEdit: () -> Void
    let onDelete: () -> Void
    @State private var hovering = false

    private static let height: CGFloat = 40

    var body: some View {
        HStack(spacing: Space.m) {
            Text(snippet.trigger)
                .textStyle(.detail)
                .foregroundStyle(Sheet.primary)
                .lineLimit(1)
                .truncationMode(.middle)
                .padding(.horizontal, Space.m)
                .frame(height: Space.xl)
                .background(Capsule().fill(Sheet.controlFill))
                .layoutPriority(1)
            Text(Self.previewText(snippet.expansion))
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .truncationMode(.tail)
            Spacer(minLength: 0)
            HStack(spacing: Space.m) {
                Button(action: onEdit) { Image(systemName: "pencil") }
                    .buttonStyle(.plain).foregroundStyle(Sheet.secondary)
                    .help(L("编辑快捷短语", "Edit snippet"))
                    .accessibilityLabel(L("编辑快捷短语", "Edit snippet"))
                RemoveButton(label: L("删除", "Delete"), action: onDelete)
            }
            .opacity(hovering ? 1 : 0)
        }
        .frame(minHeight: Self.height)
        .contentShape(Rectangle())
        .onTapGesture(perform: onEdit)
        .onHover { self.hovering = $0 }
        .contextMenu {
            Button(L("编辑快捷短语", "Edit snippet"), action: onEdit)
            Button(L("删除", "Delete"), action: onDelete)
        }
        .accessibilityElement(children: .contain)
        .accessibilityLabel(snippet.trigger)
    }

    /// The expansion on one line, its line breaks as ↵. Its preview is cut after 60 characters, so a long one doesn't
    /// fill the row, and the cut falls before a variable, never inside it (WO-97, `SnippetVariables.previewSegments`).
    private static func line(_ expansion: String) -> String {
        expansion.split(whereSeparator: \.isNewline).joined(separator: " ↵ ")
    }

    /// The preview with its variables (WO-94) as small tokens, as typed and not put in: monospaced, in ink, on the sheet's
    /// control fill (Windows' runs have no fill). As Windows' `PreviewInlines`.
    static func previewText(_ expansion: String) -> AttributedString {
        var styled = AttributedString()
        for segment in SnippetVariables.previewSegments(line(expansion)) {
            var run = AttributedString(segment.text)
            if segment.isVariable {
                run[AttributeScopes.SwiftUIAttributes.FontAttribute.self] = TextStyle.body.font().monospaced()
                run[AttributeScopes.SwiftUIAttributes.ForegroundColorAttribute.self] = Brand.ink
                run[AttributeScopes.SwiftUIAttributes.BackgroundColorAttribute.self] = Sheet.controlFill
            }
            styled.append(run)
        }
        return styled
    }
}

/// A snippet being written: its trigger, its expansion (several lines if need be), and why it can't be saved yet.
private struct SnippetEditor: View {
    @ObservedObject var settings: AppSettings
    let original: Snippet
    /// The page's Undo foot (WO-68): a save is an edit, after which a removal can't be undone.
    let undo: UndoFootModel
    let onDone: () -> Void
    @State private var trigger: String
    @State private var expansion: String
    /// The variables an expansion can hold (WO-94), listed under it while open.
    @State private var showsVariables = UISnapshots.snippetEditing != nil
    /// The expansion's caret and selection: a variable clicked in the list goes there (WO-97).
    @State private var caret: TextSelection?

    init(settings: AppSettings, snippet: Snippet, undo: UndoFootModel, onDone: @escaping () -> Void) {
        self.settings = settings
        original = snippet
        self.undo = undo
        self.onDone = onDone
        _trigger = State(initialValue: snippet.trigger)
        _expansion = State(initialValue: snippet.expansion)
    }

    /// Another snippet already has this trigger (compared the way dictations are searched for it).
    private var isTaken: Bool {
        let key = SnippetExpander.key(trigger)
        return !key.isEmpty && settings.snippets.contains { $0.id != original.id && SnippetExpander.key($0.trigger) == key }
    }

    private var canSave: Bool {
        !SnippetExpander.key(trigger).isEmpty && !expansion.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && !isTaken
    }

    /// A variable clicked in the list (WO-97): it goes in at the caret, over the selection if there is one (at the end
    /// when the text was never clicked into), and the caret goes after it.
    private func insert(_ token: String) {
        let text = expansion
        var start = text.utf16.count
        var end = start
        if let caret, case let .selection(range) = caret.indices {
            start = min(max(0, range.lowerBound.utf16Offset(in: text)), text.utf16.count)
            end = min(max(start, range.upperBound.utf16Offset(in: text)), text.utf16.count)
        }
        let lower = String.Index(utf16Offset: start, in: text)
        let upper = String.Index(utf16Offset: end, in: text)
        let updated = String(text[..<lower]) + token + String(text[upper...])
        expansion = updated
        caret = TextSelection(insertionPoint: String.Index(utf16Offset: start + token.utf16.count, in: updated))
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            fieldLabel(Self.triggerTitle)
            TextField("", text: $trigger)
                .accessibilityLabel(Self.triggerTitle)
                .fieldPrompt(L("比如：我的邮箱", "e.g. my email"), isEmpty: trigger.isEmpty)
                .multilineTextAlignment(.leading)
                .sheetField()
                .onChange(of: trigger) {
                    if trigger.count > SnippetExpander.maxTriggerLength { trigger = String(trigger.prefix(SnippetExpander.maxTriggerLength)) }
                }
            fieldLabel(L("插入", "Insert")).padding(.top, Space.xs)
            // The page's one field look for text of several lines (the clean-up preferences' and the style note's).
            NoteEditor(text: $expansion, placeholder: L("替换成的内容，可以多行", "What goes in instead (can be several lines)"), height: 100,
                       selection: $caret)
                .onChange(of: expansion) {
                    if expansion.count > SnippetExpander.maxExpansionLength {
                        expansion = String(expansion.prefix(SnippetExpander.maxExpansionLength))
                    }
                }
            ChipFlow {
                ForEach(SnippetVariablesList.common) { entry in
                    SnippetVariableChip(entry: entry) { insert(entry.token) }
                }
            }
            preview
            if showsVariables { SnippetVariablesList(insert: insert) }
            HStack(spacing: Space.s) {
                // Every variable, with the custom formats and "{{" (WO-94), as Windows' All variables.
                Button { showsVariables.toggle() } label: {
                    HStack(spacing: Space.xs) {
                        Text(L("全部变量", "All variables")).textStyle(.detail)
                        Image(systemName: "chevron.right")
                            .font(.icon(IconSize.small))
                            .rotationEffect(.degrees(showsVariables ? 90 : 0))
                            .accessibilityHidden(true)
                    }
                }
                .buttonStyle(.borderless)
                .foregroundStyle(Sheet.secondary)
                .help(L("可以写在内容里的变量", "Variables you can use in the text"))
                .accessibilityValue(showsVariables ? L("已展开", "Expanded") : L("已收起", "Collapsed"))
                if isTaken {
                    Text(L("已经有这个触发词了", "That trigger is already in use"))
                        .textStyle(.caption).foregroundStyle(Brand.voice)
                }
                Spacer()
                Button(L("取消", "Cancel"), action: onDone)
                Button(L("保存", "Save")) {
                    undo.edited()
                    // The expansion exactly as written, indentation and final line break included.
                    settings.saveSnippet(Snippet(id: original.id, trigger: trigger.trimmingCharacters(in: .whitespacesAndNewlines),
                                                 expansion: expansion))
                    onDone()
                }
                // The sheet's prominent button, as Windows' Save.
                .buttonStyle(SheetButtonStyle(prominent: true))
                .disabled(!canSave)
            }
            .rowButton()
        }
        // On the column's edges, as the rows (round 11).
        .rowPadding(.vertical, Space.m) // as Windows (WO-27)
    }

    private static var triggerTitle: String { L("当我说", "When I say") }

    /// A field's name over it (WO-180).
    private func fieldLabel(_ title: String) -> some View {
        Text(title).textStyle(.detail).foregroundStyle(Sheet.secondary)
    }

    /// What the text would put in now (WO-180), on one line, as the saved snippet's row points at it: the dates as they'd
    /// be written, the clipboard as a word. It isn't read for this (`SnippetVariables.preview`).
    private var preview: some View {
        let line = SnippetVariables.preview(expansion, now: .now, language: AppLanguage.resolved.rawValue,
                                            clipboardWord: L("剪贴板内容", "clipboard"))
        return HStack(alignment: .firstTextBaseline, spacing: Space.s) {
            Image(systemName: "arrow.right")
                .font(.icon(IconSize.small, weight: .semibold))
                .foregroundStyle(.tertiary)
                .accessibilityHidden(true)
            // The line keeps its height while the text is empty.
            Text(line.isEmpty ? " " : line)
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .truncationMode(.tail)
        }
        .opacity(line.isEmpty ? 0 : 1)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(L("现在会插入：\(line)", "Goes in now: \(line)"))
        .accessibilityHidden(line.isEmpty)
    }
}

/// One variable under a snippet's text (WO-180): a click puts it in at the caret, the tooltip says what it writes. As
/// Windows' chips.
private struct SnippetVariableChip: View {
    let entry: SnippetVariablesList.Entry
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Text(entry.token).font(TextStyle.caption.font().monospaced()).fixedSize()
        }
        .buttonStyle(SheetButtonStyle())
        .help(entry.meaning)
        .accessibilityLabel(L("插入 \(entry.token)", "Insert \(entry.token)"))
        .accessibilityHint(entry.meaning)
    }
}

/// The variables a snippet's text can hold (WO-94, `SnippetVariables`): each as typed, and what it puts in. Under the
/// editor's text while its All variables is open. As Windows' `SnippetVariablesList`.
private struct SnippetVariablesList: View {
    /// Puts a token in at the editor's caret (WO-97).
    let insert: (String) -> Void

    struct Entry: Identifiable {
        let token: String
        let meaning: String
        var id: String { token }
    }

    /// The ones shown as chips under the text (WO-180): all but the custom format and the escaped brace.
    static var common: [Entry] {
        entries.filter { !$0.token.contains(":") && $0.token != "{{" }
    }

    static var entries: [Entry] {
        [Entry(token: "{date}", meaning: L("今天的日期", "today's date")),
         Entry(token: "{time}", meaning: L("现在的时间", "the time")),
         Entry(token: "{weekday}", meaning: L("星期几", "the day of the week")),
         Entry(token: "{date:yyyy-MM-dd}", meaning: L("按格式写的日期，可用 yyyy MM dd HH mm", "the date your way, with yyyy MM dd HH mm")),
         Entry(token: "{clipboard}", meaning: L("剪贴板里的文字", "the text on your clipboard")),
         Entry(token: "{cursor}", meaning: L("插入后光标停在这里", "where the cursor is left")),
         Entry(token: "{{", meaning: L("写出一个 {", "a { as it is"))]
    }

    var body: some View {
        Grid(alignment: .leadingFirstTextBaseline, horizontalSpacing: Space.m, verticalSpacing: Space.xs) {
            ForEach(Self.entries) { entry in
                GridRow {
                    // A click puts it in at the caret (WO-97).
                    Button { insert(entry.token) } label: {
                        Text(entry.token)
                            .font(TextStyle.caption.font().monospaced())
                            .foregroundStyle(Brand.ink)
                            .fixedSize()
                    }
                    .buttonStyle(.plain)
                    .pointerStyle(.link)
                    .help(L("插入 \(entry.token)", "Insert \(entry.token)"))
                    .accessibilityLabel(L("插入 \(entry.token)", "Insert \(entry.token)"))
                    .accessibilityHint(entry.meaning)
                    Text(entry.meaning)
                        .textStyle(.caption)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                        .frame(maxWidth: .infinity, alignment: .leading)
                }
            }
        }
        .padding(Space.m)
        .background(RoundedRectangle(cornerRadius: Sheet.controlRadius).fill(Sheet.controlFill))
        .accessibilityElement(children: .contain)
        .accessibilityLabel(L("可以写在内容里的变量", "Variables you can use in the text"))
    }
}

// MARK: - The page's own parts (4.0)

/// Words' stage: how words of the list are heard, and what's written for them, each underlined (`WordSample`).
private struct WordStage: View {
    let sample: WordSample

    var body: some View {
        Stage(saidLabel: L("听到", "Heard"), gotLabel: L("写成", "Written")) {
            StageSaid(sample.said)
        } got: {
            Text(written)
                .textStyle(.stage)
                .foregroundStyle(Sheet.primary)
                .textSelection(.enabled)
                .fixedSize(horizontal: false, vertical: true)
        }
    }

    private var written: AttributedString {
        var styled = AttributedString()
        for run in sample.got {
            var piece = AttributedString(run.text)
            if run.isWord {
                piece[AttributeScopes.SwiftUIAttributes.UnderlineStyleAttribute.self] =
                    Text.LineStyle(pattern: .solid, color: Brand.caret.opacity(0.55))
            }
            styled.append(piece)
        }
        return styled
    }
}

/// Words on the left and You on the right, both as tall as the taller: each half's last panel takes what's left
/// (`CardSection.fills`), so the two end on one line. Always two views.
private struct WordsHalves: Layout {
    /// You's width, whatever the page's.
    private static let you: CGFloat = 332

    private func widths(_ width: CGFloat) -> (words: CGFloat, you: CGFloat) {
        (max(0, width - Self.you - Sheet.gutter), Self.you)
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width.flatMap { $0.isFinite ? $0 : nil } ?? Sheet.columnMax
        guard subviews.count == 2 else { return CGSize(width: width, height: 0) }
        let split = widths(width)
        let left = subviews[0].sizeThatFits(ProposedViewSize(width: split.words, height: nil)).height
        let right = subviews[1].sizeThatFits(ProposedViewSize(width: split.you, height: nil)).height
        return CGSize(width: width, height: max(left, right))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == 2 else { return }
        let split = widths(bounds.width)
        subviews[0].place(at: CGPoint(x: bounds.minX, y: bounds.minY), anchor: .topLeading,
                          proposal: ProposedViewSize(width: split.words, height: bounds.height))
        subviews[1].place(at: CGPoint(x: bounds.maxX - split.you, y: bounds.minY), anchor: .topLeading,
                          proposal: ProposedViewSize(width: split.you, height: bounds.height))
    }
}

/// A panel with no label over it: a section's look (`CardSection`), for a page whose tab says what it is.
struct SheetPanel<Content: View>: View {
    @ViewBuilder var content: Content

    var body: some View {
        VStack(alignment: .leading, spacing: 0) { content }
            .padding(.horizontal, Sheet.panelInset)
            .padding(.vertical, Space.xs)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background { CardSurface() }
    }
}

/// A switch right after its words, two of them on a line under the vocabulary. `title` is what search and VoiceOver call it,
/// `shown` a shorter name for the line.
private struct SpellingSwitch: View {
    let title: String
    var shown: String? = nil
    let help: String
    @Binding var isOn: Bool
    @Environment(\.settingsLanding) private var landing
    @Environment(\.landingSection) private var section
    @State private var hovering = false

    private var landsHere: Bool { landing?.anchor.row == title && landing?.anchor.section == section }

    var body: some View {
        let words = shown ?? title
        HStack(spacing: Space.s) {
            Text(words)
                .textStyle(.rowTitle)
                .foregroundStyle(Sheet.primary)
                .lineLimit(1)
                .fixedSize()
                .fitProbe(words, .rowTitle)
            HelpTip(text: help, topic: title, revealed: hovering)
            RowSwitch(title: title, isOn: $isOn)
        }
        .frame(minHeight: RowMetrics.sheetMinHeight)
        .contentShape(Rectangle())
        .onHover { self.hovering = $0 }
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))
    }
}
