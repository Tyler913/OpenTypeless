import Carbon.HIToolbox
import TypelessCore

/// The current keyboard layout's keys under ⌘ (see `CommandKeys`). Main thread only, as the Text Input Sources calls are.
///
/// Which layout is current is asked each time a shortcut is pressed or read, which costs next to nothing and can't be out of
/// date; only its table is kept, for as long as the layout and the kind of keyboard stay the same.
@MainActor
enum KeyboardLayout {
    private static var kept: (id: String, keyboard: UInt8, keys: CommandKeys)?

    static var commandKeys: CommandKeys {
        // The layout itself: an input method such as Pinyin types on one of its own, which this names too.
        guard let source = TISCopyCurrentKeyboardLayoutInputSource()?.takeRetainedValue(),
              let id = property(source, kTISPropertyInputSourceID, as: CFString.self) as String? else { return CommandKeys() }
        let keyboard = LMGetKbdType()
        if let kept, kept.id == id, kept.keyboard == keyboard { return kept.keys }
        let keys = CommandKeys(table(source, keyboard: keyboard))
        kept = (id, keyboard, keys)
        return keys
    }

    /// The key to press with ⌘ for `letter`.
    static func keyCode(for letter: Character) -> CGKeyCode {
        commandKeys.keyCode(for: letter) ?? 0
    }

    private static func table(_ source: TISInputSource, keyboard: UInt8) -> [UInt16: String] {
        guard let data = property(source, kTISPropertyUnicodeKeyLayoutData, as: CFData.self),
              let bytes = CFDataGetBytePtr(data) else { return [:] }
        let command = UInt32(cmdKey >> 8) & 0xFF
        return bytes.withMemoryRebound(to: UCKeyboardLayout.self, capacity: 1) { layout in
            var table: [UInt16: String] = [:]
            for code in UInt16(0)..<128 {
                var dead: UInt32 = 0
                var length = 0
                var characters = [UniChar](repeating: 0, count: 4)
                guard UCKeyTranslate(layout, code, UInt16(kUCKeyActionDown), command, UInt32(keyboard),
                                     OptionBits(kUCKeyTranslateNoDeadKeysMask), &dead, characters.count, &length,
                                     &characters) == noErr, length > 0 else { continue }
                table[code] = String(decoding: characters[..<length], as: UTF16.self)
            }
            return table
        }
    }

    private static func property<T>(_ source: TISInputSource, _ key: CFString, as type: T.Type) -> T? {
        TISGetInputSourceProperty(source, key).map { Unmanaged<AnyObject>.fromOpaque($0).takeUnretainedValue() as! T }
    }
}
