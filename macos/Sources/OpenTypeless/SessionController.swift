import AppKit
import os
import TypelessCore

/// Thread-safe running sample count (written on the audio thread, read on main).
private final class SampleCounter: @unchecked Sendable {
    private let lock = NSLock()
    private var count = 0
    func add(_ n: Int) { lock.withLock { count += n } }
    var samples: Int { lock.withLock { count } }
    var seconds: Double { AudioFormat.seconds(forSampleCount: samples) }
}

private extension PolishFallback {
    /// Why a translation couldn't be used, for History.
    var translationReason: String {
        switch self {
        case .truncated: return L("翻译被截断了", "the translation was cut off")
        case .answered: return L("模型回答了内容，没有翻译", "the model answered instead of translating")
        case .summarised: return L("翻译漏掉了太多内容", "the translation left too much out")
        case .untranslated: return L("结果不是目标语言", "it didn't come back in the target language")
        case .failed, .unrelated, .copied: return L("没有可用的翻译", "no usable translation came back")
        }
    }

    /// Why an edit of a selection couldn't be used, for History and the capsule.
    var commandReason: String {
        switch self {
        case .truncated: return L("改写被截断了", "the rewrite was cut off")
        case .answered: return L("模型回复了别的内容，没有改写", "the model replied instead of editing")
        default: return L("没有可用的改写", "no usable rewrite came back")
        }
    }
}

extension SelectionRefusal {
    /// What the capsule says when the selection can't be edited by voice.
    var message: String {
        switch self {
        case .noSelection:
            return L("没有选中文字：先选中要修改的文字，再按住听写快捷键说出怎么改",
                     "No text selected — select the text to change, then hold the dictation shortcut and say how")
        case .terminal: return L("终端里的文字不能用语音编辑", "Text in a terminal can't be edited by voice")
        case .secureField: return L("密码框不能用语音编辑", "Password fields can't be edited by voice")
        case .unreadableInEditor:
            return L("读不到这个编辑器里选中的文字", "Can't read the selection in this editor")
        case let .tooLong(count):
            return L("选中的文字太长（\(count) 字符，最多 \(SelectionCommand.maxCharacters)）",
                     "The selection is too long (\(count) characters; up to \(SelectionCommand.maxCharacters))")
        }
    }
}

extension SelectionCommand.ClipboardReason {
    /// Why an edit went to the clipboard instead of over the selection.
    var message: String {
        switch self {
        case .locked: return L("屏幕已锁定，改写后的文字已复制", "Screen locked — the edited text is on the clipboard")
        case .movedAway:
            return L("已切换到别的窗口，改写后的文字已复制", "You moved to another window — the edited text is on the clipboard")
        case .selectionChanged:
            return L("选中的文字变了，改写后的文字已复制", "The selection changed — the edited text is on the clipboard")
        case .notEditable:
            return L("这里不能粘贴，改写后的文字已复制", "Can't paste there — the edited text is on the clipboard")
        }
    }
}

/// Whether a clean-up request carried the text around the cursor (set as the requests go out, read on main), for History.
final class ContextSent: @unchecked Sendable {
    private let lock = NSLock()
    private var value = false
    func mark() { lock.withLock { value = true } }
    var isSet: Bool { lock.withLock { value } }
}

/// Orchestrates one dictation: hotkey → record → chunked STT → polish → paste. What each key, click and system event
/// does to it is `DictationSession`'s to decide (in TypelessCore, as in the Windows app, with shared test cases); this class
/// tells it what happened and carries out what it answers, with the microphone, the capsule, History and the paste.
@MainActor
final class SessionController: ObservableObject {
    typealias State = DictationSession.Phase

    /// The session's phase, for the views that watch it.
    @Published private(set) var state: State = .idle
    @Published private(set) var lastError: String?
    /// Where the dictation stands: whether one is recording or being processed, hands-free or held, in which mode,
    /// which one is current, and whether its text is pasted (see `DictationSession`).
    private var session = DictationSession() {
        didSet {
            if state != session.phase {
                state = session.phase
                keepAwake.follow(state)
            }
            let run = session.digitRun
            if run != digitRun {
                digitRun = run
                onDigitRun?(run)
            }
            // The capsule is the dictation's from now on, whatever redo it showed (WO-167).
            if session.phase != .idle, redoRuns.showsCapsule { redoRuns.capsuleTaken() }
        }
    }

    /// What the key tap is to know about the dictation, for the digits that pick a mode (WO-207, see `ModeDigits`), told
    /// at every change.
    var onDigitRun: ((ModeDigits.Run) -> Void)?
    private var digitRun: ModeDigits.Run = .idle

    let hud = HUDController()
    /// The card above the capsule that a question's answer streams into (WO-75, see `AskCommand`).
    let askCard = AskCardController()
    /// The questions asked one after another while the card showed (WO-88): Ask pressed while an answer is on the card
    /// asks a follow-up, which carries them (see `AskCommand.earlierTurns`). The first question's History ID names the
    /// conversation. It lives until the card goes for good or a dictation that isn't a question starts; a follow-up that
    /// ends with no answer leaves it as it was (WO-96, see `AskConversation.after`).
    private var askConversation: AskConversation?
    /// The conversation the question being recorded goes on, taken as it started (nil for a question of its own).
    private var askFollowsUp: AskConversation?
    private let editWatcher = EditWatcher()
    private let settings = AppSettings.shared
    private let history = HistoryStore.shared
    private let recorder = AudioRecorder()
    /// Receives every microphone sample; hands them to the running dictation, or keeps a pre-roll in between.
    private let sink = AudioSink()
    /// The input the running recorder was opened on (it may keep running between dictations when warm).
    private var openDeviceUID: String?
    /// Audio from before the key was pressed at the start of this dictation (only with a warm microphone).
    private var preRollSeconds: Double = 0
    /// On-device recognition shown above the capsule while recording, when Live preview is on.
    private var preview: LivePreview?
    /// Shows the on-device speech model's download in the capsule while recording (see `watchSpeechModel`).
    private var modelWatch: Task<Void, Never>?

    private var pipeline: TranscriptionPipeline?
    private var writer: WAVFileWriter?
    private var record: DictationRecord?
    /// The entry a retry under way runs on, as it was before: what Esc or a failure leaves in History (`DictationRecord.stopped`).
    private var retriedFrom: DictationRecord?
    /// A failed dictation being transcribed again by itself (see `recover`), while the session is idle: to everything else
    /// nothing is under way, and whatever the user starts makes it stop.
    private var recovery: (id: String, pipeline: TranscriptionPipeline?, task: Task<Void, Never>?)?
    var isRecovering: Bool { recovery != nil }
    /// Sends failed dictations again by themselves, once started (see `AutoRetry`).
    private(set) lazy var autoRetry = AutoRetrier(controller: self)
    /// Whether `id` is the dictation being recorded or processed right now, a retry included: History mustn't delete it,
    /// since the run's next save would write it back half-deleted (WO-79).
    func isWorking(on id: String) -> Bool { state != .idle && record?.id == id }
    /// What the running dictation goes by: the global settings with the profile of the app it was started in, taken once
    /// when it started (see DictationSettings).
    private var dictationSettings: DictationSettings?
    /// The settings of the last dictation a website had some for (WO-209), by its record's ID, in memory only: a retry right
    /// after it failed runs with them again. The record itself never says they were a website's, nor whose.
    /// `host`: the page it was started on, which must still be in front for Return to be pressed there.
    private var siteDictation: (recordID: String, host: String, settings: DictationSettings)?
    /// A digit picked the running recording's mode (WO-207), which a website's settings then leave alone.
    private var modePicked = false
    private var counter = SampleCounter()
    private var handsFree: Bool { session.handsFree }
    /// Whether the recording runs hands-free (a tap started it): the menu-bar panel then says to tap the key to finish.
    var isHandsFree: Bool { session.handsFree }
    /// The send key that ended this recording (see `SendKey`): pressed in the app once the text is pasted there, for this
    /// dictation only. Off unless it was pressed.
    private var sendKey: SendKey { session.sendKey }
    /// What the running recording is for; plain dictation at every start.
    var mode: RecordingMode { session.mode }
    /// Command mode: the selection being read (or read) when the chord was pressed, and where (see `readSelection`).
    /// Dropped with the recording, or when another chord switches it to another mode.
    private var selectionRead: Task<SelectionReading, Never>?

    /// What reading the selection found: where (nil when this app was in front), what, and how many clicks and keys had
    /// reached apps by the time it was read.
    private struct SelectionReading {
        let place: SelectedText.Place?
        let read: SelectionRead
        let mark: SelectedText.InputMark
    }
    /// The app last in front other than this one: where the menu-bar panel's "Paste last dictation" goes, should the
    /// click on the panel have brought this app forward.
    private var lastOtherApp: pid_t?
    /// Which dictation is current: bumped whenever one ends or is cancelled, so work still out for an earlier one (its
    /// paste, its Return, its reset) can tell it's no longer wanted and leaves the next dictation alone.
    private var generation: Int { session.generation }
    /// The app in front when the recording stopped, where the text is meant to go (for a retry, the app "Paste last
    /// dictation" was asked for in, or nil).
    private var pasteTarget: pid_t?
    /// Between the screen locking (or sleep) and unlocking: no warm microphone meanwhile.
    var isLocked: Bool { session.isLocked }
    /// Cancelled recordings still being transcribed in the background (see `keepCancelledRecording`). A retry from
    /// History takes the record over, and the background result is then dropped rather than written over the retry's.
    private var keptInBackground: Set<String> = []
    private var processingTask: Task<Void, Never>?
    private var maxDurationTimer: Timer?
    /// Says that the recording is about to end by itself, and takes that away again (see `RecordingLimit`).
    private var endsSoonTimer: Timer?
    /// Ends a hands-free dictation after the pause chosen in Recording & text (WO-115, see `SilenceStop`): fed from the
    /// sink's handler, under its lock; nil while the setting is Off and between dictations. The main thread only compares
    /// it, to know that what it hears from it is about this dictation.
    private var silenceWatch: SilenceWatch?
    /// Keeps the connections warm while recording (see `warmConnections`).
    private var warmTimer: Timer?
    private let preconnector = Preconnector()
    /// Silences the speakers while recording, when that's switched on.
    private let outputMute = OutputMute()
    private let keepAwake = KeepAwake()
    /// When the running recording began, for what the microphone should have delivered since (see `CaptureWatch.summary`).
    private var captureBegan: TimeInterval = 0
    /// Why a recording's text may not be all that was said (the microphone went away, or dropped some of it), and which
    /// recording's: said with its text, or after it, since the capsule goes on to the next phase at once.
    private var interruption: (recordID: String, message: String)?
    /// A clean-up started before the key was released, on the transcript a speculative tail gave.
    private var speculativePolish: SpeculativePolish?
    /// A mode's request started before the key was released (WO-144), on the transcript a speculative tail gave.
    private var speculativeMode: SpeculativeMode?
    /// Numbers the modes' requests started ahead of time, so a late failure is told from the one out now.
    private var modeSpeculations = 0
    /// WO-155: how many of the mode's requests this dictation started ahead of time (at most
    /// `CustomModes.speculationLimit`); reset as a recording starts, not by a mode switch.
    private var modeRequestsAhead = 0
    /// WO-165: the modes that have said, since the app started, that the backup answered for their own model.
    private var modeBackupNotices = ModeBackupNotices()
    /// Whether this dictation's log says already that no more start ahead of time (WO-155).
    private var modeRequestsAheadCapped = false
    /// WO-152: the recording whose mode takes a context (the selection or the clipboard), set as it starts; nil for any
    /// other, and for a retry or a redo, which send none.
    private var modeContextRecord: String?
    /// WO-152: the selection read as that recording started, for a mode that takes it (nil when there was none).
    private var modeSelectionRead: Task<String?, Never>?
    /// Counts those reads, so one that was given up doesn't answer for the next.
    private var modeSelectionReads = 0
    /// What `modeSelectionRead` found, once it's in (nil when there was none).
    private var modeSelection: String?
    /// WO-157: whether `modeSelectionRead` has finished, with or without text. Until then no request starts ahead of time
    /// (`CustomModes.speculates(contextReady:)`): one keyed without the selection would be dropped, and billed, at release.
    private var modeSelectionDone = false
    /// Whether this dictation's log says already that the request ahead of time waits for the selection (WO-157).
    private var modeSelectionWaitNoted = false
    /// WO-152: the clipboard's text, read once as the recording started (WO-157), for a mode that takes it (nil when it
    /// had none). Every pause and release use this one value.
    private var modeClipboard: String?
    /// A long dictation's settled parts, cleaned up while the speaker is still talking (see EarlyPolish).
    private var earlyPolish: EarlyPolish?
    /// Where the early clean-up's requests are built and sent (see `settledChanged`): a long dictation's request keys take
    /// a while to build, and the main thread draws the capsule meanwhile. Serial, so they're applied in order.
    private let earlyPolishQueue = DispatchQueue(label: "OpenTypeless.earlyPolish", qos: .userInitiated)
    /// How many settled transcripts were passed on to the early clean-up, numbering them (see `EarlyPolish.update`).
    private var settledCount = 0
    /// Clean-ups started ahead of time that finished but were then dropped because the speaker went on: they were billed too.
    private var discardedPolishes: [SegmentedPolishResult] = []
    /// The clean-up, translation or edit answers of the run being processed, kept as they come in (see `PolishLedger`), so
    /// that Esc (see `cancel`) counts them too; nil between runs.
    private var polishLedger: PolishLedger?
    /// The records whose run is accounted (see `account`): once per run, whichever way it ends first, Esc or the end of
    /// its processing. Never emptied: a recording's record ID is new, and a retry takes out only its own record's, so a
    /// cancelled run still winding down while the next one starts is never counted twice. One short string per
    /// dictation, for as long as the app runs.
    private var accountedRuns: Set<String> = []
    private var modelInfo: [String: APIClient.ModelInfo] = [:]
    /// Where `modelInfo` came from (address and key), when, and whether it's being fetched (see `refreshModelInfo`).
    private var modelInfoSource: String?
    private var modelInfoFetchedAt: Date?
    private var modelInfoLoading = false
    /// False when retrying from the history window, or once the screen locked: the result goes to the clipboard instead.
    private var deliverByPaste: Bool { session.deliversByPaste }
    /// Why `deliverByPaste` is false, for whether the text is also kept in the Scratchpad (see `ScratchpadCapture`).
    private var noPasteReason: ScratchpadCapture.Outcome { session.noPasteReason }
    /// The text around the cursor in the field being dictated into, read as recording started, for the clean-up to spell
    /// names by (see CursorContext); nil when that's off or there was none. Never saved.
    private var cursorContext: String?
    /// That read, while it's still under way.
    private var cursorRead: CursorContextRead?
    /// Whether this dictation's clean-up requests carried that text, for History. A new one for each dictation: work still
    /// out for an earlier one holds on to its own.
    private var contextSent = ContextSent()
    /// Audio and video files being transcribed into History, alongside (never instead of) dictating.
    private(set) lazy var files = FileTranscriber(controller: self)

    init() {
        // Watched from now on, so the first dictation already knows whether the network is down.
        NetworkStatus.shared.onChange { [preconnector, weak self] in
            preconnector.forget()
            Task { @MainActor in self?.autoRetry.networkChanged() }
        }
        editWatcher.onCorrections = { [weak self] corrections, quiet in
            guard let self, self.settings.learnFromEdits else { return }
            let added = self.settings.learn(corrections)
            self.note("learned from edits: \(corrections.map { "\($0.heard) → \($0.corrected)" }), new: \(added)")
            if !added.isEmpty, !quiet, self.state == .idle {
                self.hud.show(.learned(added.joined(separator: L("、", ", "))), autoHideAfter: 2.5)
            }
        }
        editWatcher.onEdit = { inserted, edited in StyleLearner.shared.recordEdit(inserted: inserted, edited: edited) }
        StyleLearner.shared.modelInfo = { [weak self] model in self?.modelInfo[model] }
        StyleLearner.shared.onSpendReminder = { [weak self] reminder in
            self?.hud.showWhenFree(.spending(reminder), autoHideAfter: 4)
        }
        // What's said and set stays only until the app quits, as long as the disk is full: said once, not for every file.
        AppDataWrites.onCantSave = { [weak self] in
            AppDataWrites.onCantSave = nil
            self?.hud.showWhenFree(.error(L("无法保存到磁盘，请检查剩余空间。", "Can't save to the disk. Check its free space.")), autoHideAfter: 4)
        }
        // The capsule's buttons: ✕ (and ■ while processing) is Esc for what the capsule shows, ↑ is letting go of the key.
        hud.model.onCancel = { [weak self] in self?.capsuleCancelled() }
        hud.model.onFinish = { [weak self] in self?.finishPressed() }
        hud.model.onChangeMicrophone = { [weak self] in self?.changeMicrophone() }
        hud.model.onShowCheck = { [weak self] id in self?.showCheck(id) }
        // The Ask card gone for good (✕, Esc, Insert, Copy, Scratchpad, the idle clock, a key or a click elsewhere): its
        // conversation ends with it (WO-96).
        askCard.onClosed = { [weak self] in
            guard let self else { return }
            self.askConversation = AskConversation.after(.cardClosed, conversation: self.askConversation)
        }
        recorder.onFailure = { [weak self] error in
            Task { @MainActor in
                self?.abort(message: L("录音中断：", "Recording interrupted: ") + error.localizedDescription)
            }
        }
        // Set once: while the microphone is kept warm the recorder runs between dictations too.
        recorder.onSamples = { [sink] samples in sink.deliver(samples) }
        recorder.onLevel = { [sink, hudModel = hud.model] level in
            guard sink.isRecording else { return }
            DispatchQueue.main.async { hudModel.push(level: level) }
        }
        // A warm recorder that fell back to the default input when the chosen one went away goes back to it once it's
        // plugged in again (the engine only follows the default on its own).
        Microphones.observeDeviceList { [weak self] in
            MainActor.assumeIsolated {
                self?.updateWarmMicrophone()
                self?.outputMute.devicesChanged()
            }
        }
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.willSleepNotification, object: nil,
                                                          queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.systemLocked("going to sleep") }
        }
        lastOtherApp = SessionController.otherApp(NSWorkspace.shared.frontmostApplication)
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didActivateApplicationNotification,
                                                          object: nil, queue: .main) { [weak self] note in
            let app = note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication
            MainActor.assumeIsolated {
                if let other = SessionController.otherApp(app) { self?.lastOtherApp = other }
            }
        }
        DistributedNotificationCenter.default().addObserver(forName: .init("com.apple.screenIsLocked"), object: nil,
                                                            queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.systemLocked("screen locked") }
        }
        DistributedNotificationCenter.default().addObserver(forName: .init("com.apple.screenIsUnlocked"), object: nil,
                                                            queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.systemUnlocked() }
        }
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didWakeNotification, object: nil,
                                                          queue: .main) { [weak self] _ in
            // Waking to the login screen is unlocked later, by the notification above; behind another user's session, by
            // the one below.
            MainActor.assumeIsolated {
                self?.preconnector.forget()
                if !SessionController.screenIsLocked, SessionController.isOnConsole { self?.systemUnlocked() }
            }
        }
        // Another user's session in front (fast user switching) is as good as the lock screen, which macOS needn't show or
        // tell of then: no microphone stays open behind it. Together with the lock's own notices it's the same lock twice.
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.sessionDidResignActiveNotification, object: nil,
                                                          queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.systemLocked("another user's session") }
        }
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.sessionDidBecomeActiveNotification, object: nil,
                                                          queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.sessionBack() }
        }
    }

    /// This user's session is back on the screen. Its lock screen, if it still shows, is unlocked later, with a notice of
    /// its own; looked at again a moment later, in case it was only just going and macOS says nothing of it.
    private func sessionBack() {
        guard SessionController.screenIsLocked else { return systemUnlocked() }
        DispatchQueue.main.asyncAfter(deadline: .now() + 2) { [weak self] in
            guard !SessionController.screenIsLocked, SessionController.isOnConsole else { return }
            self?.systemUnlocked()
        }
    }

    private var chosenDeviceUID: String? { settings.microphoneUID.isEmpty ? nil : settings.microphoneUID }

    /// The running dictation is still capturing: recording, or in the moment after the key is released while the last
    /// of the audio comes in (see `finishRecording`).
    private var isCapturing: Bool { writer != nil }

    /// With "Keep microphone ready" on, keeps the recorder running between dictations (on the chosen input), so a
    /// dictation starts at once and includes the moment before the key; otherwise lets it stop. Called at launch,
    /// when settings change, when a device is connected or disconnected, and after each dictation.
    func updateWarmMicrophone() {
        guard state == .idle else { return }
        if settings.keepMicrophoneWarm, Permissions.microphoneGranted, !isLocked {
            // Running on the right input, or on what stands in for the chosen one while that's disconnected.
            if recorder.isRecording, openDeviceUID == chosenDeviceUID,
               recorder.isOnChosenDevice
                || recorder.openedDeviceUID == Microphones.connected(chosen: chosenDeviceUID, standIns: settings.recentMicrophones)?.uid {
                return
            }
            recorder.stop()
            recorder.deviceUID = chosenDeviceUID
            recorder.standInUIDs = settings.recentMicrophones
            sink.end()
            do {
                try recorder.start()
                openDeviceUID = chosenDeviceUID
                note("microphone kept warm")
            } catch {
                note("couldn't keep the microphone warm: \(error.localizedDescription)")
            }
        } else if recorder.isRecording {
            recorder.stop()
            openDeviceUID = nil
            // Nor is what it heard last kept for the next dictation (from before the screen locked, say).
            sink.end()
        }
    }

    // MARK: - Hotkey events

    private let log = Logger(subsystem: "local.opentypeless.app", category: "session")
    private func note(_ text: String) { log.debug("\(text, privacy: .public)") }

    /// Does what the session decided, in order (see `SessionEffect`). `pressedAt`: when the hotkey went down, for a
    /// recording that starts. `reason`: why a "Paste last dictation" still waiting was dropped, for the log.
    private func carryOut(_ effects: [SessionEffect], pressedAt: TimeInterval = ProcessInfo.processInfo.systemUptime,
                          because reason: String = "") {
        for effect in effects {
            switch effect {
            case .startRecording: startRecording(pressedAt: pressedAt)
            case .finishRecording: finishRecording()
            case .stopPressed:
                stopPressedAt = ProcessInfo.processInfo.systemUptime
                pipeline?.stopPressed()
            case .stopTakenBack:
                stopPressedAt = nil
                pipeline?.stopTakenBack()
            case let .switchMode(newMode): switchMode(to: newMode)
            case let .runMode(id): runMode(id)
            case let .cancel(silently): cancel(silently: silently)
            case .keepCancelled: keepCancelledRecording()
            case .pasteLastDropped: note("paste last dictation dropped — \(reason)")
            case let .perform(action): run(action, shortcut: settings.shortcut(for: action))
            }
        }
    }

    /// How long the running recording is so far, without what the warm microphone heard before the key.
    private var recordedSeconds: Double { counter.seconds - preRollSeconds }

    /// `time`: when the key went down (the event's own time, see `HotkeyPress`).
    func hotkeyPressed(at time: TimeInterval = ProcessInfo.processInfo.systemUptime) {
        switch state {
        case .idle: note("start recording")
        case .recording where handsFree && session.digitsHoldStop && !mode.isHeldMode:
            note("held again (hands-free): stops when it's let go of or held on, unless a digit comes with it")
        case .recording where handsFree: note("stop (hands-free)")
        case .recording: note("press ignored — already recording")
        case .processing: note("press ignored — still processing the previous dictation")
        }
        carryOut(session.hotkeyDown(), pressedAt: time, because: "a dictation started")
        // Held on without a digit, it stops the recording all the same (WO-207): a press never does nothing, and a release
        // that's missed can't leave the recording running.
        guard let press = session.waitingStop else { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + DictationSession.stopHoldLimit) { [weak self] in
            MainActor.assumeIsolated {
                guard let self else { return }
                let effects = self.session.stopHeld(press)
                if !effects.isEmpty { self.note("stop (hands-free, the key held on)") }
                self.carryOut(effects)
            }
        }
    }

    func hotkeyReleased(at time: TimeInterval = ProcessInfo.processInfo.systemUptime) {
        guard state == .recording, let pressedAt = session.pressedAt else {
            // Only that the key is up: the press that ended the recording has no more digits (WO-207).
            _ = session.hotkeyUp(at: time)
            return
        }
        let wasHandsFree = handsFree
        let effects = session.hotkeyUp(at: time)
        if wasHandsFree {
            // Held again to stop, or with a digit (WO-207); after a tap that only started it, nothing.
            if !effects.isEmpty { note("stop (hands-free)") }
            carryOut(effects)
            return
        }
        let held = time - pressedAt
        note(handsFree ? String(format: "tap (%.2fs) → hands-free", held) : String(format: "released after %.2fs → stop", held))
        carryOut(effects)
    }

    /// The Ask shortcut went down at `time` (see `AskCommand`): held, it records a question until it's let go of; tapped,
    /// hands-free until it's pressed again.
    func askPressed(at time: TimeInterval = ProcessInfo.processInfo.systemUptime) {
        switch state {
        case .idle: note("start a question")
        case .recording where handsFree && mode == .ask: note("stop the question (hands-free)")
        default: note("ask ignored — a dictation is under way")
        }
        carryOut(session.askDown(), pressedAt: time, because: "a question started")
    }

    func askReleased(at time: TimeInterval = ProcessInfo.processInfo.systemUptime) {
        guard state == .recording, mode == .ask, !handsFree else { return }
        carryOut(session.askUp(at: time))
    }

    /// Another key went down with Ask's key, a modifier on its own, held (WO-105): soon after its press a key combination
    /// (right ⌘ + Tab), and the question stops as if it never started.
    func askOtherKeyPressed(at time: TimeInterval = ProcessInfo.processInfo.systemUptime) {
        let effects = session.askOtherKey(at: time)
        if !effects.isEmpty { note("question cancelled — another key was pressed with Ask's key (treated as a key combo)") }
        carryOut(effects)
    }

    /// A custom mode's key went down at `time` (WO-124, see `CustomModes`): held, it records until it's let go of, and
    /// what was said goes to the model with the mode's instruction. A slot with no mode that's on does nothing.
    func modePressed(_ slot: Int, at time: TimeInterval = ProcessInfo.processInfo.systemUptime) {
        guard let custom = settings.customMode(slot: slot), custom.isOn else { return }
        switch state {
        case .idle: note("start mode \(slot)")
        default: note("mode \(slot) ignored — a dictation is under way")
        }
        carryOut(session.modeDown(slot), pressedAt: time, because: "a mode started")
    }

    func modeReleased(_ slot: Int, at time: TimeInterval = ProcessInfo.processInfo.systemUptime) {
        guard state == .recording, mode == .custom else { return }
        carryOut(session.modeUp(slot))
    }

    /// Another key went down with a custom mode's key, a modifier on its own, held: soon after its press a key
    /// combination, and the recording stops as if it never started, as with Ask's key.
    func modeOtherKeyPressed(_ slot: Int, at time: TimeInterval = ProcessInfo.processInfo.systemUptime) {
        let effects = session.modeOtherKey(slot, at: time)
        if !effects.isEmpty { note("mode cancelled — another key was pressed with its key (treated as a key combo)") }
        carryOut(effects)
    }

    /// The menu-bar panel's Ask tile: a question recorded hands-free, ended by the Ask shortcut or the capsule's ↑.
    func askRequested() {
        carryOut(session.askRequested(), because: "a question started")
    }

    /// The capsule's ↑ was clicked: the recording ends as letting go of the key (or the second tap, hands-free) would.
    func finishPressed() {
        let effects = session.finishRequested()
        guard !effects.isEmpty else { return }
        note("stop (capsule button)")
        carryOut(effects)
    }

    /// Where the pause after the speech stands (WO-115, see `SilenceWatch`), for `watch`'s dictation. Only a hands-free
    /// dictation (plain or translated; never a held one, a question or an edit) shows "Finishing…" in its last second and
    /// then stops, as a second tap would: clean-up, insert, the send key and History as usual.
    private func silenceChanged(_ status: SilenceWatch.Status, watch: SilenceWatch) {
        guard watch === silenceWatch, state == .recording else { return }
        guard handsFree, mode == .dictation || mode == .translate else {
            hud.model.showFinishing(nil)
            return
        }
        switch status {
        case .listening:
            hud.model.showFinishing(nil)
        case let .finishing(ring):
            hud.model.showFinishing(ring)
        case .stop:
            let effects = session.finishRequested()
            guard !effects.isEmpty else { return }
            note(String(format: "stop (silence %.1f s)", watch.seconds))
            carryOut(effects)
        }
    }

    /// Another key went down while the hotkey was held: a registered chord switches the recording's mode; otherwise
    /// Fn+F-key and similar combos shouldn't start a dictation.
    func otherKeyPressed(_ keyCode: Int64, at time: TimeInterval = ProcessInfo.processInfo.systemUptime) {
        let effects = session.otherKey(keyCode, at: time)
        for effect in effects {
            switch effect {
            case let .switchMode(newMode): note("mode → \(newMode) (chord key \(keyCode))")
            case .cancel: note("cancelled — another key was pressed with the shortcut (treated as a key combo)")
            default: break
            }
        }
        carryOut(effects)
    }

    /// A digit went down that the key tap kept for the dictation (WO-207): 1 to 6 pick one of the speaker's modes by its
    /// place in their list, 0 plain dictation.
    func modeDigitPressed(_ digit: Int) {
        let effects = session.digitDown(digit, modes: settings.customModes)
        if effects.isEmpty { note("digit \(digit): the mode stays") }
        carryOut(effects)
    }

    /// Whether digits pick modes now (WO-207), for the key tap; and whether the dictation key's press, hands-free, waits
    /// for one. At launch, and whenever settings change.
    func updateModeDigits() -> Bool {
        let offered = ModeDigits.offered(isOn: settings.modeDigits, modes: settings.customModes)
        let holdsStop = offered && settings.hotkey.digitModifiers == nil
        if session.digitsHoldStop != holdsStop { session.digitsHoldStop = holdsStop }
        return offered
    }

    /// The running recording becomes the speaker's own mode `id`'s, or (nil) plain dictation's, the clean-up's, also where
    /// the app's profile has a mode (WO-207): the whole of it, what was said already included, is finished in the mode that
    /// stands as it ends. The mode's context is read now, and only if it takes one; what the last mode read, and a request
    /// started ahead of time for it, are dropped.
    private func runMode(_ id: String?) {
        let custom = settings.customMode(id: id)
        // Deleted a moment ago.
        if id != nil, custom == nil { return }
        if mode == .command { dropSelection() }
        session.switched(to: .dictation, ownMode: custom?.id)
        modePicked = true
        record?.translation = nil
        readForMode(custom)
        note(custom.map { "mode “\($0.name)” (custom, picked while speaking)" } ?? "plain dictation (picked while speaking)")
        hud.model.badge = custom.map { CustomModes.badge($0.name) }
        hud.announceMode(custom?.name ?? L("听写", "Dictate"))
        speculateAgain()
    }

    /// The running dictation is `custom`'s from now on, or (nil) the clean-up's: the record says so, what the last one read
    /// as context is dropped, and what this one takes is read.
    private func readForMode(_ custom: CustomMode?) {
        setRecordMode(custom)
        dropModeContext()
        if let custom {
            dropEarlyPolish()
            readModeContext(for: custom, releasing: settings.hotkey)
        } else if dictationSettings?.polishEnabled == true, settings.useCursorContext, cursorRead == nil, cursorContext == nil {
            // The app's mode had no use for it; the field still holds only what the speaker typed.
            startCursorContextRead()
        }
    }

    /// The browser in front as the recording `recordID` started is on `host` (WO-209; nil where it didn't say): its website's
    /// settings apply to this dictation from here on, in place of the browser's own. The recording ran all along, so what's
    /// under way goes over to them: the spoken language while nothing has been transcribed yet (else it stays), the preview,
    /// the clean-up's connections, and the mode, unless the speaker picked one meanwhile. Nothing says which website it was,
    /// here or in the record.
    private func takeSite(_ host: String?, browser: String?, recordID: String) {
        guard let host, state == .recording, record?.id == recordID,
              let found = settings.dictationSettings(forSite: host, browser: browser) else { return }
        useSite(onTrial(found), host: host, recordID: recordID)
    }

    private func useSite(_ found: DictationSettings, host: String, recordID: String) {
        guard let pipeline, let before = dictationSettings else { return }
        var dictation = found
        if dictation.language != before.language {
            if pipeline.useLanguage(dictation.language, offline: offlineRoute(language: dictation.language)) {
                hud.model.preview = ""
                preview?.start(language: dictation.language)
                if speechEngine == .onDevice { watchSpeechModel(language: dictation.language) }
            } else {
                dictation.language = before.language
            }
        }
        dictationSettings = dictation
        siteDictation = (recordID: recordID, host: host, settings: dictation)
        record?.profileID = dictation.profileID
        record?.profileName = dictation.profileName
        record?.recommendation = dictation.recommendation?.rawValue
        record?.chunkLanguage = dictation.language
        note("a website's settings")
        if dictation.polishEnabled, !before.polishEnabled { warmConnections(polishes: true) }
        if !dictation.polishEnabled {
            stopCursorContextRead()
            cursorContext = nil
        }
        if mode == .dictation, !modePicked {
            let siteMode = appProfileMode(dictation)
            if siteMode?.id != record?.customModeID {
                session.switched(to: .dictation, ownMode: siteMode?.id)
                readForMode(siteMode)
                hud.model.badge = siteMode.map { CustomModes.badge($0.name) }
                if let siteMode { note("mode “\(siteMode.name)” (custom, from a website's settings)") }
            } else if siteMode == nil, dictation.polishEnabled, !before.polishEnabled, settings.useCursorContext {
                startCursorContextRead()
            }
        }
        if let started = record { history.update(started) }
        speculateAgain()
    }

    /// Whether the page in front is still the one whose settings this dictation has (WO-209), asked before Return is pressed
    /// because of them: in another tab it would send something else. True for a dictation without a website's; a browser that
    /// doesn't say in time gets no Return.
    private func isOnSamePage() async -> Bool {
        guard let siteDictation, siteDictation.recordID == record?.id else { return true }
        guard let front = NSWorkspace.shared.frontmostApplication,
              await SiteReader.host(pid: front.processIdentifier) == siteDictation.host else {
            note("Return not pressed: another page is in front, or the browser didn't say")
            return false
        }
        return true
    }

    /// The record's mode: one of the speaker's own, or none (a dictation, or a translation).
    private func setRecordMode(_ custom: CustomMode?) {
        record?.mode = custom == nil ? nil : CustomModes.recordMode
        record?.customModeName = custom?.name
        record?.customModeID = custom?.id
    }

    /// The running recording becomes `newMode`'s: the record keeps it (a retry runs the same way), the capsule shows it,
    /// and a clean-up started ahead of time with the other prompt starts again with this one. Command mode reads the
    /// selection now, while the app it's in is in front (see `readSelection`).
    private func switchMode(to newMode: RecordingMode) {
        let translation = newMode == .translate ? settings.translationTarget : nil
        // Translation or command mode turned off a moment ago: its chord is on its way out.
        switch newMode {
        case .dictation: break
        case .translate: guard translation != nil else { return }
        case .command: guard settings.commandModeEnabled else { return }
        // A question is asked on its own shortcut: nothing switches a recording to it (see `DictationSession`).
        case .ask: return
        // Nor to a custom mode, which its own key starts (WO-124) or a digit picks (WO-207, `runMode`).
        case .custom: return
        }
        if mode == .command { dropSelection() }
        // The app profile's mode (WO-135) is the plain dictation's: a translation or an edit is theirs instead, and back
        // to dictation it's the mode's again.
        let profileMode = newMode == .dictation ? dictationSettings.flatMap { self.appProfileMode($0) } : nil
        session.switched(to: newMode, ownMode: profileMode?.id)
        record?.translation = translation
        setRecordMode(profileMode)
        if newMode == .command { record?.mode = SelectionCommand.recordMode }
        // Nor is what the mode took as context read on (WO-152).
        if profileMode == nil { dropModeContext() }
        hud.model.badge = translation?.badge ?? (newMode == .command ? L("✎ 编辑", "✎ Edit") : profileMode.map { CustomModes.badge($0.name) })
        if newMode == .command { readSelection() }
        speculateAgain()
    }

    /// The recording's mode changed: what was started ahead of time for the last one is dropped, and starts again for this
    /// one on the same transcript. A mode's request (WO-144) is the mode's: a translation or an edit takes the recording
    /// from it, and back to dictation it starts again with the mode.
    private func speculateAgain() {
        if let raw = speculativePolish?.raw ?? speculativeMode?.raw {
            if speculativeMode != nil { note("mode request started ahead of time dropped (mode switched)") }
            dropSpeculativeMode()
            dropSpeculativePolish()
            // Never for an edit, which only starts once its instruction is complete.
            speculationChanged(raw)
        }
    }

    /// Command mode: reads the selection in the app in front, the one the edit goes back to (see `SelectedText`). One
    /// that can't be edited (none, in a password field or a terminal, too long) stops the recording at once and says
    /// why; nothing is pasted or copied. Read by ⌘C, it's only known once the keys are let go of, after a push-to-talk
    /// recording: then `editSelection` says so.
    private func readSelection() {
        let generation = self.generation
        // The app in front as the chord goes down.
        let front = NSWorkspace.shared.frontmostApplication
        let hotkey = settings.hotkey
        let timeout = TimeInterval(max(1, settings.maxRecordingMinutes) * 60 + 10)
        selectionRead = Task { [weak self] in
            guard let place = await SelectedText.Place.front(front) else {
                self?.selectionRefused(.noSelection, generation: generation)
                return SelectionReading(place: nil, read: .refused(.noSelection), mark: .now())
            }
            let read = await SelectedText.read(at: place, releasing: hotkey, releaseTimeout: timeout)
            let mark = SelectedText.InputMark.now()
            if case let .refused(reason) = read { self?.selectionRefused(reason, generation: generation) }
            return SelectionReading(place: place, read: read, mark: mark)
        }
    }

    /// While still recording in command mode: the recording stops as if it never started, and the capsule says why.
    private func selectionRefused(_ reason: SelectionRefusal, generation: Int) {
        let effects = session.selectionRefused(generation: generation)
        guard !effects.isEmpty else { return }
        note("command mode: selection refused (\(reason)) — recording stopped")
        carryOut(effects)
        hud.show(.error(reason.message), autoHideAfter: 3)
    }

    private func dropSelection() {
        selectionRead?.cancel()
        selectionRead = nil
    }

    /// Registers the translation chord's keys while translation mode is on, and command mode's while that is (none
    /// otherwise), and returns every chord key,
    /// for the hotkey monitor to keep from the focused app while the hotkey is held. A modifier-only hotkey's own key is
    /// never its chord. At launch, and whenever settings change.
    func updateModeChords() -> Set<Int64> {
        var chords = ModeChords<RecordingMode>()
        let hotkey = settings.hotkey.isModifierOnly ? settings.hotkey.keyCode : nil
        let translating = settings.translationTarget != nil
        if translating {
            for key in settings.translationChord.keyCodes(excludingHotkey: hotkey) {
                chords.register(key, mode: .translate)
            }
        }
        if settings.commandModeEnabled {
            for key in SelectionCommand.chordKeys(command: settings.commandChord,
                                                  translation: translating ? settings.translationChord : nil,
                                                  excludingHotkey: hotkey) {
                chords.register(key, mode: .command)
            }
        }
        session.chords = chords
        return chords.keys
    }

    /// The send key went down while recording (see `SendKey`): the recording ends as if the hotkey were let go (or, hands-free,
    /// pressed again), and once its text is pasted the same key is pressed in that app to send it.
    func sendKeyPressed() {
        let key = settings.sendKey
        let effects = session.sendKeyDown(key)
        guard !effects.isEmpty else { return }
        note("send key \(key.rawValue) → stop, and send once the text is in")
        carryOut(effects)
    }

    /// The Mac is going to sleep or the screen was locked. A hands-free recording mustn't keep the microphone open on
    /// the lock screen, nor its text land in whatever has focus afterwards: a recording stops as with Esc (a long one is
    /// kept in History), and one being processed goes to the clipboard instead of being pasted.
    func systemLocked(_ reason: String) {
        let phase = state
        // A warm microphone doesn't stay on behind the lock screen either (see `systemUnlocked`), nor does a "Paste last
        // dictation" still waiting go ahead once the screen is unlocked again.
        let effects = session.locked(recordedSeconds: recordedSeconds)
        // Nor is the text around the cursor read on: what it would find now isn't the speaker's.
        stopCursorContextRead()
        defer {
            updateWarmMicrophone()
            silenceWarmMicrophoneIfLocked()
        }
        switch phase {
        case .idle: break
        case .recording: note("\(reason) while recording — cancelled as with Esc")
        case .processing: note("\(reason) while processing — the text goes to the clipboard")
        }
        carryOut(effects, because: reason)
    }

    /// While locked, a warm microphone goes off as soon as no dictation is capturing, also mid-processing: kept warm, it
    /// would go on filling the pre-roll behind the lock screen until the text was in.
    private func silenceWarmMicrophoneIfLocked() {
        guard isLocked, !isCapturing, recorder.isRecording else { return }
        recorder.stop()
        openDeviceUID = nil
        sink.end()
    }

    /// The screen was unlocked (or the Mac woke without locking it): a warm microphone can come back on.
    func systemUnlocked() {
        guard session.unlocked() else { return }
        updateWarmMicrophone()
        autoRetry.consider()
    }

    /// Whether the login screen is up, from the window server's session.
    static var screenIsLocked: Bool {
        (CGSessionCopyCurrentDictionary() as? [String: Any])?["CGSSessionScreenIsLocked"] as? Bool ?? false
    }

    /// Whether this user's session is the one on the screen (see fast user switching in `init`).
    static var isOnConsole: Bool {
        (CGSessionCopyCurrentDictionary() as? [String: Any])?["kCGSSessionOnConsoleKey"] as? Bool ?? true
    }

    func escapePressed() {
        switch escapeTarget {
        case .askCard:
            // Between dictations, Esc closes a question's card (see `AskCardController`), and the tap keeps that one Esc
            // from the app in front. Once the card is gone (on its own too, WO-80), Esc goes through again.
            note("ask card closed (Esc)")
            askCard.escape()
        case .redo:
            stopRedo()
        case .dictation, .nothing:
            carryOut(session.escape(recordedSeconds: recordedSeconds), because: "Esc")
        }
    }

    /// The capsule's ✕, or its ■ while it works: as Esc, but a click on a redo's capsule stops the redo, also with a
    /// question's card over it (WO-167).
    private func capsuleCancelled() {
        if session.phase == .idle, redoShown { stopRedo() } else { escapePressed() }
    }

    /// What Esc stops right now.
    private var escapeTarget: EscapeTarget {
        EscapeTarget.of(phase: session.phase, askCardShown: askCard.isShown, redoShown: redoShown)
    }

    /// Whether the capsule shows a redo at work.
    private var redoShown: Bool { redoRuns.showsCapsule && hud.model.phase == .working }

    /// Whether the key tap keeps the next Esc from the app in front (`HotkeyMonitor.swallowsEscape`): it stops something
    /// that shows.
    var keepsEscape: Bool { escapeTarget.keepsKey }

    /// The capsule's "No sound from … · Change": the recording has heard nothing, so it goes as with Esc, and Settings
    /// opens on Recording & text › Microphone.
    private func changeMicrophone() {
        AppLog.info("hud", "no-sound notice: Change")
        escapePressed()
        NotificationCenter.default.post(name: .openSettings, object: nil, userInfo: [
            "page": "recording", "section": L("麦克风", "Microphone"), "row": L("输入设备", "Input device"),
        ])
    }

    /// The capsule's "Check: 45 is missing · Show" (WO-219): History opens on that entry, its comparison open.
    private func showCheck(_ id: DictationRecord.ID) {
        AppLog.info("hud", "mode check: Show")
        hud.show(.hidden)
        NotificationCenter.default.post(name: .openSettings, object: nil, userInfo: ["page": "history", "record": id])
    }

    /// Says after a mode's answer went in what's to know about it, once the capsule is free: a likely fault in it (WO-205),
    /// which a click opens in History (WO-219), before the backup having answered for the mode's own model (WO-165), which
    /// waits for the next dictation in the mode.
    private func tellAbout(_ answer: SegmentedPolishResult, mode: CustomMode, record: DictationRecord.ID) {
        if let fault = answer.fault {
            hud.showWhenFree(.check(fault.note(missing: answer.missing), record: record), autoHideAfter: 5)
        } else if let told = modeBackupNotices.notice(for: mode, provider: settings.polishProvider, answer: answer) {
            hud.showWhenFree(.error(told), autoHideAfter: 3)
        }
    }

    /// The name of the input this recording runs on, from the list read off the main thread (`SystemStatus`): the
    /// chosen one when it was opened, else the system default; "" when it isn't known.
    private func recordingMicrophoneName() -> String {
        let snapshot = SystemStatus.shared.snapshot
        let opened = recorder.openedDeviceUID.flatMap { uid in snapshot.microphones.first { $0.uid == uid } }
        return (opened ?? snapshot.defaultMicrophone)?.name ?? ""
    }

    /// Esc on a long recording: stop and insert nothing, but keep it. The rest is transcribed in the background
    /// (no clean-up), so the text is in History for a day, where it can also be re-transcribed.
    private func keepCancelledRecording() {
        guard state == .recording, var record, let pipeline else { return }
        stopCapture(stopped: { [weak self] in self?.playSound("Pop") })
        record.duration = counter.seconds
        record.status = .cancelled
        history.update(record)
        note(String(format: "cancelled after %.1fs — kept in History", record.duration))
        AppLog.info("session", String(format: "cancel %@ after %.1fs, kept in History", record.id, record.duration))
        let discarded = takeDiscardedPolishes()
        let sent = contextSent
        reset()
        hud.show(.error(L("已取消，录音在历史记录中保留 24 小时", "Cancelled — kept in History for 24 hours")), autoHideAfter: 2.5)

        let kept = record
        keptInBackground.insert(kept.id)
        Task { [weak self] in
            var record = kept
            var raw: String
            do {
                raw = try await pipeline.finish()
            } catch let failure as PipelineFailure {
                raw = failure.partialText
            } catch {
                raw = TranscriptJoiner.join(pipeline.completedTranscripts().sorted { $0.key < $1.key }.map(\.value))
            }
            guard let self else { return }
            // Counted here, outside any run (see `charge`): a retry of this record may be the run under way by now.
            if self.keptInBackground.remove(record.id) == nil {
                // Retried from History meanwhile: that run owns the record now. Only what this one spent is counted.
                self.charge(&record, pipeline: pipeline, polished: nil, discarded: discarded, context: sent)
                return
            }
            guard self.history.records.contains(where: { $0.id == record.id }) else {
                // Deleted meanwhile: the entry is gone, but what its requests cost was billed all the same.
                self.charge(&record, pipeline: pipeline, polished: nil, discarded: discarded, context: sent)
                return
            }
            // Laid out like any dictation's text, for when it's copied from History.
            record.rawText = self.laidOutTranscript(raw).text
            record.chunkTexts = pipeline.completedTranscripts()
            self.noteOfflineChunks(&record, pipeline: pipeline)
            self.charge(&record, pipeline: pipeline, polished: nil, discarded: discarded, context: sent)
            self.history.update(record)
        }
    }

    // MARK: - Recording

    /// The guide's try without a key (WO-183): while it's on, dictations are recognised on this Mac, whatever the settings
    /// say. Only here, never stored: the guide takes it back as its try step is left or its window closes.
    var triesOnDevice = false

    /// What a dictation's speech-to-text runs on now.
    private var speechEngine: SpeechEngine { SpeechSetup.engine(chosen: settings.speechEngine, triesOnDevice: triesOnDevice) }

    /// `dictation` as the guide's try runs it: without a clean-up that has no key, as with on-device recognition chosen.
    private func onTrial(_ dictation: DictationSettings) -> DictationSettings {
        guard triesOnDevice else { return dictation }
        var tried = dictation
        tried.polishEnabled = SpeechSetup.cleansUp(enabled: dictation.polishEnabled, engine: .onDevice,
                                                   providerConfigured: settings.isConfigured(settings.polishProvider))
        return tried
    }

    /// `pressedAt` is the key event's own time: opening a cold microphone (a Bluetooth one can take a second or more)
    /// mustn't count against how long the key was held.
    private func startRecording(pressedAt: TimeInterval) {
        // The app in front now decides this dictation's settings, once: the text is spoken for it, so switching to another
        // app before the key is released doesn't change them (the paste still checks where focus went).
        let front = NSWorkspace.shared.frontmostApplication
        let dictation = onTrial(settings.dictationSettings(forApp: front?.bundleIdentifier))
        // First of all, so the connections are ready by the time the first request goes out.
        warmConnections(polishes: dictation.polishEnabled)
        // A recording playing in History would be heard by the microphone.
        RecordingPlayer.shared.stop()
        guard triesOnDevice || settings.speechReady else {
            note("not started — speech-to-text provider not configured")
            hud.show(.error(settings.speechSetupMessage), autoHideAfter: 3)
            NotificationCenter.default.post(name: .openSettings, object: nil, userInfo: ["page": "ai"])
            return
        }
        guard Permissions.microphoneGranted else {
            note("not started — no microphone permission")
            Permissions.requestMicrophone { [weak self] granted in
                if !granted {
                    self?.hud.show(.error(L("需要麦克风权限：系统设置 → 隐私与安全性 → 麦克风",
                                            "Microphone access needed: System Settings → Privacy & Security → Microphone")),
                                   autoHideAfter: 4)
                }
            }
            return
        }

        // A dictation comes before an earlier one being sent again.
        stopRecovery(because: "a dictation started")
        // Whether an answer was on the card: a question asked now goes on its conversation (WO-88), and the card stays
        // while it's asked (WO-96, see below).
        let answerShown = askCard.model.stage == .answered && !askCard.isHeld
        // Whatever the user did to the previous dictation is final now.
        editWatcher.finish(quiet: true, reason: "next dictation")
        if settings.learnFromEdits || settings.learnStyle { editWatcher.prepare() }

        var record = history.create()
        record.status = .recording
        record.profileID = dictation.profileID
        record.profileName = dictation.profileName
        record.recommendation = dictation.recommendation?.rawValue
        record.chunkLanguage = dictation.language
        history.update(record)

        let writer: WAVFileWriter
        do {
            writer = try WAVFileWriter(url: record.audioURL, appendsLater: true)
        } catch {
            // The text comes from the audio in memory: the dictation goes on, and has no recording in History.
            writer = WAVFileWriter(url: record.audioURL, failure: error)
        }

        let recordID = record.id
        // WO-209: only while a website has settings, and only a known browser: which page it's on. Read beside the start, which
        // never waits for it; what comes in time is taken up once the recording runs.
        if let front, WebSite.asks(front.bundleIdentifier, profiles: settings.appProfiles) {
            let browser = front.bundleIdentifier
            SiteReader.read(pid: front.processIdentifier) { [weak self] host in
                self?.takeSite(host, browser: browser, recordID: recordID)
            }
        }
        let pipeline = makePipeline(preset: [:], language: dictation.language, onSpeculation: { [weak self] raw in
            DispatchQueue.main.async {
                MainActor.assumeIsolated {
                    guard let self, self.record?.id == recordID else { return }
                    self.speculationChanged(raw)
                }
            }
        })
        pipeline.onSettled { [weak self] settled in
            DispatchQueue.main.async {
                MainActor.assumeIsolated {
                    guard let self, self.record?.id == recordID else { return }
                    self.settledChanged(settled)
                }
            }
        }
        // Safe to drop: a run that ended with Esc counted them first (see `cancel`).
        discardedPolishes = []
        // WO-155: this dictation's own count of the mode's requests started ahead of time.
        modeRequestsAhead = 0
        modeRequestsAheadCapped = false
        modePicked = false
        stopPressedAt = nil
        siteDictation = nil
        // WO-152: set again below when this recording's mode takes a context.
        dropModeContext()
        let counter = SampleCounter()
        // A warm recorder on another input (the choice changed) is reopened on the right one.
        if recorder.isRecording, openDeviceUID != chosenDeviceUID { recorder.stop() }
        var livePreview: LivePreview?
        if settings.livePreview {
            let hudModel = hud.model
            let card = askCard
            livePreview = LivePreview { text in
                let line = LivePreviewText.tail(text)
                DispatchQueue.main.async {
                    hudModel.preview = line
                    // A follow-up's words, also where its question will go on the card it keeps (WO-96).
                    MainActor.assumeIsolated { card.hear(line) }
                }
            }
            livePreview?.start(language: dictation.language)
        }
        preview = livePreview
        hud.model.preview = ""
        // "End hands-free after a pause" (WO-115): Off, the default, watches nothing.
        let pause = SilenceStop.choice(settings.handsFreePause)
        let silence = pause > 0 ? SilenceWatch(seconds: Double(pause)) : nil
        // Starts with the pre-roll when the microphone was already running.
        let preRoll = sink.begin { [weak self, livePreview, silence] samples in
            writer.append(samples)
            pipeline.append(samples)
            counter.add(samples.count)
            livePreview?.append(samples)
            if let silence {
                let before = silence.status
                let status = silence.append(samples)
                if status != before {
                    DispatchQueue.main.async {
                        MainActor.assumeIsolated { self?.silenceChanged(status, watch: silence) }
                    }
                }
            }
        }
        preRollSeconds = AudioFormat.seconds(forSampleCount: preRoll)
        interruption = nil
        if !recorder.isRecording {
            recorder.deviceUID = chosenDeviceUID
            recorder.standInUIDs = settings.recentMicrophones
            do {
                try recorder.start()
                openDeviceUID = chosenDeviceUID
            } catch {
                sink.end()
                preview?.stop()
                preview = nil
                writer.close()
                history.delete(record)
                hud.show(.error(L("无法开始录音：", "Can't start recording: ") + error.localizedDescription), autoHideAfter: 4)
                return
            }
        }

        captureBegan = ProcessInfo.processInfo.systemUptime
        recorder.beginWatch()

        self.record = record
        self.writer = writer
        self.pipeline = pipeline
        self.counter = counter
        silenceWatch = silence
        dictationSettings = dictation
        AppLog.info("session", "start \(record.id), " + (speechEngine == .onDevice ? "on this Mac" : "\(settings.sttProvider.rawValue) \(settings.sttModel)"))
        if let name = dictation.profileName { note("app profile: \(name)") }
        if let kind = dictation.recommendation { note("recommended settings: \(kind.rawValue)") }
        session.began(pressedAt: pressedAt)
        let asks = mode == .ask
        // A custom mode's (WO-124): the mode its key is bound to now. Its instruction is read again once the key is let
        // go of, and is never written to the log or History; only its name is.
        let keyMode = mode == .custom ? session.customSlot.flatMap { self.settings.customMode(slot: $0) } : nil
        // WO-135: the dictation key (held or tapped) in an app whose profile has a mode runs that mode, while it's there
        // and on, and the clean-up can run; otherwise the clean-up, as before. Taken now, with the rest of the profile.
        let profileMode = mode == .dictation ? appProfileMode(dictation) : nil
        let custom = keyMode ?? profileMode
        // A question asked while an answer was on the card goes on that conversation (WO-88). The card stays, its answer
        // dimmed under "Listening…", until the follow-up's own answer comes, and comes back as it was if none does
        // (WO-96). Anything else closes it, its Insert would race the new dictation, and starts afresh.
        if asks, answerShown, let conversation = askConversation {
            askFollowsUp = conversation
            askCard.holdForFollowUp(number: conversation.nextQuestionNumber, firstQuestion: conversation.firstQuestion)
        } else {
            askFollowsUp = nil
            askCard.close()
            askConversation = AskConversation.after(asks ? .cardClosed : .otherDictation, conversation: askConversation)
        }
        if asks {
            // Kept in History as a question, with its answer (see `AskCommand.recordMode`), and the conversation it goes on.
            self.record?.mode = AskCommand.recordMode
            self.record?.askThread = askFollowsUp?.firstID
            if let asked = self.record { history.update(asked) }
        }
        if let custom {
            self.record?.mode = CustomModes.recordMode
            self.record?.customModeName = custom.name
            self.record?.customModeID = custom.id
            if let started = self.record { history.update(started) }
            note("mode “\(custom.name)” (custom\(profileMode != nil ? ", from app profile" : ""))")
            if let profileMode { session.switched(to: .dictation, ownMode: profileMode.id) }
            // WO-152: the context the mode takes, only when it's turned on for this mode. The selection is read now, while
            // the app it's in is in front; the clipboard too, once (WO-157), and every pause and release use that value.
            let modeKey = keyMode != nil
                ? session.customSlot.flatMap { ShortcutAction.customMode($0) }.flatMap { self.settings.shortcut(for: $0) }
                : nil
            readModeContext(for: custom, releasing: modeKey ?? settings.hotkey)
        }
        lastError = nil
        hud.model.resetLevels()
        hud.model.badge = asks ? L("? 提问", "? Ask") : custom.map { CustomModes.badge($0.name) }
        hud.show(.recording)
        // The selection the question may be about, read while the app it's in is in front (see `readAskSelection`).
        if asks { readAskSelection() }
        hud.model.watchSound { [weak self] in self?.recordingMicrophoneName() ?? "" }
        playSound("Tink")
        if speechEngine == .onDevice { watchSpeechModel(language: dictation.language) }
        // Read now, while the field holds only what the speaker typed: the dictation goes in at the end. A question's
        // request never carries it.
        // Nor a custom mode's: its request is the transcript and the speaker's instruction only.
        if !asks, custom == nil, dictation.polishEnabled, settings.useCursorContext { startCursorContextRead() }
        // After the start sound, which lowering or muting would cut off.
        outputMute.start(settings.otherAudio, after: .milliseconds(settings.playSounds ? 300 : 0))

        maxDurationTimer = Timer.scheduledTimer(
            withTimeInterval: RecordingLimit.seconds(minutes: settings.maxRecordingMinutes), repeats: false
        ) { [weak self] _ in
            Task { @MainActor in
                guard let self else { return }
                self.carryOut(self.session.finishRequested())
            }
        }
        if let warnsAt = RecordingLimit.warnsAt(minutes: settings.maxRecordingMinutes) { warnOfTheEnd(in: warnsAt) }
        // A long dictation keeps the clean-up's connection (idle while speech-to-text works) from timing out.
        warmTimer = Timer.scheduledTimer(withTimeInterval: 25, repeats: true) { [weak self] _ in
            Task { @MainActor in
                guard let self else { return }
                self.warmConnections(polishes: (self.dictationSettings ?? dictation).polishEnabled)
            }
        }
    }

    /// The mode `dictation`'s app profile has the dictation key run (WO-135, `AppProfile.modeID`): nil when it names none,
    /// when that mode was deleted or is off (the clean-up runs, as before), or while no clean-up model is set up.
    private func appProfileMode(_ dictation: DictationSettings) -> CustomMode? {
        guard dictation.modeID != nil else { return nil }
        guard let found = dictation.customMode(in: settings.customModes) else {
            note("app profile's mode is gone or off → clean-up")
            return nil
        }
        guard settings.polishEndpoint != nil, settings.isConfigured(settings.polishProvider) else {
            note("app profile's mode skipped — no clean-up model")
            return nil
        }
        return found
    }

    /// On-device speech-to-text in a language used for the first time: its model is fetched now, while the speaker
    /// talks, and the capsule says how far along it is (where the live preview would be), since the text waits for it.
    private func watchSpeechModel(language: String) {
        modelWatch?.cancel()
        let hudModel = hud.model
        modelWatch = Task { @MainActor [weak self] in
            guard let locale = await OnDeviceModels.locale(for: language), !(await OnDeviceModels.isInstalled(locale)) else {
                return
            }
            let models = OnDeviceModels.shared
            models.install(locale)
            while !Task.isCancelled, let self, self.state == .recording {
                switch models.statuses[locale] {
                case nil: break
                case let .downloading(fraction)?:
                    hudModel.preview = L("正在下载语音模型… \(Int(fraction * 100))%", "Downloading the speech model… \(Int(fraction * 100))%")
                default: return
                }
                try? await Task.sleep(nanoseconds: 250_000_000)
            }
        }
    }

    /// Starts reading the text around the cursor in the app in front, off the main thread. What comes back is taken only
    /// while the read is still this dictation's: not stopped by its end, by the screen locking, or by the clean-up taking
    /// what was in by then. Nothing waits for it.
    private func startCursorContextRead() {
        guard let app = NSWorkspace.shared.frontmostApplication else { return }
        let generation = self.generation
        cursorRead = CursorContextReader.start(pid: app.processIdentifier) { [weak self] read, context in
            guard let self, self.cursorRead === read, self.generation == generation, !self.isLocked else { return }
            self.cursorRead = nil
            self.cursorContext = context
            // Its length only: the text stays out of the log.
            self.note(context.map { "text around the cursor: \($0.count) characters" } ?? "no text around the cursor")
        }
    }

    /// Stops the read of the text around the cursor: whatever it finds is dropped.
    private func stopCursorContextRead() {
        cursorRead?.cancel()
        cursorRead = nil
    }

    /// Opens the connections this dictation's requests will use (speech-to-text and clean-up, main and backup routes)
    /// ahead of them, so the first request after the key is released doesn't wait for DNS, TCP and TLS. Each host once.
    /// `polishes`: whether this dictation is cleaned up (its app profile can say otherwise than the global setting).
    private func warmConnections(polishes: Bool) {
        var endpoints: [ProviderEndpoint?] = speechEngine == .provider
            ? [settings.sttEndpoint, settings.sttBackupEndpoint] : []
        if polishes || settings.translationTarget != nil || settings.commandModeEnabled {
            endpoints += [settings.polishEndpoint, settings.polishBackupEndpoint]
        }
        preconnector.warm(endpoints.map { $0.map { APIClient(endpoint: $0) } })
    }

    /// How long each speech-to-text route takes, kept while the app runs, so the backup is asked when a chunk is late.
    private var latencies: [String: TranscriptionLatency] = [:]

    /// `language`: the dictation's spoken-language hint, "" to auto-detect; nil for the global setting (a file's).
    /// `forFile`: for a file being transcribed (see FileTranscriber), which sends fewer requests at once on a session of
    /// its own, has no speculative tail, and keeps its own idea of how long requests take (its chunks are mostly long).
    /// Speech-to-text runs on this Mac when the settings say so (see `OnDeviceRoute`), with no backup route: there's
    /// nothing to hedge against. Callers check `settings.speechReady` first.
    /// `speculate`: whether a pause starts transcribing the audio so far ahead of time (a speculative tail). Off for a
    /// retry: its whole recording is fed at once, block after block, and its end follows straight away, so a tail started
    /// at a block that happens to end in a pause would only be cancelled by the next block.
    func makePipeline(preset: [Int: String], language: String? = nil, forFile: Bool = false, speculate: Bool = true,
                      onSpeculation: (@Sendable (String?) -> Void)? = nil) -> TranscriptionPipeline {
        let spoken = language ?? settings.sttLanguage
        let language = spoken.isEmpty ? nil : spoken
        if (forFile ? settings.speechEngine : speechEngine) == .onDevice {
            return TranscriptionPipeline(
                client: OnDeviceRoute(recognizer: AppleSpeechRecognizer.shared),
                options: .init(model: "", language: language, vocabulary: settings.dictationVocabulary),
                policy: OnDeviceRoute.policy,
                preset: preset,
                // The recognizer works one chunk at a time faster than it would two at once.
                maxConcurrentRequests: 1,
                speculate: !forFile && speculate,
                onSpeculation: onSpeculation
            )
        }
        // Not configured (callers check first): the request fails for want of a key, without being sent.
        let endpoint = settings.sttEndpoint ?? .openRouter(apiKey: "")
        let backup = settings.sttBackupEndpoint.map {
            (client: forFile ? APIClient.forFiles(endpoint: $0) : APIClient(endpoint: $0),
             options: APIClient.TranscriptionOptions(model: settings.sttBackupModel.trimmingCharacters(in: .whitespaces), language: language,
                                                     vocabulary: settings.dictationVocabulary))
        }
        let key = ModelPrice.key(settings.sttProvider, settings.sttModel)
        let latency = forFile ? TranscriptionLatency() : latencies[key] ?? TranscriptionLatency()
        if !forFile { latencies[key] = latency }
        return TranscriptionPipeline(
            client: forFile ? APIClient.forFiles(endpoint: endpoint) : APIClient(endpoint: endpoint),
            options: .init(model: settings.sttModel, language: language, vocabulary: settings.dictationVocabulary),
            policy: forFile ? FileTranscription.retryPolicy : RetryPolicy(),
            preset: preset,
            backup: backup,
            latency: latency,
            offline: !forFile && settings.onDeviceWhenOffline ? offlineFallback(language: language, endpoint: endpoint) : nil,
            maxConcurrentRequests: forFile ? FileTranscription.maxConcurrentRequests : 3,
            speculate: !forFile && speculate,
            onSpeculation: onSpeculation
        )
    }

    /// The recognizer on this Mac as the provider's stand-in while the network is down (see `OfflineFallback`): only with
    /// the model for `language` already here, since nothing can be downloaded then. A provider on this Mac itself (a
    /// local server) doesn't need the network, so only its own failures count for it, not the system's word.
    private func offlineFallback(language: String?, endpoint: ProviderEndpoint) -> OfflineFallbackRoute {
        let local = OfflineFallback.isLocalHost(endpoint.baseURL.host ?? "")
        return OfflineFallbackRoute(
            route: OnDeviceRoute(recognizer: AppleSpeechRecognizer.installedOnly),
            isReady: {
                guard let locale = await OnDeviceModels.locale(for: language ?? "") else { return false }
                return await OnDeviceModels.isInstalled(locale)
            },
            networkDown: { !local && NetworkStatus.shared.isDown })
    }

    /// The same for a dictation in `language`, "" to auto-detect; nil while that's switched off, or where the recognizer on
    /// this Mac has the dictation anyway.
    private func offlineRoute(language: String) -> OfflineFallbackRoute? {
        guard settings.onDeviceWhenOffline, speechEngine != .onDevice, let endpoint = settings.sttEndpoint else { return nil }
        return offlineFallback(language: language.isEmpty ? nil : language, endpoint: endpoint)
    }

    /// "1 minute left" on the capsule in `seconds`, for a moment.
    private func warnOfTheEnd(in seconds: TimeInterval) {
        endsSoonTimer = Timer.scheduledTimer(withTimeInterval: seconds, repeats: false) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self else { return }
                self.hud.model.showEndsSoon(true)
                self.endsSoonTimer = Timer.scheduledTimer(withTimeInterval: RecordingLimit.shownFor, repeats: false) { [weak self] _ in
                    MainActor.assumeIsolated { self?.hud.model.showEndsSoon(false) }
                }
            }
        }
    }

    /// `audioEnded` is called as soon as the last of the audio is in, before anything that takes a moment (WO-208): the
    /// release's, which sends the last chunk then. True when the recording goes on to be processed, so that nobody deletes
    /// its file right away: it's closed without waiting for the disk.
    ///
    /// `stopped` is called once the microphone is off and the other apps' sound is back, for the stop sound: at once with a
    /// warm one, otherwise when its engine has stopped, which nothing here waits for (see `AudioRecorder.stop(then:)`)
    /// unless the app is quitting (`waits`).
    private func stopCapture(waits: Bool = false, audioEnded: (() -> Bool)? = nil, stopped: (() -> Void)? = nil) {
        maxDurationTimer?.invalidate()
        maxDurationTimer = nil
        endsSoonTimer?.invalidate()
        endsSoonTimer = nil
        hud.model.showEndsSoon(false)
        silenceWatch = nil
        hud.model.showFinishing(nil)
        warmTimer?.invalidate()
        warmTimer = nil
        // Nothing reaches the writer after `end`. Stopping the recorder first would bring nothing more: it drops what the
        // engine still holds (unlike Windows', which hands it over), and a cold one can take a second to stop. A warm
        // recorder goes back to filling the pre-roll.
        let warm = settings.keepMicrophoneWarm
        sink.end(keepsPreRoll: warm)
        let recorded = ProcessInfo.processInfo.systemUptime - captureBegan
        let goesOn = audioEnded?() ?? false
        let samples = max(0, counter.samples - AudioFormat.sampleCount(forSeconds: preRollSeconds))
        AppLog.info("audio", "captured " + CaptureWatch.summary(samples: samples, elapsed: recorded))
        if recorder.endWatch(), interruption == nil, let record {
            interruption = (record.id, L("麦克风漏掉了一部分声音，文字可能不完整",
                                         "The microphone dropped some of the audio — the text may be incomplete"))
        }
        let off = { [weak self] in
            // Before the stop sound, which would be lowered or muted too.
            self?.outputMute.restore()
            stopped?()
        }
        if warm {
            off()
        } else {
            openDeviceUID = nil
            if waits {
                recorder.stop()
                off()
            } else {
                recorder.stop(then: off)
            }
        }
        preview?.stop()
        preview = nil
        modelWatch?.cancel()
        modelWatch = nil
        hud.model.preview = ""
        if goesOn { writer?.closeLater() } else { writer?.close() }
        // The dictation went on from the audio in memory; only a retry from History would miss what didn't reach the file.
        if let writer, let failure = writer.failure {
            note("recording file incomplete: \(failure.localizedDescription)")
            if writer.isEmptyHanded { try? FileManager.default.removeItem(at: writer.url) }
            AppDataWrites.onCantSave?()
        }
        writer = nil
        silenceWarmMicrophoneIfLocked()
    }

    /// How long capture goes on after the key is released, in seconds. The microphone hands its audio over a block
    /// at a time: the block with the last syllable would otherwise be cut off when the tap is removed or, with a warm
    /// microphone, land in the pre-roll and be thrown away. Counted from the release: what the main thread does meanwhile
    /// (the record saved, the capsule drawn) is part of it, not on top of it (WO-208).
    private static let releaseTail: TimeInterval = 0.1

    /// When the dictation key was pressed to stop a hands-free recording that ends only as it's let go of (WO-221, see
    /// `SessionEffect.stopPressed`); nil while none is, or once a digit came with it.
    private var stopPressedAt: TimeInterval?

    /// What's left of `releaseTail`, counted from `time`, in nanoseconds.
    private static func tailLeft(since time: TimeInterval) -> UInt64 {
        UInt64(max(0, releaseTail - (ProcessInfo.processInfo.systemUptime - time)) * 1_000_000_000)
    }

    private func finishRecording() {
        let releasedAt = ProcessInfo.processInfo.systemUptime
        guard state == .recording, var record, let pipeline, let dictation = dictationSettings else { return }
        record.duration = counter.seconds
        if DictationSession.isAccidental(recordedSeconds: record.duration - preRollSeconds) {
            stopCapture(stopped: { [weak self] in self?.playSound("Pop") })
            note(String(format: "discarded — only %.2fs of audio", record.duration))
            AppLog.info("session", String(format: "discard %@, %.2fs", record.id, record.duration))
            // Accidental tap.
            pipeline.cancel()
            history.delete(record)
            reset()
            if let message = takeInterruption(of: record.id) {
                hud.show(.error(message), autoHideAfter: 3)
            } else {
                hud.show(.hidden)
            }
            return
        }

        record.status = .processing
        history.update(record)
        self.record = record
        session.processing()
        AppLog.info("session", String(format: "stop %@ after %.1fs", record.id, record.duration))
        // Where the text should go: if another app is in front by the time it's ready, it goes to the clipboard.
        pasteTarget = NSWorkspace.shared.frontmostApplication?.processIdentifier
        // Released in an app with other settings than the one the recording was started in (see `suits`): the text was
        // spoken for that one, so it goes to the clipboard, with no Return.
        if !suits(dictation) {
            note("released in \(frontmostID), which has other settings than the app the recording started in → clipboard")
            session.deliverToClipboard(because: .movedAway)
        }
        hud.showWorking(polishes: dictation.polishEnabled || record.translation != nil || record.isRequest || record.isCustom)

        // No waiting when the speaker paused before letting go and that pause is already being transcribed as the last
        // chunk: the moment's (quiet) audio changes nothing then, and the text may be ready at once.
        let waitsForTail = !pipeline.endsInCoveredPause
        let stopPressedAt = self.stopPressedAt
        let released = record
        let generation = self.generation
        processingTask = Task { [weak self] in
            if waitsForTail, let stopPressedAt {
                // The key's press was the end of it (WO-221), so that moment counts from there; while something is still being
                // said (or the key still clicks), on to its end, but no longer than from the release.
                try? await Task.sleep(nanoseconds: SessionController.tailLeft(since: stopPressedAt))
                while !Task.isCancelled, !pipeline.endsInCoveredPause, !pipeline.endsQuietAfterStopPress,
                      SessionController.tailLeft(since: releasedAt) > 0 {
                    try? await Task.sleep(nanoseconds: 10_000_000)
                }
            } else if waitsForTail {
                try? await Task.sleep(nanoseconds: SessionController.tailLeft(since: releasedAt))
            }
            // Cancelled meanwhile: `cancel` stopped the capture itself.
            guard let self, !Task.isCancelled else { return }
            // Then the stop sound, which the microphone would have picked up (and muting would have cut off). What the user
            // waits for goes out first (WO-208), the moment the audio is complete; the recording's file and the sound follow.
            self.stopCapture(audioEnded: {
                pipeline.endRecording()
                return true
            }, stopped: { [weak self] in self?.playSound("Pop") })
            var record = released
            record.duration = self.counter.seconds
            self.record = record
            await self.process(record: record, pipeline: pipeline, generation: generation, dictation: dictation)
            self.failIfUnfinished(record.id, generation: generation)
            // Not said with the text: after whatever the capsule says instead (an answer, a failure, another notice).
            if let message = self.takeInterruption(of: record.id) { self.hud.showWhenFree(.error(message), autoHideAfter: 3) }
        }
    }

    /// Why `recordID`'s recording isn't all that was said, once; nil when it is.
    private func takeInterruption(of recordID: String) -> String? {
        guard let interruption, interruption.recordID == recordID else { return nil }
        self.interruption = nil
        return interruption.message
    }

    /// Every way through `process` ends the run (the text delivered, an error shown) or finds it cancelled. One still
    /// current once it's back ended with no result (a "cancelled" error that wasn't Esc, say), and would otherwise hold the
    /// session in processing, every hotkey press ignored, until the app restarted: what it was billed is counted, its
    /// record marked failed (its recording stays, to retry), the capsule says so, and the session is back to idle. A run
    /// that is no longer current is left alone: Esc (a cancel is not a failure), the screen locking or the run's own end
    /// has dealt with it, and a newer dictation may be under way. (`process` can't throw, unlike its Windows counterpart,
    /// so this is the only last resort it needs.)
    private func failIfUnfinished(_ recordID: String, generation: Int) {
        guard isCurrent(generation) else { return }
        let message = L("转写失败，可在菜单栏重试", "Failed — retry from the menu bar")
        note("run failed: it ended without a result")
        AppLog.info("session", "\(recordID) failed: ended without a result")
        let stored = history.records.first(where: { $0.id == recordID })
        if var run = stored ?? record {
            if let pipeline {
                account(&run, pipeline: pipeline, polished: nil, discarded: takeBilledPolishes(), context: contextSent)
            }
            if stored != nil {
                if let before = retriedFrom, before.id == recordID, before.isKeptThroughRetry {
                    return finishRetryPutBack(run, before: before, error: message)
                }
                run.status = .failed
                run.error = message
                run.failure = nil
                history.update(run)
            }
        }
        lastError = message
        finish(showing: .error(message), hideAfter: 4)
    }

    // MARK: - Processing

    private func process(record initial: DictationRecord, pipeline: TranscriptionPipeline, generation: Int,
                         dictation: DictationSettings, retrying before: DictationRecord? = nil, quietly: Bool = false) async {
        var record = initial
        let sent = contextSent
        let started = ProcessInfo.processInfo.systemUptime
        // Moves the bar as the speech-to-text chunks still out come back.
        let bar = quietly ? nil : hud.model.bar
        let watch = Task { @MainActor in
            while let bar, !Task.isCancelled {
                if let counts = pipeline.transcriptionProgress() {
                    bar.reach(.transcribing(done: counts.done, total: counts.total))
                }
                try? await Task.sleep(nanoseconds: 50_000_000)
            }
        }
        defer { watch.cancel() }
        do {
            let raw = try await pipeline.finish()
            watch.cancel()
            // Cancelled (and maybe a new dictation started) while the text came back: `cancel` has dealt with this one.
            guard isCurrent(generation) else { return }
            bar?.reach(.transcribed)
            record.timing = DictationRecord.Timing(transcription: ProcessInfo.processInfo.systemUptime - started)
            if before != nil { record.timing?.rerun = (quietly ? Reliability.Rerun.itself : .user).rawValue }
            let backupChunks = pipeline.backupChunkCount()
            if backupChunks > 0 { record.timing?.transcriptionBackupChunks = backupChunks }
            record.timing?.speculativeTail = pipeline.tailWasSpeculative
            record.timing?.lastChunkRoute = pipeline.lastChunkUsedBackup.map { $0 ? "backup" : "primary" }
            if pipeline.tailWasSpeculative {
                note(String(format: "last segment transcribed ahead of time: text %.2fs after release",
                            ProcessInfo.processInfo.systemUptime - started))
            }
            record.chunkTexts = pipeline.completedTranscripts()
            noteOfflineChunks(&record, pipeline: pipeline)
            // With "new line" and "new paragraph" said on their own as line breaks: what goes in when it isn't cleaned up.
            let layout = laidOutTranscript(raw)
            record.rawText = layout.text
            // A new transcript supersedes a clean-up from an earlier run (a retry): History mustn't show that one if this
            // run inserts the raw text (clean-up off or failed). A retry that fails before this keeps the old result.
            record.polishedText = nil
            // And so does what its snippets put in: expanded again from this run's text, with the snippets as they are now.
            record.insertedText = nil
            record.error = nil
            record.failure = nil
            guard !raw.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
                record.status = .done
                account(&record, pipeline: pipeline, polished: nil, discarded: takeDiscardedPolishes(), context: sent)
                // A retry that hears nothing (another model, another language) doesn't take the text the entry has.
                if let before, before.isKeptThroughRetry { record = record.putBack(before) }
                save(record, quietly: quietly)
                if quietly { return }
                finish(showing: .error(L("没有识别到语音", "No speech detected")), hideAfter: 2)
                return
            }
            if let before {
                // The text a retry replaces is kept as its newest earlier version, as a redo keeps it, and as a file's is.
                record.versionLabel = nil
                if before.isKeptThroughRetry {
                    record.keep(before.currentVersion(label: before.currentLabel(strength: dictation.effectiveStrength)))
                }
            }
            if record.isCommand {
                await editSelection(record: &record, pipeline: pipeline, generation: generation, dictation: dictation)
            } else if record.isAsk {
                await answerQuestion(record: &record, pipeline: pipeline, generation: generation, dictation: dictation)
            } else {
                await polishAndDeliver(record: &record, layout: layout, pipeline: pipeline, generation: generation,
                                       dictation: dictation, contextSent: sent, retrying: before, quietly: quietly)
            }
        } catch let failure as PipelineFailure {
            guard isCurrent(generation) else { return }
            AppLog.info("session", "\(record.id) transcription failed: \(failure.failedChunks.count) segment(s), \(Diagnostics.errorKind(failure.underlying) ?? "error")")
            record.chunkTexts = pipeline.completedTranscripts()
            noteOfflineChunks(&record, pipeline: pipeline)
            record.rawText = failure.partialText
            record.status = .failed
            record.error = failure.localizedDescription
            record.failure = record.isRequest ? nil : AutoRetry.mark(errors: failure.errors, before: record.failure, now: Date())
            account(&record, pipeline: pipeline, polished: nil, discarded: takeDiscardedPolishes(), context: sent)
            if let before, before.isKeptThroughRetry {
                return finishRetryPutBack(record, before: before, error: failure.localizedDescription)
            }
            save(record, quietly: quietly)
            if quietly { return }
            lastError = failure.localizedDescription
            // An edit can't be retried: its selection isn't kept.
            finish(showing: .error(record.isAsk
                                   ? L("转写失败，问题没有发出", "Transcription failed — the question wasn't sent")
                                   : record.isCommand
                                   ? L("转写失败，选中的文字没有改动", "Transcription failed — your text is unchanged")
                                   : L("转写失败，可在菜单栏重试", "Failed — retry from the menu bar")), hideAfter: 4)
        } catch {
            if APIError.from(error) == .cancelled || !isCurrent(generation) { return }
            AppLog.info("session", "\(record.id) failed: \(AppLog.kind(of: error))")
            record.status = .failed
            record.error = error.localizedDescription
            record.failure = nil
            account(&record, pipeline: pipeline, polished: nil, discarded: takeDiscardedPolishes(), context: sent)
            if let before, before.isKeptThroughRetry {
                return finishRetryPutBack(record, before: before, error: error.localizedDescription)
            }
            save(record, quietly: quietly)
            if quietly { return }
            lastError = error.localizedDescription
            finish(showing: .error(error.localizedDescription), hideAfter: 5)
        }
    }

    /// A retry failed on an entry that has its text: that stays (see `RedoVersions.keptThroughRetry`), and the capsule says so.
    private func finishRetryPutBack(_ record: DictationRecord, before: DictationRecord, error: String) {
        note("retry failed: the entry keeps its text")
        history.update(record.putBack(before))
        lastError = error
        finish(showing: .error(L("重新转写失败，记录没有改动", "Couldn't re-transcribe — the entry is unchanged")), hideAfter: 4)
    }

    /// Notes which of the record's chunks were recognised on this Mac in the provider's place (see `OfflineFallback`):
    /// those this run reused (`retry` kept them) and this run's own.
    private func noteOfflineChunks(_ record: inout DictationRecord, pipeline: TranscriptionPipeline) {
        let fresh = pipeline.offlineChunks()
        if !fresh.isEmpty { note("network unavailable: \(fresh.count) segment(s) recognised on this Mac") }
        let chunks = Set(record.onDeviceChunks ?? []).union(fresh).filter { record.chunkTexts[$0] != nil }
        record.onDeviceChunks = chunks.isEmpty ? nil : chunks.sorted()
    }

    /// `layout`: the record's transcript laid out (see `SpokenLayout.layout`). A line break said at the very start or end
    /// stays out of the clean-up, whose answer is trimmed, and goes back on around its text.
    private func polishAndDeliver(record: inout DictationRecord, layout: SpokenLayout.LaidOut, pipeline: TranscriptionPipeline,
                                  generation: Int, dictation: DictationSettings, contextSent sent: ContextSent,
                                  retrying before: DictationRecord? = nil, quietly: Bool = false) async {
        let begun = ProcessInfo.processInfo.systemUptime
        var text = layout.body
        var notice: String?
        var polished: SegmentedPolishResult?
        // A translation that couldn't be used, set aside for the clean-up: billed all the same.
        var setAside: SegmentedPolishResult?
        // The translation's (and clean-up's) answers as they come in, counted even if Esc then stops the clean-up.
        let ledger = PolishLedger()
        polishLedger = ledger
        // The text going in is a translation: the user's edits to it say nothing about what speech recognition misheard.
        var translated = false
        let translation = record.translation

        // A custom mode's (WO-124): one request with the mode's instruction. When it fails, or the mode is gone (a retry),
        // the ordinary clean-up below goes in instead, as a translation falls back.
        let custom = record.isCustom ? settings.customMode(id: record.customModeID) : nil
        let customName = record.customModeName ?? custom?.name ?? ""
        var customFailed = record.isCustom && custom == nil
        record.modeFault = nil
        record.modeMissing = nil
        if let custom, !layout.body.allSatisfy(\.isWhitespace) {
            stopCursorContextRead()
            // WO-152: the context the mode takes, of this recording only (a retry sends none). Never logged.
            var modeContextText = ""
            if modeContextRecord == record.id { modeContextText = await releasedModeContext(for: custom) }
            // WO-161: the mode's own model, when it has one that's the clean-up provider's (WO-166). Its ID isn't secret.
            let ownModel = CustomModes.model(of: custom, provider: settings.polishProvider)
            if let ownModel {
                note("mode model: \(ownModel)")
            } else if custom.model != nil {
                note("mode model: another provider's → the clean-up's")
            }
            // WO-144: the mode's request started while the speaker paused, when it's for this very transcript, mode and
            // instruction (see `ModeSpeculation.reuses`); otherwise it's dropped, and billed if it's in.
            let released = ModeSpeculation(transcript: layout.text, modeID: custom.id, instruction: custom.instruction,
                                           translation: translation?.id, context: modeContextText, model: ownModel ?? "",
                                           aboutMe: settings.aboutMe, examples: custom.examples ?? [])
            var adopted: SpeculativeMode?
            if let speculative = speculativeMode {
                let same = speculative.layout == layout
                if same, ModeSpeculation.adopts(speculated: speculative.key, released: released, state: speculative.outcome.state) {
                    speculativeMode = nil
                    adopted = speculative
                } else if same, ModeSpeculation.reuses(speculated: speculative.key, released: released) {
                    // WO-148: one that already failed with an error gets the mode's own attempt now (nothing to bill). The
                    // clean-up its failure started stays for the fallback below.
                    note("mode request started ahead of time failed earlier → sent again")
                    dropSpeculativeMode()
                } else {
                    note("mode request started ahead of time dropped (the transcript, mode or instruction changed)")
                    dropSpeculativeMode()
                }
            }
            // A clean-up started when that request failed (see `modeSpeculationFailed`) stays for the fallback below, if
            // it's of this transcript.
            if let speculative = speculativePolish, speculative.layout != layout || speculative.translation != nil {
                dropSpeculativePolish()
            }
            dropEarlyPolish()
            // Saved while the request runs, so the transcript survives a crash.
            saveTranscript(record, quietly: quietly)
            do {
                var ahead = 0.0
                let outcome: SegmentedPolishResult
                if let adopted {
                    // What it streams from now on moves this dictation's bar.
                    adopted.partials.target = onPolishPartial(expected: layout.body)
                    ahead = ProcessInfo.processInfo.systemUptime - adopted.startedAt
                    let transcription = record.timing?.transcription ?? 0
                    record.timing?.polishHeadStart = max(0, ahead - transcription)
                    note(String(format: "mode request started ahead of time (%.2fs ago) taken over", ahead))
                    let running = adopted.task
                    outcome = try await withTaskCancellationHandler {
                        try await running.value
                    } onCancel: {
                        running.cancel()
                    }
                } else {
                    outcome = try await customAnswer(layout.body, mode: custom, dictation: dictation, context: modeContextText,
                                                     onReceived: quietly ? nil : onPolishPartial(expected: layout.body))
                }
                ledger.add(outcome)
                if outcome.fallbacks.isEmpty {
                    polished = outcome
                    noteTiming(of: outcome, ahead: ahead, in: &record, what: "custom mode")
                    text = outcome.text
                    record.polishedText = layout.around(outcome.text)
                    record.modeFault = outcome.fault?.rawValue
                    record.modeMissing = outcome.missing
                    if let fault = outcome.fault { note("custom mode: likely fault (\(fault.rawValue))") }
                    record.status = .done
                    // The text going in is the mode's rewrite: edits to it say nothing about what was misheard.
                    translated = true
                } else {
                    setAside = outcome
                    customFailed = true
                    note("custom mode unusable (\(outcome.fallbacks.first?.fallback?.rawValue ?? "failed")) → clean-up")
                }
            } catch {
                if APIError.from(error) == .cancelled {
                    // `stopRecovery` has counted it, and the entry may be someone else's by now.
                    if quietly { return }
                    let billed = ledger.all
                    guard !billed.isEmpty else { return }
                    account(&record, pipeline: pipeline, polished: nil, discarded: billed, context: sent)
                    history.update(record.stopped(retrying: before))
                    return
                }
                AppLog.info("session", "\(record.id) custom mode failed: \(AppLog.kind(of: error))")
                customFailed = true
            }
        }
        // Stopped meanwhile: what follows would reach into the dictation that took its place.
        if quietly, !isCurrent(generation) { return }
        if customFailed {
            record.error = L("未能运行“\(customName)”", "Couldn't run “\(customName)”")
        }

        // Nothing to clean up when all that was said was "new line". A custom mode's that went in has nothing left to do.
        if custom == nil || customFailed, dictation.polishEnabled || translation != nil,
           !layout.body.allSatisfy(\.isWhitespace) {
            // When the speaker paused before letting go and said nothing more, the clean-up (or translation) of this very
            // transcript started while they were still holding the key: take it over (often it's already done).
            let polishing: Task<SegmentedPolishResult, Error>
            var ahead = 0.0
            // What came in by now is what goes: a read still out is dropped, so no later request differs from this one.
            stopCursorContextRead()
            let context = cursorContext
            // One that already failed (while recording) gets a fresh attempt instead, and so does one started before the
            // text around the cursor was in.
            if let speculative = speculativePolish, speculative.layout == layout, speculative.translation == translation,
               speculative.context == context, !speculative.outcome.failed {
                speculativePolish = nil
                polishing = speculative.task
                // What it streams from now on moves this dictation's bar.
                speculative.partials.target = onPolishPartial(expected: layout.body)
                ahead = ProcessInfo.processInfo.systemUptime - speculative.startedAt
                let transcription = record.timing?.transcription ?? 0
                record.timing?.polishHeadStart = max(0, ahead - transcription)
                note(String(format: "clean-up started %.2fs ago, while recording", ahead))
            } else {
                dropSpeculativePolish()
                let body = layout.body, dictated = layout.dictatedBreaks
                let onReceived = quietly ? nil : onPolishPartial(expected: body)
                let early = earlyPolish
                polishing = Task {
                    try await self.polish(body, with: dictation, translation: translation, context: context, sent: sent,
                                          dictatedLineBreaks: dictated, onReceived: onReceived, early: early)
                }
            }
            // Saved while the clean-up runs, so the transcript survives a crash.
            saveTranscript(record, quietly: quietly)
            do {
                if let translation {
                    // The translation, or when it can't be used as it is, the clean-up (when that's on): one more request.
                    let body = layout.body, dictated = layout.dictatedBreaks
                    let onReceived = quietly ? nil : onPolishPartial(expected: body)
                    var cleanUp: (@Sendable () async throws -> SegmentedPolishResult)?
                    if dictation.polishEnabled {
                        cleanUp = { [weak self] () async throws -> SegmentedPolishResult in
                            guard let self else { throw APIError.cancelled }
                            return try await self.polish(body, with: dictation, translation: nil, context: context, sent: sent,
                                                         dictatedLineBreaks: dictated, onReceived: onReceived)
                        }
                    }
                    let outcome = try await withTaskCancellationHandler {
                        try await TranslatedPolish.run(translate: { try await polishing.value }, cleanUp: cleanUp,
                                                       ledger: ledger)
                    } onCancel: {
                        polishing.cancel()
                    }
                    if outcome.translated, let translatedResult = outcome.translation {
                        polished = translatedResult
                        noteTiming(of: translatedResult, ahead: ahead, in: &record, what: "translation → \(translation.id)")
                        text = translatedResult.text
                        record.polishedText = layout.around(translatedResult.text)
                        record.status = .done
                        translated = true
                    } else {
                        setAside = outcome.translation
                        let fallback = outcome.translationFallback ?? .failed
                        let reason = outcome.translationError?.localizedDescription ?? fallback.translationReason
                        record.error = L("未能翻译：\(reason)", "Couldn't translate: \(reason)")
                        // The wait after the key was released, both requests together.
                        record.timing?.polish = ProcessInfo.processInfo.systemUptime - begun
                        record.timing?.polishModel = (outcome.cleanUp ?? outcome.translation)?.model
                        record.timing?.usedBackup = (outcome.cleanUp ?? outcome.translation)?.usedBackup
                        polished = outcome.cleanUp
                        if let cleaned = outcome.cleanUp, cleaned.fallbacks.count < cleaned.parts.count {
                            note("translation unusable (\(fallback.rawValue)) → clean-up inserted")
                            notice = L("未能翻译，已插入整理后的原文", "Couldn't translate — inserted the clean-up")
                            text = cleaned.text
                            record.polishedText = layout.around(cleaned.text)
                            record.status = .done
                        } else {
                            note("translation unusable (\(fallback.rawValue)) → inserted as spoken")
                            notice = L("未能翻译，已插入原文", "Couldn't translate — inserted as spoken")
                            record.status = .polishFailed
                        }
                    }
                } else {
                    let outcome = try await withTaskCancellationHandler {
                        try await polishing.value
                    } onCancel: {
                        polishing.cancel()
                    }
                    ledger.add(outcome)
                    polished = outcome
                    noteTiming(of: outcome, ahead: ahead, in: &record, what: "polish")
                    if outcome.earlyParts > 0 {
                        record.timing?.polishPartsEarly = outcome.earlyParts
                        record.timing?.polishParts = outcome.parts.count
                        note("clean-up: \(outcome.earlyParts) of \(outcome.parts.count) parts sent while recording")
                    }
                    let fallbacks = outcome.fallbacks
                    if fallbacks.count == outcome.parts.count {
                        // Cut off, an answer, a summary or a translation rather than the speaker's text, part after part.
                        notice = L("未整理，已插入原文", "Inserted without clean-up")
                        record.error = fallbacks.lazy.compactMap(\.error).first?.localizedDescription
                        record.status = .polishFailed
                    } else {
                        // A part whose clean-up was unusable goes in as spoken, between the parts that were cleaned up.
                        if !fallbacks.isEmpty { notice = L("部分未整理，已插入原文", "Partly inserted without clean-up") }
                        text = outcome.text
                        record.polishedText = layout.around(outcome.text)
                        record.status = .done
                    }
                }
            } catch {
                if APIError.from(error) == .cancelled {
                    if quietly { return }
                    // Esc while the clean-up ran after a translation that couldn't be used: nothing goes in, but that
                    // translation was billed. (`cancel` has kept the record as cancelled; so it stays, now with its cost.)
                    let billed = ledger.all
                    guard !billed.isEmpty else { return }
                    account(&record, pipeline: pipeline, polished: nil, discarded: billed, context: sent)
                    history.update(record.stopped(retrying: before))
                    return
                }
                // With no network, said as such: there was nothing to fix.
                notice = APIError.from(error).networkFailure == .noConnection || NetworkStatus.shared.isDown
                    ? L("离线，已插入未整理的文字", "Offline — inserted without clean-up")
                    : L("整理失败，已插入原文", "Clean-up failed — inserted raw text")
                AppLog.info("session", "\(record.id) clean-up failed: \(AppLog.kind(of: error))")
                record.error = error.localizedDescription
                record.status = .polishFailed
            }
        } else {
            record.status = .done
        }
        if customFailed {
            // The clean-up went in in the mode's place, or the transcript as spoken.
            notice = record.status == .done && record.polishedText != nil
                ? L("未能运行“\(customName)”，已插入整理后的文字", "Couldn't run “\(customName)” — inserted the clean-up")
                : L("未能运行“\(customName)”，已插入原文", "Couldn't run “\(customName)” — inserted as spoken")
            if record.status == .done, record.error == nil {
                record.error = L("未能运行“\(customName)”", "Couldn't run “\(customName)”")
            }
        }
        if record.status == .polishFailed { record.polishedText = nil }
        // WO-60: the vocabulary's "heard → written" pairs, in code, on the clean-up (or the transcript when it's off). The
        // clean-up's text in History has them; without one, History's transcript stays as heard and what went in has them.
        let written = text
        let replaced = VocabularyEntry.replace(text, pairs: settings.vocabularyReplacements)
        if replaced.count > 0 {
            note("vocabulary: \(replaced.count) replacement(s)")
            text = replaced.text
            if record.polishedText != nil { record.polishedText = layout.around(text) }
        }
        // Snippets go in here, in code, never through the clean-up: a model would paraphrase or translate a long expansion,
        // and its guards would take one for an answer. History keeps what was said (word counts go by it) and what went in.
        // WO-94: their variables are put in now, the clipboard read only if one that goes in asks for it (never for an entry
        // sent again by itself: what's on the clipboard hours later has nothing to do with it).
        let snippetResult = SnippetExpander.expand(text, with: settings.snippets, variables: snippetVariables(readsClipboard: !quietly))
        let expanded = snippetResult.text
        // Scalar by scalar: an expansion that is the trigger in another composition is still a change (as on Windows).
        // Kept with the line breaks said around it, as it goes in.
        let shown = record.polishedText == nil ? written : text
        record.insertedText = expanded.unicodeScalars.elementsEqual(shown.unicodeScalars) ? nil : layout.around(expanded)
        text = expanded

        if quietly, !isCurrent(generation) { return }
        // Taken now: once the text is in, the next dictation may already be collecting its own.
        let discarded = takeDiscardedPolishes() + (setAside.map { [$0] } ?? [])
        if !quietly, isCurrent(generation) {
            if notice == nil { notice = takeInterruption(of: record.id) }
            hud.model.bar.reach(.delivered)
            let transcription = record.timing?.transcription ?? 0
            record.timing?.delivered = transcription + ProcessInfo.processInfo.systemUptime - begun
            record.timing?.delivery = await deliver(layout.around(text), notice: notice, generation: generation,
                                                    dictation: dictation, watchEdits: !translated,
                                                    caret: snippetResult.caretFromEnd > 0 ? (expanded: expanded, fromEnd: snippetResult.caretFromEnd) : nil)
            // Said after what the capsule says about the text itself (WO-205, WO-165).
            if let custom, !customFailed, let polished, !Task.isCancelled {
                tellAbout(polished, mode: custom, record: record.id)
            }
        }
        // Esc came before the text was in place (or while it went in): `cancel` has kept the record as cancelled, and
        // so it stays, now with its clean-up.
        let stopped = Task.isCancelled
        if stopped { record.status = .cancelled }
        if before != nil { record.earlierVersions = RedoVersions.without(record.outputText, in: record.earlierVersions) }
        // Costs, the usage ledger and History are written once the text is in place: nobody is waiting on them.
        let counted = record.counted == true
        account(&record, pipeline: pipeline, polished: polished, discarded: discarded, context: sent)
        if stopped { record = record.stopped(retrying: before) }
        save(record, quietly: quietly)
        // Counted just now: it finished for the first time (a retry of one already counted isn't new).
        if !counted, record.counted == true { StyleLearner.shared.dictationFinished(record) }
    }

    /// `transcript` with the layout commands said in it as line breaks, unless they're switched off (see `SpokenLayout`).
    private func laidOutTranscript(_ transcript: String) -> SpokenLayout.LaidOut {
        SpokenLayout.layout(transcript, enabled: settings.spokenLayoutCommands)
    }

    // MARK: - Editing a selection

    /// Command mode, once the instruction is transcribed: the selection read when the chord was pressed is edited by it
    /// (see `SelectionCommand`), and the rewrite pasted over it (see `deliverEdit`); an answer to a question about the
    /// text is shown and copied instead. Nothing is pasted when the selection couldn't be read, the rewrite can't be used
    /// (cut off, a refusal, nothing), or the model changed nothing; nor once Esc or the screen locking came first.
    /// `dictation`: the settings it was started with, whose clean-up preferences the edit follows too.
    private func editSelection(record: inout DictationRecord, pipeline: TranscriptionPipeline, generation: Int,
                               dictation: DictationSettings) async {
        let begun = ProcessInfo.processInfo.systemUptime
        // The edit's answer once it's in, counted even if Esc then stops it from going in.
        let ledger = PolishLedger()
        polishLedger = ledger
        // Read by ⌘C, the selection is only being read now that the keys are up.
        let reading = await selectionRead?.value
        // Esc (or a new dictation) meanwhile: `cancel` has dealt with this one.
        guard isCurrent(generation) else { return }
        guard let reading, case let .selection(selection, source) = reading.read, let place = reading.place else {
            let reason: SelectionRefusal
            if case let .refused(refusal) = reading?.read { reason = refusal } else { reason = .noSelection }
            note("command mode: selection refused (\(reason)) after recording")
            record.status = .polishFailed
            record.error = reason.message
            account(&record, pipeline: pipeline, polished: nil, discarded: takeDiscardedPolishes())
            history.update(record)
            finish(showing: .error(reason.message), hideAfter: 3)
            return
        }
        record.selectionLength = selection.count
        // Saved while the edit runs, so the instruction survives a crash.
        history.update(record)

        let polished: SegmentedPolishResult
        do {
            polished = try await edit(selection, by: record.rawText, instructions: dictation.extraInstructions,
                                      onReceived: onPolishPartial(expected: selection))
            ledger.add(polished)
        } catch {
            // Esc: `cancel` has kept the record as cancelled.
            if APIError.from(error) == .cancelled || !isCurrent(generation) { return }
            record.status = .polishFailed
            record.error = L("未能编辑：", "Couldn't edit: ") + error.localizedDescription
            account(&record, pipeline: pipeline, polished: nil, discarded: takeDiscardedPolishes())
            history.update(record)
            finish(showing: .error(L("未能编辑选中的文字：", "Couldn't edit the selection: ") + error.localizedDescription),
                   hideAfter: 5)
            return
        }
        noteTiming(of: polished, ahead: 0, in: &record, what: "edit of a selection")
        if isCurrent(generation) {
            hud.model.bar.reach(.delivered)
            let transcription = record.timing?.transcription ?? 0
            record.timing?.delivered = transcription + ProcessInfo.processInfo.systemUptime - begun
            if let fallback = polished.fallbacks.first?.fallback {
                note("edit unusable (\(fallback.rawValue)) → nothing pasted")
                record.status = .polishFailed
                record.error = L("未能编辑：\(fallback.commandReason)", "Couldn't edit: \(fallback.commandReason)")
                finish(showing: .error(L("未能编辑：\(fallback.commandReason)，选中的文字没有改动",
                                         "Couldn't edit: \(fallback.commandReason). Your text is unchanged")), hideAfter: 4)
            } else {
                record.status = .done
                // Neither is kept in History: both come from the selection (see `SelectionCommand.recordMode`).
                switch SelectionCommand.reply(polished.text, selection: selection) {
                case let .answer(answer):
                    TextInserter.copyToClipboard(answer)
                    record.timing?.delivery = "answered"
                    finish(showing: .answer(answer), hideAfter: 4)
                case let .rewrite(rewrite):
                    if SelectionCommand.isUnchanged(selection: selection, rewrite: rewrite) {
                        record.timing?.delivery = "unchanged"
                        finish(showing: .error(L("没有需要修改的地方", "Nothing to change")), hideAfter: 2.5)
                    } else {
                        record.timing?.delivery = await deliverEdit(
                            SelectionCommand.replacement(for: selection, rewrite: rewrite), at: place, original: selection,
                            source: source, mark: reading.mark, generation: generation)
                    }
                }
            }
        }
        // Esc came before the text was in place (or while it went in): `cancel` has kept the record as cancelled, and
        // so it stays, now with its edit.
        if Task.isCancelled { record.status = .cancelled }
        if record.status == .polishFailed { record.polishedText = nil }
        account(&record, pipeline: pipeline, polished: polished, discarded: takeDiscardedPolishes())
        history.update(record)
    }

    // MARK: - Asking by voice

    /// A question's recording: reads the selection in the app in front, which the question is then about (see
    /// `AskCommand`). Unlike an edit's, none is fine: the question is asked on its own. Read by ⌘C, it's only known once
    /// the Ask shortcut is let go of.
    private func readAskSelection() {
        let front = NSWorkspace.shared.frontmostApplication
        // The keys to wait for before ⌘C: the Ask shortcut's, or the hotkey's from the panel (none held then).
        let keys = settings.shortcut(for: .ask) ?? settings.hotkey
        let timeout = TimeInterval(max(1, settings.maxRecordingMinutes) * 60 + 10)
        selectionRead = Task {
            guard let place = await SelectedText.Place.front(front) else {
                return SelectionReading(place: nil, read: .refused(.noSelection), mark: .now())
            }
            let read = await SelectedText.read(at: place, releasing: keys, releaseTimeout: timeout)
            return SelectionReading(place: place, read: read, mark: SelectedText.InputMark.now())
        }
    }

    /// Once the question is transcribed: its answer streams into the card above the capsule (see `AskCardController`),
    /// with Insert, Copy and Open in Scratchpad. Nothing goes in on its own. About the selection read as it started, if
    /// there was one; a selection too long to send stops it, and says so. History keeps it as a question, the answer in
    /// its details.
    private func answerQuestion(record: inout DictationRecord, pipeline: TranscriptionPipeline, generation: Int,
                                dictation: DictationSettings) async {
        let begun = ProcessInfo.processInfo.systemUptime
        let ledger = PolishLedger()
        polishLedger = ledger
        let reading = await selectionRead?.value
        guard isCurrent(generation) else { return }
        var selection: String?
        switch reading?.read {
        case let .selection(text, _)?: selection = text
        case let .refused(.tooLong(count))?:
            let reason = SelectionRefusal.tooLong(count)
            note("ask: selection too long (\(count) characters)")
            record.status = .polishFailed
            record.error = reason.message
            account(&record, pipeline: pipeline, polished: nil, discarded: takeDiscardedPolishes())
            history.update(record)
            finish(showing: .error(reason.message), hideAfter: 3)
            return
        default: selection = nil
        }
        record.selectionLength = selection?.count
        history.update(record)
        // Its length only: the selection stays out of the log.
        note("ask: " + (selection.map { "about a selection of \($0.count) characters" } ?? "no selection"))

        let followsUp = askFollowsUp
        if let followsUp { note("ask: a follow-up, question \(followsUp.nextQuestionNumber), carrying \(followsUp.turns.count) earlier") }
        askCard.begin(question: record.rawText, selectionLength: selection?.count, followUpTo: followsUp?.firstQuestion,
                      followUpNumber: followsUp?.nextQuestionNumber ?? 2, anchor: hud.cardAnchor)
        let card = askCard
        let streamed = selection
        let bar = hud.model.bar
        let partial: @Sendable (String) -> Void = { text in
            let shown = Prompts.sanitizeAskOutput(text, selection: streamed)
            DispatchQueue.main.async {
                MainActor.assumeIsolated {
                    bar.reach(.polishing(received: text.utf16.count, expected: 400))
                    card.stream(shown)
                }
            }
        }
        let polished: SegmentedPolishResult
        do {
            polished = try await ask(record.rawText, about: selection, earlier: followsUp?.turns ?? [],
                                     instructions: dictation.extraInstructions, onPartial: partial)
            ledger.add(polished)
        } catch {
            // The answer it followed up on comes back (WO-96), or a question of its own's card goes.
            if APIError.from(error) == .cancelled || !isCurrent(generation) {
                askCard.endWithoutAnswer()
                return
            }
            askCard.endWithoutAnswer()
            record.status = .polishFailed
            record.error = L("未能回答：", "Couldn't answer: ") + error.localizedDescription
            account(&record, pipeline: pipeline, polished: nil, discarded: takeDiscardedPolishes())
            history.update(record)
            finish(showing: .error(L("未能回答：", "Couldn't answer: ") + error.localizedDescription), hideAfter: 5)
            return
        }
        noteTiming(of: polished, ahead: 0, in: &record, what: "answer to a question")
        if isCurrent(generation) {
            let transcription = record.timing?.transcription ?? 0
            record.timing?.delivered = transcription + ProcessInfo.processInfo.systemUptime - begun
            if polished.text.isEmpty {
                askCard.endWithoutAnswer()
                record.status = .polishFailed
                record.error = L("模型没有给出答案", "The model gave no answer")
                finish(showing: .error(L("模型没有给出答案", "The model gave no answer")), hideAfter: 3)
            } else {
                record.status = .done
                record.answer = polished.text
                // The next Ask while this answer shows goes on from here (WO-88).
                askConversation = AskConversation.after(.answered, conversation: followsUp,
                                                        answered: (id: record.id, question: record.rawText,
                                                                   answer: polished.text))
                // Nothing went in: the card's buttons say what happens to it (see `showAnswer`).
                record.timing?.delivery = "answered"
                showAnswer(polished.text, recordID: record.id)
                reset()
                hud.finishWorking()
            }
        } else {
            askCard.endWithoutAnswer()
        }
        if Task.isCancelled { record.status = .cancelled }
        account(&record, pipeline: pipeline, polished: polished, discarded: takeDiscardedPolishes())
        history.update(record)
    }

    /// The whole answer in the card, with what its buttons do: Insert pastes it at the cursor of the app in front (the
    /// card never takes focus), Copy puts it on the clipboard, Open in Scratchpad keeps it in a new note. Each closes it.
    private func showAnswer(_ answer: String, recordID: String) {
        askCard.model.onInsert = { [weak self] in
            guard let self else { return }
            self.askCard.close()
            self.insertAnswer(answer, recordID: recordID)
        }
        askCard.model.onCopy = { [weak self] in
            guard let self else { return }
            self.askCard.close()
            TextInserter.copyToClipboard(answer)
            self.noteAnswerDelivery("copied", recordID: recordID)
            self.hud.show(.copied, autoHideAfter: 1.6)
        }
        askCard.model.onScratchpad = { [weak self] in
            guard let self else { return }
            self.askCard.close()
            ScratchpadWindowController.shared.show(note: answer)
            self.noteAnswerDelivery("scratchpad", recordID: recordID)
        }
        askCard.model.onClose = { [weak self] in self?.askCard.close() }
        // Its keys never close the card (WO-80); the tap keeps them from every app anyway.
        askCard.askKeyCode = { [weak self] in
            guard let self, let keys = self.settings.shortcut(for: .ask), !keys.isModifierOnly else { return nil }
            return keys.keyCode
        }
        askCard.finish(answer)
    }

    /// Insert: the answer goes in at the cursor as a dictation's text would, pasted with the clipboard put back; where it
    /// can't be, it stays on the clipboard and the capsule says so. Only between dictations.
    private func insertAnswer(_ answer: String, recordID: String) {
        guard state == .idle else { return }
        Task { [weak self] in
            guard let self else { return }
            let outcome = await TextInserter.insert(answer, restoreClipboard: self.settings.restoreClipboard,
                                                    shouldPaste: { self.state == .idle && !self.isLocked })
            self.note("answer → \(outcome)")
            switch outcome {
            case .pasted:
                self.noteAnswerDelivery("pasted", recordID: recordID)
            case .notPasted, .skipped:
                TextInserter.copyToClipboard(answer)
                self.noteAnswerDelivery("copied", recordID: recordID)
                self.hud.show(.copied, autoHideAfter: 1.6)
            case .noPermission:
                self.hud.show(.error(L("没有辅助功能权限，文字已复制到剪贴板",
                                       "No Accessibility permission — text copied to the clipboard")), autoHideAfter: 3)
            }
        }
    }

    /// Where the answer of question `recordID` went, for History's details.
    private func noteAnswerDelivery(_ delivery: String, recordID: String) {
        guard var stored = history.records.first(where: { $0.id == recordID }) else { return }
        stored.timing?.delivery = delivery
        history.update(stored)
    }

    /// The answer to `question` (about `selection`, if any), with the clean-up's provider, models and routes, and the
    /// speaker's clean-up preferences `instructions`. `meter`: a trial's.
    private func ask(_ question: String, about selection: String?, earlier: [AskTurn] = [], instructions: String,
                     meter: RequestMeter? = nil,
                     onPartial: (@Sendable (String) -> Void)? = nil) async throws -> SegmentedPolishResult {
        guard let endpoint = settings.polishEndpoint, settings.isConfigured(settings.polishProvider) else {
            throw APIError.missingAPIKey(settings.polishProvider.displayName)
        }
        var primary = route(endpoint, model: settings.polishModel, instructions: instructions, translation: nil,
                            selection: selection, ask: true)
        primary.options.earlier = earlier
        // WO-186: who is asking, as data; its own block in the system message.
        primary.options.aboutMe = settings.aboutMe
        let backup = settings.polishBackupEndpoint.map {
            var backup = route($0, model: settings.polishBackupModel, instructions: instructions, translation: nil,
                               selection: selection, ask: true)
            backup.options.earlier = earlier
            backup.options.aboutMe = settings.aboutMe
            return backup
        }
        return try await AskCommand.run(question: question, primary: primary, backup: backup, meter: meter, onPartial: onPartial)
    }

    /// The answer to `body` by custom mode `mode` (WO-124, see `CustomModes.run`): one request, with the backup route
    /// behind it, the instruction in its own prompt (`CustomModePrompt`), with who is speaking (Style's About me, WO-186).
    /// Neither the cursor's surroundings nor the speaker's style preferences go with it: the instruction is the speaker's own.
    /// `context`: the selection or the clipboard the mode takes (WO-152), "" for none, as a redo sends. `meter`: a redo's,
    /// told what each request is billed at (WO-167).
    private func customAnswer(_ body: String, mode: CustomMode, dictation: DictationSettings, context: String = "",
                              meter: RequestMeter? = nil,
                              onReceived: (@Sendable (Int) -> Void)? = nil) async throws -> SegmentedPolishResult {
        let routes = try customRoutes(mode: mode, dictation: dictation, context: context)
        return try await CustomModes.run(transcript: body, primary: routes.primary, backup: routes.backup,
                                         starred: settings.starredWords, meter: meter, onPartial: Self.lengths(onReceived))
    }

    /// The routes a mode's request goes by: the clean-up's provider with the mode's own model (WO-161) or the clean-up's,
    /// and the backup with its own, in the dictation's language, with the mode's instruction (`CustomModes.routes`). The
    /// one function for every mode's request (WO-144): a dictation's at release, the one started while the speaker paused,
    /// and a redo's, so a request taken over is the one release would have sent. The mode's model is asked for only while
    /// its provider is the clean-up's (WO-166), so it needs that provider's key, as the clean-up does; one the provider
    /// doesn't have fails as any model would, and the backup answers (WO-165) or the clean-up goes in instead (WO-124).
    private func customRoutes(mode: CustomMode, dictation: DictationSettings,
                              context: String = "") throws -> (primary: PolishRoute, backup: PolishRoute?) {
        guard let endpoint = settings.polishEndpoint, settings.isConfigured(settings.polishProvider) else {
            throw APIError.missingAPIKey(settings.polishProvider.displayName)
        }
        let model = CustomModes.model(of: mode, provider: endpoint.id) ?? settings.polishModel
        let primary = route(endpoint, model: model, instructions: "", translation: nil, spokenLanguage: dictation.language)
        let backup = settings.polishBackupEndpoint.map {
            self.route($0, model: self.settings.polishBackupModel, instructions: "", translation: nil,
                       spokenLanguage: dictation.language)
        }
        return CustomModes.routes(primary: primary, backup: backup, mode: mode, appPreferences: dictation.appPreferences,
                                  context: context, aboutMe: settings.aboutMe)
    }

    /// Pastes an edit over the selection it was made from, which the app's own undo then takes back. Only while it can
    /// go over that very selection (see `SelectionCommand.delivery`: the same app, window, tab and element in front, the
    /// same text still selected where Accessibility can tell, or else no click or key since it was read (`mark`),
    /// something that takes text, the screen unlocked); the app, the clicks and keys and the lock are checked once more
    /// right before ⌘V. Otherwise it goes to the clipboard, and the capsule says why. Returns how it went, for History.
    private func deliverEdit(_ text: String, at place: SelectedText.Place, original: String, source: SelectionSource,
                             mark: SelectedText.InputMark, generation: Int) async -> String {
        let canPaste = deliverByPaste && !isLocked
        let sameWindow = canPaste ? await place.isInFront() : false
        let selectionNow = sameWindow && source == .accessibility ? await SelectedText.selection(at: place) : nil
        // Asked off the main thread (see FocusProbe), only where the edit could still go over the selection.
        var editable = true
        if sameWindow { editable = await FocusProbe.focusedTarget() != .notEditable }
        let delivery = SelectionCommand.delivery(
            canPaste: canPaste, sameWindow: sameWindow, original: original, source: source, selectionNow: selectionNow,
            inputSinceRead: SelectedText.InputMark.now() != mark, editable: editable)
        guard isCurrent(generation) else { return "cancelled" }
        if case let .clipboard(reason) = delivery {
            note("edit → clipboard (\(reason))")
            TextInserter.copyToClipboard(text)
            finish(showing: .error(reason.message), hideAfter: 3)
            return "copied"
        }
        let outcome = await TextInserter.insert(text, restoreClipboard: settings.restoreClipboard, shouldPaste: {
            self.isCurrent(generation) && self.deliverByPaste && !self.isLocked
                && NSWorkspace.shared.frontmostApplication?.processIdentifier == place.pid
                && SelectedText.InputMark.now() == mark
        })
        guard isCurrent(generation) else {
            note("edit → \(outcome), but it was cancelled meanwhile")
            return "cancelled"
        }
        note("edit → \(outcome) in \(frontmostID)")
        switch outcome {
        case .pasted:
            reset()
            hud.finishWorking()
            return "pasted"
        case .notPasted:
            finish(showing: .copied, hideAfter: 1.6)
            return "failed"
        case .skipped:
            // The app, a click or key, or the lock changed just as ⌘V was due.
            TextInserter.copyToClipboard(text)
            let reason: SelectionCommand.ClipboardReason = !deliverByPaste || isLocked ? .locked
                : SelectedText.InputMark.now() != mark ? .selectionChanged : .movedAway
            finish(showing: .error(reason.message), hideAfter: 3)
            return "copied"
        case .noPermission:
            finish(showing: .error(L("没有辅助功能权限，文字已复制到剪贴板",
                                     "No Accessibility permission — text copied to the clipboard")), hideAfter: 3)
            return "failed"
        }
    }

    /// The edit of `selection` by `instruction`, with the clean-up's models and routes, and the speaker's clean-up
    /// preferences `instructions`.
    private func edit(_ selection: String, by instruction: String, instructions: String, meter: RequestMeter? = nil,
                      onReceived: (@Sendable (Int) -> Void)? = nil) async throws -> SegmentedPolishResult {
        guard let endpoint = settings.polishEndpoint, settings.isConfigured(settings.polishProvider) else {
            throw APIError.missingAPIKey(settings.polishProvider.displayName)
        }
        let primary = route(endpoint, model: settings.polishModel, instructions: instructions, translation: nil,
                            selection: selection)
        let backup = settings.polishBackupEndpoint.map {
            route($0, model: settings.polishBackupModel, instructions: instructions, translation: nil, selection: selection)
        }
        return try await SelectionCommand.run(instruction: instruction, primary: primary, backup: backup, meter: meter,
                                              onPartial: Self.lengths(onReceived))
    }

    /// Saves how long the clean-up (or translation) `outcome` took after the key was released (one started ahead of
    /// time had a head start of `ahead` seconds), and which model answered.
    private func noteTiming(of outcome: SegmentedPolishResult, ahead: Double, in record: inout DictationRecord, what: String) {
        let firstToken = max(0, outcome.firstTokenSeconds - ahead)
        let total = max(0, outcome.totalSeconds - ahead)
        record.timing?.polishFirstToken = firstToken
        record.timing?.polish = total
        record.timing?.polishModel = outcome.model
        record.timing?.usedBackup = outcome.usedBackup
        // A long dictation's parts asked on their own as well, billed though their answer wasn't used (see RaceBilling).
        let race = RaceBilling.tally(outcome.parts)
        record.timing?.polishExtraRequests = race.extra > 0 ? race.extra : nil
        record.timing?.polishExtraEstimated = race.estimated > 0 ? race.estimated : nil
        if race.extra > 0 { note("clean-up: \(race.extra) extra request(s) billed, \(race.estimated) of them at an estimate") }
        let fallbacks = outcome.fallbacks
        note(String(format: "%@: %@%@, %d part(s), first token %.2fs, total %.2fs", what, outcome.model,
                    outcome.usedBackup ? " (backup)" : "", outcome.parts.count, firstToken, total)
             + (fallbacks.isEmpty ? "" : "; unusable: " + fallbacks.map { $0.fallback?.rawValue ?? "" }.joined(separator: ", ")))
        AppLog.info("session", String(format: "%@ %@: %@%@, %d part(s), first token %.2fs, total %.2fs", record.id, what, outcome.model, outcome.usedBackup ? " (backup)" : "", outcome.parts.count, firstToken, total))
    }

    /// Whether the dictation `generation` is still the one under way, not cancelled or followed by another.
    private func isCurrent(_ generation: Int) -> Bool {
        session.isCurrent(generation) && !Task.isCancelled
    }

    /// Whether the app in front is no longer the one the recording was made for.
    private var focusMoved: Bool {
        guard let pasteTarget else { return false }
        return NSWorkspace.shared.frontmostApplication?.processIdentifier != pasteTarget
    }

    /// Whether the app in front gets the settings `dictation` runs with: the same app profile as the app it was started
    /// in, or like it none (see `DictationSettings.suit`). Without any profiles, always.
    private func suits(_ dictation: DictationSettings) -> Bool {
        dictation.suit(NSWorkspace.shared.frontmostApplication?.bundleIdentifier, in: settings.appProfiles)
    }

    // MARK: - Clean-up ahead of time

    /// A clean-up of `layout`'s body (or its translation into `translation`), started while recording, with the text
    /// around the cursor that was in by then. `raw`: the transcript it was laid out from.
    private struct SpeculativePolish {
        let raw: String
        let layout: SpokenLayout.LaidOut
        let translation: TranslationTarget?
        let context: String?
        let startedAt: TimeInterval
        let task: Task<SegmentedPolishResult, Error>
        let outcome: PolishOutcome
        let partials: PartialRelay
    }

    /// Where a clean-up started ahead of time says how much has come: nowhere until the dictation takes it over, so one
    /// that is dropped never moves the bar.
    private final class PartialRelay: @unchecked Sendable {
        private let lock = NSLock()
        private var _target: (@Sendable (Int) -> Void)?
        var target: (@Sendable (Int) -> Void)? {
            get { lock.withLock { _target } }
            set { lock.withLock { _target = newValue } }
        }
        func send(_ received: Int) { target?(received) }
    }

    /// `onReceived` for a request that hands its text over: told how long that is.
    private static func lengths(_ onReceived: (@Sendable (Int) -> Void)?) -> (@Sendable (String) -> Void)? {
        guard let onReceived else { return nil }
        return { onReceived($0.utf16.count) }
    }

    /// The answer of a clean-up started ahead of time, once it's in (a `Task`'s value can't be read without waiting).
    @MainActor private final class PolishOutcome {
        var result: SegmentedPolishResult?
        var failed = false
        /// It threw an error that isn't a cancel (WO-148: a mode's request that did gets its own attempt at release).
        var errored = false
        /// It was cancelled.
        var cancelled = false

        /// What became of it, for `ModeSpeculation.adopts` (WO-148).
        var state: SpeculationState {
            if errored { return .errored }
            if cancelled { return .cancelled }
            return result != nil ? .answered : .running
        }
    }

    /// The pipeline has the whole transcript the recording would give if it ended now (the speaker paused), or no longer
    /// has one (they went on). Starts cleaning that transcript up (or translating it, in translation mode), or running a
    /// mode's request on it (WO-144), so the text can be ready when the key is released.
    private func speculationChanged(_ transcript: String?) {
        guard state == .recording, mode != .command, mode != .ask else { return }
        // A mode's, its key's or an app profile's (WO-144): its own request, as release would send it.
        if mode == .custom || record?.isCustom == true {
            speculateMode(transcript)
            return
        }
        speculateCleanUp(transcript)
    }

    /// Starts cleaning up `transcript` (or translating it, in translation mode) ahead of time; nil: the speaker went on.
    private func speculateCleanUp(_ transcript: String?) {
        guard let dictation = dictationSettings, dictation.polishEnabled || mode == .translate else { return }
        // As the clean-up would be given it once the key is released (see `process`).
        let next = transcript.map { laidOutTranscript($0) }
        if next != nil, next == speculativePolish?.layout { return }
        dropSpeculativePolish()
        guard let transcript, let upcoming = next, !upcoming.body.allSatisfy(\.isWhitespace) else { return }
        let body = upcoming.body, dictated = upcoming.dictatedBreaks
        // Only a transcript short enough for one request: a long one would go out as several at every pause, and its
        // parts are cleaned up in parallel once the key is released anyway.
        guard !SegmentedPolish.needsParts(body) else { return }
        let outcome = PolishOutcome()
        let partials = PartialRelay()
        let translation = record?.translation
        let context = cursorContext
        let sent = contextSent
        let task = Task { [weak self] () async throws -> SegmentedPolishResult in
            guard let self else { throw APIError.cancelled }
            do {
                let result = try await self.polish(body, with: dictation, translation: translation, context: context,
                                                   sent: sent, dictatedLineBreaks: dictated, onReceived: { partials.send($0) })
                outcome.result = result
                return result
            } catch {
                outcome.failed = true
                throw error
            }
        }
        speculativePolish = SpeculativePolish(raw: transcript, layout: upcoming, translation: translation, context: context,
                                              startedAt: ProcessInfo.processInfo.systemUptime, task: task,
                                              outcome: outcome, partials: partials)
        note("clean-up started ahead of time (speaker paused)")
    }

    private func dropSpeculativePolish() {
        guard let speculative = speculativePolish else { return }
        speculativePolish = nil
        if let result = speculative.outcome.result { discardedPolishes.append(result) } else { speculative.task.cancel() }
    }

    // MARK: - A mode ahead of time (WO-144)

    /// A mode's request on `layout`'s body, started while recording with the very routes release sends it by
    /// (`customRoutes`). `key`: what it ran on and with, for `ModeSpeculation.reuses`. `raw`: the transcript it was laid
    /// out from.
    private struct SpeculativeMode {
        let raw: String
        let layout: SpokenLayout.LaidOut
        let key: ModeSpeculation
        let number: Int
        let startedAt: TimeInterval
        let task: Task<SegmentedPolishResult, Error>
        let outcome: PolishOutcome
        let partials: PartialRelay
    }

    /// Starts the recording's mode's request on `transcript` ahead of time; nil: the speaker went on. A pause on the same
    /// transcript keeps the one out: one request per pause. Only a transcript short enough for one request (as the
    /// clean-up's), with the clean-up model set up, and not while this month's spend is near the limit.
    private func speculateMode(_ transcript: String?) {
        guard let dictation = dictationSettings, let custom = settings.customMode(id: record?.customModeID) else {
            dropSpeculativeMode()
            return
        }
        let next = transcript.map { laidOutTranscript($0) }
        // WO-152: with the context it has by now; WO-157: none starts before the context is in (below).
        let modeContextText = speculativeModeContext(for: custom)
        let contextReady = modeContextReady(for: custom)
        let key = next.map { ModeSpeculation(transcript: $0.text, modeID: custom.id, instruction: custom.instruction,
                                             context: modeContextText,
                                             model: CustomModes.model(of: custom, provider: self.settings.polishProvider) ?? "",
                                             aboutMe: self.settings.aboutMe, examples: custom.examples ?? []) }
        if let next, let key, let out = speculativeMode, out.layout == next,
           ModeSpeculation.reuses(speculated: out.key, released: key) { return }
        if speculativeMode != nil, transcript == nil { note("mode request started ahead of time dropped (speaker went on)") }
        dropSpeculativeMode()
        // A clean-up started when an earlier one failed (`modeSpeculationFailed`) is of a transcript the speaker went on from.
        if let stale = speculativePolish, stale.layout != next { dropSpeculativePolish() }
        guard let transcript, let upcoming = next, let key, !upcoming.body.allSatisfy(\.isWhitespace),
              !SegmentedPolish.needsParts(upcoming.body) else { return }
        // WO-157: a request keyed without the selection would be dropped (and billed) at release once it's in: none starts
        // until the read has finished, and a pause skipped for it doesn't count toward the limit.
        if !contextReady {
            if !modeSelectionWaitNoted { note("mode request ahead of time waits for the selection") }
            modeSelectionWaitNoted = true
            return
        }
        // WO-155: a mode's answer is long, and a cancelled one is still billed by the provider: at most a few per dictation.
        if modeRequestsAhead >= CustomModes.speculationLimit {
            if !modeRequestsAheadCapped {
                note("mode request ahead of time skipped (\(CustomModes.speculationLimit) already this dictation)")
            }
            modeRequestsAheadCapped = true
            return
        }
        guard CustomModes.speculates(spend: UsageStore.shared.monthlySpend, started: modeRequestsAhead,
                                     contextReady: contextReady),
              settings.polishEndpoint != nil, settings.isConfigured(settings.polishProvider) else { return }
        modeRequestsAhead += 1
        modeSpeculations += 1
        let number = modeSpeculations
        let outcome = PolishOutcome()
        let partials = PartialRelay()
        let body = upcoming.body
        let task = Task { [weak self] () async throws -> SegmentedPolishResult in
            guard let self else { throw APIError.cancelled }
            do {
                let result = try await self.customAnswer(body, mode: custom, dictation: dictation, context: modeContextText,
                                                         onReceived: { partials.send($0) })
                outcome.result = result
                if !result.fallbacks.isEmpty {
                    outcome.failed = true
                    self.modeSpeculationFailed(number)
                }
                return result
            } catch {
                outcome.failed = true
                if APIError.from(error) != .cancelled {
                    outcome.errored = true
                    self.modeSpeculationFailed(number)
                } else {
                    outcome.cancelled = true
                }
                throw error
            }
        }
        speculativeMode = SpeculativeMode(raw: transcript, layout: upcoming, key: key, number: number,
                                          startedAt: ProcessInfo.processInfo.systemUptime, task: task, outcome: outcome,
                                          partials: partials)
        note("mode request started ahead of time (speaker paused)")
    }

    /// The mode's request started ahead of time as `number` failed or can't be used: the clean-up of the same transcript
    /// starts at once, ahead of time too, so the fallback at release takes it over instead of waiting for a second
    /// request then. Only while that request is still the one out, and the clean-up is on.
    private func modeSpeculationFailed(_ number: Int) {
        guard let speculative = speculativeMode, speculative.number == number else { return }
        note("mode request started ahead of time failed → clean-up started at once")
        speculateCleanUp(speculative.raw)
    }

    /// Ends the mode's request started ahead of time: cancelled while it's out, billed once it's in.
    private func dropSpeculativeMode() {
        guard let speculative = speculativeMode else { return }
        speculativeMode = nil
        if let result = speculative.outcome.result { discardedPolishes.append(result) } else { speculative.task.cancel() }
    }

    // MARK: - A mode's context (WO-152)

    /// The context `custom` takes, when it's turned on for it, for the running recording: the clipboard's text as it is now
    /// (WO-157), or the selection. As the recording starts, or as the mode is picked while it runs (WO-207).
    private func readModeContext(for custom: CustomMode, releasing keys: Hotkey) {
        guard let recordID = record?.id, custom.context == .selection || custom.context == .clipboard else { return }
        modeContextRecord = recordID
        if custom.context == .clipboard {
            modeClipboard = NSPasteboard.general.string(forType: .string)
        } else {
            readModeSelection(releasing: keys)
        }
    }

    /// A mode that takes the selection as context reads it as its recording starts, while the app it's in is in front, as
    /// an edit's is read (`SelectedText`, the keys let go of before ⌘C). Unlike an edit's, none (or one that can't be read:
    /// a password field, a terminal, too long) never stops the recording: the mode runs without it.
    private func readModeSelection(releasing keys: Hotkey) {
        let front = NSWorkspace.shared.frontmostApplication
        let timeout = TimeInterval(max(1, settings.maxRecordingMinutes) * 60 + 10)
        let recordID = record?.id
        modeSelection = nil
        modeSelectionDone = false
        modeSelectionRead?.cancel()
        modeSelectionReads += 1
        let number = modeSelectionReads
        modeSelectionRead = Task { [weak self] () -> String? in
            var text: String?
            if let place = await SelectedText.Place.front(front) {
                let read = await SelectedText.read(at: place, releasing: keys, releaseTimeout: timeout)
                if case let .selection(found, _) = read { text = found }
            }
            // WO-157: the read has finished, with or without text: a pause from now on may start the mode's request.
            // Only the read that's still wanted: another mode may have been picked meanwhile (WO-207).
            if let self, self.record?.id == recordID, self.modeSelectionReads == number {
                self.modeSelection = text
                self.modeSelectionDone = true
            }
            return text
        }
    }

    /// The context `mode`'s request takes at release (WO-152): the selection read as the recording started, or the
    /// clipboard's text as read then too (WO-157), whichever the mode has turned on (`CustomModes.contextText`). The log
    /// says which and how long, never what.
    private func releasedModeContext(for mode: CustomMode) async -> String {
        switch mode.context {
        case .selection?:
            let reading = modeSelectionRead
            let selection = await reading?.value
            let text = CustomModes.contextText(for: mode, selection: selection, clipboard: nil)
            note(text.isEmpty ? "mode context: no selection read → the mode runs without it"
                              : "mode context: the selection (\(text.count) characters)")
            return text
        case .clipboard?:
            let text = CustomModes.contextText(for: mode, selection: nil, clipboard: modeClipboard)
            note(text.isEmpty ? "mode context: no text on the clipboard → the mode runs without it"
                              : "mode context: the clipboard (\(text.count) characters)")
            return text
        default:
            return ""
        }
    }

    /// The context a mode's request started at a pause takes (WO-152): the selection, once it's in, or the clipboard's
    /// text as read when the recording started (WO-157). "" for a recording whose mode takes none.
    private func speculativeModeContext(for mode: CustomMode) -> String {
        guard let recordID = modeContextRecord, recordID == record?.id else { return "" }
        switch mode.context {
        case .selection?:
            return CustomModes.contextText(for: mode, selection: modeSelection, clipboard: nil)
        case .clipboard?:
            return CustomModes.contextText(for: mode, selection: nil, clipboard: modeClipboard)
        default:
            return ""
        }
    }

    /// Whether the context `mode`'s request takes is in (WO-157, `CustomModes.speculates(contextReady:)`): always for a
    /// mode with none and for the clipboard (read as the recording started); for the selection, once its read has
    /// finished.
    private func modeContextReady(for mode: CustomMode) -> Bool {
        guard let recordID = modeContextRecord, recordID == record?.id, mode.context == .selection else { return true }
        return modeSelectionDone
    }

    /// Ends the recording's mode context: a selection still being read is no longer waited for.
    private func dropModeContext() {
        modeSelectionRead?.cancel()
        modeSelectionRead = nil
        modeSelectionReads += 1
        modeSelection = nil
        modeSelectionDone = false
        modeSelectionWaitNoted = false
        modeClipboard = nil
        modeContextRecord = nil
    }

    /// The chunks that are final so far say `settled`: sends a long dictation's parts that are settled by now with the
    /// very request the clean-up will send for them once the key is released (see EarlyPolish). Only a clean-up (not a
    /// translation or an edit), once the recording is a minute long, with the text around the cursor in (its request
    /// carries it), and not while this month's spend is near the limit.
    private func settledChanged(_ settled: String) {
        guard state == .recording, mode == .dictation, record?.translation == nil, record?.isCustom != true,
              let dictation = dictationSettings,
              dictation.polishEnabled, cursorRead == nil,
              EarlyPolish.allowed(recordedSeconds: recordedSeconds, spend: UsageStore.shared.monthlySpend) else { return }
        // As the clean-up would be given it once the key is released (see `process`).
        let layout = laidOutTranscript(settled)
        guard let routes = polishRoutes(dictation: dictation, translation: nil, context: cursorContext, sent: contextSent,
                                        dictatedLineBreaks: layout.dictatedBreaks, forFile: false) else { return }
        let early = earlyPolish ?? EarlyPolish(log: { [log] text in log.debug("\(text, privacy: .public)") })
        earlyPolish = early
        settledCount += 1
        let number = settledCount, body = layout.body
        let primary = routes.primary, backup = routes.backup
        // Off the main thread: the requests' keys are each part's whole body. The number keeps an older transcript from
        // overtaking a newer one.
        earlyPolishQueue.async {
            early.update(settled: body, primary: primary, backup: backup, number: number)
        }
    }

    /// Ends the early clean-up: what is still out is cancelled, and the answers no one took are billed (see
    /// `EarlyPolish.drop`).
    private func dropEarlyPolish() {
        guard let early = earlyPolish else { return }
        earlyPolish = nil
        if let thrownAway = early.drop() { discardedPolishes.append(thrownAway) }
    }

    /// The clean-ups done ahead of time that this dictation won't use, for its costs: the one still held is dropped
    /// first, so it isn't left for `reset` to drop after the costs were written (and then lost).
    private func takeDiscardedPolishes() -> [SegmentedPolishResult] {
        dropSpeculativeMode()
        dropSpeculativePolish()
        dropEarlyPolish()
        defer { discardedPolishes = [] }
        return discardedPolishes
    }

    /// Everything the run being processed was billed for clean-ups so far, for a run that ends before its processing does
    /// (see `cancel`): the ones done ahead of time and dropped, and the answers its own clean-up, translation or edit
    /// already got.
    private func takeBilledPolishes() -> [SegmentedPolishResult] {
        takeDiscardedPolishes() + (polishLedger?.all ?? [])
    }

    /// Moves the bar as the clean-up streams in: its first token, then its length against the transcript's.
    private func onPolishPartial(expected transcript: String) -> @Sendable (Int) -> Void {
        let expected = transcript.utf16.count
        let bar = hud.model.bar
        return { received in
            DispatchQueue.main.async { bar.reach(.polishing(received: received, expected: expected)) }
        }
    }

    /// Pastes at the cursor unless focus is clearly not a text input, or has moved to another app since the recording
    /// stopped, or the app in front has other settings than the dictation's (see `suits`). Whether the paste actually
    /// landed is detected from the target app reading the clipboard: if it did, the user's previous clipboard is
    /// restored; if not, the text stays on the clipboard and the HUD says so. Returns how it went, for History (see
    /// `DictationRecord.Timing.delivery`). A paste is fitted to the text around the cursor first (see `fitToCursor`);
    /// what's left on the clipboard is the text as cleaned up. Return follows the paste when the dictation's settings
    /// (its app profile's, or the global one) say so.
    ///
    /// Esc (or the screen locking) can come at any point while the text goes in: the paste and the Return are only sent
    /// while the dictation is still current, and a cancelled one leaves the session and the HUD to what replaced it.
    ///
    /// `watchEdits`: false for a translation, whose edits say nothing about what speech recognition misheard.
    ///
    /// `caret`: a snippet's `{cursor}` (WO-94), as the expanded text and how many of its characters follow it. After a
    /// paste that isn't sent, the caret is moved back to it with ← (as the user would), when it can still be found at the
    /// end of what went in; anywhere else (copied, the Scratchpad, sent) it's dropped.
    @discardableResult
    private func deliver(_ text: String, notice: String?, generation: Int, dictation: DictationSettings,
                         watchEdits: Bool = true, caret: (expanded: String, fromEnd: Int)? = nil) async -> String {
        // The Scratchpad's own editor, with the cursor in it: typed in directly, before Accessibility is asked about this
        // app's own window (which would wait on the main thread, this one). No Return, no send key, no watching for edits.
        if deliverByPaste, !focusMoved, suits(dictation),
           ScratchpadWindowController.shared.insert(text, fit: settings.fitToSurroundingText, vocabulary: settings.vocabularyTerms) {
            note("deliver → the Scratchpad's editor")
            AppLog.info("session", "deliver: Scratchpad")
            if let notice {
                finish(showing: .error(notice), hideAfter: 3)
            } else {
                reset()
                hud.finishWorking()
            }
            return "scratchpad"
        }
        // What has focus is asked off the main thread (see FocusProbe), where every key on the Mac would wait for the
        // answer; Esc, the screen locking or a new dictation can come meanwhile.
        var target = FocusProbe.Target.notEditable
        if deliverByPaste {
            target = await FocusProbe.focusedTarget()
            guard isCurrent(generation) else {
                note("deliver → cancelled while focus was checked")
                return "cancelled"
            }
        }
        let otherSettings = deliverByPaste && !suits(dictation)
        if target == .notEditable || deliverByPaste && focusMoved || otherSettings {
            let reason = target == .notEditable ? "focus not editable" : otherSettings ? "an app with other settings in front" : "another app in front"
            note("deliver → clipboard (\(reason)) in \(frontmostID)")
            AppLog.info("session", "deliver: copied (\(reason))")
            TextInserter.copyToClipboard(text)
            let saved = saveToScratchpad(text, after: !deliverByPaste ? noPasteReason : target == .notEditable ? .notEditable : .movedAway)
            finish(showing: notice.map { .error($0) } ?? (saved ? .savedToScratchpad : .copied), hideAfter: saved ? 2.2 : 1.6)
            return "copied"
        }
        // The fitted text goes in only while the cursor is still where it was read; otherwise the text as cleaned up does.
        let fit = await fitToCursor(text)
        var fits = fit != nil
        let outcome = await TextInserter.insert(
            fit?.text ?? text, fallback: text, restoreClipboard: settings.restoreClipboard,
            shouldPaste: { self.isCurrent(generation) && self.deliverByPaste && !self.focusMoved && self.suits(dictation) },
            stillFits: {
                guard let fit else { return true }
                fits = await FocusProbe.isCursorStill(at: fit.surroundings)
                if !fits { self.note("fitted text not used: the cursor moved, or couldn't be checked") }
                return fits
            })
        let inserted = fits ? fit?.text ?? text : text
        guard isCurrent(generation) else {
            note("deliver → \(outcome), but the dictation was cancelled meanwhile")
            return "cancelled"
        }
        note("deliver → \(outcome) (focus \(target)) in \(frontmostID)")
        AppLog.info("session", "deliver: \(outcome)")
        switch outcome {
        case .pasted:
            // Sends it, in a chat box or an AI prompt. Then there's no text left to watch for corrections.
            var sent = false
            if sendKey != .off {
                // The key that ended the recording, in place of "Press Return after inserting".
                sent = await send(with: sendKey, generation: generation)
                guard isCurrent(generation) else { return "pasted" }
            } else if dictation.pressEnter, await isOnSamePage() {
                // Not into another app that came to the front after the paste, nor once the screen locked.
                sent = await TextInserter.pressReturn {
                    self.isCurrent(generation) && self.deliverByPaste && !self.focusMoved && self.suits(dictation)
                }
                guard isCurrent(generation) else { return "pasted" }
            }
            // A snippet's {cursor}: back over what follows it, unless the text was sent.
            var caretMoved = false
            if !sent, let caret,
               let back = SnippetVariables.caretInInserted(inserted, expanded: caret.expanded, caretFromEnd: caret.fromEnd) {
                caretMoved = await TextInserter.moveCaretLeft(by: back) {
                    self.isCurrent(generation) && self.deliverByPaste && !self.focusMoved && self.suits(dictation)
                }
                note("snippet cursor → \(caretMoved ? "moved back \(back)" : "left at the end")")
            }
            guard isCurrent(generation) else { return "pasted" }
            if let notice {
                finish(showing: .error(notice), hideAfter: 3)
            } else {
                reset()
                hud.finishWorking()
            }
            // The edit watcher follows keys from the end of what went in: with the caret moved, it would follow the wrong place.
            if settings.learnFromEdits || settings.learnStyle, watchEdits, !sent, !caretMoved { editWatcher.watch(inserted: inserted) }
            // Sent with Return or the send key, it's a message on its way: Undo would only take back what follows it.
            if sent { forgetInsertion() } else { noteInsertion(inserted) }
            return "pasted"
        case .notPasted:
            let saved = saveToScratchpad(text, after: .notPasted)
            finish(showing: saved ? .savedToScratchpad : .copied, hideAfter: saved ? 2.2 : 1.6)
            // Where the text is comes first here, then what's to know about it.
            if let notice { hud.showWhenFree(.error(notice), autoHideAfter: 3) }
            return "failed"
        case .skipped:
            // The screen locked or another app came to the front just as ⌘V was due.
            TextInserter.copyToClipboard(text)
            let saved = saveToScratchpad(text, after: isLocked ? .locked : .movedAway)
            finish(showing: notice.map { .error($0) } ?? (saved ? .savedToScratchpad : .copied), hideAfter: saved ? 2.2 : 1.6)
            return "copied"
        case .noPermission:
            saveToScratchpad(text, after: .noPermission)
            finish(showing: .error(L("没有辅助功能权限，文字已复制到剪贴板",
                                     "No Accessibility permission — text copied to the clipboard")), hideAfter: 3)
            return "failed"
        }
    }

    /// What a snippet's variables write now (WO-94): the time here, the app's language, and the clipboard's text, read only
    /// if a snippet that goes in holds `{clipboard}`. Nothing of it is logged; History keeps only what was inserted.
    private func snippetVariables(readsClipboard: Bool = true) -> SnippetVariables.Context {
        SnippetVariables.Context(now: .now, language: AppLanguage.resolved.rawValue) {
            readsClipboard ? NSPasteboard.general.string(forType: .string) : nil
        }
    }

    /// "Save to Scratchpad when there's nowhere to type": a dictation that went to the clipboard for want of a place to go
    /// is added to today's note too (see `ScratchpadCapture`). Returns whether it was.
    @discardableResult
    private func saveToScratchpad(_ text: String, after outcome: ScratchpadCapture.Outcome) -> Bool {
        guard ScratchpadCapture.saves(text, after: outcome, enabled: settings.saveToScratchpad) else { return false }
        ScratchpadStore.shared.capture(text)
        note("saved to the Scratchpad (\(outcome.rawValue))")
        return true
    }

    /// Presses the send key that ended the recording in the app the text was just pasted into, under the same conditions as
    /// the paste. Its keys are let go of first: Return read together with a modifier still held is another key (⇧Return
    /// makes a new line in most chat boxes, and the hotkey's right ⌘ may still be down), so when they're still held after
    /// a while the text is left unsent rather than sent the wrong way. Returns whether it was pressed.
    private func send(with key: SendKey, generation: Int) async -> Bool {
        guard let keys = key.hotkey else { return false }
        guard await HotkeyMonitor.waitForRelease(of: keys, timeout: 2) else {
            note("send key → not sent, its keys are still held")
            return false
        }
        guard isCurrent(generation) else { return false }
        let sent = await TextInserter.pressReturn(flags: key.flags) {
            self.isCurrent(generation) && self.deliverByPaste && !self.focusMoved
        }
        note("send key → \(sent ? "sent" : "not sent, the dictation was cancelled or focus moved")")
        return sent
    }

    private var frontmostID: String { NSWorkspace.shared.frontmostApplication?.bundleIdentifier ?? "?" }

    /// The text with its spacing and capitalisation fitted to the text around the cursor (see InsertionJoiner), and where
    /// that was read; nil when fitting is off, the field can't be read, or nothing needs changing. History keeps the
    /// cleaned text: this is only how it goes in.
    private func fitToCursor(_ text: String) async -> (text: String, surroundings: FocusProbe.Surroundings)? {
        guard settings.fitToSurroundingText, let surroundings = await FocusProbe.textAroundCursor() else { return nil }
        let result = InsertionJoiner.fit(text, before: surroundings.before, after: surroundings.after,
                                         vocabulary: settings.vocabularyTerms, isCommonWord: EditWatcher.isCommonWord)
        guard !result.changes.isEmpty else { return nil }
        note("fitted to the text around the cursor: \(result.changes.joined(separator: ", "))")
        return (result.text, surroundings)
    }

    /// Cleans up `raw` with the dictation's preferences (the global ones and its app profile's; nil: the global ones), or
    /// translates it into `translation`, on the main model and the backup alike. `context`: the text around the cursor,
    /// which goes with every clean-up request (both routes, every part); `sent` is told when one of them goes out, for
    /// the dictation the clean-up is for.
    ///
    /// `forFile`: the clean-up of a file being transcribed (see FileTranscriber), which sends a few parts at a time, on
    /// the file session, each part waiting to start while `holdWhile` says so (a dictation is under way). A dictation's
    /// own clean-up sends all of its parts at once. `dictatedLineBreaks`: `raw`'s line breaks were said as commands, and
    /// are kept (see `SpokenLayout`). `meter`: a redo's, told what each request is billed at (WO-167).
    func polish(_ raw: String, with dictation: DictationSettings? = nil, translation: TranslationTarget? = nil,
                context: String? = nil, sent: ContextSent? = nil, dictatedLineBreaks: Bool = false, forFile: Bool = false,
                holdWhile: (@Sendable () -> Bool)? = nil,
                onReceived: (@Sendable (Int) -> Void)? = nil,
                early: EarlyPolish? = nil, meter: RequestMeter? = nil) async throws -> SegmentedPolishResult {
        guard let routes = polishRoutes(dictation: dictation, translation: translation, context: context, sent: sent,
                                        dictatedLineBreaks: dictatedLineBreaks, forFile: forFile) else {
            throw APIError.missingAPIKey(settings.polishProvider.displayName)
        }
        return try await SegmentedPolish.run(transcript: raw, primary: routes.primary, backup: routes.backup,
                                             concurrency: forFile ? FileTranscription.cleanUpConcurrency : nil,
                                             holdWhile: holdWhile, onReceived: onReceived, early: early, meter: meter)
    }

    /// The routes `polish` sends its requests on; nil when the clean-up provider isn't set up.
    private func polishRoutes(dictation: DictationSettings?, translation: TranslationTarget?, context: String?, sent: ContextSent?,
                              dictatedLineBreaks: Bool, forFile: Bool) -> (primary: PolishRoute, backup: PolishRoute?)? {
        guard let endpoint = settings.polishEndpoint, settings.isConfigured(settings.polishProvider) else { return nil }
        let dictation = dictation ?? settings.globalDictationSettings
        let instructions = dictation.extraInstructions
        let primary = route(endpoint, model: settings.polishModel, instructions: instructions, translation: translation,
                            context: context, sent: sent, dictatedLineBreaks: dictatedLineBreaks, forFile: forFile,
                            layout: dictation.layout, spokenLanguage: dictation.language, strength: dictation.strength)
        let backup = settings.polishBackupEndpoint.map {
            route($0, model: settings.polishBackupModel, instructions: instructions, translation: translation,
                  context: context, sent: sent, dictatedLineBreaks: dictatedLineBreaks, forFile: forFile,
                  layout: dictation.layout, spokenLanguage: dictation.language, strength: dictation.strength)
        }
        return (primary, backup)
    }

    private func route(_ endpoint: ProviderEndpoint, model: String, instructions: String, translation: TranslationTarget?,
                       selection: String? = nil, context: String? = nil, sent: ContextSent? = nil,
                       dictatedLineBreaks: Bool = false, forFile: Bool = false, layout: TextLayout = .natural,
                       spokenLanguage: String = "", strength: PolishStrength = .standard, ask: Bool = false) -> PolishRoute {
        let model = model.trimmingCharacters(in: .whitespaces)
        return PolishRoute(client: forFile ? .forFiles(endpoint: endpoint) : APIClient(endpoint: endpoint), options: PolishOptions(
            model: model,
            vocabulary: settings.dictationVocabulary,
            misheard: settings.misheardHints,
            extraInstructions: instructions,
            modelInfo: endpoint.id == .openrouter ? modelInfo[model] : nil,
            host: endpoint.id == .openrouter ? settings.openRouterHost(for: model) : nil,
            translation: translation,
            selection: selection,
            context: context,
            onContextSent: { sent?.mark() },
            dictatedLineBreaks: dictatedLineBreaks,
            layout: layout,
            spokenLanguage: spokenLanguage,
            strength: strength,
            ask: ask
        ))
    }

    /// Prices what this run's requests used (the speech-to-text of every chunk sent, and every clean-up answer, used or
    /// not, with the hedge's cancelled requests) and adds it, with the dictation's words once it's finished, to the Home
    /// page totals. `discarded`: clean-ups done ahead of time for a transcript the speaker then went on from.
    /// `context`: whether this run's requests carried the text around the cursor, which History notes (never the text);
    /// nil for a file's, which never send it.
    func account(_ record: inout DictationRecord, pipeline: TranscriptionPipeline, polished: SegmentedPolishResult?,
                 discarded: [SegmentedPolishResult], context: ContextSent? = nil) {
        // Once per run: Esc while processing counts what was billed so far (see `cancel`), and the processing still winding
        // down must not count it again. A transcribed file's runs are the file transcriber's, which counts each once.
        guard record.isFile || accountedRuns.insert(record.id).inserted else {
            if let context { noteContext(&record, context) }
            // This copy of the record is saved after the one `cancel` saved, so it keeps the cost counted there.
            if let stored = history.records.first(where: { $0.id == record.id }) { record.cost = stored.cost }
            note("cost: already counted for this run")
            return
        }
        charge(&record, pipeline: pipeline, polished: polished, discarded: discarded, context: context)
    }

    /// What `account` does, with no check that the run is counted once: for work outside the run under way, a cancelled
    /// recording finishing its transcription in the background (see `keepCancelledRecording`).
    private func charge(_ record: inout DictationRecord, pipeline: TranscriptionPipeline, polished: SegmentedPolishResult?,
                        discarded: [SegmentedPolishResult], context: ContextSent? = nil) {
        if let context { noteContext(&record, context) }
        let prices = PriceStore.shared
        let transcription = pipeline.transcriptionCost(price: prices.price(settings.sttProvider, settings.sttModel),
                                                       preferReported: settings.sttProvider == .openrouter)
        // Chunks the backup speech-to-text route answered are priced with its model.
        let backup = CostEstimator.transcriptions(pipeline.backupRequestUsages(),
                                                  price: prices.price(settings.sttBackupProvider, settings.sttBackupModel),
                                                  preferReported: settings.sttBackupProvider == .openrouter)
        let transcriptionCost = transcription.cost + backup.cost
        var unpriced = transcription.unpriced + backup.unpriced
        var cleanup = 0.0
        func add(_ usage: RequestUsage?, provider: ProviderID, model: String) {
            guard let usage else { return }
            if let cost = CostEstimator.chat(usage, price: prices.price(provider, model), preferReported: provider == .openrouter) {
                cleanup += cost
            } else {
                unpriced += 1
            }
        }
        // Every request, used or not: a long dictation's parts asked on their own too, cancelled ones at an estimate.
        for request in (discarded + [polished].compactMap { $0 }).flatMap(\.billed) {
            add(request.usage, provider: request.provider, model: request.model)
        }
        if transcriptionCost + cleanup > 0 { record.cost = (record.cost ?? 0) + transcriptionCost + cleanup }
        note(String(format: "cost: transcription $%.6f, clean-up $%.6f, unpriced requests %d", transcriptionCost, cleanup, unpriced))
        // This month's spend reached part of the monthly limit, or all of it: a reminder once the capsule is free, after
        // the text (or the notice about it). Only a reminder: nothing is held back or cancelled for it.
        if let reminder = UsageStore.shared.record(&record, transcriptionCost: transcriptionCost, cleanupCost: cleanup,
                                                   unpriced: unpriced) {
            note(String(format: "spending reminder: %@ ($%.4f of $%.2f this month)", reminder.level.name, reminder.spent,
                        reminder.limit))
            hud.showWhenFree(.spending(reminder), autoHideAfter: 4)
        }
    }

    /// Notes in History that a clean-up request of this run carried the text around the cursor; the text isn't kept.
    private func noteContext(_ record: inout DictationRecord, _ sent: ContextSent) {
        guard sent.isSet else { return }
        if record.timing == nil { record.timing = DictationRecord.Timing() }
        record.timing?.usedContext = true
    }

    // MARK: - Action shortcuts

    /// An action's shortcut was pressed (see `ShortcutAction`). Only between dictations: while one is under way its keys
    /// do nothing (they're kept from the focused app all the same). `shortcut`: the keys that were pressed.
    func perform(_ action: ShortcutAction, shortcut: Hotkey?) {
        guard session.actionPressed(action) == [.perform(action)] else {
            note("\(action.rawValue) ignored — a dictation is under way")
            return
        }
        run(action, shortcut: shortcut)
    }

    private func run(_ action: ShortcutAction, shortcut: Hotkey?) {
        switch action {
        case .pasteLastDictation: pasteLastDictation(releasing: shortcut)
        case .openScratchpad: ScratchpadWindowController.shared.show()
        case .undoLastInsertion: undoLastInsertion(releasing: shortcut)
        // Held like the hotkey (see `hotkeyPressed`, `askPressed`), never carried out here.
        case .dictate, .ask: break
        // A custom mode's key is held like Ask's (see `modePressed`).
        case .customMode1, .customMode2, .customMode3, .customMode4, .customMode5, .customMode6: break
        }
    }

    /// Puts the newest finished dictation at the cursor again, the way a dictation's text goes in: pasted, with the
    /// clipboard put back afterwards, or left on the clipboard when it can't be. When the newest one failed with its
    /// recording saved, re-sends that instead and pastes the result (see `LastDictation`).
    ///
    /// The text goes to the app in front when it was asked for (from the menu-bar panel: the app in front before the
    /// panel was clicked), and only while that app is still in front; otherwise to the clipboard.
    ///
    /// `shortcut`: the keys that asked for it, let go of before anything is pasted, since a paste read together with
    /// keys still held would be another shortcut altogether. nil from the menu bar, whose panel first has to give focus
    /// back to the app the text goes to.
    func pasteLastDictation(releasing shortcut: Hotkey?) {
        guard let id = session.beginPasteLast() else { return }
        let front = NSWorkspace.shared.frontmostApplication
        let target = shortcut == nil ? Self.otherApp(front) ?? lastOtherApp : front?.processIdentifier
        Task { [weak self] in
            let released: Bool
            if let shortcut {
                released = await HotkeyMonitor.waitForRelease(of: shortcut)
            } else {
                try? await Task.sleep(nanoseconds: 300_000_000)
                released = true
            }
            await self?.pasteLast(id, into: target, released: released)
        }
    }

    /// `released`: false when the shortcut's keys were still held after a while; the text then goes to the clipboard.
    private func pasteLast(_ id: Int, into target: pid_t?, released: Bool) async {
        defer { session.endPasteLast(id) }
        // Dropped meanwhile: by Esc, the screen locking, or a dictation started while the keys were still held.
        guard pasteLastIsCurrent(id) else { return }
        let records = history.records
        let entries = records.map {
            LastDictation.Entry(kind: $0.status.pruningKind,
                                // What went in: with its snippets expanded, as Home, the menu-bar panel and History's Copy have it.
                                hasText: !$0.outputText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
                                // Only a failed one is ever re-sent, so only its recording is looked for on disk.
                                hasAudio: $0.status == .failed && $0.hasAudio,
                                // A question's answer went in only if the user chose Insert: it's never pasted again.
                                isCommand: $0.isRequest,
                                isFile: $0.isFile)
        }
        switch LastDictation.choose(entries) {
        case .nothing:
            note("paste last dictation → nothing to paste")
            hud.show(.error(L("还没有可以粘贴的听写", "No dictation to paste yet")), autoHideAfter: 2)
        case let .retry(index):
            note("paste last dictation → the newest one failed: retried")
            // Its text goes in like a dictation's: only into `target`, while it's still in front (see `focusMoved`).
            retry(records[index], paste: released && !isLocked, target: target)
        case let .paste(index):
            let text = records[index].outputText
            // What has focus is asked off the main thread (see FocusProbe); Esc, the screen locking or a new dictation
            // can drop this meanwhile, and then the HUD and the clipboard are left alone.
            var pasteHere = released && isInFront(target)
            if pasteHere { pasteHere = await FocusProbe.focusedTarget() != .notEditable }
            guard pasteLastIsCurrent(id) else { return }
            // The keys still held, another app in front, or focus on something that can't take text: the clipboard.
            guard pasteHere else {
                note("paste last dictation → clipboard")
                TextInserter.copyToClipboard(text)
                hud.show(.copied, autoHideAfter: 1.6)
                return
            }
            let outcome = await TextInserter.insert(text, restoreClipboard: settings.restoreClipboard, shouldPaste: {
                self.pasteLastIsCurrent(id) && self.isInFront(target)
            })
            note("paste last dictation → \(outcome) in \(frontmostID)")
            // Esc, the screen locking or a new dictation while it went in: that leaves the HUD and the clipboard alone.
            guard pasteLastIsCurrent(id) else { return }
            switch outcome {
            case .pasted:
                noteInsertion(text)
            case .notPasted:
                hud.show(.copied, autoHideAfter: 1.6)
            case .skipped:
                // Another app came to the front just as ⌘V was due.
                TextInserter.copyToClipboard(text)
                hud.show(.copied, autoHideAfter: 1.6)
            case .noPermission:
                hud.show(.error(L("没有辅助功能权限，文字已复制到剪贴板",
                                  "No Accessibility permission — text copied to the clipboard")), autoHideAfter: 3)
            }
        }
    }

    /// Whether the "Paste last dictation" `id` is still wanted: not dropped, and no dictation under way.
    private func pasteLastIsCurrent(_ id: Int) -> Bool {
        session.pasteLastIsCurrent(id)
    }

    /// Whether `app` is in front (nil: the app couldn't be told when it was asked for, so there's nothing to check).
    private func isInFront(_ app: pid_t?) -> Bool {
        app == nil || NSWorkspace.shared.frontmostApplication?.processIdentifier == app
    }

    /// `app`, unless it's this one.
    private static func otherApp(_ app: NSRunningApplication?) -> pid_t? {
        guard let app, app.processIdentifier != ProcessInfo.processInfo.processIdentifier else { return nil }
        return app.processIdentifier
    }

    // MARK: - Undo the last insertion

    /// What the last dictation (or "Paste last dictation") put at the cursor, for "Undo last insertion" (see
    /// `InsertionUndo`); nil once it was sent with Return or the send key, or taken back.
    @Published private(set) var lastInsertion: InsertionUndo.Insertion?
    /// Whether a key was typed since `lastInsertion` went in: in a field whose text can't be read, the only sign that
    /// Undo would take back the typing rather than the dictation.
    private var typedSinceInsertion = false
    private var typingMonitor: Any?

    private func noteInsertion(_ text: String) {
        guard let app = NSWorkspace.shared.frontmostApplication?.processIdentifier else { return forgetInsertion() }
        let at = ProcessInfo.processInfo.systemUptime
        lastInsertion = InsertionUndo.Insertion(text: text, app: String(app), at: at)
        typedSinceInsertion = false
        if typingMonitor == nil {
            // Only whether a key was typed, never which. This app's own keys (the paste, Return) don't count.
            typingMonitor = NSEvent.addGlobalMonitorForEvents(matching: .keyDown) { [weak self] event in
                guard event.cgEvent?.getIntegerValueField(.eventSourceUserData) != TextInserter.eventSignature else { return }
                MainActor.assumeIsolated { self?.typedSinceInsertion = true }
            }
        }
        // Past the window it can't be taken back: nothing more to watch for.
        DispatchQueue.main.asyncAfter(deadline: .now() + InsertionUndo.window + 1) { [weak self] in
            MainActor.assumeIsolated {
                guard let self, self.lastInsertion?.at == at else { return }
                self.forgetInsertion()
            }
        }
    }

    private func forgetInsertion() {
        lastInsertion = nil
        typedSinceInsertion = false
        if let typingMonitor { NSEvent.removeMonitor(typingMonitor) }
        typingMonitor = nil
    }

    /// Takes back the text the last dictation put at the cursor with the app's own Undo (⌘Z), only while it can be told
    /// that Undo would take back just that: within five minutes, in the same app, with the text before the cursor still
    /// ending in it (or, where that can't be read, nothing typed since). `shortcut`: the keys that asked for it, let go
    /// of first, since ⌘Z read together with keys still held would be another shortcut. nil from the menu-bar panel or a
    /// link, which first give focus back to the app.
    func undoLastInsertion(releasing shortcut: Hotkey?) {
        Task { [weak self] in
            if let shortcut {
                guard await HotkeyMonitor.waitForRelease(of: shortcut) else {
                    self?.note("undo last insertion → keys still held")
                    return
                }
            } else {
                try? await Task.sleep(nanoseconds: 300_000_000)
            }
            await self?.takeBackInsertion()
        }
    }

    private func takeBackInsertion() async {
        guard state == .idle else { return }
        let front = NSWorkspace.shared.frontmostApplication?.processIdentifier
        let insertion = lastInsertion
        // Read off the main thread (see FocusProbe), like the Windows app's.
        var before: String?
        if let insertion {
            before = await FocusProbe.textAroundCursor(before: min(insertion.text.utf16.count + 64, 4000), after: 0)?.before
        }
        // A dictation started, another insertion went in, or another app came to the front while the field was read:
        // nothing is taken back (⌘Z would go to an app the check never looked at), as on Windows.
        guard state == .idle, lastInsertion == insertion,
              NSWorkspace.shared.frontmostApplication?.processIdentifier == front else {
            note("undo last insertion → superseded while the field was read")
            return
        }
        var verdict = InsertionUndo.check(lastInsertion, frontApp: front.map { String($0) },
                                          now: ProcessInfo.processInfo.systemUptime, textBeforeCursor: before)
        if verdict == .undo, before == nil, typedSinceInsertion { verdict = .changed }
        note("undo last insertion → \(verdict.rawValue)\(before == nil ? " (field unreadable)" : "")")
        switch verdict {
        case .undo:
            forgetInsertion()
            TextInserter.pressUndo()
        case .nothing:
            hud.show(.error(L("没有可以撤销的插入", "Nothing to undo")), autoHideAfter: 2)
        case .expired:
            forgetInsertion()
            hud.show(.error(L("上一次插入已超过五分钟，不再撤销", "The last insertion is more than five minutes old")),
                     autoHideAfter: 2.5)
        case .otherApp:
            hud.show(.error(L("上一次插入在另一个 App 里", "The last insertion was in another app")), autoHideAfter: 2.5)
        case .changed:
            hud.show(.error(L("插入后文字有改动，没有撤销", "The text changed after it went in, so nothing was undone")),
                     autoHideAfter: 3)
        }
    }

    // MARK: - Redo a dictation

    /// A redo is under way: one at a time.
    @Published private(set) var redoing = false
    /// Which redo is under way, and whether the capsule is its (WO-167).
    private var redoRuns = RedoRuns() {
        didSet { if redoing != redoRuns.isRunning { redoing = redoRuns.isRunning } }
    }
    /// The redo under way, for Esc to stop.
    private var redoTask: Task<Void, Never>?

    /// Esc, or the ✕ or ■ of a redo's capsule (WO-167): its request is cancelled, the capsule goes at once and the next
    /// redo can start. The entry and the clipboard stay as they are, whatever still comes back (see `runRedo`).
    private func stopRedo() {
        guard redoRuns.stop() else { return }
        redoTask?.cancel()
        redoTask = nil
        note("redo stopped")
        AppLog.info("session", "redo stopped")
        hud.show(.hidden)
    }

    /// "Redo last dictation" (a link, the menu-bar panel): the newest finished dictation (see `LastDictation.redoable`).
    func redoLast(_ choice: RedoChoice) {
        let records = history.records
        let entries = records.map {
            LastDictation.Entry(kind: $0.status.pruningKind,
                                hasText: !$0.rawText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
                                hasAudio: false, isCommand: $0.isRequest, isFile: $0.isFile)
        }
        guard let index = LastDictation.redoable(entries) else {
            hud.show(.error(L("还没有可以重新整理的听写", "No dictation to redo yet")), autoHideAfter: 2)
            return
        }
        redo(records[index], as: choice)
    }

    /// Cleans up `saved`'s transcript again at another strength (`.off`: the transcript as it was said), translates it, or
    /// runs it through one of the speaker's own modes (WO-136, the mode's own request as a dictation in it sends), with the
    /// settings it was dictated with (its app profile's, while that still exists). The result replaces the
    /// entry's text in History and goes to the clipboard: never pasted, since the place it went may have moved on. Only
    /// the clean-up request is sent (and counted); the recording isn't transcribed again.
    func redo(_ saved: DictationRecord, as choice: RedoChoice) {
        guard !redoing else { return }
        // A transcribed file runs one of your modes only (WO-145): clean-up and translation stay dictation-only.
        let fileMode = saved.isFile && choice.modeKey != nil
        guard !saved.isFile || fileMode, !saved.isRequest,
              !saved.rawText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            hud.show(.error(L("这条记录不能重新整理", "This entry can't be redone")), autoHideAfter: 2.5)
            return
        }
        if fileMode, !CustomModes.fitsFile(saved.rawText) {
            hud.show(.error(CustomModes.fileTooLong), autoHideAfter: 3)
            return
        }
        if choice.usesCleanUpModel, settings.polishEndpoint == nil || !settings.isConfigured(settings.polishProvider) {
            hud.show(.error(L("先在设置里选一个整理模型", "Choose a clean-up model in Settings first")), autoHideAfter: 3)
            return
        }
        if choice.modeKey != nil, choice.customMode(in: settings.customModes) == nil {
            hud.show(.error(Self.redoModeGone), autoHideAfter: 3)
            return
        }
        guard let run = redoRuns.start() else { return }
        if recovery?.id == saved.id {
            stopRecovery(because: "the user redoes it")
            recoveryGaveWay?()
        }
        note("redo \(saved.id) → \(choice)")
        redoTask = Task { [weak self] in
            await self?.runRedo(saved, choice: choice, run: run)
            guard let self else { return }
            // Stopped, it ended then, and another one may be under way.
            if self.redoRuns.end(run) { self.redoTask = nil }
        }
    }

    /// A redo as a mode that's been deleted or switched off since it was chosen.
    private static var redoModeGone: String {
        L("这个模式已删除或已关闭，记录没有改动", "That mode was deleted or is off — the entry is unchanged")
    }

    /// `run`: its number (see `RedoRuns`). Once it's been stopped, nothing that comes back changes the entry or the
    /// clipboard; what its requests may have cost is counted (WO-167).
    private func runRedo(_ saved: DictationRecord, choice: RedoChoice, run: Int) async {
        // A file's transcript as it was transcribed: no layout commands were said to it (WO-145).
        let layout = saved.isFile ? SpokenLayout.layout(saved.rawText, enabled: false) : laidOutTranscript(saved.rawText)
        let dictation = settings.dictationSettings(profileID: saved.profileID, recommendation: saved.recommendation)
        var text = layout.body
        var result: SegmentedPolishResult?
        // As a mode (WO-136): the one chosen, read again now. Its instruction is sent, never logged.
        let redoMode = choice.customMode(in: settings.customModes)
        if choice.modeKey != nil, redoMode == nil {
            showRedoNotice(.error(Self.redoModeGone))
            return
        }
        let meter = RequestMeter()
        // The model the redo's mode asks for, when it's its own (WO-166): what the messages name.
        let ownModel = redoMode.flatMap { CustomModes.model(of: $0, provider: self.settings.polishProvider) }
        if choice.usesCleanUpModel {
            if state == .idle {
                redoRuns.capsuleShown()
                hud.showWorking(polishes: true)
                hud.model.bar.reach(.transcribed)
            }
            do {
                switch choice {
                case let .cleanUp(strength):
                    result = try await polish(layout.body, with: dictation.withStrength(strength),
                                              dictatedLineBreaks: layout.dictatedBreaks, meter: meter)
                case let .translate(target):
                    result = try await polish(layout.body, with: dictation, translation: target,
                                              dictatedLineBreaks: layout.dictatedBreaks, meter: meter)
                case .mode:
                    if let redoMode {
                        result = try await customAnswer(layout.body, mode: redoMode, dictation: dictation, meter: meter)
                    }
                }
            } catch {
                guard redoRuns.isCurrent(run) else { return chargeStoppedRedo(meter) }
                AppLog.info("session", "redo \(saved.id) failed: \(AppLog.kind(of: error))")
                // WO-158: a mode on a file that took too long to answer says so, and what to try.
                var timedOut = false
                if case .timeout = APIError.from(error) { timedOut = true }
                if let redoMode, saved.isFile, timedOut {
                    showRedoNotice(.error(CustomModes.redoFailure(modeName: redoMode.name, isFile: true, fallback: nil,
                                                                  timedOut: true, ownModel: ownModel != nil)))
                    return
                }
                showRedoNotice(.error(L("未能重新整理：\(error.localizedDescription)", "Couldn't redo: \(error.localizedDescription)")))
                return
            }
            // Its answer came as it was stopped: dropped.
            guard redoRuns.isCurrent(run) else { return chargeStoppedRedo(meter) }
        }
        // The entry as it is now: History may have changed it meanwhile (its retention, a retry).
        guard var record = history.records.first(where: { $0.id == saved.id }) else { return }
        if let result {
            chargeRedo(&record, result)
            guard result.fallbacks.count < result.parts.count else {
                history.update(record)
                let modeName = redoMode?.name ?? ""
                var partTimedOut = false
                if case .timeout? = result.parts.first?.error { partTimedOut = true }
                // WO-149: a file's answer cut off says why, and what works better; WO-158: one that timed out, too.
                showRedoNotice(.error(redoMode != nil
                    ? CustomModes.redoFailure(modeName: modeName, isFile: saved.isFile, fallback: result.parts.first?.fallback,
                                              timedOut: partTimedOut, ownModel: ownModel != nil)
                    : choice.isTranslation ? L("未能翻译，记录没有改动", "Couldn't translate — the entry is unchanged")
                                           : L("未能整理，记录没有改动", "Couldn't clean up — the entry is unchanged")))
                return
            }
            text = result.text
        }
        // The text it had, kept as its newest earlier version (WO-142), as every redo keeps it, with what made it.
        let earlier = record.currentVersion(label: record.currentLabel(strength: dictation.effectiveStrength))
        // The vocabulary's pairs, as a dictation puts them in (see polishAndDeliver).
        let written = text
        text = VocabularyEntry.replace(text, pairs: settings.vocabularyReplacements).text
        record.polishedText = choice == .cleanUp(.off) ? nil : layout.around(text)
        record.translation = choice.translationTarget
        record.versionLabel = Self.redoLabel(choice, mode: redoMode, dictation: dictation)
        if let redoMode {
            // Redone as a mode (WO-136), it's that mode's now: its chip shows, and a retry runs it again.
            record.mode = CustomModes.recordMode
            record.customModeName = redoMode.name
            record.customModeID = redoMode.id
        } else {
            // Redone as a clean-up or a translation, it's no longer the custom mode's (WO-124).
            record.customModeName = nil
            record.customModeID = nil
        }
        record.modeFault = redoMode == nil ? nil : result?.fault?.rawValue
        record.modeMissing = redoMode == nil ? nil : result?.missing
        record.status = .done
        record.error = nil
        // Copied, so a {cursor} has nowhere to go; the clipboard is read before the copy replaces it. A file's text has no
        // snippets put in, as its transcription has none.
        let expanded = saved.isFile ? text : SnippetExpander.expand(text, with: settings.snippets, variables: snippetVariables()).text
        let shown = record.polishedText == nil ? written : text
        record.insertedText = expanded.unicodeScalars.elementsEqual(shown.unicodeScalars) ? nil : layout.around(expanded)
        if !earlier.text.unicodeScalars.elementsEqual(record.outputText.unicodeScalars) { record.keep(earlier) }
        history.update(record)
        TextInserter.copyToClipboard(expanded)
        note("redo \(saved.id) → copied")
        showRedoNotice(.copied)
        // WO-205, WO-165: as after a dictation in the mode.
        if let redoMode, let result { tellAbout(result, mode: redoMode, record: record.id) }
    }

    /// The label of the text a redo by `choice` makes (WO-142): the mode's name, the translation, "As said" or the
    /// clean-up's strength.
    private static func redoLabel(_ choice: RedoChoice, mode: CustomMode?, dictation: DictationSettings) -> String {
        switch choice {
        case let .cleanUp(strength):
            return RedoVersions.label(modeName: nil, translation: nil, asSaid: strength == .off, strength: strength)
        case let .translate(target):
            return RedoVersions.label(modeName: nil, translation: target, asSaid: false, strength: dictation.effectiveStrength)
        case .mode:
            return RedoVersions.label(modeName: mode?.name, translation: nil, asSaid: false, strength: dictation.effectiveStrength)
        }
    }

    /// "Use this version" (WO-142): the entry's earlier version at `index` becomes its text again, as it was made, and the
    /// text it had goes in as the newest version. It's copied, as a redo's result is, and never pasted. Nothing is sent.
    func useVersion(_ index: Int, of saved: DictationRecord) {
        // A redo still out would write over it when its answer comes.
        guard !redoing else { return }
        if recovery?.id == saved.id {
            stopRecovery(because: "the user chose a version")
            recoveryGaveWay?()
        }
        guard var record = history.records.first(where: { $0.id == saved.id }) else { return }
        let dictation = settings.dictationSettings(profileID: record.profileID, recommendation: record.recommendation)
        let current = record.currentVersion(label: record.currentLabel(strength: dictation.effectiveStrength))
        guard let used = RedoVersions.use(index, of: record.versions, current: current) else { return }
        record.restore(used.chosen)
        record.earlierVersions = used.versions
        record.redoneFrom = nil
        history.update(record)
        TextInserter.copyToClipboard(record.outputText)
        note("version \(index + 1) of \(record.id) put back → copied")
        showRedoNotice(.copied)
    }

    private func showRedoNotice(_ phase: HUDModel.Phase) {
        let hideAfter = phase == .copied ? 1.6 : 3
        if state == .idle {
            if hud.model.phase == .working { hud.model.bar.reach(.delivered) }
            hud.show(phase, autoHideAfter: hideAfter)
        } else {
            hud.showWhenFree(phase, autoHideAfter: hideAfter)
        }
    }

    /// Adds a redo's clean-up requests to the entry's cost and this month's spend.
    private func chargeRedo(_ record: inout DictationRecord, _ result: SegmentedPolishResult) {
        let cost = countRedo(result.billed)
        if cost > 0 { record.cost = (record.cost ?? 0) + cost }
    }

    /// What a stopped redo's requests may have cost goes to this month's spend (WO-167): those that had answered, and the
    /// ones cancelled at the estimate a cancelled race already uses. The entry stays as it was.
    private func chargeStoppedRedo(_ meter: RequestMeter) {
        let billed = meter.billed
        note("redo stopped: \(billed.count) request(s) counted")
        if !billed.isEmpty { _ = countRedo(billed) }
    }

    /// Adds `requests` (a redo's, or a trial's) to this month's spend; what they cost, as far as their models have a price.
    private func countRedo(_ requests: [BilledRequest]) -> Double {
        let prices = PriceStore.shared
        var cost = 0.0
        var unpriced = 0
        func add(_ usage: RequestUsage?, provider: ProviderID, model: String) {
            guard let usage else { return }
            if let price = CostEstimator.chat(usage, price: prices.price(provider, model), preferReported: provider == .openrouter) {
                cost += price
            } else {
                unpriced += 1
            }
        }
        for request in requests { add(request.usage, provider: request.provider, model: request.model) }
        if let reminder = UsageStore.shared.recordCleanUp(cost: cost, unpriced: unpriced) {
            hud.showWhenFree(.spending(reminder), autoHideAfter: 4)
        }
        return cost
    }

    // MARK: - A trial

    /// "Try it" (WO-178; 4.0: all five kinds of mode): `said` as `kind` would take it with no app profile: the vocabulary,
    /// the preferences, the learned style and the backup included. A mode's context isn't read. The text goes back to the page
    /// that asked and nowhere else: no History entry, no clipboard, no capsule. What its requests cost counts in the month's
    /// spend. Neither the text nor the instruction is ever logged. Cancelling the task stops it.
    func trial(_ said: String, as kind: TrialKind) async -> Trial.Outcome {
        let layout = laidOutTranscript(TrySample.cut(said))
        let dictation = settings.globalDictationSettings
        if case .cleanUp = kind, dictation.effectiveStrength == .off {
            // The clean-up is off: the text goes in as it was said, and nothing is asked.
            let text = VocabularyEntry.replace(layout.body, pairs: settings.vocabularyReplacements).text
            return .answered(Trial.Answer(text: layout.around(text), model: nil, provider: nil, seconds: 0))
        }
        let outcome = await Trial.run(count: { billed in
            guard !billed.isEmpty else { return nil }
            return self.countTrial(billed)
        }, ask: { meter in
            switch kind {
            case let .mode(mode):
                return try await self.customAnswer(layout.body, mode: mode, dictation: dictation, meter: meter)
            case .cleanUp:
                return try await self.polish(layout.body, with: dictation, dictatedLineBreaks: layout.dictatedBreaks, meter: meter)
            case let .translate(target):
                return try await self.polish(layout.body, with: dictation, translation: target,
                                             dictatedLineBreaks: layout.dictatedBreaks, meter: meter)
            case let .ask(earlier):
                return try await self.ask(TrySample.cut(said), about: nil, earlier: earlier,
                                          instructions: dictation.extraInstructions, meter: meter)
            case let .edit(selection):
                return try await self.edit(selection, by: TrySample.cut(said), instructions: dictation.extraInstructions, meter: meter)
            }
        })
        guard case let .answered(answer) = outcome else { return outcome }
        return .answered(Trial.Answer(text: trialText(answer.text, as: kind, layout: layout), model: answer.model,
                                      provider: answer.provider, seconds: answer.seconds, isPartial: answer.isPartial,
                                      cost: answer.cost, fault: answer.fault, missing: answer.missing))
    }

    /// What a trial's answer reads as: what a dictation, a mode or a translation would put in; an edit's text in place of the
    /// selection, or the answer about it; Ask's answer as it came.
    private func trialText(_ text: String, as kind: TrialKind, layout: SpokenLayout.LaidOut) -> String {
        switch kind {
        case .cleanUp, .mode, .translate:
            return layout.around(VocabularyEntry.replace(text, pairs: settings.vocabularyReplacements).text)
        case .ask:
            return text
        case let .edit(selection):
            switch SelectionCommand.reply(text, selection: selection) {
            case let .answer(answer): return answer
            case let .rewrite(rewrite): return SelectionCommand.replacement(for: selection, rewrite: rewrite)
            }
        }
    }

    /// Counts a trial's requests in the month's spend, and gives back what they cost where each of them has its usage and a
    /// price (WO-187); nil otherwise, so the page never shows a part of it as the whole.
    private func countTrial(_ billed: [BilledRequest]) -> Double? {
        let cost = countRedo(billed)
        let prices = PriceStore.shared
        let known = billed.allSatisfy { request in
            guard let usage = request.usage else { return false }
            return CostEstimator.chat(usage, price: prices.price(request.provider, request.model),
                                      preferReported: request.provider == .openrouter) != nil
        }
        return known && cost > 0 ? cost : nil
    }

    // MARK: - Links

    /// What an opentypeless:// link asks for (see `AppLink`), from Shortcuts, a launcher, a script or a web page.
    /// `settingsPage` is the page a settings link names (?page=, old page names too), if any.
    func open(_ link: AppLink, settingsPage: String? = nil) {
        note("link → \(link)")
        // Starting a dictation, and pasting, undoing or redoing the last one, wait for "Let links start dictation":
        // any web page can offer a link, and paste-last would put the last dictation into that page.
        if link.needsPermission, !settings.linksStartDictation {
            hud.show(.error(link.opensMicrophone
                            ? L("链接不能开始听写：在设置的“通用”里打开", "Links can't start dictation — turn it on in Settings → General")
                            : L("链接已关闭：在设置的“通用”里打开", "Links are off — turn them on in Settings → General")),
                     autoHideAfter: 3)
            return
        }
        switch link {
        case .scratchpad:
            ScratchpadWindowController.shared.show()
        case .settings:
            NotificationCenter.default.post(name: .openSettings, object: nil,
                                            userInfo: settingsPage.map { ["page": $0] as [AnyHashable: Any] })
        case .cancel:
            escapePressed()
        case .stop:
            finishPressed()
        case let .redoLast(choice):
            redoLast(choice)
        case .start, .toggle, .pasteLast, .undoLast:
            // Opening the link may have brought this app to the front: the text belongs to the app the user was in.
            if NSApp.isActive, let pid = lastOtherApp, let app = NSRunningApplication(processIdentifier: pid) {
                app.activate()
            }
            Task { [weak self] in
                try? await Task.sleep(nanoseconds: 250_000_000)
                self?.carryOutLink(link)
            }
        }
    }

    private func carryOutLink(_ link: AppLink) {
        switch link {
        case .start:
            carryOut(session.startRequested(), because: "a dictation started")
        case .toggle:
            if state == .idle {
                carryOut(session.startRequested(), because: "a dictation started")
            } else {
                finishPressed()
            }
        case .pasteLast:
            perform(.pasteLastDictation, shortcut: nil)
        case .undoLast:
            perform(.undoLastInsertion, shortcut: nil)
        default:
            break
        }
    }

    // MARK: - Retry / cancel

    /// How much of a retried recording goes to the pipeline at a time, with the main thread free in between: an hour-long
    /// recording handed over in one go would hold it for the whole of its cutting into chunks.
    private static let retryBlockSamples = AudioFormat.sampleRate * 30

    /// Re-runs a saved dictation. Chunks that already succeeded are reused; only failed ones are re-sent. `target`: the
    /// app its text is pasted into, only while that app is in front (nil: whichever is in front then).
    func retry(_ asked: DictationRecord, paste: Bool, target: pid_t? = nil) {
        guard state == .idle else { return }
        // Under way by itself, it's the user's now, with the segments it already has.
        let wasRecovering = recovery?.id == asked.id
        stopRecovery(because: "the user retries")
        let saved = wasRecovering ? history.records.first { $0.id == asked.id } ?? asked : asked
        // A transcribed file is the file transcriber's to run again (History and the menu-bar panel never offer it here):
        // run as a dictation, it would go out on the dictation's connections and be pasted.
        guard !saved.isFile else {
            note("retry → a transcribed file: left to FileTranscriber")
            return
        }
        // An edit of a selection can't run again without its selection, which isn't kept; run as a dictation, it would
        // paste the instruction.
        guard !saved.isCommand else {
            hud.show(.error(L("编辑选中文字的记录不能重试", "An edit of a selection can't be retried")), autoHideAfter: 3)
            return
        }
        // Nor a question: its answer is in History, and the selection it may have been about isn't kept.
        guard !saved.isAsk else {
            hud.show(.error(L("提问的记录不能重试", "A question can't be retried")), autoHideAfter: 3)
            return
        }
        guard settings.speechReady else {
            hud.show(.error(settings.speechSetupMessage), autoHideAfter: 3)
            return
        }
        guard saved.hasAudio else {
            hud.show(.error(L("找不到这条记录的录音文件", "The recording for this entry is gone")), autoHideAfter: 3)
            return
        }
        let dictation = retrySettings(of: saved)
        // A finished entry's text came from the audio in memory and has all of it. A failed one's segments do too, so it may
        // be run again while they're reused; one without text gets what the file has.
        let losesText = saved.isKeptThroughRetry
            || !(saved.finalText.isEmpty || dictation.reusesTranscripts(layout: saved.chunkLayout, language: saved.chunkLanguage))
        guard !losesText || !saved.isRecordingCutShort else {
            hud.show(.error(L("录音没有存完整，无法重试", "The recording is incomplete, so it can't be retried")), autoHideAfter: 3)
            return
        }
        dictationSettings = dictation
        pasteTarget = target
        // Its earlier runs were counted; this one is new. (Only its ID: a run of another record still winding down after
        // Esc must stay counted, or its late `account` would count it again.)
        accountedRuns.remove(saved.id)
        // A translation dictation is translated again, into the language it was translated into then.
        session.retrying(paste: paste, mode: saved.translation == nil ? .dictation : .translate)
        // A custom mode's runs that mode again while it's there (WO-124), and is cleaned up otherwise.
        hud.model.badge = saved.translation?.badge ?? (saved.isCustom ? saved.customModeName.map { CustomModes.badge($0) } : nil)
        hud.showWorking(polishes: dictation.polishEnabled || saved.translation != nil || saved.isCustom)

        let generation = self.generation
        processingTask = Task { [weak self] in
            // Let the menu close and focus return to the previous app before pasting.
            try? await Task.sleep(nanoseconds: 300_000_000)
            // Esc meanwhile: `cancel` has reset the session, and History is as it was.
            guard let self, self.isCurrent(generation) else { return }
            await self.rerun(saved, with: dictation, generation: generation)
        }
    }

    /// The settings a saved dictation is run again with: those of the app profile it was made with, while that still exists,
    /// and the global ones otherwise. A website's only right after the dictation itself (WO-209): its record doesn't say it
    /// had any.
    private func retrySettings(of saved: DictationRecord) -> DictationSettings {
        let ofSite = siteDictation.flatMap { $0.recordID == saved.id ? $0.settings : nil }
        return ofSite ?? settings.dictationSettings(profileID: saved.profileID, recommendation: saved.recommendation)
    }

    /// Transcribes `saved` again, for the user's Re-transcribe and, `quietly`, for `recover`: then nobody is waiting, so
    /// History alone is told. There the entry stays the failed one it was, to retry, delete or play, until it has its text.
    private func rerun(_ saved: DictationRecord, with dictation: DictationSettings, generation: Int, quietly: Bool = false) async {
        // Read and decoded off the main thread: an hour's recording is over 100 MB. Whatever stops it (the file gone,
        // unreadable, not a recording) means the same: there's nothing to re-send.
        let audioURL = saved.audioURL
        let (samples, isThereStill) = await Task.detached(priority: .userInitiated) { () -> ([Int16]?, Bool) in
            // There, and can't be read just now: by itself it's tried again later, the attempt counted.
            guard let data = try? Data(contentsOf: audioURL) else { return (nil, FileManager.default.fileExists(atPath: audioURL.path)) }
            return (WAV.decodeSamples(data), false)
        }.value
        guard isCurrent(generation) else { return }
        guard let samples, history.records.contains(where: { $0.id == saved.id }) else {
            note("retry → couldn't read the recording")
            if quietly, isThereStill { return }
            if quietly {
                var record = saved
                record.failure = nil
                save(record, quietly: true)
            } else {
                finish(showing: .error(L("找不到这条记录的录音文件", "The recording for this entry is gone")), hideAfter: 3)
            }
            return
        }
        // A cancelled recording still being transcribed in the background is this run's now.
        keptInBackground.remove(saved.id)
        var record = saved
        if !quietly {
            record.status = .processing
            record.error = nil
        }
        record.profileID = dictation.profileID
        record.profileName = dictation.profileName
        record.recommendation = dictation.recommendation?.rawValue
        // Saved transcripts are reused by chunk index, so only when the recording is cut into the same chunks again,
        // and transcribed with the same language hint (a profile, or the global setting, may have changed it since).
        let saves = dictation.reusesTranscripts(layout: saved.chunkLayout, language: saved.chunkLanguage)
        // Chunks recognised on this Mac for want of a network go to the provider again, now that it may be reachable.
        let (preset, offlineChunks) = OfflineFallback.reused(saves ? saved.chunkTexts : [:], onDevice: saved.onDeviceChunks,
                                                             usesProvider: settings.speechEngine == .provider)
        // Saved with the new layout and language, so only transcripts of the new chunks may stay (a quit mid-retry keeps them).
        record.chunkTexts = preset
        record.onDeviceChunks = offlineChunks
        record.chunkLayout = Chunker.layout
        record.chunkLanguage = dictation.language
        history.update(record)

        // No speculative tail: see `makePipeline`.
        let pipeline = makePipeline(preset: preset, language: dictation.language, speculate: false)
        if quietly {
            recovery?.pipeline = pipeline
        } else {
            self.record = record
            self.retriedFrom = saved
            self.pipeline = pipeline
        }
        var start = 0
        while start < samples.count {
            if start > 0 {
                await Task.yield()
                // Esc meanwhile: `cancel` has kept the record and counted what was sent.
                guard isCurrent(generation) else { return }
            }
            let end = min(start + SessionController.retryBlockSamples, samples.count)
            pipeline.append(Array(samples[start..<end]))
            start = end
        }
        await process(record: record, pipeline: pipeline, generation: generation, dictation: dictation, retrying: saved, quietly: quietly)
        if !quietly { failIfUnfinished(record.id, generation: generation) }
    }

    // MARK: - A failed dictation, by itself

    /// Whether `recover` may start one now: nothing of the user's is under way.
    var canRecover: Bool { state == .idle && recovery == nil && !redoing && !triesOnDevice && settings.speechReady }

    /// A recovery was stopped for the user's own doing with its entry, which needn't change the session's state.
    var recoveryGaveWay: (() -> Void)?

    /// Whether a network that's down keeps speech-to-text from its work: not on this Mac, nor with a server running on it.
    var speechNeedsNetwork: Bool {
        settings.speechEngine == .provider && !OfflineFallback.isLocalHost(settings.sttEndpoint?.baseURL.host ?? "")
    }

    /// Transcribes a failed dictation again as Re-transcribe would, with nobody waiting for it (see `AutoRetry`): its text
    /// goes to History and nowhere else, and the session stays idle. `done`: whether it has its text; not called when
    /// something of the user's stopped it (see `stopRecovery`).
    func recover(_ id: String, done: @escaping @MainActor (Bool) -> Void) {
        guard canRecover, var saved = history.records.first(where: { $0.id == id }), let mark = saved.failure else { return }
        // Counted before anything is sent, so neither a crash nor a quit gives it more attempts.
        saved.failure?.tries = mark.tries + 1
        history.update(saved)
        // A new run, counted once like a retry's.
        accountedRuns.remove(id)
        polishLedger = nil
        AppLog.info("session", "\(id) sent again by itself, attempt \(mark.tries + 1) (\(mark.cause))")
        let dictation = retrySettings(of: saved), generation = self.generation, entry = saved
        recovery = (id: id, pipeline: nil, task: nil)
        recovery?.task = Task { [weak self] in
            await self?.rerun(entry, with: dictation, generation: generation, quietly: true)
            guard let self, !Task.isCancelled else { return }
            done(self.recoveryEnded(entry))
        }
    }

    /// The run `recover` started is over; whether its entry has its text now.
    private func recoveryEnded(_ entry: DictationRecord) -> Bool {
        let pipeline = recovery?.pipeline
        recovery = nil
        defer { polishLedger = nil }
        guard var stored = history.records.first(where: { $0.id == entry.id }) else { return false }
        if stored.status == .failed, stored.failure == entry.failure {
            // It ended with no result of its own: what it was billed is counted, and the next attempt's gap starts now.
            if let pipeline { account(&stored, pipeline: pipeline, polished: nil, discarded: takeBilledPolishes(), context: contextSent) }
            stored.failure?.failedAt = Date()
            history.update(stored)
        }
        let recovered = stored.status.pruningKind == .finished && !stored.outputText.isEmpty
        AppLog.info("session", "\(entry.id) sent again by itself: \(recovered ? "transcribed" : stored.status.rawValue)")
        return recovered
    }

    /// Something of the user's comes first (a dictation, or this very entry): what the run has is kept for the next attempt
    /// or for the user's own, and what it was billed is counted. The entry is left alone if it's gone.
    func stopRecovery(because reason: String) {
        guard let run = recovery else { return }
        recovery = nil
        run.task?.cancel()
        run.pipeline?.cancel()
        AppLog.info("session", "\(run.id) sent again by itself: stopped, \(reason)")
        defer { polishLedger = nil }
        guard let pipeline = run.pipeline else { return }
        let stored = history.records.first { $0.id == run.id }
        // Deleted: only the spend is left to count.
        var record = stored ?? DictationRecord(id: run.id, date: Date())
        record.chunkTexts = pipeline.completedTranscripts()
        noteOfflineChunks(&record, pipeline: pipeline)
        account(&record, pipeline: pipeline, polished: nil, discarded: takeBilledPolishes(), context: contextSent)
        if stored != nil { history.update(record) }
    }

    /// The entry being recovered was deleted: nothing more is sent for it.
    func stopRecoveryIfDeleted() {
        guard let id = recovery?.id, !history.records.contains(where: { $0.id == id }) else { return }
        stopRecovery(because: "the entry was deleted")
    }

    /// Writes what a run came to; a quiet one's (see `rerun`) never brings back an entry deleted meanwhile.
    private func save(_ record: DictationRecord, quietly: Bool) {
        guard !quietly || history.records.contains(where: { $0.id == record.id }) else { return }
        history.update(record)
    }

    /// Writes the transcript while the clean-up runs. A quiet run's entry stays failed meanwhile, with its mark, so that one
    /// cut short by a crash is still taken up again.
    private func saveTranscript(_ record: DictationRecord, quietly: Bool) {
        guard quietly else { return history.update(record) }
        guard var stored = history.records.first(where: { $0.id == record.id }) else { return }
        stored.rawText = record.rawText
        stored.chunkTexts = record.chunkTexts
        stored.onDeviceChunks = record.onDeviceChunks
        history.update(stored)
    }

    func cancel(silently: Bool) {
        let wasRecording = state == .recording
        // A question's card waiting for its answer goes with it; a follow-up's puts back the answer it followed (WO-96).
        askCard.endWithoutAnswer()
        AppLog.info("session", "cancel \(record?.id ?? "-") while \(wasRecording ? "recording" : "processing")")
        processingTask?.cancel()
        pipeline?.cancel()
        // Also right after the key was released, while the last of the audio is still coming in: no waiting for it.
        if isCapturing { stopCapture() }
        interruption = nil
        if wasRecording {
            if var recording = record {
                // The entry goes, but what its requests cost was billed all the same (segments transcribed while the
                // speaker went on, a tail transcribed ahead of time, clean-ups started ahead of time): counted first.
                if let pipeline {
                    account(&recording, pipeline: pipeline, polished: nil, discarded: takeBilledPolishes(), context: contextSent)
                }
                history.delete(recording)
            }
        } else if var record {
            // Cancelled while processing: keep what was transcribed; it can be re-transcribed for a day.
            if let pipeline {
                record.chunkTexts = pipeline.completedTranscripts()
                noteOfflineChunks(&record, pipeline: pipeline)
                if record.rawText.isEmpty {
                    record.rawText = TranscriptJoiner.join(record.chunkTexts.sorted { $0.key < $1.key }.map(\.value))
                }
                // Counted before it's saved as cancelled, so the record keeps its cost: the speech-to-text answered, the
                // clean-ups done ahead of time and dropped, and the clean-up, translation or edit answers already in. The
                // processing still winding down then counts none of it again (see `account`).
                account(&record, pipeline: pipeline, polished: nil, discarded: takeBilledPolishes(), context: contextSent)
            }
            noteContext(&record, contextSent)
            // Stopped by the user: not sent again by itself either.
            record.failure = nil
            history.update(record.stopped(retrying: retriedFrom))
        }
        reset()
        if silently { hud.show(.hidden) } else { hud.show(.error(L("已取消", "Cancelled")), autoHideAfter: 1) }
    }

    /// Quitting mid-recording keeps the dictation instead of losing it: capture stops, the recording file is closed (so
    /// it's complete) and the record stays in History, where the next launch shows it as interrupted with its audio saved,
    /// ready to retry. Runs while the app terminates, so it only does what's quick; a dictation already being processed
    /// is left as it is, for the next launch to show the same way.
    func stopForQuit() {
        stopRecovery(because: "quitting")
        guard isCapturing, var record else { return }
        processingTask?.cancel()
        pipeline?.cancel()
        stopCapture(waits: true)
        record.duration = counter.seconds
        // A retry reuses the segments already transcribed.
        if let pipeline {
            record.chunkTexts = pipeline.completedTranscripts()
            noteOfflineChunks(&record, pipeline: pipeline)
        }
        // An accidental tap isn't worth an entry.
        if DictationSession.isAccidental(recordedSeconds: record.duration - preRollSeconds) {
            history.delete(record)
        } else {
            history.update(record)
        }
    }

    private func abort(message: String) {
        let effects = session.finishRequested()
        guard !effects.isEmpty else { return }
        // Keep whatever was captured: process it rather than throwing it away. The capsule says why it ended once the text
        // is in: now, it would go on to "working" at once.
        if let record { interruption = (record.id, message) }
        carryOut(effects)
    }

    private func finish(showing phase: HUDModel.Phase, hideAfter: Double) {
        reset()
        hud.show(phase, autoHideAfter: hideAfter)
    }

    private func reset() {
        // A follow-up that ended with no answer, however it ended (too short, nothing heard, a selection too long, a
        // failure): the card it was asked over comes back as it was, with the same conversation (WO-96). After an answer
        // there's nothing held, and this does nothing.
        if askCard.restore() { note("ask: follow-up ended with no answer — the earlier answer is back") }
        dropSpeculativeMode()
        dropSpeculativePolish()
        dropEarlyPolish()
        session.ended()
        preRollSeconds = 0
        pipeline = nil
        record = nil
        retriedFrom = nil
        dictationSettings = nil
        pasteTarget = nil
        dropSelection()
        processingTask = nil
        polishLedger = nil
        stopCursorContextRead()
        cursorContext = nil
        contextSent = ContextSent()
        dropModeContext()
    }

    // MARK: - Misc

    /// OpenRouter model metadata, used to turn reasoning off for the clean-up models.
    func refreshModelInfo() {
        let usesOpenRouter = settings.polishProvider == .openrouter
            || (settings.polishBackupEnabled && settings.polishBackupProvider == .openrouter)
        guard usesOpenRouter, let endpoint = settings.endpoint(for: .openrouter) else { return }
        // The list is every OpenRouter model, whichever one is chosen: typing a model ID, a key at a time, needs no new
        // download. It's fetched again for another address or key, after a failure, or once it's ten minutes old.
        let source = endpoint.baseURL.absoluteString + "|" + endpoint.apiKey
        if source == modelInfoSource, modelInfoLoading
            || (!modelInfo.isEmpty && modelInfoFetchedAt.map { Date().timeIntervalSince($0) < 600 } == true) { return }
        modelInfoSource = source
        modelInfoLoading = true
        Task { [weak self] in
            let models = try? await APIClient(endpoint: endpoint).listModels()
            guard let self, self.modelInfoSource == source else { return }
            self.modelInfoLoading = false
            guard let models else { return }
            self.modelInfo = Dictionary(models.map { ($0.id, $0) }, uniquingKeysWith: { a, _ in a })
            self.modelInfoFetchedAt = Date()
        }
    }

    private func playSound(_ name: String) {
        guard settings.playSounds, let sound = NSSound(named: name) else { return }
        sound.volume = 0.35
        sound.play()
    }
}
