import Foundation

/// Which mark to draw beside a provider or a model (3.0): the id of one of the marks in Resources/Logos
/// (`scripts/make_logos.py`), or nil for none (the app then draws the provider's letters). A model goes by its name,
/// whatever serves it: "claude-…" is Anthropic's even behind an OpenAI-compatible server, "mai-transcribe-2.5" is
/// Microsoft's. The name (after the last "/") is read first, word by word, then the maker before the first "/"
/// ("google/my-model" is Google's). The same rules as Windows' `ModelLogo`; `testdata/logo-cases.json` holds the cases
/// both test suites check.
public enum ModelLogo {
    /// A rule: the mark, the words a name's word may start with, and the words it may be with only digits after.
    private struct Rule {
        let logo: String
        let starts: [String]
        var words: [String] = []
    }

    /// In order: the first rule a word of the name matches wins.
    private static let rules: [Rule] = [
        Rule(logo: "anthropic", starts: ["claude", "anthropic"]),
        Rule(logo: "openai", starts: ["gpt", "chatgpt", "whisper", "dall", "davinci", "openai"], words: ["o1", "o3", "o4"]),
        Rule(logo: "gemini", starts: ["gemini", "gemma"]),
        Rule(logo: "google", starts: ["palm", "chirp"]),
        Rule(logo: "microsoft", starts: ["microsoft"], words: ["mai", "phi"]),
        Rule(logo: "meta", starts: ["llama"]),
        Rule(logo: "mistral", starts: ["mistral", "mixtral", "voxtral", "codestral", "ministral", "pixtral", "magistral", "devstral"]),
        Rule(logo: "deepseek", starts: ["deepseek"]),
        Rule(logo: "qwen", starts: ["qwen", "qwq", "qvq", "tongyi"]),
        Rule(logo: "zhipu", starts: ["glm", "chatglm", "zhipu", "cogview"]),
        Rule(logo: "kimi", starts: ["kimi", "moonshot"]),
        Rule(logo: "doubao", starts: ["doubao"]),
        Rule(logo: "grok", starts: ["grok"]),
        Rule(logo: "nvidia", starts: ["nemotron", "parakeet", "canary", "nvidia"]),
        Rule(logo: "cohere", starts: ["command", "cohere"]),
        Rule(logo: "perplexity", starts: ["sonar", "perplexity", "pplx"]),
        Rule(logo: "minimax", starts: ["minimax", "abab"]),
        Rule(logo: "elevenlabs", starts: ["scribe", "eleven"]),
        Rule(logo: "assemblyai", starts: ["assemblyai"]),
    ]

    /// A model ID's maker (OpenRouter's "maker/model"), when its name says nothing.
    private static let makers: [String: String] = [
        "openai": "openai", "anthropic": "anthropic", "google": "google", "microsoft": "microsoft",
        "meta": "meta", "meta-llama": "meta", "mistralai": "mistral", "mistral": "mistral",
        "deepseek": "deepseek", "deepseek-ai": "deepseek", "qwen": "qwen", "alibaba": "qwen",
        "z-ai": "zhipu", "zhipuai": "zhipu", "thudm": "zhipu", "moonshotai": "kimi", "x-ai": "xai",
        "xai": "xai", "nvidia": "nvidia", "cohere": "cohere", "perplexity": "perplexity",
        "minimax": "minimax", "bytedance": "doubao", "bytedance-seed": "doubao", "elevenlabs": "elevenlabs",
        "assemblyai": "assemblyai", "huggingface": "huggingface", "openrouter": "openrouter",
    ]

    /// The marks of one colour (4.7: all of them): drawn in the text colour (a template on macOS, a light and a dark file on Windows).
    public static let monochrome: Set<String> = [
        "anthropic", "assemblyai", "bailian", "cohere", "deepseek", "doubao", "elevenlabs", "gemini", "github", "google",
        "grok", "groq", "huggingface", "kimi", "lmstudio", "meta", "microsoft", "minimax", "mistral", "moonshot",
        "nvidia", "ollama", "openai", "openrouter", "perplexity", "qwen", "siliconflow", "volcengine", "xai", "zhipu",
    ]

    /// The mark for a model, by its name and then its maker; nil when neither names one.
    public static func forModel(_ model: String?) -> String? {
        let id = (model ?? "").trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard !id.isEmpty else { return nil }
        let name = id.lastIndex(of: "/").map { String(id[id.index(after: $0)...]) } ?? id
        if let byName = match(name) { return byName }
        guard let first = id.firstIndex(of: "/"), first != id.startIndex else { return nil }
        return makers[String(id[..<first])]
    }

    /// A provider's own mark; nil for one with none in the set (Deepgram) and for Custom.
    public static func forProvider(_ id: ProviderID) -> String? {
        switch id {
        case .openrouter: return "openrouter"
        case .openai: return "openai"
        case .groq: return "groq"
        case .siliconflow: return "siliconflow"
        case .deepseek: return "deepseek"
        case .gemini: return "gemini"
        case .anthropic: return "anthropic"
        case .mistral: return "mistral"
        case .xai: return "xai"
        case .dashscope: return "bailian"
        case .zhipu: return "zhipu"
        case .moonshot: return "moonshot"
        case .volcengine: return "volcengine"
        case .elevenlabs: return "elevenlabs"
        case .ollama: return "ollama"
        case .lmstudio: return "lmstudio"
        case .deepgram, .custom: return nil
        }
    }

    /// The first rule a word of `name` matches (words split at anything but a-z and 0-9).
    private static func match(_ name: String) -> String? {
        var words: [String] = []
        var current = ""
        for scalar in name.unicodeScalars {
            if ("a"..."z").contains(scalar) || ("0"..."9").contains(scalar) {
                current.unicodeScalars.append(scalar)
            } else if !current.isEmpty {
                words.append(current)
                current = ""
            }
        }
        if !current.isEmpty { words.append(current) }
        for rule in rules {
            for word in words {
                if rule.starts.contains(where: { word.hasPrefix($0) }) { return rule.logo }
                if rule.words.contains(where: { stem in
                    word.hasPrefix(stem) && word.dropFirst(stem.count).allSatisfy { $0.isASCII && $0.isNumber }
                }) { return rule.logo }
            }
        }
        return nil
    }
}
