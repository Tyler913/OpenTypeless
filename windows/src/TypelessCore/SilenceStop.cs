namespace TypelessCore;

/// <summary>
/// Ends a hands-free dictation by itself once the speaker has stopped talking (WO-115: Recording &amp; text › While
/// recording › "End hands-free after a pause"). Measured on <see cref="VoiceActivity"/>'s 30 ms frames with its
/// threshold, over the last <see cref="WindowFrames"/> (about 10 s) of them:
/// <list type="bullet">
/// <item><b>Speech</b> is a run of frames above the threshold, gaps of up to <see cref="GapFrames"/> (90 ms) between
/// them, with at least <see cref="SpeechFrames"/> (240 ms) of them above it and at least half of the run above it. A
/// breath or music under the threshold never counts; a cough or a key's click is above it but too short, and typing is
/// too sparse.</item>
/// <item><b>The pause</b> is counted from the end of the last speech. Nothing is counted before the first speech, so it
/// never stops before anything has been said.</item>
/// <item><b>While a frame is above the threshold</b> (speaking again, or a noise that may turn out to be speech) the
/// count is held: there's no stop, and the capsule's "Finishing…" goes. A noise that turns out too short to be speech
/// doesn't restart the count.</item>
/// </list>
/// The same as the macOS <c>SilenceStop</c>; checked against testdata/silence-stop-cases.json.
/// </summary>
public static class SilenceStop
{
    /// <summary>A frame's length in seconds (VoiceActivity's 480 samples at 16 kHz: 0.03).</summary>
    public const double FrameSeconds = (double)VoiceActivity.FrameSamples / AudioFormat.SampleRate;
    /// <summary>The frames the rule looks back over, threshold included: about 10 s, more than the longest pause and a word.</summary>
    public const int WindowFrames = 334;
    /// <summary>The frames above the threshold that make speech: 240 ms.</summary>
    public const int SpeechFrames = 8;
    /// <summary>The most frames under the threshold inside one run of speech: 90 ms.</summary>
    public const int GapFrames = 3;
    /// <summary>The last stretch of the pause, in frames (about 1 s), during which the capsule shows "Finishing…" and its ring.</summary>
    public const int FinishingFrames = 33;

    /// <summary>The pauses offered, in seconds, in menu order; 0 is Off, the default.</summary>
    public static readonly int[] Choices = [0, 2, 3, 5];

    /// <summary>The pause saved as <paramref name="stored"/> seconds, as one of <see cref="Choices"/>: anything else (an older or newer value) is Off.</summary>
    public static int Choice(int stored) => Array.IndexOf(Choices, stored) >= 0 ? stored : 0;

    /// <summary>How a choice reads in the menu: "Off", "2 s", ….</summary>
    public static string Title(int seconds) => seconds == 0 ? L("关", "Off") : L($"{seconds} 秒", $"{seconds} s");

    /// <summary>The frames of silence that end a dictation after a pause of <paramref name="seconds"/>: the first whole frame at or past it.</summary>
    public static int StopFrames(double seconds)
    {
        var milliseconds = (int)Math.Round(seconds * 1000, MidpointRounding.AwayFromZero);
        const int frameMilliseconds = VoiceActivity.FrameSamples * 1000 / AudioFormat.SampleRate;
        return (milliseconds + frameMilliseconds - 1) / frameMilliseconds;
    }

    /// <summary>
    /// The frames still to go at <paramref name="frame"/> before the dictation stops (0: stop now), given every frame's
    /// level up to it, for a pause of <paramref name="seconds"/>. Null when nothing is counting: Off, no speech yet, or
    /// <paramref name="frame"/> is above the threshold.
    /// </summary>
    public static int? FramesLeft(IReadOnlyList<float> levels, int frame, double seconds)
    {
        if (seconds <= 0 || frame < 0 || frame >= levels.Count) return null;
        var start = Math.Max(0, frame + 1 - WindowFrames);
        var window = new float[frame + 1 - start];
        for (var i = 0; i < window.Length; i++) window[i] = levels[start + i];
        var threshold = VoiceActivity.Threshold(window);
        if (window[^1] > threshold) return null;
        int? speechEnd = null;
        int runStart = 0, runEnd = 0, voiced = 0;
        for (var index = 0; index < window.Length; index++)
        {
            if (window[index] <= threshold) continue;
            if (voiced == 0 || index - runEnd > GapFrames)
            {
                runStart = index;
                voiced = 0;
            }
            voiced++;
            runEnd = index + 1;
            if (voiced >= SpeechFrames && 2 * voiced >= runEnd - runStart) speechEnd = runEnd;
        }
        if (speechEnd is not { } end) return null;
        return Math.Max(0, StopFrames(seconds) - (window.Length - end));
    }

    /// <summary>Whether the dictation stops at <paramref name="frame"/> (see <see cref="FramesLeft"/>).</summary>
    public static bool ShouldStop(IReadOnlyList<float> levels, int frame, double seconds) => FramesLeft(levels, frame, seconds) == 0;

    /// <summary>
    /// How far the capsule's closing ring has got at <paramref name="frame"/> (0…1, 1 as it stops) while "Finishing…"
    /// shows, in the last <see cref="FinishingFrames"/> of the pause; null before that, or while nothing is counting.
    /// </summary>
    public static double? Finishing(IReadOnlyList<float> levels, int frame, double seconds) =>
        FramesLeft(levels, frame, seconds) is { } left && left <= FinishingFrames ? Ring(left) : null;

    internal static double Ring(int left) => (double)(FinishingFrames - left) / FinishingFrames;
}

/// <summary>
/// Follows a recording 30 ms at a time and says, after each frame, where <see cref="SilenceStop"/> stands: counting
/// quietly, "Finishing…" with its ring, or stop. Keeps only the frames the rule looks at. Not thread-safe: the session
/// feeds it from the audio sink's handler, which runs under the sink's lock.
/// </summary>
public sealed class SilenceWatch
{
    public abstract record Status
    {
        /// <summary>Nothing to show: no speech yet, speaking, or the pause is still short.</summary>
        public sealed record Listening : Status;
        /// <summary>The last second of the pause: the ring's progress, 0…1.</summary>
        public sealed record Finishing(double Ring) : Status;
        /// <summary>The pause is long enough: the dictation ends.</summary>
        public sealed record Stop : Status;
    }

    private static readonly Status ListeningStatus = new Status.Listening();
    private static readonly Status StopStatus = new Status.Stop();

    private readonly List<float> _levels = new(SilenceStop.WindowFrames + 1);
    private readonly short[] _partial = new short[VoiceActivity.FrameSamples];
    private int _partialCount;

    /// <param name="seconds">The pause in seconds (one of <see cref="SilenceStop.Choices"/>, not 0).</param>
    public SilenceWatch(double seconds)
    {
        Seconds = seconds;
        CurrentStatus = ListeningStatus;
    }

    public double Seconds { get; }
    public Status CurrentStatus { get; private set; }

    /// <summary>Takes the next block of audio; returns the status after its last whole frame.</summary>
    public Status Append(ReadOnlySpan<short> samples)
    {
        while (!samples.IsEmpty)
        {
            var take = Math.Min(samples.Length, VoiceActivity.FrameSamples - _partialCount);
            samples[..take].CopyTo(_partial.AsSpan(_partialCount));
            _partialCount += take;
            samples = samples[take..];
            if (_partialCount < VoiceActivity.FrameSamples) break;
            AppendLevel(AudioLevel.Rms(_partial));
            _partialCount = 0;
        }
        return CurrentStatus;
    }

    /// <summary>Takes the next frame's level; returns the status after it.</summary>
    public Status AppendLevel(float level)
    {
        _levels.Add(level);
        if (_levels.Count > SilenceStop.WindowFrames) _levels.RemoveRange(0, _levels.Count - SilenceStop.WindowFrames);
        // As SilenceStop.ShouldStop and Finishing say, from one look at the frames.
        CurrentStatus = SilenceStop.FramesLeft(_levels, _levels.Count - 1, Seconds) switch
        {
            0 => StopStatus,
            { } left when left <= SilenceStop.FinishingFrames => new Status.Finishing(SilenceStop.Ring(left)),
            _ => ListeningStatus,
        };
        return CurrentStatus;
    }
}
