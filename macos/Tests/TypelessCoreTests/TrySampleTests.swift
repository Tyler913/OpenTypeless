import Foundation
import Testing
@testable import TypelessCore

/// WO-178: what a trial starts with, the same on both platforms (testdata/try-sample-cases.json).
@Suite struct TrySampleTests {
    private static func text(_ item: [String: Any], _ key: String, _ times: String) -> String {
        String(repeating: item[key] as! String, count: item[times] as? Int ?? 1)
    }

    private static func status(_ name: String) -> HistoryPruning.Kind {
        switch name {
        case "finished": return .finished
        case "failed": return .failed
        case "cancelled": return .cancelled
        default: return .inProgress
        }
    }

    @Test func theNewestDictationThatFits() throws {
        let cases = try CustomModeTests.file("try-sample-cases.json")["samples"] as! [[String: Any]]
        #expect(!cases.isEmpty)
        for item in cases {
            let records = (item["records"] as! [[String: Any]]).map {
                TrySample.Candidate(status: Self.status($0["status"] as! String), kind: HistoryKind(rawValue: $0["kind"] as! String)!,
                                    transcript: Self.text($0, "text", "times"))
            }
            #expect(TrySample.text(records, sample: "SAMPLE") == Self.text(item, "expected", "expectedTimes"), "\(item["name"] as! String)")
        }
    }

    @Test func theSelectionIsWhatWentIn() throws {
        let cases = try CustomModeTests.file("try-sample-cases.json")["selections"] as! [[String: Any]]
        #expect(!cases.isEmpty)
        for item in cases {
            let records = (item["records"] as! [[String: Any]]).map {
                TrySample.Candidate(status: Self.status($0["status"] as! String), kind: HistoryKind(rawValue: $0["kind"] as! String)!,
                                    transcript: $0["text"] as! String, text: Self.text($0, "inserted", "times"))
            }
            #expect(TrySample.selection(records, sample: "SAMPLE") == item["expected"] as! String, "\(item["name"] as! String)")
        }
    }

    @Test func aLongTextIsCut() throws {
        let cases = try CustomModeTests.file("try-sample-cases.json")["cuts"] as! [[String: Any]]
        #expect(!cases.isEmpty)
        for item in cases {
            #expect(TrySample.cut(Self.text(item, "text", "times")) == Self.text(item, "expected", "expectedTimes"))
        }
    }
}
