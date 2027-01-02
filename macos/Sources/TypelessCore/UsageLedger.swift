import Foundation

/// Counts words the way a reader would across languages: every Chinese character and Japanese kana is a word, and
/// every run of letters or digits in other scripts is one word ("don't", "e-mail" and "3.5" count once).
public enum WordCount {
    public static func count(_ text: String) -> Int {
        let scalars = Array(text.unicodeScalars)
        var count = 0
        var inWord = false
        for (i, scalar) in scalars.enumerated() {
            if isCJKWordCharacter(scalar.value) {
                count += 1
                inWord = false
            } else if isWordCharacter(scalar) {
                if !inWord { count += 1 }
                inWord = true
            } else if inWord, isJoiner(scalar), i + 1 < scalars.count, isWordCharacter(scalars[i + 1]),
                      !isCJKWordCharacter(scalars[i + 1].value) {
                // Inside a word: "don't", "e-mail", "3.5", "1,000".
            } else {
                inWord = false
            }
        }
        return count
    }

    /// Han ideographs and Japanese kana, where each character is a word. (Korean separates words with spaces.)
    public static func isCJKWordCharacter(_ scalar: UInt32) -> Bool {
        switch scalar {
        case 0x4E00...0x9FFF,      // CJK Unified Ideographs
             0x3400...0x4DBF,      // Extension A
             0x20000...0x3134F,    // Extensions B–G
             0xF900...0xFAFF,      // Compatibility Ideographs
             0x3040...0x309F,      // Hiragana
             0x30A0...0x30FF:      // Katakana
            return true
        default:
            return false
        }
    }

    static func isWordCharacter(_ scalar: Unicode.Scalar) -> Bool {
        switch scalar.properties.generalCategory {
        case .uppercaseLetter, .lowercaseLetter, .titlecaseLetter, .modifierLetter, .otherLetter,
             .nonspacingMark, .spacingMark, .enclosingMark,
             .decimalNumber, .letterNumber, .otherNumber:
            return true
        default:
            return false
        }
    }

    static func isJoiner(_ scalar: Unicode.Scalar) -> Bool {
        ["'", "\u{2019}", "-", ".", ",", "_"].contains(scalar)
    }
}

/// A calendar date with no time or time zone, e.g. the local day a dictation happened on.
public struct CalendarDay: Hashable, Comparable, Sendable, CustomStringConvertible {
    public let year: Int
    public let month: Int
    public let day: Int

    public init(year: Int, month: Int, day: Int) {
        self.year = year
        self.month = month
        self.day = day
    }

    /// The day `date` falls on in `zone`, in the Gregorian calendar whatever the Mac's own is (as on Windows): with a
    /// Buddhist one the days were kept as 2569-09-28, and no month, week or grid on Home found them.
    public init(_ date: Date, in zone: TimeZone = .current) {
        let parts = Self.gregorian(zone).dateComponents([.year, .month, .day], from: date)
        self.init(year: parts.year ?? 1970, month: parts.month ?? 1, day: parts.day ?? 1)
    }

    private static func gregorian(_ zone: TimeZone) -> Calendar {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = zone
        return calendar
    }

    /// The day a key written in `calendar` (the Mac's own, before the days were always Gregorian) stands for; nil for one
    /// that isn't certainly such a key. Certain means: its year can't be a Gregorian one (after 2300 or before 1900), and
    /// read in `calendar` it's a day since the app exists, up to `now`.
    init?(key: String, writtenIn calendar: Calendar, now: Date) {
        guard Self.otherCalendars.contains(calendar.identifier), let day = CalendarDay(key: key, anyMonth: true),
              day.year > 2300 || day.year < 1900 else { return nil }
        var calendar = calendar
        calendar.timeZone = Self.utc.timeZone
        // The era of today: a Japanese year counts from its own.
        let parts = DateComponents(era: calendar.component(.era, from: now), year: day.year, month: day.month, day: day.day, hour: 12)
        guard let date = calendar.date(from: parts) else { return nil }
        let back = calendar.dateComponents([.year, .month, .day], from: date)
        let real = CalendarDay(date, in: Self.utc.timeZone)
        guard back.year == day.year, back.month == day.month, back.day == day.day, real.year >= 2025,
              real <= CalendarDay(now, in: Self.utc.timeZone).adding(days: 1) else { return nil }
        self = real
    }

    /// The calendars whose year, month and day name one day. (Not the Chinese one, whose leap months are numbered like the
    /// month before; the Indian and Ethiopian years could be Gregorian ones.)
    private static let otherCalendars: Set<Calendar.Identifier> = [
        .buddhist, .japanese, .republicOfChina, .persian, .islamic, .islamicCivil, .islamicTabular, .islamicUmmAlQura, .hebrew,
        .coptic, .ethiopicAmeteAlem,
    ]

    /// UTC, where every day is 24 hours.
    private static let utc: Calendar = {
        gregorian(TimeZone(identifier: "UTC")!)
    }()

    public func adding(days: Int) -> CalendarDay { CalendarDay(daysSince1970: daysSince1970 + days) }

    /// 0 = Sunday … 6 = Saturday (1 January 1970 was a Thursday).
    public var weekday: Int { ((daysSince1970 + 4) % 7 + 7) % 7 }

    /// Days since 1 January 1970 in the Gregorian calendar, as plain arithmetic (Howard Hinnant's days_from_civil,
    /// the way .NET's DateOnly counts): the Home page steps through every day of the month and every square of the
    /// activity grid each time it's drawn, and asking Calendar for each step made that take tens of milliseconds.
    private var daysSince1970: Int {
        let y = month <= 2 ? year - 1 : year
        let era = (y >= 0 ? y : y - 399) / 400
        let yearOfEra = y - era * 400
        let dayOfYear = (153 * (month > 2 ? month - 3 : month + 9) + 2) / 5 + day - 1
        let dayOfEra = yearOfEra * 365 + yearOfEra / 4 - yearOfEra / 100 + dayOfYear
        return era * 146_097 + dayOfEra - 719_468
    }

    private init(daysSince1970 days: Int) {
        let z = days + 719_468
        let era = (z >= 0 ? z : z - 146_096) / 146_097
        let dayOfEra = z - era * 146_097
        let yearOfEra = (dayOfEra - dayOfEra / 1460 + dayOfEra / 36524 - dayOfEra / 146_096) / 365
        let dayOfYear = dayOfEra - (365 * yearOfEra + yearOfEra / 4 - yearOfEra / 100)
        let shiftedMonth = (5 * dayOfYear + 2) / 153
        let month = shiftedMonth < 10 ? shiftedMonth + 3 : shiftedMonth - 9
        self.init(year: yearOfEra + era * 400 + (month <= 2 ? 1 : 0), month: month,
                  day: dayOfYear - (153 * shiftedMonth + 2) / 5 + 1)
    }

    public var firstOfMonth: CalendarDay { CalendarDay(year: year, month: month, day: 1) }

    /// "2026-09-28"
    public var key: String {
        // By hand rather than String(format:), which was most of a Home page redraw: it looks up hundreds of days.
        guard year >= 0, month >= 0, day >= 0 else { return String(format: "%04d-%02d-%02d", year, month, day) }
        func padded(_ value: Int, _ width: Int) -> String {
            let digits = String(value)
            return digits.count < width ? String(repeating: "0", count: width - digits.count) + digits : digits
        }
        return padded(year, 4) + "-" + padded(month, 2) + "-" + padded(day, 2)
    }

    public init?(key: String) { self.init(key: key, anyMonth: false) }

    /// `anyMonth`: a 13th month too, which some calendars have (Hebrew, Coptic, Ethiopian).
    private init?(key: String, anyMonth: Bool) {
        let parts = key.split(separator: "-").compactMap { Int($0) }
        guard parts.count == 3, (1...(anyMonth ? 13 : 12)).contains(parts[1]), (1...31).contains(parts[2]) else { return nil }
        self.init(year: parts[0], month: parts[1], day: parts[2])
    }

    public var description: String { key }

    public static func < (a: CalendarDay, b: CalendarDay) -> Bool { (a.year, a.month, a.day) < (b.year, b.month, b.day) }
}

/// One day's dictation: what was said, how long it took to say, and what it cost.
public struct DayUsage: Codable, Equatable, Sendable {
    public var words = 0
    public var dictations = 0
    /// Recording time, pauses included.
    public var speakingSeconds: Double = 0
    /// The whole time the dictations took: recording, then the wait from release to the text arriving. Nil on a day
    /// written before it was kept (see `UsageLedger.busySeconds(of:estimatedWait:)`).
    public var busySeconds: Double?
    public var transcriptionCost: Double = 0
    public var cleanupCost: Double = 0
    /// Requests with no known price (a model without a price entered), so the cost shown is a lower bound.
    public var unpriced = 0

    enum CodingKeys: String, CodingKey {
        case words, dictations, speakingSeconds = "seconds", busySeconds = "busy", transcriptionCost = "sttCost",
             cleanupCost = "polishCost", unpriced
    }

    public init() {}

    /// The same day's usage kept under two keys, as one.
    func adding(_ other: DayUsage) -> DayUsage {
        var sum = self
        sum.words += other.words
        sum.dictations += other.dictations
        sum.speakingSeconds += other.speakingSeconds
        // A part from before busy time was kept counts its recording, as `UsageLedger.addDictation` does.
        if busySeconds != nil || other.busySeconds != nil {
            sum.busySeconds = (busySeconds ?? speakingSeconds) + (other.busySeconds ?? other.speakingSeconds)
        }
        sum.transcriptionCost += other.transcriptionCost
        sum.cleanupCost += other.cleanupCost
        sum.unpriced += other.unpriced
        return sum
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        words = try c.decodeIfPresent(Int.self, forKey: .words) ?? 0
        dictations = try c.decodeIfPresent(Int.self, forKey: .dictations) ?? 0
        speakingSeconds = try c.decodeIfPresent(Double.self, forKey: .speakingSeconds) ?? 0
        busySeconds = try c.decodeIfPresent(Double.self, forKey: .busySeconds)
        transcriptionCost = try c.decodeIfPresent(Double.self, forKey: .transcriptionCost) ?? 0
        cleanupCost = try c.decodeIfPresent(Double.self, forKey: .cleanupCost) ?? 0
        unpriced = try c.decodeIfPresent(Int.self, forKey: .unpriced) ?? 0
    }
}

/// Totals over a range of days, with the figures the Home page shows.
public struct UsageTotals: Equatable, Sendable {
    /// Typing speed the time saved is measured against, in words per minute.
    public static let defaultTypingWordsPerMinute = 100

    public var words = 0
    public var dictations = 0
    public var speakingSeconds: Double = 0
    /// Recording plus the wait for the text, the time typing is measured against (see `savedSeconds`).
    public var busySeconds: Double = 0
    public var transcriptionCost: Double = 0
    public var cleanupCost: Double = 0
    public var unpriced = 0

    /// `busySeconds` left out is `speakingSeconds`: no wait known.
    public init(words: Int = 0, dictations: Int = 0, speakingSeconds: Double = 0, transcriptionCost: Double = 0,
                cleanupCost: Double = 0, unpriced: Int = 0, busySeconds: Double? = nil) {
        self.words = words
        self.dictations = dictations
        self.speakingSeconds = speakingSeconds
        self.busySeconds = busySeconds ?? speakingSeconds
        self.transcriptionCost = transcriptionCost
        self.cleanupCost = cleanupCost
        self.unpriced = unpriced
    }

    public var cost: Double { transcriptionCost + cleanupCost }

    /// How long typing the same words would have taken.
    public func typingSeconds(wordsPerMinute: Double) -> Double {
        wordsPerMinute > 0 ? Double(words) / wordsPerMinute * 60 : 0
    }

    /// Typing time minus the whole time the dictations took, speaking and then waiting for the text (never negative).
    public func savedSeconds(wordsPerMinute: Double) -> Double {
        max(0, typingSeconds(wordsPerMinute: wordsPerMinute) - busySeconds)
    }

    /// Words per minute while recording, once there's at least a second of it.
    public var speakingWordsPerMinute: Double? {
        speakingSeconds >= 1 && words > 0 ? Double(words) / (speakingSeconds / 60) : nil
    }
}

public struct HeatmapCell: Equatable, Sendable {
    public let date: CalendarDay
    public let words: Int
    public let dictations: Int
    public let level: Int
    public let isFuture: Bool
}

/// Daily totals of words, speaking time and spend since the app was first used. Kept in its own file
/// (`usage.json`) rather than derived from History, which drops old dictations and lets the user delete them.
public struct UsageLedger: Equatable, Sendable {
    public static let version = 1

    public private(set) var days: [String: DayUsage] = [:]
    /// Standing in for a file that couldn't be read this session, so never saved over it.
    var isUnreadable = false

    public init() {}

    public var isEmpty: Bool { days.isEmpty }

    public func day(_ day: CalendarDay) -> DayUsage? { days[day.key] }

    /// A finished dictation (counted once, however often it's re-transcribed). `seconds` is the recording;
    /// `busySeconds` the recording plus the wait from release to the text arriving (nil, or less than the recording:
    /// the recording alone). A day that already had dictations from before busy time was kept starts it at its
    /// recording so far, so those count without their wait.
    public mutating func addDictation(on day: CalendarDay, words: Int, seconds: Double, busySeconds: Double? = nil) {
        var entry = days[day.key] ?? DayUsage()
        if entry.busySeconds == nil, entry.dictations > 0 { entry.busySeconds = entry.speakingSeconds }
        let recording = max(0, seconds)
        entry.words += max(0, words)
        entry.dictations += 1
        entry.speakingSeconds += recording
        entry.busySeconds = (entry.busySeconds ?? 0) + max(recording, busySeconds ?? recording)
        days[day.key] = entry
    }

    /// What the requests of one processing run cost (a retry costs again, and is counted again).
    public mutating func addCost(on day: CalendarDay, transcription: Double, cleanup: Double, unpriced: Int) {
        guard transcription > 0 || cleanup > 0 || unpriced > 0 else { return }
        days[day.key, default: DayUsage()].transcriptionCost += max(0, transcription)
        days[day.key, default: DayUsage()].cleanupCost += max(0, cleanup)
        days[day.key, default: DayUsage()].unpriced += max(0, unpriced)
    }

    /// Totals from `from` to `to`, inclusive; nil ends are open.
    public func totals(from: CalendarDay? = nil, to: CalendarDay? = nil) -> UsageTotals {
        var totals = UsageTotals()
        let fromKey = from?.key, toKey = to?.key
        // Worked out over the whole ledger, and only once a day without busy time is in the range.
        var wait: Double?
        for (key, day) in days {
            if let fromKey, key < fromKey { continue }
            if let toKey, key > toKey { continue }
            totals.words += day.words
            totals.dictations += day.dictations
            totals.speakingSeconds += day.speakingSeconds
            if day.busySeconds == nil, wait == nil { wait = estimatedWait }
            totals.busySeconds += Self.busySeconds(of: day, estimatedWait: wait ?? 0)
            totals.transcriptionCost += day.transcriptionCost
            totals.cleanupCost += day.cleanupCost
            totals.unpriced += day.unpriced
        }
        return totals
    }

    public func today(_ today: CalendarDay) -> UsageTotals { totals(from: today, to: today) }

    public func month(_ today: CalendarDay) -> UsageTotals { totals(from: today.firstOfMonth, to: today) }

    /// The whole time a day's dictations took: its busy time, or, on a day written before that was kept, its
    /// recording plus `estimatedWait` for each dictation.
    public static func busySeconds(of day: DayUsage, estimatedWait: Double) -> Double {
        day.busySeconds ?? (day.speakingSeconds + max(0, estimatedWait) * Double(day.dictations))
    }

    /// The usual wait from release to the text arriving, for days written before it was kept: the median, over the
    /// days that have busy time and dictations, of each day's average wait per dictation; 0 when no day has both.
    public static func estimatedWaitPerDictation(_ days: [DayUsage]) -> Double {
        let waits = days.compactMap { day -> Double? in
            guard let busy = day.busySeconds, day.dictations > 0 else { return nil }
            return max(0, busy - day.speakingSeconds) / Double(day.dictations)
        }.sorted()
        guard !waits.isEmpty else { return 0 }
        let middle = waits.count / 2
        return waits.count % 2 == 1 ? waits[middle] : (waits[middle - 1] + waits[middle]) / 2
    }

    /// `estimatedWaitPerDictation` over every day kept.
    public var estimatedWait: Double { Self.estimatedWaitPerDictation(Array(days.values)) }

    /// GitHub-style activity grid: `weeks` columns of seven days ending with the week that holds `today`, each week
    /// starting on `firstWeekday` (0 = Sunday). Level 0 means no dictation; 1–4 are the quartiles of the busy days
    /// shown, so the shading adapts to how much you talk.
    public func heatmap(today: CalendarDay, weeks: Int, firstWeekday: Int) -> [[HeatmapCell]] {
        let weeks = max(1, weeks)
        let offset = ((today.weekday - firstWeekday % 7) + 7) % 7
        let start = today.adding(days: -offset - 7 * (weeks - 1))
        let dates = (0..<(weeks * 7)).map { start.adding(days: $0) }
        let words = dates.map { day($0)?.words ?? 0 }
        let thresholds = Self.thresholds(zip(dates, words).filter { $0.0 <= today }.map(\.1))
        return (0..<weeks).map { week in
            (0..<7).map { weekday in
                let index = week * 7 + weekday
                return HeatmapCell(date: dates[index], words: words[index], dictations: day(dates[index])?.dictations ?? 0,
                                   level: Self.level(words[index], thresholds: thresholds), isFuture: dates[index] > today)
            }
        }
    }

    /// Upper bounds of levels 1–3: the 25th, 50th and 75th percentile of the non-zero counts.
    public static func thresholds(_ counts: [Int]) -> [Int] {
        let busy = counts.filter { $0 > 0 }.sorted()
        guard !busy.isEmpty else { return [0, 0, 0] }
        func at(_ p: Double) -> Int { busy[Int((p * Double(busy.count - 1)).rounded(.down))] }
        return [at(0.25), at(0.5), at(0.75)]
    }

    public static func level(_ words: Int, thresholds: [Int]) -> Int {
        if words <= 0 { return 0 }
        if words <= thresholds[0] { return 1 }
        if words <= thresholds[1] { return 2 }
        if words <= thresholds[2] { return 3 }
        return 4
    }

    // MARK: - Storage

    private struct Stored: Codable {
        var version = UsageLedger.version
        var days: [String: DayUsage]
    }

    public func jsonData() -> Data? {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        return try? encoder.encode(Stored(days: days))
    }

    /// An unreadable file gives an empty ledger rather than blocking the app.
    public init(jsonData: Data) {
        self = UsageLedger(storedData: jsonData) ?? UsageLedger()
    }

    /// Nil when the data isn't a saved ledger.
    /// `calendar`: the Mac's own, which days were written in before they were always Gregorian. They're read as the day they
    /// were where that's certain (see `CalendarDay.init(key:writtenIn:now:)`), and saved so with the next change; any other
    /// stays as it is.
    init?(storedData: Data, calendar: Calendar = .current, now: Date = Date()) {
        guard let stored = try? JSONDecoder().decode(Stored.self, from: storedData) else { return nil }
        for (key, usage) in stored.days {
            guard let day = CalendarDay(key: key, writtenIn: calendar, now: now)?.key ?? CalendarDay(key: key).map({ _ in key }) else { continue }
            days[day] = days[day].map { $0.adding(usage) } ?? usage
        }
    }

    /// Nil when there's no file yet (first run of a version that keeps it). A file that can't be parsed is moved aside
    /// (see SafeFile) before an empty ledger takes its place, so the next save doesn't overwrite the lifetime totals.
    public static func load(from url: URL) -> UsageLedger? {
        guard FileManager.default.fileExists(atPath: url.path) else { return nil }
        // One that can't be read at all isn't damaged: it stays, and the empty ledger standing in for it isn't saved.
        guard let data = try? Data(contentsOf: url) else {
            var ledger = UsageLedger()
            ledger.isUnreadable = true
            return ledger
        }
        if let ledger = UsageLedger(storedData: data) { return ledger }
        var ledger = UsageLedger()
        // Not moved aside (the folder is read-only, say): then it's the only copy, and isn't saved over either.
        if SafeFile.moveAside(url) == nil { ledger.isUnreadable = true }
        return ledger
    }

    public func save(to url: URL) {
        guard !isUnreadable, let data = jsonData() else { return }
        try? data.write(to: url, options: .atomic)
    }

    /// The same save, written by `queue` off the calling thread (the bytes are encoded here, now).
    public func save(to url: URL, through queue: WriteQueue) {
        guard !isUnreadable, let data = jsonData() else { return }
        queue.enqueue(data, to: url)
    }
}
