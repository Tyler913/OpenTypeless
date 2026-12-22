// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Input;
using OpenTypeless.Native;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// Keys &amp; modes (WO-100; it was Shortcut): the dictation key, Ask beside it, the other shortcuts and edit-by-voice on
/// the left; how it works, Finish and send and the links on the right; then the other modes, Translation (its chord and
/// language, from Vocabulary &amp; Style) and Live preview (from General), each under whichever column ends higher. Two
/// columns (WO-101), one on a narrow window. As macOS' <c>ShortcutPage</c>.
/// </summary>
public sealed class ShortcutPage : PageBase
{
    /// <summary>Translation, kept across renders (its pickers keep their state); taken out of the old columns before each.</summary>
    private readonly TranslationSection _translation = new();
    private SheetColumns? _columns;
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly HotkeyRecorder _recorder;
    /// <summary>Records the actions' shortcuts; <see cref="_recordingAction"/> says whose.</summary>
    private readonly HotkeyRecorder _actionRecorder;
    private ShortcutAction? _recordingAction;
    /// <summary>
    /// Polls whether the dictation key is held down now, so its chip can show it: live proof the key works (macOS polls
    /// the modifier flags the same way). A modifier-only shortcut's key passes through the hook, so its async state is true.
    /// </summary>
    private readonly DispatcherQueueTimer _heldTimer;
    /// <summary>The dictation key's chip, as drawn last; null while a new key is being recorded.</summary>
    private DropDownButton? _keyChip;
    private bool _held;

    public ShortcutPage(SettingsWindow window) : base(SettingsPage.Keys)
    {
        _recorder = new HotkeyRecorder(() => Win32.GetForegroundWindow() == window.Hwnd);
        _recorder.Changed += Render;
        _actionRecorder = new HotkeyRecorder(() => Win32.GetForegroundWindow() == window.Hwnd) { AllowsModifierOnly = false };
        _actionRecorder.Changed += Render;
        _settings.PropertyChanged += OnSettingsChanged;
        _heldTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _heldTimer.Interval = TimeSpan.FromMilliseconds(50);
        _heldTimer.IsRepeating = true;
        _heldTimer.Tick += (_, _) => PollHeld();
        // The snapshots draw the page at rest: no key is held there.
        if (!UISnapshots.Active) _heldTimer.Start();
        Render();
    }

    /// <summary>An amber edge round the dictation key's chip while the key is held, and none once it's let go.</summary>
    private void PollHeld()
    {
        var hotkey = _settings.Hotkey;
        var held = hotkey.IsModifierOnly && (Win32.GetAsyncKeyState(hotkey.KeyCode) & 0x8000) != 0;
        if (held == _held) return;
        _held = held;
        if (_keyChip == null) return;
        _keyChip.BorderBrush = held ? Brand.VoiceBrush : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        _keyChip.BorderThickness = new Thickness(held ? 1 : 0);
    }

    protected override void OnClosed()
    {
        _recorder.Stop();
        _actionRecorder.Stop();
        _heldTimer.Stop();
        _settings.PropertyChanged -= OnSettingsChanged;
        _translation.Close();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppSettings.Hotkey) or nameof(AppSettings.Shortcuts) or nameof(AppSettings.TranslationEnabled)
            or nameof(AppSettings.TranslationLanguage) or nameof(AppSettings.TranslationOtherLanguage) or nameof(AppSettings.TranslationChord)
            or nameof(AppSettings.CommandModeEnabled) or nameof(AppSettings.CommandChord))
        {
            DispatcherQueue.TryEnqueue(Render);
        }
    }

    /// <summary>
    /// Command mode: on or off, and the key that, pressed while the dictation shortcut is held, makes the recording an
    /// instruction for the text selected in the app in front (see <see cref="SelectionCommand"/>).
    /// </summary>
    private CardSection CommandModeSection()
    {
        var key = _settings.CommandChord.Label();
        var section = new CardSection
        {
            Title = L("用语音编辑选中的文字", "Edit selected text by voice"),
            Help = L($"选中任意应用里的文字，按住听写快捷键时再按一下 {key}，说出怎么改（“正式一点”“翻译成英文”“修正语法”），松开后选中的文字就会被替换，可以用撤销恢复。问关于它的问题（“这是什么意思”），答案会显示并复制。没有选中文字时什么都不会改；密码框和终端不会被读取。",
                     $"Select text in any app, hold the dictation shortcut and press {key} too, and say how to change it (“more formal”, “translate to English”, “fix the grammar”): when you let go, the selection is replaced, and Undo brings it back. Ask about it (“what does this mean”) and the answer is shown and copied. Nothing changes when no text is selected; password fields and terminals are never read.")
                   + "\n\n" + L("想问任何问题（选没选中文字都行），用「提问」，它有自己的按键。",
                                  "To ask about anything, selected or not, use Ask (its own key)."),
        };
        var enabled = new ToggleSwitch { IsOn = _settings.CommandModeEnabled, OnContent = "", OffContent = "", MinWidth = 0 };
        enabled.Toggled += (_, _) => _settings.CommandModeEnabled = enabled.IsOn;
        section.Body.Add(new CardRow
        {
            Glyph = Glyphs.Wand, Title = L("编辑模式", "Command mode"),
            Trailing = enabled,
        });
        if (!_settings.CommandModeEnabled) return section;
        var chords = TranslationChords.All;
        var chord = new ComboBox { Width = ShortPickerWidth };
        foreach (var option in chords) chord.Items.Add(option.Label());
        chord.SelectedIndex = Math.Max(0, Array.IndexOf(chords, _settings.CommandChord));
        chord.SelectionChanged += (_, _) => _settings.CommandChord = chords[Math.Max(0, chord.SelectedIndex)];
        section.Body.Add(new CardDivider());
        section.Body.Add(new CardRow
        {
            Glyph = Glyphs.Shift, Title = L("切换键", "Switch key"),
            Subtitle = _settings.CommandChordClashes ? L("和翻译模式的切换键相同，请换一个", "Translation mode uses this key too — pick another") : null,
            Help = L("按住听写快捷键时按下它（左右两边都可以）", "Pressed while you hold the dictation shortcut (either side)"),
            // What the key makes, in keys: the dictation key and this one ("Right Alt + Ctrl"), as on macOS.
            Trailing = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap,
                Children = { new Chord([.. _settings.Hotkey.KeyCaps, _settings.CommandChord.KeyCap()]) { VerticalAlignment = VerticalAlignment.Center }, chord },
            },
        });
        return section;
    }

    /// <summary>A warning when the dictation hotkey takes the send key's presses (see <see cref="SendKeys.IsTakenByHotkey"/>).</summary>
    private string? SendKeyWarning()
    {
        var hotkey = _settings.Hotkey;
        if (!_settings.SendKey.IsTakenByHotkey(hotkey.KeyCode, hotkey.IsModifierOnly, SendKeyText.Codes)) return null;
        return L("听写快捷键也用到了这个键，录音时会先被当作听写快捷键，发送键就不起作用了。请换一个发送键或快捷键。",
                 "Your dictation shortcut uses this key too, and while recording it's read as the shortcut first, so the send key won't work. Pick another send key or shortcut.");
    }

    /// <summary>
    /// Round 11: a quiet sheet in two columns (<see cref="SheetColumns"/>). Left, the shortcuts: a row for each, its keys
    /// as a chip at the end and Record / Reset / Clear as quiet text before it; the AltGr notes as rows of the sections
    /// they're about; the edit-by-voice key under them. Right, how the key works and the options. One column on a narrow window, left
    /// first. No hero: the dictation key is the first row. As on macOS.
    /// </summary>
    private void Render()
    {
        var hotkey = _settings.Hotkey;
        // Translation's section stays the same object: out of the old columns before they go.
        _columns?.Last.Remove(_translation.Section);
        Body.Children.Clear();
        _keyChip = null;
        _held = false;
        var columns = _columns = new SheetColumns();

        // A refused shortcut or a clash: flat banners (a 1 px outline in the warning's colour, no fill) under the section
        // they're about, as macOS' (round 11a: the InfoBar was the loudest thing on the page).
        columns.Left.Add(DictationSection(hotkey));
        if (_recorder.Message is { } message) columns.Left.Add(new Banner(Glyphs.Warning, Tint.Orange, message));
        // Ask's refusals under the section its row is in (WO-98), the other actions' under theirs.
        var askRecording = _recordingAction == ShortcutAction.Ask;
        if (askRecording && _actionRecorder.Message is { } askMessage) columns.Left.Add(new Banner(Glyphs.Warning, Tint.Orange, askMessage));
        var actionShortcuts = ShortcutActions.All.Select(_settings.Shortcut).OfType<Hotkey>().ToList();
        // The AltGr notes only where a layout has AltGr (WO-67: they showed on a US layout, where they're not true).
        columns.Left.Add(ActionsSection(actionShortcuts.Any(shortcut => shortcut.BlocksAltGr) && KeyboardLayouts.AnyHasAltGr()));
        if (!askRecording && _actionRecorder.Message is { } actionMessage) columns.Left.Add(new Banner(Glyphs.Warning, Tint.Orange, actionMessage));
        columns.Left.Add(CommandModeSection());
        if (hotkey.ShadowsCommonShortcut || actionShortcuts.Any(shortcut => shortcut.ShadowsCommonShortcut))
        {
            columns.Left.Add(new Banner(Glyphs.Warning, Tint.Orange,
                L("这个组合会在所有应用里覆盖同名的快捷键。", "This combination overrides the same shortcut in every app.")));
        }

        columns.Right.Add(UsageSection(hotkey));
        columns.Right.Add(SendSection());
        columns.Right.Add(LinksSection());
        // The other modes (WO-100): under whichever column ends higher, last in one column.
        columns.Last.Add(_translation.Section);
        columns.Last.Add(LivePreviewSection());
        UseColumns(columns);
    }

    /// <summary>
    /// Live preview, a mode (WO-100; it was under General's While recording): the words in the capsule as you speak, from
    /// Windows speech recognition. As macOS' <c>livePreviewSection</c>.
    /// </summary>
    private CardSection LivePreviewSection()
    {
        var section = new CardSection { Title = L("实时预览", "Live preview") };
        section.Body.Add(new CardRow
        {
            Glyph = Glyphs.Eye, Title = L("实时预览（测试版）", "Live preview (beta)"),
            Subtitle = L("说话时在录音条里显示识别到的文字", "Show words in the capsule as you speak"),
            Help = L("说话时在录音条上方显示识别到的文字，由 Windows 语音识别提供：需要安装对应语言的语音包，并在「隐私和安全性 → 语音」里打开在线语音识别（语音会发送给微软识别），它使用默认麦克风。只是预览：插入的文字仍然来自语音转文字服务商。",
                     "Shows what you're saying above the capsule as you talk, recognised by Windows speech recognition. It needs the language's speech pack and online speech recognition on under Privacy & security → Speech (your voice is then sent to Microsoft to recognise), and listens to the default microphone. Only a preview: the inserted text still comes from your speech-to-text provider."),
            Trailing = GeneralPage.Toggle(_settings.LivePreview, on => _settings.LivePreview = on),
        });
        return section;
    }

    /// <summary>
    /// The dictation key as the section's first row (round 11: the round 9 hero flattened): its keys as a chip that opens
    /// the ready-made keys, Record and (once changed) Reset before it, always in sight (round 11a: they showed only under
    /// the pointer). Under it the ready-made keys side by side, one click each. Under the section, what the key can be
    /// and, with Right Alt, the AltGr caution, in the footer's caption (round 13a).
    /// </summary>
    private CardSection DictationSection(Hotkey hotkey)
    {
        // What the key can be, under the section that sets it (round 13a: it hung under How it works). With Right Alt,
        // the AltGr caution under it in the same caption (round 13a: a full row read as primary text on any layout).
        var footer = L("可以是单个修饰键（如 右 Ctrl、右 Alt），也可以是组合键（如 Alt + Space、F5）", "A single modifier (Right Ctrl, Right Alt…) or a combination (Alt + Space, F5…)");
        if (hotkey.IsModifierOnly && hotkey.KeyCode == Hotkey.VK_RMENU && KeyboardLayouts.AnyHasAltGr())
        {
            footer += "\n" + L("在德语、法语等键盘布局里，右 Alt 是 AltGr，用来输入 @、€ 等字符。如果你要用它打字，请换一个快捷键。",
                               "On keyboard layouts such as German or French, Right Alt is AltGr and types characters like @ and €. If you use it for typing, pick another shortcut.");
        }
        var section = new CardSection { Title = L("听写快捷键", "Dictation shortcut"), Footer = footer };
        var recording = _recorder.IsRecording;
        var links = new List<Button>();
        if (recording)
        {
            links.Add(Sheet.Link(L("取消", "Cancel"), _recorder.Stop));
        }
        else
        {
            links.Add(Named(Sheet.Link(L("录制", "Record"), RecordHotkey), L("录制快捷键", "Record shortcut")));
            if (hotkey != Hotkey.Default)
            {
                links.Add(Sheet.Link(L("恢复默认", "Reset"), () =>
                {
                    _recorder.Stop();
                    _settings.Hotkey = Hotkey.Default;
                }));
            }
        }
        section.Body.Add(ShortcutRow(L("开始听写", "Start dictating"), null, null, links, true,
                                     recording ? RecordingChip() : KeyMenu(hotkey)));
        section.Body.Add(new CardRow { Title = L("常用按键", "Common keys"), Trailing = PresetPicker(hotkey) });
        // Ask is a mode beside dictation (WO-98), not one of the More shortcuts: its key and what it does, after the
        // dictation key's own rows.
        section.Body.Add(ActionRow(ShortcutAction.Ask));
        return section;
    }

    /// <summary>
    /// The ready-made dictation keys side by side (Right Alt · Right Ctrl · Right Shift), the chosen one selected; none is
    /// while a recorded key is in use. One click picks one. As macOS' presetPicker.
    /// </summary>
    private SegmentedChoice PresetPicker(Hotkey hotkey)
    {
        var presets = Hotkey.Presets;
        var picker = new SegmentedChoice(presets.Select(key => key.DisplayName).ToList(), Array.IndexOf(presets, hotkey),
                                         L("常用按键", "Common keys"))
        {
            VerticalAlignment = VerticalAlignment.Center,
        };
        picker.SelectionChanged = index =>
        {
            if (index < 0 || index >= presets.Length || presets[index] == _settings.Hotkey) return;
            _recorder.Stop();
            _settings.Hotkey = presets[index];
        };
        return picker;
    }

    /// <summary>
    /// The dictation key's chip: its keys on the control fill; a click opens the ready-made keys (and a recorded one) to
    /// pick from, and Record shortcut. While the key is held, an amber edge round it (<see cref="PollHeld"/>).
    /// </summary>
    private DropDownButton KeyMenu(Hotkey hotkey)
    {
        var choices = Hotkey.Presets.Contains(hotkey) ? Hotkey.Presets : Hotkey.Presets.Append(hotkey).ToArray();
        var flyout = new MenuFlyout();
        foreach (var choice in choices)
        {
            var key = choice;
            var item = new RadioMenuFlyoutItem { Text = key.DisplayName, GroupName = "DictationKey", IsChecked = key == hotkey };
            item.Click += (_, _) =>
            {
                if (key == _settings.Hotkey) return;
                _recorder.Stop();
                _settings.Hotkey = key;
            };
            flyout.Items.Add(item);
        }
        flyout.Items.Add(new MenuFlyoutSeparator());
        var record = new MenuFlyoutItem { Text = L("录制快捷键", "Record shortcut") };
        record.Click += (_, _) => RecordHotkey();
        flyout.Items.Add(record);
        var chip = new DropDownButton
        {
            Content = new KeyCaps { Caps = hotkey.KeyCaps, VerticalAlignment = VerticalAlignment.Center },
            Flyout = flyout,
            BorderThickness = new Thickness(0),
        };
        ToolTipService.SetToolTip(chip, hotkey.DisplayName);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, L("听写快捷键", "Dictation shortcut"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(chip, hotkey.DisplayName);
        _keyChip = chip;
        return chip;
    }

    /// <summary>Records a new dictation key. An action's keys would start a dictation instead, and the action would never fire.</summary>
    private void RecordHotkey()
    {
        _actionRecorder.Stop();
        _recorder.OnRecorded = recorded =>
        {
            if (!recorded.IsModifierOnly && _settings.Shortcuts.ActionFor(recorded.Chord.KeyCode, recorded.Chord.Modifiers) is { } taken)
            {
                _recorder.Message = new ShortcutConflict.Action(taken).Message();
                Render();
            }
            else
            {
                _settings.Hotkey = recorded;
            }
        };
        _recorder.Start();
    }

    /// <summary>
    /// The actions with a shortcut of their own, a row each, as the dictation key's; when one of them is Ctrl + Alt with
    /// a key that types (<paramref name="blocksAltGr"/>), the AltGr note as a last row (round 11a, as the dictation key's).
    /// </summary>
    private CardSection ActionsSection(bool blocksAltGr)
    {
        var actions = new CardSection
        {
            Title = L("更多快捷键", "More shortcuts"),
            Help = L("在两次听写之间按下时生效。可以是 Ctrl / Alt / Shift / Win 组合键（如 Alt + Shift + Z），也可以是 F1–F24。",
                     "They work between dictations. Use a combination with Ctrl / Alt / Shift / Win (Alt + Shift + Z…) or F1–F24."),
        };
        // Every action but Ask, which is a mode of its own beside Start dictating (WO-98).
        foreach (var action in ShortcutActions.All.Where(action => action != ShortcutAction.Ask)) actions.Body.Add(ActionRow(action));
        if (blocksAltGr)
        {
            actions.Body.Add(new CardRow
            {
                Glyph = Glyphs.Info, Title = L("Ctrl + Alt 快捷键会挡住 AltGr 字符", "Ctrl + Alt shortcuts block AltGr characters"),
                Help = L("在德语、法语等键盘布局里，Ctrl + Alt 加字母就是 AltGr，用来输入 @、€ 等字符，这个快捷键会挡住它们。如果你要用它们打字，请换一个快捷键。",
                         "On keyboard layouts such as German or French, Ctrl + Alt with a letter is AltGr, which types characters like @ and €, so this shortcut would block them. If you type those, pick another shortcut."),
            });
        }
        return actions;
    }

    /// <summary>
    /// An action and its shortcut (as macOS' actionRow): the keys as a chip, or a dim "Not set"; a click on it, or Record,
    /// records a new one ("Press the new shortcut…" on an amber edge, Esc or a second click to stop), and Clear takes it off.
    /// </summary>
    private CardRow ActionRow(ShortcutAction action)
    {
        var recording = _actionRecorder.IsRecording && _recordingAction == action;
        var shortcut = _settings.Shortcut(action);
        var links = new List<Button>();
        if (recording)
        {
            links.Add(Sheet.Link(L("取消", "Cancel"), _actionRecorder.Stop));
        }
        else
        {
            links.Add(Named(Sheet.Link(L("录制", "Record"), () => Record(action)), L("录制快捷键", "Record shortcut")));
            if (shortcut != null)
            {
                links.Add(Named(Sheet.Link(L("清除", "Clear"), () => _settings.SetShortcut(action, null)), L("清除快捷键", "Clear shortcut")));
            }
        }
        var row = ShortcutRow(action.Title(), ActionGlyph(action), action.Subtitle(), links, recording, ActionChip(action, shortcut, recording));
        if (action.RowLine() is { } line) row.Subtitle = line;
        return row;
    }

    /// <summary>
    /// A shortcut as a sheet row (round 11, as macOS' ShortcutRow): its title and, at its end, its keys as a chip with its
    /// quiet text actions before it. The actions show while the pointer is over the row or one of them has the keyboard
    /// focus, or always when <paramref name="revealed"/> (while recording, Cancel); out of sight they're still there for
    /// the keyboard and Narrator.
    /// </summary>
    private static CardRow ShortcutRow(string title, string? glyph, string? help, IReadOnlyList<Button> links, bool revealed, UIElement chip)
    {
        var trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, VerticalAlignment = VerticalAlignment.Center };
        foreach (var link in links)
        {
            link.Opacity = revealed ? 1 : 0;
            trailing.Children.Add(link);
        }
        trailing.Children.Add(chip);
        var row = new CardRow { Title = title, Help = help, Trailing = trailing };
        if (glyph != null) row.Glyph = glyph;
        if (revealed) return row;
        var hovering = false;
        void Show(bool shown)
        {
            foreach (var link in links) link.Opacity = shown ? 1 : 0;
        }
        row.PointerEntered += (_, _) =>
        {
            hovering = true;
            Show(true);
        };
        row.PointerExited += (_, _) =>
        {
            hovering = false;
            Show(false);
        };
        row.PointerCanceled += (_, _) =>
        {
            hovering = false;
            Show(false);
        };
        foreach (var link in links)
        {
            link.GotFocus += (_, _) => Show(true);
            link.LostFocus += (_, _) =>
            {
                if (!hovering) Show(false);
            };
        }
        return row;
    }

    /// <summary>Gives a quiet text action the longer name Narrator says for it ("Record shortcut" for "Record").</summary>
    private static Button Named(Button button, string name)
    {
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, name);
        return button;
    }

    /// <summary>
    /// The dictation key's chip while a new one is being recorded: "Press the new shortcut…" on the control fill, an amber
    /// edge round it, as the capsule marks a recording. As macOS' RecordingChip.
    /// </summary>
    private static Border RecordingChip()
    {
        var text = Ui.Text(L("请按下新的快捷键…", "Press the new shortcut…"), TextRole.Detail, Sheet.PrimaryBrush);
        text.VerticalAlignment = VerticalAlignment.Center;
        text.MaxLines = 1;
        var chip = new Border
        {
            Height = Sheet.ControlHeight,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Background = Sheet.ControlFillBrush,
            BorderBrush = Brand.VoiceBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(Space.M, 0, Space.M, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = text,
        };
        ToolTipService.SetToolTip(chip, L("Esc 取消", "Esc to cancel"));
        return chip;
    }

    /// <summary>
    /// How the dictation key works, as a legend (round 11): hold, tap, Esc, each with its keys at the row's end; what the
    /// key can be is the Dictation shortcut section's footer. What the round 9 hero said in a line, and its "?" at length. As on macOS.
    /// </summary>
    private static CardSection UsageSection(Hotkey hotkey)
    {
        var section = new CardSection { Title = L("用法", "How it works") };
        section.Body.Add(new CardRow
        {
            Title = L("按住说话", "Hold to talk"),
            Subtitle = L("按住快捷键说话，松开后自动整理并插入到光标处", "Hold the shortcut while you speak; release to clean up and insert"),
            Trailing = LegendKeys(hotkey.KeyCaps),
        });
        section.Body.Add(new CardRow
        {
            Title = L("轻点一下：免手持", "Tap once: hands-free"),
            Subtitle = L("适合长段口述，说完再按一次结束", "For long dictation — press again when done"),
            Trailing = LegendKeys(hotkey.KeyCaps),
        });
        section.Body.Add(new CardRow
        {
            Title = L("Esc 取消", "Esc to cancel"),
            Subtitle = L("录音或处理过程中随时取消", "Cancel any time while recording or processing"),
            Trailing = LegendKeys(["Esc"]),
        });
        return section;
    }

    /// <summary>A legend row's keys: drawn, not read (the row's title says it).</summary>
    private static KeyCaps LegendKeys(IReadOnlyList<string> caps)
    {
        var keys = new KeyCaps { Caps = caps, VerticalAlignment = VerticalAlignment.Center };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(keys, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return keys;
    }

    /// <summary>
    /// Finish and send: the four choices side by side (as Models sets its clean-up strengths and macOS its segmented
    /// control): Off · Enter · Shift + Enter · Ctrl + Enter. macOS: Off · ↩ · ⇧↩ · ⌘↩.
    /// </summary>
    private CardSection SendSection()
    {
        var send = new CardSection { Title = L("说完即发送", "Finish and send"), Footer = SendKeyWarning() };
        var sendKeys = SendKeys.All;
        var sendPicker = new SegmentedChoice(sendKeys.Select(key => key.Title()).ToList(),
            Math.Max(0, Array.IndexOf(sendKeys, _settings.SendKey)), L("发送键", "Send key"))
        {
            VerticalAlignment = VerticalAlignment.Center,
        };
        sendPicker.SelectionChanged = index =>
        {
            if (index < 0 || index >= sendKeys.Length || sendKeys[index] == _settings.SendKey) return;
            _settings.SendKey = sendKeys[index];
            send.Footer = SendKeyWarning();
        };
        send.Body.Add(new CardRow
        {
            Glyph = Glyphs.Send, Title = L("发送键", "Send key"),
            Help = L("录音时按下它会结束听写，文字插入后再在同一个应用里按一次这个键把它发出去。免手持时可以一步说完并发送。",
                     "Press it while recording to end the dictation; once the text is in, the same key is pressed in that app to send it. Hands-free, that ends and sends in one go.")
                + "\n\n" + L("只在文字粘贴进录音时所在的应用后才按；文字只复制到剪贴板、按了 Esc 或锁屏时不会发送。",
                              "Only pressed once the text is pasted into the app you were dictating in: not when it only goes to the clipboard, after Esc, or once the screen locks."),
            Trailing = sendPicker,
        });
        return send;
    }

    /// <summary>The glyph an action's row leads with (macOS: the same meaning in <c>ShortcutPage.symbol(for:)</c>).</summary>
    private static string ActionGlyph(ShortcutAction action) => action switch
    {
        ShortcutAction.PasteLastDictation => Glyphs.Paste,
        // Glyphs.Undo is a Segoe glyph the bundled font doesn't have, and drew nothing (round-9 judge): the hooked arrow
        // back is the font's own, and macOS's arrow.uturn.backward's shape.
        ShortcutAction.UndoLastInsertion => Glyphs.Enter,
        ShortcutAction.Ask => Glyphs.Help,
        _ => Glyphs.Page,
    };

    /// <summary>
    /// Whether the links' list is open, kept while the page rebuilds itself; closed at first, in the UI snapshots too (as a
    /// user first sees it), which open it for the pictures that show it (<see cref="LinksFold"/>, WO-104).
    /// </summary>
    private bool _linksOpen;

    /// <summary>The links' fold as last built, for the UI snapshots' <c>bottom-*</c> and <c>links-*</c> pictures (WO-104).</summary>
    internal FoldGroup? LinksFold { get; private set; }

    /// <summary>How long a copy button shows its ✓ (the shared motion.feedback token, as on macOS).</summary>
    private static readonly TimeSpan CopiedFeedback = Motion.Feedback;

    /// <summary>
    /// opentypeless:// links (see <see cref="AppLink"/>): whether they may start a dictation, and under it, on the same
    /// card, folded away under one row (WO-32: a <see cref="FoldGroup"/>, as the Models page folds its groups and macOS
    /// folds these), each link with what it does, to copy into a launcher, a script or a Stream Deck.
    /// </summary>
    private FrameworkElement LinksSection()
    {
        var section = new CardSection
        {
            Title = L("链接", "Links"),
            Help = L("在启动器、脚本、Stream Deck 或“运行”对话框里打开这些链接，OpenTypeless 就会做对应的事。",
                     "Open these links from a launcher, a script, a Stream Deck or the Run dialog, and OpenTypeless does what they say."),
        };
        var allowed = new ToggleSwitch { IsOn = _settings.LinksStartDictation, OnContent = "", OffContent = "", MinWidth = 0 };
        allowed.Toggled += (_, _) => _settings.LinksStartDictation = allowed.IsOn;
        section.Body.Add(new CardRow
        {
            Glyph = Glyphs.Microphone, Title = L("允许链接开始听写", "Let links start dictation"),
            Help = L("打开后，链接可以开始听写，也可以粘贴、撤销或重做上一条。任何网页都能放这样的链接，所以默认关闭；停止、取消、草稿本和设置始终可用。",
                     "Lets links start a dictation, and paste, undo or redo the last one. Any web page can offer such a link, so it's off until you turn it on. Stop, cancel, Scratchpad and Settings always work."),
            Trailing = allowed,
        });

        // The fold's header as a row: an icon, the title, and before its chevron how many links are inside.
        var count = Ui.Text(AppLink.Examples.Length.ToString(System.Globalization.CultureInfo.CurrentCulture), TextRole.Body, Ui.Secondary);
        count.VerticalAlignment = VerticalAlignment.Center;
        var header = new CardRow { Glyph = Glyphs.Code, Title = L("用于启动器和脚本的链接", "Links for launchers and scripts") };
        var fold = new FoldGroup(header, new ContentControl { Content = count, IsTabStop = false, VerticalAlignment = VerticalAlignment.Center });
        foreach (var link in AppLink.Examples) fold.Add(LinkRow(link));
        // The fold's chevron button has 8 px of padding round its glyph: pulled out by that much, so the chevron ends on
        // the column's edge with the copy buttons and every other control (round 11a).
        if (header.Trailing is FrameworkElement end) end.Margin = new Thickness(0, 0, -Space.S, 0);
        fold.IsOpen = _linksOpen;
        fold.OpenChanged = open => _linksOpen = open;
        LinksFold = fold;
        section.Body.Add(new CardDivider());
        section.Body.Add(fold);
        return section;
    }

    /// <summary>
    /// A link: what it does, the link under it (monospaced, selectable, wrapping anywhere it must), and its copy button,
    /// named after what it does so Narrator tells the ten apart.
    /// </summary>
    private static Grid LinkRow(string link)
    {
        var summary = Summary(link);
        // A sheet's row (round 11): the summary in the row title's size, the link in the description's.
        var url = Ui.Text(link, TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
        url.FontFamily = new FontFamily("Cascadia Mono,Consolas");
        url.IsTextSelectionEnabled = true;
        var texts = new StackPanel
        {
            Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
            Children = { Ui.Text(summary, TextRole.RowTitle, Sheet.PrimaryBrush, wrap: true), url },
        };
        var glyph = Ui.Icon(Glyphs.Copy, IconSize.Regular, Ui.Secondary);
        // Borderless (round 9): ten bordered boxes down the list were the heaviest thing on the page.
        // No padding on its right: the glyph ends on the column's edge, as every other control (round 11a: 15 px short).
        var copy = new Button { Content = glyph, Padding = new Thickness(Space.S, Space.S, 0, Space.S), VerticalAlignment = VerticalAlignment.Center };
        Borderless(copy);
        ToolTipService.SetToolTip(copy, L("复制链接", "Copy link"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(copy, L($"复制链接：{summary}", $"Copy link: {summary}"));
        copy.Click += async (_, _) =>
        {
            TextInserter.CopyToClipboard(link);
            Ui.SetGlyph(glyph, Glyphs.CheckMark);
            await Task.Delay(CopiedFeedback);
            Ui.SetGlyph(glyph, Glyphs.Copy);
        };
        // No inset of its own: the fold sets its rows in (Sheet.FoldIndent), and they end at the column's edge.
        var row = new Grid
        {
            Padding = new Thickness(0, Sheet.RowVerticalPadding, 0, Sheet.RowVerticalPadding), // spacing-exempt: the sheet's 5
            MinHeight = Sheet.RowMinHeight,
            ColumnSpacing = Space.L,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        row.Children.Add(texts);
        Grid.SetColumn(copy, 1);
        row.Children.Add(copy);
        return row;
    }

    /// <summary>What <paramref name="link"/> does, in a few words.</summary>
    internal static string Summary(string link) => AppLink.Parse(link) switch
    {
        AppLink.Start => L("开始听写", "Start dictating"),
        AppLink.Toggle => L("开始或结束听写", "Start or finish dictating"),
        AppLink.Stop => L("结束听写并插入", "Finish and insert"),
        AppLink.Cancel => L("取消听写", "Cancel the dictation"),
        AppLink.PasteLast => ShortcutAction.PasteLastDictation.Title(),
        AppLink.UndoLast => ShortcutAction.UndoLastInsertion.Title(),
        AppLink.RedoLast { Choice: RedoChoice.CleanUp cleanUp } =>
            L($"用「{cleanUp.Strength.DisplayName()}」重新整理上一条", $"Clean up the last dictation again: {cleanUp.Strength.DisplayName()}"),
        AppLink.RedoLast { Choice: RedoChoice.Translate translate } =>
            L($"把上一条翻译成{translate.Target.DisplayName}", $"Translate the last dictation into {translate.Target.DisplayName}"),
        AppLink.Scratchpad => L("打开草稿本", "Open the Scratchpad"),
        AppLink.Settings => L("打开设置", "Open Settings"),
        _ => link,
    };

    /// <summary>
    /// An action's shortcut as a chip at its row's end (round 11, as macOS' ShortcutChip): its keys on the control fill, or
    /// a dim "Not set" with only a hairline round it; while recording, "Press the new shortcut…" on an amber edge. 26 tall,
    /// as the sheet's controls. A click records a new one, or stops recording.
    /// </summary>
    private Button ActionChip(ShortcutAction action, Hotkey? shortcut, bool recording)
    {
        UIElement face;
        if (recording) face = Ui.Text(L("请按下新的快捷键…", "Press the new shortcut…"), TextRole.Detail, Sheet.PrimaryBrush);
        else if (shortcut != null) face = new KeyCaps { Caps = shortcut.KeyCaps };
        else face = Ui.Text(L("未设置", "Not set"), TextRole.RowTitle, Sheet.SecondaryBrush);
        var unset = shortcut == null && !recording;
        var chip = new Button
        {
            Content = face,
            MinWidth = 0,
            MinHeight = Sheet.ControlHeight,
            Height = Sheet.ControlHeight,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Padding = new Thickness(recording || unset ? Space.M : Space.XS, 0, recording || unset ? Space.M : Space.XS, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (recording)
        {
            chip.BorderBrush = Brand.VoiceBrush;
            chip.BorderThickness = new Thickness(1);
        }
        else if (unset)
        {
            chip.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            chip.BorderBrush = Sheet.HairlineBrush;
            chip.BorderThickness = new Thickness(1);
        }
        ToolTipService.SetToolTip(chip, recording ? L("Esc 取消", "Esc to cancel") : L("录制快捷键", "Record shortcut"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, L("录制快捷键", "Record shortcut"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(chip,
            shortcut != null ? string.Join(" + ", shortcut.KeyCaps) : L("未设置", "Not set"));
        chip.Click += (_, _) =>
        {
            if (recording) _actionRecorder.Stop();
            else Record(action);
        };
        return chip;
    }

    /// <summary>A button drawn as its content alone, at rest and under the pointer: a key, a ✕, a copy glyph.</summary>
    private static void Borderless(Button button)
    {
        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        button.Background = transparent;
        button.BorderThickness = new Thickness(0);
        button.Resources["ButtonBackgroundPointerOver"] = transparent;
        button.Resources["ButtonBackgroundPressed"] = transparent;
        button.Resources["ButtonBorderBrushPointerOver"] = transparent;
        button.Resources["ButtonBorderBrushPressed"] = transparent;
    }

    /// <summary>The page's pickers' width (round 9 §4.0: short choices).</summary>
    private const double ShortPickerWidth = 160;

    /// <summary>Records <paramref name="action"/>'s shortcut; one that clashes (see <see cref="ShortcutConflict"/>) is refused, with the reason shown.</summary>
    private void Record(ShortcutAction action)
    {
        _recorder.Stop();
        _recordingAction = action;
        _actionRecorder.OnRecorded = recorded =>
        {
            if (_settings.Shortcuts.Conflict(recorded.Chord, action, _settings.Hotkey.Chord, Hotkey.VK_ESCAPE) is { } conflict)
            {
                _actionRecorder.Message = conflict.Message();
                Render();
            }
            else
            {
                _settings.SetShortcut(action, recorded);
            }
        };
        _actionRecorder.Start();
    }
}
