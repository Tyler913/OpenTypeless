import AppKit
import AVFoundation
import ApplicationServices
import Combine
import IOKit.hid
import TypelessCore

enum Permissions {
    /// Set by `--snapshot-ui --demo` so README screenshots show a set-up app.
    nonisolated(unsafe) static var assumeGranted = false

    static var microphoneGranted: Bool {
        assumeGranted || AVCaptureDevice.authorizationStatus(for: .audio) == .authorized
    }

    static var microphoneAsked: Bool {
        AVCaptureDevice.authorizationStatus(for: .audio) != .notDetermined
    }

    static func requestMicrophone(_ completion: @escaping (Bool) -> Void) {
        switch AVCaptureDevice.authorizationStatus(for: .audio) {
        case .authorized: completion(true)
        case .notDetermined:
            AVCaptureDevice.requestAccess(for: .audio) { granted in
                DispatchQueue.main.async { completion(granted) }
            }
        default: completion(false)
        }
    }

    /// Needed both for the global key listener and for posting ⌘V into other apps. Given for chosen apps only (27.3 and
    /// later), it isn't there yet: the listener hears nothing.
    static var accessibilityGranted: Bool { assumeGranted || inputAccess == .full }

    /// macOS 27.3 and later: the permission is under Privacy & Security → System & App Protection Override, and
    /// Accessibility there lists only screen readers and the like.
    static let usesProtectionOverride: Bool = {
        if #available(macOS 27.3, *) { return true }
        return false
    }()

    /// What macOS allows now; asking never prompts.
    static var inputAccess: InputAccess {
        let trusted = AXIsProcessTrusted()
        guard trusted, let question = everyAppQuestion else { return InputAccess(trusted: trusted, allApps: nil) }
        return InputAccess(trusted: true, allApps: AXIsProcessTrustedWithOptions(question))
    }

    /// The options that ask whether every app may be controlled, new in 27.3, where "trusted" is also the answer with only
    /// chosen apps. Looked up by name: an older SDK doesn't have them. nil before 27.3.
    private static let everyAppQuestion: CFDictionary? = {
        func constant(_ name: String) -> CFString? {
            let everywhere = UnsafeMutableRawPointer(bitPattern: -2) // RTLD_DEFAULT
            return dlsym(everywhere, name)?.assumingMemoryBound(to: CFString?.self).pointee
        }
        guard usesProtectionOverride, let key = constant("kAXTrustedCheckOptionTargetBundleIdentifier"),
              let everyApp = constant("kAXTrustedCheckTargetAllApplications") else { return nil }
        return [key: everyApp] as CFDictionary
    }()

    /// Where the keys this app presses go in. With chosen apps only (27.3 and later), macOS drops keys posted at the
    /// hardware's level and delivers those posted to the session, to the chosen apps (github.com/cjpais/Handy/pull/2747).
    static var postLocation: CGEventTapLocation {
        guard usesProtectionOverride else { return .cghidEventTap }
        return inputAccess == .full && CGPreflightPostEventAccess() ? .cghidEventTap : .cgSessionEventTap
    }

    /// The permissions as diagnostics show them; from 27.3 on also whether keys may be posted and listened to, which is
    /// what a report of a dead shortcut turns on there.
    static var summary: [Diagnostics.Permission] {
        func state(_ granted: Bool) -> String { granted ? "granted" : "not granted" }
        var list = [Diagnostics.Permission(name: "microphone", state: state(microphoneGranted)),
                    Diagnostics.Permission(name: "accessibility", state: state(accessibilityGranted))]
        if usesProtectionOverride, !assumeGranted {
            if inputAccess == .chosenApps { list[1].state = "chosen apps only" }
            list.append(Diagnostics.Permission(name: "post events", state: state(CGPreflightPostEventAccess())))
            list.append(Diagnostics.Permission(name: "listen to events", state: state(CGPreflightListenEventAccess())))
        }
        return list
    }

    /// Asks macOS for it, where nothing is given yet. From 27.3 on no dialog comes of it: it puts the app under Recently
    /// Requested in the list's + menu, for which posting events is asked for too.
    static func promptAccessibility() {
        guard inputAccess == .none else { return }
        let options = [kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary
        _ = AXIsProcessTrustedWithOptions(options)
        if usesProtectionOverride { _ = CGRequestPostEventAccess() }
    }

    /// Why it's needed, and from 27.3 on, where the switch isn't called Accessibility any more, what to choose there, in the
    /// system's own words: behind the "?" in Settings, and in one line in the first-run guide.
    static var accessibilityHelp: String {
        usesProtectionOverride
            ? L("用来监听快捷键，并把文字粘贴到光标处。在「系统与App保护覆盖」里用 + 添加 OpenTypeless，然后选「覆盖系统保护」；只「选取App」的话，macOS 不让监听快捷键。",
                "To listen for the shortcut and paste text at the cursor. In System & App Protection Override, add OpenTypeless with + and choose Override System Protections: with Choose Apps, macOS doesn’t let the shortcut be heard.")
            : L("用来监听快捷键，并把文字粘贴到光标处", "To listen for the shortcut and paste text at the cursor")
    }

    static var accessibilitySetup: String {
        usesProtectionOverride
            ? L("在「系统与App保护覆盖」里添加 OpenTypeless，然后选「覆盖系统保护」",
                "In System & App Protection Override, add OpenTypeless and choose Override System Protections")
            : accessibilityHelp
    }

    /// From 27.3 on the same link opens System & App Protection Override.
    static func openAccessibilitySettings() {
        open("x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")
    }

    static func openMicrophoneSettings() {
        open("x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone")
    }

    /// For a Logitech mouse's own buttons (see `LogitechMouse`): through a receiver, and over Bluetooth. Asking for the
    /// first puts the app in the list.
    static func openInputMonitoringSettings() {
        IOHIDRequestAccess(kIOHIDRequestTypeListenEvent)
        open("x-apple.systempreferences:com.apple.preference.security?Privacy_ListenEvent")
    }

    static func openBluetoothSettings() {
        open("x-apple.systempreferences:com.apple.preference.security?Privacy_Bluetooth")
    }

    static func openKeyboardSettings() {
        open("x-apple.systempreferences:com.apple.Keyboard-Settings.extension")
    }

    private static func open(_ string: String) {
        if let url = URL(string: string) { NSWorkspace.shared.open(url) }
    }
}

/// Whether the microphone and Accessibility are allowed, for the popover's "Setup needed" pill and banners and the General
/// page. macOS says nothing when the user grants either in System Settings, so it's checked again whenever the app
/// comes to the front, and every 1.5 s while something showing it is open (the settings window or the popover).
@MainActor
final class PermissionsMonitor: ObservableObject {
    static let shared = PermissionsMonitor()

    /// What is showing the permissions, so polling stops once all of them have closed.
    enum Viewer: Hashable { case settingsWindow, popover }

    @Published private(set) var microphoneGranted = Permissions.microphoneGranted
    @Published private(set) var accessibilityGranted = Permissions.accessibilityGranted
    private var viewers: Set<Viewer> = []
    private var timer: Timer?

    private init() {
        NotificationCenter.default.addObserver(forName: NSApplication.didBecomeActiveNotification, object: nil, queue: .main) { _ in
            MainActor.assumeIsolated { PermissionsMonitor.shared.refresh() }
        }
    }

    /// Reads both permissions now; views only redraw when one has changed.
    func refresh() {
        let microphone = Permissions.microphoneGranted
        if microphone != microphoneGranted { microphoneGranted = microphone }
        let accessibility = Permissions.accessibilityGranted
        if accessibility != accessibilityGranted { accessibilityGranted = accessibility }
        logProtectionOverride()
    }

    private var logged = ""

    /// 27.3 and later: what the list allows, in app.log at launch and when it changes (see `Permissions.summary`).
    func logProtectionOverride() {
        guard Permissions.usesProtectionOverride, !Permissions.assumeGranted else { return }
        let line = Permissions.summary.dropFirst().map { $0.name + " " + $0.state }.joined(separator: ", ")
        guard line != logged else { return }
        logged = line
        AppLog.info("permissions", line)
    }

    func setWatching(_ watching: Bool, by viewer: Viewer) {
        if watching { viewers.insert(viewer) } else { viewers.remove(viewer) }
        if viewers.isEmpty {
            timer?.invalidate()
            timer = nil
        } else if timer == nil {
            refresh()
            let timer = Timer(timeInterval: 1.5, repeats: true) { _ in
                MainActor.assumeIsolated { PermissionsMonitor.shared.refresh() }
            }
            RunLoop.main.add(timer, forMode: .common)
            self.timer = timer
        } else {
            refresh()
        }
    }
}
