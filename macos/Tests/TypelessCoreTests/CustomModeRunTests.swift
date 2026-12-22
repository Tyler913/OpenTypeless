import Foundation
import Testing
@testable import TypelessCore

/// A fake clean-up provider for a custom mode's run (WO-124): it keeps each request's body, and answers with `text`, or
/// fails while `fails` is set. Separate from the other mock servers, so it can't race their tests.
final class CustomModeServer: URLProtocol {
    nonisolated(unsafe) static var text = "ok"
    nonisolated(unsafe) static var fails = false
    nonisolated(unsafe) static var bodies: [[String: Any]] = []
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
        let (answer, failing) = Self.lock.withLock { () -> (String, Bool) in
            Self.bodies.append(json)
            return (Self.text, Self.fails)
        }
        let escaped = answer.replacingOccurrences(of: "\"", with: "\\\"")
        let data = failing
            ? Data(#"{"error":{"message":"upstream down"}}"#.utf8)
            : Data("data: {\"choices\":[{\"delta\":{\"content\":\"\(escaped)\"},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n".utf8)
        let response = HTTPURLResponse(url: request.url!, statusCode: failing ? 400 : 200, httpVersion: nil, headerFields: nil)!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: data)
        client?.urlProtocolDidFinishLoading(self)
    }

    static func reset(text: String, fails: Bool) {
        lock.withLock {
            self.text = text
            self.fails = fails
            bodies = []
        }
    }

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
}
