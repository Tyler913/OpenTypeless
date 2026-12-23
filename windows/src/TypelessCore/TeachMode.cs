namespace TypelessCore;

/// <summary>
/// When Home offers "Teach a mode" (WO-210): once, after enough dictations that dictating itself is no longer new, to someone
/// who has no mode of their own. The same as macOS' <c>TeachMode</c>; both test suites read <c>testdata/teach-mode-cases.json</c>.
/// </summary>
public static class TeachMode
{
    /// <summary>From this many dictations on.</summary>
    public const int Dictations = 10;

    /// <summary>
    /// Whether the offer shows: <paramref name="modes"/> of the speaker's own, on or off; <paramref name="settled"/> once it was
    /// taken up or closed, or a mode was made another way; <paramref name="hasNotice"/> while Home shows a notice, which it
    /// never stands beside.
    /// </summary>
    public static bool IsOffered(int dictations, int modes, bool settled, bool hasNotice) =>
        dictations >= Dictations && modes == 0 && !settled && !hasNotice;
}
