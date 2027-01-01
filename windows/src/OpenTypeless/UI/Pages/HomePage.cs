using System.Globalization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Input;
using OpenTypeless.Native;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole, icons an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

/// <summary>
/// The first page. In use it's three parts: the band (<see cref="Band"/>), the one card, with how to dictate, the time
/// dictating saved, the last 30 days drawn as the voice they were, and four figures; <b>Recent</b>, the log of the last
/// dictations, open on the page; and <b>Modes</b>, each with the key that starts it. At the size the window opens at all of it
/// is in sight. Before the first dictation the band holds the setup checklist instead of figures, and a box to try the key
/// in, how the key works and the modes follow.
/// </summary>
public sealed class HomePage : PageBase
{
    private readonly SettingsWindow _window;
    /// <summary>
    /// The dictation session, whose state the Try-it card's mark shows (amber while recording, the crimson caret while
    /// processing). Without one the mark stays at rest.
    /// </summary>
    private readonly SessionController? _controller;
    /// <summary>Where the Try-it card's mark is drawn, redrawn when the session's state changes.</summary>
    private Border? _tryMark;
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly UsageStore _usage = UsageStore.Shared;
    private readonly PriceStore _prices = PriceStore.Shared;
    private readonly HistoryStore _history = HistoryStore.Shared;
    /// <summary>The setup issues last drawn, so a change of settings that isn't one of them doesn't redraw the page.</summary>
    private string _issuesShown = "";
    /// <summary>
    /// Whether the page opened before the first dictation. The box to try the key in then stays while the page is up,
    /// so the words of a first dictation into it stay in sight as the figures appear under it.
    /// </summary>
    private readonly bool _openedEmpty;
    /// <summary>
    /// The box to try the key in, one for the page's life, and the card holding it. A redraw (a dictation changes the
    /// history and the usage before its text is pasted) keeps the card where it is in the page, so the box keeps its
    /// text, caret and keyboard focus and the words land in it. What's in it is kept nowhere else.
    /// </summary>
    private TextBox? _tryBox;
    private Border? _tryCard;
    /// <summary>Where the caret was when the box had to leave the page while focused (a theme change), to give back.</summary>
    private (int Start, int Length)? _restoreFocus;
    /// <summary>Whether the box has had its one chance to take the keyboard focus, as the page first appears.</summary>
    private bool _offeredFocus;
    /// <summary>
    /// Gathers the usage, price and history changes of one burst (a dictation raises several within a second) into one
    /// look at what Home shows (WO-20): 250 ms after the last of them.
    /// </summary>
    private readonly DispatcherQueueTimer _renderDelay;
    /// <summary>What Home drew last (<see cref="RenderKey"/>): a change that leaves it the same redraws nothing.</summary>
    private (string Recent, string Others)? _shownKey;
    /// <summary>A change came while the window was minimised: looked at again when it's back on screen.</summary>
    private bool _stale;
    /// <summary>Recent as drawn, to replace alone when only it changed; null when there's none.</summary>
    private StackPanel? _recent;
    /// <summary>The modes as drawn, their heading over the strip, drawn again in their place when a mode or a key changes.</summary>
    private StackPanel? _modes;
    private ModeStrip? _strip;
    /// <summary>What the strip shows, so a change of settings that isn't of a mode leaves it alone.</summary>
    private string _stripShown = "";

    /// <summary>
    /// Home's frame: the sheets' own column and margins, so its cards start and end where every other page's do (4.0).
    /// </summary>
    internal const double FrameWidth = SheetFrameWidth;
    /// <summary>What the band is laid out for before the page has a width.</summary>
    internal const double NarrowWidth = 760;
    /// <summary>The line over the band's figures, as tall as its button.</summary>
    private const double KeyLineHeight = 28;
    /// <summary>The stage band's least height.</summary>
    private const double StageMinHeight = 172;
    /// <summary>The first-run checklist's column in the stage band.</summary>
    private const double ChecklistWidth = 300;
    /// <summary>The first-run intro's line beside the checklist: it wraps at this width.</summary>
    private const double IntroLineWidth = 300;

    public HomePage(SettingsWindow window, SessionController? controller = null) : base(SettingsPage.Home, maxWidth: FrameWidth, showsTitle: false)
    {
        _window = window;
        _controller = controller;
        _openedEmpty = _usage.Ledger.IsEmpty;
        _renderDelay = OwnedTimer.Create(DispatcherQueue.GetForCurrentThread(), this, static (page, _) => page.RenderIfChanged());
        _renderDelay.Interval = TimeSpan.FromMilliseconds(250);
        _renderDelay.IsRepeating = false;
        _window.WindowChanged += OnWindowChanged;
        _usage.Changed += OnChanged;
        _prices.Changed += OnChanged;
        _history.Changed += OnChanged;
        _settings.PropertyChanged += OnSettingsChanged;
        if (_controller != null) _controller.StateChanged += OnSessionChanged;
        // The Brand brushes are the theme's: drawn again when it changes, the Try-it card too (its box moves across).
        ActualThemeChanged += (_, _) =>
        {
            _tryCard = null;
            Render();
        };
        Render();
        _prices.RefreshIfStale(TimeSpan.FromHours(1));
    }

    protected override void OnClosed()
    {
        _renderDelay.Stop();
        _window.WindowChanged -= OnWindowChanged;
        _usage.Changed -= OnChanged;
        _prices.Changed -= OnChanged;
        _history.Changed -= OnChanged;
        _settings.PropertyChanged -= OnSettingsChanged;
        if (_controller != null) _controller.StateChanged -= OnSessionChanged;
    }

    /// <summary>The usage, the prices or the history changed (from any thread): looked at once the burst is over.</summary>
    private void OnChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        _renderDelay.Stop();
        _renderDelay.Start();
    });

    /// <summary>
    /// Whether anyone can see Home: hidden, the window has taken the page out already (<see cref="OnClosed"/>); minimised,
    /// a redraw would be for nobody.
    /// </summary>
    private bool WindowShowing =>
        _window.IsVisible
        && _window.AppWindow.Presenter is not Microsoft.UI.Windowing.OverlappedPresenter
        {
            State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized,
        };

    /// <summary>Back from minimised: what changed meanwhile is drawn now, once.</summary>
    private void OnWindowChanged(Microsoft.UI.Windowing.AppWindowChangedEventArgs args)
    {
        if (_stale && WindowShowing) RenderIfChanged();
    }

    /// <summary>
    /// Draws what changed since the last render, and nothing when nothing Home shows did (most of a dictation's history
    /// changes: its record being created, recording and processing). When only the Recent list changed (a transcript
    /// saved while it's cleaned up), that part alone is replaced; anything else is drawn anew, the Try-it card kept.
    /// </summary>
    private void RenderIfChanged()
    {
        if (!WindowShowing)
        {
            _stale = true;
            return;
        }
        _stale = false;
        var key = RenderKey();
        if (_shownKey is not { } shown || key == shown) return;
        if (key.Others == shown.Others && ReplaceRecent())
        {
            _shownKey = key;
            return;
        }
        Render();
    }

    /// <summary>
    /// Recent drawn anew in its place. False, drawing nothing, when there was none: the page is then drawn whole.
    /// </summary>
    private bool ReplaceRecent()
    {
        if (_recent is not { } old || Body.Children.IndexOf(old) is not (>= 0 and var index)) return false;
        Body.Children[index] = _recent = Recent();
        return true;
    }

    /// <summary>
    /// What Home draws, as text: the Recent list, and the rest (the figures, the chart's days, the
    /// spend, the notices, the language and the theme) apart, so that a change of Recent alone can be drawn without the
    /// rest. Equal keys draw the same page. The strip follows the settings in place (<see cref="UpdateStrip"/>).
    /// </summary>
    private (string Recent, string Others) RenderKey()
    {
        var ledger = _usage.Ledger;
        var today = UsageStore.Today;
        var rest = new System.Text.StringBuilder();
        rest.Append(Localization.Resolved).Append('|').Append(ActualTheme).Append('|').Append(today).Append('|')
            .Append(ledger.IsEmpty).Append(_openedEmpty).Append('|').Append(IssuesKey()).Append('|')
            .Append(string.Join(",", _settings.Hotkey.KeyCaps)).Append('|').Append(_settings.TypingWordsPerMinute).Append('|');
        if (!ledger.IsEmpty)
        {
            // Every day the chart could show, and the figures with the spend and the limit.
            var days = new HashCode();
            foreach (var (day, usage) in ledger.Days)
            {
                days.Add(day);
                days.Add(usage.Words);
                days.Add(usage.Dictations);
            }
            rest.Append(ledger.Days.Count).Append(':').Append(days.ToHashCode()).Append('|')
                .Append(ledger.Today(today)).Append(ledger.Month(today)).Append(ledger.Totals())
                .Append(_settings.ActiveSpendLimit).Append('|').Append(SpendHelp()).Append('|')
                .Append(OffersMode(ledger.Totals())).Append('|');
        }
        var recent = new System.Text.StringBuilder();
        foreach (var record in _history.Records.Where(r => r.OutputText.Length > 0).Take(HomeLayout.MostEntries))
        {
            recent.Append(record.Id).Append('\u001E').Append(record.OutputText).Append('\u001E')
                .Append(record.Date.ToUnixTimeMilliseconds()).Append('\u001E').Append(record.Duration).Append('\u001E')
                .Append(ModeOf(record)).Append('\u001F');
        }
        return (recent.ToString(), rest.ToString());
    }

    /// <summary>A dictation started, or is being processed, or ended: the Try-it card's mark follows.</summary>
    private void OnSessionChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        if (_tryMark != null) _tryMark.Child = TryItMark(_controller?.State ?? SessionPhase.Idle);
    });

    /// <summary>
    /// A key entered, the engine changed, another shortcut: the headline and the setup notices follow, and the strip a mode
    /// made, renamed, turned on or off or given a key; anything else Home shows is looked at with the next burst.
    /// </summary>
    private void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => DispatcherQueue.TryEnqueue(() =>
    {
        if (IssuesKey() != _issuesShown || e.PropertyName is null or nameof(AppSettings.Hotkey))
        {
            Render();
            return;
        }
        UpdateStrip();
        _renderDelay.Stop();
        _renderDelay.Start();
    });

    private string IssuesKey() => string.Join("\n", SetupIssues.Current(_settings).Select(issue => issue.Text));

    private void Render()
    {
        _shownKey = RenderKey();
        var items = new List<UIElement>();
        Draw(items);
        // Everything but the Try-it card is drawn anew. The card stays in the page (never removed and added back), so a
        // focused box doesn't lose the focus mid-dictation; the rest goes in around it, in order.
        for (var i = Body.Children.Count - 1; i >= 0; i--)
        {
            if (_tryCard is not { } card || Body.Children[i] != card || !items.Contains(card)) Body.Children.RemoveAt(i);
        }
        var at = 0;
        foreach (var item in items)
        {
            if (at < Body.Children.Count && Body.Children[at] == item) at++;
            else Body.Children.Insert(at++, item);
        }
    }

    private void Draw(List<UIElement> body)
    {
        var ledger = _usage.Ledger;
        _recent = null;
        _issuesShown = IssuesKey();

        if (ledger.IsEmpty)
        {
            // Before the first dictation the band says how, and what still stands in the way, as a checklist; then there's
            // somewhere to try the key right here, and what it does.
            Body.Spacing = Space.L;
            body.Add(StageBand(FirstRunStage()));
            body.Add(TryItCard());
            body.Add(DictationTips.Make(columns: true));
        }
        else
        {
            Body.Spacing = Sheet.PartGap;
            if (_openedEmpty) body.Add(TryItCard());
            var all = ledger.Totals();
            // The band with what has to be seen first: what still stands in the way of a dictation, each with the page that
            // fixes it, in the panel's own notice.
            var lead = new StackPanel { Spacing = Space.L };
            foreach (var (text, page) in SetupIssues.Current(_settings))
            {
                var fix = new Button { Content = L("设置", "Fix") };
                fix.Click += (_, _) => Fix(page);
                lead.Children.Add(WarningNotice.Make(Glyphs.Warning, text, fix));
            }
            lead.Children.Add(StageBand(Band(ledger, all)));
            if (all.Unpriced > 0)
            {
                var button = new Button { Content = L("设置价格", "Set prices") };
                button.Click += (_, _) => _window.Navigate(SettingsPage.AI);
                lead.Children.Add(new NoticeBar(Glyphs.Warning, Tint.Orange,
                    L($"有 {all.Unpriced} 次请求的模型没有价格，没有计入花费。", $"{all.Unpriced} requests used a model with no price, so they aren't in the spend."),
                    button));
            }
            body.Add(lead);
            body.Add(_recent = Recent());
            // WO-210: once, to someone who dictates and has no mode of their own.
            if (OffersMode(all)) body.Add(TeachRow());
        }

        body.Add(_modes = Modes());
    }

    /// <summary>Straight to the setting that fixes an issue (WO-22): the permission's row, the provider's card, the model's row.</summary>
    private void Fix(SettingsPage page)
    {
        if (SetupIssues.Anchor(_settings, page) is { } anchor) _window.Land(anchor);
        else _window.Navigate(page);
    }

    // MARK: Stage band

    /// <summary>
    /// Home's one card, at least <see cref="StageMinHeight"/> tall, with the stage's ground (<see cref="StageWash"/>, inside the
    /// card's 1 px border).
    /// </summary>
    private Border StageBand(UIElement content) => HomeCard(new Grid
    {
        MinHeight = StageMinHeight,
        Children = { StageWash.Make(CardRadius - 1), new Border { Padding = new Thickness(Sheet.PanelInset), Child = content } },
    });

    /// <summary>
    /// "Hold [Fn] and speak": how to dictate, with the shortcut's keys as they are on the keyboard: in <c>title</c> with the
    /// large cap before the first dictation, and in use a quiet line over the figures, where the time saved leads. The
    /// hands-free and Esc hint is its tooltip and Narrator's help text (WO-33). Scaled down whole when its column is narrower
    /// than the line, as macOS's minimumScaleFactor does: never clipped, never larger.
    /// </summary>
    private Viewbox HotkeyLine(bool leads)
    {
        TextBlock Word(string text)
        {
            var block = Ui.Text(text, leads ? TextRole.Title : TextRole.Headline);
            block.VerticalAlignment = VerticalAlignment.Center;
            return block;
        }
        var line = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Space.S,
            Children =
            {
                Word(L("按住", "Hold")),
                new KeyCaps { Caps = _settings.Hotkey.KeyCaps, Large = leads, VerticalAlignment = VerticalAlignment.Center },
                Word(L("说话", "and speak")),
            },
        };
        AutomationProperties.SetHeadingLevel(line, AutomationHeadingLevel.Level1);
        var hint = L("轻点一下进入免手持 · Esc 取消", "Tap once for hands-free · Esc to cancel");
        AutomationProperties.SetHelpText(line, hint);
        var fitted = new Viewbox
        {
            Child = line,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(fitted, hint);
        return fitted;
    }

    /// <summary>Open Scratchpad, as a borderless button with its glyph: the band's top-right corner.</summary>
    private static Button ScratchpadButton()
    {
        var open = new Button
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Right,
            // Pulled out by its padding at the band's end, so its text ends where the bars under it do (WO-193).
            Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
            Margin = new Thickness(0, 0, -Space.S, 0),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Space.S,
                Children = { Ui.Icon(Glyphs.Page, IconSize.Medium, Ui.Secondary), Ui.Text(L("打开草稿本", "Open Scratchpad"), TextRole.Body, Ui.Secondary) },
            },
        };
        AutomationProperties.SetName(open, L("打开草稿本", "Open Scratchpad"));
        open.Click += (_, _) => ScratchpadWindow.Open();
        return open;
    }

    /// <summary>
    /// The band in use. Everything in it stands on four columns: how to dictate across the top with Open Scratchpad at its
    /// end; the time saved in the first column, level with the chart's middle, and the chart over the other three
    /// (<see cref="BandChart"/>); then, under a hairline, a figure to a column. Narrower than <see cref="HomeLayout.AbreastFrom"/>
    /// the figures stand two and two and the time saved keeps its own width, and under <see cref="HomeLayout.ChartBesideFrom"/>
    /// the chart stands under it.
    /// </summary>
    private Grid Band(UsageLedger ledger, UsageTotals all)
    {
        var head = new Grid
        {
            Height = KeyLineHeight,
            ColumnSpacing = Space.M,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        var scratchpad = ScratchpadButton();
        scratchpad.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(scratchpad, 1);
        head.Children.Add(HotkeyLine(leads: false));
        head.Children.Add(scratchpad);

        var saved = TimeSaved(all);
        var chart = new BandChart(ledger, _settings);
        // The time saved's own width isn't one of the four columns on a narrow page, so the two have a grid of their own.
        var savedColumn = new ColumnDefinition();
        var lead = new Grid
        {
            ColumnDefinitions = { savedColumn, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
            RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } },
            Margin = new Thickness(0, Space.L, 0, 0),
            Children = { saved, chart },
        };
        // The bars stand 6 in from the chart's own edges, so it's as far to the rule as to the words over them.
        var rule = new Microsoft.UI.Xaml.Shapes.Rectangle { Height = 1, Fill = Sheet.HairlineBrush, Margin = new Thickness(0, Space.S, 0, Space.M) };
        var figures = Figures(ledger, all);

        var grid = new Grid { ColumnSpacing = HomeLayout.FigureGap, Children = { head, lead, rule } };
        foreach (var figure in figures) grid.Children.Add(figure);
        for (var i = 0; i < figures.Length; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < 5; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        static void Put(FrameworkElement element, int row, int column, int span)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            Grid.SetColumnSpan(element, span);
        }
        Put(head, 0, 0, 4);
        Put(lead, 1, 0, 4);
        Put(rule, 2, 0, 4);
        bool? shown = null;
        void Lay(double width)
        {
            if (width <= 0) return;
            var page = width + 2 * Sheet.PanelInset;
            var column = HomeLayout.SavedColumn(page, Sheet.PanelInset);
            var beside = column > 0;
            savedColumn.Width = new GridLength(column);
            lead.ColumnSpacing = beside ? HomeLayout.FigureGap : 0;
            Put(saved, 0, 0, beside ? 1 : 2);
            Put(chart, beside ? 0 : 1, beside ? 1 : 0, beside ? 1 : 2);
            chart.Margin = new Thickness(0, beside ? 0 : Space.M, 0, 0);
            var abreast = HomeLayout.IsAbreast(page);
            if (shown == abreast) return;
            shown = abreast;
            for (var i = 0; i < figures.Length; i++)
            {
                if (abreast) Put(figures[i], 3, i, 1);
                else Put(figures[i], 3 + i / 2, i % 2 * 2, 2);
                // The spend is a button whose ground reaches past its text: its own margin is kept in that.
                var top = !abreast && i >= 2 ? Space.L : 0;
                figures[i].Margin = figures[i] is Button ? new Thickness(-Space.S, top - Space.XS, -Space.S, -Space.XS) : new Thickness(0, top, 0, 0);
            }
        }
        Lay(Body.ActualWidth > 0 ? Body.ActualWidth - 2 * Sheet.PanelInset : NarrowWidth);
        grid.SizeChanged += (_, e) => Lay(e.NewSize.Width);
        return grid;
    }

    /// <summary>"Time saved" with its "?" over the hero figure, scaled down whole where its column is narrower than it.</summary>
    private StackPanel TimeSaved(UsageTotals all)
    {
        var wpm = _settings.TypingWordsPerMinute;
        var words = UsageFormat.Count(all.Words);
        var typing = UsageFormat.Duration(all.TypingSeconds(wpm));
        // The rule (WO-30): typing the words at this speed, less the whole time the dictations took, speaking and then
        // waiting for the text. The figure alone (WO-33): how it is counted is the "?"'s to say.
        var help = all.Words == 0 ? null : L(
            $"按每分钟 {wpm} 字打出这 {words} 个字要 {typing}，节省的时间要减去听写花掉的全部时间：说话，再加上等文字出来。打字速度可以在「通用」里修改。",
            $"Typing these {words} words at {wpm} wpm would take {typing}; time saved takes away the whole time dictating took, speaking and then waiting for the text. Change the typing speed under General.");
        var title = new TitleLine(Ui.Text(L("节省的时间", "Time saved"), TextRole.Caption, foreground: Ui.Secondary)) { Help = help };
        var value = new Viewbox
        {
            Child = FigureRuns.Text(UsageFormat.Duration(all.SavedSeconds(wpm)), TextRole.Hero),
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, value } };
    }

    /// <summary>
    /// The band before the first dictation: the hotkey line in Title, what happens when you let go (wrapping at 300),
    /// Open Scratchpad; the setup checklist on the right, 300 wide, wherever the intro fits beside it (macOS:
    /// <c>ViewThatFits</c>), and under it otherwise, the line then full width.
    /// </summary>
    private Grid FirstRunStage()
    {
        var line = Ui.Text(UiLines.FirstRunLine, TextRole.Body, foreground: Ui.Secondary, wrap: true);
        line.HorizontalAlignment = HorizontalAlignment.Left;
        var scratchpad = ScratchpadButton();
        scratchpad.HorizontalAlignment = HorizontalAlignment.Left;
        // Its glyph, not its padding, at the edge of the texts over and under it (WO-193).
        scratchpad.Margin = new Thickness(-Space.S, Space.XS, 0, 0);
        var intro = new StackPanel { Spacing = Space.S, Children = { HotkeyLine(leads: true), line, scratchpad } };
        var checklist = new SetupChecklist(Checklist()) { Width = ChecklistWidth };
        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
            },
            Children = { intro, checklist },
        };
        var wide = (bool?)null;
        void Fit(double width)
        {
            if (width <= 0) return;
            // The intro as it is beside the checklist, its line wrapping at 300 (round 9b: a fixed threshold stacked
            // the checklist under the intro where macOS sets them side by side).
            line.MaxWidth = IntroLineWidth;
            intro.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            var fits = intro.DesiredSize.Width + Space.XL + ChecklistWidth <= width;
            line.MaxWidth = fits ? IntroLineWidth : double.PositiveInfinity;
            if (wide == fits) return;
            wide = fits;
            grid.ColumnSpacing = fits ? Space.XL : 0;
            grid.RowSpacing = fits ? 0 : Space.L;
            Grid.SetRow(checklist, fits ? 0 : 1);
            Grid.SetColumn(checklist, fits ? 1 : 0);
            checklist.Width = fits ? ChecklistWidth : double.NaN;
        }
        Fit(Body.ActualWidth > 0 ? Body.ActualWidth - 2 * Sheet.PanelInset : NarrowWidth);
        grid.SizeChanged += (_, e) => Fit(e.NewSize.Width);
        return grid;
    }

    /// <summary>
    /// The first-run checklist (round 9): the key and the microphone, each with its Fix or Grant… while it stands in the
    /// way and checked once it's solved; keyboard and paste, which Windows needs no permission for; the first dictation.
    /// </summary>
    private List<SetupChecklist.Item> Checklist()
    {
        var issues = SetupIssues.Current(_settings);
        SetupChecklist.Item Step(SetupStep step, SettingsPage? page, string? title = null)
        {
            Action? action = null;
            if (page is { } blocking) action = () => Fix(blocking);
            return new SetupChecklist.Item(step.ToString(), title ?? step.Title(),
                                           page is null ? SetupChecklist.StepState.Done : SetupChecklist.StepState.Blocking,
                                           step.ActionTitle(), action);
        }
        SettingsPage? keyIssue = issues.Where(i => i.Page != SettingsPage.Recording).Select(i => (SettingsPage?)i.Page).FirstOrDefault();
        // The key's step names the provider while it blocks ("No API key for OpenRouter", as 2.14.1 said).
        var keyText = issues.Where(i => i.Page != SettingsPage.Recording).Select(i => i.Text).FirstOrDefault();
        SettingsPage? microphoneIssue = issues.Where(i => i.Page == SettingsPage.Recording).Select(i => (SettingsPage?)i.Page).FirstOrDefault();
        return
        [
            Step(SetupStep.ApiKey, keyIssue, keyText),
            Step(SetupStep.Microphone, microphoneIssue),
            Step(SetupStep.Accessibility, null),
            new SetupChecklist.Item(SetupStep.FirstDictation.ToString(), SetupStep.FirstDictation.Title(),
                                    _usage.Ledger.IsEmpty ? SetupChecklist.StepState.Todo : SetupChecklist.StepState.Done),
        ];
    }

    // MARK: The figures

    /// <summary>
    /// What the dictations add up to, a column each: the words, the speed, the dictations, and the spend with its period. The
    /// time saved over them leads; these are a row of quiet facts.
    /// </summary>
    private FrameworkElement[] Figures(UsageLedger ledger, UsageTotals all)
    {
        var day = UsageStore.Today;
        var today = ledger.Today(day);
        var month = ledger.Month(day);
        static string Speed(double wpm) => UsageFormat.Count((long)Math.Round(wpm, MidpointRounding.AwayFromZero));
        // This month's speed (4.1: "1.5× your typing speed" read like a sales line).
        var speedLine = all.SpeakingWordsPerMinute is null
            ? L("说几句就能算出来", "Dictate a little to see it")
            : month.SpeakingWordsPerMinute is { } now ? L($"本月 {Speed(now)}", $"{Speed(now)} this month") : "";
        return
        [
            // The month's words; today's are the tooltip (WO-52: "today" is the dictations' line).
            Figure(L("总字数", "Words dictated"), L($"本月 {UsageFormat.Count(month.Words)}", $"{UsageFormat.Count(month.Words)} this month"),
                   UsageFormat.Count(all.Words), L($"今天 {UsageFormat.Count(today.Words)}", $"{UsageFormat.Count(today.Words)} today")),
            Figure(L("说话速度", "Speaking speed"), speedLine,
                   all.SpeakingWordsPerMinute is { } wpm ? L($"{Speed(wpm)} 字/分钟", $"{Speed(wpm)} wpm") : "—"),
            // Today's dictations; the month's are the tooltip.
            Figure(L("听写次数", "Dictations"), L($"今天 {UsageFormat.Count(today.Dictations)}", $"{UsageFormat.Count(today.Dictations)} today"),
                   UsageFormat.Count(all.Dictations), L($"本月 {UsageFormat.Count(month.Dictations)}", $"{UsageFormat.Count(month.Dictations)} this month")),
            Spend(today, month, all),
        ];
    }

    private static StackPanel Figure(string title, string line, string value, string help = "")
    {
        var figure = FigureColumn(Ui.Text(title, TextRole.Caption, Ui.Secondary, wrap: true), value, line);
        // So that all of the column counts for the tooltip, not only its text.
        figure.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        if (help.Length > 0) ToolTipService.SetToolTip(figure, help);
        return figure;
    }

    /// <summary>A figure: what it counts, the figure, its unit small beside it, and a line under it.</summary>
    private static StackPanel FigureColumn(FrameworkElement title, string value, string? line)
    {
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Children = { title, FigureRuns.Text(value, TextRole.Title2) } };
        if (!string.IsNullOrEmpty(line)) column.Children.Add(Ui.Text(line, TextRole.Caption, Ui.Secondary, wrap: true));
        return column;
    }

    /// <summary>
    /// The spend's figure, all of it the button that opens the rest: "Spend", its period with a small "⌄", the month's split
    /// between speech and clean-up or, while one is set, the limit's bar, and the month's amount.
    /// </summary>
    private Button Spend(UsageTotals today, UsageTotals month, UsageTotals all)
    {
        var limit = _settings.ActiveSpendLimit;
        var value = UsageFormat.Spend(month.Cost);
        var title = Ui.Text(L("花费", "Spend"), TextRole.Caption, Ui.Secondary);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var period = Ui.Text(L("本月", "This month"), TextRole.Caption, Ui.Secondary);
        period.VerticalAlignment = VerticalAlignment.Center;
        var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Small, Ui.Secondary);
        chevron.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        chevron.RenderTransform = new RotateTransform { Angle = 90 };
        chevron.VerticalAlignment = VerticalAlignment.Center;
        var name = TextRow.Before(title, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { period, chevron } }, Space.S);
        var split = limit is null && month.Cost > 0 ? SplitText(month) : null;
        var content = FigureColumn(name, value, null);
        if (split != null) content.Children.Add(OneLine(split));
        if (limit is { } cap) content.Children.Add(LimitBar(month.Cost, cap, new Thickness(0, Space.XS, 0, 0)));
        var spend = new Button
        {
            Content = content,
            // Its hover reaches a little past the text, which stands on the band's columns (Band gives it back as a margin).
            Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        spend.Click += (_, _) =>
        {
            // Made on the click: it isn't opened with most visits of the page.
            var details = new Flyout { Content = SpendDetails(today, month, all, limit), Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Bottom };
            details.ShowAt(spend);
        };
        AutomationProperties.SetName(spend, $"{L("花费", "Spend")}, {L("本月", "This month")} {value}");
        if (split != null)
        {
            AutomationProperties.SetFullDescription(spend, split);
            ToolTipService.SetToolTip(spend, split);
        }
        return spend;
    }

    /// <summary>
    /// What the month's spend went to, always on one line, as the other figures' lines are: where its column has no room for
    /// both parts ("Speech $0.19 · Clean-up $0.10") it's the first. The tooltip, Narrator and what a click opens have both.
    /// </summary>
    private static Grid OneLine(string split)
    {
        var text = Ui.Text(split, TextRole.Caption, Ui.Secondary);
        // A grid, so that the width to fit is the column's and not the text's own.
        var line = new Grid { Children = { text } };
        var whole = TextFit.Width(text, split);
        line.SizeChanged += (_, e) => text.Text = whole <= e.NewSize.Width ? split : split.Split(" · ")[0];
        return line;
    }

    /// <summary>
    /// The rest of the spend, which a click on its figure opens: today, this month with its split and the limit's bar, all
    /// time, how it is counted with the price list's date, and the requests that had no price.
    /// </summary>
    private StackPanel SpendDetails(UsageTotals today, UsageTotals month, UsageTotals all, double? limit)
    {
        var heading = Ui.Text(L("花费", "Spend"), TextRole.Headline);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        var summary = SpendSummary(today, month, all, limit);
        summary.Padding = new Thickness(0);
        var panel = new StackPanel
        {
            Width = SpendDetailsWidth,
            Spacing = Space.S,
            Children = { heading, summary, Ui.Text(SpendHelp(), TextRole.Caption, foreground: Ui.Secondary, wrap: true) },
        };
        if (all.Unpriced > 0)
        {
            var note = Ui.Text(L($"有 {all.Unpriced} 次请求的模型没有价格，没有计入花费。", $"{all.Unpriced} requests used a model with no price, so they aren't in the spend."),
                               TextRole.Caption, foreground: Ui.Secondary, wrap: true);
            var button = new Button { Content = L("设置价格", "Set prices"), VerticalAlignment = VerticalAlignment.Center };
            button.Click += (_, _) => _window.Navigate(SettingsPage.AI);
            Grid.SetColumn(button, 1);
            var row = new Grid
            {
                ColumnSpacing = Space.S,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                    new ColumnDefinition { Width = GridLength.Auto },
                },
                Children = { note, button },
            };
            panel.Children.Add(row);
        }
        return panel;
    }

    private const double SpendDetailsWidth = 300;

    // MARK: Modes

    /// <summary>
    /// The modes, open on the page (<see cref="ModeStrip"/>): the four built in, then each of the speaker's own that's on
    /// (WO-125), every one with the key that starts it. A click opens the mode in Modes, whose way back comes back here
    /// (WO-194); the switches are there, at the mode's name.
    /// </summary>
    private StackPanel Modes()
    {
        var cells = ModeCells();
        _stripShown = StripKey(cells);
        _strip = new ModeStrip(cells);
        return new StackPanel
        {
            Children = { new PartHeading(HomeModes.SectionTitle, L("全部模式", "All modes"), () => _window.Navigate(SettingsPage.Modes)), _strip },
        };
    }

    private List<ModeStrip.Cell> ModeCells()
    {
        Action Opens(string pane, string title) => () =>
        {
            if (SettingsAnchor.Pane("modes/" + pane, _settings) is { } anchor)
                _window.Land(anchor, returningTo: new SettingsAnchor(SettingsPage.Home, HomeModes.SectionTitle, title));
        };
        var cells = new List<ModeStrip.Cell>();
        foreach (var (mode, pane) in new[] { (HomeMode.Dictate, "dictate"), (HomeMode.Ask, "ask"), (HomeMode.EditSelection, "edit"), (HomeMode.Translate, "translate") })
        {
            var keys = ModeKeys(mode);
            var off = mode is HomeMode.EditSelection or HomeMode.Translate && !ModeOn(mode, _settings);
            // The target named in the app's language and kept whole, as the panel and Modes name it (WO-111).
            var whole = mode == HomeMode.Translate && _settings.TranslationTarget is { } target
                ? TypelessCore.TranslationTarget.ChordCaption(keys, target.LocalizedName()) : keys;
            cells.Add(new ModeStrip.Cell(mode.Title(), mode.Glyph(), keys, mode.Title() + " · " + whole, Opens(pane, mode.Title()), off));
        }
        foreach (var mode in _settings.CustomModes.Where(m => m.IsOn))
        {
            var action = _settings.SlotOf(mode.Id) is { } slot ? ShortcutActions.CustomMode(slot) : null;
            var keys = action is { } bound && _settings.Shortcut(bound) is { } key ? key.DisplayName : HomeModes.SetAKey;
            cells.Add(new ModeStrip.Cell(mode.Name, ModeIcons.Of(mode).Glyph(), keys, mode.Name + " · " + keys, Opens(mode.Id, mode.Name), IsOwn: true));
        }
        return cells;
    }

    private static string StripKey(List<ModeStrip.Cell> cells) =>
        string.Join("\u001F", cells.Select(cell => cell.Title + "\u001E" + cell.Glyph + "\u001E" + cell.Whole));

    /// <summary>The modes drawn again in their place when one or its key changed, here or on the mode's page.</summary>
    private void UpdateStrip()
    {
        if (_modes is not { } old || StripKey(ModeCells()) == _stripShown) return;
        if (Body.Children.IndexOf(old) is >= 0 and var index) Body.Children[index] = _modes = Modes();
    }

    /// <summary>
    /// Settings search's "Modes › Ask" (WO-98), and the way back from a mode's page: its cell of the strip comes into view
    /// and takes the focus, as a landed row does.
    /// </summary>
    protected override bool LandOnOwn(SettingsAnchor anchor, double? offset)
    {
        if (anchor is not { Section: var section, Row: { } row } || section != HomeModes.SectionTitle) return false;
        if (_strip?.Named(row) is not { } cell) return false;
        UpdateLayout();
        if (!UISnapshots.Active) cell.Focus(FocusState.Programmatic);
        if (offset is null) Centre(cell);
        return true;
    }

    /// <summary>
    /// The menu-bar panel's modes (WO-106): the modes in their order, less Dictate (the key itself, said at the panel's
    /// head). The panel adds Clean-up
    /// after them, a quick switch of its strength. As macOS' <c>HomeMode.panel</c>.
    /// </summary>
    internal static readonly HomeMode[] PanelModes = HomeModes.All.Where(m => m is not HomeMode.Dictate).ToArray();

    /// <summary>The setting a mode's switch is: the same property its row sets. The panel's (WO-106).</summary>
    internal static bool ModeOn(HomeMode mode, AppSettings settings) => mode switch
    {
        HomeMode.Translate => settings.TranslationEnabled,
        HomeMode.EditSelection => settings.CommandModeEnabled,
        _ => settings.LivePreview,
    };

    internal static void SetMode(HomeMode mode, bool on, AppSettings settings)
    {
        if (ModeOn(mode, settings) == on) return;
        switch (mode)
        {
            case HomeMode.Translate: settings.TranslationEnabled = on; break;
            case HomeMode.EditSelection: settings.CommandModeEnabled = on; break;
            default: settings.LivePreview = on; break;
        }
    }

    /// <summary>The key that starts a mode, as it's shown under its name; what it needs where it has none; "Off".</summary>
    private string ModeKeys(HomeMode mode) => mode switch
    {
        HomeMode.Dictate => _settings.Hotkey.DisplayName,
        HomeMode.Ask => _settings.Shortcut(ShortcutAction.Ask)?.DisplayName ?? HomeModes.SetAKey,
        _ when !ModeOn(mode, _settings) => L("关", "Off"),
        HomeMode.Translate => _settings.Hotkey.DisplayName + " + " + _settings.TranslationChord.KeyCap(),
        _ => _settings.Hotkey.DisplayName + " + " + _settings.CommandChord.KeyCap(),
    };

    /// <summary>
    /// Before the first dictation, a box to try the key in, right on Home: click in it, hold the key and speak, and the
    /// words land here. What's typed or said in it lives only as long as the page. The page's hero until then: the
    /// onboarding's amber wash over its top, and the brand mark before its title showing what the key is doing.
    /// </summary>
    private Border TryItCard()
    {
        var hotkey = _settings.Hotkey.DisplayName;
        var hint = L($"点这里，按住 {hotkey} 说一句话", $"Click here, hold {hotkey} and say something");
        var box = _tryBox ??= TryBox();
        box.PlaceholderText = hint;
        // The same card on every redraw, so the box keeps its focus; only the hint follows a new shortcut.
        if (_tryCard != null) return _tryCard;

        _tryMark = new Border
        {
            Width = Space.XXL,
            Height = Space.XXL,
            VerticalAlignment = VerticalAlignment.Center,
            Child = TryItMark(_controller?.State ?? SessionPhase.Idle),
        };
        AutomationProperties.SetAccessibilityView(_tryMark, AccessibilityView.Raw);
        var title = Ui.Text(L("在这里试试", "Try it here"), TextRole.Headline);
        title.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        var saved = Ui.Text(L("这里的内容不会保存", "Nothing here is saved"), TextRole.Caption, foreground: Ui.Secondary);
        saved.VerticalAlignment = VerticalAlignment.Center;
        saved.TextTrimming = TextTrimming.CharacterEllipsis;
        var header = new Grid { ColumnSpacing = Space.S };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        saved.HorizontalAlignment = HorizontalAlignment.Right;
        header.Children.Add(_tryMark);
        Grid.SetColumn(title, 1);
        header.Children.Add(title);
        Grid.SetColumn(saved, 2);
        header.Children.Add(saved);

        // A new card only after a theme change: the box moves into it, out of the old one first, as an element has one
        // parent. A focus it had is given back once it's in the page again (see TryBox).
        if (box.Parent is Panel old)
        {
            if (box.FocusState != FocusState.Unfocused) _restoreFocus = (box.SelectionStart, box.SelectionLength);
            old.Children.Remove(box);
        }

        var content = new StackPanel
        {
            Spacing = Space.M,
            Padding = new Thickness(Sheet.PanelInset),
            Children = { header, box },
        };
        return _tryCard = HomeCard(new Grid { Children = { content } });
    }


    /// <summary>
    /// The brand mark (24 px) in a 32 px neutral circle, as the tray panel's status mark draws it but without its arc:
    /// ink at rest; the bars amber and breathing while a dictation is recording; the caret crimson while it's processed.
    /// With animations off nothing moves.
    /// </summary>
    private static Grid TryItMark(SessionPhase state)
    {
        var mark = new VoiceBars
        {
            TileSize = IconSize.Hero,
            BarBrush = state == SessionPhase.Recording ? Brand.VoiceFillBrush : Brand.InkBrush,
            CaretBrush = state == SessionPhase.Processing ? Brand.CaretBrush : Brand.InkBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var circle = new Grid { Width = Space.XXL, Height = Space.XXL };
        circle.Children.Add(new Border { CornerRadius = new CornerRadius(Space.XXL / 2), Background = ActivityHeatmap.Faded(Ui.Primary, 0.07) });
        circle.Children.Add(mark);
        if (state == SessionPhase.Recording) mark.Loaded += (_, _) => Breathe(mark);
        return circle;
    }

    /// <summary>The recording bars breathe (full, 55 %, full), as the tray panel's do; not with animations off.</summary>
    private static void Breathe(FrameworkElement mark)
    {
        if (Motion.Reduced) return;
        var visual = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(mark);
        var breathe = visual.Compositor.CreateScalarKeyFrameAnimation();
        breathe.InsertKeyFrame(0f, 1f);
        breathe.InsertKeyFrame(0.5f, 0.55f);
        breathe.InsertKeyFrame(1f, 1f);
        breathe.Duration = Motion.Standard * 4;
        breathe.IterationBehavior = Microsoft.UI.Composition.AnimationIterationBehavior.Forever;
        visual.StartAnimation("Opacity", breathe);
    }

    /// <summary>The reading size (15 px), from its text role. A TextBox has no line height to set, so only the size.</summary>
    private static double ReadingSize()
    {
        var sample = new TextBlock();
        Ui.Style(sample, TextRole.Reading);
        return sample.FontSize;
    }

    /// <summary>The box itself, made once for the page's life.</summary>
    private TextBox TryBox()
    {
        var box = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 120, FontSize = ReadingSize() };
        Sheet.ShapeField(box);
        // It has the focus as the page opens, and an ink edge on a field this large was the loudest thing on it: the caret
        // says it's ready.
        foreach (var (name, theme) in new[] { ("Light", ElementTheme.Light), ("Dark", ElementTheme.Dark) })
        {
            if (box.Resources.ThemeDictionaries.TryGetValue(name, out var found) && found is ResourceDictionary look)
                look["TextControlBorderBrushFocused"] = Brand.Brush(Sheet.FieldBorder, theme);
        }
        ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
        AutomationProperties.SetName(box, L("在这里试试", "Try it here"));
        // Ready to speak into as Home first appears, but only while the settings window is the one in front: focus is
        // never taken from another app. After the window has come forward (Show brings it to the front once it's built).
        // Loaded comes again when the box has moved into a new card: a focus it had then is given back, caret and all.
        box.Loaded += (_, _) => DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_restoreFocus is { } caret)
            {
                _restoreFocus = null;
                var start = Math.Min(caret.Start, box.Text.Length);
                if (box.Focus(FocusState.Programmatic)) box.Select(start, Math.Min(caret.Length, box.Text.Length - start));
                return;
            }
            if (_offeredFocus) return;
            _offeredFocus = true;
            if (Win32.GetForegroundWindow() == _window.Hwnd) box.Focus(FocusState.Programmatic);
        });
        return box;
    }

    /// <summary>Home's cards' corner radius (WO-33), the one WO-32 gives every settings card; their edge is the card's own hairline.</summary>
    internal const double CardRadius = 12;

    /// <summary>
    /// A card on Home: the card fill, radius 12 and a hairline edge (the card stroke), so the cards read as objects on the
    /// page in Light and Dark, as on macOS.
    /// </summary>
    internal static Border HomeCard(UIElement child)
    {
        var card = Card.Make(child, large: true);
        card.CornerRadius = new CornerRadius(CardRadius);
        return card;
    }

    /// <summary>
    /// The log of the last dictations, open on the page: a line each, when it was said, its start, and at the end the mode
    /// that ran or how long it took; before the first of an earlier day, that day (<see cref="HomeLayout.Log"/>). A click copies
    /// one; History has the rest.
    /// </summary>
    private StackPanel Recent()
    {
        var part = new StackPanel
        {
            Children = { new PartHeading(L("最近", "Recent"), SettingsPage.History.Title(), () => _window.Navigate(SettingsPage.History)) },
        };
        var records = _history.Records.Where(r => r.OutputText.Length > 0).Take(HomeLayout.MostEntries).ToList();
        if (records.Count == 0)
        {
            // Dictations were counted, but history keeps none: turned off, or cleared.
            var none = Ui.Text(L("还没有听写记录", "No dictations yet"), TextRole.Body, Ui.Secondary, wrap: true);
            none.Margin = new Thickness(0, Space.S, 0, Space.S);
            part.Children.Add(none);
            return part;
        }
        var today = DateTime.Today;
        var days = records.Select(record => (today - record.Date.ToLocalTime().Date).Days).ToList();
        foreach (var line in HomeLayout.Log(days))
        {
            if (!line.IsDay)
            {
                part.Children.Add(RecentRow(records[line.Index]));
                continue;
            }
            var day = Ui.Text(PopoverWindow.Stamp(records[line.Index].Date), TextRole.Caption, Ui.Secondary);
            day.VerticalAlignment = VerticalAlignment.Bottom;
            part.Children.Add(new Border { Height = HomeLayout.DayHeight, Padding = new Thickness(0, 0, 0, Space.XS), Child = day });
        }
        return part;
    }

    /// <summary>The mode that ran, for a dictation that wasn't plain: the speaker's own, or Ask, Edit selection, Translate.</summary>
    private static string? ModeOf(DictationRecord record)
    {
        if (record.IsCustom) return record.CustomModeName is { Length: > 0 } name ? name : null;
        if (record.IsAsk) return HomeMode.Ask.Title();
        if (record.IsCommand) return HomeMode.EditSelection.Title();
        return record.Translation != null ? HomeMode.Translate.Title() : null;
    }

    /// <summary>
    /// Whether the page offers "Teach a mode" (WO-210, <see cref="TeachMode"/>): never beside its notices, and in the pictures
    /// only where one shows it.
    /// </summary>
    private bool OffersMode(UsageTotals all)
    {
        var settled = UISnapshots.Active ? !UISnapshots.TeachesMode : _settings.TeachModeSettled;
        var hasNotice = all.Unpriced > 0 || SetupIssues.Current(_settings).Count > 0;
        return TeachMode.IsOffered(all.Dictations, _settings.CustomModes.Count, settled, hasNotice);
    }

    /// <summary>
    /// "Teach a mode" (WO-210): a quiet row, the whole of it opening Modes › Your
    /// modes, where the examples and a blank one wait, and ✕ at its end. Either ends the offer for good. As macOS'
    /// <c>TeachModeRow</c>.
    /// </summary>
    private Border TeachRow()
    {
        var title = L("教一个你自己的模式", "Teach a mode");
        var line = L("告诉它怎么改写你的话，比如“写成回复邮件”，再给它一个按键。",
                     "Say how to rewrite your words, such as “reply as an email”, and give it a key of its own.");
        var icon = Ui.Icon(Glyphs.Compose, IconSize.Large, Sheet.SecondaryBrush);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var words = new StackPanel
        {
            Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
            Children = { Ui.Text(title, TextRole.Headline, wrap: true), Ui.Text(line, TextRole.Caption, foreground: Ui.Secondary, wrap: true) },
        };
        Grid.SetColumn(words, 1);
        var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Small, Ui.Secondary);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(chevron, 2);
        var open = new Button
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0, Space.M, 0, Space.M),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new Grid
            {
                ColumnSpacing = Space.M,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                    new ColumnDefinition { Width = GridLength.Auto },
                },
                Children = { icon, words, chevron },
            },
        };
        AutomationProperties.SetName(open, title);
        AutomationProperties.SetFullDescription(open, line);
        open.Click += (_, _) =>
        {
            // The page has gone when the setting changes, so it isn't drawn again for nobody.
            _window.Land(new SettingsAnchor(SettingsPage.Modes, HomeModes.SectionTitle, L("你的模式", "Your modes")));
            _settings.TeachModeSettled = true;
        };
        var close = StylePage.RemoveButton(L("不再显示", "Don't show again"));
        // Its glyph, not its padding, at the row's edge.
        close.Margin = new Thickness(0, 0, -Space.S, 0);
        close.Click += (_, _) =>
        {
            _settings.TeachModeSettled = true;
            RenderIfChanged();
        };
        Grid.SetColumn(close, 1);
        var card = HomeCard(new Grid
        {
            ColumnSpacing = Space.M,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            Children = { open, close },
        });
        card.Padding = new Thickness(Sheet.PanelInset, 0, Sheet.PanelInset, 0);
        return card;
    }

    /// <summary>When it was said, in a column of its own: the longest time of any language ("上午10:50", "12:58 AM") fits.</summary>
    private const double TimeWidth = 64;
    /// <summary>The most a mode's name takes of its row; longer, it's whole in the tooltip.</summary>
    private const double EndMost = 160;

    private Button RecentRow(DictationRecord record)
    {
        var said = Ui.Text(record.Date.ToLocalTime().ToString("t", Formatting.DateCulture), TextRole.Caption, foreground: Ui.Secondary);
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(said, FontNumeralAlignment.Tabular);
        said.VerticalAlignment = VerticalAlignment.Center;
        var text = TrimAudit.Expected(Ui.Text(ListLine.Of(record.OutputText), TextRole.Body, Sheet.PrimaryBrush)); // a dictation's start (WO-72)
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(text, 1);

        // At the end the mode that ran, or the length; under the pointer or the keyboard what a click does takes its place.
        // All of them are laid out all the time, so the text beside them never moves.
        static TextBlock End(string words, double opacity = 0)
        {
            var end = Ui.Text(words, TextRole.Caption, foreground: Ui.Secondary);
            end.HorizontalAlignment = HorizontalAlignment.Right;
            end.VerticalAlignment = VerticalAlignment.Center;
            end.Opacity = opacity;
            return end;
        }
        var mode = ModeOf(record);
        var length = Formatting.DurationLabel(record.Duration);
        var note = End(mode ?? length, 1);
        note.MaxWidth = EndMost;
        note.TextTrimming = TextTrimming.CharacterEllipsis;
        if (mode != null) TrimAudit.Expected(note);
        var copy = End(L("复制", "Copy"));
        var done = End(L("已复制", "Copied"));
        foreach (var hidden in new[] { copy, done }) AutomationProperties.SetAccessibilityView(hidden, AccessibilityView.Raw);
        var ends = new Grid { Children = { note, copy, done } };
        Grid.SetColumn(ends, 2);

        var button = new Button
        {
            Content = new Grid
            {
                ColumnSpacing = Space.S,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = new GridLength(TimeWidth) },
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                    new ColumnDefinition { Width = GridLength.Auto },
                },
                Children = { said, text, ends },
            },
            Height = HomeLayout.EntryHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            // Its hover reaches past the page's edge, where its text stands.
            Margin = new Thickness(-Space.S, 0, -Space.S, 0),
            Padding = new Thickness(Space.S, 0, Space.S, 0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
        };
        ends.Margin = new Thickness(Space.L, 0, 0, 0);
        AutomationProperties.SetName(button, record.OutputText);
        AutomationProperties.SetFullDescription(button, Formatting.ShortStamp(record.Date) + ", " + (mode ?? length));
        ToolTipService.SetToolTip(button, (mode is null ? "" : mode + " · " + length + "\n") + L("点击复制", "Click to copy"));
        var (copied, pointed, focused) = (false, false, false);
        void Show()
        {
            note.Opacity = copied || pointed || focused ? 0 : 1;
            copy.Opacity = !copied && (pointed || focused) ? 1 : 0;
            done.Opacity = copied ? 1 : 0;
        }
        button.PointerEntered += (_, _) => { pointed = true; Show(); };
        button.PointerExited += (_, _) => { pointed = false; Show(); };
        // By the keyboard only: a click leaves the focus here too, and would keep "Copy" in sight.
        button.GotFocus += (_, _) => { focused = button.FocusState == FocusState.Keyboard; Show(); };
        button.LostFocus += (_, _) => { focused = false; Show(); };
        button.Click += (_, _) =>
        {
            TextInserter.CopyToClipboard(record.OutputText);
            copied = true;
            Show();
            var timer = DispatcherQueue.CreateTimer();
            // One feedback timing everywhere (WO-20): it holds as long as History's "Copied".
            timer.Interval = Motion.Feedback;
            timer.IsRepeating = false;
            timer.Tick += (_, _) => { copied = false; Show(); };
            timer.Start();
        };
        return button;
    }

    /// <summary>"Speech $2.12 · Clean-up $2.55": what the two steps cost of <paramref name="totals"/>.</summary>
    internal static string SplitText(UsageTotals totals) =>
        L($"转写 {UsageFormat.Spend(totals.TranscriptionCost)} · 整理 {UsageFormat.Spend(totals.CleanupCost)}",
          $"Speech {UsageFormat.Spend(totals.TranscriptionCost)} · Clean-up {UsageFormat.Spend(totals.CleanupCost)}");

    /// <summary>Clean-up's colour in the month's split: ink at half strength (speech's is the voice colour).</summary>
    private static Brush CleanupBrush() => ActivityHeatmap.Faded(Brand.InkBrush, 0.5);

    /// <summary>
    /// The Spend card (WO-33): a list of three rows evenly spaced down the card, Today, This month and All time, hairlines
    /// between them, so the card has no hole whatever its height. The month is the one emphasised: its amount in Title2,
    /// under it how it splits between speech and clean-up as a thin two-colour bar with a one-line legend, or the monthly
    /// limit's bar while one is set (the legend stays). Today's and all time's split are on their rows' tooltips. Every
    /// figure the card showed is still here.
    /// </summary>
    private static Grid SpendSummary(UsageTotals today, UsageTotals month, UsageTotals all, double? limit)
    {
        var grid = new Grid { Padding = new Thickness(Space.L, Space.XS, Space.L, Space.L) };
        // Rows that size to their content, and between them flexible room with a hairline in its middle: the rows share
        // whatever height the card has (as tall as the activity grid beside it), at least 8 px apart.
        void Add(FrameworkElement? element, bool flexible = false)
        {
            grid.RowDefinitions.Add(flexible
                ? new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = Space.XS }
                : new RowDefinition { Height = GridLength.Auto });
            if (element is null) return;
            Grid.SetRow(element, grid.RowDefinitions.Count - 1);
            grid.Children.Add(element);
        }
        void Gap()
        {
            Add(null, flexible: true);
            Add(new Microsoft.UI.Xaml.Shapes.Rectangle { Height = 1, Fill = Palette.Theme("DividerStrokeColorDefaultBrush") });
            Add(null, flexible: true);
        }
        Add(SpendRow(L("今天", "Today"), today));
        Gap();
        Add(MonthSpend(month, limit));
        Gap();
        Add(SpendRow(L("累计", "All time"), all));
        return grid;
    }

    /// <summary>Today's or all time's row: the label in the secondary colour, the amount at the end, the split on a tooltip.</summary>
    private static Grid SpendRow(string title, UsageTotals totals)
    {
        var label = Ui.Text(title, TextRole.Body, foreground: Ui.Secondary);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.VerticalAlignment = VerticalAlignment.Center;
        var amount = Ui.Text(UsageFormat.Spend(totals.Cost), TextRole.Body);
        amount.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(amount, 1);
        var row = new Grid
        {
            ColumnSpacing = Space.S,
            // So that all of the row counts for the tooltip, not only its text.
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            Children = { label, amount },
        };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (totals.Cost > 0) ToolTipService.SetToolTip(row, SplitText(totals));
        return row;
    }

    /// <summary>
    /// This month's row, the emphasised one: label and amount, then the limit's bar while a limit is set or else the split
    /// as a bar, and the split's legend.
    /// </summary>
    private static StackPanel MonthSpend(UsageTotals totals, double? limit)
    {
        var amount = Ui.Text(UsageFormat.Spend(totals.Cost), TextRole.Title2);
        amount.TextTrimming = TextTrimming.CharacterEllipsis;
        amount.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(amount, 1);
        var label = Ui.Text(L("本月", "This month"), TextRole.Body, foreground: Ui.Secondary);
        label.VerticalAlignment = VerticalAlignment.Center;
        // At the window's minimum the card is about 175 px: a label longer than the room the amount leaves
        // ("Diesen Monat", "В этом месяце") goes onto a second line between words rather than losing its end. The
        // amount keeps its full size.
        label.TextWrapping = TextWrapping.WrapWholeWords;
        var figures = new Grid { ColumnSpacing = Space.S };
        figures.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        figures.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        figures.Children.Add(label);
        figures.Children.Add(amount);
        var panel = new StackPanel { Spacing = Space.S, Children = { figures } };
        if (limit is { } cap) panel.Children.Add(LimitBar(totals.Cost, cap, new Thickness(0)));
        else if (totals.Cost > 0) panel.Children.Add(SplitBar(totals));
        if (totals.Cost > 0) panel.Children.Add(SplitLegend(totals));
        return panel;
    }

    /// <summary>The month's split as one thin bar, 4 px tall: speech's share in the voice colour, clean-up's in ink, 2 px apart.</summary>
    private static Grid SplitBar(UsageTotals totals)
    {
        var speech = Math.Max(0, totals.TranscriptionCost);
        var cleanup = Math.Max(0, totals.CleanupCost);
        var bar = new Grid { Height = 4, ColumnSpacing = speech > 0 && cleanup > 0 ? 2 : 0 };
        void Part(double share, Brush brush)
        {
            if (share <= 0) return;
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
            var part = new Border { CornerRadius = new CornerRadius(2), Background = brush };
            Grid.SetColumn(part, bar.ColumnDefinitions.Count - 1);
            bar.Children.Add(part);
        }
        Part(speech, Brand.VoiceFillBrush);
        Part(cleanup, CleanupBrush());
        AutomationProperties.SetAccessibilityView(bar, AccessibilityView.Raw);
        return bar;
    }

    /// <summary>
    /// The split bar's legend: a dot in each colour before what that step cost, on one line, or one under the other where
    /// the card is too narrow for both. Each label and each amount is kept whole, so a line breaks between the parts or
    /// after a label ("Nettoyage / 0,14 $US"), never inside "$US" (round 13c SF-3: the whole part was one unbreakable run
    /// wider than a narrow column).
    /// </summary>
    private static TextBlock SplitLegend(UsageTotals totals)
    {
        static string Whole(string text) => text.Replace(' ', '\u00A0').Replace('-', '\u2011');
        var legend = Ui.Text("", TextRole.Caption, foreground: Ui.Secondary, wrap: true);
        legend.Inlines.Clear();
        legend.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "\u25CF\u00A0", Foreground = Brand.VoiceFillBrush });
        legend.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = Whole(L("转写", "Speech")) + " " + Whole(UsageFormat.Spend(totals.TranscriptionCost)) });
        legend.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "\u2003" });
        legend.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "\u25CF\u00A0", Foreground = CleanupBrush() });
        legend.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = Whole(L("整理", "Clean-up")) + " " + Whole(UsageFormat.Spend(totals.CleanupCost)) });
        AutomationProperties.SetName(legend, SplitText(totals));
        return legend;
    }

    /// <summary>
    /// This month's spend against the monthly limit: a bar in ink that turns orange at the reminder's share and red at the
    /// limit (attention colours, not the brand's), and how much of the limit that is. The tray panel shows the same.
    /// </summary>
    internal static StackPanel LimitBar(double spent, double limit, Thickness margin)
    {
        var level = SpendLimit.LevelOf(spent, limit);
        var percent = SpendLimit.Percent(spent, limit);
        var cap = UsageFormat.Money(limit);
        var bar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 1,
            Value = SpendLimit.Progress(spent, limit),
            Foreground = level switch
            {
                SpendLimit.Level.Reached => Palette.Brush(Tint.Red),
                SpendLimit.Level.Warning => Palette.Brush(Tint.Orange),
                _ => Brand.InkBrush,
            },
        };
        var caption = Ui.Text(L($"上限 {cap} 的 {percent}%", $"{percent}% of your {cap} limit"), TextRole.Caption, foreground: Ui.Secondary);
        caption.TextWrapping = TextWrapping.WrapWholeWords; // whole on a narrow Spend card
        var panel = new StackPanel { Spacing = Space.XS, Margin = margin, Children = { bar, caption } };
        AutomationProperties.SetName(bar, caption.Text);
        return panel;
    }

    private string SpendHelp()
    {
        var catalog = _prices.Catalog;
        var updated = catalog.IsEmpty ? L("还没有下载", "not downloaded yet") : Formatting.ShortStamp(catalog.FetchedAt);
        return L($"OpenRouter 按每次请求实际扣费计算（价格表更新于 {updated}）。其他服务商按你在「AI 服务商」里填写的价格计算。",
                 $"OpenRouter requests count what OpenRouter billed for them (price list updated {updated}). Other providers use the prices you set under AI providers.");
    }
}

/// <summary>
/// What still stands between the user and a dictation, each with the page that fixes it: a missing key (or, with
/// on-device recognition, a model not downloaded) and microphone permission. Home and the tray panel show the same list.
/// </summary>
internal static class SetupIssues
{
    public static List<(string Text, SettingsPage Page)> Current(AppSettings settings)
    {
        var items = new List<(string Text, SettingsPage Page)>();
        if (SpeechModel.SetupIssue(settings) is { } issue)
        {
            var name = settings.SttProvider.DisplayName();
            items.Add(settings.SpeechEngine == SpeechEngine.OnDevice
                          ? (issue.Message, SettingsPage.AI)
                          : (L($"还没有配置 {name} 的 API Key", $"No API key for {name}"), SettingsPage.AI));
        }
        if (!Permissions.MicrophoneGranted) items.Add((L("需要麦克风权限", "Microphone permission needed"), SettingsPage.Recording));
        return items;
    }

    /// <summary>
    /// Where the first current issue on <paramref name="page"/> is fixed (WO-22), or null: on-device recognition's model
    /// row (AI providers › Speech to text › Speech model), the provider's card (AI providers), the microphone's permission
    /// row (Recording &amp; text › Permissions › Microphone). Home's Fix and opening the window on that page land on it.
    /// </summary>
    public static SettingsAnchor? Anchor(AppSettings settings, SettingsPage page)
    {
        if (SpeechModel.SetupIssue(settings) is not null)
        {
            var anchor = settings.SpeechEngine == SpeechEngine.OnDevice
                ? new SettingsAnchor(SettingsPage.AI, L("语音转文字", "Speech to text"), L("语音模型", "Speech model"))
                : new SettingsAnchor(SettingsPage.AI, settings.SttProvider.DisplayName());
            if (anchor.Page == page) return anchor;
        }
        if (!Permissions.MicrophoneGranted && page == SettingsPage.Recording)
            return new SettingsAnchor(SettingsPage.Recording, L("权限", "Permissions"), L("麦克风", "Microphone"));
        return null;
    }
}

/// <summary>
/// What the dictation key does: hold it, tap it, and Esc. As three rows (the onboarding ends on this card), or with
/// <c>columns</c> as three columns side by side (Home's first run).
/// </summary>
internal static class DictationTips
{
    private static (string Glyph, string Title, string Subtitle)[] Tips() =>
    [
        (Glyphs.Microphone, L("按住说话", "Hold to talk"),
         L("按住快捷键说话，松开后自动整理并插入到光标处", "Hold the shortcut while you speak; release to clean up and insert")),
        (Glyphs.TouchPointer, L("轻点一下：免手持", "Tap once: hands-free"),
         L("适合长段口述，说完再按一次结束", "For long dictation — press again when done")),
        (Glyphs.Cancel, L("Esc 取消", "Esc to cancel"),
         L("录音或处理过程中随时取消", "Cancel any time while recording or processing")),
    ];

    public static Border Make(bool columns = false) => columns ? Columns() : Rows();

    private static Border Rows()
    {
        var rows = new StackPanel();
        foreach (var (glyph, title, subtitle) in Tips())
        {
            if (rows.Children.Count > 0) rows.Children.Add(new CardDivider { Inset = 50 });
            rows.Children.Add(new CardRow { Glyph = glyph, Title = title, Subtitle = subtitle });
        }
        return Card.Make(rows, large: true);
    }

    /// <summary>
    /// Three equal columns divided by hairlines: the icon in ink, the title, and a line or two under it. The icons, the
    /// titles and the lines each line up across the columns, so a title that wraps to two lines (a narrow window, a long
    /// language) doesn't drop its line below the others' (WO-54). Where a column would keep less than
    /// <see cref="RowFit.ColumnMin"/> for its text (3.17.0: the minimum, a German line four lines deep in a 130-wide
    /// column), the tips stack, one under another between hairlines (<see cref="TipsPanel"/>). The same rule as macOS'
    /// <c>DictationTips</c>.
    /// </summary>
    private static Border Columns()
    {
        var cells = new List<FrameworkElement[]>();
        foreach (var (glyph, title, subtitle) in Tips())
        {
            var icon = Ui.Icon(glyph, IconSize.Large, Brand.InkBrush);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.Margin = new Thickness(TipsPanel.Inset, 0, TipsPanel.Inset, Space.S);
            var heading = Ui.Text(title, TextRole.Headline, wrap: true);
            heading.Margin = new Thickness(TipsPanel.Inset, 0, TipsPanel.Inset, 2);
            var line = Ui.Text(subtitle, TextRole.Caption, foreground: Ui.Secondary, wrap: true);
            line.Margin = new Thickness(TipsPanel.Inset, 0, TipsPanel.Inset, 0);
            // One stop for Narrator per tip, as the column was: the title carries both, the line is left out.
            AutomationProperties.SetName(heading, $"{title}. {subtitle}");
            AutomationProperties.SetAccessibilityView(line, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            cells.Add([icon, heading, line]);
        }
        // On the page itself (4.10): a card for each of Home's parts was boxes all the way down. Its columns' own insets reach
        // past the page's edges, so the first tip stands at the edge as the modes under it do.
        return new Border { Child = new TipsPanel(cells) { Margin = new Thickness(-TipsPanel.Inset, Space.S, -TipsPanel.Inset, Space.S) } };
    }
}

/// <summary>
/// Home's tips (<see cref="DictationTips"/>): each tip's icon, title and line, side by side in equal columns divided by
/// hairlines, each row as tall as its tallest cell, or, where a column would keep less than <see cref="RowFit.ColumnMin"/>
/// for its text (<see cref="RowFit.ColumnsFit"/>), one tip under another, the full width, between hairlines. Decided as
/// it's measured, so nothing moves in the tree.
/// </summary>
internal sealed class TipsPanel : Panel
{
    /// <summary>How far a tip's cells are set in from its column's sides.</summary>
    public const double Inset = Sheet.PanelInset;
    /// <summary>A hairline's thickness.</summary>
    private const double Hairline = 1;
    /// <summary>Above and below a hairline between stacked tips.</summary>
    private const double StackGap = Space.M;

    private readonly FrameworkElement[][] _tips;
    private readonly Microsoft.UI.Xaml.Shapes.Rectangle[] _dividers;
    private readonly double[] _rows = new double[3];
    private bool _stacks;
    private double _column;

    public TipsPanel(IReadOnlyList<FrameworkElement[]> tips)
    {
        _tips = [.. tips];
        _dividers = new Microsoft.UI.Xaml.Shapes.Rectangle[Math.Max(0, _tips.Length - 1)];
        for (var i = 0; i < _dividers.Length; i++)
        {
            _dividers[i] = new Microsoft.UI.Xaml.Shapes.Rectangle { Fill = Palette.Theme("DividerStrokeColorDefaultBrush") };
            Children.Add(_dividers[i]);
        }
        foreach (var tip in _tips)
        {
            foreach (var cell in tip) Children.Add(cell);
        }
    }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var width = availableSize.Width;
        var count = _tips.Length;
        _stacks = !RowFit.ColumnsFit(width, count, Inset, Hairline);
        if (_stacks)
        {
            double height = 0;
            for (var i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    _dividers[i - 1].Measure(new Windows.Foundation.Size(width, Hairline));
                    height += 2 * StackGap + Hairline;
                }
                foreach (var cell in _tips[i])
                {
                    cell.Measure(new Windows.Foundation.Size(width, double.PositiveInfinity));
                    height += cell.DesiredSize.Height;
                }
            }
            return new Windows.Foundation.Size(width, height);
        }
        var finite = double.IsFinite(width) && width > 0;
        var column = finite ? (width - (count - 1) * Hairline) / count : double.PositiveInfinity;
        Array.Clear(_rows);
        double widest = 0;
        foreach (var tip in _tips)
        {
            for (var row = 0; row < tip.Length && row < _rows.Length; row++)
            {
                tip[row].Measure(new Windows.Foundation.Size(column, double.PositiveInfinity));
                _rows[row] = Math.Max(_rows[row], tip[row].DesiredSize.Height);
                widest = Math.Max(widest, tip[row].DesiredSize.Width);
            }
        }
        _column = finite ? column : widest;
        var total = _rows.Sum();
        foreach (var divider in _dividers) divider.Measure(new Windows.Foundation.Size(Hairline, total));
        return new Windows.Foundation.Size(finite ? width : count * _column + (count - 1) * Hairline, total);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        var count = _tips.Length;
        if (_stacks)
        {
            double y = 0;
            for (var i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    y += StackGap;
                    _dividers[i - 1].Arrange(new Windows.Foundation.Rect(Inset, y, Math.Max(0, finalSize.Width - 2 * Inset), Hairline));
                    y += Hairline + StackGap;
                }
                foreach (var cell in _tips[i])
                {
                    cell.Arrange(new Windows.Foundation.Rect(0, y, finalSize.Width, cell.DesiredSize.Height));
                    y += cell.DesiredSize.Height;
                }
            }
            return finalSize;
        }
        var total = _rows.Sum();
        for (var i = 0; i < count; i++)
        {
            var x = i * (_column + Hairline);
            // Side by side the columns need no line between them.
            if (i > 0) _dividers[i - 1].Arrange(new Windows.Foundation.Rect(x, 0, 0, 0));
            double top = 0;
            for (var row = 0; row < _tips[i].Length && row < _rows.Length; row++)
            {
                _tips[i][row].Arrange(new Windows.Foundation.Rect(x, top, _column, _rows[row]));
                top += _rows[row];
            }
        }
        return finalSize;
    }
}

/// <summary>
/// The weeks of the last year as the band's chart draws them: one column per week, one square per day, shaded in ink by how
/// much was dictated, today's square ringed in the text's colour. The width decides how many weeks
/// (<see cref="HomeLayout.Activity"/>), so the grid reaches both edges of its columns; the height is always the chart's. The
/// day under the pointer says its date, dictations and words in a bubble; what the shades mean is the "?"'s to say. The
/// squares are one shape a shade (<see cref="ShapeRun"/>).
/// </summary>
internal sealed class ActivityHeatmap : UserControl
{
    private const double Gap = HomeLayout.SquareGap;
    /// <summary>The weekday labels' column, the gap after it included.</summary>
    private const double LabelWidth = HomeLayout.LabelWidth;
    /// <summary>A Caption line, a weekday's.</summary>
    private const double LabelHeight = 16;
    private const double MonthRow = HomeLayout.MonthRow;
    private UsageLedger? _ledger;
    private (int Weeks, double Cell) _metrics;
    /// <summary>The days as drawn, and where: the columns' and the rows' tracks, for the pointer.</summary>
    private IReadOnlyList<IReadOnlyList<HeatmapCell>> _days = [];
    private double[] _across = [];
    private double[] _down = [];
    /// <summary>The week and day under the pointer, whose day is shown in a bubble right away (tooltips take a second and are
    /// easy to miss on squares this small).</summary>
    private (int Week, int Day)? _hovered;

    public ActivityHeatmap()
    {
        IsTabStop = false;
        SizeChanged += (_, e) =>
        {
            if (HomeLayout.Activity(e.NewSize.Width) != _metrics) Render();
        };
        // The ink is the theme's: drawn again when it changes.
        ActualThemeChanged += (_, _) => Render();
        // The "?" in the grid's corner shows while the pointer is over the grid (it's always there for the keyboard).
        PointerEntered += (_, _) => SetPointerInside(true);
        PointerExited += (_, _) =>
        {
            SetPointerInside(false);
            Hover(null);
        };
        PointerMoved += (_, e) => Hover(DayAt(e.GetCurrentPoint(this).Position));
    }

    private void SetPointerInside(bool inside)
    {
        _pointerInside = inside;
        if (_help != null) _help.Revealed = inside;
    }

    public UsageLedger? Ledger
    {
        get => _ledger;
        set
        {
            _ledger = value;
            Render();
        }
    }

    /// <summary>The width it's offered, and the chart's height.</summary>
    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : LabelWidth;
        var size = new Windows.Foundation.Size(width, HomeLayout.ChartHeight);
        base.MeasureOverride(size);
        return size;
    }

    private void Render()
    {
        // Out of the window (its page closed, the window closing): nothing to draw into. A size change can still arrive
        // then, and adding squares to a torn-down tree throws (0x800F1000).
        if (XamlRoot is null) return;
        Hover(null);
        _metrics = HomeLayout.Activity(ActualWidth);
        var (weeks, cellSize) = _metrics;
        if (_ledger is null || ActualWidth <= 0 || cellSize <= 0)
        {
            Content = null;
            return;
        }
        var firstWeekday = (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        var today = UsageStore.Today;
        var columns = _ledger.Heatmap(today, weeks, firstWeekday);
        var theme = Brand.ThemeOf(this);
        var highContrast = Brand.HighContrast;

        // Each square's column and row with its gap in it, on whole pixels: a grid's own rounding would add up past the
        // edge (HomeLayout.Tracks).
        var scale = XamlRoot?.RasterizationScale ?? 1;
        var across = HomeLayout.Tracks(columns.Count, cellSize, scale);
        var down = HomeLayout.Tracks(7, cellSize, scale);
        _days = columns;
        _across = Starts(across, LabelWidth);
        _down = Starts(down, MonthRow);
        var canvas = new Canvas();
        void Label(string text, double left, double top)
        {
            var label = Ui.Text(text, TextRole.Caption, foreground: Ui.Secondary);
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, top);
            canvas.Children.Add(label);
        }

        // Weekday labels on alternate rows.
        for (var row = 0; row < 7; row += 2)
        {
            Label(WeekdayName((firstWeekday + row) % 7), 0, Math.Round(_down[row] + (down[row].Square - LabelHeight) / 2));
        }

        var lastMonth = -1;
        var squares = new List<Windows.Foundation.Rect>[5];
        for (var level = 0; level < squares.Length; level++) squares[level] = [];
        Windows.Foundation.Rect? ring = null;
        for (var week = 0; week < columns.Count; week++)
        {
            var first = columns[week][0].Date;
            // Month names above the first week that starts in that month, the current one too from its second week (skipped
            // only in the last week, too close to the edge).
            if (first.Month != lastMonth && week <= columns.Count - 2)
            {
                if (lastMonth != -1 || first.Day <= 7) Label(MonthName(first.Month), _across[week], 0);
                lastMonth = first.Month;
            }
            for (var day = 0; day < 7; day++)
            {
                var cell = columns[week][day];
                if (cell.IsFuture) continue;
                var square = new Windows.Foundation.Rect(_across[week], _down[day], across[week].Square, down[day].Square);
                squares[Math.Clamp(cell.Level, 0, 4)].Add(square);
                if (cell.Date == today) ring = square;
            }
        }
        for (var level = 0; level < squares.Length; level++)
        {
            if (ShapeRun.Rounded(squares[level], cellSize / 4, Shade(level, theme, highContrast)) is { } shade) canvas.Children.Add(shade);
        }
        if (ring is { } at)
        {
            // Today: a 1.5 px ring inside the square, whatever its shade.
            var here = new Microsoft.UI.Xaml.Shapes.Rectangle
            {
                Width = at.Width, Height = at.Height, RadiusX = cellSize / 4, RadiusY = cellSize / 4,
                Stroke = Ui.Primary, StrokeThickness = 1.5, IsHitTestVisible = false,
            };
            Canvas.SetLeft(here, at.X);
            Canvas.SetTop(here, at.Y);
            canvas.Children.Add(here);
        }

        // One element for Narrator, the summary, instead of an unnamed square per day; the same summary behind a "?"
        // for the keyboard (the grid can't take focus), in the grid's empty top-left corner over the weekday labels,
        // shown while the pointer is over the grid like a row's "?".
        var summary = Summary(ActivitySummary.Of(columns));
        var help = new HelpTip(summary + "\n" + L("颜色越浓，那天听写得越多", "The stronger the color, the more you dictated that day"), L("使用记录", "Activity"))
        {
            Revealed = _pointerInside,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        _help = help;

        // Out of the grid drawn last, by the grid itself: its Parent isn't always told (a grid drawn and dropped before it
        // was laid out), and adding a child that has a parent throws 0x800F1000.
        if (_overlayGrid?.Children.IndexOf(_overlay) is int index and >= 0) _overlayGrid.Children.RemoveAt(index);
        else if (_overlay.Parent is Panel previous) previous.Children.Remove(_overlay);
        _overlayGrid = new Grid { Children = { canvas, _overlay } };
        var host = new SummaryHost { Content = _overlayGrid };
        AutomationProperties.SetName(host, summary);
        // A transparent fill, so the pointer between two squares is still over the grid (the "?" doesn't flicker).
        Content = new Grid
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            Children = { host, help },
        };
    }

    /// <summary>Where each track starts, the first <paramref name="from"/> in.</summary>
    private static double[] Starts((double Track, double Square)[] tracks, double from)
    {
        var starts = new double[tracks.Length];
        for (var i = 0; i < tracks.Length; i++)
        {
            starts[i] = from;
            from += tracks[i].Track;
        }
        return starts;
    }

    /// <summary>The week and the day at a point of the grid; null beside it, and on a day still to come.</summary>
    private (int Week, int Day)? DayAt(Windows.Foundation.Point point)
    {
        if (_across.Length == 0 || _down.Length == 0 || point.X < _across[0] || point.Y < _down[0]) return null;
        var week = Array.FindLastIndex(_across, start => start <= point.X);
        var day = Array.FindLastIndex(_down, start => start <= point.Y);
        if (point.X > _across[week] + _metrics.Cell + Gap || point.Y > _down[day] + _metrics.Cell + Gap) return null;
        return week < _days.Count && !_days[week][day].IsFuture ? (week, day) : null;
    }

    private HelpTip? _help;
    private bool _pointerInside;

    /// <summary>
    /// "Activity, last 16 weeks: 141 dictations on 63 days; most on Tuesday": what the grid shows, for Narrator and the
    /// "?" (<see cref="ActivitySummary"/>).
    /// </summary>
    internal static string Summary(ActivitySummary summary)
    {
        var weeks = UsageFormat.Count(summary.Weeks);
        var total = UsageFormat.Count(summary.Dictations);
        var days = UsageFormat.Count(summary.Days);
        var text = (summary.Dictations, summary.Days) switch
        {
            (0, _) => L($"使用记录，最近 {weeks} 周：还没有听写", $"Activity, last {weeks} weeks: no dictations yet"),
            (1, _) => L($"使用记录，最近 {weeks} 周：1 天，1 次听写", $"Activity, last {weeks} weeks: 1 dictation on 1 day"),
            (_, 1) => L($"使用记录，最近 {weeks} 周：1 天，{total} 次听写", $"Activity, last {weeks} weeks: {total} dictations on 1 day"),
            _ => L($"使用记录，最近 {weeks} 周：{days} 天，{total} 次听写", $"Activity, last {weeks} weeks: {total} dictations on {days} days"),
        };
        if (summary.BusiestWeekday is { } weekday)
        {
            var name = Dates.GetDayName((DayOfWeek)weekday);
            text += L($"；{name}最多", $"; most on {name}");
        }
        return text;
    }

    /// <summary>
    /// The grid as one element for screen readers: a picture named by the summary, with the squares and the weekday and
    /// month labels under it left out of the automation tree.
    /// </summary>
    private sealed class SummaryHost : UserControl
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(SummaryHost owner) : FrameworkElementAutomationPeer(owner)
        {
            protected override IList<AutomationPeer> GetChildrenCore() => new List<AutomationPeer>();

            protected override bool IsControlElementCore() => true;

            protected override bool IsContentElementCore() => true;

            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

            protected override string GetClassNameCore() => nameof(ActivityHeatmap);
        }
    }

    private readonly DayBubble _overlay = new();
    /// <summary>The grid the overlay is in now.</summary>
    private Grid? _overlayGrid;

    /// <summary>The day's date, dictations and words, above its square (below it in the top rows); nothing for none.</summary>
    private void Hover((int Week, int Day)? at)
    {
        if (at == _hovered) return;
        _hovered = at;
        if (at is not { } day)
        {
            _overlay.Hide();
            return;
        }
        var cell = _days[day.Week][day.Day];
        _overlay.Show(Tooltip(cell.Date, cell.Words, cell.Dictations), _across[day.Week] + _metrics.Cell / 2, _down[day.Day], _down[day.Day] + _metrics.Cell, below: day.Day < 3);
    }

    internal static string Tooltip(DateOnly day, int count, int dictations)
    {
        var date = DateLabel(day);
        if (dictations == 0) return L($"{date}：没有听写", $"{date}: no dictation");
        var words = UsageFormat.Count(count);
        return dictations == 1
            ? L($"{date}：1 次听写 · {words} 字", $"{date}: 1 dictation · {words} words")
            : L($"{date}：{dictations} 次听写 · {words} 字", $"{date}: {dictations} dictations · {words} words");
    }

    /// <summary>
    /// Empty days a faint neutral, busier days a ramp of ink in <paramref name="theme"/>. High contrast has no Brand colours:
    /// there the levels are the system's colour, faded.
    /// </summary>
    public static Brush Shade(int level, ElementTheme theme, bool highContrast) => level switch
    {
        0 => Faded(Ui.Primary, 0.07),
        // 4.1: a grey ramp in ink, not amber (a wall of orange squares looked generated); as macOS.
        1 => highContrast ? Faded(Brand.VoiceFillBrush, 0.3) : Ink(theme, 0.14),
        2 => highContrast ? Faded(Brand.VoiceFillBrush, 0.5) : Ink(theme, 0.28),
        3 => highContrast ? Faded(Brand.VoiceFillBrush, 0.75) : Ink(theme, 0.48),
        _ => highContrast ? Faded(Brand.VoiceFillBrush, 1) : Ink(theme, 0.72),
    };

    private static SolidColorBrush Ink(ElementTheme theme, double opacity) => new(Brand.Rgb(theme == ElementTheme.Dark ? Brand.Ink.Dark : Brand.Ink.Light, opacity));

    /// <summary>A new brush in <paramref name="brush"/>'s colour at <paramref name="opacity"/>: a theme's brush is shared, and isn't faded in place.</summary>
    internal static SolidColorBrush Faded(Brush brush, double opacity) =>
        new(brush is SolidColorBrush solid ? solid.Color : Brand.Of(Brand.VoiceFill, ElementTheme.Light)) { Opacity = opacity * ((brush as SolidColorBrush)?.Opacity ?? 1) };

    // Labels in the UI language: "Sep" / "9月", "Mon" / "周一", "Sep 28" / "9月28日".
    private static DateTimeFormatInfo Dates => Localization.Resolved.Culture().DateTimeFormat;

    private static string MonthName(int month) => Dates.AbbreviatedMonthNames[month - 1];

    private static string WeekdayName(int weekday) => Dates.AbbreviatedDayNames[weekday];

    private static string DateLabel(DateOnly day) => day.ToString(Dates.MonthDayPattern.Replace("MMMM", "MMM"), Dates);
}
