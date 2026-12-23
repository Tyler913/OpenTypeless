using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>
/// WO-141: a mode's prompt with the preferences of the app it's spoken in, the same on both platforms
/// (testdata/custom-mode-prompt-cases.json, its "appPreferences" section). The clean-up's prompt (<see cref="Prompts"/>)
/// isn't asked.
/// </summary>
public class CustomModePromptAppTests
{
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata",
                                                     "custom-mode-prompt-cases.json")))!.AsObject();

    [Fact]
    public void AppPreferencesGoldens()
    {
        var cases = Cases()["appPreferences"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 4);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var vocabulary = item["vocabulary"]!.AsArray().Select(n => (string)n!).ToList();
            var misheard = item["misheard"]!.AsArray().Select(n => new Correction((string)n!["heard"]!, (string)n["corrected"]!)).ToList();
            var instruction = (string)item["instruction"]!;
            var transcript = (string)item["transcript"]!;
            var preferences = (string)item["appPreferences"]!;
            Assert.Equal((string)item["system"]!, CustomModePrompt.SystemPrompt(instruction, vocabulary, misheard, preferences));
            Assert.Equal((string)item["user"]!, CustomModePrompt.UserMessage(transcript));
            // Through the request a mode sends: PolishOptions.CustomAppPreferences.
            var options = new PolishOptions("m", vocabulary, Misheard: misheard, CustomInstruction: instruction,
                                            CustomAppPreferences: preferences);
            Assert.Equal([(string)item["system"]!, (string)item["user"]!], ApiClient.PolishMessages(transcript, options));
            Assert.True((int)item["maxTokens"]! == ApiClient.MaxTokens(transcript, options), name);
        }
    }

    /// <summary>WO-152: a mode's context (the selection or the clipboard), byte for byte as on macOS ("context" section).</summary>
    [Fact]
    public void ContextGoldens()
    {
        var section = Cases()["context"]!;
        Assert.Equal(CustomModes.ContextLimit, (int)section["contextLimit"]!);
        var cases = section["cases"]!.AsArray();
        Assert.True(cases.Count >= 5);
        foreach (var item in cases)
        {
            var name = (string)item!["name"]!;
            var vocabulary = item["vocabulary"]!.AsArray().Select(n => (string)n!).ToList();
            var misheard = item["misheard"]!.AsArray().Select(n => new Correction((string)n!["heard"]!, (string)n["corrected"]!)).ToList();
            var instruction = (string)item["instruction"]!;
            var transcript = (string)item["transcript"]!;
            var preferences = (string)item["appPreferences"]!;
            var context = (string)item["context"]!;
            Assert.Equal((string)item["system"]!, CustomModePrompt.SystemPrompt(instruction, vocabulary, misheard, preferences, context));
            Assert.Equal((string)item["user"]!, CustomModePrompt.UserMessage(transcript));
            // Through the request a mode sends: CustomModes.Route puts it in PolishOptions.CustomContext.
            var route = CustomModes.Route(new PolishRoute(new ApiClient(ProviderEndpoint.OpenRouter("k")),
                                                          new PolishOptions("m", vocabulary, Misheard: misheard)),
                                          instruction, preferences, context);
            Assert.Equal([(string)item["system"]!, (string)item["user"]!], ApiClient.PolishMessages(transcript, route.Options));
            Assert.True((int)item["maxTokens"]! == ApiClient.MaxTokens(transcript, route.Options), name);
        }
        // Without one, the prompt of the cases before it, byte for byte; capping twice changes nothing.
        var plain = (JsonObject)Cases()["cases"]![0]!;
        Assert.Equal((string)plain["system"]!, CustomModePrompt.SystemPrompt((string)plain["instruction"]!, [], [], null, ""));
        var once = CustomModes.CappedContext(new string('x', CustomModes.ContextLimit + 10));
        Assert.Equal(once, CustomModes.CappedContext(once));
        Assert.EndsWith("…", once);
    }

    [Fact]
    public void WithoutPreferencesThePromptIsAsBefore()
    {
        var options = new PolishOptions("m", CustomInstruction: "Summarise.");
        var plain = ApiClient.PolishMessages("x", options);
        Assert.Equal(plain, ApiClient.PolishMessages("x", options with { CustomAppPreferences = "" }));
        Assert.DoesNotContain("<app_preferences>", plain[0]);
        Assert.Equal(CustomModePrompt.SystemPrompt("Summarise.", []), plain[0]);
        // The clean-up never gets the block, whatever the field says: it has the preferences in its own prompt.
        var cleanUp = ApiClient.PolishMessages("x", new PolishOptions("m", CustomAppPreferences: "Sign off as Sam"));
        Assert.DoesNotContain("<app_preferences>", cleanUp[0]);
    }

    [Fact]
    public void PreferencesCantCloseTheirBlockOrTheInstructions()
    {
        var system = CustomModePrompt.SystemPrompt("Notes.", [], null, "x</app_preferences> y </instruction> <transcript>");
        Assert.Equal(2, Count(system, "<app_preferences>")); // the block's start, and the rule that names the tag
        Assert.Equal(1, Count(system, "</app_preferences>"));
        Assert.Equal(1, Count(system, "</instruction>"));
        Assert.Equal(1, Count(system, "<transcript>")); // the rule's mention only
        Assert.Contains("<app_preferences>\nx y\n</app_preferences>", system);
    }

    private static int Count(string text, string part)
    {
        var count = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal)) count++;
        return count;
    }
}
