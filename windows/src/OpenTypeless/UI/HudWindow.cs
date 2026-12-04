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

// design-tokens: strict
//
// The capsule's colours are the HudColors tokens (DesignSystem.cs); text takes a TextRole, glyphs an IconSize.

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
            // The capsule went (if only for a moment): what comes up next is announced, as on macOS.
            _announced = null;
            Show(next.Phase, next.HideAfter);
            return;
        }
        var starts = phase is HudPhase.Recording && Model.Phase is not HudPhase.Recording;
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
    /// Tells Narrator what the capsule now shows, once per phase it starts showing and once it's on screen (a recording
    /// waiting to be placed is announced as it appears). Showing the same phase again says nothing; after the capsule has
    /// gone the same notice is announced again. The same rule as the macOS capsule's VoiceOver announcements.
    /// </summary>
    private void Announce()
    {
        if (_window is not { IsShown: true } window) return;
        var phase = Model.Phase;
        if (phase is HudPhase.Hidden || Equals(phase, _announced) || Announcement(phase) is not { } text) return;
        _announced = phase;
        window.Announce(text);
    }

    /// <summary>The text a notice shows (its length decides how long it stays up).</summary>
    internal static string? Message(HudPhase phase) => phase switch
    {
        HudPhase.Learned learned => L("已加入词汇表：", "Added to vocabulary: ") + learned.Terms,
        HudPhase.Answer answer => L("答案已复制：", "Answer copied: ") + answer.Text,
        HudPhase.Spending spending => spending.Reminder.Message,
        HudPhase.Error error => error.Message,
        _ => null,
    };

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

    /// <summary>Used by the UI snapshot tool.</summary>
    internal HudWindow Window => _window ??= new HudWindow(Model);
}

/// <summary>
/// The capsule: a small dark object, the same in light and dark mode and as on macOS (the <see cref="HudColors"/>
/// tokens): an opaque near-black fill, amber level bars, a crimson ↑ where the text will land and a crimson ring while
/// it's on its way, white notices with a coloured glyph. At the bottom of the screen unless the user picked the top or
/// the text cursor (General → Capsule position). Never takes focus, so the target text field stays focused for the
/// paste. Clicks go through to what's below, except on the capsule while it shows its ✕ and ↑ / ■ buttons.
/// </summary>
public sealed class HudWindow : Window
{
    private const double HeightDips = 44;
    /// <summary>Extra height for the live preview line above the waveform (below it when the capsule grows downwards).</summary>
    private const double PreviewDips = 26;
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
    /// <summary>
    /// The window is cut to a capsule at the usual height, and to a rounded rectangle with the same corners when a
    /// notice wraps or the preview shows (Windows itself would only round its corners by 8 pixels).
    /// </summary>
    private const double CornerDips = HeightDips / 2;
    /// <summary>The ✕ and ↑ / ■ circles, their inset from the ends, the room either side of the waveform, and its width.</summary>
    private const double ButtonDips = 26, ButtonInsetDips = 9, GapDips = 14, WaveDips = 64;

    private readonly HudModel _model;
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
    /// <summary>The phase drawn last, to see a recording start (and let the glow bloom).</summary>
    private HudPhase? _rendered;
    /// <summary>Animations are off (Settings → Accessibility → Visual effects), read as the capsule is drawn.</summary>
    private bool _reduced;
    private readonly TextBlock _preview = new()
    {
        MaxWidth = 380, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis,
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
        Title = "OpenTypeless HUD";
        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WindowHelpers.MakeFloating(this);
        // No frame at all: the window region cuts the capsule out, and Windows would otherwise still draw its thin border
        // (a white ring round the capsule).
        if (AppWindow.Presenter is OverlappedPresenter presenter) presenter.SetBorderAndTitleBar(false, false);
        var noBorder = Win32.DWMWA_COLOR_NONE;
        Win32.DwmSetWindowAttribute(Hwnd, Win32.DWMWA_BORDER_COLOR, ref noBorder, sizeof(uint)); // Windows 11 only
        WindowHelpers.AddExtendedStyle(Hwnd, Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST);
        _subclass = Subclass;
        Win32.SetWindowSubclass(Hwnd, _subclass, 1, 0);
        // No backdrop: the frame's opaque fill covers the whole client area, and the window region cuts it to the
        // capsule. (Mica showed the wallpaper, not the app behind the capsule.)
        SystemBackdrop = null;

        _bars = new LevelBars();
        _root.VerticalAlignment = VerticalAlignment.Stretch;
        // Always dark, whatever the app's theme; every colour in it is a fixed HudColors token. No hairline on Windows:
        // the window region would cut it unevenly.
        _frame.RequestedTheme = ElementTheme.Dark;
        _frame.Background = HudColors.Brush(HudColors.Fill);
        _frame.CornerRadius = new CornerRadius(CornerDips);
        AutomationProperties.SetName(_frame, "OpenTypeless");
        _frame.Children.Add(_root);
        Content = _frame;

        _model.PhaseChanged += Render;
        _model.LevelsChanged += UpdateLevels;
        _model.PreviewChanged += OnPreviewChanged;
        _model.BadgeChanged += Render;
        Ui.Style(_preview, TextRole.Body);
        _preview.Foreground = HudColors.Brush(HudColors.Text);
        _frame.ActualThemeChanged += (_, _) => OnThemeChanged();
        Render();
    }

    /// <summary>
    /// The theme changed while the capsule exists. Its colours are fixed tokens, but it is drawn again anyway, so
    /// anything fetched in code picks up the change.
    /// </summary>
    private void OnThemeChanged() => Render();

    /// <summary>
    /// Has Narrator say <paramref name="text"/> now (a UI Automation notification from the capsule), whatever has focus.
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
            // Never worth breaking the capsule over.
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

    /// <summary>Whether the capsule shows its ✕ and ↑ / ■ buttons (and so takes clicks on itself).</summary>
    private bool HasButtons => _model.Phase is HudPhase.Recording or HudPhase.Working;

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
        FrameworkElement row;
        if (HasButtons)
        {
            _root.Padding = new Thickness(ButtonInsetDips, 0, ButtonInsetDips, 0);
            row = Controls(working);
        }
        else
        {
            _root.Padding = new Thickness(16, 0, 16, 0);
            row = NoticeRow(phase);
        }
        if (ShowsPreview)
        {
            _preview.Text = _model.Preview;
            // On the side the capsule grows to: above the controls at the bottom of the screen, below them at the top.
            var stack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(GrowsDown ? row : _preview);
            stack.Children.Add(GrowsDown ? _preview : row);
            _root.Children.Add(stack);
        }
        else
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

        // A light grey circle on the dark capsule, with a white glyph.
        row.Children.Add(CircleButton(L("取消", "Cancel"), HudColors.Brush(HudColors.Control),
                                      Ui.Icon(Glyphs.Cancel, 10, HudColors.Brush(HudColors.Text)), _model.RequestCancel)); // token-exempt: icon

        var wave = new Grid { Width = WaveDips, Height = 20, VerticalAlignment = VerticalAlignment.Center };
        if (working)
        {
            wave.Children.Add(WaveDots());
        }
        else
        {
            _bars.SetColor(HudColors.Of(HudColors.Voice));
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
            // ■ in a grey circle, with a crimson ring filling round it as the text comes back.
            _ring = new ProgressArc(ButtonDips, HudColors.Of(HudColors.Caret));
            var stop = new Grid { Width = ButtonDips, Height = ButtonDips };
            stop.Children.Add(_ring.Element);
            stop.Children.Add(new Rectangle
            {
                Width = 9, Height = 9, RadiusX = 2, RadiusY = 2, Stroke = HudColors.Brush(HudColors.Text), StrokeThickness = 1.5,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            });
            send = CircleButton(L("停止", "Stop"), HudColors.Brush(HudColors.Control), stop, _model.RequestCancel);
        }
        else
        {
            // A white ↑ in a crimson circle: where the text will land.
            send = CircleButton(L("完成", "Done"), HudColors.Brush(HudColors.Caret),
                                Ui.Icon(Glyphs.ArrowUp, 12, new SolidColorBrush(Colors.White)), _model.RequestFinish); // token-exempt: icon
        }
        Grid.SetColumn(send, 2);
        row.Children.Add(send);
        return row;
    }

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
                row.Children.Add(Glyph(Glyphs.Page, HudColors.TextSecondary));
                row.Children.Add(Label(L("已复制，并存进草稿本", "Copied, and saved to Scratchpad")));
                break;
            case HudPhase.Copied:
                row.Children.Add(Glyph(Glyphs.Paste, HudColors.TextSecondary));
                row.Children.Add(Label(L("已复制到剪贴板", "Copied to clipboard")));
                break;
            case HudPhase.Learned:
                row.Children.Add(Glyph(Glyphs.Dictionary, HudColors.Voice, filled: true));
                row.Children.Add(Notice(HudController.Message(phase) ?? ""));
                break;
            case HudPhase.Answer:
                // The start of it; the whole answer is on the clipboard.
                row.Children.Add(Glyph(Glyphs.Message, HudColors.TextSecondary, filled: true));
                row.Children.Add(Notice(HudController.Message(phase) ?? ""));
                break;
            case HudPhase.Spending spending:
                var tint = spending.Reminder.Level == SpendLimit.Level.Reached ? HudColors.Danger : HudColors.Warning;
                row.Children.Add(Glyph(Glyphs.Money, tint, filled: true));
                row.Children.Add(Notice(spending.Reminder.Message));
                break;
            case HudPhase.Error error:
                row.Children.Add(Glyph(Glyphs.Warning, HudColors.Warning, filled: true));
                row.Children.Add(Notice(error.Message));
                break;
        }
        return row;
    }

    /// <summary>A notice's glyph, in one of the capsule's colours.</summary>
    private static FontIcon Glyph(string glyph, (uint Rgb, double Opacity) color, bool filled = false)
    {
        var icon = Ui.Icon(glyph, IconSize.Regular, HudColors.Brush(color), filled);
        icon.VerticalAlignment = VerticalAlignment.Center;
        return icon;
    }

    private bool ShowsPreview => _model.Phase is HudPhase.Recording && _model.Preview.Length > 0;
    private bool _previewShown;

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
    private static StackPanel WaveDots()
    {
        var dots = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 3.5, Height = 20,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        for (var i = 0; i < 3; i++)
        {
            var dot = new Ellipse { Width = 4, Height = 4, Fill = HudColors.Brush(HudColors.Text), VerticalAlignment = VerticalAlignment.Center };
            var index = i;
            dot.Loaded += (_, _) => Wave(dot, index);
            dots.Children.Add(dot);
        }
        return dots;
    }

    private static void Wave(UIElement dot, int index)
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
            animation.InsertKeyFrame(t, -amplitude * MathF.Sin(2 * MathF.PI * (t - index * lag)), linear);
        }
        animation.Duration = TimeSpan.FromSeconds(period);
        animation.IterationBehavior = AnimationIterationBehavior.Forever;
        visual.StartAnimation("Translation.Y", animation);
    }

    /// <summary>A notice's text: white on the capsule, in the body role with medium weight.</summary>
    private static TextBlock Label(string text)
    {
        var block = Ui.Text(text, TextRole.Body, HudColors.Brush(HudColors.Text));
        block.FontWeight = FontWeights.Medium;
        block.VerticalAlignment = VerticalAlignment.Center;
        return block;
    }

    /// <summary>The dictation's mode in the capsule ("→ EN"): a small light pill on the dark capsule.</summary>
    private static Border ModeBadge(string text)
    {
        var label = Ui.Text(text, TextRole.Caption, HudColors.Brush(HudColors.Text));
        label.FontWeight = FontWeights.SemiBold;
        label.VerticalAlignment = VerticalAlignment.Center;
        return new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(7, 1, 7, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Background = HudColors.Brush(HudColors.Control),
            Child = label,
        };
    }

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
        var heightDips = _previewShown ? HeightDips + PreviewDips : HeightDips;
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
        Shape(width, height, scale);
        _glow.Follow(_placed, scale);
    }

    private RectInt32 _placed;
    /// <summary>Anchored anew: placed even at the same spot, as a capsule shown again always was.</summary>
    private bool _moved;
    private (int Width, int Height, int Diameter) _shape;

    /// <summary>
    /// Cuts the window to the capsule: its client area (<paramref name="width"/> × <paramref name="height"/> physical
    /// pixels) with corners of <see cref="CornerDips"/>.
    /// </summary>
    private void Shape(int width, int height, double scale)
    {
        var diameter = Math.Min(height, (int)Math.Round(2 * CornerDips * scale));
        if (_shape == (width, height, diameter)) return;
        _shape = (width, height, diameter);
        // A window region is in window coordinates, which start at the frame, not the client area.
        Win32.GetWindowRect(Hwnd, out var window);
        var client = new Win32.POINT();
        Win32.ClientToScreen(Hwnd, ref client);
        var x = client.X - window.Left;
        var y = client.Y - window.Top;
        var region = Win32.CreateRoundRectRgn(x, y, x + width + 1, y + height + 1, diameter, diameter);
        // Once set, the region belongs to the window (which frees the one it had); only a refused one is ours to free.
        if (region != 0 && Win32.SetWindowRgn(Hwnd, region, true) == 0) Win32.DeleteObject(region);
    }

    private double EstimatedWidth() => _model.Phase switch
    {
        HudPhase.Recording or HudPhase.Working =>
            2 * (ButtonInsetDips + ButtonDips + GapDips) + WaveDips + (_model.Badge is { } badge ? 24 + badge.Length * 7 : 0),
        HudPhase.Copied { SavedToScratchpad: true } => 250,
        HudPhase.Copied => 170,
        HudPhase.Learned l => Math.Min(372, 150 + l.Terms.Length * 9),
        HudPhase.Answer a => Math.Min(372, 150 + a.Text.Length * 13),
        HudPhase.Spending s => Math.Min(372, 40 + s.Reminder.Message.Length * 13),
        HudPhase.Error e => Math.Min(372, 40 + e.Message.Length * 13),
        _ => 120,
    };

    /// <summary>A notice's height before XAML has measured it: about 13 dips per character, 18 per line.</summary>
    private double EstimatedHeight() => HudController.Message(_model.Phase) is { } message
        ? Math.Min(NoticeLines, Math.Ceiling(message.Length * 13 / NoticeWidthDips)) * 18
        : 0;

    /// <summary>
    /// Clicks never activate the capsule (the text field keeps focus). They fall through to what's below, except while
    /// the capsule shows its buttons.
    /// </summary>
    private nint Subclass(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (msg == Win32.WM_MOUSEACTIVATE) return Win32.MA_NOACTIVATE;
        if (msg == Win32.WM_NCHITTEST && !HasButtons) return Win32.HTTRANSPARENT;
        return Win32.DefSubclassProc(hwnd, msg, wParam, lParam);
    }
}

/// <summary>
/// The ring round the capsule's ■ button, drawn by the compositor: a crimson arc (<see cref="HudColors.Caret"/>) from the
/// top, as far as the work has got (see <see cref="ProcessingProgress"/>).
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
        // The ellipse starts at three o'clock: turned a quarter back, it starts at the top.
        _shape.CenterPoint = center;
        _shape.RotationAngleInDegrees = -90;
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
        _fill = compositor.CreateColorBrush(HudColors.Of(HudColors.Voice));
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
