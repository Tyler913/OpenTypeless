import Foundation

/// A JSON value, kept exactly as it was read so a field this version doesn't know goes back into the sync file as it
/// came (see `SyncFolder`). Whole numbers stay whole (`int`), so a time stamp in milliseconds round-trips exactly.
public enum SyncJSON: Codable, Equatable, Sendable {
    case null
    case bool(Bool)
    case int(Int64)
    case double(Double)
    case string(String)
    case array([SyncJSON])
    case object([String: SyncJSON])

    public init(from decoder: Decoder) throws {
        let container = try decoder.singleValueContainer()
        if container.decodeNil() {
            self = .null
        } else if let value = try? container.decode(Bool.self) {
            self = .bool(value)
        } else if let value = try? container.decode(Int64.self) {
            self = .int(value)
        } else if let value = try? container.decode(Double.self) {
            self = .double(value)
        } else if let value = try? container.decode(String.self) {
            self = .string(value)
        } else if let value = try? container.decode([SyncJSON].self) {
            self = .array(value)
        } else {
            self = .object(try container.decode([String: SyncJSON].self))
        }
    }

    public func encode(to encoder: Encoder) throws {
        var container = encoder.singleValueContainer()
        switch self {
        case .null: try container.encodeNil()
        case let .bool(value): try container.encode(value)
        case let .int(value): try container.encode(value)
        case let .double(value): try container.encode(value)
        case let .string(value): try container.encode(value)
        case let .array(value): try container.encode(value)
        case let .object(value): try container.encode(value)
        }
    }

    public subscript(key: String) -> SyncJSON? {
        if case let .object(object) = self { return object[key] }
        return nil
    }

    public var string: String? {
        if case let .string(value) = self { return value }
        return nil
    }

    public var bool: Bool? {
        if case let .bool(value) = self { return value }
        return nil
    }

    /// A whole number, written as one (`1`) or not (`1.0`).
    public var int: Int64? {
        switch self {
        case let .int(value): return value
        case let .double(value) where value.isFinite && value == value.rounded() && abs(value) < 9e15: return Int64(value)
        default: return nil
        }
    }

    public var array: [SyncJSON]? {
        if case let .array(value) = self { return value }
        return nil
    }

    public var object: [String: SyncJSON]? {
        if case let .object(value) = self { return value }
        return nil
    }

    /// JSON text, keys sorted.
    public var data: Data {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        return (try? encoder.encode(self)) ?? Data()
    }

    /// Parsed JSON text; nil when it isn't JSON.
    public static func parse(_ data: Data) -> SyncJSON? {
        try? JSONDecoder().decode(SyncJSON.self, from: data)
    }
}

/// Sync through a folder (WO-76): the vocabulary (with its "heard → written" pairs), snippets, learned and forgotten
/// terms, app settings, the speaker's modes and the You page, kept the same on every Mac and PC that points at one folder the
/// user picks (iCloud Drive, OneDrive, Dropbox, Syncthing). Never an API key: only what `snapshot` is given goes in.
///
/// The folder holds one file, `OpenTypeless-sync.json`: for each kind of thing ("collection"), its entries by key, each
/// with its value, when it last changed (`updatedAt`, milliseconds since 1970), which device changed it, and a tombstone
/// (`deleted`) once it's removed, so a removal reaches the other computers instead of the entry coming back. Merging is
/// entry by entry, the newest change winning; a change made without having seen another (`base` older than it) keeps
/// the value it beat in `replaced`, so a conflict never drops an edit silently. Each device also keeps the merged
/// entries as its own state: what changed since the last sync is what differs from it. A change is stamped later than
/// the version it replaces, even when that one's clock was ahead (clock skew). Copies a cloud service makes in a
/// conflict ("OpenTypeless-sync 2.json", "… (conflicted copy …).json", "….sync-conflict-….json") are merged in too.
/// Fields and collections this version doesn't know are kept as they are. The same on Windows (`SyncFolder`);
/// `testdata/sync-cases.json` keeps the two the same.
public enum SyncFolder {
    public static let fileName = "OpenTypeless-sync.json"
    public static let format = "OpenTypeless sync"
    public static let version: Int64 = 1
    /// What is synced, in the order the file lists it.
    /// "aboutMe" (WO-186) is a collection of its own and not more of "settings": a version from before it keeps a
    /// collection it doesn't know as it is, but would take a setting it doesn't know for one removed there.
    /// "starred" (WO-196), the words to always get right, stands after "vocabulary", whose words they are: `plan` goes by
    /// this order. "modes" and "modeOrder" (WO-199) are the speaker's own modes (`SyncFolderModes.swift`). "sites" (WO-209),
    /// the websites with settings, are a collection of their own for the reason "aboutMe" is one, and not more of "profiles":
    /// a version from before them would keep one there as an app's, and has nothing that runs it.
    public static let collections = ["vocabulary", "learned", "forgotten", "snippets", "profiles", "settings", "aboutMe", "starred",
                                     "modes", "modeOrder", "sites"]
    /// The clean-up preferences that are synced.
    public static let settingNames = ["extraInstructions", "styleNote"]
    /// How long a tombstone is kept: a computer that hasn't synced for longer may bring a removed entry back.
    public static let tombstoneLifetime: Int64 = 180 * 24 * 3_600_000
    /// A change is synced this long after the last one.
    public static let debounce: TimeInterval = 2
    /// How often the folder is read even when nothing says it changed.
    public static let pollInterval: TimeInterval = 300
    /// How long a sync file that can't be read is left alone (it may still be downloading) before it's moved aside and
    /// written again.
    public static let unreadableGrace: TimeInterval = 600
    /// Time stamps are held to this (the year 33658), so one from a broken clock can't overflow.
    static let maxStamp: Int64 = 1_000_000_000_000_000

    // MARK: Entries

    public struct Entry: Equatable, Sendable {
        /// The entry's value; nil once it's removed (a tombstone).
        public var value: SyncJSON?
        /// When it last changed, in milliseconds since 1970.
        public var updatedAt: Int64
        /// The device that changed it.
        public var device: String
        /// `updatedAt` of the version this change replaced; 0 for a new entry.
        public var base: Int64
        /// The value a conflicting change had, kept when this one won.
        public var replaced: SyncJSON?
        /// Fields this version doesn't know.
        public var extra: [String: SyncJSON]

        public init(value: SyncJSON?, updatedAt: Int64, device: String, base: Int64 = 0, replaced: SyncJSON? = nil,
                    extra: [String: SyncJSON] = [:]) {
            self.value = value
            self.updatedAt = updatedAt
            self.device = device
            self.base = base
            self.replaced = replaced
            self.extra = extra
        }

        public var isDeleted: Bool { value == nil }
    }

    /// Entries by collection, then by key.
    public typealias Entries = [String: [String: Entry]]

    /// One thing the app holds, in the form the file keeps it.
    public struct Item: Equatable, Sendable {
        public var key: String
        public var value: SyncJSON

        public init(key: String, value: SyncJSON) {
            self.key = key
            self.value = value
        }
    }

    /// What the app holds, by collection, in its order. A collection that's missing isn't synced this time.
    public typealias Snapshot = [String: [Item]]

    // MARK: Values

    /// The field of a profile that names its app on `platform`: a bundle ID on macOS, an executable on Windows.
    public static func appField(_ platform: String) -> String {
        platform == "Windows" ? "windowsApp" : "macApp"
    }

    private static let appFields = ["macApp", "windowsApp"]

    /// The fields of a collection's values this app writes; any other field (a newer version's, or the other platform's
    /// app) is kept as it is when the entry changes here.
    static func knownFields(_ collection: String, platform: String) -> Set<String> {
        switch collection {
        case "vocabulary", "starred": return ["text"]
        case "learned": return ["term", "heardAs", "learnedAt"]
        case "forgotten": return ["term"]
        case "snippets": return ["trigger", "expansion"]
        case "profiles":
            return ["name", "instructions", "polish", "strength", "pressEnter", "language", "layout", "modeID",
                    appField(platform)]
        case "sites": return ["site", "instructions", "polish", "strength", "pressEnter", "language", "layout", "modeID"]
        case "settings", "aboutMe": return ["name", "value"]
        case "modes": return ["id", "name", "instruction", "isOn", "context", "model", "modelProvider", "examples", "starter"]
        case "modeOrder": return ["ids"]
        default: return []
        }
    }

    /// The key a value is found by in its collection: the same thing on every computer, whatever its ID there. Nil for a
    /// value that can't be synced (no text).
    public static func key(_ collection: String, _ value: SyncJSON) -> String? {
        func text(_ field: String) -> String? {
            let trimmed = value[field]?.string?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            return trimmed.isEmpty ? nil : trimmed
        }
        switch collection {
        case "vocabulary", "starred":
            guard let entry = text("text") else { return nil }
            let normalized = VocabularyEntry.normalized(entry)
            return normalized.isEmpty ? nil : KeyFold.lower(normalized)
        case "learned", "forgotten":
            return text("term").map(KeyFold.lower)
        case "snippets":
            guard let trigger = text("trigger") else { return nil }
            let key = SnippetExpander.key(trigger)
            return key.isEmpty ? nil : key
        case "profiles":
            if let name = text("name") { return KeyFold.lower(name) }
            for field in appFields { if let app = text(field) { return AppProfile.matchKey(app) } }
            return nil
        case "settings":
            guard let name = text("name"), settingNames.contains(name) else { return nil }
            return name
        case "aboutMe":
            guard let name = text("name"), AboutMe.Field(rawValue: name) != nil else { return nil }
            return name
        case "modes":
            return text("id")
        case "sites":
            return text("site").flatMap { WebSite.host(ofApp: WebSite.prefix + $0) }
        case "modeOrder":
            return orderKey
        default:
            return nil
        }
    }

    /// The items for a collection's values, in order. A value with no key is left out; a second profile with a name
    /// already taken gets its own key ("slack#2"), and a second of anything else is the same entry, so it's left out.
    public static func items(_ collection: String, _ values: [SyncJSON]) -> [Item] {
        zip(values, keys(collection, values)).compactMap { value, key in key.map { Item(key: $0, value: value) } }
    }

    /// The key of each value, in order, as `items` gives them; nil for one it leaves out.
    public static func keys(_ collection: String, _ values: [SyncJSON]) -> [String?] {
        var seen = Set<String>()
        return values.map { value -> String? in
            guard var key = self.key(collection, value) else { return nil }
            if seen.contains(key) {
                guard collection == "profiles" else { return nil }
                var number = 2
                while seen.contains("\(key)#\(number)") { number += 1 }
                key = "\(key)#\(number)"
            }
            seen.insert(key)
            return key
        }
    }

    public static func vocabularyValue(_ entry: String) -> SyncJSON {
        .object(["text": .string(VocabularyEntry.normalized(entry))])
    }

    /// A word to always get right (WO-196), by its entry in the vocabulary.
    public static func starredValue(_ entry: String) -> SyncJSON {
        .object(["text": .string(WordList.starKey(entry))])
    }

    public static func learnedValue(term: String, heardAs: [String], learnedAt: Date) -> SyncJSON {
        let milliseconds = (learnedAt.timeIntervalSince1970 * 1000).rounded()
        let stamp = milliseconds.isFinite ? Int64(max(0, min(milliseconds, Double(maxStamp)))) : 0
        return .object(["term": .string(term), "heardAs": .array(heardAs.map { .string($0) }), "learnedAt": .int(stamp)])
    }

    public static func forgottenValue(_ term: String) -> SyncJSON {
        .object(["term": .string(term)])
    }

    public static func snippetValue(trigger: String, expansion: String) -> SyncJSON {
        .object(["trigger": .string(trigger), "expansion": .string(expansion)])
    }

    public static func settingValue(name: String, value: String) -> SyncJSON {
        .object(["name": .string(name), "value": .string(value)])
    }

    /// A field of About me (WO-186).
    public static func aboutMeValue(_ field: AboutMe.Field, _ value: String) -> SyncJSON {
        settingValue(name: field.rawValue, value: value)
    }

    /// A profile as the file keeps it: by name, with this platform's app, and its overrides as the profile saves them.
    public static func profileValue(_ profile: AppProfile, platform: String) -> SyncJSON {
        var object = (try? JSONEncoder().encode(profile)).flatMap(SyncJSON.parse)?.object ?? [:]
        object["id"] = nil
        object["app"] = nil
        object[appField(platform)] = .string(profile.app)
        if object["instructions"] == nil { object["instructions"] = .string("") }
        return .object(object)
    }

    /// A website's profile (WO-209) as the file keeps it: by its host, the same on every platform, with its overrides.
    public static func siteValue(_ profile: AppProfile) -> SyncJSON {
        var object = (try? JSONEncoder().encode(profile)).flatMap(SyncJSON.parse)?.object ?? [:]
        for field in ["id", "app", "name"] { object[field] = nil }
        object["site"] = .string(profile.site ?? "")
        return .object(object)
    }

    /// What the file holds of the app profiles: "profiles", the apps', and "sites", the websites'.
    public static func profileItems(_ profiles: [AppProfile], platform: String) -> Snapshot {
        ["profiles": items("profiles", profiles.filter { !WebSite.isSite($0.app) }.map { profileValue($0, platform: platform) }),
         "sites": items("sites", profiles.filter { WebSite.isSite($0.app) }.map { siteValue($0) })]
    }

    /// The profiles with what a sync brought in place of theirs: each keeps its place and its ID, one that's gone goes, a new
    /// one comes last. nil for a collection that didn't change, whose profiles stay as they are, as does one that can't be
    /// synced (no name and no app).
    public static func mergedProfiles(_ current: [AppProfile], apps: [Item]?, sites: [Item]?, platform: String) -> [AppProfile] {
        var result: [AppProfile?] = current
        var added: [AppProfile] = []
        func merge(_ items: [Item]?, _ collection: String, ofSites: Bool) {
            guard let items else { return }
            let places = current.indices.filter { WebSite.isSite(current[$0].app) == ofSites }
            let values = places.map { ofSites ? siteValue(current[$0]) : profileValue(current[$0], platform: platform) }
            var place: [String: Int] = [:]
            for (index, key) in zip(places, keys(collection, values)) {
                guard let key else { continue }
                place[key] = index
                result[index] = nil
            }
            for item in items {
                let index = place[item.key]
                let id = index.map { current[$0].id } ?? UUID().uuidString
                let read = ofSites ? siteProfile(from: item.value, id: id) : profile(from: item.value, platform: platform, id: id)
                guard let read else { continue }
                if let index { result[index] = read } else { added.append(read) }
            }
        }
        merge(apps, "profiles", ofSites: false)
        merge(sites, "sites", ofSites: true)
        return AppProfile.withUniqueIDs(result.compactMap { $0 } + added)
    }

    /// `snapshot` with the modes its app profiles lost: until 3.23.0 a sync left out a profile's `modeID` and so took it off
    /// this computer, while `state`, what the last sync held, kept it. A profile without one takes that one back. For the
    /// first sync after the update only: later, a profile without a mode is one the speaker took it off.
    public static func restoringModes(_ snapshot: Snapshot, state: Entries) -> Snapshot {
        guard let items = snapshot["profiles"], let saved = state["profiles"] else { return snapshot }
        var result = snapshot
        result["profiles"] = items.map { item in
            guard var value = item.value.object, value["modeID"] == nil, let mode = saved[item.key]?.value?["modeID"]?.string,
                  !mode.isEmpty else { return item }
            value["modeID"] = .string(mode)
            return Item(key: item.key, value: .object(value))
        }
        return result
    }

    /// The profile a value is on `platform`, with `id`; nil when it has no app here.
    public static func profile(from value: SyncJSON, platform: String, id: String) -> AppProfile? {
        guard var object = value.object, let app = object[appField(platform)]?.string,
              !app.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return nil }
        for field in appFields { object[field] = nil }
        object["id"] = .string(id)
        object["app"] = .string(app)
        return try? JSONDecoder().decode(AppProfile.self, from: SyncJSON.object(object).data)
    }

    /// The website's profile a value is (WO-209), with `id`; nil when its host can't be read.
    public static func siteProfile(from value: SyncJSON, id: String) -> AppProfile? {
        guard let host = key("sites", value), var object = value.object else { return nil }
        let site = WebSite.newProfile(host: host, id: id)
        object["id"] = .string(id)
        object["app"] = .string(site.app)
        object["name"] = .string(site.name)
        return try? JSONDecoder().decode(AppProfile.self, from: SyncJSON.object(object).data)
    }

    /// Whether an entry is one this platform holds: a profile only with an app here (one made on the other platform for
    /// an app this one hasn't seen stays in the file, untouched, and so does a website an older version wrote there), a
    /// website only with a host this version can read, a mode only when it can be one here. The modes' order is never one more
    /// or one less.
    static func appliesHere(_ collection: String, _ value: SyncJSON?, platform: String) -> Bool {
        switch collection {
        case "profiles":
            let app = value?[appField(platform)]?.string?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            return !app.isEmpty && !WebSite.isSite(app)
        case "sites": return value.flatMap { key("sites", $0) } != nil
        case "modes": return mode(from: value) != nil
        case "modeOrder": return false
        default: return true
        }
    }

    /// The value as this app holds it: its own fields only.
    static func localPart(_ value: SyncJSON, _ known: Set<String>) -> SyncJSON {
        guard let object = value.object else { return value }
        return .object(object.filter { known.contains($0.key) })
    }

    /// `local` over the fields of `previous` this app doesn't write.
    static func overlay(_ local: SyncJSON, on previous: SyncJSON?, known: Set<String>) -> SyncJSON {
        guard let previous = previous?.object, var result = local.object else { return local }
        for (field, value) in previous where !known.contains(field) && result[field] == nil { result[field] = value }
        return .object(result)
    }

    /// A value that is only the default (an empty clean-up preference, or a field of About me): seen for the first time, it's stamped as old as
    /// can be, so a computer that joins doesn't blank what the others have.
    static func isDefault(_ collection: String, _ value: SyncJSON) -> Bool {
        (collection == "settings" || collection == "aboutMe") && (value["value"]?.string ?? "").trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    // MARK: Stamping and merging

    /// The collections whose keys are text in lower case (`KeyFold`). A snippet's is made its own way.
    private static let foldedCollections = ["vocabulary", "starred", "learned", "forgotten", "profiles"]

    /// `entries` with the keys an older Windows version wrote with İ in them under the key they have now. Only what such an
    /// entry holds comes along: a removal under the old key was mostly an app that didn't find its own word under it, and
    /// would take the word off every computer. Once every app that syncs is this version, none is left in the file.
    static func refolded(_ entries: Entries) -> Entries {
        var result = entries
        for collection in foldedCollections {
            for (key, entry) in entries[collection] ?? [:] where key.unicodeScalars.contains(KeyFold.dottedI) {
                result[collection]?[key] = nil
                let folded = KeyFold.lower(key)
                if entry.isDeleted { continue }
                if let other = result[collection]?[folded], !isNewer(entry, than: other) { continue }
                result[collection]?[folded] = entry
            }
        }
        return result
    }

    /// The state with this computer's changes since: an entry new or changed here is stamped `now` (or just after the
    /// version it replaces, if that one is later), and one gone from here becomes a tombstone. An entry seen here for the
    /// first time that the folder already holds ("collection/key" in `yielding`: a computer joining) is stamped as old
    /// as can be, so what the folder has wins, and `plan` keeps this one's value beside it.
    public static func stamp(_ snapshot: Snapshot, state: Entries, device: String, platform: String, now: Int64,
                             yielding: Set<String> = []) -> Entries {
        var result = state
        for collection in collections {
            guard let items = snapshot[collection] else { continue }
            let known = knownFields(collection, platform: platform)
            var entries = state[collection] ?? [:]
            var present = Set<String>()
            for item in items {
                present.insert(item.key)
                let previous = entries[item.key]
                let value: SyncJSON
                switch collection {
                case "modes": value = modeStamped(item.value, over: previous?.value, known: known)
                case "modeOrder": value = orderStamped(item.value, over: previous?.value, modes: result["modes"] ?? [:])
                default: value = overlay(item.value, on: previous?.value, known: known)
                }
                if let previous, previous.value == value { continue }
                var at = max(now, (previous?.updatedAt ?? -1) + 1)
                if previous == nil, isDefault(collection, value) || yielding.contains("\(collection)/\(item.key)") { at = 0 }
                entries[item.key] = Entry(value: value, updatedAt: at, device: device, base: previous?.updatedAt ?? 0,
                                          extra: extraAfter(collection, previous?.extra ?? [:]))
            }
            for (key, entry) in entries where !present.contains(key) && !entry.isDeleted
                && appliesHere(collection, entry.value, platform: platform) {
                entries[key] = Entry(value: nil, updatedAt: max(now, entry.updatedAt + 1), device: device, base: entry.updatedAt,
                                     extra: extraAfter(collection, entry.extra))
            }
            result[collection] = entries
        }
        return result
    }

    /// Which of two versions of an entry wins: the later; at the same time, the device that sorts first, then a removal.
    /// At the same time and device (two copies of one change, one filled in by a merge), the value that sorts last, as
    /// `canonical` text, so every computer picks the same one.
    static func isNewer(_ a: Entry, than b: Entry) -> Bool {
        if a.updatedAt != b.updatedAt { return a.updatedAt > b.updatedAt }
        if a.device != b.device { return precedes(a.device, b.device) }
        if a.isDeleted != b.isDeleted { return a.isDeleted }
        guard let left = a.value, let right = b.value else { return false }
        return precedes(canonical(right), canonical(left))
    }

    /// Ordinal order of the UTF-8 bytes, the same as Windows' `string.CompareOrdinal` for these strings.
    static func precedes(_ a: String, _ b: String) -> Bool {
        Array(a.utf8).lexicographicallyPrecedes(Array(b.utf8))
    }

    /// Compact JSON with sorted keys, written the same way on both platforms, to compare values by.
    static func canonical(_ value: SyncJSON) -> String {
        switch value {
        case .null: return "null"
        case let .bool(flag): return flag ? "true" : "false"
        case let .int(number): return String(number)
        case let .double(number):
            if let whole = SyncJSON.double(number).int { return String(whole) }
            return number.isFinite ? String(number) : "null"
        case let .string(text): return quoted(text)
        case let .array(items): return "[" + items.map(canonical).joined(separator: ",") + "]"
        case let .object(object):
            let keys = object.keys.sorted(by: precedes)
            return "{" + keys.map { quoted($0) + ":" + canonical(object[$0] ?? .null) }.joined(separator: ",") + "}"
        }
    }

    private static func quoted(_ text: String) -> String {
        var result = "\""
        for scalar in text.unicodeScalars {
            switch scalar {
            case "\"": result += "\\\""
            case "\\": result += "\\\\"
            default:
                if scalar.value < 0x20 {
                    result += String(format: "\\u%04x", scalar.value)
                } else {
                    result.unicodeScalars.append(scalar)
                }
            }
        }
        return result + "\""
    }

    /// Every version of every entry merged: the newest of each wins. A version that lost without the winner having seen
    /// it (it's later than the winner's `base`) is kept in `replaced`. A profile keeps the other platform's app from any
    /// version; of the modes' order the newest is all there is. Tombstones older than `tombstoneLifetime` are dropped.
    public static func merge(_ sources: [Entries], now: Int64) -> Entries {
        var versions: [String: [String: [Entry]]] = [:]
        for source in sources {
            for (collection, entries) in source {
                for (key, entry) in entries { versions[collection, default: [:]][key, default: []].append(entry) }
            }
        }
        var result: Entries = [:]
        for (collection, keys) in versions {
            var merged: [String: Entry] = [:]
            for (key, candidates) in keys {
                let ordered = candidates.sorted { isNewer($0, than: $1) }
                var winner = ordered[0]
                if winner.isDeleted, winner.updatedAt < now - tombstoneLifetime { continue }
                // Every version kept beside this change, on whichever computer: the newest is, so all of them keep the same one.
                var beside = [winner.replaced].compactMap { $0 }
                // Other copies of the same change: what a merge kept on one of them is kept.
                let copies = ordered.dropFirst().filter { $0.updatedAt == winner.updatedAt && $0.device == winner.device }
                for copy in copies {
                    if let kept = copy.replaced { beside.append(kept) }
                    for (field, value) in copy.extra where winner.extra[field] == nil { winner.extra[field] = value }
                }
                if collection != "modeOrder", let loser = ordered.dropFirst().first(where: {
                    !$0.isDeleted && $0.updatedAt > winner.base && $0.value != winner.value
                        && !($0.updatedAt == winner.updatedAt && $0.device == winner.device)
                }) {
                    var replaced: [String: SyncJSON] = ["updatedAt": .int(loser.updatedAt), "device": .string(loser.device)]
                    replaced["value"] = loser.value
                    beside.append(.object(replaced))
                }
                winner.replaced = beside.min { a, b in
                    let left = a["updatedAt"]?.int ?? 0
                    let right = b["updatedAt"]?.int ?? 0
                    return left != right ? left > right : precedes(canonical(a), canonical(b))
                }
                if collection == "profiles", var object = winner.value?.object {
                    for field in appFields where (object[field]?.string ?? "").isEmpty {
                        if let app = ordered.lazy.compactMap({ $0.value?[field] }).first(where: { !($0.string ?? "").isEmpty }) {
                            object[field] = app
                        }
                    }
                    winner.value = .object(object)
                }
                merged[key] = winner
            }
            result[collection] = merged
        }
        return result
    }

    /// What a sync does here.
    public struct Changes: Equatable, Sendable {
        public var added = 0
        public var updated = 0
        public var removed = 0
        /// Vocabulary terms the folder holds that weren't added here, because the vocabulary would hold more than its
        /// limit (`VocabularyTransfer.maxTerms`, WO-82). They stay in the file, for the computers that have room.
        public var overLimit = 0
        /// Likewise the modes that weren't added, because there are `CustomModes.limit` here (WO-199).
        public var modesOverLimit = 0

        public init(added: Int = 0, updated: Int = 0, removed: Int = 0, overLimit: Int = 0, modesOverLimit: Int = 0) {
            self.added = added
            self.updated = updated
            self.removed = removed
            self.overLimit = overLimit
            self.modesOverLimit = modesOverLimit
        }

        public var isEmpty: Bool { added == 0 && updated == 0 && removed == 0 && overLimit == 0 && modesOverLimit == 0 }
    }

    /// A word that's gone takes its star along (WO-196), also when an older version, which doesn't know the stars, or a
    /// computer that hadn't seen the star removed it. From the merged entries alone, so every computer comes to the same.
    private static func droppingStars(_ entries: Entries) -> Entries {
        guard let words = entries["vocabulary"], let stars = entries["starred"] else { return entries }
        var result = entries
        for (key, star) in stars where !star.isDeleted {
            guard let word = words[key], word.isDeleted else { continue }
            result["starred"]?[key] = Entry(value: nil, updatedAt: max(word.updatedAt, star.updatedAt + 1), device: word.device,
                                            base: star.updatedAt, extra: star.extra)
        }
        return result
    }

    public struct Plan: Equatable, Sendable {
        /// The merged entries: what the file holds.
        public var entries: Entries
        /// What the app holds afterwards, by collection: its own items in its order, updated, without the removed ones,
        /// then the new ones, oldest first; the modes in the order every computer has them in (WO-199).
        public var live: Snapshot
        public var changes: Changes
        /// This computer's new state: `entries` without the vocabulary terms (and stars, and modes) left out for the limit, so
        /// the next sync doesn't take them for terms removed here (and tombstone them on every computer).
        public var state: Entries
        /// The modes here that became one with another computer's (`joiningModes`): that one's ID by their own, for their keys.
        public var joined: [String: String]
    }

    /// One sync: this computer's changes since `state`, merged with what the folder holds (`remotes`, the file and any
    /// conflicted copies). The vocabulary takes new terms only up to `vocabularyLimit`, the newest first; the rest stay in
    /// the file, neither added here nor removed there (`Changes.overLimit`). So do stars past `WordList.starLimit`, and those
    /// of words left out here (WO-196), and modes past `modeLimit` (WO-199, `Changes.modesOverLimit`).
    ///
    /// `dismissals` are the kept versions dismissed here (WO-86, WO-92): "collection/key" with the `updatedAt` of the version
    /// listed. Each is stamped again as a change made here, with the same value and nothing kept beside it, only when the
    /// merged entry is still that version. When another computer has changed the entry since (its change is in the folder)
    /// or it was changed here, the dismissal is dropped: the newer change wins as it would have, and what it keeps, if
    /// anything, is listed again.
    public static func plan(snapshot: Snapshot, state: Entries, remotes: [Entries], device: String, platform: String,
                            now: Int64, vocabularyLimit: Int = VocabularyTransfer.maxTerms,
                            dismissals: [String: Int64] = [:], modeLimit: Int = CustomModes.limit) -> Plan {
        let state = refolded(state)
        let remotes = remotes.map(refolded)
        var held = Set<String>()
        for remote in remotes {
            for (collection, entries) in remote {
                for (key, entry) in entries where !entry.isDeleted && state[collection]?[key] == nil { held.insert("\(collection)/\(key)") }
            }
        }
        let local = stamp(snapshot, state: state, device: device, platform: platform, now: now, yielding: held)
        var merged = merge([local] + remotes, now: now)
        // What a joining computer had under a key the folder already holds is kept beside the folder's value.
        for name in held {
            let parts = name.split(separator: "/", maxSplits: 1).map(String.init)
            guard parts.count == 2, parts[0] != "modeOrder", let mine = local[parts[0]]?[parts[1]], state[parts[0]]?[parts[1]] == nil,
                  mine.updatedAt == 0, let value = mine.value, !isDefault(parts[0], value),
                  var winner = merged[parts[0]]?[parts[1]], winner.value != value, winner.replaced == nil else { continue }
            winner.replaced = .object(["device": .string(mine.device), "updatedAt": .int(0), "value": value])
            merged[parts[0]]?[parts[1]] = winner
        }
        // A Dismiss re-stamps only the version it was made on (WO-92): the newest of all, so no other one is kept beside it.
        for (id, at) in dismissals {
            guard let slash = id.firstIndex(of: "/") else { continue }
            let collection = String(id[..<slash])
            let key = String(id[id.index(after: slash)...])
            guard let entry = merged[collection]?[key], entry.updatedAt == at, entry.replaced != nil else { continue }
            merged[collection]?[key] = Entry(value: entry.value, updatedAt: max(now, entry.updatedAt + 1), device: device,
                                             base: entry.updatedAt, extra: entry.extra)
        }
        merged = joiningModes(droppingStars(merged))
        var live: Snapshot = [:]
        var changes = Changes()
        var newState = merged
        var joined: [String: String] = [:]
        for collection in collections {
            guard let items = snapshot[collection] else { continue }
            let known = knownFields(collection, platform: platform)
            let entries = merged[collection] ?? [:]
            if collection == "modes" {
                let modes = planModes(items, modes: entries, order: merged["modeOrder"]?[orderKey]?.value, known: known, limit: modeLimit)
                for id in modes.left { newState[collection]?[id] = nil }
                changes.added += modes.added
                changes.updated += modes.updated
                changes.removed += modes.removed
                changes.modesOverLimit = modes.left.count
                joined = modes.joined
                live[collection] = modes.live
                continue
            }
            if collection == "modeOrder" {
                live[collection] = live["modes"].map { orderItems($0) } ?? items
                continue
            }
            var result: [Item] = []
            var seen = Set<String>()
            for item in items {
                seen.insert(item.key)
                guard let value = entries[item.key]?.value else {
                    changes.removed += 1
                    continue
                }
                let mine = localPart(value, known)
                if mine != item.value { changes.updated += 1 }
                result.append(Item(key: item.key, value: mine))
            }
            var added = entries
                .filter { !seen.contains($0.key) && !$0.value.isDeleted && appliesHere(collection, $0.value.value, platform: platform) }
                .sorted { $0.value.updatedAt != $1.value.updatedAt ? $0.value.updatedAt < $1.value.updatedAt : precedes($0.key, $1.key) }
            if collection == "vocabulary" {
                // Only as many new terms as there's room for, the newest kept (they're oldest first).
                let room = max(0, vocabularyLimit - result.count)
                if added.count > room {
                    let left = added.count - room
                    for (key, _) in added.prefix(left) { newState[collection]?[key] = nil }
                    added.removeFirst(left)
                    changes.overLimit += left
                }
            }
            if collection == "starred" {
                let words = live["vocabulary"].map { Set($0.map(\.key)) }
                let ofWordsHere = added.filter { words?.contains($0.key) ?? true }
                let kept = ofWordsHere.suffix(max(0, WordList.starLimit - result.count))
                let keptKeys = Set(kept.map(\.key))
                for (key, _) in added where !keptKeys.contains(key) { newState[collection]?[key] = nil }
                added = Array(kept)
            }
            for (key, entry) in added {
                guard let value = entry.value else { continue }
                result.append(Item(key: key, value: localPart(value, known)))
                changes.added += 1
            }
            live[collection] = result
        }
        return Plan(entries: merged, live: live, changes: changes, state: newState, joined: joined)
    }

    /// The entries the user removed here since the last sync, as "collection/key": the sync waits until their Undo has
    /// run out (`DeletionHold`), so a removal that's undone never reaches the other computers.
    public static func localDeletions(_ snapshot: Snapshot, state: Entries, platform: String) -> [String] {
        var deletions: [String] = []
        let state = refolded(state)
        for collection in collections {
            guard let items = snapshot[collection] else { continue }
            let present = Set(items.map(\.key))
            for (key, entry) in state[collection] ?? [:] where !present.contains(key) && !entry.isDeleted
                && appliesHere(collection, entry.value, platform: platform) {
                deletions.append("\(collection)/\(key)")
            }
        }
        return deletions.sorted()
    }

    /// Which folder a sync run read (WO-82). Choosing another folder, or none, starts a new generation, so a run still
    /// reading the old one when it ends is dropped: it saves nothing as this computer's state (its entries, tombstones
    /// included, belong to the old folder and would reach the new one), and the new folder is synced again.
    public struct Runs: Equatable, Sendable {
        public struct Ticket: Equatable, Sendable {
            public var folder: String
            public var generation: Int
        }

        public private(set) var generation = 0

        public init() {}

        /// The folder changed, or syncing stopped or started again.
        public mutating func restart() { generation += 1 }

        /// The tag for a run that starts now, through `folder`.
        public func begin(_ folder: String) -> Ticket { Ticket(folder: folder, generation: generation) }

        /// Whether a run that ended may be applied: it read the folder synced now, since the last restart.
        public func accepts(_ ticket: Ticket, folder: String?) -> Bool {
            ticket.generation == generation && ticket.folder == folder
        }
    }

    // MARK: Versions kept in a conflict (WO-86)

    /// A value a conflict kept beside the one that won (an entry's `replaced`), as General › Sync folder lists it: "Snippet
    /// “addr” — this Mac: “12 Oak St”; kept from Office-PC: “12 Oak Street”", with Use this and Dismiss.
    public struct KeptVersion: Equatable, Sendable, Identifiable {
        public var collection: String
        public var key: String
        /// What the entry is called: the term, the snippet's trigger, the app's name or the setting's name.
        public var name: String
        /// The value that won, as the file holds it; nil when it's a removal.
        public var current: SyncJSON?
        /// The value kept.
        public var kept: SyncJSON
        /// The device whose value was kept ("" when the file doesn't say).
        public var device: String
        /// When the kept value was made (0 for what a computer had when it joined the folder).
        public var keptAt: Int64
        /// When the entry last changed: the list is newest first by this, and a choice names the version by it.
        public var updatedAt: Int64

        public init(collection: String, key: String, name: String, current: SyncJSON?, kept: SyncJSON, device: String,
                    keptAt: Int64, updatedAt: Int64) {
            self.collection = collection
            self.key = key
            self.name = name
            self.current = current
            self.kept = kept
            self.device = device
            self.keptAt = keptAt
            self.updatedAt = updatedAt
        }

        /// "collection/key".
        public var id: String { "\(collection)/\(key)" }
    }

    /// At most this many kept versions are listed; the rest are counted ("and 12 more").
    public static let keptListLimit = 50

    /// A shown value is cut to this many characters (Unicode scalars), then "…".
    public static let keptTextLimit = 80

    /// The profile fields after its instructions that a kept version's text names, in this order.
    private static let profileSummaryFields = ["polish", "strength", "pressEnter", "language", "layout"]

    /// The versions `entries` keep that this computer can use, newest change first: each entry whose `replaced` holds a
    /// value that differs, in the fields this app holds, from the one that won (or the one that won is a removal). A
    /// profile only with an app here.
    public static func keptVersions(_ entries: Entries, platform: String) -> [KeptVersion] {
        var result: [KeptVersion] = []
        for collection in collections {
            guard let keys = entries[collection] else { continue }
            let known = knownFields(collection, platform: platform)
            for (key, entry) in keys {
                guard let replaced = entry.replaced?.object, let kept = replaced["value"], kept.object != nil else { continue }
                guard appliesHere(collection, entry.value ?? kept, platform: platform) else { continue }
                if let current = entry.value,
                   localPart(filled(collection, kept, current: current), known) == localPart(current, known) { continue }
                result.append(KeptVersion(collection: collection, key: key, name: keptName(collection, entry.value ?? kept, key: key),
                                          current: entry.value, kept: kept, device: replaced["device"]?.string ?? "",
                                          keptAt: replaced["updatedAt"]?.int ?? 0, updatedAt: entry.updatedAt))
            }
        }
        return result.sorted { a, b in
            if a.updatedAt != b.updatedAt { return a.updatedAt > b.updatedAt }
            if a.keptAt != b.keptAt { return a.keptAt > b.keptAt }
            let left = collections.firstIndex(of: a.collection) ?? 0
            let right = collections.firstIndex(of: b.collection) ?? 0
            if left != right { return left < right }
            return precedes(a.key, b.key)
        }
    }

    /// The first `keptListLimit` versions, and how many more there are.
    public static func listedKept(_ versions: [KeptVersion]) -> (listed: [KeptVersion], more: Int) {
        (Array(versions.prefix(keptListLimit)), max(0, versions.count - keptListLimit))
    }

    /// What an entry is called in the list: the term, the snippet's trigger, the app's name, the website's host, the setting's
    /// name.
    public static func keptName(_ collection: String, _ value: SyncJSON, key: String) -> String {
        if collection == "sites" { return shortened(WebSite.shown(key)) }
        let field: String
        switch collection {
        case "vocabulary", "starred": field = "text"
        case "learned", "forgotten": field = "term"
        case "snippets": field = "trigger"
        default: field = "name"
        }
        let name = shortened(value[field]?.string ?? "")
        if name.isEmpty, collection == "profiles" {
            for app in appFields {
                let found = shortened(value[app]?.string ?? "")
                if !found.isEmpty { return found }
            }
        }
        return name.isEmpty ? key : name
    }

    /// A value as the list shows it, on one line and at most `keptTextLimit` characters: a term, a learned term with its
    /// heard-as forms ("Ada (aida, ada)"), a snippet's expansion, a setting's text, a profile's instructions with its other
    /// settings ("Casual. · polish: true · strength: light"), a mode's instruction with what's set besides. "" for none.
    public static func keptText(_ collection: String, _ value: SyncJSON?) -> String {
        guard let value else { return "" }
        switch collection {
        case "vocabulary", "starred":
            return shortened(value["text"]?.string ?? "")
        case "forgotten":
            return shortened(value["term"]?.string ?? "")
        case "learned":
            let term = value["term"]?.string ?? ""
            let heard = (value["heardAs"]?.array ?? []).compactMap { $0.string }.filter { !$0.isEmpty }
            return shortened(heard.isEmpty ? term : "\(term) (\(heard.joined(separator: ", ")))")
        case "snippets":
            return shortened(value["expansion"]?.string ?? "")
        case "settings", "aboutMe":
            return shortened(value["value"]?.string ?? "")
        case "profiles", "sites":
            var parts: [String] = []
            let instructions = (value["instructions"]?.string ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
            if !instructions.isEmpty { parts.append(instructions) }
            for field in profileSummaryFields {
                guard let scalar = value[field] else { continue }
                let text: String
                switch scalar {
                case let .string(string): text = string
                case .bool, .int, .double: text = canonical(scalar)
                default: continue
                }
                if !text.isEmpty { parts.append("\(field): \(text)") }
            }
            return shortened(parts.joined(separator: " · "))
        case "modes":
            return mode(from: value).map { modeText($0) } ?? shortened(value["instruction"]?.string ?? "")
        default:
            return shortened(canonical(value))
        }
    }

    /// On one line (each run of white space one space, none at the ends), cut to `keptTextLimit` characters.
    static func shortened(_ text: String) -> String { capped(oneLine(text)) }

    static func oneLine(_ text: String) -> [Unicode.Scalar] {
        var scalars: [Unicode.Scalar] = []
        var space = false
        for scalar in text.unicodeScalars {
            if scalar.properties.isWhitespace {
                space = !scalars.isEmpty
                continue
            }
            if space { scalars.append(" ") }
            space = false
            scalars.append(scalar)
        }
        return scalars
    }

    static func capped(_ scalars: [Unicode.Scalar]) -> String {
        var view = String.UnicodeScalarView()
        view.append(contentsOf: scalars.prefix(keptTextLimit))
        return String(view) + (scalars.count > keptTextLimit ? "…" : "")
    }

    /// A kept profile with the apps it doesn't name taken from the one that won, so using it keeps them.
    private static func filled(_ collection: String, _ kept: SyncJSON, current: SyncJSON?) -> SyncJSON {
        guard collection == "profiles", var object = kept.object, let current = current?.object else { return kept }
        for field in appFields where (object[field]?.string ?? "").trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            if let app = current[field], !(app.string ?? "").trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                object[field] = app
            }
        }
        return .object(object)
    }

    /// Use this: what the app holds with `version`'s value in place of the one there (or added back, when it was
    /// removed). Saved, it's a change made here, newer than any, so it wins on every computer at the next sync; the version
    /// it replaces isn't kept (it's the one the user chose against).
    public static func useKept(_ version: KeptVersion, in snapshot: Snapshot, platform: String) -> Snapshot {
        var result = snapshot
        guard var items = result[version.collection] else { return result }
        var value = filled(version.collection, version.kept, current: version.current)
        // One kept from a mode that became this one has its own ID (WO-199).
        if version.collection == "modes", var object = value.object {
            object["id"] = .string(version.key)
            value = .object(object)
        }
        guard appliesHere(version.collection, value, platform: platform) else { return result }
        let item = Item(key: version.key, value: localPart(value, knownFields(version.collection, platform: platform)))
        if let index = items.firstIndex(where: { $0.key == version.key }) {
            items[index] = item
        } else {
            items.append(item)
        }
        result[version.collection] = items
        return result
    }

    // MARK: Device names (WO-86)

    /// The top-level field of the file that names each device, so a kept version can say where it came from:
    /// `"devices": {"<id>": {"name": "Office-PC"}}`. A version that doesn't know it keeps it as it is.
    public static let devicesField = "devices"

    /// A device's name is cut to this many characters.
    public static let deviceNameLimit = 64

    /// Each device's name, by its ID, from the file's top-level fields.
    public static func deviceNames(_ extra: [String: SyncJSON]) -> [String: String] {
        var result: [String: String] = [:]
        guard let devices = extra[devicesField]?.object else { return result }
        for (id, node) in devices where node.object != nil {
            let name = deviceName(node["name"]?.string ?? "")
            if !name.isEmpty { result[id] = name }
        }
        return result
    }

    /// The top-level fields with `device` named `name` (unchanged for an empty name).
    public static func namingDevice(_ extra: [String: SyncJSON], device: String, name: String) -> [String: SyncJSON] {
        var result = extra
        let cleaned = deviceName(name)
        guard !cleaned.isEmpty, !device.isEmpty else { return result }
        var devices = result[devicesField]?.object ?? [:]
        var entry = devices[device]?.object ?? [:]
        entry["name"] = .string(cleaned)
        devices[device] = .object(entry)
        result[devicesField] = .object(devices)
        return result
    }

    private static func deviceName(_ name: String) -> String {
        let short = shortened(name)
        let scalars = Array(short.unicodeScalars)
        guard scalars.count > deviceNameLimit else { return short }
        var view = String.UnicodeScalarView()
        view.append(contentsOf: scalars.prefix(deviceNameLimit))
        return String(view)
    }

    /// Holds a sync back while a removal can still be undone (WO-78).
    public struct DeletionHold: Equatable, Sendable {
        /// When each pending removal was first seen, in seconds.
        public var firstSeen: [String: Double] = [:]

        public init() {}

        /// Notes the removals pending at `now`. Returns when the sync may run (the youngest removal's Undo running out),
        /// or nil when it may run now. One undone since is forgotten; a clock set back counts from `now`.
        public mutating func update(_ deletions: [String], now: Double, lifetime: Double) -> Double? {
            let current = Set(deletions)
            firstSeen = firstSeen.filter { current.contains($0.key) }.mapValues { min($0, now) }
            for deletion in current where firstSeen[deletion] == nil { firstSeen[deletion] = now }
            guard let youngest = firstSeen.values.max(), now - youngest < lifetime else { return nil }
            return youngest + lifetime
        }
    }

    // MARK: The file

    public struct File: Equatable, Sendable {
        public var entries: Entries
        /// Top-level fields this version doesn't know (a newer version's collections).
        public var extra: [String: SyncJSON]

        public init(entries: Entries = [:], extra: [String: SyncJSON] = [:]) {
            self.entries = entries
            self.extra = extra
        }
    }

    public enum ReadError: Error, Equatable {
        /// Not a sync file, half written, or damaged.
        case unreadable
        /// Written by a newer version, in a form this one may not merge correctly: it's left alone.
        case newer
    }

    /// How a sync found the folder's file.
    public enum FileState: String, Sendable {
        case missing
        case readable
        /// Its name is there but what it holds is only in the cloud (iCloud Drive or OneDrive freed the space), and
        /// couldn't be fetched now.
        case away
        /// The system wouldn't give it: in use, no permission, a network folder that went away. It may be fine.
        case unavailable
        /// Read, and not a sync file: half downloaded, or damaged.
        case unreadable
        case newer
    }

    public enum Step: String, Sendable {
        /// Merge what there is, and write the file.
        case merge
        case waitForDownload
        case waitToRead
        /// Keep the file under another name and write it again from what this computer has.
        case moveAside
        /// It's for a newer version of the app.
        case update
    }

    /// What a sync does about the folder's file, `unreadableFor` seconds after it was first read and bad (nil when it
    /// wasn't before). Only one that was read is ever moved aside: one that can't be got at is waited for, however long
    /// that takes, and never written over.
    public static func step(_ state: FileState, unreadableFor: TimeInterval?) -> Step {
        switch state {
        case .missing, .readable: return .merge
        case .away: return .waitForDownload
        case .unavailable: return .waitToRead
        case .unreadable: return (unreadableFor ?? 0) >= unreadableGrace ? .moveAside : .waitToRead
        case .newer: return .update
        }
    }

    /// The file `data`. An entry that isn't one (no time stamp, a value that isn't an object) is left out; anything
    /// else wrong makes the whole file unreadable, so it's never written over with less than it had.
    public static func read(_ data: Data) -> Result<File, ReadError> {
        guard let top = SyncJSON.parse(data)?.object, top["format"]?.string == format,
              let fileVersion = top["version"]?.int, fileVersion >= 1 else { return .failure(.unreadable) }
        guard fileVersion <= version else { return .failure(.newer) }
        var file = File()
        for (field, value) in top where field != "format" && field != "version" && !collections.contains(field) {
            file.extra[field] = value
        }
        for collection in collections {
            guard let value = top[collection] else { continue }
            guard let object = value.object else { return .failure(.unreadable) }
            var entries: [String: Entry] = [:]
            for (key, raw) in object {
                if let entry = entry(from: raw) { entries[key] = entry }
            }
            file.entries[collection] = entries
        }
        return .success(file)
    }

    static func entry(from raw: SyncJSON) -> Entry? {
        guard var object = raw.object, let stamp = object["updatedAt"]?.int else { return nil }
        let deleted = object["deleted"]?.bool == true
        let value = object["value"]
        guard deleted || value?.object != nil else { return nil }
        let entry = Entry(value: deleted ? nil : value, updatedAt: min(max(stamp, 0), maxStamp),
                          device: object["device"]?.string ?? "", base: min(max(object["base"]?.int ?? 0, 0), maxStamp),
                          replaced: object["replaced"])
        for field in ["value", "deleted", "updatedAt", "device", "base", "replaced"] { object[field] = nil }
        var result = entry
        result.extra = object
        return result
    }

    static func json(_ entry: Entry) -> SyncJSON {
        var object = entry.extra
        object["updatedAt"] = .int(entry.updatedAt)
        object["device"] = .string(entry.device)
        if let value = entry.value { object["value"] = value } else { object["deleted"] = .bool(true) }
        if entry.base > 0 { object["base"] = .int(entry.base) }
        if let replaced = entry.replaced { object["replaced"] = replaced }
        return .object(object)
    }

    /// The file's JSON, keys sorted.
    public static func encode(_ file: File) -> Data {
        var top = file.extra
        top["format"] = .string(format)
        top["version"] = .int(version)
        for collection in collections {
            top[collection] = .object((file.entries[collection] ?? [:]).mapValues(json))
        }
        return SyncJSON.object(top).data
    }

    /// Whether two sets of entries hold the same (a collection that's missing holds nothing), so a file that already
    /// does isn't written again.
    public static func sameEntries(_ a: Entries, _ b: Entries) -> Bool {
        Set(a.keys).union(b.keys).allSatisfy { (a[$0] ?? [:]) == (b[$0] ?? [:]) }
    }

    // MARK: Names in the folder

    public enum NameKind: String, Sendable {
        /// `OpenTypeless-sync.json`.
        case main
        /// A copy a cloud service made in a conflict: "OpenTypeless-sync 2.json", "OpenTypeless-sync (1).json",
        /// "OpenTypeless-sync-DESKTOP.json", "OpenTypeless-sync.sync-conflict-20261220-101500-ABC.json".
        case conflict
        /// iCloud Drive's stand-in for a file it hasn't downloaded: ".OpenTypeless-sync.json.icloud".
        case placeholder
        /// A file moved aside because it couldn't be read: "OpenTypeless-sync.json.unreadable-20261220-101500". One that
        /// was only half downloaded then reads once the rest is there, and is merged in like a copy.
        case aside
        case other
    }

    public static func kind(ofFileNamed name: String) -> NameKind {
        let lower = name.lowercased()
        let main = fileName.lowercased()
        if lower == main { return .main }
        if lower.hasPrefix("."), lower.hasSuffix(".icloud") {
            let inner = String(lower.dropFirst().dropLast(".icloud".count))
            return inner == main || isCopy(inner) || inner.hasPrefix(main + asideSuffix) ? .placeholder : .other
        }
        if lower.hasPrefix(main + asideSuffix) { return .aside }
        return isCopy(lower) ? .conflict : .other
    }

    /// What a file moved aside is called after its own name, before the time.
    public static let asideSuffix = ".unreadable-"

    private static func isCopy(_ lower: String) -> Bool {
        let stem = "opentypeless-sync"
        guard lower.hasPrefix(stem), lower.hasSuffix(".json"), lower.count > stem.count + ".json".count,
              !lower.hasSuffix(".tmp.json") else { return false }
        let next = lower[lower.index(lower.startIndex, offsetBy: stem.count)]
        return " (-_.".contains(next)
    }
}
