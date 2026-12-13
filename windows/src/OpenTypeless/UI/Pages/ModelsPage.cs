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
    private readonly ModelField _sttField = new(speech: true, besideProvider: true);
    private readonly ModelField _chatField = new(speech: false, besideProvider: true);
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
    /// Speech to text's Fallbacks and clean-up's backup, each folded under one row (WO-29), and whether each is open: null
    /// follows the backup's switch (open while it's on) until the chevron, or a landing on a row inside, sets it.
    /// </summary>
    private FoldGroup? _sttFallbacks, _polishBackup;
    private bool? _sttFallbacksOpen, _polishBackupOpen;

    public ModelsPage(SettingsWindow window, SessionController controller) : base(SettingsPage.Models)
    {
        _window = window;
        _controller = controller;
        _sttField.TextChanged = text =>
        {
            _settings.SttModel = text;
            _sttPrice.Show(_settings.SttProvider, text);
            _sttHost.Show(_settings.SttProvider, text);
        };
        _chatField.TextChanged = text =>
        {
            _settings.PolishModel = text;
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

    private static string FallbacksTitle => L("备用与离线", "Fallbacks");
    private static string BackupTitle => L("太慢或失败时用备用", "Backup when slow or failing");

    /// <summary>The rows inside each folded group, by title: a landing on one of them opens its group first (WO-29).</summary>
    private static string[] SttFallbackRows =>
        [BackupTitle, L("备用服务商", "Backup provider"), L("备用模型 ID", "Backup model ID"),
         L("离线时用本机识别", "Use on-device recognition when offline"), L("语音模型", "Speech model")];

    private static string[] PolishBackupRows => [L("备用服务商", "Backup provider"), L("备用模型 ID", "Backup model ID")];

    protected override bool RevealForLanding(string section, string? row)
    {
        if (row == null) return false;
        var group = section == L("语音转文字", "Speech to text") && SttFallbackRows.Contains(row) ? _sttFallbacks
            : section == L("文字整理", "Clean-up") && PolishBackupRows.Contains(row) ? _polishBackup
            : null;
        if (group is not { IsOpen: false }) return false;
        group.IsOpen = true;
        return true;
    }

    /// <summary>The model's ID, or the provider's name while there's none.</summary>
    private static string ModelName(ProviderId provider, string model) => model.Trim() is { Length: > 0 } id ? id : provider.DisplayName();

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
            _polishBackup.Summary = _settings.PolishBackupEnabled
                ? L($"开 · {ModelName(_settings.PolishBackupProvider, _settings.PolishBackupModel)}",
                    $"On · {ModelName(_settings.PolishBackupProvider, _settings.PolishBackupModel)}")
                : L("关", "Off");
        }
    }

    /// <summary>
    /// A step's provider and its model's field (WO-29), on one line at the end of the model's row (WO-35): the provider's
    /// button, then the field and its browse button.
    /// </summary>
    private static StackPanel ProviderAndModel(DropDownButton provider, ModelField model)
    {
        provider.VerticalAlignment = VerticalAlignment.Center;
        model.VerticalAlignment = VerticalAlignment.Center;
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Space.S,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { provider, model },
        };
    }

    private void Render()
    {
        Body.Children.Clear();
        // The model fields survive re-renders (they keep focus and caret); release them from their old rows first.
        foreach (var row in new[] { _sttRow, _chatRow, _backupRow, _sttBackupRow })
        {
            if (row?.Trailing is StackPanel panel) panel.Children.Clear();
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
        _sttField.Text = _settings.SttModel;
        _chatField.Text = _settings.PolishModel;
        _backupField.Text = _settings.PolishBackupModel;
        _sttBackupField.Text = _settings.SttBackupModel;

        var stt = new CardSection
        {
            Title = L("语音转文字", "Speech to text"),
            Help = L("长语音会在停顿处自动切成 ≤28 秒的片段，边录边转，每片失败会自动重试。",
                     "Long recordings are split at pauses into ≤28 s segments that are transcribed while you talk, each retried on failure."),
        };
        // On-device recognition is an engine beside the providers: no key, no model ID, price or backup.
        var onDevice = _settings.SpeechEngine == SpeechEngine.OnDevice;
        _modelRow = null;
        _modelBar = null;
        _modelShown = null;
        var engine = new ComboBox { MinWidth = 140 };
        engine.Items.Add(L("服务商", "Provider"));
        engine.Items.Add(L("本机", "On-device"));
        engine.SelectedIndex = onDevice ? 1 : 0;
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
            // The provider and the model in one row, the price under the model (WO-29).
            var sttProvider = ProviderPicker(_settings.SttProvider, ProviderIdExtensions.All.Where(p => p.SupportsStt()), _settings.SelectSttProvider);
            _sttRow = new CardRow { Glyph = Glyphs.Brain, Title = L("模型", "Model"), Trailing = ProviderAndModel(sttProvider, _sttField) };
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
        var language = new ComboBox { MinWidth = 140 };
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
        if (onDevice) { }
        else if (!_settings.IsConfigured(_settings.SttProvider)) Body.Children.Add(SetupBanner(_settings.SttProvider));
        else if (_settings.SttBackupEnabled && !_settings.IsConfigured(_settings.SttBackupProvider)) Body.Children.Add(SetupBanner(_settings.SttBackupProvider));

        var polish = new CardSection { Title = L("文字整理", "Clean-up") };
        var strengths = PolishStrengths.All;
        var strengthPicker = new ComboBox { MinWidth = 150 };
        foreach (var strength in strengths) strengthPicker.Items.Add(strength.DisplayName());
        strengthPicker.SelectedIndex = Math.Max(0, Array.IndexOf(strengths, _settings.PolishStrength));
        strengthPicker.SelectionChanged += (_, _) =>
        {
            if (strengthPicker.SelectedIndex >= 0) _settings.PolishStrength = strengths[strengthPicker.SelectedIndex];
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(strengthPicker, L("用 AI 整理文字", "Clean up with AI"));
        polish.Body.Add(new CardRow
        {
            Glyph = Glyphs.Sparkle, Title = L("用 AI 整理文字", "Clean up with AI"),
            Subtitle = StrengthSubtitle(_settings.PolishStrength),
            Help = StrengthHelp,
            Trailing = strengthPicker,
        });
        // Off: the provider, the model and the backup are hidden, and keep their values.
        if (_settings.PolishEnabled)
        {
            polish.Body.Add(new CardDivider());
            var chatProvider = ProviderPicker(_settings.PolishProvider, ProviderIdExtensions.All.Where(p => p.SupportsChat()), id =>
            {
                _settings.SelectPolishProvider(id);
                _controller.RefreshModelInfo();
            });
            _chatRow = new CardRow { Glyph = Glyphs.Brain, Title = L("模型", "Model"), Trailing = ProviderAndModel(chatProvider, _chatField) };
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
        if (_settings.PolishEnabled && !_settings.IsConfigured(_settings.PolishProvider))
        {
            Body.Children.Add(SetupBanner(_settings.PolishProvider));
        }
        else if (_settings.PolishEnabled && _settings.PolishBackupEnabled && _settings.PolishBackupProvider != _settings.PolishProvider
                 && !_settings.IsConfigured(_settings.PolishBackupProvider))
        {
            Body.Children.Add(SetupBanner(_settings.PolishBackupProvider));
        }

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
        group.IsOpen = _sttFallbacksOpen ?? _settings.SttBackupEnabled;
        group.OpenChanged = open => _sttFallbacksOpen = open;
        _sttFallbacks = group;
        return group;
    }

    /// <summary>Clean-up's backup model, folded under its switch (WO-29): opening it (or turning it on) shows what it uses.</summary>
    private FoldGroup PolishBackup()
    {
        var backup = new ToggleSwitch { IsOn = _settings.PolishBackupEnabled, OnContent = "", OffContent = "", MinWidth = 0 };
        backup.Toggled += (_, _) =>
        {
            if (backup.IsOn) _polishBackupOpen = true;
            _settings.PolishBackupEnabled = backup.IsOn;
            _controller.RefreshModelInfo();
        };
        var delay = HedgedPolish.DefaultHedgeDelay.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + L(" 秒", " s");
        var group = new FoldGroup(new CardRow
        {
            Glyph = Glyphs.Backup, Title = BackupTitle,
            Help = L($"首选模型 {delay} 内还没开始输出、或请求失败时，同时请求备用模型，用先出字的那个",
                     $"If the main model hasn't started answering within {delay}, or fails, the backup is asked too and the first to answer wins"),
        }, backup);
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
        group.IsOpen = _polishBackupOpen ?? _settings.PolishBackupEnabled;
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
        var spent = UsageFormat.Money(UsageStore.Shared.Ledger.Month(UsageStore.Today).Cost);
        section.Body.Add(new CardRow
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
        });
        return section;
    }

    private NoticeBar SetupBanner(ProviderId id)
    {
        var button = new Button { Content = L("去填写", "Add key") };
        button.Click += (_, _) => _window.Navigate(SettingsPage.Providers);
        return new NoticeBar(Glyphs.Warning, Tint.Orange, L($"{id.DisplayName()} 还没有配置 API Key", $"{id.DisplayName()} has no API key yet"), button);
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

    private DropDownButton ProviderPicker(ProviderId selection, IEnumerable<ProviderId> options, Action<ProviderId> onSelect)
    {
        var flyout = new MenuFlyout();
        // The providers set up on the Providers page first; the others, which need a key, after them.
        var list = options.ToList();
        var setUp = list.Where(id => id == selection || _settings.IsSetUp(id)).ToList();
        var others = list.Where(id => !setUp.Contains(id)).ToList();
        foreach (var id in setUp.Concat(others))
        {
            if (id == others.FirstOrDefault() && others.Count > 0 && setUp.Count > 0) flyout.Items.Add(new MenuFlyoutSeparator());
            var item = new ToggleMenuFlyoutItem
            {
                Text = id == selection || _settings.IsConfigured(id) ? id.DisplayName() : id.DisplayName() + L("（未配置）", " (not set)"),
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
            _sttField.SetModels([]);
            _ = Load(_settings.SttProvider, true, sttKey, () => _sttKey, _sttField);
        }
        var chatKey = $"{_settings.PolishProvider.RawValue()}|{_settings.ApiKey(_settings.PolishProvider).Length}|{_settings.BaseUrl(_settings.PolishProvider)}";
        if (chatKey != _chatKey)
        {
            _chatKey = chatKey;
            _chatField.SetModels([]);
            _ = Load(_settings.PolishProvider, false, chatKey, () => _chatKey, _chatField);
        }
        var sttBackupKey = $"{_settings.SttBackupProvider.RawValue()}|{_settings.ApiKey(_settings.SttBackupProvider).Length}|{_settings.BaseUrl(_settings.SttBackupProvider)}";
        if (_settings.SttBackupEnabled && sttBackupKey != _sttBackupKey)
        {
            _sttBackupKey = sttBackupKey;
            _sttBackupField.SetModels([]);
            _ = Load(_settings.SttBackupProvider, true, sttBackupKey, () => _sttBackupKey, _sttBackupField);
        }
        var backupKey = $"{_settings.PolishBackupProvider.RawValue()}|{_settings.ApiKey(_settings.PolishBackupProvider).Length}|{_settings.BaseUrl(_settings.PolishBackupProvider)}";
        if (_settings.PolishEnabled && backupKey != _backupKey)
        {
            _backupKey = backupKey;
            _backupField.SetModels([]);
            _ = Load(_settings.PolishBackupProvider, false, backupKey, () => _backupKey, _backupField);
        }
    }

    private async Task Load(ProviderId id, bool speech, string key, Func<string?> currentKey, ModelField field)
    {
        var models = await LoadModels(id, speech);
        if (currentKey() == key) field.SetModels(models);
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

/// <summary>Free-text model ID with a browse menu of the provider's models (grouped by vendor when long).</summary>
internal sealed class ModelField : UserControl
{
    /// <summary>The model ID's width: 260 wherever there's room, down to 180 in a narrow row (WO-11 R8, as on macOS).</summary>
    private const double MaxTextWidth = 260, MinTextWidth = 180;
    /// <summary>
    /// What the row needs beside the field: its padding, icon and gaps and the browse button (about 130), and 200 for its
    /// title. At the window's minimum the row is about 540 wide, so the field gives the title room before it would wrap.
    /// </summary>
    private const double RowReserve = 330;
    /// <summary>
    /// Beside the provider's button (WO-35): 220 at most, so the price under the row's short title ("Model") keeps to one
    /// line, down to 160; the row also keeps the button's room (about 140), and 100 for the title rather than 200.
    /// </summary>
    private const double BesideMaxTextWidth = 220, BesideMinTextWidth = 160, BesideRowReserve = 370;

    private readonly double _maxWidth, _minWidth, _reserve;

    private readonly TextBox _text = new()
    {
        Width = MaxTextWidth,
        PlaceholderText = L("模型 ID", "Model ID"),
    };
    private readonly DropDownButton _browse = new();
    private bool _setting;
    /// <summary>The row the field is the control of, whose width it follows.</summary>
    private CardRow? _row;

    public Action<string>? TextChanged;

    /// <param name="besideProvider">The field shares its row with the provider's button (the main models' rows).</param>
    public ModelField(bool speech, bool besideProvider = false)
    {
        _maxWidth = besideProvider ? BesideMaxTextWidth : MaxTextWidth;
        _minWidth = besideProvider ? BesideMinTextWidth : MinTextWidth;
        _reserve = besideProvider ? BesideRowReserve : RowReserve;
        _text.Width = _maxWidth;
        _text.TextChanged += (_, _) =>
        {
            if (!_setting) TextChanged?.Invoke(_text.Text.Trim());
        };
        // In a row's Auto column the field is offered any width, so it follows the row's width instead. Looked up on
        // every Loaded: a page drawn again puts the field in a new row.
        Loaded += (_, _) =>
        {
            if (_row != null) _row.SizeChanged -= OnRowSizeChanged;
            _row = null;
            for (var parent = VisualTreeHelper.GetParent(this); parent != null; parent = VisualTreeHelper.GetParent(parent))
            {
                if (parent is not CardRow row) continue;
                _row = row;
                row.SizeChanged += OnRowSizeChanged;
                Fit(row.ActualWidth);
                break;
            }
        };
        _browse.Content = Ui.Icon(Glyphs.List, IconSize.Regular);
        Ui.Label(_browse, L("浏览可用模型", "Browse models"));
        SetModels([]);
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { _text, _browse } };
    }

    private void OnRowSizeChanged(object sender, SizeChangedEventArgs e) => Fit(e.NewSize.Width);

    /// <summary>Only the field's width changes, not the row's, so this doesn't feed back into another SizeChanged.</summary>
    private void Fit(double rowWidth)
    {
        if (rowWidth <= 0) return;
        var width = Math.Clamp(rowWidth - _reserve, _minWidth, _maxWidth);
        if (_text.Width != width) _text.Width = width;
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
            if (_speech) text = L("按实际扣费", "As billed");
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
        if (!folded) _row.Glyph = Glyphs.Server;
        SetVisible(false);
    }

    /// <summary>Takes the row out of where it was put (a section's body or a folded group).</summary>
    private Action? _remove;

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
        _row.Trailing = new DropDownButton { Content = chosen is null ? automatic : Label(chosen), Flyout = flyout };
    }

    private ToggleMenuFlyoutItem Item(string text, string? tag, bool isChecked)
    {
        var item = new ToggleMenuFlyoutItem { Text = text, IsChecked = isChecked };
        item.Click += (_, _) =>
        {
            _settings.SetOpenRouterHost(tag, _model);
            Refresh();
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
        Apply();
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
        // From where the rows' text starts, as the section's own hairlines do.
        var divider = new CardDivider { Inset = CardRow.Inset, Visibility = element.Visibility };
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
