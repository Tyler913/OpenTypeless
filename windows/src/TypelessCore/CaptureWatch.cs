using System.Globalization;

namespace TypelessCore;

/// <summary>
/// Whether the microphone delivers what the clock says it should. A stream can stop with no error, or hand over only part
/// of the audio (AirPods on Windows have kept a third of it), and the dictation then reads as if it were complete.
///
/// Asked now and then while a dictation records, with how many samples have come in all and when the last block came. Bad
/// is no block for <see cref="Stall"/> seconds, or under <see cref="Share"/> of the samples due over the last
/// <see cref="Window"/>. The first time it answers Reopen; bad again after that is Incomplete, said once, and the speaker
/// is told at the end. Not taken for a fault: a microphone that's slow to start (nothing is counted before its first
/// block, which may take <see cref="FirstBlock"/>), a short pause, and the computer sleeping or this check being held up
/// (two checks more than <see cref="Gap"/> apart start over).
/// </summary>
public sealed class CaptureWatch
{
    public enum Verdict
    {
        Fine,
        /// <summary>Open the microphone again.</summary>
        Reopen,
        /// <summary>It was opened again and still isn't delivering.</summary>
        Incomplete,
    }

    /// <summary>How long the first block may take after the microphone was opened (again), in seconds.</summary>
    public const double FirstBlock = 4;
    public const double Stall = 1.5;
    public const double Window = 5;
    public const double Share = 0.7;
    public const double Gap = 2;

    private double _begun;
    private double _lastCheck;
    /// <summary>The samples there were at each check, from the newest one at least <see cref="Window"/> ago.</summary>
    private readonly List<(double Time, long Samples)> _marks = new();

    public bool Reopened { get; private set; }
    public bool IsIncomplete { get; private set; }

    /// <param name="now">A monotonic time in seconds, as everywhere here.</param>
    public CaptureWatch(double now)
    {
        _begun = now;
        _lastCheck = now;
    }

    /// <summary>The microphone was opened again for another reason (the default input changed): its time starts over.</summary>
    public void Restart(double now)
    {
        _begun = now;
        _lastCheck = now;
        _marks.Clear();
    }

    public Verdict Check(double now, long samples, double? lastBlock)
    {
        if (IsIncomplete) return Verdict.Fine;
        if (now - _lastCheck > Gap)
        {
            Restart(now);
            return Verdict.Fine;
        }
        _lastCheck = now;
        if (lastBlock is not { } last || last < _begun) return now - _begun >= FirstBlock ? Bad(now) : Verdict.Fine;
        if (now - last >= Stall) return Bad(now);
        _marks.Add((now, samples));
        while (_marks.Count > 1 && now - _marks[1].Time >= Window) _marks.RemoveAt(0);
        var elapsed = now - _marks[0].Time;
        if (elapsed < Window) return Verdict.Fine;
        var due = elapsed * AudioFormat.SampleRate;
        return samples - _marks[0].Samples < due * Share ? Bad(now) : Verdict.Fine;
    }

    /// <summary>
    /// Whether a recording that ends now lacks some of what was said: it was found incomplete, or the microphone was opened
    /// again and nothing has come from it since.
    /// </summary>
    public bool MissesSome(double? lastBlock) => IsIncomplete || (Reopened && (lastBlock ?? double.NegativeInfinity) < _begun);

    private Verdict Bad(double now)
    {
        if (Reopened)
        {
            IsIncomplete = true;
            return Verdict.Incomplete;
        }
        Reopened = true;
        Restart(now);
        return Verdict.Reopen;
    }

    /// <summary>The log's line at the end of a recording: <c>12.3 s of 12.5 s (98%)</c>.</summary>
    public static string Summary(long samples, double elapsed)
    {
        var delivered = samples / (double)AudioFormat.SampleRate;
        var share = elapsed > 0 ? (int)Math.Round(delivered / elapsed * 100, MidpointRounding.AwayFromZero) : 100;
        return string.Format(CultureInfo.InvariantCulture, "{0:0.0} s of {1:0.0} s ({2}%)", delivered, elapsed, share);
    }
}
