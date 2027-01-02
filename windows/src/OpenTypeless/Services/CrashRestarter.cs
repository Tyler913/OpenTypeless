using OpenTypeless.Native;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// Asks Windows to open the app again after a crash or a hang (see <see cref="CrashRestart"/>), and takes it back as the app
/// ends: one that crashes on its way out was meant to go, and after "Restart to update" the folder it would be opened from is
/// being replaced.
/// </summary>
internal static class CrashRestarter
{
    private static readonly object Lock = new();
    private static bool _isOver;

    public static void Start(bool afterCrash)
    {
        var names = Environment.GetEnvironmentVariables().Keys.Cast<string>();
        if (CrashRestart.AskAfter(afterCrash, LaunchAtLogin.IsDevelopmentBuild, System.Diagnostics.Debugger.IsAttached, names) is not { } wait) return;
        if (wait == TimeSpan.Zero) Ask();
        else _ = AskLater(wait);
    }

    private static async Task AskLater(TimeSpan wait)
    {
        await Task.Delay(wait).ConfigureAwait(false);
        Ask();
    }

    private static void Ask()
    {
        lock (Lock)
        {
            if (_isOver) return;
            var result = Win32.RegisterApplicationRestart(CrashRestart.Argument, Win32.RESTART_NO_PATCH | Win32.RESTART_NO_REBOOT);
            if (result != 0) AppLog.Info("app", $"Windows won't open the app again after a crash: 0x{result:X8}");
        }
    }

    /// <summary>The app is ending on purpose, or with the session. Any thread.</summary>
    public static void Stop()
    {
        lock (Lock)
        {
            _isOver = true;
            _ = Win32.UnregisterApplicationRestart();
        }
    }
}
