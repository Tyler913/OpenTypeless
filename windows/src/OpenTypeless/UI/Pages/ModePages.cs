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
/// The page every mode opens, the built-in ones (<see cref="BuiltInPage"/>, WO-194) and the speaker's own
/// (<see cref="ModeEditor"/>), in Keys &amp; modes' place: what the mode does on the left and how it runs on the right
/// (<see cref="ModeColumns"/>), the way back and the mode's name where the title stands (<see cref="ShortcutPage"/>). As
/// macOS' <c>ModePage</c>.
/// </summary>
internal static class ModePage
{
    /// <summary>The names of the page's two sides.</summary>
    public static string Does => L("做什么", "What it does");
    public static string Runs => L("怎么运行", "How it runs");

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

/// <summary>
/// What the mode does, about 60 %, beside how it runs; under <see cref="Sheet.TwoColumnsFrom"/> one under the other, what
/// it does first. Its two children, in that order. As macOS' <c>ModeColumns</c>.
/// </summary>
internal sealed class ModeColumns : Panel
{
    /// <summary>The left side's share of two; the rest is how it runs.</summary>
    private const double DoesShare = 0.58;

    private static (double Does, double Runs, bool Two) Sides(double width)
    {
        if (width < Sheet.TwoColumnsFrom) return (width, width, false);
        var does = Math.Round((width - Sheet.Gutter) * DoesShare);
        return (does, width - Sheet.Gutter - does, true);
    }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        if (Children.Count != 2) return new Windows.Foundation.Size(0, 0);
        var width = double.IsInfinity(availableSize.Width) ? Sheet.ColumnMax : availableSize.Width;
        var (does, runs, two) = Sides(width);
        Children[0].Measure(new Windows.Foundation.Size(does, double.PositiveInfinity));
        Children[1].Measure(new Windows.Foundation.Size(runs, double.PositiveInfinity));
        var first = Children[0].DesiredSize.Height;
        var second = Children[1].DesiredSize.Height;
        return new Windows.Foundation.Size(width, two ? Math.Max(first, second) : first + Space.XL + second);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        if (Children.Count != 2) return finalSize;
        var (does, runs, two) = Sides(finalSize.Width);
        var first = Children[0].DesiredSize.Height;
        Children[0].Arrange(new Windows.Foundation.Rect(0, 0, does, first));
        Children[1].Arrange(two ? new Windows.Foundation.Rect(does + Sheet.Gutter, 0, runs, Children[1].DesiredSize.Height)
                                : new Windows.Foundation.Rect(0, first + Space.XL, runs, Children[1].DesiredSize.Height));
        return finalSize;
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
/// How a built-in mode is used, in one line under its sample (WO-201); everything else about it is in the "?" beside "What it
/// does". As macOS' <c>ModeUse</c>.
/// </summary>
internal sealed class ModeUse : UserControl
{
    private readonly TextBlock _line = Ui.Text("", TextRole.RowTitle, Sheet.PrimaryBrush, wrap: true);

    public ModeUse()
    {
        IsTabStop = false;
        Content = new Grid { Padding = new Thickness(0, Space.M, 0, Space.M), Children = { _line } };
    }

    public void Show(string line)
    {
        if (_line.Text != line) _line.Text = line;
    }
}

/// <summary>
/// A built-in mode's page (WO-194: Dictate, Ask, Edit selection and Translate; the last two were folds under their rows).
/// Drawn once and kept while <see cref="ShortcutPage"/> draws itself again: <see cref="Refresh"/> follows the settings, and the
/// page gives it the key's controls (<see cref="ShowKey"/>), which are its recorders'.
/// </summary>
internal abstract class BuiltInPage : UserControl
{
    protected readonly AppSettings Settings = AppSettings.Shared;
    protected readonly SettingsWindow Window;
    /// <summary>What the mode does, and how it runs.</summary>
    protected readonly CardSection Does = new() { Title = ModePage.Does };
    protected readonly CardSection Runs = new() { Title = ModePage.Runs };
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
        Content = new ModeColumns { Children = { Does, Runs } };
        _model = new CardRow
        {
            // "Clean-up model" in Dictate alone; the others clean nothing up (WO-223).
            Title = mode == HomeMode.Dictate ? L("整理模型", "Clean-up model") : L("模型", "Model"),
            DetailBelow = true,
            Trailing = Sheet.Link(SettingsPage.AI.Title() + " ›",
                                  () => Window.Land(new SettingsAnchor(SettingsPage.AI, ModelsPage.CleanUpTitle, ModelsPage.ModelTitle))),
        };
    }

    /// <summary>The clean-up's model's row, which <see cref="ShowModel"/> fills.</summary>
    protected CardRow ModelRow => _model;

    /// <summary>Shows the clean-up's model; <paramref name="isAsked"/> is false for Dictate while clean-up is off.</summary>
    protected void ShowModel(bool isAsked = true)
    {
        var provider = Settings.PolishProvider;
        _model.Subtitle = isAsked ? $"{ModelsPage.ShortName(Settings.PolishModel, provider)} · {provider.DisplayName()}"
            : L("关闭整理时不使用", "Not used while clean-up is off");
    }

    /// <summary>The page of <paramref name="mode"/>.</summary>
    public static BuiltInPage For(HomeMode mode, SettingsWindow window) => mode switch
    {
        HomeMode.Dictate => new DictatePage(window),
        HomeMode.Ask => new AskPage(window),
        HomeMode.EditSelection => new EditPage(window),
        _ => new TranslatePage(window),
    };

    /// <summary>Follows the settings.</summary>
    public abstract void Refresh();

    /// <summary>Esc stops a trial under way before it goes back; false when there's none.</summary>
    public virtual bool StopTrial() => false;

    /// <summary>The page is left.</summary>
    public virtual void Close() { }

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

    /// <summary>What a landing on <paramref name="row"/> lands on, once the page is laid out: a <see cref="LandingBlock"/> or a <see cref="CardRow"/>.</summary>
    public FrameworkElement? Find(string row) =>
        (FrameworkElement?)PageBase.Descendants<LandingBlock>(this).FirstOrDefault(block => block.Spoken == row)
        ?? PageBase.Descendants<CardRow>(this).FirstOrDefault(card => card.Title == row && card.ActualHeight > 0);

    /// <summary>The switch the mode's row has too.</summary>
    protected static CardRow OnRow(ToggleSwitch toggle) => new() { Title = L("开", "On"), Trailing = toggle };

    /// <summary>The keys that, pressed while the dictation shortcut is held, switch a dictation to the mode.</summary>
    protected static ComboBox ChordBox(Func<TranslationChord> chosen, Action<TranslationChord> choose)
    {
        var chords = TranslationChords.All;
        var box = new ComboBox { Width = ModePage.ShortPickerWidth };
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
/// Dictate: its sample, the strengths and a trial on the left (<see cref="DictateStrength"/>, <see cref="TryIt"/>); on
/// the right its key (the Dictation shortcut's control), the model that cleans up, set on AI providers, and the way to About
/// me and the writing style.
/// </summary>
internal sealed class DictatePage : BuiltInPage
{
    private readonly DictateStrength _strength = new();
    private readonly TryIt _trial;

    public DictatePage(SettingsWindow window) : base(window, HomeMode.Dictate)
    {
        _trial = new TryIt(window);
        Does.Body.Add(_strength.Sample);
        Does.Body.Add(new LandingBlock(_strength, UiLines.StrengthTitle));
        Does.Body.Add(new LandingBlock(_trial, L("在这里试试", "Try it here")));

        Runs.Body.Add(KeyRow(ShortcutPage.DictationKeyHelp));
        Runs.Body.Add(ModelRow);
        var style = Sheet.Link(L("你的偏好和风格", "Your preferences and style") + " ›", () => Window.Navigate(SettingsPage.Style));
        style.HorizontalAlignment = HorizontalAlignment.Left;
        Runs.Body.Add(new Grid { MinHeight = Sheet.RowMinHeight, Children = { style } });
        Refresh();
    }

    public override void Refresh()
    {
        _strength.Refresh();
        ShowModel(isAsked: Settings.PolishStrength != PolishStrength.Off);
    }

    public override bool StopTrial() => _trial.Stop();
}

/// <summary>Ask: its sample and how it's used, and its key, which is its switch too.</summary>
internal sealed class AskPage : BuiltInPage
{
    private readonly ModeUse _use = new();

    public AskPage(SettingsWindow window) : base(window, HomeMode.Ask)
    {
        Does.Help = ShortcutAction.Ask.Subtitle();
        var sample = new FixedModeSample();
        sample.Show(ModeSamples.Ask);
        Does.Body.Add(sample);
        Does.Body.Add(_use);
        Runs.Body.Add(KeyRow());
        Runs.Body.Add(ModelRow);
        Refresh();
    }

    public override void Refresh()
    {
        // With its key while it has one.
        _use.Show(Settings.Shortcut(ShortcutAction.Ask)?.DisplayName is { } key
            ? L($"按住 {key} 说出问题，答案显示在胶囊上方。", $"Hold {key} and ask a question; the answer shows above the capsule.")
            : L("设一个按键，按住它说出问题，答案显示在胶囊上方。", "Set a key, hold it and ask a question; the answer shows above the capsule."));
        ShowModel();
    }
}

/// <summary>
/// Edit selection: its sample and how it's used on the left; its switch, and the key that, pressed while the dictation shortcut is held, makes
/// the recording an instruction for the text selected in the app in front (see <see cref="SelectionCommand"/>), on the right.
/// </summary>
internal sealed class EditPage : BuiltInPage
{
    private readonly ModeUse _use = new();
    private readonly ToggleSwitch _on;
    private readonly ComboBox _chord;
    private readonly CardRow _chordRow;

    public EditPage(SettingsWindow window) : base(window, HomeMode.EditSelection)
    {
        _on = GeneralPage.Toggle(Settings.CommandModeEnabled, on => Settings.CommandModeEnabled = on);
        _chord = ChordBox(() => Settings.CommandChord, chord => Settings.CommandChord = chord);
        _chordRow = ChordRow(_chord);
        Does.Help = L("比如说“正式一点”“翻译成英文”或“修正语法”，松开后选中的文字就会被替换，可以用撤销恢复。问关于它的问题（“这是什么意思”），答案会显示并复制。没有选中文字时什么都不会改；密码框和终端不会被读取。",
                      "Say for example “more formal”, “translate to English” or “fix the grammar”: when you let go, the selection is replaced, and Undo brings it back. Ask about it (“what does this mean”) and the answer is shown and copied. Nothing changes when no text is selected; password fields and terminals are never read.")
            + "\n\n" + L("想问任何问题（选没选中文字都行），用「提问」，它有自己的按键。",
                         "To ask about anything, selected or not, use Ask (its own key).");
        var sample = new FixedModeSample();
        sample.Show(ModeSamples.Edit);
        Does.Body.Add(sample);
        Does.Body.Add(_use);
        Runs.Body.Add(OnRow(_on));
        Runs.Body.Add(_chordRow);
        Runs.Body.Add(ModelRow);
        Refresh();
    }

    public override void Refresh()
    {
        if (_on.IsOn != Settings.CommandModeEnabled) _on.IsOn = Settings.CommandModeEnabled;
        Show(_chord, Settings.CommandChord);
        _chordRow.Subtitle = Settings.CommandChordClashes ? L("和「翻译」的切换键相同，请换一个", "Translate uses this key too — pick another") : null;
        var hold = Settings.Hotkey.DisplayName;
        var key = Settings.CommandChord.Label();
        _use.Show(L($"选中文字，按住 {hold} 再按一下 {key}，说出怎么改。", $"Select text, hold {hold}, press {key}, and say how to change it."));
        ShowModel();
    }
}

/// <summary>
/// Translate: its sample, how it's used and the language translations go into (<see cref="TranslationSection"/>) on the left; its switch and
/// the key pressed with the dictation key on the right.
/// </summary>
internal sealed class TranslatePage : BuiltInPage
{
    private readonly ModeUse _use = new();
    private readonly TranslationSection _languages = new();
    private readonly FixedModeSample _sample = new();
    private readonly ToggleSwitch _on;
    private readonly ComboBox _chord;

    public TranslatePage(SettingsWindow window) : base(window, HomeMode.Translate)
    {
        _on = GeneralPage.Toggle(Settings.TranslationEnabled, on => Settings.TranslationEnabled = on);
        _chord = ChordBox(() => Settings.TranslationChord, chord => Settings.TranslationChord = chord);
        Does.Help = L("说什么语言都可以。只需一次模型请求，和整理一样快；翻译不可用时，会改为插入整理后的原文。",
                      "Speak in any language. It takes one model request, as quick as a clean-up. When the translation can't be used, the cleaned-up original goes in instead.");
        Does.Body.Add(_sample);
        Does.Body.Add(_use);
        foreach (var row in _languages.Rows) Does.Body.Add(row);
        Runs.Body.Add(OnRow(_on));
        Runs.Body.Add(ChordRow(_chord));
        Runs.Body.Add(ModelRow);
        // The page isn't drawn again for a name typed in (it would take the field's focus); the sample follows it.
        Settings.PropertyChanged += OnLanguageTyped;
        Refresh();
    }

    private void OnLanguageTyped(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.TranslationOtherLanguage)) DispatcherQueue.TryEnqueue(ShowSample);
    }

    private void ShowSample() => _sample.Show(ModeSamples.Translation(
        Settings.TranslationLanguage == AppSettings.OtherTranslationLanguage ? Settings.TranslationOtherLanguage : Settings.TranslationLanguage));

    public override void Refresh()
    {
        if (_on.IsOn != Settings.TranslationEnabled) _on.IsOn = Settings.TranslationEnabled;
        Show(_chord, Settings.TranslationChord);
        _languages.Update();
        var hold = Settings.Hotkey.DisplayName;
        var key = Settings.TranslationChord.Label();
        _use.Show(L($"按住 {hold} 再按一下 {key}，然后说话；插入的是翻译。", $"Hold {hold}, press {key}, and speak; the translation goes in."));
        ShowSample();
        ShowModel();
    }

    public override void Close()
    {
        Settings.PropertyChanged -= OnLanguageTyped;
        _languages.Close();
    }
}
