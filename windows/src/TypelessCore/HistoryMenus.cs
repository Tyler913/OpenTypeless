namespace TypelessCore;

/// <summary>One item of History's More menu (⋯), by its id: whether it's enabled, and a submenu's items (WO-163).</summary>
public sealed record HistoryMenuItem(HistoryMenus.Id Id, bool Enabled = true)
{
    /// <summary>A submenu's items, in order (Export ›); empty for any other item.</summary>
    public IReadOnlyList<HistoryMenuItem> Children { get; init; } = [];
}

/// <summary>
/// What History's More menu (⋯) holds for an entry, and in what order (WO-163), decided here so both apps' pages render
/// the same list. As macOS', checked by <c>testdata/history-menu-cases.json</c>.
/// </summary>
public static class HistoryMenus
{
    /// <summary>An item of the menu. The pages give each its title and action.</summary>
    public enum Id
    {
        /// <summary>Clean up again › (a dictation).</summary>
        CleanUpAgain,
        /// <summary>Translate into › (a dictation).</summary>
        TranslateInto,
        /// <summary>As a mode › (while one of the speaker's modes is on).</summary>
        AsMode,
        /// <summary>Export › (its items in <see cref="HistoryMenuItem.Children"/>).</summary>
        Export,
        /// <summary>"Re-transcribe this file to get timed exports", dimmed: a file transcribed before its chunks' times were kept.</summary>
        TimedNote,
        /// <summary>Subtitles (SRT)…</summary>
        SubtitlesSrt,
        /// <summary>Subtitles (VTT)…</summary>
        SubtitlesVtt,
        /// <summary>Text with timestamps…</summary>
        TimestampedText,
        /// <summary>Markdown with timestamps…</summary>
        TimestampedMarkdown,
        /// <summary>Recording (WAV)…: the old "Save recording…", its name kept as the item's accessibility label.</summary>
        SaveRecording,
        /// <summary>Show recording in Finder / File Explorer.</summary>
        ShowRecording,
        /// <summary>A divider between sections.</summary>
        Divider,
    }

    /// <summary>
    /// The More menu, in sections with a divider between: the actions (a dictation's Clean up again › and Translate into ›,
    /// and As a mode › while <paramref name="modesOn"/>), then Export › (a file's timed exports, dimmed with
    /// <see cref="Id.TimedNote"/> at their top when it kept no times, then the recording), then Show recording.
    /// <paramref name="hasTranscript"/>: the entry finished with a transcript (<c>RedoMenu.AppliesTo</c> or
    /// <c>AppliesAsMode</c>). A file's timed exports show while it has times, or (dimmed) while its recording is there to
    /// transcribe again. Never an empty menu or submenu: empty when there's nothing.
    /// </summary>
    public static List<HistoryMenuItem> More(bool isFile, bool hasTranscript, bool modesOn, bool hasTimes, bool hasAudio)
    {
        var sections = new List<List<HistoryMenuItem>>();
        var actions = new List<HistoryMenuItem>();
        if (hasTranscript)
        {
            if (!isFile) actions.AddRange([new(Id.CleanUpAgain), new(Id.TranslateInto)]);
            if (modesOn) actions.Add(new(Id.AsMode));
        }
        if (actions.Count > 0) sections.Add(actions);
        var exports = new List<HistoryMenuItem>();
        if (isFile && hasTranscript && (hasTimes || hasAudio))
        {
            if (!hasTimes) exports.Add(new(Id.TimedNote, Enabled: false));
            foreach (var id in new[] { Id.SubtitlesSrt, Id.SubtitlesVtt, Id.TimestampedText, Id.TimestampedMarkdown })
            {
                exports.Add(new(id, Enabled: hasTimes));
            }
        }
        if (hasAudio)
        {
            if (exports.Count > 0) exports.Add(new(Id.Divider));
            exports.Add(new(Id.SaveRecording));
        }
        if (exports.Count > 0) sections.Add([new(Id.Export) { Children = exports }]);
        if (hasAudio) sections.Add([new(Id.ShowRecording)]);
        var items = new List<HistoryMenuItem>();
        for (var i = 0; i < sections.Count; i++)
        {
            if (i > 0) items.Add(new(Id.Divider));
            items.AddRange(sections[i]);
        }
        return items;
    }

    /// <summary>An id as the shared cases and macOS write it: "subtitlesSrt".</summary>
    public static string Name(Id id)
    {
        var name = id.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary>
    /// The menu as the shared cases write it: each id in order, a submenu's as "export/id", " (dimmed)" after one that's off.
    /// </summary>
    public static List<string> Outline(IReadOnlyList<HistoryMenuItem> items)
    {
        var lines = new List<string>();
        foreach (var item in items)
        {
            lines.Add(Name(item.Id) + (item.Enabled ? "" : " (dimmed)"));
            foreach (var child in item.Children) lines.Add(Name(item.Id) + "/" + Name(child.Id) + (child.Enabled ? "" : " (dimmed)"));
        }
        return lines;
    }
}
