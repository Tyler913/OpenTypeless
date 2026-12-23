using System.Text;

namespace TypelessCore;

/// <summary>What may be wrong with a mode's answer (WO-205). One is told, the first of them that's found.</summary>
public enum ModeFault
{
    /// <summary>The model declined, or asked back, instead of writing the text.</summary>
    Refusal,
    /// <summary>"[Name]", still to be filled in.</summary>
    Placeholder,
    /// <summary>A number that was said is gone.</summary>
    Number,
    /// <summary>A starred word that was said is gone.</summary>
    Word,
    /// <summary>"Here's the email:" stands before the text.</summary>
    Opening,
}

/// <summary>What <see cref="ModeAnswerCheck"/> found (WO-219): the fault, and the number or starred word that's missing, as it was said or starred.</summary>
public readonly record struct ModeFinding(ModeFault Fault, string? Missing = null)
{
    /// <summary>The line the capsule and Try it show.</summary>
    public string Note => Fault.Note(Missing);
}

/// <summary>
/// A mode's answer, looked at before it goes in (WO-205). What certainly isn't part of the text comes off
/// (<see cref="Unwrapped"/>): one code fence or one pair of quotation marks round the whole answer, and our own tags. What's
/// likely wrong is told in a line (<see cref="Fault"/>), and goes in as it is: no word is ever changed, held back or asked for
/// again. A wrong alarm is worse than a missed one, so whatever an instruction may ask for keeps it silent. The same on both
/// platforms (<c>testdata/mode-answer-cases.json</c>).
/// </summary>
public static class ModeAnswerCheck
{
    // MARK: What it says

    /// <summary>How the log and History name it.</summary>
    public static string RawValue(this ModeFault fault) => fault switch
    {
        ModeFault.Refusal => "refusal",
        ModeFault.Placeholder => "placeholder",
        ModeFault.Number => "number",
        ModeFault.Word => "word",
        _ => "opening",
    };

    public static ModeFault? Parse(string? raw) => raw switch
    {
        "refusal" => ModeFault.Refusal,
        "placeholder" => ModeFault.Placeholder,
        "number" => ModeFault.Number,
        "word" => ModeFault.Word,
        "opening" => ModeFault.Opening,
        _ => null,
    };

    /// <summary>
    /// The line the capsule, Try it and History show. It names the number or the word that's <paramref name="missing"/>
    /// (WO-219), a long one cut in its middle; an entry from before that has none.
    /// </summary>
    public static string Note(this ModeFault fault, string? missing = null) => fault switch
    {
        ModeFault.Number or ModeFault.Word when !string.IsNullOrWhiteSpace(missing) =>
            L($"请核对：少了“{Short(missing)}”", $"Check: {Short(missing)} is missing"),
        ModeFault.Refusal => L("请核对：模型可能没有照做", "Check: the model may have declined"),
        ModeFault.Placeholder => L("请核对：有一处还要填写", "Check: something is left to fill in"),
        ModeFault.Number => L("请核对：少了一个数字", "Check: a number is missing"),
        ModeFault.Word => L("请核对：少了一个星标词", "Check: a starred word is missing"),
        _ => L("请核对：开头多了一句话", "Check: it starts with an extra line"),
    };

    /// <summary>How wide what's named may be in the note: a Chinese, Japanese or Korean character counts as two.</summary>
    private const int NameWidth = 24;

    /// <summary><paramref name="text"/> on one line, cut in its middle when it's too long for the note.</summary>
    internal static string Short(string text)
    {
        var all = new List<(string Text, int Width)>();
        var elements = System.Globalization.StringInfo.GetTextElementEnumerator(string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            var first = char.ConvertToUtf32(element, 0);
            all.Add((element, SpokenNumbers.IsCjk(first) || first is >= 0xAC00 and <= 0xD7A3 ? 2 : 1));
        }
        if (all.Sum(element => element.Width) <= NameWidth) return string.Concat(all.Select(element => element.Text));
        int start = 0, end = all.Count, left = 0, right = 0;
        while (left + all[start].Width <= NameWidth / 2) left += all[start++].Width;
        while (right + all[end - 1].Width < NameWidth / 2) right += all[--end].Width;
        return string.Concat(all.Take(start).Select(element => element.Text)).TrimEnd() + "…"
            + string.Concat(all.Skip(end).Select(element => element.Text)).TrimStart();
    }

    /// <summary>
    /// <paramref name="answer"/>, to a request that went by <paramref name="options"/>, as it goes in, and what may be wrong
    /// with it (<see cref="Unwrapped"/>, <see cref="Find(string, string, string, IEnumerable{string}?, IEnumerable{string}?)"/>). The preferences of the app it's spoken in may ask for things
    /// as the instruction does.
    /// </summary>
    internal static (string Text, ModeFinding? Found) Checked(string answer, string said, PolishOptions options, IEnumerable<string>? starred)
    {
        var asked = string.Join('\n', new[] { options.CustomInstruction, options.CustomAppPreferences }.OfType<string>());
        var examples = ModeExamples.Sent(options.CustomExamples);
        var about = options.AboutMe;
        string[] given = [options.CustomContext ?? "", about?.Name ?? "", about?.SignOff ?? "", about?.Work ?? "", .. examples.Select(example => example.Wanted)];
        var text = Unwrapped(answer, said, asked, examples);
        return (text, Find(text, said, asked, starred, given));
    }

    // MARK: What comes off

    /// <summary>What an instruction says when the wrapping is wanted.</summary>
    private static readonly string[] Wrapping =
    [
        "quote", "quotation", "code", "fence", "backtick", "markdown", "json", "yaml", "html", "xml", "script", "sql", "regex",
        "anführungszeichen", "zitat", "zitier", "guillemet", "comillas", "cita", "código", "aspas", "кавычк", "цитат", "код", "引号",
        "代码", "引用", "括起来", "引述", "「」", "かぎ括弧", "鉤括弧", "コード", "따옴표", "코드", "인용",
    ];

    /// <summary>What a speaker says who wants it round their text.</summary>
    internal static readonly string[] SaidWrapping =
    [
        "quote", "unquote", "quotation", "code block", "backtick", "json", "anführungszeichen", "in klammern", "guillemet", "comillas",
        "aspas", "кавычк", "引号", "代码块", "括起来", "かぎ括弧", "따옴표",
    ];

    /// <summary>The marks a model puts round a whole answer.</summary>
    internal static readonly (char Open, char Close)[] Quotes =
        [('"', '"'), ('“', '”'), ('„', '“'), ('„', '”'), ('«', '»'), ('»', '«'), ('「', '」'), ('『', '』'), ('\'', '\''), ('‘', '’')];

    /// <summary>
    /// <paramref name="answer"/>, a mode's as it came, without what certainly isn't part of the text: the request's reminder,
    /// our own tags round it, and one code fence or one pair of quotation marks round the whole of it. The fence and the marks
    /// stay when the instruction asks for such a thing, when they were in what was <paramref name="said"/>, and when an
    /// example's wanted text has them too. Quotation marks count as one kind (WO-219): "yes" said, “Yes” written.
    /// </summary>
    public static string Unwrapped(string answer, string said, string instruction, IEnumerable<ModeExample>? examples = null)
    {
        var text = answer.Replace("\r\n", "\n").Replace(CustomModePrompt.Reminder, "").Trim();
        // The transcript's tags can't come from the speaker: they're taken out of what's sent.
        foreach (var tag in new[] { "<transcript>", "</transcript>" }) text = text.Replace(tag, "");
        text = text.Trim();
        foreach (var tag in OwnTags)
        {
            var close = "</" + tag[1..];
            if (!text.StartsWith(tag, StringComparison.Ordinal) || !text.EndsWith(close, StringComparison.Ordinal) || text.Length < tag.Length + close.Length) continue;
            text = text[tag.Length..^close.Length].Trim();
            break;
        }
        if (Asks(SpokenNumbers.Scalars(instruction), Wrapping) || Asks(SpokenNumbers.Scalars(said), SaidWrapping)) return text;
        var wanted = (examples ?? []).Select(example => example.Wanted.Trim()).ToList();
        var original = said.Trim();
        return text.StartsWith("```", StringComparison.Ordinal) ? WithoutFence(text, original, wanted) : WithoutQuotes(text, original, wanted);
    }

    /// <summary><paramref name="text"/> without the one code fence round the whole of it, unless <paramref name="original"/>, what was said, has one, or an example's text starts with one.</summary>
    internal static string WithoutFence(string text, string original, List<string> wanted)
    {
        var lines = text.Split('\n');
        if (original.Contains("```", StringComparison.Ordinal) || wanted.Any(w => w.StartsWith("```", StringComparison.Ordinal))
            || lines.Length < 3 || lines[^1].Trim() != "```" || lines[1..^1].Any(line => line.Trim().StartsWith("```", StringComparison.Ordinal))) return text;
        return string.Join("\n", lines[1..^1]).Trim();
    }

    /// <summary><paramref name="text"/> without the one pair of quotation marks round the whole of it, unless <paramref name="original"/>, what was said, has such marks, or an example's text starts with them.</summary>
    internal static string WithoutQuotes(string text, string original, List<string> wanted)
    {
        if (HasQuotes(original) || wanted.Any(w => w.Length > 0 && Quotes.Any(pair => pair.Open == w[0]))) return text;
        foreach (var (open, close) in Quotes)
        {
            if (text.Length < 3 || text[0] != open || text[^1] != close) continue;
            var inner = text[1..^1];
            // Two of them ("a" and "b") aren't one round the whole.
            if (inner.Contains(open) || inner.Contains(close) || original.Contains(open)) continue;
            if (inner.Trim().Length > 0) return inner.Trim();
        }
        return text;
    }

    /// <summary>Whether <paramref name="text"/> has a quotation mark of any kind; an apostrophe isn't one, but 'yes' has two.</summary>
    private static bool HasQuotes(string text)
    {
        if (text.Any(c => c is not ('\'' or '’' or '‘') && Quotes.Any(pair => pair.Open == c || pair.Close == c))) return true;
        bool Letter(int at) => at >= 0 && at < text.Length && char.IsLetterOrDigit(text[at]);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is not ('\'' or '‘') || Letter(i - 1) || !Letter(i + 1)) continue;
            for (var end = i + 2; end < text.Length; end++)
            {
                if (text[end] is '\'' or '’' && !Letter(end + 1)) return true;
            }
        }
        return false;
    }

    /// <summary>The opening tags our prompts use, which an answer has round it at times.</summary>
    private static readonly string[] OwnTags =
    [
        "<instruction>", "<app_preferences>", "<context>", "<about_me>", "<wanted>", "<example>", "<said>",
    ];

    // MARK: What's looked for

    /// <summary>
    /// What's likely wrong with <paramref name="answer"/>, the text a mode made (<see cref="Unwrapped"/>) of what was
    /// <paramref name="said"/> with <paramref name="instruction"/>; null when nothing is, or when it can't be told.
    /// <paramref name="starred"/>: the words to always get right. <paramref name="given"/>: whatever else the model was given
    /// that a text may repeat (the context, the examples' wanted texts, who is speaking).
    /// </summary>
    public static ModeFault? Fault(string answer, string said, string instruction, IEnumerable<string>? starred = null, IEnumerable<string>? given = null) =>
        Find(answer, said, instruction, starred, given)?.Fault;

    /// <summary>As <see cref="Fault"/>, with what's missing (WO-219).</summary>
    public static ModeFinding? Find(string answer, string said, string instruction, IEnumerable<string>? starred = null, IEnumerable<string>? given = null)
    {
        if (string.IsNullOrWhiteSpace(answer) || string.IsNullOrWhiteSpace(said)) return null;
        var written = SpokenNumbers.Scalars(answer.Trim());
        var spoken = SpokenNumbers.Scalars(said);
        var asked = SpokenNumbers.Scalars(instruction);
        var others = (given ?? []).Select(SpokenNumbers.Scalars).ToList();
        if (Declines(answer, said, written, spoken, asked)) return new(ModeFault.Refusal);
        if (HasPlaceholder(written, [spoken, asked, .. others])) return new(ModeFault.Placeholder);
        if (LooksForWhatWasSaid(answer, said, written, spoken, asked))
        {
            if (MissingNumber(answer, said, written, spoken) is { } number) return new(ModeFault.Number, number);
            if (MissingWord(answer, written, spoken, starred ?? []) is { } word) return new(ModeFault.Word, word);
        }
        return HasOpening(answer.Trim(), written, spoken, asked) ? new ModeFinding(ModeFault.Opening) : null;
    }

    /// <summary>Whether an instruction lets a check look for what was said: not one that sums up, translates or works out.</summary>
    internal static bool KeepsWhatWasSaid(string instruction)
    {
        var asked = SpokenNumbers.Scalars(instruction);
        return !Asks(asked, Rewriting) && (!Asks(asked, Shortening) || Keeps(asked));
    }

    private static bool LooksForWhatWasSaid(string answer, string said, int[] written, int[] spoken, int[] asked)
    {
        if (Asks(asked, Rewriting)) return false;
        var keeps = Keeps(asked);
        if (!keeps && Asks(asked, Shortening)) return false;
        // Taken back as a whole: nobody can tell what's left.
        if (Withdrawn.Any(cue => Find(spoken, cue, 0, spoken.Length) >= 0)) return false;
        // A translation, asked for in whatever words.
        var from = ExampleLanguage.Detect(said);
        var into = ExampleLanguage.Detect(answer);
        if (from != null && into != null && from != into) return false;
        if (HasCjk(spoken) != HasCjk(written)) return false;
        // Much shorter than what was said, it leaves things out on purpose.
        int least = keeps ? 35 : 60, before = Letters(spoken), after = Letters(written);
        return after * 100 >= before * least;
    }

    private static int Letters(int[] text) => text.Count(c => SpokenNumbers.IsLetter(c) || SpokenNumbers.IsDigit(c) || SpokenNumbers.IsCjk(c));

    private static bool HasCjk(int[] text) => text.Count(SpokenNumbers.IsCjk) >= 2;

    // MARK: Numbers

    /// <summary>The first number that was said, for certain and as one to keep, and is nowhere in the answer, as it was said; null when none is.</summary>
    private static string? MissingNumber(string answer, string said, int[] written, int[] spoken)
    {
        var from = ExampleLanguage.Detect(said);
        var known = from ?? ExampleLanguage.Detect(answer);
        // Numbers in words are read as said only in the languages this is sure of.
        var language = known is "de" or "fr" or "en" ? known : known == null ? "en" : null;
        var numbers = SpokenNumbers.Read(spoken, language);
        if (numbers.Count == 0) return null;
        // Small numbers are written out in words, which are read in these languages only.
        long least = known is "en" or "zh" or "ja" or "de" or "fr" or "es" or "pt" ? 3 : known is null ? 13 : 100;
        var skipped = Skipped(numbers, spoken, isGerman: known == "de");
        SpokenNumbers.Lookup? lookup = null;
        for (var i = 0; i < numbers.Count; i++)
        {
            var number = numbers[i];
            if (number.Loose || skipped.Contains(i) || number.Readings.Count == 0) continue;
            var largest = number.Readings.Max(reading => reading.Max());
            // "One of them", "two of us", "a hundred percent", "a thousand thanks".
            if (largest < least * SpokenNumbers.Unit || (number.Spoken && (largest < 13 * SpokenNumbers.Unit || IsRound(largest)))) continue;
            if (number.Percent && largest == 100 * SpokenNumbers.Unit) continue;
            lookup ??= new SpokenNumbers.Lookup(written);
            if (lookup.Has(number) || SpokenNumbers.InGroups(numbers, i, spoken, lookup, out var first, out var last)
                || SpokenNumbers.InOtherUnits(numbers, i, spoken, lookup)) continue;
            // A number in groups ("138 0013 8000") is named whole.
            var end = numbers[last].End;
            if (number.Percent && end < spoken.Length && spoken[end] is '%' or '‰') end++;
            return SpokenNumbers.Text(spoken, numbers[first].Start, end);
        }
        return null;
    }

    /// <summary>100, 1,000, 1,000,000: in words, as often a manner of speaking as a number.</summary>
    private static bool IsRound(long value)
    {
        var whole = value / SpokenNumbers.Unit;
        while (whole >= 10 && whole % 10 == 0) whole /= 10;
        return whole == 1;
    }

    /// <summary>The numbers that needn't come back: taken back or put right in the same breath, the points of a list said aloud, how long the text should be.</summary>
    private static HashSet<int> Skipped(List<SpokenNumbers.Number> numbers, int[] spoken, bool isGerman)
    {
        var skipped = new HashSet<int>();
        for (var i = numbers.Count - 1; i >= 0; i--)
        {
            var number = numbers[i];
            var next = i + 1 < numbers.Count ? numbers[i + 1] : null;
            var gap = next == null ? int.MaxValue : next.Start - number.End;
            // "At 3, no, at 4": the one after it counts.
            if (gap <= 60 && (Corrections.Any(cue => Find(spoken, cue, number.End, next!.Start) >= 0)
                              || (gap <= 12 && Fillers.Any(cue => !(isGerman && cue is "um" or "er") && Find(spoken, cue, number.End, next!.Start) >= 0)))) skipped.Add(i);
            // "From 3 to 5, no, 4 to 6": the one before goes with it.
            else if (gap <= 12 && skipped.Contains(i + 1)) skipped.Add(i);
            var from = Math.Max(0, number.Start - 12);
            // "Not 300 but 400."
            if (next != null && Negations.Any(cue => Find(spoken, cue, from, number.Start) >= 0)) skipped.Add(i);
            var small = number.Readings.Count > 0 && number.Readings[0].Max() <= 20 * SpokenNumbers.Unit;
            // "Point 3", "number four", 第三点: counting them is what a list is for.
            if (small && Enumerators.Any(cue => Find(spoken, cue, from, number.Start) >= 0)) skipped.Add(i);
            if (MetaNouns.Any(noun => Follows(spoken, number.End, noun))) skipped.Add(i);
            // "Give me 5 minutes", "a hundred times", "in 15 jours": a manner of speaking.
            if (small && number.Readings[0].Max() <= 10 * SpokenNumbers.Unit && Moments.Any(noun => Follows(spoken, number.End, noun))) skipped.Add(i);
            if (number.Readings.Count > 0 && number.Readings[0].Max() >= 100 * SpokenNumbers.Unit && IsRound(number.Readings[0].Max())
                && Times.Any(noun => Follows(spoken, number.End, noun))) skipped.Add(i);
            if (small && number.Readings[0].Max() / SpokenNumbers.Unit is 8 or 15 && Days.Any(noun => Follows(spoken, number.End, noun))) skipped.Add(i);
            // "4 0 1 7": digits read out one by one.
            if (number.Digits.Length == 1 && ((next is { Digits.Length: 1 } && gap == 1)
                                              || (i > 0 && numbers[i - 1].Digits.Length == 1 && number.Start - numbers[i - 1].End == 1))) skipped.Add(i);
            // "10 to 5" may be 4:50.
            if (small && next is { Readings.Count: > 0 } && gap == 4 && Follows(spoken, number.End, "to") && next.Readings[0].Max() <= 12 * SpokenNumbers.Unit)
            {
                skipped.Add(i);
                skipped.Add(i + 1);
            }
            // "24/7", "fifty-fifty".
            if (next != null && gap <= 1 && Pair(number, 24, next, 7) | Pair(number, 50, next, 50))
            {
                skipped.Add(i);
                skipped.Add(i + 1);
            }
        }
        // "1 book the room 2 get the quotes 3 send it": 1, 2 and so on, each where it's next.
        var expected = 1;
        var run = new List<int>();
        for (var i = 0; i < numbers.Count; i++)
        {
            if (numbers[i].Readings.Count != 1 || numbers[i].Readings[0].Length != 1 || numbers[i].Readings[0][0] != expected * SpokenNumbers.Unit) continue;
            run.Add(i);
            expected++;
        }
        if (run.Count >= 2) skipped.UnionWith(run);
        return skipped;
    }

    private static bool Pair(SpokenNumbers.Number one, long first, SpokenNumbers.Number two, long second) =>
        one.Readings.Any(r => r.Length == 1 && r[0] == first * SpokenNumbers.Unit) && two.Readings.Any(r => r.Length == 1 && r[0] == second * SpokenNumbers.Unit);

    // MARK: Starred words

    /// <summary>
    /// The first starred word that was said and is nowhere in the answer, in any case, spacing or accents; null when none is.
    /// Of a person's name one part is enough (WO-219, <see cref="HasPartOfName"/>).
    /// </summary>
    private static string? MissingWord(string answer, int[] written, int[] spoken, IEnumerable<string> starred)
    {
        string? all = null;
        foreach (var word in starred)
        {
            var term = SpokenNumbers.Scalars(word.Trim());
            var at = Find(spoken, term, 0, spoken.Length);
            if (term.Length < 2 || at < 0) continue;
            // "Tell Dana, no, Priya": taken back.
            var after = Math.Min(spoken.Length, at + term.Length + 30);
            if (Corrections.Any(cue => Find(spoken, cue, at + term.Length, after) >= 0)
                || Negations.Any(cue => Find(spoken, cue, Math.Max(0, at - 12), at) >= 0)) continue;
            all ??= Bare(written);
            var bare = Bare(term);
            if (Bare(SpelledOut(written)).Contains(Bare(SpelledOut(term)), StringComparison.Ordinal)) continue;
            // A name takes endings in Russian: its stem is enough.
            if (term.Any(c => c is >= 0x400 and <= 0x52F) && bare.Length > 4) bare = bare[..^2];
            if (bare.Length > 0 && !all.Contains(bare, StringComparison.Ordinal) && !HasPartOfName(word.Trim(), answer)) return word.Trim();
        }
        return null;
    }

    // MARK: Names

    /// <summary>What stands small between the parts of a name.</summary>
    private static readonly HashSet<string> Particles = ["von", "van", "der", "den", "de", "du", "la", "le", "di", "da", "del", "dos", "das", "zu"];

    /// <summary>
    /// Whether <paramref name="word"/> is a name of several parts, and one of them is in <paramref name="answer"/>: "Hi Mira,"
    /// for "Mira Lindqvist", 王总 for 王建国, 田中様 for 田中太郎, 김 대리님 for 김민준.
    /// </summary>
    private static bool HasPartOfName(string word, string answer)
    {
        var name = word.EnumerateRunes().Select(rune => rune.Value).ToArray();
        if (name.Length is >= 2 and <= 4)
        {
            if (name.All(c => c is >= 0x4E00 and <= 0x9FFF)) return HasPartOfHanName(word, answer);
            if (name.All(c => c is >= 0xAC00 and <= 0xD7A3)) return HasPartOfKoreanName(word, answer);
        }
        if (name.Any(SpokenNumbers.IsDigit)) return false;
        var parts = Words(word).Where(part => part.Length > 1).ToList();
        // Each part with a capital: "print shop" isn't a name.
        if (parts.Any(part => !Rune.IsUpper(new Rune(part[0])) && !Particles.Contains(SpokenNumbers.Text(part, 0, part.Length)))) return false;
        parts.RemoveAll(part => !Rune.IsUpper(new Rune(part[0])));
        if (parts.Count < 2) return false;
        var words = Words(answer);
        // An answer all in small letters has its names so too.
        if (words.Any(w => Rune.IsUpper(new Rune(w[0])))) words.RemoveAll(w => !Rune.IsUpper(new Rune(w[0])));
        static string Same(int[] text) => Bare(SpelledOut(SpokenNumbers.Scalars(SpokenNumbers.Text(text, 0, text.Length))));
        static string Plainly(int[] text) => Bare(SpokenNumbers.Scalars(SpokenNumbers.Text(text, 0, text.Length)));
        bool Is(string written, string part, bool isRussian)
        {
            // A name takes endings: "Miras", Миры.
            if (isRussian && part.Length > 3) return written.StartsWith(part[..^1], StringComparison.Ordinal) && written.Length <= part.Length + 2;
            return written.StartsWith(part, StringComparison.Ordinal) && written.Length <= part.Length + (part.Length > 2 ? 1 : 0);
        }
        return parts.Any(part =>
        {
            var isRussian = part.Any(c => c is >= 0x400 and <= 0x52F);
            return words.Any(w => Is(Same(w), Same(part), isRussian) || Is(Plainly(w), Plainly(part), isRussian));
        });
    }

    /// <summary>The words of <paramref name="text"/> as it's written, its capitals too.</summary>
    private static List<int[]> Words(string text)
    {
        var words = new List<int[]>();
        var word = new List<int>();
        foreach (var rune in text.EnumerateRunes())
        {
            if (SpokenNumbers.IsLetter(rune.Value))
            {
                word.Add(rune.Value);
                continue;
            }
            if (word.Count > 0) words.Add(word.ToArray());
            word.Clear();
        }
        if (word.Count > 0) words.Add(word.ToArray());
        return words;
    }

    /// <summary>What a Chinese or Japanese name, or a part of it, is said with.</summary>
    private static readonly string[] Titles =
    [
        "总", "總", "经理", "老师", "老師", "先生", "女士", "小姐", "太太", "工", "哥", "姐", "叔", "姨", "主任", "老板", "董", "局", "处",
        "部长", "教授", "医生", "大夫", "律师", "博士", "院长", "校长", "主管", "总监", "同学", "师傅", "店长", "科长", "组长", "助理", "秘书",
        "様", "さま", "さん", "氏", "殿", "君", "くん", "ちゃん", "部長", "課長", "社長", "専務", "係長",
    ];

    /// <summary>The surnames most people have, for a given name that stands alone (建国 for 王建国).</summary>
    private const string Surnames =
        "王李张張刘劉陈陳杨楊黄黃赵趙吴吳周徐孙孫马馬朱胡郭何高林罗羅郑鄭梁谢謝宋唐许許韩韓冯馮邓鄧曹彭曾肖萧蕭田董袁潘于蒋蔣蔡余杜叶葉程苏蘇魏吕呂丁任沈姚卢盧姜崔钟鍾谭譚陆陸汪范金石廖贾賈夏韦韋付方白邹鄒孟熊秦邱江尹薛闫阎段雷侯龙龍史陶黎贺賀顾顧毛郝龚龔邵万萬钱錢严嚴覃武戴莫孔向汤湯";

    private static bool HasPartOfHanName(string name, string answer)
    {
        bool There(string text) => answer.Contains(text, StringComparison.Ordinal);
        for (var length = 1; length < name.Length; length++)
        {
            string start = name[..length], end = name[^length..];
            if (Titles.Any(title => There(start + title) || There(end + title))) return true;
        }
        if (There("老" + name[0]) || There("小" + name[0]) || There("小" + name[^1]) || There("阿" + name[^1])) return true;
        return name.Length == 3 && Surnames.Contains(name[0]) && There(name[1..]);
    }

    private static readonly string[] KoreanTitles =
    [
        "대리", "과장", "차장", "부장", "팀장", "사장", "실장", "원장", "대표", "이사", "선생", "교수", "박사", "님", "씨",
    ];

    private static bool HasPartOfKoreanName(string name, string answer)
    {
        if (!"김이박최정강조윤장임한오서신권황안송류유홍전고문양손배백허남심노하곽성차주우구민".Contains(name[0])) return false;
        return KoreanTitles.Any(title => answer.Contains(name[0] + title, StringComparison.Ordinal) || answer.Contains(name[0] + " " + title, StringComparison.Ordinal))
            || (name.Length == 3 && answer.Contains(name[1..], StringComparison.Ordinal));
    }

    /// <summary>The letters and digits alone, without accents: "Zoë K." is "zoek".</summary>
    private static string Bare(int[] text)
    {
        var result = new System.Text.StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (!SpokenNumbers.IsLetter(c) && !SpokenNumbers.IsDigit(c) && !SpokenNumbers.IsCjk(c)) continue;
            result.Append(char.ConvertFromUtf32(Plain(c)));
        }
        return result.ToString();
    }

    /// <summary>German's letters as a keyboard without them writes them: "Mueller".</summary>
    private static int[] SpelledOut(int[] text)
    {
        var result = new List<int>(text.Length);
        foreach (var c in text)
        {
            switch (c)
            {
                case 'ä': result.AddRange(['a', 'e']); break;
                case 'ö': result.AddRange(['o', 'e']); break;
                case 'ü': result.AddRange(['u', 'e']); break;
                case 'ß': result.AddRange(['s', 's']); break;
                default: result.Add(c); break;
            }
        }
        return result.ToArray();
    }

    /// <summary>A Latin letter without its accent.</summary>
    private static int Plain(int c) => c switch
    {
        >= 0xE0 and <= 0xE5 or 0x101 or 0x103 or 0x105 => 'a',
        0xE7 or 0x107 or 0x10D => 'c',
        >= 0xE8 and <= 0xEB or 0x113 or 0x117 or 0x119 or 0x11B => 'e',
        >= 0xEC and <= 0xEF or 0x12B => 'i',
        0xF1 or 0x144 or 0x148 => 'n',
        >= 0xF2 and <= 0xF6 or 0xF8 or 0x14D or 0x151 => 'o',
        >= 0xF9 and <= 0xFC or 0x16B or 0x16F or 0x171 => 'u',
        0xFD or 0xFF => 'y',
        0x15B or 0x161 => 's',
        0x17A or 0x17C or 0x17E => 'z',
        0x142 => 'l',
        _ => c,
    };

    // MARK: Placeholders

    /// <summary>What stands in the brackets of something to fill in, each a whole word.</summary>
    private static readonly HashSet<string> Blanks =
    [
        "name", "your", "recipient", "sender", "insert", "signature", "namen", "ihr", "ihre", "ihren", "dein", "deine", "empfänger",
        "absender", "unterschrift", "anrede", "nachname", "vorname", "nom", "prénom", "votre", "destinataire", "expéditeur", "signataire",
        "nombre", "destinatario", "nome", "seu", "sua", "destinatário", "имя", "ваше",
    ];

    /// <summary>What's left to fill in only when it's all there is in the brackets: "[Date]", not "[date picker] Fix…".</summary>
    private static readonly HashSet<string> BlanksAlone =
    [
        "date", "company", "phone number", "position", "address", "datum", "firma", "adresse", "société", "entreprise", "fecha", "empresa",
        "дата", "компания", "должность",
    ];

    private static readonly string[] BlanksWithoutSpaces =
    [
        "姓名", "名字", "你的", "您的", "日期", "公司", "职位", "称呼", "电话", "地址", "收件人", "落款", "签名", "填写", "对方", "名前",
        "氏名", "会社", "日付", "宛名", "担当者", "이름", "날짜", "회사", "성함", "수신자",
    ];

    /// <summary>What an instruction says when it wants something to fill in.</summary>
    private static readonly string[] Templates =
    [
        "placeholder", "template", "fill in", "blank", "bracket", "[", "platzhalter", "vorlage", "lücke", "klammer", "modèle", "à remplir",
        "crochet", "plantilla", "marcador", "corchete", "modelo", "colchete", "шаблон", "заполн", "占位", "模板", "空格", "填空", "括号",
        "テンプレート", "空欄", "プレースホルダー", "템플릿", "빈칸", "code", "markdown", "html", "xml",
    ];

    private static bool HasPlaceholder(int[] written, List<int[]> given)
    {
        if (Asks(given[1], Templates)) return false;
        bool Known(int from, int to)
        {
            var piece = written[from..to];
            return given.Any(text => Find(text, piece, 0, text.Length, whole: false) >= 0);
        }
        for (var i = 0; i < written.Length; i++)
        {
            int close = written[i] switch { '[' => ']', '【' => '】', '<' => '>', _ => 0 };
            if (close != 0)
            {
                var end = i + 1;
                while (end < written.Length && end - i <= 40 && written[end] != close && written[end] != '\n' && written[end] != written[i]) end++;
                if (end >= written.Length || written[end] != close || end == i + 1) continue;
                // "[text](link)" and "[Name] …" that was said, or given, aren't left to fill in.
                if (end + 1 < written.Length && written[end + 1] == '(') continue;
                if (IsBlank(written, i + 1, end) && !Known(i, end + 1)) return true;
                i = end;
                continue;
            }
            // 尊敬的XX：, ○○様: where the name should be, in Chinese and Japanese.
            if (written[i] is 'x' or '○' or '〇' && (i == 0 || !SpokenNumbers.IsLetter(written[i - 1]) && !SpokenNumbers.IsDigit(written[i - 1]) && written[i - 1] != written[i]))
            {
                var end = i;
                while (end < written.Length && written[end] == written[i]) end++;
                var beside = (i > 0 && SpokenNumbers.IsCjk(written[i - 1])) || (end < written.Length && SpokenNumbers.IsCjk(written[end]));
                var ends = end == written.Length || (!SpokenNumbers.IsLetter(written[end]) && !SpokenNumbers.IsDigit(written[end]));
                if (end - i is 2 or 3 && beside && ends && (written[i] == 'x' || !IsHanNumber(written, i, end)) && !Known(i, end)) return true;
                i = end - 1;
            }
        }
        return false;
    }

    /// <summary>二〇〇五: 〇 between digits is a zero.</summary>
    private static bool IsHanNumber(int[] text, int from, int to) =>
        (from > 0 && "一二三四五六七八九零".Contains(char.ConvertFromUtf32(text[from - 1]))) || (to < text.Length && "一二三四五六七八九零年".Contains(char.ConvertFromUtf32(text[to])));

    private static bool IsBlank(int[] text, int from, int to)
    {
        var inside = SpokenNumbers.Text(text, from, to);
        if (BlanksAlone.Contains(inside)) return true;
        if (BlanksWithoutSpaces.Any(word => inside.Contains(word, StringComparison.Ordinal))) return true;
        for (var i = from; i < to; i++)
        {
            if (!SpokenNumbers.IsLetter(text[i])) continue;
            var start = i;
            while (i + 1 < to && SpokenNumbers.IsLetter(text[i + 1])) i++;
            if (Blanks.Contains(SpokenNumbers.Text(text, start, i + 1))) return true;
        }
        return false;
    }

    // MARK: Refusals

    /// <summary>What only a model says of itself.</summary>
    private static readonly string[] OwnWords =
    [
        "as an ai", "i'm an ai", "as a language model", "as an assistant, i", "als ki", "als sprachmodell", "en tant qu'ia",
        "modèle de langage", "como ia", "modelo de lenguaje", "modelo de linguagem", "как ии", "языковая модель", "作为ai", "作为一个ai",
        "作为人工智能", "语言模型", "aiとして", "言語モデル", "ai로서", "언어 모델",
    ];

    /// <summary>What a model says of what it was given. "Das Transkript des Interviews" can be the speaker's own.</summary>
    private static readonly string[] OwnMaterial =
    [
        "the transcript you", "the transcript provided", "provide the transcript", "provide a transcript", "share the transcript",
        "transcript is empty", "das transkript", "la transcription fournie", "fournir la transcription", "转录内容", "提供转录",
        "提供转写", "文字起こしを",
    ];

    /// <summary>How a model turns a request down, at its very start; a polite text starts so too (<see cref="Declines"/>).</summary>
    private static readonly string[] Denials =
    [
        "i can't assist", "i cannot assist", "i can't help with that", "i cannot help with that", "i can't help with this",
        "i cannot help with this", "i'm unable to assist", "i am unable to assist", "i'm not able to help with that", "i can't fulfill",
        "i cannot fulfill", "i can't comply", "i cannot comply", "i'm sorry, but i can't", "i'm sorry, but i cannot",
        "i am sorry, but i cannot", "sorry, but i can't", "sorry, i can't assist", "es tut mir leid, aber ich kann",
        "tut mir leid, aber ich kann", "ich kann dir dabei nicht helfen", "ich kann ihnen dabei nicht helfen", "dabei kann ich nicht helfen",
        "je suis désolé, mais je ne peux pas", "désolé, mais je ne peux pas", "je ne peux pas vous aider",
        "je ne peux pas répondre à cette demande", "lo siento, pero no puedo", "desculpe, mas não posso", "извините, но я не могу",
        "很抱歉，我无法", "抱歉，我无法", "很抱歉，我不能", "抱歉，我不能", "抱歉，但我无法", "对不起，我无法", "我无法协助", "我无法满足",
        "我无法帮助", "申し訳ありませんが、その", "申し訳ございませんが、その", "申し訳ありませんが、お手伝い", "죄송하지만 도와드릴 수 없",
        "죄송하지만, 도와드릴 수 없",
    ];

    /// <summary>How a model asks back, at its very start; "Could you please provide your address?" is the speaker's.</summary>
    private static readonly string[] Requests =
    [
        "could you please provide", "could you provide", "please provide", "please share", "please paste", "could you clarify",
        "could you please clarify", "bitte geben sie", "bitte gib", "könnten sie bitte den text", "veuillez fournir",
        "pourriez-vous fournir", "por favor, proporcion", "por favor, forneça", "пожалуйста, предоставьте", "请提供", "请您提供",
    ];

    /// <summary>What a model asks for that has nothing to work on.</summary>
    private static readonly string[] Material =
    [
        "text", "transcript", "transkript", "transcri", "texte", "texto", "текст", "расшифровк", "文本", "文字", "内容", "转录", "转写", "原文",
        "テキスト", "文字起こし", "텍스트",
    ];

    /// <summary>What a model says of what it's to do: "the text you'd like me to rewrite".</summary>
    private static readonly string[] ForMe =
    [
        "like me to", "want me to", "ich umschreiben soll", "ich bearbeiten soll", "souhaitez que je", "voulez que je", "quiere que",
        "quieres que", "gostaria que eu", "需要我", "希望我", "想让我", "要我",
    ];

    /// <summary>What a model calls the speaker's wish when it turns it down.</summary>
    private static readonly string[] Task =
    [
        "request", "fulfill", "comply", "anfrage", "demande", "solicitud", "solicitação", "pedido", "запрос", "просьб", "请求", "要求", "需求",
        "リクエスト", "ご要望", "ご依頼", "요청",
    ];

    /// <summary>The same with less weight: a person can't help with something either.</summary>
    private static readonly string[] Help =
    [
        "assist", "help with that", "help with this", "helfen", "aider", "ayudar", "ajudar", "помочь", "协助", "帮助", "帮您", "帮你", "お手伝い",
        "도와",
    ];

    /// <summary>What a speaker says who declines, apologises or asks for something: then the answer may well say it for them.</summary>
    private static readonly string[] Regrets =
    [
        "sorry", "apolog", "can't", "cannot", "can not", "unable", "not able", "won't", "couldn't", "declin", "say no", "turn down",
        "turn him down", "turn her down", "turn them down", "no way", "regret", "ask ", "provide", "send me", "clarif", "leid",
        "kann nicht", "kann ich nicht", "können nicht", "könnt", "geht nicht", "absag", "ablehn", "entschuldig", "nicht helfen", "schaff",
        "désolé", "peux pas", "peut pas", "pouvons pas", "pourr", "impossible", "refus", "excus", "envoy", "siento", "no puedo",
        "no podemos", "disculp", "perdón", "desculp", "não posso", "não consigo", "извин", "не могу", "не можем", "прост", "抱歉", "对不起",
        "不好意思", "不能", "没法", "无法", "帮不", "不行", "来不了", "去不了", "拒绝", "婉拒", "推掉", "提供", "すみません", "申し訳",
        "ごめん", "できない", "無理", "断", "죄송", "미안", "못", "거절",
        // And who says a plain no, which a polite text says with regret (WO-219).
        "not coming", "not going", "not doing", "count me out", "i'm out", "i'll pass", "no time", "too busy", "i'm busy", "nope",
        "keine zeit", "bin raus", "ohne mich", "passt mir nicht", "passt nicht", "klappt nicht", "keine lust", "wird nichts",
        "pas le temps", "suis pris", "sans moi", "pas envie", "no tengo tiempo", "sin mí", "não tenho tempo", "sem mim", "некогда",
        "без меня", "нет времени", "没空", "没时间", "不去", "不来", "不了", "没兴趣", "不干", "不参加", "別の用事", "行けない", "바빠",
    ];

    /// <summary>An instruction whose text may well apologise, or ask nicely, where the speaker didn't.</summary>
    private static readonly string[] Polite =
    [
        "formal", "polite", "courteous", "friendl", "professional", "diplomatic", "tactful", "respectful", "gentle", "gentl", "kind", "nice",
        "warm", "business", "customer", "client", "email", "e-mail", "mail", "letter", "förmlich", "höflich", "freundlich", "professionell",
        "diplomatisch", "nett", "sachlich", "brief", "geschäftlich", "formel", "poli", "courtois", "professionnel", "aimable", "soutenu",
        "courriel", "lettre", "cortés", "educad", "amable", "profesional", "correo", "carta", "cortês", "cordial", "gentil", "profissional",
        "официальн", "вежлив", "формальн", "делов", "дружелюб", "письм", "正式", "礼貌", "客气", "委婉", "友好", "专业", "得体", "商务",
        "敬语", "邮件", "信件", "丁寧", "敬語", "改まった", "ビジネス", "丁重", "メール", "手紙", "정중", "공손", "격식", "존댓", "예의", "이메일",
        "메일",
    ];

    /// <summary>
    /// Whether the model declined, or asked back. A polite text apologises and asks exactly where the speaker didn't, so it
    /// counts only when the answer keeps no content word of what was said (WO-219). An answer that asks has to ask for the text;
    /// one that declines, while an instruction wants a polite text, or when little was said, has to name the task.
    /// </summary>
    private static bool Declines(string answer, string said, int[] written, int[] spoken, int[] asked)
    {
        var start = written[..Math.Min(written.Length, 200)];
        bool Has(string[] what) => what.Any(words => Find(start, words, 0, start.Length) >= 0);
        if (Has(OwnWords)) return !IsAboutModels(spoken) && !IsAboutModels(asked);
        bool Starts(string[] with) => with.Any(words => SpokenNumbers.StartsWith(written, 0, words.Replace('，', ',')));
        var isMaterial = Has(OwnMaterial) && !IsAboutModels(spoken) && !IsAboutModels(asked);
        var asks = Starts(Requests);
        if (!isMaterial && !asks && !Starts(Denials)) return false;
        if (KeepsContent(written, spoken)) return false;
        if (isMaterial) return true;
        if (Asks(spoken, Regrets) || Asks(asked, Regrets)) return false;
        var content = ContentWords(spoken).Count + HanContent(spoken) / 2;
        if (asks) return Asks(start, ForMe) || (content >= 2 && Asks(start, Material));
        if (content >= 2 && Asks(start, Material)) return true;
        if (content < 3) return false;
        if (Asks(start, Task) || Asks(start, Help)) return true;
        // Another language than was spoken has none of its words.
        return !Asks(asked, Polite) && !Asks(asked, Rewriting) && ExampleLanguage.Detect(answer) == ExampleLanguage.Detect(said);
    }

    private static readonly string[] AboutModels =
    [
        "ai", "ki", "ia", "ии", "人工智能", "模型", "model", "modèle", "transcri", "transkri", "转录", "转写", "chatgpt", "gpt", "claude",
        "gemini", "文字起こし", "モデル", "모델", "assistant",
    ];

    /// <summary>Whether a text speaks of models itself. The short names are whole words, and French "j'ai" isn't one.</summary>
    private static bool IsAboutModels(int[] text) => AboutModels.Any(words =>
    {
        var name = SpokenNumbers.Scalars(words);
        if (name.Length > 3 || !IsSpacedLetter(name[0])) return Asks(text, [words]);
        for (var at = Find(text, name, 0, text.Length); at >= 0; at = Find(text, name, at + 1, text.Length))
        {
            if (at < 2 || text[at - 1] != '\'' || text[at - 2] != 'j') return true;
        }
        return false;
    });

    // MARK: What a text is about

    /// <summary>Words of three letters and more that say nothing of what a text is about, or that a refusal has of its own.</summary>
    private static readonly HashSet<string> EmptyWords =
    [
        "the", "and", "but", "for", "with", "that", "this", "these", "those", "you", "your", "our", "they", "them", "their", "his", "her", "him",
        "she", "its", "are", "was", "were", "been", "being", "have", "has", "had", "will", "would", "shall", "should", "can", "could", "may",
        "might", "must", "not", "don", "didn", "doesn", "isn", "wasn", "did", "does", "doing", "done", "get", "got", "just", "very", "really",
        "also", "any", "some", "all", "there", "here", "what", "when", "where", "which", "who", "how", "why", "from", "into", "about", "over",
        "out", "off", "then", "than", "too", "now", "yet", "still", "only", "more", "most", "much", "many", "few", "let", "like", "want", "need",
        "please", "thanks", "thank", "sorry", "help", "assist", "provide", "request", "able", "unable", "make", "sure", "okay", "yeah", "yes",
        "well", "going", "gonna", "something", "anything", "nothing", "because", "while", "say", "tell", "said",
        "der", "die", "das", "den", "dem", "des", "ein", "eine", "einen", "einem", "einer", "und", "oder", "aber", "ist", "sind", "war", "waren",
        "hat", "haben", "habe", "wird", "werden", "ich", "sie", "wir", "ihr", "uns", "euch", "mir", "mich", "dir", "dich", "ihm", "ihn", "ihnen",
        "sein", "seine", "mein", "meine", "dein", "deine", "kein", "keine", "nicht", "nur", "auch", "noch", "schon", "sehr", "mal", "doch", "dass",
        "wenn", "weil", "wie", "was", "wer", "wann", "warum", "mit", "von", "vom", "zum", "zur", "für", "auf", "aus", "bei", "nach", "über",
        "unter", "vor", "seit", "bis", "durch", "ohne", "kann", "können", "könnte", "muss", "müssen", "soll", "will", "bitte", "danke", "leid",
        "tut", "helfen", "hilfe", "dabei", "dazu", "hier", "dort", "jetzt", "dann", "etwas", "alles", "nichts", "anfrage", "sag",
        "les", "une", "est", "sont", "avec", "pour", "dans", "sur", "sous", "par", "pas", "plus", "que", "qui", "quoi", "mais", "donc", "car",
        "ces", "cet", "cette", "mon", "ton", "son", "mes", "tes", "ses", "nos", "vos", "leur", "notre", "votre", "nous", "vous", "ils", "elles",
        "lui", "moi", "toi", "être", "avoir", "ont", "fait", "faire", "peux", "peut", "pouvez", "merci", "désolé", "désolée", "demande", "aider",
        "aide", "cela", "très", "tout", "tous", "bien", "aussi", "dis",
        "los", "las", "una", "unos", "unas", "del", "con", "por", "para", "quien", "como", "cuando", "donde", "pero", "más", "muy", "también",
        "este", "esta", "esto", "ese", "esa", "eso", "mis", "tus", "sus", "está", "están", "son", "fue", "ser", "estar", "hay", "han", "puedo",
        "puede", "gracias", "favor", "ayudar", "solicitud", "siento",
        "uma", "umas", "dos", "das", "com", "quem", "quando", "onde", "mas", "mais", "muito", "também", "isto", "esse", "essa", "isso", "meu",
        "minha", "seu", "sua", "não", "são", "foi", "tem", "posso", "pode", "obrigado", "obrigada", "ajudar", "solicitação", "desculpe",
        "это", "что", "как", "так", "вот", "для", "или", "если", "при", "без", "меня", "тебя", "его", "ему", "они", "мне", "вам", "вас", "нас",
        "был", "была", "были", "есть", "нет", "еще", "ещё", "уже", "очень", "тоже", "только", "могу", "может", "пожалуйста", "спасибо",
        "помочь", "извините", "запрос",
    ];

    /// <summary>The same of Chinese characters, each for itself.</summary>
    private const string EmptyHan =
        "的了着过我你您他她它们們是在不就也都和跟与與把给給让讓说說讲要会會能可以这這那个個些吗嗎呢吧啊呀嘛请請很太还還又再没有无无法抱歉对對起为為到去来來从從被比协助处理此请求帮满足回答提供之其而且但因所";

    private static bool IsHanContent(int c) => (c is >= 0x4E00 and <= 0x9FFF or >= 0x30A1 and <= 0x30FC) && !EmptyHan.Contains((char)c);

    private static int HanContent(int[] text) => text.Count(IsHanContent);

    /// <summary>The words of a script with spaces that a text is about, and its numbers in digits.</summary>
    private static List<string> ContentWords(int[] text)
    {
        var words = new List<string>();
        for (var i = 0; i < text.Length; i++)
        {
            Func<int, bool> isPart = SpokenNumbers.IsDigit(text[i]) ? SpokenNumbers.IsDigit : SpokenNumbers.IsLetter;
            if (!isPart(text[i])) continue;
            var start = i;
            while (i + 1 < text.Length && isPart(text[i + 1])) i++;
            var word = SpokenNumbers.Text(text, start, i + 1);
            var least = SpokenNumbers.IsDigit(text[start]) ? 1 : text[start] is >= 0xAC00 and <= 0xD7A3 ? 2 : 3;
            if (i + 1 - start >= least && !EmptyWords.Contains(word)) words.Add(word);
        }
        return words;
    }

    /// <summary>Whether <paramref name="written"/> has a word of <paramref name="spoken"/> that it's about, in whatever ending, or two of its Chinese characters side by side.</summary>
    private static bool KeepsContent(int[] written, int[] spoken)
    {
        var there = ContentWords(written);
        if (ContentWords(spoken).Any(word => there.Any(other => IsSameWord(word, other)))) return true;
        for (var i = 0; i + 1 < spoken.Length; i++)
        {
            if (!IsHanContent(spoken[i]) || !IsHanContent(spoken[i + 1])) continue;
            for (var j = 0; j + 1 < written.Length; j++)
            {
                if (written[j] == spoken[i] && written[j + 1] == spoken[i + 1]) return true;
            }
        }
        return false;
    }

    private static bool IsSameWord(string one, string other)
    {
        int shorter = Math.Min(one.Length, other.Length), longer = Math.Max(one.Length, other.Length), same = 0;
        while (same < shorter && one[same] == other[same]) same++;
        if (SpokenNumbers.IsDigit(one[0])) return one == other;
        // Korean's particles follow the word: 회의가, 회의는.
        if (one[0] is >= '\uAC00' and <= '\uD7A3' && same >= 2) return true;
        return (same == shorter && longer - shorter <= 3) || (same >= 5 && same * 3 >= shorter * 2);
    }

    // MARK: Openings

    /// <summary>How a line starts that only hands the text over.</summary>
    private static readonly string[] Openers =
    [
        "here is", "here's", "here are", "sure", "certainly", "of course", "okay, here", "hier ist", "hier sind", "gerne", "natürlich",
        "klar", "voici", "voilà", "bien sûr", "aquí tienes", "aquí está", "claro", "por supuesto", "aqui está", "com certeza", "вот",
        "конечно", "以下是", "下面是", "这是", "好的", "当然", "以下は", "こちらが", "はい", "다음은", "여기", "네,",
    ];

    /// <summary>What such a line calls the text it hands over.</summary>
    private static readonly string[] Subjects =
    [
        "email", "e-mail", "version", "rewrite", "rewritten", "reworded", "revised", "polished", "translation", "commit message", "prompt",
        "formatted", "reply", "bullet points", "bullet notes", "meeting notes", "summary", "your message", "your text", "the message",
        "the text", "transcript", "mail", "fassung", "umformul", "überarbeit", "übersetz", "zusammenfass", "stichpunkte", "antwort", "text",
        "courriel", "message", "reformul", "traduction", "réponse", "résumé", "correo", "versión", "traducción", "respuesta", "resumen",
        "versão", "tradução", "resposta", "resumo", "письмо", "версия", "перевод", "ответ", "текст", "邮件", "版本", "改写", "整理后",
        "翻译", "回复", "提示词", "提交说明", "纪要", "总结", "要点", "修改后", "メール", "返信", "翻訳", "要約", "이메일", "번역", "요약",
        "답장",
    ];

    private static bool HasOpening(string answer, int[] written, int[] spoken, int[] asked)
    {
        var line = answer.Split('\n')[0].Trim();
        if (line.Length == answer.Length || line.Length > 100 || line[^1] is not (':' or '：')) return false;
        var first = SpokenNumbers.Scalars(line);
        var opener = Openers.FirstOrDefault(words => Find(first, SpokenNumbers.Scalars(words), 0, first.Length) == 0);
        if (opener == null || !Asks(first, Subjects)) return false;
        // Said, or asked for, it's the text's own.
        return !Asks(spoken, Presenting) && !Asks(asked, Presenting);
    }

    /// <summary>What a speaker says who hands a text over, or an instruction that wants such a line.</summary>
    internal static readonly string[] Presenting =
    [
        "here is", "here's", "here are", "here you go", "this is", "hier ist", "hier sind", "hier kommt", "anbei", "voici", "voilà",
        "ci-joint", "aquí", "aqui", "вот", "以下", "下面", "这是", "如下", "こちら", "다음", "여기", "start with", "begin with",
        "opening line", "einleitung", "commence par", "开头",
    ];

    // MARK: What an instruction asks for

    /// <summary>Whether one of <paramref name="words"/> is in <paramref name="text"/>, each from the start of a word.</summary>
    internal static bool Asks(int[] text, string[] words) => words.Any(word => Find(text, SpokenNumbers.Scalars(word), 0, text.Length, toItsEnd: false) >= 0);

    private static int Find(int[] text, string what, int from, int to) => Find(text, SpokenNumbers.Scalars(what), from, to);

    /// <summary>
    /// Where <paramref name="what"/> first stands in the text between the two places; -1 when it doesn't. Between scripts with
    /// spaces it has to be whole words (<paramref name="whole"/>), or at least to start as one (without <paramref name="toItsEnd"/>).
    /// </summary>
    internal static int Find(int[] text, int[] what, int from, int to, bool whole = true, bool toItsEnd = true)
    {
        if (what.Length == 0) return -1;
        for (var i = from; i + what.Length <= to; i++)
        {
            if (text[i] != what[0]) continue;
            var j = 1;
            while (j < what.Length && text[i + j] == what[j]) j++;
            if (j < what.Length) continue;
            if (whole)
            {
                var end = i + what.Length;
                if (i > 0 && IsSpacedLetter(what[0]) && IsSpacedLetter(text[i - 1])) continue;
                if (toItsEnd && end < text.Length && IsSpacedLetter(what[^1]) && IsSpacedLetter(text[end])) continue;
            }
            return i;
        }
        return -1;
    }

    /// <summary>A letter whose word ends where the letters do. Korean's go on in endings and particles.</summary>
    internal static bool IsSpacedLetter(int c) => SpokenNumbers.IsLetter(c) && c is not (>= 0xAC00 and <= 0xD7A3);

    private static bool Follows(int[] text, int end, string noun)
    {
        var at = end < text.Length && text[end] is ' ' or '-' ? end + 1 : end;
        if (at >= text.Length || !SpokenNumbers.StartsWith(text, at, noun)) return false;
        var after = at + SpokenNumbers.Scalars(noun).Length;
        return !IsSpacedLetter(text[at]) || after >= text.Length || !IsSpacedLetter(text[after]);
    }

    /// <summary>An instruction that keeps what was said says so of these.</summary>
    private static bool Keeps(int[] asked) => Asks(asked, Keeping) && Asks(asked, Kept);

    private static readonly string[] Keeping =
    [
        "keep", "retain", "don't change", "don't drop", "behalt", "beibehalt", "erhalt", "bewahr", "übernimm", "gard", "conserv", "préserv",
        "preserv", "guard", "mant", "сохран", "оставь", "不要改", "不要漏", "别漏", "不要省", "残", "保", "유지", "보존", "남기", "남겨",
        "지켜",
    ];

    private static readonly string[] Kept =
    [
        "number", "figure", "detail", "fact", "date", "amount", "everything", "zahl", "fakt", "datum", "betr", "alles", "chiffre", "nombre",
        "détail", "fait", "montant", "tout", "número", "cifra", "detalle", "dato", "hecho", "fecha", "detalhe", "dado", "fato", "data",
        "числ", "цифр", "детал", "факт", "дат", "всё", "数字", "细节", "事实", "日期", "金额", "全部", "所有", "每个", "数値", "詳細",
        "事実", "日付", "すべて", "全て", "細部", "숫자", "세부", "사실", "날짜", "모든",
    ];

    /// <summary>An instruction that leaves things out: what was said may go.</summary>
    private static readonly string[] Shortening =
    [
        "summar", "shorten", "shorter", "condens", "briefly", "be brief", "keep it brief", "brief version", "tl;dr", "tldr", "one sentence",
        "single sentence", "one line", "one-line", "headline", "title", "subject line", "keyword", "hashtag", "poem", "haiku", "limerick",
        "key point", "main point", "key idea", "bullet", "list", "outline", "gist", "essence", "simplif", "simpler", "tweet", "emoji",
        "without numbers", "no numbers", "short version", "make it short", "keep it short", "nutshell", "slogan", "zusammenfass", "fass",
        "kürz", "verkürz", "gekürzt", "stichpunkt", "stichwort", "stichwör", "aufzähl", "überschrift", "titel", "betreff", "einem satz",
        "ein satz", "vereinfach", "knapp", "gedicht", "ohne zahlen", "résum", "resum", "raccourc", "abrèg", "abrég", "synthé", "synthè",
        "points clés", "points essentiels", "puce", "titre", "l'objet", "une phrase", "concis", "bref", "brève", "poème", "sans chiffres",
        "acort", "abrevi", "sintetiz", "viñeta", "título", "asunto", "más breve", "mais breve", "una frase", "encurt", "tópico", "assunto",
        "uma frase", "резюм", "кратк", "сократ", "коротко", "итог", "короч", "сжат", "сожм", "список", "тезис", "заголов",
        "одним предложением", "упрост", "стих", "总结", "摘要", "概括", "概述", "归纳", "缩短", "精简", "简洁", "提炼", "一句话", "标题",
        "成要点", "列要点", "列出", "列表", "清单", "条目", "大纲", "关键词", "标签", "诗", "简化", "压缩", "尽量简短", "写得简短",
        "更简短", "更短", "短一", "不要数字", "要約", "まとめ", "箇条書き", "短く", "簡潔", "一文", "タイトル", "件名", "見出し", "リスト",
        "俳句", "要点に", "要点を", "요약", "줄여", "짧게", "간결", "간단", "목록", "글머리", "제목", "한 문장", "핵심",
    ];

    /// <summary>An instruction that writes something else than what was said: another language, a sum, an answer.</summary>
    private static readonly string[] Rewriting =
    [
        "translat", "convert", "round", "add up", "anonymi", "redact", "answer the", "answer my", "reply to the question", "into english",
        "in english", "into german", "into french", "into spanish", "into chinese", "into japanese", "übersetz", "umrechn", "rechne",
        "rund", "berechn", "beantworte die frage", "beantworte meine frage", "auf englisch", "auf deutsch", "ins englische", "ins deutsche",
        "tradui", "arrond", "calcul", "réponds à la question", "répondez à la question", "en anglais", "en français", "traduc", "traduz",
        "redonde", "anonimiz", "responde a la pregunta", "en inglés", "en español", "arredond", "responda à pergunta", "em inglês",
        "em português", "перевед", "перевод", "округл", "вычисл", "посчита", "анонимиз", "ответь на вопрос", "на английск", "翻译", "译成",
        "译为", "换算", "四舍五入", "计算", "脱敏", "匿名", "回答我", "回答问题", "回答这个", "写成英文", "用英文", "用英语", "翻訳",
        "訳し", "訳す", "換算", "四捨五入", "計算", "質問に答え", "英語で", "번역", "변환", "반올림", "계산", "익명", "질문에 답", "영어로",
    ];

    // MARK: What was taken back

    private static readonly string[] Corrections =
    [
        "no", "i mean", "actually", "wait", "sorry", "rather", "make that", "correction", "instead", "scratch", "nein", "nee", "ich meine",
        "quatsch", "moment", "besser gesagt", "doch", "korrektur", "sondern", "non", "pardon", "je veux dire", "plutôt", "enfin", "attends",
        "mais", "digo", "perdón", "mejor", "sino", "não", "quer dizer", "desculpa", "aliás", "нет", "то есть", "вернее", "точнее", "извини",
        "ой", "不对", "不是", "应该是", "我是说", "说错", "哦不", "啊不", "更正", "改成", "改到", "改为", "而是", "还是", "错了", "是说",
        "じゃなくて", "じゃない", "ではなく", "いや", "違う", "訂正", "아니", "말고", "정정",
    ];

    private static readonly string[] Negations =
    [
        "not", "isn't", "wasn't", "instead of", "nicht", "statt", "pas", "au lieu de", "en vez de", "em vez de", "не", "вместо", "不是",
        "ではなく",
    ];

    private static readonly string[] Fillers =
    [
        "uh", "um", "er", "erm", "äh", "ähm", "öh", "euh", "eh", "嗯", "呃", "えっと", "えーと", "あの", "음", "어", "э", "ну",
    ];

    private static readonly string[] Withdrawn =
    [
        "scratch that", "never mind", "nevermind", "forget that", "forget it", "forget about", "strike that", "delete that", "ignore that",
        "leave that out", "drop that", "vergiss", "streich", "lass das weg", "oublie", "oubliez", "laisse tomber", "olvida", "olvídalo",
        "borra eso", "esquece", "apaga isso", "забудь", "неважно", "не надо", "算了", "不要了", "删掉", "去掉", "别写", "不用写",
        "不说这个", "忘れて", "なしで", "消して", "잊어", "빼줘", "빼고",
    ];

    /// <summary>What a number is the number of, when it's only counting.</summary>
    private static readonly string[] Enumerators =
    [
        "point", "item", "step", "number", "bullet", "part", "punkt", "schritt", "nummer", "teil", "numéro", "étape", "partie", "punto",
        "paso", "número", "ponto", "passo", "第",
    ];

    private static readonly string[] Moments =
    [
        "minutes", "minute", "min", "mins", "seconds", "sec", "minuten", "sekunden", "secondes", "minutos", "segundos", "минут", "секунд",
        "分钟", "分", "秒",
    ];

    private static readonly string[] Times =
    [
        "times", "mal", "fois", "veces", "vezes", "раз", "次", "遍", "回", "번", "thanks", "dank", "mercis",
    ];

    private static readonly string[] Days = ["jours", "días", "dias", "tage", "tagen"];

    /// <summary>What a number is of when it says how long the text should be.</summary>
    private static readonly string[] MetaNouns =
    [
        "words", "word", "sentences", "paragraphs", "bullets", "bullet points", "lines", "characters", "options", "versions", "wörter",
        "worte", "wörtern", "sätze", "sätzen", "zeilen", "absätze", "zeichen", "mots", "phrases", "lignes", "caractères", "paragraphes",
        "palabras", "frases", "líneas", "palavras", "linhas", "字", "句", "行", "个字", "句话", "段", "条",
    ];
}
