import AppKit
import ApplicationServices
import TypelessCore

/// Which website the browser in front is on (WO-209), for its settings: asked as a recording starts, only when
/// `WebSite.asks` says so, and once more before Return is pressed because of a website's settings. Read through the Accessibility access the app has already, with no permission of its own and no
/// Apple events: the address of the window's document, or of the page around the focused element. Every call goes into the
/// browser and waits for its answer, so none is made on the main thread, and all of them together get `WebSite.deadline`;
/// nothing waits for them. The address is brought down to its host where it's read, and nothing here logs either.
enum SiteReader {
    private static let queue = DispatchQueue(label: "OpenTypeless.SiteReader", qos: .userInitiated)
    /// A read is still out: a browser that hangs never piles them up.
    @MainActor private static var isReading = false

    /// Reads the host of the page in front in the browser `pid`, and hands it to `take` on the main thread: nil when it can't
    /// be told in time. `take` isn't called at all where nothing can be read (no Accessibility access, an earlier read out).
    @MainActor
    static func read(pid: pid_t, _ take: @escaping @MainActor @Sendable (String?) -> Void) {
        guard AXIsProcessTrusted(), !isReading else { return }
        isReading = true
        start(pid: pid, deadline: ProcessInfo.processInfo.systemUptime + WebSite.deadline) { host in
            isReading = false
            take(host)
        }
    }

    /// The same, waited for: nil too where nothing can be read.
    @MainActor
    static func host(pid: pid_t) async -> String? {
        guard AXIsProcessTrusted(), !isReading else { return nil }
        isReading = true
        return await withCheckedContinuation { (continuation: CheckedContinuation<String?, Never>) in
            start(pid: pid, deadline: ProcessInfo.processInfo.systemUptime + WebSite.deadline) { host in
                isReading = false
                continuation.resume(returning: host)
            }
        }
    }

    private static func start(pid: pid_t, deadline: TimeInterval, _ done: @escaping @MainActor @Sendable (String?) -> Void) {
        queue.async {
            let host = WebSite.host(of: address(pid: pid, deadline: deadline))
            DispatchQueue.main.async {
                MainActor.assumeIsolated { done(host) }
            }
        }
    }

    // MARK: Accessibility (on `queue`)

    /// Whether there's time for one more call to `element`, which gets what's left of it (0.2 s at most).
    private static func allows(_ element: AXUIElement, until deadline: TimeInterval) -> Bool {
        let left = deadline - ProcessInfo.processInfo.systemUptime
        guard left > 0.01 else { return false }
        AXUIElementSetMessagingTimeout(element, Float(min(0.2, left)))
        return true
    }

    /// The address of the page in front. Nothing of the page itself is read.
    private static func address(pid: pid_t, deadline: TimeInterval) -> String? {
        let app = AXUIElementCreateApplication(pid)
        if let window = element(app, kAXFocusedWindowAttribute, deadline),
           let document = text(window, "AXDocument", deadline), !document.isEmpty {
            return document
        }
        // The outermost page around the focused element: a frame inside it has an address of its own.
        var current = element(app, kAXFocusedUIElementAttribute, deadline)
        var page: String?
        for _ in 0..<100 {
            guard let level = current else { break }
            if text(level, kAXRoleAttribute, deadline) == "AXWebArea", let address = text(level, "AXURL", deadline), !address.isEmpty {
                page = address
            }
            current = element(level, kAXParentAttribute, deadline)
        }
        return page
    }

    private static func value(_ element: AXUIElement, _ attribute: String, _ deadline: TimeInterval) -> CFTypeRef? {
        guard allows(element, until: deadline) else { return nil }
        var value: CFTypeRef?
        guard AXUIElementCopyAttributeValue(element, attribute as CFString, &value) == .success else { return nil }
        return value
    }

    private static func element(_ element: AXUIElement, _ attribute: String, _ deadline: TimeInterval) -> AXUIElement? {
        guard let found = value(element, attribute, deadline), CFGetTypeID(found) == AXUIElementGetTypeID() else { return nil }
        return (found as! AXUIElement)
    }

    /// A text attribute, or an address given as a URL.
    private static func text(_ element: AXUIElement, _ attribute: String, _ deadline: TimeInterval) -> String? {
        let found = value(element, attribute, deadline)
        return found as? String ?? (found as? URL)?.absoluteString
    }
}
