using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-213: a clean-up's extra line and quotation marks don't land in the text (testdata/cleanup-answer-cases.json).</summary>
public class CleanupAnswerTests
{
    private static List<JsonNode> Cases(string kind, [CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "cleanup-answer-cases.json")))![kind]!
            .AsArray().Select(item => item!).ToList();

    private static string Text(JsonNode node, string key) => (string)node[key]!;

    [Fact]
    public void WhatOnlyHandsTheTextOverComesOff()
    {
        var wrong = new List<string>();
        foreach (var item in Cases("off"))
        {
            var text = CleanupAnswer.Tidied(Text(item, "answer"), Text(item, "said"));
            if (text != Text(item, "text")) wrong.Add($"{Text(item, "name")}: {text}");
            // Taking it off again changes nothing.
            if (CleanupAnswer.Tidied(text, Text(item, "said")) != text) wrong.Add($"{Text(item, "name")}: twice");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void WhatMayHaveBeenSaidStays()
    {
        var wrong = new List<string>();
        foreach (var item in Cases("stays"))
        {
            var text = CleanupAnswer.Tidied(Text(item, "answer"), Text(item, "said"));
            if (text != Text(item, "answer")) wrong.Add($"{Text(item, "name")}: {text}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.True(Cases("stays").Count + Cases("off").Count >= 40 && Cases("stays").Count >= 20);
    }

    /// <summary>Any answer of the cases to a speaker who said that very answer goes in whole: no line and no mark is lost.</summary>
    [Fact]
    public void AnAnswerThatWasSaidWordForWordStaysWhole()
    {
        foreach (var item in Cases("off").Concat(Cases("stays")))
        {
            var answer = Text(item, "answer");
            Assert.Equal(answer, CleanupAnswer.Tidied(answer, answer));
        }
    }

    /// <summary>A provider that hands every part back as it came, with a line before it.</summary>
    private sealed class Handing(string line) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var user = (string)JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!["messages"]![1]!["content"]!;
            var start = user.IndexOf("<transcript>\n", StringComparison.Ordinal) + "<transcript>\n".Length;
            var part = user[start..user.IndexOf("\n</transcript>", StringComparison.Ordinal)];
            var chunk = new JsonObject
            {
                ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["content"] = line + part }, ["finish_reason"] = "stop" }),
            };
            var sse = $"data: {chunk.ToJsonString()}\n\ndata: [DONE]\n\n";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(sse)), RequestMessage = request };
        }
    }

    private static PolishRoute Route(string line, PolishOptions options) =>
        new(new ApiClient(ProviderEndpoint.OpenRouter("fake"), new HttpClient(new Handing(line)) { Timeout = Timeout.InfiniteTimeSpan }), options);

    [Fact]
    public async Task EveryPartOfALongDictationComesWithoutItsExtraLine()
    {
        var transcript = string.Concat(Enumerable.Range(1, 60).Select(i => $"第{i}件事我们周五再看一下进度。"));
        var result = await SegmentedPolish.Run(transcript, Route("Here is the cleaned text:\n\n", new PolishOptions("m")), null);
        Assert.True(result.Parts.Count > 1);
        Assert.Empty(result.Fallbacks);
        Assert.Equal(transcript, result.Text);
    }

    /// <summary>Only a clean-up's: what an edit, a translation or a mode answers has rules of its own.</summary>
    [Fact]
    public async Task AModesAnswerAndATranslationAreLeftAlone()
    {
        const string line = "Here is the text:\n";
        var mode = await Route(line, new PolishOptions("m", CustomInstruction: "Rewrite it.")).Client.Polish("hello", new PolishOptions("m", CustomInstruction: "Rewrite it."));
        Assert.StartsWith(line, mode.Text);
        var options = new PolishOptions("m", Translation: TranslationTarget.From("en"));
        Assert.StartsWith(line, (await Route(line, options).Client.Polish("hello", options)).Text);
    }
}
