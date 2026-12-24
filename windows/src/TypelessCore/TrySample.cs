using System.Globalization;

namespace TypelessCore;

/// <summary>
/// "Try it" (WO-178), on the stage of every mode's page (4.0): what its fields start with when the speaker asks for their own
/// words in place of the sample. The same
/// as the macOS app's, with shared cases in <c>testdata/try-sample-cases.json</c>.
/// </summary>
public static class TrySample
{
    /// <summary>The longest text a trial takes, in characters.</summary>
    public const int Limit = 2_000;

    /// <summary>A History record, as far as the choice looks at it: its transcript is as it was said, <paramref name="Inserted"/> the text that went in.</summary>
    public readonly record struct Candidate(HistoryPruning.Kind Status, HistoryKind Kind, string Transcript, string Inserted = "");

    /// <summary>
    /// The transcript of the newest finished dictation of at most <see cref="Limit"/> characters among
    /// <paramref name="records"/>, which are newest first: never a file's, a question's or an edit's.
    /// <paramref name="sample"/>, the page's own sentence, when there is none.
    /// </summary>
    public static string Text(IEnumerable<Candidate> records, string sample) => Newest(records, record => record.Transcript) ?? sample;

    /// <summary>
    /// The text selected that a trial of Edit selection starts with (4.0): what went in for that dictation, which is what one
    /// would select and change; <paramref name="sample"/>, the page's own, when there is none.
    /// </summary>
    public static string Selection(IEnumerable<Candidate> records, string sample) => Newest(records, record => record.Inserted) ?? sample;

    /// <summary><paramref name="text"/> of the newest finished dictation whose text isn't blank nor too long.</summary>
    private static string? Newest(IEnumerable<Candidate> records, Func<Candidate, string?> text)
    {
        foreach (var record in records)
        {
            if (record.Status != HistoryPruning.Kind.Finished || !IsSpoken(record.Kind)) continue;
            var found = text(record);
            if (string.IsNullOrWhiteSpace(found)) continue;
            if (Fits(found)) return found;
        }
        return null;
    }

    /// <summary>Something said to be written down: a dictation, in a mode or not, or a translation.</summary>
    private static bool IsSpoken(HistoryKind kind) => kind is HistoryKind.Dictation or HistoryKind.Translation;

    /// <summary>A character is at least one UTF-16 unit, so a short text needs no count.</summary>
    private static bool Fits(string text) => text.Length <= Limit || TextMetrics.CharacterCount(text) <= Limit;

    /// <summary><paramref name="text"/>, or its first <see cref="Limit"/> characters.</summary>
    public static string Cut(string text) => Fits(text) ? text : new StringInfo(text).SubstringByTextElements(0, Limit);
}

/// <summary>How one trial ended (WO-178).</summary>
public abstract record TrialOutcome
{
    /// <param name="Text">What came back.</param>
    /// <param name="Model">The model that answered, the backup's when it did; null when nothing was asked.</param>
    /// <param name="Provider">Its provider.</param>
    /// <param name="Seconds">From the button to the whole answer.</param>
    /// <param name="IsPartial">Some parts of the text came back as they were said.</param>
    /// <param name="Cost">What its requests cost, in USD (WO-187); null when that isn't known for all of them.</param>
    /// <param name="Fault">What may be wrong with a mode's answer (WO-205).</param>
    /// <param name="Missing">The number or word that fault is about (WO-219).</param>
    public sealed record Answered(string Text, string? Model, ProviderId? Provider, double Seconds, bool IsPartial = false,
                                  double? Cost = null, ModeFault? Fault = null, string? Missing = null) : TrialOutcome;

    /// <param name="Reason">Why there is no answer, to show as it is.</param>
    public sealed record Failed(string Reason) : TrialOutcome;

    public sealed record Stopped : TrialOutcome;
}

/// <summary>
/// One trial (WO-178): asked as a dictation's clean-up or mode is, its requests counted however it ends, and its text handed
/// back and nowhere else. As macOS.
/// </summary>
public static class Trial
{
    /// <summary>
    /// Runs <paramref name="ask"/>, and has <paramref name="count"/> add what its requests are billed at, once: the result's,
    /// or, when the trial was stopped or failed, what the meter noted (as a stopped redo, WO-167).
    /// <paramref name="count"/> gives back what they cost, when that's known.
    /// </summary>
    public static async Task<TrialOutcome> Run(Func<IReadOnlyList<BilledRequest>, double?> count,
                                               Func<RequestMeter, CancellationToken, Task<SegmentedPolishResult>> ask, CancellationToken token)
    {
        var meter = new RequestMeter();
        SegmentedPolishResult result;
        try
        {
            result = await ask(meter, token);
        }
        catch (Exception error)
        {
            count(meter.Billed);
            return token.IsCancellationRequested ? new TrialOutcome.Stopped() : new TrialOutcome.Failed(ApiException.From(error).Message);
        }
        if (token.IsCancellationRequested)
        {
            count(meter.Billed);
            return new TrialOutcome.Stopped();
        }
        var cost = count(result.Billed);
        if (result.Parts.FirstOrDefault(part => part.Fallback == null)?.Answer is not { } used)
        {
            return new TrialOutcome.Failed(Problem(result.Parts.FirstOrDefault()));
        }
        return new TrialOutcome.Answered(result.Text, used.Model, used.Provider, result.TotalSeconds, result.Fallbacks.Count > 0, cost, result.Fault, result.Missing);
    }

    /// <summary>Why no part of an answer can be used: the request's error, or what was wrong with the text.</summary>
    private static string Problem(SegmentedPolishResult.Part? part)
    {
        if (part?.Error is { } error) return error.Message;
        var reason = part?.Fallback switch
        {
            PolishFallback.Truncated => L("改写被截断了", "the rewrite was cut off"),
            PolishFallback.Answered => L("模型回复了别的内容，没有改写", "the model replied instead of editing"),
            _ => L("没有可用的改写", "no usable rewrite came back"),
        };
        return char.ToUpper(reason[0], CultureInfo.CurrentUICulture) + reason[1..];
    }
}
