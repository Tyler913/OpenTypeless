import Foundation

/// The outline a mode has in Modes' list, on Home and in the panel (4.0): a built-in one's own, and for one of the speaker's
/// the one of the starter it was made from, which nobody chooses. Each app draws it from its own symbols. The same as Windows'
/// `ModeIcon`; both test suites read `testdata/mode-list-cases.json`.
public enum ModeIcon: String, CaseIterable, Sendable {
    case dictate, ask, edit, translate
    /// The speaker's own, by what the starter writes: a reply, short points, minutes, a formal letter, a prompt, a commit.
    case mail, points, notes, formal, prompt, code
    /// A mode made blank, or of a starter this version doesn't know.
    case own

    /// The icon of `mode`: the starter's noted in it, else the one whose instruction it still has (as `ModeSamples.starter`).
    public static func of(_ mode: CustomMode) -> ModeIcon {
        if let made = CustomModes.keptStarter(mode.starter), let icon = icon(starter: made) { return icon }
        let own = CustomModes.trimmedInstruction(mode.instruction)
        return CustomModes.starters.first { $0.instruction == own }.flatMap { icon(starter: $0.id) } ?? .own
    }

    /// The icon of the starter with this ID; nil for one this version doesn't know.
    public static func icon(starter id: String) -> ModeIcon? {
        switch id {
        case "email": return .mail
        case "bullets": return .points
        case "meeting": return .notes
        case "formal": return .formal
        case "prompt": return .prompt
        case "commit": return .code
        default: return nil
        }
    }
}
