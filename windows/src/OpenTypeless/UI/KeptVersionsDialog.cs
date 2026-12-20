// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// General › Sync folder › Show (WO-86): the versions a conflict kept beside the value that won, newest first. Each says
/// what it is, what this PC has and what was kept from where, with Use this (the kept value becomes a change made here, so
/// it wins on every computer at the next sync) and Dismiss (the kept value goes everywhere; the value stays). At most
/// <see cref="SyncFolder.KeptListLimit"/> are listed, then "and 12 more". The list scrolls inside a fixed height, so the
/// dialog stays the same size however many there are. The same on macOS (<c>KeptVersionsSheet</c>).
/// </summary>
public sealed class KeptVersionsDialog
{
    /// <summary>The list's height: about four versions, then it scrolls.</summary>
    public const double ListHeight = 280;
    /// <summary>The dialog's width at most (ContentDialog's own is 548).</summary>
    public const double MaxWidth = 640;

    /// <summary>In place of <see cref="FolderSync"/>'s, for <c>general-sync-kept-&lt;lang&gt;.png</c>; null otherwise.</summary>
    public sealed record Sample(IReadOnlyList<SyncFolder.KeptVersion> Versions, IReadOnlyDictionary<string, string> Names, string Device);

    private readonly FolderSync _sync = FolderSync.Shared;
    private readonly Sample? _sample;
    private readonly StackPanel _list = new() { Spacing = 0 };
    private readonly ContentDialog _dialog;

    public KeptVersionsDialog(XamlRoot root, Sample? sample = null)
    {
        _sample = sample;
        var explanation = Ui.Text(L("两台电脑在同步前改了同一项时，较新的改动生效，另一个版本保留在这里。用它，或者忽略它。",
                                    "When two computers changed the same thing before they synced, the newer change won and the other was kept here. Use it, or dismiss it."),
                                  TextRole.Caption, foreground: Sheet.SecondaryBrush, wrap: true);
        var scroller = new ScrollViewer
        {
            Height = ListHeight,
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

    /// <summary>The list, again: at most the limit, newest first, then "and 12 more".</summary>
    private void Fill()
    {
        _list.Children.Clear();
        var (listed, more) = SyncFolder.ListedKept(Versions);
        foreach (var version in listed)
        {
            if (_list.Children.Count > 0) _list.Children.Add(Divider());
            _list.Children.Add(Row(version));
        }
        if (more > 0)
        {
            _list.Children.Add(Divider());
            _list.Children.Add(Note(L($"还有 {more} 个", $"and {more} more")));
        }
        if (listed.Count == 0) _list.Children.Add(Note(L("没有保留的旧版本了。", "No older versions are kept now.")));
    }

    private static Border Divider() => new() { Height = 1, Background = Sheet.HairlineBrush, Margin = new Thickness(Space.M, 0, Space.M, 0) };

    private static TextBlock Note(string text)
    {
        var note = Ui.Text(text, TextRole.Caption, foreground: Sheet.SecondaryBrush, wrap: true);
        note.Margin = new Thickness(Space.M, Space.S, Space.M, Space.S);
        return note;
    }

    private Grid Row(SyncFolder.KeptVersion version)
    {
        var title = Ui.Text(Title(version), TextRole.Headline);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.MaxLines = 1;
        var here = Ui.Text(HereLine(version), TextRole.Caption, foreground: Sheet.SecondaryBrush, wrap: true);
        here.MaxLines = 2;
        var kept = Ui.Text(KeptLine(version, Names, Device), TextRole.Caption, wrap: true);
        kept.MaxLines = 2;
        var texts = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { title, here, kept } };

        var use = new Button { Content = L("用这个", "Use this"), IsEnabled = _sample is null };
        use.Click += (_, _) => _sync.Use(version);
        var dismiss = new Button { Content = L("忽略", "Dismiss"), IsEnabled = _sample is null };
        dismiss.Click += (_, _) => _sync.Dismiss(version);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(use, L("用这个", "Use this") + ": " + Title(version));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(dismiss, L("忽略", "Dismiss") + ": " + Title(version));
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Space.S,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Space.M, 0, 0, 0),
            Children = { use, dismiss },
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
            "snippets" => L($"快捷短语“{name}”", $"Snippet “{name}”"),
            "profiles" => L($"应用设置“{name}”", $"App setting “{name}”"),
            "settings" => name == "styleNote" ? L("写作风格说明", "Writing style note") : L("整理规则", "Clean-up rules"),
            _ => name,
        };
    }

    /// <summary>A value as the list shows it: in quotation marks, or "(empty)".</summary>
    private static string Shown(string text) => text.Length == 0 ? L("（空）", "(empty)") : L($"“{text}”", $"“{text}”");

    /// <summary>"This PC: “12 Oak St”", "This PC: removed".</summary>
    public static string HereLine(SyncFolder.KeptVersion version)
    {
        if (version.Current is null) return L("这台电脑：已移除", "This PC: removed");
        var text = Shown(SyncFolder.KeptText(version.Collection, version.Current));
        return L($"这台电脑：{text}", $"This PC: {text}");
    }

    /// <summary>
    /// "Kept from Office-PC: “12 Oak Street”"; from this PC (what it had when it joined), or from a computer the file
    /// doesn't name.
    /// </summary>
    public static string KeptLine(SyncFolder.KeptVersion version, IReadOnlyDictionary<string, string> names, string device)
    {
        var text = Shown(SyncFolder.KeptText(version.Collection, version.Kept));
        if (version.Device == device) return L($"保留自这台电脑：{text}", $"Kept from this PC: {text}");
        if (!names.TryGetValue(version.Device, out var name)) return L($"保留自另一台电脑：{text}", $"Kept from another computer: {text}");
        return L($"保留自 {name}：{text}", $"Kept from {name}: {text}");
    }
}
