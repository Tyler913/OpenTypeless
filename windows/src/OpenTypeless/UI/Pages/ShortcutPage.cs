// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Input;
using OpenTypeless.Native;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// Keys &amp; modes (WO-100; it was Shortcut). WO-169: the left column is the keys (the dictation key with how it works as its
/// foot, Finish and send, the other shortcuts), the right one the modes, the family Home shows (one name each, Home's): one
/// card with a row per mode, Dictate first, then the speaker's own, and New mode. A row opens the mode's page in this one's
/// place (WO-194: <see cref="BuiltInPage"/>; one of the speaker's own its editor, <see cref="ModeEditor"/>, WO-170). Two columns (WO-101), one on a narrow window.
/// As macOS' <c>ShortcutPage</c>.
/// </summary>
public sealed class ShortcutPage : PageBase
{
    private readonly SettingsWindow _window;
    /// <summary>The modes with a page of their own besides the speaker's, in the Modes card's order.</summary>
    private static readonly HomeMode[] BuiltIn = [HomeMode.Dictate, HomeMode.Ask, HomeMode.EditSelection, HomeMode.Translate];
    /// <summary>The built-in mode whose page is in the page's place (WO-194); null: the rows, or <see cref="_editing"/>.</summary>
    private HomeMode? _opened;
    /// <summary>That page, kept while this one draws itself again, so what's in its fields stays under the hands.</summary>
    private BuiltInPage? _modePage;
    /// <summary>The key it shows: drawn again only when it changes.</summary>
    private (Hotkey? Shortcut, bool Recording, string? Refusal)? _modeKey;
    /// <summary>A landing is on a row of the mode's page, which takes the focus rather than the way back.</summary>
    private bool _landsInMode;
    /// <summary>How far the rows were scrolled when one of them was opened; null: it was opened from elsewhere.</summary>
    private double? _rowsOffset;
    /// <summary>The mode of the speaker's own, by ID, whose editor is in the page's place (WO-170); null: the page.</summary>
    private string? _editing;
    /// <summary>That mode was just made: its name takes the keyboard.</summary>
    private bool _editsNew;
    /// <summary>The mode edited as it was made, when it was made blank (WO-188): left without an instruction, it isn't kept.</summary>
    private CustomMode? _blank;
    /// <summary>The editor shown, kept while the page draws itself again, so what's being typed stays under the hands.</summary>
    private ModeEditor? _editor;
    /// <summary>The key the editor shows: drawn again only when it changes.</summary>
    private (Hotkey? Shortcut, bool Recording, string? Refusal)? _editorKey;
    /// <summary>The custom mode, by name, whose editor the snapshots open (<c>keys-custom-mode-edit-en.png</c>, WO-170); null: none.</summary>
    internal static string? OpenCustomInSnapshots;
    /// <summary>The picture that shows New mode's chooser (<c>keys-new-mode-en.png</c>, WO-188).</summary>
    internal static bool ChoosesInSnapshots;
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
    /// <summary>The modes' rows and New mode's as drawn last, each with the › that opens it, by the mode's ID (<see cref="RowKey"/>
    /// for a built-in one, <see cref="NewModeKey"/> for New mode's): where a landing on one looks, and where the focus goes back
    /// to.</summary>
    private readonly Dictionary<string, (CardRow Row, Control? Opens)> _ownRows = [];
    private const string NewModeKey = "+new";
    private static string RowKey(HomeMode mode) => "+" + mode;
    /// <summary>"Your modes" and How it works, as drawn last: not rows, but landed on.</summary>
    private LandingBlock? _yourModes;
    private LandingBlock? _howItWorks;
    /// <summary>The dictation key's chip, as drawn last; null while a new key is being recorded.</summary>
    private DropDownButton? _keyChip;
    private bool _held;

    public ShortcutPage(SettingsWindow window) : base(SettingsPage.Keys)
    {
        _window = window;
        // On the mode's page a landing asks for (Home's tiles, search, AI providers' and Style's strength), so the rows don't
        // show first.
        if (window.Landing is { } landing) OpenFor(landing);
        if (OpenCustomInSnapshots is { } custom) _editing = _settings.CustomModes.Find(m => m.Name == custom)?.Id;
        UndoFootModel.Keys.AttachKeys(this);
        AttachBackKeys();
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
        LeaveEditor();
        LeaveModePage();
        _recorder.Stop();
        _actionRecorder.Stop();
        _heldTimer.Stop();
        _settings.PropertyChanged -= OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Not the other language's name: a page drawn again on every letter typed would take the field's focus away.
        if (e.PropertyName is nameof(AppSettings.Hotkey) or nameof(AppSettings.Shortcuts) or nameof(AppSettings.TranslationEnabled)
            or nameof(AppSettings.TranslationLanguage) or nameof(AppSettings.TranslationChord) or nameof(AppSettings.CommandModeEnabled)
            or nameof(AppSettings.CommandChord) or nameof(AppSettings.HandsFreePause)
            // The speaker's own modes (WO-125) and the apps that run them. An open editor keeps its fields through it.
            or nameof(AppSettings.CustomModes) or nameof(AppSettings.CustomModeSlots) or nameof(AppSettings.AppProfiles) or nameof(AppSettings.ModeDigits)
            or nameof(AppSettings.PolishProvider) or nameof(AppSettings.PolishModel) or nameof(AppSettings.PolishStrength))
        {
            DispatcherQueue.TryEnqueue(Render);
        }
    }

    /// <summary>Where a mode's name starts in its row: past its glyph and the gap.</summary>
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
    /// Round 11: a quiet sheet in two columns (<see cref="SheetColumns"/>). WO-169: the left column is the keys, the right
    /// one the modes. Left, the dictation key with how it works as its foot, then Finish and send and the other shortcuts,
    /// which stay there however many modes there are. Right, one Modes card. One column on a narrow window: the dictation
    /// key, the modes, Finish and send, the other shortcuts. While a mode is open, its page in their place. As on macOS.
    /// </summary>
    private void Render()
    {
        if (_editing is { } id)
        {
            if (_settings.CustomModeById(id) is { } mode)
            {
                ShowEditor(mode);
                return;
            }
            _editing = null; // gone: undone or synced away
        }
        if (_opened is { } opened)
        {
            ShowModePage(opened);
            return;
        }
        if (_editor != null || _modePage != null) ShowBack(PageId.Title(), null);
        LeaveEditor();
        LeaveModePage();
        var hotkey = _settings.Hotkey;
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
        var actionShortcuts = ShortcutActions.All.Select(_settings.Shortcut).OfType<Hotkey>().ToList();
        if (hotkey.ShadowsCommonShortcut || actionShortcuts.Any(shortcut => shortcut.ShadowsCommonShortcut))
        {
            columns.Left.Add(new Banner(Glyphs.Warning, Tint.Orange,
                ShadowsText));
        }

        var modes = ModesSection(hotkey);
        columns.Right.Add(UISnapshots.Active && ChoosesInSnapshots ? WithSampleChooser(modes) : modes);
        // Ask's refusals under the card its row is in (WO-98), the other actions' under theirs. A custom mode's are said
        // under its row, or in its editor's Key row (WO-125).
        var askRecording = _recordingAction == ShortcutAction.Ask;
        if (askRecording && _actionRecorder.Message is { } askMessage) columns.Right.Add(new Banner(Glyphs.Warning, Tint.Orange, askMessage));

        var send = SendSection();
        columns.Last.Add(send);
        columns.StaysInLeftColumn(send);
        // The AltGr notes only where a layout has AltGr (WO-67: they showed on a US layout, where they're not true).
        UIElement actions = ActionsSection(actionShortcuts.Any(shortcut => shortcut.BlocksAltGr) && KeyboardLayouts.AnyHasAltGr());
        if (!askRecording && _recordingAction?.CustomSlot() is null && _actionRecorder.Message is { } actionMessage)
        {
            actions = new StackPanel { Spacing = Space.XL, Children = { actions, new Banner(Glyphs.Warning, Tint.Orange, actionMessage) } };
        }
        columns.Last.Add(actions);
        columns.StaysInLeftColumn(actions);
        UseColumns(columns);
    }

    private static string ShadowsText =>
        L("这个组合会在所有应用里覆盖同名的快捷键。", "This combination overrides the same shortcut in every app.");

    // MARK: - A mode's page (WO-170, WO-194)

    /// <summary>The page a mode's page goes back to, by its title: the one it was opened from, or this one's rows.</summary>
    private string BackTitle => (_window.Origin?.Page ?? PageId).Title();
    private string? _backTitle;

    private Button? ShowWayBack(string place)
    {
        _backTitle = BackTitle;
        return ShowBack(_backTitle, GoBack, place);
    }

    /// <summary>
    /// What <paramref name="anchor"/> is on: a built-in mode's page (its section is the mode's name; the mode's row is in
    /// Modes), an editor, or the rows.
    /// </summary>
    private void OpenFor(SettingsAnchor anchor)
    {
        _rowsOffset = null;
        _opened = null;
        foreach (var mode in BuiltIn)
        {
            if (mode.Title() == anchor.Section) _opened = mode;
        }
        _landsInMode = _opened != null && anchor.Row != null;
        _editsNew = false;
        _editing = anchor is { Opens: true, Row: { } name } ? _settings.CustomModes.Find(mode => mode.Name == name)?.Id : null;
    }

    /// <summary>
    /// The page of <paramref name="mode"/> in this one's place, the way back and its name where the title stands. Drawn once and
    /// kept: a change made in it, or a key recorded, only refreshes it. The way back has the focus, which Narrator reads.
    /// </summary>
    private void ShowModePage(HomeMode mode)
    {
        if (_modePage is { } shown && shown.Mode == mode)
        {
            shown.Refresh();
        }
        else
        {
            UndoFootModel.Keys.EndNote();
            LeaveEditor();
            LeaveModePage();
            Body.Children.Clear();
            _keyChip = null;
            _held = false;
            var back = ShowWayBack(mode.Title());
            _modePage = BuiltInPage.For(mode, _window);
            UseFrame(_modePage);
            (Content as ScrollViewer)?.ChangeView(null, 0, null, true);
            if (!UISnapshots.Active && !_landsInMode) UndoFoot.FocusWhenReady(back, FocusState.Programmatic);
            _landsInMode = false;
        }
        ShowModeKey(mode);
    }

    /// <summary>The built-in mode's page is gone.</summary>
    private void LeaveModePage()
    {
        _modePage?.StopTrial();
        _modePage?.Close();
        _modePage = null;
        _modeKey = null;
    }

    /// <summary>Dictate's key, the Dictation shortcut's own control, or Ask's, on the mode's page, with what's wrong with it.</summary>
    private void ShowModeKey(HomeMode mode)
    {
        if (_modePage is not { } page || mode is not (HomeMode.Dictate or HomeMode.Ask)) return;
        var dictates = mode == HomeMode.Dictate;
        var shortcut = dictates ? _settings.Hotkey : _settings.Shortcut(ShortcutAction.Ask);
        var recording = dictates ? _recorder.IsRecording : _actionRecorder.IsRecording && _recordingAction == ShortcutAction.Ask;
        var refusal = dictates ? _recorder.Message : _recordingAction == ShortcutAction.Ask ? _actionRecorder.Message : null;
        if (_modeKey == (shortcut, recording, refusal)) return;
        var first = _modeKey is null;
        _modeKey = (shortcut, recording, refusal);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, VerticalAlignment = VerticalAlignment.Center };
        if (dictates)
        {
            var (links, chip) = DictationKey(_settings.Hotkey);
            foreach (var link in links) controls.Children.Add(link);
            controls.Children.Add(chip);
            page.ShowKey(controls, AltGrCaution(_settings.Hotkey), refusal, _settings.Hotkey.ShadowsCommonShortcut ? ShadowsText : null);
        }
        else
        {
            controls.Children.Add(AskKey(_settings.Hotkey));
            page.ShowKey(controls, null, refusal);
        }
        // The button pressed is gone: the first of the controls that took its place has the focus.
        if (!first && !UISnapshots.Active) UndoFoot.FocusFirstInside(controls, FocusState.Programmatic);
    }

    private void OpenPage(HomeMode mode)
    {
        StopRecording();
        _window.ForgetOrigin();
        _rowsOffset = ScrollOffset;
        _opened = mode;
        Render();
    }

    /// <summary>
    /// The editor of <paramref name="mode"/> in the page's place, "‹ Keys &amp; modes" where the title stands. Drawn once and
    /// kept: a change made in it, or a key recorded, only refreshes it. A mode just made has its name selected to type over;
    /// one that was opened has the focus on the way back, which Narrator reads.
    /// </summary>
    private void ShowEditor(CustomMode mode)
    {
        if (_editor is { } shown && shown.Id == mode.Id)
        {
            shown.Refresh();
        }
        else
        {
            UndoFootModel.Keys.EndNote();
            Body.Children.Clear();
            _keyChip = null;
            _held = false;
            _editorKey = null;
            var id = mode.Id;
            LeaveModePage();
            var back = ShowWayBack("");
            var editor = _editor = new ModeEditor(_window, mode, () => DeleteMode(id));
            // Its name is the page's title, as it's typed (WO-187).
            NameBack(editor.Place);
            editor.NameBox.TextChanged += (_, _) => NameBack(editor.Place);
            UseFrame(editor);
            (Content as ScrollViewer)?.ChangeView(null, 0, null, true);
            if (!UISnapshots.Active)
            {
                if (_editsNew)
                {
                    void Select(object sender, RoutedEventArgs e)
                    {
                        editor.NameBox.GotFocus -= Select;
                        editor.NameBox.SelectAll();
                    }
                    editor.NameBox.GotFocus += Select;
                }
                UndoFoot.FocusWhenReady(_editsNew ? editor.NameBox : back, FocusState.Programmatic);
            }
        }
        ShowEditorKey(mode.Id);
    }

    /// <summary>
    /// The mode's key in its editor: Record while it has none, Clear while it has one, before the chip, which records a new
    /// one; "Already Ask's key" under it when what was recorded was refused.
    /// </summary>
    private void ShowEditorKey(string id)
    {
        if (_editor is not { } editor || _settings.SlotOf(id) is not { } slot || ShortcutActions.CustomMode(slot) is not { } action) return;
        var recording = _actionRecorder.IsRecording && _recordingAction == action;
        var shortcut = _settings.Shortcut(action);
        var refusal = _recordingAction == action ? _actionRecorder.Message : null;
        if (_editorKey == (shortcut, recording, refusal)) return;
        var first = _editorKey is null;
        _editorKey = (shortcut, recording, refusal);
        var end = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, VerticalAlignment = VerticalAlignment.Center };
        if (recording) end.Children.Add(Sheet.Link(L("取消", "Cancel"), _actionRecorder.Stop));
        else if (shortcut == null) end.Children.Add(Named(Sheet.Link(L("录制", "Record"), () => Record(action)), L("录制快捷键", "Record shortcut")));
        else end.Children.Add(Named(Sheet.Link(L("清除", "Clear"), () => _settings.SetShortcut(action, null)), L("清除快捷键", "Clear shortcut")));
        var chip = ActionChip(action, shortcut, recording);
        end.Children.Add(chip);
        editor.ShowKey(end, refusal);
        // The button pressed is gone: the chip that took its place has the focus.
        if (!first && !UISnapshots.Active) UndoFoot.FocusWhenReady(chip, FocusState.Programmatic);
    }

    private void OpenEditor(string id, bool isNew = false, CustomMode? blank = null)
    {
        StopRecording();
        _window.ForgetOrigin();
        _rowsOffset = ScrollOffset;
        _editing = id;
        _editsNew = isNew;
        _blank = blank;
        Render();
    }

    /// <summary>
    /// The editor is gone. One left with a field that couldn't be kept (WO-177): the page's foot says once what the mode still
    /// has. Not for a mode that's gone.
    /// </summary>
    private void LeaveEditor()
    {
        if (_editor is not { } left) return;
        _editor = null;
        SettleBlank(left.Id);
        if (_settings.CustomModeById(left.Id) is { } mode && ModeEditor.Drafts.KeptLine(mode) is { } line)
            UndoFootModel.Keys.Tell(line, ModesUndoList);
    }

    /// <summary>
    /// The editor of a mode made blank is left (WO-188): with an instruction typed the mode is kept; without one it goes. What
    /// else was set for it (its name, its key, an app) can be undone; one nothing was done with goes in silence. As macOS'.
    /// </summary>
    private void SettleBlank(string id)
    {
        if (_blank is not { } blank || blank.Id != id) return;
        _blank = null;
        if (_settings.CustomModeById(id) is not { } now) return;
        // One that isn't valid waits as it was typed.
        if (ModeList.KeepsBlank(ModeEditor.Drafts.Of(id)?.Instruction ?? now.Instruction))
        {
            _settings.FinishCustomMode(id);
            return;
        }
        var runsInApps = ModeApps.Apps(id, _settings.AppProfiles).Count > 0;
        if (_settings.DeleteCustomMode(id) is not { } removed) return;
        if (now != blank || removed.Key != null || runsInApps) OfferUndo(removed, now.Name);
    }

    /// <summary>Back from a mode's page, to the page it was opened from, or to this one's rows.</summary>
    private void GoBack()
    {
        if (_window.Origin is { } origin) _window.GoBack(origin);
        else BackToRows();
    }

    /// <summary>
    /// Back from a mode's page to its row, where it was if the row opened it, else brought into view: lit a moment, its ›
    /// focused; to New mode from a blank one that isn't kept. Nothing without one. Also a click on the page's own name in the
    /// sidebar (WO-177), wherever the mode's page was opened from.
    /// </summary>
    internal void BackToRows()
    {
        if ((_editing ?? (_opened is { } mode ? RowKey(mode) : null)) is not { } key) return;
        var own = _editing != null;
        _editing = null;
        _opened = null;
        var offset = _rowsOffset;
        _rowsOffset = null;
        _window.ForgetOrigin();
        StopRecording();
        Render();
        if (offset is { } left) ScrollTo(left);
        var kept = !own || _settings.CustomModeById(key) is not null;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => LandOnRow(kept ? key : NewModeKey, lights: kept, centres: offset is null));
    }

    /// <summary>Stops a key being recorded and forgets why the last one was refused: both stay on the page they're on.</summary>
    private void StopRecording()
    {
        _recorder.Stop();
        _recorder.Message = null;
        _actionRecorder.Stop();
        _actionRecorder.Message = null;
    }

    /// <summary>A mode's page is in this one's place.</summary>
    private bool IsInPlace => _editing != null || _opened != null;

    /// <summary>
    /// Esc, Alt+Left, the keyboard's and the mouse's Back take a mode's page back, as on History (WO-114). Esc stays
    /// with a key being recorded; an open list or menu takes its own.
    /// </summary>
    private void AttachBackKeys()
    {
        KeyDown += (_, e) =>
        {
            if (!IsInPlace || _actionRecorder.IsRecording || _recorder.IsRecording) return;
            if (e.Key is not (Windows.System.VirtualKey.Escape or Windows.System.VirtualKey.GoBack)) return;
            e.Handled = true;
            // Esc stops a trial of the mode first (WO-178).
            if (e.Key == Windows.System.VirtualKey.Escape && (_editor?.StopTrial() == true || _modePage?.StopTrial() == true)) return;
            GoBack();
        };
        var back = new KeyboardAccelerator { Key = Windows.System.VirtualKey.Left, Modifiers = Windows.System.VirtualKeyModifiers.Menu };
        back.Invoked += (_, e) =>
        {
            if (!IsInPlace) return;
            e.Handled = true;
            GoBack();
        };
        KeyboardAccelerators.Add(back);
        KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        // Handled or not: a field takes the press before the page sees it.
        AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            if (!IsInPlace || !e.GetCurrentPoint(this).Properties.IsXButton1Pressed) return;
            e.Handled = true;
            GoBack();
        }), true);
    }

    // MARK: - The modes (WO-105, WO-169)

    /// <summary>
    /// The modes as Home lists them, under Home's names (<see cref="HomeModes"/>), but Live preview (Recording &amp; text) and
    /// Learn my style (Style), which are set where they work: Dictate, Ask, Edit selection and Translate, each with a › to its
    /// page (WO-194); then the speaker's own modes under a quiet heading, New mode (with the examples under it while there are
    /// none, WO-188), and the foot that undoes a deleted one. As macOS' <c>modesSection</c>.
    /// </summary>
    private CardSection ModesSection(Hotkey hotkey)
    {
        var section = new CardSection { Title = HomeModes.SectionTitle };
        _ownRows.Clear();
        section.Body.Add(BuiltInRow(HomeMode.Dictate, StrengthLine(),
            new KeyCaps { Caps = hotkey.KeyCaps, VerticalAlignment = VerticalAlignment.Center }));
        // Ask (WO-98) has no switch: it's on while it has a key, whose chip opens the ready-made ones (WO-169).
        section.Body.Add(BuiltInRow(HomeMode.Ask, null, AskKey(hotkey)));
        section.Body.Add(BuiltInRow(HomeMode.EditSelection, null,
            new Chord([.. hotkey.KeyCaps, _settings.CommandChord.KeyCap()]) { VerticalAlignment = VerticalAlignment.Center },
            _settings.CommandModeEnabled, on => _settings.CommandModeEnabled = on));
        section.Body.Add(BuiltInRow(HomeMode.Translate, "→ " + TranslationSection.Target,
            new Chord([.. hotkey.KeyCaps, _settings.TranslationChord.KeyCap()]) { VerticalAlignment = VerticalAlignment.Center },
            _settings.TranslationEnabled, on => _settings.TranslationEnabled = on));

        var modes = _settings.CustomModes;
        _yourModes = YourModesHeading(modes.Count);
        // The heading and the first row under it are one item, so no hairline parts them.
        var first = true;
        void Add(UIElement row)
        {
            section.Body.Add(first ? new StackPanel { Children = { _yourModes, row } } : row);
            first = false;
        }
        foreach (var custom in modes) Add(CustomModeRow(custom, modes));
        Add(NewModeRow(modes.Count));
        if (modes.Count == 0)
        {
            foreach (var starter in CustomModes.Starters) section.Body.Add(StarterRow(starter));
        }
        section.Body.Add(new UndoFoot(UndoFootModel.Keys, ModesUndoList));
        return section;
    }

    /// <summary>Dictate's line: "Standard clean-up".</summary>
    private string StrengthLine()
    {
        if (_settings.PolishStrength == PolishStrength.Off) return L("不整理", "No clean-up");
        var strength = _settings.PolishStrength.DisplayName();
        return L($"整理：{strength}", $"{strength} clean-up");
    }

    /// <summary>
    /// "Your modes · 3 of 6" over the speaker's modes, a quiet heading inside the card (WO-169: they were a section of their
    /// own), with the help WO-125 wrote. With no modes, one line of what a mode is under it. "Your modes" in search and the
    /// panel lands here. As macOS' <c>yourModesHeading</c>.
    /// </summary>
    private static LandingBlock YourModesHeading(int count)
    {
        var name = L("你的模式", "Your modes");
        var title = Ui.Text(count == 0 ? name : L($"你的模式 · {count} / {CustomModes.Limit}", $"Your modes · {count} of {CustomModes.Limit}"),
                            TextRole.SectionLabel, Sheet.SecondaryBrush);
        title.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3);
        var help = new HelpTip(L("你自己的模式按你写的指令改写你说的话：按住它的按键说话，松开后结果插入到光标处。指令会和你说的话一起发给整理模型。",
                                 "A mode of your own rewrites what you say as your instruction asks: hold its key and speak, and the result goes in at the cursor. The instruction is sent with what you say to the clean-up model."),
                               name);
        var content = new StackPanel
        {
            Spacing = Space.XS,
            Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { title, help } } },
        };
        if (count == 0)
        {
            content.Children.Add(Ui.Text(L("你自己的模式会按你的要求改写你说的话，有自己的按键。",
                                           "A mode of your own rewrites what you say the way you ask, with a key of its own."),
                                         TextRole.Detail, Sheet.SecondaryBrush, wrap: true));
        }
        return new LandingBlock(content, name) { Padding = new Thickness(0, Space.M, 0, Space.XS) };
    }

    // MARK: - The speaker's own modes (WO-125)

    /// <summary>The name of the modes' list for its Undo foot.</summary>
    private const string ModesUndoList = "modes";

    /// <summary>"20 / 24": shown once <paramref name="count"/> reaches <paramref name="from"/>, so a short text has no number beside it.</summary>
    internal static string? Counter(int count, int limit, int from) =>
        count < from ? null : $"{LocalNumbers.Current.Count(count)} / {LocalNumbers.Current.Count(limit)}";

    /// <summary>
    /// A custom mode's row (WO-169): the sparkle in the page's hue, the name, the apps it runs in under it when there are any,
    /// its key's chip, its switch and a ›. A click anywhere else on it, or on the ›, opens its editor (WO-170). Its context
    /// menu (the menu key's too) moves it up and down among <paramref name="modes"/> (WO-188) and duplicates it (WO-202).
    /// </summary>
    private StackPanel CustomModeRow(CustomMode custom, IReadOnlyList<CustomMode> modes)
    {
        var action = _settings.SlotOf(custom.Id) is { } slot ? ShortcutActions.CustomMode(slot) : null;
        var recording = action is { } recorded && _actionRecorder.IsRecording && _recordingAction == recorded;
        var shortcut = action is { } bound ? _settings.Shortcut(bound) : null;
        FrameworkElement chip = action is { } chipAction ? ActionChip(chipAction, shortcut, recording) : new StackPanel();
        var id = custom.Id;
        var opens = OpensChevron(custom.Name, () => OpenEditor(id));
        var (head, row) = ModeLine(custom.Name, Glyphs.Sparkle, PageHue.Brush(SettingsPage.Keys), AppsLine(custom), chip,
                                   custom.IsOn, on => _settings.SetCustomModeOn(id, on), [opens], _customFamily, cutsLine: true);
        OpensOnClick(head, () => OpenEditor(id));
        var menu = new MenuFlyout();
        void Offer(string title, int steps)
        {
            if (!ModeList.CanMove(id, steps, modes)) return;
            var item = new MenuFlyoutItem { Text = title };
            item.Click += (_, _) => MoveMode(id, steps);
            menu.Items.Add(item);
        }
        Offer(L("上移", "Move up"), -1);
        Offer(L("下移", "Move down"), 1);
        var duplicate = new MenuFlyoutItem { Text = L("创建副本", "Duplicate"), IsEnabled = modes.Count < CustomModes.Limit };
        duplicate.Click += (_, _) => DuplicateMode(id);
        menu.Items.Add(duplicate);
        if (!duplicate.IsEnabled)
        {
            // Why it's off, under it: a menu's item that's off has no tooltip.
            var why = CustomModeProblem.Full.Message();
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(duplicate, why);
            menu.Items.Add(new MenuFlyoutItem { Text = why, IsEnabled = false });
        }
        head.ContextFlyout = menu;
        _ownRows[id] = (row, opens);
        var holder = new StackPanel { Children = { head } };
        if (action is { } refused && _recordingAction == refused && _actionRecorder.Message is { } message)
        {
            var refusal = Ui.Text(message, TextRole.Detail, Brand.WarningBrush, wrap: true);
            refusal.Margin = new Thickness(ModeTextInset, 0, 0, Space.S);
            holder.Children.Add(refusal);
        }
        return holder;
    }

    /// <summary>
    /// Moves a mode in the list (WO-188), which the panel, Apps and History's menu follow; its row keeps the focus, and Narrator
    /// says where it is now.
    /// </summary>
    private void MoveMode(string id, int steps)
    {
        if (!_settings.MoveCustomMode(id, steps)) return;
        var modes = _settings.CustomModes;
        var place = modes.FindIndex(mode => mode.Id == id);
        if (place < 0) return;
        var said = L($"“{modes[place].Name}”现在是第 {place + 1} 个，共 {modes.Count} 个", $"“{modes[place].Name}” is now {place + 1} of {modes.Count}");
        // After the page has drawn itself again.
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_ownRows.TryGetValue(id, out var own)) own.Opens?.Focus(FocusState.Programmatic);
            Announce(this, said, important: false);
        });
    }

    /// <summary>
    /// A copy right after the mode, everything it has but its key (WO-202); the copy's row has the focus, and Narrator says its
    /// name.
    /// </summary>
    private void DuplicateMode(string id)
    {
        if (_settings.DuplicateCustomMode(id) is not { } made) return;
        // After the page has drawn itself again.
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_ownRows.TryGetValue(made.Id, out var own)) own.Opens?.Focus(FocusState.Programmatic);
            Announce(this, L($"已添加副本“{made.Name}”", $"“{made.Name}” added as a copy"), important: false);
        });
    }

    /// <summary>"In Mail, Outlook": where a mode runs by itself, on its row (WO-169); null while no app has it, or while it's off.</summary>
    private string? AppsLine(CustomMode custom)
    {
        var (apps, more) = ModeApps.Shown(ModeApps.Apps(custom.Id, _settings.AppProfiles), ModeApps.NamedLimit);
        if (!custom.IsOn || apps.Count == 0) return null;
        var names = string.Join(L("、", ", "), apps.Select(app => app.Name));
        return more == 0 ? L($"在 {names} 中", $"In {names}") : L($"在 {names} 和另外 {more} 个应用中", $"In {names} and {more} more");
    }

    /// <summary>
    /// New mode (WO-188): beside modes of the speaker's own it opens a small chooser, a blank one or an example, and nothing is
    /// made until one is picked; with none, the examples are rows under it and it opens a blank one. With 6 modes, "6 of 6
    /// modes", off. As macOS' <c>newModeRow</c>.
    /// </summary>
    private Grid NewModeRow(int count)
    {
        var full = count >= CustomModes.Limit;
        var title = full ? L($"{count} / {CustomModes.Limit} 个模式", $"{count} of {CustomModes.Limit} modes") : L("新建模式", "New mode");
        var line = full ? CustomModeProblem.Full.Message() : L("从示例开始，或从空白开始", "Start from an example, or a blank one");
        Button? opens = null;
        void Choose()
        {
            if (opens is { } from) ShowChooser(from);
        }
        Action open = count == 0 ? MakeBlankMode : Choose;
        if (!full)
        {
            opens = OpensChevron(title, open);
            if (count > 0)
            {
                // A chooser on the row, not a page: the chevron points down.
                ((RotateTransform)((UIElement)opens.Content).RenderTransform).Angle = 90;
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(opens, line);
            }
        }
        var (head, row) = ModeLine(title, Glyphs.Add, PageHue.Brush(SettingsPage.Keys), line, null, null, null,
                                   opens is null ? [] : [opens], null);
        _ownRows[NewModeKey] = (row, opens);
        if (full) head.Opacity = 0.55;
        else OpensOnClick(head, open);
        return head;
    }

    /// <summary>New mode's chooser under its chevron; picking closes it and opens the new mode's editor.</summary>
    private void ShowChooser(FrameworkElement from)
    {
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        flyout.FlyoutPresenterStyle = new Style(typeof(FlyoutPresenter)) { Setters = { new Setter(PaddingProperty, new Thickness(Space.S)) } };
        flyout.Content = ModeChooser(example =>
        {
            flyout.Hide();
            if (example is null) MakeBlankMode();
            else MakeMode(example.Name, example.Instruction);
        });
        flyout.ShowAt(from);
    }

    /// <summary>
    /// What New mode offers beside modes of the speaker's own (WO-188; the examples were tiles on the page for good before): a
    /// blank mode, then the examples, a line of what each makes under its name (WO-202). One that's a mode already says "Added" and
    /// can't be picked. Nothing is made until <paramref name="pick"/> has one (null: a blank mode). The arrow keys go
    /// through it. As macOS' <c>ModeChooser</c>.
    /// </summary>
    private StackPanel ModeChooser(Action<ModeList.Example?> pick)
    {
        var rows = new StackPanel { Width = ChooserWidth, XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(rows, L("新建模式", "New mode"));
        rows.Children.Add(ChooserRow(Glyphs.Add, L("空白模式", "Blank mode"), L("自己写指令", "Write the instruction yourself"), false, () => pick(null)));
        rows.Children.Add(new Border { Height = 1, Background = Sheet.HairlineBrush, Margin = new Thickness(Space.XS) });
        foreach (var example in ModeList.Examples(CustomModes.Starters, _settings.CustomModes))
        {
            rows.Children.Add(ChooserRow(Glyphs.Sparkle, example.Name, example.Line, example.IsAdded, () => pick(example), example.Instruction));
        }
        return rows;
    }

    private const double ChooserWidth = 340;

    /// <summary>A row of the chooser: its glyph, its name and one line; the whole row is the button. An example's tooltip is its whole instruction.</summary>
    private static Button ChooserRow(string glyph, string title, string text, bool isAdded, Action pick, string? tip = null)
    {
        var icon = Ui.Icon(glyph, IconSize.Medium, isAdded ? Sheet.SecondaryBrush : PageHue.Brush(SettingsPage.Keys));
        icon.Width = IconSize.Large;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var line = Ui.Text(text, TextRole.Detail, Sheet.SecondaryBrush);
        line.MaxLines = 1;
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        var texts = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { Ui.Text(title, TextRole.RowTitle, isAdded ? Sheet.SecondaryBrush : Sheet.PrimaryBrush), line },
        };
        var content = new Grid
        {
            ColumnSpacing = Space.S,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { icon, texts },
        };
        Grid.SetColumn(texts, 1);
        if (isAdded)
        {
            var added = Ui.Text(L("已添加", "Added"), TextRole.Detail, Sheet.SecondaryBrush);
            added.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(added, 2);
            content.Children.Add(added);
        }
        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var button = new Button
        {
            Content = content,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
            Background = transparent,
            BorderThickness = new Thickness(0),
            IsEnabled = !isAdded,
        };
        button.Resources["ButtonBackgroundDisabled"] = transparent;
        ToolTipService.SetToolTip(button, tip ?? text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, title);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(button, isAdded ? L("已添加", "Added") : text);
        button.Click += (_, _) => pick();
        return button;
    }

    /// <summary>
    /// The Modes card with New mode's chooser drawn in the page beside its row, over the left column, as its picture shows it
    /// (<c>keys-new-mode-en.png</c>): a flyout is a window of its own that no picture holds.
    /// </summary>
    private Grid WithSampleChooser(CardSection modes)
    {
        var panel = new Border
        {
            Background = Sheet.PanelBrush,
            BorderBrush = Sheet.PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Sheet.PanelRadius),
            Padding = new Thickness(Space.S),
            Child = ModeChooser(_ => { }),
        };
        Canvas.SetLeft(panel, -(ChooserWidth + 2 * Space.S + Space.M));
        var holder = new Grid { Children = { modes, new Canvas { Children = { panel } } } };
        Canvas.SetZIndex(holder, 1);
        var row = _ownRows[NewModeKey].Row;
        void Place()
        {
            if (row.ActualHeight <= 0 || panel.ActualHeight <= 0) return;
            var foot = row.TransformToVisual(holder).TransformPoint(new Windows.Foundation.Point(0, row.ActualHeight)).Y;
            Canvas.SetTop(panel, Math.Round(foot - panel.ActualHeight));
        }
        holder.SizeChanged += (_, _) => Place();
        panel.SizeChanged += (_, _) => Place();
        return holder;
    }

    /// <summary>
    /// A starter as a row (WO-169), while the speaker has no mode yet: its name, what it makes in a line (WO-202), and a
    /// plus. The whole row is the button, and makes a mode from it.
    /// </summary>
    private Button StarterRow(CustomModes.Starter starter)
    {
        var icon = Ui.Icon(Glyphs.Sparkle, IconSize.Medium, Sheet.SecondaryBrush);
        icon.Width = IconSize.Large;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var line = Ui.Text(starter.Line, TextRole.Detail, Sheet.SecondaryBrush);
        line.MaxLines = 1;
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        var texts = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { Ui.Text(starter.Name, TextRole.RowTitle, Sheet.PrimaryBrush), line },
        };
        var plus = Ui.Icon(Glyphs.Add, IconSize.Regular, Sheet.SecondaryBrush);
        plus.VerticalAlignment = VerticalAlignment.Center;
        var content = new Grid
        {
            ColumnSpacing = Space.M,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { icon, texts, plus },
        };
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(plus, 2);
        var row = StarterButton(starter, content);
        row.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        // Its fill under the pointer reaches past the row's ends, as a landing's does.
        row.Margin = new Thickness(-Space.S, 0, -Space.S, 0);
        row.Padding = new Thickness(Space.S, Sheet.RowVerticalPadding, Space.S, Sheet.RowVerticalPadding);
        row.MinHeight = Sheet.RowMinHeight;
        return row;
    }

    /// <summary>A button as wide as it's given that makes a mode from <paramref name="starter"/> and opens its editor.</summary>
    private Button StarterButton(CustomModes.Starter starter, UIElement content)
    {
        var button = new Button
        {
            Content = content,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            BorderThickness = new Thickness(0),
        };
        ToolTipService.SetToolTip(button, starter.Instruction);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(button, starter.Line);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, L($"新建「{starter.Name}」", $"New “{starter.Name}”"));
        button.Click += (_, _) => MakeMode(starter.Name, starter.Instruction);
        return button;
    }

    /// <summary>
    /// Makes a blank mode and opens its editor on an empty instruction. It isn't one of the speaker's until it has one
    /// (<see cref="SettleBlank"/>); until then it's kept nowhere but here, on an instruction of ours. As macOS'.
    /// </summary>
    private void MakeBlankMode()
    {
        if (_settings.AddCustomMode(ModeList.FreeName(L("我的模式", "My mode"), _settings.CustomModes),
                                    L("把我说的话整理好。", "Tidy up what I said."), unfinished: true) is not { } made) return;
        // The editor shows what waits: an instruction not written yet.
        ModeEditor.Drafts.Note(CustomModes.Edited(made, made.Name, "", _settings.CustomModes), made.Name, "");
        OpenEditor(made.Id, isNew: true, blank: made);
    }

    /// <summary>Makes a mode from an example, under a name no other mode has, and opens its editor.</summary>
    private void MakeMode(string name, string instruction)
    {
        if (_settings.AddCustomMode(ModeList.FreeName(name, _settings.CustomModes), instruction) is { } made) OpenEditor(made.Id, isNew: true);
    }

    /// <summary>Deletes a mode, with Undo in the card's foot, as Words' rows are undone; back to the page, New mode focused.</summary>
    private void DeleteMode(string id)
    {
        if (_settings.CustomModeById(id) is not { } mode) return;
        StopRecording();
        _editing = null;
        // The page is on its rows from here, wherever the editor was opened from.
        _rowsOffset = null;
        _window.ForgetOrigin();
        if (_settings.DeleteCustomMode(id) is not { } removed) return;
        Render();
        OfferUndo(removed, mode.Name);
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => LandOnRow(NewModeKey, lights: false));
    }

    /// <summary>"Removed “Email reply” · Undo" in the card's foot.</summary>
    private void OfferUndo(AppSettings.CustomModeRemoval removed, string name)
    {
        var settings = _settings;
        UndoFootModel.Keys.Offer(UndoNotes.Removed(name), ModesUndoList, () => settings.RestoreCustomMode(removed));
    }

    /// <summary>
    /// A built-in mode's row (WO-105): its glyph in the hue of its Home tile, its name as Home shows it with at most one line of
    /// what it's set to, and at its end its keys, its switch and a › to its page (WO-194), which a click anywhere else on the
    /// row opens too. As macOS' <c>builtInRow</c>.
    /// </summary>
    private Grid BuiltInRow(HomeMode mode, string? line, FrameworkElement keys, bool? on = null, Action<bool>? setOn = null)
    {
        void Open() => OpenPage(mode);
        var opens = OpensChevron(mode.Title(), Open);
        var (head, row) = ModeLine(mode.Title(), mode.Glyph(), PageHue.Brush(mode.Page()), line, keys, on, setOn, [opens], _modeFamily);
        OpensOnClick(head, Open);
        _ownRows[RowKey(mode)] = (row, opens);
        return head;
    }

    /// <summary>
    /// A mode's row in the card (WO-105, WO-169): its glyph, its name with one quiet line under it only when there's something
    /// to say, and at its end its keys, its switch and what opens it (<paramref name="after"/>).
    /// <paramref name="cutsLine"/>: the line is one line, cut with "…".
    /// </summary>
    private static (Grid Head, CardRow Row) ModeLine(string title, string glyphCode, Brush hue, string? line,
                                                     FrameworkElement? keys, bool? on, Action<bool>? setOn, IReadOnlyList<UIElement> after,
                                                     RowFamily? family, bool cutsLine = false)
    {
        // The switch and the chevron, apart from the keys (ControlSpread, WO-123).
        var end = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, VerticalAlignment = VerticalAlignment.Center };
        if (on is { } isOn && setOn != null)
        {
            var toggle = GeneralPage.Toggle(isOn, setOn);
            // Inside the spread the row doesn't reach the switch: it's shaped, ended on its track and named here.
            Sheet.Shape(toggle);
            CardRow.AlignSwitchEdge(toggle);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle, title);
            end.Children.Add(toggle);
        }
        foreach (var element in after) end.Children.Add(element);
        // The line wraps whole (a sheet row's line has no line limit), and the keys, switch and chevron keep their own
        // size: a horizontal StackPanel in the row's Auto column, measured at its own width; where the name can't have its
        // room beside them, or the line would get less than RowFit.LineMin (WO-110), they go under the line (CardRow.
        // MeasureOverride). The chord rows decide together (WO-123, the family): if one stacks, they all do, the keys at
        // the text's leading edge and the switch and chevron at the row's trailing edge. As macOS' ModeLine.
        // WO-133: a landing's selection starts at the card's inner edge, the glyph (drawn over it) inside it.
        var row = new CardRow
        {
            Title = title, Subtitle = line, Trailing = keys != null ? new ControlSpread(keys, end) : end, Family = family,
            CutsLine = cutsLine, HighlightLead = ModeTextInset,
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
        return (head, row);
    }

    /// <summary>
    /// A click anywhere on <paramref name="head"/> but its controls opens its page, and the row lights under the pointer, as
    /// macOS' does. The keyboard has the ›.
    /// </summary>
    private static void OpensOnClick(Grid head, Action open)
    {
        var fill = new Border
        {
            Background = Sheet.ControlFillBrush,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Margin = new Thickness(-Space.S, 0, -Space.S, 0),
            Opacity = 0,
            IsHitTestVisible = false,
        };
        Grid.SetColumnSpan(fill, 2);
        head.Children.Insert(0, fill);
        head.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        head.PointerEntered += (_, _) => fill.Opacity = 0.6;
        head.PointerExited += (_, _) => fill.Opacity = 0;
        head.PointerCanceled += (_, _) => fill.Opacity = 0;
        head.Tapped += (_, e) =>
        {
            for (var node = e.OriginalSource as DependencyObject; node != null && !ReferenceEquals(node, head); node = VisualTreeHelper.GetParent(node))
            {
                if (node is ButtonBase or ToggleSwitch) return;
            }
            e.Handled = true;
            open();
        };
    }

    /// <summary>
    /// Puts a mode's glyph beside the middle of its row's name and line: centred on the row while the controls are beside
    /// the text, and at the text's middle while they stand under it (WO-110).
    /// </summary>
    internal static void CentreGlyph(FrameworkElement glyph, CardRow row)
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

    /// <summary>The › that opens a mode's page, as a click on its row does.</summary>
    private static Button OpensChevron(string title, Action open)
    {
        var chevron = Chevron(new RotateTransform());
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chevron, title);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(chevron, L("打开它的页面", "Opens its page"));
        chevron.Click += (_, _) => open();
        return chevron;
    }

    private static Button Chevron(RotateTransform turn)
    {
        var glyph = Ui.Icon(Glyphs.ChevronRight, IconSize.Regular, Ui.Secondary);
        glyph.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        glyph.RenderTransform = turn;
        return new Button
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
    }

    /// <summary>
    /// A landing is on a mode's page (<see cref="OpenFor"/>) or a row of it, lit, brought to the middle and focused as
    /// <see cref="PageBase.Land"/> does a section's row; or on this page's rows, which closes the mode's page that's open.
    /// </summary>
    protected override bool LandOnOwn(SettingsAnchor anchor, double? offset)
    {
        var (_, section, row, _) = anchor;
        var before = (_editing, _opened);
        OpenFor(anchor);
        if (before != (_editing, _opened))
        {
            StopRecording();
            Render();
        }
        else if (IsInPlace && _backTitle != BackTitle)
        {
            // Landed on again from elsewhere: Back goes there now.
            ShowWayBack(_opened?.Title() ?? _editor?.Place ?? "");
        }
        _landsInMode = false;
        if (_editing != null) return true;
        if (_opened != null)
        {
            if (row != null) LandInMode(row);
            return true;
        }
        // How it works is the dictation key's foot (WO-169: it was a section, with three rows).
        if (section == L("用法", "How it works") && _howItWorks is { } foot)
        {
            LandOn(foot);
            return true;
        }
        if (row == null || section != HomeModes.SectionTitle) return false;
        // The speaker's modes are under a heading in the Modes card (WO-169), New mode after them.
        if (row == L("你的模式", "Your modes") && _yourModes is { } yours)
        {
            LandOn(yours);
            return true;
        }
        var own = row == L("新建模式", "New mode") ? NewModeKey : _ownRows.FirstOrDefault(entry => entry.Value.Row.Title == row).Key;
        if (own == null) return false;
        LandOnRow(own);
        return true;
    }

    /// <summary>Lands on a row of the mode's page shown; one it doesn't show now (a language typed in) leaves the page at its top.</summary>
    private void LandInMode(string row)
    {
        UpdateLayout();
        switch (_modePage?.Find(row))
        {
            case LandingBlock block:
                LandOn(block);
                break;
            case CardRow card:
                card.Land(UISnapshots.Active);
                if (!UISnapshots.Active) card.TrailingControl?.Focus(FocusState.Programmatic);
                Centre(card);
                break;
        }
    }

    /// <summary>
    /// Brings the row of the mode <paramref name="key"/> (or New mode's) to the middle and gives its › the focus, lit a moment
    /// unless <paramref name="lights"/> is false; without <paramref name="centres"/> the page stays where it is.
    /// </summary>
    private void LandOnRow(string key, bool lights = true, bool centres = true)
    {
        if (!_ownRows.TryGetValue(key, out var own)) return;
        UpdateLayout();
        if (lights) own.Row.Land(UISnapshots.Active);
        if (!UISnapshots.Active) (own.Opens ?? own.Row.TrailingControl)?.Focus(FocusState.Programmatic);
        if (centres) Centre(own.Row);
    }

    /// <summary>Lights a block that isn't a row, brings it to the middle, and gives its "?" the focus; Narrator says its name.</summary>
    private void LandOn(LandingBlock block)
    {
        UpdateLayout();
        block.Highlight.Light(UISnapshots.Active);
        Centre(block);
        if (UISnapshots.Active) return;
        Descendants<Button>(block).FirstOrDefault(button => button.IsTabStop)?.Focus(FocusState.Programmatic);
        Announce(this, block.Spoken);
    }

    /// <summary>Ask's key as a chip that opens the ready-made keys, Record shortcut and Clear, on its row and on its page.</summary>
    private FrameworkElement AskKey(Hotkey hotkey)
    {
        var shortcut = _settings.Shortcut(ShortcutAction.Ask);
        if (!_actionRecorder.IsRecording || _recordingAction != ShortcutAction.Ask) return AskKeyMenu(hotkey, shortcut);
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap,
            Children = { Sheet.Link(L("取消", "Cancel"), _actionRecorder.Stop), ActionChip(ShortcutAction.Ask, shortcut, true) },
        };
    }

    /// <summary>
    /// Ask's key: its keys (or "Not set") as a pop-up. The ready-made keys (WO-105) are the dictation key's, Right Ctrl · Right
    /// Shift · Right Alt, leaving out the one the dictation key is; none is ticked while Ask has another key, or none.
    /// </summary>
    private DropDownButton AskKeyMenu(Hotkey hotkey, Hotkey? shortcut)
    {
        var flyout = new MenuFlyout();
        foreach (var preset in AskPresets.Where(key => key != hotkey))
        {
            var key = preset;
            var item = new RadioMenuFlyoutItem { Text = key.DisplayName, GroupName = "AskKey", IsChecked = key == shortcut };
            item.Click += (_, _) => SetAskKey(key);
            flyout.Items.Add(item);
        }
        flyout.Items.Add(new MenuFlyoutSeparator());
        var record = new MenuFlyoutItem { Text = L("录制快捷键", "Record shortcut") };
        record.Click += (_, _) => Record(ShortcutAction.Ask);
        flyout.Items.Add(record);
        if (shortcut != null)
        {
            var clear = new MenuFlyoutItem { Text = L("清除快捷键", "Clear shortcut") };
            clear.Click += (_, _) => _settings.SetShortcut(ShortcutAction.Ask, null);
            flyout.Items.Add(clear);
        }
        var value = shortcut?.DisplayName ?? L("未设置", "Not set");
        var chip = new DropDownButton
        {
            Content = shortcut != null ? new KeyCaps { Caps = shortcut.KeyCaps, VerticalAlignment = VerticalAlignment.Center }
                                       : Ui.Text(value, TextRole.RowTitle, Sheet.SecondaryBrush),
            Flyout = flyout,
            BorderThickness = new Thickness(0),
        };
        ToolTipService.SetToolTip(chip, value);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, L("「提问」的按键", "Ask's key"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(chip, value);
        return chip;
    }

    /// <summary>Makes a ready-made key Ask's, unless another action or the dictation key has it: the reason is shown instead.</summary>
    private void SetAskKey(Hotkey key)
    {
        if (key == _settings.Shortcut(ShortcutAction.Ask)) return;
        _actionRecorder.Stop();
        _recordingAction = ShortcutAction.Ask;
        if (_settings.RecordedShortcuts.Conflict(key.Chord, ShortcutAction.Ask, _settings.Hotkey.Chord, Hotkey.VK_ESCAPE) is { } conflict)
        {
            _actionRecorder.Message = conflict.Message();
            Render();
        }
        else
        {
            _actionRecorder.Message = null;
            _settings.SetShortcut(ShortcutAction.Ask, key);
        }
    }

    /// <summary>Ask's ready-made keys (WO-105): the dictation key's.</summary>
    private static readonly Hotkey[] AskPresets = [Hotkey.RightControl, Hotkey.RightShift, Hotkey.RightAlt];

    /// <summary>
    /// The dictation key as the section's first row (round 11: the round 9 hero flattened): its keys as a chip that opens
    /// the ready-made keys, Record and (once changed) Reset before it, always in sight (round 11a: they showed only under
    /// the pointer), what the key can be behind the row's "?" (WO-169). Under it the ready-made keys side by side, one click
    /// each, and how the key works as the card's foot. With Right Alt, the AltGr caution in the section's footer (round 13a).
    /// </summary>
    private CardSection DictationSection(Hotkey hotkey)
    {
        var section = new CardSection { Title = L("听写快捷键", "Dictation shortcut"), Footer = AltGrCaution(hotkey) };
        var (links, chip) = DictationKey(hotkey);
        section.Body.Add(ShortcutRow(L("开始听写", "Start dictating"), null, DictationKeyHelp, links, true, chip));
        section.Body.Add(new CardRow { Title = L("常用按键", "Common keys"), Trailing = PresetPicker(hotkey) });
        _howItWorks = HowItWorks(hotkey, _settings.HandsFreePause);
        section.Body.Add(_howItWorks);
        return section;
    }

    /// <summary>What the dictation key can be.</summary>
    internal static string DictationKeyHelp =>
        L("可以是单个修饰键（如 右 Ctrl、右 Alt），也可以是组合键（如 Alt + Space、F5）", "A single modifier (Right Ctrl, Right Alt…) or a combination (Alt + Space, F5…)");

    /// <summary>With Right Alt, the AltGr caution (round 13a: a full row read as primary text on any layout).</summary>
    private static string? AltGrCaution(Hotkey hotkey) =>
        hotkey.IsModifierOnly && hotkey.KeyCode == Hotkey.VK_RMENU && KeyboardLayouts.AnyHasAltGr()
            ? L("在德语、法语等键盘布局里，右 Alt 是 AltGr，用来输入 @、€ 等字符。如果你要用它打字，请换一个快捷键。",
                "On keyboard layouts such as German or French, Right Alt is AltGr and types characters like @ and €. If you use it for typing, pick another shortcut.")
            : null;

    /// <summary>
    /// The dictation key's control, here and on Dictate's page (WO-194): Record and (once changed) Reset, or Cancel, and its keys
    /// as a chip that opens the ready-made ones.
    /// </summary>
    private (List<Button> Links, FrameworkElement Chip) DictationKey(Hotkey hotkey)
    {
        if (_recorder.IsRecording) return ([Sheet.Link(L("取消", "Cancel"), _recorder.Stop)], RecordingChip());
        var links = new List<Button> { Named(Sheet.Link(L("录制", "Record"), RecordHotkey), L("录制快捷键", "Record shortcut")) };
        if (hotkey != Hotkey.Default)
        {
            links.Add(Sheet.Link(L("恢复默认", "Reset"), () =>
            {
                _recorder.Stop();
                _settings.Hotkey = Hotkey.Default;
            }));
        }
        return (links, KeyMenu(hotkey));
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
        return ShortcutRow(action.Title(), ActionGlyph(action), action.Subtitle(), links, recording, ActionChip(action, shortcut, recording));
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
    /// How the dictation key works, in a line at the card's foot (WO-169: it was a section of three rows): hold, tap and Esc,
    /// with their key caps, and each said in full behind the "?". Home's "How it works ›" and search land on it as on the
    /// section it was. As on macOS.
    /// </summary>
    private static LandingBlock HowItWorks(Hotkey hotkey, int pause)
    {
        // With the pause stop on (WO-115), Tap once says a pause ends it too, with the setting's value (WO-123).
        var tapLine = pause > 0
            ? L($"适合长段口述，说完再按一次或停顿 {SilenceStop.Title(pause)} 结束", $"For long dictation — press again, or pause {SilenceStop.Title(pause)}, when done")
            : L("适合长段口述，说完再按一次结束", "For long dictation — press again when done");
        var help = string.Join("\n\n",
            L("按住说话", "Hold to talk") + "\n" + L("按住快捷键说话，松开后自动整理并插入到光标处", "Hold the shortcut while you speak; release to clean up and insert"),
            L("轻点一下：免手持", "Tap once: hands-free") + "\n" + tapLine,
            L("Esc 取消", "Esc to cancel") + "\n" + L("录音或处理过程中随时取消", "Cancel any time while recording or processing"));
        var title = L("用法", "How it works");
        var line = new ChipPanel { Spacing = Space.M, LineSpacing = Space.XS, VerticalAlignment = VerticalAlignment.Center };
        line.Children.Add(Legend(hotkey.KeyCaps, L("按住说话", "Hold to talk") + " · " + L("轻点免手持", "Tap for hands-free")));
        line.Children.Add(Legend(["Esc"], L("取消", "Cancel")));
        line.Children.Add(new HelpTip(help, title));
        return new LandingBlock(line, title)
        {
            MinHeight = Sheet.RowMinHeight, Padding = new Thickness(0, Sheet.RowVerticalPadding, 0, Sheet.RowVerticalPadding),
        };
    }

    /// <summary>Key caps and what they do, in a quiet line that wraps beside them where it's narrow.</summary>
    private static Grid Legend(IReadOnlyList<string> caps, string text)
    {
        var words = Ui.Text(text, TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
        words.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(words, 1);
        return new Grid
        {
            ColumnSpacing = Space.S,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
            Children = { LegendKeys(caps), words },
        };
    }

    /// <summary>A legend's keys: drawn, not read (its words say it).</summary>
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

    /// <summary>
    /// What a refused key says: a custom mode's, under its row or in its editor's Key row, by whose key it is ("Already Ask's key", WO-125); an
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

    /// <summary>Records <paramref name="action"/>'s shortcut; one that clashes (see <see cref="ShortcutConflict"/>) is refused, with the reason shown.</summary>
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
