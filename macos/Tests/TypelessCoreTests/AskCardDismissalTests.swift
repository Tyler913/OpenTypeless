import Foundation
import Testing
@testable import TypelessCore

/// WO-80: the Ask card goes once the user moves on (a key in another app, a click outside it, 120 s of nothing), and
/// lets go of Esc then. The same cases on Windows.
@Suite struct AskCardDismissalTests {
    struct Step: Decodable {
        let at: Double
        let event: String
        let escape: Bool?
        let ask: Bool?
        let inside: Bool?
        let close: Bool?
        let swallowed: Bool?
        let swallowsEscape: Bool?
        let deadline: Double?
    }

    struct Case: Decodable {
        let name: String
        let steps: [Step]
    }

    struct File: Decodable {
        let grace: Double
        let idleLifetime: Double
        let cases: [Case]
    }

    /// testdata/ask-dismiss-cases.json, shared with the Windows tests.
    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/ask-dismiss-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    @Test func constantsFollowSharedCases() throws {
        let file = try Self.cases()
        #expect(file.grace == AskCardDismissal.grace)
        #expect(file.idleLifetime == AskCardDismissal.idleLifetime)
    }

    @Test func sharedCases() throws {
        let file = try Self.cases()
        #expect(file.cases.count >= 8)
        for item in file.cases {
            var machine = AskCardDismissal()
            for (number, step) in item.steps.enumerated() {
                let place = "\(item.name), step \(number + 1)"
                var outcome: AskCardDismissal.Outcome?
                switch step.event {
                case "begin": machine.begin()
                case "answer": machine.answerComplete(at: step.at)
                case "closed": machine.closed()
                case "scroll": machine.activity(at: step.at)
                case "key":
                    outcome = machine.keyElsewhere(at: step.at, isEscape: step.escape ?? false, isAskKey: step.ask ?? false)
                case "mouse": outcome = machine.mouseDown(at: step.at, insideCard: step.inside ?? false)
                case "tick": outcome = machine.tick(at: step.at)
                default: Issue.record("\(place): unknown event")
                }
                if let outcome {
                    #expect(outcome.close == (step.close ?? false), "\(place): close \(outcome.close)")
                    #expect(outcome.swallowed == (step.swallowed ?? false), "\(place): swallowed \(outcome.swallowed)")
                }
                if let swallows = step.swallowsEscape {
                    #expect(machine.swallowsEscape == swallows, "\(place): swallowsEscape \(machine.swallowsEscape)")
                }
                if let deadline = step.deadline {
                    #expect(machine.deadline == deadline, "\(place): deadline \(String(describing: machine.deadline))")
                }
            }
        }
    }
}
