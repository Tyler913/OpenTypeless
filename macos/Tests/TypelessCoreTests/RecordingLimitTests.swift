import Foundation
import Testing
@testable import TypelessCore

@Suite struct RecordingLimitTests {
    private static func cases() throws -> [[String: Any]] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/recording-limit-cases.json"))
        return (try JSONSerialization.jsonObject(with: data) as! [String: Any])["cases"] as! [[String: Any]]
    }

    @Test func endsAndWarnsAsTheSharedCasesSay() throws {
        for item in try Self.cases() {
            let minutes = (item["minutes"] as! NSNumber).intValue
            #expect(RecordingLimit.seconds(minutes: minutes) == (item["ends"] as! NSNumber).doubleValue, "\(item)")
            #expect(RecordingLimit.warnsAt(minutes: minutes) == (item["warns"] as? NSNumber)?.doubleValue, "\(item)")
        }
    }
}
