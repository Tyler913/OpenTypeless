import Foundation

/// The little of a macOS crash report (`OpenTypeless-….ips`) that the copied diagnostics carry: what stopped the app, and
/// the top of the stack of the thread that did. The format isn't documented and changes, so everything in it is optional:
/// what isn't where it's expected is left out, and a file that gives nothing gives nil.
///
/// Left out on purpose: the application's own messages (`asi`), which can quote anything, paths, who ended the process, and
/// the name of a module that's neither this app's nor the system's, which would be another app's.
public enum CrashReport {
    /// A report is 100 KB or so; one over this isn't read.
    public static let maxBytes = 4_000_000
    public static let maxFrames = 10

    /// `process` is this app's name: a report of another's is none.
    public static func parse(_ data: Data, process: String) -> Diagnostics.Crash? {
        guard data.count <= maxBytes, let (header, body) = documents(data) else { return nil }
        if let name = body["procName"] as? String ?? header["app_name"] as? String, name != process { return nil }

        let bundle = body["bundleInfo"] as? [String: Any] ?? [:]
        var crash = Diagnostics.Crash()
        if let version = number(header["app_version"] ?? bundle["CFBundleShortVersionString"]) {
            crash.version = version + (number(header["build_version"] ?? bundle["CFBundleVersion"]).map { " (" + $0 + ")" } ?? "")
        }
        if let exception = body["exception"] as? [String: Any], let type = text(exception["type"]) {
            crash.exception = type + (text(exception["signal"]).map { " (" + $0 + ")" } ?? "")
                + (text(exception["subtype"]).map { ", " + $0 } ?? "")
        }
        if let termination = body["termination"] as? [String: Any], let namespace = text(termination["namespace"]) {
            crash.termination = namespace + ((termination["code"] as? NSNumber).map { " " + code($0.int64Value) } ?? "")
                + (text(termination["indicator"]).map { ", " + $0 } ?? "")
        }

        let images = body["usedImages"] as? [Any] ?? []
        let threads = body["threads"] as? [Any] ?? []
        let faulting = (body["faultingThread"] as? NSNumber)?.intValue
            ?? threads.firstIndex { ($0 as? [String: Any])?["triggered"] as? Bool == true }
        if let thrown = body["lastExceptionBacktrace"] as? [Any], !thrown.isEmpty {
            // An Objective-C exception nobody caught: the crashed thread only shows the abort that followed.
            crash.stack = "thrown at"
            crash.frames = frames(thrown, images: images, process: process)
        } else if let faulting, threads.indices.contains(faulting), let thread = threads[faulting] as? [String: Any] {
            let isMain = faulting == 0 || thread["queue"] as? String == "com.apple.main-thread"
            crash.stack = isMain ? "main thread" : "thread " + String(faulting)
            crash.frames = frames(thread["frames"] as? [Any] ?? [], images: images, process: process)
        }
        return crash.exception == nil && crash.termination == nil && crash.frames.isEmpty ? nil : crash
    }

    /// The file is two JSON documents: a header on the first line, and the report after it. One without the header is read
    /// as the report alone.
    private static func documents(_ data: Data) -> (header: [String: Any], body: [String: Any])? {
        func object(_ data: Data) -> [String: Any]? { (try? JSONSerialization.jsonObject(with: data)) as? [String: Any] }
        if let end = data.firstIndex(of: UInt8(ascii: "\n")), let body = object(Data(data[data.index(after: end)...])) {
            return (object(Data(data[..<end])) ?? [:], body)
        }
        return object(data).map { ([:], $0) }
    }

    /// `OpenTypeless +0x1a2b4 closure #1 in SessionController.finish() + 120`: the offset finds the line in a build's
    /// symbols, when the report itself has no name for it.
    private static func frames(_ list: [Any], images: [Any], process: String) -> [String] {
        list.prefix(maxFrames).map { item in
            guard let frame = item as? [String: Any] else { return "?" }
            var image: [String: Any]?
            if let index = (frame["imageIndex"] as? NSNumber)?.intValue, images.indices.contains(index) {
                image = images[index] as? [String: Any]
            }
            let (module, isKnown) = module(image, process: process)
            var line = module
            if let offset = (frame["imageOffset"] as? NSNumber)?.int64Value, offset >= 0 { line += " +" + hex(offset) }
            // One that would be taken for a key and masked says nothing anyway.
            if isKnown, let symbol = text(frame["symbol"]), Diagnostics.redact(symbol) == symbol {
                line += " " + symbol
                if let location = (frame["symbolLocation"] as? NSNumber)?.int64Value, location > 0 { line += " + " + String(location) }
            }
            return line
        }
    }

    private static func module(_ image: [String: Any]?, process: String) -> (name: String, isKnown: Bool) {
        guard let image, let name = text(image["name"]) else { return ("?", false) }
        let path = image["path"] as? String ?? ""
        let isKnown = name == process || path.contains("/" + process + ".app/") || path.hasPrefix("/System/") || path.hasPrefix("/usr/lib/")
        return isKnown ? (name, true) : ("another module", false)
    }

    /// One line, and not a long one.
    private static func text(_ value: Any?) -> String? {
        guard let value = value as? String else { return nil }
        let line = value.split(whereSeparator: \.isNewline).joined(separator: " ").trimmingCharacters(in: .whitespaces)
        return line.isEmpty ? nil : line.count > 160 ? line.prefix(160) + "…" : line
    }

    /// A version or a build number.
    private static func number(_ value: Any?) -> String? {
        text(value).flatMap { $0.count <= 40 && $0.allSatisfy { $0.isASCII && ($0.isLetter || $0.isNumber || ".-+".contains($0)) } ? $0 : nil }
    }

    /// A signal's number as it is; the longer codes are known by their hexadecimal (0x8badf00d).
    private static func code(_ value: Int64) -> String { (0...255).contains(value) ? String(value) : hex(value) }

    private static func hex(_ value: Int64) -> String { "0x" + String(UInt64(bitPattern: value), radix: 16) }
}
