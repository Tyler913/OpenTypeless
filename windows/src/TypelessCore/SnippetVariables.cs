using System.Globalization;
using System.Text;

namespace TypelessCore;

/// <summary>
/// WO-94: the variables a snippet's expansion can hold, put in when it goes in (like TextExpander's and Raycast's):
/// <list type="bullet">
/// <item><c>{date}</c>: the date, as the app's language writes a medium date ("Dec 20, 2026", "20.12.2026", "2026年12月20日");</item>
/// <item><c>{time}</c>: the time, short ("3:07 PM", "15:07");</item>
/// <item><c>{weekday}</c>: the day of the week, in full ("Sunday", "Sonntag", "星期日");</item>
/// <item><c>{date:FORMAT}</c>: the date and time in a pattern of <c>yyyy</c> (year), <c>MM</c> (month), <c>dd</c> (day),
///   <c>HH</c> (hour, 00–23) and <c>mm</c> (minute), anything else as written: <c>{date:yyyy-MM-dd}</c> is "2026-12-20";</item>
/// <item><c>{clipboard}</c>: the clipboard's text, cut to <see cref="MaxClipboardLength"/> characters, as it is, braces and
///   all (never read for variables of its own);</item>
/// <item><c>{cursor}</c>: where the caret is left once the text is in, where the app it goes into allows that.</item>
/// </list>
/// <c>{{</c> writes a literal <c>{</c>. A name in braces that isn't one of these (<c>{name}</c>, <c>{date:}</c>) stays as
/// typed. Names are told apart in any case (<c>{Date}</c> is <c>{date}</c>); a pattern's letters aren't (<c>MM</c> is the
/// month, <c>mm</c> the minute).
///
/// The words and orders of the dates are this table's, not the system's, so both apps write the very same text: the
/// macOS twin (macos/Sources/TypelessCore/SnippetVariables.swift) is the same code, and both run
/// testdata/snippet-variable-cases.json. They follow CLDR's medium date and short time for each of the app's languages.
/// </summary>
public static class SnippetVariables
{
    public const int MaxClipboardLength = 2000;

    /// <summary>
    /// Stands for <c>{cursor}</c> while the snippets go into the text around them (a noncharacter, which no transcript or
    /// clipboard holds once <see cref="Clean"/> has had it).
    /// </summary>
    internal const char Marker = '\uFDD0';

    /// <summary>A wall-clock moment, in the time zone the text goes in: what the date variables write.</summary>
    public readonly record struct Moment(int Year, int Month, int Day, int Hour, int Minute)
    {
        public static Moment Of(DateTime local) => new(local.Year, local.Month, local.Day, local.Hour, local.Minute);

        public static Moment Now => Of(DateTime.Now);

        /// <summary>0 = Sunday … 6 = Saturday, in the Gregorian calendar (Sakamoto's method).</summary>
        public int Weekday
        {
            get
            {
                int[] t = [0, 3, 2, 5, 0, 3, 5, 1, 4, 6, 2, 4];
                var y = Month < 3 ? Year - 1 : Year;
                return ((y + y / 4 - y / 100 + y / 400 + t[Month - 1] + Day) % 7 + 7) % 7;
            }
        }
    }

    /// <summary>
    /// What the variables write in one dictation: the moment, the app's language (<see cref="AppLanguage"/>'s raw value;
    /// any other is English), and the clipboard, read only when an expansion that goes in holds <c>{clipboard}</c>, and
    /// then once.
    /// </summary>
    public sealed class Context
    {
        private readonly Func<string?> _readClipboard;
        private string? _clipboard;
        private bool _read;

        public Context(Moment now, string language, Func<string?> clipboard)
        {
            Now = now;
            Language = language;
            _readClipboard = clipboard;
        }

        public Moment Now { get; }
        public string Language { get; }

        internal string Clipboard
        {
            get
            {
                if (!_read)
                {
                    _read = true;
                    _clipboard = Clean(_readClipboard() ?? "");
                }
                return _clipboard!;
            }
        }
    }

    /// <summary>
    /// <paramref name="expansion"/> with its variables put in. <c>CaretFromEnd</c>: how many characters (graphemes) of the
    /// text come after its first <c>{cursor}</c>, 0 without one; a later <c>{cursor}</c> is dropped.
    /// </summary>
    public static (string Text, int CaretFromEnd) Expand(string expansion, Moment now, string language, string? clipboard) =>
        Locate(Resolve(expansion, new Context(now, language, () => clipboard)));

    /// <summary>
    /// What <paramref name="expansion"/> would put in now, on one line, for the snippet editor's live line (WO-180): the
    /// variables put in as <see cref="Expand"/> does, the line breaks as ↵, and <paramref name="clipboardWord"/> where the
    /// clipboard would go. The clipboard itself is never read here: nothing passed in could.
    /// </summary>
    public static string Preview(string expansion, Moment now, string language, string clipboardWord) =>
        string.Join(" ↵ ", Expand(expansion, now, language, clipboardWord).Text
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>The expansion has a variable in it (so a preview shows tokens).</summary>
    public static bool HasVariables(string expansion) => Segments(expansion).Any(s => s.IsVariable);

    /// <summary>
    /// The expansion as a preview shows it: its text, with <c>{{</c> as the <c>{</c> it writes, and each variable as typed,
    /// marked, for a token. Nothing is put in.
    /// </summary>
    public static List<(string Text, bool IsVariable)> Segments(string expansion)
    {
        var segments = new List<(string, bool)>();
        var literal = new StringBuilder();
        Scan(expansion, c => literal.Append(c), (typed, _) =>
        {
            if (literal.Length > 0) segments.Add((literal.ToString(), false));
            literal.Clear();
            segments.Add((typed, true));
        });
        if (literal.Length > 0) segments.Add((literal.ToString(), false));
        return segments;
    }

    /// <summary>How many characters (text elements) a snippet's one-line preview shows, at most, before "…".</summary>
    public const int PreviewLimit = 60;

    /// <summary>
    /// The pieces of a one-line preview (see <see cref="Segments"/>) showing at most <paramref name="limit"/> characters
    /// (text elements, as Swift counts them), then "…" (WO-97). A cut falls before a variable, never inside it: a token
    /// shows whole or not at all (only a first one longer than the limit shows whole, so a preview never starts with "…").
    /// Spaces before the "…" go. The same as the macOS app's, with shared cases in
    /// <c>testdata/snippet-variable-cases.json</c> (<c>previewCuts</c>).
    /// </summary>
    public static List<(string Text, bool IsVariable)> PreviewSegments(string line, int limit = PreviewLimit)
    {
        var all = Segments(line);
        if (all.Sum(s => new StringInfo(s.Text).LengthInTextElements) <= limit) return all;
        var shown = new List<(string Text, bool IsVariable)>();
        var used = 0;
        foreach (var segment in all)
        {
            var info = new StringInfo(segment.Text);
            var length = info.LengthInTextElements;
            if (used + length <= limit)
            {
                shown.Add(segment);
                used += length;
                continue;
            }
            if (segment.IsVariable)
            {
                if (shown.Count == 0) shown.Add(segment);
            }
            else if (limit > used)
            {
                shown.Add((info.SubstringByTextElements(0, limit - used), false));
            }
            break;
        }
        if (shown.Count > 0 && !shown[^1].IsVariable) shown[^1] = (shown[^1].Text.TrimEnd() + "…", false);
        else shown.Add(("…", false));
        return shown;
    }

    /// <summary>The one-line preview's text, cut as <see cref="PreviewSegments"/> cuts it.</summary>
    public static string PreviewText(string line, int limit = PreviewLimit) => string.Concat(PreviewSegments(line, limit).Select(s => s.Text));

    // MARK: Inside

    /// <summary>The expansion with its variables put in, and <see cref="Marker"/> where its first <c>{cursor}</c> is.</summary>
    internal static string Resolve(string expansion, Context context)
    {
        var output = new StringBuilder(expansion.Length);
        var cursor = false;
        Scan(expansion, c => { if (c != Marker) output.Append(c); }, (_, name) =>
        {
            switch (name)
            {
                case "cursor":
                    if (!cursor) output.Append(Marker);
                    cursor = true;
                    break;
                case "clipboard":
                    output.Append(context.Clipboard);
                    break;
                default:
                    output.Append(Value(name, context.Now, context.Language));
                    break;
            }
        });
        return output.ToString();
    }

    /// <summary>The text without its marker, and how many characters came after the marker.</summary>
    internal static (string Text, int CaretFromEnd) Locate(string marked)
    {
        var at = marked.IndexOf(Marker);
        if (at < 0) return (marked, 0);
        var after = marked[(at + 1)..].Replace(Marker.ToString(), "");
        var text = marked[..at] + after;
        return (text, Graphemes(after));
    }

    /// <summary>
    /// Where the caret goes in the text as it went in (<paramref name="inserted"/>: fitted to the text around the cursor,
    /// with the line breaks said around it), for an expanded text whose caret was <paramref name="caretFromEnd"/>
    /// characters from its end: as many characters from the end as come after the part that followed the caret. Null
    /// when that part isn't the inserted text's last, so the caret is left where the insertion put it.
    /// </summary>
    public static int? CaretInInserted(string inserted, string expanded, int caretFromEnd)
    {
        if (caretFromEnd <= 0) return null;
        var info = StringInfo.ParseCombiningCharacters(expanded);
        if (caretFromEnd > info.Length) return null;
        var tail = expanded[info[info.Length - caretFromEnd]..];
        var at = inserted.LastIndexOf(tail, StringComparison.Ordinal);
        if (at < 0) return null;
        // Only what the insertion added at the end may follow the tail: spaces and line breaks.
        var rest = inserted[(at + tail.Length)..];
        if (rest.Any(c => !char.IsWhiteSpace(c))) return null;
        return Graphemes(inserted[at..]);
    }

    /// <summary>The text's characters (graphemes), as Swift counts a string.</summary>
    internal static int Graphemes(string text) => text.Length == 0 ? 0 : new StringInfo(text).LengthInTextElements;

    /// <summary>Clipboard text as it goes in: no marker, at most <see cref="MaxClipboardLength"/> characters.</summary>
    private static string Clean(string clipboard)
    {
        var text = clipboard.Replace(Marker.ToString(), "");
        var starts = StringInfo.ParseCombiningCharacters(text);
        return starts.Length > MaxClipboardLength ? text[..starts[MaxClipboardLength]] : text;
    }

    /// <summary>
    /// Reads the expansion: each character of its text goes to <paramref name="literal"/> (<c>{{</c> as one <c>{</c>),
    /// each variable to <paramref name="variable"/> as typed and by its name, lowercased (<c>date:</c> keeps its
    /// pattern as typed). A brace that doesn't open a variable is text, and reading goes on right after it.
    /// </summary>
    private static void Scan(string expansion, Action<char> literal, Action<string, string> variable)
    {
        var i = 0;
        while (i < expansion.Length)
        {
            var c = expansion[i];
            if (c != '{')
            {
                literal(c);
                i++;
                continue;
            }
            if (i + 1 < expansion.Length && expansion[i + 1] == '{')
            {
                literal('{');
                i += 2;
                continue;
            }
            var close = expansion.IndexOf('}', i + 1);
            var name = close < 0 ? null : Known(expansion[(i + 1)..close]);
            if (name == null)
            {
                literal('{');
                i++;
                continue;
            }
            variable(expansion[i..(close + 1)], name);
            i = close + 1;
        }
    }

    /// <summary>The variable's name as matched ("date", "date:yyyy-MM-dd"), or null for anything else.</summary>
    private static string? Known(string inside)
    {
        var colon = inside.IndexOf(':');
        var name = Lower(colon < 0 ? inside : inside[..colon]);
        if (colon >= 0)
        {
            var pattern = inside[(colon + 1)..];
            return name == "date" && pattern.Length > 0 && pattern.IndexOf('{') < 0 ? "date:" + pattern : null;
        }
        return name is "date" or "time" or "weekday" or "clipboard" or "cursor" ? name : null;
    }

    /// <summary>ASCII letters lowercased, nothing else: names are ASCII, and the twins must agree on every other character.</summary>
    private static string Lower(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text) builder.Append(c is >= 'A' and <= 'Z' ? (char)(c + 32) : c);
        return builder.ToString();
    }

    // MARK: Dates

    private static string Value(string name, Moment now, string language)
    {
        if (name.StartsWith("date:", StringComparison.Ordinal)) return Pattern(name[5..], now);
        var table = Table(language);
        return name switch
        {
            "date" => table.Date(now),
            "time" => table.Time(now),
            _ => table.Weekdays[now.Weekday],
        };
    }

    /// <summary>A <c>{date:…}</c> pattern: <c>yyyy</c>, <c>MM</c>, <c>dd</c>, <c>HH</c>, <c>mm</c>, read left to right.</summary>
    private static string Pattern(string pattern, Moment now)
    {
        var output = new StringBuilder();
        var i = 0;
        while (i < pattern.Length)
        {
            var rest = pattern.AsSpan(i);
            if (rest.StartsWith("yyyy", StringComparison.Ordinal)) { output.Append(Digits(now.Year, 4)); i += 4; }
            else if (rest.StartsWith("MM", StringComparison.Ordinal)) { output.Append(Digits(now.Month, 2)); i += 2; }
            else if (rest.StartsWith("dd", StringComparison.Ordinal)) { output.Append(Digits(now.Day, 2)); i += 2; }
            else if (rest.StartsWith("HH", StringComparison.Ordinal)) { output.Append(Digits(now.Hour, 2)); i += 2; }
            else if (rest.StartsWith("mm", StringComparison.Ordinal)) { output.Append(Digits(now.Minute, 2)); i += 2; }
            else { output.Append(pattern[i]); i++; }
        }
        return output.ToString();
    }

    private static string Digits(int value, int width) => value.ToString(CultureInfo.InvariantCulture).PadLeft(width, '0');

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    private sealed record LanguageTable(Func<Moment, string> Date, Func<Moment, string> Time, string[] Weekdays);

    private static string Hour12(Moment m) => N(m.Hour % 12 == 0 ? 12 : m.Hour % 12) + ":" + Digits(m.Minute, 2);
    private static string Hour24(Moment m) => Digits(m.Hour, 2) + ":" + Digits(m.Minute, 2);
    private static string Hour24Short(Moment m) => N(m.Hour) + ":" + Digits(m.Minute, 2);

    private static readonly string[] EnMonths = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    private static readonly string[] EsMonths = ["ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sept", "oct", "nov", "dic"];
    private static readonly string[] PtMonths = ["jan.", "fev.", "mar.", "abr.", "mai.", "jun.", "jul.", "ago.", "set.", "out.", "nov.", "dez."];
    private static readonly string[] FrMonths = ["janv.", "févr.", "mars", "avr.", "mai", "juin", "juil.", "août", "sept.", "oct.", "nov.", "déc."];
    private static readonly string[] RuMonths = ["янв.", "февр.", "мар.", "апр.", "мая", "июн.", "июл.", "авг.", "сент.", "окт.", "нояб.", "дек."];

    // Declared after the month names they read: static fields are set in the order they're written.
    private static readonly LanguageTable En = new(
        m => $"{EnMonths[m.Month - 1]} {N(m.Day)}, {N(m.Year)}",
        m => Hour12(m) + (m.Hour < 12 ? " AM" : " PM"),
        ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"]);

    private static readonly LanguageTable Zh = new(
        m => $"{N(m.Year)}年{N(m.Month)}月{N(m.Day)}日",
        Hour24,
        ["星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六"]);

    private static readonly LanguageTable Ja = new(
        m => $"{N(m.Year)}/{Digits(m.Month, 2)}/{Digits(m.Day, 2)}",
        Hour24Short,
        ["日曜日", "月曜日", "火曜日", "水曜日", "木曜日", "金曜日", "土曜日"]);

    private static readonly LanguageTable Ko = new(
        m => $"{N(m.Year)}. {N(m.Month)}. {N(m.Day)}.",
        m => (m.Hour < 12 ? "오전 " : "오후 ") + Hour12(m),
        ["일요일", "월요일", "화요일", "수요일", "목요일", "금요일", "토요일"]);

    private static readonly LanguageTable Es = new(
        m => $"{N(m.Day)} {EsMonths[m.Month - 1]} {N(m.Year)}",
        Hour24Short,
        ["domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado"]);

    private static readonly LanguageTable Pt = new(
        m => $"{N(m.Day)} de {PtMonths[m.Month - 1]} de {N(m.Year)}",
        Hour24,
        ["domingo", "segunda-feira", "terça-feira", "quarta-feira", "quinta-feira", "sexta-feira", "sábado"]);

    private static readonly LanguageTable Fr = new(
        m => $"{N(m.Day)} {FrMonths[m.Month - 1]} {N(m.Year)}",
        Hour24,
        ["dimanche", "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi"]);

    private static readonly LanguageTable De = new(
        m => $"{Digits(m.Day, 2)}.{Digits(m.Month, 2)}.{N(m.Year)}",
        Hour24,
        ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"]);

    private static readonly LanguageTable Ru = new(
        m => $"{N(m.Day)} {RuMonths[m.Month - 1]} {N(m.Year)} г.",
        Hour24,
        ["воскресенье", "понедельник", "вторник", "среда", "четверг", "пятница", "суббота"]);

    private static LanguageTable Table(string language) => language switch
    {
        "zh" => Zh,
        "ja" => Ja,
        "ko" => Ko,
        "es" => Es,
        "pt" => Pt,
        "fr" => Fr,
        "de" => De,
        "ru" => Ru,
        _ => En,
    };
}
