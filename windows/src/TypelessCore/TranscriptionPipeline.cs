using System.Diagnostics;
using System.Runtime.ExceptionServices;

namespace TypelessCore;

/// <summary>
/// Turns one chunk into text, with the retries it's worth: a provider (<see cref="ApiClient"/>) or the model on this PC
/// (<see cref="OnDeviceTranscriber"/>).
/// </summary>
public interface ISpeechTranscriber
{
    Task<TranscriptionResult> TranscribeDetailedWithRetry(short[] samples, TranscriptionOptions options, RetryPolicy? policy = null,
                                                          Action<int, ApiException>? onRetry = null,
                                                          CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a request would only wait for now, the provider having asked for that (see <see cref="RateLimitCooldown"/>):
    /// nothing is sent ahead of time then.
    /// </summary>
    bool IsHeldBack(TranscriptionOptions options) => false;
}

/// <summary>A provider/model to transcribe with.</summary>
public sealed record TranscriptionRoute(ISpeechTranscriber Client, TranscriptionOptions Options);

public abstract record ChunkState
{
    public sealed record Queued : ChunkState;
    public sealed record Transcribing(int Attempt) : ChunkState;
    public sealed record Done(string Text) : ChunkState;
    public sealed record SkippedSilence : ChunkState;
    public sealed record Failed(string Message) : ChunkState;

    public bool IsFinished => this is Done or SkippedSilence or Failed;
}

/// <summary>Where the chunks handed to a pipeline stand (see <see cref="TranscriptionPipeline.ChunkCounts"/>).</summary>
/// <param name="Answered">Transcribed, reused from the preset, or with nothing to send (silence).</param>
/// <param name="Failed">Failed after their retries (sent once more by Finish, unless the failure is permanent).</param>
/// <param name="Outstanding">Handed out and still waiting for an answer.</param>
/// <param name="Refused">
/// Of the failed ones, those the provider turned down the way it turns down every request (see
/// <see cref="ApiException.RefusesEveryRequest"/>).
/// </param>
/// <param name="FailureStreak">How many chunks failed since the last one that was transcribed, in the order their answers came.</param>
/// <param name="Limited">Of the failed ones, those the provider's rate limit kept out for longer than the policy waits.</param>
public readonly record struct ChunkCounts(int Answered, int Failed, int Outstanding, int Refused = 0, int FailureStreak = 0, int Limited = 0);

public sealed class PipelineFailure : Exception
{
    public string PartialText { get; }
    public IReadOnlyList<int> FailedChunks { get; }
    public string Underlying { get; }
    /// <summary>What each of them failed with, for whether time can mend it (see <see cref="AutoRetry"/>).</summary>
    public IReadOnlyList<ApiException> Errors { get; }

    public PipelineFailure(string partialText, IReadOnlyList<int> failedChunks, string underlying, IReadOnlyList<ApiException>? errors = null)
    {
        Errors = errors ?? [];
        PartialText = partialText;
        FailedChunks = failedChunks;
        Underlying = underlying;
    }

    public override string Message =>
        L($"有 {FailedChunks.Count} 段转写失败：{Underlying}", $"{FailedChunks.Count} segment(s) failed: {Underlying}");
}

/// <summary>
/// Streams live audio into chunks and transcribes each chunk in the background while the user is
/// still talking. When the user stops, only the last chunk is left to transcribe, and often not even that: when the
/// speaker pauses, the audio so far is transcribed ahead of time (a speculative tail), and if they then let go of the
/// key without saying anything more, that answer is the last chunk's.
///
/// Thread-safety: <see cref="Append"/> is called from the audio thread; all mutable state is behind a lock.
/// </summary>
public sealed class TranscriptionPipeline
{
    private readonly ISpeechTranscriber _client;
    // The four that hold the dictation's language are set again only by UseLanguage, before the first chunk is asked.
    private TranscriptionOptions _options;
    /// <summary>Another provider/model, asked too when the primary is late for a chunk or fails (see <see cref="Transcribe"/>).</summary>
    private TranscriptionRoute? _backup;
    private readonly TranscriptionLatency _latency;
    private readonly RetryPolicy _policy;
    private readonly Action<int, ChunkState>? _observer;
    private readonly SemaphoreSlim _semaphore;
    private readonly bool _trimSilence;
    private readonly bool _speculate;
    private readonly Action<string?>? _onSpeculation;
    private readonly CancellationTokenSource _cancellation = new();
    /// <summary>The model on this PC, for the chunks the provider can't be reached for (see <see cref="OfflineFallback"/>).</summary>
    private OfflineFallbackRoute? _offline;
    /// <summary>Whether <see cref="_offline"/> can recognise this dictation's language without the network, asked once as the pipeline starts.</summary>
    private bool _offlineReady;
    /// <summary>A chunk, or the audio of a pause, was handed out with the language as it was. Under the lock.</summary>
    private bool _asked;
    /// <summary>The dictation has gone over to the model on this PC, for every chunk still to be transcribed. Under the lock.</summary>
    private bool _switchedOffline;
    /// <summary>Chunks the model on this PC transcribed in the provider's place.</summary>
    private readonly HashSet<int> _answeredOffline = new();

    private readonly object _lock = new();
    private readonly Chunker _chunker;
    private readonly Dictionary<int, AudioChunk> _chunks = new();
    private readonly Dictionary<int, ChunkState> _results = new();
    /// <summary>Chunks whose last failure was permanent (bad key, no credit…): not worth another round.</summary>
    private readonly HashSet<int> _permanentFailures = new();
    /// <summary>Chunks that failed since the last one transcribed (see <see cref="TypelessCore.ChunkCounts.FailureStreak"/>).</summary>
    private int _failureStreak;
    /// <summary>Failed chunks the provider turned down as it would any request (see <see cref="TypelessCore.ChunkCounts.Refused"/>).</summary>
    private readonly HashSet<int> _refusals = new();
    /// <summary>Chunks whose last failure was the provider's rate limit: Finish's last round sends each just once more.</summary>
    private readonly HashSet<int> _rateLimited = new();
    /// <summary>What a chunk last failed with (one transcribed since may still be in here).</summary>
    private readonly Dictionary<int, ApiException> _lastErrors = new();
    /// <summary>Chunks that waited for the provider's rate limit: how long they took says nothing about how fast it answers.</summary>
    private readonly HashSet<int> _heldBack = new();
    private readonly Dictionary<int, Task> _tasks = new();
    /// <summary>Usage of every successful request, retries of the same chunk included (each one was billed).</summary>
    private readonly List<RequestUsage> _usages = new();
    private readonly List<RequestUsage> _backupUsages = new();
    private bool _finished;
    /// <summary>Every chunk has been handed out: <see cref="Finish"/> has scheduled the tail.</summary>
    private bool _flushed;
    private bool _cancelled;
    /// <summary>Completed by <see cref="Finish"/>: the recording has ended, so every chunk still out is holding up the text.</summary>
    private readonly TaskCompletionSource _recordingEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>The last chunk, once <see cref="Finish"/> has cut it.</summary>
    private int? _tailIndex;
    /// <summary>Which route answered each chunk that was transcribed (true: the backup).</summary>
    private readonly Dictionary<int, bool> _answeredByBackup = new();
    /// <summary>Where each chunk cut so far is in the recording, in seconds, by its index (WO-153). Under the lock.</summary>
    private readonly Dictionary<int, (double Start, double End)> _positions = new();

    /// <summary>How long the speaker has to be quiet before the audio so far is transcribed ahead of time.</summary>
    public const double PauseSeconds = 0.3;
    /// <summary>
    /// The end of a recording this close to the release isn't taken for speech: letting go of the key clicks, and people
    /// breathe out. Otherwise a click after the pause voided the speculative tail (it applied in 4 of 571 timed
    /// dictations), and after a chunk cut at a pause a tail of silence and a click was sent on its own.
    /// </summary>
    public const double ReleaseSeconds = 0.15;
    /// <summary>
    /// A chunk sent once the recording has ended is what the user waits for: when it holds at most this much audio, the
    /// backup route is asked at once alongside the main one, rather than once the main one is late (the backup won in 13%
    /// of 789 timed dictations, and then the text still took 1.79 s at the median, mostly the wait before asking it). A
    /// longer chunk keeps the delay, so two uploads of it don't share a slow uplink; so does a chunk sent while the user is
    /// still talking, which nothing waits on yet.
    /// </summary>
    public const double RaceSeconds = 10;
    /// <summary>As much quiet as the microphone otherwise stays open for after the key is let go (see <see cref="EndsQuietAfterStopPress"/>).</summary>
    private const double QuietSeconds = 0.1;
    private readonly PauseTracker _pauses = new();
    /// <summary>The audio not yet cut into a chunk, being transcribed ahead of time since the speaker paused.</summary>
    private Speculation? _speculation;
    /// <summary>
    /// How much had been appended when the dictation key was pressed to stop, while it hasn't been taken back (see
    /// <see cref="StopPressed"/>). Under the lock.
    /// </summary>
    private int? _stopPressedAt;
    /// <summary>The last transcript passed to <c>onSpeculation</c>, and how many changes were worked out so far.</summary>
    private string? _announced;
    private int _announcements;
    /// <summary>Calls <c>onSpeculation</c> one at a time, and how many changes it was told of (the newest one's number).</summary>
    private readonly object _announceLock = new();
    private int _announcedUpTo;

    private sealed class Speculation(AudioChunk chunk, CancellationTokenSource cancel)
    {
        /// <summary>The pending audio when the pause was noticed; it ends where the speculation's audio ends.</summary>
        public AudioChunk Chunk { get; } = chunk;
        public int End => Chunk.StartSample + Chunk.Samples.Length;
        public CancellationTokenSource Cancel { get; } = cancel;
        public Task<Outcome> Task { get; set; } = null!;
    }

    /// <summary>
    /// A chunk's request: its state, whether a failure is permanent, and whether the backup route answered, or the model on
    /// this PC in the provider's place.
    /// </summary>
    private readonly record struct Outcome(ChunkState State, bool Permanent, bool Backup = false, bool Offline = false);

    /// <summary>Which route answered a chunk: the main one, the backup, or the model on this PC in their place.</summary>
    private enum Answerer { Primary, Backup, Offline }

    /// <summary>Whether the last chunk's transcript came from a speculative tail, so nothing was left to send when the recording ended.</summary>
    public bool TailWasSpeculative { get; private set; }

    /// <summary>
    /// The audio so far ends in a pause a speculative tail is already transcribing: if the recording ended now, that
    /// answer would be the last chunk's (as Finish decides it, the key's click aside). A moment more of (quiet) audio
    /// after the key is released changes nothing then.
    /// </summary>
    public bool EndsInCoveredPause
    {
        get
        {
            lock (_lock) return _speculation is { } speculation && !SpeechSince(speculation);
        }
    }

    /// <summary>
    /// The dictation key was pressed to stop, and what has come in since ends in <see cref="QuietSeconds"/> of quiet, longer
    /// than the quiet inside a word (before a "t"): nothing is being said that a moment more of audio would complete. Then the moment a microphone stays open for what was said before the key is counted from
    /// the press, not from the release (WO-221).
    /// </summary>
    public bool EndsQuietAfterStopPress
    {
        get
        {
            lock (_lock)
            {
                // The key's own click is waited out here: it could as well be a word that starts.
                return _stopPressedAt is { } at && _pauses.SampleCount > at
                       && (_pauses.LastSpeechEnd() is not { } spoken || _pauses.SampleCount - spoken >= AudioFormat.SampleCount(QuietSeconds));
            }
        }
    }

    /// <summary>
    /// Whether the backup route answered the last chunk that was transcribed (null when none was): the request the text
    /// waited on at the end.
    /// </summary>
    public bool? LastChunkUsedBackup
    {
        get
        {
            lock (_lock) return _answeredByBackup.Count == 0 ? null : _answeredByBackup[_answeredByBackup.Keys.Max()];
        }
    }

    /// <param name="preset">Lets a retry reuse transcripts that already succeeded (keyed by chunk index).</param>
    /// <param name="maxConcurrentRequests">
    /// How many chunks are transcribed at once (a file being transcribed asks for fewer than a dictation, see
    /// <see cref="FileTranscription"/>).
    /// </param>
    /// <param name="trimSilence">Sends each chunk without the silence before and after its speech (see <see cref="AudioChunk.Trimmed"/>).</param>
    /// <param name="speculate">Transcribes the pending audio ahead of time whenever the speaker pauses (see the class summary).</param>
    /// <param name="onSpeculation">
    /// Called, on a background thread, with the whole transcript the recording would give if it ended now, once a
    /// speculative tail and every chunk before it are transcribed; with null when that stops being true because the
    /// speaker went on. Lets the caller start cleaning the text up before the key is released. It is called one call at a
    /// time and never with a stale transcript after a newer one, so it mustn't call back into the pipeline.
    /// </param>
    /// <param name="offline">With a provider, the model on this PC, which takes over while the network is down.</param>
    public TranscriptionPipeline(ISpeechTranscriber client, TranscriptionOptions options, Chunker.Config? chunkConfig = null,
                                 RetryPolicy? policy = null, IReadOnlyDictionary<int, string>? preset = null,
                                 Action<int, ChunkState>? observer = null, TranscriptionRoute? backup = null,
                                 TranscriptionLatency? latency = null, bool trimSilence = true, bool speculate = true,
                                 Action<string?>? onSpeculation = null, int maxConcurrentRequests = 3,
                                 OfflineFallbackRoute? offline = null)
    {
        _offline = offline;
        _offlineReady = offline?.IsReady() == true;
        _semaphore = new SemaphoreSlim(Math.Max(1, maxConcurrentRequests));
        _trimSilence = trimSilence;
        _speculate = speculate;
        _onSpeculation = onSpeculation;
        _client = client;
        _options = options;
        _backup = backup;
        _latency = latency ?? new TranscriptionLatency();
        _policy = policy ?? new RetryPolicy();
        _observer = observer;
        _chunker = new Chunker(chunkConfig);
        if (preset != null)
        {
            foreach (var (index, text) in preset) _results[index] = new ChunkState.Done(text);
        }
    }

    /// <summary>
    /// The dictation is in <paramref name="language"/> ("" to auto-detect) after all: a website's setting (WO-209), read
    /// while the recording was already running. Only while nothing has been asked yet, so that one recording is never heard
    /// in two languages: returns whether it holds. <paramref name="offline"/>: the model on this PC, for that language.
    /// </summary>
    public bool UseLanguage(string language, OfflineFallbackRoute? offline)
    {
        var ready = offline?.IsReady() == true;
        lock (_lock)
        {
            if (_asked || _finished || _cancelled) return false;
            var hint = language.Length == 0 ? null : language;
            _options = _options with { Language = hint };
            _backup = _backup is { } backup ? backup with { Options = backup.Options with { Language = hint } } : null;
            _offline = offline;
            _offlineReady = ready;
            return true;
        }
    }

    public void Append(ReadOnlySpan<short> samples)
    {
        List<AudioChunk> ready;
        var speculationChanged = false;
        lock (_lock)
        {
            if (_finished || _cancelled) return;
            ready = _chunker.Append(samples);
            foreach (var chunk in ready) NotePosition(chunk);
            if (_speculate)
            {
                var before = _speculation;
                _pauses.Append(samples);
                if (ready.Count > 0)
                {
                    // A chunk was cut off the pending audio the speculation covers: it no longer matches the tail.
                    DropSpeculation();
                    _pauses.Forget(_chunker.PendingStart);
                }
                UpdateSpeculation();
                speculationChanged = _speculation != before;
            }
        }
        ready.ForEach(Schedule);
        if (speculationChanged) Announce();
    }

    /// <summary>
    /// The dictation key went down to stop a hands-free recording, which ends as it comes up, unless a digit comes with it
    /// (WO-221, <see cref="SessionEffect.StopPressed"/>). Nothing is cut and nothing stops: from here on the key's own click
    /// isn't taken for speech. So the audio of a pause before the press, sent ahead of time, stands however long the key is
    /// held, and a pause that began just before it is sent ahead while it's held.
    /// </summary>
    public void StopPressed()
    {
        lock (_lock)
        {
            if (_speculate && !_finished && !_cancelled) _stopPressedAt = _pauses.SampleCount;
        }
    }

    /// <summary>
    /// A digit came with that press: the recording goes on as if it hadn't been. The click counts as any sound again, so what
    /// was sent ahead before it is dropped with the next audio, and all of the audio is sent once more.
    /// </summary>
    public void StopTakenBack()
    {
        lock (_lock) _stopPressedAt = null;
    }

    /// <summary>
    /// The recording has ended and all of its audio is in: cuts the last chunk and sends it, without waiting for anything
    /// (WO-208). The app calls it the moment the microphone has stopped, before it closes the recording's file, saves the
    /// record and draws, none of which the request has to wait for. <see cref="Finish"/>, which waits for the text, does it
    /// when it hasn't been done; a second call does nothing.
    /// </summary>
    public void EndRecording()
    {
        AudioChunk? tail;
        Speculation? adopted = null;
        lock (_lock)
        {
            if (_finished) return;
            _finished = true;
            tail = _chunker.Finish();
            _tailIndex = tail?.Index;
            if (tail != null) NotePosition(tail);
            if (_speculation is { } speculation)
            {
                // Only silence since the pause (the key's click aside): the speculative answer is the tail's.
                if (tail != null && tail.Index == speculation.Chunk.Index && tail.StartSample == speculation.Chunk.StartSample
                    && !SpeechSince(speculation))
                {
                    adopted = speculation;
                    _speculation = null;
                    Adopt(tail, speculation);
                }
                else
                {
                    DropSpeculation();
                }
            }
        }
        _recordingEnded.TrySetResult();
        if (adopted != null) _observer?.Invoke(tail!.Index, new ChunkState.Queued());
        else if (tail != null) Schedule(tail);
        lock (_lock) _flushed = true;
    }

    /// <summary>
    /// Flushes the remaining audio (<see cref="EndRecording"/>) and waits for every chunk. Failed chunks get one more full
    /// retry round before giving up, so a brief network blip during a long dictation doesn't lose it; one that
    /// failed on the provider's rate limit gets one more attempt, once that has passed, rather than four more uploads into it.
    /// </summary>
    public async Task<string> Finish()
    {
        EndRecording();

        await WaitForAll().ConfigureAwait(false);

        var failed = FailedIndices().Where(index => { lock (_lock) return !_permanentFailures.Contains(index); }).ToList();
        if (failed.Count > 0 && !IsCancelled)
        {
            foreach (var index in failed) Restart(index, lastRound: true);
            await WaitForAll().ConfigureAwait(false);
        }
        if (IsCancelled) throw ApiException.Cancelled();

        var (text, stillFailed, lastError) = Snapshot();
        if (stillFailed.Count > 0) throw new PipelineFailure(text, stillFailed, lastError ?? "unknown", ErrorsOf(stillFailed));
        return text;
    }

    public void Cancel()
    {
        lock (_lock) _cancelled = true;
        _cancellation.Cancel();
    }

    /// <summary>
    /// Where each chunk cut so far is in the recording: its start and end in seconds, by its index, as the chunker cut it
    /// (before any silence is trimmed off what's sent). A file's subtitles are timed by them (WO-153). Positions only:
    /// nothing about the audio changes.
    /// </summary>
    public Dictionary<int, (double Start, double End)> ChunkTimes()
    {
        lock (_lock) return new Dictionary<int, (double Start, double End)>(_positions);
    }

    /// <summary>Notes where <paramref name="chunk"/> is in the recording. Under the lock.</summary>
    private void NotePosition(AudioChunk chunk) =>
        _positions[chunk.Index] = (chunk.StartTime, AudioFormat.Seconds(chunk.StartSample + chunk.Samples.Length));

    /// <summary>Per-chunk transcripts so far (for saving progress / history).</summary>
    public Dictionary<int, string> CompletedTranscripts()
    {
        lock (_lock)
        {
            return _results.Where(r => r.Value is ChunkState.Done).ToDictionary(r => r.Key, r => ((ChunkState.Done)r.Value).Text);
        }
    }

    /// <summary>
    /// How many chunks have their answer (or needed none), of how many in all; null until <see cref="Finish"/> has
    /// handed out the last one, since the total isn't known before.
    /// </summary>
    public (int Done, int Total)? TranscriptionProgress()
    {
        lock (_lock)
        {
            if (!_flushed) return null;
            return (_results.Values.Count(r => r.IsFinished), _results.Count);
        }
    }

    /// <summary>
    /// Where the chunks so far stand: answered (or needing none, or reused from the preset), failed, and handed out and
    /// still waiting. Unlike <see cref="TranscriptionProgress"/> it's there before <see cref="Finish"/>: a long recording
    /// read from a file is handed over a block at a time, held back while enough chunks are out, and stopped once they
    /// keep failing (see <see cref="FileTranscription"/>).
    /// </summary>
    public ChunkCounts ChunkCounts()
    {
        lock (_lock)
        {
            int answered = 0, failed = 0, outstanding = 0, limited = 0;
            foreach (var (index, state) in _results)
            {
                switch (state)
                {
                    case ChunkState.Done or ChunkState.SkippedSilence:
                        answered++;
                        break;
                    case ChunkState.Failed:
                        failed++;
                        if (_rateLimited.Contains(index)) limited++;
                        break;
                    default:
                        outstanding++;
                        break;
                }
            }
            return new ChunkCounts(answered, failed, outstanding, _refusals.Count, _failureStreak, limited);
        }
    }

    /// <summary>
    /// Stops a recording handed over a block at a time (a file) whose chunks keep failing, rather than reading the rest of
    /// it only to send requests that fail too: what's still out is cancelled, and the failure <see cref="Finish"/> would
    /// have thrown comes back, with the text so far. A dictation never stops this way.
    /// </summary>
    public PipelineFailure GiveUp()
    {
        Cancel();
        var (text, failed, lastError) = Snapshot();
        return new PipelineFailure(text, failed, lastError ?? "unknown", ErrorsOf(failed));
    }

    /// <summary>How many chunks' audio is still held (to be sent, or sent again in Finish's last round).</summary>
    internal int HeldChunkCount
    {
        get
        {
            lock (_lock) return _chunks.Count;
        }
    }

    /// <summary>What the requests so far used, one entry per successful request.</summary>
    public List<RequestUsage> Usages()
    {
        lock (_lock) return new List<RequestUsage>(_usages);
    }

    /// <summary>Usage of the requests the backup route answered (priced with the backup's model).</summary>
    public List<RequestUsage> BackupUsages()
    {
        lock (_lock) return new List<RequestUsage>(_backupUsages);
    }

    /// <summary>How many chunks the backup route transcribed.</summary>
    public int BackupChunkCount()
    {
        lock (_lock) return _answeredByBackup.Values.Count(usedBackup => usedBackup);
    }

    /// <summary>
    /// The chunks the model on this PC transcribed because the provider couldn't be reached (see
    /// <see cref="OfflineFallback"/>), in order. They cost nothing: their usage isn't in <see cref="Usages"/>.
    /// </summary>
    public List<int> OfflineChunks()
    {
        lock (_lock) return _answeredOffline.Order().ToList();
    }

    // MARK: - Private

    private bool IsCancelled
    {
        get { lock (_lock) return _cancelled; }
    }

    /// <summary>
    /// The recording has ended (<see cref="Finish"/> was called), so every chunk still out is holding up the text, or does as
    /// soon as the key comes up (<see cref="StopPressed"/>).
    /// </summary>
    private bool IsEnding
    {
        get { lock (_lock) return _finished || _stopPressedAt != null; }
    }

    private void Schedule(AudioChunk chunk)
    {
        ChunkState? preset = null;
        lock (_lock)
        {
            if (_results.TryGetValue(chunk.Index, out var existing) && existing is ChunkState.Done) preset = existing;
            else _chunks[chunk.Index] = chunk;
        }
        if (preset != null)
        {
            _observer?.Invoke(chunk.Index, preset);
            return;
        }
        Restart(chunk.Index);
    }

    private void Restart(int index, bool lastRound = false)
    {
        Monitor.Enter(_lock);
        if (!_chunks.TryGetValue(index, out var chunk))
        {
            Monitor.Exit(_lock);
            return;
        }
        if (AudioLevel.IsSilent(chunk.Samples) || chunk.Duration < 0.3 || IsOnlyThePauseBeforeRelease(chunk) || IsOnlyNoise(chunk))
        {
            _results[index] = new ChunkState.SkippedSilence();
            _chunks.Remove(index);
            Monitor.Exit(_lock);
            _observer?.Invoke(index, new ChunkState.SkippedSilence());
            return;
        }
        _results[index] = new ChunkState.Queued();
        _asked = true;
        var once = lastRound && _rateLimited.Contains(index);
        var token = _cancellation.Token;
        var task = Task.Run(async () =>
        {
            Outcome outcome;
            try
            {
                await _semaphore.WaitAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Record(index, new Outcome(new ChunkState.Failed(ApiException.Cancelled().Message), Permanent: true));
                return;
            }
            try
            {
                outcome = await Run(chunk, token, once: once).ConfigureAwait(false);
            }
            finally
            {
                _semaphore.Release();
            }
            Record(index, outcome);
        });
        _tasks[index] = task;
        Monitor.Exit(_lock);
        _observer?.Invoke(index, new ChunkState.Queued());
    }

    private void Record(int index, Outcome outcome)
    {
        lock (_lock)
        {
            _results[index] = outcome.State;
            // Only a failed chunk is sent again (in Finish's last round): the audio of the others can go, which keeps an
            // hour-long file from being held in memory as it's transcribed.
            if (outcome.State is not ChunkState.Failed) _chunks.Remove(index);
            if (outcome.Permanent) _permanentFailures.Add(index); else _permanentFailures.Remove(index);
            if (outcome.State is ChunkState.Done) _answeredByBackup[index] = outcome.Backup; else _answeredByBackup.Remove(index);
            if (outcome.State is ChunkState.Done && outcome.Offline) _answeredOffline.Add(index); else _answeredOffline.Remove(index);
            if (outcome.State is ChunkState.Done)
            {
                _failureStreak = 0;
                _refusals.Remove(index);
            }
            else if (outcome.State is ChunkState.Failed)
            {
                _failureStreak++;
            }
        }
        _observer?.Invoke(index, outcome.State);
        Announce();
        AnnounceSettled();
    }

    /// <summary>
    /// Called, on a background thread, with the transcript of the chunks that are final so far, from the first one up to
    /// the first still out, whenever it grows while recording (see <see cref="EarlyPolish"/>). Called one call at a time,
    /// never with an older transcript after a newer one; it mustn't call back into the pipeline. Set it before the first
    /// audio is appended.
    /// </summary>
    public Action<string>? OnSettled { get; set; }

    /// <summary>The transcript last passed to <see cref="OnSettled"/>, and its number, as for <see cref="Announce"/>.</summary>
    private string? _settled;
    private int _settledChanges;
    private int _settledUpTo;
    private readonly object _settledLock = new();

    private void AnnounceSettled()
    {
        if (OnSettled is not { } onSettled) return;
        string text;
        int number;
        lock (_lock)
        {
            if (_finished || _cancelled) return;
            var parts = new List<string>();
            for (var index = 0; _results.TryGetValue(index, out var state); index++)
            {
                if (state is ChunkState.Done done) parts.Add(done.Text);
                else if (state is not ChunkState.SkippedSilence) break;
            }
            text = TranscriptJoiner.Join(parts);
            if (text == (_settled ?? "")) return;
            _settled = text;
            number = ++_settledChanges;
        }
        lock (_settledLock)
        {
            if (number <= _settledUpTo) return;
            _settledUpTo = number;
            onSettled(text);
        }
    }

    /// <summary>Where the audio stops counting as speech: <see cref="ReleaseSeconds"/> before the end of what has been appended. Under the lock.</summary>
    private int ReleaseStart => _pauses.SampleCount - AudioFormat.SampleCount(ReleaseSeconds);

    /// <summary>
    /// The last chunk of a recording that was cut at a pause, holding nothing but the rest of that pause and the key's
    /// click: nothing to send (models make text up from noise). Called under the lock.
    /// </summary>
    private bool IsOnlyThePauseBeforeRelease(AudioChunk chunk) =>
        chunk.Index > 0 && chunk.Index == _tailIndex
        && !VoiceActivity.ContainsSpeech(chunk.Samples, AudioFormat.SampleCount(ReleaseSeconds), _stopPressedAt - chunk.StartSample);

    /// <summary>
    /// A chunk of a long silence in the middle of a dictation, holding nothing but the room's even noise: nothing to send
    /// either. Not while nothing before it was sent: then it may be all there is, and the model decides. Called under the lock.
    /// </summary>
    private bool IsOnlyNoise(AudioChunk chunk) =>
        _results.Any(result => result.Key < chunk.Index && result.Value is not ChunkState.SkippedSilence)
        && VoiceActivity.IsSteadyNoise(chunk.Samples);

    // MARK: - Speculative tail

    /// <summary>Whether anything was said since <paramref name="speculation"/>'s audio, the key's clicks aside. Under the lock.</summary>
    private bool SpeechSince(Speculation speculation) =>
        _pauses.SpeechAfter(speculation.End, before: ReleaseStart, pressedAt: _stopPressedAt);

    /// <summary>
    /// After new audio: drops the speculation if the speaker has spoken since it started, and starts one when they have
    /// been quiet for <see cref="PauseSeconds"/> after speaking. Called under the lock. Sound in the last
    /// <see cref="ReleaseSeconds"/> doesn't drop it yet: it may be the key's click, which <see cref="Finish"/> leaves out too.
    /// </summary>
    private void UpdateSpeculation()
    {
        if (_speculation is { } current)
        {
            if (!SpeechSince(current)) return;
            DropSpeculation();
        }
        if (_pauses.LastSpeechEnd(_stopPressedAt) is not { } lastSpeech
            || _pauses.SampleCount - lastSpeech < AudioFormat.SampleCount(PauseSeconds)) return;
        // It would only wait, and add to what the provider counts; once that has passed, the pause may still be on.
        if (_client.IsHeldBack(_options)) return;
        if (_chunker.Peek() is not { } chunk || chunk.Duration < 0.3 || AudioLevel.IsSilent(chunk.Samples)) return;
        if (_results.TryGetValue(chunk.Index, out var existing) && existing is ChunkState.Done) return;

        var speculation = new Speculation(chunk, CancellationTokenSource.CreateLinkedTokenSource(_cancellation.Token));
        var token = speculation.Cancel.Token;
        _asked = true;
        speculation.Task = Task.Run(async () =>
        {
            try
            {
                await _semaphore.WaitAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return new Outcome(new ChunkState.Failed(ApiException.Cancelled().Message), Permanent: true);
            }
            try
            {
                return await Run(chunk, token, report: false).ConfigureAwait(false);
            }
            finally
            {
                _semaphore.Release();
            }
        }, CancellationToken.None);
        _speculation = speculation;
        // Queued rather than run inline, so it never runs under the lock.
        speculation.Task.ContinueWith(_ => Announce(), TaskScheduler.Default);
    }

    /// <summary>Cancels the speculation (the speaker went on). Called under the lock.</summary>
    private void DropSpeculation()
    {
        _speculation?.Cancel.Cancel();
        _speculation = null;
    }

    /// <summary>Makes the speculation's request the tail's, as if the tail had been sent when the pause began. Called under the lock.</summary>
    private void Adopt(AudioChunk tail, Speculation speculation)
    {
        TailWasSpeculative = true;
        // Retries (the final round) send the tail itself.
        _chunks[tail.Index] = tail;
        _results[tail.Index] = new ChunkState.Queued();
        _tasks[tail.Index] = Task.Run(async () =>
        {
            var outcome = await speculation.Task.ConfigureAwait(false);
            Record(tail.Index, outcome);
        });
    }

    /// <summary>Tells <c>onSpeculation</c> when the transcript the recording would give if it ended now changes.</summary>
    private void Announce()
    {
        if (_onSpeculation == null) return;
        string? text;
        int number;
        lock (_lock)
        {
            if (_finished || _cancelled) return;
            text = SpeculativeTranscript();
            if (text == _announced) return;
            _announced = text;
            number = ++_announcements;
        }
        // Changes are numbered in order under the lock, but two threads can get from there to here the other way round: a
        // change a newer one overtook is stale, and passing it on would leave the caller cleaning up the wrong text.
        lock (_announceLock)
        {
            if (number <= _announcedUpTo) return;
            _announcedUpTo = number;
            _onSpeculation(text);
        }
    }

    /// <summary>The whole transcript with the speculation as the tail, once it and every chunk before it are done. Under the lock.</summary>
    private string? SpeculativeTranscript()
    {
        if (_speculation is not { Task.IsCompletedSuccessfully: true } speculation
            || speculation.Task.Result.State is not ChunkState.Done tail) return null;
        var parts = new List<string>();
        for (var index = 0; index < speculation.Chunk.Index; index++)
        {
            switch (_results.GetValueOrDefault(index))
            {
                case ChunkState.Done done:
                    parts.Add(done.Text);
                    break;
                case ChunkState.SkippedSilence:
                    break;
                default:
                    return null;
            }
        }
        parts.Add(tail.Text);
        return TranscriptJoiner.Join(parts);
    }

    // MARK: - Requests

    /// <param name="report">False for a speculative tail: nothing is waiting on it yet, so the observer isn't told.</param>
    /// <param name="once">A single attempt, with no retries.</param>
    private async Task<Outcome> Run(AudioChunk chunk, CancellationToken token, bool report = true, bool once = false)
    {
        if (token.IsCancellationRequested) return new Outcome(new ChunkState.Failed(ApiException.Cancelled().Message), Permanent: true);
        if (report) _observer?.Invoke(chunk.Index, new ChunkState.Transcribing(1));
        var whole = chunk;
        if (_trimSilence) chunk = chunk.Trimmed();
        try
        {
            var (result, route) = await Transcribe(chunk, token, report, once).ConfigureAwait(false);
            NoteUsage(result, route);
            (var text, route) = await Checked(result.Text, route, whole, chunk, token, report).ConfigureAwait(false);
            return new Outcome(new ChunkState.Done(text), Permanent: false, Backup: route == Answerer.Backup,
                               Offline: route == Answerer.Offline);
        }
        catch (Exception error)
        {
            var apiError = ApiException.From(error);
            lock (_lock)
            {
                if (apiError.RefusesEveryRequest) _refusals.Add(chunk.Index);
                if (apiError.IsRateLimit) _rateLimited.Add(chunk.Index); else _rateLimited.Remove(chunk.Index);
                if (!apiError.IsCancelled) _lastErrors[chunk.Index] = apiError;
            }
            return new Outcome(new ChunkState.Failed(apiError.Message), Permanent: !apiError.IsRetryable);
        }
    }

    /// <summary>The model on this PC bills nothing: its chunks cost nothing at the provider's price.</summary>
    private void NoteUsage(TranscriptionResult result, Answerer route)
    {
        if (result.Usage is not { } usage || route == Answerer.Offline) return;
        lock (_lock) (route == Answerer.Backup ? _backupUsages : _usages).Add(usage);
    }

    /// <summary>How long a second answer may take, besides half the audio's length: the first one is there, and the text waits.</summary>
    private const double SecondAnswerSeconds = 8;
    /// <summary>
    /// Blank answers a second request confirmed, after which the others are believed (a recording of music, say). Under the
    /// lock.
    /// </summary>
    private int _confirmedBlanks;
    private const int MaxConfirmedBlanks = 2;

    /// <summary>
    /// A provider's answer to a chunk, if it's believable for its audio (see <see cref="AnswerCheck"/>). One that isn't is
    /// asked for once more: a blank one on the other route where there is one, the vocabulary read back on the same one
    /// without it. What goes wrong with the second request leaves the first answer.
    /// </summary>
    /// <param name="whole">The chunk as recorded, where <paramref name="chunk"/>, what was sent, is without the silence around it.</param>
    private async Task<(string Text, Answerer Route)> Checked(string answer, Answerer route, AudioChunk whole, AudioChunk chunk,
                                                              CancellationToken token, bool report)
    {
        if (route == Answerer.Offline || _client is OnDeviceTranscriber) return (answer, route);
        var asked = RequestRoute(route);
        var hints = (asked.Client as ApiClient)?.PromptedTerms(asked.Options) ?? [];
        if (!AnswerCheck.IsBlank(answer) && !AnswerCheck.IsKnownInvention(answer) && !AnswerCheck.IsHintEcho(answer, hints)) return (answer, route);
        var evidence = AnswerCheck.EvidenceIn(whole.Samples);
        var first = AnswerCheck.WithoutInvention(answer, evidence);
        if (AnswerCheck.DoubtOf(first, hints, evidence) is not { } doubt) return (first, route);
        if (doubt == AnswerCheck.Doubt.Blank)
        {
            lock (_lock)
            {
                if (_confirmedBlanks >= MaxConfirmedBlanks) return (first, route);
            }
        }
        // Nothing waits on a speculative tail, and most are dropped as the speaker goes on: only once it's the last chunk.
        if (!report) await _recordingEnded.Task.WaitAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();

        var again = doubt == AnswerCheck.Doubt.HintEcho || _backup is null ? route
            : route == Answerer.Backup ? Answerer.Primary : Answerer.Backup;
        var (client, options) = RequestRoute(again);
        // A prompt can be what silenced the model, too.
        if (client is ApiClient api && api.PromptedTerms(options).Count > 0) options = options with { Vocabulary = null };
        TranscriptionResult result;
        try
        {
            result = await Timeouts.WithTimeout(SecondAnswerSeconds + chunk.Duration / 2,
                                                ct => Attempt(client, options, chunk, ct, report: false, new RetryPolicy(MaxAttempts: 1)),
                                                token).ConfigureAwait(false);
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            return (first, route);
        }
        NoteUsage(result, again);
        var second = AnswerCheck.WithoutInvention(result.Text, evidence);
        var takes = AnswerCheck.TakesSecond(second, first, doubt, evidence);
        NetLog.Write($"stt chunk {chunk.Index}: asked again ({(doubt == AnswerCheck.Doubt.Blank ? "blank" : "hintEcho")}), "
                     + (takes ? "second answer used" : "first answer kept"));
        if (takes) return (second, again);
        if (doubt == AnswerCheck.Doubt.Blank)
        {
            lock (_lock) _confirmedBlanks++;
        }
        return (first, route);
    }

    private TranscriptionRoute RequestRoute(Answerer route) =>
        route == Answerer.Backup && _backup is { } backup ? backup : new TranscriptionRoute(_client, _options);

    private Task<TranscriptionResult> Attempt(ISpeechTranscriber client, TranscriptionOptions options, AudioChunk chunk, CancellationToken token,
                                              bool report, RetryPolicy? policy = null, bool once = false)
    {
        policy ??= ProviderPolicy;
        return client.TranscribeDetailedWithRetry(
            chunk.Samples, options, once ? policy with { MaxAttempts = 1, WaitsOutLimits = false } : policy,
            onRetry: (attempt, error) =>
            {
                if (Environment.GetEnvironmentVariable("OPENTYPELESS_DEBUG") != null)
                {
                    Console.Error.WriteLine($"  chunk {chunk.Index} attempt {attempt} failed: {error}");
                }
                if (error.IsRateLimit) NoteHeldBack(chunk);
                if (report) _observer?.Invoke(chunk.Index, new ChunkState.Transcribing(attempt + 1));
            },
            cancellationToken: token);
    }

    /// <summary>
    /// The policy, and with the model on this PC to take over, no more retries once they can't help (see
    /// <see cref="OfflineFallback.TakesOver"/>).
    /// </summary>
    private RetryPolicy ProviderPolicy
    {
        get
        {
            if (_offline is not { } offline) return _policy;
            var stopsEarly = _policy.StopsEarly;
            var ready = _offlineReady;
            return _policy with
            {
                StopsEarly = failure => stopsEarly?.Invoke(failure) == true
                                        || OfflineFallback.TakesOver(failure, retriesLeft: true, networkDown: offline.NetworkDown(), ready: ready),
            };
        }
    }

    /// <summary>
    /// One chunk. With the model on this PC to stand in (see <see cref="OfflineFallback"/>), on it while the network is
    /// down or once the dictation has gone over to it, and on it too when the provider can't be reached for it: the rest
    /// of the dictation then goes there too, without waiting on the network again.
    /// </summary>
    private async Task<(TranscriptionResult Result, Answerer Route)> Transcribe(AudioChunk chunk, CancellationToken token, bool report, bool once)
    {
        if (_offline is not { } offline) return await TranscribeOnProvider(chunk, token, report, once).ConfigureAwait(false);
        bool switched;
        lock (_lock) switched = _switchedOffline;
        if (!OfflineFallback.SkipsProvider(switched, offline.NetworkDown(), _offlineReady))
        {
            try
            {
                return await TranscribeOnProvider(chunk, token, report, once).ConfigureAwait(false);
            }
            catch (Exception failure) when (!token.IsCancellationRequested
                                            && OfflineFallback.TakesOver(ApiException.From(failure), retriesLeft: false,
                                                                         networkDown: offline.NetworkDown(), ready: _offlineReady))
            {
                if (Environment.GetEnvironmentVariable("OPENTYPELESS_DEBUG") != null)
                {
                    Console.Error.WriteLine($"  chunk {chunk.Index}: provider unreachable ({ApiException.From(failure)}), recognised on this PC");
                }
            }
        }
        lock (_lock) _switchedOffline = true;
        // The model's own policy: it doesn't retry (see OnDeviceTranscriber).
        var result = await Attempt(offline.Transcriber, offline.Options, chunk, token, report, _policy).ConfigureAwait(false);
        return (result, Answerer.Offline);
    }

    /// <summary>
    /// One chunk, on the primary route; with a backup route, the backup is asked too once the primary has failed, or is
    /// late (see <see cref="TranscriptionLatency"/>, and <see cref="RaceSeconds"/> for a chunk sent after the recording
    /// ended) and the recording has ended, and whichever answers first is used; the other is cancelled.
    /// </summary>
    private async Task<(TranscriptionResult Result, Answerer Route)> TranscribeOnProvider(AudioChunk chunk, CancellationToken token, bool report,
                                                                                                 bool once)
    {
        var clock = Stopwatch.StartNew();
        if (_client.IsHeldBack(_options)) NoteHeldBack(chunk);
        if (_backup is not { } backup)
        {
            var only = await Attempt(_client, _options, chunk, token, report, once: once).ConfigureAwait(false);
            RecordLatency(clock.Elapsed.TotalSeconds, chunk);
            return (only, Answerer.Primary);
        }
        using var race = CancellationTokenSource.CreateLinkedTokenSource(token);
        // With another route to ask, no rate limit of this one's is waited out longer than a dictation's.
        var policy = ProviderPolicy;
        if (policy.WaitsOutLimits)
        {
            policy = policy with { WaitsOutLimits = false, LongestWait = Math.Min(policy.LongestWait, new RetryPolicy().LongestWait) };
        }
        // Each on the thread pool, so neither can hold up the other (or the timer) before its first await.
        var primary = Task.Run(() => Attempt(_client, _options, chunk, race.Token, report, policy, once), CancellationToken.None);
        var late = Late(HedgeDelay(chunk), race.Token);
        Task<TranscriptionResult>? second = null;
        Exception? primaryError = null;
        var backupFailed = false;
        var pending = new List<Task> { primary, late };
        try
        {
            while (pending.Count > 0)
            {
                var done = await Task.WhenAny(pending).ConfigureAwait(false);
                pending.Remove(done);
                var askBackup = false;
                if (done == late)
                {
                    askBackup = primaryError == null && !late.IsCanceled;
                }
                else if (done == primary)
                {
                    if (primary.IsCompletedSuccessfully)
                    {
                        RecordLatency(clock.Elapsed.TotalSeconds, chunk);
                        return (primary.Result, Answerer.Primary);
                    }
                    var error = primary.Exception?.InnerException ?? ApiException.Cancelled();
                    if (ApiException.From(error).IsCancelled || backupFailed) ExceptionDispatchInfo.Throw(error);
                    primaryError = error;
                    askBackup = true;
                }
                else if (done == second)
                {
                    if (second.IsCompletedSuccessfully) return (second.Result, Answerer.Backup);
                    backupFailed = true;
                    if (primaryError != null) ExceptionDispatchInfo.Throw(primaryError);
                }
                if (askBackup && second == null)
                {
                    second = Task.Run(() => Attempt(backup.Client, backup.Options, chunk, race.Token, report, once: once), CancellationToken.None);
                    pending.Add(second);
                }
            }
            throw primaryError ?? ApiException.Cancelled();
        }
        finally
        {
            // Stops whichever request lost, and the timer.
            race.Cancel();
        }
    }

    /// <summary>
    /// Completes once a chunk has been out for <paramref name="seconds"/> and the recording has ended. While the user
    /// is still talking nothing waits on the chunk yet, so the backup isn't worth paying for; once the recording ends,
    /// a chunk that is late by then is asked of the backup at once.
    /// </summary>
    private async Task Late(double seconds, CancellationToken token)
    {
        if (seconds > 0) await Task.Delay(TimeSpan.FromSeconds(seconds), token).ConfigureAwait(false);
        await _recordingEnded.Task.WaitAsync(token).ConfigureAwait(false);
    }

    /// <summary>
    /// How long the primary route has for a chunk before the backup is asked too: nothing for a short chunk sent once the
    /// recording has ended (see <see cref="RaceSeconds"/>), or while the key that ends it is down (the backup is asked at the
    /// release then, see <see cref="Late"/>), or while its provider has asked to be left alone, else until it's late.
    /// </summary>
    private double HedgeDelay(AudioChunk chunk) =>
        (IsEnding && chunk.Duration <= RaceSeconds) || _client.IsHeldBack(_options) ? 0 : _latency.HedgeDelay(chunk.Duration);

    private void NoteHeldBack(AudioChunk chunk)
    {
        lock (_lock) _heldBack.Add(chunk.Index);
    }

    private void RecordLatency(double seconds, AudioChunk chunk)
    {
        lock (_lock)
        {
            if (_heldBack.Contains(chunk.Index)) return;
        }
        _latency.Record(seconds, chunk.Duration);
    }

    private async Task WaitForAll()
    {
        while (true)
        {
            List<Task> pending;
            lock (_lock)
            {
                pending = _tasks.Where(t => !(_results.TryGetValue(t.Key, out var r) && r.IsFinished)).Select(t => t.Value).ToList();
            }
            if (pending.Count == 0) return;
            try
            {
                await Task.WhenAll(pending).ConfigureAwait(false);
            }
            catch
            {
                // Chunk tasks record their own failures; nothing escapes them in normal operation.
            }
            lock (_lock)
            {
                // A task that ended without recording a result (e.g. an observer threw) counts as a transient failure.
                foreach (var (index, task) in _tasks)
                {
                    if (task.IsCompleted && !(_results.TryGetValue(index, out var r) && r.IsFinished))
                    {
                        _results[index] = new ChunkState.Failed(task.Exception?.InnerException?.Message ?? "unknown");
                    }
                }
            }
        }
    }

    private List<int> FailedIndices()
    {
        lock (_lock)
        {
            return _results.Where(r => r.Value is ChunkState.Failed).Select(r => r.Key).Order().ToList();
        }
    }

    private List<ApiException> ErrorsOf(List<int> failed)
    {
        // One that isn't known is as good as one that can't be mended.
        lock (_lock) return failed.Select(index => _lastErrors.GetValueOrDefault(index) ?? ApiException.BadResponse("unknown")).ToList();
    }

    private (string Text, List<int> Failed, string? LastError) Snapshot()
    {
        lock (_lock)
        {
            var parts = new List<string>();
            var failed = new List<int>();
            string? lastError = null;
            foreach (var index in _results.Keys.Order())
            {
                switch (_results[index])
                {
                    case ChunkState.Done done:
                        parts.Add(done.Text);
                        break;
                    case ChunkState.Failed f:
                        failed.Add(index);
                        lastError = f.Message;
                        break;
                }
            }
            return (TranscriptJoiner.Join(parts), failed, lastError);
        }
    }
}
