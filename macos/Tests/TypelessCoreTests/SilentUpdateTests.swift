import Foundation
import Testing
@testable import TypelessCore

/// When an update installs by itself, which one, and how its failures are counted.
@Suite struct SilentUpdateTests {
    private static let now = Date(timeIntervalSince1970: 1_800_000_000)

    /// testdata/silent-update-cases.json, shared with the Windows tests.
    private static func cases(_ key: String) throws -> [[String: Any]] {
        try #require(try file()[key] as? [[String: Any]])
    }

    private static func file() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/silent-update-cases.json"))
        return try #require(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    private static func published(_ hours: Any?) -> Date? {
        (hours as? NSNumber).map { now.addingTimeInterval(-$0.doubleValue * 3600) }
    }

    @Test func decisionsMatchSharedCases() throws {
        for item in try Self.cases("decisions") {
            let decision = SilentUpdate.decide(
                enabled: item["enabled"] as! Bool, publishedAt: Self.published(item["ageHours"]), now: Self.now,
                failures: item["failures"] as! Int, busy: item["busy"] as! Bool, windowOpen: item["windowOpen"] as! Bool,
                idle: (item["idleMinutes"] as! NSNumber).doubleValue * 60,
                sinceLogin: (item["sinceLoginSeconds"] as? NSNumber)?.doubleValue)
            #expect(decision.rawValue == item["decision"] as! String, "\(item["name"]!)")
        }
    }

    @Test func whatNeedsANewerSystemIsPassedOver() throws {
        for item in try Self.cases("needs") {
            let releases = try (item["releases"] as! [[Any]]).map { release -> [String: Any] in
                let version = try #require(release[0] as? String)
                let sha256 = String(repeating: try #require(release[2] as? String), count: 64)
                return ["tag_name": version, "name": version, "body": "", "html_url": "https://example.com/\(version)", "draft": false,
                        "prerelease": false,
                        "published_at": Self.published(release[1]).map { ISO8601DateFormatter().string(from: $0) } ?? NSNull(),
                        "assets": [["name": "OpenTypeless-\(version)-macOS-arm64.zip", "size": 1, "digest": "sha256:\(sha256)",
                                    "browser_download_url": "https://example.com/\(version).zip"] as [String: Any]]]
            }
            let list = try UpdateCheck.decode(try JSONSerialization.data(withJSONObject: releases))
            let stored = (item["stored"] as! String).replacingOccurrences(of: "A", with: String(repeating: "a", count: 64))
                .replacingOccurrences(of: "B", with: String(repeating: "b", count: 64))
            let needing = UpdateCheck.needingNewerSystem(stored: stored, system: AppVersion(item["system"] as! String)!)
            let current = AppVersion(item["current"] as! String)!
            let newest = UpdateCheck.newest(in: list, platform: "macOS-arm64", current: current, without: needing)
            #expect(newest?.version.description == item["newest"] as? String, "\(item["name"]!)")
            let picked = SilentUpdate.pick(in: list, platform: "macOS-arm64", current: current, skipped: nil, now: Self.now, without: needing)
            #expect(picked?.version.description == item["picked"] as? String, "\(item["name"]!)")
        }
        for item in try Self.cases("minimums") {
            let after = UpdateCheck.addingMinimum(AppVersion(item["minimum"] as! String)!, of: item["sha256"] as! String, to: item["stored"] as! String)
            #expect(after == item["after"] as! String)
        }
    }

    @Test func onlyTheLastFiftyMinimumsAreKept() {
        var stored = ""
        for number in 0..<60 { stored = UpdateCheck.addingMinimum(AppVersion("27.0")!, of: "zip\(number)", to: stored) }
        let kept = UpdateCheck.needingNewerSystem(stored: stored, system: AppVersion("26.0")!)
        #expect(kept == Set((10..<60).map { "zip\($0)" }))
    }

    @Test func picksMatchSharedCases() throws {
        for item in try Self.cases("picks") {
            let releases = try (item["releases"] as! [[Any]]).map { release -> [String: Any] in
                let version = try #require(release[0] as? String)
                return ["tag_name": version, "name": version, "body": "", "html_url": "https://example.com/\(version)", "draft": false,
                        "prerelease": false,
                        "published_at": Self.published(release[1]).map { ISO8601DateFormatter().string(from: $0) } ?? NSNull(),
                        "assets": [["name": "OpenTypeless-\(version)-macOS-arm64.zip", "size": 1,
                                    "browser_download_url": "https://example.com/\(version).zip"] as [String: Any]]]
            }
            let picked = SilentUpdate.pick(in: try UpdateCheck.decode(try JSONSerialization.data(withJSONObject: releases)),
                                           platform: "macOS-arm64", current: AppVersion(item["current"] as! String)!,
                                           skipped: (item["skipped"] as? String).flatMap(AppVersion.init), now: Self.now)
            #expect(picked?.version.description == item["picked"] as? String, "\(item["name"]!)")
        }
    }

    @Test func failuresMatchSharedCases() throws {
        for item in try Self.cases("failures") {
            let stored = item["stored"] as! String, version = AppVersion(item["version"] as! String)!
            #expect(SilentUpdate.failures(stored: stored, of: version) == item["count"] as! Int, "\(item)")
            #expect(SilentUpdate.addingFailure(stored: stored, of: version) == item["after"] as! String, "\(item)")
        }
    }

    @Test func onlyThisComputerCanServeATestFeed() throws {
        for item in try #require(try Self.file()["feeds"] as? [[Any]]) {
            #expect((UpdateCheck.testFeed(item[0] as? String) != nil) == (item[1] as! Bool), "\(item[0])")
        }
    }
}
