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
    public const double WidthDips = 340;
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
    /// The executable of <see cref="_windowBefore"/> ("olk.exe"), read as the panel opens, for the Your modes tile's
    /// "In Outlook: Email reply" (WO-154); null when there was none or it can't be read.
    /// </summary>
    private string? _appBefore;
    /// <summary>Which screen edge the taskbar is on, for the side the content rises from (see <see cref="Place"/>).</summary>
    private TaskbarEdge _edge = TaskbarEdge.Bottom;
    /// <summary>Coalesces the refreshes asked for while it's open (see <see cref="RefreshIfOpen"/>).</summary>
    private readonly DispatcherQueueTimer _refresh;
    /// <summary>What the content was last built from (see <see cref="RenderKey"/>); a refresh with the same key is skipped.</summary>
    private string? _renderKey;
    /// <summary>Real rebuilds since launch, for the debug log.</summary>
    private int _renders;
    /// <summary>The hold card's live line while recording or processing, which <see cref="_tick"/> keeps current (round 9).</summary>
    private TextBlock? _liveLine;
    /// <summary>The recording's time beside the hold card's title, which <see cref="_tick"/> keeps current (WO-182).</summary>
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
        Place();
    }

    /// <summary>
    /// Everything the content is built from that can change while it's open: the state, the newest records (ids, a hash of
    /// their text, the newest one's status) and their count, the last insertion, the theme, the language, the warnings
    /// (setup issues, the update, the on-device model), today's and this month's figures, the row showing its check, and
    /// the day (the Recent rows' stamps turn at midnight).
    /// </summary>
    private string RenderKey()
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
            _settings.CommandChord, _settings.LivePreview, _settings.PolishStrength, _settings.Hotkey.DisplayName,
            // Your modes (WO-154): the count, the modes listed with their keys, and what the app in front runs.
            _settings.CustomModes.Count, YourModesKey(), FrontLine() ?? "");
    }

    /// <summary>
    /// The Your modes tile's rows as a key for <see cref="RenderKey"/>: each mode's ID, name and keys.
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
    /// "In Outlook: Email reply" (WO-154): what the dictation key runs in the app that was in front as the panel opened,
    /// when its profile's mode runs (<see cref="AppProfile.FrontMode"/>); null otherwise, so no empty line. In the
    /// snapshots the app in front is the sample Outlook profile's, so the pictures show the line.
    /// </summary>
    private string? FrontLine()
    {
        if (FrontMode() is not { } line) return null;
        var app = line.AppName;
        var mode = line.Mode.Name;
        return L($"在「{app}」里：{mode}", $"In {app}: {mode}");
    }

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
        // Round 9 (§4.10), as on macOS: the header, the hold card, what needs fixing, the last three dictations (WO-193: the
        // part used most, so it's right under the status), the modes and Clean-up, this month's spend, and the band of
        // commands along the bottom.
        // At the top, not stretched: its height is then the content's own, whatever the window's is (WO-175).
        var stack = new StackPanel
        {
            Spacing = Space.M, Padding = new Thickness(Space.L, Space.L, Space.L, Space.M), Width = WidthDips,
            VerticalAlignment = VerticalAlignment.Top,
        };
        stack.Children.Add(Header());
        stack.Children.Add(StatusModule());
        if (Warnings() is { } warnings) stack.Children.Add(warnings);
        if (Recent() is { } recent) stack.Children.Add(recent);
        stack.Children.Add(Modes());
        if (SpendModule() is { } spend) stack.Children.Add(spend);
        // The scroll viewer takes the initial focus, so no row opens with a keyboard focus ring.
        var scroll = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsTabStop = true };
        scroll.Loaded += (_, _) => scroll.Focus(FocusState.Programmatic);
        // The commands in a band along the bottom, as in Windows 11's own tray flyouts (Quick Settings, Volume).
        var footer = new Border
        {
            Background = Palette.Theme("CardBackgroundFillColorSecondaryBrush"),
            BorderBrush = Palette.Theme("DividerStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(Space.S),
            Child = Band(),
        };
        var grid = new Grid { Width = WidthDips };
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
    private const double HeaderHeight = 32;
    private const double HeaderTile = 22;
    private const double BandButtonSide = 32;
    private const double ModeTileHeight = 52;
    /// <summary>The room a tile's text has beside its glyph: half of what's between the panel's sides, less the tile's own.</summary>
    private const double ModeTileTextWidth = (WidthDips - 2 * Space.L - Space.S) / 2 - 2 * (Space.M + 1) - IconSize.Medium - Space.S;
    private const int RecentRows = 3;

    /// <summary>
    /// The app's tile and name, and Settings at the end (round 9: the gear moved here from the band), its glyph a size up
    /// from the band's so it doesn't look smaller than them (round 9b judge). The state is the hold card's, just under it:
    /// a header pill said "Recording" a second time (round 9b judge).
    /// </summary>
    private FrameworkElement Header()
    {
        var grid = new Grid { ColumnSpacing = Space.S, MinHeight = HeaderHeight };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tile = new AppTile { TileSize = HeaderTile, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(tile);
        var name = Ui.Text("OpenTypeless", TextRole.Headline);
        name.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);
        var settings = BandCommand(Glyphs.Settings, L("设置", "Settings"), iconSize: IconSize.Large);
        settings.VerticalAlignment = VerticalAlignment.Center;
        settings.Click += (_, _) =>
        {
            Dismiss();
            _openSettings(null);
        };
        Grid.SetColumn(settings, 2);
        grid.Children.Add(settings);
        return grid;
    }

    /// <summary>
    /// What the app is doing, on a tile like Quick Settings': the app's mark in a neutral circle, coloured by the state
    /// (ink at rest, amber bars while recording, a crimson caret and ring while processing), how to dictate, the live line
    /// (<see cref="LiveLine"/>) and today's figures.
    ///
    /// WO-182: it's as tall in every state, so nothing under it moves under the pointer when a recording starts: every line
    /// it can show is laid out in it, unseen, and what's true now stands in the middle of that. As macOS' holdCard.
    /// </summary>
    private FrameworkElement StatusModule()
    {
        var text = new Grid { VerticalAlignment = VerticalAlignment.Center };
        var key = _settings.Hotkey.DisplayName;
        string[] every = [RestLine, RecordingLine(false, key), RecordingLine(true, key), ProcessingLine(false), ProcessingLine(true)];
        foreach (var line in every) text.Children.Add(Unseen(HoldColumn(HoldTitle(), LiveText(line), TodayLine())));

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
        var column = HoldColumn(title, tip, TodayLine());
        column.VerticalAlignment = VerticalAlignment.Center;
        text.Children.Add(column);

        var grid = new Grid { ColumnSpacing = Space.M, Padding = new Thickness(Space.M) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(StatusMark(State, still: SnapshotState != null));
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return Module(grid);
    }

    /// <summary>The hold card's three lines, one under the other.</summary>
    private static StackPanel HoldColumn(FrameworkElement title, TextBlock line, TextBlock today) =>
        new() { Spacing = Space.XS, Children = { title, line, today } };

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
        _clock = Ui.Text(Clock(), TextRole.Headline, Ui.Secondary);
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
        var text = Ui.Text(ListLine.OnTwoLines(line), TextRole.Caption, Ui.Secondary, wrap: true);
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.MaxLines = 2;
        return text;
    }

    /// <summary>
    /// Today's figures: "Today · 433 words · 1 min saved", or that there are none yet, so the card is as tall before the
    /// day's first dictation as after it (WO-182).
    /// </summary>
    private TextBlock TodayLine()
    {
        var totals = UsageStore.Shared.Ledger.Today(UsageStore.Today);
        var line = UsageFormat.Today(totals, _settings.TypingWordsPerMinute) is { } summary
            ? L("今天", "Today") + " · " + summary : L("今天还没有听写", "No dictations yet today");
        var text = Ui.Text(line, TextRole.Caption, Ui.Secondary);
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.MaxLines = 1;
        return text;
    }

    /// <summary>
    /// The hold card's live line (round 9 judge, must-fix): it says what's true now. At rest how a tap starts hands-free;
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
    /// The four actions two by two, in Home's order (<see cref="HomePage.PanelModes"/>, WO-106: one list for both): Ask,
    /// which asks or lands on its key, and Edit selection, Translate and Live preview, which switch on and off with a
    /// click. A tile that's on stands on its page's hue with its glyph filled; the glyph is in that hue, the only colour
    /// on it. Then your own modes, and the setting people change most, Clean-up's strength, as a row of segments across the
    /// panel (WO-182: it was a tile with a menu, which looked like the actions beside it). As on macOS.
    /// </summary>
    private FrameworkElement Modes()
    {
        var grid = new Grid { ColumnSpacing = Space.S, RowSpacing = Space.S };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var tiles = HomePage.PanelModes.Select(mode => mode == HomeMode.Ask ? AskTile() : SwitchTile(mode)).ToList();
        for (var i = 0; i < tiles.Count; i++)
        {
            if (grid.RowDefinitions.Count < 1 + i / 2) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(tiles[i], i % 2);
            Grid.SetRow(tiles[i], i / 2);
            grid.Children.Add(tiles[i]);
        }

        void AddRow(FrameworkElement row)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumnSpan(row, 2);
            Grid.SetRow(row, grid.RowDefinitions.Count - 1);
            grid.Children.Add(row);
        }

        // The speaker's own modes across the panel. With none made, a quiet line, "New mode ›" (WO-182: a tile saying "Your
        // modes · 0" took as much room as a mode); with some made but none on, one tile (WO-125), "Your modes · 3". Both
        // open Modes › Modes. WO-154: with some on, a small list of them (YourModesList), at most PanelModeList.Most. As macOS'
        // yourModes.
        var modeCount = _settings.CustomModes.Count;
        var yoursTitle = L("你的模式", "Your modes") + " · " + LocalNumbers.Current.Count(modeCount);
        var listed = PanelModeList.Rows(_settings.CustomModes, _settings.CustomModeSlots);
        FrameworkElement yours;
        if (modeCount == 0)
        {
            yours = NewModeLine();
        }
        else if (listed.Count == 0)
        {
            var countTile = ModeTile(yoursTitle, L("在「模式」里设置", "Set in Modes"),
                                     Glyphs.Compose, SettingsPage.Modes, false, toggles: false);
            countTile.Click += (_, _) =>
            {
                Dismiss();
                OpenLanded(YourModesAnchor);
            };
            yours = countTile;
        }
        else
        {
            yours = YourModesList(yoursTitle, listed);
        }
        AddRow(yours);
        AddRow(CleanUpRow());
        return grid;
    }

    /// <summary>
    /// Ask (WO-98: a mode, not a hidden shortcut): its keys, and a click asks hands-free, the recording ending with the Ask
    /// key or the capsule's ↑ and the answer in its card (see SessionController.AskRequested). With no key yet, "Set a key"
    /// opens Ask's page in Modes, as Home's tile does (WO-104, WO-194). Never "on": it's an action, so it keeps the off
    /// fill.
    /// </summary>
    private Button AskTile()
    {
        var askKeys = _settings.Shortcut(ShortcutAction.Ask);
        var ask = ModeTile(HomeMode.Ask.Title(), askKeys?.DisplayName ?? HomeModes.SetAKey, HomeMode.Ask.Glyph(),
                           HomeMode.Ask.Page(), false, toggles: false);
        ask.IsEnabled = askKeys is null || State == SessionPhase.Idle;
        ask.Click += (_, _) =>
        {
            Dismiss();
            if (askKeys is not null) _controller.AskRequested();
            else OpenLanded(HomeMode.Ask.Anchor());
        };
        return ask;
    }

    /// <summary>A mode that a click switches on or off.</summary>
    private Button SwitchTile(HomeMode mode)
    {
        var tile = ModeTile(mode.Title(), PanelCaption(mode), mode.Glyph(), mode.Page(), HomePage.ModeOn(mode, _settings),
                            whole: PanelCaption(mode, whole: true));
        tile.Click += (_, _) =>
        {
            HomePage.SetMode(mode, !HomePage.ModeOn(mode, _settings), _settings);
            Render(force: false);
        };
        return tile;
    }

    /// <summary>
    /// Clean-up across the panel (WO-182): its name and its four strengths as segments, one click each, the same setting as
    /// Style's (<see cref="AppSettings.PolishStrength"/>). The segments stand beside the name where they fit and under it
    /// where they don't (German, French). As macOS' PanelCleanUpRow.
    /// </summary>
    private FrameworkElement CleanUpRow()
    {
        var theme = Brand.ThemeOf(_root);
        // 4.1: the panel's glyphs in ink, not a colour per page (a rainbow of tinted icons looked generated).
        var hue = Brand.HighContrast ? PageHue.Brush(SettingsPage.You) : new SolidColorBrush(Brand.Rgb(theme == ElementTheme.Dark ? Brand.Ink.Dark : Brand.Ink.Light));
        var icon = Ui.Icon(Glyphs.Compose, IconSize.Medium, hue);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var title = L("整理", "Clean-up");
        var name = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Space.S,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            Children = { icon, Centered(Ui.Text(title, TextRole.Body)) },
        };
        var row = new PanelSegmentRow { Side = Space.S, Spacing = 2 };
        var chosen = _settings.PolishStrength;
        foreach (var option in PolishStrengths.All)
        {
            var strength = option;
            var on = option == chosen;
            var segment = new Button
            {
                Content = Ui.Text(option.DisplayName(), TextRole.Detail),
                MinWidth = 0,
                MinHeight = 0,
                Height = Sheet.ControlHeight - 4,
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                CornerRadius = new CornerRadius(Radius.Control),
                Background = on ? Palette.Theme("CardBackgroundFillColorDefaultBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderBrush = on ? Palette.Theme("CardStrokeColorDefaultBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(1),
                Foreground = on ? Ui.Primary : Ui.Secondary,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(segment, title + ", " + option.DisplayName());
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(segment, on ? L("已选择", "Selected") : "");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(segment, StrengthText.Line(option));
            ToolTipService.SetToolTip(segment, StrengthText.Line(option));
            segment.Click += (_, _) =>
            {
                _settings.PolishStrength = strength;
                Render(force: false);
            };
            row.Children.Add(segment);
        }
        // On the settings pages' own track (SegmentedChoice).
        var track = new Border
        {
            Padding = new Thickness(2),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Background = Sheet.ControlFillBrush,
            Child = row,
        };
        return Module(new BesideOrUnderPanel
        {
            Gap = Space.S, Margin = new Thickness(Space.M, Space.S, Space.M, Space.S), Children = { name, track },
        });
    }

    /// <summary>"New mode ›" on its own quiet line, in the secondary colour with no fill until the pointer is over it.</summary>
    private Button NewModeLine()
    {
        var title = L("新建模式", "New mode");
        var line = ListRowButton(Ui.Text(title + "\u00A0›", TextRole.Caption, Ui.Secondary));
        line.Padding = new Thickness(Space.M, Space.XS, Space.M, Space.XS); // the tiles' own inset
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(line, title);
        ToolTipService.SetToolTip(line, L("在「模式」里设置", "Set in Modes"));
        line.Click += (_, _) =>
        {
            Dismiss();
            OpenLanded(YourModesAnchor);
        };
        return line;
    }

    /// <summary>
    /// What the dictation key runs in the app that was in front as the panel opened (WO-154), when its profile's mode runs;
    /// null otherwise. The title's line names the app (<see cref="FrontLegend"/>), and the mode's row has the dot (WO-160).
    /// </summary>
    private AppProfile.FrontModeLine? FrontMode()
    {
        var front = UISnapshots.Active ? SnapshotFrontApp : _appBefore;
        return front is null ? null : AppProfile.FrontMode(_settings.AppProfiles, _settings.CustomModes, front);
    }

    /// <summary>Modes › Modes › Your modes, where the tile lands (WO-125).</summary>
    private static SettingsAnchor YourModesAnchor => new(SettingsPage.Modes, HomeModes.SectionTitle, L("你的模式", "Your modes"));

    /// <summary>
    /// The Your modes tile with modes on (WO-154), on the panel's module fill: "Your modes · 3" with the sparkle in Keys &amp;
    /// modes' hue (a click opens Modes › Modes, as the tile with none does), at its end "● Runs in Outlook" when the
    /// app in front runs a mode (<see cref="FrontLegend"/>; "In Outlook: Email reply" under it when that mode has no row
    /// here), then one row a mode, in the speaker's order: its name
    /// on up to two lines, and its keys (or "Not set"), a click opening the mode's page in Keys &amp;
    /// modes. As tall as its rows, of which there are at most <see cref="PanelModeList.Most"/>; with more modes, "All
    /// modes ›" under them landing on Modes › Modes, as the title does (WO-193). The row of the mode the app in
    /// front runs has the legend's small dot in Modes' hue in the glyph's column, so it adds no height (WO-160). As macOS'
    /// YourModesList.
    /// </summary>
    private FrameworkElement YourModesList(string title, List<CustomMode> listed)
    {
        var theme = Brand.ThemeOf(_root);
        // 4.1: ink, not the page's hue (a colour per mode looked generated).
        var hueColor = Brand.HighContrast ? (Windows.UI.Color?)null : Brand.Rgb(theme == ElementTheme.Dark ? Brand.Ink.Dark : Brand.Ink.Light);
        var hue = hueColor is { } shade ? new SolidColorBrush(shade) : PageHue.Brush(SettingsPage.Modes);
        var stack = new StackPanel { Spacing = Space.XS, Padding = new Thickness(Space.XS) };

        var icon = Ui.Icon(Glyphs.Compose, IconSize.Medium, hue);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var heading = Ui.Text(title, TextRole.Body);
        heading.TextTrimming = TextTrimming.CharacterEllipsis;
        heading.VerticalAlignment = VerticalAlignment.Center;
        var headingRow = ListRowGrid();
        headingRow.Children.Add(icon);
        Grid.SetColumn(heading, 1);
        headingRow.Children.Add(heading);
        var frontMode = FrontMode();
        var (shownRows, moreRows) = PanelModeList.Shown(listed.Count);
        var isFrontShown = frontMode is { } inFront && listed.Take(shownRows).Any(mode => mode.Id == inFront.Mode.Id);
        if (isFrontShown)
        {
            var legend = FrontLegend(frontMode!.AppName, hue);
            Grid.SetColumn(legend, 2);
            headingRow.Children.Add(legend);
        }
        var header = ListRowButton(headingRow);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(header, title);
        ToolTipService.SetToolTip(header, L("在「模式」里设置", "Set in Modes"));
        header.Click += (_, _) =>
        {
            Dismiss();
            OpenLanded(YourModesAnchor);
        };
        stack.Children.Add(header);

        if (!isFrontShown && FrontLine() is { } front)
        {
            // Under the title, at the rows' text edge: what the app in front runs, on up to two lines, when no row shows it.
            var frontText = Ui.Text(front, TextRole.Caption, Ui.Secondary, wrap: true);
            frontText.MaxLines = 2;
            frontText.TextTrimming = TextTrimming.CharacterEllipsis;
            frontText.Margin = new Thickness(Space.S + IconSize.Medium + Space.S, 0, Space.S, 0);
            stack.Children.Add(frontText);
        }

        var rows = new StackPanel { Spacing = 1 };
        foreach (var mode in listed.Take(shownRows))
        {
            var keys = ModeKeys(mode);
            var isMarked = frontMode is not null && frontMode.Mode.Id == mode.Id;
            // Whole, on up to two lines: a name is at most 24 characters (CustomModes.NameLimit).
            var name = Ui.Text(mode.Name, TextRole.Body, wrap: true);
            name.MaxLines = 2;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.VerticalAlignment = VerticalAlignment.Center;
            FrameworkElement trailing = keys is not null
                ? new KeyCaps { Caps = keys, VerticalAlignment = VerticalAlignment.Center }
                : Ui.Text(L("未设置", "Not set"), TextRole.Caption, Ui.Secondary);
            trailing.VerticalAlignment = VerticalAlignment.Center;
            var rowGrid = ListRowGrid();
            if (isMarked)
            {
                // The glyph's column: the dot for the mode the app in front runs.
                rowGrid.Children.Add(Dot(hue));
            }
            Grid.SetColumn(name, 1);
            rowGrid.Children.Add(name);
            Grid.SetColumn(trailing, 2);
            rowGrid.Children.Add(trailing);
            var row = ListRowButton(rowGrid);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(row, mode.Name);
            var keyText = keys is not null ? string.Join(" + ", keys) : L("未设置", "Not set");
            var markedApp = frontMode?.AppName ?? "";
            var runsHere = L($"在「{markedApp}」里运行", $"Runs in {markedApp}");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(row, isMarked ? runsHere + ", " + keyText : keyText);
            ToolTipService.SetToolTip(row, isMarked ? mode.Name + " · " + runsHere : mode.Name);
            var anchor = new SettingsAnchor(SettingsPage.Modes, HomeModes.SectionTitle, mode.Name, Opens: true);
            row.Click += (_, _) =>
            {
                Dismiss();
                OpenLanded(anchor);
            };
            rows.Children.Add(row);
        }
        if (moreRows > 0)
        {
            // "All modes ›", at the rows' text edge.
            var moreLabel = L("全部模式", "All modes");
            var moreText = Ui.Text(moreLabel + "\u00A0›", TextRole.Caption, Ui.Secondary);
            moreText.TextTrimming = TextTrimming.CharacterEllipsis;
            moreText.VerticalAlignment = VerticalAlignment.Center;
            var moreGrid = ListRowGrid();
            Grid.SetColumn(moreText, 1);
            Grid.SetColumnSpan(moreText, 2);
            moreGrid.Children.Add(moreText);
            var moreRow = ListRowButton(moreGrid);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(moreRow, moreLabel);
            ToolTipService.SetToolTip(moreRow, L("在「模式」里设置", "Set in Modes"));
            moreRow.Click += (_, _) =>
            {
                Dismiss();
                OpenLanded(YourModesAnchor);
            };
            rows.Children.Add(moreRow);
        }
        stack.Children.Add(rows);
        return Module(stack);
    }

    /// <summary>The side of the dot on the row of the mode the app in front runs (WO-160), as macOS'.</summary>
    private const double MarkDot = 6;
    /// <summary>The most room the legend's text has beside the title; the marked row's tooltip has a longer app's name whole.</summary>
    private const double LegendMax = 144;

    private static Microsoft.UI.Xaml.Shapes.Ellipse Dot(Brush hue) => new()
    {
        Width = MarkDot,
        Height = MarkDot,
        Fill = hue,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>
    /// "● Runs in Outlook" at the end of the title's line: what the dot on a row below says (WO-204; it was a line of its own,
    /// "In Outlook: Email reply", which said the row's name again).
    /// </summary>
    private static StackPanel FrontLegend(string app, Brush hue)
    {
        var text = Ui.Text(L($"在「{app}」里运行", $"Runs in {app}"), TextRole.Caption, Ui.Secondary);
        text.MaxWidth = LegendMax;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.VerticalAlignment = VerticalAlignment.Center;
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { Dot(hue), text } };
    }

    /// <summary>A row of the Your modes list: the glyph's column (16 wide, empty under the title), the text, the keys.</summary>
    private static Grid ListRowGrid()
    {
        var grid = new Grid { ColumnSpacing = Space.S };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(IconSize.Medium) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        return grid;
    }

    /// <summary>A row of the Your modes list as a button with no fill until the pointer is over it, as Recent's rows.</summary>
    private static Button ListRowButton(UIElement content) => new()
    {
        Content = content,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        BorderThickness = new Thickness(0),
    };

    /// <summary>
    /// A switch's caption: Translate's keys and language, Edit selection's chord, a mode's fixed line; <paramref name="whole"/>:
    /// all of it, for the tooltip. As macOS.
    /// </summary>
    private string PanelCaption(HomeMode mode, bool whole = false)
    {
        if (mode == HomeMode.Translate)
        {
            var languageId = _settings.TranslationLanguage == AppSettings.OtherTranslationLanguage
                ? _settings.TranslationOtherLanguage : _settings.TranslationLanguage;
            // The keys first, as Home and Edit selection show them (WO-70), then the language named in the app's language
            // ("Right Alt + Shift → Englisch", "→ 英语"; round 9b judge), one name with Modes and Links (WO-111). The
            // target is one unbreakable run and "→" stays with it, so a line breaks only inside the keys (never "英 / 语");
            // the keys alone when no language is set. The tile says what fits one line of it (WO-204), "+ Shift → English".
            var chord = _settings.TranslationChord.KeyCap();
            var translationKeys = _settings.Hotkey.DisplayName + " + " + chord;
            if (TypelessCore.TranslationTarget.From(languageId) is not { } target) return translationKeys;
            if (whole) return TypelessCore.TranslationTarget.ChordCaption(translationKeys, target.LocalizedName());
            var like = Ui.Text("", TextRole.Caption);
            return target.PanelCaption(translationKeys, chord, Localization.Resolved, text => TextFit.Width(like, text) <= ModeTileTextWidth);
        }
        if (mode == HomeMode.EditSelection) return _settings.Hotkey.DisplayName + " + " + _settings.CommandChord.KeyCap();
        return mode.FixedCaption() ?? "";
    }

    /// <summary>
    /// A mode tile: its 16 px glyph in its page's hue (filled while on; the lifted hue in Dark, <see cref="Hue.Glyph"/>),
    /// the title in Body on up to two lines (round 9b judge: "Auswahl bear…" in German), the state or chord in Caption on
    /// one; at least 52 tall, the row growing with a title of two lines. On, it stands on its page's hue at 13 % with a
    /// filled check in that hue in its top corner (round 9b judge: the soft selection alone barely told it from the others); off,
    /// on the panel's module fill. No ring: a 2 px ink ring read as the keyboard focus (round 13b SF-12, WO-64), except
    /// in high contrast, where the theme's strong stroke says it. Narrator reads the title, then On or Off (or Clean-up's
    /// strength) and the caption.
    /// </summary>
    private Button ModeTile(string title, string caption, string glyph, SettingsPage page, bool isOn, bool toggles = true, string? whole = null)
    {
        var theme = Brand.ThemeOf(_root);
        // 4.1: ink, not the page's hue (a colour per mode looked generated).
        var hueColor = Brand.HighContrast ? (Windows.UI.Color?)null : Brand.Rgb(theme == ElementTheme.Dark ? Brand.Ink.Dark : Brand.Ink.Light);
        var hue = hueColor is { } shade ? new SolidColorBrush(shade) : PageHue.Brush(page);
        var icon = Ui.Icon(glyph, IconSize.Medium, hue, filled: isOn);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var name = Ui.Text(title, TextRole.Body, wrap: true);
        name.MaxLines = 2;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        // The caption may take a second line too (round 13c SF-10: "Während du spr…" was cut), the row growing with it.
        var state = Ui.Text(caption, TextRole.Caption, Ui.Secondary, wrap: true);
        state.MaxLines = 2;
        state.TextTrimming = TextTrimming.CharacterEllipsis;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, state } };
        var content = new Grid { ColumnSpacing = Space.S };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.Children.Add(icon);
        Grid.SetColumn(text, 1);
        content.Children.Add(text);
        if (isOn)
        {
            // The check sits in the tile's corner, over the padding, so it takes no width from the title (the same as
            // macOS, round 13c MF-1, where beside the title it broke German "Bereinigung" as "Bereinigun / g").
            var check = Ui.Icon(Glyphs.Completed, IconSize.Small, hue, filled: true);
            check.HorizontalAlignment = HorizontalAlignment.Right;
            check.VerticalAlignment = VerticalAlignment.Top;
            check.Margin = new Thickness(0, -(Space.S - Space.XS), -(Space.M - Space.XS), 0);
            check.IsHitTestVisible = false;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(check, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            Grid.SetColumnSpan(check, 2);
            content.Children.Add(check);
        }
        Brush HueFill(double alpha) => hueColor is { } tint
            ? new SolidColorBrush(Windows.UI.Color.FromArgb((byte)Math.Round(alpha * 255), tint.R, tint.G, tint.B))
            : Brand.Brush(Brand.Ink, theme, alpha);
        var onFill = Brand.HighContrast ? Palette.Theme("ControlFillColorSecondaryBrush") : HueFill(0.13);
        var ring = Brand.HighContrast ? Palette.Theme("ControlStrongStrokeColorDefaultBrush") : Palette.Theme("CardStrokeColorDefaultBrush");
        // High contrast's 2 px ring takes a pixel more of the edge, so the padding gives one back and the text doesn't move.
        var edge = isOn && Brand.HighContrast ? 2 : 1;
        var button = new Button
        {
            Content = content,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            // Stretched, so the check's corner is the tile's even when the row grows; the glyph and text center themselves.
            VerticalContentAlignment = VerticalAlignment.Stretch,
            MinHeight = ModeTileHeight,
            Padding = new Thickness(Space.M + 1 - edge, Space.S + 1 - edge, Space.M + 1 - edge, Space.S + 1 - edge),
            CornerRadius = new CornerRadius(Radius.Overlay),
            BorderThickness = new Thickness(edge),
            BorderBrush = isOn ? ring : Palette.Theme("CardStrokeColorDefaultBrush"),
            Background = isOn ? onFill : Palette.Theme("ControlFillColorSecondaryBrush"),
        };
        if (isOn)
        {
            // The tint (and high contrast's ring) hold under the pointer and while pressed, where the button's own
            // states would put back the plain stroke and fill.
            var onHover = Brand.HighContrast ? Palette.Theme("ControlFillColorTertiaryBrush") : HueFill(0.18);
            button.Resources["ButtonBackgroundPointerOver"] = onHover;
            button.Resources["ButtonBackgroundPressed"] = onFill;
            button.Resources["ButtonBorderBrushPointerOver"] = ring;
            button.Resources["ButtonBorderBrushPressed"] = ring;
        }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, title);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(button, toggles ? (isOn ? L("开", "On") : L("关", "Off")) : caption);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(button, whole ?? caption);
        // The whole caption, should its second line still cut it, or the tile say only what fits one (WO-204).
        if (caption.Length > 0) ToolTipService.SetToolTip(button, whole ?? caption);
        return button;
    }

    /// <summary>A block of the panel: the control fill, like the macOS panel's modules, in the overlay radius.</summary>
    private static Border Module(UIElement child) => new()
    {
        Background = Palette.Theme("ControlFillColorSecondaryBrush"),
        BorderBrush = Palette.Theme("CardStrokeColorDefaultBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(Radius.Overlay),
        Child = child,
    };

    /// <summary>
    /// The status module's mark: the brand's voice bars and caret in a neutral 34 px circle. At rest all ink; while
    /// recording the bars are amber and breathe; while processing the caret is crimson and a 2 px crimson arc turns
    /// round the circle once every 1.2 s. With animations off nothing moves: the bars stay still and the arc stands at
    /// 30 %.
    /// </summary>
    private static FrameworkElement StatusMark(SessionPhase state, bool still)
    {
        const double size = 34;
        var mark = new VoiceBars
        {
            TileSize = 22,
            BarBrush = state == SessionPhase.Recording ? Brand.VoiceFillBrush : Brand.InkBrush,
            CaretBrush = state == SessionPhase.Processing ? Brand.CaretBrush : Brand.InkBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var circle = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(circle, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        // A circle that shows on the module's own fill (round 9b judge: the control fill was 247 on a 246 card in Light,
        // so the bars floated): the alt fill with the card's hairline, as macOS' circle.
        circle.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(size / 2),
            Background = Palette.Resource<Brush?>("ControlAltFillColorTertiaryBrush", null) ?? Palette.Theme("ControlFillColorTertiaryBrush"),
            BorderBrush = Palette.Theme("CardStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1),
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
        var title = Ui.Text(L("本月花费", "Spent this month"), TextRole.Body);
        title.VerticalAlignment = VerticalAlignment.Center;
        var amount = Ui.Text(UsageFormat.Spend(month.Spent), TextRole.Headline);
        amount.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(amount, 1);
        var figures = new Grid { ColumnSpacing = Space.S };
        figures.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        figures.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        figures.Children.Add(title);
        figures.Children.Add(amount);
        var panel = new StackPanel { Spacing = Space.S, Padding = new Thickness(Space.M, Space.S, Space.M, Space.S) };
        panel.Children.Add(figures);
        panel.Children.Add(HomePage.LimitBar(month.Spent, month.Limit, new Thickness(0)));
        return Module(panel);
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

    private FrameworkElement? Recent()
    {
        // The last three (round 9: was five).
        var records = _history.Records.Where(r => r.OutputText.Length > 0).Take(RecentRows).ToList();
        if (records.Count == 0) return null;
        var stack = new StackPanel { Spacing = Space.XS };
        // The rows' own inset: the label's edge is the rows' text's edge, "Click to copy" ends where their stamps do.
        var header = new Grid { Padding = new Thickness(Space.S, 0, Space.S, 0) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = Ui.Text(L("最近", "Recent"), TextRole.Caption, Ui.Secondary);
        title.FontWeight = FontWeights.SemiBold; // a weight variant of Caption, never another size
        header.Children.Add(title);
        var hint = Ui.Text(L("点击复制", "Click to copy"), TextRole.Caption, Ui.Secondary);
        Grid.SetColumn(hint, 1);
        header.Children.Add(hint);
        stack.Children.Add(header);

        var list = new StackPanel { Spacing = 1 };
        foreach (var record in records) list.Children.Add(RecentRow(record));
        stack.Children.Add(list);
        return stack;
    }

    /// <summary>
    /// A dictation in one line: its text trimmed at the end and a short stamp at the trailing edge
    /// (<see cref="RecentStamp"/>: the time today, "Yesterday", the weekday this week, else the date), so the text keeps
    /// the room. Under the pointer (or with keyboard focus), and once copied, the stamp gives way to the copy glyph (and then
    /// the check): "Click to copy" says it for every row, and the tooltip has the full date and time.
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

        var button = new Button
        {
            Content = grid,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
        };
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
    /// dictation and Undo last insertion together at the start, Quit alone at the end past a divider (Settings moved to the
    /// header). Each is named by its tooltip, with its shortcut when it has one, and for Narrator; the tray icon's menu
    /// still lists them by name.
    /// </summary>
    private FrameworkElement Band()
    {
        var grid = new Grid { ColumnSpacing = Space.XS };
        // Ask is a tile of the modes now (WO-98), above the switches.
        const int leading = 4;
        for (var i = 0; i < leading; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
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
        // Quit stands apart: a hairline divider before it.
        var divider = new Border
        {
            Width = 1,
            Height = Space.L,
            Background = Palette.Theme("DividerStrokeColorDefaultBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Space.XS, 0, Space.XS, 0),
        };
        Grid.SetColumn(divider, leading + 1);
        grid.Children.Add(divider);
        Grid.SetColumn(quit, leading + 2);
        grid.Children.Add(quit);
        return grid;
    }

    /// <summary>
    /// A command of the band (or the header's Settings, at <paramref name="iconSize"/>): <see cref="Command"/> in a 32 × 32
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
                : Ui.Icon(glyph, iconSize),
            Style = Subtle,
            HorizontalAlignment = HorizontalAlignment.Center,
            IsEnabled = enabled,
        };
        Ui.Label(button, title);
        if (shortcut != null) ToolTipService.SetToolTip(button, $"{title} ({shortcut})");
        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        button.Resources["ButtonBackgroundDisabled"] = transparent;
        button.Resources["ButtonBorderBrushDisabled"] = transparent;
        // The fade alone says it's off: the glyph keeps the text colour rather than also turning the disabled grey.
        button.Resources["ButtonForegroundDisabled"] = Ui.Primary;
        button.Opacity = enabled ? 1 : 0.4;
        button.IsEnabledChanged += (_, _) => button.Opacity = button.IsEnabled ? 1 : 0.4;
        return button;
    }

    /// <summary>
    /// The undo arrow, 16 × 16 in the text colour with 1.5 px round strokes, as Fluent's arrow_undo and macOS'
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
            Stroke = Ui.Primary,
            StrokeThickness = 1.5,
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
/// A name and its control (WO-182): beside each other, the control at the end, where both fit on one line; otherwise the
/// control under the name, across the whole width.
/// </summary>
internal sealed class BesideOrUnderPanel : Panel
{
    public double Gap { get; set; }
    private bool _beside;

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var open = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
        var (name, control) = (Children[0], Children[1]);
        name.Measure(open);
        control.Measure(open);
        var needed = name.DesiredSize.Width + 2 * Gap + control.DesiredSize.Width;
        _beside = needed <= availableSize.Width;
        var width = double.IsInfinity(availableSize.Width) ? needed : availableSize.Width;
        if (_beside) return new Windows.Foundation.Size(width, Math.Max(name.DesiredSize.Height, control.DesiredSize.Height));
        control.Measure(new Windows.Foundation.Size(availableSize.Width, double.PositiveInfinity));
        return new Windows.Foundation.Size(width, name.DesiredSize.Height + Gap + control.DesiredSize.Height);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        var (name, control) = (Children[0], Children[1]);
        if (_beside)
        {
            name.Arrange(new Windows.Foundation.Rect(0, 0, name.DesiredSize.Width, finalSize.Height));
            var width = control.DesiredSize.Width;
            var height = control.DesiredSize.Height;
            control.Arrange(new Windows.Foundation.Rect(finalSize.Width - width, (finalSize.Height - height) / 2, width, height));
        }
        else
        {
            name.Arrange(new Windows.Foundation.Rect(0, 0, finalSize.Width, name.DesiredSize.Height));
            var top = name.DesiredSize.Height + Gap;
            control.Arrange(new Windows.Foundation.Rect(0, top, finalSize.Width, Math.Max(0, finalSize.Height - top)));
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
