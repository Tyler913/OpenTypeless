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
        var copy = levels.ToArray();
        return Math.Clamp(2 * NthSmallest(copy, copy.Length / 10), MinimumThreshold, MaximumThreshold);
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
    public static bool ContainsSpeech(ReadOnlySpan<short> samples, int ignoringLast = 0)
    {
        var levels = FrameLevels(samples);
        var threshold = Threshold(levels);
        var counted = Math.Min(levels.Length, Math.Max(0, samples.Length - ignoringLast) / FrameSamples);
        for (var i = 0; i < counted; i++)
        {
            if (levels[i] > threshold) return true;
        }
        return false;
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

    /// <summary>Where the last frame of speech ends, or null while there has been none.</summary>
    public int? LastSpeechEnd()
    {
        var threshold = VoiceActivity.Threshold(_levels);
        for (var i = _levels.Count - 1; i >= 0; i--)
        {
            if (_levels[i] > threshold) return (_firstFrame + i + 1) * VoiceActivity.FrameSamples;
        }
        return null;
    }

    /// <summary>
    /// Whether any audio after <paramref name="sample"/> is speech, the frame straddling it included. With
    /// <paramref name="before"/>, only the frames that end by then count: the last moment of a recording (the key's click as
    /// it's let go, a breath) can be left out.
    /// </summary>
    public bool SpeechAfter(int sample, int? before = null)
    {
        var threshold = VoiceActivity.Threshold(_levels);
        var from = Math.Max(0, sample / VoiceActivity.FrameSamples - _firstFrame);
        var to = Math.Min(_levels.Count, before is { } end ? end / VoiceActivity.FrameSamples - _firstFrame : _levels.Count);
        for (var i = from; i < to; i++)
        {
            if (_levels[i] > threshold) return true;
        }
        return false;
    }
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
