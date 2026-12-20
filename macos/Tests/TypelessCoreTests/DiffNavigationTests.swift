import Foundation
import Testing
@testable import TypelessCore

/// History's long comparison navigation (WO-93): where Previous / Next and `[` / `]` go, how many changed blocks show
/// then, the bar's "2 of 5", and which changed block the scrolled detail is at.
@Suite struct DiffNavigationTests {
    private struct Step: Decodable {
        let current: Int?
        let delta: Int
        let shown: Int
        let target: Int?
    }

    private struct ShownAfter: Decodable {
        let target: Int
        let from: Int
        let result: Int
    }

    private struct Position: Decodable {
        let index: Int?
        let result: Int?
    }

    private struct Nearest: Decodable {
        let frames: [[Double]]
        let viewport: Double
        let atEnd: Bool
        let result: Int?
    }

    private struct Case: Decodable {
        let name: String
        let kinds: [String]
        let repetition: Int?
        let steps: [Step]
        let shownAfter: [ShownAfter]
        let positions: [Position]
        let nearest: [Nearest]

        private enum CodingKeys: String, CodingKey {
            case name, kinds, steps, shownAfter, positions, nearest
            case repetition = "repeat"
        }
    }

    private struct CaseFile: Decodable {
        let cases: [Case]
    }

    /// testdata/diff-navigation-cases.json, shared with the Windows tests so both apps step alike.
    private static func cases() throws -> [Case] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/diff-navigation-cases.json"))
        return try JSONDecoder().decode(CaseFile.self, from: data).cases
    }

    private static func kind(_ name: String) -> CleanupDiff.BlockKind {
        switch name {
        case "changed": return .changed
        case "context": return .context
        default: return .collapsed
        }
    }

    private static func items(_ c: Case) -> [CleanupDiff.Block] {
        var items: [CleanupDiff.Block] = []
        for _ in 0..<(c.repetition ?? 1) {
            for name in c.kinds {
                let kind = Self.kind(name)
                items.append(CleanupDiff.Block(kind: kind, segments: [], texts: [], count: 1, sentences: false,
                                               firstChange: 0, changes: kind == .changed ? 1 : 0))
            }
        }
        return items
    }

    @Test func sharedCases() throws {
        let cases = try Self.cases()
        #expect(cases.count >= 3)
        var checks = 0
        for c in cases {
            let items = Self.items(c)
            for step in c.steps {
                let got = CleanupDiff.stepTarget(items, current: step.current, delta: step.delta, shown: step.shown)
                #expect(got == step.target, "\(c.name): from \(String(describing: step.current)) by \(step.delta) went to \(String(describing: got))")
                checks += 1
            }
            for after in c.shownAfter {
                let got = CleanupDiff.changedShown(items, goingTo: after.target, from: after.from)
                #expect(got == after.result, "\(c.name): going to \(after.target) from \(after.from) shows \(got)")
                checks += 1
            }
            for position in c.positions {
                let got = CleanupDiff.changedPosition(items, of: position.index)
                #expect(got == position.result, "\(c.name): \(String(describing: position.index)) is \(String(describing: got))")
                checks += 1
            }
            for nearest in c.nearest {
                let frames = nearest.frames.map { CleanupDiff.BlockFrame(index: Int($0[0]), top: $0[1], bottom: $0[2]) }
                let got = CleanupDiff.nearestChanged(items, frames: frames, viewport: nearest.viewport, atEnd: nearest.atEnd)
                #expect(got == nearest.result, "\(c.name): \(nearest.frames) is at \(String(describing: got))")
                checks += 1
            }
        }
        #expect(checks >= 30, "\(checks) checks")
    }
}
