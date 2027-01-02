import Foundation
import Testing
@testable import TypelessCore

/// The copies of the settings the app keeps by itself: when, and which go (testdata/settings-backup-cases.json, shared with
/// the Windows tests), and the files themselves.
@Suite struct SettingsBackupTests {
    private static func cases(_ section: String) throws -> [[String: Any]] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/settings-backup-cases.json"))
        let all = try JSONSerialization.jsonObject(with: data) as! [String: Any]
        return try #require(all[section] as? [[String: Any]])
    }

    @Test func stampsAsTheSharedCasesSay() throws {
        for item in try Self.cases("stamps") {
            let name = item["name"] as! String
            #expect(SettingsBackup.stamp(of: name) == item["stamp"] as? String, "\(name)")
            if let stamp = item["stamp"] as? String { #expect(SettingsBackup.name(stamp) == name) }
        }
    }

    @Test func dueAsTheSharedCasesSay() throws {
        for item in try Self.cases("due") {
            let names = (item["copies"] as! [String]).map(SettingsBackup.name), now = item["now"] as! String
            #expect(SettingsBackup.isDue(names, now: now, beforeUpdate: item["beforeUpdate"] as? Bool ?? false) == item["due"] as! Bool,
                    "\(item["name"]!)")
            #expect(SettingsBackup.last(names, now: now) == (item["last"] as? String).map(SettingsBackup.name), "\(item["name"]!)")
        }
    }

    @Test func entriesAndWorthAsTheSharedCasesSay() throws {
        for item in try Self.cases("entries") {
            #expect(SettingsBackup.entries(item["settings"] as! [String: Any]) == item["entries"] as! Int, "\(item["name"]!)")
        }
        for item in try Self.cases("worth") {
            let worth = SettingsBackup.isWorthIt(entries: item["entries"] as! Int, others: (item["others"] as! [Any]).map { $0 as? Int })
            #expect(worth == item["worth"] as! Bool, "\(item["name"]!)")
        }
    }

    @Test func droppedAsTheSharedCasesSay() throws {
        for item in try Self.cases("dropped") {
            let copies = (item["copies"] as! [[Any]]).map {
                SettingsBackup.Copy(name: SettingsBackup.name($0[0] as! String), entries: $0[1] as? Int)
            }
            let dropped = SettingsBackup.dropped(copies, now: item["now"] as! String)
            #expect(dropped == (item["dropped"] as! [String]).map(SettingsBackup.name), "\(item["name"]!)")
        }
    }

    // MARK: The files

    private static func file(_ words: [String], sounds: Bool = true) -> Data {
        SettingsTransfer.export(["vocabulary": words.joined(separator: ", "), "playSounds": sounds, "apiKeys": ["openai": "sk-secret"]],
                                platform: "macOS", appVersion: "4.13.0")
    }

    private static func copy(to folder: URL, now: String, beforeUpdate: Bool = false, _ data: Data?) throws -> SettingsBackup.Outcome {
        try SettingsBackup.copy(to: folder, now: now, beforeUpdate: beforeUpdate) { data }
    }

    private static func inFolder(_ test: (URL) throws -> Void) throws {
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent("SettingsBackup-\(UUID().uuidString)/backups")
        defer { try? FileManager.default.removeItem(at: folder.deletingLastPathComponent()) }
        try test(folder)
    }

    private static func names(_ folder: URL) throws -> [String] { try FileManager.default.contentsOfDirectory(atPath: folder.path).sorted() }

    @Test func aCopyADayWhenSomethingChangedAndBeforeAnUpdate() throws {
        try Self.inFolder { folder in
            func copy(_ now: String, _ words: [String], beforeUpdate: Bool = false) throws -> SettingsBackup.Outcome {
                try Self.copy(to: folder, now: now, beforeUpdate: beforeUpdate, Self.file(words))
            }
            #expect(try copy("2027-01-01-090000", ["Ada"]) == .copied("settings-2027-01-01-090000.json"))
            #expect(try copy("2027-01-01-100000", ["Ada", "Bo"]) == .notDue)
            #expect(try copy("2027-01-01-110000", ["Ada"], beforeUpdate: true) == .unchanged)
            #expect(try copy("2027-01-01-120000", ["Ada", "Bo"], beforeUpdate: true) == .copied("settings-2027-01-01-120000.json"))
            #expect(try copy("2027-01-02-090000", ["Ada", "Bo"]) == .unchanged)
            #expect(try copy("2027-01-03-090000", ["Ada", "Bo", "Cy"]) == .copied("settings-2027-01-03-090000.json"))
            #expect(try Self.names(folder).count == 3)

            // What Import reads: everything that was set, and no key.
            let data = try Data(contentsOf: folder.appendingPathComponent("settings-2027-01-03-090000.json"))
            let plan = try SettingsTransfer.read(data, platform: "macOS")
            #expect(plan.values["vocabulary"] as? String == "Ada, Bo, Cy" && plan.values["playSounds"] as? Bool == true)
            #expect(plan.values.count == 2 && plan.skipped.isEmpty)
            #expect(!String(decoding: data, as: UTF8.self).contains("sk-secret"))
        }
    }

    @Test func settingsThatWereLostDontPushOutTheGoodCopy() throws {
        try Self.inFolder { folder in
            let good = (1...40).map { "word\($0)" }
            _ = try Self.copy(to: folder, now: "2027-01-01-090000", Self.file(good))
            // Nothing but the defaults, however often a switch changes.
            #expect(try Self.copy(to: folder, now: "2027-01-02-090000", Self.file([], sounds: false)) == .nothing)
            // Stand-ins aren't given at all.
            #expect(try Self.copy(to: folder, now: "2027-01-02-100000", nil) == .nothing)
            // The user starts over, and changes something each day for two weeks.
            for day in 3...16 {
                let now = "2027-01-\(day < 10 ? "0" : "")\(day)-090000"
                _ = try Self.copy(to: folder, now: now, Self.file((1...day).map { "new\($0)" }))
            }
            let names = try Self.names(folder)
            #expect(names.count == SettingsBackup.limit && names.first == "settings-2027-01-01-090000.json")
            #expect(names.last == "settings-2027-01-16-090000.json")
        }
    }

    @Test func otherFilesStayAndADamagedCopyIsNoReasonToStop() throws {
        try Self.inFolder { folder in
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try Data("mine".utf8).write(to: folder.appendingPathComponent("notes.txt"))
            try Data("{".utf8).write(to: folder.appendingPathComponent("settings-2026-12-01-090000.json"))
            for day in 1...9 {
                let now = "2027-01-0\(day)-090000"
                #expect(try Self.copy(to: folder, now: now, Self.file((0...day).map { "w\($0)" }))
                        == .copied(SettingsBackup.name(now)))
            }
            let names = try Self.names(folder)
            #expect(names.count == SettingsBackup.limit + 1 && names.contains("notes.txt") && !names.contains("settings-2026-12-01-090000.json"))
        }
        // A folder that can't be made: thrown, for the log.
        let file = FileManager.default.temporaryDirectory.appendingPathComponent("SettingsBackup-\(UUID().uuidString)")
        try Data().write(to: file)
        defer { try? FileManager.default.removeItem(at: file) }
        #expect(throws: (any Error).self) {
            try Self.copy(to: file.appendingPathComponent("backups"), now: "2027-01-01-090000", Self.file(["Ada"]))
        }
    }
}
