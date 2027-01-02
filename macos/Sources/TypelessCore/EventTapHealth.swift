import Foundation

/// How far macOS lets the app listen to the keyboard and press keys. Up to 27.2 there is Accessibility, on or off. From 27.3
/// it's given under System & App Protection Override, for every app or for chosen ones only, and with chosen ones
/// "trusted" is still the system's answer, though no key reaches the shortcut's event tap.
public enum InputAccess: String, Sendable, Equatable {
    case none
    /// 27.3 and later: keys can be pressed in the apps the user chose, and the shortcut isn't heard.
    case chosenApps
    case full

    /// `allApps`: what the system says when asked about every app, nil where there's no such question (before 27.3).
    public init(trusted: Bool, allApps: Bool?) {
        self = !trusted ? .none : allApps == false ? .chosenApps : .full
    }
}

/// What to do about the hotkey's event tap, as it's found by a look at it now and then. The tap is an active one: every key
/// on the Mac waits for its answer, so one left behind after the permission was taken away holds up the whole keyboard.
public enum EventTapHealth {
    public enum Step: String, Sendable, Equatable {
        /// It listens.
        case leave
        /// macOS turned it off: on again.
        case enable
        /// It can't be turned on, or was made under another permission: taken down and made again.
        case rebuild
        /// Nothing may listen any more: taken down at once, and tried again until it may.
        case remove
    }

    /// `access` is the permission now, `madeWith` the one there was when the tap was made.
    public static func step(access: InputAccess, madeWith: InputAccess, isEnabled: Bool) -> Step {
        guard access != .none else { return .remove }
        guard access == madeWith else { return .rebuild }
        return isEnabled ? .leave : .enable
    }

    /// After turning it on: one that's still off stays off, however often it's turned on.
    public static func afterEnabling(isEnabled: Bool) -> Step {
        isEnabled ? .leave : .rebuild
    }
}
