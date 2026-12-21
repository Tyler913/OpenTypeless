using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// What varies a clean-up's prompt (the app's layout, the spoken language's examples, a long dictation's surrounding parts
/// and its layout pass) and the evaluation's checks of how a clean-up reads.
/// </summary>
public class PromptVariantTests
{
    /// <summary>testdata/prompt-variant-cases.json, shared with the macOS tests so both apps agree.</summary>
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "prompt-variant-cases.json")))!.AsObject();

    private static string Root([CallerFilePath] string source = "") => Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..");

    /// <summary>Every fixed piece of the clean-up's prompts, in the order the fixture's hash takes them.</summary>
    internal static string AllPolishPromptText() => string.Join("\n\n", new[]
    {
        Prompts.BasePolishPrompt,
        Prompts.LineBreaksSection,
        Prompts.LayoutSection(TextLayout.Chat)!,
        Prompts.LayoutSection(TextLayout.Structured)!,
        Prompts.LayoutSection(TextLayout.Email)!,
    }.Concat(ExampleLanguage.WithExamples.Select(l => Prompts.LanguageExamples(l)!)).Concat(
    [
        Prompts.RelayoutSystemPrompt(TextLayout.Structured),
        Prompts.RelayoutSystemPrompt(TextLayout.Email),
        Prompts.RelayoutReminder,
        Prompts.SurroundingNote,
        Prompts.PolishReminder,
        Prompts.ContextNote,
        Prompts.StrengthSection(PolishStrength.Light)!,
        Prompts.StrengthSection(PolishStrength.Polished)!,
        Prompts.PolishedReminder,
    ]));

    /// <summary>The macOS app sends the same text: the fixture holds its hash.</summary>
    [Fact]
    public void PromptsAreTheSameOnBothPlatforms()
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AllPolishPromptText()))).ToLowerInvariant();
        Assert.Equal((string)Cases()["polishPromptSHA256"]!, hash);
    }

    /// <summary>A question asked by voice (WO-75) is asked in the same words on both platforms too.</summary>
    [Fact]
    public void AskPromptIsTheSameOnBothPlatforms()
    {
        var text = Prompts.BaseAskPrompt + "\n\n" + Prompts.AskReminder;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
        Assert.Equal((string)Cases()["askPromptSHA256"]!, hash);
    }

    [Fact]
    public void BuiltInLayoutsFollowSharedCases()
    {
        foreach (var node in Cases()["builtInLayouts"]!.AsArray())
        {
            var app = (string?)node!["app"];
            Assert.True(TextLayouts.BuiltIn(app)?.Id() == (string?)node["expected"], node.ToJsonString());
        }
    }

    [Fact]
    public void LayoutResolutionFollowsSharedCases()
    {
        var global = new DictationSettings(true, false, "", "");
        foreach (var node in Cases()["layoutResolution"]!.AsArray())
        {
            var resolved = global.Applying(AppProfile.FromJson(node!["profile"]), (string?)node["app"]);
            Assert.True(resolved.Layout.Id() == (string)node["expected"]!, (string)node["name"]!);
        }
        // Without a profile, only the layout can change.
        Assert.Equal(global with { Layout = TextLayout.Chat }, global.Applying(null, "slack.exe"));
        Assert.Equal(global, global.Applying(null));
    }

    [Fact]
    public void ExampleLanguagesFollowSharedCases()
    {
        foreach (var node in Cases()["exampleLanguages"]!.AsArray())
        {
            var actual = ExampleLanguage.Resolve((string)node!["hint"]!, (string)node["transcript"]!);
            Assert.True(actual == (string?)node["expected"], node.ToJsonString());
        }
    }

    /// <summary>Each language's examples are told apart as that language, and pass the clean-up's guards.</summary>
    [Fact]
    public void LanguageExamplesAreInTheirLanguageAndPass()
    {
        foreach (var language in ExampleLanguage.WithExamples)
        {
            var examples = PolishGuardTests.Examples("## Examples\n" + Prompts.LanguageExamples(language));
            Assert.Equal(2, examples.Count);
            foreach (var (input, output) in examples)
            {
                Assert.True(ExampleLanguage.Detect(input) == language, $"{language}: {input}");
                Assert.True(Prompts.Fallback(input, output, truncated: false) == null, $"{language}: {input}");
                Assert.Empty(PolishChecks.AddedStockPhrases(input, output));
            }
        }
        Assert.Null(Prompts.LanguageExamples("zh"));
        Assert.Null(Prompts.LanguageExamples(null));
    }

    /// <summary>
    /// A strength's section goes after the prompt and the spoken language's examples, before the layout, so every strength
    /// shares the prompt's start; the standard strength is the prompt as it was.
    /// </summary>
    [Fact]
    public void StrengthSectionsGoAfterTheSharedStart()
    {
        Assert.Null(Prompts.StrengthSection(PolishStrength.Standard));
        Assert.Null(Prompts.StrengthSection(PolishStrength.Off));
        var standard = Prompts.PolishSystemPrompt(["Claude"], "Short", layout: TextLayout.Chat, exampleLanguage: "ja");
        Assert.Equal(standard, Prompts.PolishSystemPrompt(["Claude"], "Short", layout: TextLayout.Chat, exampleLanguage: "ja",
                                                          strength: PolishStrength.Standard));
        foreach (var strength in new[] { PolishStrength.Light, PolishStrength.Polished })
        {
            var section = Prompts.StrengthSection(strength)!;
            var prompt = Prompts.PolishSystemPrompt(["Claude"], "Short", layout: TextLayout.Chat, exampleLanguage: "ja", strength: strength);
            Assert.StartsWith(Prompts.BasePolishPrompt + "\n\n" + Prompts.LanguageExamples("ja") + "\n\n" + section + "\n\n"
                              + Prompts.LayoutSection(TextLayout.Chat), prompt);
            Assert.EndsWith("## Additional preferences from the speaker\nShort", prompt);
        }
        // Only a polished clean-up has a reminder of its own: "minimal edits" would take back what its section allows.
        Assert.Equal(Prompts.PolishUserMessage("x"), Prompts.PolishUserMessage("x", strength: PolishStrength.Light));
        Assert.EndsWith(Prompts.PolishedReminder, Prompts.PolishUserMessage("x", strength: PolishStrength.Polished));
        Assert.Equal("Hi.", Prompts.SanitizePolishOutput("Hi.\n" + Prompts.PolishedReminder, Prompts.Reminder(null, PolishStrength.Polished)));
        // A translation has no strength.
        var target = TranslationTarget.From("en")!;
        Assert.Equal(Prompts.Reminder(target), Prompts.Reminder(target, PolishStrength.Polished));
    }

    /// <summary>The request a clean-up at each strength sends.</summary>
    [Fact]
    public void StrengthReachesTheRequest()
    {
        var polished = ApiClient.PolishMessages("so um the build is slow", new PolishOptions("m", Strength: PolishStrength.Polished));
        Assert.Contains(Prompts.PolishedStrengthSection, polished[0]);
        Assert.EndsWith(Prompts.PolishedReminder, polished[1]);
        var light = ApiClient.PolishMessages("so um the build is slow", new PolishOptions("m", Strength: PolishStrength.Light));
        Assert.Contains(Prompts.LightStrengthSection, light[0]);
        Assert.DoesNotContain(Prompts.PolishedStrengthSection, light[0]);
        Assert.EndsWith(Prompts.PolishReminder, light[1]);
        var translation = ApiClient.PolishMessages("x", new PolishOptions("m", Translation: TranslationTarget.From("zh-Hans"),
                                                                          Strength: PolishStrength.Light));
        Assert.DoesNotContain("## Strength", translation[0]);
    }

    /// <summary>Each strength's examples are clean-ups at that strength: the guards let them through, with no stock phrases.</summary>
    [Fact]
    public void StrengthExamplesPass()
    {
        foreach (var strength in new[] { PolishStrength.Light, PolishStrength.Polished })
        {
            var examples = PolishGuardTests.Examples("## Examples\n" + Prompts.StrengthSection(strength));
            Assert.Equal(2, examples.Count);
            foreach (var (input, output) in examples)
            {
                Assert.True(Prompts.Fallback(input, output, truncated: false, strength: strength) == null, input);
                Assert.Empty(PolishChecks.AddedStockPhrases(input, output));
            }
        }
    }

    [Fact]
    public void RelayoutFollowsSharedCases()
    {
        foreach (var node in Cases()["relayout"]!.AsArray())
        {
            var actual = Prompts.OnlyLayoutChanged((string)node!["original"]!, (string)node["output"]!);
            Assert.True(actual == (bool)node["expected"]!, (string)node["name"]!);
        }
    }

    [Fact]
    public void ShapesFollowSharedCases()
    {
        foreach (var node in Cases()["shapes"]!.AsArray())
        {
            var shape = TextShape.Of((string)node!["text"]!);
            Assert.True(shape == new TextShape((int)node["paragraphs"]!, (int)node["listItems"]!), $"{node["text"]}: {shape}");
        }
    }

    [Fact]
    public void ChecksFollowSharedCases()
    {
        foreach (var node in Cases()["checks"]!.AsArray())
        {
            var c = JsonSerializer.Deserialize<PolishCase>(node!["case"]!.ToJsonString())!;
            var failures = c.Failures((string)node["output"]!);
            Assert.True(failures.Count == (int)node["failures"]!, $"{node["name"]}: {string.Join("; ", failures)}");
        }
    }

    /// <summary>
    /// The evaluation sets' cases agree with themselves: the heaviest legitimate clean-up of each (in
    /// testdata/polish-guard-cases.json, which the guards must let through) passes the case's own checks.
    /// </summary>
    [Fact]
    public void EvaluationCasesAcceptTheirHeaviestLegitimateCleanUp()
    {
        var root = Root();
        var guard = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "testdata", "polish-guard-cases.json")))!["cases"]!.AsArray()
            .Where(c => c!["expect"] is null).ToDictionary(c => (string)c!["id"]!, c => (string)c!["output"]!);
        var count = 0;
        foreach (var set in new[] { "polish-cases.json", "polish-holdout.json" })
        {
            foreach (var c in JsonSerializer.Deserialize<List<PolishCase>>(File.ReadAllText(Path.Combine(root, "eval", set)))!)
            {
                Assert.True(guard.TryGetValue(c.Id, out var output), $"{c.Id} has no case in polish-guard-cases.json");
                var failures = c.Failures(output!);
                Assert.True(failures.Count == 0, $"{c.Id}: {string.Join("; ", failures)}");
                Assert.True(TextLayouts.From(c.Layout ?? "natural") != null, $"{c.Id}: unknown layout {c.Layout}");
                // A case for a language with examples of its own ("h-ja-…") gets them by the guess, as most speakers' do.
                var language = ExampleLanguage.WithExamples.FirstOrDefault(l => c.Id.StartsWith($"h-{l}-", StringComparison.Ordinal));
                if (language != null) Assert.True(ExampleLanguage.Resolve(c.Language, c.Input) == language, $"{c.Id}: not told apart as {language}");
                count++;
            }
        }
        Assert.True(count > 80);
    }

    [Fact]
    public void SystemPromptPutsWhatVariesAfterTheSharedStart()
    {
        var plain = Prompts.PolishSystemPrompt([], "");
        Assert.Equal(Prompts.BasePolishPrompt, plain);
        Assert.Equal(plain, Prompts.PolishSystemPrompt([], "", layout: TextLayout.Natural, exampleLanguage: "zh"));
        var full = Prompts.PolishSystemPrompt(["Claude"], "keep it short", dictatedLineBreaks: true, layout: TextLayout.Chat, exampleLanguage: "ja");
        Assert.StartsWith(Prompts.BasePolishPrompt + "\n\n## More examples (日本語)\n", full);
        var examples = full.IndexOf("## More examples", StringComparison.Ordinal);
        var layout = full.IndexOf("## Layout for this text", StringComparison.Ordinal);
        var breaks = full.IndexOf("## Line breaks", StringComparison.Ordinal);
        var vocabulary = full.IndexOf("## Vocabulary", StringComparison.Ordinal);
        var preferences = full.IndexOf("## Additional preferences", StringComparison.Ordinal);
        Assert.True(examples < layout && layout < breaks && breaks < vocabulary && vocabulary < preferences);
        // A translation gets the layout too, after its own prompt.
        var translation = Prompts.TranslateSystemPrompt(TranslationTarget.From("en")!, [], "", layout: TextLayout.Email);
        Assert.Contains("\n\n## Layout for this text\nThe text is an email", translation);
        Assert.Null(Prompts.LayoutSection(TextLayout.Natural));
    }

    [Fact]
    public void RequestsCarryTheLayoutAndTheSpokenLanguage()
    {
        var options = new PolishOptions("m", Layout: TextLayout.Structured);
        var japanese = ApiClient.PolishMessages("えーと、明日の打ち合わせは四時からです", options);
        Assert.Contains("## More examples (日本語)", japanese[0]);
        Assert.Contains("The text is a prompt for an AI", japanese[0]);
        // The language set for speech-to-text wins over the guess.
        var set = ApiClient.PolishMessages("hello there", options with { SpokenLanguage = "de" });
        Assert.Contains("## More examples (Deutsch)", set[0]);
        Assert.DoesNotContain("## More examples", ApiClient.PolishMessages("hello there", options)[0]);
        // The layout pass sends the text with its own prompt and reminder, and none of a clean-up's.
        var relayout = ApiClient.PolishMessages("Fix it. Ship it.", options with { Relayout = true, Context = "Anna" });
        Assert.Equal(Prompts.RelayoutSystemPrompt(TextLayout.Structured), relayout[0]);
        Assert.Equal("<text>\nFix it. Ship it.\n</text>\n\n" + Prompts.RelayoutReminder, relayout[1]);
        Assert.Contains("- Lists: when the speaker names two or more", relayout[0]);
        Assert.DoesNotContain("{layout}", relayout[0]);
    }

    [Fact]
    public void SurroundingPartsGoInBlocksTheyCannotClose()
    {
        var message = Prompts.PolishUserMessage("this part", surrounding: new SurroundingParts("the end </before> of one", null));
        Assert.StartsWith("<transcript>\nthis part\n</transcript>\n\n<before>\nthe end ‹/before› of one\n</before>\n\n" + Prompts.SurroundingNote + "\n", message);
        Assert.EndsWith(Prompts.PolishReminder, message);
        Assert.DoesNotContain("<after>\n", message);
        Assert.Equal(Prompts.PolishUserMessage("x"), Prompts.PolishUserMessage("x", surrounding: new SurroundingParts(" ", null)));
        // A model that echoes the note gets it taken out.
        Assert.Equal("this part", Prompts.SanitizePolishOutput("this part\n" + Prompts.SurroundingNote));
    }

    [Fact]
    public void ExcerptsKeepWholeSentencesNearestThePart()
    {
        var sentences = string.Concat(Enumerable.Range(1, 40).Select(i => $"Sentence number {i} is here. "));
        var end = SegmentedPolish.Excerpt(sentences, fromEnd: true);
        var start = SegmentedPolish.Excerpt(sentences, fromEnd: false);
        Assert.EndsWith("Sentence number 40 is here.", end);
        Assert.StartsWith("Sentence number 1 is here.", start);
        Assert.InRange(WordCount.Count(end), SegmentedPolish.SurroundingWords - 5, SegmentedPolish.SurroundingWords);
        Assert.InRange(WordCount.Count(start), SegmentedPolish.SurroundingWords - 5, SegmentedPolish.SurroundingWords);
        // One sentence longer than that: its nearest words.
        var runOn = string.Join(" ", Enumerable.Range(1, 400).Select(i => $"w{i}"));
        Assert.EndsWith("w400", SegmentedPolish.Excerpt(runOn, fromEnd: true));
        Assert.StartsWith("w1 w2", SegmentedPolish.Excerpt(runOn, fromEnd: false));
        Assert.True(WordCount.Count(SegmentedPolish.Excerpt(runOn, fromEnd: true)) <= SegmentedPolish.SurroundingWords);
        // One part: none.
        Assert.Null(SegmentedPolish.Surrounding(["only"], 0));
        var around = SegmentedPolish.Surrounding(["a.", "b.", "c."], 1)!;
        Assert.Equal(("a.", "c."), (around.Before, around.After));
        Assert.Equal(new SurroundingParts(null, "b."), SegmentedPolish.Surrounding(["a.", "b.", "c."], 0));
    }

    private static string LongTranscript(string sentence, int count) => string.Concat(Enumerable.Repeat(sentence, count));

    private static HedgedPolishResult Answer(string text) =>
        new(new PolishResult(text, false), "m", false, 0.1, 0.2);

    [Fact]
    public async Task PartsGetTheirNeighboursAndCopyingFromThemIsCaught()
    {
        var transcript = LongTranscript("我们把登录模块重写了一遍，然后测试也补上了。", 40);
        var seen = new System.Collections.Concurrent.ConcurrentBag<SurroundingParts?>();
        var outcome = await SegmentedPolish.RunParts(transcript, (part, surrounding, _, _) =>
        {
            seen.Add(surrounding);
            return Task.FromResult(Answer(part));
        }, sendsSurrounding: true);
        Assert.True(outcome.Parts.Count > 1);
        // Each part with its neighbours; the ones on their own, sent a moment later, weren't needed. As macOS.
        Assert.All(seen, s => Assert.NotNull(s));
        Assert.Single(seen, s => s!.Before is null);
        Assert.Single(seen, s => s!.After is null);
        Assert.Empty(outcome.Fallbacks);
        // An answer that took a sentence over from the part after it is set aside (and billed), and the part is asked
        // again on its own: it is still cleaned up. As macOS.
        static HedgedPolishResult Copying(string part, SurroundingParts? surrounding) =>
            Answer(part + (surrounding?.After is { } after ? "另外，" + after[..12] + "部署脚本也改好了" : ""));
        var asked = new System.Collections.Concurrent.ConcurrentBag<SurroundingParts?>();
        var copied = await SegmentedPolish.RunParts(transcript, (part, surrounding, _, _) =>
        {
            asked.Add(surrounding);
            return Task.FromResult(Copying(part, surrounding));
        }, sendsSurrounding: true);
        Assert.Empty(copied.Fallbacks);
        Assert.Equal(outcome.Text, copied.Text);
        var retried = copied.Parts.Count(p => p.Rejected != null);
        Assert.Equal(copied.Parts.Count - 1, retried); // the last has no part after it
        Assert.Equal(retried, asked.Count(s => s is null));
        Assert.Equal(copied.Parts.Count + retried, copied.Answers.Count);
        // Asked again, it failed: the part goes in as spoken, as before.
        var failed = await SegmentedPolish.RunParts(transcript, (part, surrounding, _, _) =>
            surrounding is null ? throw ApiException.BadResponse("down") : Task.FromResult(Copying(part, surrounding)),
            sendsSurrounding: true);
        Assert.Equal(failed.Parts.Count - 1, failed.Fallbacks.Count);
        Assert.All(failed.Fallbacks, p => Assert.Equal(PolishFallback.Copied, p.Fallback));
        // Without them, the same as before.
        var alone = await SegmentedPolish.RunParts(transcript, (part, surrounding, _, _) =>
        {
            Assert.Null(surrounding);
            return Task.FromResult(Answer(part));
        });
        Assert.Equal(outcome.Text, alone.Text);
        // The first one failed outright: the part on its own goes in, cleaned up.
        var down = await SegmentedPolish.RunParts(transcript, (part, surrounding, _, _) =>
            surrounding is null ? Task.FromResult(Answer(part)) : throw ApiException.BadResponse("down"),
            sendsSurrounding: true);
        Assert.Empty(down.Fallbacks);
        Assert.Equal(outcome.Text, down.Text);
    }

    /// <summary>
    /// A part whose answer leaned on its neighbours waits for one request, not two: the one on its own was sent with it.
    /// And once the first answer is used, the one on its own isn't waited for.
    /// </summary>
    [Fact]
    public async Task APartAskedAgainWaitsForOneRequestNotTwo()
    {
        var transcript = LongTranscript("我们把登录模块重写了一遍，然后测试也补上了。", 40);
        // When each request went out, by part and by whether it carried the parts around it. Timed at the requests, not
        // over the whole run, which also holds the guards' own work. As macOS.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var started = new System.Collections.Concurrent.ConcurrentBag<(string Part, bool Alone, double At)>();
        var copying = await SegmentedPolish.RunParts(transcript, async (part, surrounding, _, token) =>
        {
            started.Add((part, surrounding is null, clock.Elapsed.TotalSeconds));
            await Task.Delay(1000, token);
            return Answer(part + (surrounding?.After is { } after ? "另外，" + after[..12] + "部署脚本也改好了" : ""));
        }, sendsSurrounding: true);
        Assert.Empty(copying.Fallbacks);
        var retried = copying.Parts.Where(p => p.Rejected != null).Select(p => p.Transcript).ToList();
        Assert.Equal(copying.Parts.Count - 1, retried.Count);
        foreach (var part in retried)
        {
            // Sent with the first, not after its second: one after the other, it would start 1 s or more later.
            var gap = started.Single(s => s.Part == part && s.Alone).At - started.Single(s => s.Part == part && !s.Alone).At;
            Assert.True(gap < 0.6, $"{gap}s");
        }
        var finished = new System.Collections.Concurrent.ConcurrentBag<bool>();
        var used = await SegmentedPolish.RunParts(transcript, async (part, surrounding, _, token) =>
        {
            await Task.Delay(surrounding is null ? 10_000 : 200, token);
            finished.Add(surrounding is null);
            return Answer(part);
        }, sendsSurrounding: true);
        Assert.Empty(used.Fallbacks);
        Assert.DoesNotContain(true, finished); // cancelled, and not waited for
        Assert.True(used.TotalSeconds < 9, $"{used.TotalSeconds}s");
    }

    [Fact]
    public async Task RelaidTextIsUsedOnlyWhenItChangedNothingButTheLayout()
    {
        var parts = new SegmentedPolishResult("Fix the login. Add payments. Ship on Friday.",
            [new SegmentedPolishResult.Part("x", Answer("Fix the login. Add payments."), null, null),
             new SegmentedPolishResult.Part("y", Answer("Ship on Friday."), null, null)], 0.1, 0.2);
        var route = new PolishRoute(new ApiClient(ProviderEndpoint.OpenRouter("k"), new HttpClient(new Fixed("- Fix the login.\n- Add payments.\n\nShip on Friday."))),
                                    new PolishOptions("m", Layout: TextLayout.Structured));
        var relaid = await SegmentedPolish.Relaid(parts, route, CancellationToken.None);
        Assert.True(relaid.Relaid);
        Assert.Equal("- Fix the login.\n- Add payments.\n\nShip on Friday.", relaid.Text);
        Assert.Equal(3, relaid.Answers.Count);
        // Reworded: the parts as joined, the answer still priced.
        var reworded = route with { Client = new ApiClient(ProviderEndpoint.OpenRouter("k"), new HttpClient(new Fixed("- Fix login.\n- Add payments.\n\nShip Friday."))) };
        var kept = await SegmentedPolish.Relaid(parts, reworded, CancellationToken.None);
        Assert.False(kept.Relaid);
        Assert.Equal(parts.Text, kept.Text);
        Assert.Equal(3, kept.Answers.Count);
        // No answer at all: as joined.
        var failing = route with { Client = new ApiClient(ProviderEndpoint.OpenRouter("k"), new HttpClient(new Fixed(null))) };
        var failed = await SegmentedPolish.Relaid(parts, failing, CancellationToken.None);
        Assert.Equal(parts.Text, failed.Text);
        Assert.Null(failed.Relayout);
    }

    /// <summary>Answers every request with one streamed text, or with a server error for none.</summary>
    private sealed class Fixed(string? text) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (text is null) return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.BadRequest) { Content = new StringContent("{\"error\":{\"message\":\"bad\"}}") });
            var chunk = new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["content"] = text }, ["finish_reason"] = "stop" }) };
            var body = "data: " + chunk.ToJsonString() + "\n\ndata: [DONE]\n\n";
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "text/event-stream") });
        }
    }
}
