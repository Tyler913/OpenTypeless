import Foundation
import Testing
@testable import TypelessCore

/// opentypeless:// links, "Redo last dictation", "Undo last insertion" and the settings file, against the cases the
/// Windows tests read too.
@Suite struct AutomationTests {
    private static func cases(_ name: String) throws -> [[String: Any]] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/\(name)"))
        let file = try JSONSerialization.jsonObject(with: data) as! [String: Any]
        return file["cases"] as! [[String: Any]]
    }

    private static func expectedLink(_ value: Any) -> AppLink? {
        if let word = value as? String {
            switch word {
            case "start": return .start
            case "toggle": return .toggle
            case "stop": return .stop
            case "cancel": return .cancel
            case "pasteLast": return .pasteLast
            case "undoLast": return .undoLast
            case "scratchpad": return .scratchpad
            case "settings": return .settings
            default: return nil
            }
        }
        guard let redo = (value as? [String: Any])?["redo"] as? [String: String] else { return nil }
        if let level = redo["cleanUp"], let strength = PolishStrength(rawValue: level) { return .redoLast(.cleanUp(strength)) }
        if let language = redo["translate"], let target = TranslationTarget(language) { return .redoLast(.translate(target)) }
        if let mode = redo["mode"] { return .redoLast(.mode(mode)) }
        return nil
    }

    /// WO-136: the mode a redo's choice runs, by ID or by name, only while it's on.
    @Test func redoModeLookupMatchesSharedCases() throws {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/app-link-cases.json"))
        let file = try JSONSerialization.jsonObject(with: data) as! [String: Any]
        let section = file["modeLookup"] as! [String: Any]
        let modes = try JSONDecoder().decode([CustomMode].self,
                                             from: JSONSerialization.data(withJSONObject: section["modes"] as! [Any]))
        let cases = section["cases"] as! [[String: Any]]
        #expect(cases.count >= 6)
        for item in cases {
            let choice = RedoChoice.mode(item["key"] as! String)
            #expect(choice.customMode(in: modes)?.id == item["expected"] as? String, "\(item["name"] as! String)")
            #expect(choice.usesCleanUpModel)
            #expect(!choice.isTranslation)
            #expect(choice.translationTarget == nil)
        }
        #expect(RedoChoice.cleanUp(.light).customMode(in: modes) == nil)
        #expect(RedoChoice.mode("M1").modeKey == "M1")
        #expect(RedoChoice.cleanUp(.light).modeKey == nil)
    }

    @Test func linksMatchSharedCases() throws {
        let cases = try Self.cases("app-link-cases.json")
        #expect(cases.count >= 20)
        for item in cases {
            let link = item["link"] as! String
            let raw = item["expected"]!
            let expected = raw is NSNull ? nil : Self.expectedLink(raw)
            if !(raw is NSNull) { #expect(expected != nil, "\(link): unknown expectation") }
            let parsed = AppLink(link)
            #expect(parsed == expected, "\(link)")
            #expect((parsed?.opensMicrophone ?? false) == (item["opensMicrophone"] as! Bool), "\(link)")
            #expect((parsed?.needsPermission ?? false) == (item["needsPermission"] as! Bool), "\(link)")
        }
    }

    @Test func everyExampleLinkIsRead() {
        for example in AppLink.examples { #expect(AppLink(example) != nil, "\(example)") }
    }

    @Test func aLinkPastTheLimitIsNothing() {
        #expect(AppLink("opentypeless://start?" + String(repeating: "a", count: 2000)) == nil)
    }

    @Test func onlyThePlainTranscriptNeedsNoRequest() {
        #expect(!RedoChoice.cleanUp(.off).usesCleanUpModel)
        #expect(RedoChoice.cleanUp(.light).usesCleanUpModel)
        #expect(RedoChoice.translate(TranslationTarget(.english)).usesCleanUpModel)
    }

    @Test func undoMatchesSharedCases() throws {
        let cases = try Self.cases("insertion-undo-cases.json")
        #expect(cases.count >= 10)
        for item in cases {
            let name = item["name"] as! String
            let last = (item["last"] as? [String: Any]).map {
                InsertionUndo.Insertion(text: $0["text"] as! String, app: $0["app"] as! String, at: ($0["at"] as! NSNumber).doubleValue)
            }
            let verdict = InsertionUndo.check(last, frontApp: item["frontApp"] as? String,
                                              now: (item["now"] as! NSNumber).doubleValue,
                                              textBeforeCursor: item["textBeforeCursor"] as? String)
            #expect(verdict.rawValue == item["expected"] as! String, "\(name)")
        }
    }

    @Test func redoTakesTheNewestFinishedDictation() {
        func entry(_ kind: HistoryPruning.Kind, text: Bool = true, command: Bool = false, file: Bool = false) -> LastDictation.Entry {
            LastDictation.Entry(kind: kind, hasText: text, hasAudio: true, isCommand: command, isFile: file)
        }
        #expect(LastDictation.redoable([entry(.finished), entry(.finished)]) == 0)
        #expect(LastDictation.redoable([entry(.inProgress), entry(.failed), entry(.cancelled), entry(.finished)]) == 3)
        #expect(LastDictation.redoable([entry(.finished, command: true), entry(.finished, file: true), entry(.finished)]) == 2)
        #expect(LastDictation.redoable([entry(.finished, text: false), entry(.failed)]) == nil)
        #expect(LastDictation.redoable([]) == nil)
    }

    @Test func settingsFilesMatchSharedCases() throws {
        let cases = try Self.cases("settings-transfer-cases.json")
        #expect(cases.count >= 6)
        for item in cases {
            let name = item["name"] as! String
            let data = try JSONSerialization.data(withJSONObject: item["file"]!)
            let expected = item["expected"] as! [String: Any]
            if expected["error"] != nil {
                #expect(throws: SettingsTransfer.ReadError.notSettings, "\(name)") {
                    _ = try SettingsTransfer.read(data, platform: item["platform"] as! String)
                }
                continue
            }
            let plan = try SettingsTransfer.read(data, platform: item["platform"] as! String)
            #expect(plan.values.keys.sorted() == expected["values"] as! [String], "\(name)")
            #expect(plan.skipped == expected["skipped"] as! [String], "\(name)")
            #expect(plan.otherPlatform == expected["otherPlatform"] as! Bool, "\(name)")
            // WO-124: the custom modes taken, by name, and how many were left out.
            #expect(plan.droppedModes == (expected["droppedModes"] as? Int ?? 0), "\(name)")
            if let keptModes = expected["keptModes"] as? [String] {
                let taken = (plan.values["customModes"] as? [[String: Any]] ?? []).compactMap { $0["name"] as? String }
                #expect(taken == keptModes, "\(name)")
            }
            // WO-166: the text the modes are saved as, and the same once more through a file.
            if let savedModes = expected["savedModes"] as? String {
                let provider = try #require(ProviderID(rawValue: plan.values["polishProvider"] as? String ?? ""))
                let taken = CustomModes.decode(try JSONSerialization.data(withJSONObject: plan.values["customModes"] ?? [Any]())).modes
                let saved = CustomModes.encode(CustomModes.withModelProviders(taken, provider: provider))
                #expect(String(decoding: saved, as: UTF8.self) == savedModes, "\(name)")
                var values = plan.values
                values["customModes"] = try JSONSerialization.jsonObject(with: saved)
                let platform = item["platform"] as! String
                let exported = SettingsTransfer.export(values, platform: platform, appVersion: "3.22.0",
                                                       date: Date(timeIntervalSince1970: 0))
                let second = try SettingsTransfer.read(exported, platform: platform)
                let again = CustomModes.decode(try JSONSerialization.data(withJSONObject: second.values["customModes"] ?? [Any]())).modes
                #expect(String(decoding: CustomModes.encode(again), as: UTF8.self) == savedModes, "\(name)")
            }
            // WO-196: the words to always get right.
            if let starred = expected["starred"] as? [String] {
                #expect(plan.values["starredVocabulary"] as? [String] == starred, "\(name)")
            }
            // WO-135: what each imported profile's mode runs, given the modes the file brings.
            if let profileModes = expected["profileModes"] as? [String] {
                let modes = CustomModes.decode(try? JSONSerialization.data(withJSONObject: plan.values["customModes"] ?? [Any]())).modes
                let profiles = try AppProfile.list(from: JSONSerialization.data(withJSONObject: plan.values["appProfiles"] ?? [Any]())) ?? []
                #expect(profiles.map { $0.modeChoice(in: modes).caseName } == profileModes, "\(name)")
            }
        }
    }

    @Test func anExportedFileReadsBack() throws {
        let values: [String: Any] = ["playSounds": false, "maxRecordingMinutes": 30, "polishModel": "m", "apiKeys": ["a": "b"],
                                     "snippets": [["trigger": "sig", "expansion": "Best, Ada"]], "hotkeyV2": ["keyCode": 63],
                                     "spendLimit": "ten"]
        let data = SettingsTransfer.export(values, platform: "macOS", appVersion: "2.11.0", date: Date(timeIntervalSince1970: 0))
        let file = try #require(try JSONSerialization.jsonObject(with: data) as? [String: Any])
        #expect(file["exported"] as? String == "1970-01-01T00:00:00Z")
        let plan = try SettingsTransfer.read(data, platform: "macOS")
        // Never an API key, and nothing of the wrong kind.
        #expect(plan.values.keys.sorted() == ["hotkeyV2", "maxRecordingMinutes", "playSounds", "polishModel", "snippets"])
        #expect(plan.values["playSounds"] as? Bool == false)
        #expect(plan.skipped.isEmpty)
        #expect(!plan.otherPlatform)
        #expect(try SettingsTransfer.read(data, platform: "Windows").values["hotkeyV2"] == nil)
    }

    @Test func notJSONIsNotSettings() {
        #expect(throws: SettingsTransfer.ReadError.notSettings) { _ = try SettingsTransfer.read(Data("nope".utf8), platform: "macOS") }
    }

    @Test func aLinkStartIsHandsFree() {
        var session = DictationSession()
        #expect(session.startRequested() == [.startRecording])
        session.began(pressedAt: 10)
        #expect(session.handsFree)
        // Another start while it records does nothing; the hotkey finishes it, as in any hands-free recording.
        #expect(session.startRequested().isEmpty)
        #expect(session.hotkeyDown() == [.finishRecording])
        session.ended()
        // The hotkey's own recording isn't hands-free until it's tapped.
        _ = session.hotkeyDown()
        session.began(pressedAt: 20)
        #expect(!session.handsFree)
    }

    @Test func aLinkStartThatNeverBeganLeavesTheNextHotkeyAlone() {
        var session = DictationSession()
        _ = session.startRequested()
        // The microphone failed: the recording never began, and the next one comes from the hotkey.
        _ = session.hotkeyDown()
        session.began(pressedAt: 5)
        #expect(!session.handsFree)
    }
}
