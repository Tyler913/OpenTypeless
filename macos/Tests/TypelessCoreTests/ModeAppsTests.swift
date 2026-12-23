import Foundation
import Testing
@testable import TypelessCore

/// Where a mode of the speaker's own runs (WO-170), by `testdata/mode-apps-cases.json`, shared with Windows.
struct ModeAppsTests {
    struct Offered: Decodable {
        let id: String
        let name: String
        let now: String?
    }

    struct Change: Decodable {
        let profile: String
        let changes: Bool
    }

    struct Case: Decodable {
        let name: String
        let mode: String
        let profiles: [AppProfile]
        let apps: [String]
        let shown: [String]
        let more: Int
        let candidates: [Offered]
        let add: Change
        let remove: Change
    }

    struct Mode: Decodable {
        let id: String
        let name: String
        let instruction: String
        let isOn: Bool
    }

    struct File: Decodable {
        let modes: [Mode]
        let cases: [Case]
    }

    @Test func cases() throws {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/mode-apps-cases.json"))
        let file = try JSONDecoder().decode(File.self, from: data)
        let modes = file.modes.map { CustomMode(id: $0.id, name: $0.name, instruction: $0.instruction, isOn: $0.isOn) }
        #expect(!file.cases.isEmpty)
        #expect(ModeApps.shownLimit == 6)
        for item in file.cases {
            let apps = ModeApps.apps(of: item.mode, in: item.profiles)
            #expect(apps.map(\.name) == item.apps, "\(item.name)")
            let shown = ModeApps.shown(apps, limit: ModeApps.shownLimit)
            #expect(shown.apps.map(\.name) == item.shown, "\(item.name)")
            #expect(shown.more == item.more, "\(item.name)")
            let wanted = item.candidates.map { ModeApps.Candidate(id: $0.id, name: $0.name, now: $0.now) }
            #expect(ModeApps.candidates(for: item.mode, in: item.profiles, modes: modes) == wanted, "\(item.name)")

            let added = ModeApps.adding(item.mode, to: item.add.profile, in: item.profiles)
            #expect((added != nil) == item.add.changes, "\(item.name)")
            if let added {
                var expected = try #require(item.profiles.first { $0.id == item.add.profile })
                expected.modeID = item.mode
                #expect(added == expected, "\(item.name)")
            }
            let removed = ModeApps.removing(item.mode, from: item.remove.profile, in: item.profiles)
            #expect((removed != nil) == item.remove.changes, "\(item.name)")
            if let removed {
                var expected = try #require(item.profiles.first { $0.id == item.remove.profile })
                expected.modeID = nil
                #expect(removed == expected, "\(item.name)")
            }
        }
    }
}
