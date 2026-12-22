using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// "Redo" for a finished dictation, in History's More menu and the tray panel: its transcript cleaned up again at another
/// strength (or as transcribed), translated, or run through one of the speaker's own modes (WO-136, see
/// <see cref="SessionController.Redo"/>). The result is copied, never pasted.
/// </summary>
public static class RedoMenu
{
    /// <summary>A dictation that finished with a transcript; not a transcribed file, nor an edit of a selection.</summary>
    public static bool AppliesTo(DictationRecord record) =>
        record.Status is DictationStatus.Done or DictationStatus.PolishFailed
        && !record.IsFile && !record.IsRequest && record.RawText.Trim().Length > 0;

    /// <summary>A transcribed file that finished with a transcript (WO-145): its More menu has As a mode › only.</summary>
    public static bool AppliesAsMode(DictationRecord record) =>
        record.Status is DictationStatus.Done or DictationStatus.PolishFailed && record.IsFile && !record.IsRequest && HasTranscript(record);

    /// <summary>Whether the record has a raw transcript a mode can run on (WO-136).</summary>
    public static bool HasTranscript(DictationRecord record) => record.RawText.Trim().Length > 0;

    /// <summary>
    /// Why a mode can't run on the record: a file's transcript past <see cref="CustomModes.FileTranscriptLimit"/> (WO-145);
    /// null when it can.
    /// </summary>
    public static string? ModeBlocked(DictationRecord record) =>
        record.IsFile && HasTranscript(record) && !CustomModes.FitsFile(record.RawText) ? CustomModes.FileTooLong : null;

    /// <summary>
    /// Whether a transcribed file's More menu has Export subtitles › (WO-153): one that finished with a transcript and kept
    /// where its chunks are (<see cref="DictationRecord.ChunkTimes"/>). The cues come from the transcript, never from a
    /// mode's rewrite. As macOS'.
    /// </summary>
    public static bool ExportsSubtitles(DictationRecord record) => AppliesAsMode(record) && record.ChunkTimes is { Count: > 0 };

    /// <summary>
    /// Whether the More menu shows Export subtitles ›: enabled when <see cref="ExportsSubtitles"/>; dimmed, with
    /// "Re-transcribe this file to export subtitles" under it, for a file transcribed before 3.21.0 whose recording is
    /// still there.
    /// </summary>
    public static bool OffersSubtitles(DictationRecord record) => ExportsSubtitles(record) || (AppliesAsMode(record) && record.HasAudio);

    /// <summary>
    /// "Export subtitles ›" with "From the transcript", SRT… and VTT…, which call <paramref name="export"/>; dimmed with the
    /// reason under it for a file that kept no times (WO-153).
    /// </summary>
    public static IEnumerable<MenuFlyoutItemBase> SubtitleItems(DictationRecord record, Action<Subtitles.Format> export)
    {
        var exports = ExportsSubtitles(record);
        var menu = new MenuFlyoutSubItem { Text = L("导出字幕", "Export subtitles"), IsEnabled = exports };
        menu.Items.Add(new MenuFlyoutItem { Text = L("来自转写原文", "From the transcript"), IsEnabled = false });
        foreach (var format in new[] { Subtitles.Format.Srt, Subtitles.Format.Vtt })
        {
            var item = new MenuFlyoutItem { Text = format == Subtitles.Format.Srt ? "SRT…" : "VTT…" };
            item.Click += (_, _) => export(format);
            menu.Items.Add(item);
        }
        if (exports) return [menu];
        return [menu, new MenuFlyoutItem { Text = L("重新转写这个文件后才能导出字幕", "Re-transcribe this file to export subtitles"), IsEnabled = false }];
    }

    /// <summary>
    /// The title of the comparison of what went in with the transcript: "What “Email reply” changed" for a custom mode's
    /// record (WO-136, the name it was made with), "What clean-up changed" for any other. As macOS'.
    /// </summary>
    public static string ChangesTitle(DictationRecord record) =>
        record.IsCustom && record.CustomModeName?.Trim() is { Length: > 0 } name
            ? L($"“{name}”改了什么", $"What “{name}” changed")
            : L("整理改了什么", "What clean-up changed");

    /// <summary>
    /// The submenus: clean up again, translate into, and, while one of the speaker's modes is on, "As a mode" with each of
    /// them by name (WO-136; disabled for a record with no transcript).
    /// </summary>
    public static IEnumerable<MenuFlyoutItemBase> Items(DictationRecord record, SessionController controller)
    {
        var cleanUp = new MenuFlyoutSubItem { Text = L("重新整理", "Clean up again") };
        foreach (var strength in PolishStrengths.All)
        {
            var item = new MenuFlyoutItem { Text = strength == PolishStrength.Off ? L("原始转写", "Raw transcript") : strength.DisplayName() };
            item.Click += (_, _) => controller.Redo(record, new RedoChoice.CleanUp(strength));
            cleanUp.Items.Add(item);
        }
        var translate = new MenuFlyoutSubItem { Text = L("翻译成", "Translate into") };
        foreach (var language in TranslationLanguages.All)
        {
            var item = new MenuFlyoutItem { Text = language.NativeName() };
            item.Click += (_, _) => controller.Redo(record, new RedoChoice.Translate(new TranslationTarget(language)));
            translate.Items.Add(item);
        }
        return [cleanUp, translate, .. ModeItems(record, controller)];
    }

    /// <summary>
    /// "As a mode ›" with each of the speaker's modes that's on, by name (WO-136); none while no mode is on. Disabled for
    /// a record with no transcript, and for a file whose transcript is too long (WO-145), with the reason under it. A
    /// transcribed file's More menu has these only.
    /// </summary>
    public static IEnumerable<MenuFlyoutItemBase> ModeItems(DictationRecord record, SessionController controller)
    {
        var modes = AppSettings.Shared.CustomModes.Where(m => m.IsOn).ToList();
        if (modes.Count == 0) return [];
        var blocked = ModeBlocked(record);
        var asMode = new MenuFlyoutSubItem { Text = L("用模式", "As a mode"), IsEnabled = HasTranscript(record) && blocked == null };
        foreach (var mode in modes)
        {
            var item = new MenuFlyoutItem { Text = mode.Name };
            var id = mode.Id;
            item.Click += (_, _) => controller.Redo(record, new RedoChoice.Mode(id));
            asMode.Items.Add(item);
        }
        if (blocked == null) return [asMode];
        return [asMode, new MenuFlyoutItem { Text = blocked, IsEnabled = false }];
    }
}
