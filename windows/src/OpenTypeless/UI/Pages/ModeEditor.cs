// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The pane of a mode of the speaker's own (WO-170; 4.0, WO-216: on the right of Modes), the parts every pane has
/// (<see cref="ModePage"/>): its name, which is a field, with its switch and its … menu; how to run it, in a line; the stage, which
/// opens on its first example or its starter's sample and tries it (<see cref="TryIt"/>); its instruction, as tall as its text,
/// with its examples (<see cref="ModeExamplesSection"/>) and About me at the end of the line (WO-186); and how it runs: its key
/// (<see cref="ShowKey"/>, the page's own recorder), the digit while a dictation runs, its context (WO-152), its model (WO-171) and
/// the apps it runs in (<see cref="ModeApps"/>). Each field is kept by itself as it's typed (<see cref="CustomModes.Edited"/>,
/// WO-177); one that isn't valid says why under it, stays as it was in the mode, and waits as it was typed for the pane to come back
/// to it (<see cref="Drafts"/>): the list's foot says so once as the pane is left. As macOS' <c>ModeEditor</c>.
/// </summary>
internal sealed class ModeEditor : UserControl
{
    /// <summary>The pictures draw the model's picker in the page (<c>modes-mode-model-picker-en.png</c>): a flyout is a window of its own that no picture holds.</summary>
    internal static bool ShowsPickerInSnapshots { get; set; }

    /// <summary>What was typed in the modes' editors and couldn't be kept (WO-177), for as long as the app runs.</summary>
    internal static ModeDrafts Drafts { get; } = new();

    /// <summary>The instruction's field: three lines of its text at least, with its padding, then as tall as the text.</summary>
    private const double InstructionMinHeight = 3 * 20 + 2 * Space.S;
    /// <summary>The name's field, however short the name.</summary>
    private const double NameMinWidth = 120;
    /// <summary>The widest the model's name gets in its button; a longer one is cut at its end, whole in the tooltip and the line under it.</summary>
    private const double ModelMax = 180;

    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SettingsWindow _window;
    private readonly TextBox _name;
    private readonly TextBlock _nameCount = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
    private readonly TextBox _instruction;
    private readonly TextBlock _instructionCount = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
    private readonly TextBlock _nameProblem = ModePage.Note(Brand.WarningBrush);
    private readonly TextBlock _instructionProblem = ModePage.Note(Brand.WarningBrush);
    private readonly ToggleSwitch _on;
    private readonly CardRow _keyRow;
    private readonly TextBlock _keyProblem = ModePage.Note(Brand.WarningBrush);
    /// <summary>The digit that switches a running dictation to this mode (WO-207), and the switch for all of them.</summary>
    private readonly CardRow _digitCard = new() { Title = L("说话时", "While you speak") };
    /// <summary>The keys that switch to this mode, a <see cref="Chord"/> as Edit selection's and Translate's (WO-223), and what it was made for.</summary>
    private readonly Border _digitKeys = new() { VerticalAlignment = VerticalAlignment.Center };
    private IReadOnlyList<string> _digitCaps = [];
    private readonly ToggleSwitch _digits;
    private readonly CardRow _appsRow;
    private readonly ChipPanel _chips = new() { Margin = new Thickness(0, 0, 0, Space.M) };
    private readonly DropDownButton _addApp;
    /// <summary>The apps drawn last, so they're drawn again only when they change.</summary>
    private IReadOnlyList<ModeApps.App>? _shownApps;
    private readonly ComboBox _context;
    private readonly CardRow _modelRow;
    private readonly DropDownButton _modelButton;
    private readonly TextBlock _modelName = Ui.Text("", TextRole.RowTitle);
    private readonly TextBlock _modelNote = ModePage.Note(Sheet.SecondaryBrush);
    private readonly ModelPicker _picker;
    private readonly PickerChoice _sameAsCleanUp = new();
    /// <summary>The apps the mode runs in, beside Add app while they're few.</summary>
    private readonly StackPanel _fewApps = new() { Orientation = Orientation.Horizontal, Spacing = Space.S, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _use = ModePage.UseLine();
    /// <summary>The stage, where the mode is tried (WO-178).</summary>
    private readonly TryIt _trial;
    /// <summary>
    /// The sample of the starter the mode was made from (<see cref="ModeSamples.Starter(CustomMode)"/>); it stays as the
    /// instruction is changed.
    /// </summary>
    private readonly ModeSample? _starterSample;

    /// <summary>The mode's texts as they were kept last: a box that still has them follows the mode (WO-199).</summary>
    private string _keptName;
    private string _keptInstruction;

    /// <summary>The mode's ID.</summary>
    public string Id { get; }

    /// <summary>The name's field, which a mode just made gives the keyboard.</summary>
    public TextBox NameBox => _name;

    /// <param name="menu">What the … beside the switch opens: duplicate, move, delete.</param>
    public ModeEditor(SettingsWindow window, CustomMode mode, MenuFlyout menu)
    {
        _window = window;
        Id = mode.Id;
        _keptName = mode.Name;
        _keptInstruction = mode.Instruction;
        IsTabStop = false;

        var draft = Drafts.Of(mode.Id);
        _name = new TextBox
        {
            Text = draft?.Name ?? mode.Name,
            FontSize = Ui.SizeOf(TextRole.PageTitle),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = Sheet.PrimaryBrush,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
            // Its text where the name of a built-in mode stands, the fill round it past it; as wide as the name.
            Margin = new Thickness(-Space.S, 0, 0, 0),
            MinWidth = NameMinWidth,
            MinHeight = ModePage.HeadHeight,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        Stage.Bare(_name, Sheet.Primary);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_name, L("名称", "Name"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(_name, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        ToolTipService.SetToolTip(_name, L("点按改名", "Click to rename"));
        _nameCount.VerticalAlignment = VerticalAlignment.Center;
        _instruction = new TextBox
        {
            // AcceptsReturn and TextWrapping before Text (WO-131): a TextBox that is single-line when its Text is set keeps
            // only the first line.
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Text = draft?.Instruction ?? mode.Instruction,
            FontSize = Ui.SizeOf(TextRole.Reading),
            Foreground = Sheet.PrimaryBrush,
            PlaceholderText = L("例如：把我说的话写成一封回复邮件", "For example: turn what I said into a reply email"),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(Space.S),
            Margin = new Thickness(-Space.S, 0, -Space.S, 0),
            MinHeight = InstructionMinHeight,
        };
        Stage.Bare(_instruction, Sheet.Primary);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_instruction, L("指令", "Instruction"));
        _name.TextChanged += (_, _) => Save();
        _instruction.TextChanged += (_, _) => Save();
        // Enter ends the name, as it does a file's.
        _name.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Enter) return;
            e.Handled = true;
            _instruction.Focus(FocusState.Programmatic);
        };

        // Its name, its switch and its menu.
        _on = ModePage.Switch(mode.Name, mode.IsOn, on => _settings.SetCustomModeOn(Id, on));
        var more = new Button
        {
            Content = Ui.Icon(Glyphs.More, IconSize.Medium, Sheet.PrimaryBrush), Padding = new Thickness(Space.S, 0, Space.S, 0), MinWidth = 0, Flyout = menu,
        };
        Ui.Label(more, L("更多操作", "More actions"));
        var head = new StackPanel { Children = { ModePage.Head(_name, _nameCount, _on, more), _nameProblem } };
        _starterSample = ModeSamples.Starter(mode);
        _trial = new TryIt(window, null, mode.Id);

        // The instruction, with what else teaches the mode at the end of its line: its examples, and who is speaking (WO-186).
        var examples = new ModeExamplesSection(mode.Id);
        var links = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.L, Children = { examples.Link, AboutMeText.Link(_settings, anchor => _window.Land(anchor)) } };
        foreach (var link in links.Children.OfType<Button>())
        {
            // No taller than the title.
            link.MinHeight = 0;
            link.Height = 20;
        }
        var instruction = new CardSection { Title = L("指令", "Instruction"), Accessory = links };
        _instructionCount.HorizontalAlignment = HorizontalAlignment.Right;
        instruction.Body.Add(new StackPanel
        {
            Spacing = Space.XS,
            Padding = new Thickness(0, Space.S, 0, Space.S),
            Children = { _instruction, _instructionProblem, _instructionCount },
        });

        // How it runs.
        var runs = new RunsCard { Title = ModePage.Runs };
        _keyRow = new CardRow { Title = L("按键", "Key"), Help = L("按住说话，松开后运行这个模式", "Hold to speak; let go to run the mode") };
        runs.Add(new StackPanel { Children = { _keyRow, _keyProblem } });
        _digits = GeneralPage.Toggle(_settings.ModeDigits, on => _settings.ModeDigits = on);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_digits, _digitCard.Title);
        _digitCard.Trailing = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, Children = { _digitKeys, _digits },
        };
        runs.Add(_digitCard);
        _context = ContextBox();
        runs.Add(new CardRow { Title = L("上下文", "Context"), Help = ContextHelp, Trailing = _context });
        _modelName.MaxWidth = ModelMax;
        _modelName.MaxLines = 1;
        _modelName.TextWrapping = TextWrapping.NoWrap;
        _modelName.TextTrimming = TextTrimming.CharacterEllipsis;
        _modelButton = new DropDownButton { Content = _modelName };
        _modelRow = new CardRow { Title = L("模型", "Model"), Help = ModelHelp, DetailBelow = true, Trailing = _modelButton };
        runs.Add(new StackPanel { Children = { _modelRow, _modelNote } });
        _addApp = new DropDownButton { Content = L("添加应用", "Add app") };
        _addApp.Flyout = AddAppMenu();
        _appsRow = new CardRow
        {
            Title = L("运行于", "Runs in"), DetailBelow = true,
            Trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.S, Children = { _fewApps, _addApp } },
        };
        // Inside the panel the row doesn't reach them.
        Sheet.Shape(_addApp);
        Sheet.Shape(_digits);
        CardRow.AlignSwitchEdge(_digits);
        runs.Add(new StackPanel { Children = { _appsRow, _chips } }, wide: true);

        var pane = ModePage.Pane(head, _use, new LandingBlock(_trial, TryIt.Title), new StackPanel { Children = { instruction, examples } }, runs);
        _picker = new ModelPicker(_sameAsCleanUp.Button);
        var page = new Grid { Children = { pane } };
        if (UISnapshots.Active && ShowsPickerInSnapshots)
        {
            page.Children.Add(SamplePicker());
        }
        else
        {
            var flyout = new Flyout { Content = _picker, Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
            _picker.Chosen = model =>
            {
                flyout.Hide();
                Choose(model);
            };
            _sameAsCleanUp.Button.Click += (_, _) =>
            {
                flyout.Hide();
                Choose(null);
            };
            flyout.Opened += (_, _) => _ = OpenPicker();
            _modelButton.Flyout = flyout;
        }
        Content = page;
        Count();
        Refresh();
        // What waited may be valid by now: the mode that had the name is gone.
        if (draft != null) Save();
    }

    /// <summary>Follows the mode as it's kept now, but for a text that's being typed, which is its box's.</summary>
    public void Refresh()
    {
        if (_settings.CustomModeById(Id) is not { } mode) return;
        if (_on.IsOn != mode.IsOn) _on.IsOn = mode.IsOn;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_on, mode.Name);
        var context = Math.Max(0, Array.IndexOf(ContextChoices, mode.Context ?? ModeContext.None));
        if (_context.SelectedIndex != context) _context.SelectedIndex = context;
        FollowTexts(mode);
        ShowDigit();
        ShowApps();
        ShowModel(mode);
        ShowUse(mode);
        _trial.ShowSample(ModeSamples.Tried(mode.Examples, _starterSample));
    }

    /// <summary>How to run it: the digit while a dictation runs, or else its own key, or else how to give it one.</summary>
    private void ShowUse(CustomMode mode)
    {
        var hold = _settings.Hotkey.DisplayName;
        var own = _settings.SlotOf(Id) is { } slot && ShortcutActions.CustomMode(slot) is { } action ? _settings.Shortcut(action)?.DisplayName : null;
        _use.Text = !mode.IsOn ? L("已关闭：按键和应用都不会运行它。", "It's off: neither its keys nor its apps run it.")
            : _settings.ModeDigits && ModeDigits.DigitFor(Id, _settings.CustomModes) is { } digit
                ? L($"按住 {hold} 说话时按 {digit}，这一段就按这个模式写。", $"Hold {hold} and speak, press {digit}, and the text is written this way.")
            : own is not null ? L($"按住 {own} 说话，松开后按这个模式写好并插入。", $"Hold {own} and speak; let go, and the text goes in, written this way.")
            : L("设置一个按键，或选择使用它的应用。", "Set a key, or an app that uses it.");
    }

    /// <summary>
    /// The keys that switch a running dictation to this mode (WO-207, <see cref="ModeDigits"/>): the dictation key, or a
    /// combination's modifiers, and the mode's place in the list.
    /// </summary>
    private void ShowDigit()
    {
        var place = ModeDigits.DigitFor(Id, _settings.CustomModes);
        // A mode that's off has no number.
        _digitKeys.Visibility = place is null ? Visibility.Collapsed : Visibility.Visible;
        if (place is not { } digit) return;
        var caps = _settings.Hotkey.DigitCaps(digit);
        // 4.5: the keys as text in one field, no key caps.
        if (!_digitCaps.SequenceEqual(caps)) _digitKeys.Child = ShortcutPage.KeysField(_digitCaps = caps);
        _digitCard.Help = DigitHelp(string.Join(" + ", caps));
        if (_digits.IsOn != _settings.ModeDigits) _digits.IsOn = _settings.ModeDigits;
        _digitKeys.Opacity = _settings.ModeDigits ? 1 : 0.5;
    }

    /// <summary>The "While you speak" row's help (WO-207): what the digit does, and whose switch it is. As macOS' <c>CustomModeText.digitHelp</c>.</summary>
    private static string DigitHelp(string keys) =>
        L($"开始说话后按 {keys}：已经说的部分也算在内，整段听写按这个模式完成。按 0 回到普通听写。这个开关对所有自定义模式生效；关闭后，数字键交给最前面的应用。",
          $"Start speaking, then press {keys}: what was said already counts, and the whole dictation is finished in this mode. With 0 for the number it's plain dictation again. The switch is for all custom modes; off, the numbers stay with the app in front.");

    /// <summary>
    /// The sync folder brought another computer's edit (WO-199): a box that shows what was kept shows it, and one that's
    /// being typed in stays as it is.
    /// </summary>
    private void FollowTexts(CustomMode mode)
    {
        var (name, instruction) = (_keptName, _keptInstruction);
        (_keptName, _keptInstruction) = (mode.Name, mode.Instruction);
        if (mode.Name != name && _name.Text.Trim() == name) _name.Text = mode.Name;
        if (mode.Instruction != instruction && Lines(_instruction.Text).Trim() == instruction) _instruction.Text = mode.Instruction;
    }

    /// <summary>A TextBox's text with its lines as they're kept.</summary>
    private static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>Shows the mode's key's controls, and why the key just recorded was refused (null: it wasn't).</summary>
    public void ShowKey(UIElement controls, string? problem)
    {
        _keyRow.Trailing = controls;
        ModePage.Show(_keyProblem, problem);
    }

    /// <summary>Esc stops a trial under way before anything else; false when there's none.</summary>
    public bool StopTrial() => _trial.Stop();

    /// <summary>The editor is left: its trial stops listening (<see cref="TryIt.Close"/>).</summary>
    public void Close() => _trial.Close();

    // MARK: - What it does

    private void Count()
    {
        _nameCount.Text = ShortcutPage.Counter(TextMetrics.CharacterCount(_name.Text), CustomModes.NameLimit, 20) ?? "";
        _instructionCount.Text = ShortcutPage.Counter(TextMetrics.CharacterCount(_instruction.Text), CustomModes.InstructionLimit, 1_200) ?? "";
        _instructionCount.Visibility = _instructionCount.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Keeps what was typed, each field by itself; one that isn't valid says why, and waits in <see cref="Drafts"/> (WO-177).</summary>
    private void Save()
    {
        Count();
        var name = _name.Text;
        var instruction = Lines(_instruction.Text);
        if (_settings.CustomModeById(Id) is not { } current) return;
        var edit = CustomModes.Edited(current, name, instruction, _settings.CustomModes);
        ModePage.Show(_nameProblem, edit.NameProblem?.Message());
        ModePage.Show(_instructionProblem, edit.InstructionProblem?.Message());
        _trial.IsReady = edit.InstructionProblem is null;
        Drafts.Note(edit, name, instruction);
        // The boxes' own first TextChanged, as they load, carries the mode's text back (WO-131): an editor that's only
        // opened never writes.
        if (edit.Mode != current) _settings.UpdateCustomMode(edit.Mode);
    }

    // MARK: - Where it runs

    private static string AppsExplanation =>
        L("在这里的应用里，听写快捷键会运行这个模式，而不是整理。", "In the apps here, the dictation shortcut runs this mode instead of the clean-up.");

    /// <summary>The apps whose profile names the mode, each a chip with a ✕, at most six and then "and 2 more ›", which opens Apps.</summary>
    private void ShowApps()
    {
        var apps = ModeApps.Apps(Id, _settings.AppProfiles);
        if (_shownApps is { } drawn && drawn.SequenceEqual(apps)) return;
        _shownApps = apps;
        _appsRow.Subtitle = apps.Count == 0 ? AppsExplanation : null;
        _appsRow.Help = apps.Count == 0 ? null : AppsExplanation;
        _chips.Children.Clear();
        _fewApps.Children.Clear();
        // One, or two short ones, on the row itself; more of them on lines of their own under it.
        var few = apps.Count <= 1 || (apps.Count == 2 && apps.Sum(app => app.Name.Length) <= 24);
        _fewApps.Visibility = few && apps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _chips.Visibility = few ? Visibility.Collapsed : Visibility.Visible;
        var (shown, more) = ModeApps.Shown(apps, ModeApps.ShownLimit);
        foreach (var app in shown) (few ? (Panel)_fewApps : _chips).Children.Add(AppChip(app));
        if (more > 0) _chips.Children.Add(Sheet.Link(L($"还有 {more} 个", $"and {more} more") + " ›", OpenApps));
    }

    private void OpenApps() => _window.Navigate(SettingsPage.Apps);

    /// <summary>An app the mode runs in: its name and a ✕, which sets the app back to the clean-up and changes nothing else in its profile.</summary>
    private Border AppChip(ModeApps.App app)
    {
        var name = Ui.Text(app.Name, TextRole.RowTitle, Sheet.PrimaryBrush);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.MaxLines = 1;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var remove = new Button
        {
            Content = Ui.Icon(Glyphs.Cancel, IconSize.Small, Sheet.SecondaryBrush),
            Padding = new Thickness(Space.XS),
            MinWidth = 0,
            MinHeight = 0,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Ui.Label(remove, L($"从「{app.Name}」移除", $"Remove from {app.Name}"));
        remove.Click += (_, _) =>
        {
            Apply(ModeApps.Removing(Id, app.Id, _settings.AppProfiles));
            // The ✕ is gone with its chip: Add app, beside it, takes the focus.
            _addApp.Focus(FocusState.Programmatic);
        };
        var content = new Grid
        {
            ColumnSpacing = Space.XS,
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
        };
        content.Children.Add(name);
        Grid.SetColumn(remove, 1);
        content.Children.Add(remove);
        return new Border
        {
            Background = Sheet.ControlFillBrush,
            BorderBrush = Sheet.PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Radius.Tile),
            Height = Sheet.ControlHeight,
            Padding = new Thickness(Space.M, 0, Space.S, 0),
            Child = content,
        };
    }

    /// <summary>
    /// The apps that already have a profile, one that runs another mode saying so, then "Another app…", the ones Apps' own Add
    /// app offers (<see cref="AppChooser"/>, WO-177): the one chosen gets a profile with this mode and nothing else changed.
    /// Filled as it opens.
    /// </summary>
    private MenuFlyout AddAppMenu()
    {
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        MenuFlyoutItem Another()
        {
            var item = new MenuFlyoutItem { Text = L("其他应用…", "Another app…") };
            item.Click += (_, _) => _ = AppChooser.Show(_addApp, _window.Hwnd, () => _settings.AppProfiles, chosen =>
            {
                // The file picker may outlive the mode.
                if (_settings.CustomModeById(Id) is null) return;
                UndoFootModel.Apps.Edited();
                var profile = _settings.AddAppProfile(chosen.Executable, chosen.Name);
                Apply(ModeApps.Adding(Id, profile.Id, _settings.AppProfiles));
            });
            return item;
        }
        menu.Items.Add(Another());
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            foreach (var app in ModeApps.Candidates(Id, _settings.AppProfiles, _settings.CustomModes))
            {
                var item = new MenuFlyoutItem { Text = app.Now is { } now ? L($"{app.Name}（现在是「{now}」）", $"{app.Name} (now {now})") : app.Name };
                item.Click += (_, _) => Apply(ModeApps.Adding(Id, app.Id, _settings.AppProfiles));
                menu.Items.Add(item);
            }
            if (menu.Items.Count > 0) menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Another());
        };
        return menu;
    }

    /// <summary>Keeps a changed profile, as an edit on Apps does: a removal there can no longer be undone over it.</summary>
    private void Apply(AppProfile? profile)
    {
        if (profile is null) return;
        UndoFootModel.Apps.Edited();
        _settings.UpdateAppProfile(profile);
        ShowApps();
    }

    // MARK: - Its context

    /// <summary>The choices of the Context row (WO-152), in order.</summary>
    private static readonly ModeContext[] ContextChoices = [ModeContext.None, ModeContext.Selection, ModeContext.Clipboard];

    /// <summary>A mode's context's name in the pop-up (WO-152). As macOS' <c>CustomModeText.contextName</c>.</summary>
    private static string ContextName(ModeContext context) => context switch
    {
        ModeContext.Selection => L("选中的文字", "Selected text"),
        ModeContext.Clipboard => L("剪贴板", "Clipboard"),
        _ => L("无", "Nothing"),
    };

    /// <summary>The Context row's help (WO-152, WO-157): where the text goes, and when it's read.</summary>
    private static string ContextHelp =>
        L("选中的文字或剪贴板里的文字会和指令一起发给整理服务商（设置了备用服务商时也发给它），只作参考。它在你开始听写时读取，边说边切换到这个模式时则在那一刻读取；重新整理时不发送。",
          "The selected text or the clipboard's text goes to the clean-up provider (and its backup, when one is set) with the instruction, as reference. It's read as you start dictating, or as you switch to this mode while you speak; a redo sends none.");

    /// <summary>The Context row's pop-up (WO-152), saved as it's chosen; "Nothing" is kept as none, as a mode from before it.</summary>
    private ComboBox ContextBox()
    {
        var box = new ComboBox { MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        foreach (var choice in ContextChoices) box.Items.Add(ContextName(choice));
        box.SelectedIndex = 0;
        if (_settings.CustomModeById(Id)?.Context is { } kept) box.SelectedIndex = Math.Max(0, Array.IndexOf(ContextChoices, kept));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex < 0 || _settings.CustomModeById(Id) is not { } mode) return;
            var chosen = ContextChoices[box.SelectedIndex];
            ModeContext? context = chosen == ModeContext.None ? null : chosen;
            if ((mode.Context ?? ModeContext.None) == chosen) return;
            _settings.UpdateCustomMode(mode with { Context = context });
        };
        return box;
    }

    // MARK: - Its model (WO-171)

    /// <summary>The Model row's help (WO-161).</summary>
    private static string ModelHelp =>
        L("这个模式的请求用的模型。它必须是整理服务商提供的模型。",
          "The model this mode's requests use. It must be one the clean-up provider has.");

    /// <summary>What the mode uses, short, and under it the whole ID, the clean-up's model, or whose model it is when the clean-up's provider is another now (WO-166).</summary>
    private void ShowModel(CustomMode mode)
    {
        var choice = ModeModel.Of(mode, _settings.PolishModel, _settings.PolishProvider);
        _modelName.Text = choice.Value;
        _modelRow.Subtitle = choice.Detail;
        ModePage.Show(_modelNote, choice.Note);
        ToolTipService.SetToolTip(_modelButton, choice.Id);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_modelButton, L("模型", "Model"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_modelButton, choice.Value);
        _sameAsCleanUp.Show(ModeModel.SameAsCleanUp, ModelsPage.ShortName(_settings.PolishModel, _settings.PolishProvider), !choice.Applies);
    }

    /// <summary>The mode's own model while it's the clean-up provider's; "" for none.</summary>
    private string OwnModel() =>
        _settings.CustomModeById(Id) is { } mode ? CustomModes.Model(mode, _settings.PolishProvider) ?? "" : "";

    /// <summary>The picker opens on the models kept for the clean-up's provider, and asks for them when there are none.</summary>
    private async Task OpenPicker()
    {
        var provider = _settings.PolishProvider;
        var known = _window.ModelLists.Of(provider, _settings);
        _picker.SetModels(known, L("正在获取模型…", "Getting the models…"));
        _picker.Open(OwnModel(), provider);
        if (known.Count > 0) return;
        _picker.SetModels(await _window.ModelLists.Load(provider, _settings));
    }

    /// <summary>Keeps the model chosen from the clean-up's provider; null: the clean-up's own.</summary>
    private void Choose(string? model)
    {
        if (_settings.CustomModeById(Id) is not { } mode) return;
        var chosen = CustomModes.Choosing(model, _settings.PolishProvider, mode);
        if (chosen != mode) _settings.UpdateCustomMode(chosen);
    }

    /// <summary>The picker as the pictures show it: in the page, over the model's row and what's above it.</summary>
    private Border SamplePicker()
    {
        var panel = new Border
        {
            Background = Sheet.PanelBrush,
            BorderBrush = Sheet.PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Sheet.PanelRadius),
            Padding = new Thickness(Space.M),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2 * Space.XXXL, 0, 0),
            Child = _picker,
        };
        _picker.SetModels(ModelLists.Sample ?? []);
        _picker.Open(OwnModel(), _settings.PolishProvider);
        return panel;
    }

    /// <summary>A choice over the picker's models ("Same as clean-up"): a tick while it's the choice, its title, and the model it is under it.</summary>
    private sealed class PickerChoice
    {
        private readonly FontIcon _tick = Ui.Icon(Glyphs.CheckMark, IconSize.Regular, Brand.InkBrush);
        private readonly TextBlock _title = Ui.Text("", TextRole.Body);
        private readonly TextBlock _detail = Ui.Text("", TextRole.Caption, Ui.Secondary);

        /// <summary>The button it is.</summary>
        public Button Button { get; }

        public PickerChoice()
        {
            _detail.MaxLines = 1;
            _detail.TextTrimming = TextTrimming.CharacterEllipsis;
            _tick.VerticalAlignment = VerticalAlignment.Center;
            var texts = new StackPanel { Children = { _title, _detail } };
            Grid.SetColumn(texts, 1);
            Button = new Button
            {
                Content = new Grid
                {
                    ColumnSpacing = Space.S,
                    ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
                    Children = { _tick, texts },
                },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
            };
        }

        public void Show(string title, string detail, bool chosen)
        {
            _title.Text = title;
            _detail.Text = detail;
            _tick.Opacity = chosen ? 1 : 0;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Button, $"{title}, {detail}");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(Button, chosen ? L("已选中", "Selected") : "");
        }
    }
}

/// <summary>
/// What a mode's Model row says (WO-171): the model it uses, short, the whole of it or the clean-up's under it, and, when its
/// model is another provider's than the clean-up's now (WO-166), that it runs on the clean-up's. As macOS' <c>ModeModel</c>.
/// </summary>
/// <param name="Id">The mode's own model's ID, or the clean-up's while it has none.</param>
/// <param name="Value">The row's value: "Same as clean-up", or the model's name without its provider.</param>
/// <param name="Detail">The line under it: the clean-up's model, or the whole ID when the value leaves something out.</param>
/// <param name="Note">Why the mode's own model isn't used now; null when it is.</param>
/// <param name="Applies">
/// The mode's own model is the clean-up provider's, so its requests ask for it; otherwise the clean-up's model runs, and the
/// picker ticks "Same as clean-up" (WO-177).
/// </param>
internal sealed record ModeModel(string Id, string Value, string? Detail, string? Note, bool Applies)
{
    public static string SameAsCleanUp => L("与整理相同", "Same as clean-up");

    public static ModeModel Of(CustomMode mode, string cleanUp, ProviderId provider)
    {
        if (CustomModes.KeptModel(mode.Model) is not { } own)
        {
            return new ModeModel(cleanUp, SameAsCleanUp, ModelsPage.ShortName(cleanUp, provider), null, false);
        }
        var value = ModelsPage.ShortName(own, provider);
        if (CustomModes.Model(mode, provider) is not null) return new ModeModel(own, value, value == own ? null : own, null, true);
        var theirs = mode.ModelProvider is { } raw ? ProviderIdExtensions.Parse(raw)?.DisplayName() ?? raw : "";
        var now = provider.DisplayName();
        return new ModeModel(own, value, null,
            L($"{own} 是 {theirs} 的模型。整理现在用 {now}，所以这个模式用整理的模型。",
              $"{own} is {theirs}'s. Clean-up uses {now} now, so this mode uses the clean-up's model."), false);
    }
}
