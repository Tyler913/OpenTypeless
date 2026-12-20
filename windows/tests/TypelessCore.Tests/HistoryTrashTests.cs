namespace TypelessCore.Tests;

/// <summary>
/// History's delete with Undo (WO-69): the dictation's folder waits in the trash, Undo brings back its record and its
/// recording, and an Undo that expires (or a quit, or the next launch) deletes the files. The same cases on macOS.
/// </summary>
public class HistoryTrashTests
{
    private static string TemporaryFolder()
    {
        var path = Path.Combine(Path.GetTempPath(), "historytrash-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>A dictation's folder as History writes it: its record and its recording.</summary>
    private static string Dictation(string sessions, string id)
    {
        var folder = Path.Combine(sessions, id);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "session.json"), $"{{\"id\":\"{id}\"}}");
        File.WriteAllBytes(Path.Combine(folder, "audio.wav"), [1, 2, 3, 4]);
        return folder;
    }

    [Fact]
    public void DeleteThenUndoRestoresTheRecordAndItsAudio()
    {
        var root = TemporaryFolder();
        try
        {
            var sessions = Path.Combine(root, "Sessions");
            var folder = Dictation(sessions, "20261220-101500-AB12");
            var trash = new HistoryTrash(Path.Combine(root, "Trash"));
            Assert.True(trash.Put(folder));
            Assert.False(Directory.Exists(folder));
            Assert.True(trash.Contains("20261220-101500-AB12"));
            Assert.True(File.Exists(Path.Combine(trash.Location("20261220-101500-AB12"), "audio.wav")));

            Assert.True(trash.Restore("20261220-101500-AB12", folder));
            Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(Path.Combine(folder, "audio.wav")));
            Assert.Equal("{\"id\":\"20261220-101500-AB12\"}", File.ReadAllText(Path.Combine(folder, "session.json")));
            Assert.False(trash.Contains("20261220-101500-AB12"));
            // Nothing left to bring back a second time.
            Assert.False(trash.Restore("20261220-101500-AB12", folder));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void AnExpiredDeleteRemovesTheFiles()
    {
        var root = TemporaryFolder();
        try
        {
            var sessions = Path.Combine(root, "Sessions");
            var folder = Dictation(sessions, "a");
            var trash = new HistoryTrash(Path.Combine(root, "Trash"));
            Assert.True(trash.Put(folder));
            trash.Purge("a");
            Assert.False(trash.Contains("a"));
            Assert.False(Directory.Exists(folder));
            Assert.False(trash.Restore("a", folder));
            Assert.False(Directory.Exists(folder));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void QuitOrLaunchEmptiesTheTrashAndLeavesHistoryAlone()
    {
        var root = TemporaryFolder();
        try
        {
            var sessions = Path.Combine(root, "Sessions");
            var trash = new HistoryTrash(Path.Combine(root, "Trash"));
            Assert.True(trash.Put(Dictation(sessions, "a")));
            Assert.True(trash.Put(Dictation(sessions, "b")));
            var kept = Dictation(sessions, "c");
            trash.Empty();
            Assert.Empty(Directory.EnumerateFileSystemEntries(trash.Folder));
            Assert.True(File.Exists(Path.Combine(kept, "audio.wav")));
            // A trash that was never made is nothing to empty.
            new HistoryTrash(Path.Combine(root, "None")).Empty();
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void NothingToMoveIsRefusedAndALaterDeleteOfTheSameNameReplacesTheEarlier()
    {
        var root = TemporaryFolder();
        try
        {
            var sessions = Path.Combine(root, "Sessions");
            var trash = new HistoryTrash(Path.Combine(root, "Trash"));
            Assert.False(trash.Put(Path.Combine(sessions, "missing")));
            var folder = Dictation(sessions, "a");
            Assert.True(trash.Put(folder));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "session.json"), "second");
            Assert.True(trash.Put(folder));
            Assert.Equal("second", File.ReadAllText(Path.Combine(trash.Location("a"), "session.json")));
            Assert.False(File.Exists(Path.Combine(trash.Location("a"), "audio.wav")));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void UndoIntoAFolderMadeAgainKeepsWhatItHasAndAddsWhatItLacks()
    {
        var root = TemporaryFolder();
        try
        {
            var sessions = Path.Combine(root, "Sessions");
            var folder = Dictation(sessions, "a");
            var trash = new HistoryTrash(Path.Combine(root, "Trash"));
            Assert.True(trash.Put(folder));
            // A late save of the record made the folder again.
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "session.json"), "newer");
            Assert.True(trash.Restore("a", folder));
            Assert.Equal("newer", File.ReadAllText(Path.Combine(folder, "session.json")));
            Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(Path.Combine(folder, "audio.wav")));
            Assert.False(trash.Contains("a"));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
