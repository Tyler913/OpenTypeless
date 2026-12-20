import Foundation

/// Where History keeps a deleted dictation's folder (its record and its recording) while the delete can still be
/// undone (WO-69). Delete moves the folder in here; Undo moves it back; the files go for good only when the Undo
/// expires, when the app quits, or, after a crash, when it next starts (`empty`). The same on Windows.
public struct HistoryTrash: Sendable {
    /// The trash folder itself, beside (not inside) the folder of dictations, so loading History never reads it.
    public let folder: URL

    public init(folder: URL) {
        self.folder = folder
    }

    /// Where an item moved here under `name` is.
    public func location(of name: String) -> URL {
        folder.appendingPathComponent(name, isDirectory: true)
    }

    /// Whether an item called `name` is in the trash.
    public func contains(_ name: String) -> Bool {
        FileManager.default.fileExists(atPath: location(of: name).path)
    }

    /// Moves `item` (a dictation's folder) in under its own name, replacing what an earlier delete of the same name left.
    /// False when there was nothing to move or it couldn't be moved; the item is then where it was.
    @discardableResult
    public func put(_ item: URL) -> Bool {
        let files = FileManager.default
        guard files.fileExists(atPath: item.path) else { return false }
        do {
            try files.createDirectory(at: folder, withIntermediateDirectories: true)
            let target = location(of: item.lastPathComponent)
            if files.fileExists(atPath: target.path) { try files.removeItem(at: target) }
            try files.moveItem(at: item, to: target)
            return true
        } catch {
            return false
        }
    }

    /// Moves the item called `name` back to `destination`. Should something have made `destination` again meanwhile,
    /// what it lacks is moved into it and what it has kept. False when the item is no longer here or couldn't be moved.
    @discardableResult
    public func restore(_ name: String, to destination: URL) -> Bool {
        let files = FileManager.default
        let source = location(of: name)
        guard files.fileExists(atPath: source.path) else { return false }
        do {
            try files.createDirectory(at: destination.deletingLastPathComponent(), withIntermediateDirectories: true)
            if !files.fileExists(atPath: destination.path) {
                try files.moveItem(at: source, to: destination)
                return true
            }
            for child in try files.contentsOfDirectory(atPath: source.path) {
                let target = destination.appendingPathComponent(child)
                if !files.fileExists(atPath: target.path) {
                    try files.moveItem(at: source.appendingPathComponent(child), to: target)
                }
            }
            try? files.removeItem(at: source)
            return true
        } catch {
            return false
        }
    }

    /// Deletes the item called `name` for good: its Undo has expired.
    public func purge(_ name: String) {
        try? FileManager.default.removeItem(at: location(of: name))
    }

    /// Deletes everything in the trash for good: at quit, and at launch for what a crash left.
    public func empty() {
        let files = FileManager.default
        for name in (try? files.contentsOfDirectory(atPath: folder.path)) ?? [] {
            try? files.removeItem(at: folder.appendingPathComponent(name))
        }
    }
}
