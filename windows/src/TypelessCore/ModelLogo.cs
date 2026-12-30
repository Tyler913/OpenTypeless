namespace TypelessCore;

/// <summary>
/// Which mark to draw beside a provider or a model (3.0): the id of one of the marks in Assets/Logos
/// (<c>scripts/make_logos.py</c>), or null for none (the app then draws the provider's letters). A model goes by its name,
/// whatever serves it: "claude-…" is Anthropic's even behind an OpenAI-compatible server, "mai-transcribe-2.5" is
/// Microsoft's. The name (after the last '/') is read first, word by word, then the maker before the first '/'
/// ("google/my-model" is Google's). The same rules as macOS' <c>ModelLogo</c>; <c>testdata/logo-cases.json</c> holds the
/// cases both test suites check.
/// </summary>
public static class ModelLogo
{
    /// <summary>A rule: the mark, the words a name's word may start with, and the words it may be with only digits after.</summary>
    private sealed record Rule(string Logo, string[] Starts, string[] Words);

    /// <summary>In order: the first rule a word of the name matches wins.</summary>
    private static readonly Rule[] Rules =
    [
        new("anthropic", ["claude", "anthropic"], []),
        new("openai", ["gpt", "chatgpt", "whisper", "dall", "davinci", "openai"], ["o1", "o3", "o4"]),
        new("gemini", ["gemini", "gemma"], []),
        new("google", ["palm", "chirp"], []),
        new("microsoft", ["microsoft"], ["mai", "phi"]),
        new("meta", ["llama"], []),
        new("mistral", ["mistral", "mixtral", "voxtral", "codestral", "ministral", "pixtral", "magistral", "devstral"], []),
        new("deepseek", ["deepseek"], []),
        new("qwen", ["qwen", "qwq", "qvq", "tongyi"], []),
        new("zhipu", ["glm", "chatglm", "zhipu", "cogview"], []),
        new("kimi", ["kimi", "moonshot"], []),
        new("doubao", ["doubao"], []),
        new("grok", ["grok"], []),
        new("nvidia", ["nemotron", "parakeet", "canary", "nvidia"], []),
        new("cohere", ["command", "cohere"], []),
        new("perplexity", ["sonar", "perplexity", "pplx"], []),
        new("minimax", ["minimax", "abab"], []),
        new("elevenlabs", ["scribe", "eleven"], []),
        new("assemblyai", ["assemblyai"], []),
    ];

    /// <summary>A model ID's maker (OpenRouter's "maker/model"), when its name says nothing.</summary>
    private static readonly Dictionary<string, string> Makers = new(StringComparer.Ordinal)
    {
        ["openai"] = "openai", ["anthropic"] = "anthropic", ["google"] = "google", ["microsoft"] = "microsoft",
        ["meta"] = "meta", ["meta-llama"] = "meta", ["mistralai"] = "mistral", ["mistral"] = "mistral",
        ["deepseek"] = "deepseek", ["deepseek-ai"] = "deepseek", ["qwen"] = "qwen", ["alibaba"] = "qwen",
        ["z-ai"] = "zhipu", ["zhipuai"] = "zhipu", ["thudm"] = "zhipu", ["moonshotai"] = "kimi", ["x-ai"] = "xai",
        ["xai"] = "xai", ["nvidia"] = "nvidia", ["cohere"] = "cohere", ["perplexity"] = "perplexity",
        ["minimax"] = "minimax", ["bytedance"] = "doubao", ["bytedance-seed"] = "doubao", ["elevenlabs"] = "elevenlabs",
        ["assemblyai"] = "assemblyai", ["huggingface"] = "huggingface", ["openrouter"] = "openrouter",
    };

    /// <summary>The marks of one colour (4.7: all of them): drawn in the text colour (a template on macOS, a light and a dark file on Windows).</summary>
    public static readonly IReadOnlySet<string> Monochrome = new HashSet<string>(StringComparer.Ordinal)
    {
        "anthropic", "assemblyai", "bailian", "cohere", "deepseek", "doubao", "elevenlabs", "gemini", "github", "google",
        "grok", "groq", "huggingface", "kimi", "lmstudio", "meta", "microsoft", "minimax", "mistral", "moonshot",
        "nvidia", "ollama", "openai", "openrouter", "perplexity", "qwen", "siliconflow", "volcengine", "xai", "zhipu",
    };

    /// <summary>The mark for a model, by its name and then its maker; null when neither names one.</summary>
    public static string? ForModel(string? model)
    {
        var id = (model ?? "").Trim().ToLowerInvariant();
        if (id.Length == 0) return null;
        var last = id.LastIndexOf('/');
        var name = last >= 0 ? id[(last + 1)..] : id;
        if (Match(name) is { } byName) return byName;
        var first = id.IndexOf('/');
        if (first <= 0) return null;
        return Makers.TryGetValue(id[..first], out var byMaker) ? byMaker : null;
    }

    /// <summary>A provider's own mark; null for one with none in the set (Deepgram) and for Custom.</summary>
    public static string? ForProvider(ProviderId id) => id switch
    {
        ProviderId.OpenRouter => "openrouter",
        ProviderId.OpenAI => "openai",
        ProviderId.Groq => "groq",
        ProviderId.SiliconFlow => "siliconflow",
        ProviderId.DeepSeek => "deepseek",
        ProviderId.Gemini => "gemini",
        ProviderId.Anthropic => "anthropic",
        ProviderId.Mistral => "mistral",
        ProviderId.XAI => "xai",
        ProviderId.DashScope => "bailian",
        ProviderId.Zhipu => "zhipu",
        ProviderId.Moonshot => "moonshot",
        ProviderId.Volcengine => "volcengine",
        ProviderId.ElevenLabs => "elevenlabs",
        ProviderId.Ollama => "ollama",
        ProviderId.LMStudio => "lmstudio",
        _ => null,
    };

    /// <summary>The first rule a word of <paramref name="name"/> matches (words split at anything but a-z and 0-9).</summary>
    private static string? Match(string name)
    {
        var words = new List<string>();
        var start = -1;
        for (var i = 0; i <= name.Length; i++)
        {
            var letter = i < name.Length && ((name[i] >= 'a' && name[i] <= 'z') || (name[i] >= '0' && name[i] <= '9'));
            if (letter && start < 0) start = i;
            else if (!letter && start >= 0)
            {
                words.Add(name[start..i]);
                start = -1;
            }
        }
        foreach (var rule in Rules)
        {
            foreach (var word in words)
            {
                if (rule.Starts.Any(word.StartsWith)) return rule.Logo;
                if (rule.Words.Any(stem => word.StartsWith(stem, StringComparison.Ordinal) && word[stem.Length..].All(char.IsAsciiDigit)))
                    return rule.Logo;
            }
        }
        return null;
    }
}
