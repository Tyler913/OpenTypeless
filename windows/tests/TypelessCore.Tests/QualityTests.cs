using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// WO-206: quality as a number that needs no key. testdata/quality/&lt;language&gt;.json holds made-up recordings: what the speech
/// model answered part by part, what the clean-up or a mode answered as it streams, and what should reach the text. They go
/// through the app's own steps, as a dictation does, and each language gets a score: how many come out exactly right, and how
/// many edits a thousand characters the texts are off. The macOS app's tests run the same files (<c>QualityTests</c>), and both
/// have to come to testdata/quality/baseline.json. After a change for the better, write it again with
/// <c>QUALITY_RENEW=1 dotnet test windows/tests/TypelessCore.Tests --filter QualityTests</c>.
/// </summary>
public class QualityTests : EnglishUi
{
    private static readonly string[] Languages = ["en", "zh", "ja", "ko", "es", "pt", "ru", "fr", "de"];

    private static string Folder([CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "quality");

    private sealed record Mode(string Instruction, List<string> Answer);

    /// <param name="Cut">The clean-up's answer was cut off by its limit.</param>
    /// <param name="Before">The text around the cursor; without it nothing is fitted to it.</param>
    /// <param name="Common">The words a dictionary knows, for that.</param>
    /// <param name="Text">What should reach the text.</param>
    /// <param name="Fault">What the notice should say of a mode's answer.</param>
    private sealed record Recording(string Name, List<string> Parts, string Text, List<string>? Cleanup = null, bool Cut = false, Mode? Mode = null,
                                    List<string>? Vocabulary = null, List<string>? Starred = null, Dictionary<string, string>? Snippets = null,
                                    string? Before = null, string? After = null, List<string>? Common = null, string? Fault = null);

    private sealed record Recordings(List<Recording> List)
    {
        internal static List<Recording> Of(string language) =>
            JsonNode.Parse(File.ReadAllText(Path.Combine(Folder(), language + ".json")))!["recordings"]
                .Deserialize<List<Recording>>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    /// <summary>A provider that streams the pieces it was given, an event each.</summary>
    private sealed class Streamed(List<string> pieces, bool cut) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var events = new StringBuilder();
            foreach (var piece in pieces) events.Append("data: {\"choices\":[{\"delta\":{\"content\":" + JsonSerializer.Serialize(piece) + "}}]}\n\n");
            events.Append("data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"" + (cut ? "length" : "stop") + "\"}]}\n\ndata: [DONE]\n\n");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Encoding.UTF8.GetBytes(events.ToString())), RequestMessage = request,
            });
        }

        internal static PolishRoute Route(List<string> pieces, bool cut, PolishOptions options) =>
            new(new ApiClient(ProviderEndpoint.OpenRouter("fake"),
                              new HttpClient(new Streamed(pieces, cut)) { Timeout = Timeout.InfiniteTimeSpan }), options);
    }

    /// <summary>The steps between the speech model and the text, in the order <c>SessionController.PolishAndDeliver</c> has them.</summary>
    private static async Task<(string Text, ModeFault? Fault)> Steps(Recording recording)
    {
        var vocabulary = recording.Vocabulary ?? [];
        var layout = SpokenLayout.Layout(TranscriptJoiner.Join(recording.Parts), true);
        var terms = vocabulary.Select(entry => VocabularyEntry.Parse(entry).Term).ToList();
        var text = layout.Body;
        ModeFault? fault = null;
        if (recording.Mode is { } mode)
        {
            var route = Streamed.Route(mode.Answer, false, new PolishOptions("fake", terms, CustomInstruction: mode.Instruction));
            var result = await CustomModes.Run(layout.Body, route, null, starred: recording.Starred);
            if (result.Fallbacks.Count == 0) (text, fault) = (result.Text, result.Fault);
        }
        else if (recording.Cleanup is { } cleanup)
        {
            var route = Streamed.Route(cleanup, recording.Cut, new PolishOptions("fake", terms, DictatedLineBreaks: layout.DictatedBreaks));
            var result = await SegmentedPolish.Run(layout.Body, route, null);
            if (result.Fallbacks.Count < result.Parts.Count) text = result.Text;
        }
        text = VocabularyEntry.Replace(text, VocabularyEntry.Pairs(vocabulary)).Text;
        var snippets = (recording.Snippets ?? []).Select(pair => new Snippet { Trigger = pair.Key, Expansion = pair.Value }).ToList();
        text = layout.Around(SnippetExpander.Expand(text, snippets));
        text = InsertionJoiner.Fit(text, recording.Before, recording.After, terms, (recording.Common ?? []).Contains).Text;
        return (text, fault);
    }

    /// <summary>How many characters have to be changed, added or taken out to make one text the other.</summary>
    private static int Edits(string from, string to)
    {
        Rune[] x = [.. from.EnumerateRunes()], y = [.. to.EnumerateRunes()];
        var row = Enumerable.Range(0, y.Length + 1).ToArray();
        for (var i = 1; i <= x.Length; i++)
        {
            var diagonal = row[0];
            row[0] = i;
            for (var j = 1; j <= y.Length; j++)
            {
                var above = row[j];
                row[j] = Math.Min(Math.Min(above, row[j - 1]) + 1, diagonal + (x[i - 1] == y[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }
        return row[^1];
    }

    private sealed class Score
    {
        internal int Right, Of, Edits, Length;

        internal void Add(Score other)
        {
            Right += other.Right;
            Of += other.Of;
            Edits += other.Edits;
            Length += other.Length;
        }

        /// <summary>Edits a thousand characters of the texts there should be.</summary>
        internal int Distance => Length == 0 ? 0 : Edits * 1000 / Length;
        internal JsonObject Json => new() { ["right"] = Right, ["of"] = Of, ["distance"] = Distance };
        internal string Row(string name) => $"| {name} | {Right} of {Of} | {Distance} |\n";
    }

    [Fact]
    public async Task ItIsWhatTheBaselineSays()
    {
        var all = new Score();
        var languages = new JsonObject();
        var wrong = new JsonArray();
        var details = new StringBuilder();
        var table = new StringBuilder("### Quality of the made-up recordings\n\n| | Exactly right | Edits a thousand characters |\n|---|---|---|\n");
        foreach (var language in Languages)
        {
            var score = new Score();
            foreach (var recording in Recordings.Of(language))
            {
                var (text, fault) = await Steps(recording);
                var isRight = text == recording.Text && fault?.RawValue() == recording.Fault;
                score.Add(new Score { Right = isRight ? 1 : 0, Of = 1, Edits = Edits(text, recording.Text), Length = recording.Text.EnumerateRunes().Count() });
                if (isRight) continue;
                wrong.Add($"{language}: {recording.Name}");
                details.Append(CultureInfo.InvariantCulture, $"{language}: {recording.Name}: got {JsonSerializer.Serialize(text)} ({fault?.RawValue() ?? "no fault"})\n");
            }
            languages[language] = score.Json;
            table.Append(score.Row(language));
            all.Add(score);
        }
        table.Append(all.Row("**all**"));
        var found = new JsonObject { ["all"] = all.Json, ["languages"] = languages, ["wrong"] = wrong };
        var options = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        var written = found.ToJsonString(options).Replace("\r\n", "\n") + "\n";
        var path = Path.Combine(Folder(), "baseline.json");
        if (Environment.GetEnvironmentVariable("QUALITY_RENEW") == "1") await File.WriteAllTextAsync(path, written);
        if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary) await File.AppendAllTextAsync(summary, table + "\n");
        var baseline = JsonNode.Parse(await File.ReadAllTextAsync(path));
        Assert.True(JsonNode.DeepEquals(baseline, found),
                    $"The quality changed. When it's for the better, renew testdata/quality/baseline.json (see QualityTests).\n{table}\n{details}");
    }
}
