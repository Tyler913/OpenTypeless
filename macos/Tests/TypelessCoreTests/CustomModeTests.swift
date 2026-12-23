import Foundation
import Testing
@testable import TypelessCore

/// WO-124: the speaker's own modes and their request, the same on both platforms (testdata/custom-mode-cases.json and
/// testdata/custom-mode-prompt-cases.json).
@Suite struct CustomModeTests {
    static func file(_ name: String) throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/" + name))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    /// A mode as the cases write it.
    static func mode(_ object: Any) -> CustomMode {
        let item = object as! [String: Any]
        return CustomMode(id: item["id"] as! String, name: item["name"] as! String, instruction: item["instruction"] as! String,
                          isOn: item["isOn"] as! Bool)
    }

    @Test func limits() throws {
        let cases = try Self.file("custom-mode-cases.json")
        #expect(cases["limit"] as! Int == CustomModes.limit)
        #expect(cases["nameLimit"] as! Int == CustomModes.nameLimit)
        #expect(cases["instructionLimit"] as! Int == CustomModes.instructionLimit)
        #expect(cases["badgeLimit"] as! Int == CustomModes.badgeLimit)
        #expect(cases["badgeWordMinimum"] as! Int == CustomModes.badgeWordMinimum)
        #expect(cases["recordMode"] as! String == CustomModes.recordMode)
        #expect(CustomModes.isCustom(mode: "custom"))
        #expect(!CustomModes.isCustom(mode: nil) && !CustomModes.isCustom(mode: "ask"))
        #expect(HistoryKind.of(mode: CustomModes.recordMode, isFile: false) == .dictation)
    }

    @Test func validation() throws {
        let cases = try Self.file("custom-mode-cases.json")["validate"] as! [[String: Any]]
        #expect(!cases.isEmpty)
        for item in cases {
            let name = item["name"] as! String
            let existing = (item["existing"] as! [Any]).map(Self.mode)
            let editing = item["editing"] as? String
            let problem = CustomModes.validate(name: item["modeName"] as! String, instruction: item["instruction"] as! String,
                                               existing: existing, editing: editing)
            #expect(problem?.rawValue == item["problem"] as? String, "\(name)")
            if let trimmed = item["trimmedName"] as? String {
                #expect(CustomModes.trimmedName(item["modeName"] as! String) == trimmed, "\(name)")
            }
            if let trimmed = item["trimmedInstruction"] as? String {
                #expect(CustomModes.trimmedInstruction(item["instruction"] as! String) == trimmed, "\(name)")
            }
        }
        for problem in CustomModes.Problem.allCases { #expect(!problem.message.isEmpty) }
    }

    /// WO-177: an editor's fields, each kept by itself (custom-mode-cases.json "editing"), what waits as a draft, and what
    /// the page says as the editor is left.
    @Test func anEditorsFieldsAreKeptEachByItself() throws {
        let cases = try Self.file("custom-mode-cases.json")
        let mode = CustomMode(id: "mail", name: "Email reply", instruction: "Reply as an email.", model: "own", modelProvider: "groq")
        let existing = [mode, CustomMode(id: "notes", name: "Notes", instruction: "Take notes.")]
        func text(_ object: Any?) -> String {
            if let letters = object as? Int { return String(repeating: "a", count: letters) }
            return object as? String ?? ""
        }
        for item in cases["editing"] as! [[String: Any]] {
            let label = item["name"] as! String
            let name = item["modeName"] as! String, instruction = text(item["instruction"])
            let edit = CustomModes.edited(mode, name: name, instruction: instruction, existing: existing)
            var expected = mode
            expected.name = item["keptName"] as! String
            expected.instruction = text(item["keptInstruction"])
            #expect(edit.mode == expected, "\(label)")
            #expect(edit.nameProblem?.rawValue == item["nameProblem"] as? String, "\(label)")
            #expect(edit.instructionProblem?.rawValue == item["instructionProblem"] as? String, "\(label)")
            // What's kept is always a mode Settings takes.
            #expect(CustomModes.validate(name: edit.mode.name, instruction: edit.mode.instruction, existing: existing, editing: mode.id) == nil)
            var drafts = ModeDrafts()
            drafts.note(edit, name: name, instruction: instruction)
            #expect(drafts.draft(of: mode.id)?.name == (edit.nameProblem == nil ? nil : name), "\(label)")
            #expect(drafts.draft(of: mode.id)?.instruction == (edit.instructionProblem == nil ? nil : instruction), "\(label)")
            let noted = drafts
            let line = inLanguage(.en) { noted.keptLine(mode) }
            #expect(line == item["line"] as? String, "\(label)")
            // Made valid, nothing waits any more.
            let valid = CustomModes.edited(mode, name: "Mail", instruction: "Write.", existing: existing)
            drafts.note(valid, name: "Mail", instruction: "Write.")
            #expect(drafts == ModeDrafts())
            #expect(drafts.keptLine(mode) == nil)
        }
        // The editor's counters count as Windows' do.
        for item in cases["characterCounts"] as! [[String: Any]] {
            #expect((item["text"] as! String).count == item["count"] as! Int)
        }
    }

    @Test func aModeOnAFile() throws {
        let cases = try Self.file("custom-mode-cases.json")
        #expect(cases["fileTranscriptLimit"] as! Int == CustomModes.fileTranscriptLimit)
        #expect(cases["fileTokenLimit"] as! Int == CustomModes.fileTokenLimit)
        for item in cases["fileTranscripts"] as! [[String: Any]] {
            let name = item["name"] as! String
            let text = (item["before"] as! String) + String(repeating: item["unit"] as! String, count: item["count"] as! Int)
                + (item["after"] as! String)
            #expect(CustomModes.tokenEstimate(text) == item["tokenEstimate"] as! Int, "\(name)")
            #expect(CustomModes.fitsFile(text) == item["fits"] as! Bool, "\(name)")
        }
        // Its answer is capped as any mode's is.
        #expect(CustomModePrompt.maxTokens(transcript: String(repeating: "a", count: CustomModes.fileTranscriptLimit)) == 8_192)
        // WO-149: a mode's request's whole cap follows the answer it may write.
        for item in cases["modeTimeout"] as! [[String: Any]] {
            let name = item["name"] as! String
            let text = String(repeating: item["unit"] as! String, count: item["count"] as! Int)
            #expect(CustomModePrompt.maxTokens(transcript: text) == item["maxTokens"] as! Int, "\(name)")
            let seconds = (item["seconds"] as! NSNumber).doubleValue
            #expect(abs(CustomModes.totalTimeout(transcript: text) - seconds) < 1e-9, "\(name)")
        }
        // Never less than the clean-up's own cap.
        for count in [1, 20, 400, 700, 1_000, 2_000, 5_000, 60_000, 200_000] {
            let text = String(repeating: "a", count: count)
            #expect(CustomModes.totalTimeout(transcript: text) >= APIClient.polishTimeout(for: text), "\(count)")
            #expect(CustomModes.totalTimeout(transcript: text) <= 300)
        }
    }

    @Test func aModeStartedAheadOfTime() throws {
        let cases = try Self.file("custom-mode-cases.json")
        func speculation(_ object: Any) -> ModeSpeculation {
            let item = object as! [String: Any]
            return ModeSpeculation(transcript: item["transcript"] as! String, modeID: item["modeID"] as? String,
                                   instruction: item["instruction"] as! String, translation: item["translation"] as? String,
                                   context: item["context"] as? String ?? "", model: item["model"] as? String ?? "")
        }
        let items = cases["speculation"] as! [[String: Any]]
        #expect(items.count >= 6)
        for item in items {
            let name = item["name"] as! String
            let reuses = ModeSpeculation.reuses(speculated: speculation(item["speculated"]!), released: speculation(item["released"]!))
            #expect(reuses == item["reuses"] as! Bool, "\(name)")
            // WO-148: with the state release finds it in, whether it's taken over.
            if let stateName = item["state"] as? String {
                let state = try #require(SpeculationState(rawValue: stateName))
                let adopts = ModeSpeculation.adopts(speculated: speculation(item["speculated"]!), released: speculation(item["released"]!),
                                                    state: state)
                #expect(adopts == item["adopts"] as! Bool, "\(name)")
            }
        }
        #expect(items.filter { $0["state"] is String && $0["reuses"] as! Bool }.count == 4)
        #expect(cases["speculationLimit"] as! Int == CustomModes.speculationLimit)
        for item in cases["speculationSpend"] as! [[String: Any]] {
            let month = item["spend"] as? [String: Any]
            let spend = month.map { (spent: ($0["spent"] as! NSNumber).doubleValue, limit: ($0["limit"] as! NSNumber).doubleValue) }
            let started = item["started"] as? Int ?? 0
            // WO-157: absent, the context is in (a mode with none).
            let ready = item["contextReady"] as? Bool ?? true
            #expect(CustomModes.speculates(spend: spend, started: started, contextReady: ready) == item["speculates"] as! Bool,
                    "\(item["name"] as! String)")
        }
        let waiting = (cases["speculationSpend"] as! [[String: Any]]).filter { $0["contextReady"] as? Bool == false }
        #expect(!waiting.isEmpty)
    }

    /// WO-158: a mode's request's first-token deadline follows its prompt (custom-mode-cases.json "modeFirstToken").
    @Test func aModesFirstTokenDeadline() throws {
        let cases = try Self.file("custom-mode-cases.json")["modeFirstToken"] as! [[String: Any]]
        #expect(cases.count >= 4)
        for item in cases {
            let name = item["name"] as! String
            let text = String(repeating: item["unit"] as! String, count: item["count"] as! Int)
            #expect(CustomModes.tokenEstimate(text) == item["tokenEstimate"] as! Int, "\(name)")
            let seconds = CustomModes.firstTokenTimeout(transcript: text, ownModel: item["ownModel"] as? Bool ?? false)
            #expect(seconds == (item["seconds"] as! NSNumber).doubleValue, "\(name)")
        }
        #expect(cases.contains { $0["ownModel"] as? Bool == true })
        // Never under the clean-up's own, never over 45.
        for count in [0, 1, 3_999, 4_000, 200_000, 1_000_000] {
            let seconds = CustomModes.firstTokenTimeout(transcript: String(repeating: "a", count: count))
            #expect(seconds >= APIClient.polishFirstTokenTimeout && seconds <= 45, "\(count)")
        }
    }

    /// WO-165: how long a mode's request runs before the backup joins it (custom-mode-cases.json "hedgeDelay").
    @Test func aModesHedgeDelay() throws {
        let cases = try Self.file("custom-mode-cases.json")["hedgeDelay"] as! [[String: Any]]
        #expect(cases.map { $0["tokenEstimate"] as! Int } == [0, 1_000, 3_000, 24_000])
        for item in cases {
            let name = item["name"] as! String
            let text = String(repeating: item["unit"] as! String, count: item["count"] as! Int)
            let tokens = item["tokenEstimate"] as! Int
            #expect(CustomModes.tokenEstimate(text) == tokens, "\(name)")
            let delay = CustomModes.hedgeDelay(transcript: text)
            #expect(abs(delay - (item["seconds"] as! NSNumber).doubleValue) < 1e-9, "\(name)")
            #expect(delay == CustomModes.hedgeDelay(tokens: tokens), "\(name)")
        }
        // Never before the clean-up's own backup, never after 5 s.
        for tokens in [0, 1, 999, 1_001, 18_800, 1_000_000] {
            let delay = CustomModes.hedgeDelay(tokens: tokens)
            #expect(delay >= HedgedPolish.defaultHedgeDelay && delay <= 5, "\(tokens)")
        }
    }

    /// WO-158: which message a redo as a mode gives (custom-mode-cases.json "redoFailure").
    @Test func aRedosFailureSaysWhy() throws {
        let name = "Meeting notes"
        let says: [String: String] = [
            "couldntRun": CustomModes.redoFailure(modeName: name, isFile: false, fallback: nil),
            "tooLong": CustomModes.redoFailure(modeName: name, isFile: true, fallback: .truncated),
            "tookTooLong": CustomModes.redoFailure(modeName: name, isFile: true, fallback: nil, timedOut: true),
            "tookTooLongOwn": CustomModes.redoFailure(modeName: name, isFile: true, fallback: nil, timedOut: true, ownModel: true),
        ]
        #expect(Set(says.values).count == 4)
        #expect(says.values.allSatisfy { $0.contains(name) })
        for item in try Self.file("custom-mode-cases.json")["redoFailure"] as! [[String: Any]] {
            let fallback = (item["fallback"] as? String).flatMap { PolishFallback(rawValue: $0) }
            let message = CustomModes.redoFailure(modeName: name, isFile: item["isFile"] as! Bool, fallback: fallback,
                                                  timedOut: item["timedOut"] as! Bool, ownModel: item["ownModel"] as? Bool ?? false)
            #expect(says[item["says"] as! String] == message, "\(item["name"] as! String)")
        }
        // In English, as the order words them (WO-168).
        let english = inLanguage(.en) { CustomModes.redoFailure(modeName: name, isFile: true, fallback: nil, timedOut: true) }
        #expect(english == "“Meeting notes” took too long to answer — try again, or choose a faster clean-up model")
        let own = inLanguage(.en) {
            CustomModes.redoFailure(modeName: name, isFile: true, fallback: nil, timedOut: true, ownModel: true)
        }
        #expect(own == "“Meeting notes” took too long to answer — try again, or choose a faster model for it")
    }

    /// WO-166: the provider a mode's model was chosen from: where the model applies, what a list read is given, and what
    /// Settings keeps of an edit (custom-mode-cases.json "modelProvider").
    @Test func aModesModelBelongsToItsProvider() throws {
        let section = try Self.file("custom-mode-cases.json")["modelProvider"] as! [String: Any]
        func provider(_ raw: Any?) throws -> ProviderID { try #require(ProviderID(rawValue: raw as! String)) }
        func with(_ object: Any?) -> CustomMode {
            let item = object as! [String: Any]
            return CustomMode(id: "x", name: "X", instruction: "Do it.", model: item["model"] as? String,
                              modelProvider: item["modelProvider"] as? String)
        }
        for item in section["applies"] as! [[String: Any]] {
            let name = item["name"] as! String
            let id = try provider(item["provider"])
            let model = CustomModes.model(of: with(item), provider: id)
            #expect(model == item["applies"] as? String, "\(name)")
            // And the request to that provider asks for it, or for the clean-up's.
            let endpoint = ProviderEndpoint(id: id, baseURL: URL(string: "https://example.invalid/v1")!, apiKey: "k")
            let clean = PolishRoute(client: APIClient(endpoint: endpoint), options: PolishOptions(model: "clean"))
            let sent = CustomModes.routes(primary: clean, backup: nil, mode: with(item)).primary
            #expect(sent.options.model == model ?? "clean", "\(name)")
            #expect(sent.options.customOwnModel == (model != nil), "\(name)")
        }
        let loaded = section["loaded"] as! [String: Any]
        let read = CustomModes.decode(try JSONSerialization.data(withJSONObject: loaded["saved"]!))
        #expect(read.dropped == 0)
        let named = CustomModes.withModelProviders(read.modes, provider: try provider(loaded["provider"]))
        let expected = loaded["modes"] as! [[String: Any]]
        #expect(named.map(\.model) == expected.map { $0["model"] as? String })
        #expect(named.map(\.modelProvider) == expected.map { $0["modelProvider"] as? String })
        // Read again, with another provider by then: as they were, and an unknown provider is written back as it is.
        let again = CustomModes.decode(CustomModes.encode(named)).modes
        #expect(again == named)
        #expect(CustomModes.withModelProviders(again, provider: .groq) == named)
        for item in section["updated"] as! [[String: Any]] {
            let kept = CustomModes.updated(with(item["mode"]), was: with(item["was"]), provider: try provider(item["provider"]))
            #expect(kept == with(item["kept"]), "\(item["name"] as! String)")
        }
        // Chosen in the editor, and back to the clean-up's.
        let plain = CustomMode(id: "x", name: "X", instruction: "Do it.")
        let chosen = CustomModes.choosing(" big ", from: .openai, for: plain)
        #expect(chosen.model == "big" && chosen.modelProvider == "openai")
        #expect(CustomModes.choosing(nil, from: .openai, for: chosen) == plain)
    }

    /// WO-161: a mode's own model, saved and read back as Windows does, and the model each route asks for
    /// (custom-mode-cases.json "modeModel").
    @Test func aModesModel() throws {
        let section = try Self.file("custom-mode-cases.json")["modeModel"] as! [String: Any]
        let saved = try JSONSerialization.data(withJSONObject: section["saved"]!)
        let read = CustomModes.decode(saved)
        #expect(read.dropped == section["dropped"] as! Int)
        let expected = (section["models"] as! [Any]).map { $0 as? String }
        #expect(read.modes.map(\.model) == expected)
        // Saved again: the same, and a mode without one has no "model" key.
        let encoded = CustomModes.encode(read.modes)
        #expect(CustomModes.decode(encoded).modes == read.modes)
        let objects = try #require(try JSONSerialization.jsonObject(with: encoded) as? [[String: Any]])
        let keys = section["encodedKeys"] as! [[String]]
        #expect(objects.map { $0.keys.sorted() } == keys)
        // Kept trimmed; a blank one is none.
        #expect(CustomModes.kept([CustomMode(id: "x", name: "X", instruction: "x", model: " big ")]).modes.first?.model == "big")
        #expect(CustomModes.kept([CustomMode(id: "x", name: "X", instruction: "x", model: " ")]).modes.first?.model == nil)
        let client = APIClient(endpoint: .openRouter(apiKey: "k"))
        for item in section["routes"] as! [[String: Any]] {
            let name = item["name"] as! String
            let mode = CustomMode(id: "x", name: "X", instruction: "Do it.", model: item["model"] as? String)
            let primary = PolishRoute(client: client, options: PolishOptions(model: item["primaryModel"] as! String))
            let backup = (item["backupModel"] as? String).map { PolishRoute(client: client, options: PolishOptions(model: $0)) }
            let routes = CustomModes.routes(primary: primary, backup: backup, mode: mode)
            #expect(routes.primary.options.model == item["sentPrimary"] as! String, "\(name)")
            #expect(routes.backup?.options.model == item["sentBackup"] as? String, "\(name)")
            #expect(routes.primary.options.customInstruction == "Do it.")
            #expect(backup == nil || routes.backup?.options.customInstruction == "Do it.")
        }
    }

    @Test func badgesSlotsAndKept() throws {
        let cases = try Self.file("custom-mode-cases.json")
        for item in cases["badges"] as! [[String: Any]] {
            #expect(CustomModes.badge(item["name"] as! String) == item["badge"] as! String, "\(item["name"] as! String)")
        }
        for item in cases["freeSlots"] as! [[String: Any]] {
            var slots: [Int: String] = [:]
            for slot in item["taken"] as! [Int] { slots[slot] = "id\(slot)" }
            #expect(CustomModes.freeSlot(slots) == item["free"] as? Int, "\(item["taken"] as! [Int])")
        }
        for item in cases["kept"] as! [[String: Any]] {
            let modes = (item["modes"] as! [Any]).map(Self.mode)
            let result = CustomModes.kept(modes)
            #expect(result.modes.map(\.name) == item["kept"] as! [String], "\(item["name"] as! String)")
            #expect(result.dropped == item["dropped"] as! Int, "\(item["name"] as! String)")
            // Saved and read back, the same.
            let decoded = CustomModes.decode(CustomModes.encode(modes))
            #expect(decoded.modes == result.modes, "\(item["name"] as! String)")
            #expect(decoded.dropped == result.dropped, "\(item["name"] as! String)")
        }
        #expect(CustomModes.decode(Data("[1, {\"id\": \"a\"}]".utf8)).dropped == 2)
        #expect(CustomModes.decode(nil).modes.isEmpty)
        #expect(CustomModes.starters.count == 6)
        for starter in CustomModes.starters {
            #expect(CustomModes.validate(name: starter.name, instruction: starter.instruction, existing: []) == nil)
        }
    }

    /// WO-152: a mode's context, saved and read back as Windows does (custom-mode-cases.json "modeContext").
    @Test func aModesContextIsSaved() throws {
        let section = try Self.file("custom-mode-cases.json")["modeContext"] as! [String: Any]
        #expect(section["contextLimit"] as! Int == CustomModes.contextLimit)
        let saved = try JSONSerialization.data(withJSONObject: section["saved"]!)
        let read = CustomModes.decode(saved)
        #expect(read.dropped == section["dropped"] as! Int)
        let expected = (section["contexts"] as! [Any]).map { $0 as? String }
        #expect(read.modes.map { $0.context?.rawValue } == expected)
        // Saved again: the same, and a mode without one has no "context" key.
        let encoded = CustomModes.encode(read.modes)
        #expect(CustomModes.decode(encoded).modes == read.modes)
        let objects = try #require(try JSONSerialization.jsonObject(with: encoded) as? [[String: Any]])
        #expect(objects.filter { $0["context"] != nil }.count == read.modes.filter { $0.context != nil }.count)
        // A mode with "none" is kept as one without.
        #expect(CustomModes.kept([CustomMode(id: "x", name: "X", instruction: "x", context: .nothing)]).modes.first?.context == nil)
    }

    @Test func promptGoldens() throws {
        let cases = try Self.file("custom-mode-prompt-cases.json")["cases"] as! [[String: Any]]
        #expect(cases.count >= 6)
        for item in cases {
            let name = item["name"] as! String
            let vocabulary = item["vocabulary"] as! [String]
            let misheard = (item["misheard"] as! [[String: String]]).map { Correction(heard: $0["heard"]!, corrected: $0["corrected"]!) }
            let instruction = item["instruction"] as! String
            let transcript = item["transcript"] as! String
            #expect(CustomModePrompt.systemPrompt(instruction: instruction, vocabulary: vocabulary, misheard: misheard)
                    == item["system"] as! String, "\(name)")
            #expect(CustomModePrompt.userMessage(transcript: transcript) == item["user"] as! String, "\(name)")
            // Through the clean-up's request: the instruction comes first, before Ask, an edit and a translation.
            var options = PolishOptions(model: "m", vocabulary: vocabulary, misheard: misheard,
                                        translation: TranslationTarget(.english), selection: "A selection.", ask: true)
            options.customInstruction = instruction
            let messages = APIClient.polishMessages(transcript: transcript, options: options)
            #expect(messages == [item["system"] as! String, item["user"] as! String], "\(name)")
            #expect(APIClient.maxTokens(transcript: transcript, options: options) == item["maxTokens"] as! Int, "\(name)")
        }
        // Without one, the clean-up's own prompt, as before.
        let plain = APIClient.polishMessages(transcript: "x", options: PolishOptions(model: "m"))
        #expect(!plain[0].contains("<instruction>"))
    }
}
