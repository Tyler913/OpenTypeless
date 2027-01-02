import Foundation

/// Mouse buttons as shortcut keys (4.12). Every button gets a key code of its own, past the keyboard's, so a button is a
/// `KeyChord` like any key: it can have modifiers, it's saved, compared and refused as one, and `ShortcutMap` finds its
/// action. The codes are saved in settings, so they never change. The same on Windows; both test suites read
/// `testdata/mouse-button-cases.json`.
///
/// How a button reaches the app depends on the mouse and its software, not on its brand:
/// - Ordinary buttons (middle, back, forward, and on macOS any further one) come from the system as mouse events.
/// - A button that types a key (a Razer Naga's side keys, or one that Synapse, Armoury Crate, G HUB… was told to press a
///   key for) comes as that key, which the keyboard's own monitor reads.
/// - A button that Logi Options+ has taken over comes from neither, only as a Logitech HID++ report (see
///   `LogitechButtonSession`).
public enum MouseButton {
    /// Added to the button's number, as people count them: 3 is the middle one, 4 back, 5 forward.
    static let numbered: Int64 = 0x10000
    /// Added to the number Logitech gives the button (its control ID).
    static let logitech: Int64 = 0x20000

    public static let middle = numbered + 3
    public static let back = numbered + 4
    public static let forward = numbered + 5

    /// The code of button `number` (3 to 32); nil for the left and the right button, which are never a shortcut.
    public static func code(number: Int) -> Int64? {
        (3...32).contains(number) ? numbered + Int64(number) : nil
    }

    /// The code of Logitech's control `id`; nil for the left and the right button. Its middle, back and forward buttons are
    /// the ordinary ones, whichever way they come: the shortcut keeps working when Options+ is set up otherwise, or gone.
    public static func code(logitechControl id: UInt16) -> Int64? {
        switch id {
        case 0, 0x50, 0x51: return nil
        case 0x52: return middle
        case 0x53: return back
        case 0x56: return forward
        default: return logitech + Int64(id)
        }
    }

    public static func isMouse(_ keyCode: Int64) -> Bool { keyCode >= numbered && keyCode < logitech + 0x10000 }

    /// The button's number, 3 to 32; nil for a key, or a button only Logitech has.
    public static func number(of keyCode: Int64) -> Int? {
        keyCode > numbered && keyCode < logitech ? Int(keyCode - numbered) : nil
    }

    /// Logitech's number for the button; nil for a key or an ordinary button.
    public static func logitechControl(of keyCode: Int64) -> UInt16? {
        isMouse(keyCode) && keyCode >= logitech ? UInt16(keyCode - logitech) : nil
    }

    /// The thumb button of the MX Master series (Logitech's "gesture button").
    public static let gestureControl: UInt16 = 0xC3
    /// The button behind the wheel that switches how it scrolls.
    public static let wheelModeControl: UInt16 = 0xC4
}

/// One button can come twice: as Logitech's report, and as the click Options+ then makes of it. Only the first counts, and
/// only its own release ends it. The same on Windows.
public struct MouseButtonTracker: Sendable {
    public enum Source: String, Sendable {
        /// The system's mouse events.
        case system
        /// Logitech's HID++ reports.
        case logitech
    }

    public enum Outcome: String, Sendable {
        case press
        case release
        /// Nothing new: a repeat, or the same click seen the other way.
        case ignore
    }

    /// The same button from the other source this soon after it was last heard of is the same click.
    public static let echoWindow: TimeInterval = 0.3

    private var held: [Int64: Source] = [:]
    private var last: [Int64: (source: Source, at: TimeInterval)] = [:]

    public init() {}

    /// The buttons `source` holds down.
    public func held(by source: Source) -> [Int64] { held.filter { $0.value == source }.keys.sorted() }

    public mutating func note(_ code: Int64, down: Bool, from source: Source, at time: TimeInterval) -> Outcome {
        if down {
            guard held[code] == nil else { return .ignore }
            if let last = last[code], last.source != source, time - last.at < Self.echoWindow { return .ignore }
            held[code] = source
            last[code] = (source, time)
            return .press
        }
        guard held[code] == source else { return .ignore }
        held[code] = nil
        last[code] = (source, time)
        return .release
    }

    /// `source` is gone (unplugged, switched off): the buttons it held, which nothing else would let go of.
    public mutating func lost(_ source: Source) -> [Int64] {
        let codes = held(by: source)
        for code in codes { held[code] = nil }
        return codes
    }
}
