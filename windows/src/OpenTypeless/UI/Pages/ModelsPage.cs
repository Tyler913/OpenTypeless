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
/// The Models page as a quiet sheet of one column (round 11 §4), as macOS draws it: a section for each step of the
/// pipeline, speech to text then clean-up, each led by the model it uses (<see cref="StepRow"/>: the provider's mark, the
/// model's short name, the provider and its price under it, Change opening the picker), then the step's few everyday
/// settings, and everything else (hosts, prices to enter, backups, offline recognition) folded under the step's More
/// options. A provider a step uses without a key is a flat warning above the steps, with Add key; spending comes last.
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
    private readonly ModelField _backupField = new(speech: false);
    private readonly ModelField _sttBackupField = new(speech: true);
    private string? _sttKey, _chatKey, _backupKey, _sttBackupKey;
    /// <summary>The rows that lead the two steps, and the backups' model rows; the chips and fields are taken out of them before a new render.</summary>
    private StepRow? _sttStep, _chatStep;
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
        // A landing on a step's Model lights its row and focuses its Change (round 11: the row's title is the model).
        _sttChip.LandsAs(ModelTitle);
        _chatChip.LandsAs(ModelTitle);
        _sttChip.ModelChosen = text =>
        {
            _settings.SttModel = text;
            _sttStep?.ShowName(ShortName(text, _settings.SttProvider));
            _sttPrice.Show(_settings.SttProvider, text);
            _sttHost.Show(_settings.SttProvider, text);
        };
        _chatChip.ModelChosen = text =>
        {
            _settings.PolishModel = text;
            _chatStep?.ShowName(ShortName(text, _settings.PolishProvider));
            _chatPrice.Show(_settings.PolishProvider, text);
            _chatHost.Show(_settings.PolishProvider, text);
            _controller.RefreshModelInfo();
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
        // The backup's host is in clean-up's More options summary.
        _backupHost.Changed = ShowSummaries;
        MastheadSubtitle = PageHue.Subtitle(SettingsPage.Models);
        // The page's one quiet action (round 11 §1): the keys are another page's.
        Accessory = Sheet.Link(KeysLink, () => _window.Navigate(SettingsPage.Providers));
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

    private void OnPricesChanged() => DispatcherQueue.TryEnqueue(ShowPrices);

    private void ShowPrices()
    {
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
        ? L("你的词汇表会作为拼写提示一起发给这个模型", "Your vocabulary is sent to this model as spelling hints")
        : L("这个模型不接收词汇提示，词汇表只用于文字整理", "This model takes no vocabulary hints; your vocabulary is used in clean-up only");

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is { } name && StructuralProperties.Contains(name)) DispatcherQueue.TryEnqueue(Render);
    }

    private static string SpeechTitle => L("语音转文字", "Speech to text");
    private static string CleanUpTitle => L("文字整理", "Clean-up");
    private static string ModelTitle => L("模型", "Model");
    private static string MoreTitle => L("更多选项", "More options");
    private static string BackupTitle => L("太慢或失败时用备用", "Backup when slow or failing");
    private static string KeysLink => L("API Key 在「服务商」页", "API keys are in Providers");

    /// <summary>The rows inside each More options, by title: a landing on one of them opens its fold first.</summary>
    private static string[] SttMoreRows =>
        [L("托管方", "Host"), L("价格", "Price"), BackupTitle, L("备用服务商", "Backup provider"), L("备用模型 ID", "Backup model ID"),
         L("离线时用本机识别", "Use on-device recognition when offline"), L("语音模型", "Speech model")];

    private static string[] PolishMoreRows =>
        [L("托管方", "Host"), L("价格", "Price"), BackupTitle, L("备用服务商", "Backup provider"), L("备用模型 ID", "Backup model ID")];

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

    /// <summary>What each More options says while it's closed: the backup's model or that there's none, and offline recognition.</summary>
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
            _sttMore.Summary = string.Join(" · ", parts);
        }
        if (_polishMore != null)
        {
            // As speech to text's say it, then, for an OpenRouter backup, its host ("Backup: deepseek-v4.1-flash · Automatic host").
            if (!_settings.PolishBackupEnabled)
            {
                _polishMore.Summary = L("无备用", "No backup");
            }
            else
            {
                var name = ShortName(_settings.PolishBackupModel, _settings.PolishBackupProvider);
                var parts = new List<string> { L($"备用：{name}", $"Backup: {name}") };
                if (_settings.PolishBackupProvider == ProviderId.OpenRouter)
                {
                    parts.Add(_settings.OpenRouterHost(_settings.PolishBackupModel.Trim()) is { } host
                        ? L($"托管方：{host}", $"Host: {host}")
                        : L("自动选择托管方", "Automatic host"));
                }
                _polishMore.Summary = string.Join(" · ", parts);
            }
        }
    }

    private void Render()
    {
        Body.Children.Clear();
        // The chips and fields survive re-renders (they keep focus and caret, and a chip its picker); release them from
        // their old rows first.
        foreach (var step in new[] { _sttStep, _chatStep })
        {
            if (step != null) step.Row.Trailing = null;
        }
        foreach (var row in new[] { _backupRow, _sttBackupRow })
        {
            if (row != null) row.Trailing = null;
        }
        _sttStep = null;
        _chatStep = null;
        _backupRow = null;
        _sttBackupRow = null;
        foreach (var editor in new[] { _sttPrice, _chatPrice, _backupPrice, _sttBackupPrice })
        {
            if (editor.Row != null) editor.Row.Trailing = null;
            editor.Row = null;
            editor.ModelRow = null;
            editor.ModelLead = null;
        }
        foreach (var picker in new[] { _sttHost, _chatHost, _backupHost }) picker.Detach();
        _sttMore = null;
        _polishMore = null;
        _sttChip.Show(_settings.SttProvider, _settings.SttModel);
        _chatChip.Show(_settings.PolishProvider, _settings.PolishModel);
        _backupField.Text = _settings.PolishBackupModel;
        _sttBackupField.Text = _settings.SttBackupModel;

        // The providers the steps use with no key yet: one flat warning naming them all, above the steps, its Add key
        // landing on the first (round 11a M6: one hairline box, not one per provider), as macOS draws it.
        var missing = MissingKeys();
        if (missing.Count > 0)
        {
            var add = new Button { Content = missing.Count > 1 ? L("去填写", "Add keys") : L("去填写", "Add key") };
            var target = missing[0];
            add.Click += (_, _) => _window.Land(new SettingsAnchor(SettingsPage.Providers, target.DisplayName()));
            Sheet.Shape(add);
            Body.Children.Add(new Banner(Glyphs.Warning, Tint.Orange, MissingKeysLine(missing), add));
        }

        // 3.0: two columns on a wide window, speech to text and the spending limit on the left, clean-up on the right;
        // one column, clean-up second, on a narrow one (as macOS).
        var columns = new SheetColumns();
        columns.Left.Add(SpeechSection());
        columns.Right.Add(CleanUpSection());
        columns.Last.Add(SpendLimitSection());
        UseColumns(columns);

        ShowPrices();
        ShowSummaries();
        _sttHost.Show(_settings.SttProvider, _settings.SttModel);
        if (_settings.PolishEnabled) _chatHost.Show(_settings.PolishProvider, _settings.PolishModel);
        if (_settings.PolishEnabled) _backupHost.Show(_settings.PolishBackupProvider, _settings.PolishBackupModel);
        LoadModelsIfNeeded();
    }

    private CardSection SpeechSection()
    {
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
        if (onDevice)
        {
            stt.Body.Add(new StepRow(SymbolMark(Glyphs.Drive), new CardRow
            {
                Title = L("本机", "On-device"),
                Subtitle = L("免费、离线，但不如云端模型准确。", "Free and offline; less accurate than cloud models."),
            }));
        }
        else
        {
            _sttStep = new StepRow(ProviderMark.Make(_settings.SttModel, _settings.SttProvider, StepRow.MarkSide), new CardRow
            {
                Title = ShortName(_settings.SttModel, _settings.SttProvider),
                Trailing = _sttChip,
            });
            _sttPrice.ModelRow = _sttStep.Row;
            _sttPrice.ModelLead = _settings.SttProvider.DisplayName();
            _sttPrice.ModelHelp = VocabularyHintNote;
            stt.Body.Add(_sttStep);
        }
        // The engine as the sheet's pop-up (round 11 §2), as macOS draws it.
        var engine = new ComboBox { MinWidth = 0 };
        engine.Items.Add(L("服务商", "Provider"));
        engine.Items.Add(L("本机", "On-device"));
        engine.SelectedIndex = onDevice ? 1 : 0;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(engine, L("转写方式", "Engine"));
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
            Glyph = Glyphs.Speech, Title = L("转写方式", "Engine"),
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
        var polish = new CardSection { Title = CleanUpTitle };
        // The model stays in view while clean-up is off (keeping its value), and says so under its name.
        var mark = ProviderMark.Make(_settings.PolishModel, _settings.PolishProvider, StepRow.MarkSide);
        if (!_settings.PolishEnabled) mark.Opacity = 0.5;
        _chatStep = new StepRow(mark, new CardRow
        {
            Title = ShortName(_settings.PolishModel, _settings.PolishProvider),
            Trailing = _chatChip,
        });
        _chatPrice.ModelRow = _chatStep.Row;
        _chatPrice.ModelLead = _settings.PolishEnabled
            ? _settings.PolishProvider.DisplayName()
            : $"{_settings.PolishProvider.DisplayName()} · {PolishStrength.Off.DisplayName()}";
        _chatPrice.ModelPriceShown = _settings.PolishEnabled;
        _chatPrice.ModelHelp = () => _settings.PolishProvider.MinimisesReasoning()
            ? L("推理会自动关闭或降到最低，以减少延迟", "Reasoning is turned off or minimised for speed") : null;
        polish.Body.Add(_chatStep);
        polish.Body.Add(StrengthRow());
        // Off: the host, the price and the backup are hidden, and keep their values.
        if (_settings.PolishEnabled) polish.Body.Add(PolishMore());
        return polish;
    }

    /// <summary>
    /// Clean-up's More options, folded under one row as speech to text's are: OpenRouter's host (or the price to enter
    /// for another provider), then the backup's switch and what it uses while it's on.
    /// </summary>
    private FoldGroup PolishMore()
    {
        var group = new FoldGroup(new CardRow { Glyph = Glyphs.Settings, Title = MoreTitle });
        if (_settings.PolishProvider == ProviderId.OpenRouter) _chatHost.AddTo(group);
        else group.Add(PriceRow(_chatPrice));
        var backup = new ToggleSwitch { IsOn = _settings.PolishBackupEnabled, OnContent = "", OffContent = "", MinWidth = 0 };
        backup.Toggled += (_, _) =>
        {
            // Turning the backup on keeps the fold open, to show what it will use.
            if (backup.IsOn) _polishMoreOpen = true;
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
            if (_settings.PolishBackupProvider != ProviderId.OpenRouter) group.Add(PriceRow(_backupPrice));
        }
        group.IsOpen = _polishMoreOpen ?? false;
        group.OpenChanged = open => _polishMoreOpen = open;
        _polishMore = group;
        return group;
    }

    /// <summary>
    /// The monthly spending limit: off by default; when on, a reminder in the capsule as this month's spend nears it and
    /// when it reaches it (see <see cref="SpendLimit"/>). It never stops a dictation. Under it, where the prices come from
    /// (round 11 §4: a price note at the page's end).
    /// </summary>
    private CardSection SpendLimitSection()
    {
        var section = new CardSection
        {
            Title = L("花费", "Spending"),
            Footer = L("OpenRouter 的价格实时更新；其他服务商的价格在各步骤的「更多选项」里填写。",
                       "OpenRouter's prices are live; enter other providers' prices under each step's More options."),
        };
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

        var amount = new NumberBox
        {
            Width = 80,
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
            // The figure with its unit inside one filled field (round 11 §2), as General's numbers.
            Trailing = Sheet.UnitField(amount, L("美元/月", "$/month")),
        };
        if (_settings.MonthlySpendLimit <= 0)
        {
            section.Body.Add(limitRow);
            return section;
        }
        // This month against the limit, a thin bar under its row (round 9 §4.9), in the sheet's calm green.
        var over = cost >= _settings.MonthlySpendLimit;
        var bar = new ProgressBar
        {
            Maximum = 1,
            Value = Math.Min(cost / _settings.MonthlySpendLimit, 1),
            Margin = new Thickness(0, 0, 0, Space.S),
            Foreground = over ? Brand.WarningBrush : Brand.Theme("SheetAccentBrush", "AccentFillColorDefaultBrush"),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(bar, limitRow.Subtitle ?? "");
        section.Body.Add(new StackPanel { Children = { limitRow, bar } });
        return section;
    }

    /// <summary>"OpenRouter has no API key yet", "OpenRouter and Groq have no API key yet", or for more the count and the names.</summary>
    internal static string MissingKeysLine(List<ProviderId> ids)
    {
        var names = ids.Select(id => id.DisplayName()).ToList();
        if (names.Count == 1) return L($"{names[0]} 还没有配置 API Key", $"{names[0]} has no API key yet");
        if (names.Count == 2) return L($"{names[0]} 和 {names[1]} 还没有配置 API Key", $"{names[0]} and {names[1]} have no API key yet");
        var count = names.Count;
        var list = string.Join(L("、", ", "), names);
        return L($"{count} 个服务商还没有配置 API Key：{list}", $"{count} providers have no API key yet: {list}");
    }

    /// <summary>The providers a step uses that have no key yet, each once: named in the one warning above the steps.</summary>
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

    /// <summary>A step's mark when it isn't a provider's: a glyph on the sheet's control fill, the size of a provider's mark.</summary>
    private static Border SymbolMark(string glyph)
    {
        var tile = new Border
        {
            Width = StepRow.MarkSide,
            Height = StepRow.MarkSide,
            CornerRadius = new CornerRadius(Radius.Tile),
            Background = Sheet.ControlFillBrush,
            Child = Ui.Icon(glyph, IconSize.Medium, Sheet.SecondaryBrush),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(tile, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return tile;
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
    /// Clean up with AI (round 9 §4.9): the strength as four segments at the row's end, as macOS draws them, with a sample
    /// of what each does under the row, which takes the place of the line that said it.
    /// </summary>
    private StackPanel StrengthRow()
    {
        var strengths = PolishStrengths.All;
        var selector = new SegmentedChoice(strengths.Select(s => s.DisplayName()).ToList(),
            Math.Max(0, Array.IndexOf(strengths, _settings.PolishStrength)), L("用 AI 整理文字", "Clean up with AI"));
        var row = new CardRow { Glyph = Glyphs.Sparkle, Title = L("用 AI 整理文字", "Clean up with AI"), Help = StrengthHelp, Trailing = selector };
        var sample = StrengthSample(_settings.PolishStrength);
        var panel = new StackPanel { Children = { row, sample } };
        sample.Margin = new Thickness(0, 0, 0, Space.S);
        selector.SelectionChanged = index =>
        {
            if (index < 0 || index >= strengths.Length) return;
            var strength = strengths[index];
            var next = StrengthSample(strength);
            next.Margin = new Thickness(0, 0, 0, Space.S);
            panel.Children[1] = next;
            if (strength != _settings.PolishStrength) _settings.PolishStrength = strength;
        };
        return panel;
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
            PolishStrength.Standard => UiLines.StrengthSampleStandard,
            PolishStrength.Polished => UiLines.StrengthSamplePolished,
            _ => UiLines.StrengthSampleLight,
        };
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Sheet.PrimaryBrush };
        Ui.Style(text, TextRole.RowTitle);
        var segments = strength == PolishStrength.Off ? null : CleanupDiff.Diff(UiLines.StrengthSampleRaw, result, ignoringCase: true);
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
                    run.Foreground = Sheet.SecondaryBrush;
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
/// The row that leads a step (round 11 §4), as macOS' <c>StepRow</c>: the step's mark, then a sheet's row whose title is
/// the model's short name, with the provider and its price under it (<see cref="PriceEditor.ModelLead"/>) and Change at
/// its end. A little taller than a row, for its mark. A landing on the step's Model finds Change by
/// <see cref="LandingRow"/> and lights this row.
/// </summary>
internal sealed class StepRow : Grid
{
    /// <summary>A step's mark: a provider's monogram, or a glyph on the control fill.</summary>
    public const double MarkSide = 28;

    public StepRow(FrameworkElement mark, CardRow row)
    {
        Row = row;
        ColumnSpacing = Space.M;
        Padding = new Thickness(0, Space.XS, 0, Space.XS);
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mark.VerticalAlignment = VerticalAlignment.Center;
        // Narrator skips the mark: the row's title and the line under it say the model and the provider.
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(mark, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        Children.Add(mark);
        SetColumn(row, 1);
        Children.Add(row);
    }

    /// <summary>The sheet's row beside the mark.</summary>
    public CardRow Row { get; }

    /// <summary>Shows a model just picked as the row's title.</summary>
    public void ShowName(string name) => Row.Title = name;
}

/// <summary>
/// A step's Change (round 11, in place of round 9b's chip): a sheet button at the end of the step's row. It opens a
/// picker that holds the provider's drop-down, a field that searches the provider's models or takes any model ID, and
/// the list, the current model selected; "Use '…'" at its end, or Enter, takes what's typed as it is. Picking a provider
/// draws the page again, and the picker opens again on that provider's models.
/// </summary>
internal sealed class ModelChip : UserControl
{
    private const double PickerWidth = 360;
    private const double ListHeight = 280;

    private readonly ProviderId[] _options;
    private readonly Action<ProviderId> _selectProvider;
    private readonly Button _button = new();
    private readonly Flyout _flyout = new();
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

        // The sheet's button (round 11 §2): its fill from the page's resources, 26 tall with the control's corners.
        _button.Content = L("更换", "Change");
        Sheet.Shape(_button);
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

        VerticalAlignment = VerticalAlignment.Center;
        // A provider picked in the picker drew the page again: open the picker again where the chip now is.
        Loaded += (_, _) =>
        {
            if (!_reopen) return;
            _reopen = false;
            _flyout.ShowAt(_button);
        };
        Content = _button;
    }

    /// <summary>A landing on <paramref name="row"/> (the step's Model) lights the row Change is in and focuses it (<see cref="LandingRow"/>).</summary>
    public void LandsAs(string row) => LandingRow.Set(_button, row);

    /// <summary>Shows the step's provider and model: in Change's tooltip and name, and in the picker.</summary>
    public void Show(ProviderId provider, string model)
    {
        _provider = provider;
        _model = model.Trim();
        // The whole ID, which the step's row shortens.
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
        });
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
                Padding = new Thickness(Space.M, 2, Space.M, 2),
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
        // On the sheet's control fill (round 11 §2), the chosen segment raised on the card's fill and stroke.
        var track = new Border
        {
            Padding = new Thickness(2),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Background = Sheet.ControlFillBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Child = row,
        };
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

    /// <summary>
    /// The start of the line under a step's model (round 11 §4: its provider), the price after it: OpenRouter's live one,
    /// or for a clean-up model of another provider the one entered under More options. Null for a backup's model row,
    /// whose line is the price alone (OpenRouter's) or nothing.
    /// </summary>
    public string? ModelLead
    {
        get => _lead;
        set
        {
            _lead = value;
            _shown = null;
        }
    }

    private string? _lead;

    /// <summary>False keeps the price off the step's line (clean-up while it's off: the line says Off instead).</summary>
    public bool ModelPriceShown { get; set; } = true;

    /// <summary>"Provider · price", or whichever of the two there is.</summary>
    private string? LeadWith(string? price)
    {
        if (!ModelPriceShown) price = null;
        return _lead is { Length: > 0 } lead ? price is { Length: > 0 } ? $"{lead} · {price}" : lead : price;
    }

    /// <summary>A clean-up model's price as entered, as OpenRouter's caption says it; null without both figures.</summary>
    private string? Entered(ModelPrice? price) =>
        !_speech && price is { InputPerMillion: { } input, OutputPerMillion: { } output }
            ? L($"输入 {UsageFormat.Rate(input)} · 输出 {UsageFormat.Rate(output)} / 百万 token",
                $"In {UsageFormat.Rate(input)} · Out {UsageFormat.Rate(output)} / 1M tokens")
            : null;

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
                ModelRow.Subtitle = LeadWith(text);
                ModelRow.Help = Joined(ModelHelp?.Invoke(), help);
            }
            Content = Ui.Text(text ?? "—", TextRole.Caption, Ui.Secondary);
            IsEnabled = true;
            return;
        }

        var current = _settings.CustomPrice(provider, model);
        if (ModelRow != null)
        {
            // A step's line: the provider and the price entered; a backup's row: nothing under it.
            ModelRow.Subtitle = _lead == null ? null : LeadWith(Entered(current));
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
        // The step's line follows the price as it's typed.
        if (ModelRow != null && _lead != null) ModelRow.Subtitle = LeadWith(Entered(price));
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
