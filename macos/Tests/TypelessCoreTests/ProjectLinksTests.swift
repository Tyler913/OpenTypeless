import Foundation
import Testing
@testable import TypelessCore

/// The About section's links: the same pages on both platforms.
@Suite struct ProjectLinksTests {
    /// testdata/project-links.json, shared with the Windows tests.
    static func expected() throws -> [String: String] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/project-links.json"))
        let object = try JSONSerialization.jsonObject(with: data) as! [String: Any]
        return object.compactMapValues { $0 as? String }
    }

    @Test func linksAreTheSharedOnes() throws {
        let expected = try Self.expected()
        #expect(ProjectLinks.repository.absoluteString == expected["repository"])
        #expect(ProjectLinks.releases.absoluteString == expected["releases"])
        #expect(ProjectLinks.newIssue.absoluteString == expected["newIssue"])
    }

    @Test func linksAreOnTheRepository() {
        for link in [ProjectLinks.releases, ProjectLinks.newIssue] {
            #expect(link.absoluteString.hasPrefix(ProjectLinks.repository.absoluteString + "/"))
            #expect(link.scheme == "https")
        }
    }
}
