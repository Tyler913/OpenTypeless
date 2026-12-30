// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// General › Sync folder › Review… (WO-86, WO-89): the versions a conflict kept beside the value that won, newest first. Each says
/// what it is, what this PC has and what was kept from where, with Use this (the kept value becomes a change made here, so
/// it wins on every computer at the next sync) and Dismiss (the kept value goes everywhere; the value stays). At most
/// <see cref="SyncFolder.KeptListLimit"/> are listed, then "and 12 more". The list is as tall as it needs, up to
/// <see cref="ListMaxHeight"/> (four versions whole, WO-92), then it scrolls. It's drawn again only when what it lists
/// changed, and after Use this or Dismiss the focus goes to the next version's Use this, or to Done once none is left. The
/// same on macOS (<c>KeptVersionsSheet</c>).
/// </summary>
public sealed class KeptVersionsDialog
{
    /// <summary>The list's height at most: four versions whole (WO-92), then it scrolls.</summary>
    public const double ListMaxHeight = 360;
    /// <summary>The dialog's width at most (ContentDialog's own is 548).</summary>
    public const double MaxWidth = 640;

    /// <summary>In place of <see cref="FolderSync"/>'s, for <c>general-sync-kept-&lt;lang&gt;.png</c>; null otherwise.</summary>
    public sealed record Sample(IReadOnlyList<SyncFolder.KeptVersion> Versions, IReadOnlyDictionary<string, string> Names, string Device);

    private readonly FolderSync _sync = FolderSync.Shared;
    private readonly Sample? _sample;
    private readonly StackPanel _list = new() { Spacing = 0 };
    private readonly ContentDialog _dialog;
    /// <summary>What the list shows now (<see cref="Signature"/>), so a status change that doesn't change it keeps the rows and the focus.</summary>
    private string? _shown;
    /// <summary>Each listed version's Use this, top to bottom, as drawn now.</summary>
    private readonly List<Control> _useButtons = [];
    /// <summary>Set while Use this or Dismiss runs: where the pressed row was, and how its button had the focus (WO-92).</summary>
    private (int Index, FocusState How)? _refocus;

    public KeptVersionsDialog(XamlRoot root, Sample? sample = null)
    {
        _sample = sample;
        var explanation = Ui.Text(L("两台电脑在同步前改了同一项时，较新的改动生效，另一个版本保留在这里。用它，或者忽略它。",
                                    "When two computers changed the same thing before they synced, the newer change won and the other was kept here. Use it, or dismiss it."),
                                  TextRole.Caption, foreground: Sheet.SecondaryBrush, wrap: true);
        var scroller = new ScrollViewer
        {
            MaxHeight = ListMaxHeight,
            Content = _list,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        var frame = new Border
        {
            Background = Sheet.PanelBrush,
            BorderBrush = Sheet.PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Sheet.PanelRadius),
            Child = scroller,
        };
        _dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = L("保留的旧版本", "Older versions kept"),
            Content = new StackPanel { Spacing = Space.M, Children = { explanation, frame } },
            CloseButtonText = L("完成", "Done"),
            DefaultButton = ContentDialogButton.Close,
        };
        _dialog.Resources["ContentDialogMaxWidth"] = MaxWidth;
        if (Application.Current.Resources.TryGetValue("DefaultContentDialogStyle", out var style) && style is Style dialogStyle)
            _dialog.Style = dialogStyle;
        // ContentDialog gives a lone button half its width; Done is as wide as its text, as the rows' buttons are (WO-204).
        _dialog.Loaded += (_, _) => FitDone();
        _dialog.Opened += (_, _) => FitDone();
        Fill();
        if (_sample is null)
        {
            _sync.StatusChanged += Fill;
            _dialog.Closed += (_, _) => _sync.StatusChanged -= Fill;
        }
    }

    private IReadOnlyList<SyncFolder.KeptVersion> Versions => _sample?.Versions ?? _sync.Kept;
    private IReadOnlyDictionary<string, string> Names => _sample?.Names ?? _sync.DeviceNames;
    private string Device => _sample?.Device ?? _sync.Device;

    /// <summary>Shown until closed. Another dialog already open: nothing.</summary>
    public async Task ShowAsync()
    {
        try
        {
            await _dialog.ShowAsync();
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            AppLog.Debug("sync", "can't show the kept versions: " + e.Message);
        }
    }

    /// <summary>For the snapshot: shown without waiting, then <see cref="Hide"/>.</summary>
    public void ShowForSnapshot() => _ = ShowAsync();

    public void Hide() => _dialog.Hide();

    /// <summary>
    /// The list, again, when what it shows changed: at most the limit, newest first, then "and 12 more". Then, after Use this
    /// or Dismiss, the focus (<see cref="UndoFoot.RefocusAfterRemoval"/>).
    /// </summary>
    private void Fill()
    {
        var (listed, more) = SyncFolder.ListedKept(Versions);
        var signature = Signature(listed, more);
        if (signature == _shown) return;
        _shown = signature;
        _list.Children.Clear();
        _useButtons.Clear();
        for (var index = 0; index < listed.Count; index++)
        {
            if (_list.Children.Count > 0) _list.Children.Add(Divider());
            _list.Children.Add(Row(listed[index], index, HasRoom(listed[index])));
        }
        if (more > 0)
        {
            _list.Children.Add(Divider());
            _list.Children.Add(Note(L($"还有 {more} 个", $"and {more} more")));
        }
        if (listed.Count == 0) _list.Children.Add(Note(L("没有保留的旧版本了。", "No older versions are kept now.")));
        if (_refocus is { } request)
        {
            _refocus = null;
            UndoFoot.RefocusAfterRemoval(_useButtons, request.Index, DoneButton(), request.How);
        }
    }

    /// <summary>The rows' texts and the count after them: the same signature, the same list.</summary>
    private string Signature(IReadOnlyList<SyncFolder.KeptVersion> listed, int more)
    {
        var names = Names;
        var device = Device;
        return string.Join("\n", listed.Select(v => $"{v.Id}@{v.UpdatedAt}\t{Title(v)}\t{HereLine(v)}\t{KeptLine(v, names, device)}\t{HasRoom(v)}"))
            + "\n" + more;
    }

    /// <summary>Use this or Dismiss on the row at <paramref name="index"/>: the list drawn again (if it changed) puts the focus back.</summary>
    private void Choose(Control pressed, int index, Action choice)
    {
        _refocus = (index, UndoFoot.HowFocused(pressed, pressed.XamlRoot));
        try
        {
            choice();
        }
        finally
        {
            // Nothing changed (the snapshot's sample, or no folder): the focus stays where it is.
            _refocus = null;
        }
    }

    private void FitDone()
    {
        if (DoneButton() is { } done) done.HorizontalAlignment = HorizontalAlignment.Right;
    }

    /// <summary>The dialog's Done (its close button, a part of ContentDialog's template), or null before it's drawn.</summary>
    private Control? DoneButton() => FindNamed(_dialog, "CloseButton") as Control;

    private static DependencyObject? FindNamed(DependencyObject root, string name)
    {
        var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement { Name: var childName } && childName == name) return child;
            if (FindNamed(child, name) is { } found) return found;
        }
        return null;
    }

    private static Border Divider() => new() { Height = 1, Background = Sheet.HairlineBrush, Margin = new Thickness(Space.M, 0, Space.M, 0) };

    private static TextBlock Note(string text)
    {
        var note = Ui.Text(text, TextRole.Caption, foreground: Sheet.SecondaryBrush, wrap: true);
        note.Margin = new Thickness(Space.M, Space.S, Space.M, Space.S);
        return note;
    }

    /// <summary>Whether Use this can be pressed: a deleted mode needs room to come back (WO-199).</summary>
    private bool HasRoom(SyncFolder.KeptVersion version) => _sample is not null || _sync.HasRoom(version);

    private Grid Row(SyncFolder.KeptVersion version, int index, bool hasRoom)
    {
        var title = Ui.Text(Title(version), TextRole.Headline);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.MaxLines = 1;
        var here = Ui.Text(HereLine(version), TextRole.Caption, foreground: Sheet.SecondaryBrush, wrap: true);
        here.MaxLines = 2;
        var kept = Ui.Text(KeptLine(version, Names, Device), TextRole.Caption, wrap: true);
        kept.MaxLines = 2;
        var texts = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { title, here, kept } };

        // Enabled in the snapshot's sample too, so the picture looks as the dialog does (WO-92); FolderSync.Use and
        // Dismiss do nothing while the sample is set.
        var use = new Button { Content = L("用这个", "Use this") };
        use.Click += (_, _) => Choose(use, index, () => _sync.Use(version));
        var dismiss = new Button { Content = L("忽略", "Dismiss") };
        dismiss.Click += (_, _) => Choose(dismiss, index, () => _sync.Dismiss(version));
        _useButtons.Add(use);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(use, L("用这个", "Use this") + ": " + Title(version));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(dismiss, L("忽略", "Dismiss") + ": " + Title(version));
        // On a panel of its own, since a button that's off shows no tooltip.
        var useSlot = new Grid { Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent), Children = { use } };
        if (!hasRoom)
        {
            use.IsEnabled = false;
            ToolTipService.SetToolTip(useSlot, CustomModeProblem.Full.Message());
        }
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Space.S,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Space.M, 0, 0, 0),
            Children = { useSlot, dismiss },
        };

        var row = new Grid
        {
            Padding = new Thickness(Space.M, Space.S, Space.M, Space.S),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        Grid.SetColumn(buttons, 1);
        row.Children.Add(texts);
        row.Children.Add(buttons);
        return row;
    }

    /// <summary>"Snippet “addr”", "Writing style note".</summary>
    public static string Title(SyncFolder.KeptVersion version)
    {
        var name = version.Name;
        return version.Collection switch
        {
            "vocabulary" => L($"词汇“{name}”", $"Term “{name}”"),
            "learned" => L($"学到的词“{name}”", $"Learned term “{name}”"),
            "forgotten" => L($"忘记的词“{name}”", $"Forgotten term “{name}”"),
            "starred" => StylePage.StarName(name),
            "snippets" => L($"快捷短语“{name}”", $"Snippet “{name}”"),
            "profiles" => L($"应用设置“{name}”", $"App setting “{name}”"),
            "sites" => L($"网站设置“{name}”", $"Website setting “{name}”"),
            "modes" => L($"模式“{name}”", $"Mode “{name}”"),
            "settings" => name == "styleNote" ? L("写作风格说明", "Writing style note") : L("整理规则", "Clean-up rules"),
            // The card's name with its field's (WO-186).
            "aboutMe" => AboutMeText.Heading + (Enum.GetValues<AboutMeField>().Where(f => AboutMe.RawValue(f) == name).Select(f => L("：", ": ") + AboutMeText.Title(f)).FirstOrDefault() ?? ""),
            _ => name,
        };
    }

    /// <summary>A value as the list shows it: in quotation marks, or "(empty)".</summary>
    private static string Shown(string text) => text.Length == 0 ? L("（空）", "(empty)") : L($"“{text}”", $"“{text}”");

    /// <summary>"This PC: “12 Oak St”", "This PC: removed".</summary>
    public static string HereLine(SyncFolder.KeptVersion version)
    {
        if (SyncFolder.KeptTexts(version).Here is not { } here) return L("这台电脑：已移除", "This PC: removed");
        var text = Shown(here);
        return L($"这台电脑：{text}", $"This PC: {text}");
    }

    /// <summary>
    /// "Kept from Office-PC: “12 Oak Street”"; from this PC (what it had when it joined), or from a computer the file
    /// doesn't name.
    /// </summary>
    public static string KeptLine(SyncFolder.KeptVersion version, IReadOnlyDictionary<string, string> names, string device)
    {
        var text = Shown(SyncFolder.KeptTexts(version).Kept);
        if (version.Device == device) return L($"保留自这台电脑：{text}", $"Kept from this PC: {text}");
        if (!names.TryGetValue(version.Device, out var name)) return L($"保留自另一台电脑：{text}", $"Kept from another computer: {text}");
        return L($"保留自 {name}：{text}", $"Kept from {name}: {text}");
    }
}
