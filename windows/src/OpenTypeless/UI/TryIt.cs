// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// "Try it" (WO-178), the last thing under a mode's instruction and in Style's AI clean-up: a box with the last dictation as
/// it was said (<see cref="TrySample"/>), a button that runs it as a dictation would go
/// (<see cref="Session.SessionController.Try"/>), and under it the text that came back, with the model that answered and how
/// long it took. Nothing is sent before the button is pressed, and nothing runs again by itself: a result made before the
/// text, the instruction, the strength or a rule changed is grey and says so. While it runs the button is Stop, Esc stops it
/// (<see cref="Stop"/>, which the editor's page asks first), and so does leaving the page. As macOS' <c>TryIt</c>.
/// </summary>
internal sealed class TryIt : UserControl
{
    /// <summary>
    /// What the pictures show as the result of a trial (<c>keys-mode-try-&lt;lang&gt;.png</c>, <c>style-try-&lt;lang&gt;.png</c>):
    /// no request is made for them.
    /// </summary>
    internal static (string Text, TrialOutcome.Answered Answer, ModeContext Context)? Sample { get; set; }

    /// <summary>A line of the box's 14 px text, as WinUI sets it.</summary>
    private const double LineDips = 20;
    /// <summary>The box is as tall as its text, from two lines to eight, with its padding and its 1 px edges, then scrolls.</summary>
    private const double BoxMin = 2 * LineDips + 2 * Space.S + 2;
    private const double BoxMax = 8 * LineDips + 2 * Space.S + 2;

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
    private readonly TextBlock _line = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
    private readonly StackPanel _answered;

    /// <summary>The trial under way.</summary>
    private CancellationTokenSource? _running;
    /// <summary>What the last one gave, what it was made with (<see cref="Recipe"/>; null in the pictures, where it's never out of date) and its line.</summary>
    private (string[]? Recipe, string Line)? _shown;
    private bool _isReady = true;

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
            L("按听写的方式处理这段文字：开始时是你上一次听写的原话，可以修改。按下按钮才会发送。结果不会复制、插入或存进历史记录，费用计入本月花费。",
              "Runs this text as a dictation would go. It starts with your last dictation as it was said, and you can change it. Nothing is sent until you press the button. The result isn't copied, inserted or kept in History; its cost counts in the month's spend."),
            title);
        _count.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_count, 1);
        var head = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { heading, help } }, _count },
        };
        _answered = new StackPanel { Spacing = Space.XS, Children = { _result, _line }, Visibility = Visibility.Collapsed };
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
        if (sample is { } made) ShowAnswer(made.Answer, null, made.Context);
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
        ? sample ?? UiLines.StrengthSampleRaw
        : TrySample.Text(HistoryStore.Shared.Records.Select(r => new TrySample.Candidate(r.Status.PruningKind(), r.Kind, r.RawText)),
                         UiLines.StrengthSampleRaw);

    private string Said => _text.Text.Replace("\r\n", "\n").Replace('\r', '\n');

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
        string[] request = [Said, _settings.PolishProvider.RawValue(), model, dictation.Language];
        return mode is null
            ? [.. request, dictation.EffectiveStrength.ToString(), dictation.ExtraInstructions]
            : [.. request, mode.Instruction];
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
        if (_shown is not { } shown) return;
        var stale = shown.Recipe is { } recipe && !recipe.SequenceEqual(Recipe());
        _result.Foreground = stale ? Sheet.SecondaryBrush : Sheet.PrimaryBrush;
        _line.Text = stale ? L("之后有改动——请再试一次", "Changed since — try again") : shown.Line;
    }

    private void ShowAnswer(TrialOutcome.Answered answer, string[]? recipe, ModeContext context)
    {
        _result.Text = answer.Text;
        _shown = (recipe, Line(answer, context));
        _answered.Visibility = Visibility.Visible;
    }

    /// <summary>"gemini-3.1-flash-lite · 1.2 s": what ran and how long it took, and what a dictation would have had besides.</summary>
    private static string Line(TrialOutcome.Answered answer, ModeContext context)
    {
        var parts = new List<string>();
        if (answer is { Model: { } model, Provider: { } provider })
        {
            parts.Add(ModelsPage.ShortName(model, provider));
            parts.Add(HistoryDetails.Seconds(answer.Seconds));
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
        var outcome = await _window.Controller.Try(Said, mode, cancel.Token);
        // Stopped, or the page is gone: another one may be under way.
        var isCurrent = ReferenceEquals(_running, cancel);
        cancel.Dispose();
        if (!isCurrent) return;
        _running = null;
        switch (outcome)
        {
            case TrialOutcome.Answered answer:
                ShowAnswer(answer, recipe, mode?.Context ?? ModeContext.None);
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
