import Foundation
import Testing
@testable import TypelessCore

/// The sync folder (WO-76), against the cases the Windows tests read too.
@Suite struct SyncFolderTests {
    private static func cases() throws -> SyncJSON {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/sync-cases.json"))
        return try #require(SyncJSON.parse(data))
    }

    private static func fileData(_ collections: SyncJSON) -> Data {
        var top = collections.object ?? [:]
        top["format"] = .string(SyncFolder.format)
        top["version"] = .int(SyncFolder.version)
        return SyncJSON.object(top).data
    }

    private static func entries(_ collections: SyncJSON) throws -> SyncFolder.Entries {
        try SyncFolder.read(fileData(collections)).get().entries
    }

    private static func snapshot(_ value: SyncJSON) -> SyncFolder.Snapshot {
        var snapshot: SyncFolder.Snapshot = [:]
        for (collection, values) in value.object ?? [:] {
            snapshot[collection] = SyncFolder.items(collection, values.array ?? [])
        }
        return snapshot
    }

    private static func entriesJSON(_ entries: SyncFolder.Entries) -> SyncJSON {
        var result: [String: SyncJSON] = [:]
        for (collection, keys) in entries where !keys.isEmpty {
            result[collection] = .object(keys.mapValues(SyncFolder.json))
        }
        return .object(result)
    }

    @Test func mergesMatchSharedCases() throws {
        let cases = try #require(try Self.cases()["cases"]?.array)
        #expect(cases.count >= 15)
        for item in cases {
            let name = item["name"]?.string ?? ""
            var remotes: [SyncFolder.Entries] = []
            var unreadable = 0
            for remote in item["remotes"]?.array ?? [] {
                let data = remote.string.map { Data($0.utf8) } ?? Self.fileData(remote)
                switch SyncFolder.read(data) {
                case let .success(file): remotes.append(file.entries)
                case .failure: unreadable += 1
                }
            }
            let expected = try #require(item["expected"])
            let plan = SyncFolder.plan(snapshot: Self.snapshot(item["snapshot"] ?? .object([:])),
                                       state: try Self.entries(item["state"] ?? .object([:])), remotes: remotes,
                                       device: item["device"]?.string ?? "", platform: item["platform"]?.string ?? "",
                                       now: item["now"]?.int ?? 0,
                                       vocabularyLimit: item["vocabularyLimit"]?.int.map { Int($0) } ?? VocabularyTransfer.maxTerms,
                                       modeLimit: item["modeLimit"]?.int.map { Int($0) } ?? CustomModes.limit)
            #expect(unreadable == Int(expected["unreadable"]?.int ?? 0), "\(name)")
            let changes = SyncFolder.Changes(added: Int(expected["changes"]?["added"]?.int ?? -1),
                                             updated: Int(expected["changes"]?["updated"]?.int ?? -1),
                                             removed: Int(expected["changes"]?["removed"]?.int ?? -1),
                                             overLimit: Int(expected["changes"]?["overLimit"]?.int ?? 0),
                                             modesOverLimit: Int(expected["changes"]?["modesOverLimit"]?.int ?? 0))
            #expect(plan.changes == changes, "\(name)")
            #expect(plan.joined == (expected["joined"]?.object ?? [:]).compactMapValues { $0.string }, "\(name): joined")
            let live = SyncJSON.object(plan.live.mapValues { items in SyncJSON.array(items.map(\.value)) })
            #expect(live == expected["live"], "\(name): live")
            #expect(Self.entriesJSON(plan.entries) == expected["entries"], "\(name): entries")
            #expect(Self.entriesJSON(plan.state) == (expected["state"] ?? expected["entries"]), "\(name): state")
        }
    }

    @Test func keysFoldAsInTheSharedCases() throws {
        for item in try #require(try Self.cases()["folds"]?.array) {
            let text = item["text"]?.string ?? "", expected = item["key"]?.string ?? ""
            let key = SyncFolder.key("forgotten", SyncFolder.forgottenValue(text)) ?? ""
            // By scalars: Swift's == takes İ and I with a combining dot for the same.
            #expect(Array(key.unicodeScalars) == Array(expected.unicodeScalars), "\(text)")
            #expect(Array(KeyFold.lower(key).unicodeScalars) == Array(key.unicodeScalars), "\(text): folded twice")
        }
    }

    @Test func aWordWithADottedCapitalISettlesOnTwoComputers() {
        typealias Values = [String: [SyncJSON]]
        struct Computer {
            let device: String, platform: String
            var values: Values
            var state: SyncFolder.Entries = [:]

            /// One sync with `folder`: returns what it changed here.
            mutating func sync(_ folder: inout SyncFolder.Entries, now: Int64) -> SyncFolder.Changes {
                let snapshot = values.reduce(into: SyncFolder.Snapshot()) { $0[$1.key] = SyncFolder.items($1.key, $1.value) }
                let plan = SyncFolder.plan(snapshot: snapshot, state: state, remotes: [folder], device: device, platform: platform, now: now)
                values = plan.live.mapValues { $0.map(\.value) }
                state = plan.state
                folder = plan.entries
                return plan.changes
            }
        }
        var folder: SyncFolder.Entries = [:]
        var mac = Computer(device: "mac", platform: "macOS",
                           values: ["vocabulary": [SyncFolder.vocabularyValue("İstanbul")], "starred": [SyncFolder.starredValue("İstanbul")],
                                    "forgotten": [SyncFolder.forgottenValue("İzmir")]])
        var windows = Computer(device: "win", platform: "Windows",
                               values: ["vocabulary": [SyncFolder.vocabularyValue("İSTANBUL")], "starred": [], "forgotten": []])
        _ = mac.sync(&folder, now: 1000)
        _ = windows.sync(&folder, now: 2000)
        _ = mac.sync(&folder, now: 3000)
        _ = windows.sync(&folder, now: 4000)
        #expect(mac.values == windows.values)
        #expect(mac.values["vocabulary"]?.count == 1 && mac.values["starred"]?.count == 1 && mac.values["forgotten"]?.count == 1)
        let settled = folder
        #expect(mac.sync(&folder, now: 5000).isEmpty && windows.sync(&folder, now: 6000).isEmpty)
        #expect(folder == settled)
        // Removed on one, it goes from the other, star and all.
        windows.values["vocabulary"] = []
        _ = windows.sync(&folder, now: 7000)
        #expect(mac.sync(&folder, now: 8000).removed == 2)
        #expect(mac.values["vocabulary"]?.isEmpty == true && mac.values["starred"]?.isEmpty == true)
    }

    @Test func namesMatchSharedCases() throws {
        for item in try #require(try Self.cases()["names"]?.array) {
            let name = item["name"]?.string ?? ""
            #expect(SyncFolder.kind(ofFileNamed: name).rawValue == item["kind"]?.string, "\(name)")
        }
    }

    @Test func stepsMatchSharedCases() throws {
        for item in try #require(try Self.cases()["steps"]?.array) {
            let name = item["name"]?.string ?? ""
            let state = try #require(SyncFolder.FileState(rawValue: item["state"]?.string ?? ""), "\(name)")
            let step = SyncFolder.step(state, unreadableFor: item["unreadableFor"]?.int.map(Double.init))
            #expect(step.rawValue == item["step"]?.string, "\(name)")
        }
    }

    @Test func readsMatchSharedCases() throws {
        for item in try #require(try Self.cases()["reads"]?.array) {
            let name = item["name"]?.string ?? ""
            let result = SyncFolder.read(Data((item["text"]?.string ?? "").utf8))
            switch result {
            case let .success(file):
                #expect(item["error"] == .null, "\(name)")
                let entries = file.entries.values.flatMap(\.values)
                #expect(entries.count == Int(item["entries"]?.int ?? -1), "\(name)")
                if let max = item["maxUpdatedAt"]?.int { #expect(entries.map(\.updatedAt).max() == max, "\(name)") }
            case let .failure(error):
                let expected: SyncFolder.ReadError? = item["error"]?.string == "newer" ? .newer
                    : item["error"]?.string == "unreadable" ? .unreadable : nil
                #expect(error == expected, "\(name)")
            }
        }
    }

    @Test func holdsMatchSharedCases() throws {
        for item in try #require(try Self.cases()["holds"]?.array) {
            var hold = SyncFolder.DeletionHold()
            for step in item["steps"]?.array ?? [] {
                let deletions = (step["deletions"]?.array ?? []).compactMap(\.string)
                let until = hold.update(deletions, now: Double(step["now"]?.int ?? 0), lifetime: 10)
                let expected = step["holdUntil"]?.int.map(Double.init)
                #expect(until == expected, "\(item["name"]?.string ?? "")")
            }
        }
    }

    @Test func aFileWrittenOnOnePlatformReadsTheSameOnTheOther() throws {
        // macOS writes, Windows reads: the merged result is the union, and the file round-trips with its unknown fields.
        let macSnapshot: SyncFolder.Snapshot = [
            "vocabulary": SyncFolder.items("vocabulary", [SyncFolder.vocabularyValue("Claude"), SyncFolder.vocabularyValue("TypeList -> Typeless")]),
            "snippets": SyncFolder.items("snippets", [SyncFolder.snippetValue(trigger: "sig", expansion: "Best, Ada")]),
            "profiles": SyncFolder.items("profiles", [SyncFolder.profileValue(AppProfile(app: "com.tinyspeck.slackmacgap", name: "Slack",
                                                                                         instructions: "Casual."), platform: "macOS")]),
        ]
        let mac = SyncFolder.plan(snapshot: macSnapshot, state: [:], remotes: [], device: "mac", platform: "macOS", now: 1000)
        let extra: [String: SyncJSON] = ["future": .object(["x": .int(1)])]
        let read = try SyncFolder.read(SyncFolder.encode(SyncFolder.File(entries: mac.entries, extra: extra))).get()
        #expect(SyncFolder.sameEntries(read.entries, mac.entries))
        #expect(read.extra == extra)

        let winSnapshot: SyncFolder.Snapshot = [
            "vocabulary": SyncFolder.items("vocabulary", [SyncFolder.vocabularyValue("GitHub")]),
            "snippets": [],
            "profiles": SyncFolder.items("profiles", [SyncFolder.profileValue(AppProfile(app: "slack.exe", name: "Slack"), platform: "Windows")]),
        ]
        let win = SyncFolder.plan(snapshot: winSnapshot, state: [:], remotes: [read.entries], device: "win", platform: "Windows", now: 2000)
        // Its own first, then what's new, oldest first.
        #expect(win.live["vocabulary"]?.map(\.key) == ["github", "claude", "typelist → typeless"])
        #expect(win.live["snippets"]?.count == 1)
        let profile = try #require(win.live["profiles"]?.first.flatMap { SyncFolder.profile(from: $0.value, platform: "Windows", id: "ID") })
        #expect(profile.app == "slack.exe" && profile.name == "Slack" && profile.id == "ID")
        // Windows joined: the folder's profile won, Windows' own kept beside it; both apps are in the file.
        #expect(profile.instructions == "Casual.")
        let slack = try #require(win.entries["profiles"]?["slack"])
        #expect(slack.value?["windowsApp"]?.string == "slack.exe")
        #expect(slack.value?["macApp"]?.string == "com.tinyspeck.slackmacgap")
        #expect(slack.replaced?["value"]?["windowsApp"]?.string == "slack.exe")
        // And the Mac reads it back the same: its profile has the Mac's app.
        let back = SyncFolder.plan(snapshot: macSnapshot, state: mac.entries,
                                   remotes: [try SyncFolder.read(SyncFolder.encode(SyncFolder.File(entries: win.entries))).get().entries],
                                   device: "mac", platform: "macOS", now: 3000)
        #expect(back.changes == SyncFolder.Changes(added: 1, updated: 0, removed: 0))
        let macProfile = try #require(back.live["profiles"]?.first.flatMap { SyncFolder.profile(from: $0.value, platform: "macOS", id: "M") })
        #expect(macProfile.app == "com.tinyspeck.slackmacgap")
        // Nothing left to do: syncing again changes nothing.
        let again = SyncFolder.plan(snapshot: back.live, state: back.entries, remotes: [back.entries], device: "mac", platform: "macOS", now: 4000)
        #expect(again.changes.isEmpty)
        #expect(SyncFolder.sameEntries(again.entries, back.entries))
    }

    @Test func aRunStillReadingTheOldFolderIsDroppedAfterASwitch() throws {
        // WO-82: choose A, a run reads A, choose B while it runs; the run ends and must leave B alone.
        func vocabulary(_ terms: String...) -> SyncFolder.Snapshot {
            ["vocabulary": SyncFolder.items("vocabulary", terms.map { SyncFolder.vocabularyValue($0) })]
        }
        let synced = SyncFolder.plan(snapshot: vocabulary("Alpha", "Beta"), state: [:], remotes: [], device: "mac",
                                     platform: "macOS", now: 1000)
        var runs = SyncFolder.Runs()
        var folder: String? = "A"
        runs.restart()
        var state = synced.state
        // The run: "Beta" was removed here since, so what it brings back holds A's tombstone for it.
        let ticket = runs.begin(folder ?? "")
        let fromA = SyncFolder.plan(snapshot: vocabulary("Alpha"), state: state, remotes: [synced.entries], device: "mac",
                                    platform: "macOS", now: 2000)
        #expect(fromA.state["vocabulary"]?["beta"]?.isDeleted == true)
        // Meanwhile: B is chosen, and the state starts afresh.
        folder = "B"
        runs.restart()
        state = [:]
        // The run ends: dropped, nothing saved.
        #expect(!runs.accepts(ticket, folder: folder))
        if runs.accepts(ticket, folder: folder) { state = fromA.state }
        #expect(state.isEmpty)
        // B is synced again, and keeps the "Beta" another computer has there.
        let fileB = SyncFolder.plan(snapshot: vocabulary("Beta"), state: [:], remotes: [], device: "win", platform: "Windows",
                                    now: 500).entries
        let intoB = SyncFolder.plan(snapshot: vocabulary("Alpha"), state: state, remotes: [fileB], device: "mac",
                                    platform: "macOS", now: 3000)
        #expect(intoB.entries["vocabulary"]?["beta"]?.isDeleted == false)
        #expect(intoB.live["vocabulary"]?.map(\.key) == ["alpha", "beta"])
        // Had the old run's state been kept, B would have lost it.
        let wrong = SyncFolder.plan(snapshot: vocabulary("Alpha"), state: fromA.state, remotes: [fileB], device: "mac",
                                    platform: "macOS", now: 3000)
        #expect(wrong.entries["vocabulary"]?["beta"]?.isDeleted == true)
        // A run that started after the switch, through B, is applied; stopping syncing drops it too.
        let current = runs.begin("B")
        #expect(runs.accepts(current, folder: "B"))
        runs.restart()
        #expect(!runs.accepts(current, folder: nil))
        #expect(!runs.accepts(current, folder: "B"))
    }

    @Test func keptVersionsMatchSharedCases() throws {
        // WO-86: what General › Sync folder lists, newest change first, with the text each value shows.
        let cases = try #require(try Self.cases()["kept"]?.array)
        #expect(cases.count >= 2)
        for item in cases {
            let name = item["name"]?.string ?? ""
            let versions = SyncFolder.keptVersions(try Self.entries(item["entries"] ?? .object([:])),
                                                   platform: item["platform"]?.string ?? "")
            let listed = SyncJSON.array(versions.map { version in
                SyncJSON.object([
                    "id": .string(version.id),
                    "name": .string(version.name),
                    "current": version.current == nil ? .null : .string(SyncFolder.keptText(version.collection, version.current)),
                    "kept": .string(SyncFolder.keptText(version.collection, version.kept)),
                    "device": .string(version.device),
                    "keptAt": .int(version.keptAt),
                    "updatedAt": .int(version.updatedAt),
                ])
            })
            #expect(listed == item["expected"], "\(name)")
        }
    }

    @Test func keptChoicesMatchSharedCases() throws {
        // WO-86: Use this → the kept value wins on every computer at the next sync; Dismiss → replaced is gone there, the
        // value unchanged.
        func liveJSON(_ plan: SyncFolder.Plan) -> SyncJSON {
            .object(plan.live.mapValues { items in SyncJSON.array(items.map(\.value)) })
        }
        let cases = try #require(try Self.cases()["keptChoices"]?.array)
        #expect(cases.count >= 6)
        for item in cases {
            let name = item["name"]?.string ?? ""
            let platform = item["platform"]?.string ?? ""
            let device = item["device"]?.string ?? ""
            let now = item["now"]?.int ?? 0
            var snapshot = Self.snapshot(item["snapshot"] ?? .object([:]))
            let state = try Self.entries(item["state"] ?? .object([:]))
            let id = item["choice"]?["id"]?.string ?? ""
            let version = try #require(SyncFolder.keptVersions(state, platform: platform).first(where: { $0.id == id }), "\(name)")
            var dismissals: [String: Int64] = [:]
            if item["choice"]?["kind"]?.string == "use" {
                snapshot = SyncFolder.useKept(version, in: snapshot, platform: platform)
            } else {
                dismissals[id] = item["choice"]?["updatedAt"]?.int ?? version.updatedAt
            }
            // The folder holds what this computer last synced, or (WO-92) what another computer has written since.
            let folder = try Self.entries(item["folder"] ?? item["state"] ?? .object([:]))
            let plan = SyncFolder.plan(snapshot: snapshot, state: state, remotes: [folder], device: device, platform: platform, now: now,
                                       dismissals: dismissals)
            let expected = try #require(item["expected"])
            #expect(liveJSON(plan) == expected["live"], "\(name): live")
            #expect(Self.entriesJSON(plan.entries) == expected["entries"], "\(name): entries")
            #expect(SyncFolder.keptVersions(plan.state, platform: platform).count == Int(expected["kept"]?.int ?? -1), "\(name): kept here")
            // Another computer's next sync.
            let other = try #require(item["other"])
            let otherPlatform = other["platform"]?.string ?? ""
            let otherPlan = SyncFolder.plan(snapshot: Self.snapshot(other["snapshot"] ?? .object([:])),
                                            state: try Self.entries(other["state"] ?? .object([:])), remotes: [plan.entries],
                                            device: other["device"]?.string ?? "", platform: otherPlatform, now: other["now"]?.int ?? 0)
            #expect(liveJSON(otherPlan) == other["expected"]?["live"], "\(name): other's live")
            #expect(SyncFolder.keptVersions(otherPlan.state, platform: otherPlatform).count == Int(other["expected"]?["kept"]?.int ?? -1),
                    "\(name): kept there")
            // The value the chosen version settled on is the same in both files.
            #expect(plan.entries[version.collection]?[version.key]?.value == otherPlan.entries[version.collection]?[version.key]?.value,
                    "\(name): same value")
        }
    }

    @Test func atMostFiftyKeptVersionsAreListedTheRestCounted() {
        var snippets: [String: SyncFolder.Entry] = [:]
        for i in 0..<62 {
            let trigger = String(format: "s%02d", i)
            snippets[trigger] = SyncFolder.Entry(value: SyncFolder.snippetValue(trigger: trigger, expansion: "new"), updatedAt: Int64(1000 + i),
                                                 device: "mac", replaced: .object(["device": .string("win"), "updatedAt": .int(500),
                                                                                   "value": SyncFolder.snippetValue(trigger: trigger, expansion: "old")]))
        }
        let versions = SyncFolder.keptVersions(["snippets": snippets], platform: "macOS")
        #expect(versions.count == 62)
        let (listed, more) = SyncFolder.listedKept(versions)
        #expect(listed.count == SyncFolder.keptListLimit)
        #expect(more == 12)
        // Newest first.
        #expect(listed.first?.key == "s61")
        #expect(listed.last?.key == "s12")
    }

    @Test func deviceNamesAreKeptInTheFileAndReadBack() throws {
        let extra: [String: SyncJSON] = ["future": .int(1)]
        var named = SyncFolder.namingDevice(extra, device: "win-1", name: "  Office-PC \n")
        named = SyncFolder.namingDevice(named, device: "mac-1", name: "Ada’s MacBook Pro")
        named = SyncFolder.namingDevice(named, device: "mac-1", name: "Ada’s MacBook Air")
        named = SyncFolder.namingDevice(named, device: "pc-2", name: "   ")
        #expect(named["future"] == .int(1))
        #expect(extra[SyncFolder.devicesField] == nil)
        let file = try SyncFolder.read(SyncFolder.encode(SyncFolder.File(entries: [:], extra: named))).get()
        #expect(SyncFolder.deviceNames(file.extra) == ["win-1": "Office-PC", "mac-1": "Ada’s MacBook Air"])
        let long = SyncFolder.deviceNames(SyncFolder.namingDevice([:], device: "x", name: String(repeating: "a", count: 100)))
        #expect(long["x"]?.count == SyncFolder.deviceNameLimit)
        #expect(SyncFolder.deviceNames(["devices": .string("nope")]).isEmpty)
    }

    /// An app's profile with everything set. A new field left out here, or in `knownFields`, fails the test below.
    private static let full = AppProfile(id: "1", app: "com.example.mail", name: "Mail", instructions: "Short.", strength: .light,
                                         pressEnter: true, language: "de", layout: .email, modeID: "mode-1")

    @Test func aProfileComesBackWhole() throws {
        for child in Mirror(reflecting: Self.full).children {
            let value = Mirror(reflecting: child.value)
            #expect(value.displayStyle != .optional || value.children.count == 1, "\(child.label ?? "") is set above")
        }
        for platform in ["macOS", "Windows"] {
            let value = SyncFolder.profileValue(Self.full, platform: platform)
            let known = SyncFolder.knownFields("profiles", platform: platform)
            #expect(Set((value.object ?? [:]).keys).subtracting(known).isEmpty)
            let snapshot = ["profiles": SyncFolder.items("profiles", [value])]
            let plan = SyncFolder.plan(snapshot: snapshot, state: [:], remotes: [], device: "mac", platform: platform, now: 1000)
            #expect(plan.live == snapshot)
            let back = try #require(plan.live["profiles"]?.first)
            #expect(SyncFolder.profile(from: back.value, platform: platform, id: "1") == Self.full)
        }
    }

    /// Until 3.23.0 a sync took an app's mode off its profile here, and kept it in the state.
    @Test func aModeThatASyncTookComesBack() throws {
        var lost = Self.full
        lost.modeID = nil
        func snapshot(_ profile: AppProfile) -> SyncFolder.Snapshot {
            ["profiles": SyncFolder.items("profiles", [SyncFolder.profileValue(profile, platform: "macOS")])]
        }
        let state = SyncFolder.plan(snapshot: snapshot(Self.full), state: [:], remotes: [], device: "mac", platform: "macOS", now: 1000).state
        #expect(SyncFolder.restoringModes(snapshot(lost), state: state) == snapshot(Self.full))
        var other = Self.full
        other.modeID = "mode-2"
        #expect(SyncFolder.restoringModes(snapshot(other), state: state) == snapshot(other))
        #expect(SyncFolder.restoringModes(snapshot(lost), state: [:]) == snapshot(lost))
        // Taken off by the speaker afterwards, it's a change like any other.
        let off = SyncFolder.plan(snapshot: snapshot(lost), state: state, remotes: [state], device: "mac", platform: "macOS", now: 2000)
        #expect(off.live == snapshot(lost))
    }

    // MARK: Modes (WO-199)

    /// A mode with everything set. A new field left out here, or in `knownFields`, fails the test below.
    private static let fullMode = CustomMode(id: "MODE-1", name: "Email reply", instruction: "Turn it into an email.", isOn: false,
                                             context: .selection, model: "small-1", modelProvider: "openrouter",
                                             examples: [ModeExample(said: "tell sam yes", wanted: "Hi Sam,\n\nYes.")], starter: "email")

    @Test func aModeComesBackWhole() throws {
        let fields = Mirror(reflecting: Self.fullMode).children
        for child in fields {
            let value = Mirror(reflecting: child.value)
            #expect(value.displayStyle != .optional || value.children.count == 1, "\(child.label ?? "") is set above")
        }
        let value = try #require(SyncFolder.modeValue(Self.fullMode).object)
        #expect(Set(value.keys).subtracting(SyncFolder.knownFields("modes", platform: "macOS")).isEmpty)
        #expect(value.count == fields.count)
        let snapshot = SyncFolder.modeItems([Self.fullMode])
        let there = SyncFolder.plan(snapshot: snapshot, state: [:], remotes: [], device: "win", platform: "Windows", now: 1000)
        #expect(there.live == snapshot)
        let here = SyncFolder.plan(snapshot: SyncFolder.modeItems([]), state: [:], remotes: [there.entries], device: "mac",
                                   platform: "macOS", now: 2000)
        #expect(SyncFolder.modes(from: here.live["modes"] ?? []) == [Self.fullMode])
        #expect(here.changes.added == 1)
    }

    @Test func modeSlotsMatchSharedCases() throws {
        func slots(_ value: SyncJSON?) -> [Int: String] {
            var result: [Int: String] = [:]
            for (slot, id) in value?.object ?? [:] { if let slot = Int(slot) { result[slot] = id.string } }
            return result
        }
        let cases = try #require(try Self.cases()["modeSlots"]?.array)
        #expect(cases.count >= 6)
        for item in cases {
            let name = item["name"]?.string ?? ""
            let after = SyncFolder.modeSlots(slots(item["slots"]), ids: (item["modes"]?.array ?? []).compactMap(\.string),
                                             joined: (item["joined"]?.object ?? [:]).compactMapValues { $0.string })
            #expect(after.slots == slots(item["expected"]?["slots"]), "\(name)")
            #expect(after.cleared == (item["expected"]?["cleared"]?.array ?? []).compactMap { $0.int.map { Int($0) } }, "\(name)")
        }
    }

    @Test func modeTextsMatchSharedCases() throws {
        let cases = try #require(try Self.cases()["modeTexts"]?.array)
        #expect(cases.count >= 5)
        for item in cases {
            let name = item["name"]?.string ?? ""
            let current = item["current"]?.object == nil ? nil : item["current"]
            let version = SyncFolder.KeptVersion(collection: "modes", key: "A-1", name: "Email reply", current: current,
                                                 kept: try #require(item["kept"]), device: "win", keptAt: 1, updatedAt: 2)
            let texts = SyncFolder.keptTexts(version)
            #expect(texts.here == item["expected"]?["here"]?.string, "\(name)")
            #expect(texts.kept == item["expected"]?["kept"]?.string, "\(name)")
        }
    }

    @Test func aKeptModeComesBackUnderItsNameWhileThereIsRoom() {
        var other = Self.fullMode
        other.id = "OTHER"
        var version = SyncFolder.KeptVersion(collection: "modes", key: "MODE-1", name: "Email reply", current: nil,
                                             kept: SyncFolder.modeValue(other), device: "win", keptAt: 1, updatedAt: 2)
        var modes = (1...5).map { CustomMode(id: "M-\($0)", name: $0 == 1 ? "email reply" : "Mode \($0)", instruction: "Do it.") }
        #expect(SyncFolder.hasRoom(version, in: SyncFolder.modeItems(modes)))
        let used = SyncFolder.useKept(version, in: SyncFolder.modeItems(modes), platform: "macOS")
        // Its own ID, whichever mode's version it was, and a name nobody has: Settings would drop a second "Email reply".
        let back = SyncFolder.modes(from: used["modes"] ?? []).last
        #expect(back?.id == "MODE-1")
        #expect(back?.name == "Email reply 2")
        modes.append(CustomMode(id: "M-6", name: "Mode 6", instruction: "Do it."))
        #expect(!SyncFolder.hasRoom(version, in: SyncFolder.modeItems(modes)))
        version.key = "M-6"
        #expect(SyncFolder.hasRoom(version, in: SyncFolder.modeItems(modes)))
    }

    @Test func noSecretGoesIn() {
        #expect(!SyncFolder.collections.contains("apiKeys"))
        #expect(SyncFolder.key("settings", SyncFolder.settingValue(name: "apiKeys", value: "sk-123")) == nil)
    }

    @Test func canonicalTextIsTheSameOnBothPlatforms() {
        let value = SyncJSON.object(["b": .array([.int(1), .bool(true), .null]), "a": .string("x\"y\\z\u{1}é")])
        #expect(SyncFolder.canonical(value) == "{\"a\":\"x\\\"y\\\\z\\u0001é\",\"b\":[1,true,null]}")
    }
}
