namespace TypelessCore;

/// <summary>
/// Whether Windows is asked to open the app again after a crash or a hang, and from when on (docs/DESIGN.md §Diagnostics,
/// "After a crash"). Without it the hotkey is dead until somebody notices. macOS has no such thing to ask for.
/// </summary>
public static class CrashRestart
{
    /// <summary>What the app is opened with then. Not the login entry's argument: an update may install by itself right after a login, when nobody is at work yet.</summary>
    public const string Argument = "--after-crash";

    /// <summary>
    /// Windows never does it for an app that ran less than a minute, which ends a crash at every launch but not one some
    /// minutes in. So a copy opened this way asks again only once it has run this long: until then, a second crash is the last.
    /// </summary>
    public static readonly TimeSpan AfterCrash = TimeSpan.FromMinutes(10);

    /// <summary>How long after the launch to ask; null for never.</summary>
    /// <param name="afterCrash">This copy was opened by Windows after a crash.</param>
    /// <param name="isDevelopmentBuild">It runs straight from the source tree.</param>
    /// <param name="isDebugged">A debugger is attached: the crash is its to show.</param>
    /// <param name="environment">
    /// The names of the environment's variables. On CI a copy that comes back would be in the way of the next step. And one
    /// of the app's own sends a test to its own folder or feed, which Windows wouldn't hand on: it would open on the user's.
    /// </param>
    public static TimeSpan? AskAfter(bool afterCrash, bool isDevelopmentBuild, bool isDebugged, IEnumerable<string> environment)
    {
        if (isDevelopmentBuild || isDebugged) return null;
        if (environment.Any(name => name.Equals("CI", StringComparison.OrdinalIgnoreCase)
                                    || name.StartsWith("OPENTYPELESS_", StringComparison.OrdinalIgnoreCase))) return null;
        return afterCrash ? AfterCrash : TimeSpan.Zero;
    }
}
