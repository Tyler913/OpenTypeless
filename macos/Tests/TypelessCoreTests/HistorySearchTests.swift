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
}
