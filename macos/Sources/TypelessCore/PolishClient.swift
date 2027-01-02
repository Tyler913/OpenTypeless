import Foundation

public struct PolishOptions: Sendable {
    public var model: String
    public var vocabulary: [String]
    /// Earlier recognition errors the user fixed by hand, shown to the model as hints.
    public var misheard: [Correction]
    public var extraInstructions: String
    /// OpenRouter model metadata from `/models`, used to switch reasoning off (or to its minimum).
    public var modelInfo: APIClient.ModelInfo?
    /// Replaces the built-in system prompt (used by the prompt evaluation tool).
    public var systemPromptOverride: String?
    /// The OpenRouter host (an endpoint tag such as "groq" or "deepinfra/fp8") the user wants this model served by;
    /// nil lets OpenRouter pick the fastest.
    public var host: String?
    /// Translate into this language instead of cleaning up (see `Prompts.translateSystemPrompt`).
    public var translation: TranslationTarget?
    /// Edit this selected text by the transcript, a spoken instruction, instead of cleaning the transcript up (see
    /// `Prompts.commandSystemPrompt`).
    public var selection: String?
    /// The text around the speaker's cursor, sent after the transcript to spell names by (see CursorContext); nil for none.
    /// A clean-up's only: a translation or an edit goes without it.
    public var context: String?
    /// Called as a request that carries `context` goes out (each attempt), so History can say it was sent.
    public var onContextSent: (@Sendable () -> Void)?
    /// The transcripts' line breaks were dictated (see `SpokenLayout`): the prompt then asks to keep them, for a transcript
    /// (or part of one) that has any.
    public var dictatedLineBreaks: Bool
    /// How much structure the text gets where it goes (see `TextLayout`); a clean-up's or a translation's.
    public var layout: TextLayout
    /// The speech-to-text language ("" auto-detects): a clean-up in a language with examples of its own gets them (see
    /// `ExampleLanguage.resolve`).
    public var spokenLanguage: String
    /// For one part of a long transcript, the ends of the parts around it, as spoken, sent as reference (see
    /// SegmentedPolish); a clean-up's only.
    public var surrounding: SurroundingParts?
    /// Lay the transcript, a cleaned-up text, out again by `layout` instead of cleaning it up (see
    /// `Prompts.relayoutSystemPrompt`): only its line breaks and list markers change.
    public var relayout: Bool
    /// How heavily a clean-up cleans up (see `PolishStrength`): its prompt's section, its reminder and the guards its
    /// answer gets. A clean-up's only; never `.off`, which sends no request.
    public var strength: PolishStrength
    /// Answer the transcript, a question asked by voice, instead of cleaning it up (see `Prompts.askSystemPrompt`); about
    /// `selection` when there is one, which an edit would rewrite instead.
    public var ask: Bool
    /// A follow-up's earlier questions and their answers, oldest first (see `AskCommand.earlierTurns`), sent before the
    /// question as the conversation so far; a question's only.
    public var earlier: [AskTurn] = []
    /// A custom mode's instruction (WO-124, see `CustomModes`): the transcript is rewritten as the speaker's own text asks,
    /// through `CustomModePrompt`, instead of being cleaned up, answered, used as an edit or translated. Checked first.
    public var customInstruction: String? = nil
    /// With `customInstruction`, the preferences of the app it's spoken in (WO-141: its profile's, `DictationSettings
    /// .appPreferences`), sent in the mode's prompt as data after the instruction; nil or "" sends none. Never logged.
    public var customAppPreferences: String? = nil
    /// With `customInstruction`, the text the mode takes as context (WO-152: the selection or the clipboard,
    /// `CustomMode.context`), sent in the mode's prompt as data after the app's preferences; nil or "" sends none. Never
    /// logged.
    public var customContext: String? = nil
    /// With `customInstruction`, `model` is the mode's own, which the speaker chose, and not the clean-up's (WO-165): the
    /// backup then waits for it to fail instead of racing it (see `CustomModes.run`).
    public var customOwnModel = false
    /// With `customInstruction`, the mode's examples (WO-195, `CustomMode.examples`), sent in the mode's prompt as data right
    /// after the instruction; none sends nothing. Never logged.
    public var customExamples: [ModeExample] = []
    /// Who is speaking (WO-186, Style's About me), sent as data in the system message of a custom mode's request
    /// (`customInstruction`) or a question's (`ask`); nothing else sends it. Never logged.
    public var aboutMe = AboutMe()

    public init(model: String, vocabulary: [String] = [], misheard: [Correction] = [], extraInstructions: String = "",
                modelInfo: APIClient.ModelInfo? = nil, systemPromptOverride: String? = nil, host: String? = nil,
                translation: TranslationTarget? = nil, selection: String? = nil, context: String? = nil,
                onContextSent: (@Sendable () -> Void)? = nil, dictatedLineBreaks: Bool = false,
                layout: TextLayout = .natural, spokenLanguage: String = "", surrounding: SurroundingParts? = nil,
                relayout: Bool = false, strength: PolishStrength = .standard, ask: Bool = false) {
        self.model = model
        self.vocabulary = vocabulary
        self.misheard = misheard
        self.extraInstructions = extraInstructions
        self.modelInfo = modelInfo
        self.systemPromptOverride = systemPromptOverride
        self.host = host
        self.translation = translation
        self.selection = selection
        self.context = context
        self.onContextSent = onContextSent
        self.dictatedLineBreaks = dictatedLineBreaks
        self.layout = layout
        self.spokenLanguage = spokenLanguage
        self.surrounding = surrounding
        self.relayout = relayout
        self.strength = strength
        self.ask = ask
    }
}

public enum ReasoningConfig {
    static let effortOrder = ["none", "minimal", "low", "medium", "high", "xhigh"]

    /// Reasoning adds seconds of latency and nothing to text clean-up, so turn it off or to the minimum.
    public static func body(for info: APIClient.ModelInfo?) -> [String: Any]? {
        guard let info else { return ["exclude": true] }
        guard info.supportedParameters.contains("reasoning") else { return nil }
        if info.reasoningMandatory {
            let lowest = info.reasoningEfforts.min {
                (effortOrder.firstIndex(of: $0) ?? 99) < (effortOrder.firstIndex(of: $1) ?? 99)
            }
            if let lowest { return ["effort": lowest, "exclude": true] }
            return ["exclude": true]
        }
        if info.reasoningEfforts.contains("none") { return ["effort": "none", "exclude": true] }
        return ["enabled": false, "exclude": true]
    }

    /// The fields that switch reasoning off, or to its minimum, on a provider asked directly, by that provider's own
    /// documented parameter. A model that turns the field down (one that always reasons, say) answers 400 naming it, and
    /// the clean-up is sent again without it (see `APIClient.polish`). Empty where nothing is known to work.
    public static func direct(provider: ProviderID, model: String) -> [String: Any] {
        let model = model.trimmingCharacters(in: .whitespaces).lowercased()
        switch provider {
        case .openai:
            // GPT-5.6 thinks ("medium") unless told not to. Models that don't think turn the field down.
            return model.hasPrefix("gpt-5.6") ? ["reasoning_effort": "none"] : [:]
        case .groq:
            // GPT-OSS always thinks: "low" is its least.
            return model.hasPrefix("openai/gpt-oss") ? ["reasoning_effort": "low"] : [:]
        case .gemini:
            // Gemini 3 can't stop thinking: the lowest level each takes ("minimal" only on Flash-Lite; 2.5 Flash stops).
            if model.hasPrefix("gemini-2.5-flash") { return ["reasoning_effort": "none"] }
            return ["reasoning_effort": model.contains("flash-lite") ? "minimal" : "low"]
        case .deepseek, .anthropic, .volcengine:
            // DeepSeek's models, Claude 5 and Doubao Seed think unless told not to.
            return ["thinking": ["type": "disabled"]]
        case .zhipu:
            // GLM 5.3 can't stop thinking, and turns the field down.
            return model.hasPrefix("glm-5.3") ? [:] : ["thinking": ["type": "disabled"]]
        case .mistral:
            // Mistral Small and Medium take "none"; Large 4 doesn't.
            return model.contains("small") || model.contains("medium") ? ["reasoning_effort": "none"] : [:]
        case .xai:
            return model.hasPrefix("grok-") && !model.contains("non-reasoning") && !model.contains("multi-agent")
                ? ["reasoning_effort": "low"] : [:]
        case .dashscope:
            return ["enable_thinking": false]
        case .moonshot:
            // Kimi K3 always thinks ("low" is its least); K2.6 can stop; the K2.7 coding models can't.
            if model.hasPrefix("kimi-k3") { return ["reasoning_effort": "low"] }
            return model.hasPrefix("kimi-k2") && !model.contains("code") ? ["thinking": ["type": "disabled"]] : [:]
        case .ollama:
            return ["reasoning_effort": "none"]
        case .openrouter, .siliconflow, .deepgram, .elevenlabs, .lmstudio, .custom:
            return [:]
        }
    }
}

/// Parses an OpenAI-style SSE stream for chat completions.
public struct SSEParser {
    public enum Event: Equatable {
        case content(String)
        case finished(reason: String?)
        case done
        /// An error object in the stream, with the HTTP status its `code` gives, if any.
        case error(String, status: Int? = nil)
        /// The token counts (and on OpenRouter the cost), sent in the last chunk.
        case usage(RequestUsage)
    }

    public init() {}

    public func parse(line rawLine: String) -> [Event] {
        let line = rawLine.trimmingCharacters(in: .whitespaces)
        // Empty lines separate events; ":" lines are keep-alive comments (": OPENROUTER PROCESSING").
        guard line.hasPrefix("data:") else { return [] }
        let payload = line.dropFirst(5).trimmingCharacters(in: .whitespaces)
        if payload == "[DONE]" { return [.done] }
        guard let data = payload.data(using: .utf8),
              let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else { return [] }
        if APIClient.carriesError(object) {
            return [.error(APIClient.errorMessage(from: data), status: APIClient.errorStatus(from: data))]
        }
        var events: [Event] = []
        if let usage = RequestUsage.parse(object["usage"]) { events.append(.usage(usage)) }
        if let choices = object["choices"] as? [[String: Any]], let choice = choices.first {
            if let delta = choice["delta"] as? [String: Any], let content = delta["content"] as? String,
               !content.isEmpty {
                events.append(.content(content))
            }
            if let reason = choice["finish_reason"] as? String {
                if reason == "error" { events.append(.error("provider returned finish_reason=error")) }
                else { events.append(.finished(reason: reason)) }
            }
        }
        return events
    }
}

extension APIClient {
    public struct PolishResult: Sendable {
        public let text: String
        public let truncated: Bool
        /// What the request used: as reported, or estimated from the text when the server said nothing.
        public var usage: RequestUsage? = nil
        /// The stream ended without saying it had finished (see `isTruncated`).
        var brokeOff = false
    }

    /// Clean-up output is short, so the wait is mostly time to first token: prefer the lowest-latency
    /// provider, but push ones that stream slowly (under 50 tokens/s at the median) to the back.
    static let polishRouting: [String: Any] = [
        "sort": "latency",
        "preferred_min_throughput": ["p50": 50],
        "allow_fallbacks": true,
    ]

    /// `polishRouting`, with the user's chosen host tried first. Should that host be down or busy, OpenRouter still
    /// falls back to the others, fastest first, so a dictation never fails over the choice.
    static func polishRouting(host: String?) -> [String: Any] {
        var routing = polishRouting
        if let host = host?.trimmingCharacters(in: .whitespaces), !host.isEmpty { routing["order"] = [host] }
        return routing
    }

    /// The system prompt and the user message a clean-up (or translation) of `transcript` sends, or an edit of the
    /// options' selection by it.
    static func polishMessages(transcript: String, options: PolishOptions) -> [String] {
        // A custom mode's (WO-124): its own prompt, the instruction in it as data; `Prompts` isn't asked.
        if let instruction = options.customInstruction {
            return [CustomModePrompt.systemPrompt(instruction: instruction, vocabulary: options.vocabulary,
                                                  misheard: options.misheard,
                                                  appPreferences: options.customAppPreferences ?? "",
                                                  context: options.customContext ?? "", aboutMe: options.aboutMe,
                                                  examples: options.customExamples),
                    CustomModePrompt.userMessage(transcript: transcript)]
        }
        if options.relayout {
            return [Prompts.relayoutSystemPrompt(options.layout), Prompts.relayoutUserMessage(transcript)]
        }
        if options.ask {
            return [options.systemPromptOverride ?? AskCommand.systemPrompt(
                        vocabulary: options.vocabulary, misheard: options.misheard,
                        extraInstructions: options.extraInstructions, aboutMe: options.aboutMe),
                    AskCommand.userMessage(question: transcript, selection: options.selection, aboutMe: options.aboutMe)]
        }
        if let selection = options.selection {
            return [options.systemPromptOverride ?? Prompts.commandSystemPrompt(
                        vocabulary: options.vocabulary, misheard: options.misheard,
                        extraInstructions: options.extraInstructions),
                    Prompts.commandUserMessage(selection: selection, instruction: transcript)]
        }
        if let target = options.translation {
            return [options.systemPromptOverride ?? Prompts.translateSystemPrompt(
                        target: target, vocabulary: options.vocabulary, misheard: options.misheard,
                        extraInstructions: options.extraInstructions, layout: options.layout),
                    Prompts.translateUserMessage(transcript: transcript, target: target)]
        }
        return [options.systemPromptOverride ?? Prompts.polishSystemPrompt(
                    vocabulary: options.vocabulary, misheard: options.misheard, extraInstructions: options.extraInstructions,
                    dictatedLineBreaks: options.dictatedLineBreaks && transcript.contains(where: \.isNewline),
                    layout: options.layout,
                    exampleLanguage: ExampleLanguage.resolve(hint: options.spokenLanguage, transcript: transcript),
                    strength: options.strength),
                Prompts.polishUserMessage(transcript: transcript, context: options.context, surrounding: options.surrounding,
                                          strength: options.strength)]
    }

    /// Builds the chat request body. Optional tuning parameters are only sent where they're known to
    /// be accepted: OpenRouter normalises them for every model, while e.g. OpenAI's reasoning models
    /// reject `temperature`.
    func polishBody(transcript: String, options: PolishOptions, includeOptional: Bool) -> [String: Any] {
        let messages = Self.polishMessages(transcript: transcript, options: options)
        var body: [String: Any] = [
            "model": endpoint.chatModel(named: options.model),
            "stream": true,
            "messages": [["role": "system", "content": messages[0]]]
                + Self.earlierMessages(options)
                + [["role": "user", "content": messages[1]]],
        ]
        let provider = endpoint.id
        // Anthropic's API needs a limit on every request, the bare one included.
        if provider.chatNeedsMaxTokens { body["max_tokens"] = Self.maxTokens(transcript: transcript, options: options) }
        guard includeOptional else { return body }
        if isOpenRouter {
            body["max_tokens"] = Self.maxTokens(transcript: transcript, options: options)
            body["provider"] = Self.polishRouting(host: options.host)
            if let reasoning = ReasoningConfig.body(for: options.modelInfo) { body["reasoning"] = reasoning }
            if options.modelInfo?.supportedParameters.contains("temperature") ?? true { body["temperature"] = 0.2 }
        } else {
            if provider.chatSendsTemperature { body["temperature"] = 0.2 }
            for (key, value) in ReasoningConfig.direct(provider: provider, model: options.model) { body[key] = value }
        }
        if provider.chatSendsStreamOptions {
            // OpenAI-compatible servers only report token counts on a stream when asked (OpenRouter always does).
            body["stream_options"] = ["include_usage": true]
        }
        return body
    }

    /// A follow-up's conversation so far, as the turns before its question: each earlier question as the user's (in its
    /// block, without the reminder the question itself gets) and its answer as the assistant's. None for anything else.
    static func earlierMessages(_ options: PolishOptions) -> [[String: String]] {
        guard options.ask else { return [] }
        return AskCommand.earlierTurns(options.earlier).flatMap { turn in
            [["role": "user", "content": Prompts.askEarlierQuestion(turn.question)],
             ["role": "assistant", "content": turn.answer]]
        }
    }

    /// Room for the answer: three tokens a character of what is to be rewritten (the transcript, or an edit's selection,
    /// which can be long and come back longer still: "translate this into Japanese"), within what models can write.
    static func maxTokens(transcript: String, options: PolishOptions) -> Int {
        if options.customInstruction != nil { return CustomModePrompt.maxTokens(transcript: transcript) }
        // An answer is short unless asked for more ("write an email"), but never in proportion to the question.
        if options.ask { return AskCommand.maxTokens }
        guard let selection = options.selection else { return max(1024, transcript.count * 3) }
        return min(16_384, max(1024, (selection.count + transcript.count) * 3))
    }

    /// How long a clean-up may take in all: long enough for a slow provider to stream the whole answer out, and short
    /// enough that a stuck one gives the dictation back (as spoken) within a minute or two rather than four.
    public static func polishTimeout(for transcript: String) -> Double {
        min(120, 20 + Double(transcript.count) * 0.05)
    }

    /// Clean-up models start answering within a second or two. OpenRouter sends keep-alive comments while a model is
    /// queued or slow to start, which keep the idle timeout from ever firing, so the first word has a deadline of its own.
    public static let polishFirstTokenTimeout: Double = 10

    /// Streams a clean-up completion. Liveness is judged by an *idle* timeout (no bytes for
    /// `idleTimeout` seconds) rather than a short total timeout, so long dictations that take a while
    /// to stream out are never killed mid-way. `totalTimeout` (by default `polishTimeout(for:)`) is only a runaway
    /// guard; the first content must arrive within `firstTokenTimeout`. All three end in `APIError.timeout`.
    public func polish(
        transcript: String,
        options: PolishOptions,
        idleTimeout: Double = 25,
        totalTimeout: Double? = nil,
        firstTokenTimeout: Double = APIClient.polishFirstTokenTimeout,
        onPartial: (@Sendable (String) -> Void)? = nil
    ) async throws -> PolishResult {
        try await orSuccessor(of: options.model) { model in
            var options = options
            options.model = model
            return try await polishAsked(transcript: transcript, options: options, idleTimeout: idleTimeout, totalTimeout: totalTimeout,
                                         firstTokenTimeout: firstTokenTimeout, onPartial: onPartial)
        }
    }

    /// Asks with `model`, and with the one that took its place (`ProviderID.successor`) once the provider says it has no such
    /// model; from then on, until the app quits, with that one at once.
    func orSuccessor<T: Sendable>(of model: String, _ ask: (String) async throws -> T) async throws -> T {
        guard let next = endpoint.id.successor(of: model) else { return try await ask(model) }
        let key = Self.bareKey(endpoint.baseURL, model)
        if Self.gone.contains(key) { return try await ask(next) }
        do {
            return try await ask(model)
        } catch let error as APIError where error.isModelMissing {
            let result = try await ask(next)
            Self.gone.insert(key)
            return result
        }
    }

    /// Endpoints and models the provider had no more, whose successor answered (see `orSuccessor`).
    private static let gone = BareRequests()

    private func polishAsked(
        transcript: String,
        options: PolishOptions,
        idleTimeout: Double,
        totalTimeout: Double?,
        firstTokenTimeout: Double,
        onPartial: (@Sendable (String) -> Void)?
    ) async throws -> PolishResult {
        // An edit streams out its selection rewritten, so that is what takes time.
        // Nothing at all may come before the first word (a provider that sends no keep-alive comments), so the idle
        // timeout never cuts a first-token deadline longer than the clean-up's short (WO-165): a mode's can be longer.
        let idle = firstTokenTimeout > Self.polishFirstTokenTimeout ? max(idleTimeout, firstTokenTimeout) : idleTimeout
        let limits = StreamLimits(idle: idle,
                                  total: totalTimeout ?? Self.polishTimeout(for: (options.selection ?? "") + transcript),
                                  firstToken: firstTokenTimeout)
        let key = Self.bareKey(endpoint.baseURL, options.model)
        let first = try await polishOnce(transcript: transcript, options: options, key: key, limits: limits, onPartial: onPartial)
        guard first.brokeOff else {
            Self.endsUnsaid.remove(key)
            return first
        }
        // The connection broke off cleanly, as a proxy's does: asked once more, since the transcript would go in as spoken
        // otherwise. A server whose streams never say they have finished looks the same: after two in a row its model isn't
        // asked twice again, until one does.
        guard !Self.endsUnsaid.contains(key), !Task.isCancelled else { return first }
        do {
            let second = try await polishOnce(transcript: transcript, options: options, key: key, limits: limits, onPartial: onPartial)
            if second.brokeOff { Self.endsUnsaid.insert(key) }
            return second
        } catch {
            if Task.isCancelled || APIError.from(error) == .cancelled { throw error }
            return first
        }
    }

    /// One clean-up, sent again without its optional parameters when the server turns one of them down.
    private func polishOnce(transcript: String, options: PolishOptions, key: String, limits: StreamLimits,
                            onPartial: (@Sendable (String) -> Void)?) async throws -> PolishResult {
        if Self.bareOnly.contains(key) {
            return try await streamPolish(transcript: transcript, options: options, includeOptional: false,
                                          limits: limits, onPartial: onPartial)
        }
        do {
            return try await streamPolish(transcript: transcript, options: options, includeOptional: true,
                                          limits: limits, onPartial: onPartial)
        } catch let error as APIError {
            guard case let .http(status, message, _) = error, status == 400 || status == 422,
                  // A model's name may hold such a word ("…-thinking").
                  !error.isModelMissing, Self.namesOptionalParameter(message) else { throw error }
            let result = try await streamPolish(transcript: transcript, options: options, includeOptional: false,
                                                limits: limits, onPartial: onPartial)
            // Only now is it known that the parameter was the trouble.
            Self.bareOnly.insert(key)
            return result
        }
    }

    /// Whether a 400's message (with the upstream provider's own, see `errorMessage`) is about a parameter only the full
    /// request carries. By the parameter's name alone: "unknown" and "unsupported" are said of a model or a language too,
    /// and OpenRouter starts whatever its hosts turn down with "Provider returned error". The cases are in
    /// `testdata/network-cases.json`, read by both test suites.
    static func namesOptionalParameter(_ message: String) -> Bool {
        let lower = message.lowercased()
        if ["temperature", "max_tokens", "reasoning", "thinking", "stream_options", "include_usage"]
            .contains(where: lower.contains) { return true }
        // An everyday word in these messages, and a key in the JSON some of them quote: only where it's named as a field.
        return lower.range(of: #"(parameter|argument|field|key|property|input)s?:? ["'`]?provider\b|["'`]provider["'`](?!\s*:)|\bbody\.provider\b"#,
                           options: .regularExpression) != nil
    }

    /// Endpoints and models that turned an optional parameter down (a reasoning switch the model doesn't take, say): their
    /// later clean-ups go out bare at once, instead of each one paying for the refusal first. Kept until the app quits.
    static let bareOnly = BareRequests()
    /// Endpoints and models whose last two streams in a row ended without saying they had finished (see `polish`).
    static let endsUnsaid = BareRequests()

    static func bareKey(_ baseURL: URL, _ model: String) -> String {
        var base = baseURL.absoluteString
        while base.hasSuffix("/") { base.removeLast() }
        return base + "\n" + model
    }

    /// The set behind `bareOnly` and `endsUnsaid`, safe to use from any task.
    final class BareRequests: @unchecked Sendable {
        private let lock = NSLock()
        private var keys: Set<String> = []
        func contains(_ key: String) -> Bool { lock.withLock { keys.contains(key) } }
        func insert(_ key: String) { lock.withLock { _ = keys.insert(key) } }
        func remove(_ key: String) { lock.withLock { _ = keys.remove(key) } }
    }

    private struct StreamLimits: Sendable {
        let idle: Double
        let total: Double
        let firstToken: Double
    }

    private func streamPolish(
        transcript: String, options: PolishOptions, includeOptional: Bool,
        limits: StreamLimits, onPartial: (@Sendable (String) -> Void)?
    ) async throws -> PolishResult {
        var request = try request(path: "chat/completions", idleTimeout: limits.idle)
        request.setValue("text/event-stream", forHTTPHeaderField: "Accept")
        let body = polishBody(transcript: transcript, options: options, includeOptional: includeOptional)
        request.httpBody = try JSONSerialization.data(withJSONObject: body)
        let messages = (body["messages"] as? [[String: String]] ?? []).compactMap { $0["content"] }
        let reminder = options.relayout ? Prompts.relayoutReminder : Prompts.reminder(translation: options.translation, strength: options.strength)
        let selection = options.selection
        let asks = options.ask
        let instruction = transcript
        let session = self.session
        // A custom mode's answer comes as it is: `ModeAnswerCheck` takes off what isn't part of it, by its instruction (WO-205).
        let isModes = options.customInstruction != nil
        // What a model puts round a clean-up comes off, when it wasn't said (WO-213). The partial answers keep it: nothing shows
        // them, they only move the bar.
        let isCleanup = !isModes && !asks && selection == nil && options.translation == nil && !options.relayout
        let answering = OnceFlag()
        // Told as the request goes out (not when it's built, nor for one cancelled first), so History says so only when
        // the text around the cursor really went to the provider.
        let sentContext = !options.relayout && options.translation == nil && options.selection == nil && !options.ask
            && Prompts.contextBlock(options.context) != nil
        if sentContext, !Task.isCancelled { options.onContextSent?() }

        // One line in the log per request (`NetLog`): a translation or an edit is a chat request too.
        let kind = options.ask ? "ask" : options.selection != nil ? "edit" : options.translation != nil ? "translate" : "chat"
        return try await NetLog.timed(kind: kind, provider: endpoint.id.rawValue, model: options.model) {
            try await withTimeout(limits.total) { [request] in
                try await withThrowingTaskGroup(of: PolishResult?.self) { group in
                    group.addTask {
                        do {
                            return try await Self.readPolishStream(session: session, request: request, messages: messages,
                                                                   reminder: reminder, selection: selection, asks: asks,
                                                                   instruction: instruction, sentContext: sentContext,
                                                                   isModes: isModes, isCleanup: isCleanup, answering: answering,
                                                                   onPartial: onPartial)
                        } catch let error as URLError where error.code == .timedOut {
                            // No byte for the idle timeout.
                            throw APIError.timeout(seconds: limits.idle)
                        }
                    }
                    group.addTask {
                        try await Task.sleep(nanoseconds: UInt64(limits.firstToken * 1_000_000_000))
                        if answering.isSet { return nil }
                        throw APIError.timeout(seconds: limits.firstToken)
                    }
                    defer { group.cancelAll() }
                    while let finished = try await group.next() {
                        if let result = finished { return result }
                    }
                    throw APIError.cancelled
                }
            }
        }
    }

    /// `selection`: the text an edit works on (its answer is cleaned up as an edit's, by `instruction`), nil for a
    /// clean-up or translation. `asks`: the answer to a question (about `selection`, if any), cleaned up as one. `isCleanup`:
    /// `instruction` is what was said, cleaned up (see `CleanupAnswer`).
    private static func readPolishStream(
        session: URLSession, request: URLRequest, messages: [String], reminder: String, selection: String?, asks: Bool,
        instruction: String, sentContext: Bool, isModes: Bool, isCleanup: Bool, answering: OnceFlag,
        onPartial: (@Sendable (String) -> Void)?
    ) async throws -> PolishResult {
        let (bytes, response) = try await session.bytes(for: request)
        guard let http = response as? HTTPURLResponse else { throw APIError.badResponse("no HTTP response") }
        guard (200..<300).contains(http.statusCode) else {
            var data = Data()
            for try await byte in bytes { data.append(byte); if data.count > 4096 { break } }
            throw APIClient.failure(http, body: data)
        }
        let parser = SSEParser()
        var text = ""
        var finishReason: String?
        var receivedDone = false
        var usage: RequestUsage?
        loop: for try await line in ByteLines(bytes) {
            for event in parser.parse(line: line) {
                switch event {
                case let .content(piece):
                    text += piece
                    answering.set()
                    onPartial?(text)
                case let .finished(reason):
                    finishReason = reason
                case .done:
                    receivedDone = true
                    break loop
                case let .usage(reported):
                    usage = reported
                case let .error(message, status):
                    // The error's own code (401, 402, 429…) decides whether asking again can help; without one it's
                    // the upstream provider failing.
                    throw APIError.http(status: status ?? 502, message: message)
                }
            }
        }
        var cleaned: String
        if isModes {
            cleaned = text.trimmingCharacters(in: .whitespacesAndNewlines)
        } else if asks {
            cleaned = Prompts.sanitizeAskOutput(text, selection: selection)
        } else {
            cleaned = selection.map { Prompts.sanitizeCommandOutput(text, selection: $0, instruction: instruction) }
                ?? Prompts.sanitizePolishOutput(text, reminder: reminder, sentContext: sentContext)
        }
        if isCleanup { cleaned = CleanupAnswer.tidied(cleaned, said: instruction) }
        guard !cleaned.isEmpty else { throw APIError.badResponse(L("模型返回了空内容", "the model returned nothing")) }
        if usage == nil || (usage?.inputTokens == nil && usage?.outputTokens == nil && usage?.cost == nil) {
            usage = APIClient.estimatedUsage(messages: messages, output: text)
        }
        return PolishResult(text: cleaned, truncated: isTruncated(finishReason: finishReason, receivedDone: receivedDone),
                            usage: usage, brokeOff: finishReason == nil && !receivedDone)
    }

    /// An answer stopped by the output limit or a content filter is incomplete, and so is a stream that ended without
    /// saying it had finished (neither a finish reason nor `[DONE]`): the connection broke off. Inserting it as the
    /// clean-up would silently lose the rest of the dictation.
    static func isTruncated(finishReason: String?, receivedDone: Bool) -> Bool {
        switch finishReason {
        case "length", "content_filter": return true
        case nil: return !receivedDone
        default: return false
        }
    }
}

extension APIClient {
    /// Token counts guessed from the messages sent and the text received, for servers that report none.
    static func estimatedUsage(messages: [String], output: String) -> RequestUsage {
        let input = messages.reduce(0) { $0 + TokenEstimate.count($1) + 4 }
        return RequestUsage(inputTokens: input, outputTokens: TokenEstimate.count(output), estimated: true)
    }
}

/// Set once, by the stream when the answer starts; read by the first-token deadline.
private final class OnceFlag: @unchecked Sendable {
    private let lock = NSLock()
    private var value = false

    func set() { lock.withLock { value = true } }
    var isSet: Bool { lock.withLock { value } }
}
