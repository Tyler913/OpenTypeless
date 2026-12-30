import AppKit
import TypelessCore

/// Notes in the log when the main thread was blocked (docs/DESIGN.md §Diagnostics), so a report of "typing lagged" or
/// "it froze" can be checked: the hotkey's event tap runs on the main thread, so every key on the Mac waits while it's
/// busy.
///
/// A timer on a background queue sends the main thread a ping every 100 ms, one at a time. A ping that runs 250 ms or
/// more after it was sent means the thread was blocked that long: `[perf] main thread blocked 612 ms`. At most one line
/// per 10 s; the stalls in between are counted into the next line (", 3 more since"). Only the time goes in, never text,
/// a window title or an app name.
///
/// A ping that doesn't come back is written about while it's still out, by this queue, which needs nothing from the
/// main thread: `[perf] main thread not responding for 2 s (doing: audio.start for 2 s)` at 2 s, 10 s, 30 s and every
/// 60 s after (`Diagnostics.hangLineDue`), with the main thread's breadcrumb (`AppLog.step`), so a hang that ends in a
/// force-quit still leaves where it was stuck. Its "blocked" line follows if it ever comes back, however long that took.
/// Each answer also refreshes the unclean-exit marker's "last responsive" time, at most every 30 s (`AppLog.responsive`).
///
/// Started a few seconds after launch, so the launch itself isn't reported; never in the UI snapshots (they don't launch
/// the app delegate); stopped at quit. Paused while the Mac sleeps (`NSWorkspace`'s `willSleepNotification` until its
/// `didWakeNotification`, as the Windows app pauses on `PBT_APMSUSPEND`): no pings until the wake, then the usual few
/// seconds before the first, and a ping sent before the sleep that runs after the wake is dropped (a generation counter).
/// A sleep the notifications didn't announce shows as the timer itself having stopped (`sleepGap` between two ticks): the
/// ping then out is forgotten rather than reported. And a reading over `longestReading` that no "not responding" line
/// was written for is dropped too (the same limit as the Windows app's).
final class StallWatch: @unchecked Sendable {
    static let shared = StallWatch()

    /// How often the main thread is pinged.
    static let interval: TimeInterval = 0.1
    /// How late a ping may go, for the system to fold it in with its other wakes.
    static let leeway: DispatchTimeInterval = .milliseconds(50)
    /// A ping that waited this long is a stall.
    static let threshold: TimeInterval = 0.25
    /// A ping that waited longer than this wasn't a stall but a sleep (the timer and the main thread were both stopped),
    /// so it isn't logged. Equal to the Windows app's `StallWatch.LongestReading`.
    static let longestReading: TimeInterval = 60
    /// At most one line this often.
    static let minimumGap: TimeInterval = 10
    /// How long after `start` the first ping goes.
    static let startDelay: TimeInterval = 3
    /// Two ticks this far apart mean the timer itself was stopped (the Mac slept without saying so, or the process was
    /// suspended), not the main thread: what's out then isn't a hang.
    static let sleepGap: TimeInterval = 5

    /// Everything below is only touched on `queue`.
    private let queue = DispatchQueue(label: "OpenTypeless.StallWatch", qos: .utility)
    private var timer: DispatchSourceTimer?
    /// A ping was sent and hasn't run yet.
    private var waiting = false
    /// When the last line was written (system uptime); nil before the first.
    private var lastLine: TimeInterval?
    /// Stalls since the last line that got no line of their own.
    private var unreported = 0
    /// Paused for sleep (see `pause`): `resume` starts it again.
    private var paused = false
    /// Counts starts, so a ping sent before a pause that runs after the resume is ignored.
    private var generation = 0
    /// When the ping out was sent (system uptime).
    private var sentAt: TimeInterval = 0
    /// "Not responding" lines written about the ping out.
    private var hangLines = 0
    /// The last tick (system uptime), to tell the timer itself having stopped.
    private var lastTick: TimeInterval?
    /// The last "last responsive" refresh of the marker (system uptime).
    private var lastHeartbeat: TimeInterval?
    /// The sleep and wake observers on `NSWorkspace`'s own notification centre (its notifications aren't posted to the
    /// default one). Only touched on the main thread.
    private var observers: [NSObjectProtocol] = []

    private init() {}

    @MainActor func start() {
        guard !CommandLine.arguments.contains("--snapshot-ui") else { return }
        if observers.isEmpty {
            let center = NSWorkspace.shared.notificationCenter
            observers = [
                center.addObserver(forName: NSWorkspace.willSleepNotification, object: nil, queue: .main) { [weak self] _ in
                    self?.pause()
                },
                center.addObserver(forName: NSWorkspace.didWakeNotification, object: nil, queue: .main) { [weak self] _ in
                    self?.resume()
                },
            ]
        }
        queue.async {
            guard self.timer == nil else { return }
            self.paused = false
            self.begin()
        }
    }

    /// Stops pinging (at quit, which takes the main thread for a moment on purpose). Waits for the queue, so no ping is
    /// sent after this returns.
    @MainActor func stop() {
        let center = NSWorkspace.shared.notificationCenter
        observers.forEach { center.removeObserver($0) }
        observers = []
        queue.sync {
            timer?.cancel()
            timer = nil
            paused = false
        }
    }

    /// The Mac is going to sleep: no pings until `resume`.
    func pause() {
        queue.async {
            guard let timer = self.timer else { return }
            timer.cancel()
            self.timer = nil
            self.paused = true
            self.hangLines = 0
        }
    }

    /// The Mac woke: pings again after a few seconds, if it was paused for sleep (not after `stop`).
    func resume() {
        queue.async {
            guard self.paused, self.timer == nil else { return }
            self.paused = false
            self.begin()
        }
    }

    /// On `queue`: starts the timer, as a new generation, a few seconds from now.
    private func begin() {
        generation += 1
        waiting = false
        hangLines = 0
        lastTick = nil
        let timer = DispatchSource.makeTimerSource(queue: queue)
        // A ping measures from when it is sent, so the leeway costs no accuracy: it lets the system run these ten wakes a
        // second together with others it has due, which matters for a menu-bar app that otherwise sits still all day.
        timer.schedule(deadline: .now() + Self.startDelay, repeating: Self.interval, leeway: Self.leeway)
        timer.setEventHandler { [weak self] in self?.tick() }
        self.timer = timer
        timer.resume()
    }

    /// On `queue`: pings the main thread, unless the last ping hasn't run yet: then it's still blocked, measured when the
    /// ping runs, and written about now if it's been out long enough.
    private func tick() {
        let now = ProcessInfo.processInfo.systemUptime
        defer { lastTick = now }
        if let lastTick, now - lastTick > Self.sleepGap {
            // The timer itself stopped: whatever ping is out was waiting through that, not on a busy main thread.
            generation += 1
            waiting = false
            hangLines = 0
        }
        if waiting {
            let outstanding = now - sentAt
            guard Diagnostics.hangLineDue(outstandingSeconds: outstanding, linesSoFar: hangLines) else { return }
            hangLines += 1
            let step = AppLog.currentStep
            AppLog.info("perf", Diagnostics.hangMessage(thread: "main thread", seconds: outstanding, step: step?.name,
                                                       stepSeconds: step?.seconds))
            return
        }
        waiting = true
        sentAt = now
        hangLines = 0
        let generation = self.generation
        DispatchQueue.main.async { [weak self] in
            let blocked = ProcessInfo.processInfo.systemUptime - now
            self?.queue.async { self?.answered(blocked: blocked, generation: generation) }
        }
    }

    /// On `queue`: the ping of `generation` ran `blocked` seconds after it was sent.
    private func answered(blocked: TimeInterval, generation: Int) {
        // A ping from before a sleep: the wake has already started a new round (and its `waiting` is its own).
        guard generation == self.generation else { return }
        waiting = false
        let now = ProcessInfo.processInfo.systemUptime
        if lastHeartbeat.map({ now - $0 >= Diagnostics.heartbeatInterval }) ?? true {
            lastHeartbeat = now
            AppLog.responsive()
        }
        // Written about while it was out: it was a hang, not a sleep, however long it took.
        let wasHang = hangLines > 0
        hangLines = 0
        guard timer != nil, blocked >= Self.threshold, blocked <= Self.longestReading || wasHang else { return }
        if !wasHang, let lastLine, now - lastLine < Self.minimumGap {
            unreported += 1
            return
        }
        let milliseconds = Int((blocked * 1000).rounded())
        let more = unreported > 0 ? ", \(unreported) more since" : ""
        AppLog.info("perf", "main thread blocked \(milliseconds) ms\(more)")
        lastLine = now
        unreported = 0
    }
}
