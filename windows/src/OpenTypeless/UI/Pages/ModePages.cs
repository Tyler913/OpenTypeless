// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Input;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The parts every mode's pane has (4.0, WO-216), the built-in ones (<see cref="BuiltInPage"/>) and the speaker's own
/// (<see cref="ModeEditor"/>): its name with its switch, what it's for in a line, its stage (<see cref="TryIt"/>), what belongs
/// to it alone, and how it runs (<see cref="RunsCard"/>). On the right of Modes (<see cref="ShortcutPage"/>), one at a time. As
/// macOS' <c>ModePage</c>.
/// </summary>
internal static class ModePage
{
    /// <summary>The name of the last card.</summary>
    public static string Runs => L("怎么运行", "How it runs");

    /// <summary>The height of the pane's first line, whose name stands on the list's title's.</summary>
    public const double HeadHeight = 36;

    /// <summary>The pane's parts one under the other.</summary>
    public static StackPanel Pane(FrameworkElement head, TextBlock use, params FrameworkElement[] parts)
    {
        use.Margin = new Thickness(0, 0, 0, Space.L);
        var pane = new StackPanel { Children = { head, use } };
        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0) parts[i].Margin = new Thickness(0, 20, 0, 0);
            pane.Children.Add(parts[i]);
        }
        return pane;
    }

    /// <summary>What the mode is for, under its name.</summary>
    public static TextBlock UseLine() => Ui.Text("", TextRole.RowTitle, Sheet.SecondaryBrush, wrap: true);

    /// <summary>The pane's first line: the mode's name, and what acts on the whole mode at its end.</summary>
    public static Grid Head(FrameworkElement name, params FrameworkElement[] end)
    {
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, VerticalAlignment = VerticalAlignment.Center };
        foreach (var control in end)
        {
            if (control is Control shaped) Sheet.Shape(shaped);
            if (control is ToggleSwitch toggle) CardRow.AlignSwitchEdge(toggle);
            controls.Children.Add(control);
        }
        name.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(controls, 1);
        return new Grid
        {
            MinHeight = HeadHeight, ColumnSpacing = Space.M,
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            Children = { name, controls },
        };
    }

    /// <summary>A built-in mode's name, or Keys, with its "?".</summary>
    public static Grid Name(string title, string? help)
    {
        var name = Ui.Text(title, TextRole.Title2, Sheet.PrimaryBrush);
        name.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(name, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        return TextRow.Before(name, help is null ? null : new HelpTip(help, title) { VerticalAlignment = VerticalAlignment.Center }, Space.S);
    }

    /// <summary>The mode's switch beside its name; its track ends where the cards do.</summary>
    public static ToggleSwitch Switch(string mode, bool on, Action<bool> set)
    {
        var toggle = GeneralPage.Toggle(on, set);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle, mode);
        return toggle;
    }

    /// <summary>The width of a pop-up of short choices at a row's end (round 9 §4.0).</summary>
    public const double ShortPickerWidth = 160;

    /// <summary>A line under a row, shown only while it says something.</summary>
    public static TextBlock Note(Brush brush)
    {
        var note = Ui.Text("", TextRole.Detail, brush, wrap: true);
        note.Visibility = Visibility.Collapsed;
        note.Margin = new Thickness(0, 0, 0, Space.S);
        return note;
    }

    /// <summary>Puts <paramref name="text"/> in a <see cref="Note"/>; null hides it.</summary>
    public static void Show(TextBlock note, string? text)
    {
        note.Text = text ?? "";
        note.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// A setting that's set on another page: its value, as a button with a › that opens that page (AI providers' Strength row,
    /// Style's Clean-up strength). <paramref name="place"/> says where, in the tooltip and for Narrator. As macOS'
    /// <c>SetElsewhere</c>.
    /// </summary>
    public static Button SetElsewhere(string title, string value, string place, Action open)
    {
        var text = new TextBlock { Text = value, VerticalAlignment = VerticalAlignment.Center };
        var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Small, Sheet.SecondaryBrush);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        var button = new Button { Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { text, chevron } } };
        button.Click += (_, _) => open();
        ToolTipService.SetToolTip(button, place);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"{title}, {value}");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(button, place);
        return button;
    }
}

/// <summary>Something on a card that's landed on but isn't a <see cref="CardRow"/>: its content over the soft selection.</summary>
internal sealed class LandingBlock : Grid
{
    public LandingHighlight Highlight { get; } = new(new Thickness(-Space.S, 0, -Space.S, 0), Card.Radius);

    /// <summary>Its name: what a landing names, and what Narrator says for one on it.</summary>
    public string Spoken { get; }

    public LandingBlock(UIElement content, string name)
    {
        Spoken = name;
        Children.Add(Highlight.Fill);
        Children.Add(content);
    }
}

/// <summary>
/// A built-in mode's pane (WO-194: Dictate, Ask, Edit selection and Translate). Drawn once and kept while
/// <see cref="ShortcutPage"/> draws itself again: <see cref="Refresh"/> follows the settings, and the page gives it the key's
/// controls (<see cref="ShowKey"/>), which are its recorders'.
/// </summary>
internal abstract class BuiltInPage : UserControl
{
    protected readonly AppSettings Settings = AppSettings.Shared;
    protected readonly SettingsWindow Window;
    protected readonly TryIt Trial;
    protected readonly TextBlock Use = ModePage.UseLine();
    protected readonly RunsCard Runs = new() { Title = ModePage.Runs };
    private readonly CardRow _keyRow = new() { Title = L("按键", "Key") };
    private readonly StackPanel _keyNotes = new();
    /// <summary>The clean-up's model, which answers in every built-in mode (WO-201), and the way to where it's set.</summary>
    private readonly CardRow _model;

    public HomeMode Mode { get; }

    protected BuiltInPage(SettingsWindow window, HomeMode mode)
    {
        Window = window;
        Mode = mode;
        IsTabStop = false;
        Trial = new TryIt(window, mode);
        _model = new CardRow
        {
            // "Clean-up model" in Dictate alone; the others clean nothing up (WO-223).
            Title = mode == HomeMode.Dictate ? L("整理模型", "Clean-up model") : L("模型", "Model"),
            DetailBelow = true,
            Trailing = Sheet.Link(SettingsPage.AI.Title() + " ›",
                                  () => Window.Land(new SettingsAnchor(SettingsPage.AI, ModelsPage.CleanUpTitle, ModelsPage.ModelTitle))),
        };
    }

    /// <summary>Puts the pane together: its name with its "?" and what stands at its end, the line, the stage, and what comes under it.</summary>
    protected void Build(string? help, FrameworkElement? onSwitch, params FrameworkElement[] own) =>
        Content = ModePage.Pane(ModePage.Head(ModePage.Name(Mode.Title(), help), onSwitch is null ? [] : [onSwitch]), Use,
                                [new LandingBlock(Trial, TryIt.Title), .. own, Runs]);

    /// <summary>The clean-up's model's row, which <see cref="ShowModel"/> fills.</summary>
    protected CardRow ModelRow => _model;

    /// <summary>Shows the clean-up's model; <paramref name="isAsked"/> is false for Dictate while clean-up is off.</summary>
    protected void ShowModel(bool isAsked = true)
    {
        var provider = Settings.PolishProvider;
        _model.Subtitle = isAsked ? $"{ModelsPage.ShortName(Settings.PolishModel, provider)} · {provider.DisplayName()}"
            : L("关闭整理时不使用", "Not used while clean-up is off");
    }

    /// <summary>The pane of <paramref name="mode"/>.</summary>
    public static BuiltInPage For(HomeMode mode, SettingsWindow window) => mode switch
    {
        HomeMode.Dictate => new DictatePage(window),
        HomeMode.Ask => new AskPage(window),
        HomeMode.EditSelection => new EditPage(window),
        _ => new TranslatePage(window),
    };

    /// <summary>Follows the settings.</summary>
    public abstract void Refresh();

    /// <summary>Esc stops a trial under way before anything else; false when there's none.</summary>
    public bool StopTrial() => Trial.Stop();

    /// <summary>The pane is left.</summary>
    public virtual void Close() => Trial.Close();

    /// <summary>The key's row, with what's wrong with the key under it, for a mode whose key is set here.</summary>
    protected StackPanel KeyRow(string? help = null)
    {
        _keyRow.Help = help;
        return new StackPanel { Children = { _keyRow, _keyNotes } };
    }

    /// <summary>Shows the key's controls, and under them what's wrong with the key and a quiet caution, a line each (null: nothing).</summary>
    public void ShowKey(UIElement controls, string? caution, params string?[] problems)
    {
        _keyRow.Trailing = controls;
        _keyNotes.Children.Clear();
        void Add(string? text, Brush brush)
        {
            if (text is null) return;
            var note = ModePage.Note(brush);
            ModePage.Show(note, text);
            _keyNotes.Children.Add(note);
        }
        foreach (var problem in problems) Add(problem, Brand.WarningBrush);
        Add(caution, Sheet.SecondaryBrush);
    }

    /// <summary>What a landing on <paramref name="row"/> lands on, once the pane is laid out: a <see cref="LandingBlock"/> or a <see cref="CardRow"/>.</summary>
    public FrameworkElement? Find(string row) =>
        (FrameworkElement?)PageBase.Descendants<LandingBlock>(this).FirstOrDefault(block => block.Spoken == row)
        ?? PageBase.Descendants<CardRow>(this).FirstOrDefault(card => card.Title == row && card.ActualHeight > 0);

    /// <summary>The keys that, pressed while the dictation shortcut is held, switch a dictation to the mode.</summary>
    protected static ComboBox ChordBox(Func<TranslationChord> chosen, Action<TranslationChord> choose)
    {
        var chords = TranslationChords.All;
        var box = new ComboBox { MinWidth = 0 };
        foreach (var option in chords) box.Items.Add(option.Label());
        box.SelectedIndex = Math.Max(0, Array.IndexOf(chords, chosen()));
        box.SelectionChanged += (_, _) =>
        {
            var chord = chords[Math.Max(0, box.SelectedIndex)];
            if (chord != chosen()) choose(chord);
        };
        return box;
    }

    protected static void Show(ComboBox box, TranslationChord chord)
    {
        var index = Math.Max(0, Array.IndexOf(TranslationChords.All, chord));
        if (box.SelectedIndex != index) box.SelectedIndex = index;
    }

    protected static CardRow ChordRow(ComboBox box) => new()
    {
        Title = L("切换键", "Switch key"),
        Help = L("按住听写快捷键时按下它（左右两边都可以）", "Pressed while you hold the dictation shortcut (either side)"),
        DetailBelow = true,
        Trailing = box,
    };
}

/// <summary>
/// Dictate: the stage with what the chosen strength drops and adds, the strengths where a mode of one's own has its instruction
/// (<see cref="DictateStrength"/>), and how it runs: its key (the Dictation shortcut's control), the model that cleans up, set in
/// Settings, and the way to the preferences and the writing style.
/// </summary>
internal sealed class DictatePage : BuiltInPage
{
    private readonly DictateStrength _strength = new();

    public DictatePage(SettingsWindow window) : base(window, HomeMode.Dictate)
    {
        _strength.Changed = ShowSample;
        Trial.KeepRoomFor(PolishStrengths.All.Select(StrengthText.Result));
        var strength = new CardSection { Title = UiLines.StrengthTitle, Help = StrengthText.Help };
        strength.Body.Add(new LandingBlock(_strength, UiLines.StrengthTitle));
        Runs.Add(KeyRow(ShortcutPage.DictationKeyHelp), wide: true);
        Runs.Add(ModelRow, wide: true);
        var style = Sheet.Link(L("你的偏好和风格", "Your preferences and style") + " ›", () => Window.Navigate(SettingsPage.You));
        style.HorizontalAlignment = HorizontalAlignment.Left;
        Runs.Add(new Grid { MinHeight = Sheet.RowMinHeight, Children = { style } }, wide: true);
        Build(null, null, strength);
        Refresh();
    }

    private void ShowSample()
    {
        Trial.ShowSample(new ModeSample(UiLines.StrengthSampleRaw, StrengthText.Result(Settings.PolishStrength)));
        Trial.MarkSample();
    }

    public override void Refresh()
    {
        Use.Text = L($"按住 {Settings.Hotkey.DisplayName} 说话，松开后整理好的文字插入到光标处。",
                     $"Hold {Settings.Hotkey.DisplayName} and speak; let go, and the text goes in at the cursor, cleaned up.");
        _strength.Refresh();
        ShowSample();
        ShowModel(isAsked: Settings.PolishStrength != PolishStrength.Off);
    }
}

/// <summary>Ask: the stage with a question and its answer, what was asked lately (<see cref="AskedLately"/>), and its key, which is its switch too.</summary>
internal sealed class AskPage : BuiltInPage
{
    /// <summary>A question's row, two lines of it.</summary>
    private const double RowHeight = 52;

    private readonly CardSection _asked = new();
    private readonly List<Button> _askedRows = [];
    private readonly CardRow _aboutMe;
    /// <summary>What the card shows now, so it's drawn again only when it changes.</summary>
    private IReadOnlyList<AskedLately.Asked>? _shown;

    /// <summary>The questions the pictures show (<c>modes-ask-&lt;lang&gt;.png</c>), so they don't depend on what History holds; null: History's.</summary>
    internal static IReadOnlyList<(AskedLately.Asked Entry, string Stamp)>? Sample { get; set; }

    public AskPage(SettingsWindow window) : base(window, HomeMode.Ask)
    {
        Trial.ShowSample(ModeSamples.AskNext, after: ModeSamples.Ask);
        _asked.Accessory = History();
        _aboutMe = new CardRow { Title = AboutMeText.Heading, Help = AboutMeText.Caption };
        Runs.Add(KeyRow(), wide: true);
        Runs.Add(ModelRow, wide: true);
        Runs.Add(_aboutMe, wide: true);
        var selected = Ui.Text(L("有选中就一起问", "Goes with the question"), TextRole.Detail, Sheet.SecondaryBrush);
        Runs.Add(new CardRow
        {
            Title = L("选中的文字", "Selected text"),
            Help = L("提问时如果选中了文字，问题就是关于它的；选中的文字会一起发给整理服务商，不会被替换。",
                     "When some text is selected as you ask, the question is about it: it goes to the clean-up provider with the question, and is never replaced."),
            Trailing = selected,
        }, wide: true);
        Build(ShortcutAction.Ask.Subtitle(), null, _asked);
        Refresh();
        HistoryStore.Shared.Changed += ShowAsked;
    }

    private Button History()
    {
        var link = Sheet.Link(SettingsPage.History.Title() + " ›", () => Window.Navigate(SettingsPage.History));
        link.MinHeight = 0;
        link.Height = 20;
        return link;
    }

    public override void Refresh()
    {
        // With its key while it has one.
        Use.Text = Settings.Shortcut(ShortcutAction.Ask)?.DisplayName is { } key
            ? L($"按住 {key} 说出问题，答案显示在胶囊上方。可以接着追问。", $"Hold {key} and ask; the answer shows above the capsule. You can follow up.")
            : L("设一个按键，按住它说出问题，答案显示在胶囊上方。", "Set a key, hold it and ask a question; the answer shows above the capsule.");
        ShowModel();
        var about = Settings.AboutMe;
        var who = string.Join(" · ", new[] { about.Name, about.Work }.Where(text => text.Length > 0));
        var link = Sheet.Link("", () => Window.Land(AboutMeText.Anchor));
        // As much of it as there's room for in half a card.
        var value = TrimAudit.Expected((TextBlock)link.Content);
        value.Text = (who.Length > 0 ? who : about.Signs ? L("已填写", "Filled in") : L("填写你的名字", "Add your name")) + " ›";
        value.MaxLines = 1;
        value.MaxWidth = 160;
        value.TextTrimming = TextTrimming.CharacterEllipsis;
        if (who.Length > 0) ToolTipService.SetToolTip(link, who);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(link, AboutMeText.Heading);
        _aboutMe.Trailing = link;
        ShowAsked();
    }

    private void ShowAsked()
    {
        var entries = UISnapshots.Active ? Sample?.Select(sample => sample.Entry).ToList() ?? []
            : AskedLately.Questions(HistoryStore.Shared.Records.Select(record =>
                new AskedLately.Candidate(record.Id, record.Status.PruningKind(), record.Kind, record.RawText, record.Answer, record.Date)),
                isKept: Settings.HistoryRetention != HistoryRetention.None);
        if (_shown is { } shown && shown.SequenceEqual(entries)) return;
        _shown = entries;
        _asked.Title = entries.Count > 0 ? L("最近问过", "Asked lately") : L("可以这样问", "What to ask");
        foreach (var row in _askedRows) _asked.Body.Remove(row);
        _askedRows.Clear();
        for (var i = 0; i < entries.Count; i++) _askedRows.Add(Question(entries[i], Stamp(entries[i], i)));
        if (entries.Count == 0) _askedRows.AddRange(AskedLately.Examples.Select(Example));
        foreach (var row in _askedRows) _asked.Body.Add(row);
    }

    private static string Stamp(AskedLately.Asked entry, int index) =>
        UISnapshots.Active ? Sample![index].Stamp : PopoverWindow.Stamp(entry.Date);

    /// <summary>A question and its answer, a line each; a press opens it in History.</summary>
    private Button Question(AskedLately.Asked entry, string stamp)
    {
        var question = OneLine(entry.Question, TextRole.Body, Sheet.PrimaryBrush);
        var answer = OneLine(entry.Answer, TextRole.Detail, Sheet.SecondaryBrush);
        var when = Ui.Text(stamp, TextRole.Detail, Sheet.SecondaryBrush);
        when.Margin = new Thickness(0, 2, 0, 0);
        Grid.SetColumn(when, 1);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { question, answer } };
        var row = Row(new Grid
        {
            ColumnSpacing = Space.M,
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            Children = { texts, when },
        }, RowHeight, () =>
        {
            Window.Navigate(SettingsPage.History);
            Window.ShowInHistory(entry.Id);
        });
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(row, $"{entry.Question}, {stamp}");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(row, entry.Answer);
        return row;
    }

    /// <summary>Something to ask, before the first question: a press puts it in the stage's field.</summary>
    private Button Example(string question)
    {
        var text = Ui.Text(question, TextRole.RowTitle, Sheet.PrimaryBrush, wrap: true);
        text.VerticalAlignment = VerticalAlignment.Center;
        var row = Row(text, Sheet.RowMinHeight, () => Trial.Fill(question));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(row, question);
        return row;
    }

    private static TextBlock OneLine(string text, TextRole role, Brush brush)
    {
        var block = TrimAudit.Expected(Ui.Text(text, role, brush));
        block.MaxLines = 1;
        block.TextTrimming = TextTrimming.CharacterEllipsis;
        return block;
    }

    /// <summary>A row of the card that's a button; its fill under the pointer reaches past the row's ends, as a landing's does.</summary>
    private static Button Row(UIElement content, double height, Action click)
    {
        var button = new Button
        {
            Content = content,
            MinHeight = height,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Margin = new Thickness(-Space.S, 0, -Space.S, 0),
            Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
        };
        button.Click += (_, _) => click();
        return button;
    }

    public override void Close()
    {
        base.Close();
        HistoryStore.Shared.Changed -= ShowAsked;
    }
}

/// <summary>
/// Edit selection: the stage with a text selected and how to change it, its switch, and the key that, pressed while the dictation
/// shortcut is held, makes the recording an instruction for the text selected in the app in front (see <see cref="SelectionCommand"/>).
/// </summary>
internal sealed class EditPage : BuiltInPage
{
    private readonly ToggleSwitch _on;
    private readonly ComboBox _chord;
    private readonly CardRow _chordRow;

    public EditPage(SettingsWindow window) : base(window, HomeMode.EditSelection)
    {
        _on = ModePage.Switch(Mode.Title(), Settings.CommandModeEnabled, on => Settings.CommandModeEnabled = on);
        _chord = ChordBox(() => Settings.CommandChord, chord => Settings.CommandChord = chord);
        _chordRow = ChordRow(_chord);
        Trial.ShowSample(ModeSamples.Edit);
        Runs.Add(_chordRow, wide: true);
        Runs.Add(ModelRow, wide: true);
        Build(L("比如说“正式一点”“翻译成英文”或“修正语法”，松开后选中的文字就会被替换，可以用撤销恢复。问关于它的问题（“这是什么意思”），答案会显示并复制。没有选中文字时什么都不会改；密码框和终端不会被读取。",
                "Say for example “more formal”, “translate to English” or “fix the grammar”: when you let go, the selection is replaced, and Undo brings it back. Ask about it (“what does this mean”) and the answer is shown and copied. Nothing changes when no text is selected; password fields and terminals are never read.")
              + "\n\n" + L("想问任何问题（选没选中文字都行），用「提问」，它有自己的按键。",
                           "To ask about anything, selected or not, use Ask (its own key)."), _on);
        Refresh();
    }

    public override void Refresh()
    {
        if (_on.IsOn != Settings.CommandModeEnabled) _on.IsOn = Settings.CommandModeEnabled;
        Show(_chord, Settings.CommandChord);
        _chordRow.Subtitle = Settings.CommandChordClashes ? L("和「翻译」的切换键相同，请换一个", "Translate uses this key too — pick another") : null;
        var hold = Settings.Hotkey.DisplayName;
        var key = Settings.CommandChord.Label();
        Use.Text = L($"选中文字，按住 {hold} 再按一下 {key}，说出怎么改。", $"Select text, hold {hold}, press {key}, and say how to change it.");
        ShowModel();
    }
}

/// <summary>
/// Translate: the stage with a sentence and its translation, its switch, and how it runs: the language translations go into
/// (<see cref="TranslationSection"/>) first, then the key pressed with the dictation key.
/// </summary>
internal sealed class TranslatePage : BuiltInPage
{
    private readonly TranslationSection _languages = new();
    private readonly ToggleSwitch _on;
    private readonly ComboBox _chord;

    public TranslatePage(SettingsWindow window) : base(window, HomeMode.Translate)
    {
        _on = ModePage.Switch(Mode.Title(), Settings.TranslationEnabled, on => Settings.TranslationEnabled = on);
        _chord = ChordBox(() => Settings.TranslationChord, chord => Settings.TranslationChord = chord);
        foreach (var row in _languages.Rows) Runs.Add(row, wide: true);
        Runs.Add(ChordRow(_chord), wide: true);
        Runs.Add(ModelRow, wide: true);
        Build(L("说什么语言都可以。只需一次模型请求，和整理一样快；翻译不可用时，会改为插入整理后的原文。",
                "Speak in any language. It takes one model request, as quick as a clean-up. When the translation can't be used, the cleaned-up original goes in instead."),
              _on);
        // The page isn't drawn again for a name typed in (it would take the field's focus); the sample follows it.
        Settings.PropertyChanged += OnLanguageTyped;
        Refresh();
    }

    private void OnLanguageTyped(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.TranslationOtherLanguage)) DispatcherQueue.TryEnqueue(ShowSample);
    }

    private void ShowSample() => Trial.ShowSample(ModeSamples.Translation(
        Settings.TranslationLanguage == AppSettings.OtherTranslationLanguage ? Settings.TranslationOtherLanguage : Settings.TranslationLanguage));

    public override void Refresh()
    {
        if (_on.IsOn != Settings.TranslationEnabled) _on.IsOn = Settings.TranslationEnabled;
        Show(_chord, Settings.TranslationChord);
        _languages.Update();
        var hold = Settings.Hotkey.DisplayName;
        var key = Settings.TranslationChord.Label();
        Use.Text = L($"按住 {hold} 再按一下 {key}，然后说话；插入的是翻译。", $"Hold {hold}, press {key}, and speak; the translation goes in.");
        ShowSample();
        ShowModel();
    }

    public override void Close()
    {
        base.Close();
        Settings.PropertyChanged -= OnLanguageTyped;
        _languages.Close();
    }
}
