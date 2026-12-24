// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Input;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// "Try it" (WO-178), the last thing under a mode's instruction and on Dictate's page: a box with the last dictation as
/// it was said (<see cref="TrySample"/>), a button that runs it as a dictation would go
/// (<see cref="Session.SessionController.Try"/>), and under it the text that came back in a quiet box with Copy (WO-187) and, for a mode, "Use as example"
/// (WO-195), with the model that answered, how long it took and what it cost under it, and on Style what clean-up changed, folded. Nothing is sent before the button is pressed, and nothing runs again by itself: a result made before the
/// text, the instruction, the strength or a rule changed is grey and says so. The last result stays, dimmed, while
/// another is on its way, so the page doesn't jump. While it runs the button is Stop, Esc stops it
/// (<see cref="Stop"/>, which the editor's page asks first), and so does leaving the page. As macOS' <c>TryIt</c>.
/// </summary>
internal sealed class TryIt : UserControl
{
    /// <summary>
    /// What the pictures show as the result of a trial (<c>modes-mode-try-&lt;lang&gt;.png</c>, <c>modes-dictate-&lt;lang&gt;.png</c>):
    /// no request is made for them.
    /// </summary>
    internal static (string Text, TrialOutcome.Answered Answer, ModeContext Context)? Sample { get; set; }

    /// <summary>A line of the box's 14 px text, as WinUI sets it.</summary>
    private const double LineDips = 20;
    /// <summary>The box is as tall as its text, from two lines to eight, with its padding and its 1 px edges, then scrolls.</summary>
    private const double BoxMin = 2 * LineDips + 2 * Space.S + 2;
    private const double BoxMax = 8 * LineDips + 2 * Space.S + 2;
    /// <summary>A result is as tall as it is up to twelve lines of the reading text (<see cref="Ui.Style"/>), then scrolls.</summary>
    private const double ResultMax = 12 * 22;

    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SettingsWindow _window;
    /// <summary>The mode tried; null: the clean-up.</summary>
    private readonly string? _modeId;
    private readonly TextBox _text;
    private readonly TextBlock _count = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
    private readonly Button _button = new();
    private readonly ProgressRing _ring = new() { IsActive = false, Width = IconSize.Large, Height = IconSize.Large, VerticalAlignment = VerticalAlignment.Center };
    /// <summary>Holds the line that says there's no key and opens the provider's card.</summary>
    private readonly StackPanel _key = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private ProviderId? _keyOf;
    private readonly TextBlock _problem = Ui.Text("", TextRole.Detail, Brand.WarningBrush, wrap: true);
    private readonly TextBlock _result = Ui.Text("", TextRole.Reading, Sheet.PrimaryBrush, wrap: true);
    /// <summary>What may be wrong with a mode's answer (WO-205), as the capsule would say it after a dictation.</summary>
    private readonly TextBlock _fault = Ui.Text("", TextRole.Detail, Brand.WarningBrush, wrap: true);
    private readonly TextBlock _line = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
    /// <summary>What clean-up changed (WO-187), folded; empty for a mode, whose result is a rewrite.</summary>
    private readonly Border _changes = new() { Visibility = Visibility.Collapsed };
    /// <summary>Whether it's open, as it was left for the last result; the pictures show it open, as History's.</summary>
    private bool _changesOpen = UISnapshots.Active;
    private readonly StackPanel _answered;

    /// <summary>The trial under way.</summary>
    private CancellationTokenSource? _running;
    /// <summary>What the last one gave, what it was made with (<see cref="Recipe"/>; null in the pictures, where it's never out of date) and its line.</summary>
    private (string[]? Recipe, string Line)? _shown;
    private bool _isReady = true;
    /// <summary>"Use as example" (WO-195), for a mode; its tooltip is its holder's, which has one while the link is off.</summary>
    private readonly Button? _use;
    private readonly Border _useHolder = new() { Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent) };
    /// <summary>
    /// Told what was said and what came back, each time a trial has a result (WO-201: a mode without an example shows its last
    /// one at the top of its page).
    /// </summary>
    public Action<ModeExample>? Answered { get; set; }

    /// <summary>The text the last result was made from; null in the pictures, where it's the box's.</summary>
    private string? _saidThen;

    public TryIt(SettingsWindow window, string? modeId = null)
    {
        _window = window;
        _modeId = modeId;
        IsTabStop = false;

        var title = L("在这里试试", "Try it here");
        var sample = UISnapshots.Active ? Sample : null;
        _text = new TextBox
        {
            // AcceptsReturn and TextWrapping before Text (WO-131): a TextBox that is single-line when its Text is set keeps
            // only the first line.
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Text = FirstText(sample?.Text),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Padding = new Thickness(Space.S),
            MinHeight = BoxMin,
            MaxHeight = BoxMax,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(_text, ScrollBarVisibility.Auto);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_text, title);
        _text.TextChanged += (_, _) => OnTextChanged();
        _button.Click += (_, _) =>
        {
            if (!Stop()) _ = Start();
        };
        _result.IsTextSelectionEnabled = true;

        var heading = Ui.Text(title, TextRole.RowTitle, Sheet.PrimaryBrush);
        heading.VerticalAlignment = VerticalAlignment.Center;
        var help = new HelpTip(
            L("按听写的方式处理这段文字：开始时是你上一次听写的原话，可以修改。按下按钮才会发送。结果不会插入，也不会存进历史记录，点「复制」才会复制；费用计入本月花费。",
              "Runs this text as a dictation would go. It starts with your last dictation as it was said, and you can change it. Nothing is sent until you press the button. The result isn't inserted or kept in History, and it's copied only when you press Copy; its cost counts in the month's spend."),
            title);
        _count.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_count, 1);
        var head = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { heading, help } }, _count },
        };
        // The box, Space.M under the button: the page's own spacing and XS more. Copy at its top right; for a mode "Use as
        // example" beside it, both over the text, which keeps the box's width.
        var copy = CopyLink();
        FrameworkElement inside;
        if (modeId is null)
        {
            Grid.SetColumn(copy, 1);
            inside = new Grid
            {
                ColumnSpacing = Space.M,
                ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
                Children = { Bounded(_result), copy },
            };
        }
        else
        {
            _use = Sheet.Link(L("用作示例", "Use as example"), () => ModeExamplesSection.Use(Example, modeId));
            _use.MinHeight = 0;
            _use.Height = copy.Height;
            _useHolder.Child = _use;
            inside = new StackPanel
            {
                Spacing = Space.S,
                Children =
                {
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.L, HorizontalAlignment = HorizontalAlignment.Right, Children = { _useHolder, copy } },
                    Bounded(_result),
                },
            };
        }
        var box = Box(inside);
        _answered = new StackPanel
        {
            Spacing = Space.S,
            Margin = new Thickness(0, Space.XS, 0, 0),
            Children = { box, _fault, _line, _changes },
            Visibility = Visibility.Collapsed,
        };
        _problem.Visibility = Visibility.Collapsed;
        Content = new StackPanel
        {
            Spacing = Space.S,
            Padding = new Thickness(0, Space.M, 0, Space.M),
            Children =
            {
                head,
                EditorFade.Around(_text),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = Sheet.ControlGap, Children = { _button, _ring } },
                _key,
                _problem,
                _answered,
            },
        };
        if (sample is { } made)
        {
            ShowAnswer(made.Answer, null, made.Context, modeId is null ? CleanupDiff.Diff(FirstText(made.Text), made.Answer.Text) : null);
        }
        Update();

        Loaded += (_, _) =>
        {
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

    /// <summary>A quiet box like History's, on the sheet's control fill.</summary>
    private static Border Box(FrameworkElement content) => new()
    {
        Child = content,
        Padding = new Thickness(Space.M),
        CornerRadius = new CornerRadius(Sheet.ControlRadius),
        Background = Sheet.ControlFillBrush,
    };

    /// <summary><paramref name="text"/>, at most <see cref="ResultMax"/> tall, then scrolling with its edges faded.</summary>
    private static Grid Bounded(TextBlock text) => EditorFade.Around(new ScrollViewer
    {
        Content = text,
        MaxHeight = ResultMax,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        IsTabStop = false,
    });

    /// <summary>Copy, a quiet link that says "Copied" for a moment; as wide as the longer of the two, so the text beside it doesn't move.</summary>
    private Button CopyLink()
    {
        var idle = Ui.Text(L("复制", "Copy"), TextRole.Detail, Sheet.SecondaryBrush);
        var done = Ui.Text(L("已复制", "Copied"), TextRole.Detail, Sheet.SecondaryBrush);
        idle.HorizontalAlignment = done.HorizontalAlignment = HorizontalAlignment.Right;
        done.Opacity = 0;
        var link = Sheet.Link("", () => { });
        link.Content = new Grid { Children = { idle, done } };
        // No taller than a line of the result, so the box's text starts where its padding says.
        link.MinHeight = 0;
        link.Height = 22; // spacing-exempt: the reading text's line
        link.VerticalAlignment = VerticalAlignment.Top;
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

    /// <summary>The result's text as it came back, for Copy.</summary>
    private string _answer = "";

    /// <summary>
    /// What clean-up changed, with History's marks, folded as it was left (WO-187): null or nothing changed shows none. Drawn
    /// only while it's open.
    /// </summary>
    private void ShowChanges(List<CleanupDiff.Segment>? segments)
    {
        var shows = segments is not null && CleanupDiff.HasChanges(segments);
        _changes.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
        _changes.Child = null;
        if (!shows) return;
        var holder = new Border();
        _changes.Child = HistoryPage.Disclosure(L("整理改了什么", "What clean-up changed"), holder, _changesOpen, open =>
        {
            _changesOpen = open;
            if (!open)
            {
                holder.Child = null;
                return;
            }
            var view = new StackPanel { Spacing = Space.S, Children = { Box(Bounded(HistoryPage.ChangesText(segments!))) } };
            if (HistoryPage.CleanupCaption(segments!) is { } caption) view.Children.Add(Ui.Text(caption, TextRole.Detail, Sheet.SecondaryBrush, wrap: true));
            holder.Child = view;
        });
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

    /// <summary>The newest dictation as it was said, or the page's own sentence. The pictures don't depend on what History holds.</summary>
    private static string FirstText(string? sample) => UISnapshots.Active
        ? sample ?? UiLines.TrialSampleRaw
        : TrySample.Text(HistoryStore.Shared.Records.Select(r => new TrySample.Candidate(r.Status.PruningKind(), r.Kind, r.RawText)),
                         UiLines.TrialSampleRaw);

    private string Said => _text.Text.Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>The last result as an example: what was said, and what came out.</summary>
    private ModeExample Example => new(_saidThen ?? Said, _answer);

    private CustomMode? Mode => _modeId is { } id ? _settings.CustomModeById(id) : null;

    /// <summary>Whether there's a request to make at all: with the clean-up off the text goes in as it was said.</summary>
    private bool Asks => _modeId != null || _settings.PolishStrength != PolishStrength.Off;

    private bool LacksKey => Asks && !(UISnapshots.Active && Sample != null)
                             && (_settings.PolishEndpoint is null || !_settings.IsConfigured(_settings.PolishProvider));

    private bool CanRun => _isReady && !LacksKey && (_modeId == null || Mode != null) && !string.IsNullOrWhiteSpace(_text.Text);

    /// <summary>What the result depends on that can change on the page. Kept in memory only.</summary>
    private string[] Recipe()
    {
        var dictation = _settings.GlobalDictationSettings;
        var mode = Mode;
        var model = (mode is null ? null : CustomModes.Model(mode, _settings.PolishProvider)) ?? _settings.PolishModel;
        var about = _settings.AboutMe;
        string[] request = [Said, _settings.PolishProvider.RawValue(), model, dictation.Language];
        return mode is null
            ? [.. request, dictation.EffectiveStrength.ToString(), dictation.ExtraInstructions]
            : [.. request, mode.Instruction, about.Name, about.SignOff, about.Work,
               .. ModeExamples.Sent(mode.Examples).SelectMany(pair => new[] { pair.Said, pair.Wanted })];
    }

    private void OnTextChanged()
    {
        var cut = TrySample.Cut(_text.Text);
        if (cut.Length != _text.Text.Length)
        {
            // Raises this again, with the text cut.
            _text.Text = cut;
            _text.SelectionStart = cut.Length;
            return;
        }
        Update();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e) => DispatcherQueue.TryEnqueue(Update);

    /// <summary>The counter, the button, the line about a missing key, and whether the result is out of date.</summary>
    private void Update()
    {
        _count.Text = ShortcutPage.Counter(TextMetrics.CharacterCount(_text.Text), TrySample.Limit, 1_800) ?? "";
        _button.Content = _running != null ? L("停止", "Stop") : L("试一下", "Try it");
        _button.IsEnabled = _running != null || CanRun;
        _ring.IsActive = _running != null;
        _ring.Visibility = _running != null ? Visibility.Visible : Visibility.Collapsed;
        var lacksKey = LacksKey;
        _key.Visibility = lacksKey ? Visibility.Visible : Visibility.Collapsed;
        var provider = _settings.PolishProvider;
        if (lacksKey && _keyOf != provider)
        {
            _keyOf = provider;
            _key.Children.Clear();
            var name = provider.DisplayName();
            _key.Children.Add(Sheet.Link(L($"{name} 还没有配置 API Key", $"{name} has no API key yet") + " ›",
                                         () => _window.Land(new SettingsAnchor(SettingsPage.AI, provider.DisplayName()))));
        }
        _answered.Opacity = _running != null ? 0.5 : 1;
        if (_shown is not { } shown) return;
        if (_use is not null)
        {
            var refusal = ModeExamples.Refusal(Example, Mode?.Examples);
            _use.IsEnabled = refusal is null && _running == null;
            var why = refusal?.Message() ?? L("把这段原话和结果加为示例，你可以再修改", "Adds what was said and this result as an example, for you to correct");
            ToolTipService.SetToolTip(_useHolder, why);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_use, why);
        }
        var stale = _running == null && shown.Recipe is { } recipe && !recipe.SequenceEqual(Recipe());
        _result.Foreground = stale ? Sheet.SecondaryBrush : Sheet.PrimaryBrush;
        _fault.Visibility = _fault.Text.Length > 0 && !stale ? Visibility.Visible : Visibility.Collapsed;
        _line.Text = stale ? L("之后有改动——请再试一次", "Changed since — try again") : shown.Line;
    }

    private void ShowAnswer(TrialOutcome.Answered answer, string[]? recipe, ModeContext context, List<CleanupDiff.Segment>? changes)
    {
        _result.Text = _answer = answer.Text;
        _fault.Text = answer.Fault?.Note(answer.Missing) ?? "";
        ShowChanges(changes);
        _shown = (recipe, Line(answer, context));
        _answered.Visibility = Visibility.Visible;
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
        return string.Join(" · ", parts);
    }

    private async Task Start()
    {
        if (_running != null || !CanRun) return;
        var mode = Mode;
        var recipe = Recipe();
        var cancel = _running = new CancellationTokenSource();
        _problem.Visibility = Visibility.Collapsed;
        Update();
        var said = Said;
        var outcome = await _window.Controller.Try(said, mode, cancel.Token);
        // History's comparison, which is bounded (null past it), off the UI thread.
        var changes = mode is null && outcome is TrialOutcome.Answered { Text: var cleaned } ? await Task.Run(() => CleanupDiff.Diff(said, cleaned)) : null;
        // Stopped, or the page is gone: another one may be under way.
        var isCurrent = ReferenceEquals(_running, cancel);
        cancel.Dispose();
        if (!isCurrent) return;
        _running = null;
        switch (outcome)
        {
            case TrialOutcome.Answered answer:
                _saidThen = said;
                ShowAnswer(answer, recipe, mode?.Context ?? ModeContext.None, changes);
                Answered?.Invoke(new ModeExample(said, answer.Text));
                UndoNotes.Say(_button, answer.Text);
                break;
            case TrialOutcome.Failed failed:
                _shown = null;
                _answered.Visibility = Visibility.Collapsed;
                _problem.Text = failed.Reason;
                _problem.Visibility = Visibility.Visible;
                UndoNotes.Say(_button, failed.Reason);
                break;
        }
        Update();
    }

    /// <summary>Stops the trial under way; false when there's none. The result before it stays.</summary>
    public bool Stop()
    {
        if (_running is not { } cancel) return false;
        _running = null;
        cancel.Cancel();
        Update();
        return true;
    }
}
