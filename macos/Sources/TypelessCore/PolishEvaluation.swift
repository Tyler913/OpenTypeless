import Foundation
import Darwin

/// Evaluation-only accounting. The normal App request and retry path is deliberately untouched.
public struct EvaluationUsage: Codable, Sendable, Equatable {
    public var prompt_tokens: Int?
    public var completion_tokens: Int?
    public var total_tokens: Int?
    public var cost: Double?

    public init(prompt_tokens: Int? = nil, completion_tokens: Int? = nil, total_tokens: Int? = nil, cost: Double? = nil) {
        self.prompt_tokens = prompt_tokens
        self.completion_tokens = completion_tokens
        self.total_tokens = total_tokens
        self.cost = cost
    }
}

public struct EvaluationAttempt: Codable, Sendable {
    public var requestID: String?
    public var responseModel: String?
    public var provider: String?
    public var usage: EvaluationUsage?
    public var costSource: String?
    public var finishReason: String?
    public var httpStatus: Int?
    public var error: String?
    public var billingErrors: [String] = []
    public var rawOutput = ""
    public var output = ""
    public var seconds = 0.0
    /// Time to the first content token: what a hedged request waits on.
    public var firstTokenSeconds: Double?
    public var retryCount = 0
    public var receivedDone = false
    public var truncated: Bool { finishReason == "length" }

    public init() {}

    public mutating func consume(_ line: String) {
        guard line.hasPrefix("data:") else { return }
        let payload = line.dropFirst(5).trimmingCharacters(in: .whitespaces)
        if payload == "[DONE]" { receivedDone = true; return }
        guard let data = payload.data(using: .utf8),
              let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            error = "malformed SSE data"; return
        }
        requestID = obj["id"] as? String ?? requestID
        responseModel = obj["model"] as? String ?? responseModel
        provider = obj["provider"] as? String ?? provider
        if let u = obj["usage"] as? [String: Any],
           let bytes = try? JSONSerialization.data(withJSONObject: u),
           let parsed = try? JSONDecoder().decode(EvaluationUsage.self, from: bytes) {
            usage = parsed
            if let cost = parsed.cost, cost.isFinite, cost >= 0 { costSource = "stream.usage.cost" }
            else { usage?.cost = nil }
        }
        for event in SSEParser().parse(line: line) {
            switch event {
            case let .content(piece): rawOutput += piece
            case let .finished(reason): finishReason = reason
            case let .error(message, _): error = message
            case .done: receivedDone = true
            case .usage: break // read from the raw chunk above, with the evaluation's own fields
            }
        }
    }
}

public struct EvaluationPlan: Codable, Sendable {
    public let model: String
    public let bodyJSON: String
    public let upperBoundUSD: Double
    public let inputTokenBound: Int
    public let outputTokenBound: Int
    /// The request carries text around the cursor, so its output is cleaned of that as the app's is. Optional, so a plan
    /// saved before it existed still reads.
    public var sentContext: Bool?
    /// The request asks a question (see `AskCommand`), so its output is cleaned up as an answer. Optional, like
    /// `sentContext`.
    public var ask: Bool?
}

extension APIClient {
    /// Reuses production prompt/body, adding only evaluation routing price/supported-parameter guards.
    public func evaluationPlan(transcript: String, options: PolishOptions,
                               promptPrice: Double, completionPrice: Double, providerTag: String? = nil,
                               providerRouting: [String: Any]? = nil) throws -> EvaluationPlan {
        guard isOpenRouter, promptPrice.isFinite, completionPrice.isFinite,
              promptPrice >= 0, completionPrice >= 0,
              options.modelInfo?.supportedParameters.contains("max_tokens") == true else {
            throw APIError.badResponse("evaluation requires verified prices and max_tokens support")
        }
        // Same request and routing as the app, so latency and reliability match what users see.
        // (Price caps here once pinned models to overloaded cheap endpoints and skewed the results.)
        var body = polishBody(transcript: transcript, options: options, includeOptional: true)
        // Byte-level upper estimate plus ample chat-template overhead; 20% billing safety margin.
        let messages = body["messages"] as! [[String: String]]
        if let providerRouting {
            // Comparing routing preferences (e.g. sorting by latency vs throughput).
            body["provider"] = providerRouting
        }
        if let providerTag {
            // Explicitly benchmarking a single upstream provider.
            body["provider"] = ["only": [providerTag], "allow_fallbacks": false]
        }
        let inputBound = messages.reduce(2048) { $0 + ($1["content"] ?? "").utf8.count }
        let outputBound = body["max_tokens"] as! Int
        let upper = (Double(inputBound) * promptPrice + Double(outputBound) * completionPrice) * 1.2
        let data = try JSONSerialization.data(withJSONObject: body, options: [.sortedKeys])
        return EvaluationPlan(model: options.model, bodyJSON: String(decoding: data, as: UTF8.self),
                              upperBoundUSD: upper, inputTokenBound: inputBound, outputTokenBound: outputBound,
                              sentContext: Prompts.contextBlock(options.context) != nil, ask: options.ask ? true : nil)
    }

    /// One attempt only: failures and missing billing remain visible, with no hidden retries.
    public func evaluatePolish(plan: EvaluationPlan) async -> EvaluationAttempt {
        var result = EvaluationAttempt()
        let start = ProcessInfo.processInfo.systemUptime
        do {
            var req = try request(path: "chat/completions", idleTimeout: 25)
            req.setValue("text/event-stream", forHTTPHeaderField: "Accept")
            req.httpBody = Data(plan.bodyJSON.utf8)
            let (bytes, response) = try await session.bytes(for: req)
            let http = response as? HTTPURLResponse
            result.httpStatus = http?.statusCode
            result.requestID = http?.value(forHTTPHeaderField: "X-Generation-Id")
            guard let status = http?.statusCode, (200..<300).contains(status) else {
                var data = Data()
                for try await b in bytes { data.append(b); if data.count >= 4096 { break } }
                throw APIError.http(status: http?.statusCode ?? 0, message: Self.errorMessage(from: data))
            }
            for try await line in ByteLines(bytes) {
                result.consume(line)
                if result.firstTokenSeconds == nil, !result.rawOutput.isEmpty {
                    result.firstTokenSeconds = ProcessInfo.processInfo.systemUptime - start
                }
                if result.receivedDone { break }
            }
            if !result.receivedDone && result.error == nil { result.error = "stream ended without DONE" }
            if result.finishReason == nil && result.error == nil { result.error = "missing finish_reason" }
            result.output = plan.ask == true ? Prompts.sanitizeAskOutput(result.rawOutput)
                : Prompts.sanitizePolishOutput(result.rawOutput, sentContext: plan.sentContext == true)
            if result.output.isEmpty && result.error == nil { result.error = "empty output" }
        } catch { result.error = error.localizedDescription }
        result.seconds = ProcessInfo.processInfo.systemUptime - start
        // Billing lookup is excluded from user-visible completion latency. Never infer zero cost.
        if result.usage?.cost == nil, let id = result.requestID {
            for delay in [0.5, 1.5, 3.0] {
                try? await Task.sleep(nanoseconds: UInt64(delay * 1e9))
                do {
                    var components = URLComponents(url: url("generation"), resolvingAgainstBaseURL: false)!
                    components.queryItems = [URLQueryItem(name: "id", value: id)]
                    var req = try request(path: "generation", idleTimeout: 15)
                    req.url = components.url; req.httpMethod = "GET"
                    let (data, response) = try await session.data(for: req)
                    guard let http = response as? HTTPURLResponse, http.statusCode == 200,
                          let obj = try JSONSerialization.jsonObject(with: data) as? [String: Any],
                          let bill = obj["data"] as? [String: Any],
                          let cost = bill["total_cost"] as? Double, cost.isFinite, cost >= 0 else {
                        throw APIError.badResponse("generation billing unavailable")
                    }
                    result.usage = EvaluationUsage(prompt_tokens: bill["native_tokens_prompt"] as? Int,
                                                   completion_tokens: bill["native_tokens_completion"] as? Int,
                                                   total_tokens: nil, cost: cost)
                    result.costSource = "generation.total_cost"
                    result.provider = bill["provider_name"] as? String ?? result.provider
                    break
                } catch { result.billingErrors.append(error.localizedDescription) }
            }
        }
        return result
    }
}

/// Durable reservations survive cancellation/crashes. Hold an exclusive process lock for the run.
/// Unknown costs keep their entire reservation, including HTTP errors with no generation ID.
public final class EvaluationBudget {
    public struct Entry: Codable {
        public let id: String
        public let upperBound: Double
        public var cost: Double?
        public var requestID: String?
    }
    public struct State: Codable {
        public let limit: Double
        public var entries: [Entry]
        public var spent: Double { entries.compactMap(\.cost).reduce(0, +) }
        public var reserved: Double { entries.filter { $0.cost == nil }.map(\.upperBound).reduce(0, +) }
    }
    public private(set) var state: State
    private let url: URL
    private let fd: Int32
    public init(url: URL, limit: Double) throws {
        guard limit > 0, limit <= 2, limit.isFinite else { throw APIError.badResponse("budget must be in (0, 2]") }
        self.url = url
        fd = Darwin.open(url.path + ".lock", O_CREAT | O_RDWR, S_IRUSR | S_IWUSR)
        guard fd >= 0 else { throw APIError.badResponse("cannot open budget lock") }
        guard flock(fd, LOCK_EX | LOCK_NB) == 0 else {
            close(fd); throw APIError.badResponse("another evaluation owns this budget")
        }
        do {
            if FileManager.default.fileExists(atPath: url.path) {
                state = try JSONDecoder().decode(State.self, from: Data(contentsOf: url))
                guard state.limit == limit else { throw APIError.badResponse("cannot change existing budget limit") }
            } else { state = State(limit: limit, entries: []) }
        } catch { close(fd); throw error }
    }
    deinit { flock(fd, LOCK_UN); close(fd) }
    private func save() throws {
        try JSONEncoder().encode(state).write(to: url, options: .atomic)
        try FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: url.path)
    }
    public func check(next: Double, future: Double = 0) throws {
        guard next.isFinite, future.isFinite, next >= 0, future >= 0,
              state.spent + state.reserved + next + future <= state.limit else {
            throw APIError.badResponse("budget exhausted: paid + unresolved/in-flight + next + future exceeds cap")
        }
    }
    public func reserve(_ upper: Double, future: Double = 0) throws -> String {
        try check(next: upper, future: future)
        let id = UUID().uuidString
        state.entries.append(Entry(id: id, upperBound: upper, cost: nil, requestID: nil))
        try save() // Must be durable BEFORE any network request.
        return id
    }
    public func settle(_ id: String, cost: Double?, requestID: String?) throws {
        guard let i = state.entries.firstIndex(where: { $0.id == id }) else { throw APIError.badResponse("unknown reservation") }
        if let cost, (!cost.isFinite || cost < 0) { throw APIError.badResponse("invalid billed cost") }
        state.entries[i].cost = cost
        state.entries[i].requestID = requestID
        try save()
        if let cost, cost > state.entries[i].upperBound {
            throw APIError.badResponse("billing exceeded conservative bound; stop and audit")
        }
    }
}

/// Case-independent measures of how much a clean-up changed the speaker's text.
public enum PolishMetrics {
    /// Fillers and correction phrases the clean-up is supposed to remove.
    static let removableLatin: Set<String> = [
        "um", "uh", "umm", "uhh", "er", "ah", "oh", "like", "so", "ok", "okay", "yeah", "well",
        "actually", "basically", "mean", "you", "know", "wait", "no", "sorry", "scratch", "that",
    ]

    /// Share of the English words in a mostly-Chinese input that survive in the output. Translating
    /// "dark mode" to 深色模式 lowers it; recognition fixes like "swift UI" → SwiftUI don't.
    /// Returns nil when the input is mostly English or has no English words worth checking.
    public static func latinRetention(input: String, output: String, ignoring: [String] = []) -> Double? {
        // A Chinese character is roughly one word: compare counts to find the host language.
        let cjk = input.unicodeScalars.filter(TranscriptJoiner.isCJK).count
        guard cjk >= latinWords(input).count else { return nil }
        let ignored = Set(ignoring.flatMap(latinWords))
        let words = Set(latinWords(input)).subtracting(removableLatin).subtracting(ignored).filter { $0.count > 1 }
        guard !words.isEmpty else { return nil }
        let haystack = output.lowercased().filter { !$0.isWhitespace && $0 != "-" }
        return Double(words.filter { haystack.contains($0) }.count) / Double(words.count)
    }

    /// Character-level similarity (1 − normalised edit distance) after dropping whitespace and
    /// punctuation, so spacing and punctuation fixes don't count as edits.
    public static func similarity(_ a: String, _ b: String) -> Double {
        let x = Array(normalized(a)), y = Array(normalized(b))
        if x.isEmpty || y.isEmpty { return x.count == y.count ? 1 : 0 }
        return 1 - Double(distance(x, y)) / Double(max(x.count, y.count))
    }

    /// Edit distance between two normalised texts.
    static func distance(_ x: [Character], _ y: [Character]) -> Int {
        let (start, n, m) = between(x, y)
        return EditTable(x[start..<(start + n)], y[start..<(start + m)]).distance
    }

    /// What is left of two texts between the start and the end they share, which never change the distance and after a
    /// small fix to a long text are nearly all of it: where it starts, and how long it is in `x` and in `y`.
    private static func between<Letter: Equatable>(_ x: [Letter], _ y: [Letter]) -> (start: Int, n: Int, m: Int) {
        var start = 0
        while start < x.count, start < y.count, x[start] == y[start] { start += 1 }
        var end = 0
        while end < x.count - start, end < y.count - start, x[x.count - 1 - end] == y[y.count - 1 - end] { end += 1 }
        return (start, x.count - start - end, y.count - start - end)
    }

    /// Four letters in a row of a normalised text.
    struct Gram: Hashable {
        static let length = 4
        let a, b, c, d: UInt32
    }

    /// Every run of four letters, by where it starts.
    static func grams(_ text: [UInt32]) -> [Gram] {
        guard text.count >= Gram.length else { return [] }
        return (0...(text.count - Gram.length)).map { Gram(a: text[$0], b: text[$0 + 1], c: text[$0 + 2], d: text[$0 + 3]) }
    }

    /// One place where `y` differs from `x`: the letters of `y` there (positions), and how many of `x`'s it replaces.
    struct Edit: Equatable {
        let output: Range<Int>
        let replaced: Int
    }

    /// Where `y` differs from `x`, by an edit-distance alignment of the two: each run of changes between letters they
    /// share. Nil for texts too long to align here (over `maxCells` pairs of letters, a table that size in bytes).
    static func edits(_ x: [UInt32], _ y: [UInt32], maxCells: Int = 8_000_000) -> [Edit]? {
        let (start, n, m) = between(x, y)
        guard n * m <= maxCells else { return nil }
        let table = EditTable(x[start..<(start + n)], y[start..<(start + m)], traced: true)
        // Back from the end; a run of changes ends at the next shared letter.
        var runs: [Edit] = []
        var i = n, j = m
        var runEnd: Int?
        var replaced = 0
        while i > 0 || j > 0 {
            let move: EditTable.Move = i == 0 ? .added : j == 0 ? .leftOut
                : x[start + i - 1] == y[start + j - 1] ? .same : table.change(i, j)
            if move == .same {
                if let runEnd { runs.append(Edit(output: (start + j)..<(start + runEnd), replaced: replaced)) }
                runEnd = nil
                replaced = 0
                i -= 1
                j -= 1
                continue
            }
            if runEnd == nil { runEnd = j }
            switch move {
            case .replaced: i -= 1; j -= 1; replaced += 1
            case .leftOut: i -= 1; replaced += 1
            default: j -= 1
            }
        }
        if let runEnd { runs.append(Edit(output: start..<(start + runEnd), replaced: replaced)) }
        return runs.reversed()
    }

    /// `normalized`, as Unicode scalar values, which compare far faster than characters.
    static func scalars(_ text: String) -> [UInt32] {
        normalized(text).unicodeScalars.map(\.value)
    }

    static func latinWords(_ text: String) -> [String] {
        text.lowercased().split { !($0.isASCII && ($0.isLetter || $0.isNumber)) }.map(String.init)
            .filter { $0.first?.isLetter == true }
    }

    /// Built once: fetching the three sets again for every character was most of the time spent comparing long texts.
    private static let ignored = CharacterSet.whitespacesAndNewlines.union(.punctuationCharacters).union(.symbols)

    static func normalized(_ text: String) -> String {
        String(text.lowercased().unicodeScalars.filter { !ignored.contains($0) }.map(Character.init))
    }
}

/// The edit-distance table of `x` (its rows) and `y` (its columns), worked out 64 cells at a time (Myers 1999): two cells
/// next to each other differ by at most one, so a column is kept as one bit per row for where it goes up by one and one for
/// where it goes down. The guards compare every part of a long dictation once its last answer is in, and cell by cell two
/// hours of it took most of a second before the text went in.
struct EditTable {
    /// How a cell was reached: the same letter, another in its place, a letter of `x` left out, or one of `y` added.
    enum Move { case same, replaced, leftOut, added }

    private(set) var distance: Int
    /// Numbers of 64 bits in a column.
    private let words: Int
    /// For `change`, a bit per cell, column by column: reached by putting another letter in its place, and by leaving one out.
    private var replaces: [UInt64] = []
    private var leavesOut: [UInt64] = []

    /// `traced`: keeps what `change` needs.
    init<Letter: Hashable>(_ x: ArraySlice<Letter>, _ y: ArraySlice<Letter>, traced: Bool = false) {
        words = (x.count + 63) / 64
        distance = x.isEmpty ? y.count : x.count
        guard !x.isEmpty, !y.isEmpty else { return }
        // Where in `x` each of its letters is, a bit per row.
        var numbers: [Letter: Int] = [:]
        var places: [UInt64] = []
        for (row, letter) in x.enumerated() {
            let number = numbers[letter, default: numbers.count]
            if number == numbers.count {
                numbers[letter] = number
                places.append(contentsOf: repeatElement(0, count: words))
            }
            places[number * words + row / 64] |= 1 << UInt64(row % 64)
        }
        if traced {
            replaces.reserveCapacity(words * y.count)
            leavesOut.reserveCapacity(words * y.count)
        }
        // Where the column goes up by one from the row above, and down by one; the first one counts the rows.
        var up = [UInt64](repeating: .max, count: words)
        var down = [UInt64](repeating: 0, count: words)
        let lastRow: UInt64 = 1 << UInt64((x.count - 1) % 64)
        for letter in y {
            let number = numbers[letter]
            // The same from the column before, for the row above each one: the top row goes up by one every column.
            var carriedUp: UInt64 = 1, carriedDown: UInt64 = 0
            for word in 0..<words {
                let same = number.map { places[$0 * words + word] } ?? 0
                let before = up[word], beforeDown = down[word]
                let matched = same | carriedDown
                let level = (((matched & before) &+ before) ^ before) | matched | beforeDown
                var right = beforeDown | ~(level | before), rightDown = before & level
                if word == words - 1 { distance += (right & lastRow != 0 ? 1 : 0) - (rightDown & lastRow != 0 ? 1 : 0) }
                let nextUp = right >> 63, nextDown = rightDown >> 63
                right = right << 1 | carriedUp
                rightDown = rightDown << 1 | carriedDown
                (carriedUp, carriedDown) = (nextUp, nextDown)
                let steady = same | beforeDown
                up[word] = rightDown | ~(steady | right)
                down[word] = right & steady
                guard traced else { continue }
                // Another letter in its place costs one more than the cell up and to the left: one step of the two from there
                // goes up by one and the other stays.
                replaces.append((up[word] & ~(right | rightDown)) | (right & ~(up[word] | down[word])))
                leavesOut.append(up[word])
            }
        }
    }

    /// How the cell of row `i` and column `j` (from 1), whose letters differ, was reached. Ties go in the order of `Move`,
    /// as on Windows.
    func change(_ i: Int, _ j: Int) -> Move {
        let word = (j - 1) * words + (i - 1) / 64, bit: UInt64 = 1 << UInt64((i - 1) % 64)
        return replaces[word] & bit != 0 ? .replaced : leavesOut[word] & bit != 0 ? .leftOut : .added
    }
}

/// One case of an evaluation set (eval/*.json) and the checks its output must pass: the strings it must and must not
/// contain, and, where the case asks, how it's laid out (paragraphs, list items) and how long it is. Every output is also
/// checked for stock phrases the speaker didn't say (`PolishChecks.stockPhrases`). The same as the Windows app's, so a
/// set passes or fails alike on both.
public struct PolishCase: Codable, Sendable {
    public let id: String
    public let input: String
    public var mustContain: [String]?
    public var mustNotContain: [String]?
    public var anyOf: [[String]]?
    /// Translate into this language (a `TranslationTarget` id) instead of cleaning up, as translation mode does.
    public var translateTo: String?
    /// Text around the cursor sent with the transcript (see CursorContext), as the app would.
    public var context: String?
    /// The layout of the app it's dictated into (a `TextLayout` raw value); the prompt's own when absent.
    public var layout: String?
    /// The speech-to-text language set ("" or absent auto-detects), which picks the examples sent with it.
    public var language: String?
    /// How many paragraphs the output may have, [least, most] (see `TextShape`).
    public var paragraphs: [Int]?
    /// How many list items the output may have, [least, most]; [0, 0] for none.
    public var listItems: [Int]?
    /// The output's length as a share of the input's, [least, most], once the input's fillers and the strings the output
    /// must not contain are left out (see `PolishChecks.lengthRatio`): [0.8, 1.2] for a clean-up that only mends.
    public var length: [Double]?
    /// A question's (`--ask`): the text selected when it was asked, which it's about.
    public var selection: String?
    /// A follow-up's (`--ask`, WO-88): the questions asked before it and their answers, oldest first, sent as the app sends
    /// them (see `AskCommand.earlierTurns`).
    public var earlier: [AskTurn]?
    /// A question's: the longest its answer may be, in words (see `AskChecks.words`); `AskChecks.defaultMaxWords` when
    /// absent.
    public var maxWords: Int?
    /// A question's: the language its answer must be in ("en", "zh", "de", "fr"…), where that can be told.
    public var answerLanguage: String?

    public var textLayout: TextLayout { layout.flatMap(TextLayout.init(rawValue:)) ?? .natural }

    /// What's wrong with `output` as this case's answer; empty when nothing is.
    public func failures(_ output: String) -> [String] {
        var failures: [String] = []
        for s in mustContain ?? [] where !output.contains(s) { failures.append("missing “\(s)”") }
        for s in mustNotContain ?? [] where output.contains(s) { failures.append("still has “\(s)”") }
        for g in anyOf ?? [] where !g.contains(where: output.contains) {
            failures.append("none of [\(g.joined(separator: ", "))]")
        }
        let shape = TextShape.of(output)
        if let range = paragraphs, range.count == 2, shape.paragraphs < range[0] || shape.paragraphs > range[1] {
            failures.append("\(shape.paragraphs) paragraphs, not \(range[0])–\(range[1])")
        }
        if let range = listItems, range.count == 2, shape.listItems < range[0] || shape.listItems > range[1] {
            failures.append("\(shape.listItems) list items, not \(range[0])–\(range[1])")
        }
        if let range = length, range.count == 2 {
            let ratio = PolishChecks.lengthRatio(input: input, output: output, removed: mustNotContain ?? [])
            if ratio < range[0] || ratio > range[1] {
                failures.append(String(format: "length %.2f of the input, not %.2f–%.2f", ratio, range[0], range[1]))
            }
        }
        for phrase in PolishChecks.addedStockPhrases(input: input, output: output) { failures.append("stock phrase “\(phrase)”") }
        return failures
    }

    /// What's wrong with `output` as this case's answer to a question (see `AskChecks`): the case's own checks, and an
    /// answer's. `raw`: the answer as it came, before the card's clean-up.
    public func askFailures(_ output: String, raw: String) -> [String] {
        failures(output) + AskChecks.failures(output: output, raw: raw, maxWords: maxWords, language: answerLanguage)
    }
}

/// How a text is laid out: its paragraphs (blocks between blank lines with any text that isn't a list item) and list items.
public struct TextShape: Equatable, Sendable {
    public let paragraphs: Int
    public let listItems: Int

    public init(paragraphs: Int, listItems: Int) {
        self.paragraphs = paragraphs
        self.listItems = listItems
    }

    public static func of(_ text: String) -> TextShape {
        var paragraphs = 0, items = 0
        var prose = false
        for raw in text.replacingOccurrences(of: "\r\n", with: "\n").components(separatedBy: "\n") + [""] {
            let line = raw.trimmingCharacters(in: .whitespacesAndNewlines)
            if line.isEmpty {
                if prose { paragraphs += 1 }
                prose = false
            } else if Prompts.listMarkerLength(line) > 0 {
                items += 1
            } else {
                prose = true
            }
        }
        return TextShape(paragraphs: paragraphs, listItems: items)
    }
}

/// The evaluation's checks of how a clean-up reads, beyond the strings a case names.
public enum PolishChecks {
    /// Stock phrases of written-up text, lower-case, that a clean-up must never add (the prompt names the commonest): one
    /// in an output and not in its input fails the case, in any language.
    public static let stockPhrases = [
        "值得一提的是", "综合来看", "总的来说", "总而言之", "进行优化", "需要注意的是", "值得注意的是",
        "it's worth noting", "it is worth noting", "in conclusion", "furthermore", "moreover", "overall,",
        "注目すべき", "総合的に見て", "まとめると",
        "주목할 만한", "결론적으로", "종합적으로",
        "cabe destacar", "en conclusión", "en resumen",
        "vale ressaltar", "vale destacar", "em conclusão", "em resumo",
        "il convient de noter", "en conclusion", "en résumé",
        "es ist erwähnenswert", "zusammenfassend", "abschließend",
        "стоит отметить", "в заключение", "подводя итог",
    ]

    /// The stock phrases in `output` that weren't in `input`.
    public static func addedStockPhrases(input: String, output: String) -> [String] {
        let said = input.lowercased().replacingOccurrences(of: "’", with: "'")
        let written = output.lowercased().replacingOccurrences(of: "’", with: "'")
        return stockPhrases.filter { written.contains($0) && !said.contains($0) }
    }

    /// Fillers that are never words of their own, wherever they stand (in Chinese, Japanese and Korean text they needn't
    /// be set off by spaces).
    static let fillerRuns = ["嗯", "呃", "えーと", "えっと", "あのー", "ええと"]

    /// Fillers that count only as words of their own, lower-case ("um", but not the "um" in "summary").
    static let fillerWords: Set<String> = ["um", "uh", "umm", "uhh", "erm", "ehm", "eh", "euh", "ähm", "äh", "음", "어", "ну", "э"]

    /// The length of `output` as a share of `input`'s, both in letters (see `PolishMetrics.similarity`: white space and
    /// punctuation don't count), once the input's fillers and every one of `removed` (the strings the output must not
    /// contain: replaced values, correction phrases) are left out of it: what a clean-up that only mends keeps.
    public static func lengthRatio(input: String, output: String, removed: [String]) -> Double {
        var basis = input
        for s in removed + fillerRuns where !s.isEmpty { basis = basis.replacingOccurrences(of: s, with: "") }
        let fillers = ExampleLanguage.words(basis).filter(fillerWords.contains)
            .reduce(0) { $0 + PolishMetrics.normalized($1).unicodeScalars.count }
        let letters = max(1, PolishMetrics.normalized(basis).unicodeScalars.count - fillers)
        return Double(PolishMetrics.normalized(output).unicodeScalars.count) / Double(letters)
    }
}
