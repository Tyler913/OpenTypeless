import AppKit
import os
import TypelessCore

/// `OpenTypeless --mouse-probe [seconds]`: says what each mouse button pressed sends, as the app would record it, for a mouse
/// whose button can't be recorded. `--simulate` posts presses itself, through the system to the app's own monitor, and checks
/// what comes of them (CI runs it). Both need Accessibility for whatever runs them.
enum MouseProbe {
    static func listen(seconds: Double) -> Int32 {
        let monitor = HotkeyMonitor.shared
        LogitechMouse.shared.onStatus = { print("  Logitech: \($0)") }
        monitor.mouseRecorder = { code, flags in
            let button = Hotkey.mouse(code, modifiers: flags.intersection(Hotkey.comboModifiers).rawValue)
            print("  \(button.displayName) (\(source(of: code)))")
        }
        monitor.start()
        print("OpenTypeless mouse probe — macOS \(ProcessInfo.processInfo.operatingSystemVersionString)")
        if !monitor.isRunning { print("No Accessibility for this terminal: only Logitech's own reports are heard.") }
        // A mouse's software may make a button press a key instead.
        let keys = Tap([.keyDown]) { _, event in
            let code = event.getIntegerValueField(.keyboardEventKeycode)
            print("  a key: \(Hotkey.functionKeys[code] ?? "code \(code)")")
        }
        print("Press the mouse's buttons, one at a time, for \(Int(seconds)) s…")
        RunLoop.main.run(until: Date(timeIntervalSinceNow: seconds))
        keys?.stop()
        for blocked in LogitechMouse.shared.blocked { print("Not allowed by macOS: \(blocked)") }
        print("A button that printed nothing is kept by the mouse's own software: set it to “Do nothing” there, or to a key such as F13.")
        return 0
    }

    private static func source(of code: Int64) -> String {
        if let number = MouseButton.number(of: code) { return "button \(number)" }
        return MouseButton.logitechControl(of: code).map { "Logitech control 0x" + String($0, radix: 16) } ?? "?"
    }

    /// 0 when everything came out as it should, 1 when not, 2 when the system doesn't let it listen.
    static func simulate() -> Int32 {
        let monitor = HotkeyMonitor.shared
        var heard: [String] = []
        // What the app in front would get. Heard on a thread of its own: macOS turns off a tap whose thread is stuck, as the
        // main one is on purpose further down.
        let passed = OSAllocatedUnfairLock(initialState: [String]())
        let front = RunLoopThread(name: "OpenTypeless.MouseProbe.front")
        monitor.onPress = { _ in heard.append("press") }
        monitor.onRelease = { _ in heard.append("release") }
        monitor.onAskPress = { _ in heard.append("ask press") }
        monitor.onAskRelease = { _ in heard.append("ask release") }
        monitor.onAction = { heard.append($0.rawValue) }
        monitor.shortcuts = ShortcutMap([
            .dictate: Hotkey.mouse(MouseButton.back).chord,
            .ask: Hotkey.mouse(MouseButton.forward).chord,
            .pasteLastDictation: Hotkey.mouse(MouseButton.middle, modifiers: CGEventFlags.maskControl.rawValue).chord,
        ])
        monitor.start()
        guard monitor.isRunning, let inFront = Tap([.otherMouseDown, .otherMouseUp, .keyDown, .keyUp], on: front.runLoop, onEvent: { type, event in
            let isMouse = type == .otherMouseDown || type == .otherMouseUp
            let what = isMouse ? "button \(event.getIntegerValueField(.mouseEventButtonNumber) + 1)"
                : "key \(event.getIntegerValueField(.keyboardEventKeycode))"
            let line = what + (type == .otherMouseDown || type == .keyDown ? " down" : " up")
            passed.withLock { $0.append(line) }
        }) else {
            print("mouse simulation: not allowed to listen (Accessibility)")
            return 2
        }
        defer { inFront.stop() }

        var failures = 0
        func check(_ name: String, heard wantedHeard: [String], passed wantedPassed: [String] = [], _ steps: () -> Void) {
            heard = []
            passed.withLock { $0 = [] }
            steps()
            settle()
            let passed = passed.withLock { $0 }
            let good = heard == wantedHeard && passed == wantedPassed
            if !good { failures += 1 }
            print("\(good ? "ok  " : "FAIL") \(name): heard \(heard), the app in front got \(passed)")
        }
        check("the back button held", heard: ["press", "release"]) { button(4, true); button(4, false) }
        check("the forward button, Ask's", heard: ["ask press", "ask release"]) { button(5, true); button(5, false) }
        check("a button that's no shortcut", heard: [], passed: ["button 6 down", "button 6 up"]) { button(6, true); button(6, false) }
        check("⌃ and the middle button", heard: ["pasteLastDictation"]) {
            button(3, true, flags: .maskControl)
            button(3, false, flags: .maskControl)
        }
        check("the middle button alone", heard: [], passed: ["button 3 down", "button 3 up"]) { button(3, true); button(3, false) }

        // A button that the mouse's software makes press F13.
        monitor.shortcuts = ShortcutMap([.dictate: Hotkey(keyCode: 105, modifiers: 0, isModifierOnly: false, keyLabel: "F13").chord])
        check("F13 from the mouse's software", heard: ["press", "release"]) { key(105, true); key(105, false) }
        if !holdsWhileBusy(monitor) { failures += 1 }
        check("the back button, no shortcut any more", heard: [], passed: ["button 4 down", "button 4 up"]) { button(4, true); button(4, false) }
        print(failures == 0 ? "mouse simulation: all as it should be" : "mouse simulation: \(failures) wrong")
        return failures == 0 ? 0 : 1
    }

    /// F13 held for half a second, and F16 typed meanwhile, all while the main thread is stuck: F16 has to reach the app in
    /// front at once, and F13 has to have been held, not tapped, once the main thread hears of it.
    private static func holdsWhileBusy(_ monitor: HotkeyMonitor) -> Bool {
        final class Arrival: @unchecked Sendable { let lock = NSLock(); var at: TimeInterval? }
        let arrival = Arrival()
        let side = RunLoopThread(name: "OpenTypeless.MouseProbe")
        let typed = Tap([.keyDown], on: side.runLoop) { _, event in
            guard event.getIntegerValueField(.keyboardEventKeycode) == 106 else { return }
            arrival.lock.withLock { arrival.at = ProcessInfo.processInfo.systemUptime }
        }
        defer { typed?.stop() }
        let (onPress, onRelease) = (monitor.onPress, monitor.onRelease)
        defer { (monitor.onPress, monitor.onRelease) = (onPress, onRelease) }
        var pressed: TimeInterval?
        var released: TimeInterval?
        monitor.onPress = { pressed = $0 }
        monitor.onRelease = { released = $0 }

        let began = ProcessInfo.processInfo.systemUptime
        DispatchQueue.global(qos: .userInitiated).async {
            post(key: 105, true)
            Thread.sleep(forTimeInterval: 0.1)
            post(key: 106, true)
            post(key: 106, false)
            Thread.sleep(forTimeInterval: 0.4)
            post(key: 105, false)
        }
        Thread.sleep(forTimeInterval: 1.5)
        let woke = ProcessInfo.processInfo.systemUptime
        settle()
        let at = arrival.lock.withLock { arrival.at }
        let good = at.map { $0 < woke } == true && pressed.flatMap { press in released.map { !HotkeyPress.isTap(pressedAt: press, releasedAt: $0) } } == true
        func text(_ time: TimeInterval?) -> String { time.map { "\(Int((($0 - began) * 1000).rounded())) ms" } ?? "never" }
        print("\(good ? "ok  " : "FAIL") the main thread stuck for \(text(woke)): a key typed reached the app in front at \(text(at)), "
            + "F13 down at \(text(pressed)), up at \(text(released))")
        return good
    }

    private static func settle() { RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.3)) }

    private static func button(_ number: Int, _ down: Bool, flags: CGEventFlags = []) {
        let at = CGEvent(source: nil)?.location ?? .zero
        let event = CGEvent(mouseEventSource: nil, mouseType: down ? .otherMouseDown : .otherMouseUp, mouseCursorPosition: at,
                            mouseButton: CGMouseButton(rawValue: UInt32(number - 1)) ?? .center)
        event?.setIntegerValueField(.mouseEventButtonNumber, value: Int64(number - 1))
        event?.flags = flags
        event?.post(tap: .cghidEventTap)
        settle()
    }

    private static func key(_ code: CGKeyCode, _ down: Bool) {
        post(key: code, down)
        settle()
    }

    private static func post(key code: CGKeyCode, _ down: Bool) {
        let event = CGEvent(keyboardEventSource: nil, virtualKey: code, keyDown: down)
        event?.flags = []
        event?.post(tap: .cghidEventTap)
    }

    /// Listens after every other tap, so it only hears what those let through.
    private final class Tap {
        private let onEvent: (CGEventType, CGEvent) -> Void
        private var port: CFMachPort?

        init?(_ types: [CGEventType], on runLoop: CFRunLoop = CFRunLoopGetMain(), onEvent: @escaping (CGEventType, CGEvent) -> Void) {
            self.onEvent = onEvent
            let mask = types.reduce(CGEventMask(0)) { $0 | (1 << $1.rawValue) }
            port = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .tailAppendEventTap, options: .listenOnly,
                                     eventsOfInterest: mask, callback: { _, type, event, refcon in
                guard let refcon else { return Unmanaged.passUnretained(event) }
                let tap = Unmanaged<Tap>.fromOpaque(refcon).takeUnretainedValue()
                if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
                    // No event, whose key would read as 0.
                    if let port = tap.port { CGEvent.tapEnable(tap: port, enable: true) }
                } else {
                    tap.onEvent(type, event)
                }
                return Unmanaged.passUnretained(event)
            }, userInfo: Unmanaged.passUnretained(self).toOpaque())
            guard let port else { return nil }
            CFRunLoopAddSource(runLoop, CFMachPortCreateRunLoopSource(kCFAllocatorDefault, port, 0), .commonModes)
            CGEvent.tapEnable(tap: port, enable: true)
        }

        func stop() { if let port { CFMachPortInvalidate(port) } }
    }
}
