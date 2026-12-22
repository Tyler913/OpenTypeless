import Foundation
import Testing
@testable import TypelessCore

/// A fake clean-up provider for the per-app mode and redo-as-a-mode runs (WO-135, WO-136): it keeps each request's
/// system message and answers with `text`. Its own class, so it can't race `CustomModeServer`'s tests.
final class ProfileModeServer: URLProtocol {
    nonisolated(unsafe) static var text = "ok"
    nonisolated(unsafe) static var systems: [String] = []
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
        let answer = Self.lock.withLock { () -> String in
            Self.systems.append(system ?? "")
            return Self.text
        }
        let escaped = answer.replacingOccurrences(of: "\"", with: "\\\"")
        let data = Data("data: {\"choices\":[{\"delta\":{\"content\":\"\(escaped)\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n".utf8)
        let response = HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: nil, headerFields: nil)!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: data)
        client?.urlProtocolDidFinishLoading(self)
    }

    static func reset(text: String) {
        lock.withLock {
            self.text = text
            systems = []
        }
    }

    static var systemMessages: [String] { lock.withLock { systems } }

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
