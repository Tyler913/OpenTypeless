// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Audio;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The two pages General became (WO-100), each two columns on a wide window (<see cref="SheetColumns"/>, WO-101):
/// Recording &amp; text, how dictation reaches your text (Permissions, Inserting text) beside the microphone and how it
/// behaves while you talk (Microphone, While recording); and General, the App page (WO-105: Preferences and Settings file
/// beside Updates, Links and About &amp; diagnostics). Press Enter after inserting went to Modes' Finish and send.
/// Every setting is a row the settings search lands on, as on macOS.
/// </summary>
public sealed class GeneralPage : PageBase
{
    private readonly AppSettings _settings = AppSettings.Shared;
    private CardSection _permissions = null!;
    private CardRow _microphonePermission = null!;
    private CardRow _keyboardPermission = null!;
    /// <summary>The two permissions' fold while both are allowed (WO-184); null while one is missing.</summary>
    private FoldGroup? _permissionsFold;
    private ToggleSwitch _launchToggle = null!;
    private CardSection _preferences = null!;
    private readonly List<UIElement> _showHomeRow = [];
    private CardSection _updates = null!;
    /// <summary>The version's row, and its bar while an update downloads (null otherwise): each percent moves these two, not the card.</summary>
    private CardRow? _updateRow;
    private ProgressBar? _downloadBar;
    /// <summary>About &amp; diagnostics (WO-105; diagnostics were under Updates).</summary>
    private CardSection _diagnostics = null!;
    private LinksSection _links = null!;

    /// <summary>The Links section's fold as last built, for the UI snapshots' <c>links-*</c> pictures (WO-104, WO-105).</summary>
    internal FoldGroup? LinksFold => _links?.Fold;
    /// <summary>The bar of an update being downloaded, for the UI snapshots' check that it's the same one throughout.</summary>
    internal ProgressBar? DownloadBar => _downloadBar;
    private readonly Updater _updater = Updater.Shared;
    private readonly DispatcherQueueTimer _timer;
    private string? _launchError;
    private bool _updating;
    private readonly MicrophoneTester _tester = new();
    private CardSection _microphone = null!;
    private ComboBox _micPicker = null!;
    private LevelMeter _meter = null!;
    private Button _testButton = null!;
    private CardRow _testRow = null!;
    private CardRow _inputRow = null!;
    private List<MicrophoneInfo> _microphones = [];
    private MicrophoneInfo? _defaultMicrophone;
    private string _pickerKey = "";
    private bool _fillingPicker;
    private bool _microphonesKnown;
    private bool _readingMicrophones;
    private bool _closed;

    private readonly SettingsWindow _window;
    private CardSection _settingsFile = null!;
    private readonly FolderSync _sync = FolderSync.Shared;
    private CardRow _syncRow = null!;
    /// <summary>Whether the sync row's buttons are the ones for a folder picked, and with Review… (null before they're made).</summary>
    private (bool Folder, bool Review)? _syncButtonsFor;

    /// <summary>Which of the two pages this is: <see cref="SettingsPage.Recording"/> or <see cref="SettingsPage.General"/>.</summary>
    private readonly SettingsPage _part;

    public GeneralPage(SettingsWindow window, SettingsPage part) : base(part)
    {
        _window = window;
        _part = part;
        var columns = new SheetColumns();
        // Only this page's own rows are made: both pages' were, on each opening of either (4.0).
        if (part == SettingsPage.Recording) BuildRecording(columns); else BuildGeneral(columns);
        UseColumns(columns);
        _timer = OwnedTimer.Create(DispatcherQueue.GetForCurrentThread(), this, static (page, _) => page.Refresh());
        _timer.Interval = TimeSpan.FromSeconds(1.5);
        _timer.Start();
    }

    private void Refresh()
    {
        if (_part == SettingsPage.Recording)
        {
            RefreshPermissions();
            _ = ReadMicrophones();
        }
        else
        {
            RefreshLaunchState();
            // "Synced 2 min ago" stays true.
            RefreshSync();
        }
    }

    /// <summary>Recording &amp; text: permissions and inserting text beside the microphone and what happens while you talk.</summary>
    private void BuildRecording(SheetColumns columns)
    {
        _permissions = new CardSection { Title = L("权限", "Permissions") };
        _microphone = new CardSection { Title = L("麦克风", "Microphone") };
        _micPicker = new ComboBox { MinWidth = 0, MaxWidth = MicrophonePickerMaxWidth };
        _meter = new LevelMeter { VerticalAlignment = VerticalAlignment.Center };
        // As wide saying Stop as Test, so the bars stay where they are when it's pressed.
        _testButton = new Button { MinWidth = TestButtonWidth };

        // Permissions (round 11): a row each, "✓ Allowed" at the end, or "Needed for dictation" and Grant…, in a fold while
        // both are allowed (ShowPermissions, WO-184). Keyboard & paste is always in place on Windows (nothing to grant).
        _microphonePermission = new CardRow
        {
            Glyph = Glyphs.Microphone, Title = L("麦克风", "Microphone"),
            Help = L("用来录下你的语音", "To record your voice"),
        };
        _keyboardPermission = new CardRow
        {
            Glyph = Glyphs.Keyboard, Title = L("键盘与粘贴", "Keyboard & paste"),
            Help = L("用来监听快捷键，并把文字粘贴到光标处。Windows 不需要额外授权，但无法粘贴到以管理员身份运行的程序（此时会复制到剪贴板）。",
                     "To listen for the shortcut and paste text at the cursor. Windows needs no extra permission, but can’t paste into apps running as administrator (the text goes to the clipboard instead)."),
            Trailing = Sheet.Status(L("已允许", "Allowed")),
        };
        columns.Left.Add(_permissions);

        // What happens to the text, then what happens while you talk: one list of ten was a wall of switches.
        var dictation = new CardSection { Title = L("插入文字", "Inserting text") };
        dictation.Body.Add(new CardRow
        {
            Glyph = Glyphs.Paste, Title = L("恢复剪贴板", "Restore clipboard"),
            Help = L("插入文字后，把剪贴板恢复成原来的内容", "Put your previous clipboard back after inserting"),
            Trailing = Toggle(_settings.RestoreClipboard, on => _settings.RestoreClipboard = on),
        });
        dictation.Body.Add(new CardRow
        {
            Glyph = Glyphs.Page, Title = L("没有地方输入时存进草稿本", "Save to Scratchpad when there's nowhere to type"),
            Help = L("没有能输入文字的地方（比如没有选中输入框，或者已经切到别的窗口）时，听写的文字照常复制到剪贴板，同时加进草稿本里当天的笔记。从托盘图标打开草稿本。",
                     "When a dictation has nowhere to go (no text field has focus, or you switched windows), it's copied to the clipboard as usual and also added to today's note in the Scratchpad. Open the Scratchpad from the tray icon."),
            Trailing = Toggle(_settings.SaveToScratchpad, on => _settings.SaveToScratchpad = on),
        });
        dictation.Body.Add(new CardRow
        {
            Glyph = Glyphs.Font, Title = L("贴合前后文", "Fit to surrounding text"),
            Subtitle = L("自动调整空格、大小写和标点", "Match spacing, capitals and punctuation"),
            Help = L("插入到已有文字中间时，按光标前后的文字补上缺的空格、把句中的首字母改成小写、去掉会提前结束句子的句号。读不到光标附近的文字时（比如密码框），按原样插入。",
                     "When you dictate into existing text, adds a missing space, lowercases a capital in mid-sentence and drops a full stop that would end the sentence early, going by the text around the cursor. Where that can't be read (a password field, some apps), the text goes in as it is."),
            Trailing = Toggle(_settings.FitToSurroundingText, on => _settings.FitToSurroundingText = on),
        });
        dictation.Body.Add(new CardRow
        {
            Glyph = Glyphs.Paragraph, Title = L("说“换行”另起一行", "Say “new line” for a line break"),
            Help = L("单独说“换行”或“新段落”（前后稍作停顿），会换成换行或空一行；其他语言的说法也可以，比如 new line、new paragraph。在一句话中间说到这些词时照原样保留；但在列举里单独说出（“空格，换行，制表符”）时也会变成换行。",
                     "Say “new line” or “new paragraph” on its own, with a short pause before and after, for a line break or a blank line; 换行 / 新段落 and the other languages’ words work too. Said within a sentence, the words stay as they are; said on their own in a list (“spaces, new line, tabs”), they become a break too."),
            Trailing = Toggle(_settings.SpokenLayoutCommands, on => _settings.SpokenLayoutCommands = on),
        });
        columns.Left.Add(dictation);

        var recording = new CardSection { Title = L("录音时", "While recording") };
        recording.Body.Add(new CardRow
        {
            Glyph = Glyphs.Volume, Title = L("提示音", "Sounds"),
            Help = L("开始和结束录音时播放轻提示音", "Soft chime when recording starts and stops"),
            Trailing = Toggle(_settings.PlaySounds, on => _settings.PlaySounds = on),
        });
        // What other apps' sound does while you talk (WO-61; it was a mute switch): a pop-up, as macOS'.
        var otherAudioChoices = OtherAudios.Choices(OutputMute.CanPause);
        var otherAudio = new ComboBox { MinWidth = 0 };
        foreach (var option in otherAudioChoices) otherAudio.Items.Add(option.Title());
        otherAudio.SelectedIndex = Math.Max(0, Array.IndexOf(otherAudioChoices, _settings.OtherAudio.Available(OutputMute.CanPause)));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(otherAudio, L("其他声音", "Other audio"));
        var otherAudioRow = new CardRow
        {
            Glyph = Glyphs.Mute, Title = L("其他声音", "Other audio"),
            // Only what the choice made does, where its name leaves something out (WO-184); the rest is in the "?".
            Subtitle = _settings.OtherAudio.Available(OutputMute.CanPause).Line(),
            Help = L("录音期间其他应用的声音：照常播放、把音量降到 30%、把扬声器静音，或者暂停正在播放的应用（出现在 Windows 媒体控制里的音乐、视频和播客），结束后自动恢复。只恢复它暂停的应用；录音时调过的音量保持不变。",
                     "What other apps' sound does while you record: keep playing, lower the volume to 30%, mute the speakers, or pause the apps that are playing (music, videos and podcasts that show in Windows' media controls). It's put back when you stop: only the apps it paused are resumed, and a volume you changed meanwhile stays."),
            Trailing = otherAudio,
        };
        otherAudio.SelectionChanged += (_, _) =>
        {
            if (otherAudio.SelectedIndex < 0 || otherAudio.SelectedIndex >= otherAudioChoices.Length) return;
            var choice = otherAudioChoices[otherAudio.SelectedIndex];
            _settings.OtherAudio = choice;
            otherAudioRow.Subtitle = choice.Line();
        };
        recording.Body.Add(otherAudioRow);
        // WO-169: Live preview is how the capsule looks while recording; it stood among the modes on Modes.
        recording.Body.Add(new CardRow
        {
            Glyph = Glyphs.Message, Title = L("实时预览", "Live preview"),
            Subtitle = L("测试版：说话时在录音条里显示识别到的文字", "Beta: show words in the capsule as you speak"),
            Help = L("说话时在录音条上方显示识别到的文字，由 Windows 语音识别提供：需要安装对应语言的语音包，并在「隐私和安全性 → 语音」里打开在线语音识别（语音会发送给微软识别），它使用默认麦克风。只是预览：插入的文字仍然来自语音转文字服务商。",
                     "Shows what you're saying above the capsule as you talk, recognised by Windows speech recognition. It needs the language's speech pack and online speech recognition on under Privacy & security → Speech (your voice is then sent to Microsoft to recognise), and listens to the default microphone. Only a preview: the inserted text still comes from your speech-to-text provider."),
            Trailing = Toggle(_settings.LivePreview, on => _settings.LivePreview = on),
        });
        // Where the capsule sits: a pop-up (round 11, the mockup), as macOS'.
        var positions = HudPositions.All;
        var position = new ComboBox { MinWidth = 0 };
        foreach (var option in positions) position.Items.Add(option.Title());
        position.SelectedIndex = Math.Max(0, Array.IndexOf(positions, _settings.HudPosition));
        position.SelectionChanged += (_, _) =>
        {
            if (position.SelectedIndex >= 0 && position.SelectedIndex < positions.Length) _settings.HudPosition = positions[position.SelectedIndex];
        };
        recording.Body.Add(new CardRow
        {
            Glyph = Glyphs.Placement, Title = L("录音条位置", "Capsule position"),
            Help = L("录音条显示在你正在用的窗口所在的屏幕上。选「光标附近」时，它出现在正在输入的那一行下方（下方放不下就在上方），不会挡住这一行；读不到光标位置的应用里显示在屏幕底部。",
                     "The capsule shows on the screen of the window you're working in. Near the text cursor puts it just below the line you're typing in (above it when there's no room below), never over it; in apps that don't say where the cursor is, it shows at the bottom of the screen."),
            Trailing = position,
        });
        // WO-115: a hands-free dictation ends by itself once you stop talking (see SilenceStop). Off by default.
        var pauseChoices = SilenceStop.Choices;
        var pause = new ComboBox { MinWidth = 0 };
        foreach (var option in pauseChoices) pause.Items.Add(SilenceStop.Title(option));
        pause.SelectedIndex = Math.Max(0, Array.IndexOf(pauseChoices, _settings.HandsFreePause));
        pause.SelectionChanged += (_, _) =>
        {
            if (pause.SelectedIndex >= 0 && pause.SelectedIndex < pauseChoices.Length) _settings.HandsFreePause = pauseChoices[pause.SelectedIndex];
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(pause, L("停顿后结束免手持录音", "End hands-free after a pause"));
        recording.Body.Add(new CardRow
        {
            Glyph = Glyphs.Pause, Title = L("停顿后结束免手持录音", "End hands-free after a pause"),
            Subtitle = L("你不再说话时自动结束并插入文字", "Stops and inserts when you stop talking"),
            Help = L("只用于免手持录音（轻按一下快捷键开始的录音），不影响按住说话、提问和编辑选中文字。从你说出第一句话后开始计时；最后一秒录音条显示“即将结束…”，这时再说话就会继续录音。按 Esc 仍会取消整段听写。",
                     "Only for hands-free dictation (started with a tap on the shortcut), never for hold-to-talk, Ask or Edit selection. The pause counts from the first thing you say; in its last second the capsule shows “Finishing…”, and speaking again keeps recording. Esc still cancels the whole dictation."),
            Trailing = pause,
        });
        var minutes = NumberField(1, 60, 1, 5, _settings.MaxRecordingMinutes, value => _settings.MaxRecordingMinutes = value,
                                  () => _settings.MaxRecordingMinutes);
        recording.Body.Add(new CardRow
        {
            Glyph = Glyphs.Timer, Title = L("单次最长录音", "Maximum recording"),
            Help = L("到时间会自动结束并处理", "Stops and processes automatically at the limit"),
            Trailing = Sheet.NumberField(minutes, L("分钟", "min"), MinutesWidth()),
        });
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(minutes, L("单次最长录音", "Maximum recording"));

        // Microphone: which input to record from, and a live level meter to check it hears you.
        _micPicker.SelectionChanged += (_, _) =>
        {
            if (_fillingPicker || _micPicker.SelectedItem is not ComboBoxItem { Tag: string id }) return;
            // The one chosen until now too: it may be from before these were remembered.
            _settings.RecentMicrophones = MicrophoneChoice.Remembering(id,
                MicrophoneChoice.Remembering(_settings.MicrophoneId, _settings.RecentMicrophones));
            _settings.MicrophoneId = id;
            if (_tester.IsRunning) _tester.Start(SelectedMicrophoneId);
            RefreshInputSubtitle();
            RefreshMicrophoneFooter();
        };
        _inputRow = new CardRow
        {
            Glyph = Glyphs.Microphone, Title = L("输入设备", "Input device"),
            Help = L("有的电脑默认用的是虚拟麦克风，可以在这里选真正的麦克风", "Some PCs default to a virtual device; pick your real microphone here"),
            Trailing = _micPicker,
        };
        _microphone.Body.Add(_inputRow);
        _testButton.Click += (_, _) =>
        {
            if (_tester.IsRunning) _tester.Stop(); else _tester.Start(SelectedMicrophoneId);
        };
        _testRow = new CardRow
        {
            Glyph = Glyphs.MicPulse, Title = L("测试麦克风", "Test microphone"),
            // Always there, so the row is as tall under test as at rest (4.10: it grew a line, and the page jumped).
            Subtitle = L("说话时音量条会跳动", "Speak, and the bars light up"),
            Trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.M, Children = { _meter, _testButton } },
        };
        _microphone.Body.Add(_testRow);
        _microphone.Body.Add(new CardRow
        {
            Glyph = Glyphs.Flash, Title = L("预热麦克风", "Keep microphone ready"),
            Subtitle = L("录音开始得更快", "Starts recording faster"),
            Help = L("按下快捷键立刻开始录音，并带上按键前的一小段，第一个字不会被吞掉（蓝牙耳机尤其明显）。麦克风会一直开着，蓝牙耳机会切到通话模式，音乐音质会下降。",
                     "Recording starts the instant you press the key and includes the moment before it, so the first word isn't clipped (noticeable with Bluetooth headsets). The microphone stays on, and Bluetooth headphones switch to call mode, which lowers music quality."),
            Trailing = Toggle(_settings.KeepMicrophoneWarm, on => _settings.KeepMicrophoneWarm = on),
        });
        _tester.Changed += RefreshTester;
        // The right column (WO-54): the microphone, then what happens while you talk.
        columns.Right.Add(_microphone);
        columns.Right.Add(recording);
        RefreshMicrophones();
        RefreshTester();
        RefreshPermissions();
    }

    /// <summary>
    /// General, the App page (WO-105): the preferences and the settings file on the left; updates, the links (from Keys &amp;
    /// modes) and About &amp; diagnostics on the right.
    /// </summary>
    private void BuildGeneral(SheetColumns columns)
    {
        _launchToggle = new ToggleSwitch { OnContent = "", OffContent = "", MinWidth = 0 };
        _updates = new CardSection { Title = L("更新", "Updates") };
        _diagnostics = new CardSection { Title = L("关于与诊断", "About & diagnostics") };
        _links = new LinksSection();
        _settingsFile = new CardSection { Title = L("设置文件", "Settings file") };
        _syncRow = new CardRow
        {
            Glyph = Glyphs.Sync, Title = L("同步文件夹", "Sync folder"), DetailBelow = true, ShowsHelp = true,
            Help = L("在每台 Mac 和 PC 上选同一个文件夹（iCloud 云盘、OneDrive、Dropbox…）。这些内容会在它们之间保持一致，逐条合并：\n• 词汇：词汇表、纠正对、星标、学到的和忘记的词\n• 快捷短语\n• 模式：示例、模型与顺序\n• 应用设置\n• 你：整理规则、写作风格说明、“关于我”（名字、落款、工作）\n模式的按键留在各自的电脑上。API 密钥永远不会写进去。",
                     "Pick the same folder (iCloud Drive, OneDrive, Dropbox…) on each Mac and PC. These stay the same on all of them, merged entry by entry:\n• Words: vocabulary, corrections, stars, learned and forgotten terms\n• Snippets\n• Modes: examples, model and order\n• App settings\n• You: clean-up rules, writing style note, About me (name, sign-off, work)\nA mode’s key stays on its computer. API keys are never written to the folder."),
        };
        // Preferences
        _preferences = new CardSection { Title = L("偏好", "Preferences") };
        var language = new ComboBox { MinWidth = 0 };
        AppLanguage[] languages = [AppLanguage.System, .. Localization.Supported];
        foreach (var option in languages)
        {
            // "System (English)", as the mockup and macOS: which language "System" is now.
            language.Items.Add(option == AppLanguage.System ? L("跟随系统", "System") + " (" + Localization.Resolved.NativeName() + ")" : option.NativeName());
        }
        language.SelectedIndex = Math.Max(0, Array.IndexOf(languages, _settings.AppLanguage));
        language.SelectionChanged += (_, _) =>
        {
            var selected = languages[Math.Max(0, language.SelectedIndex)];
            // Deferred: the language switch rebuilds this page.
            DispatcherQueue.TryEnqueue(() => _settings.AppLanguage = selected);
        };
        _preferences.Body.Add(new CardRow { Glyph = Glyphs.Language, Title = L("界面语言", "Language"), Trailing = language });
        _launchToggle.Toggled += (_, _) =>
        {
            if (_updating) return;
            try
            {
                LaunchAtLogin.Set(_launchToggle.IsOn);
                _launchError = null;
            }
            catch (Exception error)
            {
                _launchError = error.Message;
            }
            RefreshLaunchState();
        };
        _preferences.Body.Add(new CardRow
        {
            Glyph = Glyphs.Power, Title = L("登录时自动启动", "Open at login"),
            Help = L("登录后在任务栏通知区域待命", "Waits in the notification area after you sign in"),
            Trailing = _launchToggle,
        });
        _showHomeRow.Add(new CardRow
        {
            Glyph = Glyphs.Home, Title = L("自动启动时打开主页", "Show Home when opened at login"),
            Help = L("关闭时开机后只在后台待命；手动打开应用总会显示主页", "Off: it waits quietly after you sign in. Opening the app yourself always shows Home"),
            Trailing = Toggle(_settings.ShowHomeAtLogin, on => _settings.ShowHomeAtLogin = on),
        });
        foreach (var element in _showHomeRow) _preferences.Body.Add(element);
        var typing = NumberField(10, 300, 5, 20, _settings.TypingWordsPerMinute, value => _settings.TypingWordsPerMinute = value,
                                 () => _settings.TypingWordsPerMinute);
        _preferences.Body.Add(new CardRow
        {
            Glyph = Glyphs.Speed, Title = L("你的打字速度", "Your typing speed"),
            Subtitle = L("用来计算节省的时间", "Used to work out time saved"),
            Help = L("用来计算节省的时间（默认每分钟 100 字）", "Used to work out the time saved (100 wpm by default)") + "\n\n"
                + L("「节省的时间」= 按这个速度打出同样的字所需的时间 − 一次听写的全部用时：先说话，再等文字出来。",
                    "“Time saved” is how long typing the same words at this speed would take, minus the whole time a dictation took: speaking, then waiting for the text."),
            Trailing = Sheet.NumberField(typing, L("字/分钟", "wpm"), FieldWidth(L("字/分钟", "wpm"))),
        });
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(typing, L("你的打字速度", "Your typing speed"));
        columns.Left.Add(_preferences);

        // Settings file
        _settingsFile.Body.Add(SettingsFileRow());
        // The sync folder (WO-76): what's picked and how the last sync went, under the title.
        _settingsFile.Body.Add(_syncRow);
        _sync.StatusChanged += RefreshSync;
        RefreshSync();
        columns.Left.Add(_settingsFile);
        columns.Right.Add(_updates);
        _updater.Changed += RefreshUpdates;
        RefreshUpdates();
        columns.Right.Add(_links.Section());
        columns.Right.Add(_diagnostics);
        RefreshDiagnostics();
        RefreshLaunchState();
    }

    protected override void OnClosed()
    {
        _closed = true;
        _tester.Changed -= RefreshTester;
        _tester.Stop();
        _timer.Stop();
        _updater.Changed -= RefreshUpdates;
        _sync.StatusChanged -= RefreshSync;
    }

    /// <summary>
    /// The sync row: Choose Folder…, or (Review…,) Stop Syncing and Change Folder…; the folder and the last sync under the
    /// title and the buttons, across the row (WO-89).
    /// </summary>
    private void RefreshSync()
    {
        if (_closed) return;
        // The snapshot's sample folder and status (WO-84's general-sync-on-<lang>.png): never read or written.
        var sample = UISnapshots.SyncSample;
        var shownFolder = sample?.Folder ?? _sync.Folder;
        var hasFolder = shownFolder is not null;
        // "… · 1 older version kept", with Review… among the buttons, while the last sync went well and kept any (WO-86, WO-89).
        var keptSample = UISnapshots.SyncKeptSample;
        var kept = keptSample?.Versions ?? _sync.Kept;
        var synced = sample is not null || _sync.Kind == FolderSync.StatusKind.Synced;
        var keptShown = hasFolder && synced && kept.Count > 0;
        if (_syncButtonsFor != (hasFolder, keptShown))
        {
            _syncButtonsFor = (hasFolder, keptShown);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap };
            if (hasFolder)
            {
                if (keptShown)
                {
                    var review = new Button { Content = L("查看…", "Review…") };
                    review.Click += (_, _) => { _ = ShowKept(); };
                    ToolTipService.SetToolTip(review, L("保留的旧版本", "Older versions kept"));
                    buttons.Children.Add(review);
                }
                var stop = new Button { Content = L("停止同步", "Stop Syncing") };
                stop.Click += (_, _) => _sync.StopSyncing();
                var change = new Button { Content = L("更换文件夹…", "Change Folder…") };
                change.Click += async (_, _) => await ChooseSyncFolder();
                buttons.Children.Add(stop);
                buttons.Children.Add(change);
            }
            else
            {
                var choose = new Button { Content = L("选择文件夹…", "Choose Folder…") };
                choose.Click += async (_, _) => await ChooseSyncFolder();
                buttons.Children.Add(choose);
            }
            _syncRow.Trailing = buttons;
        }
        var now = DateTimeOffset.Now;
        var status = sample is { } canned
            ? SyncStatusLine(FolderSync.StatusKind.Synced, canned.At, canned.Changes, null, now)
            : SyncStatusLine(_sync.Kind, _sync.SyncedAt, _sync.RecentChanges, _sync.Failure, now);
        var rest = (status is { } line ? " · " + line : "") + (keptShown ? " · " + KeptLine(kept.Count) : "");
        // Off, what it shares (WO-84).
        var subtitle = shownFolder is { } folder
            ? SyncFolderLabel(folder) + rest
            : L("与你的其他电脑共享词汇、快捷短语、模式、应用设置和你的风格。不含任何密钥。",
                "Shares your words, snippets, modes, app settings and style with your other computers. No keys.");
        if (_syncRow.Subtitle != subtitle) _syncRow.Subtitle = subtitle;
        // The full path in the tooltip and the accessible name (WO-89).
        _syncRow.DetailTip = shownFolder is { } fullFolder ? fullFolder + rest : null;
    }

    /// <summary>"1 older version kept", "3 older versions kept".</summary>
    private static string KeptLine(int count) =>
        count == 1 ? L("保留了 1 个旧版本", "1 older version kept") : L($"保留了 {count} 个旧版本", $"{count} older versions kept");

    /// <summary>The list of kept versions, with Use this and Dismiss (WO-86).</summary>
    private async Task ShowKept()
    {
        if (XamlRoot is not { } root) return;
        await new KeptVersionsDialog(root).ShowAsync();
    }

    private async Task ChooseSyncFolder()
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FolderPicker
            {
                SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary,
                CommitButtonText = L("同步到这里", "Sync Here"),
            };
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, _window.Hwnd);
            var picked = await picker.PickSingleFolderAsync();
            if (picked is null || string.IsNullOrEmpty(picked.Path)) return;
            _sync.Choose(picked.Path);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            AppLog.Debug("sync", "can't show the folder dialog: " + e.Message);
        }
    }

    /// <summary>
    /// The folder as the row shows it (WO-89), short, as on macOS: under a known cloud folder by that folder's name
    /// ("OneDrive › OpenTypeless", "Dropbox › OpenTypeless", "OneDrive › … › OpenTypeless" deeper down), otherwise its last
    /// two parts ("Sync › OpenTypeless"). The full path is the row's tooltip and accessible name.
    /// </summary>
    private static string SyncFolderLabel(string folder)
    {
        var trimmed = folder.TrimEnd('\\', '/');
        foreach (var variable in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
        {
            if (Environment.GetEnvironmentVariable(variable) is not { Length: > 0 } root) continue;
            var cloud = root.TrimEnd('\\', '/');
            if (cloud.Length == 0) continue;
            if (string.Equals(trimmed, cloud, StringComparison.OrdinalIgnoreCase)) return "OneDrive";
            if (trimmed.StartsWith(cloud + "\\", StringComparison.OrdinalIgnoreCase))
                return FolderUnder("OneDrive", trimmed[(cloud.Length + 1)..].Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries));
        }
        var parts = trimmed.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            if (CloudName(parts[i]) is { } name) return FolderUnder(name, parts[(i + 1)..]);
        }
        // "C:\Sync" is short already; "C:\Users\Ada\Sync\OpenTypeless" → "Sync › OpenTypeless".
        return parts.Length <= 2 ? folder : parts[^2] + " › " + parts[^1];
    }

    /// <summary>"OneDrive", "OneDrive › Notes", "OneDrive › Work › Notes", "OneDrive › … › Notes".</summary>
    private static string FolderUnder(string cloud, string[] rest) => rest.Length switch
    {
        0 => cloud,
        1 or 2 => cloud + " › " + string.Join(" › ", rest),
        _ => cloud + " › … › " + rest[^1],
    };

    /// <summary>The cloud service a folder of this name is the root of ("OneDrive - Contoso" → "OneDrive"), or null.</summary>
    private static string? CloudName(string part)
    {
        if (part.Equals("OneDrive", StringComparison.OrdinalIgnoreCase) || part.StartsWith("OneDrive - ", StringComparison.OrdinalIgnoreCase)) return "OneDrive";
        if (part.Equals("Dropbox", StringComparison.OrdinalIgnoreCase) || part.StartsWith("Dropbox (", StringComparison.OrdinalIgnoreCase)) return "Dropbox";
        if (part.Equals("iCloudDrive", StringComparison.OrdinalIgnoreCase) || part.Equals("iCloud Drive", StringComparison.OrdinalIgnoreCase)) return "iCloud Drive";
        if (part.Equals("Google Drive", StringComparison.OrdinalIgnoreCase) || part.Equals("My Drive", StringComparison.OrdinalIgnoreCase)) return "Google Drive";
        return null;
    }

    /// <summary>How the last sync went: "Synced 2 min ago: 3 added, 1 updated".</summary>
    private static string? SyncStatusLine(FolderSync.StatusKind kind, DateTimeOffset? syncedAt, SyncFolder.Changes? recentChanges,
                                          string? failure, DateTimeOffset now)
    {
        switch (kind)
        {
            case FolderSync.StatusKind.Off:
                return null;
            case FolderSync.StatusKind.Syncing:
                return L("正在同步…", "Syncing…");
            case FolderSync.StatusKind.Unreadable:
                return L("同步文件暂时读不了（可能还没下载完），稍后再试。", "Can't read the sync file yet (it may still be downloading); trying again.");
            case FolderSync.StatusKind.Newer:
                return L("同步文件来自更新版本的 OpenTypeless。更新这个 App 才能继续同步。",
                         "The sync file is from a newer version of OpenTypeless. Update this app to keep syncing.");
            case FolderSync.StatusKind.Failed:
                var reason = failure ?? "";
                return L($"未能同步：{reason}", $"Couldn't sync: {reason}");
        }
        var at = syncedAt ?? now;
        var minutes = (int)Math.Max(0, (now - at).TotalMinutes);
        var time = at.ToString("t", Formatting.DateCulture);
        var when = minutes < 1 ? L("刚刚已同步", "Synced just now")
            : minutes < 60 ? L($"{minutes} 分钟前已同步", $"Synced {minutes} min ago")
            : L($"已于 {time} 同步", $"Synced at {time}");
        if (recentChanges is not { IsEmpty: false } changes) return when;
        var parts = new List<string>();
        if (changes.Added > 0) parts.Add(L($"新增 {changes.Added} 项", $"{changes.Added} added"));
        if (changes.Updated > 0) parts.Add(L($"更新 {changes.Updated} 项", $"{changes.Updated} updated"));
        if (changes.Removed > 0) parts.Add(L($"移除 {changes.Removed} 项", $"{changes.Removed} removed"));
        if (changes.OverLimit == 1) parts.Add(L("1 个词超出词汇表上限，未添加", "1 term over the limit not added"));
        else if (changes.OverLimit > 1) parts.Add(L($"{changes.OverLimit} 个词超出词汇表上限，未添加", $"{changes.OverLimit} terms over the limit not added"));
        // WO-199: they stay in the folder, and come once there's room.
        var modes = changes.ModesOverLimit;
        if (modes == 1)
            parts.Add(L($"1 个模式超出上限（最多 {CustomModes.Limit} 个），未添加", $"1 mode over the limit of {CustomModes.Limit} not added"));
        else if (modes > 1)
            parts.Add(L($"{modes} 个模式超出上限（最多 {CustomModes.Limit} 个），未添加", $"{modes} modes over the limit of {CustomModes.Limit} not added"));
        var list = string.Join(L("、", ", "), parts);
        return L($"{when}：{list}", $"{when}: {list}");
    }

    /// <summary>
    /// A whole number in a box, for the sheet's field (<see cref="Sheet.NumberField"/>: its unit and a small stepper in the
    /// same fill, round 11a); a box left empty goes back to the saved value.
    /// </summary>
    private static NumberBox NumberField(double minimum, double maximum, double small, double large, double value, Action<int> set, Func<int> saved)
    {
        var box = new NumberBox
        {
            Minimum = minimum, Maximum = maximum, SmallChange = small, LargeChange = large,
            Value = value,
        };
        box.ValueChanged += (_, e) =>
        {
            if (!double.IsNaN(e.NewValue)) set((int)Math.Round(e.NewValue));
            else box.Value = saved();
        };
        return box;
    }

    /// <summary>
    /// Settings to and from a file, for another PC or Mac (see <see cref="SettingsTransfer"/>): everything but API keys.
    /// An import says what it replaces and asks first.
    /// </summary>
    private CardRow SettingsFileRow()
    {
        var export = new Button { Content = L("导出…", "Export…") };
        export.Click += async (_, _) =>
        {
            var file = SettingsTransfer.Export(_settings.StoredValues(), SettingsFilePlatform, _updater.CurrentVersion.ToString(), DateTimeOffset.Now);
            var saved = await Exports.Save(this, _window.Hwnd, L("OpenTypeless 设置", "OpenTypeless settings"), L("JSON 文件", "JSON file"),
                                           SettingsTransfer.FileExtension, () => System.Text.Encoding.UTF8.GetBytes(file),
                                           L("未能导出设置", "Couldn't export your settings"));
            if (saved) _settingsFile.Footer = L("已导出。", "Exported.");
        };
        var import = new Button { Content = L("导入…", "Import…") };
        import.Click += async (_, _) => await ImportSettings();
        return new CardRow
        {
            Glyph = Glyphs.Export, Title = L("导出或导入设置", "Export or import settings"),
            Help = L("把设置、词汇表、快捷短语和应用设置存成一个文件，可以在另一台 Mac 或 PC 上导入。API 密钥不会写进文件。",
                     "Saves your settings, vocabulary, snippets and app settings to a file you can import on another Mac or PC. API keys are never in the file."),
            Trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, Children = { import, export } },
        };
    }

    /// <summary>
    /// The widest the microphone pop-up gets (round 11a): it takes its value's width, as the other pop-ups and macOS'
    /// (which cuts a long name in the middle), up to this; a device's name is long, and a column about 400 wide.
    /// </summary>
    private const double MicrophonePickerMaxWidth = 260;
    private const double TestButtonWidth = 68;

    /// <summary>
    /// Maximum recording's field (WO-121): as wide as "999" and the widest language's unit ("分钟", "Min.", "мин"…) with
    /// the field's padding and its stepper, on the 4-px grid, so it's the same compact field in every language, as
    /// macOS' (about 90, Typing speed's is as wide as its own unit). Measured in the
    /// row title's font, the number's and the unit's. The units are strings.json's "min", which the app can't read.
    /// </summary>
    private static double MinutesWidth() => FieldWidth("分钟", "min", "分", "분", "мин", "Min.");

    /// <summary>A number field's width round "999" and the widest of <paramref name="units"/>, on the 4-px grid.</summary>
    private static double FieldWidth(params string[] units)
    {
        var face = Ui.Text("", TextRole.RowTitle);
        var unit = units.Max(u => TextFit.Width(face, u));
        // The text field's left padding, the number, the unit's margins, the unit, the stepper, the field's right padding.
        var width = Space.S + TextFit.Width(face, "999") + 2 * Space.XS + unit + IconSize.Medium + Space.XS;
        return Math.Ceiling(width / Space.XS) * Space.XS + Space.XS;
    }

    /// <summary>The platform a settings file says it was written on.</summary>
    private const string SettingsFilePlatform = "Windows";

    private async Task ImportSettings()
    {
        if (await Exports.ChooseFile(this, _window.Hwnd, SettingsTransfer.FileExtension) is not { } path) return;
        SettingsTransfer.Plan? plan;
        try
        {
            // A settings file is a few hundred KB at most; anything bigger was picked by mistake.
            plan = await Task.Run(() => new FileInfo(path).Length > 20_000_000 ? null : SettingsTransfer.Read(File.ReadAllText(path), SettingsFilePlatform));
        }
        catch (Exception e)
        {
            AppLog.Debug("settings", $"can't read {path}: {e.GetType().Name}: {e.Message}");
            _settingsFile.Footer = L("未能读取：", "Couldn't read it: ") + Exports.Message(e);
            return;
        }
        if (plan == null)
        {
            _settingsFile.Footer = L("这不是 OpenTypeless 的设置文件。", "That isn't an OpenTypeless settings file.");
            return;
        }
        if (plan.Values.Count == 0)
        {
            _settingsFile.Footer = L("这个文件里没有可以导入的设置。", "There's nothing in that file to import.");
            return;
        }
        var count = plan.Values.Count;
        var summary = L($"文件里的 {count} 项设置会替换现在的。API 密钥不受影响。", $"The {count} settings in the file replace yours. API keys stay as they are.");
        if (plan.OtherPlatform)
        {
            summary += "\n\n" + L($"这个文件来自 {plan.Platform}：快捷键和应用设置保持不变。",
                                    $"This file is from {plan.Platform}: shortcuts and app settings stay as they are.");
        }
        if (plan.DroppedModes > 0) summary += "\n\n" + DroppedModesLine(plan.DroppedModes);
        if (!await Exports.ShowDialog(XamlRoot, L("用这个文件替换设置？", "Replace your settings with this file?"), summary, L("导入", "Import"))) return;
        _settings.Import(plan.Values);
        AppLog.Info("settings", $"imported {count} settings, {plan.Skipped.Count} skipped");
        _settingsFile.Footer = plan.Skipped.Count == 0
            ? L($"已导入 {count} 项设置。", $"Imported {count} settings.")
            : L($"已导入 {count} 项设置，{plan.Skipped.Count} 项读不懂，保持不变。",
                $"Imported {count} settings; {plan.Skipped.Count} couldn't be read and stay as they are.");
        if (plan.DroppedModes > 0) _settingsFile.Footer += " " + DroppedModesLine(plan.DroppedModes);
    }

    /// <summary>The import's line for the file's custom modes left out (WO-124): past the 6 a PC keeps, or not a mode.</summary>
    private static string DroppedModesLine(int count) =>
        L($"文件里有 {count} 个自定义模式没有导入：最多只能有 {CustomModes.Limit} 个。",
          $"{count} of the file's own modes weren't imported: you can have {CustomModes.Limit} at most.");

    /// <summary>
    /// The version with its update status and the one action that fits it, the automatic-check switch, and what's new when there's an update.
    /// The footer says why an update must be installed by hand.
    /// </summary>
    private void RefreshUpdates()
    {
        // Only the download got further: the line and the bar follow. A new bar grows out from nothing to its value, so one
        // made for every percent flickered and ran back and forth (4.9.2).
        if (_updater.Phase == Updater.UpdatePhase.Downloading && _updateRow is { } shown && _downloadBar is { } moving)
        {
            shown.Subtitle = UpdateStatus();
            moving.Value = _updater.Progress * 100;
            return;
        }
        _downloadBar = null;
        _updates.Body.Clear();
        _updates.Footer = _updater.Phase == Updater.UpdatePhase.Available ? _updater.ManualReason : null;
        // The version there is and how it stands ("Up to date, checked 14:32", "Version 2.16 is available"), with the one
        // action that fits (Check now, Download…, Restart to update). The switch is a row of its own (WO-184: a button and
        // a switch in one row, and the version in another card). As macOS.
        _updateRow = new CardRow
        {
            Glyph = Glyphs.Info, Title = $"OpenTypeless {_updater.CurrentVersion}", Subtitle = UpdateStatus(), Trailing = UpdateAction(),
        };
        _updates.Body.Add(_updateRow);
        var check = new CardRow { Glyph = Glyphs.Sync, Title = L("自动检查更新", "Check automatically"), Help = CheckHelp() };
        var install = new CardRow
        {
            Glyph = Glyphs.Download, Title = L("自动安装更新", "Install automatically"),
            Subtitle = L("趁你不用电脑时安装，不弹窗口", "While you're away, without opening a window"),
            Help = L("新版本发布满一天后，在登录后不久，或电脑 30 分钟没人使用时安装，然后重新启动 OpenTypeless。正在听写、转写文件或有窗口打开时不会安装。",
                     "Once a version has been out for a day, it installs soon after you log in, or when nobody has used the computer for 30 minutes, and OpenTypeless starts again. Never while you dictate, a file is being transcribed or one of its windows is open."),
            Visibility = _settings.AutoCheckUpdates ? Visibility.Visible : Visibility.Collapsed,
        };
        check.Trailing = Toggle(_settings.AutoCheckUpdates, on =>
        {
            _settings.AutoCheckUpdates = on;
            install.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (_updateRow is { } row) row.Subtitle = UpdateStatus();
        });
        install.Trailing = Toggle(_settings.AutoInstallUpdates, on =>
        {
            _settings.AutoInstallUpdates = on;
            check.Help = CheckHelp();
            if (_updateRow is { } row) row.Subtitle = UpdateStatus();
        });
        _updates.Body.Add(check);
        _updates.Body.Add(install);
        if (_updater.Update is { } update)
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S };
            if (_updater.CanSkip) buttons.Children.Add(Sheet.Link(L("跳过此版本", "Skip this version"), _updater.SkipUpdate));
            var notes = new Button { Content = L("发布说明", "Release notes") };
            notes.Click += (_, _) => Updater.OpenInBrowser(update.PageUrl);
            buttons.Children.Add(notes);
            _updates.Body.Add(new CardRow
            {
                Glyph = Glyphs.News,
                Title = L($"{update.Version} 更新内容", $"What’s new in {update.Version}"),
                Subtitle = update.Notes.Length > 280 ? update.Notes[..280] + "…" : update.Notes, Trailing = buttons,
            });
        }
    }

    /// <summary>
    /// About &amp; diagnostics (WO-105, as macOS' <c>DiagnosticsSection</c>): what to paste into a bug report with the
    /// app's log. The footer says whether the app quit unexpectedly last time (until it's reported).
    /// </summary>
    private void RefreshDiagnostics()
    {
        _diagnostics.Body.Clear();
        string? unclean = null;
        if (AppLog.UncleanExit() is { } exit)
        {
            var stamp = Formatting.ShortStamp(DateTimeOffset.FromUnixTimeMilliseconds(exit.EpochMilliseconds));
            unclean = L($"OpenTypeless 意外退出：{stamp}", $"OpenTypeless quit unexpectedly: {stamp}");
        }
        _diagnostics.Footer = unclean;
        // Two things to press, so two buttons: a link among buttons reads as a caption.
        var showLog = new Button { Content = L("显示日志", "Show log") };
        showLog.Click += (_, _) => AppLog.ShowLog();
        Sheet.Shape(showLog);
        var copy = new Button { Content = L("复制诊断信息", "Copy diagnostics") };
        copy.Click += (_, _) =>
        {
            AppLog.CopyReport();
            RefreshDiagnostics();
        };
        _diagnostics.Body.Add(new CardRow
        {
            Glyph = Glyphs.DataUsage, Title = L("诊断信息", "Diagnostics"),
            Help = L("设置、最近听写的耗时和应用日志，不含听写内容和密钥。可以粘贴到问题报告里",
                     "Settings, recent timings and the app’s log, with no dictated text and no keys. Paste it into a bug report"),
            Trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { showLog, copy } },
        });
        // The project's links (WO-217: they were at the sidebar's foot).
        _diagnostics.Body.Add(LinkRow(Glyphs.Code, L("项目主页", "Project page"), L("开源，MIT 许可证", "Open source, MIT licence"), ProjectLinks.Repository));
        _diagnostics.Body.Add(LinkRow(Glyphs.News, L("所有版本", "All releases"), L("每个版本及其改动", "Every version and what changed"), ProjectLinks.Releases));
        _diagnostics.Body.Add(LinkRow(Glyphs.Message, L("报告问题", "Report an issue"),
                                      L("先在「关于与诊断」里复制诊断信息", "Copy diagnostics first, under About & diagnostics"), ProjectLinks.NewIssue));
    }

    /// <summary>One of the project's pages on GitHub: what it is, and at the row's end the arrow that opens it in the browser.</summary>
    private static CardRow LinkRow(string glyph, string title, string help, Uri url)
    {
        var open = new Button
        {
            Content = Ui.Icon(Glyphs.OpenInNew, IconSize.Regular, Sheet.SecondaryBrush),
            Width = Sheet.ControlHeight, Height = Sheet.ControlHeight, MinWidth = 0, MinHeight = 0,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        open.Click += (_, _) => Updater.OpenInBrowser(url);
        ToolTipService.SetToolTip(open, title + " · " + help);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(open, title);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(open, help);
        return new CardRow { Glyph = glyph, Title = title, Trailing = open };
    }

    private string CheckHelp() => _settings.AutoInstallUpdates
        ? L("每天一次，在后台下载", "Once a day. Downloads in the background")
        : L("每天一次，在后台下载，由你决定何时安装", "Once a day. Downloads in the background; installs when you choose");

    private string UpdateStatus()
    {
        var version = _updater.Update?.Version.ToString() ?? "";
        return _updater.Phase switch
        {
            Updater.UpdatePhase.Idle when _updater.IsDevelopmentBuild => L("开发版本不会检查更新", "Development builds don’t check for updates"),
            Updater.UpdatePhase.Idle => _updater.LastChecked is { } date
                ? L("上次检查：", "Last checked ") + Formatting.ShortStamp(date)
                : L("还没有检查过", "Not checked yet"),
            Updater.UpdatePhase.Checking => L("正在检查…", "Checking…"),
            Updater.UpdatePhase.UpToDate => _updater.LastChecked is { } at
                ? L($"已是最新版本，{Formatting.ShortStamp(at)} 检查", $"Up to date, checked {Formatting.ShortStamp(at)}")
                : L("已是最新版本", "You’re up to date"),
            Updater.UpdatePhase.Available => L($"有新版本 {version}", $"Version {version} is available"),
            Updater.UpdatePhase.Downloading => L($"正在下载 {version}… {(int)(_updater.Progress * 100)}%",
                                                 $"Downloading {version}… {(int)(_updater.Progress * 100)}%"),
            Updater.UpdatePhase.Ready when _updater.InstallPending => L("这次听写结束后自动重启并更新", "Restarts to update when this dictation finishes"),
            Updater.UpdatePhase.Ready when _settings is { AutoCheckUpdates: true, AutoInstallUpdates: true } => _updater.GaveUpInstalling
                ? L($"{version} 没能自动安装，请点重启并更新", $"{version} couldn't install by itself. Restart to update")
                : L($"{version} 已下载，会自动安装", $"{version} is downloaded and will install by itself"),
            Updater.UpdatePhase.Ready => L($"{version} 已下载，重启即可完成更新", $"{version} is downloaded. Restart to finish updating"),
            Updater.UpdatePhase.Installing => L("正在重启…", "Restarting…"),
            _ => _updater.Error ?? "",
        };
    }

    private UIElement? UpdateAction()
    {
        switch (_updater.Phase)
        {
            case Updater.UpdatePhase.Checking or Updater.UpdatePhase.Installing:
                return new ProgressRing { IsActive = true, Width = IconSize.Medium, Height = IconSize.Medium };
            case Updater.UpdatePhase.Downloading:
                _downloadBar = new ProgressBar { Maximum = 100, Value = _updater.Progress * 100, Width = Space.XXXL + Space.XXL, VerticalAlignment = VerticalAlignment.Center };
                return _downloadBar;
            case Updater.UpdatePhase.Ready:
                var restart = new Button
                {
                    Content = L("重启并更新", "Restart to update"),
                    Style = (Style)Application.Current.Resources["AccentButtonStyle"],
                    IsEnabled = !_updater.InstallPending,
                };
                restart.Click += (_, _) => _updater.InstallAndRestart();
                return restart;
            case Updater.UpdatePhase.Available when _updater.Update is { } update:
                var download = new Button { Content = L("前往下载…", "Download…") };
                download.Click += (_, _) => Updater.OpenInBrowser(update.PageUrl);
                return download;
            case Updater.UpdatePhase.Idle or Updater.UpdatePhase.UpToDate or Updater.UpdatePhase.Failed when !_updater.IsDevelopmentBuild:
                // A bordered button, as Download… and Restart to update in the same place (round 13c SF-10, 13b SF-5):
                // as a text link it read as the switch's label rather than an action of its own. As macOS.
                var checkNow = new Button { Content = L("检查更新", "Check now") };
                checkNow.Click += (_, _) => _updater.CheckNow();
                return checkNow;
            default:
                return null;
        }
    }

    internal static ToggleSwitch Toggle(bool value, Action<bool> set)
    {
        var toggle = new ToggleSwitch { IsOn = value, OnContent = "", OffContent = "", MinWidth = 0 };
        toggle.Toggled += (_, _) => set(toggle.IsOn);
        return toggle;
    }

    private string? SelectedMicrophoneId => _settings.MicrophoneId.Length == 0 ? null : _settings.MicrophoneId;

    /// <summary>Shows the devices last read, and reads them again (see <see cref="MicrophoneList"/>).</summary>
    private void RefreshMicrophones()
    {
        if (MicrophoneList.Last is { } known) ShowMicrophones(known);
        _ = ReadMicrophones();
    }

    /// <summary>Reads the devices off the UI thread, then shows them; a tick while a read is still going adds none.</summary>
    private async Task ReadMicrophones()
    {
        if (_readingMicrophones) return;
        _readingMicrophones = true;
        try
        {
            var snapshot = await MicrophoneList.ReadAsync();
            if (!_closed) ShowMicrophones(snapshot);
        }
        catch (Exception e)
        {
            AppLog.Debug("microphones", $"couldn't list the microphones: {e.Message}");
        }
        finally
        {
            _readingMicrophones = false;
        }
    }

    /// <summary>Refills the device list when a microphone is connected, removed or becomes the default.</summary>
    private void ShowMicrophones(MicrophoneList.Snapshot snapshot)
    {
        _microphonesKnown = true;
        _microphones = snapshot.All;
        _defaultMicrophone = snapshot.Default;
        var chosen = _settings.MicrophoneId;
        var key = string.Join("|", _microphones.Select(m => m.Id + m.Name)) + "#" + _defaultMicrophone?.Name + "#" + chosen;
        if (key == _pickerKey) return;
        _pickerKey = key;
        _fillingPicker = true;
        _micPicker.Items.Clear();
        // "System default" alone in the picker (round-9 judge: with the device's name after it, it was cut off), and the
        // device it stands for under the row's title (RefreshInputSubtitle). As on macOS.
        _micPicker.Items.Add(new ComboBoxItem { Content = L("跟随系统", "System default"), Tag = "" });
        foreach (var microphone in _microphones) _micPicker.Items.Add(new ComboBoxItem { Content = microphone.Label, Tag = microphone.Id });
        if (chosen.Length > 0 && _microphones.All(m => m.Id != chosen))
        {
            _micPicker.Items.Add(new ComboBoxItem { Content = L("未连接的设备", "Disconnected device"), Tag = chosen });
        }
        _micPicker.SelectedItem = _micPicker.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == chosen) ?? _micPicker.Items[0];
        _fillingPicker = false;
        RefreshInputSubtitle();
        RefreshMicrophoneFooter();
    }

    /// <summary>With "System default" picked, the microphone that is now (macOS: <c>defaultMicrophoneLine</c>).</summary>
    private void RefreshInputSubtitle()
    {
        var line = _settings.MicrophoneId.Length == 0 && _defaultMicrophone is { } current
            ? L($"当前：{current.Name}", $"Now: {current.Name}")
            : null;
        if (_inputRow.Subtitle != (line ?? "")) _inputRow.Subtitle = line;
    }

    private void RefreshMicrophoneFooter()
    {
        if (_tester.Error is { } error)
        {
            _microphone.Footer = error;
            return;
        }
        // Not known to be missing before the first read is in.
        if (!_microphonesKnown)
        {
            _microphone.Footer = null;
            return;
        }
        var chosen = _settings.MicrophoneId;
        if (chosen.Length == 0)
        {
            _microphone.Footer = _defaultMicrophone?.IsVirtual == true
                ? L("系统默认的输入是虚拟设备，如果听写没有声音，请在上面选择真正的麦克风。",
                    "The default input is a virtual device. If dictations come out empty, pick your real microphone above.")
                : null;
            return;
        }
        var device = _microphones.FirstOrDefault(m => m.Id == chosen);
        if (device == null
            && MicrophoneChoice.Pick(chosen, _settings.RecentMicrophones, id => _microphones.Any(m => m.Id == id)) is { } standInId
            && _microphones.FirstOrDefault(m => m.Id == standInId) is { } standIn)
        {
            _microphone.Footer = L($"选中的麦克风没有连接，暂时使用“{standIn.Name}”。",
                                   $"The chosen microphone isn't connected, so “{standIn.Name}” is used until it's back.");
            return;
        }
        _microphone.Footer = device == null
            ? L("选中的麦克风没有连接，暂时使用系统默认输入。", "The chosen microphone isn't connected, so the default input is used until it's back.")
            : device.IsVirtual
                ? L("这是虚拟设备，如果听写没有声音，请换成真正的麦克风。", "This is a virtual device. If dictations come out empty, pick a real microphone.")
                : null;
    }

    private void RefreshTester()
    {
        _meter.Set(_tester.Level, _tester.Peak);
        // Always in the row (round-9 judge), flat at rest, so the row shows what Test does before it's pressed. As on macOS.
        if (!_tester.IsRunning) _meter.Set(0, 0);
        _testButton.Content = _tester.IsRunning ? L("停止", "Stop") : L("测试", "Test");
        RefreshMicrophoneFooter();
    }

    /// <summary>
    /// The permissions (WO-184): while both are allowed, one row that says so and opens them (two rows of "✓ Allowed" had
    /// the best place of the page); with the microphone's missing, a row each. As macOS' <c>PermissionsSection</c>.
    /// </summary>
    private void ShowPermissions(bool allAllowed)
    {
        _permissions.Body.Clear();
        _permissionsFold?.Remove(_microphonePermission);
        _permissionsFold?.Remove(_keyboardPermission);
        _permissionsFold = null;
        if (!allAllowed)
        {
            _permissions.Body.Add(_microphonePermission);
            _permissions.Body.Add(_keyboardPermission);
            return;
        }
        var header = new CardRow
        {
            Glyph = Glyphs.CheckMark, Title = L("麦克风", "Microphone") + " · " + L("键盘与粘贴", "Keyboard & paste"),
        };
        var fold = new FoldGroup(header, new ContentControl
        {
            Content = Sheet.Status(L("全部已允许", "All allowed")), IsTabStop = false, VerticalAlignment = VerticalAlignment.Center,
        });
        fold.Add(_microphonePermission);
        fold.Add(_keyboardPermission);
        // The chevron ends on the column's edge, as the Links fold's (its button has 8 px round the glyph).
        if (header.Trailing is FrameworkElement end) end.Margin = new Thickness(0, 0, -Space.S, 0);
        _permissionsFold = fold;
        _permissions.Body.Add(fold);
    }

    /// <summary>A landing on a permission's row (search, Home's setup issues) opens the fold it's in (WO-184).</summary>
    protected override bool RevealForLanding(string section, string? row)
    {
        if (row == null || section != _permissions?.Title || _permissionsFold is not { IsOpen: false } fold) return false;
        fold.IsOpen = true;
        return true;
    }

    private bool? _micShown;

    /// <summary>
    /// The microphone's permission row (round 11): "✓ Allowed" at its end, or "Needed for dictation" (a warning dot) and
    /// Grant…, which opens Windows' microphone privacy settings. Made again only when the permission changes.
    /// </summary>
    private void RefreshPermissions()
    {
        var granted = Permissions.MicrophoneGranted;
        if (_micShown == granted) return;
        _micShown = granted;
        ShowPermissions(granted);
        if (granted)
        {
            _microphonePermission.Trailing = Sheet.Status(L("已允许", "Allowed"));
            return;
        }
        var dot = new Border
        {
            Width = 6, Height = 6, CornerRadius = new CornerRadius(3),
            Background = Brand.WarningFillBrush, VerticalAlignment = VerticalAlignment.Center,
        };
        var needed = Ui.Text(L("听写需要它", "Needed for dictation"), TextRole.RowTitle, Sheet.SecondaryBrush);
        needed.VerticalAlignment = VerticalAlignment.Center;
        var grant = new Button { Content = L("授权…", "Grant…") };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(grant, L("授权…", "Grant…") + " " + L("麦克风", "Microphone"));
        grant.Click += (_, _) => Permissions.OpenMicrophoneSettings();
        _microphonePermission.Trailing = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Space.S,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, VerticalAlignment = VerticalAlignment.Center, Children = { dot, needed } },
                grant,
            },
        };
    }

    private void RefreshLaunchState()
    {
        _updating = true;
        _launchToggle.IsOn = LaunchAtLogin.IsEnabled;
        _updating = false;
        foreach (var element in _showHomeRow) element.Visibility = _launchToggle.IsOn ? Visibility.Visible : Visibility.Collapsed;
        if (_launchError != null)
        {
            _preferences.Footer = L("无法修改：", "Couldn't change it: ") + _launchError;
        }
        else if (LaunchAtLogin.NeedsApproval)
        {
            _preferences.Footer = L("需要在「任务管理器 → 启动应用」中启用 OpenTypeless。",
                                    "Enable OpenTypeless in Task Manager → Startup apps.");
        }
        else
        {
            _preferences.Footer = null;
        }
    }
}
