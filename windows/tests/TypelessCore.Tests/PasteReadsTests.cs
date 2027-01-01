namespace TypelessCore.Tests;

/// <summary>Whether Ctrl+V landed, told from who read the clipboard and when (4.9.1).</summary>
public class PasteReadsTests
{
    private const uint Target = 10, Monitor = 20;

    /// <summary>A read, as TextInserter handles one; returns whether it got the text.</summary>
    private static bool Read(PasteReads reads, ClipboardReader reader, uint process)
    {
        if (!reads.Serves(reader, process)) return false;
        reads.Served(reader, process);
        return true;
    }

    [Fact]
    public void AReadAfterCtrlVIsThePaste()
    {
        var reads = new PasteReads { Armed = true };
        Assert.True(Read(reads, ClipboardReader.Target, Target));
        Assert.True(reads.Landed);
        Assert.False(reads.Unseen);
        Assert.False(reads.TurnedAway);
    }

    [Fact]
    public void NoReadMeansNothingLanded()
    {
        var reads = new PasteReads { Armed = true };
        Assert.False(reads.Landed);
        Assert.False(reads.Unseen);
    }

    /// <summary>The bug: a monitor's read used to be served, and the paste after it went by unseen.</summary>
    [Fact]
    public void AMonitorIsTurnedAwaySoThePasteIsStillSeen()
    {
        var reads = new PasteReads();
        Assert.False(Read(reads, ClipboardReader.Other, Monitor));
        Assert.False(Read(reads, ClipboardReader.Other, Monitor)); // tries again
        Assert.True(reads.TurnedAway);
        Assert.False(reads.Unseen);
        reads.Armed = true;
        Assert.False(reads.Landed); // and nothing pasted is still told as such
        Assert.True(Read(reads, ClipboardReader.Target, Target));
        Assert.True(reads.Landed);
    }

    /// <summary>It gets the text then (it may be the app's own helper), but that isn't the paste.</summary>
    [Fact]
    public void AMonitorTryingAgainAfterCtrlVIsntThePaste()
    {
        var reads = new PasteReads();
        Read(reads, ClipboardReader.Other, Monitor);
        reads.Armed = true;
        Assert.True(Read(reads, ClipboardReader.Other, Monitor));
        Assert.False(reads.Landed);
        Assert.True(reads.Unseen);
    }

    /// <summary>A web view's own process, say, that never read before Ctrl+V.</summary>
    [Fact]
    public void AnotherProgramFirstSeenAfterCtrlVIsThePaste()
    {
        var reads = new PasteReads { Armed = true };
        Assert.True(Read(reads, ClipboardReader.Other, 30));
        Assert.True(reads.Landed);
    }

    [Theory]
    [InlineData(ClipboardReader.Target, Target)]
    [InlineData(ClipboardReader.Unknown, 0u)]
    public void AnEarlyReadThatMayBeTheAppsOwnIsServedAndHidesThePaste(ClipboardReader reader, uint process)
    {
        var reads = new PasteReads();
        Assert.True(Read(reads, reader, process));
        reads.Armed = true;
        Assert.False(reads.Landed);
        Assert.True(reads.Unseen);
    }

    [Theory]
    [InlineData(10u, @"C:\Apps\Chat\chat.exe", ClipboardReader.Target)] // the app in front itself
    [InlineData(20u, @"C:\Apps\Chat\chat.exe", ClipboardReader.Target)] // another process of it
    [InlineData(20u, @"c:\apps\chat\x64\helper.exe", ClipboardReader.Target)]
    [InlineData(20u, @"C:\Apps\launcher.exe", ClipboardReader.Target)]
    [InlineData(20u, @"C:\Apps\Chatter\chatter.exe", ClipboardReader.Other)]
    [InlineData(20u, @"C:\Apps\Ditto\Ditto.exe", ClipboardReader.Other)]
    [InlineData(20u, null, ClipboardReader.Unknown)] // a process we may not ask
    [InlineData(0u, null, ClipboardReader.Unknown)] // opened without a window
    public void WhoReads(uint reader, string? path, ClipboardReader expected) =>
        Assert.Equal(expected, PasteReads.Classify(reader, path, Target, @"C:\Apps\Chat\chat.exe"));

    [Fact]
    public void WithNoAppInFrontThereIsNoTelling()
    {
        Assert.Equal(ClipboardReader.Unknown, PasteReads.Classify(20, @"C:\A\a.exe", 0, null));
        Assert.Equal(ClipboardReader.Unknown, PasteReads.Classify(20, @"C:\A\a.exe", Target, null));
    }
}
