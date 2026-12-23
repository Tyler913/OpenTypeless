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
/// The first page (round 9, "Ember Stage" §4.2). In use it opens on the stage band: how to dictate, the time dictating
/// saved in hero figures and the last 30 days beside it. Under it, four stat tiles (words, speed, dictations, this
/// month's spend with the rest of the spend a click away), a year of activity (round 10: right under the tiles, so the
/// default window shows the whole grid without scrolling), the last few dictations, and the four modes as switches.
/// Before the first dictation the band holds the setup checklist instead of figures, and a box to try the key in, how
/// the key works and the modes follow; the activity grid waits for the first dictation.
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
    /// <summary>The Recent card as drawn, to replace alone when only it changed; null when there's none.</summary>
    private Border? _recentCard;
    /// <summary>Whether the page is laid out for a wide window (WO-106); null before the first fit.</summary>
    private bool? _wide;
    /// <summary>The mode tiles as drawn, whose switches and captions follow the settings in place.</summary>
    private readonly Dictionary<HomeMode, ModeTile> _modeTiles = new();
    /// <summary>The speaker's own modes' tiles, by name: where Back from a mode's page puts the focus (WO-194).</summary>
    private readonly Dictionary<string, ModeTile> _customTiles = [];
    /// <summary>True while the mode switches are set from the settings, so their Toggled doesn't write them back.</summary>
    private bool _updatingModes;
    /// <summary>Whether the caret rule has blinked in this session: once, the first time Home appears.</summary>
    private static bool s_caretBlinked;

    /// <summary>
    /// The page frame Home and History share (WO-39): a column at most 960 wide plus the page's 36 px margins, centred in
    /// a wide window, so a page's title stands at the same place on both and switching pages doesn't move it.
    /// </summary>
    internal const double FrameWidth = 960 + 2 * 36;
    /// <summary>
    /// Home's column in a window wider than History's <see cref="HistoryPage.WideWindow"/> (WO-106): the frame goes, the
    /// hero, the figures, the modes and the rest stand at most this wide, centred, the mode tiles as many across as each
    /// gets its least width (3 × 2 here). As macOS' <c>PageFrame.wideMaxWidth</c>.
    /// </summary>
    internal const double WideMaxWidth = 1200;
    /// <summary>Under this page width the tiles go two by two and the 30-day bars move under the hero figure.</summary>
    internal const double NarrowWidth = 760;
    /// <summary>The stage band's least height.</summary>
    private const double StageMinHeight = 176;
    /// <summary>The first-run checklist's column in the stage band.</summary>
    private const double ChecklistWidth = 300;
    /// <summary>The first-run intro's line beside the checklist: it wraps at this width.</summary>
    private const double IntroLineWidth = 300;

    public HomePage(SettingsWindow window, SessionController? controller = null) : base(SettingsPage.Home, maxWidth: FrameWidth, showsTitle: false)
    {
        _window = window;
        _controller = controller;
        Body.Spacing = Space.L;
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
        // Only a crossing of the wide window's width lays the page out again (WO-106).
        SizeChanged += (_, _) => FitWidth();
        _prices.RefreshIfStale(TimeSpan.FromHours(1));
    }

    /// <summary>
    /// The page's frame for the window's width (WO-106): in a window wider than <see cref="HistoryPage.WideWindow"/>, no
    /// frame; every part, the modes too, at most <see cref="WideMaxWidth"/>, centred (an element's own MaxWidth centres it
    /// in the stack), so the mode tiles share the cards' edges (3.16.0: across the page's width they stood outside them).
    /// Else the 960 frame, as before. <paramref name="force"/> after a redraw, whose new parts have no width of their own yet.
    /// </summary>
    private void FitWidth(bool force = false)
    {
        var wide = XamlRoot is { } root && root.Size.Width > HistoryPage.WideWindow;
        if (!force && wide == _wide) return;
        _wide = wide;
        if (Body.Parent is FrameworkElement frame) frame.MaxWidth = wide ? double.PositiveInfinity : FrameWidth;
        foreach (var child in Body.Children)
        {
            if (child is FrameworkElement part) part.MaxWidth = wide ? WideMaxWidth : double.PositiveInfinity;
        }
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
    /// changes: its record being created, recording and processing). When only the Recent list changed (a transcript
    /// saved while it's cleaned up), that card alone is replaced; anything else is drawn anew, the Try-it card kept.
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
    /// The Recent card drawn anew in its place. False, drawing nothing, when there was none or there's none now: the page
    /// is then drawn whole, so the card comes and goes in its place under the activity grid.
    /// </summary>
    private bool ReplaceRecent()
    {
        var index = _recentCard is { } old ? Body.Children.IndexOf(old) : -1;
        if (index < 0) return false;
        if (Recent() is not { } card) return false;
        Body.Children.RemoveAt(index);
        Body.Children.Insert(index, card);
        _recentCard = card;
        FitWidth(force: true);
        return true;
    }

    /// <summary>
    /// What Home draws, as text: the Recent list, and the rest (the figures, the trend, the activity grid's days, the
    /// spend, the notices, the language and the theme) apart, so that a change of Recent alone can be drawn without the
    /// rest. Equal keys draw the same page. The modes follow the settings in place (<see cref="UpdateModes"/>).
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
            // Every day the activity grid and the 30-day bars could show, and the figures with the spend and the limit.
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
        foreach (var record in _history.Records.Where(r => r.OutputText.Length > 0).Take(RecentRows))
        {
            recent.Append(record.Id).Append('\u001E').Append(record.OutputText).Append('\u001E')
                .Append(record.Date.ToUnixTimeMilliseconds()).Append('\u001E').Append(record.Duration).Append('\u001F');
        }
        return (recent.ToString(), rest.ToString());
    }

    /// <summary>A dictation started, or is being processed, or ended: the Try-it card's mark follows.</summary>
    private void OnSessionChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        if (_tryMark != null) _tryMark.Child = TryItMark(_controller?.State ?? SessionPhase.Idle);
    });

    /// <summary>
    /// A key entered, the engine changed, another shortcut: the headline and the setup notices follow. A mode turned on
    /// or off (here or on its page) moves its switch; anything else Home shows is looked at with the next burst.
    /// </summary>
    private void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => DispatcherQueue.TryEnqueue(() =>
    {
        // The speaker's own modes (WO-125) are tiles of their own: made, deleted, renamed or turned on or off, the grid is
        // drawn again.
        if (IssuesKey() != _issuesShown || e.PropertyName is null or nameof(AppSettings.Hotkey) or nameof(AppSettings.CustomModes)
            or nameof(AppSettings.CustomModeSlots))
        {
            Render();
            return;
        }
        if (e.PropertyName is nameof(AppSettings.TranslationEnabled) or nameof(AppSettings.TranslationChord)
            or nameof(AppSettings.TranslationLanguage) or nameof(AppSettings.TranslationOtherLanguage)
            or nameof(AppSettings.CommandModeEnabled) or nameof(AppSettings.CommandChord)
            or nameof(AppSettings.LivePreview) or nameof(AppSettings.LearnStyle) or nameof(AppSettings.Shortcuts))
        {
            // A custom mode's tile says its key (WO-125): drawn again when the keys change.
            if (e.PropertyName == nameof(AppSettings.Shortcuts) && _settings.CustomModes.Any(m => m.IsOn))
            {
                Render();
                return;
            }
            UpdateModes();
            return;
        }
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
        FitWidth(force: true);
    }

    private void Draw(List<UIElement> body)
    {
        var ledger = _usage.Ledger;
        var today = UsageStore.Today;
        _recentCard = null;
        _modeTiles.Clear();
        _customTiles.Clear();
        _issuesShown = IssuesKey();

        if (ledger.IsEmpty)
        {
            // Before the first dictation the band says how, and what still stands in the way, as a checklist.
            body.Add(StageBand(FirstRunStage()));
        }
        else
        {
            // What still stands in the way of a dictation, each with the page that fixes it, in the panel's own notice.
            foreach (var (text, page) in SetupIssues.Current(_settings))
            {
                var fix = new Button { Content = L("设置", "Fix") };
                fix.Click += (_, _) => Fix(page);
                body.Add(WarningNotice.Make(Glyphs.Warning, text, fix));
            }
        }

        // Before the first dictation: somewhere to try the key right here, and what it does.
        if (ledger.IsEmpty || _openedEmpty) body.Add(TryItCard());
        if (ledger.IsEmpty)
        {
            body.Add(DictationTips.Make(columns: true));
        }
        else
        {
            var all = ledger.Totals();
            var todayTotals = ledger.Today(today);
            var month = ledger.Month(today);
            var wpm = _settings.TypingWordsPerMinute;
            var streaks = ledger.Streaks(today);
            // Words per day over the last 30 days, oldest first: the last is today.
            var trend = Enumerable.Range(0, TrendChart.Days)
                .Select(i => ledger.Day(today.AddDays(i - (TrendChart.Days - 1)))?.Words ?? 0)
                .ToArray();
            body.Add(StageBand(InUseStage(all, wpm, trend)));
            // 3.0 (the owner's ask): the four figures and the activity grid share one row, cut at the golden ratio, the
            // figures two by two in the smaller part on the left, the grid in the larger on the right; one under the other
            // (the figures as a strip) where the row is too narrow, as macOS' GoldenRow. A new heatmap on every render: XAML
            // refuses (E_INVALIDARG) to put an element into a second card, and one thrown from a dispatcher callback (a new
            // price list, a finished dictation) ends the app with 0xC000027B.
            // The card is as tall as the figures beside it. WO-139: the grid Space.M under the title (the header's Space.S
            // and Space.XS more), its squares as big as the width and the height both allow; any height left over at the
            // largest square goes under the grid, not above it (3.19.0 centred it, a ~50 px band over the months).
            var heatmap = new ActivityHeatmap
            {
                Margin = new Thickness(Space.L, Space.XS, Space.L, Space.L), Ledger = ledger, VerticalAlignment = VerticalAlignment.Stretch,
            };
            // The legend at the header's end (§4.2), so the grid ends the card.
            body.Add(GoldenRow(StatTiles(all, todayTotals, month, wpm),
                               SectionCard(L("活跃度", "Activity"), null, heatmap, ActivityHeatmap.Legend(Brand.ThemeOf(this)),
                                           caption: StreakLine(streaks))));
            // WO-210: once, to someone who dictates and has no mode of their own.
            if (OffersMode(all)) body.Add(TeachRow());
            // Then Recent (WO-39's five rows).
            _recentCard = Recent();
            if (_recentCard is { } recent) body.Add(recent);
            if (all.Unpriced > 0)
            {
                var button = new Button { Content = L("设置价格", "Set prices") };
                button.Click += (_, _) => _window.Navigate(SettingsPage.AI);
                body.Add(new NoticeBar(Glyphs.Warning, Tint.Orange,
                    L($"有 {all.Unpriced} 次请求的模型没有价格，没有计入花费。", $"{all.Unpriced} requests used a model with no price, so they aren't in the spend."),
                    button));
            }
        }

        body.Add(ModesRow(legend: !ledger.IsEmpty));
    }

    /// <summary>"7-day streak · Longest streak 31 days", or the longest alone while no streak runs: the activity card's caption.</summary>
    internal static string StreakLine((int Current, int Longest) streaks)
    {
        var longest = L($"最长连续 {streaks.Longest} 天", $"Longest streak {streaks.Longest} days");
        if (streaks.Current <= 0) return longest;
        return L($"连续 {streaks.Current} 天", $"{streaks.Current}-day streak") + " · " + longest;
    }

    /// <summary>Straight to the setting that fixes an issue (WO-22): the permission's row, the provider's card, the model's row.</summary>
    private void Fix(SettingsPage page)
    {
        if (SetupIssues.Anchor(_settings, page) is { } anchor) _window.Land(anchor);
        else _window.Navigate(page);
    }

    // MARK: Stage band

    /// <summary>
    /// Home's stage band (round 9): the first card, at least 176 tall, with the voice colour's wash (stage.tint) from its
    /// top-left corner: in Light a linear wash, 40 % of it halfway and clear at 60 % of the width (round 9b: one long
    /// ramp stepped in visible diagonal bands); in Dark a round glow at 12 %, clear 45 % of the width out from the corner
    /// (a linear wash over the dark card read as an olive-brown film). High contrast keeps the card's plain fill. The band
    /// is made again when the theme changes, so the wash follows it.
    /// </summary>
    private Border StageBand(UIElement content)
    {
        var holder = new Grid { MinHeight = StageMinHeight };
        if (!Brand.HighContrast)
        {
            // Inside the card's 1 px border.
            var corner = Math.Max(0, CardRadius - 1);
            var wash = new Border { IsHitTestVisible = false, CornerRadius = new CornerRadius(corner) };
            if (Brand.ThemeOf(this) == ElementTheme.Dark)
            {
                var tint = Brand.StageTint.Dark;
                var glow = new RadialGradientBrush
                {
                    Center = new Windows.Foundation.Point(0, 0),
                    GradientOrigin = new Windows.Foundation.Point(0, 0),
                    RadiusX = StageGlowReach,
                    RadiusY = StageGlowReach,
                };
                glow.GradientStops.Add(new GradientStop { Color = Brand.Rgb(tint, StageGlowOpacity), Offset = 0 });
                glow.GradientStops.Add(new GradientStop { Color = Brand.Rgb(tint, 0), Offset = 1 });
                wash.Background = glow;
                // A round glow: its radius is a share of the width, so its height is set to the same length.
                wash.SizeChanged += (_, e) =>
                {
                    if (e.NewSize.Width > 0 && e.NewSize.Height > 0) glow.RadiusY = StageGlowReach * e.NewSize.Width / e.NewSize.Height;
                };
            }
            else
            {
                var tint = Brand.StageTint.Light;
                var opacity = Brand.StageTint.LightOpacity;
                wash.Background = new LinearGradientBrush
                {
                    StartPoint = new Windows.Foundation.Point(0, 0),
                    EndPoint = new Windows.Foundation.Point(0.6, 0.5),
                    GradientStops =
                    {
                        new GradientStop { Color = Brand.Rgb(tint, opacity), Offset = 0 },
                        new GradientStop { Color = Brand.Rgb(tint, opacity * 0.4), Offset = 0.5 },
                        new GradientStop { Color = Brand.Rgb(tint, 0), Offset = 1 },
                    },
                };
            }
            holder.Children.Add(wash);
        }
        holder.Children.Add(new Border { Padding = new Thickness(Card.FeaturePadding), Child = content });
        return HomeCard(holder);
    }

    /// <summary>The Dark glow's opacity, and how far out it reaches as a share of the band's width.</summary>
    private const double StageGlowOpacity = 0.12;
    private const double StageGlowReach = 0.45;

    /// <summary>
    /// "Hold [Fn] and speak": how to dictate, with the shortcut's keys as they are on the keyboard. The hands-free and
    /// Esc hint is its tooltip and Narrator's help text (WO-33). Scaled down whole when its column is narrower than the
    /// line, as macOS's minimumScaleFactor does: never clipped, never larger.
    /// </summary>
    private Viewbox HotkeyLine(TextRole role)
    {
        TextBlock Word(string text)
        {
            var block = Ui.Text(text, role);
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
        var fitted = new Viewbox
        {
            Child = line,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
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
                Children = { Ui.Icon(Glyphs.Page, IconSize.Medium), Ui.Text(L("打开草稿本", "Open Scratchpad"), TextRole.Body) },
            },
        };
        AutomationProperties.SetName(open, L("打开草稿本", "Open Scratchpad"));
        open.Click += (_, _) => ScratchpadWindow.Open();
        return open;
    }

    /// <summary>
    /// The band in use: the hotkey line, "Time saved" with its "?" over the hero figure and the caret rule; the last 30
    /// days as bars on the right, 320 wide, Open Scratchpad above them. Where the band can't hold the bars beside the
    /// figure (the window near its minimum, a long figure) they go under it.
    /// </summary>
    private Grid InUseStage(UsageTotals all, int wpm, int[] trend)
    {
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
        var hero = new StackPanel { Spacing = Space.XS, Children = { title, value, CaretRule() } };
        var left = new StackPanel { Spacing = Space.M, Children = { HotkeyLine(TextRole.Title2), hero } };

        var scratchpad = ScratchpadButton();
        var chart = new TrendChart(trend) { Width = TrendChart.ColumnWidth, VerticalAlignment = VerticalAlignment.Bottom };
        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
            RowDefinitions =
            {
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = GridLength.Auto },
            },
        };
        Grid.SetColumn(scratchpad, 1);
        grid.Children.Add(left);
        grid.Children.Add(scratchpad);
        grid.Children.Add(chart);
        var wide = (bool?)null;
        void Fit(double width)
        {
            if (width <= 0) return;
            left.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            var room = width - left.DesiredSize.Width - Space.XL;
            var fits = room >= TrendChart.ColumnWidth;
            // Beside the figure the bars take the room it leaves, 320 to 560 (round 9b: at 1600 the band had 420 px of
            // nothing between them); under it, as wide as the band up to 560, from its left edge. Always a width: the
            // bars' Canvas asks for none, so without one the chart shrank to its label and the bars to 1 px (round 9b).
            chart.Width = fits ? Math.Min(TrendChart.MaxColumnWidth, room) : Math.Min(TrendChart.MaxColumnWidth, width);
            if (wide == fits) return;
            wide = fits;
            grid.ColumnSpacing = fits ? Space.XL : Space.S;
            grid.RowSpacing = fits ? 0 : Space.L;
            Grid.SetRow(chart, fits ? 0 : 1);
            Grid.SetColumn(chart, fits ? 1 : 0);
            Grid.SetColumnSpan(chart, fits ? 1 : 2);
            chart.HorizontalAlignment = fits ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            // Beside the figure the bars share the column with Open Scratchpad above them: room kept for it.
            chart.Margin = fits ? new Thickness(0, Space.XXL + Space.S, 0, 0) : new Thickness(0);
        }
        Fit(Body.ActualWidth - 2 * Card.FeaturePadding);
        if (wide is null) Fit(NarrowWidth);
        grid.SizeChanged += (_, e) => Fit(e.NewSize.Width);
        return grid;
    }

    /// <summary>
    /// The caret rule, 24 × 3 under the hero figure: the mark's caret laid on its side. On Home's first appearance in a
    /// session it blinks twice (0.53 s on, 0.53 s off, as a text caret), then stays; with animations off it just stays.
    /// </summary>
    private Border CaretRule()
    {
        var caret = new Border
        {
            Width = Space.XL,
            Height = 3,
            CornerRadius = new CornerRadius(1.5),
            Background = Brand.CaretBrush,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, Space.XS, 0, 0),
        };
        AutomationProperties.SetAccessibilityView(caret, AccessibilityView.Raw);
        if (s_caretBlinked || Motion.Reduced || UISnapshots.Active) return caret;
        caret.Loaded += (_, _) =>
        {
            if (s_caretBlinked) return;
            s_caretBlinked = true;
            var step = 0;
            var timer = DispatcherQueue.CreateTimer();
            timer.Interval = TimeSpan.FromMilliseconds(530);
            timer.IsRepeating = true;
            timer.Tick += (_, _) =>
            {
                step++;
                caret.Opacity = step % 2 == 0 ? 1 : 0;
                if (step >= 4) timer.Stop();
            };
            timer.Start();
        };
        return caret;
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
        var intro = new StackPanel { Spacing = Space.S, Children = { HotkeyLine(TextRole.Title), line, scratchpad } };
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
        Fit(Body.ActualWidth > 0 ? Body.ActualWidth - 2 * Card.FeaturePadding : NarrowWidth);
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

    // MARK: Stat tiles

    /// <summary>
    /// The tiles side by side in as many columns as fit, at most <see cref="RowFit.TileMostColumns"/> (WO-132), full rows
    /// first (six: 3 across; eight or twelve: 4), none narrower than <paramref name="minCell"/> more than two across (WO-63:
    /// a mode title two lines can't hold), two across where the page is narrower than <see cref="NarrowWidth"/>; 16
    /// apart, each row as tall as its tallest. As macOS' TileGrid; both count with <see cref="RowFit.TileColumns"/>.
    /// </summary>
    internal static int TileColumns(int count, double width, double minCell) => RowFit.TileColumns(width, count, minCell);

    /// <summary>
    /// The tiles in <see cref="TileColumns"/> equal star columns, laid out again as the page's width changes. The columns
    /// share the whole width, so the grid always runs to the column's right edge, as the cards above it do (3.18.0 capped
    /// the tiles at 320 and left a hole at wide). With a <paramref name="holder"/> (the panel the grid is put in), the
    /// grid's Width is the holder's and its columns are counted from it (WO-132): a grid measured from its own width took
    /// its star columns' content widths (237, 250 and 304 in 3.18.0).
    /// </summary>
    private static Grid TileGrid(IReadOnlyList<FrameworkElement> tiles, double startWidth, double minCell = 0, FrameworkElement? holder = null)
    {
        var grid = new Grid { ColumnSpacing = Space.L, RowSpacing = Space.L };
        foreach (var tile in tiles) grid.Children.Add(tile);
        var shown = 0;
        void Lay(double width)
        {
            if (width <= 0) return;
            var columns = TileColumns(tiles.Count, width, minCell);
            if (columns == shown) return;
            shown = columns;
            grid.ColumnDefinitions.Clear();
            grid.RowDefinitions.Clear();
            for (var c = 0; c < columns; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (var r = 0; r < (tiles.Count + columns - 1) / columns; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var i = 0; i < tiles.Count; i++)
            {
                Grid.SetRow(tiles[i], i / columns);
                Grid.SetColumn(tiles[i], i % columns);
            }
        }
        Lay(startWidth > 0 ? startWidth : NarrowWidth);
        if (holder is null)
        {
            grid.SizeChanged += (_, e) => Lay(e.NewSize.Width);
            return grid;
        }
        // The holder is stretched across the page's column, so its width is the column's, never the grid's content's:
        // setting the grid's Width from it can't loop.
        void Hold(double width)
        {
            if (width <= 0) return;
            var inner = Math.Max(0, width - grid.Margin.Left - grid.Margin.Right);
            if (double.IsNaN(grid.Width) || Math.Abs(grid.Width - inner) > 0.5) grid.Width = inner;
            Lay(inner);
        }
        holder.SizeChanged += (_, e) => Hold(e.NewSize.Width);
        if (startWidth > 0) Hold(startWidth);
        return grid;
    }

    /// <summary>Under this width <see cref="GoldenRow"/> stacks its two parts (macOS' <c>GoldenRow.sideBySideFrom</c>).</summary>
    internal const double GoldenRowFrom = 720;
    /// <summary>φ: the second part of <see cref="GoldenRow"/> is this many times the first.</summary>
    private const double Golden = 1.618;
    /// <summary>Under this width the stat tiles stand two by two (beside the activity grid; macOS' <c>StatTilesMetrics.gridUnder</c>).</summary>
    internal const double StatGridUnder = 480;

    /// <summary>
    /// Two parts side by side, cut at the golden ratio (3.0): the first 1 / φ² of the width (38.2 %), the second the rest,
    /// both as tall as the taller; one under the other, full width, under <see cref="GoldenRowFrom"/>.
    /// </summary>
    private static Grid GoldenRow(FrameworkElement first, FrameworkElement second)
    {
        var grid = new Grid { ColumnSpacing = Space.L, RowSpacing = Space.L, Children = { first, second } };
        bool? shown = null;
        void Lay(double width)
        {
            if (width <= 0) return;
            var side = width >= GoldenRowFrom;
            if (shown == side) return;
            shown = side;
            grid.ColumnDefinitions.Clear();
            grid.RowDefinitions.Clear();
            if (side)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Golden, GridUnitType.Star) });
                Grid.SetRow(first, 0);
                Grid.SetColumn(first, 0);
                Grid.SetRow(second, 0);
                Grid.SetColumn(second, 1);
            }
            else
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(first, 0);
                Grid.SetColumn(first, 0);
                Grid.SetRow(second, 1);
                Grid.SetColumn(second, 0);
            }
        }
        Lay(GoldenRowFrom);
        grid.SizeChanged += (_, e) => Lay(e.NewSize.Width);
        return grid;
    }

    /// <summary>
    /// Words dictated, speaking speed, dictations and this month's spend (round 9): one figure each, its line under it.
    /// This month's opens the rest of the spend (today, the month's split, all time, the price list's date) on a click, a
    /// chevron after its label saying so; the monthly limit's bar is under its figure while a limit is set. Four tiles
    /// from <see cref="NarrowWidth"/> up; under it one card with the four side by side between hairlines (round 9b: two by
    /// two, each tile two-thirds empty, the grid cost 240 px of the default window for four numbers).
    /// </summary>
    private Grid StatTiles(UsageTotals all, UsageTotals todayTotals, UsageTotals month, int wpm)
    {
        // The month's words; today's are the tooltip (WO-52: "today" is the Dictations tile's line).
        var wordsTrend = L($"本月 {UsageFormat.Count(month.Words)}", $"{UsageFormat.Count(month.Words)} this month");
        var wordsHelp = L($"今天 {UsageFormat.Count(todayTotals.Words)}", $"{UsageFormat.Count(todayTotals.Words)} today");

        var speed = all.SpeakingWordsPerMinute;
        string speedLine;
        if (speed is { } v)
        {
            var ratio = LocalNumbers.Current.Decimal(v / wpm, 1);
            speedLine = L($"是打字的 {ratio} 倍", $"{ratio}× your typing speed");
        }
        else
        {
            speedLine = L("说几句就能算出来", "Dictate a little to see it");
        }
        var perMinute = speed is { } s ? UsageFormat.Count((long)Math.Round(s, MidpointRounding.AwayFromZero)) : null;
        var speedValue = perMinute is null ? "—" : L($"{perMinute} 字/分钟", $"{perMinute} wpm");

        // Today's dictations; the month's are the tooltip. The streak is the Activity card's caption alone (WO-52: it was
        // said twice).
        var dictationsTrend = L($"今天 {UsageFormat.Count(todayTotals.Dictations)}", $"{UsageFormat.Count(todayTotals.Dictations)} today");
        string? dictationsHelp = L($"本月 {UsageFormat.Count(month.Dictations)}", $"{UsageFormat.Count(month.Dictations)} this month");

        var limit = _settings.ActiveSpendLimit;
        var monthValue = UsageFormat.Spend(month.Cost);
        // Two lines where one is too narrow, broken after the "·" only (WO-52: it ended in "Speech $0.19 · Cl…").
        var monthTrend = limit is null && month.Cost > 0 ? ListLine.WrappingBetweenItems(SplitText(month)) : null;

        // This month's tile or column as the button that opens the rest of the spend.
        Button SpendButton(UIElement content)
        {
            var spend = new Button
            {
                Content = content,
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                Flyout = new Flyout { Content = SpendDetails(todayTotals, month, all, limit), Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Bottom },
            };
            AutomationProperties.SetName(spend, $"{L("本月", "This month")} {monthValue}");
            AutomationProperties.SetHelpText(spend, L("花费", "Spend"));
            ToolTipService.SetToolTip(spend, L("花费", "Spend"));
            return spend;
        }
        UIElement? LimitAccessory() => limit is { } cap ? LimitBar(month.Cost, cap, new Thickness(0)) : null;

        FrameworkElement Tiles()
        {
            var words = new StatTile(L("总字数", "Words dictated"), UsageFormat.Count(all.Words), wordsTrend);
            ToolTipService.SetToolTip(words, wordsHelp);
            var speaking = new StatTile(L("说话速度", "Speaking speed"), speedValue, speedLine);
            var dictations = new StatTile(L("听写次数", "Dictations"), UsageFormat.Count(all.Dictations), dictationsTrend);
            if (dictationsHelp != null) ToolTipService.SetToolTip(dictations, dictationsHelp);
            var spendTile = new StatTile(L("本月", "This month"), monthValue, monthTrend, LimitAccessory());
            // The chevron at the tile's top-right, on the label's line.
            var chevron = OpensChevron();
            chevron.HorizontalAlignment = HorizontalAlignment.Right;
            chevron.VerticalAlignment = VerticalAlignment.Top;
            chevron.Margin = new Thickness(0, Space.L, Space.L, 0);
            return TileGrid([words, speaking, dictations, SpendButton(new Grid { Children = { spendTile, chevron } })], NarrowWidth);
        }

        FrameworkElement Strip()
        {
            var words = StatColumn(L("总字数", "Words dictated"), UsageFormat.Count(all.Words), wordsTrend);
            ToolTipService.SetToolTip(words, wordsHelp);
            var speaking = StatColumn(L("说话速度", "Speaking speed"), speedValue, speedLine);
            var dictations = StatColumn(L("听写次数", "Dictations"), UsageFormat.Count(all.Dictations), dictationsTrend);
            if (dictationsHelp != null) ToolTipService.SetToolTip(dictations, dictationsHelp);
            var spend = SpendButton(StatColumn(L("本月", "This month"), monthValue, monthTrend, LimitAccessory(), opens: true));
            var row = new Grid();
            FrameworkElement[] cells = [words, speaking, dictations, spend];
            for (var i = 0; i < cells.Length; i++)
            {
                if (i > 0)
                {
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
                    var rule = new Microsoft.UI.Xaml.Shapes.Rectangle
                    {
                        Width = 1,
                        Fill = Palette.Theme("DividerStrokeColorDefaultBrush"),
                        Margin = new Thickness(0, Space.L, 0, Space.L),
                        VerticalAlignment = VerticalAlignment.Stretch,
                    };
                    AutomationProperties.SetAccessibilityView(rule, AccessibilityView.Raw);
                    Grid.SetColumn(rule, row.ColumnDefinitions.Count - 1);
                    row.Children.Add(rule);
                }
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Grid.SetColumn(cells[i], row.ColumnDefinitions.Count - 1);
                row.Children.Add(cells[i]);
            }
            return HomeCard(row);
        }

        // 3.0: two by two in one card beside the activity grid, a hairline between the columns and between the rows.
        FrameworkElement TwoByTwo()
        {
            var words = StatColumn(L("总字数", "Words dictated"), UsageFormat.Count(all.Words), wordsTrend);
            ToolTipService.SetToolTip(words, wordsHelp);
            var speaking = StatColumn(L("说话速度", "Speaking speed"), speedValue, speedLine);
            var dictations = StatColumn(L("听写次数", "Dictations"), UsageFormat.Count(all.Dictations), dictationsTrend);
            if (dictationsHelp != null) ToolTipService.SetToolTip(dictations, dictationsHelp);
            var spend = SpendButton(StatColumn(L("本月", "This month"), monthValue, monthTrend, LimitAccessory(), opens: true));
            var grid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                    new ColumnDefinition { Width = new GridLength(1) },
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                },
                RowDefinitions =
                {
                    new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                    new RowDefinition { Height = new GridLength(1) },
                    new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                },
            };
            void Place(FrameworkElement cell, int row, int column)
            {
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
            Microsoft.UI.Xaml.Shapes.Rectangle Rule(bool across)
            {
                var rule = new Microsoft.UI.Xaml.Shapes.Rectangle
                {
                    Fill = Palette.Theme("DividerStrokeColorDefaultBrush"),
                    Margin = across ? new Thickness(Space.L, 0, Space.L, 0) : new Thickness(0, Space.L, 0, Space.L),
                };
                AutomationProperties.SetAccessibilityView(rule, AccessibilityView.Raw);
                return rule;
            }
            Place(words, 0, 0);
            Place(Rule(across: false), 0, 1);
            Place(speaking, 0, 2);
            var across = Rule(across: true);
            Grid.SetColumnSpan(across, 3);
            Place(across, 1, 0);
            Place(dictations, 2, 0);
            Place(Rule(across: false), 2, 1);
            Place(spend, 2, 2);
            return HomeCard(grid);
        }

        var host = new Grid();
        string? shownLayout = null;
        void Lay(double width)
        {
            if (width <= 0) return;
            var layout = width < StatGridUnder ? "grid" : width < NarrowWidth ? "strip" : "tiles";
            if (shownLayout == layout) return;
            shownLayout = layout;
            host.Children.Clear();
            host.Children.Add(layout == "grid" ? TwoByTwo() : layout == "strip" ? Strip() : Tiles());
        }
        Lay(Body.ActualWidth > 0 ? Body.ActualWidth * 0.382 : StatGridUnder - 1);
        host.SizeChanged += (_, e) => Lay(e.NewSize.Width);
        return host;
    }

    /// <summary>
    /// A figure in the stat strip: the stat tile's label, figure, line and accessory, without a card of its own, a
    /// quarter of the strip's width. <paramref name="opens"/> puts a chevron after the label (This month, which opens the
    /// spend). The figure is scaled down whole where the column is narrower than it, never clipped.
    /// </summary>
    private static StackPanel StatColumn(string label, string value, string? trend, UIElement? accessory = null, bool opens = false)
    {
        var caption = Ui.Text(label, TextRole.Caption, Ui.Secondary);
        caption.MaxLines = 1;
        caption.TextTrimming = TextTrimming.CharacterEllipsis;
        caption.VerticalAlignment = VerticalAlignment.Center;
        var head = TextRow.Before(caption, opens ? OpensChevron() : null, Space.XS);
        var column = new StackPanel { Spacing = Space.XS, Padding = new Thickness(Space.L), Children = { head, StatFigure.Make(value) } };
        if (!string.IsNullOrEmpty(trend))
        {
            // Up to two lines (WO-52: "1.5× your typing…" and "Speech $0.19 · Cl…" were cut two by two); the spend's
            // split three (WO-63: "Voix 0,23 $US · Nettoyage 0,14 $…" was cut four across at 860).
            var line = Ui.Text(trend, TextRole.Caption, Ui.Secondary);
            line.TextWrapping = TextWrapping.Wrap;
            line.MaxLines = opens ? 3 : 2;
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            column.Children.Add(line);
        }
        if (accessory != null) column.Children.Add(accessory);
        // So that all of the column counts for its tooltip, not only its text.
        column.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        column.MinHeight = StatTile.TileHeight;
        return column;
    }

    /// <summary>The small chevron after This month's label (a right chevron turned down): it opens the rest of the spend.</summary>
    private static FontIcon OpensChevron()
    {
        var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Small, Ui.Secondary);
        chevron.RenderTransform = new RotateTransform { Angle = 90 };
        chevron.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAccessibilityView(chevron, AccessibilityView.Raw);
        return chevron;
    }

    /// <summary>
    /// The spend in full, in This month's flyout: the Spend card's three rows (today, this month with its split or the
    /// limit's bar, all time), how the amounts are counted, and the requests no price covered with Set prices.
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
    /// The six modes (round 9 §4.2; WO-98: Dictate and Ask too, the family the Shortcut page sets) under their title, a
    /// section title as Recent's and Activity's are (round 9b: a grey caption outside any card read as an orphan): each
    /// tile's switch is the setting itself, and the rest of the tile (its "›") opens the mode's page (WO-194), whose
    /// Back comes back here. Ask without a key says "Set a key"; its page sets one. In use
    /// (<paramref name="legend"/>), the dictation key's legend follows in one line (WO-98: the three-part legend is the
    /// Shortcut page's How it works, shown in full once). As macOS' ModesRow.
    /// </summary>
    private StackPanel ModesRow(bool legend)
    {
        var caption = Ui.Text(HomeModes.SectionTitle, TextRole.Headline);
        AutomationProperties.SetHeadingLevel(caption, AutomationHeadingLevel.Level2);
        var tiles = new List<FrameworkElement>();
        foreach (var mode in HomeModes.All)
        {
            var tile = new ModeTile(mode.Title(), ModeCaption(mode), mode.Page(), () => OpenMode(mode.Anchor(), mode.Title()), mode.Glyph(),
                                    switches: mode.Switches());
            if (mode.Switches())
            {
                tile.Switch.IsOn = ModeOn(mode);
                tile.Switch.Toggled += (_, _) =>
                {
                    if (!_updatingModes) SetMode(mode, tile.Switch.IsOn);
                };
            }
            _modeTiles[mode] = tile;
            tiles.Add(tile);
        }
        // WO-125: each of the speaker's own modes that's on is a tile after the built-ins, in the same grid.
        var custom = _settings.CustomModes.Where(m => m.IsOn).ToList();
        foreach (var mode in custom)
        {
            var name = mode.Name;
            var tile = new ModeTile(name, CustomCaption(mode), SettingsPage.Keys,
                                    () => OpenMode(new SettingsAnchor(SettingsPage.Keys, HomeModes.SectionTitle, name, Opens: true), name), Glyphs.Sparkle);
            _customTiles[name] = tile;
            tiles.Add(tile);
        }
        var minCell = ModeTile.MinWidth(HomeModes.All.Select(mode => mode.Title()).Concat(custom.Select(m => m.Name)),
                                        HomeModes.All.Select(ModeCaption).Concat(custom.Select(CustomCaption)));
        var row = new StackPanel { Spacing = Space.S };
        row.Children.Add(caption);
        row.Children.Add(TileGrid(tiles, Body.ActualWidth, minCell, holder: row));
        if (legend) row.Children.Add(LegendLine());
        return row;
    }

    /// <summary>Lands on what a tile opens; Back from a mode's page comes back to the tile (WO-194).</summary>
    private void OpenMode(SettingsAnchor anchor, string tile) =>
        _window.Land(anchor, returningTo: new SettingsAnchor(SettingsPage.Home, HomeModes.SectionTitle, tile));

    /// <summary>A custom mode's tile's caption: "Hold Right Ctrl + Alt + 1", or "Set a key" while its slot has none (WO-125).</summary>
    private string CustomCaption(CustomMode mode)
    {
        var action = _settings.SlotOf(mode.Id) is { } slot ? ShortcutActions.CustomMode(slot) : null;
        if (action is not { } bound || _settings.Shortcut(bound) is not { } key) return HomeModes.SetAKey;
        return L($"按住 {key.DisplayName}", $"Hold {key.DisplayName}");
    }

    /// <summary>
    /// "Hold Right Alt to talk · tap for hands-free · Esc cancels · How it works ›": the three tips in a line, and the link
    /// to the Shortcut page's How it works, where they're said in full.
    /// </summary>
    private FrameworkElement LegendLine()
    {
        var key = _settings.Hotkey.DisplayName;
        // One text with the link in it, so a long language wraps the line rather than cutting it.
        var text = Ui.Text("", TextRole.Caption, Ui.Secondary);
        text.TextWrapping = TextWrapping.WrapWholeWords;
        text.Margin = new Thickness(0, Space.XS, 0, 0);
        text.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
        {
            Text = L($"按住 {key} 说话 · 轻点进入免手持 · Esc 取消", $"Hold {key} to talk · tap for hands-free · Esc cancels") + " · ",
        });
        var link = new Microsoft.UI.Xaml.Documents.Hyperlink { UnderlineStyle = Microsoft.UI.Xaml.Documents.UnderlineStyle.None };
        link.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = L("用法 ›", "How it works ›") });
        link.Click += (_, _) => _window.Land(new SettingsAnchor(SettingsPage.Keys, L("用法", "How it works")));
        text.Inlines.Add(link);
        return text;
    }

    /// <summary>
    /// Settings search's "Modes › Ask" (WO-98): the tile comes into view and takes the focus, as a landed row does.
    /// </summary>
    protected override bool LandOnOwn(SettingsAnchor anchor, double? offset)
    {
        if (anchor is not { Section: var section, Row: { } row } || section != HomeModes.SectionTitle) return false;
        var tile = _modeTiles.FirstOrDefault(pair => pair.Key.Title() == row).Value ?? _customTiles.GetValueOrDefault(row);
        if (tile == null) return false;
        UpdateLayout();
        if (!UISnapshots.Active) tile.FocusBody();
        if (offset is null) Centre(tile);
        return true;
    }

    /// <summary>The mode switches and captions set from the settings, after a change here or on the mode's page.</summary>
    private void UpdateModes()
    {
        _updatingModes = true;
        try
        {
            foreach (var (mode, tile) in _modeTiles)
            {
                if (mode.Switches() && tile.Switch.IsOn != ModeOn(mode)) tile.Switch.IsOn = ModeOn(mode);
                tile.Caption = ModeCaption(mode);
            }
        }
        finally
        {
            _updatingModes = false;
        }
    }

    /// <summary>
    /// The menu-bar panel's modes (WO-106): Home's list, in Home's order, less Dictate (the key itself, said at the panel's
    /// head) and Learn my style (it learns over days: nothing to switch on the way to a dictation). The panel adds
    /// Clean-up after them, a quick switch of its strength. As macOS' <c>HomeMode.panel</c>.
    /// </summary>
    internal static readonly HomeMode[] PanelModes = HomeModes.All.Where(m => m is not (HomeMode.Dictate or HomeMode.LearnStyle)).ToArray();

    private bool ModeOn(HomeMode mode) => ModeOn(mode, _settings);

    private void SetMode(HomeMode mode, bool on) => SetMode(mode, on, _settings);

    /// <summary>The setting a mode's switch is: the same property its row sets. Home's tiles and the panel's (WO-106).</summary>
    internal static bool ModeOn(HomeMode mode, AppSettings settings) => mode switch
    {
        HomeMode.Translate => settings.TranslationEnabled,
        HomeMode.EditSelection => settings.CommandModeEnabled,
        HomeMode.LivePreview => settings.LivePreview,
        _ => settings.LearnStyle,
    };

    internal static void SetMode(HomeMode mode, bool on, AppSettings settings)
    {
        if (ModeOn(mode, settings) == on) return;
        switch (mode)
        {
            case HomeMode.Translate: settings.TranslationEnabled = on; break;
            case HomeMode.EditSelection: settings.CommandModeEnabled = on; break;
            case HomeMode.LivePreview: settings.LivePreview = on; break;
            default:
                // As the row does when it's turned off: what was kept for learning goes.
                settings.LearnStyle = on;
                if (!on) StyleLearner.Shared.SwitchedOff();
                break;
        }
    }

    /// <summary>
    /// "Right Alt + Shift → English" for Translate (the language once translation is on), "Right Alt + Ctrl" for Edit
    /// selection, the fixed line for the others.
    /// </summary>
    private string ModeCaption(HomeMode mode)
    {
        if (mode.FixedCaption() is { } fixedCaption) return fixedCaption;
        var key = _settings.Hotkey.DisplayName;
        if (mode == HomeMode.Dictate) return L($"按住 {key}", $"Hold {key}");
        if (mode == HomeMode.Ask) return _settings.Shortcut(ShortcutAction.Ask)?.DisplayName ?? HomeModes.SetAKey;
        if (mode == HomeMode.Translate)
        {
            var chord = key + " + " + _settings.TranslationChord.KeyCap();
            // The target named in the app's language and kept whole, as the panel and Keys & modes name it (WO-111).
            return _settings.TranslationTarget is { } target
                ? TypelessCore.TranslationTarget.ChordCaption(chord, target.LocalizedName()) : chord;
        }
        return key + " + " + _settings.CommandChord.KeyCap();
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

    /// <summary>How many dictations Recent lists (round 9: five; round 10: under the activity grid).</summary>
    private const int RecentRows = 5;

    /// <summary>The last few dictations, a line each: the text, then when it was said and how long it took. A click copies one; History has the rest.</summary>
    private Border? Recent()
    {
        var records = _history.Records.Where(r => r.OutputText.Length > 0).Take(RecentRows).ToList();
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
            // Inset on both sides, as the rows' text is (WO-39).
            if (list.Children.Count > 0) list.Children.Add(new CardDivider { Inset = Space.L, Margin = new Thickness(0, 0, Space.L, 0) });
            list.Children.Add(RecentRow(record));
        }
        return SectionCard(L("最近", "Recent"), null, list, all);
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
    /// "Teach a mode" (WO-210): a quiet row that looks like the modes' tiles, the rest of it opening Keys &amp; modes › Your
    /// modes, where the examples and a blank one wait, and ✕ at its end. Either ends the offer for good. As macOS'
    /// <c>TeachModeRow</c>.
    /// </summary>
    private Border TeachRow()
    {
        var title = L("教一个你自己的模式", "Teach a mode");
        var line = L("告诉它怎么改写你的话，比如“写成回复邮件”，再给它一个按键。",
                     "Say how to rewrite your words, such as “reply as an email”, and give it a key of its own.");
        var icon = Ui.Icon(Glyphs.Sparkle, IconSize.Large, PageHue.Brush(SettingsPage.Keys));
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
            _window.Land(new SettingsAnchor(SettingsPage.Keys, HomeModes.SectionTitle, L("你的模式", "Your modes")));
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
        card.Padding = new Thickness(Space.L, 0, Space.L, 0);
        return card;
    }

    /// <summary>One row, 44 tall.</summary>
    private const double RecentRowHeight = 44;

    private Button RecentRow(DictationRecord record)
    {
        // The text leads; when it was said and how long it took follow at the end, where they line up down the card.
        var text = TrimAudit.Expected(Ui.Text(ListLine.Of(record.OutputText), TextRole.Body)); // a dictation's start (WO-72)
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
            MinHeight = RecentRowHeight,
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
        var panel = new TipsPanel(cells) { Margin = new Thickness(0, Space.L, 0, Space.L) };
        return HomePage.HomeCard(panel);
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
    public const double Inset = Space.L;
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
            if (i > 0) _dividers[i - 1].Arrange(new Windows.Foundation.Rect(x - Hairline, 0, Hairline, total));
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
/// GitHub-style grid of the last weeks: one column per week, one square per day, shaded in amber (the voice colour) by
/// how much was dictated, today's square ringed in crimson (the caret: "you are here"). The card's height chooses the
/// square and its width the weeks, up to a year, so the grid fills the card (WO-139, WO-172,
/// <see cref="RowFit.ActivityGrid"/>), at the top of the room it's given.
/// </summary>
internal sealed class ActivityHeatmap : UserControl
{
    private const double Gap = RowFit.ActivityGap;
    private const double MinCell = RowFit.ActivityMinCell;
    /// <summary>The weekday labels' column, the gap after it included.</summary>
    private const double LabelWidth = RowFit.ActivityLabelWidth;
    /// <summary>
    /// The month row and the gap under it (WO-139): a Caption line (16 px) and <see cref="Gap"/>, and 1 px to spare, so a
    /// square the height decides never runs a pixel past the room.
    /// </summary>
    private const double MonthRow = 16 + Gap + 1;
    private UsageLedger? _ledger;
    private (int Weeks, double Cell) _metrics;
    /// The square under the pointer, whose day is shown in a bubble right away (tooltips take a second and are
    /// easy to miss on squares this small).
    private Border? _hovered;

    public ActivityHeatmap()
    {
        // The month row and seven rows of the least square (the legend is in the card's header).
        MinHeight = 7 * (MinCell + Gap) + Space.L;
        SizeChanged += (_, e) =>
        {
            if (MetricsFor(e.NewSize.Width, e.NewSize.Height) != _metrics) Render();
        };
        // The amber is the theme's: drawn again when it changes.
        ActualThemeChanged += (_, _) => Render();
        // The "?" in the grid's corner shows while the pointer is over the grid (it's always there for the keyboard).
        PointerEntered += (_, _) => SetPointerInside(true);
        PointerExited += (_, _) => SetPointerInside(false);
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

    /// <summary>
    /// Never asks for more width than it is offered. A Grid column arranges a child at its desired width when that is
    /// wider than the column, so ActualWidth would stay at the old grid's width and a narrower window never brought
    /// the count of weeks down: the grid overflowed into the Spend card and the newest weeks fell off the right edge.
    /// Capped here, the control is arranged at the column's width, SizeChanged fires and the grid is drawn again.
    /// </summary>
    /// <remarks>
    /// WO-139: its height asks for the squares the width alone gives (at most 14, <see cref="RowFit.ActivityIdealHeight"/>),
    /// not the grid it last drew: stacked under the figures, the room it's given is what it asks for, so a grid drawn
    /// small once would otherwise stay small. Beside the figures, the card's height may give it more.
    /// </remarks>
    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var desired = base.MeasureOverride(availableSize);
        var width = double.IsFinite(availableSize.Width) ? Math.Min(desired.Width, availableSize.Width) : desired.Width;
        var height = desired.Height;
        if (_metrics.Weeks > 0 && double.IsFinite(availableSize.Width))
        {
            height = RowFit.ActivityIdealHeight(availableSize.Width, MonthRow);
        }
        return new Windows.Foundation.Size(width, height);
    }

    /// <summary>
    /// The weeks and the square for the control's size (WO-139, WO-172, <see cref="RowFit.ActivityGrid"/>): the
    /// height chooses the square, 11 to 18, then as many weeks as fit the width, and the square is stretched, not rounded,
    /// so the grid reaches the card's right edge (round 9b: 53 weeks of 13 left 50 px over) within the height. Nothing
    /// before the control has a width.
    /// </summary>
    internal static (int Weeks, double Cell) MetricsFor(double width, double height)
    {
        if (width <= 0) return (0, MinCell);
        return RowFit.ActivityGrid(width, height, MonthRow);
    }

    /// <summary>
    /// The grid's legend, in its card's header: "Less", the five shades, "More", in squares of the grid's least size.
    /// Made again with the page when the theme changes.
    /// </summary>
    internal static StackPanel Legend(ElementTheme theme)
    {
        var highContrast = Brand.HighContrast;
        var radius = new CornerRadius(MinCell / 4);
        var legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gap, VerticalAlignment = VerticalAlignment.Center };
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
                Width = MinCell, Height = MinCell, CornerRadius = radius, Background = Shade(level, theme, highContrast),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        var more = Ui.Text(L("多", "More"), TextRole.Caption, foreground: Ui.Secondary);
        more.Margin = new Thickness(Gap, 0, 0, 0);
        more.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAccessibilityView(more, AccessibilityView.Raw);
        legend.Children.Add(more);
        return legend;
    }

    private void Render()
    {
        _metrics = MetricsFor(ActualWidth, ActualHeight);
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

        // Each square's column and row with its gap in it, on whole pixels: a grid's own rounding would add up past the
        // card's edge (RowFit.ActivityTracks).
        var scale = XamlRoot?.RasterizationScale ?? 1;
        var across = RowFit.ActivityTracks(columns.Count, cellSize, scale);
        var down = RowFit.ActivityTracks(7, cellSize, scale);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        foreach (var column in across) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(column.Track) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (var track in down) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(track.Track) });

        // Weekday labels on alternate rows, like GitHub.
        for (var row = 1; row < 7; row += 2)
        {
            var label = Ui.Text(WeekdayName((firstWeekday + row) % 7), TextRole.Caption, foreground: Ui.Secondary);
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(0, 0, 0, Gap); // the row's gap
            Grid.SetRow(label, row + 1);
            grid.Children.Add(label);
        }

        var lastMonth = -1;
        for (var week = 0; week < columns.Count; week++)
        {
            var first = columns[week][0].Date;
            // Month names above the first week that starts in that month, the current one too from its second week (skipped
            // only in the last week, too close to the edge).
            if (first.Month != lastMonth && week <= columns.Count - 2)
            {
                if (lastMonth != -1 || first.Day <= 7)
                {
                    var month = Ui.Text(MonthName(first.Month), TextRole.Caption, foreground: Ui.Secondary);
                    month.Margin = new Thickness(0, 0, 0, Gap);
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
                var square = new Border
                {
                    Width = across[week].Square, Height = down[day].Square, CornerRadius = radius,
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                    Background = Shade(cell.Level, theme, highContrast),
                };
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

        // One element for Narrator, the summary, instead of an unnamed square per day; the same summary behind a "?"
        // for the keyboard (the grid can't take focus), in the grid's empty top-left corner over the weekday labels,
        // shown while the pointer is over the grid like a row's "?". The legend is in the card's header (Legend).
        var summary = Summary(ActivitySummary.Of(columns));
        var help = new HelpTip(summary, L("活跃度", "Activity"))
        {
            Revealed = _pointerInside,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        _help = help;

        _bubble.Visibility = Visibility.Collapsed;
        _hovered = null;
        if (_overlay.Parent is Panel previous) previous.Children.Remove(_overlay);
        var host = new SummaryHost { Content = new Grid { Children = { grid, _overlay } } };
        AutomationProperties.SetName(host, summary);
        // A transparent fill, so the pointer between two squares is still over the grid (the "?" doesn't flicker).
        var content = new Grid
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            Children = { host, help },
        };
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
/// numbers are written here rather than as design tokens (WO-16): 72 px tall in a column of 320 to 560 px (round 9's
/// stage band; round 9b lets it take the room the hero figure leaves), 3 px gaps, bars at most 16 px wide with Fluent's
/// smallest radius (2).
/// </summary>
internal sealed class TrendChart : UserControl
{
    public const int Days = 30;
    /// <summary>The chart's least column in the stage band, beside the figure (round 9).</summary>
    public const double ColumnWidth = 320;
    /// <summary>The widest it grows, beside the figure in a wide band or under it in a narrow one (round 9b).</summary>
    public const double MaxColumnWidth = 560;
    private const double ChartHeight = 72;
    private const double Gap = 3;
    private const double MaxBar = 16;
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

    /// <summary>The bars, each (width − 29 × 3) / 30 wide up to 16 px and then set against the trailing edge, with the average line across them.</summary>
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

/// <summary>
/// A stat strip's figure (WO-113): a number and its unit word on one line where they fit ("146 Wörter/Min."); where they
/// don't, the unit goes under the number, whole, rather than the figure being cut or shrunk to nothing ("Wörter/M…" on
/// macOS at the minimum). A figure that's all number, or numbers and units mixed ("0,41 $", "8 Std. 43 Min."), stays one
/// line scaled down whole, as before. The same rule as macOS' <c>StatFigure</c> in HomePage.swift.
/// </summary>
internal sealed class StatFigure : Panel
{
    private readonly UIElement _line;
    private readonly UIElement _stacked;
    private bool _stacks;

    private StatFigure(UIElement line, UIElement stacked)
    {
        _line = line;
        _stacked = stacked;
        Children.Add(line);
        Children.Add(stacked);
    }

    /// <summary>The figure for <paramref name="value"/>: a <see cref="StatFigure"/> where it's a number then a unit word.</summary>
    public static FrameworkElement Make(string value)
    {
        var runs = FigureRuns.Split(value);
        if (runs.Count != 2 || !runs[0].IsNumber || runs[1].IsNumber || runs[1].Text.Trim().Length == 0) return Scaled(value);
        // The unit as FigureRuns draws it beside the number: the figure's face, the unit's size, regular, secondary.
        var unit = Ui.Text(runs[1].Text.Trim(), TextRole.Stat, Ui.Secondary);
        unit.FontSize = FigureRuns.UnitSize(TextRole.Stat);
        unit.FontWeight = FontWeights.Normal;
        unit.MaxLines = 1;
        unit.TextTrimming = TextTrimming.CharacterEllipsis;
        var stacked = new StackPanel { Spacing = 0, Children = { Scaled(runs[0].Text.Trim()), unit } };
        AutomationProperties.SetAccessibilityView(stacked, AccessibilityView.Raw);
        var figure = new StatFigure(FigureRuns.Text(value, TextRole.Stat), stacked) { HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(figure, value);
        return figure;
    }

    /// <summary>The figure on one line, scaled down whole where the column is narrower than it, never clipped.</summary>
    private static Viewbox Scaled(string value) => new()
    {
        Child = FigureRuns.Text(value, TextRole.Stat),
        Stretch = Stretch.Uniform,
        StretchDirection = StretchDirection.DownOnly,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        _line.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        _stacked.Measure(new Windows.Foundation.Size(availableSize.Width, double.PositiveInfinity));
        _stacks = _line.DesiredSize.Width > availableSize.Width + 0.5;
        var shown = _stacks ? _stacked.DesiredSize : _line.DesiredSize;
        return new Windows.Foundation.Size(Math.Min(shown.Width, availableSize.Width), shown.Height);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        var shown = _stacks ? _stacked : _line;
        var hidden = _stacks ? _line : _stacked;
        shown.Opacity = 1;
        hidden.Opacity = 0;
        shown.Arrange(new Windows.Foundation.Rect(0, 0, finalSize.Width, shown.DesiredSize.Height));
        hidden.Arrange(new Windows.Foundation.Rect(0, 0, 0, 0));
        return finalSize;
    }
}
