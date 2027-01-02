namespace TypelessCore;

/// <summary>
/// Tells speech from pauses on 30 ms frames: to trim the silence off both ends of the audio sent for transcription,
/// and to notice while recording that the speaker has stopped (see <see cref="PauseTracker"/>).
///
/// A frame is speech when its RMS is above <see cref="Threshold"/>: twice the level of the quietest tenth of the
/// frames (the room's noise), but never below 0.004, the level silent chunks are skipped under, and never above 0.008
/// (about −42 dBFS, well under quiet speech). So a noisy room still has pauses, and a softly spoken word is never
/// taken for one.
/// </summary>
public static class VoiceActivity
{
    public const int FrameSamples = 480; // 30 ms
    public const float MinimumThreshold = 0.004f;
    public const float MaximumThreshold = 0.008f;
    /// <summary>Audio kept around the speech when trimming, so soft onsets and word endings survive.</summary>
    public const double PaddingSeconds = 0.3;

    /// <summary>The RMS of each 30 ms frame; a shorter last frame counts too.</summary>
    public static float[] FrameLevels(ReadOnlySpan<short> samples)
    {
        var levels = new float[(samples.Length + FrameSamples - 1) / FrameSamples];
        for (var frame = 0; frame < levels.Length; frame++)
        {
            var start = frame * FrameSamples;
            levels[frame] = AudioLevel.Rms(samples[start..Math.Min(start + FrameSamples, samples.Length)]);
        }
        return levels;
    }

    /// <summary>The level above which a frame is speech, given the levels of the frames around it.</summary>
    public static float Threshold(IReadOnlyList<float> levels)
    {
        if (levels.Count == 0) return MinimumThreshold;
        return Math.Clamp(2 * Floor(levels), MinimumThreshold, MaximumThreshold);
    }

    /// <summary>The level of the quietest tenth of the frames: the room's noise. 0 without any.</summary>
    internal static float Floor(IReadOnlyList<float> levels)
    {
        if (levels.Count == 0) return 0;
        var copy = levels.ToArray();
        return NthSmallest(copy, copy.Length / 10);
    }

    /// <summary>How long a noise has to go on evenly to be taken for one: no word is held so level for a second.</summary>
    private const int SteadyFrames = 34;
    /// <summary>What a sound as loud as the room adds to the room's level (√2): nothing in a steady noise stands out even that much.</summary>
    private const float SteadyRatio = 1.414f;

    /// <summary>
    /// Whether <paramref name="samples"/> are an even noise and nothing else (a fan, hiss), which models make text up from.
    /// Stricter than not being speech by <see cref="Threshold"/>, which somebody speaking softly in a noisy room can stay
    /// under all along: here every frame is about as loud as the quietest ones, in the sound as it is and in its treble (the
    /// difference from sample to sample), where a voice stands out over a rumble. What can't be told apart isn't steady.
    /// </summary>
    public static bool IsSteadyNoise(ReadOnlySpan<short> samples)
    {
        var frames = samples.Length / FrameSamples;
        if (frames < SteadyFrames) return false;
        var levels = new float[frames];
        for (var frame = 0; frame < frames; frame++)
        {
            levels[frame] = AudioLevel.Rms(samples.Slice(frame * FrameSamples, FrameSamples));
            // Nearly every chunk leaves here, at its first word.
            if (levels[frame] > MaximumThreshold) return false;
        }
        var threshold = Threshold(levels);
        if (levels.Any(level => level > threshold) || !IsSteady(levels)) return false;
        var treble = new short[frames * FrameSamples];
        for (var i = 1; i < treble.Length; i++) treble[i] = (short)Math.Clamp(samples[i] - samples[i - 1], short.MinValue, short.MaxValue);
        return IsSteady(FrameLevels(treble));
    }

    private static bool IsSteady(float[] levels)
    {
        var floor = Floor(levels);
        return floor > 0 && levels.All(level => level <= SteadyRatio * floor);
    }

    /// <summary>
    /// The value sorting would put at <paramref name="k"/>, found by selection instead (reorders <paramref name="values"/>):
    /// the pause tracker asks for the threshold on every 40 ms block of the capture thread, and sorting every level was
    /// most of that thread's time.
    /// </summary>
    private static float NthSmallest(float[] values, int k)
    {
        int lo = 0, hi = values.Length - 1;
        while (lo < hi)
        {
            var pivot = values[(lo + hi) >>> 1];
            int i = lo, j = hi;
            while (i <= j)
            {
                while (values[i] < pivot) i++;
                while (values[j] > pivot) j--;
                if (i <= j)
                {
                    (values[i], values[j]) = (values[j], values[i]);
                    i++;
                    j--;
                }
            }
            if (k <= j) hi = j;
            else if (k >= i) lo = i;
            else return values[k];
        }
        return values[k];
    }

    /// <summary>
    /// Where the speech in <paramref name="samples"/> starts and ends, widened by <paramref name="padding"/> seconds on each
    /// side: all of it when no frame is speech.
    /// </summary>
    public static (int Start, int End) SpeechBounds(ReadOnlySpan<short> samples, double padding = PaddingSeconds)
    {
        var levels = FrameLevels(samples);
        var threshold = Threshold(levels);
        var first = Array.FindIndex(levels, level => level > threshold);
        if (first < 0) return (0, samples.Length);
        var last = Array.FindLastIndex(levels, level => level > threshold);
        var pad = AudioFormat.SampleCount(padding);
        return (Math.Max(0, first * FrameSamples - pad), Math.Min(samples.Length, (last + 1) * FrameSamples + pad));
    }

    /// <summary>
    /// Whether any frame of <paramref name="samples"/> that ends before the last <paramref name="ignoringLast"/> samples is
    /// speech. At the end of a recording, the moment before the key was let go (its click, a breath) isn't something said.
    /// </summary>
    /// <param name="pressedAt">Where the dictation key went down to stop, in samples: its click isn't something said either (see <see cref="IsKeyClick"/>).</param>
    public static bool ContainsSpeech(ReadOnlySpan<short> samples, int ignoringLast = 0, int? pressedAt = null)
    {
        var levels = FrameLevels(samples);
        var threshold = Threshold(levels);
        var counted = Math.Min(levels.Length, Math.Max(0, samples.Length - ignoringLast) / FrameSamples);
        var press = pressedAt / FrameSamples;
        for (var i = 0; i < counted; i++)
        {
            if (levels[i] > threshold && !IsKeyClick(levels, threshold, i, press)) return true;
        }
        return false;
    }

    /// <summary>
    /// A key's click is no longer than this many frames (60 ms); a syllable is. Kept short on purpose: a click that lasts
    /// longer only has the end sent again, a word taken for one would be lost.
    /// </summary>
    private const int ClickFrames = 2;
    /// <summary>A click starts within this many frames of the press being told (180 ms): the microphone hands its audio over up to 0.1 s later.</summary>
    private const int ClickWindowFrames = 6;

    /// <summary>
    /// Whether the loud frame <paramref name="frame"/> is the click of a key that went down in frame <paramref name="press"/>
    /// (WO-221): a short sound by itself that starts as the key goes down. What was being said already, or is said on, isn't.
    /// </summary>
    internal static bool IsKeyClick(IReadOnlyList<float> levels, float threshold, int frame, int? press)
    {
        if (press is not { } pressed) return false;
        // More than that around the press is something said, however it's broken up.
        var loud = 0;
        for (var i = Math.Max(0, pressed); i < Math.Min(levels.Count, pressed + ClickWindowFrames); i++)
        {
            if (levels[i] > threshold && ++loud > ClickFrames) return false;
        }
        int start = frame, end = frame + 1;
        while (start > 0 && levels[start - 1] > threshold && end - start <= ClickFrames) start--;
        while (end < levels.Count && levels[end] > threshold && end - start <= ClickFrames) end++;
        return end - start <= ClickFrames && start >= pressed && start < pressed + ClickWindowFrames;
    }
}

/// <summary>
/// Follows the live audio 30 ms at a time, to tell when the speaker last spoke and whether they spoke again after a
/// given point. Positions are sample offsets from the start of the recording. Not thread-safe.
/// </summary>
public sealed class PauseTracker
{
    private readonly List<float> _levels = new();
    /// <summary>The frame <c>_levels[0]</c> belongs to: frames before it (the chunks already cut) are forgotten.</summary>
    private int _firstFrame;
    private readonly short[] _partial = new short[VoiceActivity.FrameSamples];
    private int _partialCount;

    /// <summary>Samples appended so far.</summary>
    public int SampleCount => (_firstFrame + _levels.Count) * VoiceActivity.FrameSamples + _partialCount;

    public void Append(ReadOnlySpan<short> samples)
    {
        while (!samples.IsEmpty)
        {
            var take = Math.Min(samples.Length, VoiceActivity.FrameSamples - _partialCount);
            samples[..take].CopyTo(_partial.AsSpan(_partialCount));
            _partialCount += take;
            samples = samples[take..];
            if (_partialCount < VoiceActivity.FrameSamples) break;
            _levels.Add(AudioLevel.Rms(_partial));
            _partialCount = 0;
        }
    }

    /// <summary>Forgets the frames that end at or before <paramref name="sample"/>, so only the audio not yet cut into a chunk counts.</summary>
    public void Forget(int sample)
    {
        var drop = Math.Min(_levels.Count, sample / VoiceActivity.FrameSamples - _firstFrame);
        if (drop <= 0) return;
        _levels.RemoveRange(0, drop);
        _firstFrame += drop;
    }

    /// <summary>
    /// Where the last frame of speech ends, or null while there has been none. With <paramref name="pressedAt"/>, where the
    /// dictation key went down to stop, its click isn't speech (see <see cref="VoiceActivity.IsKeyClick"/>).
    /// </summary>
    public int? LastSpeechEnd(int? pressedAt = null)
    {
        var threshold = VoiceActivity.Threshold(_levels);
        for (var i = _levels.Count - 1; i >= 0; i--)
        {
            if (_levels[i] > threshold && !VoiceActivity.IsKeyClick(_levels, threshold, i, Frame(pressedAt))) return (_firstFrame + i + 1) * VoiceActivity.FrameSamples;
        }
        return null;
    }

    /// <summary>
    /// Whether any audio after <paramref name="sample"/> is speech, the frame straddling it included. With
    /// <paramref name="before"/>, only the frames that end by then count: the last moment of a recording (the key's click as
    /// it's let go, a breath) can be left out. <paramref name="pressedAt"/>: as for <see cref="LastSpeechEnd"/>.
    /// </summary>
    public bool SpeechAfter(int sample, int? before = null, int? pressedAt = null)
    {
        var threshold = VoiceActivity.Threshold(_levels);
        var from = Math.Max(0, sample / VoiceActivity.FrameSamples - _firstFrame);
        var to = Math.Min(_levels.Count, before is { } end ? end / VoiceActivity.FrameSamples - _firstFrame : _levels.Count);
        for (var i = from; i < to; i++)
        {
            if (_levels[i] > threshold && !VoiceActivity.IsKeyClick(_levels, threshold, i, Frame(pressedAt))) return true;
        }
        return false;
    }

    /// <summary>The place in <see cref="_levels"/> of the frame <paramref name="sample"/> is in; negative for one forgotten.</summary>
    private int? Frame(int? sample) => sample / VoiceActivity.FrameSamples - _firstFrame;
}

/// <summary>
/// Notices a recording that hears nothing: a muted microphone, a virtual device, a headset asleep. When no level has
/// risen above the voice-activity floor (<see cref="VoiceActivity.MinimumThreshold"/>) <see cref="Wait"/> seconds after
/// the recording started, the capsule says so; it stops saying so at the first level above the floor, and once anything
/// has been heard it never says so again in that recording (a pause to think isn't a silent microphone). Times are
/// seconds from the start of the recording. The same as the macOS <c>NoSoundWatch</c>; checked against
/// testdata/voice-activity-cases.json. Not thread-safe.
/// </summary>
public sealed class NoSoundWatch
{
    public const double Wait = 3.0;
    public const float Floor = VoiceActivity.MinimumThreshold;

    public enum Change { Shown, Cleared }

    /// <summary>Whether the "no sound" notice shows.</summary>
    public bool IsShowing { get; private set; }
    private bool _heard;

    /// <summary>
    /// The input's name as the one-line notice shows it (WO-70): first simplified, then up to <paramref name="limit"/>
    /// characters, a longer one shortened in the middle, so the start and the end that tell devices apart both stay.
    /// Simplified means the generic words of a Windows endpoint go ("Microphone (Realtek(R) Audio)" is "Realtek Audio";
    /// also "Microphone Array (…)", "Headset Microphone (…)", "Mikrofon (…)"), and so do "(R)", "(TM)", "®" and "™".
    /// Counts text elements, as Swift counts characters. The same as macOS; checked against
    /// testdata/voice-activity-cases.json ("displayName").
    /// </summary>
    public static string DisplayName(string device, int limit = 32)
    {
        var simplified = SimplifiedName(device);
        var name = simplified.Length == 0 ? device : simplified;
        var info = new System.Globalization.StringInfo(name);
        var count = info.LengthInTextElements;
        if (count <= limit || limit <= 2) return name;
        var head = limit / 2;
        var tail = limit - head - 1;
        return info.SubstringByTextElements(0, head) + "…" + info.SubstringByTextElements(count - tail, tail);
    }

    /// <summary>
    /// The generic words a device's name is wrapped in, longest first, so "Microphone Array (X)" isn't read as
    /// "Microphone" followed by "Array (X)".
    /// </summary>
    private static readonly string[] GenericNames =
        ["Headset Microphone", "Headsetmikrofon", "Microphone Array", "Mikrofonarray", "Microphone", "Mikrofon"];

    private static readonly string[] Marks = ["(R)", "(TM)", "®", "™"];

    internal static string SimplifiedName(string device)
    {
        var name = device.Trim();
        foreach (var generic in GenericNames)
        {
            if (!name.StartsWith(generic, StringComparison.OrdinalIgnoreCase)) continue;
            var rest = name[generic.Length..].Trim();
            if (rest.Length > 2 && rest.StartsWith('(') && rest.EndsWith(')'))
            {
                var inner = rest[1..^1].Trim();
                if (inner.Length > 0) name = inner;
            }
            break;
        }
        foreach (var mark in Marks) name = name.Replace(mark, "", StringComparison.OrdinalIgnoreCase);
        return string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Takes the level of a block of audio delivered <paramref name="time"/> seconds in, or only the time
    /// (<paramref name="level"/> null: a check by the clock, for a microphone that delivers nothing at all). Says when the
    /// notice should show or go.
    /// </summary>
    public Change? Update(float? level, double time)
    {
        if (level is { } heardLevel && heardLevel > Floor)
        {
            _heard = true;
            if (!IsShowing) return null;
            IsShowing = false;
            return Change.Cleared;
        }
        if (_heard || IsShowing || time < Wait) return null;
        IsShowing = true;
        return Change.Shown;
    }
}
