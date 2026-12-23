import Foundation
import Testing
@testable import TypelessCore

/// Which app profile a dictation picks up, what it changes, and how profiles are saved.
@Suite struct AppProfileTests {
    /// testdata/app-profile-cases.json, shared with the Windows tests so both apps agree.
    static func cases() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/app-profile-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    /// A profile decoded the way the settings store decodes it.
    private func decode(_ object: Any) throws -> AppProfile {
        try JSONDecoder().decode(AppProfile.self, from: JSONSerialization.data(withJSONObject: object))
    }

    @Test func matchingFollowsSharedCases() throws {
        for item in try Self.cases()["matching"] as! [[String: Any]] {
            let profiles = (item["apps"] as! [String]).enumerated().map { AppProfile(id: "\($0.offset)", app: $0.element, name: $0.element) }
            let app = item["app"] as? String
            let expected = (item["expected"] as? Int).map(String.init)
            #expect(AppProfile.matching(app, in: profiles)?.id == expected, "\(item)")
        }
    }

    /// The global settings at `strength`, as the app makes them.
    private func globalSettings(_ strength: String, pressEnter: Bool = false, language: String = "",
                        extraInstructions: String = "") -> DictationSettings {
        DictationSettings(polishEnabled: true, pressEnter: pressEnter, language: language, extraInstructions: extraInstructions)
            .withStrength(PolishStrength(rawValue: strength)!)
    }

    @Test func resolutionFollowsSharedCases() throws {
        for item in try Self.cases()["resolution"] as! [[String: Any]] {
            let g = item["global"] as! [String: Any]
            let global = globalSettings(g["strength"] as! String, pressEnter: g["pressEnter"] as! Bool,
                                       language: g["language"] as! String, extraInstructions: g["extraInstructions"] as! String)
            let profile = try (item["profile"] as? [String: Any]).map(decode)
            let resolved = global.applying(profile)
            let e = item["expected"] as! [String: Any]
            let name = item["name"] as! String
            #expect(resolved.effectiveStrength.rawValue == e["strength"] as! String, "\(name)")
            #expect(resolved.polishEnabled == (e["strength"] as! String != "off"), "\(name)")
            #expect(resolved.pressEnter == e["pressEnter"] as! Bool, "\(name)")
            #expect(resolved.language == e["language"] as! String, "\(name)")
            #expect(resolved.extraInstructions == e["extraInstructions"] as! String, "\(name)")
            #expect(resolved.profileID == e["profileID"] as? String, "\(name)")
            #expect(resolved.profileName == e["profileName"] as? String, "\(name)")
        }
    }

    @Test func roundTripsThroughJSON() throws {
        let profiles = [
            AppProfile(id: "A", app: "com.tinyspeck.slackmacgap", name: "Slack", instructions: "Short messages\nNo lists",
                       strength: .off, pressEnter: true, language: "", layout: .natural),
            AppProfile(id: "B", app: "com.apple.mail", name: "Mail"),
            AppProfile(id: "C", app: "olk.exe", name: "Outlook", strength: .light),
        ]
        let data = try JSONEncoder().encode(profiles)
        #expect(try JSONDecoder().decode([AppProfile].self, from: data) == profiles)
        // Unset overrides aren't written, so "follow the global setting" survives as such (and "" stays auto-detect).
        let objects = try JSONSerialization.jsonObject(with: data) as! [[String: Any]]
        #expect(objects[0]["language"] as? String == "")
        #expect(objects[0]["polish"] as? Bool == false)
        #expect(objects[0]["strength"] as? String == "off")
        #expect(objects[0]["layout"] as? String == "natural")
        #expect(objects[1]["polish"] == nil && objects[1]["strength"] == nil && objects[1]["pressEnter"] == nil
                && objects[1]["language"] == nil)
        #expect(objects[1]["layout"] == nil)
        // The switch older versions read goes with the strength: they clean up, at the only strength they know.
        #expect(objects[2]["polish"] as? Bool == true)
        #expect(objects[2]["strength"] as? String == "light")
    }

    /// WO-135: a profile's mode, what runs with it, and how it's saved.
    @Test func modesFollowSharedCases() throws {
        let section = try Self.cases()["modes"] as! [String: Any]
        let modes = try JSONDecoder().decode([CustomMode].self,
                                             from: JSONSerialization.data(withJSONObject: section["available"] as! [Any]))
        for item in section["cases"] as! [[String: Any]] {
            let name = item["name"] as! String
            let profile = try decode(item["profile"]!)
            let choice = profile.modeChoice(in: modes)
            #expect(choice.caseName == item["expected"] as? String, "\(name)")
            #expect(choice.runs?.id == item["runs"] as? String, "\(name)")
            #expect(profile.isEmpty == item["isEmpty"] as? Bool, "\(name)")
            // The dictation key's settings carry the mode, and the same one runs.
            let dictation = globalSettings("standard").applying(profile)
            #expect(dictation.modeID == profile.modeID, "\(name)")
            #expect(dictation.customMode(in: modes)?.id == item["runs"] as? String, "\(name)")
            // Written only when set, and read back the same.
            let data = try JSONEncoder().encode(profile)
            let written = try JSONSerialization.jsonObject(with: data) as! [String: Any]
            #expect((written["modeID"] != nil) == item["saved"] as? Bool, "\(name)")
            #expect(try JSONDecoder().decode(AppProfile.self, from: data) == profile, "\(name)")
        }
        // No profile: the clean-up, whatever modes there are.
        #expect(globalSettings("standard").applying(nil).customMode(in: modes) == nil)
    }

    @Test func summaryFollowsSharedCases() throws {
        // WO-141: under a mode that runs, the summary names what runs; otherwise the clean-up's settings, as before.
        let section = try Self.cases()["summary"] as! [String: Any]
        let modes = try JSONDecoder().decode([CustomMode].self,
                                             from: JSONSerialization.data(withJSONObject: section["available"] as! [Any]))
        let cases = section["cases"] as! [[String: Any]]
        #expect(cases.count >= 6)
        for item in cases {
            let name = item["name"] as! String
            let profile = try decode(item["profile"]!)
            let parts = AppProfileSummary.parts(profile, modes: modes)
            #expect(parts.map(\.key) == item["parts"] as! [String], "\(name)")
            let running = parts.compactMap { part -> String? in
                if case let .mode(mode) = part { return mode.id }
                return nil
            }.first
            #expect(running == item["runs"] as? String, "\(name)")
            // The preferences the mode's prompt gets: the profile's own, trimmed.
            #expect(globalSettings("standard", extraInstructions: "Global").applying(profile).appPreferences
                    == item["appPreferences"] as! String, "\(name)")
        }
        #expect(globalSettings("standard").applying(nil).appPreferences == "")
    }

    /// WO-173: what "Clean-up and layout" says while it's closed, and whether it starts open.
    @Test func cleanUpLineFollowsSharedCases() throws {
        let section = try Self.cases()["cleanUpLine"] as! [String: Any]
        let modes = try JSONDecoder().decode([CustomMode].self,
                                             from: JSONSerialization.data(withJSONObject: section["available"] as! [Any]))
        let cases = section["cases"] as! [[String: Any]]
        #expect(cases.count >= 9)
        for item in cases {
            let name = item["name"] as! String
            let line = AppProfileSummary.cleanUpLine(try decode(item["profile"]!), modes: modes,
                                                     defaultStrength: PolishStrength(rawValue: item["defaultStrength"] as! String)!)
            #expect(line.mode?.id == item["mode"] as? String, "\(name)")
            #expect(line.strength.rawValue == item["strength"] as! String, "\(name)")
            #expect(line.layout?.rawValue == item["layout"] as? String, "\(name)")
            #expect(line.namesLayout == item["namesLayout"] as! Bool, "\(name)")
            #expect(line.startsOpen == item["startsOpen"] as! Bool, "\(name)")
        }
    }

    /// WO-154: the panel's "In Mail: Email reply", only for an app whose profile's mode runs.
    @Test func frontModeFollowsSharedCases() throws {
        let section = try Self.cases()["frontMode"] as! [String: Any]
        let modes = try JSONDecoder().decode([CustomMode].self,
                                             from: JSONSerialization.data(withJSONObject: section["available"] as! [Any]))
        let profiles = try (section["profiles"] as! [Any]).map(decode)
        let cases = section["cases"] as! [[String: Any]]
        #expect(cases.count >= 5)
        for item in cases {
            let name = item["name"] as! String
            let line = AppProfile.frontMode(profiles: profiles, modes: modes, app: item["app"] as? String)
            #expect(line?.appName == item["appName"] as? String, "\(name)")
            #expect(line?.mode.id == item["mode"] as? String, "\(name)")
        }
        #expect(AppProfile.frontMode(profiles: [], modes: modes, app: "com.apple.mail") == nil)
    }

    /// WO-154: the modes the panel's Your modes tile lists, by slot, at most six.
    @Test func panelModesFollowSharedCases() throws {
        let section = try Self.cases()["panelModes"] as! [String: Any]
        for item in section["cases"] as! [[String: Any]] {
            let name = item["name"] as! String
            let modes = try JSONDecoder().decode([CustomMode].self,
                                                 from: JSONSerialization.data(withJSONObject: item["modes"] as! [Any]))
            var slots: [Int: String] = [:]
            for (key, value) in item["slots"] as! [String: String] {
                if let slot = Int(key) { slots[slot] = value }
            }
            let rows = PanelModeList.rows(modes: modes, slots: slots)
            #expect(rows.map(\.id) == item["expected"] as! [String], "\(name)")
            #expect(rows.count <= CustomModes.limit, "\(name)")
        }
    }

    /// WO-160: how many of the listed modes the panel shows by the screen's height, and how many "+ N more" counts.
    @Test func panelShownFollowsSharedCases() throws {
        let section = try Self.cases()["panelShown"] as! [String: Any]
        let cases = section["cases"] as! [[String: Any]]
        #expect(cases.count >= 15)
        for item in cases {
            let count = (item["count"] as! NSNumber).intValue
            let height = (item["screenHeight"] as! NSNumber).doubleValue
            let shown = PanelModeList.shown(count: count, screenHeight: height)
            let name = "\(count) at \(height)"
            #expect(shown.rows == (item["rows"] as! NSNumber).intValue, "\(name)")
            #expect(shown.more == (item["more"] as! NSNumber).intValue, "\(name)")
            #expect(shown.rows + shown.more == count, "\(name)")
        }
    }

    @Test func storedStrengthFollowsSharedCases() throws {
        for item in try Self.cases()["stored"] as! [[String: Any]] {
            let actual = PolishStrength.stored(enabled: item["enabled"] as? Bool, level: item["level"] as? String)
            #expect(actual?.rawValue == item["expected"] as? String, "\(item["name"]!)")
        }
    }

    /// Which strength a dictation gets from the global setting, the recommended settings and the app's profile.
    @Test func strengthsFollowSharedCases() throws {
        for item in try Self.cases()["strengths"] as! [[String: Any]] {
            let app = item["app"] as? String
            let profile = try (item["profile"] as? [String: Any]).map(decode)
            let recommendation = item["recommendations"] as! Bool ? RecommendedApps.category(for: app) : nil
            let resolved = globalSettings(item["global"] as! String).applying(profile, app: app, recommendation: recommendation)
            let name = item["name"] as! String
            #expect(resolved.effectiveStrength.rawValue == item["expected"] as! String, "\(name)")
            #expect(resolved.recommendation?.rawValue == item["recommendation"] as? String, "\(name)")
            // A recommendation never changes Return or the language.
            #expect(resolved.pressEnter == (profile?.pressEnter ?? false) && resolved.language == "", "\(name)")
        }
    }

    /// The same table as the Windows app's: every identifier in the fixture, and no other.
    @Test func recommendedAppsFollowSharedCases() throws {
        let table = try Self.cases()["recommendedApps"] as! [String: String]
        for (app, kind) in table {
            #expect(RecommendedApps.category(for: app)?.rawValue == kind, "\(app)")
        }
        #expect(RecommendedApps.byKey.count == table.count)
        for app in try Self.cases()["notRecommended"] as! [String] {
            #expect(RecommendedApps.category(for: app) == nil, "\(app)")
        }
        #expect(RecommendedApps.category(for: nil) == nil)
        #expect(Set(RecommendedApps.all.map(\.name)).count == RecommendedApps.all.count)
        #expect(AppCategory.chat.strength == .light && AppCategory.code.strength == .light
                && AppCategory.email.strength == .polished)
    }

    @Test func decodesWhatOtherVersionsWrote() throws {
        // A minimal profile, and one with a field this version doesn't know.
        let profiles = try JSONDecoder().decode([AppProfile].self, from: Data(#"""
            [{"id":"X","app":"com.apple.Safari"},{"id":"Y","app":"slack.exe","name":"Slack","pressEnter":true,"url":"x.com"}]
            """#.utf8))
        #expect(profiles.count == 2)
        #expect(profiles[0] == AppProfile(id: "X", app: "com.apple.Safari", name: "com.apple.Safari"))
        #expect(profiles[0].isEmpty)
        #expect(profiles[1].pressEnter == true && profiles[1].name == "Slack" && !profiles[1].isEmpty)
    }

    @Test func listsFollowSharedCases() throws {
        for item in try Self.cases()["lists"] as! [[String: Any]] {
            let name = item["name"] as! String
            let saved = try JSONSerialization.data(withJSONObject: item["saved"]!)
            let profiles = AppProfile.withUniqueIDs(AppProfile.list(from: saved) ?? [])
            #expect(profiles.map(\.app) == item["apps"] as! [String], "\(name)")
            let kept = item["keptIDs"] as! [Any]
            for (profile, id) in zip(profiles, kept) {
                if let id = id as? String { #expect(profile.id == id, "\(name)") } else { #expect(!profile.id.isEmpty, "\(name)") }
            }
            #expect(Set(profiles.map(\.id)).count == profiles.count, "\(name): IDs aren't unique")
        }
    }

    @Test func repairedIDsStayPutOnceSaved() throws {
        let saved = Data(#"[{"app":"slack.exe","name":"Slack"},{"id":"A","app":"code.exe"},{"id":"A","app":"notes.exe"}]"#.utf8)
        // Reading what was saved never makes up an ID by itself; the repair happens once, on load.
        #expect(AppProfile.list(from: saved)?.first?.id == "")
        let loaded = AppProfile.withUniqueIDs(AppProfile.list(from: saved)!)
        // Saved, then read again (as every launch does): the same IDs, and nothing left to repair.
        let reread = AppProfile.list(from: try JSONEncoder().encode(loaded))!
        #expect(reread == loaded)
        #expect(AppProfile.withUniqueIDs(reread) == reread)
        // So an edit and a Remove by ID find the profile they were made for.
        var edited = reread
        let slack = try #require(edited.firstIndex { $0.id == loaded[0].id })
        edited[slack].pressEnter = true
        #expect(edited.filter { $0.pressEnter == true }.map(\.app) == ["slack.exe"])
        #expect(edited.filter { $0.id != loaded[2].id }.map(\.app) == ["slack.exe", "code.exe"])
    }

    @Test func deliveryFollowsSharedCases() throws {
        let global = DictationSettings(polishEnabled: true, pressEnter: false, language: "", extraInstructions: "")
        for item in try Self.cases()["delivery"] as! [[String: Any]] {
            let profiles = (item["profiles"] as! [[String]]).map { AppProfile(id: $0[0], app: $0[1], name: $0[1]) }
            let settings = global.applying(AppProfile.matching(item["started"] as? String, in: profiles))
            #expect(settings.suit(item["delivered"] as? String, in: profiles) == item["expected"] as! Bool, "\(item["name"]!)")
        }
    }

    @Test func transcriptReuseFollowsSharedCases() throws {
        for item in try Self.cases()["reuse"] as! [[String: Any]] {
            let settings = DictationSettings(polishEnabled: true, pressEnter: false, language: item["language"] as! String,
                                             extraInstructions: "")
            let layout = item["sameLayout"] as! Bool ? Chunker.layout : Chunker.layout + 1
            #expect(settings.reusesTranscripts(layout: layout, language: item["saved"] as? String) == item["expected"] as! Bool,
                    "\(item["name"]!)")
        }
        // A record saved before chunk layouts were kept is never reused.
        #expect(!DictationSettings(polishEnabled: true, pressEnter: false, language: "", extraInstructions: "")
            .reusesTranscripts(layout: nil, language: ""))
    }

    @Test func profileInstructionsReachThePromptAfterTheGlobalOnes() {
        let global = DictationSettings(polishEnabled: true, pressEnter: false, language: "", extraInstructions: "Never use bullet lists")
        let resolved = global.applying(AppProfile(app: "com.apple.mail", name: "Mail", instructions: "Use a formal tone"))
        let prompt = Prompts.polishSystemPrompt(vocabulary: [], extraInstructions: resolved.extraInstructions)
        #expect(prompt.hasPrefix(Prompts.basePolishPrompt))
        #expect(prompt.hasSuffix("## Additional preferences from the speaker\nNever use bullet lists\nUse a formal tone"))
        // The app itself is never named to the model.
        #expect(!prompt.contains("Mail") && !prompt.contains("com.apple.mail"))
    }
}
