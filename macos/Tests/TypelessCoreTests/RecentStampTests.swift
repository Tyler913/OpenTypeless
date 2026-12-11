import Foundation
import Testing
@testable import TypelessCore

/// The menu-bar panel's short stamps: both apps pick the same kind for the same dictation.
@Suite struct RecentStampTests {
    private struct StampCase: Decodable {
        let name: String
        let zone: String
        let now: String
        let date: String
        let kind: String
    }

    private struct CaseFile: Decodable {
        let cases: [StampCase]
    }

    /// testdata/recent-stamp-cases.json, shared with the Windows tests so both apps say the same.
    @Test func sharedCases() throws {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/recent-stamp-cases.json"))
        let cases = try JSONDecoder().decode(CaseFile.self, from: data).cases
        #expect(cases.count >= 20)
        let parser = ISO8601DateFormatter()
        for c in cases {
            var calendar = Calendar(identifier: .gregorian)
            calendar.timeZone = try #require(TimeZone(identifier: c.zone), "\(c.name): no zone \(c.zone)")
            let now = try #require(parser.date(from: c.now), "\(c.name): bad now \(c.now)")
            let date = try #require(parser.date(from: c.date), "\(c.name): bad date \(c.date)")
            let expected = try #require(RecentStamp.Kind(rawValue: c.kind), "\(c.name): unknown kind \(c.kind)")
            let stamp = RecentStamp(date, now: now, calendar: calendar)
            #expect(stamp.kind == expected, "\(c.name): got \(stamp.kind)")
            #expect(stamp.date == date, "\(c.name)")
        }
    }
}
