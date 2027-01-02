import Foundation
import os

/// Where the event taps' thread and the main thread meet over the keys. The taps' thread asks here what to do with an event
/// and has its answer at once: the reader is behind a lock that nobody holds for longer than it takes to read one event or
/// to write one setting, and never while waiting for the main thread, another app or a file. The main thread writes here what it changes, and is told what
/// happened on its own queue, in the order it happened, whenever it gets to it.
///
/// So however long the main thread is busy, no key on the Mac waits for it. What it was told late it reads by the events'
/// own times (tap or hold, see `HotkeyPress`), and what it hasn't taken in yet still counts for the keys that follow
/// (`HotkeyReader.waiting`).
public final class HotkeyDesk: @unchecked Sendable {
    /// Which of the mouse's taps have something to do.
    public struct Wants: Equatable, Sendable {
        /// Every mouse event, to clear its flags of a suppressed modifier.
        public var mouse = false
        /// The buttons' presses and releases.
        public var buttons = false

        public init(mouse: Bool = false, buttons: Bool = false) {
            self.mouse = mouse
            self.buttons = buttons
        }
    }

    /// What to do with an event.
    public struct Answer: Equatable, Sendable {
        /// Kept from the app in front.
        public var isSwallowed: Bool
        /// Let through with these flags; nil for its own.
        public var flags: UInt64?
        /// The app is told something of it.
        public var isTold: Bool
        /// What the mouse's taps have to do from now on.
        public var wants: Wants
    }

    private let state = OSAllocatedUnfairLock(uncheckedState: HotkeyReader())
    private let queue: DispatchQueue
    private let log: @Sendable (String) -> Void

    /// Told what happened, on the queue, in order. Set before the first event.
    public var receive: ((HotkeyEvent) -> Void)?

    /// `queue` is the main one but in the tests. `log` mustn't wait for anything either.
    public init(queue: DispatchQueue = .main, log: @escaping @Sendable (String) -> Void = { _ in }) {
        self.queue = queue
        self.log = log
    }

    /// Any thread. What the change tells of is sent on under the lock, so that it can't overtake, or be overtaken by, what
    /// another thread's event tells of.
    @discardableResult
    public func update<T>(_ change: (inout HotkeyReader) -> T) -> T {
        state.withLockUnchecked { reader in
            let result = change(&reader)
            send(&reader)
            return result
        }
    }

    /// A key's event. `isKeyDown`: whether the system has a key down now.
    public func key(_ event: KeyEvent, isKeyDown: (Int64) -> Bool) -> Answer {
        answer(flags: event.flags) { $0.key(event, isKeyDown: isKeyDown) }
    }

    /// A mouse button's.
    public func button(_ code: Int64, down: Bool, from source: MouseButtonTracker.Source, flags: UInt64, at time: TimeInterval) -> Answer {
        answer(flags: flags) { $0.button(code, down: down, from: source, flags: flags, at: time) }
    }

    /// The flags to let an event through with that says nothing of its own: a click, a scroll, this app's own keys. nil for
    /// those it has.
    public func flags(_ flags: UInt64) -> UInt64? { state.withLockUnchecked { $0.flags(flags) } }

    public var wants: Wants { state.withLockUnchecked { Self.wants($0) } }

    /// How many key-downs (auto-repeats too) went through to the focused app, not counting the ones this app posts itself.
    public var keysLetThrough: Int { state.withLockUnchecked { $0.keysLetThrough } }

    public func isSwallowed(button code: Int64) -> Bool { state.withLockUnchecked { $0.isSwallowed(button: code) } }

    private func answer(flags: UInt64, _ read: (inout HotkeyReader) -> Bool) -> Answer {
        state.withLockUnchecked { reader in
            let isSwallowed = read(&reader)
            let isTold = send(&reader)
            return Answer(isSwallowed: isSwallowed, flags: isSwallowed ? nil : reader.flags(flags), isTold: isTold,
                          wants: Self.wants(reader))
        }
    }

    private static func wants(_ reader: HotkeyReader) -> Wants { Wants(mouse: reader.wantsMouse, buttons: reader.wantsButtons) }

    @discardableResult
    private func send(_ reader: inout HotkeyReader) -> Bool {
        for line in reader.takeNotes() { log(line) }
        let fresh = reader.takeNew()
        for told in fresh { queue.async { self.deliver(told) } }
        return !fresh.isEmpty
    }

    /// On the queue, without the lock: taking it in may change a setting here. It counts as waiting until that's done.
    private func deliver(_ told: HotkeyReader.Told) {
        guard state.withLockUnchecked({ $0.waiting.contains(told) }) else { return } // dropped meanwhile
        receive?(told.event)
        state.withLockUnchecked { $0.had(told) }
    }
}

/// A thread that does nothing but run its run loop, for what mustn't wait for the main one.
public final class RunLoopThread: @unchecked Sendable {
    public let runLoop: CFRunLoop

    public init(name: String, qualityOfService: QualityOfService = .userInteractive) {
        final class Started: @unchecked Sendable { var runLoop: CFRunLoop? }
        let started = Started()
        let isUp = DispatchSemaphore(value: 0)
        let thread = Thread {
            let runLoop = CFRunLoopGetCurrent()
            // One that never fires: a run loop with nothing on it ends at once.
            var context = CFRunLoopSourceContext()
            CFRunLoopAddSource(runLoop, CFRunLoopSourceCreate(kCFAllocatorDefault, 0, &context), .commonModes)
            started.runLoop = runLoop
            isUp.signal()
            while true { autoreleasepool { CFRunLoopRun() } }
        }
        thread.name = name
        thread.qualityOfService = qualityOfService
        thread.start()
        isUp.wait()
        runLoop = started.runLoop!
    }

    /// Runs `work` there, after what was asked before.
    public func perform(_ work: @escaping () -> Void) {
        CFRunLoopPerformBlock(runLoop, CFRunLoopMode.commonModes.rawValue) { autoreleasepool(invoking: work) }
        CFRunLoopWakeUp(runLoop)
    }

    /// Runs `work` there and waits for it. Nothing there may wait for the caller's thread.
    public func performAndWait(_ work: @escaping () -> Void) {
        if CFEqual(CFRunLoopGetCurrent(), runLoop) { return work() }
        let isDone = DispatchSemaphore(value: 0)
        perform {
            work()
            isDone.signal()
        }
        isDone.wait()
    }
}
