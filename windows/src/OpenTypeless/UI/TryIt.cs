// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using OpenTypeless.Input;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// The stage of a mode's page, which is also where it's tried (WO-178; 4.0, WO-216: all five kinds). It opens on the mode's
/// sample, what's said in a field to change in place; "Try it" runs that text as the mode would take it
/// (<see cref="SessionController.Try"/>), and what comes back takes the sample's place, with the model that answered, how long it
/// took and what it cost, Copy, and for a mode of the speaker's own "Use as example" (WO-195). Edit selection has the text
/// selected in a small field over what's said. Dictate marks what clean-up changed: struck on the left, underlined on the right.
/// Nothing is sent before the button is pressed, and nothing runs again by itself: a result made before the text, the
/// instruction, the strength or a rule changed is grey and says so. While it runs Esc stops it (<see cref="Stop"/>, which the
/// page asks first), as leaving the page does. As macOS' <c>TryIt</c>.
/// </summary>
internal sealed class TryIt : UserControl
{
    /// <summary>
    /// What the pictures show as the result of a trial (<c>modes-try-&lt;lang&gt;.png</c>, <c>modes-dictate-&lt;lang&gt;.png</c>):
    /// no request is made for them.
    /// </summary>
    internal static (string Text, TrialOutcome.Answered Answer, ModeContext Context)? Sample { get; set; }

    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SettingsWindow _window;
    private readonly HomeMode? _builtIn;
    /// <summary>The mode of the speaker's own tried; null: a built-in one, <see cref="_builtIn"/>.</summary>
    private readonly string? _modeId;
    private readonly TextBox _said;
    /// <summary>Edit selection's selected text; null for the others.</summary>
    private readonly TextBox? _selected;
    private readonly TextBlock _got = Stage.Text("");
    /// <summary>What each of the samples would take in their place, unseen, so the stage keeps its height as Dictate's strength changes (WO-180).</summary>
    private readonly Grid _room = new() { Opacity = 0, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    /// <summary>What's said with what clean-up dropped struck through, over the field until it's typed in (Dictate).</summary>
    private readonly TextBlock _marks = Ui.Text("", TextRole.Reading, Sheet.SecondaryBrush, wrap: true);
    /// <summary>The text those marks are on; null: none.</summary>
    private string? _marked;
    private readonly Stage _stage;
    private readonly Button _button;
    /// <summary>"Groq has no API key yet ›", where the hint stands.</summary>
    private Button? _keyLink;
    private ProviderId? _keyOf;
    /// <summary>"Use your last dictation", where the hint stands while there's nothing in the field.</summary>
    private Button? _last;
    /// <summary>"Change a few words", where the hint stands while the button stands alone (<see cref="Compact"/>).</summary>
    private Button? _open;
    /// <summary>It was pressed: the field shows before anything was tried.</summary>
    private bool _opened;
    /// <summary>
    /// 4.6: <see cref="Compact"/>, links on the line under the pane's description in place of the stage (the button alone in a
    /// row of its own floated). Pulled up into the description's bottom margin.
    /// </summary>
    private readonly StackPanel _compactLine = new() { Orientation = Orientation.Horizontal, Spacing = Space.L, Margin = new Thickness(0, -Space.L, 0, 0) };
    private readonly Button _compactTry;
    private Button? _compactOpen;
    private Button? _compactKey;
    private ProviderId? _compactKeyOf;

    /// <summary>The trial under way.</summary>
    private CancellationTokenSource? _running;
    /// <summary>What stands in what you get: a sample or a result, the text it was made from, what it was made with
    /// (<see cref="Recipe"/>; null for a sample and in the pictures, where it's never out of date) and its line.</summary>
    private (string Said, string? Selected, string[]? Recipe, string Line)? _shown;
    /// <summary>The question before the one in the field, and its answer (Ask): the sample's, until another question is put in alone (<see cref="Fill"/>).</summary>
    private ModeSample? _earlier;
    /// <summary>The sample the page opened on, or was given last.</summary>
    private ModeSample? _sample;
    private bool _isResult;
    /// <summary>A text was put in the field to try (<see cref="Fill"/>): no sample takes its place.</summary>
    private bool _filled;
    private bool _isReady = true;
    /// <summary>The result's text as it came back, for Copy.</summary>
    private string _answer = "";
    /// <summary>"Use as example" (WO-195), for a mode; its tooltip is its holder's, which has one while the link is off.</summary>
    private readonly Button? _use;
    private readonly Border _useHolder = new() { Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent) };

    /// <param name="builtIn">The built-in mode it's for; null with <paramref name="modeId"/>.</param>
    /// <param name="modeId">The mode of the speaker's own it's for.</param>
    public TryIt(SettingsWindow window, HomeMode? builtIn, string? modeId = null)
    {
        _window = window;
        _builtIn = builtIn;
        _modeId = modeId;
        IsTabStop = false;

        _said = Stage.Field("", Title);
        // 4.5: the fill 4 under the label, not over it; the marks on the field's text.
        _said.Margin = new Thickness(-Space.S, 0, -Space.S, 0);
        _marks.Margin = new Thickness(0, Space.S, 0, Space.S);
        _said.TextChanged += (_, _) => OnTextChanged(_said);
        _marks.IsHitTestVisible = false;
        // Cut where the field starts to scroll, so the stage keeps its height as the field is typed in.
        _marks.MaxHeight = _said.MaxHeight - 2 * Space.S;
        _marks.Visibility = Visibility.Collapsed;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(_marks, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        _said.GotFocus += (_, _) => ShowMarks();
        _said.LostFocus += (_, _) => ShowMarks();
        FrameworkElement said = new Grid { Children = { _said, _marks } };
        if (builtIn == HomeMode.EditSelection)
        {
            _selected = Stage.Field("", L("选中的文字", "Selected text"));
            _selected.MinHeight = 20 + 2 * Space.S;
            _selected.Margin = new Thickness(-Space.S, 0, -Space.S, 0);
            _selected.TextChanged += (_, _) => OnTextChanged(_selected);
            // Over the soft selection, as it looks in the app in front.
            var fill = new Border { CornerRadius = new CornerRadius(Space.XS), Margin = new Thickness(-Space.XS, 0, -Space.XS, 0), IsHitTestVisible = false };
            fill.Loaded += (_, _) => fill.Background = Brand.SelectionBrush(Brand.ThemeOf(fill));
            fill.ActualThemeChanged += (_, _) => fill.Background = Brand.SelectionBrush(Brand.ThemeOf(fill));
            said = new StackPanel { Spacing = Space.M, Children = { new Grid { Children = { fill, _selected } }, said } };
        }

        var copy = CopyLink();
        var actions = new List<FrameworkElement>();
        if (modeId is not null)
        {
            _use = Sheet.Link(L("用作示例", "Use as example"), () => ModeExamplesSection.Use(Example, modeId));
            _useHolder.Child = _use;
            actions.Add(_useHolder);
        }
        actions.Add(copy);
        _button = Stage.InkButton(L("试一下", "Try it"), () =>
        {
            if (!Stop()) _ = Start();
        });
        var help = L("按下按钮才会发送。结果不会插入，也不会存进历史记录，点「复制」才会复制；费用计入本月花费。",
                     "Nothing is sent until you press the button. The result isn't inserted or kept in History, and it's copied only when you press Copy; its cost counts in the month's spend.");
        ToolTipService.SetToolTip(_button, help);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_button, help);
        _compactTry = Sheet.Link(L("试一下", "Try it"), () => _ = Start());
        ToolTipService.SetToolTip(_compactTry, help);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_compactTry, help);
        // 4.4: no panel of its own on a mode's page; what's said over what's written, close, as a block of the page. 4.5: the
        // button under what's written, and in from the column's sides as the sections' rows are.
        _stage = new Stage(said, new Grid { Children = { _room, Stage.Bounded(_got) } }, framed: false, button: _button, actions: actions,
                           footLast: true)
        {
            Margin = new Thickness(Sheet.PanelInset, 0, Sheet.PanelInset, 0),
        };
        if (builtIn == HomeMode.EditSelection) _stage.SaidTitle = Stage.SelectedLabel;
        if (builtIn == HomeMode.Ask)
        {
            _stage.SaidTitle = L("问题", "What you ask");
            _stage.GotTitle = L("回答", "Answer");
        }
        if (Content is null) Content = _stage;
        if (UISnapshots.Active && Sample is { } made)
        {
            _said.Text = made.Text;
            ShowAnswer(made.Answer, made.Text, null, null, made.Context);
            if (builtIn == HomeMode.Dictate) Mark(CleanupDiff.Diff(made.Text, made.Answer.Text, ignoringCase: true), made.Text);
        }
        Update();

        Loaded += (_, _) =>
        {
            // WinUI can raise Loaded after Unloaded when a pane is put in and taken out quickly; a closed trial stays deaf.
            if (_closed) return;
            _settings.PropertyChanged -= OnSettingsChanged;
            _settings.PropertyChanged += OnSettingsChanged;
            Update();
        };
        Unloaded += (_, _) =>
        {
            _settings.PropertyChanged -= OnSettingsChanged;
            Stop();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Escape && Stop()) e.Handled = true;
        };
    }

    public static string Title => L("试用", "Try it out");

    private bool _closed;

    /// <summary>
    /// Its pane is left: it stops listening to the settings for good. Unloaded alone can't be trusted with that, since a
    /// late Loaded would put the subscription back, and the settings would then keep the trial, and what it reaches, alive.
    /// </summary>
    public void Close()
    {
        _closed = true;
        _settings.PropertyChanged -= OnSettingsChanged;
        Stop();
    }

    // MARK: The sample

    /// <summary>
    /// What stands there before a trial (<see cref="ModeSamples"/>): it follows the mode, but not over a result or a text that's
    /// been typed. Null, for a mode with nothing to show yet: the last dictation as it was said, and where its result will be.
    /// <paramref name="after"/>: the question before it (Ask), and its answer.
    /// </summary>
    public void ShowSample(ModeSample? sample, ModeSample? after = null)
    {
        if (_isResult || _filled || _running is not null) return;
        if (_sample is null && after is not null)
        {
            _earlier = after;
            _stage.Earlier = (after.Said, after.Got);
        }
        // The first one: the page opens on it.
        var untouched = _sample is null ? _said.Text.Length == 0 : Said == _sample.Said && (_selected is null || Lines(_selected) == _sample.Selected);
        if (_sample == sample && _sample is not null) return;
        if (!untouched && _shown is not null) return;
        _sample = sample ?? new ModeSample(FirstText(), "");
        _shown = (_sample.Said, _sample.Selected, null, "");
        if (_selected is not null) _selected.Text = _sample.Selected ?? "";
        _said.Text = _sample.Said;
        _got.Inlines.Clear();
        _got.Text = _sample.Got.Length > 0 ? _sample.Got : NothingYet;
        _answer = _sample.Got;
        // A trial that failed was of the text that's gone.
        _stage.State = StageState.Sample;
        ClearMarks();
        Update();
    }

    /// <summary>Marks what the sample drops and adds (Dictate): the words struck on the left, underlined on the right.</summary>
    public void MarkSample()
    {
        if (_isResult || _running is not null || _sample is not { } sample || Said != sample.Said) return;
        Mark(CleanupDiff.Diff(sample.Said, sample.Got, ignoringCase: true), sample.Said);
    }

    /// <summary>Texts that will stand in what you get as something is chosen on the page: the stage is as tall as the tallest from the start.</summary>
    public void KeepRoomFor(IEnumerable<string> texts)
    {
        _room.Children.Clear();
        foreach (var text in texts)
        {
            var block = Ui.Text(text, TextRole.Stage, wrap: true);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(block, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            _room.Children.Add(block);
        }
        _room.Visibility = _room.Children.Count > 0 && !_isResult ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string NothingYet => L("试用后，结果显示在这里。", "The result shows here.");

    /// <summary>
    /// Puts <paramref name="question"/> in the field alone, to try (Ask's examples, the last dictation), and the keyboard in it: no
    /// question before it, no sample's result.
    /// </summary>
    public void Fill(string question)
    {
        Stop();
        _earlier = null;
        _stage.Earlier = null;
        _isResult = false;
        _filled = true;
        _sample = new ModeSample(question, "", _selected is { } box ? Lines(box) : null);
        _shown = (question, _sample.Selected, null, "");
        _answer = "";
        _got.Inlines.Clear();
        _got.Text = NothingYet;
        ClearMarks();
        _stage.Note = null;
        _stage.State = StageState.Sample;
        _said.Text = question;
        _said.Focus(FocusState.Programmatic);
        _said.SelectionStart = question.Length;
    }

    /// <summary>The newest dictation as it was said, or the page's own sentence. The pictures don't depend on what History holds.</summary>
    private static string FirstText() => UISnapshots.Active ? UiLines.TrialSampleRaw : LastDictation ?? UiLines.TrialSampleRaw;

    private static string? LastDictation => TrySample.Text(Candidates, "") is { Length: > 0 } last ? last : null;

    /// <summary>What went in for it, which is what one would select and change (Edit selection).</summary>
    private static string? LastInsertion => TrySample.Selection(Candidates, "") is { Length: > 0 } last ? last : null;

    private static IEnumerable<TrySample.Candidate> Candidates =>
        HistoryStore.Shared.Records.Select(r => new TrySample.Candidate(r.Status.PruningKind(), r.Kind, r.RawText, r.OutputText));

    // MARK: What clean-up changed

    /// <summary>What's dropped struck on the left and what's added underlined on the right; nothing changed, or null (too long to compare), marks nothing.</summary>
    private void Mark(List<CleanupDiff.Segment>? segments, string said)
    {
        ClearMarks();
        if (segments is null || !CleanupDiff.HasChanges(segments)) return;
        foreach (var (part, isStruck) in CleanupDiff.StruckRuns(said, _answer))
        {
            var run = new Run { Text = part };
            if (isStruck) run.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough;
            _marks.Inlines.Add(run);
        }
        // Drawn over the words, not read: Narrator reads the field.
        _marked = said;
        var got = new List<Run>();
        foreach (var segment in segments)
        {
            if (segment.Kind == CleanupDiff.Kind.Removed) continue;
            if (segment.Kind != CleanupDiff.Kind.Added)
            {
                got.Add(new Run { Text = segment.Text });
                continue;
            }
            // The words, not the space beside them.
            var (lead, body, trail) = CleanupDiff.StrikeParts(segment.Text);
            got.Add(new Run { Text = lead });
            got.Add(new Run { Text = body, TextDecorations = Windows.UI.Text.TextDecorations.Underline });
            got.Add(new Run { Text = trail });
        }
        // The segments are the text cut up; were one ever not, it stands as it came.
        if (string.Concat(got.Select(run => run.Text)) == _answer)
        {
            _got.Inlines.Clear();
            foreach (var run in got) _got.Inlines.Add(run);
        }
        ShowMarks();
    }

    private void ClearMarks()
    {
        _marked = null;
        _marks.Inlines.Clear();
        ShowMarks();
    }

    /// <summary>The marks stand over the field while it's not typed in and still says what they're on; the field takes the click all the same.</summary>
    private void ShowMarks()
    {
        var shows = _marked is { } marked && Said == marked && _said.FocusState == FocusState.Unfocused;
        _marks.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
        _said.Opacity = shows ? 0 : 1;
    }

    // MARK: Its state

    /// <summary>Copy, a quiet link that says "Copied" for a moment; as wide as the longer of the two, so nothing beside it moves.</summary>
    private Button CopyLink()
    {
        var idle = Ui.Text(L("复制", "Copy"), TextRole.Detail, Sheet.SecondaryBrush);
        var done = Ui.Text(L("已复制", "Copied"), TextRole.Detail, Sheet.SecondaryBrush);
        idle.HorizontalAlignment = done.HorizontalAlignment = HorizontalAlignment.Right;
        done.Opacity = 0;
        var link = Sheet.Link("", () => { });
        link.Content = new Grid { Children = { idle, done } };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(link, idle.Text);
        void Say(bool copied)
        {
            idle.Opacity = copied ? 0 : 1;
            done.Opacity = copied ? 1 : 0;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(link, copied ? done.Text : idle.Text);
        }
        link.Click += async (_, _) =>
        {
            TextInserter.CopyToClipboard(_answer);
            Say(true);
            await Task.Delay(Motion.Feedback);
            Say(false);
        };
        return link;
    }

    /// <summary>False while the page shows something that isn't kept, such as an instruction that's too long.</summary>
    public bool IsReady
    {
        set
        {
            if (_isReady == value) return;
            _isReady = value;
            Update();
        }
    }

    private static string Lines(TextBox box) => box.Text.Replace("\r\n", "\n").Replace('\r', '\n');

    private string Said => Lines(_said);

    /// <summary>The last result as an example: what was said, and what came out.</summary>
    private ModeExample Example => new(_shown?.Said ?? Said, _answer);

    private CustomMode? Mode => _modeId is { } id ? _settings.CustomModeById(id) : null;

    /// <summary>What the text is run as now; null when it can't be: a mode that's gone, nothing selected, a language with no name.</summary>
    private SessionController.TrialKind? Kind => _builtIn switch
    {
        HomeMode.Dictate => new SessionController.TrialKind.CleanUp(),
        HomeMode.Ask => new SessionController.TrialKind.Question(_earlier is { } before ? [new AskTurn(before.Said, before.Got)] : null),
        HomeMode.EditSelection => _selected is { } box && Lines(box).Trim() is { Length: > 0 } text ? new SessionController.TrialKind.Edit(text) : null,
        HomeMode.Translate => _settings.ChosenTranslationTarget is { } target ? new SessionController.TrialKind.Translation(target) : null,
        _ => Mode is { } mode ? new SessionController.TrialKind.Own(mode) : null,
    };

    /// <summary>Whether there's a request to make at all: with the clean-up off the text goes in as it was said.</summary>
    private bool Asks => _builtIn != HomeMode.Dictate || _settings.PolishStrength != PolishStrength.Off;

    private bool LacksKey => !UISnapshots.Active && Asks && (_settings.PolishEndpoint is null || !_settings.IsConfigured(_settings.PolishProvider));

    private bool CanRun => _isReady && !LacksKey && !string.IsNullOrWhiteSpace(_said.Text) && Kind is not null;

    /// <summary>What the result depends on that can change on the page. Kept in memory only.</summary>
    private string[] Recipe()
    {
        var dictation = _settings.GlobalDictationSettings;
        var mode = Mode;
        var model = (mode is null ? null : CustomModes.Model(mode, _settings.PolishProvider)) ?? _settings.PolishModel;
        var about = _settings.AboutMe;
        string[] request = [Said, _settings.PolishProvider.RawValue(), model, dictation.Language];
        if (mode is not null)
        {
            return [.. request, mode.Instruction, about.Name, about.SignOff, about.Work,
                    .. ModeExamples.Sent(mode.Examples).SelectMany(pair => new[] { pair.Said, pair.Wanted })];
        }
        return _builtIn switch
        {
            HomeMode.Ask => [.. request, _earlier?.Said ?? "", dictation.ExtraInstructions, about.Name, about.SignOff, about.Work],
            HomeMode.EditSelection => [.. request, dictation.ExtraInstructions, _selected is { } box ? Lines(box) : ""],
            HomeMode.Translate => [.. request, dictation.ExtraInstructions, _settings.ChosenTranslationTarget?.Id ?? ""],
            _ => [.. request, dictation.EffectiveStrength.ToString(), dictation.ExtraInstructions],
        };
    }

    private void OnTextChanged(TextBox box)
    {
        var cut = TrySample.Cut(box.Text);
        if (cut.Length != box.Text.Length)
        {
            // Raises this again, with the text cut.
            box.Text = cut;
            box.SelectionStart = cut.Length;
            return;
        }
        ShowMarks();
        Update();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e) => DispatcherQueue.TryEnqueue(Update);

    /// <summary>
    /// 4.5: before anything is tried the page shows the button alone, no sample sentence (the demo is the onboarding's and
    /// History's); what's said and what's written appear with a trial, a text put in, or "Change a few words".
    /// </summary>
    private bool Compact => !_opened && !_isResult && !_filled && _running is null && _stage.State != StageState.Error
                            && _sample is { } sample && Said == sample.Said;

    /// <summary>What stands where the hint does: why it can't run, a text to start from, or nothing but the hint.</summary>
    private Button? InsteadOfHint()
    {
        if (LacksKey)
        {
            var provider = _settings.PolishProvider;
            if (_keyLink is null || _keyOf != provider)
            {
                _keyOf = provider;
                _keyLink = KeyLink(provider);
            }
            return _keyLink;
        }
        if (Compact)
        {
            _open ??= Sheet.Link(L("改几个字再试", "Change a few words"), () =>
            {
                _opened = true;
                Update();
                _said.Focus(FocusState.Programmatic);
            });
            _open.HorizontalAlignment = HorizontalAlignment.Left;
            return _open;
        }
        // Said to be written down, so not to Ask; Edit selection takes it as the text selected.
        var edits = _selected is not null;
        if (_builtIn == HomeMode.Ask || UISnapshots.Active || !string.IsNullOrWhiteSpace((_selected ?? _said).Text)
            || (edits ? LastInsertion : LastDictation) is null) return null;
        if (_last is null)
        {
            _last = Sheet.Link(L("用上一次听写", "Use last dictation"), () =>
            {
                if (_selected is { } box) box.Text = LastInsertion ?? "";
                else if (LastDictation is { } text) Fill(text);
            });
            _last.HorizontalAlignment = HorizontalAlignment.Left;
        }
        return _last;
    }

    /// <summary>"Groq has no API key yet ›", which opens the provider's card.</summary>
    private Button KeyLink(ProviderId provider)
    {
        var name = provider.DisplayName();
        var link = Sheet.Link(L($"{name} 还没有配置 API Key", $"{name} has no API key yet") + " ›",
                              () => _window.Land(new SettingsAnchor(SettingsPage.AI, provider.DisplayName())));
        link.HorizontalAlignment = HorizontalAlignment.Left;
        return link;
    }

    /// <summary>The compact line's links: Try it and "Change a few words", or the way to a missing key alone.</summary>
    private void UpdateCompactLine()
    {
        _compactTry.IsEnabled = CanRun;
        Button after;
        if (LacksKey)
        {
            var provider = _settings.PolishProvider;
            if (_compactKey is null || _compactKeyOf != provider)
            {
                _compactKeyOf = provider;
                _compactKey = KeyLink(provider);
            }
            after = _compactKey;
        }
        else
        {
            after = _compactOpen ??= Sheet.Link(L("改几个字再试", "Change a few words"), () =>
            {
                _opened = true;
                Update();
                // The field is back in the tree after the layout pass.
                DispatcherQueue.TryEnqueue(() => _said.Focus(FocusState.Programmatic));
            });
        }
        // 4.7: with no key only the key's link (a disabled Try it beside it read as a second, paler link).
        var withTry = !LacksKey;
        var count = withTry ? 2 : 1;
        if (_compactLine.Children.Count == count && ReferenceEquals(_compactLine.Children[count - 1], after)) return;
        _compactLine.Children.Clear();
        if (withTry) _compactLine.Children.Add(_compactTry);
        _compactLine.Children.Add(after);
    }

    /// <summary>The button, the hint, and whether what you get is out of date.</summary>
    private void Update()
    {
        var compact = Compact;
        if (compact) UpdateCompactLine();
        FrameworkElement view = compact ? _compactLine : _stage;
        if (!ReferenceEquals(Content, view)) Content = view;
        _button.Content = _running != null ? L("停止", "Stop") : L("试一下", "Try it");
        _button.IsEnabled = _running != null || CanRun;
        _stage.OnlyFoot = Compact;
        _stage.InsteadOfHint = InsteadOfHint();
        _stage.Hint = ShortcutPage.Counter(TextMetrics.CharacterCount(_said.Text), TrySample.Limit, 1_800) ?? L("改几个字再试", "Change a few words");
        if (_running != null)
        {
            _stage.State = StageState.Running;
            return;
        }
        if (_shown is not { } shown) return;
        // A sample is what its own text gives, a result what everything it was made with gives.
        var stale = shown.Recipe is { } recipe ? !recipe.SequenceEqual(Recipe())
            : !UISnapshots.Active && (Said != shown.Said || (_selected is { } box && Lines(box) != shown.Selected));
        _got.Foreground = stale || _answer.Length == 0 ? Sheet.SecondaryBrush : Sheet.PrimaryBrush;
        if (!_isResult) return;
        _stage.Line = stale ? L("已修改，再试一次", "Changed. Try again") : shown.Line;
        if (_use is null) return;
        var refusal = ModeExamples.Refusal(Example, Mode?.Examples);
        _use.IsEnabled = refusal is null;
        var why = refusal?.Message() ?? L("把原话和结果加为示例，可再修改", "Adds the original and this result as an example to edit");
        ToolTipService.SetToolTip(_useHolder, why);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_use, why);
    }

    private void ShowAnswer(TrialOutcome.Answered answer, string said, string? selected, string[]? recipe, ModeContext context)
    {
        _got.Inlines.Clear();
        _got.Text = _answer = answer.Text;
        ClearMarks();
        _room.Visibility = Visibility.Collapsed;
        // As the capsule would say it after a dictation (WO-205).
        _stage.Note = answer.Fault?.Note(answer.Missing);
        _isResult = true;
        _shown = (said, selected, recipe, Line(answer, context));
        _stage.Line = _shown.Value.Line;
        _stage.State = StageState.Result;
    }

    /// <summary>
    /// "gemini-3.1-flash-lite · 1.2 s · $0.0004": what ran, how long it took and what it cost where that's known, and what a
    /// dictation would have had besides.
    /// </summary>
    private static string Line(TrialOutcome.Answered answer, ModeContext context)
    {
        var parts = new List<string>();
        if (answer is { Model: { } model, Provider: { } provider })
        {
            parts.Add(ModelsPage.ShortName(model, provider));
            parts.Add(HistoryDetails.Seconds(answer.Seconds));
            if (answer.Cost is { } cost) parts.Add(UsageFormat.Money(cost));
        }
        else
        {
            parts.Add(L("原话", "As said"));
        }
        if (answer.IsPartial) parts.Add(L("部分未整理", "Partly without clean-up"));
        if (context == ModeContext.Selection) parts.Add(L("试用时没有选中的文字", "Tried without the selected text"));
        if (context == ModeContext.Clipboard) parts.Add(L("试用时没有剪贴板内容", "Tried without the clipboard"));
        return string.Join(ListLine.ItemSeparator, parts);
    }

    private async Task Start()
    {
        if (_running != null || !CanRun || Kind is not { } kind) return;
        var context = Mode?.Context ?? ModeContext.None;
        var recipe = Recipe();
        var cancel = _running = new CancellationTokenSource();
        Update();
        var said = Said;
        var selected = _selected is { } box ? Lines(box) : null;
        var outcome = await _window.Controller.Try(said, kind, cancel.Token);
        // History's comparison, which is bounded (null past it), off the UI thread.
        var changes = kind is SessionController.TrialKind.CleanUp && outcome is TrialOutcome.Answered { Text: var cleaned }
            ? await Task.Run(() => CleanupDiff.Diff(said, cleaned, ignoringCase: true)) : null;
        // Stopped, or the page is gone: another one may be under way.
        var isCurrent = ReferenceEquals(_running, cancel);
        cancel.Dispose();
        if (!isCurrent) return;
        _running = null;
        switch (outcome)
        {
            case TrialOutcome.Answered answer:
                ShowAnswer(answer, said, selected, recipe, context);
                if (kind is SessionController.TrialKind.CleanUp) Mark(changes, said);
                UndoNotes.Say(_button, answer.Text);
                break;
            case TrialOutcome.Failed failed:
                _stage.Problem = failed.Reason;
                _stage.State = StageState.Error;
                UndoNotes.Say(_button, failed.Reason);
                break;
            default:
                _stage.State = Before;
                break;
        }
        Update();
    }

    /// <summary>What the stage goes back to when a trial is stopped: the result before it, or the sample.</summary>
    private StageState Before => _isResult ? StageState.Result : StageState.Sample;

    /// <summary>Stops the trial under way; false when there's none. What stood there before it stays.</summary>
    public bool Stop()
    {
        if (_running is not { } cancel) return false;
        _running = null;
        cancel.Cancel();
        _stage.State = Before;
        Update();
        return true;
    }
}
