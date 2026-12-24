import Foundation

/// The settings window's places and pages by their raw values (WO-217, 4.0): six places in the sidebar, Home, History,
/// Modes, Words, Apps and Settings. Settings has three tabs (General, Recording & text, AI providers) and Words a second
/// half, You; each of them is a page, `place/tab`. A mode, or the keys, is a pane of Modes: `modes/<pane>`. Links and saved
/// anchors from 3.25 and earlier name pages that moved (Keys & modes, Recording & text, Style, AI providers, General; before
/// 3.15 Shortcut, Providers, Models, Vocabulary & Style): they open where those settings are now.
/// windows/src/TypelessCore/SettingsPages.cs is the same; both test suites read testdata/settings-page-cases.json, which also
/// lists where every setting of the older settings indexes went, and every row of 4.0's plan.
public enum SettingsPages {
    /// The sidebar's places, top to bottom.
    public static let places = ["home", "history", "modes", "words", "apps", "settings"]

    /// Every page's raw value, in the sidebar's order, a place's tabs in theirs.
    public static let all = ["home", "history", "modes", "words", "words/you", "apps", "settings/general",
                             "settings/recording", "settings/ai"]

    /// The names 3.25 and earlier had, or a place's own, and what they open now. `keys` and `shortcut` were asked for to set
    /// a key, so they open Modes on its keys; Vocabulary & Style's `style` stayed with the half that is You now.
    public static let renamed: [String: String] = [
        "keys": "modes/keys",
        "shortcut": "modes/keys",
        "recording": "settings/recording",
        "style": "words/you",
        "you": "words/you",
        "vocabulary": "words",
        "ai": "settings/ai",
        "providers": "settings/ai",
        "models": "settings/ai",
        "general": "settings/general",
        "settings": "settings/general",
    ]

    /// The panes of Modes with a name of their own; any other is one of the speaker's modes by its ID.
    public static let modePanes = ["dictate", "ask", "edit", "translate", "keys"]

    /// The place a page is in: `settings` for `settings/ai`.
    public static func place(of page: String) -> String {
        String(page.prefix { $0 != "/" })
    }

    /// The pages of a place, in its tabs' order; one for a place without tabs.
    public static func tabs(of place: String) -> [String] {
        all.filter { Self.place(of: $0) == place }
    }

    /// Where `raw` leads: a page's raw value, or `modes/<pane>`. Any case, spaces round it ignored; an old name is mapped
    /// (`renamed`), a tab or pane its place doesn't have opens the place, and a mode's ID keeps its own case. Nil for a name
    /// no page has had.
    public static func target(_ raw: String?) -> String? {
        let written = (raw ?? "").trimmingCharacters(in: CharacterSet(charactersIn: "/").union(.whitespacesAndNewlines))
        let name = written.lowercased()
        if all.contains(name) { return name }
        if let new = renamed[name] { return new }
        guard let slash = written.firstIndex(of: "/") else { return nil }
        let place = String(written[..<slash]).lowercased()
        if place == "modes" {
            let pane = String(written[written.index(after: slash)...])
            return "modes/" + (modePanes.contains(pane.lowercased()) ? pane.lowercased() : pane)
        }
        return all.contains(place) ? place : renamed[place]
    }

    /// The page `raw` opens (`target` without a mode's pane), today's raw value; nil for a name no page has had.
    public static func page(_ raw: String?) -> String? {
        guard let target = Self.target(raw) else { return nil }
        return all.contains(target) ? target : place(of: target)
    }

    /// The pane of Modes `raw` names, one of `modePanes` or a mode's ID; nil when it names none.
    public static func modePane(_ raw: String?) -> String? {
        guard let target = Self.target(raw), target.hasPrefix("modes/") else { return nil }
        return String(target.dropFirst("modes/".count))
    }
}
