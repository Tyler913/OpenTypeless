import Foundation

/// Models their maker shuts down: what OpenRouter's model list says about when (`expiration_date`), and how a provider
/// that no longer has one answers. The cases are in testdata/model-retirement-cases.json, read by both test suites.
public enum ModelRetirement {
    /// A model in use is named this many days before it goes: time to choose another, and to measure a new default.
    public static let noticeDays = 60

    /// A model in use that goes soon, or is past its day.
    public struct Notice: Equatable, Sendable {
        public let model: String
        /// "2027-05-07"
        public let day: String

        public init(model: String, day: String) {
            self.model = model
            self.day = day
        }

        /// How the log and the diagnostics name it.
        public var text: String { model + " (" + day + ")" }
    }

    /// The day each model goes, from a `/models` response: only those that have one. The list gives a day ("2027-05-07"); a
    /// time after it is left out.
    public static func expirations(_ data: Data) -> [String: String] {
        guard let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let list = object["data"] as? [[String: Any]] else { return [:] }
        var days: [String: String] = [:]
        for model in list {
            guard let id = model["id"] as? String, let date = model["expiration_date"] as? String,
                  let day = CalendarDay(key: String(date.prefix(10))) else { continue }
            days[id] = day.key
        }
        return days
    }

    /// Which of the OpenRouter models in `models` go within `noticeDays` of `today` ("2027-03-08"), each once, in order.
    public static func notices(_ models: [String], expirations: [String: String], today: String) -> [Notice] {
        guard let now = CalendarDay(key: today) else { return [] }
        var seen: Set<String> = []
        return models.compactMap { name in
            let model = name.trimmingCharacters(in: .whitespaces)
            guard let date = expirations[model], let day = CalendarDay(key: date), day <= now.adding(days: noticeDays),
                  seen.insert(model).inserted else { return nil }
            return Notice(model: model, day: day.key)
        }
    }

    /// Whether a refusal says the provider has no such model (any more, or under that name). Providers say it as a 404 or
    /// a 400. A 404 may be about something else: a wrong address ("404 page not found"), or a model that's there but not for
    /// this account's settings or this request ("No endpoints found matching your data policy"); it keeps its own words.
    public static func isMissing(status: Int, message: String) -> Bool {
        let text = message.lowercased()
        switch status {
        case 404:
            if ["data policy", "guardrail", "allowed providers", "no models loaded"].contains(where: text.contains) { return false }
            return text.contains("model") || text.contains("模型") || text.contains("no endpoints found for ")
        case 400:
            return text.range(of: missing, options: .regularExpression) != nil
        default:
            return false
        }
    }

    /// A 400 is usually about something else in the request, so it has to say it of the model, within one sentence (a full
    /// stop inside a name, "gemini-3.1", doesn't end one).
    private static let missing =
        #"\bnot a valid model\b|\binvalid model(?: id| name)?\s*(?:$|[:,.'"`(=])|\b(?:no such|unknown) model\b(?!/)|"#
        + #"\bmodel_(?:not_found|decommissioned)\b|"#
        + #"\bmodel\b(?:[^.\n]|\.(?!\s|$)){0,160}?\b(?:not found|not exist|no longer (?:available|supported|exists)|"#
        + #"been (?:decommissioned|deprecated|retired|removed|discontinued|shut down))\b|"#
        + #"模型[^。\n]{0,160}?(?:不存在|已下线)"#
}
