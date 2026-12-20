using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// WO-79: History's deletes wait in a stack, each with its own deadline, so a second delete (or a held Delete key) never
/// makes an earlier one final. The same cases on macOS.
/// </summary>
public class PendingDeletesTests
{
    /// <summary>testdata/pending-delete-cases.json, shared with the macOS tests.</summary>
    private static JsonNode Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "pending-delete-cases.json")))!;

    private static List<string> Strings(JsonNode? node) => node!.AsArray().Select(n => (string)n!).ToList();

    private static readonly DateTimeOffset Start = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SharedCases()
    {
        var file = Cases();
        var lifetime = TimeSpan.FromSeconds((double)file["lifetime"]!);
        var cases = file["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var stack = new PendingDeletes<string>(lifetime);
            var number = 0;
            foreach (var step in item["steps"]!.AsArray())
            {
                number++;
                var where = $"{name}, step {number}";
                if (step!["delete"] is { } deleted)
                {
                    stack.Push("record " + (string)deleted!, (string)deleted!, Start.AddSeconds((double)step["at"]!));
                }
                else if (step.AsObject().ContainsKey("undo"))
                {
                    var expected = (string?)step["undo"];
                    var entry = stack.PopNewest();
                    Assert.True(entry?.Id == expected, $"{where}: undid {entry?.Id ?? "nothing"}");
                    if (entry is not null) Assert.Equal("record " + entry.Id, entry.Item);
                }
                else if (step["expire"] is { } at)
                {
                    var purged = stack.Expire(Start.AddSeconds((double)at!)).Select(e => e.Id).ToList();
                    Assert.True(Strings(step["purged"]).SequenceEqual(purged), $"{where}: purged {string.Join(", ", purged)}");
                }
                else if (step["quit"] is { } quit)
                {
                    var all = stack.RemoveAll().Select(e => e.Id).ToList();
                    Assert.True(Strings(quit).SequenceEqual(all), $"{where}: quit {string.Join(", ", all)}");
                }
                else
                {
                    Assert.Fail($"{where}: unknown step");
                }
                if (step["pending"] is { } pending)
                {
                    var ids = stack.Entries.Select(e => e.Id).ToList();
                    Assert.True(Strings(pending).SequenceEqual(ids), $"{where}: pending {string.Join(", ", ids)}");
                    Assert.Equal(ids.Count, stack.Count);
                    Assert.Equal(ids.LastOrDefault(), stack.Newest?.Id);
                }
            }
        }
    }

    [Fact]
    public void NextDeadlineIsTheEarliest()
    {
        var stack = new PendingDeletes<string>(TimeSpan.FromSeconds(8));
        Assert.Null(stack.NextDeadline);
        stack.Push("a", "a", Start);
        stack.Push("b", "b", Start.AddSeconds(3));
        Assert.Equal(Start.AddSeconds(8), stack.NextDeadline);
        stack.Expire(Start.AddSeconds(8));
        Assert.Equal(Start.AddSeconds(11), stack.NextDeadline);
    }

    private static string TemporaryFolder()
    {
        var path = Path.Combine(Path.GetTempPath(), "pendingdeletes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static string Dictation(string sessions, string id, byte[] audio)
    {
        var folder = Path.Combine(sessions, id);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "session.json"), $"{{\"id\":\"{id}\"}}");
        File.WriteAllBytes(Path.Combine(folder, "audio.wav"), audio);
        return folder;
    }

    /// <summary>History's delete and Undo as the store does them: into the trash and onto the stack, back newest first.</summary>
    [Fact]
    public void TwoDeletesTwoUndosBothComeBackWithTheirAudio()
    {
        var root = TemporaryFolder();
        try
        {
            var sessions = Path.Combine(root, "Sessions");
            var trash = new HistoryTrash(Path.Combine(root, "Trash"));
            var stack = new PendingDeletes<string>(TimeSpan.FromSeconds(8));
            var a = Dictation(sessions, "a", [1, 2, 3]);
            var b = Dictation(sessions, "b", [4, 5, 6]);
            Assert.True(trash.Put(a));
            stack.Push(a, "a", Start);
            Assert.True(trash.Put(b));
            stack.Push(b, "b", Start.AddSeconds(0.3));
            Assert.Empty(stack.Expire(Start.AddSeconds(0.3)));

            var first = stack.PopNewest()!;
            Assert.Equal("b", first.Id);
            Assert.True(trash.Restore(first.Id, first.Item));
            var second = stack.PopNewest()!;
            Assert.Equal("a", second.Id);
            Assert.True(trash.Restore(second.Id, second.Item));

            Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(a, "audio.wav")));
            Assert.Equal([4, 5, 6], File.ReadAllBytes(Path.Combine(b, "audio.wav")));
            Assert.Equal("{\"id\":\"a\"}", File.ReadAllText(Path.Combine(a, "session.json")));
            Assert.Equal("{\"id\":\"b\"}", File.ReadAllText(Path.Combine(b, "session.json")));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void TheFirstsExpiryDoesntPurgeTheSecond()
    {
        var root = TemporaryFolder();
        try
        {
            var sessions = Path.Combine(root, "Sessions");
            var trash = new HistoryTrash(Path.Combine(root, "Trash"));
            var stack = new PendingDeletes<string>(TimeSpan.FromSeconds(8));
            var a = Dictation(sessions, "a", [1, 2, 3]);
            var b = Dictation(sessions, "b", [4, 5, 6]);
            Assert.True(trash.Put(a));
            stack.Push(a, "a", Start);
            Assert.True(trash.Put(b));
            stack.Push(b, "b", Start.AddSeconds(2));

            foreach (var entry in stack.Expire(Start.AddSeconds(8))) trash.Purge(entry.Id);
            Assert.False(trash.Contains("a"));
            Assert.True(trash.Contains("b"));

            var undone = stack.PopNewest()!;
            Assert.Equal("b", undone.Id);
            Assert.True(trash.Restore(undone.Id, undone.Item));
            Assert.Equal([4, 5, 6], File.ReadAllBytes(Path.Combine(b, "audio.wav")));
            Assert.False(Directory.Exists(a));

            // Both expire: both purged.
            var c = Dictation(sessions, "c", [7]);
            var d = Dictation(sessions, "d", [8]);
            Assert.True(trash.Put(c));
            stack.Push(c, "c", Start.AddSeconds(20));
            Assert.True(trash.Put(d));
            stack.Push(d, "d", Start.AddSeconds(21));
            foreach (var entry in stack.Expire(Start.AddSeconds(40))) trash.Purge(entry.Id);
            Assert.False(trash.Contains("c"));
            Assert.False(trash.Contains("d"));
            Assert.Equal(0, stack.Count);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
    /// <summary>
    /// WO-78: one page's stack across its lists (Vocabulary &amp; Style's three feet). A foot's Undo takes the newest of its
    /// own list; ⌘Z / Ctrl+Z (no filter) the newest of the page; each keeps its deadline.
    /// </summary>
    [Fact]
    public void ANewestPerListAndOneForThePage()
    {
        var stack = new PendingDeletes<string>(UndoableRemovals.Lifetime);
        stack.Push("vocabulary", "a", Start);
        stack.Push("snippets", "b", Start.AddSeconds(1));
        stack.Push("vocabulary", "c", Start.AddSeconds(2));
        Assert.Equal("c", stack.PopNewest(list => list == "vocabulary")!.Id);
        Assert.Equal(["a", "b"], stack.Entries.Select(e => e.Id));
        Assert.Null(stack.PopNewest(list => list == "learned"));
        Assert.Equal("b", stack.PopNewest()!.Id);
        Assert.Equal(Start + UndoableRemovals.Lifetime, stack.NextDeadline);
        Assert.Equal("a", stack.PopNewest(list => list == "vocabulary")!.Id);
        Assert.Equal(0, stack.Count);
    }

    /// <summary>WO-78: every page's Undo lasts the same: the foot, History (its stack's lifetime) and Providers.</summary>
    [Fact]
    public void OneUndoLifetime()
    {
        Assert.Equal(TimeSpan.FromSeconds(10), UndoableRemovals.Lifetime);
        Assert.Equal(UndoableRemovals.Lifetime, PendingRemovals.UndoWindow);
    }
}
