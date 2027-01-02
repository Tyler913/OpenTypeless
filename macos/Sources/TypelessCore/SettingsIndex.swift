import Foundation

/// Every setting the settings window shows under a fixed title, for the sidebar's search (WO-22): one entry per page,
/// per section and per row, with the `L("中文", "English")` pairs the pages show, a few extra words people search by
/// (English and Chinese), and the platforms it's on. Rows whose title is made at run time (the version row, "What's new
/// in …", provider cards, app profiles, snippets, the More shortcuts rows) are found through their section.
/// windows/src/TypelessCore/SettingsIndex.cs holds the same entries in the same order.
///
/// The form `scripts/ci/test_settings_index.py` reads, one entry per line:
///
///     page("<page>", ("<页面>", "<Page>"), "<extra, words>", .<platform>),
///     section("<page>", ("<分区>", "<Section>"), "<extra, words>", .<platform>),
///     row("<page>", ("<分区>", "<Section>"), ("<行>", "<Row>"), "<extra, words>", .<platform>),
///
/// `<page>` is the page's raw value (`settings/general`), `<platform>` is `both`, `macOS` or `windows`, extra words are separated
/// by ", ", and no title or word holds a straight double quote. The check keeps this list and the Windows one equal, and
/// each section and row pair present as an `L(…)` call in that platform's pages, so the index can't drift from them.
public enum SettingsIndex {
    public enum Platform: String, Sendable {
        case both, macOS, windows
    }

    public enum Kind: String, Sendable {
        case page, section, row
    }

    /// A title as the pages write it: its Chinese and English text, the other languages from i18n/strings.json.
    public struct Title: Hashable, Sendable {
        public let zh: String
        public let en: String

        /// Shown as written in every language, never through the translation table: a custom mode's name (WO-125).
        public let verbatim: Bool

        public init(_ zh: String, _ en: String) {
            self.zh = zh
            self.en = en
            verbatim = false
        }

        public init(verbatim text: String) {
            zh = text
            en = text
            verbatim = true
        }

        /// The title in `language`, as `L(…)` shows it.
        public func text(in language: AppLanguage) -> String {
            verbatim ? en : localized(LocalizedText(stringLiteral: zh), LocalizedText(stringLiteral: en), in: language)
        }
    }

    public struct Entry: Hashable, Sendable {
        public let kind: Kind
        /// The page's raw value (`settings/general`).
        public let page: String
        /// The section a row or section is in; nil for a page.
        public let section: Title?
        /// The row's title; nil for a page or a section.
        public let row: Title?
        /// What a page entry is called (the other entries take their page's title from its page entry).
        public let pageTitle: Title?
        public let keywords: [String]
        public let platform: Platform

        /// `page`, `page/Section` or `page/Section/Row`, in English: how the shared test cases name an entry.
        public var key: String {
            [page, section?.en, row?.en].compactMap { $0 }.joined(separator: "/")
        }
    }

    /// A search result, its titles in the language searched in.
    public struct Result: Hashable, Sendable {
        public let entry: Entry
        /// The page's title.
        public let pageTitle: String
        /// The title of the place the page is a tab or half of (WO-217); nil for a page that is a place of its own.
        public let placeTitle: String?
        /// The section's title (nil for a page).
        public let sectionTitle: String?
        /// The row's title (nil for a page or a section).
        public let rowTitle: String?
        /// The title the result shows in place of the row's, where the row's own would read as another result
        /// (`resultTitles`, WO-104); nil for most. The landing still matches the row by its own title.
        public let shownTitle: String?
        /// Another row of the page has this one's title (Speech to text's Model and Clean-up's): the section tells them apart.
        public let namesSection: Bool

        /// What the result shows as its title: its own (`shownTitle`), the row's, the section's or the page's.
        public var title: String { shownTitle ?? rowTitle ?? sectionTitle ?? pageTitle }

        /// Where it is, under the title, in two steps at most: "Settings › AI providers" for what's on a tab (WO-217), or
        /// "AI providers › Clean-up" where the section tells two rows apart; "Page › Section" for a row of any other page,
        /// the page for a section, nothing for a page.
        public var path: String { pathSteps.joined(separator: " › ") }

        /// The steps of `path`.
        public var pathSteps: [String] {
            let section = sectionTitle.flatMap { $0 == pageTitle ? nil : $0 }
            switch entry.kind {
            case .row:
                if let placeTitle, !namesSection { return [placeTitle, pageTitle] }
                return [pageTitle] + [section].compactMap { $0 }
            case .section: return [placeTitle, pageTitle].compactMap { $0 }
            case .page: return [placeTitle].compactMap { $0 }
            }
        }
    }

    private static func page(_ page: String, _ title: (String, String), _ keywords: String, _ platform: Platform) -> Entry {
        Entry(kind: .page, page: page, section: nil, row: nil, pageTitle: Title(title.0, title.1),
              keywords: words(keywords), platform: platform)
    }

    private static func section(_ page: String, _ section: (String, String), _ keywords: String,
                                _ platform: Platform) -> Entry {
        Entry(kind: .section, page: page, section: Title(section.0, section.1), row: nil, pageTitle: nil,
              keywords: words(keywords), platform: platform)
    }

    private static func row(_ page: String, _ section: (String, String), _ row: (String, String), _ keywords: String,
                            _ platform: Platform) -> Entry {
        Entry(kind: .row, page: page, section: Title(section.0, section.1), row: Title(row.0, row.1), pageTitle: nil,
              keywords: words(keywords), platform: platform)
    }

    private static func words(_ list: String) -> [String] {
        list.components(separatedBy: ", ").filter { !$0.isEmpty }
    }

    /// The most results a search gives.
    public static let limit = 8

    /// The entries that name a page, a section or a row, in the pages' order (the sidebar's, then top to bottom).
    public static let entries: [Entry] = [
        page("home", ("主页", "Home"), "dashboard, stats, overview, setup, 概览, 统计", .both),
        section("home", ("模式", "Modes"), "modes, dictate, translate, edit selection, live preview, 模式", .both),
        row("home", ("模式", "Modes"), ("提问", "Ask"), "question, answer, assistant, 问题, 回答", .both),
        page("history", ("历史记录", "History"), "past dictations, transcripts, recordings, transcribe files, 记录, 转写文件, 录音", .both),
        page("modes", ("模式", "Modes"), "keys & modes, shortcut, shortcuts, keyboard, keys, modes, ask, translate, edit selection, 按键与模式, 快捷键, 按键", .both),
        section("modes", ("听写快捷键", "Dictation shortcut"), "hotkey, push to talk, hold, 热键, 按住", .both),
        row("modes", ("听写快捷键", "Dictation shortcut"), ("开始听写", "Start dictating"), "record, key, preset, reset, 录制, 按键", .both),
        row("modes", ("听写快捷键", "Dictation shortcut"), ("鼠标按键", "Mouse button"), "mouse, side button, thumb button, middle click, logitech, mx master, razer, 鼠标, 侧键, 拇指键, 中键, 罗技, 雷蛇", .both),
        section("modes", ("模式", "Modes"), "modes, dictate, ask, translate, edit selection, 模式", .both),
        row("modes", ("模式", "Modes"), ("听写", "Dictate"), "dictation, dictation mode, speak, talk, 口述, 说话", .both),
        row("modes", ("听写", "Dictate"), ("整理强度", "Clean-up strength"), "strength, clean up with ai, ai clean-up, cleanup, polish, light, standard, polished, before, after, 强度, AI 整理, 整理, 润色, 轻度, 标准, AI 整形, AI 다듬기, Limpieza con IA, Limpeza com IA, Очистка ИИ, Nettoyage par IA, KI-Bereinigung", .both),
        row("modes", ("听写", "Dictate"), ("在这里试试", "Try it here"), "try it, try, test, sample, trial, 试一下, 试用, 测试", .both),
        row("modes", ("模式", "Modes"), ("提问", "Ask"), "question, answer, assistant, common keys, 问题, 回答", .both),
        row("modes", ("模式", "Modes"), ("编辑选中文字", "Edit selection"), "command mode, edit selected text by voice, command, selection, rewrite, 编辑模式, 用语音编辑选中的文字, 编辑", .both),
        row("modes", ("编辑选中文字", "Edit selection"), ("切换键", "Switch key"), "modifier, key, command mode, 切换", .both),
        row("modes", ("模式", "Modes"), ("翻译", "Translate"), "translation mode, translation, translate, language, 翻译模式, 翻译", .both),
        row("modes", ("翻译", "Translate"), ("翻译成", "Translate into"), "target language, 目标语言", .both),
        row("modes", ("翻译", "Translate"), ("语言", "Language"), "translation language, 语言", .both),
        row("modes", ("翻译", "Translate"), ("切换键", "Switch key"), "modifier, key, translation mode, 切换", .both),
        row("modes", ("模式", "Modes"), ("你的模式", "Your modes"), "custom modes, my modes, own modes, instruction, switch mode while speaking, number keys, 自定义模式, 我的模式, 切换模式, 数字键", .both),
        row("modes", ("模式", "Modes"), ("新建模式", "New mode"), "add mode, create mode, custom mode, starter, 添加模式, 自定义模式", .both),
        section("modes", ("用法", "How it works"), "hold, tap, hands-free, toggle, esc, 免手持, 轻点", .both),
        section("modes", ("说完即发送", "Finish and send"), "send, enter, return, submit, 发送, 回车", .both),
        row("modes", ("说完即发送", "Finish and send"), ("发送键", "Send key"), "send, enter, submit, 发送", .both),
        row("modes", ("说完即发送", "Finish and send"), ("插入后自动回车", "Press Return after inserting"), "enter, press enter, send, 回车", .macOS),
        row("modes", ("说完即发送", "Finish and send"), ("插入后自动回车", "Press Enter after inserting"), "return, press return, send, 回车", .windows),
        section("modes", ("更多快捷键", "More shortcuts"), "paste last, undo, scratchpad, cancel, hotkey, 粘贴, 撤销", .both),
        page("words", ("词汇", "Words"), "vocabulary, vocabulary & style, dictionary, names, terms, snippets, 词汇与风格, 词汇表, 名词, 短语", .both),
        section("words", ("词汇表", "Vocabulary"), "dictionary, words, names, terms, jargon, spelling, spell, learned words, replacements, 专有名词, 词汇, 名词, 拼写, 学到的词", .both),
        row("words", ("词汇表", "Vocabulary"), ("参考光标附近的文字拼写名字", "Use text around the cursor to spell names"), "context, names, cursor, spelling, 光标, 拼写", .both),
        row("words", ("词汇表", "Vocabulary"), ("从我的修改中学习", "Learn from my corrections"), "learn, learned words, corrections, edits, spelling, 学习, 修改, 拼写", .both),
        section("words", ("快捷短语", "Snippets"), "text expansion, phrases, templates, 短语", .both),
        page("words/you", ("你", "You"), "style, tone, writing, vocabulary & style, 风格, 词汇与风格, 语气", .both),
        section("words/you", ("关于我", "About me"), "about me, who i am, 个人信息, 自我介绍", .both),
        row("words/you", ("关于我", "About me"), ("你的名字", "Your name"), "name, my name, full name, 名字, 姓名", .both),
        row("words/you", ("关于我", "About me"), ("你的落款", "How you sign off"), "signature, sign off, sign-off, signoff, closing, regards, best regards, 签名, 署名, 落款, Signatur, Unterschrift, firma, assinatura, подпись, 서명", .both),
        row("words/you", ("关于我", "About me"), ("你的工作", "What you do"), "job, work, occupation, profession, role, 职业, 工作", .both),
        section("words/you", ("整理偏好（可选）", "Clean-up preferences (optional)"), "instructions, prompt, tone, 提示词", .both),
        section("words/you", ("写作风格", "Writing style"), "tone, style, 风格", .both),
        row("words/you", ("写作风格", "Writing style"), ("学习我的写作风格", "Learn my writing style"), "learn my style, learn, style, tone, 学习", .both),
        page("apps", ("应用", "Apps"), "app profiles, per app, slack, mail, website, browser, gmail, 应用配置, 网站, 浏览器, 网址", .both),
        row("apps", ("应用配置", "App profiles"), ("用 AI 整理文字", "Clean up with AI"), "strength, polish, per app, 强度, 润色", .both),
        row("apps", ("应用配置", "App profiles"), ("排版", "Layout"), "format, paragraphs, lists, chat, email, 格式, 分段, 列表", .both),
        section("apps", ("推荐设置", "Recommended settings"), "suggested, 推荐", .both),
        row("apps", ("推荐设置", "Recommended settings"), ("常用应用的推荐设置", "Recommended settings for common apps"), "suggested, slack, 推荐", .both),
        page("settings/general", ("通用", "General"), "settings, preferences, 设置", .both),
        section("settings/general", ("偏好", "Preferences"), "preferences, 设置", .both),
        row("settings/general", ("偏好", "Preferences"), ("界面语言", "Language"), "language, display language, locale, 语言", .both),
        row("settings/general", ("偏好", "Preferences"), ("登录时自动启动", "Open at login"), "startup, launch, login, boot, 开机, 启动", .both),
        row("settings/general", ("偏好", "Preferences"), ("自动启动时打开主页", "Show Home when opened at login"), "startup, home, 主页", .both),
        row("settings/general", ("偏好", "Preferences"), ("你的打字速度", "Your typing speed"), "wpm, typing, time saved, 打字速度", .both),
        section("settings/general", ("设置文件", "Settings file"), "export, import, backup, 导出, 导入", .both),
        row("settings/general", ("设置文件", "Settings file"), ("导出或导入设置", "Export or import settings"), "export, import, backup, transfer, 备份", .both),
        row("settings/general", ("设置文件", "Settings file"), ("同步文件夹", "Sync folder"), "sync, icloud, onedrive, dropbox, other computer, 同步, 云盘", .both),
        section("settings/general", ("更新", "Updates"), "update, version, upgrade, check for updates, check now, 版本, 升级, 检查更新", .both),
        row("settings/general", ("更新", "Updates"), ("自动检查更新", "Check automatically"), "auto update, updates, 更新", .both),
        row("settings/general", ("更新", "Updates"), ("自动安装更新", "Install automatically"), "auto update, silent, updates, 更新, 静默更新, 自动更新", .both),
        section("settings/general", ("链接", "Links"), "url, scheme, automation, opentypeless, 链接", .both),
        row("settings/general", ("链接", "Links"), ("允许链接开始听写", "Let links start dictation"), "url, automation, shortcuts app, 链接", .both),
        section("settings/general", ("关于与诊断", "About & diagnostics"), "about, log, diagnostics, 关于, 日志", .both),
        row("settings/general", ("关于与诊断", "About & diagnostics"), ("诊断信息", "Diagnostics"), "log, bug report, debug, 日志, 诊断", .both),
        row("settings/general", ("关于与诊断", "About & diagnostics"), ("项目主页", "Project page"), "github, source code, open source, licence, license, mit, website, 开源, 源代码, 许可证", .both),
        row("settings/general", ("关于与诊断", "About & diagnostics"), ("所有版本", "All releases"), "release notes, changelog, what is new, 更新日志, 更新内容", .both),
        row("settings/general", ("关于与诊断", "About & diagnostics"), ("报告问题", "Report an issue"), "feedback, bug, bug report, problem, support, help, contact, 反馈, 问题, 帮助", .both),
        page("settings/recording", ("录音与文字", "Recording & text"), "recording, insert, paste, permissions, 录音, 插入", .both),
        section("settings/recording", ("权限", "Permissions"), "privacy, access, 隐私", .both),
        row("settings/recording", ("权限", "Permissions"), ("麦克风", "Microphone"), "mic, permission, 麦克风权限", .both),
        row("settings/recording", ("权限", "Permissions"), ("辅助功能", "Accessibility"), "permission, paste, 权限", .macOS),
        row("settings/recording", ("权限", "Permissions"), ("键盘与粘贴", "Keyboard & paste"), "accessibility, permission, 权限", .windows),
        section("settings/recording", ("插入文字", "Inserting text"), "insert, paste, typing, 粘贴", .both),
        row("settings/recording", ("插入文字", "Inserting text"), ("恢复剪贴板", "Restore clipboard"), "clipboard, paste, 剪贴板", .both),
        row("settings/recording", ("插入文字", "Inserting text"), ("没有地方输入时存进草稿本", "Save to Scratchpad when there's nowhere to type"), "scratchpad, notes, 草稿", .both),
        row("settings/recording", ("插入文字", "Inserting text"), ("贴合前后文", "Fit to surrounding text"), "spacing, capitals, punctuation, 空格, 大小写", .both),
        row("settings/recording", ("插入文字", "Inserting text"), ("说“换行”另起一行", "Say “new line” for a line break"), "newline, paragraph, 换行", .both),
        section("settings/recording", ("麦克风", "Microphone"), "mic, input, audio, 话筒", .both),
        row("settings/recording", ("麦克风", "Microphone"), ("输入设备", "Input device"), "mic, input, device, 设备", .both),
        row("settings/recording", ("麦克风", "Microphone"), ("测试麦克风", "Test microphone"), "mic, level, 测试", .both),
        row("settings/recording", ("麦克风", "Microphone"), ("预热麦克风", "Keep microphone ready"), "mic, warm, latency, 预热", .both),
        section("settings/recording", ("录音时", "While recording"), "recording, 录音", .both),
        row("settings/recording", ("录音时", "While recording"), ("提示音", "Sounds"), "beep, chime, sound effects, 声音", .both),
        row("settings/recording", ("录音时", "While recording"), ("其他声音", "Other audio"), "mute, silence, music, lower, duck, volume, pause, 静音, 音量, 暂停", .both),
        row("settings/recording", ("录音时", "While recording"), ("实时预览", "Live preview"), "preview, live text, capsule, beta, words as you speak, 预览", .both),
        row("settings/recording", ("录音时", "While recording"), ("录音条位置", "Capsule position"), "hud, overlay, position, 位置", .both),
        row("settings/recording", ("录音时", "While recording"), ("停顿后结束免手持录音", "End hands-free after a pause"), "auto stop, silence, stop talking, hands free, 自动结束, 停顿", .both),
        row("settings/recording", ("录音时", "While recording"), ("单次最长录音", "Maximum recording"), "limit, length, duration, 时长", .both),
        page("settings/ai", ("AI 服务商", "AI providers"), "providers, models, api key, key, openai, groq, openrouter, account, model, llm, 服务商, 模型, 密钥", .both),
        section("settings/ai", ("语音转文字", "Speech to text"), "stt, transcription, whisper, recognition, 转写, 识别", .both),
        row("settings/ai", ("语音转文字", "Speech to text"), ("在哪里转写", "Where it runs"), "engine, on-device, offline, local, online, 转写方式, 设备端, 本机, 离线, 在线", .both),
        row("settings/ai", ("语音转文字", "Speech to text"), ("模型", "Model"), "whisper, stt model, provider, stt provider, 模型, 服务商", .both),
        row("settings/ai", ("语音转文字", "Speech to text"), ("语音模型", "Speech model"), "download, on-device, offline, 下载", .both),
        row("settings/ai", ("语音转文字", "Speech to text"), ("价格", "Price"), "cost, pricing, 费用", .both),
        row("settings/ai", ("语音转文字", "Speech to text"), ("托管方", "Host"), "openrouter, routing, 托管", .both),
        row("settings/ai", ("语音转文字", "Speech to text"), ("说话语言", "Spoken language"), "dialect, language, 语种", .both),
        row("settings/ai", ("语音转文字", "Speech to text"), ("更多选项", "More options"), "fallbacks, fallback, backup, offline, advanced, 备用与离线, 备用, 离线, 高级", .both),
        row("settings/ai", ("语音转文字", "Speech to text"), ("太慢或失败时用备用", "Backup when slow or failing"), "backup speech-to-text, fallback, backup, hedge, 备用语音转文字, 备用", .both),
        row("settings/ai", ("语音转文字", "Speech to text"), ("备用服务商", "Backup provider"), "fallback, 备用", .both),
        row("settings/ai", ("语音转文字", "Speech to text"), ("备用模型 ID", "Backup model ID"), "fallback, 备用", .both),
        row("settings/ai", ("语音转文字", "Speech to text"), ("离线时用设备端识别", "Use on-device recognition when offline"), "offline, local, 离线", .macOS),
        row("settings/ai", ("语音转文字", "Speech to text"), ("离线时用本机识别", "Use on-device recognition when offline"), "offline, local, 离线", .windows),
        section("settings/ai", ("文字整理", "Clean-up"), "polish, cleanup, llm, rewrite, 整理, 润色", .both),
        row("settings/ai", ("文字整理", "Clean-up"), ("模型", "Model"), "llm, gpt, provider, llm provider, 模型, 服务商", .both),
        row("settings/ai", ("文字整理", "Clean-up"), ("价格", "Price"), "cost, pricing, 费用", .both),
        row("settings/ai", ("文字整理", "Clean-up"), ("托管方", "Host"), "openrouter, routing, 托管", .both),
        row("settings/ai", ("文字整理", "Clean-up"), ("更多选项", "More options"), "fallbacks, fallback, backup, advanced, 备用与离线, 备用, 高级", .both),
        row("settings/ai", ("文字整理", "Clean-up"), ("太慢或失败时用备用", "Backup when slow or failing"), "backup model, fallback, backup, hedge, 备用模型, 备用", .both),
        row("settings/ai", ("文字整理", "Clean-up"), ("备用服务商", "Backup provider"), "fallback, 备用", .both),
        row("settings/ai", ("文字整理", "Clean-up"), ("备用模型 ID", "Backup model ID"), "fallback, 备用", .both),
        section("settings/ai", ("服务商", "Providers"), "your providers, accounts, set up, base url, address, endpoint, 你的服务商, 已设置, 接口地址", .both),
        row("settings/ai", ("服务商", "Providers"), ("更多服务商", "More providers"), "add a provider, add provider, new provider, on this computer or your own server, local, ollama, on-device, self-hosted, 添加服务商, 添加, 本机, 自建", .both),
        section("settings/ai", ("花费", "Spending"), "cost, money, budget, spend, 费用, 预算", .both),
        row("settings/ai", ("花费", "Spending"), ("每月花费上限", "Monthly spending limit"), "budget, cost, cap, 预算", .both),
        row("settings/ai", ("花费", "Spending"), ("上限", "Limit"), "budget, cap, 预算", .both)
    ]

    /// The settings matching `query` in the UI's `language`, best first, at most `limit`, on `platform`.
    ///
    /// Case-, accent- and width-insensitive. A title matches in `language` (through the translation table, as `L(…)` does)
    /// and in English, so an English word works in any UI language. A query with Chinese, Japanese or Korean in it
    /// matches anywhere in a title; any other at the start of a word. Ranked: a row whose title starts with the query,
    /// then one with a word that does, a section, an extra word, a page; ties in the index's order.
    ///
    /// `modes`: the names of the speaker's own modes (WO-125), each a row of Modes found by its name, after
    /// the index's own entries.
    public static func search(_ query: String, language: AppLanguage, platform: Platform = .macOS,
                              modes: [String] = []) -> [Result] {
        let needle = normalized(query.trimmingCharacters(in: .whitespacesAndNewlines))
        guard !needle.isEmpty else { return [] }
        let anywhere = needle.contains(where: isCJK)
        let all = entries + modeEntries(modes)
        var ranked: [(rank: Int, index: Int)] = []
        for (index, entry) in all.enumerated() where entry.platform == .both || entry.platform == platform {
            if let rank = rank(of: entry, needle: needle, anywhere: anywhere, language: language) {
                ranked.append((rank, index))
            }
        }
        return ranked
            .sorted { $0.rank != $1.rank ? $0.rank < $1.rank : $0.index < $1.index }
            .prefix(limit)
            .map { result(all[$0.index], language: language) }
    }

    /// A row of Modes for each custom mode (WO-125), its title the name as written.
    public static func modeEntries(_ names: [String]) -> [Entry] {
        names.map { name in
            Entry(kind: .row, page: "modes", section: Title("模式", "Modes"), row: Title(verbatim: name), pageTitle: nil,
                  keywords: ["custom mode", "自定义模式"], platform: .both)
        }
    }

    /// The page entry's title for `page` (its raw value).
    public static func pageTitle(_ page: String) -> Title? {
        entries.first { $0.kind == .page && $0.page == page }?.pageTitle
    }

    /// What a place of several pages is called: Settings, whose first page is General; Words is its first page's name.
    public static func placeTitle(_ place: String) -> Title? {
        place == "settings" ? Title("设置", "Settings") : pageTitle(place)
    }

    /// What a result shows as its title where its row's title alone would read the same as another result's (WO-104):
    /// the permission rows, which "mic" found as a second plain "Microphone" beside the Microphone section. By the
    /// entry's `key`; the page keeps the row's own title. The Windows index has the same.
    public static let resultTitles: [String: Title] = [
        "settings/recording/Permissions/Microphone": Title("麦克风权限", "Microphone permission"),
        "settings/recording/Permissions/Accessibility": Title("辅助功能权限", "Accessibility permission"),
        "settings/recording/Permissions/Keyboard & paste": Title("键盘与粘贴权限", "Keyboard & paste permission"),
    ]

    static func result(_ entry: Entry, language: AppLanguage) -> Result {
        let place = SettingsPages.place(of: entry.page)
        let twin = entries.contains {
            $0.kind == .row && $0.page == entry.page && $0.row == entry.row && $0.section != entry.section
        }
        return Result(entry: entry, pageTitle: pageTitle(entry.page)?.text(in: language) ?? entry.page,
                      placeTitle: place == entry.page ? nil : placeTitle(place)?.text(in: language),
                      sectionTitle: entry.section?.text(in: language), rowTitle: entry.row?.text(in: language),
                      shownTitle: resultTitles[entry.key]?.text(in: language), namesSection: entry.kind == .row && twin)
    }

    /// 0 a row's title starts with the query, 1 a word of it does, 2 a section's title matches, 3 an extra word does,
    /// 4 a page's title does; nil no match.
    private static func rank(of entry: Entry, needle: [Unicode.Scalar], anywhere: Bool, language: AppLanguage) -> Int? {
        var best: Int?
        func consider(_ rank: Int) { best = min(best ?? rank, rank) }
        let title: Title?
        switch entry.kind {
        case .page: title = entry.pageTitle
        case .section: title = entry.section
        case .row: title = entry.row
        }
        if let title {
            var texts = [title.text(in: language)]
            if !texts.contains(title.en) { texts.append(title.en) }
            for text in texts {
                guard let match = match(normalized(text), needle, anywhere: anywhere) else { continue }
                switch entry.kind {
                case .row: consider(match)
                case .section: consider(2)
                case .page: consider(4)
                }
            }
        }
        if entry.keywords.contains(where: { match(normalized($0), needle, anywhere: anywhere) != nil }) { consider(3) }
        return best
    }

    /// 0 the text starts with the needle, 1 it has it elsewhere (anywhere, or at the start of a word); nil it doesn't.
    private static func match(_ text: [Unicode.Scalar], _ needle: [Unicode.Scalar], anywhere: Bool) -> Int? {
        guard text.count >= needle.count else { return nil }
        if text.starts(with: needle) { return 0 }
        guard text.count > needle.count else { return nil }
        for start in 1...(text.count - needle.count) where anywhere || !isWordCharacter(text[start - 1]) {
            if text[start..<(start + needle.count)].elementsEqual(needle) { return 1 }
        }
        return nil
    }

    /// Compatibility-decomposed (full-width letters become ASCII, accents come apart), without the accents, in lower case,
    /// and with ’ as the straight apostrophe a keyboard types ("d'écriture", WO-193).
    static func normalized(_ text: String) -> [Unicode.Scalar] {
        text.decomposedStringWithCompatibilityMapping.lowercased().unicodeScalars
            .filter { $0.properties.generalCategory != .nonspacingMark }
            .map { (scalar: Unicode.Scalar) -> Unicode.Scalar in scalar == "\u{2019}" ? "'" : scalar }
    }

    static func isWordCharacter(_ scalar: Unicode.Scalar) -> Bool {
        switch scalar.properties.generalCategory {
        case .uppercaseLetter, .lowercaseLetter, .titlecaseLetter, .modifierLetter, .otherLetter,
             .decimalNumber, .letterNumber, .otherNumber:
            return true
        default:
            return false
        }
    }

    /// Han, kana and Hangul (whole syllables and, decomposed, their letters).
    static func isCJK(_ scalar: Unicode.Scalar) -> Bool {
        switch scalar.value {
        case 0x1100...0x11FF, 0x3040...0x30FF, 0x3130...0x318F, 0x3400...0x4DBF, 0x4E00...0x9FFF, 0xAC00...0xD7AF,
             0xF900...0xFAFF, 0xFF66...0xFF9F:
            return true
        default:
            return false
        }
    }
}
