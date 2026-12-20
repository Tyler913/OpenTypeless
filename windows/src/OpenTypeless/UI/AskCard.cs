using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Native;
using TypelessCore;
using Windows.Graphics;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole, icons an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

namespace OpenTypeless.UI;

/// <summary>
/// The card above the capsule that a question's answer streams into (WO-75, see <see cref="AskCommand"/>), with Insert,
/// Copy and Open in Scratchpad once it's all in. Nothing is inserted until the user picks Insert. Esc closes it (see
/// <c>SessionController.EscapePressed</c>). UI-thread only. The same as the macOS app's <c>AskCardController</c>.
/// </summary>
public sealed class AskCardController
{
    private AskCardWindow? _window;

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
    public void Begin(string question, int? selectionLength, (RectInt32 Rect, bool GrowsDown)? anchor)
    {
        _window ??= new AskCardWindow(this);
        Set(Stage.Answering);
        _window.ShowCard(question, selectionLength, anchor);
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
    }

    public void Close()
    {
        if (Current == Stage.Hidden) return;
        Set(Stage.Hidden);
        _window?.HideCard();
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
/// buttons and scrolling over a long answer. Its content is the question on a quiet line, the answer under it (3 lines,
/// scrolling to 12), and the buttons once it's all in.
/// </summary>
public sealed class AskCardWindow : Window
{
    /// <summary>The card's width, as on macOS.</summary>
    public const double WidthDips = 420;
    /// <summary>The answer's line height (the body text role's), for its 3 visible lines.</summary>
    private const double LineDips = 20;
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
    private readonly StackPanel _waiting = new() { Orientation = Orientation.Horizontal, Spacing = Space.S };
    private readonly TextBlock _answer = Ui.Text("", TextRole.Body, wrap: true);
    private readonly ScrollViewer _scroll = new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        MaxHeight = LineDips * AskCommand.VisibleLines,
    };
    private readonly Grid _buttons = new() { ColumnSpacing = Space.S };
    private (RectInt32 Rect, bool GrowsDown)? _anchor;
    private bool _visible;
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

        _question.TextTrimming = TextTrimming.CharacterEllipsis;
        _question.TextWrapping = TextWrapping.NoWrap;
        _question.MaxLines = 1;
        // The question is a line to recognise it by, meant to be cut; the answer's twelfth line too (all of it is a
        // button away).
        TrimAudit.Expected(_question);
        _answer.MaxLines = AskCommand.MaxLines;
        _answer.TextTrimming = TextTrimming.CharacterEllipsis;
        _answer.IsTextSelectionEnabled = true;
        TrimAudit.Expected(_answer);
        _scroll.Content = _answer;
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
        lines.Children.Add(_question);
        lines.Children.Add(_about);
        Grid.SetColumn(lines, 1);
        header.Children.Add(lines);
        var close = new Button
        {
            Content = Ui.Icon(Glyphs.Cancel, IconSize.Small), Padding = new Thickness(Space.XS), MinWidth = 0, MinHeight = 0,
            VerticalAlignment = VerticalAlignment.Top, Background = null, BorderThickness = new Thickness(0),
        };
        AutomationProperties.SetName(close, L("关闭", "Close"));
        ToolTipService.SetToolTip(close, L("关闭（Esc）", "Close (Esc)"));
        close.Click += (_, _) => _controller.Close();
        Grid.SetColumn(close, 2);
        header.Children.Add(close);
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
        var hint = Ui.Text(L("Esc 关闭", "Esc to close"), TextRole.Caption, Ui.Secondary);
        hint.HorizontalAlignment = HorizontalAlignment.Right;
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(copy, 1);
        Grid.SetColumn(keep, 2);
        Grid.SetColumn(hint, 3);
        foreach (var element in new FrameworkElement[] { insert, copy, keep, hint }) _buttons.Children.Add(element);
        _card.Children.Add(_buttons);
    }

    /// <summary>Shows the card for a question, waiting for its answer, over the capsule at <paramref name="anchor"/>.</summary>
    public void ShowCard(string question, int? selectionLength, (RectInt32 Rect, bool GrowsDown)? anchor)
    {
        if (_language != Localization.Resolved) Build();
        _anchor = anchor;
        _question.Text = question;
        _about.Text = selectionLength is { } length
            ? L($"关于选中的文字（{length} 字符）", $"About the selected text ({length} characters)")
            : "";
        _about.Visibility = selectionLength is null ? Visibility.Collapsed : Visibility.Visible;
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
        _answer.Text = answer;
        _buttons.Visibility = done ? Visibility.Visible : Visibility.Collapsed;
        Place();
    }

    public void HideCard()
    {
        _visible = false;
        Win32.ShowWindow(Hwnd, Win32.SW_HIDE);
        _answer.Text = "";
    }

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
