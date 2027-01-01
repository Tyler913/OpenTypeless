using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole, icons an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

/// <summary>
/// The Scratchpad's editor: a plain <see cref="TextBox"/> in the reading role's size. It has no line height to set, so its
/// lines keep the font's own (about 20, against macOS' 24): a rich edit box could match them, but it would change typing,
/// undo and input methods in the one place people write by hand, for 4 px (WO-185).
/// </summary>
internal sealed class NoteEditor
{
    /// <summary>The control itself, to place and focus.</summary>
    public TextBox Box { get; }

    /// <summary>What the box held when it was last read or set: its event also comes for a note being shown.</summary>
    private string _known = "";

    /// <summary>The text went under the editor's top edge (true), or is at its top again.</summary>
    public event Action<bool>? Scrolled;

    /// <summary>The user (or a dictation) changed the text, now this, with "\n" between lines.</summary>
    public event Action<string>? Edited;

    public NoteEditor()
    {
        var clear = new SolidColorBrush(Colors.Transparent);
        Box = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontSize = Ui.Text("", TextRole.Reading).FontSize,
            BorderThickness = new Thickness(0),
            Background = clear,
        };
        // A page to write on rather than a field in a form: no box, no underline, whatever its state.
        foreach (var key in new[]
                 {
                     "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused",
                     "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused",
                 })
        {
            Box.Resources[key] = clear;
        }
        ScrollViewer.SetVerticalScrollBarVisibility(Box, ScrollBarVisibility.Auto);
        Box.TextChanged += (_, _) => TakeEdits();
        // The box scrolls its text in a viewer of its own, there once it's loaded.
        Box.Loaded += (_, _) =>
        {
            if (_scroll != null || PageBase.Descendants<ScrollViewer>(Box).FirstOrDefault() is not { } scroll) return;
            _scroll = scroll;
            scroll.ViewChanged += (_, _) => Scrolled?.Invoke(scroll.VerticalOffset > 0.5);
        };
    }

    private ScrollViewer? _scroll;

    /// <summary>
    /// Reports what was typed since the box was last read. The box says so itself a moment after each change; asked
    /// before another note is shown, so nothing typed just before goes missing.
    /// </summary>
    public void TakeEdits()
    {
        var text = Box.Text;
        if (text == _known) return;
        _known = text;
        Edited?.Invoke(ToNote(text));
    }

    /// <summary>Shows <paramref name="text"/>, the cursor at <paramref name="caret"/> (at its end without one).</summary>
    public void Show(string text, int? caret = null)
    {
        Box.Text = ToBox(text);
        // As the box gives it back, which may not be to the letter what it was given: only a change from this is an edit.
        _known = Box.Text;
        Box.Select(Math.Min(caret ?? _known.Length, _known.Length), 0);
    }

    /// <summary>Where the cursor is (a selection's start).</summary>
    public int Caret => Box.SelectionStart;

    /// <summary>The keyboard in the box, the cursor at the text's end.</summary>
    public void FocusAtEnd()
    {
        Box.Focus(FocusState.Programmatic);
        Box.Select(Box.Text.Length, 0);
    }

    /// <summary>
    /// Types <paramref name="text"/> over the selection, or at the cursor, as one change Undo takes back.
    /// <paramref name="fit"/> gets it with the text before and after to fit it to them.
    /// </summary>
    public void Insert(string text, Func<string, string, string, string>? fit)
    {
        var all = Box.Text;
        var start = Math.Clamp(Box.SelectionStart, 0, all.Length);
        var length = Math.Clamp(Box.SelectionLength, 0, all.Length - start);
        if (fit != null) text = fit(text, ToNote(all[..start]), ToNote(all[(start + length)..]));
        var typed = ToBox(text);
        Box.SelectedText = typed;
        Box.Select(start + typed.Length, 0);
    }

    /// <summary>The box keeps line breaks as "\r"; the notes keep "\n", as on macOS.</summary>
    private static string ToNote(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    private static string ToBox(string text) => text.Replace("\r\n", "\r").Replace('\n', '\r');
}
