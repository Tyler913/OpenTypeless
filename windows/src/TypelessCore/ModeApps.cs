namespace TypelessCore;

/// <summary>
/// Where a mode of the speaker's own runs (WO-170): the apps whose profile names it (<see cref="AppProfile.ModeId"/>), as
/// the mode's editor shows and changes them. It reads and changes the profiles as they are: which app names which mode is
/// stored in the profile alone. The same as macOS' <c>ModeApps</c>, checked by <c>testdata/mode-apps-cases.json</c>.
/// </summary>
public static class ModeApps
{
    /// <summary>The most apps the editor shows as chips; the rest are "and 2 more ›".</summary>
    public const int ShownLimit = 6;
    /// <summary>The most apps a mode's row names ("In Mail, Outlook and 2 more").</summary>
    public const int NamedLimit = 2;

    /// <summary>An app that runs the mode.</summary>
    /// <param name="Id">The profile's ID.</param>
    /// <param name="Name">The app's name as its profile names it, its identifier when the name is blank.</param>
    public sealed record App(string Id, string Name);

    /// <summary>An app that has a profile and doesn't run the mode, as "Add app" offers it.</summary>
    /// <param name="Now">The other mode the profile names now, on or off; null for the clean-up (or a mode that's gone).</param>
    public sealed record Candidate(string Id, string Name, string? Now);

    /// <summary>The apps whose profile names the mode <paramref name="id"/>, in the Apps page's order.</summary>
    public static IReadOnlyList<App> Apps(string id, IEnumerable<AppProfile> profiles) =>
        profiles.Where(p => p.ModeId == id && NameOf(p) != null).Select(p => new App(p.Id, NameOf(p)!)).ToList();

    /// <summary>The first <paramref name="limit"/> of <paramref name="apps"/>, and how many more there are.</summary>
    public static (IReadOnlyList<App> Apps, int More) Shown(IReadOnlyList<App> apps, int limit) =>
        (apps.Take(limit).ToList(), Math.Max(0, apps.Count - limit));

    /// <summary>The other apps that have a profile, in the Apps page's order, each with the mode it runs now.</summary>
    public static IReadOnlyList<Candidate> Candidates(string id, IEnumerable<AppProfile> profiles, IEnumerable<CustomMode> modes)
    {
        var known = modes.ToList();
        return profiles.Where(p => p.ModeId != id && NameOf(p) != null)
            .Select(p => new Candidate(p.Id, NameOf(p)!, p.ModeId is { } other ? known.FirstOrDefault(m => m.Id == other)?.Name : null))
            .ToList();
    }

    /// <summary>The profile <paramref name="profileId"/> running the mode <paramref name="id"/> instead of what it runs now; null when it's gone or runs it already.</summary>
    public static AppProfile? Adding(string id, string profileId, IEnumerable<AppProfile> profiles) =>
        profiles.FirstOrDefault(p => p.Id == profileId) is { } profile && profile.ModeId != id ? profile with { ModeId = id } : null;

    /// <summary>The profile <paramref name="profileId"/> back on the clean-up, the rest of it as it is; null when it's gone or doesn't run <paramref name="id"/>.</summary>
    public static AppProfile? Removing(string id, string profileId, IEnumerable<AppProfile> profiles) =>
        profiles.FirstOrDefault(p => p.Id == profileId) is { } profile && profile.ModeId == id ? profile with { ModeId = null } : null;

    /// <summary>The app's name as its profile names it, its identifier when that's blank; null when both are.</summary>
    private static string? NameOf(AppProfile profile) =>
        new[] { profile.Name, profile.App }.Select(name => name.Trim()).FirstOrDefault(name => name.Length > 0);
}
