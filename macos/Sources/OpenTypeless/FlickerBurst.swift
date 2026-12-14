import AppKit
import SwiftUI

/// `OpenTypeless --snapshot-ui <dir> --flicker` (WO-36, CI's macOS Apple silicon run): opens the settings window from
/// the menu-bar panel the way a click on the panel's Settings does, and records the sidebar while it comes on screen.
///
/// The app stays an accessory app, made inactive first (as when someone works in another app and clicks the icon in
/// the menu bar); the real panel opens under a real status item, and its Settings closure is called, the one the
/// panel's Settings row calls (`SettingsWindowController.showFromPopover`, as the app delegate's). From a quarter second
/// before that until 1.5 s after it, a background thread captures the window server's picture of the sidebar about
/// every 16 ms, and the main thread, between events, notes the window's state each time it changes (the app active, the
/// window visible and key, the first responder, the sidebar table's highlight style and style, how many times the
/// highlight was put back). It does this twice: the window made, then the same window closed and opened again.
///
/// It writes `flicker/` in the scenario's folder: `open<N>-<index>.png` (the sidebar, 220 px wide), `frames.csv`,
/// `states.csv`, `open<N>-window.png` (the whole window at the end) and `burst.log`. scripts/ci/flicker_report.py
/// measures the frames and reports. Nothing here fails the run: what can't be done is written in `burst.log`.
@MainActor
enum FlickerBurst {
    /// How many times the window is opened: made, then closed and opened again.
    static let opens = 2
    /// Captured before the click, to see the sidebar (when there is a window) as it was.
    static let lead: TimeInterval = 0.25
    /// Captured after the click.
    static let length: TimeInterval = 1.5
    /// About one display frame between captures (each takes a few ms on the capture thread).
    static let interval: TimeInterval = 1.0 / 60
    /// The frames' width in pixels: the sidebar's 220 pt at one pixel each.
    static let frameWidth = 220

    private static let windowImage: BurstRecorder.WindowImageFn? = {
        guard let handle = dlopen(nil, RTLD_NOW), let symbol = dlsym(handle, "CGWindowListCreateImage") else { return nil }
        return unsafeBitCast(symbol, to: BurstRecorder.WindowImageFn.self)
    }()

    static func run(dir: URL, controller: SessionController) {
        let out = dir.appendingPathComponent("flicker", isDirectory: true)
        let session = BurstSession(out: out, controller: controller)
        do {
            try FileManager.default.createDirectory(at: out, withIntermediateDirectories: true)
            try session.record(capture: windowImage)
        } catch {
            session.note("stopped: \(error.localizedDescription)")
        }
        session.finish()
    }

    /// The sidebar's rectangle in the window server's coordinates (from the top left of the main display), as
    /// `CGWindowListCreateImage` takes it: the split view's sidebar pane, from the top of the window to its bottom.
    static func sidebarRect(of window: NSWindow) -> CGRect? {
        let pane = (window.contentViewController as? NSSplitViewController)?.splitViewItems.first?.viewController.view
        let inWindow = pane.map { $0.convert($0.bounds, to: nil) }
            ?? NSRect(x: 0, y: 0, width: 240, height: window.frame.height)
        let onScreen = window.convertToScreen(inWindow)
        guard let top = NSScreen.screens.first?.frame.maxY, onScreen.width > 0, onScreen.height > 0 else { return nil }
        return CGRect(x: onScreen.minX, y: top - onScreen.maxY, width: onScreen.width, height: onScreen.height)
    }

    static func writePNG(_ image: CGImage, to url: URL) throws {
        let rep = NSBitmapImageRep(cgImage: image)
        guard let data = rep.representation(using: .png, properties: [:]) else {
            throw NSError(domain: "OpenTypeless.FlickerBurst", code: 1,
                          userInfo: [NSLocalizedDescriptionKey: "PNG encoding failed for \(url.lastPathComponent)"])
        }
        try data.write(to: url)
    }
}

/// One burst run: the windows, the rows of the CSV files and the notes.
@MainActor
private final class BurstSession {
    let out: URL
    let controller: SessionController
    let settingsWindow: SettingsWindowController
    private var notes: [String] = []
    private var frameRows = ["open,index,t_ms,file,width,height"]
    private var stateRows = ["open,t_ms,active,visible,key,first_responder,highlight,table_style,resets,panel"]
    private var lastState = ""

    init(out: URL, controller: SessionController) {
        self.out = out
        self.controller = controller
        settingsWindow = SettingsWindowController(controller: controller)
    }

    func note(_ line: String) {
        notes.append(line)
        print("flicker: \(line)")
    }

    func record(capture: BurstRecorder.WindowImageFn?) throws {
        note("mode: " + (SettingsOpenTrace.legacy ? "legacy (2.14.1's probe and order)" : "WO-36"))
        note("macOS " + ProcessInfo.processInfo.operatingSystemVersionString)
        if capture == nil { note("CGWindowListCreateImage isn't available: states only, no frames") }
        // An accessory app, as the app is (main.swift); finished launching, so the status item and windows work.
        NSApp.finishLaunching()
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        item.button?.image = Logo.menuBarImage(recording: false)
        defer { NSStatusBar.system.removeStatusItem(item) }
        var popover: StatusPopover?
        let windows = self.settingsWindow
        let panel = MenuPopoverView(controller: controller, openSettings: { page in
            guard let popover else { return }
            windows.showFromPopover(page, closing: popover)
        }, close: { popover?.close() })
        let statusPopover = StatusPopover(rootView: panel)
        popover = statusPopover
        pump(until: now + 0.5, open: 0, panel: statusPopover, recorder: nil)

        for open in 1...FlickerBurst.opens {
            // Someone working in another app: this one isn't active when they click its icon.
            NSApp.deactivate()
            pump(until: now + 0.6, open: open, panel: statusPopover, recorder: nil)
            if let button = item.button, button.window != nil {
                statusPopover.show(from: button)
            } else {
                note("open \(open): no status item button, so no panel; its Settings closure is called all the same")
            }
            pump(until: now + 0.8, open: open, panel: statusPopover, recorder: nil)
            note("open \(open): before the click: app active \(NSApp.isActive), panel shown \(statusPopover.isShown), "
                 + "panel key \(statusPopover.window?.isKeyWindow == true), "
                 + "window \(settingsWindow.currentWindow == nil ? "not made yet" : "made")")
            let click = now + FlickerBurst.lead
            let recorder = capture.map {
                BurstRecorder(capture: $0, origin: click, interval: FlickerBurst.interval, width: FlickerBurst.frameWidth)
            }
            recorder?.start()
            lastState = ""
            pump(until: click, open: open, panel: statusPopover, recorder: recorder)
            // What the panel's Settings row does.
            panel.openSettings(nil)
            pump(until: click + FlickerBurst.length, open: open, panel: statusPopover, recorder: recorder)
            let (frames, failures) = recorder?.stop() ?? ([], 0)
            note("open \(open): \(frames.count) frames, \(failures) captures failed, "
                 + "highlight put back \(SettingsOpenTrace.highlightResets) times so far")
            for (index, frame) in frames.enumerated() {
                let name = String(format: "open%d-%03d.png", open, index)
                try FlickerBurst.writePNG(frame.image, to: out.appendingPathComponent(name))
                frameRows.append("\(open),\(index),\(Self.milliseconds(frame.time)),\(name),\(frame.image.width),\(frame.image.height)")
            }
            if let capture, let window = settingsWindow.currentWindow, window.isVisible,
               let image = capture(.null, 1 << 3, UInt32(window.windowNumber), 1 << 0)?.takeRetainedValue() {
                try FlickerBurst.writePNG(image, to: out.appendingPathComponent("open\(open)-window.png"))
            }
            // Closed for the next open, which reuses the window.
            settingsWindow.currentWindow?.performClose(nil)
            pump(until: now + 0.5, open: open, panel: statusPopover, recorder: nil)
        }
    }

    func finish() {
        let files = [("frames.csv", frameRows), ("states.csv", stateRows), ("burst.log", notes)]
        for (name, lines) in files {
            try? (lines.joined(separator: "\n") + "\n").write(to: out.appendingPathComponent(name), atomically: true,
                                                              encoding: .utf8)
        }
    }

    private var now: TimeInterval { ProcessInfo.processInfo.systemUptime }

    private static func milliseconds(_ seconds: TimeInterval) -> Int { Int((seconds * 1000).rounded()) }

    /// Runs the event loop until `end`, in slices of a few ms, as `app.run()` does, noting the state after each slice
    /// and pointing the recorder at the sidebar once the window is on screen.
    private func pump(until end: TimeInterval, open: Int, panel: StatusPopover, recorder: BurstRecorder?) {
        repeat {
            let slice = min(end, now + 0.004) - now
            if let event = NSApp.nextEvent(matching: .any, until: Date(timeIntervalSinceNow: max(0, slice)),
                                           inMode: .default, dequeue: true) {
                NSApp.sendEvent(event)
            }
            sample(open: open, panel: panel, origin: recorder?.origin)
            if let recorder, !recorder.isAimed, let window = settingsWindow.currentWindow, window.isVisible,
               let rect = FlickerBurst.sidebarRect(of: window) {
                recorder.aim(window: UInt32(window.windowNumber), rect: rect)
                note(String(format: "open %d: capturing the sidebar at x %.0f, y %.0f, %.0f × %.0f pt from %d ms",
                            open, rect.minX, rect.minY, rect.width, rect.height,
                            Self.milliseconds(now - recorder.origin)))
            }
        } while now < end
    }

    /// One row of states.csv when anything in it changed since the last.
    private func sample(open: Int, panel: StatusPopover, origin: TimeInterval?) {
        guard let origin else { return }
        let window = settingsWindow.currentWindow
        let table = SettingsOpenTrace.sidebarTable
        let responder = window?.firstResponder.map { String(describing: type(of: $0)) } ?? ""
        let fields = [
            NSApp.isActive ? "1" : "0",
            window?.isVisible == true ? "1" : "0",
            window?.isKeyWindow == true ? "1" : "0",
            responder.replacingOccurrences(of: ",", with: ";"),
            table.map { String($0.selectionHighlightStyle.rawValue) } ?? "",
            table.map { String($0.style.rawValue) } ?? "",
            String(SettingsOpenTrace.highlightResets),
            panel.isShown ? "1" : "0",
        ].joined(separator: ",")
        guard fields != lastState else { return }
        lastState = fields
        stateRows.append("\(open),\(Self.milliseconds(now - origin)),\(fields)")
    }
}

/// Captures a window's region on a thread of its own, about every `interval`, so the main thread draws as it would
/// without it: each capture is the window server's picture of the region at that moment, scaled to `width` pixels.
final class BurstRecorder: @unchecked Sendable {
    typealias WindowImageFn = @convention(c) (CGRect, UInt32, UInt32, UInt32) -> Unmanaged<CGImage>?

    struct Frame {
        /// Seconds from `origin` (the click) to the start of the capture.
        let time: TimeInterval
        let image: CGImage
    }

    let origin: TimeInterval
    private let capture: WindowImageFn
    private let interval: TimeInterval
    private let width: Int
    private let lock = NSLock()
    private let done = DispatchSemaphore(value: 0)
    private var target: (window: UInt32, rect: CGRect)?
    private var frames: [Frame] = []
    private var failures = 0
    private var running = false

    init(capture: WindowImageFn, origin: TimeInterval, interval: TimeInterval, width: Int) {
        self.capture = capture
        self.origin = origin
        self.interval = interval
        self.width = width
    }

    var isAimed: Bool {
        lock.lock()
        defer { lock.unlock() }
        return target != nil
    }

    func aim(window: UInt32, rect: CGRect) {
        lock.lock()
        target = (window, rect)
        lock.unlock()
    }

    func start() {
        lock.lock()
        running = true
        lock.unlock()
        let thread = Thread { [self] in loop() }
        thread.qualityOfService = .userInteractive
        thread.start()
    }

    /// Ends the captures and returns them, with how many failed.
    func stop() -> ([Frame], Int) {
        lock.lock()
        running = false
        lock.unlock()
        _ = done.wait(timeout: .now() + 1)
        lock.lock()
        defer { lock.unlock() }
        return (frames, failures)
    }

    private func loop() {
        while true {
            lock.lock()
            let going = self.running
            let aimedAt = self.target
            lock.unlock()
            guard going else { break }
            let began = ProcessInfo.processInfo.systemUptime
            if let aimedAt {
                // kCGWindowListOptionIncludingWindow = 1 << 3, kCGWindowImageBoundsIgnoreFraming = 1 << 0
                let image = capture(aimedAt.rect, 1 << 3, aimedAt.window, 1 << 0)?.takeRetainedValue()
                let scaled = image.flatMap { Self.scaled($0, width: width) }
                lock.lock()
                if let scaled {
                    frames.append(Frame(time: began - origin, image: scaled))
                } else {
                    failures += 1
                }
                lock.unlock()
            }
            let rest = interval - (ProcessInfo.processInfo.systemUptime - began)
            if rest > 0 { Thread.sleep(forTimeInterval: rest) }
        }
        done.signal()
    }

    private static func scaled(_ image: CGImage, width: Int) -> CGImage? {
        guard image.width > 0, image.height > 0 else { return nil }
        let height = max(1, Int((Double(image.height) * Double(width) / Double(image.width)).rounded()))
        guard let space = CGColorSpace(name: CGColorSpace.sRGB),
              let context = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0,
                                      space: space, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else {
            return nil
        }
        context.interpolationQuality = .medium
        context.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
        return context.makeImage()
    }
}
