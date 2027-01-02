import Foundation
import Testing
@testable import TypelessCore

/// Word counts, request usage and pricing, and the ledger behind the Home page.
@Suite struct UsageTests {
    /// testdata/usage-cases.json, shared with the Windows tests so both apps agree.
    static func cases() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/usage-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    @Test func wordCountsMatchSharedCases() throws {
        for item in try Self.cases()["wordCounts"] as! [[String: Any]] {
            let text = item["text"] as! String
            #expect(WordCount.count(text) == item["words"] as! Int, "\(text)")
        }
    }

    @Test func costsMatchSharedCases() throws {
        for item in try Self.cases()["costs"] as! [[String: Any]] {
            let u = item["usage"] as! [String: Any]
            let usage = RequestUsage(inputTokens: u["input"] as? Int, outputTokens: u["output"] as? Int,
                                     audioSeconds: RequestUsage.number(u["seconds"]), cost: RequestUsage.number(u["cost"]),
                                     estimated: u["estimated"] as? Bool ?? false)
            let price = ModelPrice(json: item["price"])
            let preferReported = item["preferReported"] as! Bool
            let cost = item["kind"] as! String == "chat"
                ? CostEstimator.chat(usage, price: price, preferReported: preferReported)
                : CostEstimator.transcription(usage, price: price, preferReported: preferReported)
            if let expected = RequestUsage.number(item["expected"]) {
                #expect(cost.map { abs($0 - expected) < 1e-12 } == true, "\(item): got \(String(describing: cost))")
            } else {
                #expect(cost == nil, "\(item)")
            }
        }
    }

    @Test func timeSavedMatchesSharedCases() throws {
        for item in try Self.cases()["timeSaved"] as! [[String: Any]] {
            let totals = UsageTotals(words: item["words"] as! Int, dictations: 1, speakingSeconds: RequestUsage.number(item["seconds"])!)
            let wpm = RequestUsage.number(item["typingWPM"])!
            #expect(abs(totals.typingSeconds(wordsPerMinute: wpm) - RequestUsage.number(item["typingSeconds"])!) < 1e-6)
            #expect(abs(totals.savedSeconds(wordsPerMinute: wpm) - RequestUsage.number(item["savedSeconds"])!) < 1e-6)
            if let speaking = RequestUsage.number(item["speakingWPM"]) {
                #expect(totals.speakingWordsPerMinute.map { abs($0 - speaking) < 1e-6 } == true)
            } else {
                #expect(totals.speakingWordsPerMinute == nil)
            }
        }
    }

    /// testdata/usage-busy-cases.json: time saved against the whole time a dictation took (speaking, then waiting for
    /// the text), with days from before that was kept estimated. Shared with the Windows tests.
    static func busyCases() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/usage-busy-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    /// A ledger read from the days of a case, written as usage.json keeps them.
    static func ledger(days: Any) throws -> UsageLedger {
        let data = try JSONSerialization.data(withJSONObject: ["version": 1, "days": days])
        return UsageLedger(jsonData: data)
    }

    @Test func busyTimeMatchesSharedCases() throws {
        let cases = try Self.busyCases()["totals"] as! [[String: Any]]
        #expect(cases.count >= 6)
        for item in cases {
            let name = item["name"] as! String
            let ledger = try Self.ledger(days: item["days"]!)
            let totals = ledger.totals(from: (item["from"] as? String).flatMap { CalendarDay(key: $0) },
                                       to: (item["to"] as? String).flatMap { CalendarDay(key: $0) })
            let wpm = RequestUsage.number(item["typingWPM"])!
            #expect(abs(ledger.estimatedWait - RequestUsage.number(item["estimatedWait"])!) < 1e-9, "\(name)")
            #expect(abs(totals.busySeconds - RequestUsage.number(item["busySeconds"])!) < 1e-9, "\(name)")
            #expect(abs(totals.savedSeconds(wordsPerMinute: wpm) - RequestUsage.number(item["savedSeconds"])!) < 1e-9, "\(name)")
        }
    }

    @Test func addingBusyTimeMatchesSharedCases() throws {
        for item in try Self.busyCases()["adding"] as! [[String: Any]] {
            let name = item["name"] as! String
            var ledger = try Self.ledger(days: item["days"]!)
            for add in item["add"] as! [[String: Any]] {
                ledger.addDictation(on: CalendarDay(key: add["day"] as! String)!, words: add["words"] as! Int,
                                    seconds: RequestUsage.number(add["seconds"])!, busySeconds: RequestUsage.number(add["busy"]))
            }
            for (key, value) in item["expected"] as! [String: Any] {
                let expected = value as! [String: Any]
                let day = try #require(ledger.day(CalendarDay(key: key)!), "\(name)")
                #expect(day.words == expected["words"] as! Int, "\(name)")
                #expect(day.dictations == expected["dictations"] as! Int, "\(name)")
                #expect(abs(day.speakingSeconds - RequestUsage.number(expected["seconds"])!) < 1e-9, "\(name)")
                #expect(day.busySeconds.map { abs($0 - RequestUsage.number(expected["busy"])!) < 1e-9 } == true, "\(name)")
            }
        }
        // Kept as "busy" in usage.json, and left out on a day without it.
        var written = UsageLedger()
        written.addDictation(on: CalendarDay(year: 2026, month: 12, day: 12), words: 100, seconds: 20, busySeconds: 22)
        written.addCost(on: CalendarDay(year: 2026, month: 12, day: 11), transcription: 0.001, cleanup: 0, unpriced: 0)
        let text = String(decoding: written.jsonData()!, as: UTF8.self)
        #expect(text.components(separatedBy: "\"busy\"").count == 2)
        #expect(UsageLedger(jsonData: written.jsonData()!) == written)
    }

    @Test func spendMatchesSharedCases() throws {
        let cases = try Self.cases()["spend"] as! [[String: Any]]
        #expect(cases.count >= 8)
        for item in cases {
            // Not RequestUsage.number, which refuses the negative case.
            let usd = (item["usd"] as! NSNumber).doubleValue
            #expect(UsageFormat.spend(usd) == item["text"] as! String, "\(usd)")
        }
        // A single dictation's cost keeps its precision.
        #expect(UsageFormat.money(0.175) == "$0.175")
    }

    /// Rates and single costs round half away from zero on both apps ("Out $4.13 / 1M tokens", not $4.12 on one).
    @Test func ratesAndMoneyMatchSharedCases() throws {
        for (key, write) in [("rates", UsageFormat.rate), ("money", UsageFormat.money)] as [(String, (Double) -> String)] {
            let cases = try Self.cases()[key] as! [[String: Any]]
            #expect(!cases.isEmpty)
            for item in cases {
                let usd = (item["usd"] as! NSNumber).doubleValue
                #expect(write(usd) == item["text"] as! String, "\(key) \(usd)")
            }
        }
    }

    private func json(_ text: String) -> Any { try! JSONSerialization.jsonObject(with: Data(text.utf8)) }

    @Test func parsesUsageFromTranscriptionsAndChat() {
        let stt = RequestUsage.parse(json(#"{"seconds":9.2,"total_tokens":113,"input_tokens":83,"output_tokens":30,"cost":0.000508}"#))
        #expect(stt == RequestUsage(inputTokens: 83, outputTokens: 30, audioSeconds: 9.2, cost: 0.000508))
        let chat = RequestUsage.parse(json(#"{"prompt_tokens":194,"completion_tokens":2,"total_tokens":196,"cost":0.95}"#))
        #expect(chat == RequestUsage(inputTokens: 194, outputTokens: 2, cost: 0.95))
        #expect(RequestUsage.parse(json(#"{"type":"duration"}"#)) == nil)
        #expect(RequestUsage.parse(nil) == nil)
        #expect(RequestUsage.parse(json(#"{"cost":-1}"#)) == nil)

        let events = SSEParser().parse(line: #"data: {"choices":[{"delta":{},"finish_reason":"stop"}],"usage":{"prompt_tokens":10,"completion_tokens":5,"cost":0.0001}}"#)
        #expect(events.contains(.usage(RequestUsage(inputTokens: 10, outputTokens: 5, cost: 0.0001))))
        #expect(events.contains(.finished(reason: "stop")))
    }

    @Test func estimatesTokensFromText() {
        #expect(TokenEstimate.count("") == 0)
        #expect(TokenEstimate.count("你好世界") == 4)
        #expect(TokenEstimate.count("hello world") == 3) // 11 characters / 4, rounded up
    }

    @Test func openRouterBodyHasNoStreamOptions() {
        let body = APIClient(endpoint: .openRouter(apiKey: "k")).polishBody(transcript: "x", options: PolishOptions(model: "m"), includeOptional: true)
        #expect(body["stream_options"] == nil) // OpenRouter always reports usage; the parameter is deprecated there
        let custom = APIClient(endpoint: ProviderEndpoint(id: .custom, baseURL: URL(string: "https://example.com/v1")!, apiKey: ""))
            .polishBody(transcript: "x", options: PolishOptions(model: "m"), includeOptional: true)
        #expect((custom["stream_options"] as? [String: Bool])?["include_usage"] == true)
    }

    @Test func parsesOpenRouterPrices() {
        let data = Data("""
            {"data":[
              {"id":"google/gemini-3.8-flash","pricing":{"prompt":"0.00000075","completion":"0.00000375","web_search":"0.014"}},
              {"id":"openrouter/auto","pricing":{"prompt":"-1","completion":"-1"}},
              {"id":"free/model","pricing":{"prompt":"0","completion":"0"}},
              {"id":"broken"}
            ]}
            """.utf8)
        let models = PriceCatalog.parseModels(data)
        #expect(models.count == 2)
        #expect(abs(models["google/gemini-3.8-flash"]!.inputPerMillion! - 0.75) < 1e-9)
        #expect(abs(models["google/gemini-3.8-flash"]!.outputPerMillion! - 3.75) < 1e-9)
        #expect(models["free/model"]?.inputPerMillion == 0)

        let catalog = PriceCatalog(fetchedAt: Date(timeIntervalSince1970: 1_790_000_000), models: models)
        let restored = PriceCatalog(jsonData: catalog.jsonData()!)
        #expect(restored == catalog)
        #expect(catalog.isOlder(than: 6 * 3600, now: catalog.fetchedAt.addingTimeInterval(7 * 3600)))
        #expect(PriceCatalog(jsonData: Data("not json".utf8)) == nil)
    }

    @Test func modelPriceRoundTripsAndKeys() throws {
        let price = ModelPrice(inputPerMillion: 0.5, outputPerMillion: 1.5, perMinute: 0.006)
        let stored = try JSONSerialization.jsonObject(with: JSONEncoder().encode(price))
        #expect(ModelPrice(json: stored) == price)
        #expect(ModelPrice(json: [String: Any]()) == nil)
        #expect(ModelPrice.key(.custom, " my-model ") == "custom|my-model")
    }

    @Test func calendarDays() {
        let day = CalendarDay(year: 2026, month: 2, day: 28)
        #expect(day.adding(days: 1) == CalendarDay(year: 2026, month: 3, day: 1))
        #expect(day.adding(days: -59) == CalendarDay(year: 2025, month: 12, day: 31))
        #expect(CalendarDay(year: 2026, month: 9, day: 27).weekday == 0) // a Sunday
        #expect(CalendarDay(key: "2026-09-28") == CalendarDay(year: 2026, month: 9, day: 28))
        #expect(CalendarDay(key: "nonsense") == nil)
        #expect(CalendarDay(year: 2026, month: 1, day: 2).key == "2026-01-02")
    }

    @Test func daysAreGregorianWhateverTheMacsCalendar() throws {
        // 2026-09-28 in UTC; still the 27th in New York.
        let date = Date(timeIntervalSince1970: 1_790_557_200)
        #expect(CalendarDay(date, in: TimeZone(identifier: "UTC")!).key == "2026-09-28")
        #expect(CalendarDay(date, in: TimeZone(identifier: "America/New_York")!).key == "2026-09-27")

        // Days an earlier version kept in the Mac's own calendar are read as the days they were.
        let now = Date(timeIntervalSince1970: 1_798_848_000) // 2027-01-02
        func keys(_ days: [String], _ calendar: Calendar.Identifier) throws -> [String: Int] {
            let stored = days.enumerated().map { #""\#($0.element)": {"words": \#($0.offset + 1), "dictations": 1, "seconds": 2}"# }
            let data = Data((#"{"version": 1, "days": {"# + stored.joined(separator: ",") + "}}").utf8)
            return try #require(UsageLedger(storedData: data, calendar: Calendar(identifier: calendar), now: now)).days.mapValues(\.words)
        }
        #expect(try keys(["2569-09-28"], .buddhist) == ["2026-09-28": 1])
        #expect(try keys(["0008-09-28"], .japanese) == ["2026-09-28": 1])
        #expect(try keys(["1448-07-24"], .islamicUmmAlQura) == ["2027-01-02": 1])
        #expect(try keys(["0115-09-28"], .republicOfChina) == ["2026-09-28": 1])
        // The same day under both keys is one day.
        #expect(try keys(["2569-09-28", "2026-09-28"], .buddhist) == ["2026-09-28": 3])
        // Not certain: another calendar than the Mac's now, a year that could be Gregorian, a day still to come, leap months.
        #expect(try keys(["2569-09-28"], .gregorian) == ["2569-09-28": 1])
        #expect(try keys(["2019-01-18"], .ethiopicAmeteMihret) == ["2019-01-18": 1])
        #expect(try keys(["2571-09-28"], .buddhist) == ["2571-09-28": 1])
        #expect(try keys(["0043-05-12"], .chinese) == ["0043-05-12": 1])
    }

    @Test func ledgerTotalsByDayAndMonth() {
        var ledger = UsageLedger()
        let today = CalendarDay(year: 2026, month: 9, day: 28)
        ledger.addDictation(on: today, words: 120, seconds: 40)
        ledger.addDictation(on: today, words: 80, seconds: 20)
        ledger.addCost(on: today, transcription: 0.001, cleanup: 0.002, unpriced: 0)
        ledger.addDictation(on: CalendarDay(year: 2026, month: 9, day: 1), words: 500, seconds: 100)
        ledger.addCost(on: CalendarDay(year: 2026, month: 9, day: 1), transcription: 0, cleanup: 0, unpriced: 2)
        ledger.addDictation(on: CalendarDay(year: 2026, month: 8, day: 31), words: 1000, seconds: 300)
        ledger.addCost(on: CalendarDay(year: 2026, month: 8, day: 31), transcription: 0, cleanup: 0, unpriced: 0)

        let day = ledger.today(today)
        #expect(day.words == 200 && day.dictations == 2 && day.speakingSeconds == 60)
        #expect(abs(day.cost - 0.003) < 1e-9)
        let month = ledger.month(today)
        #expect(month.words == 700 && month.dictations == 3 && month.unpriced == 2)
        #expect(ledger.totals().words == 1700)
        #expect(ledger.days.count == 3)

        #expect(UsageLedger(jsonData: ledger.jsonData()!) == ledger)
        #expect(UsageLedger(jsonData: Data("{broken".utf8)).isEmpty)
    }

    @Test func ledgerSavesAndLoads() throws {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent("usage-\(UUID().uuidString).json")
        defer { try? FileManager.default.removeItem(at: url) }
        #expect(UsageLedger.load(from: url) == nil)
        var ledger = UsageLedger()
        ledger.addDictation(on: CalendarDay(year: 2026, month: 1, day: 2), words: 3, seconds: 1.5)
        ledger.save(to: url)
        #expect(UsageLedger.load(from: url)?.totals().words == 3)
        #expect(try String(contentsOf: url, encoding: .utf8).contains("\"2026-01-02\""))
    }

    @Test func heatmapEndsWithThisWeekAndShadesByQuartile() {
        var ledger = UsageLedger()
        let today = CalendarDay(year: 2026, month: 9, day: 30) // a Wednesday
        ledger.addDictation(on: today, words: 400, seconds: 10)
        ledger.addDictation(on: today.adding(days: -1), words: 100, seconds: 10)
        ledger.addDictation(on: today.adding(days: -2), words: 200, seconds: 10)
        ledger.addDictation(on: today.adding(days: -3), words: 300, seconds: 10)
        ledger.addDictation(on: today.adding(days: -100), words: 999, seconds: 10) // outside the grid

        let sundayFirst = ledger.heatmap(today: today, weeks: 4, firstWeekday: 0)
        #expect(sundayFirst.count == 4)
        #expect(sundayFirst.allSatisfy { $0.count == 7 })
        #expect(sundayFirst[0][0].date.weekday == 0)
        let last = sundayFirst[3]
        #expect(last[0].date == CalendarDay(year: 2026, month: 9, day: 27))
        #expect(last[3].date == today && !last[3].isFuture && last[4].isFuture)
        #expect(last[0..<4].map(\.level) == [3, 2, 1, 4]) // 300, 200, 100, 400 words
        #expect(sundayFirst[0][0].level == 0)
        #expect(last[3].words == 400 && last[3].dictations == 1) // what hovering a day shows
        #expect(last[4].dictations == 0)

        let mondayFirst = ledger.heatmap(today: today, weeks: 1, firstWeekday: 1)
        #expect(mondayFirst[0][0].date == CalendarDay(year: 2026, month: 9, day: 28))
        #expect(mondayFirst[0][6].date == CalendarDay(year: 2026, month: 10, day: 4))
    }

    @Test func heatmapLevels() {
        #expect(UsageLedger.thresholds([0, 0]) == [0, 0, 0])
        let thresholds = UsageLedger.thresholds([0, 10, 20, 30, 40, 50])
        #expect(thresholds == [20, 30, 40])
        #expect(UsageLedger.level(0, thresholds: thresholds) == 0)
        #expect(UsageLedger.level(5, thresholds: thresholds) == 1)
        #expect(UsageLedger.level(41, thresholds: thresholds) == 4)
        #expect(UsageLedger.level(7, thresholds: UsageLedger.thresholds([7])) == 1)
    }
}

@Suite struct UsageFormatTests {
    @Test func money() {
        #expect(UsageFormat.money(0) == "$0")
        #expect(UsageFormat.money(0.00004) == "< $0.0001")
        #expect(UsageFormat.money(0.0042) == "$0.0042")
        #expect(UsageFormat.money(0.0341) == "$0.034")
        #expect(UsageFormat.money(1.2) == "$1.20")
        #expect(UsageFormat.money(1234.5) == "$1,234.50")
        #expect(UsageFormat.rate(0.75) == "$0.75")
        #expect(UsageFormat.rate(0.006) == "$0.006")
        #expect(UsageFormat.rate(15) == "$15.00")
        #expect(UsageFormat.count(12345) == "12,345")
    }

    @Test func todayLine() throws {
        #expect(UsageFormat.today(UsageTotals(), wordsPerMinute: 40) == nil)
        // 1,240 words at 40 wpm is 31 minutes of typing; said in 7, that's 24 minutes saved.
        let line = try #require(UsageFormat.today(UsageTotals(words: 1240, dictations: 6, speakingSeconds: 420), wordsPerMinute: 40))
        #expect(line.contains("1,240"))
        #expect(line.contains(UsageFormat.duration(24 * 60)))
        // Spoken slower than typing: nothing saved, so only the words.
        let slow = try #require(UsageFormat.today(UsageTotals(words: 10, dictations: 1, speakingSeconds: 60), wordsPerMinute: 40))
        #expect(slow.contains("10"))
        #expect(!slow.contains(UsageFormat.duration(0)))
    }

    @Test func transcriptionsSumAndCountUnpriced() {
        let usages = [RequestUsage(audioSeconds: 30, cost: 0.001), RequestUsage(audioSeconds: 30), RequestUsage(audioSeconds: 60, cost: 0.002)]
        let reported = CostEstimator.transcriptions(usages, price: nil, preferReported: true)
        #expect(abs(reported.cost - 0.003) < 1e-9 && reported.unpriced == 1)
        let perMinute = CostEstimator.transcriptions(usages, price: ModelPrice(perMinute: 0.006), preferReported: false)
        #expect(abs(perMinute.cost - 0.012) < 1e-9 && perMinute.unpriced == 0)
    }
}

@Suite struct ConnectionCheckTests {
    @Test func medianAndSpeed() {
        #expect(ConnectionCheck.median([900, 120, 100]) == 120)
        #expect(ConnectionCheck.median([100, 200]) == 150)
        #expect(ConnectionCheck.median([]) == 0)
        #expect(ConnectionCheck(message: "", milliseconds: 299).speed == .fast)
        #expect(ConnectionCheck(message: "", milliseconds: 300).speed == .fine)
        #expect(ConnectionCheck(message: "", milliseconds: 1000).speed == .slow)
        #expect(ConnectionCheck(message: "ok", milliseconds: 182.6).summary == "ok · 183 ms")
    }
}

@Suite struct AudioSinkTests {
    /// Collects what the sink hands on (called under the sink's lock, so no extra locking needed here).
    final class Collector: @unchecked Sendable {
        var samples: [Int16] = []
    }

    @Test func handsOverThePreRollFirstAndKeepsOrder() {
        let sink = AudioSink(preRollSeconds: 0.01) // 160 samples
        for i in 0..<5 { sink.deliver([Int16](repeating: Int16(i), count: 100)) }
        #expect(!sink.isRecording)
        let received = Collector()
        #expect(sink.begin { received.samples += $0 } == 160)
        sink.deliver([9, 9])
        #expect(sink.isRecording)
        // The last 160 samples before the start (60 × 3, 100 × 4), then what came after.
        #expect(received.samples == [Int16](repeating: 3, count: 60) + [Int16](repeating: 4, count: 100) + [9, 9])

        sink.end()
        sink.deliver([7])
        #expect(received.samples.count == 162) // nothing after the end
        let next = Collector()
        #expect(sink.begin { next.samples += $0 } == 1)
        #expect(next.samples == [7])
    }

    @Test func startsEmptyWithoutAWarmMicrophone() {
        let sink = AudioSink()
        let received = Collector()
        #expect(sink.begin { received.samples += $0 } == 0)
        #expect(received.samples.isEmpty)
    }
}

@Suite struct TranscriptionLatencyTests {
    @Test func delayFollowsTheFittedLineAndTheRouteSpeed() {
        let latency = TranscriptionLatency()
        // No data yet: 0.39 s + 0.02 s per audio second, plus the 0.2 s margin.
        #expect(abs(latency.hedgeDelay(forAudioSeconds: 2) - 0.63) < 1e-6)
        #expect(abs(latency.hedgeDelay(forAudioSeconds: 28) - 1.15) < 1e-6)
        latency.record(latency: 1.59, audioSeconds: 10) // 1 s above the line
        latency.record(latency: 1.79, audioSeconds: 20) // 1 s above
        latency.record(latency: 30, audioSeconds: 5)    // an outlier, which the median ignores
        #expect(latency.samples == 3)
        #expect(abs(latency.shift - 1) < 1e-6)
        #expect(abs(latency.expected(forAudioSeconds: 20) - 1.79) < 1e-6)
        #expect(abs(latency.hedgeDelay(forAudioSeconds: 20) - 1.99) < 1e-6)
        for _ in 0..<3 { latency.record(latency: 500, audioSeconds: 1) }
        #expect(latency.hedgeDelay(forAudioSeconds: 28) == 25) // never above the maximum
        let fast = TranscriptionLatency()
        for _ in 0..<3 { fast.record(latency: 0, audioSeconds: 28) }
        #expect(fast.hedgeDelay(forAudioSeconds: 1) == 0.5) // nor below the minimum
    }
}

@Suite struct LivePreviewTextTests {
    @Test func keepsTheEndOnOneLine() {
        #expect(LivePreviewText.tail("hello\nthere") == "hello there")
        #expect(LivePreviewText.tail("the quick brown fox jumps over the lazy dog", limit: 26) == "…jumps over the lazy dog")
        let chinese = String(repeating: "我们今天讨论一下", count: 10)
        #expect(LivePreviewText.tail(chinese) == "…" + String(chinese.suffix(60)))
        #expect(LivePreviewText.tail("👍👍👍👍", limit: 2) == "…👍👍") // emoji stay whole
    }
}

@Suite struct CancelPolicyTests {
    @Test func keepsLongRecordingsForADay() {
        #expect(!CancelPolicy.keeps(recordedSeconds: 9.9))
        #expect(CancelPolicy.keeps(recordedSeconds: 10))
        #expect(CancelPolicy.keeps(recordedSeconds: 125))
        let at = Date(timeIntervalSince1970: 1_790_000_000)
        #expect(CancelPolicy.expiry(of: at) == at.addingTimeInterval(86_400))
        #expect(!CancelPolicy.isExpired(recordedAt: at, now: at.addingTimeInterval(23.9 * 3600)))
        #expect(CancelPolicy.isExpired(recordedAt: at, now: at.addingTimeInterval(24 * 3600)))
    }
}

// These share MockOpenRouter.handler with the pipeline tests, so they must run in the same serialized suite.
extension PipelineTests {
    @Test func transcriptionReportsUsageAndAudioLength() async throws {
        MockOpenRouter.handler = { _, _ in (200, Data(#"{"text":"hi","usage":{"seconds":1.5,"cost":0.0002}}"#.utf8)) }
        let client = APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session())
        let samples = [Int16](repeating: 0, count: AudioFormat.sampleCount(forSeconds: 2))
        let reported = try await client.transcribeDetailedWithRetry(samples: samples, options: .init(model: "m"))
        #expect(reported.usage == RequestUsage(audioSeconds: 1.5, cost: 0.0002))

        // A server that reports nothing still gives the audio length, so per-minute prices work.
        MockOpenRouter.handler = { _, _ in (200, Data(#"{"text":"hi"}"#.utf8)) }
        let bare = try await client.transcribeDetailedWithRetry(samples: samples, options: .init(model: "m"))
        #expect(abs((bare.usage?.audioSeconds ?? 0) - 2) < 0.001)
        #expect(bare.usage?.estimated == true)
        #expect(try await client.transcribeWithRetry(samples: samples, options: .init(model: "m")) == "hi")
    }

    @Test func polishReportsStreamUsageOrEstimatesIt() async throws {
        MockOpenRouter.handler = { _, _ in
            (200, Data(("data: {\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}\n\n"
                + "data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":900,\"completion_tokens\":3,\"cost\":0.00042}}\n\n"
                + "data: [DONE]\n\n").utf8))
        }
        let openRouter = APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session())
        let reported = try await openRouter.polish(transcript: "x", options: PolishOptions(model: "m"))
        #expect(reported.usage == RequestUsage(inputTokens: 900, outputTokens: 3, cost: 0.00042))

        MockOpenRouter.handler = { _, _ in (200, Data("data: {\"choices\":[{\"delta\":{\"content\":\"好的\"}}]}\n\ndata: [DONE]\n\n".utf8)) }
        let custom = APIClient(endpoint: ProviderEndpoint(id: .custom, baseURL: URL(string: "https://example.com/v1")!, apiKey: ""),
                               session: MockOpenRouter.session())
        let estimated = try await custom.polish(transcript: "x", options: PolishOptions(model: "m"))
        #expect(estimated.usage?.estimated == true)
        #expect(estimated.usage?.outputTokens == 2)
        #expect((estimated.usage?.inputTokens ?? 0) > 500) // the system prompt is most of it
    }

    @Test func polishDropsStreamOptionsWhenRejected() async throws {
        var bodies: [[String: Any]] = []
        MockOpenRouter.handler = { _, body in
            let json = try! JSONSerialization.jsonObject(with: body) as! [String: Any]
            bodies.append(json)
            if json["stream_options"] != nil {
                return (400, Data(#"{"error":{"message":"Unrecognized request argument supplied: stream_options"}}"#.utf8))
            }
            return (200, Data("data: {\"choices\":[{\"delta\":{\"content\":\"ok\"}}]}\n\ndata: [DONE]\n\n".utf8))
        }
        let client = APIClient(endpoint: ProviderEndpoint(id: .openai, baseURL: URL(string: "https://example.com/v1")!, apiKey: "k"),
                               session: MockOpenRouter.session())
        let result = try await client.polish(transcript: "x", options: PolishOptions(model: "rejects-stream-options"))
        #expect(result.text == "ok")
        #expect(bodies.count == 2)
        #expect(bodies.last?["stream_options"] == nil)
    }

    @Test func pipelineCollectsUsageOfEveryRequest() async throws {
        MockOpenRouter.handler = { _, _ in (200, Data(#"{"text":"part","usage":{"cost":0.001}}"#.utf8)) }
        let pipeline = TranscriptionPipeline(client: APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session()),
                                             options: .init(model: "m"))
        let samples = (0..<AudioFormat.sampleCount(forSeconds: 65)).map { i -> Int16 in
            AudioFormat.seconds(forSampleCount: i).truncatingRemainder(dividingBy: 20) < 0.5 ? 0 : Int16(6000 * sin(Double(i) * 0.2))
        }
        pipeline.append(samples)
        _ = try await pipeline.finish()
        let usages = pipeline.requestUsages()
        #expect(usages.count >= 3)
        #expect(usages.allSatisfy { $0.cost == 0.001 })
        #expect(abs(usages.reduce(0) { $0 + ($1.audioSeconds ?? 0) } - 65) < 0.5)
    }

    private func tone(seconds: Double) -> [Int16] {
        (0..<AudioFormat.sampleCount(forSeconds: seconds)).map { Int16(6000 * sin(Double($0) * 0.2)) }
    }

    private func model(_ body: Data) -> String {
        ((try? JSONSerialization.jsonObject(with: body)) as? [String: Any])?["model"] as? String ?? ""
    }

    /// Primary and backup on separate sessions, so a slow primary can't hold up the backup's request in the mock.
    private func pipelineWithBackup(_ latency: TranscriptionLatency) -> TranscriptionPipeline {
        TranscriptionPipeline(
            client: APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session()),
            options: .init(model: "primary"),
            policy: RetryPolicy(maxAttempts: 1),
            backup: (APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session()), .init(model: "backup")),
            latency: latency)
    }

    /// One chunk of `seconds`, sent when the recording ends: up to `TranscriptionPipeline.raceSeconds` it goes to both
    /// routes at once.
    private func runWithBackup(_ latency: TranscriptionLatency, seconds: Double = 2) async throws -> (String, TranscriptionPipeline) {
        let pipeline = pipelineWithBackup(latency)
        pipeline.append(tone(seconds: seconds))
        return (try await pipeline.finish(), pipeline)
    }

    @Test func slowPrimaryIsOvertakenByTheBackup() async throws {
        MockOpenRouter.handler = { [self] _, body in (200, Data(#"{"text":"\#(model(body))"}"#.utf8)) }
        MockOpenRouter.delay = { [self] body in model(body) == "primary" ? 1.5 : 0 }
        defer { MockOpenRouter.delay = nil }
        let start = Date()
        // Too long to be raced, so the backup waits until the primary is late.
        let (text, pipeline) = try await runWithBackup(TranscriptionLatency(minimumDelay: 0.1, maximumDelay: 0.1), seconds: 12)
        #expect(text == "backup")
        #expect(Date().timeIntervalSince(start) < 1.4)
        #expect(pipeline.backupChunkCount() == 1 && pipeline.requestUsages().isEmpty)
        #expect(pipeline.lastChunkUsedBackup == true)
    }

    @Test func shortLastChunkIsRacedAtOnce() async throws {
        let models = Recorded<String>()
        MockOpenRouter.handler = { [self] _, body in
            models.add(model(body))
            return (200, Data(#"{"text":"\#(model(body))"}"#.utf8))
        }
        MockOpenRouter.delay = { [self] body in model(body) == "primary" ? 1.5 : 0.2 }
        defer { MockOpenRouter.delay = nil }
        let start = Date()
        // The primary isn't late for another 5 s, but the user is waiting on this chunk now.
        let (text, pipeline) = try await runWithBackup(TranscriptionLatency(minimumDelay: 5, maximumDelay: 5),
                                                       seconds: TranscriptionPipeline.raceSeconds - 1)
        #expect(text == "backup")
        #expect(Date().timeIntervalSince(start) < 1.2)
        #expect(Set(models.all) == ["primary", "backup"])
        #expect(pipeline.lastChunkUsedBackup == true)
    }

    @Test func chunkSentWhileTalkingIsOnlyHedgedOnceTheRecordingEnds() async throws {
        var models: [String] = []
        MockOpenRouter.handler = { [self] _, body in
            MockOpenRouter.lock.withLock { models.append(model(body)) }
            return (200, Data(#"{"text":"\#(model(body))"}"#.utf8))
        }
        MockOpenRouter.delay = { [self] body in model(body) == "primary" ? 1.5 : 0 }
        defer { MockOpenRouter.delay = nil }
        let pipeline = pipelineWithBackup(TranscriptionLatency(minimumDelay: 0.1, maximumDelay: 0.1))
        pipeline.append(tone(seconds: 29)) // the first chunk goes out while the user is still talking
        try await Task.sleep(nanoseconds: 600_000_000)
        #expect(MockOpenRouter.lock.withLock { models } == ["primary"]) // late, but nothing waits on it yet
        let start = Date()
        _ = try await pipeline.finish()
        #expect(Date().timeIntervalSince(start) < 0.8) // the first chunk went to the backup at once
        #expect(pipeline.backupChunkCount() == 2)
    }

    @Test func failingPrimaryHandsOverAtOnce() async throws {
        MockOpenRouter.handler = { [self] _, body in
            model(body) == "primary"
                ? (401, Data(#"{"error":{"message":"bad key"}}"#.utf8))
                : (200, Data(#"{"text":"backup"}"#.utf8))
        }
        let start = Date()
        // Too long to be raced: the backup is asked because the primary failed.
        let (text, pipeline) = try await runWithBackup(TranscriptionLatency(minimumDelay: 20, maximumDelay: 20), seconds: 12)
        #expect(text == "backup")
        #expect(Date().timeIntervalSince(start) < 5) // didn't wait for the 20 s delay
        #expect(pipeline.backupChunkCount() == 1)
    }

    @Test func fastPrimaryNeverAsksTheBackup() async throws {
        var models: [String] = []
        MockOpenRouter.handler = { [self] _, body in
            MockOpenRouter.lock.withLock { models.append(model(body)) }
            return (200, Data(#"{"text":"primary"}"#.utf8))
        }
        let latency = TranscriptionLatency(minimumDelay: 5, maximumDelay: 5)
        // Longer than `raceSeconds`, so the backup is only asked once the primary is late.
        let (text, pipeline) = try await runWithBackup(latency, seconds: TranscriptionPipeline.raceSeconds + 2)
        #expect(text == "primary")
        #expect(models == ["primary"])
        #expect(latency.samples == 1)
        #expect(pipeline.backupChunkCount() == 0)
        #expect(pipeline.lastChunkUsedBackup == false)
    }

    @Test func connectionCheckTimesSeveralRoundTrips() async throws {
        var calls = 0
        MockOpenRouter.handler = { request, _ in
            calls += 1
            #expect(request.url?.path.hasSuffix("/key") == true)
            return (200, Data(#"{"data":{}}"#.utf8))
        }
        let check = try await APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session()).checkConnection()
        #expect(calls == 3)
        #expect(check.summary.hasPrefix(L("Key 有效", "Key is valid")) && check.summary.hasSuffix(" ms"))

        MockOpenRouter.handler = { _, _ in (401, Data(#"{"error":{"message":"No auth credentials found"}}"#.utf8)) }
        await #expect(throws: APIError.self) {
            _ = try await APIClient(endpoint: .openRouter(apiKey: "k"), session: MockOpenRouter.session()).checkConnection()
        }
    }

    @Test func fetchesBothOpenRouterModelLists() async throws {
        var urls: [String] = []
        MockOpenRouter.handler = { request, _ in
            let url = request.url!
            urls.append(url.path + (url.query.map { "?" + $0 } ?? ""))
            let id = (url.query ?? "").contains("transcription") ? "stt/model" : "chat/model"
            return (200, Data(#"{"data":[{"id":"\#(id)","pricing":{"prompt":"0.000001","completion":"0"}}]}"#.utf8))
        }
        let catalog = try await PriceCatalog.fetch(baseURL: URL(string: "https://openrouter.ai/api/v1")!, session: MockOpenRouter.session())
        #expect(urls == ["/api/v1/models", "/api/v1/models?output_modalities=transcription"])
        #expect(catalog.price("stt/model") != nil && catalog.price("chat/model") != nil)
    }
}
