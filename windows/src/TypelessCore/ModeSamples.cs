namespace TypelessCore;

/// <summary>What a mode's page shows at its top (WO-201): what's said, and what comes out of it.</summary>
/// <param name="Said">What's said.</param>
/// <param name="Got">What comes out.</param>
/// <param name="Selected">The text selected before anything is said (Edit selection); null where there's none.</param>
public sealed record ModeSample(string Said, string Got, string? Selected = null)
{
    /// <summary>Its texts aren't for a log.</summary>
    public override string ToString() => nameof(ModeSample);
}

/// <summary>
/// The samples at the top of the modes' pages (WO-201): made up and fixed for the built-in modes, except Dictate's, which is
/// the clean-up strength's; for a mode of the speaker's own, its own example or trial. The same as macOS'
/// <c>ModeSamples</c>; both test suites read <c>testdata/mode-sample-cases.json</c>.
/// </summary>
public static class ModeSamples
{
    /// <summary>At most this many lines of a result: with more, the ones in its middle go, never its last, which signs off.</summary>
    public const int ResultLines = 3;

    /// <summary>Ask: a question and its answer.</summary>
    public static ModeSample Ask => new(
        L("鸡蛋煮几分钟是溏心的？", "How long do I boil an egg so it stays soft?"),
        L("水开后煮六分钟左右。", "About six minutes, from when the water boils."));

    /// <summary>Ask's next question, and its answer (4.0): Ask goes on from what was asked before.</summary>
    public static ModeSample AskNext => new(
        L("刚从冰箱里拿出来的呢？", "And straight from the fridge?"),
        L("多煮一分钟，七分钟左右。", "One minute more, so about seven."));

    /// <summary>Edit selection: the text selected, how to change it, and the text after.</summary>
    public static ModeSample Edit => new(
        L("语气友好一点", "Make it friendlier"),
        L("可以今天把报告发给我吗？谢谢！", "Could you send me the report today? Thank you!"),
        L("今天把报告发我。", "Send me the report today."));

    /// <summary>Translate, for the app's language.</summary>
    public static ModeSample Translation(string target) => Translation(target, Localization.Resolved);

    /// <summary>
    /// Translate: a sentence in the UI's language <paramref name="ui"/>, and the same in the language
    /// <paramref name="target"/> names (a listed language's code, or a name typed in); English for one we have no sentence in.
    /// Where the two are the same language, what's said is in English, or in Spanish when that's the language.
    /// </summary>
    public static ModeSample Translation(string target, AppLanguage ui)
    {
        var into = TranslationTarget.From(target)?.Language is { } listed ? LanguageOf(listed) : AppLanguage.En;
        var from = ui == AppLanguage.System ? AppLanguage.En : ui;
        if (from == into) from = into == AppLanguage.En ? AppLanguage.Es : AppLanguage.En;
        return new ModeSample(Sentence(from), Sentence(into));
    }

    /// <summary>
    /// The sample of the starter <paramref name="mode"/> was made from (WO-223): the one noted in it, or whose instruction it
    /// still has; null for any other mode.
    /// </summary>
    public static ModeSample? Starter(CustomMode mode) =>
        CustomModes.Starters.FirstOrDefault(starter => starter.Id == mode.Starter) is { Said.Length: > 0 } made
            ? new ModeSample(made.Said, made.Wanted) : Starter(mode.Instruction);

    /// <summary>The sample of the starter whose instruction <paramref name="instruction"/> still is, in the app's language; null for any other.</summary>
    public static ModeSample? Starter(string instruction)
    {
        var own = CustomModes.TrimmedInstruction(instruction);
        return CustomModes.Starters.FirstOrDefault(starter => starter.Instruction == own) is { Said.Length: > 0 } made
            ? new ModeSample(made.Said, made.Wanted) : null;
    }

    /// <summary>
    /// A mode of the speaker's own: its first complete example; without one its last trial while the page is open; without
    /// either <paramref name="starter"/>, the sample of the starter it was made from. Null: nothing to show.
    /// </summary>
    public static ModeSample? Own(IEnumerable<ModeExample>? examples, ModeExample? trial, ModeSample? starter)
    {
        foreach (var pair in ModeExamples.Sent(examples).Concat(ModeExamples.Sent(trial is null ? null : [trial])))
            if (Shown(pair) is { Said.Length: > 0, Got.Length: > 0 } sample) return sample;
        return starter is null ? null : Shown(new ModeExample(starter.Said, starter.Got));
    }

    /// <summary>
    /// A mode of the speaker's own on the stage (4.0), whose said side is the field a trial starts with: its first complete
    /// example, else <paramref name="starter"/>, the sample of the starter it was made from, both whole; null without either.
    /// </summary>
    public static ModeSample? Tried(IEnumerable<ModeExample>? examples, ModeSample? starter) =>
        ModeExamples.Sent(examples).FirstOrDefault() is { } first ? new ModeSample(first.Said, first.Wanted) : starter;

    /// <summary>
    /// <paramref name="pair"/> as the page has room for it: what's said on one line, and of the result's lines that have
    /// something on them <see cref="ResultLines"/> at most, the last one always: "Hi Priya, / Has the invoice gone out? … / Sam".
    /// </summary>
    internal static ModeSample Shown(ModeExample pair)
    {
        var lines = pair.Wanted.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length > ResultLines) lines = [.. lines[..(ResultLines - 2)], lines[ResultLines - 2] + " …", lines[^1]];
        var got = string.Join("\n", lines);
        return new ModeSample(string.Join(" ", pair.Said.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), got);
    }

    /// <summary>A line of a result, and how many the page may set it on.</summary>
    public readonly record struct Line(string Text, int Limit);

    /// <summary>
    /// The lines of a result as its page sets them (WO-223), each cut with "…" by itself, so a long one in the middle never
    /// takes the last one's place: one alone on up to <see cref="ResultLines"/>; of several, the last on two, and the ones
    /// before it on one, or on two when there's only one.
    /// </summary>
    public static IReadOnlyList<Line> Lines(string got)
    {
        var texts = got.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (texts.Length < 2) return [.. texts.Select(text => new Line(text, ResultLines))];
        return [.. texts.Select((text, index) => new Line(text, index == texts.Length - 1 || texts.Length == 2 ? 2 : 1))];
    }

    private static string Sentence(AppLanguage language)
    {
        string L(LocalizedText zh, LocalizedText en) => Localization.Localized(zh, en, language);
        return L("会议改到周四下午三点了。", "The meeting is now on Thursday at three.");
    }

    private static AppLanguage LanguageOf(TranslationLanguage language) => language switch
    {
        TranslationLanguage.English => AppLanguage.En,
        TranslationLanguage.Chinese => AppLanguage.Zh,
        TranslationLanguage.Japanese => AppLanguage.Ja,
        TranslationLanguage.Korean => AppLanguage.Ko,
        TranslationLanguage.Spanish => AppLanguage.Es,
        TranslationLanguage.French => AppLanguage.Fr,
        TranslationLanguage.German => AppLanguage.De,
        TranslationLanguage.Portuguese => AppLanguage.Pt,
        _ => AppLanguage.Ru,
    };
}
