using System.Text.Json.Nodes;

namespace TypelessCore;

/// <summary>
/// Hands the user's vocabulary to the speech-to-text model as spelling hints, for the models that take them.
/// </summary>
/// <remarks>
/// OpenRouter's own <c>keyterms</c> field is turned down by every speech-to-text model it serves (Oct 2026), and its
/// model list doesn't say which take what. So the provider's own field is passed through <c>provider.options</c>, for
/// the models where it was measured to work: names the model got wrong came out right with it, and terms in the list
/// that weren't spoken never showed up (see docs/DESIGN.md). Asked directly, Mistral, Deepgram and ElevenLabs document a
/// field of their own for it. Anything else gets no hints rather than a field that might be rejected; and a request that
/// is rejected anyway is sent again without them (see <see cref="ApiClient"/>).
/// </remarks>
public static class VocabularyHints
{
    public enum Style
    {
        /// <summary>Azure speech (Microsoft MAI-Transcribe): <c>phraseList.phrases</c>.</summary>
        PhraseList,
        /// <summary>OpenAI transcription models and Groq's Whisper: a <c>prompt</c> with the words spelled right.</summary>
        Prompt,
        /// <summary>AssemblyAI Universal: <c>keyterms_prompt</c>.</summary>
        KeytermsPrompt,
        /// <summary>Mistral Voxtral: a <c>context_bias</c> form field per term.</summary>
        ContextBias,
        /// <summary>Deepgram Nova-3: a <c>keyterm</c> query parameter per term.</summary>
        Keyterm,
        /// <summary>ElevenLabs Scribe: a <c>keyterms</c> form field per term.</summary>
        Keyterms,
    }

    /// <summary>The hints of a request sent to the provider itself (not through OpenRouter): a prompt, or terms sent one by one.</summary>
    public sealed record Direct(Style Style, string? Prompt = null, IReadOnlyList<string>? Terms = null)
    {
        public IReadOnlyList<string> TermList => Terms ?? [];

        public bool Equals(Direct? other) =>
            other is not null && Style == other.Style && Prompt == other.Prompt && TermList.SequenceEqual(other.TermList);

        public override int GetHashCode() => HashCode.Combine(Style, Prompt, TermList.Count);
    }

    /// <summary>At most this many terms are sent, the first ones in the list.</summary>
    public const int MaxTerms = 100;
    /// <summary>
    /// Whisper reads only the last 224 tokens of a prompt, dropping the first terms of a longer one, so a prompt is kept
    /// under half of that by <see cref="TokenEstimate"/>. Counting characters instead let 600 Chinese characters through,
    /// far over the limit. The estimate counts one token per Chinese character and per four other characters, where
    /// Whisper's tokenizer often needs two for a Chinese character (and for a comma and space): the margin covers that. In
    /// English it is about 400 characters.
    /// </summary>
    public const int MaxPromptTokens = 100;
    /// <summary>Deepgram limits the keyterms of a request to 500 tokens; the estimate stays well inside that.</summary>
    public const int MaxKeytermTokens = 400;
    /// <summary>ElevenLabs takes a keyterm of at most 50 characters and five words, without <see cref="ScribeForbidden"/>.</summary>
    public const int MaxScribeTermLength = 50;
    private const string ScribeForbidden = "<>{}[]\\";

    private static readonly string[] OpenAIPromptModels =
        ["openai/gpt-4o-transcribe", "openai/gpt-4o-mini-transcribe", "openai/gpt-transcribe", "openai/whisper-1"];

    /// <summary>How this model takes hints, or null when it doesn't (as far as was measured or documented).</summary>
    public static Style? StyleFor(ProviderId provider, string model)
    {
        model = model.Trim().ToLowerInvariant();
        return provider switch
        {
            ProviderId.OpenRouter when model.StartsWith("microsoft/mai-transcribe", StringComparison.Ordinal) => Style.PhraseList,
            ProviderId.OpenRouter when model.StartsWith("assemblyai/", StringComparison.Ordinal) => Style.KeytermsPrompt,
            ProviderId.OpenRouter when OpenAIPromptModels.Any(m => model.StartsWith(m, StringComparison.Ordinal)) => Style.Prompt,
            // Both document `prompt` on /audio/transcriptions.
            ProviderId.OpenAI or ProviderId.Groq => Style.Prompt,
            ProviderId.Mistral when model.StartsWith("voxtral", StringComparison.Ordinal) => Style.ContextBias,
            // Keyterm prompting is Nova-3's only.
            ProviderId.Deepgram when model.StartsWith("nova-3", StringComparison.Ordinal) => Style.Keyterm,
            ProviderId.ElevenLabs when model.StartsWith("scribe", StringComparison.Ordinal) => Style.Keyterms,
            _ => null,
        };
    }

    /// <summary>
    /// <paramref name="terms"/>, what the models are told as vocabulary, with the words to always get right (WO-196,
    /// <see cref="WordList.Stars(IEnumerable{string})"/>) before everything else, in their own order, each once. A pair's is
    /// the word it writes. Without any, <paramref name="terms"/> as they are.
    /// </summary>
    public static List<string> StarredFirst(IReadOnlyCollection<string> starred, IReadOnlyCollection<string> vocabulary, List<string> terms)
    {
        var stars = WordList.Stars(starred, vocabulary);
        if (stars.Count == 0) return terms;
        var written = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in vocabulary)
        {
            var entry = VocabularyEntry.Parse(item);
            written[KeyFold.Lower(entry.Text)] = entry.Term;
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var first = stars.Select(key => written.GetValueOrDefault(key, "")).Where(term => term.Length > 0 && seen.Add(KeyFold.Lower(term))).ToList();
        return [.. first, .. terms.Where(term => !seen.Contains(KeyFold.Lower(term)))];
    }

    /// <summary>The terms to send: trimmed, without duplicates, at most <see cref="MaxTerms"/>.</summary>
    public static List<string> Terms(IEnumerable<string>? vocabulary)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return (vocabulary ?? [])
            .Select(t => t.Trim())
            .Where(t => t.Length > 0 && seen.Add(t))
            .Take(MaxTerms)
            .ToList();
    }

    /// <summary>The terms as a prompt: just the words, comma-separated, cut at a whole term.</summary>
    public static string Prompt(IReadOnlyList<string> terms) => string.Join(", ", PromptTerms(terms));

    /// <summary>The terms that fit in a prompt.</summary>
    internal static List<string> PromptTerms(IReadOnlyList<string> terms)
    {
        var prompt = "";
        var kept = new List<string>();
        foreach (var term in terms)
        {
            var next = prompt.Length == 0 ? term : prompt + ", " + term;
            if (TokenEstimate.Count(next) > MaxPromptTokens) break;
            prompt = next;
            kept.Add(term);
        }
        return kept;
    }

    /// <summary>
    /// The terms this model is sent as a <c>prompt</c>, in order: none when it takes them in a field of their own, or not at
    /// all. A model can take a prompt for what was said before, and answer with it (see <see cref="AnswerCheck.IsHintEcho"/>).
    /// </summary>
    internal static List<string> PromptedTerms(ProviderId provider, string model, IEnumerable<string>? vocabulary) =>
        StyleFor(provider, model) == Style.Prompt ? PromptTerms(Terms(vocabulary)) : [];

    /// <summary>
    /// Whether a refusal (the message of a 400 or 422) names the field the hints went in, so it's the hints the provider
    /// turned down and not the audio or the model.
    /// </summary>
    internal static bool IsNamed(string message, Style style)
    {
        message = message.ToLowerInvariant();
        string[] names = style switch
        {
            Style.PhraseList => ["phraselist", "phrase_list", "phrases"],
            Style.Prompt => ["prompt"],
            Style.KeytermsPrompt => ["keyterms_prompt", "keyterms"],
            Style.ContextBias => ["context_bias"],
            Style.Keyterm => ["keyterm"],
            Style.Keyterms => ["keyterms"],
            _ => [],
        };
        return names.Any(name => message.Contains(name, StringComparison.Ordinal));
    }

    /// <summary>Deepgram's keyterms: as many of the terms, in order, as fit its token limit.</summary>
    public static List<string> Keyterms(IReadOnlyList<string> terms)
    {
        var total = 0;
        var kept = new List<string>();
        foreach (var term in terms)
        {
            total += TokenEstimate.Count(term);
            if (total > MaxKeytermTokens) break;
            kept.Add(term);
        }
        return kept;
    }

    /// <summary>The terms ElevenLabs takes: at most 50 characters and five words, none of <c>&lt;&gt;{}[]\</c>.</summary>
    public static List<string> ScribeTerms(IReadOnlyList<string> terms) => terms
        .Where(t => TextMetrics.CharacterCount(t) <= MaxScribeTermLength
                    && t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length <= 5
                    && t.IndexOfAny(ScribeForbidden.ToCharArray()) < 0)
        .ToList();

    /// <summary>The OpenRouter <c>provider</c> object carrying the hints for this model, or null.</summary>
    public static JsonObject? OpenRouterProvider(string model, IEnumerable<string>? vocabulary)
    {
        var terms = Terms(vocabulary);
        if (terms.Count == 0 || StyleFor(ProviderId.OpenRouter, model) is not { } style) return null;
        JsonArray Array() => new(terms.Select(t => (JsonNode)JsonValue.Create(t)!).ToArray());
        var options = style switch
        {
            Style.PhraseList => new JsonObject { ["azure"] = new JsonObject { ["phraseList"] = new JsonObject { ["phrases"] = Array() } } },
            Style.Prompt => new JsonObject { ["openai"] = new JsonObject { ["prompt"] = Prompt(terms) } },
            Style.KeytermsPrompt => new JsonObject { ["assemblyai"] = new JsonObject { ["keyterms_prompt"] = Array() } },
            _ => null,
        };
        return options is null ? null : new JsonObject { ["options"] = options };
    }

    /// <summary>The hints for a request to the provider itself, or null.</summary>
    public static Direct? DirectHints(ProviderId provider, string model, IEnumerable<string>? vocabulary)
    {
        var terms = Terms(vocabulary);
        if (provider == ProviderId.OpenRouter || terms.Count == 0 || StyleFor(provider, model) is not { } style) return null;
        switch (style)
        {
            case Style.Prompt:
                var prompt = Prompt(terms);
                return prompt.Length == 0 ? null : new Direct(style, Prompt: prompt);
            case Style.ContextBias:
                return new Direct(style, Terms: terms);
            case Style.Keyterm:
                var keyterms = Keyterms(terms);
                return keyterms.Count == 0 ? null : new Direct(style, Terms: keyterms);
            case Style.Keyterms:
                var scribe = ScribeTerms(terms);
                return scribe.Count == 0 ? null : new Direct(style, Terms: scribe);
            default:
                return null;
        }
    }

    /// <summary>The <c>prompt</c> form field for a direct OpenAI or Groq request, or null.</summary>
    public static string? MultipartPrompt(ProviderId provider, string model, IEnumerable<string>? vocabulary) =>
        DirectHints(provider, model, vocabulary) is { Style: Style.Prompt } hints ? hints.Prompt : null;
}
