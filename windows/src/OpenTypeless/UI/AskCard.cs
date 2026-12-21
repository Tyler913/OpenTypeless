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

    /// <summary>
    /// Shows the card for <paramref name="question"/> (about a selection of <paramref name="selectionLength"/> characters,
    /// if any), waiting for its answer, over the capsule at <paramref name="anchor"/> (its window in physical pixels, and
    /// whether it hangs from the top of the screen); null puts it at the bottom of the screen under the mouse.
    /// </summary>
    /// <param name="followUpTo">A follow-up's first question (WO-88), for the line above the question; null for a question of its own.</param>
    public void Begin(string question, int? selectionLength, (RectInt32 Rect, bool GrowsDown)? anchor, string? followUpTo = null)
    {
        _window ??= new AskCardWindow(this);
        StopWatching();
        _dismissal.Begin();
        Set(Stage.Answering);
        _window.ShowCard(question, selectionLength, anchor, followUpTo);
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
        if (Current == Stage.Hidden) return;
        Set(Stage.Hidden);
        _window?.HideCard();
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
    /// <summary>A follow-up's line above the question (WO-88): the conversation's first question, in one line.</summary>
    private readonly TextBlock _followUp = TrimAudit.Expected(Ui.Text("", TextRole.Caption, Ui.Secondary));
    private readonly StackPanel _waiting = new() { Orientation = Orientation.Horizontal, Spacing = Space.S };
    private readonly TextBlock _answer = Ui.Text("", TextRole.Body, wrap: true);
    private readonly ScrollViewer _scroll = new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        MinHeight = LineDips * AskCommand.VisibleLines, MaxHeight = LineDips * AskCommand.MaxLines,
    };
    private readonly Grid _buttons = new() { ColumnSpacing = Space.S };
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
        _scroll.ViewChanged += (_, e) => { if (!e.IsIntermediate) FollowScrolled(); };
        AutomationProperties.SetName(_card, L("答案", "Answer"));
        _canvas.Children.Add(_card);
        Content = _canvas;
        Build();
        _card.SizeChanged += (_, _) => Place();
        _canvas.ActualThemeChanged += (_, _) => _backdrop.SetTheme(_canvas.ActualTheme);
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
        _card.Children.Add(_scroll);

        _buttons.Children.Clear();
        _buttons.ColumnDefinitions.Clear();
        for (var column = 0; column < 3; column++) _buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var insert = new Button { Content = L("插入", "Insert"), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        ToolTipService.SetToolTip(insert, L("把答案插入到光标处", "Puts the answer at the cursor"));
        insert.Click += (_, _) => _controller.OnInsert?.Invoke();
        var copy = new Button { Content = L("复制", "Copy") };
        copy.Click += (_, _) => _controller.OnCopy?.Invoke();
        var keep = new Button { Content = L("在草稿本中打开", "Open in Scratchpad") };
        keep.Click += (_, _) => _controller.OnScratchpad?.Invoke();
        Grid.SetColumn(copy, 1);
        Grid.SetColumn(keep, 2);
        foreach (var element in new FrameworkElement[] { insert, copy, keep }) _buttons.Children.Add(element);
        _card.Children.Add(_buttons);
    }

    /// <summary>Shows the card for a question, waiting for its answer, over the capsule at <paramref name="anchor"/>.</summary>
    public void ShowCard(string question, int? selectionLength, (RectInt32 Rect, bool GrowsDown)? anchor, string? followUpTo = null)
    {
        if (_language != Localization.Resolved) Build();
        _anchor = anchor;
        _followUp.Text = followUpTo is { } first ? L($"追问：{first}", $"Following up: {first}") : "";
        _followUp.Visibility = followUpTo is null ? Visibility.Collapsed : Visibility.Visible;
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
        _scroll.Visibility = waiting ? Visibility.Collapsed : Visibility.Visible;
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

    public void HideCard()
    {
        _visible = false;
        Win32.ShowWindow(Hwnd, Win32.SW_HIDE);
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
