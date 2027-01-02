import Foundation
import Testing
@testable import TypelessCore

private let fn: Int64 = 63, space: Int64 = 49, escape: Int64 = 53, enter: Int64 = 36, two: Int64 = 19, leftShift: Int64 = 56
private let fnFlag = MacModifiers.fn, optionFlag = MacModifiers.option | 0x20, shiftFlag = MacModifiers.shift | 0x02
private let optionSpace = KeyChord(keyCode: space, modifiers: MacModifiers.option)

/// The keys as the event tap's thread reads them: what's kept from the app in front, what the app is told, and what
/// changes while a key is held or while the main thread hasn't got to what it was told.
@Suite struct HotkeyReaderTests {
    /// A reader whose app takes in what it's told only when the test says so.
    private final class Keys {
        var reader = HotkeyReader()
        var told: [HotkeyEvent] = []
        private var untaken: [HotkeyReader.Told] = []

        init(_ change: (inout HotkeyReader) -> Void = { _ in }) { change(&reader) }

        func down(_ key: Int64, _ flags: UInt64 = 0, again: Bool = false, at time: TimeInterval = 100) -> Bool {
            read(KeyEvent(.down, key, flags: flags, isRepeat: again, at: time))
        }

        func up(_ key: Int64, _ flags: UInt64 = 0, at time: TimeInterval = 100) -> Bool {
            read(KeyEvent(.up, key, flags: flags, at: time))
        }

        func modifier(_ key: Int64, _ flags: UInt64, at time: TimeInterval = 100) -> Bool {
            read(KeyEvent(.modifier, key, flags: flags, at: time))
        }

        func button(_ number: Int, _ isDown: Bool, at time: TimeInterval = 100) -> Bool {
            let swallowed = reader.button(MouseButton.code(number: number)!, down: isDown, from: .system, flags: 0, at: time)
            collect()
            return swallowed
        }

        private func read(_ event: KeyEvent) -> Bool {
            let swallowed = reader.key(event) { _ in true }
            collect()
            return swallowed
        }

        func collect() {
            let fresh = reader.takeNew()
            untaken += fresh
            told += fresh.map(\.event)
        }

        /// The main thread gets to it.
        func takeIn() {
            untaken.forEach { reader.had($0) }
            untaken = []
        }
    }

    // MARK: Swallowed whole, or not at all

    @Test func aModifierOnItsOwnIsToldAndLetThrough() {
        let keys = Keys()
        #expect(!keys.modifier(fn, fnFlag, at: 100))
        #expect(!keys.modifier(fn, fnFlag, at: 100.1)) // the same again: nothing new
        #expect(!keys.modifier(fn, 0, at: 101.5))
        #expect(keys.told == [.press(100), .release(101.5)])
    }

    @Test func aCombinationIsSwallowedWithItsRepeatsAndRelease() {
        let keys = Keys { $0.hotkey = optionSpace }
        #expect(!keys.down(space)) // without ⌥ it's a space
        #expect(!keys.up(space))
        #expect(keys.down(space, optionFlag, at: 100))
        #expect(keys.down(space, optionFlag, again: true, at: 100.5))
        #expect(keys.up(space, 0, at: 101)) // ⌥ let go of first
        #expect(keys.told == [.press(100), .release(101)])
        #expect(keys.reader.keysLetThrough == 1)
    }

    @Test func whatASwallowedPressLeavesIsSwallowedWhateverChangedMeanwhile() {
        let changes: [(inout HotkeyReader) -> Void] = [
            { $0.hotkey = KeyChord(keyCode: 96) }, { $0.isSuspended = true }, { $0.hotkey = KeyChord(keyCode: fn, isModifierOnly: true) },
        ]
        for change in changes {
            let keys = Keys { $0.hotkey = optionSpace }
            #expect(keys.down(space, optionFlag))
            change(&keys.reader)
            #expect(keys.down(space, optionFlag, again: true))
            #expect(keys.up(space, optionFlag))
            #expect(!keys.down(space)) // the next press is the app's
            #expect(!keys.up(space))
        }
    }

    @Test func aKeyPressedBeforeItWasTheHotkeyIsLetUpToo() {
        let keys = Keys()
        #expect(!keys.down(space, optionFlag))
        keys.reader.hotkey = optionSpace
        #expect(!keys.up(space, optionFlag)) // the app has seen it go down
        #expect(keys.told.isEmpty)
    }

    @Test func escapeIsSwallowedWholeThoughTheDictationEndsInBetween() {
        let keys = Keys { $0.swallowsEscape = true }
        #expect(keys.down(escape))
        keys.takeIn()
        keys.reader.swallowsEscape = false
        #expect(keys.down(escape, again: true))
        #expect(keys.up(escape))
        #expect(!keys.down(escape))
        keys.reader.swallowsEscape = true // and the other way round
        #expect(!keys.up(escape))
        #expect(keys.told == [.escape, .escape])
    }

    @Test func aChordIsClearedFromEverythingUntilItsRelease() {
        let keys = Keys { $0.modeChordKeys = [56, 60] }
        #expect(!keys.modifier(leftShift, shiftFlag)) // on its own: the app's
        #expect(!keys.modifier(leftShift, 0))
        #expect(!keys.modifier(fn, fnFlag, at: 100))
        #expect(keys.modifier(leftShift, fnFlag | shiftFlag, at: 100.2))
        #expect(keys.reader.wantsMouse)
        #expect(keys.reader.flags(fnFlag | shiftFlag) == fnFlag)
        #expect(keys.down(12, fnFlag | shiftFlag, at: 102)) // ⇧Q would arrive as Q
        #expect(!keys.modifier(fn, shiftFlag, at: 103))
        keys.reader.modeChordKeys = []
        #expect(keys.modifier(leftShift, 0, at: 104))
        #expect(!keys.reader.wantsMouse)
        #expect(keys.reader.flags(shiftFlag) == nil)
        #expect(keys.up(12, at: 105))
        #expect(keys.told == [.press(100), .otherKey(leftShift, 100.2), .otherKey(12, 102), .release(103)])
    }

    @Test func aSwallowedButtonsReleaseIsWaitedForThoughItsNoShortcutAnyMore() {
        let keys = Keys { $0.shortcuts = ShortcutMap([.dictate: KeyChord(keyCode: MouseButton.back)]) }
        #expect(keys.reader.wantsButtons)
        #expect(keys.button(4, true, at: 100))
        keys.reader.shortcuts = ShortcutMap()
        #expect(keys.reader.wantsButtons)
        #expect(keys.reader.isSwallowed(button: MouseButton.back))
        #expect(keys.button(4, false, at: 101))
        #expect(!keys.reader.wantsButtons)
        #expect(keys.told == [.press(100), .release(101)])
    }

    @Test func aRecordedButtonIsToldAndKept() {
        let keys = Keys { $0.isSuspended = true; $0.recordsButtons = true }
        #expect(keys.button(5, true))
        keys.reader.recordsButtons = false
        #expect(keys.button(5, false))
        #expect(keys.told == [.recorded(MouseButton.forward, flags: 0)])
    }

    @Test func ofTwoWaysToDictateTheFirstCounts() {
        let keys = Keys { $0.shortcuts = ShortcutMap([.dictate: KeyChord(keyCode: MouseButton.back)]) }
        #expect(keys.button(4, true, at: 100))
        #expect(!keys.modifier(fn, fnFlag, at: 100.5))
        #expect(!keys.modifier(fn, 0, at: 101))
        #expect(keys.button(4, false, at: 102))
        #expect(keys.told == [.press(100), .release(102)])
    }

    // MARK: Before the main thread has got to it

    @Test func escapeStopsADictationThatIsOnlyStarting() {
        let keys = Keys()
        #expect(!keys.modifier(fn, fnFlag, at: 100))
        #expect(keys.down(escape, fnFlag, at: 100.5)) // or a dialog in the app in front closes as well
        #expect(keys.up(escape, fnFlag, at: 100.6))
        #expect(keys.told == [.press(100), .escape])
        keys.takeIn() // nothing came of it: Esc is the app's again
        #expect(!keys.down(escape, at: 101))
    }

    @Test func theSendKeyCountsFromThePressThatStarts() {
        let keys = Keys { $0.sendKey = .enter }
        #expect(!keys.down(enter)) // between dictations it's the app's
        #expect(!keys.modifier(fn, fnFlag, at: 100))
        #expect(!keys.down(enter, fnFlag, at: 100.2)) // Fn+Return, as it was
        #expect(keys.down(enter, fnFlag, at: 101)) // or the half-written message goes
        #expect(keys.up(enter, fnFlag, at: 101.1))
        #expect(keys.told == [.press(100), .otherKey(enter, 100.2), .sendKey])
    }

    @Test func theSendKeyIsTheAppsFromWhatEndsTheRecording() {
        // A hold let go of; a tap isn't an end, the recording goes on hands-free.
        for (released, isSendKey) in [(102.0, false), (100.2, true)] {
            let keys = Keys { $0.sendKey = .enter }
            #expect(!keys.modifier(fn, fnFlag, at: 100))
            keys.takeIn()
            keys.reader.dictationRun = .held
            keys.reader.recordingSendKey = .enter
            #expect(!keys.modifier(fn, 0, at: released))
            #expect(keys.down(enter, at: 103) == isSendKey)
        }
        // Hands-free, the press that ends it.
        let keys = Keys { $0.dictationRun = .handsFree; $0.recordingSendKey = .enter; $0.sendKey = .enter }
        #expect(!keys.modifier(fn, fnFlag, at: 100))
        #expect(!keys.modifier(fn, 0, at: 100.1))
        #expect(!keys.down(enter, at: 100.3))
    }

    @Test func aDigitWithAHeldKeyCountsFromThePress() {
        let keys = Keys { $0.modeDigitsOffered = true }
        #expect(!keys.down(two, fnFlag, at: 99)) // no dictation
        // A press and a release go by, and another press, before the first is taken in.
        #expect(!keys.modifier(fn, fnFlag, at: 100))
        #expect(!keys.modifier(fn, 0, at: 100.1))
        let first = keys.reader.waiting[0]
        #expect(!keys.modifier(fn, fnFlag, at: 100.3))
        keys.reader.had(first)
        #expect(keys.down(two, fnFlag, at: 100.5))
        #expect(keys.told.last == .modeDigit(2, 100.5))
    }

    @Test func aPressNotTakenInYetGoesWithTheHotkeyItWasMadeWith() {
        for suspends in [true, false] {
            let keys = Keys()
            #expect(!keys.modifier(fn, fnFlag, at: 100))
            if suspends { keys.reader.isSuspended = true } else { keys.reader.hotkey = optionSpace }
            // Its release won't be told, so a recording started by it would go on.
            #expect(!keys.modifier(fn, 0, at: 101))
            #expect(keys.reader.waiting.isEmpty)
            #expect(keys.told == [.press(100)])
        }
        // A whole press stays: it ends by itself. So does one that stops a recording.
        let keys = Keys()
        #expect(!keys.modifier(fn, fnFlag, at: 100))
        #expect(!keys.modifier(fn, 0, at: 101))
        keys.reader.hotkey = optionSpace
        #expect(keys.reader.waiting.map(\.event) == [.press(100), .release(101)])
        let stops = Keys { $0.dictationRun = .handsFree }
        #expect(!stops.modifier(fn, fnFlag, at: 100))
        stops.reader.hotkey = optionSpace
        #expect(stops.reader.waiting.map(\.event) == [.press(100)])
    }

    // MARK: Found by the random sequences (`KeysRandomTests`)

    @Test func aHeldHotkeyChangedMeanwhileStillEndsWhatItBegan() {
        for suspends in [true, false] {
            let keys = Keys()
            #expect(!keys.modifier(fn, fnFlag, at: 100))
            keys.takeIn()
            if suspends { keys.reader.isSuspended = true } else { keys.reader.hotkey = optionSpace }
            #expect(!keys.modifier(fn, 0, at: 102))
            #expect(keys.told == [.press(100), .release(102)])
            // And changed once more while it's held, or with its release gone by while the tap was off.
            keys.reader.isSuspended = false
            keys.reader.hotkey = KeyChord(keyCode: fn, isModifierOnly: true)
            #expect(!keys.modifier(fn, fnFlag, at: 110))
            keys.takeIn()
            keys.reader.hotkey = optionSpace
            keys.reader.isSuspended = true
            keys.reader.keysMissed(flags: 0, isKeyDown: { _ in false }, now: 112)
            keys.collect()
            #expect(keys.told.suffix(2) == [.press(110), .release(112)])
        }
    }

    @Test func aModifierThatHoldsAQuestionOrAModeEndsItWhateverChanged() {
        let rightOption: Int64 = 61, flag = MacModifiers.option | 0x40
        let chord = KeyChord(keyCode: rightOption, isModifierOnly: true)
        for (action, ends) in [(ShortcutAction.ask, HotkeyEvent.askRelease(102)), (.customMode1, .modeRelease(1, 102))] {
            let changes: [(Keys) -> Void] = [
                { $0.reader.isSuspended = true },
                { $0.reader.shortcuts = ShortcutMap() },
                // With the hotkey held it's a mode chord.
                { $0.reader.modeChordKeys = [rightOption]; _ = $0.down(96, flag, at: 101) },
            ]
            for change in changes {
                let keys = Keys {
                    $0.hotkey = KeyChord(keyCode: 96)
                    $0.shortcuts = ShortcutMap([action: chord])
                }
                #expect(!keys.modifier(rightOption, flag, at: 100))
                keys.takeIn()
                change(keys)
                _ = keys.modifier(rightOption, 0, at: 102)
                #expect(keys.told.contains(ends))
            }
        }
    }

    @Test func ofTwoKeysForTheSameTheFirstIsFollowed() {
        let f13: Int64 = 105, f5: Int64 = 96
        let keys = Keys {
            $0.shortcuts = ShortcutMap([.customMode1: KeyChord(keyCode: f13), .customMode2: KeyChord(keyCode: f5)])
        }
        #expect(keys.down(f13, at: 100))
        keys.takeIn()
        keys.reader.dictationRun = .other
        #expect(keys.down(f5, at: 101))
        #expect(keys.up(f5, at: 102))
        #expect(keys.up(f13, at: 103))
        #expect(keys.told == [.modePress(1, 100), .modeRelease(1, 103)])
        // Once Esc has stopped the recording, the key still held for it is in nobody's way.
        #expect(keys.down(f13, at: 110))
        keys.takeIn()
        keys.reader.dictationRun = .idle
        #expect(keys.down(f5, at: 111))
        #expect(keys.told.last == .modePress(2, 111))
        #expect(keys.up(f5, at: 113))
        #expect(keys.told.last == .modeRelease(2, 113))
    }

    @Test func aKeyThatWentThroughIsNoShortcutOnceAModifierIsLetGoOf() {
        let option = optionFlag, command = MacModifiers.command | 0x08, a: Int64 = 0
        let keys = Keys { $0.shortcuts = ShortcutMap([.pasteLastDictation: KeyChord(keyCode: a, modifiers: MacModifiers.option)]) }
        #expect(!keys.down(a, option | command))
        #expect(!keys.down(a, option, again: true)) // ⌘ let go of first
        #expect(!keys.up(a, option))
        #expect(keys.told.isEmpty)
    }

    // MARK: After an outage

    @Test func aReleaseMissedWhileTheTapWasOffIsTold() {
        let keys = Keys { $0.hotkey = optionSpace }
        #expect(keys.down(space, optionFlag, at: 100))
        keys.reader.keysMissed(flags: optionFlag, isKeyDown: { $0 == space }, now: 101) // still held
        keys.collect()
        #expect(keys.told == [.press(100)])
        keys.reader.keysMissed(flags: 0, isKeyDown: { _ in false }, now: 102)
        keys.collect()
        #expect(keys.told == [.press(100), .release(102)])
        #expect(!keys.up(space)) // forgotten: an up of a press nobody saw is the app's
    }

    @Test func whatIsHeldIsLetGoOfWhenNothingListensAnyMore() {
        let keys = Keys {
            $0.modeChordKeys = [56]
            $0.shortcuts = ShortcutMap([.ask: KeyChord(keyCode: 105), .customMode2: KeyChord(keyCode: MouseButton.back)])
        }
        #expect(!keys.modifier(fn, fnFlag, at: 100))
        #expect(keys.modifier(leftShift, fnFlag | shiftFlag, at: 100))
        keys.told = []
        #expect(keys.down(105, at: 101))
        #expect(keys.button(4, true, at: 101))
        keys.reader.letGoOfEverything(now: 102)
        keys.collect()
        #expect(keys.told == [.askPress(101), .modePress(2, 101), .modeRelease(2, 102), .askRelease(102), .release(102)])
        #expect(!keys.reader.wantsMouse)
        keys.reader.letGoOfEverything(now: 103)
        keys.collect()
        #expect(keys.told.count == 5)
    }

    // MARK: The system's own numbers

    @Test func aModifiersOwnSideTellsWhetherItsDown() {
        let left: UInt64 = 0x100008, right: UInt64 = 0x100010
        #expect(MacModifiers.isHeld(54, in: right))
        #expect(!MacModifiers.isHeld(54, in: left))
        #expect(MacModifiers.isHeld(54, in: left | right))
        #expect(MacModifiers.isHeld(54, in: MacModifiers.command)) // posted by software, without a side
        #expect(MacModifiers.isHeld(fn, in: fnFlag))
        #expect(!MacModifiers.isHeld(fn, in: 0))
    }

    @Test func aStampIsReadInEitherUnit() {
        let tick = 125.0 / 3 / 1e9 // Apple silicon's
        #expect(HotkeyPress.eventTime(stamp: 9_999_500_000_000, secondsPerTick: tick, now: 10_000) == 9_999.5)
        #expect(abs(HotkeyPress.eventTime(stamp: UInt64(9_999.5 / tick), secondsPerTick: tick, now: 10_000) - 9_999.5) < 1e-6)
        #expect(HotkeyPress.eventTime(stamp: 0, secondsPerTick: tick, now: 10_000) == 10_000)
        #expect(HotkeyPress.eventTime(stamp: 5_000_000_000_000, secondsPerTick: 1e-9, now: 10_000) == 10_000)
    }
}

/// The two threads: the keys' never waits for the other.
@Suite struct HotkeyDeskTests {
    private final class Heard: @unchecked Sendable {
        private let lock = NSLock()
        private var list: [HotkeyEvent] = []
        func add(_ event: HotkeyEvent) { lock.withLock { list.append(event) } }
        var events: [HotkeyEvent] { lock.withLock { list } }
    }

    /// The main thread itself is stuck until every key has had its answer: were one to wait for it, this would never end
    /// but by the time limit.
    @Test(.timeLimit(.minutes(1))) func everyKeyIsAnsweredWhileTheMainThreadIsStuck() async {
        let heard = Heard()
        let desk = HotkeyDesk()
        desk.receive = { heard.add($0) }
        desk.update { $0.hotkey = optionSpace }
        let taps = RunLoopThread(name: "HotkeyDeskTests")
        let isStuck = DispatchSemaphore(value: 0), isAnswered = DispatchSemaphore(value: 0)
        DispatchQueue.main.async {
            isStuck.signal()
            isAnswered.wait()
        }
        let answers: [Bool] = await withCheckedContinuation { continuation in
            taps.perform {
                isStuck.wait()
                func key(_ kind: KeyEvent.Kind, _ key: Int64, _ flags: UInt64, _ time: TimeInterval) -> Bool {
                    desk.key(KeyEvent(kind, key, flags: flags, at: time)) { _ in true }.isSwallowed
                }
                let answers = [
                    key(.down, 0, 0, 99), key(.up, 0, 0, 99.1), // a letter typed
                    key(.down, space, optionFlag, 100), key(.down, 0, optionFlag, 100.2), key(.up, space, 0, 101.5), // held
                    key(.down, space, optionFlag, 103), key(.up, space, 0, 103.1), // tapped
                ]
                #expect(heard.events.isEmpty)
                isAnswered.signal()
                continuation.resume(returning: answers)
            }
        }
        #expect(answers == [false, false, true, false, true, true, true])
        await withCheckedContinuation { continuation in DispatchQueue.main.async { continuation.resume() } }
        // In order, and by the keys' own times: the first was held, however late it's heard of.
        #expect(heard.events == [.press(100), .release(101.5), .press(103), .release(103.1)])
    }

    @Test func aPressDroppedBeforeItWasHeardOfIsNotTold() {
        let queue = DispatchQueue(label: "HotkeyDeskTests.main")
        let heard = Heard()
        let desk = HotkeyDesk(queue: queue)
        desk.receive = { heard.add($0) }
        queue.sync {
            _ = desk.key(KeyEvent(.modifier, fn, flags: fnFlag, at: 100)) { _ in true }
            desk.update { $0.isSuspended = true } // at the end of what kept the main thread busy
        }
        _ = desk.key(KeyEvent(.modifier, fn, flags: 0, at: 101)) { _ in true }
        queue.sync {}
        #expect(heard.events.isEmpty)
    }

    /// What the app changes as it takes something in counts from then on, with no gap between the two.
    @Test func escapeIsKeptFromThePressOnWithoutAGap() {
        let queue = DispatchQueue(label: "HotkeyDeskTests.main")
        let desk = HotkeyDesk(queue: queue)
        desk.receive = { [unowned desk] event in
            if case .press = event { desk.update { $0.swallowsEscape = true } }
        }
        func isKept() -> Bool {
            let kept = desk.key(KeyEvent(.down, escape, at: 100)) { _ in true }.isSwallowed
            _ = desk.key(KeyEvent(.up, escape, at: 100)) { _ in true }
            return kept
        }
        #expect(!isKept())
        _ = desk.key(KeyEvent(.modifier, fn, flags: fnFlag, at: 100)) { _ in true }
        for _ in 0..<2000 where !isKept() { Issue.record("Esc went through"); break }
        queue.sync {}
        #expect(isKept())
    }

    /// Settings written by one thread while another's keys come in: every press has its release, in order.
    @Test func settingsChangedWhileKeysComeInLoseNothing() async {
        let queue = DispatchQueue(label: "HotkeyDeskTests.main")
        let heard = Heard()
        let desk = HotkeyDesk(queue: queue)
        desk.receive = { heard.add($0) }
        desk.update { $0.hotkey = optionSpace }
        let count = 3000
        async let settings: Void = Task.detached {
            for index in 0..<count {
                desk.update {
                    $0.modeChordKeys = index.isMultiple(of: 2) ? [56, 60] : []
                    $0.swallowsEscape = index.isMultiple(of: 3)
                }
            }
        }.value
        async let keys: Bool = Task.detached {
            (0..<count).allSatisfy { index in
                let time = TimeInterval(index)
                let down = desk.key(KeyEvent(.down, space, flags: optionFlag, at: time)) { _ in true }
                let up = desk.key(KeyEvent(.up, space, at: time + 0.5)) { _ in true }
                return down.isSwallowed && up.isSwallowed
            }
        }.value
        _ = await settings
        #expect(await keys)
        queue.sync {}
        var wanted: [HotkeyEvent] = []
        for index in 0..<count {
            let pressed = TimeInterval(index)
            wanted.append(.press(pressed))
            wanted.append(.release(pressed + 0.5))
        }
        #expect(heard.events == wanted)
    }

    @Test func aRunLoopThreadDoesWhatItsAskedInOrder() {
        let thread = RunLoopThread(name: "HotkeyDeskTests")
        nonisolated(unsafe) var done: [Int] = []
        for index in 0..<100 { thread.perform { done.append(index) } }
        thread.performAndWait {
            #expect(CFEqual(CFRunLoopGetCurrent(), thread.runLoop))
            thread.performAndWait { done.append(100) } // asked from itself, it doesn't wait for itself
        }
        #expect(done == Array(0...100))
    }
}
