// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import Combine
import SwiftUI
import TypelessCore
import UniformTypeIdentifiers

// MARK: - Style

/// Two pages (WO-100; one Vocabulary & Style page before): Words, the names to spell right, what it learned and the
/// snippets; and Style, how clean-up writes. One column each (WO-101). As Windows' `StylePage`.
struct StylePage: View {
    enum Part { case words, style }

    @ObservedObject var settings: AppSettings
    let part: Part
    /// An imported file's terms (and, from another app, snippets), waiting for the user to confirm what it adds.
    @State private var pendingImport: VocabularyImport?
    @State private var notice: Notice?
    @State private var exported = false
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

    var body: some View {
        // WO-100/101: one column each. Words: Vocabulary (an add field at the top, the terms as rows, import and export),
        // Spelling and what it learned, Snippets. Style: the clean-up strength with what it does to one sentence, Writing
        // style, Clean-up preferences. Translation is a mode on Keys & modes.
        Group {
            switch part {
            case .words:
                PageScaffold(page: .words) {
                CardSection(title: L("专有名词 / 词汇表", "Vocabulary"),
                            help: L("用逗号或换行分隔，比如人名、产品名、项目名。支持的语音模型会把它们当作拼写提示，整理时也会按这里的写法纠正识别错误。写成「TypeList → Typeless」，以后识别出左边的词就一律换成右边的写法。",
                                    "Comma- or line-separated: names, products, projects. Speech-to-text models that take them get these as spelling hints, and clean-up uses these spellings to fix recognition errors. Write “TypeList → Typeless” to always replace what was heard with your spelling.")) {
                    VocabularyList(settings: settings, undo: undo, transfer: transferButtons)
                }
                spellingSection
                CardSection(title: L("快捷短语", "Snippets"),
                            help: L("说出触发词，插入时会换成你写好的内容，一字不改，句子中间说也行。触发词会作为词汇提示交给语音识别和整理，让它原样保留。最好选一个平时不会说的说法，免得误替换。",
                                    "Say a trigger and the text you wrote goes in instead, word for word, even mid-sentence. Triggers go to speech-to-text and clean-up as vocabulary, so they come through intact. Pick a phrase you wouldn't otherwise say, so it isn't replaced by accident.")) {
                    SnippetList(settings: settings, undo: undo)
                }
                }
            case .style:
                PageScaffold(page: .style) {
                StrengthSection(settings: settings)
                StyleSection(settings: settings)
                CardSection(title: L("整理偏好（可选）", "Clean-up preferences (optional)")) {
                    // The field on the sheet's control fill, short while it's empty and not being typed in, with examples
                    // under it as chips that add their line.
                    VStack(alignment: .leading, spacing: Space.m) {
                        NoteEditor(text: $settings.extraInstructions,
                                   placeholder: L("你自己的整理规则，每行一条", "Your own rules for clean-up, one per line"),
                                   height: 120, paper: true, collapsedHeight: 40)
                        InstructionExamples(text: $settings.extraInstructions)
                    }
                    .padding(.vertical, Space.m)
                }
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

    /// The two ways spelling is picked up, and the terms learned so far, newest first.
    private var spellingSection: some View {
        CardSection(title: L("拼写", "Spelling")) {
            CardRow(icon: "text.viewfinder", title: L("参考光标附近的文字拼写名字", "Use text around the cursor to spell names"),
                    help: L("开始录音时，读取你正在输入的文本框里光标前后最多 1500 个字符，连同转写一起发给文字整理模型，只用来把你说到的名字和术语拼成那里的写法，不会把其中的内容抄进你的文字。密码框永远不会读取，这些文字也不会保存在历史记录里。",
                            "When recording starts, up to 1,500 characters around your cursor in the field you're dictating into are read and sent with the transcript to your clean-up models, only so that the names and terms you say are spelled the way they appear there. Nothing from it is copied into your text. Password fields are never read, and the text isn't kept in History."),
                    isOn: $settings.useCursorContext)
            CardDivider()
            CardRow(icon: "lightbulb", title: L("从我的修改中学习", "Learn from my corrections"),
                    help: L("粘贴后如果你改了某个识别错的词（比如把 TypeList 改成 Typeless），离开输入框或发送后会自动把它加进词汇表。能读取的输入框直接比较前后内容；读不到的（微信、Firefox、Electron 应用等）会跟随你粘贴后的按键，但用中文、日文、韩文输入法打的字跟随不了。只学发音相近的改动，不学改写、改数字和普通词替换。一切都在本机完成。",
                            "If you fix a misrecognised word after pasting (say TypeList → Typeless), it's added to the vocabulary once you leave the field or send. Where the field can be read, its text is compared; where it can't (WeChat, Firefox, Electron apps…), the keys you press after the paste are followed, though not text typed with a Chinese, Japanese or Korean input method. Only sound-alike fixes are learned, never rewrites, changed numbers or ordinary word swaps. All of it stays on this Mac."),
                    isOn: $settings.learnFromEdits)
            // WO-51: every learned term, newest first, in a list that scrolls inside the panel past about seven rows,
            // with a search field over it once there are enough.
            BoundedList(items: Array(settings.learnedTerms.reversed()), searchPrompt: L("搜索学到的词", "Search learned terms"),
                        searchKey: { "\($0.term) \($0.heardAs.joined(separator: " "))" }, divided: true) { term in
                LearnedTermRow(learned: term, proposal: proposal(for: term)) {
                    // WO-68: back with Undo, at its place in the learned terms and in the vocabulary, learnable again.
                    let store = self.settings
                    let forgotten = store.forget(term)
                    self.undo.offer(UndoNotes.removed(term.term), in: UndoLists.learned) { _ = store.restoreForgotten(forgotten) }
                } onReplace: { pair in
                    undo.edited()
                    settings.addReplacement(heard: pair.heard, term: pair.corrected)
                }
            }
            UndoFoot(model: undo, list: UndoLists.learned)
        }
    }

    /// WO-60: the newest of a learned term's misheard forms that could always be replaced by it, unless the vocabulary
    /// already has that pair.
    private func proposal(for learned: LearnedTerm) -> Correction? {
        let pairs = Set(settings.vocabularyReplacements.map { "\($0.heard.lowercased())\u{0}\($0.corrected.lowercased())" })
        return learned.heardAs.reversed().lazy
            .compactMap { CorrectionLearner.proposedPair(heard: $0, term: learned.term, isCommonWord: EditWatcher.isCommonWord) }
            .first { !pairs.contains("\($0.heard.lowercased())\u{0}\($0.corrected.lowercased())") }
    }

    // MARK: Import and export

    /// Import and Export, at the end of the vocabulary's last row (with how many terms it holds).
    private var transferButtons: some View {
        HStack(spacing: Space.s) {
            // The icon and the word the same 4 apart in both (round-9b judge: a Button's Label and a Menu's were spaced
            // differently).
            // A menu, as Export's: a word list, or what another dictation app exported (WO-62).
            Menu {
                Button(L("词表（CSV 或文本）…", "Word list (CSV or text)…")) { importVocabulary() }
                Divider()
                ForEach(AppImport.Source.allCases, id: \.self) { source in
                    let name = source.name
                    Button(L("从 \(name) 导入…", "From \(name)…")) { self.importFromApp(source) }
                }
            } label: {
                HStack(spacing: Space.xs) {
                    Image(systemName: "square.and.arrow.down")
                    Text(L("导入", "Import"))
                }
            }
            .menuStyle(.button)
            .buttonStyle(SheetButtonStyle(popUp: true))
            .menuIndicator(.hidden)
            .fixedSize()
            .help(L("从词表文件，或 Wispr Flow、VoiceInk、Aqua Voice 导出的文件添加词汇和快捷短语。保存前会先列出哪些是新的、哪些已经有了、哪些没有导入。Typeless 没有导出功能：为它准备的词表 CSV 可以当作词表文件导入。",
                    "Add terms and snippets from a word list, or from what Wispr Flow, VoiceInk or Aqua Voice export. Before anything is saved, you see what's new, what you already have and what's left out. Typeless has no export: a word-list CSV made for it imports as a word list."))
            Menu {
                Button(L("CSV（含学到的误听写法）…", "CSV (with how learned terms were misheard)…")) { exportVocabulary(csv: true) }
                Button(L("纯文本（每行一个词）…", "Plain text (one term per line)…")) { exportVocabulary(csv: false) }
            } label: {
                HStack(spacing: Space.xs) {
                    Image(systemName: exported ? "checkmark" : "square.and.arrow.up")
                    Text(exported ? L("已导出", "Exported") : L("导出", "Export"))
                }
            }
            // Its chevron says there's a choice of format, as Windows' Export shows one: drawn by the sheet's pop-up look
            // (round 13a: the system indicator didn't show on the sheet's button, so macOS read "Export", Windows "Export ⌄").
            .menuStyle(.button)
            .buttonStyle(SheetButtonStyle(popUp: true))
            .menuIndicator(.hidden)
            .fixedSize()
            .disabled(settings.vocabularyList.isEmpty)
        }
        .rowButton()
        // On the buttons rather than the page, which already has the import confirmation: one alert per view.
        .alert(notice?.title ?? "", isPresented: Binding(get: { notice != nil }, set: { if !$0 { notice = nil } }), presenting: notice) { _ in
            Button(L("好", "OK")) {}
        } message: { notice in
            Text(notice.message)
        }
    }

    /// The vocabulary's last row: how many terms it holds.
    static func termCount(_ count: Int) -> String {
        switch count {
        case 0: return L("还没有词", "No terms yet")
        case 1: return L("1 个词", "1 term")
        default: return L("\(count) 个词", "\(count) terms")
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

/// Learning how the user writes: the switch, the note (learned, or edited by hand), and Learn now and Clear. Why a run
/// gave no new note shows under the section until the next one.
private struct StyleSection: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject private var learner = StyleLearner.shared

    var body: some View {
        CardSection(title: L("写作风格", "Writing style"), footer: settings.learnStyle ? learner.problem : nil) {
            // A signature, not "Aa" (round-9 judge: the type metaphors read as font settings), and one that keeps to the
            // rows' 20 pt glyph column (round-9b judge: pencil.and.scribble ran 6 pt past it).
            CardRow(icon: "signature", title: L("学习我的写作风格", "Learn my writing style"),
                    help: L("根据历史记录里最近的听写和你粘贴后自己改过的文字，总结你的标点、大小写、中英混排、数字格式和语气习惯，写成几行说明，整理时照着做。每听写 50 次自动更新一次，也可以随时点「立即学习」。只学写法，不学内容。这些文字只发给你自己设置的文字整理服务商，费用计入花费。你手动改过的说明不会被自动更新覆盖。关闭后不再学习也不再使用，为此保存的修改记录会删除；说明会保留，点「清除」才会清空。",
                            "Your recent dictations in History, and the changes you make after a paste, are summed up in a few lines about your punctuation, capitalisation, mixing of languages, number formats and tone, and clean-up follows them. It's updated every 50 dictations, or whenever you press Learn Now. Only how you write is learned, never what you write about. The texts go only to your own clean-up provider, and the request counts toward your spend. A note you've edited isn't replaced automatically. Turned off, nothing is learned or used and the changes kept for it are deleted; the note stays until you press Clear."),
                    isOn: $settings.learnStyle)
            if settings.learnStyle {
                // The note and its buttons belong to the switch above them: no line between, set in by the sheet's fold
                // indent (round 11; the round 9 text inset was 44).
                VStack(alignment: .leading, spacing: Space.s) {
                    NoteEditor(text: $settings.styleNote,
                               placeholder: L("学到的写作习惯会显示在这里，你也可以自己修改。",
                                              "What's learned about how you write shows here. You can edit it too."),
                               height: 120)
                    HStack(spacing: Space.s) {
                        Button(L("立即学习", "Learn now")) { learner.learnNow() }
                            .disabled(learner.isLearning)
                        Button(L("清除", "Clear")) { learner.clear() }
                            .disabled(learner.isLearning || settings.styleNote.isEmpty)
                        if learner.isLearning { ProgressView().controlSize(.small) }
                        Spacer()
                    }
                    .rowButton()
                }
                .rowPadding(.leading, FoldIndent.rows)
                .rowPadding(.bottom, Space.m)
            }
        }
        .onChange(of: settings.learnStyle) { _, on in
            if !on { learner.switchedOff() }
        }
    }
}

/// The clean-up strength (round 11, after Wispr's and Superwhisper's levels shown as examples): the four strengths side by
/// side, what the chosen one does in a line, and what it does to one sentence, said and inserted, the words it drops
/// struck through in grey as History shows a change. The strength's one home (WO-98): Models shows it read-only, and
/// Apps can override it. The sentences are fixed pairs (`UiLines`), not a model's output. Windows:
/// `StylePage.StrengthSection`.
private struct StrengthSection: View {
    @ObservedObject var settings: AppSettings

    var body: some View {
        let strength = settings.polishStrength
        CardSection(title: UiLines.aiCleanUp, help: StrengthText.help) {
            VStack(alignment: .leading, spacing: Space.m) {
                // The sheet's neutral segments (round 11a), not the system's green-filled ones.
                SheetSegmented(L("用 AI 整理文字", "Clean up with AI"), selection: $settings.polishStrength,
                               options: PolishStrength.allCases) { $0.displayName }
                Text(StrengthText.line(strength))
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                Grid(alignment: .leadingFirstTextBaseline, horizontalSpacing: Space.m, verticalSpacing: Space.s) {
                    GridRow {
                        Text(L("原话", "Before")).textStyle(.detail).foregroundStyle(Sheet.secondary)
                        Text(UiLines.strengthSampleRaw)
                            .textStyle(.body)
                            .foregroundStyle(Sheet.secondary)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    GridRow {
                        Text(L("整理后", "After")).textStyle(.detail).foregroundStyle(Sheet.secondary)
                        Text(StrengthText.attributed(strength))
                            .textStyle(.body)
                            .foregroundStyle(Sheet.primary)
                            .fixedSize(horizontal: false, vertical: true)
                            .accessibilityLabel(StrengthText.result(strength))
                    }
                }
                .accessibilityElement(children: .contain)
            }
            .padding(.vertical, Space.m)
        }
    }
}

/// Translation mode: on or off, the language dictations are translated into, and the key that switches a recording to
/// translation while the dictation shortcut is held.
struct TranslationSection: View {
    @ObservedObject var settings: AppSettings

    var body: some View {
        let chord = settings.translationChord
        CardSection(title: L("翻译", "Translation"),
                    help: L("说什么语言都可以，插入的是翻译。只需一次模型请求，和整理一样快；翻译不可用时，会改为插入整理后的原文。",
                            "Speak in any language; what goes in is the translation. It takes one model request, as quick as a clean-up. When the translation can't be used, the cleaned-up original goes in instead.")) {
            // What the mode does, in keys (round 9 §4.6): the dictation key and the switch key, then the language it gives
            // in the headline (the chord's own result is a caption, too small beside the keys). Faded while the mode is off.
            HStack(spacing: Space.s) {
                Chord(keys: settings.hotkey.keyCaps + [chord.keyCap])
                Image(systemName: "arrow.right")
                    .font(.icon(IconSize.small, weight: .semibold))
                    .foregroundStyle(.secondary)
                    .accessibilityHidden(true)
                Text(target).textStyle(.headline).lineLimit(1).truncationMode(.tail)
                Spacer(minLength: 0)
            }
            .opacity(settings.translationEnabled ? 1 : 0.5)
            .accessibilityElement(children: .combine)
            // On the column's edge, as every row on a sheet (round 11).
            .rowPadding(.vertical, Space.m)
            CardDivider()
            // A speech bubble with letters, which keeps to the rows' 20 pt glyph column (`translate` ran 6 pt past it).
            CardRow(icon: "character.bubble", title: L("翻译模式", "Translation mode"),
                    subtitle: L("按住听写快捷键时再按一下 \(chord.label)，这次听写会翻译后再插入",
                                "Hold the dictation shortcut and press \(chord.label) too to translate that dictation"),
                    isOn: $settings.translationEnabled)
            if settings.translationEnabled {
                CardDivider()
                CardRow(icon: "globe", title: L("翻译成", "Translate into")) {
                    SheetPopUp(title: L("翻译成", "Translate into"), selection: $settings.translationLanguage, value: chosenLanguage) {
                        ForEach(TranslationLanguage.allCases, id: \.self) { Text($0.nativeName).tag($0.rawValue) }
                        Text(L("其他…", "Other…")).tag(AppSettings.otherTranslationLanguage)
                    }
                }
                if settings.translationLanguage == AppSettings.otherTranslationLanguage {
                    CardDivider()
                    CardRow(icon: "textformat.abc", title: L("语言", "Language"),
                            help: L("用它的名字，比如 Italiano、繁體中文、Tiếng Việt",
                                    "By its name: Italiano, 繁體中文, Tiếng Việt…")) {
                        TextField(L("语言", "Language"), text: $settings.translationOtherLanguage, prompt: Text(L("语言", "Language")))
                            .labelsHidden()
                            .multilineTextAlignment(.leading)
                            .sheetField()
                            // As the model ID field: 180 from the default window up, down to 140 below it.
                            .containerRelativeFrame(.horizontal) { page, _ in
                                CGFloat(WindowLayout.fieldWidth(pageWidth: page, minimum: 140, maximum: 180))
                            }
                    }
                }
                CardDivider()
                CardRow(icon: "shift", title: L("切换键", "Switch key"),
                        help: L("按住听写快捷键时按下它（左右两边都可以）",
                                "Pressed while you hold the dictation shortcut (either side)")) {
                    SheetPopUp(title: L("切换键", "Switch key"), selection: $settings.translationChord, value: chord.label) {
                        ForEach(TranslationChord.allCases, id: \.self) { Text($0.label).tag($0) }
                    }
                }
            }
        }
    }

    /// The language chosen in Translate into's pop-up, by its own name; Other… for one typed in.
    private var chosenLanguage: String {
        if settings.translationLanguage == AppSettings.otherTranslationLanguage { return L("其他…", "Other…") }
        return TranslationLanguage(rawValue: settings.translationLanguage)?.nativeName ?? settings.translationLanguage
    }

    /// The language translations go into, by its own name; another language by the name typed for it.
    private var target: String {
        if settings.translationLanguage == AppSettings.otherTranslationLanguage {
            let name = settings.translationOtherLanguage.trimmingCharacters(in: .whitespaces)
            return name.isEmpty ? L("其他…", "Other…") : name
        }
        return TranslationLanguage(rawValue: settings.translationLanguage)?.nativeName ?? settings.translationLanguage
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
    @FocusState private var focused: Bool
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
        let fill = onSheet ? Sheet.controlFill : paper ? Color.clear : Color(nsColor: .textBackgroundColor)
        let rest = onSheet || paper ? Color.clear : Color.primary.opacity(0.10)
        let style: TextStyle = paper ? .reading : .body
        let inset: CGFloat = paper ? 0 : Space.s
        editor
            .textStyle(style)
            .scrollContentBackground(.hidden)
            .focused($focused)
            .background(OverlayScrollers(focused: focused).accessibilityHidden(true))
            .padding(inset)
            .frame(height: currentHeight)
            .background(field.fill(fill))
            .overlay(alignment: .topLeading) {
                if text.isEmpty && !placeholder.isEmpty {
                    // The text view sets its first character 5 pt in from its edge (the line fragment padding).
                    Text(placeholder)
                        .textStyle(style)
                        .foregroundStyle(.tertiary)
                        .padding(.leading, inset + 5) // spacing-exempt: lines up with the text view's first character, 5 pt in (its line fragment padding)
                        .padding(.trailing, inset)
                        .padding(.top, inset)
                        .allowsHitTesting(false)
                }
            }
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
private struct InstructionExamples: View {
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

/// The vocabulary as a sheet's rows (round 11): a field at the top that adds what's typed on Return (a pasted list is
/// split at commas, 、 and line breaks), then a row for each term, newest first, its ✕ showing while the pointer is over
/// it, in a list that scrolls inside the panel past about seven rows and shows the terms like what's typed (WO-51); last, how many terms there are with Import and Export. The stored
/// value stays the comma-separated string the prompts and `VocabularyHints` read; adding goes through
/// `importVocabulary`, so duplicates and over-long terms are left out as an import leaves them out.
private struct VocabularyList<Transfer: View>: View {
    @ObservedObject var settings: AppSettings
    /// The page's Undo foot (WO-68).
    @ObservedObject var undo: UndoFootModel
    /// Import and Export, at the end of the last row.
    let transfer: Transfer
    @State private var entry = ""
    @State private var message: String?
    @FocusState private var fieldFocused: Bool

    /// A term and where it is in the stored list, which removing it needs.
    private struct IndexedTerm: Identifiable {
        let index: Int
        let term: String
        var id: Int { index }
    }

    var body: some View {
        let terms = Array(settings.vocabularyList.enumerated().reversed())
        VStack(alignment: .leading, spacing: Space.xs) {
            addField
            if let message {
                Text(message)
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .padding(.vertical, RowMetrics.sheetVerticalPadding)
        .frame(minHeight: RowMetrics.sheetMinHeight)
        // WO-51: every term, newest first, in a list that scrolls inside the panel past about seven rows (no Show all
        // that ran the column down the page); what's typed in the add field finds the terms like it.
        BoundedList(items: terms.map { IndexedTerm(index: $0.offset, term: $0.element) }, searchKey: { $0.term },
                    query: entry, divided: true) { item in
            VocabularyRow(entry: VocabularyEntry(item.term)) { remove(at: item.index) }
        }
        UndoFoot(model: undo, list: UndoLists.vocabulary)
        CardDivider()
        CardRow(icon: "character.book.closed", title: StylePage.termCount(terms.count)) { transfer }
    }

    /// The add field across the row, on the sheet's control fill: a + and the text, an accent ring while it has the focus.
    private var addField: some View {
        let shape = RoundedRectangle(cornerRadius: Sheet.controlRadius, style: .continuous)
        return HStack(spacing: Space.s) {
            Image(systemName: "plus")
                .font(.icon(IconSize.small, weight: .semibold))
                .foregroundStyle(Sheet.secondary)
                .accessibilityHidden(true)
            TextField(L("添加词条", "Add a term"), text: $entry, prompt: Text(L("添加词条，或 听成的 → 正确写法", "Add a term, or heard → written")))
                .labelsHidden()
                .textFieldStyle(.plain)
                .textStyle(.body)
                .multilineTextAlignment(.leading)
                .focused($fieldFocused)
                .onSubmit(add)
                .onChange(of: entry) {
                    // A typed separator ends the term, as a chip field does, and a pasted list goes in at once.
                    if entry.contains(where: Self.isSeparator) { add() }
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

    private func add() {
        let terms = Self.terms(in: entry)
        guard !terms.isEmpty else { entry = ""; return }
        undo.edited()
        let plan = settings.importVocabulary(terms)
        // What couldn't go in is said under the field; the field keeps nothing either way.
        var leftOut = plan
        leftOut.added = []
        leftOut.known = 0
        message = plan.tooLong + plan.overLimit + plan.sameHeard > 0 ? StylePage.importSummary(leftOut) : nil
        entry = ""
    }

    /// Removes the term, with Undo in the list's foot (WO-68), which puts it back at its place.
    private func remove(at index: Int) {
        var list = settings.vocabularyList
        guard let removal = UndoableRemoval<String>.remove(at: index, from: &list) else { return }
        settings.vocabulary = list.joined(separator: ", ")
        message = nil
        let settings = self.settings
        undo.offer(UndoNotes.removed(VocabularyEntry(removal.item).term), in: UndoLists.vocabulary) {
            var current = settings.vocabularyList
            if removal.restore(into: &current, isSame: { $0.lowercased() == $1.lowercased() }) != nil {
                settings.vocabulary = current.joined(separator: ", ")
            }
        }
    }
}

/// The one delete glyph of the page (WO-63: learned terms and snippets had a filled ⊗ beside the vocabulary's ✕): a
/// small semibold ✕ in a 16 pt square, hit anywhere in it.
private struct RemoveGlyph: View {
    var body: some View {
        Image(systemName: "xmark")
            .font(.icon(IconSize.small, weight: .semibold))
            .frame(width: IconSize.medium, height: IconSize.medium)
            .contentShape(Rectangle())
    }
}

/// The page's one ✕ button (WO-68): the same on every list, in the secondary glyph colour at rest (4.5:1 on the sheet;
/// the vocabulary's was faded to 45 % while the learned terms' was full) and the primary one while the pointer is over
/// it. As Windows' RemoveButton.
private struct RemoveButton: View {
    let label: String
    let action: () -> Void
    @State private var hovering = false

    var body: some View {
        Button(action: action) { RemoveGlyph() }
            .buttonStyle(.plain)
            .foregroundStyle(hovering ? Sheet.primary : Sheet.secondary)
            .onHover { hovering = $0 }
            .animation(Motion.reduced ? nil : Motion.quick, value: hovering)
            .help(label)
            .accessibilityLabel(label)
    }
}

/// The lists of the page that offer Undo, by the name their foot is given (WO-68).
private enum UndoLists {
    static let vocabulary = "vocabulary"
    static let learned = "learned"
    static let snippets = "snippets"
}

/// A vocabulary term as a sheet's row: the term, and a ✕ that removes it, the page's one RemoveButton (WO-68: it was
/// faded at rest, while the learned terms' was full). A correction pair (WO-60) shows its written side, with what it
/// replaces under it.
private struct VocabularyRow: View {
    let entry: VocabularyEntry
    let onRemove: () -> Void

    private var term: String { entry.text }

    var body: some View {
        CardRow(title: entry.term, subtitle: entry.heard.map { L("替换“\($0)”", "replaces “\($0)”") }) {
            RemoveButton(label: L("移除 \(term)", "Remove \(term)"), action: onRemove)
        }
    }
}

/// The snippets: a first row with how many there are and Add Snippet, then a row for each, opening into an editor in
/// place, and a new one's editor at the end (WO-34). The rows are a bounded list (WO-51).
private struct SnippetList: View {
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
        CardRow(icon: "text.insert", title: Self.count(settings.snippets.count),
                subtitle: settings.snippets.isEmpty
                    ? L("例如：说「我的邮箱」，插入 name@example.com", "For example, say “my email” to insert name@example.com") : nil) {
            Button(L("添加快捷短语", "Add snippet")) {
                undo.edited()
                editing = Snippet(trigger: "", expansion: "")
            }
                .rowButton()
                .disabled(addingNew)
        }
        // WO-51: the snippets in a list that scrolls inside the panel past a few rows, with room for one open editor and
        // a search field over it once there are enough.
        BoundedList(items: settings.snippets, searchPrompt: L("搜索快捷短语", "Search snippets"),
                    searchKey: { "\($0.trigger) \($0.expansion)" }, maxHeight: BoundedListMetrics.tallMaxHeight,
                    divided: true, reveal: editing?.id) { snippet in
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
            CardDivider()
            SnippetEditor(settings: settings, snippet: editing, undo: undo) { self.editing = nil }
        }
    }

    /// The first row's title.
    static func count(_ count: Int) -> String {
        switch count {
        case 0: return L("还没有快捷短语", "No snippets yet")
        case 1: return L("1 个快捷短语", "1 snippet")
        default: return L("\(count) 个快捷短语", "\(count) snippets")
        }
    }
}

/// A snippet as a row (round 9 §4.6): its trigger as a chip, an arrow, then what it inserts on one line, cut at the end,
/// and Edit and Delete. Clicking the row edits it too. The same as Windows' `SnippetRow`.
private struct SnippetRow: View {
    let snippet: Snippet
    let onEdit: () -> Void
    let onDelete: () -> Void

    var body: some View {
        HStack(spacing: Space.s) {
            Text(snippet.trigger)
                .textStyle(.body)
                .lineLimit(1)
                .truncationMode(.middle)
                .padding(.horizontal, Space.m)
                .frame(height: StyleChipMetrics.height)
                .background(Capsule().fill(Sheet.controlFill))
                .layoutPriority(1)
            Image(systemName: "arrow.right")
                .font(.icon(IconSize.small, weight: .semibold))
                .foregroundStyle(.tertiary)
                .accessibilityHidden(true)
            Text(Self.previewText(snippet.expansion))
                .textStyle(.body)
                .foregroundStyle(.secondary)
                .lineLimit(1)
                .truncationMode(.tail)
            Spacer(minLength: Space.m)
            HStack(spacing: Space.xs) {
                Button(action: onEdit) { Image(systemName: "pencil") }
                    .buttonStyle(.borderless).foregroundStyle(.secondary)
                    .help(L("编辑快捷短语", "Edit snippet"))
                    .accessibilityLabel(L("编辑快捷短语", "Edit snippet"))
                RemoveButton(label: L("删除", "Delete"), action: onDelete)
            }
        }
        // A sheet's row (round 11): on the column's edges, the sheet's padding and height.
        .padding(.vertical, RowMetrics.sheetVerticalPadding)
        .frame(minHeight: RowMetrics.sheetMinHeight)
        .contentShape(Rectangle())
        .onTapGesture(perform: onEdit)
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
            TextField(L("触发词，比如：我的邮箱", "Trigger, e.g. my email"), text: $trigger, prompt: Text(L("触发词，比如：我的邮箱", "Trigger, e.g. my email")))
                .labelsHidden()
                .multilineTextAlignment(.leading)
                .sheetField()
                .onChange(of: trigger) {
                    if trigger.count > SnippetExpander.maxTriggerLength { trigger = String(trigger.prefix(SnippetExpander.maxTriggerLength)) }
                }
            // The page's one field look for text of several lines (the clean-up preferences' and the style note's).
            NoteEditor(text: $expansion, placeholder: L("替换成的内容，可以多行", "What goes in instead (can be several lines)"), height: 100,
                       selection: $caret)
                .onChange(of: expansion) {
                    if expansion.count > SnippetExpander.maxExpansionLength {
                        expansion = String(expansion.prefix(SnippetExpander.maxExpansionLength))
                    }
                }
            if showsVariables { SnippetVariablesList(insert: insert) }
            HStack(spacing: Space.s) {
                // WO-94: what can go in braces, behind a "?", as Windows' Variables.
                Button { showsVariables.toggle() } label: {
                    HStack(spacing: Space.xs) {
                        Image(systemName: "questionmark.circle").font(.icon(IconSize.small))
                        Text(L("变量", "Variables")).textStyle(.caption)
                    }
                }
                .buttonStyle(.borderless)
                .foregroundStyle(.secondary)
                .help(L("可以写在内容里的变量", "Variables you can use in the text"))
                .accessibilityLabel(L("可以写在内容里的变量", "Variables you can use in the text"))
                .accessibilityValue(showsVariables ? L("已展开", "Expanded") : L("已收起", "Collapsed"))
                if isTaken {
                    Text(L("已经有这个触发词了", "That trigger is already in use"))
                        .textStyle(.caption).foregroundStyle(.orange)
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
                // The accent, as Windows' Save.
                .buttonStyle(SheetButtonStyle(prominent: true))
                .disabled(!canSave)
            }
            .rowButton()
        }
        // On the column's edges, as the rows (round 11).
        .rowPadding(.vertical, Space.m) // as Windows (WO-27)
    }
}

/// The variables a snippet's text can hold (WO-94, `SnippetVariables`): each as typed, and what it puts in. Under the
/// editor's text while its Variables is open. As Windows' `SnippetVariablesList`.
private struct SnippetVariablesList: View {
    /// Puts a token in at the editor's caret (WO-97).
    let insert: (String) -> Void

    struct Entry: Identifiable {
        let token: String
        let meaning: String
        var id: String { token }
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

/// A term learned from a correction, as a row: the term, how it was misheard under it, when, and a ✕ that forgets it.
private struct LearnedTermRow: View {
    let learned: LearnedTerm
    /// A misheard form that could always be replaced by the term (WO-60), offered as a button.
    var proposal: Correction?
    let onForget: () -> Void
    var onReplace: (Correction) -> Void = { _ in }

    var body: some View {
        CardRow(icon: "character.book.closed", title: learned.term,
                subtitle: L("听成了 ", "heard as ") + learned.heardAs.map { "“\($0)”" }.joined(separator: L("、", ", "))) {
            HStack(spacing: Space.s) {
                Text(learned.date.appFormatted(date: .abbreviated)).textStyle(.caption).foregroundStyle(.tertiary)
                if let proposal {
                    let label = L("以后总把“\(proposal.heard)”换成 \(proposal.corrected)", "Always replace “\(proposal.heard)” with \(proposal.corrected)")
                    Button { onReplace(proposal) } label: { Image(systemName: "arrow.right.circle") }
                        .buttonStyle(.borderless).foregroundStyle(.secondary)
                        .help(label)
                        .accessibilityLabel(label)
                }
                RemoveButton(label: L("从词汇表删除，以后不再自动学习", "Remove from the vocabulary and never learn it again"),
                             action: onForget)
            }
        }
    }
}
