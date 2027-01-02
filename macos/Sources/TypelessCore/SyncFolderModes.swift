import Foundation

/// The speaker's own modes in the sync folder (WO-199). "modes" has an entry a mode, found by its ID, with all of it but its
/// key, which stays on each computer; "modeOrder" has one entry, the modes' IDs in the speaker's order. The order is apart
/// from the modes so that moving one on a computer and editing it on another aren't two versions of the same thing. A version
/// from before this keeps both as they are. The same on Windows (`SyncFolder.Modes.cs`), held by the shared cases.
extension SyncFolder {
    /// The order's one entry.
    static let orderKey = "order"
    /// On the tombstone of a mode that became one with another (`joiningModes`): that one's ID.
    static let intoField = "into"

    // MARK: Values

    /// A mode as the file keeps it: as Settings saves it. Its key isn't part of it.
    public static func modeValue(_ mode: CustomMode) -> SyncJSON {
        SyncJSON.parse(CustomModes.encode([CustomModes.tidied(mode)]))?.array?.first ?? .object([:])
    }

    /// The mode a value is; nil for one that isn't a mode here (no name, an instruction past the limit), which stays in the
    /// file.
    public static func mode(from value: SyncJSON?) -> CustomMode? {
        guard let value, let id = value["id"]?.string, !id.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return nil }
        return CustomModes.decode(SyncJSON.array([value]).data).modes.first
    }

    /// The modes' order as the file keeps it.
    public static func modeOrderValue(_ ids: [String]) -> SyncJSON {
        .object(["ids": .array(ids.map { SyncJSON.string($0) })])
    }

    /// What a snapshot holds of `modes`, in the speaker's order.
    public static func modeItems(_ modes: [CustomMode]) -> Snapshot {
        let items = self.items("modes", modes.map { modeValue($0) })
        return ["modes": items, "modeOrder": orderItems(items)]
    }

    static func orderItems(_ modes: [Item]) -> [Item] {
        modes.isEmpty ? [] : [Item(key: orderKey, value: modeOrderValue(modes.map(\.key)))]
    }

    /// The IDs an order holds, each once.
    private static func orderIDs(_ value: SyncJSON?) -> [String] {
        var seen = Set<String>()
        return (value?["ids"]?.array ?? []).compactMap(\.string).filter { seen.insert($0).inserted }
    }

    /// The modes of a snapshot's items, in their order: the ones that are modes here, one whose name is taken by one before
    /// it with a number ("Email reply 2"), so none is lost on its way into Settings.
    public static func modes(from items: [Item]) -> [CustomMode] {
        var modes: [CustomMode] = []
        for item in items {
            guard var mode = Self.mode(from: item.value), !modes.contains(where: { $0.id == mode.id }) else { continue }
            mode.name = ModeList.freeName(mode.name, beside: modes)
            modes.append(mode)
        }
        return modes
    }

    /// A mode's value over what the last sync held under its ID: that one itself where nothing changed here. A field of a
    /// mode this version can't read (a context a later one has) isn't one taken away here.
    static func modeStamped(_ value: SyncJSON, over previous: SyncJSON?, known: Set<String>) -> SyncJSON {
        guard let previous else { return value }
        guard let before = mode(from: previous) else { return overlay(value, on: previous, known: known) }
        let read = modeValue(before)
        if read == value { return previous }
        let fields = read.object ?? [:]
        return overlay(value, on: previous, known: known.filter { fields[$0] != nil })
    }

    /// The order here over the one the last sync held. That one itself while the modes here stand in it as they do here: a
    /// mode deleted here, or one that's only on another computer (`modes`, the entries; past the limit here), is no reason to
    /// write it again. Otherwise the modes here in their order, with the ones that are only elsewhere at their places.
    static func orderStamped(_ value: SyncJSON, over previous: SyncJSON?, modes: [String: Entry]) -> SyncJSON {
        guard let previous else { return value }
        let here = orderIDs(value)
        let held = Set(here)
        let before = orderIDs(previous)
        if before.filter({ held.contains($0) }) == here { return previous }
        var ids: [String] = []
        var next = 0
        for id in before {
            if held.contains(id) {
                ids.append(here[next])
                next += 1
            } else if modes[id]?.isDeleted != true {
                ids.append(id)
            }
        }
        ids += here.dropFirst(next)
        return overlay(modeOrderValue(ids), on: previous, known: ["ids"])
    }

    /// The fields an entry goes on with: a mode's without `intoField`, which only the tombstone it was put on has.
    static func extraAfter(_ collection: String, _ extra: [String: SyncJSON]) -> [String: SyncJSON] {
        guard collection == "modes" else { return extra }
        var result = extra
        result[intoField] = nil
        return result
    }

    // MARK: Two computers that each made modes

    /// The entries that are modes here, by ID.
    private static func liveModes(_ modes: [String: Entry]) -> [(key: String, mode: CustomMode)] {
        modes.keys.sorted(by: precedes).compactMap { key -> (key: String, mode: CustomMode)? in
            guard let mode = Self.mode(from: modes[key]?.value) else { return nil }
            return (key: key, mode: mode)
        }
    }

    /// Modes made apart, brought together. An ID is made up as a mode is made, so the same example added on two computers is
    /// two modes: two with the same name and instruction are one (the one whose ID sorts first, so every computer keeps the
    /// same one whatever it has seen). It takes the newer one's settings, and what only the other has (its examples, a model);
    /// where they differ, the other is kept as an older version. Two with the same name that ask for different things both
    /// stay, the one whose ID sorts later with a number ("Email reply 2"). An app's profile goes with its mode to the one it
    /// became. From the merged entries alone, so every computer comes to the same.
    static func joiningModes(_ entries: Entries) -> Entries {
        guard var modes = entries["modes"] else { return entries }
        var result = entries

        // By name, then by instruction: the first with both.
        var firsts: [String: [String: String]] = [:]
        for (key, mode) in liveModes(modes) {
            let name = KeyFold.lower(mode.name)
            if let keeps = firsts[name]?[mode.instruction] {
                join(key, into: keeps, in: &modes)
            } else {
                firsts[name, default: [:]][mode.instruction] = key
            }
        }

        let named = liveModes(modes)
        var beside = named.map(\.mode)
        var taken = Set<String>()
        for (key, mode) in named {
            if taken.insert(KeyFold.lower(mode.name)).inserted { continue }
            // Beside all of them, itself too: so it's a name none has, and never its own again.
            var renamed = mode
            renamed.name = ModeList.freeName(mode.name, beside: beside)
            beside.append(renamed)
            taken.insert(KeyFold.lower(renamed.name))
            guard var entry = modes[key], var value = entry.value?.object else { continue }
            value["name"] = .string(renamed.name)
            entry.value = .object(value)
            entry.base = entry.updatedAt
            entry.updatedAt += 1
            modes[key] = entry
        }
        result["modes"] = modes

        for collection in ["profiles", "sites"] {
            for (key, profile) in entries[collection] ?? [:] {
                guard var value = profile.value?.object, let id = value["modeID"]?.string, let became = successor(id, in: modes),
                      let gone = modes[id] else { continue }
                value["modeID"] = .string(became)
                var entry = profile
                entry.value = .object(value)
                entry.base = profile.updatedAt
                entry.updatedAt = max(profile.updatedAt, gone.updatedAt) + 1
                entry.device = gone.device
                result[collection]?[key] = entry
            }
        }
        return result
    }

    /// The mode under `goes` becomes one with the one under `keeps`.
    private static func join(_ goes: String, into keeps: String, in modes: inout [String: Entry]) {
        guard let kept = modes[keeps], let gone = modes[goes] else { return }
        let goneIsNewer = isNewer(gone, than: kept)
        let newer = goneIsNewer ? gone : kept
        let older = goneIsNewer ? kept : gone
        guard let latest = newer.value?.object, let earlier = older.value?.object else { return }
        var value = latest
        for (field, node) in earlier where value[field] == nil && !(field == "modelProvider" && latest["model"] != nil) {
            value[field] = node
        }
        value["id"] = .string(keeps)
        var replaced = kept.replaced ?? gone.replaced
        let aside: Set<String> = ["id", "isOn", "name"]
        if earlier.contains(where: { !aside.contains($0.key) && $0.value != value[$0.key] }) {
            var other = earlier
            other["id"] = .string(keeps)
            replaced = .object(["device": .string(older.device), "updatedAt": .int(older.updatedAt), "value": .object(other)])
        }
        let at = max(kept.updatedAt, gone.updatedAt) + 1
        if SyncJSON.object(value) != kept.value || replaced != kept.replaced {
            modes[keeps] = Entry(value: .object(value), updatedAt: at, device: newer.device, base: kept.updatedAt, replaced: replaced,
                                 extra: kept.extra)
        }
        var extra = gone.extra
        extra[intoField] = .string(keeps)
        modes[goes] = Entry(value: nil, updatedAt: at, device: newer.device, base: gone.updatedAt, extra: extra)
    }

    /// The mode that the deleted one `id` became, while it's there; nil when it's a mode itself, or simply gone.
    private static func successor(_ id: String, in modes: [String: Entry]) -> String? {
        var seen = Set<String>()
        var at = id
        while seen.insert(at).inserted, let entry = modes[at] {
            if !entry.isDeleted { return at == id ? nil : at }
            guard let into = entry.extra[intoField]?.string else { return nil }
            at = into
        }
        return nil
    }

    // MARK: What the app holds afterwards

    /// The modes a computer holds after a sync (`planModes`).
    struct ModesPlan {
        var live: [Item] = []
        /// The modes from here that became one with another, by ID, with that one's.
        var joined: [String: String] = [:]
        /// The ones there was no room for: they stay in the file, and out of this computer's state.
        var left: [String] = []
        var added = 0
        var updated = 0
        var removed = 0
    }

    /// The modes this computer holds after a sync, in the order all of them share, one that isn't in it yet after the rest:
    /// its own, updated, without the deleted ones, then the new ones while there's room (`limit`), the newest first, as the
    /// vocabulary's.
    static func planModes(_ items: [Item], modes: [String: Entry], order: SyncJSON?, known: Set<String>, limit: Int) -> ModesPlan {
        func here(_ value: SyncJSON) -> SyncJSON { mode(from: value).map { modeValue($0) } ?? localPart(value, known) }
        var plan = ModesPlan()
        var live: [Item] = []
        var seen = Set<String>()
        let own = Set(items.map(\.key))
        for item in items {
            var key = item.key
            if let became = successor(key, in: modes) {
                plan.joined[key] = became
                key = became
                if own.contains(key) || seen.contains(key) {
                    plan.removed += 1
                    continue
                }
            }
            seen.insert(key)
            guard let value = modes[key]?.value else {
                plan.removed += 1
                continue
            }
            let mine = here(value)
            // Under the other ID and nothing else changed: nothing to tell.
            var before = item.value.object ?? [:]
            before["id"] = .string(key)
            if mine != .object(before) { plan.updated += 1 }
            live.append(Item(key: key, value: mine))
        }
        let stayed = live.map(\.key)
        let new = modes
            .filter { !seen.contains($0.key) && appliesHere("modes", $0.value.value, platform: "") }
            .sorted { $0.value.updatedAt != $1.value.updatedAt ? $0.value.updatedAt < $1.value.updatedAt : precedes($0.key, $1.key) }
        let room = max(0, limit - live.count)
        plan.left = new.dropLast(room).map(\.key)
        for (key, entry) in new.suffix(room) {
            guard let value = entry.value else { continue }
            live.append(Item(key: key, value: here(value)))
            plan.added += 1
        }
        // One that became another gives it its place.
        var places: [String: Int] = [:]
        for id in orderIDs(order) {
            let place = successor(id, in: modes) ?? id
            if places[place] == nil { places[place] = places.count }
        }
        // One without a place keeps the one it has here, after the rest.
        plan.live = live.enumerated().sorted { a, b in
            let left = places[a.element.key] ?? Int.max
            let right = places[b.element.key] ?? Int.max
            return left != right ? left < right : a.offset < b.offset
        }.map(\.element)
        // Moved on another computer: one change, whatever came or went besides.
        let staying = Set(stayed)
        if plan.live.map(\.key).filter({ staying.contains($0) }) != stayed { plan.updated += 1 }
        return plan
    }

    /// The key slots (1 to `CustomModes.limit`) of the modes `ids` after a sync: each keeps its own, one that became another
    /// (`joined`) gives its slot, key and all, to that one unless that one has its own, and one that came gets the first free
    /// one. `cleared`: the slots whose key isn't their mode's, since the mode is gone or new: an arriving mode has no key.
    public static func modeSlots(_ slots: [Int: String], ids: [String],
                                 joined: [String: String] = [:]) -> (slots: [Int: String], cleared: [Int]) {
        let known = slots.filter { (1...CustomModes.limit).contains($0.key) }.sorted { $0.key < $1.key }
        var result: [Int: String] = [:]
        var bound = Set<String>()
        for (slot, id) in known where ids.contains(id) && bound.insert(id).inserted { result[slot] = id }
        for (slot, id) in known where result[slot] == nil {
            guard let became = joined[id], ids.contains(became), bound.insert(became).inserted else { continue }
            result[slot] = became
        }
        var cleared = Set(known.map(\.key).filter { result[$0] == nil })
        for id in ids where !bound.contains(id) {
            guard let free = CustomModes.freeSlot(result) else { break }
            result[free] = id
            bound.insert(id)
            cleared.insert(free)
        }
        return (result, cleared.sorted())
    }

    // MARK: Older versions

    /// Whether Use this has room for `version`: a mode that was deleted comes back only while there are fewer than `limit`.
    public static func hasRoom(_ version: KeptVersion, in snapshot: Snapshot, limit: Int = CustomModes.limit) -> Bool {
        guard version.collection == "modes", let modes = snapshot["modes"] else { return true }
        return modes.count < limit || modes.contains { $0.key == version.key }
    }

    /// The two texts of a kept version (WO-86): the value here (nil when it's a removal) and the one kept. A mode's two are
    /// often alike for longer than a line shows, so each says what differs, an instruction from shortly before that ("…a
    /// sign-off. Keep it short."); anything else is `keptText`.
    public static func keptTexts(_ version: KeptVersion) -> (here: String?, kept: String) {
        guard let current = version.current else { return (nil, keptText(version.collection, version.kept)) }
        guard version.collection == "modes", let here = mode(from: current), let kept = mode(from: version.kept) else {
            return (keptText(version.collection, current), keptText(version.collection, version.kept))
        }
        let instructions = excerpts(here.instruction, kept.instruction)
        let examples = excerpts(examplesText(here), examplesText(kept))
        let pairs: [(String, String)] = [
            (here.name, kept.name), (instructions.0, instructions.1), (onText(here), onText(kept)),
            (contextText(here), contextText(kept)), (modelText(here), modelText(kept)), (examples.0, examples.1),
        ]
        let different = pairs.filter { $0.0 != $0.1 }
        // All that differs is something this version can't read.
        if different.isEmpty { return (modeText(here), modeText(kept)) }
        return (different.map { $0.0 }.joined(separator: " · "), different.map { $0.1 }.joined(separator: " · "))
    }

    /// A mode as the list shows it: its instruction, and what's set besides.
    static func modeText(_ mode: CustomMode) -> String {
        var parts = [shortened(mode.instruction)]
        if !mode.isOn { parts.append(onText(mode)) }
        if mode.context != nil { parts.append(contextText(mode)) }
        if mode.model != nil { parts.append(modelText(mode)) }
        if let examples = mode.examples { parts.append(L("示例", "Examples") + ": \(examples.count)") }
        return parts.joined(separator: " · ")
    }

    private static func onText(_ mode: CustomMode) -> String { mode.isOn ? L("开", "On") : L("关", "Off") }

    private static func contextText(_ mode: CustomMode) -> String {
        let name: String
        switch mode.context ?? .nothing {
        case .nothing: name = L("无", "Nothing")
        case .selection: name = L("选中的文字", "Selected text")
        case .clipboard: name = L("剪贴板", "Clipboard")
        }
        return L("上下文", "Context") + ": " + name
    }

    private static func modelText(_ mode: CustomMode) -> String {
        L("模型", "Model") + ": " + (mode.model ?? L("与整理相同", "Same as clean-up"))
    }

    private static func examplesText(_ mode: CustomMode) -> String {
        let pairs = (mode.examples ?? []).map { $0.said + " → " + $0.wanted }
        return L("示例", "Examples") + ": " + (pairs.isEmpty ? L("无", "Nothing") : pairs.joined(separator: " · "))
    }

    /// Two texts on one line each, cut to `keptTextLimit` characters from where they differ: from the start while that's near
    /// it, otherwise from a word shortly before, after "…".
    static func excerpts(_ a: String, _ b: String) -> (String, String) {
        let left = oneLine(a)
        let right = oneLine(b)
        var same = 0
        while same < left.count, same < right.count, left[same] == right[same] { same += 1 }
        var from = 0
        if same > keptTextLimit / 2 {
            let near = same - keptTextLimit / 4
            from = (near..<same).first { left[$0] == " " }.map { $0 + 1 } ?? near
        }
        func cut(_ scalars: [Unicode.Scalar]) -> String { (from > 0 ? "…" : "") + capped(Array(scalars.dropFirst(from))) }
        return (cut(left), cut(right))
    }
}
