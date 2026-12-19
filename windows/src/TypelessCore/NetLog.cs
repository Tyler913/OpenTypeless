using System.Diagnostics;
using System.Globalization;

namespace TypelessCore;

/// <summary>
/// One log line per request to a provider (docs/DESIGN.md §Diagnostics): what kind it was, the provider and model, how it
/// ended and how long it took, <c>[net] stt openai gpt-4o-mini-transcribe: ok in 812 ms</c>. Never the URL, a header,
/// the body or the answer. TypelessCore has no log of its own: the app sets <see cref="Sink"/> at launch (to
/// <c>AppLog.Info("net", …)</c>), and with none set (the tests, the command line) nothing is written. The same lines as
/// the macOS app's <c>NetLog</c>.
/// </summary>
public static class NetLog
{
    private static volatile Action<string>? _sink;

    /// <summary>Where the lines go; any thread may call it.</summary>
    public static Action<string>? Sink
    {
        get => _sink;
        set => _sink = value;
    }

    /// <summary>
    /// <c>stt openai whisper-1: ok in 812 ms</c> or <c>chat deepseek deepseek-chat: http 429 in 230 ms</c>;
    /// <paramref name="attempt"/> 2 and on marks a retry (<c>, attempt 2</c>).
    /// </summary>
    public static string Line(string kind, string provider, string model, string outcome, long milliseconds, int? attempt = null) =>
        kind + " " + provider + " " + model + ": " + outcome + " in " + Math.Max(0, milliseconds).ToString(CultureInfo.InvariantCulture) + " ms"
        + (attempt is > 1 ? ", attempt " + attempt.Value.ToString(CultureInfo.InvariantCulture) : "");

    /// <summary><c>stt openai whisper-1: retry 2 after http 503</c>.</summary>
    public static string RetryLine(string kind, string provider, string model, int attempt, ApiException error) =>
        kind + " " + provider + " " + model + ": retry " + attempt.ToString(CultureInfo.InvariantCulture) + " after " + error.LogKind;

    /// <summary>Times <paramref name="operation"/> and writes its line: <c>ok</c> when it returns, the error's kind when it throws (and rethrows it).</summary>
    public static async Task<T> Timed<T>(string kind, string provider, string model, Func<Task<T>> operation, int? attempt = null)
    {
        if (Sink is not { } sink) return await operation().ConfigureAwait(false);
        var clock = Stopwatch.StartNew();
        try
        {
            var result = await operation().ConfigureAwait(false);
            sink(Line(kind, provider, model, "ok", (long)Math.Round(clock.Elapsed.TotalMilliseconds), attempt));
            return result;
        }
        catch (Exception error)
        {
            sink(Line(kind, provider, model, ApiException.From(error).LogKind, (long)Math.Round(clock.Elapsed.TotalMilliseconds), attempt));
            throw;
        }
    }

    /// <summary>Writes <paramref name="text"/> to the sink, if there is one.</summary>
    public static void Write(string text) => Sink?.Invoke(text);
}
