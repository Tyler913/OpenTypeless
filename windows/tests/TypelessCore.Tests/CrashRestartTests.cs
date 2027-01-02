namespace TypelessCore.Tests;

/// <summary>When Windows is asked to open the app again after a crash.</summary>
public class CrashRestartTests
{
    private static readonly string[] Plain = ["PATH", "TEMP", "CIRCLE", "MY_OPENTYPELESS_"];

    [Fact]
    public void AnOrdinaryCopyAsksAtOnce() => Assert.Equal(TimeSpan.Zero, CrashRestart.AskAfter(false, false, false, Plain));

    [Fact]
    public void OneOpenedAfterACrashAsksOnceItHasRunForAWhile()
    {
        var wait = CrashRestart.AskAfter(true, false, false, Plain);
        Assert.Equal(CrashRestart.AfterCrash, wait);
        // Or Windows' own minute would be all there is between it and a crash that comes back.
        Assert.True(wait > TimeSpan.FromMinutes(1));
    }

    [Theory]
    [InlineData(true, false, "PATH")]
    [InlineData(false, true, "PATH")]
    [InlineData(false, false, "CI")]
    [InlineData(false, false, "ci")]
    [InlineData(false, false, "OPENTYPELESS_DATA_DIR")]
    [InlineData(false, false, "OpenTypeless_Update_Feed")]
    public void DevelopmentDebuggersAndTestsNeverAsk(bool development, bool debugged, string variable)
    {
        Assert.Null(CrashRestart.AskAfter(false, development, debugged, [variable]));
        Assert.Null(CrashRestart.AskAfter(true, development, debugged, [variable]));
    }
}
