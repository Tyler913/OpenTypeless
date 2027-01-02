using Microsoft.UI.Dispatching;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// The Scratchpad's notes on disk (<c>scratchpad.json</c> next to the settings, see <see cref="Scratchpad"/>). Typing is
/// saved a second after it stops, everything else at once; the file is written off the UI thread, in order
/// (<see cref="AppDataWrites"/>). UI-thread only, like the history store.
/// </summary>
public sealed class ScratchpadStore
{
    private static ScratchpadStore? _shared;
    public static ScratchpadStore Shared => _shared ??= new ScratchpadStore(Path.Combine(AppPaths.Support, "scratchpad.json"));

    /// <summary>The notes changed (an edit, a new or deleted note, a dictation added to today's note).</summary>
    public event Action? Changed;

    public Scratchpad Notes { get; }
    /// <summary>Null for the snapshots' sample notes, which are never saved.</summary>
    private readonly string? _path;
    private DispatcherQueueTimer? _saveTimer;

    public ScratchpadStore(string? path, Scratchpad? notes = null)
    {
        _path = path;
        Notes = notes ?? (path != null ? Scratchpad.Load(path) : new Scratchpad());
    }

    /// <summary>A few notes for the UI snapshots (the user's own words, so not translated; the same on macOS).</summary>
    public static ScratchpadStore Sample()
    {
        var now = DateTimeOffset.UtcNow;
        var notes = new Scratchpad();
        var first = notes.Add(now.AddDays(-3));
        notes.SetText("Launch review on Thursday\n- Check the demo setup\n- Draft the release notes", first.Id, now.AddDays(-2));
        var second = notes.Add(now.AddHours(-1));
        notes.SetText("Call Sam back about the contract.", second.Id, now.AddHours(-1));
        notes.Capture("Send the weekly update to the team and mention the new launch date.", Today, now.AddMinutes(-10));
        return new ScratchpadStore(null, notes);
    }

    /// <summary>What the picture of the search types (WO-185).</summary>
    public const string SampleQuery = "launch";

    /// <summary>
    /// Twelve notes in every day group for the picture of the search (WO-185; the same on macOS): <see cref="SampleQuery"/>
    /// is in a title, at a title's end, on a second line and on a third one.
    /// </summary>
    public static ScratchpadStore SampleToSearch()
    {
        var now = DateTimeOffset.Now;
        var midnight = new DateTimeOffset(now.Date);
        (DateTimeOffset Modified, string Text)[] texts =
        [
            (now.AddMinutes(-1), "Send the weekly update to the team and mention the new launch date."),
            (now.AddMinutes(-2), "Call Sam back about the contract."),
            (midnight.AddHours(-6), "Questions for the design review\n- Which colors in dark mode?\n- Do we keep the old icon for the launch?"),
            (midnight.AddHours(-9), "Groceries\nMilk, eggs, coffee"),
            (midnight.AddHours(-12), "Ideas for the offsite\nA walk along the river, then lunch"),
            (midnight.AddDays(-2), "Launch review on Thursday\n- Check the demo setup\n- Draft the release notes"),
            (midnight.AddDays(-3), "Books to read\nThe one Anna talked about"),
            (midnight.AddDays(-4), "Flight on Monday\nLeaves at 9:40, window seat"),
            (midnight.AddDays(-5), "Feedback from Anna\nShe likes the new guide.\nWould move the launch to spring."),
            (midnight.AddDays(-12), "Standup\nWaiting for the new laptops"),
            (midnight.AddDays(-20), "Press list\nAsk Tom who writes about launches in Berlin"),
            (midnight.AddDays(-40), "Gift ideas\nA good pen"),
        ];
        return new ScratchpadStore(null, new Scratchpad(texts.Select((item, i) =>
            new ScratchpadNote { Id = "sample" + i, Text = item.Text, Created = item.Modified, Modified = item.Modified })));
    }

    /// <summary>The local date, as <see cref="Scratchpad.Capture"/> keys a day's note.</summary>
    private static string Today => UsageLedger.Key(DateOnly.FromDateTime(DateTime.Now));

    public string Add()
    {
        var id = Notes.Add().Id;
        ScheduleSave();
        Changed?.Invoke();
        return id;
    }

    public void SetText(string text, string id)
    {
        if (Notes.Note(id) is not { } note || note.Text == text) return;
        Notes.SetText(text, id);
        ScheduleSave();
        Changed?.Invoke();
    }

    public void Delete(string id)
    {
        Notes.Delete(id);
        Save();
        Changed?.Invoke();
    }

    public void Restore(string id)
    {
        Notes.Restore(id);
        Save();
        Changed?.Invoke();
    }

    /// <summary>Drops the notes left empty, but <paramref name="id"/>'s.</summary>
    public void RemoveBlank(string? id)
    {
        if (!Notes.Entries.Any(note => note.IsBlank && note.Id != id)) return;
        Notes.RemoveBlank(id);
        Changed?.Invoke();
    }

    /// <summary>A dictation that had nowhere to go, added to today's note (see <see cref="Scratchpad.Capture"/>) and saved at once.</summary>
    public void Capture(string text)
    {
        Notes.Capture(text, Today);
        Save();
        Changed?.Invoke();
    }

    private void ScheduleSave()
    {
        if (_saveTimer == null)
        {
            if (DispatcherQueue.GetForCurrentThread() is not { } dispatcher)
            {
                Save();
                return;
            }
            _saveTimer = dispatcher.CreateTimer();
            _saveTimer.Interval = TimeSpan.FromSeconds(1);
            _saveTimer.IsRepeating = false;
            _saveTimer.Tick += (_, _) => Save();
        }
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>Writes what's there now, in the background; also on quit (which then waits for it), for the last keystrokes.</summary>
    public void Save()
    {
        _saveTimer?.Stop();
        if (_path == null) return;
        if (Notes.IsUnreadable)
        {
            // Not readable at launch: read now, or what was added since would be gone when the app quits.
            if (!Notes.JoinSaved(_path)) return;
            Changed?.Invoke();
        }
        AppDataWrites.Queue.Enqueue(_path, System.Text.Encoding.UTF8.GetBytes(Notes.ToJson()));
    }

    /// <summary>Writes an edit still waiting for its save, if there is one: Windows is ending the session.</summary>
    public static void SavePending()
    {
        if (_shared is { _saveTimer.IsRunning: true } store) store.Save();
    }
}
