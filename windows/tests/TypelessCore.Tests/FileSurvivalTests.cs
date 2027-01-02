using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>Files that aren't what they should be, what a file does when it's held up, and the end of a long recording: the shared cases.</summary>
public class FileSurvivalTests
{
    /// <summary>testdata/, shared with the macOS tests so both apps agree.</summary>
    private static JsonArray Cases(string file, string section, [CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", file + ".json")))![section]!.AsArray();

    private static JsonArray FileCases(string section) => Cases("file-transcription-cases", section);

    [Fact]
    public void ALengthIsBelievedOnlyWhenTheFileCanHoldIt()
    {
        foreach (var item in FileCases("believable"))
        {
            var seconds = item!["seconds"]!.ToJsonString() switch
            {
                "\"nan\"" => double.NaN,
                "\"infinity\"" => double.PositiveInfinity,
                _ => (double)item["seconds"]!,
            };
            Assert.True(FileTranscription.BelievableSeconds(seconds, (long)item["bytes"]!).Equals((double)item["expected"]!), item.ToJsonString());
        }
    }

    [Fact]
    public void AFileStopsWhenTheRestWouldFailToo()
    {
        foreach (var item in FileCases("giveUp"))
        {
            var counts = new ChunkCounts((int)item!["answered"]!, (int)item["failed"]!, 0, (int)item["refused"]!, (int)item["streak"]!, (int)item["limited"]!);
            Assert.True(FileTranscription.ShouldGiveUp(counts) == (bool)item["expected"]!, item.ToJsonString());
        }
    }

    [Fact]
    public void SavedTranscriptsAreReusedOnlyForTheSameLanguage()
    {
        foreach (var item in FileCases("reuse"))
        {
            int? layout = (string?)item!["layout"] switch { null => null, "same" => Chunker.Layout, _ => Chunker.Layout - 1 };
            Assert.True(FileTranscription.ReusesTranscripts(layout, (string?)item["saved"], (string)item["language"]!) == (bool)item["expected"]!,
                        item.ToJsonString());
        }
    }

    [Fact]
    public void ARecordingEndsAndWarnsAsTheSharedCasesSay()
    {
        foreach (var item in Cases("recording-limit-cases", "cases"))
        {
            var minutes = (int)item!["minutes"]!;
            Assert.True(RecordingLimit.Seconds(minutes).Equals((double)item["ends"]!), item.ToJsonString());
            Assert.True(RecordingLimit.WarnsAt(minutes).Equals((double?)item["warns"]), item.ToJsonString());
        }
    }
}
