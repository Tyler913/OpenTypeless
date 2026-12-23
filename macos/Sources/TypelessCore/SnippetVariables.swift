import Foundation

/// WO-94: the variables a snippet's expansion can hold, put in when it goes in (like TextExpander's and Raycast's):
/// - `{date}`: the date, as the app's language writes a medium date ("Dec 20, 2026", "20.12.2026", "2026年12月20日");
/// - `{time}`: the time, short ("3:07 PM", "15:07");
/// - `{weekday}`: the day of the week, in full ("Sunday", "Sonntag", "星期日");
/// - `{date:FORMAT}`: the date and time in a pattern of `yyyy` (year), `MM` (month), `dd` (day), `HH` (hour, 00–23) and
///   `mm` (minute), anything else as written: `{date:yyyy-MM-dd}` is "2026-12-20";
/// - `{clipboard}`: the clipboard's text, cut to `maxClipboardLength` characters, as it is, braces and all (never read for
///   variables of its own);
/// - `{cursor}`: where the caret is left once the text is in, where the app it goes into allows that.
///
/// `{{` writes a literal `{`. A name in braces that isn't one of these (`{name}`, `{date:}`) stays as typed. Names are told
/// apart in any case (`{Date}` is `{date}`); a pattern's letters aren't (`MM` is the month, `mm` the minute).
///
/// The words and orders of the dates are this table's, not the system's, so both apps write the very same text: the
/// Windows twin (windows/src/TypelessCore/SnippetVariables.cs) is the same code, and both run
/// testdata/snippet-variable-cases.json. They follow CLDR's medium date and short time for each of the app's languages.
/// The expansion is read scalar by scalar, as Windows reads UTF-16 units: the braces are ASCII either way.
public enum SnippetVariables {
    public static let maxClipboardLength = 2000

    /// Stands for `{cursor}` while the snippets go into the text around them (a noncharacter, which no transcript or
    /// clipboard holds once `clean` has had it).
    static let marker = Unicode.Scalar(0xFDD0 as UInt32)!  // a literal "\u{FDD0}" is refused by Swift

    /// A wall-clock moment, in the time zone the text goes in: what the date variables write.
    public struct Moment: Equatable, Sendable {
        public var year: Int
        public var month: Int
        public var day: Int
        public var hour: Int
        public var minute: Int

        public init(year: Int, month: Int, day: Int, hour: Int, minute: Int) {
            self.year = year
            self.month = month
            self.day = day
            self.hour = hour
            self.minute = minute
        }

        /// `date` on the clock in `zone`, in the Gregorian calendar.
        public static func of(_ date: Date, in zone: TimeZone = .current) -> Moment {
            var calendar = Calendar(identifier: .gregorian)
            calendar.timeZone = zone
            let parts = calendar.dateComponents([.year, .month, .day, .hour, .minute], from: date)
            return Moment(year: parts.year ?? 2000, month: parts.month ?? 1, day: parts.day ?? 1,
                          hour: parts.hour ?? 0, minute: parts.minute ?? 0)
        }

        public static var now: Moment { of(Date()) }

        /// 0 = Sunday … 6 = Saturday, in the Gregorian calendar (Sakamoto's method).
        public var weekday: Int {
            let t = [0, 3, 2, 5, 0, 3, 5, 1, 4, 6, 2, 4]
            let y = month < 3 ? year - 1 : year
            return ((y + y / 4 - y / 100 + y / 400 + t[month - 1] + day) % 7 + 7) % 7
        }
    }

    /// What the variables write in one dictation: the moment, the app's language (`AppLanguage`'s raw value; any other is
    /// English), and the clipboard, read only when an expansion that goes in holds `{clipboard}`, and then once.
    public final class Context {
        public let now: Moment
        public let language: String
        private let readClipboard: () -> String?
        private var clipboardText: String?

        public init(now: Moment, language: String, clipboard: @escaping () -> String?) {
            self.now = now
            self.language = language
            self.readClipboard = clipboard
        }

        var clipboard: String {
            if let clipboardText { return clipboardText }
            let text = SnippetVariables.clean(readClipboard() ?? "")
            clipboardText = text
            return text
        }
    }

    /// `expansion` with its variables put in. `caretFromEnd`: how many characters of the text come after its first
    /// `{cursor}`, 0 without one; a later `{cursor}` is dropped.
    public static func expand(_ expansion: String, now: Moment, language: String,
                              clipboard: String?) -> (text: String, caretFromEnd: Int) {
        locate(resolve(expansion, Context(now: now, language: language, clipboard: { clipboard })))
    }

    /// What `expansion` would put in now, on one line, for the snippet editor's live line (WO-180): the variables put in as
    /// `expand` does, the line breaks as ↵, and `clipboardWord` where the clipboard would go. The clipboard itself is
    /// never read here: nothing passed in could.
    public static func preview(_ expansion: String, now: Moment, language: String, clipboardWord: String) -> String {
        expand(expansion, now: now, language: language, clipboard: clipboardWord).text
            .split(whereSeparator: \.isNewline)
            .map { $0.trimmingCharacters(in: .whitespaces) }
            .filter { !$0.isEmpty }
            .joined(separator: " ↵ ")
    }

    /// The expansion has a variable in it (so a preview shows tokens).
    public static func hasVariables(_ expansion: String) -> Bool {
        segments(expansion).contains { $0.isVariable }
    }

    /// The expansion as a preview shows it: its text, with `{{` as the `{` it writes, and each variable as typed, marked,
    /// for a token. Nothing is put in.
    public static func segments(_ expansion: String) -> [(text: String, isVariable: Bool)] {
        var segments: [(text: String, isVariable: Bool)] = []
        var literal = String.UnicodeScalarView()
        scan(expansion, literal: { literal.append($0) }, variable: { typed, _ in
            if !literal.isEmpty { segments.append((text: String(literal), isVariable: false)) }
            literal = String.UnicodeScalarView()
            segments.append((text: typed, isVariable: true))
        })
        if !literal.isEmpty { segments.append((text: String(literal), isVariable: false)) }
        return segments
    }

    /// How many characters a snippet's one-line preview shows, at most, before "…".
    public static let previewLimit = 60

    /// The pieces of a one-line preview (see `segments`) showing at most `limit` characters, then "…" (WO-97). A cut falls
    /// before a variable, never inside it: a token shows whole or not at all (only a first one longer than the limit
    /// shows whole, so a preview never starts with "…"). Spaces before the "…" go. The same as the Windows app's, with
    /// shared cases in `testdata/snippet-variable-cases.json` (`previewCuts`).
    public static func previewSegments(_ line: String, limit: Int = previewLimit) -> [(text: String, isVariable: Bool)] {
        let all = segments(line)
        guard all.reduce(0, { $0 + $1.text.count }) > limit else { return all }
        var shown: [(text: String, isVariable: Bool)] = []
        var used = 0
        for segment in all {
            let length = segment.text.count
            if used + length <= limit {
                shown.append(segment)
                used += length
                continue
            }
            if segment.isVariable {
                if shown.isEmpty { shown.append(segment) }
            } else if limit > used {
                shown.append((text: String(segment.text.prefix(limit - used)), isVariable: false))
            }
            break
        }
        if let last = shown.last, !last.isVariable {
            shown[shown.count - 1].text = String(last.text.reversed().drop(while: { $0.isWhitespace }).reversed()) + "…"
        } else {
            shown.append((text: "…", isVariable: false))
        }
        return shown
    }

    /// The one-line preview's text, cut as `previewSegments` cuts it.
    public static func previewText(_ line: String, limit: Int = previewLimit) -> String {
        previewSegments(line, limit: limit).map(\.text).joined()
    }

    // MARK: Inside

    /// The expansion with its variables put in, and `marker` where its first `{cursor}` is.
    static func resolve(_ expansion: String, _ context: Context) -> String {
        var output = String.UnicodeScalarView()
        var cursor = false
        scan(expansion, literal: { scalar in
            if scalar != marker { output.append(scalar) }
        }, variable: { _, name in
            switch name {
            case "cursor":
                if !cursor { output.append(marker) }
                cursor = true
            case "clipboard":
                output.append(contentsOf: context.clipboard.unicodeScalars)
            default:
                output.append(contentsOf: value(name, context.now, context.language).unicodeScalars)
            }
        })
        return String(output)
    }

    /// The text without its marker, and how many characters came after the marker.
    static func locate(_ marked: String) -> (text: String, caretFromEnd: Int) {
        let scalars = Array(marked.unicodeScalars)
        guard let at = scalars.firstIndex(of: marker) else { return (marked, 0) }
        var before = String.UnicodeScalarView()
        before.append(contentsOf: scalars[..<at])
        var after = String.UnicodeScalarView()
        after.append(contentsOf: scalars[(at + 1)...].filter { $0 != marker })
        let tail = String(after)
        return (String(before) + tail, tail.count)
    }

    /// Where the caret goes in the text as it went in (`inserted`: fitted to the text around the cursor, with the line
    /// breaks said around it), for an expanded text whose caret was `caretFromEnd` characters from its end: as many
    /// characters from the end as come after the part that followed the caret. Nil when that part isn't the inserted
    /// text's last, so the caret is left where the insertion put it.
    public static func caretInInserted(_ inserted: String, expanded: String, caretFromEnd: Int) -> Int? {
        guard caretFromEnd > 0, caretFromEnd <= expanded.count else { return nil }
        let tail = String(expanded.suffix(caretFromEnd))
        guard let found = inserted.range(of: tail, options: [.backwards, .literal]) else { return nil }
        // Only what the insertion added at the end may follow the tail: spaces and line breaks.
        guard inserted[found.upperBound...].allSatisfy(\.isWhitespace) else { return nil }
        return inserted[found.lowerBound...].count
    }

    /// Clipboard text as it goes in: no marker, at most `maxClipboardLength` characters.
    private static func clean(_ clipboard: String) -> String {
        var scalars = String.UnicodeScalarView()
        scalars.append(contentsOf: clipboard.unicodeScalars.filter { $0 != marker })
        let text = String(scalars)
        return text.count > maxClipboardLength ? String(text.prefix(maxClipboardLength)) : text
    }

    /// Reads the expansion: each scalar of its text goes to `literal` (`{{` as one `{`), each variable to `variable` as
    /// typed and by its name, lowercased (`date:` keeps its pattern as typed). A brace that doesn't open a variable is
    /// text, and reading goes on right after it.
    private static func scan(_ expansion: String, literal: (Unicode.Scalar) -> Void, variable: (String, String) -> Void) {
        let scalars = Array(expansion.unicodeScalars)
        var i = 0
        while i < scalars.count {
            let c = scalars[i]
            guard c == "{" else {
                literal(c)
                i += 1
                continue
            }
            if i + 1 < scalars.count, scalars[i + 1] == "{" {
                literal("{")
                i += 2
                continue
            }
            let close = scalars[(i + 1)...].firstIndex(of: "}")
            let name = close.flatMap { known(text(scalars[(i + 1)..<$0])) }
            guard let close, let name else {
                literal("{")
                i += 1
                continue
            }
            variable(text(scalars[i...close]), name)
            i = close + 1
        }
    }

    private static func text(_ scalars: ArraySlice<Unicode.Scalar>) -> String {
        var view = String.UnicodeScalarView()
        view.append(contentsOf: scalars)
        return String(view)
    }

    /// The variable's name as matched ("date", "date:yyyy-MM-dd"), or nil for anything else.
    private static func known(_ inside: String) -> String? {
        let scalars = Array(inside.unicodeScalars)
        if let colon = scalars.firstIndex(of: ":") {
            let pattern = text(scalars[(colon + 1)...])
            guard lower(text(scalars[..<colon])) == "date", !pattern.isEmpty, !pattern.unicodeScalars.contains("{") else { return nil }
            return "date:" + pattern
        }
        let name = lower(inside)
        return ["date", "time", "weekday", "clipboard", "cursor"].contains(name) ? name : nil
    }

    /// ASCII letters lowercased, nothing else: names are ASCII, and the twins must agree on every other character.
    private static func lower(_ text: String) -> String {
        var view = String.UnicodeScalarView()
        for scalar in text.unicodeScalars {
            if scalar.value >= 0x41, scalar.value <= 0x5A, let low = Unicode.Scalar(scalar.value + 32) {
                view.append(low)
            } else {
                view.append(scalar)
            }
        }
        return String(view)
    }

    // MARK: Dates

    private static func value(_ name: String, _ now: Moment, _ language: String) -> String {
        if name.hasPrefix("date:") { return pattern(String(name.dropFirst(5)), now) }
        let chosen = Self.table(language)
        switch name {
        case "date": return chosen.date(now)
        case "time": return chosen.time(now)
        default: return chosen.weekdays[now.weekday]
        }
    }

    /// A `{date:…}` pattern: `yyyy`, `MM`, `dd`, `HH`, `mm`, read left to right.
    private static func pattern(_ pattern: String, _ now: Moment) -> String {
        let scalars = Array(pattern.unicodeScalars)
        var output = ""
        var i = 0
        func at(_ token: String) -> Bool {
            let token = Array(token.unicodeScalars)
            return i + token.count <= scalars.count && Array(scalars[i..<i + token.count]) == token
        }
        while i < scalars.count {
            if at("yyyy") { output += digits(now.year, 4); i += 4 }
            else if at("MM") { output += digits(now.month, 2); i += 2 }
            else if at("dd") { output += digits(now.day, 2); i += 2 }
            else if at("HH") { output += digits(now.hour, 2); i += 2 }
            else if at("mm") { output += digits(now.minute, 2); i += 2 }
            else { output.unicodeScalars.append(scalars[i]); i += 1 }
        }
        return output
    }

    private static func digits(_ value: Int, _ width: Int) -> String {
        let text = String(value)
        return text.count >= width ? text : String(repeating: "0", count: width - text.count) + text
    }

    private struct LanguageTable {
        let date: (Moment) -> String
        let time: (Moment) -> String
        let weekdays: [String]
    }

    private static func hour12(_ m: Moment) -> String { "\(m.hour % 12 == 0 ? 12 : m.hour % 12):\(digits(m.minute, 2))" }
    private static func hour24(_ m: Moment) -> String { "\(digits(m.hour, 2)):\(digits(m.minute, 2))" }
    private static func hour24Short(_ m: Moment) -> String { "\(m.hour):\(digits(m.minute, 2))" }

    private static let enMonths = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"]
    private static let esMonths = ["ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sept", "oct", "nov", "dic"]
    private static let ptMonths = ["jan.", "fev.", "mar.", "abr.", "mai.", "jun.", "jul.", "ago.", "set.", "out.", "nov.", "dez."]
    private static let frMonths = ["janv.", "févr.", "mars", "avr.", "mai", "juin", "juil.", "août", "sept.", "oct.", "nov.", "déc."]
    private static let ruMonths = ["янв.", "февр.", "мар.", "апр.", "мая", "июн.", "июл.", "авг.", "сент.", "окт.", "нояб.", "дек."]

    private static func table(_ language: String) -> LanguageTable {
        switch language {
        case "zh":
            return LanguageTable(date: { "\($0.year)年\($0.month)月\($0.day)日" }, time: Self.hour24,
                                 weekdays: ["星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六"])
        case "ja":
            return LanguageTable(date: { "\($0.year)/\(Self.digits($0.month, 2))/\(Self.digits($0.day, 2))" }, time: Self.hour24Short,
                                 weekdays: ["日曜日", "月曜日", "火曜日", "水曜日", "木曜日", "金曜日", "土曜日"])
        case "ko":
            return LanguageTable(date: { "\($0.year). \($0.month). \($0.day)." },
                                 time: { ($0.hour < 12 ? "오전 " : "오후 ") + Self.hour12($0) },
                                 weekdays: ["일요일", "월요일", "화요일", "수요일", "목요일", "금요일", "토요일"])
        case "es":
            return LanguageTable(date: { "\($0.day) \(Self.esMonths[$0.month - 1]) \($0.year)" }, time: Self.hour24Short,
                                 weekdays: ["domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado"])
        case "pt":
            return LanguageTable(date: { "\($0.day) de \(Self.ptMonths[$0.month - 1]) de \($0.year)" }, time: Self.hour24,
                                 weekdays: ["domingo", "segunda-feira", "terça-feira", "quarta-feira", "quinta-feira",
                                            "sexta-feira", "sábado"])
        case "fr":
            return LanguageTable(date: { "\($0.day) \(Self.frMonths[$0.month - 1]) \($0.year)" }, time: Self.hour24,
                                 weekdays: ["dimanche", "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi"])
        case "de":
            return LanguageTable(date: { "\(Self.digits($0.day, 2)).\(Self.digits($0.month, 2)).\($0.year)" }, time: Self.hour24,
                                 weekdays: ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"])
        case "ru":
            return LanguageTable(date: { "\($0.day) \(Self.ruMonths[$0.month - 1]) \($0.year) г." }, time: Self.hour24,
                                 weekdays: ["воскресенье", "понедельник", "вторник", "среда", "четверг", "пятница", "суббота"])
        default:
            return LanguageTable(date: { "\(Self.enMonths[$0.month - 1]) \($0.day), \($0.year)" },
                                 time: { Self.hour12($0) + ($0.hour < 12 ? " AM" : " PM") },
                                 weekdays: ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"])
        }
    }
}
