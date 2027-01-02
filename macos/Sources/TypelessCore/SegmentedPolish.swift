import Foundation

/// The clean-up of one transcript: in one request, or in parts when it is long (see SegmentedPolish).
public struct SegmentedPolishResult: Sendable {
    public struct Part: Sendable {
        /// This part of the transcript, as spoken.
        public let transcript: String
        /// The clean-up's answer, when one came back. Kept even when it isn't used: it was billed all the same.
        public let answer: HedgedPolishResult?
        /// Why `transcript` goes in as spoken instead, or nil when the answer is used.
        public let fallback: PolishFallback?
        /// What went wrong when no answer came back.
        public let error: APIError?
        /// The first answer, given the parts around it, when it was unusable because of them and the part was asked again
        /// on its own (see `SegmentedPolish.retriedAlone`); billed all the same.
        public var rejected: HedgedPolishResult? = nil
        /// The answer to the part's request on its own, sent alongside the first one (see `SegmentedPolish.runParts`),
        /// when it came back and the first answer was used; billed all the same (see RaceBilling).
        public var raced: HedgedPolishResult? = nil
        /// That request on its own, when it was sent and then cancelled because the first answer was used: billed at an
        /// estimate of its prompt's input tokens (see RaceBilling).
        public var racedCancelled: CancelledPolish? = nil

        /// What this part contributes to the text.
        public var text: String { fallback == nil ? answer?.result.text ?? transcript : transcript }
    }

    /// The text to insert: each part's clean-up, or the part as spoken where that was unusable.
    public internal(set) var text: String
    public let parts: [Part]
    /// From the start until the first token of the part that answered first.
    public let firstTokenSeconds: Double
    /// From the start until the last part was in.
    public let totalSeconds: Double
    /// The answer to laying the joined parts out again as a whole (see SegmentedPolish), when one was asked for and came
    /// back; kept even when it isn't used, since it was billed all the same.
    public internal(set) var relayout: HedgedPolishResult? = nil
    /// Whether `text` is the whole laid out again, rather than the parts as they were joined.
    public internal(set) var relaid = false
    /// How many of `parts` got the answer to a request sent while the speaker was still talking (see EarlyPolish).
    public internal(set) var earlyParts = 0
    /// What may be wrong with a mode's answer, which goes in all the same (WO-205, see `ModeAnswerCheck`); a mode's only.
    public internal(set) var fault: ModeFault? = nil
    /// The number or starred word `fault` is about, as it was said (WO-219); shown and kept in History, never logged.
    public internal(set) var missing: String? = nil

    /// Every answer that came back, used or not, for pricing.
    public var answers: [HedgedPolishResult] {
        parts.flatMap { [$0.rejected, $0.raced, $0.answer].compactMap { $0 } } + (relayout.map { [$0] } ?? [])
    }
    /// Every request this clean-up is billed for: each answer that came back (used or not), each request a hedge
    /// cancelled, and each part's request on its own that was cancelled once sent (at an estimate, see RaceBilling).
    public var billed: [BilledRequest] {
        answers.flatMap { answer in
            [BilledRequest(model: answer.model, provider: answer.provider, usage: answer.result.usage)]
                + answer.cancelled.map { BilledRequest(model: $0.model, provider: $0.provider, usage: $0.usage) }
        } + parts.compactMap(\.racedCancelled).map { BilledRequest(model: $0.model, provider: $0.provider, usage: $0.usage) }
    }
    /// The parts that go in as spoken.
    public var fallbacks: [Part] { parts.filter { $0.fallback != nil } }
    /// The model that answered (the first part's, should the backup have answered some parts).
    public var model: String { answers.first?.model ?? "" }
    public var usedBackup: Bool { answers.contains { $0.usedBackup } }
}

/// One request a clean-up is billed for (see `SegmentedPolishResult.billed`): what it used, as the server reported it or
/// as estimated, and the model and provider it is priced with.
public struct BilledRequest: Sendable {
    public let model: String
    public let provider: ProviderID
    public let usage: RequestUsage?
}

/// The end of the part before one part of a long transcript and the start of the one after it, as spoken; nil where
/// there's none.
public struct SurroundingParts: Sendable, Equatable {
    public var before: String?
    public var after: String?

    public init(before: String?, after: String?) {
        self.before = before
        self.after = after
    }
}

/// Long transcripts are cleaned up in parts. Asked to clean up a long dictation in one go, models summarise it instead:
/// of 54 real dictations of a minute or more, 15 came back with under 60% of their words (the worst 2,023 → 379), often
/// rewritten into numbered lists. A part of a few hundred words gets edited as asked. The parts are split at sentence
/// ends, cleaned up in parallel with the same prompt, checked one by one, and joined again, so a long dictation is also
/// ready sooner. The text around the cursor (see CursorContext), when there is some, goes with every part, since each
/// is a request of its own and a name can come up in any of them; it's at most a few hundred tokens, and only long
/// dictations have more than one part.
///
/// A part can't see the others, so a correction of something in the part before, a list that goes on across the split or
/// the layout of the whole was lost at the seams. So each part of a dictation also gets, as reference, the end of the part
/// before it and the start of the one after (`surroundingWords` words each, as spoken), in blocks of their own with a note
/// (see `Prompts.polishUserMessage`). An answer that copied text from them beyond a name is caught like one that copied
/// the text around the cursor (`Prompts.copiedContext`), and that part goes in as spoken. And where the text's layout is
/// the point (`Prompts.relayouts`), the joined parts are laid out again as a whole by one more request that may only
/// change line breaks and list markers: its answer is used only when it is the joined text exactly, but for those
/// (`Prompts.onlyLayoutChanged`), so it can't reword anything, and only when it comes back in time (`relayoutTimeout`).
public enum SegmentedPolish {
    /// Up to this many words (see WordCount: a Chinese character is one) a transcript goes in one request: about a
    /// minute and a half of Chinese, or two and a half of English.
    public static let singleRequestLimit = 400
    /// What a part aims for when a transcript is split.
    static let partSize = 300

    public static func needsParts(_ transcript: String) -> Bool {
        WordCount.count(transcript) > singleRequestLimit
    }

    /// How much of each neighbouring part goes with a part, at most, in words.
    static let surroundingWords = partSize / 2

    /// The longest joined text that is laid out again (about five minutes of speech): the request writes all of it out
    /// again, so a longer one would keep the dictation waiting.
    static let relayoutLimit = 2000

    /// How long laying the joined text out again may take before the text goes in as joined: a few seconds for the answer
    /// to start, then the time a fast model takes to write it all out again.
    public static func relayoutTimeout(_ text: String) -> Double { min(20, 3 + Double(text.utf16.count) * 0.006) }

    /// The neighbouring parts' text that goes with part `index` of `texts`: the end of the part before and the start of the
    /// part after, whole sentences where they fit in `surroundingWords`. Nil for a transcript in one part.
    static func surrounding(_ texts: [String], _ index: Int) -> SurroundingParts? {
        guard texts.count > 1 else { return nil }
        return SurroundingParts(before: index > 0 ? excerpt(texts[index - 1], fromEnd: true) : nil,
                                after: index + 1 < texts.count ? excerpt(texts[index + 1], fromEnd: false) : nil)
    }

    /// Up to `surroundingWords` words of `text` from its end (or its start): whole sentences, or when the nearest sentence
    /// is longer than that, its nearest words.
    static func excerpt(_ text: String, fromEnd: Bool) -> String {
        let sentences = split(text.trimmingCharacters(in: .whitespacesAndNewlines), at: isSentenceEnd)
        var taken = take(sentences, fromEnd: fromEnd)
        if taken.isEmpty, let nearest = fromEnd ? sentences.last : sentences.first {
            taken = take(split(nearest, at: isWordEnd), fromEnd: fromEnd)
        }
        return taken.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// The pieces nearest the end (or start) that fit in `surroundingWords` together, in their order.
    private static func take(_ pieces: [String], fromEnd: Bool) -> String {
        var taken: [String] = []
        var words = 0
        for piece in fromEnd ? Array(pieces.reversed()) : pieces {
            let size = WordCount.count(piece)
            if words + size > surroundingWords { break }
            taken.append(piece)
            words += size
        }
        return (fromEnd ? Array(taken.reversed()) : taken).joined()
    }

    /// Everything a part's request carried as reference, for `Prompts.copiedContext`: the text around the cursor and the
    /// ends of the parts around it. Nil when there was none.
    static func reference(_ context: String?, _ surrounding: SurroundingParts?) -> String? {
        let all = [context, surrounding?.before, surrounding?.after].compactMap { $0 }
            .filter { !$0.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }
        return all.isEmpty ? nil : all.joined(separator: "\n")
    }

    /// What, in a part's answer given the parts around it, the reference itself explains: it took their text over
    /// (`copied`), or wrote them out too (`answered`: much longer; `unrelated`: far from the part). The eval of long
    /// dictations (eval/polish-long.json, Dec 2026) had one part in most of them go in as spoken this way, its fillers
    /// kept. Such a part is asked again on its own, as parts were before they had a reference: a correction across the
    /// seam then stays in the next part, as spoken, and the part is still cleaned up. The other reasons (cut off, a
    /// summary) have nothing to do with the reference.
    static let retriedAlone: Set<PolishFallback> = [.copied, .answered, .unrelated]

    /// How long after a part's request with the parts around it the one on its own goes out (see `runParts`).
    static let aloneDelay = 0.1

    /// How a part's answer is checked: a translation as one, a clean-up against the part and what its request carried.
    private struct Check: Sendable {
        let translation: TranslationTarget?
        let vocabulary: [String]
        let context: String?
        let strength: PolishStrength

        /// Why `answer` can't go in for part `text`, given `surrounding` as its reference, or nil when it can.
        func unusable(_ text: String, _ answer: HedgedPolishResult, _ surrounding: SurroundingParts?) -> PolishFallback? {
            let output = answer.result.text, truncated = answer.result.truncated
            if let translation {
                return Prompts.translationFallback(input: text, output: output, truncated: truncated, target: translation,
                                                   vocabulary: vocabulary)
            }
            return Prompts.fallback(input: text, output: output, truncated: truncated,
                                    context: SegmentedPolish.reference(context, surrounding), strength: strength)
        }
    }

    /// The parts `transcript` is cleaned up in: itself, untouched, unless it's long. A long one is split at sentence
    /// ends into parts of about the same size; a sentence too long to fit is split at commas, and only a run-on without
    /// either (speech recognition sometimes leaves Chinese unpunctuated) between words or characters.
    public static func parts(of transcript: String) -> [String] {
        partsAndBreaks(of: transcript).map(\.text)
    }

    /// `parts(of:)`, each with the number of line breaks that follow it in the transcript (none after the last).
    ///
    /// Each part but the last two is filled up to about `partSize` from the start; only the last two are made about the
    /// same size, as the whole used to be. So a part never depends on what is said after the part that follows it, and
    /// while the speaker is still talking the parts said a while ago are already what this split will make of them once
    /// they stop (see EarlyPolish).
    static func partsAndBreaks(of transcript: String) -> [(text: String, breaksAfter: Int)] {
        guard needsParts(transcript) else { return [(transcript, 0)] }
        let filled = fill(pieces(of: transcript.trimmingCharacters(in: .whitespacesAndNewlines)), target: Double(partSize))
        // The last two parts are balanced against each other.
        let head = filled.count > 2 ? Array(filled.dropLast(2)) : []
        let tail = Array(filled.dropFirst(head.count).joined())
        let parts = head.map { merged($0) } + balanced(tail)
        return parts.compactMap { part in
            let trimmed = part.text.trimmingCharacters(in: .whitespacesAndNewlines)
            guard !trimmed.isEmpty else { return nil }
            // What ends a piece (the space and line breaks after a sentence) stays with it, so the breaks between two
            // parts are at the end of the first.
            return (trimmed, part.text.reversed().prefix(while: \.isWhitespace).filter(\.isNewline).count)
        }
    }

    typealias Piece = (text: String, words: Int)

    /// `text` cut at sentence ends, each with its size in words; a sentence too long to fit is cut at commas, and only a
    /// run-on without either (speech recognition sometimes leaves Chinese unpunctuated) between words or characters.
    static func pieces(of text: String) -> [Piece] {
        let limit = partSize / 2
        return split(text, at: isSentenceEnd).flatMap { sentence -> [String] in
            guard WordCount.count(sentence) > limit else { return [sentence] }
            return split(sentence, at: isClauseEnd).flatMap { clause -> [String] in
                WordCount.count(clause) > limit ? split(clause, at: isWordEnd) : [clause]
            }
        }.map { (text: $0, words: WordCount.count($0)) }
    }

    /// `pieces` in parts of about `target` words: a part ends where that leaves it closer to the target than taking the
    /// next piece as well. Where a part ends depends only on the pieces up to the next one.
    static func fill<S: Sequence>(_ pieces: S, target: Double) -> [[Piece]] where S.Element == Piece {
        var parts: [[Piece]] = []
        var current: [Piece] = []
        var words = 0
        for piece in pieces {
            if words > 0, Double(words) + Double(piece.words) / 2 > target {
                parts.append(current)
                current = []
                words = 0
            }
            current.append(piece)
            words += piece.words
        }
        if !current.isEmpty { parts.append(current) }
        return parts
    }

    private static func merged(_ pieces: [Piece]) -> Piece {
        (text: pieces.map(\.text).joined(), words: pieces.reduce(0) { $0 + $1.words })
    }

    /// `pieces` in parts of about the same size, none much over `partSize`.
    private static func balanced(_ pieces: [Piece]) -> [Piece] {
        let total = pieces.reduce(0) { $0 + $1.words }
        guard total > 0 else { return pieces.isEmpty ? [] : [merged(pieces)] }
        let count = (total + partSize - 1) / partSize
        var parts = fill(pieces, target: Double(total) / Double(count)).map { merged($0) }
        // A short leftover goes with the part before it, as long as that doesn't make it too long.
        if parts.count > 1, let last = parts.last, last.words < partSize / 3,
           parts[parts.count - 2].words + last.words <= singleRequestLimit {
            parts.removeLast()
            parts[parts.count - 1].text += last.text
            parts[parts.count - 1].words += last.words
        }
        return parts
    }

    /// The parts of a transcript that begins with `settled` that are certain whatever is said after it, with the text of
    /// the parts around them as their requests send it (see `surrounding`): what `partsAndBreaks(of:)` makes of the longer
    /// transcript starts with these. Its last piece may still go on in what follows, the part it is in may still grow, and
    /// the part before that may be among the last two, which are balanced once the speaker stops: none of those is here.
    public static func settledParts(_ settled: String) -> [(text: String, surrounding: SurroundingParts?)] {
        let texts = settledTexts(settled)
        return texts.indices.dropLast().map { (text: texts[$0], surrounding: surrounding(texts, $0)) }
    }

    /// The settled parts' texts (see `settledParts`), and after them the one that follows the last, which may be balanced yet
    /// and is only there as what comes after it. Empty while none is settled.
    static func settledTexts(_ settled: String) -> [String] {
        let all = pieces(of: String(settled.drop { $0.isWhitespace }))
        guard all.count > 1 else { return [] }
        let filled = fill(all.dropLast(), target: Double(partSize))
        // The open part, and the one before it.
        guard filled.count > 2 else { return [] }
        return filled.dropLast().map { merged($0).text.trimmingCharacters(in: .whitespacesAndNewlines) }
    }

    /// Joins the parts' clean-ups the way transcripts are joined (see TranscriptJoiner), except that where either side
    /// is laid out over several lines (paragraphs, a list), they're kept a paragraph apart, so text doesn't run on from
    /// the last item of a list. `breaks`: the line breaks the speaker dictated before each text (see `SpokenLayout`),
    /// where a long transcript was split at them: exactly those go back in.
    public static func join(_ texts: [String], breaks: [Int] = []) -> String {
        let japanese = TranscriptJoiner.isJapanese(texts)
        var result = ""
        var previous = ""
        for (index, text) in texts.enumerated() {
            let part = text.trimmingCharacters(in: .whitespacesAndNewlines)
            guard !part.isEmpty else { continue }
            let dictated = index < breaks.count ? breaks[index] : 0
            if !result.isEmpty, dictated > 0 {
                result += String(repeating: "\n", count: dictated) + part
            } else if !result.isEmpty, previous.contains("\n") || part.contains("\n") {
                result += "\n\n" + part
            } else {
                result = TranscriptJoiner.join([result, part], japanese: japanese)
            }
            previous = part
        }
        return result
    }

    /// The app's clean-up of `transcript` (or its translation, when the routes' options ask for one): each part hedged
    /// between the routes (see HedgedPolish) and asked a second time after a transient failure, but not after a timeout.
    /// A second wait as long as the first would only hold the dictation up; the part goes in as spoken instead. Nor when
    /// the system has no connection at all (`NetworkFailure.noConnection`): a moment later it rarely has one.
    /// `concurrency` caps how many parts are out at once (nil: all of them, which is what a dictation wants; the
    /// transcript of an hour-long file has dozens), and with a cap, a part waits to start while `holdWhile` says so (a
    /// file's clean-up, while a dictation is under way). `meter`: told what each request is billed at, for a run that's
    /// stopped (WO-167, see `RequestMeter`).
    public static func run(
        transcript: String,
        primary: PolishRoute,
        backup: PolishRoute?,
        concurrency: Int? = nil,
        holdWhile: (@Sendable () -> Bool)? = nil,
        onReceived: (@Sendable (Int) -> Void)? = nil,
        early: EarlyPolish? = nil,
        meter: RequestMeter? = nil
    ) async throws -> SegmentedPolishResult {
        let options = primary.options
        let dictation = concurrency == nil
        let reused = ReusedCount()
        var result = try await runParts(transcript: transcript, translation: options.translation,
                                        vocabulary: options.vocabulary, context: options.context, strength: options.strength,
                                        concurrency: concurrency, holdWhile: holdWhile, polish: { part, surrounding, partial in
            let request = PartRequest.of(part, surrounding: surrounding, primary: primary, backup: backup)
            // The same request, sent while the speaker was still talking (see EarlyPolish).
            if let ahead = early?.take(request.key) {
                do {
                    let answer = try await withTaskCancellationHandler {
                        try await ahead.value
                    } onCancel: {
                        ahead.cancel()
                    }
                    reused.add()
                    partial?(answer.result.text)
                    return answer
                } catch {
                    // It failed: this part gets a request of its own, as it would have.
                    if Task.isCancelled { throw APIError.cancelled }
                }
            }
            return try await request.send(policy: dictation ? PartRequest.dictationPolicy : FileTranscription.cleanUpPolicy,
                                          meter: meter, onPartial: partial)
        }, onReceived: onReceived, keepsLineBreaks: options.dictatedLineBreaks,
           sendsSurrounding: dictation && options.translation == nil, asksAlone: { part, surrounding in
            // A model on this computer answers one request at a time: a second would only hold the first one up.
            !primary.client.endpoint.id.isLocal
                && early?.holds(PartRequest.of(part, surrounding: surrounding, primary: primary, backup: backup).key) != true
        }, estimateAlone: { part in RaceBilling.cancelled(part, route: primary) })
        result.earlyParts = reused.value
        guard dictation, result.parts.count > 1, Prompts.relayouts(options.layout), !options.dictatedLineBreaks,
              WordCount.count(result.text) <= relayoutLimit else { return result }
        return try await relaid(result, route: primary, meter: meter)
    }

    /// `result` with its joined text laid out again as a whole by `route`'s layout, when the answer comes back within
    /// `relayoutTimeout` and changed nothing but the layout; as it was otherwise. Throws only when cancelled.
    static func relaid(_ result: SegmentedPolishResult, route: PolishRoute,
                       meter: RequestMeter? = nil) async throws -> SegmentedPolishResult {
        var relayout = route
        relayout.options.relayout = true
        relayout.options.context = nil
        relayout.options.surrounding = nil
        relayout.options.onContextSent = nil
        let request = relayout
        let text = result.text
        let answer: HedgedPolishResult
        do {
            answer = try await withTimeout(relayoutTimeout(text)) {
                try await HedgedPolish.run(transcript: text, primary: request, backup: nil, meter: meter)
            }
        } catch {
            if Task.isCancelled || APIError.from(error) == .cancelled { throw APIError.cancelled }
            return result
        }
        var laidOut = result
        laidOut.relayout = answer
        if !answer.result.truncated, Prompts.onlyLayoutChanged(original: text, output: answer.result.text) {
            laidOut.text = answer.result.text.trimmingCharacters(in: .whitespacesAndNewlines)
            laidOut.relaid = true
        }
        return laidOut
    }

    /// Cleans up the parts of `transcript` with `polish`, all at once (or `concurrency` at a time), and puts each part's
    /// answer through `Prompts.fallback` (`Prompts.translationFallback` when it's a translation into `translation`): a
    /// part whose answer is unusable, or that got none, goes in as spoken. Throws only when no part got an answer (the
    /// first part's error), or when cancelled. `onReceived` gets how long the parts' text is so far, all of
    /// them together (UTF-16 units). `vocabulary`: the
    /// speaker's terms, which a translation keeps as they are. `context`: the text around the cursor the requests carry,
    /// if any. `keepsLineBreaks`: the transcript's line breaks were dictated, and those between two parts are put back as
    /// they were. `strength`: how heavily the parts were cleaned up, which the guards allow for.
    public static func run(
        transcript: String,
        translation: TranslationTarget? = nil,
        vocabulary: [String] = [],
        context: String? = nil,
        strength: PolishStrength = .standard,
        concurrency: Int? = nil,
        holdWhile: (@Sendable () -> Bool)? = nil,
        polish: @escaping @Sendable (String, (@Sendable (String) -> Void)?) async throws -> HedgedPolishResult,
        onReceived: (@Sendable (Int) -> Void)? = nil,
        keepsLineBreaks: Bool = false
    ) async throws -> SegmentedPolishResult {
        try await runParts(transcript: transcript, translation: translation, vocabulary: vocabulary, context: context,
                           strength: strength, concurrency: concurrency, holdWhile: holdWhile,
                           polish: { part, _, partial in try await polish(part, partial) },
                           onReceived: onReceived, keepsLineBreaks: keepsLineBreaks, sendsSurrounding: false)
    }

    /// `run(transcript:…polish:…)`, with `polish` given each part's surrounding parts (see `surrounding`) when
    /// `sendsSurrounding` and there's more than one part; an answer that copied from them beyond what the clean-up allows
    /// is then not used. Such a part is also asked on its own at the same time, unless `asksAlone` says no, and while
    /// fewer than `maxParallelAlone` of those are out (see RaceBilling). `estimateAlone`: what such a request on its own is
    /// billed at when it was sent and then cancelled; without it, nothing.
    public static func runParts(
        transcript: String,
        translation: TranslationTarget? = nil,
        vocabulary: [String] = [],
        context: String? = nil,
        strength: PolishStrength = .standard,
        concurrency: Int? = nil,
        holdWhile: (@Sendable () -> Bool)? = nil,
        polish: @escaping @Sendable (String, SurroundingParts?, (@Sendable (String) -> Void)?) async throws -> HedgedPolishResult,
        onReceived: (@Sendable (Int) -> Void)? = nil,
        keepsLineBreaks: Bool = false,
        sendsSurrounding: Bool = false,
        asksAlone: (@Sendable (String, SurroundingParts) -> Bool)? = nil,
        maxParallelAlone: Int = RaceBilling.maxParallelAlone,
        estimateAlone: (@Sendable (String) -> CancelledPolish)? = nil
    ) async throws -> SegmentedPolishResult {
        let split = Self.partsAndBreaks(of: transcript)
        let texts = split.map(\.text)
        let breaks = keepsLineBreaks ? [0] + split.dropLast().map(\.breaksAfter) : []
        let start = ProcessInfo.processInfo.systemUptime
        let progress = PartialProgress(count: texts.count, onChange: onReceived)
        let gate = concurrency.map { AsyncSemaphore(max(1, $0)) }
        let surroundings = texts.indices.map { sendsSurrounding ? surrounding(texts, $0) : nil }
        let slots = RaceSlots(maxParallelAlone)
        let check = Check(translation: translation, vocabulary: vocabulary, context: context, strength: strength)
        // `answer`, given the parts around it, or when it leaned on them, the part asked again on its own.
        @Sendable func again(_ text: String, _ around: SurroundingParts, _ index: Int,
                             _ answer: HedgedPolishResult) async -> PartOutcome {
            guard let reason = check.unusable(text, answer, around), retriedAlone.contains(reason), !Task.isCancelled else {
                return PartOutcome(result: .success(answer))
            }
            do {
                let alone = try await polish(text, nil, { progress.update(index, $0) })
                return PartOutcome(result: .success(alone), alone: true, rejected: answer)
            } catch {
                // The first answer stands (and goes in as spoken), unless the whole clean-up was cancelled.
                if Task.isCancelled || APIError.from(error) == .cancelled {
                    return PartOutcome(result: .failure(error), rejected: answer)
                }
                return PartOutcome(result: .success(answer))
            }
        }
        // The part with the parts around it, and on its own only once that answer leaned on them.
        @Sendable func afterwards(_ text: String, _ around: SurroundingParts, _ index: Int) async throws -> PartOutcome {
            let answer = try await polish(text, around, { progress.update(index, $0) })
            return await again(text, around, index, answer)
        }
        // A part with the parts around it is also asked on its own, at the same time: its answer is there the moment the
        // first one turns out to lean on them (`retriedAlone`), or fails. Asked only after it, the part kept the dictation
        // waiting for a second request: the long-dictation eval's total p50 went from 0.99 s to 1.78 s (Dec 2026). Once the
        // first answer is used, the request on its own is cancelled and not waited for, and billed all the same (see
        // RaceBilling): its answer when it came back, an estimate when it was out. Not for a part `asksAlone` turns down
        // (its answer was sent for while the speaker talked, see EarlyPolish), nor while `maxParallelAlone` are out: that
        // one is asked again after.
        @Sendable func raced(_ text: String, _ around: SurroundingParts, _ index: Int) async throws -> PartOutcome {
            guard asksAlone?(text, around) ?? true else { return try await afterwards(text, around, index) }
            let entry = RaceEntry(slots: slots)
            // A moment after the first, so that one is ahead of it at a provider that takes a few at a time; not sent at
            // all when the first answer is used by then, or no slot is free. Nil when it wasn't sent.
            let aloneTask = Task { () async throws -> HedgedPolishResult? in
                try await Task.sleep(nanoseconds: UInt64(SegmentedPolish.aloneDelay * 1_000_000_000))
                // What it is billed at if it's cancelled once sent, worked out here and not when the part's answer is used:
                // that builds the whole prompt, and the part's answer would wait for it.
                guard entry.start(estimate: estimateAlone?(text)) else { return nil }
                do {
                    let reply = try await polish(text, nil, nil)
                    entry.finish(reply)
                    return reply
                } catch {
                    entry.finish(nil)
                    throw error
                }
            }
            // Its answer, nil when it wasn't sent; cancelled with the part.
            @Sendable func aloneAnswer() async throws -> HedgedPolishResult? {
                try await withTaskCancellationHandler {
                    try await aloneTask.value
                } onCancel: {
                    aloneTask.cancel()
                }
            }
            // The part is done with the request on its own (its first answer stands): cancelled, and billed as it ended.
            @Sendable func settle(_ outcome: PartOutcome) -> PartOutcome {
                let (second, late, estimate) = entry.close()
                aloneTask.cancel()
                var settled = outcome
                switch RaceBilling.billed(second, usedAlone: false) {
                case .answer: settled.raced = late
                case .estimate: settled.racedCancelled = estimate
                case .none, .used: break
                }
                return settled
            }
            let answer: HedgedPolishResult
            do {
                answer = try await withTaskCancellationHandler {
                    try await polish(text, around, { progress.update(index, $0) })
                } onCancel: {
                    aloneTask.cancel()
                }
            } catch {
                if Task.isCancelled || APIError.from(error) == .cancelled {
                    aloneTask.cancel()
                    throw error
                }
                // The first one failed: the part on its own, if that was sent and came back, or the first one's error.
                guard let alone = try? await aloneAnswer() else {
                    entry.close()
                    throw error
                }
                entry.close()
                progress.update(index, alone.result.text)
                return PartOutcome(result: .success(alone), alone: true)
            }
            guard let reason = check.unusable(text, answer, around), retriedAlone.contains(reason), !Task.isCancelled else {
                return settle(PartOutcome(result: .success(answer)))
            }
            do {
                let sent = try await aloneAnswer()
                entry.close()
                // It found no slot: asked on its own now, as it would have been without the race.
                guard let alone = sent else { return await again(text, around, index, answer) }
                progress.update(index, alone.result.text)
                return PartOutcome(result: .success(alone), alone: true, rejected: answer)
            } catch {
                entry.close()
                // The first answer stands (and goes in as spoken), unless the whole clean-up was cancelled.
                if Task.isCancelled || APIError.from(error) == .cancelled {
                    return PartOutcome(result: .failure(error), rejected: answer)
                }
                return PartOutcome(result: .success(answer))
            }
        }
        let outcomes = await withTaskGroup(of: (Int, PartOutcome).self) { group in
            for (index, text) in texts.enumerated() {
                group.addTask {
                    await gate?.wait()
                    var outcome: PartOutcome
                    do {
                        if gate != nil, let holdWhile {
                            while holdWhile(), !Task.isCancelled { try? await Task.sleep(nanoseconds: 200_000_000) }
                        }
                        // One that waited its turn past a cancellation doesn't start at all.
                        if gate != nil { try Task.checkCancellation() }
                        if let around = surroundings[index] {
                            outcome = try await raced(text, around, index)
                        } else {
                            let answer = try await polish(text, nil, { progress.update(index, $0) })
                            outcome = PartOutcome(result: .success(answer), alone: true)
                        }
                    } catch {
                        outcome = PartOutcome(result: .failure(error))
                    }
                    await gate?.signal()
                    return (index, outcome)
                }
            }
            var collected = [PartOutcome?](repeating: nil, count: texts.count)
            for await (index, outcome) in group { collected[index] = outcome }
            return collected
        }
        if Task.isCancelled { throw APIError.cancelled }
        var results: [SegmentedPolishResult.Part] = []
        for (index, (text, outcome)) in zip(texts, outcomes).enumerated() {
            guard let outcome else { throw APIError.cancelled }
            switch outcome.result {
            case let .success(answer):
                let fallback = check.unusable(text, answer, outcome.alone ? nil : surroundings[index])
                results.append(.init(transcript: text, answer: answer, fallback: fallback, error: nil,
                                     rejected: outcome.rejected, raced: outcome.raced,
                                     racedCancelled: outcome.racedCancelled))
            case let .failure(error):
                let apiError = APIError.from(error)
                if apiError == .cancelled { throw apiError }
                results.append(.init(transcript: text, answer: nil, fallback: .failed, error: apiError,
                                     raced: outcome.raced, racedCancelled: outcome.racedCancelled))
            }
        }
        // Nothing came back at all: the clean-up failed, just as a single request would have.
        if results.allSatisfy({ $0.answer == nil }), let error = results.first?.error { throw error }
        return SegmentedPolishResult(text: join(results.map(\.text), breaks: breaks), parts: results,
                                     firstTokenSeconds: results.compactMap { $0.answer?.firstTokenSeconds }.min() ?? 0,
                                     totalSeconds: ProcessInfo.processInfo.systemUptime - start)
    }

    /// A part's answer, and with it whether the part was cleaned up without the parts around it, the first answer that
    /// was set aside for that, and its request on its own when that was billed but not used (see RaceBilling).
    private struct PartOutcome: Sendable {
        var result: Result<HedgedPolishResult, Error>
        var alone = false
        var rejected: HedgedPolishResult? = nil
        var raced: HedgedPolishResult? = nil
        var racedCancelled: CancelledPolish? = nil
    }

    // MARK: - Splitting

    /// Cuts `text` after every character `isEnd` accepts (given the character after it). What follows an end (spaces,
    /// more punctuation, a closing quote or bracket) stays with the piece it ends.
    static func split(_ text: String, at isEnd: (Character, Character?) -> Bool) -> [String] {
        let characters = Array(text)
        var pieces: [String] = []
        var current = ""
        var ended = false
        for (index, character) in characters.enumerated() {
            if ended, !trails(character) {
                pieces.append(current)
                current = ""
                ended = false
            }
            current.append(character)
            if isEnd(character, index + 1 < characters.count ? characters[index + 1] : nil) { ended = true }
        }
        if !current.isEmpty { pieces.append(current) }
        return pieces
    }

    private static func trails(_ character: Character) -> Bool {
        if character.isWhitespace { return true }
        switch character.unicodeScalars.first?.properties.generalCategory {
        case .closePunctuation?, .finalPunctuation?, .otherPunctuation?: return true
        default: return false
        }
    }

    /// "." only ends a sentence before a space or at the end, so "3.5" and "macOS 27.1" stay whole.
    static func isSentenceEnd(_ character: Character, _ next: Character?) -> Bool {
        if character.isNewline || "。！？；…!?;".contains(character) { return true }
        return character == "." && (next?.isWhitespace ?? true)
    }

    /// Likewise "," and ":" only before a space, so "1,000" and "10:30" stay whole.
    static func isClauseEnd(_ character: Character, _ next: Character?) -> Bool {
        if "，、：".contains(character) { return true }
        return (character == "," || character == ":") && (next?.isWhitespace ?? true)
    }

    static func isWordEnd(_ character: Character, _ next: Character?) -> Bool {
        if character.isWhitespace { return true }
        return character.unicodeScalars.first.map { WordCount.isCJKWordCharacter($0.value) } ?? false
    }
}

/// How many parts got an answer sent early, counted as the parts come in together.
private final class ReusedCount: @unchecked Sendable {
    private let lock = NSLock()
    private var count = 0

    func add() { lock.withLock { count += 1 } }
    var value: Int { lock.withLock { count } }
}

/// How much of each part has come so far, passed on as one sum, so the progress bar moves with all of them together. Only
/// the lengths: joining the texts for every token, with 30 parts coming in at once, took seconds of CPU.
private final class PartialProgress: @unchecked Sendable {
    private let lock = NSLock()
    private var lengths: [Int]
    private var total = 0
    private let onChange: (@Sendable (Int) -> Void)?

    init(count: Int, onChange: (@Sendable (Int) -> Void)?) {
        lengths = Array(repeating: 0, count: count)
        self.onChange = onChange
    }

    func update(_ index: Int, _ text: String) {
        guard let onChange else { return }
        let length = text.utf16.count
        // Under the lock, so the sums are passed on in order.
        lock.withLock {
            total += length - lengths[index]
            lengths[index] = length
            onChange(total)
        }
    }
}
