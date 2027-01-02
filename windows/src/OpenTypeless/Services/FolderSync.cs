using Microsoft.UI.Dispatching;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// Keeps the vocabulary (with its pairs), snippets, learned terms, modes, app settings and the Style page the same on every
/// PC and Mac that points at one folder (WO-76): General › Settings file › Sync folder. Off until a folder is picked.
/// <see cref="SyncFolder"/> does the merge; this reads and writes the folder. It syncs at launch, 2 s after a change here,
/// when the file in the folder changes (<see cref="FileSystemWatcher"/>) and every 5 minutes. A removal waits for its Undo
/// to run out first (WO-78). The file is written whole to a temporary file, flushed and moved into place
/// (<see cref="SafeFile"/>), and never written over while it can't be got at (only in the cloud while offline, in use, no
/// permission), however long that lasts. One that was read and is no sync file (OneDrive or Dropbox may still be bringing it
/// down) is left for <see cref="SyncFolder.UnreadableGrace"/>, then moved aside, kept, and written again; should it read
/// after all later, it's merged in. What the folder held merged with this PC's own entries (kept in <c>sync-state.json</c>) is the new state, so a file that went missing or was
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
    /// <summary>Raised on the UI thread when the status changes, or the kept versions do.</summary>
    public event Action? StatusChanged;
    /// <summary>
    /// The versions the last sync's entries keep beside a value that won (WO-86), newest first, without those chosen here
    /// (Use this, Dismiss) that the folder doesn't show as done yet.
    /// </summary>
    public IReadOnlyList<SyncFolder.KeptVersion> Kept { get; private set; } = [];
    /// <summary>Each device's name, by its ID, as the sync file has them (WO-86).</summary>
    public IReadOnlyDictionary<string, string> DeviceNames { get; private set; } = new Dictionary<string, string>();
    /// <summary>This PC's ID in the sync file.</summary>
    public string Device => _settings.SyncDevice;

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
    /// <summary>
    /// The kept versions chosen here, by ID, with the <c>UpdatedAt</c> of the version listed; <c>Dismiss</c> for a Dismiss,
    /// which the next sync stamps into the state (WO-86). One is done once its version has changed or gone.
    /// </summary>
    private Dictionary<string, (long UpdatedAt, bool Dismiss)> _chosen = [];

    private FolderSync() { }

    /// <remarks>None while stand-ins run for settings that couldn't be read yet: their empty lists would sync as removals.</remarks>
    public string? Folder => _settings.AreStandIns ? null : _settings.SyncFolderPath is { Length: > 0 } path ? path : null;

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
        // The saved settings say which folder; until they could be read there was none.
        _settings.ReadLate += Restart;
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

    /// <summary>
    /// Use this (WO-86): the kept value takes the place of the one here, as a change made here, so it wins on every computer
    /// at the next sync. One this PC can't hold (its list isn't synced) is dismissed instead.
    /// </summary>
    public void Use(SyncFolder.KeptVersion version)
    {
        // The snapshot's sample list (WO-92: its buttons are drawn enabled) is never acted on.
        if (global::OpenTypeless.UI.UISnapshots.SyncKeptSample is not null)
        {
            AppLog.Info("sync", "Use this on the snapshot's sample: nothing done");
            return;
        }
        if (Folder is null || !HasRoom(version)) return;
        var snapshot = _settings.SyncSnapshot();
        var live = SyncFolder.UseKept(version, snapshot, AppSettings.SyncPlatform);
        if (SyncFolder.SameSnapshot(live, snapshot))
        {
            Dismiss(version);
            return;
        }
        _chosen[version.Id] = (version.UpdatedAt, false);
        Kept = Kept.Where(k => k.Id != version.Id).ToList();
        _settings.ApplySynced(live, snapshot);
        StatusChanged?.Invoke();
        Schedule(SyncFolder.Debounce, forced: true);
    }

    /// <summary>Whether Use this has room for <paramref name="version"/> (WO-199): not for a deleted mode while there are as many as there can be.</summary>
    public bool HasRoom(SyncFolder.KeptVersion version) =>
        SyncFolder.HasRoom(version, SyncFolder.ModeItems(_settings.SyncedModes), _settings.SyncModeLimit);

    /// <summary>Dismiss (WO-86): the kept value goes, here and on every computer at the next sync; the value stays as it is.</summary>
    public void Dismiss(SyncFolder.KeptVersion version)
    {
        if (global::OpenTypeless.UI.UISnapshots.SyncKeptSample is not null)
        {
            AppLog.Info("sync", "Dismiss on the snapshot's sample: nothing done");
            return;
        }
        if (Folder is null) return;
        _chosen[version.Id] = (version.UpdatedAt, true);
        Kept = Kept.Where(k => k.Id != version.Id).ToList();
        StatusChanged?.Invoke();
        Schedule(SyncFolder.Debounce, forced: true);
    }

    /// <summary>The kept versions of <paramref name="entries"/>: the choices made on them that are done forgotten, the others' left out.</summary>
    private void RefreshKept(Dictionary<string, Dictionary<string, SyncFolder.Entry>> entries)
    {
        var all = SyncFolder.KeptVersions(entries, AppSettings.SyncPlatform);
        var listed = new Dictionary<string, long>();
        foreach (var version in all) listed[version.Id] = version.UpdatedAt;
        _chosen = _chosen.Where(c => listed.TryGetValue(c.Key, out var at) && at == c.Value.UpdatedAt)
                         .ToDictionary(c => c.Key, c => c.Value);
        Kept = all.Where(k => !_chosen.ContainsKey(k.Id)).ToList();
    }

    private void ResetState()
    {
        _state = [];
        _lastSnapshot = null;
        _lastChanges = null;
        _chosen = [];
        Kept = [];
        DeviceNames = new Dictionary<string, string>();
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
                if (SyncFolder.KindOfFileNamed(name ?? "") is SyncFolder.NameKind.Main or SyncFolder.NameKind.Conflict or SyncFolder.NameKind.Aside)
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
        var state = LoadedState();
        RestoreLostModes(state);
        var snapshot = _settings.SyncSnapshot();
        var now = DateTimeOffset.UtcNow;
        // A Dismiss is a change made here: the entry stamped again without what it kept (WO-86), by the plan, and only if the
        // folder's entry is still the version listed (WO-92), so it never undoes a newer edit from another computer. Passed
        // to every run until that version is gone, so a run already under way when it was made can't lose it.
        var dismissals = _chosen.Where(c => c.Value.Dismiss).ToDictionary(c => c.Key, c => c.Value.UpdatedAt);
        // A removal that can still be undone waits until it can't (WO-78), so an undone one never leaves this PC.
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
        var modeLimit = _settings.SyncModeLimit;
        var ticket = _runs.Begin(folder);
        _ = Task.Run(() =>
        {
            Outcome outcome;
            try
            {
                outcome = Run(folder, snapshot, state, device, dismissals, modeLimit, unreadableSince, DateTimeOffset.UtcNow);
            }
            catch (Exception e)
            {
                outcome = new Outcome(null, StatusKind.Failed, e.Message, unreadableSince, null);
            }
            _dispatcher?.TryEnqueue(() => Finish(outcome, snapshot, modeLimit, ticket));
        });
    }

    /// <summary>Once, at the first sync since 3.23.0: the modes earlier syncs took off the apps' profiles (<see cref="SyncFolder.RestoringModes"/>).</summary>
    private void RestoreLostModes(Dictionary<string, Dictionary<string, SyncFolder.Entry>> state)
    {
        if (_settings.SyncRestoredModes) return;
        var snapshot = _settings.SyncSnapshot();
        var restored = SyncFolder.RestoringModes(snapshot, state);
        if (!SyncFolder.SameSnapshot(restored, snapshot)) _settings.ApplySynced(restored, snapshot);
        _settings.SyncRestoredModes = true;
    }

    private void Finish(Outcome outcome, Dictionary<string, List<SyncFolder.Item>> snapshot, int modeLimit, SyncFolder.Runs.Ticket ticket)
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
            // A blank mode made meanwhile takes a place of its own (WO-199).
            if (SyncFolder.SameSnapshot(_settings.SyncSnapshot(), snapshot) && _settings.SyncModeLimit == modeLimit)
            {
                _settings.ApplySynced(plan.Live, snapshot, plan.Joined);
                // Without the vocabulary terms and modes left out for the limit, so they aren't taken for removals next time.
                _state = plan.State;
                SaveState(plan.State);
                RefreshKept(plan.State);
                if (outcome.DeviceNames is { } names) DeviceNames = names;
                _lastSnapshot = _settings.SyncSnapshot();
                if (!plan.Changes.IsEmpty)
                {
                    _lastChanges = (plan.Changes, DateTimeOffset.Now);
                    AppLog.Info("sync", $"{plan.Changes.Added} added, {plan.Changes.Updated} updated, {plan.Changes.Removed} removed, {plan.Changes.OverLimit} over the limit, {plan.Changes.ModesOverLimit} modes over theirs");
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

    /// <param name="DeviceNames">Each device's name, as the file has them now (WO-86); null when it wasn't read.</param>
    private sealed record Outcome(SyncFolder.Plan? Plan, StatusKind Status, string? Error, DateTimeOffset? UnreadableSince,
                                  Dictionary<string, string>? DeviceNames);

    /// <summary>
    /// The name this PC goes by ("OFFICE-PC"), which the sync file keeps beside its ID so another computer can say where a
    /// kept version came from (WO-86). Nothing else about the PC goes in.
    /// </summary>
    private static string ComputerName()
    {
        try
        {
            return Environment.MachineName;
        }
        catch (InvalidOperationException)
        {
            return "";
        }
    }

    private static Outcome Run(string folder, Dictionary<string, List<SyncFolder.Item>> snapshot,
                               Dictionary<string, Dictionary<string, SyncFolder.Entry>> state, string device,
                               IReadOnlyDictionary<string, long> dismissals, int modeLimit,
                               DateTimeOffset? unreadableSince, DateTimeOffset now)
    {
        if (!Directory.Exists(folder))
            return new Outcome(null, StatusKind.Failed, L("找不到这个文件夹。", "The folder isn't there."), unreadableSince, null);
        string[] names;
        try
        {
            names = Directory.GetFiles(folder).Select(p => Path.GetFileName(p)).OfType<string>().ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new Outcome(null, StatusKind.Failed, e.Message, unreadableSince, null);
        }
        var mainPath = Path.Combine(folder, SyncFolder.FileName);
        SyncFolder.SyncFile? main = null;
        var mainState = SyncFolder.FileState.Missing;
        string? mainName = null;
        var copies = new List<(string Path, SyncFolder.SyncFile File)>();
        foreach (var name in names)
        {
            var path = Path.Combine(folder, name);
            switch (SyncFolder.KindOfFileNamed(name))
            {
                case SyncFolder.NameKind.Main:
                    mainName = name;
                    (main, mainState) = Read(path);
                    break;
                case SyncFolder.NameKind.Conflict:
                case SyncFolder.NameKind.Aside:
                    if (Read(path).File is { } copy) copies.Add((path, copy));
                    break;
            }
        }
        if (mainName is not null) mainPath = Path.Combine(folder, mainName);
        switch (SyncFolder.StepFor(mainState, now - unreadableSince))
        {
            case SyncFolder.Step.Update:
                return new Outcome(null, StatusKind.Newer, null, null, null);
            case SyncFolder.Step.WaitForDownload:
                return new Outcome(null, StatusKind.Unreadable, null, null, null);
            case SyncFolder.Step.WaitToRead:
                // The grace runs from when it was first read and bad.
                return new Outcome(null, StatusKind.Unreadable, null, mainState == SyncFolder.FileState.Unreadable ? unreadableSince ?? now : (DateTimeOffset?)null, null);
            case SyncFolder.Step.MoveAside:
                try
                {
                    File.Move(mainPath, mainPath + SyncFolder.AsideSuffix + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    return new Outcome(null, StatusKind.Unreadable, e.Message, unreadableSince, null);
                }
                mainPath = Path.Combine(folder, SyncFolder.FileName);
                break;
        }
        var remotes = new List<IReadOnlyDictionary<string, Dictionary<string, SyncFolder.Entry>>>();
        if (main is not null) remotes.Add(main.Entries);
        remotes.AddRange(copies.Select(c => c.File.Entries));
        var plan = SyncFolder.MakePlan(snapshot, state, remotes, device, AppSettings.SyncPlatform, now.ToUnixTimeMilliseconds(),
                                       dismissals: dismissals, modeLimit: modeLimit);
        // This PC's name beside its ID (WO-86), written once, or when it's renamed.
        // A newer version's own collections that only a copy has are kept too.
        var mine = main?.Extra ?? new System.Text.Json.Nodes.JsonObject();
        var known = (System.Text.Json.Nodes.JsonObject)mine.DeepClone();
        foreach (var (field, value) in copies.SelectMany(c => c.File.Extra))
            if (!known.ContainsKey(field)) known[field] = value?.DeepClone();
        var extra = SyncFolder.NamingDevice(known, device, ComputerName());
        var deviceNames = SyncFolder.DeviceNames(extra);
        var knownNames = SyncFolder.DeviceNames(mine);
        var renamed = deviceNames.Count != knownNames.Count || deviceNames.Any(n => !knownNames.TryGetValue(n.Key, out var was) || was != n.Value);
        var needsWrite = main is null || !SyncFolder.SameEntries(main.Entries, plan.Entries) || renamed || known.Count != mine.Count;
        if (needsWrite)
        {
            var text = SyncFolder.Encode(new SyncFolder.SyncFile(plan.Entries, extra));
            try
            {
                SafeFile.WriteAllBytes(mainPath, System.Text.Encoding.UTF8.GetBytes(text));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Merged here all the same: the next sync writes it.
                return new Outcome(plan, StatusKind.Failed, e.Message, null, knownNames);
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
        return new Outcome(plan, StatusKind.Synced, null, null, deviceNames);
    }

    /// <summary>
    /// What a file in the folder holds, or why it can't be merged. Off the UI thread, as all of this: reading one that's only
    /// in the cloud has it downloaded, and waits for that.
    /// </summary>
    private static (SyncFolder.SyncFile? File, SyncFolder.FileState State) Read(string path)
    {
        try
        {
            var (file, error) = SyncFolder.Read(SafeFile.ReadAllText(path));
            return (file, error switch
            {
                null => SyncFolder.FileState.Readable,
                SyncFolder.ReadError.Newer => SyncFolder.FileState.Newer,
                _ => SyncFolder.FileState.Unreadable,
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            AppLog.Debug("sync", $"can't read {Path.GetFileName(path)}: {e.Message}");
            return (null, IsAway(path) ? SyncFolder.FileState.Away : SyncFolder.FileState.Unavailable);
        }
    }

    /// <summary>FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS: OneDrive has what the file holds, and fetches it when it's read.</summary>
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x0040_0000;

    /// <summary>Whether what a file holds is only in the cloud (Files On-Demand made room). Asking doesn't download it.</summary>
    private static bool IsAway(string path)
    {
        try
        {
            return (File.GetAttributes(path) & (RecallOnDataAccess | FileAttributes.Offline)) != 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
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
