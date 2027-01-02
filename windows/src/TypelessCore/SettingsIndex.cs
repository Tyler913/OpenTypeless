using System.Globalization;
using System.Text;

namespace TypelessCore;

/// <summary>
/// Every setting the settings window shows under a fixed title, for the navigation pane's search box (WO-22): one entry
/// per page, per section and per row, with the <c>L("中文", "English")</c> pairs the pages show, a few extra words people
/// search by (English and Chinese), and the platforms it's on. Rows whose title is made at run time (the version row,
/// "What's new in …", provider cards, app profiles, snippets, the More shortcuts rows) are found through their section.
/// macos/Sources/TypelessCore/SettingsIndex.swift holds the same entries in the same order.
/// </summary>
/// <remarks>
/// The form <c>scripts/ci/test_settings_index.py</c> reads, one entry per line:
/// <code>
///     Page("&lt;page&gt;", ("&lt;页面&gt;", "&lt;Page&gt;"), "&lt;extra, words&gt;", Platform.&lt;Platform&gt;),
///     Section("&lt;page&gt;", ("&lt;分区&gt;", "&lt;Section&gt;"), "&lt;extra, words&gt;", Platform.&lt;Platform&gt;),
///     Row("&lt;page&gt;", ("&lt;分区&gt;", "&lt;Section&gt;"), ("&lt;行&gt;", "&lt;Row&gt;"), "&lt;extra, words&gt;", Platform.&lt;Platform&gt;),
/// </code>
/// <c>&lt;page&gt;</c> is the page's raw value (<c>settings/general</c>), the platform <c>Both</c>, <c>MacOS</c> or <c>Windows</c>,
/// extra words are separated by ", ", and no title or word holds a straight double quote. The check keeps this list and
/// the macOS one equal, and each section and row pair present as an <c>L(…)</c> call in that platform's pages, so the
/// index can't drift from them.
/// </remarks>
public static class SettingsIndex
{
    public enum Platform { Both, MacOS, Windows }

    public enum Kind { Page, Section, Row }

    /// <summary>A title as the pages write it: its Chinese and English text, the other languages from i18n/strings.json.</summary>
    public sealed record Title(string Zh, string En)
    {
        /// <summary>Shown as written in every language, never through the translation table: a custom mode's name (WO-125).</summary>
        public bool Verbatim { get; init; }

        /// <summary>A title shown as written: <see cref="Verbatim"/>.</summary>
        public static Title AsWritten(string text) => new(text, text) { Verbatim = true };

        /// <summary>The title in <paramref name="language"/>, as <c>L(…)</c> shows it.</summary>
        public string Text(AppLanguage language) => Verbatim ? En : Localization.Localized(Zh, En, language);
    }

    /// <param name="Kind">A page, a section or a row.</param>
    /// <param name="Page">The page's raw value (<c>settings/general</c>).</param>
    /// <param name="SectionTitle">The section a row or section is in; null for a page.</param>
    /// <param name="RowTitle">The row's title; null for a page or a section.</param>
    /// <param name="PageTitle">What a page entry is called (the other entries take their page's title from its page entry).</param>
    /// <param name="Keywords">Extra words people search by.</param>
    /// <param name="Platform">Where it is.</param>
    public sealed record Entry(Kind Kind, string Page, Title? SectionTitle, Title? RowTitle, Title? PageTitle,
                               IReadOnlyList<string> Keywords, Platform Platform)
    {
        /// <summary><c>page</c>, <c>page/Section</c> or <c>page/Section/Row</c>, in English: how the shared test cases name an entry.</summary>
        public string Key => string.Join("/", new[] { Page, SectionTitle?.En, RowTitle?.En }.Where(part => part != null));
    }

    /// <summary>A search result, its titles in the language searched in.</summary>
    /// <param name="Entry">The entry found.</param>
    /// <param name="PageTitle">The page's title.</param>
    /// <param name="SectionTitle">The section's title (null for a page).</param>
    /// <param name="RowTitle">The row's title (null for a page or a section).</param>
    /// <param name="ShownTitle">The title the result shows in place of the row's, where the row's own would read as
    /// another result (<see cref="ResultTitles"/>, WO-104); null for most. The landing still matches the row by its own title.</param>
    /// <param name="PlaceTitle">The title of the place the page is a tab or half of (WO-217); null for a page that is a place of its own.</param>
    /// <param name="NamesSection">Another row of the page has this one's title (Speech to text's Model and Clean-up's): the section tells them apart.</param>
    public sealed record Result(Entry Entry, string PageTitle, string? SectionTitle, string? RowTitle, string? ShownTitle = null,
                                string? PlaceTitle = null, bool NamesSection = false)
    {
        /// <summary>What the result shows as its title: its own (<see cref="ShownTitle"/>), the row's, the section's or the page's.</summary>
        public string Title => ShownTitle ?? RowTitle ?? SectionTitle ?? PageTitle;

        /// <summary>
        /// Where it is, under the title, in two steps at most: "Settings › AI providers" for what's on a tab (WO-217), or
        /// "AI providers › Clean-up" where the section tells two rows apart; "Page › Section" for a row of any other page,
        /// the page for a section, nothing for a page.
        /// </summary>
        public string Path => string.Join(" › ", (Entry.Kind switch
        {
            Kind.Row when PlaceTitle != null && !NamesSection => new string?[] { PlaceTitle, PageTitle },
            Kind.Row => [PageTitle, SectionTitle == PageTitle ? null : SectionTitle],
            Kind.Section => [PlaceTitle, PageTitle],
            _ => [PlaceTitle],
        }).Where(step => step != null));
    }

    private static Entry Page(string page, (string Zh, string En) title, string keywords, Platform platform) =>
        new(Kind.Page, page, null, null, new Title(title.Zh, title.En), Words(keywords), platform);

    private static Entry Section(string page, (string Zh, string En) section, string keywords, Platform platform) =>
        new(Kind.Section, page, new Title(section.Zh, section.En), null, null, Words(keywords), platform);

    private static Entry Row(string page, (string Zh, string En) section, (string Zh, string En) row, string keywords, Platform platform) =>
        new(Kind.Row, page, new Title(section.Zh, section.En), new Title(row.Zh, row.En), null, Words(keywords), platform);

    private static string[] Words(string list) => list.Split(", ", StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The most results a search gives.</summary>
    public const int Limit = 8;

    /// <summary>The entries that name a page, a section or a row, in the pages' order (the sidebar's, then top to bottom).</summary>
    public static readonly IReadOnlyList<Entry> Entries =
    [
        Page("home", ("主页", "Home"), "dashboard, stats, overview, setup, 概览, 统计", Platform.Both),
        Section("home", ("模式", "Modes"), "modes, dictate, translate, edit selection, live preview, 模式", Platform.Both),
        Row("home", ("模式", "Modes"), ("提问", "Ask"), "question, answer, assistant, 问题, 回答", Platform.Both),
        Page("history", ("历史记录", "History"), "past dictations, transcripts, recordings, transcribe files, 记录, 转写文件, 录音", Platform.Both),
        Page("modes", ("模式", "Modes"), "keys & modes, shortcut, shortcuts, keyboard, keys, modes, ask, translate, edit selection, 按键与模式, 快捷键, 按键", Platform.Both),
        Section("modes", ("听写快捷键", "Dictation shortcut"), "hotkey, push to talk, hold, 热键, 按住", Platform.Both),
        Row("modes", ("听写快捷键", "Dictation shortcut"), ("开始听写", "Start dictating"), "record, key, preset, reset, 录制, 按键", Platform.Both),
        Row("modes", ("听写快捷键", "Dictation shortcut"), ("鼠标按键", "Mouse button"), "mouse, side button, thumb button, middle click, logitech, mx master, razer, 鼠标, 侧键, 拇指键, 中键, 罗技, 雷蛇", Platform.Both),
        Section("modes", ("模式", "Modes"), "modes, dictate, ask, translate, edit selection, 模式", Platform.Both),
        Row("modes", ("模式", "Modes"), ("听写", "Dictate"), "dictation, dictation mode, speak, talk, 口述, 说话", Platform.Both),
        Row("modes", ("听写", "Dictate"), ("整理强度", "Clean-up strength"), "strength, clean up with ai, ai clean-up, cleanup, polish, light, standard, polished, before, after, 强度, AI 整理, 整理, 润色, 轻度, 标准, AI 整形, AI 다듬기, Limpieza con IA, Limpeza com IA, Очистка ИИ, Nettoyage par IA, KI-Bereinigung", Platform.Both),
        Row("modes", ("听写", "Dictate"), ("在这里试试", "Try it here"), "try it, try, test, sample, trial, 试一下, 试用, 测试", Platform.Both),
        Row("modes", ("模式", "Modes"), ("提问", "Ask"), "question, answer, assistant, common keys, 问题, 回答", Platform.Both),
        Row("modes", ("模式", "Modes"), ("编辑选中文字", "Edit selection"), "command mode, edit selected text by voice, command, selection, rewrite, 编辑模式, 用语音编辑选中的文字, 编辑", Platform.Both),
        Row("modes", ("编辑选中文字", "Edit selection"), ("切换键", "Switch key"), "modifier, key, command mode, 切换", Platform.Both),
        Row("modes", ("模式", "Modes"), ("翻译", "Translate"), "translation mode, translation, translate, language, 翻译模式, 翻译", Platform.Both),
        Row("modes", ("翻译", "Translate"), ("翻译成", "Translate into"), "target language, 目标语言", Platform.Both),
        Row("modes", ("翻译", "Translate"), ("语言", "Language"), "translation language, 语言", Platform.Both),
        Row("modes", ("翻译", "Translate"), ("切换键", "Switch key"), "modifier, key, translation mode, 切换", Platform.Both),
        Row("modes", ("模式", "Modes"), ("你的模式", "Your modes"), "custom modes, my modes, own modes, instruction, switch mode while speaking, number keys, 自定义模式, 我的模式, 切换模式, 数字键", Platform.Both),
        Row("modes", ("模式", "Modes"), ("新建模式", "New mode"), "add mode, create mode, custom mode, starter, 添加模式, 自定义模式", Platform.Both),
        Section("modes", ("用法", "How it works"), "hold, tap, hands-free, toggle, esc, 免手持, 轻点", Platform.Both),
        Section("modes", ("说完即发送", "Finish and send"), "send, enter, return, submit, 发送, 回车", Platform.Both),
        Row("modes", ("说完即发送", "Finish and send"), ("发送键", "Send key"), "send, enter, submit, 发送", Platform.Both),
        Row("modes", ("说完即发送", "Finish and send"), ("插入后自动回车", "Press Return after inserting"), "enter, press enter, send, 回车", Platform.MacOS),
        Row("modes", ("说完即发送", "Finish and send"), ("插入后自动回车", "Press Enter after inserting"), "return, press return, send, 回车", Platform.Windows),
        Section("modes", ("更多快捷键", "More shortcuts"), "paste last, undo, scratchpad, cancel, hotkey, 粘贴, 撤销", Platform.Both),
        Page("words", ("词汇", "Words"), "vocabulary, vocabulary & style, dictionary, names, terms, snippets, 词汇与风格, 词汇表, 名词, 短语", Platform.Both),
        Section("words", ("词汇表", "Vocabulary"), "dictionary, words, names, terms, jargon, spelling, spell, learned words, replacements, 专有名词, 词汇, 名词, 拼写, 学到的词", Platform.Both),
        Row("words", ("词汇表", "Vocabulary"), ("参考光标附近的文字拼写名字", "Use text around the cursor to spell names"), "context, names, cursor, spelling, 光标, 拼写", Platform.Both),
        Row("words", ("词汇表", "Vocabulary"), ("从我的修改中学习", "Learn from my corrections"), "learn, learned words, corrections, edits, spelling, 学习, 修改, 拼写", Platform.Both),
        Section("words", ("快捷短语", "Snippets"), "text expansion, phrases, templates, 短语", Platform.Both),
        Page("words/you", ("你", "You"), "style, tone, writing, vocabulary & style, 风格, 词汇与风格, 语气", Platform.Both),
        Section("words/you", ("关于我", "About me"), "about me, who i am, 个人信息, 自我介绍", Platform.Both),
        Row("words/you", ("关于我", "About me"), ("你的名字", "Your name"), "name, my name, full name, 名字, 姓名", Platform.Both),
        Row("words/you", ("关于我", "About me"), ("你的落款", "How you sign off"), "signature, sign off, sign-off, signoff, closing, regards, best regards, 签名, 署名, 落款, Signatur, Unterschrift, firma, assinatura, подпись, 서명", Platform.Both),
        Row("words/you", ("关于我", "About me"), ("你的工作", "What you do"), "job, work, occupation, profession, role, 职业, 工作", Platform.Both),
        Section("words/you", ("整理偏好（可选）", "Clean-up preferences (optional)"), "instructions, prompt, tone, 提示词", Platform.Both),
        Section("words/you", ("写作风格", "Writing style"), "tone, style, 风格", Platform.Both),
        Row("words/you", ("写作风格", "Writing style"), ("学习我的写作风格", "Learn my writing style"), "learn my style, learn, style, tone, 学习", Platform.Both),
        Page("apps", ("应用", "Apps"), "app profiles, per app, slack, mail, website, browser, gmail, 应用配置, 网站, 浏览器, 网址", Platform.Both),
        Row("apps", ("应用配置", "App profiles"), ("用 AI 整理文字", "Clean up with AI"), "strength, polish, per app, 强度, 润色", Platform.Both),
        Row("apps", ("应用配置", "App profiles"), ("排版", "Layout"), "format, paragraphs, lists, chat, email, 格式, 分段, 列表", Platform.Both),
        Section("apps", ("推荐设置", "Recommended settings"), "suggested, 推荐", Platform.Both),
        Row("apps", ("推荐设置", "Recommended settings"), ("常用应用的推荐设置", "Recommended settings for common apps"), "suggested, slack, 推荐", Platform.Both),
        Page("settings/general", ("通用", "General"), "settings, preferences, 设置", Platform.Both),
        Section("settings/general", ("偏好", "Preferences"), "preferences, 设置", Platform.Both),
        Row("settings/general", ("偏好", "Preferences"), ("界面语言", "Language"), "language, display language, locale, 语言", Platform.Both),
        Row("settings/general", ("偏好", "Preferences"), ("登录时自动启动", "Open at login"), "startup, launch, login, boot, 开机, 启动", Platform.Both),
        Row("settings/general", ("偏好", "Preferences"), ("自动启动时打开主页", "Show Home when opened at login"), "startup, home, 主页", Platform.Both),
        Row("settings/general", ("偏好", "Preferences"), ("你的打字速度", "Your typing speed"), "wpm, typing, time saved, 打字速度", Platform.Both),
        Section("settings/general", ("设置文件", "Settings file"), "export, import, backup, 导出, 导入", Platform.Both),
        Row("settings/general", ("设置文件", "Settings file"), ("导出或导入设置", "Export or import settings"), "export, import, backup, transfer, 备份", Platform.Both),
        Row("settings/general", ("设置文件", "Settings file"), ("同步文件夹", "Sync folder"), "sync, icloud, onedrive, dropbox, other computer, 同步, 云盘", Platform.Both),
        Section("settings/general", ("更新", "Updates"), "update, version, upgrade, check for updates, check now, 版本, 升级, 检查更新", Platform.Both),
        Row("settings/general", ("更新", "Updates"), ("自动检查更新", "Check automatically"), "auto update, updates, 更新", Platform.Both),
        Row("settings/general", ("更新", "Updates"), ("自动安装更新", "Install automatically"), "auto update, silent, updates, 更新, 静默更新, 自动更新", Platform.Both),
        Section("settings/general", ("链接", "Links"), "url, scheme, automation, opentypeless, 链接", Platform.Both),
        Row("settings/general", ("链接", "Links"), ("允许链接开始听写", "Let links start dictation"), "url, automation, shortcuts app, 链接", Platform.Both),
        Section("settings/general", ("关于与诊断", "About & diagnostics"), "about, log, diagnostics, 关于, 日志", Platform.Both),
        Row("settings/general", ("关于与诊断", "About & diagnostics"), ("诊断信息", "Diagnostics"), "log, bug report, debug, 日志, 诊断", Platform.Both),
        Row("settings/general", ("关于与诊断", "About & diagnostics"), ("项目主页", "Project page"), "github, source code, open source, licence, license, mit, website, 开源, 源代码, 许可证", Platform.Both),
        Row("settings/general", ("关于与诊断", "About & diagnostics"), ("所有版本", "All releases"), "release notes, changelog, what is new, 更新日志, 更新内容", Platform.Both),
        Row("settings/general", ("关于与诊断", "About & diagnostics"), ("报告问题", "Report an issue"), "feedback, bug, bug report, problem, support, help, contact, 反馈, 问题, 帮助", Platform.Both),
        Page("settings/recording", ("录音与文字", "Recording & text"), "recording, insert, paste, permissions, 录音, 插入", Platform.Both),
        Section("settings/recording", ("权限", "Permissions"), "privacy, access, 隐私", Platform.Both),
        Row("settings/recording", ("权限", "Permissions"), ("麦克风", "Microphone"), "mic, permission, 麦克风权限", Platform.Both),
        Row("settings/recording", ("权限", "Permissions"), ("辅助功能", "Accessibility"), "permission, paste, 权限", Platform.MacOS),
        Row("settings/recording", ("权限", "Permissions"), ("键盘与粘贴", "Keyboard & paste"), "accessibility, permission, 权限", Platform.Windows),
        Section("settings/recording", ("插入文字", "Inserting text"), "insert, paste, typing, 粘贴", Platform.Both),
        Row("settings/recording", ("插入文字", "Inserting text"), ("恢复剪贴板", "Restore clipboard"), "clipboard, paste, 剪贴板", Platform.Both),
        Row("settings/recording", ("插入文字", "Inserting text"), ("没有地方输入时存进草稿本", "Save to Scratchpad when there's nowhere to type"), "scratchpad, notes, 草稿", Platform.Both),
        Row("settings/recording", ("插入文字", "Inserting text"), ("贴合前后文", "Fit to surrounding text"), "spacing, capitals, punctuation, 空格, 大小写", Platform.Both),
        Row("settings/recording", ("插入文字", "Inserting text"), ("说“换行”另起一行", "Say “new line” for a line break"), "newline, paragraph, 换行", Platform.Both),
        Section("settings/recording", ("麦克风", "Microphone"), "mic, input, audio, 话筒", Platform.Both),
        Row("settings/recording", ("麦克风", "Microphone"), ("输入设备", "Input device"), "mic, input, device, 设备", Platform.Both),
        Row("settings/recording", ("麦克风", "Microphone"), ("测试麦克风", "Test microphone"), "mic, level, 测试", Platform.Both),
        Row("settings/recording", ("麦克风", "Microphone"), ("预热麦克风", "Keep microphone ready"), "mic, warm, latency, 预热", Platform.Both),
        Section("settings/recording", ("录音时", "While recording"), "recording, 录音", Platform.Both),
        Row("settings/recording", ("录音时", "While recording"), ("提示音", "Sounds"), "beep, chime, sound effects, 声音", Platform.Both),
        Row("settings/recording", ("录音时", "While recording"), ("其他声音", "Other audio"), "mute, silence, music, lower, duck, volume, pause, 静音, 音量, 暂停", Platform.Both),
        Row("settings/recording", ("录音时", "While recording"), ("实时预览", "Live preview"), "preview, live text, capsule, beta, words as you speak, 预览", Platform.Both),
        Row("settings/recording", ("录音时", "While recording"), ("录音条位置", "Capsule position"), "hud, overlay, position, 位置", Platform.Both),
        Row("settings/recording", ("录音时", "While recording"), ("停顿后结束免手持录音", "End hands-free after a pause"), "auto stop, silence, stop talking, hands free, 自动结束, 停顿", Platform.Both),
        Row("settings/recording", ("录音时", "While recording"), ("单次最长录音", "Maximum recording"), "limit, length, duration, 时长", Platform.Both),
        Page("settings/ai", ("AI 服务商", "AI providers"), "providers, models, api key, key, openai, groq, openrouter, account, model, llm, 服务商, 模型, 密钥", Platform.Both),
        Section("settings/ai", ("语音转文字", "Speech to text"), "stt, transcription, whisper, recognition, 转写, 识别", Platform.Both),
        Row("settings/ai", ("语音转文字", "Speech to text"), ("在哪里转写", "Where it runs"), "engine, on-device, offline, local, online, 转写方式, 设备端, 本机, 离线, 在线", Platform.Both),
        Row("settings/ai", ("语音转文字", "Speech to text"), ("模型", "Model"), "whisper, stt model, provider, stt provider, 模型, 服务商", Platform.Both),
        Row("settings/ai", ("语音转文字", "Speech to text"), ("语音模型", "Speech model"), "download, on-device, offline, 下载", Platform.Both),
        Row("settings/ai", ("语音转文字", "Speech to text"), ("价格", "Price"), "cost, pricing, 费用", Platform.Both),
        Row("settings/ai", ("语音转文字", "Speech to text"), ("托管方", "Host"), "openrouter, routing, 托管", Platform.Both),
        Row("settings/ai", ("语音转文字", "Speech to text"), ("说话语言", "Spoken language"), "dialect, language, 语种", Platform.Both),
        Row("settings/ai", ("语音转文字", "Speech to text"), ("更多选项", "More options"), "fallbacks, fallback, backup, offline, advanced, 备用与离线, 备用, 离线, 高级", Platform.Both),
        Row("settings/ai", ("语音转文字", "Speech to text"), ("太慢或失败时用备用", "Backup when slow or failing"), "backup speech-to-text, fallback, backup, hedge, 备用语音转文字, 备用", Platform.Both),
        Row("settings/ai", ("语音转文字", "Speech to text"), ("备用服务商", "Backup provider"), "fallback, 备用", Platform.Both),
        Row("settings/ai", ("语音转文字", "Speech to text"), ("备用模型 ID", "Backup model ID"), "fallback, 备用", Platform.Both),
        Row("settings/ai", ("语音转文字", "Speech to text"), ("离线时用设备端识别", "Use on-device recognition when offline"), "offline, local, 离线", Platform.MacOS),
        Row("settings/ai", ("语音转文字", "Speech to text"), ("离线时用本机识别", "Use on-device recognition when offline"), "offline, local, 离线", Platform.Windows),
        Section("settings/ai", ("文字整理", "Clean-up"), "polish, cleanup, llm, rewrite, 整理, 润色", Platform.Both),
        Row("settings/ai", ("文字整理", "Clean-up"), ("模型", "Model"), "llm, gpt, provider, llm provider, 模型, 服务商", Platform.Both),
        Row("settings/ai", ("文字整理", "Clean-up"), ("价格", "Price"), "cost, pricing, 费用", Platform.Both),
        Row("settings/ai", ("文字整理", "Clean-up"), ("托管方", "Host"), "openrouter, routing, 托管", Platform.Both),
        Row("settings/ai", ("文字整理", "Clean-up"), ("更多选项", "More options"), "fallbacks, fallback, backup, advanced, 备用与离线, 备用, 高级", Platform.Both),
        Row("settings/ai", ("文字整理", "Clean-up"), ("太慢或失败时用备用", "Backup when slow or failing"), "backup model, fallback, backup, hedge, 备用模型, 备用", Platform.Both),
        Row("settings/ai", ("文字整理", "Clean-up"), ("备用服务商", "Backup provider"), "fallback, 备用", Platform.Both),
        Row("settings/ai", ("文字整理", "Clean-up"), ("备用模型 ID", "Backup model ID"), "fallback, 备用", Platform.Both),
        Section("settings/ai", ("服务商", "Providers"), "your providers, accounts, set up, base url, address, endpoint, 你的服务商, 已设置, 接口地址", Platform.Both),
        Row("settings/ai", ("服务商", "Providers"), ("更多服务商", "More providers"), "add a provider, add provider, new provider, on this computer or your own server, local, ollama, on-device, self-hosted, 添加服务商, 添加, 本机, 自建", Platform.Both),
        Section("settings/ai", ("花费", "Spending"), "cost, money, budget, spend, 费用, 预算", Platform.Both),
        Row("settings/ai", ("花费", "Spending"), ("每月花费上限", "Monthly spending limit"), "budget, cost, cap, 预算", Platform.Both),
        Row("settings/ai", ("花费", "Spending"), ("上限", "Limit"), "budget, cap, 预算", Platform.Both),
    ];

    /// <summary>
    /// The settings matching <paramref name="query"/> in the UI's <paramref name="language"/>, best first, at most
    /// <see cref="Limit"/>, on <paramref name="platform"/>.
    /// </summary>
    /// <remarks>
    /// Case-, accent- and width-insensitive. A title matches in <paramref name="language"/> (through the translation table,
    /// as <c>L(…)</c> does) and in English, so an English word works in any UI language. A query with Chinese, Japanese or
    /// Korean in it matches anywhere in a title; any other at the start of a word. Ranked: a row whose title starts with
    /// the query, then one with a word that does, a section, an extra word, a page; ties in the index's order.
    /// </remarks>
    /// <param name="modes">
    /// The names of the speaker's own modes (WO-125), each a row of Modes found by its name, after the
    /// index's own entries.
    /// </param>
    public static List<Result> Search(string query, AppLanguage language, Platform platform = Platform.Windows,
                                      IReadOnlyList<string>? modes = null)
    {
        var needle = Normalized(query.Trim());
        if (needle.Length == 0) return [];
        var anywhere = needle.Any(IsCjk);
        var all = Entries.Concat(ModeEntries(modes ?? [])).ToList();
        var ranked = new List<(int Rank, int Index)>();
        for (var index = 0; index < all.Count; index++)
        {
            var entry = all[index];
            if (entry.Platform != Platform.Both && entry.Platform != platform) continue;
            if (Rank(entry, needle, anywhere, language) is { } rank) ranked.Add((rank, index));
        }
        return ranked
            .OrderBy(r => r.Rank).ThenBy(r => r.Index)
            .Take(Limit)
            .Select(r => ResultFor(all[r.Index], language))
            .ToList();
    }

    /// <summary>A row of Modes for each custom mode (WO-125), its title the name as written.</summary>
    public static List<Entry> ModeEntries(IEnumerable<string> names) =>
        names.Select(name => new Entry(Kind.Row, "modes", new Title("模式", "Modes"), Title.AsWritten(name), null,
                                       ["custom mode", "自定义模式"], Platform.Both)).ToList();

    /// <summary>The page entry's title for <paramref name="page"/> (its raw value).</summary>
    public static Title? PageTitleOf(string page) =>
        Entries.FirstOrDefault(e => e.Kind == Kind.Page && e.Page == page)?.PageTitle;

    /// <summary>What a place of several pages is called: Settings, whose first page is General; Words is its first page's name.</summary>
    public static Title? PlaceTitleOf(string place) => place == "settings" ? new Title("设置", "Settings") : PageTitleOf(place);

    /// <summary>
    /// What a result shows as its title where its row's title alone would read the same as another result's (WO-104): the
    /// permission rows, which "mic" found as a second plain "Microphone" beside the Microphone section. By the entry's
    /// <see cref="Entry.Key"/>; the page keeps the row's own title. The macOS index has the same.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, Title> ResultTitles = new Dictionary<string, Title>
    {
        ["settings/recording/Permissions/Microphone"] = new Title("麦克风权限", "Microphone permission"),
        ["settings/recording/Permissions/Accessibility"] = new Title("辅助功能权限", "Accessibility permission"),
        ["settings/recording/Permissions/Keyboard & paste"] = new Title("键盘与粘贴权限", "Keyboard & paste permission"),
    };

    internal static Result ResultFor(Entry entry, AppLanguage language) =>
        new(entry, PageTitleOf(entry.Page)?.Text(language) ?? entry.Page, entry.SectionTitle?.Text(language), entry.RowTitle?.Text(language),
            ResultTitles.TryGetValue(entry.Key, out var shown) ? shown.Text(language) : null,
            SettingsPages.PlaceOf(entry.Page) is var place && place != entry.Page ? PlaceTitleOf(place)?.Text(language) : null,
            entry.Kind == Kind.Row && Entries.Any(e => e.Kind == Kind.Row && e.Page == entry.Page && e.RowTitle == entry.RowTitle
                                                       && e.SectionTitle != entry.SectionTitle));

    /// <summary>0 a row's title starts with the query, 1 a word of it does, 2 a section's title matches, 3 an extra word does, 4 a page's title does; null no match.</summary>
    private static int? Rank(Entry entry, string needle, bool anywhere, AppLanguage language)
    {
        int? best = null;
        void Consider(int rank) => best = Math.Min(best ?? rank, rank);
        var title = entry.Kind switch
        {
            Kind.Page => entry.PageTitle,
            Kind.Section => entry.SectionTitle,
            _ => entry.RowTitle,
        };
        if (title != null)
        {
            var texts = new List<string> { title.Text(language) };
            if (!texts.Contains(title.En)) texts.Add(title.En);
            foreach (var text in texts)
            {
                if (Match(Normalized(text), needle, anywhere) is not { } match) continue;
                Consider(entry.Kind switch
                {
                    Kind.Row => match,
                    Kind.Section => 2,
                    _ => 4,
                });
            }
        }
        if (entry.Keywords.Any(word => Match(Normalized(word), needle, anywhere) != null)) Consider(3);
        return best;
    }

    /// <summary>0 the text starts with the needle, 1 it has it elsewhere (anywhere, or at the start of a word); null it doesn't.</summary>
    private static int? Match(string text, string needle, bool anywhere)
    {
        if (text.Length < needle.Length) return null;
        if (text.StartsWith(needle, StringComparison.Ordinal)) return 0;
        for (var start = 1; start <= text.Length - needle.Length; start++)
        {
            if (!anywhere && IsWordCharacter(text[start - 1])) continue;
            if (string.CompareOrdinal(text, start, needle, 0, needle.Length) == 0) return 1;
        }
        return null;
    }

    /// <summary>Compatibility-decomposed (full-width letters become ASCII, accents come apart), without the accents, in lower case,
    /// and with ’ as the straight apostrophe a keyboard types ("d'écriture", WO-193).</summary>
    internal static string Normalized(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormKD).ToLowerInvariant();
        var kept = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) kept.Append(c == '\u2019' ? '\'' : c);
        }
        return kept.ToString();
    }

    internal static bool IsWordCharacter(char c) => CharUnicodeInfo.GetUnicodeCategory(c) is
        UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
        or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter
        or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber;

    /// <summary>Han, kana and Hangul (whole syllables and, decomposed, their letters).</summary>
    internal static bool IsCjk(char c) => c is (>= '\u1100' and <= '\u11FF') or (>= '\u3040' and <= '\u30FF')
        or (>= '\u3130' and <= '\u318F') or (>= '\u3400' and <= '\u4DBF') or (>= '\u4E00' and <= '\u9FFF')
        or (>= '\uAC00' and <= '\uD7AF') or (>= '\uF900' and <= '\uFAFF') or (>= '\uFF66' and <= '\uFF9F');
}
