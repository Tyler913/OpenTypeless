using System.Diagnostics;
using Microsoft.UI.Dispatching;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.Session;

public abstract record HudPhase
{
    public sealed record Hidden : HudPhase;
    public sealed record Recording : HudPhase;
    /// <summary>
    /// Transcribing and cleaning up: one state, the user doesn't need the details. Dots riding a wave, and a ring round
    /// the ■ button filling as the answers come back (<see cref="HudModel.Progress"/>).
    /// </summary>
    public sealed record Working : HudPhase;
    /// <summary>
    /// Nothing to paste into, so the text went to the clipboard; <c>SavedToScratchpad</c>: it was added to the
    /// Scratchpad too (see <see cref="ScratchpadCapture"/>).
    /// </summary>
    public sealed record Copied(bool SavedToScratchpad = false) : HudPhase;
    /// <summary>New words were learned from the user's fixes to the last dictation.</summary>
    public sealed record Learned(string Terms) : HudPhase;
    /// <summary>The answer to a question about the selection (see <see cref="SelectionCommand.Reply"/>), also on the clipboard.</summary>
    public sealed record Answer(string Text) : HudPhase;
    /// <summary>This month's spend has reached a share of the monthly limit, or the limit (see <see cref="SpendLimit"/>).</summary>
    public sealed record Spending(SpendReminder Reminder) : HudPhase;
    /// <summary>How many dictations that had failed were transcribed by themselves (see <see cref="AutoRetry"/>): their text is in History.</summary>
    public sealed record Recovered(int Count) : HudPhase;
    /// <summary>
    /// What may be wrong with a mode's answer that went in (WO-205, <see cref="ModeAnswerCheck"/>). A click opens History on
    /// the dictation <c>Record</c>, its comparison open (WO-219).
    /// </summary>
    public sealed record Check(string Note, string Record) : HudPhase;
    public sealed record Error(string Message) : HudPhase;
}

/// <summary>What the recording capsule shows. UI-thread only.</summary>
public sealed class HudModel
{
    public event Action? PhaseChanged;
    public event Action? LevelsChanged;
    public event Action? PreviewChanged;
    public event Action? BadgeChanged;
    public event Action? SilentDeviceChanged;
    /// <summary>Raised when <see cref="Finishing"/> or <see cref="EndsSoon"/> changes.</summary>
    public event Action? FinishingChanged;
    /// <summary>The capsule's ✕, and its ■ while the text is on its way: the same as Esc.</summary>
    public event Action? CancelRequested;
    /// <summary>The capsule's ↑: ends the recording as letting go of the key would.</summary>
    public event Action? FinishRequested;
    /// <summary>The "No sound" line's Change: opens General › Microphone.</summary>
    public event Action? ChangeMicrophoneRequested;
    /// <summary>The check's note clicked (WO-219): opens History on the dictation.</summary>
    public event Action<string>? ShowCheckRequested;

    public void RequestCancel() => CancelRequested?.Invoke();
    public void RequestFinish() => FinishRequested?.Invoke();
    public void RequestChangeMicrophone() => ChangeMicrophoneRequested?.Invoke();
    public void RequestShowCheck(string record) => ShowCheckRequested?.Invoke(record);

    private string? _silentDevice;
    /// <summary>
    /// The input a recording has heard nothing from, by name ("" when it has none), while the capsule's extra line says
    /// so ("No sound from … · Change", see <see cref="NoSoundWatch"/>); null otherwise.
    /// </summary>
    public string? SilentDevice
    {
        get => _silentDevice;
        private set
        {
            if (_silentDevice == value) return;
            _silentDevice = value;
            SilentDeviceChanged?.Invoke();
        }
    }

    /// <summary>"No sound from {device}" ("" for an input without a name). The same texts as macOS.</summary>
    public static string NoSound(string device)
    {
        if (device.Length == 0) return L("麦克风没有声音", "No sound from the microphone");
        var name = NoSoundWatch.DisplayName(device);
        return L($"{name} 没有声音", $"No sound from {name}");
    }

    private NoSoundWatch _soundWatch = new();
    private readonly Stopwatch _soundClock = new();
    /// <summary>The name of the input the recording runs on, asked only when the line shows; null while no recording is watched.</summary>
    private Func<string>? _watchedDevice;
    private DispatcherQueueTimer? _soundCheck;

    /// <summary>
    /// A recording started on the input <paramref name="device"/> names: from now on the capsule says so when nothing is
    /// heard from it for <see cref="NoSoundWatch.Wait"/> seconds. Checked by the clock too, for an input that delivers
    /// nothing at all.
    /// </summary>
    public void WatchSound(Func<string> device)
    {
        _soundWatch = new NoSoundWatch();
        _soundClock.Restart();
        _watchedDevice = device;
        SilentDevice = null;
        _soundCheck ??= CreateSoundCheck();
        _soundCheck?.Stop();
        _soundCheck?.Start();
    }

    private DispatcherQueueTimer? CreateSoundCheck()
    {
        if (DispatcherQueue.GetForCurrentThread() is not { } queue) return null;
        var timer = queue.CreateTimer();
        timer.IsRepeating = false;
        timer.Interval = TimeSpan.FromSeconds(NoSoundWatch.Wait + 0.05);
        timer.Tick += (_, _) => CheckSound(null);
        return timer;
    }

    /// <summary>The recording is over (or never was): no more "No sound".</summary>
    public void StopWatchingSound()
    {
        _soundCheck?.Stop();
        var watched = _watchedDevice != null;
        _watchedDevice = null;
        if (SilentDevice == null) return;
        SilentDevice = null;
        if (watched) AppLog.Info("hud", "no-sound notice cleared: recording ended");
    }

    private void CheckSound(float? level)
    {
        if (_watchedDevice is not { } deviceName) return;
        switch (_soundWatch.Update(level, _soundClock.Elapsed.TotalSeconds))
        {
            case NoSoundWatch.Change.Shown:
                var device = deviceName();
                SilentDevice = device;
                AppLog.Info("hud", $"no-sound notice shown: nothing from {(device.Length == 0 ? "the input" : device)} for {(int)NoSoundWatch.Wait}s");
                break;
            case NoSoundWatch.Change.Cleared:
                SilentDevice = null;
                AppLog.Info("hud", "no-sound notice cleared: sound arrived");
                break;
        }
    }

    /// <summary>For the UI snapshots: the "No sound" line as it shows.</summary>
    internal void ShowSilentDevice(string device) => SilentDevice = device;

    /// <summary>"Finishing…", the line the capsule shows in the last second of a hands-free pause. The same text as macOS.</summary>
    public static string FinishingText => L("即将结束…", "Finishing…");

    /// <summary>
    /// The last second of a hands-free pause (WO-115, see <see cref="SilenceStop"/>): how far the closing ring round ↑ has
    /// got (0…1) while the line above (or below) the capsule says "Finishing…"; null otherwise, and the capsule is as it
    /// always was. Set through <see cref="ShowFinishing"/>.
    /// </summary>
    public double? Finishing { get; private set; }

    /// <summary>The closing ring at <paramref name="ring"/> (0…1) with "Finishing…", or (null) neither: speaking again, or the recording is over.</summary>
    public void ShowFinishing(double? ring)
    {
        double? value = ring is { } progress ? Math.Clamp(progress, 0, 1) : null;
        if (Finishing == value) return;
        Finishing = value;
        FinishingChanged?.Invoke();
    }

    /// <summary>The recording is about to reach its longest (see <see cref="RecordingLimit"/>): the same line says "1 minute left" for a moment.</summary>
    public bool EndsSoon { get; private set; }

    /// <summary>"1 minute left". The same text as macOS.</summary>
    public static string EndsSoonText => L("还能录 1 分钟", "1 minute left");

    /// <summary>"1 minute left", shown or taken away.</summary>
    public void ShowEndsSoon(bool shown)
    {
        if (EndsSoon == shown) return;
        EndsSoon = shown;
        FinishingChanged?.Invoke();
    }

    private string? _badge;
    /// <summary>The mode the dictation is in, when it isn't plain dictation ("→ EN" for a translation into English).</summary>
    public string? Badge
    {
        get => _badge;
        set
        {
            if (_badge == value) return;
            _badge = value;
            BadgeChanged?.Invoke();
        }
    }

    private string _preview = "";
    /// <summary>Live preview of what's being said (empty when it's off or hasn't heard anything yet).</summary>
    public string Preview
    {
        get => _preview;
        set
        {
            if (_preview == value) return;
            _preview = value;
            PreviewChanged?.Invoke();
        }
    }

    private HudPhase _phase = new HudPhase.Hidden();
    public HudPhase Phase
    {
        get => _phase;
        set
        {
            if (_phase == value) return;
            _phase = value;
            PhaseChanged?.Invoke();
        }
    }

    /// <summary>Where the processing ring stands; the capsule advances it on every frame while working.</summary>
    public ProcessingProgress Progress { get; private set; } = new(polishes: true);

    /// <summary>Empties the processing ring for a new dictation.</summary>
    public void StartProgress(bool polishes) => Progress = new ProcessingProgress(polishes);

    public float[] Levels { get; private set; } = new float[18];

    public void Push(float level)
    {
        // Perceptual scaling so normal speech fills the bars.
        var scaled = Math.Min(1f, MathF.Sqrt(level) * 3.2f);
        Array.Copy(Levels, 1, Levels, 0, Levels.Length - 1);
        Levels[^1] = scaled;
        LevelsChanged?.Invoke();
        CheckSound(level);
    }

    public void ResetLevels()
    {
        Levels = new float[Levels.Length];
        LevelsChanged?.Invoke();
    }

    public void SetLevels(float[] levels)
    {
        Levels = levels;
        LevelsChanged?.Invoke();
    }

    /// <summary>How much each bar of the waveform shrinks with its distance from the middle one.</summary>
    private static readonly float[] WaveformTaper = [1f, 0.86f, 0.72f, 0.58f, 0.46f];

    /// <summary>
    /// The capsule's 9 waveform bars (0…1) from the recent levels: the newest level in the middle and
    /// older ones further out on both sides, so speech ripples outwards, tapering towards the ends. The right side runs
    /// half a step behind the left (each bar the mean of two levels), so the two sides don't mirror each other. The same
    /// as the macOS capsule.
    /// </summary>
    public static float[] Waveform(float[] levels)
    {
        var middle = WaveformTaper.Length - 1;
        float Level(int age) => age < levels.Length ? levels[levels.Length - 1 - age] : 0;
        var bars = new float[2 * middle + 1];
        for (var i = 0; i < bars.Length; i++)
        {
            var distance = Math.Abs(i - middle);
            var level = i <= middle ? Level(distance) : (Level(distance) + Level(distance + 1)) / 2;
            bars[i] = level * WaveformTaper[distance];
        }
        return bars;
    }
}
