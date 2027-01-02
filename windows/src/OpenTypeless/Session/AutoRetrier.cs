using Microsoft.UI.Dispatching;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.Session;

/// <summary>
/// Has failed dictations, and files, transcribed by themselves once the network or the provider is back.
/// <see cref="AutoRetry"/> decides which, when and how often; <see cref="SessionController.Recover"/> does it,
/// <see cref="FileTranscriber.Resume"/> for a file. This only asks again whenever the answer may have changed: a dictation or
/// a file ended, the network changed, the session was unlocked, or the time it gave has come.
/// UI-thread only.
/// </summary>
public sealed class AutoRetrier(SessionController controller)
{
    private readonly HistoryStore _history = HistoryStore.Shared;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private bool _started;
    private DispatcherQueueTimer? _timer;
    private DateTimeOffset _networkBackAt = DateTimeOffset.Now;
    /// <summary>Since when no dictation is under way; null while one is.</summary>
    private DateTimeOffset? _freeSince;
    /// <summary>Transcribed by themselves and not told yet.</summary>
    private int _recovered;

    /// <summary>
    /// At launch, once: those of the last day that failed before the app quit count too. Never for a controller made only to
    /// measure or to take pictures.
    /// </summary>
    public void Start()
    {
        if (_started) return;
        _started = true;
        _networkBackAt = DateTimeOffset.Now;
        _freeSince = DateTimeOffset.Now;
        _timer = _dispatcher.CreateTimer();
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) => Consider();
        controller.StateChanged += () =>
        {
            if (controller.State != SessionPhase.Idle)
            {
                _freeSince = null;
                return;
            }
            _freeSince ??= DateTimeOffset.Now;
            // The entry's last save comes after the session is idle again.
            _dispatcher.TryEnqueue(Consider);
        };
        _history.Changed += () =>
        {
            if (!controller.IsRecovering) return;
            controller.StopRecoveryIfDeleted();
            if (!controller.IsRecovering) Consider();
        };
        // Once the user's own turn at the entry has begun.
        controller.RecoveryGaveWay += () => _dispatcher.TryEnqueue(Consider);
        _history.WhenLoaded(Consider);
    }

    public void NetworkChanged()
    {
        _networkBackAt = DateTimeOffset.Now;
        Consider();
    }

    /// <summary>Asks <see cref="AutoRetry"/> what to do now, and does it or comes back when it says.</summary>
    public void Consider()
    {
        _timer?.Stop();
        if (!_started || !_history.IsLoaded || controller.IsRecovering) return;
        var now = DateTimeOffset.Now;
        // Not free, though no dictation is under way. Nobody says when that's over, so it's asked.
        if (controller.Redoing || controller.TriesOnDevice)
        {
            AskAgain(now + AutoRetry.Quiet);
            return;
        }
        var waiting = Waiting(now);
        var over = UsageStore.Shared.MonthlySpend is { } month && SpendLimit.LevelOf(month.Spent, month.Limit) == SpendLimit.Level.Reached;
        var decision = AutoRetry.Next(
            waiting.Select(record => new AutoRetry.Entry(record.Date, record.Failure!, record.IsFile)).ToList(), now,
            new AutoRetry.Conditions(controller.SpeechNeedsNetwork && NetworkStatus.IsDown, _networkBackAt, _freeSince, over));
        if (decision is AutoRetry.Decision.Run run && controller.CanRecover)
        {
            if (waiting[run.Index].IsFile)
            {
                // Alongside dictating, as any file: a dictation that waits needn't wait for it too.
                controller.Files.Resume(waiting[run.Index]);
                Consider();
                return;
            }
            controller.Recover(waiting[run.Index].Id, recovered =>
            {
                if (recovered) _recovered++;
                Consider();
            });
            return;
        }
        // One is due and can't start: the keys or the settings are still unread, or none are set. Nobody says when that's over.
        var next = decision is AutoRetry.Decision.Run ? now + Unready : (decision as AutoRetry.Decision.Wait)?.Until;
        if (_recovered > 0 && _freeSince is { } free && !controller.IsLocked)
        {
            // Not between two dictations that follow each other.
            var calm = free + AutoRetry.Quiet;
            if (calm <= now)
            {
                controller.Hud.ShowWhenFree(new HudPhase.Recovered(_recovered), 3);
                _recovered = 0;
            }
            else if (next is not { } sooner || calm < sooner)
            {
                next = calm;
            }
        }
        if (next is { } until) AskAgain(until);
    }

    private static readonly TimeSpan Unready = TimeSpan.FromMinutes(1);

    private void AskAgain(DateTimeOffset at)
    {
        if (_timer == null) return;
        var wait = at - DateTimeOffset.Now;
        _timer.Interval = wait > TimeSpan.FromMilliseconds(100) ? wait : TimeSpan.FromMilliseconds(100);
        _timer.Start();
    }

    /// <summary>
    /// The failed dictations and files Re-transcribe could run that say time can mend it; a file only once no other is being
    /// transcribed. History is newest first, so only the last day's are looked at, and only theirs looked for on disk.
    /// </summary>
    private List<DictationRecord> Waiting(DateTimeOffset now) => _history.Records
        .TakeWhile(record => now - record.Date < AutoRetry.MaxAge)
        .Where(record => record is { Status: DictationStatus.Failed, Failure: not null, IsRequest: false } && !(record.IsFile && controller.Files.IsBusy)
                         && record.HasAudio
                         // What it has so far may be more than such a recording holds: the user's to decide.
                         && (record.FinalText.Length == 0 || !record.IsRecordingCutShort))
        .ToList();
}
