import Foundation

/// Localisation without bundles: every user-facing string is written inline with its Chinese and English text,
/// as `L("有新版本 \(version)", "Version \(version) is available")`. The other languages come from
/// i18n/strings.json (embedded at build time), keyed by the English text with its interpolations numbered in
/// order ("Version {0} is available"). A string with no translation shows in English. Switching language takes
/// effect immediately. `python3 i18n/check.py` lists strings that still need translating.
public enum AppLanguage: String, CaseIterable, Identifiable, Sendable {
    case system, zh, en, ja, ko, es, pt, fr, de, ru

    public var id: String { rawValue }

    public static let defaultsKey = "appLanguage"

    /// The languages the UI can be shown in, in menu order.
    public static var supported: [AppLanguage] { allCases.filter { $0 != .system } }

    /// The language's name in itself, for language menus ("" for `.system`, which needs a localised label).
    public var nativeName: String {
        switch self {
        case .system: return ""
        case .en: return "English"
        case .zh: return "简体中文"
        case .ja: return "日本語"
        case .ko: return "한국어"
        case .es: return "Español"
        case .pt: return "Português"
        case .fr: return "Français"
        case .de: return "Deutsch"
        case .ru: return "Русский"
        }
    }

    /// The locale used to format dates in this language.
    public var locale: Locale {
        switch self {
        case .system: return .current
        case .zh: return Locale(identifier: "zh_Hans")
        case .pt: return Locale(identifier: "pt_BR")
        default: return Locale(identifier: rawValue)
        }
    }

    public static var current: AppLanguage {
        AppLanguage(rawValue: UserDefaults.standard.string(forKey: defaultsKey) ?? "") ?? .system
    }

    /// The language actually used for display: the chosen one, or the first system language the app supports.
    public static var resolved: AppLanguage {
        let chosen = current
        return chosen != .system ? chosen : SystemLanguage.shared.value
    }

    /// The supported language for a language identifier such as "pt-BR" or "zh-Hant-TW", if any.
    public static func matching(_ identifier: String) -> AppLanguage? {
        let code = identifier.prefix { $0 != "-" && $0 != "_" }.lowercased()
        return code == AppLanguage.system.rawValue ? nil : AppLanguage(rawValue: code)
    }
}

/// The first system language the app supports, read once and again only when macOS says the user's languages or region
/// changed. Every `L(…)` call asks for it while the UI language follows the system, and a page draws a hundred of them:
/// `Locale.preferredLanguages` reads the preferences and canonicalises each language on every call.
final class SystemLanguage: @unchecked Sendable {
    static let shared = SystemLanguage()

    private let lock = NSLock()
    private var cached: AppLanguage?

    private init() {
        NotificationCenter.default.addObserver(forName: NSLocale.currentLocaleDidChangeNotification, object: nil,
                                               queue: nil) { [weak self] _ in self?.reset() }
    }

    var value: AppLanguage {
        lock.lock()
        defer { lock.unlock() }
        if let cached { return cached }
        let language = Locale.preferredLanguages.lazy.compactMap(AppLanguage.matching).first ?? .en
        cached = language
        return language
    }

    private func reset() {
        lock.lock()
        cached = nil
        lock.unlock()
    }
}

/// One side of an `L(…)` call: the finished text, plus the template ("Version {0} is available") and the
/// interpolated values that a translation is filled in with.
public struct LocalizedText: ExpressibleByStringInterpolation, Sendable {
    public let text: String
    let key: String
    let arguments: [String]

    public init(stringLiteral value: String) {
        text = value
        key = value
        arguments = []
    }

    public init(stringInterpolation: StringInterpolation) {
        text = stringInterpolation.text
        key = stringInterpolation.key
        arguments = stringInterpolation.arguments
    }

    public struct StringInterpolation: StringInterpolationProtocol {
        var text = "", key = "", arguments: [String] = []

        public init(literalCapacity: Int, interpolationCount: Int) {
            text.reserveCapacity(literalCapacity)
        }

        public mutating func appendLiteral(_ literal: String) {
            text += literal
            key += literal
        }

        public mutating func appendInterpolation<T>(_ value: T) {
            let string = String(describing: value)
            text += string
            key += "{\(arguments.count)}"
            arguments.append(string)
        }
    }
}

public func L(_ zh: LocalizedText, _ en: LocalizedText) -> String {
    localized(zh, en, in: AppLanguage.speaking ?? AppLanguage.resolved)
}

extension AppLanguage {
    /// The language `L` uses inside `inLanguage`, instead of the UI's.
    @TaskLocal static var speaking: AppLanguage?
}

/// `body`'s `L(…)` calls in `language` rather than the UI's: for a size that must fit the text in every UI language
/// (WO-113: the settings sidebar is as wide as its longest page name in any of them).
public func inLanguage<T>(_ language: AppLanguage, _ body: () throws -> T) rethrows -> T {
    try AppLanguage.$speaking.withValue(language, operation: body)
}

func localized(_ zh: LocalizedText, _ en: LocalizedText, in language: AppLanguage) -> String {
    switch language {
    case .zh: return zh.text
    case .en, .system: return en.text
    default:
        guard let template = Translations.table[en.key]?[language.rawValue] else { return en.text }
        let filled = Translations.fill(template, with: en.arguments)
        return language == .fr ? Translations.joiningFigures(filled) : filled
    }
}

enum Translations {
    /// English template → language code → translation, from i18n/strings.json (`json`, in TranslationsJSON.swift).
    static let table: [String: [String: String]] =
        (try? JSONDecoder().decode([String: [String: String]].self, from: Data(json.utf8))) ?? [:]

    /// French sets a space between a number and its "%" or currency sign ("80 %", "8 €"): there it's a no-break space,
    /// so a line never ends on the number and starts on the sign (WO-113: "soit 80 / % de votre plafond" in the capsule).
    /// The translations keep their plain spaces; this joins them when the text is filled.
    static func joiningFigures(_ text: String) -> String {
        guard text.contains(" ") else { return text }
        let characters = Array(text)
        var result = ""
        for (index, character) in characters.enumerated() {
            if character == " ", index > 0, index + 1 < characters.count, characters[index - 1].isNumber,
               "%‰€$£¥".contains(characters[index + 1]) {
                result.append("\u{00A0}")
            } else {
                result.append(character)
            }
        }
        return result
    }

    /// Replaces each {n} in the template with the n-th argument.
    static func fill(_ template: String, with arguments: [String]) -> String {
        var result = ""
        var rest = template[...]
        while let open = rest.firstIndex(of: "{") {
            result += rest[..<open]
            let afterOpen = rest.index(after: open)
            if let close = rest[afterOpen...].firstIndex(of: "}"), let index = Int(rest[afterOpen..<close]),
               arguments.indices.contains(index) {
                result += arguments[index]
                rest = rest[rest.index(after: close)...]
            } else {
                result += "{"
                rest = rest[afterOpen...]
            }
        }
        return result + rest
    }
}
