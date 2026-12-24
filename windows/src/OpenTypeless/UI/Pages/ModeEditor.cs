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
/// What a mode of the speaker's own does and where it runs, on the page every mode has (<see cref="ModePage"/>, WO-194;
/// WO-170: it was a fold in a column). On the left its sample (<see cref="FixedModeSample"/>, WO-201), the name, with a counter from 20 / 24, and the instruction in a box 12 lines tall,
/// with a counter from 1,200 / 1,500 and a link to Style's About me (WO-186), and a trial of it (<see cref="TryIt"/>, WO-178); on the right whether it's on, its key (<see cref="ShowKey"/>, the page's own
/// recorder), the apps it runs in (<see cref="ModeApps"/>), its context (WO-152), its model (WO-171), and Delete, which the
/// page's list can undo. Each field is kept by itself as it's typed (<see cref="CustomModes.Edited"/>, WO-177); one that isn't
/// valid says why under it, stays as it was in the mode, and waits as it was typed for the editor to come back to it
/// (<see cref="Drafts"/>): the page's foot says so once as the editor is left. The page has the way back. As macOS'
/// <c>ModeEditor</c>.
/// </summary>
internal sealed class ModeEditor : UserControl
{
    /// <summary>The pictures draw the model's picker in the page (<c>modes-mode-model-picker-en.png</c>): a flyout is a window of its own that no picture holds.</summary>
    internal static bool ShowsPickerInSnapshots { get; set; }

    /// <summary>What was typed in the modes' editors and couldn't be kept (WO-177), for as long as the app runs.</summary>
    internal static ModeDrafts Drafts { get; } = new();

    /// <summary>The instruction box's line: the box's 14 px text, as WinUI sets its lines.</summary>
    private const double InstructionLineDips = 20;
    /// <summary>The instruction box is always this many lines tall, then scrolls, so the page doesn't move under the hands that type in it.</summary>
    private const int InstructionLines = 12;
    /// <summary>The box's height: its lines, its padding (Space.S above and below) and its 1 px edges.</summary>
    private const double InstructionHeight = InstructionLines * InstructionLineDips + 2 * Space.S + 2;
    /// <summary>The name's field: room for <see cref="CustomModes.NameLimit"/> characters.</summary>
    private const double NameWidth = 220;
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
    /// <summary>A trial of the mode, under its instruction (WO-178).</summary>
    private readonly TryIt _trial;
    /// <summary>The top of its page (WO-201): its first complete example, or its last trial, or its starter's sample.</summary>
    private readonly FixedModeSample _sample = new(isOwn: true);
    /// <summary>What the last trial gave while the page is open.</summary>
    private ModeExample? _tried;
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

    /// <summary>The page's title beside the way back (WO-187): the name as it's typed.</summary>
    public string Place => _name.Text.Trim() is { Length: > 0 } typed ? typed : L("新建模式", "New mode");

    public ModeEditor(SettingsWindow window, CustomMode mode, Action delete)
    {
        _window = window;
        Id = mode.Id;
        _keptName = mode.Name;
        _keptInstruction = mode.Instruction;
        IsTabStop = false;

        var draft = Drafts.Of(mode.Id);
        _name = StylePage.SheetBox(new TextBox { Text = draft?.Name ?? mode.Name, Width = NameWidth });
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_name, L("名称", "Name"));
        _nameCount.VerticalAlignment = VerticalAlignment.Center;
        _instruction = new TextBox
        {
            // AcceptsReturn and TextWrapping before Text (WO-131): a TextBox that is single-line when its Text is set keeps
            // only the first line.
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Text = draft?.Instruction ?? mode.Instruction,
            PlaceholderText = L("例如：把我说的话写成一封回复邮件", "For example: turn what I said into a reply email"),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Padding = new Thickness(Space.S),
            Height = InstructionHeight,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(_instruction, ScrollBarVisibility.Auto);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_instruction, L("指令", "Instruction"));
        _name.TextChanged += (_, _) => Save();
        _instruction.TextChanged += (_, _) => Save();

        // What it does.
        var text = new CardSection { Title = ModePage.Does };
        _starterSample = ModeSamples.Starter(mode);
        text.Body.Add(_sample);
        var nameRow = new CardRow
        {
            Title = L("名称", "Name"),
            Trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, Children = { _nameCount, _name } },
        };
        text.Body.Add(new StackPanel { Children = { nameRow, _nameProblem } });
        var head = new Grid
        {
            ColumnSpacing = Sheet.ControlGap,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        head.Children.Add(Ui.Text(L("指令", "Instruction"), TextRole.RowTitle, Sheet.PrimaryBrush));
        Grid.SetColumn(_instructionCount, 1);
        _instructionCount.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(_instructionCount);
        // Who is speaking, which the instruction can call for (WO-186); no taller than the label.
        var aboutMe = AboutMeText.Link(_settings, anchor => _window.Land(anchor));
        aboutMe.MinHeight = 0;
        aboutMe.Height = Space.L + Space.XS;
        Grid.SetColumn(aboutMe, 2);
        head.Children.Add(aboutMe);
        text.Body.Add(new StackPanel
        {
            Spacing = Space.S,
            Padding = new Thickness(0, Space.M, 0, Space.M),
            // WO-137: its edges fade where there's more text past them, as the HUD's long answer and macOS' box do.
            Children = { head, EditorFade.Around(_instruction), _instructionProblem, new ModeExamplesSection(mode.Id) },
        });
        _trial = new TryIt(window, mode.Id);
        _trial.Answered = pair =>
        {
            _tried = pair;
            if (_settings.CustomModeById(Id) is { } now) ShowSample(now);
        };
        text.Body.Add(_trial);

        // How it runs.
        var options = new CardSection { Title = ModePage.Runs };
        _on = GeneralPage.Toggle(mode.IsOn, on => _settings.SetCustomModeOn(Id, on));
        options.Body.Add(new CardRow { Title = L("开", "On"), Trailing = _on });
        _keyRow = new CardRow { Title = L("按键", "Key"), Help = L("按住说话，松开后运行这个模式", "Hold to speak; let go to run the mode") };
        options.Body.Add(new StackPanel { Children = { _keyRow, _keyProblem } });
        _digits = GeneralPage.Toggle(_settings.ModeDigits, on => _settings.ModeDigits = on);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_digits, _digitCard.Title);
        _digitCard.Trailing = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, Children = { _digitKeys, _digits },
        };
        options.Body.Add(_digitCard);
        _addApp = new DropDownButton { Content = L("添加应用", "Add app") };
        _addApp.Flyout = AddAppMenu();
        _appsRow = new CardRow { Title = L("运行于", "Runs in"), DetailBelow = true, Trailing = _addApp };
        options.Body.Add(new StackPanel { Children = { _appsRow, _chips } });
        _context = ContextBox();
        options.Body.Add(new CardRow { Title = L("上下文", "Context"), Help = ContextHelp, Trailing = _context });

        _modelName.MaxWidth = ModelMax;
        _modelName.MaxLines = 1;
        _modelName.TextWrapping = TextWrapping.NoWrap;
        _modelName.TextTrimming = TextTrimming.CharacterEllipsis;
        _modelButton = new DropDownButton { Content = _modelName };
        _modelRow = new CardRow { Title = L("模型", "Model"), Help = ModelHelp, DetailBelow = true, Trailing = _modelButton };
        options.Body.Add(new StackPanel { Children = { _modelRow, _modelNote } });
        var deleteLink = Sheet.Link(L("删除模式", "Delete mode"), delete);
        deleteLink.HorizontalAlignment = HorizontalAlignment.Left;
        options.Body.Add(new Grid { MinHeight = Sheet.RowMinHeight, Children = { deleteLink } });

        _picker = new ModelPicker(_sameAsCleanUp.Button);
        var optionsSide = new Grid { Children = { options } };
        if (UISnapshots.Active && ShowsPickerInSnapshots)
        {
            optionsSide.Children.Add(SamplePicker());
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
        Content = new ModeColumns { Children = { text, optionsSide } };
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
        var context = Math.Max(0, Array.IndexOf(ContextChoices, mode.Context ?? ModeContext.None));
        if (_context.SelectedIndex != context) _context.SelectedIndex = context;
        FollowTexts(mode);
        ShowDigit();
        ShowApps();
        ShowModel(mode);
        ShowSample(mode);
    }

    /// <summary>
    /// The keys that switch a running dictation to this mode (WO-207, <see cref="ModeDigits"/>): the dictation key, or a
    /// combination's modifiers, and the mode's place in the list.
    /// </summary>
    private void ShowDigit()
    {
        if (ModeDigits.DigitFor(Id, _settings.CustomModes) is not { } digit) return;
        var caps = _settings.Hotkey.DigitCaps(digit);
        if (!_digitCaps.SequenceEqual(caps)) _digitKeys.Child = new Chord(_digitCaps = caps);
        _digitCard.Help = DigitHelp(string.Join(" + ", caps));
        if (_digits.IsOn != _settings.ModeDigits) _digits.IsOn = _settings.ModeDigits;
        _digitKeys.Opacity = _settings.ModeDigits ? 1 : 0.5;
    }

    /// <summary>The "While you speak" row's help (WO-207): what the digit does, and whose switch it is. As macOS' <c>CustomModeText.digitHelp</c>.</summary>
    private static string DigitHelp(string keys) =>
        L($"开始说话后按 {keys}：已经说的话也算，整段听写都按这个模式完成。把数字换成 0，就回到普通听写。这个开关对你的所有模式生效；关掉后，数字键仍归前面的应用。",
          $"Start speaking, then press {keys}: what you said already counts, and the whole dictation is finished in this mode. With 0 for the number it's plain dictation again. The switch is for all your modes; off, the numbers stay with the app in front.");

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

    private void ShowSample(CustomMode mode) => _sample.Show(ModeSamples.Own(mode.Examples, _tried, _starterSample));

    /// <summary>Shows the mode's key's controls, and why the key just recorded was refused (null: it wasn't).</summary>
    public void ShowKey(UIElement controls, string? problem)
    {
        _keyRow.Trailing = controls;
        ModePage.Show(_keyProblem, problem);
    }

    /// <summary>Esc stops a trial under way before it goes back; false when there's none.</summary>
    public bool StopTrial() => _trial.Stop();

    // MARK: - What it does

    private void Count()
    {
        _nameCount.Text = ShortcutPage.Counter(TextMetrics.CharacterCount(_name.Text), CustomModes.NameLimit, 20) ?? "";
        _instructionCount.Text = ShortcutPage.Counter(TextMetrics.CharacterCount(_instruction.Text), CustomModes.InstructionLimit, 1_200) ?? "";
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
        _chips.Visibility = apps.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        var (shown, more) = ModeApps.Shown(apps, ModeApps.ShownLimit);
        foreach (var app in shown) _chips.Children.Add(AppChip(app));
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
            CornerRadius = new CornerRadius(Sheet.ControlHeight / 2),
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
                var item = new MenuFlyoutItem { Text = app.Now is { } now ? L($"{app.Name} · 现在是「{now}」", $"{app.Name} · now {now}") : app.Name };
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

    /// <summary>The picker as the pictures show it: in the page, beside its row, over the instruction.</summary>
    private Canvas SamplePicker()
    {
        var panel = new Border
        {
            Background = Sheet.PanelBrush,
            BorderBrush = Sheet.PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Sheet.PanelRadius),
            Padding = new Thickness(Space.M),
            Child = _picker,
        };
        Canvas.SetLeft(panel, -(ModelPicker.PickerWidth + 3 * Space.M));
        Canvas.SetTop(panel, Space.XXXL);
        _picker.SetModels(ModelLists.Sample ?? []);
        _picker.Open(OwnModel(), _settings.PolishProvider);
        return new Canvas { Children = { panel } };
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
