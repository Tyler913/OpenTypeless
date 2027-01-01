using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>
/// A search's row with what was typed in it set heavier (<see cref="FoundText"/>), so it's plain why the row is there: a
/// heading's weight in the text's own size and colour, never a coloured mark. The settings search and the Scratchpad's.
/// </summary>
internal static class FoundRuns
{
    /// <summary>
    /// Gives <paramref name="block"/> <paramref name="text"/>, its first <paramref name="query"/> heavier; the text as it is
    /// where it doesn't hold it. <paramref name="wordStarts"/> as <see cref="FoundText.In"/>.
    /// </summary>
    public static void Fill(TextBlock block, string text, string? query, bool wordStarts = false)
    {
        if (query == null || FoundText.In(text, query, wordStarts) is not var (start, length))
        {
            block.Text = text;
            return;
        }
        block.Inlines.Clear();
        if (start > 0) block.Inlines.Add(new Run { Text = text[..start] });
        // SemiBold, and Bold in Chinese, Japanese and Korean, as the headings are.
        block.Inlines.Add(new Run { Text = text.Substring(start, length), FontWeight = Ui.Text("", TextRole.Headline).FontWeight });
        if (start + length < text.Length) block.Inlines.Add(new Run { Text = text[(start + length)..] });
    }
}
