using System.Globalization;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole, icons an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

/// <summary>
/// The chart in Home's band: a quiet pop-up that says what it shows, and under it the last 30 days as the voice they were
/// (<see cref="VoiceChart"/>) or the weeks of the last year (<see cref="ActivityHeatmap"/>). The choice is kept, and moves nothing
/// under it: both are as tall. As macOS' <c>BandChart</c>.
/// </summary>
internal sealed class BandChart : UserControl
{
    private readonly UsageLedger _ledger;
    private readonly AppSettings _settings;
    private readonly TextBlock _title = Ui.Text("", TextRole.Caption, Ui.Secondary);
    private readonly Button _choice;
    private readonly ContentControl _picture = new()
    {
        IsTabStop = false,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        HorizontalAlignment = HorizontalAlignment.Stretch,
    };

    /// <param name="growth">How its bars come in, if they do (<see cref="VoiceGrowth"/>).</param>
    public BandChart(UsageLedger ledger, AppSettings settings, VoiceGrowth? growth = null)
    {
        _ledger = ledger;
        _settings = settings;
        IsTabStop = false;
        var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Small, Ui.Secondary);
        chevron.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        chevron.RenderTransform = new RotateTransform { Angle = 90 };
        chevron.VerticalAlignment = VerticalAlignment.Center;
        _choice = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { _title, chevron } },
            // Its text stands on the chart's edge, 8 over it; what can be hit reaches past it.
            Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
            Margin = new Thickness(-Space.S, -Space.XS, -Space.S, Space.XS),
            MinWidth = 0,
            MinHeight = 0,
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
        };
        _choice.Click += (_, _) =>
        {
            var menu = new MenuFlyout();
            foreach (var chart in Enum.GetValues<HomeChart>())
            {
                var item = new RadioMenuFlyoutItem { Text = chart.Title(), GroupName = "HomeChart", IsChecked = chart == _settings.HomeChart };
                item.Click += (_, _) =>
                {
                    _settings.HomeChart = chart;
                    Show();
                };
                menu.Items.Add(item);
            }
            menu.ShowAt(_choice);
        };
        Content = new StackPanel { Children = { _choice, _picture } };
        Show(growth);
    }

    private void Show(VoiceGrowth? growth = null)
    {
        var chart = _settings.HomeChart;
        _title.Text = chart.Title();
        AutomationProperties.SetName(_choice, chart.Title());
        if (chart == HomeChart.Weeks)
        {
            _picture.Content = new ActivityHeatmap { Ledger = _ledger };
            ToolTipService.SetToolTip(_choice, null);
            return;
        }
        var voice = new VoiceChart(_ledger, growth);
        _picture.Content = voice;
        ToolTipService.SetToolTip(_choice, voice.Average);
    }
}

/// <summary>
/// The chart's one motion: with no <paramref name="TodayFrom"/> every bar grows out of its dot, left to right, and the caret
/// last; with it only today's grows, from so many words, after a dictation.
/// </summary>
internal sealed record VoiceGrowth(int? TodayFrom = null);

/// <summary>
/// The last 30 days drawn as the app draws a voice: a bar a day, as tall as its words against the busiest day's, on one
/// middle line, in the voice's amber, running up to the caret, which is now. It's the app's own mark with the speaker's
/// month in it. A day without words is a grey dot. The day under the pointer says its date, dictations and words in a bubble,
/// as the weeks' squares do. Narrator reads it as one picture: "Last 30 days: 18,240 words, 412 today", and the average.
/// </summary>
internal sealed class VoiceChart : UserControl
{
    private const int Days = 30;
    private readonly (DateOnly Day, int Words, int Dictations)[] _days;
    private readonly int _busiest;
    private readonly Canvas _bars = new();
    private readonly DayBubble _bubble = new();
    private readonly string _summary;
    private int? _hovered;
    /// <summary>The motion while it runs, and since when. Without one the bars are at their height.</summary>
    private VoiceGrowth? _growth;
    private readonly System.Diagnostics.Stopwatch _clock = new();

    /// <summary>"Average on days you dictated: 512 words"; null before there's one.</summary>
    public string? Average { get; }

    public VoiceChart(UsageLedger ledger, VoiceGrowth? growth = null)
    {
        IsTabStop = false;
        var today = UsageStore.Today;
        _days = Enumerable.Range(0, Days).Select(i =>
        {
            var day = today.AddDays(i - (Days - 1));
            var usage = ledger.Day(day);
            return (day, usage?.Words ?? 0, usage?.Dictations ?? 0);
        }).ToArray();
        _busiest = _days.Max(day => day.Words);
        var total = UsageFormat.Count(_days.Sum(day => (long)day.Words));
        var now = UsageFormat.Count(_days[^1].Words);
        _summary = L($"最近 30 天：{total} 字，今天 {now} 字", $"Last 30 days: {total} words, {now} today");
        var active = _days.Where(day => day.Words > 0).Select(day => day.Words).ToArray();
        if (active.Length > 0)
        {
            var average = UsageFormat.Count((long)Math.Round(active.Average(), MidpointRounding.AwayFromZero));
            Average = L($"有听写的日子平均每天 {average} 字", $"Average on days you dictated: {average} words");
        }
        AutomationProperties.SetName(this, Average is null ? _summary : _summary + ". " + Average);
        // A transparent fill, so the pointer between two bars is still over the chart.
        Content = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Children = { _bars, _bubble } };
        SizeChanged += (_, e) =>
        {
            if (e.NewSize.Width != e.PreviousSize.Width) Render();
        };
        // The amber is the theme's: drawn again when it changes.
        ActualThemeChanged += (_, _) => Render();
        PointerMoved += (_, e) => Hover(DayAt(e.GetCurrentPoint(this).Position.X));
        PointerExited += (_, _) => Hover(null);
        if (growth is null || UISnapshots.Active || Motion.Reduced) return;
        Loaded += (_, _) =>
        {
            if (_growth != null || _clock.IsRunning) return;
            _growth = growth;
            _clock.Start();
            CompositionTarget.Rendering += OnFrame;
        };
        Unloaded += (_, _) => Settle();
    }

    /// <summary>
    /// Each frame draws where the clock is, not one step more: a window hidden in the middle comes back to bars at their height.
    /// </summary>
    private void OnFrame(object? sender, object e)
    {
        if (_clock.Elapsed.TotalMilliseconds >= HomeLayout.GrowthLength(Days + 1)) Settle();
        else Render();
    }

    private void Settle()
    {
        if (_growth is null) return;
        _growth = null;
        CompositionTarget.Rendering -= OnFrame;
        Render();
    }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var size = new Windows.Foundation.Size(double.IsFinite(availableSize.Width) ? availableSize.Width : 0, HomeLayout.ChartHeight);
        base.MeasureOverride(size);
        return size;
    }

    private double Step => HomeLayout.BarStep(ActualWidth, Days);

    private double Height(int day) => HomeLayout.Bar(_days[day].Words, _busiest);

    /// <summary>A day's bar as it's drawn now: its height, or while the chart moves, on its way there.</summary>
    private double Drawn(int day)
    {
        var height = Height(day);
        if (_growth is not { } growth) return height;
        var elapsed = _clock.Elapsed.TotalMilliseconds;
        if (growth.TodayFrom is not { } before) return HomeLayout.BarWidth + (height - HomeLayout.BarWidth) * HomeLayout.Grown(elapsed, day);
        if (day != Days - 1) return height;
        var from = HomeLayout.Bar(before, _busiest);
        return from + (height - from) * HomeLayout.Grown(elapsed, 0);
    }

    private void Render()
    {
        // Out of the window there's nothing to draw into (see ActivityHeatmap).
        if (XamlRoot is null) return;
        Hover(null);
        _bars.Children.Clear();
        if (ActualWidth <= 0) return;
        const double middle = HomeLayout.ChartHeight / 2;
        // Two shapes, not thirty (ShapeRun): the days with words and those without.
        void Draw(bool spoken, Brush fill)
        {
            var bars = Enumerable.Range(0, Days).Where(day => _days[day].Words > 0 == spoken)
                .Select(day => (At: day, Height: Drawn(day)))
                .Select(day => new Windows.Foundation.Rect(day.At * Step, middle - day.Height / 2, HomeLayout.BarWidth, day.Height));
            if (ShapeRun.Rounded(bars, HomeLayout.BarWidth / 2, fill) is { } shape) _bars.Children.Add(shape);
        }
        Draw(false, ActivityHeatmap.Faded(Ui.Primary, 0.09));
        Draw(true, Brand.HighContrast ? ActivityHeatmap.Shade(4, Brand.ThemeOf(this), true) : Brand.VoiceFillBrush);
        var caret = new Microsoft.UI.Xaml.Shapes.Rectangle
        {
            Width = HomeLayout.CaretWidth, Height = HomeLayout.CaretHeight, RadiusX = HomeLayout.CaretWidth / 2, RadiusY = HomeLayout.CaretWidth / 2,
            Fill = Brand.HighContrast ? Ui.Primary : Brand.CaretBrush, IsHitTestVisible = false,
            Opacity = _growth is { TodayFrom: null } ? HomeLayout.Grown(_clock.Elapsed.TotalMilliseconds, Days) : 1,
        };
        // On whole pixels: it's a line, and a blurred one reads as grey.
        Canvas.SetLeft(caret, Math.Floor(ActualWidth - HomeLayout.CaretWidth));
        Canvas.SetTop(caret, middle - HomeLayout.CaretHeight / 2);
        _bars.Children.Add(caret);
    }

    /// <summary>The day whose bar is nearest to <paramref name="x"/>; null past the last one's.</summary>
    private int? DayAt(double x)
    {
        if (Step <= 0) return null;
        var day = (int)Math.Round((x - HomeLayout.BarWidth / 2) / Step);
        return day is >= 0 and < Days ? day : null;
    }

    private void Hover(int? at)
    {
        if (at == _hovered) return;
        _hovered = at;
        if (at is not { } day)
        {
            _bubble.Hide();
            return;
        }
        var (date, words, dictations) = _days[day];
        const double middle = HomeLayout.ChartHeight / 2;
        _bubble.Show(ActivityHeatmap.Tooltip(date, words, dictations), day * Step + HomeLayout.BarWidth / 2,
                     middle - Height(day) / 2, middle + Height(day) / 2, below: false);
    }

    /// <summary>One element for Narrator, a picture named by the summary.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(VoiceChart owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override IList<AutomationPeer> GetChildrenCore() => new List<AutomationPeer>();

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => nameof(VoiceChart);
    }
}

/// <summary>
/// What a day of the band's chart says under the pointer, in a bubble at it right away: a tooltip takes a second, and is easy
/// to miss on a bar or a square this small. It lies over the chart and takes no pointer.
/// </summary>
internal sealed class DayBubble : Canvas
{
    private const double Gap = 6;
    private Border? _bubble;
    private TextBlock? _text;

    public DayBubble() => IsHitTestVisible = false;

    /// <summary>At the middle <paramref name="x"/> of the day's mark, over its <paramref name="top"/> or <paramref name="below"/> its bottom.</summary>
    public void Show(string text, double x, double top, double bottom, bool below)
    {
        if (_bubble is null || _text is null)
        {
            _text = Ui.Text("", TextRole.Caption);
            _text.FontWeight = Microsoft.UI.Text.FontWeights.Medium;
            _bubble = new Border
            {
                Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
                CornerRadius = new CornerRadius(Radius.Overlay),
                BorderThickness = new Thickness(1),
                Child = _text,
            };
            Children.Add(_bubble);
        }
        _bubble.Background = Palette.Resource<Brush>("AcrylicInAppFillColorDefaultBrush", Palette.Theme("CardBackgroundFillColorDefaultBrush"));
        _bubble.BorderBrush = Palette.Resource<Brush>("SurfaceStrokeColorFlyoutBrush", Palette.Theme("CardStrokeColorDefaultBrush"));
        _text.Text = text;
        _bubble.Visibility = Visibility.Visible;
        _bubble.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = _bubble.DesiredSize;
        SetLeft(_bubble, Math.Clamp(x - size.Width / 2, 0, Math.Max(0, ActualWidth - size.Width)));
        SetTop(_bubble, below ? bottom + Gap : top - size.Height - Gap);
    }

    public void Hide()
    {
        if (_bubble != null) _bubble.Visibility = Visibility.Collapsed;
    }
}

/// <summary>
/// Home's modes: every one that can run, its icon, its name and its keys under it, open on the page in equal columns; a click
/// opens the mode's page. As many across as keep every name and key whole on its line; more modes than that stand in rows of
/// nearly the same length (six in two threes, seven in four and three), so none is out of sight. As macOS' <c>ModeStrip</c>.
/// </summary>
internal sealed class ModeStrip : UserControl
{
    /// <param name="Title">The mode's name, which a landing finds it by.</param>
    /// <param name="Keys">Its keys, "Off", or what it asks for.</param>
    /// <param name="Whole">All there is to say of it (the keys with the language they translate into): its tooltip.</param>
    /// <param name="IsOwn">The speaker's own: its name may be cut, the app's may not.</param>
    public sealed record Cell(string Title, string Glyph, string Keys, string Whole, Action Open, bool IsOff = false, bool IsOwn = false);

    /// <summary>The longest name of the speaker's own that widens the cells; a longer one is cut, its whole in the tooltip.</summary>
    private const double OwnNameMost = 128;
    private readonly Dictionary<string, Button> _buttons = [];

    public ModeStrip(IReadOnlyList<Cell> cells)
    {
        IsTabStop = false;
        var name = Ui.Text("", TextRole.Body);
        var keys = Ui.Text("", TextRole.Caption);
        double Needs(Cell cell)
        {
            var title = TextFit.Width(name, cell.Title);
            return Math.Max(cell.IsOwn ? Math.Min(OwnNameMost, title) : title, TextFit.Width(keys, cell.Keys));
        }
        // With a pixel or two for rounding.
        var widest = Math.Ceiling(cells.Select(Needs).DefaultIfEmpty(0).Max()) + 2;
        var strip = new StripPanel(Space.S + IconSize.Medium + Space.M + widest + Space.S)
        {
            // The cells' hover reaches past the page's edge, where the first icon stands.
            Margin = new Thickness(-Space.S, 0, -Space.S, 0),
        };
        foreach (var cell in cells)
        {
            var button = Make(cell);
            _buttons.TryAdd(cell.Title, button);
            strip.Add(button);
        }
        AutomationProperties.SetName(this, HomeModes.SectionTitle);
        AutomationProperties.SetLandmarkType(this, AutomationLandmarkType.Navigation);
        Content = strip;
    }

    /// <summary>The cell of the mode named <paramref name="title"/>, for a landing on it.</summary>
    public Button? Named(string title) => _buttons.GetValueOrDefault(title);

    private static Button Make(Cell cell)
    {
        var icon = Ui.Icon(cell.Glyph, IconSize.Medium, Ui.Secondary);
        icon.VerticalAlignment = VerticalAlignment.Center;
        // One that's off stands back; its state is in words under its name.
        var name = Ui.Text(cell.Title, TextRole.Body, cell.IsOff ? Ui.Secondary : Sheet.PrimaryBrush);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        if (cell.IsOwn) TrimAudit.Expected(name);
        var keys = Ui.Text(cell.Keys, TextRole.Caption, Ui.Secondary);
        keys.TextTrimming = TextTrimming.CharacterEllipsis;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, keys } };
        Grid.SetColumn(words, 1);
        var button = new Button
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new Grid
            {
                ColumnSpacing = Space.M,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                },
                Children = { icon, words },
            },
        };
        AutomationProperties.SetName(button, cell.Title);
        AutomationProperties.SetFullDescription(button, cell.IsOff ? cell.Keys : cell.Whole);
        ToolTipService.SetToolTip(button, cell.Whole);
        button.Click += (_, _) => cell.Open();
        return button;
    }

    /// <summary>The cells in their rows, with no card and no lines; the columns hold them together.</summary>
    private sealed class StripPanel(double leastCell) : Panel
    {
        private const double RowHeight = 48;
        private readonly List<Button> _cells = [];
        private int _columns = 1;

        public void Add(Button cell)
        {
            _cells.Add(cell);
            Children.Add(cell);
        }

        protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
        {
            var width = double.IsFinite(availableSize.Width) ? availableSize.Width : leastCell * _cells.Count;
            _columns = HomeLayout.Strip(width, _cells.Count, leastCell).PerRow;
            foreach (var cell in _cells) cell.Measure(new Windows.Foundation.Size(width / _columns, RowHeight));
            return new Windows.Foundation.Size(width, RowHeight * ((_cells.Count + _columns - 1) / _columns));
        }

        protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
        {
            var width = finalSize.Width / _columns;
            for (var i = 0; i < _cells.Count; i++)
            {
                var column = i % _columns;
                var left = Math.Round(column * width);
                _cells[i].Arrange(new Windows.Foundation.Rect(left, i / _columns * RowHeight, Math.Round((column + 1) * width) - left, RowHeight));
            }
            return finalSize;
        }
    }
}

/// <summary>
/// Many small shapes of one colour as one element: the chart's squares and bars were a Border or a Rectangle
/// each, with a brush of its own, and made most of what Home allocated as it opened (4.0).
/// </summary>
internal static class ShapeRun
{
    /// <summary>The rectangles, their corners rounded by <paramref name="radius"/>, filled with <paramref name="fill"/>; null for none.</summary>
    public static Microsoft.UI.Xaml.Shapes.Path? Rounded(IEnumerable<Windows.Foundation.Rect> shapes, double radius, Brush fill)
    {
        var data = new StringBuilder();
        foreach (var shape in shapes)
        {
            var r = Math.Min(radius, Math.Min(shape.Width, shape.Height) / 2);
            var (across, down) = (shape.Width - 2 * r, shape.Height - 2 * r);
            data.Append(CultureInfo.InvariantCulture,
                        $"M{shape.X + r:0.###},{shape.Y:0.###}h{across:0.###}a{r:0.###},{r:0.###} 0 0 1 {r:0.###},{r:0.###}v{down:0.###}a{r:0.###},{r:0.###} 0 0 1 -{r:0.###},{r:0.###}h-{across:0.###}a{r:0.###},{r:0.###} 0 0 1 -{r:0.###},-{r:0.###}v-{down:0.###}a{r:0.###},{r:0.###} 0 0 1 {r:0.###},-{r:0.###}z");
        }
        if (data.Length == 0) return null;
        var path = (Microsoft.UI.Xaml.Shapes.Path)Microsoft.UI.Xaml.Markup.XamlReader.Load(
            $"<Path xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Data=\"{data}\"/>");
        path.Fill = fill;
        path.IsHitTestVisible = false;
        return path;
    }
}
