namespace TypelessCore;

/// <summary>
/// What is read of the user's clipboard before a paste takes its place, and when that copy is whole enough to be put back
/// afterwards. A copy with something missing is never "restored": it would leave less than was there, and say nothing.
/// Windows only: a Mac's pasteboard hands over its items without opening anything.
/// </summary>
public static class ClipboardKeep
{
    /// <summary>What's missing from a copy of the clipboard.</summary>
    public enum Gap
    {
        /// <summary>Nothing: it's whole.</summary>
        None,
        /// <summary>Another app had the clipboard open, so nothing could be read.</summary>
        Busy,
        /// <summary>The app that owns the clipboard doesn't answer: asking it for its data would wait for it.</summary>
        OwnerHung,
        /// <summary>Its owner took too long over what it only makes once asked (Excel, a remote desktop).</summary>
        OutOfTime,
        /// <summary>More than <see cref="MaxBytes"/>.</summary>
        TooLarge,
        /// <summary>Its text, picture or files couldn't be had, or nothing of it at all.</summary>
        Unreadable,
    }

    /// <summary>How long one reading may take: no more is asked for after that. The UI thread waits meanwhile.</summary>
    public static readonly TimeSpan ReadBudget = TimeSpan.FromMilliseconds(300);
    /// <summary>How long a clipboard another app holds is tried again for, and the wait in between.</summary>
    public static readonly TimeSpan RetryFor = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(25);
    public const long MaxBytes = 64L * 1024 * 1024;

    private const uint Text = 1, OemText = 7, Dib = 8, UnicodeText = 13, Files = 15, DibV5 = 17;

    /// <summary>
    /// GDI handles, which can't be copied as bytes; their memory-backed siblings (CF_DIB…) carry the same: BITMAP,
    /// METAFILEPICT, PALETTE, ENHMETAFILE, OWNERDISPLAY, and the DSP ones.
    /// </summary>
    private static readonly HashSet<uint> HandleFormats = [2, 3, 9, 14, 0x80, 0x82, 0x83, 0x8E];

    /// <summary>
    /// The formats to read, of the ones <paramref name="onClipboard"/> lists, in its order. Windows makes the older text
    /// formats from the Unicode one, and either kind of DIB from the other, both here and again once one is put back, so
    /// only one of each is read: the Unicode text, and the DIB listed first (what an app put there comes before what
    /// Windows can make of it). A screenshot would count twice against <see cref="MaxBytes"/> otherwise.
    /// </summary>
    public static IReadOnlyList<uint> FormatsToRead(IReadOnlyList<uint> onClipboard)
    {
        var unicode = onClipboard.Contains(UnicodeText);
        var formats = new List<uint>();
        foreach (var format in onClipboard)
        {
            if (HandleFormats.Contains(format)) continue;
            if (unicode && format is Text or OemText) continue;
            if (format == Dib && formats.Contains(DibV5) || format == DibV5 && formats.Contains(Dib)) continue;
            formats.Add(format);
        }
        return formats;
    }

    /// <summary>
    /// Whether a copy without <paramref name="format"/> is missing something: text, a picture, files. An app's own formats
    /// are often only announced (Office lists some it never makes), so one that isn't there says nothing.
    /// </summary>
    public static bool IsContent(uint format) => format is Text or OemText or Dib or UnicodeText or Files or DibV5;

    /// <summary>
    /// Whether to try again after <paramref name="elapsed"/>: what another app's moment with the clipboard caused passes,
    /// and what a slow owner has made by now is there at once the next time. The rest would only end the same way.
    /// </summary>
    public static bool TriesAgain(Gap gap, TimeSpan elapsed) => gap is Gap.Busy or Gap.OutOfTime && elapsed < RetryFor;
}
