import Foundation

/// Copies of the settings, words, snippets and modes the app keeps on this computer by itself: the file Export writes
/// (`SettingsTransfer`: never an API key), in `backups` in the data folder, read back by Import. The sync folder is no such
/// copy: what's deleted by mistake is deleted there too. When one is made and which ones go are the functions here, the
/// same on both platforms (testdata/settings-backup-cases.json); `copy` carries them out.
public enum SettingsBackup {
    /// How many copies are kept.
    public static let limit = 7

    /// One of the folder's copies, and how much of the user's own is in it (`entries`); nil when it can't be read just now.
    public struct Copy: Equatable, Sendable {
        public let name: String
        public let entries: Int?

        public init(name: String, entries: Int?) {
            self.name = name
            self.entries = entries
        }
    }

    // MARK: Names

    /// A copy's file name, by the local time it's made: "settings-2027-01-02-143005.json".
    public static func name(_ stamp: String) -> String { "settings-" + stamp + ".json" }

    /// The time in a copy's name, "2027-01-02-143005"; nil for any other file, which is never read or deleted.
    public static func stamp(of name: String) -> String? {
        guard name.hasPrefix("settings-"), name.hasSuffix(".json") else { return nil }
        let stamp = String(name.dropFirst("settings-".count).dropLast(".json".count))
        let shape = stamp.utf8.map { (48...57).contains($0) ? UInt8(ascii: "0") : $0 }
        guard shape == Array("0000-00-00-000000".utf8), day(stamp) != nil else { return nil }
        return stamp
    }

    private static func day(_ stamp: String) -> CalendarDay? { CalendarDay(key: String(stamp.prefix(10))) }

    /// The copies' names, newest first. One from later than tomorrow was made while the clock was wrong (a day ahead may
    /// be another time zone's): it counts as the oldest, or it would be the newest for years.
    private static func newestFirst(_ names: [String], now: String) -> (real: [String], ahead: [String]) {
        let tomorrow = day(now)?.adding(days: 1)
        let sorted = names.filter { stamp(of: $0) != nil }.sorted(by: >)
        func isAhead(_ name: String) -> Bool {
            guard let tomorrow, let made = stamp(of: name).flatMap(day) else { return false }
            return made > tomorrow
        }
        return (sorted.filter { !isAhead($0) }, sorted.filter(isAhead))
    }

    // MARK: When

    /// The copy the settings are compared with: the newest.
    public static func last(_ names: [String], now: String) -> String? { newestFirst(names, now: now).real.first }

    /// Whether it's time for another: on a later day than the last one's, or before an update installs.
    public static func isDue(_ names: [String], now: String, beforeUpdate: Bool) -> Bool {
        guard !beforeUpdate, let last = last(names, now: now).flatMap(stamp(of:)).flatMap(day), let today = day(now) else { return true }
        return last < today
    }

    /// How much of the user's own `settings` (by name, as in the file) hold: words, learned ones, snippets, modes, apps with
    /// settings, and what's written on the Style page. None after a fresh start, however the switches are set.
    public static func entries(_ settings: [String: Any]) -> Int {
        let words = (settings["vocabulary"] as? String ?? "").split { $0 == "," || $0 == "，" || $0 == "\n" }
            .filter { !$0.allSatisfy(\.isWhitespace) }.count
        let lists = ["learnedVocabulary", "snippets", "customModes", "appProfiles"].reduce(0) { $0 + ((settings[$1] as? [Any])?.count ?? 0) }
        let texts = ["extraInstructions", "styleNote", "styleLearnedNote", "aboutMeName", "aboutMeSignOff", "aboutMeWork"]
            .filter { !(settings[$0] as? String ?? "").allSatisfy(\.isWhitespace) }.count
        return words + lists + texts
    }

    /// Whether settings with `entries` are worth a copy beside `others`: ones with nothing in them (a fresh start, or
    /// settings that were lost) aren't while there's a copy that has something, or may have.
    public static func isWorthIt(entries: Int, others: [Int?]) -> Bool {
        entries > 0 || !others.contains { $0 != 0 }
    }

    // MARK: Which go

    /// The copies to delete: all but the newest `limit`. When the fullest of those past it holds more than twice what the
    /// newest does, it keeps the last place: starting over from nothing, a week of small changes would otherwise push out
    /// the one copy worth having. None go while one can't be read: it may be that one.
    public static func dropped(_ copies: [Copy], now: String) -> [String] {
        let (real, ahead) = newestFirst(copies.map(\.name), now: now)
        let order = real + ahead
        guard order.count > limit, !copies.contains(where: { $0.entries == nil }) else { return [] }
        let entries = Dictionary(copies.map { ($0.name, $0.entries ?? 0) }, uniquingKeysWith: { first, _ in first })
        func count(_ name: String) -> Int { entries[name] ?? 0 }
        var kept = Array(order.prefix(limit)), past = Array(order.dropFirst(limit))
        let most = past.map(count).max() ?? 0
        if most > 2 * count(order[0]), !kept.contains(where: { count($0) >= most }), let fullest = past.firstIndex(where: { count($0) == most }) {
            let name = past.remove(at: fullest)
            past.insert(kept.removeLast(), at: 0)
            kept.append(name)
        }
        return past
    }

    // MARK: Carrying it out

    public enum Outcome: Equatable, Sendable {
        /// The last one is from today.
        case notDue
        /// Nothing changed since the last one.
        case unchanged
        /// Nothing worth a copy, or nothing that can be trusted: see `isWorthIt`, and settings that couldn't be read.
        case nothing
        case copied(String)
    }

    /// Makes a copy in `folder` if it's time for one, and deletes what's past `limit`. Not on the main thread. `settings`
    /// gives the file as Export writes it, asked for only when it's needed; nil when what runs isn't what's saved. Throws
    /// what the file system throws.
    public static func copy(to folder: URL, now: String, beforeUpdate: Bool, settings: () -> Data?) throws -> Outcome {
        let fm = FileManager.default
        let names = fm.fileExists(atPath: folder.path) ? try fm.contentsOfDirectory(atPath: folder.path).filter { stamp(of: $0) != nil } : []
        guard isDue(names, now: now, beforeUpdate: beforeUpdate) else { return .notDue }
        guard let data = settings(), let current = contents(data) else { return .nothing }
        if let last = last(names, now: now), let saved = (try? Data(contentsOf: folder.appendingPathComponent(last))).flatMap(contents),
           NSDictionary(dictionary: saved).isEqual(to: current) { return .unchanged }
        var copies = names.map { name in
            // One that was read and makes no sense has nothing in it.
            Copy(name: name, entries: (try? Data(contentsOf: folder.appendingPathComponent(name))).map { contents($0).map(entries) ?? 0 })
        }
        guard isWorthIt(entries: entries(current), others: copies.map(\.entries)) else { return .nothing }
        try fm.createDirectory(at: folder, withIntermediateDirectories: true)
        let name = name(now)
        try data.write(to: folder.appendingPathComponent(name), options: .atomic)
        copies.removeAll { $0.name == name }
        copies.append(Copy(name: name, entries: entries(current)))
        for old in dropped(copies, now: now) { try? fm.removeItem(at: folder.appendingPathComponent(old)) }
        return .copied(name)
    }

    /// The settings in a file Export wrote, by name; nil when it isn't one.
    static func contents(_ data: Data) -> [String: Any]? {
        guard let file = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              file["format"] as? String == SettingsTransfer.format else { return nil }
        return file["settings"] as? [String: Any]
    }
}
