using Microsoft.UI.Dispatching;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// Keeps the vocabulary (with its pairs), snippets, learned terms, app settings and clean-up preferences the same on every
/// PC and Mac that points at one folder (WO-76): General › Settings file › Sync folder. Off until a folder is picked.
/// <see cref="SyncFolder"/> does the merge; this reads and writes the folder. It syncs at launch, 2 s after a change here,
/// when the file in the folder changes (<see cref="FileSystemWatcher"/>) and every 5 minutes. A removal waits for its Undo
/// to run out first (WO-78). The file is written whole to a temporary file, flushed and moved into place
/// (<see cref="SafeFile"/>), and never written over while it can't be read (OneDrive or Dropbox may still be bringing it
/// down); after <see cref="SyncFolder.UnreadableGrace"/> it's moved aside, kept, and written again. What the folder held
/// merged with this PC's own entries (kept in <c>sync-state.json</c>) is the new state, so a file that went missing or was
/// damaged is rebuilt from any computer.
/// </summary>
public sealed class FolderSync
{
    public static FolderSync Shared { get; } = new();

    public enum StatusKind { Off, Syncing, Synced, Unreadable, Newer, Failed }

    /// <summary>How the last sync went.</summary>
    public StatusKind Kind { get; private set; } = StatusKind.Off;
    public DateTimeOffset? SyncedAt { get; private set; }
    /// <summary>What the last sync that changed something here changed, when that was within the hour.</summary>
    public SyncFolder.Changes? RecentChanges { get; private set; }
    public string? Failure { get; private set; }
    /// <summary>Raised on the UI thread when the status changes.</summary>
    public event Action? StatusChanged;

    private readonly AppSettings _settings = AppSettings.Shared;
    private DispatcherQueue? _dispatcher;
    private DispatcherQueueTimer? _debounce;
    private DispatcherQueueTimer? _poll;
    private FileSystemWatcher? _watcher;
    private SyncFolder.DeletionHold _hold = new();
    private DateTimeOffset? _unreadableSince;
    private bool _running;
    private bool _runAgain;
    /// <summary>A sync is waiting for something other than a settings change (a file event, a removal's Undo).</summary>
    private bool _forced;
    /// <summary>What this PC held after the last sync, so a settings change that isn't one of these doesn't read the folder.</summary>
    private Dictionary<string, List<SyncFolder.Item>>? _lastSnapshot;
    private (SyncFolder.Changes Changes, DateTimeOffset At)? _lastChanges;
    private Dictionary<string, Dictionary<string, SyncFolder.Entry>>? _state;
    /// <summary>Which folder each run read: one that ends after the folder changed is dropped (WO-82).</summary>
    private readonly SyncFolder.Runs _runs = new();

    private FolderSync() { }

    public string? Folder => _settings.SyncFolderPath is { Length: > 0 } path ? path : null;

    private static string StatePath => Path.Combine(AppPaths.Support, "sync-state.json");

    /// <summary>Called once, at launch, on the UI thread.</summary>
    public void Start(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        _debounce = dispatcher.CreateTimer();
        _debounce.IsRepeating = false;
        _debounce.Tick += (_, _) => DebounceElapsed();
        _poll = dispatcher.CreateTimer();
        _poll.IsRepeating = true;
        _poll.Interval = SyncFolder.PollInterval;
        _poll.Tick += (_, _) => SyncNow();
        _settings.PropertyChanged += (_, _) => dispatcher.TryEnqueue(() => Schedule(SyncFolder.Debounce, forced: false));
        Restart();
    }

    /// <summary>Syncs through <paramref name="folder"/> from now on, starting afresh: what this PC has joins what the folder has.</summary>
    public void Choose(string folder)
    {
        _settings.SyncFolderPath = Path.GetFullPath(folder);
        ResetState();
        Restart();
    }

    /// <summary>Stops syncing. The file in the folder stays, for the other computers.</summary>
    public void StopSyncing()
    {
        _settings.SyncFolderPath = "";
        ResetState();
        Restart();
    }

    private void ResetState()
    {
        _state = [];
        _lastSnapshot = null;
        _lastChanges = null;
        try
        {
            // A save still waiting (or being written) can't bring the old folder's state back after this.
            AppDataWrites.Queue.Cancel(StatePath);
            File.Delete(StatePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            AppLog.Debug("sync", "can't remove the sync state: " + e.Message);
        }
    }

    private void Restart()
    {
        // A run still reading the folder from before is dropped when it ends.
        _runs.Restart();
        _forced = false;
        _watcher?.Dispose();
        _watcher = null;
        _poll?.Stop();
        _debounce?.Stop();
        _unreadableSince = null;
        _hold = new SyncFolder.DeletionHold();
        if (Folder is not { } folder)
        {
            SetStatus(StatusKind.Off);
            return;
        }
        Watch(folder);
        _poll?.Start();
        SetStatus(StatusKind.Syncing);
        SyncNow();
    }

    private void Schedule(TimeSpan delay, bool forced)
    {
        if (Folder is null || _debounce is null) return;
        _forced |= forced;
        _debounce.Stop();
        _debounce.Interval = delay;
        _debounce.Start();
    }

    private void DebounceElapsed()
    {
        var forced = _forced;
        _forced = false;
        if (!forced && _lastSnapshot is { } last && SyncFolder.SameSnapshot(last, _settings.SyncSnapshot())) return;
        SyncNow();
    }

    /// <summary>The file in the folder, or a conflicted copy of it, was added, changed, renamed or removed.</summary>
    private void Watch(string folder)
    {
        try
        {
            var watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            void Changed(string? name)
            {
                if (SyncFolder.KindOfFileNamed(name ?? "") is SyncFolder.NameKind.Main or SyncFolder.NameKind.Conflict)
                    _dispatcher?.TryEnqueue(() => Schedule(SyncFolder.Debounce, forced: true));
            }
            watcher.Changed += (_, e) => Changed(e.Name);
            watcher.Created += (_, e) => Changed(e.Name);
            watcher.Deleted += (_, e) => Changed(e.Name);
            watcher.Renamed += (_, e) => Changed(e.Name);
            // Too many events at once: the folder is read again anyway.
            watcher.Error += (_, _) => _dispatcher?.TryEnqueue(() => Schedule(SyncFolder.Debounce, forced: true));
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // Not watched (a network folder that doesn't say): the 5-minute read still syncs it.
            AppLog.Debug("sync", "can't watch the sync folder: " + e.Message);
        }
    }

    /// <summary>Syncs now, on the UI thread; the folder is read and written off it.</summary>
    public void SyncNow()
    {
        if (Folder is not { } folder)
        {
            SetStatus(StatusKind.Off);
            return;
        }
        if (_running)
        {
            _runAgain = true;
            return;
        }
        var snapshot = _settings.SyncSnapshot();
        var state = LoadedState();
        // A removal that can still be undone waits until it can't (WO-78), so an undone one never leaves this PC.
        var now = DateTimeOffset.UtcNow;
        var seconds = now.ToUnixTimeMilliseconds() / 1000.0;
        var deletions = SyncFolder.LocalDeletions(snapshot, state, AppSettings.SyncPlatform);
        if (_hold.Update(deletions, seconds, UndoableRemovals.Lifetime.TotalSeconds) is { } until)
        {
            Schedule(TimeSpan.FromSeconds(Math.Max(0.5, until - seconds + 0.5)), forced: true);
            return;
        }
        _running = true;
        var device = _settings.SyncDevice;
        var unreadableSince = _unreadableSince;
        var ticket = _runs.Begin(folder);
        _ = Task.Run(() =>
        {
            Outcome outcome;
            try
            {
                outcome = Run(folder, snapshot, state, device, unreadableSince, DateTimeOffset.UtcNow);
            }
            catch (Exception e)
            {
                outcome = new Outcome(null, StatusKind.Failed, e.Message, unreadableSince);
            }
            _dispatcher?.TryEnqueue(() => Finish(outcome, snapshot, ticket));
        });
    }

    private void Finish(Outcome outcome, Dictionary<string, List<SyncFolder.Item>> snapshot, SyncFolder.Runs.Ticket ticket)
    {
        _running = false;
        if (Folder is not { } current)
        {
            SetStatus(StatusKind.Off);
            return;
        }
        if (!_runs.Accepts(ticket, current))
        {
            // Read the folder synced before: its entries (tombstones too) aren't this one's. Nothing is kept; this folder
            // is synced afresh.
            _runAgain = false;
            SyncNow();
            return;
        }
        _unreadableSince = outcome.UnreadableSince;
        if (outcome.Plan is { } plan)
        {
            if (SyncFolder.SameSnapshot(_settings.SyncSnapshot(), snapshot))
            {
                _settings.ApplySynced(plan.Live, snapshot);
                // Without the vocabulary terms left out for the limit, so they aren't taken for removals next time.
                _state = plan.State;
                SaveState(plan.State);
                _lastSnapshot = _settings.SyncSnapshot();
                if (!plan.Changes.IsEmpty)
                {
                    _lastChanges = (plan.Changes, DateTimeOffset.Now);
                    AppLog.Info("sync", $"{plan.Changes.Added} added, {plan.Changes.Updated} updated, {plan.Changes.Removed} removed, {plan.Changes.OverLimit} over the limit");
                }
                SyncedAt = DateTimeOffset.Now;
                RecentChanges = _lastChanges is { } recent && DateTimeOffset.Now - recent.At < TimeSpan.FromHours(1) ? recent.Changes : null;
                if (outcome.Error is { } error) SetStatus(StatusKind.Failed, error);
                else SetStatus(StatusKind.Synced);
            }
            else
            {
                // Changed here while the folder was read: merged again with the change.
                _runAgain = true;
            }
        }
        else
        {
            SetStatus(outcome.Status, outcome.Error);
            if (outcome.Error is { } error) AppLog.Debug("sync", "not synced: " + error);
        }
        if (_runAgain)
        {
            _runAgain = false;
            Schedule(SyncFolder.Debounce, forced: true);
        }
    }

    private void SetStatus(StatusKind kind, string? failure = null)
    {
        Kind = kind;
        Failure = failure;
        StatusChanged?.Invoke();
    }

    // MARK: Off the UI thread

    private sealed record Outcome(SyncFolder.Plan? Plan, StatusKind Status, string? Error, DateTimeOffset? UnreadableSince);

    private static Outcome Run(string folder, Dictionary<string, List<SyncFolder.Item>> snapshot,
                               Dictionary<string, Dictionary<string, SyncFolder.Entry>> state, string device,
                               DateTimeOffset? unreadableSince, DateTimeOffset now)
    {
        if (!Directory.Exists(folder))
            return new Outcome(null, StatusKind.Failed, L("找不到这个文件夹。", "The folder isn't there."), unreadableSince);
        string[] names;
        try
        {
            names = Directory.GetFiles(folder).Select(p => Path.GetFileName(p)).OfType<string>().ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new Outcome(null, StatusKind.Failed, e.Message, unreadableSince);
        }
        var mainPath = Path.Combine(folder, SyncFolder.FileName);
        SyncFolder.SyncFile? main = null;
        SyncFolder.ReadError? mainProblem = null;
        string? mainName = null;
        var copies = new List<(string Path, SyncFolder.SyncFile File)>();
        foreach (var name in names)
        {
            var path = Path.Combine(folder, name);
            switch (SyncFolder.KindOfFileNamed(name))
            {
                case SyncFolder.NameKind.Main:
                    mainName = name;
                    (main, mainProblem) = Read(path);
                    break;
                case SyncFolder.NameKind.Conflict:
                    if (Read(path).File is { } copy) copies.Add((path, copy));
                    break;
            }
        }
        if (mainName is not null) mainPath = Path.Combine(folder, mainName);
        var since = unreadableSince;
        if (mainProblem == SyncFolder.ReadError.Newer) return new Outcome(null, StatusKind.Newer, null, null);
        if (mainProblem == SyncFolder.ReadError.Unreadable)
        {
            // Left alone for a while: it may still be coming down. Then kept aside and written again.
            var first = since ?? now;
            if (now - first < SyncFolder.UnreadableGrace) return new Outcome(null, StatusKind.Unreadable, null, first);
            try
            {
                File.Move(mainPath, mainPath + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return new Outcome(null, StatusKind.Unreadable, e.Message, first);
            }
            mainPath = Path.Combine(folder, SyncFolder.FileName);
        }
        since = null;
        var remotes = new List<IReadOnlyDictionary<string, Dictionary<string, SyncFolder.Entry>>>();
        if (main is not null) remotes.Add(main.Entries);
        remotes.AddRange(copies.Select(c => c.File.Entries));
        var plan = SyncFolder.MakePlan(snapshot, state, remotes, device, AppSettings.SyncPlatform, now.ToUnixTimeMilliseconds());
        var needsWrite = main is null || !SyncFolder.SameEntries(main.Entries, plan.Entries);
        if (needsWrite)
        {
            var text = SyncFolder.Encode(new SyncFolder.SyncFile(plan.Entries, main?.Extra ?? new System.Text.Json.Nodes.JsonObject()));
            try
            {
                SafeFile.WriteAllBytes(mainPath, System.Text.Encoding.UTF8.GetBytes(text));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Merged here all the same: the next sync writes it.
                return new Outcome(plan, StatusKind.Failed, e.Message, since);
            }
        }
        // What the copies held is in the file now.
        foreach (var (path, _) in copies)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                AppLog.Debug("sync", "can't remove a conflicted copy: " + e.Message);
            }
        }
        return new Outcome(plan, StatusKind.Synced, null, since);
    }

    private static (SyncFolder.SyncFile? File, SyncFolder.ReadError? Error) Read(string path)
    {
        try
        {
            return SyncFolder.Read(SafeFile.ReadAllText(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            AppLog.Debug("sync", $"can't read {Path.GetFileName(path)}: {e.Message}");
            return (null, SyncFolder.ReadError.Unreadable);
        }
    }

    // MARK: This PC's state

    private Dictionary<string, Dictionary<string, SyncFolder.Entry>> LoadedState()
    {
        if (_state is { } loaded) return loaded;
        var result = new Dictionary<string, Dictionary<string, SyncFolder.Entry>>();
        if (File.Exists(StatePath))
        {
            try
            {
                if (SyncFolder.Read(SafeFile.ReadAllText(StatePath)).File is { } file) result = file.Entries;
                // Unreadable: kept aside, and this PC joins the folder afresh (nothing here is lost).
                else SafeFile.MoveAside(StatePath);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                AppLog.Debug("sync", "can't read the sync state: " + e.Message);
            }
        }
        _state = result;
        return result;
    }

    /// <summary>
    /// Saved off the UI thread through the app's one writer (<see cref="AppDataWrites"/>, WO-82): one write at a time, in
    /// order, and only the newest state still waiting is written, so two syncs close together can't leave the older state
    /// on disk. Flushed at quit with History's writes.
    /// </summary>
    private static void SaveState(Dictionary<string, Dictionary<string, SyncFolder.Entry>> entries)
    {
        var text = SyncFolder.Encode(new SyncFolder.SyncFile(entries, new System.Text.Json.Nodes.JsonObject()));
        AppDataWrites.Queue.Enqueue(StatePath, System.Text.Encoding.UTF8.GetBytes(text));
    }
}
