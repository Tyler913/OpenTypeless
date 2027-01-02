using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.UI.Dispatching;
using OpenTypeless.Audio;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary><c>Cancelled</c>: stopped with Esc after <see cref="TypelessCore.CancelPolicy.KeepAfterSeconds"/>, transcribed but not inserted, kept for a day.</summary>
public enum DictationStatus { Recording, Processing, Done, PolishFailed, Failed, Cancelled }

public static class DictationStatusExtensions
{
    public static HistoryPruning.Kind PruningKind(this DictationStatus status) => status switch
    {
        DictationStatus.Recording or DictationStatus.Processing => HistoryPruning.Kind.InProgress,
        DictationStatus.Done or DictationStatus.PolishFailed => HistoryPruning.Kind.Finished,
        DictationStatus.Failed => HistoryPruning.Kind.Failed,
        _ => HistoryPruning.Kind.Cancelled,
    };

    /// <summary>As stored in session.json, the same as macOS: "done", "polishFailed", …</summary>
    public static string RawValue(this DictationStatus status) => status switch
    {
        DictationStatus.Recording => "recording",
        DictationStatus.Processing => "processing",
        DictationStatus.Done => "done",
        DictationStatus.PolishFailed => "polishFailed",
        DictationStatus.Cancelled => "cancelled",
        _ => "failed",
    };
}

/// <summary>One dictation. Stored as <c>Sessions\&lt;id&gt;\session.json</c> next to its <c>audio.wav</c>, same schema as macOS.</summary>
public sealed class DictationRecord
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("date")][JsonConverter(typeof(Iso8601Converter))] public DateTimeOffset Date { get; init; }
    [JsonPropertyName("duration")] public double Duration { get; set; }
    [JsonPropertyName("status")][JsonConverter(typeof(StatusConverter))] public DictationStatus Status { get; set; } = DictationStatus.Recording;
    [JsonPropertyName("rawText")] public string RawText { get; set; } = "";
    [JsonPropertyName("polishedText")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PolishedText { get; set; }
    /// <summary>What went in when snippets changed the final text (see SnippetExpander); null when the final text went in as it was.</summary>
    [JsonPropertyName("insertedText")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? InsertedText { get; set; }
    [JsonPropertyName("error")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Error { get; set; }
    /// <summary>
    /// Why it failed, while that's something time can mend, and how often it was sent again by itself (see
    /// <see cref="AutoRetry"/>). Null for anything else, and for an entry from before this was kept: those wait for
    /// Re-transcribe.
    /// </summary>
    [JsonPropertyName("failure")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public AutoRetry.Mark? Failure { get; set; }
    /// <summary>Whether a file is to be cleaned up, as chosen when it was last asked for; null for a dictation, and before it was kept.</summary>
    [JsonPropertyName("fileCleanUp")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? FileCleanUp { get; set; }
    /// <summary>Per-chunk transcripts, so a retry only re-sends the chunks that failed.</summary>
    [JsonPropertyName("chunkTexts")] public Dictionary<int, string> ChunkTexts { get; set; } = new();
    /// <summary>
    /// How the recording was cut into those chunks (<see cref="TypelessCore.Chunker.Layout"/>; null before it was saved): a
    /// retry that cuts it differently can't reuse them by index.
    /// </summary>
    [JsonPropertyName("chunkLayout")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? ChunkLayout { get; set; }
    /// <summary>
    /// Where each chunk is in a transcribed file's recording (WO-153), so its transcript can be exported as subtitles; null
    /// for a dictation, and for a file transcribed before 3.21.0 (re-transcribing it gives it them). Replaced whole, never
    /// changed in place, so a copy can share it.
    /// </summary>
    [JsonPropertyName("chunkTimes")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<ChunkTime>? ChunkTimes { get; set; }
    /// <summary>
    /// The language hint those chunks were transcribed with ("" auto-detect; null before it was saved): a retry with
    /// another one sends them again (see <see cref="TypelessCore.DictationSettings.ReusesTranscripts"/>).
    /// </summary>
    [JsonPropertyName("chunkLanguage")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ChunkLanguage { get; set; }
    /// <summary>
    /// The chunks recognised on this PC because the provider couldn't be reached (see <see cref="TypelessCore.OfflineFallback"/>),
    /// in order; null when there were none. A retry with the provider sends them to it again.
    /// </summary>
    [JsonPropertyName("onDeviceChunks")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<int>? OnDeviceChunks { get; set; }
    [JsonPropertyName("timing")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DictationTiming? Timing { get; set; }
    /// <summary>What processing it cost so far in USD, retries included (null when nothing could be priced).</summary>
    [JsonPropertyName("cost")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Cost { get; set; }
    /// <summary>Its words are in the usage totals (so re-transcribing it doesn't count them twice).</summary>
    [JsonPropertyName("counted")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Counted { get; set; }
    /// <summary>
    /// The app profile it was made with (see <see cref="TypelessCore.AppProfile"/>), so a retry uses that profile again while
    /// it exists; null when none applied.
    /// </summary>
    [JsonPropertyName("profileID")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ProfileId { get; set; }
    /// <summary>That profile's name, for History.</summary>
    [JsonPropertyName("profileName")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ProfileName { get; set; }
    /// <summary>
    /// The kind of app whose recommended clean-up strength applied (<see cref="TypelessCore.AppCategory"/>: "chat", "email",
    /// "code"), for History and a retry; null when none did.
    /// </summary>
    [JsonPropertyName("recommendation")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Recommendation { get; set; }
    /// "translate" for a translation dictation (see <see cref="TranslationTarget.RecordMode"/>), "command" for an edit of a
    /// selection by voice (see <see cref="SelectionCommand.RecordMode"/>), null for plain dictation: records from before
    /// translation, and older versions reading newer ones, see a dictation.
    /// </summary>
    [JsonPropertyName("mode")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Mode { get; set; }
    /// <summary>The language a translation dictation is written in (<see cref="TranslationTarget.Id"/>).</summary>
    [JsonPropertyName("targetLanguage")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? TargetLanguage { get; set; }
    /// <summary>
    /// Where the audio came from: a dictation (not written), or a transcribed audio or video file (see
    /// <see cref="Session.FileTranscriber"/>).
    /// </summary>
    [JsonPropertyName("source")][JsonConverter(typeof(RecordSourceConverter))][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public RecordSource Source { get; set; }
    /// <summary>The name of the file it was transcribed from.</summary>
    [JsonPropertyName("sourceName")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? SourceName { get; set; }

    /// <summary>What a translation dictation is translated into; null for plain dictation. A retry translates it again.</summary>
    [JsonIgnore]
    public TranslationTarget? Translation
    {
        get => TranslationTarget.FromRecord(Mode, TargetLanguage);
        set
        {
            Mode = value is null ? null : TranslationTarget.RecordMode;
            TargetLanguage = value?.Id;
        }
    }

    /// <summary>
    /// How many characters the selection an edit worked on had. Neither the selection nor the rewrite (or the answer to
    /// a question about it) is kept: they can be anything the user had open (a contract, a private message), and History
    /// keeps entries for days. Only its instruction is, as the transcript.
    /// </summary>
    [JsonPropertyName("selectionLength")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SelectionLength { get; set; }

    /// <summary>An edit of a selection by voice rather than a dictation. Without its selection it can't be run again.</summary>
    [JsonIgnore] public bool IsCommand => SelectionCommand.IsCommand(Mode);

    /// <summary>
    /// A question asked by voice (see <see cref="AskCommand"/>), "ask" as its mode: its transcript is the question, and
    /// <see cref="Answer"/> what came back. Nothing of it went in unless the user chose Insert, so it's never pasted again,
    /// and without the selection it may have been about (only its length is kept) it isn't run again either.
    /// </summary>
    [JsonIgnore] public bool IsAsk => AskCommand.IsAsk(Mode);

    /// <summary>The answer to a question asked by voice, as the card showed it; null for anything else.</summary>
    [JsonPropertyName("answer")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Answer { get; set; }

    /// <summary>
    /// A follow-up's (WO-88): the ID of the first question of the conversation it went on, which History's details name;
    /// null for a question of its own and for anything else. As macOS.
    /// </summary>
    [JsonPropertyName("askThread")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? AskThread { get; set; }

    /// <summary>Not run again from History (Re-transcribe, Redo, Paste last dictation): an edit of a selection, or a question.</summary>
    [JsonIgnore] public bool IsRequest => IsCommand || IsAsk;

    /// <summary>
    /// Said with one of the speaker's own modes (WO-124, see <see cref="CustomModes"/>), "custom" as its mode: what went in
    /// is the model's rewrite by the mode's instruction. It counts as a dictation, and is billed as a clean-up.
    /// </summary>
    [JsonIgnore] public bool IsCustom => CustomModes.IsCustom(Mode);

    /// <summary>
    /// The custom mode's name when it was said, which History shows on its chip and search finds; null for anything else.
    /// Its instruction isn't kept here: a record names the mode only.
    /// </summary>
    [JsonPropertyName("customModeName")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CustomModeName { get; set; }

    /// <summary>The custom mode's ID, so a retry runs the same mode again while it's there (and cleans up otherwise).</summary>
    [JsonPropertyName("customModeID")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CustomModeId { get; set; }

    /// <summary>What may be wrong with the mode's answer that went in (WO-205, <see cref="ModeFault"/>'s raw value); null when nothing was found.</summary>
    [JsonPropertyName("modeFault")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ModeFault { get; set; }

    /// <summary>The number or the starred word that fault is about (WO-219), as it was said; the log never has it.</summary>
    [JsonPropertyName("modeMissing")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ModeMissing { get; set; }

    /// <summary>
    /// What went in before the last Redo replaced it, as 3.19.0 kept it (WO-136): read, never written any more. An entry
    /// that has it reads it as its one earlier version (<see cref="Versions"/>), and loses it the first time it's redone
    /// again.
    /// </summary>
    [JsonPropertyName("redoneFrom")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? RedoneFrom { get; set; }

    /// <summary>
    /// The texts Redo and Use this version replaced (WO-142, see <see cref="RedoVersions"/>): newest first, at most three;
    /// null when it was never redone. Read through <see cref="Versions"/>, which takes in an older entry's
    /// <see cref="RedoneFrom"/>. Replaced whole, never changed in place, so a copy can share it.
    /// </summary>
    [JsonPropertyName("earlierVersions")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<EarlierVersion>? EarlierVersions { get; set; }

    /// <summary>
    /// What made the text it has now, as its version's label (WO-142): set by a redo and by Use this version; null for the
    /// dictation's own text, whose label <see cref="CurrentLabel"/> works out.
    /// </summary>
    [JsonPropertyName("versionLabel")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? VersionLabel { get; set; }

    /// <summary>Its earlier versions (WO-142), newest first: those kept, or the one an older version kept as <see cref="RedoneFrom"/>.</summary>
    [JsonIgnore] public List<EarlierVersion> Versions => RedoVersions.Loaded(EarlierVersions, RedoneFrom, L("重新整理前", "Before the redo"));

    /// <summary>
    /// What made the text it has now: a redo's label, else the mode's name, the translation, "As said" or the clean-up at
    /// <paramref name="strength"/> (the strength it was dictated with).
    /// </summary>
    public string CurrentLabel(PolishStrength strength) =>
        VersionLabel ?? RedoVersions.Label(IsCustom ? CustomModeName : null, Translation, PolishedText == null, strength);

    /// <summary>
    /// The text it has now as a version, labelled <paramref name="label"/>: what a redo or Use this version keeps when it
    /// replaces it, with the fields that put it back as it was.
    /// </summary>
    public EarlierVersion CurrentVersion(string label) => new()
    {
        Text = OutputText, Label = label, At = DateTimeOffset.Now, PolishedText = PolishedText, InsertedText = InsertedText,
        Mode = Mode, TargetLanguage = TargetLanguage, CustomModeName = CustomModeName, CustomModeId = CustomModeId,
    };

    /// <summary>Keeps <paramref name="earlier"/>, the text a redo just replaced, as its newest earlier version (WO-142); <see cref="RedoneFrom"/> goes with it.</summary>
    public void Keep(EarlierVersion earlier)
    {
        EarlierVersions = RedoVersions.Push(earlier, Versions, OutputText);
        RedoneFrom = null;
    }

    /// <summary>It's finished and has its text, so a retry that comes to nothing leaves it as it is (<see cref="RedoVersions.KeptThroughRetry"/>).</summary>
    [JsonIgnore] public bool IsKeptThroughRetry =>
        RedoVersions.KeptThroughRetry(Status.PruningKind() == HistoryPruning.Kind.Finished, OutputText);

    /// <summary>This run of a retry as History keeps it once it came to nothing: the entry as it was <paramref name="before"/>, with what the run cost.</summary>
    public DictationRecord PutBack(DictationRecord before)
    {
        var kept = before.Copy();
        kept.Cost = Cost;
        kept.Counted = before.Counted ?? Counted;
        return kept;
    }

    /// <summary>
    /// This run as History keeps it once Esc stopped it: cancelled, for a day. A retry's entry (<paramref name="before"/>)
    /// doesn't become that: it's put back when it had its text, and stays what it was (failed, with its recording to send
    /// again) otherwise.
    /// </summary>
    public DictationRecord Stopped(DictationRecord? before)
    {
        if (before == null || before.Id != Id)
        {
            Status = DictationStatus.Cancelled;
            return this;
        }
        if (before.IsKeptThroughRetry) return PutBack(before);
        Status = before.Status.PruningKind() == HistoryPruning.Kind.InProgress ? DictationStatus.Failed : before.Status;
        Error = before.Error;
        return this;
    }

    /// <summary>
    /// Makes <paramref name="version"/> its text again, as it was made (Use this version, WO-142): its clean-up, what went
    /// in, its mode and its mode's name. One an older version kept knows only its text, which comes back as the clean-up's
    /// (or as said, when it's the transcript) of a plain dictation.
    /// </summary>
    public void Restore(EarlierVersion version)
    {
        if (version.At == null && version.PolishedText == null && version.Mode == null)
        {
            PolishedText = string.Equals(version.Text, RawText, StringComparison.Ordinal) ? null : version.Text;
            InsertedText = null;
            Mode = null;
            TargetLanguage = null;
            CustomModeName = null;
            CustomModeId = null;
        }
        else
        {
            PolishedText = version.PolishedText;
            InsertedText = version.InsertedText;
            Mode = version.Mode;
            TargetLanguage = version.TargetLanguage;
            CustomModeName = version.CustomModeName;
            CustomModeId = version.CustomModeId;
        }
        VersionLabel = version.Label;
        ModeFault = null;
        ModeMissing = null;
        Status = DictationStatus.Done;
        Error = null;
    }

    /// <summary>What the speaker said: cleaned up, or as transcribed. Word counts go by it, not by what snippets put in.</summary>
    [JsonIgnore] public string FinalText => PolishedText ?? RawText;
    /// <summary>What was (or would be) inserted: the final text with its snippets expanded.</summary>
    [JsonIgnore] public string OutputText => InsertedText ?? FinalText;
    /// <summary>What Copy and Ctrl+C take (WO-97): a question's answer, when it has one; anything else's <see cref="OutputText"/>.</summary>
    [JsonIgnore] public string CopiedText => CopiesAnswer ? Answer! : OutputText;
    /// <summary>Whether Copy takes the answer, not the text shown first (the question).</summary>
    [JsonIgnore] public bool CopiesAnswer => IsAsk && !string.IsNullOrEmpty(Answer);

    /// <summary>Transcribed from a file rather than dictated: never pasted, and not in the Home page's dictation totals.</summary>
    [JsonIgnore] public bool IsFile => Source == RecordSource.File;
    /// <summary>What History's filter chips file it under (WO-99): a dictation, question, edit, translation or file.</summary>
    [JsonIgnore] public HistoryKind Kind => HistoryKinds.Of(Mode, IsFile);

    [JsonIgnore] public string Folder => Path.Combine(AppPaths.Sessions, Id);
    [JsonIgnore] public string AudioPath => Path.Combine(Folder, "audio.wav");
    /// <summary>Where a file's sound is written while it's read; renamed to <see cref="AudioPath"/> once all of it is there.</summary>
    [JsonIgnore] public string PartialAudioPath => Path.Combine(Folder, "audio.partial.wav");
    [JsonIgnore] public bool HasAudio => File.Exists(AudioPath);
    /// <summary>Its recording lacks some of what was said (see <see cref="HistoryLoading.IsCutShort"/>).</summary>
    [JsonIgnore] public bool IsRecordingCutShort
    {
        get
        {
            try { return HistoryLoading.IsCutShort(new FileInfo(AudioPath).Length, Duration); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }
    }
    /// <summary>History can play its recording (see <see cref="RecordingPlayback"/>).</summary>
    [JsonIgnore] public bool IsPlayable => RecordingPlayback.IsPlayable(Status.RawValue(), HasAudio);

    /// <summary>
    /// This dictation as History exports it. A record keeps no time zone, so its time is written in this PC's, with the
    /// offset that zone had on that date.
    /// </summary>
    public HistoryExport.Entry ExportEntry() =>
        new(Date, HistoryExport.UtcOffsetMinutes(Date, TimeZoneInfo.Local), Duration, Status.RawValue(), FinalText, RawText, Cost);

    /// <summary>Records have value semantics (a struct on macOS): the store and the session each keep their own copy.</summary>
    public DictationRecord Copy()
    {
        var copy = (DictationRecord)MemberwiseClone();
        copy.ChunkTexts = new Dictionary<int, string>(ChunkTexts);
        copy.OnDeviceChunks = OnDeviceChunks is null ? null : new List<int>(OnDeviceChunks);
        copy.Timing = Timing?.Copy();
        return copy;
    }

    private sealed class Iso8601Converter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            DateTimeOffset.Parse(reader.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
    }

    private sealed class StatusConverter : JsonConverter<DictationStatus>
    {
        public override DictationStatus Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetString() switch
            {
                "recording" => DictationStatus.Recording,
                "processing" => DictationStatus.Processing,
                "done" => DictationStatus.Done,
                "polishFailed" => DictationStatus.PolishFailed,
                "cancelled" => DictationStatus.Cancelled,
                _ => DictationStatus.Failed,
            };

        public override void Write(Utf8JsonWriter writer, DictationStatus value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.RawValue());
    }
}

/// <summary>Where the wait after the key was released went, in seconds.</summary>
public sealed class DictationTiming
{
    /// <summary>Release → complete raw transcript (only the last chunk is usually left by then).</summary>
    [JsonPropertyName("transcription")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Transcription { get; set; }
    /// <summary>Chunks the backup speech-to-text route answered because the main one was late or failed.</summary>
    [JsonPropertyName("transcriptionBackupChunks")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? TranscriptionBackupChunks { get; set; }
    [JsonPropertyName("polishFirstToken")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? PolishFirstToken { get; set; }
    [JsonPropertyName("polish")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Polish { get; set; }
    [JsonPropertyName("polishModel")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PolishModel { get; set; }
    [JsonPropertyName("usedBackup")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? UsedBackup { get; set; }
    /// <summary>The last segment's transcript came from a speculative tail, sent while the speaker paused before letting go.</summary>
    [JsonPropertyName("speculativeTail")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? SpeculativeTail { get; set; }
    /// <summary>The speech-to-text route that answered the last segment transcribed: "primary" or "backup".</summary>
    [JsonPropertyName("lastChunkRoute")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? LastChunkRoute { get; set; }
    /// <summary>How long the clean-up taken over at release had been running by then (started while the speaker paused).</summary>
    [JsonPropertyName("polishHeadStart")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? PolishHeadStart { get; set; }
    /// <summary>A long dictation's parts whose clean-up was sent while recording (see <see cref="TypelessCore.EarlyPolish"/>), of <see cref="PolishParts"/>.</summary>
    [JsonPropertyName("polishPartsEarly")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PolishPartsEarly { get; set; }
    /// <summary>How many parts the clean-up was in, when some were sent while recording.</summary>
    [JsonPropertyName("polishParts")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PolishParts { get; set; }
    /// <summary>A long dictation's parts also asked on their own whose answer wasn't used, billed all the same (see <see cref="TypelessCore.RaceBilling"/>).</summary>
    [JsonPropertyName("polishExtraRequests")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PolishExtraRequests { get; set; }
    /// <summary>How many of <see cref="PolishExtraRequests"/> were cancelled once sent, and so billed at an estimate.</summary>
    [JsonPropertyName("polishExtraEstimated")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PolishExtraEstimated { get; set; }
    /// <summary>The clean-up was sent the text around the cursor to spell names by (see <see cref="TypelessCore.CursorContext"/>); the text isn't kept.</summary>
    [JsonPropertyName("usedContext")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? UsedContext { get; set; }
    /// <summary>
    /// It was run again after its own run (<see cref="TypelessCore.Reliability.RerunByUser"/>,
    /// <see cref="TypelessCore.Reliability.RerunByItself"/>): the times are that run's, not a wait after the key.
    /// </summary>
    [JsonPropertyName("rerun")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Rerun { get; set; }
    /// <summary>Release → the text ready and handed over for delivery (focus is checked, then it's pasted or copied at once).</summary>
    [JsonPropertyName("delivered")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Delivered { get; set; }
    /// <summary>
    /// "pasted"; "scratchpad" (typed into the Scratchpad's editor); "copied" (focus wasn't a text field); "failed" (the
    /// paste didn't land, or wasn't allowed; the text is on the clipboard).
    /// </summary>
    [JsonPropertyName("delivery")][JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Delivery { get; set; }

    public DictationTiming Copy() => (DictationTiming)MemberwiseClone();

    /// <summary>"转写 0.8 秒 · 整理 1.2 秒（首字 0.4 秒，备用 deepseek/…）"</summary>
    [JsonIgnore]
    public string? Summary
    {
        get
        {
            static string Secs(double value) => value.ToString("0.0", CultureInfo.InvariantCulture) + L(" 秒", " s");
            var parts = new List<string>();
            if (Transcription is { } transcription)
            {
                var backup = TranscriptionBackupChunks is { } n
                    ? n == 1 ? L("（备用转写 1 段）", " (backup for 1 segment)") : L($"（备用转写 {n} 段）", $" (backup for {n} segments)")
                    : "";
                parts.Add(L("转写 ", "Transcription ") + Secs(transcription) + backup);
            }
            if (Polish is { } polish)
            {
                var detail = new List<string>();
                if (PolishFirstToken is { } firstToken) detail.Add(L("首字 ", "first token ") + Secs(firstToken));
                if (PolishModel is { } model) detail.Add((UsedBackup == true ? L("备用 ", "backup ") : "") + model);
                if (UsedContext == true) detail.Add(L("参考了光标附近的文字", "with text around the cursor"));
                if (PolishPartsEarly is { } early && PolishParts is { } count) detail.Add(L($"{early}/{count} 段提前开始", $"{early} of {count} parts started early"));
                // "≈": some were cancelled once sent, and billed at an estimate of their prompt.
                if (PolishExtraRequests is { } extra and > 0)
                {
                    detail.Add((PolishExtraEstimated ?? 0) > 0
                        ? L($"额外请求 {extra} 个（费用≈）", $"extra requests: {extra} (cost ≈)")
                        : L($"额外请求 {extra} 个", $"extra requests: {extra}"));
                }
                parts.Add(L("整理 ", "Clean-up ") + Secs(polish)
                          + (detail.Count == 0 ? "" : L("（", " (") + string.Join(L("，", ", "), detail) + L("）", ")")));
            }
            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }
    }
}

/// <summary>
/// Writes History's records and the usage ledger off the UI thread (docs/DESIGN.md §Persistence). Flushed at quit, after
/// the session has saved what it was doing, on <c>ProcessExit</c>, and when Windows ends the session (see App and
/// TrayIcon).
/// </summary>
public static class AppDataWrites
{
    public static WriteQueue Queue { get; } = new(
        onFailure: (path, error) =>
        {
            AppLog.Info("storage", $"couldn't write {Describe(path, error)}");
            CantSave?.Invoke();
        },
        onRetry: (path, error) => AppLog.Debug("storage", $"trying again to write {Describe(path, error)}"));

    /// <summary>A write was given up, the disk full most likely. Raised on any thread.</summary>
    public static event Action? CantSave;

    private static string Describe(string path, Exception error) => $"{Path.GetFileName(path)} ({error.GetType().Name} 0x{error.HResult:X8})";
}

/// <summary>
/// Where History's deleted dictations wait while their Undo lasts (WO-69, see <see cref="HistoryTrash"/>): <c>Trash</c>
/// beside <c>Sessions</c>, so loading History and measuring its storage never see them. Emptied at quit and at launch.
/// </summary>
public static class DeletedDictations
{
    public static HistoryTrash Trash => new(Path.Combine(AppPaths.Support, "Trash"));
}

/// <summary>
/// Reading the dictations' folders, on any thread. Apart from <see cref="HistoryStore"/>: at launch this runs inside that
/// type's initializer (<c>Shared</c>), and a worker thread touching a static of it would wait for the initializer, which is
/// waiting for the workers.
/// </summary>
internal static class HistoryFolders
{
    private const string RecordName = "session.json", AudioName = "audio.wav", PartialName = "audio.partial.wav";
    /// <summary>Left in a folder whose delete couldn't finish (see <see cref="Discard"/>).</summary>
    private const string DeletedName = "deleted";

    /// <summary>A dictation as read at launch, with the size of its recording, measured there too so retention doesn't look at every file on the UI thread.</summary>
    /// <param name="IsRebuilt">Made from the recording, its own record missing or damaged: to be saved.</param>
    internal sealed record Loaded(DictationRecord Record, long AudioBytes, bool IsRebuilt = false);

    /// <param name="Record">The dictation, or null for a folder to be looked at again.</param>
    /// <param name="Unavailable">That folder's name.</param>
    private sealed record Found(Loaded? Record, string? Unavailable = null);

    /// <summary>
    /// Reads and decodes the named folders' records, spread over the cores, and names those to be looked at again. What's
    /// done with a folder without a readable record is <see cref="HistoryLoading.Action"/>'s to say; only such a folder costs
    /// more than reading its record.
    /// </summary>
    internal static (List<Loaded> Loaded, List<string> Unavailable) Read(List<string> names, string sessions)
    {
        var found = HistoryLoading.ConcurrentMap<Found>(names, name => ReadOne(name, Path.Combine(sessions, name))).OfType<Found>().ToList();
        return (found.Select(item => item.Record).OfType<Loaded>().ToList(), found.Select(item => item.Unavailable).OfType<string>().ToList());
    }

    /// <summary>A folder without a record is only taken for a lost one from here on (<see cref="AppSettings.LostRecordsSince"/>).</summary>
    internal static DateTimeOffset LostSince { get; set; } = DateTimeOffset.MinValue;

    private static Found? ReadOne(string name, string folder)
    {
        HistoryLoading.RecordState state;
        try
        {
            var data = File.ReadAllBytes(Path.Combine(folder, RecordName));
            try
            {
                if (JsonSerializer.Deserialize<DictationRecord>(data) is { Id.Length: > 0 } record)
                {
                    var audio = new FileInfo(Path.Combine(folder, AudioName));
                    return new Found(new Loaded(record, audio.Exists ? audio.Length : 0));
                }
            }
            catch (Exception e) when (e is JsonException or FormatException or ArgumentException or InvalidOperationException or NotSupportedException)
            {
                // What it is instead is looked at below.
            }
            state = HistoryLoading.StateOfUndecodable(data);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            state = HistoryLoading.RecordState.Missing;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            state = HistoryLoading.RecordState.Unavailable;
        }
        try
        {
            return Recover(name, folder, state);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new Found(null, name);
        }
    }

    /// <summary>A folder whose record is missing, damaged or can't be read now: null when it's left as it is. Throws what the file system throws.</summary>
    private static Found? Recover(string name, string folder, HistoryLoading.RecordState state)
    {
        if (!Directory.Exists(folder)) return null;
        var children = Directory.EnumerateFileSystemEntries(folder).Select(path => Path.GetFileName(path)).ToList();
        bool Has(string child) => children.Contains(child, StringComparer.OrdinalIgnoreCase);
        if (Has(DeletedName))
        {
            Discard(folder);
            return null;
        }
        // There after all: written since.
        if (state == HistoryLoading.RecordState.Missing && Has(RecordName)) return new Found(null, name);
        long? audioBytes = null;
        DateTime? writtenAt = null;
        var inUse = false;
        foreach (var sound in new[] { AudioName, PartialName })
        {
            if (!Has(sound)) continue;
            var file = new FileInfo(Path.Combine(folder, sound));
            if (sound == AudioName) audioBytes = file.Length;
            if (writtenAt == null || file.LastWriteTimeUtc > writtenAt) writtenAt = file.LastWriteTimeUtc;
            inUse |= (DateTime.UtcNow - file.LastWriteTimeUtc).Duration() < HistoryLoading.InUseTime || IsBeingWritten(file.FullName);
        }
        var hasOthers = children.Any(child => !new[] { RecordName, AudioName, PartialName }.Contains(child, StringComparer.OrdinalIgnoreCase));
        switch (HistoryLoading.Action(state, audioBytes, inUse, hasOthers))
        {
            case HistoryLoading.FolderAction.Retry:
                return new Found(null, name);
            case HistoryLoading.FolderAction.RemoveEmpty:
                Discard(folder);
                return null;
            case HistoryLoading.FolderAction.Rebuild:
                var bytes = audioBytes ?? 0;
                var date = HistoryLoading.DateOfFolder(name, TimeZoneInfo.Local)
                           ?? (writtenAt is { } written ? new DateTimeOffset(written) : DateTimeOffset.Now);
                // As likely left by an earlier version's delete as lost: what the user deleted stays away.
                if (state == HistoryLoading.RecordState.Missing && date < LostSince) return null;
                // Kept beside the new one; while it can't be moved, nothing takes its place.
                if (state == HistoryLoading.RecordState.Damaged && SafeFile.MoveAside(Path.Combine(folder, RecordName)) == null) return new Found(null, name);
                return new Found(new Loaded(new DictationRecord
                {
                    Id = name, Date = date, Duration = HistoryLoading.SecondsOfRecording(bytes), Status = DictationStatus.Failed,
                }, bytes, IsRebuilt: true));
            default:
                return null;
        }
    }

    /// <summary>
    /// Deletes a dictation's folder. While another program has its recording open, only the rest of it goes; the recording
    /// left behind is then marked as deleted, so that the next launch deletes it rather than taking it for one whose record
    /// was lost.
    /// </summary>
    internal static void Discard(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { if (Directory.Exists(folder)) File.WriteAllBytes(Path.Combine(folder, DeletedName), []); }
            catch (Exception mark) when (mark is IOException or UnauthorizedAccessException) { /* nothing in it can be written */ }
        }
    }

    /// <summary>
    /// Whether another program has the file open to write to it: the file's own time says so only once it's closed. One that
    /// only reads it (an antivirus) doesn't count.
    /// </summary>
    private static bool IsBeingWritten(string path)
    {
        try
        {
            using var probe = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }
}

/// <summary>
/// Every dictation is saved (audio + transcripts) so nothing is ever lost to a failure. What expires, by the
/// retention setting and a cap on the recordings' total size, is decided by <see cref="HistoryPruning"/>: finished
/// dictations lose their recording first and their text later; failed ones keep theirs for at least a month, so they
/// can be re-sent.
/// UI-thread only, like the macOS <c>@MainActor</c> store; its files are written by <see cref="AppDataWrites"/>.
/// </summary>
public sealed class HistoryStore
{
    public static HistoryStore Shared { get; } = new();

    public event Action? Changed;

    private readonly List<DictationRecord> _records = new();
    public IReadOnlyList<DictationRecord> Records => _records;
    /// <summary>Bumped whenever <see cref="Records"/> changes at all, so History's list is worked out again only then (WO-109).</summary>
    public int Revision { get; private set; }

    /// <summary>How many records there are of each kind, for History's filter chips (WO-99).</summary>
    public Dictionary<HistoryKind, int> KindCounts() => HistoryKinds.Counts(_records.Select(r => r.Kind));

    /// <summary>
    /// The Ask conversation <paramref name="record"/> is in, oldest first (WO-99): its first question and the follow-ups
    /// that point to it; empty for a record in none.
    /// </summary>
    public List<DictationRecord> Conversation(DictationRecord record) => record.IsAsk
        ? AskThreads.Conversation(record.Id, record.AskThread, _records, r => r.Id, r => r.AskThread, r => r.Date)
        : [];

    private readonly DispatcherQueueTimer? _retentionTimer;
    /// <summary>
    /// Recording sizes by record ID (0 = none), measured once a dictation is over, since its recording doesn't change
    /// after that: the size cap then doesn't look at every file on disk after each dictation.
    /// </summary>
    private readonly Dictionary<string, long> _audioSizes = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private HistoryStore()
    {
        // What a delete left when the app last stopped without quitting (a crash): its Undo is long gone.
        DeletedDictations.Trash.Empty();
        Load();
        // Expiry is by age, so a tray app that runs for days has to check on its own.
        _retentionTimer = DispatcherQueue.GetForCurrentThread()?.CreateTimer();
        if (_retentionTimer != null)
        {
            _retentionTimer.Interval = TimeSpan.FromHours(1);
            _retentionTimer.Tick += (_, _) => ApplyRetention();
            _retentionTimer.Start();
        }
    }

    /// <param name="needsFolder">
    /// Whether to throw when the record's folder can't be made. A dictation goes on without it, from the audio in memory:
    /// the folder is made with the record's next write that works (<see cref="WriteQueue"/>).
    /// </param>
    public DictationRecord Create(bool needsFolder = true)
    {
        var now = DateTimeOffset.Now;
        var id = now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..4].ToUpperInvariant();
        var record = new DictationRecord { Id = id, Date = now, ChunkLayout = TypelessCore.Chunker.Layout };
        try
        {
            Directory.CreateDirectory(record.Folder);
        }
        catch (Exception e) when (!needsFolder && e is (IOException or UnauthorizedAccessException))
        {
            AppLog.Info("storage", $"couldn't make a dictation's folder ({e.GetType().Name} 0x{e.HResult:X8})");
        }
        _records.Insert(0, record);
        Revision++;
        Save(record);
        Changed?.Invoke();
        return record.Copy();
    }

    /// <summary>
    /// UI snapshots only (WO-84's <c>history-question-&lt;lang&gt;.png</c>): <paramref name="record"/> first in History,
    /// never saved; the action returned takes it off again.
    /// </summary>
    public Action ShowSnapshotSample(DictationRecord record)
    {
        _records.Insert(0, record);
        Revision++;
        Changed?.Invoke();
        return () =>
        {
            _records.RemoveAll(r => r.Id == record.Id);
            Revision++;
            Changed?.Invoke();
        };
    }

    public void Update(DictationRecord record)
    {
        var stored = record.Copy();
        var index = _records.FindIndex(r => r.Id == record.Id);
        if (index >= 0) _records[index] = stored; else _records.Insert(0, stored);
        Revision++;
        Save(stored);
        Changed?.Invoke();
        if (record.Status is DictationStatus.Done or DictationStatus.PolishFailed) ApplyRetention();
    }

    /// <summary>
    /// Deletes a dictation for good, at once: what the app itself throws away (a press too short to be speech, a file
    /// whose transcription was cancelled). The user's Delete in History is <see cref="DeleteWithUndo"/>.
    /// </summary>
    public void Delete(DictationRecord record)
    {
        RecordingPlayer.Shared.Stop(record.Id);
        _records.RemoveAll(r => r.Id == record.Id);
        Revision++;
        // A save still waiting would write the record back into a folder of its own.
        AppDataWrites.Queue.Cancel(record.Folder);
        HistoryFolders.Discard(record.Folder);
        _audioSizes.Remove(record.Id);
        Changed?.Invoke();
    }

    /// <summary>
    /// How long a delete can be undone. A property, not a static field: <see cref="Shared"/> is made by the type's static
    /// initializer before a field declared down here would be set, and the stack below reads this while it's made.
    /// </summary>
    public static TimeSpan UndoTime => UndoableRemovals.Lifetime;

    /// <summary>
    /// The dictations deleted while their Undo lasts (WO-69, WO-79): each one's folder waits in
    /// <see cref="DeletedDictations.Trash"/> until its own deadline, so a second delete (or a held Delete key) never makes
    /// an earlier one final. Undo brings back the newest first. UI thread only.
    /// </summary>
    private readonly PendingDeletes<DictationRecord> _pendingDeletes = new(UndoTime);
    /// <summary>Fires at the earliest pending deadline; made on the UI thread at the first delete.</summary>
    private DispatcherQueueTimer? _undoTimer;

    /// <summary>The dictation Undo brings back next; null when there's nothing to undo.</summary>
    public DictationRecord? Undoable => _pendingDeletes.Newest?.Item;

    /// <summary>How many deletes can still be undone.</summary>
    public int UndoableCount => _pendingDeletes.Count;

    /// <summary>
    /// History's Delete: takes the dictation off History at once. Its folder (record and recording) is moved to the
    /// trash, and deleted only when the Undo expires or the app quits; one that can't be moved is deleted at once, as
    /// before, with no Undo.
    /// </summary>
    public void DeleteWithUndo(DictationRecord record)
    {
        RecordingPlayer.Shared.Stop(record.Id);
        _records.RemoveAll(r => r.Id == record.Id);
        Revision++;
        // A save still waiting would write the record back into a folder of its own.
        AppDataWrites.Queue.Cancel(record.Folder);
        _audioSizes.Remove(record.Id);
        if (DeletedDictations.Trash.Put(record.Folder))
        {
            _pendingDeletes.Push(record.Copy(), record.Id, DateTimeOffset.Now);
            ScheduleExpiry();
        }
        else
        {
            HistoryFolders.Discard(record.Folder);
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Brings back the dictation deleted last, record and recording, where it was by date; null when there's nothing to
    /// undo or its folder couldn't be moved back. Each call brings back one, newest first.
    /// </summary>
    public DictationRecord? UndoDelete()
    {
        if (_pendingDeletes.PopNewest() is not { } entry) return null;
        ScheduleExpiry();
        var record = entry.Item;
        if (!DeletedDictations.Trash.Restore(record.Id, record.Folder))
        {
            Changed?.Invoke();
            return null;
        }
        if (!_records.Any(r => r.Id == record.Id))
        {
            var index = _records.FindIndex(r => r.Date < record.Date);
            _records.Insert(index < 0 ? _records.Count : index, record);
            Revision++;
        }
        // What a save cancelled by the delete would have written.
        Save(record);
        Changed?.Invoke();
        return record.Copy();
    }

    /// <summary>Makes final the deletes whose Undo has run out, each at its own deadline; the others keep theirs.</summary>
    private void ExpireDeletes()
    {
        var expired = _pendingDeletes.Expire(DateTimeOffset.Now);
        foreach (var gone in expired) DeletedDictations.Trash.Purge(gone.Id);
        ScheduleExpiry();
        // The Undo bar goes, or counts one fewer.
        if (expired.Count > 0) Changed?.Invoke();
    }

    /// <summary>One timer for the earliest pending deadline (at most <see cref="UndoTime"/> away, should the clock have been set back).</summary>
    private void ScheduleExpiry()
    {
        _undoTimer?.Stop();
        if (_pendingDeletes.NextDeadline is not { } deadline) return;
        if (_undoTimer == null && DispatcherQueue.GetForCurrentThread() is { } queue)
        {
            _undoTimer = queue.CreateTimer();
            _undoTimer.IsRepeating = false;
            _undoTimer.Tick += (_, _) => ExpireDeletes();
        }
        if (_undoTimer == null) return;
        var wait = deadline - DateTimeOffset.Now;
        if (wait < TimeSpan.FromMilliseconds(50)) wait = TimeSpan.FromMilliseconds(50);
        if (wait > UndoTime) wait = UndoTime;
        _undoTimer.Interval = wait;
        _undoTimer.Start();
    }

    /// <summary>
    /// Encodes the record here, on the UI thread, and leaves the writing (its folder made if it's gone, then the file
    /// replaced atomically, as before) to <see cref="AppDataWrites"/>: a dictation is saved several times, and a write
    /// took up to a few hundred milliseconds while antivirus scanned the new file.
    /// </summary>
    private static void Save(DictationRecord record)
    {
        byte[] data;
        using (AppLog.During("history.save")) data = JsonSerializer.SerializeToUtf8Bytes(record, Json);
        AppDataWrites.Queue.Enqueue(Path.Combine(record.Folder, "session.json"), data);
    }

    /// <summary>
    /// Every dictation has been read (see <see cref="Load"/>); until then <see cref="Records"/> holds the newest
    /// <see cref="HistoryLoading.FirstPage"/> and those made since launch, and retention waits.
    /// </summary>
    public bool IsLoaded { get; private set; }
    /// <summary>What waits for every dictation to be read (see <see cref="WhenLoaded"/>).</summary>
    private readonly List<Action> _waitingForLoad = new();

    /// <summary>Runs <paramref name="body"/> once every dictation has been read: now, if they have been.</summary>
    public void WhenLoaded(Action body)
    {
        if (IsLoaded) body(); else _waitingForLoad.Add(body);
    }

    /// <summary>
    /// Reads the dictations' <c>session.json</c> files at launch (WO-56). Text is kept forever, so there can be thousands:
    /// the UI thread (its step, <see cref="AppLog.Step"/>) reads only the newest <see cref="HistoryLoading.FirstPage"/>,
    /// which the window, the panel and Paste Last show, and the rest is read on a background thread, spread over the
    /// cores, and merged in. Without a dispatcher queue to come back to (not on the UI thread), all of it at once.
    /// </summary>
    private void Load()
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var sessions = AppPaths.Sessions;
        HistoryFolders.LostSince = AppSettings.Shared.LostRecordsSince;
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        List<string> others;
        List<string> unread;
        using (AppLog.During("history.load"))
        {
            var (first, rest) = HistoryLoading.Split(Directory.EnumerateDirectories(sessions).Select(Path.GetFileName).OfType<string>());
            if (dispatcher == null)
            {
                first.AddRange(rest);
                rest = [];
            }
            (var read, unread) = HistoryFolders.Read(first, sessions);
            var records = Adopt(read);
            records.Sort((a, b) => b.Date.CompareTo(a.Date));
            _records.AddRange(records);
            Revision++;
            others = rest;
        }
        var firstPage = Milliseconds(started);
        if (others.Count == 0 || dispatcher == null)
        {
            FinishLoading([], started, firstPage);
            if (dispatcher != null) ReadAgain(unread, 0, dispatcher);
            return;
        }
        _ = Task.Run(() =>
        {
            List<HistoryFolders.Loaded> rest;
            List<string> more;
            try
            {
                (rest, more) = HistoryFolders.Read(others, sessions);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                rest = [];
                more = [];
            }
            dispatcher.TryEnqueue(() =>
            {
                FinishLoading(rest, started, firstPage);
                ReadAgain([.. unread, .. more], 0, dispatcher);
            });
        });
    }

    /// <summary>
    /// The folders that couldn't be read at launch, something else (an antivirus, OneDrive) holding their files, a few times
    /// more while the app runs (<see cref="HistoryLoading.RetryDelays"/>); one that still can't be is left alone until the
    /// next launch, never written over.
    /// </summary>
    private void ReadAgain(List<string> names, int attempt, DispatcherQueue dispatcher)
    {
        if (names.Count == 0) return;
        if (attempt >= HistoryLoading.RetryDelays.Count)
        {
            AppLog.Info("storage", $"history: {names.Count} folders couldn't be read, left as they are");
            return;
        }
        var sessions = AppPaths.Sessions;
        _ = Task.Run(async () =>
        {
            await Task.Delay(HistoryLoading.RetryDelays[attempt]).ConfigureAwait(false);
            var (loaded, unavailable) = HistoryFolders.Read(names, sessions);
            dispatcher.TryEnqueue(() =>
            {
                if (loaded.Count > 0)
                {
                    var known = _records.Select(r => r.Id).ToHashSet();
                    _records.AddRange(Adopt(loaded.Where(item => !known.Contains(item.Record.Id)).ToList()));
                    var sorted = _records.OrderByDescending(r => r.Date).ToList();
                    _records.Clear();
                    _records.AddRange(sorted);
                    Revision++;
                    Changed?.Invoke();
                }
                ReadAgain(unavailable, attempt + 1, dispatcher);
            });
        });
    }

    /// <summary>
    /// The dictations read off the UI thread, merged in by date with those already shown (one made meanwhile is already
    /// there); then retention runs, and what waited for them.
    /// </summary>
    private void FinishLoading(List<HistoryFolders.Loaded> rest, long started, long firstPage)
    {
        if (rest.Count > 0)
        {
            using (AppLog.During("history.merge"))
            {
                var known = _records.Select(r => r.Id).ToHashSet();
                var more = Adopt(rest.Where(item => !known.Contains(item.Record.Id)).ToList());
                more.Sort((a, b) => b.Date.CompareTo(a.Date));
                // Both newest first: the older ones almost all come after, so this is a merge, not a sort.
                var inOrder = _records.Count == 0 || more.Count == 0 || more[0].Date <= _records[^1].Date;
                _records.AddRange(more);
                Revision++;
                if (!inOrder)
                {
                    // Stable, as macOS's sort: records with the same time keep their order.
                    var sorted = _records.OrderByDescending(r => r.Date).ToList();
                    _records.Clear();
                    _records.AddRange(sorted);
                    Revision++;
                }
            }
        }
        IsLoaded = true;
        AppLog.Info("storage", $"history loaded: {Records.Count} dictations (newest {Math.Min(Records.Count, HistoryLoading.FirstPage)} in {firstPage} ms, all in {Milliseconds(started)} ms)");
        ApplyRetention();
        if (rest.Count > 0) Changed?.Invoke();
        var waiting = _waitingForLoad.ToList();
        _waitingForLoad.Clear();
        foreach (var body in waiting) body();
    }

    /// <summary>
    /// Takes in records just read: their recordings' sizes, and a record still "recording"/"processing", which means the
    /// app quit mid-way; the audio is on disk, so it's surfaced as failed and retryable. So is one made from its recording,
    /// which is saved now.
    /// </summary>
    private List<DictationRecord> Adopt(List<HistoryFolders.Loaded> loaded)
    {
        var rebuilt = loaded.Count(item => item.IsRebuilt);
        if (rebuilt > 0) AppLog.Info("storage", $"history: {rebuilt} records made again from their recordings");
        var records = new List<DictationRecord>(loaded.Count);
        foreach (var (record, audioBytes, isRebuilt) in loaded)
        {
            if (record.Status.PruningKind() != HistoryPruning.Kind.InProgress) _audioSizes[record.Id] = audioBytes;
            if (record.Status is DictationStatus.Recording or DictationStatus.Processing)
            {
                record.Status = DictationStatus.Failed;
                if (record.IsFile && !record.HasAudio)
                {
                    // Quit while the file was still being read: what was read of it is no use.
                    try { File.Delete(record.PartialAudioPath); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
                record.Error = FileTranscription.InterruptedMessage(record.IsFile, record.HasAudio);
                Save(record);
            }
            else if (isRebuilt)
            {
                record.Error = FileTranscription.InterruptedMessage(isFile: false, hasAudio: true);
                Save(record);
            }
            records.Add(record);
        }
        return records;
    }

    private static long Milliseconds(long started) => (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;

    /// <summary>
    /// Deletes what has expired by the retention setting, and the oldest recordings while they take more than
    /// <see cref="HistoryPruning.AudioBudget"/> (see <see cref="HistoryPruning"/>).
    /// </summary>
    public void ApplyRetention()
    {
        // Until every dictation is read, the oldest aren't in Records to be weighed (see Load).
        // Nor by settings that stand in for the saved ones, which may say to keep for ever what these would delete.
        if (!IsLoaded || AppSettings.Shared.AreStandIns) return;
        var entries = _records.Select(r => new HistoryPruning.Entry(r.Status.PruningKind(), r.Date, AudioBytes(r))).ToList();
        var actions = HistoryPruning.Plan(entries, AppSettings.Shared.HistoryRetention.MaxAge(), DateTimeOffset.Now);
        var kept = new List<DictationRecord>();
        var changed = false;
        for (var index = 0; index < _records.Count; index++)
        {
            var record = _records[index];
            switch (actions[index])
            {
                case HistoryPruning.Action.RemoveAudio:
                    RecordingPlayer.Shared.Stop(record.Id);
                    try { File.Delete(record.AudioPath); } catch { }
                    _audioSizes[record.Id] = 0;
                    kept.Add(record);
                    changed = true;
                    break;
                case HistoryPruning.Action.Remove:
                    RecordingPlayer.Shared.Stop(record.Id);
                    AppDataWrites.Queue.Cancel(record.Folder);
                    HistoryFolders.Discard(record.Folder);
                    _audioSizes.Remove(record.Id);
                    changed = true;
                    break;
                default:
                    kept.Add(record);
                    break;
            }
        }
        _records.Clear();
        _records.AddRange(kept);
        if (changed)
        {
            Revision++;
            Changed?.Invoke();
        }
    }

    private long AudioBytes(DictationRecord record)
    {
        if (_audioSizes.TryGetValue(record.Id, out var known)) return known;
        long size;
        try
        {
            var file = new FileInfo(record.AudioPath);
            size = file.Exists ? file.Length : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            size = 0;
        }
        // One still being recorded is measured again next time.
        if (record.Status.PruningKind() != HistoryPruning.Kind.InProgress) _audioSizes[record.Id] = size;
        return size;
    }

    /// <summary>Bytes used by every saved dictation (recordings and transcripts). Safe to call off the UI thread.</summary>
    public static long StorageBytes()
    {
        try
        {
            return new DirectoryInfo(AppPaths.Sessions).EnumerateFiles("*", SearchOption.AllDirectories).Sum(file =>
            {
                try { return file.Length; } catch (IOException) { return 0; }
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
