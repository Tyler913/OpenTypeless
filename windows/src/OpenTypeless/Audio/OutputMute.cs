using System.Runtime.InteropServices;
using OpenTypeless.Services;
using TypelessCore;
using Windows.Media.Control;

namespace OpenTypeless.Audio;

/// <summary>
/// Quietens other apps while recording (General › While recording › Other audio, see <see cref="OtherAudio"/>), so music
/// or a video doesn't play on over the dictation, and puts the sound back afterwards. Lower turns the default output
/// down to 30 % of its volume and Mute mutes it (every endpoint has a mute, in software where the hardware has none);
/// Pause pauses each app that's playing through Windows' media controls (the ones the volume flyout shows: Spotify,
/// browsers' video and audio, the Media Player) and resumes only those. Only what this changed is undone: an output that
/// was already muted stays muted, a volume the speaker changed while recording stays as they set it, and an app they
/// paused or played themselves meanwhile is left alone. UI thread only (the media controls are asked on the thread pool).
/// </summary>
public sealed class OutputMute
{
    /// <summary>Whether this platform can pause what's playing (Windows' media controls; macOS can't, see its OutputMute).</summary>
    public const bool CanPause = true;

    /// <summary>
    /// What was changed on which outputs, kept until it's undone (see <see cref="OutputChanges"/>), so neither a crash
    /// mid-recording nor headphones switched off during one leaves an output silent or quiet.
    /// </summary>
    private static string MarkerPath => Path.Combine(AppPaths.Support, "muted-output.txt");

    private static readonly Guid IID_IAudioEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");

    /// <summary>The media apps being resumed, so quitting right after a recording can wait a moment for them.</summary>
    private static Task? s_resuming;

    private CancellationTokenSource? _pending;
    /// <summary>The output the recording under way has changed: put back when that ends, not when a device comes or goes.</summary>
    private static string? s_running;
    /// <summary>A look at the outputs that came back is due (see <see cref="DevicesChanged"/>).</summary>
    private bool _settling;
    /// <summary>The pause under way or done: the apps it paused, to resume.</summary>
    private Task<List<GlobalSystemMediaTransportControlsSession>>? _pausing;

    /// <summary>
    /// Lowers, mutes or pauses after <paramref name="delay"/> (so the start sound isn't cut off), unless <see cref="Restore"/>
    /// comes first. Keep playing does nothing.
    /// </summary>
    public void Start(OtherAudio choice, TimeSpan delay)
    {
        _pending?.Cancel();
        _pending = null;
        choice = choice.Available(CanPause);
        if (choice == OtherAudio.KeepPlaying) return;
        var pending = new CancellationTokenSource();
        _pending = pending;
        if (choice == OtherAudio.Pause)
        {
            var token = pending.Token;
            _pausing = Task.Run(() => PauseLater(delay, token));
            return;
        }
        _ = ChangeLater();

        async Task ChangeLater()
        {
            try { await Task.Delay(delay, pending.Token); } catch (OperationCanceledException) { return; }
            if (choice == OtherAudio.Lower) LowerNow(); else MuteNow();
        }
    }

    /// <summary>Puts the sound back: once, however the recording ended (a second call finds nothing left to undo).</summary>
    public void Restore()
    {
        _pending?.Cancel();
        _pending = null;
        s_running = null;
        Undo();
        if (_pausing is { } pausing)
        {
            _pausing = null;
            s_resuming = Task.Run(() => Resume(pausing));
        }
    }

    /// <summary>
    /// Turns the output back up or on where a crash or a forced shutdown left it lowered or muted. Called at launch, and
    /// when quitting, where it also gives the apps being resumed a moment (a pause isn't kept across a crash: resuming
    /// music at the next launch would be a surprise).
    /// </summary>
    public static void RestoreLeftover()
    {
        s_running = null;
        Undo();
        try { s_resuming?.Wait(TimeSpan.FromSeconds(1)); }
        catch (AggregateException) { }
    }

    /// <summary>
    /// A device was connected or disconnected: an output that went away while it was muted or lowered is put back once
    /// it's there again. A moment later, since a Bluetooth output sets its own volume as it connects.
    /// </summary>
    public void DevicesChanged()
    {
        if (_settling || Saved().All(change => change.DeviceId == s_running)) return;
        _settling = true;
        _ = Settle();

        async Task Settle()
        {
            await Task.Delay(TimeSpan.FromSeconds(1));
            _settling = false;
            Undo();
        }
    }

    // MARK: Pause

    /// <summary>Waits out <paramref name="delay"/>, then pauses every app that's playing; the ones it paused.</summary>
    private static async Task<List<GlobalSystemMediaTransportControlsSession>> PauseLater(TimeSpan delay, CancellationToken token)
    {
        var paused = new List<GlobalSystemMediaTransportControlsSession>();
        try { await Task.Delay(delay, token); } catch (OperationCanceledException) { return paused; }
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            foreach (var session in manager.GetSessions())
            {
                try
                {
                    var playback = session.GetPlaybackInfo();
                    if (playback.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                        || !playback.Controls.IsPauseEnabled) continue;
                    if (await session.TryPauseAsync()) paused.Add(session);
                }
                catch (Exception failure)
                {
                    // That app closed meanwhile, or doesn't answer: the others still pause.
                    AppLog.Debug("audio", "couldn't pause an app: " + failure.Message);
                }
            }
        }
        catch (Exception error)
        {
            AppLog.Debug("audio", "couldn't reach the media controls: " + error.Message);
        }
        if (paused.Count > 0) AppLog.Debug("audio", $"paused {paused.Count} app(s)");
        return paused;
    }

    /// <summary>How long a paused app may take to say it's paused before it's left alone (round 13c SF-2).</summary>
    private static readonly TimeSpan PauseSettle = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Resumes what <paramref name="pausing"/> paused, once it's done, unless the speaker played or stopped it meanwhile.
    /// An app that agreed to pause may not have switched yet when a short recording ends (still Playing or Changing):
    /// it's given up to <see cref="PauseSettle"/> in all, asked every 100 ms, and resumed only once it reads Paused.
    /// </summary>
    private static async Task Resume(Task<List<GlobalSystemMediaTransportControlsSession>> pausing)
    {
        var settle = System.Diagnostics.Stopwatch.StartNew();
        foreach (var session in await pausing)
        {
            try
            {
                var playback = session.GetPlaybackInfo();
                while (playback.PlaybackStatus is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                           or GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing
                       && settle.Elapsed < PauseSettle)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100));
                    playback = session.GetPlaybackInfo();
                }
                if (playback.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused
                    || !playback.Controls.IsPlayEnabled) continue;
                await session.TryPlayAsync();
            }
            catch (Exception error)
            {
                AppLog.Debug("audio", "couldn't resume an app: " + error.Message);
            }
        }
    }

    // MARK: Lower and mute

    private static void MuteNow()
    {
        Undo();
        WithEndpoint(null, (id, volume) =>
        {
            if (IsChanged(id) || volume.GetMute(out var muted) < 0 || muted) return false;
            Save(new OutputChange(id));
            return volume.SetMute(true, 0) >= 0;
        });
    }

    private static void LowerNow()
    {
        Undo();
        WithEndpoint(null, (id, volume) =>
        {
            // Muted already, or silent: there's nothing to lower.
            if (IsChanged(id) || volume.GetMute(out var muted) < 0 || muted) return false;
            if (volume.GetMasterVolumeLevelScalar(out var level) < 0 || level <= 0) return false;
            var lowered = OtherAudios.Lowered(level);
            Save(new OutputChange(id, level, lowered));
            volume.SetMasterVolumeLevelScalar(lowered, 0);
            // What the output really took: one with coarse steps reads back another volume, and comparing with the
            // computed one would never restore it (round 13c SF-1).
            if (volume.GetMasterVolumeLevelScalar(out var taken) >= 0 && taken != lowered) Save(new OutputChange(id, level, taken));
            return true;
        });
    }

    /// <summary>Whether the output has a change left: this recording's, or one that couldn't be undone just now either.</summary>
    private static bool IsChanged(string id) => Saved().Any(change => change.DeviceId == id);

    /// <summary>What's still to be undone.</summary>
    private static IReadOnlyList<OutputChange> Saved()
    {
        try
        {
            if (File.Exists(MarkerPath)) return OutputChanges.Parse(File.ReadAllText(MarkerPath));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            AppLog.Debug("audio", "couldn't read what was muted: " + error.Message);
        }
        return Array.Empty<OutputChange>();
    }

    /// <summary>
    /// Written before the change is made: if the app dies in between, unmuting an output that never got muted is harmless.
    /// Throws when it can't be (see <see cref="WithEndpoint"/>), and nothing is changed then.
    /// </summary>
    private static void Save(OutputChange change)
    {
        File.WriteAllText(MarkerPath, OutputChanges.Format(OutputChanges.Adding(change, Saved())));
        s_running = change.DeviceId;
    }

    private static void Undo()
    {
        var list = Saved();
        if (list.Count == 0) return;
        var left = OutputChanges.Undoing(list, s_running, UndoOne);
        if (left.Any(change => change.DeviceId != s_running))
        {
            AppLog.Info("audio", "an output that was muted or lowered isn't there: put back once it is");
        }
        if (left.Count == list.Count) return;
        try
        {
            // What was undone is crossed off only now: a crash in between undoes it again, which is harmless.
            if (left.Count == 0) File.Delete(MarkerPath);
            else File.WriteAllText(MarkerPath, OutputChanges.Format(left));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            AppLog.Debug("audio", "couldn't note what was put back: " + error.Message);
        }
    }

    /// <summary>Undoes one change. False when it couldn't be: the output isn't there, or doesn't take it.</summary>
    private static bool UndoOne(OutputChange change) => WithEndpoint(change.DeviceId, (_, volume) =>
    {
        if (change is not { Volume: { } original, Lowered: { } lowered }) return volume.SetMute(false, 0) >= 0;
        if (volume.GetMasterVolumeLevelScalar(out var current) < 0) return false;
        // Turned up or down while recording: the speaker's own setting stays.
        return !OtherAudios.IsStillLowered(current, lowered) || volume.SetMasterVolumeLevelScalar(original, 0) >= 0;
    });

    /// <summary>
    /// Runs <paramref name="action"/> on an output's volume control: the one with this ID, or the default output. What it
    /// answers; false when there's no such output.
    /// </summary>
    private static bool WithEndpoint(string? id, Func<string, IAudioEndpointVolume, bool> action)
    {
        AudioRecorder.IMMDeviceEnumerator? enumerator = null;
        AudioRecorder.IMMDevice? device = null;
        object? volume = null;
        try
        {
            enumerator = (AudioRecorder.IMMDeviceEnumerator)new AudioRecorder.MMDeviceEnumeratorComObject();
            var found = id == null
                ? enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out device)
                : enumerator.GetDevice(id, out device);
            if (found < 0 || device == null || device.GetId(out var deviceId) < 0) return false;
            var iid = IID_IAudioEndpointVolume;
            if (device.Activate(ref iid, 23 /* CLSCTX_ALL */, 0, out volume) < 0) return false;
            return action(deviceId, (IAudioEndpointVolume)volume);
        }
        catch (Exception error) when (error is COMException or InvalidCastException or IOException or UnauthorizedAccessException)
        {
            AppLog.Debug("audio", "couldn't change the output's mute: " + error.Message);
            return false;
        }
        finally
        {
            if (volume != null) Marshal.ReleaseComObject(volume);
            if (device != null) Marshal.ReleaseComObject(device);
            if (enumerator != null) Marshal.ReleaseComObject(enumerator);
        }
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(nint notify);
        [PreserveSig] int UnregisterControlChangeNotify(nint notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDB, nint eventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, nint eventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDB);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDB, nint eventContext);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, nint eventContext);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDB);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, nint eventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
