import Foundation
import Testing
@testable import TypelessCore

/// WO-189: what a model picker lists, the same on both platforms (testdata/model-choice-cases.json).
@Suite struct ModelChoicesTests {
    struct Case: Decodable {
        let name: String
        let models: [[String]]
        let used: [String?]
        let query: String
        let recent: [String]
        let others: [String]
    }

    struct ShortName: Decodable {
        let id: String
        let short: String
    }

    struct RowNames: Decodable {
        let models: [String]
        let names: [String]
    }

    struct Entered: Decodable {
        let name: String
        let models: [String]
        let recent: [String]?
        let current: String?
        let typed: String
        let becomes: String
    }

    struct Price: Decodable {
        let input: Double?
        let output: Double?
        let shown: Bool
    }

    struct File: Decodable {
        let cases: [Case]
        let shortNames: [ShortName]
        let rowNames: [RowNames]
        let entered: [Entered]
        let prices: [Price]
    }

    static func file() throws -> File {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/model-choice-cases.json"))
        return try JSONDecoder().decode(File.self, from: data)
    }

    @Test func sectionsFollowSharedCases() throws {
        for item in try Self.file().cases {
            let models = item.models.map { APIClient.ModelInfo(id: $0[0], name: $0[1]) }
            let sections = ModelChoices.sections(models, recent: ModelChoices.recent(item.used, models: models), query: item.query)
            #expect(sections.recent == item.recent, "\(item.name)")
            #expect(sections.others == item.others, "\(item.name)")
        }
    }

    @Test func shortNamesFollowSharedCases() throws {
        for item in try Self.file().shortNames {
            #expect(ModelChoices.shortName(item.id) == item.short)
        }
    }

    @Test func rowNamesFollowSharedCases() throws {
        for item in try Self.file().rowNames {
            let shared = ModelChoices.sharedNames(item.models.map { APIClient.ModelInfo(id: $0, name: $0) })
            #expect(item.models.map { ModelChoices.rowName($0, shared: shared) } == item.names)
        }
    }

    @Test func returnTakesTheModelMeant() throws {
        for item in try Self.file().entered {
            let models = item.models.map { APIClient.ModelInfo(id: $0, name: $0) }
            let entered = ModelChoices.entered(item.typed, current: item.current ?? "", models: models, recent: item.recent ?? [])
            #expect(entered == item.becomes, "\(item.name)")
        }
    }

    @Test func pricesFollowSharedCases() throws {
        for item in try Self.file().prices {
            let price = ModelPrice(inputPerMillion: item.input, outputPerMillion: item.output)
            #expect((ModelChoices.price(price) != nil) == item.shown)
            #expect((ModelChoices.priceLine(price) != nil) == item.shown)
            if let input = item.input, let output = item.output {
                #expect(ModelChoices.price(price) == "\(UsageFormat.rate(input)) · \(UsageFormat.rate(output))")
            }
        }
        #expect(ModelChoices.price(nil) == nil)
    }
}
