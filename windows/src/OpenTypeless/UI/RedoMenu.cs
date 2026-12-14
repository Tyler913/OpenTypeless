using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// "Redo" for a finished dictation, in History's More menu and the tray panel: its transcript cleaned up again at another
/// strength (or as transcribed), or translated (see <see cref="SessionController.Redo"/>). The result is copied, never pasted.
/// </summary>
public static class RedoMenu
{
    /// <summary>A dictation that finished with a transcript; not a transcribed file, nor an edit of a selection.</summary>
    public static bool AppliesTo(DictationRecord record) =>
        record.Status is DictationStatus.Done or DictationStatus.PolishFailed
        && !record.IsFile && !record.IsCommand && record.RawText.Trim().Length > 0;

    /// <summary>The two submenus: clean up again, and translate into.</summary>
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
        return [cleanUp, translate];
    }
}
