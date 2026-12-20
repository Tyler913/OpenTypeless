using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>The sync folder (WO-76), against the cases the macOS tests read too.</summary>
public class SyncFolderTests
{
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "sync-cases.json")))!.AsObject();

    private static string FileText(JsonObject collections)
    {
        var top = (JsonObject)collections.DeepClone();
        top["format"] = SyncFolder.Format;
        top["version"] = SyncFolder.Version;
        return top.ToJsonString();
    }

    private static Dictionary<string, Dictionary<string, SyncFolder.Entry>> Entries(JsonObject collections) =>
        SyncFolder.Read(FileText(collections)).File!.Entries;

    private static Dictionary<string, List<SyncFolder.Item>> Snapshot(JsonObject snapshot) =>
        snapshot.ToDictionary(c => c.Key, c => SyncFolder.Items(c.Key, c.Value!.AsArray().Select(v => v!.AsObject())));

    private static JsonObject EntriesJson(Dictionary<string, Dictionary<string, SyncFolder.Entry>> entries)
    {
        var result = new JsonObject();
        foreach (var (collection, keys) in entries)
        {
            if (keys.Count == 0) continue;
            var obj = new JsonObject();
            foreach (var (key, entry) in keys) obj[key] = SyncFolder.Json(entry);
            result[collection] = obj;
        }
        return result;
    }

    [Fact]
    public void MergesMatchSharedCases()
    {
        var cases = Cases()["cases"]!.AsArray();
        Assert.True(cases.Count >= 15);
        foreach (var item in cases)
        {
            var name = item!["name"]!.GetValue<string>();
            var platform = item["platform"]!.GetValue<string>();
            var remotes = new List<IReadOnlyDictionary<string, Dictionary<string, SyncFolder.Entry>>>();
            var unreadable = 0;
            foreach (var remote in item["remotes"]!.AsArray())
            {
                var text = remote is JsonObject obj ? FileText(obj) : remote!.GetValue<string>();
                var (file, error) = SyncFolder.Read(text);
                if (file is null) { unreadable++; Assert.NotNull(error); continue; }
                remotes.Add(file.Entries);
            }
            var expected = item["expected"]!;
            var plan = SyncFolder.MakePlan(Snapshot(item["snapshot"]!.AsObject()), Entries(item["state"]!.AsObject()), remotes,
                                           item["device"]!.GetValue<string>(), platform, item["now"]!.GetValue<long>());
            Assert.True((expected["unreadable"]?.GetValue<int>() ?? 0) == unreadable, name);
            var changes = expected["changes"]!;
            Assert.Equal((changes["added"]!.GetValue<int>(), changes["updated"]!.GetValue<int>(), changes["removed"]!.GetValue<int>()),
                         (plan.Changes.Added, plan.Changes.Updated, plan.Changes.Removed));
            var live = new JsonObject();
            foreach (var (collection, items) in plan.Live)
                live[collection] = new JsonArray(items.Select(i => (JsonNode)i.Value.DeepClone()).ToArray());
            Assert.True(JsonNode.DeepEquals(expected["live"], live), $"{name}: live {live.ToJsonString()}");
            var entries = EntriesJson(plan.Entries);
            Assert.True(JsonNode.DeepEquals(expected["entries"], entries), $"{name}: entries {entries.ToJsonString()}");
        }
    }

    [Fact]
    public void NamesMatchSharedCases()
    {
        foreach (var item in Cases()["names"]!.AsArray())
        {
            var name = item!["name"]!.GetValue<string>();
            var kind = SyncFolder.KindOfFileNamed(name).ToString();
            Assert.True(string.Equals(kind, item["kind"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase), $"{name}: {kind}");
        }
    }

    [Fact]
    public void ReadsMatchSharedCases()
    {
        foreach (var item in Cases()["reads"]!.AsArray())
        {
            var name = item!["name"]!.GetValue<string>();
            var (file, error) = SyncFolder.Read(item["text"]!.GetValue<string>());
            var expectedError = item["error"]?.GetValue<string>();
            Assert.True(expectedError == error?.ToString().ToLowerInvariant(), $"{name}: {error}");
            if (file is null) continue;
            var entries = file.Entries.Values.SelectMany(c => c.Values).ToList();
            Assert.True(item["entries"]!.GetValue<int>() == entries.Count, name);
            if (item["maxUpdatedAt"] is { } max) Assert.Equal(max.GetValue<long>(), entries.Max(e => e.UpdatedAt));
        }
    }

    [Fact]
    public void HoldsMatchSharedCases()
    {
        foreach (var item in Cases()["holds"]!.AsArray())
        {
            var hold = new SyncFolder.DeletionHold();
            foreach (var step in item!["steps"]!.AsArray())
            {
                var until = hold.Update(step!["deletions"]!.AsArray().Select(d => d!.GetValue<string>()), step["now"]!.GetValue<double>(), 10);
                Assert.True(step["holdUntil"]?.GetValue<double>() == until, $"{item["name"]}: {until}");
            }
        }
    }

    [Fact]
    public void AFileWrittenOnOnePlatformReadsTheSameOnTheOther()
    {
        // macOS writes, Windows reads: the merged result is the union, and the file round-trips with its unknown fields.
        var macSnapshot = new Dictionary<string, List<SyncFolder.Item>>
        {
            ["vocabulary"] = SyncFolder.Items("vocabulary", [SyncFolder.VocabularyValue("Claude"), SyncFolder.VocabularyValue("TypeList -> Typeless")]),
            ["snippets"] = SyncFolder.Items("snippets", [SyncFolder.SnippetValue("sig", "Best, Ada")]),
            ["profiles"] = SyncFolder.Items("profiles", [SyncFolder.ProfileValue(new AppProfile { App = "com.tinyspeck.slackmacgap", Name = "Slack", Instructions = "Casual." }, "macOS")]),
        };
        var mac = SyncFolder.MakePlan(macSnapshot, new Dictionary<string, Dictionary<string, SyncFolder.Entry>>(), [], "mac", "macOS", 1000);
        var extra = new JsonObject { ["future"] = new JsonObject { ["x"] = 1 } };
        var text = SyncFolder.Encode(new SyncFolder.SyncFile(mac.Entries, extra));
        var read = SyncFolder.Read(text).File!;
        Assert.True(SyncFolder.SameEntries(mac.Entries, read.Entries));
        Assert.True(JsonNode.DeepEquals(extra, read.Extra));

        var winSnapshot = new Dictionary<string, List<SyncFolder.Item>>
        {
            ["vocabulary"] = SyncFolder.Items("vocabulary", [SyncFolder.VocabularyValue("GitHub")]),
            ["snippets"] = SyncFolder.Items("snippets", []),
            ["profiles"] = SyncFolder.Items("profiles", [SyncFolder.ProfileValue(new AppProfile { App = "slack.exe", Name = "Slack" }, "Windows")]),
        };
        var win = SyncFolder.MakePlan(winSnapshot, new Dictionary<string, Dictionary<string, SyncFolder.Entry>>(), [read.Entries], "win", "Windows", 2000);
        // Its own first, then what's new, oldest first.
        Assert.Equal(["github", "claude", "typelist → typeless"], win.Live["vocabulary"].Select(i => i.Key));
        Assert.Single(win.Live["snippets"]);
        var profile = SyncFolder.Profile(win.Live["profiles"][0].Value, "Windows", "ID")!;
        Assert.Equal(("slack.exe", "Slack", "ID"), (profile.App, profile.Name, profile.Id));
        // Windows joined: the folder's profile won, Windows' own kept beside it; both apps are in the file.
        Assert.Equal("Casual.", profile.Instructions);
        var slack = win.Entries["profiles"]["slack"];
        Assert.Equal("slack.exe", slack.Value!["windowsApp"]!.GetValue<string>());
        Assert.Equal("com.tinyspeck.slackmacgap", slack.Value!["macApp"]!.GetValue<string>());
        Assert.Equal("slack.exe", slack.Replaced!["value"]!["windowsApp"]!.GetValue<string>());
        // And the Mac reads it back the same: its profile has the Mac's app.
        var back = SyncFolder.MakePlan(macSnapshot, mac.Entries, [SyncFolder.Read(SyncFolder.Encode(new SyncFolder.SyncFile(win.Entries, new JsonObject()))).File!.Entries],
                                       "mac", "macOS", 3000);
        Assert.Equal(new SyncFolder.Changes(1, 0, 0), back.Changes);
        Assert.Equal("com.tinyspeck.slackmacgap", SyncFolder.Profile(back.Live["profiles"][0].Value, "macOS", "M")!.App);
        // Nothing left to do: syncing again changes nothing.
        var again = SyncFolder.MakePlan(Live(back), back.Entries, [back.Entries], "mac", "macOS", 4000);
        Assert.True(again.Changes.IsEmpty);
        Assert.True(SyncFolder.SameEntries(back.Entries, again.Entries));
    }

    private static Dictionary<string, List<SyncFolder.Item>> Live(SyncFolder.Plan plan) => plan.Live;

    [Fact]
    public void CanonicalTextIsTheSameOnBothPlatforms()
    {
        var value = new JsonObject { ["b"] = new JsonArray(1, true, null), ["a"] = "x\"y\\z\u0001é" };
        Assert.Equal("{\"a\":\"x\\\"y\\\\z\\u0001é\",\"b\":[1,true,null]}", SyncFolder.Canonical(value));
    }

    [Fact]
    public void NoSecretGoesIn()
    {
        // Only the snapshot goes in, and a snapshot has no place for a key: a value with one is just another field.
        Assert.DoesNotContain("apiKey", SyncFolder.Collections);
        Assert.Null(SyncFolder.Key("settings", SyncFolder.SettingValue("apiKeys", "sk-123")));
    }
}
