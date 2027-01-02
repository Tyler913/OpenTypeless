using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.Session;

/// <summary>
/// A failed dictation transcribed again by itself (see <see cref="AutoRetry"/> and <see cref="AutoRetrier"/>), on
/// Re-transcribe's own path (<see cref="Rerun"/>). The session stays idle meanwhile: to everything else nothing is under
/// way, and whatever the user starts makes it stop.
/// </summary>
public sealed partial class SessionController
{
    private sealed class Recovery(string id)
    {
        public string Id { get; } = id;
        public CancellationTokenSource Cancel { get; } = new();
        public TranscriptionPipeline? Pipeline { get; set; }
    }

    private Recovery? _recovery;
    private AutoRetrier? _retrier;

    /// <summary>Sends failed dictations again by themselves, once started.</summary>
    public AutoRetrier Retrier => _retrier ??= new AutoRetrier(this);

    public bool IsRecovering => _recovery != null;

    /// <summary>The session is locked: nobody would see what the capsule says.</summary>
    public bool IsLocked => _session.IsLocked;

    /// <summary>Whether <see cref="Recover"/> may start one now: nothing of the user's is under way.</summary>
    public bool CanRecover => State == SessionPhase.Idle && _recovery == null && !Redoing && !TriesOnDevice
                              && !_settings.AreStandIns && SpeechModel.SetupIssue(_settings) == null;

    /// <summary>A recovery was stopped for the user's own doing with its entry, which needn't change the session's state.</summary>
    public event Action? RecoveryGaveWay;

    /// <summary>Whether a network that's down keeps speech-to-text from its work: not on this PC, nor with a server running on it.</summary>
    public bool SpeechNeedsNetwork => _settings.SpeechEngine == SpeechEngine.Provider
                                      && !OfflineFallback.IsLocalHost(_settings.SttEndpoint?.BaseUrl.Host ?? "");

    /// <summary>
    /// Transcribes a failed dictation again as Re-transcribe would, with nobody waiting for it: its text goes to History and
    /// nowhere else.
    /// </summary>
    /// <param name="done">Whether it has its text; not called when something of the user's stopped it (see <see cref="StopRecovery"/>).</param>
    public void Recover(string id, Action<bool> done)
    {
        if (!CanRecover || _history.Records.FirstOrDefault(r => r.Id == id) is not { Failure: { } mark } stored) return;
        // Counted before anything is sent, so neither a crash nor a quit gives it more attempts.
        var entry = stored.Copy();
        entry.Failure = mark with { Tries = mark.Tries + 1 };
        _history.Update(entry);
        // A new run, counted once like a retry's.
        _accountedRuns.Remove(id);
        _polishLedger = null;
        AppLog.Info("session", $"{id} sent again by itself, attempt {mark.Tries + 1} ({mark.Cause})");
        var run = new Recovery(id);
        _recovery = run;
        var generation = _session.Generation;
        _ = Run();

        async Task Run()
        {
            try
            {
                await Rerun(entry, RetrySettings(entry), generation, run.Cancel.Token, quietly: true);
            }
            catch (Exception error)
            {
                AppLog.Info("session", $"{id} sent again by itself: {AppLog.Kind(error)}");
            }
            if (run.Cancel.IsCancellationRequested) return;
            done(RecoveryEnded(run, entry));
        }
    }

    /// <summary>The run <see cref="Recover"/> started is over; whether its entry has its text now.</summary>
    private bool RecoveryEnded(Recovery run, DictationRecord entry)
    {
        _recovery = null;
        var recovered = false;
        if (_history.Records.FirstOrDefault(r => r.Id == entry.Id) is { } found)
        {
            var stored = found.Copy();
            if (stored.Status == DictationStatus.Failed && stored.Failure == entry.Failure && entry.Failure is { } mark)
            {
                // It ended with no result of its own: what it was billed is counted, and the next attempt's gap starts now.
                if (run.Pipeline is { } pipeline) Account(stored, pipeline, null, TakeBilledPolishes(), _contextSent);
                stored.Failure = mark with { FailedAt = DateTimeOffset.Now };
                _history.Update(stored);
            }
            recovered = stored.Status.PruningKind() == HistoryPruning.Kind.Finished && stored.OutputText.Length > 0;
            AppLog.Info("session", $"{entry.Id} sent again by itself: {(recovered ? "transcribed" : stored.Status.RawValue())}");
        }
        _polishLedger = null;
        return recovered;
    }

    /// <summary>
    /// Something of the user's comes first (a dictation, or this very entry): what the run has is kept for the next attempt
    /// or for the user's own, and what it was billed is counted. The entry is left alone if it's gone.
    /// </summary>
    public void StopRecovery(string reason)
    {
        if (_recovery is not { } run) return;
        _recovery = null;
        run.Cancel.Cancel();
        run.Pipeline?.Cancel();
        AppLog.Info("session", $"{run.Id} sent again by itself: stopped, {reason}");
        if (run.Pipeline is { } pipeline)
        {
            var stored = _history.Records.FirstOrDefault(r => r.Id == run.Id);
            // Deleted: only the spend is left to count.
            var record = stored?.Copy() ?? new DictationRecord { Id = run.Id, Date = DateTimeOffset.Now };
            record.ChunkTexts = pipeline.CompletedTranscripts();
            NoteOfflineChunks(record, pipeline);
            Account(record, pipeline, null, TakeBilledPolishes(), _contextSent);
            if (stored != null) _history.Update(record);
        }
        _polishLedger = null;
    }

    /// <summary>The entry being recovered was deleted: nothing more is sent for it.</summary>
    public void StopRecoveryIfDeleted()
    {
        if (_recovery is { } run && _history.Records.All(r => r.Id != run.Id)) StopRecovery("the entry was deleted");
    }

    /// <summary>Writes what a run came to; a quiet one's (see <see cref="Rerun"/>) never brings back an entry deleted meanwhile.</summary>
    private void Save(DictationRecord record, bool quietly)
    {
        if (!quietly || _history.Records.Any(r => r.Id == record.Id)) _history.Update(record);
    }

    /// <summary>
    /// Writes the transcript while the clean-up runs. A quiet run's entry stays failed meanwhile, with its mark, so that one
    /// cut short by a crash is still taken up again.
    /// </summary>
    private void SaveTranscript(DictationRecord record, bool quietly)
    {
        if (!quietly)
        {
            _history.Update(record);
            return;
        }
        if (_history.Records.FirstOrDefault(r => r.Id == record.Id) is not { } found) return;
        var stored = found.Copy();
        stored.RawText = record.RawText;
        stored.ChunkTexts = record.ChunkTexts;
        stored.OnDeviceChunks = record.OnDeviceChunks;
        _history.Update(stored);
    }
}
