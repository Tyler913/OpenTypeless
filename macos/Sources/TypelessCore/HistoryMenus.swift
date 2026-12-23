import Foundation

/// One item of History's More menu (⋯), by its id: whether it's enabled, and a submenu's items (WO-163).
public struct HistoryMenuItem: Equatable, Sendable {
    public let id: HistoryMenus.ID
    public let enabled: Bool
    /// A submenu's items, in order (Export ›); empty for any other item.
    public let children: [HistoryMenuItem]

    public init(_ id: HistoryMenus.ID, enabled: Bool = true, children: [HistoryMenuItem] = []) {
        self.id = id
        self.enabled = enabled
        self.children = children
    }
}

/// What History's More menu (⋯) holds for an entry, and in what order (WO-163), decided here so both apps' pages render
/// the same list. As Windows', checked by `testdata/history-menu-cases.json`.
public enum HistoryMenus {
    /// An item of the menu. The pages give each its title and action.
    public enum ID: String, Sendable, CaseIterable {
        /// Clean up again › (a dictation).
        case cleanUpAgain
        /// Translate into › (a dictation).
        case translateInto
        /// As a mode › (while one of the speaker's modes is on).
        case asMode
        /// Export › (its items in `children`).
        case export
        /// "Re-transcribe this file to get timed exports", dimmed: a file transcribed before its chunks' times were kept.
        case timedNote
        /// Subtitles (SRT)…
        case subtitlesSrt
        /// Subtitles (VTT)…
        case subtitlesVtt
        /// Text with timestamps…
        case timestampedText
        /// Markdown with timestamps…
        case timestampedMarkdown
        /// Recording (WAV)…: the old "Save recording…", its name kept as the item's accessibility label.
        case saveRecording
        /// Show recording in Finder / File Explorer.
        case showRecording
        /// A divider between sections.
        case divider
    }

    /// The More menu, in sections with a divider between: the actions (a dictation's Clean up again › and Translate
    /// into ›, and As a mode › while `modesOn`), then Export › (a file's timed exports, dimmed with `timedNote` at their
    /// top when it kept no times, then the recording), then Show recording. `hasTranscript`: the entry finished with a
    /// transcript (`RedoMenu.applies` or `appliesAsMode`). A file's timed exports show while it has times, or (dimmed)
    /// while its recording is there to transcribe again. Never an empty menu or submenu: empty when there's nothing.
    public static func more(isFile: Bool, hasTranscript: Bool, modesOn: Bool, hasTimes: Bool,
                            hasAudio: Bool) -> [HistoryMenuItem] {
        var sections: [[HistoryMenuItem]] = []
        var actions: [HistoryMenuItem] = []
        if hasTranscript {
            if !isFile { actions += [HistoryMenuItem(.cleanUpAgain), HistoryMenuItem(.translateInto)] }
            if modesOn { actions.append(HistoryMenuItem(.asMode)) }
        }
        if !actions.isEmpty { sections.append(actions) }
        var exports: [HistoryMenuItem] = []
        if isFile, hasTranscript, hasTimes || hasAudio {
            if !hasTimes { exports.append(HistoryMenuItem(.timedNote, enabled: false)) }
            for id in [ID.subtitlesSrt, .subtitlesVtt, .timestampedText, .timestampedMarkdown] {
                exports.append(HistoryMenuItem(id, enabled: hasTimes))
            }
        }
        if hasAudio {
            if !exports.isEmpty { exports.append(HistoryMenuItem(.divider)) }
            exports.append(HistoryMenuItem(.saveRecording))
        }
        if !exports.isEmpty { sections.append([HistoryMenuItem(.export, children: exports)]) }
        if hasAudio { sections.append([HistoryMenuItem(.showRecording)]) }
        var items: [HistoryMenuItem] = []
        for (i, section) in sections.enumerated() {
            if i > 0 { items.append(HistoryMenuItem(.divider)) }
            items += section
        }
        return items
    }

    /// The menu as the shared cases write it: each id in order, a submenu's as "export/id", " (dimmed)" after one that's
    /// off.
    public static func outline(_ items: [HistoryMenuItem]) -> [String] {
        var lines: [String] = []
        for item in items {
            lines.append(item.id.rawValue + (item.enabled ? "" : " (dimmed)"))
            for child in item.children {
                lines.append(item.id.rawValue + "/" + child.id.rawValue + (child.enabled ? "" : " (dimmed)"))
            }
        }
        return lines
    }
}
