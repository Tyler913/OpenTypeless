import Foundation
#if canImport(FoundationNetworking)
import FoundationNetworking
#endif

/// What one request used, as the server reported it. Every field is optional: OpenRouter reports tokens, audio
/// seconds and the billed cost; OpenAI-compatible servers report tokens at most. `estimated` marks usage filled in
/// from the text because the server reported nothing.
public struct RequestUsage: Sendable, Equatable, Codable {
    public var inputTokens: Int?
    public var outputTokens: Int?
    public var audioSeconds: Double?
    public var cost: Double?
    public var estimated: Bool

    public init(inputTokens: Int? = nil, outputTokens: Int? = nil, audioSeconds: Double? = nil, cost: Double? = nil,
                estimated: Bool = false) {
        self.inputTokens = inputTokens
        self.outputTokens = outputTokens
        self.audioSeconds = audioSeconds
        self.cost = cost
        self.estimated = estimated
    }

    /// Reads a `usage` object: chat completions (`prompt_tokens` / `completion_tokens`) and transcriptions
    /// (`input_tokens` / `output_tokens` / `seconds`), with OpenRouter's `cost` in USD.
    public static func parse(_ object: Any?) -> RequestUsage? {
        guard let usage = object as? [String: Any] else { return nil }
        func tokens(_ key: String, _ alternative: String) -> Int? {
            (number(usage[key]) ?? number(usage[alternative])).map { Int($0.rounded()) }
        }
        let parsed = RequestUsage(inputTokens: tokens("prompt_tokens", "input_tokens"),
                                  outputTokens: tokens("completion_tokens", "output_tokens"),
                                  audioSeconds: number(usage["seconds"]), cost: number(usage["cost"]))
        return parsed.inputTokens == nil && parsed.outputTokens == nil && parsed.audioSeconds == nil && parsed.cost == nil
            ? nil : parsed
    }

    /// A finite, non-negative number (JSON number or numeric string), or nil.
    static func number(_ value: Any?) -> Double? {
        let number: Double
        if let value = value as? NSNumber {
            number = value.doubleValue
        } else if let string = value as? String, let parsed = Double(string) {
            number = parsed
        } else {
            return nil
        }
        return number.isFinite && number >= 0 ? number : nil
    }

    /// Adds the audio length when the server didn't report it.
    public func withAudioSeconds(_ seconds: Double) -> RequestUsage {
        var copy = self
        if copy.audioSeconds == nil { copy.audioSeconds = seconds }
        return copy
    }
}

/// Rough token counts for servers that report no usage: one per CJK character, one per four other characters.
public enum TokenEstimate {
    public static func count(_ text: String) -> Int {
        var cjk = 0
        var other = 0
        for scalar in text.unicodeScalars {
            if WordCount.isCJKWordCharacter(scalar.value) { cjk += 1 } else { other += 1 }
        }
        return cjk + (other + 3) / 4
    }
}

/// A model's price in USD: per million input and output tokens, and per minute of audio for speech-to-text.
/// Entered by the user for providers other than OpenRouter.
public struct ModelPrice: Sendable, Equatable, Codable {
    public var inputPerMillion: Double?
    public var outputPerMillion: Double?
    public var perMinute: Double?

    enum CodingKeys: String, CodingKey {
        case inputPerMillion = "input", outputPerMillion = "output", perMinute = "minute"
    }

    public init(inputPerMillion: Double? = nil, outputPerMillion: Double? = nil, perMinute: Double? = nil) {
        self.inputPerMillion = inputPerMillion
        self.outputPerMillion = outputPerMillion
        self.perMinute = perMinute
    }

    public var hasTokenPrices: Bool { inputPerMillion != nil || outputPerMillion != nil }
    public var isEmpty: Bool { !hasTokenPrices && perMinute == nil }

    /// The key a user-entered price is stored under: the provider and the model ID.
    public static func key(_ provider: ProviderID, _ model: String) -> String {
        provider.rawValue + "|" + model.trimmingCharacters(in: .whitespaces)
    }

    /// From a JSON object (`input`, `output`, `minute`); nil when it holds no price.
    public init?(json: Any?) {
        guard let json = json as? [String: Any] else { return nil }
        self.init(inputPerMillion: RequestUsage.number(json["input"]), outputPerMillion: RequestUsage.number(json["output"]),
                  perMinute: RequestUsage.number(json["minute"]))
        if isEmpty { return nil }
    }
}

/// Works out what a request cost, from the cost the server reported or from a price.
public enum CostEstimator {
    /// A clean-up request. With `preferReported` (OpenRouter, which bills exactly what it reports) the reported cost
    /// wins; otherwise a user-entered price wins over whatever the server says. Nil when there's nothing to go on.
    public static func chat(_ usage: RequestUsage, price: ModelPrice?, preferReported: Bool) -> Double? {
        if preferReported, let reported = usage.cost { return reported }
        if let price, price.hasTokenPrices, usage.inputTokens != nil || usage.outputTokens != nil {
            return fromTokens(usage, price)
        }
        return usage.cost
    }

    /// A speech-to-text request: priced per minute of audio, or per token when the server counts tokens.
    public static func transcription(_ usage: RequestUsage, price: ModelPrice?, preferReported: Bool) -> Double? {
        if preferReported, let reported = usage.cost { return reported }
        if let perMinute = price?.perMinute, let seconds = usage.audioSeconds { return seconds / 60 * perMinute }
        if let price, price.hasTokenPrices, !usage.estimated, usage.inputTokens != nil || usage.outputTokens != nil {
            return fromTokens(usage, price)
        }
        return usage.cost
    }

    /// All the speech-to-text requests of one dictation: their total cost, and how many had no price.
    public static func transcriptions(_ usages: [RequestUsage], price: ModelPrice?, preferReported: Bool) -> (cost: Double, unpriced: Int) {
        var total = 0.0
        var unpriced = 0
        for usage in usages {
            if let cost = transcription(usage, price: price, preferReported: preferReported) { total += cost } else { unpriced += 1 }
        }
        return (total, unpriced)
    }

    private static func fromTokens(_ usage: RequestUsage, _ price: ModelPrice) -> Double {
        let input = Double(usage.inputTokens ?? 0) * (price.inputPerMillion ?? 0)
        let output = Double(usage.outputTokens ?? 0) * (price.outputPerMillion ?? 0)
        return (input + output) / 1_000_000
    }
}

/// OpenRouter's current prices for every model, from its public `/models` list (no key needed). Prices change, so
/// the app refreshes the list regularly and caches the last one on disk. OpenRouter's reported cost per request is
/// what's counted; these prices are shown next to the models and fill in when a response carries no cost.
public struct PriceCatalog: Sendable, Equatable, Codable {
    public var fetchedAt: Date
    public var models: [String: ModelPrice]

    public init(fetchedAt: Date, models: [String: ModelPrice]) {
        self.fetchedAt = fetchedAt
        self.models = models
    }

    public static let empty = PriceCatalog(fetchedAt: .distantPast, models: [:])

    public var isEmpty: Bool { models.isEmpty }

    public func price(_ model: String) -> ModelPrice? { models[model.trimmingCharacters(in: .whitespaces)] }

    public func isOlder(than age: TimeInterval, now: Date = Date()) -> Bool { now.timeIntervalSince(fetchedAt) >= age }

    /// Reads a `/models` response. `pricing.prompt` and `pricing.completion` are USD per token, stored here per
    /// million; negative values mean "varies" (routers) and are skipped.
    public static func parseModels(_ data: Data) -> [String: ModelPrice] {
        guard let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let list = object["data"] as? [[String: Any]] else { return [:] }
        var models: [String: ModelPrice] = [:]
        for model in list {
            guard let id = model["id"] as? String, let pricing = model["pricing"] as? [String: Any] else { continue }
            let input = RequestUsage.number(pricing["prompt"])
            let output = RequestUsage.number(pricing["completion"])
            guard input != nil || output != nil else { continue }
            models[id] = ModelPrice(inputPerMillion: input.map { $0 * 1_000_000 }, outputPerMillion: output.map { $0 * 1_000_000 })
        }
        return models
    }

    /// Downloads the chat and speech-to-text model lists (OpenRouter lists them separately).
    public static func fetch(baseURL: URL? = nil, session: URLSession? = nil) async throws -> PriceCatalog {
        let session = session ?? APIClient.sharedSession
        let root = (baseURL ?? URL(string: ProviderID.openrouter.defaultBaseURL)!).absoluteString
            .trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        var models: [String: ModelPrice] = [:]
        for path in ["/models", "/models?output_modalities=transcription"] {
            var request = URLRequest(url: URL(string: root + path)!)
            request.timeoutInterval = 30
            let (data, response) = try await session.data(for: request)
            let status = (response as? HTTPURLResponse)?.statusCode ?? 0
            guard (200..<300).contains(status) else {
                throw APIError.http(status: status, message: APIClient.errorMessage(from: data))
            }
            models.merge(parseModels(data)) { _, new in new }
        }
        guard !models.isEmpty else { throw APIError.badResponse("models list") }
        return PriceCatalog(fetchedAt: Date(), models: models)
    }

    public func jsonData() -> Data? {
        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601
        encoder.outputFormatting = [.sortedKeys]
        return try? encoder.encode(self)
    }

    public init?(jsonData: Data) {
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        guard let decoded = try? decoder.decode(PriceCatalog.self, from: jsonData) else { return nil }
        self = decoded
    }
}

/// How the Home page writes money, durations and counts.
public enum UsageFormat {
    /// Fixed-point with `digits` decimals, then trailing zeros dropped down to `minimumDigits`; "," groups thousands.
    private static func format(_ value: Double, digits: Int, minimumDigits: Int? = nil, grouping: Bool = true) -> String {
        // Rounded half away from zero, as the Windows app does ("%.2f" alone rounds 4.125 to 4.12, Windows to 4.13); the
        // nudge keeps a half stored just under it (0.175 as 0.17499…) from rounding down.
        let scale = pow(10, Double(digits))
        let rounded = (abs(value) * scale + 1e-7).rounded(.toNearestOrAwayFromZero) / scale * (value < 0 ? -1 : 1)
        var text = String(format: "%.\(digits)f", rounded)
        if let minimumDigits, let dot = text.firstIndex(of: ".") {
            while text.last == "0", text.distance(from: dot, to: text.endIndex) - 1 > minimumDigits { text.removeLast() }
            if text.last == "." { text.removeLast() }
        }
        guard grouping else { return text }
        let integer = text.prefix { $0 != "." }
        let fraction = text.dropFirst(integer.count)
        var grouped = ""
        for (i, digit) in integer.enumerated() {
            if i > 0, (integer.count - i) % 3 == 0 { grouped.append(",") }
            grouped.append(digit)
        }
        return grouped + fraction
    }

    /// "$0", "< $0.0001", "$0.0042", "$0.034", "$1.20", "$1,234.50": enough digits to see small amounts.
    public static func money(_ usd: Double) -> String {
        if usd <= 0 { return "$0" }
        if usd < 0.0001 { return "< $0.0001" }
        let digits = usd < 0.01 ? 4 : usd < 1 ? 3 : 2
        return "$" + format(usd, digits: digits)
    }

    /// An amount summed over many dictations (Home's spend, the month in the menu-bar panel, a limit's caption), in
    /// cents: "$0", "<$0.01", "$0.18", "$1,234.50". `money` keeps the precision of a single dictation's cost.
    public static func spend(_ usd: Double) -> String {
        if !(usd > 0) { return "$0" }
        if usd < 0.005 { return "<$0.01" }
        // Rounded half away from zero; the nudge keeps 0.175 (stored as 0.17499…) from rounding down.
        let cents = Int64((usd * 100 + 1e-7).rounded(.toNearestOrAwayFromZero))
        let fraction = cents % 100
        return "$" + format(Double(cents / 100), digits: 0) + "." + (fraction < 10 ? "0" : "") + String(fraction)
    }

    /// A price per million tokens or per minute: "$0.75", "$0.006", "$15" (no rounding up to cents).
    public static func rate(_ usd: Double) -> String {
        "$" + (usd >= 1 ? format(usd, digits: 2, minimumDigits: 0) : format(usd, digits: 6, minimumDigits: 0, grouping: false))
    }

    /// "45 s", "12 min", "3 h 12 min", "26 h" (Chinese: "45 秒", "12 分钟", "3 小时 12 分钟").
    public static func duration(_ seconds: Double) -> String {
        let total = Int(max(0, seconds).rounded())
        if total < 60 { return L("\(total) 秒", "\(total) s") }
        let minutes = total / 60
        if minutes < 60 { return L("\(minutes) 分钟", "\(minutes) min") }
        let hours = minutes / 60
        let rest = minutes % 60
        if hours >= 24 || rest == 0 { return L("\(hours) 小时", "\(hours) h") }
        return L("\(hours) 小时 \(rest) 分钟", "\(hours) h \(rest) min")
    }

    /// "12,345"
    public static func count(_ value: Int) -> String { format(Double(value), digits: 0) }

    /// Today in one line, for the menu-bar panel: "1,240 words · 9 min saved", only the words while speaking hasn't saved
    /// a second yet, and nil before the day's first dictation.
    public static func today(_ totals: UsageTotals, wordsPerMinute: Double) -> String? {
        guard totals.words > 0 else { return nil }
        let words = count(totals.words)
        let saved = totals.savedSeconds(wordsPerMinute: wordsPerMinute)
        guard saved >= 1 else { return L("\(words) 字", "\(words) words") }
        let time = duration(saved)
        return L("\(words) 字 · 节省 \(time)", "\(words) words · \(time) saved")
    }
}
