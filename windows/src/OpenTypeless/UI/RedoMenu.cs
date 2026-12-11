using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// "Redo" for a finished dictation, in History and the tray panel: its transcript cleaned up again at another strength
/// (or as transcribed), or translated (see <see cref="SessionController.Redo"/>). The result is copied, never pasted.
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

    /// <summary>
    /// History's button: "Redo clean-up", opening the menu. <paramref name="label"/> is its text, which History's row
    /// hides when room runs short, leaving the icon and the chevron (WO-20).
    /// </summary>
    public static DropDownButton Button(DictationRecord record, SessionController controller, out TextBlock label)
    {
        var flyout = new MenuFlyout();
        foreach (var item in Items(record, controller)) flyout.Items.Add(item);
        label = Ui.Text(L("重新整理", "Redo clean-up"), TextRole.Body);
        // A margin rather than the panel's spacing, so the icon alone has no gap after it.
        label.Margin = new Microsoft.UI.Xaml.Thickness(Space.XS + 2, 0, 0, 0);
        var button = new DropDownButton
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { Ui.Icon(Glyphs.Wand, IconSize.Medium), label },
            },
            Flyout = flyout,
        };
        ToolTipService.SetToolTip(button, L("换一种整理方式或翻译，只发整理请求，完成后复制到剪贴板",
                                                       "Cleans up or translates the transcript again (one clean-up request) and copies the result"));
        return button;
    }
}
