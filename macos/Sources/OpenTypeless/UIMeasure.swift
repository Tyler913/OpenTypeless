import AppKit
import TypelessCore

/// `OpenTypeless --measure-ui <file.json>` times what the settings window's budgets are about (WO-208), in the real window
/// with its real layout: opening it, opening Words and History, a keystroke in Words' find field and another mode chosen in Modes (WO-216), each `runs` times
/// after one to warm up. The settings and the history are what the run is given (OPENTYPELESS_SUPPORT_DIR, and settings as
/// arguments): `scripts/ci/run_measurements.py` puts 1,000 words and 5,000 dictations there and judges the numbers. As
/// Windows' `UIMeasure`.
@MainActor
enum UIMeasure {
    private static let runs = 10
    /// Between two measurements, for what the last one left to do (a search index, a fade) to be over.
    private static let settle: TimeInterval = 0.15
    /// Letters typed in the find field, one a time; some find most of the words, some few.
    private static let letters = Array("aeksotmzilr")

    private struct Failure: LocalizedError {
        let errorDescription: String?
        init(_ what: String) { errorDescription = what }
    }

    static func run(file: String) -> Int32 {
        do {
            try measure(to: URL(fileURLWithPath: file))
            return 0
        } catch {
            fputs("measuring the UI failed: \(error.localizedDescription)\n", stderr)
            return 1
        }
    }

    private static func measure(to file: URL) throws {
        UISnapshots.prepareLiveApp()
        becomeActive()
        let windows = SettingsWindowController(controller: SessionController())
        guard UISnapshots.pumpEvents(for: 30, until: { HistoryStore.shared.isLoaded }) else {
            throw Failure("the history wasn't read within 30 s")
        }
        // The memory the app holds (MB, Activity Monitor's count): with no window yet, the 5,000 dictations read.
        UISnapshots.pumpEvents(for: 1)
        let idle = MemoryUse.megabytes ?? 0
        // Taken here, before any window, as Windows takes it: it was taken after the first opening, so "0 idle" read the
        // window's memory too (68 MB against memory.idle's 40).
        let beforeWindow = MemoryUse.snapshot
        var inactive = 0
        /// Opens the window on Home, as the menu-bar panel's Settings does once the app is active.
        func open() throws -> Double {
            if !NSApp.isActive { UISnapshots.requestActivation() }
            // Without the activation the window waits for it (`SettingsWindowController.activationWait`): told with the numbers.
            if !NSApp.isActive { inactive += 1 }
            return try time(windows) { windows.show(page: .home, landsOnIssue: false) }
        }

        // The first opening makes the window and is what warms the rest up; it's told too, without a budget.
        let first = try autoreleasepool { try open() }
        // What each page adds, the first time it's seen (the first run), and what the release leaves.
        var steps: [String: [String: Double]] = ["0 idle": beforeWindow, "1 home": MemoryUse.snapshot]
        var settings: [Double] = [], words: [Double] = [], keystroke: [Double] = [], history: [Double] = []
        var modes: [Double] = []
        for run in 0...runs { try autoreleasepool {
            windows.currentWindow?.close()
            UISnapshots.pumpEvents(for: settle)
            settings.append(try open())

            words.append(try time(windows) { windows.navigation.page = .words })
            if run == 0 { steps["2 words"] = MemoryUse.snapshot }
            // From an empty field each time, the focus in it.
            let field = try findField(in: windows)
            try enter("", in: field)
            UISnapshots.pumpEvents(for: settle)
            let letter = String(letters[run % letters.count])
            var typed: Error?
            keystroke.append(try time(windows) {
                do { try enter(letter, in: field) } catch { typed = error }
            })
            if let typed { throw typed }

            // From Dictate's pane to Ask's, as a click in the list or a link chooses it.
            _ = try time(windows) { windows.navigation.land(on: HomeMode.anchor(.dictate)) }
            modes.append(try time(windows) { windows.navigation.land(on: HomeMode.anchor(.ask)) })
            if run == 0 { steps["3 modes"] = MemoryUse.snapshot }

            _ = try time(windows) { windows.navigation.page = .home }
            history.append(try time(windows) { windows.navigation.page = .history })
            if run == 0 { steps["4 history"] = MemoryUse.snapshot }
            _ = try time(windows) { windows.navigation.page = .home }
        } }

        // What a step leaves behind each time it's done: eight times over, malloc's live bytes before and after (MB). A
        // step that frees what it made leaves about nothing.
        var leaks: [String: Double] = [:]
        func leak(_ name: String, _ step: () throws -> Void) throws {
            UISnapshots.pumpEvents(for: 0.5)
            let before = MemoryUse.malloc.inUse
            for _ in 0..<8 { try autoreleasepool { try step() } }
            UISnapshots.pumpEvents(for: 1)
            leaks[name] = ((MemoryUse.malloc.inUse - before) * 10).rounded() / 10
        }
        try leak("home") {
            _ = try time(windows) { windows.navigation.page = .words }
            _ = try time(windows) { windows.navigation.page = .home }
        }
        try leak("words") {
            _ = try time(windows) { windows.navigation.page = .words }
            _ = try time(windows) { windows.navigation.page = .apps }
        }
        try leak("history") {
            _ = try time(windows) { windows.navigation.page = .history }
            _ = try time(windows) { windows.navigation.page = .apps }
        }
        try leak("modes") {
            _ = try time(windows) { windows.navigation.land(on: HomeMode.anchor(.dictate)) }
            _ = try time(windows) { windows.navigation.land(on: HomeMode.anchor(.ask)) }
            _ = try time(windows) { windows.navigation.page = .apps }
        }
        try leak("apps") {
            _ = try time(windows) { windows.navigation.page = .apps }
            _ = try time(windows) { windows.navigation.page = .words }
        }
        try leak("reopen") {
            windows.currentWindow?.close()
            UISnapshots.pumpEvents(for: settle)
            _ = try open()
        }
        _ = try time(windows) { windows.navigation.page = .home }
        UISnapshots.pumpEvents(for: 1)
        // History's state objects alive now, on Home: one page's worth would be none.
        let alive = LiveObjects.counts
        heap(next: file)

        // With the window open on Home after every page has been seen; closed and kept; then released, as 20 s after a
        // close does (`SettingsWindowController.releaseWindow`); and the opening that has to build it again.
        let shown = MemoryUse.megabytes ?? 0
        weak var made = windows.currentWindow
        autoreleasepool { () -> Void in windows.currentWindow?.close() }
        UISnapshots.pumpEvents(for: 1)
        let closed = MemoryUse.megabytes ?? 0
        autoreleasepool { windows.releaseWindow() }
        UISnapshots.pumpEvents(for: 2)
        let released = MemoryUse.megabytes ?? 0
        steps["5 released"] = MemoryUse.snapshot
        // What holds the memory the released window leaves over the idle app's: the regions by kind, in vmmap.txt.
        regions(next: file)
        // Whether the window itself was freed: if something still holds it, so is all it drew.
        let freed = made == nil
        let rebuilt = try autoreleasepool { try open() }
        autoreleasepool {
            windows.currentWindow?.close()
            windows.releaseWindow()
        }

        // The first of each warmed up what it runs through.
        let report: [String: Any] = [
            "memory": ["idle": idle, "open": shown, "closed": closed, "released": released],
            "reopen_after_release": rebuilt,
            "window_freed": freed,
            "memory_steps": steps,
            "memory_leaks": leaks,
            "alive_on_home": alive,
            "words": AppSettings.shared.vocabularyList.count,
            "history": HistoryStore.shared.records.count,
            "inactive": inactive,
            "first_open": first,
            "settings_open": Array(settings.dropFirst()),
            "words_open": Array(words.dropFirst()),
            "words_keystroke": Array(keystroke.dropFirst()),
            "history_open": Array(history.dropFirst()),
            "mode_switch": Array(modes.dropFirst()),
        ]
        try JSONSerialization.data(withJSONObject: report, options: [.sortedKeys]).write(to: file)
    }

    /// How many ms `action` takes until the window shows what it changed: every update it asked for made (the main thread has
    /// nothing left to do), laid out, drawn and handed to the window server. Then the rest is let finish.
    private static func time(_ windows: SettingsWindowController, _ action: () -> Void) throws -> Double {
        let start = uptime
        action()
        repeat {
            let idle = runUntilIdle()
            guard let window = windows.currentWindow, window.isVisible else { continue }
            let drawing = uptime
            window.layoutIfNeeded()
            window.displayIfNeeded()
            CATransaction.flush()
            let taken = (idle - start) + (uptime - drawing)
            UISnapshots.pumpEvents(for: settle)
            return taken * 1000
        } while uptime - start < 5
        let window = windows.currentWindow
        throw Failure("the settings window didn't come on screen within 5 s (app active: \(NSApp.isActive), window "
                      + (window == nil ? "not made" : "visible: \(window?.isVisible == true), key: \(window?.isKeyWindow == true)") + ")")
    }

    /// The largest kinds of object on the heap by their total size (`heap`), in heap.txt beside the report: what the
    /// visits left behind. Best effort; at most 40 s.
    private static func heap(next file: URL) {
        let pid = String(ProcessInfo.processInfo.processIdentifier)
        let folder = file.deletingLastPathComponent()
        _ = tool("/usr/bin/heap", ["--sortBySize", pid], to: folder.appendingPathComponent("heap.txt"))
        // What holds a History page's state left behind: the reference tree to one of them (`leaks --traceTree`).
        var roots = ""
        for name in ["HistorySearch", "HistoryListState"] {
            let listing = tool("/usr/bin/heap", ["-addresses=\(name)", pid], to: nil)
            // Its lines are "0x600003a1c000: OpenTypeless.(HistorySearch in $…) (48 bytes)"; the header has other addresses.
            let address = listing.split(separator: "\n").lazy.compactMap { line -> Substring? in
                guard line.contains(name), let range = line.range(of: "0x[0-9a-f]+(?=:)", options: .regularExpression) else { return nil }
                return line[range]
            }.first
            guard let address else { roots += "== \(name): none found\n\(listing.prefix(2000))\n"; continue }
            roots += "== \(name) \(address)\n" + tool("/usr/bin/leaks", ["--traceTree=\(address)", pid], to: nil) + "\n"
        }
        try? roots.write(to: folder.appendingPathComponent("roots.txt"), atomically: true, encoding: .utf8)
    }

    /// The memory's regions by kind (`vmmap --summary`: MALLOC, IOSurface, CoreAnimation, __DATA, CG image) and the
    /// footprint's own account of them (`footprint`, where the runner has it), in vmmap.txt beside the report. Best effort.
    private static func regions(next file: URL) {
        let pid = String(ProcessInfo.processInfo.processIdentifier)
        var text = "== at the released state: memory \(MemoryUse.megabytes ?? 0) MB\n\n== vmmap --summary\n"
        text += tool("/usr/bin/vmmap", ["--summary", pid], to: nil)
        text += "\n\n== footprint\n"
        text += FileManager.default.isExecutableFile(atPath: "/usr/bin/footprint")
            ? tool("/usr/bin/footprint", [pid], to: nil) : "/usr/bin/footprint isn't on this runner\n"
        try? text.write(to: file.deletingLastPathComponent().appendingPathComponent("vmmap.txt"), atomically: true, encoding: .utf8)
    }

    /// Runs a tool on this process, at most 40 s; its output, also written to `file` if given.
    private static func tool(_ path: String, _ arguments: [String], to file: URL?) -> String {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: path)
        process.arguments = arguments
        let pipe = Pipe()
        process.standardOutput = pipe
        process.standardError = pipe
        do { try process.run() } catch { return "\(path) didn't run: \(error.localizedDescription)" }
        DispatchQueue.global().asyncAfter(deadline: .now() + 40) { if process.isRunning { process.terminate() } }
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        if let file { try? data.write(to: file) }
        return String(decoding: data, as: UTF8.self)
    }

    private static var uptime: TimeInterval { ProcessInfo.processInfo.systemUptime }

    /// The app becomes the active one as the `--live` pictures' runs do: with a window of its own in front, not before it
    /// has any (WO-215: a bare process on CI's runner). It stays active once the window is gone.
    private static func becomeActive() {
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 320, height: 160), styleMask: [.titled], backing: .buffered,
                              defer: false)
        window.isReleasedWhenClosed = false
        window.center()
        if !NSApp.isActive { UISnapshots.requestActivation() }
        window.makeKeyAndOrderFront(nil)
        UISnapshots.pumpEvents(for: 3, until: { NSApp.isActive && window.isKeyWindow })
        window.orderOut(nil)
    }

    /// When the main thread last had nothing left to do.
    @MainActor private final class Idle {
        var at: TimeInterval?
    }

    /// Runs the app until it's about to wait: SwiftUI has made the updates asked for, and what they queued has run. Returns
    /// when that was. As `app.run()` does it, events and all.
    ///
    /// WO-215: it was a run of the bare run loop, stopped as it was about to wait. That's before a run loop takes its first
    /// block off the main queue, so with a new run each time none ever ran there, among them the one that brings the window
    /// on screen when the app isn't active (`SettingsWindowController.activationWait`): macOS gave no numbers at all.
    private static func runUntilIdle() -> TimeInterval {
        var last = uptime
        // Twice: what the queue held may have queued more, which runs only after the run loop has gone round once more.
        for _ in 0..<2 {
            let idle = Idle()
            // After everything on the queue now.
            DispatchQueue.main.async {
                let observer = CFRunLoopObserverCreateWithHandler(nil, CFRunLoopActivity.beforeWaiting.rawValue, false, CFIndex.max) { _, _ in
                    MainActor.assumeIsolated {
                        idle.at = ProcessInfo.processInfo.systemUptime
                        // `nextEvent` returns for an event, not for a block that ran.
                        if let wake = NSEvent.otherEvent(with: .applicationDefined, location: .zero, modifierFlags: [], timestamp: 0,
                                                         windowNumber: 0, context: nil, subtype: 0, data1: 0, data2: 0) {
                            NSApp.postEvent(wake, atStart: false)
                        }
                        CFRunLoopWakeUp(CFRunLoopGetMain())
                    }
                }
                CFRunLoopAddObserver(CFRunLoopGetMain(), observer, .commonModes)
            }
            UISnapshots.pumpEvents(for: 1, until: { idle.at != nil })
            last = idle.at ?? uptime
        }
        return last
    }

    /// Words' field to add or find a word: of the fields on its page that take typing, the one furthest left (You has its own
    /// at the right, 4.0).
    private static func findField(in windows: SettingsWindowController) throws -> NSTextField {
        func fields(in view: NSView) -> [NSTextField] {
            if let field = view as? NSTextField, field.isEditable { return [field] }
            return view.subviews.flatMap { fields(in: $0) }
        }
        func editable(in view: NSView) -> NSTextField? {
            fields(in: view).min { $0.convert($0.bounds, to: nil).minX < $1.convert($1.bounds, to: nil).minX }
        }
        let panes = (windows.currentWindow?.contentViewController as? NSSplitViewController)?.splitViewItems
        guard let page = panes?.last?.viewController.view, let field = editable(in: page) else {
            throw Failure("Words has no find field")
        }
        return field
    }

    /// `text` typed in place of what the field holds, as the keyboard does it: through the field's editor.
    private static func enter(_ text: String, in field: NSTextField) throws {
        if field.currentEditor() == nil { field.window?.makeFirstResponder(field) }
        guard let editor = field.currentEditor() as? NSTextView else { throw Failure("the find field doesn't take the focus") }
        editor.insertText(text, replacementRange: NSRange(location: 0, length: (editor.string as NSString).length))
        guard editor.string == text else { throw Failure("the find field holds “\(editor.string)” instead of “\(text)”") }
    }
}

/// `OpenTypeless --measure-idle <file.json>` launches the app as usual, with its status item, key tap, stall watch and the
/// rest, and measures what it costs while nobody uses it: how long the launch took and what it left in memory, then the CPU
/// time and the wakeups over `seconds` in the background with no window, and the same again with the settings window open
/// on Home. Nothing that reaches past the run is done (no login item, no update check, no permission asked). The report is
/// read by `scripts/ci/run_measurements.py`, as Windows' `IdleMeasure`.
enum IdleMeasure {
    /// The report's path, when the app was launched to measure.
    static let file: String? = {
        let arguments = CommandLine.arguments
        guard let index = arguments.firstIndex(of: "--measure-idle"), arguments.count > index + 1 else { return nil }
        return arguments[index + 1]
    }()
    /// How long each idle stretch is measured.
    static let seconds: TimeInterval = 60
    /// How long after the history is read in, or the window opened, before the measuring starts.
    static let settle: TimeInterval = 15

    /// What the process has used so far: its CPU time (user and system, seconds) and how often it woke the processor, by
    /// an interrupt (timers included) and out of the package's idle state.
    struct Usage {
        let cpu: TimeInterval
        let interruptWakeups: UInt64
        let idleWakeups: UInt64

        static var now: Usage {
            var usage = rusage()
            _ = getrusage(RUSAGE_SELF, &usage)
            func seconds(_ time: timeval) -> TimeInterval { TimeInterval(time.tv_sec) + TimeInterval(time.tv_usec) / 1_000_000 }
            var power = task_power_info_data_t()
            var count = mach_msg_type_number_t(MemoryLayout<task_power_info_data_t>.size / MemoryLayout<integer_t>.size)
            let result = withUnsafeMutablePointer(to: &power) {
                $0.withMemoryRebound(to: integer_t.self, capacity: Int(count)) {
                    task_info(mach_task_self_, task_flavor_t(TASK_POWER_INFO), $0, &count)
                }
            }
            let known = result == KERN_SUCCESS
            return Usage(cpu: seconds(usage.ru_utime) + seconds(usage.ru_stime),
                         interruptWakeups: known ? power.task_interrupt_wakeups : 0,
                         idleWakeups: known ? power.task_platform_idle_wakeups : 0)
        }
    }

    /// How long ago the process started, by the kernel's account (seconds); nil if it doesn't say.
    static var sinceProcessStart: TimeInterval? {
        var info = kinfo_proc()
        var size = MemoryLayout<kinfo_proc>.stride
        var mib: [Int32] = [CTL_KERN, KERN_PROC, KERN_PROC_PID, getpid()]
        guard sysctl(&mib, u_int(mib.count), &info, &size, nil, 0) == 0, size > 0 else { return nil }
        let start = info.kp_proc.p_un.__p_starttime
        let started = TimeInterval(start.tv_sec) + TimeInterval(start.tv_usec) / 1_000_000
        return Date().timeIntervalSince1970 - started
    }

    /// Measures, from the moment the launch was done (`launch`, seconds since the process started; `memory`, MB then),
    /// and ends the app. `openSettings` opens the settings window on Home.
    @MainActor static func run(to file: String, launch: TimeInterval?, memory: Double?, openSettings: @escaping @MainActor () -> Void) {
        Task { @MainActor in
            var report: [String: Any] = [:]
            if let launch { report["launch_ms"] = launch * 1000 }
            if let memory { report["launch_memory"] = memory }
            while !HistoryStore.shared.isLoaded { try? await Task.sleep(nanoseconds: 100_000_000) }
            try? await Task.sleep(nanoseconds: UInt64(settle * 1_000_000_000))
            report["background"] = await stretch()
            openSettings()
            try? await Task.sleep(nanoseconds: UInt64(settle * 1_000_000_000))
            report["settings_open"] = await stretch()
            report["history"] = HistoryStore.shared.records.count
            do {
                try JSONSerialization.data(withJSONObject: report, options: [.sortedKeys]).write(to: URL(fileURLWithPath: file))
                exit(0)
            } catch {
                fputs("measuring the idle app failed: \(error.localizedDescription)\n", stderr)
                exit(1)
            }
        }
    }

    /// `seconds` of doing nothing: the CPU time and the wakeups they took, and the memory at their end.
    @MainActor private static func stretch() async -> [String: Double] {
        let before = Usage.now
        let start = ProcessInfo.processInfo.systemUptime
        try? await Task.sleep(nanoseconds: UInt64(seconds * 1_000_000_000))
        let after = Usage.now
        return [
            "seconds": ProcessInfo.processInfo.systemUptime - start,
            "cpu_seconds": after.cpu - before.cpu,
            "interrupt_wakeups": Double(after.interruptWakeups &- before.interruptWakeups),
            "idle_wakeups": Double(after.idleWakeups &- before.idleWakeups),
            "memory": MemoryUse.megabytes ?? 0,
        ]
    }
}
