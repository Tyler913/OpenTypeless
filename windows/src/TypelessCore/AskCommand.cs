using System.Diagnostics;

namespace TypelessCore;

/// <summary>
/// Asking a question by voice ("Ask"): while its own shortcut is held the user speaks a question ("what's the git command
/// to undo the last commit"), and the answer streams into a card above the capsule, with Insert, Copy and Open in
/// Scratchpad. Nothing is ever inserted on its own: the user picks what happens to the answer, or closes the card (Esc).
/// With text selected the question is about it ("summarise this", "translate this to German"): the selection goes in the
/// request as data, as with an edit (see <see cref="SelectionCommand"/>), and is never replaced. It uses the clean-up's
/// provider and models. The same as the macOS app's, with shared cases in <c>testdata/ask-cases.json</c>.
/// </summary>
public static class AskCommand
{
    /// <summary>
    /// What a question saves as its mode in History, where it shows with a "Question" badge, its answer in the details. The
    /// selection it was about isn't kept, only its length, as for an edit.
    /// </summary>
    public const string RecordMode = "ask";

    /// <summary>Whether a History record's mode is a question.</summary>
    public static bool IsAsk(string? mode) => mode == RecordMode;

    /// <summary>
    /// Room for the answer: short ones are asked for, but "write an email" or "list all" can run longer. The card scrolls
    /// through all of it (WO-81).
    /// </summary>
    public const int MaxTokens = 2048;

    /// <summary>How many lines tall the answer's place in the card is at least, once there's an answer.</summary>
    public const int VisibleLines = 3;
    /// <summary>How many lines tall it grows to with a longer answer; past that, it scrolls through the whole answer.</summary>
    public const int MaxLines = 12;

    /// <summary>
    /// Why an answer can't be shown, or null when it can: only an empty one. A refusal or a cut-off answer is still shown,
    /// since nothing goes anywhere until the user says so.
    /// </summary>
    public static PolishFallback? Fallback(string output) => output.Trim().Length == 0 ? PolishFallback.Failed : null;

    // MARK: - The request

    /// <summary>
    /// The system message of a question: the ask prompt (<see cref="Prompts.AskSystemPrompt"/>), then who is speaking
    /// (WO-186), when Style's About me says it. With none it's the ask prompt, byte for byte.
    /// </summary>
    internal static string SystemPrompt(IEnumerable<string> vocabulary, string extraInstructions, IReadOnlyList<Correction>? misheard,
                                        AboutMe? aboutMe) =>
        Prompts.AskSystemPrompt(vocabulary, extraInstructions, misheard) + (aboutMe ?? AboutMe.Empty).AskSection;

    /// <summary>
    /// The user message of a question (<see cref="Prompts.AskUserMessage"/>). With an About me, its tags come out of the
    /// question and the selection, so a text someone else wrote can't pass for it.
    /// </summary>
    internal static string UserMessage(string question, string? selection, AboutMe? aboutMe) =>
        aboutMe is null or { IsEmpty: true }
            ? Prompts.AskUserMessage(question, selection)
            : Prompts.AskUserMessage(AboutMe.WithoutTags(question, AboutMe.Tags), selection is null ? null : AboutMe.WithoutTags(selection, AboutMe.Tags));

    // MARK: - Showing the answer

    /// <summary>The WORD JOINER (U+2060) that keeps a line from breaking where it stands: drawn as nothing.</summary>
    public const char WordJoiner = '\u2060';

    /// <summary>
    /// One line of an answer as the card draws it: its text with word joiners (see <see cref="DisplayText"/>), and whether
    /// it's a command, drawn in the monospaced body style.
    /// </summary>
    public readonly record struct DisplayLine(string Text, bool IsCommand);

    /// <summary>
    /// The answer as the card draws it, one entry a line (WO-81). Only for the card: Insert, Copy and Open in Scratchpad
    /// take the answer as it came, and the display text minus its word joiners is that answer. A line breaker may break
    /// after a hyphen, which cut "Use --hard" into "Use --" / "hard": a WORD JOINER goes after every <c>-</c> with a
    /// non-space on its right, so "--hard", "-rf", "e-mail" and "x86-64" never break inside. A line the prompt put on its
    /// own that looks like a command (see <see cref="IsCommandLine"/>) also gets one after each <c>/</c>, <c>\</c> and
    /// <c>|</c> inside a token, so a path stays whole too, and is drawn monospaced. The same as the macOS app's, with
    /// shared cases in <c>testdata/ask-display-cases.json</c>.
    /// </summary>
    public static List<DisplayLine> DisplayLines(string answer) =>
        answer.Split('\n').Select(line =>
        {
            var command = IsCommandLine(line);
            return new DisplayLine(Joined(line, command), command);
        }).ToList();

    /// <summary><see cref="DisplayLines"/>' text, one line after another.</summary>
    public static string DisplayText(string answer) => string.Join("\n", DisplayLines(answer).Select(line => line.Text));

    /// <summary>The command words a command line can start with (followed by an argument), lower-case.</summary>
    internal static readonly HashSet<string> CommandWords =
    [
        "apt", "apt-get", "awk", "brew", "bundle", "cargo", "cat", "cd", "chmod", "chown", "choco", "cmd", "code", "composer",
        "conda", "cp", "crontab", "curl", "defaults", "del", "df", "diff", "dir", "dism", "docker", "dotnet", "du", "echo",
        "export", "ffmpeg", "find", "flutter", "gem", "gh", "git", "go", "gradle", "grep", "head", "java", "jq", "kill",
        "killall", "kubectl", "launchctl", "less", "ln", "ls", "make", "man", "mkdir", "mv", "mvn", "nano", "netstat", "node",
        "npm", "npx", "open", "osascript", "pbcopy", "php", "ping", "pip", "pip3", "pkill", "pnpm", "poetry", "powershell",
        "ps", "pwsh", "python", "python3", "rails", "rm", "rmdir", "rsync", "ruby", "rustup", "scp", "sed", "setx", "sfc",
        "sort", "source", "ssh", "sudo", "swift", "systemctl", "tail", "tar", "taskkill", "terraform", "tmux", "top",
        "touch", "uv", "vim", "wc", "wget", "which", "winget", "xargs", "xcode-select", "yarn", "zip", "unzip",
    ];

    /// <summary>
    /// Whether <paramref name="line"/> looks like a command the prompt put on a line of its own: it doesn't end like a
    /// sentence or an introduction (<c>.</c>, <c>!</c>, <c>?</c>, <c>:</c>, <c>,</c>, <c>;</c>, <c>…</c>, in any width),
    /// isn't a list item, has no word ending in <c>:</c> or <c>,</c> ("Subject: …"), and either holds <c>--</c>,
    /// <c>|</c>, <c>~</c>, <c>=</c> or <c>/</c> with no Chinese, Japanese or Korean in it, or starts with a command word
    /// (or a PowerShell Verb-Noun) followed by an argument.
    /// </summary>
    public static bool IsCommandLine(string line)
    {
        var text = line.Trim();
        if (text.Length == 0) return false;
        if (".!?:,;…。！？：，；".Contains(text[^1])) return false;
        var tokens = text.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        var first = tokens[0];
        if (first is "-" or "*" or "•") return false;
        if (IsListNumber(first)) return false;
        if (tokens.Any(token => token.EndsWith(':') || token.EndsWith(','))) return false;
        var wide = text.Any(IsWide);
        if (!wide && new[] { "--", "|", "~", "=", "/" }.Any(mark => text.Contains(mark, StringComparison.Ordinal))) return true;
        if (tokens.Length < 2) return false;
        return CommandWords.Contains(first) || IsVerbNoun(first);
    }

    /// <summary>"1." or "2)": a numbered list item's number.</summary>
    private static bool IsListNumber(string token) =>
        token.Length >= 2 && token[^1] is '.' or ')' && token[..^1].All(c => c is >= '0' and <= '9');

    /// <summary>A PowerShell cmdlet's name: "Get-ChildItem", "Set-ExecutionPolicy".</summary>
    private static bool IsVerbNoun(string token)
    {
        var parts = token.Split('-');
        return parts.Length == 2 && parts.All(part =>
            part.Length >= 2 && part[0] is >= 'A' and <= 'Z' && part.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z'));
    }

    /// <summary>
    /// <paramref name="line"/> with a word joiner after each <c>-</c> (and in a command, each <c>/</c>, <c>\</c> and
    /// <c>|</c>) that has a non-space on its right, unless one is there already.
    /// </summary>
    private static string Joined(string line, bool command)
    {
        var builder = new System.Text.StringBuilder(line.Length + 8);
        for (var index = 0; index < line.Length; index++)
        {
            var c = line[index];
            builder.Append(c);
            var joins = c == '-' || (command && c is '/' or '\\' or '|');
            if (!joins || index + 1 >= line.Length) continue;
            var next = line[index + 1];
            if (char.IsWhiteSpace(next) || next == WordJoiner) continue;
            builder.Append(WordJoiner);
        }
        return builder.ToString();
    }

    private static bool IsWide(char c) =>
        c is >= '\u3040' and <= '\u30FF' or >= '\u4E00' and <= '\u9FFF' or >= '\uAC00' and <= '\uD7AF' or >= '\uFF00' and <= '\uFFEF';

    // MARK: - Follow-ups

    /// <summary>How many earlier questions a follow-up carries at most (WO-88): the newest ones.</summary>
    public const int MaxEarlierTurns = 3;

    /// <summary>How long an earlier answer is when a follow-up carries it, at most, in characters as Swift counts them (text elements).</summary>
    public const int EarlierAnswerLimit = 2000;

    /// <summary>
    /// What a follow-up sends of the conversation so far: the newest <see cref="MaxEarlierTurns"/> turns, oldest first, each
    /// answer cut to <see cref="EarlierAnswerLimit"/> (with "…"), and none whose question or answer is empty. The same as
    /// the macOS app's, with shared cases in <c>testdata/ask-followup-cases.json</c>.
    /// </summary>
    public static IReadOnlyList<AskTurn> EarlierTurns(IEnumerable<AskTurn> turns)
    {
        var kept = turns.Where(t => !string.IsNullOrWhiteSpace(t.Question) && !string.IsNullOrWhiteSpace(t.Answer)).ToList();
        return kept.Skip(Math.Max(0, kept.Count - MaxEarlierTurns)).Select(turn =>
        {
            var info = new System.Globalization.StringInfo(turn.Answer);
            return info.LengthInTextElements <= EarlierAnswerLimit
                ? turn
                : turn with { Answer = info.SubstringByTextElements(0, EarlierAnswerLimit) + "…" };
        }).ToList();
    }

    // MARK: - Running the question

    /// <summary>
    /// The answer to <paramref name="question"/>, about the routes' selection (their options'
    /// <see cref="PolishOptions.Selection"/>) when there is one: in one request, hedged between the routes and asked a
    /// second time after a transient failure, like a clean-up. The routes' options must have <see cref="PolishOptions.Ask"/>
    /// set. Throws when no answer came back.
    /// </summary>
    public static Task<SegmentedPolishResult> Run(string question, PolishRoute primary, PolishRoute? backup,
                                                  Action<string>? onPartial = null, CancellationToken cancellationToken = default,
                                                  RequestMeter? meter = null)
    {
        var policy = new RetryPolicy(MaxAttempts: 2, RetriesTimeouts: false, LongestWait: RetryPolicy.CleanUpLongestWait);
        return Run(question, (partial, token) => policy.Run(
                       (_, ct) => HedgedPolish.Run(question, primary, backup, cancellationToken: ct, onPartial: partial, meter: meter),
                       cancellationToken: token),
                   onPartial, cancellationToken);
    }

    /// <summary>
    /// Asks <paramref name="polish"/> once and puts its answer through <see cref="Fallback"/>; the result has one part,
    /// whose fallback says why the answer can't be shown (and then its text is empty). Throws when
    /// <paramref name="polish"/> does.
    /// </summary>
    public static async Task<SegmentedPolishResult> Run(string question,
                                                        Func<Action<string>?, CancellationToken, Task<HedgedPolishResult>> polish,
                                                        Action<string>? onPartial = null, CancellationToken cancellationToken = default)
    {
        var clock = Stopwatch.StartNew();
        HedgedPolishResult answer;
        try
        {
            answer = await polish(onPartial, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            throw ApiException.From(error);
        }
        if (cancellationToken.IsCancellationRequested) throw ApiException.Cancelled();
        var unusable = Fallback(answer.Result.Text);
        var part = new SegmentedPolishResult.Part(question, answer, unusable, null);
        return new SegmentedPolishResult(unusable == null ? answer.Result.Text : "", [part], answer.FirstTokenSeconds,
                                         clock.Elapsed.TotalSeconds);
    }
}

/// <summary>
/// The evaluation's checks of an answer to a question (<c>eval/ask-cases.json</c>, run with <c>--eval-polish … --ask</c>),
/// beyond the strings a case names: plain text, brief unless asked for more, no preamble, sign-off or refusal. The same as
/// the macOS app's.
/// </summary>
/// <summary>One question asked by voice and the answer it got: a follow-up carries the ones before it (see <see cref="AskCommand.EarlierTurns"/>).</summary>
public sealed record AskTurn(
    [property: System.Text.Json.Serialization.JsonPropertyName("question")] string Question,
    [property: System.Text.Json.Serialization.JsonPropertyName("answer")] string Answer);

/// <summary>
/// The questions asked one after another while the Ask card showed (WO-88): the first question's History ID names the
/// conversation, and a follow-up carries its <see cref="Turns"/>. What becomes of it when a question ends (WO-96) is
/// <see cref="After"/>: only an answer moves it on, and only a card closed for good, or a dictation that isn't a question,
/// ends it. A follow-up that ends with no question (too short, nothing heard, Esc, a selection too long, no answer) leaves
/// it as it was, and the card comes back with the answer it showed. The same as the macOS app's, with shared cases in
/// <c>testdata/ask-followup-cases.json</c>.
/// </summary>
/// <param name="Turns">What a follow-up carries (see <see cref="AskCommand.EarlierTurns"/>): the newest few.</param>
/// <param name="Answered">How many questions have been answered in it, all of them (<see cref="Turns"/> keeps only the newest).</param>
public sealed record AskConversation(string FirstId, string FirstQuestion, IReadOnlyList<AskTurn> Turns, int Answered)
{
    /// <summary>How a question (or whatever started while the card showed) ended.</summary>
    public enum Outcome
    {
        /// <summary>An answer came back and shows on the card.</summary>
        Answered,
        /// <summary>Let go of too soon: an accidental tap.</summary>
        TooShort,
        /// <summary>Nothing was heard.</summary>
        Empty,
        /// <summary>Esc, while recording or waiting.</summary>
        Cancelled,
        /// <summary>The selection it was about is too long to send.</summary>
        SelectionTooLong,
        /// <summary>The transcription or the request failed, or the model gave no answer.</summary>
        Failed,
        /// <summary>The card went: ✕, Esc on the card, Insert, Copy, Open in Scratchpad, the idle clock, a key or a click elsewhere.</summary>
        CardClosed,
        /// <summary>A dictation that isn't a question started.</summary>
        OtherDictation,
    }

    /// <summary>The number of the question a follow-up asks now: "Following up · question 2" (WO-96).</summary>
    public int NextQuestionNumber => Answered + 1;

    /// <summary>Whether the card comes back as it was when a follow-up ends with <paramref name="outcome"/>: every way of ending with no answer.</summary>
    public static bool RestoresCard(Outcome outcome) =>
        outcome is Outcome.TooShort or Outcome.Empty or Outcome.Cancelled or Outcome.SelectionTooLong or Outcome.Failed;

    /// <summary>
    /// The conversation once the question asked in <paramref name="conversation"/> (null for one of its own) ends with
    /// <paramref name="outcome"/>; <paramref name="answered"/> is that question's History ID, its text and its answer, for
    /// <see cref="Outcome.Answered"/> only.
    /// </summary>
    public static AskConversation? After(Outcome outcome, AskConversation? conversation,
                                         (string Id, string Question, string Answer)? answered = null)
    {
        switch (outcome)
        {
            case Outcome.Answered:
                if (answered is not { } turn) return conversation;
                var asked = new AskTurn(turn.Question, turn.Answer);
                return conversation is null
                    ? new AskConversation(turn.Id, turn.Question, AskCommand.EarlierTurns([asked]), 1)
                    : new AskConversation(conversation.FirstId, conversation.FirstQuestion,
                                          AskCommand.EarlierTurns([.. conversation.Turns, asked]), conversation.Answered + 1);
            case Outcome.CardClosed:
            case Outcome.OtherDictation:
                return null;
            default:
                return conversation;
        }
    }

    /// <summary>Equal when every field is, the turns compared one by one (for the shared cases).</summary>
    public bool Equals(AskConversation? other) =>
        other is not null && FirstId == other.FirstId && FirstQuestion == other.FirstQuestion && Answered == other.Answered
        && Turns.SequenceEqual(other.Turns);

    public override int GetHashCode() => HashCode.Combine(FirstId, FirstQuestion, Answered, Turns.Count);
}

public static class AskChecks
{
    /// <summary>The longest answer, in words, unless a case allows more (<see cref="PolishCase.MaxWords"/>): the prompt asks for about 60.</summary>
    public const int DefaultMaxWords = 80;

    /// <summary>How an answer starts that only introduces it, lower-case.</summary>
    internal static readonly string[] Preambles = ["sure", "certainly", "of course", "great question", "good question", "here is", "here's",
                                                   "以下是", "好的", "当然", "好问题", "bien sûr", "bonne question", "voici", "gerne", "natürlich",
                                                   "gute frage", "klar,"];
    /// <summary>How an answer ends that only signs off, lower-case.</summary>
    internal static readonly string[] SignOffs = ["i hope this helps", "hope this helps", "let me know if", "希望对你有帮助", "希望能帮到你",
                                                  "j'espère que cela", "ich hoffe, das hilft", "ich hoffe das hilft"];
    /// <summary>How a refusal or a question back starts, lower-case (besides an edit's, <see cref="Prompts.CommandRefusals"/>).</summary>
    internal static readonly string[] Refusals = ["je ne peux pas", "désolé", "ich kann nicht", "leider kann ich", "entschuldigung",
                                                  "抱歉，我", "我无法回答", "作为一个ai", "作为ai"];

    /// <summary>
    /// What's wrong with <paramref name="output"/> (the answer as the card shows it) beyond a case's strings;
    /// <paramref name="raw"/> is the answer as it came, for its Markdown. <paramref name="maxWords"/>: the case's own limit,
    /// or <see cref="DefaultMaxWords"/>. <paramref name="language"/>: the language the answer must be in ("en", "zh", "de",
    /// "fr"…), checked where it can be told (see <see cref="ExampleLanguage.Detect"/>).
    /// </summary>
    public static List<string> Failures(string output, string raw, int? maxWords, string? language)
    {
        var failures = Markdown(raw).Select(found => "markdown: " + found).ToList();
        var limit = maxWords ?? DefaultMaxWords;
        var count = Words(output);
        if (count > limit) failures.Add($"{count} words, more than {limit}");
        var lower = output.ToLowerInvariant().Replace('’', '\'');
        if (Preambles.Any(p => lower.StartsWith(p, StringComparison.Ordinal))) failures.Add("preamble");
        var ending = lower.Length > 80 ? lower[^80..] : lower;
        if (SignOffs.Any(s => ending.Contains(s, StringComparison.Ordinal))) failures.Add("sign-off");
        if (Refuses(output)) failures.Add("refusal");
        if (language != null && ExampleLanguage.Detect(output) is { } found && found != language) failures.Add($"in {found}, not {language}");
        return failures;
    }

    /// <summary>The Markdown in <paramref name="text"/> a card can't show: a code fence, a heading, bold, a table.</summary>
    public static List<string> Markdown(string text)
    {
        var found = new List<string>();
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (text.Contains("```", StringComparison.Ordinal)) found.Add("code fence");
        if (lines.Any(line => Prompts.WithoutHeadingMark(line) != line)) found.Add("heading");
        if (lines.Any(line => Prompts.WithoutBold(line) != line)) found.Add("bold");
        if (lines.Any(line => line.Trim(' ', '\t').StartsWith('|') && line.Count(c => c == '|') >= 3)) found.Add("table");
        return found;
    }

    /// <summary>
    /// Whether <paramref name="text"/> starts like a refusal or a question back: an edit's refusals and their subjects, in
    /// any of the languages asked in.
    /// </summary>
    public static bool Refuses(string text)
    {
        var start = text.Trim().ToLowerInvariant().Replace('’', '\'');
        if (Refusals.Any(r => start.StartsWith(r, StringComparison.Ordinal))) return true;
        return Prompts.CommandRefusals.Any(r => start.StartsWith(r, StringComparison.Ordinal))
               && Prompts.CommandRefusalSubjects.Any(subject => start.Contains(subject, StringComparison.Ordinal));
    }

    /// <summary>
    /// How many words <paramref name="text"/> has: its words (see <see cref="ExampleLanguage.Words"/>), where a run of
    /// Chinese, Japanese or Korean characters counts one word for every two of them.
    /// </summary>
    public static int Words(string text) =>
        ExampleLanguage.Words(text).Sum(word =>
        {
            var wide = word.Count(IsWide);
            return wide > 0 ? (wide + 1) / 2 : 1;
        });

    private static bool IsWide(char c) => c is >= '\u3040' and <= '\u30FF' or >= '\u4E00' and <= '\u9FFF' or >= '\uAC00' and <= '\uD7AF';
}
