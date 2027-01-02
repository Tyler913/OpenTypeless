using Microsoft.UI.Dispatching;

namespace OpenTypeless.Services;

/// <summary>
/// Work for the UI thread whose exception mustn't end the app. One thrown in a <see cref="DispatcherQueue"/> callback never
/// reaches <c>Application.UnhandledException</c>: WinUI ends the process there and then, with a recording under way or not.
/// Here it's logged as a crash (<see cref="AppLog.Crash"/>: type and stack in the log, and in the next launch's report if
/// this run ends badly after all) and the app goes on, as it does for an exception in an event handler (see App).
/// </summary>
public static class GuardedDispatch
{
    /// <summary>
    /// Runs <paramref name="action"/> on the UI thread soon. Returns false when the queue no longer takes work.
    /// <paramref name="source"/>: who asked, for the log.
    /// </summary>
    public static bool TryRun(this DispatcherQueue dispatcher, string source, Action action,
                              DispatcherQueuePriority priority = DispatcherQueuePriority.Normal) =>
        dispatcher.TryEnqueue(priority, () => Run(source, action));

    /// <summary>Runs <paramref name="action"/> now; what it throws is logged instead of leaving the callback it's called from (a timer's tick).</summary>
    public static void Run(string source, Action action)
    {
        try
        {
            action();
        }
        catch (Exception error)
        {
            AppLog.Crash(source, error);
        }
    }
}
