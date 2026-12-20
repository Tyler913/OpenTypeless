namespace TypelessCore.Tests;

public class ProviderRemovalsTests
{
    /// <summary>A credential store that only remembers, behind the interface the app's settings implement. Fake keys.</summary>
    private sealed class FakeCredentials(Dictionary<string, string> keys) : IProviderForgetter
    {
        public Dictionary<string, string> Keys { get; } = keys;
        public void Forget(string provider) => Keys.Remove(provider);
    }

    private static readonly DateTimeOffset Start = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ARemovedProvidersKeyStaysUntilTheUndoRunsOut()
    {
        var store = new FakeCredentials(new() { ["openrouter"] = "test-key-not-real-0000", ["groq"] = "test-key-not-real-1111" });
        var removals = new PendingRemovals();
        removals.Add("openrouter", Start);
        Assert.True(removals.Contains("openrouter"));
        Assert.True(store.Keys.ContainsKey("openrouter"));
        // Still there a moment before the ten seconds are up.
        Assert.Empty(removals.Expire(Start.AddSeconds(9.9), store));
        Assert.True(store.Keys.ContainsKey("openrouter"));
        // Gone once they are, and only that one.
        Assert.Equal(["openrouter"], removals.Expire(Start + PendingRemovals.UndoWindow, store));
        Assert.False(store.Keys.ContainsKey("openrouter"));
        Assert.True(store.Keys.ContainsKey("groq"));
        Assert.True(removals.IsEmpty);
    }

    [Fact]
    public void UndoKeepsTheKey()
    {
        var store = new FakeCredentials(new() { ["groq"] = "test-key-not-real-1111" });
        var removals = new PendingRemovals();
        removals.Add("groq", Start);
        Assert.True(removals.Undo("groq"));
        Assert.Empty(removals.Expire(Start.AddMinutes(1), store));
        Assert.True(store.Keys.ContainsKey("groq"));
        Assert.False(removals.Undo("groq"));
    }

    [Fact]
    public void QuittingForgetsEveryPendingRemoval()
    {
        var store = new FakeCredentials(new() { ["groq"] = "a", ["openai"] = "b", ["deepseek"] = "c" });
        var removals = new PendingRemovals();
        removals.Add("groq", Start);
        removals.Add("openai", Start.AddSeconds(5));
        Assert.Equal(["groq", "openai"], removals.ExpireAll(store));
        Assert.Equal(new Dictionary<string, string> { ["deepseek"] = "c" }, store.Keys);
    }

    [Fact]
    public void RemovingAgainKeepsTheFirstDeadline()
    {
        var removals = new PendingRemovals();
        removals.Add("groq", Start);
        removals.Add("groq", Start.AddSeconds(8));
        Assert.Equal(Start + PendingRemovals.UndoWindow, removals.NextDeadline);
    }

    [Fact]
    public void UndoKeyBringsBackTheNewestFirst()
    {
        var removals = new PendingRemovals();
        Assert.Null(removals.Newest);
        removals.Add("groq", Start);
        removals.Add("openai", Start.AddSeconds(2));
        Assert.Equal("openai", removals.Newest);
        Assert.True(removals.Undo("openai"));
        Assert.Equal("groq", removals.Newest);
        // Removed at the same moment: by name, so both platforms agree.
        removals.Add("deepseek", Start);
        Assert.Equal("groq", removals.Newest);
    }

    [Fact]
    public void ASavedKeyShowsOnlyItsLastFour()
    {
        Assert.Null(KeyMask.Masked(""));
        Assert.Null(KeyMask.Masked("   "));
        Assert.Equal("••••", KeyMask.Masked("short"));
        Assert.Equal("•••• 3f9a", KeyMask.Masked("test-key-not-real-3f9a"));
        Assert.Equal("•••• 3f9a", KeyMask.Masked("  test-key-not-real-3f9a\n"));
    }

    [Fact]
    public void AnEmptyKeyFieldNeverShowsKeyLikeText()
    {
        foreach (var id in ProviderIdExtensions.All)
        {
            var prompt = id.KeyPlaceholder();
            Assert.False(prompt.Contains('…') || prompt.StartsWith("sk", StringComparison.Ordinal) || prompt.Contains('_'), $"{id}: {prompt}");
        }
    }
}
