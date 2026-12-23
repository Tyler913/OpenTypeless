import Foundation

/// The speaker's own modes as a list (WO-188): what New mode offers, the name a new one gets, whether a blank one that's
/// left is kept, and a mode moved up or down. The order is the array's, and every place that lists the modes follows it.
/// The same as Windows' `ModeList`; both test suites read `testdata/mode-list-cases.json`.
public enum ModeList {
    /// An example New mode offers.
    public struct Example: Equatable, Sendable, Identifiable {
        public let name: String
        public let instruction: String
        /// A mode has its name already, whatever the case of its letters: it says "Added" and can't be picked.
        public let isAdded: Bool
        public var id: String { name }
    }

    /// `starters` as New mode offers them beside `modes`, in their order.
    public static func examples(_ starters: [CustomModes.Starter], beside modes: [CustomMode]) -> [Example] {
        let taken = names(of: modes)
        return starters.map { starter in
            Example(name: starter.name, instruction: starter.instruction, isAdded: taken.contains(key(starter.name)))
        }
    }

    /// `name` for a new mode beside `modes`: as it is, or with the first number no mode has it with ("New mode 2"), cut so
    /// it's never longer than a name may be.
    public static func freeName(_ name: String, beside modes: [CustomMode]) -> String {
        let taken = names(of: modes)
        let base = CustomModes.trimmedName(name)
        var free = String(base.prefix(CustomModes.nameLimit))
        var number = 2
        while taken.contains(key(free)) {
            let end = " \(number)"
            free = CustomModes.trimmedName(String(base.prefix(CustomModes.nameLimit - end.count))) + end
            number += 1
        }
        return free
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

    private static func key(_ name: String) -> String { CustomModes.trimmedName(name).lowercased() }

    private static func names(of modes: [CustomMode]) -> Set<String> { Set(modes.map { key($0.name) }) }
}
