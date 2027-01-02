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
/// Modes (4.0, WO-216; Keys &amp; modes before): one view, as History. Left, the list of the modes, the built-in ones and the
/// speaker's own, New mode, and Keys at its foot (<see cref="ModesList"/>); right, the pane of the one chosen
/// (<see cref="BuiltInPage"/>, <see cref="ModeEditor"/>) or the keys (the dictation key with how it works, Finish and send, the
/// other shortcuts), which scrolls by itself. One pane is made at a time. In a narrow window they show one at a time
/// (<see cref="ListDetail"/>). As macOS' <c>ShortcutPage</c>.
/// </summary>
public sealed class ShortcutPage : PageBase
{
    /// <summary>How far the list stands in from the window's side: with the 8 its rows are set in, their icons and the title are on the edge every page's title has.</summary>
    private const double ListSide = Sheet.Padding - Space.S;

    private readonly SettingsWindow _window;
    /// <summary>The built-in modes, in the list's order.</summary>
    private static readonly HomeMode[] BuiltIn = [HomeMode.Dictate, HomeMode.Ask, HomeMode.EditSelection, HomeMode.Translate];
    private static string RowKey(HomeMode mode) => "+" + mode;
    /// <summary>The mode chosen last while the app runs: Modes opens on it.</summary>
    private static string _last = RowKey(HomeMode.Dictate);

    private readonly ModesList _list;
    private readonly ListDetail _panes;
    /// <summary>The pane's host, which scrolls.</summary>
    private readonly ScrollViewer _scroller;
    private readonly Border _paneHost = new();
    /// <summary>What's chosen: a mode's ID, or one of the list's keys.</summary>
    private string _chosen = RowKey(HomeMode.Dictate);
    /// <summary>Where it stands among the speaker's own, for the one that's chosen once it's gone.</summary>
    private int _place;
    /// <summary>The key the pane shown is for; null: none yet.</summary>
    private string? _shown;
    /// <summary>The built-in mode's pane, kept while the page follows the settings, so what's in its fields stays under the hands.</summary>
    private BuiltInPage? _modePage;
    /// <summary>The key it shows: drawn again only when it changes.</summary>
    private (Hotkey? Shortcut, bool Recording, string? Refusal)? _modeKey;
    /// <summary>The pane of one of the speaker's own, kept the same way.</summary>
    private ModeEditor? _editor;
    /// <summary>The key it shows: drawn again only when it changes.</summary>
    private (Hotkey? Shortcut, bool Recording, string? Refusal)? _editorKey;
    /// <summary>The mode edited as it was made, when it was made blank (WO-188): left without an instruction, it isn't kept.</summary>
    private CustomMode? _blank;
    /// <summary>The custom mode, by name, whose pane the snapshots open (<c>modes-own-en.png</c>, WO-170); null: none.</summary>
    internal static string? OpenCustomInSnapshots;
    /// <summary>The picture that shows New mode's chooser (<c>modes-new-en.png</c>, WO-188).</summary>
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
    /// <summary>How it works, as the keys' pane has it: not a row, but landed on.</summary>
    private LandingBlock? _howItWorks;
    /// <summary>The dictation key's chip, as drawn last; null while a new key is being recorded, and on a pane without it.</summary>
    private DropDownButton? _keyChip;
    private bool _held;

    public ShortcutPage(SettingsWindow window) : base(SettingsPage.Modes, scrolls: false, formWidth: false)
    {
        _window = window;
        _recorder = new HotkeyRecorder(() => Win32.GetForegroundWindow() == window.Hwnd) { AllowsMouse = false };
        _actionRecorder = new HotkeyRecorder(() => Win32.GetForegroundWindow() == window.Hwnd) { AllowsModifierOnly = false };
        _list = new ModesList(new UndoFoot(UndoFootModel.Keys, ModesUndoList))
        {
            Chosen = key => Choose(key),
            NewMode = OpenChooser,
            Placed = PlaceMode,
            CanPlace = id => !_settings.IsUnfinished(id),
            MenuOf = ModeMenu,
        };
        // The whole pane scrolls, its bar at the window's edge.
        _scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 0, -Sheet.Padding, 0),
            Content = new Grid
            {
                // The list is the page's left edge: the pane keeps to it, in a very wide window too.
                ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = Sheet.ColumnMax } },
                Children = { _paneHost },
            },
        };
        _panes = new ListDetail(_list, _scroller, SettingsPage.Modes.Title(), ListDetailLayout.Modes)
        {
            FocusList = () => _list.FocusChosen(FocusState.Keyboard),
            BackInset = Space.S,
            TakesEscape = () => _recorder.IsRecording || _actionRecorder.IsRecording,
            Returning = () =>
            {
                StopRecording();
                if (_blank is { } blank) SettleBlank(blank.Id);
            },
        };
        _list.Opened = _panes.ShowDetail;
        _panes.SizeChanged += (_, _) => FitPane();
        _list.Margin = new Thickness(0, Sheet.TitleTop, 0, Space.XS);
        FitPane();

        // On the mode a landing asks for (Home, search, the panel, a link), so no other is made first.
        var landing = window.Landing is { } anchor ? KeyFor(anchor) : null;
        _chosen = landing ?? (UISnapshots.Active ? RowKey(HomeMode.Dictate) : _last);
        if (OpenCustomInSnapshots is { } custom && _settings.CustomModes.Find(mode => mode.Name == custom) is { } sample) _chosen = sample.Id;
        _panes.DetailAlone = landing is not null || OpenCustomInSnapshots is not null;

        Content = null;
        var page = new Grid
        {
            Background = Sheet.PageBrush, Padding = new Thickness(ListSide, 0, Sheet.Padding, 0), Children = { _panes },
        };
        Content = page;
        UndoFootModel.Keys.AttachKeys(this);
        // Esc stops a trial under way first, wherever the keyboard is (WO-178).
        KeyDown += (_, e) =>
        {
            if (e.Handled || e.Key != Windows.System.VirtualKey.Escape || _recorder.IsRecording || _actionRecorder.IsRecording) return;
            if (StopTrial()) e.Handled = true;
        };
        _panes.InstallKeys(this);
        KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        _recorder.Changed += Render;
        _actionRecorder.Changed += Render;
        _settings.PropertyChanged += OnSettingsChanged;
        _heldTimer = OwnedTimer.Create(DispatcherQueue.GetForCurrentThread(), this, static (page, _) => page.PollHeld());
        _heldTimer.Interval = TimeSpan.FromMilliseconds(50);
        _heldTimer.IsRepeating = true;
        // The snapshots draw the page at rest: no key is held there.
        if (!UISnapshots.Active) _heldTimer.Start();
        Render();
        if (UISnapshots.Active && ChoosesInSnapshots) ShowSampleChooser(page);
    }

    /// <summary>The pane's own margins: the sheet's in from the hairline beside the list, on the page's edge where it's alone, under the way back.</summary>
    private void FitPane()
    {
        var margin = _panes.Panes.OneAtATime
            ? new Thickness(Space.S, Space.S, Sheet.Padding, Sheet.Padding)
            : new Thickness(Space.XL, Sheet.TitleTop, Sheet.Padding, Sheet.Padding);
        if (_paneHost.Margin != margin) _paneHost.Margin = margin;
    }

    /// <summary>What scrolls is the pane.</summary>
    internal override ScrollViewer? Scroller => _scroller;

    /// <summary>Stops a trial under way on the pane; false when there's none.</summary>
    private bool StopTrial() => _editor?.StopTrial() == true || _modePage?.StopTrial() == true;

    /// <summary>A click on the page's own name in the sidebar: the list again, where a mode is shown alone (WO-177).</summary>
    internal void ShowList() => _panes.ShowList();

    /// <summary>An amber edge round the dictation key's chip while the key is held, and none once it's let go.</summary>
    private void PollHeld()
    {
        var hotkey = _settings.Hotkey;
        var held = hotkey.IsModifierOnly && (Win32.GetAsyncKeyState(hotkey.KeyCode) & 0x8000) != 0;
        if (held == _held) return;
        _held = held;
        if (_keyChip == null) return;
        _keyChip.BorderBrush = held ? Brand.VoiceBrush : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
    }

    protected override void OnClosed()
    {
        if (!UISnapshots.Active) _last = _chosen;
        LeavePane();
        _recorder.Stop();
        _actionRecorder.Stop();
        _heldTimer.Stop();
        _settings.PropertyChanged -= OnSettingsChanged;
        _recorder.Changed -= Render;
        _actionRecorder.Changed -= Render;
        _list.Close();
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

    /// <summary>A warning when the dictation hotkey takes the send key's presses (see <see cref="SendKeys.IsTakenByHotkey"/>).</summary>
    private string? SendKeyWarning()
    {
        var hotkey = _settings.Hotkey;
        if (!_settings.SendKey.IsTakenByHotkey(hotkey.KeyCode, hotkey.IsModifierOnly, SendKeyText.Codes)) return null;
        return L("听写快捷键也用到了这个键，录音时会先被当作听写快捷键，发送键就不起作用了。请换一个发送键或快捷键。",
                 "Your dictation shortcut uses this key too, and while recording it's read as the shortcut first, so the send key won't work. Pick another send key or shortcut.");
    }

    /// <summary>Follows the settings and the recorders: the list's words, and the pane of what's chosen, made anew only for another choice.</summary>
    private void Render()
    {
        var modes = _settings.CustomModes;
        if (!_chosen.StartsWith('+'))
        {
            var at = modes.FindIndex(mode => mode.Id == _chosen);
            // Gone, deleted or synced away: the one that took its place, or the last, or Dictate.
            if (at < 0) _chosen = modes.Count > 0 ? modes[Math.Min(_place, modes.Count - 1)].Id : RowKey(HomeMode.Dictate);
            else _place = at;
        }
        _list.Show(BuiltIn.Select(Entry).ToList(), modes.Select(mode => Entry(mode, modes)).ToList(), _chosen);
        ShowPane();
    }

    private static string ShadowsText =>
        L("这个组合会在所有应用里覆盖同名的快捷键。", "This combination overrides the same shortcut in every app.");

    // MARK: - The list's rows

    /// <summary>A built-in mode as the list has it: one line of what it's set to or does, and its keys, or "Off".</summary>
    private ModeEntry Entry(HomeMode mode)
    {
        var hold = _settings.Hotkey.DisplayName;
        var (line, end, shortEnd) = mode switch
        {
            HomeMode.Dictate => (StrengthLine(), hold, null),
            HomeMode.Ask => (L("答案显示在胶囊上方", "Answers above the capsule"), _settings.Shortcut(ShortcutAction.Ask)?.DisplayName ?? L("未设置", "Not set"), null),
            HomeMode.EditSelection => (L("说出怎么改", "Say how to change it"), Chord(_settings.CommandChord), Short(_settings.CommandChord)),
            _ => ("→ " + TranslationSection.Target, Chord(_settings.TranslationChord), (string?)Short(_settings.TranslationChord)),
        };
        string Chord(TranslationChord chord) => $"{hold} + {chord.KeyCap()}";
        string Short(TranslationChord chord) => "+ " + chord.KeyCap();
        var isOff = mode == HomeMode.EditSelection ? !_settings.CommandModeEnabled : mode == HomeMode.Translate && !_settings.TranslationEnabled;
        return new ModeEntry(RowKey(mode), mode.Glyph(), mode.Title(), line, isOff ? L("关", "Off") : end, isOff ? null : shortEnd, IsOff: isOff);
    }

    /// <summary>One of the speaker's own: its icon is its starter's (<see cref="ModeIcons"/>), its keys the digit while a dictation runs, or its own.</summary>
    private ModeEntry Entry(CustomMode mode, IReadOnlyList<CustomMode> modes)
    {
        var (end, shortEnd) = ("", (string?)null);
        if (!mode.IsOn) end = L("关", "Off");
        else if (_settings.ModeDigits && ModeDigits.DigitFor(mode.Id, modes) is { } digit) (end, shortEnd) = (string.Join(" + ", _settings.Hotkey.DigitCaps(digit)), $"+ {digit}");
        else if (_settings.SlotOf(mode.Id) is { } slot && ShortcutActions.CustomMode(slot) is { } action) end = _settings.Shortcut(action)?.DisplayName ?? "";
        return new ModeEntry(mode.Id, ModeIcons.Of(mode).Glyph(), mode.Name, ModeList.LineOf(mode), end, shortEnd, IsOwn: true, Tip: AppsLine(mode), IsOff: !mode.IsOn);
    }

    /// <summary>Dictate's line: "Standard clean-up".</summary>
    private string StrengthLine()
    {
        if (_settings.PolishStrength == PolishStrength.Off) return L("不整理", "No clean-up");
        var strength = _settings.PolishStrength.DisplayName();
        return L($"整理：{strength}", $"{strength} clean-up");
    }

    /// <summary>"In Mail, Outlook": where a mode runs by itself, in its row's tooltip; null while no app has it, or while it's off.</summary>
    private string? AppsLine(CustomMode custom)
    {
        var (apps, more) = ModeApps.Shown(ModeApps.Apps(custom.Id, _settings.AppProfiles), ModeApps.NamedLimit);
        if (!custom.IsOn || apps.Count == 0) return null;
        var names = string.Join(L("、", ", "), apps.Select(app => app.Name));
        return more == 0 ? L($"在 {names} 中", $"In {names}") : L($"在 {names} 和另外 {more} 个应用中", $"In {names} and {more} more");
    }

    // MARK: - The pane

    /// <summary>Shows the pane of <paramref name="key"/>: a row was clicked, or an arrow key came to it.</summary>
    private void Choose(string key)
    {
        if (_chosen == key) return;
        StopRecording();
        UndoFootModel.Keys.EndNote();
        _chosen = key;
        Render();
        Motion.ShowChoice(_paneHost);
    }

    /// <summary>As a click on the mode's row does (<see cref="UIMeasure"/>).</summary>
    internal void Pick(HomeMode mode) => Choose(RowKey(mode));

    /// <summary>The pane of what's chosen: the one that's there follows the settings; another choice's takes its place, scrolled to its top.</summary>
    private void ShowPane()
    {
        var other = _shown != _chosen;
        if (other)
        {
            LeavePane();
            _shown = _chosen;
            _keyChip = null;
            _held = false;
        }
        if (_chosen == ModesList.KeysKey)
        {
            _paneHost.Child = Keys();
        }
        else if (BuiltIn.Where(mode => RowKey(mode) == _chosen).Select(mode => (HomeMode?)mode).FirstOrDefault() is { } builtIn)
        {
            if (_modePage is { } drawn) drawn.Refresh();
            else _paneHost.Child = _modePage = BuiltInPage.For(builtIn, _window);
            ShowModeKey(builtIn);
        }
        else if (_settings.CustomModeById(_chosen) is { } mode)
        {
            if (_editor is { } drawn) drawn.Refresh();
            else _paneHost.Child = _editor = new ModeEditor(_window, mode, ModeMenu(mode.Id));
            ShowEditorKey(mode.Id);
        }
        if (other) _scroller.ChangeView(null, 0, null, true);
    }

    /// <summary>
    /// The pane shown is left. One of the speaker's own left with a field that couldn't be kept (WO-177): the list's foot says once
    /// what the mode still has. Not for a mode that's gone.
    /// </summary>
    private void LeavePane()
    {
        _modePage?.StopTrial();
        _modePage?.Close();
        _modePage = null;
        _modeKey = null;
        _editorKey = null;
        _howItWorks = null;
        _paneHost.Child = null;
        if (_editor is not { } left) return;
        _editor = null;
        left.Close();
        SettleBlank(left.Id);
        if (_settings.CustomModeById(left.Id) is { } mode && ModeEditor.Drafts.KeptLine(mode) is { } line)
            UndoFootModel.Keys.Tell(line, ModesUndoList);
    }

    /// <summary>
    /// Keys, the list's last entry: the dictation key with how it works, Finish and send, and the other shortcuts. Drawn again as
    /// one of them changes. What's wrong with a key is a flat banner under the section it's about.
    /// </summary>
    private StackPanel Keys()
    {
        _keyChip = null;
        _held = false;
        var hotkey = _settings.Hotkey;
        var use = ModePage.UseLine();
        use.Text = PageHue.Subtitle(SettingsPage.Modes);
        var dictation = new StackPanel { Spacing = Space.M, Children = { DictationSection(hotkey) } };
        if (_recorder.Message is { } message) dictation.Children.Add(new Banner(Glyphs.Warning, Tint.Orange, message));
        if (_recordingAction == ShortcutAction.Dictate)
        {
            if (_actionRecorder.IsRecording) dictation.Children.Add(new Banner(Glyphs.Info, Tint.Gray, MouseButtonHint));
            else if (_actionRecorder.Message is { } taken) dictation.Children.Add(new Banner(Glyphs.Warning, Tint.Orange, taken));
        }
        var shortcuts = ShortcutActions.All.Select(_settings.Shortcut).OfType<Hotkey>().ToList();
        if (hotkey.ShadowsCommonShortcut || shortcuts.Any(shortcut => shortcut.ShadowsCommonShortcut))
            dictation.Children.Add(new Banner(Glyphs.Warning, Tint.Orange, ShadowsText));
        // The AltGr notes only where a layout has AltGr (WO-67: they showed on a US layout, where they're not true).
        var actions = new StackPanel
        {
            Spacing = Space.M,
            Children = { ActionsSection(shortcuts.Any(shortcut => shortcut.BlocksAltGr) && KeyboardLayouts.AnyHasAltGr()) },
        };
        // Ask's and the modes' own refusals are said on their panes, the mouse button's under its section.
        if (_recordingAction is { } recorded && !recorded.IsHeld() && _actionRecorder.Message is { } refusal)
            actions.Children.Add(new Banner(Glyphs.Warning, Tint.Orange, refusal));
        return ModePage.Pane(ModePage.Head(ModePage.Name(ModesList.KeysTitle, null)), use, dictation, SendSection(), actions);
    }

    /// <summary>Dictate's key, the Dictation shortcut's own control, or Ask's, on the mode's pane, with what's wrong with it.</summary>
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

    /// <summary>
    /// The mode's key on its pane: Record while it has none, Clear while it has one, before the chip, which records a new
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

    /// <summary>
    /// The pane of a mode just made: its name is selected to type over, or, made blank, its instruction is waited for after it.
    /// </summary>
    private void OpenNew(CustomMode made, CustomMode? blank = null)
    {
        Choose(made.Id);
        _blank = blank;
        _panes.DetailAlone = true;
        if (_editor is not { } editor || UISnapshots.Active) return;
        void Select(object sender, RoutedEventArgs e)
        {
            editor.NameBox.GotFocus -= Select;
            editor.NameBox.SelectAll();
        }
        editor.NameBox.GotFocus += Select;
        UndoFoot.FocusWhenReady(editor.NameBox, FocusState.Programmatic);
    }

    /// <summary>
    /// The pane of a mode made blank is left (WO-188): with an instruction typed the mode is kept; without one it goes. What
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

    /// <summary>Stops a key being recorded and forgets why the last one was refused: both stay on the page they're on.</summary>
    private void StopRecording()
    {
        _recorder.Stop();
        _recorder.Message = null;
        _actionRecorder.Stop();
        _actionRecorder.Message = null;
    }

    // MARK: - The speaker's own modes (WO-125)

    /// <summary>The name of the modes' list for its Undo foot.</summary>
    private const string ModesUndoList = "modes";

    /// <summary>"20 / 24": shown once <paramref name="count"/> reaches <paramref name="from"/>, so a short text has no number beside it.</summary>
    internal static string? Counter(int count, int limit, int from) =>
        count < from ? null : $"{LocalNumbers.Current.Count(count)} / {LocalNumbers.Current.Count(limit)}";

    /// <summary>
    /// What's done with a whole mode of the speaker's own: the … beside its switch, and its row's own menu: duplicate it (WO-202),
    /// move it among the others (WO-188; dragging its row does too), delete it. Filled as it opens.
    /// </summary>
    private MenuFlyout ModeMenu(string id)
    {
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        void Fill()
        {
            var modes = _settings.CustomModes;
            menu.Items.Clear();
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
            void Offer(string title, int steps)
            {
                if (!ModeList.CanMove(id, steps, modes)) return;
                var item = new MenuFlyoutItem { Text = title };
                item.Click += (_, _) =>
                {
                    if (_settings.MoveCustomMode(id, steps)) SayPlace(id);
                };
                menu.Items.Add(item);
            }
            Offer(L("上移", "Move up"), -1);
            Offer(L("下移", "Move down"), 1);
            menu.Items.Add(new MenuFlyoutSeparator());
            var delete = new MenuFlyoutItem { Text = L("删除模式", "Delete mode") };
            delete.Click += (_, _) => DeleteMode(id);
            menu.Items.Add(delete);
        }
        Fill();
        menu.Opening += (_, _) => Fill();
        return menu;
    }

    /// <summary>A mode was dragged to its place among the speaker's own, which the panel, Apps and History's menu follow.</summary>
    private void PlaceMode(string id, int place)
    {
        if (_settings.PlaceCustomMode(id, place)) SayPlace(id);
    }

    /// <summary>Narrator says where a mode is now, once the list has it there.</summary>
    private void SayPlace(string id)
    {
        var modes = _settings.CustomModes;
        var place = modes.FindIndex(mode => mode.Id == id);
        if (place < 0) return;
        var said = L($"“{modes[place].Name}”现在是第 {place + 1} 个，共 {modes.Count} 个", $"“{modes[place].Name}” is now {place + 1} of {modes.Count}");
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => Announce(this, said, important: false));
    }

    /// <summary>A copy right after the mode, everything it has but its key (WO-202), chosen; Narrator says its name.</summary>
    private void DuplicateMode(string id)
    {
        if (_settings.DuplicateCustomMode(id) is not { } made) return;
        Choose(made.Id);
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (!_panes.Panes.OneAtATime) _list.FocusChosen();
            Announce(this, L($"已添加副本“{made.Name}”", $"“{made.Name}” added as a copy"), important: false);
        });
    }

    /// <summary>New mode's chooser beside its row; picking closes it and opens the new mode's pane.</summary>
    private void OpenChooser(FrameworkElement from)
    {
        var flyout = new Flyout { Placement = FlyoutPlacementMode.RightEdgeAlignedBottom };
        flyout.FlyoutPresenterStyle = new Style(typeof(FlyoutPresenter)) { Setters = { new Setter(PaddingProperty, new Thickness(Space.S)) } };
        flyout.Content = ModeChooser(example =>
        {
            flyout.Hide();
            // One made blank and left so goes before another is made, which may need its place.
            if (_blank is { } blank) SettleBlank(blank.Id);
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
        if (_settings.CustomModes.Count == 0)
        {
            // What one is, while there's none to see.
            var what = Ui.Text(L("你自己的模式会按你的要求改写你说的话，有自己的按键。",
                                 "A mode of your own rewrites what you say the way you ask, with a key of its own."), TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
            what.Margin = new Thickness(Space.S, Space.XS, Space.S, Space.S);
            rows.Children.Add(what);
        }
        rows.Children.Add(ChooserRow(Glyphs.Add, L("空白模式", "Blank mode"), L("自己写指令", "Write the instruction yourself"), false, () => pick(null)));
        rows.Children.Add(new Border { Height = 1, Background = Sheet.HairlineBrush, Margin = new Thickness(Space.XS) });
        foreach (var (example, starter) in ModeList.Examples(CustomModes.Starters, _settings.CustomModes).Zip(CustomModes.Starters))
        {
            rows.Children.Add(ChooserRow((ModeIcons.OfStarter(starter.Id) ?? ModeIcon.Own).Glyph(), example.Name, example.Line, example.IsAdded, () => pick(example), example.Instruction));
        }
        return rows;
    }

    private const double ChooserWidth = 340;

    /// <summary>A row of the chooser: its glyph, its name and one line; the whole row is the button. An example's tooltip is its whole instruction.</summary>
    private static Button ChooserRow(string glyph, string title, string text, bool isAdded, Action pick, string? tip = null)
    {
        var icon = Ui.Icon(glyph, IconSize.Medium, Sheet.SecondaryBrush);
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
    /// New mode's chooser drawn in the page beside its row, as its picture shows it (<c>modes-new-en.png</c>): a flyout is a window
    /// of its own that no picture holds.
    /// </summary>
    private void ShowSampleChooser(Grid page)
    {
        var panel = new Border
        {
            Background = Sheet.PanelBrush,
            BorderBrush = Sheet.PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Sheet.PanelRadius),
            Padding = new Thickness(Space.S),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Opacity = 0,
            Child = ModeChooser(_ => { }),
        };
        page.Children.Add(panel);
        panel.Loaded += (_, _) => DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_list.ItemFor(ModesList.NewKey) is not { } row) return;
            var foot = row.TransformToVisual(_panes).TransformPoint(new Windows.Foundation.Point(row.ActualWidth, row.ActualHeight));
            panel.Margin = new Thickness(Math.Round(foot.X), Math.Max(0, Math.Round(foot.Y - panel.ActualHeight)), 0, 0);
            panel.Opacity = 1;
        });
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
        OpenNew(made, blank: made);
    }

    /// <summary>Makes a mode from an example, under a name no other mode has, and opens its editor.</summary>
    private void MakeMode(string name, string instruction)
    {
        if (_settings.AddCustomMode(ModeList.FreeName(name, _settings.CustomModes), instruction) is { } made) OpenNew(made);
    }

    /// <summary>Deletes a mode, with Undo in the list's foot, as Words' rows are undone; the one that takes its place is chosen.</summary>
    private void DeleteMode(string id)
    {
        if (_settings.CustomModeById(id) is not { } mode) return;
        StopRecording();
        if (_settings.DeleteCustomMode(id) is not { } removed) return;
        Render();
        OfferUndo(removed, mode.Name);
        _panes.DetailAlone = false;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => _list.FocusChosen());
    }

    /// <summary>"Removed “Email reply” · Undo" in the card's foot.</summary>
    private void OfferUndo(AppSettings.CustomModeRemoval removed, string name)
    {
        var settings = _settings;
        UndoFootModel.Keys.Offer(UndoNotes.Removed(name), ModesUndoList, () => settings.RestoreCustomMode(removed));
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

    // MARK: - Landing

    /// <summary>
    /// What <paramref name="anchor"/> is on, by the list's key: a built-in mode (its name is the section, or a row of Modes), one of
    /// the speaker's own by its name, the first of them ("Your modes"), or the keys, by any section of theirs. Null: what's chosen
    /// stays (Modes itself, New mode).
    /// </summary>
    private string? KeyFor(SettingsAnchor anchor)
    {
        var ofModes = anchor.Section == HomeModes.SectionTitle;
        var name = ofModes ? anchor.Row : anchor.Section;
        if (name is null) return null;
        if (!anchor.Opens)
        {
            foreach (var mode in BuiltIn)
            {
                if (mode.Title() == name) return RowKey(mode);
            }
        }
        if (!ofModes) return name.Length > 0 ? ModesList.KeysKey : null;
        if (_settings.CustomModes.Find(mode => mode.Name == name) is { } own) return own.Id;
        if (name == ModesList.KeysTitle) return ModesList.KeysKey;
        return name == L("你的模式", "Your modes") ? _settings.CustomModes.FirstOrDefault()?.Id : null;
    }

    /// <summary>
    /// A landing chooses the mode it's on, or the keys. On a row of the mode's pane, that row is lit, brought to the middle and focused
    /// as <see cref="PageBase.Land"/> does a section's, which finds the keys' own rows itself; on the mode alone, its row in the list
    /// has the keyboard. New mode opens its chooser.
    /// </summary>
    protected override bool LandOnOwn(SettingsAnchor anchor, double? offset)
    {
        var (_, section, row, _) = anchor;
        if (KeyFor(anchor) is { } key)
        {
            Choose(key);
            _panes.DetailAlone = true;
        }
        if (section == HomeModes.SectionTitle)
        {
            var isNew = row == L("新建模式", "New mode") || (row == L("你的模式", "Your modes") && _settings.CustomModes.Count == 0);
            if (row is null || isNew) _panes.DetailAlone = false;
            if (UISnapshots.Active) return true;
            if (!isNew) FocusChoice();
            else if (_list.ItemFor(ModesList.NewKey) is Control { IsEnabled: true } from)
            {
                UpdateLayout();
                _list.FocusRow(ModesList.NewKey);
                OpenChooser(from);
            }
            return true;
        }
        if (_modePage is not null)
        {
            if (row != null) LandInMode(row);
            else if (!UISnapshots.Active) FocusChoice();
            return true;
        }
        // How it works is the dictation key's foot (WO-169: it was a section, with three rows).
        if (section != L("用法", "How it works") || _howItWorks is not { } foot) return false;
        LandOn(foot);
        return true;
    }

    /// <summary>The chosen row has the keyboard, which Narrator reads; alone, the pane has no list beside it, and Narrator hears the name.</summary>
    private void FocusChoice()
    {
        UpdateLayout();
        if (_panes.Panes.OneAtATime && _panes.DetailAlone) Announce(this, _editor?.NameBox.Text ?? _modePage?.Mode.Title() ?? ModesList.KeysTitle);
        else _list.FocusChosen();
    }

    /// <summary>Lands on a row of the mode's pane shown; one it doesn't show now (a language typed in) leaves the pane at its top.</summary>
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
        };
        Sheet.ShapeKeyChip(chip);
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
        // The mouse button that dictates beside the key (4.12).
        section.Body.Add(ActionRow(ShortcutAction.Dictate, L("鼠标按键", "Mouse button")));
        _howItWorks = HowItWorks(hotkey, _settings.HandsFreePause);
        section.Body.Add(_howItWorks);
        return section;
    }

    /// <summary>While the mouse button is being recorded: what to press, and what to do about one that isn't heard.</summary>
    private static string MouseButtonHint =>
        L("请按一下鼠标的侧键、中键或拇指键。没有反应的话，先在鼠标自带的软件里把这个键设为「不执行任何操作」，或者设为 F13 这样的按键。",
          "Press a side, middle or thumb button. If nothing happens, set that button to “Do nothing” in the mouse's own software first, or to a key such as F13.");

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
    /// The dictation key's control, here and on Dictate's page (WO-194): its keys, which open the ready-made ones, Record and
    /// (once changed) Reset (4.10: the one menu, where Record also stood before it as a link); Cancel before it while recording.
    /// </summary>
    private (List<Button> Links, FrameworkElement Chip) DictationKey(Hotkey hotkey)
    {
        if (_recorder.IsRecording) return ([Sheet.Link(L("取消", "Cancel"), _recorder.Stop)], RecordingChip());
        return ([], KeyMenu(hotkey));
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
    /// The dictation key's chip: its key caps; a click opens the ready-made keys (and a recorded one) to pick from, Record
    /// shortcut and Reset. While the key is held, an amber edge round it (<see cref="PollHeld"/>).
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
        if (hotkey != Hotkey.Default)
        {
            var reset = new MenuFlyoutItem { Text = L("恢复默认", "Reset") };
            reset.Click += (_, _) =>
            {
                _recorder.Stop();
                _settings.Hotkey = Hotkey.Default;
            };
            flyout.Items.Add(reset);
        }
        var chip = new DropDownButton
        {
            Content = new KeyCaps { Caps = hotkey.KeyCaps, VerticalAlignment = VerticalAlignment.Center },
            Flyout = flyout,
        };
        Sheet.ShapeKeyChip(chip);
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
    private CardRow ActionRow(ShortcutAction action, string? title = null)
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
        return ShortcutRow(title ?? action.Title(), ActionGlyph(action), action.Subtitle(), links, recording, ActionChip(action, shortcut, recording));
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
        ShortcutAction.Dictate => Glyphs.Keyboard,
        ShortcutAction.PasteLastDictation => Glyphs.Paste,
        // Glyphs.Undo is a Segoe glyph the bundled font doesn't have, and drew nothing (round-9 judge): the hooked arrow
        // back is the font's own, and macOS's arrow.uturn.backward's shape.
        ShortcutAction.UndoLastInsertion => Glyphs.Enter,
        ShortcutAction.Ask => Glyphs.Help,
        _ when action.CustomSlot() is not null => Glyphs.Compose,
        _ => Glyphs.Page,
    };

    /// <summary>
    /// An action's shortcut as a chip at its row's end (round 11, as macOS' ShortcutChip): its key caps, or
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
        else Sheet.ShapeKeyChip(chip);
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
