import Foundation
import Testing
@testable import TypelessCore

/// A fake clean-up provider for a custom mode's run (WO-124): it keeps each request's body, and answers with `text`, or
/// fails while `fails` is set; a model with a `Behaviour` answers as that says instead (WO-165). Separate from the other
/// mock servers, so it can't race their tests.
final class CustomModeServer: URLProtocol {
    /// How long a model waits before it answers at all, with which status, and what. `breaks`: the connection drops after
    /// two tokens (`text`, then " and"), with no finish (WO-177).
    struct Behaviour { var delay: Double = 0; var status = 200; var text = "ok"; var breaks = false }
    nonisolated(unsafe) static var behaviours: [String: Behaviour] = [:]
    nonisolated(unsafe) static var text = "ok"
    nonisolated(unsafe) static var fails = false
    nonisolated(unsafe) static var bodies: [[String: Any]] = []
    static let lock = NSLock()

    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func stopLoading() { Self.lock.withLock { stopped = true } }
    private var stopped = false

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
        let behaviour = Self.lock.withLock { () -> Behaviour in
            Self.bodies.append(json)
            return Self.behaviours[json["model"] as? String ?? ""] ?? Behaviour(status: Self.fails ? 400 : 200, text: Self.text)
        }
        guard behaviour.delay > 0 else { return respond(behaviour) }
        DispatchQueue.global().asyncAfter(deadline: .now() + behaviour.delay) { [self] in
            guard !Self.lock.withLock({ self.stopped }) else { return }
            self.respond(behaviour)
        }
    }

    private func respond(_ behaviour: Behaviour) {
        if behaviour.breaks { return breakOff(behaviour.text) }
        let escaped = behaviour.text.replacingOccurrences(of: "\"", with: "\\\"").replacingOccurrences(of: "\n", with: "\\n")
        let data = behaviour.status != 200
            ? Data(#"{"error":{"message":"upstream down"}}"#.utf8)
            : Data("data: {\"choices\":[{\"delta\":{\"content\":\"\(escaped)\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n".utf8)
        let response = HTTPURLResponse(url: request.url!, statusCode: behaviour.status, httpVersion: nil, headerFields: nil)!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: data)
        client?.urlProtocolDidFinishLoading(self)
    }

    /// Two tokens, then, once they've been read, the connection is lost.
    private func breakOff(_ text: String) {
        let data = Data(("data: {\"choices\":[{\"delta\":{\"content\":\"\(text)\"}}]}\n\n"
            + "data: {\"choices\":[{\"delta\":{\"content\":\" and\"}}]}\n\n").utf8)
        // An event stream, as a provider sends one: without a type, URLSession holds the first bytes back to guess it.
        let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: nil,
                                       headerFields: ["Content-Type": "text/event-stream"])!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: data)
        DispatchQueue.global().asyncAfter(deadline: .now() + 1) { [self] in
            guard !Self.lock.withLock({ self.stopped }) else { return }
            self.client?.urlProtocol(self, didFailWithError: URLError(.networkConnectionLost))
        }
    }

    static func reset(text: String, fails: Bool, behaviours: [String: Behaviour] = [:]) {
        lock.withLock {
            self.text = text
            self.fails = fails
            self.behaviours = behaviours
            bodies = []
        }
    }

    /// The model each request asked for, in order.
    static var models: [String] { lock.withLock { bodies.map { $0["model"] as? String ?? "" } } }

    static var systemMessages: [String] {
        lock.withLock {
            bodies.compactMap { body in
                (body["messages"] as? [[String: Any]])?.first { $0["role"] as? String == "system" }?["content"] as? String
            }
        }
    }

    static func route(_ model: String, instruction: String? = nil) -> PolishRoute {
        let config = URLSessionConfiguration.ephemeral
        config.protocolClasses = [CustomModeServer.self]
        let client = APIClient(endpoint: .openRouter(apiKey: "k"), session: URLSession(configuration: config))
        var options = PolishOptions(model: model)
        options.customInstruction = instruction
        return PolishRoute(client: client, options: options)
    }
}

/// Slot 1 held and let go of, as the app's session runs it (WO-124's automation case, the same on Windows): the
/// recording is the mode's, its request carries the instruction in the system message, and the answer is what goes in.
/// With the provider failing, the ordinary clean-up is what goes in instead.
@Suite(.serialized) struct CustomModeRunTests {
    static let instruction = "Turn what I said into a reply email."
    static let transcript = "tell sam the meeting moved to thursday"

    /// The session's part: slot 1's key down, the recording begun as the mode's, its release ending it.
    private func heldSlotOne() -> DictationSession {
        var session = DictationSession()
        let started = session.modeDown(1)
        #expect(started == [.startRecording])
        session.began(pressedAt: 10)
        #expect(session.mode == .custom)
        #expect(session.customSlot == 1)
        #expect(session.modeUp(2) == [])
        #expect(session.modeUp(1) == [.finishRecording])
        return session
    }

    @Test func slotOneSendsTheInstructionAndItsAnswerGoesIn() async throws {
        _ = heldSlotOne()
        CustomModeServer.reset(text: "Hi Sam, the meeting has moved to Thursday.", fails: false)
        let outcome = try await CustomModes.run(transcript: Self.transcript,
                                                primary: CustomModeServer.route("m", instruction: Self.instruction),
                                                backup: nil)
        #expect(outcome.text == "Hi Sam, the meeting has moved to Thursday.")
        #expect(outcome.fallbacks.isEmpty)
        #expect(outcome.parts.count == 1)
        let system = CustomModeServer.systemMessages
        #expect(system.count == 1)
        #expect(system.first?.contains("<instruction>\n\(Self.instruction)\n</instruction>") == true)
    }

    /// WO-205: what isn't part of the answer comes off, and what may be wrong with it is said beside it.
    @Test func theAnswerIsLookedAtBeforeItGoesIn() async throws {
        CustomModeServer.reset(text: "```\nHi Sam, the meeting has moved.\n```", fails: false)
        var primary = CustomModeServer.route("m", instruction: Self.instruction)
        var outcome = try await CustomModes.run(transcript: "tell sam the meeting moved to 4:30", primary: primary, backup: nil,
                                                starred: ["Sam"])
        #expect(outcome.text == "Hi Sam, the meeting has moved.")
        #expect(outcome.fault == .number)
        outcome = try await CustomModes.run(transcript: "tell priya the meeting moved", primary: primary, backup: nil,
                                            starred: ["Priya"])
        #expect(outcome.fault == .word)
        outcome = try await CustomModes.run(transcript: "tell sam the meeting moved", primary: primary, backup: nil,
                                            starred: ["Priya"])
        #expect(outcome.fault == nil)
        // What the app's preferences ask for counts as the instruction's.
        primary.options.customAppPreferences = "Put it in a code block."
        outcome = try await CustomModes.run(transcript: "tell sam the meeting moved", primary: primary, backup: nil)
        #expect(outcome.text.hasPrefix("```"))
        // Nothing but our own tags is no answer.
        CustomModeServer.reset(text: "<transcript></transcript>", fails: false)
        outcome = try await CustomModes.run(transcript: "tell sam the meeting moved", primary: primary, backup: nil)
        #expect(outcome.fallbacks.first?.fallback == .failed)
        #expect(outcome.fault == nil)
    }

    @Test func failingProviderFallsBackToTheCleanUp() async throws {
        _ = heldSlotOne()
        CustomModeServer.reset(text: "", fails: true)
        var failed = false
        do {
            _ = try await CustomModes.run(transcript: Self.transcript,
                                          primary: CustomModeServer.route("m", instruction: Self.instruction), backup: nil)
        } catch {
            failed = true
        }
        #expect(failed)
        // The app then sends the ordinary clean-up, without the instruction, and inserts it.
        CustomModeServer.reset(text: "Tell Sam the meeting moved to Thursday.", fails: false)
        let cleanUp = try await SegmentedPolish.run(transcript: Self.transcript, primary: CustomModeServer.route("m"), backup: nil)
        #expect(cleanUp.text == "Tell Sam the meeting moved to Thursday.")
        #expect(CustomModeServer.systemMessages.allSatisfy { !$0.contains("<instruction>") })
    }

    // MARK: A mode's own model, the backup and a stopped redo (WO-165, WO-167)

    static let own = CustomMode(id: "notes", name: "Meeting notes", instruction: instruction, model: "own",
                                modelProvider: "openrouter")
    static let plain = CustomMode(id: "notes", name: "Meeting notes", instruction: instruction)

    /// What the mode's request is, as the session makes it from the clean-up's routes.
    private func run(_ mode: CustomMode, deadline: Double? = nil) async throws -> SegmentedPolishResult {
        let routes = CustomModes.routes(primary: CustomModeServer.route("clean"), backup: CustomModeServer.route("backup"), mode: mode)
        return try await CustomModes.run(transcript: Self.transcript, primary: routes.primary, backup: routes.backup,
                                         deadline: deadline)
    }

    /// The mode's own model takes 2 s to its first token: its answer goes in, and the backup is never asked.
    @Test func aModesOwnModelIsWaitedFor() async throws {
        CustomModeServer.reset(text: "", fails: false, behaviours: ["own": .init(delay: 2, text: "Notes: Thursday."),
                                                                    "backup": .init(text: "B")])
        let outcome = try await run(Self.own)
        #expect(outcome.text == "Notes: Thursday.")
        #expect(CustomModeServer.models == ["own"])
        #expect(outcome.billed.map(\.model) == ["own"])
        var notices = ModeBackupNotices()
        let told = notices.notice(for: Self.own, provider: .openrouter, answer: outcome)
        #expect(told == nil)
    }

    /// The mode's own model fails: the backup answers at once, and the primary is asked once. A provider doesn't bill a
    /// request it refused, so only the answer is counted.
    @Test func theBackupAnswersWhenTheModesOwnModelFails() async throws {
        for status in [500, 404] {
            CustomModeServer.reset(text: "", fails: false, behaviours: ["own": .init(status: status),
                                                                        "backup": .init(text: "Notes: Thursday.")])
            let outcome = try await run(Self.own)
            #expect(outcome.text == "Notes: Thursday.", "\(status)")
            #expect(CustomModeServer.models == ["own", "backup"], "\(status)")
            #expect(outcome.billed.map(\.model) == ["backup"], "\(status)")
            // Said once a mode, for as long as the app runs.
            var notices = ModeBackupNotices()
            let first = inLanguage(.en) { notices.notice(for: Self.own, provider: .openrouter, answer: outcome) }
            #expect(first == "“Meeting notes” ran on the backup model: its own didn't answer")
            let second = notices.notice(for: Self.own, provider: .openrouter, answer: outcome)
            #expect(second == nil)
            var other = Self.own
            other.id = "other"
            let another = notices.notice(for: other, provider: .openrouter, answer: outcome)
            #expect(another != nil)
            // Not for a mode on the clean-up's model, nor one whose model is another provider's.
            var fresh = ModeBackupNotices()
            let onCleanUps = fresh.notice(for: Self.plain, provider: .openrouter, answer: outcome)
            let elsewhere = fresh.notice(for: Self.own, provider: .openai, answer: outcome)
            #expect(onCleanUps == nil && elsewhere == nil)
        }
    }

    /// The mode's own model misses its first-token deadline: the backup answers, and the primary, which read the prompt, is
    /// counted once.
    @Test func theBackupAnswersWhenTheModesOwnModelMissesItsDeadline() async throws {
        CustomModeServer.reset(text: "", fails: false, behaviours: ["own": .init(delay: 60),
                                                                    "backup": .init(text: "Notes: Thursday.")])
        let outcome = try await run(Self.own, deadline: 1)
        #expect(outcome.text == "Notes: Thursday.")
        #expect(CustomModeServer.models == ["own", "backup"])
        #expect(outcome.billed.map(\.model) == ["backup", "own"])
        #expect(outcome.billed.last?.usage?.estimated == true)
        #expect((outcome.billed.last?.usage?.inputTokens ?? 0) > 100)
    }

    /// WO-177: the mode's own model breaks off after two tokens: the backup answers, its text only, from its start; the own
    /// model isn't asked again, and both are billed, the broken one as a cancelled one is.
    @Test func theBackupAnswersWhenTheModesOwnModelBreaksOff() async throws {
        CustomModeServer.reset(text: "", fails: false, behaviours: ["own": .init(text: "Half", breaks: true),
                                                                    "backup": .init(text: "Notes: Thursday.")])
        let routes = CustomModes.routes(primary: CustomModeServer.route("clean"), backup: CustomModeServer.route("backup"), mode: Self.own)
        let partials = Recorded<String>()
        let outcome = try await CustomModes.run(transcript: Self.transcript, primary: routes.primary, backup: routes.backup,
                                                onPartial: { partials.add($0) })
        #expect(outcome.text == "Notes: Thursday.")
        #expect(CustomModeServer.models == ["own", "backup"])
        #expect(outcome.billed.map(\.model) == ["backup", "own"])
        #expect(outcome.billed.last?.usage?.estimated == true)
        #expect((outcome.billed.last?.usage?.outputTokens ?? 0) > 0)
        // What was shown: the broken stream's text, nothing, then the backup's.
        let shown = partials.all
        #expect(shown.first?.hasPrefix("Half") == true)
        #expect(Array(shown.suffix(2)) == ["", "Notes: Thursday."])
        var notices = ModeBackupNotices()
        let told = notices.notice(for: Self.own, provider: .openrouter, answer: outcome)
        #expect(told != nil)
    }

    /// WO-177: without a backup the own model is asked a second time, as after any dropped connection, and the error is
    /// thrown.
    @Test func withoutABackupAModelThatBreaksOffIsAnError() async throws {
        CustomModeServer.reset(text: "", fails: false, behaviours: ["own": .init(text: "Half", breaks: true)])
        let routes = CustomModes.routes(primary: CustomModeServer.route("clean"), backup: nil, mode: Self.own)
        var failure: APIError?
        do {
            _ = try await CustomModes.run(transcript: Self.transcript, primary: routes.primary, backup: nil)
        } catch {
            failure = APIError.from(error)
        }
        #expect(failure != nil && failure != .cancelled)
        #expect(CustomModeServer.models == ["own", "own"])
    }

    /// WO-177: stopped while the backup is out, a run bills the request that broke off as well as the backup's.
    @Test func aStoppedRunBillsTheRequestThatBrokeOff() async throws {
        CustomModeServer.reset(text: "", fails: false, behaviours: ["own": .init(text: "Half", breaks: true),
                                                                    "backup": .init(delay: 600)])
        let routes = CustomModes.routes(primary: CustomModeServer.route("clean"), backup: CustomModeServer.route("backup"), mode: Self.own)
        let meter = RequestMeter()
        let running = Task {
            try await CustomModes.run(transcript: Self.transcript, primary: routes.primary, backup: routes.backup, meter: meter)
        }
        let start = ProcessInfo.processInfo.systemUptime
        while CustomModeServer.models.count < 2, ProcessInfo.processInfo.systemUptime - start < 20 {
            try await Task.sleep(nanoseconds: 5_000_000)
        }
        running.cancel()
        _ = await running.result
        #expect(meter.billed.map(\.model) == ["own", "backup"])
    }

    /// A mode on the clean-up's model, a short transcript, and a primary that takes 8 s: the backup joins it, after the
    /// clean-up's delay and well before the primary's answer (WO-177: the order and the answer, not how fast a busy runner
    /// is).
    @Test func aModeWithoutItsOwnModelRacesTheBackup() async throws {
        CustomModeServer.reset(text: "", fails: false, behaviours: ["clean": .init(delay: 8, text: "A"),
                                                                    "backup": .init(delay: 0.1, text: "B")])
        let start = ProcessInfo.processInfo.systemUptime
        let outcome = try await run(Self.plain)
        let took = ProcessInfo.processInfo.systemUptime - start
        #expect(CustomModeServer.models == ["clean", "backup"])
        #expect(took > 0.5 && took < 7.9, "\(took)")
        #expect(outcome.text == "B")
    }

    /// WO-167: a redo whose model never answers is stopped; the next one starts at once and ends well, and what the first
    /// one's requests are billed at is known.
    @Test func aStoppedRedoLetsTheNextOneRun() async throws {
        CustomModeServer.reset(text: "", fails: false,
                               behaviours: ["own": .init(delay: 600), "clean": .init(text: "Tell Sam the meeting moved to Thursday.")])
        var runs = RedoRuns()
        let meter = RequestMeter()
        let routes = CustomModes.routes(primary: CustomModeServer.route("clean"), backup: CustomModeServer.route("backup"), mode: Self.own)
        let started = runs.start()
        let first = try #require(started)
        let stuck = Task {
            try await CustomModes.run(transcript: Self.transcript, primary: routes.primary, backup: routes.backup, meter: meter)
        }
        let start = ProcessInfo.processInfo.systemUptime
        while CustomModeServer.models.isEmpty, ProcessInfo.processInfo.systemUptime - start < 10 {
            try await Task.sleep(nanoseconds: 5_000_000)
        }
        // Esc: the redo is over before its request has wound down.
        let stopped = runs.stop()
        #expect(stopped)
        stuck.cancel()
        let next = runs.start()
        let second = try #require(next)
        let outcome = try await SegmentedPolish.run(transcript: Self.transcript, primary: CustomModeServer.route("clean"), backup: nil)
        #expect(outcome.text == "Tell Sam the meeting moved to Thursday.")
        let endedSecond = runs.end(second)
        #expect(endedSecond)
        var cancelled = false
        do {
            _ = try await stuck.value
        } catch {
            if case .cancelled = APIError.from(error) { cancelled = true }
        }
        #expect(cancelled)
        let endedFirst = runs.end(first)
        #expect(!endedFirst)
        #expect(CustomModeServer.models == ["own", "clean"])
        #expect(meter.billed.map(\.model) == ["own"])
        #expect(meter.billed.first?.usage?.estimated == true)
    }

    // MARK: - A trial (WO-178)

    /// What `Trial.run` counted, each time it was called.
    @MainActor private final class Counted {
        var calls: [[String]] = []
    }

    @MainActor private func trial(_ mode: CustomMode, counted: Counted) async -> Trial.Outcome {
        let routes = CustomModes.routes(primary: CustomModeServer.route("clean"), backup: CustomModeServer.route("backup"), mode: mode)
        return await Trial.run(count: { billed in
            counted.calls.append(billed.map(\.model))
            return 0.25
        }, ask: { meter in
            try await CustomModes.run(transcript: Self.transcript, primary: routes.primary, backup: routes.backup, meter: meter)
        })
    }

    /// A trial of a mode asks as a dictation does, hands its text back with the model that answered, and its request is
    /// counted once.
    @MainActor @Test func aTrialAnswersAndIsCounted() async {
        CustomModeServer.reset(text: "", fails: false, behaviours: ["own": .init(text: "Notes: Thursday.")])
        let counted = Counted()
        guard case let .answered(answer) = await trial(Self.own, counted: counted) else {
            Issue.record("no answer")
            return
        }
        #expect(answer.text == "Notes: Thursday." && answer.model == "own" && answer.provider == .openrouter && !answer.isPartial)
        #expect(answer.cost == 0.25)
        #expect(answer.seconds >= 0)
        #expect(CustomModeServer.models == ["own"])
        #expect(counted.calls == [["own"]])
    }

    /// The backup's answer says it's the backup's; with both failing the trial says why, in the error's own words.
    @MainActor @Test func aTrialNamesTheBackupAndSaysWhatFailed() async {
        CustomModeServer.reset(text: "", fails: false, behaviours: ["own": .init(status: 404), "backup": .init(text: "Notes.")])
        let counted = Counted()
        guard case let .answered(answer) = await trial(Self.own, counted: counted) else {
            Issue.record("no answer")
            return
        }
        #expect(answer.model == "backup")
        CustomModeServer.reset(text: "", fails: false, behaviours: ["own": .init(status: 404), "backup": .init(status: 404)])
        guard case let .failed(reason) = await trial(Self.own, counted: counted) else {
            Issue.record("no failure")
            return
        }
        #expect(reason.contains("upstream down"), "\(reason)")
        #expect(counted.calls == [["backup"], []])
    }

    /// Stopped, a trial hands nothing back, and what its request may have cost is counted, as a stopped redo's.
    @MainActor @Test func aStoppedTrialIsCounted() async throws {
        CustomModeServer.reset(text: "", fails: false, behaviours: ["own": .init(delay: 600)])
        let counted = Counted()
        let running = Task { @MainActor in await self.trial(Self.own, counted: counted) }
        let start = ProcessInfo.processInfo.systemUptime
        while CustomModeServer.models.isEmpty, ProcessInfo.processInfo.systemUptime - start < 10 {
            try await Task.sleep(nanoseconds: 5_000_000)
        }
        running.cancel()
        let outcome = await running.value
        #expect(outcome == .stopped)
        #expect(counted.calls == [["own"]])
    }
}
