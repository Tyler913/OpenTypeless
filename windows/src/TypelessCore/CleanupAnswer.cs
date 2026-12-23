namespace TypelessCore;

/// <summary>
/// A clean-up's answer, once <see cref="Prompts.SanitizePolishOutput"/> has tidied it, without what the model put round the
/// text (WO-213): a first line that only hands it over ("Here is the cleaned text:"), and one pair of quotation marks round the
/// whole of it. A word that was said is never lost: that's worse than an extra line, so both stay whenever they may have been
/// said. The same on both platforms (<c>testdata/cleanup-answer-cases.json</c>).
/// </summary>
/// <remarks>
/// Three things have to be true of a line that comes off. It stands alone, with the text after it. Every word of it is one such a
/// line is made of, in one of the nine languages (<see cref="Words"/>, <see cref="Pieces"/>): a name, a number or any other
/// word keeps it. And nothing like it was said: each of its telling words, and all words of that kind together, come at least as
/// often in the text after it as in what was said, so the line isn't the place where one of them went.
/// </remarks>
public static class CleanupAnswer
{
    /// <summary><paramref name="answer"/>, the clean-up of what was <paramref name="said"/>, as it goes in; as it came when there's nothing to take off.</summary>
    public static string Tidied(string answer, string said)
    {
        // Lines are only told apart by "\n" from here on (the macOS app's too).
        var text = answer.Replace("\r\n", "\n").Trim();
        var original = said.Trim();
        var changed = false;
        if (WithoutOpening(text, said) is { } rest)
        {
            text = rest;
            changed = true;
            // A fence round what the line handed over: the one Prompts takes off when it comes first.
            if (text.StartsWith("```", StringComparison.Ordinal)) text = ModeAnswerCheck.WithoutFence(text, original, []);
        }
        if (!SaidQuotes(said))
        {
            var bare = ModeAnswerCheck.WithoutQuotes(text, original, []);
            changed |= bare != text;
            text = bare;
        }
        return changed ? text : answer;
    }

    /// <summary>Whether the speaker said, or the speech model wrote, any quotation mark; an apostrophe isn't one.</summary>
    private static bool SaidQuotes(string said) =>
        said.Any(c => c is not ('\'' or '’') && ModeAnswerCheck.Quotes.Any(pair => pair.Open == c || pair.Close == c))
        || ModeAnswerCheck.Asks(Scalars(said), ModeAnswerCheck.SaidWrapping) || ModeAnswerCheck.Asks(Scalars(said), QuoteWords);

    /// <summary>More words of a speaker who wants quotation marks, or quotes someone (besides <see cref="ModeAnswerCheck.SaidWrapping"/>).</summary>
    private static readonly string[] QuoteWords =
    [
        "quot", "inverted comma", "speech mark", "zitat", "zitier", "anführung", "gänsefüßchen", "citation", "je cite", "cito",
        "cita textual", "fin de la cita", "citação", "кавыч", "цитат", "цитир", "引用", "双引", "括弧", "カッコ", "かぎかっこ", "인용",
    ];

    // MARK: The line before the text

    /// <summary>What a word of such a line is there for. All but the short ones of <c>Fill</c> are telling: had the line been said, they'd be there.</summary>
    private enum Kind
    {
        /// <summary>"Sure", 好的.</summary>
        Polite,
        /// <summary>"Here", 以下是.</summary>
        Opener,
        /// <summary>"Cleaned", 整理.</summary>
        Quality,
        /// <summary>"Text", "version".</summary>
        Subject,
        /// <summary>"Transcript": what only a dictation is called.</summary>
        Record,
        /// <summary>"Is", "the", "your".</summary>
        Fill,
    }

    /// <summary>The words of such a line in the languages with spaces; one with * takes any ending.</summary>
    private static readonly Dictionary<Kind, string[]> Words = new()
    {
        [Kind.Polite] =
        [
            "sure", "certainly", "okay", "ok", "absolutely", "alright", "understood", "course", "gerne", "gern", "klar", "natürlich",
            "selbstverständlich", "sicher", "sûr", "certainement", "accord", "claro", "supuesto", "certo", "certeza", "конечно",
            "хорошо", "разумеется",
        ],
        [Kind.Opener] =
        [
            "here", "this", "below", "following", "follows", "hier", "dies", "unten", "anbei", "folgend*", "nachfolgend*", "voici",
            "voilà", "dessous", "aquí", "este", "esta", "continuación", "aqui", "segue", "abaixo", "ниже", "это",
        ],
        [Kind.Quality] =
        [
            "clean", "cleaned", "tidy", "tidied", "corrected", "polished", "edited", "revised", "formatted", "reformatted", "rewritten",
            "refined", "punctuated", "improved", "final", "processed", "proofread", "transcribed", "dictated", "sauber*", "bereinigt*",
            "gereinigt*", "korrigiert*", "überarbeitet*", "aufbereitet*", "geglättet*", "verbessert*", "bearbeitet*", "formatiert*",
            "endgültig*", "fertig*", "corrigé*", "nettoyé*", "révisé*", "relu*", "reformulé*", "amélioré*", "édité*", "formaté*",
            "ponctué*", "transcrit*", "dicté*", "finale", "propre", "corregid*", "limpi*", "revisad*", "editad*", "pulid*", "mejorad*",
            "depurad*", "formatead*", "dictad*", "corrigid*", "limp*", "polid*", "melhorad*", "formatad*", "ditad*", "исправлен*",
            "очищен*", "отредактирован*", "обработан*", "отформатирован*", "приведён*", "приведен*", "вычитан*", "итогов*", "готов*",
        ],
        [Kind.Subject] =
        [
            "text", "version", "result", "output", "message", "fassung", "ergebnis", "texte", "résultat", "texto", "versión",
            "resultado", "versão", "текст", "текста", "версия", "вариант", "результат",
        ],
        [Kind.Record] =
        [
            "transcript", "transcription", "dictation", "transkript", "transkripts", "transkription", "diktat", "diktats", "abschrift",
            "dictée", "transcripción", "dictado", "transcrição", "ditado", "расшифровка", "расшифровки", "транскрипция", "транскрипции",
            "транскрипт", "диктовка", "стенограмма",
        ],
        [Kind.Fill] =
        [
            "is", "are", "the", "a", "an", "up", "of", "your", "you", "for", "with", "and", "s", "i", "ve", "have", "as", "requested",
            "from", "in", "it", "be", "out", "without", "remove", "removed", "removing", "filler", "fillers", "words", "punctuation",
            "added", "spoken", "speech", "voice", "audio", "grammar", "fully", "lightly", "properly", "ist", "der", "die", "das", "den",
            "dein", "deine", "deines", "ihr", "ihre", "ihres", "ihren", "des", "vom", "von", "für", "dich", "sie", "mit", "und", "ohne",
            "wie", "gewünscht", "folgt", "füllwörter", "zeichensetzung", "bien", "le", "la", "les", "l", "de", "du", "d", "votre",
            "vos", "vous", "ton", "ta", "pour", "avec", "sans", "et", "en", "au", "ci", "mis", "mise", "forme", "mots", "ponctuation",
            "hésitations", "está", "tienes", "tiene", "el", "los", "las", "del", "tu", "su", "para", "usted", "con", "sin", "y", "es",
            "se", "te", "dejo", "por", "muletillas", "puntuación", "o", "os", "do", "da", "e", "é", "em", "seu", "sua", "você", "com",
            "sem", "vícios", "linguagem", "pontuação", "вот", "ваш", "ваша", "ваше", "вашего", "твой", "в", "и", "без", "с", "от",
            "для", "вас", "слов", "паразитов", "порядок", "по", "запросу", "вид",
        ],
    };

    /// <summary>The pieces of such a line in Chinese (in simplified characters, see <see cref="Traditional"/>), Japanese and Korean.</summary>
    private static readonly Dictionary<Kind, string[]> Pieces = new()
    {
        [Kind.Polite] =
        [
            "好的", "当然", "没问题", "明白", "收到", "はい", "承知しました", "承知いたしました", "かしこまりました", "もちろんです",
            "네", "알겠습니다", "물론입니다", "물론이죠",
        ],
        [Kind.Opener] =
        [
            "以下是", "以下为", "以下", "下面是", "下面为", "下面", "这是", "这里是", "如下", "以下は", "以下が", "以下の", "以下に",
            "こちらが", "こちらは", "こちら", "次の", "下記", "これが", "これは", "다음은", "아래는", "다음과 같습니다", "이것은",
            "여기", "다음", "아래",
        ],
        [Kind.Quality] =
        [
            "整理", "清理", "修正", "校正", "更正", "纠正", "润色", "优化", "修改", "处理", "精简", "编辑", "改写", "排版", "校对",
            "规范", "最终", "整形", "清書", "編集", "推敲", "整えた", "添削", "校閲", "정리", "수정", "교정", "다듬은", "다듬어진",
            "편집", "보정", "정돈", "깔끔하게", "최종",
        ],
        [Kind.Subject] =
        [
            "文本", "文字", "内容", "版本", "结果", "文稿", "稿子", "テキスト", "文章", "本文", "原稿", "バージョン", "文面", "텍스트",
            "문장", "내용", "버전", "결과", "본문", "글",
        ],
        [Kind.Record] =
        [
            "转录稿", "转录", "转写稿", "转写", "听写", "口述", "语音", "录音", "逐字稿", "文字起こし", "書き起こし", "書き起こした",
            "音声入力", "전사본", "전사문", "전사", "받아쓰기", "녹취록", "녹취",
        ],
        [Kind.Fill] =
        [
            "之后", "后", "过", "的", "您", "你", "为", "已", "经", "版", "是", "好", "は", "が", "の", "に", "を", "も", "で", "した",
            "し", "しました", "いたしました", "された", "済み", "です", "ます", "になります", "となります", "でございます",
            "ございます", "とおり", "通り", "示します", "きれいに", "読みやすく", "된", "한", "하신", "입니다", "있습니다", "은", "는",
            "이", "가", "을", "를", "의", "에", "로", "으로", "본", "요청하신", "말씀하신", "드립니다", "후",
        ],
    };

    /// <summary>The characters of <see cref="Pieces"/> as they're written in traditional Chinese, and next to them in simplified.</summary>
    private const string Traditional = "後這裡裏經過轉錄寫內為爲聽語結處潤優簡當沒問題糾編輯對規範號雙終";
    private const string Simplified = "后这里里经过转录写内为为听语结处润优简当没问题纠编辑对规范号双终";

    /// <summary>A text as it's compared: <see cref="SpokenNumbers.Scalars"/>, in simplified characters.</summary>
    private static int[] Scalars(string text)
    {
        var scalars = SpokenNumbers.Scalars(text);
        for (var i = 0; i < scalars.Length; i++)
        {
            var at = scalars[i] is >= 0x4E00 and <= 0x9FFF ? Traditional.IndexOf((char)scalars[i]) : -1;
            if (at >= 0) scalars[i] = Simplified[at];
        }
        return scalars;
    }

    private static readonly Dictionary<string, Kind> Exact =
        Words.SelectMany(kind => kind.Value.Where(word => !word.EndsWith('*')).Select(word => (word, kind.Key))).ToDictionary(pair => pair.word, pair => pair.Key);

    private static readonly List<(string Stem, Kind Kind)> Stems =
        Words.SelectMany(kind => kind.Value.Where(word => word.EndsWith('*')).Select(word => (word[..^1], kind.Key))).ToList();

    /// <summary><see cref="Pieces"/> as compared, the longest first.</summary>
    private static readonly List<(int[] Text, Kind Kind)> Ordered =
        Pieces.SelectMany(kind => kind.Value.Select(piece => (Text: Scalars(piece), Kind: kind.Key))).OrderByDescending(piece => piece.Text.Length).ToList();

    /// <summary>What <see cref="Words"/> calls the text or says was done to it, as <see cref="Stem"/> has it.</summary>
    private static readonly HashSet<string> Named =
        Words.Where(kind => Names(kind.Key)).SelectMany(kind => kind.Value).Select(word => Stem(word.TrimEnd('*'))).ToHashSet();

    private static readonly List<int[]> NamedPieces = Ordered.Where(piece => Names(piece.Kind)).Select(piece => piece.Text).ToList();

    private static bool Names(Kind kind) => kind is Kind.Quality or Kind.Subject or Kind.Record;

    /// <summary>What a line was read as.</summary>
    private sealed class Line
    {
        internal readonly HashSet<Kind> Kinds = [];
        internal readonly HashSet<string> TellingWords = [];
        internal readonly List<int[]> TellingPieces = [];
        internal bool Colon;

        /// <summary>Whether it hands a text over, and doesn't only sound like it: "Here is the text", without a colon, may go on in the next line.</summary>
        internal bool HandsOver
        {
            get
            {
                var opens = Kinds.Contains(Kind.Opener);
                var record = Kinds.Contains(Kind.Record);
                var quality = Kinds.Contains(Kind.Quality);
                if (!record && !Kinds.Contains(Kind.Subject)) return false;
                return Colon ? opens || quality || record : opens && (quality || record);
            }
        }

        /// <summary>"Sure!"</summary>
        internal bool OnlyPolite => Kinds.Contains(Kind.Polite) && Kinds.All(kind => kind is Kind.Polite or Kind.Fill);
    }

    /// <summary><paramref name="text"/> without the line that hands it over, or null when there's none, or it may have been said.</summary>
    private static string? WithoutOpening(string text, string said)
    {
        var lines = text.Split('\n');
        var next = 1;
        if (Read(lines[0]) is not { } line) return null;
        if (line.OnlyPolite)
        {
            // "Sure!" on a line of its own, and then the line.
            while (next < lines.Length && lines[next].Trim().Length == 0) next++;
            if (next == lines.Length || Read(lines[next]) is not { } second) return null;
            second.TellingWords.UnionWith(line.TellingWords);
            second.TellingPieces.AddRange(line.TellingPieces);
            line = second;
            next++;
        }
        if (!line.HandsOver) return null;
        var rest = string.Join("\n", lines[next..]).Trim();
        if (!rest.Any(char.IsLetterOrDigit) || MayHaveBeenSaid(line, Scalars(said), Scalars(rest))) return null;
        return said.Contains(Rule, StringComparison.Ordinal) ? rest : WithoutRules(rest);
    }

    private const string Rule = "---";

    /// <summary>A line of dashes sets the text off from such a line, and at times from its end.</summary>
    private static string WithoutRules(string text)
    {
        var lines = text.Split('\n').ToList();
        if (lines.Count < 2 || lines[0].Trim() != Rule) return text;
        lines.RemoveAt(0);
        if (lines.Count > 1 && lines[^1].Trim() == Rule) lines.RemoveAt(lines.Count - 1);
        return string.Join("\n", lines).Trim();
    }

    /// <summary>What <paramref name="text"/>, one line, is as one that hands a text over; null when any of it is something else.</summary>
    private static Line? Read(string text)
    {
        var scalars = Scalars(text);
        var end = scalars.Length;
        while (end > 0 && scalars[end - 1] is ' ' or 0xA0 or 0x202F or '*' or '_') end--;
        if (end is 0 or > 100) return null;
        var line = new Line { Colon = scalars[end - 1] == ':' };
        if (line.Colon) end--;
        var i = 0;
        while (i < end)
        {
            var c = scalars[i];
            if (ModeAnswerCheck.IsSpacedLetter(c))
            {
                var start = i;
                while (i < end && ModeAnswerCheck.IsSpacedLetter(scalars[i])) i++;
                var word = SpokenNumbers.Text(scalars, start, i);
                if (KindOf(word) is not { } kind) return null;
                line.Kinds.Add(kind);
                if (kind != Kind.Fill || word.Length >= 5) line.TellingWords.Add(Stem(word));
            }
            else if (SpokenNumbers.IsLetter(c) || SpokenNumbers.IsCjk(c))
            {
                var found = Ordered.FindIndex(piece => i + piece.Text.Length <= end && scalars.AsSpan(i, piece.Text.Length).SequenceEqual(piece.Text));
                if (found < 0) return null;
                line.Kinds.Add(Ordered[found].Kind);
                if (Ordered[found].Kind != Kind.Fill) line.TellingPieces.Add(Ordered[found].Text);
                i += Ordered[found].Text.Length;
            }
            else if (Between.Contains(c)) i++;
            else return null;
        }
        return line;
    }

    /// <summary>What may stand between the words of such a line, as compared: Markdown's marks for bold and headings too.</summary>
    private static readonly HashSet<int> Between =
        [' ', 0xA0, 0x202F, '*', '_', '#', ',', '.', '!', '-', '\'', '(', ')', 0xA1, 0x2011, 0x2013, 0x2014, 0x3001, 0x3002];

    private static Kind? KindOf(string word)
    {
        if (Exact.TryGetValue(word, out var kind)) return kind;
        foreach (var (stem, stemKind) in Stems)
        {
            if (word.StartsWith(stem, StringComparison.Ordinal)) return stemKind;
        }
        return null;
    }

    // MARK: Whether it was said

    /// <summary>A word's first five letters, by which its forms count as one ("cleaned" and "clean up", "heres").</summary>
    private static string Stem(string word) => word.Length <= 5 ? word : word[..5];

    /// <summary>
    /// Whether <paramref name="line"/> may be where something went that was <paramref name="said"/>: a telling word of it, what
    /// a text is called or what's done to one in any words, or a phrase that hands something over, said more often than it
    /// stands in the <paramref name="rest"/> of the answer.
    /// </summary>
    private static bool MayHaveBeenSaid(Line line, int[] said, int[] rest)
    {
        List<string> spoken = WordsOf(said), written = WordsOf(rest);
        bool More(Func<string, bool> isOne) => spoken.Count(isOne) > written.Count(isOne);
        if (line.TellingWords.Any(stem => More(word => word.StartsWith(stem, StringComparison.Ordinal)))) return true;
        if (line.TellingPieces.Any(piece => Count(said, piece) > Count(rest, piece))) return true;
        if (More(word => Named.Any(stem => word.StartsWith(stem, StringComparison.Ordinal)))) return true;
        if (NamedPieces.Sum(piece => Count(said, piece)) > NamedPieces.Sum(piece => Count(rest, piece))) return true;
        // "вот" fills a Russian sentence more often than it hands something over.
        var phrases = ModeAnswerCheck.Presenting.Where(phrase => phrase != "вот").Select(Scalars).ToList();
        return phrases.Sum(phrase => Count(said, phrase)) > phrases.Sum(phrase => Count(rest, phrase));
    }

    /// <summary>The words of the languages with spaces between them.</summary>
    private static List<string> WordsOf(int[] text)
    {
        var words = new List<string>();
        for (var i = 0; i < text.Length; i++)
        {
            if (!ModeAnswerCheck.IsSpacedLetter(text[i])) continue;
            var start = i;
            while (i < text.Length && ModeAnswerCheck.IsSpacedLetter(text[i])) i++;
            words.Add(SpokenNumbers.Text(text, start, i));
        }
        return words;
    }

    /// <summary>How often <paramref name="what"/> stands in the text, from the start of a word.</summary>
    private static int Count(int[] text, int[] what)
    {
        var count = 0;
        var from = 0;
        while (ModeAnswerCheck.Find(text, what, from, text.Length, toItsEnd: false) is >= 0 and var at)
        {
            count++;
            from = at + what.Length;
        }
        return count;
    }
}
