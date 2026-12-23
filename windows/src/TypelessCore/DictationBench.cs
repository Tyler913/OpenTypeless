using System.Diagnostics;
using System.Text.Json.Nodes;

namespace TypelessCore;

/// <summary>
/// The waits a dictation's budgets are about (WO-208), measured on the app's own pipeline: from pressing the key that
/// ends it, and from letting go of it, to the request that carries the last of the audio, and from the last token of the clean-up to the text that is handed to
/// the paste. One process dictates the same short recording over and over, as the app does it: the audio comes in at
/// speaking speed and is written to a file, and at the release the last chunk goes out before that file is closed.
/// <para>
/// It stamps what it can see, the press, the release and the text being ready, by a clock that every process on the machine reads
/// alike; what the provider sees (the request in, the last token out) is stamped there, by <c>scripts/ci/fake_provider.py</c>,
/// and <c>scripts/ci/run_measurements.py</c> puts the two together. The microphone, the 100 ms it's left open after the
/// release, the capsule and the paste itself aren't in it. The same on macOS (<c>DictationBench</c>).
/// </para>
/// </summary>
public static class DictationBench
{
    /// <summary>One dictation: when the key was pressed to end it, when it was let go of and when the text was ready (<see cref="Now"/>), the transcript and the text.</summary>
    public sealed record Run(double Pressed, double Released, double Ready, string Raw, string Text)
    {
        /// <summary>A line of the command's output: one JSON object.</summary>
        public string Line => new JsonObject { ["pressed"] = Pressed, ["released"] = Released, ["ready"] = Ready, ["raw"] = Raw, ["text"] = Text }.ToJsonString();
    }

    /// <summary>What a dictation is set up with: how the speech is recognised, who cleans it up, and what's put in afterwards (<paramref name="Language"/>: the app's, for the snippets' dates).</summary>
    public sealed record Setup(ISpeechTranscriber Client, TranscriptionOptions Options, PolishRoute Primary, PolishRoute? Backup,
                               bool SpokenLayout, IReadOnlyList<Correction> Replacements, IReadOnlyList<Snippet> Snippets,
                               string Language);

    /// <summary>
    /// The machine's monotonic clock, in seconds: the performance counter on Windows, which is what Python's
    /// <c>time.perf_counter()</c> reads too, so stamps of two processes can be subtracted.
    /// </summary>
    public static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    /// <summary>A block as a microphone delivers it.</summary>
    private const double BlockSeconds = 0.1;

    /// <summary>
    /// How long the key is held to end it: a hands-free recording that a digit could still switch to another mode ends as
    /// the key comes up (WO-221).
    /// </summary>
    public const double HoldSeconds = 0.1;

    /// <summary>
    /// Dictates <paramref name="samples"/> once. <paramref name="folder"/>: where the recording is written, and deleted
    /// again. <paramref name="realtime"/>: at speaking speed; off for tests.
    /// </summary>
    public static async Task<Run> Dictate(short[] samples, string folder, Setup setup, bool realtime = true)
    {
        var path = Path.Combine(folder, $"measure-{Guid.NewGuid():N}.wav");
        var writer = new WavFileWriter(path);
        var closed = Task.CompletedTask;
        try
        {
            var pipeline = new TranscriptionPipeline(setup.Client, setup.Options);
            var block = AudioFormat.SampleCount(BlockSeconds);
            for (var i = 0; i < samples.Length; i += block)
            {
                var length = Math.Min(block, samples.Length - i);
                // A block comes in once it has been said.
                if (realtime) await Task.Delay(TimeSpan.FromSeconds(AudioFormat.Seconds(length))).ConfigureAwait(false);
                writer.Append(samples.AsSpan(i, length));
                pipeline.Append(samples.AsSpan(i, length));
            }
            var pressed = Now;
            pipeline.StopPressed();
            if (realtime) await Task.Delay(TimeSpan.FromSeconds(HoldSeconds)).ConfigureAwait(false);
            var held = new short[AudioFormat.SampleCount(HoldSeconds)];
            writer.Append(held);
            pipeline.Append(held);

            // As the app's release does it (SessionController.StopCapture).
            var released = Now;
            pipeline.EndRecording();
            closed = writer.CloseLater();
            var raw = await pipeline.Finish().ConfigureAwait(false);

            // And as it goes on (PolishAndDeliver), up to the paste.
            var layout = SpokenLayout.Layout(raw, setup.SpokenLayout);
            var outcome = await SegmentedPolish.Run(layout.Body, setup.Primary, setup.Backup).ConfigureAwait(false);
            var replaced = VocabularyEntry.Replace(outcome.Text, setup.Replacements).Text;
            // The clipboard is nobody's business here.
            var variables = new SnippetVariables.Context(SnippetVariables.Moment.Now, setup.Language, () => null);
            var text = layout.Around(SnippetExpander.Expand(replaced, setup.Snippets, variables).Text);
            return new Run(pressed, released, Now, raw, text);
        }
        finally
        {
            await closed.ConfigureAwait(false);
            writer.Close();
            File.Delete(path);
        }
    }

    /// <summary>
    /// <paramref name="runs"/> dictations after one that warms everything up (the code compiled, the connection open), each
    /// one's line handed to <paramref name="print"/> as it ends. One that fails ends it: a number is missing then, and the
    /// caller says so.
    /// </summary>
    public static async Task Measure(short[] samples, int runs, string folder, Setup setup, Action<string> print, bool realtime = true)
    {
        await Dictate(samples, folder, setup, realtime).ConfigureAwait(false);
        for (var i = 0; i < runs; i++) print((await Dictate(samples, folder, setup, realtime).ConfigureAwait(false)).Line);
    }
}
