import Foundation
import Testing
@testable import TypelessCore

/// Random keys, clicks, settings and system events over `HotkeyReader` and `DictationSession` together, as the app joins
/// them: the event tap's thread reads the keys, and the main thread hears of it whenever it gets to it. What has to hold is
/// what docs/DESIGN.md promises of the hotkey and the session.
@Suite struct KeysRandomTests {
    @Test func aRecordingEndsAndNoKeyIsHalfSwallowed() {
        RandomRuns.check(6000) { random, steps in
            let desk = KeyDesk(random: random, steps: steps)
            return desk.run()
        }
    }

    /// The same, the keys read behind `HotkeyDesk`'s lock and told on a queue that is at times stuck.
    @Test func theSameThroughTheDesk() {
        RandomRuns.check(1500) { random, steps in
            let desk = KeyDesk(random: random, steps: steps, usesDesk: true)
            return desk.run()
        }
    }
}

private final class KeyDesk {
    private static let fn: Int64 = 63, escape: Int64 = 53, enter: Int64 = 36, letter: Int64 = 0
    private static let modifiers: [Int64] = [63, 54, 55, 56, 60, 58, 61, 59, 62]
    private static let keys: [Int64] = [49, 0, 53, 36, 18, 19, 29, 96, 105, 2, 9]
    private static let buttons: [Int64] = [MouseButton.middle, MouseButton.back, MouseButton.forward, 0x20000 + 0xC3]
    private static let thumb: Int64 = 0x20000 + 0xC3
    private static let own: [Int64: UInt64] = [56: 0x20002, 60: 0x20004, 59: 0x40001, 62: 0x42000, 58: 0x80020, 61: 0x80040,
                                               55: 0x100008, 54: 0x100010, 63: 0x800000]

    private var random: SeededRandom
    private let steps: Steps
    private var problem: String?
    private var now: TimeInterval = 1000

    // The keyboard, and what the app in front was let see of it.
    private var down: [Int64] = []
    private var seen: Set<Int64> = []
    /// Half of their press went by while the tap was off: nothing is said of the other half.
    private var halfLost: Set<Int64> = []
    private var tapIsOn = true

    // The reader, by itself or behind the desk.
    private var reader = HotkeyReader()
    private var untaken: [HotkeyReader.Told] = []
    private let desk: HotkeyDesk?
    private let queue = DispatchQueue(label: "KeysRandomTests.main")
    private var isStuck = false
    /// The key or button whose event is being read: what it tells of is that one's.
    private var starters: [Int64] = []

    // The app.
    private var session = DictationSession()
    private var hotkey = KeyChord(keyCode: 63, isModifierOnly: true)
    private var shortcuts = ShortcutMap()
    private var sendKey = SendKey.off
    private var suspended = false
    private var modes = [CustomMode(id: "a", name: "A", instruction: "x"), CustomMode(id: "b", name: "B", instruction: "y", isOn: false)]
    /// The dictation under way: its number, what it was started by and as, and since when.
    private var dictation = 0
    private var startedBy: Int64?
    private var began: TimeInterval = 0
    private var sendKeyPressed = false
    private var lockedMeanwhile = false
    private var results: [(dictation: Int, generation: Int)] = []
    private var stops: [(press: Int, at: TimeInterval)] = []

    init(random: SeededRandom, steps: Steps, usesDesk: Bool = false) {
        self.random = random
        self.steps = steps
        desk = usesDesk ? HotkeyDesk(queue: queue) : nil
        // On the queue, but never while this thread does anything: it waits for the queue, or has it stuck.
        desk?.receive = { [unowned self] in self.take($0) }
    }

    func run() -> String? {
        defer {
            if isStuck { queue.resume() }
            queue.sync {}
        }
        changeSettings(all: true)
        for _ in 0..<(5 + random.below(40)) {
            step()
            settle()
            if let problem { return problem }
        }
        finish()
        return problem
    }

    private func fail(_ what: String) { if problem == nil { problem = what } }

    // MARK: What happens

    private func step() {
        switch random.below(100) {
        case 0..<34: pressSomething()
        case 34..<58: if let key = down.isEmpty ? nil : random.pick(down) { release(key) }
        case 58..<62: if let key = down.last(where: { Self.keys.contains($0) }), key == down.last { repeats(key) }
        case 62..<74: now += random.pick([0.02, 0.1, 0.3, 0.45, 0.9, 1.3, 12])
        case 74..<82: takeIn(1 + random.below(3))
        case 82..<86: happens()
        case 86..<90: changeSettings(all: false)
        case 90..<93: suspend(!suspended)
        case 93..<96: outage()
        default: strayKey()
        }
    }

    private func pressSomething() {
        // Mostly what means something now.
        let meaningful = [hotkey] + shortcuts.chords.values.sorted { $0.keyCode < $1.keyCode }
        if random.chance(50) {
            press(random.pick(meaningful))
        } else {
            let key = random.pick(Self.modifiers + Self.keys + Self.buttons)
            if !down.contains(key) { press(key) }
        }
    }

    private func press(_ chord: KeyChord) {
        for (flag, key) in [(MacModifiers.control, Int64(59)), (MacModifiers.option, 58), (MacModifiers.shift, 56), (MacModifiers.command, 55)]
        where chord.modifiers & flag != 0 && !down.contains(key) { press(key) }
        if !down.contains(chord.keyCode) { press(chord.keyCode) }
    }

    private func press(_ key: Int64) {
        now += 0.01
        down.append(key)
        steps.note("\(stamp) press \(name(key))")
        send(key, isDown: true)
    }

    private func release(_ key: Int64) {
        now += 0.01
        down.removeAll { $0 == key }
        steps.note("\(stamp) release \(name(key))")
        send(key, isDown: false)
        // Let go of and pressed again while the taps were off, it's still the press from before to them.
        if halfLost.remove(key) != nil { seen.remove(key) }
    }

    private func repeats(_ key: Int64) {
        steps.note("\(stamp) \(name(key)) repeats")
        send(key, isDown: true, isRepeat: true)
    }

    /// A key another app sends, without the modifiers held.
    private func strayKey() {
        let key = random.pick([Int64(0), 9, 36])
        guard !down.contains(key) else { return }
        steps.note("\(stamp) another app sends \(name(key))")
        for kind in [KeyEvent.Kind.down, .up] {
            if tapIsOn { _ = read(KeyEvent(kind, key, flags: 0, at: now), by: key) }
        }
    }

    /// The taps are off for a moment, as after a wake; or for longer, when the permission goes.
    private func outage() {
        if tapIsOn {
            tapIsOn = false
            halfLost.formUnion(down)
            if random.chance(50) {
                steps.note("\(stamp) the taps are gone")
                let time = now
                act(by: -1) { $0.letGoOfEverything(now: time) }
            } else {
                steps.note("\(stamp) the taps are off")
            }
        } else {
            tapsAreBack()
        }
    }

    private func tapsAreBack() {
        steps.note("\(stamp) the taps are on again")
        tapIsOn = true
        halfLost.formUnion(down)
        let flags = flags(of: Set(down)), time = now, down = down
        act(by: -1) {
            $0.keysMissed(flags: flags, isKeyDown: { down.contains($0) }, now: time)
            $0.buttonsMissed(isButtonDown: { down.contains(MouseButton.code(number: $0)!) }, now: time)
        }
    }

    private func suspend(_ isOn: Bool) {
        suspended = isOn
        let buttons = isOn && random.chance(50)
        steps.note("\(stamp) a shortcut is \(isOn ? "being recorded\(buttons ? ", buttons too" : "")" : "recorded")")
        change {
            $0.isSuspended = isOn
            $0.recordsButtons = buttons
        }
    }

    /// As settings change: one of them, or all at launch. Never two things on the same keys, which Settings refuses.
    private func changeSettings(all: Bool) {
        let option = MacModifiers.option, control = MacModifiers.control, shift = MacModifiers.shift, command = MacModifiers.command
        if all || random.chance(40) {
            hotkey = random.pick([KeyChord(keyCode: 63, isModifierOnly: true), KeyChord(keyCode: 54, isModifierOnly: true),
                                  KeyChord(keyCode: 61, isModifierOnly: true), KeyChord(keyCode: 49, modifiers: option),
                                  KeyChord(keyCode: 96), KeyChord(keyCode: 2, modifiers: control | shift)])
        }
        if all || random.chance(40) {
            let choices: [(ShortcutAction, [KeyChord])] = [
                (.dictate, [KeyChord(keyCode: MouseButton.back), KeyChord(keyCode: Self.thumb), KeyChord(keyCode: 105), KeyChord(keyCode: 96, modifiers: shift)]),
                (.ask, [KeyChord(keyCode: 61, isModifierOnly: true), KeyChord(keyCode: 54, isModifierOnly: true), KeyChord(keyCode: 49, modifiers: control),
                        KeyChord(keyCode: MouseButton.middle)]),
                (.customMode1, [KeyChord(keyCode: 62, isModifierOnly: true), KeyChord(keyCode: 105, modifiers: option), KeyChord(keyCode: MouseButton.forward)]),
                (.customMode2, [KeyChord(keyCode: 60, isModifierOnly: true), KeyChord(keyCode: 0, modifiers: option)]),
                (.pasteLastDictation, [KeyChord(keyCode: 9, modifiers: control | command), KeyChord(keyCode: 19, modifiers: option)]),
            ]
            var chords: [ShortcutAction: KeyChord] = [:]
            for (action, chord) in choices where random.chance(50) { chords[action] = random.pick(chord) }
            shortcuts = ShortcutMap(chords)
        }
        let taken = shortcuts.chords.filter { $0.value == hotkey }.keys
        if let taken = taken.first { shortcuts = ShortcutMap(shortcuts.chords.filter { $0.key != taken }) }
        if all || random.chance(30) { sendKey = random.pick([.off, .enter, .shiftEnter, .commandEnter]) }
        if all || random.chance(20) { modes[0].isOn.toggle() }

        var chords = ModeChords<RecordingMode>()
        let own = hotkey.isModifierOnly ? hotkey.keyCode : nil
        let translation: TranslationChord? = random.chance(60) ? random.pick(TranslationChord.allCases) : nil
        translation?.keyCodes(excludingHotkey: own).forEach { chords.register($0, mode: .translate) }
        if random.chance(40) {
            SelectionCommand.chordKeys(command: random.pick(TranslationChord.allCases), translation: translation, excludingHotkey: own)
                .forEach { chords.register($0, mode: .command) }
        }
        session.chords = chords
        let digits = ModeDigits.offered(isOn: true, modes: modes)
        session.digitsHoldStop = digits && ModeDigits.handsFreeModifiers(hotkey.modifiers, isModifierOnly: hotkey.isModifierOnly, shift: shift) == nil
        steps.note("\(stamp) settings: dictate with \(name(hotkey)), \(shortcuts.chords.map { "\($0.key.rawValue) \(name($0.value))" }.sorted()), "
                   + "chords \(chords.keys.sorted().map(name)), digits \(digits), send key \(sendKey.rawValue)")
        change { [hotkey, shortcuts] in
            if $0.hotkey != hotkey { $0.hotkey = hotkey }
            $0.shortcuts = shortcuts
            $0.modeChordKeys = chords.keys
            $0.modeDigitsOffered = digits
        }
        publish()
    }

    /// What doesn't come from a key.
    private func happens() {
        let seconds = now - began
        switch random.below(9) {
        case 0: note("the capsule's ↑"); carryOut(session.finishRequested())
        case 1: note("the capsule's ✕"); carryOut(session.escape(recordedSeconds: seconds))
        case 2, 3:
            note("the screen locks")
            if session.phase == .processing { lockedMeanwhile = true }
            carryOut(session.locked(recordedSeconds: seconds))
            if session.phase == .recording { fail("the microphone is open on the lock screen") }
        case 4: note("unlocked"); _ = session.unlocked()
        case 5: note("a link starts a dictation"); start(session.startRequested(), by: nil, as: .dictation, handsFree: true)
        case 6: note("the panel asks"); start(session.askRequested(), by: nil, as: .ask, handsFree: true)
        case 7:
            guard session.phase == .idle else { return }
            note("a dictation from History runs again")
            session.retrying(paste: false, mode: .dictation)
            newDictation()
        default: note("paste last"); _ = session.beginPasteLast()
        }
        publish()
    }

    // MARK: The taps' thread

    private func send(_ key: Int64, isDown: Bool, isRepeat: Bool = false) {
        let flags = flags(of: Set(down))
        if MouseButton.isMouse(key) { return click(key, isDown: isDown, flags: flags) }
        guard tapIsOn else { return pass(key, isDown: isDown, isRepeat: isRepeat, checked: false) }
        let kind: KeyEvent.Kind = Self.modifiers.contains(key) ? .modifier : isDown ? .down : .up
        // The next press of a key between dictations, with the main thread up to date: only a shortcut may be kept.
        let isTheApps = isDown && !isRepeat && kind == .down && isIdle && !isShortcut(key)
        let (swallowed, passed) = read(KeyEvent(kind, key, flags: flags, isRepeat: isRepeat, at: now), by: key)
        if swallowed {
            if isTheApps { fail("\(name(key)) is kept from the app in front between dictations") }
            if !isDown, seen.contains(key), !halfLost.contains(key) { fail("the app in front never sees \(name(key)) let go of") }
            return
        }
        pass(key, isDown: isDown, isRepeat: isRepeat, checked: true)
        guard halfLost.isEmpty else { return }
        let expected = self.flags(of: seen)
        if passed != expected { fail("the app in front sees flags \(String(passed, radix: 16)) with \(name(key)), not \(String(expected, radix: 16))") }
    }

    private func click(_ button: Int64, isDown: Bool, flags: UInt64) {
        let time = now
        if button == Self.thumb {
            return act(by: button) { _ = $0.button(button, down: isDown, from: .logitech, flags: flags, at: time) }
        }
        guard tapIsOn, desk?.wants.buttons ?? reader.wantsButtons else { return pass(button, isDown: isDown, isRepeat: false, checked: false) }
        var swallowed = false
        act(by: button) { swallowed = $0.button(button, down: isDown, from: .system, flags: flags, at: time) }
        if !swallowed { return pass(button, isDown: isDown, isRepeat: false, checked: true) }
        if !isDown, seen.contains(button), !halfLost.contains(button) { fail("the app in front never sees \(name(button)) let go of") }
    }

    /// The app in front gets it.
    private func pass(_ key: Int64, isDown: Bool, isRepeat: Bool, checked: Bool) {
        if checked, !halfLost.contains(key), !isDown || isRepeat, !seen.contains(key) {
            fail("the app in front gets half a press of \(name(key))")
        }
        if isDown { seen.insert(key) } else { seen.remove(key) }
    }

    private func read(_ event: KeyEvent, by key: Int64) -> (swallowed: Bool, flags: UInt64) {
        var swallowed = false
        var flags = event.flags
        let down = down
        act(by: key) {
            swallowed = $0.key(event) { down.contains($0) }
            flags = $0.flags(event.flags) ?? event.flags
        }
        return (swallowed, flags)
    }

    private func act(by key: Int64, _ body: (inout HotkeyReader) -> Void) {
        // Stuck meanwhile, or the queue could hear of it before this thread has noted whose it is.
        if desk != nil, !isStuck { queue.suspend() }
        let before = reading { $0.waiting.last?.number ?? -1 }
        change(body)
        let last = reading { $0.waiting.last?.number ?? -1 }
        if last > before { while starters.count <= last { starters.append(key) } }
        if desk != nil, !isStuck {
            queue.resume()
            queue.sync {}
        }
    }

    private func reading<T>(_ body: (HotkeyReader) -> T) -> T { desk.map { $0.update { body($0) } } ?? body(reader) }

    private func change(_ body: (inout HotkeyReader) -> Void) {
        if let desk {
            desk.update(body)
            return
        }
        body(&reader)
        untaken += reader.takeNew()
        _ = reader.takeNotes()
    }

    // MARK: The main thread

    /// It gets to some of what it was told.
    private func takeIn(_ count: Int) {
        if desk != nil {
            isStuck.toggle()
            steps.note("\(stamp) the main thread is \(isStuck ? "stuck" : "free again")")
            if isStuck { return queue.suspend() }
            queue.resume()
            queue.sync {}
            return
        }
        for _ in 0..<min(count, untaken.count) {
            let told = untaken.removeFirst()
            guard reader.waiting.contains(told) else { continue }
            take(told.event, number: told.number)
            reader.had(told)
        }
    }

    private func take(_ event: HotkeyEvent) {
        // By the desk, which doesn't say its number: the one it waits for longest.
        take(event, number: reading { $0.waiting.first { $0.event == event }?.number ?? 0 })
    }

    private func take(_ event: HotkeyEvent, number: Int) {
        steps.note("\(stamp)   told \(event)")
        let key = starters.indices.contains(number) ? starters[number] : nil
        switch event {
        case let .press(time):
            start(session.hotkeyDown(), by: key, as: .dictation, at: time)
            if let press = session.waitingStop { stops.append((press, now + DictationSession.stopHoldLimit)) }
        case let .release(time): carryOut(session.hotkeyUp(at: time))
        case let .otherKey(key, time): carryOut(session.otherKey(key, at: time))
        case .escape: carryOut(session.escape(recordedSeconds: now - began))
        case .sendKey:
            let effects = session.sendKeyDown(sendKey)
            if !effects.isEmpty { sendKeyPressed = true }
            carryOut(effects)
        case let .action(action): carryOut(session.actionPressed(action))
        case let .askPress(time): start(session.askDown(), by: key, as: .ask, at: time)
        case let .askRelease(time): carryOut(session.askUp(at: time))
        case let .askOtherKey(time): carryOut(session.askOtherKey(at: time))
        case let .modePress(slot, time):
            guard modes[slot - 1].isOn else { return }
            start(session.modeDown(slot), by: key, as: .custom, at: time)
        case let .modeRelease(slot, _): carryOut(session.modeUp(slot))
        case let .modeOtherKey(slot, time): carryOut(session.modeOtherKey(slot, at: time))
        case let .modeDigit(digit, _): carryOut(session.digitDown(digit, modes: modes))
        case .recorded: break
        }
        publish()
    }

    private func start(_ effects: [SessionEffect], by key: Int64?, as mode: RecordingMode, at time: TimeInterval? = nil, handsFree: Bool = false) {
        guard effects.contains(.startRecording) else { return carryOut(effects) }
        if random.chance(5) { return note("the microphone can't be opened") }
        session.began(pressedAt: time ?? now)
        newDictation()
        startedBy = key
        began = now
        if session.mode != mode { fail("a recording for \(mode) is one for \(session.mode)") }
        if session.handsFree != handsFree { fail("a recording starts hands-free \(session.handsFree)") }
        if !session.deliversByPaste || session.sendKey != .off { fail("the last dictation's delivery is the new one's") }
    }

    private func newDictation() {
        dictation += 1
        startedBy = nil
        sendKeyPressed = false
        lockedMeanwhile = false
        results.append((dictation, session.generation))
    }

    private func carryOut(_ effects: [SessionEffect]) {
        for effect in effects {
            steps.note("\(stamp)   \(effect.name)")
            switch effect {
            case .startRecording: fail("a recording starts out of nothing")
            case .finishRecording:
                guard session.phase == .recording else { fail("finished twice"); return }
                if DictationSession.isAccidental(recordedSeconds: now - began) { session.ended() } else { session.processing() }
            case let .switchMode(mode): session.switched(to: mode)
            case let .runMode(id): session.switched(to: .dictation, ownMode: id)
            case .cancel, .keepCancelled: session.ended()
            case .stopPressed, .stopTakenBack, .pasteLastDropped, .perform: break
            }
        }
    }

    /// What the app says of its session at every change.
    private func publish() {
        let run = session.digitRun, recording = session.phase == .recording, busy = session.phase != .idle
        change { [sendKey] in
            $0.dictationRun = run
            $0.recordingSendKey = recording ? sendKey : .off
            $0.sendKey = sendKey
            $0.swallowsEscape = busy
        }
    }

    /// What comes by itself: a press held on, and a text at any time.
    private func settle() {
        let due = stops.filter { $0.at <= now }
        stops.removeAll { $0.at <= now }
        for stop in due { carryOut(session.stopHeld(stop.press)) }
        if !results.isEmpty, random.chance(10) { arrive(results.remove(at: random.below(results.count))) }
        publish()
        check()
    }

    private func arrive(_ result: (dictation: Int, generation: Int)) {
        guard session.isCurrent(result.generation) else { return }
        guard result.dictation == dictation else { return fail("the text of dictation \(result.dictation) goes to \(dictation)") }
        guard session.phase == .processing else { results.append(result); return }
        note("its text is in")
        if lockedMeanwhile, session.deliversByPaste { fail("pasted though the screen was locked") }
        if (session.sendKey != .off) != sendKeyPressed { fail("sent \(session.sendKey.rawValue) though the send key was \(sendKeyPressed ? "" : "not ")pressed") }
        session.ended()
    }

    // MARK: What has to hold

    private var isUpToDate: Bool { desk == nil ? untaken.isEmpty : !isStuck }

    /// Nothing is under way, and nothing held could be about one.
    private var isIdle: Bool {
        isUpToDate && session.phase == .idle && session.digitRun == .idle && !(desk?.wants.mouse ?? reader.wantsMouse)
    }

    private func isShortcut(_ key: Int64) -> Bool { key == hotkey.keyCode || shortcuts.chords.values.contains { $0.keyCode == key } }

    private func check() {
        guard isUpToDate, tapIsOn else { return }
        if session.phase == .recording, !session.handsFree, let startedBy, !down.contains(startedBy) {
            fail("the recording goes on though \(name(startedBy)) was let go of")
        }
    }

    /// Everything is let go of, and the main thread gets to it all: what's then still recording is hands-free and ends with
    /// one press, nothing is kept from the app in front any more, and every way to dictate works.
    private func finish() {
        note("— the end: everything let go of")
        if !tapIsOn { tapsAreBack() }
        for key in down.reversed() { release(key) }
        if suspended { suspend(false) }
        catchUp()
        if problem != nil { return }
        if session.phase == .recording {
            guard session.handsFree else { return fail("still recording with no key held") }
            tap(hotkey)
            if session.phase == .recording { return fail("a press doesn't end the hands-free recording") }
        }
        endDictation()
        if reading({ $0.wantsMouse }) { return fail("a modifier is still kept from the app in front") }
        for key in [Self.letter, Self.escape, Self.enter, 19, 49] where !isShortcut(key) {
            press(key)
            release(key)
            catchUp()
        }
        var ways = [(hotkey, "the hotkey", true)]
        ways += shortcuts.chords.sorted { $0.key.rawValue < $1.key.rawValue }.filter { $0.key.isHeld }
            .map { ($0.value, $0.key.rawValue, $0.key.customSlot.map { modes[$0 - 1].isOn } ?? true) }
        for (chord, what, works) in ways where works && problem == nil {
            // A modifier of this one may be a key of its own: then it's that one's press first.
            if overlaps(chord) { continue }
            let before = dictation
            press(chord)
            catchUp()
            let started = session.phase == .recording
            now += 1
            for key in down.reversed() { release(key) }
            catchUp()
            if !started, dictation == before, !microphoneFailed { return fail("\(what) does nothing") }
            if session.phase == .recording { return fail("\(what), let go of, doesn't end the recording") }
            endDictation()
        }
    }

    private var microphoneFailed: Bool { steps.lines.suffix(6).contains { $0.contains("can't be opened") } }

    /// Whether a modifier of `chord` is, on its own, another shortcut.
    private func overlaps(_ chord: KeyChord) -> Bool {
        ([hotkey] + shortcuts.chords.values).contains { other in
            other.isModifierOnly && chord.modifiers & (MacModifiers.keys[other.keyCode] ?? 0) != 0
        }
    }

    private func tap(_ chord: KeyChord) {
        press(chord)
        for key in down.reversed() { release(key) }
        catchUp()
        now += 1.1
        settle()
    }

    private func catchUp() {
        if desk != nil {
            if isStuck { takeIn(1) }
            queue.sync {}
        }
        while !untaken.isEmpty { takeIn(untaken.count) }
        check()
    }

    private func endDictation() {
        if session.phase != .idle { session.ended() }
        results = []
        publish()
        catchUp()
    }

    // MARK: Names

    private var stamp: String { String(format: "%.2f", now) }
    private func note(_ what: String) { steps.note("\(stamp) \(what)") }

    private func flags(of keys: Set<Int64>) -> UInt64 { keys.reduce(0) { $0 | (Self.own[$1] ?? 0) } }

    private func name(_ chord: KeyChord) -> String {
        [(MacModifiers.control, "⌃"), (MacModifiers.option, "⌥"), (MacModifiers.shift, "⇧"), (MacModifiers.command, "⌘")]
            .filter { chord.modifiers & $0.0 != 0 }.map(\.1).joined() + name(chord.keyCode)
    }

    private func name(_ key: Int64) -> String {
        let names: [Int64: String] = [63: "Fn", 54: "right ⌘", 55: "left ⌘", 56: "left ⇧", 60: "right ⇧", 58: "left ⌥", 61: "right ⌥", 59: "left ⌃",
                                      62: "right ⌃", 49: "Space", 0: "A", 53: "Esc", 36: "Return", 18: "1", 19: "2", 29: "0", 96: "F5", 105: "F13",
                                      2: "D", 9: "V", MouseButton.middle: "the middle button", MouseButton.back: "the back button",
                                      MouseButton.forward: "the forward button", Self.thumb: "the thumb button"]
        return names[key] ?? "#\(key)"
    }
}
