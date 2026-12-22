import Foundation

/// The settings window's pages by their raw values (WO-100, 3.15): Home and History, then the dictation group (Keys &
/// modes, Recording & text, Words, Style, Apps), AI providers, and General. Links and saved anchors from 3.14 and earlier
/// name pages that were renamed or merged (Shortcut, Providers, Models, Vocabulary & Style): they open the page that holds
/// those settings now. windows/src/TypelessCore/SettingsPages.cs is the same; both test suites read
/// testdata/settings-page-cases.json, which also lists where every setting of the 3.14 settings index went.
public enum SettingsPages {
    /// Every page's raw value, in the sidebar's order.
    public static let all = ["home", "history", "keys", "recording", "words", "style", "apps", "ai", "general"]

    /// The pages 3.14 and earlier had that are another page now (Vocabulary & Style kept `style`).
    public static let renamed: [String: String] = [
        "shortcut": "keys",
        "providers": "ai",
        "models": "ai",
        "vocabulary": "words",
    ]

    /// The page `raw` names, today's raw value: a page's own (in any case, spaces round it ignored) or an old name mapped
    /// to its new page; nil for a name no page has had.
    public static func page(_ raw: String?) -> String? {
        let name = (raw ?? "").trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        if all.contains(name) { return name }
        return renamed[name]
    }
}
