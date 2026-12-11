namespace TypelessCore;

/// <summary>
/// Where the app comes from, for the About section at the end of Settings → General: the repository (its licence is
/// there too), every release, and a new issue. Kept in this one place; <c>testdata/project-links.json</c> holds the
/// same addresses for both test suites.
/// </summary>
public static class ProjectLinks
{
    /// <summary>The project's GitHub repository.</summary>
    public static readonly Uri Repository = new("https://github.com/Tyler913/OpenTypeless");
    /// <summary>Every release and what changed in it.</summary>
    public static readonly Uri Releases = new(Repository.AbsoluteUri + "/releases");
    /// <summary>A new issue on the repository.</summary>
    public static readonly Uri NewIssue = new(Repository.AbsoluteUri + "/issues/new");
}
