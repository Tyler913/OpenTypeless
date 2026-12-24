import Foundation
import Testing
@testable import TypelessCore

/// The shared frames of 4.0's pages (WO-218a); the same cases on Windows.
@Suite struct PageFramesTests {
    struct PaneCase: Decodable {
        let width: Double
        let wide: Bool
        let list: Double
        let oneAtATime: Bool
        let compact: Bool
    }

    struct StageCase: Decodable {
        let content: Double
        let said: Double
        let got: Double
        let sideBySide: Bool
    }

    struct RunsCase: Decodable {
        let wide: [Bool]
        let content: Double
        let lines: [[Int]]
    }

    struct File: Decodable {
        let modes: [PaneCase]
        let stage: [StageCase]
        let runs: [RunsCase]
    }

    static func file() throws -> File {
        let url = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().appending(path: "testdata/page-frame-cases.json")
        return try JSONDecoder().decode(File.self, from: Data(contentsOf: url))
    }

    @Test func modesFoldAsHistoryDoes() throws {
        let cases = try Self.file().modes
        #expect(!cases.isEmpty)
        for item in cases {
            let panes = ListDetailLayout.panes(width: item.width, wide: item.wide, list: ListDetailLayout.modes)
            #expect(panes == ListDetailLayout.Panes(list: item.list, oneAtATime: item.oneAtATime, compact: item.compact), "\(item.width)")
        }
    }

    @Test func theStageStacksWhereItIsNarrow() throws {
        let cases = try Self.file().stage
        #expect(!cases.isEmpty)
        for item in cases {
            let sides = StageLayout.sides(content: item.content)
            #expect(sides == StageLayout.Sides(said: item.said, got: item.got, sideBySide: item.sideBySide), "\(item.content)")
        }
    }

    @Test func rowsShareALineTwoAndTwo() throws {
        let cases = try Self.file().runs
        #expect(!cases.isEmpty)
        for item in cases {
            #expect(RunsLayout.lines(wide: item.wide, content: item.content) == item.lines, "\(item.wide) in \(item.content)")
        }
    }
}
