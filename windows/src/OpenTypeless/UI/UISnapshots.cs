using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using OpenTypeless.Input;
using OpenTypeless.Native;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace OpenTypeless.UI;

/// <summary>
/// <c>OpenTypeless.exe --snapshot-ui &lt;dir&gt;</c> shows every settings page (in Chinese and English) wide, at the
/// size the window opens at (1180 × 760, WO-55), at the one-column size (with <c>--bottom</c>, the long ones scrolled
/// to their end too) and at the minimum (with <c>--links</c>, General scrolled to its links there too), the
/// onboarding,
/// the tray popover, the Scratchpad and each HUD state, and saves them as PNGs, for checking the UI without clicking through it.
/// <c>--lang en|zh|ja|…</c> renders one language only; <c>--demo</c> treats permissions as granted (pair it with
/// OPENTYPELESS_DATA_DIR pointing at sample history, so no real dictations end up in screenshots).
/// Every text cut off with "…" in a picture is listed in <c>trimmed.txt</c> (WO-55), and every wrapped text broken
/// inside a word in <c>wordbreaks.txt</c> (WO-63), which run_snapshots.py puts in the run's summary.
/// </summary>
public static class UISnapshots
{
    /// <summary>Set first thing in <see cref="Run"/>, before any page exists: pages show fixed samples instead of asking the system.</summary>
    public static bool Active { get; private set; }

    /// <summary>The Apps page opens with no app open (<c>apps-closed-&lt;lang&gt;.png</c>, WO-173), as it does for the user.</summary>
    internal static bool AppsClosed { get; private set; }

    /// <summary>
    /// What Apps' Add website field was given (<c>apps-website-error-&lt;lang&gt;.png</c>, WO-209); null: the field is
    /// closed, as it is for the user.
    /// </summary>
    internal static string? WebsiteTyped { get; private set; }

    /// <summary>
    /// History's detail opens its earlier versions (<c>history-redone-&lt;lang&gt;.png</c>); everywhere else they're closed,
    /// as they are for the user (WO-174).
    /// </summary>
    internal static bool HistoryVersionsOpen { get; private set; }

    /// <summary>
    /// The profiles the Apps page shows in the snapshots, instead of the saved ones. WO-135: in the seeded scenarios, which
    /// have the sample modes, Outlook runs Email reply (<see cref="SampleModes"/>' first), so its summary names the mode. A
    /// property, not a field: the modes are declared further down, and statics initialize in textual order.
    /// </summary>
    private static AppProfile[] SampleAppProfiles =>
    [
        new() { Id = "sample-slack", App = "slack.exe", Name = "Slack", PressEnter = true },
        new()
        {
            Id = "sample-outlook", App = "olk.exe", Name = "Outlook", Instructions = "Use a more formal tone", Strength = PolishStrength.Standard,
            Language = "en", ModeId = SeededRun ? SampleModes[0].Id : null,
        },
        new() { Id = "sample-terminal", App = "WindowsTerminal.exe", Name = "Terminal", Strength = PolishStrength.Off },
    ];

    /// <summary>The website of <c>apps-website-&lt;lang&gt;.png</c> (WO-209): webmail in a more formal tone.</summary>
    private static AppProfile SampleWebsite => WebSite.NewProfile("mail.google.com") with
    {
        Id = "sample-website", Instructions = "Use a more formal tone", Language = "en", Layout = TextLayout.Email,
    };

    /// <summary>
    /// The settings window's sizes in DIPs, of the whole window as <see cref="SettingsWindow"/> sets them, in the order
    /// each page goes through them (WO-11): wide (the window may grow past a smaller screen, WO-55), the size the window
    /// opens at (<see cref="SettingsWindow"/>'s 1180 × 760, <c>default-*</c>, WO-55), the one-column size the older
    /// pictures call the default (<c>settings-*</c>), and the minimum the window allows (its
    /// PreferredMinimumWidth/Height). The pictures are of the client area inside the frame.
    /// </summary>
    private static readonly (string Prefix, double Width, double Height)[] SettingsSizes =
        [("wide", 1600, 1000), ("default", 1180, 760), ("settings", 960, 660), ("narrow", 860, 540)];

    /// <summary>The one-column size (<c>settings-*</c>): the search, the landing and Models' warning are taken at it.</summary>
    private static (string Prefix, double Width, double Height) OneColumnSize => SettingsSizes.First(size => size.Prefix == "settings");

    /// <summary>
    /// The pages long enough to have something below the fold (check_snapshots.py's BOTTOM_PAGES): with
    /// <c>--bottom</c> (run_snapshots.py passes it in the English and German scenarios), each is also captured at the
    /// default size scrolled to its end, as <c>bottom-&lt;lang&gt;-&lt;page&gt;.png</c>, right after its first screen.
    /// </summary>
    private static readonly SettingsPage[] BottomPages =
        [SettingsPage.Recording, SettingsPage.Apps, SettingsPage.AI];

    public static async Task Run(string directory)
    {
        Active = true;
        AppSettings.Shared.ShowSampleAppProfiles(SampleAppProfiles);
        // WO-125: the seeded scenarios (dark, en-light-used: the ones with a key) have the sample modes on every page
        // (Modes, Home's tiles, the panel's "Your modes · 3"); the first-run ones have none but in their own
        // pictures (CaptureCustomModes). Put back as the run ends. As macOS.
        var restoreModes = SeededRun ? AppSettings.Shared.ShowSnapshotModes(SampleModes, SampleModeKeys) : null;
        var args = Environment.GetCommandLineArgs();
        Permissions.AssumeGranted = args.Contains("--demo");
        var bottom = args.Contains("--bottom");
        var links = args.Contains("--links");
        var crowded = args.Contains("--crowded");
        var historyLong = args.Contains("--history-long");
        var lang = Array.IndexOf(args, "--lang") is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        AppLanguage[] languages = Localization.ParseLanguage(lang) is var one and not AppLanguage.System
            ? [one]
            : [AppLanguage.Zh, AppLanguage.En];
        var settings = AppSettings.Shared;
        var original = settings.AppLanguage;
        try
        {
            Directory.CreateDirectory(directory);
            var controller = new SessionController();
            var sizes = new List<string>();
            foreach (var language in languages)
            {
                settings.AppLanguage = language;
                var window = new SettingsWindow(controller);
                var area = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(window.AppWindow.Id, Microsoft.UI.Windowing.DisplayAreaFallback.Primary).WorkArea;
                var scale = WindowHelpers.Scale(window.Hwnd);
                // Windows stops a window at about the screen's size unless a larger maximum is asked for: the runner's
                // screen may be smaller than the wide size. Whatever is obtained is logged below.
                if (window.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
                {
                    presenter.PreferredMaximumWidth = (int)Math.Round(SettingsSizes[0].Width * scale);
                    presenter.PreferredMaximumHeight = (int)Math.Round(SettingsSizes[0].Height * scale);
                }
                // That maximum alone wasn't enough: the window still stopped at the screen's size plus its frame (the
                // system's maximum tracking size), 1028 × 779 on the runner's 1024 × 768 screen, under the two columns'
                // width (WO-55). CI raises the display; should that fail, the window is let grow past the screen.
                LetGrowPastScreen(window.Hwnd, (int)Math.Round(SettingsSizes[0].Width * scale) + MaxTrackSlack,
                                  (int)Math.Round(SettingsSizes[0].Height * scale) + MaxTrackSlack);
                sizes.Add($"{language.RawValue()}: work area {area.Width} × {area.Height} px at ({area.X}, {area.Y}), scale {scale:0.##}");
                foreach (var page in SettingsPageInfo.All)
                {
                    var name = $"{language.RawValue()}-{page.PictureName()}";
                    // Every page is laid out wide first, then shrunk to the default and to the minimum in the same
                    // window, so a view that measured itself once and never shrinks shows up (the heatmap of 306b88c).
                    // From the work area's corner, so the wide window is on the screen as far as it fits.
                    window.AppWindow.Move(new Windows.Graphics.PointInt32(area.X, area.Y));
                    foreach (var (prefix, width, height) in SettingsSizes)
                    {
                        window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(width * scale), (int)Math.Round(height * scale)));
                        if (prefix == "wide") window.Show(page); // the page is built at the wide size
                        await Task.Delay(prefix == "wide" ? 900 : 600);
                        var outer = window.AppWindow.Size;
                        var client = window.AppWindow.ClientSize;
                        sizes.Add($"{prefix}-{name}: asked {width} × {height} DIP; window {outer.Width} × {outer.Height} px, client {client.Width} × {client.Height} px");
                        // Every page's wide picture is kept (round 11: the settings pages go to two columns there).
                        await Capture((FrameworkElement)window.Content, Path.Combine(directory, $"{prefix}-{name}.png"));
                        if (prefix == "default") RecordLayout(window, page, $"{prefix}-{name}.png");
                        if (prefix == "settings" && bottom && BottomPages.Contains(page))
                        {
                            await CaptureScrolledToEnd(window, Path.Combine(directory, $"bottom-{name}.png"), sizes);
                        }
                        // General's links (WO-105; they were on Modes).
                        if (prefix == "narrow" && links && page == SettingsPage.General)
                        {
                            await CaptureLinks(window, Path.Combine(directory, $"links-{language.RawValue()}.png"), sizes);
                        }
                    }
                }
                // Find a setting and landing on one (WO-22), at the one-column size. The landing first (WO-26): as after
                // a Fix, the search box is at rest in it, never left focused by the search's picture.
                var (_, defaultWidth, defaultHeight) = OneColumnSize;
                window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(defaultWidth * scale), (int)Math.Round(defaultHeight * scale)));
                await CaptureLanded(window, Path.Combine(directory, $"landed-{language.RawValue()}.png"), sizes);
                await CaptureSearch(window, SearchQuery(language), Path.Combine(directory, $"search-{language.RawValue()}.png"));
                // A search no setting matches: what it says, and the way on to History.
                if (language == AppLanguage.En) await CaptureSearch(window, SettingsIndexMiss, Path.Combine(directory, "search-none-en.png"));
                await CaptureModelsWarning(window, Path.Combine(directory, $"warning-{language.RawValue()}-settings-ai.png"));
                if (crowded)
                {
                    var (_, wideWidth, wideHeight) = SettingsSizes[0];
                    window.AppWindow.Move(new Windows.Graphics.PointInt32(area.X, area.Y));
                    window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(wideWidth * scale), (int)Math.Round(wideHeight * scale)));
                    await CaptureCrowded(window, directory, language, sizes);
                }
                if (historyLong)
                {
                    var (_, longWidth, longHeight) = SettingsSizes[0];
                    window.AppWindow.Move(new Windows.Graphics.PointInt32(area.X, area.Y));
                    window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(longWidth * scale), (int)Math.Round(longHeight * scale)));
                    await CaptureHistoryLong(window, directory, language, sizes);
                    await CaptureHistoryDeleted(window, directory, language, sizes);
                    await CaptureHistoryLongNarrow(window, directory, sizes);
                    // WO-99: a conversation and the Questions chip, wide again.
                    window.AppWindow.Move(new Windows.Graphics.PointInt32(area.X, area.Y));
                    window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(longWidth * scale), (int)Math.Round(longHeight * scale)));
                    await CaptureHistoryConversation(window, directory, language, sizes);
                    // WO-125: a custom mode's chip, wide, then History's list at the minimum.
                    await CaptureHistoryCustom(window, directory, language, sizes);
                    // WO-146: a record redone twice, wide; then Apps with a mode chosen, at the size the window opens at.
                    window.AppWindow.Move(new Windows.Graphics.PointInt32(area.X, area.Y));
                    window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(longWidth * scale), (int)Math.Round(longHeight * scale)));
                    await CaptureHistoryRedone(window, directory, language, sizes);
                    var (_, openingWidth, openingHeight) = SettingsSizes.First(size => size.Prefix == "default");
                    window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(openingWidth * scale), (int)Math.Round(openingHeight * scale)));
                    await CaptureAppsMode(window, directory, language, sizes);
                    // WO-156: a mode's Context row, at the size the window opens at too.
                    await CaptureCustomModeContext(window, directory, language, sizes);
                    await CaptureNewMode(window, directory, language, sizes);
                    await CaptureModeExamples(window, directory, language, sizes);
                    await CaptureModePages(window, directory, sizes);
                    await CaptureHomeTeach(window, directory, sizes);
                }
                // WO-84: Ask and sync switched on, wide.
                {
                    var (_, onWidth, onHeight) = SettingsSizes[0];
                    window.AppWindow.Move(new Windows.Graphics.PointInt32(area.X, area.Y));
                    window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(onWidth * scale), (int)Math.Round(onHeight * scale)));
                    await CaptureAskAndSync(window, directory, language, sizes);
                    // WO-94: snippets with variables, wide too.
                    await CaptureSnippetVariables(window, directory, language, sizes);
                }
                // WO-125: the speaker's own modes in Modes, at the size the window opens at and at the minimum.
                await CaptureCustomModes(window, directory, language, sizes);
                // WO-178: "Try it" with a made-up result.
                await CaptureTrials(window, directory, language, sizes);
                await CheckDownloadBar(window);
                window.CloseForExit();

                // WO-183: and the try step while the microphone's permission is missing, which stands before the box.
                var steps = Enum.GetValues<OnboardingStep>().Select(step => (Step: step, Missing: false)).ToList();
                if (language == AppLanguage.En) steps.Add((OnboardingStep.TryIt, true));
                foreach (var (step, missing) in steps)
                {
                    var onboarding = new OnboardingWindow(controller, () => { }, step, permissionMissing: missing);
                    onboarding.Show();
                    await Task.Delay(900);
                    var guide = (FrameworkElement)onboarding.Content;
                    var file = $"onboarding-{language.RawValue()}-{(int)step + 1}{(missing ? "-permission" : "")}.png";
                    sizes.Add($"{file}: window {onboarding.AppWindow.Size.Width} × {onboarding.AppWindow.Size.Height} px, "
                              + $"client {onboarding.AppWindow.ClientSize.Width} × {onboarding.AppWindow.ClientSize.Height} px, "
                              + $"content {guide.ActualWidth:0} × {guide.ActualHeight:0} DIP");
                    await Capture(guide, Path.Combine(directory, file));
                    onboarding.CloseForExit();
                }

                var popover = new PopoverWindow(controller, _ => { }, () => { });
                var (work, _, _) = WindowHelpers.MonitorAtCursor();
                popover.Open(new Win32.RECT { Left = work.Right - 200, Right = work.Right - 180, Top = work.Bottom + 4, Bottom = work.Bottom + 30 });
                await Settled(popover);
                await Capture((FrameworkElement)popover.Content, Path.Combine(directory, $"popover-{language.RawValue()}.png"));
                // WO-175: each opening's content and window heights, which are the same but on a screen too low for it.
                void LogPanel(PopoverWindow panel, string name) =>
                    sizes.Add($"popover-{language.RawValue()}{name}: content {panel.ContentHeight():0.#} DIP, placed {panel.PlacedHeight:0.#} DIP");
                LogPanel(popover, "");
                popover.Dismiss();
                // The panel while recording (amber bars at rest) and processing (the crimson arc at its starting angle),
                // held still as with animations off so the pictures are the same every run.
                foreach (var (state, name) in new[] { (SessionPhase.Recording, "recording"), (SessionPhase.Processing, "processing") })
                {
                    var busy = new PopoverWindow(controller, _ => { }, () => { }) { SnapshotState = state };
                    busy.Open(new Win32.RECT { Left = work.Right - 200, Right = work.Right - 180, Top = work.Bottom + 4, Bottom = work.Bottom + 30 });
                    await Settled(busy);
                    await Capture((FrameworkElement)busy.Content, Path.Combine(directory, $"popover-{language.RawValue()}-{name}.png"));
                    LogPanel(busy, "-" + name);
                    busy.Dismiss();
                }
                // WO-84: the panel's Ask with its key, which says "Set a key" without one (WO-98; put back after).
                var askBefore = settings.Shortcut(ShortcutAction.Ask);
                settings.SetShortcut(ShortcutAction.Ask, SampleAskShortcut);
                try
                {
                    var askPanel = new PopoverWindow(controller, _ => { }, () => { });
                    askPanel.Open(new Win32.RECT { Left = work.Right - 200, Right = work.Right - 180, Top = work.Bottom + 4, Bottom = work.Bottom + 30 });
                    await Settled(askPanel);
                    await Capture((FrameworkElement)askPanel.Content, Path.Combine(directory, $"popover-{language.RawValue()}-ask.png"));
                    LogPanel(askPanel, "-ask");
                    askPanel.Dismiss();
                }
                finally
                {
                    settings.SetShortcut(ShortcutAction.Ask, askBefore);
                }
                // WO-193: the panel with six modes, three of them listed and the rest behind "All modes ›"; of the built-in
                // ones Edit selection is on and the other two off, so one picture has both looks of a row.
                if (language == AppLanguage.En)
                {
                    var restoreSix = settings.ShowSnapshotModes(FullModes, SampleModeKeys);
                    var switchesBefore = (settings.CommandModeEnabled, settings.TranslationEnabled, settings.LivePreview);
                    (settings.CommandModeEnabled, settings.TranslationEnabled, settings.LivePreview) = (true, false, false);
                    try
                    {
                        var modesPanel = new PopoverWindow(controller, _ => { }, () => { });
                        modesPanel.Open(new Win32.RECT { Left = work.Right - 200, Right = work.Right - 180, Top = work.Bottom + 4, Bottom = work.Bottom + 30 });
                        await Settled(modesPanel);
                        await Capture((FrameworkElement)modesPanel.Content, Path.Combine(directory, $"popover-{language.RawValue()}-modes.png"));
                        LogPanel(modesPanel, "-modes");
                        modesPanel.Dismiss();
                    }
                    finally
                    {
                        (settings.CommandModeEnabled, settings.TranslationEnabled, settings.LivePreview) = switchesBefore;
                        restoreSix();
                    }
                }

                // The Scratchpad with sample notes (never saved), the newest selected.
                var scratchpad = new ScratchpadWindow(ScratchpadStore.Sample());
                scratchpad.Show(startNote: false);
                await Task.Delay(900);
                await Capture((FrameworkElement)scratchpad.Content, Path.Combine(directory, $"scratchpad-{language.RawValue()}.png"));
                scratchpad.CloseForExit();
                // WO-185: a dozen notes, searched, the one with the match on its third line selected.
                if (language == AppLanguage.En)
                {
                    var searched = new ScratchpadWindow(ScratchpadStore.SampleToSearch());
                    searched.Show(startNote: false);
                    searched.ShowSearch(ScratchpadStore.SampleQuery, 2);
                    await Task.Delay(900);
                    await Capture((FrameworkElement)searched.Content, Path.Combine(directory, "scratchpad-search-en.png"));
                    searched.CloseForExit();
                    // And without a note.
                    var empty = new ScratchpadWindow(new ScratchpadStore(null));
                    empty.Show(startNote: false);
                    await Task.Delay(900);
                    await Capture((FrameworkElement)empty.Content, Path.Combine(directory, "scratchpad-empty-en.png"));
                    empty.CloseForExit();
                }
            }

            var hud = controller.Hud;
            hud.Model.SetLevels(Enumerable.Range(0, 18).Select(i => (float)Math.Abs(Math.Sin(i * 0.7)) * 0.8f + 0.1f).ToArray());
            // What the live preview shows (the speaker's words, so not translated).
            const string words = "Let's move the launch review to Thursday afternoon";
            (string Name, HudPhase Phase, HudPosition Position, string Preview)[] phases =
            [
                ("hud-recording", new HudPhase.Recording(), HudPosition.Bottom, ""),
                ("hud-working", new HudPhase.Working(), HudPosition.Bottom, ""),
                ("hud-copied", new HudPhase.Copied(), HudPosition.Bottom, ""),
                ("hud-learned", new HudPhase.Learned("Typeless、罗技"), HudPosition.Bottom, ""),
                ("hud-recovered", new HudPhase.Recovered(2), HudPosition.Bottom, ""),
                ("hud-spending", new HudPhase.Spending(new SpendReminder(SpendLimit.Level.Warning, 8.12, 10)), HudPosition.Bottom, ""),
                // A long, real error, to check that it wraps instead of losing its end.
                ("hud-error", new HudPhase.Error(L("需要麦克风权限：设置 → 隐私和安全性 → 麦克风",
                                                   "Microphone access needed: Settings → Privacy & security → Microphone")), HudPosition.Bottom, ""),
                // WO-219: what may be wrong with a mode's answer, the missing word cut in its middle; a click opens History.
                ("hud-check", new HudPhase.Check(ModeFault.Word.Note("Donaudampfschifffahrtsgesellschaft"), ""), HudPosition.Bottom, ""),
                // The live preview above the capsule at the bottom of the screen, and below it at the top (or under the cursor).
                ("hud-preview", new HudPhase.Recording(), HudPosition.Bottom, words),
                ("hud-top", new HudPhase.Recording(), HudPosition.Top, words),
            ];
            foreach (var (name, phase, position, preview) in phases)
            {
                // A recording is placed as it starts: shown anew, at its position.
                if (phase is HudPhase.Recording) hud.Show(new HudPhase.Hidden());
                hud.Position = () => position;
                hud.Model.Preview = preview;
                hud.Show(phase);
                await Task.Delay(600);
                await CaptureHud((FrameworkElement)hud.Window.Content, Path.Combine(directory, name + ".png"), position == HudPosition.Top);
            }
            // Above every other window, whichever way it lost its frame (WindowHelpers.MakeFloating): no picture shows that.
            // Windows keeps the style itself, a SetWindowLong can't add it.
            if (((long)Win32.GetWindowLongPtr(hud.Window.Hwnd, Win32.GWL_EXSTYLE) & Win32.WS_EX_TOPMOST) == 0)
                throw new InvalidOperationException("The capsule isn't above other windows");
            // A recording that hears nothing: "No sound from … · Change" in the live preview's place (WO-59).
            hud.Show(new HudPhase.Hidden());
            hud.Position = () => HudPosition.Bottom;
            hud.Model.Preview = "";
            hud.Show(new HudPhase.Recording());
            hud.Model.ShowSilentDevice("Microphone (Realtek(R) Audio)");
            await Task.Delay(600);
            await CaptureHud((FrameworkElement)hud.Window.Content, Path.Combine(directory, "hud-nosound" + ".png"), false);
            hud.Show(new HudPhase.Hidden());
            // WO-115: the last second of a hands-free pause: the ring closing round ↑, and "Finishing…" in the preview's place.
            hud.Show(new HudPhase.Recording());
            hud.Model.ShowFinishing(0.6);
            await Task.Delay(600);
            // Cut to the window's region (WO-122): the 44-tall capsule and "Finishing…"'s own capsule above it, apart.
            await CaptureHud((FrameworkElement)hud.Window.Content, Path.Combine(directory, "hud-finishing" + ".png"), false, hud.Window.ShapeParts);
            hud.Show(new HudPhase.Hidden());
            // A minute before the longest recording: in the same place, its own capsule too.
            hud.Show(new HudPhase.Recording());
            hud.Model.ShowEndsSoon(true);
            await Task.Delay(600);
            await CaptureHud((FrameworkElement)hud.Window.Content, Path.Combine(directory, "hud-ends-soon" + ".png"), false, hud.Window.ShapeParts);
            hud.Model.ShowEndsSoon(false);
            hud.Show(new HudPhase.Hidden());
            // WO-125: a custom mode recording, its badge the long German sample name capped (CustomModes.Badge).
            hud.Model.Badge = CustomModes.Badge(SampleModes[2].Name);
            hud.Show(new HudPhase.Recording());
            await Task.Delay(600);
            await CaptureHud((FrameworkElement)hud.Window.Content, Path.Combine(directory, "hud-custom" + ".png"), false);
            hud.Show(new HudPhase.Hidden());
            // WO-207: another mode picked while speaking, its name whole.
            hud.Model.Badge = CustomModes.Badge(SampleModes[0].Name);
            hud.Show(new HudPhase.Recording());
            await Task.Delay(600);
            await CaptureHud((FrameworkElement)hud.Window.Content, Path.Combine(directory, "hud-mode" + ".png"), false);
            hud.Show(new HudPhase.Hidden());
            hud.Model.Badge = null;
            // WO-75: a question's answer in its card, with Insert, Copy and Open in Scratchpad (made-up text, no request).
            var ask = controller.AskCard;
            ask.Begin("What's the git command to undo the last commit?", null, null);
            ask.Finish("git reset --soft HEAD~1\nThis undoes the commit and keeps its changes staged. Use --hard instead to drop them too.");
            await Task.Delay(600);
            await Capture(ask.Window.Card, Path.Combine(directory, "hud-answer" + ".png"), fill: true);
            ask.Close();
            // WO-81: a long answer isn't cut at 12 lines any more; the card scrolls through all of it. Here, scrolled to its end.
            ask.Begin("Write a short checklist for leaving the office", null, null);
            ask.Finish(AskCardWindow.SampleLongAnswer);
            await Task.Delay(600);
            ask.Window.ScrollToEnd();
            await Task.Delay(300);
            await Capture(ask.Window.Card, Path.Combine(directory, "hud-answer-long" + ".png"), fill: true);
            ask.Close();
            // WO-88: a follow-up, asked while the first answer showed: the conversation's first question above it.
            ask.Begin("And what if I already pushed it?", null, null, followUpTo: "What's the git command to undo the last commit?");
            ask.Finish(AskCardWindow.SampleFollowUpAnswer);
            await Task.Delay(600);
            await Capture(ask.Window.Card, Path.Combine(directory, "hud-answer-followup" + ".png"), fill: true);
            ask.Close();
            // WO-96: a follow-up being recorded over the answer: the card stays, the answer dimmed and its buttons off, with
            // "Listening…" where the follow-up's question will go.
            ask.Begin("What's the git command to undo the last commit?", null, null);
            ask.Finish("git reset --soft HEAD~1\nThis undoes the commit and keeps its changes staged. Use --hard instead to drop them too.");
            ask.HoldForFollowUp(2, "What's the git command to undo the last commit?");
            await Task.Delay(600);
            await Capture(ask.Window.Card, Path.Combine(directory, "hud-answer-followup-listening" + ".png"), fill: true);
            ask.Close();
            hud.Model.Preview = "";
            // The sizes the settings window really had (a screen smaller than the wide size clamps it), in the artifact.
            await File.WriteAllLinesAsync(Path.Combine(directory, "window-sizes.txt"), sizes);
            // Every text cut off with "…" (WO-55), one "<picture>\t<text>" a line; empty when none is.
            await File.WriteAllLinesAsync(Path.Combine(directory, "trimmed.txt"), Trimmed);
            // Each settings page's layout at the size the window opens at (WO-101), "<picture>\t<layout>\t<left>\t<right>".
            await File.WriteAllLinesAsync(Path.Combine(directory, "layout.txt"), Layout);
            // Where the sidebar's last page ends and its footer starts in each settings picture (WO-103),
            // "<picture>\t<lastRowBottom>\t<footerTop>": check_snapshots.py fails a picture whose pages run under the chip.
            await File.WriteAllLinesAsync(Path.Combine(directory, "sidebar.txt"), Sidebar);
            Console.WriteLine($"{Trimmed.Count} trimmed text(s) in trimmed.txt");
            // Every wrapped text a line broke inside a word (WO-63), "<picture>\t<text>\t<word>"; empty when none is.
            await File.WriteAllLinesAsync(Path.Combine(directory, "wordbreaks.txt"), WordBreaks);
            Console.WriteLine($"{WordBreaks.Count} text(s) broken inside a word in wordbreaks.txt");
            // WO-113: every wrapped text squeezed into a narrow column ("<picture>\t<text>\t<lines>\t<width>"), and every
            // text wider than its frame or out past the picture's sides ("<picture>\t<text>\t<why>"); empty when none is.
            await File.WriteAllLinesAsync(Path.Combine(directory, "squeezed.txt"), Squeezed);
            Console.WriteLine($"{Squeezed.Count} squeezed text(s) in squeezed.txt");
            await File.WriteAllLinesAsync(Path.Combine(directory, "clipped.txt"), Clipped);
            Console.WriteLine($"{Clipped.Count} clipped text(s) in clipped.txt");
            await File.WriteAllLinesAsync(Path.Combine(directory, "textrects.txt"), TextRects);
            await File.WriteAllLinesAsync(Path.Combine(directory, "rows.txt"), TallRows);
            foreach (var line in sizes) Console.WriteLine(line);
            Console.WriteLine($"✓ snapshots in {directory}");
        }
        catch (Exception error)
        {
            Program.SnapshotExitCode = 1;
            await File.WriteAllTextAsync(Path.Combine(directory, "error.txt"), error.ToString());
        }
        finally
        {
            settings.AppLanguage = original;
            restoreModes?.Invoke();
            WindowHelpers.CloseFloating();
            Application.Current.Exit();
        }
    }

    /// <summary>
    /// An update's download moves one bar (4.9.2): General made a new one for every percent, each growing out from nothing to
    /// its value, so the bar flickered and ran back and forth.
    /// </summary>
    private static async Task CheckDownloadBar(SettingsWindow window)
    {
        var updater = Updater.Shared;
        window.Show(SettingsPage.General);
        await Task.Delay(300);
        var page = window.Page as GeneralPage ?? throw new InvalidOperationException("General didn't open");
        try
        {
            updater.ShowSample(Updater.UpdatePhase.Downloading);
            var bar = page.DownloadBar ?? throw new InvalidOperationException("No bar while an update downloads");
            await Task.Delay(100); // it's in the window by then
            for (var percent = 1; percent <= 100; percent++)
            {
                updater.ShowSample(Updater.UpdatePhase.Downloading, percent / 100.0);
                if (!ReferenceEquals(page.DownloadBar, bar) || !bar.IsLoaded || Math.Abs(bar.Value - percent) > 0.01)
                    throw new InvalidOperationException($"The download's bar was made again or stayed behind at {percent}% ({page.DownloadBar?.Value:0.#})");
            }
        }
        finally
        {
            updater.ShowSample(Updater.UpdatePhase.Idle);
        }
        if (page.DownloadBar != null) throw new InvalidOperationException("The download's bar outlived the download");
    }

    /// <summary>
    /// The page in <paramref name="window"/> scrolled to its end, captured to <paramref name="path"/>, then scrolled back
    /// to the top for the sizes after it. The page's own scroller is its content (<see cref="PageBase"/>); without one,
    /// the page is captured as it is, and check_snapshots.py reports a picture no different from the first screen.
    /// </summary>
    private static async Task CaptureScrolledToEnd(SettingsWindow window, string path, List<string> log)
    {
        var root = (FrameworkElement)window.Content;
        // The folds open for the page's end (WO-104), so what's in them is seen there; closed again after it.
        using var folds = await OpenFolds(root);
        var scroller = Descendant<PageBase>(root)?.Scroller;
        if (scroller != null)
        {
            scroller.ChangeView(null, scroller.ScrollableHeight, null, true);
            // A layout pass, then a moment for the rows it brought into view to draw.
            scroller.UpdateLayout();
            await Task.Delay(300);
            log.Add($"{Path.GetFileName(path)}: scrolled to {scroller.VerticalOffset:0} of {scroller.ScrollableHeight:0} DIP");
        }
        else
        {
            log.Add($"{Path.GetFileName(path)}: no page scroller found");
        }
        await Capture(root, path);
        if (scroller != null)
        {
            scroller.ChangeView(null, 0, null, true);
            scroller.UpdateLayout();
        }
    }

    /// <summary>
    /// Opens the page's folds that the snapshots keep closed but for the pictures taken to show what's inside (WO-104:
    /// every other picture, and layout.txt, has them closed, as a user first sees them): General's Links (WO-105). Closed
    /// again when the result is disposed. As macOS's <c>SnapshotFolds</c>.
    /// </summary>
    private static async Task<IDisposable> OpenFolds(FrameworkElement root)
    {
        if (Descendant<GeneralPage>(root)?.LinksFold is not { IsOpen: false } fold) return new Closer(null);
        fold.IsOpen = true;
        root.UpdateLayout();
        await Task.Delay(200);
        return new Closer(fold);
    }

    private sealed class Closer(FoldGroup? fold) : IDisposable
    {
        public void Dispose()
        {
            if (fold != null) fold.IsOpen = false;
        }
    }

    /// <summary>
    /// <c>--links</c> (run_snapshots.py passes it in the German and French scenarios): General (WO-105) at the minimum
    /// size, scrolled so the links' Expander (its header with the count, then the first rows) is at the top, captured to
    /// <paramref name="path"/> (WO-19 R3: the header and a row at the narrowest width, in the longest languages), then
    /// scrolled back. check_snapshots.py checks it differs from the page's <c>narrow-*</c> picture.
    /// </summary>
    private static async Task CaptureLinks(SettingsWindow window, string path, List<string> log)
    {
        var root = (FrameworkElement)window.Content;
        // Open for this picture alone (WO-104).
        using var folds = await OpenFolds(root);
        var scroller = Descendant<PageBase>(root)?.Scroller;
        // The links fold under one row since WO-32 (a FoldGroup, as on the Models page); an Expander before that.
        // General's own Links fold first (WO-105: the page may hold other folds above it).
        FrameworkElement? expander = scroller == null ? null
            : (FrameworkElement?)Descendant<GeneralPage>(root)?.LinksFold ?? (FrameworkElement?)Descendant<FoldGroup>(scroller) ?? Descendant<Expander>(scroller);
        if (scroller?.Content is UIElement content && expander != null)
        {
            // Where the Expander starts in the scrolled content, less a little room above it, as far as the page scrolls.
            var top = expander.TransformToVisual(content).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
            var offset = Math.Clamp(top - Space.L, 0, scroller.ScrollableHeight);
            scroller.ChangeView(null, offset, null, true);
            scroller.UpdateLayout();
            await Task.Delay(300);
            log.Add($"{Path.GetFileName(path)}: links' header at {top:0} DIP, scrolled to {scroller.VerticalOffset:0} of {scroller.ScrollableHeight:0} DIP; "
                    + $"client {window.AppWindow.ClientSize.Width} × {window.AppWindow.ClientSize.Height} px");
        }
        else
        {
            log.Add($"{Path.GetFileName(path)}: no page scroller or links fold found");
        }
        await Capture(root, path);
        if (scroller != null)
        {
            scroller.ChangeView(null, 0, null, true);
            scroller.UpdateLayout();
        }
    }

    /// <summary>
    /// Recording &amp; text behind the search box, which holds <paramref name="query"/> with its suggestions open. The
    /// suggestions are a popup, which a capture of the window leaves out, so the open popups are drawn over it where they are.
    /// </summary>
    private static async Task CaptureSearch(SettingsWindow window, string query, string path)
    {
        window.Navigate(SettingsPage.Recording);
        await Task.Delay(600);
        window.SearchForSnapshot(query);
        await Task.Delay(600);
        await Capture((FrameworkElement)window.Content, path, popups: true);
        window.ClearSearch();
    }

    /// <summary>What the search's picture types: the start of the Microphone section's title (three letters; two characters in Chinese, Japanese and Korean).</summary>
    private static string SearchQuery(AppLanguage language)
    {
        var title = L("麦克风", "Microphone");
        return title[..Math.Min(language is AppLanguage.Zh or AppLanguage.Ja or AppLanguage.Ko ? 2 : 3, title.Length)];
    }

    /// <summary>A word of someone's dictations that no setting is found by; the same on macOS.</summary>
    private const string SettingsIndexMiss = "invoice";

    /// <summary>
    /// Recording &amp; text landed on Microphone › Input device, in the middle of the page: scrolled to the row, its
    /// highlight held. Far enough down that the page has to scroll to it, with enough below it that centring it isn't
    /// clamped at the page's end (check_snapshots.py checks the picture is neither the page's first screen nor its end). Taken before the
    /// search's picture, with the search box at rest, as a landing after a Fix leaves it (WO-26).
    /// </summary>
    private static async Task CaptureLanded(SettingsWindow window, string path, List<string> log)
    {
        window.Land(new SettingsAnchor(SettingsPage.Recording, L("麦克风", "Microphone"), L("输入设备", "Input device")));
        await Task.Delay(900);
        var scroller = Descendant<PageBase>((FrameworkElement)window.Content)?.Scroller;
        log.Add($"{Path.GetFileName(path)}: scrolled to {scroller?.VerticalOffset ?? 0:0} of {scroller?.ScrollableHeight ?? 0:0} DIP");
        await Capture((FrameworkElement)window.Content, path);
    }

    /// <summary>
    /// The provider clean-up is moved to for <c>warning-&lt;lang&gt;-settings-ai.png</c>: one the snapshots never have a key
    /// for (the seeded scenarios give OpenRouter one), so its step shows the pipeline's warning. Groq, or SiliconFlow
    /// when clean-up is already on Groq.
    /// </summary>
    private const ProviderId WarningProvider = ProviderId.Groq;

    /// <summary>
    /// <c>warning-&lt;lang&gt;-settings-ai.png</c> (round 9, WO-42; Models' steps are on AI providers since WO-100): at the default size with clean-up on a provider
    /// that has no key (<see cref="WarningProvider"/>), so the pipeline's warning shows beside a step that is set up (in
    /// the seeded scenarios; in the first-run ones both steps have none). The page is built after the switch; the
    /// clean-up provider and model are put back afterwards, since they are the app's saved settings.
    /// </summary>
    private static async Task CaptureModelsWarning(SettingsWindow window, string path)
    {
        var settings = AppSettings.Shared;
        var provider = settings.PolishProvider;
        var model = settings.PolishModel;
        try
        {
            settings.SelectPolishProvider(provider == WarningProvider ? ProviderId.SiliconFlow : WarningProvider);
            window.Navigate(SettingsPage.AI);
            await Task.Delay(900);
            await Capture((FrameworkElement)window.Content, path);
        }
        finally
        {
            settings.PolishProvider = provider;
            settings.PolishModel = model;
        }
    }

    /// <summary>
    /// The pages with lists that grow with the user's data (check_snapshots.py's CROWDED_PAGES): with <c>--crowded</c>
    /// (run_snapshots.py passes it in the English scenarios), each is also captured wide with far more in its lists than
    /// anyone starts with, as <c>crowded-&lt;lang&gt;-&lt;page&gt;.png</c> (WO-51), so a judge sees every list stay bounded.
    /// </summary>
    private static readonly SettingsPage[] CrowdedPages = [SettingsPage.Words, SettingsPage.Apps, SettingsPage.AI];

    /// <summary>
    /// The providers the crowded Providers picture lists as the user's (with OpenRouter, eleven: past the list's search
    /// threshold), as if each had been added; nothing is saved. Empty otherwise. As macOS.
    /// </summary>
    public static IReadOnlyCollection<ProviderId> CrowdedProviders { get; private set; } = [];

    /// <summary>
    /// The Undo foot a snapshot's Words page shows (WO-68's <c>crowded-&lt;lang&gt;-words-undo.png</c>): the
    /// list whose foot it's in, and the name of what was removed from it. Null otherwise. Set and read on the UI thread.
    /// </summary>
    public static (string List, string Name)? UndoSample { get; private set; }

    /// <summary>
    /// The word a snapshot's Words page draws with its star's outline, as with the keyboard on it (WO-200's
    /// <c>crowded-&lt;lang&gt;-words*.png</c>), by its row's ID. Null otherwise. Set and read on the UI thread.
    /// </summary>
    public static string? FocusedStar { get; private set; }

    /// <summary>
    /// The snippet a snapshot's Vocabulary &amp; Style page shows open in its editor, with its variables listed
    /// (<c>style-snippets-&lt;lang&gt;.png</c>, WO-94). Null otherwise.
    /// </summary>
    public static Snippet? SnippetEditing { get; private set; }

    /// <summary>Made-up snippets whose texts hold variables (WO-94), the first open in its editor. As macOS' sampleSnippets.</summary>
    private static List<Snippet> SampleSnippets() =>
    [
        new Snippet { Id = "sample-snippet-today", Trigger = "today line", Expansion = "Today is {date}. {cursor}" },
        new Snippet { Id = "sample-snippet-meeting", Trigger = "meeting note", Expansion = "Meeting with {clipboard} on {weekday} at {time}" },
        new Snippet { Id = "sample-snippet-heading", Trigger = "daily heading", Expansion = "## {date:yyyy-MM-dd}\n- " },
        new Snippet { Id = "sample-snippet-email", Trigger = "my email", Expansion = "tyler@example.com" },
    ];

    /// <summary>
    /// <c>style-snippets-&lt;lang&gt;.png</c> (WO-94): Vocabulary &amp; Style wide with the sample snippets, their variables as
    /// tokens, the first open in its editor with the variables listed, scrolled to the page's end, where Snippets is.
    /// Nothing is saved. As macOS.
    /// </summary>
    private static async Task CaptureSnippetVariables(SettingsWindow window, string directory, AppLanguage language, List<string> log)
    {
        var samples = SampleSnippets();
        var restore = AppSettings.Shared.ShowSampleSnippets(samples);
        SnippetEditing = samples[0];
        try
        {
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Navigate(SettingsPage.Words);
            await Task.Delay(900);
            var snippetsName = $"words-snippets-{language.RawValue()}.png";
            log.Add($"{snippetsName}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px");
            await CaptureScrolledToEnd(window, Path.Combine(directory, snippetsName), log);
        }
        finally
        {
            SnippetEditing = null;
            restore();
        }
    }

    /// <summary>
    /// The provider a snapshot's Providers page shows as just removed, "Removed “OpenAI” · Undo" in its row's place
    /// (<c>providers-removed-&lt;lang&gt;.png</c>, WO-78). Nothing is removed: no pending removal, no credential read or
    /// deleted. Null otherwise. Set and read on the UI thread. As macOS.
    /// </summary>
    public static ProviderId? RemovedProvider { get; private set; }

    /// <summary>
    /// <c>providers-removed-&lt;lang&gt;.png</c> (WO-78, after <c>crowded-&lt;lang&gt;-providers.png</c>): the crowded
    /// Providers page with OpenAI shown as just removed, the app's one Undo look in its row's place. Only this flag says so.
    /// </summary>
    private static async Task CaptureProviderRemoved(SettingsWindow window, string directory, AppLanguage language, List<string> sizes)
    {
        RemovedProvider = ProviderId.OpenAI;
        try
        {
            window.Navigate(SettingsPage.AI);
            await Task.Delay(900);
            var removedName = $"providers-removed-{language.RawValue()}.png";
            sizes.Add($"{removedName}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px, "
                      + $"client {window.AppWindow.ClientSize.Width} × {window.AppWindow.ClientSize.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, removedName));
        }
        finally
        {
            RemovedProvider = null;
        }
    }

    /// <summary>
    /// <c>crowded-&lt;lang&gt;-&lt;page&gt;.png</c> (WO-51): the pages whose lists grow with the user's data, wide (two columns),
    /// with 60 vocabulary terms, 15 learned ones (one not in the vocabulary), 14 snippets, 24 apps and eleven providers. Everything is put back after.
    /// Then <c>crowded-&lt;lang&gt;-style-undo.png</c> (WO-68): Vocabulary &amp; Style after "Neovim" was removed, with its
    /// Undo foot.
    /// </summary>
    private static async Task CaptureCrowded(SettingsWindow window, string directory, AppLanguage language, List<string> sizes)
    {
        string[] terms =
        [
            "Typeless", "OpenRouter", "SwiftUI", "GitHub", "Claude", "Kubernetes", "PostgreSQL", "Figma", "Notion",
            "Linear", "Vercel", "Supabase", "Tailwind", "TypeScript", "WebAssembly", "Grafana", "Prometheus",
            "Terraform", "Datadog", "Sentry", "Cloudflare", "Redis", "Kafka", "GraphQL", "Svelte", "Next.js",
            "Xcode", "WinUI", "Rust", "Zig", "Elixir", "Phoenix", "Deno", "Bun", "pnpm", "Vite", "esbuild",
            "Playwright", "Cypress", "Storybook", "Jira", "Confluence", "Miro", "Loom", "Zoom", "Slack",
            "WeChat", "Feishu", "DingTalk", "Obsidian", "Raycast", "Alfred", "Homebrew", "Neovim", "JetBrains",
            "Mira Lindqvist", "欧阳小晴", "小红书", "TypeList → Typeless", "克劳德 → Claude",
        ];
        var now = DateTimeOffset.Now;
        // Every third word was learned, the newest last as they're stored; one more isn't in the vocabulary, so its row has
        // Add back (WO-179).
        var learned = Enumerable.Range(0, 14).Select(index => new LearnedTerm
        {
            Term = terms[16 + index * 3],
            HeardAs = [$"{terms[16 + index * 3].ToLowerInvariant()} one"],
            Date = now.AddDays(index - 13),
        }).ToList();
        learned.Insert(13, new LearnedTerm { Term = "Excalidraw", HeardAs = ["excalibur draw"], Date = now.AddDays(-1) });
        var snippets = Enumerable.Range(1, 14).Select(index => new Snippet
        {
            Id = $"crowded-snippet-{index}",
            Trigger = $"snippet {index}",
            // The first with a variable (WO-94), shown as a token.
            Expansion = index == 1 ? "Today is {date}, on one line or several." : $"The text snippet {index} puts in, on one line or several.",
        }).ToList();
        string[] apps =
        [
            "Slack", "Outlook", "Terminal", "Teams", "WeChat", "Notion", "Linear", "Figma", "Visual Studio", "Edge",
            "Chrome", "Arc", "Telegram", "Discord", "Zoom", "Word", "Excel", "Obsidian", "Cursor", "VS Code",
            "PowerPoint", "OneNote", "Notepad", "Thunderbird",
        ];
        var profiles = apps.Select((name, index) => new AppProfile
        {
            Id = $"crowded-app-{index}",
            App = name.ToLowerInvariant().Replace(" ", "") + ".exe",
            Name = name,
            PressEnter = index % 3 == 0 ? true : null,
        }).ToList();
        // Two words to always get right (WO-196), the second a name: first in the list, with their stars.
        var restore = AppSettings.Shared.ShowCrowdedSamples(terms, ["kubernetes", "mira lindqvist"], learned, snippets, profiles);
        CrowdedProviders =
        [
            ProviderId.OpenAI, ProviderId.Groq, ProviderId.DeepSeek, ProviderId.Gemini, ProviderId.Anthropic,
            ProviderId.Mistral, ProviderId.XAI, ProviderId.DashScope, ProviderId.Zhipu, ProviderId.Moonshot,
        ];
        // The outline of a star that has the keyboard (WO-200).
        FocusedStar = "jetbrains";
        try
        {
            foreach (var page in CrowdedPages)
            {
                window.Navigate(page);
                await Task.Delay(900);
                var name = $"crowded-{language.RawValue()}-{page.PictureName()}.png";
                sizes.Add($"{name}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px, "
                          + $"client {window.AppWindow.ClientSize.Width} × {window.AppWindow.ClientSize.Height} px");
                await Capture((FrameworkElement)window.Content, Path.Combine(directory, name));
                if (page == SettingsPage.AI) await CaptureProviderRemoved(window, directory, language, sizes);
            }
            // WO-68: the page is built again (Navigate builds it, the page shown or not), with the foot showing.
            AppSettings.Shared.Vocabulary = string.Join(", ", terms.Where(term => term != "Neovim"));
            UndoSample = ("vocabulary", "Neovim");
            window.Navigate(SettingsPage.Words);
            await Task.Delay(900);
            var undoName = $"crowded-{language.RawValue()}-words-undo.png";
            sizes.Add($"{undoName}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px, "
                      + $"client {window.AppWindow.ClientSize.Width} × {window.AppWindow.ClientSize.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, undoName));
            await LogFocusAfterRemoval(window, undoName, sizes);
        }
        finally
        {
            UndoSample = null;
            FocusedStar = null;
            restore();
            CrowdedProviders = [];
            AppSettings.Shared.ShowSampleAppProfiles(SampleAppProfiles);
        }
    }

    /// <summary>
    /// WO-83, after <c>crowded-&lt;lang&gt;-style-undo.png</c> (so the picture is as before): the vocabulary's first ✕ is
    /// given the keyboard focus and pressed, as Tab and Space would, and the element with the focus afterwards is logged in
    /// <c>window-sizes.txt</c>. It should be the ✕ of the next term, not the sidebar's search. The page's Undo is the
    /// snapshot's own model, and the vocabulary is put back with the other crowded samples.
    /// </summary>
    private static async Task LogFocusAfterRemoval(SettingsWindow window, string picture, List<string> log)
    {
        var root = (FrameworkElement)window.Content;
        var names = AppSettings.Shared.VocabularyList.Select(term => L($"移除 {term}", $"Remove {term}")).ToHashSet();
        var removes = Descendant<PageBase>(root) is { } page
            ? Descendants<Button>(page).Where(b => names.Contains(Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b))).ToList()
            : new List<Button>();
        if (removes.Count < 2 || root.XamlRoot is not { } xamlRoot)
        {
            log.Add($"{picture}: focus after a removal: fewer than two terms' ✕ found");
            return;
        }
        var pressed = removes[0];
        var pressedName = Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(pressed);
        var expected = Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(removes[1]);
        var tookFocus = pressed.Focus(FocusState.Keyboard);
        await Task.Delay(300);
        new Microsoft.UI.Xaml.Automation.Peers.ButtonAutomationPeer(pressed).Invoke();
        await Task.Delay(900);
        var focused = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(xamlRoot);
        var focusedName = focused is DependencyObject element ? Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(element) : "";
        var verdict = focusedName == expected ? "the next row's ✕" : "NOT the next row's ✕";
        log.Add($"{picture}: focus after pressing “{pressedName}” (keyboard focus {(tookFocus ? "taken" : "refused")}): "
                + $"{focused?.GetType().Name ?? "nothing"} “{focusedName}”, {verdict} (“{expected}”)");
    }

    /// <summary>The Ask shortcut the WO-84 pictures set: Right Ctrl, one of Ask's ready-made keys (WO-105), as its key's menu sets it.</summary>
    private static readonly OpenTypeless.Input.Hotkey SampleAskShortcut = OpenTypeless.Input.Hotkey.RightControl;

    /// <summary>
    /// The sync row's folder and status in <c>general-sync-on-&lt;lang&gt;.png</c> (WO-84), in place of
    /// <see cref="FolderSync"/>'s: a folder that is never read or written, and a canned "Synced 2 min ago: 3 added,
    /// 1 updated". Null otherwise. Set and read on the UI thread.
    /// </summary>
    public static (string Folder, DateTimeOffset At, SyncFolder.Changes Changes)? SyncSample { get; private set; }

    /// <summary>
    /// The sample modes (WO-125): what a speaker might make, in their own languages (data, so not translated). The third
    /// has the longest name a mode can have, 24 characters, so the HUD's badge is capped. The same as macOS'.
    /// </summary>
    internal static readonly CustomMode[] SampleModes =
    [
        new("snapshot-mode-email", "Email reply",
            "Turn what I said into a reply email: a greeting, short paragraphs and a sign-off.\n"
            + "Keep my points in their order, in a friendly, professional tone. Don't add facts I didn't say, and keep every name, date and number exactly as I said them.\n"
            + "If I mention an attachment, say it's attached. If I ask a question, put it in its own paragraph near the end.\n"
            + "Sign off with “Best,” and my first name.", Starter: "email"),
        new("snapshot-mode-notes", "Notes de réunion",
            "Transforme ce que j’ai dit en notes de réunion : résumé, décisions, puis actions (qui, quoi, quand).", Starter: "meeting"),
        new("snapshot-mode-formal", "Förmliche E-Mail-Antwort",
            "Schreib das Gesagte als förmliche E-Mail-Antwort: Anrede, kurze Absätze, Grußformel. Behalte jeden Punkt.", Starter: "formal"),
    ];

    /// <summary>The sample modes' keys: Ctrl+Alt+1, Ctrl+Alt+2 and Ctrl+Alt+3.</summary>
    private static readonly Hotkey?[] SampleModeKeys =
    [
        new Hotkey(0x31, HotkeyModifiers.Control | HotkeyModifiers.Alt, false, "1"),
        new Hotkey(0x32, HotkeyModifiers.Control | HotkeyModifiers.Alt, false, "2"),
        new Hotkey(0x33, HotkeyModifiers.Control | HotkeyModifiers.Alt, false, "3"),
    ];

    /// <summary>Six modes, the most there can be (<c>modes-custom-modes-full-en.png</c>): the samples and three more, without keys.</summary>
    private static readonly CustomMode[] FullModes =
    [
        .. SampleModes,
        new("snapshot-mode-bullets", "Bullet notes", "Turn what I said into short bullet points, one a line, each starting with “- ”."),
        new("snapshot-mode-commit", "Commit message", "Turn what I said into a Git commit message: a summary line, a blank line, then the body."),
        new("snapshot-mode-prompt", "Prompt for an AI", "Turn what I said into a clear prompt for an AI assistant. Don't answer it.", false),
    ];

    /// <summary>A run with sample data and a key (run_snapshots.py's seeded scenarios: dark, and en-light-used).</summary>
    private static bool SeededRun => Environment.GetEnvironmentVariable("OPENROUTER_API_KEY") is { Length: > 0 };

    /// <summary>
    /// WO-125, WO-216: the speaker's own modes in Modes, with the sample modes where the scenario has none of its own.
    /// <c>modes-own-&lt;lang&gt;.png</c> at the size the window opens at: the list, "Your modes · 3 / 6", beside Email reply's
    /// pane, the first of them. At the minimum, where the two show one at a time, <c>narrow-&lt;lang&gt;-modes-list.png</c> and
    /// <c>narrow-&lt;lang&gt;-modes-own.png</c>. English: <c>modes-mode-model-picker-en.png</c> (WO-171), its model's picker on a
    /// made-up list of 60; and <c>modes-custom-modes-full-en.png</c>, six modes and "6 / 6". As macOS.
    /// </summary>
    private static async Task CaptureCustomModes(SettingsWindow window, string directory, AppLanguage language, List<string> log)
    {
        var settings = AppSettings.Shared;
        var restore = settings.CustomModes.Count == 0 ? settings.ShowSnapshotModes(SampleModes, SampleModeKeys) : null;
        var scale = WindowHelpers.Scale(window.Hwnd);
        var (_, openWidth, openHeight) = SettingsSizes.First(size => size.Prefix == "default");
        var (_, narrowWidth, narrowHeight) = SettingsSizes.First(size => size.Prefix == "narrow");
        var yours = new SettingsAnchor(SettingsPage.Modes, HomeModes.SectionTitle, L("你的模式", "Your modes"));
        var list = new SettingsAnchor(SettingsPage.Modes, HomeModes.SectionTitle);
        async Task Landed(SettingsAnchor anchor, double width, double height, string name)
        {
            // Away and back, so the page is built again with the modes shown, at this size.
            window.Navigate(SettingsPage.Home);
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(width * scale), (int)Math.Round(height * scale)));
            await Task.Delay(300);
            window.Land(anchor);
            await Task.Delay(1200);
            var scroller = Descendant<PageBase>((FrameworkElement)window.Content)?.Scroller;
            log.Add($"{name}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px, "
                    + $"scrolled to {scroller?.VerticalOffset ?? 0:0} of {scroller?.ScrollableHeight ?? 0:0} DIP");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, name));
        }
        try
        {
            await Landed(yours, openWidth, openHeight, $"modes-own-{language.RawValue()}.png");
            await Landed(list, narrowWidth, narrowHeight, $"narrow-{language.RawValue()}-modes-list.png");
            var email = SampleModes[0];
            var restoreEmail = settings.CustomModeById(email.Id) == null ? settings.ShowSnapshotModes(SampleModes, SampleModeKeys) : null;
            try
            {
                await CaptureModeEditor(window, email, narrowWidth, narrowHeight, directory, $"narrow-{language.RawValue()}-modes-own.png", log);
                if (language == AppLanguage.En)
                {
                    ModelLists.Sample = SampleModels;
                    ModeEditor.ShowsPickerInSnapshots = true;
                    try
                    {
                        await CaptureModeEditor(window, email, openWidth, openHeight, directory, $"modes-mode-model-picker-{language.RawValue()}.png", log);
                    }
                    finally
                    {
                        ModelLists.Sample = null;
                        ModeEditor.ShowsPickerInSnapshots = false;
                    }
                }
            }
            finally
            {
                restoreEmail?.Invoke();
            }
            if (language != AppLanguage.En) return;
            var restoreFull = settings.ShowSnapshotModes(FullModes, SampleModeKeys);
            try
            {
                await Landed(yours, openWidth, openHeight, $"modes-custom-modes-full-{language.RawValue()}.png");
            }
            finally
            {
                restoreFull();
            }
        }
        finally
        {
            restore?.Invoke();
        }
    }

    /// <summary>The pane of one of the speaker's own (WO-170), as a click on its row opens it.</summary>
    private static async Task CaptureModeEditor(SettingsWindow window, CustomMode mode, double width, double height, string directory,
                                                string name, List<string> log, double down = 0)
    {
        var scale = WindowHelpers.Scale(window.Hwnd);
        ShortcutPage.OpenCustomInSnapshots = mode.Name;
        try
        {
            // Away and back, so the page is built again with the editor open, at this size.
            window.Navigate(SettingsPage.Home);
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(width * scale), (int)Math.Round(height * scale)));
            await Task.Delay(300);
            window.Navigate(SettingsPage.Modes);
            await Task.Delay(1200);
            var scroller = Descendant<PageBase>((FrameworkElement)window.Content)?.Scroller;
            log.Add($"{name}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px, "
                    + $"{scroller?.ScrollableHeight ?? 0:0} DIP to scroll");
            if (down > 0 && scroller is not null)
            {
                scroller.ChangeView(null, Math.Min(down, scroller.ScrollableHeight), null, true);
                scroller.UpdateLayout();
                await Task.Delay(300);
            }
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, name));
        }
        finally
        {
            ShortcutPage.OpenCustomInSnapshots = null;
        }
    }

    /// <summary>
    /// WO-178: "Try it" with a made-up result, once a custom mode's pictures are taken; nothing is sent. English:
    /// <c>modes-try-en.png</c>, Email reply's pane at the size the window opens at, its context on "Selected text": the result
    /// stands in its stage, at the pane's top. German: <c>narrow-de-modes-try.png</c>, the same at the minimum, the stage's
    /// sides stacked. As macOS.
    /// </summary>
    private static async Task CaptureTrials(SettingsWindow window, string directory, AppLanguage language, List<string> log)
    {
        if (language is not (AppLanguage.En or AppLanguage.De)) return;
        var isEnglish = language == AppLanguage.En;
        var scale = WindowHelpers.Scale(window.Hwnd);
        var (_, width, height) = SettingsSizes.First(size => size.Prefix == (isEnglish ? "default" : "narrow"));
        var email = SampleModes[0] with { Context = ModeContext.Selection };
        TrialOutcome.Answered Answer(string text) => new(text, "google/gemini-3.1-flash-lite", ProviderId.OpenRouter, 1.2, Cost: 0.0004);
        async Task Shown(string name)
        {
            // Away and back, so the page is built again with the result, at this size.
            window.Navigate(SettingsPage.Home);
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(width * scale), (int)Math.Round(height * scale)));
            await Task.Delay(300);
            window.Navigate(SettingsPage.Modes);
            await Task.Delay(1200);
            log.Add($"{name}: {Descendant<PageBase>((FrameworkElement)window.Content)?.Scroller?.ScrollableHeight ?? 0:0} DIP to scroll");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, name));
        }
        var restore = AppSettings.Shared.ShowSnapshotModes([email, .. SampleModes.Skip(1)], SampleModeKeys);
        try
        {
            TryIt.Sample = (TrialSampleText, Answer(TrialSampleReply), ModeContext.Selection);
            ShortcutPage.OpenCustomInSnapshots = email.Name;
            await Shown(isEnglish ? $"modes-try-{language.RawValue()}.png" : $"narrow-{language.RawValue()}-modes-try.png");
        }
        finally
        {
            TryIt.Sample = null;
            ShortcutPage.OpenCustomInSnapshots = null;
            restore();
        }
    }

    /// <summary>
    /// WO-194, WO-216 (with <c>--history-long</c>, en-light-used): the built-in modes' panes, as a click on their rows opens
    /// them, at the size the window opens at: <c>modes-dictate-en.png</c>, with a made-up result of its trial and what clean-up
    /// changed, <c>modes-ask-en.png</c> (Ask on its sample key, four questions asked lately), <c>modes-edit-en.png</c>,
    /// <c>modes-translate-en.png</c> and <c>modes-keys-en.png</c>, the keys; then Dictate, Ask and the keys in German
    /// (<c>modes-dictate-de.png</c>…), there and at the minimum, the stage's sides stacked (<c>narrow-de-modes-dictate.png</c>…).
    /// Ask in German has nothing asked yet. Nothing is sent. As macOS.
    /// </summary>
    private static async Task CaptureModePages(SettingsWindow window, string directory, List<string> log)
    {
        var settings = AppSettings.Shared;
        var askBefore = settings.Shortcut(ShortcutAction.Ask);
        var languageBefore = settings.AppLanguage;
        var scale = WindowHelpers.Scale(window.Hwnd);
        async Task Shown(SettingsAnchor anchor, string size, string name)
        {
            var (_, width, height) = SettingsSizes.First(entry => entry.Prefix == size);
            // Away and back, so the page is built again in this language, at this size.
            window.Navigate(SettingsPage.Home);
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(width * scale), (int)Math.Round(height * scale)));
            await Task.Delay(300);
            window.Land(anchor);
            await Task.Delay(1200);
            var scroller = Descendant<PageBase>((FrameworkElement)window.Content)?.Scroller;
            log.Add($"{name}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px, "
                    + $"{scroller?.ScrollableHeight ?? 0:0} DIP to scroll");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, name));
        }
        static SettingsAnchor Keys() => new(SettingsPage.Modes, HomeModes.SectionTitle, ModesList.KeysTitle);
        settings.SetShortcut(ShortcutAction.Ask, SampleAskShortcut);
        try
        {
            TryIt.Sample = (UiLines.TrialSampleRaw,
                new TrialOutcome.Answered("Could you send me the slides before lunch?", "google/gemini-3.1-flash-lite", ProviderId.OpenRouter, 1.2, Cost: 0.0004), ModeContext.None);
            await Shown(HomeMode.Dictate.Anchor(), "default", "modes-dictate-en.png");
            TryIt.Sample = null;
            AskPage.Sample = AskedSample;
            await Shown(HomeMode.Ask.Anchor(), "default", "modes-ask-en.png");
            AskPage.Sample = null;
            await Shown(HomeMode.EditSelection.Anchor(), "default", "modes-edit-en.png");
            await Shown(HomeMode.Translate.Anchor(), "default", "modes-translate-en.png");
            await Shown(Keys(), "default", "modes-keys-en.png");
            settings.AppLanguage = AppLanguage.De;
            await Shown(HomeMode.Dictate.Anchor(), "default", "modes-dictate-de.png");
            await Shown(HomeMode.Ask.Anchor(), "default", "modes-ask-de.png");
            await Shown(Keys(), "default", "modes-keys-de.png");
            await Shown(HomeMode.Dictate.Anchor(), "narrow", "narrow-de-modes-dictate.png");
            await Shown(HomeMode.Ask.Anchor(), "narrow", "narrow-de-modes-ask.png");
            await Shown(Keys(), "narrow", "narrow-de-modes-keys.png");
        }
        finally
        {
            TryIt.Sample = null;
            AskPage.Sample = null;
            settings.AppLanguage = languageBefore;
            settings.SetShortcut(ShortcutAction.Ask, askBefore);
        }
    }

    /// <summary>What was asked lately in <c>modes-ask-en.png</c> (WO-216), made up, with the times as they'd stand there. As macOS'.</summary>
    private static readonly (AskedLately.Asked Entry, string Stamp)[] AskedSample =
    [
        (new("snapshot-asked-1", "How long does a soft-boiled egg take?", "About six minutes, from the moment the water boils.", default), "10:42 AM"),
        (new("snapshot-asked-2", "What’s the difference between a merge and a rebase?", "A merge joins two branches with a new commit; a rebase moves your commits onto the other branch, so the history stays a line.", default), "9:15 AM"),
        (new("snapshot-asked-3", "Is this email too long?", "A little. The second paragraph repeats the first; without it, the question at the end is easier to find.", default), "Yesterday"),
        (new("snapshot-asked-4", "What’s the capital of Australia?", "Canberra.", default), "Mon"),
    ];

    private static AppVersion? _homeUpdatedTo;

    /// <summary>Set for the pictures of Home's "Teach a mode" (WO-210); no other picture of Home shows it.</summary>
    public static bool TeachesMode { get; private set; }

    /// <summary>
    /// WO-210 (with <c>--history-long</c>, en-light-used): Home offering "Teach a mode", which needs no mode of the speaker's
    /// own: <c>default-en-home-teach.png</c> at the size the window opens at, and
    /// <c>narrow-de-home-teach.png</c> in German at the minimum, scrolled to the row. Then Home after an update that installed
    /// by itself (4.13): <c>default-en-home-updated.png</c> and <c>narrow-de-home-updated.png</c>; and General's Install automatically,
    /// on: <c>default-en-settings-general-updates.png</c> and <c>narrow-de-settings-general-updates.png</c>. As macOS.
    /// </summary>
    private static async Task CaptureHomeTeach(SettingsWindow window, string directory, List<string> log)
    {
        var settings = AppSettings.Shared;
        var languageBefore = settings.AppLanguage;
        var scale = WindowHelpers.Scale(window.Hwnd);
        async Task Shown(string size, double distance, string name)
        {
            var (_, width, height) = SettingsSizes.First(entry => entry.Prefix == size);
            // Away and back, so the page is built again in this language, at this size.
            window.Navigate(SettingsPage.Modes);
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(width * scale), (int)Math.Round(height * scale)));
            await Task.Delay(300);
            if (_homeUpdatedTo is { } version) Updater.Shared.ShowSample(Updater.UpdatePhase.Idle, updatedTo: version);
            window.Navigate(SettingsPage.Home);
            await Task.Delay(1200);
            var root = (FrameworkElement)window.Content;
            if (distance > 0 && Descendant<PageBase>(root)?.Scroller is { } scroller)
            {
                scroller.ChangeView(null, Math.Min(distance, scroller.ScrollableHeight), null, true);
                scroller.UpdateLayout();
                await Task.Delay(300);
                log.Add($"{name}: scrolled to {scroller.VerticalOffset:0} of {scroller.ScrollableHeight:0} DIP");
            }
            await Capture(root, Path.Combine(directory, name));
        }
        // General landed on Install automatically, switched on, with an update waiting for its moment.
        async Task InstallsByItself(AppLanguage language, string size, string name)
        {
            settings.AppLanguage = language;
            settings.AutoInstallUpdates = true;
            var page = UpdateCheck.PageUrl(AppVersion.Parse("4.14.0")!);
            Updater.Shared.ShowSample(Updater.UpdatePhase.Ready, update: new AvailableUpdate(AppVersion.Parse("4.14.0")!, "", "", page, "", page, 0, null));
            var (_, width, height) = SettingsSizes.First(entry => entry.Prefix == size);
            window.Navigate(SettingsPage.Modes);
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(width * scale), (int)Math.Round(height * scale)));
            await Task.Delay(300);
            window.Land(new SettingsAnchor(SettingsPage.General, L("更新", "Updates"), L("自动安装更新", "Install automatically")));
            await Task.Delay(1200);
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, name));
        }
        var installsBefore = settings.AutoInstallUpdates;
        var restore = settings.ShowSnapshotModes([], []);
        TeachesMode = true;
        try
        {
            await Shown("default", 0, "default-en-home-teach.png");
            settings.AppLanguage = AppLanguage.De;
            await Shown("narrow", 660, "narrow-de-home-teach.png");
            TeachesMode = false;
            settings.AppLanguage = AppLanguage.En;
            // Leaving Home takes the notice back, so it's given as Home is about to be built.
            _homeUpdatedTo = AppVersion.Parse("4.13.0");
            await Shown("default", 0, "default-en-home-updated.png");
            settings.AppLanguage = AppLanguage.De;
            await Shown("narrow", 0, "narrow-de-home-updated.png");
            _homeUpdatedTo = null;
            await InstallsByItself(AppLanguage.En, "default", "default-en-settings-general-updates.png");
            await InstallsByItself(AppLanguage.De, "narrow", "narrow-de-settings-general-updates.png");
        }
        finally
        {
            _homeUpdatedTo = null;
            TeachesMode = false;
            settings.AutoInstallUpdates = installsBefore;
            Updater.Shared.ShowSample(Updater.UpdatePhase.Idle);
            settings.AppLanguage = languageBefore;
            restore();
        }
    }

    /// <summary>What was said, and the reply the sample Email reply makes of it, in the trial's pictures. As macOS'.</summary>
    private const string TrialSampleText = "um tell Dana thanks for the draft I'll send comments by Friday and uh can we move the call to Monday";
    private const string TrialSampleReply = "Hi Dana,\n\nThanks for the draft. I'll send my comments by Friday.\n\nCould we move our call to Monday?\n\nBest,\nSam";

    /// <summary>Sixty made-up models (WO-171), long names among them: what a provider with everybody's models lists. As macOS'.</summary>
    private static List<ModelInfo> SampleModels => Enumerable.Range(1, 20)
        .SelectMany(number => new[] { $"anthropic/claude-sample-{number}", $"google/gemini-sample-{number}-flash-lite", $"openai/gpt-sample-{number}-mini" })
        .Select(id => new ModelInfo(id, id)).ToList();

    /// <summary>Set for <c>narrow-en-history-list.png</c> (WO-125): History at its minimum opens on its list, not on the detail.</summary>
    public static bool HistoryListAlone { get; private set; }

    /// <summary>
    /// WO-125 (with <c>--history-long</c>, en-light-used): <c>history-custom-&lt;lang&gt;.png</c>, History wide on a
    /// made-up dictation in the sample mode Email reply, its chip with the mode's name; then
    /// <c>narrow-&lt;lang&gt;-history-list.png</c>, History at its minimum on its list (17a issue 7). Nothing is run or
    /// saved. As macOS.
    /// </summary>
    private static async Task CaptureHistoryCustom(SettingsWindow window, string directory, AppLanguage language, List<string> log)
    {
        var record = new DictationRecord
        {
            Id = "snapshot-custom",
            Date = DateTimeOffset.Now.AddSeconds(-60),
            Status = DictationStatus.Done,
            Duration = 6.2,
            Mode = CustomModes.RecordMode,
            CustomModeName = SampleModes[0].Name,
            CustomModeId = SampleModes[0].Id,
            RawText = "tell Dana thanks for the draft I'll send comments by Friday and can we move the call to Monday",
            PolishedText = "Hi Dana,\n\nThanks for the draft. I'll send my comments by Friday.\n\nCould we move our call to Monday?\n\nBest,\nSam",
        };
        var removeRecord = HistoryStore.Shared.ShowSnapshotSample(record);
        HistorySelection = record.Id;
        try
        {
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Navigate(SettingsPage.History);
            await Task.Delay(1200);
            var chipName = $"history-custom-{language.RawValue()}.png";
            log.Add($"{chipName}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, chipName));
            HistorySelection = null;
            HistoryListAlone = true;
            var scale = WindowHelpers.Scale(window.Hwnd);
            var (_, narrowWidth, narrowHeight) = SettingsSizes.First(size => size.Prefix == "narrow");
            window.Navigate(SettingsPage.Home);
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(narrowWidth * scale), (int)Math.Round(narrowHeight * scale)));
            await Task.Delay(300);
            window.Navigate(SettingsPage.History);
            await Task.Delay(1500);
            var listName = $"narrow-{language.RawValue()}-history-list.png";
            log.Add($"{listName}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px, "
                    + $"client {window.AppWindow.ClientSize.Width} × {window.AppWindow.ClientSize.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, listName));
        }
        finally
        {
            HistoryListAlone = false;
            HistorySelection = null;
            removeRecord();
        }
    }

    /// <summary>
    /// WO-146 (with <c>--history-long</c>, en-light-used): <c>history-redone-&lt;lang&gt;.png</c>, History wide on a made-up
    /// dictation redone twice, a clean-up again and then Email reply over it, with "Earlier versions · 2" open (WO-142)
    /// under what was said: each with its label, its time, Copy and Use this version. Nothing is run or saved. As macOS.
    /// </summary>
    private static async Task CaptureHistoryRedone(SettingsWindow window, string directory, AppLanguage language, List<string> log)
    {
        var now = DateTimeOffset.Now;
        const string light = "Tell Sam the launch moved to Thursday, and ask whether the slides can be ready by Wednesday.";
        const string standard = "Tell Sam the launch moved to Thursday and ask if the slides can be ready by Wednesday.";
        var record = new DictationRecord
        {
            Id = "snapshot-redone",
            Date = now.AddSeconds(-300),
            Status = DictationStatus.Done,
            Duration = 5.4,
            Mode = CustomModes.RecordMode,
            CustomModeName = SampleModes[0].Name,
            CustomModeId = SampleModes[0].Id,
            RawText = "tell Sam the launch moved to Thursday and ask if the slides can be ready by Wednesday",
            PolishedText = "Hi Sam,\n\nThe launch has moved to Thursday. Could the slides be ready by Wednesday?\n\nBest,\nDana",
            VersionLabel = SampleModes[0].Name,
            EarlierVersions =
            [
                new EarlierVersion { Text = light, Label = RedoVersions.Label(null, null, false, PolishStrength.Light), At = now.AddSeconds(-60), PolishedText = light },
                new EarlierVersion { Text = standard, Label = RedoVersions.Label(null, null, false, PolishStrength.Standard), At = now.AddSeconds(-120), PolishedText = standard },
            ],
        };
        var removeRecord = HistoryStore.Shared.ShowSnapshotSample(record);
        HistorySelection = record.Id;
        HistoryVersionsOpen = true;
        try
        {
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Navigate(SettingsPage.History);
            await Task.Delay(1200);
            var name = $"history-redone-{language.RawValue()}.png";
            log.Add($"{name}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, name));
        }
        finally
        {
            HistoryVersionsOpen = false;
            HistorySelection = null;
            removeRecord();
        }
    }

    /// <summary>
    /// WO-146 (with <c>--history-long</c>, en-light-used): <c>apps-mode-&lt;lang&gt;.png</c>, the Apps page at the size the
    /// window opens at with Outlook first and open, its Mode on Email reply (WO-135), so the fold under a mode shows, then
    /// <c>apps-closed-&lt;lang&gt;.png</c>, every app closed (WO-173). The sample profiles in another order for these alone.
    /// Then WO-209's: <c>apps-website-&lt;lang&gt;.png</c>, a website first and open, and
    /// <c>apps-website-error-&lt;lang&gt;.png</c>, every one closed and Add website's field with a word no website is called.
    /// </summary>
    private static async Task CaptureAppsMode(SettingsWindow window, string directory, AppLanguage language, List<string> log)
    {
        var samples = SampleAppProfiles;
        AppSettings.Shared.ShowSampleAppProfiles(samples.Where(p => p.Id == "sample-outlook").Concat(samples.Where(p => p.Id != "sample-outlook")));
        try
        {
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Navigate(SettingsPage.Apps);
            await Task.Delay(1200);
            var name = $"apps-mode-{language.RawValue()}.png";
            log.Add($"{name}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px, "
                    + $"client {window.AppWindow.ClientSize.Width} × {window.AppWindow.ClientSize.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, name));
            // WO-173: and the page as it opens, no app open.
            AppsClosed = true;
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Navigate(SettingsPage.Apps);
            await Task.Delay(1200);
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, $"apps-closed-{language.RawValue()}.png"));
            // WO-209: a website's settings, open, then the field that adds one with what it says about a wrong address.
            AppSettings.Shared.ShowSampleAppProfiles(AppSettings.Shared.AppProfiles.Prepend(SampleWebsite).ToList());
            foreach (var (picture, typed) in new[] { ("apps-website", (string?)null), ("apps-website-error", "gmail") })
            {
                AppsClosed = typed != null;
                WebsiteTyped = typed;
                window.Navigate(SettingsPage.Home);
                await Task.Delay(300);
                window.Navigate(SettingsPage.Apps);
                await Task.Delay(1200);
                await Capture((FrameworkElement)window.Content, Path.Combine(directory, $"{picture}-{language.RawValue()}.png"));
            }
        }
        finally
        {
            AppsClosed = false;
            WebsiteTyped = null;
            AppSettings.Shared.ShowSampleAppProfiles(SampleAppProfiles);
        }
    }

    /// <summary>
    /// The first line of the sample Email reply's instruction, its whole instruction in
    /// <c>modes-custom-mode-context-&lt;lang&gt;.png</c> (WO-156).
    /// </summary>
    private const string ContextSampleInstruction = "Turn what I said into a reply email: a greeting, short paragraphs and a sign-off.";

    /// <summary>
    /// WO-156 (with <c>--history-long</c>, en-light-used): <c>modes-custom-mode-context-&lt;lang&gt;.png</c>, the sample
    /// Email reply's editor at the size the window opens at, on a short instruction, with its Context on "Selected text"
    /// (WO-152) and the app it runs in as a chip. Nothing is saved. As macOS.
    /// </summary>
    private static async Task CaptureCustomModeContext(SettingsWindow window, string directory, AppLanguage language, List<string> log)
    {
        var settings = AppSettings.Shared;
        var email = SampleModes[0] with
        {
            Instruction = ContextSampleInstruction,
            Context = ModeContext.Selection,
            // What the mode does, shown at the top of its page by its own example (WO-201).
            Examples = new ExampleList([new("ask Priya if the invoice went out", "Hi Priya,\n\nHas the invoice gone out?\n\nBest,\nSam")]),
        };
        var restore = settings.ShowSnapshotModes([email, .. SampleModes.Skip(1)], SampleModeKeys);
        try
        {
            var (_, openWidth, openHeight) = SettingsSizes.First(size => size.Prefix == "default");
            await CaptureModeEditor(window, email, openWidth, openHeight, directory, $"modes-custom-mode-context-{language.RawValue()}.png", log, down: 48);
        }
        finally
        {
            restore();
        }
    }

    /// <summary>
    /// WO-188 (with <c>--history-long</c>, en-light-used): <c>modes-new-&lt;lang&gt;.png</c>, Modes at the size
    /// the window opens at with the sample modes and New mode's chooser open, Email reply already a mode. Nothing is made. As
    /// macOS.
    /// </summary>
    private static async Task CaptureNewMode(SettingsWindow window, string directory, AppLanguage language, List<string> log)
    {
        var restore = AppSettings.Shared.ShowSnapshotModes(SampleModes, SampleModeKeys);
        ShortcutPage.ChoosesInSnapshots = true;
        try
        {
            var scale = WindowHelpers.Scale(window.Hwnd);
            var (_, width, height) = SettingsSizes.First(size => size.Prefix == "default");
            // Away and back, so the page is built again with the chooser open, at this size.
            window.Navigate(SettingsPage.Home);
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(width * scale), (int)Math.Round(height * scale)));
            await Task.Delay(300);
            window.Navigate(SettingsPage.Modes);
            await Task.Delay(1200);
            log.Add($"modes-new: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, $"modes-new-{language.RawValue()}.png"));
        }
        finally
        {
            ShortcutPage.ChoosesInSnapshots = false;
            restore();
        }
    }

    /// <summary>
    /// WO-195 (with <c>--history-long</c>, en-light-used): <c>modes-mode-examples-&lt;lang&gt;.png</c>, the sample Email
    /// reply's pane at the size the window opens at, scrolled to its two examples under the instruction, their fold open;
    /// the second has one field filled and says so (WO-203). Nothing is saved. As macOS.
    /// </summary>
    private static async Task CaptureModeExamples(SettingsWindow window, string directory, AppLanguage language, List<string> log)
    {
        var email = SampleModes[0] with
        {
            Instruction = ContextSampleInstruction,
            Examples = new ExampleList(
            [
                new("um tell Jo I'm running ten minutes late, sorry",
                    "Hi Jo,\n\nI'm running ten minutes late. Sorry about that.\n\nBest,\nSam"),
                new("ask Priya if the invoice went out"),
            ]),
        };
        var restore = AppSettings.Shared.ShowSnapshotModes([email, .. SampleModes.Skip(1)], SampleModeKeys);
        ModeExamplesSection.OpensInSnapshots = true;
        try
        {
            var (_, width, height) = SettingsSizes.First(size => size.Prefix == "default");
            await CaptureModeEditor(window, email, width, height, directory, $"modes-mode-examples-{language.RawValue()}.png", log, down: 460);
        }
        finally
        {
            ModeExamplesSection.OpensInSnapshots = false;
            restore();
        }
    }

    /// <summary>
    /// WO-84: what the Ask and sync features look like once switched on, which no other picture shows. Each is set
    /// through the app's own settings (and put back) or a snapshot flag; nothing is asked, recorded or synced.
    /// <c>shortcut-ask-set-&lt;lang&gt;.png</c>: Modes on Ask, its key Right Ctrl, one of its ready-made ones (WO-105).
    /// <c>modes-keys-mouse-&lt;lang&gt;.png</c>: the keys' pane, the back button dictating beside the key (4.12).
    /// <c>history-question-&lt;lang&gt;.png</c>: History on a sample question (never saved), its badge and Answer section.
    /// <c>general-sync-on-&lt;lang&gt;.png</c>: General with the sync row on a sample OneDrive folder, synced 2 min ago.
    /// (The panel's Ask tile, <c>popover-&lt;lang&gt;-ask.png</c>, is taken with the other panels.)
    /// </summary>
    private static async Task CaptureAskAndSync(SettingsWindow window, string directory, AppLanguage language, List<string> log)
    {
        var settings = AppSettings.Shared;
        var askBefore = settings.Shortcut(ShortcutAction.Ask);
        settings.SetShortcut(ShortcutAction.Ask, SampleAskShortcut);
        try
        {
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Land(HomeMode.Ask.Anchor());
            await Task.Delay(900);
            var shortcutName = $"shortcut-ask-set-{language.RawValue()}.png";
            log.Add($"{shortcutName}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, shortcutName));
        }
        finally
        {
            settings.SetShortcut(ShortcutAction.Ask, askBefore);
        }

        var mouseBefore = settings.Shortcut(ShortcutAction.Dictate);
        settings.SetShortcut(ShortcutAction.Dictate, OpenTypeless.Input.Hotkey.Mouse(MouseButtons.Back));
        try
        {
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Land(new SettingsAnchor(SettingsPage.Modes, L("听写快捷键", "Dictation shortcut")));
            await Task.Delay(900);
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, $"modes-keys-mouse-{language.RawValue()}.png"));
        }
        finally
        {
            settings.SetShortcut(ShortcutAction.Dictate, mouseBefore);
        }

        // A made-up question and answer, as the card showed it (no request), first in History and never saved.
        var question = new DictationRecord
        {
            Id = "snapshot-question",
            Date = DateTimeOffset.Now.AddSeconds(-90),
            Status = DictationStatus.Done,
            Duration = 3.4,
            Mode = AskCommand.RecordMode,
            RawText = "What's the git command to undo the last commit?",
            Answer = "git reset --soft HEAD~1\nThis undoes the commit and keeps its changes staged. Use --hard instead to drop them too.",
        };
        var removeQuestion = HistoryStore.Shared.ShowSnapshotSample(question);
        HistorySelection = question.Id;
        try
        {
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Navigate(SettingsPage.History);
            await Task.Delay(1200);
            var historyName = $"history-question-{language.RawValue()}.png";
            log.Add($"{historyName}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, historyName));
        }
        finally
        {
            HistorySelection = null;
            removeQuestion();
        }

        // A folder under OneDrive that is only shown, never opened.
        var oneDrive = Environment.GetEnvironmentVariable("OneDrive") is { Length: > 0 } root ? root : @"C:\Users\Sample\OneDrive";
        SyncSample = (Path.Combine(oneDrive, "OpenTypeless"), DateTimeOffset.Now.AddMinutes(-2), new SyncFolder.Changes(Added: 3, Updated: 1));
        try
        {
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Navigate(SettingsPage.General);
            await Task.Delay(900);
            var generalName = $"general-sync-on-{language.RawValue()}.png";
            log.Add($"{generalName}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, generalName));

            // WO-86: general-sync-kept-<lang>.png, the same row once the last sync kept older versions ("… · 4 older
            // versions kept", and Review… among the buttons, WO-89), with the list Review… opens over the page. Made-up
            // versions, never synced.
            SyncKeptSample = KeptSample();
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Navigate(SettingsPage.General);
            await Task.Delay(900);
            if (window.Content is FrameworkElement { XamlRoot: { } keptRoot } keptContent)
            {
                var keptDialog = new KeptVersionsDialog(keptRoot, SyncKeptSample);
                keptDialog.ShowForSnapshot();
                try
                {
                    await Task.Delay(900);
                    var keptName = $"general-sync-kept-{language.RawValue()}.png";
                    log.Add($"{keptName}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px");
                    await Capture(keptContent, Path.Combine(directory, keptName), popups: true);
                }
                finally
                {
                    keptDialog.Hide();
                    await Task.Delay(300);
                }
            }
        }
        finally
        {
            SyncSample = null;
            SyncKeptSample = null;
        }
    }

    /// <summary>
    /// The kept versions, device names and this PC's ID in <c>general-sync-kept-&lt;lang&gt;.png</c> (WO-86), in place of
    /// <see cref="FolderSync"/>'s; null otherwise. Set and read on the UI thread.
    /// </summary>
    public static KeptVersionsDialog.Sample? SyncKeptSample { get; private set; }

    /// <summary>
    /// Four made-up kept versions, newest first: a snippet and a mode (WO-199) from a Mac, a style note from another PC, and a
    /// learned term removed here that the Mac still had. The same as macOS' with the computers swapped.
    /// </summary>
    private static KeptVersionsDialog.Sample KeptSample()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        const long Minute = 60_000;
        SyncFolder.KeptVersion MakeVersion(string collection, string key, System.Text.Json.Nodes.JsonObject? current,
                                       System.Text.Json.Nodes.JsonObject keptValue, string from, long ago) =>
            new(collection, key, SyncFolder.KeptName(collection, current ?? keptValue, key), current, keptValue, from,
                now - (ago + 30) * Minute, now - ago * Minute);
        System.Text.Json.Nodes.JsonObject MakeMode(string instruction) => SyncFolder.ModeValue(new CustomMode("sample-mode", "Email reply", instruction));
        var versions = new List<SyncFolder.KeptVersion>
        {
            MakeVersion("snippets", "addr", SyncFolder.SnippetValue("addr", "12 Oak St"), SyncFolder.SnippetValue("addr", "12 Oak Street"), "sample-mac", 2),
            MakeVersion("modes", "sample-mode", MakeMode("A short, friendly reply."), MakeMode("A short, formal reply."), "sample-mac", 40),
            MakeVersion("settings", "styleNote", SyncFolder.SettingValue("styleNote", "Short sentences. Plain words."),
                    SyncFolder.SettingValue("styleNote", "Short sentences."), "sample-laptop", 180),
            MakeVersion("learned", "lovelace", null, SyncFolder.LearnedValue("Lovelace", ["love lace"], DateTimeOffset.Now), "sample-mac", 600),
        };
        return new KeptVersionsDialog.Sample(versions,
            new Dictionary<string, string> { ["sample-mac"] = "Ada's MacBook Pro", ["sample-laptop"] = "Travel-Laptop" }, "sample-pc");
    }

    /// <summary>
    /// The dictation History shows in a snapshot in place of the newest (<c>--history-long</c>, WO-64); null otherwise.
    /// Set and read on the UI thread only.
    /// </summary>
    public static string? HistorySelection { get; private set; }

    /// <summary>
    /// The filter chip History opens with in a snapshot (<c>history-filter-questions-&lt;lang&gt;.png</c>, WO-99); null for
    /// All. Set and read on the UI thread only.
    /// </summary>
    public static HistoryKind? HistoryKindFilter { get; private set; }

    /// <summary>
    /// A made-up conversation of three questions (WO-99), oldest first, as History saves one: the follow-ups point to the
    /// first by AskThread. Never asked, never saved. The same on macOS.
    /// </summary>
    internal static List<DictationRecord> SampleConversation()
    {
        (string Question, string Answer, double Seconds)[] turns =
        [
            ("What's the git command to see the last five commits on one line each?",
             "git log --oneline -5\nEach line is a commit's short hash and its message.", 3.1),
            ("How do I see what changed in the second one?",
             "git show HEAD~1\nThis prints that commit's message and its changes.", 2.4),
            ("And only the names of the files?",
             "git show --name-only HEAD~1\nThis lists the files the commit changed, without the changes.", 1.8),
        ];
        var now = DateTimeOffset.Now;
        return turns.Select((turn, index) => new DictationRecord
        {
            Id = $"snapshot-ask-{index + 1}",
            Date = now.AddMinutes(index - 3),
            Status = DictationStatus.Done,
            Duration = turn.Seconds,
            Mode = AskCommand.RecordMode,
            RawText = turn.Question,
            Answer = turn.Answer,
            AskThread = index == 0 ? null : "snapshot-ask-1",
        }).ToList();
    }

    /// <summary>
    /// WO-99 (with <c>--history-long</c>, en-light-used): <c>history-conversation-&lt;lang&gt;.png</c>, History wide on the
    /// second turn of a made-up three-turn conversation, its "Conversation" under the answer; then
    /// <c>history-filter-questions-&lt;lang&gt;.png</c>, History with the Questions chip on, on the newest question.
    /// Nothing is asked or saved. As macOS.
    /// </summary>
    private static async Task CaptureHistoryConversation(SettingsWindow window, string directory, AppLanguage language, List<string> log)
    {
        var turns = SampleConversation();
        // Oldest first, each put first in History, so the newest ends on top.
        var removals = turns.Select(turn => HistoryStore.Shared.ShowSnapshotSample(turn)).ToList();
        HistorySelection = turns[1].Id;
        try
        {
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Navigate(SettingsPage.History);
            await Task.Delay(1200);
            var conversationName = $"history-conversation-{language.RawValue()}.png";
            log.Add($"{conversationName}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, conversationName));
            HistorySelection = null;
            HistoryKindFilter = HistoryKind.Question;
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Navigate(SettingsPage.History);
            await Task.Delay(1200);
            var filterName = $"history-filter-questions-{language.RawValue()}.png";
            log.Add($"{filterName}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, filterName));
        }
        finally
        {
            HistorySelection = null;
            HistoryKindFilter = null;
            for (var i = removals.Count - 1; i >= 0; i--) removals[i]();
        }
    }

    /// <summary>
    /// <c>--history-long</c> (WO-64; run_snapshots.py passes it in en-light-used, whose data has a dictation of about
    /// 3,000 characters that clean-up rewrote): History wide on the longest dictation that clean-up changed, as
    /// <c>history-long-&lt;lang&gt;.png</c>, then its detail (the scroller with the most below) at its end, past
    /// what was said, which is open (as in every snapshot) and compared at once, as
    /// <c>history-long-end-&lt;lang&gt;.png</c>, and after Next (WO-85) as <c>history-long-next-&lt;lang&gt;.png</c>. As
    /// macOS.
    /// </summary>
    private static async Task CaptureHistoryLong(SettingsWindow window, string directory, AppLanguage language, List<string> log)
    {
        var longest = LongDictation();
        if (longest == null)
        {
            // check_snapshots.py reports the pictures missing.
            log.Add("history-long: no dictation of 2,000 characters or more that clean-up changed");
            return;
        }
        HistorySelection = longest.Id;
        try
        {
            window.Navigate(SettingsPage.History);
            await Task.Delay(1200);
            var root = (FrameworkElement)window.Content;
            var first = $"history-long-{language.RawValue()}.png";
            log.Add($"{first}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px, "
                    + $"client {window.AppWindow.ClientSize.Width} × {window.AppWindow.ClientSize.Height} px");
            await Capture(root, Path.Combine(directory, first));
            var end = $"history-long-end-{language.RawValue()}.png";
            var detail = Descendants<ScrollViewer>(root).OrderByDescending(v => v.ScrollableHeight).FirstOrDefault();
            if (detail is { ScrollableHeight: > 0 })
            {
                detail.ChangeView(null, detail.ScrollableHeight, null, true);
                detail.UpdateLayout();
                await Task.Delay(300);
                log.Add($"{end}: scrolled to {detail.VerticalOffset:0} of {detail.ScrollableHeight:0} DIP");
            }
            else
            {
                log.Add($"{end}: no scroller with more to show");
            }
            await Capture(root, Path.Combine(directory, end));
            // WO-85: "You said" after Next, scrolled to the change it lights. Away and back, so History is
            // built again and its comparison goes to the change as it's loaded.
            HistoryNext = true;
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Navigate(SettingsPage.History);
            await Task.Delay(1500);
            var nextName = $"history-long-next-{language.RawValue()}.png";
            var nextRoot = (FrameworkElement)window.Content;
            var scrolled = Descendants<ScrollViewer>(nextRoot).OrderByDescending(v => v.ScrollableHeight).FirstOrDefault();
            log.Add($"{nextName}: " + (scrolled == null ? "no scroller" : $"scrolled to {scrolled.VerticalOffset:0} of {scrolled.ScrollableHeight:0} DIP"));
            await Capture(nextRoot, Path.Combine(directory, nextName));
        }
        finally
        {
            HistoryNext = false;
            HistorySelection = null;
        }
    }

    /// <summary>
    /// A long comparison goes to its second change as if Next had been pressed twice, and holds the light
    /// (<c>history-long-next-&lt;lang&gt;.png</c>, WO-85). Set and read on the UI thread only.
    /// </summary>
    public static bool HistoryNext { get; private set; }

    /// <summary>
    /// A long comparison scrolls "You said" to the top of the detail (<c>narrow-de-history-long.png</c>, WO-93). Set
    /// and read on the UI thread only.
    /// </summary>
    public static bool HistorySummary { get; private set; }

    /// <summary>The longest dictation of 2,000 characters or more that clean-up changed (<c>--history-long</c>'s), or null.</summary>
    private static DictationRecord? LongDictation() => HistoryStore.Shared.Records
        .Where(r => r.PolishedText is { } cleaned && r.RawText.Length >= 2000 && cleaned != r.RawText)
        .OrderByDescending(r => r.RawText.Length)
        .FirstOrDefault();

    /// <summary>
    /// <c>narrow-de-history-long.png</c> (WO-93, with <c>--history-long</c>, en-light-used): History at the window's
    /// minimum on the long dictation, in German, "You said" scrolled to the top: its line holds "‹ 1 of 5 ›", and the
    /// longest summary wraps under itself. The language is put back after; the next capture
    /// sizes the window again. As macOS.
    /// </summary>
    private static async Task CaptureHistoryLongNarrow(SettingsWindow window, string directory, List<string> log)
    {
        const string name = "narrow-de-history-long.png";
        var longest = LongDictation();
        if (longest == null)
        {
            // check_snapshots.py reports the picture missing.
            log.Add($"{name}: no dictation of 2,000 characters or more that clean-up changed");
            return;
        }
        var settings = AppSettings.Shared;
        var before = settings.AppLanguage;
        HistorySelection = longest.Id;
        HistorySummary = true;
        try
        {
            settings.AppLanguage = AppLanguage.De;
            var scale = WindowHelpers.Scale(window.Hwnd);
            var (_, narrowWidth, narrowHeight) = SettingsSizes.First(size => size.Prefix == "narrow");
            // Away and back, so History is built again in German at the minimum.
            window.Navigate(SettingsPage.Home);
            window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)Math.Round(narrowWidth * scale), (int)Math.Round(narrowHeight * scale)));
            await Task.Delay(300);
            window.Navigate(SettingsPage.History);
            await Task.Delay(1500);
            log.Add($"{name}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px, "
                    + $"client {window.AppWindow.ClientSize.Width} × {window.AppWindow.ClientSize.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, name));
        }
        finally
        {
            settings.AppLanguage = before;
            HistorySummary = false;
            HistorySelection = null;
        }
    }

    /// <summary>
    /// History shows "Deleted dictation · Undo" over its detail as if one had just been deleted
    /// (<c>history-deleted-&lt;lang&gt;</c>, WO-69); nothing is deleted. Set and read on the UI thread only.
    /// </summary>
    public static bool HistoryDeleted { get; private set; }

    /// <summary>
    /// <c>history-deleted-&lt;lang&gt;.png</c> (WO-69, with <c>--history-long</c>, en-light-used): History wide with the
    /// Undo note a delete shows at the detail's foot. As macOS.
    /// </summary>
    private static async Task CaptureHistoryDeleted(SettingsWindow window, string directory, AppLanguage language, List<string> log)
    {
        HistoryDeleted = true;
        try
        {
            // Away and back, so History is built again with the note.
            window.Navigate(SettingsPage.Home);
            await Task.Delay(300);
            window.Navigate(SettingsPage.History);
            await Task.Delay(1200);
            var name = $"history-deleted-{language.RawValue()}.png";
            log.Add($"{name}: window {window.AppWindow.Size.Width} × {window.AppWindow.Size.Height} px");
            await Capture((FrameworkElement)window.Content, Path.Combine(directory, name));
        }
        finally
        {
            HistoryDeleted = false;
        }
    }

    /// <summary>Every element of type <typeparamref name="T"/> under <paramref name="root"/> in the visual tree, depth first.</summary>
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : class
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (var deeper in Descendants<T>(child)) yield return deeper;
        }
    }

    /// <summary>
    /// Every text cut off with "…" in the pictures so far, as "&lt;picture&gt;\t&lt;text&gt;" (WO-55), with a third column
    /// "expected" for a text meant to be cut (<see cref="TrimAudit"/>, WO-72): written to <c>trimmed.txt</c>, which
    /// run_snapshots.py lists in the run's summary, the expected ones apart. Truncation was found by eye before.
    /// </summary>
    private static readonly List<string> Trimmed = [];

    /// <summary>layout.txt's lines (WO-101): each settings page at the size the window opens at, as <see cref="RecordLayout"/> found it.</summary>
    private static readonly List<string> Layout = [];

    /// <summary>sidebar.txt's lines (WO-103), one per picture of the settings window, as <see cref="RecordSidebar"/> found it.</summary>
    private static readonly List<string> Sidebar = [];

    /// <summary>
    /// The sidebar in <paramref name="root"/>, if it holds one: "<c>&lt;picture&gt;\t&lt;lastRowBottom&gt;\t&lt;footerTop&gt;</c>",
    /// in DIPs from the picture's top, the last place's item (its whole row) and the foot, which keeps its place while it says nothing.
    /// An item that isn't laid out (scrolled away, never realised) is "none", which check_snapshots.py fails too.
    /// </summary>
    private static void RecordSidebar(FrameworkElement root, string picture)
    {
        if (Descendants<PlacesSidebar>(root).FirstOrDefault() is not { } sidebar) return;
        var (last, footer) = sidebar.Ends;
        double? Top(FrameworkElement element) => element.XamlRoot != null && element.ActualHeight > 0
            ? element.TransformToVisual(root).TransformPoint(new Windows.Foundation.Point(0, 0)).Y
            : null;
        var footerTop = Top(footer);
        if (footerTop is null) return;
        var bottom = last != null && Top(last) is { } top ? (top + last.ActualHeight).ToString("0") : "none";
        Sidebar.Add($"{picture}\t{bottom}\t{footerTop:0}");
    }

    /// <summary>
    /// The page's declared layout and its two columns' heights as laid out (<see cref="SheetColumns.ColumnHeights"/>),
    /// "<c>&lt;picture&gt;\t&lt;twoColumn|single&gt;\t&lt;left&gt;\t&lt;right&gt;</c>"; a page laid out in one column
    /// has its whole height left and 0 right. Pages with their own layout (Home, History) aren't listed.
    /// </summary>
    private static void RecordLayout(SettingsWindow window, SettingsPage page, string picture)
    {
        var layout = page.Layout();
        if (layout == PageLayout.Own || window.Content is not FrameworkElement root) return;
        var columns = Descendants<SheetColumns>(root).ToList();
        var two = columns.Select(c => c.ColumnHeights).FirstOrDefault(h => h != null);
        var (left, right) = two ?? (columns.Sum(c => c.ActualHeight), 0);
        var name = layout == PageLayout.TwoColumn ? "twoColumn" : "single";
        Layout.Add($"{picture}\t{name}\t{left:0}\t{right:0}");
    }

    /// <summary>
    /// Every wrapped text in the pictures so far that a line broke inside a word, as "&lt;picture&gt;\t&lt;text&gt;\t&lt;word&gt;"
    /// (WO-63: "Sen / d / key" beside four segments): written to <c>wordbreaks.txt</c>, which run_snapshots.py lists in
    /// the run's summary.
    /// </summary>
    private static readonly List<string> WordBreaks = [];

    /// <summary>
    /// Every wrapped text in the pictures so far squeezed into a narrow column (WO-113: Translate's line one word a line
    /// beside its controls): at least <see cref="SqueezedLines"/> lines in a block under
    /// <see cref="SqueezedWidth"/> DIPs wide (the same numbers as macOS' <c>FitProbe</c>), as "&lt;picture&gt;\t&lt;text&gt;\t&lt;lines&gt;\t&lt;width&gt;":
    /// written to <c>squeezed.txt</c>, which check_snapshots.py fails on when a line is new.
    /// </summary>
    private static readonly List<string> Squeezed = [];

    /// <summary>A squeezed text (WO-113): this many lines or more, in a block narrower than this.</summary>
    private const int SqueezedLines = 3;
    private const double SqueezedWidth = 160;
    /// <summary>How far past its frame or the picture's edge a text may reach before it counts as clipped: rounding.</summary>
    private const double ClipSlack = 1;

    /// <summary>
    /// Every text in the pictures so far that is clipped without an ellipsis (WO-113): a block that doesn't wrap and is
    /// narrower than its text, or one whose frame runs out past the picture's left or right edge (the onboarding's last
    /// line, wider than the window). Button labels, sidebar rows and stat units are text blocks too, so they're all
    /// seen. As "&lt;picture&gt;\t&lt;text&gt;\t&lt;why&gt;": written to <c>clipped.txt</c>, with the same failure rule.
    /// </summary>
    private static readonly List<string> Clipped = [];

    /// <summary>
    /// Adds each <see cref="TextBlock"/> under <paramref name="root"/> whose text is cut off (<see
    /// cref="TextBlock.IsTextTrimmed"/>) to <see cref="Trimmed"/>, as in <paramref name="picture"/>; each broken inside a
    /// word to <see cref="WordBreaks"/>; each squeezed to <see cref="Squeezed"/> and each clipped to <see cref="Clipped"/>
    /// (WO-113). Hidden subtrees (collapsed, or fully transparent) are skipped: what they hold isn't in the picture. So is
    /// a text field's own text (its placeholder and what's typed scroll inside the field), and a subtree that scrolls
    /// sideways is never "out past the picture's edge".
    /// </summary>
    private static void AuditTrimmed(FrameworkElement root, string picture)
    {
        var seen = new HashSet<string>();
        var broken = new HashSet<string>();
        var squeezed = new HashSet<string>();
        var clipped = new HashSet<string>();
        var width = root.ActualWidth;
        Visit(root, false);

        void Visit(DependencyObject node, bool scrollsSideways)
        {
            if (node is UIElement { Visibility: Visibility.Collapsed } or UIElement { Opacity: <= 0.0 }) return;
            if (node is TextBox or RichEditBox or PasswordBox) return;
            if (node is TextBlock { IsTextTrimmed: true } block)
            {
                var text = TextOf(block).ReplaceLineEndings(" ").Trim();
                // A text meant to be cut (a dictation's preview, TrimAudit) gets a third column, so it's listed apart (WO-72).
                if (text.Length > 0 && seen.Add(text)) Trimmed.Add($"{picture}\t{text}" + (TrimAudit.IsExpected(block) ? "\texpected" : ""));
            }
            if (node is TextBlock { TextWrapping: not TextWrapping.NoWrap, ActualWidth: > 0 } wrapped && BrokenWord(wrapped) is { } word)
            {
                var whole = wrapped.Text.ReplaceLineEndings(" ").Trim();
                if (broken.Add(whole)) WordBreaks.Add($"{picture}\t{whole}\t{word}");
            }
            if (node is TextBlock { ActualWidth: > 0, ActualHeight: > 0 } audited && !TrimAudit.IsExpected(audited))
            {
                var text = TextOf(audited).ReplaceLineEndings(" ").Trim();
                if (text.Length > 0)
                {
                    if (audited.TextWrapping != TextWrapping.NoWrap && LinesOf(audited) is var lines
                        && lines >= SqueezedLines && audited.ActualWidth < SqueezedWidth && squeezed.Add(text))
                    {
                        Squeezed.Add($"{picture}\t{text}\t{lines}\t{audited.ActualWidth:0}");
                    }
                    if (ClipOf(audited, root, width, scrollsSideways) is { } why && clipped.Add(text))
                    {
                        Clipped.Add($"{picture}\t{text}\t{why}");
                    }
                }
            }
            var sideways = scrollsSideways || node is ScrollViewer { HorizontalScrollBarVisibility: not ScrollBarVisibility.Disabled };
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Visit(VisualTreeHelper.GetChild(node, i), sideways);
        }
    }

    /// <summary>
    /// textrects.txt's lines (WO-176): where each text of the pictures the ink check reads by name is drawn
    /// (<see cref="TrimAudit.RectPictures"/>), as "<c>&lt;picture&gt;\t&lt;text&gt;\t&lt;left&gt;\t&lt;top&gt;\t&lt;right&gt;\t&lt;bottom&gt;\t&lt;width&gt;\t&lt;height&gt;</c>"
    /// in DIPs, the last two the picture's size.
    /// </summary>
    private static readonly List<string> TextRects = [];

    /// <summary>One line of a text field, from its top: what of it is looked at (WO-176).</summary>
    private const double FieldLine = 24;

    /// <summary>
    /// Adds the rectangle of each visible text under <paramref name="root"/>, a pop-up's value and a text field's first line
    /// among them, for a picture whose texts the ink check looks for.
    /// </summary>
    private static void RecordTextRects(FrameworkElement root, string picture)
    {
        if (!TrimAudit.RectPictures.Any(start => picture.StartsWith(start, StringComparison.Ordinal))) return;
        Visit(root);

        void Visit(DependencyObject node)
        {
            if (node is UIElement { Visibility: Visibility.Collapsed } or UIElement { Opacity: <= 0.0 }) return;
            if (node is TextBox box)
            {
                var height = Math.Min(FieldLine, box.ActualHeight - box.Padding.Top);
                Add(box, box.Text, new Windows.Foundation.Point(box.Padding.Left, box.Padding.Top),
                    box.ActualWidth - box.Padding.Left - box.Padding.Right, height);
                return;
            }
            if (node is TextBlock block) Add(block, TextOf(block), new Windows.Foundation.Point(0, 0), block.ActualWidth, block.ActualHeight);
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Visit(VisualTreeHelper.GetChild(node, i));
        }

        void Add(FrameworkElement element, string text, Windows.Foundation.Point origin, double width, double height)
        {
            var line = text.ReplaceLineEndings(" ").Replace('\t', ' ').Trim();
            if (line.Length == 0 || width <= 0 || height <= 0 || element.XamlRoot == null) return;
            Windows.Foundation.Point at;
            try
            {
                at = element.TransformToVisual(root).TransformPoint(origin);
            }
            catch (ArgumentException)
            {
                return; // not under the root (a popup's)
            }
            TextRects.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{picture}\t{line}\t{at.X:0.0}\t{at.Y:0.0}\t{at.X + width:0.0}\t{at.Y + height:0.0}\t{root.ActualWidth:0.0}\t{root.ActualHeight:0.0}"));
        }
    }

    /// <summary>
    /// rows.txt's lines (WO-184), empty when all is well: each settings row laid out taller than its text needs by
    /// <see cref="TallRowSlack"/> or more, as "<c>&lt;picture&gt;\t&lt;the row's title&gt;\t&lt;how much, in DIPs&gt;</c>". A
    /// line under a title measured at another width than it's drawn at leaves an empty line under it.
    /// </summary>
    private static readonly List<string> TallRows = [];

    /// <summary>Under half a line of the smallest text.</summary>
    private const double TallRowSlack = 6;

    private static void RecordTallRows(FrameworkElement root, string picture)
    {
        foreach (var row in PageBase.Descendants<CardRow>(root))
        {
            var slack = row.TextSlack();
            if (slack >= TallRowSlack)
                TallRows.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{picture}\t{row.Title}\t{slack:0.0}"));
        }
    }

    /// <summary>How many lines <paramref name="block"/> shows: its height over one line's, in its font.</summary>
    private static int LinesOf(TextBlock block)
    {
        var line = block.LineHeight > 0 ? block.LineHeight : LineHeightOf(block);
        var height = block.ActualHeight - block.Padding.Top - block.Padding.Bottom;
        return line > 0 ? (int)Math.Round(height / line) : 1;
    }

    private static TextBlock? _lineProbe;

    /// <summary>One line's height in <paramref name="block"/>'s font.</summary>
    private static double LineHeightOf(TextBlock block)
    {
        var probe = _lineProbe ??= new TextBlock { TextWrapping = TextWrapping.NoWrap, Text = "Hg" };
        probe.FontFamily = block.FontFamily;
        probe.FontSize = block.FontSize;
        probe.FontWeight = block.FontWeight;
        probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        var height = probe.DesiredSize.Height;
        return height > 0 ? height : block.FontSize * 1.33;
    }

    /// <summary>
    /// Why <paramref name="block"/> is clipped (WO-113), or null: a block that doesn't wrap and isn't trimmed but is
    /// narrower than its text ("ideal 182 > frame 140"), or one whose frame runs past the left or right edge of
    /// <paramref name="root"/>, <paramref name="width"/> wide ("out of 0…624: −31…655"), unless it's in a subtree that
    /// scrolls sideways.
    /// </summary>
    private static string? ClipOf(TextBlock block, FrameworkElement root, double width, bool scrollsSideways)
    {
        if (block.TextWrapping == TextWrapping.NoWrap && !block.IsTextTrimmed && block.MaxLines <= 1)
        {
            var ideal = IdealWidth(block) + block.Padding.Left + block.Padding.Right;
            // Runs measured one by one each round up on their own (3.17.0: "146 wpm", ideal 82 > frame 81, drawn whole):
            // a pixel of slack for each.
            var slack = HasSizedRuns(block) ? ClipSlack * Math.Max(1, block.Inlines.Count) : ClipSlack;
            if (ideal > block.ActualWidth + slack) return $"ideal {ideal:0} > frame {block.ActualWidth:0}";
        }
        if (scrollsSideways || width <= 0 || block.XamlRoot == null) return null;
        double left;
        try
        {
            left = block.TransformToVisual(root).TransformPoint(new Windows.Foundation.Point(0, 0)).X;
        }
        catch (ArgumentException)
        {
            return null; // not under the root (a popup's)
        }
        var right = left + block.ActualWidth;
        return left < -ClipSlack || right > width + ClipSlack ? $"out of 0…{width:0}: {left:0}…{right:0}" : null;
    }

    /// <summary>
    /// How wide <paramref name="block"/>'s text is on one line: its text in its font, or, for a block built of runs in
    /// their own size or weight (a figure's number and unit, <see cref="FigureRuns"/>), each run in its own size and
    /// weight. WinUI's <see cref="TextBlock.Text"/> reads back the runs' text too, so it can't tell the two apart
    /// (3.17.0: "8 h 43 min" measured whole in Hero, "ideal 260 > frame 174"); <see cref="HasSizedRuns"/> does.
    /// </summary>
    private static double IdealWidth(TextBlock block)
    {
        if (!HasSizedRuns(block)) return TextFit.Width(block, TextOf(block));
        var probe = _runProbe ??= new TextBlock { TextWrapping = TextWrapping.NoWrap };
        double total = 0;
        foreach (var run in block.Inlines.OfType<Microsoft.UI.Xaml.Documents.Run>())
        {
            if (string.IsNullOrEmpty(run.Text)) continue;
            probe.FontFamily = block.FontFamily;
            probe.FontStyle = block.FontStyle;
            probe.FontStretch = block.FontStretch;
            probe.CharacterSpacing = block.CharacterSpacing;
            probe.FontSize = run.ReadLocalValue(Microsoft.UI.Xaml.Documents.TextElement.FontSizeProperty) == DependencyProperty.UnsetValue ? block.FontSize : run.FontSize;
            probe.FontWeight = run.ReadLocalValue(Microsoft.UI.Xaml.Documents.TextElement.FontWeightProperty) == DependencyProperty.UnsetValue ? block.FontWeight : run.FontWeight;
            probe.Text = run.Text;
            probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            total += probe.DesiredSize.Width;
        }
        return total;
    }

    private static TextBlock? _runProbe;

    /// <summary>
    /// Whether <paramref name="block"/> holds a run in a size or weight of its own (<see cref="FigureRuns"/>), so its
    /// text isn't all in the block's font. A block given plain <see cref="TextBlock.Text"/> holds one run with neither.
    /// </summary>
    private static bool HasSizedRuns(TextBlock block) =>
        block.Inlines.OfType<Microsoft.UI.Xaml.Documents.Run>().Any(run =>
            run.ReadLocalValue(Microsoft.UI.Xaml.Documents.TextElement.FontSizeProperty) != DependencyProperty.UnsetValue
            || run.ReadLocalValue(Microsoft.UI.Xaml.Documents.TextElement.FontWeightProperty) != DependencyProperty.UnsetValue);

    /// <summary>
    /// The word of a wrapped <paramref name="block"/> wider than the block (so a line broke inside it), measured in the
    /// block's font (<see cref="TextFit"/>), or null. Only a block of plain text: one built of runs in other sizes isn't
    /// in its own font.
    /// </summary>
    private static string? BrokenWord(TextBlock block)
    {
        if (string.IsNullOrEmpty(block.Text) || HasSizedRuns(block)) return null;
        var line = block.ActualWidth - block.Padding.Left - block.Padding.Right;
        foreach (var candidate in TypelessCore.RowFit.Words(block.Text).Distinct())
        {
            if (TypelessCore.RowFit.BreaksWord(TextFit.Width(block, candidate), line)) return candidate;
        }
        return null;
    }

    /// <summary>A text block's whole text: its <see cref="TextBlock.Text"/>, or its runs' when it's built of inlines.</summary>
    private static string TextOf(TextBlock block)
    {
        if (!string.IsNullOrEmpty(block.Text)) return block.Text;
        return string.Concat(block.Inlines.OfType<Microsoft.UI.Xaml.Documents.Run>().Select(run => run.Text));
    }

    private const uint WM_GETMINMAXINFO = 0x0024;

    /// <summary>Pixels beyond the wide size the window may grow to, for its frame.</summary>
    private const int MaxTrackSlack = 64;

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public Win32.POINT ptReserved;
        public Win32.POINT ptMaxSize;
        public Win32.POINT ptMaxPosition;
        public Win32.POINT ptMinTrackSize;
        public Win32.POINT ptMaxTrackSize;
    }

    /// <summary>The largest window <see cref="GrowPastScreen"/> allows, in pixels.</summary>
    private static int _maxTrackWidth, _maxTrackHeight;

    /// <summary>Kept for as long as the windows it's installed on, so the collector never frees it.</summary>
    private static readonly Win32.SUBCLASSPROC GrowPastScreenProc = GrowPastScreen;

    /// <summary>
    /// Lets the window at <paramref name="hwnd"/> be sized up to <paramref name="width"/> × <paramref name="height"/>
    /// pixels, past the screen it's on (WO-55): Windows otherwise stops a window at its screen's size plus the frame (the
    /// maximum tracking size of WM_GETMINMAXINFO), so on the runner's small screen the wide pictures were never wide.
    /// Snapshots only.
    /// </summary>
    private static void LetGrowPastScreen(nint hwnd, int width, int height)
    {
        _maxTrackWidth = width;
        _maxTrackHeight = height;
        Win32.SetWindowSubclass(hwnd, GrowPastScreenProc, 0x5755, 0);
    }

    /// <summary>The window's own answer to WM_GETMINMAXINFO, with the maximum tracking size raised to the wide size.</summary>
    private static nint GrowPastScreen(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
    {
        var result = Win32.DefSubclassProc(hwnd, msg, wParam, lParam);
        if (msg == WM_GETMINMAXINFO && lParam != 0)
        {
            var info = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            info.ptMaxTrackSize.X = Math.Max(info.ptMaxTrackSize.X, _maxTrackWidth);
            info.ptMaxTrackSize.Y = Math.Max(info.ptMaxTrackSize.Y, _maxTrackHeight);
            Marshal.StructureToPtr(info, lParam, false);
        }
        return result;
    }

    /// <summary>The first element of type <typeparamref name="T"/> under <paramref name="root"/> in the visual tree, depth first.</summary>
    private static T? Descendant<T>(DependencyObject root) where T : class
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) return found;
            if (Descendant<T>(child) is { } deeper) return deeper;
        }
        return null;
    }

    /// <summary>
    /// Waits for <paramref name="panel"/> to stand still: its window as tall as its content, three looks in a row. It opens
    /// at a first measure and grows once its rows are laid out (WO-175), which took a busy arm64 runner longer than the
    /// 0.9 s it always waits: the picture had the short window with a scroll bar. After 5 s it's taken as it is.
    /// </summary>
    private static async Task Settled(PopoverWindow panel)
    {
        await Task.Delay(900);
        for (int look = 0, still = 0; look < 50 && still < 3; look++)
        {
            await Task.Delay(100);
            still = Math.Abs(panel.ContentHeight() - panel.PlacedHeight) < 1.5 ? still + 1 : 0;
        }
    }

    /// <summary>
    /// Renders <paramref name="element"/> to a PNG at <paramref name="path"/>, over the theme's window colour.
    /// <paramref name="fill"/>: a root with no background is given that colour while it's drawn, since
    /// RenderTargetBitmap stops at the last thing with pixels (as <see cref="CaptureHud"/> does for the capsule).
    /// </summary>
    /// <param name="popups">Whether the popups open in the element's window (a search box's suggestions) are drawn over it too.</param>
    private static async Task Capture(FrameworkElement element, string path, bool fill = false, bool popups = false)
    {
        // Backdrops (Mica, Acrylic) aren't part of the XAML tree, so composite over the theme's window colour.
        var background = element.ActualTheme == ElementTheme.Dark ? (byte)32 : (byte)243;
        var filled = fill && SetEmptyBackground(element, new SolidColorBrush(Windows.UI.Color.FromArgb(255, background, background, background)));
        var bitmap = new RenderTargetBitmap();
        try
        {
            if (filled) await Task.Delay(100);
            await bitmap.RenderAsync(element);
        }
        finally
        {
            if (filled) SetEmptyBackground(element, null);
        }
        if (bitmap.PixelWidth == 0 || bitmap.PixelHeight == 0)
            throw new InvalidOperationException($"The UI rendered no pixels: {path}");
        AuditTrimmed(element, Path.GetFileName(path));
        RecordTextRects(element, Path.GetFileName(path));
        RecordTallRows(element, Path.GetFileName(path));
        RecordSidebar(element, Path.GetFileName(path));
        var pixels = (await bitmap.GetPixelsAsync()).ToArray();
        if (popups && element.XamlRoot is { } xamlRoot)
        {
            var scale = xamlRoot.RasterizationScale;
            foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot))
            {
                if (popup.Child is not FrameworkElement child || child.ActualWidth <= 0 || child.ActualHeight <= 0) continue;
                var layer = new RenderTargetBitmap();
                await layer.RenderAsync(child);
                if (layer.PixelWidth == 0 || layer.PixelHeight == 0) continue;
                var over = (await layer.GetPixelsAsync()).ToArray();
                // Where the popup's content is in the window, in pixels.
                var origin = child.TransformToVisual(element).TransformPoint(new Windows.Foundation.Point(0, 0));
                DrawOver(pixels, bitmap.PixelWidth, bitmap.PixelHeight, over, layer.PixelWidth, layer.PixelHeight,
                         (int)Math.Round(origin.X * scale), (int)Math.Round(origin.Y * scale));
            }
        }
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var alpha = pixels[i + 3];
            for (var c = 0; c < 3; c++) pixels[i + c] = (byte)(pixels[i + c] + background * (255 - alpha) / 255);
            pixels[i + 3] = 255;
        }
        await SavePng(pixels, bitmap.PixelWidth, bitmap.PixelHeight, element.XamlRoot?.RasterizationScale ?? 1, path);
    }

    /// <summary>Premultiplied BGRA <paramref name="over"/> drawn on <paramref name="pixels"/> with its corner at (<paramref name="left"/>, <paramref name="top"/>).</summary>
    private static void DrawOver(byte[] pixels, int width, int height, byte[] over, int overWidth, int overHeight, int left, int top)
    {
        for (var y = Math.Max(0, top); y < Math.Min(height, top + overHeight); y++)
        {
            for (var x = Math.Max(0, left); x < Math.Min(width, left + overWidth); x++)
            {
                var j = ((y - top) * overWidth + (x - left)) * 4;
                var alpha = over[j + 3];
                if (alpha == 0) continue;
                var i = (y * width + x) * 4;
                for (var c = 0; c < 4; c++) pixels[i + c] = (byte)Math.Min(255, over[j + c] + pixels[i + c] * (255 - alpha) / 255);
            }
        }
    }

    /// <summary>
    /// The backdrop the macOS HUD snapshots are drawn on, so the two platforms' pictures compare: SwiftUI's orange, pink
    /// and blue in light mode, left to right (UISnapshots.swift).
    /// </summary>
    private static readonly (double Offset, byte R, byte G, byte B)[] HudBackdrop =
        [(0, 0xFF, 0x95, 0x00), (0.5, 0xFF, 0x2D, 0x55), (1, 0x00, 0x7A, 0xFF)];

    /// <summary>The macOS snapshots' HUD canvas in DIPs, and the gap between the capsule and its anchored edge (HUDController.edge).</summary>
    private const double HudCanvasWidth = 420, HudCanvasHeight = 110, HudEdge = 24;
    /// <summary>The capsule's corners: half its usual height, kept when it grows (as HudWindow cuts its region).</summary>
    private const double HudCornerDips = 22;

    /// <summary>
    /// The capsule as it sits on screen, on the canvas the macOS HUD snapshots use: 420 × 110 DIPs of gradient, the
    /// capsule centred, its bottom edge 24 DIPs above the canvas's bottom (its top edge 24 below the top when it
    /// <paramref name="growsDown"/>). Its backdrop (Mica, outside the XAML tree) is drawn as the theme's window colour,
    /// as <see cref="Capture"/> assumes, in the capsule's rounded shape; content drawn opaque over it covers it.
    /// <paramref name="parts"/>: the window's region (<see cref="HudWindow.ShapeParts"/>). Only when it has
    /// "Finishing…"'s notice is the picture cut to its two shapes, with the gradient in the gap between them (WO-122);
    /// otherwise the client area is the one rounded rectangle, as before.
    /// </summary>
    private static async Task CaptureHud(FrameworkElement content, string path, bool growsDown,
                                         (HudShapePart Capsule, HudShapePart? Notice)? parts = null)
    {
        var scale = content.XamlRoot?.RasterizationScale ?? 1;
        var shade = content.ActualTheme == ElementTheme.Dark ? (byte)32 : (byte)243;
        // RenderTargetBitmap draws only what has pixels: a root with no background comes out cropped to its glyphs
        // (144 × 26 for a 162 × 44 capsule). Filled with the backdrop's colour while it's drawn, the picture is the
        // whole capsule, with everything where it is on screen. A root with a background of its own keeps it.
        var filled = SetEmptyBackground(content, new SolidColorBrush(Windows.UI.Color.FromArgb(255, shade, shade, shade)));
        byte[] pixels;
        int width, height;
        try
        {
            if (filled) await Task.Delay(100);
            var bitmap = new RenderTargetBitmap();
            await bitmap.RenderAsync(content);
            width = bitmap.PixelWidth;
            height = bitmap.PixelHeight;
            if (width == 0 || height == 0)
                throw new InvalidOperationException($"The UI rendered no pixels: {path}");
            pixels = (await bitmap.GetPixelsAsync()).ToArray();
        }
        finally
        {
            if (filled) SetEmptyBackground(content, null);
        }

        // The capsule: the window's client area, which the content fills.
        var capsuleWidth = content.ActualWidth > 0 ? (int)Math.Round(content.ActualWidth * scale) : width;
        var capsuleHeight = content.ActualHeight > 0 ? (int)Math.Round(content.ActualHeight * scale) : height;
        var edge = (int)Math.Round(HudEdge * scale);
        // The capsule is at most 420 × 80 DIPs, so it always fits; a larger one would still be shown whole.
        var canvasWidth = Math.Max((int)Math.Round(HudCanvasWidth * scale), capsuleWidth);
        var canvasHeight = Math.Max((int)Math.Round(HudCanvasHeight * scale), capsuleHeight + edge);
        var left = (canvasWidth - capsuleWidth) / 2;
        var top = growsDown ? edge : canvasHeight - edge - capsuleHeight;
        // The rendered content centred in the capsule (it is the capsule's size once filled).
        var contentLeft = left + (capsuleWidth - width) / 2;
        var contentTop = top + (capsuleHeight - height) / 2;
        var radius = Math.Min(capsuleHeight / 2.0, HudCornerDips * scale);

        var canvas = new byte[canvasWidth * canvasHeight * 4];
        for (var x = 0; x < canvasWidth; x++)
        {
            var (r, g, b) = Gradient((x + 0.5) / canvasWidth);
            for (var y = 0; y < canvasHeight; y++)
            {
                var i = (y * canvasWidth + x) * 4;
                canvas[i] = b;
                canvas[i + 1] = g;
                canvas[i + 2] = r;
                canvas[i + 3] = 255;
            }
        }
        for (var y = Math.Max(0, top); y < Math.Min(canvasHeight, top + capsuleHeight); y++)
        {
            for (var x = Math.Max(0, left); x < Math.Min(canvasWidth, left + capsuleWidth); x++)
            {
                // Anti-aliased: how much of this pixel the rounded rectangle covers.
                var coverage = parts is { Notice: { } notice } shape
                    ? Math.Max(PartCoverage(shape.Capsule, x - left + 0.5, y - top + 0.5), PartCoverage(notice, x - left + 0.5, y - top + 0.5))
                    : Coverage(x - left + 0.5, y - top + 0.5, capsuleWidth, capsuleHeight, radius);
                if (coverage <= 0) continue;
                var i = (y * canvasWidth + x) * 4;
                for (var c = 0; c < 3; c++) canvas[i + c] = (byte)Math.Round(shade * coverage + canvas[i + c] * (1 - coverage));
                // The content over the backdrop (premultiplied), cut to the same shape as the window's region cuts it.
                var cx = x - contentLeft;
                var cy = y - contentTop;
                if (cx < 0 || cy < 0 || cx >= width || cy >= height) continue;
                var j = (cy * width + cx) * 4;
                var alpha = pixels[j + 3] / 255.0 * coverage;
                for (var c = 0; c < 3; c++)
                {
                    var value = pixels[j + c] * coverage + canvas[i + c] * (1 - alpha);
                    canvas[i + c] = (byte)Math.Clamp(Math.Round(value), 0, 255);
                }
            }
        }
        await SavePng(canvas, canvasWidth, canvasHeight, scale, path);
    }

    /// <summary>Gives a root panel, border or control with no background this one (null takes it away again); false when it has one.</summary>
    private static bool SetEmptyBackground(FrameworkElement element, Brush? brush)
    {
        switch (element)
        {
            case Panel panel when brush == null || panel.Background == null:
                panel.Background = brush;
                return true;
            case Border border when brush == null || border.Background == null:
                border.Background = brush;
                return true;
            case Control control when brush == null || control.Background == null:
                control.Background = brush;
                return true;
            default:
                return false;
        }
    }

    /// <summary>The colour of <see cref="HudBackdrop"/> at <paramref name="t"/> (0 at the left edge, 1 at the right).</summary>
    private static (byte R, byte G, byte B) Gradient(double t)
    {
        t = Math.Clamp(t, 0, 1);
        for (var k = 1; k < HudBackdrop.Length; k++)
        {
            var (to, r1, g1, b1) = HudBackdrop[k];
            if (t > to && k < HudBackdrop.Length - 1) continue;
            var (from, r0, g0, b0) = HudBackdrop[k - 1];
            var u = to > from ? (t - from) / (to - from) : 0;
            return (Mix(r0, r1, u), Mix(g0, g1, u), Mix(b0, b1, u));
        }
        var last = HudBackdrop[^1];
        return (last.R, last.G, last.B);

        static byte Mix(byte a, byte b, double u) => (byte)Math.Round(a + (b - a) * u);
    }

    /// <summary>How much of the client-area pixel centred at (<paramref name="x"/>, <paramref name="y"/>) one part of the HUD's region covers.</summary>
    private static double PartCoverage(HudShapePart part, double x, double y) =>
        Coverage(x - part.Left, y - part.Top, part.Width, part.Height, Math.Min(part.Diameter, Math.Min(part.Width, part.Height)) / 2.0);

    /// <summary>
    /// How much of the pixel centred at (<paramref name="x"/>, <paramref name="y"/>) a <paramref name="width"/> ×
    /// <paramref name="height"/> rectangle with corners of <paramref name="radius"/> covers, from 0 to 1: from the
    /// signed distance to its edge, half a pixel either side.
    /// </summary>
    private static double Coverage(double x, double y, double width, double height, double radius)
    {
        var qx = Math.Abs(x - width / 2) - (width / 2 - radius);
        var qy = Math.Abs(y - height / 2) - (height / 2 - radius);
        var outside = Math.Sqrt(Math.Pow(Math.Max(qx, 0), 2) + Math.Pow(Math.Max(qy, 0), 2));
        var distance = outside + Math.Min(Math.Max(qx, qy), 0) - radius;
        return Math.Clamp(0.5 - distance, 0, 1);
    }

    /// <summary>Writes premultiplied BGRA pixels as a PNG at the screen's scale.</summary>
    private static async Task SavePng(byte[] pixels, int width, int height, double scale, string path)
    {
        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        var dpi = scale * 96;
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)width, (uint)height, dpi, dpi, pixels);
        await encoder.FlushAsync();
        var bytes = new byte[stream.Size];
        stream.Seek(0);
        await stream.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None);
        await File.WriteAllBytesAsync(path, bytes);
    }
}
