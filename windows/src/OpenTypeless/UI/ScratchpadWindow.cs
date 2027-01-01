using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using OpenTypeless.Input;
using OpenTypeless.Native;
using OpenTypeless.Services;
using TypelessCore;
using Windows.Graphics;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole, icons an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

/// <summary>
/// The Scratchpad: plain-text notes to dictate into when there's no text field to dictate into, where dictations with
/// nowhere to go are kept too (see <see cref="ScratchpadCapture"/>). The notes on the left, the last edited first; the
/// selected one on the right. Closing it only hides it, like the settings window.
/// </summary>
public sealed class ScratchpadWindow : Window
{
    private static ScratchpadWindow? _shared;

    /// <summary>Brings up the Scratchpad (made the first time it's asked for), from the tray panel or its shortcut.</summary>
    public static void Open()
    {
        _shared ??= new ScratchpadWindow(ScratchpadStore.Shared);
        _shared.Show();
    }

    /// <summary>
    /// Brings up the Scratchpad on a new note holding <paramref name="text"/> (an answer to a question asked by voice,
    /// WO-75), saved at once.
    /// </summary>
    public static void OpenWithNote(string text)
    {
        _shared ??= new ScratchpadWindow(ScratchpadStore.Shared);
        _shared.ShowNote(text);
    }

        /// <summary>Closes it, its notes saved, when the app quits.</summary>
    public static void CloseForQuit()
    {
        _shared?.CloseForExit();
        _shared = null;
    }

    /// <summary>
    /// Types <paramref name="text"/> at the editor's cursor (over a selection), when the Scratchpad is in front with the
    /// cursor in its editor. Nothing goes through the clipboard: a paste into this app's own window would only be slower
    /// and less sure. With <paramref name="fit"/>, the spacing and capitals are fitted to the text either side, as for a
    /// paste (see <see cref="InsertionJoiner"/>). False when the editor doesn't have the cursor.
    /// </summary>
    public static bool TryInsert(string text, bool fit, IReadOnlyList<string> vocabulary) =>
        _shared?.Insert(text, fit, vocabulary) ?? false;

    private readonly ScratchpadStore _store;
    private AppLanguage _language;
    private ListView _list = null!;
    private NoteEditor _editor = null!;
    /// <summary>The note's text the editor shows.</summary>
    private string _shown = "";
    private AutoSuggestBox _search = null!;
    private Button _new = null!;
    private TextBlock _newName = null!;
    private TextBlock _noMatch = null!;
    private readonly ScratchpadSearch _index = new();
    /// <summary>What's typed in the search box; only the notes that hold it are listed.</summary>
    private string _query = "";
    /// <summary>Ctrl+F brought the search box up, though there are few notes.</summary>
    private bool _searching;
    /// <summary>The notes' rows by id, with what each says: kept when the list is filtered, and drawn again only when that changes.</summary>
    private readonly Dictionary<string, (ListViewItem Item, string Says)> _rows = [];
    private TextBlock _edited = null!;
    private Button _copy = null!;
    private Button _delete = null!;
    private Grid _note = null!;
    private Grid _head = null!;
    private StackPanel _empty = null!;
    private Grid _undoBar = null!;
    private string? _selectedId;
    /// <summary>The note just deleted, which Undo brings back.</summary>
    private string? _deletedId;
    private bool _allowClose;

    public nint Hwnd { get; }

    public ScratchpadWindow(ScratchpadStore store)
    {
        _store = store;
        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        SystemBackdrop = new MicaBackdrop();
        ExtendsContentIntoTitleBar = true;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = Scaled(600);
            presenter.PreferredMinimumHeight = Scaled(380);
        }
        // 820 × 560, less on a screen whose work area can't hold it, never below the minimum; centred, title bar on screen.
        WindowHelpers.SizeToWorkArea(this, Hwnd, 820, 560, 600, 380);

        // Closing only hides: the window and its notes are kept, like the settings window.
        AppWindow.Closing += (_, e) =>
        {
            if (_allowClose) return;
            e.Cancel = true;
            Hide();
        };
        _store.Changed += OnStoreChanged;
        AppSettings.Shared.PropertyChanged += OnSettingsChanged;
        Build();
        Select(_store.Notes.Notes.FirstOrDefault()?.Id);
    }

    /// <summary>
    /// Brings the window up. Opened anew (<paramref name="startNote"/>), it starts a fresh note at the top (unless the
    /// newest one is still empty), with the cursor in it, ready to dictate.
    /// </summary>
    public void Show(bool startNote = true)
    {
        if (_language != Localization.Resolved) Build();
        if (!AppWindow.IsVisible && startNote)
        {
            _deletedId = null;
            EndSearch();
            var newest = _store.Notes.Notes.FirstOrDefault();
            Select(newest is { IsBlank: true } ? newest.Id : _store.Add());
        }
        else if (_selectedId == null)
        {
            Select(_store.Notes.Notes.FirstOrDefault()?.Id);
        }
        UpdateUndoBar();
        AppWindow.Show();
        Activate();
        ForegroundHelper.Bring(Hwnd);
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, FocusEditor);
    }

    /// <summary>Shows the window on a new note holding <paramref name="text"/>, the cursor in its editor.</summary>
    private void ShowNote(string text)
    {
        if (_language != Localization.Resolved) Build();
        _deletedId = null;
        EndSearch();
        var id = _store.Add();
        _store.SetText(text, id);
        _store.Save();
        Select(id);
        UpdateUndoBar();
        AppWindow.Show();
        Activate();
        ForegroundHelper.Bring(Hwnd);
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, FocusEditor);
    }

        /// <summary>Hides the window; a note never typed in goes, the rest is saved.</summary>
    public void Hide()
    {
        _store.RemoveBlank(null);
        _store.Save();
        _deletedId = null;
        AppWindow.Hide();
    }

    public void CloseForExit()
    {
        _allowClose = true;
        _store.Changed -= OnStoreChanged;
        AppSettings.Shared.PropertyChanged -= OnSettingsChanged;
        _store.Save();
        Close();
    }

    // MARK: - Layout

    private void Build()
    {
        _language = Localization.Resolved;
        Title = L("草稿本", "Scratchpad");

        // The native title bar (WinAppSDK 1.7+), as Notepad's: the app's icon and the window's name, the system's height,
        // drag regions and caption-button insets, dimmed while the window is inactive. Its row is as tall as the control.
        var titleBar = new Microsoft.UI.Xaml.Controls.TitleBar
        {
            Title = this.Title,
            IconSource = new ImageIconSource { ImageSource = new BitmapImage(new Uri("ms-appx:///Assets/AppIcon.png")) },
        };
        var root = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
            },
            ColumnDefinitions =
            {
                // The list 256 wide (round 9 §4.12's 240, WO-122: Segoe's semibold title is wider than macOS', so at 240
                // "Call Sam back about the contract." wrapped in its 216 column), the note's paper beside it.
                new ColumnDefinition { Width = new GridLength(ListWidth) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
        };
        Grid.SetColumnSpan(titleBar, 2);
        root.Children.Add(titleBar);

        var sidebar = Sidebar();
        Grid.SetRow(sidebar, 1);
        root.Children.Add(sidebar);

        var detail = Detail();
        Grid.SetRow(detail, 1);
        Grid.SetColumn(detail, 1);
        root.Children.Add(detail);

        // Ctrl+F anywhere in the window (its search box may not be up yet, so not the box's own accelerator).
        var find = new KeyboardAccelerator { Key = Windows.System.VirtualKey.F, Modifiers = Windows.System.VirtualKeyModifiers.Control };
        find.Invoked += (_, e) =>
        {
            e.Handled = true;
            StartSearch();
        };
        root.KeyboardAccelerators.Add(find);
        root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;

        Content = root;
        SetTitleBar(titleBar);
        RefreshList();
        ShowNote();
    }

    /// <summary>
    /// The notes in day groups, New note over them (WO-185, as macOS' over its sidebar) with the search box beside it, and
    /// Undo after a delete. The window's name is the title bar's alone.
    /// </summary>
    private Grid Sidebar()
    {
        var grid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = GridLength.Auto },
            },
        };
        grid.Children.Add(TopRow());

        _rows.Clear(); // built again: the rows belong to the list before
        _list = new ListView { SelectionMode = ListViewSelectionMode.Single, Padding = new Thickness(0, 0, 0, 8) };
        // The chosen note is the one on the soft fill, as History's entry: no bar at its edge.
        if (!Brand.HighContrast)
        {
            foreach (var state in new[] { "", "PointerOver", "Pressed", "Disabled" })
                _list.Resources["ListViewItemSelectionIndicator" + state + "Brush"] = new SolidColorBrush(Colors.Transparent);
        }
        _list.SelectionChanged += (_, _) =>
        {
            // Only a click: the list is also rebuilt and selected from code, which changes nothing here.
            if (_list.SelectedItem is ListViewItem { Tag: string id } && !IsGroupKey(id) && id != _selectedId) Select(id);
        };
        // Their selection's fill is the theme's.
        _list.ActualThemeChanged += (_, _) =>
        {
            _rows.Clear();
            _list.Items.Clear();
            RefreshList();
        };
        Grid.SetRow(_list, 1);
        grid.Children.Add(_list);

        _noMatch = Ui.Text("", TextRole.Caption, Ui.Secondary, wrap: true);
        // On the titles' edge, where the first day's name would be.
        _noMatch.Margin = new Thickness(Space.M, Space.L, Space.M, 0);
        Grid.SetRow(_noMatch, 1);
        grid.Children.Add(_noMatch);

        _undoBar = new Grid { Padding = new Thickness(Space.L, Space.S, Space.M, Space.M), Visibility = Visibility.Collapsed };
        _undoBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _undoBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var deleted = Ui.Text(L("笔记已删除", "Note deleted"), TextRole.Caption, Ui.Secondary);
        deleted.VerticalAlignment = VerticalAlignment.Center;
        _undoBar.Children.Add(deleted);
        var undo = new Button { Content = L("撤销", "Undo") };
        undo.Click += (_, _) => Undo();
        Grid.SetColumn(undo, 1);
        _undoBar.Children.Add(undo);
        Grid.SetRow(_undoBar, 2);
        grid.Children.Add(_undoBar);
        return grid;
    }

    /// <summary>
    /// Over the list: New note, with its name while it's alone; from eight notes on, or once Ctrl+F asks for it, the search
    /// box, New note after it as its icon.
    /// </summary>
    private Grid TopRow()
    {
        // The box on the edge of the rows' fill, New note's icon alone where their text starts; on one line with the head of the note beside it.
        var row = new Grid { Padding = new Thickness(Space.XS, Space.S, Space.XS, Space.XS), ColumnSpacing = Space.XS };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _search = new AutoSuggestBox
        {
            PlaceholderText = L("搜索笔记", "Search notes"),
            QueryIcon = Ui.Icon(Glyphs.Search, 12),
            CornerRadius = new CornerRadius(Sheet.ControlRadius),
            VerticalAlignment = VerticalAlignment.Center,
            Text = _query,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_search, L("搜索笔记", "Search notes"));
        _search.TextChanged += (_, _) =>
        {
            if (_search.Text == _query) return;
            _query = _search.Text;
            RefreshList();
        };
        // Esc clears it, then goes back to the note; ↓ and Enter go into the list.
        _search.PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Windows.System.VirtualKey.Escape when _query.Length > 0:
                    _search.Text = "";
                    break;
                case Windows.System.VirtualKey.Escape:
                    EndSearch();
                    RefreshList();
                    FocusEditor();
                    break;
                case Windows.System.VirtualKey.Down or Windows.System.VirtualKey.Enter:
                    EnterList();
                    break;
                default:
                    return;
            }
            e.Handled = true;
        };
        row.Children.Add(_search);

        _new = NewNoteButton();
        row.Children.Add(_new);
        return row;
    }

    /// <summary>
    /// New note: macOS' pencil on a sheet and its name, no fill until the pointer is over it. Ctrl+N anywhere in the
    /// window; the tooltip says so.
    /// </summary>
    private Button NewNoteButton()
    {
        var name = L("新建笔记", "New note");
        _newName = Ui.Text(name, TextRole.Body);
        var add = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = Space.S,
                Children = { Ui.Icon(Glyphs.Compose, IconSize.Medium), _newName },
            },
            Padding = new Thickness(Space.S),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderBrush = new SolidColorBrush(Colors.Transparent),
            // The tooltip names the shortcut itself, so the accelerator doesn't add it a second time.
            KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden,
        };
        ToolTipService.SetToolTip(add, name + " (Ctrl+N)");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(add, name);
        add.KeyboardAccelerators.Add(new KeyboardAccelerator { Key = Windows.System.VirtualKey.N, Modifiers = Windows.System.VirtualKeyModifiers.Control });
        add.Click += (_, _) => NewNote();
        return add;
    }

    /// <summary>
    /// The selected note as a sheet of white paper that runs to the window's right and bottom edge, as History's entry: its
    /// head (when it was edited and its length, Copy, Delete) and the text under it, on one edge 32 in. Nothing parts the
    /// two until the text goes beneath the head; then a hairline does.
    /// </summary>
    private Border Detail()
    {
        _note = new Grid();
        // Its words on the text's edge; the last icon itself on the margin, the room round it going past.
        var header = new Grid { Padding = new Thickness(MinInset, Space.S, MinInset - Space.S, Space.XS), ColumnSpacing = 2 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _edited = Ui.Text("", TextRole.Caption, Ui.Secondary);
        _edited.VerticalAlignment = VerticalAlignment.Center;
        _edited.TextTrimming = TextTrimming.CharacterEllipsis;
        _edited.Margin = new Thickness(0, 0, Space.S, 0);
        header.Children.Add(_edited);
        _copy = IconButton(Glyphs.Copy, L("复制笔记", "Copy note"));
        _copy.Click += (_, _) => CopyNote();
        Grid.SetColumn(_copy, 1);
        header.Children.Add(_copy);
        _delete = IconButton(Glyphs.Delete, L("删除笔记", "Delete note"));
        _delete.Click += (_, _) => DeleteNote();
        Grid.SetColumn(_delete, 2);
        header.Children.Add(_delete);

        _editor = new NoteEditor();
        var box = _editor.Box;
        box.Padding = new Thickness(MinInset, Space.M, MinInset, Space.L);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, L("笔记", "Note"));
        // On a wide window the text is a column of at most 720 under its head: the box still spans the pane, so its
        // scroll bar stays at the pane's edge and a click beside the text still lands in it (WO-11 R6, as on macOS).
        box.SizeChanged += (_, e) =>
        {
            var right = Math.Max(MinInset, e.NewSize.Width - MinInset - TextColumn);
            if (box.Padding.Right != right) box.Padding = new Thickness(MinInset, Space.M, right, Space.L);
        };
        _editor.Edited += text =>
        {
            if (_selectedId is not { } id || _store.Notes.Note(id) == null) return;
            _shown = text;
            _store.SetText(text, id);
        };
        _note.Children.Add(box);

        // No note: two lines from one left edge in the middle of the paper, as History's empty page.
        _empty = new StackPanel { Spacing = Space.M, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _empty.Children.Add(Ui.Text(L("没有选中的笔记", "No note selected"), TextRole.Body, Ui.Secondary));
        var create = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = Space.S,
                Children = { Ui.Icon(Glyphs.Compose, IconSize.Regular), Ui.Text(L("新建笔记", "New note"), TextRole.RowTitle) },
            },
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        Sheet.Shape(create);
        create.Click += (_, _) => NewNote();
        _empty.Children.Add(create);

        var body = new Grid { Children = { _note, _empty } };
        Grid.SetRow(body, 1);
        // Under the head once the text goes beneath it; at rest the paper has no line there.
        var edge = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        _editor.Scrolled += under => edge.Visibility = under ? Visibility.Visible : Visibility.Collapsed;
        _note.Children.Add(edge);
        // The head belongs to the note: without one there's nothing to copy or delete.
        _head = header;
        var paper = new Border
        {
            Child = new Grid
            {
                RowDefinitions =
                {
                    new RowDefinition { Height = GridLength.Auto },
                    new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                },
                Children = { header, body },
            },
            // A hairline where it meets the title bar and the list, its corner rounded between them, as the settings window's pages.
            BorderThickness = new Thickness(1, 1, 0, 0),
            CornerRadius = new CornerRadius(Radius.Overlay, 0, 0, 0),
        };
        void Paint()
        {
            paper.Background = Sheet.PanelBrush;
            paper.BorderBrush = Sheet.PanelBorderBrush;
            edge.Background = Sheet.HairlineBrush;
        }
        Paint();
        paper.ActualThemeChanged += (_, _) => Paint();
        return paper;
    }

    /// <summary>An icon button with no fill until the pointer is over it, as in Windows' own toolbars.</summary>
    private static Button IconButton(string glyph, string label)
    {
        var button = new Button
        {
            Content = Ui.Icon(glyph, IconSize.Medium),
            Background = new SolidColorBrush(Colors.Transparent),
            BorderBrush = new SolidColorBrush(Colors.Transparent),
            Padding = new Thickness(Space.S),
        };
        Ui.Label(button, label);
        return button;
    }

    // MARK: - Notes

    /// <summary>
    /// The language changed in Settings while the Scratchpad is open: built again, so the title bar's title and every
    /// other label follow at once (a hidden window is built again when it's next shown, in <see cref="Show"/>).
    /// </summary>
    private void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_language == Localization.Resolved || !AppWindow.IsVisible) return;
            Build();
            FocusEditor();
        });
    }

    private void OnStoreChanged()
    {
        RefreshList();
        // A dictation with nowhere to go added to the note on screen: the editor follows, the cursor where it was.
        if (_selectedId is { } id && _store.Notes.Note(id) is { } note && note.Text != _shown)
        {
            _shown = note.Text;
            _editor.Show(note.Text, _editor.Caret);
        }
        if (_selectedId is { } shown && _store.Notes.Note(shown) is { Deleted: null } current) UpdateHeader(current);
    }

    /// <summary>What the search found; null while nothing is typed.</summary>
    private List<ScratchpadSearch.Hit>? Hits(List<ScratchpadNote> notes) => _query.Length == 0 ? null : _index.Hits(_query, notes);

    /// <summary>The notes the list shows: all of them, or what the search found.</summary>
    private List<ScratchpadNote> Listed()
    {
        var notes = _store.Notes.Notes;
        return Hits(notes)?.Select(hit => hit.Note).ToList() ?? notes;
    }

    /// <summary>
    /// The list as the notes are now, or those the search found, in day groups as History's (round 9 §4.12: Today,
    /// Yesterday, Previous 7 days, Earlier, WO-185). Only what changed is touched: rows that go, come or move, and those
    /// whose words are others, so typing in a note or in the search box doesn't draw the whole list again.
    /// </summary>
    private void RefreshList()
    {
        var notes = _store.Notes.Notes;
        var hits = Hits(notes);
        UpdateTopRow(notes.Count);
        _noMatch.Text = hits is { Count: 0 } ? L($"没有符合「{_query}」的笔记", $"No notes match “{_query}”") : "";
        var lines = hits?.ToDictionary(hit => hit.Note.Id, hit => hit.Line);
        var groups = ScratchpadDays.Groups(hits?.Select(hit => hit.Note) ?? notes);

        foreach (var gone in _rows.Keys.Except(notes.Select(note => note.Id)).ToList()) _rows.Remove(gone);
        foreach (var group in groups)
        {
            foreach (var note in group.Notes) UpdateRow(note, group.Day, lines?.GetValueOrDefault(note.Id));
        }

        var keys = groups.SelectMany(group => group.Notes.Select(note => note.Id).Prepend(GroupMark + group.Day.RawValue())).ToList();
        var kept = keys.ToHashSet();
        for (var i = _list.Items.Count - 1; i >= 0; i--)
        {
            if (!kept.Contains(KeyAt(i))) _list.Items.RemoveAt(i);
        }
        var headers = groups.ToDictionary(group => GroupMark + group.Day.RawValue(), group => group.Day);
        for (var i = 0; i < keys.Count; i++)
        {
            if (i < _list.Items.Count && KeyAt(i) == keys[i]) continue;
            object? moved = null;
            for (var j = i + 1; j < _list.Items.Count && moved is null; j++)
            {
                if (KeyAt(j) != keys[i]) continue;
                moved = _list.Items[j];
                _list.Items.RemoveAt(j);
            }
            _list.Items.Insert(i, moved ?? (headers.TryGetValue(keys[i], out var day) ? GroupHeader(day) : _rows[keys[i]].Item));
        }
        var selected = _selectedId is { } id && keys.Contains(id) ? _rows[id].Item : null;
        if (!ReferenceEquals(_list.SelectedItem, selected)) _list.SelectedItem = selected;
    }

    /// <summary>A note's row, made the first time it's listed and filled again when what it says changes.</summary>
    private void UpdateRow(ScratchpadNote note, ScratchpadDay day, string? match)
    {
        var stamp = Stamp(note.Modified, day);
        // The line the search found, or the note's next line.
        var preview = match is null ? Preview(note.Text) : WithoutListMarker(match);
        var title = note.IsBlank ? "" : note.Title;
        var chosen = note.Id == _selectedId;
        var query = _query.Trim();
        var says = string.Join('\n', title, stamp, preview, chosen, query);
        if (_rows.TryGetValue(note.Id, out var row))
        {
            if (row.Says == says) return;
        }
        else
        {
            row.Item = new ListViewItem
            {
                Tag = note.Id,
                MinHeight = RowHeight,
                Padding = new Thickness(Space.M, Space.S, Space.M, Space.S),
                CornerRadius = new CornerRadius(Radius.Overlay),
            };
            StyleSelection(row.Item);
        }
        row.Item.Content = Row(title, stamp, preview, chosen, query);
        _rows[note.Id] = (row.Item, says);
    }

    /// <summary>
    /// When a note was last edited, as short as its day group lets it be: the time under Today and Yesterday, else the date,
    /// with its year only where that's another ("5:28 PM", "Dec 30", "Nov 4, 2025"). The head says the time too.
    /// </summary>
    private static string Stamp(DateTimeOffset modified, ScratchpadDay day)
    {
        var culture = Formatting.DateCulture;
        var local = modified.ToLocalTime();
        return day switch
        {
            ScratchpadDay.Today or ScratchpadDay.Yesterday => local.ToString("t", culture),
            ScratchpadDay.Week => local.ToString(culture.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM", StringComparison.Ordinal), culture),
            _ => PopoverWindow.Stamp(modified),
        };
    }

    /// <summary>What a day group's key in the list starts with (note ids are GUIDs, never starting with #).</summary>
    private const char GroupMark = '#';

    private static bool IsGroupKey(string key) => key.StartsWith(GroupMark);

    /// <summary>What the list's <paramref name="index"/>th row stands for: a note's id or a day group's key.</summary>
    private string KeyAt(int index) => (string)((ListViewItem)_list.Items[index]).Tag;

    /// <summary>A day's name over its notes, small and ink, as History's; never selectable.</summary>
    private static ListViewItem GroupHeader(ScratchpadDay day)
    {
        var title = Ui.Text(day.Title(), TextRole.Detail, Sheet.PrimaryBrush);
        title.FontWeight = FontWeights.SemiBold;
        var header = new ListViewItem
        {
            Tag = GroupMark + day.RawValue(),
            Content = title,
            IsEnabled = false,
            IsTabStop = false,
            MinHeight = 0,
            Padding = new Thickness(Space.M, 20, Space.M, Sheet.LabelGap),
        };
        // A title, not a row that's off: full strength.
        header.Resources["ListViewItemDisabledThemeOpacity"] = 1.0;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(header, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return header;
    }

    // MARK: - Search

    /// <summary>The search box from eight notes on, or once Ctrl+F asked for it; New note says its name while it's alone.</summary>
    private void UpdateTopRow(int notes)
    {
        var searches = _searching || _query.Length > 0 || notes >= ScratchpadSearch.FieldFrom;
        _search.Visibility = searches ? Visibility.Visible : Visibility.Collapsed;
        _newName.Visibility = searches ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumn(_new, searches ? 1 : 0);
    }

    /// <summary>Ctrl+F.</summary>
    private void StartSearch()
    {
        _searching = true;
        UpdateTopRow(_store.Notes.Notes.Count);
        // On the next turn: the box may only just be coming up.
        DispatcherQueue.TryEnqueue(() => _search.Focus(FocusState.Programmatic));
    }

    /// <summary>Every note to be listed again (the caller lists them), and a box only Ctrl+F brought up to go.</summary>
    private void EndSearch()
    {
        _searching = false;
        _query = "";
        _search.Text = "";
    }

    /// <summary>↓ and Enter in the search box: the keyboard goes to the list, on the first note found unless the one shown is there.</summary>
    private void EnterList()
    {
        var notes = Listed();
        if (notes.Count == 0) return;
        if (!notes.Exists(note => note.Id == _selectedId)) Select(notes[0].Id);
        if (_list.SelectedItem is not ListViewItem row) return;
        _list.ScrollIntoView(row);
        _list.UpdateLayout();
        row.Focus(FocusState.Keyboard);
    }

    /// <summary>For the picture of the search: <paramref name="query"/> typed, the <paramref name="index"/>th note selected.</summary>
    internal void ShowSearch(string query, int index)
    {
        _query = query;
        _search.Text = query;
        Select(_store.Notes.Notes[index].Id);
    }

    // MARK: - Rows

    /// <summary>The selected row on the soft selection (round 9), not the accent's, in the overlay radius.</summary>
    private void StyleSelection(ListViewItem item)
    {
        var selection = Brand.SelectionBrush(Brand.ThemeOf(_list));
        item.Resources["ListViewItemBackgroundSelected"] = selection;
        item.Resources["ListViewItemBackgroundSelectedPointerOver"] = selection;
        item.Resources["ListViewItemBackgroundSelectedPressed"] = selection;
    }

    /// <summary>
    /// A note in the list, at least 56 tall (round 9 §4.12): its first line on up to two lines ("" for an empty note),
    /// semibold only while it's the one <paramref name="chosen"/>; under it when it was last edited and the first words of
    /// its next line, or of the line a search found, in Caption. What's typed in the search is heavier in both.
    /// </summary>
    private static StackPanel Row(string name, string stamp, string? preview, bool chosen, string query)
    {
        // Up to two lines, the row growing with them (WO-70): a note's title is all there is to find it by. It's the
        // note's whole first line, which can be a paragraph, so past two lines it's meant to be cut: a preview, listed
        // apart in trimmed.txt (WO-91), as on macOS.
        var title = TrimAudit.Expected(Ui.Text(name.Length == 0 ? L("新笔记", "New note") : name, chosen ? TextRole.Headline : TextRole.Body,
                                               name.Length == 0 ? Ui.Secondary : null, wrap: true));
        if (name.Length > 0) FoundRuns.Fill(title, name, query);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.MaxLines = 2;
        // A grid, not a horizontal stack: that gives its children endless width, so the words were clipped without a "…".
        var line = new Grid
        {
            ColumnSpacing = Space.S,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
            Children = { Ui.Text(stamp, TextRole.Caption, Ui.Secondary) },
        };
        if (preview != null)
        {
            // The note's next line, at most 80 characters: meant to be cut (WO-72: trimmed.txt lists it apart).
            var words = TrimAudit.Expected(Ui.Text(preview, TextRole.Caption, Ui.Secondary));
            words.TextTrimming = TextTrimming.CharacterEllipsis;
            words.MaxLines = 1;
            FoundRuns.Fill(words, preview, query);
            Grid.SetColumn(words, 1);
            line.Children.Add(words);
        }
        return new StackPanel
        {
            Spacing = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { title, line },
        };
    }

    /// <summary>
    /// The note's second line with text in it, trimmed, without a list's marker ("- ", "* ", "• ", "1. ") and at most 80
    /// characters; null when it has only one.
    /// </summary>
    internal static string? Preview(string text)
    {
        var lines = text.Split('\n', '\r').Select(l => l.Trim()).Where(l => l.Length > 0).Take(2).ToList();
        if (lines.Count < 2) return null;
        var line = WithoutListMarker(lines[1]);
        if (line.Length == 0) return null;
        var info = new System.Globalization.StringInfo(line);
        return info.LengthInTextElements <= 80 ? line : info.SubstringByTextElements(0, 80);
    }

    /// <summary>
    /// A line without the list marker it starts with: "-", "*", "•" or a number and "." or ")", then a space (round 9b
    /// judge: "- Check the demo set…"). The same rule on macOS.
    /// </summary>
    internal static string WithoutListMarker(string line)
    {
        var at = 0;
        if (line.Length > 0 && line[0] is '-' or '*' or '•')
        {
            at = 1;
        }
        else
        {
            while (at < line.Length && at < 4 && line[at] is >= '0' and <= '9') at++;
            if (at == 0 || at > 3 || at >= line.Length || line[at] is not ('.' or ')')) return line;
            at++;
        }
        // Only a marker with a space after it: "-5 °C" and "3.5 hours" stay as they are.
        if (at >= line.Length || line[at] is not (' ' or '\t')) return line;
        return line[at..].Trim();
    }

    /// <summary>Shows <paramref name="id"/>'s note (none: null); moving on from a note never typed in drops it.</summary>
    private void Select(string? id)
    {
        _editor.TakeEdits(); // the last key typed in the note shown so far
        _selectedId = id;
        _store.RemoveBlank(id);
        RefreshList();
        ShowNote();
    }

    private void ShowNote()
    {
        var note = _selectedId is { } id ? _store.Notes.Note(id) : null;
        if (note is null || note.Deleted != null)
        {
            _selectedId = null;
            _note.Visibility = Visibility.Collapsed;
            _head.Visibility = Visibility.Collapsed;
            _empty.Visibility = Visibility.Visible;
            _edited.Text = "";
            _copy.IsEnabled = false;
            _delete.IsEnabled = false;
            return;
        }
        _note.Visibility = Visibility.Visible;
        _head.Visibility = Visibility.Visible;
        _empty.Visibility = Visibility.Collapsed;
        _delete.IsEnabled = true;
        // An empty note says how to fill it (round 9 judge, #12).
        var key = AppSettings.Shared.Hotkey.DisplayName;
        _editor.Box.PlaceholderText = L($"按住 {key} 听写", $"Hold {key} to dictate");
        _shown = note.Text;
        _editor.Show(note.Text);
        UpdateHeader(note);
    }

    private void UpdateHeader(ScratchpadNote note)
    {
        var edited = L($"编辑于 {Formatting.ShortStamp(note.Modified)}", $"Edited {Formatting.ShortStamp(note.Modified)}");
        _edited.Text = note.Length is { } length ? edited + " · " + length : edited;
        ToolTipService.SetToolTip(_edited, L($"创建于 {Formatting.ShortStamp(note.Created)}", $"Created {Formatting.ShortStamp(note.Created)}"));
        _copy.IsEnabled = !note.IsBlank;
    }

    private void UpdateUndoBar() => _undoBar.Visibility = _deletedId != null ? Visibility.Visible : Visibility.Collapsed;

    private void FocusEditor()
    {
        if (_selectedId == null) return;
        _editor.FocusAtEnd();
    }

    private void NewNote()
    {
        _deletedId = null;
        UpdateUndoBar();
        EndSearch();
        Select(_store.Add());
        FocusEditor();
    }

    private void CopyNote()
    {
        if (_selectedId is { } id && _store.Notes.Note(id) is { IsBlank: false } note) TextInserter.CopyToClipboard(note.Text);
    }

    /// <summary>Takes the note off the list, with Undo under the list to bring it back; the next note down is selected.</summary>
    private void DeleteNote()
    {
        _editor.TakeEdits();
        if (_selectedId is not { } id || _store.Notes.Note(id) is not { } note) return;
        var index = Math.Max(0, Listed().FindIndex(n => n.Id == id));
        _store.Delete(id);
        var rest = Listed();
        // An empty note goes without a trace; one with text can be brought back.
        _deletedId = note.IsBlank ? null : id;
        UpdateUndoBar();
        Select(rest.Count == 0 ? null : rest[Math.Min(index, rest.Count - 1)].Id);
    }

    private void Undo()
    {
        if (_deletedId is not { } id) return;
        _deletedId = null;
        UpdateUndoBar();
        EndSearch(); // listed again, whatever is being searched for
        _store.Restore(id);
        Select(id);
    }

    // MARK: - Dictation

    private bool Insert(string text, bool fit, IReadOnlyList<string> vocabulary)
    {
        if (!AppWindow.IsVisible || Win32.GetForegroundWindow() != Hwnd || _selectedId == null || _editor.Box.XamlRoot == null
            || !ReferenceEquals(FocusManager.GetFocusedElement(_editor.Box.XamlRoot), _editor.Box))
        {
            return false;
        }
        _editor.Insert(text, !fit ? null : (inserted, before, after) =>
        {
            // A dozen characters each side, without cutting a character in half.
            var first = Math.Max(0, before.Length - 12);
            if (first > 0 && char.IsLowSurrogate(before[first])) first--;
            var end = Math.Min(after.Length, 8);
            if (end < after.Length && char.IsLowSurrogate(after[end])) end++;
            return InsertionJoiner.Fit(inserted, before[first..], after[..end], vocabulary, SpellChecker.IsCommonWord).Text;
        });
        return true;
    }

    private int Scaled(double dips) => (int)Math.Round(dips * Win32.GetDpiForWindow(Hwnd) / 96.0);

    /// <summary>The widest the editor's text gets, and the paper's margin, which its head stands on too, in DIPs.</summary>
    private const double TextColumn = 720, MinInset = Space.XXL;

    /// <summary>
    /// The list's width, and a note's row height (round 9 §4.12). A note's title wraps at the row's width less its
    /// Space.M a side (WO-122): 232, so a title of about 34 characters takes one line, as macOS' in its 240 sidebar.
    /// </summary>
    private const double ListWidth = 256, RowHeight = 56;
}
