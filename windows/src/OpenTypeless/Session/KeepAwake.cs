using System.Runtime.InteropServices;
using TypelessCore;

namespace OpenTypeless.Session;

/// <summary>
/// Keeps the PC, and while recording its display, from going to sleep on its own. A long hands-free dictation touches no
/// key: the display slept, the session locked, and the recording was dropped or its text not pasted. While the text is on
/// its way only the PC stays awake, and while a file is being transcribed: an hour's is started and left alone, and asleep
/// it would stop part-way. Follows the session's phase, so every way a dictation ends lets go of it.
/// </summary>
internal static class KeepAwake
{
    private const uint ES_SYSTEM_REQUIRED = 0x1;
    private const uint ES_DISPLAY_REQUIRED = 0x2;
    private const uint ES_CONTINUOUS = 0x80000000;

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);

    private static SessionPhase _phase = SessionPhase.Idle;
    private static bool _files;

    /// <summary>UI thread only: Windows keeps the request with the thread that made it, until that one takes it back.</summary>
    public static void Follow(SessionPhase phase)
    {
        _phase = phase;
        Ask();
    }

    /// <summary>Whether files are being transcribed. UI thread only, as <see cref="Follow"/>.</summary>
    public static void WhileFiles(bool busy)
    {
        if (_files == busy) return;
        _files = busy;
        Ask();
    }

    private static void Ask() => SetThreadExecutionState(_phase switch
    {
        SessionPhase.Recording => ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED,
        SessionPhase.Processing => ES_CONTINUOUS | ES_SYSTEM_REQUIRED,
        _ => _files ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED : ES_CONTINUOUS,
    });
}
