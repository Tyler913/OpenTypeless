import Foundation

/// What a recording changed on one output (see `OtherAudio`), to undo: the volume it had when the change was to its
/// volume, and what it was lowered to. Neither for a mute.
public struct OutputChange: Codable, Equatable, Sendable {
    public let deviceUID: String
    public let volume: Float?
    public var lowered: Float?

    public init(deviceUID: String, volume: Float? = nil, lowered: Float? = nil) {
        self.deviceUID = deviceUID
        self.volume = volume
        self.lowered = lowered
    }
}

/// The outputs still to be put back, one change each. An output that goes away while it's muted (headphones switched off
/// mid-recording) keeps its mute, and came back silent: so a change that can't be undone stays on the list until its
/// output is there again.
public enum OutputChanges {
    /// More than anyone has of them; the oldest goes.
    public static let limit = 8

    /// `list` with `change`, in place of one on the same output.
    public static func adding(_ change: OutputChange, to list: [OutputChange]) -> [OutputChange] {
        Array((list.filter { $0.deviceUID != change.deviceUID } + [change]).suffix(limit))
    }

    /// Undoes each change, and answers with the ones left for another time: those `undo` says couldn't be undone (false),
    /// and the one on `running`, the output a recording under way has changed.
    public static func undoing(_ list: [OutputChange], except running: String? = nil,
                               undo: (OutputChange) -> Bool) -> [OutputChange] {
        list.filter { $0.deviceUID == running || !undo($0) }
    }

    /// The list as saved; also the single change that versions before it kept.
    public static func stored(_ data: Data?) -> [OutputChange] {
        guard let data else { return [] }
        let decoder = JSONDecoder()
        if let list = try? decoder.decode([OutputChange].self, from: data) { return list }
        return (try? decoder.decode(OutputChange.self, from: data)).map { [$0] } ?? []
    }
}
