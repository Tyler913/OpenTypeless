import Foundation
import Testing
@testable import TypelessCore

/// Numbers, money and sizes in each UI language (WO-39): both apps write the same characters.
@Suite struct LocalNumbersTests {
    private struct NumberCase: Decodable {
        let language: String
        let kind: String
        let value: Double
        let text: String
    }

    private struct CaseFile: Decodable {
        let cases: [NumberCase]
    }

    /// testdata/number-format-cases.json, shared with the Windows tests.
    @Test func sharedCases() throws {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/number-format-cases.json"))
        let cases = try JSONDecoder().decode(CaseFile.self, from: data).cases
        #expect(cases.count >= 100)
        for c in cases {
            let language = try #require(AppLanguage(rawValue: c.language), "unknown language \(c.language)")
            let numbers = LocalNumbers(language)
            let text: String
            switch c.kind {
            case "count": text = numbers.count(Int(c.value))
            case "money": text = numbers.money(c.value)
            case "spend": text = numbers.spend(c.value)
            case "rate": text = numbers.rate(c.value)
            case "ratio": text = numbers.ratio(c.value)
            case "bytes": text = numbers.bytes(Int64(c.value))
            default:
                Issue.record("unknown kind \(c.kind)")
                continue
            }
            #expect(text == c.text, "\(c.language) \(c.kind) \(c.value): got \(text)")
        }
    }

    /// The judge's French examples (round 9): no "2,159" that reads as two point one five nine.
    @Test func frenchReadsAsFrench() {
        let french = LocalNumbers(.fr)
        #expect(french.count(2159) == "2\u{202F}159")
        #expect(french.ratio(1.5) == "1,5×")
        #expect(french.money(0.0006) == "0,0006\u{00A0}$US")
        #expect(french.bytes(90_000) == "90 Ko")
    }

    /// English stays as it was before the formatter.
    @Test func englishIsUnchanged() {
        let english = LocalNumbers(.en)
        #expect(english.count(12345) == "12,345")
        #expect(english.money(1234.5) == "$1,234.50")
        #expect(english.spend(0.004) == "<$0.01")
        #expect(english.rate(0.75) == "$0.75")
    }
}
