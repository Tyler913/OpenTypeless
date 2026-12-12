import AppKit

/// Notes in `app.log` when the main thread was blocked (docs/DESIGN.md §Diagnostics), so a report of "typing lagged"
/// can be checked: the hotkey's event tap runs on the main thread, so every key on the Mac waits while it's busy.
///
/// A timer on a background queue sends the main thread a ping every 100 ms, one at a time. A ping that runs 250 ms or
/// more after it was sent means the thread was blocked that long: `[perf] main thread blocked 612 ms`. At most one line
/// per 10 s; the stalls in between are counted into the next line (", 3 more since"). Only the time goes in, never text,
/// a window title or an app name. Started a few seconds after launch, so the launch itself isn't reported; never in the
/// UI snapshots (they don't launch the app delegate); stopped at quit. Paused while the Mac sleeps (`NSWorkspace`'s
/// `willSleepNotification` until its `didWakeNotification`, as the Windows app pauses on `PBT_APMSUSPEND`): no pings
/// until the wake, then the usual few seconds before the first, and a ping sent before the sleep that runs after the wake
/// is dropped (a generation counter). A reading over `longestReading` is dropped too: the Mac was asleep, not stuck (the
/// same limit as the Windows app's), for a sleep the notifications didn't announce.
final class StallWatch: @unchecked Sendable {
    static let shared = StallWatch()

    /// How often the main thread is pinged.
    static let interval: TimeInterval = 0.1
    /// A ping that waited this long is a stall.
    static let threshold: TimeInterval = 0.25
    /// A ping that waited longer than this wasn't a stall but a sleep (the timer and the main thread were both stopped),
    /// so it isn't logged. Equal to the Windows app's `StallWatch.LongestReading`.
    static let longestReading: TimeInterval = 60
    /// At most one line this often.
    static let minimumGap: TimeInterval = 10
    /// How long after `start` the first ping goes.
    static let startDelay: TimeInterval = 3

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
        let timer = DispatchSource.makeTimerSource(queue: queue)
        timer.schedule(deadline: .now() + Self.startDelay, repeating: Self.interval, leeway: .milliseconds(20))
        timer.setEventHandler { [weak self] in self?.tick() }
        self.timer = timer
        timer.resume()
    }

    /// On `queue`: pings the main thread, unless the last ping hasn't run yet (it's still blocked: measured when it runs).
    private func tick() {
        guard !waiting else { return }
        waiting = true
        let sent = ProcessInfo.processInfo.systemUptime
        let generation = self.generation
        DispatchQueue.main.async { [weak self] in
            let blocked = ProcessInfo.processInfo.systemUptime - sent
            self?.queue.async { self?.answered(blocked: blocked, generation: generation) }
        }
    }

    /// On `queue`: the ping of `generation` ran `blocked` seconds after it was sent.
    private func answered(blocked: TimeInterval, generation: Int) {
        // A ping from before a sleep: the wake has already started a new round (and its `waiting` is its own).
        guard generation == self.generation else { return }
        waiting = false
        guard timer != nil, blocked >= Self.threshold, blocked <= Self.longestReading else { return }
        let now = ProcessInfo.processInfo.systemUptime
        if let lastLine, now - lastLine < Self.minimumGap {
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
