using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

[Collection("MockServer")]
public class VocabularyHintsTests
{

    [Fact]
    public void TokenCapIncludesSeparatorsAndStopsAtTheFirstOverflow()
    {
        var exact = new string('a', 400);
        Assert.Equal(exact, VocabularyHints.Prompt([exact]));
        Assert.Equal("", VocabularyHints.Prompt([exact + "a", "small"]));
        var mixed = new string('中', 98) + "abcd";
        Assert.Equal(mixed + ", xy", VocabularyHints.Prompt([mixed, "xy", "z"])); // 98 + ceil(8/4) = 100
        Assert.Equal(mixed, VocabularyHints.Prompt([mixed, "xyz", "x"])); // separator makes it 101, don't skip ahead
        Assert.Equal("", VocabularyHints.Prompt([new string('中', 101), "x"]));
    }

    private static readonly string[] Vocabulary = ["OpenTypeless", " Kwazara ", "", "opentypeless", "卓维克"];

    private static async Task<JsonObject> Body(string model, IReadOnlyList<string>? vocabulary)
    {
        var client = new ApiClient(ProviderEndpoint.OpenRouter("test"), MockOpenRouter.Client());
        using var request = client.TranscriptionRequest([0], new TranscriptionOptions(model, null, vocabulary));
        return (JsonObject)JsonNode.Parse(await request.Content!.ReadAsStringAsync())!;
    }

    [Fact]
    public void TermsAreTrimmedDedupedAndCapped()
    {
        Assert.Equal(new[] { "OpenTypeless", "Kwazara", "卓维克" }, VocabularyHints.Terms(Vocabulary));
        Assert.Equal(VocabularyHints.MaxTerms, VocabularyHints.Terms(Enumerable.Range(0, 300).Select(i => $"t{i}")).Count);
    }

    [Fact]
    public void PromptStopsAtAWholeTerm()
    {
        var prompt = VocabularyHints.Prompt(Enumerable.Range(0, 200).Select(i => $"term{i}").ToList());
        Assert.True(TokenEstimate.Count(prompt) <= VocabularyHints.MaxPromptTokens);
        Assert.True(prompt.Length > 350); // most of what the old 600-character cap let through, well inside Whisper's window
        Assert.StartsWith("term0, term1, ", prompt);
        Assert.Matches(@"^(term\d+, )*term\d+$", prompt);
    }

    [Fact]
    public void AChinesePromptFitsWhispersWindow()
    {
        // 100 four-character terms: 600 characters were let through by a character cap, far over Whisper's 224 tokens,
        // which would then have dropped the first terms, the ones the user put first.
        var characters = "卓维克斯特尔数据云端智能语音模型";
        var terms = Enumerable.Range(0, 100).Select(i => $"{characters[i % 16]}{characters[i / 16 % 16]}科技").ToList();
        var prompt = VocabularyHints.Prompt(terms);
        Assert.StartsWith("卓卓科技, 维卓科技, ", prompt);
        Assert.True(TokenEstimate.Count(prompt) <= VocabularyHints.MaxPromptTokens);
        // Even at two tokens per Chinese character and per separator, as Whisper's tokenizer often needs, it fits.
        var parts = prompt.Split(", ");
        Assert.True(parts.All(p => p.Length == 4) && parts.Length > 10);
        Assert.True(parts.Length * 4 * 2 + (parts.Length - 1) * 2 <= 224);
    }

    [Fact]
    public async Task MicrosoftGetsAPhraseList()
    {
        var body = await Body("microsoft/mai-transcribe-2", Vocabulary);
        var phrases = body["provider"]!["options"]!["azure"]!["phraseList"]!["phrases"]!.AsArray().Select(n => (string)n!);
        Assert.Equal(new[] { "OpenTypeless", "Kwazara", "卓维克" }, phrases);
    }

    [Theory]
    [InlineData("openai/gpt-4o-transcribe")]
    [InlineData("openai/gpt-4o-mini-transcribe")]
    [InlineData("openai/whisper-1")]
    public async Task OpenAIModelsGetAPrompt(string model)
    {
        var body = await Body(model, Vocabulary);
        Assert.Equal("OpenTypeless, Kwazara, 卓维克", (string)body["provider"]!["options"]!["openai"]!["prompt"]!);
    }

    [Fact]
    public async Task AssemblyAIGetsKeyterms()
    {
        var body = await Body("assemblyai/universal-3-5-pro", Vocabulary);
        Assert.Equal(3, body["provider"]!["options"]!["assemblyai"]!["keyterms_prompt"]!.AsArray().Count);
    }

    [Theory]
    [InlineData("openai/whisper-large-v3")]
    [InlineData("google/gemini-3.5-transcribe")]
    [InlineData("deepgram/nova-3")]
    [InlineData("nvidia/parakeet-tdt-0.6b-v3")]
    public async Task OtherModelsGetNoHints(string model) => Assert.Null((await Body(model, Vocabulary))["provider"]);

    [Fact]
    public async Task EmptyVocabularyGetsNoHints() => Assert.Null((await Body("microsoft/mai-transcribe-2", [" ", ""]))["provider"]);

    [Fact]
    public void DirectOpenAIAndGroqSendAPromptField()
    {
        Assert.Equal("OpenTypeless, Kwazara, 卓维克", VocabularyHints.MultipartPrompt(ProviderId.OpenAI, "gpt-4o-transcribe", Vocabulary));
        Assert.NotNull(VocabularyHints.MultipartPrompt(ProviderId.Groq, "whisper-large-v3-turbo", Vocabulary));
        Assert.Null(VocabularyHints.MultipartPrompt(ProviderId.SiliconFlow, "FunAudioLLM/SenseVoiceSmall", Vocabulary));
        Assert.Null(VocabularyHints.MultipartPrompt(ProviderId.Custom, "whisper", Vocabulary));
        var form = MultipartForm.Transcription([0], new TranscriptionOptions("m"), "OpenTypeless");
        Assert.Contains("name=\"prompt\"\r\n\r\nOpenTypeless\r\n", Encoding.UTF8.GetString(form.Body));
    }

    [Fact]
    public void GptTranscribeTakesItsLanguageAsAList()
    {
        static string Text(string model) =>
            Encoding.UTF8.GetString(MultipartForm.Transcription([0], new TranscriptionOptions(model, "de"), prompt: null).Body);
        Assert.Contains("name=\"languages[]\"\r\n\r\nde\r\n", Text("gpt-transcribe"));
        Assert.DoesNotContain("name=\"language\"", Text("gpt-transcribe"));
        Assert.Contains("name=\"language\"\r\n\r\nde\r\n", Text("gpt-4o-transcribe"));
        Assert.DoesNotContain("languages", Text("gpt-4o-transcribe"));
    }

    [Fact]
    public async Task ARejectedHintIsSentAgainWithoutIt()
    {
        var bodies = new List<string>();
        MockOpenRouter.Delay = null;
        MockOpenRouter.Handler = (_, body) =>
        {
            var text = Encoding.UTF8.GetString(body);
            lock (bodies) bodies.Add(text);
            return text.Contains("\"provider\"")
                ? (400, MockOpenRouter.Utf8("""{"error":{"message":"Provider returned 400"}}"""))
                : (200, MockOpenRouter.Utf8("""{"text":"ok"}"""));
        };
        var client = new ApiClient(ProviderEndpoint.OpenRouter("test"), MockOpenRouter.Client());
        var text = await client.Transcribe([0], new TranscriptionOptions("microsoft/mai-transcribe-2", null, Vocabulary), 10);
        Assert.Equal("ok", text);
        Assert.Equal(2, bodies.Count);
        Assert.DoesNotContain("\"provider\"", bodies[1]);
    }

    [Fact]
    public async Task HintsAModelTurnedDownAreNotSentAgain()
    {
        // How many requests three chunks take, when the refusal says `refusal`.
        static async Task<int> Requests(string refusal, string model, string[] vocabulary)
        {
            var count = 0;
            MockOpenRouter.Delay = null;
            MockOpenRouter.Handler = (_, body) =>
            {
                Interlocked.Increment(ref count);
                return Encoding.UTF8.GetString(body).Contains("\"provider\"")
                    ? (400, MockOpenRouter.Utf8("{\"error\":{\"message\":\"" + refusal + "\"}}"))
                    : (200, MockOpenRouter.Utf8("{\"text\":\"ok\"}"));
            };
            var client = new ApiClient(ProviderEndpoint.OpenRouter("test"), MockOpenRouter.Client());
            for (var i = 0; i < 3; i++) Assert.Equal("ok", await client.Transcribe([0], new TranscriptionOptions(model, null, vocabulary), 10));
            return count;
        }
        Assert.Equal(4, await Requests("Unknown parameter: 'prompt'", "openai/whisper-1", ["Kwazara"]));
        // Another list is tried again, and so is one whose refusal could be about anything.
        Assert.Equal(4, await Requests("Unknown parameter: 'prompt'", "openai/whisper-1", ["Kwazara", "Zorblax"]));
        Assert.Equal(6, await Requests("Invalid request", "openai/gpt-4o-transcribe", ["Kwazara"]));
    }

    [Fact]
    public void RefusalsMatchSharedCases()
    {
        foreach (var item in SharedCases()["refusals"]!.AsArray())
        {
            var provider = Assert.NotNull(ProviderIdExtensions.Parse(item!["provider"]!.GetValue<string>()));
            string model = item["model"]!.GetValue<string>(), message = item["message"]!.GetValue<string>();
            var style = Assert.NotNull(VocabularyHints.StyleFor(provider, model));
            Assert.True(item["named"]!.GetValue<bool>() == VocabularyHints.IsNamed(message, style), $"{model}: {message}");
        }
    }

    /// <summary>testdata/vocabulary-hint-cases.json, shared with the macOS tests so both apps agree.</summary>
    private static JsonObject SharedCases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "vocabulary-hint-cases.json")))!.AsObject();

    [Fact]
    public async Task ARequestWithoutHintsIsNotRepeated()
    {
        var count = 0;
        MockOpenRouter.Delay = null;
        MockOpenRouter.Handler = (_, _) =>
        {
            Interlocked.Increment(ref count);
            return (400, MockOpenRouter.Utf8("""{"error":{"message":"bad"}}"""));
        };
        var client = new ApiClient(ProviderEndpoint.OpenRouter("test"), MockOpenRouter.Client());
        await Assert.ThrowsAsync<ApiException>(() => client.Transcribe([0], new TranscriptionOptions("deepgram/nova-3", null, Vocabulary), 10));
        Assert.Equal(1, count);
    }
}
