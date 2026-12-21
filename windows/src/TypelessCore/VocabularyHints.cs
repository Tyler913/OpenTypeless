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

    // MARK: The clean-up's vocabulary (WO-87)

    /// <summary>
    /// The most vocabulary terms a clean-up's prompt lists. With sync, two computers' lists can add up to a thousand
    /// terms, some 4k tokens on every dictation, most of them for words that weren't said.
    /// </summary>
    public const int MaxPromptVocabulary = 150;
    /// <summary>A term may have been heard as up to this many words ("cooper netties" for Kubernetes).</summary>
    private const int MaxHeardWords = 4;

    /// <summary>
    /// The vocabulary a clean-up's prompt lists for this transcript: all of it, as given, up to
    /// <see cref="MaxPromptVocabulary"/> terms, so the prompt is byte for byte what it was. A longer list is cut to that
    /// many, kept in its own order: first the terms the transcript has (as written, run apart like "open router", or as
    /// one of <paramref name="misheard"/>'s heard forms), then the terms that sound like some of its words
    /// (<see cref="CorrectionLearner.SoundWords"/>), then the newest terms, the list's end, to fill it up.
    /// </summary>
    public static IReadOnlyList<string> ForPrompt(IReadOnlyList<string> vocabulary, string transcript,
                                                  IReadOnlyList<Correction>? misheard = null)
    {
        if (vocabulary.Count <= MaxPromptVocabulary) return vocabulary;
        var said = Compacted(transcript);
        var heard = (misheard ?? []).Select(m => (Heard: Compacted(m.Heard), Corrected: Compacted(m.Corrected)))
            .Where(m => m.Heard.Length > 0 && said.Contains(m.Heard, StringComparison.Ordinal))
            .Select(m => m.Corrected).ToHashSet();
        // Every run of up to MaxHeardWords of the transcript's words, as one sound key, by its first sound.
        var words = CorrectionLearner.SoundWords(transcript);
        var runs = new Dictionary<char, List<string>>();
        for (var start = 0; start < words.Count; start++)
        {
            var key = "";
            for (var end = start; end < Math.Min(start + MaxHeardWords, words.Count); end++)
            {
                key += words[end];
                if (key.Length == 0) continue;
                if (!runs.TryGetValue(key[0], out var list)) runs[key[0]] = list = [];
                list.Add(key);
            }
        }
        int Rank(string term)
        {
            var written = Compacted(term);
            if (written.Length == 0) return 2;
            if (said.Contains(written, StringComparison.Ordinal) || heard.Contains(written)) return 0;
            var key = CorrectionLearner.SoundKey(term);
            if (key.Length < 2 || !runs.TryGetValue(key[0], out var candidates)) return 2;
            var allowed = key.Length / 3;
            return candidates.Any(c => Math.Abs(c.Length - key.Length) <= allowed
                && PolishMetrics.EditDistance(c.ToCharArray(), key.ToCharArray()) <= allowed) ? 1 : 2;
        }
        var ranks = vocabulary.Select(Rank).ToList();
        var picked = new HashSet<int>();
        for (var tier = 0; tier <= 1; tier++)
        {
            for (var i = 0; i < vocabulary.Count && picked.Count < MaxPromptVocabulary; i++)
            {
                if (ranks[i] == tier) picked.Add(i);
            }
        }
        for (var i = vocabulary.Count - 1; i >= 0 && picked.Count < MaxPromptVocabulary; i--) picked.Add(i);
        return Enumerable.Range(0, vocabulary.Count).Where(picked.Contains).Select(i => vocabulary[i]).ToList();
    }

    /// <summary>Lowercase letters and digits only, so "open router" holds "OpenRouter" and "A P I" holds "API".</summary>
    internal static string Compacted(string text)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var rune in text.ToLowerInvariant().EnumerateRunes())
        {
            if (System.Text.Rune.IsLetter(rune) || System.Text.Rune.IsNumber(rune)) builder.Append(rune.ToString());
        }
        return builder.ToString();
    }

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
    public static string Prompt(IReadOnlyList<string> terms)
    {
        var prompt = "";
        foreach (var term in terms)
        {
            var next = prompt.Length == 0 ? term : prompt + ", " + term;
            if (TokenEstimate.Count(next) > MaxPromptTokens) break;
            prompt = next;
        }
        return prompt;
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
