using System.Diagnostics;
using System.Text.Json;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// <c>OpenTypeless.exe --measure-soak &lt;file.json&gt;</c>: many dictations in a row through what the app itself keeps
/// between them (its <see cref="SessionController"/>, the recorder, History, the capsule, the paste), as a press and a
/// release of the dictation key would start and end them. The microphone is OPENTYPELESS_TEST_AUDIO, streamed at speaking
/// speed by <see cref="Audio.AudioRecorder"/>; the providers are scripts/ci/fake_provider.py, which drops a few of the
/// requests on purpose. Told, in the JSON that scripts/ci/run_measurements.py reads:
/// <list type="bullet">
/// <item>the memory after every tenth dictation (no collection forced: what Task Manager shows), and after a full collection
/// at the end;</item>
/// <item>how each dictation ended: the record it left and its status, and whether the app went back to idle;</item>
/// <item>one long recording (<c>--recording-audio</c>): the CPU of the process, the UI thread (the capsule) and the capture
/// thread while it records, and the memory's peak;</item>
/// <item>a dictation whose microphone goes away a second in (OPENTYPELESS_TEST_AUDIO_LOST_AFTER).</item>
/// </list>
/// </summary>
internal static class SoakMeasure
{
    private const string TestAudio = "OPENTYPELESS_TEST_AUDIO";
    private const string LostAfter = "OPENTYPELESS_TEST_AUDIO_LOST_AFTER";
    /// <summary>The memory is taken after every this many dictations.</summary>
    private const int Every = 10;
    /// <summary>The longest a dictation may take to be over once its key is let go; past it, it counts as stuck.</summary>
    private static readonly TimeSpan EndLimit = TimeSpan.FromSeconds(60);
    /// <summary>At most this much of the long recording is recorded.</summary>
    private const double MaxRecordingSeconds = 60;

    /// <summary>The hotkey's clock (see HotkeyPress).</summary>
    private static double Now => Environment.TickCount64 / 1000.0;

    public static async Task Run(string file, SessionController controller, Action quit)
    {
        try
        {
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            HistoryStore.Shared.WhenLoaded(() => loaded.TrySetResult());
            await loaded.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await Task.Delay(TimeSpan.FromSeconds(3));
            var audio = Environment.GetEnvironmentVariable(TestAudio) is { Length: > 0 } path
                ? path : throw new InvalidOperationException(TestAudio + " isn't set: there is no microphone to dictate into");
            var seconds = Length(audio);
            // The microphone is that recording: no privacy setting of the runner's stands in its way.
            Permissions.AssumeGranted = true;

            // One to warm up (the connections, the capsule's window, the paste), not counted in the memory's line.
            var outcomes = new List<Dictionary<string, object?>> { await Dictate(controller, seconds, 0) };
            var memory = new List<Dictionary<string, double>> { Point(0) };
            var clock = Stopwatch.StartNew();
            for (var number = 1; number <= Program.SoakRuns; number++)
            {
                outcomes.Add(await Dictate(controller, seconds, number));
                if (number % Every == 0) memory.Add(Point(number));
            }
            var report = new Dictionary<string, object?>
            {
                ["runs"] = Program.SoakRuns,
                ["audio_seconds"] = seconds,
                ["seconds"] = Math.Round(clock.Elapsed.TotalSeconds, 1),
                ["memory"] = memory,
                ["collected"] = await Collected(),
                ["outcomes"] = outcomes,
            };
            if (Program.SoakRecordingAudio is { } recording) report["recording"] = await Recording(controller, recording);
            report["microphone_lost"] = await MicrophoneLost(controller, seconds);
            report["history"] = HistoryStore.Shared.Records.Count;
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

    /// <summary>
    /// One dictation: the key held for <paramref name="hold"/> (the recording's length and a moment), then let go of; how it
    /// ended once the app is idle again, or that it wasn't within <see cref="EndLimit"/>.
    /// </summary>
    private static async Task<Dictionary<string, object?>> Dictate(SessionController controller, double seconds, int number,
                                                                   double? hold = null)
    {
        var history = HistoryStore.Shared;
        var before = history.Records.Select(record => record.Id).ToHashSet();
        var started = Stopwatch.GetTimestamp();
        controller.HotkeyPressed(Now);
        await Task.Delay(TimeSpan.FromSeconds(hold ?? seconds + 0.3));
        controller.HotkeyReleased(Now);
        var ended = await Ended(controller);
        var made = history.Records.FirstOrDefault(record => !before.Contains(record.Id));
        var outcome = new Dictionary<string, object?>
        {
            ["number"] = number,
            ["ms"] = Math.Round(Stopwatch.GetElapsedTime(started).TotalMilliseconds),
            ["ended"] = ended,
            ["state"] = controller.State.ToString(),
            ["status"] = made?.Status.ToString(),
            ["error"] = made?.Error,
            ["text"] = made?.PolishedText ?? made?.RawText,
        };
        if (!ended)
        {
            // Stuck: Esc, so that the next one gets a chance, and the count says what happened.
            controller.EscapePressed();
            await Ended(controller);
        }
        // As a person would: not the instant the last one is pasted.
        await Task.Delay(300);
        return outcome;
    }

    /// <summary>Whether the app is idle again within <see cref="EndLimit"/>.</summary>
    private static async Task<bool> Ended(SessionController controller)
    {
        var limit = Stopwatch.GetTimestamp() + (long)(EndLimit.TotalSeconds * Stopwatch.Frequency);
        while (controller.State != SessionPhase.Idle)
        {
            if (Stopwatch.GetTimestamp() > limit) return false;
            await Task.Delay(50);
        }
        return true;
    }

    /// <summary>
    /// One long recording: CPU in percent of one core while it records (the process, the UI thread, which draws the capsule,
    /// and the capture thread), and the memory's peak, taken every 250 ms.
    /// </summary>
    private static async Task<Dictionary<string, object?>> Recording(SessionController controller, string audio)
    {
        var usual = Environment.GetEnvironmentVariable(TestAudio);
        // Read as each recording starts, so this one plays the long file.
        Environment.SetEnvironmentVariable(TestAudio, audio);
        try
        {
            var seconds = Math.Min(Length(audio), MaxRecordingSeconds);
            var history = HistoryStore.Shared;
            var before = history.Records.Select(record => record.Id).ToHashSet();
            var processBefore = ProcessCpu();
            var uiBefore = ThreadCpu.Current();
            var started = Stopwatch.GetTimestamp();
            controller.HotkeyPressed(Now);
            var (peakWorkingSet, peakPrivate) = MemoryUse.Now();
            while (Stopwatch.GetElapsedTime(started).TotalSeconds < seconds)
            {
                await Task.Delay(250);
                var (workingSet, privateBytes) = MemoryUse.Now();
                peakWorkingSet = Math.Max(peakWorkingSet, workingSet);
                peakPrivate = Math.Max(peakPrivate, privateBytes);
            }
            var recorded = Stopwatch.GetElapsedTime(started).TotalSeconds;
            var processCpu = ProcessCpu() - processBefore;
            var uiCpu = ThreadCpu.Current() - uiBefore;
            controller.HotkeyReleased(Now);
            var ended = await Ended(controller);
            // The capture thread is joined as the recording stops; what it used is kept as it ends.
            await Task.Delay(500);
            var made = history.Records.FirstOrDefault(record => !before.Contains(record.Id));
            return new Dictionary<string, object?>
            {
                ["seconds"] = Math.Round(recorded, 1),
                ["process_cpu_percent"] = Percent(processCpu, recorded),
                ["ui_thread_cpu_percent"] = Percent(uiCpu, recorded),
                ["capture_thread_cpu_percent"] = Percent(ThreadCpu.LastCapture, recorded),
                ["cores"] = Environment.ProcessorCount,
                ["peak_working_set"] = peakWorkingSet,
                ["peak_private"] = peakPrivate,
                ["ended"] = ended,
                ["status"] = made?.Status.ToString(),
                ["error"] = made?.Error,
            };
        }
        finally
        {
            Environment.SetEnvironmentVariable(TestAudio, usual);
        }
    }

    /// <summary>A dictation whose microphone goes away a second in, with the key still held for three.</summary>
    private static async Task<Dictionary<string, object?>> MicrophoneLost(SessionController controller, double seconds)
    {
        Environment.SetEnvironmentVariable(LostAfter, "1");
        try
        {
            return await Dictate(controller, seconds, -1, hold: Math.Max(3, seconds + 0.3));
        }
        finally
        {
            Environment.SetEnvironmentVariable(LostAfter, null);
        }
    }

    private static Dictionary<string, double> Point(int dictations)
    {
        var point = MemoryUse.Snapshot();
        point["dictations"] = dictations;
        return point;
    }

    /// <summary>The memory after full collections: what is still held.</summary>
    private static async Task<Dictionary<string, double>> Collected()
    {
        await Task.Run(() =>
        {
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        });
        return MemoryUse.Snapshot();
    }

    private static double Length(string audio) =>
        AudioFormat.Seconds((Wav.DecodeSamples(File.ReadAllBytes(audio)) ?? throw new InvalidDataException(audio + " is not a WAV file")).Length);

    private static TimeSpan ProcessCpu()
    {
        using var process = Process.GetCurrentProcess();
        return process.TotalProcessorTime;
    }

    private static double Percent(TimeSpan cpu, double seconds) => Math.Round(100 * cpu.TotalSeconds / Math.Max(seconds, 0.001), 2);
}
