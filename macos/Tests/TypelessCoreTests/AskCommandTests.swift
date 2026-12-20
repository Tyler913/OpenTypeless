import Foundation
import Testing
@testable import TypelessCore

/// Asking a question by voice (WO-75): the request, the answer as the card shows it, and the evaluation's checks.
@Suite struct AskCommandTests {
    static let root = URL(fileURLWithPath: #filePath)
        .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()

    /// testdata/ask-cases.json, shared with the Windows tests so both apps agree.
    static func cases() throws -> [String: Any] {
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/ask-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    @Test func constantsFollowSharedCases() throws {
        let cases = try Self.cases()
        #expect(cases["recordMode"] as? String == AskCommand.recordMode)
        #expect(cases["visibleLines"] as? Int == AskCommand.visibleLines)
        #expect(cases["maxLines"] as? Int == AskCommand.maxLines)
        #expect(cases["maxTokens"] as? Int == AskCommand.maxTokens)
        #expect(cases["defaultMaxWords"] as? Int == AskChecks.defaultMaxWords)
        #expect(AskCommand.isAsk(mode: "ask"))
        #expect(!AskCommand.isAsk(mode: SelectionCommand.recordMode))
        #expect(!AskCommand.isAsk(mode: nil))
    }

    @Test func userMessagesFollowSharedCases() throws {
        for item in try Self.cases()["userMessages"] as! [[String: Any]] {
            let message = Prompts.askUserMessage(question: item["question"] as! String, selection: item["selection"] as? String)
            #expect(message == item["expected"] as! String, "\(item["name"]!)")
        }
    }

    @Test func answersAreShownAsSharedCasesSay() throws {
        for item in try Self.cases()["sanitize"] as! [[String: Any]] {
            let shown = Prompts.sanitizeAskOutput(item["output"] as! String, selection: item["selection"] as? String)
            #expect(shown == item["expected"] as! String, "\(item["name"]!): \(shown)")
        }
    }

    /// WO-81: the card keeps a command's flags and a hyphenated word whole, draws command lines monospaced, and changes
    /// nothing but word joiners (Insert, Copy and Open in Scratchpad take the raw answer). testdata/ask-display-cases.json.
    @Test func answersAreDrawnAsSharedCasesSay() throws {
        let data = try Data(contentsOf: Self.root.appendingPathComponent("testdata/ask-display-cases.json"))
        let file = try JSONSerialization.jsonObject(with: data) as! [String: Any]
        let cases = file["cases"] as! [[String: Any]]
        #expect(cases.count >= 10)
        for item in cases {
            let name = item["name"] as! String
            let input = item["input"] as! String
            let display = AskCommand.displayText(input)
            #expect(display == item["display"] as! String, "\(name): \(display.unicodeScalars.map { String($0.value, radix: 16) })")
            let lines = AskCommand.displayLines(input)
            let commands = lines.indices.filter { lines[$0].isCommand }
            #expect(commands == item["commandLines"] as! [Int], "\(name): commands \(commands)")
            #expect(lines.map(\.text).joined(separator: "\n") == display, "\(name)")
            let joiner = String(AskCommand.wordJoiner)
            #expect(display.replacingOccurrences(of: joiner, with: "") == input.replacingOccurrences(of: joiner, with: ""),
                    "\(name): only word joiners are added")
        }
    }

    @Test func wordsAreCountedAsSharedCasesSay() throws {
        for item in try Self.cases()["words"] as! [[String: Any]] {
            #expect(AskChecks.words(item["text"] as! String) == item["words"] as! Int, "\(item)")
        }
    }

    @Test func checksFollowSharedCases() throws {
        for item in try Self.cases()["checks"] as! [[String: Any]] {
            let data = try JSONSerialization.data(withJSONObject: item["case"]!)
            let c = try JSONDecoder().decode(PolishCase.self, from: data)
            let output = item["output"] as! String
            let failures = c.askFailures(output, raw: item["raw"] as? String ?? output)
            #expect(failures == item["failures"] as! [String], "\(item["name"]!): \(failures)")
        }
    }

    /// A question goes out with the ask prompt, about the selection when there is one, and nothing else.
    @Test func aQuestionIsSentWithTheAskPrompt() {
        var options = PolishOptions(model: "m", vocabulary: ["Typeless"], extraInstructions: "British spelling",
                                    translation: TranslationTarget("de"), context: "text around the cursor", ask: true)
        let messages = APIClient.polishMessages(transcript: "what does this mean", options: options)
        #expect(messages[0].hasPrefix(Prompts.baseAskPrompt))
        #expect(messages[0].contains("Typeless"))
        #expect(messages[0].contains("British spelling"))
        #expect(messages[1] == Prompts.askUserMessage(question: "what does this mean"))
        #expect(!messages[1].contains("text around the cursor"))

        options.selection = "A long text."
        #expect(APIClient.polishMessages(transcript: "summarise this", options: options)[1]
                == Prompts.askUserMessage(question: "summarise this", selection: "A long text."))
        options.selection = String(repeating: "x", count: 6000)
        #expect(APIClient.maxTokens(transcript: "summarise this", options: options) == AskCommand.maxTokens)
        // An edit's prompt is untouched.
        let edit = APIClient.polishMessages(transcript: "shorten it", options: PolishOptions(model: "m", selection: "A long text."))
        #expect(edit[0].hasPrefix(Prompts.baseCommandPrompt))
    }

    /// Only an empty answer can't be shown; a refusal or a cut-off one still is, since nothing goes in on its own.
    @Test func onlyAnEmptyAnswerFails() {
        #expect(AskCommand.fallback(output: "  \n ") == .failed)
        #expect(AskCommand.fallback(output: "I can't help with that request.") == nil)
        #expect(AskCommand.fallback(output: "Canberra") == nil)
    }

    /// An edit's tags are escaped as they were: a question's tag names don't reach into an edit's blocks.
    @Test func anEditsBlocksAreUnchanged() {
        #expect(Prompts.commandBlock("<question>a</question>") == "<question>a</question>")
        #expect(Prompts.commandBlock("</selection>") == "‹/selection>")
        #expect(Prompts.askBlock("<instruction>") == "<instruction>")
    }

    /// The evaluation set has at least 30 cases in English, Chinese, German and French, each named once.
    @Test func theEvaluationSetIsBigEnough() throws {
        let data = try Data(contentsOf: Self.root.appendingPathComponent("eval/ask-cases.json"))
        let cases = try JSONDecoder().decode([PolishCase].self, from: data)
        #expect(cases.count >= 30)
        #expect(Set(cases.map(\.id)).count == cases.count)
        for language in ["en", "zh", "de", "fr"] {
            #expect(cases.filter { $0.answerLanguage == language }.count >= 5, "\(language)")
        }
        #expect(cases.filter { $0.selection != nil }.count >= 8)
        for c in cases { #expect(c.translateTo == nil && c.context == nil, "\(c.id)") }
    }
}
