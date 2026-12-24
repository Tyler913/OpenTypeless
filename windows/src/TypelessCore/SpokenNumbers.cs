namespace TypelessCore;

/// <summary>
/// The numbers in a text, however they're written (WO-205): "1,500", "1.500", "1 500", "1.5k" and "fifteen hundred" are one
/// number, and so are "3:30 pm", "15.30 Uhr" and 三点半's parts. Read twice over by <see cref="ModeAnswerCheck"/>: strictly in
/// what was said, and as loosely as it goes in a mode's answer, where a number that might be meant counts as there. Numbers in
/// words are read in English, German, French, Spanish, Portuguese and Chinese (with Japanese' characters).
/// </summary>
/// <remarks>Texts are read as Unicode scalars, so the macOS app's <c>SpokenNumbers</c> takes the very same steps.</remarks>
internal static class SpokenNumbers
{
    /// <summary>One number of a text.</summary>
    internal sealed class Number
    {
        /// <summary>What it may mean, each a list of values in thousandths that have to be there together: "3.30" is 3.3, or 3 and 30.</summary>
        internal List<long[]> Readings = [];
        /// <summary>Where it stands in the scalars.</summary>
        internal int Start, End;
        /// <summary>Its digits as written, without what's between them; "" for one in words.</summary>
        internal string Digits = "";
        /// <summary>In words.</summary>
        internal bool Spoken;
        /// <summary>Part of a name ("GPT-5", "B2B"), or words that aren't one number for certain ("七八百").</summary>
        internal bool Loose;
        internal bool Percent;
    }

    internal const long Unit = 1000;

    // MARK: Characters

    /// <summary>The scalars of <paramref name="text"/>, lower-case, with full-width forms as ASCII and one kind of apostrophe.</summary>
    internal static int[] Scalars(string text)
    {
        var result = new List<int>(text.Length);
        foreach (var rune in text.ToLowerInvariant().EnumerateRunes())
        {
            var v = rune.Value;
            if (v is >= 0xFF01 and <= 0xFF5E) v -= 0xFEE0;
            result.Add(v is 0x2019 or 0x02BC ? '\'' : v);
        }
        return result.ToArray();
    }

    internal static string Text(int[] scalars, int start, int end)
    {
        var text = new System.Text.StringBuilder(end - start);
        for (var i = start; i < end; i++) text.Append(char.ConvertFromUtf32(scalars[i]));
        return text.ToString();
    }

    internal static bool IsDigit(int c) => c is >= '0' and <= '9';

    /// <summary>A letter of a script that puts spaces between its words.</summary>
    internal static bool IsLetter(int c) =>
        c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= 0xC0 and <= 0x24F and not 0xD7 and not 0xF7 or >= 0x370 and <= 0x52F
            or >= 0x1E00 and <= 0x1FFF or >= 0xAC00 and <= 0xD7A3;

    internal static bool IsCjk(int c) => c is >= 0x3040 and <= 0x30FF or >= 0x3400 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF;

    private static bool IsSpace(int c) => c is ' ' or 0xA0 or 0x202F or 0x2009 or '\t';

    // MARK: Words

    /// <summary>What a word adds to a number: a value, or a factor of 100 and more.</summary>
    private static readonly Dictionary<string, Dictionary<string, long>> Values = new()
    {
        ["en"] = new()
        {
            ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8,
            ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15,
            ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40,
            ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
            ["first"] = 1, ["third"] = 3, ["fourth"] = 4, ["fifth"] = 5, ["sixth"] = 6, ["seventh"] = 7, ["eighth"] = 8, ["ninth"] = 9,
            ["tenth"] = 10, ["eleventh"] = 11, ["twelfth"] = 12, ["thirteenth"] = 13, ["fourteenth"] = 14, ["fifteenth"] = 15,
            ["sixteenth"] = 16, ["seventeenth"] = 17, ["eighteenth"] = 18, ["nineteenth"] = 19, ["twentieth"] = 20, ["thirtieth"] = 30,
            ["hundred"] = 100, ["thousand"] = 1000, ["million"] = 1_000_000, ["billion"] = 1_000_000_000,
        },
        ["de"] = new()
        {
            ["null"] = 0, ["ein"] = 1, ["eins"] = 1, ["zwei"] = 2, ["zwo"] = 2, ["drei"] = 3, ["vier"] = 4, ["fünf"] = 5, ["sechs"] = 6,
            ["sieben"] = 7, ["acht"] = 8, ["neun"] = 9, ["zehn"] = 10, ["elf"] = 11, ["zwölf"] = 12, ["dreizehn"] = 13, ["vierzehn"] = 14,
            ["fünfzehn"] = 15, ["sechzehn"] = 16, ["siebzehn"] = 17, ["achtzehn"] = 18, ["neunzehn"] = 19, ["zwanzig"] = 20,
            ["dreißig"] = 30, ["dreissig"] = 30, ["vierzig"] = 40, ["fünfzig"] = 50, ["sechzig"] = 60, ["siebzig"] = 70, ["achtzig"] = 80,
            ["neunzig"] = 90, ["erst"] = 1, ["dritt"] = 3, ["siebt"] = 7,
            ["hundert"] = 100, ["tausend"] = 1000, ["million"] = 1_000_000, ["millionen"] = 1_000_000, ["milliarde"] = 1_000_000_000,
            ["milliarden"] = 1_000_000_000,
        },
        ["fr"] = new()
        {
            ["zéro"] = 0, ["un"] = 1, ["une"] = 1, ["deux"] = 2, ["trois"] = 3, ["quatre"] = 4, ["cinq"] = 5, ["six"] = 6, ["sept"] = 7,
            ["huit"] = 8, ["neuf"] = 9, ["dix"] = 10, ["onze"] = 11, ["douze"] = 12, ["treize"] = 13, ["quatorze"] = 14, ["quinze"] = 15,
            ["seize"] = 16, ["vingt"] = 20, ["vingts"] = 20, ["trente"] = 30, ["quarante"] = 40, ["cinquante"] = 50, ["soixante"] = 60,
            ["septante"] = 70, ["huitante"] = 80, ["nonante"] = 90, ["premier"] = 1, ["première"] = 1,
            ["cent"] = 100, ["cents"] = 100, ["mille"] = 1000, ["million"] = 1_000_000, ["millions"] = 1_000_000,
            ["milliard"] = 1_000_000_000, ["milliards"] = 1_000_000_000,
        },
        ["es"] = new()
        {
            ["cero"] = 0, ["un"] = 1, ["uno"] = 1, ["una"] = 1, ["dos"] = 2, ["tres"] = 3, ["cuatro"] = 4, ["cinco"] = 5, ["seis"] = 6,
            ["siete"] = 7, ["ocho"] = 8, ["nueve"] = 9, ["diez"] = 10, ["once"] = 11, ["doce"] = 12, ["trece"] = 13, ["catorce"] = 14,
            ["quince"] = 15, ["dieciséis"] = 16, ["diecisiete"] = 17, ["dieciocho"] = 18, ["diecinueve"] = 19, ["veinte"] = 20,
            ["veintiuno"] = 21, ["veintiún"] = 21, ["veintiuna"] = 21, ["veintidós"] = 22, ["veintitrés"] = 23, ["veinticuatro"] = 24,
            ["veinticinco"] = 25, ["veintiséis"] = 26, ["veintisiete"] = 27, ["veintiocho"] = 28, ["veintinueve"] = 29, ["treinta"] = 30,
            ["cuarenta"] = 40, ["cincuenta"] = 50, ["sesenta"] = 60, ["setenta"] = 70, ["ochenta"] = 80, ["noventa"] = 90,
            ["doscientos"] = 200, ["trescientos"] = 300, ["cuatrocientos"] = 400, ["quinientos"] = 500, ["seiscientos"] = 600,
            ["setecientos"] = 700, ["ochocientos"] = 800, ["novecientos"] = 900,
            ["cien"] = 100, ["ciento"] = 100, ["mil"] = 1000, ["millón"] = 1_000_000, ["millones"] = 1_000_000,
        },
        ["pt"] = new()
        {
            ["zero"] = 0, ["um"] = 1, ["uma"] = 1, ["dois"] = 2, ["duas"] = 2, ["três"] = 3, ["quatro"] = 4, ["cinco"] = 5, ["seis"] = 6,
            ["sete"] = 7, ["oito"] = 8, ["nove"] = 9, ["dez"] = 10, ["onze"] = 11, ["doze"] = 12, ["treze"] = 13, ["catorze"] = 14,
            ["quatorze"] = 14, ["quinze"] = 15, ["dezesseis"] = 16, ["dezasseis"] = 16, ["dezessete"] = 17, ["dezassete"] = 17,
            ["dezoito"] = 18, ["dezenove"] = 19, ["dezanove"] = 19, ["vinte"] = 20, ["trinta"] = 30, ["quarenta"] = 40, ["cinquenta"] = 50,
            ["sessenta"] = 60, ["setenta"] = 70, ["oitenta"] = 80, ["noventa"] = 90, ["duzentos"] = 200, ["trezentos"] = 300,
            ["quatrocentos"] = 400, ["quinhentos"] = 500, ["seiscentos"] = 600, ["setecentos"] = 700, ["oitocentos"] = 800,
            ["novecentos"] = 900, ["cem"] = 100, ["cento"] = 100, ["mil"] = 1000, ["milhão"] = 1_000_000, ["milhões"] = 1_000_000,
        },
    };

    /// <summary>The languages <see cref="Values"/> has, in the order an answer is read in.</summary>
    internal static readonly string[] Languages = ["en", "de", "fr", "es", "pt"];

    /// <summary>What may stand between the words of one number.</summary>
    private static readonly Dictionary<string, string> Joints = new() { ["en"] = "and", ["de"] = "und", ["fr"] = "et", ["es"] = "y", ["pt"] = "e" };

    /// <summary>What a decimal is said with: "three point five".</summary>
    private static readonly HashSet<string> Points = ["point", "komma", "virgule", "coma", "vírgula"];

    /// <summary>The words that multiply the digits before them, attached or after a space.</summary>
    private static readonly Dictionary<string, long> Multipliers = new()
    {
        ["k"] = 1000, ["tsd"] = 1000, ["thousand"] = 1000, ["tausend"] = 1000, ["mille"] = 1000, ["mil"] = 1000, ["hundred"] = 100, ["hundert"] = 100,
        ["mio"] = 1_000_000, ["mn"] = 1_000_000, ["million"] = 1_000_000, ["millions"] = 1_000_000, ["millionen"] = 1_000_000, ["millón"] = 1_000_000,
        ["millones"] = 1_000_000, ["milhão"] = 1_000_000, ["milhões"] = 1_000_000, ["mrd"] = 1_000_000_000, ["bn"] = 1_000_000_000,
        ["billion"] = 1_000_000_000, ["milliarde"] = 1_000_000_000, ["milliarden"] = 1_000_000_000, ["milliard"] = 1_000_000_000,
        ["milliards"] = 1_000_000_000,
    };

    /// <summary>What may be attached to digits without making a name of them.</summary>
    private static readonly HashSet<string> Attached =
    [
        "st", "nd", "rd", "th", "er", "e", "ème", "eme", "re", "de", "ste", "ten", "te", "ter", "am", "pm", "h", "hr", "hrs", "min", "s", "sec",
        "ms", "km", "kg", "g", "m", "cm", "mm", "l", "ml", "kb", "mb", "gb", "tb", "x", "c", "f", "b", "º", "ª", "o", "a", "p", "w", "y", "d",
        "usd", "eur", "€", "uhr", "kwh", "kw", "v", "%", "fach", "mal", "ers", "시", "분", "월", "일", "년", "명", "개", "원",
    ];

    // MARK: Reading

    /// <summary>The numbers of <paramref name="text"/> in their order: those in digits and Chinese characters, and those in <paramref name="language"/>'s words.</summary>
    internal static List<Number> Read(int[] text, string? language)
    {
        var numbers = new List<Number>();
        var words = new List<(string Word, int Start, int End)>();
        var percent = -1;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (IsDigit(c))
            {
                var number = Literal(text, i);
                if (percent == i) number.Percent = true;
                numbers.Add(number);
                i = number.End;
            }
            else if (c == '百' && i + 2 < text.Length && text[i + 1] == '分' && text[i + 2] is '之' or '百')
            {
                if (text[i + 2] == '百') numbers.Add(new Number { Readings = [[100 * Unit]], Start = i, End = i + 3, Spoken = true, Percent = true });
                i += 3;
                percent = i;
            }
            else if (HanDigit(c) >= 0 || HanFactor(c) > 0)
            {
                var number = Han(text, i);
                if (percent == i) number.Percent = true;
                numbers.Add(number);
                i = number.End;
            }
            else if (IsLetter(c))
            {
                var start = i;
                while (i < text.Length && (IsLetter(text[i]) || (text[i] == '\'' && i + 1 < text.Length && IsLetter(text[i + 1])))) i++;
                // The letters attached to digits belong to them.
                if (start == 0 || !IsDigit(text[start - 1])) words.Add((Text(text, start, i), start, i));
            }
            else
            {
                i++;
            }
        }
        if (language != null && Values.TryGetValue(language, out var values)) numbers.AddRange(InWords(text, words, language, values));
        numbers.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.End.CompareTo(b.End));
        return numbers;
    }

    /// <summary>The value of the digits in <paramref name="text"/>, in thousandths; null for one too long to be a count of anything.</summary>
    private static long? Whole(int[] text, int start, int end)
    {
        if (end - start > 12) return null;
        long value = 0;
        for (var i = start; i < end; i++) value = value * 10 + (text[i] - '0');
        return value * Unit;
    }

    /// <summary>The digits from <paramref name="start"/> as a fraction, in thousandths.</summary>
    private static long Fraction(int[] text, int start, int end)
    {
        long value = 0, place = 100;
        for (var i = start; i < end && place > 0; i++, place /= 10) value += (text[i] - '0') * place;
        return value;
    }

    private static int DigitsEnd(int[] text, int start)
    {
        var end = start;
        while (end < text.Length && IsDigit(text[end])) end++;
        return end;
    }

    /// <summary>The number in digits that starts at <paramref name="start"/>, with its separators, its unit and its factor.</summary>
    private static Number Literal(int[] text, int start)
    {
        var number = new Number { Start = start };
        var end = DigitsEnd(text, start);
        var first = Whole(text, start, end);
        var parts = new List<(int Start, int End)> { (start, end) };
        // The digits after one separator at `end`, when there are any.
        int After(int from) => from + 1 < text.Length && IsDigit(text[from + 1]) ? DigitsEnd(text, from + 1) : -1;
        var separator = end < text.Length ? text[end] : 0;
        var next = After(end);
        if (first is not { } value)
        {
            number.End = end;
            number.Digits = Text(text, start, end);
            return number;
        }
        if (separator is ':' or 'h' && next == end + 3 && end - start <= 2)
        {
            // A time: "3:30", "15h30", with its seconds.
            parts.Add((end + 1, next));
            end = next;
            if (end < text.Length && text[end] == ':' && After(end) == end + 3)
            {
                parts.Add((end + 1, end + 3));
                end += 3;
            }
            number.Readings.Add(Components(text, parts));
        }
        else if (separator is ',' or '.' or '\'' or ' ' or 0xA0 or 0x202F or 0x2009 && next == end + 4 && end - start <= 3 && text[start] != '0')
        {
            // Groups of three: "1,500", "1.500.000", "2 500".
            var whole = value;
            while (parts.Count < 4 && end < text.Length && text[end] == separator && After(end) == end + 4)
            {
                parts.Add((end + 1, end + 4));
                whole = whole * 1000 + (Whole(text, end + 1, end + 4) ?? 0);
                end += 4;
            }
            var decimalEnd = separator is ',' or '.' or '\'' && end < text.Length && text[end] is ',' or '.' && text[end] != separator ? After(end) : -1;
            if (decimalEnd > 0)
            {
                number.Readings.Add([whole + Fraction(text, end + 1, decimalEnd)]);
                parts.Add((end + 1, decimalEnd));
                end = decimalEnd;
            }
            else
            {
                number.Readings.Add([whole]);
                if (parts.Count == 2 && separator is ',' or '.') number.Readings.Add([value + Fraction(text, parts[1].Start, parts[1].End)]);
                // "Chapter 3 120 pages": with a space it may be two numbers.
                if (separator is not ('.' or '\'')) number.Readings.Add(Components(text, parts));
            }
        }
        else if (separator is ',' or '.' && next > 0)
        {
            while (end < text.Length && text[end] == separator && After(end) is > 0 and var more)
            {
                parts.Add((end + 1, more));
                end = more;
            }
            // "3.5", or the day and the month, the hour and the minutes; with more of them a date, a version or an address.
            if (parts.Count == 2) number.Readings.Add([value + Fraction(text, parts[1].Start, parts[1].End)]);
            if (parts.Count > 2 || (Whole(text, parts[1].Start, parts[1].End) ?? 0) < 60 * Unit) number.Readings.Add(Components(text, parts));
        }
        else
        {
            number.Readings.Add([value]);
        }
        foreach (var part in parts) number.Digits += Text(text, part.Start, part.End);
        var single = number.Readings[0].Length == 1 ? number.Readings[0][0] : -1;

        // What's attached: a unit, a factor, or the rest of a name.
        var suffixEnd = end;
        while (suffixEnd < text.Length && IsLetter(text[suffixEnd])) suffixEnd++;
        if (suffixEnd > end)
        {
            var suffix = Text(text, end, suffixEnd);
            if (Multipliers.TryGetValue(suffix, out var factor) && single >= 0) number.Readings.Insert(0, [single * factor]);
            else if (suffix is "m" or "b" && single >= 0) number.Readings.Add([single * (suffix == "m" ? 1_000_000 : 1_000_000_000)]);
            else if (!Attached.Contains(suffix)) number.Loose = true;
            end = suffixEnd;
        }
        else if (end < text.Length && HanFactor(text[end]) > 0 && single >= 0)
        {
            (number.Readings, end) = HanSum(text, end, single);
        }
        else if (single >= 0 && end + 1 < text.Length && IsSpace(text[end]) && IsLetter(text[end + 1]))
        {
            var wordEnd = end + 1;
            while (wordEnd < text.Length && IsLetter(text[wordEnd])) wordEnd++;
            if (Multipliers.TryGetValue(Text(text, end + 1, wordEnd), out var factor) && wordEnd - end > 2)
            {
                number.Readings = [[single * factor]];
                end = wordEnd;
            }
        }
        if (start > 0 && (IsLetter(text[start - 1]) || text[start - 1] == '_'
                          || (text[start - 1] is '-' or '.' && start > 1 && IsLetter(text[start - 2])))) number.Loose = true;
        number.End = end;
        var mark = end < text.Length && IsSpace(text[end]) ? end + 1 : end;
        number.Percent = mark < text.Length && (text[mark] is '%' or '‰' || PercentWords.Any(word => StartsWith(text, mark, word)));
        return number;
    }

    private static readonly string[] PercentWords = ["percent", "per cent", "prozent", "pour cent", "por ciento", "por cento", "パーセント", "퍼센트"];

    internal static bool StartsWith(int[] text, int at, string what)
    {
        var i = at;
        foreach (var rune in what.EnumerateRunes())
        {
            if (i >= text.Length || text[i] != rune.Value) return false;
            i++;
        }
        return true;
    }

    /// <summary>The parts as numbers of their own; one that's zero ("3:00", "05.01.") needn't be written.</summary>
    private static long[] Components(int[] text, List<(int Start, int End)> parts) =>
        parts.Select(part => Whole(text, part.Start, part.End) ?? 0).Where((value, index) => value > 0 || index == 0).ToArray();

    // MARK: Chinese characters

    private static int HanDigit(int c) => c switch
    {
        '零' or '〇' => 0, '一' or '幺' => 1, '二' or '两' or '兩' => 2, '三' => 3, '四' => 4, '五' => 5, '六' => 6, '七' => 7, '八' => 8, '九' => 9, _ => -1,
    };

    private static long HanFactor(int c) => c switch
    {
        '十' => 10, '百' => 100, '千' => 1000, '万' or '萬' => 10_000, '亿' or '億' => 100_000_000, _ => 0,
    };

    /// <summary>"3万5千", "3万5", "3万5000": <paramref name="single"/>, the digits before the factor at <paramref name="end"/>, and what follows.</summary>
    private static (List<long[]> Readings, int End) HanSum(int[] text, int end, long single)
    {
        long factor = 1;
        while (end < text.Length && HanFactor(text[end]) > 0)
        {
            factor *= HanFactor(text[end]);
            end++;
        }
        var total = single * factor;
        while (end < text.Length && IsDigit(text[end]))
        {
            var next = DigitsEnd(text, end);
            if (Whole(text, end, next) is not { } more) break;
            var by = next < text.Length ? HanFactor(text[next]) : 0;
            if (by > 0 && by < factor)
            {
                total += more * by;
                factor = by;
                end = next + 1;
                continue;
            }
            if (more < factor * Unit)
            {
                total += next - end == 1 ? more * factor / 10 : more;
                end = next;
            }
            break;
        }
        return ([[total]], end);
    }

    /// <summary>The number in Chinese characters that starts at <paramref name="start"/>.</summary>
    private static Number Han(int[] text, int start)
    {
        var end = start;
        while (end < text.Length && (HanDigit(text[end]) >= 0 || HanFactor(text[end]) > 0)) end++;
        var number = new Number { Start = start, End = end, Spoken = true };
        // 一三八零零一三八: a number read out one by one is its digits, however they're grouped.
        if (end - start >= 2 && IsReadOut(text, start, end))
        {
            for (var i = start; i < end; i++) number.Digits += (char)('0' + HanDigit(text[i]));
        }
        if (HanValue(text, start, end) is { } value)
        {
            number.Readings.Add([value * Unit]);
            // 三点五: 3.5, or five past three.
            if (end + 1 < text.Length && text[end] is '点' or '點' && HanDigit(text[end + 1]) >= 0)
            {
                var last = end + 1;
                while (last < text.Length && HanDigit(text[last]) >= 0) last++;
                if (last == text.Length || HanFactor(text[last]) == 0)
                {
                    long fraction = 0, place = 100, minutes = 0;
                    for (var i = end + 1; i < last; i++, place /= 10)
                    {
                        fraction += HanDigit(text[i]) * place;
                        minutes = minutes * 10 + HanDigit(text[i]);
                    }
                    number.Readings = [[value * Unit + fraction], [value * Unit, minutes * Unit]];
                    number.Loose = true;
                    number.End = last;
                }
            }
        }
        else
        {
            // 七八百, 三四个: about so many. Each of them counts as written, and none as said.
            for (var i = start; i < end; i++)
            {
                if (HanDigit(text[i]) >= 0) number.Readings.Add([HanDigit(text[i]) * Unit]);
            }
            number.Loose = true;
        }
        return number;
    }

    private static bool IsReadOut(int[] text, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            if (HanDigit(text[i]) < 0) return false;
        }
        return true;
    }

    /// <summary>The value of the characters: 三千五百, 一万二, 二〇二六; null when they aren't one number (七八百, 七八九, 万一).</summary>
    private static long? HanValue(int[] text, int start, int end)
    {
        var zero = false;
        var counts = end - start > 1;
        for (var i = start; i < end; i++)
        {
            zero |= HanDigit(text[i]) == 0;
            counts &= i == start || HanDigit(text[i]) == HanDigit(text[i - 1]) + 1;
        }
        if (IsReadOut(text, start, end))
        {
            // 七八九个 is seven to nine, and 一二三 is counting.
            if (end - start > 12 || (end - start == 2 && !zero) || (counts && !zero)) return null;
            long read = 0;
            for (var i = start; i < end; i++) read = read * 10 + HanDigit(text[i]);
            return read;
        }
        long total = 0, section = 0, digit = -1, lowest = long.MaxValue;
        var skipped = false;
        for (var i = start; i < end; i++)
        {
            if (HanDigit(text[i]) is >= 0 and var d)
            {
                if (digit >= 0) return null;
                if (d == 0) skipped = true;
                else digit = d;
                continue;
            }
            var factor = HanFactor(text[i]);
            if (factor >= 10_000)
            {
                if (digit > 0) section += digit;
                if (section == 0) return null;
                total = factor > lowest ? (total + section) * factor : total + section * factor;
                section = 0;
                digit = -1;
                lowest = factor;
                skipped = false;
                continue;
            }
            // Only 十 stands without a digit before it.
            if (digit < 0 && factor != 10) return null;
            section += Math.Max(1, digit) * factor;
            digit = -1;
            lowest = factor;
            skipped = false;
        }
        if (digit > 0)
        {
            // 一百二 is 120, 一百零二 is 102.
            section += !skipped && lowest is >= 100 and < long.MaxValue ? digit * lowest / 10 : digit;
        }
        return total + section;
    }

    // MARK: In words

    /// <summary>The values a word stands for: one, or a German compound's in order (0-90, 100, 1000…), with "und" as -1; empty when it's no number.</summary>
    private static List<long> Atoms(string word, string language, Dictionary<string, long> values)
    {
        if (values.TryGetValue(word, out var known)) return [known];
        // "The nineties."
        if (language == "en") return word.EndsWith("ties", StringComparison.Ordinal) && values.TryGetValue(word[..^3] + "y", out var decade) ? [decade] : [];
        if (language == "fr")
        {
            // "quinzième", "vingtième", "cinquième", "neuvième".
            var stem = word.EndsWith("ièmes", StringComparison.Ordinal) ? word[..^5] : word.EndsWith("ième", StringComparison.Ordinal) ? word[..^4] : "";
            if (stem.Length < 3) return [];
            foreach (var candidate in new[] { stem, stem + "e", stem[..^1], stem[..^1] + "f" })
            {
                if (values.TryGetValue(candidate, out var ordinal)) return [ordinal];
            }
            return [];
        }
        // Most words are no number: one look at how it starts, before its endings are tried.
        if (language != "de" || !values.Keys.Any(name => word.StartsWith(name, StringComparison.Ordinal))) return [];
        foreach (var ending in new[] { "", "sten", "ster", "stes", "ste", "ten", "ter", "tes", "te", "en", "er", "es", "e" })
        {
            if (!word.EndsWith(ending, StringComparison.Ordinal) || word.Length - ending.Length < 3) continue;
            if (Split(word[..^ending.Length], values) is { Count: > 0 } atoms && (ending.Length != 1 && ending != "en" && ending != "er" && ending != "es" || atoms[^1] is 1 or 3 or 7)) return atoms;
        }
        return [];
    }

    /// <summary>A German compound cut into its numbers, the longest first; empty when anything is left.</summary>
    private static List<long> Split(string word, Dictionary<string, long> values)
    {
        var atoms = new List<long>();
        var at = 0;
        while (at < word.Length)
        {
            var best = "";
            foreach (var name in values.Keys)
            {
                if (name.Length > best.Length && string.CompareOrdinal(word, at, name, 0, name.Length) == 0) best = name;
            }
            if (best.Length == 0)
            {
                if (atoms.Count == 0 || string.CompareOrdinal(word, at, "und", 0, 3) != 0) return [];
                atoms.Add(-1);
                at += 3;
                continue;
            }
            atoms.Add(values[best]);
            at += best.Length;
        }
        return atoms.Count > 0 && atoms[^1] >= 0 ? atoms : [];
    }

    /// <summary>A number put together word by word.</summary>
    private struct Sum
    {
        internal long Total, Current, Largest;
        internal bool Any, Joined;

        internal readonly long Value => Total + Math.Max(0, Current);

        /// <summary>Takes <paramref name="atom"/> in when it goes on with this number; false when it starts another.</summary>
        internal bool Take(long atom, string language)
        {
            if (!Any)
            {
                Any = true;
                (Total, Current, Largest) = (0, -1, long.MaxValue);
            }
            var joined = Joined;
            Joined = false;
            if (atom == -1)
            {
                Joined = Current > 0;
                return Joined;
            }
            var has = Current >= 0;
            var rest = has ? Current % 100 : 0;
            var room = has && rest == 0 && Current >= 100;
            if (atom >= 1000)
            {
                if (atom >= Largest || Current == 0) return false;
                if (atom == 1000 || Total == 0) Total += (has ? Current : 1) * atom;
                else Total = (Total + Math.Max(0, Current)) * atom;
                (Current, Largest) = (-1, atom);
                return true;
            }
            if (atom == 100)
            {
                if (!has)
                {
                    Current = 100;
                    return true;
                }
                if (Current is < 2 or > 99 && !(language == "de" && Current == 1) && !(language == "en" && Current == 1) || Current % 10 == 0) return false;
                Current *= 100;
                return true;
            }
            var goes = !has || (atom < 1000 && atom >= 200 ? false
                : room ? atom < 100
                : atom < 10 && atom > 0 && rest >= 20 && rest % 10 == 0 && language != "de" && !(language == "fr" && rest is 70 or 90)
                  || language == "fr" && (atom is >= 7 and <= 9 && rest is 10 or 70 or 90 || atom is >= 10 and <= 16 && rest is 60 or 80 || atom == 20 && rest == 4)
                  || language == "de" && joined && atom is >= 20 and < 100 && rest is > 0 and < 10);
            if (!goes) return false;
            if (language == "fr" && atom == 20 && rest == 4) Current += 76;
            else Current = Math.Max(0, Current) + atom;
            return true;
        }
    }

    private static List<Number> InWords(int[] text, List<(string Word, int Start, int End)> words, string language, Dictionary<string, long> values)
    {
        var numbers = new List<Number>();
        var sum = new Sum();
        int start = 0, end = 0;
        var pointed = -1;
        bool Touch(int from, int to)
        {
            for (var i = from; i < to; i++)
            {
                if (!IsSpace(text[i]) && text[i] != '-') return false;
            }
            return to - from <= 2;
        }
        void Flush()
        {
            if (sum.Any)
            {
                var number = new Number { Readings = [[sum.Value * Unit]], Start = start, End = end, Spoken = true };
                number.Percent = PercentWords.Any(word => end < text.Length && StartsWith(text, end + 1, word)) || (end + 1 < text.Length && (text[end] == '%' || text[end + 1] == '%'));
                var before = numbers.Count > 0 ? numbers[^1] : null;
                if (before != null && pointed == numbers.Count - 1 && sum.Value < 1000)
                {
                    // "Three point five": as a decimal, and as the two of them.
                    long scaled = sum.Value * Unit;
                    while (scaled >= Unit) scaled /= 10;
                    before.Readings = [[before.Readings[0][0] + scaled], [before.Readings[0][0]], number.Readings[0]];
                    before.Loose = true;
                    before.End = end;
                }
                else if (before is { Loose: false, Readings.Count: 1 } && Touch(before.End, start) && before.Readings[0][0] is > 0 and < 100 * Unit
                         && sum.Value is >= 10 and < 100)
                {
                    // "Twenty twenty-six", "three fifty", "fifteen thirty": the two together, or each, or the cents after the point.
                    before.Readings = [[before.Readings[0][0] * 100 + sum.Value * Unit], [before.Readings[0][0], sum.Value * Unit],
                                       [before.Readings[0][0] + sum.Value * Unit / 100]];
                    before.End = end;
                }
                else
                {
                    numbers.Add(number);
                }
            }
            pointed = -1;
            sum = new Sum();
        }
        for (var w = 0; w < words.Count; w++)
        {
            var (word, from, to) = words[w];
            if (sum.Any && !Touch(end, from)) Flush();
            if (sum.Any && word == Joints[language] && language != "de")
            {
                // Only when the number goes on after it: "a hundred and fifty", "vingt et un", not "twenty and thirty".
                if (w + 1 < words.Count && Touch(to, words[w + 1].Start))
                {
                    var ahead = sum;
                    var follows = Atoms(words[w + 1].Word, language, values);
                    if (follows.Count > 0 && (language != "en" || sum.Value >= 100) && ahead.Take(follows[0], language) && follows[0] < 100)
                    {
                        end = to;
                        continue;
                    }
                }
                Flush();
                continue;
            }
            if (Points.Contains(word))
            {
                Flush();
                pointed = numbers.Count > 0 && Touch(numbers[^1].End, from) && numbers[^1].Readings.Count == 1 && w + 1 < words.Count
                    && Touch(to, words[w + 1].Start) && Atoms(words[w + 1].Word, language, values).Count > 0 ? numbers.Count - 1 : -1;
                continue;
            }
            var atoms = Atoms(word, language, values);
            if (atoms.Count == 0)
            {
                Flush();
                continue;
            }
            foreach (var atom in atoms)
            {
                var pointing = pointed;
                if (sum.Any && !sum.Take(atom, language))
                {
                    Flush();
                    pointing = -1;
                }
                if (!sum.Any)
                {
                    if (atom == -1) continue;
                    start = from;
                    sum.Take(atom, language);
                }
                pointed = pointing;
                end = to;
            }
        }
        Flush();
        return numbers;
    }

    // MARK: One number in other parts

    /// <summary>
    /// Whether the digits of the number at <paramref name="index"/> are there in other groups, with those beside it: "138 0013
    /// 8000" is "13800138000" (WO-219). <paramref name="first"/> and <paramref name="last"/>: the numbers it's one of, itself
    /// alone when nothing beside it is.
    /// </summary>
    internal static bool InGroups(List<Number> numbers, int index, int[] text, Lookup lookup, out int first, out int last)
    {
        (first, last) = (index, index);
        if (numbers[index].Digits.Length == 0) return false;
        while (first > 0 && index - first < 8 && AreBeside(numbers[first - 1], numbers[first], text)) first--;
        while (last + 1 < numbers.Count && last - index < 8 && AreBeside(numbers[last], numbers[last + 1], text)) last++;
        for (var from = first; from <= index; from++)
        {
            for (var to = index; to <= last; to++)
            {
                if (to > from && lookup.HasDigits(string.Concat(numbers.Skip(from).Take(to - from + 1).Select(number => number.Digits)))) return true;
            }
        }
        // Too short for a number in groups: two of their own.
        if (numbers.Skip(first).Take(last - first + 1).Sum(number => number.Digits.Length) < 7) (first, last) = (index, index);
        return false;
    }

    private static bool AreBeside(Number one, Number other, int[] text)
    {
        if (one.Digits.Length == 0 || other.Digits.Length == 0 || other.Start - one.End is < 1 or > 3) return false;
        for (var i = one.End; i < other.Start; i++)
        {
            if (!IsSpace(text[i]) && text[i] is not ('-' or '.' or ',' or '/' or '(' or ')' or '·' or '、')) return false;
        }
        return true;
    }

    /// <summary>A unit's words, and those of one that has <c>Ratio</c> of it.</summary>
    private static readonly (long Ratio, string[] Small, string[] Large)[] Scales =
    [
        (60, ["seconds", "second", "secs", "sec", "sekunden", "secondes", "segundos", "секунд", "秒", "초"],
             ["minutes", "minute", "mins", "min", "minuten", "minutos", "minuto", "минуты", "минут", "分钟", "分", "분"]),
        (60, ["minutes", "minute", "mins", "min", "minuten", "minutos", "минут", "分钟", "分", "분"],
             ["hours", "hour", "hrs", "hr", "h", "stunden", "stunde", "heures", "heure", "horas", "hora", "час", "часа", "часов", "个小时", "小时",
              "个钟头", "钟头", "時間", "시간"]),
        (24, ["hours", "hour", "hrs", "stunden", "heures", "horas", "часов", "часа", "个小时", "小时", "時間", "시간"],
             ["days", "day", "tage", "tagen", "tag", "jours", "jour", "días", "día", "dias", "dia", "дня", "дней", "день", "天", "日"]),
        (7, ["days", "tage", "tagen", "jours", "días", "dias", "дней", "天", "日"],
            ["weeks", "week", "wochen", "woche", "semaines", "semaine", "semanas", "semana", "недели", "недель", "个星期", "星期", "周", "週間"]),
        (12, ["months", "month", "monate", "monaten", "mois", "meses", "месяцев", "个月", "か月", "ヶ月", "개월"],
             ["years", "year", "jahre", "jahren", "jahr", "ans", "an", "años", "año", "anos", "ano", "года", "лет", "год", "年", "년"]),
    ];

    /// <summary>What's said in the place of the point: "19 dollars 99", 3块5, 1米75.</summary>
    private static readonly string[] InPlaceOfPoint =
    [
        "dollars", "dollar", "bucks", "pounds", "euros", "euro", "francs", "franken", "pesos", "reais", "meters", "metres", "meter", "mètres",
        "mètre", "metros", "块", "塊", "元", "米",
    ];

    /// <summary>What's said before an hour that hasn't come yet: "quarter to 8" and "halb 8" are 7:45 and 7:30.</summary>
    private static readonly string[] BeforeHour =
        ["quarter to", "quarter till", "quarter of", "viertel vor", "dreiviertel", "halb", "para as", "差一刻", "差五分", "差十分", "差5分", "差10分"];

    /// <summary>What's said after one: "9 heures moins le quart".</summary>
    private static readonly string[] LessThanHour = ["moins", "heures moins", "h moins", "menos"];

    /// <summary>What makes a number half a one more.</summary>
    private static readonly string[] AndHalf =
        ["and a half", "einhalb", "et demi", "et demie", "y medio", "y media", "e meio", "e meia", "个半", "半", "年半", "天半", "小时半", "時間半"];

    /// <summary>
    /// Whether the number at <paramref name="index"/> is there in other units, with the one beside it that it goes with (WO-219):
    /// "1 hour 20" is "80 minutes", and the other way round; 3个半小时 is 210 分钟, "19 dollars 99" is $19.99, "quarter to 8" is 7:45.
    /// </summary>
    internal static bool InOtherUnits(List<Number> numbers, int index, int[] text, Lookup lookup)
    {
        var number = numbers[index];
        if (Whole(number) is not { } value) return false;
        if (AndHalf.Any(half => FollowsAt(text, number.End, half) >= 0) && lookup.HasAny(value * Unit + Unit / 2)) return true;
        if (value <= 24 && lookup.HasAny((value - 1) * Unit)
            && (After(text, UnitStart(number, text), LessThanHour) >= 0
                || BeforeHour.Any(cue => LastEnd(text, cue, Math.Max(0, number.Start - 14), number.Start) is >= 0 and var at && number.Start - at <= 1))) return true;
        // "19 dollars 99": 19.99, for the 19 and for the 99.
        bool IsWithPoint(Number one, Number other) =>
            Whole(one) is { } units && Whole(other) is { } part and < 100 && After(text, UnitStart(one, text), InPlaceOfPoint) is >= 0 and var end
            && other.Start - end is >= 0 and <= 5
            && (lookup.HasAny(units * Unit + part * 10) || (part < 10 && lookup.HasAny(units * Unit + part * 100)));
        if ((index + 1 < numbers.Count && IsWithPoint(number, numbers[index + 1])) || (index > 0 && IsWithPoint(numbers[index - 1], number))) return true;
        foreach (var (ratio, small, large) in Scales)
        {
            // "80 minutes": 1 hour and 20.
            if (After(text, UnitStart(number, text), small) >= 0 && value > ratio && lookup.HasParts(value / ratio, value % ratio, large)) return true;
            // "3 hours 20": 200 minutes, for the 3.
            if (After(text, UnitStart(number, text), large) is >= 0 and var unitEnd && index + 1 < numbers.Count && Whole(numbers[index + 1]) is { } rest && rest < ratio
                && numbers[index + 1].Start - unitEnd <= 5 && lookup.HasExactly(value * ratio + rest)) return true;
            // And for the 20.
            if (value >= ratio) continue;
            var before = index > 0 ? numbers[index - 1] : null;
            if (before != null && Whole(before) is { } more && After(text, UnitStart(before, text), large) is >= 0 and var end && number.Start - end is >= 0 and <= 5
                && lookup.HasExactly(more * ratio + value)) return true;
            // "An hour and 20 minutes": the one is said without a number.
            var from = Math.Max(before?.End ?? 0, number.Start - 14);
            if (large.Any(word => LastEnd(text, word, from, number.Start) is >= 0 and var at && number.Start - at <= 5)
                && lookup.HasExactly(ratio + value)) return true;
        }
        return false;
    }

    /// <summary>The number's value when it's a plain whole one.</summary>
    private static long? Whole(Number number) =>
        number.Readings.Count > 0 && number.Readings[0] is [var value] && value > 0 && value % Unit == 0 && value < 100_000 * Unit ? value / Unit : null;

    /// <summary>Where its unit may start, attached ("80min") or not.</summary>
    private static int UnitStart(Number number, int[] text)
    {
        var at = number.End;
        while (number.Digits.Length > 0 && at > number.Start && IsLetter(text[at - 1])) at--;
        return at;
    }

    /// <summary>Where one of <paramref name="words"/> ends that follows <paramref name="end"/>, after a space or a hyphen or none; -1 without.</summary>
    private static int After(int[] text, int end, string[] words) => words.Select(word => FollowsAt(text, end, word)).Max();

    private static int FollowsAt(int[] text, int end, string word)
    {
        var at = end < text.Length && (IsSpace(text[end]) || text[end] == '-') ? end + 1 : end;
        if (!StartsWith(text, at, word)) return -1;
        var after = at + word.EnumerateRunes().Count();
        return IsLetter(text[at]) && after < text.Length && IsLetter(text[after]) ? -1 : after;
    }

    /// <summary>Where <paramref name="word"/> last ends between the two places, a whole word; -1 without.</summary>
    private static int LastEnd(int[] text, string word, int from, int to)
    {
        var length = word.EnumerateRunes().Count();
        for (var i = to - length; i >= from; i--)
        {
            if (!StartsWith(text, i, word)) continue;
            if (!IsLetter(text[i]) || ((i == 0 || !IsLetter(text[i - 1])) && (i + length >= text.Length || !IsLetter(text[i + length])))) return i + length;
        }
        return -1;
    }

    // MARK: A text's numbers, to look one up

    /// <summary>What stands for a number, or for a part of one, in the languages an answer may be in.</summary>
    private static readonly Dictionary<string, long[]> Meanings = new()
    {
        ["both"] = [2], ["couple"] = [2], ["pair"] = [2], ["twice"] = [2], ["double"] = [2], ["second"] = [2], ["once"] = [1], ["dozen"] = [12],
        ["single"] = [1], ["fortnight"] = [14], ["noon"] = [12], ["midday"] = [12], ["midnight"] = [0, 12, 24], ["none"] = [0], ["no"] = [0], ["triple"] = [3],
        ["doubled"] = [2], ["doubling"] = [2], ["tripled"] = [3], ["tripling"] = [3], ["quadrupled"] = [4], ["tenfold"] = [10],
        ["verdoppelt"] = [2], ["verdreifacht"] = [3], ["verzehnfacht"] = [10], ["doublé"] = [2], ["triplé"] = [3], ["duplicado"] = [2], ["triplicado"] = [3],
        ["beide"] = [2], ["beiden"] = [2], ["paar"] = [2], ["doppelt"] = [2], ["zweimal"] = [2], ["zweite"] = [2], ["dutzend"] = [12], ["mittag"] = [12],
        ["mittags"] = [12], ["mitternacht"] = [0, 12, 24], ["dreimal"] = [3], ["viermal"] = [4], ["anderthalb"] = [1],
        ["deuxième"] = [2], ["paire"] = [2], ["douzaine"] = [12], ["quinzaine"] = [15, 14], ["vingtaine"] = [20], ["trentaine"] = [30],
        ["cinquantaine"] = [50], ["centaine"] = [100], ["midi"] = [12], ["minuit"] = [0, 12, 24], ["ambos"] = [2], ["mediodía"] = [12], ["medianoche"] = [0, 12, 24],
        ["docena"] = [12], ["par"] = [2], ["meio-dia"] = [12], ["dúzia"] = [12], ["quincena"] = [15],
    };

    private static readonly string[][] Months =
    [
        ["january", "jan", "januar", "janvier", "enero", "janeiro"], ["february", "feb", "februar", "février", "févr", "febrero", "fevereiro"],
        ["march", "mar", "märz", "mars", "marzo", "março"], ["april", "apr", "avril", "abril"], ["may", "mai", "mayo", "maio"],
        ["june", "jun", "juni", "juin", "junio", "junho"], ["july", "jul", "juli", "juillet", "julio", "julho"],
        ["august", "aug", "août", "agosto"], ["september", "sep", "sept", "septembre", "septiembre", "setembro"],
        ["october", "oct", "oktober", "okt", "octobre", "octubre", "outubro"], ["november", "nov", "novembre", "noviembre", "novembro"],
        ["december", "dec", "dezember", "dez", "décembre", "déc", "diciembre", "dezembro"],
    ];

    private static readonly HashSet<string> Halves =
        ["half", "halves", "halb", "halbe", "halben", "halber", "halbes", "anderthalb", "eineinhalb", "zweieinhalb", "demi", "demie", "moitié", "media", "medio", "mitad", "meia", "meio", "metade"];

    private static readonly HashSet<string> Quarters =
        ["quarter", "quarters", "viertel", "dreiviertel", "viertelstunde", "quart", "quarts", "cuarto", "cuartos", "quarto", "quartos"];

    /// <summary>The words that mean one of a unit without saying so ("next week"), with how many of the smaller one it has.</summary>
    private static readonly (long Count, string[] Words)[] Units =
    [
        (60, ["hour", "hours", "stunde", "stunden", "heure", "heures", "hora", "horas", "minute", "小时", "钟头", "時間", "分钟"]),
        (24, ["day", "days", "tag", "tage", "tages", "jour", "jours", "journée", "día", "días", "dia", "dias", "clock", "天", "日", "全天"]),
        (7, ["week", "weeks", "weekly", "woche", "wochen", "semaine", "semaines", "semana", "semanas", "周", "星期", "礼拜", "週"]),
        (14, ["weeks", "wochen", "semaines", "semanas", "两周", "两个星期", "二週間"]),
        (30, ["month", "monat", "mois", "mes", "mês", "月"]), (4, ["month", "monat", "mois", "mes", "mês", "月"]),
        (12, ["year", "jahr", "an", "année", "año", "ano", "年"]), (52, ["year", "jahr", "an", "année", "año", "ano", "年"]),
        (365, ["year", "jahr", "an", "année", "año", "ano", "年"]), (3, ["quarter", "quartal", "trimestre", "季度"]),
        (100, ["all", "completely", "fully", "entire", "whole", "full", "alle", "ganz", "ganze", "voll", "tous", "tout", "toute", "entier", "全部", "完全", "所有", "全"]),
        (50, ["half", "halb", "hälfte", "moitié", "mitad", "metade", "半", "一半"]), (2, ["两", "双", "俩", "倆"]), (12, ["正午", "中午"]), (0, ["午夜", "半夜", "零点"]),
    ];

    /// <summary>All the numbers of a text, for asking whether one is there.</summary>
    internal sealed class Lookup
    {
        private readonly HashSet<long> _values = [];
        private readonly bool _half, _quarter;
        private readonly string _digits;
        /// <summary>From one number to another ("101–103"), when there aren't many between them.</summary>
        private readonly List<(long From, long To)> _ranges = [];
        private readonly HashSet<string> _words;
        private readonly string _text;

        internal Lookup(int[] text)
        {
            void Add(Number number)
            {
                foreach (var reading in number.Readings) _values.UnionWith(reading);
            }
            var written = Read(text, null);
            written.ForEach(Add);
            for (var i = 0; i + 1 < written.Count; i++)
            {
                if (written[i + 1].Start - written[i].End is < 1 or > 3 || Whole(written[i]) is not { } from || Whole(written[i + 1]) is not { } to
                    || to <= from || to - from > 20) continue;
                if (text[written[i].End..written[i + 1].Start].Any(c => c is '-' or '–' or '—' or '~')) _ranges.Add((from * Unit, to * Unit));
            }
            foreach (var language in Languages)
            {
                foreach (var number in Read(text, language).Where(n => n.Spoken)) Add(number);
            }
            var words = new HashSet<string>();
            var digits = new System.Text.StringBuilder();
            for (var i = 0; i < text.Length; i++)
            {
                if (IsDigit(text[i])) digits.Append((char)text[i]);
                // 一三八 零零一三: read out one by one, in groups or not.
                else if (HanDigit(text[i]) >= 0 && (IsDigitBeside(text, i, -1) || IsDigitBeside(text, i, 1))) digits.Append((char)('0' + HanDigit(text[i])));
                // 三成 is 30 %.
                if (text[i] == '成' && i > 0 && Tenths(text[i - 1]) is > 0 and var tenths) _values.Add(tenths * 10 * Unit);
                if (!IsLetter(text[i])) continue;
                var start = i;
                while (i + 1 < text.Length && IsLetter(text[i + 1])) i++;
                words.Add(Text(text, start, i + 1));
            }
            _digits = digits.ToString();
            _words = words;
            foreach (var word in words)
            {
                if (Meanings.TryGetValue(word, out var values)) _values.UnionWith(values.Select(v => v * Unit));
                for (var month = 0; month < Months.Length; month++)
                {
                    if (Months[month].Contains(word)) _values.Add((month + 1) * Unit);
                }
            }
            var all = _text = Text(text, 0, text.Length);
            _half = Halves.Overlaps(words) || all.Contains('半');
            _quarter = Quarters.Overlaps(words) || all.Contains('刻');
            foreach (var (count, names) in Units)
            {
                if (names.Any(HasWord)) _values.Add(count * Unit);
            }
            // "An hour and a half": the one goes without saying.
            if (_half) _values.UnionWith([Unit, Unit / 2, 30 * Unit, 50 * Unit, 6 * Unit]);
            if (_quarter) _values.UnionWith([Unit / 4, 3 * Unit / 4, 3 * Unit, 4 * Unit, 15 * Unit, 25 * Unit, 45 * Unit, 75 * Unit]);
        }

        private bool HasWord(string word) =>
            IsCjk(char.ConvertToUtf32(word, 0)) ? _text.Contains(word, StringComparison.Ordinal) : _words.Contains(word);

        private static bool IsDigitBeside(int[] text, int at, int step)
        {
            var i = at + step;
            if (i >= 0 && i < text.Length && (IsSpace(text[i]) || text[i] == '-')) i += step;
            return i >= 0 && i < text.Length && (HanDigit(text[i]) >= 0 || IsDigit(text[i]));
        }

        private static long Tenths(int c) => IsDigit(c) ? c - '0' : HanDigit(c);

        /// <summary>How many of one unit make another, so "90 minutes" is there in "1.5 hours".</summary>
        private static readonly long[] Ratios = [7, 12, 24, 60, 100, 1000];

        /// <summary>Whether <paramref name="number"/> is in the text, in any way of writing it.</summary>
        internal bool Has(Number number) =>
            number.Readings.Any(reading => reading.All(Has)
                                           // "1h20" is 80 minutes.
                                           || (reading is [var hours, var minutes] && minutes < 60 * Unit && _values.Contains(hours * 60 + minutes)))
            || HasDigits(number.Digits);

        /// <summary>Whether <paramref name="digits"/>, four and more, are in the text one after another, however they're grouped.</summary>
        internal bool HasDigits(string digits) => digits.Length >= 4 && _digits.Contains(digits.TrimStart('0'), StringComparison.Ordinal);

        /// <summary>Whether <paramref name="value"/>, in thousandths, is there in any way of writing it.</summary>
        internal bool HasAny(long value) => Has(value);

        internal bool HasExactly(long whole) => _values.Contains(whole * Unit);

        /// <summary>Whether <paramref name="whole"/> of a unit of <paramref name="words"/> and <paramref name="rest"/> of the smaller one are there; one may be "an hour".</summary>
        internal bool HasParts(long whole, long rest, string[] words) =>
            (_values.Contains(whole * Unit) || (whole == 1 && words.Any(HasWord))) && (rest == 0 || Has(rest * Unit));

        private bool Has(long value)
        {
            if (_values.Contains(value) || _ranges.Any(range => value > range.From && value < range.To)) return true;
            // "Half a million."
            if (_half && value >= 1000 * Unit && _values.Contains(value * 2)) return true;
            // "An hour and a half" is 1.5.
            if (_half && value % Unit == Unit / 2 && _values.Contains(value - Unit / 2)) return true;
            if (_quarter && value % Unit % (Unit / 4) == 0 && _values.Contains(value - value % Unit)) return true;
            if (value % Unit == 0)
            {
                var whole = value / Unit;
                // The hour in the other clock, the year in the other length.
                if (whole is >= 0 and <= 12 && _values.Contains(value + 12 * Unit)) return true;
                if (whole is >= 12 and <= 24 && _values.Contains(value - 12 * Unit)) return true;
                // "Halb vier" is 3:30, "a quarter to four" 3:45.
                if (whole is >= 0 and <= 24 && (_half || _quarter)
                    && (_values.Contains(value + Unit) || (whole >= 12 && _values.Contains(value - 11 * Unit)))) return true;
                if (whole is >= 0 and < 100 && (_values.Contains(value + 2000 * Unit) || _values.Contains(value + 1900 * Unit))) return true;
                if (whole is >= 1900 and < 2100 && _values.Contains(whole % 100 * Unit)) return true;
            }
            foreach (var ratio in Ratios)
            {
                if (_values.Contains(value * ratio) || (value % ratio == 0 && _values.Contains(value / ratio))) return true;
                if (_half && value % ratio == 0 && value / ratio % Unit == Unit / 2 && _values.Contains(value / ratio - Unit / 2)) return true;
            }
            return false;
        }
    }
}
