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
/// The first page. It opens on how to dictate, then says what dictating has added up to: the time it saved beside the
/// last 30 days and three more figures on one card, a year of activity and the spend, and the last few dictations.
/// Before the first dictation there's nothing to count, so it offers a box to try the key in, how the key works, and the
/// empty activity grid that the first dictation starts to fill.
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
    private (string Figures, string Recent, string Others)? _shownKey;
    /// <summary>A change came while the window was minimised: looked at again when it's back on screen.</summary>
    private bool _stale;
    /// <summary>The four figures as drawn, to update in place when only they changed; null when none are shown.</summary>
    private FigureViews? _figureViews;
    /// <summary>The Recent card as drawn, to replace alone when only it changed; null when there's none.</summary>
    private Border? _recentCard;

    /// <summary>
    /// The page width under which Spend goes under Activity rather than beside it (WO-31): below it the third left for
    /// Spend would be under about 190 px, too narrow for "This month" and its amount on one line in every language.
    /// </summary>
    private const double ActivityStacksBelow = 600;

    public HomePage(SettingsWindow window, SessionController? controller = null) : base(SettingsPage.Home, maxWidth: 1012, showsTitle: false)
    {
        _window = window;
        _controller = controller;
        Body.Spacing = Space.XL;
        _openedEmpty = _usage.Ledger.IsEmpty;
        _renderDelay = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _renderDelay.Interval = TimeSpan.FromMilliseconds(250);
        _renderDelay.IsRepeating = false;
        _renderDelay.Tick += (_, _) => RenderIfChanged();
        _window.AppWindow.Changed += OnWindowChanged;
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
        _window.AppWindow.Changed -= OnWindowChanged;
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
    private void OnWindowChanged(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowChangedEventArgs args)
    {
        if (_stale && WindowShowing) RenderIfChanged();
    }

    /// <summary>
    /// Draws what changed since the last render, and nothing when nothing Home shows did (most of a dictation's history
    /// changes: its record being created, recording and processing). When only the four figures changed (the typing
    /// speed), their text is set in place; when only the Recent list did (a transcript saved while it's cleaned up), that
    /// card alone is replaced; anything else is drawn anew as before, the Try-it card kept.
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
        // Only the four figures changed: rare today, since a dictation also moves the trend and the activity grid
        // (in Others), and then the full render below is the right one. Kept for a change of the figures alone.
        if (key.Others == shown.Others && key.Recent == shown.Recent && _figureViews is { } views && Figures() is { } figures)
        {
            views.Update(figures.Hero, figures.Stats);
            _shownKey = key;
            return;
        }
        if (key.Others == shown.Others && key.Figures == shown.Figures)
        {
            ReplaceRecent();
            _shownKey = key;
            return;
        }
        Render();
    }

    /// <summary>The Recent card drawn anew in its place (it's always last), or added or taken away.</summary>
    private void ReplaceRecent()
    {
        var index = _recentCard is { } old ? Body.Children.IndexOf(old) : -1;
        if (index >= 0) Body.Children.RemoveAt(index);
        _recentCard = Recent();
        if (_recentCard is { } card) Body.Children.Insert(index >= 0 ? index : Body.Children.Count, card);
    }

    /// <summary>
    /// What Home draws, as text: the four figures, the Recent list, and the rest (the trend, the activity grid's days,
    /// the spend, the notices, the language and the theme) apart, so that a change of the figures or of Recent alone can
    /// be drawn without the rest. Equal keys draw the same page.
    /// </summary>
    private (string Figures, string Recent, string Others) RenderKey()
    {
        var ledger = _usage.Ledger;
        var today = UsageStore.Today;
        var shown = Figures();
        var figures = shown is { } f
            ? string.Join("\u001F", new[] { f.Hero }.Concat(f.Stats).Select(stat => $"{stat.Title}\u001E{stat.Value}\u001E{stat.Caption}\u001E{stat.Help}\u001E{stat.Tooltip}"))
            : "";
        var rest = new System.Text.StringBuilder();
        rest.Append(Localization.Resolved).Append('|').Append(ActualTheme).Append('|').Append(today).Append('|')
            .Append(ledger.IsEmpty).Append(_openedEmpty).Append('|').Append(IssuesKey()).Append('|')
            .Append(string.Join(",", _settings.Hotkey.KeyCaps)).Append('|');
        if (!ledger.IsEmpty)
        {
            // Every day the activity grid could show, and the spend's three lines with the limit.
            var days = new HashCode();
            foreach (var (day, usage) in ledger.Days)
            {
                days.Add(day);
                days.Add(usage.Words);
                days.Add(usage.Dictations);
            }
            rest.Append(ledger.Days.Count).Append(':').Append(days.ToHashCode()).Append('|')
                .Append(ledger.Today(today)).Append(ledger.Month(today)).Append(ledger.Totals())
                .Append(_settings.ActiveSpendLimit).Append('|').Append(SpendHelp()).Append('|');
            if (shown is { } g) rest.Append(string.Join(",", g.Trend));
        }
        var recent = new System.Text.StringBuilder();
        foreach (var record in _history.Records.Where(r => r.OutputText.Length > 0).Take(5))
        {
            recent.Append(record.Id).Append('\u001E').Append(record.OutputText).Append('\u001E')
                .Append(record.Date.ToUnixTimeMilliseconds()).Append('\u001E').Append(record.Duration).Append('\u001F');
        }
        return (figures, recent.ToString(), rest.ToString());
    }

    /// <summary>A dictation started, or is being processed, or ended: the Try-it card's mark follows.</summary>
    private void OnSessionChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        if (_tryMark != null) _tryMark.Child = TryItMark(_controller?.State ?? SessionPhase.Idle);
    });

    /// <summary>A key entered, the engine changed, another shortcut: the headline and the setup notices follow.</summary>
    private void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => DispatcherQueue.TryEnqueue(() =>
    {
        if (IssuesKey() != _issuesShown || e.PropertyName is null or nameof(AppSettings.Hotkey)) Render();
    });

    private string IssuesKey() => string.Join("\n", SetupIssues.Current(_settings).Select(issue => issue.Text));

    private void Render()
    {
        _shownKey = RenderKey();
        _figureViews = null;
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
        var today = UsageStore.Today;
        var all = ledger.Totals();
        var todayTotals = ledger.Today(today);
        var month = ledger.Month(today);

        body.Add(Headline());
        // What still stands in the way of a dictation, each with the page that fixes it: the InfoBar's Warning severity.
        _issuesShown = IssuesKey();
        foreach (var (text, page) in SetupIssues.Current(_settings))
        {
            var fix = new Button { Content = L("设置", "Fix") };
            // Straight to the setting that fixes it (WO-22): the permission's row, the provider's card, the model's row.
            fix.Click += (_, _) =>
            {
                if (SetupIssues.Anchor(_settings, page) is { } anchor) _window.Land(anchor);
                else _window.Navigate(page);
            };
            body.Add(new NoticeBar(Glyphs.Warning, Tint.Orange, text, fix));
        }

        // Before the first dictation: somewhere to try the key right here, what it does, and the frame of the reward
        // (the activity grid with every square still empty and today ringed), instead of zeros.
        if (ledger.IsEmpty || _openedEmpty) body.Add(TryItCard());
        if (ledger.IsEmpty)
        {
            body.Add(DictationTips.Make(columns: true));
            var caption = L("你每听写一天，就会填满一个方格。", "Each day you dictate fills a square.");
            // A new grid on every render, as below.
            var empty = new ActivityHeatmap { Margin = new Thickness(Space.L, 0, Space.L, Space.L), FirstRunCaption = caption, Ledger = ledger };
            body.Add(SectionCard(L("活跃度", "Activity"), null, empty, caption: caption));
        }
        else if (Figures() is { } figures)
        {
            body.Add(FiguresCard(figures.Hero, figures.Trend, figures.Stats));

            // The activity grid takes two thirds of the width, the spend the rest; both cards as tall as the taller one,
            // each opening on its own title. Where the page is narrower than ActivityStacksBelow (the window near its
            // minimum) the spend goes under the grid, full width.
            var spend = SpendSummary(todayTotals, month, all, _settings.ActiveSpendLimit);
            // A new heatmap on every render: XAML refuses (E_INVALIDARG) to put an element into a second card, and one
            // thrown from a dispatcher callback (a new price list, a finished dictation) ends the app with 0xC000027B.
            var heatmap = new ActivityHeatmap { Margin = new Thickness(Space.L, 0, Space.L, Space.L), Ledger = ledger };
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var activityCard = SectionCard(L("活跃度", "Activity"), null, heatmap);
            row.Children.Add(activityCard);
            var spendCard = SectionCard(L("花费", "Spend"), SpendHelp(), spend);
            row.Children.Add(spendCard);
            var stacked = (bool?)null;
            void StackIfNarrow(double width)
            {
                var stack = width > 0 && width < ActivityStacksBelow;
                if (stacked == stack) return;
                stacked = stack;
                row.ColumnSpacing = stack ? 0 : Space.L;
                row.RowSpacing = stack ? Space.L : 0;
                row.ColumnDefinitions[1].Width = stack ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
                Grid.SetRow(spendCard, stack ? 1 : 0);
                Grid.SetColumn(spendCard, stack ? 0 : 1);
            }
            StackIfNarrow(Body.ActualWidth);
            row.SizeChanged += (_, e) => StackIfNarrow(e.NewSize.Width);
            body.Add(row);
            if (all.Unpriced > 0)
            {
                var button = new Button { Content = L("设置价格", "Set prices") };
                button.Click += (_, _) => _window.Navigate(SettingsPage.Models);
                body.Add(new NoticeBar(Glyphs.Warning, Tint.Orange,
                    L($"有 {all.Unpriced} 次请求的模型没有价格，没有计入花费。", $"{all.Unpriced} requests used a model with no price, so they aren't in the spend."),
                    button));
            }
        }

        _recentCard = Recent();
        if (_recentCard is { } recent) body.Add(recent);
    }

    /// <summary>
    /// The figures card's content: the time saved, the last 30 days' words (oldest first, the last today) and the three
    /// smaller figures. Null before the first dictation, when there's nothing to count.
    /// </summary>
    private (Stat Hero, int[] Trend, Stat[] Stats)? Figures()
    {
        var ledger = _usage.Ledger;
        if (ledger.IsEmpty) return null;
        var today = UsageStore.Today;
        var all = ledger.Totals();
        var todayTotals = ledger.Today(today);
        var month = ledger.Month(today);
        var wpm = _settings.TypingWordsPerMinute;
        var (streak, longest) = ledger.Streaks(today);
        var speed = all.SpeakingWordsPerMinute;
        var trend = Enumerable.Range(0, TrendChart.Days)
            .Select(i => ledger.Day(today.AddDays(i - (TrendChart.Days - 1)))?.Words ?? 0)
            .ToArray();
        // The rule (WO-30): typing the words at this speed, less the whole time the dictations took, speaking and then
        // waiting for the text.
        // The figure alone (WO-33): how it is counted is the "?"'s to say.
        var hero = new Stat(L("节省的时间", "Time saved"), UsageFormat.Duration(all.SavedSeconds(wpm)), "",
                            Help: all.Words == 0 ? null : L(
                                $"按每分钟 {wpm} 字打出这 {UsageFormat.Count(all.Words)} 个字要 {UsageFormat.Duration(all.TypingSeconds(wpm))}，节省的时间要减去听写花掉的全部时间：说话，再加上等文字出来。打字速度可以在「通用」里修改。",
                                $"Typing these {UsageFormat.Count(all.Words)} words at {wpm} wpm would take {UsageFormat.Duration(all.TypingSeconds(wpm))}; time saved takes away the whole time dictating took, speaking and then waiting for the text. Change the typing speed under General."));
        Stat[] stats =
        [
            new Stat(L("总字数", "Words dictated"), UsageFormat.Count(all.Words),
                     L($"今天 {UsageFormat.Count(todayTotals.Words)}", $"{UsageFormat.Count(todayTotals.Words)} today"),
                     Tooltip: L($"本月 {UsageFormat.Count(month.Words)}", $"{UsageFormat.Count(month.Words)} this month")),
            new Stat(L("说话速度", "Speaking speed"), speed is { } s ? L($"{s:0} 字/分钟", $"{s:0} wpm") : "—",
                     speed is { } v ? L($"是打字的 {v / wpm:0.0} 倍", $"{v / wpm:0.0}× your typing speed") : L("说几句就能算出来", "Dictate a little to see it")),
            // One short line under each figure (WO-33): the streak; the longest one is on the tooltip while a streak
            // runs, and is the line when none does.
            new Stat(L("听写次数", "Dictations"), UsageFormat.Count(all.Dictations),
                     streak > 0 ? L($"连续 {streak} 天", $"{streak}-day streak")
                                : L($"最长连续 {longest} 天", $"Longest streak {longest} days"),
                     Tooltip: streak > 0 ? L($"最长连续 {longest} 天", $"Longest streak {longest} days") : null),
        ];
        return (hero, trend, stats);
    }

    /// <summary>
    /// Home's title: how to dictate, with the shortcut's keys as they are on the keyboard, and the Scratchpad to try it in.
    /// One line (WO-33): the hands-free and Esc hint is the headline's tooltip and Narrator's help text, and before the
    /// first dictation the tips card spells it out.
    /// </summary>
    private Grid Headline()
    {
        static TextBlock Word(string text)
        {
            // The Title role, as the other pages' titles.
            var block = Ui.Text(text, TextRole.Title);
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
                new KeyCaps { Caps = _settings.Hotkey.KeyCaps, Large = true, VerticalAlignment = VerticalAlignment.Center },
                Word(L("说话", "and speak")),
            },
        };
        AutomationProperties.SetHeadingLevel(line, AutomationHeadingLevel.Level1);
        var hint = L("轻点一下进入免手持 · Esc 取消", "Tap once for hands-free · Esc to cancel");
        AutomationProperties.SetHelpText(line, hint);
        // Scaled down whole when the column is narrower than the line (a long shortcut or language at the window's
        // minimum), as macOS's minimumScaleFactor does: never clipped, never under the button, never larger.
        var fitted = new Viewbox
        {
            Child = line,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        ToolTipService.SetToolTip(fitted, hint);
        var open = new Button
        {
            VerticalAlignment = VerticalAlignment.Center,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Space.S,
                Children = { Ui.Icon(Glyphs.Page, IconSize.Medium), Ui.Text(L("打开草稿本", "Open Scratchpad"), TextRole.Body) },
            },
        };
        AutomationProperties.SetName(open, L("打开草稿本", "Open Scratchpad"));
        open.Click += (_, _) => ScratchpadWindow.Open();
        // The Scratchpad at the top right, centred on the headline's line (WO-31).
        var grid = new Grid { ColumnSpacing = Space.L };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        fitted.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(fitted);
        Grid.SetColumn(open, 1);
        grid.Children.Add(open);
        return grid;
    }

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
            Padding = new Thickness(Space.L),
            Children = { header, box },
        };
        return _tryCard = HomeCard(new Grid { Children = { Wash(), content } });
    }

    /// <summary>
    /// The onboarding's wash inside the Try-it card: the voice colour at 7 % (6 % in Dark), fading to clear over the
    /// card's top 120 px, its top corners the card's inner ones. High contrast keeps the card's plain fill. The card is
    /// made again when the theme changes, so the wash follows it.
    /// </summary>
    private Border Wash()
    {
        var wash = new Border { Height = 120, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        if (Brand.HighContrast) return wash;
        var dark = Brand.ThemeOf(this) == ElementTheme.Dark;
        var rgb = dark ? Brand.VoiceFill.Dark : Brand.VoiceFill.Light;
        // Inside the card's 1 px border.
        var corner = Math.Max(0, CardRadius - 1);
        wash.CornerRadius = new CornerRadius(corner, corner, 0, 0);
        wash.Background = new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0.5, 0),
            EndPoint = new Windows.Foundation.Point(0.5, 1),
            GradientStops =
            {
                new GradientStop { Color = Brand.Rgb(rgb, dark ? 0.06 : 0.07), Offset = 0 },
                new GradientStop { Color = Brand.Rgb(rgb, 0), Offset = 1 },
            },
        };
        return wash;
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

    /// <summary>One headline figure: its label, the number, and a line of context; more of the same on a tooltip.</summary>
    private sealed record Stat(string Title, string Value, string Caption, string? Help = null, string? Tooltip = null);

    /// <summary>
    /// What dictating has added up to, on one card: the time it saved in large figures over a short crimson rule (the
    /// caret), with the last 30 days beside it as bars (today's in full amber), then the other three side by side under a
    /// hairline, read across like a line of a table rather than as four boxes.
    /// </summary>
    private Border FiguresCard(Stat hero, int[] trend, Stat[] stats)
    {
        // The hero's padding: a step more than the columns', as the larger figure needs.
        const double heroPadding = Space.L + Space.XS;
        // One thing said (WO-33): "Time saved", the figure and the caret rule; the rule it is counted by is in the "?".
        var heroValue = Ui.Text(hero.Value, TextRole.Display);
        heroValue.TextTrimming = TextTrimming.CharacterEllipsis;
        // The caret rule, 24 × 3: the mark's caret laid on its side.
        var caret = new Border
        {
            Width = Space.XL,
            Height = 3,
            CornerRadius = new CornerRadius(1.5),
            Background = Brand.CaretBrush,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, Space.S, 0, 0),
        };
        var heroTitle = new TitleLine(Ui.Text(hero.Title, TextRole.Headline, foreground: Ui.Secondary)) { Help = hero.Help };
        var figure = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Children =
            {
                heroTitle,
                heroValue,
                caret,
            },
        };
        // The trend fills what the figure leaves, from 24 px after it to the card's padding; where that would be under
        // 160 px (a long figure in a narrow window) it is left out rather than squeezed, and the figure has the row.
        var chart = new TrendChart(trend) { VerticalAlignment = VerticalAlignment.Bottom };
        Grid.SetColumn(chart, 1);
        var top = new Grid { Padding = new Thickness(heroPadding), Children = { figure, chart } };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        void Fit(double width)
        {
            figure.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            var room = width - 2 * heroPadding - figure.DesiredSize.Width - Space.XL;
            var shows = room >= TrendChart.NarrowestColumn;
            // Measured again by the grid in its column, so the figure trims to the room it is given.
            figure.InvalidateMeasure();
            chart.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
            top.ColumnSpacing = shows ? Space.XL : 0;
            top.ColumnDefinitions[0].Width = shows ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            top.ColumnDefinitions[1].Width = shows ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        }
        top.SizeChanged += (_, e) => Fit(e.NewSize.Width);
        var rule = new Microsoft.UI.Xaml.Shapes.Rectangle
        {
            Height = 1,
            Fill = Palette.Theme("DividerStrokeColorDefaultBrush"),
            Margin = new Thickness(heroPadding, 0, heroPadding, 0),
        };
        var cells = new Grid { Padding = new Thickness(Space.XS, 0, Space.XS, 0) };
        var cellViews = new (TextBlock Value, TextBlock Caption, TitleLine Title, FrameworkElement Cell)[stats.Length];
        for (var i = 0; i < stats.Length; i++)
        {
            var stat = stats[i];
            cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            // Scaled down whole when the column is narrower than the figure ("146 Wörter/Min." at the minimum), like
            // the headline and macOS's minimumScaleFactor: never cut.
            var valueText = Ui.Text(stat.Value, TextRole.Title2);
            var value = new Viewbox
            {
                Child = valueText,
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            var caption = Ui.Text(stat.Caption, TextRole.Caption, foreground: Ui.Secondary, wrap: true);
            caption.MaxLines = 2;
            caption.TextTrimming = TextTrimming.CharacterEllipsis;
            // In the hero's order but a step quieter (WO-31): what it counts in Body in the secondary colour, the number
            // in Title2 (the hero's is Display), a line of context. The three cells have the same lines, so their
            // numbers stand on one baseline.
            var title = new TitleLine(Ui.Text(stat.Title, TextRole.Body, foreground: Ui.Secondary)) { Help = stat.Help };
            // On one line, scaled down whole where the column is narrower ("Sprechgeschwindigkeit" at the minimum), as
            // macOS's minimumScaleFactor: a wrapped title would push its number off the others' baseline.
            var titleLine = new Viewbox
            {
                Child = title,
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            var cell = new StackPanel
            {
                Spacing = 2,
                Padding = new Thickness(Space.L),
                // So that all of the cell counts for the tooltip, not only its text.
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                Children = { titleLine, value, caption },
            };
            if (stat.Tooltip != null) ToolTipService.SetToolTip(cell, stat.Tooltip);
            Grid.SetColumn(cell, i);
            cells.Children.Add(cell);
            cellViews[i] = (valueText, caption, title, cell);
        }
        _figureViews = new FigureViews(heroValue, heroTitle, cellViews, () =>
        {
            if (top.ActualWidth > 0) Fit(top.ActualWidth);
        });
        return HomeCard(new StackPanel { Children = { top, rule, cells } });
    }

    /// <summary>
    /// The figures card's texts (WO-20), set in place when the figures changed and nothing else Home shows did: no new
    /// card, so nothing jumps. <see cref="Refit"/> then decides again whether the trend still fits beside the figure.
    /// </summary>
    private sealed record FigureViews(TextBlock HeroValue, TitleLine HeroTitle,
                                      (TextBlock Value, TextBlock Caption, TitleLine Title, FrameworkElement Cell)[] Cells,
                                      Action Refit)
    {
        public void Update(Stat hero, Stat[] stats)
        {
            HeroValue.Text = hero.Value;
            HeroTitle.Help = hero.Help;
            for (var i = 0; i < Cells.Length && i < stats.Length; i++)
            {
                var (value, caption, title, cell) = Cells[i];
                value.Text = stats[i].Value;
                caption.Text = stats[i].Caption;
                title.Help = stats[i].Help;
                ToolTipService.SetToolTip(cell, stats[i].Tooltip);
            }
            Refit();
        }
    }

    /// <summary>
    /// A card that opens on its own title (with a "?", a caption after it, and something at the trailing end such as a
    /// link), then its content, stretching to the height of its grid cell.
    /// </summary>
    private static Border SectionCard(string title, string? help, FrameworkElement content, FrameworkElement? trailing = null,
                                      string? caption = null)
    {
        var label = new TitleLine(Ui.Text(title, TextRole.Headline)) { Help = help };
        label.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetHeadingLevel(label.Label, AutomationHeadingLevel.Level2);
        var header = new Grid { ColumnSpacing = Space.S, Padding = new Thickness(Space.L, Space.L, Space.L, Space.S) };
        // The title takes the row unless a caption follows it, which then takes what the title leaves.
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = caption is null ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = caption is null ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(label);
        if (caption != null)
        {
            // A line in Caption after the title, such as what the empty activity grid is for.
            var note = Ui.Text(caption, TextRole.Caption, foreground: Ui.Secondary, wrap: true);
            note.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(note, 1);
            header.Children.Add(note);
        }
        if (trailing != null)
        {
            Grid.SetColumn(trailing, 2);
            header.Children.Add(trailing);
        }
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(header);
        Grid.SetRow(content, 1);
        grid.Children.Add(content);
        var card = HomeCard(grid);
        card.VerticalAlignment = VerticalAlignment.Stretch;
        return card;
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

    /// <summary>The last few dictations, a line each: the text, then when it was said and how long it took. A click copies one; History has the rest.</summary>
    private Border? Recent()
    {
        var records = _history.Records.Where(r => r.OutputText.Length > 0).Take(5).ToList();
        if (records.Count == 0) return null;
        var all = new HyperlinkButton
        {
            Padding = new Thickness(Space.XS, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Space.XS,
                Children =
                {
                    Ui.Text(SettingsPage.History.Title(), TextRole.Body, foreground: Ui.Secondary),
                    Chevron(),
                },
            },
        };
        static FontIcon Chevron()
        {
            var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Small, Ui.Secondary);
            chevron.VerticalAlignment = VerticalAlignment.Center;
            return chevron;
        }
        AutomationProperties.SetName(all, SettingsPage.History.Title());
        all.Click += (_, _) => _window.Navigate(SettingsPage.History);

        // Room under the last row, so its hover stays clear of the card's 12 px corners.
        var list = new StackPanel { Padding = new Thickness(0, 0, 0, Space.S) };
        foreach (var record in records)
        {
            if (list.Children.Count > 0) list.Children.Add(new CardDivider { Inset = Space.L });
            list.Children.Add(RecentRow(record));
        }
        return SectionCard(L("最近", "Recent"), null, list, all);
    }

    private Button RecentRow(DictationRecord record)
    {
        // The text leads; when it was said and how long it took follow at the end, where they line up down the card.
        var text = Ui.Text(Formatting.OneLine(record.OutputText), TextRole.Body);
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.TextWrapping = TextWrapping.NoWrap;
        text.MaxLines = 1;
        text.VerticalAlignment = VerticalAlignment.Center;
        var meta = Ui.Text($"{Formatting.ShortStamp(record.Date)} · {Formatting.DurationLabel(record.Duration)}", TextRole.Caption, foreground: Ui.Secondary);
        meta.VerticalAlignment = VerticalAlignment.Center;
        // The copy icon shows under the pointer, and turns into a tick for a moment once clicked.
        var icon = Ui.Icon(Glyphs.Copy, IconSize.Small, Ui.Secondary);
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.Opacity = 0;

        // When it was said ends the line, flush with the title's "History ›" (WO-31), so the times line up down the card;
        // the copy glyph waits just before them.
        var grid = new Grid { ColumnSpacing = Space.S };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(IconSize.Regular) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(text);
        Grid.SetColumn(icon, 1);
        grid.Children.Add(icon);
        Grid.SetColumn(meta, 2);
        grid.Children.Add(meta);

        var button = new Button
        {
            Content = grid,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(Space.L, Space.M, Space.L, Space.M),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
        };
        AutomationProperties.SetName(button, record.OutputText);
        ToolTipService.SetToolTip(button, L("点击复制", "Click to copy"));
        var copied = false;
        button.PointerEntered += (_, _) => icon.Opacity = 1;
        button.PointerExited += (_, _) => icon.Opacity = copied ? 1 : 0;
        button.Click += (_, _) =>
        {
            TextInserter.CopyToClipboard(record.OutputText);
            copied = true;
            Ui.SetGlyph(icon, Glyphs.Completed, filled: true);
            icon.Foreground = Palette.Brush(Tint.Green);
            icon.Opacity = 1;
            var timer = DispatcherQueue.CreateTimer();
            // One feedback timing everywhere (WO-20): the tick holds as long as History's "Copied".
            timer.Interval = Motion.Feedback;
            timer.IsRepeating = false;
            timer.Tick += (_, _) =>
            {
                copied = false;
                Ui.SetGlyph(icon, Glyphs.Copy);
                icon.Foreground = Ui.Secondary;
                icon.Opacity = 0;
            };
            timer.Start();
        };
        return button;
    }

    /// <summary>
    /// A Fluent icon, in the secondary text colour unless <paramref name="foreground"/> says otherwise: one colour for every
    /// icon, so colour is left to mean state (a warning, a recording, a selection).
    /// </summary>
    internal static FontIcon IconTile(string glyph, double size = IconSize.Large, Brush? foreground = null) =>
        Ui.Icon(glyph, size, foreground ?? Ui.Secondary);

    /// <summary>"Speech $2.12 · Clean-up $2.55": what the two steps cost of <paramref name="totals"/>.</summary>
    private static string SplitText(UsageTotals totals) =>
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
    /// the card is too narrow for both (each part kept whole: it wraps only between them).
    /// </summary>
    private static TextBlock SplitLegend(UsageTotals totals)
    {
        static string Whole(string text) => text.Replace(' ', '\u00A0').Replace('-', '\u2011');
        var legend = Ui.Text("", TextRole.Caption, foreground: Ui.Secondary, wrap: true);
        legend.Inlines.Clear();
        legend.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "\u25CF\u00A0", Foreground = Brand.VoiceFillBrush });
        legend.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = Whole(L("转写", "Speech") + " " + UsageFormat.Spend(totals.TranscriptionCost)) });
        legend.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "\u2003" });
        legend.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "\u25CF\u00A0", Foreground = CleanupBrush() });
        legend.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = Whole(L("整理", "Clean-up") + " " + UsageFormat.Spend(totals.CleanupCost)) });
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
        return L($"OpenRouter 按每次请求实际扣费计算（价格表更新于 {updated}）。其他服务商按你在「模型」里填写的价格计算。",
                 $"OpenRouter requests count what OpenRouter billed for them (price list updated {updated}). Other providers use the prices you set under Models.");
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
                          ? (issue.Message, SettingsPage.Models)
                          : (L($"还没有配置 {name} 的 API Key", $"No API key for {name}"), SettingsPage.Providers));
        }
        if (!Permissions.MicrophoneGranted) items.Add((L("需要麦克风权限", "Microphone permission needed"), SettingsPage.General));
        return items;
    }

    /// <summary>
    /// Where the first current issue on <paramref name="page"/> is fixed (WO-22), or null: on-device recognition's model
    /// row (Models › Speech to text › Speech model), the provider's card (Providers), the microphone's permission row
    /// (General › Permissions › Microphone). Home's Fix and opening the window on that page land on it.
    /// </summary>
    public static SettingsAnchor? Anchor(AppSettings settings, SettingsPage page)
    {
        if (SpeechModel.SetupIssue(settings) is not null)
        {
            var anchor = settings.SpeechEngine == SpeechEngine.OnDevice
                ? new SettingsAnchor(SettingsPage.Models, L("语音转文字", "Speech to text"), L("语音模型", "Speech model"))
                : new SettingsAnchor(SettingsPage.Providers, settings.SttProvider.DisplayName());
            if (anchor.Page == page) return anchor;
        }
        if (!Permissions.MicrophoneGranted && page == SettingsPage.General)
            return new SettingsAnchor(SettingsPage.General, L("权限", "Permissions"), L("麦克风", "Microphone"));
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

    /// <summary>Three equal columns divided by hairlines: the icon in ink, the title, and a line or two under it.</summary>
    private static Border Columns()
    {
        var grid = new Grid();
        var tips = Tips();
        for (var i = 0; i < tips.Length; i++)
        {
            var (glyph, title, subtitle) = tips[i];
            if (i > 0)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var divider = new Microsoft.UI.Xaml.Shapes.Rectangle
                {
                    Width = 1,
                    Fill = Palette.Theme("DividerStrokeColorDefaultBrush"),
                    Margin = new Thickness(0, Space.L, 0, Space.L),
                    VerticalAlignment = VerticalAlignment.Stretch,
                };
                Grid.SetColumn(divider, grid.ColumnDefinitions.Count - 1);
                grid.Children.Add(divider);
            }
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var icon = Ui.Icon(glyph, IconSize.Large, Brand.InkBrush);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            var column = new StackPanel
            {
                Spacing = Space.S,
                Padding = new Thickness(Space.L),
                Children =
                {
                    icon,
                    new StackPanel
                    {
                        Spacing = 2,
                        Children =
                        {
                            Ui.Text(title, TextRole.Headline, wrap: true),
                            Ui.Text(subtitle, TextRole.Caption, foreground: Ui.Secondary, wrap: true),
                        },
                    },
                },
            };
            AutomationProperties.SetName(column, $"{title}. {subtitle}");
            Grid.SetColumn(column, grid.ColumnDefinitions.Count - 1);
            grid.Children.Add(column);
        }
        return HomePage.HomeCard(grid);
    }
}

/// <summary>
/// GitHub-style grid of the last weeks: one column per week, one square per day, shaded in amber (the voice colour) by
/// how much was dictated, today's square ringed in crimson (the caret: "you are here"). As many weeks as fit the width
/// are shown, up to a year, and the squares grow to fill the card.
/// </summary>
internal sealed class ActivityHeatmap : UserControl
{
    private const double Gap = 3;
    private const double MinCell = 11;
    private const double MaxCell = 14;
    /// <summary>The weekday labels' column, the gap after it included.</summary>
    private const double LabelWidth = Space.XXL;
    private UsageLedger? _ledger;
    private (int Weeks, double Cell) _metrics;
    /// The square under the pointer, whose day is shown in a bubble right away (tooltips take a second and are
    /// easy to miss on squares this small).
    private Border? _hovered;

    public ActivityHeatmap()
    {
        MinHeight = 7 * (MinCell + Gap) + Space.XXXL;
        SizeChanged += (_, e) =>
        {
            if (MetricsFor(e.NewSize.Width) != _metrics) Render();
        };
        // The amber is the theme's: drawn again when it changes.
        ActualThemeChanged += (_, _) => Render();
        // The "?" under the grid shows while the pointer is over the grid (it's always there for the keyboard).
        PointerEntered += (_, _) => SetPointerInside(true);
        PointerExited += (_, _) => SetPointerInside(false);
    }

    private void SetPointerInside(bool inside)
    {
        _pointerInside = inside;
        if (_help != null) _help.Revealed = inside;
    }

    private string? _firstRunCaption;

    /// <summary>
    /// Before the first dictation: the card's caption, which is then what Narrator reads for the grid, and no legend or
    /// "?" under it (every square is empty).
    /// </summary>
    public string? FirstRunCaption
    {
        get => _firstRunCaption;
        set
        {
            _firstRunCaption = value;
            MinHeight = 7 * (MinCell + Gap) + (value is null ? Space.XXXL : Space.L);
        }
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

    /// <summary>
    /// Never asks for more width than it is offered. A Grid column arranges a child at its desired width when that is
    /// wider than the column, so ActualWidth would stay at the old grid's width and a narrower window never brought
    /// the count of weeks down: the grid overflowed into the Spend card and the newest weeks fell off the right edge.
    /// Capped here, the control is arranged at the column's width, SizeChanged fires and the grid is drawn again.
    /// </summary>
    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var desired = base.MeasureOverride(availableSize);
        return double.IsFinite(availableSize.Width) ? new Windows.Foundation.Size(Math.Min(desired.Width, availableSize.Width), desired.Height) : desired;
    }

    /// <summary>
    /// For the width after the weekday labels W: weeks = clamp(⌊(W + gap) / (11 + gap)⌋, 4, 53), and
    /// cell = min(14, ⌊(W − gap·(weeks − 1)) / weeks⌋). Nothing before the control has a width.
    /// </summary>
    internal static (int Weeks, double Cell) MetricsFor(double width)
    {
        if (width <= 0) return (0, MinCell);
        var available = Math.Max(0, width - LabelWidth);
        var weeks = Math.Clamp((int)Math.Floor((available + Gap) / (MinCell + Gap)), 4, 53);
        var cell = Math.Clamp(Math.Floor((available - Gap * (weeks - 1)) / weeks), MinCell, MaxCell);
        return (weeks, cell);
    }

    private void Render()
    {
        _metrics = MetricsFor(ActualWidth);
        var (weeks, cellSize) = _metrics;
        if (_ledger is null || weeks == 0)
        {
            Content = null;
            return;
        }
        var firstWeekday = (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        var today = UsageStore.Today;
        var columns = _ledger.Heatmap(today, weeks, firstWeekday);
        var radius = new CornerRadius(cellSize / 4);
        var theme = Brand.ThemeOf(this);
        var highContrast = Brand.HighContrast;

        var grid = new Grid { ColumnSpacing = Gap, RowSpacing = Gap };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth - Gap) });
        for (var i = 0; i < columns.Count; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(cellSize) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var i = 0; i < 7; i++) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(cellSize) });

        // Weekday labels on alternate rows, like GitHub.
        for (var row = 1; row < 7; row += 2)
        {
            var label = Ui.Text(WeekdayName((firstWeekday + row) % 7), TextRole.Caption, foreground: Ui.Secondary);
            label.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(label, row + 1);
            grid.Children.Add(label);
        }

        var lastMonth = -1;
        for (var week = 0; week < columns.Count; week++)
        {
            var first = columns[week][0].Date;
            // Month names above the first week that starts in that month (skipped when too close to the edge).
            if (first.Month != lastMonth && week < columns.Count - 2)
            {
                if (lastMonth != -1 || first.Day <= 7)
                {
                    var month = Ui.Text(MonthName(first.Month), TextRole.Caption, foreground: Ui.Secondary);
                    Grid.SetColumn(month, week + 1);
                    Grid.SetColumnSpan(month, Math.Min(4, columns.Count - week));
                    grid.Children.Add(month);
                }
                lastMonth = first.Month;
            }
            for (var day = 0; day < 7; day++)
            {
                var cell = columns[week][day];
                if (cell.IsFuture) continue;
                var square = new Border { CornerRadius = radius, Background = Shade(cell.Level, theme, highContrast) };
                if (cell.Date == today)
                {
                    // Today: a 1.5 px crimson ring inside the square, whatever its shade.
                    square.BorderBrush = Brand.CaretBrush;
                    square.BorderThickness = new Thickness(1.5);
                }
                var row = day;
                square.PointerEntered += (_, _) => ShowBubble(square, cell, row, cellSize);
                square.PointerExited += (_, _) =>
                {
                    if (_hovered != square) return;
                    _hovered = null;
                    _bubble.Visibility = Visibility.Collapsed;
                };
                Grid.SetRow(square, day + 1);
                Grid.SetColumn(square, week + 1);
                grid.Children.Add(square);
            }
        }

        var legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gap, HorizontalAlignment = HorizontalAlignment.Right };
        // A StackPanel has no automation peer, so its texts are hidden one by one; the squares (Borders) have none.
        var less = Ui.Text(L("少", "Less"), TextRole.Caption, foreground: Ui.Secondary);
        AutomationProperties.SetAccessibilityView(less, AccessibilityView.Raw);
        less.Margin = new Thickness(0, 0, Gap, 0);
        less.VerticalAlignment = VerticalAlignment.Center;
        legend.Children.Add(less);
        for (var level = 0; level <= 4; level++)
        {
            legend.Children.Add(new Border
            {
                Width = cellSize, Height = cellSize, CornerRadius = radius, Background = Shade(level, theme, highContrast),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        var more = Ui.Text(L("多", "More"), TextRole.Caption, foreground: Ui.Secondary);
        more.Margin = new Thickness(Gap, 0, 0, 0);
        more.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAccessibilityView(more, AccessibilityView.Raw);
        legend.Children.Add(more);

        // One element for Narrator, the summary, instead of an unnamed square per day; the same summary behind a "?"
        // for the keyboard (the grid can't take focus), shown while the pointer is over the grid like a row's "?".
        var summary = _firstRunCaption ?? Summary(ActivitySummary.Of(columns));
        var help = new HelpTip(summary, L("活跃度", "Activity")) { Revealed = _pointerInside, HorizontalAlignment = HorizontalAlignment.Left };
        _help = _firstRunCaption is null ? help : null;
        var footer = new Grid { Children = { help, legend } };

        _bubble.Visibility = Visibility.Collapsed;
        _hovered = null;
        if (_overlay.Parent is Panel previous) previous.Children.Remove(_overlay);
        var host = new SummaryHost { Content = new Grid { Children = { grid, _overlay } } };
        AutomationProperties.SetName(host, summary);
        // A transparent fill, so the pointer between two squares is still over the grid (the "?" doesn't flicker).
        var content = new StackPanel
        {
            Spacing = Space.S,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            Children = { host },
        };
        if (_firstRunCaption is null) content.Children.Add(footer);
        Content = content;
    }

    private HelpTip? _help;
    private bool _pointerInside;

    /// <summary>
    /// "Activity, last 22 weeks: 141 dictations on 63 days; most on Tuesday": what the grid shows, for Narrator and the
    /// "?" (<see cref="ActivitySummary"/>).
    /// </summary>
    internal static string Summary(ActivitySummary summary)
    {
        var weeks = UsageFormat.Count(summary.Weeks);
        var total = UsageFormat.Count(summary.Dictations);
        var days = UsageFormat.Count(summary.Days);
        var text = (summary.Dictations, summary.Days) switch
        {
            (0, _) => L($"活跃度，最近 {weeks} 周：还没有听写", $"Activity, last {weeks} weeks: no dictations yet"),
            (1, _) => L($"活跃度，最近 {weeks} 周：1 天，1 次听写", $"Activity, last {weeks} weeks: 1 dictation on 1 day"),
            (_, 1) => L($"活跃度，最近 {weeks} 周：1 天，{total} 次听写", $"Activity, last {weeks} weeks: {total} dictations on 1 day"),
            _ => L($"活跃度，最近 {weeks} 周：{days} 天，{total} 次听写", $"Activity, last {weeks} weeks: {total} dictations on {days} days"),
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

    private readonly TextBlock _bubbleText = BubbleText();
    private readonly Border _bubble = new()
    {
        Padding = new Thickness(Space.S, Space.XS, Space.S, Space.XS),
        CornerRadius = new CornerRadius(Radius.Overlay),
        BorderThickness = new Thickness(1),
        Visibility = Visibility.Collapsed,
    };
    private readonly Canvas _overlay = new() { IsHitTestVisible = false };

    /// <summary>The bubble's text: the Caption role, a weight heavier.</summary>
    private static TextBlock BubbleText()
    {
        var text = Ui.Text("", TextRole.Caption);
        text.FontWeight = FontWeights.Medium;
        return text;
    }

    /// The hovered day's date, dictations and words, above the square (below it in the top rows).
    private void ShowBubble(Border square, HeatmapCell cell, int row, double cellSize)
    {
        if (_bubble.Child == null)
        {
            _bubble.Child = _bubbleText;
            _bubble.Background = Palette.Resource<Brush>("AcrylicInAppFillColorDefaultBrush", Palette.Theme("CardBackgroundFillColorDefaultBrush"));
            _bubble.BorderBrush = Palette.Resource<Brush>("SurfaceStrokeColorFlyoutBrush", Palette.Theme("CardStrokeColorDefaultBrush"));
            _overlay.Children.Add(_bubble);
        }
        _hovered = square;
        _bubbleText.Text = Tooltip(cell);
        _bubble.Visibility = Visibility.Visible;
        _bubble.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = _bubble.DesiredSize;
        var at = square.TransformToVisual(_overlay).TransformPoint(new Windows.Foundation.Point(0, 0));
        Canvas.SetLeft(_bubble, Math.Clamp(at.X + cellSize / 2 - size.Width / 2, 0, Math.Max(0, _overlay.ActualWidth - size.Width)));
        Canvas.SetTop(_bubble, row < 3 ? at.Y + cellSize + 6 : at.Y - size.Height - 6);
    }

    private static string Tooltip(HeatmapCell cell)
    {
        var date = DateLabel(cell.Date);
        if (cell.Dictations == 0) return L($"{date}：没有听写", $"{date}: no dictation");
        var words = UsageFormat.Count(cell.Words);
        return cell.Dictations == 1
            ? L($"{date}：1 次听写 · {words} 字", $"{date}: 1 dictation · {words} words")
            : L($"{date}：{cell.Dictations} 次听写 · {words} 字", $"{date}: {cell.Dictations} dictations · {words} words");
    }

    /// <summary>
    /// Empty days a faint neutral, busier days the amber ramp (<see cref="Brand.Heat1"/>…<see cref="Brand.Heat3"/> in
    /// <paramref name="theme"/>, opaque so that they stay amber in Dark) up to the voice colour itself. The legend draws
    /// the same five. High contrast has no Brand colours: there the levels stay the system's colour, faded, as before.
    /// </summary>
    public static Brush Shade(int level, ElementTheme theme, bool highContrast) => level switch
    {
        0 => Faded(Ui.Primary, 0.07),
        1 => highContrast ? Faded(Brand.VoiceFillBrush, 0.3) : Brand.Brush(Brand.Heat1, theme),
        2 => highContrast ? Faded(Brand.VoiceFillBrush, 0.5) : Brand.Brush(Brand.Heat2, theme),
        3 => highContrast ? Faded(Brand.VoiceFillBrush, 0.75) : Brand.Brush(Brand.Heat3, theme),
        _ => Faded(Brand.VoiceFillBrush, 1),
    };

    /// <summary>A new brush in <paramref name="brush"/>'s colour at <paramref name="opacity"/>: a theme's brush is shared, and isn't faded in place.</summary>
    internal static SolidColorBrush Faded(Brush brush, double opacity) =>
        new(brush is SolidColorBrush solid ? solid.Color : Brand.Of(Brand.VoiceFill, ElementTheme.Light)) { Opacity = opacity * ((brush as SolidColorBrush)?.Opacity ?? 1) };

    // Labels in the UI language: "Sep" / "9月", "Mon" / "周一", "Sep 28" / "9月28日".
    private static DateTimeFormatInfo Dates => Localization.Resolved.Culture().DateTimeFormat;

    private static string MonthName(int month) => Dates.AbbreviatedMonthNames[month - 1];

    private static string WeekdayName(int weekday) => Dates.AbbreviatedDayNames[weekday];

    private static string DateLabel(DateOnly day) => day.ToString(Dates.MonthDayPattern.Replace("MMMM", "MMM"), Dates);
}

/// <summary>
/// The last 30 days as bars, one a day ending today, scaled to the busiest of them, as Screen Time draws a week: a day
/// with words in the heatmap's middle amber (<see cref="Brand.Heat2"/>), today in full amber (its top shade), a day
/// without a 2 px stub so the baseline reads, and a dashed line at the average of the days with words. No numbers on the
/// chart; "Last 30 days" under it. Narrator reads it as one picture named "Last 30 days: 18,240 words, 412 today". The
/// numbers are written here rather than as design tokens (WO-16): 56 px tall, 3 px gaps, bars at most 10 px wide with
/// Fluent's smallest radius (2).
/// </summary>
internal sealed class TrendChart : UserControl
{
    public const int Days = 30;
    /// <summary>The narrowest the chart's column may be; below it the chart is left out.</summary>
    public const double NarrowestColumn = 160;
    private const double ChartHeight = 56;
    private const double Gap = 3;
    private const double MaxBar = 10;
    private const double BarRadius = 2;
    private const double Stub = 2;
    private readonly int[] _words;
    private readonly Canvas _bars = new() { Height = ChartHeight };

    public TrendChart(int[] words)
    {
        _words = words;
        IsTabStop = false;
        var label = Ui.Text(L("最近 30 天", "Last 30 days"), TextRole.Caption, foreground: Ui.Secondary);
        label.HorizontalAlignment = HorizontalAlignment.Right;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        Content = new StackPanel { Spacing = Space.XS, Children = { _bars, label } };
        var total = UsageFormat.Count(words.Sum());
        var today = UsageFormat.Count(words.Length > 0 ? words[^1] : 0);
        AutomationProperties.SetName(this, L($"最近 30 天：{total} 字，今天 {today} 字", $"Last 30 days: {total} words, {today} today"));
        SizeChanged += (_, e) =>
        {
            if (e.NewSize.Width != e.PreviousSize.Width) Render(e.NewSize.Width);
        };
        // The amber is the theme's: drawn again when it changes.
        ActualThemeChanged += (_, _) => Render(ActualWidth);
    }

    /// <summary>The bars, each (width − 29 × 3) / 30 wide up to 10 px and then set against the trailing edge, with the average line across them.</summary>
    private void Render(double width)
    {
        _bars.Children.Clear();
        if (width <= 0 || _words.Length == 0) return;
        var count = _words.Length;
        var bar = Math.Clamp((width - Gap * (count - 1)) / count, 1, MaxBar);
        var span = bar * count + Gap * (count - 1);
        var left = Math.Max(0, width - span);
        var busiest = Math.Max(1, _words.Max());
        var radius = Math.Min(BarRadius, bar / 2);
        var theme = Brand.ThemeOf(this);
        var highContrast = Brand.HighContrast;
        for (var i = 0; i < count; i++)
        {
            var words = _words[i];
            var height = words > 0 ? Math.Max(Stub, Math.Round(ChartHeight * words / busiest)) : Stub;
            var rectangle = new Microsoft.UI.Xaml.Shapes.Rectangle
            {
                Width = bar,
                Height = height,
                RadiusX = radius,
                RadiusY = radius,
                // A day without words in the heatmap's empty shade (the primary text colour at 7 %): Fluent's tertiary
                // control fill is all but invisible on a card.
                Fill = words <= 0 ? ActivityHeatmap.Faded(Ui.Primary, 0.07)
                    : i == count - 1 ? ActivityHeatmap.Shade(4, theme, highContrast)
                    : ActivityHeatmap.Shade(2, theme, highContrast),
            };
            Canvas.SetLeft(rectangle, left + i * (bar + Gap));
            Canvas.SetTop(rectangle, ChartHeight - height);
            _bars.Children.Add(rectangle);
        }
        var active = _words.Where(words => words > 0).ToArray();
        if (active.Length == 0) return;
        // On a pixel's centre, so the 1 px dashes are crisp.
        var y = Math.Floor(ChartHeight - ChartHeight * active.Average() / busiest) + 0.5;
        _bars.Children.Add(new Microsoft.UI.Xaml.Shapes.Line
        {
            X1 = left,
            X2 = left + span,
            Y1 = y,
            Y2 = y,
            Stroke = ActivityHeatmap.Faded(Ui.Secondary, 0.5),
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 3, 3 },
        });
    }

    /// <summary>One element for Narrator, a picture named by the summary, instead of its label and 30 unnamed bars.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(TrendChart owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override IList<AutomationPeer> GetChildrenCore() => new List<AutomationPeer>();

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => nameof(TrendChart);
    }
}
