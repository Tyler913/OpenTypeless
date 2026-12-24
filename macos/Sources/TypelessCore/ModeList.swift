import Foundation

/// The speaker's own modes as a list (WO-188): what New mode offers, the name a new one gets, whether a blank one that's
/// left is kept, a mode moved up or down or dragged to a place, and a copy of one (WO-202). The order is the array's, and every place that lists the modes follows it.
/// The same as Windows' `ModeList`; both test suites read `testdata/mode-list-cases.json`.
public enum ModeList {
    /// An example New mode offers.
    public struct Example: Equatable, Sendable, Identifiable {
        public let name: String
        public let instruction: String
        /// What it makes, in a few words (WO-202).
        public let line: String
        /// A mode has its name already, whatever the case of its letters: it says "Added" and can't be picked.
        public let isAdded: Bool
        public var id: String { name }
    }

    /// `starters` as New mode offers them beside `modes`, in their order.
    public static func examples(_ starters: [CustomModes.Starter], beside modes: [CustomMode]) -> [Example] {
        let taken = names(of: modes)
        return starters.map { starter in
            Example(name: starter.name, instruction: starter.instruction, line: starter.line,
                    isAdded: taken.contains(key(starter.name)))
        }
    }

    /// `name` for a new mode beside `modes`: as it is, or with the first number no mode has it with ("New mode 2"), cut so
    /// it's never longer than a name may be.
    public static func freeName(_ name: String, beside modes: [CustomMode]) -> String {
        let taken = names(of: modes)
        let base = CustomModes.trimmedName(name)
        let whole = String(base.prefix(CustomModes.nameLimit))
        return taken.contains(key(whole)) ? numbered(base, from: 2, taken: taken) : whole
    }

    /// `base` with the first number from `first` up no mode has it with, cut so it's never longer than a name may be.
    private static func numbered(_ base: String, from first: Int, taken: Set<String>) -> String {
        var number = first
        while true {
            let end = " \(number)"
            let free = CustomModes.trimmedName(String(base.prefix(CustomModes.nameLimit - end.count))) + end
            if !taken.contains(key(free)) { return free }
            number += 1
        }
    }

    /// The name of a copy of the mode called `name` (WO-202): "Email reply" gives "Email reply 2", and the copy "Email reply 2"
    /// gives "Email reply 3" while "Email reply" is there too; a number that's the name's own stays ("Report 2026 2").
    public static func copyName(of name: String, beside modes: [CustomMode]) -> String {
        let taken = names(of: modes)
        let base = CustomModes.trimmedName(name)
        if let space = base.lastIndex(of: " ") {
            let number = base[base.index(after: space)...]
            let original = CustomModes.trimmedName(String(base[..<space]))
            // As `numbered` writes them: 2 to 99, no zero first.
            if (1...2).contains(number.count), number.allSatisfy({ $0.isASCII && $0.isNumber }), number.first != "0",
               let copy = Int(number), copy >= 2, taken.contains(key(original)) {
                return numbered(original, from: copy + 1, taken: taken)
            }
        }
        return numbered(base, from: 2, taken: taken)
    }

    /// `modes` with a copy of the mode `id` right after it (WO-202), everything it has but its ID, `newID`, and its name
    /// (`copyName`); its key is kept elsewhere and stays its own. nil when there are `CustomModes.limit` modes or none is `id`.
    public static func duplicating(_ id: String, as newID: String, in modes: [CustomMode]) -> [CustomMode]? {
        guard modes.count < CustomModes.limit, let index = modes.firstIndex(where: { $0.id == id }) else { return nil }
        var copy = modes[index]
        copy.id = newID
        copy.name = copyName(of: copy.name, beside: modes)
        var list = modes
        list.insert(copy, at: index + 1)
        return list
    }

    /// Whether a mode made blank stays when its editor is left with `instruction` in its field: a mode without one does
    /// nothing. One without a name stays, under the name it was given.
    public static func keepsBlank(instruction: String) -> Bool {
        !CustomModes.trimmedInstruction(instruction).isEmpty
    }

    /// Whether the mode `id` can go `steps` places down the list (up when negative).
    public static func canMove(_ id: String, by steps: Int, in modes: [CustomMode]) -> Bool {
        guard steps != 0, let index = modes.firstIndex(where: { $0.id == id }) else { return false }
        return modes.indices.contains(index + steps)
    }

    /// `modes` with the mode `id` moved `steps` places down (up when negative), the others in their order; as they are when
    /// it can't go there.
    public static func moved(_ id: String, by steps: Int, in modes: [CustomMode]) -> [CustomMode] {
        guard canMove(id, by: steps, in: modes), let index = modes.firstIndex(where: { $0.id == id }) else { return modes }
        var list = modes
        let mode = list.remove(at: index)
        list.insert(mode, at: index + steps)
        return list
    }

    /// `modes` with the mode `id` dragged to the place `index` in the list after it (4.0), the first or the last for one past
    /// an end, the others in their order; as they are when none is `id`.
    public static func moved(_ id: String, to index: Int, in modes: [CustomMode]) -> [CustomMode] {
        guard let from = modes.firstIndex(where: { $0.id == id }) else { return modes }
        return moved(id, by: min(max(index, 0), modes.count - 1) - from, in: modes)
    }

    /// What `mode` does, in the list's one line under its name (4.0): its starter's line while the instruction is still the
    /// starter's, in the app's language; else the instruction, its start on one line.
    public static func line(of mode: CustomMode) -> String {
        let own = CustomModes.trimmedInstruction(mode.instruction)
        return CustomModes.starters.first { $0.instruction == own }?.line ?? ListLine.start(of: own)
    }

    private static func key(_ name: String) -> String { CustomModes.trimmedName(name).lowercased() }

    private static func names(of modes: [CustomMode]) -> Set<String> { Set(modes.map { key($0.name) }) }
}
