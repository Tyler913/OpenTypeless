import Foundation
import Testing
@testable import TypelessCore

/// WO-142: the earlier versions a Redo keeps, the same on both platforms (testdata/redo-version-cases.json).
@Suite struct RedoVersionTests {
    static func file() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/redo-version-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    static func version(_ object: Any) -> EarlierVersion {
        let item = object as! [String: Any]
        return EarlierVersion(text: item["text"] as! String, label: item["label"] as! String)
    }

    static func versions(_ object: Any?) -> [EarlierVersion]? {
        (object as? [Any]).map { $0.map(version) }
    }

    /// Text and label, as the cases compare them (scalar by scalar).
    static func shown(_ versions: [EarlierVersion]) -> [[String]] {
        versions.map { version in [version.text.unicodeScalars.map { String($0.value) }.joined(separator: " "), version.label] }
    }

    @Test func push() throws {
        let cases = try Self.file()
        #expect(cases["limit"] as! Int == RedoVersions.limit)
        let items = cases["push"] as! [[String: Any]]
        #expect(items.count >= 6)
        for item in items {
            let name = item["name"] as! String
            let result = RedoVersions.push(Self.version(item["earlier"]!), into: Self.versions(item["versions"])!,
                                           current: item["current"] as? String)
            #expect(Self.shown(result) == Self.shown(Self.versions(item["expected"])!), "\(name)")
        }
    }

    @Test func loadedFromAnOlderVersion() throws {
        for item in try Self.file()["loaded"] as! [[String: Any]] {
            let name = item["name"] as! String
            let result = RedoVersions.loaded(Self.versions(item["versions"]), redoneFrom: item["redoneFrom"] as? String,
                                             label: item["label"] as! String)
            #expect(Self.shown(result) == Self.shown(Self.versions(item["expected"])!), "\(name)")
        }
    }

    @Test func useThisVersion() throws {
        for item in try Self.file()["use"] as! [[String: Any]] {
            let name = item["name"] as! String
            let result = RedoVersions.use(item["index"] as! Int, of: Self.versions(item["versions"])!,
                                          current: Self.version(item["current"]!))
            guard let chosen = item["chosen"] as? [String: Any] else {
                let none = result == nil
                #expect(none, "\(name)")
                continue
            }
            let used = try #require(result, "\(name)")
            #expect(used.chosen == Self.version(chosen), "\(name)")
            #expect(Self.shown(used.versions) == Self.shown(Self.versions(item["expected"])!), "\(name)")
        }
    }

    @Test func foldedAtSixLines() throws {
        let cases = try Self.file()
        #expect(cases["foldedLines"] as! Int == RedoVersions.foldedLines)
        #expect(cases["charactersPerLine"] as! Int == RedoVersions.charactersPerLine)
        for item in cases["folds"] as! [[String: Any]] {
            #expect(RedoVersions.folds(item["text"] as! String) == item["folds"] as! Bool, "\(item["name"] as! String)")
        }
    }

    @Test func keptBeforeARetranscribe() throws {
        let items = try Self.file()["retranscribe"] as! [[String: Any]]
        #expect(items.count >= 4)
        for item in items {
            let name = item["name"] as! String
            let current = Self.version(item["current"]!)
            let transcript = item["newTranscript"] as! String
            let kept = RedoVersions.keptBeforeRetranscribe(current: current.text, newTranscript: transcript)
            #expect(kept == item["kept"] as! Bool, "\(name)")
            let versions = Self.versions(item["versions"])!
            // As FileTranscriber does it: kept with the new transcript as the entry's text.
            let result = kept ? RedoVersions.push(current, into: versions, current: transcript) : versions
            #expect(Self.shown(result) == Self.shown(Self.versions(item["expected"])!), "\(name)")
        }
    }

    /// A retry that comes to nothing leaves a finished entry as it was, and one that comes to the same text keeps no copy.
    @Test func retryKeepsTheText() throws {
        let file = try Self.file()
        for item in file["throughRetry"] as! [[String: Any]] {
            let kept = RedoVersions.keptThroughRetry(finished: item["finished"] as! Bool, current: item["current"] as! String)
            #expect(kept == item["kept"] as! Bool, "\(item["name"]!)")
        }
        for item in file["without"] as! [[String: Any]] {
            let result = RedoVersions.without(item["current"] as! String, in: Self.versions(item["versions"]))
            #expect(result?.isEmpty != true)
            #expect(Self.shown(result ?? []) == Self.shown(Self.versions(item["expected"])!), "\(item["name"]!)")
        }
    }

    @Test func aModesTextIsVersionOneAfterARetranscribe() throws {
        // A file run as a mode, then transcribed again: the mode's text is version 1, and Use this version puts it back
        // with the mode's fields, so its chip shows again.
        let notes = EarlierVersion(text: "Meeting notes\n- Budget approved", label: "Meeting notes",
                                   at: Date(timeIntervalSince1970: 1_798_000_000), polishedText: "Meeting notes\n- Budget approved",
                                   mode: CustomModes.recordMode, customModeName: "Meeting notes", customModeID: "mode-notes")
        let transcript = "so the budget is approved"
        #expect(RedoVersions.keptBeforeRetranscribe(current: notes.text, newTranscript: transcript))
        let versions = RedoVersions.push(notes, into: [], current: transcript)
        #expect(versions == [notes])
        let asSaid = EarlierVersion(text: transcript, label: "As said", at: Date(timeIntervalSince1970: 1_798_003_600))
        let used = try #require(RedoVersions.use(0, of: versions, current: asSaid))
        #expect(used.chosen == notes)
        #expect(used.chosen.mode == CustomModes.recordMode)
        #expect(used.chosen.customModeName == "Meeting notes")
        #expect(used.versions == [asSaid])
    }

    @Test func unfoldedByTimeAndText() throws {
        let formatter = ISO8601DateFormatter()
        func dated(_ object: Any?) -> EarlierVersion {
            let item = object as! [String: Any]
            let at = (item["at"] as? String).flatMap { formatter.date(from: $0) }
            return EarlierVersion(text: item["text"] as! String, label: "", at: at)
        }
        for item in try Self.file()["unfold"] as! [[String: Any]] {
            let same = RedoVersions.unfoldKey(dated(item["a"])) == RedoVersions.unfoldKey(dated(item["b"]))
            #expect(same == item["same"] as! Bool, "\(item["name"] as! String)")
        }
    }

    /// WO-164: how History draws a version, from one walk, the same as Windows'.
    @Test func displayedFromOneWalk() throws {
        let formatter = ISO8601DateFormatter()
        let items = try Self.file()["display"] as! [[String: Any]]
        #expect(items.count >= 8)
        var keys: Set<String> = []
        for item in items {
            let name = item["name"] as! String
            let text = String(repeating: item["unit"] as! String, count: item["times"] as! Int)
            let at = (item["at"] as? String).flatMap { formatter.date(from: $0) }
            let version = EarlierVersion(text: text, label: "", at: at)
            let display = RedoVersions.display(version)
            #expect(display.key == item["key"] as! String, "\(name): \(display.key)")
            #expect(display.folds == item["folds"] as! Bool, "\(name)")
            #expect(display.scrolls == item["scrolls"] as! Bool, "\(name)")
            #expect(display.preview.count == item["previewLength"] as! Int, "\(name)")
            // The same as the walks it replaces, and a prefix of the text.
            #expect(RedoVersions.folds(text) == display.folds, "\(name)")
            #expect(RedoVersions.scrolls(text) == display.scrolls, "\(name)")
            #expect(text.hasPrefix(display.preview), "\(name)")
            keys.insert(display.key)
        }
        // Every case's key is its own: the same text at two times, and the same time with another text, are two.
        #expect(keys.count == items.count)
    }

    @Test func aPreviewIsBounded() {
        let bound = (RedoVersions.foldedLines + 1) * RedoVersions.charactersPerLine
        let texts = [String(repeating: "x", count: 60_000), String(repeating: "line\n", count: 10_000),
                     String(repeating: String(repeating: "y", count: 71) + "\n", count: 900),
                     String(repeating: "会议", count: 30_000), "", "\n\n\n"]
        for text in texts {
            let display = RedoVersions.display(EarlierVersion(text: text, label: ""))
            #expect(display.preview.count <= bound)
            #expect(text.hasPrefix(display.preview))
        }
    }

    @Test func scrollsPastSixteenLines() throws {
        let cases = try Self.file()
        #expect(cases["scrollLines"] as! Int == RedoVersions.scrollLines)
        for item in cases["scrolls"] as! [[String: Any]] {
            #expect(RedoVersions.scrolls(item["text"] as! String) == item["scrolls"] as! Bool, "\(item["name"] as! String)")
        }
    }

    @Test func labels() {
        let german = TranslationTarget(.german)
        inLanguage(.en) {
            #expect(RedoVersions.label(modeName: " Email reply ", translation: german, asSaid: false, strength: .standard) == "Email reply")
            #expect(RedoVersions.label(modeName: nil, translation: german, asSaid: false, strength: .standard)
                    == "Translated · " + german.localizedName())
            #expect(RedoVersions.label(modeName: nil, translation: nil, asSaid: true, strength: .standard) == "As said")
            #expect(RedoVersions.label(modeName: "  ", translation: nil, asSaid: false, strength: .off) == "As said")
            #expect(RedoVersions.label(modeName: nil, translation: nil, asSaid: false, strength: .standard) == "Clean-up · Standard")
            #expect(RedoVersions.label(modeName: nil, translation: nil, asSaid: false, strength: .polished) == "Clean-up · Polished")
        }
    }

    @Test func aVersionRoundTripsThroughJSON() throws {
        let version = EarlierVersion(text: "Hi Sam,", label: "Email reply", at: Date(timeIntervalSince1970: 1_798_000_000),
                                     polishedText: "Hi Sam,", mode: CustomModes.recordMode, customModeName: "Email reply",
                                     customModeID: "snapshot-mode-email")
        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601
        let data = try encoder.encode(version)
        let json = String(decoding: data, as: UTF8.self)
        #expect(json.contains("\"customModeID\""))
        #expect(!json.contains("insertedText"))
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        #expect(try decoder.decode(EarlierVersion.self, from: data) == version)
        // One an older version kept: only its text and label.
        let bare = try decoder.decode(EarlierVersion.self, from: Data(#"{"text":"A","label":"Before the redo"}"#.utf8))
        #expect(bare.text == "A" && bare.at == nil && bare.polishedText == nil)
    }
}
