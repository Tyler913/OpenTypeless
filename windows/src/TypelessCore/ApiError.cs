using System.Net.Http;
using System.Net.Sockets;

namespace TypelessCore;

/// <summary>
/// The last three are on-device recognition's own (see <see cref="OnDeviceTranscriber"/>): a spoken language its model
/// doesn't know, a model that isn't downloaded, and a recognition that failed. None of them is worth a retry.
/// </summary>
public enum ApiErrorKind { MissingApiKey, Http, Network, Timeout, BadResponse, Cancelled, UnsupportedLanguage, ModelMissing, OnDevice }

/// <summary>
/// Why a request didn't reach the provider, when the network is to blame rather than the provider (see
/// <see cref="OfflineFallback"/>). The same names as on macOS.
/// </summary>
public enum NetworkFailure
{
    /// <summary>The system has no connection at all: no network adapter connected, or no route anywhere.</summary>
    NoConnection,
    /// <summary>The provider's host couldn't be found or reached: a DNS failure, no route to it, or the connection refused.</summary>
    HostUnreachable,
    /// <summary>
    /// The connection dropped part way. A server that turns a request down mid-upload does that too, so on its own it
    /// isn't taken for being offline.
    /// </summary>
    ConnectionLost,
}

/// <summary>Every failure the pipeline reports. Mirrors the macOS <c>APIError</c> enum case for case.</summary>
public sealed class ApiException : Exception, IEquatable<ApiException>
{
    public ApiErrorKind Kind { get; }
    /// <summary>Provider name (missing key), response message (HTTP), or description (network / bad response).</summary>
    public string Detail { get; }
    public int Status { get; }
    public double Seconds { get; }
    /// <summary>For a network error, why the network kept the request from the provider, when it did (macOS: <c>.offline</c>).</summary>
    public NetworkFailure? Offline { get; }
    /// <summary>For an HTTP error, how many seconds the provider asked to be left alone for (see <see cref="RetryAfterHeader"/>), when it said.</summary>
    public double? RetryAfter { get; }

    private ApiException(ApiErrorKind kind, string detail = "", int status = 0, double seconds = 0, Exception? inner = null,
                         NetworkFailure? offline = null, double? retryAfter = null)
        : base(null, inner)
    {
        Kind = kind;
        Detail = detail;
        Status = status;
        Seconds = seconds;
        Offline = offline;
        RetryAfter = retryAfter;
    }

    public static ApiException MissingApiKey(string provider) => new(ApiErrorKind.MissingApiKey, provider);
    public static ApiException Http(int status, string message, double? retryAfter = null) =>
        new(ApiErrorKind.Http, message, status, retryAfter: retryAfter);
    public static ApiException Network(string message, Exception? inner = null, NetworkFailure? offline = null) =>
        new(ApiErrorKind.Network, message, inner: inner, offline: offline);
    public static ApiException TimedOut(double seconds) => new(ApiErrorKind.Timeout, seconds: seconds);
    public static ApiException BadResponse(string message) => new(ApiErrorKind.BadResponse, message);
    public static ApiException Cancelled() => new(ApiErrorKind.Cancelled);
    public static ApiException UnsupportedLanguage() => new(ApiErrorKind.UnsupportedLanguage);
    public static ApiException ModelMissing() => new(ApiErrorKind.ModelMissing);
    public static ApiException OnDevice(string message) => new(ApiErrorKind.OnDevice, message);

    /// <summary>What went wrong, without the error's message, for the log: <c>http 429</c>, <c>timeout</c>, <c>offline (NoConnection)</c>.</summary>
    public string LogKind => Kind switch
    {
        ApiErrorKind.Http => $"http {Status}",
        ApiErrorKind.Network when Offline is { } offline => $"offline ({offline})",
        ApiErrorKind.Network => "network",
        ApiErrorKind.Timeout => "timeout",
        ApiErrorKind.BadResponse => "bad response",
        ApiErrorKind.Cancelled => "cancelled",
        ApiErrorKind.MissingApiKey => "no key",
        ApiErrorKind.UnsupportedLanguage => "unsupported language",
        ApiErrorKind.ModelMissing => "model missing",
        _ => "on-device recognition",
    };

    /// <summary>Localised at the moment it's read, so a language switch applies to old errors too.</summary>
    public override string Message => Kind switch
    {
        ApiErrorKind.MissingApiKey => L($"还没有填写 {Detail} 的 API Key", $"No API key set for {Detail}"),
        // What to do comes before the provider's words, which may be cut where there's little room.
        ApiErrorKind.Http when IsModelMissing =>
            L($"服务商已经没有这个模型，或者它改了名。请在设置里换一个模型 ({Status})：",
              $"The provider doesn't have this model any more, or not under this name. Choose another in Settings ({Status}): ") + Detail,
        ApiErrorKind.Http => Status switch
        {
            401 => L("API Key 无效 (401)：", "Invalid API key (401): ") + Detail,
            402 => L("余额不足 (402)：", "Out of credits (402): ") + Detail,
            429 => L("请求过于频繁 (429)：", "Rate limited (429): ") + Detail,
            _ => $"HTTP {Status}: {Detail}",
        },
        ApiErrorKind.Network => L("网络错误：", "Network error: ") + Detail,
        ApiErrorKind.Timeout => L($"请求超时（{(int)Seconds} 秒）", $"Timed out after {(int)Seconds}s"),
        ApiErrorKind.BadResponse => L("返回内容无法解析：", "Unexpected response: ") + Detail,
        ApiErrorKind.UnsupportedLanguage => L("本机识别不支持这种语言。", "On-device recognition doesn't support this language."),
        ApiErrorKind.ModelMissing => L("语音模型还没有下载", "The speech model isn't downloaded yet"),
        ApiErrorKind.OnDevice => L("本机识别失败：", "On-device recognition failed: ") + Detail,
        _ => L("已取消", "Cancelled"),
    };

    /// <summary>Transient failures worth retrying. Auth, billing and malformed requests are not.</summary>
    public bool IsRetryable => Kind switch
    {
        ApiErrorKind.MissingApiKey or ApiErrorKind.Cancelled or ApiErrorKind.UnsupportedLanguage or ApiErrorKind.ModelMissing
            or ApiErrorKind.OnDevice => false,
        ApiErrorKind.Network or ApiErrorKind.Timeout or ApiErrorKind.BadResponse => true,
        _ => Status is 408 or 409 or 425 or 429 or >= 500,
    };

    public bool IsCancelled => Kind == ApiErrorKind.Cancelled;

    /// <summary>
    /// The provider turns every request down this way (no key or a bad one, no credit, no such model or endpoint), not
    /// just this one: a file being transcribed stops at the first such failure rather than sending the rest.
    /// </summary>
    public bool RefusesEveryRequest => Kind is ApiErrorKind.MissingApiKey or ApiErrorKind.UnsupportedLanguage or ApiErrorKind.ModelMissing
                                       || (Kind == ApiErrorKind.Http && Status is 401 or 402 or 403 or 404) || IsModelMissing;

    /// <summary>
    /// The provider doesn't have the model asked for (see <see cref="ModelRetirement.IsMissing"/>): the same request in
    /// another form is turned down the same way.
    /// </summary>
    public bool IsModelMissing => Kind == ApiErrorKind.Http && ModelRetirement.IsMissing(Status, Detail);

    public bool IsTimeout => Kind == ApiErrorKind.Timeout;

    /// <summary>The provider's rate limit: asking again soon is turned down again.</summary>
    public bool IsRateLimit => Kind == ApiErrorKind.Http && Status == 429;

    public static ApiException From(Exception error)
    {
        switch (error)
        {
            case ApiException api:
                return api;
            case OperationCanceledException { InnerException: TimeoutException } unconnected:
                // How SocketsHttpHandler reports that its ConnectTimeout ran out. Nobody cancelled anything: a cancelled
                // request's inner exception, when it has one, is the cancellation's own.
                return Network(L("连接超时", "connection timed out"), unconnected);
            case OperationCanceledException:
                return Cancelled();
            case AggregateException { InnerExceptions.Count: 1 } aggregate:
                return From(aggregate.InnerException!);
            case HttpRequestException http:
                if (FindSocketError(http) == SocketError.TimedOut) return Network(L("连接超时", "connection timed out"), http);
                return Network(http.InnerException?.Message ?? http.Message, http, NetworkFailureOf(http));
            case IOException io:
                return Network(io.Message, io, NetworkFailureOf(io));
            case TimeoutException timeout:
                return Network(L("连接超时", "connection timed out"), timeout);
            default:
                return Network(error.Message, error);
        }
    }

    /// <summary>What a failed connection says about the network; null for a failure it isn't to blame for (a timeout, TLS…).</summary>
    public static NetworkFailure? NetworkFailureOf(Exception error)
    {
        var socket = error is SocketException direct ? direct.SocketErrorCode : FindSocketError(error);
        switch (socket)
        {
            case SocketError.NetworkDown or SocketError.NetworkUnreachable:
                return NetworkFailure.NoConnection;
            case SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData or SocketError.HostUnreachable
                or SocketError.HostDown or SocketError.ConnectionRefused:
                return NetworkFailure.HostUnreachable;
            case SocketError.ConnectionReset or SocketError.ConnectionAborted or SocketError.Shutdown:
                return NetworkFailure.ConnectionLost;
        }
        var reason = error switch
        {
            HttpRequestException http => http.HttpRequestError,
            HttpIOException io => io.HttpRequestError,
            _ => HttpRequestError.Unknown,
        };
        return reason switch
        {
            HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError => NetworkFailure.HostUnreachable,
            HttpRequestError.ResponseEnded => NetworkFailure.ConnectionLost,
            _ => null,
        };
    }

    private static SocketError? FindSocketError(Exception e)
    {
        for (var inner = e.InnerException; inner != null; inner = inner.InnerException)
        {
            if (inner is SocketException socket) return socket.SocketErrorCode;
        }
        return null;
    }

    public bool Equals(ApiException? other) =>
        other is not null && Kind == other.Kind && Detail == other.Detail && Status == other.Status && Seconds.Equals(other.Seconds)
        && Nullable.Equals(RetryAfter, other.RetryAfter);

    public override bool Equals(object? obj) => Equals(obj as ApiException);

    public override int GetHashCode() => HashCode.Combine(Kind, Detail, Status, Seconds);

    public override string ToString() => $"{Kind}({Status}) {Detail}";
}

/// <param name="RetriesTimeouts">
/// False where a second wait as long as the first would cost more than it could win back: the clean-up, whose
/// transcript can go in as spoken instead.
/// </param>
/// <param name="StopsEarly">
/// True for an error after which trying again isn't worth it here: the network is known to be down and something else
/// can take over (see <see cref="OfflineFallback"/>).
/// </param>
/// <param name="LongestWait">
/// The most, in all, that a provider's <c>Retry-After</c> is waited for. One that asks for more gets no more attempts: the
/// backup or the failure comes at once.
/// </param>
/// <param name="WaitsOutLimits">
/// For what nobody is waiting for (a file): a provider that asks to be left alone is waited for as long as
/// <c>LongestWait</c> allows, however many attempts that takes, rather than each counting as one of <c>MaxAttempts</c>. One
/// that doesn't say for how long is asked again after the backoff, which counts as waiting too.
/// </param>
public sealed record RetryPolicy(int MaxAttempts = 4, double BaseDelay = 1.0, bool RetriesTimeouts = true,
                                 Func<ApiException, bool>? StopsEarly = null, double LongestWait = 20, bool WaitsOutLimits = false)
{
    /// <summary>The longest backoff: a limit counted by the minute is over by then, or soon.</summary>
    internal const double LongestBackoff = 30;

    /// <summary><see cref="LongestWait"/> for the clean-up, whose transcript can go in as spoken instead.</summary>
    public const double CleanUpLongestWait = 5;

    /// <summary>1s, 2s, 4s … at most <see cref="LongestBackoff"/>.</summary>
    internal double Backoff(int afterAttempt) => Math.Min(LongestBackoff, BaseDelay * Math.Pow(2, afterAttempt - 1));

    /// <summary>
    /// How long to wait before the next attempt: <paramref name="backoff"/>, or as long as the provider asked for
    /// (<paramref name="retryAfter"/>) when that's more. Null when it asks for more than is waited in all
    /// (<paramref name="longest"/>, of which <paramref name="waited"/> is spent): don't ask again.
    /// </summary>
    public static double? Wait(double backoff, double? retryAfter, double waited, double longest)
    {
        if (retryAfter is not { } asked) return backoff;
        return waited + asked <= longest ? Math.Max(backoff, asked) : null;
    }

    /// <summary>What follows a failed attempt (see <see cref="Next"/>): how long to wait, and the attempts and the waiting used up by then.</summary>
    public readonly record struct Step(double Wait, int Counted, double Waited);

    /// <summary>
    /// What to do after attempt number <paramref name="attempt"/> failed with <paramref name="error"/>,
    /// <paramref name="counted"/> attempts of <see cref="MaxAttempts"/> spent with it and <paramref name="waited"/> seconds of
    /// <see cref="LongestWait"/>. Null: don't ask again. The cases are in testdata/network-cases.json, read by both test suites.
    /// </summary>
    public Step? Next(ApiException error, int attempt, int counted, double waited, double jitter = 1)
    {
        if (!error.IsRetryable || (!RetriesTimeouts && error.IsTimeout) || StopsEarly?.Invoke(error) == true) return null;
        var backoff = Backoff(attempt) * jitter;
        if (WaitsOutLimits && (error.IsRateLimit || error.RetryAfter != null))
        {
            var pause = Math.Max(backoff, error.RetryAfter ?? 0);
            return waited + pause <= LongestWait ? new Step(pause, counted, waited + pause) : null;
        }
        if (counted >= MaxAttempts || Wait(backoff, error.RetryAfter, waited, LongestWait) is not { } wait) return null;
        return new Step(wait, counted + 1, waited + (error.RetryAfter ?? 0));
    }

    public async Task<T> Run<T>(Func<int, CancellationToken, Task<T>> operation,
                                Action<int, ApiException>? onRetry = null,
                                CancellationToken cancellationToken = default)
    {
        int attempt = 1, counted = 1;
        // What the provider's Retry-Afters added up to so far.
        var waited = 0.0;
        while (true)
        {
            try
            {
                return await operation(attempt, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                var apiError = ApiException.From(error);
                // ±20%, so parallel chunks don't retry in lockstep.
                if (cancellationToken.IsCancellationRequested
                    || Next(apiError, attempt, counted, waited, 0.8 + Random.Shared.NextDouble() * 0.4) is not { } next)
                {
                    throw apiError;
                }
                counted = next.Counted;
                waited = next.Waited;
                onRetry?.Invoke(attempt, apiError);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(next.Wait), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw ApiException.Cancelled();
                }
                attempt += 1;
            }
        }
    }
}

public static class Timeouts
{
    /// <summary>
    /// Runs <paramref name="operation"/>, throwing <see cref="ApiErrorKind.Timeout"/> if it doesn't finish within
    /// <paramref name="seconds"/>. Returns as soon as the deadline passes, even if the operation ignores cancellation.
    /// </summary>
    public static async Task<T> WithTimeout<T>(double seconds, Func<CancellationToken, Task<T>> operation,
                                               CancellationToken cancellationToken = default)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var work = operation(linked.Token);
        var deadline = Task.Delay(TimeSpan.FromSeconds(seconds), linked.Token);
        var winner = await Task.WhenAny(work, deadline).ConfigureAwait(false);
        if (winner == work)
        {
            linked.Cancel(); // stops the timer
            return await work.ConfigureAwait(false);
        }
        linked.Cancel();
        _ = work.ContinueWith(t => _ = t.Exception, TaskScheduler.Default); // observe a late failure
        if (cancellationToken.IsCancellationRequested) throw ApiException.Cancelled();
        throw ApiException.TimedOut(seconds);
    }
}
