using System.Globalization;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// Keeps copies of the settings in <c>backups</c> in the data folder (see <see cref="SettingsBackup"/>): looked at a minute
/// after launch and then hourly, which makes at most one a day, and before an update installs. All of it off the UI thread;
/// a copy not made yet at quit is made after the next launch.
/// </summary>
public static class SettingsBackups
{
    private static string Folder => Path.Combine(AppPaths.Support, "backups");

    private static readonly object Running = new();
    private static System.Threading.Timer? _timer;

    public static void Start() =>
        _timer ??= new System.Threading.Timer(_ => Copy(beforeUpdate: false), null, TimeSpan.FromMinutes(1), TimeSpan.FromHours(1));

    /// <summary>A copy of what's set now, if that's not in the last one. The installer waits for it a moment.</summary>
    public static Task CopyBeforeUpdate() => Task.Run(() => Copy(beforeUpdate: true));

    private static void Copy(bool beforeUpdate)
    {
        try
        {
            lock (Running)
            {
                var now = DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture);
                var (result, name) = SettingsBackup.Copy(Folder, now, beforeUpdate, () =>
                    AppSettings.Shared.SavedValues() is { } values
                        ? SettingsTransfer.Export(values, "Windows", Updater.Shared.CurrentVersion.ToString(), DateTimeOffset.Now)
                        : null);
                if (result == SettingsBackup.Result.Copied) AppLog.Info("backup", $"settings copied to {name}{(beforeUpdate ? ", before an update" : "")}");
            }
        }
        catch (Exception error)
        {
            // Tried again in an hour.
            AppLog.Info("backup", $"couldn't copy the settings ({error.GetType().Name} 0x{error.HResult:X8})");
        }
    }
}
