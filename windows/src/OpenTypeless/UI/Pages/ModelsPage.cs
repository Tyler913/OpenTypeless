// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The models, AI providers' stage and its two steps (4.0, WO-218), as macOS draws them. The page's own body is the stage
/// (<see cref="PipelineStage"/>: the two steps as rows, each with its model and Change) and over it the keys the steps miss
/// (<see cref="MissingKeysBanner"/>, WO-181). The page that holds it lays out the sections: <see cref="Speech"/> beside
/// <see cref="CleanUp"/>, each with the step's few everyday settings and everything else (hosts, prices, offline recognition)
/// folded under its More options, and <see cref="Spending"/>.
/// </summary>
public sealed class ModelsPage : PageBase
{
    private static readonly HashSet<string> StructuralProperties =
        [nameof(AppSettings.SpeechEngine), nameof(AppSettings.SttProvider), nameof(AppSettings.PolishProvider), nameof(AppSettings.PolishEnabled),
         nameof(AppSettings.PolishStrength),
         nameof(AppSettings.PolishBackupEnabled), nameof(AppSettings.PolishBackupProvider), "ApiKeys", "BaseUrls",
         nameof(AppSettings.SttBackupEnabled), nameof(AppSettings.SttBackupProvider), nameof(AppSettings.SpendLimitEnabled),
         nameof(AppSettings.OnDeviceWhenOffline)];

    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SettingsWindow _window;
    private readonly SessionController _controller;
    /// <summary>Each step's Change (round 11, round 9b's chip), which opens the provider, the models and a field for any ID.</summary>
    private readonly ModelChip _sttChip;
    private readonly ModelChip _chatChip;
    private readonly ModelField _sttBackupField = new(speech: true);
    private string? _sttKey, _chatKey, _backupKey, _sttBackupKey;
    /// <summary>Clean-up's backup, on its row (4.0): the model, or that there's none, and the picker that has both.</summary>
    private readonly ModelChip _backupChip;
    /// <summary>The two models on the stage.</summary>
    private readonly ModelCard _sttCard, _chatCard;
    /// <summary>The rows the backups are chosen in; the chip and the field are taken out of them before a new render.</summary>
    private CardRow? _backupRow, _sttBackupRow;
    private readonly PriceEditor _sttPrice = new(speech: true);
    private readonly PriceEditor _chatPrice = new(speech: false);
    private readonly PriceEditor _backupPrice = new(speech: false);
    private readonly PriceEditor _sttBackupPrice = new(speech: true);
    private readonly HostPicker _sttHost = new(speech: true, folded: true);
    private readonly HostPicker _chatHost = new(speech: false, folded: true);
    private readonly HostPicker _backupHost = new(speech: false, folded: true);
    /// <summary>The on-device model's row (while on-device is chosen), its progress bar while it downloads, and the state it shows.</summary>
    private CardRow? _modelRow;
    private ProgressBar? _modelBar;
    private Type? _modelShown;
    /// <summary>
    /// Speech to text's and clean-up's More options, each folded under one row, and whether each is open: closed when the
    /// page opens, what they hold said in the summary instead, until the chevron, the backup's switch or a landing on a
    /// row inside opens it.
    /// </summary>
    private FoldGroup? _sttMore, _polishMore;
    private bool? _sttMoreOpen, _polishMoreOpen;
    /// <summary>Above the steps, the keys they miss, each pasted there (WO-181); no room of its own while there are none.</summary>
    private readonly MissingKeysBanner _missingKeys = new();

    /// <summary>The sections, each in a holder that keeps its place in the page's columns while its content is drawn again.</summary>
    internal ContentControl Speech { get; } = Holder();
    internal ContentControl CleanUp { get; } = Holder();
    internal ContentControl Spending { get; } = Holder();

    private static ContentControl Holder() => new() { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Stretch };

    /// <summary>Spending's rows, which follow the usage without the section being drawn again (its limit may be being typed).</summary>
    private CardRow? _monthRow, _pricesRow;
    private TextBlock? _monthFigure;
    private ProgressBar? _monthBar;

    public ModelsPage(SettingsWindow window, SessionController controller) : base(SettingsPage.AI, embedded: true)
    {
        _window = window;
        _controller = controller;
        _sttChip = new ModelChip(ProviderIdExtensions.All.Where(p => p.SupportsStt()), id => _settings.SelectSttProvider(id), speech: true);
        _chatChip = new ModelChip(ProviderIdExtensions.All.Where(p => p.SupportsChat()), id =>
        {
            _settings.SelectPolishProvider(id);
            _controller.RefreshModelInfo();
        });
        _backupChip = new ModelChip(ProviderIdExtensions.All.Where(p => p.SupportsChat()), id =>
        {
            _settings.SelectPolishBackupProvider(id);
            _settings.PolishBackupEnabled = true;
            _controller.RefreshModelInfo();
        }, none: () =>
        {
            _settings.PolishBackupEnabled = false;
            _controller.RefreshModelInfo();
        });
        _sttCard = new ModelCard(_sttChip);
        _chatCard = new ModelCard(_chatChip);
        _sttChip.ModelChosen = text =>
        {
            _settings.SttModel = text;
            ShowModels();
            ShowSpeechHelp();
            ShowSummaries();
            _sttPrice.Show(_settings.SttProvider, text);
            _sttHost.Show(_settings.SttProvider, text);
        };
        _chatChip.ModelChosen = text =>
        {
            _settings.PolishModel = text;
            ShowModels();
            _chatPrice.Show(_settings.PolishProvider, text);
            _chatHost.Show(_settings.PolishProvider, text);
            ShowSummaries();
            _controller.RefreshModelInfo();
        };
        _sttBackupField.TextChanged = text =>
        {
            _settings.SttBackupModel = text;
            _sttBackupPrice.Show(_settings.SttBackupProvider, text);
            ShowSummaries();
        };
        _backupChip.ModelChosen = text =>
        {
            _settings.PolishBackupModel = text;
            // One chosen while there was none: it's used from now on.
            _settings.PolishBackupEnabled = true;
            _backupPrice.Show(_settings.PolishBackupProvider, text);
            _backupHost.Show(_settings.PolishBackupProvider, text);
            ShowSummaries();
            _controller.RefreshModelInfo();
        };
        // The model's host and its price are in clean-up's More options summary.
        _chatHost.Changed = ShowSummaries;
        _chatPrice.Changed = ShowSummaries;
        _sttPrice.Changed = ShowSummaries;
        _settings.PropertyChanged += OnSettingsChanged;
        PriceStore.Shared.Changed += OnPricesChanged;
        SpeechModel.Shared.Store.Changed += OnModelChanged;
        UsageStore.Shared.Changed += OnUsageChanged;
        Body.Children.Add(_missingKeys);
        Body.Children.Add(new PipelineStage(_sttCard, _chatCard));
        Render();
        PriceStore.Shared.RefreshIfStale();
    }

    protected override void OnClosed()
    {
        _settings.PropertyChanged -= OnSettingsChanged;
        PriceStore.Shared.Changed -= OnPricesChanged;
        SpeechModel.Shared.Store.Changed -= OnModelChanged;
        UsageStore.Shared.Changed -= OnUsageChanged;
    }

    /// <summary>The usage changed (from any thread): the month's figure follows.</summary>
    private void OnUsageChanged() => DispatcherQueue.TryEnqueue(ShowSpending);

    private void OnModelChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        ShowModel();
        ShowSummaries();
    });

    private void OnPricesChanged() => DispatcherQueue.TryEnqueue(ShowPrices);

    private void ShowPrices()
    {
        ShowSummaries();
        _sttPrice.Show(_settings.SttProvider, _settings.SttModel);
        _chatPrice.Show(_settings.PolishProvider, _settings.PolishModel);
        _backupPrice.Show(_settings.PolishBackupProvider, _settings.PolishBackupModel);
        _sttBackupPrice.Show(_settings.SttBackupProvider, _settings.SttBackupModel);
    }

    /// <summary>A Price row, inside a step's More options.</summary>
    private static CardRow PriceRow(PriceEditor editor)
    {
        var row = new CardRow { Title = L("价格", "Price"), Trailing = editor };
        editor.Row = row;
        return row;
    }

    private string VocabularyHintNote() => VocabularyHints.StyleFor(_settings.SttProvider, _settings.SttModel) != null
        ? L("词汇表会作为拼写提示发给这个模型", "The vocabulary goes to this model as spelling hints")
        : L("这个模型不接收词汇提示，词汇表只用于文字整理", "This model takes no vocabulary hints; your vocabulary is used in clean-up only");

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not { } name) return;
        if (StructuralProperties.Contains(name)) DispatcherQueue.TryEnqueue(Render);
        else if (name == nameof(AppSettings.MonthlySpendLimit)) DispatcherQueue.TryEnqueue(ShowSpending);
    }

    private static string SpeechTitle => L("语音转文字", "Speech to text");
    internal static string CleanUpTitle => L("文字整理", "Clean-up");
    internal static string ModelTitle => L("模型", "Model");
    /// <summary>Speech to text's row that says where it runs: with a provider online, or on this PC.</summary>
    internal static string WhereTitle => L("在哪里转写", "Where it runs");
    private static string MoreTitle => L("更多选项", "More options");
    private static string BackupTitle => L("太慢或失败时用备用", "Backup when slow or failing");

    /// <summary>The rows inside each More options, by title: a landing on one of them opens its fold first.</summary>
    private static string[] SttMoreRows =>
        [L("托管方", "Host"), L("价格", "Price"), BackupTitle, L("备用服务商", "Backup provider"), L("备用模型 ID", "Backup model ID"),
         L("离线时用本机识别", "Use on-device recognition when offline"), L("语音模型", "Speech model")];

    private static string[] PolishMoreRows => [L("托管方", "Host"), L("价格", "Price")];

    /// <summary>A landing on a provider whose key a step misses (a Fix): the banner's field for it takes the focus.</summary>
    internal bool LandOnMissingKey(string section) => _missingKeys.LandOn(section);

    /// <summary>
    /// A landing on what isn't a row of its section's card (4.0): a step's Model, whose card on the stage lights and whose
    /// Change takes the focus. False for everything else.
    /// </summary>
    internal bool LandOnModel(string section, string? row, bool hold)
    {
        if (row != ModelTitle || (section != SpeechTitle && section != CleanUpTitle)) return false;
        var (card, chip) = section == SpeechTitle ? (_sttCard, _sttChip) : (_chatCard, _chatChip);
        card.Land(hold);
        if (!UISnapshots.Active && !chip.FocusButton()) Announce(this, $"{section}, {row}");
        Centre(card);
        return true;
    }

    /// <summary>
    /// The rows of 3.x that are parts of another now, by the row that has them: clean-up's backup provider and model are in the
    /// backup's picker, the limit's amount beside its switch.
    /// </summary>
    internal static string? RowNow(string section, string? row) =>
        section == CleanUpTitle && (row == L("备用服务商", "Backup provider") || row == L("备用模型 ID", "Backup model ID")) ? BackupTitle
        : section == SpendingTitle && row == L("上限", "Limit") ? LimitTitle
        : row;

    protected override bool RevealForLanding(string section, string? row)
    {
        if (row == null) return false;
        var group = section == SpeechTitle && SttMoreRows.Contains(row) ? _sttMore
            : section == CleanUpTitle && PolishMoreRows.Contains(row) ? _polishMore
            : null;
        if (group is not { IsOpen: false }) return false;
        group.IsOpen = true;
        return true;
    }

    /// <summary>
    /// What each More options says while it's closed: speech to text's backup and offline recognition; who hosts the clean-up's
    /// model and what it costs. A model that costs but has no price here says so, since its spend isn't counted.
    /// </summary>
    private void ShowSummaries()
    {
        if (_sttMore != null)
        {
            var parts = new List<string>
            {
                _settings.SttBackupEnabled
                    ? L($"备用：{ShortName(_settings.SttBackupModel, _settings.SttBackupProvider)}",
                        $"Backup: {ShortName(_settings.SttBackupModel, _settings.SttBackupProvider)}")
                    : L("无备用", "No backup"),
            };
            if (_settings.OnDeviceWhenOffline)
            {
                parts.Add(SpeechModel.Shared.Store.State is ModelState.Ready
                    ? L("离线时用本机识别", "On-device when offline")
                    : L("离线识别需下载语音模型", "Offline needs the speech model"));
            }
            var noPrice = HasNoPrice(_settings.SttProvider, _settings.SttModel);
            if (noPrice) parts.Add(NoPrice);
            var line = string.Join(TypelessCore.ListLine.ItemSeparator, parts);
            // 4.4: under the title only when it warns (the offline model to download, a missing price); else the tooltip.
            var warns = noPrice || (_settings.OnDeviceWhenOffline && SpeechModel.Shared.Store.State is not ModelState.Ready);
            _sttMore.Summary = warns ? TypelessCore.ListLine.WrappingBetweenItems(line) : null;
            _sttMore.Tip = warns ? null : line;
        }
        if (_polishMore != null)
        {
            // 4.4: "In $0.25, out $1.50 per 1M tokens (Automatic host)", as macOS says it.
            var host = _settings.PolishProvider != ProviderId.OpenRouter ? null
                : _settings.OpenRouterHost(_settings.PolishModel.Trim()) is { } named
                    ? L($"托管方：{named}", $"Host: {named}")
                    : L("自动选择托管方", "Automatic host");
            var price = PriceEditor.Line(_settings.PolishProvider, _settings.PolishModel, speech: false)
                ?? (HasNoPrice(_settings.PolishProvider, _settings.PolishModel) ? NoPrice : null);
            var summary = price is null ? host : host is null ? price : price + L("（", " (") + host + L("）", ")");
            // 4.4: under the title only when the price is missing; else the tooltip.
            var warns = price is null || price == NoPrice;
            _polishMore.Summary = summary is null || !warns ? null : TypelessCore.ListLine.WrappingBetweenItems(summary);
            _polishMore.Tip = warns ? null : summary;
        }
    }

    private static string NoPrice => L("没有填价格", "No price set");

    /// <summary>Whether a model that's paid for has no price the app knows: another provider's than OpenRouter, not on this PC, none entered.</summary>
    private bool HasNoPrice(ProviderId provider, string model) =>
        provider != ProviderId.OpenRouter && provider.Group() != ProviderGroup.Local && model.Trim().Length > 0
        && _settings.CustomPrice(provider, model.Trim()) is not ({ PerMinute: not null } or { InputPerMillion: not null } or { OutputPerMillion: not null });

    /// <summary>The two models on the stage as they are now.</summary>
    private void ShowModels()
    {
        _sttChip.Show(_settings.SttProvider, _settings.SttModel);
        _chatChip.Show(_settings.PolishProvider, _settings.PolishModel);
        if (_settings.SpeechEngine == SpeechEngine.OnDevice)
        {
            _sttCard.Show(SpeechTitle, L("本机", "On-device"), "", changes: false);
        }
        else
        {
            _sttCard.Show(SpeechTitle, ShortName(_settings.SttModel, _settings.SttProvider), _settings.SttProvider.DisplayName(), _settings.SttModel,
                          missingKey: !_settings.IsConfigured(_settings.SttProvider));
        }
        // The model stays in view while clean-up is off (keeping its value), and says so beside its name.
        var off = !_settings.PolishEnabled;
        _chatCard.Show(CleanUpTitle, ShortName(_settings.PolishModel, _settings.PolishProvider),
                       off ? PolishStrength.Off.DisplayName() : _settings.PolishProvider.DisplayName(), _settings.PolishModel,
                       missingKey: !off && !_settings.IsConfigured(_settings.PolishProvider));
    }

    private void Render()
    {
        _missingKeys.Refresh();
        // The chips and fields survive re-renders (they keep focus and caret, and a chip its picker); release them from
        // their old rows first.
        foreach (var row in new[] { _backupRow, _sttBackupRow })
        {
            if (row != null) row.Trailing = null;
        }
        _backupRow = null;
        _sttBackupRow = null;
        foreach (var editor in new[] { _sttPrice, _chatPrice, _backupPrice, _sttBackupPrice })
        {
            if (editor.Row != null) editor.Row.Trailing = null;
            editor.Row = null;
            editor.ModelRow = null;
        }
        foreach (var picker in new[] { _sttHost, _chatHost, _backupHost }) picker.Detach();
        _sttMore = null;
        _polishMore = null;
        _backupChip.Show(_settings.PolishBackupProvider, _settings.PolishBackupModel, off: !_settings.PolishBackupEnabled);
        _sttBackupField.Text = _settings.SttBackupModel;
        ShowModels();

        Speech.Content = SpeechSection();
        CleanUp.Content = CleanUpSection();
        Spending.Content = SpendingSection();

        ShowPrices();
        ShowSpending();
        _sttHost.Show(_settings.SttProvider, _settings.SttModel);
        if (_settings.PolishEnabled) _chatHost.Show(_settings.PolishProvider, _settings.PolishModel);
        if (_settings.PolishEnabled) _backupHost.Show(_settings.PolishBackupProvider, _settings.PolishBackupModel);
        LoadModelsIfNeeded();
    }

    private CardSection? _speechSection;

    /// <summary>Speech to text's "?": how it transcribes, and whether the model on the stage takes the vocabulary.</summary>
    private void ShowSpeechHelp()
    {
        if (_speechSection is not { } section) return;
        section.Help = L("长语音会在停顿处自动切成 ≤28 秒的片段，边录边转，每片失败会自动重试。",
                         "Long recordings are split at pauses into ≤28 s segments that are transcribed while you talk, each retried on failure.")
                       + (_settings.SpeechEngine == SpeechEngine.OnDevice ? "" : "\n\n" + VocabularyHintNote());
    }

    private CardSection SpeechSection()
    {
        var stt = new CardSection
        {
            Title = SpeechTitle,
        };
        // On-device recognition is an engine beside the providers: no key, no model ID, price or backup.
        var onDevice = _settings.SpeechEngine == SpeechEngine.OnDevice;
        _speechSection = stt;
        ShowSpeechHelp();
        _modelRow = null;
        _modelBar = null;
        _modelShown = null;
        // Where speech becomes text (WO-181; "Engine" before) as the sheet's pop-up (round 11 §2), as macOS draws it.
        var engine = new ComboBox { MinWidth = 0 };
        engine.Items.Add(L("在线服务商", "Online"));
        engine.Items.Add(L("这台电脑", "On this PC"));
        engine.SelectedIndex = onDevice ? 1 : 0;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(engine, WhereTitle);
        engine.SelectionChanged += (_, _) =>
        {
            if (engine.SelectedIndex == 1)
            {
                _settings.SpeechEngine = SpeechEngine.OnDevice;
                return;
            }
            _settings.SpeechEngine = SpeechEngine.Provider;
            // The model's memory is freed until on-device is chosen again.
            _ = SpeechModel.Shared.Transcriber.Unload();
        };
        stt.Body.Add(new CardRow
        {
            Glyph = Glyphs.Speech, Title = WhereTitle,
            Help = L("在这台电脑上识别中文、英语、日语、韩语和粤语：不需要 API Key，录音不会离开电脑。文字整理仍然用下面的服务商；没有配置的话，文字按原话插入。",
                     "Recognises Chinese, English, Japanese, Korean and Cantonese on this PC: no API key, and your recordings never leave it. Clean-up still uses the provider below; without one, your words go in as spoken."),
            Trailing = engine,
        });
        if (onDevice)
        {
            _modelRow = new CardRow
            {
                Glyph = Glyphs.Download, Title = L("语音模型", "Speech model"),
                Help = L("第一次使用前从 Hugging Face 下载一次，校验后保存在这台电脑上，随时可以移除。模型：SenseVoice Small（FunAudioLLM / 阿里巴巴，FunASR 模型许可）。",
                         "Downloaded once from Hugging Face, checked and kept on this PC; remove it any time. Model: SenseVoice Small by FunAudioLLM (Alibaba), FunASR Model License."),
            };
            ShowModel();
            stt.Body.Add(_modelRow);
        }
        var language = new ComboBox { MinWidth = 0 };
        (string Code, string Name)[] languages =
        [
            ("", L("自动检测", "Auto-detect")),
            .. Localization.Supported.Select(l => (l.RawValue(), l == AppLanguage.Zh ? "中文" : l.NativeName())),
        ];
        foreach (var (_, name) in languages) language.Items.Add(name);
        language.SelectedIndex = Math.Max(0, Array.FindIndex(languages, l => l.Code == _settings.SttLanguage));
        var languageRow = new CardRow
        {
            Glyph = Glyphs.Translate, Title = L("说话语言", "Spoken language"),
            Help = L("固定语言可以提高准确率；中英混说请选自动", "Fixing it can help accuracy; use Auto for mixed speech"),
            Trailing = language,
        };
        // Said here already, not only when a dictation fails: the on-device model knows five languages.
        void NoteLanguage() => languageRow.Subtitle = onDevice && OnDeviceLanguages.ModelLanguage(_settings.SttLanguage) == null
            ? L("本机识别不支持这种语言。", "On-device recognition doesn't support this language.")
            : null;
        NoteLanguage();
        language.SelectionChanged += (_, _) =>
        {
            _settings.SttLanguage = languages[Math.Max(0, language.SelectedIndex)].Code;
            NoteLanguage();
        };
        stt.Body.Add(languageRow);
        if (!onDevice) stt.Body.Add(SttMore());
        return stt;
    }

    /// <summary>
    /// Speech to text's More options, folded under one row: OpenRouter's host (or the price to enter for another
    /// provider), the backup asked when a segment is slow or fails, and on-device recognition standing in while the
    /// network is down (see OfflineFallback), with the model's own row (Download, its progress, Remove) while that's on.
    /// </summary>
    private FoldGroup SttMore()
    {
        var group = new FoldGroup(new CardRow
        {
            Glyph = Glyphs.Settings, Title = MoreTitle,
            Help = L("请求太慢或失败时，同时请求备用服务商；断网时，在本机识别。", "A backup provider for when a request is slow or fails, and on-device recognition while the network is down."),
        });
        if (_settings.SttProvider == ProviderId.OpenRouter) _sttHost.AddTo(group);
        else group.Add(PriceRow(_sttPrice));
        var sttBackup = new ToggleSwitch { IsOn = _settings.SttBackupEnabled, OnContent = "", OffContent = "", MinWidth = 0 };
        sttBackup.Toggled += (_, _) =>
        {
            // Turning the backup on keeps the fold open, to show what it will use.
            if (sttBackup.IsOn) _sttMoreOpen = true;
            _settings.SttBackupEnabled = sttBackup.IsOn;
        };
        group.Add(new CardRow
        {
            Title = BackupTitle,
            Help = L("某一段比平时慢很多（按音频长度和最近的速度估算）或者失败时，同时请求备用服务商，用先返回的那个",
                     "If a segment takes much longer than usual (judged by its length and recent speed) or fails, the backup is asked too and the first answer wins"),
            Trailing = sttBackup,
        });
        if (_settings.SttBackupEnabled)
        {
            group.Add(new CardRow
            {
                Title = L("备用服务商", "Backup provider"),
                Trailing = ProviderPicker(_settings.SttBackupProvider, ProviderIdExtensions.All.Where(p => p.SupportsStt()), _settings.SelectSttBackupProvider),
            });
            _sttBackupRow = new CardRow { Title = L("备用模型 ID", "Backup model ID"), Trailing = _sttBackupField };
            _sttBackupPrice.ModelRow = _sttBackupRow;
            _sttBackupPrice.ModelHelp = () => L("选一个不同厂商的模型，两边不容易同时变慢", "Pick a model from another vendor so both are rarely slow at once");
            group.Add(_sttBackupRow);
            if (_settings.SttBackupProvider != ProviderId.OpenRouter) group.Add(PriceRow(_sttBackupPrice));
        }
        var offline = new ToggleSwitch { IsOn = _settings.OnDeviceWhenOffline, OnContent = "", OffContent = "", MinWidth = 0 };
        offline.Toggled += (_, _) => _settings.OnDeviceWhenOffline = offline.IsOn;
        group.Add(new CardRow
        {
            Title = L("离线时用本机识别", "Use on-device recognition when offline"),
            Help = L("网络断开时，在这台电脑上用本机模型转写，听写照样出字。准确率不如云端模型，并且要先下载本机语音模型（SenseVoice Small，支持中文、英语、日语、韩语和粤语）。文字整理也需要网络：离线时文字按识别结果直接插入。",
                     "When the network is down, speech is recognised on this PC with the on-device model, so dictation still gives you text. It's less accurate than cloud models and needs the on-device speech model downloaded first (SenseVoice Small: Chinese, English, Japanese, Korean and Cantonese). Clean-up needs the network too: offline, the text goes in as recognised."),
            Trailing = offline,
        });
        if (_settings.OnDeviceWhenOffline)
        {
            _modelRow = new CardRow
            {
                Title = L("语音模型", "Speech model"),
                Help = L("第一次使用前从 Hugging Face 下载一次，校验后保存在这台电脑上，随时可以移除。模型：SenseVoice Small（FunAudioLLM / 阿里巴巴，FunASR 模型许可）。",
                         "Downloaded once from Hugging Face, checked and kept on this PC; remove it any time. Model: SenseVoice Small by FunAudioLLM (Alibaba), FunASR Model License."),
            };
            ShowModel();
            group.Add(_modelRow);
        }
        group.IsOpen = _sttMoreOpen ?? false;
        group.OpenChanged = open => _sttMoreOpen = open;
        _sttMore = group;
        return group;
    }

    private CardSection CleanUpSection()
    {
        // What clean-up does and where its strength lives, as Speech to text's ⓘ says how it transcribes (round 13a).
        var polish = new CardSection
        {
            Title = CleanUpTitle,
            Help = L("说完后，语言模型会先整理文字再插入：补好标点，去掉口头禅和改口，需要时分段、整理成列表，意思不变。改动多少由整理强度决定，在「模式」的「听写」里设置；某个应用还可以在「应用」页单独设置。",
                     "After speech to text, a language model tidies the text before it goes in: punctuation, fillers and false starts, and paragraphs or lists where they help, keeping your meaning. How much it changes is its strength, set under Dictate in Modes; an app can have its own on the Apps page.")
                   + (_settings.PolishProvider.MinimisesReasoning()
                          ? "\n\n" + L("推理会自动关闭或降到最低，以减少延迟", "Reasoning is turned off or minimised for speed") : ""),
        };
        polish.Body.Add(StrengthRow());
        // Off: the backup, the host and the price are hidden, and keep their values.
        if (_settings.PolishEnabled)
        {
            polish.Body.Add(BackupRow());
            polish.Body.Add(PolishMore());
        }
        return polish;
    }

    /// <summary>Clean-up's backup (4.0: on the card, in place of a switch and two rows in More options): its model, or that there's none.</summary>
    private CardRow BackupRow()
    {
        var delay = HedgedPolish.DefaultHedgeDelay.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + L(" 秒", " s");
        return _backupRow = new CardRow
        {
            Title = BackupTitle,
            Help = L($"首选模型 {delay} 内还没开始输出、或请求失败时，同时请求备用模型，用先出字的那个",
                     $"If the main model hasn't started answering within {delay}, or fails, the backup is asked too and the first to answer wins")
                   + "\n\n" + L("选一个不同厂商的快速模型，两边不容易同时变慢", "Pick a fast model from another vendor so both are rarely slow at once"),
            Trailing = _backupChip,
        };
    }

    /// <summary>
    /// Clean-up's More options, folded under one row as speech to text's are: who hosts the model and its price (OpenRouter's,
    /// or the one to enter for another provider), then the same of the backup, by its name.
    /// </summary>
    private FoldGroup PolishMore()
    {
        var group = new FoldGroup(new CardRow { Title = MoreTitle });
        if (_settings.PolishProvider == ProviderId.OpenRouter) _chatHost.AddTo(group);
        group.Add(PriceRow(_chatPrice));
        if (_settings.PolishBackupEnabled)
        {
            var backup = L($"备用：{ShortName(_settings.PolishBackupModel, _settings.PolishBackupProvider)}",
                           $"Backup: {ShortName(_settings.PolishBackupModel, _settings.PolishBackupProvider)}");
            _backupHost.Of = backup;
            _backupHost.AddTo(group);
            var price = PriceRow(_backupPrice);
            price.Subtitle = backup;
            group.Add(price);
        }
        group.IsOpen = _polishMoreOpen ?? false;
        group.OpenChanged = open => _polishMoreOpen = open;
        _polishMore = group;
        return group;
    }

    private static string SpendingTitle => L("花费", "Spending");
    private static string LimitTitle => L("每月花费上限", "Monthly spending limit");

    /// <summary>
    /// Spending (4.0): this month with its split, against the limit where one is set; the limit, off by default, a reminder in
    /// the capsule as the month's spend nears it and when it reaches it (see <see cref="SpendLimit"/>), never a stop; and
    /// where the prices come from, which leads to where they're entered.
    /// </summary>
    private CardSection SpendingSection()
    {
        var section = new CardSection { Title = SpendingTitle };
        _monthFigure = Ui.Text("", TextRole.Title2, Sheet.PrimaryBrush);
        _monthFigure.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(_monthFigure, FontNumeralAlignment.Tabular);
        _monthRow = new CardRow { Title = L("本月", "This month"), Trailing = _monthFigure };
        _monthBar = new ProgressBar { Maximum = 1, Margin = new Thickness(0, 0, 0, Space.M), Visibility = Visibility.Collapsed };
        section.Body.Add(new StackPanel { Children = { _monthRow, _monthBar } });

        var enabled = new ToggleSwitch { IsOn = _settings.SpendLimitEnabled, OnContent = "", OffContent = "", MinWidth = 0 };
        enabled.Toggled += (_, _) => _settings.SpendLimitEnabled = enabled.IsOn;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(enabled, LimitTitle);
        var end = new StackPanel { Orientation = Orientation.Horizontal };
        if (_settings.SpendLimitEnabled)
        {
            var amount = new NumberBox
            {
                Width = 64,
                Minimum = 0,
                Value = _settings.MonthlySpendLimit,
                PlaceholderText = "$",
                NumberFormatter = new Windows.Globalization.NumberFormatting.DecimalFormatter { FractionDigits = 0, IsDecimalPointAlwaysDisplayed = false },
            };
            amount.ValueChanged += (_, e) =>
            {
                if (!double.IsNaN(e.NewValue)) _settings.MonthlySpendLimit = Math.Max(0, e.NewValue);
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(amount, L("上限", "Limit"));
            // The figure with its unit inside one filled field (round 11 §2), as General's numbers.
            end.Children.Add(Sheet.UnitField(amount, L("美元/月", "$/month")));
        }
        end.Children.Add(enabled);
        var percent = (int)Math.Round(SpendLimit.WarningFraction * 100);
        section.Body.Add(new CardRow
        {
            Title = LimitTitle,
            Help = L($"本月花费到上限的 {percent}% 时提醒一次，到上限时再提醒一次，在听写后的录音浮窗里。只是提醒，不会停止或取消听写。只计入知道价格的请求：OpenRouter 的请求，以及在本页填了价格的其他服务商的模型。按本地时间的自然月计算，每月 1 日重新开始；调高上限后，提醒也会重新开始。",
                     $"You're reminded in the capsule after a dictation once this month's spend reaches {percent}% of the limit, and again when it reaches the limit. It's only a reminder: no dictation is stopped or cancelled. Only requests with a known price count: OpenRouter's, and other providers' models you've entered a price for on this page. Months follow your local time and start over on the 1st, and so do the reminders when you raise the limit."),
            Trailing = end,
        });

        _pricesRow = new CardRow { Title = L("价格", "Prices") };
        if (PriceHome() is { } home)
        {
            var open = OpenButton(L("价格", "Prices"), () => _window.Land(home));
            _pricesRow.Trailing = open;
        }
        section.Body.Add(_pricesRow);
        return section;
    }

    /// <summary>The chevron at a row's end that leads elsewhere, on the column's edge as a fold's is (WO-193).</summary>
    private static Button OpenButton(string name, Action open)
    {
        var button = new Button
        {
            Content = Ui.Icon(Glyphs.ChevronRight, IconSize.Regular, Sheet.SecondaryBrush),
            Padding = new Thickness(Space.S),
            Margin = new Thickness(0, 0, -Space.S, 0),
            MinWidth = 0,
            MinHeight = 0,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, name);
        button.Click += (_, _) => open();
        return button;
    }

    /// <summary>Where a price is entered or read: the step whose provider isn't OpenRouter, else clean-up's; null while neither has one.</summary>
    private SettingsAnchor? PriceHome()
    {
        var speech = _settings.SpeechEngine == SpeechEngine.Provider && _settings.SttProvider != ProviderId.OpenRouter;
        var price = L("价格", "Price");
        if (speech && (!_settings.PolishEnabled || !HasNoPrice(_settings.PolishProvider, _settings.PolishModel)))
            return new SettingsAnchor(SettingsPage.AI, SpeechTitle, price);
        return _settings.PolishEnabled ? new SettingsAnchor(SettingsPage.AI, CleanUpTitle, price) : null;
    }

    /// <summary>This month's figure, its split and its bar, and what isn't in it, as the usage and the limit are now.</summary>
    private void ShowSpending()
    {
        if (_monthRow is not { } row || _monthFigure is not { } figure || _monthBar is not { } bar || _pricesRow is not { } prices) return;
        var month = UsageStore.Shared.Ledger.Month(UsageStore.Today);
        figure.Text = UsageFormat.Spend(month.Cost);
        row.Subtitle = month.Cost > 0 ? TypelessCore.ListLine.WrappingBetweenItems(HomePage.SplitText(month)) : null;
        // 4.4: a line under Prices only when something isn't counted; where they come from is the tooltip.
        prices.Subtitle = month.Unpriced > 0
            ? L($"有 {month.Unpriced} 次请求的模型没有价格，没有计入花费。", $"{month.Unpriced} requests used a model with no price, so they aren't in the spend.")
            : null;
        ToolTipService.SetToolTip(prices, month.Unpriced > 0 ? null
            : L("OpenRouter 的价格实时更新，其他服务商的自己填", "OpenRouter's are live; enter other providers' yourself"));
        // This month against the limit, a thin bar under its row (round 9 §4.9), in the sheet's calm green.
        if (_settings.ActiveSpendLimit is not { } limit || limit <= 0)
        {
            bar.Visibility = Visibility.Collapsed;
            return;
        }
        bar.Visibility = Visibility.Visible;
        bar.Value = Math.Min(month.Cost / limit, 1);
        bar.Foreground = month.Cost >= limit ? Brand.WarningBrush : Palette.Theme("AccentFillColorDefaultBrush");
        var spent = UsageFormat.Money(month.Cost);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(bar, L($"本月已花费 {spent}", $"{spent} spent this month"));
    }

    /// <summary>
    /// The model's short name, the last part of its ID ("mai-transcribe-2" for "microsoft/mai-transcribe-2"), or the
    /// provider's name while there's none.
    /// </summary>
    internal static string ShortName(string model, ProviderId provider)
    {
        var last = model.Trim().Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return string.IsNullOrEmpty(last) ? provider.DisplayName() : last;
    }

    /// <summary>
    /// The strength's one home is Dictate's page (WO-194): here its value, on a button that lands there (WO-181). As macOS.
    /// </summary>
    private CardRow StrengthRow()
    {
        var title = L("整理强度", "Strength");
        var open = ModePage.SetElsewhere(title, _settings.PolishStrength.DisplayName(), UiLines.StrengthHome,
                                         () => _window.Land(UiLines.StrengthAnchor, returningTo: new SettingsAnchor(SettingsPage.AI, CleanUpTitle, title)));
        return new CardRow { Glyph = Glyphs.Compose, Title = title, Help = StrengthText.Help, Trailing = open };
    }

    /// <summary>
    /// A step's provider as a drop-down at a row's end, at its own width (round 11: a sheet's pop-up), in a fold's Backup
    /// provider row and in a step's model picker.
    /// </summary>
    internal static DropDownButton ProviderPicker(ProviderId selection, IEnumerable<ProviderId> options, Action<ProviderId> onSelect)
    {
        var settings = AppSettings.Shared;
        var flyout = new MenuFlyout();
        // The providers set up on the Providers page first; the others, which need a key, after them.
        var list = options.ToList();
        var setUp = list.Where(id => id == selection || settings.IsSetUp(id)).ToList();
        var others = list.Where(id => !setUp.Contains(id)).ToList();
        foreach (var id in setUp.Concat(others))
        {
            if (id == others.FirstOrDefault() && others.Count > 0 && setUp.Count > 0) flyout.Items.Add(new MenuFlyoutSeparator());
            var item = new ToggleMenuFlyoutItem
            {
                Text = id == selection || settings.IsConfigured(id) ? id.DisplayName() : id.DisplayName() + L("（未配置）", " (not set)"),
                IsChecked = id == selection,
            };
            item.Click += (_, _) => onSelect(id);
            flyout.Items.Add(item);
        }
        return new DropDownButton { Content = selection.DisplayName(), Flyout = flyout };
    }

    /// <summary>
    /// The on-device model's row as its download stands: Download, the progress with Cancel, Remove once it's there, or
    /// why it failed with Retry. During a download only the bar and the percentage change.
    /// </summary>
    private void ShowModel()
    {
        if (_modelRow is not { } row) return;
        var store = SpeechModel.Shared.Store;
        var state = store.State;
        var size = Formatting.Bytes(store.Model.TotalBytes);
        if (SpeechModel.DownloadPercent(state) is { } percent)
        {
            row.Subtitle = L($"正在下载语音模型… {percent}%", $"Downloading the speech model… {percent}%");
            var bar = _modelShown == typeof(ModelState.Downloading) ? _modelBar : null;
            if (bar == null)
            {
                _modelShown = typeof(ModelState.Downloading);
                bar = new ProgressBar { Width = 120, Maximum = 100, VerticalAlignment = VerticalAlignment.Center };
                _modelBar = bar;
                var cancel = new Button { Content = L("取消", "Cancel") };
                cancel.Click += (_, _) => store.Cancel();
                row.Trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { bar, cancel } };
            }
            bar.Value = percent;
            bar.IsIndeterminate = state is ModelState.Verifying;
            return;
        }
        _modelBar = null;
        _modelShown = state.GetType();
        switch (state)
        {
            case ModelState.Ready:
                row.Subtitle = store.Model.DisplayName + L("（", " (") + size + L("）", ")");
                var remove = new Button { Content = L("移除", "Remove") };
                remove.Click += async (_, _) =>
                {
                    remove.IsEnabled = false;
                    if (!await SpeechModel.Shared.Remove()) AppLog.Debug("model", "some of the model's files couldn't be deleted");
                };
                row.Trailing = remove;
                break;
            case ModelState.Failed failed:
                row.Subtitle = failed.Message;
                row.Trailing = DownloadButton(L("重试", "Retry"));
                break;
            default:
                row.Subtitle = store.Model.DisplayName + L("（", " (") + size + L("）", ")");
                row.Trailing = DownloadButton(L("下载", "Download"));
                break;
        }

        Button DownloadButton(string text)
        {
            var button = new Button { Content = text };
            button.Click += (_, _) => _ = store.Download();
            return button;
        }
    }

    private void LoadModelsIfNeeded()
    {
        var sttKey = $"{_settings.SttProvider.RawValue()}|{_settings.ApiKey(_settings.SttProvider).Length}|{_settings.BaseUrl(_settings.SttProvider)}";
        if (sttKey != _sttKey)
        {
            _sttKey = sttKey;
            _sttChip.SetModels([]);
            _ = Load(_settings.SttProvider, true, sttKey, () => _sttKey, _sttChip.SetModels);
        }
        var chatKey = $"{_settings.PolishProvider.RawValue()}|{_settings.ApiKey(_settings.PolishProvider).Length}|{_settings.BaseUrl(_settings.PolishProvider)}";
        if (chatKey != _chatKey)
        {
            _chatKey = chatKey;
            _chatChip.SetModels([]);
            _ = Load(_settings.PolishProvider, false, chatKey, () => _chatKey, _chatChip.SetModels);
        }
        var sttBackupKey = $"{_settings.SttBackupProvider.RawValue()}|{_settings.ApiKey(_settings.SttBackupProvider).Length}|{_settings.BaseUrl(_settings.SttBackupProvider)}";
        if (_settings.SttBackupEnabled && sttBackupKey != _sttBackupKey)
        {
            _sttBackupKey = sttBackupKey;
            _sttBackupField.SetModels([]);
            _ = Load(_settings.SttBackupProvider, true, sttBackupKey, () => _sttBackupKey, _sttBackupField.SetModels);
        }
        var backupKey = $"{_settings.PolishBackupProvider.RawValue()}|{_settings.ApiKey(_settings.PolishBackupProvider).Length}|{_settings.BaseUrl(_settings.PolishBackupProvider)}";
        if (_settings.PolishEnabled && backupKey != _backupKey)
        {
            _backupKey = backupKey;
            _backupChip.SetModels([]);
            _ = Load(_settings.PolishBackupProvider, false, backupKey, () => _backupKey, _backupChip.SetModels);
        }
    }

    private async Task Load(ProviderId id, bool speech, string key, Func<string?> currentKey, Action<IReadOnlyList<ModelInfo>> setModels)
    {
        var models = await LoadModels(_settings, id, speech);
        if (currentKey() == key) setModels(models);
    }

    /// <summary>
    /// The models <paramref name="id"/> lists for a step, as this page's pickers list them; a mode's Model row (WO-161,
    /// Modes) lists the clean-up provider's from here too, so there's one list.
    /// </summary>
    internal static async Task<List<ModelInfo>> LoadModels(AppSettings settings, ProviderId id, bool speech)
    {
        // The snapshots' key is a placeholder (scripts/ci/run_snapshots.py) that must never be sent, and the list isn't drawn.
        if (UISnapshots.Active || settings.Endpoint(id) is not { } endpoint) return [];
        List<ModelInfo> models;
        try
        {
            models = await new ApiClient(endpoint).ListModels(speech && id == ProviderId.OpenRouter ? "transcription" : null);
        }
        catch
        {
            return [];
        }
        if (id == ProviderId.OpenRouter) return models.OrderBy(m => m.Id, StringComparer.Ordinal).ToList();
        // Other providers list every model together; split them by name.
        var filtered = models.Where(m => m.LooksLikeSpeechModel == speech).ToList();
        return (filtered.Count == 0 ? models : filtered).OrderBy(m => m.Id, StringComparer.Ordinal).ToList();
    }
}

/// <summary>
/// A fold's backup model: a free-text model ID with a browse button of the provider's models (grouped by vendor when
/// long). The field and its button are one control of the wide column (<see cref="ColumnWidth.FollowRow"/>), so they
/// line up with the backup provider's drop-down above.
/// </summary>
internal sealed class ModelField : UserControl
{
    /// <summary>The browse button's side: an icon alone, with no chevron (round 9b: "≡ ⌄" read as two controls).</summary>
    private const double BrowseSide = 32;

    private readonly TextBox _text = new()
    {
        Width = ColumnWidth.Wide - BrowseSide - Space.S,
        PlaceholderText = L("模型 ID", "Model ID"),
    };
    private readonly Button _browse = new()
    {
        Width = BrowseSide,
        MinWidth = 0,
        Padding = new Thickness(0),
        VerticalAlignment = VerticalAlignment.Stretch,
    };
    private bool _setting;

    public Action<string>? TextChanged;

    public ModelField(bool speech)
    {
        _text.TextChanged += (_, _) =>
        {
            if (!_setting) TextChanged?.Invoke(_text.Text.Trim());
        };
        // Only the field's width changes, not the row's, so this doesn't feed back into another SizeChanged.
        ColumnWidth.FollowRow(this, width =>
        {
            var text = width - BrowseSide - Space.S;
            if (_text.Width != text) _text.Width = text;
        });
        _browse.Content = Ui.Icon(Glyphs.List, IconSize.Regular);
        Ui.Label(_browse, L("浏览可用模型", "Browse models"));
        SetModels([]);
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { _text, _browse } };
    }

    public string Text
    {
        get => _text.Text;
        set
        {
            if (_text.Text == value) return;
            _setting = true;
            _text.Text = value;
            _setting = false;
        }
    }

    /// <summary>
    /// The models the browse menu lists. Its items are made when it opens, not here: OpenRouter lists hundreds of models,
    /// and making a menu item for each of them, for every model field, held the page up as it opened.
    /// </summary>
    public void SetModels(IReadOnlyList<ModelInfo> models)
    {
        _models = models;
        _menuBuilt = false;
        if (_browse.Flyout is not MenuFlyout flyout)
        {
            flyout = new MenuFlyout();
            flyout.Opening += (_, _) => BuildMenu(flyout);
            _browse.Flyout = flyout;
        }
        // One item stands in until it opens: a menu without items may not open at all.
        flyout.Items.Clear();
        flyout.Items.Add(new MenuFlyoutItem { Text = "…", IsEnabled = false });
    }

    private IReadOnlyList<ModelInfo> _models = [];
    private bool _menuBuilt;

    private void BuildMenu(MenuFlyout flyout)
    {
        if (_menuBuilt) return;
        _menuBuilt = true;
        flyout.Items.Clear();
        var models = _models;
        if (models.Count == 0)
        {
            flyout.Items.Add(new MenuFlyoutItem { Text = L("填写 API Key 后可浏览模型", "Add an API key to browse models"), IsEnabled = false });
        }
        else if (models.Count > 40)
        {
            foreach (var group in models.GroupBy(m => m.Id.Split('/')[0]).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var sub = new MenuFlyoutSubItem { Text = group.Key };
                foreach (var model in group) sub.Items.Add(Item(model));
                flyout.Items.Add(sub);
            }
        }
        else
        {
            foreach (var model in models) flyout.Items.Add(Item(model));
        }
    }

    private MenuFlyoutItem Item(ModelInfo model)
    {
        var item = new MenuFlyoutItem { Text = model.Id };
        item.Click += (_, _) =>
        {
            _text.Text = model.Id; // raises TextChanged → saved
        };
        return item;
    }
}

/// <summary>
/// A step's Change (round 11, in place of round 9b's chip): a sheet button at the end of the step's row. It opens the
/// shared picker (<see cref="ModelPicker"/>) with the provider's drop-down over its models. Picking a provider draws the page
/// again, and the picker opens again on that provider's models.
/// </summary>
internal sealed class ModelChip : UserControl
{
    private readonly ProviderId[] _options;
    private readonly Action<ProviderId> _selectProvider;
    private readonly Button _button;
    /// <summary>A backup's: the model's short name on the drop-down, and "No backup" over the providers in the picker.</summary>
    private readonly TextBlock? _value;
    private readonly FontIcon? _noneTick;
    private bool _off;
    private readonly Flyout _flyout = new();
    private readonly Grid _providerRow = new() { ColumnSpacing = Space.S };
    private readonly ModelPicker _picker;
    private ProviderId _provider;
    private string _model = "";
    /// <summary>A provider was picked in the picker: open it again once the page has drawn the chip in its new row.</summary>
    private bool _reopen;

    /// <summary>Told the model ID picked or typed.</summary>
    public Action<string>? ModelChosen;

    /// <param name="options">The providers its drop-down has.</param>
    /// <param name="selectProvider">Told the provider picked.</param>
    /// <param name="speech">The speech step's: its models have no price per token and none used lately (WO-189).</param>
    /// <param name="none">
    /// A backup, which there may be none of (4.0): a drop-down with the model's name in place of Change, whose picker has "No
    /// backup" over the providers; told that it was picked.
    /// </param>
    public ModelChip(IEnumerable<ProviderId> options, Action<ProviderId> selectProvider, bool speech = false, Action? none = null)
    {
        _button = none == null ? new Button() : new DropDownButton();
        _options = options.ToArray();
        _selectProvider = selectProvider;

        // The sheet's button (round 11 §2): its fill from the page's resources, 26 tall with the control's corners.
        if (none == null)
        {
            _button.Content = L("更换", "Change");
        }
        else
        {
            _value = new TextBlock { MaxLines = 1, MaxWidth = 200, TextTrimming = TextTrimming.CharacterEllipsis };
            _button.Content = _value;
        }
        Sheet.Shape(_button);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_button, L("选择服务商和模型", "Choose the provider and the model"));

        // The picker, with the provider over its models.
        _providerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _providerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var providerLabel = Ui.Text(L("服务商", "Provider"), TextRole.Body, Ui.Secondary);
        providerLabel.VerticalAlignment = VerticalAlignment.Center;
        _providerRow.Children.Add(providerLabel);
        UIElement header = _providerRow;
        if (none != null)
        {
            _noneTick = Ui.Icon(Glyphs.CheckMark, IconSize.Regular, Brand.InkBrush);
            _noneTick.VerticalAlignment = VerticalAlignment.Center;
            var label = Ui.Text(NoBackup, TextRole.Body);
            Grid.SetColumn(label, 1);
            _none = new Button
            {
                Content = new Grid
                {
                    ColumnSpacing = Space.S,
                    ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
                    Children = { _noneTick, label },
                },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_none, NoBackup);
            _none.Click += (_, _) =>
            {
                _flyout.Hide();
                if (!_off) none();
            };
            header = new StackPanel { Spacing = Space.S, Children = { _none, _providerRow } };
        }
        _picker = new ModelPicker(header) { Chosen = Use };
        _flyout.Content = _picker;
        _flyout.Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight;
        _flyout.Opened += (_, _) => _picker.Open(_model, speech ? null : _provider);
        _button.Flyout = _flyout;

        VerticalAlignment = VerticalAlignment.Center;
        // A provider picked in the picker drew the page again: open the picker again where the chip now is.
        Loaded += (_, _) => Reopen();
        Content = _button;
    }

    private void Reopen()
    {
        if (!_reopen || !IsLoaded) return;
        _reopen = false;
        _flyout.ShowAt(_button);
    }

    private readonly Button? _none;

    private static string NoBackup => L("无备用", "No backup");

    /// <summary>A landing on the step's Model: Change takes the focus.</summary>
    public bool FocusButton() => _button.Focus(FocusState.Programmatic);

    /// <summary>Shows the step's provider and model: in Change's tooltip and name, and in the picker.</summary>
    /// <param name="provider">The provider.</param>
    /// <param name="model">The model's ID.</param>
    /// <param name="off">A backup there's none of: what it was stays in the picker, to choose again.</param>
    public void Show(ProviderId provider, string model, bool off = false)
    {
        _provider = provider;
        _model = model.Trim();
        _off = off;
        // A provider picked in the picker: open it again on that provider's models, once the page is drawn.
        if (_reopen) DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Reopen);
        // The whole ID, which the step's row shortens.
        ToolTipService.SetToolTip(_button, _model.Length == 0 ? provider.DisplayName() : provider.DisplayName() + L("：", ": ") + _model);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_button, L($"模型：{provider.DisplayName()}，{_model}", $"Model: {provider.DisplayName()}, {_model}"));
        if (_value != null)
        {
            _value.Text = off ? NoBackup : ModelsPage.ShortName(_model, provider);
            _noneTick!.Opacity = off ? 1 : 0;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(_none!, off ? L("已选中", "Selected") : "");
            if (off)
            {
                ToolTipService.SetToolTip(_button, null);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_button, NoBackup);
            }
        }
        // The provider's drop-down, for the provider shown.
        if (_providerRow.Children.Count > 1) _providerRow.Children.RemoveAt(1);
        var picker = ModelsPage.ProviderPicker(provider, _options, id =>
        {
            if (id == _provider && !_off) return;
            _reopen = true;
            _flyout.Hide();
            _selectProvider(id);
        });
        Grid.SetColumn(picker, 1);
        _providerRow.Children.Add(picker);
    }

    /// <summary>The provider's models, which the picker lists (all of them while it opens, then those matching what's typed).</summary>
    public void SetModels(IReadOnlyList<ModelInfo> models) => _picker.SetModels(models);

    private void Use(string id)
    {
        _flyout.Hide();
        if (id == _model && !_off) return;
        Show(_provider, id);
        ModelChosen?.Invoke(id);
    }
}

/// <summary>
/// A choice of a few options as segments, as macOS draws a segmented control (4.3): the options side by side in one
/// bordered group, the chosen one a plain selection fill. For Engine and Clean up with AI, which a
/// drop-down and a SelectorBar drew as a list and as the page's tabs. Each segment is a button; Narrator hears which is
/// chosen as its status.
/// </summary>
internal sealed class SegmentedChoice : UserControl
{
    private readonly List<Button> _segments = [];
    private int _selected;

    /// <summary>Told the index picked.</summary>
    public Action<int>? SelectionChanged;

    /// <summary>The index chosen. Setting it from code tells nobody.</summary>
    public int Selected
    {
        get => _selected;
        set
        {
            if (value == _selected) return;
            _selected = value;
            Apply();
        }
    }

    public SegmentedChoice(IReadOnlyList<string> labels, int selected, string name)
    {
        _selected = selected;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 };
        for (var i = 0; i < labels.Count; i++)
        {
            var index = i;
            var segment = new Button
            {
                Content = labels[i],
                MinWidth = 0,
                MinHeight = 0,
                Padding = new Thickness(Space.M, 4, Space.M, 4),
                CornerRadius = new CornerRadius(0),
                BorderThickness = new Thickness(0),
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(segment, labels[i]);
            segment.Click += (_, _) =>
            {
                if (index == _selected) return;
                _selected = index;
                Apply();
                SelectionChanged?.Invoke(index);
            };
            _segments.Add(segment);
            row.Children.Add(segment);
        }
        // 4.3: one flat bordered group on the control fill, the chosen segment a plain fill (no pill inside the pill).
        var track = new Border
        {
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            BorderBrush = Sheet.PanelBorderBrush,
            BorderThickness = new Thickness(1),
            Background = Sheet.SegmentTrackBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Child = row,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, name);
        Content = track;
        ActualThemeChanged += (_, _) => Apply();
        Apply();
    }

    private void Apply()
    {
        for (var i = 0; i < _segments.Count; i++)
        {
            var segment = _segments[i];
            var chosen = i == _selected;
            // 4.6: the chosen one a neutral raised fill.
            segment.Background = chosen ? Sheet.ChosenBrush : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            segment.Foreground = chosen ? Sheet.OnChosenBrush : Ui.Secondary;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(segment, chosen ? L("已选择", "Selected") : "");
        }
    }
}

/// <summary>
/// A model's price, next to where it's chosen: OpenRouter's live price as the caption under its model (WO-29), or fields
/// to enter the price for any other provider, in a row of their own, so the Home page can count what it costs.
/// </summary>
internal sealed class PriceEditor : UserControl
{
    private readonly bool _speech;
    private readonly AppSettings _settings = AppSettings.Shared;
    private string? _shown;

    /// <summary>The row the editor sits in, whose "?" says where the price comes from.</summary>
    public CardRow? Row
    {
        get => _row;
        set
        {
            _row = value;
            _shown = null; // the new row needs its "?" filled in
        }
    }

    private CardRow? _row;

    /// <summary>
    /// The backup's model row: an OpenRouter model's price is the caption under it, and where that price comes from joins the
    /// row's "?" after <see cref="ModelHelp"/>.
    /// </summary>
    public CardRow? ModelRow
    {
        get => _modelRow;
        set
        {
            _modelRow = value;
            _shown = null;
        }
    }

    private CardRow? _modelRow;

    /// <summary>What the model's row's "?" says before the price's note.</summary>
    public Func<string?>? ModelHelp;

    /// <summary>Told when a price is typed: More options says it while it's closed.</summary>
    public Action? Changed;

    /// <summary>A clean-up model's price in one line: OpenRouter's live one, or the one entered. Null while there's none, and for a speech model, which OpenRouter bills in ways a line can't say ahead.</summary>
    public static string? Line(ProviderId provider, string model, bool speech)
    {
        model = model.Trim();
        var price = speech || model.Length == 0 ? null
            : provider == ProviderId.OpenRouter ? PriceStore.Shared.Catalog.Price(model) : AppSettings.Shared.CustomPrice(provider, model);
        if (provider == ProviderId.OpenRouter && price != null) price = price with { InputPerMillion = price.InputPerMillion ?? 0, OutputPerMillion = price.OutputPerMillion ?? 0 };
        return price is { InputPerMillion: { } input, OutputPerMillion: { } output }
            ? L($"输入 {UsageFormat.Rate(input)}，输出 {UsageFormat.Rate(output)}，每百万 token",
                $"In {UsageFormat.Rate(input)}, out {UsageFormat.Rate(output)} per 1M tokens")
            : null;
    }

    /// <summary>Two explanations as one "?", a blank line between them.</summary>
    private static string? Joined(string? first, string? second) =>
        first is { Length: > 0 } && second is { Length: > 0 } ? first + "\n\n" + second : first is { Length: > 0 } ? first : second;

    public PriceEditor(bool speech)
    {
        _speech = speech;
    }

    public void Show(ProviderId provider, string model)
    {
        model = model.Trim();
        var catalog = PriceStore.Shared.Catalog;
        var key = $"{provider.RawValue()}|{model}|{catalog.FetchedAt:o}";
        if (key == _shown) return;
        _shown = key;

        if (provider == ProviderId.OpenRouter)
        {
            var help = catalog.IsEmpty
                ? L("正在从 OpenRouter 获取最新价格…", "Getting the latest prices from OpenRouter…")
                : L($"OpenRouter 实时价格，更新于 {Formatting.ShortStamp(catalog.FetchedAt)}。实际按每次请求的扣费计算。",
                    $"Live from OpenRouter, updated {Formatting.ShortStamp(catalog.FetchedAt)}. Each request counts what OpenRouter billed.");
            if (Row != null) Row.Help = help;
            // A speech model is billed as OpenRouter charges it, which a caption can't say ahead: nothing under it (round 9).
            var text = Line(provider, model, _speech)
                       ?? (_speech || model.Length == 0 || catalog.IsEmpty ? null : L("OpenRouter 没有列出这个模型", "Not listed on OpenRouter"));
            if (ModelRow != null)
            {
                ModelRow.Subtitle = text;
                ModelRow.Help = Joined(ModelHelp?.Invoke(), help);
            }
            Content = Ui.Text(text ?? "—", TextRole.RowTitle, Sheet.SecondaryBrush);
            IsEnabled = true;
            return;
        }

        var current = _settings.CustomPrice(provider, model);
        if (ModelRow != null)
        {
            ModelRow.Subtitle = null;
            ModelRow.Help = ModelHelp?.Invoke();
        }

        if (Row != null)
        {
            Row.Help = _speech
                ? L("按录音时长计费，美元 / 分钟。留空则不计入花费。", "Per minute of audio, in USD. Leave empty to leave it out of the spend.")
                : L("美元 / 百万 token（服务商不返回用量时按字数估算）。留空则不计入花费。",
                    "USD per million tokens (estimated from the text when the server doesn't say). Leave empty to leave it out of the spend.");
        }
        if (_speech)
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = Space.XS,
                Children =
                {
                    Box(current?.PerMinute, value => Save(provider, model, (current ?? new ModelPrice()) with { PerMinute = value }, v => current = v)),
                    new TextBlock { Text = L("美元/分钟", "$/min"), VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Secondary },
                },
            };
        }
        else
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = Space.XS,
                Children =
                {
                    new TextBlock { Text = L("输入", "In"), VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Secondary },
                    Box(current?.InputPerMillion, value => Save(provider, model, (current ?? new ModelPrice()) with { InputPerMillion = value }, v => current = v)),
                    new TextBlock { Text = L("输出", "Out"), VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Secondary },
                    Box(current?.OutputPerMillion, value => Save(provider, model, (current ?? new ModelPrice()) with { OutputPerMillion = value }, v => current = v)),
                },
            };
        }
        IsEnabled = model.Length > 0;
    }

    private void Save(ProviderId provider, string model, ModelPrice price, Action<ModelPrice> remember)
    {
        _settings.SetCustomPrice(provider, model, price);
        remember(price);
        Changed?.Invoke();
    }

    private static NumberBox Box(double? value, Action<double?> changed)
    {
        var box = new NumberBox
        {
            Width = 92,
            Minimum = 0,
            Value = value ?? double.NaN,
            PlaceholderText = "$",
            NumberFormatter = new Windows.Globalization.NumberFormatting.DecimalFormatter { FractionDigits = 0, IsDecimalPointAlwaysDisplayed = false },
        };
        box.ValueChanged += (_, e) => changed(double.IsNaN(e.NewValue) ? null : Math.Max(0, e.NewValue));
        return box;
    }
}

/// <summary>
/// Which company serves an OpenRouter model. For clean-up: whichever answers fastest, or one the user picks (asked
/// first, with OpenRouter falling back to the others). For speech to text it can't be picked: OpenRouter ignores
/// routing on /audio/transcriptions and chooses by price (tested Oct 2026), so the row only says so. Shown only
/// when the model has more than one host (or one was picked before).
/// </summary>
internal sealed class HostPicker
{
    private readonly bool _speech;
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly CardDivider _divider = new();
    private readonly CardRow _row;
    private List<ModelHost> _hosts = [];
    private string _model = "";
    private string? _loaded;
    private int _version;

    /// <param name="folded">The row goes inside a fold, whose rows have no icon (WO-35).</param>
    public HostPicker(bool speech, bool folded = false)
    {
        _speech = speech;
        _row = new CardRow { Title = L("托管方", "Host") };
        // A cloud, for who serves the model (round 9b: the server glyph read as a phone).
        if (!folded) _row.Glyph = Glyphs.Cloud;
        SetVisible(false);
    }

    /// <summary>Takes the row out of where it was put (a section's body or a folded group).</summary>
    private Action? _remove;

    /// <summary>Told when a host is picked: clean-up's Fallbacks say the backup's in their summary.</summary>
    public Action? Changed;

    /// <summary>Whose host it is, under the row's title, where two stand in one fold (the backup's).</summary>
    public string? Of { set => _row.Subtitle = value; }

    /// <summary>Puts the divider and row at the end of a card (after the model row).</summary>
    public void AddTo(SectionBody body)
    {
        Detach();
        body.Add(_divider);
        body.Add(_row);
        _remove = () =>
        {
            body.Remove(_divider);
            body.Remove(_row);
        };
    }

    /// <summary>Puts the row at the end of a folded group (WO-29), which draws the hairline above it.</summary>
    public void AddTo(FoldGroup group)
    {
        Detach();
        group.Add(_row);
        _remove = () => group.Remove(_row);
    }

    /// <summary>Takes the divider and row out of the card a previous render put them in, so they can be reused.</summary>
    public void Detach()
    {
        _remove?.Invoke();
        _remove = null;
    }

    public void Show(ProviderId provider, string model)
    {
        _model = model.Trim();
        var key = provider == ProviderId.OpenRouter ? _model : "";
        if (key == _loaded)
        {
            Refresh();
            return;
        }
        _loaded = key;
        _hosts = [];
        Refresh();
        if (key.Length > 0) _ = Load(key, ++_version);
    }

    private async Task Load(string model, int version)
    {
        // Typing a model ID changes it on every key: wait for a pause before asking.
        await Task.Delay(400);
        if (version != _version || _settings.Endpoint(ProviderId.OpenRouter) is not { } endpoint) return;
        List<ModelHost> hosts;
        try
        {
            hosts = await new ApiClient(endpoint).ListHosts(model);
        }
        catch
        {
            hosts = [];
        }
        if (version != _version) return;
        _hosts = hosts;
        Refresh();
    }

    private void Refresh()
    {
        var chosen = _speech || _loaded is not { Length: > 0 } ? null : _settings.OpenRouterHost(_model);
        SetVisible(_loaded is { Length: > 0 } && (_hosts.Count > 1 || chosen != null));
        if (_speech)
        {
            var names = string.Join(", ", _hosts.Select(h => h.Name).Distinct());
            var text = L($"由 {names} 提供。语音转文字由 OpenRouter 按价格挑选，不能指定。",
                         $"Served by {names}. For speech to text OpenRouter picks by price and can't be told which.");
            if (_hosts.Any(h => h.Tag.StartsWith("groq", StringComparison.Ordinal)))
                text += L("想一直用 Groq，就把服务商换成 Groq 并填上它的 Key。", " To always use Groq, choose Groq as the provider and add a Groq key.");
            _row.Help = text;
            _row.Trailing = Sheet.Status(L("自动（按价格）", "Automatic (by price)"), check: false);
            return;
        }

        var automatic = L("自动（最快）", "Automatic (fastest)");
        _row.Help = chosen is null
            ? L("OpenRouter 选当下延迟最低的托管方", "OpenRouter uses whichever host is answering fastest")
            : L($"先请求 {Label(chosen)}；它出错或不可用时，OpenRouter 自动换最快的另一家",
                $"{Label(chosen)} is asked first; if it errors or is down, OpenRouter falls back to the fastest other host");
        var flyout = new MenuFlyout();
        flyout.Items.Add(Item(automatic, null, chosen is null));
        flyout.Items.Add(new MenuFlyoutSeparator());
        if (chosen != null && _hosts.All(h => h.Tag != chosen)) flyout.Items.Add(Item(chosen, chosen, true));
        foreach (var host in _hosts) flyout.Items.Add(Item(Detail(host), host.Tag, host.Tag == chosen));
        // The sheet's pop-up at its own width (round 11 §2): the host's name on it, each host's price and uptime in the menu.
        _row.Trailing = new DropDownButton { Content = chosen is null ? automatic : Label(chosen), Flyout = flyout };
    }

    private ToggleMenuFlyoutItem Item(string text, string? tag, bool isChecked)
    {
        var item = new ToggleMenuFlyoutItem { Text = text, IsChecked = isChecked };
        item.Click += (_, _) =>
        {
            _settings.SetOpenRouterHost(tag, _model);
            Refresh();
            Changed?.Invoke();
        };
        return item;
    }

    /// <summary>"DeepInfra · turbo" for the tag "deepinfra/turbo".</summary>
    private string Label(string tag)
    {
        if (_hosts.FirstOrDefault(h => h.Tag == tag) is not { } host) return tag;
        var slash = tag.IndexOf('/');
        return slash < 0 ? host.Name : host.Name + " (" + tag[(slash + 1)..] + ")";
    }

    /// <summary>"DeepInfra · turbo — $0.15 / 1M in · 98% up"</summary>
    private string Detail(ModelHost host)
    {
        var parts = new List<string>();
        if (host.InputPrice is { } price)
            parts.Add(L($"输入 {UsageFormat.Rate(price * 1_000_000)} / 百万", $"{UsageFormat.Rate(price * 1_000_000)} / 1M in"));
        if (host.Uptime is { } uptime && uptime < 99.5) parts.Add(L($"可用率 {(int)uptime}%", $"{(int)uptime}% up"));
        return Label(host.Tag) + (parts.Count == 0 ? "" : " — " + string.Join(TypelessCore.ListLine.ItemSeparator, parts));
    }

    private void SetVisible(bool visible)
    {
        _divider.Visibility = _row.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }
}

/// <summary>
/// A group of settings folded under one row (WO-29), on one card as a SettingsExpander is: the header row (its icon and
/// title, a one-line summary while closed, an optional switch, and a chevron that opens and closes the group), then its
/// rows, without icons of their own, their text where the header's title starts (<see cref="CardRow.TextInsetWithIcon"/>,
/// WO-35) and a hairline between them from there. The rows stay in the tree while closed (hidden), so a landing can open
/// the group and find its row (<see cref="PageBase.Land"/>).
/// </summary>
internal sealed class FoldGroup : UserControl
{
    /// <summary>How far the rows are set in, on top of their own inset: their text then starts under the header's title.</summary>
    private const double RowIndent = CardRow.TextInsetWithIcon - CardRow.Inset;

    private readonly CardRow _header;
    private readonly StackPanel _rows = new() { Padding = new Thickness(RowIndent, 0, 0, 0) };
    private readonly FontIcon _glyph = Ui.Icon(Glyphs.ChevronRight, IconSize.Regular, Ui.Secondary);
    private readonly RotateTransform _turn = new();
    private readonly Button _chevron;
    private readonly Dictionary<UIElement, CardDivider> _dividers = new();
    private string? _summary;
    private bool _open;

    /// <summary>Told when the chevron (or a landing) opens or closes the group.</summary>
    public Action<bool>? OpenChanged;

    /// <param name="header">The header row; its trailing content is set here.</param>
    /// <param name="control">What the header holds before the chevron (the group's switch), if anything.</param>
    /// <param name="mark">A mark before the header, in the marks' column of a list it ends (4.0: Add provider's plus).</param>
    public FoldGroup(CardRow header, Control? control = null, FrameworkElement? mark = null)
    {
        _header = header;
        _glyph.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        _glyph.RenderTransform = _turn;
        _chevron = new Button
        {
            Content = _glyph,
            // Pulled out by its padding, so the chevron ends on the column's edge as every row's does (WO-193: it stood 9 in).
            Padding = new Thickness(Space.S),
            Margin = new Thickness(0, 0, -Space.S, 0),
            MinWidth = 0,
            MinHeight = 0,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_chevron, header.Title);
        _chevron.Click += (_, _) => IsOpen = !IsOpen;
        var trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.M, VerticalAlignment = VerticalAlignment.Center };
        if (control != null) trailing.Children.Add(control);
        trailing.Children.Add(_chevron);
        header.Trailing = trailing;
        Content = new StackPanel { Children = { Marked(header, mark), _rows } };
        Loaded += (_, _) =>
        {
            if (!_sheet && Sheet.IsOn(this)) UseSheetLook();
        };
        Apply();
    }

    private static FrameworkElement Marked(CardRow header, FrameworkElement? mark)
    {
        if (mark == null) return header;
        mark.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(header, 1);
        return new Grid
        {
            ColumnSpacing = Space.M,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
            Children = { mark, header },
        };
    }

    private bool _sheet;

    /// <summary>
    /// The quiet sheet's fold (round 11 §1): the header and rows as a sheet's (<see cref="CardRow.SheetLook"/>), the rows
    /// set in <see cref="Sheet.FoldIndent"/>, a hairline on top of each from where the rows start.
    /// </summary>
    internal void UseSheetLook()
    {
        if (_sheet) return;
        _sheet = true;
        _rows.Padding = new Thickness(Sheet.FoldIndent, 0, 0, 0);
        CardRow.UseSheetLook(_header);
        foreach (var (row, divider) in _dividers)
        {
            divider.Inset = 0;
            CardRow.UseSheetLook(row);
        }
    }

    public bool IsOpen
    {
        get => _open;
        set
        {
            if (_open == value) return;
            _open = value;
            Apply();
            OpenChanged?.Invoke(value);
        }
    }

    /// <summary>The header's line while the group is closed.</summary>
    public string? Summary
    {
        get => _summary;
        set
        {
            _summary = value;
            if (!_open) _header.Subtitle = value;
        }
    }

    /// <summary>4.4: the header's tooltip, the summary that isn't shown under its title (only a warning is).</summary>
    public string? Tip
    {
        set => ToolTipService.SetToolTip(_header, string.IsNullOrEmpty(value) ? null : value);
    }

    /// <summary>Adds a row at the end of the group, a hairline above it that follows the row's visibility.</summary>
    public void Add(UIElement element)
    {
        // From where the rows' text starts, as the section's own hairlines do (on a sheet, from the rows' indent).
        var divider = new CardDivider { Inset = _sheet ? 0 : CardRow.Inset, Visibility = element.Visibility };
        if (_sheet) CardRow.UseSheetLook(element);
        element.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (sender, _) => divider.Visibility = ((UIElement)sender).Visibility);
        _dividers[element] = divider;
        _rows.Children.Add(divider);
        _rows.Children.Add(element);
    }

    /// <summary>Takes a row (and its hairline) out, so it can go in another group after a re-render.</summary>
    public void Remove(UIElement element)
    {
        if (_dividers.Remove(element, out var divider)) _rows.Children.Remove(divider);
        _rows.Children.Remove(element);
    }

    private void Apply()
    {
        _rows.Visibility = _open ? Visibility.Visible : Visibility.Collapsed;
        _turn.Angle = _open ? 90 : 0;
        _header.Subtitle = _open ? null : _summary;
        ToolTipService.SetToolTip(_chevron, _open ? L("收起", "Collapse") : L("展开", "Expand"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_chevron, _open ? L("已展开", "Expanded") : L("已收起", "Collapsed"));
    }
}

/// <summary>
/// The right column's two widths (round 9 §4.0): 160 for a short control (a language, an engine), 280 for a wide one (a
/// key, a model). File-level here because DesignSystem is shared by the round's parallel orders; the same as macOS'
/// <c>ColumnWidth</c> in SettingsComponents.swift.
/// </summary>
internal static class ColumnWidth
{
    public const double Short = 160;
    public const double Wide = 280;
    /// <summary>The narrowest a wide control gets, at the window's minimum (macOS' <c>ColumnWidth.wideMinimum</c>).</summary>
    public const double WideMinimum = 210;
    /// <summary>
    /// What a row keeps beside a wide control: its padding, icon and gaps, and about 200 for its title and the price
    /// under it. At the window's minimum the row is about 540 wide, so the control gives the title room before it wraps.
    /// </summary>
    private const double RowReserve = 300;
    /// <summary>
    /// The widest a field for an address gets (WO-63: "https://openrouter.ai/api/v1" was cut at every size beside a short
    /// title with room to spare), and what its row keeps beside it: the row's ends and a title as short as Base URL's.
    /// </summary>
    public const double Address = 360;
    public const double AddressReserve = 110;

    /// <summary>
    /// Gives <paramref name="apply"/> a wide control's width: 280 (or <paramref name="maximum"/>) wherever there's room,
    /// narrower by what its row loses below that (its width less <paramref name="reserve"/>), down to <see cref="WideMinimum"/>. In a row's Auto column a control is offered any width, so it
    /// follows the row's instead, looked up on every Loaded: a page drawn again puts the control in a new row.
    /// </summary>
    public static void FollowRow(FrameworkElement element, Action<double> apply, double maximum = Wide, double reserve = RowReserve)
    {
        CardRow? row = null;
        void Fit(double rowWidth)
        {
            if (rowWidth > 0) apply(Math.Clamp(rowWidth - reserve, WideMinimum, maximum));
        }
        void OnRowSizeChanged(object sender, SizeChangedEventArgs e) => Fit(e.NewSize.Width);
        element.Loaded += (_, _) =>
        {
            if (row != null) row.SizeChanged -= OnRowSizeChanged;
            row = null;
            for (var parent = VisualTreeHelper.GetParent(element); parent != null; parent = VisualTreeHelper.GetParent(parent))
            {
                if (parent is not CardRow found) continue;
                row = found;
                found.SizeChanged += OnRowSizeChanged;
                Fit(found.ActualWidth);
                break;
            }
        };
        apply(Wide);
    }
}
