import Foundation
import Testing
@testable import TypelessCore

/// Failed dictations sent again by themselves: which, when and how often, the same on both platforms
/// (testdata/auto-retry-cases.json), and what the pipeline says its segments failed with.
@Suite struct AutoRetryTests {
    private static func file() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/auto-retry-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    private static func time(_ value: Any?) -> Date? {
        (value as? NSNumber).map { Date(timeIntervalSince1970: $0.doubleValue) }
    }

    private static func mark(_ value: Any?) -> AutoRetry.Mark? {
        guard let item = value as? [String: Any] else { return nil }
        return AutoRetry.Mark(cause: item["cause"] as! String, failedAt: time(item["failedAt"])!, notBefore: time(item["notBefore"]),
                              tries: item["tries"] as! Int)
    }

    private static func error(_ item: [String: Any]) -> APIError {
        let error = OfflineFallbackTests.error(item["kind"] as! String)
        guard case let .http(status, message, _) = error else { return error }
        return .http(status: status, message: message, retryAfter: (item["retryAfter"] as? NSNumber)?.doubleValue)
    }

    @Test func marks() throws {
        let file = try Self.file()
        #expect((file["gaps"] as! [NSNumber]).map(\.doubleValue) == AutoRetry.gaps)
        let now = Date(timeIntervalSince1970: 1000)
        for item in file["mark"] as! [[String: Any]] {
            let name = item["name"] as! String
            let result = AutoRetry.mark(errors: (item["errors"] as! [[String: Any]]).map(Self.error), before: Self.mark(item["before"]),
                                        gained: item["gained"] as? Bool ?? false, now: now)
            let expected = (item["expected"] as? [String: Any]).map {
                AutoRetry.Mark(cause: $0["cause"] as! String, failedAt: now,
                               notBefore: ($0["notBefore"] as? NSNumber).map { now.addingTimeInterval($0.doubleValue) },
                               tries: $0["tries"] as! Int)
            }
            #expect(result == expected, "\(name)")
        }
    }

    @Test func next() throws {
        let file = try Self.file()
        let now = Self.time(file["now"])!
        for item in file["next"] as! [[String: Any]] {
            let name = item["name"] as! String
            let entries = (item["entries"] as! [[String: Any]]).map { AutoRetry.Entry(date: Self.time($0["date"])!, mark: Self.mark($0)!, isFile: $0["isFile"] as? Bool ?? false) }
            let conditions = AutoRetry.Conditions(networkDown: item["networkDown"] as! Bool, networkBackAt: Self.time(item["networkBackAt"])!,
                                                  freeSince: Self.time(item["freeSince"]), overLimit: item["overLimit"] as! Bool)
            let expected = item["expected"] as! [String: Any]
            let decision: AutoRetry.Decision = (expected["run"] as? Int).map { .run($0) }
                ?? Self.time(expected["wait"]).map { .wait($0) } ?? .nothing
            #expect(AutoRetry.next(entries, now: now, conditions) == decision, "\(name)")
        }
    }

    /// An outage of hours with many failed entries costs a few requests, not a few for each entry at once.
    @Test func anOutageIsAskedAboutSparingly() {
        let start = Date(timeIntervalSince1970: 0)
        var entries = (0..<20).map { AutoRetry.Entry(date: start.addingTimeInterval(Double($0)),
                                                     mark: .init(cause: "server", failedAt: start.addingTimeInterval(Double($0)))) }
        let conditions = AutoRetry.Conditions(networkDown: false, networkBackAt: start, freeSince: start, overLimit: false)
        var now = start.addingTimeInterval(30)
        var asked: [Date] = []
        loop: while now < start.addingTimeInterval(3600) {
            switch AutoRetry.next(entries, now: now, conditions) {
            case let .run(index):
                asked.append(now)
                entries[index].mark.tries += 1
                entries[index].mark.failedAt = now
            case let .wait(date):
                #expect(date > now)
                now = date
            case .nothing: break loop
            }
        }
        #expect(asked.count <= 13)
        #expect(zip(asked, asked.dropFirst()).allSatisfy { $1.timeIntervalSince($0) >= 300 })
        #expect(entries.allSatisfy { $0.mark.tries <= AutoRetry.maxTries })
    }

    /// What's stored reads back, and an entry from a later version that says more, or less, is still read.
    @Test func storedMark() throws {
        let encoder = JSONEncoder(), decoder = JSONDecoder()
        encoder.dateEncodingStrategy = .iso8601
        decoder.dateDecodingStrategy = .iso8601
        let mark = AutoRetry.Mark(cause: "busy", failedAt: Date(timeIntervalSince1970: 1000), notBefore: Date(timeIntervalSince1970: 1060), tries: 2)
        #expect(try decoder.decode(AutoRetry.Mark.self, from: encoder.encode(mark)) == mark)
        let sparse = try decoder.decode(AutoRetry.Mark.self, from: Data(#"{"cause":"later","more":1}"#.utf8))
        let next = AutoRetry.next([.init(date: Date(), mark: sparse)], now: Date(),
                                  .init(networkDown: false, networkBackAt: .distantPast, freeSince: .distantPast, overLimit: false))
        #expect(next == .nothing)
    }
}
