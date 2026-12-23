import Foundation

/// What a model picker lists (WO-189): the models used lately over the others, those a search finds, and how a row names and
/// prices one. The same as Windows' `ModelChoices`; both test suites read `testdata/model-choice-cases.json`.
public enum ModelChoices {
    /// Used lately's most.
    public static let recentLimit = 3
    /// How many of the newest dictations are looked at for it, so a long history costs a picker nothing.
    public static let recordsRead = 500

    /// The picker's two lists, by ID.
    public struct Sections: Equatable, Sendable {
        public let recent: [String]
        public let others: [String]
        public var count: Int { recent.count + others.count }
    }

    /// The last `recentLimit` of the provider's models in `used`, the models dictations used, newest first: each once.
    public static func recent<Used: Sequence>(_ used: Used, models: [APIClient.ModelInfo]) -> [String]
    where Used.Element == String? {
        guard !models.isEmpty else { return [] }
        let listed = Set(models.map(\.id))
        var recent: [String] = []
        for case let model? in used where listed.contains(model) && !recent.contains(model) {
            recent.append(model)
            if recent.count == recentLimit { break }
        }
        return recent
    }

    /// `models` as the picker lists them: `recent` first, then the others in their order, and of both those whose name or ID
    /// has every word of `query` ("": all).
    public static func sections(_ models: [APIClient.ModelInfo], recent: [String], query: String) -> Sections {
        let found = ListFilter.filter(models, query: query) { $0.name + " " + $0.id }.map(\.id)
        guard !recent.isEmpty else { return Sections(recent: [], others: found) }
        let kept = Set(found)
        return Sections(recent: recent.filter { kept.contains($0) }, others: found.filter { !recent.contains($0) })
    }

    /// The model that Return takes, with `typed` in the field: the current one untouched, a whole ID the provider lists, the
    /// one model whose short name it is, else the first one the search shows; `typed` as it is only when nothing matches.
    public static func entered(_ typed: String, current: String, models: [APIClient.ModelInfo], recent: [String]) -> String {
        guard typed != current, !typed.isEmpty, !models.contains(where: { $0.id == typed }) else { return typed }
        let named = models.filter { shortName($0.id).lowercased() == typed.lowercased() }
        if named.count == 1 { return named[0].id }
        let shown = sections(models, recent: recent, query: typed)
        return shown.recent.first ?? shown.others.first ?? typed
    }

    /// A model's short name: its ID's last part ("gemini-3.1-flash-lite" for "google/gemini-3.1-flash-lite").
    public static func shortName(_ id: String) -> String {
        id.split(separator: "/").last.map(String.init) ?? id
    }

    /// The short names that more than one of `models` has ("DeepSeek-V3" of "deepseek-ai/…" and "Pro/deepseek-ai/…"): their
    /// rows say the whole ID.
    public static func sharedNames(_ models: [APIClient.ModelInfo]) -> Set<String> {
        var seen: Set<String> = []
        var shared: Set<String> = []
        for model in models {
            let name = shortName(model.id)
            if !seen.insert(name).inserted { shared.insert(name) }
        }
        return shared
    }

    /// The name a model's row shows: its short name, or its whole ID when that name is one of `shared`.
    public static func rowName(_ id: String, shared: Set<String>) -> String {
        let name = shortName(id)
        return shared.contains(name) ? id : name
    }

    /// "$0.25 · $1.50": a row's price, in and out per million tokens; nil when either isn't known.
    public static func price(_ price: ModelPrice?) -> String? {
        guard let input = price?.inputPerMillion, let output = price?.outputPerMillion else { return nil }
        return "\(UsageFormat.rate(input)) · \(UsageFormat.rate(output))"
    }

    /// The same said in full, as under AI providers' clean-up model: "In $0.25 · Out $1.50 / 1M tokens".
    public static func priceLine(_ price: ModelPrice?) -> String? {
        guard let input = price?.inputPerMillion, let output = price?.outputPerMillion else { return nil }
        let inText = UsageFormat.rate(input)
        let outText = UsageFormat.rate(output)
        return L("输入 \(inText) · 输出 \(outText) / 百万 token", "In \(inText) · Out \(outText) / 1M tokens")
    }
}
