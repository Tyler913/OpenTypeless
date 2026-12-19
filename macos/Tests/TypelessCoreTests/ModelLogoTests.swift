import Foundation
import Testing
@testable import TypelessCore

/// The mark beside a provider and a model: the same on both platforms (testdata/logo-cases.json).
@Suite struct ModelLogoTests {
    static var root: URL {
        URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
    }

    static func cases() throws -> [String: Any] {
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/logo-cases.json"))
        return try JSONSerialization.jsonObject(with: data) as! [String: Any]
    }

    @Test func modelsTakeTheMarkTheirNameSays() throws {
        let models = try Self.cases()["models"] as! [[String: Any]]
        for item in models {
            let model = item["model"] as! String
            let expected = item["logo"] as? String
            #expect(ModelLogo.forModel(model) == expected, "\(model)")
        }
    }

    @Test func providersTakeTheirOwnMark() throws {
        let providers = try Self.cases()["providers"] as! [String: Any]
        #expect(providers.count == ProviderID.allCases.count)
        for id in ProviderID.allCases {
            #expect(ModelLogo.forProvider(id) == providers[id.rawValue] as? String, "\(id.rawValue)")
        }
    }

    @Test func monochromeMarksAreTheSharedOnes() throws {
        let expected = try Self.cases()["monochrome"] as! [String]
        #expect(Set(expected) == ModelLogo.monochrome)
    }

    @Test func everyMarkHasItsFile() throws {
        let cases = try Self.cases()
        var logos = Set((cases["models"] as! [[String: Any]]).compactMap { $0["logo"] as? String })
        logos.formUnion((cases["providers"] as! [String: Any]).values.compactMap { $0 as? String })
        logos.formUnion(ModelLogo.monochrome)
        for logo in logos {
            let pdf = Self.root.appendingPathComponent("macos/Resources/Logos/\(logo).pdf")
            #expect(FileManager.default.fileExists(atPath: pdf.path), "\(logo)")
        }
    }
}
