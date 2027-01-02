using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// Failed dictations sent again by themselves: which, when and how often, the same on both platforms
/// (testdata/auto-retry-cases.json).
/// </summary>
public class AutoRetryTests
{
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "auto-retry-cases.json")))!.AsObject();

    private static DateTimeOffset? Time(JsonNode? node) =>
        node is null ? null : DateTimeOffset.UnixEpoch.AddSeconds((double)node);

    private static AutoRetry.Mark? Mark(JsonNode? node) => node is null ? null : new AutoRetry.Mark
    {
        Cause = (string)node["cause"]!,
        FailedAt = Time(node["failedAt"])!.Value,
        NotBefore = Time(node["notBefore"]),
        Tries = (int)node["tries"]!,
    };

    /// <summary>The error a case names, as in offline-fallback-cases.json.</summary>
    private static ApiException Error(JsonNode node)
    {
        var name = (string)node["kind"]!;
        if (Enum.TryParse<NetworkFailure>(name, ignoreCase: true, out var failure)) return ApiException.Network(name, offline: failure);
        if (name.StartsWith("http", StringComparison.Ordinal)) return ApiException.Http(int.Parse(name[4..]), "", (double?)node["retryAfter"]);
        return name switch
        {
            "network" => ApiException.Network("TLS"),
            "timeout" => ApiException.TimedOut(30),
            "badResponse" => ApiException.BadResponse(""),
            "cancelled" => ApiException.Cancelled(),
            "missingKey" => ApiException.MissingApiKey("OpenRouter"),
            _ => throw new ArgumentException("unknown error " + name),
        };
    }

    [Fact]
    public void Marks()
    {
        var cases = Cases();
        Assert.Equal(cases["gaps"]!.AsArray().Select(n => (double)n!), AutoRetry.Gaps.Select(g => g.TotalSeconds));
        var now = DateTimeOffset.UnixEpoch.AddSeconds(1000);
        foreach (var item in cases["mark"]!.AsArray())
        {
            var errors = item!["errors"]!.AsArray().Select(n => Error(n!)).ToList();
            var expected = item["expected"] is not { } mark ? null : new AutoRetry.Mark
            {
                Cause = (string)mark["cause"]!,
                FailedAt = now,
                NotBefore = mark["notBefore"] is { } seconds ? now.AddSeconds((double)seconds) : null,
                Tries = (int)mark["tries"]!,
            };
            Assert.True(expected == AutoRetry.MarkFor(errors, Mark(item["before"]), now, gained: (bool?)item["gained"] ?? false), (string)item["name"]!);
        }
    }

    [Fact]
    public void Next()
    {
        var cases = Cases();
        var now = Time(cases["now"])!.Value;
        foreach (var item in cases["next"]!.AsArray())
        {
            var entries = item!["entries"]!.AsArray().Select(n => new AutoRetry.Entry(Time(n!["date"])!.Value, Mark(n)!, (bool?)n["isFile"] ?? false)).ToList();
            var conditions = new AutoRetry.Conditions((bool)item["networkDown"]!, Time(item["networkBackAt"])!.Value, Time(item["freeSince"]),
                                                      (bool)item["overLimit"]!);
            var outcome = item["expected"]!;
            AutoRetry.Decision expected = outcome["run"] is { } index ? new AutoRetry.Decision.Run((int)index)
                : outcome["wait"] is { } until ? new AutoRetry.Decision.Wait(Time(until)!.Value)
                : new AutoRetry.Decision.Nothing();
            Assert.True(expected == AutoRetry.Next(entries, now, conditions), (string)item["name"]!);
        }
    }

    /// <summary>What's stored reads back, and an entry from a later version that says more, or less, is still read and left alone.</summary>
    [Fact]
    public void StoredMark()
    {
        var mark = new AutoRetry.Mark { Cause = "busy", FailedAt = DateTimeOffset.UnixEpoch, NotBefore = DateTimeOffset.UnixEpoch.AddSeconds(60), Tries = 2 };
        Assert.Equal(mark, JsonSerializer.Deserialize<AutoRetry.Mark>(JsonSerializer.Serialize(mark)));
        var sparse = JsonSerializer.Deserialize<AutoRetry.Mark>("""{"cause":"later","more":1}""")!;
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var decision = AutoRetry.Next([new AutoRetry.Entry(now, sparse)], now,
                                      new AutoRetry.Conditions(false, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, false));
        Assert.IsType<AutoRetry.Decision.Nothing>(decision);
    }
}
