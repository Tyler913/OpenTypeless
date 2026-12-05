using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// The diagnostics report and the log's two buttons (docs/DESIGN.md §Diagnostics). Apart from AppLog.cs because they
/// read the app's history, permissions and clipboard, which the command-line tool (OpenTypeless.Cli) doesn't have:
/// it compiles AppLog.cs but not this file.
/// </summary>
public static partial class AppLog
{
    /// <summary>
    /// The Copy diagnostics report: settings by name, whether each key is set (never the key), permissions, the newest
    /// dictations' status and timings (never their text), and the end of <c>app.log</c>.
    /// </summary>
    public static string Report()
    {
        var settings = AppSettings.Shared;
        var input = new Diagnostics.Input
        {
            Generated = Diagnostics.Timestamp(Now),
            AppVersion = Version,
            Build = "",
            Os = $"Windows {Environment.OSVersion.Version}",
            Architecture = Architecture,
            UiLanguage = Localization.Resolved.RawValue(),
            SpeechEngine = settings.SpeechEngine.RawValue(),
            SttProvider = settings.SttProvider.RawValue(),
            SttModel = settings.SttModel,
            SttKeySet = settings.ApiKey(settings.SttProvider).Length > 0,
            CleanupEnabled = settings.PolishEnabled,
            CleanupProvider = settings.PolishProvider.RawValue(),
            CleanupModel = settings.PolishModel,
            CleanupKeySet = settings.ApiKey(settings.PolishProvider).Length > 0,
            Hotkey = settings.Hotkey.DisplayName,
            Permissions = [new Diagnostics.Permission("microphone", Permissions.MicrophoneGranted ? "granted" : "not granted")],
            UncleanExit = UncleanExit(),
            Log = Lines(),
            Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        foreach (var record in HistoryStore.Shared.Records.Take(Diagnostics.ReportDictations))
        {
            input.Dictations.Add(new Diagnostics.Dictation(record.Id, record.Status.RawValue(), record.Duration)
            {
                Transcription = record.Timing?.Transcription,
                TranscriptionBackupChunks = record.Timing?.TranscriptionBackupChunks,
                PolishFirstToken = record.Timing?.PolishFirstToken,
                Polish = record.Timing?.Polish,
                PolishModel = record.Timing?.PolishModel,
                UsedBackup = record.Timing?.UsedBackup == true,
                Delivered = record.Timing?.Delivered,
                Delivery = record.Timing?.Delivery,
                ErrorKind = Diagnostics.ErrorKind(record.Error),
            });
        }
        return Diagnostics.Report(input);
    }

    /// <summary>Puts the report on the clipboard; the capsule says "Copied", and the unclean exit has been reported.</summary>
    public static void CopyReport()
    {
        OpenTypeless.Input.TextInserter.CopyToClipboard(Report());
        Info("app", "diagnostics copied");
        ForgetUncleanExit();
        ShowCopied?.Invoke();
    }

    /// <summary>Shows <c>app.log</c> selected in Explorer.</summary>
    public static void ShowLog()
    {
        if (!File.Exists(LogPath)) Append(Diagnostics.LogLine(Now, "app", "log shown"));
        try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{LogPath}\""); } catch (Exception) { }
    }
}
