using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Where a mode of the speaker's own runs (WO-170), by <c>testdata/mode-apps-cases.json</c>, shared with macOS.</summary>
public class ModeAppsTests
{
    private static JsonNode CaseFile([CallerFilePath] string source = "") => JsonNode.Parse(File.ReadAllText(
        Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "mode-apps-cases.json")))!;

    [Fact]
    public void Cases()
    {
        var file = CaseFile();
        var modes = file["modes"]!.AsArray().Select(m => new CustomMode((string)m!["id"]!, (string)m["name"]!, (string)m["instruction"]!, (bool)m["isOn"]!)).ToList();
        var cases = file["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        Assert.Equal(6, ModeApps.ShownLimit);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var id = (string)item["mode"]!;
            var profiles = AppProfile.ListFromJson(item["profiles"]);
            var apps = ModeApps.Apps(id, profiles);
            Assert.True(Names(item["apps"]!).SequenceEqual(apps.Select(a => a.Name)), name);
            var (shown, more) = ModeApps.Shown(apps, ModeApps.ShownLimit);
            Assert.True(Names(item["shown"]!).SequenceEqual(shown.Select(a => a.Name)), name);
            Assert.True((int)item["more"]! == more, name);
            var candidates = item["candidates"]!.AsArray()
                .Select(c => new ModeApps.Candidate((string)c!["id"]!, (string)c["name"]!, (string?)c["now"]));
            Assert.True(candidates.SequenceEqual(ModeApps.Candidates(id, profiles, modes)), name);

            var add = (string)item["add"]!["profile"]!;
            var added = ModeApps.Adding(id, add, profiles);
            Assert.True((bool)item["add"]!["changes"]! == added is not null, name);
            if (added is not null) Assert.Equal(profiles.First(p => p.Id == add) with { ModeId = id }, added);
            var remove = (string)item["remove"]!["profile"]!;
            var removed = ModeApps.Removing(id, remove, profiles);
            Assert.True((bool)item["remove"]!["changes"]! == removed is not null, name);
            if (removed is not null) Assert.Equal(profiles.First(p => p.Id == remove) with { ModeId = null }, removed);
        }
    }

    private static IEnumerable<string> Names(JsonNode names) => names.AsArray().Select(n => (string)n!);
}
