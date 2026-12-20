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
/// One page's Undo for a removal (WO-68): "Removed “Neovim” · Undo" in the foot of the list the item left, for
/// <see cref="UndoableRemovals.Lifetime"/> (8 s) or until the next edit. One per page: a newer removal replaces the
/// older one, which can't be undone then. Ctrl+Z on the page does the same as Undo, unless a text box there has the
/// focus (it undoes its own typing). The same as macOS' <c>UndoFootModel</c>.
/// </summary>
/// <remarks>
/// A page keeps one, puts an <see cref="UndoFoot"/> for each list at the end of the list's section, and after a removal
/// calls <see cref="Offer"/> with <see cref="Removed"/>; it calls <see cref="Edited"/> when anything else changes the
/// page's data, <see cref="AttachKeys"/> once with its root for Ctrl+Z, and <see cref="Dismiss"/> when it closes.
/// Everything runs on the UI thread.
/// </remarks>
public sealed class UndoFootModel
{
    private Action? _undo;
    private DispatcherQueueTimer? _timer;
    private UIElement? _announcer;

    /// <summary>The list whose foot shows, and what it says; null while nothing can be undone.</summary>
    public string? List { get; private set; }
    public string? Message { get; private set; }

    /// <summary>The foot changed: shown, replaced or closed.</summary>
    public event Action? Changed;

    /// <summary>The message after removing <paramref name="name"/>: "Removed “Neovim”".</summary>
    public static string Removed(string name) => L($"已移除“{name}”", $"Removed “{name}”");

    /// <summary>
    /// Shows the foot under <paramref name="list"/> with <paramref name="message"/>, <paramref name="undo"/> run if Undo
    /// is pressed (or Ctrl+Z) within <paramref name="lifetime"/>. Replaces whatever the foot offered before.
    /// </summary>
    public void Offer(string message, string list, Action undo, TimeSpan? lifetime = null)
    {
        List = list;
        Message = message;
        _undo = undo;
        _timer ??= CreateTimer();
        if (_timer is { } timer)
        {
            timer.Stop();
            timer.Interval = lifetime ?? UndoableRemovals.Lifetime;
            timer.Start();
        }
        Changed?.Invoke();
        if (_announcer is FrameworkElement from) PageBase.Announce(from, message + ". " + L("按 Ctrl+Z 撤销", "Press Ctrl+Z to undo"), important: false);
    }

    /// <summary>For the UI snapshots (<c>crowded-&lt;lang&gt;-style-undo.png</c>): the foot showing, undoing nothing, with no timer.</summary>
    public void ShowSample(string message, string list)
    {
        List = list;
        Message = message;
        _undo = null;
        Changed?.Invoke();
    }

    /// <summary>Undo: runs what the removal offered, once, and closes the foot.</summary>
    public void Undo()
    {
        var undo = _undo;
        if (List is null || undo is null) return;
        Dismiss();
        undo();
    }

    /// <summary>Something else changed the page's data: what was offered can't be undone any more.</summary>
    public void Edited()
    {
        if (List is not null) Dismiss();
    }

    /// <summary>Closes the foot without undoing.</summary>
    public void Dismiss()
    {
        _timer?.Stop();
        var shown = List is not null;
        List = null;
        Message = null;
        _undo = null;
        if (shown) Changed?.Invoke();
    }

    /// <summary>
    /// Ctrl+Z on <paramref name="root"/> (the page): Undo while the foot shows. A text box with the focus keeps Ctrl+Z
    /// for its own typing (it handles the key before the page's accelerator).
    /// </summary>
    public void AttachKeys(UIElement root)
    {
        _announcer = root;
        var accelerator = new KeyboardAccelerator { Key = Windows.System.VirtualKey.Z, Modifiers = Windows.System.VirtualKeyModifiers.Control };
        accelerator.Invoked += (_, args) =>
        {
            if (List is null || _undo is null) return;
            if (FocusManager.GetFocusedElement(root.XamlRoot) is TextBox or RichEditBox or PasswordBox) return;
            args.Handled = true;
            Undo();
        };
        root.KeyboardAccelerators.Add(accelerator);
        root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
    }

    private DispatcherQueueTimer? CreateTimer()
    {
        var queue = DispatcherQueue.GetForCurrentThread();
        if (queue is null) return null;
        var timer = queue.CreateTimer();
        timer.IsRepeating = false;
        timer.Tick += (_, _) => Dismiss();
        return timer;
    }
}

/// <summary>
/// The foot of a list (WO-68): while its page's <see cref="UndoFootModel"/> offers an Undo for this list, an Undo arrow,
/// "Removed “Neovim”" and Undo in the accent, on a sheet's row (the section draws the hairline above it). Collapsed
/// otherwise, so the section hides its line too. As macOS' <c>UndoFoot</c>.
/// </summary>
public sealed class UndoFoot : UserControl
{
    private readonly UndoFootModel _model;
    private readonly string _list;
    private readonly TextBlock _message = Ui.Text("", TextRole.Detail, Sheet.SecondaryBrush);

    public UndoFoot(UndoFootModel model, string list)
    {
        _model = model;
        _list = list;
        _message.TextTrimming = TextTrimming.CharacterEllipsis;
        _message.MaxLines = 1;
        _message.VerticalAlignment = VerticalAlignment.Center;
        // Glyphs.Undo is a Segoe glyph the bundled icon font (which Ui.Icon draws with) doesn't have: it drew a blank
        // 16 px before the message (judge 14b). The font's own hooked arrow back is macOS' arrow.uturn.backward's shape,
        // as on the Shortcut page.
        var icon = Ui.Icon(Glyphs.Enter, IconSize.Small, Sheet.SecondaryBrush);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var dot = Ui.Text("·", TextRole.Detail, Sheet.SecondaryBrush);
        dot.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(dot, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var label = Ui.Text(L("撤销", "Undo"), TextRole.Detail, Brand.Theme("SheetAccentBrush", "AccentTextFillColorPrimaryBrush"));
        label.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        var undo = new Button
        {
            Content = label,
            Padding = new Thickness(Space.XS, 0, Space.XS, 0),
            MinHeight = 0,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(undo, L("撤销（Ctrl+Z）", "Undo (Ctrl+Z)"));
        undo.Click += (_, _) => _model.Undo();
        var row = new Grid
        {
            MinHeight = Sheet.RowMinHeight,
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
            _message.MaxWidth = Math.Max(0, e.NewSize.Width - icon.ActualWidth - dot.ActualWidth - undo.ActualWidth - 3 * Space.S);
        Grid.SetColumn(_message, 1);
        Grid.SetColumn(dot, 2);
        Grid.SetColumn(undo, 3);
        row.Children.Add(icon);
        row.Children.Add(_message);
        row.Children.Add(dot);
        row.Children.Add(undo);
        Content = row;
        Update();
        // The model lives as long as the page, as its feet do (a page re-adds the same foot when it redraws a list).
        _model.Changed += Update;
    }

    private void Update()
    {
        var shown = _model.List == _list && _model.Message is not null;
        _message.Text = shown ? _model.Message! : "";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, shown ? _model.Message! : "");
        Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
    }
}
