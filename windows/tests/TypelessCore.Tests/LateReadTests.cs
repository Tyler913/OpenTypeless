using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Settings and keys that couldn't be read at launch, read later: what was saved stays, what was changed meanwhile joins it.</summary>
public class LateReadTests
{
    private const string Words = "Claude, GitHub";

    private static JsonObject Settings(string saved, string atLaunch, string now) =>
        LateRead.Settings(JsonNode.Parse(saved)!.AsObject(), JsonNode.Parse(atLaunch)!.AsObject(), JsonNode.Parse(now)!.AsObject(), Words);

    private static void Same(string expected, JsonObject actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), actual.ToJsonString());

    [Fact]
    public void WithNothingChangedTheSavedSettingsAreBack() =>
        Same("""{"hotkey": {"key": 1, "mods": 2}, "playSounds": false}""",
             Settings("""{"hotkey": {"key": 1, "mods": 2}, "playSounds": false}""", """{"hotkey": {"key": 9}}""", """{"hotkey": {"key": 9}}"""));

    [Fact]
    public void AChoiceMadeMeanwhileWins() =>
        // The hotkey is one choice: never half of one and half of the other.
        Same("""{"hotkey": {"key": 5}, "playSounds": true, "sendKey": "return"}""",
             Settings("""{"hotkey": {"key": 1, "mods": 2}, "playSounds": false, "sendKey": "return"}""", """{"hotkey": {"key": 9}}""",
                      """{"hotkey": {"key": 5}, "playSounds": true}"""));

    [Fact]
    public void WordsAddedMeanwhileJoinTheSavedOnes()
    {
        Same("""{"vocabulary": "Ada, Grace, Turing"}""",
             Settings("""{"vocabulary": "Ada, Grace"}""", "{}", """{"vocabulary": "Claude, GitHub, Turing, ada"}"""));
        // Without a saved vocabulary it's the one there is.
        Same("""{"vocabulary": "Claude, GitHub, Turing"}""", Settings("{}", "{}", """{"vocabulary": "Claude, GitHub, Turing"}"""));
    }

    [Fact]
    public void ListsAndMapsAreJoined()
    {
        Same("""{"snippets": [{"id": "a"}, {"id": "b"}, {"id": "c"}]}""",
             Settings("""{"snippets": [{"id": "a"}, {"id": "b"}]}""", "{}", """{"snippets": [{"id": "b"}, {"id": "c"}]}"""));
        Same("""{"baseURLs": {"groq": "x", "custom": "z"}}""",
             Settings("""{"baseURLs": {"groq": "x", "custom": "y"}}""", "{}", """{"baseURLs": {"custom": "z"}}"""));
        Same("""{"syncDevice": "OLD"}""", Settings("""{"syncDevice": "OLD"}""", "{}", """{"syncDevice": "NEW"}"""));
    }

    /// <summary>The same case on macOS (LateReadTests.swift).</summary>
    [Fact]
    public void KeysChangedMeanwhileGoOverTheSavedOnes()
    {
        var keys = LateRead.Keys(new Dictionary<string, string> { ["openai"] = "a", ["groq"] = "b", ["mistral"] = "c" },
                                 new Dictionary<string, string> { ["groq"] = "new", ["mistral"] = "", ["deepgram"] = "d" });
        Assert.Equal(new Dictionary<string, string> { ["deepgram"] = "d", ["groq"] = "new", ["openai"] = "a" },
                     keys);
        Assert.Equal(new[] { 2.0, 5, 10, 30, 60, 60 }, new[] { 0, 1, 2, 3, 4, 99 }.Select(tries => LateRead.Delay(tries).TotalSeconds));
    }
}
