namespace TypelessCore;

/// <summary>
/// Where History keeps a deleted dictation's folder (its record and its recording) while the delete can still be undone
/// (WO-69). Delete moves the folder in here; Undo moves it back; the files go for good only when the Undo expires, when
/// the app quits, or, after a crash, when it next starts (<see cref="Empty"/>). The same on macOS.
/// </summary>
public sealed class HistoryTrash
{
    /// <summary>The trash folder itself, beside (not inside) the folder of dictations, so loading History never reads it.</summary>
    public string Folder { get; }

    public HistoryTrash(string folder) => Folder = folder;

    /// <summary>Where an item moved here under <paramref name="name"/> is.</summary>
    public string Location(string name) => Path.Combine(Folder, name);

    /// <summary>Whether an item called <paramref name="name"/> is in the trash.</summary>
    public bool Contains(string name) => Directory.Exists(Location(name)) || File.Exists(Location(name));

    /// <summary>
    /// Moves <paramref name="item"/> (a dictation's folder) in under its own name, replacing what an earlier delete of the
    /// same name left. False when there was nothing to move or it couldn't be moved; the item is then where it was.
    /// </summary>
    public bool Put(string item)
    {
        if (!Directory.Exists(item)) return false;
        try
        {
            Directory.CreateDirectory(Folder);
            var target = Location(Path.GetFileName(Path.TrimEndingDirectorySeparator(item)));
            if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
            Directory.Move(item, target);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Moves the item called <paramref name="name"/> back to <paramref name="destination"/>. Should something have made
    /// the destination again meanwhile, what it lacks is moved into it and what it has kept. False when the item is no
    /// longer here or couldn't be moved.
    /// </summary>
    public bool Restore(string name, string destination)
    {
        var source = Location(name);
        if (!Directory.Exists(source)) return false;
        try
        {
            if (Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(destination)) is { Length: > 0 } parent)
            {
                Directory.CreateDirectory(parent);
            }
            if (!Directory.Exists(destination))
            {
                Directory.Move(source, destination);
                return true;
            }
            foreach (var entry in Directory.EnumerateFileSystemEntries(source).ToList())
            {
                var target = Path.Combine(destination, Path.GetFileName(entry));
                if (File.Exists(target) || Directory.Exists(target)) continue;
                if (Directory.Exists(entry)) Directory.Move(entry, target); else File.Move(entry, target);
            }
            try { Directory.Delete(source, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* emptied at the next launch */ }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Deletes the item called <paramref name="name"/> for good: its Undo has expired.</summary>
    public void Purge(string name)
    {
        try
        {
            var path = Location(name);
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            else if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* emptied at the next launch */ }
    }

    /// <summary>Deletes everything in the trash for good: at quit, and at launch for what a crash left.</summary>
    public void Empty()
    {
        if (!Directory.Exists(Folder)) return;
        List<string> entries;
        try { entries = Directory.EnumerateFileSystemEntries(Folder).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        foreach (var entry in entries) Purge(Path.GetFileName(entry));
    }
}
