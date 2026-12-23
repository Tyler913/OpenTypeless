using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.Core;

namespace OpenTypeless.UI;

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes its size from a TextRole, icons an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

/// <summary>
/// The Scratchpad's editor: plain text, its lines as far apart as macOS' (WO-185). A <see cref="TextBox"/> has no line
/// height to set, so it's a <see cref="RichEditBox"/> that only ever holds plain text: what's pasted loses its look, the
/// formatting keys do nothing, and what's copied is plain.
/// </summary>
internal sealed class NoteEditor
{
    /// <summary>
    /// A line's height in points: 24 px, TextRole.Reading's 1.6 of its 15, as macOS' editor (15 pt and 6 between lines).
    /// At least that, so a line with an emoji or another script's taller letters isn't cut.
    /// </summary>
    private const float LineHeight = 18;
    /// <summary>The plain text on the clipboard (CF_UNICODETEXT), for <see cref="ITextRange.Paste"/>.</summary>
    private const int UnicodeText = 13;

    /// <summary>The control itself, to place and focus.</summary>
    public RichEditBox Box { get; }

    /// <summary>What the box held when it was last read or set: its event also comes for a note being shown.</summary>
    private string _known = "";

    /// <summary>The user (or a dictation) changed the text, now this, with "\n" between lines.</summary>
    public event Action<string>? Edited;

    public NoteEditor()
    {
        var clear = new SolidColorBrush(Colors.Transparent);
        Box = new RichEditBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontSize = Ui.Text("", TextRole.Reading).FontSize,
            BorderThickness = new Thickness(0),
            Background = clear,
            // Bold, italic and underline: their keys, and their buttons on the right-click menu.
            DisabledFormattingAccelerators = DisabledFormattingAccelerators.All,
            ClipboardCopyFormat = RichEditClipboardFormat.PlainText,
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
        Box.Paste += (_, e) =>
        {
            e.Handled = true;
            if (Box.Document.Selection.CanPaste(UnicodeText)) Box.Document.Selection.Paste(UnicodeText);
        };
        Box.PreviewKeyDown += (_, e) => e.Handled = IsFormattingKey(e.Key) || e.Handled;
        Box.TextChanged += (_, _) => TakeEdits();
        SpaceLines();
    }

    /// <summary>
    /// Reports what was typed since the box was last read. The box says so itself a moment after each change; asked
    /// before another note is shown, so nothing typed just before goes missing.
    /// </summary>
    public void TakeEdits()
    {
        var text = Raw();
        if (text == _known) return;
        _known = text;
        Edited?.Invoke(ToNote(text));
    }

    /// <summary>Shows <paramref name="text"/>, with an undo history of its own, the cursor at <paramref name="caret"/> (at its end without one).</summary>
    public void Show(string text, int? caret = null)
    {
        Box.Document.SetText(TextSetOptions.None, ToBox(text));
        SpaceLines();
        Box.Document.ClearUndoRedoHistory();
        // As the box gives it back, which may not be to the letter what it was given: only a change from this is an edit.
        _known = Raw();
        var at = Math.Min(caret ?? _known.Length, _known.Length);
        Box.Document.Selection.SetRange(at, at);
    }

    /// <summary>Where the cursor is (a selection's start).</summary>
    public int Caret => Box.Document.Selection.StartPosition;

    /// <summary>The keyboard in the box, the cursor at the text's end.</summary>
    public void FocusAtEnd()
    {
        Box.Focus(FocusState.Programmatic);
        var end = Raw().Length;
        Box.Document.Selection.SetRange(end, end);
        Box.Document.Selection.ScrollIntoView(PointOptions.None);
    }

    /// <summary>
    /// Types <paramref name="text"/> over the selection, or at the cursor, as one change Undo takes back.
    /// <paramref name="fit"/> gets it with the text before and after to fit it to them.
    /// </summary>
    public void Insert(string text, Func<string, string, string, string>? fit)
    {
        var all = Raw();
        var selection = Box.Document.Selection;
        // A selection to the very end takes in the box's own last line break.
        var start = Math.Clamp(selection.StartPosition, 0, all.Length);
        var end = Math.Clamp(selection.EndPosition, start, all.Length);
        if (fit != null) text = fit(text, ToNote(all[..start]), ToNote(all[end..]));
        Box.Document.BeginUndoGroup();
        try
        {
            selection.SetRange(start, end);
            selection.SetText(TextSetOptions.None, ToBox(text));
            selection.Collapse(false);
        }
        finally
        {
            Box.Document.EndUndoGroup();
        }
        selection.ScrollIntoView(PointOptions.None);
    }

    /// <summary>The box's text as it keeps it, without the line break it always ends with.</summary>
    private string Raw()
    {
        Box.Document.GetText(TextGetOptions.None, out var text);
        return text.EndsWith('\r') ? text[..^1] : text;
    }

    /// <summary>The line height on the text there and on what's typed or dictated next.</summary>
    private void SpaceLines()
    {
        var next = Box.Document.GetDefaultParagraphFormat();
        next.SetLineSpacing(LineSpacingRule.AtLeast, LineHeight);
        Box.Document.SetDefaultParagraphFormat(next);
        Box.Document.GetRange(0, TextConstants.MaxUnitCount).ParagraphFormat.SetLineSpacing(LineSpacingRule.AtLeast, LineHeight);
    }

    /// <summary>
    /// A key with which the box would change how the text looks: Ctrl with E, R, J, L (alignment), 1, 2, 5 (line spacing)
    /// or = (raised and lowered letters), and Ctrl+Shift with A (capitals), "," or "." (size). With Alt down it's AltGr,
    /// which types a character.
    /// </summary>
    private static bool IsFormattingKey(VirtualKey key)
    {
        if (!IsDown(VirtualKey.Control) || IsDown(VirtualKey.Menu)) return false;
        return key is VirtualKey.E or VirtualKey.R or VirtualKey.J or VirtualKey.L or VirtualKey.Number1 or VirtualKey.Number2
                   or VirtualKey.Number5 or (VirtualKey)0xBB
               || IsDown(VirtualKey.Shift) && key is VirtualKey.A or (VirtualKey)0xBC or (VirtualKey)0xBE;
    }

    private static bool IsDown(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    /// <summary>The box keeps line breaks as "\r", and Shift+Enter's as "\v"; the notes keep "\n", as on macOS.</summary>
    private static string ToNote(string text) => text.Replace('\r', '\n').Replace('\v', '\n');

    private static string ToBox(string text) => text.Replace("\r\n", "\r").Replace('\n', '\r');
}
