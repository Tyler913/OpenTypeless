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

namespace OpenTypeless.UI;

/// <summary>
/// The panel shown when clicking the tray icon. It is sized to its content before it is shown and anchored to
/// the icon on whichever edge the taskbar is, and closes when it loses focus, like a macOS transient popover.
/// </summary>
public sealed class PopoverWindow : Window
{
    public const double WidthDips = 340;
    private const double MarginDips = 12;

    private readonly SessionController _controller;
    private readonly Action<SettingsPage?> _openSettings;
    private readonly Action _quit;
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly HistoryStore _history = HistoryStore.Shared;
    private readonly Grid _root = new();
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

    public nint Hwnd { get; }
    public bool IsOpen { get; private set; }

    /// <summary>
    /// Snapshots only (<see cref="UISnapshots"/>): the state to draw instead of the controller's, held still as with
    /// animations off, so CI sees the recording and processing looks. Null in the app.
    /// </summary>
    internal SessionPhase? SnapshotState { get; init; }

    private SessionPhase State => SnapshotState ?? _controller.State;

    public PopoverWindow(SessionController controller, Action<SettingsPage?> openSettings, Action quit)
    {
        _controller = controller;
        _openSettings = openSettings;
        _quit = quit;
        Title = "OpenTypeless";
        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WindowHelpers.MakeFloating(this);
        SystemBackdrop = new DesktopAcrylicBackdrop();
        Content = _root;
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
            e.Cancel = true;
            Dismiss();
        };
        // The Brand brushes are resolved as the content is built, so a theme switch while it's open builds it again.
        _root.ActualThemeChanged += (_, _) => RefreshIfOpen();
        _controller.StateChanged += RefreshIfOpen;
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
        var front = Win32.GetForegroundWindow();
        Win32.GetWindowThreadProcessId(front, out var owner);
        _windowBefore = owner == (uint)Environment.ProcessId
                        || Win32.ClassName(front) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW"
            ? 0 : front;
        _root.Children.Clear();
        _root.Children.Add(BuildContent());
        IsOpen = true;
        Place();
        AppWindow.Show();
        Activate();
        ForegroundHelper.Bring(Hwnd);
        // Measure again once the content is live in the window (fonts are only final then).
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, Place);
    }

    public void Dismiss()
    {
        if (!IsOpen) return;
        Services.AppLog.Debug("popover", "dismiss");
        IsOpen = false;
        _hiddenAt = DateTimeOffset.Now;
        AppWindow.Hide();
    }

    private void RefreshIfOpen()
    {
        if (!IsOpen) return;
        _root.Children.Clear();
        _root.Children.Add(BuildContent());
        Place();
    }

    /// <summary>Pins the window to the content's height and anchors it to the tray icon.</summary>
    private void Place()
    {
        var center = new Win32.POINT { X = (_anchor.Left + _anchor.Right) / 2, Y = (_anchor.Top + _anchor.Bottom) / 2 };
        var (work, monitor, scale) = WindowHelpers.MonitorAt(center);
        _root.Measure(new Windows.Foundation.Size(WidthDips, double.PositiveInfinity));
        var heightDips = _root.DesiredSize.Height > 1 ? _root.DesiredSize.Height : 460;
        var width = (int)Math.Round(WidthDips * scale);
        // Never taller than the space above the taskbar.
        var height = Math.Min((int)Math.Round(heightDips * scale), work.Bottom - work.Top - (int)(40 * scale));
        var margin = (int)Math.Round(MarginDips * scale);

        int x, y;
        if (work.Bottom < monitor.Bottom) // taskbar at the bottom (the usual place)
        {
            x = center.X - width / 2;
            y = work.Bottom - margin - height;
        }
        else if (work.Top > monitor.Top) // top
        {
            x = center.X - width / 2;
            y = work.Top + margin;
        }
        else if (work.Left > monitor.Left) // left
        {
            x = work.Left + margin;
            y = center.Y - height / 2;
        }
        else if (work.Right < monitor.Right) // right
        {
            x = work.Right - margin - width;
            y = center.Y - height / 2;
        }
        else // auto-hidden taskbar: assume the bottom
        {
            x = center.X - width / 2;
            y = work.Bottom - margin - height;
        }
        x = Math.Clamp(x, work.Left + margin, work.Right - margin - width);
        y = Math.Clamp(y, work.Top + margin, Math.Max(work.Top + margin, work.Bottom - margin - height));
        WindowHelpers.PlaceClient(this, new RectInt32(x, y, width, height));
    }

    // MARK: Content

    private FrameworkElement BuildContent()
    {
        var stack = new StackPanel { Spacing = Space.M, Padding = new Thickness(Space.L, Space.L, Space.L, Space.M), Width = WidthDips };
        stack.Children.Add(Header());
        stack.Children.Add(StatusModule());
        if (TodayLine() is { } today) stack.Children.Add(today);
        if (SpendModule() is { } spend) stack.Children.Add(spend);
        if (Warnings() is { } warnings) stack.Children.Add(warnings);
        if (Recent() is { } recent) stack.Children.Add(recent);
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
            Child = Footer(),
        };
        var grid = new Grid { Width = WidthDips };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(scroll);
        Grid.SetRow(footer, 1);
        grid.Children.Add(footer);
        return grid;
    }

    private FrameworkElement Header()
    {
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new AppTile { TileSize = 28 });
        var name = Ui.Text("OpenTypeless", TextRole.Headline);
        name.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);
        // A pill only while something is under way; what needs setting up is said once, by its notice below (as the
        // settings sidebar marks it with a dot, not a pill).
        var pill = State switch
        {
            SessionPhase.Recording => Pill(L("录音中", "Recording"), Brand.VoiceBrush),
            SessionPhase.Processing => Pill(L("处理中", "Processing"), Brand.CaretBrush),
            _ => null,
        };
        if (pill != null)
        {
            Grid.SetColumn(pill, 2);
            grid.Children.Add(pill);
        }
        return grid;
    }

    /// <summary>A <see cref="StatusPill"/> in a Brand colour: a dot and the text in it, on the colour at 13 %.</summary>
    private static Border Pill(string text, Brush brush)
    {
        var label = Ui.Text(text, TextRole.Caption, brush);
        label.FontWeight = FontWeights.SemiBold; // a weight variant of Caption, never another size
        var dot = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 6, Height = 6, Fill = brush, VerticalAlignment = VerticalAlignment.Center };
        return new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(Space.S, 2, Space.S, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Background = brush is SolidColorBrush solid ? new SolidColorBrush(solid.Color) { Opacity = 0.13 } : null,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { dot, label } },
        };
    }

    /// <summary>
    /// What the app is doing, on a tile like Quick Settings': the app's mark in a neutral circle, coloured by the state
    /// (ink at rest, amber bars while recording, a crimson caret and ring while processing), and how to dictate.
    /// </summary>
    private FrameworkElement StatusModule()
    {
        var title = State switch
        {
            SessionPhase.Recording => Ui.Text(L("录音中", "Recording"), TextRole.Headline),
            SessionPhase.Processing => Ui.Text(L("处理中", "Processing"), TextRole.Headline),
            _ => (FrameworkElement)new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    Centered(Ui.Text(L("按住", "Hold"), TextRole.Headline)),
                    new KeyCaps { Caps = _settings.Hotkey.KeyCaps, VerticalAlignment = VerticalAlignment.Center },
                    Centered(Ui.Text(L("说话", "and speak"), TextRole.Headline)),
                },
            },
        };
        var tip = Ui.Text(L("轻点一下进入免手持 · Esc 取消", "Tap once for hands-free · Esc to cancel"), TextRole.Caption, Ui.Secondary);
        tip.TextTrimming = TextTrimming.CharacterEllipsis;
        var text = new StackPanel { Spacing = Space.XS, VerticalAlignment = VerticalAlignment.Center, Children = { title, tip } };
        var grid = new Grid { ColumnSpacing = Space.M, Padding = new Thickness(Space.M) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(StatusMark(State, still: SnapshotState != null));
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return Module(grid);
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
        circle.Children.Add(new Border { CornerRadius = new CornerRadius(size / 2), Background = Palette.Theme("ControlFillColorSecondaryBrush") });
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
    /// Today in one line, once there has been a dictation today: the words and the time they saved. Text, not a chart,
    /// so the panel stays as short as a menu.
    /// </summary>
    private FrameworkElement? TodayLine()
    {
        var totals = UsageStore.Shared.Ledger.Today(UsageStore.Today);
        if (UsageFormat.Today(totals, _settings.TypingWordsPerMinute) is not { } summary) return null;
        var line = new Grid { Padding = new Thickness(Space.XS, 0, Space.XS, 0), ColumnSpacing = Space.S };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = Ui.Text(L("今天", "Today"), TextRole.Caption, Ui.Secondary);
        title.FontWeight = FontWeights.SemiBold; // a weight variant of Caption, as "Recent"
        line.Children.Add(title);
        var figures = Ui.Text(summary, TextRole.Caption, Ui.Secondary);
        figures.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(figures, 1);
        line.Children.Add(figures);
        return line;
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
        var panel = new StackPanel { Spacing = 6, Padding = new Thickness(Space.M, 10, Space.M, 10) };
        panel.Children.Add(figures);
        panel.Children.Add(HomePage.LimitBar(month.Spent, month.Limit, new Thickness(0)));
        return Module(panel);
    }

    private static TextBlock Centered(TextBlock text)
    {
        text.VerticalAlignment = VerticalAlignment.Center;
        return text;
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
                _openSettings(page);
            };
            // Warning severity: the system's own yellow, the panel's one word about it.
            stack.Children.Add(new NoticeBar(Glyphs.Warning, Tint.Orange, text, fix));
        }
        if (failed != null)
        {
            var duration = Formatting.DurationLabel(failed.Duration);
            var retry = new Button { Content = L("重试", "Retry") };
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

    /// <summary>The last dictation, when it failed. A transcribed file is retried from History instead: its text is never pasted.</summary>
    private DictationRecord? FailedRecord()
    {
        if (State != SessionPhase.Idle) return null;
        var last = _history.Records.FirstOrDefault();
        // An edit of a selection can't be run again without its selection.
        return last is { Status: DictationStatus.Failed, HasAudio: true, IsFile: false, IsCommand: false } ? last : null;
    }

    private FrameworkElement? Recent()
    {
        var records = _history.Records.Where(r => r.OutputText.Length > 0).Take(5).ToList();
        if (records.Count == 0) return null;
        var stack = new StackPanel { Spacing = 6 };
        var header = new Grid { Padding = new Thickness(Space.XS, 0, Space.XS, 0) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = Ui.Text(L("最近", "Recent"), TextRole.Caption, Ui.Secondary);
        title.FontWeight = FontWeights.SemiBold; // a weight variant of Caption, never another size
        header.Children.Add(title);
        var hint = Ui.Text(L("点击复制", "Click to copy"), TextRole.Caption, Ui.Tertiary);
        Grid.SetColumn(hint, 1);
        header.Children.Add(hint);
        stack.Children.Add(header);

        var list = new StackPanel { Spacing = 1 };
        foreach (var record in records) list.Children.Add(RecentRow(record));
        stack.Children.Add(list);
        return stack;
    }

    private Button RecentRow(DictationRecord record)
    {
        var copied = _copiedId == record.Id;
        var text = Ui.Text(Formatting.OneLine(record.OutputText), TextRole.Body, wrap: true);
        text.MaxLines = 2;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        var meta = Ui.Text($"{Formatting.ShortStamp(record.Date)} · {Formatting.DurationLabel(record.Duration)}", TextRole.Caption, Ui.Tertiary);
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new StackPanel { Spacing = 3, Children = { text, meta } });
        // The copy glyph only under the pointer (or with keyboard focus), and the check once copied: "Click to copy"
        // says it for every row.
        var icon = Ui.Icon(copied ? Glyphs.Completed : Glyphs.Copy, IconSize.Small, copied ? Palette.Brush(Tint.Green) : Ui.Secondary, filled: copied);
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 3, 0, 0);
        icon.Opacity = copied ? 1 : 0;
        Grid.SetColumn(icon, 1);
        grid.Children.Add(icon);

        var button = new Button
        {
            Content = grid,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(Space.S, 7, Space.S, 7),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, record.OutputText);
        // Right-click: clean it up another way, or translate it (copied, like the row's own click).
        if (RedoMenu.AppliesTo(record))
        {
            var menu = new MenuFlyout();
            foreach (var item in RedoMenu.Items(record, _controller)) menu.Items.Add(item);
            button.ContextFlyout = menu;
        }
        if (!copied)
        {
            void Show(bool shown) => icon.Opacity = shown ? 1 : 0;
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
            RefreshIfOpen();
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
    /// The band's six commands, icon-only and evenly spread, each named by its tooltip (with the shortcut, when there
    /// is one) and for Narrator: Settings, History, Scratchpad, Paste last dictation, Undo last insertion, Quit.
    /// </summary>
    private FrameworkElement Footer()
    {
        var grid = new Grid();
        for (var i = 0; i < 6; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var settings = Command(Glyphs.Settings, L("设置", "Settings"));
        settings.Click += (_, _) =>
        {
            Dismiss();
            _openSettings(null);
        };

        var history = Command(Glyphs.History, L("历史", "History"));
        history.Click += (_, _) =>
        {
            Dismiss();
            _openSettings(SettingsPage.History);
        };

        // The Scratchpad, to dictate a note.
        var scratchpad = Command(Glyphs.Page, L("草稿本", "Scratchpad"), _settings.Shortcut(ShortcutAction.OpenScratchpad)?.DisplayName);
        scratchpad.Click += (_, _) =>
        {
            Dismiss();
            ScratchpadWindow.Open();
        };

        // Puts the newest dictation at the cursor of the window that had focus before the panel opened.
        var action = ShortcutAction.PasteLastDictation;
        var pasteLast = Command(Glyphs.Paste, action.Title(), _settings.Shortcut(action)?.DisplayName,
                                enabled: State == SessionPhase.Idle && _history.Records.Count > 0);
        pasteLast.Click += (_, _) =>
        {
            Dismiss();
            _controller.PasteLastDictation(null, _windowBefore);
        };

        // Takes back what the last dictation put in the window that had focus before the panel opened.
        var undoAction = ShortcutAction.UndoLastInsertion;
        // The Undo arrow, as macOS' arrow.uturn.backward: a ✕ beside Quit read as "close the panel" (WO-20).
        var undoLast = Command(Glyphs.Undo, undoAction.Title(), _settings.Shortcut(undoAction)?.DisplayName,
                               enabled: State == SessionPhase.Idle && _controller.LastInsertion != null);
        undoLast.Click += (_, _) =>
        {
            Dismiss();
            _controller.UndoLastInsertion(null);
        };

        var quit = Command(Glyphs.Power, L("退出 OpenTypeless", "Quit OpenTypeless"));
        quit.Click += (_, _) => _quit();

        Button[] commands = [settings, history, scratchpad, pasteLast, undoLast, quit];
        for (var i = 0; i < commands.Length; i++)
        {
            Grid.SetColumn(commands[i], i);
            grid.Children.Add(commands[i]);
        }
        return grid;
    }

    /// <summary>
    /// An icon-only command of the band: a 16 px regular glyph in a <see cref="Subtle"/> button, named for its tooltip and
    /// for Narrator. Disabled, it fades to 40 % and keeps no fill or border, so it never looks like a pressed box.
    /// </summary>
    private static Button Command(string glyph, string title, string? shortcut = null, bool enabled = true)
    {
        var button = new Button
        {
            // A glyph past the app's icon font is one of Windows' own (Segoe Fluent Icons), a FontIcon's default font.
            Content = glyph.Length == 1 && glyph[0] > Glyphs.Last
                ? new FontIcon { Glyph = glyph, FontSize = IconSize.Medium }
                : Ui.Icon(glyph, IconSize.Medium),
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

    /// <summary>A button with no fill or border until the pointer is over it, like the ones in Windows' own flyouts.</summary>
    private static Style Subtle
    {
        get
        {
            var style = new Style(typeof(Button)) { BasedOn = (Style)Application.Current.Resources["DefaultButtonStyle"] };
            style.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Microsoft.UI.Colors.Transparent)));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, new SolidColorBrush(Microsoft.UI.Colors.Transparent)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 7, 10, 7)));
            return style;
        }
    }
}
