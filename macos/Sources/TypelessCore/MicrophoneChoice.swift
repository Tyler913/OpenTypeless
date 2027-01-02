import Foundation

/// Which microphone to open when the chosen one isn't connected: the newest of those chosen by hand before that is, rather
/// than the system default, which is often the AirPods nobody meant to dictate into. Only for someone who chose one:
/// "System default" stays just that.
public enum MicrophoneChoice {
    /// How many choices are remembered.
    public static let remembered = 5

    /// `recent` (newest first) with `uid` chosen now; "" (the system default) is no microphone and changes nothing.
    public static func remembering(_ uid: String, in recent: [String]) -> [String] {
        guard !uid.isEmpty else { return recent }
        return Array(([uid] + recent.filter { $0 != uid }).prefix(remembered))
    }

    /// The microphone to open; nil for the system default.
    public static func pick(chosen: String?, recent: [String], isConnected: (String) -> Bool) -> String? {
        guard let chosen, !chosen.isEmpty else { return nil }
        return ([chosen] + recent.filter { $0 != chosen }).first(where: isConnected)
    }
}
