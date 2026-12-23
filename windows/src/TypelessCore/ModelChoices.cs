namespace TypelessCore;

/// <summary>
/// What a model picker lists (WO-189): the models used lately over the others, those a search finds, and how a row names and
/// prices one. The same as macOS' <c>ModelChoices</c>; both test suites read <c>testdata/model-choice-cases.json</c>.
/// </summary>
public static class ModelChoices
{
    /// <summary>Used lately's most.</summary>
    public const int RecentLimit = 3;

    /// <summary>How many of the newest dictations are looked at for it, so a long history costs a picker nothing.</summary>
    public const int RecordsRead = 500;

    /// <summary>The picker's two lists.</summary>
    public sealed record Sections(IReadOnlyList<string> Recent, IReadOnlyList<string> Others);

    /// <summary>
    /// The last <see cref="RecentLimit"/> of the provider's models in <paramref name="used"/>, the models dictations used,
    /// newest first: each once.
    /// </summary>
    public static List<string> Recent(IEnumerable<string?> used, IReadOnlyList<ModelInfo> models)
    {
        if (models.Count == 0) return [];
        var listed = models.Select(model => model.Id).ToHashSet(StringComparer.Ordinal);
        return used.OfType<string>().Where(listed.Contains).Distinct(StringComparer.Ordinal).Take(RecentLimit).ToList();
    }

    /// <summary>
    /// <paramref name="models"/> as the picker lists them: <paramref name="recent"/> first, then the others in their order,
    /// and of both those whose name or ID has every word of <paramref name="query"/> ("": all).
    /// </summary>
    public static Sections Of(IReadOnlyList<ModelInfo> models, IReadOnlyList<string> recent, string query)
    {
        var found = ListFilter.Filter(models, query, model => model.Name + " " + model.Id).Select(model => model.Id).ToList();
        if (recent.Count == 0) return new Sections([], found);
        var kept = found.ToHashSet(StringComparer.Ordinal);
        return new Sections(recent.Where(kept.Contains).ToList(), found.Where(id => !recent.Contains(id)).ToList());
    }

    /// <summary>
    /// The model that Enter takes, with <paramref name="typed"/> in the field: the current one untouched, a whole ID the
    /// provider lists, the one model whose short name it is, else the first one the search shows; <paramref name="typed"/> as
    /// it is only when nothing matches.
    /// </summary>
    public static string Entered(string typed, string current, IReadOnlyList<ModelInfo> models, IReadOnlyList<string> recent)
    {
        if (typed == current || typed.Length == 0 || models.Any(model => model.Id == typed)) return typed;
        var named = models.Where(model => string.Equals(ShortName(model.Id), typed, StringComparison.OrdinalIgnoreCase)).ToList();
        if (named.Count == 1) return named[0].Id;
        var shown = Of(models, recent, typed);
        return shown.Recent.Concat(shown.Others).FirstOrDefault() ?? typed;
    }

    /// <summary>A model's short name: its ID's last part ("gemini-3.1-flash-lite" for "google/gemini-3.1-flash-lite").</summary>
    public static string ShortName(string id) => id.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? id;

    /// <summary>
    /// The short names that more than one of <paramref name="models"/> has ("DeepSeek-V3" of "deepseek-ai/…" and
    /// "Pro/deepseek-ai/…"): their rows say the whole ID.
    /// </summary>
    public static HashSet<string> SharedNames(IReadOnlyList<ModelInfo> models)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return models.Select(model => ShortName(model.Id)).Where(name => !seen.Add(name)).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The name a model's row shows: its short name, or its whole ID when that name is one of <paramref name="shared"/>.</summary>
    public static string RowName(string id, IReadOnlySet<string> shared) => ShortName(id) is var name && shared.Contains(name) ? id : name;

    /// <summary>"$0.25 · $1.50": a row's price, in and out per million tokens; null when either isn't known.</summary>
    public static string? Price(ModelPrice? price) =>
        price is { InputPerMillion: { } input, OutputPerMillion: { } output } ? $"{UsageFormat.Rate(input)} · {UsageFormat.Rate(output)}" : null;

    /// <summary>The same said in full, as under AI providers' clean-up model: "In $0.25 · Out $1.50 / 1M tokens".</summary>
    public static string? PriceLine(ModelPrice? price) =>
        price is { InputPerMillion: { } input, OutputPerMillion: { } output }
            ? L($"输入 {UsageFormat.Rate(input)} · 输出 {UsageFormat.Rate(output)} / 百万 token",
                $"In {UsageFormat.Rate(input)} · Out {UsageFormat.Rate(output)} / 1M tokens")
            : null;
}
