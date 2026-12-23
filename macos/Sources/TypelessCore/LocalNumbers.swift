import Foundation

/// Numbers, money and sizes written the way the app's language writes them (round 9, WO-39): "176,789" in English,
/// "176 789" in French, "176.789" in German; "1.5×" and "1,5×"; "$0.23", "0,23 $US", "0,23 $"; "90 KB", "90 Ko". The
/// separators and the currency's place are written out here per language, not taken from the system's locale data, so
/// the macOS and Windows apps write the same characters (`testdata/number-format-cases.json`, read by both apps' tests).
/// Amounts are US dollars, as the providers bill them.
public struct LocalNumbers: Sendable {
    public let language: AppLanguage

    public init(_ language: AppLanguage) {
        self.language = language
    }

    /// The UI language's.
    public static var current: LocalNumbers { LocalNumbers(AppLanguage.resolved) }

    // MARK: Separators

    /// Between groups of three digits: "," (English, Chinese, Japanese, Korean), "." (German, Spanish, Portuguese), a
    /// narrow no-break space (French) or a no-break space (Russian).
    public var groupSeparator: String {
        switch language {
        case .de, .es, .pt: return "."
        case .fr: return "\u{202F}"
        case .ru: return "\u{00A0}"
        default: return ","
        }
    }

    /// Before the fraction: "." or ",".
    public var decimalSeparator: String {
        switch language {
        case .de, .es, .pt, .fr, .ru: return ","
        default: return "."
        }
    }

    /// Spanish leaves a four-digit number ungrouped ("1234", but "12.345").
    private var minimumGroupingDigits: Int { language == .es ? 2 : 1 }

    // MARK: Numbers

    /// A number written with "," between groups and "." before the fraction ("-1,234.50", "1234.5"), in this language's
    /// separators: the groups are made again from the digits, whatever grouping the text had.
    public func number(_ invariant: String) -> String {
        var text = invariant.replacingOccurrences(of: ",", with: "")
        var sign = ""
        if text.hasPrefix("-") {
            sign = "-"
            text.removeFirst()
        }
        let integer = String(text.prefix { $0 != "." })
        let fraction = text.dropFirst(integer.count).dropFirst()
        var grouped = ""
        let groups = integer.count > 3 && integer.count >= 3 + minimumGroupingDigits
        for (i, digit) in integer.enumerated() {
            if groups, i > 0, (integer.count - i) % 3 == 0 { grouped += groupSeparator }
            grouped.append(digit)
        }
        return sign + grouped + (fraction.isEmpty ? "" : decimalSeparator + fraction)
    }

    /// "12,345".
    public func count(_ value: Int) -> String { number(String(value)) }

    /// Fixed-point with `digits` decimals, rounded half away from zero (as on Windows: 4.125 gives 4.13), then trailing
    /// zeros dropped down to `minimumDigits` when given; grouped unless `grouping` is false.
    public func decimal(_ value: Double, digits: Int, minimumDigits: Int? = nil, grouping: Bool = true) -> String {
        let text = Self.fixed(value, digits: digits, minimumDigits: minimumDigits)
        guard grouping else { return text.replacingOccurrences(of: ".", with: decimalSeparator) }
        return number(text)
    }

    /// One decimal and "×": "1.5×", "1,5×".
    public func ratio(_ value: Double) -> String { decimal(value, digits: 1) + "×" }

    /// The invariant fixed-point text ("1234.50"): the nudge keeps a half stored just under it (0.175 as 0.17499…) from
    /// rounding down.
    static func fixed(_ value: Double, digits: Int, minimumDigits: Int? = nil) -> String {
        let scale = pow(10, Double(digits))
        let rounded = (abs(value) * scale + 1e-7).rounded(.toNearestOrAwayFromZero) / scale * (value < 0 ? -1 : 1)
        var text = String(format: "%.\(digits)f", rounded)
        if let minimumDigits, let dot = text.firstIndex(of: ".") {
            while text.last == "0", text.distance(from: dot, to: text.endIndex) - 1 > minimumDigits { text.removeLast() }
            if text.last == "." { text.removeLast() }
        }
        return text
    }

    // MARK: Money

    /// A number already in this language's separators with the dollar sign where this language puts it: "$1.20",
    /// "1,20 $US" (French), "1,20 $" (German, Russian), "1,20 US$" (Spanish), "US$ 1,20" (Portuguese).
    public func currency(_ localNumber: String) -> String {
        switch language {
        case .fr: return localNumber + "\u{00A0}$US"
        case .de, .ru: return localNumber + "\u{00A0}$"
        case .es: return localNumber + "\u{00A0}US$"
        case .pt: return "US$\u{00A0}" + localNumber
        default: return "$" + localNumber
        }
    }

    /// One dictation's cost: "$0", "< $0.0001", "$0.0042", "$0.034", "$1.20", "$1,234.50": enough digits to see small
    /// amounts.
    public func money(_ usd: Double) -> String {
        if usd <= 0 { return currency("0") }
        if usd < 0.0001 { return "< " + currency(number("0.0001")) }
        let digits = usd < 0.01 ? 4 : usd < 1 ? 3 : 2
        return currency(decimal(usd, digits: digits))
    }

    /// An amount summed over many dictations, in cents: "$0", "<$0.01", "$0.18", "$1,234.50".
    public func spend(_ usd: Double) -> String {
        if !(usd > 0) { return currency("0") }
        if usd < 0.005 { return "<" + currency(number("0.01")) }
        let cents = Int64((usd * 100 + 1e-7).rounded(.toNearestOrAwayFromZero))
        let fraction = cents % 100
        return currency(number(String(cents / 100) + "." + (fraction < 10 ? "0" : "") + String(fraction)))
    }

    /// A price per million tokens or per minute: "$1.50", "$15.00", "$0.006". Two decimals from ten cents up (WO-204), so
    /// prices beside each other line up; under a dollar the digits a price has past them stay ("$0.825").
    public func rate(_ usd: Double) -> String {
        // From where six decimals round to ten cents.
        let minimum = usd >= 0.0999995 ? 2 : 0
        return currency(usd >= 1 ? decimal(usd, digits: 2) : decimal(usd, digits: 6, minimumDigits: minimum, grouping: false))
    }

    // MARK: Sizes

    /// The units of a size, a thousand apart: "B, KB, MB…", French "o, Ko, Mo…", Russian "Б, КБ, МБ…".
    private var byteUnits: [String] {
        switch language {
        case .fr: return ["o", "Ko", "Mo", "Go", "To"]
        case .ru: return ["Б", "КБ", "МБ", "ГБ", "ТБ"]
        default: return ["B", "KB", "MB", "GB", "TB"]
        }
    }

    /// A size on disk in thousands, as Finder and File Explorer count: "512 B", "90 KB", "1.2 MB" (one decimal under 10),
    /// "90 Ko".
    public func bytes(_ count: Int64) -> String {
        let units = byteUnits
        if count < 1000 { return self.count(Int(max(0, count))) + " " + units[0] }
        var value = Double(count)
        var unit = 0
        repeat {
            value /= 1000
            unit += 1
        } while value >= 1000 && unit < units.count - 1
        let digits = value < 10 ? 1 : 0
        return decimal(value, digits: digits, minimumDigits: 0) + " " + units[unit]
    }
}
