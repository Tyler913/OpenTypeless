namespace TypelessCore.Tests;

/// <summary>Which of the clipboard's formats are kept through a paste, and when a copy of it is tried again.</summary>
public class ClipboardKeepTests
{
    private const uint Text = 1, Bitmap = 2, OemText = 7, Dib = 8, EnhMetafile = 14, UnicodeText = 13, Files = 15, Locale = 16, DibV5 = 17;
    private const uint Html = 0xC0F1;

    [Fact]
    public void TextIsReadOnceAsUnicode()
    {
        Assert.Equal([UnicodeText, Html, Locale], ClipboardKeep.FormatsToRead([UnicodeText, Html, Locale, Text, OemText]));
        // Also when the older one is what the app put there: Windows makes it again from the Unicode one.
        Assert.Equal([Locale, UnicodeText], ClipboardKeep.FormatsToRead([Text, Locale, OemText, UnicodeText]));
        // Without a Unicode one there's nothing to make it from.
        Assert.Equal([Text], ClipboardKeep.FormatsToRead([Text]));
    }

    [Fact]
    public void APictureIsReadOnceAsItWasPut()
    {
        Assert.Equal([Dib], ClipboardKeep.FormatsToRead([Bitmap, Dib, DibV5]));
        Assert.Equal([DibV5, Html], ClipboardKeep.FormatsToRead([DibV5, Html, Bitmap, Dib]));
    }

    [Fact]
    public void HandlesAreLeftOut()
    {
        Assert.Empty(ClipboardKeep.FormatsToRead([EnhMetafile, 3, 9, 0x80]));
        Assert.Equal([Files], ClipboardKeep.FormatsToRead([Files]));
        Assert.Empty(ClipboardKeep.FormatsToRead([]));
    }

    [Fact]
    public void OnlyContentIsMissed()
    {
        Assert.True(ClipboardKeep.IsContent(UnicodeText));
        Assert.True(ClipboardKeep.IsContent(Dib));
        Assert.True(ClipboardKeep.IsContent(Files));
        Assert.False(ClipboardKeep.IsContent(Locale));
        Assert.False(ClipboardKeep.IsContent(Html));
    }

    [Fact]
    public void OnlyWhatPassesIsTriedAgainForTwoSeconds()
    {
        var soon = TimeSpan.FromSeconds(1.9);
        Assert.True(ClipboardKeep.TriesAgain(ClipboardKeep.Gap.Busy, soon));
        Assert.True(ClipboardKeep.TriesAgain(ClipboardKeep.Gap.OutOfTime, soon));
        Assert.False(ClipboardKeep.TriesAgain(ClipboardKeep.Gap.Busy, ClipboardKeep.RetryFor));
        Assert.False(ClipboardKeep.TriesAgain(ClipboardKeep.Gap.OutOfTime, ClipboardKeep.RetryFor));
        foreach (var gap in new[] { ClipboardKeep.Gap.None, ClipboardKeep.Gap.OwnerHung, ClipboardKeep.Gap.TooLarge, ClipboardKeep.Gap.Unreadable })
        {
            Assert.False(ClipboardKeep.TriesAgain(gap, TimeSpan.Zero));
        }
    }
}
