import Foundation
import Testing
@testable import TypelessCore

/// WO-163: History's More menu, the same ids in the same order as Windows' (testdata/history-menu-cases.json).
@Suite struct HistoryMenuTests {
    static func cases() throws -> [[String: Any]] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/history-menu-cases.json"))
        let object = try JSONSerialization.jsonObject(with: data) as! [String: Any]
        return object["cases"] as! [[String: Any]]
    }

    @Test func menusAsTheCasesSay() throws {
        let items = try Self.cases()
        #expect(items.count >= 6)
        for item in items {
            let name = item["name"] as! String
            let menu = HistoryMenus.more(isFile: item["isFile"] as! Bool, hasTranscript: item["hasTranscript"] as! Bool,
                                         modesOn: item["modesOn"] as! Bool, hasTimes: item["hasTimes"] as! Bool,
                                         hasAudio: item["hasAudio"] as! Bool)
            #expect(HistoryMenus.outline(menu) == item["expected"] as! [String], "\(name)")
        }
    }

    @Test func neverAnEmptySubmenuOrADividerAtAnEnd() {
        for flags in 0..<32 {
            let menu = HistoryMenus.more(isFile: flags & 1 != 0, hasTranscript: flags & 2 != 0, modesOn: flags & 4 != 0,
                                         hasTimes: flags & 8 != 0, hasAudio: flags & 16 != 0)
            for list in [menu] + menu.map(\.children) where !list.isEmpty {
                #expect(list.first?.id != .divider)
                #expect(list.last?.id != .divider)
                for i in 1..<max(1, list.count) {
                    #expect(!(list[i].id == .divider && list[i - 1].id == .divider))
                }
            }
            for item in menu where item.id == .export {
                #expect(item.children.contains { $0.enabled && $0.id != .divider })
            }
        }
    }
}
