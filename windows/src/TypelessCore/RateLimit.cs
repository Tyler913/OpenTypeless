using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http;

namespace TypelessCore;

/// <summary>
/// How long a provider asked to be left alone: its answer's <c>Retry-After</c>, in either of the forms HTTP gives it. The
/// cases are in <c>testdata/network-cases.json</c>, read by both test suites.
/// </summary>
public static class RetryAfterHeader
{
    /// <summary>
    /// Seconds from <paramref name="now"/>: a number ("7", "1.5"), or a date ("Wed, 21 Oct 2026 07:28:00 GMT"; one that has
    /// passed is 0). Null without one, and for anything else.
    /// </summary>
    public static double? Seconds(string? header, DateTimeOffset? now = null)
    {
        var value = header?.Trim() ?? "";
        if (value.Length == 0) return null;
        if (value.All(c => char.IsAsciiDigit(c) || c == '.'))
        {
            return double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds) ? seconds : null;
        }
        return DateTimeOffset.TryParseExact(value, "r", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? Math.Max(0, (date - (now ?? DateTimeOffset.UtcNow)).TotalSeconds) : null;
    }

    /// <summary>As it was sent: the typed header drops a number with a fraction.</summary>
    internal static double? Seconds(HttpResponseMessage response) =>
        response.Headers.NonValidated.TryGetValues("Retry-After", out var values) ? Seconds(values.ToString()) : null;
}

/// <summary>
/// The models a provider has just turned a request down for because of its rate limit (or asked to wait for with
/// <c>Retry-After</c>), and until when: a dictation's other chunks wait it out instead of spending an upload and an attempt
/// each to be told the same, and no audio is sent ahead of time meanwhile. By address, model and key, since limits are
/// counted per model and account: a limit on speech-to-text says nothing about the clean-up on the same host.
///
/// Thread-safety: every member may be called from any thread.
/// </summary>
public sealed class RateLimitCooldown
{
    public static readonly RateLimitCooldown Shared = new();

    /// <summary>A longer wait is kept for this long only, then the provider is asked again: the user may have raised the limit.</summary>
    public const double LongestKept = 60;
    /// <summary>
    /// How long a limit that doesn't say when it ends holds back everything else, at most: a file's backoff grows to half a
    /// minute, and a dictation started meanwhile would be turned down without having been sent.
    /// </summary>
    internal const double LongestGuess = 8;

    private readonly Func<double> _clock;
    private readonly ConcurrentDictionary<string, (double Until, ApiException Error)> _held = new();

    public RateLimitCooldown(Func<double>? clock = null)
    {
        _clock = clock ?? (() => Environment.TickCount64 / 1000.0);
    }

    internal static string Key(ProviderEndpoint endpoint, string model) => endpoint.BaseUrl.AbsoluteUri + "\n" + model + "\n" + endpoint.ApiKey;

    /// <summary>
    /// How long <paramref name="error"/> holds other requests back: what the provider asked for, or for a 429 that doesn't
    /// say, as long as the attempt itself waits (<paramref name="backoff"/>). Null for an error that says nothing about the
    /// next request.
    /// </summary>
    public static double? Seconds(ApiException error, double backoff)
    {
        if (!error.IsRetryable || error.Kind != ApiErrorKind.Http) return null;
        var seconds = error.RetryAfter ?? (error.IsRateLimit ? backoff : 0);
        return seconds > 0 ? Math.Min(seconds, LongestKept) : null;
    }

    internal void Note(string key, ApiException error, double backoff)
    {
        if (Seconds(error, Math.Min(backoff, LongestGuess)) is not { } seconds) return;
        var held = (Until: _clock() + seconds, Error: error);
        _held.AddOrUpdate(key, held, (_, earlier) => earlier.Until > held.Until ? earlier : held);
    }

    /// <summary>How much longer requests are held back, and the error that said so; null when they aren't.</summary>
    internal (double Seconds, ApiException Error)? Remaining(string key)
    {
        if (!_held.TryGetValue(key, out var held)) return null;
        var seconds = held.Until - _clock();
        return seconds > 0 ? (seconds, held.Error) : null;
    }

    /// <summary>
    /// Returns once nothing is held back any more. Throws the error that said to wait, without waiting, when that would
    /// take more than <paramref name="longest"/> seconds.
    /// </summary>
    internal async Task WaitOut(string key, double longest, CancellationToken cancellationToken)
    {
        var began = _clock();
        while (true)
        {
            // Read from the clock, not added up from what each pass was to wait: Windows' clock stands still for some 15 ms at
            // a time, and thousands of passes that waited for nothing added up to `longest`.
            var waited = _clock() - began;
            if (Remaining(key) is not { } held) return;
            // Asks for more than `longest`, so the retries stop here too.
            if (waited + held.Seconds > longest) throw ApiException.Http(held.Error.Status, held.Error.Detail, waited + held.Seconds);
            // Rounded up: a delay drops the fraction of a millisecond, so one shorter than that doesn't wait at all.
            await Task.Delay((int)Math.Ceiling(held.Seconds * 1000), cancellationToken).ConfigureAwait(false);
        }
    }
}
