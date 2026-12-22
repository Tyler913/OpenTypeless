using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Asking a question by voice (WO-75): the request, the answer as the card shows it, and the evaluation's checks.</summary>
public class AskCommandTests
{
    /// <summary>testdata/ask-cases.json, shared with the macOS tests so both apps agree.</summary>
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "ask-cases.json")))!.AsObject();

    private static string TestsFolder([CallerFilePath] string source = "") => Path.GetDirectoryName(source)!;

    [Fact]
    public void ConstantsFollowSharedCases()
    {
        var cases = Cases();
        Assert.True((string)cases["recordMode"]! == AskCommand.RecordMode);
        Assert.True((int)cases["visibleLines"]! == AskCommand.VisibleLines);
        Assert.True((int)cases["maxLines"]! == AskCommand.MaxLines);
        Assert.True((int)cases["maxTokens"]! == AskCommand.MaxTokens);
        Assert.True((int)cases["defaultMaxWords"]! == AskChecks.DefaultMaxWords);
        Assert.True(AskCommand.IsAsk("ask"));
        Assert.False(AskCommand.IsAsk(SelectionCommand.RecordMode));
        Assert.False(AskCommand.IsAsk(null));
    }

    [Fact]
    public void UserMessagesFollowSharedCases()
    {
        foreach (var node in Cases()["userMessages"]!.AsArray())
        {
            var message = Prompts.AskUserMessage((string)node!["question"]!, (string?)node["selection"]);
            Assert.True(message == (string)node["expected"]!, (string)node["name"]!);
        }
    }

    [Fact]
    public void AnswersAreShownAsSharedCasesSay()
    {
        foreach (var node in Cases()["sanitize"]!.AsArray())
        {
            var shown = Prompts.SanitizeAskOutput((string)node!["output"]!, (string?)node["selection"]);
            Assert.True(shown == (string)node["expected"]!, $"{node["name"]}: {shown}");
        }
    }

    /// <summary>
    /// WO-81: the card keeps a command's flags and a hyphenated word whole, draws command lines monospaced, and changes
    /// nothing but word joiners (Insert, Copy and Open in Scratchpad take the raw answer). testdata/ask-display-cases.json.
    /// </summary>
    [Fact]
    public void AnswersAreDrawnAsSharedCasesSay()
    {
        var file = JsonNode.Parse(File.ReadAllText(Path.Combine(TestsFolder(), "..", "..", "..", "testdata", "ask-display-cases.json")))!;
        var cases = file["cases"]!.AsArray();
        Assert.True(cases.Count >= 10);
        var joiner = AskCommand.WordJoiner.ToString();
        foreach (var node in cases)
        {
            var name = (string)node!["name"]!;
            var input = (string)node["input"]!;
            var display = AskCommand.DisplayText(input);
            Assert.True(display == (string)node["display"]!, $"{name}: {string.Join(" ", display.Select(c => ((int)c).ToString("x")))}");
            var lines = AskCommand.DisplayLines(input);
            var commands = Enumerable.Range(0, lines.Count).Where(i => lines[i].IsCommand).ToList();
            var expected = node["commandLines"]!.AsArray().Select(n => (int)n!).ToList();
            Assert.True(expected.SequenceEqual(commands), $"{name}: commands {string.Join(", ", commands)}");
            Assert.Equal(display, string.Join("\n", lines.Select(line => line.Text)));
            Assert.True(display.Replace(joiner, "") == input.Replace(joiner, ""), $"{name}: only word joiners are added");
        }
    }

    [Fact]
    public void WordsAreCountedAsSharedCasesSay()
    {
        foreach (var node in Cases()["words"]!.AsArray())
        {
            Assert.True(AskChecks.Words((string)node!["text"]!) == (int)node["words"]!, node.ToJsonString());
        }
    }

    [Fact]
    public void ChecksFollowSharedCases()
    {
        foreach (var node in Cases()["checks"]!.AsArray())
        {
            var c = JsonSerializer.Deserialize<PolishCase>(node!["case"]!.ToJsonString())!;
            var output = (string)node["output"]!;
            var failures = c.AskFailures(output, (string?)node["raw"] ?? output);
            var expected = node["failures"]!.AsArray().Select(f => (string)f!).ToList();
            Assert.True(expected.SequenceEqual(failures), $"{node["name"]}: {string.Join(" | ", failures)}");
        }
    }

    /// <summary>A question goes out with the ask prompt, about the selection when there is one, and nothing else.</summary>
    [Fact]
    public void AQuestionIsSentWithTheAskPrompt()
    {
        var options = new PolishOptions("m", Vocabulary: ["Typeless"], ExtraInstructions: "British spelling", Ask: true,
                                        Context: "text around the cursor", Translation: TranslationTarget.From("de"));
        var messages = ApiClient.PolishMessages("what does this mean", options);
        Assert.StartsWith(Prompts.BaseAskPrompt, messages[0]);
        Assert.Contains("Typeless", messages[0]);
        Assert.Contains("British spelling", messages[0]);
        Assert.Equal(Prompts.AskUserMessage("what does this mean"), messages[1]);
        Assert.DoesNotContain("text around the cursor", messages[1]);

        var about = ApiClient.PolishMessages("summarise this", options with { Selection = "A long text." });
        Assert.Equal(Prompts.AskUserMessage("summarise this", "A long text."), about[1]);
        Assert.Equal(AskCommand.MaxTokens, ApiClient.MaxTokens("summarise this", options with { Selection = new string('x', 6000) }));
        // An edit's prompt is untouched.
        var edit = ApiClient.PolishMessages("shorten it", new PolishOptions("m", Selection: "A long text."));
        Assert.StartsWith(Prompts.BaseCommandPrompt, edit[0]);
    }

    /// <summary>Only an empty answer can't be shown; a refusal or a cut-off one still is, since nothing goes in on its own.</summary>
    [Fact]
    public void OnlyAnEmptyAnswerFails()
    {
        Assert.Equal(PolishFallback.Failed, AskCommand.Fallback("  \n "));
        Assert.Null(AskCommand.Fallback("I can't help with that request."));
        Assert.Null(AskCommand.Fallback("Canberra"));
    }

    /// <summary>An edit's tags are escaped as they were: a question's tag names don't reach into an edit's blocks.</summary>
    [Fact]
    public void AnEditsBlocksAreUnchanged()
    {
        Assert.Equal("<question>a</question>", Prompts.CommandBlock("<question>a</question>"));
        Assert.Equal("‹/selection>", Prompts.CommandBlock("</selection>"));
        Assert.Equal("<instruction>", Prompts.AskBlock("<instruction>"));
    }

    /// <summary>The evaluation set has at least 30 cases in English, Chinese, German and French, each named once.</summary>
    /// <summary>
    /// WO-88: what a follow-up sends of the conversation so far, as testdata/ask-followup-cases.json says (shared with the
    /// macOS tests).
    /// </summary>
    [Fact]
    public void EarlierTurnsFollowSharedCases()
    {
        var file = JsonNode.Parse(File.ReadAllText(Path.Combine(TestsFolder(), "..", "..", "..", "testdata", "ask-followup-cases.json")))!;
        Assert.Equal(AskCommand.EarlierAnswerLimit, (int)file["limit"]!);
        var cases = file["cases"]!.AsArray();
        Assert.True(cases.Count >= 5);
        static List<AskTurn> Turns(JsonNode node) =>
            node.AsArray().Select(t => new AskTurn((string)t!["question"]!, (string)t["answer"]!)).ToList();
        foreach (var node in cases)
        {
            var actual = AskCommand.EarlierTurns(Turns(node!["turns"]!));
            Assert.True(Turns(node["expect"]!).SequenceEqual(actual), (string)node["id"]!);
        }
    }

    /// <summary>
    /// WO-96: what becomes of a conversation when a question ends, and whether the card comes back as it was, as
    /// testdata/ask-followup-cases.json's <c>sessionCases</c> say (shared with the macOS tests).
    /// </summary>
    [Fact]
    public void ConversationAfterFollowsSharedCases()
    {
        var file = JsonNode.Parse(File.ReadAllText(Path.Combine(TestsFolder(), "..", "..", "..", "testdata", "ask-followup-cases.json")))!;
        var cases = file["sessionCases"]!.AsArray();
        Assert.True(cases.Count >= 8);
        static AskConversation? Conversation(JsonNode? node) => node is null ? null : new AskConversation(
            (string)node["firstID"]!, (string)node["firstQuestion"]!,
            node["turns"]!.AsArray().Select(t => new AskTurn((string)t!["question"]!, (string)t["answer"]!)).ToList(),
            (int)node["answered"]!);
        var seen = new HashSet<AskConversation.Outcome>();
        foreach (var node in cases)
        {
            var id = (string)node!["id"]!;
            var name = (string)node["outcome"]!;
            var outcome = Enum.Parse<AskConversation.Outcome>(char.ToUpperInvariant(name[0]) + name[1..]);
            seen.Add(outcome);
            (string, string, string)? answered = node["answered"] is { } a
                ? ((string)a["id"]!, (string)a["question"]!, (string)a["answer"]!)
                : null;
            var after = AskConversation.After(outcome, Conversation(node["before"]), answered);
            Assert.True(Equals(Conversation(node["expect"]), after), id);
            Assert.True((bool)node["restoresCard"]! == AskConversation.RestoresCard(outcome), id);
        }
        // Every outcome has a case.
        Assert.Equal(Enum.GetValues<AskConversation.Outcome>().Length, seen.Count);
    }

    /// <summary>
    /// A follow-up's request: the system prompt, each earlier question (in its block, no reminder) and its answer, then the
    /// question as ever. Anything but a question sends no earlier turns, whatever it's given. As macOS.
    /// </summary>
    [Fact]
    public void AFollowUpCarriesTheConversationSoFar()
    {
        var client = new ApiClient(ProviderEndpoint.OpenRouter("k"));
        var options = new PolishOptions("m", Ask: true, Earlier: [new AskTurn("how do I undo the last commit", "git reset --soft HEAD~1")]);
        var messages = client.PolishBody("and how do I undo that", options, includeOptional: false)["messages"]!.AsArray();
        Assert.Equal(["system", "user", "assistant", "user"], messages.Select(m => (string)m!["role"]!).ToList());
        Assert.Equal("<question>\nhow do I undo the last commit\n</question>", (string)messages[1]!["content"]!);
        Assert.Equal("git reset --soft HEAD~1", (string)messages[2]!["content"]!);
        Assert.Equal(Prompts.AskUserMessage("and how do I undo that"), (string)messages[3]!["content"]!);
        var fresh = client.PolishBody("q", options with { Earlier = [] }, includeOptional: false)["messages"]!.AsArray();
        Assert.Equal(2, fresh.Count);
        var cleanUp = client.PolishBody("q", new PolishOptions("m", Earlier: [new AskTurn("q", "a")]), includeOptional: false)["messages"]!.AsArray();
        Assert.Equal(2, cleanUp.Count);
    }

    [Fact]
    public void TheEvaluationSetIsBigEnough()
    {
        var path = Path.Combine(TestsFolder(), "..", "..", "..", "eval", "ask-cases.json");
        var cases = JsonSerializer.Deserialize<List<PolishCase>>(File.ReadAllText(path))!;
        Assert.True(cases.Count >= 30, $"{cases.Count} cases");
        Assert.Equal(cases.Count, cases.Select(c => c.Id).Distinct().Count());
        foreach (var language in new[] { "en", "zh", "de", "fr" })
        {
            Assert.True(cases.Count(c => c.AnswerLanguage == language) >= 5, language);
        }
        Assert.True(cases.Count(c => c.Selection != null) >= 8, "questions about a selection");
        Assert.True(cases.Count(c => c.Earlier is { Count: > 0 }) >= 8, "follow-ups (WO-88)");
        foreach (var c in cases)
        {
            Assert.True(c.TranslateTo == null && c.Context == null, c.Id);
            // A case accepts its own reference answer, when it has one.
            if (c.MustContain is { Count: > 0 } facts) Assert.True(facts.All(f => f.Length > 0), c.Id);
        }
    }
}
