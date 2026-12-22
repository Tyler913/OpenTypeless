using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace TypelessCore.Tests;

/// <summary>
/// WO-131: a WinUI <c>TextBox</c> that's single-line when its <c>Text</c> is set keeps only the first line. So in every
/// <c>new TextBox { … }</c> initializer of the app that has <c>AcceptsReturn = true</c>, <c>Text =</c> must come after it.
/// A source-reading guard, so it runs on Linux, where the app itself doesn't build.
/// </summary>
public class MultilineTextBoxTests
{
    /// <summary>Files known to break the rule, each with the order that fixes it. The merge removes the entry.</summary>
    private static readonly Dictionary<string, string> KnownExceptions = new(StringComparer.Ordinal)
    {
        ["UI/Pages/AppsPage.cs"] = "WO-135 fixes it",
    };

    private static readonly Regex TextAssignment = new(@"(?<![A-Za-z0-9_.])Text\s*=(?!=)", RegexOptions.Compiled);
    private static readonly Regex AcceptsReturn = new(@"(?<![A-Za-z0-9_.])AcceptsReturn\s*=\s*true", RegexOptions.Compiled);

    private static string AppSource([CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "src", "OpenTypeless"));

    [Fact]
    public void MultilineTextBoxesSetAcceptsReturnFirst()
    {
        var root = AppSource();
        var files = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();
        Assert.NotEmpty(files);
        var multiline = 0;
        var failures = new List<string>();
        foreach (var path in files)
        {
            var relative = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
            foreach (var (line, ok) in Initializers(File.ReadAllText(path)))
            {
                multiline++;
                if (!ok && !KnownExceptions.ContainsKey(relative)) failures.Add($"{relative}:{line}");
            }
        }
        Assert.True(multiline >= 4, $"Only {multiline} multi-line TextBox initializers found; the scan is broken.");
        Assert.True(failures.Count == 0,
            "Text is set before AcceptsReturn = true (the box would keep only its first line): " + string.Join(", ", failures));
    }

    [Theory]
    [InlineData("var box = new TextBox { Text = t, AcceptsReturn = true };", false)]
    [InlineData("var box = new TextBox\n{\n    AcceptsReturn = true,\n    Text = t,\n};", true)]
    [InlineData("var box = new TextBox() { PlaceholderText = L(\"{a}\", \"b\"), AcceptsReturn = true, Text = t };", true)]
    [InlineData("var box = new TextBox { Text = t, Header = new TextBlock { Text = \"x\" }, AcceptsReturn = true };", false)]
    public void TheScanTellsTheOrders(string source, bool ok)
    {
        var found = Initializers(source).ToList();
        Assert.Single(found);
        Assert.Equal(ok, found[0].Ok);
    }

    [Fact]
    public void ASingleLineBoxIsNotChecked() =>
        Assert.Empty(Initializers("var box = new TextBox { Text = t, Width = 200 };"));

    /// <summary>Each <c>new TextBox { … }</c> initializer with <c>AcceptsReturn = true</c>: its line, and whether no
    /// <c>Text =</c> comes before that.</summary>
    private static IEnumerable<(int Line, bool Ok)> Initializers(string source)
    {
        foreach (Match match in Regex.Matches(source, @"new\s+TextBox\s*(\(\s*\))?\s*\{"))
        {
            var open = match.Index + match.Length - 1;
            var body = Body(source, open);
            if (body is null) continue;
            var accepts = AcceptsReturn.Match(body);
            if (!accepts.Success) continue;
            var text = TextAssignment.Match(body);
            var line = source.Take(match.Index).Count(c => c == '\n') + 1;
            yield return (line, !text.Success || text.Index > accepts.Index);
        }
    }

    /// <summary>The text between the brace at <paramref name="open"/> and its match, string and char literals
    /// skipped; null if it never closes.</summary>
    private static string? Body(string source, int open)
    {
        var depth = 0;
        for (var i = open; i < source.Length; i++)
        {
            var c = source[i];
            if (c == '"' || c == '\'')
            {
                for (i++; i < source.Length && source[i] != c; i++)
                {
                    if (source[i] == '\\') i++;
                }
                continue;
            }
            if (c == '{') depth++;
            else if (c == '}' && --depth == 0) return source.Substring(open + 1, i - open - 1);
        }
        return null;
    }
}
