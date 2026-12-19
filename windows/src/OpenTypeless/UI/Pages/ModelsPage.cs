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
    /// <summary>Each step's provider and model as one chip (round 9b), which opens the provider, the models and a field for any ID.</summary>
    private readonly ModelChip _sttChip;
    private readonly ModelChip _chatChip;
    private readonly ModelField _backupField = new(speech: false);
    private readonly ModelField _sttBackupField = new(speech: true);
    private string? _sttKey, _chatKey, _backupKey, _sttBackupKey;
    private CardRow? _sttRow, _chatRow, _backupRow, _sttBackupRow;
    private readonly PriceEditor _sttPrice = new(speech: true);
    private readonly PriceEditor _chatPrice = new(speech: false);
    private readonly PriceEditor _backupPrice = new(speech: false);
    private readonly PriceEditor _sttBackupPrice = new(speech: true);
    private readonly HostPicker _sttHost = new(speech: true);
    private readonly HostPicker _chatHost = new(speech: false);
    private readonly HostPicker _backupHost = new(speech: false, folded: true);
    /// <summary>The on-device model's row (while on-device is chosen), its progress bar while it downloads, and the state it shows.</summary>
    private CardRow? _modelRow;
    private ProgressBar? _modelBar;
    private Type? _modelShown;
    /// <summary>
    /// Speech to text's and clean-up's Fallbacks, each folded under one row (WO-29), and whether each is open: closed when
    /// the page opens, the backup and its host said in the summary instead (round 9b: the backup's rows no longer open
    /// with the page), until the chevron, the backup's switch or a landing on a row inside opens it.
    /// </summary>
    private FoldGroup? _sttFallbacks, _polishBackup;
    private bool? _sttFallbacksOpen, _polishBackupOpen;

    public ModelsPage(SettingsWindow window, SessionController controller) : base(SettingsPage.Models)
    {
        _window = window;
        _controller = controller;
        _sttChip = new ModelChip(ProviderIdExtensions.All.Where(p => p.SupportsStt()), id => _settings.SelectSttProvider(id));
        _chatChip = new ModelChip(ProviderIdExtensions.All.Where(p => p.SupportsChat()), id =>
        {
            _settings.SelectPolishProvider(id);
            _controller.RefreshModelInfo();
        });
        _sttChip.ModelChosen = text =>
        {
            _settings.SttModel = text;
            _sttPrice.Show(_settings.SttProvider, text);
            _sttHost.Show(_settings.SttProvider, text);
            ShowPipeline();
        };
        _chatChip.ModelChosen = text =>
        {
            _settings.PolishModel = text;
            _chatPrice.Show(_settings.PolishProvider, text);
            _chatHost.Show(_settings.PolishProvider, text);
            _controller.RefreshModelInfo();
            ShowPipeline();
        };
        _sttBackupField.TextChanged = text =>
        {
            _settings.SttBackupModel = text;
            _sttBackupPrice.Show(_settings.SttBackupProvider, text);
            ShowSummaries();
        };
        _backupField.TextChanged = text =>
        {
            _settings.PolishBackupModel = text;
            _backupPrice.Show(_settings.PolishBackupProvider, text);
            _backupHost.Show(_settings.PolishBackupProvider, text);
            ShowSummaries();
            _controller.RefreshModelInfo();
        };
        // The backup's host is in clean-up's Fallbacks summary.
        _backupHost.Changed = ShowSummaries;
        MastheadSubtitle = PageHue.Subtitle(SettingsPage.Models);
        _settings.PropertyChanged += OnSettingsChanged;
        PriceStore.Shared.Changed += OnPricesChanged;
        SpeechModel.Shared.Store.Changed += OnModelChanged;
        Render();
        PriceStore.Shared.RefreshIfStale();
    }

    protected override void OnClosed()
    {
        _settings.PropertyChanged -= OnSettingsChanged;
        PriceStore.Shared.Changed -= OnPricesChanged;
        SpeechModel.Shared.Store.Changed -= OnModelChanged;
    }

    private void OnModelChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        ShowModel();
        ShowSummaries();
    });

    private void OnPricesChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        ShowPrices();
        ShowPipeline();
    });

    /// <summary>Draws the pipeline again in its place, the page's first card: for a model picked, or new prices.</summary>
    private void ShowPipeline()
    {
        if (Body.Children.Count > 0) Body.Children[0] = Pipeline();
    }

    private void ShowPrices()
    {
        _sttPrice.Show(_settings.SttProvider, _settings.SttModel);
        _chatPrice.Show(_settings.PolishProvider, _settings.PolishModel);
        _backupPrice.Show(_settings.PolishBackupProvider, _settings.PolishBackupModel);
        _sttBackupPrice.Show(_settings.SttBackupProvider, _settings.SttBackupModel);
    }

    /// <summary>A Price row: with its icon at the top of a card, without one inside a fold (whose rows have none, WO-35).</summary>
    private static CardRow PriceRow(PriceEditor editor, bool folded = false)
    {
        var row = new CardRow { Title = L("价格", "Price"), Trailing = editor };
        if (!folded) row.Glyph = Glyphs.Money;
        return row;
    }

    private string VocabularyHintNote() => VocabularyHints.StyleFor(_settings.SttProvider, _settings.SttModel) != null
        ? L("你的词汇表会作为拼写提示一起发给这个模型", "Your vocabulary is sent to this model as spelling hints")
        : L("这个模型不接收词汇提示，词汇表只用于文字整理", "This model takes no vocabulary hints; your vocabulary is used in clean-up only");

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is { } name && StructuralProperties.Contains(name)) DispatcherQueue.TryEnqueue(Render);
    }

    private static string SpeechTitle => L("语音转文字", "Speech to text");
    private static string CleanUpTitle => L("文字整理", "Clean-up");
    private static string FallbacksTitle => L("备用与离线", "Fallbacks");
    private static string BackupTitle => L("太慢或失败时用备用", "Backup when slow or failing");

    /// <summary>The rows inside each folded group, by title: a landing on one of them opens its group first (WO-29).</summary>
    private static string[] SttFallbackRows =>
        [BackupTitle, L("备用服务商", "Backup provider"), L("备用模型 ID", "Backup model ID"),
         L("离线时用本机识别", "Use on-device recognition when offline"), L("语音模型", "Speech model")];

    private static string[] PolishBackupRows => [BackupTitle, L("备用服务商", "Backup provider"), L("备用模型 ID", "Backup model ID")];

    protected override bool RevealForLanding(string section, string? row)
    {
        if (row == null) return false;
        var group = section == SpeechTitle && SttFallbackRows.Contains(row) ? _sttFallbacks
            : section == CleanUpTitle && PolishBackupRows.Contains(row) ? _polishBackup
            : null;
        if (group is not { IsOpen: false }) return false;
        group.IsOpen = true;
        return true;
    }

    /// <summary>The model's short name (the last part of its ID), or the provider's name while there's none.</summary>
    private static string ModelName(ProviderId provider, string model) => ShortName(model, provider);

    /// <summary>What each folded group says while it's closed: the backup's model or that there's none, and offline recognition.</summary>
    private void ShowSummaries()
    {
        if (_sttFallbacks != null)
        {
            var parts = new List<string>
            {
                _settings.SttBackupEnabled
                    ? L($"备用：{ModelName(_settings.SttBackupProvider, _settings.SttBackupModel)}",
                        $"Backup: {ModelName(_settings.SttBackupProvider, _settings.SttBackupModel)}")
                    : L("无备用", "No backup"),
            };
            if (_settings.OnDeviceWhenOffline)
            {
                parts.Add(SpeechModel.Shared.Store.State is ModelState.Ready
                    ? L("离线时用本机识别", "On-device when offline")
                    : L("离线识别需下载语音模型", "Offline needs the speech model"));
            }
            _sttFallbacks.Summary = string.Join(" · ", parts);
        }
        if (_polishBackup != null)
        {
            // As speech to text's Fallbacks say it (round 9: one pattern for "when it fails"), then, for an OpenRouter
            // backup, its host ("Backup: deepseek-v4.1-flash · Automatic host").
            if (!_settings.PolishBackupEnabled)
            {
                _polishBackup.Summary = L("无备用", "No backup");
            }
            else
            {
                var name = ModelName(_settings.PolishBackupProvider, _settings.PolishBackupModel);
                var parts = new List<string> { L($"备用：{name}", $"Backup: {name}") };
                if (_settings.PolishBackupProvider == ProviderId.OpenRouter)
                {
                    parts.Add(_settings.OpenRouterHost(_settings.PolishBackupModel.Trim()) is { } host
                        ? L($"托管方：{host}", $"Host: {host}")
                        : L("自动选择托管方", "Automatic host"));
                }
                _polishBackup.Summary = string.Join(" · ", parts);
            }
        }
    }

    private void Render()
    {
        Body.Children.Clear();
        // The model chips and fields survive re-renders (they keep focus and caret, and a chip its picker); release them
        // from their old rows first.
        foreach (var row in new[] { _sttRow, _chatRow, _backupRow, _sttBackupRow })
        {
            if (row != null) row.Trailing = null;
        }
        _sttRow = null;
        _sttBackupRow = null;
        foreach (var editor in new[] { _sttPrice, _chatPrice, _backupPrice, _sttBackupPrice })
        {
            if (editor.Row != null) editor.Row.Trailing = null;
            editor.Row = null;
            editor.ModelRow = null;
        }
        foreach (var picker in new[] { _sttHost, _chatHost, _backupHost }) picker.Detach();
        _chatRow = null;
        _backupRow = null;
        _sttFallbacks = null;
        _polishBackup = null;
        _sttChip.Show(_settings.SttProvider, _settings.SttModel);
        _chatChip.Show(_settings.PolishProvider, _settings.PolishModel);
        _backupField.Text = _settings.PolishBackupModel;
        _sttBackupField.Text = _settings.SttBackupModel;

        // The hero (round 9 §4.9): the pipeline from your voice to your cursor, and what's missing a key under it.
        Body.Children.Add(Pipeline());

        var stt = new CardSection
        {
            Title = SpeechTitle,
            Help = L("长语音会在停顿处自动切成 ≤28 秒的片段，边录边转，每片失败会自动重试。",
                     "Long recordings are split at pauses into ≤28 s segments that are transcribed while you talk, each retried on failure."),
        };
        // On-device recognition is an engine beside the providers: no key, no model ID, price or backup.
        var onDevice = _settings.SpeechEngine == SpeechEngine.OnDevice;
        _modelRow = null;
        _modelBar = null;
        _modelShown = null;
        // Two segments, as macOS draws them (round 9b: a drop-down hid the choice there was).
        var engine = new SegmentedChoice([L("服务商", "Provider"), L("本机", "On-device")], onDevice ? 1 : 0, L("转写方式", "Engine"));
        engine.SelectionChanged = index =>
        {
            if (index == 1)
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
            Glyph = Glyphs.Speech, Title = L("转写方式", "Engine"),
            Subtitle = onDevice ? L("免费、离线，但不如云端模型准确。", "Free and offline; less accurate than cloud models.") : null,
            Help = L("在这台电脑上识别中文、英语、日语、韩语和粤语：不需要 API Key，录音不会离开电脑。文字整理仍然用下面的服务商；没有配置的话，文字按原话插入。",
                     "Recognises Chinese, English, Japanese, Korean and Cantonese on this PC: no API key, and your recordings never leave it. Clean-up still uses the provider below; without one, your words go in as spoken."),
            Trailing = engine,
        });
        stt.Body.Add(new CardDivider());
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
        else
        {
            // One chip for the provider and the model (round 9b), the price under the row's title.
            _sttRow = new CardRow { Glyph = Glyphs.Brain, Title = L("模型", "Model"), Trailing = _sttChip };
            _sttPrice.ModelRow = _sttRow;
            _sttPrice.ModelHelp = VocabularyHintNote;
            stt.Body.Add(_sttRow);
            _sttHost.AddTo(stt.Body);
            if (_settings.SttProvider != ProviderId.OpenRouter)
            {
                stt.Body.Add(new CardDivider());
                var sttPriceRow = PriceRow(_sttPrice);
                _sttPrice.Row = sttPriceRow;
                stt.Body.Add(sttPriceRow);
            }
        }
        stt.Body.Add(new CardDivider());
        var language = new ComboBox { Width = ColumnWidth.Short };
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
        if (!onDevice)
        {
            stt.Body.Add(new CardDivider());
            stt.Body.Add(SttFallbacks());
        }
        Body.Children.Add(stt);

        var polish = new CardSection { Title = CleanUpTitle };
        polish.Body.Add(StrengthRow());
        // Off: the provider, the model and the backup are hidden, and keep their values.
        if (_settings.PolishEnabled)
        {
            polish.Body.Add(new CardDivider());
            _chatRow = new CardRow { Glyph = Glyphs.Brain, Title = L("模型", "Model"), Trailing = _chatChip };
            _chatPrice.ModelRow = _chatRow;
            _chatPrice.ModelHelp = () => _settings.PolishProvider.MinimisesReasoning()
                ? L("推理会自动关闭或降到最低，以减少延迟", "Reasoning is turned off or minimised for speed") : null;
            polish.Body.Add(_chatRow);
            _chatHost.AddTo(polish.Body);
            if (_settings.PolishProvider != ProviderId.OpenRouter)
            {
                polish.Body.Add(new CardDivider());
                var chatPriceRow = PriceRow(_chatPrice);
                _chatPrice.Row = chatPriceRow;
                polish.Body.Add(chatPriceRow);
            }
            polish.Body.Add(new CardDivider());
            polish.Body.Add(PolishBackup());
        }
        Body.Children.Add(polish);

        Body.Children.Add(SpendLimitSection());

        ShowPrices();
        ShowSummaries();
        _sttHost.Show(_settings.SttProvider, _settings.SttModel);
        if (_settings.PolishEnabled) _chatHost.Show(_settings.PolishProvider, _settings.PolishModel);
        if (_settings.PolishEnabled) _backupHost.Show(_settings.PolishBackupProvider, _settings.PolishBackupModel);
        LoadModelsIfNeeded();
    }

    /// <summary>
    /// Speech to text's fallbacks, folded under one row (WO-29): the backup asked when a segment is slow or fails, and
    /// on-device recognition standing in while the network is down (see OfflineFallback), with the model's own row
    /// (Download, its progress, Remove) while that's on.
    /// </summary>
    private FoldGroup SttFallbacks()
    {
        var group = new FoldGroup(new CardRow
        {
            Glyph = Glyphs.Shield, Title = FallbacksTitle,
            Help = L("请求太慢或失败时，同时请求备用服务商；断网时，在本机识别。", "A backup provider for when a request is slow or fails, and on-device recognition while the network is down."),
        });
        var sttBackup = new ToggleSwitch { IsOn = _settings.SttBackupEnabled, OnContent = "", OffContent = "", MinWidth = 0 };
        sttBackup.Toggled += (_, _) =>
        {
            // Turning the backup on keeps the group open, to show what it will use.
            if (sttBackup.IsOn) _sttFallbacksOpen = true;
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
            if (_settings.SttBackupProvider != ProviderId.OpenRouter)
            {
                var sttBackupPriceRow = PriceRow(_sttBackupPrice, folded: true);
                _sttBackupPrice.Row = sttBackupPriceRow;
                group.Add(sttBackupPriceRow);
            }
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
        group.IsOpen = _sttFallbacksOpen ?? false;
        group.OpenChanged = open => _sttFallbacksOpen = open;
        _sttFallbacks = group;
        return group;
    }

    /// <summary>
    /// Clean-up's fallbacks, folded under one row as speech to text's are (round 9: one pattern for "when it fails"): the
    /// backup's switch, then what it uses while it's on.
    /// </summary>
    private FoldGroup PolishBackup()
    {
        var group = new FoldGroup(new CardRow { Glyph = Glyphs.Shield, Title = FallbacksTitle });
        var backup = new ToggleSwitch { IsOn = _settings.PolishBackupEnabled, OnContent = "", OffContent = "", MinWidth = 0 };
        backup.Toggled += (_, _) =>
        {
            // Turning the backup on keeps the group open, to show what it will use.
            if (backup.IsOn) _polishBackupOpen = true;
            _settings.PolishBackupEnabled = backup.IsOn;
            _controller.RefreshModelInfo();
        };
        var delay = HedgedPolish.DefaultHedgeDelay.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + L(" 秒", " s");
        group.Add(new CardRow
        {
            Title = BackupTitle,
            Help = L($"首选模型 {delay} 内还没开始输出、或请求失败时，同时请求备用模型，用先出字的那个",
                     $"If the main model hasn't started answering within {delay}, or fails, the backup is asked too and the first to answer wins"),
            Trailing = backup,
        });
        if (_settings.PolishBackupEnabled)
        {
            group.Add(new CardRow
            {
                Title = L("备用服务商", "Backup provider"),
                Trailing = ProviderPicker(_settings.PolishBackupProvider, ProviderIdExtensions.All.Where(p => p.SupportsChat()), id =>
                {
                    _settings.SelectPolishBackupProvider(id);
                    _controller.RefreshModelInfo();
                }),
            });
            _backupRow = new CardRow { Title = L("备用模型 ID", "Backup model ID"), Trailing = _backupField };
            _backupPrice.ModelRow = _backupRow;
            _backupPrice.ModelHelp = () => L("选一个不同厂商的快速模型，两边不容易同时变慢", "Pick a fast model from another vendor so both are rarely slow at once");
            group.Add(_backupRow);
            _backupHost.AddTo(group);
            if (_settings.PolishBackupProvider != ProviderId.OpenRouter)
            {
                var backupPriceRow = PriceRow(_backupPrice, folded: true);
                _backupPrice.Row = backupPriceRow;
                group.Add(backupPriceRow);
            }
        }
        group.IsOpen = _polishBackupOpen ?? false;
        group.OpenChanged = open => _polishBackupOpen = open;
        _polishBackup = group;
        return group;
    }

    /// <summary>
    /// The monthly spending limit: off by default; when on, a reminder in the capsule as this month's spend nears it and
    /// when it reaches it (see <see cref="SpendLimit"/>). It never stops a dictation.
    /// </summary>
    private CardSection SpendLimitSection()
    {
        var section = new CardSection { Title = L("花费", "Spending") };
        var enabled = new ToggleSwitch { IsOn = _settings.SpendLimitEnabled, OnContent = "", OffContent = "", MinWidth = 0 };
        enabled.Toggled += (_, _) => _settings.SpendLimitEnabled = enabled.IsOn;
        var percent = (int)Math.Round(SpendLimit.WarningFraction * 100);
        section.Body.Add(new CardRow
        {
            // What it does is in its "?": a reminder only, never a stop.
            Glyph = Glyphs.Money, Title = L("每月花费上限", "Monthly spending limit"),
            Help = L($"本月花费到上限的 {percent}% 时提醒一次，到上限时再提醒一次，在听写后的录音浮窗里。只是提醒，不会停止或取消听写。只计入知道价格的请求：OpenRouter 的请求，以及在本页填了价格的其他服务商的模型。按本地时间的自然月计算，每月 1 日重新开始；调高上限后，提醒也会重新开始。",
                     $"You're reminded in the capsule after a dictation once this month's spend reaches {percent}% of the limit, and again when it reaches the limit. It's only a reminder: no dictation is stopped or cancelled. Only requests with a known price count: OpenRouter's, and other providers' models you've entered a price for on this page. Months follow your local time and start over on the 1st, and so do the reminders when you raise the limit."),
            Trailing = enabled,
        });
        if (!_settings.SpendLimitEnabled) return section;

        section.Body.Add(new CardDivider());
        var amount = new NumberBox
        {
            Width = 92,
            Minimum = 0,
            Value = _settings.MonthlySpendLimit,
            PlaceholderText = "$",
            NumberFormatter = new Windows.Globalization.NumberFormatting.DecimalFormatter { FractionDigits = 0, IsDecimalPointAlwaysDisplayed = false },
        };
        amount.ValueChanged += (_, e) =>
        {
            if (!double.IsNaN(e.NewValue)) _settings.MonthlySpendLimit = Math.Max(0, e.NewValue);
        };
        var cost = UsageStore.Shared.Ledger.Month(UsageStore.Today).Cost;
        var spent = UsageFormat.Money(cost);
        var limitRow = new CardRow
        {
            Glyph = Glyphs.DataUsage, Title = L("上限", "Limit"),
            Subtitle = L($"本月已花费 {spent}", $"{spent} spent this month"),
            Trailing = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = Space.XS,
                Children =
                {
                    amount,
                    new TextBlock { Text = L("美元/月", "$/month"), VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Secondary },
                },
            },
        };
        if (_settings.MonthlySpendLimit <= 0)
        {
            section.Body.Add(limitRow);
            return section;
        }
        // This month against the limit, a thin bar under its row (round 9 §4.9).
        var over = cost >= _settings.MonthlySpendLimit;
        var bar = new ProgressBar
        {
            Maximum = 1,
            Value = Math.Min(cost / _settings.MonthlySpendLimit, 1),
            Margin = new Thickness(CardRow.TextInsetWithIcon, 0, CardRow.Inset, Space.M),
        };
        if (over) bar.Foreground = Palette.Brush(Tint.Orange);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(bar, limitRow.Subtitle ?? "");
        section.Body.Add(new StackPanel { Children = { limitRow, bar } });
        return section;
    }

    /// <summary>The providers a step uses that have no key yet, each once: the pipeline names them under it, with Add key.</summary>
    private List<ProviderId> MissingKeys()
    {
        var ids = new List<ProviderId>();
        void Need(ProviderId id, bool used)
        {
            if (used && !_settings.IsConfigured(id) && !ids.Contains(id)) ids.Add(id);
        }
        var speech = _settings.SpeechEngine == SpeechEngine.Provider;
        Need(_settings.SttProvider, speech);
        Need(_settings.SttBackupProvider, speech && _settings.SttBackupEnabled);
        Need(_settings.PolishProvider, _settings.PolishEnabled);
        Need(_settings.PolishBackupProvider, _settings.PolishEnabled && _settings.PolishBackupEnabled);
        return ids;
    }

    /// <summary>
    /// The page's hero (round 9 §4.9): what happens to your voice, in four steps from amber to crimson, the brand's two
    /// states at its ends. Speech to text and Clean-up are buttons that land on their section. A step with no key gets a
    /// warning dot, and the providers missing a key are named under the pipeline with Add key, in place of a banner
    /// between the sections.
    /// </summary>
    private Border Pipeline()
    {
        var missing = MissingKeys();
        var steps = new Grid { ColumnSpacing = Space.S, HorizontalAlignment = HorizontalAlignment.Center };
        UIElement speechNode = _settings.SpeechEngine == SpeechEngine.OnDevice
            ? PipelineNode(SymbolMark(Glyphs.Drive), L("设备端", "On-device"), SpeechTitle, false, SpeechTitle)
            : PipelineNode(ProviderMark.Make(_settings.SttProvider, PipelineMarkSide), ShortName(_settings.SttModel, _settings.SttProvider),
                           _settings.SttProvider.DisplayName(), missing.Contains(_settings.SttProvider), SpeechTitle);
        UIElement cleanUpNode = _settings.PolishEnabled
            ? PipelineNode(ProviderMark.Make(_settings.PolishProvider, PipelineMarkSide), ShortName(_settings.PolishModel, _settings.PolishProvider),
                           CleanUpDetail(), missing.Contains(_settings.PolishProvider), CleanUpTitle, _settings.PolishProvider.DisplayName())
            : PipelineNode(SymbolMark(Glyphs.Sparkle), PolishStrength.Off.DisplayName(), CleanUpTitle, false, CleanUpTitle);
        UIElement[] items =
        [
            PipelineEnd(Voice(), UiLines.PipelineVoice),
            PipelineArrow(), speechNode, PipelineArrow(), cleanUpNode, PipelineArrow(),
            PipelineEnd(Caret(), UiLines.PipelineCursor),
        ];
        for (var i = 0; i < items.Length; i++)
        {
            // The two steps share what's left, up to their 200; the ends and arrows take what they need.
            var step = ReferenceEquals(items[i], speechNode) || ReferenceEquals(items[i], cleanUpNode);
            steps.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = step ? new GridLength(1, GridUnitType.Star) : GridLength.Auto,
                MaxWidth = step ? PipelineNodeWidth : double.PositiveInfinity,
            });
            Grid.SetColumn((FrameworkElement)items[i], i);
            steps.Children.Add(items[i]);
        }
        var content = new StackPanel { Spacing = Space.M, Children = { steps } };
        foreach (var id in missing)
        {
            var line = new Grid { ColumnSpacing = Space.S };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = Ui.Icon(Glyphs.Warning, IconSize.Regular, Palette.Brush(Tint.Orange), filled: true);
            icon.VerticalAlignment = VerticalAlignment.Center;
            var text = Ui.Text(L($"{id.DisplayName()} 还没有配置 API Key", $"{id.DisplayName()} has no API key yet"), TextRole.Body, wrap: true);
            text.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(text, 1);
            var add = new Button { Content = L("去填写", "Add key") };
            var target = id;
            add.Click += (_, _) => _window.Land(new SettingsAnchor(SettingsPage.Providers, target.DisplayName()));
            Grid.SetColumn(add, 2);
            line.Children.Add(icon);
            line.Children.Add(text);
            line.Children.Add(add);
            content.Children.Add(line);
        }
        return Card.Feature(content);
    }

    /// <summary>
    /// The clean-up step's line: its strength, then its price in and out per million tokens when it's known ("Standard ·
    /// $0.83 / $4.13"). Not the provider's name, which its mark says and which cut the price in a narrow window.
    /// </summary>
    private string CleanUpDetail()
    {
        var provider = _settings.PolishProvider;
        var model = _settings.PolishModel.Trim();
        var price = provider == ProviderId.OpenRouter ? PriceStore.Shared.Catalog.Price(model) : _settings.CustomPrice(provider, model);
        var strength = _settings.PolishStrength.DisplayName();
        return price is { InputPerMillion: { } input, OutputPerMillion: { } output }
            ? $"{strength} · {UsageFormat.Rate(input)} / {UsageFormat.Rate(output)}"
            : strength;
    }

    /// <summary>A step's mark: a provider's monogram, or a glyph on the neutral tile.</summary>
    internal const double PipelineMarkSide = 28;
    /// <summary>A step's button at most (round 9 §4.9).</summary>
    private const double PipelineNodeWidth = 200;

    /// <summary>
    /// One of the pipeline's two steps: a button on the neutral tile fill, its mark, the model's short name and a line
    /// under it, a warning dot at its corner while its provider has no key, in a column of its own so it never sits on
    /// the name (round 9b). Clicking it lands on its section.
    /// </summary>
    /// <param name="provider">The provider, which the mark shows and Narrator says, when <paramref name="detail"/> doesn't.</param>
    private Button PipelineNode(FrameworkElement mark, string name, string detail, bool warning, string section, string? provider = null)
    {
        var spoken = provider is { } p && p != detail ? $"{p} · {detail}" : detail;
        var nameText = Ui.Text(name, TextRole.Headline);
        nameText.MaxLines = 1;
        nameText.TextTrimming = TextTrimming.CharacterEllipsis;
        var detailText = Ui.Text(detail, TextRole.Caption, Ui.Secondary);
        detailText.MaxLines = 1;
        detailText.TextTrimming = TextTrimming.CharacterEllipsis;
        var texts = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { nameText, detailText } };
        var face = new Grid { ColumnSpacing = Space.S };
        face.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        face.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mark.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(texts, 1);
        face.Children.Add(mark);
        face.Children.Add(texts);
        if (warning)
        {
            face.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var dot = new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 8, Height = 8,
                Fill = Palette.Brush(Tint.Orange),
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
            };
            Grid.SetColumn(dot, 2);
            face.Children.Add(dot);
        }
        var button = new Button
        {
            Content = face,
            Padding = new Thickness(Space.S),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(Radius.KeycapLarge),
            BorderThickness = new Thickness(0),
        };
        button.Loaded += (_, _) => button.Background = Brand.TileBrush(Brand.ThemeOf(button));
        button.ActualThemeChanged += (_, _) => button.Background = Brand.TileBrush(Brand.ThemeOf(button));
        ToolTipService.SetToolTip(button, spoken);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"{spoken}, {name}");
        if (warning) Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(button, L("未配置", "Not set"));
        button.Click += (_, _) => _window.Land(new SettingsAnchor(SettingsPage.Models, section));
        return button;
    }

    /// <summary>A step's mark when it isn't a provider's: a glyph on the neutral tile, the size of a provider's mark.</summary>
    private static Border SymbolMark(string glyph)
    {
        var tile = new Border
        {
            Width = PipelineMarkSide,
            Height = PipelineMarkSide,
            CornerRadius = new CornerRadius(Radius.Tile),
            Child = Ui.Icon(glyph, IconSize.Medium, Ui.Secondary),
        };
        tile.Loaded += (_, _) => tile.Background = Brand.TileBrush(Brand.ThemeOf(tile));
        tile.ActualThemeChanged += (_, _) => tile.Background = Brand.TileBrush(Brand.ThemeOf(tile));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(tile, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return tile;
    }

    /// <summary>Where the pipeline starts (your voice, in amber) or ends (your cursor, in crimson): a mark over a caption.</summary>
    private static StackPanel PipelineEnd(FrameworkElement mark, string label)
    {
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        var caption = Ui.Text(label, TextRole.Caption, Ui.Secondary);
        caption.MaxLines = 1;
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        var end = new StackPanel { Spacing = Space.XS, VerticalAlignment = VerticalAlignment.Center, Children = { mark, caption } };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(end, label);
        return end;
    }

    /// <summary>Your voice: the logo's three bars in amber (its caret left out), centred, as macOS' waveform.</summary>
    private static VoiceBars Voice()
    {
        var bars = new VoiceBars
        {
            TileSize = IconSize.Hero,
            Width = IconSize.Hero,
            Height = IconSize.Hero,
            BarBrush = Brand.VoiceBrush,
            CaretBrush = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        // The bars sit left of the tile's middle, the caret's room beside them: moved over by the middle bar's offset.
        bars.RenderTransform = new TranslateTransform { X = (0.5 - Logo.Bars[1].X) * IconSize.Hero };
        return bars;
    }

    /// <summary>Your cursor, as macOS draws it: a crimson "A" and the caret after it, the logo's capsule.</summary>
    private static StackPanel Caret()
    {
        var letter = Ui.Text("A", TextRole.Title3, Brand.CaretBrush);
        letter.VerticalAlignment = VerticalAlignment.Center;
        var bar = new Microsoft.UI.Xaml.Shapes.Rectangle
        {
            Width = 3, Height = IconSize.Hero, RadiusX = 1.5, RadiusY = 1.5, Fill = Brand.CaretBrush,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var caret = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { letter, bar } };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(caret, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return caret;
    }

    private static FontIcon PipelineArrow()
    {
        var arrow = Ui.Icon(Glyphs.ArrowRight, IconSize.Small, Ui.Tertiary);
        arrow.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(arrow, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return arrow;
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
    /// Clean up with AI (round 9 §4.9): the strength as four segments on the row's second line, at the text column as
    /// macOS draws them (round 9b: a SelectorBar read as the page's tabs), with a sample of what each does under them,
    /// which takes the place of the line that said it.
    /// </summary>
    private StackPanel StrengthRow()
    {
        var row = new CardRow { Glyph = Glyphs.Sparkle, Title = L("用 AI 整理文字", "Clean up with AI"), Help = StrengthHelp };
        var strengths = PolishStrengths.All;
        var selector = new SegmentedChoice(strengths.Select(s => s.DisplayName()).ToList(),
            Math.Max(0, Array.IndexOf(strengths, _settings.PolishStrength)), L("用 AI 整理文字", "Clean up with AI"))
        {
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var sample = StrengthSample(_settings.PolishStrength);
        var panel = new StackPanel
        {
            Spacing = Space.S,
            Padding = new Thickness(CardRow.TextInsetWithIcon, 0, CardRow.Inset, Space.M),
            Children = { selector, sample },
        };
        selector.SelectionChanged = index =>
        {
            if (index < 0 || index >= strengths.Length) return;
            var strength = strengths[index];
            panel.Children[1] = StrengthSample(strength);
            if (strength != _settings.PolishStrength) _settings.PolishStrength = strength;
        };
        return new StackPanel { Children = { row, panel } };
    }

    /// <summary>
    /// What a clean-up strength does, shown on one fixed sentence (round 9 §4.9, "settings that teach"): Off shows it as
    /// said; the others show their result with the words they drop struck through in grey, as History shows a change.
    /// The sentences are fixed pairs (<see cref="UiLines"/>), not a model's output.
    /// </summary>
    private static TextBlock StrengthSample(PolishStrength strength)
    {
        var result = strength switch
        {
            PolishStrength.Off => UiLines.StrengthSampleRaw,
            PolishStrength.Polished => UiLines.StrengthSamplePolished,
            _ => UiLines.StrengthSampleLight,
        };
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
        Ui.Style(text, TextRole.Reading);
        var segments = strength == PolishStrength.Off ? null : CleanupDiff.Diff(UiLines.StrengthSampleRaw, result);
        if (segments == null)
        {
            text.Text = result;
        }
        else
        {
            for (var i = 0; i < segments.Count; i++)
            {
                var run = new Microsoft.UI.Xaml.Documents.Run { Text = segments[i].Text };
                if (segments[i].Kind == CleanupDiff.Kind.Removed)
                {
                    run.Foreground = Ui.Secondary;
                    run.TextDecorations = global::Windows.UI.Text.TextDecorations.Strikethrough;
                }
                text.Inlines.Add(run);
                if (HistoryPage.GapAfter(segments, i)) text.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = " " });
            }
        }
        // The strike-through is visual only: Narrator reads the result, then what the strength does.
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(text, result);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(text, StrengthSubtitle(strength));
        return text;
    }

    /// <summary>What the clean-up does at <paramref name="strength"/>, in a line.</summary>
    private static string StrengthSubtitle(PolishStrength strength) => strength switch
    {
        PolishStrength.Off => L("按识别结果直接插入", "Text goes in as recognised"),
        PolishStrength.Light => L("只修标点、口头禅和明确的口误", "Only punctuation, fillers and clear slips"),
        PolishStrength.Polished => L("把口语顺成书面文字，意思不变", "Smooths speech into written prose, same meaning"),
        _ => L("去掉口头禅和自我修正，自动分段、整理成列表", "Removes fillers and false starts, adds paragraphs and lists"),
    };

    private static string StrengthHelp =>
        L("轻度：改标点和大小写，去掉口头禅、结巴和明确的自我修正，修正有把握的识别错误，其余照你说的。标准：还会处理没说「不对」的改口和说话时的赘词，补好因此断开的句子，分段、整理成列表。润色：还会把啰嗦的口语改得简洁通顺、修正语法，读起来像写的一样；意思、事实、数字和名字不变，也不添内容。在「应用」页可以给某个应用单独设置。",
          "Light: punctuation and capitalisation, fillers, stutters and explicit self-corrections, and recognition errors it's sure of; the rest as you said it. Standard: also corrections without a “no wait” and verbal padding, mends what that leaves broken, and adds paragraphs and lists. Polished: also tightens wordy speech and fixes grammar so it reads as written, keeping your meaning and every fact, number and name, and adding nothing. Apps can have their own on the Apps page.");

    /// <summary>
    /// A step's provider as a drop-down: in a fold's Backup provider row, as wide as the model's field under it (round 9b:
    /// one left edge for the column), and in a model chip's picker (<paramref name="wide"/> false: its own width there).
    /// </summary>
    internal static DropDownButton ProviderPicker(ProviderId selection, IEnumerable<ProviderId> options, Action<ProviderId> onSelect, bool wide = true)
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
        var button = new DropDownButton { Content = selection.DisplayName(), Flyout = flyout };
        if (wide)
        {
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            ColumnWidth.FollowRow(button, width => button.Width = width);
        }
        return button;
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
                row.Subtitle = $"{store.Model.DisplayName} · {size}";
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
                row.Subtitle = $"{store.Model.DisplayName} · {size}";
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
            _backupField.SetModels([]);
            _ = Load(_settings.PolishBackupProvider, false, backupKey, () => _backupKey, _backupField.SetModels);
        }
    }

    private async Task Load(ProviderId id, bool speech, string key, Func<string?> currentKey, Action<IReadOnlyList<ModelInfo>> setModels)
    {
        var models = await LoadModels(id, speech);
        if (currentKey() == key) setModels(models);
    }

    private async Task<List<ModelInfo>> LoadModels(ProviderId id, bool speech)
    {
        // The snapshots' key is a placeholder (scripts/ci/run_snapshots.py) that must never be sent, and the list isn't drawn.
        if (UISnapshots.Active || _settings.Endpoint(id) is not { } endpoint) return [];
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
/// A step's provider and model as one chip (round 9b, in place of the provider's drop-down over the model's field and
/// its list button): the provider's mark, the model's short name and the provider under it, on the neutral tile as the
/// pipeline's steps draw them, one control of the wide column. It opens a picker that holds all three: the provider's
/// drop-down, a field that searches the provider's models or takes any model ID, and the list, the current model
/// selected; "Use '…'" at its end, or Enter, takes what's typed as it is. Picking a provider draws the page again, and
/// the picker opens again on that provider's models.
/// </summary>
internal sealed class ModelChip : UserControl
{
    private const double PickerWidth = 360;
    private const double ListHeight = 280;

    private readonly ProviderId[] _options;
    private readonly Action<ProviderId> _selectProvider;
    private readonly Button _button = new();
    private readonly Flyout _flyout = new();
    private readonly Grid _face = new() { ColumnSpacing = Space.S };
    private readonly TextBlock _name = Ui.Text("", TextRole.Body);
    private readonly TextBlock _providerName = Ui.Text("", TextRole.Caption, Ui.Secondary);
    private readonly Grid _providerRow = new() { ColumnSpacing = Space.S };
    private readonly TextBox _query = new() { PlaceholderText = L("搜索或输入模型 ID", "Search or type a model ID") };
    private readonly ListView _list = new()
    {
        SelectionMode = ListViewSelectionMode.Single,
        IsItemClickEnabled = true,
        MaxHeight = ListHeight,
    };
    private readonly TextBlock _empty = Ui.Text(L("填写 API Key 后可浏览模型", "Add an API key to browse models"), TextRole.Caption, Ui.Secondary);
    private readonly Button _use = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Left,
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        BorderThickness = new Thickness(0),
    };
    private FrameworkElement? _mark;
    private IReadOnlyList<ModelInfo> _models = [];
    private ProviderId _provider;
    private string _model = "";
    /// <summary>A provider was picked in the picker: open it again once the page has drawn the chip in its new row.</summary>
    private bool _reopen;
    private bool _setting;

    /// <summary>Told the model ID picked or typed.</summary>
    public Action<string>? ModelChosen;

    public ModelChip(IEnumerable<ProviderId> options, Action<ProviderId> selectProvider)
    {
        _options = options.ToArray();
        _selectProvider = selectProvider;

        _name.MaxLines = 1;
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        _providerName.MaxLines = 1;
        _providerName.TextTrimming = TextTrimming.CharacterEllipsis;
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _name, _providerName } };
        var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Small, Ui.Secondary);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        chevron.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        chevron.RenderTransform = new RotateTransform { Angle = 90 };
        _face.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _face.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _face.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(chevron, 2);
        _face.Children.Add(texts);
        _face.Children.Add(chevron);

        _button.Content = _face;
        _button.Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS);
        _button.HorizontalAlignment = HorizontalAlignment.Stretch;
        _button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _button.CornerRadius = new CornerRadius(Radius.KeycapLarge);
        _button.BorderThickness = new Thickness(0);
        _button.Loaded += (_, _) => _button.Background = Brand.TileBrush(Brand.ThemeOf(_button));
        _button.ActualThemeChanged += (_, _) => _button.Background = Brand.TileBrush(Brand.ThemeOf(_button));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_button, L("选择服务商和模型", "Choose the provider and the model"));

        // The picker: the provider, the field, the list, and "Use '…'".
        _providerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _providerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var providerLabel = Ui.Text(L("服务商", "Provider"), TextRole.Body, Ui.Secondary);
        providerLabel.VerticalAlignment = VerticalAlignment.Center;
        _providerRow.Children.Add(providerLabel);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_query, L("搜索或输入模型 ID", "Search or type a model ID"));
        _query.TextChanged += (_, _) =>
        {
            if (!_setting) Filter();
        };
        _query.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Enter) return;
            e.Handled = true;
            Use(_query.Text.Trim());
        };
        _list.ItemClick += (_, e) =>
        {
            if (e.ClickedItem is string id) Use(id);
        };
        _use.Click += (_, _) => Use(_query.Text.Trim());
        _flyout.Content = new StackPanel
        {
            Width = PickerWidth,
            Spacing = Space.S,
            Children = { _providerRow, _query, _empty, _list, _use },
        };
        _flyout.Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight;
        _flyout.Opened += (_, _) =>
        {
            // The field holds the current model as it opens, all of it selected to type over, and the list is whole.
            _setting = true;
            _query.Text = _model;
            _setting = false;
            Filter();
            _query.Focus(FocusState.Programmatic);
            _query.SelectAll();
        };
        _button.Flyout = _flyout;

        ColumnWidth.FollowRow(this, width => Width = width);
        // A provider picked in the picker drew the page again: open the picker again where the chip now is.
        Loaded += (_, _) =>
        {
            if (!_reopen) return;
            _reopen = false;
            _flyout.ShowAt(_button);
        };
        Content = _button;
    }

    /// <summary>Shows the step's provider and model on the chip.</summary>
    public void Show(ProviderId provider, string model)
    {
        _provider = provider;
        _model = model.Trim();
        if (_mark != null) _face.Children.Remove(_mark);
        _mark = ProviderMark.Make(provider, ModelsPage.PipelineMarkSide);
        _mark.VerticalAlignment = VerticalAlignment.Center;
        _face.Children.Add(_mark);
        _name.Text = ModelsPage.ShortName(_model, provider);
        _providerName.Text = provider.DisplayName();
        // The whole ID, which the chip shortens.
        ToolTipService.SetToolTip(_button, _model.Length == 0 ? provider.DisplayName() : $"{provider.DisplayName()} · {_model}");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_button, L($"模型：{provider.DisplayName()}，{_model}", $"Model: {provider.DisplayName()}, {_model}"));
        // The provider's drop-down, for the provider shown.
        if (_providerRow.Children.Count > 1) _providerRow.Children.RemoveAt(1);
        var picker = ModelsPage.ProviderPicker(provider, _options, id =>
        {
            if (id == _provider) return;
            _reopen = true;
            _flyout.Hide();
            _selectProvider(id);
        }, wide: false);
        Grid.SetColumn(picker, 1);
        _providerRow.Children.Add(picker);
    }

    /// <summary>The provider's models, which the picker lists (all of them while it opens, then those matching what's typed).</summary>
    public void SetModels(IReadOnlyList<ModelInfo> models)
    {
        _models = models;
        if (_flyout.IsOpen) Filter();
    }

    private void Filter()
    {
        var typed = _query.Text.Trim();
        var all = _models.Select(m => m.Id).ToList();
        var shown = typed.Length == 0 || typed == _model
            ? all
            : all.Where(id => id.Contains(typed, StringComparison.OrdinalIgnoreCase)).ToList();
        _list.ItemsSource = shown;
        _list.SelectedIndex = shown.IndexOf(_model);
        _list.Visibility = shown.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _empty.Visibility = _models.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        // What's typed, when it isn't the current model or one listed, taken as it is.
        var custom = typed.Length > 0 && typed != _model && !all.Contains(typed);
        _use.Content = L($"使用「{typed}」", $"Use “{typed}”");
        _use.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Use(string id)
    {
        if (id.Length == 0) return;
        _flyout.Hide();
        if (id == _model) return;
        Show(_provider, id);
        ModelChosen?.Invoke(id);
    }
}

/// <summary>
/// A choice of a few options as segments, as macOS draws a segmented control (round 9b): the options side by side on
/// the neutral tile, the chosen one raised on the card's fill and stroke. For Engine and Clean up with AI, which a
/// drop-down and a SelectorBar drew as a list and as the page's tabs. Each segment is a button; Narrator hears which is
/// chosen as its status.
/// </summary>
internal sealed class SegmentedChoice : UserControl
{
    private readonly List<Button> _segments = [];
    private int _selected;

    /// <summary>Told the index picked.</summary>
    public Action<int>? SelectionChanged;

    public SegmentedChoice(IReadOnlyList<string> labels, int selected, string name)
    {
        _selected = selected;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        for (var i = 0; i < labels.Count; i++)
        {
            var index = i;
            var segment = new Button
            {
                Content = labels[i],
                MinWidth = 0,
                MinHeight = 0,
                Padding = new Thickness(Space.M, Space.XS, Space.M, Space.XS),
                CornerRadius = new CornerRadius(Radius.Control),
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
        var track = new Border
        {
            Padding = new Thickness(2),
            CornerRadius = new CornerRadius(Radius.Overlay),
            Child = row,
        };
        track.Loaded += (_, _) => track.Background = Brand.TileBrush(Brand.ThemeOf(track));
        track.ActualThemeChanged += (_, _) => track.Background = Brand.TileBrush(Brand.ThemeOf(track));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, name);
        Content = track;
        Apply();
    }

    private void Apply()
    {
        for (var i = 0; i < _segments.Count; i++)
        {
            var segment = _segments[i];
            var chosen = i == _selected;
            segment.Background = chosen ? Palette.Theme("CardBackgroundFillColorDefaultBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            segment.BorderBrush = chosen ? Palette.Theme("CardStrokeColorDefaultBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            segment.BorderThickness = new Thickness(1);
            segment.Foreground = chosen ? Ui.Primary : Ui.Secondary;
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
    /// The model's row: an OpenRouter model's price is the caption under it, and where that price comes from joins the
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
            var price = catalog.Price(model);
            var help = catalog.IsEmpty
                ? L("正在从 OpenRouter 获取最新价格…", "Getting the latest prices from OpenRouter…")
                : L($"OpenRouter 实时价格，更新于 {Formatting.ShortStamp(catalog.FetchedAt)}。实际按每次请求的扣费计算。",
                    $"Live from OpenRouter, updated {Formatting.ShortStamp(catalog.FetchedAt)}. Each request counts what OpenRouter billed.");
            if (Row != null) Row.Help = help;
            string? text;
            // A speech model is billed as OpenRouter charges it, which a caption can't say ahead: nothing under it (round 9).
            if (_speech) text = null;
            else if (price is { } p)
                text = L($"输入 {UsageFormat.Rate(p.InputPerMillion ?? 0)} · 输出 {UsageFormat.Rate(p.OutputPerMillion ?? 0)} / 百万 token",
                         $"In {UsageFormat.Rate(p.InputPerMillion ?? 0)} · Out {UsageFormat.Rate(p.OutputPerMillion ?? 0)} / 1M tokens");
            else text = model.Length == 0 ? null : L("OpenRouter 没有列出这个模型", "Not listed on OpenRouter");
            if (ModelRow != null)
            {
                ModelRow.Subtitle = text;
                ModelRow.Help = Joined(ModelHelp?.Invoke(), help);
            }
            Content = Ui.Text(text ?? "—", TextRole.Caption, Ui.Secondary);
            IsEnabled = true;
            return;
        }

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
        var current = _settings.CustomPrice(provider, model);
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
            _row.Trailing = Ui.Text(L("自动（按价格）", "Automatic (by price)"), TextRole.Caption, Ui.Secondary);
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
        // The wide column's width, as the model's above it (round 9b: one left edge for the column).
        var picker = new DropDownButton
        {
            Content = chosen is null ? automatic : Label(chosen),
            Flyout = flyout,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        ColumnWidth.FollowRow(picker, width => picker.Width = width);
        _row.Trailing = picker;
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
        return slash < 0 ? host.Name : host.Name + " · " + tag[(slash + 1)..];
    }

    /// <summary>"DeepInfra · turbo — $0.15 / 1M in · 98% up"</summary>
    private string Detail(ModelHost host)
    {
        var parts = new List<string>();
        if (host.InputPrice is { } price)
            parts.Add(L($"输入 {UsageFormat.Rate(price * 1_000_000)} / 百万", $"{UsageFormat.Rate(price * 1_000_000)} / 1M in"));
        if (host.Uptime is { } uptime && uptime < 99.5) parts.Add(L($"可用率 {(int)uptime}%", $"{(int)uptime}% up"));
        return Label(host.Tag) + (parts.Count == 0 ? "" : " — " + string.Join(" · ", parts));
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
    public FoldGroup(CardRow header, Control? control = null)
    {
        _header = header;
        _glyph.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        _glyph.RenderTransform = _turn;
        _chevron = new Button
        {
            Content = _glyph,
            Padding = new Thickness(Space.S),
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
        Content = new StackPanel { Children = { header, _rows } };
        Loaded += (_, _) =>
        {
            if (!_sheet && Sheet.IsOn(this)) UseSheetLook();
        };
        Apply();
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
    /// Gives <paramref name="apply"/> a wide control's width: 280 wherever there's room, narrower by what its row loses
    /// below that, down to <see cref="WideMinimum"/>. In a row's Auto column a control is offered any width, so it
    /// follows the row's instead, looked up on every Loaded: a page drawn again puts the control in a new row.
    /// </summary>
    public static void FollowRow(FrameworkElement element, Action<double> apply)
    {
        CardRow? row = null;
        void Fit(double rowWidth)
        {
            if (rowWidth > 0) apply(Math.Clamp(rowWidth - RowReserve, WideMinimum, Wide));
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
