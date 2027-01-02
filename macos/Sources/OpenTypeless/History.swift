import Foundation
import TypelessCore

struct DictationRecord: Codable, Identifiable, Equatable {
    enum Status: String, Codable {
        case recording, processing, done, polishFailed, failed
        /// Stopped with Esc after `CancelPolicy.keepAfterSeconds`: transcribed but not inserted, kept for a day.
        case cancelled

        /// One a newer version added reads as failed, as on Windows: its texts and its recording are there all the same.
        init(from decoder: Decoder) throws {
            self = Status(rawValue: try decoder.singleValueContainer().decode(String.self)) ?? .failed
        }

        var pruningKind: HistoryPruning.Kind {
            switch self {
            case .recording, .processing: return .inProgress
            case .done, .polishFailed: return .finished
            case .failed: return .failed
            case .cancelled: return .cancelled
            }
        }
    }

    let id: String
    let date: Date
    var duration: Double = 0
    var status: Status = .recording
    var rawText: String = ""
    var polishedText: String?
    /// What went in when snippets changed the final text (see SnippetExpander); nil when the final text went in as it was.
    var insertedText: String?
    var error: String?
    /// Why it failed, while that's something time can mend, and how often it was sent again by itself (see `AutoRetry`).
    /// Nil for anything else, and for an entry from before this was kept: those wait for Re-transcribe.
    var failure: AutoRetry.Mark?
    /// Whether a file is to be cleaned up, as chosen when it was last asked for; nil for a dictation, and before it was kept.
    var fileCleanUp: Bool?
    /// Per-chunk transcripts, so a retry only re-sends the chunks that failed.
    var chunkTexts: [Int: String] = [:]
    /// How the recording was cut into those chunks (`Chunker.layout`; nil before it was saved): a retry that cuts it
    /// differently can't reuse them by index.
    var chunkLayout: Int?
    /// Where each chunk is in a transcribed file's recording (WO-153), so its transcript can be exported as subtitles; nil
    /// for a dictation, and for a file transcribed before 3.21.0 (re-transcribing it gives it them).
    var chunkTimes: [ChunkTime]?
    /// The language hint those chunks were transcribed with ("" auto-detect; nil before it was saved): a retry with
    /// another one sends them again (see `DictationSettings.reusesTranscripts`).
    var chunkLanguage: String?
    /// The chunks recognised on this Mac because the provider couldn't be reached (see `OfflineFallback`), in order; nil
    /// when there were none. A retry with the provider sends them to it again.
    var onDeviceChunks: [Int]?
    var timing: Timing?
    /// What processing it cost so far in USD, retries included (nil when nothing could be priced).
    var cost: Double?
    /// Its words are in the usage totals (so re-transcribing it doesn't count them twice).
    var counted: Bool?
    /// The app profile it was made with (see AppProfile), so a retry uses that profile again while it exists; nil when
    /// none applied.
    var profileID: String?
    /// That profile's name, for History.
    var profileName: String?
    /// The kind of app whose recommended clean-up strength applied (`AppCategory`: "chat", "email", "code"), for
    /// History and a retry; nil when none did.
    var recommendation: String?
    /// "translate" for a translation dictation (see `TranslationTarget.recordMode`), "command" for an edit of a selection
    /// by voice (see `SelectionCommand.recordMode`), nil for plain dictation: records from before translation, and older
    /// versions reading newer ones, see a dictation.
    var mode: String?
    /// The language a translation dictation is written in (`TranslationTarget.id`).
    var targetLanguage: String?
    /// How many characters the selection an edit worked on had. Neither the selection nor the rewrite (or the answer to
    /// a question about it) is kept: they can be anything the user had open (a contract, a private message), and History
    /// keeps entries for days. Only its instruction is, as the transcript.
    var selectionLength: Int?

    /// An edit of a selection by voice rather than a dictation. Without its selection it can't be run again.
    var isCommand: Bool { SelectionCommand.isCommand(mode: mode) }
    /// A question asked by voice (see `AskCommand`), "ask" as its `mode`: its transcript is the question, and `answer` what
    /// came back. Nothing of it went in anywhere unless the user chose Insert, so it's never pasted again, and without the
    /// selection it may have been about (only its length is kept, in `selectionLength`) it isn't run again either.
    var isAsk: Bool { AskCommand.isAsk(mode: mode) }
    /// The answer to a question asked by voice, as the card showed it; nil for anything else, or while it's on its way.
    var answer: String?
    /// A follow-up's (WO-88): the ID of the first question of the conversation it went on, which History's details name;
    /// nil for a question of its own and for anything else.
    var askThread: String?
    /// Not run again from History (Re-transcribe, Redo, Paste last dictation): an edit of a selection, or a question.
    var isRequest: Bool { isCommand || isAsk }

    /// Said with one of the speaker's own modes (WO-124, see `CustomModes`), "custom" as its `mode`: what went in is the
    /// model's rewrite by the mode's instruction. It counts as a dictation (`HistoryKind`), and is billed as a clean-up.
    var isCustom: Bool { CustomModes.isCustom(mode: mode) }
    /// The custom mode's name when it was said, which History shows on its chip and search finds; nil for anything else.
    /// Its instruction isn't kept here: it's in Settings, and a record names the mode only.
    var customModeName: String?
    /// The custom mode's `id`, so a retry runs the same mode again while it's there (and cleans up otherwise).
    var customModeID: String?
    /// What may be wrong with the mode's answer that went in (WO-205, `ModeFault`'s raw value); nil when nothing was found.
    var modeFault: String?
    /// The number or the starred word that fault is about (WO-219), as it was said; the log never has it.
    var modeMissing: String?
    /// What went in before the last Redo replaced it, as 3.19.0 kept it (WO-136): read, never written any more. An entry
    /// that has it reads it as its one earlier version (`versions`), and loses it the first time it's redone again.
    var redoneFrom: String?
    /// The texts Redo and Use this version replaced (WO-142, see `RedoVersions`): newest first, at most three; nil when it
    /// was never redone. Read through `versions`, which takes in an older entry's `redoneFrom`.
    var earlierVersions: [EarlierVersion]?
    /// What made the text it has now, as its version's label (WO-142): set by a redo and by Use this version; nil for the
    /// dictation's own text, whose label `currentLabel` works out.
    var versionLabel: String?

    /// Its earlier versions (WO-142), newest first: those kept, or the one an older version kept as `redoneFrom`.
    var versions: [EarlierVersion] {
        RedoVersions.loaded(earlierVersions, redoneFrom: redoneFrom, label: L("重新整理前", "Before the redo"))
    }

    /// What made the text it has now: a redo's label, else the mode's name, the translation, "As said" or the clean-up at
    /// `strength` (the strength it was dictated with).
    func currentLabel(strength: PolishStrength) -> String {
        versionLabel ?? RedoVersions.label(modeName: isCustom ? customModeName : nil, translation: translation,
                                          asSaid: polishedText == nil, strength: strength)
    }

    /// The text it has now as a version, labelled `label`, kept at `date`: what a redo or Use this version keeps when it
    /// replaces it, with the fields that put it back as it was.
    func currentVersion(label: String, at date: Date = Date()) -> EarlierVersion {
        EarlierVersion(text: outputText, label: label, at: date, polishedText: polishedText, insertedText: insertedText,
                       mode: mode, targetLanguage: targetLanguage, customModeName: customModeName, customModeID: customModeID)
    }

    /// Keeps `earlier`, the text a redo just replaced, as its newest earlier version (WO-142); `redoneFrom` goes with it.
    mutating func keep(_ earlier: EarlierVersion) {
        earlierVersions = RedoVersions.push(earlier, into: versions, current: outputText)
        redoneFrom = nil
    }

    /// It's finished and has its text, so a retry that comes to nothing leaves it as it is (`RedoVersions.keptThroughRetry`).
    var isKeptThroughRetry: Bool {
        RedoVersions.keptThroughRetry(finished: status.pruningKind == .finished, current: outputText)
    }

    /// This run of a retry as History keeps it once it came to nothing: the entry as it was `before`, with what the run cost.
    func putBack(_ before: DictationRecord) -> DictationRecord {
        var kept = before
        kept.cost = cost
        kept.counted = before.counted ?? counted
        return kept
    }

    /// This run as History keeps it once Esc stopped it: cancelled, for a day. A retry's entry (`before`) doesn't become
    /// that: it's put back when it had its text, and stays what it was (failed, with its recording to send again) otherwise.
    func stopped(retrying before: DictationRecord?) -> DictationRecord {
        guard let before, before.id == id else {
            var kept = self
            kept.status = .cancelled
            return kept
        }
        if before.isKeptThroughRetry { return putBack(before) }
        var kept = self
        kept.status = before.status.pruningKind == .inProgress ? .failed : before.status
        kept.error = before.error
        return kept
    }

    /// Makes `version` its text again, as it was made (Use this version, WO-142): its clean-up, what went in, its mode
    /// and its mode's name. One an older version kept knows only its text, which comes back as the clean-up's (or as said,
    /// when it's the transcript) of a plain dictation.
    mutating func restore(_ version: EarlierVersion) {
        if version.at == nil, version.polishedText == nil, version.mode == nil {
            polishedText = version.text.unicodeScalars.elementsEqual(rawText.unicodeScalars) ? nil : version.text
            insertedText = nil
            mode = nil
            targetLanguage = nil
            customModeName = nil
            customModeID = nil
        } else {
            polishedText = version.polishedText
            insertedText = version.insertedText
            mode = version.mode
            targetLanguage = version.targetLanguage
            customModeName = version.customModeName
            customModeID = version.customModeID
        }
        versionLabel = version.label
        modeFault = nil
        modeMissing = nil
        status = .done
        error = nil
    }

    /// What a translation dictation is translated into; nil for plain dictation. A retry translates it again.
    var translation: TranslationTarget? {
        get { TranslationTarget(mode: mode, targetLanguage: targetLanguage) }
        set {
            mode = newValue == nil ? nil : TranslationTarget.recordMode
            targetLanguage = newValue?.id
        }
    }

    /// Where the audio came from: nil for a dictation, `.file` for a transcribed audio or video file (see FileTranscriber).
    var source: RecordSource?
    /// The name of the file it was transcribed from.
    var sourceName: String?

    /// Where the wait after the key was released went, in seconds.
    struct Timing: Codable, Equatable {
        /// Release → complete raw transcript (only the last chunk is usually left by then).
        var transcription: Double?
        /// Chunks the backup speech-to-text route answered because the main one was late or failed.
        var transcriptionBackupChunks: Int?
        var polishFirstToken: Double?
        var polish: Double?
        var polishModel: String?
        var usedBackup: Bool?
        /// The last segment's transcript came from a speculative tail, sent while the speaker paused before letting go.
        var speculativeTail: Bool?
        /// The speech-to-text route that answered the last segment transcribed: "primary" or "backup".
        var lastChunkRoute: String?
        /// How long the clean-up taken over at release had been running by then (started while the speaker paused).
        var polishHeadStart: Double?
        /// A long dictation's parts whose clean-up was sent while recording (see EarlyPolish), of `polishParts`.
        var polishPartsEarly: Int?
        /// How many parts the clean-up was in, when some were sent while recording.
        var polishParts: Int?
        /// A long dictation's parts also asked on their own whose answer wasn't used, billed all the same (see
        /// RaceBilling).
        var polishExtraRequests: Int?
        /// How many of `polishExtraRequests` were cancelled once sent, and so billed at an estimate.
        var polishExtraEstimated: Int?
        /// The clean-up was sent the text around the cursor to spell names by (see CursorContext); the text isn't kept.
        var usedContext: Bool?
        /// It was run again after its own run (`Reliability.Rerun`): the times are that run's, not a wait after the key.
        var rerun: String?
        /// Release → the text ready and handed over for delivery (focus is checked, then it's pasted or copied at once).
        var delivered: Double?
        /// "pasted"; "scratchpad" (typed into the Scratchpad's editor); "copied" (focus wasn't a text field); "failed"
        /// (the paste didn't land, or wasn't allowed; the text is on the clipboard).
        var delivery: String?

        /// "转写 0.8 秒 · 整理 1.2 秒（首字 0.4 秒，备用 deepseek/…）"
        var summary: String? {
            func secs(_ value: Double) -> String { String(format: "%.1f", value) + L(" 秒", " s") }
            var parts: [String] = []
            if let transcription {
                let backup = transcriptionBackupChunks.map { $0 == 1 ? L("（备用转写 1 段）", " (backup for 1 segment)") : L("（备用转写 \($0) 段）", " (backup for \($0) segments)") } ?? ""
                parts.append(L("转写 ", "Transcription ") + secs(transcription) + backup)
            }
            if let polish {
                var detail: [String] = []
                if let polishFirstToken { detail.append(L("首字 ", "first token ") + secs(polishFirstToken)) }
                if let polishModel { detail.append((usedBackup == true ? L("备用 ", "backup ") : "") + polishModel) }
                if usedContext == true { detail.append(L("参考了光标附近的文字", "with text around the cursor")) }
                if let polishPartsEarly, let polishParts {
                    detail.append(L("\(polishPartsEarly)/\(polishParts) 段提前开始", "\(polishPartsEarly) of \(polishParts) parts started early"))
                }
                if let polishExtraRequests, polishExtraRequests > 0 {
                    // "≈": some were cancelled once sent, and billed at an estimate of their prompt.
                    detail.append((polishExtraEstimated ?? 0) > 0
                                  ? L("额外请求 \(polishExtraRequests) 个（费用≈）", "extra requests: \(polishExtraRequests) (cost ≈)")
                                  : L("额外请求 \(polishExtraRequests) 个", "extra requests: \(polishExtraRequests)"))
                }
                parts.append(L("整理 ", "Clean-up ") + secs(polish)
                             + (detail.isEmpty ? "" : L("（", " (") + detail.joined(separator: L("，", ", ")) + L("）", ")")))
            }
            return parts.isEmpty ? nil : parts.joined(separator: " · ")
        }
    }

    /// What the speaker said: cleaned up, or as transcribed. Word counts go by it, not by what snippets put in.
    var finalText: String { polishedText ?? rawText }
    /// What was (or would be) inserted: the final text with its snippets expanded.
    var outputText: String { insertedText ?? finalText }
    /// What Copy, ⌘C and a drag take (WO-97): a question's answer, when it has one; anything else's `outputText`.
    var copiedText: String {
        if isAsk, let answer, !answer.isEmpty { return answer }
        return outputText
    }
    /// Whether Copy takes the answer, not the text shown first (the question).
    var copiesAnswer: Bool { isAsk && !(answer ?? "").isEmpty }

    /// Transcribed from a file rather than dictated: never pasted, and not in the Home page's dictation totals.
    var isFile: Bool { source == .file }
    /// What History's filter chips file it under (WO-99): a dictation, question, edit, translation or file.
    var kind: HistoryKind { HistoryKind.of(mode: mode, isFile: isFile) }

    var folder: URL { AppPaths.sessions.appendingPathComponent(id, isDirectory: true) }
    var audioURL: URL { folder.appendingPathComponent("audio.wav") }
    /// Where a file's sound is written while it's read; renamed to `audioURL` once all of it is there.
    var partialAudioURL: URL { folder.appendingPathComponent("audio.partial.wav") }
    var hasAudio: Bool { FileManager.default.fileExists(atPath: audioURL.path) }
    /// Its recording lacks some of what was said (see `HistoryLoading.isCutShort`).
    var isRecordingCutShort: Bool {
        guard let size = (try? FileManager.default.attributesOfItem(atPath: audioURL.path))?[.size] as? NSNumber else { return false }
        return HistoryLoading.isCutShort(recording: size.int64Value, duration: duration)
    }
    /// History can play its recording (see RecordingPlayback).
    var isPlayable: Bool { RecordingPlayback.isPlayable(status: status.rawValue, hasAudio: hasAudio) }

    /// This dictation as History exports it. A record keeps no time zone, so its time is written in this Mac's, with the
    /// offset that zone had on that date.
    var exportEntry: HistoryExport.Entry {
        HistoryExport.Entry(date: date, utcOffsetMinutes: HistoryExport.utcOffsetMinutes(at: date, in: .current), duration: duration,
                            status: status.rawValue, finalText: finalText, rawText: rawText, cost: cost)
    }
}

/// How long finished dictations are kept. The recording is the big part (about 1.9 MB per minute
/// of 16 kHz WAV); the text is a few KB.
enum HistoryRetention: String, CaseIterable, Identifiable {
    case none, day, week, month, year, forever

    var id: String { rawValue }

    var label: String {
        switch self {
        case .none: return L("不保存录音", "Don't keep recordings")
        case .day: return L("保存 1 天", "1 day")
        case .week: return L("保存 7 天", "7 days")
        case .month: return L("保存 1 个月", "1 month")
        case .year: return L("保存 1 年", "1 year")
        case .forever: return L("永不删除", "Forever")
        }
    }

    /// nil = never expires.
    var maxAge: TimeInterval? {
        let day: TimeInterval = 24 * 60 * 60
        switch self {
        case .none: return 0
        case .day: return day
        case .week: return 7 * day
        case .month: return 30 * day
        case .year: return 365 * day
        case .forever: return nil
        }
    }
}

/// Writes History's records and the usage ledger off the main thread (docs/DESIGN.md §Persistence). Flushed at quit,
/// after the session has saved what it was doing (see `AppDelegate.applicationWillTerminate`).
enum AppDataWrites {
    static let queue = WriteQueue(label: "OpenTypeless.AppDataWrites", onRetry: { url, error in
        AppLog.info("storage", "trying again to write \(describe(url, error))")
    }, onFailure: { url, error in
        AppLog.info("storage", "couldn't write \(describe(url, error))")
        // Its folder was deleted meanwhile: nothing was to be kept.
        guard (error as? CocoaError)?.code != .fileNoSuchFile else { return }
        Task { @MainActor in onCantSave?() }
    })

    /// A write was given up, the disk full most likely.
    @MainActor static var onCantSave: (() -> Void)?

    private static func describe(_ url: URL, _ error: Error) -> String {
        let failure = error as NSError
        return "\(url.lastPathComponent) (\(failure.domain) \(failure.code))"
    }
}

/// Where History's deleted dictations wait while their Undo lasts (WO-69, see `HistoryTrash`): `Trash` beside
/// `Sessions`, so loading History and measuring its storage never see them. Emptied at quit and at launch.
enum DeletedDictations {
    static var trash: HistoryTrash {
        HistoryTrash(folder: AppPaths.support.appendingPathComponent("Trash", isDirectory: true))
    }
}

/// Every dictation is saved (audio + transcripts) so nothing is ever lost to a failure. What expires, by the
/// retention setting and a cap on the recordings' total size, is decided by `HistoryPruning`: finished dictations
/// lose their recording first and their text later; failed ones keep theirs for at least a month, so they can be
/// re-sent.
@MainActor
final class HistoryStore: ObservableObject {
    static let shared = HistoryStore()

    @Published private(set) var records: [DictationRecord] = [] {
        didSet { revision &+= 1 }
    }
    /// Bumped whenever `records` changes at all, so History's list is worked out again only then (WO-109).
    private(set) var revision = 0
    /// Bumped whenever files are written or removed, so views can refresh the storage figure.
    @Published private(set) var changeCount = 0

    private var retentionTimer: Timer?
    /// Recording sizes by record ID (0 = none), measured once a dictation is over, since its recording doesn't change
    /// after that: the size cap then doesn't look at every file on disk after each dictation.
    private var audioSizes: [String: Int64] = [:]

    private init() {
        pendingDeletes = PendingDeletes(lifetime: Self.undoSeconds)
        // What a delete left when the app last stopped without quitting (a crash): its Undo is long gone.
        DeletedDictations.trash.empty()
        load()
        // Expiry is by age, so a menu-bar app that runs for days has to check on its own.
        retentionTimer = Timer.scheduledTimer(withTimeInterval: 60 * 60, repeats: true) { _ in
            Task { @MainActor in HistoryStore.shared.applyRetention() }
        }
    }

    /// Record IDs (and their folders' names) are the local time in a fixed format: ASCII digits and the Gregorian calendar
    /// whatever the user's region (a Buddhist or Japanese calendar, Arabic-Indic digits), as on Windows (QA1480).
    private static let idFormatter: DateFormatter = {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.calendar = Calendar(identifier: .gregorian)
        // The current zone, followed when it changes while the app runs (the formatter is made once).
        formatter.timeZone = .autoupdatingCurrent
        formatter.dateFormat = "yyyyMMdd-HHmmss"
        return formatter
    }()

    func create() -> DictationRecord {
        let id = Self.idFormatter.string(from: Date()) + "-" + UUID().uuidString.prefix(4)
        var record = DictationRecord(id: String(id), date: Date())
        record.chunkLayout = Chunker.layout
        try? FileManager.default.createDirectory(at: record.folder, withIntermediateDirectories: true)
        records.insert(record, at: 0)
        save(record)
        return record
    }

    /// UI snapshots only (WO-84's `history-question-<lang>.png`): `record` first in History, never saved; the closure
    /// returned takes it off again.
    func showSnapshotSample(_ record: DictationRecord) -> () -> Void {
        records.insert(record, at: 0)
        return { [weak self] in self?.records.removeAll { $0.id == record.id } }
    }

    /// How many records there are of each kind, for History's filter chips (WO-99).
    func kindCounts() -> [HistoryKind: Int] { HistoryKinds.counts(records.lazy.map(\.kind)) }

    /// The Ask conversation `record` is in, oldest first (WO-99): its first question and the follow-ups that point to it;
    /// empty for a record in none.
    func conversation(of record: DictationRecord) -> [DictationRecord] {
        guard record.isAsk else { return [] }
        return AskThreads.conversation(of: record.id, thread: record.askThread, in: records, id: \.id, thread: \.askThread,
                                       date: \.date)
    }

    func update(_ record: DictationRecord) {
        if let index = records.firstIndex(where: { $0.id == record.id }) {
            records[index] = record
        } else {
            records.insert(record, at: 0)
        }
        save(record)
        changeCount += 1
        if record.status == .done || record.status == .polishFailed { applyRetention() }
    }

    /// The dictations deleted while their Undo lasts (WO-69, WO-79): each one's folder waits in
    /// `DeletedDictations.trash` until its own deadline, so a second delete (or a held ⌫) never makes an earlier one
    /// final. Undo brings back the newest first.
    @Published private(set) var pendingDeletes: PendingDeletes<DictationRecord>
    /// Fires at the earliest pending deadline.
    private var undoTimer: Timer?

    /// The dictation Undo brings back next; nil when there's nothing to undo.
    var undoable: DictationRecord? { pendingDeletes.newest?.item }
    /// How many deletes can still be undone.
    var undoableCount: Int { pendingDeletes.count }

    /// How long a delete can be undone: the app's one Undo lifetime, 10 s (WO-78).
    static var undoSeconds: TimeInterval { UndoableRemovals.lifetime }

    /// Deletes a dictation for good, at once: what the app itself throws away (a press too short to be speech, a file
    /// whose transcription was cancelled). The user's Delete in History is `deleteWithUndo`.
    func delete(_ record: DictationRecord) {
        RecordingPlayer.shared.stop(recordID: record.id)
        records.removeAll { $0.id == record.id }
        // A save still waiting would write the record back into a folder of its own.
        AppDataWrites.queue.cancel(under: record.folder)
        try? FileManager.default.removeItem(at: record.folder)
        audioSizes[record.id] = nil
        changeCount += 1
    }

    /// History's Delete: takes the dictation off History at once. Its folder (record and recording) is moved to the
    /// trash, and deleted only when the Undo expires or the app quits; one that can't be moved is deleted at once, as
    /// before, with no Undo.
    func deleteWithUndo(_ record: DictationRecord) {
        RecordingPlayer.shared.stop(recordID: record.id)
        records.removeAll { $0.id == record.id }
        // A save still waiting would write the record back into a folder of its own.
        AppDataWrites.queue.cancel(under: record.folder)
        audioSizes[record.id] = nil
        if DeletedDictations.trash.put(record.folder) {
            pendingDeletes.push(record, id: record.id)
            scheduleExpiry()
        } else {
            try? FileManager.default.removeItem(at: record.folder)
        }
        changeCount += 1
    }

    /// Brings back the dictation deleted last, record and recording, where it was by date; nil when there's nothing to
    /// undo or its folder couldn't be moved back. Each call brings back one, newest first.
    @discardableResult
    func undoDelete() -> DictationRecord? {
        guard let entry = pendingDeletes.popNewest() else { return nil }
        scheduleExpiry()
        let record = entry.item
        guard DeletedDictations.trash.restore(record.id, to: record.folder) else { return nil }
        if !records.contains(where: { $0.id == record.id }) {
            let index = records.firstIndex(where: { $0.date < record.date }) ?? records.count
            records.insert(record, at: index)
        }
        // What a save cancelled by the delete would have written.
        save(record)
        changeCount += 1
        return record
    }

    /// Makes final the deletes whose Undo has run out, each at its own deadline; the others keep theirs.
    func expireDeletes(at now: Date = Date()) {
        for entry in pendingDeletes.expire(at: now) {
            DeletedDictations.trash.purge(entry.id)
        }
        scheduleExpiry()
    }

    /// One timer for the earliest pending deadline (at most `undoSeconds` away, should the clock have been set back).
    private func scheduleExpiry() {
        undoTimer?.invalidate()
        undoTimer = nil
        guard let deadline = pendingDeletes.nextDeadline else { return }
        let wait = min(max(deadline.timeIntervalSinceNow, 0.05), Self.undoSeconds)
        undoTimer = Timer.scheduledTimer(withTimeInterval: wait, repeats: false) { _ in
            Task { @MainActor in HistoryStore.shared.expireDeletes() }
        }
    }

    /// Encodes the record here, on the main thread, and leaves the writing to `AppDataWrites` (see `WriteQueue`): a
    /// dictation is saved several times, and a write can take long while something else holds the disk.
    private func save(_ record: DictationRecord) {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        encoder.dateEncodingStrategy = .iso8601
        guard let data = AppLog.during("history.save", { try? encoder.encode(record) }) else { return }
        AppDataWrites.queue.enqueue(data, to: record.folder.appendingPathComponent("session.json"))
    }

    /// Every dictation has been read (see `load`); until then `records` holds the newest `HistoryLoading.firstPage`
    /// and those made since launch, and retention waits.
    private(set) var isLoaded = false
    /// What waits for every dictation to be read (see `whenLoaded`).
    private var waitingForLoad: [@MainActor () -> Void] = []

    /// Runs `body` once every dictation has been read: now, if they have been.
    func whenLoaded(_ body: @escaping @MainActor () -> Void) {
        if isLoaded { body() } else { waitingForLoad.append(body) }
    }

    /// Reads the dictations' `session.json` files at launch (WO-56). Text is kept forever, so there can be thousands:
    /// the main thread (its step, `AppLog.step`) reads only the newest `HistoryLoading.firstPage`, which the window, the
    /// panel and Paste Last show, and the rest is read on a background thread, spread over the cores, and merged in.
    private func load() {
        let started = ProcessInfo.processInfo.systemUptime
        let sessions = AppPaths.sessions
        let (others, unread) = AppLog.during("history.load") { () -> ([String], [String]) in
            let names = (try? FileManager.default.contentsOfDirectory(atPath: sessions.path)) ?? []
            let split = HistoryLoading.split(names)
            let read = Self.read(split.first, in: sessions)
            var first = adopt(read.loaded)
            first.sort { $0.date > $1.date }
            records = first
            return (split.others, read.unavailable)
        }
        let firstPage = Self.milliseconds(since: started)
        guard !others.isEmpty else {
            finishLoading([], started: started, firstPage: firstPage)
            readAgain(unread, attempt: 0)
            return
        }
        Task.detached(priority: .userInitiated) {
            let rest = HistoryStore.read(others, in: sessions)
            await MainActor.run {
                HistoryStore.shared.finishLoading(rest.loaded, started: started, firstPage: firstPage)
                HistoryStore.shared.readAgain(unread + rest.unavailable, attempt: 0)
            }
        }
    }

    /// The folders that couldn't be read at launch, something else holding their files, a few times more while the app runs
    /// (`HistoryLoading.retryDelays`); one that still can't be is left alone until the next launch, never written over.
    private func readAgain(_ names: [String], attempt: Int) {
        guard !names.isEmpty else { return }
        guard attempt < HistoryLoading.retryDelays.count else {
            AppLog.info("storage", "history: \(names.count) folders couldn't be read, left as they are")
            return
        }
        let sessions = AppPaths.sessions
        Task.detached(priority: .utility) {
            try? await Task.sleep(nanoseconds: UInt64(HistoryLoading.retryDelays[attempt] * 1_000_000_000))
            let read = HistoryStore.read(names, in: sessions)
            await MainActor.run {
                let store = HistoryStore.shared
                if !read.loaded.isEmpty {
                    let known = Set(store.records.map(\.id))
                    let more = store.adopt(read.loaded.filter { !known.contains($0.record.id) })
                    store.records = (store.records + more).sorted { $0.date > $1.date }
                    store.changeCount += 1
                }
                store.readAgain(read.unavailable, attempt: attempt + 1)
            }
        }
    }

    /// The dictations read off the main thread, merged in by date with those already shown (one made meanwhile is
    /// already there); then retention runs, and what waited for them.
    private func finishLoading(_ rest: [Loaded], started: TimeInterval, firstPage: Int) {
        if !rest.isEmpty {
            AppLog.during("history.merge") {
                let known = Set(records.map(\.id))
                var more = adopt(rest.filter { !known.contains($0.record.id) })
                more.sort { $0.date > $1.date }
                // Both newest first: the older ones almost all come after, so this is a merge, not a sort.
                if let last = records.last, let newest = more.first, newest.date <= last.date {
                    records += more
                } else {
                    records = (records + more).sorted { $0.date > $1.date }
                }
            }
        }
        isLoaded = true
        AppLog.info("storage", "history loaded: \(records.count) dictations (newest \(min(records.count, HistoryLoading.firstPage)) in \(firstPage) ms, all in \(Self.milliseconds(since: started)) ms)")
        applyRetention()
        let waiting = waitingForLoad
        waitingForLoad = []
        for body in waiting { body() }
    }

    /// A dictation as read at launch, with the size of its recording, measured there too so retention doesn't look at
    /// every file on the main thread.
    private struct Loaded {
        var record: DictationRecord
        var audioBytes: Int64
        /// Made from the recording, its own record missing or damaged: to be saved.
        var isRebuilt = false
    }

    private enum Found {
        case loaded(Loaded)
        /// To be looked at again (`readAgain`): the folder's name.
        case unavailable(String)
    }

    /// Reads and decodes the named folders' records, spread over the cores (any thread), and names those to be looked at
    /// again. What's done with a folder without a readable record is `HistoryLoading.action`'s to say; only such a folder
    /// costs more than reading its record.
    nonisolated private static func read(_ names: [String], in sessions: URL) -> (loaded: [Loaded], unavailable: [String]) {
        let found = HistoryLoading.concurrentMap(names) { name -> Found? in
            let folder = sessions.appendingPathComponent(name, isDirectory: true)
            let state: HistoryLoading.RecordState
            do {
                let data = try Data(contentsOf: folder.appendingPathComponent("session.json"))
                let decoder = JSONDecoder()
                decoder.dateDecodingStrategy = .iso8601
                if let record = try? decoder.decode(DictationRecord.self, from: data) {
                    let size = (try? FileManager.default.attributesOfItem(atPath: folder.appendingPathComponent("audio.wav").path)[.size]
                        as? NSNumber)?.int64Value ?? 0
                    return .loaded(Loaded(record: record, audioBytes: size))
                }
                state = HistoryLoading.state(ofUndecodable: data)
            } catch {
                state = (error as? CocoaError)?.code == .fileReadNoSuchFile ? .missing : .unavailable
            }
            return recover(name, in: folder, record: state)
        }
        var loaded: [Loaded] = []
        var unavailable: [String] = []
        for case let item? in found {
            switch item {
            case let .loaded(one): loaded.append(one)
            case let .unavailable(name): unavailable.append(name)
            }
        }
        return (loaded, unavailable)
    }

    /// A folder whose record is missing, damaged or can't be read now: nil when it's left as it is.
    nonisolated private static func recover(_ name: String, in folder: URL, record state: HistoryLoading.RecordState) -> Found? {
        let files = FileManager.default
        var isFolder: ObjCBool = false
        // A file among the folders (.DS_Store) has no record to miss.
        guard files.fileExists(atPath: folder.path, isDirectory: &isFolder), isFolder.boolValue else { return nil }
        guard let children = try? files.contentsOfDirectory(atPath: folder.path),
              // There after all: written since.
              state != .missing || !children.contains("session.json") else { return .unavailable(name) }
        var audioBytes: Int64?
        var writtenAt: Date?
        for sound in ["audio.wav", "audio.partial.wav"] where children.contains(sound) {
            guard let attributes = try? files.attributesOfItem(atPath: folder.appendingPathComponent(sound).path),
                  let size = (attributes[.size] as? NSNumber)?.int64Value else { return .unavailable(name) }
            if sound == "audio.wav" { audioBytes = size }
            let modified = attributes[.modificationDate] as? Date ?? .distantPast
            writtenAt = max(writtenAt ?? .distantPast, modified)
        }
        let inUse = writtenAt.map { abs($0.timeIntervalSinceNow) < HistoryLoading.inUseSeconds } ?? false
        let hasOthers = children.contains { !["audio.wav", "audio.partial.wav", "session.json"].contains($0) }
        switch HistoryLoading.action(record: state, audioBytes: audioBytes, inUse: inUse, hasOthers: hasOthers) {
        case .load, .leave:
            return nil
        case .retry:
            return .unavailable(name)
        case .removeEmpty:
            try? files.removeItem(at: folder)
            return nil
        case .rebuild:
            // Kept beside the new one; while it can't be moved, nothing takes its place.
            if state == .damaged, SafeFile.moveAside(folder.appendingPathComponent("session.json")) == nil { return .unavailable(name) }
            var record = DictationRecord(id: name, date: HistoryLoading.date(ofFolder: name, in: .current) ?? writtenAt ?? Date())
            record.duration = HistoryLoading.seconds(ofRecording: audioBytes ?? 0)
            record.status = .failed
            return .loaded(Loaded(record: record, audioBytes: audioBytes ?? 0, isRebuilt: true))
        }
    }

    /// Takes in records just read: their recordings' sizes, and a record still "recording"/"processing", which means
    /// the app quit mid-way; the audio is on disk, so it's surfaced as failed and retryable. So is one made from its
    /// recording, which is saved now.
    private func adopt(_ loaded: [Loaded]) -> [DictationRecord] {
        let rebuilt = loaded.count(where: \.isRebuilt)
        if rebuilt > 0 { AppLog.info("storage", "history: \(rebuilt) records made again from their recordings") }
        return loaded.map { item in
            var record = item.record
            if record.status.pruningKind != .inProgress { audioSizes[record.id] = item.audioBytes }
            if record.status == .recording || record.status == .processing {
                record.status = .failed
                // Quit while a file was still being read: what was read of it is no use.
                if record.isFile && !record.hasAudio { try? FileManager.default.removeItem(at: record.partialAudioURL) }
                record.error = FileTranscription.interruptedMessage(isFile: record.isFile, hasAudio: record.hasAudio)
                save(record)
            } else if item.isRebuilt {
                record.error = FileTranscription.interruptedMessage(isFile: false, hasAudio: true)
                save(record)
            }
            return record
        }
    }

    nonisolated private static func milliseconds(since start: TimeInterval) -> Int {
        Int(((ProcessInfo.processInfo.systemUptime - start) * 1000).rounded())
    }

    /// Deletes what has expired by the retention setting, and the oldest recordings while they take more than
    /// `HistoryPruning.audioBudget` (see HistoryPruning).
    func applyRetention() {
        // Until every dictation is read, the oldest aren't in `records` to be weighed (see `load`).
        guard isLoaded else { return }
        let entries = records.map { HistoryPruning.Entry(kind: $0.status.pruningKind, date: $0.date, audioBytes: audioBytes(of: $0)) }
        let actions = HistoryPruning.plan(entries, maxAge: AppSettings.shared.historyRetention.maxAge)
        var kept: [DictationRecord] = []
        var changed = false
        for (record, action) in zip(records, actions) {
            switch action {
            case .keep:
                kept.append(record)
            case .removeAudio:
                RecordingPlayer.shared.stop(recordID: record.id)
                try? FileManager.default.removeItem(at: record.audioURL)
                audioSizes[record.id] = 0
                kept.append(record)
                changed = true
            case .remove:
                RecordingPlayer.shared.stop(recordID: record.id)
                AppDataWrites.queue.cancel(under: record.folder)
                try? FileManager.default.removeItem(at: record.folder)
                audioSizes[record.id] = nil
                changed = true
            }
        }
        // Runs after every dictation and hourly: publishing when nothing expired would redraw History and walk every
        // recording again to measure the storage.
        guard changed else { return }
        records = kept
        changeCount += 1
    }

    private func audioBytes(of record: DictationRecord) -> Int64 {
        if let known = audioSizes[record.id] { return known }
        let size = (try? FileManager.default.attributesOfItem(atPath: record.audioURL.path)[.size] as? NSNumber)?.int64Value ?? 0
        // One still being recorded is measured again next time.
        if record.status.pruningKind != .inProgress { audioSizes[record.id] = size }
        return size
    }

    /// Bytes used by every saved dictation (recordings and transcripts).
    nonisolated static func storageBytes() -> Int64 {
        let keys: Set<URLResourceKey> = [.totalFileAllocatedSizeKey, .isRegularFileKey]
        guard let files = FileManager.default.enumerator(at: AppPaths.sessions, includingPropertiesForKeys: Array(keys))
        else { return 0 }
        var total: Int64 = 0
        for case let url as URL in files {
            guard let values = try? url.resourceValues(forKeys: keys), values.isRegularFile == true else { continue }
            total += Int64(values.totalFileAllocatedSize ?? 0)
        }
        return total
    }
}
