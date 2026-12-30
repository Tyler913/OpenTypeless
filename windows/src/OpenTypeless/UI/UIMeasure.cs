using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// <c>OpenTypeless.exe --measure-ui &lt;file.json&gt;</c> times what the settings window's budgets are about (WO-208), in the
/// real window with its real layout: opening it, opening Words and History, and a keystroke in Words' find field, each
/// <see cref="Runs"/> times after one to warm up. The settings and the history are the data folder's
/// (OPENTYPELESS_DATA_DIR): <c>scripts/ci/run_measurements.py</c> puts 1,000 words and 5,000 dictations there and judges the
/// numbers. As macOS' <c>UIMeasure</c>. Each time is also told in its parts (WO-215, <see cref="Timed"/>).
/// </summary>
internal static class UIMeasure
{
    private const int Runs = 10;
    /// <summary>Between two measurements, for what the last one left to do (a search index, a fade) to be over.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(150);
    /// <summary>Letters typed in the find field, one a time; some find most of the words, some few.</summary>
    private const string Letters = "aeksotmzilr";

    /// <summary>
    /// One time in ms, and what it's made of (WO-215): what was asked for (the page or its rows built), the layout, the wait
    /// for the frame. Of all of them together, how long the garbage collector had everything stand still, and how many of
    /// its collections were full ones: a page's rows are WinUI objects, which only those let go.
    /// </summary>
    private sealed record Timed(double Total, double Build, double Layout, double Frame, double Paused, int Full);

    /// <summary>The clock and the collector's account as a measurement starts.</summary>
    private readonly record struct Start(long At, TimeSpan Paused, int Full)
    {
        public static Start Now() => new(Stopwatch.GetTimestamp(), GC.GetTotalPauseDuration(), GC.CollectionCount(2));

        public Timed Until(long built, long laidOut, long end) => new(
            Stopwatch.GetElapsedTime(At, end).TotalMilliseconds, Stopwatch.GetElapsedTime(At, built).TotalMilliseconds,
            Stopwatch.GetElapsedTime(built, laidOut).TotalMilliseconds, Stopwatch.GetElapsedTime(laidOut, end).TotalMilliseconds,
            (GC.GetTotalPauseDuration() - Paused).TotalMilliseconds, GC.CollectionCount(2) - Full);
    }

    [System.Runtime.InteropServices.DllImport("dbghelp.dll", SetLastError = true)]
    private static extern bool MiniDumpWriteDump(nint process, uint processId, nint file, int type, nint exception, nint userStream, nint callback);

    /// <summary>How often no frame came within a second, so that the time is the layout's alone.</summary>
    private static int _withoutFrame;

    public static async Task Run(string file)
    {
        try
        {
            var controller = new SessionController();
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            HistoryStore.Shared.WhenLoaded(() => loaded.TrySetResult());
            await loaded.Task.WaitAsync(TimeSpan.FromSeconds(30));

            // The memory the app holds (MB, Task Manager's working set and the private bytes): with no window yet, the
            // 5,000 dictations read.
            await Task.Delay(TimeSpan.FromSeconds(1));
            var idle = MemoryUse.Now();
            // What each page adds the first time it's seen (the first run), and what the release leaves.
            var steps = new Dictionary<string, Dictionary<string, double>> { ["0 idle"] = MemoryUse.Snapshot() };

            // The first opening makes the window and is what warms the rest up; it's told too, without a budget.
            var start = Stopwatch.GetTimestamp();
            var window = new SettingsWindow(controller);
            window.Show(SettingsPage.Home, landsOnIssue: false);
            var first = Stopwatch.GetElapsedTime(start, (await Shown(window)).Drawn).TotalMilliseconds;
            steps["1 home"] = MemoryUse.Snapshot();

            var settings = new List<Timed>();
            var words = new List<Timed>();
            var keystroke = new List<Timed>();
            var history = new List<Timed>();
            var mode = new List<Timed>();
            for (var run = 0; run <= Runs; run++)
            {
                window.Hide();
                await Task.Delay(Settle);
                settings.Add(await Time(window, () => window.Show(SettingsPage.Home, landsOnIssue: false)));

                words.Add(await Time(window, () => window.Navigate(SettingsPage.Words)));
                if (run == 0) steps["2 words"] = MemoryUse.Snapshot();
                var page = window.Page as StylePage ?? throw new InvalidOperationException("Words didn't open");
                // From an empty field each time. A keystroke is all done before the frame it's in is drawn, so there's no
                // frame to wait for: what counts is how much of that frame's time it takes.
                page.Type("");
                await Task.Delay(Settle);
                var typed = Start.Now();
                var found = page.Type(Letters[run % Letters.Length].ToString());
                var done = Stopwatch.GetTimestamp();
                keystroke.Add(typed.Until(found, done, done));
                await Task.Delay(Settle);

                await Time(window, () => window.Navigate(SettingsPage.Home));
                history.Add(await Time(window, () => window.Navigate(SettingsPage.History)));
                if (run == 0) steps["4 history"] = MemoryUse.Snapshot();

                // Another mode chosen in Modes' list (WO-216).
                await Time(window, () => window.Navigate(SettingsPage.Modes));
                var modes = window.Page as ShortcutPage ?? throw new InvalidOperationException("Modes didn't open");
                await Time(window, () => modes.Pick(HomeMode.Dictate));
                mode.Add(await Time(window, () => modes.Pick(HomeMode.Ask)));
                if (run == 0) steps["5 modes"] = MemoryUse.Snapshot();
                await Time(window, () => window.Navigate(SettingsPage.Home));
            }
            // With the window open on Home after every page has been seen; hidden and kept; then released, as App does 20 s
            // after it's hidden; and the opening that has to build it again.
            // What a step leaves behind each time it's done: eight times over, after a full collection before and after, the
            // private bytes and the managed heap (MB). A step that frees what it made leaves about nothing. The step runs once
            // first, untimed, so what its first run fills once (a cache, a font, a template) isn't counted as left behind.
            var leaks = new Dictionary<string, Dictionary<string, double>>();
            async Task Leak(string name, Func<Task> step)
            {
                await step();
                await Task.Delay(500);
                var before = await Collected();
                for (var i = 0; i < 8; i++) await step();
                await Task.Delay(1000);
                var after = await Collected();
                leaks[name] = new()
                {
                    ["private"] = Math.Round(after["private"] - before["private"], 1),
                    ["managed_heap"] = Math.Round(after["managed_heap"] - before["managed_heap"], 1),
                    ["managed_committed"] = Math.Round(after["managed_committed"] - before["managed_committed"], 1),
                };
            }
            // A page left is freed in turns: a collection lets go of its wrappers, then WinUI releases its native side on the
            // UI thread, and only the next collection frees what that held. Collected back to back on a worker, the last
            // page left was still counted (History's +7.7 MB, given back in the next probe as Modes' -8.5). So three rounds
            // with the UI thread let run between them, the last one giving the freed memory back to Windows too, so the
            // private bytes say what is still in use.
            static async Task<Dictionary<string, double>> Collected()
            {
                for (var round = 0; round < 3; round++)
                {
                    var last = round == 2;
                    await Task.Run(() =>
                    {
                        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                        GC.WaitForPendingFinalizers();
                        if (last)
                        {
                            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                        }
                    });
                    if (!last) await Task.Delay(200);
                }
                return MemoryUse.Snapshot();
            }
            Task Visit(SettingsPage page) => Time(window, () => window.Navigate(page));
            await Leak("home", async () => { await Visit(SettingsPage.Words); await Visit(SettingsPage.Home); });
            await Leak("words", async () => { await Visit(SettingsPage.Words); await Visit(SettingsPage.Apps); });
            await Leak("history", async () => { await Visit(SettingsPage.History); await Visit(SettingsPage.Apps); });
            await Leak("modes", async () =>
            {
                await Visit(SettingsPage.Modes);
                var list = window.Page as ShortcutPage ?? throw new InvalidOperationException("Modes didn't open");
                await Time(window, () => list.Pick(HomeMode.Dictate));
                await Time(window, () => list.Pick(HomeMode.Ask));
                await Visit(SettingsPage.Apps);
            });
            await Leak("apps", async () => { await Visit(SettingsPage.Apps); await Visit(SettingsPage.Words); });
            await Leak("reopen", async () =>
            {
                window.Hide();
                await Task.Delay(Settle);
                await Time(window, () => window.Show(SettingsPage.Home, landsOnIssue: false));
            });
            await Visit(SettingsPage.Home);
            await Task.Delay(1000);
            await Collected();
            // The pages alive now, on Home: only Home itself should be.
            var alive = PageBase.Alive();
            // CI's leak hunt: a full dump of the process now (OPENTYPELESS_DUMP), whose pages' roots the workflow then reads.
            if (Environment.GetEnvironmentVariable("OPENTYPELESS_DUMP") is { Length: > 0 } dump)
            {
                await Task.Run(() =>
                {
                    using var stream = new FileStream(dump, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
                    using var process = Process.GetCurrentProcess();
                    // MiniDumpWithFullMemory (2), so the managed heap is all there.
                    if (!MiniDumpWriteDump(process.Handle, (uint)process.Id, stream.SafeFileHandle.DangerousGetHandle(), 2, 0, 0, 0))
                        File.WriteAllText(dump + ".error.txt", "MiniDumpWriteDump failed: " + System.Runtime.InteropServices.Marshal.GetLastWin32Error());
                });
            }

            var open = MemoryUse.Now();
            window.Hide();
            await Task.Delay(TimeSpan.FromSeconds(1));
            var closed = MemoryUse.Now();
            window.CloseForExit();
            await MemoryUse.Trim("measured release");
            await Task.Delay(TimeSpan.FromSeconds(1));
            var released = MemoryUse.Now();
            steps["6 released"] = MemoryUse.Snapshot();
            start = Stopwatch.GetTimestamp();
            window = new SettingsWindow(controller);
            window.Show(SettingsPage.Home, landsOnIssue: false);
            var rebuilt = Stopwatch.GetElapsedTime(start, (await Shown(window)).Drawn).TotalMilliseconds;
            static Dictionary<string, double> Memory((double WorkingSet, double Private) at) =>
                new() { ["working_set"] = at.WorkingSet, ["private"] = at.Private };

            // The first of each warmed up what it runs through.
            foreach (var times in new[] { settings, words, keystroke, history, mode }) times.RemoveAt(0);
            static double[] Totals(List<Timed> times) => times.Select(time => time.Total).ToArray();

            var report = new Dictionary<string, object>
            {
                ["words"] = AppSettings.Shared.VocabularyList.Count,
                ["history"] = HistoryStore.Shared.Records.Count,
                ["without_frame"] = _withoutFrame,
                ["first_open"] = first,
                ["reopen_after_release"] = rebuilt,
                ["memory_steps"] = steps,
                ["memory_leaks"] = leaks,
                ["alive_on_home"] = alive,
                ["memory"] = new Dictionary<string, Dictionary<string, double>>
                {
                    ["idle"] = Memory(idle), ["open"] = Memory(open), ["closed"] = Memory(closed), ["released"] = Memory(released),
                },
                ["settings_open"] = Totals(settings),
                ["words_open"] = Totals(words),
                ["words_keystroke"] = Totals(keystroke),
                ["history_open"] = Totals(history),
                ["parts"] = new Dictionary<string, List<Timed>>
                {
                    ["settings_open"] = settings,
                    ["words_open"] = words,
                    ["words_keystroke"] = keystroke,
                    ["history_open"] = history,
                    ["mode_switch"] = mode,
                },
            };
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(report));
            window.CloseForExit();
        }
        catch (Exception error)
        {
            Program.SnapshotExitCode = 1;
            await File.WriteAllTextAsync(file + ".error.txt", error.ToString());
        }
        finally
        {
            Application.Current.Exit();
        }
    }

    /// <summary>How long <paramref name="action"/> takes until the window has drawn what it changed; then the rest is let finish.</summary>
    private static async Task<Timed> Time(SettingsWindow window, Action action)
    {
        var start = Start.Now();
        action();
        var built = Stopwatch.GetTimestamp();
        var (laidOut, drawn) = await Shown(window);
        var time = start.Until(built, laidOut, drawn);
        await Task.Delay(Settle);
        return time;
    }

    /// <summary>The window laid out, and the frame with it drawn: when each was.</summary>
    private static async Task<(long LaidOut, long Drawn)> Shown(SettingsWindow window)
    {
        (window.Content as FrameworkElement ?? throw new InvalidOperationException("the window shows nothing")).UpdateLayout();
        var laidOut = Stopwatch.GetTimestamp();
        var drawn = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnRendered(object? sender, RenderedEventArgs e) => drawn.TrySetResult(Stopwatch.GetTimestamp());
        // Asking for it before each frame keeps frames coming, also when nothing else would.
        void OnRendering(object? sender, object e) { }
        CompositionTarget.Rendering += OnRendering;
        CompositionTarget.Rendered += OnRendered;
        try
        {
            return (laidOut, await drawn.Task.WaitAsync(TimeSpan.FromSeconds(1)));
        }
        catch (TimeoutException)
        {
            _withoutFrame++;
            return (laidOut, laidOut);
        }
        finally
        {
            CompositionTarget.Rendering -= OnRendering;
            CompositionTarget.Rendered -= OnRendered;
        }
    }
}

/// <summary>
/// <c>OpenTypeless.exe --measure-idle &lt;file.json&gt;</c> launches the app as usual, with its tray icon, keyboard hook,
/// stall watch and the rest, and measures what it costs while nobody uses it: how long the launch took and what it left in
/// memory, then the CPU time over <see cref="Seconds"/> in the background with no window, and the same again with the
/// settings window open on Home. Nothing that reaches past the run is done (no login entry, no update check). The report
/// is read by <c>scripts/ci/run_measurements.py</c>, as macOS' <c>IdleMeasure</c>.
/// </summary>
internal static class IdleMeasure
{
    /// <summary>How long each idle stretch is measured.</summary>
    private static readonly TimeSpan Seconds = TimeSpan.FromSeconds(60);
    /// <summary>How long after the history is read in, or the window opened, before the measuring starts.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(15);

    /// <summary>How long ago the process started, by Windows' account.</summary>
    public static TimeSpan SinceProcessStart()
    {
        using var process = Process.GetCurrentProcess();
        return DateTime.Now - process.StartTime;
    }

    /// <summary>The CPU time (user and kernel) the process has used so far.</summary>
    private static TimeSpan Cpu()
    {
        using var process = Process.GetCurrentProcess();
        return process.TotalProcessorTime;
    }

    /// <summary>Measures from the moment the launch was done, and ends the app with <paramref name="quit"/>.</summary>
    public static async Task Run(string file, TimeSpan launch, (double WorkingSet, double Private) memory, Action openSettings,
                                 Action quit)
    {
        try
        {
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            HistoryStore.Shared.WhenLoaded(() => loaded.TrySetResult());
            await loaded.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await Task.Delay(Settle);
            var background = await Stretch();
            openSettings();
            await Task.Delay(Settle);
            var open = await Stretch();
            var report = new Dictionary<string, object>
            {
                ["launch_ms"] = launch.TotalMilliseconds,
                ["launch_memory"] = new Dictionary<string, double> { ["working_set"] = memory.WorkingSet, ["private"] = memory.Private },
                ["background"] = background,
                ["settings_open"] = open,
                ["history"] = HistoryStore.Shared.Records.Count,
            };
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(report));
        }
        catch (Exception error)
        {
            Program.SnapshotExitCode = 1;
            await File.WriteAllTextAsync(file + ".error.txt", error.ToString());
        }
        finally
        {
            quit();
        }
    }

    /// <summary><see cref="Seconds"/> of doing nothing: the CPU time they took, and the memory at their end.</summary>
    private static async Task<Dictionary<string, double>> Stretch()
    {
        var before = Cpu();
        var start = Stopwatch.GetTimestamp();
        await Task.Delay(Seconds);
        var cpu = Cpu() - before;
        var (workingSet, privateBytes) = MemoryUse.Now();
        return new()
        {
            ["seconds"] = Stopwatch.GetElapsedTime(start).TotalSeconds,
            ["cpu_seconds"] = cpu.TotalSeconds,
            ["working_set"] = workingSet,
            ["private"] = privateBytes,
        };
    }
}
