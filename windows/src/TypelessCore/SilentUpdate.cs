namespace TypelessCore;

/// <summary>
/// When an update may install by itself, without a click or a window (4.13). Only with <b>Install automatically</b> on, which
/// is off by default: with it off, the app downloads an update and waits for Restart to update, as before.
///
/// An update installs by itself once its release is a day old (a release withdrawn in that day never reaches anyone this
/// way), right after the app opened at sign-in or once nobody has touched the computer for half an hour, and never over a
/// dictation, a question, a file being transcribed or an open window. One that failed twice is left to the user.
/// macOS: <c>SilentUpdate.swift</c>; testdata/silent-update-cases.json keeps both the same.
/// </summary>
public static class SilentUpdate
{
    /// <summary>How long a release has been out before it installs by itself.</summary>
    public static readonly TimeSpan MinimumAge = TimeSpan.FromHours(24);
    /// <summary>How long the keyboard and the mouse have been left alone.</summary>
    public static readonly TimeSpan IdleTime = TimeSpan.FromMinutes(30);
    /// <summary>How long after the app opened at sign-in an update installs without waiting for that.</summary>
    public static readonly TimeSpan LoginWindow = TimeSpan.FromMinutes(3);
    /// <summary>How many times one version is tried.</summary>
    public const int MaxFailures = 2;
    /// <summary>How long after a silent install started the app that opens again keeps quiet. Later, the user opened it.</summary>
    public static readonly TimeSpan QuietRelaunch = TimeSpan.FromMinutes(10);

    public enum Decision
    {
        Install,
        /// <summary>The switch is off.</summary>
        Off,
        /// <summary>It failed twice: only Restart to update installs it now.</summary>
        Failed,
        /// <summary>Its release isn't a day old, or GitHub didn't say when it was published.</summary>
        TooNew,
        /// <summary>A dictation, a question or a file being transcribed.</summary>
        Busy,
        WindowOpen,
        /// <summary>Someone is at the computer.</summary>
        InUse,
    }

    /// <param name="sinceLogin">How long ago the app opened at sign-in, null when it was opened some other way.</param>
    public static Decision Decide(bool enabled, DateTimeOffset? publishedAt, DateTimeOffset now, int failures, bool busy, bool windowOpen,
                                  TimeSpan idle, TimeSpan? sinceLogin)
    {
        if (!enabled) return Decision.Off;
        if (failures >= MaxFailures) return Decision.Failed;
        if (!IsOldEnough(publishedAt, now)) return Decision.TooNew;
        if (busy) return Decision.Busy;
        if (windowOpen) return Decision.WindowOpen;
        if (sinceLogin is { } since && since <= LoginWindow) return Decision.Install;
        return idle >= IdleTime ? Decision.Install : Decision.InUse;
    }

    private static bool IsOldEnough(DateTimeOffset? publishedAt, DateTimeOffset now) =>
        publishedAt is { } published && now - published >= MinimumAge;

    /// <summary>
    /// The update an automatic check goes for with the switch on: the newest that is a day old, so a project that releases
    /// every day doesn't put the install off for ever; or else the newest there is, which waits for its day. Not the version
    /// the user skipped, nor, by itself, one older than that; nor one of <paramref name="without"/> (<see cref="UpdateCheck.Newest"/>).
    /// </summary>
    public static AvailableUpdate? Pick(IReadOnlyCollection<GitHubRelease> releases, string platform, AppVersion current,
                                        AppVersion? skipped, DateTimeOffset now, IReadOnlySet<string>? without = null)
    {
        var from = skipped is { } version && version > current ? version : current;
        var old = releases.Where(release => IsOldEnough(release.PublishedAt, now));
        if (UpdateCheck.Newest(old, platform, from, without) is { } update) return update;
        var newest = UpdateCheck.Newest(releases, platform, current, without);
        return newest?.Version == skipped ? null : newest;
    }

    /// <summary>How often installing a version by itself failed, as it's saved: <c>4.13.0:1</c>.</summary>
    public static int Failures(string stored, AppVersion version)
    {
        var parts = stored.Split(':');
        return parts.Length == 2 && AppVersion.Parse(parts[0]) == version && int.TryParse(parts[1], out var count) && count > 0 ? count : 0;
    }

    /// <summary>What's saved after one more failure. Another version starts over.</summary>
    public static string AddingFailure(string stored, AppVersion version) => $"{version}:{Failures(stored, version) + 1}";
}
