import Foundation

/// Asking a question by voice ("Ask"): while its own shortcut is held the user speaks a question ("what's the git command
/// to undo the last commit"), and the answer streams into a card above the capsule, with Insert, Copy and Open in
/// Scratchpad. Nothing is ever inserted on its own: the user picks what happens to the answer, or closes the card (Esc).
/// With text selected the question is about it ("summarise this", "translate this to German"): the selection goes in the
/// request as data, as with an edit (see `SelectionCommand`), and is never replaced. It uses the clean-up's provider and
/// models. The same as the Windows app's, with shared cases in `testdata/ask-cases.json`.
public enum AskCommand {
    /// What a question saves as its `mode` in History, where it shows with a "Question" badge, its answer in the details.
    /// The selection it was about isn't kept, only its length, as for an edit.
    public static let recordMode = "ask"

    /// Whether a History record's `mode` is a question.
    public static func isAsk(mode: String?) -> Bool { mode == recordMode }

    /// Room for the answer: short ones are asked for, but "write an email" or "list all" can run longer. The card shows up
    /// to `maxLines` of it, and Open in Scratchpad the rest.
    public static let maxTokens = 2048

    /// How many lines of the answer the card shows before it scrolls.
    public static let visibleLines = 3
    /// How many lines it scrolls to; the rest of a longer answer is in Insert, Copy and Open in Scratchpad.
    public static let maxLines = 12

    /// The longest selection a question can be about, in characters (as Swift counts them): the same as an edit's.
    public static var maxSelectionCharacters: Int { SelectionCommand.maxCharacters }

    /// Why an answer can't be shown, or nil when it can: only an empty one. A refusal or a cut-off answer is still shown,
    /// since nothing goes anywhere until the user says so.
    public static func fallback(output: String) -> PolishFallback? {
        output.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ? .failed : nil
    }

    // MARK: Running the question

    /// The answer to `question`, about the routes' selection (their options' `selection`) when there is one: in one
    /// request, hedged between the routes and asked a second time after a transient failure, like a clean-up. The routes'
    /// options must have `ask` set. Throws when no answer came back.
    public static func run(
        question: String,
        primary: PolishRoute,
        backup: PolishRoute?,
        onPartial: (@Sendable (String) -> Void)? = nil
    ) async throws -> SegmentedPolishResult {
        let policy = RetryPolicy(maxAttempts: 2, retriesTimeouts: false)
        return try await run(question: question, polish: { partial in
            try await policy.run { _ in
                try await HedgedPolish.run(transcript: question, primary: primary, backup: backup, onPartial: partial)
            }
        }, onPartial: onPartial)
    }

    /// Asks `polish` once and puts its answer through `fallback`; the result has one part, whose fallback says why the
    /// answer can't be shown (and then its text is empty). Throws when `polish` does.
    public static func run(
        question: String,
        polish: @Sendable ((@Sendable (String) -> Void)?) async throws -> HedgedPolishResult,
        onPartial: (@Sendable (String) -> Void)? = nil
    ) async throws -> SegmentedPolishResult {
        let start = ProcessInfo.processInfo.systemUptime
        let answer: HedgedPolishResult
        do {
            answer = try await polish(onPartial)
        } catch {
            throw APIError.from(error)
        }
        if Task.isCancelled { throw APIError.cancelled }
        let unusable = Self.fallback(output: answer.result.text)
        let part = SegmentedPolishResult.Part(transcript: question, answer: answer, fallback: unusable, error: nil)
        return SegmentedPolishResult(text: unusable == nil ? answer.result.text : "", parts: [part],
                                     firstTokenSeconds: answer.firstTokenSeconds,
                                     totalSeconds: ProcessInfo.processInfo.systemUptime - start)
    }
}

/// The evaluation's checks of an answer to a question (`eval/ask-cases.json`, run with `--eval-polish … --ask`), beyond
/// the strings a case names: plain text, brief unless asked for more, no preamble, sign-off or refusal. The same as the
/// Windows app's.
public enum AskChecks {
    /// The longest answer, in words, unless a case allows more (`PolishCase.maxWords`): the prompt asks for about 60.
    public static let defaultMaxWords = 80

    /// How an answer starts that only introduces it, lower-case.
    static let preambles = ["sure", "certainly", "of course", "great question", "good question", "here is", "here's",
                            "以下是", "好的", "当然", "好问题", "bien sûr", "bonne question", "voici", "gerne", "natürlich",
                            "gute frage", "klar,"]
    /// How an answer ends that only signs off, lower-case.
    static let signOffs = ["i hope this helps", "hope this helps", "let me know if", "希望对你有帮助", "希望能帮到你",
                           "j'espère que cela", "ich hoffe, das hilft", "ich hoffe das hilft"]
    /// How a refusal or a question back starts, lower-case (besides an edit's, `Prompts.commandRefusals`).
    static let refusals = ["je ne peux pas", "désolé", "ich kann nicht", "leider kann ich", "entschuldigung",
                           "抱歉，我", "我无法回答", "作为一个ai", "作为ai"]

    /// What's wrong with `output` (the answer as the card shows it) beyond a case's strings; `raw` is the answer as it
    /// came, for its Markdown. `maxWords`: the case's own limit, or `defaultMaxWords`. `language`: the language the
    /// answer must be in ("en", "zh", "de", "fr"…), checked where it can be told (see `ExampleLanguage.detect`).
    public static func failures(output: String, raw: String, maxWords: Int?, language: String?) -> [String] {
        var failures: [String] = []
        failures += markdown(raw).map { "markdown: \($0)" }
        let limit = maxWords ?? defaultMaxWords
        let count = words(output)
        if count > limit { failures.append("\(count) words, more than \(limit)") }
        let lower = output.lowercased().replacingOccurrences(of: "’", with: "'")
        if preambles.contains(where: { lower.hasPrefix($0) }) { failures.append("preamble") }
        let ending = String(lower.suffix(80))
        if signOffs.contains(where: { ending.contains($0) }) { failures.append("sign-off") }
        if refuses(output) { failures.append("refusal") }
        if let language, let found = ExampleLanguage.detect(output), found != language {
            failures.append("in \(found), not \(language)")
        }
        return failures
    }

    /// The Markdown in `text` a card can't show: a code fence, a heading, bold, a table.
    public static func markdown(_ text: String) -> [String] {
        var found: [String] = []
        let lines = text.replacingOccurrences(of: "\r\n", with: "\n").components(separatedBy: "\n")
        if text.contains("```") { found.append("code fence") }
        if lines.contains(where: { Prompts.withoutHeadingMark($0) != $0 }) { found.append("heading") }
        if lines.contains(where: { Prompts.withoutBold($0) != $0 }) { found.append("bold") }
        if lines.contains(where: { line in
            line.trimmingCharacters(in: .whitespaces).hasPrefix("|") && line.filter({ character in character == "|" }).count >= 3
        }) {
            found.append("table")
        }
        return found
    }

    /// Whether `text` starts like a refusal or a question back: an edit's refusals and their subjects, in any of the
    /// languages asked in.
    public static func refuses(_ text: String) -> Bool {
        let start = text.trimmingCharacters(in: .whitespacesAndNewlines).lowercased().replacingOccurrences(of: "’", with: "'")
        if refusals.contains(where: { start.hasPrefix($0) }) { return true }
        return Prompts.commandRefusals.contains(where: { start.hasPrefix($0) })
            && Prompts.commandRefusalSubjects.contains(where: { start.contains($0) })
    }

    /// How many words `text` has: its words (see `ExampleLanguage.words`), where a run of Chinese, Japanese or Korean
    /// characters counts one word for every two of them.
    public static func words(_ text: String) -> Int {
        ExampleLanguage.words(text).reduce(0) { count, word in
            let wide = word.unicodeScalars.filter { isWide($0.value) }.count
            return count + (wide > 0 ? (wide + 1) / 2 : 1)
        }
    }

    private static func isWide(_ scalar: UInt32) -> Bool {
        (0x3040...0x30FF).contains(scalar) || (0x4E00...0x9FFF).contains(scalar) || (0xAC00...0xD7AF).contains(scalar)
    }
}
