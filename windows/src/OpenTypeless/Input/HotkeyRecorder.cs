using Microsoft.UI.Dispatching;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.Input;

/// <summary>
/// Records a new hotkey from the settings window. XAML key events can't tell left from right modifiers and
/// never see Alt / Win cleanly, so this listens through the low-level hook instead, but only while the
/// settings window is in front, so keys meant for other apps are never taken.
/// </summary>
public sealed class HotkeyRecorder
{
    public event Action? Changed;
    public Action<Hotkey>? OnRecorded;

    public bool IsRecording { get; private set; }
    public string? Message { get; set; }
    /// <summary>
    /// False for an action's shortcut, which fires as its keys go down: a modifier on its own would fire with every other
    /// shortcut that uses it.
    /// </summary>
    public bool AllowsModifierOnly { get; set; } = true;
    /// <summary>False for the dictation key: a mouse button has a row of its own, so that the key goes on working beside it.</summary>
    public bool AllowsMouse { get; set; } = true;

    private readonly Func<bool> _isTargetInFront;
    private readonly DispatcherQueue _dispatcher;
    private readonly HashSet<int> _heldModifiers = new();
    private int? _pendingModifier;
    private bool _sawKeyDown;

    public HotkeyRecorder(Func<bool> isTargetInFront)
    {
        _isTargetInFront = isTargetInFront;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
    }

    public void Start()
    {
        if (IsRecording) return;
        IsRecording = true;
        Message = null;
        _pendingModifier = null;
        _heldModifiers.Clear();
        HotkeyMonitor.Shared.IsSuspended = true;
        HotkeyMonitor.Shared.Recorder = Handle;
        Changed?.Invoke();
    }

    public void Stop()
    {
        // A page has two recorders (the dictation hotkey's, the actions'): stopping the idle one mustn't switch the
        // dictation shortcut back on, nor stop listening, while the other is recording.
        if (!IsRecording) return;
        HotkeyMonitor.Shared.Recorder = null;
        IsRecording = false;
        HotkeyMonitor.Shared.IsSuspended = false;
        Changed?.Invoke();
    }

    /// <summary>Runs on the hook thread; must return quickly.</summary>
    private bool Handle(KeyEvent e)
    {
        if (!_isTargetInFront()) return false;
        var code = e.VirtualKey;
        if (MouseButtons.IsMouse(code)) return HandleMouse(code);
        if (Hotkey.ModifierKeys.ContainsKey(code))
        {
            if (e.IsDown)
            {
                if (_heldModifiers.Add(code)) // ignore auto-repeat
                {
                    _pendingModifier = code;
                    _sawKeyDown = false;
                }
            }
            else
            {
                _heldModifiers.Remove(code);
                if (_pendingModifier == code && !_sawKeyDown)
                {
                    if (AllowsModifierOnly)
                    {
                        Finish(new Hotkey(code, HotkeyModifiers.None, true));
                    }
                    else
                    {
                        _pendingModifier = null;
                        _dispatcher.TryRun("hotkey.recorder", () =>
                        {
                            Message = new ShortcutConflict.ModifierOnly().Message();
                            Changed?.Invoke();
                        });
                    }
                }
            }
            return true;
        }
        if (!e.IsDown) return true;

        _sawKeyDown = true;
        var mods = HotkeyModifiers.None;
        foreach (var held in _heldModifiers) mods |= Hotkey.ModifierKeys[held];
        if (code == Hotkey.VK_ESCAPE && mods == HotkeyModifiers.None)
        {
            HotkeyMonitor.Shared.Recorder = null;
            _dispatcher.TryRun("hotkey.recorder", Stop);
            return true;
        }
        if (mods == HotkeyModifiers.None && !Hotkey.IsFunctionKey(code))
        {
            _dispatcher.TryRun("hotkey.recorder", () =>
            {
                Message = AllowsModifierOnly
                    ? L("单独的字母键会影响正常打字，请搭配 Ctrl / Alt / Shift / Win 使用，或者只按一个修饰键 / F1–F24。",
                        "A plain key would break normal typing — combine it with Ctrl / Alt / Shift / Win, or press a single modifier / F1–F24.")
                    : L("单独的字母键会影响正常打字，请搭配 Ctrl / Alt / Shift / Win 使用，或者用 F1–F24。",
                        "A plain key would break normal typing — combine it with Ctrl / Alt / Shift / Win, or use F1–F24.");
                Changed?.Invoke();
            });
            return true;
        }
        Finish(new Hotkey(code, mods, false, Hotkey.Label(code)));
        return true;
    }

    /// <summary>A mouse button went down, any but the left and the right one (see <see cref="MouseButtons"/>).</summary>
    private bool HandleMouse(int code)
    {
        _sawKeyDown = true;
        if (AllowsMouse)
        {
            Finish(Hotkey.Mouse(code, _heldModifiers.Aggregate(HotkeyModifiers.None, (mods, held) => mods | Hotkey.ModifierKeys[held])));
            return true;
        }
        _dispatcher.TryRun("hotkey.recorder", () =>
        {
            Message = L("鼠标的按键请在下面的「鼠标按键」里录制，键盘快捷键会继续可用。",
                        "Record a mouse button under “Mouse button” below; the keyboard shortcut then keeps working too.");
            Changed?.Invoke();
        });
        return true;
    }

    private void Finish(Hotkey hotkey)
    {
        HotkeyMonitor.Shared.Recorder = null; // stop swallowing right away, on the hook thread
        _dispatcher.TryRun("hotkey.recorder", () =>
        {
            Stop();
            OnRecorded?.Invoke(hotkey);
        });
    }
}
