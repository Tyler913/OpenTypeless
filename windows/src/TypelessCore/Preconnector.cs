using System.Net.Http;

namespace TypelessCore;

public sealed partial class ApiClient
{
    /// <summary>
    /// Opens a connection to the provider ahead of the first real request, so that request doesn't wait for DNS, TCP and
    /// TLS. A HEAD request for the base URL, with no key: any answer, even an error status, leaves a warm connection in the
    /// shared pool. Never throws: returns whether there was one.
    /// </summary>
    public async Task<bool> Preconnect(CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        // Long enough to find out that the connection in the pool is dead (see NewHandler), so the real request gets another.
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            // HTTP/2 like the requests it warms up for, so they find the connection it leaves open.
            using var request = NewRequest(HttpMethod.Head, Endpoint.BaseUrl);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch
        {
            // Only a head start: the real request connects by itself.
            return false;
        }
    }
}

/// <summary>
/// Warms the connections a dictation is about to use: called when the key goes down (and every so often while
/// recording), so the first speech-to-text and clean-up requests don't pay for setting up a connection. Each host is
/// warmed once however many routes use it, and not again within <c>minimumInterval</c> seconds, unless that failed or the
/// connections may be gone (see <see cref="Forget"/>).
/// </summary>
public sealed class Preconnector
{
    private readonly double _minimumInterval;
    private readonly Func<double> _clock;
    private readonly Dictionary<string, double> _warmedAt = new();
    private readonly object _lock = new();

    public Preconnector(double minimumInterval = 20, Func<double>? clock = null)
    {
        _minimumInterval = minimumInterval;
        _clock = clock ?? (() => Environment.TickCount64 / 1000.0);
    }

    /// <summary>Starts a <see cref="ApiClient.Preconnect"/> for each host not warmed recently; returns them (for tests).</summary>
    public List<Task> Warm(IEnumerable<ApiClient?> clients)
    {
        var started = new List<Task>();
        var now = _clock();
        foreach (var client in clients)
        {
            if (client == null) continue;
            var host = client.Endpoint.BaseUrl.GetLeftPart(UriPartial.Authority);
            lock (_lock)
            {
                if (_warmedAt.TryGetValue(host, out var at) && now - at < _minimumInterval) continue;
                _warmedAt[host] = now;
            }
            started.Add(WarmOne(client, host, now));
        }
        return started;
    }

    private async Task WarmOne(ApiClient client, string host, double now)
    {
        if (await client.Preconnect().ConfigureAwait(false)) return;
        // No connection came of it, so the next key down tries again.
        lock (_lock)
        {
            if (_warmedAt.TryGetValue(host, out var at) && at.Equals(now)) _warmedAt.Remove(host);
        }
    }

    /// <summary>
    /// The network changed or the PC woke: the connections opened so far may be gone, so the next dictation warms every host
    /// again.
    /// </summary>
    public void Forget()
    {
        lock (_lock) _warmedAt.Clear();
    }
}
