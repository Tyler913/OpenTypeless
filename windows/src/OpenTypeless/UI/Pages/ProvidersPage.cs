// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using System.ComponentModel;
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// Providers, the providers part of AI providers (WO-100: its own page before; one section since WO-181), as macOS draws
/// it: a list of rows, one per provider you use or set up (its mark, its name, what it's used for under it, and where it
/// stands at the end: Key …a1b2, Add key, Recommended or Failing), OpenRouter first, the one we recommend, the local ones
/// after the cloud ones and on-device recognition last; a row opens in place to its key, its address and Test
/// (<see cref="ProviderRow"/>). The list's last row, Add provider (4.0; "More providers" and a button before), opens the rest in
/// place: those on this computer or your own server, then the cloud ones, one search field over them all, a row each with
/// Add. A key a step is missing is pasted in the banner over the steps (<see cref="MissingKeysBanner"/>), so its
/// row stays closed.
/// </summary>
public sealed class ProvidersPage : PageBase
{
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly SettingsWindow _window;
    private readonly List<ProviderRow> _rows = new();
    /// <summary>The rows open now: none when the page opens (a key a step is missing is the banner's to ask for, WO-181).</summary>
    private readonly HashSet<ProviderId> _expanded = [];
    /// <summary>Shown since the page opened, so a provider whose key was just cleared doesn't vanish under the pointer.</summary>
    private readonly HashSet<ProviderId> _shown;
    /// <summary>
    /// Each listed provider's place on the page, holding its row or its "Removed … · Undo" notice (WO-79): a removal, its
    /// Undo or its time running out swaps only that place's content, so a field being typed in elsewhere on the page keeps
    /// its focus and caret.
    /// </summary>
    private readonly Dictionary<ProviderId, Border> _slots = new();
    /// <summary>The providers whose place shows the removed notice now.</summary>
    private readonly HashSet<ProviderId> _drawnPending = new();
    private BoundedList? _list;
    private CardSection? _section;
    /// <summary>More providers' row and what it opens; null while every provider is on the page.</summary>
    private FoldGroup? _more;
    /// <summary>
    /// Add provider's list, folded by default; a landing on its row opens it. Open in the crowded snapshot, so CI sees the bounded list. As macOS.
    /// </summary>
    private bool _addOpen = UISnapshots.CrowdedProviders.Count > 0;

    /// <summary>What the "?" by AI providers' title says (WO-100): how the providers' keys work, under the steps that use them.</summary>
    internal static string Help => L("填写 API Key。语音转文字和文字整理可以使用不同的服务商。",
                                                                                     "Add API keys. Speech to text and clean-up can use different providers.")
                                                                                   + "\n\n" + L("「服务商」列出在用和设置过的服务商：展开可以填写 Key 和接口地址、测试或移除。其余的在「添加服务商」里。",
                                                                                                "Providers lists the ones you use or set up: open one to enter its key and address, test it or remove it. The rest are under Add provider.")
                                                                                   + "\n\n" + L("Key 只保存在这台电脑上，存放在 Windows 凭据管理器里。",
                                                                                                "Keys stay on this PC, in Windows Credential Manager.");

    public ProvidersPage(SettingsWindow window) : base(SettingsPage.AI, embedded: true)
    {
        _window = window;
        // The crowded snapshot (WO-51) lists more as if they'd been added; nothing is saved.
        _shown = ProviderIdExtensions.All.Where(_settings.IsSetUp).Concat(UISnapshots.CrowdedProviders).ToHashSet();
        Render();
        _settings.PropertyChanged += OnSettingsChanged;
        InstallUndoKeys();
    }

    /// <summary>
    /// Ctrl+Z on the page brings back the provider removed last while its Undo stands (WO-79), as the notice's Undo does.
    /// A text box with the focus keeps Ctrl+Z for its own typing; a held Ctrl+Z undoes once.
    /// </summary>
    private void InstallUndoKeys() => PageUndoKeys.Attach(this, () => _settings.NewestPendingRemoval is not null, () =>
    {
        if (_settings.NewestPendingRemoval is not { } newest) return;
        _shown.Add(newest);
        _settings.UndoRemoval(newest);
    });

    protected override void OnClosed() => _settings.PropertyChanged -= OnSettingsChanged;

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e) =>
        DispatcherQueue.TryEnqueue(() =>
        {
            // A removal, its Undo or its time running out (WO-71): the notice comes or goes, in the provider's place only
            // (WO-79), not the whole page.
            if (e.PropertyName == "PendingRemovals") ApplyRemovals();
            else _rows.ForEach(r => r.RefreshHeader());
        });

    private static string Title => L("服务商", "Providers");
    private static string MoreTitle => L("添加服务商", "Add provider");

    /// <summary>The row's name in 3.x, which search and older links may still say.</summary>
    internal static string? RowNow(string section, string? row) =>
        section == Title && row == L("更多服务商", "More providers") ? MoreTitle : row;

    /// <summary>More providers' line while it's closed: a local one and the first two cloud ones ("Ollama · OpenAI · Groq · …").</summary>
    private static string MoreSummary(List<ProviderId> ids)
    {
        var names = ids.Where(id => id.Group() == ProviderGroup.Local).Take(1).Concat(ids.Where(id => id.Group() != ProviderGroup.Local))
            .Take(3).Select(id => id.DisplayName()).ToList();
        if (ids.Count > names.Count) names.Add("…");
        return string.Join(ListLine.ItemSeparator, names);
    }

    /// <summary>A provider list's search field's placeholder (WO-51).</summary>
    private static string SearchPrompt => L("搜索服务商", "Search providers");

    /// <summary>What a list's search field finds a provider by: its name, what it does and its identifier (as macOS).</summary>
    private static string SearchText(ProviderId id) => $"{id.DisplayName()} {GroupTitle(id.Group())} {id.RawValue()}";

    /// <summary>
    /// A landing on a provider with a key (the provider's name as the section) opens its row first, and lists it if it
    /// isn't yet; the landing then finds its name. One whose key a step misses is the banner's
    /// (<see cref="ModelsPage.LandOnMissingKey"/>). On More providers (search, Add provider), its fold opens.
    /// </summary>
    protected override bool RevealForLanding(string section, string? row)
    {
        if (section == Title && row == MoreTitle && _more is { IsOpen: false })
        {
            _more.IsOpen = true;
            return true;
        }
        if (row != null || ProviderIdExtensions.All.Cast<ProviderId?>().FirstOrDefault(p => p!.Value.DisplayName() == section) is not { } id) return false;
        if (_shown.Contains(id) && _expanded.Contains(id)) return false;
        _shown.Add(id);
        _expanded.Add(id);
        Render();
        return true;
    }

    /// <summary>
    /// OpenRouter always (the one we recommend), then every provider set up or shown since the page opened, and those just
    /// removed whose Undo still stands, in their place (WO-71); the local ones after the cloud ones.
    /// </summary>
    private List<ProviderId> Listed() => ProviderIdExtensions.All
        .Where(p => p == ProviderId.OpenRouter || _shown.Contains(p) || _settings.IsSetUp(p) || _settings.IsPendingRemoval(p)
                    || UISnapshots.RemovedProvider == p)
        .OrderBy(p => p.Group() == ProviderGroup.Local)
        .ToList();

    /// <summary>The providers not on the page yet: those on this computer or your own server first, then by what they do.</summary>
    private static List<ProviderId> Available(List<ProviderId> listed) => new[] { ProviderGroup.Local, ProviderGroup.Both, ProviderGroup.Chat, ProviderGroup.Speech }
        .SelectMany(group => ProviderIdExtensions.All.Where(p => p.Group() == group && !listed.Contains(p)))
        .ToList();

    private void Render(ProviderId? focus = null)
    {
        Body.Children.Clear();
        _rows.Clear();
        _slots.Clear();
        _drawnPending.Clear();
        var listed = Listed();

        // WO-51: every list on the page scrolls inside its panel past a few rows, with a search field over it, so the page
        // keeps its proportions however many providers there are. Yours open in place: room for one open (as macOS).
        var section = new CardSection { Title = Title, Help = Help };
        _section = section;
        var list = new BoundedList(SearchPrompt, BoundedList.TallMaxHeight);
        _list = list;
        foreach (var id in listed)
        {
            var slot = Slot(id, focus);
            list.Add(slot, SearchText(id));
            if (focus == id) list.Reveal(slot);
        }
        list.Add(OnDeviceRow(), L("本机", "On-device") + " " + GroupTitle(ProviderGroup.Local));
        section.Body.Add(list);
        _more = null;
        ShowMore(Available(listed));
        var columns = new SheetColumns();
        columns.Left.Add(section);
        UseColumns(columns);
    }

    /// <summary>
    /// The providers not on the page yet, folded under one row that names a few (WO-181): those on this computer or your own
    /// server under their name, then the cloud ones under theirs, a row each with Add. None when every
    /// provider is on the page.
    /// </summary>
    private void ShowMore(List<ProviderId> available)
    {
        if (_more != null) _section?.Body.Remove(_more);
        _more = null;
        if (available.Count == 0) return;
        var list = new BoundedList(SearchPrompt);
        void Add(string heading, List<ProviderId> ids)
        {
            if (ids.Count == 0) return;
            // Found by the search whenever one of the providers under it is.
            list.Add(ListHeading(heading), string.Join(" ", ids.Select(SearchText)));
            // WO-215: made as they come near what can be seen.
            foreach (var id in ids) list.Add(new BoundedList.LazyRow(id.RawValue(), "", AddRowHeight, _ => AddRow(id)), SearchText(id));
        }
        Add(GroupTitle(ProviderGroup.Local), available.Where(p => p.Group() == ProviderGroup.Local).ToList());
        Add(L("在线服务商", "Online"), available.Where(p => p.Group() != ProviderGroup.Local).ToList());
        // 4.4: what there is to add on the right, in one line, not under the title.
        var names = Ui.Text(MoreSummary(available), TextRole.Detail, Sheet.SecondaryBrush);
        names.TextTrimming = TextTrimming.CharacterEllipsis;
        names.VerticalAlignment = VerticalAlignment.Center;
        var more = new FoldGroup(new CardRow { Title = MoreTitle }, control: new ContentControl { Content = names, IsTabStop = false, VerticalAlignment = VerticalAlignment.Center },
                                 // 4.5: a "+" in the marks' column, as the providers' glyph marks.
                                 mark: ProviderMark.GlyphTile(Glyphs.Add, MarkSide));
        more.Add(list);
        more.IsOpen = _addOpen;
        more.OpenChanged = open => _addOpen = open;
        _more = more;
        _section?.Body.Add(more);
    }

    /// <summary>About how tall a provider's row under Add provider is, until it's made.</summary>
    private const double AddRowHeight = 52;

    /// <summary>The name of the providers under it, in Add provider's list.</summary>
    private static TextBlock ListHeading(string text)
    {
        var heading = Ui.Text(text, TextRole.Detail, Sheet.SecondaryBrush);
        heading.Margin = new Thickness(0, Space.M, 0, Space.XS);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3);
        return heading;
    }

    /// <summary>
    /// A listed provider's place: its row, or its removed notice while its Undo stands. The
    /// <c>providers-removed-&lt;lang&gt;.png</c> snapshot draws the notice for a provider nothing has removed.
    /// </summary>
    private Border Slot(ProviderId id, ProviderId? focus)
    {
        var pending = _settings.IsPendingRemoval(id);
        var notice = pending || UISnapshots.RemovedProvider == id;
        var slot = new Border { Child = notice ? RemovedRow(id) : (UIElement)Row(id, focus) };
        if (pending) _drawnPending.Add(id);
        _slots[id] = slot;
        return slot;
    }

    /// <summary>Puts <paramref name="content"/> in <paramref name="slot"/>, in the sheet's look, letting go of the row it held.</summary>
    private void Swap(Border slot, UIElement content)
    {
        if (slot.Child is ProviderRow old) _rows.Remove(old);
        slot.Child = content;
        CardRow.UseSheetLook(content);
    }

    /// <summary>
    /// A removal, its Undo or its time running out, in place (WO-79): only the provider's own place changes, and More
    /// providers when one goes back under it. A removal this page didn't draw draws the page again.
    /// </summary>
    private void ApplyRemovals()
    {
        if (ProviderIdExtensions.All.Any(p => _settings.IsPendingRemoval(p) && !_slots.ContainsKey(p)))
        {
            Render();
            return;
        }
        var expired = false;
        foreach (var (id, slot) in _slots.ToList())
        {
            var pending = _settings.IsPendingRemoval(id);
            if (pending == _drawnPending.Contains(id)) continue;
            // The focus stays in the provider's place (WO-83): on the notice's Undo after Remove, on the row after Undo
            // (or Ctrl+Z on the page), instead of falling back to the sidebar.
            var how = UndoFoot.HowFocused(null, XamlRoot);
            if (pending)
            {
                var hadFocus = UndoFoot.IsFocusWithin(slot, XamlRoot);
                var notice = RemovedRow(id);
                Swap(slot, notice);
                _drawnPending.Add(id);
                if (hadFocus && notice.Children.Count > 0 && notice.Children[0] is UndoNote note) UndoFoot.FocusWhenReady(note.UndoButton, how);
                continue;
            }
            _drawnPending.Remove(id);
            if (id == ProviderId.OpenRouter || _shown.Contains(id) || _settings.IsSetUp(id))
            {
                // Undone: the row again, as it was.
                var pageHadFocus = UndoFoot.IsFocusWithin(this, XamlRoot);
                var restored = Row(id, null);
                Swap(slot, restored);
                if (pageHadFocus) UndoFoot.FocusFirstInside(restored, how);
                continue;
            }
            // Its Undo ran out: the notice goes, and the provider is offered under Add provider again.
            _slots.Remove(id);
            expired = true;
            _list?.Remove(slot);
        }
        if (expired) ShowMore(Available(Listed()));
    }

    private ProviderRow Row(ProviderId id, ProviderId? focus)
    {
        var row = new ProviderRow(id, _expanded.Contains(id),
            expanded =>
            {
                if (expanded) _expanded.Add(id); else _expanded.Remove(id);
            },
            () =>
            {
                // Stays open, so Undo brings it back as it was; the page is drawn again as the removal is announced
                // (PendingRemovals), with the notice in the row's place.
                _shown.Remove(id);
                UndoNotes.Announce(this, RemovedText(id));
            },
            focusKey: focus == id);
        _rows.Add(row);
        return row;
    }

    /// <summary>"Removed “OpenRouter”", the app's one wording (WO-78).</summary>
    private static string RemovedText(ProviderId id) => UndoNotes.Removed(id.DisplayName());

    /// <summary>
    /// A provider just removed (WO-71), in its row's place for <see cref="PendingRemovals.UndoWindow"/> (10 s): the app's
    /// one Undo look (<see cref="UndoNote"/>, WO-78), "Removed “OpenRouter” · Undo", the arrow in the marks' column so the
    /// message starts where the names do. Undo brings the provider back with its key and address (nothing saved had
    /// changed); then it goes. As macOS' <c>RemovedProviderRow</c>.
    /// </summary>
    private Grid RemovedRow(ProviderId id)
    {
        var note = new UndoNote(RemovedText(id), () =>
        {
            _shown.Add(id);
            _settings.UndoRemoval(id);
        }, iconWidth: MarkSide, iconGap: Space.M) { VerticalAlignment = VerticalAlignment.Center };
        return new Grid { MinHeight = Sheet.RowMinHeight, Padding = new Thickness(0, Space.S, 0, Space.S), Children = { note } };
    }

    /// <summary>A row's mark: a provider's monogram (or the on-device glyph) at a sheet row's size (round 11).</summary>
    internal const double MarkSide = 28;

    /// <summary>A mark, a name and the line under it, and what goes at the row's end: the shape of every row on this page.</summary>
    internal static Grid RowGrid(FrameworkElement mark, string name, TextBlock line, params FrameworkElement[] trailing)
    {
        var grid = new Grid { ColumnSpacing = Space.M, MinHeight = Sheet.RowMinHeight, Padding = new Thickness(0, Space.S, 0, Space.S) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mark.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(mark, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        grid.Children.Add(mark);
        var title = Ui.Text(name, TextRole.RowTitle, Sheet.PrimaryBrush);
        // Up to two lines (WO-63): German captions were cut at the default size.
        line.TextWrapping = TextWrapping.Wrap;
        line.MaxLines = 2;
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        // 4.4: an empty line takes no room, so the row is one line.
        if (string.IsNullOrEmpty(line.Text)) line.Visibility = Visibility.Collapsed;
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, line } };
        Grid.SetColumn(texts, 1);
        grid.Children.Add(texts);
        for (var i = 0; i < trailing.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            trailing[i].VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(trailing[i], 2 + i);
            grid.Children.Add(trailing[i]);
        }
        return grid;
    }

    /// <summary>
    /// On-device recognition, last of the providers listed: the model on this PC, no key and no provider to set up. It says
    /// whether speech to text uses it, and its link goes up the page to where it's chosen (Speech to text › Where it runs).
    /// </summary>
    private Button OnDeviceRow()
    {
        var name = L("本机", "On-device");
        // 4.4: a line only while speech to text uses it; what it is otherwise is the tooltip.
        var about = L("免费、离线，但不如云端模型准确。", "Free and offline; less accurate than cloud models.");
        var line = Ui.Text(_settings.SpeechEngine == SpeechEngine.OnDevice ? L("用于语音转文字", "Used for speech to text") : "",
                           TextRole.Detail, Sheet.SecondaryBrush);
        var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Regular, Sheet.SecondaryBrush);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(chevron, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        // The whole row leads there, as the others open (4.0).
        var row = new Button
        {
            Content = RowGrid(ProviderMark.GlyphTile(Glyphs.Drive, MarkSide), name, line, chevron),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = Card.Radius,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(row, name);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(row, ModelsPage.WhereTitle);
        ToolTipService.SetToolTip(row, about + "\n" + ModelsPage.WhereTitle);
        row.Click += (_, _) => _window.Land(new SettingsAnchor(SettingsPage.AI, L("语音转文字", "Speech to text"), ModelsPage.WhereTitle));
        return row;
    }

    /// <summary>
    /// A provider not set up yet (round 11: a sheet's row in place of round 9's tile), as macOS' <c>AddProviderRow</c>: its
    /// mark, its name, what it does under it, and Add at its end. The whole row is the button and Add is quiet text that
    /// brightens under the pointer (round 11a N1: no column of filled pills beside the coloured marks).
    /// </summary>
    private Button AddRow(ProviderId id)
    {
        var line = Ui.Text(AddLine(id), TextRole.Detail, Sheet.SecondaryBrush);
        var plus = Ui.Icon(Glyphs.Add, IconSize.Small, Sheet.SecondaryBrush);
        plus.VerticalAlignment = VerticalAlignment.Center;
        var text = Ui.Text(L("添加", "Add"), TextRole.RowTitle, Sheet.SecondaryBrush);
        text.VerticalAlignment = VerticalAlignment.Center;
        var action = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, Children = { plus, text } };
        var row = new Button
        {
            Content = RowGrid(ProviderMark.Make(id, MarkSide), id.DisplayName(), line, action),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = Card.Radius,
        };
        row.PointerEntered += (_, _) => plus.Foreground = text.Foreground = Sheet.PrimaryBrush;
        row.PointerExited += (_, _) => plus.Foreground = text.Foreground = Sheet.SecondaryBrush;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(row, L($"添加 {id.DisplayName()}", $"Add {id.DisplayName()}"));
        row.Click += (_, _) => Add(id);
        return row;
    }

    /// <summary>What a provider not set up yet does: its group for a cloud one; under On this computer, where it runs.</summary>
    private static string AddLine(ProviderId id)
    {
        if (id.IsLocal()) return L("运行在这台电脑上，不需要 API Key", "Runs on this computer; no API key needed");
        if (id.Group() == ProviderGroup.Local) return L("任何兼容 OpenAI 接口的服务", "Any OpenAI-compatible server");
        return GroupTitle(id.Group());
    }

    private void Add(ProviderId id)
    {
        _settings.AddProvider(id);
        _shown.Add(id);
        _expanded.Add(id);
        // Into its section, open, its key field ready to paste into.
        Render(focus: id);
    }

    /// <summary>What the providers of this group do, and the heading of the local ones.</summary>
    internal static string GroupTitle(ProviderGroup group) => group switch
    {
        ProviderGroup.Both => L("语音转文字和文字整理", "Speech to text and clean-up"),
        ProviderGroup.Chat => L("文字整理", "Clean-up"),
        ProviderGroup.Speech => L("语音转文字", "Speech to text"),
        _ => L("本机或自建服务", "On this computer or a self-hosted server"),
    };
}

/// <summary>
/// A provider set up (round 11 §4), as macOS' <c>ProviderRow</c>: a sheet's row that opens and closes as a whole, its
/// mark, its name, what it's used for under it, where it stands at its end and the fold's chevron;
/// open, its key, its address and a row of actions (where to get a key, the test's result, Remove, Test) set in under it
/// as a fold's rows are (<see cref="Sheet.FoldIndent"/>), a hairline on top of each.
/// </summary>
internal sealed class ProviderRow : UserControl
{
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly ProviderId _id;
    /// <summary>The line under the name: what the provider is used for now, or else what it can do here.</summary>
    private readonly TextBlock _usage = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);
    /// <summary>Where it stands: Recommended, Add key, Not set, Failing, Key set or No key.</summary>
    private readonly ContentPresenter _status = new() { VerticalAlignment = VerticalAlignment.Center };
    /// <summary>The last test failed: Failing until a test passes.</summary>
    private bool _failing;

    private readonly FontIcon _chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Regular, Sheet.SecondaryBrush);
    private readonly Button _toggle = new();
    private readonly StackPanel _details = new() { Padding = new Thickness(Sheet.FoldIndent, 0, 0, 0) };
    /// <summary>The link to the provider's keys (or what it needs instead), the test's result, Remove and Test.</summary>
    private readonly Grid _footer = new()
    {
        MinHeight = Sheet.RowMinHeight,
        Padding = new Thickness(0, Space.XS, 0, Space.XS),
        ColumnSpacing = Sheet.ControlGap,
        ColumnDefinitions =
        {
            new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            new ColumnDefinition { Width = GridLength.Auto },
            new ColumnDefinition { Width = GridLength.Auto },
        },
        RowDefinitions = { new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }, new RowDefinition { Height = GridLength.Auto } },
    };
    private readonly Button _reset = new();
    /// <summary>The address's field: across both columns of its row's end while Reset is hidden, as macOS draws it.</summary>
    private TextBox? _url;
    /// <summary>The address's field with its at-rest face over it (<see cref="AddressFace"/>): what takes the row's columns.</summary>
    private Grid? _urlCell;
    /// <summary>The key's field.</summary>
    private PasswordBox? _key;
    /// <summary>The address's row with its field, and the closed one that says it's the standard one (WO-181).</summary>
    private CardRow? _address;
    private Button? _standardAddress;
    private bool _addressOpen;
    private readonly Button _test = new();
    private readonly Button _remove;
    private readonly Action<bool> _onExpanded;
    /// <summary>What the test found, on a line of its own under the actions (4.0: the card is half as wide), so it's whole.</summary>
    private readonly Grid _testResult = new()
    {
        ColumnSpacing = Space.XS, Margin = new Thickness(0, Space.XS, 0, Space.S), Visibility = Visibility.Collapsed,
        ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) } },
    };
    /// <summary>Shown while Credential Manager refuses the key, which then only lasts until the app quits.</summary>
    private readonly TextBlock _keyError = Ui.Text(KeyNotSaved, TextRole.Detail, foreground: Palette.Brush(Tint.Red), wrap: true);
    private bool _expanded;
    private bool _testing;

    /// <summary>What's said while Credential Manager refuses a key, here and in the banner (<see cref="MissingKeysBanner"/>).</summary>
    internal static string KeyNotSaved => L("无法保存到 Windows 凭据管理器，应用退出后需要重新填写这个 Key",
                                            "Couldn't save to Windows Credential Manager; you'll need to enter this key again after the app quits");

    public ProviderId Id => _id;

    /// <param name="onExpanded">Told when the row is opened or closed, so the page keeps it that way when it's rebuilt.</param>
    /// <param name="onRemoved">Called once Remove has taken the provider off the page.</param>
    /// <param name="focusKey">The provider was just added: its key field takes the focus once the row is in the window.</param>
    public ProviderRow(ProviderId id, bool expanded, Action<bool> onExpanded, Action onRemoved, bool focusKey = false)
    {
        _id = id;
        _expanded = expanded;
        _onExpanded = onExpanded;

        // The header: the whole row toggles it, a sheet's row with the provider's mark.
        _chevron.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(_chevron, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        _toggle.Content = ProvidersPage.RowGrid(ProviderMark.Make(id, ProvidersPage.MarkSide), id.DisplayName(), _usage, _status, _chevron);
        _toggle.HorizontalAlignment = HorizontalAlignment.Stretch;
        _toggle.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _toggle.Padding = new Thickness(0);
        _toggle.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        _toggle.BorderThickness = new Thickness(0);
        _toggle.CornerRadius = Card.Radius;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_toggle, id.DisplayName());
        _toggle.Click += (_, _) =>
        {
            _expanded = !_expanded;
            _onExpanded(_expanded);
            UpdateExpansion();
        };

        // Undo stands for 10 s in the row's place, and only then is the key deleted (WO-71).
        _remove = Sheet.Link(L("移除", "Remove"), () =>
        {
            if (_settings.IsInUse(_id)) return;
            if (_settings.RemoveProvider(_id)) onRemoved();
        });
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_remove, L("10 秒内可以撤销", "Can be undone for 10 seconds"));
        BuildDetails(focusKey);
        Content = new StackPanel { Children = { _toggle, _details } };
        RefreshHeader();
        UpdateExpansion();
    }

    private void UpdateExpansion()
    {
        _details.Visibility = _expanded ? Visibility.Visible : Visibility.Collapsed;
        _chevron.RenderTransform = new RotateTransform { Angle = _expanded ? 90 : 0 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(_toggle, _expanded ? L("已展开", "Expanded") : L("已收起", "Collapsed"));
    }

    /// <summary>A status that needs noticing (Add key, Failing): the sheet's status in the state's colour.</summary>
    private static StackPanel Tinted(string text, string glyph, Brush brush)
    {
        var icon = Ui.Icon(glyph, IconSize.Regular, brush, filled: true);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var label = Ui.Text(text, TextRole.RowTitle, brush);
        label.VerticalAlignment = VerticalAlignment.Center;
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = Space.XS, VerticalAlignment = VerticalAlignment.Center, Children = { icon, label } };
    }

    public void RefreshHeader()
    {
        // What it's used for, as the tooltip (4.4: the row is one line; the steps at the page's top name the provider);
        // the key's last four stand in the status (round 11a M1: "✓ Key …a1b2").
        _usage.Text = "";
        _usage.Visibility = Visibility.Collapsed;
        ToolTipService.SetToolTip(_toggle, UsageLine());
        if (!_settings.IsConfigured(_id))
        {
            // OpenRouter, the default, until it has a key or the user adds it: it counts as set up while a step uses it,
            // so IsSetUp never let this show. Add key is for a provider that needs a key and has none.
            if (_id == ProviderId.OpenRouter && _settings.ApiKey(_id).Length == 0 && !_settings.AddedProviders.Contains(_id.RawValue()))
                _status.Content = Sheet.Status(L("推荐", "Recommended"), check: false);
            else if (_id.RequiresKey())
                // Amber only while a step uses it (WO-181): one just added isn't a problem.
                _status.Content = MissingKeys.Used(_settings).Contains(_id)
                    ? Tinted(L("去填写", "Add key"), Glyphs.Warning, Brand.WarningBrush)
                    : Sheet.Status(L("去填写", "Add key"), check: false);
            else
                _status.Content = Sheet.Status(L("未配置", "Not set"), check: false);
        }
        else if (_failing)
        {
            _status.Content = Tinted(UiLines.Failing, Glyphs.ErrorBadge, Palette.Brush(Tint.Red));
        }
        else
        {
            var tail = _id.RequiresKey() ? ProviderKey.Tail(_settings.ApiKey(_id)) : null;
            var status = Sheet.Status(tail is { } t ? L($"Key {t}", $"Key {t}")
                                      : _id.RequiresKey() ? L("已填写 Key", "Key set") : L("不用 Key", "No key"));
            if (tail != null) Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(status, L("已填写 Key", "Key set"));
            _status.Content = status;
        }
        var resetShown = _id != ProviderId.Custom && _settings.BaseUrl(_id) != _id.DefaultBaseUrl();
        _reset.Visibility = resetShown ? Visibility.Visible : Visibility.Collapsed;
        if (_urlCell != null) Grid.SetColumnSpan(_urlCell, resetShown ? 1 : 2);
        ShowAddress();
        ShowSavedKey();
        _test.IsEnabled = !_testing && _settings.Endpoint(_id) != null;
        // A provider a step uses stays: switch the step to another one first.
        var inUse = _settings.IsInUse(_id);
        // OpenRouter stays listed: with nothing set up there's nothing to remove.
        _remove.IsEnabled = !inUse && _settings.IsSetUp(_id);
        ToolTipService.SetToolTip(_remove, inUse
            ? L("正在使用，先在上面换成别的服务商", "In use: choose another provider above first")
            : L("移除这个服务商和它的 API Key", "Removes this provider and its API key"));
    }

    /// <summary>
    /// The address has its field for a server of the user's own always, for any other once it's opened or isn't the
    /// standard one; until then one closed row, "Address: standard ›" (WO-181).
    /// </summary>
    private void ShowAddress()
    {
        if (_address == null || _standardAddress == null) return;
        var field = _id.Group() == ProviderGroup.Local || _addressOpen || _settings.BaseUrl(_id) != _id.DefaultBaseUrl();
        _address.Visibility = field ? Visibility.Visible : Visibility.Collapsed;
        _standardAddress.Visibility = field ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// A key pasted in the banner (WO-181) shows in the row's field too, unless it's being typed in. Never an empty one over
    /// a key: while a removal waits for its Undo the saved key reads as none, and clearing the field would forget it.
    /// </summary>
    private void ShowSavedKey()
    {
        if (_key == null || _key.FocusState != FocusState.Unfocused) return;
        var saved = _settings.SavedApiKey(_id);
        if (saved.Length > 0 && _key.Password.Trim() != saved) _key.Password = saved;
    }

    /// <summary>"Address: standard ›" for a provider with an address of its own: a click opens its field.</summary>
    private Button StandardAddressRow()
    {
        var text = Ui.Text(L("接口地址：标准", "Address: standard"), TextRole.RowTitle, Sheet.PrimaryBrush);
        text.VerticalAlignment = VerticalAlignment.Center;
        var chevron = Ui.Icon(Glyphs.ChevronRight, IconSize.Regular, Sheet.SecondaryBrush);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(chevron, 1);
        var row = new Button
        {
            Content = new Grid
            {
                MinHeight = Sheet.RowMinHeight,
                ColumnSpacing = Space.M,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                    new ColumnDefinition { Width = GridLength.Auto },
                },
                Children = { text, chevron },
            },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = Card.Radius,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(row, text.Text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(row, L("已收起", "Collapsed"));
        ToolTipService.SetToolTip(row, _id.DefaultBaseUrl());
        row.Click += (_, _) =>
        {
            _addressOpen = true;
            ShowAddress();
            // The field is laid out for the first time: it can't take the focus before that.
            UpdateLayout();
            _url?.Focus(FocusState.Programmatic);
        };
        return row;
    }

    private string UsageLine()
    {
        var stt = _settings.SttProvider == _id;
        var chat = _settings.PolishEnabled && _settings.PolishProvider == _id;
        if (stt && chat) return L("用于语音转文字和文字整理", "Used for speech to text and clean-up");
        if (stt) return L("用于语音转文字", "Used for speech to text");
        if (chat) return L("用于文字整理", "Used for clean-up");
        if (_id.SupportsStt() && _id.SupportsChat()) return L("可用于语音转文字和文字整理", "Can do speech to text and clean-up");
        return _id.SupportsStt() ? L("仅语音转文字", "Speech to text only") : L("仅文字整理", "Clean-up only");
    }

    /// <summary>A field at a row's end on the sheet (round 11 §2): its fill from the page's resources, 26 tall, the row's text size.</summary>
    internal static void ShapeField(Control field)
    {
        field.HorizontalAlignment = HorizontalAlignment.Stretch;
        field.MinWidth = 0;
        field.MinHeight = Sheet.ControlHeight;
        field.Height = Sheet.ControlHeight;
        field.CornerRadius = new CornerRadius(Sheet.ControlRadius);
        field.Padding = new Thickness(Space.S, 2, Space.S, 2);
        field.FontSize = Ui.SizeOf(TextRole.RowTitle);
        field.VerticalContentAlignment = VerticalAlignment.Center;
    }

    /// <summary>
    /// The address field with its value drawn over it at rest, cut with an ellipsis where it doesn't fit (round 13a: in
    /// German at the narrow width a TextBox clipped "…/api/v1" mid-glyph). The field's own text is clear while it hasn't
    /// the focus (its pointer-over colour too) and comes back with it, so a click edits as ever; the face lets clicks
    /// through and isn't read by Narrator (the field is). The whole address in the tooltip. As macOS' address row.
    /// </summary>
    private static Grid AddressFace(TextBox url)
    {
        var face = Ui.Text("", TextRole.Detail, Sheet.PrimaryBrush);
        face.FontFamily = url.FontFamily;
        face.TextTrimming = TextTrimming.CharacterEllipsis;
        face.TextWrapping = TextWrapping.NoWrap;
        face.VerticalAlignment = VerticalAlignment.Center;
        face.IsHitTestVisible = false;
        // At the field's text inset: its 1 px border, then its padding.
        face.Margin = new Thickness(url.Padding.Left + 1, 0, url.Padding.Right + 1, 0);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(face, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        url.Resources["TextControlForegroundPointerOver"] = clear;
        var focused = false;
        void Show()
        {
            var atRest = !focused && url.Text.Length > 0;
            face.Text = url.Text;
            face.Visibility = atRest ? Visibility.Visible : Visibility.Collapsed;
            if (atRest) url.Foreground = clear;
            else url.ClearValue(Control.ForegroundProperty);
            ToolTipService.SetToolTip(url, url.Text.Length > 0 ? url.Text : null);
        }
        url.GotFocus += (_, _) => { focused = true; Show(); };
        url.LostFocus += (_, _) => { focused = false; Show(); };
        url.TextChanged += (_, _) => Show();
        Show();
        return new Grid { Children = { url, face } };
    }

    /// <summary>
    /// The key field with a saved key drawn over it at rest (WO-71): "•••• 3f9a" (<see cref="KeyMask"/>) in the text colour
    /// and a Saved check at its end, never the key itself nor a row of dots that reads as one. The field's own dots are
    /// clear while it hasn't the focus and come back with it, so a click edits as ever; the face lets clicks through and
    /// isn't read by Narrator (the field is, its help text saying a key is saved). With none saved the empty field shows
    /// its placeholder, "Paste your API key". As macOS' saved-key face.
    /// </summary>
    private static Grid SavedKeyFace(PasswordBox key)
    {
        var masked = Ui.Text("", TextRole.RowTitle, Sheet.PrimaryBrush);
        masked.TextWrapping = TextWrapping.NoWrap;
        masked.TextTrimming = TextTrimming.CharacterEllipsis;
        masked.VerticalAlignment = VerticalAlignment.Center;
        var savedText = L("已保存", "Saved");
        var saved = Sheet.Status(savedText);
        var face = new Grid
        {
            ColumnSpacing = Space.S,
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            // At the field's text inset: its 1 px border, then its padding.
            Margin = new Thickness(key.Padding.Left + 1, 0, key.Padding.Right + 1, 0),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        face.Children.Add(masked);
        Grid.SetColumn(saved, 1);
        face.Children.Add(saved);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(face, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        key.Resources["TextControlForegroundPointerOver"] = clear;
        var focused = false;
        void Show()
        {
            var text = KeyMask.Masked(key.Password);
            var atRest = !focused && text != null;
            masked.Text = text ?? "";
            face.Visibility = atRest ? Visibility.Visible : Visibility.Collapsed;
            if (atRest) key.Foreground = clear;
            else key.ClearValue(Control.ForegroundProperty);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(key, text != null ? savedText : "");
            ToolTipService.SetToolTip(key, atRest ? L("点按可更换 Key", "Click to change the key") : null);
        }
        key.GotFocus += (_, _) => { focused = true; Show(); };
        key.LostFocus += (_, _) => { focused = false; Show(); };
        key.PasswordChanged += (_, _) => Show();
        Show();
        return new Grid { Children = { key, face } };
    }

    /// <summary>
    /// A row's end as macOS' <c>wideColumn()</c> draws it: the field in a star column, its button (Paste, Reset) in an Auto
    /// one, the whole the wide column's width (<see cref="ColumnWidth.FollowRow"/>), so the key's field and the address's
    /// end at one x and the address runs to the edge while Reset is hidden (round 11a M3). The address's is wider where the
    /// row has room (<paramref name="maximum"/>, <paramref name="reserve"/>; WO-63).
    /// </summary>
    private static Grid FieldEnd(FrameworkElement field, Button button, double maximum = ColumnWidth.Wide, double reserve = -1)
    {
        var grid = new Grid
        {
            ColumnSpacing = Sheet.ControlGap,
            Width = ColumnWidth.Wide,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        button.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(button, 1);
        grid.Children.Add(field);
        grid.Children.Add(button);
        void Apply(double width)
        {
            if (grid.Width != width) grid.Width = width;
        }
        if (reserve < 0) ColumnWidth.FollowRow(grid, Apply);
        else ColumnWidth.FollowRow(grid, Apply, maximum, reserve);
        return grid;
    }

    /// <summary>A hairline on top of a row inside the open provider, from the rows' indent.</summary>
    private void AddDetail(UIElement row)
    {
        _details.Children.Add(new CardDivider { Inset = 0 });
        _details.Children.Add(row);
    }

    private void BuildDetails(bool focusKey)
    {
        // API key: the saved one, so OPENROUTER_API_KEY (used in its place when set) is never shown or saved here.
        var key = new PasswordBox { PlaceholderText = _id.KeyPlaceholder(), Password = _settings.SavedApiKey(_id) };
        ShapeField(key);
        _key = key;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(key, KeyLabel);
        if (focusKey)
        {
            // A provider just added opens with its key field ready to paste into.
            void OnLoaded(object sender, RoutedEventArgs e)
            {
                key.Loaded -= OnLoaded;
                key.Focus(FocusState.Programmatic);
                key.StartBringIntoView();
            }
            key.Loaded += OnLoaded;
        }
        key.PasswordChanged += (_, _) => ShowKeySaved(_settings.SetApiKey(key.Password, _id));
        var paste = new Button { Content = L("粘贴", "Paste") };
        paste.Click += async (_, _) =>
        {
            var content = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
            if (content.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text))
            {
                // PasswordChanged saves it (and shows whether that worked).
                key.Password = (await content.GetTextAsync()).Trim();
            }
        };
        var keyRow = new CardRow
        {
            Title = KeyLabel,
            Subtitle = _id == ProviderId.OpenRouter && AppSettings.OpenRouterKeyFromEnvironment != null
                ? L("正在使用环境变量 OPENROUTER_API_KEY 中的 Key；没有设置这个变量时才用这里保存的 Key",
                    "Using the key in the OPENROUTER_API_KEY environment variable; the key saved here is used when it isn't set")
                : null,
            // The address's width and so its leading edge (WO-71: they had two edges and two widths in one group).
            Trailing = FieldEnd(SavedKeyFace(key), paste, ColumnWidth.Address, ColumnWidth.AddressReserve),
        };
        AddDetail(keyRow);
        _keyError.Margin = new Thickness(0, 0, 0, Space.S);
        _keyError.Visibility = Visibility.Collapsed;
        _details.Children.Add(_keyError);

        // Base URL
        var url = new TextBox
        {
            PlaceholderText = _id == ProviderId.Custom ? "http://localhost:8000/v1" : _id.DefaultBaseUrl(),
            Text = _settings.BaseUrl(_id),
            FontFamily = new FontFamily("Cascadia Mono,Consolas"),
        };
        ShapeField(url);
        // Mono at the detail size, so the address reads no heavier than the key beside it (round 11a N5).
        url.FontSize = Ui.SizeOf(TextRole.Detail);
        _url = url;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(url, UrlLabel);
        url.TextChanged += (_, _) => _settings.SetBaseUrl(url.Text, _id);
        _urlCell = AddressFace(url);
        _reset.Content = L("恢复默认", "Reset");
        _reset.Click += (_, _) =>
        {
            _settings.SetBaseUrl(_id.DefaultBaseUrl(), _id);
            url.Text = _settings.BaseUrl(_id);
        };
        // Typed back to the standard one, it stays a field.
        url.GotFocus += (_, _) => _addressOpen = true;
        _address = new CardRow
        {
            Title = UrlLabel,
            // As wide as the row allows, up to 360 (WO-63): the default address whole from 1180 up. The key's field takes
            // the same width, so the two share their leading edge (WO-71).
            Trailing = FieldEnd(_urlCell, _reset, ColumnWidth.Address, ColumnWidth.AddressReserve),
        };
        _standardAddress = StandardAddressRow();
        ShowAddress();
        AddDetail(new Grid { Children = { _address, _standardAddress } });

        // The actions: link or hint, the test's result, Remove, Test.
        var bottom = _footer;
        if (_id.KeysUrl() is { } keysUrl)
        {
            var link = Sheet.Link(L("获取 API Key", "Get an API key"), () => Process.Start(new ProcessStartInfo(keysUrl) { UseShellExecute = true }));
            link.HorizontalAlignment = HorizontalAlignment.Left;
            ToolTipService.SetToolTip(link, keysUrl);
            bottom.Children.Add(link);
        }
        else
        {
            var hint = Ui.Text(_id.IsLocal()
                                   ? L("运行在这台电脑上，不需要 API Key", "Runs on this computer; no API key needed")
                                   : L("任何兼容 OpenAI 接口的服务：/audio/transcriptions 与 /chat/completions",
                                       "Any OpenAI-compatible server: /audio/transcriptions and /chat/completions"),
                               TextRole.Detail, Sheet.SecondaryBrush, wrap: true);
            hint.VerticalAlignment = VerticalAlignment.Center;
            bottom.Children.Add(hint);
        }
        Grid.SetRow(_testResult, 1);
        Grid.SetColumnSpan(_testResult, 3);
        bottom.Children.Add(_testResult);
        _test.Content = L("测试连接", "Test");
        _test.Click += (_, _) => Test();
        Sheet.Shape(_test);
        ToolTipService.SetToolTip(_test, L("检查 API Key，并测三次往返延迟取中位数", "Checks the API key and times three round trips (median)"));
        _remove.VerticalAlignment = _test.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_remove, 1);
        bottom.Children.Add(_remove);
        Grid.SetColumn(_test, 2);
        bottom.Children.Add(_test);
        AddDetail(bottom);
    }

    private void ShowKeySaved(bool saved) => _keyError.Visibility = saved ? Visibility.Collapsed : Visibility.Visible;

    private static string KeyLabel => L("API Key", "API Key");
    private static string UrlLabel => L("接口地址", "Base URL");

    private async void Test()
    {
        if (_settings.Endpoint(_id) is not { } endpoint) return;
        _testing = true;
        _test.Content = L("测试中…", "Testing…");
        _testResult.Children.Clear();
        _testResult.Visibility = Visibility.Collapsed;
        RefreshHeader();
        (bool Ok, string Text, Tint Tint) result;
        try
        {
            // Three round trips; the median latency shows how quickly this provider answers from here.
            var check = await new ApiClient(endpoint).CheckConnection();
            result = (true, check.Summary, check.Speed switch
            {
                ConnectionCheck.SpeedRating.Fast => Tint.Green,
                ConnectionCheck.SpeedRating.Fine => Tint.Orange,
                _ => Tint.Red,
            });
        }
        catch (Exception error)
        {
            result = (false, ApiException.From(error).Message, Tint.Red);
        }
        _testing = false;
        _failing = !result.Ok;
        _test.Content = L("测试连接", "Test");
        var tint = result.Tint;
        var text = Ui.Text(result.Text, TextRole.Detail, Palette.Brush(tint));
        text.MaxLines = 4;
        text.TextWrapping = TextWrapping.Wrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        ToolTipService.SetToolTip(text, result.Text);
        Grid.SetColumn(text, 1);
        var mark = Ui.Icon(result.Ok ? Glyphs.Completed : Glyphs.ErrorBadge, IconSize.Regular, Palette.Brush(tint), filled: true);
        mark.VerticalAlignment = VerticalAlignment.Top;
        _testResult.Children.Add(mark);
        _testResult.Children.Add(text);
        _testResult.Visibility = Visibility.Visible;
        RefreshHeader();
    }
}

/// <summary>
/// A provider's or a model maker's mark (3.0, the owner's ask): the company's own logo (<see cref="ModelLogo"/>, drawn from
/// LobeHub's MIT icon set by <c>scripts/make_logos.py</c>) on a small neutral tile with a hairline edge, the same tile for
/// every mark so a list of them reads as one. A provider with no logo in the set (Deepgram) has a glyph for what it does
/// (speech, round 13a: "Dg" was the one monogram among real marks), on the same neutral tile; Custom, any server of the user's own, a glyph ("&lt;/&gt;") on it, as On-device has. A model's mark goes
/// by the model's name ("claude-…" is Anthropic's whoever serves it), else its provider's. The same as macOS'
/// <c>ProviderMark</c>.
/// </summary>
internal static class ProviderMark
{
    public static string Letters(ProviderId id) => id switch
    {
        ProviderId.OpenRouter => "OR",
        ProviderId.OpenAI => "OA",
        ProviderId.Groq => "Gq",
        ProviderId.SiliconFlow => "SF",
        ProviderId.DeepSeek => "DS",
        ProviderId.Gemini => "Gm",
        ProviderId.Anthropic => "An",
        ProviderId.Mistral => "Mi",
        ProviderId.XAI => "xA",
        ProviderId.DashScope => "Qw",
        ProviderId.Zhipu => "Zh",
        ProviderId.Moonshot => "Ki",
        ProviderId.Volcengine => "Db",
        ProviderId.Deepgram => "Dg",
        ProviderId.ElevenLabs => "EL",
        ProviderId.Ollama => "Ol",
        ProviderId.LMStudio => "LM",
        _ => "C",
    };

    /// <summary>The provider's own mark, or its letters (or Custom's glyph) where the set has none.</summary>
    public static Border Make(ProviderId id, double size)
    {
        if (ModelLogo.ForProvider(id) is { } logo) return LogoTile(logo, size);
        // Deepgram isn't in the set: a glyph for what it does (speech to text), not "Dg" among real marks (round 13a).
        return id switch
        {
            ProviderId.Custom => GlyphTile(Glyphs.Code, size),
            ProviderId.Deepgram => GlyphTile(Glyphs.Speech, size),
            _ => LetterTile(Letters(id), size),
        };
    }

    /// <summary>A model's mark: its maker's by its name (<see cref="ModelLogo.ForModel"/>), else its provider's.</summary>
    public static Border Make(string model, ProviderId provider, double size) =>
        ModelLogo.ForModel(model) is { } logo ? LogoTile(logo, size) : Make(provider, size);

    /// <summary>The room every mark stands in, <paramref name="size"/> square (4.4: no tile under it; a grey tile behind each logo read as generated).</summary>
    private static Border Tile(double size, UIElement child)
    {
        var tile = new Border
        {
            Width = size,
            Height = size,
            Child = child,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(tile, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return tile;
    }

    /// <summary>
    /// A logo at 62 % of the tile; a one-colour mark (<see cref="ModelLogo.Monochrome"/>) in the theme's ink, from its
    /// light or dark file, again whenever the theme changes.
    /// </summary>
    public static Border LogoTile(string logo, double size)
    {
        var side = Math.Round(size * 0.62);
        var image = new Image { Width = side, Height = side, Stretch = Stretch.Uniform };
        var tile = Tile(size, image);
        void Load()
        {
            var dark = ModelLogo.Monochrome.Contains(logo) && Brand.ThemeOf(tile) == ElementTheme.Dark;
            image.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri($"ms-appx:///Assets/Logos/{logo}{(dark ? "-dark" : "")}.png"))
            {
                DecodePixelWidth = 96,
            };
        }
        Load();
        tile.Loaded += (_, _) => Load();
        tile.ActualThemeChanged += (_, _) => Load();
        return tile;
    }

    /// <summary>A provider's letters, where the set has no logo for it: in the secondary colour on the neutral tile.</summary>
    public static Border LetterTile(string letters, double size)
    {
        var letter = new TextBlock
        {
            Text = letters,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Foreground = Sheet.SecondaryBrush,
            MaxLines = 1,
        };
        Ui.StyleFont(letter, TextRole.Headline);
        letter.FontSize = Math.Round(size * 0.42); // token-exempt: icon (a mark's letters scale with its tile)
        return Tile(size, letter);
    }

    /// <summary>A mark that is a glyph, not letters (Custom, On-device): the glyph in the secondary colour on the neutral tile.</summary>
    public static Border GlyphTile(string glyph, double size) => Tile(size, Ui.Icon(glyph, IconSize.Medium, Sheet.SecondaryBrush));
}

/// <summary>
/// A key as a set-up provider's status shows it, never whole: its last four ("…a1b2"); a short key shows only dots. The
/// same as macOS' <c>ProviderKey</c>.
/// </summary>
internal static class ProviderKey
{
    public static string? Tail(string key)
    {
        var trimmed = key.Trim();
        if (trimmed.Length == 0) return null;
        if (trimmed.Length < 12) return "••••";
        return "…" + trimmed[^4..];
    }
}
