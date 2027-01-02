using System.Diagnostics;
using Microsoft.UI.Dispatching;
using OpenTypeless.Audio;
using OpenTypeless.Input;
using OpenTypeless.Native;
using OpenTypeless.Services;
using OpenTypeless.UI;
using TypelessCore;

namespace OpenTypeless.Session;

/// <summary>Thread-safe running sample count (written on the capture thread, read on the UI thread).</summary>
internal sealed class SampleCounter
{
    private long _count;
    public void Add(int n) => Interlocked.Add(ref _count, n);
    public long Samples => Interlocked.Read(ref _count);
    public double Seconds => AudioFormat.Seconds((int)Samples);
}

internal static class TranslationFallbackText
{
    /// <summary>Why a translation couldn't be used, for History.</summary>
    public static string TranslationReason(this PolishFallback fallback) => fallback switch
    {
        PolishFallback.Truncated => L("翻译被截断了", "the translation was cut off"),
        PolishFallback.Answered => L("模型回答了内容，没有翻译", "the model answered instead of translating"),
        PolishFallback.Summarised => L("翻译漏掉了太多内容", "the translation left too much out"),
        PolishFallback.Untranslated => L("结果不是目标语言", "it didn't come back in the target language"),
        _ => L("没有可用的翻译", "no usable translation came back"),
    };
}

/// <summary>
/// Whether a clean-up request carried the text around the cursor (set as the requests go out, on any thread; read on the
/// UI thread), for History.
/// </summary>
internal sealed class ContextSent
{
    private volatile bool _value;
    public void Mark() => _value = true;
    public bool IsSet => _value;
}

internal static class CommandText
{
    /// <summary>Why an edit of a selection couldn't be used, for History and the capsule.</summary>
    public static string CommandReason(this PolishFallback fallback) => fallback switch
    {
        PolishFallback.Truncated => L("改写被截断了", "the rewrite was cut off"),
        PolishFallback.Answered => L("模型回复了别的内容，没有改写", "the model replied instead of editing"),
        _ => L("没有可用的改写", "no usable rewrite came back"),
    };

    /// <summary>What the capsule says when the selection can't be edited by voice.</summary>
    public static string Message(this SelectionRefusal refusal) => refusal switch
    {
        SelectionRefusal.Terminal => L("终端里的文字不能用语音编辑", "Text in a terminal can't be edited by voice"),
        SelectionRefusal.SecureField => L("密码框不能用语音编辑", "Password fields can't be edited by voice"),
        SelectionRefusal.UnreadableInEditor => L("读不到这个编辑器里选中的文字", "Can't read the selection in this editor"),
        SelectionRefusal.TooLong tooLong => L($"选中的文字太长（{tooLong.Count} 字符，最多 {SelectionCommand.MaxCharacters}）",
                                              $"The selection is too long ({tooLong.Count} characters; up to {SelectionCommand.MaxCharacters})"),
        _ => L("没有选中文字：先选中要修改的文字，再按住听写快捷键说出怎么改",
               "No text selected — select the text to change, then hold the dictation shortcut and say how"),
    };

    /// <summary>Why an edit went to the clipboard instead of over the selection.</summary>
    public static string Message(this SelectionCommand.ClipboardReason reason) => reason switch
    {
        SelectionCommand.ClipboardReason.Locked => L("屏幕已锁定，改写后的文字已复制", "Screen locked — the edited text is on the clipboard"),
        SelectionCommand.ClipboardReason.MovedAway => L("已切换到别的窗口，改写后的文字已复制",
                                                        "You moved to another window — the edited text is on the clipboard"),
        SelectionCommand.ClipboardReason.SelectionChanged => L("选中的文字变了，改写后的文字已复制",
                                                               "The selection changed — the edited text is on the clipboard"),
        _ => L("这里不能粘贴，改写后的文字已复制", "Can't paste there — the edited text is on the clipboard"),
    };
}

/// <summary>
/// Orchestrates one dictation: hotkey → record → chunked STT → polish → paste. UI-thread only. What each key, click and
/// system event does to it is <see cref="DictationSession"/>'s to decide (in TypelessCore, as in the macOS app, with
/// shared test cases); this class tells it what happened and carries out what it answers, with the microphone, the
/// capsule, History and the paste.
/// </summary>
public sealed partial class SessionController
{
    public event Action? StateChanged;
    /// <summary>What the keyboard hook is to know about the dictation, for the digits that pick a mode (WO-207, see <see cref="ModeDigits"/>), at every change.</summary>
    public event Action<ModeDigits.Run>? DigitRunChanged;
    private ModeDigits.Run _digitRun;
    /// <summary>Asks the app to open the settings window (on a page, or null for the current one).</summary>
    public event Action<string?>? OpenSettingsRequested;
    /// <summary>Asks the app to open the settings window on a page's section (and row): page, section, row.</summary>
    public event Action<string, string, string?>? LandSettingsRequested;
    /// <summary>Asks the app to open History on a dictation, by ID, its comparison open (WO-219).</summary>
    public event Action<string>? ShowInHistoryRequested;

    /// <summary>
    /// Asks for Settings on <paramref name="page"/>, landing on <paramref name="section"/> (and <paramref name="row"/> in
    /// it): onboarding's "Set them up in Modes ›" (WO-108).
    /// </summary>
    public void RequestSettingsLanding(string page, string section, string? row = null) => LandSettingsRequested?.Invoke(page, section, row);

    /// <summary>
    /// Where the dictation stands: whether one is recording or being processed, hands-free or held, in which mode, which
    /// one is current, and whether its text is pasted (see <see cref="DictationSession"/>).
    /// </summary>
    private readonly DictationSession _session = new();

    /// <summary>The session's phase, for the views that watch it (see <see cref="StateChanged"/>).</summary>
    public SessionPhase State => _session.Phase;

    /// <summary>Whether the recording runs hands-free (a tap started it): the tray panel then says to tap the key to finish.</summary>
    public bool IsHandsFree => _session.HandsFree;

    public string? LastError { get; private set; }

    public HudController Hud { get; } = new();
    /// <summary>The card above the capsule that a question's answer streams into (WO-75, see <see cref="AskCommand"/>).</summary>
    public AskCardController AskCard { get; } = new();

    /// <summary>
    /// The questions asked one after another while the card showed (WO-88): Ask pressed while an answer is on the card
    /// asks a follow-up, which carries them (see <see cref="AskCommand.EarlierTurns"/>). The first question's History ID
    /// names the conversation. It lives until the card goes for good or a dictation that isn't a question starts; a
    /// follow-up that ends with no answer leaves it as it was (WO-96, see <see cref="AskConversation.After"/>). As macOS.
    /// </summary>
    private AskConversation? _askConversation;

    /// <summary>The conversation the question being recorded goes on, taken as it started (null for a question of its own).</summary>
    private AskConversation? _askFollowsUp;
    private readonly EditWatcher _editWatcher = new();
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly HistoryStore _history = HistoryStore.Shared;
    private readonly AudioRecorder _recorder = new();
    /// <summary>Receives every microphone sample; hands them to the running dictation, or keeps a pre-roll in between.</summary>
    private readonly AudioSink _sink = new();
    /// <summary>The input the running recorder was opened on (it may keep running between dictations when warm).</summary>
    private string? _openDeviceId;
    /// <summary>Audio from before the key was pressed at the start of this dictation (only with a warm microphone).</summary>
    private double _preRollSeconds;
    /// <summary>Windows' own recognition shown above the capsule while recording, when Live preview is on.</summary>
    private LivePreview? _preview;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();

    private TranscriptionPipeline? _pipeline;
    private WavFileWriter? _writer;
    private DictationRecord? _record;
    /// <summary>The entry a retry under way runs on, as it was before: what Esc or a failure leaves in History (<see cref="DictationRecord.Stopped"/>).</summary>
    private DictationRecord? _retriedFrom;

    /// <summary>
    /// Whether <paramref name="id"/> is the dictation being recorded or processed right now, a retry included: History
    /// mustn't delete it, since the run's next save would write it back half-deleted (WO-79).
    /// </summary>
    public bool IsWorkingOn(string id) => State != SessionPhase.Idle && _record?.Id == id;
    /// <summary>
    /// What the running dictation goes by: the global settings with the profile of the app it was started in, taken once
    /// when it started (see <see cref="DictationSettings"/>).
    /// </summary>
    private DictationSettings? _dictationSettings;
    /// <summary>
    /// The settings of the last dictation a website had some for (WO-209), by its record's ID, in memory only: a retry right
    /// after it failed runs with them again. The record itself never says they were a website's, nor whose.
    /// </summary>
    private (string RecordId, string Host, DictationSettings Settings)? _siteDictation;
    /// <summary>A digit picked the running recording's mode (WO-207), which a website's settings then leave alone.</summary>
    private bool _modePicked;
    private SampleCounter _counter = new();
    /// <summary>
    /// Second keys that switch the recording's mode while the hotkey is held (see <see cref="ModeChords{TMode}"/>): the
    /// translation chord's, while translation mode is on (see <see cref="UpdateModeChords"/>, which also gives the hotkey
    /// hook the keys to keep from the focused app).
    /// </summary>
    public ModeChords<RecordingMode> ModeChords => _session.Chords;
    /// <summary>What the running recording is for; plain dictation at every start.</summary>
    public RecordingMode Mode => _session.Mode;
    /// <summary>
    /// Command mode: the selection being read (or read) when the chord was pressed, where, and how many clicks and keys
    /// had reached apps by then (see <see cref="ReadSelection"/>). Dropped with the recording, or when another chord
    /// switches it to another mode.
    /// </summary>
    private Task<(SelectedText.Place? Place, SelectionRead Read, long Mark)>? _selection;
    private CancellationTokenSource? _selectionCancel;
    /// <summary>
    /// The foreground window when the recording stopped, where the text is meant to go (for a retry, the window "Paste last
    /// dictation" was asked for in, or 0).
    /// </summary>
    private nint _pasteTarget;
    /// <summary>
    /// Cancelled recordings still being transcribed in the background (see <see cref="KeepCancelledRecording"/>). A retry
    /// from History takes the record over, and the background result is then dropped rather than written over the retry's.
    /// </summary>
    private readonly HashSet<string> _keptInBackground = new();
    private CancellationTokenSource? _processing;
    private DispatcherQueueTimer? _maxDurationTimer;
    /// <summary>Says that the recording is about to end by itself, and takes that away again (see <see cref="RecordingLimit"/>).</summary>
    private DispatcherQueueTimer? _endsSoonTimer;
    /// <summary>
    /// Ends a hands-free dictation after the pause chosen in Recording &amp; text (WO-115, see <see cref="SilenceStop"/>):
    /// fed from the sink's handler, under its lock; null while the setting is Off and between dictations. The UI thread
    /// only compares it, to know that what it hears from it is about this dictation.
    /// </summary>
    private SilenceWatch? _silenceWatch;
    /// <summary>Keeps the connections warm while recording (see <see cref="WarmConnections"/>).</summary>
    private DispatcherQueueTimer? _warmTimer;
    private readonly Preconnector _preconnector = new();
    /// <summary>Silences the speakers while recording, when that's switched on.</summary>
    private readonly OutputMute _outputMute = new();
    /// <summary>Since the running recording began, for what the microphone should have delivered (see <see cref="CaptureWatch.Summary"/>).</summary>
    private readonly Stopwatch _captureClock = new();
    /// <summary>
    /// Why a recording's text may not be all that was said (the microphone went away, or dropped some of it), and which
    /// recording's: said with its text, or after it, since the capsule goes on to the next phase at once.
    /// </summary>
    private (string RecordId, string Message)? _interruption;
    /// <summary>A clean-up started before the key was released, on the transcript a speculative tail gave.</summary>
    private SpeculativePolish? _speculativePolish;
    /// <summary>A mode's request started before the key was released (WO-144), on the transcript a speculative tail gave.</summary>
    private SpeculativeMode? _speculativeMode;
    /// <summary>Numbers the modes' requests started ahead of time, so a late failure is told from the one out now.</summary>
    private int _modeSpeculations;
    /// <summary>
    /// WO-155: how many of the mode's requests this dictation started ahead of time (at most
    /// <see cref="CustomModes.SpeculationLimit"/>); reset as a recording starts, not by a mode switch.
    /// </summary>
    private int _modeRequestsAhead;
    /// <summary>Whether this dictation's log says already that no more start ahead of time (WO-155).</summary>
    private bool _modeRequestsAheadCapped;
    /// <summary>
    /// WO-152: the recording whose mode takes a context (the selection or the clipboard), set as it starts; null for any
    /// other, and for a retry or a redo, which send none.
    /// </summary>
    private string? _modeContextRecord;
    /// <summary>WO-152: the selection read as that recording started, for a mode that takes it (null when there was none).</summary>
    private Task<string?>? _modeSelectionRead;
    private CancellationTokenSource? _modeSelectionCancel;
    /// <summary>What <see cref="_modeSelectionRead"/> found, once it's in (null when there was none).</summary>
    private string? _modeSelection;
    /// <summary>
    /// WO-157: whether <see cref="_modeSelectionRead"/> has finished, with or without text. Until then no request starts
    /// ahead of time (<see cref="CustomModes.Speculates"/>' contextReady): one keyed without the selection would be dropped,
    /// and billed, at release.
    /// </summary>
    private bool _modeSelectionDone;
    /// <summary>Whether this dictation's log says already that the request ahead of time waits for the selection (WO-157).</summary>
    private bool _modeSelectionWaitNoted;
    /// <summary>
    /// WO-152: the clipboard's text, read once as the recording started (WO-157), for a mode that takes it (null when it had
    /// none). Every pause and release use this one value.
    /// </summary>
    private string? _modeClipboard;
    /// <summary>A long dictation's settled parts, cleaned up while the speaker is still talking (see <see cref="EarlyPolish"/>).</summary>
    private EarlyPolish? _earlyPolish;
    /// <summary>
    /// Where the early clean-up's requests are built and sent (see <see cref="SettledChanged"/>), one after the other: a
    /// long dictation's request keys take a while to build, and the UI thread draws the capsule meanwhile.
    /// </summary>
    private Task _earlyPolishQueue = Task.CompletedTask;
    /// <summary>How many settled transcripts were passed on to the early clean-up, numbering them (see <see cref="EarlyPolish.Update(string, PolishRoute, PolishRoute?, int?)"/>).</summary>
    private int _settledCount;
    /// <summary>Clean-ups started ahead of time that finished but were then dropped because the speaker went on: they were billed too.</summary>
    private readonly List<SegmentedPolishResult> _discardedPolishes = new();
    /// <summary>
    /// The clean-up, translation or edit answers of the run being processed, kept as they come in (see
    /// <see cref="PolishLedger"/>), so that Esc (see <see cref="Cancel"/>) counts them too; null between runs.
    /// </summary>
    private PolishLedger? _polishLedger;
    /// <summary>
    /// The records whose run is accounted (see <see cref="Account"/>): once per run, whichever way it ends first, Esc or the
    /// end of its processing. Never emptied: a recording's record ID is new, and a retry takes out only its own record's,
    /// so a cancelled run still winding down while the next one starts is never counted twice. One short string per
    /// dictation, for as long as the app runs.
    /// </summary>
    private readonly HashSet<string> _accountedRuns = new();
    private Dictionary<string, ModelInfo> _modelInfo = new();
    /// <summary>
    /// The text around the cursor in the field being dictated into, read as recording started, for the clean-up to spell
    /// names by (see <see cref="CursorContext"/>); null when that's off or there was none. Never saved.
    /// </summary>
    private string? _cursorContext;
    /// <summary>That read, while it's still under way.</summary>
    private CursorContextRead? _cursorRead;
    /// <summary>
    /// Whether this dictation's clean-up requests carried that text, for History. A new one for each dictation: work still
    /// out for an earlier one holds on to its own.
    /// </summary>
    private ContextSent _contextSent = new();

    private FileTranscriber? _files;

    /// <summary>Audio and video files being transcribed into History, alongside (never instead of) dictating.</summary>
    public FileTranscriber Files => _files ??= new FileTranscriber(this);

    /// <summary>A dictation (an earlier one sent again by itself included), a question's card, a redo or a file under way: an update mustn't install by itself over it.</summary>
    public bool IsBusy => State != SessionPhase.Idle || KeepsEscape || IsRecovering || _files is { IsBusy: true };

    /// <summary>Quitting: a file being transcribed keeps what it has (see <see cref="FileTranscriber.StopForQuit"/>), if one ever started.</summary>
    public void StopFilesForQuit() => _files?.StopForQuit();

    public SessionController()
    {
        // Watched from now on, so the first dictation already knows whether the network is down.
        NetworkStatus.Start();
        NetworkStatus.Changed += _preconnector.Forget;
        NetworkStatus.Changed += () => _dispatcher.TryEnqueue(() => _retrier?.NetworkChanged());
        _session.PhaseChanged += () =>
        {
            KeepAwake.Follow(State);
            // The capsule is the dictation's from now on, whatever redo it showed (WO-167).
            if (State != SessionPhase.Idle) _redoRuns.CapsuleTaken();
            ReportDigitRun();
            StateChanged?.Invoke();
        };
        _editWatcher.OnCorrections = (corrections, quiet) =>
        {
            if (!_settings.LearnFromEdits) return;
            var added = _settings.Learn(corrections);
            Note($"learned from edits: {string.Join(", ", corrections.Select(c => $"{c.Heard} → {c.Corrected}"))}, new: {string.Join(", ", added)}");
            if (added.Count > 0 && !quiet && State == SessionPhase.Idle)
            {
                Hud.Show(new HudPhase.Learned(string.Join(L("、", ", "), added)), 2.5);
            }
        };
        _editWatcher.OnEdit = (inserted, edited) => StyleLearner.Shared.RecordEdit(inserted, edited);
        StyleLearner.Shared.ModelInfoFor = model => _modelInfo.GetValueOrDefault(model);
        StyleLearner.Shared.OnSpendReminder = reminder => Hud.ShowWhenFree(new HudPhase.Spending(reminder), 4);
        AppDataWrites.CantSave += TellCantSave;
        AppSettings.CantSave += TellCantSave;
        _recorder.OnFailure = error => _dispatcher.TryRun("session", () =>
        {
            // The recorder has stopped: a warm microphone is opened again once idle (or by the next dictation).
            _openDeviceId = null;
            Abort(L("录音中断：", "Recording interrupted: ") + error.Message);
        });
        // Set once: while the microphone is kept warm the recorder runs between dictations too.
        _recorder.OnSamples = _sink.Deliver;
        var hudModel = Hud.Model;
        _recorder.OnLevel = level =>
        {
            if (_sink.IsRecording) _dispatcher.TryRun("session", () => hudModel.Push(level));
        };
        // The capsule's buttons: ✕ (and ■ while processing) is Esc for what the capsule shows, ↑ is letting go of the key.
        hudModel.CancelRequested += CapsuleCancelled;
        hudModel.FinishRequested += FinishPressed;
        hudModel.ChangeMicrophoneRequested += ChangeMicrophone;
        hudModel.ShowCheckRequested += ShowCheck;
        // The Ask card gone for good (✕, Esc, Insert, Copy, Scratchpad, the idle clock, a key or a click elsewhere): its
        // conversation ends with it (WO-96).
        AskCard.Closed += () => _askConversation = AskConversation.After(AskConversation.Outcome.CardClosed, _askConversation);
    }

    private bool _toldCantSave;

    /// <summary>What's said and set stays only until the app quits, as long as the disk is full: said once, not for every file. Any thread.</summary>
    private void TellCantSave() => _dispatcher.TryEnqueue(() =>
    {
        if (_toldCantSave) return;
        _toldCantSave = true;
        Hud.ShowWhenFree(new HudPhase.Error(L("无法保存到磁盘，请检查剩余空间。", "Can't save to the disk. Check its free space.")), 4);
    });

    private string? ChosenDeviceId => _settings.MicrophoneId.Length == 0 ? null : _settings.MicrophoneId;

    /// <summary>
    /// The running dictation is still capturing: recording, or in the moment after the key is released while the last
    /// of the audio comes in (see <see cref="FinishRecording"/>).
    /// </summary>
    private bool IsCapturing => _writer != null;

    /// <summary>
    /// With "Keep microphone ready" on, keeps the recorder running between dictations (on the chosen input), so a
    /// dictation starts at once and includes the moment before the key; otherwise lets it stop. Called at launch,
    /// when settings change and after each dictation.
    /// </summary>
    public void UpdateWarmMicrophone()
    {
        if (State != SessionPhase.Idle) return;
        if (_settings.KeepMicrophoneWarm && Permissions.MicrophoneGranted && !_session.IsLocked)
        {
            if (_recorder.IsRecording && _openDeviceId == ChosenDeviceId) return;
            _recorder.Stop();
            _recorder.DeviceId = ChosenDeviceId;
            _recorder.StandInIds = _settings.RecentMicrophones;
            // The pre-roll fills from here on.
            _sink.End();
            try
            {
                _recorder.Start();
                _openDeviceId = ChosenDeviceId;
                Note("microphone kept warm");
            }
            catch (Exception error)
            {
                Note("couldn't keep the microphone warm: " + error.Message);
            }
        }
        else if (_recorder.IsRecording)
        {
            _recorder.Stop();
            _openDeviceId = null;
            // Nor is what it heard last kept for the next dictation (from before the session locked, say).
            _sink.End();
        }
    }

    /// <summary>An audio device came or went: an output a recording left muted or lowered may be back.</summary>
    public void DevicesChanged() => _outputMute.DevicesChanged();

    // MARK: - Hotkey events

    private static void Note(string text) => AppLog.Debug("session", text);

    /// <summary>Does what the session decided, in order (see <see cref="SessionEffect"/>).</summary>
    /// <param name="pressedAt">When the hotkey went down, for a recording that starts.</param>
    /// <param name="reason">Why a "Paste last dictation" still waiting was dropped, for the log.</param>
    private void CarryOut(IReadOnlyList<SessionEffect> effects, double pressedAt = 0, string reason = "")
    {
        foreach (var effect in effects)
        {
            switch (effect)
            {
                case SessionEffect.StartRecording:
                    StartRecording(pressedAt);
                    break;
                case SessionEffect.FinishRecording:
                    FinishRecording();
                    break;
                case SessionEffect.StopPressed:
                    _stopPressed = Stopwatch.GetTimestamp();
                    _pipeline?.StopPressed();
                    break;
                case SessionEffect.StopTakenBack:
                    _stopPressed = null;
                    _pipeline?.StopTakenBack();
                    break;
                case SessionEffect.SwitchMode switched:
                    SwitchMode(switched.Mode);
                    break;
                case SessionEffect.RunMode picked:
                    RunMode(picked.Id);
                    break;
                case SessionEffect.Cancel cancelled:
                    Cancel(cancelled.Silently);
                    break;
                case SessionEffect.KeepCancelled:
                    KeepCancelledRecording();
                    break;
                case SessionEffect.PasteLastDropped:
                    Note($"paste last dictation dropped — {reason}");
                    break;
                case SessionEffect.Perform performed:
                    RunAction(performed.Action, _settings.Shortcut(performed.Action));
                    break;
            }
        }
        // A tap made it hands-free, which is no change of phase.
        ReportDigitRun();
    }

    private void ReportDigitRun()
    {
        var run = _session.DigitRun;
        if (run == _digitRun) return;
        _digitRun = run;
        DigitRunChanged?.Invoke(run);
    }

    /// <summary>How long the running recording is so far, without what the warm microphone heard before the key.</summary>
    private double RecordedSeconds => _counter.Seconds - _preRollSeconds;

    /// <param name="at">When the key went down (the event's own time, see <see cref="HotkeyPress"/>).</param>
    public void HotkeyPressed(double at)
    {
        switch (State)
        {
            case SessionPhase.Idle:
                Note("start recording");
                break;
            case SessionPhase.Recording when _session.HandsFree && _session.DigitsHoldStop && !Mode.IsHeldMode():
                Note("held again (hands-free): stops when it's let go of or held on, unless a digit comes with it");
                break;
            case SessionPhase.Recording when _session.HandsFree:
                Note("stop (hands-free)");
                break;
            case SessionPhase.Recording:
                Note("press ignored — already recording");
                break;
            default:
                Note("press ignored — still processing the previous dictation");
                break;
        }
        CarryOut(_session.HotkeyDown(), at, "a dictation started");
        // Held on without a digit, it stops the recording all the same (WO-207): a press never does nothing, and a release
        // that's missed can't leave the recording running.
        if (_session.WaitingStop is { } press) _ = StopOnceHeld(press);
    }

    /// <summary>On the UI thread, which it's called on and comes back to.</summary>
    private async Task StopOnceHeld(int press)
    {
        await Task.Delay(TimeSpan.FromSeconds(DictationSession.StopHoldLimit));
        _dispatcher.TryRun("session", () =>
        {
            var effects = _session.StopHeld(press);
            if (effects.Count > 0) Note("stop (hands-free, the key held on)");
            CarryOut(effects);
        });
    }

    public void HotkeyReleased(double at)
    {
        if (State != SessionPhase.Recording || _session.PressedAt is not { } pressedAt)
        {
            // Only that the key is up: the press that ended the recording has no more digits (WO-207).
            CarryOut(_session.HotkeyUp(at));
            return;
        }
        var wasHandsFree = _session.HandsFree;
        var effects = _session.HotkeyUp(at);
        if (wasHandsFree)
        {
            // Held again to stop, or with a digit (WO-207); after a tap that only started it, nothing.
            if (effects.Count > 0) Note("stop (hands-free)");
            CarryOut(effects);
            return;
        }
        var held = at - pressedAt;
        Note(_session.HandsFree ? $"tap ({held:0.00}s) → hands-free" : $"released after {held:0.00}s → stop");
        CarryOut(effects);
    }

    /// <summary>
    /// The Ask shortcut went down (see <see cref="AskCommand"/>): held, it records a question until it's let go of; tapped,
    /// hands-free until it's pressed again.
    /// </summary>
    /// <param name="at">When the key went down (the event's own time).</param>
    public void AskPressed(double at)
    {
        if (State == SessionPhase.Idle) Note("start a question");
        else if (State == SessionPhase.Recording && _session.HandsFree && Mode == RecordingMode.Ask) Note("stop the question (hands-free)");
        else Note("ask ignored — a dictation is under way");
        CarryOut(_session.AskDown(), at, "a question started");
    }

    public void AskReleased(double at)
    {
        if (State != SessionPhase.Recording || Mode != RecordingMode.Ask || _session.HandsFree) return;
        CarryOut(_session.AskUp(at));
    }

    /// <summary>
    /// Another key went down with Ask's key, a modifier on its own, held (WO-105): soon after its press a key combination
    /// (Right Ctrl + C), and the question stops as if it never started.
    /// </summary>
    public void AskOtherKeyPressed(double at)
    {
        var effects = _session.AskOtherKey(at);
        if (effects.Count > 0) Note("question cancelled — another key was pressed with Ask's key (treated as a key combo)");
        CarryOut(effects);
    }

    /// <summary>
    /// A custom mode's key went down (WO-124, see <see cref="CustomModes"/>): held, it records until it's let go of, and
    /// what was said goes to the model with the mode's instruction. A slot with no mode that's on does nothing.
    /// </summary>
    public void ModePressed(int slot, double at)
    {
        if (_settings.CustomModeIn(slot) is not { IsOn: true }) return;
        Note(State == SessionPhase.Idle ? $"start mode {slot}" : $"mode {slot} ignored — a dictation is under way");
        CarryOut(_session.ModeDown(slot), at, "a mode started");
    }

    public void ModeReleased(int slot, double at)
    {
        if (State != SessionPhase.Recording || Mode != RecordingMode.Custom) return;
        CarryOut(_session.ModeUp(slot));
    }

    /// <summary>
    /// Another key went down with a custom mode's key, a modifier on its own, held: soon after its press a key
    /// combination, and the recording stops as if it never started, as with Ask's key.
    /// </summary>
    public void ModeOtherKeyPressed(int slot, double at)
    {
        var effects = _session.ModeOtherKey(slot, at);
        if (effects.Count > 0) Note("mode cancelled — another key was pressed with its key (treated as a key combo)");
        CarryOut(effects);
    }

    /// <summary>The tray panel's Ask tile: a question recorded hands-free, ended by the Ask shortcut or the capsule's ↑.</summary>
    public void AskRequested() => CarryOut(_session.AskRequested(), reason: "a question started");

    /// <summary>
    /// Where the pause after the speech stands (WO-115, see <see cref="SilenceWatch"/>), for <paramref name="watch"/>'s
    /// dictation. Only a hands-free dictation (plain or translated; never a held one, a question or an edit) shows
    /// "Finishing…" in its last second and then stops, as a second tap would: clean-up, insert, the send key and History
    /// as usual.
    /// </summary>
    private void SilenceChanged(SilenceWatch.Status status, SilenceWatch watch)
    {
        if (watch != _silenceWatch || State != SessionPhase.Recording) return;
        if (!_session.HandsFree || Mode is not (RecordingMode.Dictation or RecordingMode.Translate))
        {
            Hud.Model.ShowFinishing(null);
            return;
        }
        switch (status)
        {
            case SilenceWatch.Status.Finishing finishing:
                Hud.Model.ShowFinishing(finishing.Ring);
                break;
            case SilenceWatch.Status.Stop:
                var effects = _session.FinishRequested();
                if (effects.Count == 0) return;
                Note(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"stop (silence {watch.Seconds:0.0} s)"));
                CarryOut(effects);
                break;
            default:
                Hud.Model.ShowFinishing(null);
                break;
        }
    }

    /// <summary>The capsule's ↑ was clicked: the recording ends as letting go of the key (or the second tap, hands-free) would.</summary>
    public void FinishPressed()
    {
        var effects = _session.FinishRequested();
        if (effects.Count == 0) return;
        Note("stop (capsule button)");
        CarryOut(effects);
    }

    /// <summary>
    /// Another key went down while the hotkey was held: a registered chord switches the recording's mode; otherwise
    /// Right Ctrl + C and similar combos shouldn't start a dictation.
    /// </summary>
    public void OtherKeyPressed(int keyCode, double at)
    {
        var effects = _session.OtherKey(keyCode, at);
        foreach (var effect in effects)
        {
            switch (effect)
            {
                case SessionEffect.SwitchMode switched:
                    Note($"mode → {switched.Mode} (chord key {keyCode})");
                    break;
                case SessionEffect.Cancel:
                    Note("cancelled — another key was pressed with the shortcut (treated as a key combo)");
                    break;
            }
        }
        CarryOut(effects);
    }

    /// <summary>
    /// A digit went down that the keyboard hook kept for the dictation (WO-207): 1 to 6 pick one of the speaker's modes by its
    /// place in their list, 0 plain dictation.
    /// </summary>
    public void ModeDigitPressed(int digit)
    {
        var effects = _session.DigitDown(digit, _settings.CustomModes);
        if (effects.Count == 0) Note($"digit {digit}: the mode stays");
        CarryOut(effects);
    }

    /// <summary>
    /// Whether digits pick modes now (WO-207), for the keyboard hook; and whether the dictation key's press, hands-free,
    /// waits for one. At launch, and whenever the settings it depends on change.
    /// </summary>
    public bool UpdateModeDigits()
    {
        var offered = ModeDigits.Offered(_settings.ModeDigits, _settings.CustomModes);
        _session.DigitsHoldStop = offered && _settings.Hotkey.DigitModifiers is null;
        return offered;
    }

    /// <summary>
    /// The running recording becomes the speaker's own mode <paramref name="id"/>'s, or (null) plain dictation's, the
    /// clean-up's, also where the app's profile has a mode (WO-207): the whole of it, what was said already included, is
    /// finished in the mode that stands as it ends. The mode's context is read now, and only if it takes one; what the last
    /// mode read, and a request started ahead of time for it, are dropped.
    /// </summary>
    private void RunMode(string? id)
    {
        var custom = _settings.CustomModeById(id);
        // Deleted a moment ago.
        if (id is not null && custom is null) return;
        if (Mode == RecordingMode.Command) DropSelection();
        _session.Switched(RecordingMode.Dictation, custom?.Id);
        _modePicked = true;
        if (_record is { } record) record.Translation = null;
        ReadForMode(custom);
        Note(custom is null ? "plain dictation (picked while speaking)" : $"mode “{custom.Name}” (custom, picked while speaking)");
        Hud.Model.Badge = custom is null ? null : CustomModes.Badge(custom.Name);
        Hud.AnnounceMode(custom?.Name ?? L("听写", "Dictate"));
        SpeculateAgain();
    }

    /// <summary>
    /// The running dictation is <paramref name="custom"/>'s from now on, or (null) the clean-up's: the record says so, what
    /// the last one read as context is dropped, and what this one takes is read.
    /// </summary>
    private void ReadForMode(CustomMode? custom)
    {
        SetRecordMode(custom);
        DropModeContext();
        if (custom is not null)
        {
            DropEarlyPolish();
            ReadModeContext(custom, _settings.Hotkey);
        }
        else if (_dictationSettings is { PolishEnabled: true } && _settings.UseCursorContext && _cursorRead is null && _cursorContext is null)
        {
            // The app's mode had no use for it; the field still holds only what the speaker typed.
            StartCursorContextRead();
        }
    }

    /// <summary>
    /// The browser in front as the recording started is on a page (WO-209, <paramref name="reading"/>, null where it didn't
    /// say): its website's settings apply to this dictation from here on, in place of the browser's own. The recording ran
    /// all along, so what's under way goes over to them: the spoken language while nothing has been transcribed yet (else
    /// it stays), the preview, the clean-up's connections, and the mode, unless the speaker picked one meanwhile. Nothing
    /// says which website it was, here or in the record.
    /// </summary>
    private async Task TakeSite(Task<string?> reading, string? browser)
    {
        var generation = _session.Generation;
        var host = await reading.ConfigureAwait(false);
        if (host is null) return;
        _dispatcher.TryRun("session", () =>
        {
            if (_session.Generation != generation || State != SessionPhase.Recording) return;
            if (_settings.DictationSettingsForSite(host, browser) is { } found) UseSite(OnTrial(found), host);
        });
    }

    /// <summary>
    /// Whether the page in front is still the one whose settings this dictation has (WO-209), asked before Enter is pressed
    /// because of them: in another tab it would send something else. True for a dictation without a website's; a browser
    /// that doesn't say in time gets no Enter.
    /// </summary>
    private async Task<bool> IsOnSamePage()
    {
        if (_siteDictation is not { } site || site.RecordId != _record?.Id) return true;
        if (await SiteReader.Host() == site.Host) return true;
        Note("Enter not pressed: another page is in front, or the browser didn't say");
        return false;
    }

    private void UseSite(DictationSettings dictation, string host)
    {
        if (_record is not { } record || _pipeline is not { } pipeline || _dictationSettings is not { } before) return;
        if (dictation.Language != before.Language)
        {
            if (pipeline.UseLanguage(dictation.Language, OfflineRouteFor(dictation.Language))) StartPreview(dictation.Language);
            else dictation = dictation with { Language = before.Language };
        }
        _dictationSettings = dictation;
        _siteDictation = (record.Id, host, dictation);
        record.ProfileId = dictation.ProfileId;
        record.ProfileName = dictation.ProfileName;
        record.Recommendation = dictation.Recommendation?.Id();
        record.ChunkLanguage = dictation.Language;
        Note("a website's settings");
        if (dictation.PolishEnabled && !before.PolishEnabled) WarmConnections(true);
        if (!dictation.PolishEnabled)
        {
            StopCursorContextRead();
            _cursorContext = null;
        }
        if (Mode == RecordingMode.Dictation && !_modePicked)
        {
            var mode = AppProfileMode(dictation);
            if (mode?.Id != record.CustomModeId)
            {
                _session.Switched(RecordingMode.Dictation, mode?.Id);
                ReadForMode(mode);
                Hud.Model.Badge = mode is null ? null : CustomModes.Badge(mode.Name);
                if (mode is not null) Note($"mode “{mode.Name}” (custom, from a website's settings)");
            }
            else if (mode is null && dictation.PolishEnabled && !before.PolishEnabled && _settings.UseCursorContext)
            {
                StartCursorContextRead();
            }
        }
        _history.Update(record);
        SpeculateAgain();
    }

    /// <summary>The record's mode: one of the speaker's own, or none (a dictation, or a translation).</summary>
    private void SetRecordMode(CustomMode? custom)
    {
        if (_record is not { } record) return;
        record.Mode = custom is null ? null : CustomModes.RecordMode;
        record.CustomModeName = custom?.Name;
        record.CustomModeId = custom?.Id;
    }

    /// <summary>
    /// The mode <paramref name="dictation"/>'s app profile has the dictation key run (WO-135, <see cref="AppProfile.ModeId"/>):
    /// null when it names none, when that mode was deleted or is off (the clean-up runs, as before), or while no clean-up
    /// model is set up.
    /// </summary>
    private CustomMode? AppProfileMode(DictationSettings dictation)
    {
        if (dictation.ModeId is null) return null;
        if (dictation.CustomModeIn(_settings.CustomModes) is not { } found)
        {
            Note("app profile's mode is gone or off → clean-up");
            return null;
        }
        if (_settings.PolishEndpoint is null || !_settings.IsConfigured(_settings.PolishProvider))
        {
            Note("app profile's mode skipped — no clean-up model");
            return null;
        }
        return found;
    }

    /// <summary>
    /// The running recording becomes <paramref name="mode"/>'s: the record keeps it (a retry runs the same way), the
    /// capsule shows it, and a clean-up started ahead of time with the other prompt starts again with this one. Command
    /// mode reads the selection now, while the app it's in is in front (see <see cref="ReadSelection"/>).
    /// </summary>
    private void SwitchMode(RecordingMode mode)
    {
        // A question is asked on its own shortcut: nothing switches a recording to it (see DictationSession).
        if (mode == RecordingMode.Ask) return;
        // Nor to a custom mode, which its own key starts (WO-124) or a digit picks (WO-207, RunMode).
        if (mode == RecordingMode.Custom) return;
        var translation = mode == RecordingMode.Translate ? _settings.TranslationTarget : null;
        // Translation or command mode turned off a moment ago: its chord is on its way out.
        if (mode == RecordingMode.Translate && translation is null) return;
        if (mode == RecordingMode.Command && !_settings.CommandModeEnabled) return;
        if (Mode == RecordingMode.Command) DropSelection();
        // The app profile's mode (WO-135) is the plain dictation's: a translation or an edit is theirs instead, and back to
        // dictation it's the mode's again.
        var profileMode = mode == RecordingMode.Dictation && _dictationSettings is { } current ? AppProfileMode(current) : null;
        _session.Switched(mode, profileMode?.Id);
        SetRecordMode(profileMode);
        if (_record != null)
        {
            _record.Translation = translation;
            if (mode == RecordingMode.Command) _record.Mode = SelectionCommand.RecordMode;
        }
        // Nor is what the mode took as context read on (WO-152).
        if (profileMode is null) DropModeContext();
        Hud.Model.Badge = translation?.Badge ?? (mode == RecordingMode.Command ? L("✎ 编辑", "✎ Edit")
            : profileMode != null ? CustomModes.Badge(profileMode.Name) : null);
        if (mode == RecordingMode.Command) ReadSelection();
        SpeculateAgain();
    }

    /// <summary>
    /// The recording's mode changed: what was started ahead of time for the last one is dropped, and starts again for this
    /// one on the same transcript. A mode's request (WO-144) is the mode's: a translation or an edit takes the recording
    /// from it, and back to dictation it starts again with the mode.
    /// </summary>
    private void SpeculateAgain()
    {
        if ((_speculativePolish?.Raw ?? _speculativeMode?.Raw) is { } raw)
        {
            if (_speculativeMode != null) Note("mode request started ahead of time dropped (mode switched)");
            DropSpeculativeMode();
            DropSpeculativePolish();
            // Never for an edit, which only starts once its instruction is complete.
            SpeculationChanged(raw);
        }
    }

    /// <summary>
    /// Command mode: reads the selection in the app in front, the one the edit goes back to (see <see cref="SelectedText"/>).
    /// One that can't be edited (none, in a password field or a terminal, too long) stops the recording at once and says
    /// why; nothing is pasted or copied. Read by Ctrl+C, it's only known once the keys are let go of, after a push-to-talk
    /// recording: then <see cref="EditSelection"/> says so.
    /// </summary>
    private void ReadSelection()
    {
        var generation = _session.Generation;
        var cancel = new CancellationTokenSource();
        _selectionCancel = cancel;
        var hotkey = _settings.Hotkey;
        var chordKeys = ModeChords.Keys.ToList();
        var timeout = TimeSpan.FromMinutes(Math.Max(1, _settings.MaxRecordingMinutes)) + TimeSpan.FromSeconds(10);
        // Clicks count from now on too, until the edit is done (see DeliverEdit).
        HotkeyMonitor.Shared.CountInput(true);
        var reading = Run();
        // Unless it was refused straight away (this app in front), which has already ended the recording.
        if (_selectionCancel == cancel) _selection = reading;

        async Task<(SelectedText.Place? Place, SelectionRead Read, long Mark)> Run()
        {
            var place = await SelectedText.Place.Front();
            SelectionRead read = place == null
                ? new SelectionRead.Refused(new SelectionRefusal.NoSelection())
                : await SelectedText.Read(place, hotkey, chordKeys, timeout, cancel.Token);
            var mark = HotkeyMonitor.Shared.InputCount;
            if (read is SelectionRead.Refused refused) SelectionRefused(refused.Reason, generation);
            return (place, read, mark);
        }
    }

    /// <summary>While still recording in command mode: the recording stops as if it never started, and the capsule says why.</summary>
    private void SelectionRefused(SelectionRefusal reason, int generation)
    {
        var effects = _session.SelectionRefused(generation);
        if (effects.Count == 0) return;
        Note($"command mode: selection refused ({reason}) — recording stopped");
        CarryOut(effects);
        Hud.Show(new HudPhase.Error(reason.Message()), 3);
    }

    private void DropSelection()
    {
        _selectionCancel?.Cancel();
        _selectionCancel = null;
        _selection = null;
        HotkeyMonitor.Shared.CountInput(false);
    }

    /// <summary>
    /// Registers the translation chord's keys while translation mode is on, and command mode's while that is (none
    /// otherwise), and returns every chord key,
    /// for the hotkey hook to keep from the focused app while the hotkey is held. A modifier-only hotkey's own key is
    /// never its chord. At launch, and whenever the settings it depends on change.
    /// </summary>
    public IReadOnlySet<int> UpdateModeChords()
    {
        var chords = new ModeChords<RecordingMode>();
        var hotkey = _settings.Hotkey.IsModifierOnly ? _settings.Hotkey.KeyCode : (int?)null;
        var translating = _settings.TranslationTarget != null;
        if (translating)
        {
            foreach (var key in _settings.TranslationChord.KeyCodes(hotkey))
            {
                chords.Register(key, RecordingMode.Translate);
            }
        }
        if (_settings.CommandModeEnabled)
        {
            foreach (var key in SelectionCommand.ChordKeys(_settings.CommandChord, translating ? _settings.TranslationChord : (TranslationChord?)null, hotkey))
            {
                chords.Register(key, RecordingMode.Command);
            }
        }
        _session.Chords = chords;
        return chords.Keys;
    }

    /// <summary>
    /// The send key went down while recording (see <see cref="SendKey"/>): the recording ends as if the hotkey were let go
    /// (or, hands-free, pressed again), and once its text is pasted the same key is pressed in that app to send it.
    /// </summary>
    public void SendKeyPressed()
    {
        var key = _settings.SendKey;
        var effects = _session.SendKeyDown(key);
        if (effects.Count == 0) return;
        Note($"send key {key.RawValue()} → stop, and send once the text is in");
        CarryOut(effects);
    }

    /// <summary>
    /// The screen was locked or the PC is going to sleep. A hands-free recording mustn't keep the microphone open on the
    /// lock screen, nor its text land in whatever has focus afterwards: a recording stops as with Esc (a long one is kept
    /// in History), and one being processed goes to the clipboard instead of being pasted.
    /// </summary>
    public void SystemLocked(string reason)
    {
        var phase = State;
        // A warm microphone doesn't stay on behind the lock screen either (see SystemUnlocked), nor does a "Paste last
        // dictation" still waiting go ahead once the session is unlocked again.
        var effects = _session.Locked(RecordedSeconds);
        // Nor is the text around the cursor read on: what it would find now isn't the speaker's.
        StopCursorContextRead();
        switch (phase)
        {
            case SessionPhase.Recording:
                Note($"{reason} while recording — cancelled as with Esc");
                break;
            case SessionPhase.Processing:
                Note($"{reason} while processing — the text goes to the clipboard");
                break;
        }
        CarryOut(effects, reason: reason);
        UpdateWarmMicrophone();
        SilenceWarmMicrophoneIfLocked();
    }

    /// <summary>The session was unlocked: a warm microphone can come back on.</summary>
    public void SystemUnlocked()
    {
        if (!_session.Unlocked()) return;
        UpdateWarmMicrophone();
        _retrier?.Consider();
    }

    public void EscapePressed()
    {
        switch (EscapeTargetNow)
        {
            case EscapeTarget.AskCard:
                // Between dictations, Esc closes a question's card (see AskCardController), and the hook keeps that one Esc
                // from the app in front. Once the card is gone (on its own too, WO-80), Esc goes through again.
                Note("ask card closed (Esc)");
                AskCard.Escape();
                break;
            case EscapeTarget.Redo:
                StopRedo();
                break;
            default:
                CarryOut(_session.Escape(RecordedSeconds), reason: "Esc");
                break;
        }
    }

    /// <summary>
    /// The capsule's ✕, or its ■ while it works: as Esc, but a click on a redo's capsule stops the redo, also with a
    /// question's card over it (WO-167).
    /// </summary>
    private void CapsuleCancelled()
    {
        if (State == SessionPhase.Idle && RedoShown) StopRedo();
        else EscapePressed();
    }

    /// <summary>What Esc stops right now.</summary>
    private EscapeTarget EscapeTargetNow => EscapeTargets.Of(State, AskCard.IsShown, RedoShown);

    /// <summary>Whether the capsule shows a redo at work.</summary>
    private bool RedoShown => _redoRuns.ShowsCapsule && Hud.Model.Phase is HudPhase.Working;

    /// <summary>Whether the keyboard hook keeps the next Esc from the app in front (<see cref="HotkeyMonitor.SwallowsEscape"/>): it stops something that shows.</summary>
    public bool KeepsEscape => EscapeTargetNow.KeepsKey();

    /// <summary>
    /// The capsule's "No sound from … · Change": the recording has heard nothing, so it goes as with Esc, and Settings
    /// opens on General › Microphone.
    /// </summary>
    private void ChangeMicrophone()
    {
        AppLog.Info("hud", "no-sound notice: Change");
        EscapePressed();
        LandSettingsRequested?.Invoke("recording", L("麦克风", "Microphone"), L("输入设备", "Input device"));
    }

    /// <summary>The capsule's "Check: 45 is missing · Show" (WO-219): History opens on that entry, its comparison open.</summary>
    private void ShowCheck(string record)
    {
        AppLog.Info("hud", "mode check: Show");
        Hud.Show(new HudPhase.Hidden());
        ShowInHistoryRequested?.Invoke(record);
    }

    /// <summary>
    /// Says after a mode's answer went in what's to know about it, once the capsule is free: a likely fault in it (WO-205),
    /// which a click opens in History (WO-219), before the backup having answered for the mode's own model (WO-165), which
    /// waits for the next dictation in the mode.
    /// </summary>
    private void TellAbout(SegmentedPolishResult answer, CustomMode mode, string record)
    {
        if (answer.Fault is { } fault) Hud.ShowWhenFree(new HudPhase.Check(fault.Note(answer.Missing), record), 5);
        else if (_modeBackupNotices.Notice(mode, _settings.PolishProvider, answer) is { } told) Hud.ShowWhenFree(new HudPhase.Error(told), 3);
    }

    /// <summary>
    /// The name of the input this recording runs on, from the list read off the UI thread (<see cref="MicrophoneList"/>):
    /// the one it was opened on, else the default; "" when it isn't known.
    /// </summary>
    private string RecordingMicrophoneName()
    {
        if (MicrophoneList.Last is not { } microphones) return "";
        var opened = _recorder.OpenedDeviceId is { } openedId ? microphones.All.FirstOrDefault(m => m.Id == openedId) : null;
        return (opened ?? microphones.Default)?.Name ?? "";
    }

    /// <summary>
    /// The guide's try without a key (WO-183): while it's on, dictations are recognised on this PC, whatever the settings
    /// say. Only here, never stored: the guide takes it back as its try step is left or its window closes.
    /// </summary>
    public bool TriesOnDevice { get; set; }

    /// <summary>What a dictation's speech-to-text runs on now.</summary>
    private SpeechEngine DictationEngine => SpeechSetup.Engine(_settings.SpeechEngine, TriesOnDevice);

    /// <summary><paramref name="dictation"/> as the guide's try runs it: without a clean-up that has no key, as with on-device recognition chosen.</summary>
    private DictationSettings OnTrial(DictationSettings dictation) =>
        TriesOnDevice && !SpeechSetup.CleansUp(dictation.PolishEnabled, SpeechEngine.OnDevice, _settings.IsConfigured(_settings.PolishProvider))
            ? dictation with { PolishEnabled = false }
            : dictation;

    /// <summary>
    /// Esc on a long recording: stop and insert nothing, but keep it. The rest is transcribed in the background
    /// (no clean-up), so the text is in History for a day, where it can also be re-transcribed.
    /// </summary>
    private void KeepCancelledRecording()
    {
        if (State != SessionPhase.Recording || _record is not { } record || _pipeline is not { } pipeline) return;
        StopCapture();
        PlaySound(Sounds.Kind.Stop);
        record.Duration = _counter.Seconds;
        record.Status = DictationStatus.Cancelled;
        _history.Update(record);
        Note($"cancelled after {record.Duration:0.0}s — kept in History");
        AppLog.Info("session", FormattableString.Invariant($"cancel {record.Id} after {record.Duration:0.0}s, kept in History"));
        var discarded = TakeDiscardedPolishes();
        var sent = _contextSent;
        Reset();
        Hud.Show(new HudPhase.Error(L("已取消，录音在历史记录中保留 24 小时", "Cancelled — kept in History for 24 hours")), 2.5);
        _keptInBackground.Add(record.Id);
        _ = Finish();

        async Task Finish()
        {
            string raw;
            try
            {
                raw = await pipeline.Finish();
            }
            catch (PipelineFailure failure)
            {
                raw = failure.PartialText;
            }
            catch
            {
                raw = TranscriptJoiner.Join(pipeline.CompletedTranscripts().OrderBy(p => p.Key).Select(p => p.Value));
            }
            // Counted here, outside any run (see Charge): a retry of this record may be the run under way by now.
            if (!_keptInBackground.Remove(record.Id))
            {
                // Retried from History meanwhile: that run owns the record now. Only what this one spent is counted.
                Charge(record, pipeline, null, discarded, sent);
                return;
            }
            if (_history.Records.All(r => r.Id != record.Id))
            {
                // Deleted meanwhile: the entry is gone, but what its requests cost was billed all the same.
                Charge(record, pipeline, null, discarded, sent);
                return;
            }
            // Laid out like any dictation's text, for when it's copied from History.
            record.RawText = LaidOutTranscript(raw).Text;
            record.ChunkTexts = pipeline.CompletedTranscripts();
            NoteOfflineChunks(record, pipeline);
            Charge(record, pipeline, null, discarded, sent);
            _history.Update(record);
        }
    }

    // MARK: - Recording

    /// <param name="pressedAt">
    /// The key event's own time: opening a cold microphone (a Bluetooth one can take a second or more) mustn't count
    /// against how long the key was held.
    /// </param>
    private void StartRecording(double pressedAt)
    {
        // The app in front now decides this dictation's settings, once: the text is spoken for it, so switching to another
        // app before the key is released doesn't change them (the paste still checks where focus went).
        var app = FocusProbe.ForegroundExecutable();
        var dictation = OnTrial(_settings.DictationSettingsForApp(app));
        // First of all, so the connections are ready by the time the first request goes out.
        WarmConnections(dictation.PolishEnabled);
        // A recording playing in History would be heard by the microphone.
        RecordingPlayer.Shared.Stop();
        // On-device needs its model and no key; a provider needs its key.
        if (!TriesOnDevice && SpeechModel.SetupIssue(_settings) is { } issue)
        {
            Note(_settings.SpeechEngine == SpeechEngine.OnDevice
                     ? "not started — the on-device speech model isn't downloaded"
                     : "not started — speech-to-text provider not configured");
            Hud.Show(new HudPhase.Error(issue.Message), 3);
            OpenSettingsRequested?.Invoke(issue.Page);
            return;
        }
        if (!Permissions.MicrophoneGranted)
        {
            Note("not started — no microphone permission");
            Hud.Show(new HudPhase.Error(L("需要麦克风权限：设置 → 隐私和安全性 → 麦克风",
                                          "Microphone access needed: Settings → Privacy & security → Microphone")), 4);
            return;
        }

        // A dictation comes before an earlier one being sent again.
        StopRecovery("a dictation started");

        // WO-209: only while a website has settings, and only a known browser: which page it's on. Read beside the start, which
        // never waits for it; what comes in time is taken up once the recording runs (TakeSite, below).
        var site = WebSite.Asks(app, _settings.AppProfiles) ? SiteReader.Host() : null;

        // Whether an answer was on the card: a question asked now goes on its conversation (WO-88), and the card stays
        // while it's asked (WO-96, see below).
        var answerShown = AskCard.Current == AskCardController.Stage.Answered && !AskCard.IsHeld;
        // Whatever the user did to the previous dictation is final now.
        _editWatcher.Finish(quiet: true, "next dictation");

        // Without its folder too (a full disk, Controlled folder access): what it holds is tried again, and the text still comes.
        var record = _history.Create(needsFolder: false);
        record.Status = DictationStatus.Recording;
        record.ProfileId = dictation.ProfileId;
        record.ProfileName = dictation.ProfileName;
        record.Recommendation = dictation.Recommendation?.Id();
        record.ChunkLanguage = dictation.Language;
        _history.Update(record);

        WavFileWriter writer;
        try
        {
            writer = new WavFileWriter(record.AudioPath, appendsLater: true);
        }
        catch (Exception error)
        {
            // The text comes from the audio in memory: the dictation goes on, and has no recording in History.
            writer = new WavFileWriter(record.AudioPath, error);
        }

        TranscriptionPipeline? pipeline = null;
        pipeline = MakePipeline(new Dictionary<int, string>(), dictation.Language, onSpeculation: raw => _dispatcher.TryRun("session", () =>
        {
            if (_pipeline == pipeline) SpeculationChanged(raw);
        }));
        pipeline.OnSettled = settled => _dispatcher.TryRun("session", () =>
        {
            if (_pipeline == pipeline) SettledChanged(settled);
        });
        // Safe to drop: a run that ended with Esc counted them first (see Cancel).
        _discardedPolishes.Clear();
        // WO-155: this dictation's own count of the mode's requests started ahead of time.
        _modeRequestsAhead = 0;
        _modeRequestsAheadCapped = false;
        _modePicked = false;
        _stopPressed = null;
        _siteDictation = null;
        // WO-152: set again below when this recording's mode takes a context.
        DropModeContext();
        var counter = new SampleCounter();
        // A warm recorder on another input (the choice changed) is reopened on the right one.
        if (_recorder.IsRecording && _openDeviceId != ChosenDeviceId) _recorder.Stop();
        Hud.Model.Preview = "";
        if (_settings.LivePreview) StartPreview(dictation.Language);
        // "End hands-free after a pause" (WO-115): Off, the default, watches nothing.
        var pause = _settings.HandsFreePause;
        var silence = pause > 0 ? new SilenceWatch(pause) : null;
        // Starts with the pre-roll when the microphone was already running.
        var preRoll = _sink.Begin(samples =>
        {
            writer.Append(samples);
            pipeline.Append(samples);
            counter.Add(samples.Length);
            if (silence == null) return;
            var before = silence.CurrentStatus;
            var status = silence.Append(samples);
            if (status != before) _dispatcher.TryRun("session", () => SilenceChanged(status, silence));
        });
        _preRollSeconds = AudioFormat.Seconds(preRoll);
        _interruption = null;
        try
        {
            if (!_recorder.IsRecording)
            {
                _recorder.DeviceId = ChosenDeviceId;
                _recorder.StandInIds = _settings.RecentMicrophones;
                _recorder.Start();
                _openDeviceId = ChosenDeviceId;
            }
        }
        catch (Exception error)
        {
            _sink.End();
            _preview?.Stop();
            _preview = null;
            writer.Close();
            _history.Delete(record);
            Hud.Show(new HudPhase.Error(L("无法开始录音：", "Can't start recording: ") + error.Message), 4);
            return;
        }

        _captureClock.Restart();
        _recorder.BeginWatch();

        _record = record;
        _writer = writer;
        _pipeline = pipeline;
        _counter = counter;
        _silenceWatch = silence;
        _dictationSettings = dictation;
        AppLog.Info("session", $"start {record.Id}, " + (DictationEngine == SpeechEngine.OnDevice ? "on this PC" : $"{_settings.SttProvider.RawValue()} {_settings.SttModel}"));
        if (dictation.ProfileName is { } profileName) Note($"app profile: {profileName}");
        if (dictation.Recommendation is { } recommendation) Note($"recommended settings: {recommendation.Id()}");
        _session.Began(pressedAt);
        var asks = Mode == RecordingMode.Ask;
        // A custom mode's (WO-124): the mode its key is bound to now. Its instruction is read again once the key is let go
        // of, and is never written to the log or History; only its name is.
        var keyMode = Mode == RecordingMode.Custom && _session.CustomSlot is { } customSlot ? _settings.CustomModeIn(customSlot) : null;
        // WO-135: the dictation key (held or tapped) in an app whose profile has a mode runs that mode, while it's there and
        // on, and the clean-up can run; otherwise the clean-up, as before. Taken now, with the rest of the profile.
        var profileMode = Mode == RecordingMode.Dictation ? AppProfileMode(dictation) : null;
        var custom = keyMode ?? profileMode;
        // A question asked while an answer was on the card goes on that conversation (WO-88). The card stays, its answer
        // dimmed under "Listening…", until the follow-up's own answer comes, and comes back as it was if none does
        // (WO-96). Anything else closes it, its Insert would race the new dictation, and starts afresh.
        if (asks && answerShown && _askConversation is { } conversation)
        {
            _askFollowsUp = conversation;
            AskCard.HoldForFollowUp(conversation.NextQuestionNumber, conversation.FirstQuestion);
        }
        else
        {
            _askFollowsUp = null;
            AskCard.Close();
            _askConversation = AskConversation.After(asks ? AskConversation.Outcome.CardClosed : AskConversation.Outcome.OtherDictation,
                                                     _askConversation);
        }
        if (asks)
        {
            // Kept in History as a question, with its answer (see AskCommand.RecordMode), and the conversation it goes on.
            record.Mode = AskCommand.RecordMode;
            record.AskThread = _askFollowsUp?.FirstId;
            _history.Update(record);
        }
        if (custom != null)
        {
            record.Mode = CustomModes.RecordMode;
            record.CustomModeName = custom.Name;
            record.CustomModeId = custom.Id;
            _history.Update(record);
            Note($"mode “{custom.Name}” (custom{(profileMode != null ? ", from app profile" : "")})");
            if (profileMode != null) _session.Switched(RecordingMode.Dictation, profileMode.Id);
            // WO-152: the context the mode takes, only when it's turned on for this mode. The selection is read now, while
            // the window it's in is in front; the clipboard too, once (WO-157), and every pause and release use that value.
            var modeKey = keyMode != null && _session.CustomSlot is { } keySlot && ShortcutActions.CustomMode(keySlot) is { } keyAction
                ? _settings.Shortcut(keyAction)
                : null;
            ReadModeContext(custom, modeKey ?? _settings.Hotkey);
        }
        LastError = null;
        Hud.Model.ResetLevels();
        Hud.Model.Badge = asks ? L("? 提问", "? Ask") : custom != null ? CustomModes.Badge(custom.Name) : null;
        Hud.Show(new HudPhase.Recording());
        Hud.Model.WatchSound(RecordingMicrophoneName);
        PlaySound(Sounds.Kind.Start);
        // The selection the question may be about, read while the app it's in is in front (see ReadAskSelection).
        if (asks) ReadAskSelection();
        // Read now, while the field holds only what the speaker typed: the dictation goes in at the end. A question's
        // request never carries it.
        // Nor a custom mode's: its request is the transcript and the speaker's instruction only.
        else if (custom == null && dictation.PolishEnabled && _settings.UseCursorContext) StartCursorContextRead();
        // After the start sound, which lowering or muting would cut off.
        _outputMute.Start(_settings.OtherAudio, TimeSpan.FromMilliseconds(_settings.PlaySounds ? 300 : 0));

        _maxDurationTimer = _dispatcher.CreateTimer();
        _maxDurationTimer.Interval = TimeSpan.FromSeconds(RecordingLimit.Seconds(_settings.MaxRecordingMinutes));
        _maxDurationTimer.IsRepeating = false;
        _maxDurationTimer.Tick += (_, _) => GuardedDispatch.Run("session.max-duration", () => CarryOut(_session.FinishRequested()));
        _maxDurationTimer.Start();
        if (RecordingLimit.WarnsAt(_settings.MaxRecordingMinutes) is { } warnsAt) WarnOfTheEnd(warnsAt);

        // A long dictation keeps the clean-up's connection (idle while speech-to-text works) from timing out.
        _warmTimer = _dispatcher.CreateTimer();
        _warmTimer.Interval = TimeSpan.FromSeconds(25);
        _warmTimer.IsRepeating = true;
        _warmTimer.Tick += (_, _) => WarmConnections((_dictationSettings ?? dictation).PolishEnabled);
        _warmTimer.Start();
        if (site is not null) _ = TakeSite(site, app);
    }

    /// <summary>"1 minute left" on the capsule in <paramref name="seconds"/>, for a moment.</summary>
    private void WarnOfTheEnd(double seconds)
    {
        var timer = _dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(seconds);
        timer.IsRepeating = false;
        timer.Tick += (_, _) => GuardedDispatch.Run("session.ends-soon", () =>
        {
            // The second time it's over.
            if (_endsSoonTimer != timer) return;
            var shows = !Hud.Model.EndsSoon;
            Hud.Model.ShowEndsSoon(shows);
            if (!shows) return;
            timer.Interval = TimeSpan.FromSeconds(RecordingLimit.ShownFor);
            timer.Start();
        });
        _endsSoonTimer = timer;
        timer.Start();
    }

    /// <summary>
    /// The words above the capsule as they're recognised, in <paramref name="language"/>; in place of the ones in another
    /// language, once a website's settings say so (WO-209). Only where they're on: a preview already running, or the start.
    /// </summary>
    private void StartPreview(string language)
    {
        if (!_settings.LivePreview) return;
        _preview?.Stop();
        Hud.Model.Preview = "";
        var hudModel = Hud.Model;
        var card = AskCard;
        LivePreview? preview = null;
        preview = new LivePreview(text =>
        {
            var line = LivePreviewText.Tail(text);
            _dispatcher.TryRun("session", () =>
            {
                if (_preview == null || _preview != preview) return;
                hudModel.Preview = line;
                // A follow-up's words, also where its question will go on the card it keeps (WO-96).
                card.Hear(line);
            });
        });
        _preview = preview;
        preview.Start(language);
    }

    /// <summary>
    /// Starts reading the text around the cursor in the window in front, off the UI thread. What comes back is taken only
    /// while the read is still this dictation's: not stopped by its end, by the session locking, or by the clean-up taking
    /// what was in by then. Nothing waits for it.
    /// </summary>
    private void StartCursorContextRead()
    {
        if (CursorContextReader.Begin() is not { } read) return;
        _cursorRead = read;
        var generation = _session.Generation;
        _ = Take();

        async Task Take()
        {
            var context = await CursorContextReader.Read(read).ConfigureAwait(false);
            _dispatcher.TryRun("session", () =>
            {
                if (_cursorRead != read || _session.Generation != generation || _session.IsLocked || read.IsCancelled) return;
                _cursorRead = null;
                _cursorContext = context;
                // Its length only: the text stays out of the log.
                Note(context is null ? "no text around the cursor" : $"text around the cursor: {context.Length} characters");
            });
        }
    }

    /// <summary>Stops the read of the text around the cursor: whatever it finds is dropped.</summary>
    private void StopCursorContextRead()
    {
        _cursorRead?.Cancel();
        _cursorRead = null;
    }

    /// <summary>
    /// Opens the connections this dictation's requests will use (speech-to-text and clean-up, main and backup routes)
    /// ahead of them, so the first request after the key is released doesn't wait for DNS, TCP and TLS. Each host once.
    /// </summary>
    /// <param name="polishes">Whether this dictation is cleaned up (its app profile can say otherwise than the global setting).</param>
    private void WarmConnections(bool polishes)
    {
        var onDevice = DictationEngine == SpeechEngine.OnDevice;
        // On-device has no connection to open, but a model to load (about a second, the first time); so does the model
        // standing in for the provider while the network is down.
        if (onDevice || (_settings.OnDeviceWhenOffline && NetworkStatus.IsDown && SpeechModel.Shared.IsReady)) SpeechModel.Shared.Transcriber.Warm();
        var endpoints = onDevice ? new List<ProviderEndpoint?>() : new List<ProviderEndpoint?> { _settings.SttEndpoint, _settings.SttBackupEndpoint };
        if (polishes || _settings.TranslationTarget != null || _settings.CommandModeEnabled)
        {
            endpoints.Add(_settings.PolishEndpoint);
            endpoints.Add(_settings.PolishBackupEndpoint);
        }
        _preconnector.Warm(endpoints.Select(endpoint => endpoint is null ? null : new ApiClient(endpoint)));
    }

    /// <summary>The PC woke: the connections opened before may be gone, so the next dictation warms them again.</summary>
    public void ForgetConnections() => _preconnector.Forget();

    /// <summary>How long each speech-to-text route takes, kept while the app runs, so the backup is asked when a chunk is late.</summary>
    private readonly Dictionary<string, TranscriptionLatency> _latencies = new();

    /// <summary>
    /// A pipeline for the speech engine chosen: the model on this PC, or the speech-to-text provider (with its backup).
    /// Only once <see cref="SpeechModel.SetupIssue"/> found nothing missing.
    /// </summary>
    /// <param name="language">The dictation's spoken-language hint, "" to auto-detect; null for the global setting (a file's).</param>
    /// <param name="forFile">
    /// For a file being transcribed (see <see cref="FileTranscriber"/>), which sends fewer requests at once on a client of
    /// its own, has no speculative tail, and keeps its own idea of how long requests take (its chunks are mostly long).
    /// </param>
    /// <param name="speculate">
    /// Whether a pause starts transcribing the audio so far ahead of time (a speculative tail). Off for a retry: its whole
    /// recording is fed at once, block after block, and its end follows straight away, so a tail started at a block that
    /// happens to end in a pause would only be cancelled by the next block.
    /// </param>
    internal TranscriptionPipeline MakePipeline(IReadOnlyDictionary<int, string> preset, string? language = null,
                                                Action<string?>? onSpeculation = null, bool forFile = false, bool speculate = true)
    {
        var spoken = language ?? _settings.SttLanguage;
        var hint = spoken.Length == 0 ? null : spoken;
        if ((forFile ? _settings.SpeechEngine : DictationEngine) == SpeechEngine.OnDevice)
        {
            // No backup, hedging or latency model: nothing on the network to be late. The transcriber runs one chunk at a
            // time on the thread pool, a dictation's and a file's alike.
            return new TranscriptionPipeline(SpeechModel.Shared.Transcriber, OnDeviceTranscriber.Options(hint), preset: preset,
                                             speculate: !forFile && speculate, onSpeculation: onSpeculation,
                                             maxConcurrentRequests: forFile ? FileTranscription.MaxConcurrentRequests : 3);
        }
        var endpoint = _settings.SttEndpoint ?? throw ApiException.MissingApiKey(_settings.SttProvider.DisplayName());
        var backup = _settings.SttBackupEndpoint is { } backupEndpoint
            ? new TranscriptionRoute(Client(backupEndpoint, forFile), new TranscriptionOptions(_settings.SttBackupModel.Trim(), hint, _settings.DictationVocabulary))
            : null;
        var key = ModelPrice.Key(_settings.SttProvider, _settings.SttModel);
        var latency = forFile ? new TranscriptionLatency() : _latencies.GetValueOrDefault(key) ?? new TranscriptionLatency();
        if (!forFile) _latencies[key] = latency;
        // A dictation's chunks go to the model on this PC while the network is down (see OfflineFallback); a file's don't.
        var offline = forFile ? null : OfflineRouteFor(spoken);
        return new TranscriptionPipeline(Client(endpoint, forFile), new TranscriptionOptions(_settings.SttModel, hint, _settings.DictationVocabulary),
                                         policy: forFile ? FileTranscription.RetryPolicy : null, preset: preset,
                                         backup: backup, latency: latency, speculate: !forFile && speculate, onSpeculation: onSpeculation,
                                         maxConcurrentRequests: forFile ? FileTranscription.MaxConcurrentRequests : 3,
                                         offline: offline);
    }

    /// <summary>
    /// The model on this PC as the provider's stand-in for a dictation in <paramref name="language"/>, "" to auto-detect;
    /// null while that's switched off, or where the model has the dictation anyway.
    /// </summary>
    private OfflineFallbackRoute? OfflineRouteFor(string language) =>
        _settings.OnDeviceWhenOffline && DictationEngine != SpeechEngine.OnDevice && _settings.SttEndpoint is { } endpoint
            ? SpeechModel.OfflineRoute(language.Length == 0 ? null : language, endpoint)
            : null;

    /// <summary>
    /// Notes which of the record's chunks were recognised on this PC in the provider's place (see
    /// <see cref="OfflineFallback"/>): those this run reused (Retry kept them) and this run's own.
    /// </summary>
    private void NoteOfflineChunks(DictationRecord record, TranscriptionPipeline pipeline)
    {
        var fresh = pipeline.OfflineChunks();
        if (fresh.Count > 0) Note($"network unavailable: {fresh.Count} segment(s) recognised on this PC");
        var chunks = (record.OnDeviceChunks ?? new List<int>()).Concat(fresh).Where(record.ChunkTexts.ContainsKey).Distinct().Order().ToList();
        record.OnDeviceChunks = chunks.Count == 0 ? null : chunks;
    }

    /// <param name="audioEnded">
    /// Called as soon as the last of the audio is in, before anything that takes a moment (WO-208): the release's, which
    /// sends the last chunk then. True when the recording goes on to be processed, so that nobody deletes its file right
    /// away: it's closed without waiting for the disk.
    /// </param>
    private void StopCapture(Func<bool>? audioEnded = null)
    {
        _maxDurationTimer?.Stop();
        _maxDurationTimer = null;
        _endsSoonTimer?.Stop();
        _endsSoonTimer = null;
        Hud.Model.ShowEndsSoon(false);
        _silenceWatch = null;
        Hud.Model.ShowFinishing(null);
        _warmTimer?.Stop();
        _warmTimer = null;
        // Stopping delivers what the recorder still holds (WASAPI's last buffer is read once more, unlike on macOS), so a
        // cold recorder is asked for that first. Closing the device, which can take a moment with a Bluetooth one, waits
        // until the last chunk is out. After End nothing reaches the writer; a warm recorder goes back to filling the
        // pre-roll.
        var warm = _settings.KeepMicrophoneWarm;
        if (!warm) _recorder.DeliverRest();
        _sink.End(keepsPreRoll: warm);
        var recorded = _captureClock.Elapsed.TotalSeconds;
        var goesOn = audioEnded?.Invoke() == true;
        AppLog.Info("audio", "captured " + CaptureWatch.Summary(
            Math.Max(0, _counter.Samples - AudioFormat.SampleCount(_preRollSeconds)), recorded));
        if (_recorder.EndWatch() && _interruption == null && _record is { } watched)
        {
            _interruption = (watched.Id, L("麦克风漏掉了一部分声音，文字可能不完整",
                                           "The microphone dropped some of the audio — the text may be incomplete"));
        }
        if (!warm)
        {
            _recorder.Stop();
            _openDeviceId = null;
        }
        // Before the stop sound, which would be lowered or muted too.
        _outputMute.Restore();
        _preview?.Stop();
        _preview = null;
        Hud.Model.Preview = "";
        if (goesOn) _ = _writer?.CloseLater();
        else _writer?.Close();
        // The dictation went on from the audio in memory; only a retry from History would miss what didn't reach the file.
        if (_writer is { Failure: { } failure } cut)
        {
            Note("recording file incomplete: " + failure.Message);
            if (cut.IsEmptyHanded)
            {
                try { File.Delete(cut.Path); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            TellCantSave();
        }
        _writer = null;
        SilenceWarmMicrophoneIfLocked();
    }

    /// <summary>
    /// While locked, a warm microphone goes off as soon as no dictation is capturing, also mid-processing: kept warm, it
    /// would go on filling the pre-roll behind the lock screen until the text was in.
    /// </summary>
    private void SilenceWarmMicrophoneIfLocked()
    {
        if (!_session.IsLocked || IsCapturing || !_recorder.IsRecording) return;
        _recorder.Stop();
        _openDeviceId = null;
        _sink.End();
    }

    /// <summary>
    /// How long a warm microphone goes on delivering after the key is released. The capture thread hands its audio over
    /// in blocks: the one with the last syllable would otherwise land in the pre-roll and be thrown away. (A cold
    /// recorder delivers everything it has as it stops.) Counted from the release: what the UI thread does meanwhile (the
    /// record saved, the capsule drawn) is part of it, not on top of it (WO-208).
    /// </summary>
    private static readonly TimeSpan ReleaseTail = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// When the dictation key was pressed to stop a hands-free recording that ends only as it's let go of (WO-221, see
    /// <see cref="SessionEffect.StopPressed"/>); null while none is, or once a digit came with it.
    /// </summary>
    private long? _stopPressed;

    private void FinishRecording()
    {
        var record = _record;
        try
        {
            EndRecording();
        }
        catch (Exception error) when (record != null)
        {
            // Nothing would end the session otherwise, and Esc would delete what was said.
            FailRun(record, error, _session.Generation, CancellationToken.None);
        }
    }

    private void EndRecording()
    {
        var released = Stopwatch.GetTimestamp();
        if (State != SessionPhase.Recording || _record is not { } record || _pipeline is not { } pipeline
            || _dictationSettings is not { } dictation) return;
        // WO-208: what the user waits for goes out first, the moment the audio is complete; the recording's file, the
        // record and the capsule follow. Not for an accidental tap, which sends nothing (below).
        bool SendLastChunk()
        {
            if (DictationSession.IsAccidental(_counter.Seconds - _preRollSeconds)) return false;
            pipeline.EndRecording();
            return true;
        }
        // A cold recorder hands over everything it still holds as it stops, so it stops before the length is judged;
        // a warm one goes on for a moment instead (below), which a recording this short doesn't need.
        var warm = _settings.KeepMicrophoneWarm && _recorder.IsRecording;
        if (!warm) StopCapture(SendLastChunk);
        record.Duration = _counter.Seconds;
        if (DictationSession.IsAccidental(record.Duration - _preRollSeconds))
        {
            if (warm) StopCapture();
            PlaySound(Sounds.Kind.Stop);
            Note($"discarded — only {record.Duration:0.00}s of audio");
            AppLog.Info("session", FormattableString.Invariant($"discard {record.Id}, {record.Duration:0.00}s"));
            // Accidental tap.
            pipeline.Cancel();
            _history.Delete(record);
            Reset();
            if (TakeInterruption(record.Id) is { } cut) Hud.Show(new HudPhase.Error(cut), 3);
            else Hud.Show(new HudPhase.Hidden());
            return;
        }

        record.Status = DictationStatus.Processing;
        _history.Update(record);
        _record = record;
        _session.Processing();
        AppLog.Info("session", FormattableString.Invariant($"stop {record.Id} after {record.Duration:0.0}s"));
        // Where the text should go: if another window is in front by the time it's ready, it goes to the clipboard.
        _pasteTarget = Win32.GetForegroundWindow();
        // Released in an app with other settings than the one the recording was started in (see Suits): the text was
        // spoken for that one, so it goes to the clipboard, with no Enter.
        if (!Suits(dictation))
        {
            Note("released in an app with other settings than the one the recording started in → clipboard");
            _session.DeliverToClipboard(ScratchpadCapture.Outcome.MovedAway);
        }
        Hud.ShowWorking(dictation.PolishEnabled || record.Translation != null || record.IsRequest || record.IsCustom);

        // No waiting when the speaker paused before letting go and that pause is already being transcribed as the last
        // chunk: the moment's (quiet) audio changes nothing then, and the text may be ready at once.
        var waitsForTail = warm && !pipeline.EndsInCoveredPause;
        var stopPressed = _stopPressed;
        var processing = new CancellationTokenSource();
        _processing = processing;
        var generation = _session.Generation;
        _ = Run();

        async Task Run()
        {
            try
            {
                try
                {
                    if (waitsForTail && stopPressed is { } pressed)
                    {
                        // The key's press was the end of it (WO-221), so that moment counts from there; while something is
                        // still being said (or the key still clicks), on to its end, but no longer than from the release.
                        await Task.Delay(TailLeft(pressed), processing.Token);
                        while (!pipeline.EndsInCoveredPause && !pipeline.EndsQuietAfterStopPress && TailLeft(released) > TimeSpan.Zero)
                        {
                            await Task.Delay(TimeSpan.FromMilliseconds(10), processing.Token);
                        }
                    }
                    else if (waitsForTail)
                    {
                        await Task.Delay(TailLeft(released), processing.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Cancelled meanwhile: Cancel stopped the capture itself.
                    return;
                }
                // Then the stop sound, which the microphone would have picked up (and muting would have cut off).
                if (warm) StopCapture(SendLastChunk);
                PlaySound(Sounds.Kind.Stop);
                record.Duration = _counter.Seconds;
                await Process(record, pipeline, generation, dictation, processing.Token);
                FailIfUnfinished(record, generation, processing.Token);
            }
            catch (Exception error)
            {
                FailRun(record, error, generation, processing.Token);
            }
            // Not said with the text: after whatever the capsule says instead (an answer, a failure, another notice).
            if (TakeInterruption(record.Id) is { } cutShort) Hud.ShowWhenFree(new HudPhase.Error(cutShort), 3);
        }

        static TimeSpan TailLeft(long since)
        {
            var left = ReleaseTail - Stopwatch.GetElapsedTime(since);
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>Why the recording isn't all that was said, once; null when it is.</summary>
    private string? TakeInterruption(string recordId)
    {
        if (_interruption is not { } interruption || interruption.RecordId != recordId) return null;
        _interruption = null;
        return interruption.Message;
    }

    /// <summary>
    /// Every way through <see cref="Process"/> ends the run (the text delivered, an error shown) or finds it cancelled. One
    /// still current once it's back ended with no result (a "cancelled" error that wasn't Esc, say, such as a timeout), and
    /// would otherwise hold the session in Processing, every hotkey press ignored, until the app restarted.
    /// </summary>
    private void FailIfUnfinished(DictationRecord? record, int generation, CancellationToken token)
    {
        if (!IsCurrent(generation, token)) return;
        FailRun(record, new InvalidOperationException(L("转写失败，可在托盘菜单重试", "Failed — retry from the tray menu")), generation, token);
    }

    /// <summary>
    /// The last resort for a run (<see cref="FinishRecording"/>'s or <see cref="Retry"/>'s) that threw what nothing else
    /// caught: what it was billed is counted, its record marked failed (its recording stays, to retry), the capsule says
    /// so, and the session is back to idle. A run that is no longer current is left alone: Esc (a cancel is not a
    /// failure), the session locking or the run's own end has dealt with it, and a newer dictation may be under way.
    /// </summary>
    private void FailRun(DictationRecord? record, Exception error, int generation, CancellationToken token)
    {
        AppLog.Debug("session", "run failed: " + error);
        // Esc cancels the run's token, so a cancel stops here. A "cancelled" error while the run is still current wasn't
        // Esc (a timeout, say): it fails the run like any other error, rather than leaving the session in Processing.
        if (!IsCurrent(generation, token)) return;
        AppLog.Info("session", $"{record?.Id ?? "-"} failed: {AppLog.Kind(error)}");
        if (IsCapturing)
        {
            try { StopCapture(); }
            catch (Exception stopError)
            {
                Note("couldn't stop capturing: " + stopError.Message);
                _writer = null;
            }
        }
        if (record != null && _pipeline is { } pipeline)
        {
            try { Account(record, pipeline, null, TakeBilledPolishes(), _contextSent); }
            catch (Exception accountError) { Note("couldn't count the failed run's cost: " + accountError.Message); }
        }
        if (record != null)
        {
            try
            {
                if (_history.Records.Any(r => r.Id == record.Id))
                {
                    if (_retriedFrom is { IsKeptThroughRetry: true } before && before.Id == record.Id)
                    {
                        FinishRetryPutBack(record, before, error.Message);
                        return;
                    }
                    record.Status = DictationStatus.Failed;
                    record.Error = error.Message;
                    record.Failure = null;
                    _history.Update(record);
                }
            }
            catch (Exception saveError) { Note("couldn't save the failed run: " + saveError.Message); }
        }
        LastError = error.Message;
        Finish(new HudPhase.Error(L("转写失败，可在托盘菜单重试", "Failed — retry from the tray menu")), 4);
    }

    /// <summary>A retry failed on an entry that has its text: that stays (see <see cref="RedoVersions.KeptThroughRetry"/>), and the capsule says so.</summary>
    private void FinishRetryPutBack(DictationRecord record, DictationRecord before, string error)
    {
        Note("retry failed: the entry keeps its text");
        _history.Update(record.PutBack(before));
        LastError = error;
        Finish(new HudPhase.Error(L("重新转写失败，记录没有改动", "Couldn't re-transcribe — the entry is unchanged")), 4);
    }

    // MARK: - Processing

    /// <param name="before">A retry's: the entry it runs on, as it was before.</param>
    /// <param name="quietly">Nobody is waiting for it (see <see cref="Recover"/>): only History is told.</param>
    private async Task Process(DictationRecord record, TranscriptionPipeline pipeline, int generation, DictationSettings dictation,
                               CancellationToken token, DictationRecord? before = null, bool quietly = false)
    {
        var sent = _contextSent;
        var started = Stopwatch.StartNew();
        // Moves the bar as the speech-to-text chunks still out come back.
        var progress = Hud.Model.Progress;
        var watch = new CancellationTokenSource();
        if (!quietly) _ = WatchTranscription();
        try
        {
            var raw = await pipeline.Finish();
            watch.Cancel();
            // Cancelled (and maybe a new dictation started) while the text came back: Cancel has dealt with this one.
            if (!IsCurrent(generation, token)) return;
            if (!quietly) progress.Reach(new ProcessingProgress.Milestone.Transcribed());
            record.Timing = new DictationTiming { Transcription = started.Elapsed.TotalSeconds };
            if (before != null) record.Timing.Rerun = quietly ? Reliability.RerunByItself : Reliability.RerunByUser;
            if (pipeline.BackupChunkCount() is var backupChunks and > 0) record.Timing.TranscriptionBackupChunks = backupChunks;
            record.Timing.SpeculativeTail = pipeline.TailWasSpeculative;
            record.Timing.LastChunkRoute = pipeline.LastChunkUsedBackup is { } backup ? backup ? "backup" : "primary" : null;
            if (pipeline.TailWasSpeculative) Note($"last segment transcribed ahead of time: text {started.Elapsed.TotalSeconds:0.00}s after release");
            record.ChunkTexts = pipeline.CompletedTranscripts();
            NoteOfflineChunks(record, pipeline);
            // With "new line" and "new paragraph" said on their own as line breaks: what goes in when it isn't cleaned up.
            var layout = LaidOutTranscript(raw);
            record.RawText = layout.Text;
            // A new transcript supersedes a clean-up from an earlier run (a retry): History mustn't show that one if this
            // run inserts the raw text (clean-up off or failed). A retry that fails before this keeps the old result.
            record.PolishedText = null;
            // And so does what its snippets put in: expanded again from this run's text, with the snippets as they are now.
            record.InsertedText = null;
            record.Error = null;
            record.Failure = null;
            if (raw.Trim().Length == 0)
            {
                record.Status = DictationStatus.Done;
                Account(record, pipeline, null, TakeDiscardedPolishes(), sent);
                // A retry that hears nothing (another model, another language) doesn't take the text the entry has.
                Save(before is { IsKeptThroughRetry: true } ? record.PutBack(before) : record, quietly);
                if (quietly) return;
                Finish(new HudPhase.Error(L("没有识别到语音", "No speech detected")), 2);
                return;
            }
            if (before != null)
            {
                // The text a retry replaces is kept as its newest earlier version, as a redo keeps it, and as a file's is.
                record.VersionLabel = null;
                if (before.IsKeptThroughRetry) record.Keep(before.CurrentVersion(before.CurrentLabel(dictation.EffectiveStrength)));
            }
            if (record.IsCommand) await EditSelection(record, pipeline, generation, dictation, token);
            else if (record.IsAsk) await AnswerQuestion(record, pipeline, generation, dictation, token);
            else await PolishAndDeliver(record, layout, pipeline, generation, dictation, token, sent, before, quietly);
        }
        catch (PipelineFailure failure)
        {
            if (!IsCurrent(generation, token)) return;
            AppLog.Info("session", $"{record.Id} transcription failed: {failure.FailedChunks.Count} segment(s), {Diagnostics.ErrorKind(failure.Underlying) ?? "error"}");
            record.ChunkTexts = pipeline.CompletedTranscripts();
            NoteOfflineChunks(record, pipeline);
            record.RawText = failure.PartialText;
            record.Status = DictationStatus.Failed;
            record.Error = failure.Message;
            record.Failure = record.IsRequest ? null : AutoRetry.MarkFor(failure.Errors, record.Failure, DateTimeOffset.Now);
            Account(record, pipeline, null, TakeDiscardedPolishes(), sent);
            if (before is { IsKeptThroughRetry: true })
            {
                FinishRetryPutBack(record, before, failure.Message);
                return;
            }
            Save(record, quietly);
            if (quietly) return;
            LastError = failure.Message;
            // An edit can't be retried: its selection isn't kept. A language the on-device model doesn't know is said as
            // such: retrying in it would fail again (the dictation is kept, to retry once the language is changed).
            Finish(new HudPhase.Error(record.IsAsk
                                          ? L("转写失败，问题没有发出", "Transcription failed — the question wasn't sent")
                                          : record.IsCommand
                                          ? L("转写失败，选中的文字没有改动", "Transcription failed — your text is unchanged")
                                          : failure.Underlying == ApiException.UnsupportedLanguage().Message
                                              ? failure.Underlying
                                              : L("转写失败，可在托盘菜单重试", "Failed — retry from the tray menu")), 4);
        }
        catch (Exception error)
        {
            if (ApiException.From(error).IsCancelled || !IsCurrent(generation, token)) return;
            record.Status = DictationStatus.Failed;
            AppLog.Info("session", $"{record.Id} failed: {AppLog.Kind(error)}");
            record.Error = error.Message;
            record.Failure = null;
            Account(record, pipeline, null, TakeDiscardedPolishes(), sent);
            if (before is { IsKeptThroughRetry: true })
            {
                FinishRetryPutBack(record, before, error.Message);
                return;
            }
            Save(record, quietly);
            if (quietly) return;
            LastError = error.Message;
            Finish(new HudPhase.Error(error.Message), 5);
        }
        finally
        {
            watch.Cancel();
        }

        async Task WatchTranscription()
        {
            while (!watch.IsCancellationRequested)
            {
                if (pipeline.TranscriptionProgress() is { } counts) progress.Reach(new ProcessingProgress.Milestone.Transcribing(counts.Done, counts.Total));
                try { await Task.Delay(50, watch.Token); } catch (OperationCanceledException) { return; }
            }
        }
    }

    /// <param name="layout">
    /// The record's transcript laid out (see <see cref="SpokenLayout.Layout"/>). A line break said at the very start or end
    /// stays out of the clean-up, whose answer is trimmed, and goes back on around its text.
    /// </param>
    private async Task PolishAndDeliver(DictationRecord record, SpokenLayout.LaidOut layout, TranscriptionPipeline pipeline, int generation,
                                        DictationSettings dictation, CancellationToken token, ContextSent sent,
                                        DictationRecord? before = null, bool quietly = false)
    {
        var begun = Stopwatch.StartNew();
        var body = layout.Body;
        var text = body;
        string? notice = null;
        SegmentedPolishResult? polished = null;
        // A translation that couldn't be used, set aside for the clean-up: billed all the same.
        SegmentedPolishResult? setAside = null;
        // The translation's (and clean-up's) answers as they come in, counted even if Esc then stops the clean-up.
        var ledger = new PolishLedger();
        _polishLedger = ledger;
        // The text going in is a translation: the user's edits to it say nothing about what speech recognition misheard.
        var translated = false;
        var translation = record.Translation;

        // A custom mode's (WO-124): one request with the mode's instruction. When it fails, or the mode is gone (a retry),
        // the ordinary clean-up below goes in instead, as a translation falls back.
        var custom = record.IsCustom ? _settings.CustomModeById(record.CustomModeId) : null;
        var customName = record.CustomModeName ?? custom?.Name ?? "";
        var customFailed = record.IsCustom && custom == null;
        record.ModeFault = null;
        record.ModeMissing = null;
        if (custom != null && !string.IsNullOrWhiteSpace(body))
        {
            StopCursorContextRead();
            // WO-152: the context the mode takes, of this recording only (a retry sends none). Never logged.
            var modeContextText = _modeContextRecord == record.Id ? await ReleasedModeContext(custom) : "";
            // WO-144: the mode's request started while the speaker paused, when it's for this very transcript, mode and
            // instruction (see ModeSpeculation.Reuses); otherwise it's dropped, and billed if it's in.
            // WO-161: the mode's own model, when it has one. Its ID isn't secret.
            // It applies only while its provider is the clean-up's (WO-166).
            var ownModel = CustomModes.Model(custom, _settings.PolishProvider);
            if (ownModel != null) Note($"mode model: {ownModel}");
            else if (custom.Model != null) Note("mode model: another provider's → the clean-up's");
            var released = new ModeSpeculation(layout.Text, custom.Id, custom.Instruction, translation?.Id, modeContextText, ownModel ?? "",
                                               _settings.AboutMe, custom.Examples);
            SpeculativeMode? takenOver = null;
            if (_speculativeMode is { } speculativeMode)
            {
                var same = speculativeMode.Layout == layout;
                if (same && ModeSpeculation.Adopts(speculativeMode.Key, released, ModeSpeculation.StateOf(speculativeMode.Task)))
                {
                    _speculativeMode = null;
                    takenOver = speculativeMode;
                }
                else if (same && ModeSpeculation.Reuses(speculativeMode.Key, released))
                {
                    // WO-148: one that already failed with an error gets the mode's own attempt now (nothing to bill). The
                    // clean-up its failure started stays for the fallback below.
                    Note("mode request started ahead of time failed earlier → sent again");
                    DropSpeculativeMode();
                }
                else
                {
                    Note("mode request started ahead of time dropped (the transcript, mode or instruction changed)");
                    DropSpeculativeMode();
                }
            }
            // A clean-up started when that request failed (see ModeSpeculationFailed) stays for the fallback below, if it's
            // of this transcript.
            if (_speculativePolish is { } fallbackPolish && (fallbackPolish.Layout != layout || fallbackPolish.Translation != null)) DropSpeculativePolish();
            DropEarlyPolish();
            // Saved while the request runs, so the transcript survives a crash.
            SaveTranscript(record, quietly);
            CancellationTokenRegistration takenOverCancel = default;
            try
            {
                var modeAhead = 0.0;
                SegmentedPolishResult answer;
                if (takenOver != null)
                {
                    // What it streams from now on moves this dictation's bar.
                    takenOver.Partials.Target = OnPolishPartial(body);
                    modeAhead = takenOver.Started.Elapsed.TotalSeconds;
                    if (record.Timing is { } modeTiming) modeTiming.PolishHeadStart = Math.Max(0, modeAhead - (modeTiming.Transcription ?? 0));
                    takenOverCancel = token.Register(takenOver.Cancel.Cancel);
                    Note($"mode request started ahead of time ({modeAhead:0.00}s ago) taken over");
                    answer = await takenOver.Task;
                }
                else
                {
                    answer = await CustomAnswer(body, custom, dictation, quietly ? null : OnPolishPartial(body), token, modeContextText);
                }
                ledger.Add(answer);
                if (answer.Fallbacks.Count == 0)
                {
                    polished = answer;
                    NoteTiming(answer, modeAhead, record, "custom mode");
                    text = answer.Text;
                    record.PolishedText = layout.Around(answer.Text);
                    record.ModeFault = answer.Fault?.RawValue();
                    record.ModeMissing = answer.Missing;
                    if (record.ModeFault is { } fault) Note($"custom mode: likely fault ({fault})");
                    record.Status = DictationStatus.Done;
                    // The text going in is the mode's rewrite: edits to it say nothing about what was misheard.
                    translated = true;
                }
                else
                {
                    setAside = answer;
                    customFailed = true;
                    Note($"custom mode unusable ({answer.Fallbacks[0].Fallback?.ToString().ToLowerInvariant() ?? "failed"}) → clean-up");
                }
            }
            catch (Exception error)
            {
                if (ApiException.From(error).IsCancelled)
                {
                    // StopRecovery has counted it, and the entry may be someone else's by now.
                    if (quietly) return;
                    var billed = ledger.All;
                    if (billed.Count == 0) return;
                    Account(record, pipeline, null, billed, sent);
                    _history.Update(record.Stopped(before));
                    return;
                }
                AppLog.Info("session", $"{record.Id} custom mode failed: {AppLog.Kind(error)}");
                customFailed = true;
            }
            finally
            {
                takenOverCancel.Dispose();
                // Nothing cancels it from now on (WO-155).
                if (takenOver != null) DisposeWhenDone(takenOver.Task, takenOver.Cancel);
            }
        }
        // Stopped meanwhile: what follows would reach into the dictation that took its place.
        if (quietly && !IsCurrent(generation, token)) return;
        if (customFailed) record.Error = L($"未能运行“{customName}”", $"Couldn't run “{customName}”");

        // Nothing to clean up when all that was said was "new line". A custom mode's that went in has nothing left to do.
        if ((custom == null || customFailed) && (dictation.PolishEnabled || translation != null) && !string.IsNullOrWhiteSpace(body))
        {
            // When the speaker paused before letting go and said nothing more, the clean-up (or translation) of this very
            // transcript started while they were still holding the key: take it over (often it's already done).
            Task<SegmentedPolishResult> polishing;
            var ahead = 0.0;
            CancellationTokenRegistration adopted = default;
            // The request taken over, whose token source is disposed once it's done (WO-155).
            SpeculativePolish? adoptedPolish = null;
            // What came in by now is what goes: a read still out is dropped, so no later request differs from this one.
            StopCursorContextRead();
            var context = _cursorContext;
            // One that already failed (while recording) gets a fresh attempt instead, and so does one started before the
            // text around the cursor was in.
            if (_speculativePolish is { } speculative && speculative.Layout == layout && speculative.Translation == translation
                && speculative.Context == context
                && !speculative.Task.IsFaulted && !speculative.Task.IsCanceled)
            {
                _speculativePolish = null;
                adoptedPolish = speculative;
                polishing = speculative.Task;
                // What it streams from now on moves this dictation's bar.
                speculative.Partials.Target = OnPolishPartial(body);
                ahead = speculative.Started.Elapsed.TotalSeconds;
                if (record.Timing is { } timing) timing.PolishHeadStart = Math.Max(0, ahead - (timing.Transcription ?? 0));
                adopted = token.Register(speculative.Cancel.Cancel);
                Note($"clean-up started {ahead:0.00}s ago, while recording");
            }
            else
            {
                DropSpeculativePolish();
                polishing = Polish(body, dictation, translation, context, sent, quietly ? null : OnPolishPartial(body), token, dictatedLineBreaks: layout.DictatedBreaks,
                                   early: _earlyPolish);
            }
            // Saved while the clean-up runs, so the transcript survives a crash.
            SaveTranscript(record, quietly);
            try
            {
                if (translation != null)
                {
                    // The translation, or when it can't be used as it is, the clean-up (when that's on): one more request.
                    var onReceived = quietly ? null : OnPolishPartial(body);
                    Func<Task<SegmentedPolishResult>>? cleanUp = dictation.PolishEnabled
                        ? () => Polish(body, dictation, null, context, sent, onReceived, token, dictatedLineBreaks: layout.DictatedBreaks)
                        : null;
                    var outcome = await TranslatedPolish.Run(() => polishing, cleanUp, token, ledger);
                    if (outcome.Translated && outcome.Translation is { } translatedResult)
                    {
                        polished = translatedResult;
                        NoteTiming(translatedResult, ahead, record, $"translation → {translation.Id}");
                        text = translatedResult.Text;
                        record.PolishedText = layout.Around(translatedResult.Text);
                        record.Status = DictationStatus.Done;
                        translated = true;
                    }
                    else
                    {
                        setAside = outcome.Translation;
                        var fallback = outcome.TranslationFallback ?? PolishFallback.Failed;
                        var reason = outcome.TranslationError?.Message ?? fallback.TranslationReason();
                        record.Error = L($"未能翻译：{reason}", $"Couldn't translate: {reason}");
                        var answered = outcome.CleanUp ?? outcome.Translation;
                        if (record.Timing is { } timing)
                        {
                            // The wait after the key was released, both requests together.
                            timing.Polish = begun.Elapsed.TotalSeconds;
                            timing.PolishModel = answered?.Model;
                            timing.UsedBackup = answered?.UsedBackup;
                        }
                        polished = outcome.CleanUp;
                        if (outcome.CleanUp is { } cleaned && cleaned.Fallbacks.Count < cleaned.Parts.Count)
                        {
                            Note($"translation unusable ({fallback.ToString().ToLowerInvariant()}) → clean-up inserted");
                            notice = L("未能翻译，已插入整理后的原文", "Couldn't translate — inserted the clean-up");
                            text = cleaned.Text;
                            record.PolishedText = layout.Around(cleaned.Text);
                            record.Status = DictationStatus.Done;
                        }
                        else
                        {
                            Note($"translation unusable ({fallback.ToString().ToLowerInvariant()}) → inserted as spoken");
                            notice = L("未能翻译，已插入原文", "Couldn't translate — inserted as spoken");
                            record.Status = DictationStatus.PolishFailed;
                        }
                    }
                }
                else
                {
                    var outcome = await polishing;
                    ledger.Add(outcome);
                    polished = outcome;
                    NoteTiming(outcome, ahead, record, "polish");
                    if (outcome.EarlyParts > 0 && record.Timing is { } early)
                    {
                        early.PolishPartsEarly = outcome.EarlyParts;
                        early.PolishParts = outcome.Parts.Count;
                        Note($"clean-up: {outcome.EarlyParts} of {outcome.Parts.Count} parts sent while recording");
                    }
                    var fallbacks = outcome.Fallbacks;
                    if (fallbacks.Count == outcome.Parts.Count)
                    {
                        // Cut off, an answer, a summary or a translation rather than the speaker's text, part after part.
                        notice = L("未整理，已插入原文", "Inserted without clean-up");
                        record.Error = fallbacks.Select(p => p.Error).FirstOrDefault(e => e != null)?.Message;
                        record.Status = DictationStatus.PolishFailed;
                    }
                    else
                    {
                        // A part whose clean-up was unusable goes in as spoken, between the parts that were cleaned up.
                        if (fallbacks.Count > 0) notice = L("部分未整理，已插入原文", "Partly inserted without clean-up");
                        text = outcome.Text;
                        record.PolishedText = layout.Around(outcome.Text);
                        record.Status = DictationStatus.Done;
                    }
                }
            }
            catch (Exception error)
            {
                if (ApiException.From(error).IsCancelled)
                {
                    if (quietly) return;
                    // Esc while the clean-up ran after a translation that couldn't be used: nothing goes in, but that
                    // translation was billed. (Cancel has kept the record as cancelled; so it stays, now with its cost.)
                    var billed = ledger.All;
                    if (billed.Count == 0) return;
                    Account(record, pipeline, null, billed, sent);
                    _history.Update(record.Stopped(before));
                    return;
                }
                // With no network, said as such: there was nothing to fix.
                notice = ApiException.From(error).Offline == NetworkFailure.NoConnection || NetworkStatus.IsDown
                    ? L("离线，已插入未整理的文字", "Offline — inserted without clean-up")
                    : L("整理失败，已插入原文", "Clean-up failed — inserted raw text");
                AppLog.Info("session", $"{record.Id} clean-up failed: {AppLog.Kind(error)}");
                record.Error = error.Message;
                record.Status = DictationStatus.PolishFailed;
            }
            finally
            {
                adopted.Dispose();
                if (adoptedPolish != null) DisposeWhenDone(adoptedPolish.Task, adoptedPolish.Cancel);
            }
        }
        else
        {
            record.Status = DictationStatus.Done;
        }
        if (customFailed)
        {
            // The clean-up went in in the mode's place, or the transcript as spoken.
            notice = record.Status == DictationStatus.Done && record.PolishedText != null
                ? L($"未能运行“{customName}”，已插入整理后的文字", $"Couldn't run “{customName}” — inserted the clean-up")
                : L($"未能运行“{customName}”，已插入原文", $"Couldn't run “{customName}” — inserted as spoken");
            if (record.Status == DictationStatus.Done && record.Error == null) record.Error = L($"未能运行“{customName}”", $"Couldn't run “{customName}”");
        }
        if (record.Status == DictationStatus.PolishFailed) record.PolishedText = null;
        // WO-60: the vocabulary's "heard → written" pairs, in code, on the clean-up (or the transcript when it's off). The
        // clean-up's text in History has them; without one, History's transcript stays as heard and what went in has them.
        var written = text;
        var replaced = VocabularyEntry.Replace(text, _settings.VocabularyReplacements);
        if (replaced.Count > 0)
        {
            Note($"vocabulary: {replaced.Count} replacement(s)");
            text = replaced.Text;
            if (record.PolishedText != null) record.PolishedText = layout.Around(text);
        }
        // Snippets go in here, in code, never through the clean-up: a model would paraphrase or translate a long expansion,
        // and its guards would take one for an answer. History keeps what was said (word counts go by it) and what went in.
        // WO-94: their variables are put in now, the clipboard read only if one that goes in asks for it (never for an entry
        // sent again by itself: what's on the clipboard hours later has nothing to do with it).
        var snippetResult = SnippetExpander.Expand(text, _settings.Snippets, SnippetVariablesNow(readsClipboard: !quietly));
        var expanded = snippetResult.Text;
        // Kept with the line breaks said around it, as it goes in.
        record.InsertedText = expanded == (record.PolishedText == null ? written : text) ? null : layout.Around(expanded);
        text = expanded;

        if (quietly && !IsCurrent(generation, token)) return;
        // Taken now: once the text is in, the next dictation may already be collecting its own.
        var discarded = TakeDiscardedPolishes();
        if (setAside != null) discarded.Add(setAside);
        if (!quietly && IsCurrent(generation, token))
        {
            Hud.Model.Progress.Reach(new ProcessingProgress.Milestone.Delivered());
            if (record.Timing is { } timing) timing.Delivered = (timing.Transcription ?? 0) + begun.Elapsed.TotalSeconds;
            notice ??= TakeInterruption(record.Id);
            var delivery = await Deliver(layout.Around(text), notice, generation, dictation, token, watchEdits: !translated,
                                         caret: snippetResult.CaretFromEnd > 0 ? (expanded, snippetResult.CaretFromEnd) : default((string, int)?));
            if (record.Timing != null) record.Timing.Delivery = delivery;
            // Said after what the capsule says about the text itself (WO-205, WO-165).
            if (custom != null && !customFailed && polished != null && !token.IsCancellationRequested) TellAbout(polished, custom, record.Id);
        }
        // Esc came before the text was in place (or while it went in): Cancel has kept the record as cancelled, and so
        // it stays, now with its clean-up.
        var stopped = token.IsCancellationRequested;
        if (stopped) record.Status = DictationStatus.Cancelled;
        if (before != null) record.EarlierVersions = RedoVersions.Without(record.OutputText, record.EarlierVersions);
        // Costs, the usage ledger and History are written once the text is in place: nobody is waiting on them.
        var counted = record.Counted == true;
        Account(record, pipeline, polished, discarded, sent);
        if (stopped) record = record.Stopped(before);
        Save(record, quietly);
        // Counted just now: it finished for the first time (a retry of one already counted isn't new).
        if (!counted && record.Counted == true) StyleLearner.Shared.DictationFinished(record);
    }

    // MARK: - Editing a selection

    /// <summary>
    /// Command mode, once the instruction is transcribed: the selection read when the chord was pressed is edited by it
    /// (see <see cref="SelectionCommand"/>), and the rewrite pasted over it (see <see cref="DeliverEdit"/>); an answer to a
    /// question about the text is shown and copied instead. Nothing is pasted when the selection couldn't be read, the
    /// rewrite can't be used (cut off, a refusal, nothing), or the model changed nothing; nor once Esc or the screen locking
    /// came first.
    /// </summary>
    /// <param name="dictation">The settings it was started with, whose clean-up preferences the edit follows too.</param>
    private async Task EditSelection(DictationRecord record, TranscriptionPipeline pipeline, int generation, DictationSettings dictation,
                                     CancellationToken token)
    {
        var begun = Stopwatch.StartNew();
        // The edit's answer once it's in, counted even if Esc then stops it from going in.
        var ledger = new PolishLedger();
        _polishLedger = ledger;
        SelectedText.Place? place = null;
        SelectionRead read = new SelectionRead.Refused(new SelectionRefusal.NoSelection());
        long mark = 0;
        // Read by Ctrl+C, the selection is only being read now that the keys are up.
        if (_selection is { } selection) (place, read, mark) = await selection;
        // Esc (or a new dictation) meanwhile: Cancel has dealt with this one.
        if (!IsCurrent(generation, token)) return;
        if (read is not SelectionRead.Selection selected || place == null)
        {
            var reason = read is SelectionRead.Refused refused ? refused.Reason : new SelectionRefusal.NoSelection();
            Note($"command mode: selection refused ({reason}) after recording");
            record.Status = DictationStatus.PolishFailed;
            record.Error = reason.Message();
            Account(record, pipeline, null, TakeDiscardedPolishes());
            _history.Update(record);
            Finish(new HudPhase.Error(reason.Message()), 3);
            return;
        }
        var original = selected.Text;
        record.SelectionLength = TextMetrics.CharacterCount(original);
        // Saved while the edit runs, so the instruction survives a crash.
        _history.Update(record);

        SegmentedPolishResult polished;
        try
        {
            polished = await Edit(original, record.RawText, dictation.ExtraInstructions, OnPolishPartial(original), token);
            ledger.Add(polished);
        }
        catch (Exception error)
        {
            // Esc: Cancel has kept the record as cancelled.
            if (ApiException.From(error).IsCancelled || !IsCurrent(generation, token)) return;
            record.Status = DictationStatus.PolishFailed;
            record.Error = L("未能编辑：", "Couldn't edit: ") + error.Message;
            Account(record, pipeline, null, TakeDiscardedPolishes());
            _history.Update(record);
            Finish(new HudPhase.Error(L("未能编辑选中的文字：", "Couldn't edit the selection: ") + error.Message), 5);
            return;
        }
        NoteTiming(polished, 0, record, "edit of a selection");
        if (IsCurrent(generation, token))
        {
            Hud.Model.Progress.Reach(new ProcessingProgress.Milestone.Delivered());
            if (record.Timing is { } timing) timing.Delivered = (timing.Transcription ?? 0) + begun.Elapsed.TotalSeconds;
            if (polished.Fallbacks.FirstOrDefault()?.Fallback is { } fallback)
            {
                Note($"edit unusable ({fallback.ToString().ToLowerInvariant()}) → nothing pasted");
                var reason = fallback.CommandReason();
                record.Status = DictationStatus.PolishFailed;
                record.Error = L($"未能编辑：{reason}", $"Couldn't edit: {reason}");
                Finish(new HudPhase.Error(L($"未能编辑：{reason}，选中的文字没有改动", $"Couldn't edit: {reason}. Your text is unchanged")), 4);
            }
            else
            {
                record.Status = DictationStatus.Done;
                // Neither is kept in History: both come from the selection (see SelectionCommand.RecordMode).
                switch (SelectionCommand.ReplyOf(polished.Text, original))
                {
                    case SelectionCommand.Reply.Answer answer:
                        var answerCopied = await TextInserter.Copy(answer.Text, () => IsCurrent(generation, token));
                        if (record.Timing != null) record.Timing.Delivery = "answered";
                        // The capsule says it was copied, so only when it was.
                        if (answerCopied) Finish(new HudPhase.Answer(answer.Text), 4);
                        else if (IsCurrent(generation, token)) Finish(CopiedOrNot(false, inHistory: false), 4);
                        break;
                    case SelectionCommand.Reply.Rewrite rewrite:
                        if (SelectionCommand.IsUnchanged(original, rewrite.Text))
                        {
                            if (record.Timing != null) record.Timing.Delivery = "unchanged";
                            Finish(new HudPhase.Error(L("没有需要修改的地方", "Nothing to change")), 2.5);
                        }
                        else
                        {
                            var delivery = await DeliverEdit(SelectionCommand.Replacement(original, rewrite.Text), place, original,
                                                             selected.Source, mark, generation, token);
                            if (record.Timing != null) record.Timing.Delivery = delivery;
                        }
                        break;
                }
            }
        }
        // Esc came before the text was in place (or while it went in): Cancel has kept the record as cancelled, and so it
        // stays, now with its edit.
        if (token.IsCancellationRequested) record.Status = DictationStatus.Cancelled;
        if (record.Status == DictationStatus.PolishFailed) record.PolishedText = null;
        Account(record, pipeline, polished, TakeDiscardedPolishes());
        _history.Update(record);
    }

    // MARK: - Asking by voice

    /// <summary>
    /// A question's recording: reads the selection in the window in front, which the question is then about (see
    /// <see cref="AskCommand"/>). Unlike an edit's, none is fine: the question is asked on its own. Read by Ctrl+C, it's
    /// only known once the Ask shortcut is let go of.
    /// </summary>
    private void ReadAskSelection()
    {
        var cancel = new CancellationTokenSource();
        _selectionCancel = cancel;
        // The keys to wait for before Ctrl+C: the Ask shortcut's, or the hotkey's from the panel (none held then).
        var keys = _settings.Shortcut(ShortcutAction.Ask) ?? _settings.Hotkey;
        var timeout = TimeSpan.FromMinutes(Math.Max(1, _settings.MaxRecordingMinutes)) + TimeSpan.FromSeconds(10);
        _selection = Run();

        async Task<(SelectedText.Place? Place, SelectionRead Read, long Mark)> Run()
        {
            var place = await SelectedText.Place.Front();
            SelectionRead found = place == null
                ? new SelectionRead.Refused(new SelectionRefusal.NoSelection())
                : await SelectedText.Read(place, keys, Array.Empty<int>(), timeout, cancel.Token);
            return (place, found, HotkeyMonitor.Shared.InputCount);
        }
    }

    /// <summary>
    /// Once the question is transcribed: its answer streams into the card above the capsule (see
    /// <see cref="AskCardController"/>), with Insert, Copy and Open in Scratchpad. Nothing goes in on its own. About the
    /// selection read as it started, if there was one; a selection too long to send stops it, and says so. History keeps
    /// it as a question, the answer in its details.
    /// </summary>
    private async Task AnswerQuestion(DictationRecord record, TranscriptionPipeline pipeline, int generation, DictationSettings dictation,
                                      CancellationToken token)
    {
        var begun = Stopwatch.StartNew();
        var ledger = new PolishLedger();
        _polishLedger = ledger;
        SelectionRead read = new SelectionRead.Refused(new SelectionRefusal.NoSelection());
        if (_selection is { } reading) (_, read, _) = await reading;
        if (!IsCurrent(generation, token)) return;
        if (read is SelectionRead.Refused { Reason: SelectionRefusal.TooLong tooLong })
        {
            Note($"ask: selection too long ({tooLong.Count} characters)");
            record.Status = DictationStatus.PolishFailed;
            record.Error = tooLong.Message();
            Account(record, pipeline, null, TakeDiscardedPolishes());
            _history.Update(record);
            Finish(new HudPhase.Error(tooLong.Message()), 3);
            return;
        }
        var selection = read is SelectionRead.Selection selected ? selected.Text : null;
        record.SelectionLength = selection is null ? null : TextMetrics.CharacterCount(selection);
        _history.Update(record);
        // Its length only: the selection stays out of the log.
        Note(selection is null ? "ask: no selection" : $"ask: about a selection of {record.SelectionLength} characters");

        var followsUp = _askFollowsUp;
        if (followsUp is { } earlier) Note($"ask: a follow-up, question {earlier.NextQuestionNumber}, carrying {earlier.Turns.Count} earlier");
        AskCard.Begin(record.RawText, record.SelectionLength, Hud.CardAnchor, followsUp?.FirstQuestion, followsUp?.NextQuestionNumber ?? 2);
        var progress = Hud.Model.Progress;
        var card = AskCard;
        Action<string> partial = text =>
        {
            var shown = Prompts.SanitizeAskOutput(text, selection);
            var received = text.Length;
            _dispatcher.TryRun("session", () =>
            {
                progress.Reach(new ProcessingProgress.Milestone.Polishing(received, 400));
                card.Stream(shown);
            });
        };
        SegmentedPolishResult polished;
        try
        {
            polished = await Ask(record.RawText, selection, dictation.ExtraInstructions, partial, token, followsUp?.Turns);
            ledger.Add(polished);
        }
        catch (Exception error)
        {
            // The answer it followed up on comes back (WO-96), or a question of its own's card goes.
            AskCard.EndWithoutAnswer();
            if (ApiException.From(error).IsCancelled || !IsCurrent(generation, token)) return;
            record.Status = DictationStatus.PolishFailed;
            record.Error = L("未能回答：", "Couldn't answer: ") + error.Message;
            Account(record, pipeline, null, TakeDiscardedPolishes());
            _history.Update(record);
            Finish(new HudPhase.Error(L("未能回答：", "Couldn't answer: ") + error.Message), 5);
            return;
        }
        NoteTiming(polished, 0, record, "answer to a question");
        if (IsCurrent(generation, token))
        {
            if (record.Timing is { } timing) timing.Delivered = (timing.Transcription ?? 0) + begun.Elapsed.TotalSeconds;
            if (polished.Text.Length == 0)
            {
                AskCard.EndWithoutAnswer();
                record.Status = DictationStatus.PolishFailed;
                record.Error = L("模型没有给出答案", "The model gave no answer");
                Finish(new HudPhase.Error(L("模型没有给出答案", "The model gave no answer")), 3);
            }
            else
            {
                record.Status = DictationStatus.Done;
                record.Answer = polished.Text;
                // The next Ask while this answer shows goes on from here (WO-88).
                _askConversation = AskConversation.After(AskConversation.Outcome.Answered, followsUp,
                                                         (record.Id, record.RawText, polished.Text));
                // Nothing went in: the card's buttons say what happens to it (see ShowAnswer).
                if (record.Timing != null) record.Timing.Delivery = "answered";
                ShowAnswer(polished.Text, record.Id);
                Reset();
                Hud.FinishWorking();
            }
        }
        else
        {
            AskCard.EndWithoutAnswer();
        }
        if (token.IsCancellationRequested) record.Status = DictationStatus.Cancelled;
        Account(record, pipeline, polished, TakeDiscardedPolishes());
        _history.Update(record);
    }

    /// <summary>
    /// The whole answer in the card, with what its buttons do: Insert pastes it at the cursor of the window in front (the
    /// card never takes focus), Copy puts it on the clipboard, Open in Scratchpad keeps it in a new note. Each closes it.
    /// </summary>
    private void ShowAnswer(string answer, string recordId)
    {
        AskCard.OnInsert = () =>
        {
            AskCard.Close();
            _ = InsertAnswer(answer, recordId);
        };
        AskCard.OnCopy = () =>
        {
            AskCard.Close();
            _ = CopyAnswer(answer, recordId);
        };
        AskCard.OnScratchpad = () =>
        {
            AskCard.Close();
            ScratchpadWindow.OpenWithNote(answer);
            NoteAnswerDelivery("scratchpad", recordId);
        };
        // Its keys never close the card (WO-80); the hook keeps them from every app anyway.
        AskCard.AskKey = () => _settings.Shortcut(ShortcutAction.Ask) is { IsModifierOnly: false } keys ? keys.KeyCode : null;
        AskCard.Finish(answer);
    }

    /// <summary>Puts a question's answer on the clipboard, and says so, or that it couldn't be (History has it).</summary>
    private async Task CopyAnswer(string answer, string recordId)
    {
        var copied = await TextInserter.Copy(answer);
        if (copied) NoteAnswerDelivery("copied", recordId);
        // A dictation started while another app held the clipboard keeps the capsule.
        if (State == SessionPhase.Idle) Hud.Show(CopiedOrNot(copied), copied ? 1.6 : 4);
    }

    /// <summary>
    /// The capsule once a text was to go to the clipboard: "Copied", or that another app kept it from there.
    /// <paramref name="inHistory"/>: false for what History doesn't keep (an edit of a selection, and an answer about one).
    /// </summary>
    private static HudPhase CopiedOrNot(bool copied, bool saved = false, bool inHistory = true) => copied ? new HudPhase.Copied(saved)
        : new HudPhase.Error(inHistory
            ? L("没能复制：剪贴板被其他应用占用。文字在历史记录里", "Couldn't copy: another app is using the clipboard. The text is in History")
            : L("没能复制：剪贴板被其他应用占用", "Couldn't copy: another app is using the clipboard"));

    /// <summary>
    /// Insert: the answer goes in at the cursor as a dictation's text would, pasted with the clipboard put back; where it
    /// can't be, it stays on the clipboard and the capsule says so. Only between dictations.
    /// </summary>
    private async Task InsertAnswer(string answer, string recordId)
    {
        if (State != SessionPhase.Idle) return;
        await TextInserter.LeaveMenuMode();
        var outcome = await TextInserter.Insert(answer, _settings.RestoreClipboard,
                                                () => State == SessionPhase.Idle && !_session.IsLocked);
        Note($"answer → {outcome}");
        switch (outcome)
        {
            case TextInserter.Outcome.Pasted:
                NoteAnswerDelivery("pasted", recordId);
                break;
            default:
                await CopyAnswer(answer, recordId);
                break;
        }
    }

    /// <summary>Where the answer of question <paramref name="recordId"/> went, for History's details.</summary>
    private void NoteAnswerDelivery(string delivery, string recordId)
    {
        if (_history.Records.FirstOrDefault(r => r.Id == recordId) is not { } stored) return;
        if (stored.Timing != null) stored.Timing.Delivery = delivery;
        _history.Update(stored);
    }

    /// <summary>
    /// The answer to <paramref name="question"/> (about <paramref name="selection"/>, if any), with the clean-up's provider,
    /// models and routes, and the speaker's clean-up preferences <paramref name="instructions"/>.
    /// </summary>
    private async Task<SegmentedPolishResult> Ask(string question, string? selection, string instructions, Action<string>? onPartial,
                                                  CancellationToken token, IReadOnlyList<AskTurn>? earlier = null, RequestMeter? meter = null)
    {
        if (_settings.PolishEndpoint is not { } endpoint || !_settings.IsConfigured(_settings.PolishProvider))
        {
            throw ApiException.MissingApiKey(_settings.PolishProvider.DisplayName());
        }
        var primary = Route(endpoint, _settings.PolishModel, instructions, null, selection: selection, ask: true);
        // WO-186: who is asking, as data; its own block in the system message.
        primary = primary with { Options = primary.Options with { Earlier = earlier, AboutMe = _settings.AboutMe } };
        var backup = _settings.PolishBackupEndpoint is { } backupEndpoint
            ? Route(backupEndpoint, _settings.PolishBackupModel, instructions, null, selection: selection, ask: true)
            : null;
        if (backup != null) backup = backup with { Options = backup.Options with { Earlier = earlier, AboutMe = _settings.AboutMe } };
        return await AskCommand.Run(question, primary, backup, onPartial, token, meter);
    }

    /// <summary>
    /// The answer to <paramref name="body"/> by custom mode <paramref name="mode"/> (WO-124, see <see cref="CustomModes.Run"/>):
    /// one request, with the backup route behind it, the instruction in its own prompt (<see cref="CustomModePrompt"/>),
    /// with who is speaking (Style's About me, WO-186). Neither the cursor's surroundings nor the speaker's style preferences go with it: the instruction is the speaker's own.
    /// </summary>
    /// <remarks><paramref name="context"/>: the selection or the clipboard the mode takes (WO-152), "" for none, as a redo
    /// sends. <paramref name="meter"/>: a redo's, told what each request is billed at (WO-167).</remarks>
    private async Task<SegmentedPolishResult> CustomAnswer(string body, CustomMode mode, DictationSettings dictation, Action<int>? onReceived,
                                                           CancellationToken token, string context = "", RequestMeter? meter = null)
    {
        var (primary, backup) = CustomRoutes(mode, dictation, context);
        return await CustomModes.Run(body, primary, backup, Lengths(onReceived), token, meter: meter, starred: _settings.StarredWords);
    }

    /// <summary>
    /// The routes a mode's request goes by: the clean-up's provider with the mode's own model (WO-161) or the clean-up's,
    /// and the backup with its own, in the dictation's language, with the mode's instruction (<see cref="CustomModes.Routes"/>).
    /// The one function for every mode's request (WO-144): a dictation's at release, the one started while the speaker
    /// paused, and a redo's, so a request taken over is the one release would have sent. The mode's model is asked for only
    /// while its provider is the clean-up's (WO-166), so it needs that provider's key, as the clean-up does; one the
    /// provider doesn't have fails as any model would, and the backup answers (WO-165) or the clean-up goes in instead
    /// (WO-124).
    /// </summary>
    private (PolishRoute Primary, PolishRoute? Backup) CustomRoutes(CustomMode mode, DictationSettings dictation, string context = "")
    {
        if (_settings.PolishEndpoint is not { } endpoint || !_settings.IsConfigured(_settings.PolishProvider))
        {
            throw ApiException.MissingApiKey(_settings.PolishProvider.DisplayName());
        }
        var model = CustomModes.Model(mode, endpoint.Id) ?? _settings.PolishModel;
        var primary = Route(endpoint, model, "", null, spokenLanguage: dictation.Language);
        var backup = _settings.PolishBackupEndpoint is { } backupEndpoint
            ? Route(backupEndpoint, _settings.PolishBackupModel, "", null, spokenLanguage: dictation.Language)
            : null;
        return CustomModes.Routes(primary, backup, mode, dictation.AppPreferences, context, _settings.AboutMe);
    }

    /// <summary>
    /// Pastes an edit over the selection it was made from, which the app's own undo then takes back. Only while it can go
    /// over that very selection (see <see cref="SelectionCommand.DeliveryOf"/>: the same window, tab and element in front,
    /// the same text still selected where UI Automation can tell, or else no click or key since it was read
    /// (<paramref name="mark"/>), something that takes text, the session unlocked); the window, the clicks and keys and the
    /// lock are checked once more right before Ctrl+V, as on macOS. Otherwise it goes to the clipboard, and the capsule
    /// says why. Returns how it went, for History.
    /// </summary>
    private async Task<string> DeliverEdit(string text, SelectedText.Place place, string original, SelectionSource source,
                                           long mark, int generation, CancellationToken token)
    {
        var released = !_session.DeliversByPaste || await HotkeyMonitor.Shared.WaitForModifiers(PasteReleaseWait, token);
        if (released && _session.DeliversByPaste) await TextInserter.LeaveMenuMode();
        var canPaste = _session.DeliversByPaste && !_session.IsLocked;
        var sameWindow = canPaste && await place.IsInFront();
        var now = sameWindow && source == SelectionSource.Accessibility ? await SelectedText.SelectionNow() : null;
        var editable = !sameWindow || await FocusProbe.FocusedTarget() != FocusProbe.Target.NotEditable;
        var delivery = SelectionCommand.DeliveryOf(canPaste, sameWindow, original, source, now,
                                                   HotkeyMonitor.Shared.InputCount != mark, editable);
        if (!IsCurrent(generation, token))
        {
            Note("edit → nothing, it was cancelled meanwhile");
            return "cancelled";
        }
        if (delivery is SelectionCommand.Delivery.Clipboard clipboard)
        {
            Note($"edit → clipboard ({clipboard.Reason})");
            return await Copied(new HudPhase.Error(clipboard.Reason.Message()), 3, "copied");
        }
        if (!released)
        {
            Note("edit → clipboard (the shortcut's keys are still held)");
            return await Copied(new HudPhase.Copied(), 1.6, "copied");
        }
        var outcome = await TextInserter.Insert(text, _settings.RestoreClipboard,
                                                () => IsCurrent(generation, token) && _session.DeliversByPaste && !_session.IsLocked
                                                      && Win32.GetForegroundWindow() == place.Window
                                                      && Win32.WindowTitle(place.Window) == place.Title
                                                      && HotkeyMonitor.Shared.InputCount == mark);
        if (!IsCurrent(generation, token))
        {
            Note($"edit → {outcome}, but it was cancelled meanwhile");
            return "cancelled";
        }
        Note($"edit → {outcome}");
        switch (outcome)
        {
            case TextInserter.Outcome.Pasted:
                Reset();
                Hud.FinishWorking();
                return "pasted";
            case TextInserter.Outcome.Skipped:
                // The window, a click or key, or the lock changed just as Ctrl+V was due.
                var reason = !_session.DeliversByPaste || _session.IsLocked ? SelectionCommand.ClipboardReason.Locked
                    : HotkeyMonitor.Shared.InputCount != mark ? SelectionCommand.ClipboardReason.SelectionChanged
                    : SelectionCommand.ClipboardReason.MovedAway;
                return await Copied(new HudPhase.Error(reason.Message()), 3, "copied");
            case TextInserter.Outcome.NotCopied:
                Finish(CopiedOrNot(false, inHistory: false), 4);
                return "failed";
            default:
                Finish(new HudPhase.Copied(), 1.6);
                return "failed";
        }

        // The edit on the clipboard, and the capsule saying so as `phase` does; or that it couldn't be put there.
        async Task<string> Copied(HudPhase phase, double hideAfter, string delivery)
        {
            var copied = await TextInserter.Copy(text, () => IsCurrent(generation, token));
            if (!IsCurrent(generation, token)) return "cancelled";
            Finish(copied ? phase : CopiedOrNot(false, inHistory: false), copied ? hideAfter : 4);
            return copied ? delivery : "failed";
        }
    }

    /// <summary>
    /// The edit of <paramref name="selection"/> by <paramref name="instruction"/>, with the clean-up's models and routes, and
    /// the speaker's clean-up preferences <paramref name="instructions"/>.
    /// </summary>
    private async Task<SegmentedPolishResult> Edit(string selection, string instruction, string instructions, Action<int>? onReceived,
                                                   CancellationToken token, RequestMeter? meter = null)
    {
        if (_settings.PolishEndpoint is not { } endpoint || !_settings.IsConfigured(_settings.PolishProvider))
        {
            throw ApiException.MissingApiKey(_settings.PolishProvider.DisplayName());
        }
        var primary = Route(endpoint, _settings.PolishModel, instructions, null, selection: selection);
        var backup = _settings.PolishBackupEndpoint is { } backupEndpoint
            ? Route(backupEndpoint, _settings.PolishBackupModel, instructions, null, selection: selection)
            : null;
        return await SelectionCommand.Run(instruction, primary, backup, Lengths(onReceived), token, meter);
    }

    /// <summary>
    /// Saves how long the clean-up (or translation) <paramref name="outcome"/> took after the key was released (one started
    /// ahead of time had a head start of <paramref name="ahead"/> seconds), and which model answered.
    /// </summary>
    private static void NoteTiming(SegmentedPolishResult outcome, double ahead, DictationRecord record, string what)
    {
        var firstToken = Math.Max(0, outcome.FirstTokenSeconds - ahead);
        var total = Math.Max(0, outcome.TotalSeconds - ahead);
        if (record.Timing is { } timing)
        {
            timing.PolishFirstToken = firstToken;
            timing.Polish = total;
            timing.PolishModel = outcome.Model;
            timing.UsedBackup = outcome.UsedBackup;
        }
        // A long dictation's parts asked on their own as well, billed though their answer wasn't used (see RaceBilling).
        var (extra, estimated) = RaceBilling.Tally(outcome.Parts);
        if (record.Timing is { } race)
        {
            race.PolishExtraRequests = extra > 0 ? extra : null;
            race.PolishExtraEstimated = estimated > 0 ? estimated : null;
        }
        if (extra > 0) Note($"clean-up: {extra} extra request(s) billed, {estimated} of them at an estimate");
        var fallbacks = outcome.Fallbacks;
        Note($"{what}: {outcome.Model}{(outcome.UsedBackup ? " (backup)" : "")}, {outcome.Parts.Count} part(s), first token {firstToken:0.00}s, total {total:0.00}s"
             + (fallbacks.Count == 0 ? "" : "; unusable: " + string.Join(", ", fallbacks.Select(p => p.Fallback.ToString().ToLowerInvariant()))));
        AppLog.Info("session", FormattableString.Invariant($"{record.Id} {what}: {outcome.Model}{(outcome.UsedBackup ? " (backup)" : "")}, {outcome.Parts.Count} part(s), first token {firstToken:0.00}s, total {total:0.00}s"));
    }

    /// <summary><paramref name="transcript"/> with the layout commands said in it as line breaks, unless they're switched off (see <see cref="SpokenLayout"/>).</summary>
    private SpokenLayout.LaidOut LaidOutTranscript(string transcript) => SpokenLayout.Layout(transcript, _settings.SpokenLayoutCommands);

    /// <summary>Whether the dictation <paramref name="generation"/> is still the one under way, not cancelled or followed by another.</summary>
    private bool IsCurrent(int generation, CancellationToken token) => _session.IsCurrent(generation) && !token.IsCancellationRequested;

    /// <summary>Whether the window in front is no longer the one the recording was made for.</summary>
    private bool FocusMoved => _pasteTarget != 0 && Win32.GetForegroundWindow() != _pasteTarget;

    /// <summary>
    /// Whether the app in front gets the settings <paramref name="dictation"/> runs with: the same app profile as the app it
    /// was started in, or like it none (see <see cref="DictationSettings.Suit"/>). Without any profiles, always.
    /// </summary>
    private bool Suits(DictationSettings dictation) => dictation.Suit(FocusProbe.ForegroundExecutable(), _settings.AppProfiles);

    // MARK: - Clean-up ahead of time

    /// <summary>
    /// A clean-up of <c>Layout</c>'s body (or its translation into <c>Translation</c>), started while recording, with the
    /// text around the cursor that was in by then. <c>Raw</c>: the transcript it was laid out from.
    /// </summary>
    private sealed record SpeculativePolish(string Raw, SpokenLayout.LaidOut Layout, TranslationTarget? Translation, string? Context, Stopwatch Started,
                                            Task<SegmentedPolishResult> Task, CancellationTokenSource Cancel, PartialRelay Partials);

    /// <summary>
    /// Where a clean-up started ahead of time says how much has come: nowhere until the dictation takes it over, so one
    /// that is dropped never moves the bar.
    /// </summary>
    private sealed class PartialRelay
    {
        public volatile Action<int>? Target;
        public void Send(int received) => Target?.Invoke(received);
    }

    /// <summary>
    /// The pipeline has the whole transcript the recording would give if it ended now (the speaker paused), or no longer
    /// has one (they went on). Starts cleaning that transcript up (or translating it, in translation mode), so the text can
    /// be ready when the key is released.
    /// </summary>
    private void SpeculationChanged(string? transcript)
    {
        if (State != SessionPhase.Recording || Mode is RecordingMode.Command or RecordingMode.Ask) return;
        // A mode's, its key's or an app profile's (WO-144): its own request, as release would send it.
        if (Mode == RecordingMode.Custom || _record?.IsCustom == true)
        {
            SpeculateMode(transcript);
            return;
        }
        SpeculateCleanUp(transcript);
    }

    /// <summary>Starts cleaning up <paramref name="transcript"/> (or translating it, in translation mode) ahead of time; null: the speaker went on.</summary>
    private void SpeculateCleanUp(string? transcript)
    {
        if (_dictationSettings is not { } dictation || !(dictation.PolishEnabled || Mode == RecordingMode.Translate)) return;
        // As the clean-up would be given it once the key is released (see Process).
        var upcoming = transcript is null ? null : LaidOutTranscript(transcript);
        if (upcoming != null && upcoming == _speculativePolish?.Layout) return;
        DropSpeculativePolish();
        if (upcoming is null || string.IsNullOrWhiteSpace(upcoming.Body)) return;
        // Only a transcript short enough for one request: a long one would go out as several at every pause, and its
        // parts are cleaned up in parallel once the key is released anyway.
        if (SegmentedPolish.NeedsParts(upcoming.Body)) return;
        var cancel = new CancellationTokenSource();
        var partials = new PartialRelay();
        var translation = _record?.Translation;
        var context = _cursorContext;
        var task = Polish(upcoming.Body, dictation, translation, context, _contextSent, partials.Send, cancel.Token,
                          dictatedLineBreaks: upcoming.DictatedBreaks);
        // A dropped clean-up's failure (usually its cancellation) is expected; observe it so it isn't reported.
        _ = task.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        _speculativePolish = new SpeculativePolish(transcript!, upcoming, translation, context, Stopwatch.StartNew(), task, cancel, partials);
        Note("clean-up started ahead of time (speaker paused)");
    }

    private void DropSpeculativePolish()
    {
        if (_speculativePolish is not { } speculative) return;
        _speculativePolish = null;
        if (speculative.Task.IsCompletedSuccessfully) _discardedPolishes.Add(speculative.Task.Result);
        else speculative.Cancel.Cancel();
        DisposeWhenDone(speculative.Task, speculative.Cancel);
    }

    /// <summary>
    /// WO-155: disposes the token source of a request started ahead of time once its task is done (at once when it is).
    /// Called only once nothing cancels it any more: it was dropped, or the registration that passed Esc on to it, when
    /// taken over, is disposed.
    /// </summary>
    private static void DisposeWhenDone(Task task, CancellationTokenSource cancel) =>
        task.ContinueWith(_ => cancel.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    // MARK: - A mode ahead of time (WO-144)

    /// <summary>
    /// A mode's request on <c>Layout</c>'s body, started while recording with the very routes release sends it by
    /// (<see cref="CustomRoutes"/>). <c>Key</c>: what it ran on and with, for <see cref="ModeSpeculation.Reuses"/>.
    /// <c>Raw</c>: the transcript it was laid out from.
    /// </summary>
    private sealed record SpeculativeMode(string Raw, SpokenLayout.LaidOut Layout, ModeSpeculation Key, int Number, Stopwatch Started,
                                          Task<SegmentedPolishResult> Task, CancellationTokenSource Cancel, PartialRelay Partials);

    /// <summary>
    /// Starts the recording's mode's request on <paramref name="transcript"/> ahead of time; null: the speaker went on. A
    /// pause on the same transcript keeps the one out: one request per pause. Only a transcript short enough for one
    /// request (as the clean-up's), with the clean-up model set up, and not while this month's spend is near the limit.
    /// </summary>
    private void SpeculateMode(string? transcript)
    {
        if (_dictationSettings is not { } dictation || _settings.CustomModeById(_record?.CustomModeId) is not { } custom)
        {
            DropSpeculativeMode();
            return;
        }
        var upcoming = transcript is null ? null : LaidOutTranscript(transcript);
        // WO-152: with the context it has by now; WO-157: none starts before the context is in (below).
        var modeContextText = SpeculativeModeContext(custom);
        var contextReady = ModeContextReady(custom);
        var key = upcoming is null ? null : new ModeSpeculation(upcoming.Text, custom.Id, custom.Instruction, Context: modeContextText,
                                                                Model: CustomModes.Model(custom, _settings.PolishProvider) ?? "", AboutMe: _settings.AboutMe,
                                                                Examples: custom.Examples);
        if (upcoming != null && key != null && _speculativeMode is { } running && running.Layout == upcoming
            && ModeSpeculation.Reuses(running.Key, key)) return;
        if (_speculativeMode != null && transcript is null) Note("mode request started ahead of time dropped (speaker went on)");
        DropSpeculativeMode();
        // A clean-up started when an earlier one failed (ModeSpeculationFailed) is of a transcript the speaker went on from.
        if (_speculativePolish is { } stale && stale.Layout != upcoming) DropSpeculativePolish();
        if (transcript is null || upcoming is null || key is null || string.IsNullOrWhiteSpace(upcoming.Body)
            || SegmentedPolish.NeedsParts(upcoming.Body)) return;
        // WO-157: a request keyed without the selection would be dropped (and billed) at release once it's in: none starts
        // until the read has finished, and a pause skipped for it doesn't count toward the limit.
        if (!contextReady)
        {
            if (!_modeSelectionWaitNoted) Note("mode request ahead of time waits for the selection");
            _modeSelectionWaitNoted = true;
            return;
        }
        // WO-155: a mode's answer is long, and a cancelled one is still billed by the provider: at most a few per dictation.
        if (_modeRequestsAhead >= CustomModes.SpeculationLimit)
        {
            if (!_modeRequestsAheadCapped) Note($"mode request ahead of time skipped ({CustomModes.SpeculationLimit} already this dictation)");
            _modeRequestsAheadCapped = true;
            return;
        }
        if (!CustomModes.Speculates(UsageStore.Shared.MonthlySpend, _modeRequestsAhead, contextReady)
            || _settings.PolishEndpoint is null || !_settings.IsConfigured(_settings.PolishProvider)) return;
        _modeRequestsAhead++;
        var number = ++_modeSpeculations;
        var cancel = new CancellationTokenSource();
        var partials = new PartialRelay();
        var task = CustomAnswer(upcoming.Body, custom, dictation, partials.Send, cancel.Token, modeContextText);
        // A failed or unusable answer starts the clean-up of the same transcript at once (on the UI thread); a dropped
        // request's failure (usually its cancellation) is expected, and observed so it isn't reported.
        _ = task.ContinueWith(t =>
        {
            _ = t.Exception;
            if (t.IsCanceled || (t.IsFaulted && ApiException.From(t.Exception!.GetBaseException()).IsCancelled)) return;
            if (t.IsFaulted || t.Result.Fallbacks.Count > 0) _dispatcher.TryRun("session", () => ModeSpeculationFailed(number));
        }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        _speculativeMode = new SpeculativeMode(transcript, upcoming, key, number, Stopwatch.StartNew(), task, cancel, partials);
        Note("mode request started ahead of time (speaker paused)");
    }

    /// <summary>
    /// The mode's request started ahead of time as <paramref name="number"/> failed or can't be used: the clean-up of the
    /// same transcript starts at once, ahead of time too, so the fallback at release takes it over instead of waiting for
    /// a second request then. Only while that request is still the one out, and the clean-up is on.
    /// </summary>
    private void ModeSpeculationFailed(int number)
    {
        if (_speculativeMode is not { } speculative || speculative.Number != number) return;
        Note("mode request started ahead of time failed → clean-up started at once");
        SpeculateCleanUp(speculative.Raw);
    }

    /// <summary>Ends the mode's request started ahead of time: cancelled while it's out, billed once it's in.</summary>
    private void DropSpeculativeMode()
    {
        if (_speculativeMode is not { } speculative) return;
        _speculativeMode = null;
        if (speculative.Task.IsCompletedSuccessfully) _discardedPolishes.Add(speculative.Task.Result);
        else speculative.Cancel.Cancel();
        DisposeWhenDone(speculative.Task, speculative.Cancel);
    }

    // MARK: - A mode's context (WO-152)

    /// <summary>
    /// The context <paramref name="custom"/> takes, when it's turned on for it, for the running recording: the clipboard's
    /// text as it is now (WO-157), or the selection. As the recording starts, or as the mode is picked while it runs (WO-207).
    /// </summary>
    private void ReadModeContext(CustomMode custom, Hotkey keys)
    {
        if (_record is not { } record || custom.Context is not (ModeContext.Selection or ModeContext.Clipboard)) return;
        _modeContextRecord = record.Id;
        if (custom.Context == ModeContext.Clipboard) _modeClipboard = ClipboardSnapshot.ReadText();
        else ReadModeSelection(keys);
    }

    /// <summary>
    /// A mode that takes the selection as context reads it as its recording starts, while the window it's in is in front,
    /// as an edit's is read (<see cref="SelectedText"/>, the keys let go of before Ctrl+C). Unlike an edit's, none (or one
    /// that can't be read: a password field, a terminal, too long) never stops the recording: the mode runs without it.
    /// </summary>
    private void ReadModeSelection(Hotkey keys)
    {
        CancelModeSelectionRead();
        var cancel = new CancellationTokenSource();
        _modeSelectionCancel = cancel;
        _modeSelection = null;
        _modeSelectionDone = false;
        var recordId = _record?.Id;
        var timeout = TimeSpan.FromMinutes(Math.Max(1, _settings.MaxRecordingMinutes)) + TimeSpan.FromSeconds(10);
        _modeSelectionRead = Run();

        async Task<string?> Run()
        {
            try
            {
                var place = await SelectedText.Place.Front();
                if (place == null) return null;
                var found = await SelectedText.Read(place, keys, Array.Empty<int>(), timeout, cancel.Token);
                if (found is not SelectionRead.Selection selection) return null;
                // Only the read that's still wanted: another mode may have been picked meanwhile (WO-207).
                if (_record?.Id == recordId && ReferenceEquals(_modeSelectionCancel, cancel)) _modeSelection = selection.Text;
                return selection.Text;
            }
            catch (Exception error)
            {
                // Cancelled with the recording, or unreadable: the mode runs without it.
                AppLog.Info("session", $"mode context: selection not read ({AppLog.Kind(error)})");
                return null;
            }
            finally
            {
                // WO-157: the read has finished, with or without text: a pause from now on may start the mode's request.
                if (_record?.Id == recordId && ReferenceEquals(_modeSelectionCancel, cancel)) _modeSelectionDone = true;
            }
        }
    }

    /// <summary>
    /// Cancels the selection read that's out, and disposes its token source once the read is done (WO-157), never while
    /// <see cref="SelectedText.Read"/> can still use it.
    /// </summary>
    private void CancelModeSelectionRead()
    {
        if (_modeSelectionCancel is not { } cancel) return;
        _modeSelectionCancel = null;
        cancel.Cancel();
        if (_modeSelectionRead is { } reading) DisposeWhenDone(reading, cancel);
        else cancel.Dispose();
    }

    /// <summary>
    /// The context <paramref name="mode"/>'s request takes at release (WO-152): the selection read as the recording
    /// started, or the clipboard's text as read then too (WO-157), whichever the mode has turned on
    /// (<see cref="CustomModes.ContextText"/>). The log says which and how long, never what.
    /// </summary>
    private async Task<string> ReleasedModeContext(CustomMode mode)
    {
        switch (mode.Context)
        {
            case ModeContext.Selection:
            {
                var reading = _modeSelectionRead;
                var selected = reading == null ? null : await reading;
                var text = CustomModes.ContextText(mode, selected, null);
                Note(text.Length == 0 ? "mode context: no selection read → the mode runs without it"
                                      : $"mode context: the selection ({TextMetrics.CharacterCount(text)} characters)");
                return text;
            }
            case ModeContext.Clipboard:
            {
                var text = CustomModes.ContextText(mode, null, _modeClipboard);
                Note(text.Length == 0 ? "mode context: no text on the clipboard → the mode runs without it"
                                      : $"mode context: the clipboard ({TextMetrics.CharacterCount(text)} characters)");
                return text;
            }
            default:
                return "";
        }
    }

    /// <summary>
    /// The context a mode's request started at a pause takes (WO-152): the selection, once it's in, or the clipboard's
    /// text as read when the recording started (WO-157). "" for a recording whose mode takes none.
    /// </summary>
    private string SpeculativeModeContext(CustomMode mode)
    {
        if (_modeContextRecord is not { } recordId || recordId != _record?.Id) return "";
        return mode.Context switch
        {
            ModeContext.Selection => CustomModes.ContextText(mode, _modeSelection, null),
            ModeContext.Clipboard => CustomModes.ContextText(mode, null, _modeClipboard),
            _ => "",
        };
    }

    /// <summary>
    /// Whether the context <paramref name="mode"/>'s request takes is in (WO-157, <see cref="CustomModes.Speculates"/>'
    /// contextReady): always for a mode with none and for the clipboard (read as the recording started); for the
    /// selection, once its read has finished.
    /// </summary>
    private bool ModeContextReady(CustomMode mode) =>
        _modeContextRecord is not { } recordId || recordId != _record?.Id || mode.Context != ModeContext.Selection || _modeSelectionDone;

    /// <summary>Ends the recording's mode context: a selection still being read is no longer waited for.</summary>
    private void DropModeContext()
    {
        CancelModeSelectionRead();
        _modeSelectionRead = null;
        _modeSelection = null;
        _modeSelectionDone = false;
        _modeSelectionWaitNoted = false;
        _modeClipboard = null;
        _modeContextRecord = null;
    }

    /// <summary>
    /// The chunks that are final so far say <paramref name="settled"/>: sends a long dictation's parts that are settled
    /// by now with the very request the clean-up will send for them once the key is released (see <see cref="EarlyPolish"/>).
    /// Only a clean-up (not a translation or an edit), once the recording is a minute long, with the text around the
    /// cursor in (its request carries it), and not while this month's spend is near the limit.
    /// </summary>
    private void SettledChanged(string settled)
    {
        if (State != SessionPhase.Recording || Mode != RecordingMode.Dictation || _record?.Translation != null
            || _record?.IsCustom == true || _dictationSettings is not { PolishEnabled: true } dictation || _cursorRead != null
            || !EarlyPolish.Allowed(RecordedSeconds, UsageStore.Shared.MonthlySpend)
            || _settings.PolishEndpoint is null || !_settings.IsConfigured(_settings.PolishProvider)) return;
        // As the clean-up would be given it once the key is released (see Process).
        var layout = LaidOutTranscript(settled);
        var (primary, backup) = PolishRoutes(dictation, null, _cursorContext, _contextSent, false, layout.DictatedBreaks);
        var early = _earlyPolish ??= new EarlyPolish(log: Note);
        var number = ++_settledCount;
        var body = layout.Body;
        // Off the UI thread: the requests' keys are each part's whole body. The number keeps an older transcript from
        // overtaking a newer one.
        _earlyPolishQueue = _earlyPolishQueue.ContinueWith(_ => early.Update(body, primary, backup, number), CancellationToken.None,
                                                           TaskContinuationOptions.None, TaskScheduler.Default);
    }

    /// <summary>Ends the early clean-up: what is still out is cancelled, and the answers no one took are billed (see <see cref="EarlyPolish.Drop"/>).</summary>
    private void DropEarlyPolish()
    {
        if (_earlyPolish is not { } early) return;
        _earlyPolish = null;
        if (early.Drop() is { } thrownAway) _discardedPolishes.Add(thrownAway);
    }

    /// <summary>
    /// The clean-ups done ahead of time that this dictation won't use, for its costs: the one still held is dropped first,
    /// so it isn't left for <see cref="Reset"/> to drop after the costs were written (and then lost).
    /// </summary>
    private List<SegmentedPolishResult> TakeDiscardedPolishes()
    {
        DropSpeculativeMode();
        DropSpeculativePolish();
        DropEarlyPolish();
        var discarded = _discardedPolishes.ToList();
        _discardedPolishes.Clear();
        return discarded;
    }

    /// <summary>
    /// Everything the run being processed was billed for clean-ups so far, for a run that ends before its processing does
    /// (see <see cref="Cancel"/>): the ones done ahead of time and dropped, and the answers its own clean-up, translation
    /// or edit already got.
    /// </summary>
    private List<SegmentedPolishResult> TakeBilledPolishes()
    {
        var billed = TakeDiscardedPolishes();
        if (_polishLedger is { } ledger) billed.AddRange(ledger.All);
        return billed;
    }

    /// <summary>Moves the bar as the clean-up streams in: its first token, then its length against the transcript's.</summary>
    private Action<int> OnPolishPartial(string transcript)
    {
        var progress = Hud.Model.Progress;
        return received =>
            _dispatcher.TryRun("session", () => progress.Reach(new ProcessingProgress.Milestone.Polishing(received, transcript.Length)));
    }

    /// <summary><paramref name="onReceived"/> for a request that hands its text over: told how long that is.</summary>
    private static Action<string>? Lengths(Action<int>? onReceived) => onReceived is null ? null : text => onReceived(text.Length);

    /// <summary>
    /// Pastes at the cursor unless focus is clearly not a text input, or has moved to another window since the
    /// recording stopped, or the app in front has other settings than the dictation's (see <see cref="Suits"/>). Whether
    /// the paste actually landed is detected from the target app reading the clipboard: if it did, the user's previous
    /// clipboard is restored; if not, the text stays on the clipboard and the HUD says so. Returns how it went, for
    /// History (see <see cref="DictationTiming.Delivery"/>). A paste is fitted to the text around the cursor first (see
    /// <see cref="FitToCursor"/>); what's left on the clipboard is the text as cleaned up. Enter follows the paste when
    /// the dictation's settings (its app profile's, or the global one) say so.
    ///
    /// Esc (or the screen locking) can come at any point while the text goes in: the paste and the Enter are only sent
    /// while the dictation is still current, and a cancelled one leaves the session and the HUD to what replaced it.
    /// </summary>
    /// <param name="watchEdits">False for a translation, whose edits say nothing about what speech recognition misheard.</param>
    /// <param name="caret">
    /// A snippet's <c>{cursor}</c> (WO-94), as the expanded text and how many of its characters follow it. After a paste
    /// that isn't sent, the caret is moved back to it with ← (as the user would), when it can still be found at the end of
    /// what went in; anywhere else (copied, the Scratchpad, sent) it's dropped.
    /// </param>
    private async Task<string> Deliver(string text, string? notice, int generation, DictationSettings dictation, CancellationToken token,
                                       bool watchEdits = true, (string Expanded, int FromEnd)? caret = null)
    {
        // The Scratchpad's own editor, with the cursor in it: typed in directly, without the clipboard or a paste. No Enter,
        // no send key, no watching for edits.
        if (_session.DeliversByPaste && !FocusMoved && Suits(dictation)
            && ScratchpadWindow.TryInsert(text, _settings.FitToSurroundingText, _settings.VocabularyTerms))
        {
            Note("deliver → the Scratchpad's editor");
            AppLog.Info("session", "deliver: Scratchpad");
            if (notice is { } scratchpadNotice)
            {
                Finish(new HudPhase.Error(scratchpadNotice), 3);
            }
            else
            {
                Reset();
                Hud.FinishWorking();
            }
            return "scratchpad";
        }
        // A recording can end with its key still down (the send key, the longest recording, the microphone gone): Ctrl+V sent
        // then would be read together with it, as another shortcut. Everything below is asked once it's up.
        var released = !_session.DeliversByPaste || await HotkeyMonitor.Shared.WaitForModifiers(PasteReleaseWait, token);
        if (released && _session.DeliversByPaste) await TextInserter.LeaveMenuMode();
        var target = _session.DeliversByPaste ? await FocusProbe.FocusedTarget() : FocusProbe.Target.NotEditable;
        // Read before the checks below, so a cancel or a switch of window while it's read still counts.
        var fit = released && _session.DeliversByPaste && target != FocusProbe.Target.NotEditable && !FocusMoved ? await FitToCursor(text) : null;
        if (!IsCurrent(generation, token))
        {
            Note("deliver → nothing, the dictation was cancelled meanwhile");
            return "cancelled";
        }
        var otherSettings = _session.DeliversByPaste && !Suits(dictation);
        var movedAway = _session.DeliversByPaste && FocusMoved || otherSettings;
        if (target == FocusProbe.Target.NotEditable || movedAway || !released)
        {
            var reason = target == FocusProbe.Target.NotEditable ? "focus not editable"
                : otherSettings ? "an app with other settings in front"
                : movedAway ? "another window in front" : "a key of the shortcut still held";
            Note($"deliver → clipboard ({reason})");
            return await ToClipboard(reason, !_session.DeliversByPaste ? _session.NoPasteReason
                : target == FocusProbe.Target.NotEditable ? ScratchpadCapture.Outcome.NotEditable
                : movedAway ? ScratchpadCapture.Outcome.MovedAway : ScratchpadCapture.Outcome.NotPasted);
        }
        // The fitted text goes in only while the cursor is still where it was read; otherwise the text as cleaned up does.
        var fits = fit != null;
        Func<Task<bool>>? stillFits = null;
        if (fit is { } fitted)
        {
            stillFits = async () =>
            {
                fits = await FocusProbe.CursorStillAt(fitted.Context);
                if (!fits) Note("fitted text not used: the cursor moved, or couldn't be checked");
                return fits;
            };
        }
        var outcome = await TextInserter.Insert(fit?.Text ?? text, _settings.RestoreClipboard,
                                                () => IsCurrent(generation, token) && _session.DeliversByPaste && !FocusMoved && Suits(dictation),
                                                fallback: text, stillFits: stillFits);
        var inserted = fit is { } used && fits ? used.Text : text;
        if (!IsCurrent(generation, token))
        {
            Note($"deliver → {outcome}, but the dictation was cancelled meanwhile");
            return "cancelled";
        }
        Note($"deliver → {outcome} (focus {target})");
        AppLog.Info("session", $"deliver: {outcome}");
        switch (outcome)
        {
            case TextInserter.Outcome.Pasted:
                // Sends it, in a chat box or an AI prompt. Then there's no text left to watch for corrections.
                var sent = false;
                if (_session.SendKey != SendKey.Off)
                {
                    // The key that ended the recording, in place of "Press Enter after inserting".
                    sent = await Send(_session.SendKey, generation, token);
                    if (!IsCurrent(generation, token)) return "pasted";
                }
                else if (dictation.PressEnter && await IsOnSamePage())
                {
                    // Not into another window that came to the front after the paste, nor once the screen locked.
                    sent = await TextInserter.PressEnter(() => IsCurrent(generation, token) && _session.DeliversByPaste && !FocusMoved && Suits(dictation));
                    if (!IsCurrent(generation, token)) return "pasted";
                }
                // A snippet's {cursor}: back over what follows it, unless the text was sent.
                var caretMoved = false;
                if (!sent && caret is { } snippetCaret
                    && SnippetVariables.CaretInInserted(inserted, snippetCaret.Expanded, snippetCaret.FromEnd) is { } back)
                {
                    caretMoved = await TextInserter.MoveCaretLeft(back,
                        () => IsCurrent(generation, token) && _session.DeliversByPaste && !FocusMoved && Suits(dictation));
                    Note($"snippet cursor → {(caretMoved ? $"moved back {back}" : "left at the end")}");
                    if (!IsCurrent(generation, token)) return "pasted";
                }
                if (notice is { } message)
                {
                    Finish(new HudPhase.Error(message), 3);
                }
                else
                {
                    Reset();
                    Hud.FinishWorking();
                }
                // The edit watcher follows keys from the end of what went in: with the caret moved, it would follow the wrong place.
                if ((_settings.LearnFromEdits || _settings.LearnStyle) && watchEdits && !sent && !caretMoved) _editWatcher.Watch(inserted);
                // Sent, it's no longer in the field to take back.
                if (sent) ForgetInsertion(); else NoteInsertion(inserted);
                return "pasted";
            case TextInserter.Outcome.Skipped:
                // The screen locked or another window came to the front just as Ctrl+V was due.
                return await ToClipboard("no longer where it was spoken for", _session.IsLocked ? ScratchpadCapture.Outcome.Locked : ScratchpadCapture.Outcome.MovedAway);
            default:
                // Ctrl+V was sent but nothing took the text: it's on the clipboard, unless another app kept it from there.
                var savedFailed = SaveToScratchpad(text, ScratchpadCapture.Outcome.NotPasted);
                var onClipboard = outcome != TextInserter.Outcome.NotCopied;
                Finish(CopiedOrNot(onClipboard, savedFailed), !onClipboard ? 4 : savedFailed ? 2.2 : 1.6);
                // Where the text is comes first here, then what's to know about it.
                if (onClipboard && notice is { } failedNotice) Hud.ShowWhenFree(new HudPhase.Error(failedNotice), 3);
                return "failed";
        }

        // The text on the clipboard instead, for the reason the log is told, and in the Scratchpad when `nowhere` says so.
        // The capsule says "Copied" only once it is there. Esc may come while another app holds the clipboard.
        async Task<string> ToClipboard(string why, ScratchpadCapture.Outcome nowhere)
        {
            var copied = await TextInserter.Copy(text, () => IsCurrent(generation, token));
            if (!IsCurrent(generation, token))
            {
                Note("deliver → nothing, the dictation was cancelled meanwhile");
                return "cancelled";
            }
            AppLog.Info("session", $"deliver: {(copied ? "copied" : "not copied")} ({why})");
            var saved = SaveToScratchpad(text, nowhere);
            Finish(copied && notice is { } told ? new HudPhase.Error(told) : CopiedOrNot(copied, saved), !copied ? 4 : saved ? 2.2 : 1.6);
            return copied ? "copied" : "failed";
        }
    }

    /// <summary>
    /// How long a paste waits for Ctrl, Alt, Shift and Win to be let go of. Longer than a slow finger; held on purpose, the
    /// text is on the clipboard by then.
    /// </summary>
    private static readonly TimeSpan PasteReleaseWait = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// What a snippet's variables write now (WO-94): the time here, the app's language, and the clipboard's text, read only
    /// if a snippet that goes in holds <c>{clipboard}</c>. Nothing of it is logged; History keeps only what was inserted.
    /// </summary>
    internal static SnippetVariables.Context SnippetVariablesNow(bool readsClipboard = true) =>
        new(SnippetVariables.Moment.Now, Localization.Resolved.RawValue(), () => readsClipboard ? ClipboardSnapshot.ReadText() : null);

    /// <summary>
    /// "Save to Scratchpad when there's nowhere to type": a dictation that went to the clipboard for want of a place to go
    /// is added to today's note too (see <see cref="ScratchpadCapture"/>). Returns whether it was.
    /// </summary>
    private bool SaveToScratchpad(string text, ScratchpadCapture.Outcome outcome)
    {
        if (!ScratchpadCapture.Saves(text, outcome, _settings.SaveToScratchpad)) return false;
        ScratchpadStore.Shared.Capture(text);
        Note($"saved to the Scratchpad ({outcome.RawValue()})");
        return true;
    }

    /// <summary>
    /// Presses the send key that ended the recording in the app the text was just pasted into, under the same conditions as
    /// the paste. Its keys are let go of first: Enter read together with a modifier still held is another key (Shift +
    /// Enter makes a new line in most chat boxes, and the hotkey's Right Alt may still be down), so when they're still held
    /// after a while the text is left unsent rather than sent the wrong way. Returns whether it was pressed.
    /// </summary>
    private async Task<bool> Send(SendKey key, int generation, CancellationToken token)
    {
        if (key.Keys() is not { } keys) return false;
        if (!await HotkeyMonitor.Shared.WaitForRelease(keys, TimeSpan.FromSeconds(2)))
        {
            Note("send key → not sent, its keys are still held");
            return false;
        }
        if (!IsCurrent(generation, token)) return false;
        var sent = await TextInserter.PressEnter(() => IsCurrent(generation, token) && _session.DeliversByPaste && !FocusMoved, keys.Modifiers);
        Note($"send key → {(sent ? "sent" : "not sent, the dictation was cancelled or focus moved")}");
        return sent;
    }

    /// <summary>
    /// The text with its spacing and capitalisation fitted to the text around the cursor (see InsertionJoiner), and where
    /// that was read; null when fitting is off, the field can't be read, or nothing needs changing. History keeps the
    /// cleaned text: this is only how it goes in.
    /// </summary>
    private async Task<(string Text, UIAutomation.CursorContext Context)?> FitToCursor(string text)
    {
        if (!_settings.FitToSurroundingText || await FocusProbe.TextAroundCursor() is not { } context) return null;
        var result = InsertionJoiner.Fit(text, context.Before, context.After, _settings.VocabularyTerms, SpellChecker.IsCommonWord);
        if (result.Changes.Count == 0) return null;
        Note($"fitted to the text around the cursor: {string.Join(", ", result.Changes)}");
        return (result.Text, context);
    }

    /// <summary>
    /// The clean-up of a file being transcribed (see <see cref="FileTranscriber"/>), with the global preferences, which
    /// sends a few parts at a time, on the file client, each part waiting to start while <paramref name="holdWhile"/> says
    /// so (a dictation is under way).
    /// </summary>
    internal Task<SegmentedPolishResult> Polish(string raw, Action<int>? onReceived, CancellationToken token, bool forFile = false,
                                                Func<bool>? holdWhile = null) =>
        Polish(raw, null, null, null, null, onReceived, token, forFile, holdWhile);

    /// <summary>
    /// Cleans up <paramref name="raw"/> with the dictation's preferences (the global ones and its app profile's; null: the
    /// global ones), or translates it into <paramref name="translation"/>, on the main model and the backup alike.
    /// </summary>
    /// <param name="context">The text around the cursor, which goes with every clean-up request (both routes, every part).</param>
    /// <param name="sent">Told when one of them goes out, for the dictation the clean-up is for.</param>
    /// <param name="forFile">
    /// The clean-up of a file being transcribed (see <see cref="FileTranscriber"/>), which sends a few parts at a time, on
    /// the file client, each part waiting to start while <paramref name="holdWhile"/> says so (a dictation is under way). A
    /// dictation's own clean-up sends all of its parts at once.
    /// </param>
    /// <param name="dictatedLineBreaks"><paramref name="raw"/>'s line breaks were said as commands, and are kept (see <see cref="SpokenLayout"/>).</param>
    /// <param name="meter">A redo's, told what each request is billed at (WO-167).</param>
    private async Task<SegmentedPolishResult> Polish(string raw, DictationSettings? dictation, TranslationTarget? translation,
                                                     string? context, ContextSent? sent, Action<int>? onReceived,
                                                     CancellationToken token, bool forFile = false, Func<bool>? holdWhile = null,
                                                     bool dictatedLineBreaks = false, EarlyPolish? early = null,
                                                     RequestMeter? meter = null)
    {
        var (primary, backup) = PolishRoutes(dictation, translation, context, sent, forFile, dictatedLineBreaks);
        return await SegmentedPolish.Run(raw, primary, backup, onReceived, token,
                                         forFile ? FileTranscription.CleanUpConcurrency : null, holdWhile, early, meter);
    }

    /// <summary>The routes <see cref="Polish(string, DictationSettings?, TranslationTarget?, string?, ContextSent?, Action{int}?, CancellationToken, bool, Func{bool}?, bool, EarlyPolish?, RequestMeter?)"/> sends its requests on.</summary>
    private (PolishRoute Primary, PolishRoute? Backup) PolishRoutes(DictationSettings? dictation, TranslationTarget? translation, string? context,
                                                                    ContextSent? sent, bool forFile, bool dictatedLineBreaks)
    {
        if (_settings.PolishEndpoint is not { } endpoint || !_settings.IsConfigured(_settings.PolishProvider))
        {
            throw ApiException.MissingApiKey(_settings.PolishProvider.DisplayName());
        }
        var settings = dictation ?? _settings.GlobalDictationSettings;
        var instructions = settings.ExtraInstructions;
        var primary = Route(endpoint, _settings.PolishModel, instructions, translation, context, sent, forFile,
                            dictatedLineBreaks: dictatedLineBreaks, layout: settings.Layout, spokenLanguage: settings.Language,
                            strength: settings.Strength);
        var backup = _settings.PolishBackupEndpoint is { } backupEndpoint
            ? Route(backupEndpoint, _settings.PolishBackupModel, instructions, translation, context, sent, forFile,
                    dictatedLineBreaks: dictatedLineBreaks, layout: settings.Layout, spokenLanguage: settings.Language,
                    strength: settings.Strength)
            : null;
        return (primary, backup);
    }

    /// <summary>A file's requests go on connections of their own, so a dictation's never wait behind them.</summary>
    private static ApiClient Client(ProviderEndpoint endpoint, bool forFile) => forFile ? ApiClient.ForFiles(endpoint) : new ApiClient(endpoint);

    private PolishRoute Route(ProviderEndpoint endpoint, string model, string instructions, TranslationTarget? translation,
                              string? context = null, ContextSent? sent = null, bool forFile = false, string? selection = null,
                              bool dictatedLineBreaks = false, TextLayout layout = TextLayout.Natural, string spokenLanguage = "",
                              PolishStrength strength = PolishStrength.Standard, bool ask = false)
    {
        model = model.Trim();
        return new PolishRoute(Client(endpoint, forFile), new PolishOptions(
            model,
            _settings.DictationVocabulary,
            instructions,
            endpoint.Id == ProviderId.OpenRouter ? _modelInfo.GetValueOrDefault(model) : null,
            Misheard: _settings.MisheardHints,
            Host: endpoint.Id == ProviderId.OpenRouter ? _settings.OpenRouterHost(model) : null,
            Translation: translation,
            Selection: selection,
            Context: context,
            OnContextSent: sent is null ? null : sent.Mark,
            DictatedLineBreaks: dictatedLineBreaks,
            Layout: layout,
            SpokenLanguage: spokenLanguage,
            Strength: strength,
            Ask: ask));
    }

    /// <summary>
    /// Prices what this run's requests used (the speech-to-text of every chunk sent, and every clean-up answer, used or
    /// not, with the hedge's cancelled requests) and adds it, with the dictation's words once it's finished, to the Home
    /// page totals.
    /// </summary>
    /// <param name="discarded">Clean-ups done ahead of time for a transcript the speaker then went on from.</param>
    /// <param name="sent">
    /// Whether this run's requests carried the text around the cursor, which History notes (never the text); null for a
    /// file's, which never send it.
    /// </param>
    internal void Account(DictationRecord record, TranscriptionPipeline pipeline, SegmentedPolishResult? polished,
                          IReadOnlyList<SegmentedPolishResult> discarded, ContextSent? sent = null)
    {
        // Once per run: Esc while processing counts what was billed so far (see Cancel), and the processing still winding
        // down must not count it again. A transcribed file's runs are the file transcriber's, which counts each once.
        if (!record.IsFile && !_accountedRuns.Add(record.Id))
        {
            if (sent != null) NoteContext(record, sent);
            Note("cost: already counted for this run");
            return;
        }
        Charge(record, pipeline, polished, discarded, sent);
    }

    /// <summary>
    /// What <see cref="Account"/> does, with no check that the run is counted once: for work outside the run under way, a
    /// cancelled recording finishing its transcription in the background (see <see cref="KeepCancelledRecording"/>).
    /// </summary>
    private void Charge(DictationRecord record, TranscriptionPipeline pipeline, SegmentedPolishResult? polished,
                        IReadOnlyList<SegmentedPolishResult> discarded, ContextSent? sent = null)
    {
        if (sent != null) NoteContext(record, sent);
        var prices = PriceStore.Shared;
        var (transcription, unpriced) = CostEstimator.Transcriptions(
            pipeline.Usages(), prices.Price(_settings.SttProvider, _settings.SttModel), _settings.SttProvider == ProviderId.OpenRouter);
        // Chunks the backup speech-to-text route answered are priced with its model.
        var (backupCost, backupUnpriced) = CostEstimator.Transcriptions(
            pipeline.BackupUsages(), prices.Price(_settings.SttBackupProvider, _settings.SttBackupModel),
            _settings.SttBackupProvider == ProviderId.OpenRouter);
        transcription += backupCost;
        unpriced += backupUnpriced;
        var cleanup = 0.0;
        void Add(RequestUsage? usage, ProviderId provider, string model)
        {
            if (usage is null) return;
            var cost = CostEstimator.Chat(usage, prices.Price(provider, model), provider == ProviderId.OpenRouter);
            if (cost is { } c) cleanup += c; else unpriced++;
        }
        var outcomes = polished is null ? discarded : discarded.Append(polished);
        // Every request, used or not: a long dictation's parts asked on their own too, cancelled ones at an estimate.
        foreach (var request in outcomes.SelectMany(o => o.Billed)) Add(request.Usage, request.Provider, request.Model);
        if (transcription + cleanup > 0) record.Cost = (record.Cost ?? 0) + transcription + cleanup;
        Note($"cost: transcription ${transcription:0.######}, clean-up ${cleanup:0.######}, unpriced requests {unpriced}");
        // This month's spend reached part of the monthly limit, or all of it: a reminder once the capsule is free, after
        // the text (or the notice about it). Only a reminder: nothing is held back or cancelled for it.
        if (UsageStore.Shared.Record(record, transcription, cleanup, unpriced) is { } reminder)
        {
            Note($"spending reminder: {reminder.Level.Name()} (${reminder.Spent:0.####} of ${reminder.Limit:0.##} this month)");
            Hud.ShowWhenFree(new HudPhase.Spending(reminder), 4);
        }
    }

    /// <summary>Notes in History that a clean-up request of this run carried the text around the cursor; the text isn't kept.</summary>
    private static void NoteContext(DictationRecord record, ContextSent sent)
    {
        if (!sent.IsSet) return;
        record.Timing ??= new DictationTiming();
        record.Timing.UsedContext = true;
    }

    // MARK: - Action shortcuts

    /// <summary>
    /// An action's shortcut was pressed (see <see cref="ShortcutAction"/>). Only between dictations: while one is under way
    /// its keys do nothing (they're kept from the focused app all the same).
    /// </summary>
    /// <param name="shortcut">The keys that were pressed.</param>
    public void Perform(ShortcutAction action, Hotkey? shortcut)
    {
        if (_session.ActionPressed(action).Count == 0)
        {
            Note($"{action.RawValue()} ignored — a dictation is under way");
            return;
        }
        RunAction(action, shortcut);
    }

    private void RunAction(ShortcutAction action, Hotkey? shortcut)
    {
        switch (action)
        {
            case ShortcutAction.PasteLastDictation:
                PasteLastDictation(shortcut, Win32.GetForegroundWindow());
                break;
            case ShortcutAction.OpenScratchpad:
                ScratchpadWindow.Open();
                break;
            case ShortcutAction.UndoLastInsertion:
                UndoLastInsertion(shortcut);
                break;
            // Held like the hotkey (see HotkeyPressed, AskPressed), never carried out here.
            case ShortcutAction.Dictate:
            case ShortcutAction.Ask:
                break;
        }
    }

    /// <summary>
    /// Puts the newest finished dictation at the cursor again, the way a dictation's text goes in: pasted, with the
    /// clipboard put back afterwards, or left on the clipboard when it can't be. When the newest one failed with its
    /// recording saved, re-sends that instead and pastes the result (see <see cref="LastDictation"/>).
    /// </summary>
    /// <param name="shortcut">
    /// The keys that asked for it, let go of before anything is pasted: Ctrl+V sent while they're held would be read
    /// together with them, as another shortcut altogether. Null from the tray panel, which first has to give focus back
    /// to the app the text goes to.
    /// </param>
    /// <param name="target">
    /// The window the text goes to, only while it's still in front (otherwise the clipboard): the one in front when the
    /// shortcut was pressed, or before the tray panel opened. 0 when that isn't known: then whichever is in front.
    /// </param>
    public void PasteLastDictation(Hotkey? shortcut, nint target)
    {
        if (_session.BeginPasteLast() is not { } id) return;
        _ = Run();

        async Task Run()
        {
            try
            {
                var released = true;
                if (shortcut != null) released = await HotkeyMonitor.Shared.WaitForRelease(shortcut, TimeSpan.FromSeconds(3));
                else await Task.Delay(300);
                await PasteLast(id, target, released);
            }
            catch (Exception error)
            {
                // Nothing is left to undo: no dictation run was started here (a retry has its own last resort, see FailRun),
                // and the session may have moved on to a new dictation meanwhile, which a reset would break.
                AppLog.Debug("session", "paste last dictation failed: " + error);
            }
            finally
            {
                _session.EndPasteLast(id);
            }
        }
    }

    /// <param name="released">False when the shortcut's keys were still held after a while; the text then goes to the clipboard.</param>
    private async Task PasteLast(int id, nint target, bool released)
    {
        // Dropped meanwhile: by Esc, the session locking, or a dictation started while the keys were still held.
        if (!PasteLastIsCurrent(id)) return;
        var records = _history.Records.ToList();
        var entries = records.Select(r => new LastDictation.Entry(
            r.Status.PruningKind(),
            // What went in: with its snippets expanded, as Home, the tray panel and History's Copy have it.
            r.OutputText.Trim().Length > 0,
            // Only a failed one is ever re-sent, so only its recording is looked for on disk.
            r.Status == DictationStatus.Failed && r.HasAudio,
            // A question's answer went in only if the user chose Insert: it's never pasted again.
            r.IsRequest,
            IsFile: r.IsFile)).ToList();
        switch (LastDictation.Choose(entries))
        {
            case LastDictation.Choice.Retry retry:
                Note("paste last dictation → the newest one failed: retried");
                // Its text goes in like a dictation's: only into the target, while it's still in front (see FocusMoved).
                Retry(records[retry.Index], paste: released && !_session.IsLocked, target: target);
                return;
            case LastDictation.Choice.Paste paste:
                var text = records[paste.Index].OutputText;
                if (released) await TextInserter.LeaveMenuMode();
                if (!PasteLastIsCurrent(id)) return;
                // The keys still held, another window in front, or focus on something that can't take text: the clipboard.
                var editable = released && IsInFront(target) && await FocusProbe.FocusedTarget() != FocusProbe.Target.NotEditable;
                if (!PasteLastIsCurrent(id)) return;
                if (!editable)
                {
                    Note("paste last dictation → clipboard");
                    await CopyLast();
                    return;
                }
                var outcome = await TextInserter.Insert(text, _settings.RestoreClipboard, () => PasteLastIsCurrent(id) && IsInFront(target));
                Note($"paste last dictation → {outcome}");
                // Esc, the session locking or a new dictation while it went in: that leaves the HUD and the clipboard alone.
                if (!PasteLastIsCurrent(id)) return;
                switch (outcome)
                {
                    case TextInserter.Outcome.Pasted:
                        NoteInsertion(text);
                        break;
                    case TextInserter.Outcome.NotPasted:
                        Hud.Show(new HudPhase.Copied(), 1.6);
                        break;
                    case TextInserter.Outcome.NotCopied:
                        Hud.Show(CopiedOrNot(false), 4);
                        break;
                    case TextInserter.Outcome.Skipped:
                        // Another window came to the front just as Ctrl+V was due.
                        await CopyLast();
                        break;
                }
                return;

                async Task CopyLast()
                {
                    var copied = await TextInserter.Copy(text, () => PasteLastIsCurrent(id));
                    if (PasteLastIsCurrent(id)) Hud.Show(CopiedOrNot(copied), copied ? 1.6 : 4);
                }
            default:
                Note("paste last dictation → nothing to paste");
                Hud.Show(new HudPhase.Error(L("还没有可以粘贴的听写", "No dictation to paste yet")), 2);
                return;
        }
    }

    /// <summary>Whether the "Paste last dictation" <paramref name="id"/> is still wanted: not dropped, and no dictation under way.</summary>
    private bool PasteLastIsCurrent(int id) => _session.PasteLastIsCurrent(id);

    /// <summary>Whether <paramref name="window"/> is in front (0: it couldn't be told, so there's nothing to check).</summary>
    private static bool IsInFront(nint window) => window == 0 || Win32.GetForegroundWindow() == window;

    // MARK: - Retry / cancel

    /// <summary>
    /// How much of a retried recording goes to the pipeline at a time, with the UI thread free in between: an hour-long
    /// recording handed over in one go would hold it for the whole of its cutting into chunks.
    /// </summary>
    private const int RetryBlockSamples = AudioFormat.SampleRate * 30;

    /// <summary>Re-runs a saved dictation. Chunks that already succeeded are reused; only failed ones are re-sent.</summary>
    /// <param name="target">The window its text is pasted into, only while that window is in front (0: whichever is in front then).</param>
    public void Retry(DictationRecord saved, bool paste, nint target = 0)
    {
        if (State != SessionPhase.Idle) return;
        // Under way by itself, it's the user's now, with the segments it already has.
        var wasRecovering = _recovery?.Id == saved.Id;
        StopRecovery("the user retries");
        if (wasRecovering && _history.Records.FirstOrDefault(r => r.Id == saved.Id) is { } current) saved = current.Copy();
        // A transcribed file is the file transcriber's to run again (History and the tray panel never offer it here): run
        // as a dictation, it would go out on the dictation's connections and be pasted.
        if (saved.IsFile)
        {
            Note("retry → a transcribed file: left to FileTranscriber");
            return;
        }
        // An edit of a selection can't run again without its selection, which isn't kept; run as a dictation, it would
        // paste the instruction.
        if (saved.IsCommand)
        {
            Hud.Show(new HudPhase.Error(L("编辑选中文字的记录不能重试", "An edit of a selection can't be retried")), 3);
            return;
        }
        // Nor a question: its answer is in History, and the selection it may have been about isn't kept.
        if (saved.IsAsk)
        {
            Hud.Show(new HudPhase.Error(L("提问的记录不能重试", "A question can't be retried")), 3);
            return;
        }
        if (SpeechModel.SetupIssue(_settings) is { } issue)
        {
            Hud.Show(new HudPhase.Error(issue.Message), 3);
            return;
        }
        if (!saved.HasAudio)
        {
            Hud.Show(new HudPhase.Error(L("找不到这条记录的录音文件", "The recording for this entry is gone")), 3);
            return;
        }
        var dictation = RetrySettings(saved);
        // A finished entry's text came from the audio in memory and has all of it. A failed one's segments do too, so it may
        // be run again while they're reused; one without text gets what the file has.
        var losesText = saved.IsKeptThroughRetry
                        || (saved.FinalText.Length > 0 && !dictation.ReusesTranscripts(saved.ChunkLayout, saved.ChunkLanguage));
        if (losesText && saved.IsRecordingCutShort)
        {
            Hud.Show(new HudPhase.Error(L("录音没有存完整，无法重试", "The recording is incomplete, so it can't be retried")), 3);
            return;
        }
        _dictationSettings = dictation;
        _pasteTarget = target;
        // Its earlier runs were counted; this one is new. (Only its ID: a run of another record still winding down after
        // Esc must stay counted, or its late Account would count it again.)
        _accountedRuns.Remove(saved.Id);
        // A translation dictation is translated again, into the language it was translated into then.
        _session.Retrying(paste, saved.Translation is null ? RecordingMode.Dictation : RecordingMode.Translate);
        // A custom mode's runs that mode again while it's there (WO-124), and is cleaned up otherwise.
        Hud.Model.Badge = saved.Translation?.Badge ?? (saved.IsCustom && saved.CustomModeName is { } savedName ? CustomModes.Badge(savedName) : null);
        Hud.ShowWorking(dictation.PolishEnabled || saved.Translation != null || saved.IsCustom);
        var processing = new CancellationTokenSource();
        _processing = processing;
        var generation = _session.Generation;
        _ = RunRetry();

        async Task RunRetry()
        {
            try
            {
                // Let the menu close and focus return to the previous app before pasting.
                try { await Task.Delay(300, processing.Token); } catch (OperationCanceledException) { return; }
                await Rerun(saved, dictation, generation, processing.Token);
            }
            catch (Exception error)
            {
                FailRun(_record, error, generation, processing.Token);
            }
        }
    }

    /// <summary>
    /// The settings a saved dictation is run again with: those of the app profile it was made with, while that still exists,
    /// and the global ones otherwise. A website's only right after the dictation itself (WO-209): its record doesn't say it
    /// had any.
    /// </summary>
    private DictationSettings RetrySettings(DictationRecord saved) => _siteDictation is { } last && last.RecordId == saved.Id
        ? last.Settings
        : _settings.DictationSettingsForProfile(saved.ProfileId, saved.Recommendation);

    /// <summary>
    /// Transcribes <paramref name="saved"/> again, for the user's Re-transcribe and, <paramref name="quietly"/>, for
    /// <see cref="Recover"/>: then nobody is waiting, so History alone is told. There the entry stays the failed one it was,
    /// to retry, delete or play, until it has its text.
    /// </summary>
    private async Task Rerun(DictationRecord saved, DictationSettings dictation, int generation, CancellationToken token, bool quietly = false)
    {
        // Read and decoded off the UI thread: an hour's recording is over 100 MB. Whatever stops it (the file gone,
        // locked by an antivirus, unreadable, not a recording) means the same: there's nothing to re-send.
        var audioPath = saved.AudioPath;
        short[]? samples;
        // Locked or out of reach just now: by itself it's tried again later, the attempt counted.
        var isThereStill = false;
        try
        {
            samples = await Task.Run(() => Wav.DecodeSamples(File.ReadAllBytes(audioPath)));
        }
        catch (Exception error)
        {
            isThereStill = error is UnauthorizedAccessException or (IOException and not (FileNotFoundException or DirectoryNotFoundException));
            Note("retry → couldn't read the recording: " + error.Message);
            samples = null;
        }
        // Esc meanwhile: Cancel has reset the session, and History is as it was.
        if (!IsCurrent(generation, token)) return;
        if (samples == null || _history.Records.All(r => r.Id != saved.Id))
        {
            if (quietly && isThereStill) return;
            if (quietly)
            {
                var unreadable = saved.Copy();
                unreadable.Failure = null;
                Save(unreadable, quietly: true);
            }
            else
            {
                Finish(new HudPhase.Error(L("找不到这条记录的录音文件", "The recording for this entry is gone")), 3);
            }
            return;
        }
        // A cancelled recording still being transcribed in the background is this run's now.
        _keptInBackground.Remove(saved.Id);
        var record = saved.Copy();
        if (!quietly)
        {
            record.Status = DictationStatus.Processing;
            record.Error = null;
        }
        record.ProfileId = dictation.ProfileId;
        record.ProfileName = dictation.ProfileName;
        record.Recommendation = dictation.Recommendation?.Id();
        // Saved transcripts are reused by chunk index, so only when the recording is cut into the same chunks again,
        // and transcribed with the same language hint (a profile, or the global setting, may have changed it since).
        var saves = dictation.ReusesTranscripts(saved.ChunkLayout, saved.ChunkLanguage);
        // Chunks recognised on this PC for want of a network go to the provider again, now that it may be reachable.
        var (preset, offlineChunks) = OfflineFallback.Reused(saves ? saved.ChunkTexts : new Dictionary<int, string>(), saved.OnDeviceChunks,
                                                             usesProvider: _settings.SpeechEngine == SpeechEngine.Provider);
        // Saved with the new layout and language, so only transcripts of the new chunks may stay (a quit mid-retry keeps them).
        record.ChunkTexts = new Dictionary<int, string>(preset);
        record.OnDeviceChunks = offlineChunks;
        record.ChunkLayout = Chunker.Layout;
        record.ChunkLanguage = dictation.Language;
        _history.Update(record);
        var before = saved.Copy();
        if (!quietly)
        {
            _record = record;
            _retriedFrom = before;
        }

        // No speculative tail: see MakePipeline.
        var pipeline = MakePipeline(preset, dictation.Language, speculate: false);
        if (!quietly) _pipeline = pipeline;
        else if (_recovery is { } recovery) recovery.Pipeline = pipeline;
        for (var start = 0; start < samples.Length; start += RetryBlockSamples)
        {
            if (start > 0)
            {
                await Task.Yield();
                // Esc meanwhile: Cancel has kept the record and counted what was sent.
                if (!IsCurrent(generation, token)) return;
            }
            pipeline.Append(samples.AsSpan(start, Math.Min(RetryBlockSamples, samples.Length - start)));
        }
        await Process(record, pipeline, generation, dictation, token, before, quietly);
        if (!quietly) FailIfUnfinished(record, generation, token);
    }

    public void Cancel(bool silently)
    {
        var wasRecording = State == SessionPhase.Recording;
        // A question's card waiting for its answer goes with it; a follow-up's puts back the answer it followed (WO-96).
        AskCard.EndWithoutAnswer();
        AppLog.Info("session", $"cancel {_record?.Id ?? "-"} while {(wasRecording ? "recording" : "processing")}");
        _processing?.Cancel();
        _pipeline?.Cancel();
        // Also right after the key was released, while the last of the audio is still coming in: no waiting for it.
        if (IsCapturing) StopCapture();
        _interruption = null;
        if (wasRecording)
        {
            if (_record is { } recording)
            {
                // The entry goes, but what its requests cost was billed all the same (segments transcribed while the speaker
                // went on, a tail transcribed ahead of time, clean-ups started ahead of time): counted first.
                if (_pipeline is { } recordingPipeline) Account(recording, recordingPipeline, null, TakeBilledPolishes(), _contextSent);
                _history.Delete(recording);
            }
        }
        else if (_record is { } record)
        {
            // Cancelled while processing: keep what was transcribed; it can be re-transcribed for a day.
            if (_pipeline is { } pipeline)
            {
                record.ChunkTexts = pipeline.CompletedTranscripts();
                NoteOfflineChunks(record, pipeline);
                if (record.RawText.Length == 0)
                {
                    record.RawText = TranscriptJoiner.Join(record.ChunkTexts.OrderBy(p => p.Key).Select(p => p.Value));
                }
                // Counted before it's saved as cancelled, so the record keeps its cost: the speech-to-text answered, the
                // clean-ups done ahead of time and dropped, and the clean-up, translation or edit answers already in. The
                // processing still winding down then counts none of it again (see Account).
                Account(record, pipeline, null, TakeBilledPolishes(), _contextSent);
            }
            NoteContext(record, _contextSent);
            // Stopped by the user: not sent again by itself either.
            record.Failure = null;
            _history.Update(record.Stopped(_retriedFrom));
        }
        Reset();
        if (silently) Hud.Show(new HudPhase.Hidden());
        else Hud.Show(new HudPhase.Error(L("已取消", "Cancelled")), 1);
    }

    /// <summary>
    /// Quitting mid-recording keeps the dictation instead of deleting it: capture stops, the recording file is closed (so
    /// it's complete) and the record stays in History, where the next launch shows it as interrupted with its audio saved,
    /// ready to retry. Runs as the app exits, so it only does what's quick. A dictation already being processed is
    /// cancelled as before (what was transcribed is kept for a day).
    /// </summary>
    public void StopForQuit()
    {
        if (!IsCapturing || _record is not { } record)
        {
            // Being processed: its record is left as it is, so the next launch shows it interrupted and retryable (as on
            // macOS), rather than cancelled and kept only a day.
            _processing?.Cancel();
            _pipeline?.Cancel();
            return;
        }
        _processing?.Cancel();
        _pipeline?.Cancel();
        StopCapture();
        record.Duration = _counter.Seconds;
        // A retry reuses the segments already transcribed.
        if (_pipeline is { } pipeline)
        {
            record.ChunkTexts = pipeline.CompletedTranscripts();
            NoteOfflineChunks(record, pipeline);
        }
        // An accidental tap isn't worth an entry.
        if (DictationSession.IsAccidental(record.Duration - _preRollSeconds)) _history.Delete(record);
        else _history.Update(record);
        Hud.Show(new HudPhase.Hidden());
    }

    private void Abort(string message)
    {
        var effects = _session.FinishRequested();
        if (effects.Count == 0) return;
        // Keep whatever was captured: process it rather than throwing it away. The capsule says why it ended once the text
        // is in: now, it would go on to "working" at once.
        if (_record is { } record) _interruption = (record.Id, message);
        CarryOut(effects);
    }

    private void Finish(HudPhase phase, double hideAfter)
    {
        Reset();
        Hud.Show(phase, hideAfter);
    }

    private void Reset()
    {
        // A follow-up that ended with no answer, however it ended (too short, nothing heard, a selection too long, a
        // failure): the card it was asked over comes back as it was, with the same conversation (WO-96). After an answer
        // there's nothing held, and this does nothing.
        if (AskCard.Restore()) Note("ask: follow-up ended with no answer — the earlier answer is back");
        DropSpeculativeMode();
        DropSpeculativePolish();
        DropEarlyPolish();
        _session.Ended();
        _preRollSeconds = 0;
        _pipeline = null;
        _record = null;
        _retriedFrom = null;
        _dictationSettings = null;
        _pasteTarget = 0;
        DropSelection();
        _processing = null;
        _polishLedger = null;
        StopCursorContextRead();
        _cursorContext = null;
        _contextSent = new ContextSent();
        DropModeContext();
    }

    // MARK: - Misc

    /// <summary>OpenRouter model metadata, used to turn reasoning off for the clean-up models.</summary>
    public void RefreshModelInfo()
    {
        var usesOpenRouter = _settings.PolishProvider == ProviderId.OpenRouter
            || (_settings.PolishBackupEnabled && _settings.PolishBackupProvider == ProviderId.OpenRouter);
        if (!usesOpenRouter || _settings.Endpoint(ProviderId.OpenRouter) is not { } endpoint) return;
        // The list is every OpenRouter model, whichever one is chosen: typing a model ID, a key at a time, needs no new
        // download. It's fetched again for another address or key, after a failure, or once it's ten minutes old.
        var source = endpoint.BaseUrl.AbsoluteUri + "|" + endpoint.ApiKey;
        if (source == _modelInfoSource
            && (_modelInfoLoading || (_modelInfo.Count > 0 && DateTimeOffset.Now - _modelInfoFetchedAt < TimeSpan.FromMinutes(10)))) return;
        _modelInfoSource = source;
        _modelInfoLoading = true;
        _ = Load();

        async Task Load()
        {
            Dictionary<string, ModelInfo>? map = null;
            try
            {
                var models = await new ApiClient(endpoint).ListModels();
                map = new Dictionary<string, ModelInfo>();
                foreach (var model in models) map.TryAdd(model.Id, model);
            }
            catch
            {
                // Without metadata, reasoning is still excluded from the output; it just isn't switched off.
            }
            if (_modelInfoSource != source) return;
            _modelInfoLoading = false;
            if (map == null) return;
            _modelInfo = map;
            _modelInfoFetchedAt = DateTimeOffset.Now;
        }
    }

    /// <summary>Where <see cref="_modelInfo"/> came from (address and key), when, and whether it's being fetched.</summary>
    private string? _modelInfoSource;
    private DateTimeOffset _modelInfoFetchedAt;
    private bool _modelInfoLoading;

    private void PlaySound(Sounds.Kind kind)
    {
        if (_settings.PlaySounds) Sounds.Play(kind);
    }
}
