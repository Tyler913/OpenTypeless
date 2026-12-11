import Foundation

/// Where the app comes from, for the About section at the end of Settings → General: the repository (its licence is
/// there too), every release, and a new issue. Kept in this one place; `testdata/project-links.json` holds the same
/// addresses for both test suites.
public enum ProjectLinks {
    private static let base = "https://github.com/Tyler913/OpenTypeless"
    /// The project's GitHub repository.
    public static let repository = URL(string: base)!
    /// Every release and what changed in it.
    public static let releases = URL(string: base + "/releases")!
    /// A new issue on the repository.
    public static let newIssue = URL(string: base + "/issues/new")!
}
