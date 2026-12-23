import Foundation
import Testing
@testable import TypelessCore

/// A fake clean-up provider for the per-app mode and redo-as-a-mode runs (WO-135, WO-136): it keeps each request's
/// system message and answers with `text`. Its own class, so it can't race `CustomModeServer`'s tests.
final class ProfileModeServer: URLProtocol {
    nonisolated(unsafe) static var text = "ok"
    nonisolated(unsafe) static var systems: [String] = []
    /// How many requests from now on are refused (a 401, which isn't asked again) before it answers (WO-148).
    nonisolated(unsafe) static var failures = 0
    /// The answer's finish reason: "length" says it was cut off (WO-149).
    nonisolated(unsafe) static var finishReason = "stop"
    /// Each request's "model" (WO-161).
    nonisolated(unsafe) static var models: [String] = []
    /// How long it waits before it answers at all: a model slow to its first token (WO-158).
    nonisolated(unsafe) static var delay: Double = 0
    static let lock = NSLock()

    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func stopLoading() {}

    override func startLoading() {
        var body = request.httpBody ?? Data()
        if body.isEmpty, let stream = request.httpBodyStream {
            stream.open()
            var buffer = [UInt8](repeating: 0, count: 65536)
            while stream.hasBytesAvailable {
                let n = stream.read(&buffer, maxLength: buffer.count)
                if n <= 0 { break }
                body.append(buffer, count: n)
            }
            stream.close()
        }
        let json = (try? JSONSerialization.jsonObject(with: body) as? [String: Any]) ?? [:]
        let system = (json["messages"] as? [[String: Any]])?.first { $0["role"] as? String == "system" }?["content"] as? String
        let model = json["model"] as? String ?? ""
        let (answer, refused, finish, wait) = Self.lock.withLock { () -> (String, Bool, String, Double) in
            Self.systems.append(system ?? "")
            Self.models.append(model)
            guard Self.failures > 0 else { return (Self.text, false, Self.finishReason, Self.delay) }
            Self.failures -= 1
            return (Self.text, true, Self.finishReason, Self.delay)
        }
        if wait > 0 {
            DispatchQueue.global().asyncAfter(deadline: .now() + wait) { [self] in
                self.respond(answer: answer, refused: refused, finish: finish)
            }
        } else {
            respond(answer: answer, refused: refused, finish: finish)
        }
    }

    private func respond(answer: String, refused: Bool, finish: String) {
        if refused {
            let response = HTTPURLResponse(url: request.url!, statusCode: 401, httpVersion: nil, headerFields: nil)!
            client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
            client?.urlProtocol(self, didLoad: Data("{\"error\":{\"message\":\"refused\"}}".utf8))
            client?.urlProtocolDidFinishLoading(self)
            return
        }
        let escaped = answer.replacingOccurrences(of: "\"", with: "\\\"")
        let data = Data("data: {\"choices\":[{\"delta\":{\"content\":\"\(escaped)\"},\"finish_reason\":\"\(finish)\"}]}\n\ndata: [DONE]\n\n".utf8)
        let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: nil, headerFields: nil)!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: data)
        client?.urlProtocolDidFinishLoading(self)
    }

    static func reset(text: String, failures: Int = 0, finishReason: String = "stop", delay: Double = 0) {
        lock.withLock {
            self.text = text
            self.failures = failures
            self.finishReason = finishReason
            self.delay = delay
            systems = []
            models = []
        }
    }

    static var systemMessages: [String] { lock.withLock { systems } }
    static var sentModels: [String] { lock.withLock { models } }

    static func route(instruction: String? = nil) -> PolishRoute {
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [ProfileModeServer.self]
        let client = APIClient(endpoint: .openRouter(apiKey: "k"), session: URLSession(configuration: config))
        var options = PolishOptions(model: "m")
        options.customInstruction = instruction
        return PolishRoute(client: client, options: options)
    }
}

/// The dictation key in an app whose profile has a mode (WO-135), and a past dictation redone as a mode (WO-136), as the
/// apps' sessions run them, the same on Windows: the mode found, its instruction in the request's system message, and its
/// answer the text. With the mode deleted, the ordinary clean-up runs.
@Suite(.serialized) struct ProfileModeRunTests {
    static let email = CustomMode(id: "snapshot-mode-email", name: "Email reply",
                                  instruction: "Turn what I said into a reply email.")
    static let transcript = "tell sam the meeting moved to thursday"
    static let mail = AppProfile(id: "P1", app: "com.apple.mail", name: "Mail", modeID: email.id)

    /// The dictation key held in Mail and let go of: a plain dictation, as the session sees it.
    private func heldDictationKey() {
        var session = DictationSession()
        #expect(session.hotkeyDown() == [.startRecording])
        session.began(pressedAt: 10)
        #expect(session.mode == .dictation)
        #expect(session.hotkeyUp(at: 12) == [.finishRecording])
    }

    private func settings(in app: String, modes: [CustomMode]) -> (DictationSettings, CustomMode?) {
        let dictation = DictationSettings(polishEnabled: true, pressEnter: false, language: "", extraInstructions: "")
            .applying(AppProfile.matching(app, in: [Self.mail]), app: app)
        return (dictation, dictation.customMode(in: modes))
    }

    @Test func theDictationKeyInMailRunsItsMode() async throws {
        heldDictationKey()
        let (dictation, mode) = settings(in: "com.apple.mail", modes: [Self.email])
        #expect(dictation.profileName == "Mail")
        let custom = try #require(mode)
        #expect(custom.id == Self.email.id)
        ProfileModeServer.reset(text: "Hi Sam, the meeting has moved to Thursday.")
        let outcome = try await CustomModes.run(transcript: Self.transcript,
                                                primary: ProfileModeServer.route(instruction: custom.instruction), backup: nil)
        #expect(outcome.text == "Hi Sam, the meeting has moved to Thursday.")
        #expect(outcome.fallbacks.isEmpty)
        let system = ProfileModeServer.systemMessages
        #expect(system.count == 1)
        #expect(system.first?.contains("<instruction>\n\(Self.email.instruction)\n</instruction>") == true)
    }

    @Test func anotherAppAndADeletedModeRunTheCleanUp() async throws {
        heldDictationKey()
        #expect(settings(in: "com.apple.Notes", modes: [Self.email]).1 == nil)
        var off = Self.email
        off.isOn = false
        #expect(settings(in: "com.apple.mail", modes: [off]).1 == nil)
        let (dictation, mode) = settings(in: "com.apple.mail", modes: [])
        #expect(mode == nil)
        #expect(dictation.profileID == "P1")
        ProfileModeServer.reset(text: "Tell Sam the meeting moved to Thursday.")
        let cleanUp = try await SegmentedPolish.run(transcript: Self.transcript, primary: ProfileModeServer.route(), backup: nil)
        #expect(cleanUp.text == "Tell Sam the meeting moved to Thursday.")
        #expect(ProfileModeServer.systemMessages.allSatisfy { !$0.contains("<instruction>") })
    }

    /// WO-144: a mode's request started while the speaker paused and the one release would send go through
    /// `CustomModes.route` alike, so the one taken over sends the system message release would have. (After WO-141's
    /// merge the app's preferences ride on the same route, and this covers them too.)
    @Test func theRequestStartedAtThePauseIsTheOneReleaseSends() async throws {
        ProfileModeServer.reset(text: "Hi Sam, the meeting has moved to Thursday.")
        let plain = ProfileModeServer.route()
        let speculated = try await CustomModes.run(transcript: Self.transcript,
                                                   primary: CustomModes.route(plain, instruction: Self.email.instruction), backup: nil)
        let released = try await CustomModes.run(transcript: Self.transcript,
                                                 primary: CustomModes.route(plain, instruction: Self.email.instruction), backup: nil)
        #expect(speculated.text == released.text)
        let messages = ProfileModeServer.systemMessages
        #expect(messages.count == 2)
        #expect(messages.first == messages.last)
        #expect(messages.first?.contains("<instruction>\n\(Self.email.instruction)\n</instruction>") == true)
        // Taken over only for the same transcript, mode and instruction (see custom-mode-cases.json "speculation").
        let at = ModeSpeculation(transcript: Self.transcript, modeID: Self.email.id, instruction: Self.email.instruction)
        #expect(ModeSpeculation.reuses(speculated: at, released: at))
        var went = at
        went.transcript += " and friday"
        #expect(!ModeSpeculation.reuses(speculated: at, released: went))
    }

    /// WO-148: the mode's request started at the pause failed (a 401 here, as a first-token timeout or a 429 would): release
    /// doesn't take it over, though the transcript, mode and instruction are the same, and sends the mode again. The mode is
    /// sent twice, and the text is the second answer.
    @Test func anErroredRequestAheadIsSentAgain() async throws {
        ProfileModeServer.reset(text: "Hi Sam, the meeting has moved to Thursday.", failures: 1)
        let route = CustomModes.route(ProfileModeServer.route(), instruction: Self.email.instruction)
        let at = ModeSpeculation(transcript: Self.transcript, modeID: Self.email.id, instruction: Self.email.instruction)
        var state = SpeculationState.running
        do {
            _ = try await CustomModes.run(transcript: Self.transcript, primary: route, backup: nil)
            Issue.record("the request at the pause should have failed")
        } catch {
            state = APIError.from(error) == .cancelled ? .cancelled : .errored
        }
        #expect(state == .errored)
        #expect(ModeSpeculation.reuses(speculated: at, released: at))
        #expect(!ModeSpeculation.adopts(speculated: at, released: at, state: state))
        let released = try await CustomModes.run(transcript: Self.transcript, primary: route, backup: nil)
        #expect(released.text == "Hi Sam, the meeting has moved to Thursday.")
        let messages = ProfileModeServer.systemMessages
        #expect(messages.count == 2)
        #expect(messages.first == messages.last)
        // Still out, or answered: taken over.
        #expect(ModeSpeculation.adopts(speculated: at, released: at, state: .answered))
        #expect(ModeSpeculation.adopts(speculated: at, released: at, state: .running))
        #expect(!ModeSpeculation.adopts(speculated: at, released: at, state: .cancelled))
    }

    /// WO-155: four pauses on four transcripts start three requests ahead of time, as the session counts them for a
    /// dictation; the request at release is sent as usual.
    @Test func fourPausesOnFourTranscriptsStartThreeRequests() async throws {
        ProfileModeServer.reset(text: "Hi Sam, the meeting has moved to Thursday.")
        let route = CustomModes.route(ProfileModeServer.route(), instruction: Self.email.instruction)
        var started = 0
        for heard in ["tell sam", "tell sam the meeting", "tell sam the meeting moved", Self.transcript] {
            guard CustomModes.speculates(spend: nil, started: started) else { continue }
            started += 1
            _ = try await CustomModes.run(transcript: heard, primary: route, backup: nil)
        }
        #expect(started == CustomModes.speculationLimit)
        #expect(ProfileModeServer.systemMessages.count == 3)
        _ = try await CustomModes.run(transcript: Self.transcript, primary: route, backup: nil)
        #expect(ProfileModeServer.systemMessages.count == 4)
    }

    /// WO-152: a mode with the clipboard as its context sends it once, in its block after the instruction; a source the
    /// mode doesn't have is never used, and a selection that couldn't be read still runs the mode, without a context.
    @Test func aModeWithClipboardContextSendsItOnce() async throws {
        let clipboard = "Hi Sam, can we move the meeting to Friday at 10?"
        ProfileModeServer.reset(text: "Yes, Friday at 10 works.")
        var copying = Self.email
        copying.context = .clipboard
        let context = CustomModes.contextText(for: copying, selection: "a selection it doesn't take", clipboard: clipboard)
        #expect(context == clipboard)
        _ = try await CustomModes.run(transcript: Self.transcript,
                                      primary: CustomModes.route(ProfileModeServer.route(), instruction: copying.instruction,
                                                                 context: context), backup: nil)
        let system = try #require(ProfileModeServer.systemMessages.first)
        #expect(system.components(separatedBy: clipboard).count == 2)
        let closed = try #require(system.range(of: "</instruction>"))
        let opened = try #require(system.range(of: "<context>"))
        #expect(closed.lowerBound < opened.lowerBound)
        #expect(!system.contains("a selection it doesn't take"))
        // Without a context turned on, neither is used.
        #expect(CustomModes.contextText(for: Self.email, selection: "selected", clipboard: clipboard).isEmpty)
        // The selection couldn't be read: the mode runs, its prompt as without one.
        var selecting = Self.email
        selecting.context = .selection
        let none = CustomModes.contextText(for: selecting, selection: nil, clipboard: clipboard)
        #expect(none.isEmpty)
        let answer = try await CustomModes.run(transcript: Self.transcript,
                                               primary: CustomModes.route(ProfileModeServer.route(), instruction: selecting.instruction,
                                                                          context: none), backup: nil)
        #expect(answer.text == "Yes, Friday at 10 works.")
        let messages = ProfileModeServer.systemMessages
        #expect(messages.count == 2)
        #expect(messages.last == CustomModePrompt.systemPrompt(instruction: Self.email.instruction, vocabulary: []))
    }

    /// WO-141 at the merge: the app's own preferences ride on `CustomModes.route`, after the instruction, and a profile
    /// with none sends the system message it sent before.
    @Test func theAppsPreferencesGoWithItsMode() async throws {
        ProfileModeServer.reset(text: "Hi Sam, the meeting has moved to Thursday.")
        _ = try await CustomModes.run(transcript: Self.transcript,
                                      primary: CustomModes.route(ProfileModeServer.route(), instruction: Self.email.instruction,
                                                                 appPreferences: "Sign off with Best, Dana"), backup: nil)
        _ = try await CustomModes.run(transcript: Self.transcript,
                                      primary: CustomModes.route(ProfileModeServer.route(), instruction: Self.email.instruction,
                                                                 appPreferences: ""), backup: nil)
        let messages = ProfileModeServer.systemMessages
        try #require(messages.count == 2)
        #expect(messages[0].contains("<app_preferences>"))
        #expect(messages[0].contains("Sign off with Best, Dana"))
        let closed = try #require(messages[0].range(of: "</instruction>"))
        let opened = try #require(messages[0].range(of: "<app_preferences>"))
        #expect(closed.lowerBound < opened.lowerBound)
        #expect(!messages[1].contains("<app_preferences>"))
    }

    /// WO-145: a transcribed file's record redone as slot 1's mode sends the instruction once, its text is the answer, and
    /// its transcript stays as it was.
    @Test func aFileRedoneAsSlotOnesMode() async throws {
        let transcript = Array(repeating: Self.transcript, count: 200).joined(separator: " ")
        #expect(CustomModes.fitsFile(transcript))
        let choice = RedoChoice.mode(Self.email.id)
        let custom = try #require(choice.customMode(in: [Self.email]))
        ProfileModeServer.reset(text: "Notes: the meeting moved to Thursday.")
        let outcome = try await CustomModes.run(transcript: transcript,
                                                primary: CustomModes.route(ProfileModeServer.route(), instruction: custom.instruction),
                                                backup: nil)
        #expect(outcome.text == "Notes: the meeting moved to Thursday.")
        let messages = ProfileModeServer.systemMessages
        #expect(messages.count == 1)
        #expect(messages.first?.contains("<instruction>") == true)
        #expect(outcome.parts.count == 1 && outcome.parts.first?.transcript == transcript)
        // The text it had goes in as a version (WO-142).
        let versions = RedoVersions.push(EarlierVersion(text: "Tell Sam the meeting moved.", label: "Clean-up · Standard"),
                                         into: [], current: outcome.text)
        #expect(versions.map(\.text) == ["Tell Sam the meeting moved."])
        // Past the limit, the menu says why and nothing runs.
        #expect(!CustomModes.fitsFile(String(repeating: "x", count: CustomModes.fileTranscriptLimit + 1)))
    }

    /// WO-149: a file redone as a mode whose answer is cut off: nothing goes in, the record stays as it was, and the redo
    /// says the answer was too long for one request, not just that the mode couldn't run.
    @Test func aFileWhoseAnswerIsCutOffSaysWhy() async throws {
        let transcript = Array(repeating: Self.transcript, count: 200).joined(separator: " ")
        #expect(CustomModes.fitsFile(transcript))
        ProfileModeServer.reset(text: "Hi Sam, the meeting has", finishReason: "length")
        let outcome = try await CustomModes.run(transcript: transcript,
                                                primary: CustomModes.route(ProfileModeServer.route(), instruction: Self.email.instruction),
                                                backup: nil)
        #expect(outcome.text.isEmpty)
        let part = try #require(outcome.parts.first)
        #expect(outcome.parts.count == 1)
        #expect(part.fallback == .truncated)
        // runRedo's test for "nothing goes in": the record is left as it was.
        #expect(outcome.fallbacks.count >= outcome.parts.count)
        let message = CustomModes.redoFailure(modeName: Self.email.name, isFile: true, fallback: part.fallback)
        #expect(message.contains(Self.email.name))
        #expect(message != CustomModes.redoFailure(modeName: Self.email.name, isFile: false, fallback: part.fallback))
        #expect(CustomModes.redoFailure(modeName: Self.email.name, isFile: false, fallback: part.fallback)
                == CustomModes.redoFailure(modeName: Self.email.name, isFile: true, fallback: .failed))
    }

    /// WO-157: a mode that takes the selection, in an app where it comes in only after the key is let go of (the ⌘C
    /// fallback): the two pauses before it's in start no request ahead of time, and don't count toward the limit; the
    /// pause after it's in starts one, with the selection, and release takes it over. The mode is sent once in all.
    @Test func aSelectionThatComesLateStartsNoRequestAhead() async throws {
        let selection = "Hi Sam, can we move the meeting to Friday at 10?"
        ProfileModeServer.reset(text: "Yes, Friday at 10 works.")
        var selecting = Self.email
        selecting.context = .selection
        var started = 0
        var ahead: (key: ModeSpeculation, answer: SegmentedPolishResult)?
        // What the session has as each pause comes: the selection's read not done, not done, then done with the text.
        let pauses: [(heard: String, read: String?, done: Bool)] = [
            ("tell sam", nil, false),
            ("tell sam the meeting", nil, false),
            (Self.transcript, selection, true),
        ]
        for pause in pauses {
            guard CustomModes.speculates(spend: nil, started: started, contextReady: pause.done) else { continue }
            started += 1
            let context = CustomModes.contextText(for: selecting, selection: pause.read, clipboard: nil)
            let key = ModeSpeculation(transcript: pause.heard, modeID: selecting.id, instruction: selecting.instruction,
                                      context: context)
            let answer = try await CustomModes.run(transcript: pause.heard,
                                                   primary: CustomModes.route(ProfileModeServer.route(),
                                                                              instruction: selecting.instruction, context: context),
                                                   backup: nil)
            ahead = (key, answer)
        }
        #expect(started == 1)
        // Release: the same transcript and the selection, so the one out is taken over and nothing more is sent.
        let released = ModeSpeculation(transcript: Self.transcript, modeID: selecting.id, instruction: selecting.instruction,
                                       context: CustomModes.contextText(for: selecting, selection: selection, clipboard: nil))
        let taken = try #require(ahead)
        #expect(ModeSpeculation.adopts(speculated: taken.key, released: released, state: .answered))
        #expect(taken.answer.text == "Yes, Friday at 10 works.")
        let messages = ProfileModeServer.systemMessages
        #expect(messages.count == 1)
        #expect(messages.first.map { $0.components(separatedBy: selection).count == 2 } == true)
    }

    /// WO-158: a mode on a long transcript is still answered after an 11-s wait for its first token (its deadline is 12 s
    /// by `firstTokenTimeout`), while the same request with the clean-up's 10-s deadline times out. Both run at once, so
    /// the test takes about 11 s.
    @Test func aLongTranscriptsModeWaitsLongerForItsFirstToken() async throws {
        let transcript = Array(repeating: Self.transcript, count: 250).joined(separator: " ")
        #expect(CustomModes.firstTokenTimeout(transcript: transcript) == 12)
        ProfileModeServer.reset(text: "Notes: the meeting moved to Thursday.", delay: 11)
        let route = CustomModes.route(ProfileModeServer.route(), instruction: Self.email.instruction)
        async let mode = CustomModes.run(transcript: transcript, primary: route, backup: nil)
        async let cleanUpDeadline = HedgedPolish.run(transcript: transcript, primary: route, backup: nil,
                                                     totalTimeout: CustomModes.totalTimeout(transcript: transcript))
        var timedOut = false
        do {
            _ = try await cleanUpDeadline
        } catch {
            if case .timeout = APIError.from(error) { timedOut = true }
        }
        #expect(timedOut)
        let outcome = try await mode
        #expect(outcome.text == "Notes: the meeting moved to Thursday.")
        ProfileModeServer.reset(text: "ok")
    }

    /// WO-161: a mode with its own model asks for it on its request; one without asks for the clean-up's model.
    @Test func aModesOwnModelIsTheOneSent() async throws {
        ProfileModeServer.reset(text: "Hi Sam, the meeting has moved to Thursday.")
        var big = Self.email
        big.model = "big"
        let base = ProfileModeServer.route()
        let own = CustomModes.routes(primary: base, backup: nil, mode: big)
        _ = try await CustomModes.run(transcript: Self.transcript, primary: own.primary, backup: own.backup)
        let plain = CustomModes.routes(primary: base, backup: nil, mode: Self.email)
        _ = try await CustomModes.run(transcript: Self.transcript, primary: plain.primary, backup: plain.backup)
        #expect(ProfileModeServer.sentModels == ["big", "m"])
        // The ahead-of-time key holds it: a request started with another model isn't taken over.
        let at = ModeSpeculation(transcript: Self.transcript, modeID: big.id, instruction: big.instruction, model: "big")
        #expect(!ModeSpeculation.reuses(speculated: at, released: ModeSpeculation(transcript: Self.transcript, modeID: big.id,
                                                                                   instruction: big.instruction)))
    }

    /// WO-166: the mode's model was chosen from another provider than the clean-up's now: the request carries the
    /// clean-up's model and nothing fails; switched back, the mode's own model again.
    @Test func afterAProviderSwitchAModeAsksForTheCleanUpsModel() async throws {
        ProfileModeServer.reset(text: "Hi Sam, the meeting has moved to Thursday.")
        var elsewhere = Self.email
        elsewhere.model = "gpt-5-mini"
        elsewhere.modelProvider = "openai"
        let switched = CustomModes.routes(primary: ProfileModeServer.route(), backup: nil, mode: elsewhere)
        #expect(!switched.primary.options.customOwnModel)
        let outcome = try await CustomModes.run(transcript: Self.transcript, primary: switched.primary, backup: switched.backup)
        #expect(outcome.text == "Hi Sam, the meeting has moved to Thursday.")
        #expect(outcome.fallbacks.isEmpty)
        #expect(ProfileModeServer.systemMessages.first?.contains(Self.email.instruction) == true)
        #expect(ProfileModeServer.sentModels == ["m"])
        var back = elsewhere
        back.modelProvider = "openrouter"
        let here = CustomModes.routes(primary: ProfileModeServer.route(), backup: nil, mode: back)
        _ = try await CustomModes.run(transcript: Self.transcript, primary: here.primary, backup: here.backup)
        #expect(ProfileModeServer.sentModels == ["m", "gpt-5-mini"])
    }

    /// WO-142: redone twice (a clean-up again, then as a mode), the dictation's original output is still the second
    /// version, and Use this version puts it back, with the mode's text kept in its place.
    @Test func redoTwiceAndUseTheOriginal() throws {
        var versions: [EarlierVersion] = []
        let original = EarlierVersion(text: "Tell Sam the meeting moved to Thursday.", label: "Clean-up · Standard",
                                      polishedText: "Tell Sam the meeting moved to Thursday.")
        var current = original
        // Clean up again, polished.
        let polished = EarlierVersion(text: "Please tell Sam that the meeting has moved to Thursday.", label: "Clean-up · Polished")
        versions = RedoVersions.push(current, into: versions, current: polished.text)
        current = polished
        // Then as a mode.
        let mode = EarlierVersion(text: "Hi Sam,\n\nThe meeting has moved to Thursday.", label: "Email reply",
                                  mode: CustomModes.recordMode)
        versions = RedoVersions.push(current, into: versions, current: mode.text)
        current = mode
        #expect(versions.map(\.label) == ["Clean-up · Polished", "Clean-up · Standard"])
        #expect(versions.last == original)
        let used = try #require(RedoVersions.use(1, of: versions, current: current))
        #expect(used.chosen == original)
        #expect(used.versions.map(\.label) == ["Email reply", "Clean-up · Polished"])
    }

    @Test func aPastDictationRedoneAsSlotOnesMode() async throws {
        let choice = RedoChoice.mode(Self.email.id)
        let custom = try #require(choice.customMode(in: [Self.email]))
        #expect(choice.usesCleanUpModel)
        ProfileModeServer.reset(text: "Hi Sam, the meeting has moved to Thursday.")
        let outcome = try await CustomModes.run(transcript: Self.transcript,
                                                primary: ProfileModeServer.route(instruction: custom.instruction), backup: nil)
        #expect(outcome.text == "Hi Sam, the meeting has moved to Thursday.")
        #expect(ProfileModeServer.systemMessages.first?.contains("<instruction>") == true)
        // The mode gone by the time it's chosen: nothing runs, and the record stays as it was.
        #expect(choice.customMode(in: []) == nil)
    }
}
