import AudioToolbox
import AVFoundation
import os
import TypelessCore

/// Captures the chosen microphone (or the system default) and delivers 16 kHz mono Int16 samples.
///
/// A fresh AVAudioEngine is built per recording, and the engine is rebuilt in place if the audio
/// route changes mid-recording (e.g. AirPods connect), so a long dictation keeps going. Only a real change rebuilds it
/// (see `CaptureRestartPolicy`): on a chosen input the engine reports one each time it starts.
///
/// While a call app runs Apple's voice processing, macOS hands other apps the built-in microphone's raw
/// capsules: three channels, about 30 dB quieter than usual. AVAudioConverter turns three channels into one
/// as pure silence, so those are averaged here first, and only then does `InputGain` lift the quiet signal back
/// to a speech level the pipeline doesn't skip as silence. Two-channel inputs are averaged too (the converter would
/// keep only the first channel, and an audio interface with the microphone on its second input would record
/// silence), but they and one-channel inputs (every microphone outside a call) get no gain at all.
///
/// Every touch of the engine happens on the recorder's own serial queue, never on the main thread (2.15.1). A sample
/// of a frozen 2.15.0 showed the main thread stuck for good inside `AVAudioEngine.inputNode` as a dictation started:
/// AVFAudio asked CoreAudio for the input's sub-devices over and over while an AirPods route was changing, and the
/// engine's own configuration-change handler waited on the lock it held. The hotkey's event tap ran on the main run
/// loop then, so the whole app, and typing on the Mac with it, stopped until it was killed. Now `start` waits at most
/// `startTimeout` for the queue and `stop` at most `stopTimeout` (`stop(then:)`, a dictation's, doesn't wait at all). A queue that doesn't answer in time is given up: the
/// recorder moves to a new queue, the stuck work tidies up after itself if it ever returns, and the start fails with
/// `RecorderError.notResponding`, which the capsule shows. This is the Windows recorder's design too (its capture runs
/// on its own thread, with a 5 s open and a 2 s stop).
final class AudioRecorder {
    /// Called on the audio thread, in order.
    var onSamples: (([Int16]) -> Void)?
    /// Called on the audio thread with the RMS (0…1) of each delivered block.
    var onLevel: ((Float) -> Void)?
    /// Called on the main thread when capture fails irrecoverably.
    var onFailure: ((Error) -> Void)?
    /// The input to use, by UID; nil means the system default.
    var deviceUID: String?
    /// What stands in for `deviceUID` while it isn't connected, newest first (see `MicrophoneChoice`); with none of these
    /// connected either, the system default.
    var standInUIDs: [String] = []
    /// Lift the quiet multi-channel input of a call (off for the diagnostic probe's raw measurement).
    var appliesGain = true
    /// The input the engine was pointed at: `deviceUID` when that was connected, else the one standing in for it; nil when
    /// it runs on the system default. Main thread.
    private(set) var openedDeviceUID: String?
    /// Running on the chosen input (or none was chosen), not on the default standing in for it.
    var isOnChosenDevice: Bool { deviceUID == nil || openedDeviceUID == deviceUID }

    /// How long `start` waits for the engine to open before giving up on it (Bluetooth inputs can take a second or two
    /// to switch profile, so not much less).
    static let startTimeout: TimeInterval = 4
    /// How long `stop` waits for the engine to stop.
    static let stopTimeout: TimeInterval = 1.5

    private struct InputRequest {
        let deviceUID: String?
        let standInUIDs: [String]
    }

    /// One running engine and what its tap needs. Built and torn down on `queue`; its `gain` is the audio thread's.
    private final class Capture {
        let engine: AVAudioEngine
        let converter: AVAudioConverter
        /// Mono at the input's rate, when the input has more than one channel (averaged here, see process).
        let mixFormat: AVAudioFormat?
        /// The input has more than two channels: a call's quiet raw capsules, which `gain` lifts.
        let liftsQuietInput: Bool
        let inputSampleRate: Double
        let inputChannels: AVAudioChannelCount
        let openedDeviceUID: String?
        /// The input that was asked for (the recorder's `deviceUID` and `standInUIDs` then), which a rebuild asks for again.
        let request: InputRequest
        var gain: InputGain
        var reportedGain = false
        var configObserver: NSObjectProtocol?

        init(engine: AVAudioEngine, converter: AVAudioConverter, mixFormat: AVAudioFormat?, liftsQuietInput: Bool,
             inputSampleRate: Double, inputChannels: AVAudioChannelCount, openedDeviceUID: String?,
             request: InputRequest, gain: InputGain) {
            self.engine = engine
            self.converter = converter
            self.mixFormat = mixFormat
            self.liftsQuietInput = liftsQuietInput
            self.inputSampleRate = inputSampleRate
            self.inputChannels = inputChannels
            self.openedDeviceUID = openedDeviceUID
            self.request = request
            self.gain = gain
        }
    }

    /// The serial queue every engine call runs on. Replaced when it stops answering (see the type's notes).
    private var queue: DispatchQueue {
        get { lock.withLock { currentQueue } }
        set { lock.withLock { currentQueue = newValue } }
    }
    private var currentQueue = AudioRecorder.makeQueue()
    /// The capture whose buffers are delivered; any other's (a stopped one, a rebuilt one's predecessor) are dropped.
    /// Read on the audio thread, so behind `lock`.
    private var current: Capture?
    /// Numbers the starts, and the ones given up on: an engine that opens after its start was given up never becomes the
    /// current one. Behind `lock`.
    private var attempt = 0
    /// Whether the running dictation gets the audio it should (see `beginWatch`), how many samples it got and when the
    /// last came. Behind `lock`.
    private var watch: CaptureWatch?
    private var delivered = 0
    private var lastBlock: TimeInterval?
    private let lock = NSLock()
    /// `queue` only.
    private var restartPolicy = CaptureRestartPolicy()
    /// What the pipeline takes: 16 kHz mono 16-bit, converted to directly from one channel (or two, once averaged).
    private static let int16Format = AVAudioFormat(
        commonFormat: .pcmFormatInt16,
        sampleRate: Double(AudioFormat.sampleRate),
        channels: 1,
        interleaved: true
    )!
    /// The converter's output for a mixed-down input: float, so the gain works before rounding to 16-bit.
    private static let floatFormat = AVAudioFormat(
        commonFormat: .pcmFormatFloat32,
        sampleRate: Double(AudioFormat.sampleRate),
        channels: 1,
        interleaved: false
    )!
    /// The gain last reached on a multi-channel input: a later recording in the same call starts there, so its first
    /// words are lifted too. Behind `learntGainLock` (written on the queues, read when building).
    private static var learntGain: Float = 20
    private static let learntGainLock = NSLock()
    private let log = Logger(subsystem: "local.opentypeless.app", category: "audio")
    /// Main thread.
    private(set) var isRecording = false
    /// What stands in for the microphone while OPENTYPELESS_TEST_AUDIO is set (see `TestAudioPlayer`). Main thread.
    private var testPlayer: TestAudioPlayer?
    /// A stop under way that nobody waits for (see `stop(then:)`). Main thread.
    private var stopping: Stopping?
    /// Asks the watch twice a second, only while a dictation records. Main thread.
    private var watchTimer: DispatchSourceTimer?

    private final class Stopping {
        let box: RunBox<Void>
        let finished: () -> Void

        init(box: RunBox<Void>, finished: @escaping () -> Void) {
            self.box = box
            self.finished = finished
        }
    }

    /// The gain currently applied (for diagnostics).
    var currentGain: Float { lock.withLock { current?.gain.gain } ?? 1 }
    /// The input's channel count (for diagnostics).
    var inputChannels: AVAudioChannelCount { lock.withLock { current?.inputChannels } ?? 0 }

    enum RecorderError: LocalizedError {
        case noInput
        case converter
        case unstable
        case notResponding

        var errorDescription: String? {
            switch self {
            case .noInput: return L("没有可用的麦克风", "No microphone available")
            case .converter: return L("无法创建音频格式转换器", "Couldn't create the audio converter")
            case .unstable: return L("麦克风反复断开，请换一个输入设备再试", "The microphone kept dropping out. Try another input")
            case .notResponding: return L("麦克风没有响应，macOS 的音频系统正忙，请稍后再试",
                                          "The microphone isn't responding. macOS audio is busy, try again in a moment")
            }
        }
    }

    // MARK: - Stuck queues

    /// Queues given up on that haven't come back yet, across every recorder (they all talk to the same coreaudiod).
    private static let stuck = StuckQueues()

    private final class StuckQueues: @unchecked Sendable {
        private let lock = NSLock()
        private var count = 0
        private var since: TimeInterval = 0

        /// Another start is worth trying: none is stuck, or the last one gave up a while ago and fewer than three
        /// threads are held (each stuck start keeps one).
        var allowsStart: Bool {
            lock.withLock { count == 0 || (count < 3 && ProcessInfo.processInfo.systemUptime - since > 10) }
        }
        func gaveUp() -> Int {
            lock.withLock { () -> Int in
                count += 1
                since = ProcessInfo.processInfo.systemUptime
                return count
            }
        }
        func cameBack() -> Int {
            lock.withLock { () -> Int in
                count = max(0, count - 1)
                return count
            }
        }
    }

    private static func makeQueue() -> DispatchQueue {
        DispatchQueue(label: "local.opentypeless.app.audio", qos: .userInitiated)
    }

    /// Runs `work` on `queue` and waits up to `timeout` for it. Nil when it didn't finish in time: the queue is then
    /// given up (the recorder moves to a new one) and `late` runs on the old queue with the result if `work` ever ends.
    private func run<T>(_ step: String, timeout: TimeInterval, _ work: @escaping () throws -> T,
                        late: @escaping (Result<T, Error>) -> Void) -> Result<T, Error>? {
        let box = RunBox<T>(step: step)
        submit(box, work, late: late)
        return wait(for: box, timeout: timeout)
    }

    /// The first half of `run`: `work` goes on the queue. `ended` is called there as it ends, unless it was given up on.
    private func submit<T>(_ box: RunBox<T>, _ work: @escaping () throws -> T, late: @escaping (Result<T, Error>) -> Void,
                           ended: (() -> Void)? = nil) {
        queue.async {
            let result = Result { try work() }
            let abandoned = box.lock.withLock { () -> Bool in
                box.result = result
                return box.abandoned
            }
            if abandoned {
                let waited = Int((ProcessInfo.processInfo.systemUptime - box.begun).rounded())
                let left = AudioRecorder.stuck.cameBack()
                AppLog.info("audio", "\(box.step) came back after \(waited) s (\(left) still stuck)")
                late(result)
            } else {
                box.done.signal()
                ended?()
            }
        }
    }

    /// The second half of `run`: waits for it, or gives it and its queue up. Once for each box.
    private func wait<T>(for box: RunBox<T>, timeout: TimeInterval) -> Result<T, Error>? {
        let finished = AppLog.during(box.step) { box.done.wait(timeout: .now() + timeout) == .success }
        if finished { return box.lock.withLock { () -> Result<T, Error>? in box.result } }
        // It may have finished between the timeout and here. Counted as stuck under the same lock the work takes when
        // it ends, so a late return is always counted back after the give-up.
        var held = 0
        let result = box.lock.withLock { () -> Result<T, Error>? in
            if box.result == nil {
                box.abandoned = true
                held = AudioRecorder.stuck.gaveUp()
            }
            return box.result
        }
        if let result { return result }
        queue = AudioRecorder.makeQueue()
        let waited = Int(((ProcessInfo.processInfo.systemUptime - box.begun) * 1000).rounded())
        AppLog.info("audio", "\(box.step) not answering after \(waited) ms: gave up on it (\(held) stuck)")
        return nil
    }

    // MARK: - Start and stop (main thread)

    func start() throws {
        guard !isRecording else { return }
        // A stop still under way ends first, or is given up on as it always was: its engine and the new one never overlap.
        if let stopping {
            settle(stopping, waiting: max(0, AudioRecorder.stopTimeout - (ProcessInfo.processInfo.systemUptime - stopping.box.begun)))
        }
        if let path = TestAudioPlayer.path {
            let player = try TestAudioPlayer(path: path)
            player.start(onSamples: { [weak self] samples in
                self?.onSamples?(samples)
                self?.onLevel?(AudioLevel.rms(samples))
            }, onLost: { [weak self] in
                DispatchQueue.main.async {
                    guard let self, self.testPlayer === player else { return }
                    self.testPlayer = nil
                    self.isRecording = false
                    self.onFailure?(RecorderError.noInput)
                }
            })
            testPlayer = player
            isRecording = true
            return
        }
        guard AudioRecorder.stuck.allowsStart else {
            AppLog.info("audio", "start refused: an earlier start is still stuck")
            throw RecorderError.notResponding
        }
        let request = InputRequest(deviceUID: deviceUID, standInUIDs: standInUIDs)
        let attempt = lock.withLock { () -> Int in
            self.attempt += 1
            return self.attempt
        }
        let begun = ProcessInfo.processInfo.systemUptime
        let outcome = run("audio.start", timeout: AudioRecorder.startTimeout, { [self] () throws -> Capture in
            restartPolicy.reset()
            let capture = try build(request)
            // The current one from here on, still on this queue: a route change as the engine started (a Bluetooth headset
            // switching profile) is handled next on it, and finding no current capture it would be taken for a stopped
            // one's and left alone, with the engine stopped and nothing recorded.
            lock.withLock { if self.attempt == attempt { current = capture } }
            return capture
        }, late: { [weak self] result in
            // Opened after all, but nobody waits for it any more.
            if case let .success(capture) = result { self?.teardown(capture) }
        })
        switch outcome {
        case .none:
            lock.withLock {
                self.attempt += 1
                current = nil
            }
            throw RecorderError.notResponding
        case let .failure(error)?:
            AppLog.info("audio", "start failed: \(AudioRecorder.describe(error))")
            throw error
        case let .success(capture)?:
            openedDeviceUID = capture.openedDeviceUID
            isRecording = true
            let ms = Int(((ProcessInfo.processInfo.systemUptime - begun) * 1000).rounded())
            AppLog.info("audio", "started in \(ms) ms: \(capture.inputChannels) ch at \(Int(capture.inputSampleRate)) Hz, "
                        + (deviceUID == nil ? "default input" : capture.openedDeviceUID == nil ? "chosen input missing, default"
                            : capture.openedDeviceUID == deviceUID ? "chosen input" : "chosen input missing, one chosen before"))
        }
    }

    /// Stops, waiting up to `stopTimeout` for the engine. Nothing is delivered from here on: what the engine still holds
    /// is dropped (see `process`), so whoever wants the last of it waits for that before stopping.
    func stop() {
        guard let capture = takeCapture() else { return }
        let outcome = run("audio.stop", timeout: AudioRecorder.stopTimeout, { [self] in teardown(capture) }, late: { _ in })
        if outcome == nil { AppLog.info("audio", "stop not answering: left to finish on its own") }
    }

    /// Stops without waiting: a microphone that was cold can hold its engine's stop up for a second and more, and the
    /// text is waiting. `finished` is called on the main thread once the microphone is off, or was given up on after
    /// `stopTimeout`; before this returns when there's nothing to wait for, and before another `start` opens anything.
    func stop(then finished: @escaping () -> Void) {
        guard let capture = takeCapture() else { return finished() }
        let stopping = Stopping(box: RunBox(step: "audio.stop"), finished: finished)
        self.stopping = stopping
        submit(stopping.box, { [self] in teardown(capture) }, late: { _ in }, ended: { [weak self] in
            DispatchQueue.main.async { self?.settle(stopping, waiting: 0) }
        })
        DispatchQueue.main.asyncAfter(deadline: .now() + AudioRecorder.stopTimeout) { [weak self] in
            self?.settle(stopping, waiting: 0)
        }
    }

    /// Ends `stopping`, once: waits for it for what's left of its time, then says it's over.
    private func settle(_ stopping: Stopping, waiting: TimeInterval) {
        guard self.stopping === stopping else { return }
        self.stopping = nil
        if wait(for: stopping.box, timeout: waiting) == nil { AppLog.info("audio", "stop not answering: left to finish on its own") }
        stopping.finished()
    }

    /// Recording ends here: no buffer is delivered any more. The capture still to be torn down, if there is one.
    private func takeCapture() -> Capture? {
        guard isRecording else { return nil }
        isRecording = false
        if let player = testPlayer {
            testPlayer = nil
            player.stop()
            return nil
        }
        openedDeviceUID = nil
        return lock.withLock { () -> Capture? in
            defer { current = nil }
            return current
        }
    }

    // MARK: - Whether everything arrives (main thread)

    /// A dictation records from now on: whether the microphone delivers what it should is looked at twice a second until
    /// `endWatch` (see `CaptureWatch`), and a microphone that doesn't is opened again, once.
    func beginWatch() {
        _ = endWatch()
        guard isRecording, testPlayer == nil else { return }
        lock.withLock {
            watch = CaptureWatch(at: ProcessInfo.processInfo.systemUptime)
            delivered = 0
            lastBlock = nil
        }
        // On the recorder's queue, so it never looks while the engine is being rebuilt.
        let timer = DispatchSource.makeTimerSource(queue: queue)
        timer.schedule(deadline: .now() + 0.5, repeating: 0.5, leeway: .milliseconds(100))
        timer.setEventHandler { [weak self] in self?.checkCapture() }
        timer.resume()
        watchTimer = timer
    }

    /// The dictation has its audio. True when the microphone dropped some of it and opening it again hadn't helped by now.
    func endWatch() -> Bool {
        watchTimer?.cancel()
        watchTimer = nil
        return lock.withLock { () -> Bool in
            defer { watch = nil }
            return watch?.missesSome(lastBlock: lastBlock) ?? false
        }
    }

    // MARK: - On the queue

    /// Builds and starts an engine on the input (on `queue`).
    private func build(_ request: InputRequest) throws -> Capture {
        let engine = AVAudioEngine()
        let input = engine.inputNode
        var openedDeviceUID: String?
        if let device = Microphones.connected(chosen: request.deviceUID, standIns: request.standInUIDs), let unit = input.audioUnit {
            // Point the engine's input unit at the chosen device (or what stands in for it) before reading its format.
            var deviceID = device.id
            let status = AudioUnitSetProperty(unit, kAudioOutputUnitProperty_CurrentDevice, kAudioUnitScope_Global, 0,
                                              &deviceID, UInt32(MemoryLayout<AudioDeviceID>.size))
            if status == noErr { openedDeviceUID = device.uid }
        }
        let inputFormat = input.outputFormat(forBus: 0)
        guard inputFormat.sampleRate > 0, inputFormat.channelCount > 0 else { throw RecorderError.noInput }
        // One channel converts as it always has; more are averaged to mono first (see process), and only a call's three or
        // more come out as float, for the gain.
        let mixFormat = inputFormat.channelCount > 1
            ? AVAudioFormat(commonFormat: .pcmFormatFloat32, sampleRate: inputFormat.sampleRate, channels: 1, interleaved: false)
            : nil
        let liftsQuietInput = inputFormat.channelCount > 2
        guard let converter = AVAudioConverter(from: mixFormat ?? inputFormat,
                                               to: liftsQuietInput ? AudioRecorder.floatFormat : AudioRecorder.int16Format) else {
            throw RecorderError.converter
        }
        let learnt = AudioRecorder.learntGainLock.withLock { AudioRecorder.learntGain }
        let capture = Capture(engine: engine, converter: converter, mixFormat: mixFormat, liftsQuietInput: liftsQuietInput,
                              inputSampleRate: inputFormat.sampleRate, inputChannels: inputFormat.channelCount,
                              openedDeviceUID: openedDeviceUID, request: request, gain: InputGain(initialGain: liftsQuietInput ? learnt : 1))
        log.debug("capture started: \(inputFormat.channelCount, privacy: .public) ch at \(inputFormat.sampleRate, privacy: .public) Hz")

        // The tap holds its capture (and so the engine that holds the tap) until `teardown` removes it.
        input.installTap(onBus: 0, bufferSize: 2048, format: inputFormat) { [weak self, capture] buffer, _ in
            self?.process(buffer, capture)
        }
        // Posted on AVFAudio's own queue; handled on ours, never on the main thread (whose wait on the engine's lock
        // is what froze 2.15.0).
        capture.configObserver = NotificationCenter.default.addObserver(
            forName: .AVAudioEngineConfigurationChange, object: engine, queue: nil
        ) { [weak self, weak capture] _ in
            guard let self, let capture else { return }
            let queue = self.queue
            queue.async { self.handleConfigurationChange(capture) }
        }

        engine.prepare()
        do {
            try engine.start()
        } catch {
            teardown(capture)
            throw error
        }
        return capture
    }

    /// Stops an engine and removes its tap (on a queue).
    private func teardown(_ capture: Capture) {
        if capture.liftsQuietInput, capture.gain.gain > 1 {
            let gain = capture.gain.gain
            AudioRecorder.learntGainLock.withLock { AudioRecorder.learntGain = gain }
        }
        if let observer = capture.configObserver { NotificationCenter.default.removeObserver(observer) }
        capture.configObserver = nil
        capture.engine.inputNode.removeTap(onBus: 0)
        capture.engine.stop()
    }

    /// The route changed under a running capture (on `queue`).
    private func handleConfigurationChange(_ capture: Capture) {
        guard lock.withLock({ current === capture }) else { return }
        let input = capture.engine.inputNode
        let format = input.outputFormat(forBus: 0)
        let decision = restartPolicy.decide(
            isRunning: capture.engine.isRunning,
            onExpectedInput: isOnExpectedInput(input, openedDeviceUID: capture.openedDeviceUID),
            sameFormat: format.sampleRate == capture.inputSampleRate && format.channelCount == capture.inputChannels,
            now: ProcessInfo.processInfo.systemUptime
        )
        log.debug("configuration changed: \(String(describing: decision), privacy: .public)")
        switch decision {
        case .keep:
            return
        case .rebuild:
            AppLog.info("audio", "route changed: rebuilding")
            rebuild(capture)
        case .giveUp:
            AppLog.info("audio", "route kept changing: gave up")
            teardown(capture)
            fail(capture, with: RecorderError.unstable)
        }
    }

    /// Opens the input again in `capture`'s place (on `queue`).
    private func rebuild(_ capture: Capture) {
        teardown(capture)
        do {
            let rebuilt = try build(capture.request)
            // Stopped meanwhile: this one isn't wanted either.
            let wanted = lock.withLock { () -> Bool in
                guard current === capture else { return false }
                current = rebuilt
                watch?.restart(at: ProcessInfo.processInfo.systemUptime)
                return true
            }
            if wanted {
                DispatchQueue.main.async { [weak self] in
                    guard let self, self.lock.withLock({ self.current === rebuilt }) else { return }
                    self.openedDeviceUID = rebuilt.openedDeviceUID
                }
            } else {
                teardown(rebuilt)
            }
        } catch {
            AppLog.info("audio", "rebuild failed: \(AudioRecorder.describe(error))")
            fail(capture, with: error)
        }
    }

    /// The watch's turn (on `queue`): see `beginWatch`.
    private func checkCapture() {
        let now = ProcessInfo.processInfo.systemUptime
        let (verdict, capture) = lock.withLock { () -> (CaptureWatch.Verdict, Capture?) in
            guard current != nil else { return (.fine, nil) }
            return (watch?.check(at: now, samples: delivered, lastBlock: lastBlock) ?? .fine, current)
        }
        guard let capture else { return }
        switch verdict {
        case .fine:
            break
        case .reopen:
            AppLog.info("audio", "the microphone isn't delivering what it should: opening it again")
            rebuild(capture)
        case .incomplete:
            AppLog.info("audio", "the microphone still isn't delivering what it should")
        }
    }

    /// Capture can't go on: the recorder stops and says so on the main thread, unless it was stopped meanwhile.
    private func fail(_ capture: Capture, with error: Error) {
        guard lock.withLock({ () -> Bool in
            guard current === capture else { return false }
            current = nil
            return true
        }) else { return }
        DispatchQueue.main.async { [weak self] in
            guard let self, self.isRecording else { return }
            self.isRecording = false
            self.openedDeviceUID = nil
            self.onFailure?(error)
        }
    }

    /// The engine's input unit is still on the device it was opened on: the chosen one, or the system default.
    private func isOnExpectedInput(_ input: AVAudioInputNode, openedDeviceUID: String?) -> Bool {
        let expected = openedDeviceUID == nil ? Microphones.defaultInputID : openedDeviceUID.flatMap(Microphones.deviceID(uid:))
        guard let expected, let unit = input.audioUnit else { return false }
        var current = AudioDeviceID(0)
        var size = UInt32(MemoryLayout<AudioDeviceID>.size)
        guard AudioUnitGetProperty(unit, kAudioOutputUnitProperty_CurrentDevice, kAudioUnitScope_Global, 0,
                                   &current, &size) == noErr else { return false }
        return current == expected
    }

    /// An error's kind for the log, never its message text.
    private static func describe(_ error: Error) -> String {
        if let error = error as? RecorderError { return "\(error)" }
        let ns = error as NSError
        return "\(ns.domain) \(ns.code)"
    }

    // MARK: - On the audio thread

    private func process(_ input: AVAudioPCMBuffer, _ capture: Capture) {
        // A stopped or replaced capture's last buffers aren't delivered.
        guard lock.withLock({ current === capture }) else { return }
        let converter = capture.converter
        let buffer: AVAudioPCMBuffer
        if let mixFormat = capture.mixFormat {
            guard let mono = AudioRecorder.average(input, into: mixFormat) else { return }
            buffer = mono
        } else {
            buffer = input
        }
        let ratio = converter.outputFormat.sampleRate / buffer.format.sampleRate
        let capacity = AVAudioFrameCount(Double(buffer.frameLength) * ratio) + 32
        guard let output = AVAudioPCMBuffer(pcmFormat: converter.outputFormat, frameCapacity: capacity) else { return }

        var consumed = false
        var error: NSError?
        converter.convert(to: output, error: &error) { _, status in
            if consumed {
                status.pointee = .noDataNow
                return nil
            }
            consumed = true
            status.pointee = .haveData
            return buffer
        }
        guard error == nil, output.frameLength > 0 else { return }
        let count = Int(output.frameLength)
        let samples: [Int16]
        if let channel = output.int16ChannelData {
            samples = Array(UnsafeBufferPointer(start: channel[0], count: count))
        } else if let channel = output.floatChannelData {
            // A mixed-down call microphone: lift it, then round to 16-bit.
            var floats = Array(UnsafeBufferPointer(start: channel[0], count: count))
            if appliesGain {
                capture.gain.process(&floats)
                if !capture.reportedGain, capture.gain.gain >= 4 {
                    capture.reportedGain = true
                    let gain = capture.gain.gain
                    log.debug("quiet input: applying \(Int(20 * log10(gain)), privacy: .public) dB of gain")
                }
            }
            samples = floats.map { Int16((max(-1, min(1, $0)) * 32767).rounded()) }
        } else {
            return
        }
        lock.withLock {
            delivered += samples.count
            lastBlock = ProcessInfo.processInfo.systemUptime
        }
        onSamples?(samples)
        onLevel?(AudioLevel.rms(samples))
    }

    /// The average of all of the buffer's float channels, as one channel.
    static func average(_ buffer: AVAudioPCMBuffer, into format: AVAudioFormat) -> AVAudioPCMBuffer? {
        guard let input = buffer.floatChannelData,
              let mono = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: buffer.frameLength),
              let output = mono.floatChannelData?[0] else { return nil }
        let channels = Int(buffer.format.channelCount)
        let frames = Int(buffer.frameLength)
        let interleaved = buffer.format.isInterleaved
        let scale = 1 / Float(channels)
        for frame in 0..<frames {
            var sum: Float = 0
            for channel in 0..<channels {
                sum += interleaved ? input[0][frame * channels + channel] : input[channel][frame]
            }
            output[frame] = sum * scale
        }
        mono.frameLength = buffer.frameLength
        return mono
    }
}

/// What `AudioRecorder.run` hands between the queue and the waiting thread: the result, and whether the wait gave up.
private final class RunBox<T>: @unchecked Sendable {
    let step: String
    let begun = ProcessInfo.processInfo.systemUptime
    let done = DispatchSemaphore(value: 0)
    let lock = NSLock()
    var result: Result<T, Error>?
    var abandoned = false

    init(step: String) { self.step = step }
}

/// Developer aid and CI's soak (`SoakMeasure`): OPENTYPELESS_TEST_AUDIO=<16 kHz mono WAV> stands in for the microphone,
/// streamed from its start at speaking speed in 40 ms blocks at each recording, then silence, so the whole app can be run
/// end to end on a Mac without a usable microphone. OPENTYPELESS_TEST_AUDIO_LOST_AFTER=<seconds> makes it go away that far
/// in, as an unplugged microphone with nothing to go on with does. As on Windows (AudioRecorder.PlayTestAudio).
final class TestAudioPlayer: @unchecked Sendable {
    /// Read as each recording starts, so a measurement can change it between two.
    static var path: String? {
        guard let value = getenv("OPENTYPELESS_TEST_AUDIO") else { return nil }
        let path = String(cString: value)
        return path.isEmpty ? nil : path
    }

    /// The CPU time (seconds) the last player's thread used in all of its life: what delivering the audio costs.
    nonisolated(unsafe) static var lastThreadCPU: TimeInterval = 0

    private let samples: [Int16]
    private let lostAfter: TimeInterval?
    private let lock = NSLock()
    private var stopped = false
    private let done = DispatchSemaphore(value: 0)

    init(path: String) throws {
        guard let data = FileManager.default.contents(atPath: path), let samples = WAV.decodeSamples(data) else {
            throw AudioRecorder.RecorderError.noInput
        }
        self.samples = samples
        if let value = getenv("OPENTYPELESS_TEST_AUDIO_LOST_AFTER"), let seconds = Double(String(cString: value)), seconds > 0 {
            lostAfter = seconds
        } else {
            lostAfter = nil
        }
    }

    private var isStopped: Bool { lock.withLock { stopped } }

    /// Starts delivering on a thread of its own; `onLost` when the microphone goes away (OPENTYPELESS_TEST_AUDIO_LOST_AFTER).
    func start(onSamples: @escaping ([Int16]) -> Void, onLost: @escaping () -> Void) {
        let thread = Thread { [self] in
            defer {
                TestAudioPlayer.lastThreadCPU = ThreadCPU.current
                done.signal()
            }
            let block = 640
            let begun = ProcessInfo.processInfo.systemUptime
            var sent = 0
            while !isStopped {
                Thread.sleep(forTimeInterval: 0.01)
                let elapsed = ProcessInfo.processInfo.systemUptime - begun
                if let lostAfter, elapsed >= lostAfter {
                    onLost()
                    return
                }
                let due = Int(elapsed * Double(AudioFormat.sampleRate))
                while sent + block <= due {
                    let first = sent
                    onSamples((0..<block).map { first + $0 < samples.count ? samples[first + $0] : 0 })
                    sent += block
                }
            }
        }
        thread.name = "OpenTypeless test audio"
        thread.qualityOfService = .userInteractive
        thread.start()
    }

    /// Stops it; what it played has been delivered on return.
    func stop() {
        lock.withLock { stopped = true }
        _ = done.wait(timeout: .now() + 2)
    }
}

/// The calling thread's CPU time, for the measurements.
enum ThreadCPU {
    /// In seconds, user and system; 0 when the kernel doesn't say.
    static var current: TimeInterval {
        var time = timespec()
        guard clock_gettime(CLOCK_THREAD_CPUTIME_ID, &time) == 0 else { return 0 }
        return TimeInterval(time.tv_sec) + TimeInterval(time.tv_nsec) / 1_000_000_000
    }
}
