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

    /// Room for the answer: short ones are asked for, but "write an email" or "list all" can run longer. The card scrolls
    /// through all of it (WO-81).
    public static let maxTokens = 2048

    /// How many lines tall the answer's place in the card is at least, once there's an answer.
    public static let visibleLines = 3
    /// How many lines tall it grows to with a longer answer; past that, it scrolls through the whole answer.
    public static let maxLines = 12

    /// Why an answer can't be shown, or nil when it can: only an empty one. A refusal or a cut-off answer is still shown,
    /// since nothing goes anywhere until the user says so.
    public static func fallback(output: String) -> PolishFallback? {
        output.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ? .failed : nil
    }

    // MARK: The request

    /// The system message of a question: the ask prompt (`Prompts.askSystemPrompt`), then who is speaking (WO-186), when
    /// Style's About me says it. With none it's the ask prompt, byte for byte.
    static func systemPrompt(vocabulary: [String], misheard: [Correction], extraInstructions: String,
                             aboutMe: AboutMe) -> String {
        Prompts.askSystemPrompt(vocabulary: vocabulary, misheard: misheard, extraInstructions: extraInstructions)
            + aboutMe.askSection
    }

    /// The user message of a question (`Prompts.askUserMessage`). With an About me, its tags come out of the question and
    /// the selection, so a text someone else wrote can't pass for it.
    static func userMessage(question: String, selection: String?, aboutMe: AboutMe) -> String {
        guard !aboutMe.isEmpty else { return Prompts.askUserMessage(question: question, selection: selection) }
        return Prompts.askUserMessage(question: AboutMe.withoutTags(question, AboutMe.tags),
                                      selection: selection.map { AboutMe.withoutTags($0, AboutMe.tags) })
    }

    // MARK: Showing the answer

    /// The WORD JOINER (U+2060) that keeps a line from breaking where it stands: drawn as nothing.
    public static let wordJoiner: Character = "\u{2060}"

    /// One line of an answer as the card draws it: its text with word joiners (see `displayText`), and whether it's a
    /// command, drawn in the monospaced body style.
    public struct DisplayLine: Equatable, Sendable {
        public let text: String
        public let isCommand: Bool

        public init(text: String, isCommand: Bool) {
            self.text = text
            self.isCommand = isCommand
        }
    }

    /// The answer as the card draws it, one entry a line (WO-81). Only for the card: Insert, Copy and Open in Scratchpad
    /// take the answer as it came, and the display text minus its word joiners is that answer. A line breaker may break
    /// after a hyphen, which cut "Use --hard" into "Use --" / "hard": a WORD JOINER goes after every `-` with a non-space
    /// on its right, so "--hard", "-rf", "e-mail" and "x86-64" never break inside. A line the prompt put on its own that
    /// looks like a command (see `isCommandLine`) also gets one after each `/`, `\` and `|` inside a token, so a path stays
    /// whole too, and is drawn monospaced. The same as the Windows app's, with shared cases in
    /// `testdata/ask-display-cases.json`.
    public static func displayLines(_ answer: String) -> [DisplayLine] {
        // Split at each line feed as Windows does (a "\r\n" is one Character, so not by Characters).
        answer.unicodeScalars.split(separator: "\n", omittingEmptySubsequences: false).map { scalars in
            let line = String(String.UnicodeScalarView(scalars))
            let command = isCommandLine(line)
            return DisplayLine(text: joined(line, command: command), isCommand: command)
        }
    }

    /// `displayLines`' text, one line after another.
    public static func displayText(_ answer: String) -> String {
        displayLines(answer).map(\.text).joined(separator: "\n")
    }

    /// The command words a command line can start with (followed by an argument), lower-case.
    static let commandWords: Set<String> = [
        "apt", "apt-get", "awk", "brew", "bundle", "cargo", "cat", "cd", "chmod", "chown", "choco", "cmd", "code", "composer",
        "conda", "cp", "crontab", "curl", "defaults", "del", "df", "diff", "dir", "dism", "docker", "dotnet", "du", "echo",
        "export", "ffmpeg", "find", "flutter", "gem", "gh", "git", "go", "gradle", "grep", "head", "java", "jq", "kill",
        "killall", "kubectl", "launchctl", "less", "ln", "ls", "make", "man", "mkdir", "mv", "mvn", "nano", "netstat", "node",
        "npm", "npx", "open", "osascript", "pbcopy", "php", "ping", "pip", "pip3", "pkill", "pnpm", "poetry", "powershell",
        "ps", "pwsh", "python", "python3", "rails", "rm", "rmdir", "rsync", "ruby", "rustup", "scp", "sed", "setx", "sfc",
        "sort", "source", "ssh", "sudo", "swift", "systemctl", "tail", "tar", "taskkill", "terraform", "tmux", "top",
        "touch", "uv", "vim", "wc", "wget", "which", "winget", "xargs", "xcode-select", "yarn", "zip", "unzip",
    ]

    /// Whether `line` looks like a command the prompt put on a line of its own: it doesn't end like a sentence or an
    /// introduction (`.`, `!`, `?`, `:`, `,`, `;`, `…`, in any width), isn't a list item, has no word ending in `:` or `,`
    /// ("Subject: …"), and either holds `--`, `|`, `~`, `=` or `/` with no Chinese, Japanese or Korean in it, or starts
    /// with a command word (or a PowerShell Verb-Noun) followed by an argument.
    public static func isCommandLine(_ line: String) -> Bool {
        let text = line.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let last = text.unicodeScalars.last else { return false }
        if ".!?:,;…。！？：，；".unicodeScalars.contains(last) { return false }
        let tokens = text.split(whereSeparator: { $0 == " " || $0 == "\t" }).map(String.init)
        guard let first = tokens.first else { return false }
        if ["-", "*", "•"].contains(first) { return false }
        if isListNumber(first) { return false }
        if tokens.contains(where: { $0.hasSuffix(":") || $0.hasSuffix(",") }) { return false }
        let wide = text.unicodeScalars.contains { isWide($0.value) }
        if !wide, ["--", "|", "~", "=", "/"].contains(where: { text.contains($0) }) { return true }
        guard tokens.count >= 2 else { return false }
        return commandWords.contains(first) || isVerbNoun(first)
    }

    /// "1." or "2)": a numbered list item's number.
    private static func isListNumber(_ token: String) -> Bool {
        let scalars = Array(token.unicodeScalars)
        guard scalars.count >= 2, let mark = scalars.last, mark == "." || mark == ")" else { return false }
        return scalars.dropLast().allSatisfy { (48...57).contains($0.value) }
    }

    /// A PowerShell cmdlet's name: "Get-ChildItem", "Set-ExecutionPolicy".
    private static func isVerbNoun(_ token: String) -> Bool {
        let parts = token.split(separator: "-", omittingEmptySubsequences: false)
        guard parts.count == 2 else { return false }
        return parts.allSatisfy { part in
            guard let head = part.unicodeScalars.first, (65...90).contains(head.value), part.unicodeScalars.count >= 2 else {
                return false
            }
            return part.unicodeScalars.allSatisfy { (65...90).contains($0.value) || (97...122).contains($0.value) }
        }
    }

    /// `line` with a word joiner after each `-` (and in a command, each `/`, `\` and `|`) that has a non-space on its
    /// right, unless one is there already.
    private static func joined(_ line: String, command: Bool) -> String {
        let scalars = Array(line.unicodeScalars)
        var out = String.UnicodeScalarView()
        for (index, scalar) in scalars.enumerated() {
            out.append(scalar)
            let joins = scalar == "-" || (command && (scalar == "/" || scalar == "\\" || scalar == "|"))
            guard joins, index + 1 < scalars.count else { continue }
            let next = scalars[index + 1]
            if next.properties.isWhitespace || next == "\u{2060}" { continue }
            out.append("\u{2060}")
        }
        return String(out)
    }

    private static func isWide(_ scalar: UInt32) -> Bool {
        (0x3040...0x30FF).contains(scalar) || (0x4E00...0x9FFF).contains(scalar) || (0xAC00...0xD7AF).contains(scalar)
            || (0xFF00...0xFFEF).contains(scalar)
    }

    // MARK: Follow-ups

    /// How many earlier questions a follow-up carries at most (WO-88): the newest ones.
    public static let maxEarlierTurns = 3
    /// How long an earlier answer is when a follow-up carries it, at most, in characters (as Swift counts them).
    public static let earlierAnswerLimit = 2000

    /// What a follow-up sends of the conversation so far: the newest `maxEarlierTurns` turns, oldest first, each answer
    /// cut to `earlierAnswerLimit` (with "…"), and none whose question or answer is empty. The same as the Windows app's,
    /// with shared cases in `testdata/ask-followup-cases.json`.
    public static func earlierTurns(_ turns: [AskTurn]) -> [AskTurn] {
        turns.filter { !$0.question.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
            && !$0.answer.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }
            .suffix(maxEarlierTurns)
            .map { turn in
                guard turn.answer.count > earlierAnswerLimit else { return turn }
                return AskTurn(question: turn.question, answer: String(turn.answer.prefix(earlierAnswerLimit)) + "…")
            }
    }

    // MARK: Running the question

    /// The answer to `question`, about the routes' selection (their options' `selection`) when there is one: in one
    /// request, hedged between the routes and asked a second time after a transient failure, like a clean-up. The routes'
    /// options must have `ask` set. `meter`: a trial's (4.0), told what each request is billed at.
    /// Throws when no answer came back.
    public static func run(
        question: String,
        primary: PolishRoute,
        backup: PolishRoute?,
        meter: RequestMeter? = nil,
        onPartial: (@Sendable (String) -> Void)? = nil
    ) async throws -> SegmentedPolishResult {
        let policy = RetryPolicy(maxAttempts: 2, retriesTimeouts: false, longestWait: RetryPolicy.cleanUpLongestWait)
        return try await run(question: question, polish: { partial in
            try await policy.run { _ in
                try await HedgedPolish.run(transcript: question, primary: primary, backup: backup, meter: meter,
                                           onPartial: partial)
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

/// One question asked by voice and the answer it got: a follow-up carries the ones before it (see `AskCommand.earlierTurns`).
public struct AskTurn: Sendable, Equatable, Codable {
    public var question: String
    public var answer: String

    public init(question: String, answer: String) {
        self.question = question
        self.answer = answer
    }
}

/// The questions asked one after another while the Ask card showed (WO-88): the first question's History ID names the
/// conversation, and a follow-up carries its `turns`. What becomes of it when a question ends (WO-96) is `after`: only an
/// answer moves it on, and only a card closed for good, or a dictation that isn't a question, ends it. A follow-up that
/// ends with no question (too short, nothing heard, Esc, a selection too long, no answer) leaves it as it was, and the
/// card comes back with the answer it showed. The same as the Windows app's, with shared cases in
/// `testdata/ask-followup-cases.json`.
public struct AskConversation: Sendable, Equatable {
    /// How a question (or whatever started while the card showed) ended.
    public enum Outcome: String, Sendable, CaseIterable {
        /// An answer came back and shows on the card.
        case answered
        /// Let go of too soon: an accidental tap.
        case tooShort
        /// Nothing was heard.
        case empty
        /// Esc, while recording or waiting.
        case cancelled
        /// The selection it was about is too long to send.
        case selectionTooLong
        /// The transcription or the request failed, or the model gave no answer.
        case failed
        /// The card went: ✕, Esc on the card, Insert, Copy, Open in Scratchpad, the idle clock, a key or a click elsewhere.
        case cardClosed
        /// A dictation that isn't a question started.
        case otherDictation
    }

    public var firstID: String
    public var firstQuestion: String
    /// What a follow-up carries (see `AskCommand.earlierTurns`): the newest few.
    public var turns: [AskTurn]
    /// How many questions have been answered in it, all of them (`turns` keeps only the newest).
    public var answered: Int

    public init(firstID: String, firstQuestion: String, turns: [AskTurn], answered: Int) {
        self.firstID = firstID
        self.firstQuestion = firstQuestion
        self.turns = turns
        self.answered = answered
    }

    /// The number of the question a follow-up asks now: "Following up · question 2" (WO-96).
    public var nextQuestionNumber: Int { answered + 1 }

    /// Whether the card comes back as it was when a follow-up ends with `outcome`: every way of ending with no answer.
    public static func restoresCard(_ outcome: Outcome) -> Bool {
        switch outcome {
        case .tooShort, .empty, .cancelled, .selectionTooLong, .failed: true
        case .answered, .cardClosed, .otherDictation: false
        }
    }

    /// The conversation once the question asked in `conversation` (nil for one of its own) ends with `outcome`;
    /// `answered` is that question's History ID, its text and its answer, for `.answered` only.
    public static func after(_ outcome: Outcome, conversation: AskConversation?,
                             answered turn: (id: String, question: String, answer: String)? = nil) -> AskConversation? {
        switch outcome {
        case .answered:
            guard let turn else { return conversation }
            let asked = AskTurn(question: turn.question, answer: turn.answer)
            guard let conversation else {
                return AskConversation(firstID: turn.id, firstQuestion: turn.question,
                                       turns: AskCommand.earlierTurns([asked]), answered: 1)
            }
            return AskConversation(firstID: conversation.firstID, firstQuestion: conversation.firstQuestion,
                                   turns: AskCommand.earlierTurns(conversation.turns + [asked]),
                                   answered: conversation.answered + 1)
        case .tooShort, .empty, .cancelled, .selectionTooLong, .failed:
            return conversation
        case .cardClosed, .otherDictation:
            return nil
        }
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
