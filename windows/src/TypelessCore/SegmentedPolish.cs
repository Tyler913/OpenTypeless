using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace TypelessCore;

/// <summary>The clean-up of one transcript: in one request, or in parts when it is long (see <see cref="SegmentedPolish"/>).</summary>
/// <param name="Text">The text to insert: each part's clean-up, or the part as spoken where that was unusable.</param>
/// <param name="FirstTokenSeconds">From the start until the first token of the part that answered first.</param>
/// <param name="TotalSeconds">From the start until the last part was in.</param>
public sealed record SegmentedPolishResult(string Text, IReadOnlyList<SegmentedPolishResult.Part> Parts, double FirstTokenSeconds,
                                           double TotalSeconds)
{
    /// <param name="Transcript">This part of the transcript, as spoken.</param>
    /// <param name="Answer">The clean-up's answer, when one came back. Kept even when it isn't used: it was billed all the same.</param>
    /// <param name="Fallback">Why <paramref name="Transcript"/> goes in as spoken instead, or null when the answer is used.</param>
    /// <param name="Error">What went wrong when no answer came back.</param>
    /// <param name="Rejected">
    /// The first answer, given the parts around it, when it was unusable because of them and the part was asked again on
    /// its own (see <see cref="SegmentedPolish.RetriedAlone"/>); billed all the same.
    /// </param>
    /// <param name="Raced">
    /// The answer to the part's request on its own, sent alongside the first one (see <see cref="SegmentedPolish.RunParts"/>),
    /// when it came back and the first answer was used; billed all the same (see <see cref="RaceBilling"/>).
    /// </param>
    /// <param name="RacedCancelled">
    /// That request on its own, when it was sent and then cancelled because the first answer was used: billed at an
    /// estimate of its prompt's input tokens (see <see cref="RaceBilling"/>).
    /// </param>
    public sealed record Part(string Transcript, HedgedPolishResult? Answer, PolishFallback? Fallback, ApiException? Error,
                              HedgedPolishResult? Rejected = null, HedgedPolishResult? Raced = null,
                              CancelledPolish? RacedCancelled = null)
    {
        /// <summary>What this part contributes to the text.</summary>
        public string Text => Fallback == null && Answer != null ? Answer.Result.Text : Transcript;
    }

    /// <summary>
    /// The answer to laying the joined parts out again as a whole (see <see cref="SegmentedPolish"/>), when one was asked
    /// for and came back; kept even when it isn't used, since it was billed all the same.
    /// </summary>
    public HedgedPolishResult? Relayout { get; init; }

    /// <summary>Whether <see cref="Text"/> is the whole laid out again, rather than the parts as they were joined.</summary>
    public bool Relaid { get; init; }

    /// <summary>How many of <see cref="Parts"/> got the answer to a request sent while the speaker was still talking (see <see cref="EarlyPolish"/>).</summary>
    public int EarlyParts { get; init; }

    /// <summary>What may be wrong with a mode's answer, which goes in all the same (WO-205, see <see cref="ModeAnswerCheck"/>); a mode's only.</summary>
    public ModeFault? Fault { get; init; }

    /// <summary>The number or starred word <see cref="Fault"/> is about, as it was said (WO-219); shown and kept in History, never logged.</summary>
    public string? Missing { get; init; }

    /// <summary>Every answer that came back, used or not, for pricing.</summary>
    public IReadOnlyList<HedgedPolishResult> Answers =>
        Parts.SelectMany(p => new[] { p.Rejected, p.Raced, p.Answer }).Append(Relayout).OfType<HedgedPolishResult>().ToList();

    /// <summary>
    /// Every request this clean-up is billed for: each answer that came back (used or not), each request a hedge
    /// cancelled, and each part's request on its own that was cancelled once sent (at an estimate, see <see cref="RaceBilling"/>).
    /// </summary>
    public IReadOnlyList<BilledRequest> Billed =>
        Answers.SelectMany(a => (a.Cancelled ?? []).Select(c => new BilledRequest(c.Model, c.Provider, c.Usage))
                                    .Prepend(new BilledRequest(a.Model, a.Provider, a.Result.Usage)))
               .Concat(Parts.Select(p => p.RacedCancelled).OfType<CancelledPolish>()
                            .Select(c => new BilledRequest(c.Model, c.Provider, c.Usage)))
               .ToList();

    /// <summary>The parts that go in as spoken.</summary>
    public IReadOnlyList<Part> Fallbacks => Parts.Where(p => p.Fallback != null).ToList();

    /// <summary>The model that answered (the first part's, should the backup have answered some parts).</summary>
    public string Model => Answers.FirstOrDefault()?.Model ?? "";

    public bool UsedBackup => Answers.Any(a => a.UsedBackup);
}

/// <summary>
/// One request a clean-up is billed for (see <see cref="SegmentedPolishResult.Billed"/>): what it used, as the server
/// reported it or as estimated, and the model and provider it is priced with.
/// </summary>
public sealed record BilledRequest(string Model, ProviderId Provider, RequestUsage? Usage);

/// <summary>The end of the part before one part of a long transcript and the start of the one after it, as spoken; null where there's none.</summary>
public sealed record SurroundingParts(string? Before, string? After);

/// <summary>
/// The request one part of a dictation's clean-up sends: hedged between the routes (see <see cref="HedgedPolish"/>) and
/// asked a second time after a transient failure, but not after a timeout, nor when the system has no connection at all.
/// <see cref="Key"/> is everything the request carries (each route's address and body), so two requests with the same
/// key are the same request (see <see cref="EarlyPolish"/>).
/// </summary>
public sealed record PartRequest(string Text, PolishRoute Primary, PolishRoute? Backup, string Key)
{
    /// <summary>How a dictation's part is tried again.</summary>
    public static RetryPolicy DictationPolicy { get; } = new(MaxAttempts: 2, RetriesTimeouts: false, LongestWait: RetryPolicy.CleanUpLongestWait,
                                                               StopsEarly: failed => failed.Offline == NetworkFailure.NoConnection);

    /// <summary>The request for <paramref name="text"/>, sent with <paramref name="surrounding"/> as the parts around it.</summary>
    public static PartRequest Of(string text, SurroundingParts? surrounding, PolishRoute primary, PolishRoute? backup)
    {
        PolishRoute With(PolishRoute route) => route with { Options = route.Options with { Surrounding = surrounding } };
        var first = With(primary);
        var second = backup is null ? null : With(backup);
        return new PartRequest(text, first, second, KeyOf(text, first) + "\u0000" + (second is null ? "" : KeyOf(text, second)));
    }

    private static string KeyOf(string text, PolishRoute route) =>
        route.Client.Endpoint.Id + " " + route.Client.Endpoint.BaseUrl.AbsoluteUri + "\u0000"
        + route.Client.PolishBody(text, route.Options, includeOptional: true).ToJsonString();

    /// <param name="meter">Told what each request is billed at (see <see cref="RequestMeter"/>).</param>
    /// <param name="policy">How it's tried again; null for <see cref="DictationPolicy"/>.</param>
    public Task<HedgedPolishResult> Send(Action<string>? onPartial, CancellationToken cancellationToken, RequestMeter? meter = null,
                                         RetryPolicy? policy = null) =>
        (policy ?? DictationPolicy).Run((_, ct) => HedgedPolish.Run(Text, Primary, Backup, cancellationToken: ct, onPartial: onPartial, meter: meter),
                                        cancellationToken: cancellationToken);
}

/// <summary>
/// Long transcripts are cleaned up in parts. Asked to clean up a long dictation in one go, models summarise it instead:
/// of 54 real dictations of a minute or more, 15 came back with under 60% of their words (the worst 2,023 → 379), often
/// rewritten into numbered lists. A part of a few hundred words gets edited as asked. The parts are split at sentence
/// ends, cleaned up in parallel with the same prompt, checked one by one, and joined again, so a long dictation is also
/// ready sooner. The text around the cursor (see <see cref="CursorContext"/>), when there is some, goes with every part,
/// since each is a request of its own and a name can come up in any of them; it's at most a few hundred tokens, and only
/// long dictations have more than one part.
/// <para>
/// A part can't see the others, so a correction of something in the part before, a list that goes on across the split
/// or the layout of the whole was lost at the seams. So each part of a dictation also gets, as reference, the end of the
/// part before it and the start of the one after (<see cref="SurroundingWords"/> words each, as spoken), in blocks of
/// their own with a note (see <see cref="Prompts.PolishUserMessage"/>). An answer that copied text from them beyond a
/// name is caught like one that copied the text around the cursor (<see cref="Prompts.CopiedContext"/>), and that part
/// goes in as spoken. And where the text's layout is the point (<see cref="Prompts.Relayouts"/>), the joined parts are
/// laid out again as a whole by one more request that may only change line breaks and list markers: its answer is used
/// only when it is the joined text exactly, but for those (<see cref="Prompts.OnlyLayoutChanged"/>), so it can't reword
/// anything, and only when it comes back in time (<see cref="RelayoutTimeout"/>).
/// </para>
/// </summary>
public static class SegmentedPolish
{
    /// <summary>
    /// Up to this many words (see <see cref="WordCount"/>: a Chinese character is one) a transcript goes in one request:
    /// about a minute and a half of Chinese, or two and a half of English.
    /// </summary>
    public const int SingleRequestLimit = 400;

    /// <summary>What a part aims for when a transcript is split.</summary>
    internal const int PartSize = 300;

    public static bool NeedsParts(string transcript) => WordCount.Count(transcript) > SingleRequestLimit;

    /// <summary>How much of each neighbouring part goes with a part, at most, in words.</summary>
    internal const int SurroundingWords = PartSize / 2;

    /// <summary>
    /// The longest joined text that is laid out again (about five minutes of speech): the request writes all of it out
    /// again, so a longer one would keep the dictation waiting.
    /// </summary>
    internal const int RelayoutLimit = 2000;

    /// <summary>
    /// How long laying the joined text out again may take before the text goes in as joined: a few seconds for the answer
    /// to start, then the time a fast model takes to write it all out again.
    /// </summary>
    public static double RelayoutTimeout(string text) => Math.Min(20, 3 + text.Length * 0.006);

    /// <summary>
    /// The neighbouring parts' text that goes with part <paramref name="index"/> of <paramref name="texts"/>: the end of the
    /// part before and the start of the part after, whole sentences where they fit in <see cref="SurroundingWords"/>.
    /// Null for a transcript in one part.
    /// </summary>
    internal static SurroundingParts? Surrounding(IReadOnlyList<string> texts, int index)
    {
        if (texts.Count < 2) return null;
        return new SurroundingParts(index > 0 ? Excerpt(texts[index - 1], fromEnd: true) : null,
                                    index + 1 < texts.Count ? Excerpt(texts[index + 1], fromEnd: false) : null);
    }

    /// <summary>
    /// Up to <see cref="SurroundingWords"/> words of <paramref name="text"/> from its end (or its start): whole sentences,
    /// or when the nearest sentence is longer than that, its nearest words.
    /// </summary>
    internal static string Excerpt(string text, bool fromEnd)
    {
        var trimmed = text.Trim();
        var sentences = Split(trimmed, IsSentenceEnd);
        var taken = Take(sentences, fromEnd);
        if (taken.Length == 0 && sentences.Count > 0)
        {
            taken = Take(Split(fromEnd ? sentences[^1] : sentences[0], IsWordEnd), fromEnd);
        }
        return taken.Trim();
    }

    /// <summary>The pieces nearest the end (or start) that fit in <see cref="SurroundingWords"/> together, in their order.</summary>
    private static string Take(List<string> pieces, bool fromEnd)
    {
        var taken = new List<string>();
        var words = 0;
        foreach (var piece in fromEnd ? Enumerable.Reverse(pieces) : pieces)
        {
            var size = WordCount.Count(piece);
            if (words + size > SurroundingWords) break;
            taken.Add(piece);
            words += size;
        }
        if (fromEnd) taken.Reverse();
        return string.Concat(taken);
    }

    /// <summary>
    /// The parts <paramref name="transcript"/> is cleaned up in: itself, untouched, unless it's long. A long one is split at
    /// sentence ends into parts of about the same size; a sentence too long to fit is split at commas, and only a run-on
    /// without either (speech recognition sometimes leaves Chinese unpunctuated) between words or characters.
    /// </summary>
    public static List<string> Parts(string transcript) => PartsAndBreaks(transcript).Select(p => p.Text).ToList();

    /// <summary><see cref="Parts"/>, each with the number of line breaks that follow it in the transcript (none after the last).</summary>
    /// <remarks>
    /// Each part but the last two is filled up to about <see cref="PartSize"/> from the start; only the last two are made
    /// about the same size, as the whole used to be. So a part never depends on what is said after the part that follows
    /// it, and while the speaker is still talking the parts said a while ago are already what this split will make of
    /// them once they stop (see <see cref="EarlyPolish"/>).
    /// </remarks>
    internal static List<(string Text, int BreaksAfter)> PartsAndBreaks(string transcript)
    {
        if (!NeedsParts(transcript)) return [(transcript, 0)];
        var pieces = Pieces(transcript.Trim());
        var filled = Fill(pieces, PartSize);
        // The last two parts are balanced against each other.
        var head = filled.Count > 2 ? filled.Take(filled.Count - 2).ToList() : [];
        var tail = filled.Skip(head.Count).SelectMany(part => part).ToList();
        var parts = head.Select(Joined).Concat(Balanced(tail)).ToList();
        // What ends a piece (the space and line breaks after a sentence) stays with it, so the breaks between two parts are
        // at the end of the first.
        return parts.Select(p => (Text: p.Text.Trim(), BreaksAfter: TrailingBreaks(p.Text))).Where(p => p.Text.Length > 0).ToList();
    }

    /// <summary>
    /// <paramref name="text"/> cut at sentence ends, each with its size in words; a sentence too long to fit is cut at
    /// commas, and only a run-on without either (speech recognition sometimes leaves Chinese unpunctuated) between words
    /// or characters.
    /// </summary>
    internal static List<(string Text, int Words)> Pieces(string text)
    {
        const int limit = PartSize / 2;
        return Split(text, IsSentenceEnd).SelectMany(sentence => WordCount.Count(sentence) <= limit
            ? [sentence]
            : Split(sentence, IsClauseEnd).SelectMany(clause => WordCount.Count(clause) > limit ? Split(clause, IsWordEnd) : [clause]))
            .Select(piece => (piece, WordCount.Count(piece))).ToList();
    }

    /// <summary>
    /// <paramref name="pieces"/> in parts of about <paramref name="target"/> words: a part ends where that leaves it closer
    /// to the target than taking the next piece as well. Where a part ends depends only on the pieces up to the next one.
    /// </summary>
    internal static List<List<(string Text, int Words)>> Fill(IEnumerable<(string Text, int Words)> pieces, double target)
    {
        var parts = new List<List<(string Text, int Words)>>();
        var current = new List<(string Text, int Words)>();
        var words = 0;
        foreach (var piece in pieces)
        {
            if (words > 0 && words + piece.Words / 2.0 > target)
            {
                parts.Add(current);
                current = [];
                words = 0;
            }
            current.Add(piece);
            words += piece.Words;
        }
        if (current.Count > 0) parts.Add(current);
        return parts;
    }

    private static (string Text, int Words) Joined(List<(string Text, int Words)> pieces) =>
        (string.Concat(pieces.Select(p => p.Text)), pieces.Sum(p => p.Words));

    /// <summary><paramref name="pieces"/> in parts of about the same size, none much over <see cref="PartSize"/>.</summary>
    private static List<(string Text, int Words)> Balanced(List<(string Text, int Words)> pieces)
    {
        var total = pieces.Sum(p => p.Words);
        if (total == 0) return pieces.Count == 0 ? [] : [Joined(pieces)];
        var count = (total + PartSize - 1) / PartSize;
        var parts = Fill(pieces, (double)total / count).Select(Joined).ToList();
        // A short leftover goes with the part before it, as long as that doesn't make it too long.
        if (parts.Count > 1 && parts[^1].Words < PartSize / 3 && parts[^2].Words + parts[^1].Words <= SingleRequestLimit)
        {
            var last = parts[^1];
            parts.RemoveAt(parts.Count - 1);
            parts[^1] = (parts[^1].Text + last.Text, parts[^1].Words + last.Words);
        }
        return parts;
    }

    /// <summary>
    /// The parts of a transcript that begins with <paramref name="settled"/> that are certain whatever is said after it,
    /// with the text of the parts around them as their requests send it (see <see cref="Surrounding"/>): what
    /// <see cref="PartsAndBreaks"/> makes of the longer transcript starts with these. Its last piece may still go on in
    /// what follows, the part it is in may still grow, and the part before that may be among the last two, which are
    /// balanced once the speaker stops: none of those is here.
    /// </summary>
    public static List<(string Text, SurroundingParts? Surrounding)> SettledParts(string settled)
    {
        var texts = SettledTexts(settled);
        return Enumerable.Range(0, Math.Max(0, texts.Count - 1)).Select(index => (texts[index], Surrounding(texts, index))).ToList();
    }

    /// <summary>
    /// The settled parts' texts (see <see cref="SettledParts"/>), and after them the one that follows the last, which may be
    /// balanced yet and is only there as what comes after it. Empty while none is settled.
    /// </summary>
    internal static List<string> SettledTexts(string settled)
    {
        var pieces = Pieces(settled.TrimStart());
        if (pieces.Count < 2) return [];
        var filled = Fill(pieces.Take(pieces.Count - 1), PartSize);
        // The open part, and the one before it.
        if (filled.Count < 3) return [];
        return filled.Take(filled.Count - 1).Select(part => Joined(part).Text.Trim()).ToList();
    }

    /// <summary>The line breaks among the spaces at the end of <paramref name="text"/>, a "\r\n" counting as one (as on macOS).</summary>
    private static int TrailingBreaks(string text)
    {
        var count = 0;
        for (var i = text.Length - 1; i >= 0 && char.IsWhiteSpace(text[i]); i--)
        {
            var c = text[i];
            if (c is not ('\n' or '\v' or '\f' or '\r' or '\u0085' or '\u2028' or '\u2029')) continue;
            if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') continue;
            count++;
        }
        return count;
    }

    /// <summary>
    /// Joins the parts' clean-ups the way transcripts are joined (see <see cref="TranscriptJoiner"/>), except that where
    /// either side is laid out over several lines (paragraphs, a list), they're kept a paragraph apart, so text doesn't run
    /// on from the last item of a list. <paramref name="breaks"/>: the line breaks the speaker dictated before each text
    /// (see <see cref="SpokenLayout"/>), where a long transcript was split at them: exactly those go back in.
    /// </summary>
    public static string Join(IEnumerable<string> texts, IReadOnlyList<int>? breaks = null)
    {
        var all = texts.ToList();
        var japanese = TranscriptJoiner.IsJapanese(all);
        var result = "";
        var previous = "";
        var index = -1;
        foreach (var text in all)
        {
            index++;
            var part = text.Trim();
            if (part.Length == 0) continue;
            var dictated = breaks != null && index < breaks.Count ? breaks[index] : 0;
            if (result.Length > 0 && dictated > 0) result += new string('\n', dictated) + part;
            else if (result.Length > 0 && (previous.Contains('\n') || part.Contains('\n'))) result += "\n\n" + part;
            else result = TranscriptJoiner.Join([result, part], japanese);
            previous = part;
        }
        return result;
    }

    /// <summary>
    /// The app's clean-up of <paramref name="transcript"/> (or its translation, when the routes' options ask for one):
    /// each part hedged between the routes (see <see cref="HedgedPolish"/>) and asked a second time after a transient
    /// failure, but not after a timeout. A second wait as long as the first would only hold the dictation up; the part goes
    /// in as spoken instead. Nor when the system has no connection at all (<see cref="NetworkFailure.NoConnection"/>): a
    /// moment later it rarely has one.
    /// </summary>
    /// <param name="concurrency">
    /// How many parts are out at once (null: all of them, which is what a dictation wants; the transcript of an hour-long
    /// file has dozens).
    /// </param>
    /// <param name="holdWhile">
    /// With a cap, a part waits to start while this says so (a file's clean-up, while a dictation is under way).
    /// </param>
    /// <remarks>
    /// A dictation's clean-up (not a translation's, nor a file's, whose parts are many and go a few at a time) sends each
    /// part with the ends of the parts around it, and is laid out again as a whole where its layout calls for it (see
    /// <see cref="SegmentedPolish"/>). <paramref name="meter"/>: told what each request is billed at, for a run that's
    /// stopped (WO-167, see <see cref="RequestMeter"/>).
    /// </remarks>
    public static async Task<SegmentedPolishResult> Run(string transcript, PolishRoute primary, PolishRoute? backup,
                                                        Action<int>? onReceived = null, CancellationToken cancellationToken = default,
                                                        int? concurrency = null, Func<bool>? holdWhile = null,
                                                        EarlyPolish? early = null, RequestMeter? meter = null)
    {
        var options = primary.Options;
        var dictation = concurrency is null;
        var reused = 0;
        var result = await RunParts(transcript, async (part, surrounding, partial, token) =>
                                    {
                                        var request = PartRequest.Of(part, surrounding, primary, backup);
                                        // The same request, sent while the speaker was still talking (see EarlyPolish).
                                        if (early?.Take(request.Key) is { } ahead)
                                        {
                                            try
                                            {
                                                var answer = await ahead.WaitAsync(token).ConfigureAwait(false);
                                                Interlocked.Increment(ref reused);
                                                partial?.Invoke(answer.Result.Text);
                                                return answer;
                                            }
                                            catch (Exception) when (!token.IsCancellationRequested)
                                            {
                                                // It failed: this part gets a request of its own, as it would have.
                                            }
                                        }
                                        return await request.Send(partial, token, meter, dictation ? null : FileTranscription.CleanUpPolicy).ConfigureAwait(false);
                                    },
                                    onReceived, cancellationToken, options.Translation, options.Vocabulary, options.Context,
                                    concurrency, holdWhile, options.DictatedLineBreaks,
                                    sendsSurrounding: dictation && options.Translation is null, strength: options.Strength,
                                    // A model on this computer answers one request at a time: a second would only hold the first up.
                                    asksAlone: (part, surrounding) => !primary.Client.Endpoint.Id.IsLocal()
                                        && early?.Holds(PartRequest.Of(part, surrounding, primary, backup).Key) != true,
                                    estimateAlone: part => RaceBilling.Cancelled(part, primary)).ConfigureAwait(false);
        result = result with { EarlyParts = Volatile.Read(ref reused) };
        if (!dictation || result.Parts.Count < 2 || !Prompts.Relayouts(options.Layout) || options.DictatedLineBreaks
            || WordCount.Count(result.Text) > RelayoutLimit)
        {
            return result;
        }
        return await Relaid(result, primary, cancellationToken, meter).ConfigureAwait(false);
    }

    /// <summary>
    /// <paramref name="result"/> with its joined text laid out again as a whole by <paramref name="route"/>'s layout, when
    /// the answer comes back within <see cref="RelayoutTimeout"/> and changed nothing but the layout; as it was otherwise.
    /// Throws only when cancelled.
    /// </summary>
    internal static async Task<SegmentedPolishResult> Relaid(SegmentedPolishResult result, PolishRoute route, CancellationToken cancellationToken,
                                                             RequestMeter? meter = null)
    {
        var relayout = route with { Options = route.Options with { Relayout = true, Context = null, Surrounding = null, OnContextSent = null } };
        HedgedPolishResult answer;
        try
        {
            answer = await Timeouts.WithTimeout(RelayoutTimeout(result.Text),
                                                ct => HedgedPolish.Run(result.Text, relayout, null, cancellationToken: ct, meter: meter),
                                                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            if (cancellationToken.IsCancellationRequested || ApiException.From(error).IsCancelled) throw ApiException.Cancelled();
            return result;
        }
        var used = !answer.Result.Truncated && Prompts.OnlyLayoutChanged(result.Text, answer.Result.Text);
        return result with { Text = used ? answer.Result.Text.Trim() : result.Text, Relayout = answer, Relaid = used };
    }

    /// <summary>
    /// Cleans up the parts of <paramref name="transcript"/> with <paramref name="polish"/>, all at once (or
    /// <paramref name="concurrency"/> at a time), and puts each part's answer through <see cref="Prompts.Fallback"/>
    /// (<see cref="Prompts.TranslationFallback"/> when it's a translation into <paramref name="translation"/>): a part whose
    /// answer is unusable, or that got none, goes in as spoken. Throws only when no part got an answer (the first part's
    /// error), or when cancelled. <paramref name="onReceived"/> gets how long the parts' text is so
    /// far, all of them together.
    /// <paramref name="vocabulary"/>: the speaker's terms, which a translation keeps as they are. <paramref name="context"/>:
    /// the text around the cursor the requests carry, if any. <paramref name="keepsLineBreaks"/>: the transcript's line
    /// breaks were dictated, and those between two parts are put back as they were.
    /// </summary>
    public static Task<SegmentedPolishResult> Run(string transcript,
                                                  Func<string, Action<string>?, CancellationToken, Task<HedgedPolishResult>> polish,
                                                  Action<int>? onReceived = null, CancellationToken cancellationToken = default,
                                                  TranslationTarget? translation = null, IReadOnlyList<string>? vocabulary = null,
                                                  string? context = null, int? concurrency = null, Func<bool>? holdWhile = null,
                                                  bool keepsLineBreaks = false) =>
        RunParts(transcript, (part, _, partial, token) => polish(part, partial, token), onReceived, cancellationToken, translation,
                 vocabulary, context, concurrency, holdWhile, keepsLineBreaks, sendsSurrounding: false);

    /// <summary>
    /// <see cref="Run(string, Func{string, Action{string}?, CancellationToken, Task{HedgedPolishResult}}, Action{int}?, CancellationToken, TranslationTarget?, IReadOnlyList{string}?, string?, int?, Func{bool}?, bool)"/>,
    /// with <paramref name="polish"/> given each part's surrounding parts (see <see cref="Surrounding"/>) when
    /// <paramref name="sendsSurrounding"/> and there's more than one part; an answer that copied from them beyond what
    /// the clean-up allows is then not used, and such a part is also asked on its own at the same time, unless
    /// <paramref name="asksAlone"/> says no, and while fewer than <paramref name="maxParallelAlone"/> of those are out (see
    /// <see cref="RaceBilling"/>). <paramref name="estimateAlone"/>: what such a request on its own is billed at when it was
    /// sent and then cancelled; without it, nothing. <paramref name="strength"/>: how heavily the parts were cleaned up,
    /// which the guards allow for.
    /// </summary>
    public static async Task<SegmentedPolishResult> RunParts(string transcript,
                                                             Func<string, SurroundingParts?, Action<string>?, CancellationToken, Task<HedgedPolishResult>> polish,
                                                             Action<int>? onReceived = null, CancellationToken cancellationToken = default,
                                                             TranslationTarget? translation = null, IReadOnlyList<string>? vocabulary = null,
                                                             string? context = null, int? concurrency = null, Func<bool>? holdWhile = null,
                                                             bool keepsLineBreaks = false, bool sendsSurrounding = false,
                                                             PolishStrength strength = PolishStrength.Standard,
                                                             Func<string, SurroundingParts, bool>? asksAlone = null,
                                                             int maxParallelAlone = RaceBilling.MaxParallelAlone,
                                                             Func<string, CancelledPolish>? estimateAlone = null)
    {
        var split = PartsAndBreaks(transcript);
        var texts = split.Select(p => p.Text).ToList();
        int[] breaks = keepsLineBreaks ? split.Take(split.Count - 1).Select(p => p.BreaksAfter).Prepend(0).ToArray() : [];
        var clock = Stopwatch.StartNew();
        var progress = new PartialProgress(texts.Count, onReceived);
        var gate = concurrency is { } limit ? new SemaphoreSlim(Math.Max(1, limit)) : null;
        var surroundings = texts.Select((_, index) => sendsSurrounding ? Surrounding(texts, index) : null).ToList();
        var slots = new RaceSlots(maxParallelAlone);
        var outcomes = await Task.WhenAll(texts.Select((text, index) => Attempt(text, index))).ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested) throw ApiException.Cancelled();
        var results = new List<SegmentedPolishResult.Part>();
        for (var i = 0; i < texts.Count; i++)
        {
            var outcome = outcomes[i];
            if (outcome.Answer is { } answer)
            {
                var fallback = Unusable(texts[i], answer, outcome.Alone ? null : surroundings[i]);
                results.Add(new SegmentedPolishResult.Part(texts[i], answer, fallback, null, outcome.Rejected, outcome.Raced,
                                                           outcome.RacedCancelled));
            }
            else
            {
                var apiError = ApiException.From(outcome.Error!);
                if (apiError.IsCancelled) throw apiError;
                results.Add(new SegmentedPolishResult.Part(texts[i], null, PolishFallback.Failed, apiError, null, outcome.Raced,
                                                           outcome.RacedCancelled));
            }
        }
        // Nothing came back at all: the clean-up failed, just as a single request would have.
        if (results.All(p => p.Answer == null) && results[0].Error is { } first) throw first;
        var firstToken = results.Where(p => p.Answer != null).Select(p => p.Answer!.FirstTokenSeconds).DefaultIfEmpty(0).Min();
        return new SegmentedPolishResult(Join(results.Select(p => p.Text), breaks), results, firstToken, clock.Elapsed.TotalSeconds);

        // Why an answer can't go in for a part, given these surrounding parts as its reference, or null when it can.
        PolishFallback? Unusable(string text, HedgedPolishResult answer, SurroundingParts? surrounding) => translation is null
            ? Prompts.Fallback(text, answer.Result.Text, answer.Result.Truncated, Reference(context, surrounding), strength)
            : Prompts.TranslationFallback(text, answer.Result.Text, answer.Result.Truncated, translation, vocabulary);

        // A part with the parts around it is also asked on its own, at the same time: its answer is there the moment the
        // first one turns out to lean on them (RetriedAlone), or fails. Asked only after it, the part kept the dictation
        // waiting for a second request: the long-dictation eval's total p50 went from 0.99 s to 1.78 s (Dec 2026). Once the
        // first answer is used, the request on its own is cancelled and not waited for, and billed all the same (see
        // RaceBilling): its answer when it came back, an estimate when it was out. Not for a part asksAlone turns down (its
        // answer was sent for while the speaker talked, see EarlyPolish), nor while maxParallelAlone are out: that one is
        // asked again after. As macOS.
        async Task<PartOutcome> Raced(string text, SurroundingParts around, int index)
        {
            if (asksAlone?.Invoke(text, around) == false) return await Afterwards(text, around, index).ConfigureAwait(false);
            var entry = new RaceEntry(slots);
            var aloneCancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            // A moment after the first, so that one is ahead of it at a provider that takes a few at a time; not sent at
            // all when the first answer is used by then, or no slot is free. Null when it wasn't sent.
            var aloneTask = Task.Run(async () =>
            {
                await Task.Delay(AloneDelay, aloneCancel.Token).ConfigureAwait(false);
                // What it is billed at if it's cancelled once sent, worked out here and not when the part's answer is used:
                // that builds the whole prompt, and the part's answer would wait for it.
                if (!entry.Start(estimateAlone?.Invoke(text))) return null;
                try
                {
                    var reply = await polish(text, null, null, aloneCancel.Token).ConfigureAwait(false);
                    entry.Finish(reply);
                    return reply;
                }
                catch
                {
                    entry.Finish(null);
                    throw;
                }
            });
            try
            {
                HedgedPolishResult answer;
                try
                {
                    answer = await polish(text, around, partial => progress.Update(index, partial), cancellationToken).ConfigureAwait(false);
                }
                catch (Exception error) when (!ApiException.From(error).IsCancelled && !cancellationToken.IsCancellationRequested)
                {
                    // The first one failed: the part on its own, if that was sent and came back, or the first one's error.
                    HedgedPolishResult? sentAlone = null;
                    try
                    {
                        sentAlone = await aloneTask.ConfigureAwait(false);
                    }
                    catch
                    {
                        // Its error doesn't matter: the first one's is reported.
                    }
                    entry.Close();
                    if (sentAlone is null) return new PartOutcome(null, error, false, null);
                    progress.Update(index, sentAlone.Result.Text);
                    return new PartOutcome(sentAlone, null, true, null);
                }
                if (Unusable(text, answer, around) is { } reason && RetriedAlone.Contains(reason) && !cancellationToken.IsCancellationRequested)
                {
                    try
                    {
                        var alone = await aloneTask.ConfigureAwait(false);
                        entry.Close();
                        // It found no slot: asked on its own now, as it would have been without the race.
                        if (alone is null) return await Again(text, around, index, answer).ConfigureAwait(false);
                        progress.Update(index, alone.Result.Text);
                        return new PartOutcome(alone, null, true, answer);
                    }
                    catch (Exception error) when (!ApiException.From(error).IsCancelled && !cancellationToken.IsCancellationRequested)
                    {
                        // The first answer stands (and goes in as spoken).
                        entry.Close();
                        return new PartOutcome(answer, null, false, null);
                    }
                    catch (Exception error)
                    {
                        entry.Close();
                        return new PartOutcome(null, error, false, answer);
                    }
                }
                // The first answer stands: the request on its own is billed as it ended.
                var (second, late, estimate) = entry.Close();
                return RaceBilling.BilledAs(second, usedAlone: false) switch
                {
                    RaceBilling.Billed.Answer => new PartOutcome(answer, null, false, null, Raced: late),
                    RaceBilling.Billed.Estimate => new PartOutcome(answer, null, false, null, RacedCancelled: estimate),
                    _ => new PartOutcome(answer, null, false, null),
                };
            }
            finally
            {
                // Not waited for: the part goes on, and the request's end (or cancellation) is only observed. Closed first,
                // so nothing is sent from now on.
                entry.Close();
                aloneCancel.Cancel();
                _ = aloneTask.ContinueWith(t =>
                {
                    _ = t.Exception;
                    aloneCancel.Dispose();
                }, TaskScheduler.Default);
            }
        }

        // The part with the parts around it, and on its own only once that answer leaned on them.
        async Task<PartOutcome> Afterwards(string text, SurroundingParts around, int index)
        {
            var answer = await polish(text, around, partial => progress.Update(index, partial), cancellationToken).ConfigureAwait(false);
            return await Again(text, around, index, answer).ConfigureAwait(false);
        }

        // The answer given the parts around it, or when it leaned on them, the part asked again on its own.
        async Task<PartOutcome> Again(string text, SurroundingParts around, int index, HedgedPolishResult answer)
        {
            if (Unusable(text, answer, around) is { } reason && RetriedAlone.Contains(reason) && !cancellationToken.IsCancellationRequested)
            {
                try
                {
                    var alone = await polish(text, null, partial => progress.Update(index, partial), cancellationToken).ConfigureAwait(false);
                    return new PartOutcome(alone, null, true, answer);
                }
                catch (Exception error) when (!ApiException.From(error).IsCancelled)
                {
                    // The first answer stands (and goes in as spoken).
                }
            }
            return new PartOutcome(answer, null, false, null);
        }

        // A part's answer, and with it whether the part was cleaned up without the parts around it, and the first answer
        // that was set aside for that.
        async Task<PartOutcome> Attempt(string text, int index)
        {
            if (gate != null)
            {
                // One that waited its turn past a cancellation doesn't start at all.
                try
                {
                    await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return new PartOutcome(null, ApiException.Cancelled(), false, null);
                }
                // The turn can come with the cancellation, freed by the part it stopped: the semaphore doesn't check it then.
                if (cancellationToken.IsCancellationRequested)
                {
                    gate.Release();
                    return new PartOutcome(null, ApiException.Cancelled(), false, null);
                }
            }
            try
            {
                if (gate != null && holdWhile != null)
                {
                    while (holdWhile()) await Task.Delay(200, cancellationToken).ConfigureAwait(false);
                }
                if (surroundings[index] is { } around) return await Raced(text, around, index).ConfigureAwait(false);
                var answer = await polish(text, null, partial => progress.Update(index, partial), cancellationToken).ConfigureAwait(false);
                return new PartOutcome(answer, null, true, null);
            }
            catch (Exception error)
            {
                return new PartOutcome(null, error, false, null);
            }
            finally
            {
                gate?.Release();
            }
        }
    }

    /// <summary>
    /// A part's answer (or its error), whether the part was cleaned up without the parts around it, the first answer that
    /// was set aside for that, and its request on its own when that was billed but not used (see <see cref="RaceBilling"/>).
    /// </summary>
    private sealed record PartOutcome(HedgedPolishResult? Answer, Exception? Error, bool Alone, HedgedPolishResult? Rejected,
                                      HedgedPolishResult? Raced = null, CancelledPolish? RacedCancelled = null);

    /// <summary>
    /// What, in a part's answer given the parts around it, the reference itself explains: it took their text over
    /// (<c>Copied</c>), or wrote them out too (<c>Answered</c>: much longer; <c>Unrelated</c>: far from the part). The eval
    /// of long dictations (eval/polish-long.json, Dec 2026) had one part in most of them go in as spoken this way, its
    /// fillers kept. Such a part is asked again on its own, as parts were before they had a reference: a correction across
    /// the seam then stays in the next part, as spoken, and the part is still cleaned up. As macOS.
    /// </summary>
    internal static readonly IReadOnlySet<PolishFallback> RetriedAlone =
        new HashSet<PolishFallback> { PolishFallback.Copied, PolishFallback.Answered, PolishFallback.Unrelated };

    /// <summary>How long after a part's request with the parts around it the one on its own goes out (see <see cref="RunParts"/>).</summary>
    internal static readonly TimeSpan AloneDelay = TimeSpan.FromSeconds(0.1);

    /// <summary>
    /// Everything a part's request carried as reference, for <see cref="Prompts.CopiedContext"/>: the text around the cursor
    /// and the ends of the parts around it. Null when there was none.
    /// </summary>
    internal static string? Reference(string? context, SurroundingParts? surrounding)
    {
        var all = new[] { context, surrounding?.Before, surrounding?.After }.Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
        return all.Count == 0 ? null : string.Join("\n", all);
    }

    // MARK: - Splitting

    /// <summary>
    /// Cuts <paramref name="text"/> after every character <paramref name="isEnd"/> accepts (given the character after it).
    /// What follows an end (spaces, more punctuation, a closing quote or bracket) stays with the piece it ends.
    /// </summary>
    internal static List<string> Split(string text, Func<Rune, Rune?, bool> isEnd)
    {
        var runes = text.EnumerateRunes().ToArray();
        var pieces = new List<string>();
        var current = new StringBuilder();
        var ended = false;
        for (var i = 0; i < runes.Length; i++)
        {
            if (ended && !Trails(runes[i]))
            {
                pieces.Add(current.ToString());
                current.Clear();
                ended = false;
            }
            current.Append(runes[i].ToString());
            if (isEnd(runes[i], i + 1 < runes.Length ? runes[i + 1] : null)) ended = true;
        }
        if (current.Length > 0) pieces.Add(current.ToString());
        return pieces;
    }

    private static bool Trails(Rune rune) => Rune.IsWhiteSpace(rune) || Rune.GetUnicodeCategory(rune)
        is UnicodeCategory.ClosePunctuation or UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OtherPunctuation;

    /// <summary>"." only ends a sentence before a space or at the end, so "3.5" and "macOS 27.1" stay whole.</summary>
    internal static bool IsSentenceEnd(Rune rune, Rune? next) =>
        rune.Value is '\n' or '\r' or '。' or '！' or '？' or '；' or '…' or '!' or '?' or ';'
        || (rune.Value == '.' && (next is not { } following || Rune.IsWhiteSpace(following)));

    /// <summary>Likewise "," and ":" only before a space, so "1,000" and "10:30" stay whole.</summary>
    internal static bool IsClauseEnd(Rune rune, Rune? next) =>
        rune.Value is '，' or '、' or '：'
        || (rune.Value is ',' or ':' && (next is not { } following || Rune.IsWhiteSpace(following)));

    internal static bool IsWordEnd(Rune rune, Rune? next) => Rune.IsWhiteSpace(rune) || WordCount.IsCjkWordCharacter(rune.Value);

    /// <summary>
    /// How much of each part has come so far, passed on as one sum, so the progress bar moves with all of them together. Only
    /// the lengths: joining the texts for every token, with 30 parts coming in at once, took seconds of CPU.
    /// </summary>
    private sealed class PartialProgress(int count, Action<int>? onChange)
    {
        private readonly int[] _lengths = new int[count];
        private int _total;

        public void Update(int index, string text)
        {
            if (onChange is null) return;
            // Under the lock, so the sums are passed on in order.
            lock (_lengths)
            {
                _total += text.Length - _lengths[index];
                _lengths[index] = text.Length;
                onChange(_total);
            }
        }
    }
}
