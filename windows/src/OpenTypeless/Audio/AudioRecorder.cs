using System.Runtime.InteropServices;
using TypelessCore;
using OpenTypeless.Services;

namespace OpenTypeless.Audio;

/// <summary>An audio input, remembered by its endpoint ID.</summary>
/// <param name="IsVirtual">A software device (a root-enumerated driver such as a virtual cable), not a real mic.</param>
public sealed record MicrophoneInfo(string Id, string Name, bool IsVirtual)
{
    public string Label => IsVirtual ? Name + L("（虚拟）", " (virtual)") : Name;
    /// <summary>What it's attached by ("usb", "bthhfenum", "hdaudio", "root" for a virtual one), for the log, which never has its name.</summary>
    public string Bus { get; init; } = "";
}

/// <summary>
/// Captures the chosen microphone (or the default one) and delivers 16 kHz mono Int16 samples, using WASAPI shared mode with the
/// system resampler (<c>AUTOCONVERTPCM</c>) so no conversion code runs in the app.
///
/// Capture runs on its own thread. If the default input changes mid-recording (a headset connects) or the device
/// disappears, the stream is reopened on the new default device so a long dictation keeps going, like the
/// macOS engine rebuild on a route change. When no device can be opened even after a few tries, capture ends and
/// <see cref="OnFailure"/> says so.
/// </summary>
public sealed class AudioRecorder
{
    /// <summary>Called on the capture thread, in order.</summary>
    public Action<short[]>? OnSamples;
    /// <summary>Called on the capture thread with the RMS (0…1) of each delivered block.</summary>
    public Action<float>? OnLevel;
    /// <summary>
    /// Called on the capture thread when capture fails irrecoverably. <see cref="IsRecording"/> is false by then, so the
    /// next <see cref="Start"/> opens the microphone afresh.
    /// </summary>
    public Action<Exception>? OnFailure;

    private volatile bool _isRecording;
    public bool IsRecording => _isRecording;

    /// <summary>The input to use, by endpoint ID; null means the default input.</summary>
    public string? DeviceId { get; set; }

    /// <summary>
    /// What stands in for <see cref="DeviceId"/> while it isn't active, newest first (see <see cref="MicrophoneChoice"/>);
    /// with none of these active either, the default input.
    /// </summary>
    public IReadOnlyList<string> StandInIds { get; set; } = Array.Empty<string>();

    private volatile string? _openedDeviceId;
    /// <summary>The input the stream was last opened on; null when Windows didn't say.</summary>
    public string? OpenedDeviceId => _openedDeviceId;

    private Thread? _thread;
    private volatile CaptureContext? _capture;

    /// <summary>
    /// One start's stop and reopen flags and wake event, handed to its capture thread. Each start gets its own, so a
    /// thread left behind by a start that timed out can't be revived by the next one (two threads would capture).
    /// </summary>
    private sealed class CaptureContext
    {
        public readonly AutoResetEvent Wake = new(false);
        public volatile bool StopRequested;
        public volatile bool ReopenRequested;
        /// <summary>When the stop was asked for (<see cref="Environment.TickCount64"/>): its time limit covers all of it.</summary>
        public long StopBegan;
        /// <summary>Everything captured has been handed over; only the device is left to close.</summary>
        public readonly TaskCompletionSource Delivered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>How long a stop may take, in milliseconds.</summary>
    private const long StopTimeout = 2000;

    /// <summary>The dictation whose audio is watched (see <see cref="BeginWatch"/>), by number; 0 for none.</summary>
    private volatile int _watching;
    private int _watches;
    /// <summary>Whether that dictation, ending now, lacks some of what was said (<see cref="CaptureWatch.MissesSome"/>).</summary>
    private volatile bool _incomplete;

    /// <summary>Tries after the first failed reopen: right after an unplug the next device is often not ready yet.</summary>
    private const int ReopenRetries = 3;

    public sealed class RecorderException(string message) : Exception(message);

    /// <summary>Opens the device and starts capturing; throws if the microphone can't be opened.</summary>
    public void Start()
    {
        if (IsRecording) return;
        // A capture that ended on its own (see CaptureLoop) still has its thread and event to clean up.
        Stop();
        var capture = new CaptureContext();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                CaptureLoop(capture, started);
            }
            finally
            {
                // However it ended, nothing more comes.
                capture.Delivered.TrySetResult();
                // What capturing costs, for the measurements (SoakMeasure): a GetThreadTimes as the thread ends.
                ThreadCpu.CaptureEnded();
            }
        }) { IsBackground = true, Name = "OpenTypeless capture", Priority = ThreadPriority.AboveNormal };
        thread.SetApartmentState(ApartmentState.MTA);
        _capture = capture;
        _thread = thread;
        thread.Start();
        var begun = Environment.TickCount64;
        try
        {
            bool opened;
            using (AppLog.During("audio.start")) opened = started.Task.Wait(TimeSpan.FromSeconds(5));
            if (!opened)
            {
                AppLog.Info("audio", "start not answering after 5000 ms: gave up on it");
                throw new RecorderException(L("打开麦克风超时", "Timed out opening the microphone"));
            }
        }
        catch (AggregateException e) when (e.InnerException != null)
        {
            AppLog.Info("audio", $"start failed: {e.InnerException.GetType().Name}");
            Stop();
            throw e.InnerException;
        }
        catch
        {
            // Timed out: the thread is left to finish on its own, with its own context, once the device answers. Seeing
            // the start given up, it stops without delivering anything.
            started.TrySetCanceled();
            capture.StopRequested = true;
            capture.Wake.Set();
            _thread = null;
            _capture = null;
            throw;
        }
        _isRecording = true;
        AppLog.Info("audio", $"started in {Environment.TickCount64 - begun} ms, "
            + (DeviceId is not { } chosenId ? "default input"
               : OpenedDeviceId is not { } openedId || openedId == chosenId ? "chosen input"
               : StandInIds.Contains(openedId) ? "chosen input missing, one chosen before" : "chosen input missing, default"));
    }

    /// <summary>
    /// The first half of <see cref="Stop"/>: everything captured so far has been delivered through <see cref="OnSamples"/>
    /// on return, while the device is still closing (a Bluetooth one can take a moment), so the last of the audio can be
    /// sent before that's waited for. <see cref="Stop"/> must follow.
    /// </summary>
    public void DeliverRest()
    {
        _isRecording = false;
        if (_thread is null || _capture is not { } capture) return;
        AskToStop(capture);
        using (AppLog.During("audio.stop")) capture.Delivered.Task.Wait(TimeSpan.FromMilliseconds(StopTimeout));
    }

    private static void AskToStop(CaptureContext capture)
    {
        if (!capture.StopRequested)
        {
            capture.StopBegan = Environment.TickCount64;
            capture.StopRequested = true;
        }
        capture.Wake.Set();
    }

    /// <summary>
    /// Stops capturing. Everything captured so far has been delivered through <see cref="OnSamples"/> on return. Also
    /// cleans up after a capture that ended on its own.
    /// </summary>
    public void Stop()
    {
        _isRecording = false;
        if (_thread is not { } thread || _capture is not { } capture) return;
        AskToStop(capture);
        var left = Math.Max(0, StopTimeout - (Environment.TickCount64 - capture.StopBegan));
        // A thread that doesn't finish in time may still use its event: it isn't disposed under it.
        bool joined;
        using (AppLog.During("audio.stop")) joined = thread.Join(TimeSpan.FromMilliseconds(left));
        if (joined) capture.Wake.Dispose();
        else AppLog.Info("audio", "stop not answering after 2000 ms: left to finish on its own");
        _thread = null;
        _capture = null;
    }

    /// <summary>
    /// A dictation records from now on: whether the microphone delivers what it should is looked at twice a second until
    /// <see cref="EndWatch"/> (see <see cref="CaptureWatch"/>), and a microphone that doesn't is opened again, once.
    /// </summary>
    public void BeginWatch()
    {
        _incomplete = false;
        _watching = ++_watches;
    }

    /// <summary>The dictation has its audio. True when the microphone dropped some of it and opening it again hadn't helped by now.</summary>
    public bool EndWatch()
    {
        _watching = 0;
        return _incomplete;
    }

    /// <summary>What the capture thread keeps for the watch. It looks from the thread's own loop, so nothing wakes for it.</summary>
    private sealed class Watcher(AudioRecorder owner)
    {
        private const double Every = 0.5;
        private int _number;
        private CaptureWatch? _watch;
        private long _samples;
        private double? _lastBlock;
        private double _next;

        private static double Now => Environment.TickCount64 / 1000.0;

        public void Heard(int samples)
        {
            if (samples <= 0) return;
            _samples += samples;
            _lastBlock = Now;
            // The microphone opened again delivers.
            if (_watch is { Reopened: true } watch && !watch.MissesSome(_lastBlock) && owner._watching == _number) owner._incomplete = false;
        }

        public void Reopened() => _watch?.Restart(Now);

        /// <summary>Whether the microphone is to be opened again.</summary>
        public bool AsksToReopen()
        {
            var now = Now;
            var number = owner._watching;
            if (number != _number)
            {
                _number = number;
                _watch = number == 0 ? null : new CaptureWatch(now);
                _next = now + Every;
            }
            if (_watch is not { } watch || now < _next) return false;
            _next = now + Every;
            switch (watch.Check(now, _samples, _lastBlock))
            {
                case CaptureWatch.Verdict.Reopen:
                    AppLog.Info("audio", "the microphone isn't delivering what it should: opening it again");
                    if (owner._watching == number) owner._incomplete = true;
                    return true;
                case CaptureWatch.Verdict.Incomplete:
                    AppLog.Info("audio", "the microphone still isn't delivering what it should");
                    if (owner._watching == number) owner._incomplete = true;
                    return false;
                default:
                    return false;
            }
        }
    }

    private void CaptureLoop(CaptureContext capture, TaskCompletionSource started)
    {
        // Developer aid: OPENTYPELESS_TEST_AUDIO=<16 kHz mono WAV> replaces the microphone with that file, streamed
        // in real time, so the whole app can be tested end to end on machines without a usable microphone.
        if (Environment.GetEnvironmentVariable("OPENTYPELESS_TEST_AUDIO") is { Length: > 0 } testAudio)
        {
            PlayTestAudio(testAudio, capture, started);
            return;
        }
        IMMDeviceEnumerator enumerator;
        var notifications = new DeviceNotifications(this);
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            enumerator.RegisterEndpointNotificationCallback(notifications);
        }
        catch (Exception error)
        {
            // No audio service to ask: the start fails and says so. Uncaught on this thread, it would end the app.
            started.TrySetException(error);
            return;
        }
        var pending = new List<short>(2048);
        var watcher = new Watcher(this);
        try
        {
            var first = true;
            while (!capture.StopRequested)
            {
                Stream? stream;
                // Before opening, not after: a change that comes meanwhile is looked at below.
                capture.ReopenRequested = false;
                try
                {
                    stream = first ? Stream.Open(enumerator, capture.Wake, DeviceId, StandInIds) : Reopen(enumerator, capture);
                }
                catch (Exception error)
                {
                    if (first)
                    {
                        started.TrySetException(error);
                        return;
                    }
                    if (capture.StopRequested) break;
                    // No device to go on with. Not recording any more, said before the failure is reported: a warm
                    // microphone left "recording" here would make every later dictation record nothing.
                    if (ReferenceEquals(_capture, capture)) _isRecording = false;
                    Flush(pending);
                    OnFailure?.Invoke(error);
                    return;
                }
                if (stream == null) break; // stopped while waiting to retry
                if (ReferenceEquals(_capture, capture)) _openedDeviceId = stream.Id;
                if (first && !started.TrySetResult())
                {
                    // Start gave up waiting (it timed out) and may have started another capture since.
                    stream.Dispose();
                    return;
                }
                if (!first) watcher.Reopened();
                first = false;

                try
                {
                    while (!capture.StopRequested)
                    {
                        capture.Wake.WaitOne(100);
                        var held = pending.Count;
                        stream.Drain(pending);
                        watcher.Heard(pending.Count - held);
                        // ~40 ms blocks: small enough for a lively level meter, like the macOS tap size.
                        if (pending.Count >= 640) Flush(pending);
                        if (capture.ReopenRequested)
                        {
                            capture.ReopenRequested = false;
                            // Only when another input is to be recorded from now. Opening one can itself bring a notice
                            // (a headset's microphone coming up), and opening again for each would never end (macOS: see
                            // CaptureRestartPolicy). The open one going away ends the loop by itself, in Drain.
                            if (Stream.Target(enumerator, DeviceId, StandInIds) is { } target && target != stream.Id)
                            {
                                AppLog.Info("audio", "the input changed: opening the new one");
                                break;
                            }
                        }
                        if (watcher.AsksToReopen()) break;
                    }
                    if (capture.StopRequested)
                    {
                        stream.Drain(pending);
                        // Handed over before the device closes, which can take a moment (see DeliverRest).
                        Flush(pending);
                        capture.Delivered.TrySetResult();
                    }
                }
                catch (COMException)
                {
                    // Device invalidated (unplugged, format change…): reopen on whatever is the default now.
                }
                finally
                {
                    stream.Dispose();
                }
            }
        }
        finally
        {
            Flush(pending);
            enumerator.UnregisterEndpointNotificationCallback(notifications);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    /// <summary>
    /// Opens the stream again after the device went away or the default changed. A failure is retried a few times, a
    /// moment apart, before it counts. Null when capture was stopped meanwhile.
    /// </summary>
    private Stream? Reopen(IMMDeviceEnumerator enumerator, CaptureContext capture)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return Stream.Open(enumerator, capture.Wake, DeviceId, StandInIds);
            }
            catch (Exception) when (attempt < ReopenRetries)
            {
                // Woken early by Stop, or by the chosen device coming back.
                capture.Wake.WaitOne(200);
                if (capture.StopRequested) return null;
            }
        }
    }

    private void PlayTestAudio(string path, CaptureContext capture, TaskCompletionSource started)
    {
        short[] samples;
        try
        {
            samples = Wav.DecodeSamples(File.ReadAllBytes(path)) ?? throw new RecorderException("OPENTYPELESS_TEST_AUDIO is not a WAV file");
        }
        catch (Exception error)
        {
            started.TrySetException(error);
            return;
        }
        if (!started.TrySetResult()) return;
        // OPENTYPELESS_TEST_AUDIO_LOST_AFTER=<seconds>: the test microphone goes away that far in, as an unplugged one with
        // nothing to reopen on does (see CaptureLoop), so a measurement can see the dictation end on it.
        var lostAfter = double.TryParse(Environment.GetEnvironmentVariable("OPENTYPELESS_TEST_AUDIO_LOST_AFTER"),
                                        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                                        out var lost) && lost > 0 ? lost : double.PositiveInfinity;
        const int block = 640; // 40 ms
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var sent = 0;
        var pending = new List<short>(block);
        while (!capture.StopRequested)
        {
            capture.Wake.WaitOne(10);
            if (clock.Elapsed.TotalSeconds >= lostAfter)
            {
                if (ReferenceEquals(_capture, capture)) _isRecording = false;
                Flush(pending);
                OnFailure?.Invoke(new RecorderException("the test microphone went away"));
                return;
            }
            var due = (int)(clock.Elapsed.TotalSeconds * AudioFormat.SampleRate);
            while (sent + block <= due)
            {
                for (var i = 0; i < block; i++) pending.Add(sent + i < samples.Length ? samples[sent + i] : (short)0);
                sent += block;
                Flush(pending);
            }
        }
    }

    private void Flush(List<short> pending)
    {
        if (pending.Count == 0) return;
        var samples = pending.ToArray();
        pending.Clear();
        OnSamples?.Invoke(samples);
        OnLevel?.Invoke(AudioLevel.Rms(samples));
    }

    /// <summary>One open WASAPI capture stream.</summary>
    private sealed class Stream : IDisposable
    {
        private const int eCapture = 1, eConsole = 0, CLSCTX_ALL = 23, AUDCLNT_SHAREMODE_SHARED = 0;
        private const uint AUDCLNT_STREAMFLAGS_EVENTCALLBACK = 0x00040000;
        private const uint AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM = 0x80000000;
        private const uint AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY = 0x08000000;
        private const uint AUDCLNT_BUFFERFLAGS_SILENT = 0x2;
        private const int E_NOTFOUND = unchecked((int)0x80070490);
        private const int E_ACCESSDENIED = unchecked((int)0x80070005);
        private const int DEVICE_STATE_ACTIVE = 1;

        private static readonly Guid IID_IAudioClient = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
        private static readonly Guid IID_IAudioCaptureClient = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317");

        private readonly IMMDevice _device;
        private readonly IAudioClient _client;
        private readonly IAudioCaptureClient _capture;

        /// <summary>The endpoint it's open on.</summary>
        public string? Id { get; }

        private Stream(IMMDevice device, IAudioClient client, IAudioCaptureClient capture)
        {
            Id = device.GetId(out var id) >= 0 ? id : null;
            _device = device;
            _client = client;
            _capture = capture;
        }

        /// <summary>
        /// The input to record from now: the chosen one while it's plugged in and enabled, else the one that stands in for
        /// it, else the default.
        /// </summary>
        private static IMMDevice Choose(IMMDeviceEnumerator enumerator, string? deviceId, IReadOnlyList<string> standIns)
        {
            IMMDevice? found = null;
            MicrophoneChoice.Pick(deviceId, standIns, id =>
            {
                if (enumerator.GetDevice(id, out var device) < 0) return false;
                if (device.GetState(out var state) >= 0 && state == DEVICE_STATE_ACTIVE)
                {
                    found = device;
                    return true;
                }
                Marshal.ReleaseComObject(device);
                return false;
            });
            if (found != null) return found;
            var hr = enumerator.GetDefaultAudioEndpoint(eCapture, eConsole, out var standard);
            if (hr == E_NOTFOUND || standard == null) throw new RecorderException(L("没有可用的麦克风", "No microphone available"));
            Check(hr);
            return standard;
        }

        /// <summary>The endpoint <see cref="Open"/> would open now; null when there is none, or Windows doesn't say.</summary>
        public static string? Target(IMMDeviceEnumerator enumerator, string? deviceId, IReadOnlyList<string> standIns)
        {
            try
            {
                var device = Choose(enumerator, deviceId, standIns);
                try
                {
                    return device.GetId(out var id) >= 0 ? id : null;
                }
                finally
                {
                    Marshal.ReleaseComObject(device);
                }
            }
            catch (Exception error) when (error is RecorderException or COMException)
            {
                return null;
            }
        }

        public static Stream Open(IMMDeviceEnumerator enumerator, AutoResetEvent wake, string? deviceId, IReadOnlyList<string> standIns)
        {
            var device = Choose(enumerator, deviceId, standIns);
            var iid = IID_IAudioClient;
            var hr = device.Activate(ref iid, CLSCTX_ALL, 0, out var clientObject);
            if (hr == E_ACCESSDENIED) throw Denied();
            Check(hr);
            var client = (IAudioClient)clientObject;
            var format = new WAVEFORMATEX
            {
                wFormatTag = 1, // PCM
                nChannels = 1,
                nSamplesPerSec = AudioFormat.SampleRate,
                wBitsPerSample = 16,
                nBlockAlign = 2,
                nAvgBytesPerSec = AudioFormat.SampleRate * 2,
            };
            hr = client.Initialize(AUDCLNT_SHAREMODE_SHARED,
                                   AUDCLNT_STREAMFLAGS_EVENTCALLBACK | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY,
                                   2_000_000 /* 200 ms */, 0, ref format, 0);
            if (hr == E_ACCESSDENIED) throw Denied();
            Check(hr);
            Check(client.SetEventHandle(wake.SafeWaitHandle.DangerousGetHandle()));
            var captureIid = IID_IAudioCaptureClient;
            Check(client.GetService(ref captureIid, out var captureObject));
            var stream = new Stream(device, client, (IAudioCaptureClient)captureObject);
            Check(client.Start());
            return stream;
        }

        private static RecorderException Denied() =>
            new(L("没有麦克风权限：设置 → 隐私和安全性 → 麦克风", "No microphone access: Settings → Privacy & security → Microphone"));

        private static void Check(int hr)
        {
            if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        }

        public unsafe void Drain(List<short> into)
        {
            while (true)
            {
                Check(_capture.GetNextPacketSize(out var packet));
                if (packet == 0) return;
                Check(_capture.GetBuffer(out var data, out var frames, out var flags, out _, out _));
                if ((flags & AUDCLNT_BUFFERFLAGS_SILENT) != 0 || data == 0)
                {
                    for (var i = 0; i < frames; i++) into.Add(0);
                }
                else
                {
                    into.AddRange(new ReadOnlySpan<short>((void*)data, (int)frames));
                }
                Check(_capture.ReleaseBuffer(frames));
            }
        }

        public void Dispose()
        {
            try { _client.Stop(); } catch (COMException) { }
            Marshal.ReleaseComObject(_capture);
            Marshal.ReleaseComObject(_client);
            Marshal.ReleaseComObject(_device);
        }
    }

    /// <summary>
    /// Device changes arrive on a system thread; they only raise a flag for the capture loop, which then looks whether
    /// another input is to be recorded from. Also while a start is still opening one.
    /// </summary>
    [ComVisible(true)]
    public sealed class DeviceNotifications(AudioRecorder owner) : IMMNotificationClient
    {
        public void OnDefaultDeviceChanged(int flow, int role, string? defaultDeviceId)
        {
            if (flow == 1 /* eCapture */ && role == 0 /* eConsole */) Reopen();
        }

        /// <summary>The chosen device, or one that stands in for it, came back or went away.</summary>
        public void OnDeviceStateChanged(string deviceId, int newState)
        {
            if (owner.DeviceId != null) Reopen();
        }

        private void Reopen()
        {
            if (owner._capture is not { } capture) return;
            capture.ReopenRequested = true;
            try { capture.Wake.Set(); } catch (ObjectDisposedException) { }
        }

        public void OnDeviceAdded(string deviceId) { }
        public void OnDeviceRemoved(string deviceId) { }
        public void OnPropertyValueChanged(string deviceId, PropertyKey key) { }
    }

    // MARK: Devices

    private static readonly PropertyKey FriendlyNameKey = new() { FormatId = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), PropertyId = 14 };
    private static readonly PropertyKey EnumeratorNameKey = new() { FormatId = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), PropertyId = 24 };

    /// <summary>Every active input, in the order Windows lists them.</summary>
    public static List<MicrophoneInfo> Microphones()
    {
        var result = new List<MicrophoneInfo>();
        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? collection = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            if (enumerator.EnumAudioEndpoints(1 /* eCapture */, 1 /* DEVICE_STATE_ACTIVE */, out collection) < 0 || collection == null) return result;
            collection.GetCount(out var count);
            for (uint i = 0; i < count; i++)
            {
                if (collection.Item(i, out var device) < 0 || device == null) continue;
                try
                {
                    if (Describe(device) is { } info) result.Add(info);
                }
                finally
                {
                    Marshal.ReleaseComObject(device);
                }
            }
        }
        catch (COMException) { }
        finally
        {
            if (collection != null) Marshal.ReleaseComObject(collection);
            if (enumerator != null) Marshal.ReleaseComObject(enumerator);
        }
        return result;
    }

    /// <summary>The current default input.</summary>
    public static MicrophoneInfo? DefaultMicrophone()
    {
        IMMDeviceEnumerator? enumerator = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            if (enumerator.GetDefaultAudioEndpoint(1 /* eCapture */, 0 /* eConsole */, out var device) < 0 || device == null) return null;
            try
            {
                return Describe(device);
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        catch (COMException)
        {
            return null;
        }
        finally
        {
            if (enumerator != null) Marshal.ReleaseComObject(enumerator);
        }
    }

    private static MicrophoneInfo? Describe(IMMDevice device)
    {
        if (device.GetId(out var id) < 0 || device.OpenPropertyStore(0 /* STGM_READ */, out var store) < 0 || store == null) return null;
        try
        {
            var name = ReadString(store, FriendlyNameKey) ?? id;
            var enumeratorName = ReadString(store, EnumeratorNameKey) ?? "";
            return new MicrophoneInfo(id, name, string.Equals(enumeratorName, "ROOT", StringComparison.OrdinalIgnoreCase))
            {
                Bus = enumeratorName.ToLowerInvariant(),
            };
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    private static string? ReadString(IPropertyStore store, PropertyKey key)
    {
        var k = key;
        if (store.GetValue(ref k, out var value) < 0) return null;
        try
        {
            return value.vt == 31 /* VT_LPWSTR */ && value.data != 0 ? Marshal.PtrToStringUni(value.data) : null;
        }
        finally
        {
            PropVariantClear(ref value);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PropVariant
    {
        public ushort vt;
        public ushort reserved1, reserved2, reserved3;
        public nint data;
        public nint data2;
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    // MARK: COM declarations

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public int nSamplesPerSec;
        public int nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PropertyKey
    {
        public Guid FormatId;
        public int PropertyId;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumeratorComObject;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection? devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, nint activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore? properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice? device);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint streamFlags, long bufferDuration, long periodicity, ref WAVEFORMATEX format, nint sessionGuid);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int shareMode, nint format, out nint closest);
        [PreserveSig] int GetMixFormat(out nint format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(nint eventHandle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out nint data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMMNotificationClient
    {
        void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int newState);
        void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        void OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string? defaultDeviceId);
        void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, PropertyKey key);
    }
}
