using System.Diagnostics;

namespace OpenTypeless.Services;

/// <summary>
/// <c>OpenTypeless.exe --apply-update &lt;pid&gt; &lt;install folder&gt;</c>, run by <see cref="Updater"/> from the unpacked new
/// version. Waits for the running copy to exit, moves the install folder aside, copies the new files in its place
/// (putting the old folder back if that fails) and starts the app from the install folder again, so the Start menu
/// shortcut and the login entry keep working. Settings, keys and history live elsewhere and aren't touched. Whatever
/// happens, the user is left with a running app: the old one when it can't be made to exit, otherwise whichever copy is
/// on disk (see <see cref="Relaunch"/>). After an install that failed with the old folder moved aside and not put back,
/// the backup is started first: the install folder may then hold a half-copied app, exe included.
/// </summary>
public static class UpdateInstaller
{
    public const string Argument = "--apply-update";

    public static int Run(string[] args)
    {
        var index = Array.IndexOf(args, Argument);
        if (index < 0 || index + 2 >= args.Length || !int.TryParse(args[index + 1], out var pid)) return 2;
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[index + 2]));
        var source = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        // Only ever replace a folder that holds OpenTypeless, and never the one this installer runs from or the one
        // holding settings and history.
        if (!File.Exists(Path.Combine(target, "OpenTypeless.exe")) || Overlaps(target, source) || Overlaps(target, AppPaths.Support))
        {
            return 2;
        }
        // Still running: nothing is replaced, and nothing started, so the user keeps the copy they have.
        if (!WaitForExit(pid)) return 1;

        var progress = new InstallProgress();
        var backupFirst = false;
        try
        {
            Install(source, target, progress);
            AppLog.Debug("update", $"installed {source} -> {target}");
        }
        catch (Exception error)
        {
            // The app reports that the version didn't change once it's running again.
            AppLog.Debug("update", "install failed: " + error);
            // The old copy is still in the backup: what's in the install folder may be half a copy, which starts but
            // can't run. (Moved back, or never moved, the install folder holds the old copy, and a backup left from an
            // earlier update is older still.)
            backupFirst = progress.MovedAside && !progress.MovedBack;
        }
        return Relaunch(target, backupFirst) ? 0 : 3;
    }

    /// <summary>How far <see cref="Install"/> got with the old folder, for which copy to start once it failed.</summary>
    private sealed class InstallProgress
    {
        /// <summary>The install folder was moved to <c>.old</c>.</summary>
        public bool MovedAside;
        /// <summary>The copy failed and the backup was moved back into the install folder.</summary>
        public bool MovedBack;
    }

    /// <summary>
    /// Starts the app again: from the install folder when it holds the app (the new version, or the old one put back), or
    /// else from the backup the old one was moved to and couldn't be put back from; <paramref name="backupFirst"/> tries
    /// the backup first. Returns whether a copy started.
    /// </summary>
    private static bool Relaunch(string target, bool backupFirst)
    {
        var backup = target + ".old";
        foreach (var folder in backupFirst ? new[] { backup, target } : new[] { target, backup })
        {
            var app = Path.Combine(folder, "OpenTypeless.exe");
            if (!File.Exists(app)) continue;
            try
            {
                using var started = Process.Start(new ProcessStartInfo(app)
                {
                    UseShellExecute = false,
                    WorkingDirectory = folder,
                });
                if (started != null)
                {
                    AppLog.Debug("update", "relaunched " + app);
                    return true;
                }
            }
            catch (Exception error)
            {
                AppLog.Debug("update", $"couldn't start {app}: {error}");
            }
        }
        AppLog.Debug("update", "no copy of the app could be started");
        return false;
    }

    /// <summary>True if the two folders are the same or one is inside the other.</summary>
    public static bool Overlaps(string a, string b)
    {
        var x = Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)) + Path.DirectorySeparatorChar;
        var y = Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)) + Path.DirectorySeparatorChar;
        return x.StartsWith(y, StringComparison.OrdinalIgnoreCase) || y.StartsWith(x, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Waits for the copy being replaced to exit; one still running after 30 seconds is stopped, and given 10 more.
    /// False when it's still running after all that.
    /// </summary>
    private static bool WaitForExit(int pid)
    {
        Process process;
        try
        {
            process = Process.GetProcessById(pid);
        }
        catch (ArgumentException)
        {
            return true; // already gone
        }
        using (process)
        {
            try
            {
                if (process.WaitForExit(TimeSpan.FromSeconds(30))) return true;
                AppLog.Debug("update", $"process {pid} still running after 30 s: stopping it");
                process.Kill();
                if (process.WaitForExit(TimeSpan.FromSeconds(10))) return true;
            }
            catch (InvalidOperationException)
            {
                return true; // exited meanwhile
            }
            catch (Exception error)
            {
                AppLog.Debug("update", $"couldn't stop process {pid}: {error.Message}");
            }
            AppLog.Debug("update", $"process {pid} is still running: update not applied");
            return false;
        }
    }

    private static void Install(string source, string target, InstallProgress progress)
    {
        var backup = target + ".old";
        if (Directory.Exists(backup)) Directory.Delete(backup, recursive: true);
        // Antivirus scanners and Explorer windows can hold the folder for a moment after the app exits.
        Retry(() => Directory.Move(target, backup));
        progress.MovedAside = true;
        try
        {
            CopyDirectory(source, target);
            // A copy set up by the installer keeps its uninstaller, which lives in the same folder.
            foreach (var file in Directory.GetFiles(backup).Where(f => InstallerRegistration.IsUninstallerFile(Path.GetFileName(f))))
            {
                var kept = Path.Combine(target, Path.GetFileName(file));
                if (!File.Exists(kept)) File.Copy(file, kept);
            }
        }
        catch
        {
            // Tried again too: a scanner that still holds a file just copied mustn't keep the old copy from coming back.
            Retry(() =>
            {
                if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
            });
            Retry(() => Directory.Move(backup, target));
            progress.MovedBack = true;
            throw;
        }
        // The new copy deletes the backup once it runs (it can't be deleted while this installer is starting it).
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }
        foreach (var folder in Directory.GetDirectories(source))
        {
            CopyDirectory(folder, Path.Combine(target, Path.GetFileName(folder)));
        }
    }

    private static void Retry(Action action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception error) when (attempt < 20 && error is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(500);
            }
        }
    }
}
