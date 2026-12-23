using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Other audio while recording (WO-61): the choice read from the old mute switch, and what each platform does.</summary>
public class OtherAudioTests
{
    /// <summary>testdata/other-audio-cases.json, shared with the macOS tests so both apps read the settings the same way.</summary>
    private static JsonObject Cases([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "other-audio-cases.json")))!.AsObject();

    private static OtherAudio Choice(JsonNode? node) => OtherAudios.From((string?)node) ?? throw new ArgumentException($"unknown choice {node}");

    [Fact]
    public void ItsLineSaysOnlyWhatTheChoiceDoes()
    {
        // WO-184: nothing for the choices whose name says it all.
        Assert.Null(OtherAudio.KeepPlaying.Line());
        Assert.Null(OtherAudio.Mute.Line());
        Assert.Contains("30", OtherAudio.Lower.Line());
        Assert.NotNull(OtherAudio.Pause.Line());
        Assert.NotEqual(OtherAudio.Lower.Line(), OtherAudio.Pause.Line());
    }

    [Fact]
    public void StoredMatchesSharedCases()
    {
        foreach (var node in Cases()["stored"]!.AsArray())
        {
            var description = node!.ToJsonString();
            var choice = OtherAudios.Stored((bool)node["muteSwitch"]!, (string?)node["choice"]);
            Assert.True(choice == Choice(node["expected"]), description);
            Assert.True(choice.MuteSwitch() == (bool)node["writesSwitch"]!, description);
        }
    }

    [Fact]
    public void OldMuteSwitchBecomesMute()
    {
        Assert.Equal(OtherAudio.Mute, OtherAudios.Stored(true, null));
        Assert.Equal(OtherAudio.KeepPlaying, OtherAudios.Stored(false, null));
    }

    [Fact]
    public void EveryChoiceRoundTrips()
    {
        foreach (var choice in OtherAudios.Choices(canPause: true))
        {
            Assert.Equal(choice, OtherAudios.From(choice.Id()));
            // Saved as the app saves it: the switch and the choice next to it.
            Assert.Equal(choice, OtherAudios.Stored(choice.MuteSwitch(), choice.Id()));
        }
    }

    [Fact]
    public void AvailableMatchesSharedCases()
    {
        foreach (var node in Cases()["available"]!.AsArray())
            Assert.True(Choice(node!["choice"]).Available((bool)node["canPause"]!) == Choice(node["expected"]), node.ToJsonString());
    }

    [Fact]
    public void ChoicesMatchSharedCases()
    {
        foreach (var node in Cases()["choices"]!.AsArray())
        {
            var expected = node!["expected"]!.AsArray().Select(id => (string)id!).ToArray();
            Assert.Equal(expected, OtherAudios.Choices((bool)node["canPause"]!).Select(choice => choice.Id()).ToArray());
        }
    }

    [Fact]
    public void LoweringMatchesSharedCases()
    {
        foreach (var node in Cases()["lowered"]!.AsArray())
            Assert.True(Math.Abs(OtherAudios.Lowered((float)(double)node!["volume"]!) - (double)node["expected"]!) < 1e-6, node.ToJsonString());
        foreach (var node in Cases()["stillLowered"]!.AsArray())
            Assert.True(OtherAudios.IsStillLowered((float)(double)node!["current"]!, (float)(double)node["lowered"]!) == (bool)node["expected"]!,
                        node.ToJsonString());
    }
}
