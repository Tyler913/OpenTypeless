using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// The copies of the settings the app keeps by itself: when, and which go (testdata/settings-backup-cases.json, shared with
/// the macOS tests), and the files themselves.
/// </summary>
public class SettingsBackupTests
{
    private static JsonArray Cases(string section, [CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata",
                                                     "settings-backup-cases.json")))![section]!.AsArray();

    [Fact]
    public void StampsAsTheSharedCasesSay()
    {
        foreach (var item in Cases("stamps"))
        {
            var (name, stamp) = ((string)item!["name"]!, (string?)item["stamp"]);
            Assert.True(SettingsBackup.Stamp(name) == stamp, name);
            if (stamp != null) Assert.Equal(name, SettingsBackup.Name(stamp));
        }
    }

    [Fact]
    public void DueAsTheSharedCasesSay()
    {
        foreach (var item in Cases("due"))
        {
            var names = item!["copies"]!.AsArray().Select(made => SettingsBackup.Name((string)made!)).ToList();
            var (what, now) = ((string)item["name"]!, (string)item["now"]!);
            Assert.True(SettingsBackup.IsDue(names, now, (bool?)item["beforeUpdate"] ?? false) == (bool)item["due"]!, what);
            var last = (string?)item["last"] is { } stamp ? SettingsBackup.Name(stamp) : null;
            Assert.True(SettingsBackup.Last(names, now) == last, what);
        }
    }

    [Fact]
    public void EntriesAndWorthAsTheSharedCasesSay()
    {
        foreach (var item in Cases("entries"))
        {
            Assert.True(SettingsBackup.Entries(item!["settings"]!.AsObject()) == (int)item["entries"]!, (string)item["name"]!);
        }
        foreach (var item in Cases("worth"))
        {
            var worth = SettingsBackup.IsWorthIt((int)item!["entries"]!, item["others"]!.AsArray().Select(other => (int?)other));
            Assert.True(worth == (bool)item["worth"]!, (string)item["name"]!);
        }
    }

    [Fact]
    public void DroppedAsTheSharedCasesSay()
    {
        foreach (var item in Cases("dropped"))
        {
            var copies = item!["copies"]!.AsArray()
                .Select(copy => new SettingsBackup.Kept(SettingsBackup.Name((string)copy![0]!), (int?)copy[1])).ToList();
            var expected = item["dropped"]!.AsArray().Select(stamp => SettingsBackup.Name((string)stamp!)).ToList();
            Assert.True(expected.SequenceEqual(SettingsBackup.Dropped(copies, (string)item["now"]!)), (string)item["name"]!);
        }
    }

    // MARK: The files

    private static string Settings(IEnumerable<string> words, bool sounds = true) => SettingsTransfer.Export(new Dictionary<string, JsonNode?>
    {
        ["vocabulary"] = string.Join(", ", words), ["playSounds"] = sounds, ["apiKeys"] = new JsonObject { ["openai"] = "sk-secret" },
    }, "Windows", "4.13.0", DateTimeOffset.UnixEpoch);

    private static void InFolder(Action<string> test)
    {
        var root = Path.Combine(Path.GetTempPath(), "SettingsBackup-" + Guid.NewGuid().ToString("N"));
        try { test(Path.Combine(root, "backups")); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    private static List<string> Names(string folder) =>
        Directory.GetFiles(folder).Select(path => Path.GetFileName(path)).OrderBy(name => name, StringComparer.Ordinal).ToList();

    [Fact]
    public void ACopyADayWhenSomethingChangedAndBeforeAnUpdate() => InFolder(folder =>
    {
        SettingsBackup.Result Copy(string now, string[] words, bool beforeUpdate = false) =>
            SettingsBackup.Copy(folder, now, beforeUpdate, () => Settings(words)).Result;
        Assert.Equal(SettingsBackup.Result.Copied, Copy("2027-01-01-090000", ["Ada"]));
        Assert.Equal(SettingsBackup.Result.NotDue, Copy("2027-01-01-100000", ["Ada", "Bo"]));
        Assert.Equal(SettingsBackup.Result.Unchanged, Copy("2027-01-01-110000", ["Ada"], beforeUpdate: true));
        Assert.Equal(SettingsBackup.Result.Copied, Copy("2027-01-01-120000", ["Ada", "Bo"], beforeUpdate: true));
        Assert.Equal(SettingsBackup.Result.Unchanged, Copy("2027-01-02-090000", ["Ada", "Bo"]));
        Assert.Equal(SettingsBackup.Result.Copied, Copy("2027-01-03-090000", ["Ada", "Bo", "Cy"]));
        string[] expected = ["settings-2027-01-01-090000.json", "settings-2027-01-01-120000.json", "settings-2027-01-03-090000.json"];
        Assert.Equal(expected, Names(folder));

        // What Import reads: everything that was set, and no key.
        var text = File.ReadAllText(Path.Combine(folder, "settings-2027-01-03-090000.json"));
        var plan = SettingsTransfer.Read(text, "Windows")!;
        Assert.Equal("Ada, Bo, Cy", (string?)plan.Values["vocabulary"]);
        Assert.True((bool)plan.Values["playSounds"]);
        Assert.Equal(2, plan.Values.Count);
        Assert.Empty(plan.Skipped);
        Assert.DoesNotContain("sk-secret", text, StringComparison.Ordinal);
    });

    [Fact]
    public void SettingsThatWereLostDontPushOutTheGoodCopy() => InFolder(folder =>
    {
        SettingsBackup.Copy(folder, "2027-01-01-090000", false, () => Settings(Enumerable.Range(1, 40).Select(i => $"word{i}")));
        // Nothing but the defaults, however often a switch changes.
        Assert.Equal(SettingsBackup.Result.Nothing, SettingsBackup.Copy(folder, "2027-01-02-090000", false, () => Settings([], sounds: false)).Result);
        // Stand-ins aren't given at all.
        Assert.Equal(SettingsBackup.Result.Nothing, SettingsBackup.Copy(folder, "2027-01-02-100000", true, () => null).Result);
        // The user starts over, and changes something each day for two weeks.
        for (var day = 3; day <= 16; day++)
        {
            var words = Enumerable.Range(1, day).Select(i => $"new{i}").ToList();
            SettingsBackup.Copy(folder, $"2027-01-{day:00}-090000", false, () => Settings(words));
        }
        var names = Names(folder);
        Assert.Equal(SettingsBackup.Limit, names.Count);
        Assert.Equal("settings-2027-01-01-090000.json", names[0]);
        Assert.Equal("settings-2027-01-16-090000.json", names[^1]);
    });

    [Fact]
    public void OtherFilesStayAndADamagedCopyIsNoReasonToStop() => InFolder(folder =>
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "mine");
        File.WriteAllText(Path.Combine(folder, "settings-2026-12-01-090000.json"), "{");
        for (var day = 1; day <= 9; day++)
        {
            var words = Enumerable.Range(0, day + 1).Select(i => $"w{i}").ToList();
            var (result, name) = SettingsBackup.Copy(folder, $"2027-01-{day:00}-090000", false, () => Settings(words));
            Assert.Equal(SettingsBackup.Result.Copied, result);
            Assert.Equal($"settings-2027-01-{day:00}-090000.json", name);
        }
        var names = Names(folder);
        Assert.Equal(SettingsBackup.Limit + 1, names.Count);
        Assert.Contains("notes.txt", names);
        Assert.DoesNotContain("settings-2026-12-01-090000.json", names);
        // A folder that can't be made: thrown, for the log.
        Assert.ThrowsAny<IOException>(() =>
        {
            SettingsBackup.Copy(Path.Combine(folder, "notes.txt", "backups"), "2027-01-01-090000", false, () => Settings(["Ada"]));
        });
    });
}
