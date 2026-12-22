// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Input;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// opentypeless:// links on General (WO-105; they were on Keys &amp; modes): whether they may start a dictation, and the
/// links folded under one row. As macOS' <c>LinksSection</c>.
/// </summary>
internal sealed class LinksSection
{
    /// <summary>
    /// Whether the links' list is open, kept while the page rebuilds itself; closed at first, in the UI snapshots too (as a
    /// user first sees it), which open it for the pictures that show it (<see cref="Fold"/>, WO-104).
    /// </summary>
    private bool _linksOpen;

    /// <summary>The links' fold as last built, for the UI snapshots' <c>links-*</c> pictures (WO-104; General isn't a <c>bottom-*</c> page).</summary>
    internal FoldGroup? Fold { get; private set; }

    private readonly AppSettings _settings = AppSettings.Shared;

    /// <summary>How long a copy button shows its ✓ (the shared motion.feedback token, as on macOS).</summary>
    private static readonly TimeSpan CopiedFeedback = Motion.Feedback;

    /// <summary>
    /// opentypeless:// links (see <see cref="AppLink"/>): whether they may start a dictation, and under it, on the same
    /// card, folded away under one row (WO-32: a <see cref="FoldGroup"/>, as the Models page folds its groups and macOS
    /// folds these), each link with what it does, to copy into a launcher, a script or a Stream Deck.
    /// </summary>
    public FrameworkElement Section()
    {
        var section = new CardSection
        {
            Title = L("链接", "Links"),
            Help = L("在启动器、脚本、Stream Deck 或“运行”对话框里打开这些链接，OpenTypeless 就会做对应的事。",
                     "Open these links from a launcher, a script, a Stream Deck or the Run dialog, and OpenTypeless does what they say."),
        };
        var allowed = new ToggleSwitch { IsOn = _settings.LinksStartDictation, OnContent = "", OffContent = "", MinWidth = 0 };
        allowed.Toggled += (_, _) => _settings.LinksStartDictation = allowed.IsOn;
        section.Body.Add(new CardRow
        {
            Glyph = Glyphs.Microphone, Title = L("允许链接开始听写", "Let links start dictation"),
            Help = L("打开后，链接可以开始听写，也可以粘贴、撤销或重做上一条。任何网页都能放这样的链接，所以默认关闭；停止、取消、草稿本和设置始终可用。",
                     "Lets links start a dictation, and paste, undo or redo the last one. Any web page can offer such a link, so it's off until you turn it on. Stop, cancel, Scratchpad and Settings always work."),
            Trailing = allowed,
        });

        // The fold's header as a row: an icon, the title, and before its chevron how many links are inside.
        var count = Ui.Text(AppLink.Examples.Length.ToString(System.Globalization.CultureInfo.CurrentCulture), TextRole.Body, Ui.Secondary);
        count.VerticalAlignment = VerticalAlignment.Center;
        var header = new CardRow { Glyph = Glyphs.Code, Title = L("用于启动器和脚本的链接", "Links for launchers and scripts") };
        var fold = new FoldGroup(header, new ContentControl { Content = count, IsTabStop = false, VerticalAlignment = VerticalAlignment.Center });
        foreach (var link in AppLink.Examples) fold.Add(LinkRow(link));
        // The fold's chevron button has 8 px of padding round its glyph: pulled out by that much, so the chevron ends on
        // the column's edge with the copy buttons and every other control (round 11a).
        if (header.Trailing is FrameworkElement end) end.Margin = new Thickness(0, 0, -Space.S, 0);
        fold.IsOpen = _linksOpen;
        fold.OpenChanged = open => _linksOpen = open;
        Fold = fold;
        section.Body.Add(new CardDivider());
        section.Body.Add(fold);
        return section;
    }

    /// <summary>
    /// A link: what it does, the link under it (monospaced, selectable, wrapping anywhere it must), and its copy button,
    /// named after what it does so Narrator tells the ten apart.
    /// </summary>
    private static Grid LinkRow(string link)
    {
        var summary = Summary(link);
        // A sheet's row (round 11): the summary in the row title's size, the link in the description's.
        var url = Ui.Text(link, TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
        url.FontFamily = new FontFamily("Cascadia Mono,Consolas");
        url.IsTextSelectionEnabled = true;
        var texts = new StackPanel
        {
            Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
            Children = { Ui.Text(summary, TextRole.RowTitle, Sheet.PrimaryBrush, wrap: true), url },
        };
        var glyph = Ui.Icon(Glyphs.Copy, IconSize.Regular, Ui.Secondary);
        // Borderless (round 9): ten bordered boxes down the list were the heaviest thing on the page.
        // No padding on its right: the glyph ends on the column's edge, as every other control (round 11a: 15 px short).
        var copy = new Button { Content = glyph, Padding = new Thickness(Space.S, Space.S, 0, Space.S), VerticalAlignment = VerticalAlignment.Center };
        Borderless(copy);
        ToolTipService.SetToolTip(copy, L("复制链接", "Copy link"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(copy, L($"复制链接：{summary}", $"Copy link: {summary}"));
        copy.Click += async (_, _) =>
        {
            TextInserter.CopyToClipboard(link);
            Ui.SetGlyph(glyph, Glyphs.CheckMark);
            await Task.Delay(CopiedFeedback);
            Ui.SetGlyph(glyph, Glyphs.Copy);
        };
        // No inset of its own: the fold sets its rows in (Sheet.FoldIndent), and they end at the column's edge.
        var row = new Grid
        {
            Padding = new Thickness(0, Sheet.RowVerticalPadding, 0, Sheet.RowVerticalPadding), // spacing-exempt: the sheet's 5
            MinHeight = Sheet.RowMinHeight,
            ColumnSpacing = Space.L,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        row.Children.Add(texts);
        Grid.SetColumn(copy, 1);
        row.Children.Add(copy);
        return row;
    }

    /// <summary>What <paramref name="link"/> does, in a few words.</summary>
    internal static string Summary(string link) => AppLink.Parse(link) switch
    {
        AppLink.Start => L("开始听写", "Start dictating"),
        AppLink.Toggle => L("开始或结束听写", "Start or finish dictating"),
        AppLink.Stop => L("结束听写并插入", "Finish and insert"),
        AppLink.Cancel => L("取消听写", "Cancel the dictation"),
        AppLink.PasteLast => ShortcutAction.PasteLastDictation.Title(),
        AppLink.UndoLast => ShortcutAction.UndoLastInsertion.Title(),
        AppLink.RedoLast { Choice: RedoChoice.CleanUp cleanUp } =>
            L($"用「{cleanUp.Strength.DisplayName()}」重新整理上一条", $"Clean up the last dictation again: {cleanUp.Strength.DisplayName()}"),
        AppLink.RedoLast { Choice: RedoChoice.Translate translate } =>
            // In the app's language, as the chord and the panel name it (WO-111: "… en anglais", not "en English").
            L($"把上一条翻译成{translate.Target.LocalizedName()}", $"Translate the last dictation into {translate.Target.LocalizedName()}"),
        // WO-136: one of your modes, by its name or ID.
        AppLink.RedoLast { Choice: RedoChoice.Mode mode } =>
            L($"用“{mode.Id}”重新整理上一条", $"Redo the last dictation as “{mode.Id}”"),
        AppLink.Scratchpad => L("打开草稿本", "Open the Scratchpad"),
        AppLink.Settings => L("打开设置", "Open Settings"),
        _ => link,
    };

    /// <summary>A button drawn as its content alone, at rest and under the pointer: a key, a ✕, a copy glyph.</summary>
    private static void Borderless(Button button)
    {
        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        button.Background = transparent;
        button.BorderThickness = new Thickness(0);
        button.Resources["ButtonBackgroundPointerOver"] = transparent;
        button.Resources["ButtonBackgroundPressed"] = transparent;
        button.Resources["ButtonBorderBrushPointerOver"] = transparent;
        button.Resources["ButtonBorderBrushPressed"] = transparent;
    }

}
