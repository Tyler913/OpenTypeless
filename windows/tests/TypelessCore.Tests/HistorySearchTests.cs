namespace TypelessCore.Tests;

/// <summary>History's search index and its loading order at launch (WO-56). The same cases on macOS (HistorySearchTests.swift).</summary>
public class HistorySearchTests
{
    private static HistorySearchIndex Index(params (string Id, string[] Texts)[] documents) =>
        HistorySearchIndex.Empty.Updated(documents.Select(d => new HistorySearchIndex.Document(d.Id, d.Texts)).ToList());

    [Fact]
    public void FindsTextIgnoringCaseAccentsWidthAndSpacing()
    {
        var index = Index(("a", ["Meet at the Café", "meet at the cafe"]),
                          ("b", ["明天下午三点开会"]),
                          ("c", ["Line one\n\n  line two"]),
                          ("d", ["ＦＵＬＬ width"]));
        Assert.Equal(["a"], index.Matches("CAFE"));
        Assert.Equal(["a"], index.Matches("café"));
        Assert.Equal(["b"], index.Matches("三点"));
        Assert.Equal(["c"], index.Matches("one line"));
        Assert.Equal(["d"], index.Matches("full"));
        Assert.Empty(index.Matches("nothing like it")!);
    }

    [Fact]
    public void ABlankQueryIsNoSearch()
    {
        var index = Index(("a", ["text"]));
        Assert.Null(index.Matches(""));
        Assert.Null(index.Matches("  \n"));
    }

    [Fact]
    public void KeepsTheDocumentsOrderAndCountsEachOnce()
    {
        var index = Index(("new", ["release notes", "release"]), ("mid", ["nothing"]), ("old", ["the release"]));
        Assert.Equal(["new", "old"], index.Matches("release"));
        Assert.Equal(3, index.Count);
    }

    [Fact]
    public void AQueryDoesNotMatchAcrossTwoTextsOrTwoDocuments()
    {
        var index = Index(("a", ["ends with foo", "bar starts"]), ("b", ["baz"]));
        Assert.Empty(index.Matches("foo bar")!);
        Assert.Empty(index.Matches("starts baz")!);
        Assert.Equal(["a"], index.Matches("bar"));
    }

    [Fact]
    public void ARebuildFollowsChangesAndRemovals()
    {
        var index = Index(("a", ["first draft"]), ("b", ["second"]));
        var updated = index.Updated([new("c", ["a third draft"]), new("a", ["first final"])]);
        Assert.Equal(["c"], updated.Matches("draft"));
        Assert.Equal(["c", "a"], updated.Matches("f"));
        Assert.Empty(updated.Matches("second")!);
        // The old index is left as it was.
        Assert.Equal(["a"], index.Matches("first draft"));
    }

    [Fact]
    public void LoadsTheNewestFoldersFirst()
    {
        var (first, rest) = HistoryLoading.Split(["20261201-090000-AAAA", "20261219-101500-BBBB", "20250101-000000-CCCC", "20261219-101459-DDDD"], first: 2);
        Assert.Equal(["20261219-101500-BBBB", "20261219-101459-DDDD"], first);
        Assert.Equal(["20261201-090000-AAAA", "20250101-000000-CCCC"], rest);
        var (all, none) = HistoryLoading.Split(["b", "a"], first: 5);
        Assert.Equal(["b", "a"], all);
        Assert.Empty(none);
    }

    [Fact]
    public void ConcurrentMapKeepsTheOrder()
    {
        var items = Enumerable.Range(0, 1000).Select(i => i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
        var results = HistoryLoading.ConcurrentMap(items, item => item == "7" ? null : "#" + item);
        Assert.Equal(1000, results.Length);
        Assert.Null(results[7]);
        Assert.Equal("#999", results[999]);
        Assert.All(Enumerable.Range(0, 1000).Where(i => i != 7), i => Assert.Equal("#" + i, results[i]));
    }
}
