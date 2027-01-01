// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// How every page says what can be undone (WO-78): one pattern, the verb first, as macOS' <c>UndoNotes</c>. Vocabulary
/// &amp; Style, Apps and Providers: "Removed “Neovim”". History: "Deleted dictation", "Deleted 3 dictations". With more
/// than one waiting in a list's foot: "Removed “Neovim” and 2 more". Narrator hears the message and "Press Ctrl+Z to undo".
/// </summary>
public static class UndoNotes
{
    /// <summary>"Removed “Neovim”".</summary>
    public static string Removed(string name) => L($"已移除“{name}”", $"Removed “{name}”");

    /// <summary>"Deleted dictation", or "Deleted 3 dictations" while several can come back.</summary>
    public static string DeletedDictations(int count)
    {
        if (count <= 1) return L("已删除听写", "Deleted dictation");
        var n = UsageFormat.Count(count);
        return L($"已删除 {n} 条听写", $"Deleted {n} dictations");
    }

    /// <summary><paramref name="message"/> with how many more wait under it: "Removed “Neovim” and 2 more". Just the message with none.</summary>
    public static string WithMore(string message, int more)
    {
        if (more <= 0) return message;
        var n = UsageFormat.Count(more);
        return L($"{message}，另有 {n} 项", $"{message} and {n} more");
    }

    /// <summary>The Undo button's tooltip.</summary>
    public static string KeyHelp => L("撤销（Ctrl+Z）", "Undo (Ctrl+Z)");

    /// <summary>Says <paramref name="message"/> with Narrator, then how to undo it, without interrupting.</summary>
    public static void Announce(FrameworkElement from, string message) =>
        Say(from, message + ". " + L("按 Ctrl+Z 撤销", "Press Ctrl+Z to undo"));

    /// <summary>Says <paramref name="message"/> with Narrator, without interrupting.</summary>
    public static void Say(FrameworkElement from, string message) => PageBase.Announce(from, message, important: false);
}

/// <summary>
/// The one look of an Undo (WO-78), wherever it is: the arrow back, the message in the secondary colour, "·", and Undo in
/// the accent. A list's foot (<see cref="UndoFoot"/>), the small panel at the foot of History's paper and a removed provider's row all draw this.
/// The message may be cut, never Undo. <c>iconWidth</c> puts the arrow in a column that wide, so the message lines up with
/// the names of the rows around it (Providers' marks), <c>iconGap</c> after it. As macOS' <c>UndoNote</c>.
/// </summary>
public sealed class UndoNote : UserControl
{
    private readonly TextBlock _message = Ui.Text("", TextRole.RowTitle, Sheet.SecondaryBrush);

    public UndoNote(string message, Action undo, double? iconWidth = null, double iconGap = Space.S)
    {
        _message.TextTrimming = TextTrimming.CharacterEllipsis;
        _message.TextWrapping = TextWrapping.NoWrap;
        _message.MaxLines = 1;
        _message.VerticalAlignment = VerticalAlignment.Center;
        // Glyphs.Undo is a Segoe glyph the bundled icon font (which Ui.Icon draws with) doesn't have: it drew a blank
        // (judge 14b). The font's own hooked arrow back is macOS' arrow.uturn.backward's shape, as on the Shortcut page.
        var icon = Ui.Icon(Glyphs.Enter, IconSize.Small, Sheet.SecondaryBrush);
        icon.VerticalAlignment = VerticalAlignment.Center;
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var iconColumn = new Border { Child = icon, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, iconGap - Space.S, 0) };
        if (iconWidth is { } width) iconColumn.Width = width;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(iconColumn, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var dot = Ui.Text("·", TextRole.RowTitle, Sheet.SecondaryBrush);
        dot.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(dot, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var label = Ui.Text(L("撤销", "Undo"), TextRole.RowTitle, Brand.Theme("SheetAccentBrush", "AccentTextFillColorPrimaryBrush"));
        label.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        var button = UndoButton = new Button
        {
            Content = label,
            Padding = new Thickness(Space.XS, 0, Space.XS, 0),
            Margin = new Thickness(-Space.XS, 0, 0, 0),
            MinHeight = 0,
            MinWidth = 0,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(button, UndoNotes.KeyHelp);
        button.Click += (_, _) => undo();
        var row = new Grid
        {
            ColumnSpacing = Space.S,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
        };
        // The message may be cut, never Undo: it takes what's left after the arrow, the dot and the button.
        row.SizeChanged += (_, e) =>
            _message.MaxWidth = Math.Max(0, e.NewSize.Width - iconColumn.ActualWidth - iconColumn.Margin.Right
                                            - dot.ActualWidth - button.ActualWidth - 3 * Space.S);
        Grid.SetColumn(_message, 1);
        Grid.SetColumn(dot, 2);
        Grid.SetColumn(button, 3);
        row.Children.Add(iconColumn);
        row.Children.Add(_message);
        row.Children.Add(dot);
        row.Children.Add(button);
        Content = row;
        Message = message;
    }

    /// <summary>Its Undo, which a page focuses when the notice takes a removed row's place (WO-83).</summary>
    public Button UndoButton { get; }

    /// <summary>What it says ("Removed “Neovim”"); also its name for Narrator.</summary>
    public string Message
    {
        get => _message.Text;
        set
        {
            _message.Text = value;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, value);
        }
    }
}

/// <summary>
/// A page's removals that can still be undone (WO-68, WO-78): "Removed “Neovim” · Undo" in the foot of the list each item
/// left, for <see cref="UndoableRemovals.Lifetime"/> (10 s, as History and Providers). A stack: each removal is added with
/// its own deadline, a list's foot shows its newest, and each Undo (the foot's, or Ctrl+Z for the page's newest) brings
/// back one, newest first. Applied at once and restored on Undo, so nothing is left to carry out when one runs out.
/// </summary>
/// <remarks>
/// The leave-page rule, the same on every page (WO-78): an Undo lasts its time, wherever you go. Leaving the page, closing
/// the window and coming back within it still offer it; only its time running out, or quitting, ends it. So the two
/// pages' models live as long as the app (<see cref="Style"/>, <see cref="Apps"/>). An edit to the page's lists ends its
/// Undo, so Ctrl+Z never reaches past the latest change. The same as macOS' <c>UndoFootModel</c>.
///
/// A page puts an <see cref="UndoFoot"/> for each list at the end of the list's section, and after a removal calls
/// <see cref="Offer"/> with <see cref="UndoNotes.Removed"/>; it calls <see cref="Edited"/> when anything else changes the
/// page's data, and <see cref="AttachKeys"/> once with its root for Ctrl+Z. Everything runs on the UI thread.
/// </remarks>
public sealed class UndoFootModel
{
    private sealed record Pending(string List, string Message, Action Undo, string? Key);

    /// <summary>Vocabulary &amp; Style's Undo (its vocabulary, learned terms and snippets), for as long as the app runs.</summary>
    public static UndoFootModel Style { get; } = new();

    /// <summary>Apps' Undo (its profiles), for as long as the app runs.</summary>
    public static UndoFootModel Apps { get; } = new();

    /// <summary>Modes' Undo (its own modes, WO-125), for as long as the app runs.</summary>
    public static UndoFootModel Keys { get; } = new();

    // Not UndoableRemovals.Lifetime read into a static: an instance field, set when each model is made.
    private readonly PendingDeletes<Pending> _stack = new(UndoableRemovals.Lifetime);
    private DispatcherQueueTimer? _timer;
    // Weak: the models live as long as the app, and the page last attached would otherwise stay with them (CI, Dec 30).
    private WeakReference<FrameworkElement>? _announcer;
    private FrameworkElement? Announcer => _announcer?.TryGetTarget(out var root) == true ? root : null;

    /// <summary>Something was offered, undone, run out or ended.</summary>
    public event Action? Changed;

    /// <summary>
    /// An Undo ran, with the list it was for, after its data went back. The page open then draws that list again: an
    /// offer's own Undo only puts the data back, as the page that offered it may have been left and opened again.
    /// </summary>
    public event Action<string>? Undone;

    /// <summary>
    /// The key the last Undo was offered with (the term, the snippet's ID), read in <see cref="Undone"/> to put the focus
    /// on the row it brought back (WO-83). Null when it was offered without one.
    /// </summary>
    public string? LastUndoneKey { get; private set; }

    /// <summary>Whether anything on the page can be undone.</summary>
    public bool IsEmpty => _stack.Count == 0;

    /// <summary>What <paramref name="list"/>'s foot says: its newest removal, and how many more wait under it. Null with none.</summary>
    public string? Message(string list)
    {
        var mine = _stack.Entries.Where(e => e.Item.List == list).ToList();
        return mine.Count == 0 ? null : UndoNotes.WithMore(mine[^1].Item.Message, mine.Count - 1);
    }

    /// <summary>
    /// Adds a removal from <paramref name="list"/> to the page's stack, <paramref name="undo"/> run if Undo is pressed (or
    /// Ctrl+Z) within the lifetime. <paramref name="key"/> names the row it brings back (<see cref="LastUndoneKey"/>).
    /// </summary>
    public void Offer(string message, string list, Action undo, string? key = null)
    {
        _stack.Push(new Pending(list, message, undo, key), Guid.NewGuid().ToString("N"), DateTimeOffset.Now);
        Schedule();
        EndNote();
        Changed?.Invoke();
        if (Announcer is { } from) UndoNotes.Announce(from, message);
    }

    // The line a list's foot says once where Undo stands, with nothing to undo (WO-177: what a mode's editor couldn't keep).
    private (string List, string Message)? _told;
    private DispatcherQueueTimer? _toldTimer;

    /// <summary>What <paramref name="list"/>'s foot was told to say (<see cref="Tell"/>); an Undo offered there goes first. Null with none.</summary>
    public string? Told(string list) => _told is { } told && told.List == list ? told.Message : null;

    /// <summary>
    /// Says <paramref name="message"/> in the foot of <paramref name="list"/>, once: from when the foot first shows it
    /// (<see cref="ToldShown"/>), for as long as an Undo lasts.
    /// </summary>
    public void Tell(string message, string list)
    {
        EndNote();
        _told = (list, message);
        Changed?.Invoke();
        if (Announcer is { } from) UndoNotes.Say(from, message);
    }

    /// <summary>The foot shows the line: its time starts.</summary>
    public void ToldShown()
    {
        if (_told is null || _toldTimer is not null || DispatcherQueue.GetForCurrentThread() is not { } queue) return;
        // Owned (OwnedTimer): the page holds the model, and a tick held from native code that reached the model would keep both.
        var timer = _toldTimer = OwnedTimer.Create(queue, this, static (model, _) => model.EndNote());
        timer.IsRepeating = false;
        timer.Interval = UndoableRemovals.Lifetime;
        timer.Start();
    }

    /// <summary>Takes the line away.</summary>
    public void EndNote()
    {
        _toldTimer?.Stop();
        _toldTimer = null;
        if (_told is null) return;
        _told = null;
        Changed?.Invoke();
    }

    /// <summary>For the UI snapshots (<c>crowded-&lt;lang&gt;-style-undo.png</c>): the foot showing, undoing nothing, with no timer.</summary>
    public void ShowSample(string message, string list)
    {
        _stack.Push(new Pending(list, message, () => { }, null), "snapshot-sample", DateTimeOffset.Now);
        Changed?.Invoke();
    }

    /// <summary>
    /// Undo: brings back the newest removal from <paramref name="list"/> (the foot's Undo), or the page's newest (Ctrl+Z,
    /// <paramref name="list"/> null). False when there was none.
    /// </summary>
    public bool Undo(string? list = null)
    {
        var entry = list is null ? _stack.PopNewest() : _stack.PopNewest(p => p.List == list);
        if (entry is null) return false;
        Schedule();
        Changed?.Invoke();
        entry.Item.Undo();
        LastUndoneKey = entry.Item.Key;
        Undone?.Invoke(entry.Item.List);
        return true;
    }

    /// <summary>Something else changed the page's data: nothing offered before can be undone any more.</summary>
    public void Edited()
    {
        if (_stack.Count == 0) return;
        _stack.RemoveAll();
        Schedule();
        Changed?.Invoke();
    }

    /// <summary>
    /// Ctrl+Z on <paramref name="root"/> (the page), page-wide, by <see cref="PageUndoKeys"/>' rules: the page's newest
    /// removal. Also where Narrator's announcements are raised from. A page calls it once, when it's made.
    /// </summary>
    public void AttachKeys(FrameworkElement root)
    {
        _announcer = new(root);
        PageUndoKeys.Attach(root, () => !IsEmpty, () => Undo());
    }

    /// <summary>
    /// One timer for the earliest deadline; on it, the removals whose time has run out leave the stack. Never more than
    /// the lifetime away, should the clock have been set back.
    /// </summary>
    private void Schedule()
    {
        _timer ??= CreateTimer();
        if (_timer is not { } timer) return;
        timer.Stop();
        if (_stack.NextDeadline is not { } deadline) return;
        var wait = deadline - DateTimeOffset.Now;
        if (wait < TimeSpan.FromMilliseconds(50)) wait = TimeSpan.FromMilliseconds(50);
        if (wait > UndoableRemovals.Lifetime) wait = UndoableRemovals.Lifetime;
        timer.Interval = wait;
        timer.Start();
    }

    private DispatcherQueueTimer? CreateTimer()
    {
        var queue = DispatcherQueue.GetForCurrentThread();
        if (queue is null) return null;
        var timer = OwnedTimer.Create(queue, this, static (model, _) => model.Expire());
        timer.IsRepeating = false;
        return timer;
    }

    private void Expire()
    {
        var expired = _stack.Expire(DateTimeOffset.Now);
        Schedule();
        if (expired.Count > 0) Changed?.Invoke();
    }
}

/// <summary>
/// The foot of a list (WO-68, WO-78): while its page's <see cref="UndoFootModel"/> can undo a removal from this list, its
/// <see cref="UndoNote"/> on a sheet's row (the section draws the hairline above it); or the one line it was told to say
/// (<see cref="UndoFootModel.Tell"/>). Collapsed otherwise, so the section
/// hides its line too. As macOS' <c>UndoFoot</c>.
/// </summary>
public sealed class UndoFoot : UserControl
{
    private readonly UndoFootModel _model;
    private readonly string _list;
    private readonly UndoNote _note;
    private readonly TextBlock _told = Ui.Text("", TextRole.RowTitle, Sheet.SecondaryBrush, wrap: true);

    public UndoFoot(UndoFootModel model, string list)
    {
        _model = model;
        _list = list;
        _note = new UndoNote("", () => _model.Undo(_list)) { VerticalAlignment = VerticalAlignment.Center };
        _told.VerticalAlignment = VerticalAlignment.Center;
        _told.Margin = new Thickness(0, Sheet.RowVerticalPadding, 0, Sheet.RowVerticalPadding); // spacing-exempt: the sheet's 5
        Content = new Grid { MinHeight = Sheet.RowMinHeight, Children = { _note, _told } };
        Update();
        // The model outlives the page (the Undo stays when the page closes): listen only while the foot is in a window,
        // so a closed page isn't kept alive by it.
        Loaded += (_, _) =>
        {
            _model.Changed -= Update;
            _model.Changed += Update;
            Update();
        };
        Unloaded += (_, _) => _model.Changed -= Update;
    }

    /// <summary>
    /// After a removal from a list that is drawn again (WO-83): the focus goes to the ✕ of the row now at
    /// <paramref name="index"/> (the next one moved up), or to the one before it when the last went, or to
    /// <paramref name="empty"/> (the list's add field, or the list) when none is left, instead of falling back to the
    /// window's first stop, the sidebar's search, where Ctrl+Z misses the page and Tab starts over. <paramref name="removes"/>
    /// are the list's ✕ buttons as drawn now, top to bottom. A row filtered out of sight is passed over for the one before.
    /// <paramref name="how"/>: <see cref="HowFocused"/> of the ✕ that was pressed, before the list was drawn again.
    /// The new buttons may not be in the window yet: they're focused once they are.
    /// </summary>
    public static void RefocusAfterRemoval(IReadOnlyList<Control> removes, int index, Control? empty, FocusState how)
    {
        var candidates = new List<Control>();
        if (removes.Count > 0)
        {
            var start = Math.Clamp(index, 0, removes.Count - 1);
            for (var i = start; i >= 0; i--) candidates.Add(removes[i]);
            for (var i = start + 1; i < removes.Count; i++) candidates.Add(removes[i]);
        }
        if (empty != null) candidates.Add(empty);
        FocusFirst(candidates, how);
    }

    /// <summary>After an Undo (WO-83): <paramref name="target"/> (the restored row's ✕) takes the focus once it's in the window.</summary>
    public static void RefocusAfterUndo(Control? target, FocusState how) => FocusWhenReady(target, how);

    /// <summary><paramref name="target"/> takes the focus once it's in the window and laid out.</summary>
    public static void FocusWhenReady(Control? target, FocusState how)
    {
        if (target != null) FocusFirst([target], how);
    }

    /// <summary>The first element of <paramref name="container"/> that can take the focus takes it, once it's in the window (a row put back by an Undo).</summary>
    public static void FocusFirstInside(FrameworkElement container, FocusState how)
    {
        void Try()
        {
            if (FocusManager.FindFirstFocusableElement(container) is Control control) control.Focus(how);
        }
        if (container.IsLoaded)
        {
            if (container.DispatcherQueue is { } queue) queue.TryEnqueue(DispatcherQueuePriority.Low, Try);
            else Try();
            return;
        }
        void OnLoaded(object sender, RoutedEventArgs args)
        {
            container.Loaded -= OnLoaded;
            Try();
        }
        container.Loaded += OnLoaded;
    }

    /// <summary>Whether the focus is on <paramref name="element"/> or inside it.</summary>
    public static bool IsFocusWithin(DependencyObject element, XamlRoot? root)
    {
        if (root == null) return false;
        for (var node = FocusManager.GetFocusedElement(root) as DependencyObject; node != null; node = VisualTreeHelper.GetParent(node))
        {
            if (ReferenceEquals(node, element)) return true;
        }
        return false;
    }

    /// <summary>
    /// How a removal or an Undo is followed by the focus: <see cref="FocusState.Keyboard"/> when it came from the keyboard
    /// (the pressed button, or whatever had the focus, was reached by Tab), <see cref="FocusState.Programmatic"/> otherwise,
    /// so a click doesn't light up a focus ring.
    /// </summary>
    public static FocusState HowFocused(Control? pressed, XamlRoot? root = null)
    {
        if (pressed?.FocusState == FocusState.Keyboard) return FocusState.Keyboard;
        if (root != null && FocusManager.GetFocusedElement(root) is Control { FocusState: FocusState.Keyboard }) return FocusState.Keyboard;
        return FocusState.Programmatic;
    }

    /// <summary>The first of <paramref name="candidates"/> that takes the focus, tried once the first is loaded and laid out.</summary>
    private static void FocusFirst(List<Control> candidates, FocusState how)
    {
        if (candidates.Count == 0) return;
        void Try()
        {
            foreach (var candidate in candidates)
            {
                if (candidate.XamlRoot != null && candidate.IsEnabled && candidate.Visibility == Visibility.Visible && candidate.Focus(how)) return;
            }
        }
        var first = candidates[0];
        if (first.IsLoaded)
        {
            // Laid out first: a button just added can't take the focus before.
            if (first.DispatcherQueue is { } queue) queue.TryEnqueue(DispatcherQueuePriority.Low, Try);
            else Try();
            return;
        }
        void OnLoaded(object sender, RoutedEventArgs args)
        {
            first.Loaded -= OnLoaded;
            Try();
        }
        first.Loaded += OnLoaded;
    }

    private void Update()
    {
        var message = _model.Message(_list);
        var told = message is null ? _model.Told(_list) : null;
        _note.Message = message ?? "";
        _note.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        _told.Text = told ?? "";
        _told.Visibility = told is null ? Visibility.Collapsed : Visibility.Visible;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, message ?? told ?? "");
        Visibility = message is null && told is null ? Visibility.Collapsed : Visibility.Visible;
        if (told is not null && IsLoaded) _model.ToldShown();
    }
}

/// <summary>
/// Ctrl+Z anywhere on a page that can undo (WO-79, WO-78): Vocabulary &amp; Style and Apps (their Undo foot), History's
/// deletes, Providers' removals. Read as the key tunnels down (<c>PreviewKeyDown</c> on the page), so exactly one Undo
/// runs per press wherever the focus is on the page. Ctrl+Z only, not with Shift or Alt; a text box, rich edit box or
/// password box with the focus keeps it for its own typing; a held Ctrl+Z undoes once. As macOS' <c>PageUndoKeys</c>.
/// </summary>
public static class PageUndoKeys
{
    /// <summary>On <paramref name="page"/>: <paramref name="undo"/> on Ctrl+Z while <paramref name="canUndo"/>.</summary>
    public static void Attach(UIElement page, Func<bool> canUndo, Action undo)
    {
        page.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Z || !canUndo()) return;
            if (!IsDown(Windows.System.VirtualKey.Control) || IsDown(Windows.System.VirtualKey.Shift) || IsDown(Windows.System.VirtualKey.Menu)) return;
            if (page.XamlRoot != null && FocusManager.GetFocusedElement(page.XamlRoot) is TextBox or RichEditBox or PasswordBox) return;
            args.Handled = true;
            if (!args.KeyStatus.WasKeyDown) undo();
        };
    }

    private static bool IsDown(Windows.System.VirtualKey key) =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
}
