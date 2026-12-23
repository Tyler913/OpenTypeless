using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>WO-210: when Home offers "Teach a mode", the same on both platforms (testdata/teach-mode-cases.json).</summary>
public class TeachModeTests
{
    [Fact]
    public void OffersFollowSharedCases() => Follow();

    private static void Follow([CallerFilePath] string source = "")
    {
        var path = Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "teach-mode-cases.json");
        var cases = JsonNode.Parse(File.ReadAllText(path))!["offers"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var offered = TeachMode.IsOffered((int)item!["dictations"]!, (int)item["modes"]!, (bool)item["settled"]!, (bool)item["notice"]!);
            Assert.True((bool)item["expected"]! == offered, (string)item["name"]!);
        }
    }
}
