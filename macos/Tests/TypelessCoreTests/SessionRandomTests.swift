import Foundation
import Testing
@testable import TypelessCore

/// Random keys, clicks, results and system events over `DictationSession` alone, each told at once: what the keyboard's
/// readers make of overlapping keys is `KeysRandomTests`'. Windows runs the same (`SessionRandomTests.cs`).
@Suite struct SessionRandomTests {
    @Test func aRecordingAlwaysEndsAndNoTextGoesToAnotherDictation() {
        RandomRuns.check(20000) { random, steps in
            var world = SessionWorld(random: random, steps: steps)
            return world.run()
        }
    }
}

private struct SessionWorld {
    /// What's held to record: the dictation key, Ask's and two modes'.
    private enum Key: Int, CaseIterable { case dictate, ask, mode1, mode2 }

    private var random: SeededRandom
    private let steps: Steps
    private var problem: String?
    private var now: TimeInterval = 100
    private var session = DictationSession()
    private let modes = [CustomMode(id: "a", name: "A", instruction: "x"), CustomMode(id: "b", name: "B", instruction: "y")]
    private var down: Set<Key> = []
    /// What the recording under way was started by; nil for a click or a link, which is hands-free.
    private var startedBy: Key?
    private var began: TimeInterval = 0
    private var dictation = 0
    private var sendKeyPressed = false
    private var clipboardOnly = false
    private var results: [(dictation: Int, generation: Int)] = []
    private var stop: (press: Int, at: TimeInterval)?
    private var pasteLast: Int?

    init(random: SeededRandom, steps: Steps) {
        self.random = random
        self.steps = steps
    }

    mutating func run() -> String? {
        session.digitsHoldStop = random.chance(50)
        session.chords.register(56, mode: .translate)
        session.chords.register(59, mode: .command)
        for _ in 0..<(5 + random.below(40)) where problem == nil { step() }
        if problem == nil { finish() }
        return problem
    }

    private mutating func fail(_ what: String) { if problem == nil { problem = what } }

    private mutating func step() {
        now += random.pick([0.01, 0.05, 0.2, 0.4, 0.9, 1.1, 12])
        // Held on, the press that waits for a digit means stop.
        if let stop, now >= stop.at {
            self.stop = nil
            note("held for a second", session.stopHeld(stop.press))
        }
        let seconds = now - began
        switch random.below(20) {
        case 0..<5: press(Key.allCases[random.below(4)])
        case 5..<10: if !down.isEmpty { release(random.pick(Key.allCases.filter { down.contains($0) })) }
        case 10: note("another key", session.otherKey(random.pick([56, 59, 7]), at: now))
        case 11:
            note("another key with Ask's", session.askOtherKey(at: now))
            note("another key with a mode's", session.modeOtherKey(1 + random.below(2), at: now))
        case 12: note("a digit", session.digitDown(random.below(4), modes: modes))
        case 13: note("Esc", session.escape(recordedSeconds: seconds))
        case 14:
            let wasProcessing = session.phase == .processing
            note("the screen locks", session.locked(recordedSeconds: seconds))
            if session.phase == .recording { fail("the microphone is open on the lock screen") }
            if wasProcessing { clipboardOnly = true }
            if let pasteLast, session.pasteLastIsCurrent(pasteLast) { fail("pasted on the lock screen") }
        case 15: _ = session.unlocked()
        case 16:
            let isAsk = random.chance(50), wasLocked = session.isLocked
            start(isAsk ? session.askRequested() : session.startRequested(), by: nil, as: isAsk ? .ask : .dictation)
            if wasLocked, session.phase == .recording { fail("a link opens the microphone on the lock screen") }
        case 17:
            let key = random.pick([SendKey.off, .enter])
            let effects = session.sendKeyDown(key)
            if effects.contains(.finishRecording) { sendKeyPressed = true }
            note("the send key \(key.rawValue)", effects)
        case 18:
            if random.chance(50) { note("the capsule's ↑", session.finishRequested()) } else if let id = session.beginPasteLast() {
                pasteLast = id
                if session.phase != .idle { fail("the last dictation is pasted during another one") }
            }
        default:
            if !results.isEmpty { arrive(results.remove(at: random.below(results.count))) }
        }
        check()
    }

    private mutating func press(_ key: Key) {
        guard down.insert(key).inserted else { return }
        switch key {
        case .dictate:
            start(session.hotkeyDown(), by: key, as: .dictation)
            stop = session.waitingStop.map { ($0, now + DictationSession.stopHoldLimit) }
        case .ask: start(session.askDown(), by: key, as: .ask)
        case .mode1, .mode2: start(session.modeDown(key.rawValue - 1), by: key, as: .custom)
        }
    }

    private mutating func release(_ key: Key) {
        down.remove(key)
        switch key {
        case .dictate: note("release \(key)", session.hotkeyUp(at: now))
        case .ask: note("release \(key)", session.askUp(at: now))
        case .mode1, .mode2: note("release \(key)", session.modeUp(key.rawValue - 1))
        }
    }

    private mutating func start(_ effects: [SessionEffect], by key: Key?, as mode: RecordingMode) {
        let what = key.map { "press \($0)" } ?? "a click for \(mode)"
        guard effects.last == .startRecording else { return note(what, effects) }
        if session.phase != .idle { fail("a recording starts during another dictation") }
        if let pasteLast, session.pasteLastIsCurrent(pasteLast) { fail("the last dictation is still pasted into the new one") }
        if random.chance(5) { return steps.note("\(stamp) \(what): the microphone can't be opened") }
        steps.note("\(stamp) \(what): recording")
        session.began(pressedAt: now)
        dictation += 1
        results.append((dictation, session.generation))
        (startedBy, began, sendKeyPressed, clipboardOnly) = (key, now, false, false)
        if session.mode != mode || session.handsFree != (key == nil) { fail("recording \(session.mode), hands-free \(session.handsFree)") }
        if session.sendKey != .off || !session.deliversByPaste || session.ownMode != nil { fail("the last dictation's choices are the new one's") }
    }

    private mutating func note(_ what: String, _ effects: [SessionEffect]) {
        steps.note("\(stamp) \(what): \(effects.map(\.name))")
        for effect in effects {
            switch effect {
            case .startRecording: fail("a recording starts out of nothing")
            case .finishRecording:
                if session.phase != .recording { return fail("ended twice") }
                if DictationSession.isAccidental(recordedSeconds: now - began) { session.ended() } else { session.processing() }
            case let .switchMode(mode): session.switched(to: mode)
            case let .runMode(id): session.switched(to: .dictation, ownMode: id)
            case .cancel, .keepCancelled:
                if session.phase == .idle { fail("nothing is cancelled") }
                session.ended()
            case .stopPressed, .stopTakenBack, .pasteLastDropped, .perform: break
            }
        }
    }

    private mutating func arrive(_ result: (dictation: Int, generation: Int)) {
        guard session.isCurrent(result.generation) else { return }
        if result.dictation != dictation { return fail("the text of dictation \(result.dictation) goes to \(dictation)") }
        guard session.phase == .processing else { return results.append(result) }
        steps.note("\(stamp) its text is in")
        if session.deliversByPaste == clipboardOnly { fail("pasted \(session.deliversByPaste), locked meanwhile \(clipboardOnly)") }
        if (session.sendKey != .off) != sendKeyPressed { fail("sends \(session.sendKey.rawValue), the send key pressed \(sendKeyPressed)") }
        session.ended()
    }

    private mutating func check() {
        guard session.phase == .recording else { return }
        if !session.handsFree, startedBy.map({ !down.contains($0) }) ?? true { fail("recording on with its key let go of") }
        if session.handsFree, session.mode == .custom { fail("a mode is never hands-free") }
    }

    /// Everything is let go of: what's then still recording is hands-free, and one press ends it. And the next one works.
    private mutating func finish() {
        for key in Key.allCases where down.contains(key) { release(key) }
        check()
        if session.phase == .recording {
            tap(session.mode == .ask ? .ask : .dictate)
            if session.phase == .recording { return fail("a press doesn't end the hands-free recording") }
        }
        if session.phase == .processing { session.ended() }
        if session.digitRun != .idle { return fail("the digits are still the dictation's") }
        let before = dictation
        for _ in 0..<20 where dictation == before { tap(.dictate) } // the microphone may fail
        if dictation == before || session.phase != .recording || !session.handsFree { return fail("a tap starts no recording") }
        tap(.dictate)
        if session.phase == .recording { fail("a second tap doesn't end it") }
    }

    private mutating func tap(_ key: Key) {
        now += 1
        press(key)
        now += 0.1
        release(key)
        now += 1
    }

    private var stamp: String { String(format: "%.2f", now) }
}
