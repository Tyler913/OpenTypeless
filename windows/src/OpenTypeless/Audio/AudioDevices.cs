using System.Runtime.InteropServices;
using OpenTypeless.Services;

namespace OpenTypeless.Audio;

/// <summary>
/// Hears audio devices come and go for as long as the app runs (the recorder only listens while it captures): writes them
/// into the log, as macOS' <c>Microphones.logChanges</c> does, and tells whoever has something to put back on one. Windows
/// calls in on its own threads; a burst of notices, one device bringing several, is one line half a second later.
/// </summary>
public static class AudioDevices
{
    /// <summary>A device was connected, disconnected, or made the default. Raised on the thread pool.</summary>
    public static event Action? Changed;

    /// <summary>Both are kept for as long as the app runs: Windows calls the second through the first.</summary>
    private static AudioRecorder.IMMDeviceEnumerator? s_enumerator;
    private static Listener? s_listener;
    private static int s_pending;

    /// <summary>On the thread pool: the audio service can take its time.</summary>
    public static void Start() => Task.Run(() =>
    {
        try
        {
            s_enumerator = (AudioRecorder.IMMDeviceEnumerator)new AudioRecorder.MMDeviceEnumeratorComObject();
            s_listener = new Listener();
            s_enumerator.RegisterEndpointNotificationCallback(s_listener);
            AppLog.Info("audio", Describe());
        }
        catch (Exception error)
        {
            AppLog.Info("audio", "can't hear device changes: " + AppLog.Kind(error));
        }
    });

    private static void Note()
    {
        if (Interlocked.Exchange(ref s_pending, 1) != 0) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500));
            Interlocked.Exchange(ref s_pending, 0);
            try { AppLog.Info("audio", "devices changed: " + Describe()); }
            catch (Exception error) { AppLog.Info("audio", "devices changed: " + AppLog.Kind(error)); }
            Changed?.Invoke();
        });
    }

    /// <summary>How many inputs there are and what the default one is attached by; never a name, which can carry a person's.</summary>
    private static string Describe()
    {
        var inputs = AudioRecorder.Microphones();
        var standard = AudioRecorder.DefaultMicrophone();
        return $"{inputs.Count} inputs ({inputs.Count(input => input.IsVirtual)} virtual), default input "
            + (standard is null ? "none" : standard.Bus.Length == 0 ? "unknown" : standard.Bus);
    }

    /// <summary>Windows mustn't be held up in these, nor asked about a device from them.</summary>
    [ComVisible(true)]
    public sealed class Listener : AudioRecorder.IMMNotificationClient
    {
        public void OnDeviceStateChanged(string deviceId, int newState) => Note();
        public void OnDefaultDeviceChanged(int flow, int role, string? defaultDeviceId)
        {
            if (role == 0 /* eConsole */) Note();
        }

        public void OnDeviceAdded(string deviceId) { }
        public void OnDeviceRemoved(string deviceId) { }
        public void OnPropertyValueChanged(string deviceId, AudioRecorder.PropertyKey key) { }
    }
}
