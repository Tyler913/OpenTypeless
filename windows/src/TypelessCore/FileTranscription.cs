using System.Text.Json;
using System.Text.Json.Serialization;

namespace TypelessCore;

/// <summary>
/// Where a History entry's audio came from. Stored as <c>source</c> in session.json, only for a file: a record without one
/// (every dictation, and everything saved before files could be transcribed) is a dictation, and a value this version
/// doesn't know reads as a dictation too (see <see cref="RecordSourceConverter"/>), rather than losing the whole record.
/// </summary>
public enum RecordSource { Dictation, File }

/// <summary>Writes <see cref="RecordSource"/> as "dictation" or "file", as macOS does; anything else reads as a dictation.</summary>
public sealed class RecordSourceConverter : JsonConverter<RecordSource>
{
    public override RecordSource Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
        {
            reader.Skip();
            return RecordSource.Dictation;
        }
        return reader.TokenType == JsonTokenType.String && reader.GetString() == "file" ? RecordSource.File : RecordSource.Dictation;
    }

    public override void Write(Utf8JsonWriter writer, RecordSource value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value == RecordSource.File ? "file" : "dictation");
}

/// <summary>
/// Transcribing an audio or video file (a voice memo, a meeting, a video) with the pipeline dictation uses: chunked at
/// pauses, each chunk retried and backed up, then optionally cleaned up in parts, never pasted. The file is decoded into
/// the record's recording first, so History's Re-transcribe works as it does for a dictation; then the recording is handed
/// to the pipeline a block at a time from disk, so an hour of it (about 115 MB) is never all in memory.
///
/// A file mustn't get in the way of dictating: it's transcribed with fewer requests at once than a dictation uses, no new
/// audio is handed out while a dictation is under way, and its clean-up sends a few parts at a time.
/// </summary>
public static class FileTranscription
{
    /// <summary>Speech-to-text requests out at once for a file (a dictation has 3 of its own).</summary>
    public const int MaxConcurrentRequests = 2;
    /// <summary>
    /// Chunks handed to the pipeline and still waiting for their transcript before more audio is read: enough to keep
    /// <see cref="MaxConcurrentRequests"/> busy, few enough that only a minute or two of audio sits in memory.
    /// </summary>
    public const int MaxOutstandingChunks = 4;
    /// <summary>Clean-up parts out at once (a dictation sends all of its parts together; a long file's transcript has dozens).</summary>
    public const int CleanUpConcurrency = 2;
    /// <summary>How much of the recording is read from disk at a time.</summary>
    public const double BlockSeconds = 10;
    /// <summary>
    /// How often the transcripts so far are saved while a file is transcribed, in seconds: if the app quits, a retry only
    /// sends what wasn't transcribed yet.
    /// </summary>
    public const double SaveInterval = 20;

    /// <summary>
    /// How many chunks may be out before more audio is handed over: none while a dictation is under way, so a file never
    /// competes with it for more than the requests it already has out.
    /// </summary>
    public static int OutstandingLimit(bool dictating) => dictating ? 0 : MaxOutstandingChunks;

    /// <summary>
    /// Connections a file's requests may open to one host. They have a client of their own
    /// (<see cref="ApiClient.ForFiles"/>), so a long upload or clean-up of a file never makes a dictation's requests wait
    /// for a connection.
    /// </summary>
    public const int MaxConnectionsPerHost = 3;
    /// <summary>
    /// After this many chunks in a row fail (each after its own retries), a file stops: the provider is down or refusing,
    /// and reading on would only send requests that fail too, and keep their audio for a last round.
    /// </summary>
    public const int MaxConsecutiveFailures = 3;
    /// <summary>How often a file waiting for its chunks (or for a dictation to end) looks again, in milliseconds.</summary>
    public const int PollMilliseconds = 200;

    /// <summary>
    /// How a file's requests are tried again. Nobody is waiting at a text field, and giving up after a dictation's 20 s left an
    /// hour's file half done for a limit of so many requests a minute: a rate limit is waited out for up to five minutes a
    /// chunk, with the file's progress showing and Cancel at hand. A longer one (a day's allowance) fails at once.
    /// </summary>
    public static RetryPolicy RetryPolicy { get; } = new(LongestWait: 300, WaitsOutLimits: true);
    /// <summary>
    /// The same for the parts of its clean-up, which would otherwise go in as spoken, here and there in a long text. Not while
    /// there's no network at all: the transcript is there to read, and clean-up can be asked for again.
    /// </summary>
    public static RetryPolicy CleanUpPolicy { get; } = PartRequest.DictationPolicy with { LongestWait = 300, WaitsOutLimits = true };

    /// <summary>
    /// Whether a file should stop handing out audio: the provider turned a chunk down as it would any request (bad key, no
    /// credit, no such model), its rate limit outlasted <see cref="RetryPolicy"/>, or <see cref="MaxConsecutiveFailures"/>
    /// chunks in a row failed. Only a file stops early; a dictation has no more audio to hold back, and Finish gives its
    /// failed chunks another round.
    /// </summary>
    public static bool ShouldGiveUp(ChunkCounts counts) =>
        counts.Refused > 0 || counts.Limited > 0 || counts.FailureStreak >= MaxConsecutiveFailures;

    /// <summary>
    /// Hands a recording to <paramref name="pipeline"/> a block at a time from disk, holding back while enough chunks are
    /// out (or while <paramref name="dictating"/> says a dictation is under way), and stopping with the
    /// <see cref="PipelineFailure"/> so far once its chunks keep failing (<see cref="ShouldGiveUp"/>); then waits for the
    /// transcript. Cancelling <paramref name="token"/> cancels the pipeline.
    /// </summary>
    public static async Task<string> Feed(WavFileReader reader, TranscriptionPipeline pipeline, Func<bool> dictating,
                                          CancellationToken token = default)
    {
        using var registration = token.Register(pipeline.Cancel);
        var block = AudioFormat.SampleCount(BlockSeconds);
        while (reader.Read(block) is { } samples)
        {
            while (true)
            {
                var counts = pipeline.ChunkCounts();
                if (ShouldGiveUp(counts)) throw pipeline.GiveUp();
                if (counts.Outstanding < OutstandingLimit(dictating())) break;
                await Task.Delay(PollMilliseconds, token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            pipeline.Append(samples);
        }
        return await pipeline.Finish().ConfigureAwait(false);
    }

    /// <summary>Room a file's recording needs on disk: 32 KB a second of 16 kHz 16-bit audio, and 64 MB to spare.</summary>
    public static long RequiredBytes(double seconds) => (long)(Math.Max(0, seconds) * AudioFormat.SampleRate * 2) + 64L * 1_048_576;

    /// <summary>
    /// Whether the transcripts saved with a file's recording can stand in for this run's. They're reused by chunk index, so
    /// only when it's cut into the same chunks again, and when they were heard in the <paramref name="language"/> set now. A
    /// file from before that was saved (null) is taken to have been: most never change it, and an hour's file would be paid
    /// for again.
    /// </summary>
    public static bool ReusesTranscripts(int? layout, string? savedLanguage, string language) =>
        layout == Chunker.Layout && (savedLanguage ?? language) == language;

    /// <summary>
    /// Whether <paramref name="text"/> is only what the saved segments come to, the start of a run that goes on from them,
    /// rather than a transcript of its own: one of those becomes an earlier version before anything takes its place.
    /// </summary>
    public static bool IsStart(string text, IReadOnlyDictionary<int, string> chunkTexts) =>
        text.Length == 0 || text == TranscriptJoiner.Join(chunkTexts.OrderBy(pair => pair.Key).Select(pair => pair.Value));

    /// <summary>
    /// <paramref name="seconds"/> as a file of <paramref name="fileBytes"/> gives its own length; 0 (not known) when that can't
    /// be: nothing at all, or so long that a second of it would be under <see cref="LeastBytesPerSecond"/>. A damaged or
    /// unfinished file can say it lasts for weeks, and would be turned down for want of disk space.
    /// </summary>
    public static double BelievableSeconds(double seconds, long fileBytes)
    {
        if (!double.IsFinite(seconds) || seconds <= 0 || (fileBytes > 0 && seconds * LeastBytesPerSecond > fileBytes)) return 0;
        // With no size to hold it against, a year at most: past that the numbers worked out from it overflow.
        return Math.Min(seconds, 366 * 24 * 3600);
    }

    /// <summary>Less than any speech takes: the lowest rates phones and radios use are some 600 bytes a second.</summary>
    internal const double LeastBytesPerSecond = 100;

    /// <summary>
    /// What a record still processing at launch says: the app quit mid-way. A file quit while it was still being read (no
    /// recording yet) has to be transcribed again from the file; anything else can be retried from its recording.
    /// </summary>
    public static string InterruptedMessage(bool isFile, bool hasAudio) => isFile && !hasAudio
        ? L("上次运行中断，文件还没读完，请重新转写这个文件", "Interrupted last time while reading the file — transcribe the file again")
        : L("上次运行中断（音频已保存，可重试）", "Interrupted last time (audio saved — you can retry)");

    /// <summary>
    /// What transcribing <paramref name="seconds"/> of audio should cost at <paramref name="price"/>, in USD; null when the
    /// model has no per-minute price (one billed by the token, or no price entered) or the length isn't known. Silence
    /// isn't sent, so it's a ceiling.
    /// </summary>
    public static double? EstimatedCost(double seconds, ModelPrice? price) =>
        price?.PerMinute is { } perMinute && seconds > 0 ? seconds / 60 * perMinute : null;

    /// <summary>
    /// Where a file being transcribed has got to. Kept in memory only: a file still under way when the app quits shows as
    /// interrupted at the next launch, like a dictation.
    /// </summary>
    public abstract record Progress
    {
        /// <summary>Waiting for the file before it.</summary>
        public sealed record Queued : Progress;
        /// <summary>Being read into the recording; how far, 0…1 (null when its length isn't known).</summary>
        public sealed record Reading(double? Part) : Progress;
        public sealed record Transcribing(int Done, int Total) : Progress;
        public sealed record CleaningUp : Progress;

        /// <summary>"Reading the file… 40%", "Transcribing 3/12 segments"</summary>
        public string Label => this switch
        {
            Reading { Part: { } part } => L($"正在读取文件… {Percent(part)}%", $"Reading the file… {Percent(part)}%"),
            Reading => L("正在读取文件…", "Reading the file…"),
            Transcribing t => L($"正在转写 {t.Done}/{t.Total} 段", $"Transcribing {t.Done}/{t.Total} segments"),
            CleaningUp => L("正在整理…", "Cleaning up…"),
            _ => L("排队中…", "Waiting…"),
        };

        /// <summary>How far along a progress bar is, 0…1; null when there's nothing to measure (it spins instead).</summary>
        public double? Fraction => this switch
        {
            Reading { Part: { } part } => Math.Clamp(part, 0, 1),
            Transcribing { Total: > 0 } t => Math.Min((double)t.Done / t.Total, 1),
            _ => null,
        };

        private static int Percent(double part) => (int)Math.Round(Math.Clamp(part, 0, 1) * 100, MidpointRounding.AwayFromZero);
    }

    /// <summary>Whether <paramref name="error"/> (or one it wraps) says the disk is full.</summary>
    public static bool IsDiskFull(Exception error)
    {
        for (var e = error; e != null; e = e.InnerException)
        {
            // ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL and ERROR_DISK_QUOTA_EXCEEDED as HRESULTs, and STG_E_MEDIUMFULL.
            if (e.HResult is unchecked((int)0x80070070) or unchecked((int)0x80070027) or unchecked((int)0x8007050F)
                or unchecked((int)0x80030070)) return true;
        }
        return false;
    }
}

/// <summary>Why a file couldn't be transcribed, as History shows it on the record.</summary>
public sealed class FileTranscriptionException : Exception
{
    /// <summary><c>NoSound</c>: an audio track with nothing in it. <c>Protected</c>: copy-protected (DRM).</summary>
    public enum Kind { NotFound, PermissionDenied, Unsupported, NoAudioTrack, NoSound, Protected, DiskFull, WriteFailed }

    public Kind Reason { get; }
    /// <summary>For <see cref="Kind.Unsupported"/>, what the system said when that says more; for <see cref="Kind.WriteFailed"/>, why.</summary>
    public string? Detail { get; }

    public FileTranscriptionException(Kind reason, string? detail = null, Exception? inner = null) : base(detail, inner)
    {
        Reason = reason;
        Detail = detail;
    }

    public override string Message => Reason switch
    {
        Kind.NotFound => L("找不到这个文件（可能已被移动或删除）", "The file can't be found (it may have been moved or deleted)"),
        Kind.PermissionDenied => L("没有读取这个文件的权限", "No permission to read this file"),
        Kind.Unsupported when Detail is { } detail => L($"无法读取这个文件：已损坏，或是不支持的格式（{detail}）",
                                                        $"Can't read this file: it's damaged or in a format that isn't supported ({detail})"),
        Kind.Unsupported => L("无法读取这个文件：已损坏，或是不支持的格式", "Can't read this file: it's damaged or in a format that isn't supported"),
        Kind.NoAudioTrack => L("这个文件里没有音轨", "This file has no audio track"),
        Kind.NoSound => L("这个文件的音轨是空的", "This file's audio track is empty"),
        Kind.Protected => L("这个文件有版权保护（DRM），无法读取", "This file is copy-protected (DRM), so it can't be read"),
        Kind.DiskFull => L("磁盘空间不足，无法保存音频", "Not enough disk space to save the audio"),
        _ => L("无法保存音频：", "Can't save the audio: ") + Detail,
    };

    /// <summary>A failure to write the recording.</summary>
    public static FileTranscriptionException Writing(Exception error) =>
        error as FileTranscriptionException
        ?? (FileTranscription.IsDiskFull(error)
            ? new FileTranscriptionException(Kind.DiskFull, inner: error)
            : new FileTranscriptionException(Kind.WriteFailed, error.Message, error));

    /// <summary>
    /// A failure to open or decode the file: a missing file and a refused one say so; anything else is taken for a damaged
    /// or unsupported file.
    /// </summary>
    public static FileTranscriptionException Reading(Exception error) => error switch
    {
        FileTranscriptionException known => known,
        FileNotFoundException or DirectoryNotFoundException => new FileTranscriptionException(Kind.NotFound, inner: error),
        UnauthorizedAccessException => new FileTranscriptionException(Kind.PermissionDenied, inner: error),
        // The same, as the HRESULTs Windows Runtime calls throw: ERROR_FILE_NOT_FOUND, ERROR_PATH_NOT_FOUND, E_ACCESSDENIED.
        _ when error.HResult is unchecked((int)0x80070002) or unchecked((int)0x80070003) => new FileTranscriptionException(Kind.NotFound, inner: error),
        _ when error.HResult == unchecked((int)0x80070005) => new FileTranscriptionException(Kind.PermissionDenied, inner: error),
        _ => new FileTranscriptionException(Kind.Unsupported, inner: error),
    };
}
