import Foundation

/// "Try it" (WO-178), on the stage of every mode's page (4.0): what its fields start with when the speaker asks for their own
/// words in place of the sample, and how one trial ends. The same as the Windows app's, with shared cases in `testdata/try-sample-cases.json`.
public enum TrySample {
    /// The longest text a trial takes, in characters.
    public static let limit = 2_000

    /// A History record, as far as the choice looks at it.
    public struct Candidate: Sendable {
        public let status: HistoryPruning.Kind
        public let kind: HistoryKind
        /// The transcript as it was said.
        public let transcript: String
        /// The text that went in.
        public let text: String

        public init(status: HistoryPruning.Kind, kind: HistoryKind, transcript: String, text: String = "") {
            self.status = status
            self.kind = kind
            self.transcript = transcript
            self.text = text
        }
    }

    /// The transcript of the newest finished dictation of at most `limit` characters among `records`, which are newest
    /// first: never a file's, a question's or an edit's. `sample`, the page's own sentence, when there is none.
    public static func text<Records: Sequence>(_ records: Records, sample: String) -> String where Records.Element == Candidate {
        newest(records, \.transcript) ?? sample
    }

    /// The text selected that a trial of Edit selection starts with (4.0): what went in for that dictation, which is what one
    /// would select and change; `sample`, the page's own, when there is none.
    public static func selection<Records: Sequence>(_ records: Records, sample: String) -> String where Records.Element == Candidate {
        newest(records, \.text) ?? sample
    }

    /// `text` of the newest finished dictation whose text isn't blank nor too long.
    private static func newest<Records: Sequence>(_ records: Records, _ text: (Candidate) -> String) -> String?
    where Records.Element == Candidate {
        for record in records where record.status == .finished && isSpoken(record.kind) {
            let found = text(record)
            if found.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { continue }
            if found.count <= limit { return found }
        }
        return nil
    }

    /// Something said to be written down: a dictation, in a mode or not, or a translation.
    private static func isSpoken(_ kind: HistoryKind) -> Bool {
        switch kind {
        case .dictation, .translation: return true
        case .question, .edit, .file: return false
        }
    }

    /// `text`, or its first `limit` characters.
    public static func cut(_ text: String) -> String {
        text.count <= limit ? text : String(text.prefix(limit))
    }
}

/// One trial (WO-178): asked as a dictation's clean-up or mode is, its requests counted however it ends, and its text
/// handed back and nowhere else.
public enum Trial {
    public struct Answer: Equatable, Sendable {
        public let text: String
        /// The model that answered, the backup's when it did, and its provider; nil when nothing was asked.
        public let model: String?
        public let provider: ProviderID?
        /// From the button to the whole answer.
        public let seconds: Double
        /// Some parts of the text came back as they were said.
        public let isPartial: Bool
        /// What its requests cost, in USD (WO-187); nil when that isn't known for all of them.
        public let cost: Double?
        /// What may be wrong with a mode's answer (WO-205).
        public let fault: ModeFault?
        /// The number or word that fault is about (WO-219).
        public let missing: String?

        public init(text: String, model: String?, provider: ProviderID?, seconds: Double, isPartial: Bool = false,
                    cost: Double? = nil, fault: ModeFault? = nil, missing: String? = nil) {
            self.text = text
            self.model = model
            self.provider = provider
            self.seconds = seconds
            self.isPartial = isPartial
            self.cost = cost
            self.fault = fault
            self.missing = missing
        }
    }

    public enum Outcome: Equatable, Sendable {
        case answered(Answer)
        /// Why there is no answer, to show as it is.
        case failed(String)
        case stopped
    }

    /// Runs `ask`, and has `count` add what its requests are billed at, once: the result's, or, when the trial was stopped or
    /// failed, what the meter noted (as a stopped redo, WO-167). `count` gives back what they cost, when that's known.
    @MainActor
    public static func run(count: @MainActor ([BilledRequest]) -> Double?,
                           ask: @MainActor (RequestMeter) async throws -> SegmentedPolishResult) async -> Outcome {
        let meter = RequestMeter()
        let result: SegmentedPolishResult
        do {
            result = try await ask(meter)
        } catch {
            _ = count(meter.billed)
            return Task.isCancelled ? .stopped : .failed(APIError.from(error).localizedDescription)
        }
        guard !Task.isCancelled else {
            _ = count(meter.billed)
            return .stopped
        }
        let cost = count(result.billed)
        guard let used = result.parts.first(where: { $0.fallback == nil })?.answer else {
            return .failed(problem(result.parts.first))
        }
        return .answered(Answer(text: result.text, model: used.model, provider: used.provider, seconds: result.totalSeconds,
                                isPartial: !result.fallbacks.isEmpty, cost: cost, fault: result.fault, missing: result.missing))
    }

    /// Why no part of an answer can be used: the request's error, or what was wrong with the text.
    private static func problem(_ part: SegmentedPolishResult.Part?) -> String {
        if let error = part?.error { return error.localizedDescription }
        let reason: String
        switch part?.fallback {
        case .truncated?: reason = L("改写被截断了", "the rewrite was cut off")
        case .answered?: reason = L("模型回复了别的内容，没有改写", "the model replied instead of editing")
        default: reason = L("没有可用的改写", "no usable rewrite came back")
        }
        return reason.prefix(1).uppercased() + reason.dropFirst()
    }
}
