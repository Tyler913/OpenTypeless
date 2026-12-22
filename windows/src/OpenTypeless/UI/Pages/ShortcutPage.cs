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
/// Keys &amp; modes (WO-100; it was Shortcut). WO-105: the left column is the keys and the modes, the family Home shows
/// (one name each, Home's): the dictation key, then Modes, a row per mode with its glyph, a line of what it does, its keys
/// and its switch, its options folded under it. The right column is how the key works, Finish and send (the send key and
/// Press Enter together) and the other shortcuts. Links went to General. Two columns (WO-101), one on a narrow window. As
/// macOS' <c>ShortcutPage</c>.
/// </summary>
public sealed class ShortcutPage : PageBase
{
    /// <summary>Translate's options, kept across renders (its pickers and field keep their state); taken out of the old row before each.</summary>
    private readonly TranslationSection _translation = new();
    private readonly SettingsWindow _window;
    /// <summary>The modes whose fold is open, kept while the page rebuilds itself; none at first (the snapshots open <see cref="OpenModeInSnapshots"/>).</summary>
    private readonly HashSet<HomeMode> _openFolds = [];
    /// <summary>The speaker's own modes whose folds are open, by ID, and New mode's (WO-125).</summary>
    private readonly HashSet<string> _openModes = [];
    /// <summary>A custom mode's name or instruction being saved as it's typed: the page isn't drawn again for it, which would take the field's focus.</summary>
    private bool _savingMode;
    /// <summary>The mode whose fold the snapshots open (<c>keys-modes-open-&lt;lang&gt;.png</c>); null: every fold closed, as at first.</summary>
    internal static HomeMode? OpenModeInSnapshots;
    /// <summary>The custom mode, by name, whose fold the snapshots open (<c>keys-custom-mode-edit-en.png</c>, WO-125); null: none.</summary>
    internal static string? OpenCustomInSnapshots;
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
    /// <summary>
    /// The Modes card's chord rows (Ask's, Edit selection's and Translate's), which stack their keys together or not at
    /// all (WO-123); a new one each time the page is drawn.
    /// </summary>
    private RowFamily _modeFamily = new();
    /// <summary>Your modes' rows (WO-133): a family of their own, so their switches line up with each other.</summary>
    private RowFamily _customFamily = new();
    /// <summary>Your modes' rows as drawn last (WO-133): each mode's and New mode's own row (not its fold's), where a
    /// landing on one of them under Modes looks.</summary>
    private readonly List<CardRow> _yourModesRows = [];
    /// <summary>The dictation key's chip, as drawn last; null while a new key is being recorded.</summary>
    private DropDownButton? _keyChip;
    private bool _held;

    public ShortcutPage(SettingsWindow window) : base(SettingsPage.Keys)
    {
        _window = window;
        if (OpenModeInSnapshots is { } open) _openFolds.Add(open);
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
        // Not the other language's name: a page drawn again on every letter typed would take the field's focus away.
        if (e.PropertyName is nameof(AppSettings.Hotkey) or nameof(AppSettings.Shortcuts) or nameof(AppSettings.TranslationEnabled)
            or nameof(AppSettings.TranslationLanguage) or nameof(AppSettings.TranslationChord) or nameof(AppSettings.CommandModeEnabled)
            or nameof(AppSettings.CommandChord) or nameof(AppSettings.LivePreview) or nameof(AppSettings.HandsFreePause))
        {
            DispatcherQueue.TryEnqueue(Render);
        }
        // The speaker's own modes (WO-125): made, deleted, undone or turned on or off, not typed into.
        else if (e.PropertyName is nameof(AppSettings.CustomModes) or nameof(AppSettings.CustomModeSlots) && !_savingMode)
        {
            DispatcherQueue.TryEnqueue(Render);
        }
    }

    /// <summary>
    /// Edit selection's options (its fold, WO-105): the key that, pressed while the dictation shortcut is held, makes the
    /// recording an instruction for the text selected in the app in front (see <see cref="SelectionCommand"/>), then what
    /// the mode does.
    /// </summary>
    private StackPanel CommandModeOptions()
    {
        var key = _settings.CommandChord.Label();
        var chords = TranslationChords.All;
        var chord = new ComboBox { Width = ShortPickerWidth };
        foreach (var option in chords) chord.Items.Add(option.Label());
        chord.SelectedIndex = Math.Max(0, Array.IndexOf(chords, _settings.CommandChord));
        chord.SelectionChanged += (_, _) => _settings.CommandChord = chords[Math.Max(0, chord.SelectedIndex)];
        var options = ModeFold();
        options.Children.Add(new CardDivider { Inset = 0 });
        options.Children.Add(new CardRow
        {
            Title = L("切换键", "Switch key"),
            Subtitle = _settings.CommandChordClashes ? L("和「翻译」的切换键相同，请换一个", "Translate uses this key too — pick another") : null,
            Help = L("按住听写快捷键时按下它（左右两边都可以）", "Pressed while you hold the dictation shortcut (either side)"),
            Trailing = chord,
        });
        options.Children.Add(new CardDivider { Inset = 0 });
        options.Children.Add(ModeHelp(
            L($"选中任意应用里的文字，按住听写快捷键时再按一下 {key}，说出怎么改（“正式一点”“翻译成英文”“修正语法”），松开后选中的文字就会被替换，可以用撤销恢复。问关于它的问题（“这是什么意思”），答案会显示并复制。没有选中文字时什么都不会改；密码框和终端不会被读取。",
              $"Select text in any app, hold the dictation shortcut and press {key} too, and say how to change it (“more formal”, “translate to English”, “fix the grammar”): when you let go, the selection is replaced, and Undo brings it back. Ask about it (“what does this mean”) and the answer is shown and copied. Nothing changes when no text is selected; password fields and terminals are never read.")
            + "\n\n" + L("想问任何问题（选没选中文字都行），用「提问」，它有自己的按键。",
                           "To ask about anything, selected or not, use Ask (its own key).")));
        return options;
    }

    /// <summary>What a mode does, said in full at the end of its fold (WO-105: it was its section's "?"). As macOS' <c>ModeHelp</c>.</summary>
    internal static TextBlock ModeHelp(string text)
    {
        var help = Ui.Text(text, TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
        help.Margin = new Thickness(0, Space.S, 0, Space.S);
        return help;
    }

    /// <summary>A mode's fold: its rows, set in to where the mode's name starts (<see cref="ModeTextInset"/>).</summary>
    internal static StackPanel ModeFold() => new() { Padding = new Thickness(ModeTextInset, 0, 0, 0) };

    /// <summary>Where a mode's name starts in its row: past its glyph and the gap. Its fold's rows, and Ask's Common keys, are set in by it.</summary>
    internal const double ModeTextInset = IconSize.Large + Space.M;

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
        // Translate's options stay the same object: out of the old row before it goes.
        (_translation.Fold.Parent as Panel)?.Children.Remove(_translation.Fold);
        Body.Children.Clear();
        _keyChip = null;
        _held = false;
        _modeFamily = new RowFamily();
        _customFamily = new RowFamily();
        var columns = new SheetColumns();

        // A refused shortcut or a clash: flat banners (a 1 px outline in the warning's colour, no fill) under the section
        // they're about, as macOS' (round 11a: the InfoBar was the loudest thing on the page).
        columns.Left.Add(DictationSection(hotkey));
        if (_recorder.Message is { } message) columns.Left.Add(new Banner(Glyphs.Warning, Tint.Orange, message));
        columns.Left.Add(ModesSection(hotkey));
        // Ask's refusals under the section its row is in (WO-98), the other actions' under theirs.
        var askRecording = _recordingAction == ShortcutAction.Ask;
        if (askRecording && _actionRecorder.Message is { } askMessage) columns.Left.Add(new Banner(Glyphs.Warning, Tint.Orange, askMessage));
        var actionShortcuts = ShortcutActions.All.Select(_settings.Shortcut).OfType<Hotkey>().ToList();
        if (hotkey.ShadowsCommonShortcut || actionShortcuts.Any(shortcut => shortcut.ShadowsCommonShortcut))
        {
            columns.Left.Add(new Banner(Glyphs.Warning, Tint.Orange,
                L("这个组合会在所有应用里覆盖同名的快捷键。", "This combination overrides the same shortcut in every app.")));
        }

        columns.Right.Add(UsageSection(hotkey, _settings.HandsFreePause));
        columns.Right.Add(SendSection());
        // WO-133: Your modes and More shortcuts close the page, each under the column that ends higher (ColumnBalance), so
        // the two columns end together however many modes there are; in one column Your modes follows Modes, and More
        // shortcuts ends the page, as before. As on macOS.
        var yours = YourModesSection();
        columns.Last.Add(yours);
        columns.FollowsLeftInOneColumn(yours);
        // The AltGr notes only where a layout has AltGr (WO-67: they showed on a US layout, where they're not true).
        var actions = ActionsSection(actionShortcuts.Any(shortcut => shortcut.BlocksAltGr) && KeyboardLayouts.AnyHasAltGr());
        // A custom mode's refusals are said in its fold's Key row (WO-125); the others' under More shortcuts, with it.
        if (!askRecording && _recordingAction?.CustomSlot() is null && _actionRecorder.Message is { } actionMessage)
        {
            columns.Last.Add(new StackPanel { Spacing = Space.XL, Children = { actions, new Banner(Glyphs.Warning, Tint.Orange, actionMessage) } });
        }
        else
        {
            columns.Last.Add(actions);
        }
        UseColumns(columns);
    }

    /// <summary>
    /// The modes as Home lists them, under Home's names (<see cref="HomeModes"/>), but Dictate, which is the section above:
    /// Ask, Edit selection, Translate, Live preview, and Learn my style as a link to Style, where it's set. Each mode's
    /// options are folded under its row. As macOS' <c>modesSection</c>.
    /// </summary>
    private CardSection ModesSection(Hotkey hotkey)
    {
        var section = new CardSection { Title = HomeModes.SectionTitle };
        section.Body.Add(AskRow());
        // One click to a key for Ask, as for the dictation key (WO-105), set in under Ask's name.
        var common = new CardRow { Title = L("常用按键", "Common keys"), Trailing = AskPresetPicker(hotkey) };
        common.Margin = new Thickness(ModeTextInset, 0, 0, 0);
        section.Body.Add(common);
        section.Body.Add(ModeRow(HomeMode.EditSelection,
            L("选中文字，按住按键说出怎么改", "Select text, hold the keys and say how to change it"),
            trailing: new Chord([.. hotkey.KeyCaps, _settings.CommandChord.KeyCap()]) { VerticalAlignment = VerticalAlignment.Center },
            on: _settings.CommandModeEnabled, setOn: on => _settings.CommandModeEnabled = on, fold: CommandModeOptions(), family: _modeFamily));
        _translation.Update();
        section.Body.Add(ModeRow(HomeMode.Translate,
            L("说任何语言，插入的是翻译", "Speak any language; the translation goes in"),
            trailing: TranslateChord(hotkey),
            on: _settings.TranslationEnabled, setOn: on => _settings.TranslationEnabled = on, fold: _translation.Fold, family: _modeFamily));
        section.Body.Add(ModeRow(HomeMode.LivePreview,
            L("测试版：说话时在录音条里显示识别到的文字", "Beta: show words in the capsule as you speak"),
            help: L("说话时在录音条上方显示识别到的文字，由 Windows 语音识别提供：需要安装对应语言的语音包，并在「隐私和安全性 → 语音」里打开在线语音识别（语音会发送给微软识别），它使用默认麦克风。只是预览：插入的文字仍然来自语音转文字服务商。",
                    "Shows what you're saying above the capsule as you talk, recognised by Windows speech recognition. It needs the language's speech pack and online speech recognition on under Privacy & security → Speech (your voice is then sent to Microsoft to recognise), and listens to the default microphone. Only a preview: the inserted text still comes from your speech-to-text provider."),
            on: _settings.LivePreview, setOn: on => _settings.LivePreview = on));
        // Set on Style, with what it learned (WO-100): a link there, not a second switch.
        section.Body.Add(ModeRow(HomeMode.LearnStyle, L("从你发出的文字中学习", "From what you send"),
            trailing: Sheet.Link(L("在「风格」页 ›", "On Style ›"), () => _window.Land(HomeMode.LearnStyle.Anchor()))));
        return section;
    }

    /// <summary>
    /// Your modes (WO-133): a section of their own after Modes, "Your modes · 3 of 6" with the help WO-125 wrote, the
    /// speaker's modes in the order they were made, then New mode and the foot that undoes a deleted one. With no modes,
    /// "Your modes" over New mode alone. Its rows are landed on under Modes, as the settings index has them
    /// (<see cref="LandOnOwn"/>). As macOS' <c>yourModesSection</c>.
    /// </summary>
    private CardSection YourModesSection()
    {
        var count = _settings.CustomModes.Count;
        var section = new CardSection
        {
            Title = count == 0 ? L("你的模式", "Your modes")
                : L($"你的模式 · {count} / {CustomModes.Limit}", $"Your modes · {count} of {CustomModes.Limit}"),
            Help = L("你自己的模式按你写的指令改写你说的话：按住它的按键说话，松开后结果插入到光标处。指令会和你说的话一起发给整理模型。",
                     "A mode of your own rewrites what you say as your instruction asks: hold its key and speak, and the result goes in at the cursor. The instruction is sent with what you say to the clean-up model."),
        };
        _yourModesRows.Clear();
        void Add(StackPanel holder)
        {
            section.Body.Add(holder);
            if ((holder.Children[0] as Grid)?.Children.OfType<CardRow>().FirstOrDefault() is { } head) _yourModesRows.Add(head);
        }
        foreach (var custom in _settings.CustomModes) Add(CustomModeRow(custom));
        Add(NewModeRow());
        section.Body.Add(new UndoFoot(UndoFootModel.Keys, ModesUndoList));
        return section;
    }

    // MARK: - The speaker's own modes (WO-125)

    /// <summary>The name of the modes' list for its Undo foot.</summary>
    private const string ModesUndoList = "modes";

    /// <summary>The instruction's first line that has something on it: the row's line, cut to one line where it's drawn.</summary>
    internal static string FirstLine(string instruction) =>
        instruction.Replace("\r\n", "\n").Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) ?? "";

    /// <summary>"20 / 24": shown once <paramref name="count"/> reaches <paramref name="from"/>, so a short text has no number beside it.</summary>
    internal static string? Counter(int count, int limit, int from) =>
        count < from ? null : $"{LocalNumbers.Current.Count(count)} / {LocalNumbers.Current.Count(limit)}";

    /// <summary>
    /// A custom mode's row, in WO-123's layout: the sparkle in the page's hue, the name, the instruction's first line cut to
    /// one line, the key's chip, the switch and the chevron. Its fold has the name, the instruction, the key and Delete.
    /// </summary>
    private StackPanel CustomModeRow(CustomMode custom)
    {
        var action = _settings.SlotOf(custom.Id) is { } slot ? ShortcutActions.CustomMode(slot) : null;
        var recording = action is { } recorded && _actionRecorder.IsRecording && _recordingAction == recorded;
        var shortcut = action is { } bound ? _settings.Shortcut(bound) : null;
        UIElement chip = action is { } chipAction ? ActionChip(chipAction, shortcut, recording) : new StackPanel();
        var id = custom.Id;
        if (OpenCustomInSnapshots == custom.Name) _openModes.Add(id);
        CardRow? row = null;
        var fold = CustomModeFold(custom, action, shortcut, recording,
                                  renamed: name => { if (row != null) row.Title = name; },
                                  reworded: line => { if (row != null) row.Subtitle = line; });
        var holder = ModeRowOf(custom.Name, Glyphs.Sparkle, PageHue.Brush(SettingsPage.Keys), () => _openModes.Contains(id),
                               shown => { if (shown) _openModes.Add(id); else _openModes.Remove(id); },
                               FirstLine(custom.Instruction), trailing: chip, on: custom.IsOn,
                               setOn: on => _settings.SetCustomModeOn(id, on), fold: fold, family: _customFamily, cutsLine: true);
        row = (holder.Children[0] as Grid)?.Children.OfType<CardRow>().FirstOrDefault();
        return holder;
    }

    /// <summary>The instruction box's line (WO-137): the box's 14 px text, as WinUI sets its lines.</summary>
    private const double InstructionLineDips = 20;
    /// <summary>The instruction box's height bounds, in lines (WO-137): as macOS' CustomModeText.editorLines.</summary>
    private const int InstructionMinLines = 4, InstructionMaxLines = 12;

    /// <summary>The instruction box's height for <paramref name="lines"/> lines: the lines, its padding (Space.S above and
    /// below) and its 1 px edge top and bottom.</summary>
    private static double InstructionBoxHeight(int lines) => lines * InstructionLineDips + 2 * Space.S + 2;

    /// <summary>
    /// A custom mode's fold (WO-125): its name with a counter from 20 / 24, its instruction in a box that grows with its
    /// text from 4 to 12 lines (WO-137), then scrolls, with a counter from 1,200 / 1,500, its key (Record and Clear before
    /// the chip, as Ask's), and Delete, which the card's foot can undo. A change is kept as it's typed while the mode is valid (<see cref="CustomModes.Validate"/>);
    /// otherwise the reason shows under the box, and the mode stays as it was.
    /// </summary>
    private StackPanel CustomModeFold(CustomMode custom, ShortcutAction? action, Hotkey? shortcut, bool recording,
                                      Action<string> renamed, Action<string> reworded)
    {
        var fold = ModeFold();
        var id = custom.Id;
        var problem = Ui.Text("", TextRole.Detail, Brand.WarningBrush, wrap: true);
        problem.Visibility = Visibility.Collapsed;
        var nameCount = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
        nameCount.VerticalAlignment = VerticalAlignment.Center;
        var nameBox = StylePage.SheetBox(new TextBox { Text = custom.Name, Width = 200 });
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(nameBox, L("名称", "Name"));
        var instructionCount = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
        var instructionBox = new TextBox
        {
            // AcceptsReturn and TextWrapping before Text (WO-131): a TextBox that is single-line when its Text is set keeps
            // only the first line.
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Text = custom.Instruction,
            PlaceholderText = L("例如：把我说的话写成一封回复邮件", "For example: turn what I said into a reply email"),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            // WO-137: as tall as its text at its width, 4 to 12 lines, then its own scroller; Space.S under the last line.
            Padding = new Thickness(Space.S),
            MinHeight = InstructionBoxHeight(InstructionMinLines),
            MaxHeight = InstructionBoxHeight(InstructionMaxLines),
        };
        ScrollViewer.SetVerticalScrollBarVisibility(instructionBox, ScrollBarVisibility.Auto);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(instructionBox, L("指令", "Instruction"));
        void Fit()
        {
            nameCount.Text = Counter(nameBox.Text.Length, CustomModes.NameLimit, 20) ?? "";
            instructionCount.Text = Counter(instructionBox.Text.Length, CustomModes.InstructionLimit, 1_200) ?? "";
        }
        void Save()
        {
            Fit();
            var name = nameBox.Text;
            var instruction = instructionBox.Text.Replace("\r\n", "\n").Replace('\r', '\n');
            var reason = CustomModes.Validate(name, instruction, _settings.CustomModes, id);
            problem.Text = reason?.Message() ?? "";
            problem.Visibility = reason is null ? Visibility.Collapsed : Visibility.Visible;
            if (reason is not null || _settings.CustomModeById(id) is not { } current) return;
            // The boxes' own first TextChanged, as they load, carries the mode's text back (WO-131): a fold that's only
            // opened never writes.
            if (name == current.Name && instruction == current.Instruction) return;
            _savingMode = true;
            try
            {
                if (_settings.UpdateCustomMode(current with { Name = name, Instruction = instruction }))
                {
                    renamed(CustomModes.TrimmedName(name));
                    reworded(FirstLine(instruction));
                }
            }
            finally
            {
                _savingMode = false;
            }
        }
        nameBox.TextChanged += (_, _) => Save();
        instructionBox.TextChanged += (_, _) => Save();
        Fit();
        fold.Children.Add(new CardDivider { Inset = 0 });
        fold.Children.Add(new CardRow
        {
            Title = L("名称", "Name"),
            Trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, Children = { nameCount, nameBox } },
        });
        fold.Children.Add(new CardDivider { Inset = 0 });
        var head = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
        };
        head.Children.Add(Ui.Text(L("指令", "Instruction"), TextRole.RowTitle, Sheet.PrimaryBrush));
        Grid.SetColumn(instructionCount, 1);
        head.Children.Add(instructionCount);
        fold.Children.Add(new StackPanel
        {
            Spacing = Space.XS,
            Padding = new Thickness(0, Sheet.RowVerticalPadding, 0, Sheet.RowVerticalPadding),
            // WO-137: its edges fade where there's more text past them, as the HUD's long answer and macOS' box do.
            Children = { head, EditorFade.Around(instructionBox), problem },
        });
        fold.Children.Add(new CardDivider { Inset = 0 });
        // WO-152: what the mode takes as context, one row under the instruction.
        fold.Children.Add(new CardRow
        {
            Title = L("上下文", "Context"),
            Help = ContextHelp,
            Trailing = ContextBox(id, custom.Context),
        });
        fold.Children.Add(new CardDivider { Inset = 0 });
        // WO-161: one row, under the context: the clean-up's model, one of its provider's, or one typed for Other….
        fold.Children.Add(new CardRow
        {
            Title = L("模型", "Model"),
            Help = ModelHelp,
            Trailing = ModelBox(id, custom.Model),
        });
        fold.Children.Add(new CardDivider { Inset = 0 });
        if (action is { } key)
        {
            var end = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, VerticalAlignment = VerticalAlignment.Center };
            if (recording)
            {
                end.Children.Add(Sheet.Link(L("取消", "Cancel"), _actionRecorder.Stop));
            }
            else
            {
                end.Children.Add(Named(Sheet.Link(L("录制", "Record"), () => Record(key)), L("录制快捷键", "Record shortcut")));
                if (shortcut != null)
                {
                    end.Children.Add(Named(Sheet.Link(L("清除", "Clear"), () => _settings.SetShortcut(key, null)), L("清除快捷键", "Clear shortcut")));
                }
            }
            end.Children.Add(ActionChip(key, shortcut, recording));
            fold.Children.Add(new CardRow
            {
                Title = L("按键", "Key"),
                Subtitle = L("按住说话，松开后运行这个模式", "Hold to speak; let go to run the mode"),
                Trailing = end,
            });
            // Its refusal said here, in the row ("Already Ask's key").
            if (recording && _actionRecorder.Message is { } message) fold.Children.Add(new Banner(Glyphs.Warning, Tint.Orange, message));
            fold.Children.Add(new CardDivider { Inset = 0 });
        }
        var delete = Sheet.Link(L("删除模式", "Delete mode"), () => DeleteMode(custom));
        delete.HorizontalAlignment = HorizontalAlignment.Left;
        fold.Children.Add(new Grid { MinHeight = Sheet.RowMinHeight, Children = { delete } });
        return fold;
    }

    /// <summary>The choices of a mode's Context row (WO-152), in order.</summary>
    private static readonly ModeContext[] ContextChoices = [ModeContext.None, ModeContext.Selection, ModeContext.Clipboard];

    /// <summary>A mode's context's name in its fold's pop-up (WO-152). As macOS' <c>CustomModeText.contextName</c>.</summary>
    internal static string ContextName(ModeContext context) => context switch
    {
        ModeContext.Selection => L("选中的文字", "Selected text"),
        ModeContext.Clipboard => L("剪贴板", "Clipboard"),
        _ => L("无", "Nothing"),
    };

    /// <summary>The Context row's help (WO-152, WO-157): where the text goes, and when it's read.</summary>
    private static string ContextHelp =>
        L("选中的文字或剪贴板里的文字会和指令一起发给整理服务商（设置了备用服务商时也发给它），只作参考。它在你开始听写时读取，重新整理时不发送。",
          "The selected text or the clipboard's text goes to the clean-up provider (and its backup, when one is set) with the instruction, as reference. It's read as you start dictating; a redo sends none.");

    /// <summary>The Model row's help (WO-161).</summary>
    private static string ModelHelp =>
        L("这个模式的请求用的模型。它必须是整理服务商提供的模型。",
          "The model this mode's requests use. It must be one the clean-up provider has.");

    /// <summary>The Model pop-up's value for "Other…", which takes a model ID in a field (WO-161). No model ID has it.</summary>
    private const string OtherModel = "\u0001other";

    /// <summary>The Model pop-up's first item (WO-161): the clean-up's model, by its short name, as the Models page names it.</summary>
    internal static string SameAsCleanUp(string model, ProviderId provider)
    {
        var name = ModelsPage.ShortName(model, provider);
        return L($"与整理相同（{name}）", $"Same as clean-up ({name})");
    }

    /// <summary>
    /// The Model row's pop-up (WO-161): "Same as clean-up (…)", the clean-up provider's models as the Models page lists
    /// them (the mode's own first when it isn't among them: one the provider no longer has shows as it's stored), then
    /// Other…, which shows a field for a model ID. Saved as it's chosen or typed, without drawing the page again.
    /// </summary>
    private StackPanel ModelBox(string id, string? current)
    {
        var stored = CustomModes.KeptModel(current) ?? "";
        var otherBox = StylePage.SheetBox(new TextBox { Width = 160, PlaceholderText = L("模型 ID", "Model ID") });
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(otherBox, L("模型 ID", "Model ID"));
        otherBox.Visibility = Visibility.Collapsed;
        // As wide as its value, from the Context pop-up's 200: "Same as clean-up (gemini-3.1-flash-lite)" is drawn whole.
        var box = new ComboBox { MinWidth = 200, MaxWidth = 360, VerticalAlignment = VerticalAlignment.Center };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, L("模型", "Model"));
        // The value of each item, in order: "" for the clean-up's, a model ID, or OtherModel.
        var values = new List<string>();
        var filling = false;

        string Chosen() => box.SelectedIndex >= 0 && box.SelectedIndex < values.Count ? values[box.SelectedIndex] : "";

        void Fill(IReadOnlyList<string> listed, string keep)
        {
            filling = true;
            try
            {
                values.Clear();
                box.Items.Clear();
                values.Add("");
                box.Items.Add(SameAsCleanUp(_settings.PolishModel, _settings.PolishProvider));
                if (keep.Length > 0 && keep != OtherModel && !listed.Contains(keep))
                {
                    values.Add(keep);
                    box.Items.Add(keep);
                }
                foreach (var listedModel in listed)
                {
                    values.Add(listedModel);
                    box.Items.Add(listedModel);
                }
                values.Add(OtherModel);
                box.Items.Add(L("其他…", "Other…"));
                box.SelectedIndex = Math.Max(0, values.IndexOf(keep));
            }
            finally
            {
                filling = false;
            }
        }

        void Save()
        {
            if (_settings.CustomModeById(id) is not { } mode) return;
            var chosen = Chosen();
            var model = chosen.Length == 0 ? null : chosen == OtherModel ? CustomModes.KeptModel(otherBox.Text) : chosen;
            if (mode.Model == model) return;
            _savingMode = true;
            try
            {
                _settings.UpdateCustomMode(mode with { Model = model });
            }
            finally
            {
                _savingMode = false;
            }
        }

        async Task LoadListed()
        {
            var loaded = await ModelsPage.LoadModels(_settings, _settings.PolishProvider, false);
            if (loaded.Count > 0) Fill(loaded.Select(m => m.Id).ToList(), Chosen());
        }

        Fill([], stored);
        box.SelectionChanged += (_, _) =>
        {
            if (filling) return;
            var isOther = Chosen() == OtherModel;
            otherBox.Visibility = isOther ? Visibility.Visible : Visibility.Collapsed;
            // Other… starts from the mode's own model, when it has one.
            if (isOther && otherBox.Text.Length == 0) otherBox.Text = _settings.CustomModeById(id)?.Model ?? "";
            Save();
        };
        otherBox.TextChanged += (_, _) =>
        {
            if (!filling) Save();
        };
        _ = LoadListed();
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Sheet.ControlGap,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { otherBox, box },
        };
    }

    /// <summary>
    /// The Context row's pop-up (WO-152): Nothing, Selected text or Clipboard, saved as it's chosen ("Nothing" as none, as
    /// a mode from before it), without drawing the page again.
    /// </summary>
    private ComboBox ContextBox(string id, ModeContext? current)
    {
        var box = new ComboBox { Width = 200, VerticalAlignment = VerticalAlignment.Center };
        foreach (var choice in ContextChoices) box.Items.Add(ContextName(choice));
        box.SelectedIndex = Math.Max(0, Array.IndexOf(ContextChoices, current ?? ModeContext.None));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, L("上下文", "Context"));
        box.SelectionChanged += (_, _) =>
        {
            if (_settings.CustomModeById(id) is not { } mode) return;
            var chosen = ContextChoices[Math.Max(0, box.SelectedIndex)];
            ModeContext? context = chosen == ModeContext.None ? null : chosen;
            if (mode.Context == context) return;
            _savingMode = true;
            try
            {
                _settings.UpdateCustomMode(mode with { Context = context });
            }
            finally
            {
                _savingMode = false;
            }
        };
        return box;
    }

    /// <summary>The last row: New mode, whose fold offers the starters and a blank mode; with 6 modes, "6 of 6 modes", off.</summary>
    private StackPanel NewModeRow()
    {
        var count = _settings.CustomModes.Count;
        var full = count >= CustomModes.Limit;
        var title = full ? L($"{count} / {CustomModes.Limit} 个模式", $"{count} of {CustomModes.Limit} modes") : L("新建模式", "New mode");
        var line = full ? CustomModeProblem.Full.Message() : L("从示例开始，或从空白开始", "Start from an example, or a blank one");
        StackPanel? fold = null;
        if (!full)
        {
            fold = ModeFold();
            fold.Children.Add(new CardDivider { Inset = 0 });
            var chips = new ChipPanel { Margin = new Thickness(0, Space.S, 0, Space.S) };
            foreach (var starter in CustomModes.Starters) chips.Children.Add(StarterChip(starter.Name, Glyphs.Sparkle, () => MakeMode(starter.Name, starter.Instruction)));
            chips.Children.Add(StarterChip(L("空白", "Blank"), Glyphs.Add,
                                           () => MakeMode(L("我的模式", "My mode"), L("把我说的话整理好。", "Tidy up what I said."))));
            fold.Children.Add(chips);
        }
        const string key = "+new";
        var holder = ModeRowOf(title, Glyphs.Add, PageHue.Brush(SettingsPage.Keys), () => _openModes.Contains(key),
                               shown => { if (shown) _openModes.Add(key); else _openModes.Remove(key); }, line, fold: fold);
        if (full)
        {
            holder.Opacity = 0.55;
            holder.IsHitTestVisible = false;
        }
        return holder;
    }

    private static Button StarterChip(string title, string glyph, Action make)
    {
        var label = Ui.Text(title, TextRole.Body);
        label.VerticalAlignment = VerticalAlignment.Center;
        var icon = Ui.Icon(glyph, IconSize.Small, Ui.Secondary);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var chip = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { icon, label } },
            Height = 28,
            MinHeight = 0,
            Padding = new Thickness(Space.M, 0, Space.M, 0),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(0),
            Background = Sheet.ControlFillBrush,
        };
        Ui.Label(chip, L($"新建「{title}」", $"New “{title}”"));
        chip.Click += (_, _) => make();
        return chip;
    }

    /// <summary>Makes a mode from a starter (or a blank one), under a name no other mode has, and opens its fold.</summary>
    private void MakeMode(string name, string instruction)
    {
        var taken = _settings.CustomModes.Select(m => CustomModes.TrimmedName(m.Name).ToLowerInvariant()).ToHashSet();
        var unique = name;
        for (var number = 2; taken.Contains(unique.ToLowerInvariant()) && number < 100; number++) unique = $"{name} {number}";
        if (_settings.AddCustomMode(unique, instruction) is not { } made) return;
        _openModes.Remove("+new");
        _openModes.Add(made.Id);
        Render();
    }

    /// <summary>Deletes a mode, with Undo in the card's foot, as Words' rows are undone.</summary>
    private void DeleteMode(CustomMode custom)
    {
        _actionRecorder.Stop();
        if (_settings.DeleteCustomMode(custom.Id) is not { } removed) return;
        var settings = _settings;
        UndoFootModel.Keys.Offer(UndoNotes.Removed(custom.Name), ModesUndoList, () => settings.RestoreCustomMode(removed));
    }

    /// <summary>Translate's keys and the language they give ("Right Alt + Shift → English"), as Home's tile says it.</summary>
    private UIElement TranslateChord(Hotkey hotkey)
    {
        var arrow = Ui.Icon(Glyphs.ArrowRight, IconSize.Small, Ui.Secondary);
        arrow.VerticalAlignment = VerticalAlignment.Center;
        var target = Ui.Text(_translation.Target, TextRole.Detail, Sheet.SecondaryBrush);
        target.VerticalAlignment = VerticalAlignment.Center;
        target.MaxLines = 1;
        string[] keys = [.. hotkey.KeyCaps, _settings.TranslationChord.KeyCap()];
        var chord = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Space.XS, VerticalAlignment = VerticalAlignment.Center,
            Children = { new Chord(keys) { VerticalAlignment = VerticalAlignment.Center }, arrow, target },
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chord, string.Join(" + ", keys) + ", " + _translation.Target);
        return chord;
    }

    /// <summary>
    /// A mode's row (WO-105, as macOS' <c>ModeRow</c>): its glyph in the hue of its Home tile, its name as Home shows it
    /// with a line of what it does (its "?" with the rest), and at its end its keys, its switch and, for a mode with
    /// options, a chevron that opens them in a fold under the row, set in to the name. Turning the switch on opens the
    /// fold; so does a landing on a row in it (<see cref="RevealForLanding"/>). A landing on the mode's own row (Home's
    /// tile) lights the row.
    /// </summary>
    private StackPanel ModeRow(HomeMode mode, string line, string? help = null, UIElement? trailing = null,
                               bool? on = null, Action<bool>? setOn = null, StackPanel? fold = null, RowFamily? family = null)
    {
        var holder = ModeRowOf(mode.Title(), ModeGlyph(mode), PageHue.Brush(mode.Page()), () => _openFolds.Contains(mode),
                               shown => { if (shown) _openFolds.Add(mode); else _openFolds.Remove(mode); },
                               line, help, trailing, on, setOn, fold, family);
        if (fold != null) _foldPanels[mode] = fold;
        return holder;
    }

    /// <summary>
    /// A mode's row by its name, glyph and hue: a built-in's (<see cref="ModeRow"/>), or a custom mode's, its name and
    /// the sparkle (WO-125). <paramref name="isOpen"/> and <paramref name="setOpen"/> keep whether its fold is open across
    /// renders; <paramref name="cutsLine"/>: the line is one line, cut with "…".
    /// </summary>
    private StackPanel ModeRowOf(string title, string glyphCode, Brush hue, Func<bool> isOpen, Action<bool> setOpen, string line,
                                 string? help = null, UIElement? trailing = null, bool? on = null, Action<bool>? setOn = null,
                                 StackPanel? fold = null, RowFamily? family = null, bool cutsLine = false)
    {
        var end = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, VerticalAlignment = VerticalAlignment.Center };
        // A family row (WO-123) keeps its keys apart from the switch and chevron (ControlSpread); any other row has them
        // all in one panel, as before.
        var keys = family != null ? trailing as FrameworkElement : null;
        if (trailing != null && keys == null) end.Children.Add(trailing);
        ToggleSwitch? toggle = null;
        if (on is { } isOn && setOn != null)
        {
            toggle = GeneralPage.Toggle(isOn, value =>
            {
                if (value && fold != null) setOpen(true);
                setOn(value);
            });
            end.Children.Add(toggle);
        }
        var open = fold != null && isOpen();
        if (fold != null) end.Children.Add(FoldChevron(title, fold, open, isOpen, setOpen));
        // A switch with no fold keeps the chevron's room after it, so it ends where every other switch does (WO-123).
        else if (toggle != null) end.Children.Add(ChevronRoom());
        object content = end;
        if (keys != null)
        {
            content = new ControlSpread(keys, end);
            if (toggle != null)
            {
                // Inside the spread the row doesn't reach the switch: it's shaped, ended on its track and named here.
                Sheet.Shape(toggle);
                CardRow.AlignSwitchEdge(toggle);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle, title);
            }
        }
        // The line wraps whole (a sheet row's line has no line limit), and the keys, switch and chevron keep their own
        // size: a horizontal StackPanel in the row's Auto column, measured at its own width; where the name can't have its
        // room beside them, or the line would get less than RowFit.LineMin (WO-110), they go under the line (CardRow.
        // MeasureOverride). The chord rows decide together (WO-123, the family): if one stacks, they all do, the keys at
        // the text's leading edge and the switch and chevron at the row's trailing edge. As macOS' ModeRow.
        // WO-133: a landing's selection starts at the card's inner edge, the glyph (drawn over it) inside it.
        var row = new CardRow
        {
            Title = title, Subtitle = line, Help = help, Trailing = content, Family = family, CutsLine = cutsLine,
            HighlightLead = ModeTextInset,
        };
        var glyph = Ui.Icon(glyphCode, IconSize.Medium, hue);
        glyph.Width = IconSize.Large;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        Canvas.SetZIndex(glyph, 1);
        // The glyph centres on the name and line, also when the controls stand under the line (WO-110), not on the whole row.
        row.SizeChanged += (_, _) => CentreGlyph(glyph, row);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(glyph, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var head = new Grid
        {
            ColumnSpacing = Space.M,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
        };
        head.Children.Add(glyph);
        Grid.SetColumn(row, 1);
        head.Children.Add(row);
        var holder = new StackPanel { Children = { head } };
        if (fold != null)
        {
            fold.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            // Translate's fold is kept across renders (TranslationSection.Fold): it leaves the row it was last put in first,
            // as a XAML element has one parent and adding it to a second throws (0x800F1000, the app's crash in CI). That
            // row is remembered rather than read from FrameworkElement.Parent, which is null until the page is in a window's
            // tree (the page renders before that, and the crash outlived a Parent check); the visual parent is asked too.
            if (_foldHolders.TryGetValue(fold, out var previous)) previous.Children.Remove(fold);
            if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(fold) is Panel visual) visual.Children.Remove(fold);
            if (fold.Parent is Panel logical) logical.Children.Remove(fold);
            holder.Children.Add(fold);
            if (fold == _translation.Fold) _foldHolders[fold] = holder;
        }
        return holder;
    }

    /// <summary>
    /// Puts a mode's glyph beside the middle of its row's name and line: centred on the row while the controls are beside
    /// the text, and at the text's middle while they stand under it (WO-110).
    /// </summary>
    private static void CentreGlyph(FrameworkElement glyph, CardRow row)
    {
        if (row.StackedTextCentre() is { } centre)
        {
            var height = glyph.ActualHeight > 0 ? glyph.ActualHeight : IconSize.Medium;
            var margin = new Thickness(0, Math.Max(0, Math.Round(centre - height / 2)), 0, 0);
            if (glyph.VerticalAlignment != VerticalAlignment.Top) glyph.VerticalAlignment = VerticalAlignment.Top;
            if (glyph.Margin != margin) glyph.Margin = margin;
        }
        else
        {
            if (glyph.VerticalAlignment != VerticalAlignment.Center) glyph.VerticalAlignment = VerticalAlignment.Center;
            if (glyph.Margin != new Thickness(0)) glyph.Margin = new Thickness(0);
        }
    }

    /// <summary>The chevron that opens and closes a mode's fold, turning as a disclosure's does (as <see cref="FoldGroup"/>'s).</summary>
    private static Button FoldChevron(string title, StackPanel fold, bool open, Func<bool> isOpen, Action<bool> setOpen)
    {
        var glyph = Ui.Icon(Glyphs.ChevronRight, IconSize.Regular, Ui.Secondary);
        var turn = new RotateTransform { Angle = open ? 90 : 0 };
        glyph.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        glyph.RenderTransform = turn;
        var chevron = new Button
        {
            Content = glyph,
            // Pulled out by its padding, so the chevron ends on the column's edge with every other control (round 11a).
            Padding = new Thickness(Space.S),
            Margin = new Thickness(0, 0, -Space.S, 0),
            MinWidth = 0,
            MinHeight = 0,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chevron, L($"{title}的选项", $"{title} options"));
        void Show(bool shown)
        {
            turn.Angle = shown ? 90 : 0;
            fold.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            ToolTipService.SetToolTip(chevron, shown ? L("收起", "Collapse") : L("展开", "Expand"));
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(chevron, shown ? L("已展开", "Expanded") : L("已收起", "Collapsed"));
        }
        Show(open);
        chevron.Click += (_, _) =>
        {
            var shown = !isOpen();
            setOpen(shown);
            Show(shown);
        };
        return chevron;
    }

    /// <summary>
    /// The chevron's room after a switch with no fold (WO-123): an unseen chevron of the same size, so the switch ends in
    /// the column of the others. Never focused, clicked or read.
    /// </summary>
    private static Button ChevronRoom()
    {
        var room = new Button
        {
            Content = Ui.Icon(Glyphs.ChevronRight, IconSize.Regular, Ui.Secondary),
            Padding = new Thickness(Space.S),
            Margin = new Thickness(0, 0, -Space.S, 0),
            MinWidth = 0,
            MinHeight = 0,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0,
            IsHitTestVisible = false,
            IsTabStop = false,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(room, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return room;
    }

    /// <summary>A mode's glyph, as its Home tile draws it.</summary>
    private static string ModeGlyph(HomeMode mode) => mode.Glyph();

    /// <summary>The titles of the rows in each mode's fold, so a landing on one opens it.</summary>
    private static readonly Dictionary<HomeMode, string[]> FoldRows = new()
    {
        [HomeMode.EditSelection] = [L("切换键", "Switch key")],
        [HomeMode.Translate] = [L("翻译成", "Translate into"), L("语言", "Language"), L("切换键", "Switch key")],
    };

    /// <summary>The folds as drawn last, by mode, so a landing finds its row in one.</summary>
    private readonly Dictionary<HomeMode, StackPanel> _foldPanels = [];

    /// <summary>The row each fold was last put in, so a fold kept across renders can leave it first (see <see cref="ModeRow"/>).</summary>
    private readonly Dictionary<StackPanel, StackPanel> _foldHolders = [];

    /// <summary>
    /// A landing on a row in a fold (search, a deep link), which names the mode as the row's section (the settings index's
    /// "keys/Translate/Switch key": two folds have a Switch key): the fold opens, and the row is lit, brought to the middle
    /// and focused, as <see cref="PageBase.Land"/> does a section's row.
    /// </summary>
    protected override bool LandOnOwn(string section, string? row)
    {
        if (row == null) return false;
        // "Your modes" in settings search (WO-125): the card's own modes end with New mode, where it lands.
        if (section == HomeModes.SectionTitle && row == L("你的模式", "Your modes"))
        {
            var count = _settings.CustomModes.Count;
            Land(section, count >= CustomModes.Limit ? L($"{count} / {CustomModes.Limit} 个模式", $"{count} of {CustomModes.Limit} modes")
                                                     : L("新建模式", "New mode"), UISnapshots.Active);
            return true;
        }
        // WO-133: a mode of the speaker's own and New mode are in Your modes, though the settings index (and Home's
        // tiles) name them under Modes.
        if (section == HomeModes.SectionTitle && _yourModesRows.FirstOrDefault(r => r.Title == row) is { } own)
        {
            UpdateLayout();
            own.Land(UISnapshots.Active);
            if (!UISnapshots.Active) own.TrailingControl?.Focus(FocusState.Programmatic);
            own.StartBringIntoView(new BringIntoViewOptions
            {
                VerticalAlignmentRatio = 0.5,
                AnimationDesired = !Motion.Reduced && !UISnapshots.Active,
            });
            return true;
        }
        var mode = FoldRows.Keys.FirstOrDefault(m => m.Title() == section && FoldRows[m].Contains(row));
        if (!FoldRows.ContainsKey(mode) || mode.Title() != section) return false;
        if (!_openFolds.Contains(mode))
        {
            _openFolds.Add(mode);
            Render();
        }
        UpdateLayout();
        if (!_foldPanels.TryGetValue(mode, out var fold)) return false;
        var target = fold.Children.OfType<CardRow>().FirstOrDefault(r => r.Title == row && r.Visibility == Visibility.Visible);
        if (target == null) return false;
        target.Land(UISnapshots.Active);
        if (!UISnapshots.Active) target.TrailingControl?.Focus(FocusState.Programmatic);
        target.StartBringIntoView(new BringIntoViewOptions
        {
            VerticalAlignmentRatio = 0.5,
            AnimationDesired = !Motion.Reduced && !UISnapshots.Active,
        });
        return true;
    }

    /// <summary>
    /// Ask (WO-98: a mode beside dictation): its key as a chip, Record and Clear always in sight before it, as the
    /// dictation key's are.
    /// </summary>
    private StackPanel AskRow()
    {
        var recording = _actionRecorder.IsRecording && _recordingAction == ShortcutAction.Ask;
        var shortcut = _settings.Shortcut(ShortcutAction.Ask);
        var end = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, VerticalAlignment = VerticalAlignment.Center };
        if (recording)
        {
            end.Children.Add(Sheet.Link(L("取消", "Cancel"), _actionRecorder.Stop));
        }
        else
        {
            end.Children.Add(Named(Sheet.Link(L("录制", "Record"), () => Record(ShortcutAction.Ask)), L("录制快捷键", "Record shortcut")));
            if (shortcut != null)
            {
                end.Children.Add(Named(Sheet.Link(L("清除", "Clear"), () => _settings.SetShortcut(ShortcutAction.Ask, null)), L("清除快捷键", "Clear shortcut")));
            }
        }
        end.Children.Add(ActionChip(ShortcutAction.Ask, shortcut, recording));
        return ModeRow(HomeMode.Ask, ShortcutAction.Ask.RowLine() ?? "", ShortcutAction.Ask.Subtitle(), end, family: _modeFamily);
    }

    /// <summary>
    /// The ready-made keys for Ask (WO-105), as the dictation key's: Right Ctrl · Right Shift · Right Alt, leaving out the
    /// one the dictation key is. One click sets it; none is selected while Ask has another key, or none.
    /// </summary>
    private SegmentedChoice AskPresetPicker(Hotkey hotkey)
    {
        var presets = AskPresets.Where(key => key != hotkey).ToArray();
        var current = _settings.Shortcut(ShortcutAction.Ask);
        var picker = new SegmentedChoice(presets.Select(key => key.DisplayName).ToList(),
                                         current == null ? -1 : Array.IndexOf(presets, current), L("常用按键", "Common keys"))
        {
            VerticalAlignment = VerticalAlignment.Center,
        };
        picker.SelectionChanged = index =>
        {
            if (index < 0 || index >= presets.Length || presets[index] == _settings.Shortcut(ShortcutAction.Ask)) return;
            _actionRecorder.Stop();
            _recordingAction = ShortcutAction.Ask;
            if (_settings.RecordedShortcuts.Conflict(presets[index].Chord, ShortcutAction.Ask, _settings.Hotkey.Chord, Hotkey.VK_ESCAPE) is { } conflict)
            {
                _actionRecorder.Message = conflict.Message();
                Render();
            }
            else
            {
                _actionRecorder.Message = null;
                _settings.SetShortcut(ShortcutAction.Ask, presets[index]);
            }
        };
        return picker;
    }

    /// <summary>Ask's ready-made keys (WO-105): the dictation key's.</summary>
    private static readonly Hotkey[] AskPresets = [Hotkey.RightControl, Hotkey.RightShift, Hotkey.RightAlt];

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
            SetHotkey(presets[index]);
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
                SetHotkey(key);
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
        _recorder.OnRecorded = SetHotkey;
        _recorder.Start();
    }

    /// <summary>
    /// Makes <paramref name="hotkey"/> the dictation key, unless an action's shortcut is the same keys (Ask's may be a
    /// modifier on its own, WO-105): that action would never fire, and the reason is shown instead.
    /// </summary>
    private void SetHotkey(Hotkey hotkey)
    {
        var shortcuts = _settings.RecordedShortcuts;
        ShortcutAction? taken = hotkey.IsModifierOnly
            ? shortcuts.HeldModifierAction(hotkey.KeyCode)
            : shortcuts.ActionFor(hotkey.Chord.KeyCode, hotkey.Chord.Modifiers);
        if (taken is { } action)
        {
            _recorder.Message = new ShortcutConflict.Action(action).Message();
            Render();
        }
        else
        {
            _recorder.Message = null;
            _settings.Hotkey = hotkey;
        }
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
        foreach (var action in ShortcutActions.OneShot) actions.Body.Add(ActionRow(action));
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
        // Out of sight, the links take no room (WO-123: "Letzte Einfügung widerrufen" wrapped beside 150 px of hidden
        // Record and Clear), so the title takes all the chip leaves; they can still take the keyboard focus, which shows them.
        var linkPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, VerticalAlignment = VerticalAlignment.Center };
        foreach (var link in links) linkPanel.Children.Add(link);
        var trailing = new Grid
        {
            VerticalAlignment = VerticalAlignment.Center,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        if (links.Count > 0) trailing.Children.Add(linkPanel);
        if (chip is FrameworkElement chipElement) Grid.SetColumn(chipElement, 1);
        trailing.Children.Add(chip);
        void Show(bool shown)
        {
            linkPanel.Opacity = shown ? 1 : 0;
            linkPanel.IsHitTestVisible = shown;
            linkPanel.Width = shown ? double.NaN : 0;
            linkPanel.Margin = new Thickness(0, 0, shown && links.Count > 0 ? Sheet.ControlGap : 0, 0);
        }
        Show(revealed);
        var row = new CardRow { Title = title, Help = help, Trailing = trailing };
        if (glyph != null) row.Glyph = glyph;
        if (revealed) return row;
        var hovering = false;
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
    private static CardSection UsageSection(Hotkey hotkey, int pause)
    {
        // With the pause stop on (WO-115), Tap once says a pause ends it too, with the setting's value (WO-123).
        var tapLine = pause > 0
            ? L($"适合长段口述，说完再按一次或停顿 {SilenceStop.Title(pause)} 结束", $"For long dictation — press again, or pause {SilenceStop.Title(pause)}, when done")
            : L("适合长段口述，说完再按一次结束", "For long dictation — press again when done");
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
            Subtitle = tapLine,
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
    /// Finish and send (WO-105: the send key, then Press Enter after inserting): the four choices side by side (as Models sets its clean-up strengths and macOS its segmented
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
        // WO-105: one job, one place. Press Enter after inserting (from Recording & text), which the send key takes over
        // from when a recording ends with it, and the row says so.
        send.Body.Add(new CardRow
        {
            Glyph = Glyphs.Enter, Title = L("插入后自动回车", "Press Enter after inserting"),
            Subtitle = L("用发送键结束时，改为按发送键", "When you end with the send key, it's pressed instead"),
            Help = L("文字粘贴进去后自动按一次回车，在聊天框或给 AI 写提示词时直接发送。文字只复制到剪贴板时不会按。",
                     "Presses Enter once the text is pasted, so a chat message or AI prompt is sent right away. Not pressed when the text only goes to the clipboard."),
            Trailing = GeneralPage.Toggle(_settings.PressEnterAfterInsert, on => _settings.PressEnterAfterInsert = on),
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
        _ when action.CustomSlot() is not null => Glyphs.Sparkle,
        _ => Glyphs.Page,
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

    /// <summary>The page's pickers' width (round 9 §4.0: short choices).</summary>
    private const double ShortPickerWidth = 160;

    /// <summary>Records <paramref name="action"/>'s shortcut; one that clashes (see <see cref="ShortcutConflict"/>) is refused, with the reason shown.</summary>
    /// <summary>
    /// What a refused key says: a custom mode's, in its fold's Key row, by whose key it is ("Already Ask's key", WO-125); an
    /// action's taken by a custom mode, by the mode's name; the rest as before. As macOS' <c>message(for:recording:)</c>.
    /// </summary>
    private string MessageFor(ShortcutConflict conflict, ShortcutAction action)
    {
        string ModeName(ShortcutAction other) => other.CustomSlot() is { } slot && _settings.CustomModeIn(slot) is { } mode ? mode.Name : other.Title();
        if (action.CustomSlot() is not null)
        {
            return conflict switch
            {
                ShortcutConflict.Dictation => L("已是听写的按键", "Already the dictation key"),
                ShortcutConflict.Action { Other: ShortcutAction.Ask } => L("已是「提问」的按键", "Already Ask's key"),
                ShortcutConflict.Action taken => L($"已是「{ModeName(taken.Other)}」的按键", $"Already “{ModeName(taken.Other)}”'s key"),
                _ => conflict.Message(),
            };
        }
        if (conflict is ShortcutConflict.Action used && used.Other.CustomSlot() is not null)
        {
            return L($"已被「{ModeName(used.Other)}」使用，请换一个。", $"Already used by “{ModeName(used.Other)}” — pick another.");
        }
        return conflict.Message();
    }

    private void Record(ShortcutAction action)
    {
        _recorder.Stop();
        _recordingAction = action;
        // Ask's key may be a modifier on its own (WO-105), held like the dictation key; the others fire as they go down.
        _actionRecorder.AllowsModifierOnly = action.AllowsModifierOnly();
        _actionRecorder.OnRecorded = recorded =>
        {
            if (_settings.RecordedShortcuts.Conflict(recorded.Chord, action, _settings.Hotkey.Chord, Hotkey.VK_ESCAPE) is { } conflict)
            {
                _actionRecorder.Message = MessageFor(conflict, action);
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
