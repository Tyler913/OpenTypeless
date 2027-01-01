import Foundation
import Testing
@testable import TypelessCore

/// WO-63: the words a row title never breaks inside, and when a row's control goes under its title; the same on both
/// platforms.
@Suite struct RowFitTests {
    struct WordCase: Decodable {
        let text: String
        let words: [String]
        let widest: String
    }

    struct NeedCase: Decodable {
        let name: String
        let title: Double
        let word: Double
        let need: Double
    }

    struct StackCase: Decodable {
        let name: String
        let width: Double
        let lead: Double
        let trailing: Double
        let need: Double
        let stacks: Bool
    }

    struct LineStackCase: Decodable {
        let name: String
        let width: Double
        let lead: Double
        let trailing: Double
        let need: Double
        let lineNeed: Double
        let stacks: Bool
    }

    struct FamilyCase: Decodable {
        struct Row: Decodable {
            let width: Double
            let lead: Double
            let trailing: Double
            let need: Double
            let lineNeed: Double
        }

        let name: String
        let rows: [Row]
        let stacks: Bool
    }

    struct ColumnCase: Decodable {
        let name: String
        let width: Double
        let count: Int
        let inset: Double
        let divider: Double
        let fits: Bool
    }

    struct BreakCase: Decodable {
        let name: String
        let word: Double
        let line: Double
        let breaks: Bool
    }

    struct TileCase: Decodable {
        let name: String
        let width: Double
        let count: Int
        let minTile: Double
        let columns: Int
        let tile: Double
    }

    struct ActivityCase: Decodable {
        let name: String
        let width: Double
        let height: Double
        let monthRow: Double
        let weeks: Int
        let cell: Double
        let idealHeight: Double
    }

    struct PanelRowCase: Decodable {
        let name: String
        let room: Double
        let title: Double
        let beside: Double
        let end: Double
        let gap: Double
        let titleGiven: Double
        let besideGiven: Double
    }

    struct File: Decodable {
        let words: [WordCase]
        let need: [NeedCase]
        let stacks: [StackCase]
        let lineStacks: [LineStackCase]
        let familyStacks: [FamilyCase]
        let columns: [ColumnCase]
        let breaks: [BreakCase]
        let tileColumns: [TileCase]
        let activityGrid: [ActivityCase]
        let panelRow: [PanelRowCase]
    }

    /// testdata/row-fit-cases.json, shared with the Windows tests.
    static func cases() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/row-fit-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    @Test func words() throws {
        let file = try Self.cases()
        #expect(!file.words.isEmpty)
        for item in file.words {
            #expect(RowFit.words(item.text) == item.words, "\(item.text)")
            #expect(RowFit.widestWord(item.text) == item.widest, "\(item.text)")
        }
    }

    /// A row of the panel: the end gives way, then the name.
    @Test func panelRow() throws {
        for item in try Self.cases().panelRow {
            let given = RowFit.panelRow(room: item.room, name: item.title, beside: item.beside, end: item.end, gap: item.gap)
            #expect(given.name == item.titleGiven, "\(item.name)")
            #expect(given.beside == item.besideGiven, "\(item.name)")
        }
    }

    @Test func needStacksAndBreaks() throws {
        let file = try Self.cases()
        for item in file.need {
            #expect(RowFit.titleNeed(title: item.title, word: item.word) == item.need, "\(item.name)")
        }
        for item in file.stacks {
            #expect(RowFit.stacks(width: item.width, lead: item.lead, trailing: item.trailing, need: item.need) == item.stacks,
                    "\(item.name)")
        }
        for item in file.lineStacks {
            #expect(RowFit.stacks(width: item.width, lead: item.lead, trailing: item.trailing, need: item.need,
                                  lineNeed: item.lineNeed) == item.stacks, "\(item.name)")
        }
        #expect(RowFit.lineMin == 240)
        #expect(!file.familyStacks.isEmpty)
        for item in file.familyStacks {
            let rows = item.rows.map {
                RowFit.FamilyRow(width: $0.width, lead: $0.lead, trailing: $0.trailing, need: $0.need, lineNeed: $0.lineNeed)
            }
            #expect(RowFit.familyStacks(rows: rows) == item.stacks, "\(item.name)")
        }
        for item in file.columns {
            #expect(RowFit.columnsFit(width: item.width, count: item.count, inset: item.inset, divider: item.divider) == item.fits,
                    "\(item.name)")
        }
        #expect(RowFit.columnMin == 160)
        for item in file.breaks {
            #expect(RowFit.breaksWord(word: item.word, lineWidth: item.line) == item.breaks, "\(item.name)")
        }
        #expect(!RowFit.stacks(width: .infinity, lead: 0, trailing: 400, need: 120))
    }

    /// WO-132: Home's tiles, at most 4 across, full rows first, each a column's share of the whole width.
    @Test func tileColumns() throws {
        let file = try Self.cases()
        #expect(!file.tileColumns.isEmpty)
        #expect(RowFit.tileMostColumns == 4)
        #expect(RowFit.tileGap == 16)
        #expect(RowFit.tileNarrow == 760)
        for item in file.tileColumns {
            let columns = RowFit.tileColumns(width: item.width, count: item.count, minTile: item.minTile)
            #expect(columns == item.columns, "\(item.name)")
            #expect(abs(RowFit.tileWidth(width: item.width, columns: columns) - item.tile) < 0.01, "\(item.name)")
        }
    }

    /// WO-139: Home's activity grid, its weeks from the width, its square from the width and the height, 11 to 16.
    @Test func activityGrid() throws {
        let file = try Self.cases()
        #expect(!file.activityGrid.isEmpty)
        #expect(RowFit.activityMinCell == 11)
        #expect(RowFit.activityMaxCell == 16)
        #expect(RowFit.activityTallCell == 18)
        #expect(RowFit.activityGap == 3)
        for item in file.activityGrid {
            let fit = RowFit.activityGrid(width: item.width, height: item.height, monthRow: item.monthRow)
            #expect(fit.weeks == item.weeks, "\(item.name)")
            #expect(abs(fit.cell - item.cell) < 0.01, "\(item.name): \(fit.cell)")
            #expect(abs(RowFit.activityIdealHeight(width: item.width, monthRow: item.monthRow) - item.idealHeight) < 0.01,
                    "\(item.name)")
        }
    }
}
