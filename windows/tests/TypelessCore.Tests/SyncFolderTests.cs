using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>The sync folder (WO-76), against the cases the macOS tests read too.</summary>
public class SyncFolderTests : EnglishUi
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
                                           item["device"]!.GetValue<string>(), platform, item["now"]!.GetValue<long>(),
                                           item["vocabularyLimit"]?.GetValue<int>() ?? VocabularyTransfer.MaxTerms,
                                           modeLimit: item["modeLimit"]?.GetValue<int>() ?? CustomModes.Limit);
            Assert.True((expected["unreadable"]?.GetValue<int>() ?? 0) == unreadable, name);
            var changes = expected["changes"]!;
            Assert.Equal((changes["added"]!.GetValue<int>(), changes["updated"]!.GetValue<int>(), changes["removed"]!.GetValue<int>(),
                          changes["overLimit"]?.GetValue<int>() ?? 0, changes["modesOverLimit"]?.GetValue<int>() ?? 0),
                         (plan.Changes.Added, plan.Changes.Updated, plan.Changes.Removed, plan.Changes.OverLimit, plan.Changes.ModesOverLimit));
            var joined = (expected["joined"]?.AsObject() ?? []).ToDictionary(p => p.Key, p => p.Value!.GetValue<string>());
            Assert.True(joined.Order().SequenceEqual(plan.Joined.Order()), $"{name}: joined");
            var live = new JsonObject();
            foreach (var (collection, items) in plan.Live)
                live[collection] = new JsonArray(items.Select(i => (JsonNode)i.Value.DeepClone()).ToArray());
            Assert.True(JsonNode.DeepEquals(expected["live"], live), $"{name}: live {live.ToJsonString()}");
            var entries = EntriesJson(plan.Entries);
            Assert.True(JsonNode.DeepEquals(expected["entries"], entries), $"{name}: entries {entries.ToJsonString()}");
            var state = EntriesJson(plan.State);
            Assert.True(JsonNode.DeepEquals(expected["state"] ?? expected["entries"], state), $"{name}: state {state.ToJsonString()}");
        }
    }

    [Fact]
    public void StepsMatchSharedCases()
    {
        foreach (var item in Cases()["steps"]!.AsArray())
        {
            var state = Enum.Parse<SyncFolder.FileState>(item!["state"]!.GetValue<string>(), ignoreCase: true);
            var since = item["unreadableFor"] is { } seconds ? TimeSpan.FromSeconds(seconds.GetValue<double>()) : (TimeSpan?)null;
            var step = SyncFolder.StepFor(state, since).ToString();
            Assert.True(string.Equals(step, item["step"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase), $"{item["name"]}: {step}");
        }
    }

    [Fact]
    public void KeysFoldAsInTheSharedCases()
    {
        foreach (var item in Cases()["folds"]!.AsArray())
        {
            var text = item!["text"]!.GetValue<string>();
            var key = SyncFolder.Key("forgotten", SyncFolder.ForgottenValue(text));
            Assert.Equal(item["key"]!.GetValue<string>(), key);
            Assert.Equal(key, KeyFold.Lower(key!));
        }
    }

    /// <summary>A computer that syncs, in <see cref="AWordWithADottedCapitalISettlesOnTwoComputers"/>.</summary>
    private sealed class Computer(string device, string platform, Dictionary<string, List<JsonObject>> values)
    {
        public Dictionary<string, List<JsonObject>> Values { get; private set; } = values;
        private Dictionary<string, Dictionary<string, SyncFolder.Entry>> _state = new();

        public string Text => string.Join("; ", Values.OrderBy(v => v.Key, StringComparer.Ordinal)
                                                      .Select(v => v.Key + ": " + string.Join(", ", v.Value.Select(value => value.ToJsonString()))));

        /// <summary>One sync with the folder's entries: what it changed here, and what the folder holds then.</summary>
        public (SyncFolder.Changes Changes, Dictionary<string, Dictionary<string, SyncFolder.Entry>> Folder) Sync(
            Dictionary<string, Dictionary<string, SyncFolder.Entry>> folder, long now)
        {
            var snapshot = Values.ToDictionary(v => v.Key, v => SyncFolder.Items(v.Key, v.Value));
            var plan = SyncFolder.MakePlan(snapshot, _state, [folder], device, platform, now);
            Values = plan.Live.ToDictionary(l => l.Key, l => l.Value.Select(i => (JsonObject)i.Value.DeepClone()).ToList());
            _state = plan.State;
            return (plan.Changes, plan.Entries);
        }
    }

    [Fact]
    public void AWordWithADottedCapitalISettlesOnTwoComputers()
    {
        var mac = new Computer("mac", "macOS", new()
        {
            ["vocabulary"] = [SyncFolder.VocabularyValue("İstanbul")],
            ["starred"] = [SyncFolder.StarredValue("İstanbul")],
            ["forgotten"] = [SyncFolder.ForgottenValue("İzmir")],
        });
        var windows = new Computer("win", "Windows", new()
        {
            ["vocabulary"] = [SyncFolder.VocabularyValue("İSTANBUL")],
            ["starred"] = [],
            ["forgotten"] = [],
        });
        var folder = mac.Sync(new(), 1000).Folder;
        folder = windows.Sync(folder, 2000).Folder;
        folder = mac.Sync(folder, 3000).Folder;
        folder = windows.Sync(folder, 4000).Folder;
        Assert.Equal(mac.Text, windows.Text);
        Assert.All(mac.Values.Values, held => Assert.Single(held));
        var settled = EntriesJson(folder).ToJsonString();
        var again = mac.Sync(folder, 5000);
        Assert.Equal(new SyncFolder.Changes(0, 0, 0), again.Changes);
        again = windows.Sync(again.Folder, 6000);
        Assert.Equal(new SyncFolder.Changes(0, 0, 0), again.Changes);
        Assert.Equal(settled, EntriesJson(again.Folder).ToJsonString());
        // Removed on one, it goes from the other, star and all.
        windows.Values["vocabulary"] = [];
        folder = windows.Sync(again.Folder, 7000).Folder;
        Assert.Equal(2, mac.Sync(folder, 8000).Changes.Removed);
        Assert.Empty(mac.Values["vocabulary"]);
        Assert.Empty(mac.Values["starred"]);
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
    public void ARunStillReadingTheOldFolderIsDroppedAfterASwitch()
    {
        // WO-82: choose A, a run reads A, choose B while it runs; the run ends and must leave B alone.
        static Dictionary<string, List<SyncFolder.Item>> Vocabulary(params string[] terms) =>
            new() { ["vocabulary"] = SyncFolder.Items("vocabulary", terms.Select(SyncFolder.VocabularyValue)) };
        var empty = new Dictionary<string, Dictionary<string, SyncFolder.Entry>>();
        var synced = SyncFolder.MakePlan(Vocabulary("Alpha", "Beta"), empty, [], "pc", "Windows", 1000);
        var runs = new SyncFolder.Runs();
        string? folder = "A";
        runs.Restart();
        var state = synced.State;
        // The run: "Beta" was removed here since, so what it brings back holds A's tombstone for it.
        var ticket = runs.Begin(folder);
        var fromA = SyncFolder.MakePlan(Vocabulary("Alpha"), state, [synced.Entries], "pc", "Windows", 2000);
        Assert.True(fromA.State["vocabulary"]["beta"].IsDeleted);
        // Meanwhile: B is chosen, and the state starts afresh.
        folder = "B";
        runs.Restart();
        state = empty;
        // The run ends: dropped, nothing saved.
        Assert.False(runs.Accepts(ticket, folder));
        if (runs.Accepts(ticket, folder)) state = fromA.State;
        Assert.Empty(state);
        // B is synced again, and keeps the "Beta" another computer has there.
        var fileB = SyncFolder.MakePlan(Vocabulary("Beta"), empty, [], "mac", "macOS", 500).Entries;
        var intoB = SyncFolder.MakePlan(Vocabulary("Alpha"), state, [fileB], "pc", "Windows", 3000);
        Assert.False(intoB.Entries["vocabulary"]["beta"].IsDeleted);
        Assert.Equal(["alpha", "beta"], intoB.Live["vocabulary"].Select(i => i.Key));
        // Had the old run's state been kept, B would have lost it.
        var wrong = SyncFolder.MakePlan(Vocabulary("Alpha"), fromA.State, [fileB], "pc", "Windows", 3000);
        Assert.True(wrong.Entries["vocabulary"]["beta"].IsDeleted);
        // A run that started after the switch, through B, is applied; stopping syncing drops it too.
        var current = runs.Begin("B");
        Assert.True(runs.Accepts(current, "B"));
        runs.Restart();
        Assert.False(runs.Accepts(current, null));
        Assert.False(runs.Accepts(current, "B"));
    }

    [Fact]
    public void KeptVersionsMatchSharedCases()
    {
        // WO-86: what General › Sync folder lists, newest change first, with the text each value shows.
        var cases = Cases()["kept"]!.AsArray();
        Assert.True(cases.Count >= 2);
        foreach (var item in cases)
        {
            var name = item!["name"]!.GetValue<string>();
            var platform = item["platform"]!.GetValue<string>();
            var listed = new JsonArray();
            foreach (var version in SyncFolder.KeptVersions(Entries(item["entries"]!.AsObject()), platform))
            {
                listed.Add(new JsonObject
                {
                    ["id"] = version.Id,
                    ["name"] = version.Name,
                    ["current"] = version.Current is null ? null : SyncFolder.KeptText(version.Collection, version.Current),
                    ["kept"] = SyncFolder.KeptText(version.Collection, version.Kept),
                    ["device"] = version.Device,
                    ["keptAt"] = version.KeptAt,
                    ["updatedAt"] = version.UpdatedAt,
                });
            }
            Assert.True(JsonNode.DeepEquals(item["expected"], listed), $"{name}: {listed.ToJsonString()}");
        }
    }

    [Fact]
    public void KeptChoicesMatchSharedCases()
    {
        // WO-86: Use this → the kept value wins on every computer at the next sync; Dismiss → replaced is gone there, the
        // value unchanged.
        static JsonObject LiveJson(SyncFolder.Plan plan)
        {
            var live = new JsonObject();
            foreach (var (collection, items) in plan.Live)
                live[collection] = new JsonArray(items.Select(i => (JsonNode)i.Value.DeepClone()).ToArray());
            return live;
        }
        var cases = Cases()["keptChoices"]!.AsArray();
        Assert.True(cases.Count >= 6);
        foreach (var item in cases)
        {
            var name = item!["name"]!.GetValue<string>();
            var platform = item["platform"]!.GetValue<string>();
            var device = item["device"]!.GetValue<string>();
            var now = item["now"]!.GetValue<long>();
            var snapshot = Snapshot(item["snapshot"]!.AsObject());
            var state = Entries(item["state"]!.AsObject());
            var choice = item["choice"]!;
            var id = choice["id"]!.GetValue<string>();
            var version = SyncFolder.KeptVersions(state, platform).Single(v => v.Id == id);
            var dismissals = new Dictionary<string, long>();
            if (choice["kind"]!.GetValue<string>() == "use")
                snapshot = SyncFolder.UseKept(version, snapshot, platform);
            else
                dismissals[id] = choice["updatedAt"]?.GetValue<long>() ?? version.UpdatedAt;
            // The folder holds what this computer last synced, or (WO-92) what another computer has written since.
            var folder = Entries((item["folder"] ?? item["state"])!.AsObject());
            var plan = SyncFolder.MakePlan(snapshot, state, [folder], device, platform, now, dismissals: dismissals);
            var expected = item["expected"]!;
            Assert.True(JsonNode.DeepEquals(expected["live"], LiveJson(plan)), $"{name}: live {LiveJson(plan).ToJsonString()}");
            var entries = EntriesJson(plan.Entries);
            Assert.True(JsonNode.DeepEquals(expected["entries"], entries), $"{name}: entries {entries.ToJsonString()}");
            Assert.True(expected["kept"]!.GetValue<int>() == SyncFolder.KeptVersions(plan.State, platform).Count, $"{name}: kept here");
            // Another computer's next sync.
            var other = item["other"]!;
            var otherPlatform = other["platform"]!.GetValue<string>();
            var otherPlan = SyncFolder.MakePlan(Snapshot(other["snapshot"]!.AsObject()), Entries(other["state"]!.AsObject()), [plan.Entries],
                                                other["device"]!.GetValue<string>(), otherPlatform, other["now"]!.GetValue<long>());
            Assert.True(JsonNode.DeepEquals(other["expected"]!["live"], LiveJson(otherPlan)), $"{name}: other's live {LiveJson(otherPlan).ToJsonString()}");
            Assert.True(other["expected"]!["kept"]!.GetValue<int>() == SyncFolder.KeptVersions(otherPlan.State, otherPlatform).Count, $"{name}: kept there");
            // The value the chosen version settled on is the same in both files.
            Assert.True(JsonNode.DeepEquals(SyncFolder.Json(plan.Entries[version.Collection][version.Key])["value"],
                                            SyncFolder.Json(otherPlan.Entries[version.Collection][version.Key])["value"]), $"{name}: same value");
        }
    }

    [Fact]
    public void AtMostFiftyKeptVersionsAreListedTheRestCounted()
    {
        var snippets = new Dictionary<string, SyncFolder.Entry>();
        for (var i = 0; i < 62; i++)
        {
            var trigger = $"s{i:D2}";
            snippets[trigger] = new SyncFolder.Entry(SyncFolder.SnippetValue(trigger, "new"), 1000 + i, "mac", 0,
                                                     new JsonObject { ["device"] = "win", ["updatedAt"] = 500, ["value"] = SyncFolder.SnippetValue(trigger, "old") });
        }
        var versions = SyncFolder.KeptVersions(new Dictionary<string, Dictionary<string, SyncFolder.Entry>> { ["snippets"] = snippets }, "Windows");
        Assert.Equal(62, versions.Count);
        var (listed, more) = SyncFolder.ListedKept(versions);
        Assert.Equal(SyncFolder.KeptListLimit, listed.Count);
        Assert.Equal(12, more);
        // Newest first.
        Assert.Equal("s61", listed[0].Key);
        Assert.Equal("s12", listed[^1].Key);
    }

    [Fact]
    public void DeviceNamesAreKeptInTheFileAndReadBack()
    {
        var extra = new JsonObject { ["future"] = 1 };
        var named = SyncFolder.NamingDevice(extra, "win-1", "  Office-PC \n");
        named = SyncFolder.NamingDevice(named, "mac-1", "Ada’s MacBook Pro");
        named = SyncFolder.NamingDevice(named, "mac-1", "Ada’s MacBook Air");
        named = SyncFolder.NamingDevice(named, "pc-2", "   ");
        Assert.Equal(1, named["future"]!.GetValue<int>());
        Assert.Null(extra[SyncFolder.DevicesField]);
        var text = SyncFolder.Encode(new SyncFolder.SyncFile([], named));
        var names = SyncFolder.DeviceNames(SyncFolder.Read(text).File!.Extra);
        Assert.Equal(new Dictionary<string, string> { ["win-1"] = "Office-PC", ["mac-1"] = "Ada’s MacBook Air" }, names);
        Assert.Equal(SyncFolder.DeviceNameLimit, SyncFolder.DeviceNames(SyncFolder.NamingDevice([], "x", new string('a', 100)))["x"].Length);
        Assert.Empty(SyncFolder.DeviceNames(new JsonObject { ["devices"] = "nope" }));
    }

    [Fact]
    public void CanonicalTextIsTheSameOnBothPlatforms()
    {
        var value = new JsonObject { ["b"] = new JsonArray(1, true, null), ["a"] = "x\"y\\z\u0001é" };
        Assert.Equal("{\"a\":\"x\\\"y\\\\z\\u0001é\",\"b\":[1,true,null]}", SyncFolder.Canonical(value));
    }

    /// <summary>An app's profile with everything set. A new field left out here, or in KnownFields, fails the test below.</summary>
    private static readonly AppProfile Full = new()
    {
        Id = "1", App = "mail.exe", Name = "Mail", Instructions = "Short.", Strength = PolishStrength.Light, PressEnter = true,
        Language = "de", Layout = TextLayout.Email, ModeId = "mode-1",
    };

    private static Dictionary<string, List<SyncFolder.Item>> Profile(AppProfile profile, string platform = "Windows") =>
        new() { ["profiles"] = SyncFolder.Items("profiles", [SyncFolder.ProfileValue(profile, platform)]) };

    [Fact]
    public void AProfileComesBackWhole()
    {
        foreach (var property in typeof(AppProfile).GetProperties().Where(p => p.CanWrite))
            Assert.True(property.GetValue(Full) is not null, $"{property.Name} is set above");
        foreach (var platform in new[] { "macOS", "Windows" })
        {
            var known = SyncFolder.KnownFields("profiles", platform);
            Assert.All(SyncFolder.ProfileValue(Full, platform), field => Assert.Contains(field.Key, known));
            var snapshot = Profile(Full, platform);
            var plan = SyncFolder.MakePlan(snapshot, new Dictionary<string, Dictionary<string, SyncFolder.Entry>>(), [], "win", platform, 1000);
            Assert.True(SyncFolder.SameSnapshot(plan.Live, snapshot));
            Assert.Equal(Full, SyncFolder.Profile(plan.Live["profiles"][0].Value, platform, "1"));
        }
    }

    /// <summary>Until 3.23.0 a sync took an app's mode off its profile here, and kept it in the state.</summary>
    [Fact]
    public void AModeThatASyncTookComesBack()
    {
        var none = new Dictionary<string, Dictionary<string, SyncFolder.Entry>>();
        var lost = Profile(Full with { ModeId = null });
        var state = SyncFolder.MakePlan(Profile(Full), none, [], "win", "Windows", 1000).State;
        Assert.True(SyncFolder.SameSnapshot(SyncFolder.RestoringModes(lost, state), Profile(Full)));
        var other = Profile(Full with { ModeId = "mode-2" });
        Assert.True(SyncFolder.SameSnapshot(SyncFolder.RestoringModes(other, state), other));
        Assert.True(SyncFolder.SameSnapshot(SyncFolder.RestoringModes(lost, none), lost));
        // Taken off by the speaker afterwards, it's a change like any other.
        var off = SyncFolder.MakePlan(lost, state, [state], "win", "Windows", 2000);
        Assert.True(SyncFolder.SameSnapshot(off.Live, lost));
    }

    // MARK: Modes (WO-199)

    /// <summary>A mode with everything set. A new field left out here, or in KnownFields, fails the test below.</summary>
    private static readonly CustomMode FullMode = new("MODE-1", "Email reply", "Turn it into an email.", IsOn: false, Context: ModeContext.Selection,
        Model: "small-1", ModelProvider: "openrouter", Examples: new ExampleList([new ModeExample("tell sam yes", "Hi Sam,\n\nYes.")]), Starter: "email");

    private static readonly Dictionary<string, Dictionary<string, SyncFolder.Entry>> Nothing = [];

    [Fact]
    public void AModeComesBackWhole()
    {
        var none = new CustomMode("", "", "");
        foreach (var property in typeof(CustomMode).GetProperties().Where(p => p.CanWrite))
            Assert.False(Equals(property.GetValue(FullMode), property.GetValue(none)), $"{property.Name} is set above");
        var value = SyncFolder.ModeValue(FullMode);
        var known = SyncFolder.KnownFields("modes", "Windows");
        Assert.All(value, field => Assert.Contains(field.Key, known));
        Assert.Equal(typeof(CustomMode).GetProperties().Count(p => p.CanWrite), value.Count);
        var snapshot = SyncFolder.ModeItems([FullMode]);
        var there = SyncFolder.MakePlan(snapshot, Nothing, [], "mac", "macOS", 1000);
        Assert.True(SyncFolder.SameSnapshot(there.Live, snapshot));
        var here = SyncFolder.MakePlan(SyncFolder.ModeItems([]), Nothing, [there.Entries], "win", "Windows", 2000);
        Assert.Equal([FullMode], SyncFolder.ModesFrom(here.Live["modes"]));
        Assert.Equal(1, here.Changes.Added);
    }

    [Fact]
    public void ModeSlotsMatchSharedCases()
    {
        foreach (var item in Cases()["modeSlots"]!.AsArray())
        {
            static Dictionary<int, string> Slots(JsonNode? node) => node!.AsObject().ToDictionary(p => int.Parse(p.Key), p => p.Value!.GetValue<string>());
            var joined = (item!["joined"]?.AsObject() ?? []).ToDictionary(p => p.Key, p => p.Value!.GetValue<string>());
            var (slots, cleared) = SyncFolder.ModeSlots(Slots(item["slots"]), item["modes"]!.AsArray().Select(m => m!.GetValue<string>()).ToList(), joined);
            var name = item["name"]!.GetValue<string>();
            Assert.True(slots.OrderBy(s => s.Key).SequenceEqual(Slots(item["expected"]!["slots"]).OrderBy(s => s.Key)), name);
            Assert.True(cleared.SequenceEqual(item["expected"]!["cleared"]!.AsArray().Select(c => c!.GetValue<int>())), name);
        }
    }

    [Fact]
    public void ModeTextsMatchSharedCases()
    {
        foreach (var item in Cases()["modeTexts"]!.AsArray())
        {
            var version = new SyncFolder.KeptVersion("modes", "A-1", "Email reply", item!["current"] as JsonObject, item["kept"]!.AsObject(), "mac", 1, 2);
            var (here, kept) = SyncFolder.KeptTexts(version);
            Assert.Equal((item["name"]!.GetValue<string>(), item["expected"]!["here"]?.GetValue<string>(), item["expected"]!["kept"]!.GetValue<string>()),
                         (item["name"]!.GetValue<string>(), here, kept));
        }
    }

    [Fact]
    public void AKeptModeComesBackUnderItsNameWhileThereIsRoom()
    {
        var kept = SyncFolder.ModeValue(FullMode with { Id = "OTHER" });
        var version = new SyncFolder.KeptVersion("modes", "MODE-1", "Email reply", null, kept, "mac", 1, 2);
        var modes = Enumerable.Range(1, 5).Select(i => new CustomMode($"M-{i}", i == 1 ? "email reply" : $"Mode {i}", "Do it.")).ToList();
        var used = SyncFolder.UseKept(version, SyncFolder.ModeItems(modes), "Windows");
        Assert.True(SyncFolder.HasRoom(version, SyncFolder.ModeItems(modes)));
        // Its own ID, whichever mode's version it was, and a name nobody has: Settings would drop a second "Email reply".
        Assert.Equal(("MODE-1", "Email reply 2"), SyncFolder.ModesFrom(used["modes"]).Select(m => (m.Id, m.Name)).Last());
        modes.Add(new CustomMode("M-6", "Mode 6", "Do it."));
        Assert.False(SyncFolder.HasRoom(version, SyncFolder.ModeItems(modes)));
        Assert.True(SyncFolder.HasRoom(version with { Key = "M-6" }, SyncFolder.ModeItems(modes)));
        Assert.True(SyncFolder.HasRoom(version with { Collection = "snippets" }, SyncFolder.ModeItems(modes)));
    }

    /// <summary>
    /// Three computers that add, edit, move, switch and delete modes and sync in any order end with the same modes in the same
    /// order, each name once, and nothing left to do.
    /// </summary>
    [Fact]
    public void ComputersThatSyncInAnyOrderEndTheSame()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var random = new Random(seed);
            var file = Nothing;
            var states = new[] { Nothing, Nothing, Nothing };
            var modes = new List<CustomMode>[] { [], [], [] };
            long now = 1000;
            var made = 0;
            void Sync(int device)
            {
                var plan = SyncFolder.MakePlan(SyncFolder.ModeItems(modes[device]), states[device], [file], $"d{device}", "Windows", now += random.Next(3));
                var live = SyncFolder.ModesFrom(plan.Live["modes"]);
                Assert.Equal(plan.Live["modes"].Count, live.Count);
                Assert.True(live.Count <= CustomModes.Limit);
                (file, states[device], modes[device]) = (plan.Entries, plan.State, live);
            }
            for (var step = 0; step < 40; step++)
            {
                var device = random.Next(3);
                var mine = modes[device];
                now += random.Next(3);
                switch (random.Next(6))
                {
                    case 0 when made < 6:
                        // From a small set of examples, so some are made twice.
                        var name = $"Mode {random.Next(3)}";
                        if (CustomModes.Validate(name, "Do it.", mine) is null) mine.Add(new CustomMode($"{random.Next(1000):D3}-{made++}", name, $"Do {random.Next(2)}."));
                        break;
                    case 1 when mine.Count > 0:
                        var index = random.Next(mine.Count);
                        mine[index] = mine[index] with { Instruction = $"Do {random.Next(4)}.", IsOn = random.Next(2) == 0 };
                        break;
                    case 2 when mine.Count > 1:
                        modes[device] = ModeList.Moved(mine[0].Id, 1, mine);
                        break;
                    case 3 when mine.Count > 0 && random.Next(3) == 0:
                        mine.RemoveAt(random.Next(mine.Count));
                        break;
                    default:
                        Sync(device);
                        break;
                }
            }
            for (var round = 0; round < 4; round++)
                for (var device = 0; device < 3; device++) Sync(device);
            Assert.True(modes[0].SequenceEqual(modes[1]) && modes[1].SequenceEqual(modes[2]), $"seed {seed}");
            Assert.Equal(modes[0].Count, modes[0].Select(m => m.Name.ToLowerInvariant()).Distinct().Count());
            var settled = file;
            Sync(random.Next(3));
            Assert.True(SyncFolder.SameEntries(settled, file), $"seed {seed} settles");
        }
    }

    [Fact]
    public void NoSecretGoesIn()
    {
        // Only the snapshot goes in, and a snapshot has no place for a key: a value with one is just another field.
        Assert.DoesNotContain("apiKey", SyncFolder.Collections);
        Assert.Null(SyncFolder.Key("settings", SyncFolder.SettingValue("apiKeys", "sk-123")));
    }
}
