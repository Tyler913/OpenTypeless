using System.Diagnostics;
using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using OpenTypeless.Input;
using OpenTypeless.Native;
using OpenTypeless.Session;
using TypelessCore;
using Windows.Graphics;
using Windows.UI;

namespace OpenTypeless.UI;

/// <summary>
/// Where a capsule goes: the chosen position (General → Capsule position), the line being typed into when it's near the
/// text cursor and known (physical pixels), and the window in front, whose screen it goes on otherwise.
/// </summary>
public sealed record HudLocation(HudPosition Position, HudRect? Caret, nint Window);

/// <summary>Shows and hides the recording capsule. UI-thread only.</summary>
public sealed class HudController
{
    /// <summary>How long a recording's capsule near the text cursor waits for UI Automation to say where that is.</summary>
    private static readonly TimeSpan CaretBudget = TimeSpan.FromMilliseconds(150);

    public HudModel Model { get; } = new();
    private HudWindow? _window;
    private DispatcherQueueTimer? _hideTimer;
    /// <summary>A notice waiting for the capsule to be free (see <see cref="ShowWhenFree"/>).</summary>
    private (HudPhase Phase, double HideAfter)? _waiting;
    /// <summary>The phase Narrator was last told about (see <see cref="Announce"/>); null once the capsule has gone.</summary>
    private HudPhase? _announced;

    /// <summary>A recording's capsule waiting to be told where the text cursor is (see <see cref="Locate"/>).</summary>
    private HudLocation? _pending;

    /// <summary>Where the capsule shows, asked as each recording starts: the setting, or the UI snapshots' own.</summary>
    internal Func<HudPosition> Position { get; set; } = () => Services.AppSettings.Shared.HudPosition;

    public void Show(HudPhase phase, double? autoHideAfter = null)
    {
        _hideTimer?.Stop();
        // What was waiting for the capsule to be free goes up instead.
        if (phase is HudPhase.Hidden && _waiting is { } next)
        {
            _waiting = null;
            _pending = null;
            // What comes up next is announced, as it would be after the capsule had gone (and as on macOS).
            _announced = null;
            Show(next.Phase, next.HideAfter);
            return;
        }
        var starts = phase is HudPhase.Recording && Model.Phase is not HudPhase.Recording;
        if (phase is not HudPhase.Recording) Model.StopWatchingSound();
        // A new recording, or none: no "Finishing…" left over from the last one (WO-115).
        if (phase is not HudPhase.Recording || starts) Model.ShowFinishing(null);
        Model.Phase = phase;
        if (phase is HudPhase.Hidden)
        {
            _pending = null;
            _announced = null;
            _window?.HideHud();
            return;
        }
        _window ??= new HudWindow(Model);
        if (starts) Locate(_window);
        // On to the next phase (the key let go, an error) before UI Automation answered: shown now, where it goes without it.
        else if (_pending is { } pending) Reveal(_window, pending);
        else _window.ShowHud(_window.IsShown ? null : new HudLocation(Position(), null, Win32.GetForegroundWindow()));
        Announce();

        if (autoHideAfter is { } seconds) HideAfter(Message(phase) is { } message ? DisplayTime(message, seconds) : seconds);
    }

    /// <summary>
    /// A notice that waits its turn: shown now when the capsule is empty, otherwise once what it shows has gone (the text
    /// of a dictation on its way, a notice about it, or a recording), so it never covers or cuts short any of them. A
    /// newer one takes the place of one still waiting.
    /// </summary>
    public void ShowWhenFree(HudPhase phase, double autoHideAfter)
    {
        if (Model.Phase is HudPhase.Hidden) Show(phase, autoHideAfter);
        else _waiting = (phase, autoHideAfter);
    }

    /// <summary>
    /// Shows a recording's capsule where the user is working: on the screen of the window in front and, near the text
    /// cursor, by the line being typed into. The system caret is asked at once; UI Automation, which goes into the other
    /// app, on the thread pool, waited for only briefly. A later answer is dropped, so the capsule never jumps once it's up.
    /// </summary>
    private void Locate(HudWindow window)
    {
        var foreground = Win32.GetForegroundWindow();
        var location = new HudLocation(Position(), null, foreground);
        if (location.Position != HudPosition.Caret || foreground == 0)
        {
            Reveal(window, location);
            return;
        }
        if (CaretLocator.SystemCaret(foreground) is { } caret)
        {
            Reveal(window, location with { Caret = caret });
            return;
        }
        _pending = location;
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        _ = Read();

        async Task Read()
        {
            var found = await CaretLocator.FromAutomation(foreground, CaretBudget).ConfigureAwait(false);
            dispatcher.TryEnqueue(() =>
            {
                // Only while this recording's capsule still waits.
                if (ReferenceEquals(_pending, location)) Reveal(window, location with { Caret = found });
            });
        }
    }

    private void Reveal(HudWindow window, HudLocation location)
    {
        _pending = null;
        if (Model.Phase is HudPhase.Hidden) return;
        window.ShowHud(location);
        Announce();
    }

    /// <summary>
    /// Tells Narrator what the capsule now shows, once per phase it starts showing, and once it's on screen (a recording
    /// whose capsule waits to be placed is announced as it appears). Showing the same phase again says nothing; after the
    /// capsule has gone the same notice is announced again. The same rule as the macOS capsule's VoiceOver announcements.
    /// </summary>
    private void Announce()
    {
        if (_window is not { IsShown: true } window) return;
        var phase = Model.Phase;
        if (phase is HudPhase.Hidden || Equals(phase, _announced) || Announcement(phase) is not { } text) return;
        _announced = phase;
        window.Announce(text);
    }

    /// <summary>The running dictation is another mode's now (WO-207): the capsule's badge shows it, Narrator says it.</summary>
    public void AnnounceMode(string name)
    {
        if (_window is { IsShown: true } window && Model.Phase is HudPhase.Recording) window.Announce(L($"模式：{name}", $"Mode: {name}"));
    }

    /// <summary>What Narrator says when the capsule starts showing <paramref name="phase"/> (the same texts as macOS).</summary>
    internal static string? Announcement(HudPhase phase) => phase switch
    {
        HudPhase.Hidden => null,
        HudPhase.Recording => L("录音中", "Recording"),
        HudPhase.Working => L("处理中", "Processing"),
        HudPhase.Copied { SavedToScratchpad: true } => L("已复制，并存进草稿本", "Copied, and saved to Scratchpad"),
        HudPhase.Copied => L("已复制到剪贴板", "Copied to clipboard"),
        _ => Message(phase),
    };

    /// <summary>The text a notice shows (its length decides how long it stays up).</summary>
    internal static string? Message(HudPhase phase) => phase switch
    {
        HudPhase.Learned learned => L("已加入词汇表：", "Added to vocabulary: ") + learned.Terms,
        HudPhase.Answer answer => L("答案已复制：", "Answer copied: ") + answer.Text,
        HudPhase.Spending spending => spending.Reminder.Message,
        HudPhase.Recovered recovered => AutoRetry.Message(recovered.Count),
        HudPhase.Check check => check.Note,
        HudPhase.Error error => error.Message,
        _ => null,
    };

    /// <summary>
    /// How long a notice stays up: what the caller asked for, plus reading time (about 15 characters a second) for
    /// whatever goes past the first line, up to 12 s. Chinese, Japanese and Korean characters count double: they are
    /// twice as wide. The same rule as the macOS capsule.
    /// </summary>
    internal static double DisplayTime(string message, double requested)
    {
        var width = 0;
        foreach (var rune in message.EnumerateRunes()) width += IsWide(rune.Value) ? 2 : 1;
        var extra = Math.Max(0, width - 50) / 15.0;
        return Math.Min(requested + extra, Math.Max(requested, 12));
    }

    private static bool IsWide(int c) =>
        c is (>= 0x1100 and <= 0x115F) or (>= 0x2E80 and <= 0xA4CF) or (>= 0xAC00 and <= 0xD7A3) or (>= 0xF900 and <= 0xFAFF)
            or (>= 0xFE30 and <= 0xFE4F) or (>= 0xFF00 and <= 0xFF60) or (>= 0xFFE0 and <= 0xFFE6);

    /// <summary>Transcribing and cleaning up, with the ring round the ■ button starting from empty.</summary>
    public void ShowWorking(bool polishes)
    {
        Model.StartProgress(polishes);
        Show(new HudPhase.Working());
    }

    /// <summary>The text went in: the ring runs to the end, then the capsule goes.</summary>
    public void FinishWorking()
    {
        if (Model.Phase is not HudPhase.Working)
        {
            Show(new HudPhase.Hidden());
            return;
        }
        Model.Progress.Reach(new ProcessingProgress.Milestone.Delivered());
        HideAfter(0.3);
    }

    private void HideAfter(double seconds)
    {
        _hideTimer?.Stop();
        _hideTimer ??= DispatcherQueue.GetForCurrentThread().CreateTimer();
        _hideTimer.IsRepeating = false;
        _hideTimer.Interval = TimeSpan.FromSeconds(Math.Max(0.01, seconds));
        _hideTimer.Tick -= OnHideTimer;
        _hideTimer.Tick += OnHideTimer;
        _hideTimer.Start();
    }

    private void OnHideTimer(DispatcherQueueTimer sender, object args) => Show(new HudPhase.Hidden());

    /// <summary>
    /// Where the capsule's window is while it shows (physical pixels), and whether it hangs from the top of the screen: a
    /// question's card goes over it, or under it (see <see cref="AskCardController"/>). Null while it's hidden.
    /// </summary>
    public (RectInt32 Rect, bool GrowsDown)? CardAnchor => _window is { IsShown: true } shown ? (shown.Placed, shown.HangsDown) : null;

    /// <summary>Used by the UI snapshot tool.</summary>
    internal HudWindow Window => _window ??= new HudWindow(Model);
}

/// <summary>One rounded rectangle of the capsule window's region, in client-area pixels (corners <paramref name="Diameter"/> across).</summary>
internal readonly record struct HudShapePart(int Left, int Top, int Width, int Height, int Diameter);

/// <summary>
/// Small Mica capsule, at the bottom of the screen unless the user picked the top or the text cursor (General → Capsule
/// position): ✕, a waveform and ↑. Never takes focus, so the target text field stays focused for the paste. Clicks go
/// through to what's below, except on the capsule while it shows its ✕ and ↑ / ■ buttons.
/// </summary>
public sealed class HudWindow : Window
{
    private const double HeightDips = 44;
    /// <summary>
    /// Extra height for the live preview line above the waveform (below it when the capsule grows downwards), or for the
    /// "No sound from … · Change" line in its place.
    /// </summary>
    private const double PreviewDips = 26;
    /// <summary>
    /// "Finishing…" (WO-122): a notice of its own above the capsule (below it when the capsule hangs from its top), this
    /// tall and this far from it, as macOS shows it, so the capsule keeps its height and its buttons don't move. The
    /// window takes both, cut to the two shapes (<see cref="Shape"/>); the capsule and the notice together are at most
    /// <see cref="MaxHeightDips"/>.
    /// </summary>
    private const double FinishingDips = 28, FinishingGapDips = 8;
    /// <summary>
    /// From the taskbar (as it always was) or the top of the work area to the capsule; from the line being typed into;
    /// and kept clear inside the work area near the text cursor.
    /// </summary>
    private const double InsetDips = 28, CaretGapDips = 8, ScreenMarginDips = 8;
    /// <summary>The largest the capsule gets: as wide as <see cref="Resize"/> lets it, with the preview or three lines of notice.</summary>
    private const double MaxWidthDips = 420, MaxHeightDips = 80;
    /// <summary>Space above and below a notice that wraps onto more lines.</summary>
    private const double NoticePaddingDips = 11;
    /// <summary>A notice's text: up to three lines this wide, so the end of an error (often what to do) still shows.</summary>
    private const double NoticeWidthDips = 340;
    private const int NoticeLines = 3;
    /// <summary>The room on each side of a notice.</summary>
    private const double NoticeSideDips = 16;
    /// <summary>
    /// The window is cut to a capsule at the usual height, and to a rounded rectangle with the same corners when a
    /// notice wraps or the preview shows (Windows itself would only round its corners by 8 pixels).
    /// </summary>
    private const double CornerDips = HeightDips / 2;
    /// <summary>The ✕ and ↑ / ■ circles, their inset from the ends, the room either side of the waveform, and its width.</summary>
    private const double ButtonDips = 26, ButtonInsetDips = 9, GapDips = 14, WaveDips = 64;

    private readonly HudModel _model;
    private readonly ActiveMicaBackdrop _backdrop = new();
    /// <summary>Holds <see cref="_root"/>, the capsule's content.</summary>
    private readonly Grid _frame = new();
    private readonly Grid _root = new();
    /// <summary>The glow round the capsule as a recording starts, in a window of its own behind this one.</summary>
    private readonly HudGlow _glow = new();
    /// <summary>A recording has started: the glow blooms once the capsule is placed and showing.</summary>
    private bool _bloomPending;
    private readonly Stopwatch _frameClock = new();
    private TimeSpan _lastFrame;
    private bool _animating;
    private readonly LevelBars _bars;
    /// <summary>The ring round the ■ button while working (a new one each time it's drawn).</summary>
    private ProgressArc? _ring;
    /// <summary>The ring closing round the ↑ in the last second of a hands-free pause (WO-115; a new one each time it's drawn).</summary>
    private ProgressArc? _finishRing;
    /// <summary>The phase drawn last, to see a recording start (and let the glow bloom).</summary>
    private HudPhase? _rendered;
    /// <summary>Animations are off (Settings → Accessibility → Visual effects), read as the capsule is drawn.</summary>
    private bool _reduced;
    private readonly TextBlock _preview = new()
    {
        FontSize = 13, MaxWidth = 380, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis,
        HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8, 0, 8, 0),
    };
    private readonly Win32.SUBCLASSPROC _subclass; // kept alive for the window's lifetime
    private bool _visible;
    /// <summary>Where the capsule is anchored, in physical pixels, and the DPI scale of that monitor (see <see cref="Anchor"/>).</summary>
    private HudAnchor? _anchor;
    private double _scale = 1;

    public nint Hwnd { get; }
    public bool IsShown => _visible;
    /// <summary>The capsule hangs from its top edge: the preview goes below the controls, and a notice that wraps grows downwards.</summary>
    private bool GrowsDown => _anchor?.GrowsDown ?? false;

    public HudWindow(HudModel model)
    {
        _model = model;
        // What's being said so far, its start giving way: meant to be cut (WO-72: trimmed.txt lists it apart).
        TrimAudit.Expected(_preview);
        Title = "OpenTypeless HUD";
        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        // No frame: the window region cuts the capsule out of what's inside it, its line of one pixel left out.
        WindowHelpers.MakeFloating(this, border: false);
        var noBorder = Win32.DWMWA_COLOR_NONE;
        Win32.DwmSetWindowAttribute(Hwnd, Win32.DWMWA_BORDER_COLOR, ref noBorder, sizeof(uint)); // Windows 11 only
        // Nor its drop shadow: Windows 11 draws that with its rounded corners, round the whole window (a rectangle with
        // 8-pixel corners that the capsule cut out by the window region doesn't fill). Not rounding the window drops the
        // shadow too; the region still cuts the capsule. The macOS capsule has no shadow either.
        var noRounding = Win32.DWMWCP_DONOTROUND;
        Win32.DwmSetWindowAttribute(Hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref noRounding, sizeof(int)); // Windows 11 only
        WindowHelpers.AddExtendedStyle(Hwnd, Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST);
        _subclass = Subclass;
        Win32.SetWindowSubclass(Hwnd, _subclass, 1, 0);
        SystemBackdrop = _backdrop;

        _bars = new LevelBars();
        _root.VerticalAlignment = VerticalAlignment.Stretch;
        _frame.Children.Add(_root);
        // Its name in UI Automation, which also gives the frame the automation peer the announcements are raised from.
        AutomationProperties.SetName(_frame, "OpenTypeless");
        Content = _frame;

        _model.PhaseChanged += Render;
        _model.LevelsChanged += UpdateLevels;
        _model.PreviewChanged += OnPreviewChanged;
        _model.BadgeChanged += Render;
        _model.SilentDeviceChanged += OnSilentDeviceChanged;
        _model.FinishingChanged += OnFinishingChanged;
        _preview.Foreground = Ui.Secondary;
        _frame.ActualThemeChanged += (_, _) => OnThemeChanged();
        Render();
    }

    /// <summary>
    /// Windows switched between light and dark while the capsule exists: the Mica follows, and the brushes picked up
    /// in code (which don't change by themselves) are fetched again by redrawing.
    /// </summary>
    private void OnThemeChanged()
    {
        _backdrop.SetTheme(_frame.ActualTheme);
        _preview.Foreground = Ui.Secondary;
        Render();
    }

    /// <summary>
    /// Has Narrator say <paramref name="text"/> now: a UI Automation notification from the capsule, heard whatever has
    /// focus. Never worth breaking the capsule over.
    /// </summary>
    public void Announce(string text)
    {
        try
        {
            var peer = FrameworkElementAutomationPeer.FromElement(_frame)
                       ?? FrameworkElementAutomationPeer.CreatePeerForElement(_frame)
                       ?? FrameworkElementAutomationPeer.CreatePeerForElement(_preview);
            peer?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent,
                                         text, "OpenTypeless.HUD");
        }
        catch (Exception e)
        {
            Services.AppLog.Debug("hud", $"no announcement: {e.Message}");
        }
    }

    /// <param name="location">Where to put it (a recording starting, or the capsule shown again); null keeps it where it is.</param>
    public void ShowHud(HudLocation? location = null)
    {
        if (location != null) Anchor(location);
        else if (_anchor == null) Anchor(new HudLocation(HudPosition.Bottom, null, 0));
        Render();
        Resize();
        // The capsule may have just moved to a monitor with a different scale.
        _bars.SetScale(WindowHelpers.Scale(Hwnd));
        if (!_visible)
        {
            _visible = true;
            Win32.ShowWindow(Hwnd, Win32.SW_SHOWNOACTIVATE);
            Win32.SetWindowPos(Hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        }
        if (_bloomPending)
        {
            _bloomPending = false;
            _glow.Bloom(_placed, WindowHelpers.Scale(Hwnd), Hwnd);
        }
    }

    public void HideHud()
    {
        _visible = false;
        _bloomPending = false;
        _glow.Stop();
        SetAnimating(false);
        Win32.ShowWindow(Hwnd, Win32.SW_HIDE);
    }

    /// <summary>Whether the capsule shows its ✕ and ↑ / ■ buttons.</summary>
    private bool HasButtons => _model.Phase is HudPhase.Recording or HudPhase.Working;

    /// <summary>Whether it takes clicks on itself: with its buttons, or as the note that opens History (WO-219).</summary>
    private bool TakesClicks => HasButtons || _model.Phase is HudPhase.Check;

    private void Render()
    {
        // The waveform and preview line are reused: release them from the previous layout before rebuilding.
        Release(_root);
        var phase = _model.Phase;
        var bloom = phase is HudPhase.Recording && _rendered is not HudPhase.Recording;
        _rendered = phase;
        _reduced = Motion.Reduced;
        var working = phase is HudPhase.Working;
        _ring = null;
        _finishRing = null;
        FrameworkElement row;
        if (HasButtons)
        {
            _root.Padding = new Thickness(ButtonInsetDips, 0, ButtonInsetDips, 0);
            row = Controls(working);
        }
        else if (phase is HudPhase.Check check)
        {
            // The row brings its own padding, so all of the capsule takes the click.
            _root.Padding = new Thickness(0);
            row = CheckRow(check);
        }
        else
        {
            _root.Padding = new Thickness(NoticeSideDips, 0, NoticeSideDips, 0);
            row = NoticeRow(phase);
        }
        _noSoundShown = ShowsNoSound;
        _endingShown = EndingText;
        FrameworkElement? line = null;
        _finishingNotice = null;
        if (_endingShown is { } ending)
        {
            // The last second of a hands-free pause (WO-115), or a minute before the longest recording: a notice of its own
            // (WO-122), on the side the preview takes
            // (above the capsule, below it when the capsule hangs from its top), the capsule keeping its height and place.
            var notice = _finishingNotice = new Border
            {
                Height = FinishingDips, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(8, 0, 8, 0), Child = EndingRow(ending, finishing: _model.Finishing != null),
            };
            var both = new Grid();
            both.RowDefinitions.Add(new RowDefinition { Height = new GridLength(GrowsDown ? HeightDips : FinishingDips) });
            both.RowDefinitions.Add(new RowDefinition { Height = new GridLength(FinishingGapDips) });
            both.RowDefinitions.Add(new RowDefinition { Height = new GridLength(GrowsDown ? FinishingDips : HeightDips) });
            Grid.SetRow(row, GrowsDown ? 0 : 2);
            Grid.SetRow(notice, GrowsDown ? 2 : 0);
            both.Children.Add(notice);
            both.Children.Add(row);
            _root.Children.Add(both);
        }
        else if (ShowsPreview)
        {
            _preview.Text = _model.Preview;
            line = _preview;
        }
        else if (_noSoundShown && _model.SilentDevice is { } silent)
        {
            // In the preview's place (it's empty: nothing has been heard), in the notices' style.
            line = NoSoundRow(silent);
        }
        if (line != null)
        {
            // On the side the capsule grows to: above the controls at the bottom of the screen, below them at the top.
            var stack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(GrowsDown ? row : line);
            stack.Children.Add(GrowsDown ? line : row);
            _root.Children.Add(stack);
        }
        else if (_endingShown == null)
        {
            _root.Children.Add(row);
        }
        SetAnimating(working);
        if (bloom) _bloomPending = true;
        if (_visible) Resize();
    }

    private static void Release(Panel panel)
    {
        foreach (var inner in panel.Children.OfType<Panel>()) Release(inner);
        panel.Children.Clear();
    }

    /// <summary>
    /// ✕, the waveform (dots riding a wave once the key is let go) and ↑ (■ while the text is on its way).
    /// Recording and working are the same size, so the capsule doesn't move when the key is released; the
    /// buttons stay at the ends when the preview line makes the capsule wider.
    /// </summary>
    private Grid Controls(bool working)
    {
        var row = new Grid { Height = HeightDips, VerticalAlignment = VerticalAlignment.Center };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // A solid black circle (white in dark mode).
        row.Children.Add(CircleButton(L("取消", "Cancel"), Ui.Primary,
                                      Ui.Icon(Glyphs.Cancel, 10, Palette.Theme("TextOnAccentFillColorPrimaryBrush")), _model.RequestCancel));

        var wave = new Grid { Width = WaveDips, Height = 20, VerticalAlignment = VerticalAlignment.Center };
        if (working)
        {
            wave.Children.Add(WaveDots(_reduced));
        }
        else
        {
            _bars.SetColor(LevelColor());
            _bars.SetScale(WindowHelpers.Scale(Hwnd));
            // A new recording starts from its own levels, not from the end of the previous one.
            _bars.SetLevels(HudModel.Waveform(_model.Levels), animated: false);
            wave.Children.Add(_bars.Element);
        }
        var middle = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(GapDips, 0, GapDips, 0),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Children = { wave },
        };
        if (_model.Badge is { } badge) middle.Children.Add(ModeBadge(badge));
        Grid.SetColumn(middle, 1);
        row.Children.Add(middle);

        Grid send;
        if (working)
        {
            // ■, with a ring filling round it as the text comes back.
            _ring = new ProgressArc(ButtonDips, Palette.Of(Tint.Accent));
            var stop = new Grid { Width = ButtonDips, Height = ButtonDips };
            stop.Children.Add(_ring.Element);
            stop.Children.Add(new Rectangle
            {
                Width = 9, Height = 9, RadiusX = 2, RadiusY = 2, Stroke = Ui.Primary, StrokeThickness = 1.5,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            });
            send = CircleButton(L("停止", "Stop"), Palette.Brush(Tint.Accent, 0.3), stop, _model.RequestCancel);
        }
        else if (_model.Finishing is { } finishing)
        {
            // ↑, with a ring closing round it in the last second of a hands-free pause (WO-115), in the level bars' colour
            // (WO-122: the accent is ink, a thin dark line on the grey button), 2 wide, in both themes.
            _finishRing = new ProgressArc(ButtonDips, LevelColor());
            _finishRing.SetProgress(finishing);
            var arrow = Ui.Icon(Glyphs.ArrowUp, 12, Ui.Primary);
            arrow.HorizontalAlignment = HorizontalAlignment.Center;
            arrow.VerticalAlignment = VerticalAlignment.Center;
            var closing = new Grid { Width = ButtonDips, Height = ButtonDips, Children = { _finishRing.Element, arrow } };
            send = CircleButton(L("完成", "Done"), Palette.Brush(Tint.Accent, 0.3), closing, _model.RequestFinish);
        }
        else
        {
            send = CircleButton(L("完成", "Done"), Palette.Brush(Tint.Accent, 0.3), Ui.Icon(Glyphs.ArrowUp, 12, Ui.Primary), _model.RequestFinish);
        }
        Grid.SetColumn(send, 2);
        row.Children.Add(send);
        return row;
    }

    /// <summary>The level bars' colour while recording: the text's primary colour in the capsule's theme.</summary>
    private Color LevelColor() =>
        Ui.Primary is SolidColorBrush primary ? primary.Color : _root.ActualTheme == ElementTheme.Light ? Colors.Black : Colors.White;

    /// <summary>A round button: dims while pressed, and acts on a click without activating the capsule.</summary>
    private static Grid CircleButton(string label, Brush fill, FrameworkElement icon, Action action)
    {
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var button = new Grid
        {
            Width = ButtonDips, Height = ButtonDips, VerticalAlignment = VerticalAlignment.Center,
            // Transparent rather than none, so the corners outside the circle take the click too.
            Background = new SolidColorBrush(Colors.Transparent),
            // A click never moves keyboard focus here (nor shows a focus rectangle).
            AllowFocusOnInteraction = false,
            Children = { new Ellipse { Width = ButtonDips, Height = ButtonDips, Fill = fill }, icon },
        };
        AutomationProperties.SetName(button, label);
        button.PointerPressed += (_, _) => button.Opacity = 0.7;
        button.PointerReleased += (_, _) => button.Opacity = 1;
        button.PointerExited += (_, _) => button.Opacity = 1;
        button.PointerCaptureLost += (_, _) => button.Opacity = 1;
        button.Tapped += (_, args) =>
        {
            args.Handled = true;
            action();
        };
        return button;
    }

    private StackPanel NoticeRow(HudPhase phase)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
        };
        switch (phase)
        {
            case HudPhase.Copied { SavedToScratchpad: true }:
                row.Children.Add(Ui.Icon(Glyphs.Page, 14, Ui.Secondary));
                row.Children.Add(Label(L("已复制，并存进草稿本", "Copied, and saved to Scratchpad")));
                break;
            case HudPhase.Copied:
                row.Children.Add(Ui.Icon(Glyphs.Paste, 14, Ui.Secondary));
                row.Children.Add(Label(L("已复制到剪贴板", "Copied to clipboard")));
                break;
            case HudPhase.Learned:
                row.Children.Add(Ui.Icon(Glyphs.Dictionary, 14, Palette.Theme("AccentTextFillColorPrimaryBrush"), filled: true));
                row.Children.Add(Notice(HudController.Message(phase) ?? ""));
                break;
            case HudPhase.Answer:
                // The start of it; the whole answer is on the clipboard.
                row.Children.Add(Ui.Icon(Glyphs.Message, 14, Palette.Theme("AccentTextFillColorPrimaryBrush"), filled: true));
                row.Children.Add(Notice(HudController.Message(phase) ?? ""));
                break;
            case HudPhase.Recovered:
                row.Children.Add(Ui.Icon(Glyphs.History, 14, Palette.Theme("AccentTextFillColorPrimaryBrush"), filled: true));
                row.Children.Add(Notice(HudController.Message(phase) ?? ""));
                break;
            case HudPhase.Spending spending:
                var tint = spending.Reminder.Level == SpendLimit.Level.Reached ? Tint.Red : Tint.Orange;
                row.Children.Add(Ui.Icon(Glyphs.Money, 14, Palette.Brush(tint), filled: true));
                row.Children.Add(Notice(spending.Reminder.Message));
                break;
            case HudPhase.Error error:
                row.Children.Add(Ui.Icon(Glyphs.Warning, 14, Palette.Brush(Tint.Orange), filled: true));
                row.Children.Add(Notice(error.Message));
                break;
        }
        return row;
    }

    /// <summary>
    /// "Check: 45 is missing · Show" (WO-219): what may be wrong with a mode's answer that went in, in the notices' style.
    /// All of the capsule is the button, as it's gone in a few seconds.
    /// </summary>
    private Grid CheckRow(HudPhase.Check check)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
        };
        row.Children.Add(Ui.Icon(Glyphs.Warning, 14, Palette.Brush(Tint.Orange), filled: true));
        var note = Notice(check.Note);
        row.Children.Add(note);
        var dot = Label("·");
        dot.Foreground = Ui.Tertiary;
        AutomationProperties.SetAccessibilityView(dot, AccessibilityView.Raw);
        row.Children.Add(dot);
        var show = Label(L("查看", "Show"));
        show.FontWeight = FontWeights.SemiBold;
        show.Foreground = Brand.VoiceBrush;
        row.Children.Add(show);
        var button = new Grid
        {
            Padding = new Thickness(NoticeSideDips, 0, NoticeSideDips, 0),
            // Transparent rather than none, so the whole capsule takes the click.
            Background = new SolidColorBrush(Colors.Transparent),
            AllowFocusOnInteraction = false,
            Children = { row },
        };
        AutomationProperties.SetName(button, check.Note + " · " + show.Text);
        AutomationProperties.SetHelpText(button, SettingsPage.History.Title());
        button.PointerPressed += (_, _) => button.Opacity = 0.7;
        button.PointerReleased += (_, _) => button.Opacity = 1;
        button.PointerExited += (_, _) => button.Opacity = 1;
        button.PointerCaptureLost += (_, _) => button.Opacity = 1;
        button.Tapped += (_, args) =>
        {
            args.Handled = true;
            _model.RequestShowCheck(check.Record);
        };
        // The note wraps in what the widest capsule leaves beside Show.
        var unbounded = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
        dot.Measure(unbounded);
        show.Measure(unbounded);
        // Before XAML can measure, about what the dot and Show take at 13 px.
        var ends = dot.DesiredSize.Width > 0 && show.DesiredSize.Width > 0 ? dot.DesiredSize.Width + show.DesiredSize.Width : 70;
        note.MaxWidth = Math.Min(NoticeWidthDips, MaxWidthDips - 4 - 2 * NoticeSideDips - 14 - 3 * row.Spacing - ends);
        return button;
    }

    private bool ShowsPreview => _model.Phase is HudPhase.Recording && _model.Preview.Length > 0;
    private bool _previewShown;
    /// <summary>A recording that has heard nothing, with no preview to show: the "No sound" line instead (WO-59).</summary>
    private bool ShowsNoSound => _model.Phase is HudPhase.Recording && _model.Preview.Length == 0 && _model.SilentDevice != null;
    private bool _noSoundShown;

    /// <summary>
    /// What a recording that is about to end says: "Finishing…", in the last second of a hands-free pause, with the ring round ↑
    /// (WO-115), or "1 minute left" before its longest (<see cref="RecordingLimit"/>); null otherwise.
    /// </summary>
    private string? EndingText => _model.Phase is not HudPhase.Recording ? null
        : _model.Finishing != null ? HudModel.FinishingText : _model.EndsSoon ? HudModel.EndsSoonText : null;
    private string? _endingShown;
    /// <summary>That notice while it shows (WO-122), measured for the window's shape.</summary>
    private Border? _finishingNotice;

    private void OnFinishingChanged()
    {
        // Showing or going needs a new layout (and Narrator hears it start); otherwise only the ring moves.
        if (EndingText != _endingShown)
        {
            Render();
            if (_endingShown is { } ending) Announce(ending);
        }
        else if (_model.Finishing is { } finishing)
        {
            _finishRing?.SetProgress(finishing);
        }
    }

    /// <summary>What a recording about to end says (see <see cref="EndingText"/>): one line, in the notices' style, never cut.</summary>
    private static StackPanel EndingRow(string text, bool finishing)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 7, Margin = new Thickness(8, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
        };
        row.Children.Add(Ui.Icon(finishing ? Glyphs.Pause : Glyphs.Timer, 14, Brand.VoiceBrush, filled: finishing));
        var message = Label(text);
        message.TextWrapping = TextWrapping.NoWrap;
        row.Children.Add(message);
        return row;
    }

    private void OnSilentDeviceChanged()
    {
        if (ShowsNoSound != _noSoundShown) Render();
        if (_noSoundShown && _model.SilentDevice is { } device) Announce(HudModel.NoSound(device));
    }

    /// <summary>
    /// "No sound from {device} · Change", while a recording hears nothing (see <see cref="NoSoundWatch"/>): one line, in
    /// the notices' style; the device's name gives way first. Change opens General › Microphone.
    /// </summary>
    private StackPanel NoSoundRow(string device)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 7, Margin = new Thickness(8, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
        };
        row.Children.Add(Ui.Icon(Glyphs.Microphone, 14, Palette.Brush(Tint.Orange), filled: true));
        var message = Label(HudModel.NoSound(device));
        message.TextWrapping = TextWrapping.NoWrap;
        message.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add(message);
        var dot = Label("·");
        dot.Foreground = Ui.Tertiary;
        AutomationProperties.SetAccessibilityView(dot, AccessibilityView.Raw);
        row.Children.Add(dot);
        var changeText = Label(L("更换", "Change"));
        changeText.FontWeight = FontWeights.SemiBold;
        changeText.Foreground = Brand.VoiceBrush;
        var change = new Grid
        {
            // Transparent rather than none, so the whole word takes the click.
            Background = new SolidColorBrush(Colors.Transparent),
            AllowFocusOnInteraction = false,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { changeText },
        };
        AutomationProperties.SetName(change, L("更换", "Change"));
        AutomationProperties.SetHelpText(change, L("换一个麦克风", "Choose another microphone"));
        change.PointerPressed += (_, _) => change.Opacity = 0.7;
        change.PointerReleased += (_, _) => change.Opacity = 1;
        change.PointerExited += (_, _) => change.Opacity = 1;
        change.PointerCaptureLost += (_, _) => change.Opacity = 1;
        change.Tapped += (_, args) =>
        {
            args.Handled = true;
            _model.RequestChangeMicrophone();
        };
        row.Children.Add(change);
        // The name takes what the widest capsule leaves after its padding, the row's margins, the icon, the gaps, the dot
        // and Change (WO-70: a fixed 290 cut names the capsule had room for).
        var unbounded = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
        dot.Measure(unbounded);
        change.Measure(unbounded);
        var chrome = _root.Padding.Left + _root.Padding.Right + row.Margin.Left + row.Margin.Right + 14 + 3 * row.Spacing;
        var ends = dot.DesiredSize.Width + change.DesiredSize.Width;
        // Before XAML can measure, about what the dot and Change take at 13 px.
        var others = chrome + (dot.DesiredSize.Width > 0 && change.DesiredSize.Width > 0 ? ends : 60);
        message.MaxWidth = Math.Max(120, MaxWidthDips - others);
        return row;
    }

    private void OnPreviewChanged()
    {
        // Growing or shrinking the capsule needs a new layout; otherwise only the text changes.
        if (ShowsPreview != _previewShown) Render();
        else if (ShowsPreview)
        {
            _preview.Text = _model.Preview;
            if (_visible) Resize();
        }
    }

    /// <summary>Starts or stops advancing the ring round the ■ button on every frame.</summary>
    private void SetAnimating(bool on)
    {
        // Drawn again (a badge, the theme): the new ring picks up where the old one was.
        _ring?.SetProgress(_model.Progress.Shown);
        if (on == _animating) return;
        _animating = on;
        if (on)
        {
            _frameClock.Restart();
            _lastFrame = TimeSpan.Zero;
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += OnFrame;
        }
        else
        {
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= OnFrame;
        }
    }

    private void OnFrame(object? sender, object args)
    {
        var now = _frameClock.Elapsed;
        var shown = _model.Progress.Tick((now - _lastFrame).TotalSeconds);
        _lastFrame = now;
        _ring?.SetProgress(shown);
    }

    /// <summary>
    /// Three dots riding a wave from left to right while the text is on its way. The compositor runs the
    /// wave, the same as the macOS dots: 1.15 s long, each dot a fifth of it behind the one before.
    /// </summary>
    private static StackPanel WaveDots(bool reduced)
    {
        var dots = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 3.5, Height = 20,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        for (var i = 0; i < 3; i++)
        {
            var dot = new Ellipse { Width = 4, Height = 4, Fill = Ui.Primary, Opacity = 0.9, VerticalAlignment = VerticalAlignment.Center };
            var index = i;
            dot.Loaded += (_, _) => Wave(dot, index, reduced);
            dots.Children.Add(dot);
        }
        return dots;
    }

    /// <param name="reduced">
    /// Animations are off: the dots stay on the line and the same wave runs through their opacity instead, as on macOS.
    /// </param>
    private static void Wave(UIElement dot, int index, bool reduced)
    {
        const float period = 1.15f, lag = 0.2f, amplitude = 4.5f;
        const int samples = 24;
        ElementCompositionPreview.SetIsTranslationEnabled(dot, true);
        var visual = ElementCompositionPreview.GetElementVisual(dot);
        var compositor = visual.Compositor;
        var linear = compositor.CreateLinearEasingFunction();
        var animation = compositor.CreateScalarKeyFrameAnimation();
        // One wave, sampled finely enough to look smooth.
        for (var k = 0; k <= samples; k++)
        {
            var t = (float)k / samples;
            var wave = MathF.Sin(2 * MathF.PI * (t - index * lag));
            // The dot's own opacity (0.9) times 0.65…1 of it.
            animation.InsertKeyFrame(t, reduced ? 0.9f * (0.65f + 0.35f * wave) : -amplitude * wave, linear);
        }
        animation.Duration = TimeSpan.FromSeconds(period);
        animation.IterationBehavior = AnimationIterationBehavior.Forever;
        visual.StartAnimation(reduced ? "Opacity" : "Translation.Y", animation);
    }

    private static TextBlock Label(string text) => new() { Text = text, FontSize = 13, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>The dictation's mode in the capsule ("→ EN"): a small pill in the accent colour, like the status pills elsewhere.</summary>
    private static Border ModeBadge(string text) => new()
    {
        CornerRadius = new CornerRadius(9),
        Padding = new Thickness(7, 1, 7, 2),
        VerticalAlignment = VerticalAlignment.Center,
        Background = Palette.Brush(Tint.Accent, 0.18),
        Child = new TextBlock
        {
            Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            Foreground = Palette.Theme("AccentTextFillColorPrimaryBrush"),
        },
    };

    /// <summary>A notice's text, wrapping onto up to three lines (the capsule grows to fit, see <see cref="Resize"/>).</summary>
    private static TextBlock Notice(string text)
    {
        var block = Label(text);
        block.MaxWidth = NoticeWidthDips;
        block.TextWrapping = TextWrapping.Wrap;
        block.MaxLines = NoticeLines;
        block.TextTrimming = TextTrimming.CharacterEllipsis;
        return block;
    }

    /// <summary>A new level: the bars glide to it, or with animations off jump to it (as the macOS bars do).</summary>
    private void UpdateLevels() => _bars.SetLevels(HudModel.Waveform(_model.Levels), animated: !_reduced);

    /// <summary>
    /// Picks the screen and the anchor for <paramref name="location"/> (see <see cref="HudPlacement"/>): the screen with
    /// the text cursor, else the one holding most of the window in front, else the one under the mouse.
    /// </summary>
    private void Anchor(HudLocation location)
    {
        var monitors = WindowHelpers.Monitors();
        HudRect? window = null;
        // The desktop spans every screen: it says nothing about which one the user is on.
        if (location.Window != 0 && Win32.ClassName(location.Window) is not ("Progman" or "WorkerW")
            && Win32.GetWindowRect(location.Window, out var bounds))
        {
            window = Rect(bounds);
        }
        Win32.GetCursorPos(out var mouse);
        var index = HudPlacement.Screen(monitors.Select(m => Rect(m.Monitor)).ToList(), location.Caret, window, new HudPoint(mouse.X, mouse.Y));
        var (work, _, scale) = index is { } i ? monitors[i] : WindowHelpers.MonitorAtCursor();
        _scale = scale;
        _moved = true;
        _anchor = HudPlacement.Anchor(location.Position, Rect(work), new HudSize(MaxWidthDips * scale, MaxHeightDips * scale), location.Caret,
                                      new HudPlacement.Metrics(InsetDips * scale, CaretGapDips * scale, ScreenMarginDips * scale));
    }

    private static HudRect Rect(Win32.RECT rect) => new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);

    /// <summary>Sizes the capsule to its content, its anchored edge where <see cref="Anchor"/> put it.</summary>
    private void Resize()
    {
        _previewShown = ShowsPreview;
        var heightDips = _endingShown != null ? HeightDips + FinishingGapDips + FinishingDips
            : _previewShown || _noSoundShown ? HeightDips + PreviewDips : HeightDips;
        // Unbounded height, so a notice that wraps reports all of its lines.
        _root.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var contentWidth = _root.DesiredSize.Width;
        var contentHeight = _root.DesiredSize.Height;
        if (contentWidth <= 1)
        {
            contentWidth = EstimatedWidth();
            contentHeight = EstimatedHeight();
        }
        // The buttons sit exactly at the ends; a notice gets a little slack.
        var widthDips = HasButtons ? Math.Clamp(Math.Ceiling(contentWidth), 120, 420) : Math.Clamp(contentWidth + 4, 120, 420);
        // One line keeps the usual height; more lines grow the capsule away from its anchored edge.
        if (HudController.Message(_model.Phase) != null) heightDips = Math.Max(heightDips, Math.Ceiling(contentHeight) + 2 * NoticePaddingDips);

        if (_anchor is not { } anchor) return;
        var scale = _scale;
        var width = (int)Math.Round(widthDips * scale);
        var height = (int)Math.Round(heightDips * scale);
        // At the bottom, its bottom edge 28 dips above the taskbar, as it always was; at the top, its top edge as far below.
        var edge = (int)Math.Round(anchor.EdgeY);
        var rect = new RectInt32((int)Math.Round(anchor.CenterX) - width / 2, anchor.GrowsDown ? edge : edge - height, width, height);
        // The live preview lands here several times a second, mostly without changing the size: moving the window
        // onto itself would still cost a round of window messages and layout.
        if (rect.Equals(_placed) && !_moved) return;
        _moved = false;
        _placed = rect;
        WindowHelpers.PlaceClient(this, rect);
        // "Finishing…"'s notice, as wide as it measured (about 130 before XAML can measure), never wider than the window.
        var noticeDips = _finishingNotice is { } notice ? (notice.DesiredSize.Width > 1 ? Math.Ceiling(notice.DesiredSize.Width) : 130) : 0;
        Shape(width, height, scale, (int)Math.Round(Math.Min(noticeDips, widthDips) * scale));
        _glow.Follow(_placed, scale);
    }

    private RectInt32 _placed;
    /// <summary>The capsule's client area as last placed, in physical pixels (see <see cref="HudController.CardAnchor"/>).</summary>
    internal RectInt32 Placed => _placed;
    /// <summary>Whether the capsule hangs from its top edge.</summary>
    internal bool HangsDown => GrowsDown;
    /// <summary>Anchored anew: placed even at the same spot, as a capsule shown again always was.</summary>
    private bool _moved;
    private (int Width, int Height, int Diameter, int Notice, bool GrowsDown) _shape;
    /// <summary>
    /// The shape <see cref="Shape"/> last cut the window to, in client-area pixels: the capsule, and "Finishing…"'s
    /// notice while it shows (null otherwise). The snapshots cut their picture to it, as the window region cuts the screen.
    /// </summary>
    internal (HudShapePart Capsule, HudShapePart? Notice)? ShapeParts { get; private set; }

    /// <summary>
    /// Cuts the window to the capsule: its client area (<paramref name="width"/> × <paramref name="height"/> physical
    /// pixels) with corners of <see cref="CornerDips"/>. With "Finishing…" (<paramref name="notice"/> pixels wide, 0
    /// without), the capsule at its usual height on its anchored side and the notice's own capsule, centred, on the
    /// other, with the gap between them cut away (WO-122).
    /// </summary>
    private void Shape(int width, int height, double scale, int notice)
    {
        var capsuleHeight = notice > 0 ? Math.Min(height, (int)Math.Round(HeightDips * scale)) : height;
        var diameter = Math.Min(capsuleHeight, (int)Math.Round(2 * CornerDips * scale));
        var growsDown = GrowsDown;
        var capsuleTop = notice > 0 && !growsDown ? height - capsuleHeight : 0;
        var noticeHeight = notice > 0 ? Math.Min(height - capsuleHeight, (int)Math.Round(FinishingDips * scale)) : 0;
        var noticeTop = growsDown ? height - noticeHeight : 0;
        var noticeLeft = (width - notice) / 2;
        ShapeParts = (new HudShapePart(0, capsuleTop, width, capsuleHeight, diameter),
                      notice > 0 && noticeHeight > 0 ? new HudShapePart(noticeLeft, noticeTop, notice, noticeHeight, noticeHeight) : null);
        if (_shape == (width, height, diameter, notice, growsDown)) return;
        _shape = (width, height, diameter, notice, growsDown);
        // A window region is in window coordinates, which start at the frame, not the client area.
        Win32.GetWindowRect(Hwnd, out var window);
        var client = new Win32.POINT();
        Win32.ClientToScreen(Hwnd, ref client);
        var x = client.X - window.Left;
        var y = client.Y - window.Top;
        var region = Win32.CreateRoundRectRgn(x, y + capsuleTop, x + width + 1, y + capsuleTop + capsuleHeight + 1, diameter, diameter);
        if (notice > 0 && region != 0)
        {
            var noticeRegion = Win32.CreateRoundRectRgn(x + noticeLeft, y + noticeTop, x + noticeLeft + notice + 1, y + noticeTop + noticeHeight + 1,
                                                        noticeHeight, noticeHeight);
            if (noticeRegion != 0)
            {
                CombineRgn(region, region, noticeRegion, RgnOr);
                Win32.DeleteObject(noticeRegion);
            }
        }
        // Once set, the region belongs to the window (which frees the one it had); only a refused one is ours to free.
        if (region != 0 && Win32.SetWindowRgn(Hwnd, region, true) == 0) Win32.DeleteObject(region);
    }

    /// <summary>Joins two regions into the first (the capsule and "Finishing…"'s notice, WO-122).</summary>
    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern int CombineRgn(nint destination, nint first, nint second, int mode);

    /// <summary>CombineRgn's union.</summary>
    private const int RgnOr = 2;

    private double EstimatedWidth() => _model.Phase switch
    {
        HudPhase.Recording or HudPhase.Working =>
            2 * (ButtonInsetDips + ButtonDips + GapDips) + WaveDips + (_model.Badge is { } badge ? 24 + badge.Length * 7 : 0),
        HudPhase.Copied { SavedToScratchpad: true } => 250,
        HudPhase.Copied => 170,
        HudPhase.Learned l => Math.Min(372, 150 + l.Terms.Length * 9),
        HudPhase.Answer a => Math.Min(372, 150 + a.Text.Length * 13),
        HudPhase.Spending s => Math.Min(372, 40 + s.Reminder.Message.Length * 13),
        HudPhase.Recovered => 372,
        HudPhase.Check c => Math.Min(MaxWidthDips, 120 + c.Note.Length * 13),
        HudPhase.Error e => Math.Min(372, 40 + e.Message.Length * 13),
        _ => 120,
    };

    /// <summary>A notice's height before XAML has measured it: about 13 dips per character, 18 per line.</summary>
    private double EstimatedHeight() => HudController.Message(_model.Phase) is { } message
        ? Math.Min(NoticeLines, Math.Ceiling(message.Length * 13 / NoticeWidthDips)) * 18
        : 0;

    /// <summary>
    /// Clicks never activate the capsule (the text field keeps focus). They fall through to what's below, except while
    /// the capsule takes them (<see cref="TakesClicks"/>).
    /// </summary>
    private nint Subclass(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (msg == Win32.WM_MOUSEACTIVATE) return Win32.MA_NOACTIVATE;
        if (msg == Win32.WM_NCHITTEST && !TakesClicks) return Win32.HTTRANSPARENT;
        return Win32.DefSubclassProc(hwnd, msg, wParam, lParam);
    }
}

/// <summary>
/// The ring round the capsule's ■ button, drawn by the compositor: an arc in the accent colour from the top, as far as
/// the work has got (see <see cref="ProcessingProgress"/>).
/// </summary>
internal sealed class ProgressArc
{
    private const float StrokeWidth = 2;

    /// <summary>Placeholder in the XAML tree that the ring is drawn on.</summary>
    public FrameworkElement Element { get; }

    private readonly CompositionEllipseGeometry _geometry;
    private readonly CompositionSpriteShape _shape;

    public ProgressArc(double size, Color color)
    {
        var host = new Border { Width = size, Height = size, IsHitTestVisible = false };
        Element = host;
        var compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
        var center = new Vector2((float)size / 2);
        _geometry = compositor.CreateEllipseGeometry();
        _geometry.Center = center;
        _geometry.Radius = center - new Vector2(StrokeWidth / 2 + 0.5f);
        _geometry.TrimEnd = 0;
        _shape = compositor.CreateSpriteShape(_geometry);
        _shape.StrokeBrush = compositor.CreateColorBrush(color);
        _shape.StrokeThickness = 0;
        _shape.StrokeStartCap = CompositionStrokeCap.Round;
        _shape.StrokeEndCap = CompositionStrokeCap.Round;
        // The compositor's ellipse starts at twelve o'clock and goes clockwise, as macOS' ring does: it isn't turned
        // (WO-191; a quarter turn back, which Direct2D's own ellipse would need, had it start at nine).
        var visual = compositor.CreateShapeVisual();
        visual.Size = new Vector2((float)size);
        visual.Shapes.Add(_shape);
        ElementCompositionPreview.SetElementChildVisual(host, visual);
    }

    public void SetProgress(double value)
    {
        var progress = double.IsFinite(value) ? (float)Math.Clamp(value, 0, 1) : 0;
        _geometry.TrimEnd = progress;
        // Nothing at all until it has started (a round cap would draw a dot).
        _shape.StrokeThickness = progress > 0.001f ? StrokeWidth : 0;
    }
}

/// <summary>
/// The capsule's 9 waveform bars (see <see cref="HudModel.Waveform"/>), dots while it's quiet, drawn and animated by
/// the compositor instead of XAML layout. A new level only starts short linear animations of each bar's rounded
/// rectangle, which the compositor interpolates at the display's refresh rate on its own thread, like the macOS bars'
/// <c>.animation(.easeOut(duration: 0.1))</c>.
/// (Resizing XAML shapes on every 40 ms level re-ran layout and re-rasterised each bar on the UI thread, and the
/// bars jumped in uneven steps.) Resting positions are snapped to physical pixels, as XAML layout rounding did.
/// </summary>
internal sealed class LevelBars
{
    private const int Count = 9;
    /// <summary>A bar at its shortest is as tall as it is wide: a dot.</summary>
    private const double BarWidth = 2.5, Spacing = 4, MaxHeight = 20, MinHeight = BarWidth;
    private static readonly TimeSpan AnimationDuration = TimeSpan.FromMilliseconds(100);

    /// <summary>Placeholder in the XAML row that the bars are drawn on.</summary>
    public FrameworkElement Element { get; }

    private readonly CompositionColorBrush _fill;
    private readonly CompositionSpriteShape[] _shapes = new CompositionSpriteShape[Count];
    private readonly CompositionRoundedRectangleGeometry[] _geometries = new CompositionRoundedRectangleGeometry[Count];
    private readonly Vector2KeyFrameAnimation _animation;
    private readonly float[] _levels = new float[Count];
    private readonly float[] _targetHeights = new float[Count];
    private double _scale;
    private float _barWidth;
    private int _totalPixels;

    public LevelBars()
    {
        var width = Count * BarWidth + (Count - 1) * Spacing;
        var host = new Border { Width = width, Height = MaxHeight, VerticalAlignment = VerticalAlignment.Center };
        Element = host;
        var compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
        _fill = compositor.CreateColorBrush(Colors.White);
        var visual = compositor.CreateShapeVisual();
        // A little wider than the placeholder so pixel snapping can never clip the last bar.
        visual.Size = new Vector2((float)width + 2, (float)MaxHeight + 2);
        for (var i = 0; i < Count; i++)
        {
            _geometries[i] = compositor.CreateRoundedRectangleGeometry();
            _shapes[i] = compositor.CreateSpriteShape(_geometries[i]);
            _shapes[i].FillBrush = _fill;
            visual.Shapes.Add(_shapes[i]);
        }
        ElementCompositionPreview.SetElementChildVisual(host, visual);

        // One template for every bar: StartAnimation copies it, so only the "target" parameter changes per start.
        // With no keyframe at 0 each animation starts from the bar's current (possibly still animating) value.
        _animation = compositor.CreateVector2KeyFrameAnimation();
        _animation.InsertExpressionKeyFrame(1f, "target", compositor.CreateLinearEasingFunction());
        _animation.Duration = AnimationDuration;

        SetScale(1);
    }

    public void SetColor(Color color) => _fill.Color = color;

    /// <summary>Lays the bars out on the physical pixel grid of <paramref name="scale"/> (DPI / 96).</summary>
    public void SetScale(double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0 || scale == _scale) return;
        _scale = scale;
        _totalPixels = Math.Max(1, (int)Math.Round(MaxHeight * scale));
        _barWidth = (float)(Math.Max(1, Math.Round(BarWidth * scale)) / scale);
        for (var i = 0; i < Count; i++)
        {
            _shapes[i].Offset = new Vector2((float)(Math.Round(i * (BarWidth + Spacing) * scale) / scale), 0);
            _geometries[i].CornerRadius = new Vector2(_barWidth / 2);
            Apply(i, animated: false);
        }
    }

    public void SetLevels(float[] levels, bool animated)
    {
        for (var i = 0; i < Count; i++)
        {
            var level = i < levels.Length ? levels[i] : 0;
            _levels[i] = float.IsFinite(level) ? Math.Clamp(level, 0, 1) : 0;
            Apply(i, animated);
        }
    }

    private void Apply(int i, bool animated)
    {
        // Height and top edge in whole pixels, centred like the XAML bars were.
        var pixels = Math.Clamp((int)Math.Round(Math.Max(MinHeight, _levels[i] * MaxHeight) * _scale), 1, _totalPixels);
        var top = Math.Round((_totalPixels - pixels) / 2.0);
        var height = (float)(pixels / _scale);
        var geometry = _geometries[i];
        if (!animated)
        {
            geometry.StopAnimation("Size");
            geometry.StopAnimation("Offset");
            geometry.Size = new Vector2(_barWidth, height);
            geometry.Offset = new Vector2(0, (float)(top / _scale));
            _targetHeights[i] = height;
            return;
        }
        if (height == _targetHeights[i]) return; // Nothing new: leave the running animation alone.
        _targetHeights[i] = height;
        _animation.SetVector2Parameter("target", new Vector2(_barWidth, height));
        geometry.StartAnimation("Size", _animation);
        _animation.SetVector2Parameter("target", new Vector2(0, (float)(top / _scale)));
        geometry.StartAnimation("Offset", _animation);
    }
}
