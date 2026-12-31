using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Input;
using OpenTypeless.Native;
using TypelessCore;
using Windows.Graphics;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole, icons an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

namespace OpenTypeless.UI;

/// <summary>
/// The card above the capsule that a question's answer streams into (WO-75, see <see cref="AskCommand"/>), with Insert,
/// Copy and Open in Scratchpad once it's all in. Nothing is inserted until the user picks Insert. Esc closes it (see
/// <c>SessionController.EscapePressed</c>). Once the whole answer shows, it also goes on its own when the user moves on
/// (WO-80, see <see cref="AskCardDismissal"/>): a key typed into another app or a click outside it, from a second after
/// the answer, or two minutes of nothing. The low-level hooks only observe those for it (<see
/// cref="HotkeyMonitor.WatchForCard"/>), so that key or click still goes where it was going; and with the card gone, Esc
/// isn't kept from the app in front any more. UI-thread only. The same as the macOS app's <c>AskCardController</c>.
/// </summary>
public sealed class AskCardController
{
    private AskCardWindow? _window;
    /// <summary>When the card goes on its own.</summary>
    private readonly AskCardDismissal _dismissal = new();
    /// <summary>Ticks the dismissal's idle clock while the whole answer shows.</summary>
    private DispatcherQueueTimer? _idleTimer;
    private bool _watching;

    /// <summary>The Ask shortcut's key (null when it's modifiers only or not set): its keys never close the card.</summary>
    public Func<int?>? AskKey { get; set; }

    public enum Stage { Hidden, Answering, Answered }

    public Stage Current { get; private set; } = Stage.Hidden;
    public bool IsShown => Current != Stage.Hidden;
    /// <summary>The card showed or went: Esc is kept from the app in front while it shows.</summary>
    public event Action? ShownChanged;

    public Action? OnInsert { get; set; }
    public Action? OnCopy { get; set; }
    public Action? OnScratchpad { get; set; }
    /// <summary>The card went for good (not when a follow-up replaces its question): the conversation ends then (WO-96).</summary>
    public event Action? Closed;

    /// <summary>What the card shows now, to put it back when a follow-up asked over it ends with no answer (WO-96).</summary>
    private sealed record Shown(string Question, string Answer, int? SelectionLength, string? FollowUpTo, int FollowUpNumber,
                                (RectInt32 Rect, bool GrowsDown)? Anchor);
    private Shown _shown = new("", "", null, null, 2, null);
    /// <summary>The card as it was when a follow-up started over it (WO-96); null otherwise.</summary>
    private Shown? _held;

    /// <summary>Whether a follow-up is under way over the answer the card showed, which comes back if it ends with no answer.</summary>
    public bool IsHeld => _held != null;

    /// <summary>
    /// Shows the card for <paramref name="question"/> (about a selection of <paramref name="selectionLength"/> characters,
    /// if any), waiting for its answer, over the capsule at <paramref name="anchor"/> (its window in physical pixels, and
    /// whether it hangs from the top of the screen); null puts it at the bottom of the screen under the mouse.
    /// </summary>
    /// <param name="followUpTo">A follow-up's first question (WO-88), for the line above the question; null for a question of its own.</param>
    /// <param name="followUpNumber">Which question of its conversation a follow-up is (WO-96): "Following up · question 2".</param>
    public void Begin(string question, int? selectionLength, (RectInt32 Rect, bool GrowsDown)? anchor, string? followUpTo = null,
                      int followUpNumber = 2)
    {
        _window ??= new AskCardWindow(this);
        StopWatching();
        _dismissal.Begin();
        Set(Stage.Answering);
        _shown = new Shown(question, "", selectionLength, followUpTo, followUpNumber, anchor);
        _window.ShowCard(question, selectionLength, anchor, followUpTo, followUpNumber);
    }

    /// <summary>The answer so far, shown as it streams in.</summary>
    public void Stream(string answer)
    {
        if (Current != Stage.Answering || _window == null) return;
        _window.SetAnswer(answer, done: false);
    }

    /// <summary>The whole answer: its buttons show, and Narrator reads it.</summary>
    public void Finish(string answer)
    {
        if (Current == Stage.Hidden || _window == null) return;
        // The answer it followed up on is gone for good.
        _held = null;
        _shown = _shown with { Answer = answer };
        Set(Stage.Answered);
        _window.SetAnswer(answer, done: true);
        _window.Announce(L("答案：", "Answer: ") + answer);
        _dismissal.AnswerComplete(Now);
        StartWatching();
    }

    public void Close()
    {
        StopWatching();
        _dismissal.Closed();
        _held = null;
        if (Current == Stage.Hidden) return;
        Set(Stage.Hidden);
        _window?.HideCard();
        Closed?.Invoke();
    }

    // MARK: - A follow-up over the answer (WO-96)

    /// <summary>
    /// Ask was pressed while the whole answer showed: the card stays while the follow-up is recorded and transcribed. The
    /// answer is dimmed under a "Listening…" line in the question's place (the follow-up line says which question it is),
    /// its buttons are off, and the idle clock and the keys and clicks that close it are paused. As macOS.
    /// </summary>
    public void HoldForFollowUp(int number, string firstQuestion)
    {
        if (Current != Stage.Answered || _held != null || _window == null) return;
        _held = _shown;
        StopWatching();
        _dismissal.Begin();
        _window.ShowListening("", number, firstQuestion);
    }

    /// <summary>The words of the follow-up heard so far (the live preview), in the question's place while it's recorded.</summary>
    public void Hear(string words)
    {
        if (_held == null || Current != Stage.Answered) return;
        _window?.Hear(words);
    }

    /// <summary>
    /// The follow-up ended with no answer (too short, nothing heard, Esc, a selection too long, a failure): the card is
    /// back as it was, its buttons on and its idle clock started again. False when there was nothing to put back.
    /// </summary>
    public bool Restore()
    {
        if (_held is not { } held || _window == null) return false;
        _held = null;
        _shown = held;
        Set(Stage.Answered);
        _window.ShowCard(held.Question, held.SelectionLength, held.Anchor, held.FollowUpTo, held.FollowUpNumber);
        _window.SetAnswer(held.Answer, done: true);
        _dismissal.Begin();
        _dismissal.AnswerComplete(Now);
        StartWatching();
        return true;
    }

    /// <summary>A question ended with no answer: the answer it followed up on comes back, or, for one of its own, the card goes.</summary>
    public void EndWithoutAnswer()
    {
        if (!Restore()) Close();
    }

    /// <summary>Esc, between dictations: the card goes (the hook keeps that one Esc from the app in front).</summary>
    public void Escape()
    {
        if (_dismissal.KeyElsewhere(Now, isEscape: true, isAskKey: false).Close) Close();
    }

    // MARK: - Going on its own (WO-80)

    private static double Now => Environment.TickCount64 / 1000.0;

    private void StartWatching()
    {
        StopWatching();
        _watching = true;
        HotkeyMonitor.Shared.WatchForCard(Observe);
        if (_idleTimer == null && DispatcherQueue.GetForCurrentThread() is { } queue)
        {
            _idleTimer = queue.CreateTimer();
            _idleTimer.IsRepeating = true;
            _idleTimer.Interval = TimeSpan.FromSeconds(1);
            _idleTimer.Tick += (_, _) =>
            {
                if (_dismissal.Tick(Now).Close) Dismissed("2 minutes with no input");
            };
        }
        _idleTimer?.Start();
    }

    private void StopWatching()
    {
        _idleTimer?.Stop();
        if (!_watching) return;
        _watching = false;
        HotkeyMonitor.Shared.WatchForCard(null);
    }

    /// <summary>A key or a click, anywhere: the card goes when the user has clearly moved on. A wheel turned over the
    /// card counts as reading it (WO-90): the idle clock starts again.</summary>
    private void Observe(CardInput input)
    {
        if (!_watching || !IsShown) return;
        if (input.IsWheel)
        {
            if (_window?.Contains(input.X, input.Y) == true) _dismissal.Activity(Now);
            return;
        }
        AskCardDismissal.Outcome outcome;
        string reason;
        if (input.IsMouse)
        {
            outcome = _dismissal.MouseDown(Now, _window?.Contains(input.X, input.Y) == true);
            reason = "a click outside it";
        }
        else
        {
            // Esc never gets here while the card shows (the hook swallows it and calls EscapePressed), nor do the Ask
            // shortcut's keys; both are told apart anyway.
            outcome = _dismissal.KeyElsewhere(Now, input.VirtualKey == Hotkey.VK_ESCAPE, input.VirtualKey == AskKey?.Invoke());
            reason = "a key typed elsewhere";
        }
        if (outcome.Close) Dismissed(reason);
    }

    /// <summary>Goes quietly: no notice, the answer is in History.</summary>
    private void Dismissed(string reason)
    {
        Services.AppLog.Info("ask", "card closed: " + reason);
        Close();
    }

    private void Set(Stage stage)
    {
        if (Current == stage) return;
        var wasShown = IsShown;
        Current = stage;
        if (wasShown != IsShown) ShownChanged?.Invoke();
    }

    /// <summary>The card's window, made on first use: for the UI snapshot tool.</summary>
    internal AskCardWindow Window => _window ??= new AskCardWindow(this);
}

/// <summary>
/// The card's window: a Mica card that never takes focus (Insert pastes into the app in front), but takes clicks on its
/// buttons and scrolling over a long answer. Its content is the question (up to 2 lines) with a small Esc key ("Esc to
/// close") and ✕ beside it, the answer under it (at least 3 lines tall, growing to 12, then scrolling through all of it), and the buttons once
/// it's all in.
/// </summary>
public sealed class AskCardWindow : Window
{
    /// <summary>The card's width, as on macOS.</summary>
    public const double WidthDips = 420;
    /// <summary>The answer's line height (the body text role's), for its place's height: 3 lines at least, 12 at most.</summary>
    private const double LineDips = 20;
    /// <summary>The monospaced face of an answer's command lines (WO-81); Consolas where Cascadia isn't installed.</summary>
    private const string MonospaceFamily = "Cascadia Mono, Consolas";
    /// <summary>The close button's side and its glyph's size (WO-81): the size of the HUD's own buttons' glyphs.</summary>
    private const double CloseDips = 28;
    private const double CloseGlyph = 12;
    /// <summary>Between the capsule's window and the card.</summary>
    private const double GapDips = 8;
    /// <summary>
    /// A long answer's fade (WO-122, WO-130): this tall at the top while it's scrolled away from its start, and at the
    /// bottom while there's more below, so a line half out of view fades rather than being cut flat. None on an answer
    /// that fits.
    /// </summary>
    private const double FadeDips = 12;
    /// <summary>From the taskbar, without a capsule to go over: the capsule's own inset plus its height.</summary>
    private const double BottomDips = 28 + 44 + 8;

    private readonly AskCardController _controller;
    private readonly ActiveMicaBackdrop _backdrop = new();
    private readonly Win32.SUBCLASSPROC _subclass; // kept alive for the window's lifetime
    /// <summary>Holds the card at its natural size (a Canvas measures it unbounded), for the window to be sized to it.</summary>
    private readonly Canvas _canvas = new();
    private readonly StackPanel _card = new() { Width = WidthDips, Padding = new Thickness(Space.L, Space.M, Space.L, Space.M), Spacing = Space.S };
    private readonly TextBlock _question = Ui.Text("", TextRole.Headline);
    private readonly TextBlock _about = Ui.Text("", TextRole.Caption, Ui.Secondary);
    /// <summary>A follow-up's line above the question (WO-88): "Following up · question 2", never cut (WO-96); the
    /// conversation's first question is its tooltip and its Narrator name.</summary>
    private readonly TextBlock _followUp = Ui.Text("", TextRole.Caption, Ui.Secondary);
    /// <summary>The question the card is for, put back in its place when a follow-up's "Listening…" goes (WO-96).</summary>
    private string _questionText = "";
    /// <summary>While a follow-up is recorded over the answer (WO-96).</summary>
    private bool _listening;
    private readonly StackPanel _waiting = new() { Orientation = Orientation.Horizontal, Spacing = Space.S };
    private readonly TextBlock _answer = Ui.Text("", TextRole.Body, wrap: true);
    private readonly ScrollViewer _scroll = new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        MinHeight = LineDips * AskCommand.VisibleLines, MaxHeight = LineDips * AskCommand.MaxLines,
    };
    /// <summary>
    /// The answer's scroll view with its two fades over it (WO-130): the scroll view's own cell, so the fades sit on its
    /// edges. Shown and hidden in the scroll view's place.
    /// </summary>
    private readonly Grid _answerHost = new();
    /// <summary>The fades over the answer's top and bottom edges (WO-130): the card's fill running out to clear, so the
    /// line under one fades into the card. Never hit: scrolling and clicks go to the answer under them.</summary>
    private readonly Microsoft.UI.Xaml.Shapes.Rectangle _fadeTop = FadeOverlay(VerticalAlignment.Top);
    private readonly Microsoft.UI.Xaml.Shapes.Rectangle _fadeBottom = FadeOverlay(VerticalAlignment.Bottom);
    private readonly Grid _buttons = new() { ColumnSpacing = Space.M };
    private (RectInt32 Rect, bool GrowsDown)? _anchor;
    private bool _visible;
    /// <summary>While the answer streams in, the card keeps its end in view (WO-90), until the user scrolls up; scrolling
    /// back down to the end follows again. Every question starts following.</summary>
    private bool _followsEnd = true;
    /// <summary>Whether some of the answer is already shown: a chunk after that is followed, an answer that arrives whole
    /// starts at its top.</summary>
    private bool _hasAnswer;
    /// <summary>Where the answer's scroll view last was, to tell the user scrolling up from the answer growing.</summary>
    private double _lastOffset, _lastScrollable;
    /// <summary>The card's fill the fades run out of; null until it's read again (the theme or the card's fill
    /// changed).</summary>
    private Windows.UI.Color? _fill;
    private AppLanguage _language;

    public nint Hwnd { get; }

    /// <summary>The card itself, for the UI snapshot tool.</summary>
    internal FrameworkElement Card => _card;

    public AskCardWindow(AskCardController controller)
    {
        _controller = controller;
        Title = "OpenTypeless Answer";
        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WindowHelpers.MakeFloating(this);
        var rounded = Win32.DWMWCP_ROUND;
        Win32.DwmSetWindowAttribute(Hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref rounded, sizeof(int)); // Windows 11 only
        WindowHelpers.AddExtendedStyle(Hwnd, Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST);
        _subclass = Subclass;
        Win32.SetWindowSubclass(Hwnd, _subclass, 1, 0);
        SystemBackdrop = _backdrop;

        // The question wraps to 2 lines (WO-90): it's what tells the user which answer this is, so it isn't meant to be
        // cut, and the snapshot run reports it if it is. Only a question longer than that is cut. The answer never is
        // (WO-81): it scrolls through all of itself. It isn't selectable either: the window never takes focus, so a
        // selection couldn't be copied; Copy is the way, and it copies the answer as it came.
        _question.TextTrimming = TextTrimming.CharacterEllipsis;
        _question.TextWrapping = TextWrapping.Wrap;
        _question.MaxLines = 2;
        _followUp.TextTrimming = TextTrimming.CharacterEllipsis;
        _followUp.MaxLines = 1;
        _followUp.Visibility = Visibility.Collapsed;
        _answer.IsTextSelectionEnabled = false;
        _scroll.Content = _answer;
        _answerHost.Children.Add(_scroll);
        _answerHost.Children.Add(_fadeTop);
        _answerHost.Children.Add(_fadeBottom);
        _scroll.ViewChanged += (_, e) =>
        {
            Fade();
            if (!e.IsIntermediate) FollowScrolled();
        };
        _scroll.SizeChanged += (_, _) => Fade();
        _answer.SizeChanged += (_, _) => Fade();
        AutomationProperties.SetName(_card, L("答案", "Answer"));
        _canvas.Children.Add(_card);
        Content = _canvas;
        Build();
        _card.SizeChanged += (_, _) => Place();
        _canvas.ActualThemeChanged += (_, _) =>
        {
            _backdrop.SetTheme(_canvas.ActualTheme);
            Refill();
        };
        // The card's fill can be set after it's built (the snapshot tool paints its backdrop's colour there while it
        // draws the card): the fades follow it.
        _card.RegisterPropertyChangedCallback(Panel.BackgroundProperty, (_, _) => Refill());
    }

    /// <summary>The card's rows, in the app's language: built again when it changed since.</summary>
    private void Build()
    {
        _language = Localization.Resolved;
        _card.Children.Clear();

        var header = new Grid { ColumnSpacing = Space.S };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = Ui.Icon(Glyphs.Help, IconSize.Medium, filled: true);
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, 0, 0);
        header.Children.Add(icon);
        var lines = new StackPanel { Spacing = 2 };
        lines.Children.Add(_followUp);
        lines.Children.Add(_question);
        lines.Children.Add(_about);
        Grid.SetColumn(lines, 1);
        header.Children.Add(lines);
        // The hint in the header (WO-81), so the foot has room for its three buttons in every language: a small Esc key,
        // the Shortcut page's keycap (WO-90), so the question keeps the room; "Esc to close" is its tooltip and its
        // Narrator name. Then ✕: a subtle 28 × 28 button (no fill until the pointer is over it) with a 12 px glyph in the
        // secondary text colour.
        var trailing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, VerticalAlignment = VerticalAlignment.Top };
        var hint = new KeyCaps { Caps = ["Esc"], VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(hint, L("Esc 关闭", "Esc to close"));
        ToolTipService.SetToolTip(hint, L("Esc 关闭", "Esc to close"));
        trailing.Children.Add(hint);
        var transparent = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var close = new Button
        {
            Content = Ui.Icon(Glyphs.Cancel, CloseGlyph, Ui.Secondary), Width = CloseDips, Height = CloseDips,
            Padding = new Thickness(0), MinWidth = 0, MinHeight = 0, VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Background = transparent, BorderBrush = transparent, BorderThickness = new Thickness(0),
        };
        AutomationProperties.SetName(close, L("关闭", "Close"));
        ToolTipService.SetToolTip(close, L("关闭（Esc）", "Close (Esc)"));
        close.Click += (_, _) => _controller.Close();
        trailing.Children.Add(close);
        Grid.SetColumn(trailing, 2);
        header.Children.Add(trailing);
        _card.Children.Add(header);

        _waiting.Children.Clear();
        _waiting.Children.Add(new ProgressRing { IsActive = true, Width = IconSize.Medium, Height = IconSize.Medium });
        _waiting.Children.Add(Ui.Text(L("正在回答…", "Answering…"), TextRole.Body, Ui.Secondary));
        _card.Children.Add(_waiting);
        _card.Children.Add(_answerHost);

        _buttons.Children.Clear();
        _buttons.ColumnDefinitions.Clear();
        for (var column = 0; column < 3; column++) _buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var insert = new Button { Content = L("插入", "Insert"), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        ToolTipService.SetToolTip(insert, L("把答案插入到光标处", "Puts the answer at the cursor"));
        insert.Click += (_, _) => _controller.OnInsert?.Invoke();
        // Insert is the default button; the other two are text actions (4.3), as macOS'.
        var copy = Sheet.Link(L("复制", "Copy"), () => _controller.OnCopy?.Invoke());
        var keep = Sheet.Link(L("在草稿本中打开", "Open in Scratchpad"), () => _controller.OnScratchpad?.Invoke());
        Grid.SetColumn(copy, 1);
        Grid.SetColumn(keep, 2);
        foreach (var element in new FrameworkElement[] { insert, copy, keep }) _buttons.Children.Add(element);
        _card.Children.Add(_buttons);
    }

    /// <summary>Shows the card for a question, waiting for its answer, over the capsule at <paramref name="anchor"/>.</summary>
    public void ShowCard(string question, int? selectionLength, (RectInt32 Rect, bool GrowsDown)? anchor, string? followUpTo = null,
                         int followUpNumber = 2)
    {
        if (_language != Localization.Resolved) Build();
        _anchor = anchor;
        EndListening();
        SetFollowUp(followUpTo, followUpNumber);
        _questionText = question;
        _question.Text = question;
        _about.Text = selectionLength is { } length
            ? L($"关于选中的文字（{length} 字符）", $"About the selected text ({length} characters)")
            : "";
        _about.Visibility = selectionLength is null ? Visibility.Collapsed : Visibility.Visible;
        _followsEnd = true;
        SetAnswer("", done: false);
        Place();
        if (!_visible)
        {
            _visible = true;
            Win32.ShowWindow(Hwnd, Win32.SW_SHOWNOACTIVATE);
            Win32.SetWindowPos(Hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        }
    }

    /// <summary>The answer so far (or all of it, <paramref name="done"/>, with the buttons).</summary>
    public void SetAnswer(string answer, bool done)
    {
        var waiting = answer.Length == 0 && !done;
        _waiting.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        _answerHost.Visibility = waiting ? Visibility.Collapsed : Visibility.Visible;
        var follow = _hasAnswer && _followsEnd;
        ShowAnswer(answer);
        _hasAnswer = answer.Length > 0;
        _buttons.Visibility = done ? Visibility.Visible : Visibility.Collapsed;
        Place();
        // A new chunk (or the last one) of an answer that was already streaming: keep its end in view (WO-90).
        if (follow) ScrollToEnd();
    }

    /// <summary>
    /// The answer's scroll view moved: the user scrolled up (the offset went back while the answer stayed as tall), which
    /// stops following its end, or came back to the end, which starts it again. A chunk only ever makes the answer
    /// taller, and following only ever moves down, so neither looks like scrolling up.
    /// </summary>
    private void FollowScrolled()
    {
        var offset = _scroll.VerticalOffset;
        var scrollable = _scroll.ScrollableHeight;
        if (offset >= scrollable - 1) _followsEnd = true;
        else if (offset < _lastOffset - 1 && Math.Abs(scrollable - _lastScrollable) < 1) _followsEnd = false;
        _lastOffset = offset;
        _lastScrollable = scrollable;
    }

    /// <summary>The follow-up line (WO-88, WO-96): which question of the conversation this is, the first one its tooltip
    /// and Narrator name; hidden for a question of its own.</summary>
    private void SetFollowUp(string? first, int number)
    {
        _followUp.Text = first is null ? "" : L($"追问 · 第 {number} 个问题", $"Following up · question {number}");
        _followUp.Visibility = first is null ? Visibility.Collapsed : Visibility.Visible;
        var full = first is null ? null : L($"追问：{first}", $"Following up: {first}");
        ToolTipService.SetToolTip(_followUp, full);
        AutomationProperties.SetName(_followUp, full ?? "");
    }

    /// <summary>
    /// A follow-up being recorded over the answer (WO-96): <paramref name="heard"/> ("" for "Listening…") in the question's
    /// place, the answer dimmed and the buttons off.
    /// </summary>
    public void ShowListening(string heard, int number, string firstQuestion)
    {
        _listening = true;
        SetFollowUp(firstQuestion, number);
        _about.Visibility = Visibility.Collapsed;
        Recolor();
        foreach (var button in _buttons.Children.OfType<Button>()) button.IsEnabled = false;
        Hear(heard);
    }

    /// <summary>The follow-up's words heard so far, in the question's place.</summary>
    public void Hear(string heard)
    {
        if (!_listening) return;
        _question.Text = heard.Length == 0 ? L("正在听…", "Listening…") : heard;
        _question.Foreground = heard.Length == 0 ? Ui.Secondary : Ui.Primary;
        Place();
    }

    /// <summary>Back from a follow-up's "Listening…": the question, the answer in full colour and the buttons on.</summary>
    private void EndListening()
    {
        if (!_listening) return;
        _listening = false;
        _question.Text = _questionText;
        _question.ClearValue(TextBlock.ForegroundProperty);
        Recolor();
        foreach (var button in _buttons.Children.OfType<Button>()) button.IsEnabled = true;
    }

    public void HideCard()
    {
        _visible = false;
        Win32.ShowWindow(Hwnd, Win32.SW_HIDE);
        EndListening();
        _answer.Inlines.Clear();
        _hasAnswer = false;
    }

    private void ShowAnswer(string answer) => ShowStyled(_answer, answer);

    /// <summary>
    /// <paramref name="answer"/> in <paramref name="block"/> as the card draws it (<see cref="AskCommand.DisplayLines"/>):
    /// its flags and hyphenated words kept whole, each command line in the monospaced face. Only the drawing: Insert,
    /// Copy and Open in Scratchpad take the answer as it came. History's Answer section draws it the same way (WO-90).
    /// </summary>
    internal static void ShowStyled(TextBlock block, string answer)
    {
        block.Inlines.Clear();
        var lines = AskCommand.DisplayLines(answer);
        for (var index = 0; index < lines.Count; index++)
        {
            if (index > 0) block.Inlines.Add(new Microsoft.UI.Xaml.Documents.LineBreak());
            var run = new Microsoft.UI.Xaml.Documents.Run { Text = lines[index].Text };
            if (lines[index].IsCommand) run.FontFamily = new Microsoft.UI.Xaml.Media.FontFamily(MonospaceFamily);
            block.Inlines.Add(run);
        }
    }

    /// <summary>The answer's colour changed (a follow-up's dimming): always a plain brush (WO-130), the theme's text or
    /// the secondary one while dimmed. WinUI maps a text brush per line box, so a gradient there can't be the fade.</summary>
    private void Recolor() => Plain();

    /// <summary>The card's fill changed (the theme, or its background): the fades read it again.</summary>
    private void Refill()
    {
        _fill = null;
        Fade();
    }

    /// <summary>One of the answer's two fades (WO-130): <see cref="FadeDips"/> tall at the scroll view's top or bottom,
    /// hidden until the answer runs past that edge.</summary>
    private static Microsoft.UI.Xaml.Shapes.Rectangle FadeOverlay(VerticalAlignment edge) => new()
    {
        Height = FadeDips, VerticalAlignment = edge, HorizontalAlignment = HorizontalAlignment.Stretch,
        IsHitTestVisible = false, Visibility = Visibility.Collapsed,
    };

    /// <summary>
    /// Fades the answer's top edge while it's scrolled away from its start, and its bottom edge while there's more below
    /// (WO-122), each over <see cref="FadeDips"/>. The answer keeps its plain brush; the fade is two overlays on the
    /// scroll view's edges (WO-130), each a vertical gradient from the card's fill to the same colour at alpha 0. The card
    /// has no fill of its own (Mica is behind it, outside the XAML tree), so its fill is read from its background when it
    /// has one and is otherwise Mica's base colour for the theme (its fallback, SolidBackgroundFillColorBase). An answer
    /// that fits, or one at its start with nothing below, shows neither.
    /// </summary>
    private void Fade()
    {
        var height = _answer.ActualHeight;
        var offset = _scroll.VerticalOffset;
        var visible = _scroll.ViewportHeight;
        var top = height > 0 && visible > 0 && offset > 0.5;
        var bottom = height > 0 && visible > 0 && offset + visible < height - 0.5;
        if ((top || bottom) && _fill is null)
        {
            _fill = CardFill();
            _fadeTop.Fill = FadeBrush(_fill.Value, towardBottom: true);
            _fadeBottom.Fill = FadeBrush(_fill.Value, towardBottom: false);
        }
        _fadeTop.Visibility = top ? Visibility.Visible : Visibility.Collapsed;
        _fadeBottom.Visibility = bottom ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The card's fill, opaque: its background's colour if it's a plain one, otherwise Mica's base colour in the
    /// card's theme (the colour the snapshot tool draws its backdrop in, too).</summary>
    private Windows.UI.Color CardFill()
    {
        if (_card.Background is Microsoft.UI.Xaml.Media.SolidColorBrush solid && solid.Color.A > 0)
        {
            var color = solid.Color;
            color.A = 255;
            return color;
        }
        var level = _canvas.ActualTheme == ElementTheme.Dark ? (byte)32 : (byte)243;
        return Windows.UI.Color.FromArgb(255, level, level, level);
    }

    /// <summary>A vertical gradient from <paramref name="fill"/> at the scroll view's edge to clear toward the answer:
    /// <paramref name="towardBottom"/> for the top fade (opaque at its top), otherwise the bottom one (opaque at its
    /// bottom).</summary>
    private static Microsoft.UI.Xaml.Media.LinearGradientBrush FadeBrush(Windows.UI.Color fill, bool towardBottom)
    {
        var clear = fill;
        clear.A = 0;
        var brush = new Microsoft.UI.Xaml.Media.LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(0, 1),
        };
        brush.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop { Color = towardBottom ? fill : clear, Offset = 0 });
        brush.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop { Color = towardBottom ? clear : fill, Offset = 1 });
        return brush;
    }

    /// <summary>The answer in its plain colour: the theme's text, or the secondary one while a follow-up is heard.</summary>
    private void Plain()
    {
        if (_listening) _answer.Foreground = Ui.Secondary;
        else _answer.ClearValue(TextBlock.ForegroundProperty);
    }

    /// <summary>Scrolls a long answer to its end: while it streams (WO-90), and for the UI snapshot of one
    /// (<c>hud-answer-long.png</c>).</summary>
    internal void ScrollToEnd()
    {
        _scroll.UpdateLayout();
        _scroll.ChangeView(null, _scroll.ScrollableHeight, null, disableAnimation: true);
    }

    /// <summary>Whether the point (in physical pixels) is on the card while it shows: a click there keeps it (WO-80).</summary>
    public bool Contains(int x, int y)
    {
        if (!_visible || !Win32.GetWindowRect(Hwnd, out var rect)) return false;
        return x >= rect.Left && x < rect.Right && y >= rect.Top && y < rect.Bottom;
    }

    /// <summary>A follow-up's answer, for the UI snapshot of one (<c>hud-answer-followup.png</c>, WO-88). The same text as the macOS app's.</summary>
    internal const string SampleFollowUpAnswer = "git revert HEAD\nThis adds a new commit that undoes it, so nobody's history is rewritten. Then push as usual.";

    /// <summary>A 30-line answer, for the UI snapshot of a long one scrolled to its end (WO-81). The same text as the macOS app's.</summary>
    internal static readonly string SampleLongAnswer = string.Join("\n", new[]
    {
        "1. Save every open document.", "2. Close the files you shared.", "3. Push your work in progress.",
        "4. Write down where you stopped.", "5. Answer the messages that can't wait.",
        "6. Set an out-of-office reply if you're away tomorrow.", "7. Check tomorrow's first meeting.",
        "8. Put the notes for it on top.", "9. Empty the downloads folder.", "10. Lock the screen.",
        "11. Unplug the charger.", "12. Take the laptop or lock it away.", "13. Clear the desk.",
        "14. Throw away the cups.", "15. Water the plant.", "16. Take the umbrella.",
        "17. Switch off the desk lamp.", "18. Close the window.", "19. Turn off the monitor.",
        "20. Put the headphones in the drawer.", "21. Take your keys.", "22. Take your badge.",
        "23. Check the train times.", "24. Say goodbye to the team.", "25. Switch off the coffee machine.",
        "26. Check the printer for your pages.", "27. Put the chair under the desk.", "28. Turn off the lights.",
        "29. Set the alarm.", "30. Lock the door behind you.",
    });

    /// <summary>Has Narrator say <paramref name="text"/> now, whatever has focus. Never worth breaking the card over.</summary>
    public void Announce(string text)
    {
        try
        {
            var peer = FrameworkElementAutomationPeer.FromElement(_card) ?? FrameworkElementAutomationPeer.CreatePeerForElement(_card);
            peer?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent,
                                         text, "OpenTypeless.Answer");
        }
        catch (Exception e)
        {
            Services.AppLog.Debug("ask", $"no announcement: {e.Message}");
        }
    }

    /// <summary>
    /// Sizes the window to the card and puts it over the capsule (under it when the capsule hangs from the top), on the
    /// capsule's screen and inside its work area.
    /// </summary>
    private void Place()
    {
        _card.Measure(new Windows.Foundation.Size(WidthDips, double.PositiveInfinity));
        var heightDips = _card.DesiredSize.Height > 1 ? _card.DesiredSize.Height : 120;
        Win32.POINT probe;
        if (_anchor is { } at)
        {
            probe = new Win32.POINT { X = at.Rect.X + at.Rect.Width / 2, Y = at.Rect.Y + at.Rect.Height / 2 };
        }
        else
        {
            Win32.GetCursorPos(out probe);
        }
        var (work, _, scale) = WindowHelpers.MonitorAt(probe);
        var width = (int)Math.Round(WidthDips * scale);
        var height = (int)Math.Round(Math.Ceiling(heightDips) * scale);
        var gap = (int)Math.Round(GapDips * scale);
        int x, y;
        if (_anchor is { } anchor)
        {
            x = anchor.Rect.X + anchor.Rect.Width / 2 - width / 2;
            y = anchor.GrowsDown ? anchor.Rect.Y + anchor.Rect.Height + gap : anchor.Rect.Y - gap - height;
        }
        else
        {
            x = (work.Left + work.Right) / 2 - width / 2;
            y = work.Bottom - (int)Math.Round(BottomDips * scale) - height;
        }
        x = Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - width));
        y = Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - height));
        WindowHelpers.PlaceClient(this, new RectInt32(x, y, width, height));
    }

    /// <summary>Clicks never activate the card: the text field in the app in front keeps its focus for Insert.</summary>
    private nint Subclass(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (msg == Win32.WM_MOUSEACTIVATE) return Win32.MA_NOACTIVATE;
        return Win32.DefSubclassProc(hwnd, msg, wParam, lParam);
    }
}
