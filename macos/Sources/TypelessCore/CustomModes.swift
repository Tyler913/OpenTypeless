import Foundation

/// A mode of the speaker's own (WO-124): a name, an instruction, a key held like Ask's (bound by its slot in Settings,
/// `ShortcutAction.customMode1` … `customMode6`) and on or off. Held, it records what's said; let go of, the transcript
/// and the instruction go to the clean-up model in one request (`CustomModePrompt`), and the answer goes in at the cursor,
/// as a dictation's text does. The same as the Windows app's, checked by `testdata/custom-mode-cases.json`.
public struct CustomMode: Codable, Equatable, Sendable, Identifiable {
    /// A UUID string, kept for the mode's life: its slot and its History entries name it.
    public var id: String
    public var name: String
    /// The speaker's own text, sent with what they say. Never written to the log.
    public var instruction: String
    public var isOn: Bool
    /// What the mode's request takes as context (WO-152): the selected text or the clipboard, read as the speaker
    /// dictates; nil (as an older settings file has it) is nothing.
    public var context: ModeContext?
    /// The model the mode's request asks the clean-up provider for (WO-161); nil (as an older settings file has it) is the
    /// clean-up's own model. Saved under "model" only when set.
    public var model: String?
    /// The provider `model` was chosen from (WO-166, a `ProviderID`'s raw value): the mode asks for its model only while
    /// that's the clean-up's provider (`CustomModes.model(of:provider:)`). nil with no model, and in a file 3.21.0 wrote
    /// (see `CustomModes.withModelProviders`). One this version doesn't know is kept as it is. Saved under "modelProvider"
    /// only with a model.
    public var modelProvider: String?
    /// What teaches the mode besides its instruction (WO-195): up to `ModeExamples.limit` pairs of what's said and what's
    /// wanted; nil (as an older settings file has it) is none. Saved under "examples" only when there are some. Never logged.
    public var examples: [ModeExample]?
    /// The ready-made mode it was made from (WO-223, a `CustomModes.Starter`'s `id`), noted once its instruction is changed:
    /// its page keeps that one's sample until there's an example. nil for any other; one this version doesn't know is kept.
    public var starter: String?

    public init(id: String = UUID().uuidString, name: String, instruction: String, isOn: Bool = true,
                context: ModeContext? = nil, model: String? = nil, modelProvider: String? = nil,
                examples: [ModeExample]? = nil, starter: String? = nil) {
        self.id = id
        self.name = name
        self.instruction = instruction
        self.isOn = isOn
        self.context = context
        self.model = model
        self.modelProvider = modelProvider
        self.examples = examples
        self.starter = starter
    }

    private enum CodingKeys: String, CodingKey {
        case id, name, instruction, isOn, context, model, modelProvider, examples, starter
    }

    public init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        id = try container.decode(String.self, forKey: .id)
        name = try container.decode(String.self, forKey: .name)
        instruction = try container.decode(String.self, forKey: .instruction)
        isOn = try container.decode(Bool.self, forKey: .isOn)
        // A value a later version wrote, that this one doesn't know, is nothing: the mode itself still loads.
        let raw: String? = (try? container.decodeIfPresent(String.self, forKey: .context)) ?? nil
        context = raw.flatMap { ModeContext(rawValue: $0) }
        // WO-161: a model that isn't a string, or is blank, is none: the clean-up's.
        let rawModel: String? = (try? container.decodeIfPresent(String.self, forKey: .model)) ?? nil
        model = CustomModes.keptModel(rawModel)
        // WO-166: likewise its provider, and none without a model.
        let rawProvider: String? = (try? container.decodeIfPresent(String.self, forKey: .modelProvider)) ?? nil
        modelProvider = CustomModes.keptModelProvider(rawProvider, model: model)
        // WO-195: anything that isn't a list of pairs is none.
        let rawExamples: [ModeExample?]? = (try? container.decodeIfPresent([ModeExample?].self, forKey: .examples)) ?? nil
        examples = CustomModes.keptExamples((rawExamples ?? []).compactMap { $0 })
        // WO-223: likewise.
        let rawStarter: String? = (try? container.decodeIfPresent(String.self, forKey: .starter)) ?? nil
        starter = CustomModes.keptStarter(rawStarter)
    }
}

/// What a mode's request takes as context besides what's said (WO-152), saved under "context" as Windows saves it.
public enum ModeContext: String, Codable, CaseIterable, Equatable, Sendable {
    /// Nothing ("none" in a settings file; kept as nil).
    case nothing = "none"
    /// The text selected in the app in front as the recording starts.
    case selection
    /// The clipboard's plain text, read as the recording starts (WO-157).
    case clipboard
}

public enum CustomModes {
    /// At most this many modes (one per key slot).
    public static let limit = 6
    /// A name's most characters, trimmed.
    public static let nameLimit = 24
    /// An instruction's most characters, trimmed.
    public static let instructionLimit = 1_500
    /// The capsule's badge's most characters (`badge`).
    public static let badgeLimit = 14
    /// The fewest characters a badge cut at a word keeps (`badge`): a boundary before this isn't used.
    public static let badgeWordMinimum = 6
    /// A custom mode's History entry's `mode`: it counts as a dictation (`HistoryKind.of`), and is billed as a clean-up.
    public static let recordMode = "custom"
    /// A transcribed file's transcript a mode runs on (WO-145) has at most this many tokens, by `tokenEstimate` (WO-149):
    /// one request on the whole of it, which many fast models' context windows still take. About 96,000 English characters
    /// (90 minutes of speech) or 24,000 Chinese ones.
    public static let fileTokenLimit = 24_000
    /// `fileTokenLimit` as an approximate count of English characters (four a token). `fitsFile` goes by tokens, so a
    /// Chinese transcript's limit is a quarter of this.
    public static let fileTranscriptLimit = fileTokenLimit * 4

    /// About how many tokens `text` is (WO-149): a CJK character (an ideograph, kana, hangul or CJK punctuation, as
    /// `TranscriptJoiner.isCJK` has them) is one; any other run of Unicode scalars between them is a quarter token a
    /// scalar, rounded up for the run. The same as Windows'.
    public static func tokenEstimate(_ text: String) -> Int {
        var tokens = 0
        var run = 0
        for scalar in text.unicodeScalars {
            if TranscriptJoiner.isCJK(scalar) {
                tokens += (run + 3) / 4 + 1
                run = 0
            } else {
                run += 1
            }
        }
        return tokens + (run + 3) / 4
    }

    /// Whether a mode can run on a transcribed file's `transcript` (WO-145): one with some text, trimmed, and at most
    /// `fileTokenLimit` tokens by `tokenEstimate` (WO-149).
    public static func fitsFile(_ transcript: String) -> Bool {
        let trimmed = transcript.trimmingCharacters(in: .whitespacesAndNewlines)
        return !trimmed.isEmpty && tokenEstimate(trimmed) <= fileTokenLimit
    }

    /// Why a mode can't run on a file's transcript that's too long, as the menu says it, in the speaker's terms.
    public static var fileTooLong: String {
        L("这段转写太长，模式最多处理约 90 分钟的英语或 24,000 个汉字",
          "This transcript is too long for a mode (about 90 minutes of English or 24,000 Chinese characters at most)")
    }

    /// A mode's whole request's cap, in seconds (WO-149): long enough for its longest answer
    /// (`CustomModePrompt.maxTokens`) at 40 tokens a second, plus 30, and at most 300. Every mode's request has it, a
    /// dictation's included; for a short dictation it's more than the clean-up's own cap, never less.
    public static func totalTimeout(transcript: String) -> Double {
        min(300, 30 + Double(CustomModePrompt.maxTokens(transcript: transcript)) / 40)
    }

    /// A mode's request's first-token deadline, in seconds (WO-158): the clean-up's 10, plus a second for every whole
    /// 1,000 tokens of `transcript` (`tokenEstimate`, integer division), and at most 45. A long file's prompt can take a
    /// queued or reasoning model a while to start answering; a dictation under 1,000 tokens keeps exactly 10.
    /// `ownModel` (WO-165): the mode's own model was chosen, and may think first, so it has `ownModelFirstToken` at least.
    public static func firstTokenTimeout(transcript: String, ownModel: Bool = false) -> Double {
        let seconds = Double(min(45, 10 + tokenEstimate(transcript) / 1_000))
        return ownModel ? max(ownModelFirstToken, seconds) : seconds
    }

    /// The least a mode's own model has until its first token, in seconds (WO-165).
    public static let ownModelFirstToken: Double = 20

    /// How long a mode's request on `transcript` runs alone before the backup joins it, in seconds (WO-165): the clean-up's
    /// 0.55 up to 1,000 tokens, then more, since a long prompt starts slowly at any provider, and at most 5. A mode whose
    /// own model applies has no such race (see `run`).
    public static func hedgeDelay(transcript: String) -> Double { hedgeDelay(tokens: tokenEstimate(transcript)) }

    /// `hedgeDelay(transcript:)` for a prompt of `tokens` tokens.
    static func hedgeDelay(tokens: Int) -> Double {
        min(5, HedgedPolish.defaultHedgeDelay + Double(max(0, tokens - 1_000)) / promptTokensPerSecond)
    }

    /// How many tokens of a long prompt a provider reads in a second before its first token, for `hedgeDelay`. An estimate
    /// (WO-165), not a measurement: only the 0.55 s was measured, on short prompts.
    static let promptTokensPerSecond: Double = 4_000

    /// What a redo as the mode `modeName` says when its answer can't go in (WO-149): on a file whose request timed out
    /// (`timedOut`, WO-158), that it took too long and what to try, which is the mode's own model when that's the one asked
    /// (`ownModel`, WO-168); on a file whose answer was cut off, that it was too long for one request and what works
    /// better; otherwise that it couldn't run.
    public static func redoFailure(modeName: String, isFile: Bool, fallback: PolishFallback?, timedOut: Bool = false,
                                   ownModel: Bool = false) -> String {
        if isFile, timedOut {
            return ownModel
                ? L("“\(modeName)”回答得太慢，请重试，或给它换一个更快的模型",
                    "“\(modeName)” took too long to answer — try again, or choose a faster model for it")
                : L("“\(modeName)”回答得太慢，请重试，或换一个更快的整理模型",
                    "“\(modeName)” took too long to answer — try again, or choose a faster clean-up model")
        }
        if isFile, fallback == .truncated {
            return L("“\(modeName)”的结果太长，一次请求写不完。长文件适合用做总结的模式",
                     "“\(modeName)”'s answer was too long for one request — a mode that summarises works best on a long file")
        }
        return L("未能运行“\(modeName)”，记录没有改动", "Couldn't run “\(modeName)” — the entry is unchanged")
    }

    /// Whether a History entry's `mode` is a custom mode's.
    public static func isCustom(mode: String?) -> Bool { mode == recordMode }

    /// Why a name and instruction can't be a mode.
    public enum Problem: String, CaseIterable, Equatable, Sendable {
        /// There are `limit` modes already.
        case full
        case noName
        case nameTooLong
        /// Another mode has this name, whatever the case of its letters.
        case duplicate
        case noInstruction
        case instructionTooLong

        /// What the editor says, in a line.
        public var message: String {
            switch self {
            case .full: return L("已有 6 个模式，删掉一个才能再添加", "Delete one to add another")
            case .noName: return L("给这个模式起个名字", "Give the mode a name")
            case .nameTooLong: return L("名字最多 24 个字", "A name has at most 24 characters")
            case .duplicate: return L("已经有同名的模式", "Another mode has this name")
            case .noInstruction: return L("写下这个模式要做什么", "Say what the mode does")
            case .instructionTooLong: return L("说明最多 1,500 个字", "An instruction has at most 1,500 characters")
            }
        }
    }

    /// `name` as it's kept: without white space at its ends.
    public static func trimmedName(_ name: String) -> String {
        name.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// `instruction` as it's kept: without white space at its ends.
    public static func trimmedInstruction(_ instruction: String) -> String {
        instruction.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    /// Why `name` and `instruction` can't be a mode beside `existing`, or nil when they can. `editing`: the ID of the mode
    /// being changed, which is in `existing` and neither fills the list nor clashes with itself; nil for a new one.
    public static func validate(name: String, instruction: String, existing: [CustomMode], editing: String? = nil) -> Problem? {
        let others = existing.filter { $0.id != editing }
        if editing == nil, others.count >= limit { return .full }
        return nameProblem(name, others: others) ?? instructionProblem(instruction)
    }

    /// Why `name` can't be a mode's beside `others`; nil when it can.
    private static func nameProblem(_ name: String, others: [CustomMode]) -> Problem? {
        let trimmed = trimmedName(name)
        if trimmed.isEmpty { return .noName }
        if trimmed.count > nameLimit { return .nameTooLong }
        let lowered = trimmed.lowercased()
        if others.contains(where: { trimmedName($0.name).lowercased() == lowered }) { return .duplicate }
        return nil
    }

    /// Why `instruction` can't be a mode's; nil when it can.
    private static func instructionProblem(_ instruction: String) -> Problem? {
        let text = trimmedInstruction(instruction)
        if text.isEmpty { return .noInstruction }
        if text.count > instructionLimit { return .instructionTooLong }
        return nil
    }

    // MARK: An editor's fields (WO-177)

    /// What the fields of a mode's editor come to: the mode to keep, and why a field isn't in it.
    public struct Edit: Equatable, Sendable {
        /// The mode with every field that's valid now, trimmed, and its own value for one that isn't.
        public let mode: CustomMode
        /// Why the name typed isn't kept; nil when it is.
        public let nameProblem: Problem?
        /// Why the instruction typed isn't kept; nil when it is.
        public let instructionProblem: Problem?
    }

    /// `mode`, one of `existing`, with the `name` and `instruction` typed in its editor, each by itself: a name another mode
    /// has doesn't keep the instruction from being saved, nor the other way round. The same as Windows'.
    public static func edited(_ mode: CustomMode, name: String, instruction: String, existing: [CustomMode]) -> Edit {
        let nameProblem = Self.nameProblem(name, others: existing.filter { $0.id != mode.id })
        let instructionProblem = Self.instructionProblem(instruction)
        var kept = mode
        if nameProblem == nil { kept.name = trimmedName(name) }
        if instructionProblem == nil { kept.instruction = trimmedInstruction(instruction) }
        // The ready-made mode it was, while its instruction still says so (WO-223).
        if kept.instruction != mode.instruction, keptStarter(mode.starter) == nil {
            kept.starter = starters.first { $0.instruction == trimmedInstruction(mode.instruction) }?.id
        }
        return Edit(mode: kept, nameProblem: nameProblem, instructionProblem: instructionProblem)
    }

    /// The capsule's badge for a mode named `name`, as Translate's "→ EN" is: the name, capped at `badgeLimit` characters
    /// with "…" (Chinese, Japanese and Korean characters count one each). A cut keeps whole words (WO-134): it's at the
    /// last space that leaves at least `badgeWordMinimum` characters, or failing one, the last such hyphen, so
    /// "Förmliche E-Mail-Antwort" is "Förmliche…". A name with neither (CJK, one long word) is cut at a character.
    public static func badge(_ name: String) -> String {
        let trimmed = trimmedName(name)
        guard trimmed.count > badgeLimit else { return trimmed }
        let characters = Array(trimmed)
        // The most characters kept before "…"; a boundary at this index (just past them) counts too.
        let room = badgeLimit - 1
        let boundaries: [Character] = [" ", "-"]
        for boundary in boundaries {
            if let cut = stride(from: room, through: badgeWordMinimum, by: -1).first(where: { characters[$0] == boundary }) {
                let kept = String(characters[..<cut]).trimmingCharacters(in: .whitespaces)
                if kept.count >= badgeWordMinimum { return kept + "…" }
            }
        }
        return String(characters.prefix(room)).trimmingCharacters(in: .whitespaces) + "…"
    }

    /// The lowest slot (1 to `limit`) no mode is bound to in `slots`; nil when all are.
    public static func freeSlot(_ slots: [Int: String]) -> Int? {
        (1...limit).first { slots[$0] == nil }
    }

    /// The modes of a list read from Settings or a settings file, in order: those that make a mode (each checked as
    /// `validate` would, against the ones kept before it), at most `limit`; and how many were left out. An entry this
    /// version can't read is left out too.
    public static func kept(_ modes: [CustomMode]) -> (modes: [CustomMode], dropped: Int) {
        var kept: [CustomMode] = []
        for mode in modes {
            guard !kept.contains(where: { $0.id == mode.id }),
                  validate(name: mode.name, instruction: mode.instruction, existing: kept) == nil else { continue }
            kept.append(tidied(mode))
        }
        return (kept, modes.count - kept.count)
    }

    /// A mode's model as it's kept (WO-161): trimmed, and nil when that leaves nothing (the clean-up's own model).
    public static func keptModel(_ model: String?) -> String? {
        guard let trimmed = model?.trimmingCharacters(in: .whitespacesAndNewlines), !trimmed.isEmpty else { return nil }
        return trimmed
    }

    /// The provider kept with a mode's `model` (WO-166): `provider` as it is, one this version doesn't know included, and
    /// nil for a blank one or without a model.
    public static func keptModelProvider(_ provider: String?, model: String?) -> String? {
        guard keptModel(model) != nil, let provider,
              !provider.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return nil }
        return provider
    }

    /// A mode's examples as they're kept (WO-195, `ModeExamples.kept`); nil for none.
    public static func keptExamples(_ examples: [ModeExample]?) -> [ModeExample]? {
        let pairs = ModeExamples.kept(examples ?? [])
        return pairs.isEmpty ? nil : pairs
    }

    /// `mode` as it's kept: its texts trimmed, and "nothing" for its context, a blank model, a provider without a model and
    /// empty examples as none.
    public static func tidied(_ mode: CustomMode) -> CustomMode {
        CustomMode(id: mode.id, name: trimmedName(mode.name), instruction: trimmedInstruction(mode.instruction), isOn: mode.isOn,
                   context: mode.context == .nothing ? nil : mode.context, model: keptModel(mode.model),
                   modelProvider: keptModelProvider(mode.modelProvider, model: mode.model),
                   examples: keptExamples(mode.examples), starter: keptStarter(mode.starter))
    }

    /// The ready-made mode kept with a mode (WO-223): nil for a blank one.
    public static func keptStarter(_ starter: String?) -> String? { keptModel(starter) }

    // MARK: A mode's own model and its provider (WO-166)

    /// The model `mode`'s requests ask for instead of the clean-up's, with `provider` as the clean-up's: its own, when it
    /// was chosen from that provider; nil when it has none, or when its model is another provider's (kept, so switching back
    /// brings it back). One with no provider stored is taken as `provider`'s, as `withModelProviders` makes it.
    public static func model(of mode: CustomMode, provider: ProviderID) -> String? {
        guard let model = keptModel(mode.model) else { return nil }
        guard let own = keptModelProvider(mode.modelProvider, model: model) else { return model }
        return own == provider.rawValue ? model : nil
    }

    /// `mode` with `model` chosen for it from `provider`'s models; nil: the clean-up's, and no provider.
    public static func choosing(_ model: String?, from provider: ProviderID, for mode: CustomMode) -> CustomMode {
        var changed = mode
        changed.model = keptModel(model)
        changed.modelProvider = changed.model == nil ? nil : provider.rawValue
        return changed
    }

    /// `mode` as Settings keeps it in place of `was` (WO-166), tidied: a model that was changed without its provider was
    /// chosen from `provider`, the clean-up's now.
    public static func updated(_ mode: CustomMode, was: CustomMode, provider: ProviderID) -> CustomMode {
        let kept = tidied(mode)
        guard kept.model != nil,
              kept.modelProvider == nil || (kept.model != was.model && kept.modelProvider == was.modelProvider) else { return kept }
        return choosing(kept.model, from: provider, for: kept)
    }

    /// `modes`, read from Settings or an imported file, with every model that has no provider (3.21.0 wrote none) taken as
    /// `provider`'s: the clean-up's as they're read (WO-166).
    public static func withModelProviders(_ modes: [CustomMode], provider: ProviderID) -> [CustomMode] {
        modes.map { mode in
            guard keptModel(mode.model) != nil, keptModelProvider(mode.modelProvider, model: mode.model) == nil else { return mode }
            return choosing(mode.model, from: provider, for: mode)
        }
    }

    /// The modes saved in `data` (a JSON array, as `encode` writes it), as `kept` takes them.
    public static func decode(_ data: Data?) -> (modes: [CustomMode], dropped: Int) {
        guard let data, let array = try? JSONSerialization.jsonObject(with: data) as? [Any] else { return ([], 0) }
        var modes: [CustomMode] = []
        var unreadable = 0
        for entry in array {
            guard JSONSerialization.isValidJSONObject(entry),
                  let item = try? JSONSerialization.data(withJSONObject: entry),
                  let mode = try? JSONDecoder().decode(CustomMode.self, from: item) else {
                unreadable += 1
                continue
            }
            modes.append(mode)
        }
        let result = kept(modes)
        return (result.modes, result.dropped + unreadable)
    }

    /// `modes` as Settings and the settings file keep them: a JSON array.
    public static func encode(_ modes: [CustomMode]) -> Data {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys]
        return (try? encoder.encode(modes)) ?? Data("[]".utf8)
    }

    /// The slots (1 to `limit`) of `slots` that name one of `modes`, by slot: a slot whose mode is gone is free.
    public static func boundSlots(_ slots: [Int: String], modes: [CustomMode]) -> [Int: String] {
        slots.filter { entry in (1...limit).contains(entry.key) && modes.contains(where: { $0.id == entry.value }) }
    }

    // MARK: Starters

    /// A ready-made mode, offered in the editor (WO-125); none is made by default.
    public struct Starter: Equatable, Sendable {
        /// What it's called in a mode made from it (`CustomMode.starter`), the same in every language and on Windows. Never
        /// changed.
        public let id: String
        public let name: String
        public let instruction: String
        /// What it makes, in a few words (WO-202): the line under its name where it's offered, at most 40 characters in English
        /// and one line in every language.
        public let line: String
        /// A sentence said, and what the mode makes of it (WO-201), for the top of its page: made up, never a model's output.
        public let said: String
        public let wanted: String

        public init(id: String = "", name: String, instruction: String, line: String = "", said: String = "", wanted: String = "") {
            self.id = id
            self.name = name
            self.instruction = instruction
            self.line = line
            self.said = said
            self.wanted = wanted
        }
    }

    /// The ready-made modes, in the app's language.
    public static var starters: [Starter] {
        [
            Starter(id: "email", name: L("邮件回复", "Email reply"),
                    instruction: L("把我说的话写成一封回复邮件：称呼、简短的段落和落款。保留我的要点和顺序，语气友好而专业。",
                                   "Turn what I said into a reply email: a greeting, short paragraphs and a sign-off. Keep my points in their order, in a friendly, professional tone."),
                    line: L("称呼、简短段落、落款", "Greeting, short paragraphs, sign-off"),
                    said: L("跟小林说谢谢初稿，我周五前给意见", "tell Dana thanks for the draft, comments by Friday"),
                    wanted: L("小林，你好：\n谢谢你的初稿，我会在周五前给你意见。\n祝好",
                              "Hi Dana,\nThanks for the draft. You'll get my comments by Friday.\nBest, Sam")),
            Starter(id: "bullets", name: L("要点笔记", "Bullet notes"),
                    instruction: L("把我说的话整理成简短的要点：每行一条，以“- ”开头。去掉口头语，保留每个事实、名字和数字。",
                                   "Turn what I said into short bullet points, one a line, each starting with “- ”. Drop the filler; keep every fact, name and number."),
                    line: L("每行一条简短要点", "One short point a line"),
                    said: L("就是先订会议室，再要两份报价，然后把议程发出去", "so book the room, get two quotes and send the agenda"),
                    wanted: L("- 订会议室\n- 要两份报价\n- 发议程",
                              "- Book the room\n- Get two quotes\n- Send the agenda")),
            Starter(id: "meeting", name: L("会议纪要", "Meeting notes"),
                    instruction: L("把我说的话整理成会议纪要，分四部分：摘要、决定（只写已经定下来的）、讨论（提到但还没定的）、待办（谁做什么、什么时候，按我说的写）。没有内容的部分就不写。",
                                   "Turn what I said into meeting notes in four parts: Summary, Decisions (only what was decided), Discussed (what was brought up but not decided) and Action items (who does what, by when, as I said it). Leave out a part with nothing in it."),
                    line: L("决定、讨论、待办", "Decisions, discussion, action items"),
                    said: L("周五发布，也说到要多找几个人试用，不过还没定", "we ship on Friday, more testers came up but we left it open"),
                    wanted: L("决定：周五发布\n讨论：多找几个人试用，还没定",
                              "Decisions: ship on Friday\nDiscussed: more testers, still open")),
            Starter(id: "formal", name: L("更正式", "More formal"),
                    instruction: L("把我说的话改写得更正式、更礼貌，像写给客户或上级。保留意思和每个细节。",
                                   "Rewrite what I said in a more formal, polite register, as for a client or a manager. Keep the meaning and every detail."),
                    line: L("更礼貌，适合客户或上级", "Polite, for a client or manager"),
                    said: L("把数据发我一下，今天要用", "can you send me the numbers, I need them today"),
                    wanted: L("麻烦您把数据发给我，我今天需要用到。",
                              "Could you please send me the figures? I need them today.")),
            Starter(id: "prompt", name: L("给 AI 的提示词", "Prompt for an AI"),
                    instruction: L("把我说的话整理成给 AI 助手的清晰提示词：先写目标，再写背景、限制和想要的结果形式。不要回答它。",
                                   "Turn what I said into a clear prompt for an AI assistant: the goal first, then the context, the constraints and the form of the result I want. Don't answer it."),
                    line: L("目标、背景、限制、结果形式", "Goal, context, limits, result"),
                    said: L("帮我排一周的菜单，两个人吃，不要肉，做成表格", "a weekly meal plan for two, no meat, as a table please"),
                    wanted: L("目标：一周的菜单\n限制：两个人，不要肉\n结果：一张表格",
                              "Goal: a meal plan for one week\nLimits: two people, no meat\nResult: a table")),
            Starter(id: "commit", name: L("提交说明", "Commit message"),
                    instruction: L("把我说的话写成 Git 提交说明：第一行是 72 个字符以内的祈使句摘要，空一行，再简短写出改了什么、为什么。",
                                   "Turn what I said into a Git commit message: a summary line of at most 72 characters in the imperative, a blank line, then a short body on what changed and why."),
                    line: L("一行摘要，再写改动和原因", "Short summary, then what and why"),
                    said: L("空列表导出时会崩，我改成先检查一下", "export crashed on empty lists, so I check for that first now"),
                    wanted: L("修复空列表导出时的崩溃\n\n导出前先检查列表是否为空。",
                              "Fix export crash on empty lists\n\nCheck for an empty list before exporting.")),
        ]
    }

    // MARK: Ahead of time

    /// At most this many of a mode's requests start ahead of time in one dictation (WO-155): a mode's answer is long, and
    /// a provider bills what it streamed before a cancel, which the ledger never sees.
    public static let speculationLimit = 3

    /// Whether a mode's request may start while the speaker pauses (WO-144): not while this month's spend is near the
    /// monthly limit or past it (`spend`: the month's spend and the limit, nil without one), as `EarlyPolish.allowed`, nor
    /// once `started` (this dictation's requests started ahead of time so far, WO-155) has reached `speculationLimit`, nor
    /// while the context the mode takes isn't in yet (`contextReady`, WO-157: true for a mode with none and for the
    /// clipboard, read as the recording starts; for the selection, once its read has finished, with or without text).
    public static func speculates(spend: (spent: Double, limit: Double)?, started: Int = 0, contextReady: Bool = true) -> Bool {
        guard contextReady, started < speculationLimit else { return false }
        guard let spend else { return true }
        return SpendLimit.level(spent: spend.spent, limit: spend.limit) == .none
    }

    // MARK: Running a mode

    /// `route` as a mode's request goes (WO-144): with the mode's `instruction`. The request started while the speaker
    /// pauses, the one sent at release and a redo's all go through here, so a request taken over at release is the one
    /// release would have sent. `appPreferences` are the profile's own preferences for the app it's spoken in (WO-141,
    /// "" for none), sent after the instruction as data; `context` the text the mode takes as context (WO-152: the
    /// selection or the clipboard, "" for none), sent after them as data. `model`: the mode's own model (WO-161), asked
    /// for instead of the route's; nil (or blank) keeps the route's. `aboutMe`: who is speaking (WO-186), as data too, and
    /// `examples` the mode's (WO-195).
    public static func route(_ route: PolishRoute, instruction: String, appPreferences: String = "",
                             context: String = "", model: String? = nil, aboutMe: AboutMe = AboutMe(),
                             examples: [ModeExample] = []) -> PolishRoute {
        var dressed = route
        dressed.options.customInstruction = instruction
        dressed.options.customAppPreferences = appPreferences.isEmpty ? nil : appPreferences
        dressed.options.customContext = context.isEmpty ? nil : context
        dressed.options.aboutMe = aboutMe
        dressed.options.customExamples = examples
        let own = keptModel(model)
        dressed.options.customOwnModel = own != nil
        if let own, own != dressed.options.model {
            // The route's OpenRouter metadata and host were for its own model: the session builds the mode's route with
            // the mode's model (and its own), so here they're only dropped.
            dressed.options.model = own
            dressed.options.modelInfo = nil
            dressed.options.host = nil
        }
        return dressed
    }

    /// The clean-up's `primary` route and its `backup` as `mode`'s request goes by them (WO-161): both with the
    /// instruction, its examples, the app's preferences, the context and who is speaking (`route`); the primary asks for the mode's own model when it has
    /// one from the primary's provider (WO-166, `model(of:provider:)`), and the backup keeps the backup's model.
    public static func routes(primary: PolishRoute, backup: PolishRoute?, mode: CustomMode, appPreferences: String = "",
                              context: String = "",
                              aboutMe: AboutMe = AboutMe()) -> (primary: PolishRoute, backup: PolishRoute?) {
        let first = route(primary, instruction: mode.instruction, appPreferences: appPreferences, context: context,
                          model: model(of: mode, provider: primary.client.endpoint.id), aboutMe: aboutMe,
                          examples: mode.examples ?? [])
        let second = backup.map {
            route($0, instruction: mode.instruction, appPreferences: appPreferences, context: context, aboutMe: aboutMe,
                  examples: mode.examples ?? [])
        }
        return (first, second)
    }

    /// The text `mode`'s request takes as context (WO-152): the selection read as its recording started, or the
    /// clipboard's text, whichever source the mode has turned on, capped (`cappedContext`); "" when it has none, or when
    /// what it reads was missing or empty (the mode runs all the same). A source the mode doesn't have is never used.
    public static func contextText(for mode: CustomMode, selection: String?, clipboard: String?) -> String {
        switch mode.context {
        case .selection?: return cappedContext(selection ?? "")
        case .clipboard?: return cappedContext(clipboard ?? "")
        default: return ""
        }
    }

    /// A mode's context's most characters (WO-152): a longer one keeps its head, with "…".
    public static let contextLimit = 8_000

    /// `text` as a mode's context goes (WO-152): trimmed, and past `contextLimit` characters its head, trimmed, with
    /// "…". "" when there's nothing in it. Capping it again changes nothing.
    public static func cappedContext(_ text: String) -> String {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard trimmed.count > contextLimit else { return trimmed }
        return String(trimmed.prefix(contextLimit)).trimmingCharacters(in: .whitespacesAndNewlines) + "…"
    }

    /// Why a mode's answer can't go in: none came back, or it was cut off. Anything else is the speaker's to judge: the
    /// instruction may restructure, summarise or translate, so the clean-up's guards don't apply.
    public static func fallback(_ result: APIClient.PolishResult) -> PolishFallback? {
        if result.text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { return .failed }
        return result.truncated ? .truncated : nil
    }

    /// The answer to `transcript` with the routes' instruction (their options' `customInstruction`, which must be set):
    /// one request on the whole transcript, never in parts (the instruction may restructure it), hedged between the routes
    /// (after `hedgeDelay`) and sent a second time after a transient failure, as a clean-up is. The mode's own model
    /// (`PolishOptions.customOwnModel`) isn't raced: the speaker chose it, and it may think first, so the backup only
    /// answers once it has failed (WO-165). The result has one part; its text is empty and its fallback says why when the
    /// answer can't go in. Throws when no answer came back. `deadline`: the first-token deadline, for a test;
    /// `firstTokenTimeout`'s otherwise. `meter`: told what each request is billed at, for a run that's stopped (WO-167).
    /// The answer is looked at before it's handed back (WO-205, `ModeAnswerCheck`): what certainly isn't part of it comes
    /// off, and the result's `fault` says what may be wrong. `starred`: the words to always get right.
    public static func run(
        transcript: String,
        primary: PolishRoute,
        backup: PolishRoute?,
        deadline: Double? = nil,
        starred: [String] = [],
        meter: RequestMeter? = nil,
        onPartial: (@Sendable (String) -> Void)? = nil
    ) async throws -> SegmentedPolishResult {
        let start = ProcessInfo.processInfo.systemUptime
        let policy = RetryPolicy(maxAttempts: 2, retriesTimeouts: false, longestWait: RetryPolicy.cleanUpLongestWait)
        let answer: HedgedPolishResult
        // WO-149: its own cap, by the answer it may write; WO-158: its own first-token deadline, by its prompt.
        let total = totalTimeout(transcript: transcript)
        let ownModel = primary.options.customOwnModel
        let firstToken = deadline ?? firstTokenTimeout(transcript: transcript, ownModel: ownModel)
        let delay: Double? = ownModel ? nil : hedgeDelay(transcript: transcript)
        do {
            answer = try await policy.run { _ in
                try await HedgedPolish.run(transcript: transcript, primary: primary, backup: backup, hedgeDelay: delay,
                                           totalTimeout: total, firstTokenTimeout: firstToken, meter: meter,
                                           onPartial: onPartial)
            }
        } catch {
            throw APIError.from(error)
        }
        if Task.isCancelled { throw APIError.cancelled }
        var unusable = fallback(answer.result)
        var checked = ModeAnswerCheck.Checked(text: "", found: nil)
        if unusable == nil {
            checked = ModeAnswerCheck.checked(answer.result.text, said: transcript, options: primary.options, starred: starred)
            if checked.text.isEmpty { unusable = .failed }
        }
        let part = SegmentedPolishResult.Part(transcript: transcript, answer: answer, fallback: unusable, error: nil)
        var result = SegmentedPolishResult(text: checked.text, parts: [part], firstTokenSeconds: answer.firstTokenSeconds,
                                           totalSeconds: ProcessInfo.processInfo.systemUptime - start)
        result.fault = checked.found?.fault
        result.missing = checked.found?.missing
        return result
    }
}

/// What was typed in the modes' editors and couldn't be kept (WO-177), by mode, for as long as the app runs: coming back to
/// an editor shows it again, with its reason. In memory only; never saved, never logged. As Windows'.
public struct ModeDrafts: Equatable, Sendable {
    /// The fields of one mode's editor that aren't valid, as they were typed; nil for one that was kept.
    public struct Draft: Equatable, Sendable {
        public var name: String?
        public var instruction: String?
    }

    private var drafts: [String: Draft] = [:]

    public init() {}

    /// What's waiting for the mode `id`; nil when all of it was kept.
    public func draft(of id: String) -> Draft? { drafts[id] }

    /// Keeps the `name` and `instruction` typed where `edit` says they aren't valid, and forgets what's valid now.
    public mutating func note(_ edit: CustomModes.Edit, name: String, instruction: String) {
        let draft = Draft(name: edit.nameProblem == nil ? nil : name,
                          instruction: edit.instructionProblem == nil ? nil : instruction)
        drafts[edit.mode.id] = draft.name == nil && draft.instruction == nil ? nil : draft
    }

    /// What the page says once when `mode`'s editor is left with a field that couldn't be kept; nil without one.
    public func keptLine(_ mode: CustomMode) -> String? {
        guard let draft = drafts[mode.id] else { return nil }
        if draft.name == nil { return L("指令没有改动", "Instruction kept as it was") }
        return draft.instruction == nil
            ? L("名称仍为“\(mode.name)”", "Name kept as “\(mode.name)”")
            : L("名称仍为“\(mode.name)”，指令没有改动", "Name kept as “\(mode.name)”, instruction as it was")
    }
}

/// Which modes have said that the backup answered for their own model (WO-165): once each for as long as the app runs, so
/// an outage doesn't say it at every dictation. As Windows'.
public struct ModeBackupNotices: Equatable, Sendable {
    private var told: Set<String> = []

    public init() {}

    /// The notice for `mode`'s `answer`, with `provider` as the clean-up's: nil when the mode has no model of its own there,
    /// when that model answered (the backup may be the same one), and once it has been said for this mode.
    public mutating func notice(for mode: CustomMode, provider: ProviderID, answer: SegmentedPolishResult) -> String? {
        guard let own = CustomModes.model(of: mode, provider: provider),
              let backup = answer.answers.first(where: { $0.usedBackup }),
              backup.provider != provider || backup.model != own, told.insert(mode.id).inserted else { return nil }
        return L("“\(mode.name)”用了备用模型：它自己的模型没有回答",
                 "“\(mode.name)” ran on the backup model: its own didn't answer")
    }
}

/// What became of a mode's request started while the speaker paused, as release finds it (WO-148, `ModeSpeculation.adopts`).
/// As Windows'.
public enum SpeculationState: String, CaseIterable, Equatable, Sendable {
    /// Still out.
    case running
    /// An answer came back, usable or not.
    case answered
    /// It threw an error (a timeout, a 429, a dropped connection): not a cancel.
    case errored
    /// It was cancelled.
    case cancelled
}

/// A mode's request started while the speaker paused (WO-144), or the one the dictation would send at release: what it
/// runs on and with. `reuses` says whether release takes the one started over or drops it. As Windows'.
public struct ModeSpeculation: Equatable, Sendable {
    /// The laid-out transcript, line breaks said at its ends included (`SpokenLayout.LaidOut.text`).
    public var transcript: String
    /// The mode's `id`; nil when no mode runs.
    public var modeID: String?
    /// The mode's instruction as it's sent. Compared, never logged.
    public var instruction: String
    /// The translation chord's language (`TranslationTarget.id`) when one took the recording from the mode; nil otherwise.
    public var translation: String?
    /// The context it's sent with (WO-152: the selection or the clipboard, capped; "" for none). Compared, never logged.
    public var context: String
    /// The mode's own model where it applies (WO-161, WO-166: `CustomModes.model(of:provider:)`); "" for the clean-up's.
    public var model: String
    /// Who is speaking, as it's sent (WO-186). Compared, never logged.
    public var aboutMe: AboutMe
    /// The mode's examples, as they're sent (WO-195, `ModeExamples.sent`). Compared, never logged.
    public let examples: [ModeExample]

    public init(transcript: String, modeID: String?, instruction: String, translation: String? = nil, context: String = "",
                model: String = "", aboutMe: AboutMe = AboutMe(), examples: [ModeExample] = []) {
        self.transcript = transcript
        self.modeID = modeID
        self.instruction = instruction
        self.translation = translation
        self.context = context
        self.model = model
        self.aboutMe = aboutMe
        self.examples = ModeExamples.sent(examples)
    }

    /// Whether release takes over the request `speculated` started: the same mode, with the same instruction, context
    /// (a selection read only after the pause drops it, WO-152), model (WO-161), About me (WO-186) and examples (WO-195), on the same
    /// transcript (scalar by scalar), and no translation chord on either. Otherwise it's dropped (and billed, if in).
    public static func reuses(speculated: ModeSpeculation, released: ModeSpeculation) -> Bool {
        guard let id = speculated.modeID, !id.isEmpty, id == released.modeID,
              speculated.translation == nil, released.translation == nil else { return false }
        return speculated.transcript.unicodeScalars.elementsEqual(released.transcript.unicodeScalars)
            && speculated.instruction.unicodeScalars.elementsEqual(released.instruction.unicodeScalars)
            && speculated.context.unicodeScalars.elementsEqual(released.context.unicodeScalars)
            && speculated.model == released.model
            && speculated.aboutMe == released.aboutMe
            && speculated.examples == released.examples
    }

    /// Whether release takes over the request `speculated` started, in `state` (WO-148): when it `reuses` it and the
    /// request is still out or has answered (usable or not: the same request would most likely answer the same). One that
    /// threw an error (a first-token timeout, a 429) is dropped, with nothing to bill, and the mode is sent again; so is
    /// one that was cancelled.
    public static func adopts(speculated: ModeSpeculation, released: ModeSpeculation, state: SpeculationState) -> Bool {
        (state == .running || state == .answered) && reuses(speculated: speculated, released: released)
    }
}
