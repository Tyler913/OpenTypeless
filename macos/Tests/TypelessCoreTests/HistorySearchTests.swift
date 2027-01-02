import Foundation
import Testing
@testable import TypelessCore

/// History's search index and its loading order at launch (WO-56). The same cases on Windows (HistorySearchTests.cs).
@Suite struct HistorySearchTests {
    private func makeIndex(_ documents: (String, [String])...) -> HistorySearchIndex {
        HistorySearchIndex().updated(documents.map { HistorySearchIndex.Document(id: $0.0, texts: $0.1) })
    }

    @Test func findsTextIgnoringCaseAccentsWidthAndSpacing() {
        let index = makeIndex(("a", ["Meet at the Café", "meet at the cafe"]),
                          ("b", ["明天下午三点开会"]),
                          ("c", ["Line one\n\n  line two"]),
                          ("d", ["ＦＵＬＬ width"]))
        #expect(index.matches("CAFE") == ["a"])
        #expect(index.matches("café") == ["a"])
        #expect(index.matches("三点") == ["b"])
        #expect(index.matches("one line") == ["c"])
        #expect(index.matches("full") == ["d"])
        #expect(index.matches("nothing like it") == [])
    }

    /// The fold as it was before WO-64: the whole text through Foundation. The fast path must give the same bytes.
    private func referenceFold(_ text: String) -> [UInt8] {
        var bytes: [UInt8] = []
        var lastWasSpace = false
        for scalar in text.decomposedStringWithCompatibilityMapping.lowercased().unicodeScalars {
            if scalar.value < 0x80 || scalar.properties.generalCategory != .nonspacingMark {
                if scalar.properties.isWhitespace {
                    if !lastWasSpace { bytes.append(0x20) }
                    lastWasSpace = true
                    continue
                }
                UTF8.encode(scalar) { bytes.append($0) }
                lastWasSpace = false
            }
        }
        return bytes
    }

    @Test func theFastFoldMatchesFoldingTheWholeText() {
        let samples = ["Café\n  Crème", "e\u{301}t\u{E9}", "ＦＵＬＬ　width，（全角）", "季度预算（Budget 7）下周再讨论。",
                       "「引号」—“quotes”… ΣΑΣ İstanbul ﬁne ①", "한국어 が ガ \u{00A0}nbsp\u{2002}en", "", "   ", "A\u{323}\u{307}b"]
        let pool = Array("aZ \t\né\u{301}\u{323}ÅﬁＡｚ　，。（）「」—“”…한が\u{3000}İ㎏①ß三点算·")
        // A fixed sequence (a linear congruential generator), so a failure can be run again.
        var state: UInt64 = 1
        func next(_ bound: Int) -> Int {
            state = state &* 6364136223846793005 &+ 1442695040888963407
            return Int((state >> 33) % UInt64(bound))
        }
        let random = (0..<2000).map { _ in String((0..<next(13)).map { _ in pool[next(pool.count)] }) }
        for text in samples + random {
            #expect(HistorySearchIndex.fold(text) == referenceFold(text), "\(text.debugDescription)")
        }
    }

    @Test func findsTheNeedleAtEveryPlace() {
        // Every length around the 16-byte blocks, the needle at every place, and near misses that share its ends.
        for length in [1, 2, 3, 15, 16, 17, 40] {
            let needle = (0..<length).map { UInt8(0x61 + $0 % 26) }
            for size in [length, length + 1, 31, 32, 33, 64, 100] where size >= length {
                for place in 0...(size - length) {
                    var haystack = [UInt8](repeating: 0x2E, count: size)
                    if length > 2, place > 0 {
                        // A decoy before it: the right first and last bytes, the wrong middle.
                        var decoy = needle
                        decoy[length / 2] = 0x2D
                        if place >= length { haystack.replaceSubrange(0..<length, with: decoy) }
                    }
                    haystack.replaceSubrange(place..<(place + length), with: needle)
                    let found = haystack.withUnsafeBytes { h in
                        needle.withUnsafeBytes { n in HistorySearchIndex.find(n, in: h, from: 0) }
                    }
                    let expected = (0...(size - length)).first { Array(haystack[$0..<($0 + length)]) == needle }
                    #expect(found == expected, "length \(length), size \(size), place \(place)")
                    let after = haystack.withUnsafeBytes { h in
                        needle.withUnsafeBytes { n in HistorySearchIndex.find(n, in: h, from: place + 1) }
                    }
                    #expect(after == nil || after! > place)
                }
            }
        }
        let empty: [UInt8] = []
        #expect(empty.withUnsafeBytes { h in [UInt8(1)].withUnsafeBytes { n in HistorySearchIndex.find(n, in: h, from: 0) } } == nil)
    }

    @Test func aBlankQueryIsNoSearch() {
        let index = makeIndex(("a", ["text"]))
        #expect(index.matches("") == nil)
        #expect(index.matches("  \n") == nil)
    }

    @Test func keepsTheDocumentsOrderAndCountsEachOnce() {
        let index = makeIndex(("new", ["release notes", "release"]), ("mid", ["nothing"]), ("old", ["the release"]))
        #expect(index.matches("release") == ["new", "old"])
        #expect(index.count == 3)
    }

    @Test func aQueryDoesNotMatchAcrossTwoTextsOrTwoDocuments() {
        let index = makeIndex(("a", ["ends with foo", "bar starts"]), ("b", ["baz"]))
        #expect(index.matches("foo bar") == [])
        #expect(index.matches("starts baz") == [])
        #expect(index.matches("bar") == ["a"])
    }

    @Test func aRebuildFollowsChangesAndRemovals() {
        let index = makeIndex(("a", ["first draft"]), ("b", ["second"]))
        let updated = index.updated([.init(id: "c", texts: ["a third draft"]), .init(id: "a", texts: ["first final"])])
        #expect(updated.matches("draft") == ["c"])
        #expect(updated.matches("f") == ["c", "a"])
        #expect(updated.matches("second") == [])
        // The old index is left as it was.
        #expect(index.matches("first draft") == ["a"])
    }

    @Test func loadsTheNewestFoldersFirst() {
        let split = HistoryLoading.split(["20261201-090000-AAAA", "20261219-101500-BBBB", "20250101-000000-CCCC", "20261219-101459-DDDD"], first: 2)
        #expect(split.first == ["20261219-101500-BBBB", "20261219-101459-DDDD"])
        #expect(split.others == ["20261201-090000-AAAA", "20250101-000000-CCCC"])
        let all = HistoryLoading.split(["b", "a"], first: 5)
        #expect(all.first == ["b", "a"])
        #expect(all.others.isEmpty)
    }

    @Test func concurrentMapKeepsTheOrder() {
        let items = (0..<1000).map(String.init)
        let results = HistoryLoading.concurrentMap(items) { $0 == "7" ? nil : "#" + $0 }
        #expect(results.count == 1000)
        #expect(results[7] == nil)
        #expect(results[999] == "#999")
        #expect((0..<1000).filter { $0 != 7 }.allSatisfy { results[$0] == "#\($0)" })
    }

    /// testdata/history-loading-cases.json, shared with the Windows tests.
    private static func loadingCases(_ name: String) throws -> [[String: Any]] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/history-loading-cases.json"))
        return try #require((try JSONSerialization.jsonObject(with: data) as? [String: Any])?[name] as? [[String: Any]])
    }

    @Test func undecodableRecordsMatchSharedCases() throws {
        for item in try Self.loadingCases("records") {
            let state = HistoryLoading.state(ofUndecodable: Data((item["text"] as! String).utf8))
            #expect(state.rawValue == item["state"] as? String, "\(item["name"] ?? "")")
        }
    }

    @Test func folderActionsMatchSharedCases() throws {
        for item in try Self.loadingCases("folders") {
            let record = try #require(HistoryLoading.RecordState(rawValue: item["record"] as! String))
            let action = HistoryLoading.action(record: record, audioBytes: (item["audioBytes"] as? NSNumber)?.int64Value,
                                               inUse: item["inUse"] as! Bool, hasOthers: item["hasOthers"] as! Bool)
            #expect(action.rawValue == item["action"] as? String, "\(item["name"] ?? "")")
        }
    }

    @Test func folderDatesAndDurationsMatchSharedCases() throws {
        for item in try Self.loadingCases("dates") {
            let zone = try #require(TimeZone(secondsFromGMT: (item["utcOffsetMinutes"] as! Int) * 60))
            let date = HistoryLoading.date(ofFolder: item["folder"] as! String, in: zone)
            #expect(date?.timeIntervalSince1970 == (item["epoch"] as? NSNumber)?.doubleValue, "\(item["folder"] ?? "")")
        }
        for item in try Self.loadingCases("durations") {
            #expect(HistoryLoading.seconds(ofRecording: (item["bytes"] as! NSNumber).int64Value) == (item["seconds"] as! NSNumber).doubleValue)
        }
        for item in try Self.loadingCases("cut") {
            let cut = HistoryLoading.isCutShort(recording: (item["bytes"] as! NSNumber).int64Value, duration: (item["duration"] as! NSNumber).doubleValue)
            #expect(cut == (item["cut"] as? Bool), "\(item)")
        }
    }
}
