namespace TypelessCore;

/// <summary>Whose window had the clipboard open when our text was asked for (see <see cref="PasteReads.Classify"/>).</summary>
public enum ClipboardReader
{
    /// <summary>The app in front, the one Ctrl+V goes to (or another process of its program).</summary>
    Target,
    /// <summary>Another program: a clipboard manager, a chat app that watches the clipboard…</summary>
    Other,
    /// <summary>No telling: the clipboard was opened without a window.</summary>
    Unknown,
}

/// <summary>
/// What the reads of a text offered for one paste say about whether Ctrl+V landed. A delayed-rendering entry asks for
/// its text only once: whoever reads it first gets it rendered, and every later read goes by unseen. So a clipboard
/// monitor that reads each new entry at once used to hide the paste itself: the text went in, and the capsule still said
/// "Copied". (macOS has no such reads: nothing there is told of a new clipboard entry, apps can only ask now and then.)
/// <list type="bullet">
/// <item>Before Ctrl+V, a read by another program isn't served. The entry stays on offer, so the paste is still seen; the
/// entry is marked as not for monitors in the first place.</item>
/// <item>A read by the app in front, or by no telling whom, is served as ever: a remote desktop may be sending the
/// clipboard over just then, for the Ctrl+V to come. The paste can't be seen after that, and is
/// <see cref="Unseen"/>.</item>
/// <item>After Ctrl+V every read is served, whoever it is, so that no paste is ever refused.</item>
/// </list>
/// Not thread-safe: the clipboard's messages and the paste are the UI thread's.
/// </summary>
public sealed class PasteReads
{
    private readonly HashSet<uint> _monitors = new();

    /// <summary>Ctrl+V is about to go out.</summary>
    public bool Armed { get; set; }

    /// <summary>The text was read in response to Ctrl+V.</summary>
    public bool Landed { get; private set; }

    /// <summary>The text was given to a read that doesn't say so, and a later one, the paste's, can't be seen.</summary>
    public bool Unseen { get; private set; }

    /// <summary>A read before Ctrl+V was turned away.</summary>
    public bool TurnedAway => _monitors.Count > 0;

    /// <summary>Whether a read by <paramref name="process"/> gets the text.</summary>
    public bool Serves(ClipboardReader reader, uint process)
    {
        if (Armed || reader != ClipboardReader.Other) return true;
        _monitors.Add(process);
        return false;
    }

    /// <summary>That read got it.</summary>
    public void Served(ClipboardReader reader, uint process)
    {
        // A monitor turned away before, trying again, says nothing about the paste.
        if (Armed && !(reader == ClipboardReader.Other && _monitors.Contains(process))) Landed = true;
        else Unseen = true;
    }

    /// <summary>
    /// Who reads: process <paramref name="reader"/> (0: unknown) of program <paramref name="readerPath"/>, while
    /// <paramref name="target"/> of <paramref name="targetPath"/> is in front. Programs in the same folder, or in one under
    /// the other, count as one: remote desktops and virtual machines often leave the clipboard to a helper process.
    /// </summary>
    public static ClipboardReader Classify(uint reader, string? readerPath, uint target, string? targetPath)
    {
        if (reader == 0 || target == 0) return ClipboardReader.Unknown;
        if (reader == target) return ClipboardReader.Target;
        if (Folder(readerPath) is not { } readerFolder || Folder(targetPath) is not { } targetFolder) return ClipboardReader.Unknown;
        return readerFolder.StartsWith(targetFolder, StringComparison.OrdinalIgnoreCase)
               || targetFolder.StartsWith(readerFolder, StringComparison.OrdinalIgnoreCase)
            ? ClipboardReader.Target : ClipboardReader.Other;
    }

    /// <summary>The folder of a Windows path, with its last backslash (the tests run on Linux too).</summary>
    private static string? Folder(string? path)
    {
        var end = path?.LastIndexOf('\\') ?? -1;
        return end < 0 ? null : path![..(end + 1)];
    }
}
