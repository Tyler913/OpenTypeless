using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Input;
using OpenTypeless.Native;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;
using Windows.Graphics;

// design-tokens: strict
// design-spacing: strict

namespace OpenTypeless.UI;

/// <summary>
/// The panel shown when clicking the tray icon. It is sized to its content before it is shown and anchored to
/// the icon on whichever edge the taskbar is, and closes when it loses focus, like a macOS transient popover.
/// </summary>
public sealed class PopoverWindow : Window
{
    public const double WidthDips = 360;
    private const double MarginDips = 12;
    /// <summary>How far the content rises as it opens, from the taskbar's edge, as Windows 11's own flyouts.</summary>
    private const float EntranceDips = 16;
    /// <summary>How long it rises (decelerating), and how long it fades in over the start of that.</summary>
    private static readonly TimeSpan EntranceDuration = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan EntranceFade = TimeSpan.FromMilliseconds(83);
    /// <summary>At most one rebuild this often while it's open: a dictation that finishes sends several changes at once.</summary>
    private static readonly TimeSpan RefreshGap = TimeSpan.FromMilliseconds(100);

    private readonly SessionController _controller;
    private readonly Action<SettingsPage?> _openSettings;
    /// <summary>Opens the settings window landed on a setting (WO-104: Ask's "Set a key", a Fix), as Home's tiles and Fix land.</summary>
    private readonly Action<SettingsAnchor>? _openSettingsAt;
    private readonly Action _quit;
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly HistoryStore _history = HistoryStore.Shared;
    private readonly Grid _root = new();
    /// <summary>When the window is placed again: until its content's height is steady (WO-175).</summary>
    private readonly PanelFit _fit = new();
    /// <summary>The content above the band, and the band: their laid-out heights together are the panel's (WO-175).</summary>
    private FrameworkElement? _body, _footer;
    /// <summary>A placing is waiting its turn (<see cref="PlaceAgain"/>).</summary>
    private bool _placing;
    private Win32.RECT _anchor;
    private DateTimeOffset _hiddenAt = DateTimeOffset.MinValue;
    private string? _copiedId;
    private (Updater.UpdatePhase, bool) _updateState;
    /// <summary>The kind of state the on-device model was last in (downloading, ready…).</summary>
    private Type? _modelState;
    /// <summary>
    /// The window in front before the panel opened, where "Paste last dictation" goes; 0 when that was this app, the
    /// desktop or the taskbar (a click on the tray icon may already have made the taskbar the window in front).
    /// </summary>
    private nint _windowBefore;
    /// <summary>
    /// The executable of <see cref="_windowBefore"/> ("olk.exe"), read as the panel opens, for the "● in Outlook"
    /// beside the mode that runs there (WO-154); null when there was none or it can't be read.
    /// </summary>
    private string? _appBefore;
    /// <summary>Which screen edge the taskbar is on, for the side the content rises from (see <see cref="Place"/>).</summary>
    private TaskbarEdge _edge = TaskbarEdge.Bottom;
    /// <summary>Coalesces the refreshes asked for while it's open (see <see cref="RefreshIfOpen"/>).</summary>
    private readonly DispatcherQueueTimer _refresh;
    /// <summary>What the content was last built from (see <see cref="RenderKey"/>); a refresh with the same key is skipped.</summary>
    private string? _renderKey;
    /// <summary>The mode being pressed on or off, while the content is built again for it.</summary>
    private HomeMode? _turned;
    /// <summary>What starts once the content being built is in the window.</summary>
    private Action? _onceShown;
    /// <summary>Real rebuilds since launch, for the debug log.</summary>
    private int _renders;
    /// <summary>The head's live line while recording or processing, which <see cref="_tick"/> keeps current (round 9).</summary>
    private TextBlock? _liveLine;
    /// <summary>The recording's time beside the head's title, which <see cref="_tick"/> keeps current (WO-182).</summary>
    private TextBlock? _clock;
    /// <summary>Four times a second while the panel is open and a dictation under way: the live line's clock and stage.</summary>
    private readonly DispatcherQueueTimer _tick;

    private enum TaskbarEdge { Bottom, Top, Left, Right }

    public nint Hwnd { get; }
    public bool IsOpen { get; private set; }

    /// <summary>
    /// Snapshots only (<see cref="UISnapshots"/>): the state to draw instead of the controller's, held still as with
    /// animations off, so CI sees the recording and processing looks. Null in the app.
    /// </summary>
    internal SessionPhase? SnapshotState { get; init; }

    private SessionPhase State => SnapshotState ?? _controller.State;

    public PopoverWindow(SessionController controller, Action<SettingsPage?> openSettings, Action quit,
                         Action<SettingsAnchor>? openSettingsAt = null)
    {
        _controller = controller;
        _openSettings = openSettings;
        _openSettingsAt = openSettingsAt;
        _quit = quit;
        Title = "OpenTypeless";
        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WindowHelpers.MakeFloating(this);
        SystemBackdrop = new DesktopAcrylicBackdrop();
        // The settings pages' control colours: a button filled and borderless.
        if (Sheet.PageResources() is { } sheet) _root.Resources.MergedDictionaries.Add(sheet);
        Content = _root;
        // The entrance moves the content's Translation, which the layout never sets (unlike Offset).
        ElementCompositionPreview.SetIsTranslationEnabled(_root, true);
        _refresh = DispatcherQueue.CreateTimer();
        _refresh.Interval = RefreshGap;
        _refresh.IsRepeating = false;
        _refresh.Tick += (_, _) =>
        {
            if (IsOpen) Render(force: false);
        };
        _tick = DispatcherQueue.CreateTimer();
        _tick.Interval = TimeSpan.FromMilliseconds(250);
        _tick.IsRepeating = true;
        _tick.Tick += (_, _) => UpdateLiveLine();
        _root.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Escape) Dismiss();
        };

        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated && IsOpen) Dismiss();
        };
        AppWindow.Closing += (_, e) =>
        {
            if (WindowHelpers.Quits) return;
            e.Cancel = true;
            Dismiss();
        };
        // The Brand brushes are resolved as the content is built, so a theme switch while it's open builds it again.
        _root.ActualThemeChanged += (_, _) => RefreshIfOpen();
        _controller.StateChanged += RefreshIfOpen;
        // The modes' switches and Clean-up's strength, changed here or in Settings (only a change the panel shows rebuilds it).
        _settings.PropertyChanged += (_, _) => RefreshIfOpen();
        _controller.InsertionChanged += RefreshIfOpen;
        _history.Changed += RefreshIfOpen;
        // The on-device model's download: only its start and end change what's shown, not each percent.
        SpeechModel.Shared.Store.Changed += () =>
        {
            var state = SpeechModel.Shared.Store.State.GetType();
            if (state == _modelState) return;
            _modelState = state;
            DispatcherQueue.TryEnqueue(RefreshIfOpen);
        };
        // Download progress doesn't show here, so only a new phase (or a pending install) needs a rebuild.
        Updater.Shared.Changed += () =>
        {
            var state = (Updater.Shared.Phase, Updater.Shared.InstallPending);
            if (state == _updateState) return;
            _updateState = state;
            RefreshIfOpen();
        };
    }

    /// <summary>A click on the tray icon: open, or close if it's open (the click itself closes it first).</summary>
    public void Toggle(Win32.RECT anchor)
    {
        Services.AppLog.Debug("popover", $"toggle (open: {IsOpen}, anchor {anchor.Left},{anchor.Top})");
        if (IsOpen || DateTimeOffset.Now - _hiddenAt < TimeSpan.FromMilliseconds(300))
        {
            if (IsOpen) Dismiss();
            return;
        }
        Open(anchor);
    }

    public void Open(Win32.RECT anchor)
    {
        _anchor = anchor;
        _windowBefore = WindowBeforeTray();
        _appBefore = _windowBefore != 0 && FocusProbe.ExecutablePath(_windowBefore) is { } path ? System.IO.Path.GetFileName(path) : null;
        IsOpen = true;
        Render(force: true);
        // Unseen until it has its final height: a row's template is applied, and its fonts are final, only once it's in a live
        // window, so the height measured before the first opening is short, and on a slow PC the panel stood there with a
        // scroll bar until the next layout. The layout is the one that comes anyway, done now rather than a moment later.
        Conceal(true);
        try
        {
            AppWindow.Show();
            Activate();
            _root.UpdateLayout();
            Place();
        }
        finally
        {
            Conceal(false);
        }
        ForegroundHelper.Bring(Hwnd);
        Enter();
        // Again once this turn is over, should anything still have changed; later changes are caught by the content's own
        // SizeChanged (WO-175). At the same height it does nothing.
        PlaceAgain();
    }

    /// <summary>
    /// Keeps the window out of sight while it's shown (DWM's cloak): it's there for the layout, the focus and the front, and
    /// nothing of it is drawn on the screen. Where the system refuses, it's simply seen a moment earlier.
    /// </summary>
    private void Conceal(bool concealed)
    {
        var value = concealed ? 1 : 0;
        Win32.DwmSetWindowAttribute(Hwnd, Win32.DWMWA_CLOAK, ref value, sizeof(int));
    }

    /// <summary>
    /// Places the window again shortly, once for any number of calls, if the content's height isn't the one it was placed
    /// for (<see cref="PanelFit"/>, WO-175). Not in the middle of a layout, which called it. The taskbar's edge stays where
    /// it is: the panel only grows or shrinks away from it.
    /// </summary>
    private void PlaceAgain()
    {
        if (_placing) return;
        _placing = DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            _placing = false;
            if (IsOpen) Place();
        });
    }

    /// <summary>
    /// The content's height in DIPs: as it's laid out, or measured while it isn't yet. The measure can be short: a row
    /// whose template isn't applied measures nothing.
    /// </summary>
    internal double ContentHeight()
    {
        if (_body is { ActualHeight: > 0 } body && _footer is { ActualHeight: > 0 } footer) return body.ActualHeight + footer.ActualHeight;
        _root.Measure(new Windows.Foundation.Size(WidthDips, double.PositiveInfinity));
        return _root.DesiredSize.Height > 1 ? _root.DesiredSize.Height : 460;
    }

    /// <summary>The height of the window's client area in DIPs, as it's placed (the snapshots' log, WO-175).</summary>
    internal double PlacedHeight => AppWindow.ClientSize.Height / (_root.XamlRoot?.RasterizationScale is { } scale and > 0 ? scale : 1);

    /// <summary>
    /// The window in front before the tray icon was clicked, where "Paste last dictation" goes, from the panel and from
    /// the tray's menu alike (<see cref="TrayMenu"/>); 0 when that was this app, the desktop or the taskbar (a click on
    /// the tray icon may already have made the taskbar the window in front).
    /// </summary>
    public static nint WindowBeforeTray()
    {
        var front = Win32.GetForegroundWindow();
        Win32.GetWindowThreadProcessId(front, out var owner);
        return owner == (uint)Environment.ProcessId
               || Win32.ClassName(front) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW"
            ? 0 : front;
    }

    public void Dismiss()
    {
        if (!IsOpen) return;
        Services.AppLog.Debug("popover", "dismiss");
        IsOpen = false;
        _refresh.Stop();
        _tick.Stop();
        _hiddenAt = DateTimeOffset.Now;
        // Instant, as Windows 11's flyouts go when dismissed by a click elsewhere.
        AppWindow.Hide();
    }

    /// <summary>
    /// Something it shows may have changed: rebuilt at most once per <see cref="RefreshGap"/>, and only if the
    /// <see cref="RenderKey"/> differs from the last build's.
    /// </summary>
    private void RefreshIfOpen()
    {
        if (!DispatcherQueue.HasThreadAccess)
        {
            DispatcherQueue.TryEnqueue(RefreshIfOpen);
            return;
        }
        if (!IsOpen || _refresh.IsRunning) return;
        _refresh.Start();
    }

    /// <summary>Builds the content again (always when <paramref name="force"/>, else only if its key changed) and refits.</summary>
    private void Render(bool force)
    {
        var key = RenderKey();
        if (!force && key == _renderKey) return;
        _renderKey = key;
        _renders++;
        Services.AppLog.Debug("popover", $"render {_renders}" + (force ? " (open)" : ""));
        _root.Children.Clear();
        _liveLine = null;
        _clock = null;
        _fit.Restart();
        _root.Children.Add(BuildContent());
        // The live line ticks while a dictation is under way (never in the snapshots, which hold their frame still).
        if (IsOpen && _liveLine != null && SnapshotState == null) _tick.Start();
        else _tick.Stop();
        // In a window that has been open before, the new content is laid out now, templates and all, so that it's placed once,
        // for its real height; before the first opening there's only a measure (ContentHeight), which Open corrects.
        if (_root.IsLoaded) _root.UpdateLayout();
        _onceShown?.Invoke();
        _onceShown = null;
        Place();
    }

    /// <summary>
    /// Everything the content is built from that can change while it's open: the state, the newest records (ids, a hash of
    /// their text, the newest one's status) and their count, the last insertion, the theme, the language, the warnings
    /// (setup issues, the update, the on-device model), today's and this month's figures, the row showing its check, and
    /// the day (the Recent rows' stamps turn at midnight).
    /// </summary>
    private string RenderKey() => RenderKey(_settings.PolishStrength);

    /// <summary>The same, were Clean-up's strength <paramref name="strength"/>.</summary>
    private string RenderKey(PolishStrength strength)
    {
        var records = _history.Records;
        // Each shown record by its text's hash, not its length: an edit that keeps the length (a redo, a style rewrite)
        // still redraws its row. string.GetHashCode is per process, which is all a key compared in this process needs.
        var shown = string.Join(",", records.Where(r => r.OutputText.Length > 0).Take(RecentRows).Select(r => r.Id + ":" + r.OutputText.GetHashCode()));
        var newest = records.FirstOrDefault();
        var issues = string.Join("|", SetupIssues.Current(_settings).Select(issue => issue.Text));
        var updater = Updater.Shared;
        var today = UsageFormat.Today(UsageStore.Shared.Ledger.Today(UsageStore.Today), _settings.TypingWordsPerMinute) ?? "";
        var spend = UsageStore.Shared.MonthlySpend is { } month ? UsageFormat.Spend(month.Spent) + "/" + UsageFormat.Spend(month.Limit) : "";
        return string.Join("\u001F",
            State, records.Count, newest?.Id ?? "", newest?.Status.ToString() ?? "", shown, _controller.LastInsertion != null,
            _root.ActualTheme, TypelessCore.Localization.Resolved, issues, updater.Phase, updater.InstallPending,
            updater.Update?.Version.ToString() ?? "", _modelState?.Name ?? "", today, spend, _copiedId ?? "", DateTime.Today.Ticks,
            // The modes (round 9) and the key their captions name.
            _settings.TranslationEnabled, _settings.TranslationLanguage, _settings.TranslationOtherLanguage, _settings.CommandModeEnabled,
            _settings.CommandChord, _settings.LivePreview, strength, _settings.Hotkey.DisplayName,
            // Your modes (WO-154): the count, the modes listed with their keys, and what the app in front runs.
            _settings.CustomModes.Count, YourModesKey(), FrontMode() is { } front ? front.Mode.Id + ":" + front.AppName : "",
            _settings.Shortcut(ShortcutAction.Ask)?.DisplayName ?? "");
    }

    /// <summary>
    /// The rows of your own modes as a key for <see cref="RenderKey"/>: each mode's ID, name and keys.
    /// </summary>
    private string YourModesKey()
    {
        var listed = PanelModeList.Rows(_settings.CustomModes, _settings.CustomModeSlots);
        return string.Join("|", listed
            .Select(mode => mode.Id + ":" + mode.Name + ":" + string.Join("+", ModeKeys(mode) ?? Array.Empty<string>())));
    }

    /// <summary>The caps of the key of <paramref name="listed"/>'s slot, as Modes shows them; null with no key.</summary>
    private IReadOnlyList<string>? ModeKeys(CustomMode listed)
    {
        if (_settings.SlotOf(listed.Id) is not { } slot || ShortcutActions.CustomMode(slot) is not { } action) return null;
        return _settings.Shortcut(action)?.KeyCaps;
    }

    /// <summary>The app in front in the snapshots: the sample Outlook profile's, which runs Email reply in the seeded scenarios.</summary>
    private const string SnapshotFrontApp = "olk.exe";

    /// <summary>
    /// The content rises <see cref="EntranceDips"/> from the taskbar's edge and fades in, as Windows 11's own flyouts
    /// (Quick Settings, Volume) do: by Composition on the content, since moving the window itself isn't animated. Not
    /// with animations off, and not in the snapshots.
    /// </summary>
    private void Enter()
    {
        if (Motion.Reduced || SnapshotState != null || Program.SnapshotDirectory != null) return;
        var visual = ElementCompositionPreview.GetElementVisual(_root);
        var compositor = visual.Compositor;
        var from = _edge switch
        {
            TaskbarEdge.Top => new Vector3(0, -EntranceDips, 0),
            TaskbarEdge.Left => new Vector3(-EntranceDips, 0, 0),
            TaskbarEdge.Right => new Vector3(EntranceDips, 0, 0),
            _ => new Vector3(0, EntranceDips, 0),
        };
        // Windows' decelerate curve for things coming in.
        var decelerate = compositor.CreateCubicBezierEasingFunction(new Vector2(0, 0), new Vector2(0, 1));
        var rise = compositor.CreateVector3KeyFrameAnimation();
        rise.InsertKeyFrame(0f, from);
        rise.InsertKeyFrame(1f, Vector3.Zero, decelerate);
        rise.Duration = EntranceDuration;
        visual.StartAnimation("Translation", rise);
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f, compositor.CreateLinearEasingFunction());
        fade.Duration = EntranceFade;
        visual.StartAnimation("Opacity", fade);
    }

    /// <summary>
    /// Pins the window to the content's height and anchors it to the tray icon, unless it's placed for that height already
    /// (WO-175).
    /// </summary>
    private void Place()
    {
        var heightDips = ContentHeight();
        if (!_fit.Places(heightDips)) return;
        Services.AppLog.Debug("popover", $"placed for {heightDips:0.#} DIP");
        var center = new Win32.POINT { X = (_anchor.Left + _anchor.Right) / 2, Y = (_anchor.Top + _anchor.Bottom) / 2 };
        var (work, monitor, scale) = WindowHelpers.MonitorAt(center);
        var width = (int)Math.Round(WidthDips * scale);
        // Never taller than the space above the taskbar.
        var height = PanelFit.Pixels(heightDips, scale, most: work.Bottom - work.Top - (int)(40 * scale));
        var margin = (int)Math.Round(MarginDips * scale);

        int x, y;
        if (work.Bottom < monitor.Bottom) // taskbar at the bottom (the usual place)
        {
            x = center.X - width / 2;
            y = work.Bottom - margin - height;
            _edge = TaskbarEdge.Bottom;
        }
        else if (work.Top > monitor.Top) // top
        {
            x = center.X - width / 2;
            y = work.Top + margin;
            _edge = TaskbarEdge.Top;
        }
        else if (work.Left > monitor.Left) // left
        {
            x = work.Left + margin;
            y = center.Y - height / 2;
            _edge = TaskbarEdge.Left;
        }
        else if (work.Right < monitor.Right) // right
        {
            x = work.Right - margin - width;
            y = center.Y - height / 2;
            _edge = TaskbarEdge.Right;
        }
        else // auto-hidden taskbar: assume the bottom
        {
            x = center.X - width / 2;
            y = work.Bottom - margin - height;
            _edge = TaskbarEdge.Bottom;
        }
        x = Math.Clamp(x, work.Left + margin, work.Right - margin - width);
        y = Math.Clamp(y, work.Top + margin, Math.Max(work.Top + margin, work.Bottom - margin - height));
        WindowHelpers.PlaceClient(this, new RectInt32(x, y, width, height));
    }

    // MARK: Content

    private FrameworkElement BuildContent()
    {
        // Round 9 (§4.10), as on macOS: the head, what needs fixing, the last three dictations with today's figures beside their
        // name (WO-193: the part used most, so it's right under the head), the modes and Clean-up, this month's spend, and
        // the band of commands along the bottom. 4.10: no boxes: the parts are told apart by their labels and the room
        // between, and share one left edge (a dark card at the head shouted over the rest). The foot alone has a ground of
        // its own, a step off the panel, as the commands of the system's own flyouts.
        // At the top, not stretched: its height is then the content's own, whatever the window's is (WO-175).
        var stack = new StackPanel
        {
            Spacing = PartGap, Padding = new Thickness(Space.L, Space.L, Space.L, PartGap), Width = WidthDips,
            VerticalAlignment = VerticalAlignment.Top,
        };
        stack.Children.Add(Head());
        if (Warnings() is { } warnings) stack.Children.Add(warnings);
        if (Recent() is { } recent) stack.Children.Add(recent);
        stack.Children.Add(Modes());
        if (SpendModule() is { } spend) stack.Children.Add(spend);
        // The scroll viewer takes the initial focus, so no row opens with a keyboard focus ring.
        var scroll = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsTabStop = true };
        scroll.Loaded += (_, _) => scroll.Focus(FocusState.Programmatic);
        stack.Children.Add(CleanUp());
        // The commands in a band along the bottom, as in Windows 11's own tray flyouts (Quick Settings, Volume): on the page's
        // ground, out to the panel's three edges, its first and last glyph on the panel's own edge lines.
        var footer = new Border
        {
            Height = FootHeight,
            Background = Sheet.PageBrush,
            BorderBrush = Sheet.RuleBrush,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(Space.L - BandGlyphInset, 0, Space.L - BandGlyphInset, 0),
            Child = Band(),
        };
        var grid = new Grid { Width = WidthDips, Background = Sheet.PanelBrush };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(scroll);
        Grid.SetRow(footer, 1);
        grid.Children.Add(footer);
        // Rows that get their templates late, a line that wraps: the window follows its content's height (WO-175).
        _body = stack;
        _footer = footer;
        stack.SizeChanged += (_, _) => PlaceAgain();
        footer.SizeChanged += (_, _) => PlaceAgain();
        return grid;
    }

    /// <summary>The panel's sizes (round 9 §4.10), as macOS' <c>PanelMetrics</c>.</summary>
    private const double BandButtonSide = 28;
    /// <summary>From a band button's edge to its glyph's: how far the button reaches past the line its glyph stands on.</summary>
    private const double BandGlyphInset = (BandButtonSide - IconSize.Medium) / 2;
    private const double FootHeight = 44;
    /// <summary>Between two parts; inside one, the label is <see cref="Space.XS"/> over its rows, which have air of their own.</summary>
    private const double PartGap = Space.L + Space.XS;
    /// <summary>A row of Recent and of Modes.</summary>
    private const double ListRowHeight = 32;
    /// <summary>The box a mode's glyph stands in, and the disc it stands on when the mode is on.</summary>
    private const double GlyphBox = 24;
    /// <summary>How large the disc starts, of its size, as a mode is switched on. As macOS.</summary>
    private const float DiscFrom = 0.6f;
    /// <summary>The room a mode's texts have beside its glyph.</summary>
    private const double ModeTextRoom = WidthDips - 2 * Space.L - GlyphBox - Space.S;
    /// <summary>The side of the dot beside the mode that the app in front runs (WO-160), as macOS'.</summary>
    private const double MarkDot = 6;
    private const double HoldMark = 40;
    private const int RecentRows = 3;

    /// <summary>
    /// What the app is doing, as the panel's own title: the app's mark in a circle, coloured by the state (ink at rest, amber
    /// bars while recording, a crimson caret and ring while processing), how to dictate and the live line
    /// (<see cref="LiveLine"/>), and Settings at the end. 4.10: in place of a row with the app's name and a card under it;
    /// whoever opened the panel knows whose it is.
    ///
    /// WO-182: it's as tall in every state, so nothing under it moves under the pointer when a recording starts: every line
    /// it can show is laid out in it, unseen, and what's true now stands in the middle of that. As macOS' head.
    /// </summary>
    private FrameworkElement Head()
    {
        var text = new Grid { VerticalAlignment = VerticalAlignment.Center };
        var key = _settings.Hotkey.DisplayName;
        string[] every = [RestLine, RecordingLine(false, key), RecordingLine(true, key), ProcessingLine(false), ProcessingLine(true)];
        foreach (var line in every) text.Children.Add(Unseen(HoldColumn(HoldTitle(), LiveText(line))));

        FrameworkElement title = HoldTitle();
        if (State != SessionPhase.Idle)
        {
            // As tall as the row with the keycap.
            FrameworkElement now = State == SessionPhase.Recording
                ? RecordingTitle() : Ui.Text(L("处理中", "Processing"), TextRole.Headline);
            now.VerticalAlignment = VerticalAlignment.Center;
            title = new Grid { Children = { Unseen(title), now } };
        }
        var tip = LiveText(LiveLine());
        if (State != SessionPhase.Idle) _liveLine = tip;
        var column = HoldColumn(title, tip);
        column.VerticalAlignment = VerticalAlignment.Center;
        text.Children.Add(column);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(StatusMark(State, still: SnapshotState != null, Brand.ThemeOf(_root)));
        text.Margin = new Thickness(Space.M, 0, Space.S, 0);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        var settings = BandCommand(Glyphs.Settings, L("设置", "Settings"));
        settings.VerticalAlignment = VerticalAlignment.Center;
        // Its glyph on the panel's edge line.
        settings.Margin = new Thickness(0, 0, -BandGlyphInset, 0);
        settings.Click += (_, _) =>
        {
            Dismiss();
            _openSettings(null);
        };
        Grid.SetColumn(settings, 2);
        grid.Children.Add(settings);
        return grid;
    }

    /// <summary>The head's two lines, one under the other.</summary>
    private static StackPanel HoldColumn(FrameworkElement title, TextBlock line) =>
        new() { Spacing = Space.XS, Children = { title, line } };

    /// <summary>Takes its room and nothing else: not seen, not heard, not under the pointer (the snapshots' audit skips it).</summary>
    private static FrameworkElement Unseen(FrameworkElement element)
    {
        element.Opacity = 0;
        element.IsHitTestVisible = false;
        foreach (var part in Parts(element))
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(part, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return element;
    }

    /// <summary><paramref name="element"/> and what's in it.</summary>
    private static IEnumerable<FrameworkElement> Parts(FrameworkElement element)
    {
        yield return element;
        IEnumerable<UIElement?> inside = element switch
        {
            Panel panel => panel.Children,
            UserControl control => [control.Content],
            Border border => [border.Child],
            _ => [],
        };
        foreach (var child in inside.OfType<FrameworkElement>())
        {
            foreach (var part in Parts(child)) yield return part;
        }
    }

    /// <summary>"Hold Right Alt and speak". Space.S each side of the keycap, so it reads as a key in the sentence.</summary>
    private StackPanel HoldTitle() => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = Space.S,
        Children =
        {
            Centered(Ui.Text(L("按住", "Hold"), TextRole.Headline)),
            new KeyCaps { Caps = _settings.Hotkey.KeyCaps, VerticalAlignment = VerticalAlignment.Center },
            Centered(Ui.Text(L("说话", "and speak"), TextRole.Headline)),
        },
    };

    /// <summary>
    /// "Recording 0:07" in the voice's amber, as the bars beside it, and the time so far (WO-182: beside the title, so the
    /// live line under it is as short as at rest).
    /// </summary>
    private StackPanel RecordingTitle()
    {
        // Segoe UI's figures are tabular already.
        _clock = Ui.Text(Clock(), TextRole.Headline, Sheet.SecondaryBrush);
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Space.S,
            Children = { Ui.Text(L("录音中", "Recording"), TextRole.Headline, Brand.VoiceBrush), _clock },
        };
    }

    /// <summary>The live line's text: never scaled, on two lines when it needs them, broken after its "·" (WO-182).</summary>
    private static TextBlock LiveText(string line)
    {
        var text = Ui.Text(ListLine.OnTwoLines(line), TextRole.Caption, Sheet.SecondaryBrush, wrap: true);
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.MaxLines = 2;
        return text;
    }

    /// <summary>"Today · 433 words · 1 min saved", beside Recent's name; null before the day's first dictation.</summary>
    private string? TodayLine() =>
        UsageFormat.Today(UsageStore.Shared.Ledger.Today(UsageStore.Today), _settings.TypingWordsPerMinute) is { } summary
            ? L("今天", "Today") + " · " + summary : null;

    /// <summary>
    /// The head's live line (round 9 judge, must-fix): it says what's true now. At rest how a tap starts hands-free;
    /// while recording how to finish ("Release to finish", or "Tap Right Alt to finish" hands-free); while processing the
    /// real stage ("Transcribing…", then "Cleaning up…"). Esc cancels in each.
    /// </summary>
    private string LiveLine()
    {
        var still = SnapshotState != null;
        return State switch
        {
            SessionPhase.Recording => RecordingLine(!still && _controller.IsHandsFree, _settings.Hotkey.DisplayName),
            SessionPhase.Processing => ProcessingLine(!still && _controller.Hud.Model.Progress.IsCleaningUp),
            _ => RestLine,
        };
    }

    /// <summary>"0:07", the time so far of the recording under way; empty while it isn't known.</summary>
    private string Clock()
    {
        var elapsed = SnapshotState != null ? TimeSpan.FromSeconds(7) : DateTimeOffset.Now - PanelClock.RecordingSince;
        if (elapsed is not { } time) return "";
        var seconds = Math.Max(0, (int)time.TotalSeconds);
        return $"{seconds / 60}:{seconds % 60:00}";
    }

    /// <summary>The live line and the recording's time again, on the panel's tick.</summary>
    private void UpdateLiveLine()
    {
        if (!IsOpen || _liveLine == null)
        {
            _tick.Stop();
            return;
        }
        var line = ListLine.OnTwoLines(LiveLine());
        if (_liveLine.Text != line) _liveLine.Text = line;
        if (_clock != null && Clock() is var time && _clock.Text != time) _clock.Text = time;
    }

    private static string RestLine => L("轻点一下进入免手持 · Esc 取消", "Tap once for hands-free · Esc to cancel");

    /// <summary>"Release to finish · Esc to cancel"; hands-free "Tap Right Alt to finish · Esc to cancel".</summary>
    private static string RecordingLine(bool handsFree, string key) =>
        (handsFree ? L($"轻点 {key} 结束", $"Tap {key} to finish") : L("松开结束", "Release to finish")) + " · " + L("Esc 取消", "Esc to cancel");

    /// <summary>"Transcribing… · Esc to cancel", then "Cleaning up… · Esc to cancel".</summary>
    private static string ProcessingLine(bool cleaningUp) =>
        (cleaningUp ? L("正在整理…", "Cleaning up…") : L("正在转写…", "Transcribing…")) + " · " + L("Esc 取消", "Esc to cancel");

    /// <summary>
    /// The modes as one list, a line each: the four built in, in Home's order (<see cref="HomePage.PanelModes"/>, WO-106: one
    /// list for both), then your own. Names down one edge, keys and states down the other, and a mode that's on has its glyph
    /// on a disc of solid ink, so what's on is counted without reading. "All modes ›" at the label's end opens Modes (WO-193).
    /// As on macOS.
    /// </summary>
    private FrameworkElement Modes()
    {
        var rows = new StackPanel();
        foreach (var mode in HomePage.PanelModes) rows.Children.Add(mode == HomeMode.Ask ? AskRow() : SwitchRow(mode));

        // The speaker's own, at most PanelModeList.Most, the one that the app in front runs among them. With none made, "New
        // mode" (WO-182); with some made and none on, nothing: "All modes ›" opens the same list.
        var front = FrontMode();
        var listed = PanelModeList.Shown(PanelModeList.Rows(_settings.CustomModes, _settings.CustomModeSlots), front?.Mode.Id);
        var own = new StackPanel { Margin = new Thickness(0, Space.S, 0, 0) };
        foreach (var mode in listed) own.Children.Add(OwnModeRow(mode, front is { } here && here.Mode.Id == mode.Id ? here.AppName : null));
        if (_settings.CustomModes.Count == 0) own.Children.Add(NewModeRow());
        if (own.Children.Count > 0) rows.Children.Add(own);
        return Part(PartLabel(HomeModes.SectionTitle, AllModes()), rows);
    }

    /// <summary>"All modes ›" at the end of Modes' label: Modes › Modes, where the others are and a new one is made.</summary>
    private Button AllModes()
    {
        var title = L("全部模式", "All modes");
        var button = new Button
        {
            Content = Ui.Text(title + "\u00A0›", TextRole.Caption, Sheet.SecondaryBrush),
            MinHeight = 0,
            MinWidth = 0,
            // The text on the label's line and the panel's edge line, with a target round it that takes no room.
            Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
            Margin = new Thickness(0, -Space.XS, -Space.S, -Space.XS),
        };
        PaintRow(button);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, title);
        ToolTipService.SetToolTip(button, L("在「模式」里设置", "Set in Modes"));
        button.Click += (_, _) =>
        {
            Dismiss();
            OpenLanded(YourModesAnchor);
        };
        return button;
    }

    /// <summary>
    /// Ask (WO-98: a mode, not a hidden shortcut): its keys, and a click asks hands-free, the recording ending with the Ask
    /// key or the capsule's ↑ and the answer in its card (see SessionController.AskRequested). With no key yet, "Set a key"
    /// opens Ask's page in Modes, as Home's tile does (WO-104, WO-194). Never "on": it's an action.
    /// </summary>
    private Button AskRow()
    {
        var askKeys = _settings.Shortcut(ShortcutAction.Ask);
        var ask = ModeRow(HomeMode.Ask.Glyph(), HomeMode.Ask.Title(), askKeys?.DisplayName ?? HomeModes.SetAKey);
        // Not during a dictation, and then it fades as the band's commands do.
        ask.IsEnabled = askKeys is null || State == SessionPhase.Idle;
        ask.Opacity = ask.IsEnabled ? 1 : 0.4;
        ask.Click += (_, _) =>
        {
            Dismiss();
            if (askKeys is not null) _controller.AskRequested();
            else OpenLanded(HomeMode.Ask.Anchor());
        };
        return ask;
    }

    /// <summary>
    /// A mode that a click switches on or off: its key at the end while it's on, else "Off". Translate says where it
    /// translates into beside its name, on or off (WO-204: what has room).
    /// </summary>
    private Button SwitchRow(HomeMode mode)
    {
        var on = HomePage.ModeOn(mode, _settings);
        var state = on ? L("开", "On") : L("关", "Off");
        var (keys, added) = SwitchKeys(mode);
        var end = on ? keys : state;
        string? target = null;
        if (mode == HomeMode.Translate && Target() is { } into)
        {
            (target, end) = into.PanelWords(on ? [keys, added] : [state], Localization.Resolved, (beside, last) =>
                TextWidth(mode.Title(), TextRole.Body) + Space.S + TextWidth(beside, TextRole.Caption)
                    + Space.M + TextWidth(last, TextRole.Caption) <= ModeTextRoom);
            keys = TypelessCore.TranslationTarget.ChordCaption(keys, into.LocalizedName());
        }
        var beside = target is null ? null : Ui.Text(target, TextRole.Caption, Sheet.SecondaryBrush);
        var row = ModeRow(mode.Glyph(), mode.Title(), end, state + " · " + keys, on,
                          beside, beside is null ? 0 : TextWidth(beside.Text, TextRole.Caption), turned: mode == _turned);
        row.Click += (_, _) =>
        {
            HomePage.SetMode(mode, !HomePage.ModeOn(mode, _settings), _settings);
            _turned = mode;
            Render(force: false);
            _turned = null;
        };
        return row;
    }

    /// <summary>What a switch is used with, and the part of it that's added to the dictation key: "Right Alt + Shift", "+ Shift"; for Live preview its one line.</summary>
    private (string Keys, string Added) SwitchKeys(HomeMode mode)
    {
        if (mode.FixedCaption() is { } line) return (line, line);
        var chord = (mode == HomeMode.Translate ? _settings.TranslationChord : _settings.CommandChord).KeyCap();
        return (_settings.Hotkey.DisplayName + " + " + chord, "+ " + chord);
    }

    /// <summary>Where a translation goes; null when no language is set.</summary>
    private TypelessCore.TranslationTarget? Target() =>
        TypelessCore.TranslationTarget.From(_settings.TranslationLanguage == AppSettings.OtherTranslationLanguage
            ? _settings.TranslationOtherLanguage : _settings.TranslationLanguage);

    /// <summary>
    /// One of the speaker's own modes (WO-154): its own picture, as in Modes, and its key; a click opens its page there. The
    /// one that the app in front runs says so beside its name, "● in Outlook" (WO-160).
    /// </summary>
    private Button OwnModeRow(CustomMode mode, string? runsIn)
    {
        var keys = ModeKeys(mode) is { } caps ? string.Join(" + ", caps) : HomeModes.SetAKey;
        Grid? beside = null;
        double besideWidth = 0;
        if (runsIn is not null)
        {
            var place = Ui.Text(L($"在 {runsIn} 中", $"in {runsIn}"), TextRole.Caption, Sheet.SecondaryBrush);
            place.TextTrimming = TextTrimming.CharacterEllipsis;
            var dot = new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = MarkDot, Height = MarkDot, VerticalAlignment = VerticalAlignment.Center,
                Fill = Brand.HighContrast ? Ui.Primary : Brand.Brush(Brand.Ink, Brand.ThemeOf(_root)),
            };
            beside = TextRow.After(dot, place, Space.XS);
            besideWidth = MarkDot + Space.XS + TextWidth(place.Text, TextRole.Caption);
        }
        var detail = runsIn is null ? keys : L($"在「{runsIn}」里运行", $"Runs in {runsIn}") + " · " + keys;
        var row = ModeRow(ModeIcons.Of(mode).Glyph(), mode.Name, keys, detail, beside: beside, besideWidth: besideWidth);
        row.Click += (_, _) =>
        {
            Dismiss();
            OpenLanded(new SettingsAnchor(SettingsPage.Modes, HomeModes.SectionTitle, mode.Name, Opens: true));
        };
        return row;
    }

    /// <summary>"New mode", in the modes' own shape, while there's none.</summary>
    private Button NewModeRow()
    {
        var row = ModeRow(Glyphs.Add, L("新建模式", "New mode"), "", L("在「模式」里设置", "Set in Modes"));
        row.Click += (_, _) =>
        {
            Dismiss();
            OpenLanded(YourModesAnchor);
        };
        return row;
    }

    /// <summary>
    /// A mode on one line: its glyph, its name, what stands <paramref name="beside"/> the name, and at the end its key or
    /// state. On, the glyph is filled and stands on a disc of ink, as the sidebar's chosen place: the only dark spot of the
    /// panel. Where the line is too short the end gives way first, then the name (<see cref="RowFit.PanelRow"/>). The
    /// tooltip has all of it, and Narrator reads the name, then <paramref name="detail"/>.
    /// </summary>
    /// <param name="detail">The state and the whole key; <paramref name="end"/> when null.</param>
    /// <param name="turned">It was just pressed on or off: the glyph's disc comes or goes (<see cref="Turned"/>).</param>
    private Button ModeRow(string glyph, string name, string end, string? detail = null, bool on = false,
                           FrameworkElement? beside = null, double besideWidth = 0, bool turned = false)
    {
        var title = Centered(Ui.Text(name, TextRole.Body, Sheet.PrimaryBrush));
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var last = Centered(Ui.Text(end, TextRole.Caption, Sheet.SecondaryBrush));
        last.TextTrimming = TextTrimming.CharacterEllipsis;
        last.HorizontalAlignment = HorizontalAlignment.Right;
        last.Margin = new Thickness(Space.M, 0, 0, 0);

        var titleWidth = TextWidth(name, TextRole.Body);
        var besideGap = beside is null ? 0 : Space.S;
        var given = RowFit.PanelRow(ModeTextRoom, titleWidth, besideWidth + besideGap, TextWidth(end, TextRole.Caption), Space.M);
        if (given.Name < titleWidth) title.MaxWidth = given.Name;

        var line = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(GlyphBox + Space.S) },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
            Children = { turned ? Turned(glyph, on) : ModeGlyph(glyph, on), title, last },
        };
        Grid.SetColumn(title, 1);
        Grid.SetColumn(last, 3);
        if (beside is not null)
        {
            beside.Margin = new Thickness(besideGap, 0, 0, 0);
            beside.VerticalAlignment = VerticalAlignment.Center;
            if (given.Beside < besideWidth + besideGap) beside.MaxWidth = given.Beside - besideGap;
            Grid.SetColumn(beside, 2);
            line.Children.Add(beside);
        }
        var row = ListRowButton(line);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(row, name);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(row, detail ?? end);
        ToolTipService.SetToolTip(row, name + " · " + (detail ?? end));
        return row;
    }

    /// <summary>A mode's glyph in its box: bare and quiet, or on, filled on a disc of ink (in high contrast the system's selection).</summary>
    private FrameworkElement ModeGlyph(string glyph, bool on)
    {
        var theme = Brand.ThemeOf(_root);
        var contrast = Brand.HighContrast;
        var brush = !on ? Sheet.SecondaryBrush
            : contrast ? Palette.Theme("SystemColorHighlightTextColorBrush") : Brand.Brush(Brand.OnInk, theme);
        // Translate's two letters run together into a blot when they're filled: theirs stay drawn.
        var icon = Ui.Icon(glyph, on ? IconSize.Regular : IconSize.Medium, brush, filled: on && glyph != Glyphs.Translate);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var box = new Border
        {
            Width = GlyphBox,
            Height = GlyphBox,
            CornerRadius = new CornerRadius(GlyphBox / 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = icon,
        };
        if (on) box.Background = contrast ? Palette.Theme("SystemColorHighlightColorBrush") : Brand.Brush(Brand.Ink, theme);
        return box;
    }

    /// <summary>
    /// The glyph of a mode just pressed on or off, over what it was: the disc grows from <see cref="DiscFrom"/> as it comes in, and
    /// goes the same way sooner. The word at the line's end has changed at once. As it is with animations off.
    /// </summary>
    private FrameworkElement Turned(string glyph, bool on)
    {
        if (Motion.Reduced || SnapshotState != null || UISnapshots.Active) return ModeGlyph(glyph, on);
        var (bare, disc) = (ModeGlyph(glyph, false), ModeGlyph(glyph, true));
        // Started once the two are in the window: the content is built before it's put there.
        _onceShown = () =>
        {
            var visual = ElementCompositionPreview.GetElementVisual(disc);
            var compositor = visual.Compositor;
            var time = on ? Motion.Standard : Motion.Quick;
            var curve = Motion.Decelerate(compositor);
            visual.CenterPoint = new Vector3((float)GlyphBox / 2, (float)GlyphBox / 2, 0);
            visual.StartAnimation("Scale.X", Turn(DiscFrom, 1));
            visual.StartAnimation("Scale.Y", Turn(DiscFrom, 1));
            visual.StartAnimation("Opacity", Turn(0, 1));
            ElementCompositionPreview.GetElementVisual(bare).StartAnimation("Opacity", Turn(1, 0));

            Microsoft.UI.Composition.ScalarKeyFrameAnimation Turn(float off, float whenOn)
            {
                var turn = compositor.CreateScalarKeyFrameAnimation();
                turn.InsertKeyFrame(0f, on ? off : whenOn);
                turn.InsertKeyFrame(1f, on ? whenOn : off, curve);
                turn.Duration = time;
                return turn;
            }
        };
        return new Grid { Children = { bare, disc } };
    }

    /// <summary>How wide <paramref name="text"/> is on one line in <paramref name="role"/>, and a hair for rounding.</summary>
    private static double TextWidth(string text, TextRole role) => text.Length == 0 ? 0 : TextFit.Width(Ui.Text("", role), text) + 1;

    /// <summary>
    /// Clean-up across the panel (WO-182): its name as a label, as Recent's, and its four strengths on the settings pages' own
    /// track under it, one click each, the same setting as Style's (<see cref="AppSettings.PolishStrength"/>). As macOS'
    /// PanelCleanUpRow.
    /// </summary>
    private FrameworkElement CleanUp()
    {
        var title = L("整理", "Clean-up");
        var row = new PanelSegmentRow { Side = Space.S, Spacing = 2 };
        var segments = new Dictionary<PolishStrength, Button>();
        SegmentTrack? track = null;
        foreach (var option in PolishStrengths.All)
        {
            var strength = option;
            var segment = new Button { Content = Ui.Text(option.DisplayName(), TextRole.Detail), HorizontalAlignment = HorizontalAlignment.Stretch };
            Sheet.ShapeSegment(segment);
            segment.Padding = new Thickness(0);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(segment, title + ", " + option.DisplayName());
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(segment, StrengthText.Line(option));
            ToolTipService.SetToolTip(segment, StrengthText.Line(option));
            segment.Click += (_, _) =>
            {
                var before = _settings.PolishStrength;
                _settings.PolishStrength = strength;
                Show(pressed: true);
                // Where nothing else in the panel changed with it (a missing key's warning does), its content stays: the thumb
                // slides, and the focus keeps its place.
                if (RenderKey(before) == _renderKey) _renderKey = RenderKey();
                else Render(force: false);
            };
            segments[option] = segment;
            row.Children.Add(segment);
        }
        track = new SegmentTrack(row);
        Show(pressed: false);
        return new StackPanel { Spacing = Space.S, Children = { PartLabel(title), track } };

        void Show(bool pressed)
        {
            var chosen = _settings.PolishStrength;
            track?.Choose(segments.GetValueOrDefault(chosen), pressed);
            foreach (var (option, segment) in segments)
            {
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(segment, option == chosen ? L("已选择", "Selected") : "");
            }
        }
    }

    /// <summary>The name of a part of the panel over it ("Recent", "Clean-up"), in ink, and at the line's end what belongs to all of it.</summary>
    private static Grid PartLabel(string title, FrameworkElement? end = null)
    {
        var line = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } },
            Children = { Ui.Text(title, TextRole.Headline, Sheet.PrimaryBrush) },
        };
        if (end is null) return line;
        end.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(end, 1);
        line.Children.Add(end);
        return line;
    }

    /// <summary>A figure at the end of a part's label: "Today · 433 words · 1 min saved".</summary>
    private static TextBlock LabelNote(string text) => Ui.Text(text, TextRole.Caption, Sheet.SecondaryBrush);

    /// <summary>A part that's a list: its label over its rows, whose hover fill reaches past the panel's edge line, so what's in them stands on it.</summary>
    private static StackPanel Part(FrameworkElement label, StackPanel rows)
    {
        rows.Margin = new Thickness(-Space.S, 0, -Space.S, 0);
        return new StackPanel { Spacing = Space.XS, Children = { label, rows } };
    }

    /// <summary>
    /// What the dictation key runs in the app that was in front as the panel opened (WO-154), when its profile's mode runs;
    /// null otherwise. That mode's row says so (<see cref="OwnModeRow"/>). In the snapshots the app in front is the sample
    /// Outlook profile's.
    /// </summary>
    private AppProfile.FrontModeLine? FrontMode()
    {
        var front = UISnapshots.Active ? SnapshotFrontApp : _appBefore;
        return front is null ? null : AppProfile.FrontMode(_settings.AppProfiles, _settings.CustomModes, front);
    }

    /// <summary>Modes › Modes › Your modes, where "All modes ›" lands (WO-125).</summary>
    private static SettingsAnchor YourModesAnchor => new(SettingsPage.Modes, HomeModes.SectionTitle, L("你的模式", "Your modes"));

    /// <summary>A row of Recent or Modes as a button the width of the panel, with no fill until the pointer is over it.</summary>
    private static Button ListRowButton(UIElement content)
    {
        var row = new Button
        {
            Content = content,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Height = ListRowHeight,
            Padding = new Thickness(Space.S, 0, Space.S, 0),
        };
        PaintRow(row);
        return row;
    }

    /// <summary>A button drawn as a row: nothing at rest, a pale fill under the pointer, a step deeper pressed; the system's own in high contrast.</summary>
    private static void PaintRow(Button button)
    {
        var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        button.CornerRadius = new CornerRadius(Sheet.ControlRadius);
        button.Background = clear;
        button.BorderThickness = new Thickness(0);
        button.Resources["ButtonBackgroundDisabled"] = clear;
        if (Brand.HighContrast) return;
        button.Resources["ButtonBackgroundPointerOver"] = Sheet.ControlFillBrush;
        button.Resources["ButtonBackgroundPressed"] = Sheet.ControlFillHoverBrush;
    }

    /// <summary>
    /// The head's mark: the brand's voice bars and text cursor in a pale 40 px circle. At rest all ink; while
    /// recording the bars are amber and breathe; while processing the caret is crimson and a 2 px crimson arc turns
    /// round the circle once every 1.2 s. With animations off nothing moves: the bars stay still and the arc stands at
    /// 30 %.
    /// </summary>
    private static FrameworkElement StatusMark(SessionPhase state, bool still, ElementTheme theme)
    {
        const double size = HoldMark;
        var mark = new VoiceBars
        {
            TileSize = 26,
            BarBrush = state == SessionPhase.Recording ? Brand.VoiceFillBrush : Ui.Primary,
            CaretBrush = state == SessionPhase.Processing ? Brand.CaretBrush : Ui.Primary,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var circle = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(circle, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        circle.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(size / 2),
            Background = Brand.HighContrast ? Palette.Theme("ControlFillColorTertiaryBrush") : Brand.TileBrush(theme),
        });
        circle.Children.Add(mark);
        if (state == SessionPhase.Recording)
        {
            if (!still) mark.Loaded += (_, _) => Pulse(mark);
        }
        else if (state == SessionPhase.Processing)
        {
            var ring = Arc(size, Brand.CaretBrush);
            circle.Children.Add(ring);
            if (!still) ring.Loaded += (_, _) => Spin(ring, size);
        }
        return circle;
    }

    /// <summary>An arc over 30 % of a circle of <paramref name="size"/>, 2 px wide, from the top clockwise.</summary>
    private static Microsoft.UI.Xaml.Shapes.Path Arc(double size, Brush brush)
    {
        var centre = size / 2;
        var radius = centre - 1;
        var sweep = 0.3 * 2 * Math.PI;
        var figure = new PathFigure { StartPoint = new Windows.Foundation.Point(centre, centre - radius), IsClosed = false, IsFilled = false };
        figure.Segments.Add(new ArcSegment
        {
            Point = new Windows.Foundation.Point(centre + radius * Math.Sin(sweep), centre - radius * Math.Cos(sweep)),
            Size = new Windows.Foundation.Size(radius, radius),
            SweepDirection = SweepDirection.Clockwise,
            IsLargeArc = false,
        });
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = geometry,
            Width = size,
            Height = size,
            Stroke = brush,
            StrokeThickness = 2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
    }

    /// <summary>Turns the arc round once every 1.2 s, for as long as it's shown; not with animations off.</summary>
    private static void Spin(FrameworkElement ring, double size)
    {
        if (Motion.Reduced) return;
        var visual = ElementCompositionPreview.GetElementVisual(ring);
        var compositor = visual.Compositor;
        visual.CenterPoint = new Vector3((float)(size / 2), (float)(size / 2), 0);
        var turn = compositor.CreateScalarKeyFrameAnimation();
        turn.InsertKeyFrame(0f, 0f);
        turn.InsertKeyFrame(1f, 360f, compositor.CreateLinearEasingFunction());
        turn.Duration = TimeSpan.FromSeconds(1.2);
        turn.IterationBehavior = AnimationIterationBehavior.Forever;
        visual.StartAnimation("RotationAngleInDegrees", turn);
    }

    /// <summary>The recording bars breathe (full, 55 %, full), at the standard pace; not with animations off.</summary>
    private static void Pulse(FrameworkElement mark)
    {
        if (Motion.Reduced) return;
        var visual = ElementCompositionPreview.GetElementVisual(mark);
        var breathe = visual.Compositor.CreateScalarKeyFrameAnimation();
        breathe.InsertKeyFrame(0f, 1f);
        breathe.InsertKeyFrame(0.5f, 0.55f);
        breathe.InsertKeyFrame(1f, 1f);
        // Out and back, each way a few standard steps, about as fast as the macOS spring.
        breathe.Duration = Motion.Standard * 4;
        breathe.IterationBehavior = AnimationIterationBehavior.Forever;
        visual.StartAnimation("Opacity", breathe);
    }

    /// <summary>
    /// This month's spend against the monthly limit, while one is set (see <see cref="SpendLimit"/>): the amount, and the
    /// same bar as on Home.
    /// </summary>
    private static FrameworkElement? SpendModule()
    {
        if (UsageStore.Shared.MonthlySpend is not { } month) return null;
        var panel = new StackPanel { Spacing = Space.S };
        panel.Children.Add(PartLabel(L("本月花费", "Spent this month"), LabelNote(UsageFormat.Spend(month.Spent))));
        panel.Children.Add(HomePage.LimitBar(month.Spent, month.Limit, new Thickness(0)));
        return panel;
    }

    private static TextBlock Centered(TextBlock text)
    {
        text.VerticalAlignment = VerticalAlignment.Center;
        return text;
    }

    /// <summary>Opens the settings window landed on <paramref name="anchor"/>; the page alone where the panel was given no way to land.</summary>
    private void OpenLanded(SettingsAnchor anchor)
    {
        if (_openSettingsAt is { } open) open(anchor);
        else _openSettings(anchor.Page);
    }

    private FrameworkElement? Warnings()
    {
        var items = SetupIssues.Current(_settings);
        var failed = FailedRecord();
        var update = UpdateBanner();
        if (items.Count == 0 && failed == null && update == null) return null;

        var stack = new StackPanel { Spacing = Space.S };
        foreach (var (text, page) in items)
        {
            var fix = new Button { Content = L("设置", "Fix") };
            fix.Click += (_, _) =>
            {
                Dismiss();
                // Lands on the setting that fixes it, as Home's Fix does (WO-104).
                if (SetupIssues.Anchor(_settings, page) is { } anchor) OpenLanded(anchor);
                else _openSettings(page);
            };
            stack.Children.Add(WarningNotice.Make(Glyphs.Warning, text, fix));
        }
        if (failed != null)
        {
            var duration = Formatting.DurationLabel(failed.Duration);
            var retry = new Button { Content = L("重试", "Retry"), IsEnabled = State == SessionPhase.Idle };
            retry.Click += (_, _) =>
            {
                Dismiss();
                _controller.Retry(failed, paste: true);
            };
            stack.Children.Add(new NoticeBar(Glyphs.Refresh, Tint.Red,
                L($"上一次转写失败（{duration} 录音已保存）", $"Last dictation failed ({duration} recording saved)"), retry));
        }
        if (update != null) stack.Children.Add(update);
        return stack;
    }

    /// <summary>A downloaded update, or one that has to be downloaded by hand.</summary>
    private NoticeBar? UpdateBanner()
    {
        var updater = Updater.Shared;
        if (updater.Update is not { } update) return null;
        var version = update.Version.ToString();
        if (updater.Phase == Updater.UpdatePhase.Ready)
        {
            var restart = new Button { Content = L("重启更新", "Restart to update"), IsEnabled = !updater.InstallPending };
            restart.Click += (_, _) => updater.InstallAndRestart();
            return new NoticeBar(Glyphs.Download, Tint.Blue, updater.InstallPending
                ? L($"听写结束后自动更新到 {version}", $"Updates to {version} after this dictation")
                : L($"新版本 {version} 已就绪", $"Version {version} is ready"), restart);
        }
        if (updater.Phase == Updater.UpdatePhase.Available)
        {
            var download = new Button { Content = L("下载", "Download") };
            download.Click += (_, _) =>
            {
                Dismiss();
                Updater.OpenInBrowser(update.PageUrl);
            };
            return new NoticeBar(Glyphs.Download, Tint.Blue, L($"有新版本 {version}", $"Version {version} is available"), download);
        }
        return null;
    }

    /// <summary>
    /// The last dictation, when it failed. A transcribed file is retried from History instead: its text is never pasted.
    /// While the next one is under way the notice stays, its Retry off, so the panel doesn't shrink as it starts (WO-182).
    /// </summary>
    private DictationRecord? FailedRecord()
    {
        var last = State == SessionPhase.Idle ? _history.Records.FirstOrDefault()
            : _history.Records.FirstOrDefault(r => r.Status is not (DictationStatus.Recording or DictationStatus.Processing));
        // An edit of a selection can't be run again without its selection.
        return last is { Status: DictationStatus.Failed, HasAudio: true, IsFile: false, IsRequest: false } ? last : null;
    }

    /// <summary>The last dictations under their name, a click on one copying it.</summary>
    private FrameworkElement? Recent()
    {
        // The last three (round 9: was five).
        var records = _history.Records.Where(r => r.OutputText.Length > 0).Take(RecentRows).ToList();
        if (records.Count == 0) return null;
        var list = new StackPanel();
        foreach (var record in records) list.Children.Add(RecentRow(record));
        return Part(PartLabel(L("最近", "Recent"), TodayLine() is { } today ? LabelNote(today) : null), list);
    }

    /// <summary>
    /// A dictation in one line: its text trimmed at the end and a short stamp at the trailing edge
    /// (<see cref="RecentStamp"/>: the time today, "Yesterday", the weekday this week, else the date), so the text keeps
    /// the room. Under the pointer (or with keyboard focus), and once copied, the stamp gives way to the copy glyph (and then
    /// the check), which says what a click does, and the tooltip has the full date and time.
    /// </summary>
    private Button RecentRow(DictationRecord record)
    {
        var copied = _copiedId == record.Id;
        var text = TrimAudit.Expected(Ui.Text(ListLine.Of(record.OutputText), TextRole.Body)); // a dictation's start (WO-72)
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.VerticalAlignment = VerticalAlignment.Center;
        // Segoe UI's figures are tabular already, so the times line up at the trailing edge.
        var time = Ui.Text(Stamp(record.Date), TextRole.Caption, Ui.Secondary);
        time.VerticalAlignment = VerticalAlignment.Center;
        time.HorizontalAlignment = HorizontalAlignment.Right;
        var icon = Ui.Icon(copied ? Glyphs.Completed : Glyphs.Copy, IconSize.Small, copied ? Palette.Brush(Tint.Green) : Ui.Secondary, filled: copied);
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.HorizontalAlignment = HorizontalAlignment.Right;
        var trailing = new Grid { Children = { time, icon } };
        var grid = new Grid { ColumnSpacing = Space.S };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(text);
        Grid.SetColumn(trailing, 1);
        grid.Children.Add(trailing);
        void Show(bool glyph)
        {
            icon.Opacity = glyph ? 1 : 0;
            time.Opacity = glyph ? 0 : 1;
        }
        Show(copied);

        var button = ListRowButton(grid);
        // The whole dictation, when, how long and in which app profile: the row shows one line of it.
        var detail = Detail(record);
        ToolTipService.SetToolTip(button, detail);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, detail);
        // Right-click: clean it up another way, or translate it (copied, like the row's own click).
        if (RedoMenu.AppliesTo(record))
        {
            var menu = new MenuFlyout();
            foreach (var item in RedoMenu.Items(record, _controller)) menu.Items.Add(item);
            button.ContextFlyout = menu;
        }
        if (!copied)
        {
            button.PointerEntered += (_, _) => Show(true);
            button.PointerExited += (_, _) => Show(button.FocusState == FocusState.Keyboard);
            button.PointerCanceled += (_, _) => Show(false);
            button.GotFocus += (_, _) => Show(button.FocusState == FocusState.Keyboard);
            button.LostFocus += (_, _) => Show(false);
        }
        button.Click += (_, _) =>
        {
            TextInserter.CopyToClipboard(record.OutputText);
            _copiedId = record.Id;
            // At once, not coalesced: it's the answer to the click.
            Render(force: false);
            var timer = DispatcherQueue.CreateTimer();
            // One feedback timing everywhere (WO-20): the check holds as long as History's "Copied".
            timer.Interval = Motion.Feedback;
            timer.IsRepeating = false;
            timer.Tick += (_, _) =>
            {
                if (_copiedId == record.Id)
                {
                    _copiedId = null;
                    RefreshIfOpen();
                }
            };
            timer.Start();
        };
        return button;
    }

    /// <summary>
    /// A Recent row's short stamp in the app's language (<see cref="Formatting.DateCulture"/>): "9:04 PM", "Yesterday",
    /// "Wed", "Dec 4", "Dec 25, 2025"; in German "21:04", "Gestern", "Mi", "4. Dez", in Chinese "21:04", "昨天", "周三",
    /// "12月4日".
    /// </summary>
    internal static string Stamp(DateTimeOffset date)
    {
        var culture = Formatting.DateCulture;
        var dates = culture.DateTimeFormat;
        var local = date.ToLocalTime();
        return RecentStamp.Of(date).Kind switch
        {
            RecentStampKind.Time => local.ToString("t", culture),
            RecentStampKind.Yesterday => L("昨天", "Yesterday"),
            RecentStampKind.Weekday => dates.GetAbbreviatedDayName(local.DayOfWeek),
            RecentStampKind.MonthDay => local.ToString(Abbreviated(dates.MonthDayPattern), culture),
            _ => local.ToString(DayMonthYearPattern(dates), culture),
        };
    }

    /// <summary>A date pattern with the month's abbreviated name for its full one: "MMMM d" → "MMM d".</summary>
    private static string Abbreviated(string pattern) => pattern.Replace("MMMM", "MMM", StringComparison.Ordinal);

    /// <summary>
    /// The culture's long date without the weekday, the month abbreviated: "MMM d, yyyy" (en-US), "d. MMM yyyy" (de-DE),
    /// "yyyy年M月d日" (zh-CN); the short date if that leaves no day, month and year.
    /// </summary>
    private static string DayMonthYearPattern(System.Globalization.DateTimeFormatInfo dates)
    {
        var pattern = System.Text.RegularExpressions.Regex.Replace(dates.LongDatePattern, @"\s*dddd[\s,，、]*|[\s,，、]*dddd", "").Trim();
        return pattern.Contains('d') && pattern.Contains('M') && pattern.Contains('y') ? Abbreviated(pattern) : dates.ShortDatePattern;
    }

    /// <summary>
    /// A Recent row's tooltip and Narrator name: the text (its first 300 characters), then the date, the length and the
    /// app profile, when one applied.
    /// </summary>
    private static string Detail(DictationRecord record)
    {
        var text = record.OutputText.Trim();
        var shown = text.Length > 300 ? text[..300] + "…" : text;
        var meta = new List<string> { record.Date.ToLocalTime().ToString("g", Formatting.DateCulture), Formatting.DurationLabel(record.Duration) };
        if (record.ProfileName is { } profile) meta.Add(profile);
        return shown + "\n" + string.Join(" · ", meta);
    }

    /// <summary>
    /// The commands, as a band of icon buttons (round 9, the same on both platforms): History, Scratchpad, Paste last
    /// dictation and Undo last insertion together at the start, Quit alone at the end (Settings moved to the
    /// header). Each is named by its tooltip, with its shortcut when it has one, and for Narrator; the tray icon's menu
    /// still lists them by name.
    /// </summary>
    private FrameworkElement Band()
    {
        var grid = new Grid { ColumnSpacing = Space.XS };
        // Ask is the first of the modes (WO-98).
        const int leading = 4;
        for (var i = 0; i < leading; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var history = BandCommand(Glyphs.History, L("历史", "History"));
        history.Click += (_, _) =>
        {
            Dismiss();
            _openSettings(SettingsPage.History);
        };

        // The Scratchpad, to dictate a note.
        var scratchpad = BandCommand(Glyphs.Page, L("草稿本", "Scratchpad"), _settings.Shortcut(ShortcutAction.OpenScratchpad)?.DisplayName);
        scratchpad.Click += (_, _) =>
        {
            Dismiss();
            ScratchpadWindow.Open();
        };

        // Puts the newest dictation at the cursor of the window that had focus before the panel opened.
        var action = ShortcutAction.PasteLastDictation;
        var pasteLast = BandCommand(Glyphs.Paste, action.Title(), _settings.Shortcut(action)?.DisplayName,
                                    enabled: State == SessionPhase.Idle && _history.Records.Count > 0);
        pasteLast.Click += (_, _) =>
        {
            Dismiss();
            _controller.PasteLastDictation(null, _windowBefore);
        };

        // Takes back what the last dictation put in the window that had focus before the panel opened.
        var undoAction = ShortcutAction.UndoLastInsertion;
        // The Undo arrow, as macOS' arrow.uturn.backward: a ✕ beside Quit read as "close the panel" (WO-20), and the Enter
        // arrow (↵) read as "press Enter" (round 9b judge). The bundled font has no undo arrow yet, so it's drawn here.
        var undoLast = BandCommand("", undoAction.Title(), _settings.Shortcut(undoAction)?.DisplayName,
                                   enabled: State == SessionPhase.Idle && _controller.LastInsertion != null, content: UndoArrow());
        undoLast.Click += (_, _) =>
        {
            Dismiss();
            _controller.UndoLastInsertion(null);
        };

        var quit = BandCommand(Glyphs.Power, L("退出 OpenTypeless", "Quit OpenTypeless"));
        quit.Click += (_, _) => _quit();

        Button[] start = [history, scratchpad, pasteLast, undoLast];
        for (var i = 0; i < start.Length; i++)
        {
            Grid.SetColumn(start[i], i);
            grid.Children.Add(start[i]);
        }
        Grid.SetColumn(quit, leading + 1);
        grid.Children.Add(quit);
        return grid;
    }

    /// <summary>
    /// A command of the band (or the header's Settings, at <paramref name="iconSize"/>): <see cref="Command"/> in a 28 × 28
    /// target, showing <paramref name="content"/> in place of the glyph when it's given.
    /// </summary>
    private static Button BandCommand(string glyph, string title, string? shortcut = null, bool enabled = true,
                                      double iconSize = IconSize.Medium, FrameworkElement? content = null)
    {
        var button = Command(glyph, title, shortcut, enabled, iconSize);
        if (content != null) button.Content = content;
        button.Width = BandButtonSide;
        button.Height = BandButtonSide;
        button.Padding = new Thickness(0);
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.VerticalContentAlignment = VerticalAlignment.Center;
        return button;
    }

    /// <summary>
    /// An icon-only command of the band: a 16 px regular glyph in a <see cref="Subtle"/> button, named for its tooltip and
    /// for Narrator. Disabled, it fades to 40 % and keeps no fill or border, so it never looks like a pressed box.
    /// </summary>
    private static Button Command(string glyph, string title, string? shortcut = null, bool enabled = true,
                                  double iconSize = IconSize.Medium)
    {
        var button = new Button
        {
            // A glyph past the app's icon font is one of Windows' own (Segoe Fluent Icons), a FontIcon's default font.
            Content = glyph.Length == 1 && glyph[0] > Glyphs.Last
                ? new FontIcon { Glyph = glyph, FontSize = iconSize }
                : Ui.Icon(glyph, iconSize, CommandBrush),
            Style = Subtle,
            HorizontalAlignment = HorizontalAlignment.Center,
            IsEnabled = enabled,
        };
        Ui.Label(button, title);
        if (shortcut != null) ToolTipService.SetToolTip(button, $"{title} ({shortcut})");
        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        button.Resources["ButtonBackgroundDisabled"] = transparent;
        button.Resources["ButtonBorderBrushDisabled"] = transparent;
        // The fade alone says it's off: the glyph keeps its colour rather than also turning the disabled grey.
        button.Resources["ButtonForegroundDisabled"] = Ui.Primary;
        button.Opacity = enabled ? 1 : 0.4;
        button.IsEnabledChanged += (_, _) => button.Opacity = button.IsEnabled ? 1 : 0.4;
        return button;
    }

    /// <summary>A command's glyph: quieter than what the panel says. Null in high contrast: the button's own text colour, which follows the pointer.</summary>
    private static Brush? CommandBrush => Brand.HighContrast ? null : Sheet.SecondaryBrush;

    /// <summary>
    /// The undo arrow, 16 × 16 in the other commands' colour with round strokes about as fine as theirs, as Fluent's arrow_undo and macOS'
    /// arrow.uturn.backward: a head pointing left at the top, its line running right and turning down and back.
    /// </summary>
    private static FrameworkElement UndoArrow()
    {
        var line = new PathFigure { StartPoint = new Windows.Foundation.Point(3.5, 5.5), IsClosed = false, IsFilled = false };
        line.Segments.Add(new LineSegment { Point = new Windows.Foundation.Point(10, 5.5) });
        line.Segments.Add(new ArcSegment
        {
            Point = new Windows.Foundation.Point(10, 13.5),
            Size = new Windows.Foundation.Size(4, 4),
            SweepDirection = SweepDirection.Clockwise,
            IsLargeArc = false,
        });
        line.Segments.Add(new LineSegment { Point = new Windows.Foundation.Point(6, 13.5) });
        var head = new PathFigure { StartPoint = new Windows.Foundation.Point(6.5, 2.5), IsClosed = false, IsFilled = false };
        head.Segments.Add(new LineSegment { Point = new Windows.Foundation.Point(3.5, 5.5) });
        head.Segments.Add(new LineSegment { Point = new Windows.Foundation.Point(6.5, 8.5) });
        var geometry = new PathGeometry();
        geometry.Figures.Add(line);
        geometry.Figures.Add(head);
        return new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = geometry,
            Width = IconSize.Medium,
            Height = IconSize.Medium,
            Stroke = CommandBrush ?? Ui.Primary,
            StrokeThickness = 1.25,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    /// <summary>A button with no fill or border until the pointer is over it, like the ones in Windows' own flyouts.</summary>
    private static Style Subtle
    {
        get
        {
            var style = new Style(typeof(Button)) { BasedOn = (Style)Application.Current.Resources["DefaultButtonStyle"] };
            style.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Microsoft.UI.Colors.Transparent)));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, new SolidColorBrush(Microsoft.UI.Colors.Transparent)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(Space.M, Space.S, Space.M, Space.S)));
            return style;
        }
    }
}

/// <summary>
/// Segments side by side, each as wide as its text and an equal share of the room left (WO-182), so four words of very
/// different lengths fill one row. With no width given, each text has <see cref="Side"/> on both sides. As macOS'
/// <c>PanelSegmentRow</c>.
/// </summary>
internal sealed class PanelSegmentRow : Panel
{
    public double Side { get; set; }
    public double Spacing { get; set; }

    private double Between => Spacing * Math.Max(0, Children.Count - 1);

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        double texts = 0, height = 0;
        foreach (var child in Children)
        {
            child.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            texts += child.DesiredSize.Width;
            height = Math.Max(height, child.DesiredSize.Height);
        }
        var width = double.IsInfinity(availableSize.Width) ? texts + Between + 2 * Side * Children.Count : availableSize.Width;
        return new Windows.Foundation.Size(width, height);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        if (Children.Count == 0) return finalSize;
        var share = (finalSize.Width - Between - Children.Sum(child => child.DesiredSize.Width)) / Children.Count;
        double x = 0;
        foreach (var child in Children)
        {
            var width = Math.Max(0, child.DesiredSize.Width + share);
            child.Arrange(new Windows.Foundation.Rect(x, 0, width, finalSize.Height));
            x += width + Spacing;
        }
        return finalSize;
    }
}

/// <summary>
/// When the recording under way started, for the panel's clock: followed from launch, open or not, while the panel itself
/// is only built on its first opening (a window kept hidden from launch on would hold its memory for nothing until then).
/// </summary>
internal static class PanelClock
{
    public static DateTimeOffset? RecordingSince { get; private set; }

    /// <summary>Starts following <paramref name="controller"/>'s state, once, on the UI thread.</summary>
    public static void Follow(SessionController controller)
    {
        var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        controller.StateChanged += () => queue.TryEnqueue(() =>
        {
            if (controller.State == SessionPhase.Recording) RecordingSince ??= DateTimeOffset.Now;
            else RecordingSince = null;
        });
    }
}
