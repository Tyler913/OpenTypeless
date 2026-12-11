using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace TypelessCore.Tests;

/// <summary>The About section's links: the same pages on both platforms.</summary>
public class ProjectLinksTests
{
    /// <summary>testdata/project-links.json, shared with the macOS tests.</summary>
    private static JsonNode Expected([CallerFilePath] string source = "") =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "..", "testdata", "project-links.json")))!;

    [Fact]
    public void LinksAreTheSharedOnes()
    {
        var expected = Expected();
        Assert.Equal((string)expected["repository"]!, ProjectLinks.Repository.AbsoluteUri);
        Assert.Equal((string)expected["releases"]!, ProjectLinks.Releases.AbsoluteUri);
        Assert.Equal((string)expected["newIssue"]!, ProjectLinks.NewIssue.AbsoluteUri);
    }

    [Fact]
    public void LinksAreOnTheRepository()
    {
        foreach (var link in new[] { ProjectLinks.Releases, ProjectLinks.NewIssue })
        {
            Assert.StartsWith(ProjectLinks.Repository.AbsoluteUri + "/", link.AbsoluteUri);
            Assert.Equal("https", link.Scheme);
        }
    }
}
