/// When Home offers "Teach a mode" (WO-210): once, after enough dictations that dictating itself is no longer new, to someone
/// who has no mode of their own. The same as Windows' `TeachMode`; both test suites read `testdata/teach-mode-cases.json`.
public enum TeachMode {
    /// From this many dictations on.
    public static let dictations = 10

    /// Whether the offer shows: `modes` of the speaker's own, on or off; `settled` once it was taken up or closed, or a mode was
    /// made another way; `hasNotice` while Home shows a notice, which it never stands beside.
    public static func isOffered(dictations: Int, modes: Int, settled: Bool, hasNotice: Bool) -> Bool {
        dictations >= Self.dictations && modes == 0 && !settled && !hasNotice
    }
}
