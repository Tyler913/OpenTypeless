import AppKit
import TypelessCore

/// Notes in the log when the main thread was blocked (docs/DESIGN.md §Diagnostics), so a report of "typing lagged" or
/// "it froze" can be checked: while it's busy the app's windows, the capsule and the hotkey's answer wait. Keys typed
/// elsewhere don't: the event taps have a thread of their own (`HotkeyTaps`).
///
/// A timer on a background queue sends the main thread a ping every 100 ms, one at a time, while the main thread is awake:
/// a run-loop observer parks the timer as the thread goes to wait for events and starts it again as the thread wakes. A
/// thread that waits isn't blocked, and an idle menu-bar app's main thread waits nearly all the time, so it isn't woken
/// ten times a second for nothing (it was most of the idle app's wakeups). A ping that runs 250 ms or more after it was
/// sent means the thread was blocked that long: `[perf] main thread blocked 612 ms`. The first ping after a wake counts
/// from the wake (at most one interval back), as a ping sent then would have. At most one line
/// per 10 s; the stalls in between are counted into the next line (", 3 more since"). Only the time goes in, never text,
/// a window title or an app name.
///
/// A ping that doesn't come back is written about while it's still out, by this queue, which needs nothing from the
/// main thread: `[perf] main thread not responding for 2 s (doing: audio.start for 2 s)` at 2 s, 10 s, 30 s and every
/// 60 s after (`Diagnostics.hangLineDue`), with the main thread's breadcrumb (`AppLog.step`), so a hang that ends in a
/// force-quit still leaves where it was stuck. Its "blocked" line follows if it ever comes back, however long that took.
/// Each answer also refreshes the unclean-exit marker's "last responsive" time, at most every 30 s (`AppLog.responsive`),
/// and so does the main thread going to wait, which only a responsive thread does.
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

    /// What the main thread's run-loop observer and `queue` share, under `gate`: the timer, whether it's parked while the
    /// main thread waits, when it may first tick, and when the main thread last woke (for the first ping after it).
    private let gate = NSLock()
    private var armed: DispatchSourceTimer?
    private var parked = false
    private var startsAt = DispatchTime.now()
    private var wokeAt: TimeInterval?
    /// The observer of the main run loop's waits and wakes, and the last refresh of the marker made as it waits. Only
    /// touched on the main thread.
    private var runLoopObserver: CFRunLoopObserver?
    private var waitHeartbeat: TimeInterval?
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
        if runLoopObserver == nil {
            let activities = CFRunLoopActivity.afterWaiting.rawValue | CFRunLoopActivity.beforeWaiting.rawValue
            let observer = CFRunLoopObserverCreateWithHandler(nil, activities, true, 0) { [weak self] _, activity in
                if activity == .afterWaiting { self?.mainWoke() } else { self?.mainWaits() }
            }
            CFRunLoopAddObserver(CFRunLoopGetMain(), observer, .commonModes)
            runLoopObserver = observer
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
        if let runLoopObserver {
            CFRunLoopRemoveObserver(CFRunLoopGetMain(), runLoopObserver, .commonModes)
            CFRunLoopObserverInvalidate(runLoopObserver)
        }
        runLoopObserver = nil
        queue.sync {
            timer?.cancel()
            timer = nil
            disarm()
            paused = false
        }
    }

    /// The Mac is going to sleep: no pings until `resume`.
    func pause() {
        queue.async {
            guard let timer = self.timer else { return }
            timer.cancel()
            self.timer = nil
            self.disarm()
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
        let startsAt = DispatchTime.now() + Self.startDelay
        timer.schedule(deadline: startsAt, repeating: Self.interval, leeway: Self.leeway)
        timer.setEventHandler { [weak self] in self?.tick() }
        self.timer = timer
        gate.lock()
        armed = timer
        parked = false
        self.startsAt = startsAt
        wokeAt = nil
        gate.unlock()
        timer.resume()
    }

    /// On `queue`: the timer is gone (cancelled by `pause` or `stop`); the observer leaves it be.
    private func disarm() {
        gate.lock()
        armed = nil
        parked = false
        wokeAt = nil
        gate.unlock()
    }

    /// On the main thread, as it wakes: the timer runs again, from an interval on (or from `startDelay` after the start).
    private func mainWoke() {
        let now = ProcessInfo.processInfo.systemUptime
        gate.lock()
        defer { gate.unlock() }
        guard let armed, parked else { return }
        parked = false
        wokeAt = now
        armed.schedule(deadline: max(DispatchTime.now() + Self.interval, startsAt), repeating: Self.interval, leeway: Self.leeway)
    }

    /// On the main thread, as it goes to wait for events: no pings until it wakes. The thread is responsive, so the
    /// marker's "last responsive" time is refreshed too, at most every 30 s.
    private func mainWaits() {
        let now = ProcessInfo.processInfo.systemUptime
        if waitHeartbeat.map({ now - $0 >= Diagnostics.heartbeatInterval }) ?? true {
            waitHeartbeat = now
            AppLog.responsive()
        }
        gate.lock()
        defer { gate.unlock() }
        guard let armed, !parked else { return }
        parked = true
        armed.schedule(deadline: .distantFuture, repeating: .never)
    }

    /// On `queue`: pings the main thread, unless the last ping hasn't run yet: then it's still blocked, measured when the
    /// ping runs, and written about now if it's been out long enough.
    private func tick() {
        let now = ProcessInfo.processInfo.systemUptime
        defer { lastTick = now }
        gate.lock()
        let woke = wokeAt
        wokeAt = nil
        gate.unlock()
        if woke != nil {
            // The first tick since the main thread woke: the timer was parked while it waited, so the gap since the last
            // tick is no sleep, and a ping out from before the wait (it can't be: a waiting thread has run it) is dropped.
            if waiting { generation += 1 }
            waiting = false
            hangLines = 0
        } else if let lastTick, now - lastTick > Self.sleepGap {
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
        // Right after a wake, from the wake, as the ping the parked timer didn't send would have (at most one interval back).
        let from = woke.map { max($0, now - Self.interval) } ?? now
        waiting = true
        sentAt = from
        hangLines = 0
        let generation = self.generation
        DispatchQueue.main.async { [weak self] in
            let blocked = ProcessInfo.processInfo.systemUptime - from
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
