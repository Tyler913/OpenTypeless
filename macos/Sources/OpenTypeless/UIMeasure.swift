import AppKit
import TypelessCore

/// `OpenTypeless --measure-ui <file.json>` times what the settings window's budgets are about (WO-208), in the real window
/// with its real layout: opening it, opening Words and History, and a keystroke in Words' find field, each `runs` times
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
        let windows = SettingsWindowController(controller: SessionController())
        guard UISnapshots.pumpEvents(for: 30, until: { HistoryStore.shared.isLoaded }) else {
            throw Failure("the history wasn't read within 30 s")
        }
        var inactive = 0
        /// Opens the window on Home, as the menu-bar panel's Settings does once the app is active.
        func open() throws -> Double {
            if !NSApp.isActive { UISnapshots.requestActivation() }
            // Without the activation the window waits for it (`SettingsWindowController.activationWait`): told with the numbers.
            if !NSApp.isActive { inactive += 1 }
            return try time(windows) { windows.show(page: .home, landsOnIssue: false) }
        }

        // The first opening makes the window and is what warms the rest up; it's told too, without a budget.
        let first = try open()
        var settings: [Double] = [], words: [Double] = [], keystroke: [Double] = [], history: [Double] = []
        for run in 0...runs {
            windows.currentWindow?.close()
            UISnapshots.pumpEvents(for: settle)
            settings.append(try open())

            words.append(try time(windows) { windows.navigation.page = .words })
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

            _ = try time(windows) { windows.navigation.page = .home }
            history.append(try time(windows) { windows.navigation.page = .history })
            _ = try time(windows) { windows.navigation.page = .home }
        }

        // The first of each warmed up what it runs through.
        let report: [String: Any] = [
            "words": AppSettings.shared.vocabularyList.count,
            "history": HistoryStore.shared.records.count,
            "inactive": inactive,
            "first_open": first,
            "settings_open": Array(settings.dropFirst()),
            "words_open": Array(words.dropFirst()),
            "words_keystroke": Array(keystroke.dropFirst()),
            "history_open": Array(history.dropFirst()),
        ]
        try JSONSerialization.data(withJSONObject: report, options: [.sortedKeys]).write(to: file)
        windows.currentWindow?.close()
    }

    /// How many ms `action` takes until the window shows what it changed: every update it asked for made (the main thread has
    /// nothing left to do), laid out, drawn and handed to the window server. Then the rest is let finish.
    private static func time(_ windows: SettingsWindowController, _ action: () -> Void) throws -> Double {
        let start = ProcessInfo.processInfo.systemUptime
        action()
        repeat {
            runUntilIdle()
            guard let window = windows.currentWindow, window.isVisible else { continue }
            window.layoutIfNeeded()
            window.displayIfNeeded()
            CATransaction.flush()
            let taken = ProcessInfo.processInfo.systemUptime - start
            UISnapshots.pumpEvents(for: settle)
            return taken * 1000
        } while ProcessInfo.processInfo.systemUptime - start < 5
        throw Failure("the settings window didn't come on screen within 5 s")
    }

    /// Runs the main run loop until it's about to wait: SwiftUI has made the updates asked for, and what they queued has run.
    private static func runUntilIdle() {
        let observer = CFRunLoopObserverCreateWithHandler(nil, CFRunLoopActivity.beforeWaiting.rawValue, false, CFIndex.max) { _, _ in
            CFRunLoopStop(CFRunLoopGetMain())
        }
        CFRunLoopAddObserver(CFRunLoopGetMain(), observer, .defaultMode)
        CFRunLoopRunInMode(.defaultMode, 1, false)
        CFRunLoopRemoveObserver(CFRunLoopGetMain(), observer, .defaultMode)
    }

    /// Words' field to add or find a word: the only one on its page that takes typing.
    private static func findField(in windows: SettingsWindowController) throws -> NSTextField {
        func editable(in view: NSView) -> NSTextField? {
            if let field = view as? NSTextField, field.isEditable { return field }
            for child in view.subviews {
                if let field = editable(in: child) { return field }
            }
            return nil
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
