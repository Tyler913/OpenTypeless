using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using OpenTypeless.Native;
using OpenTypeless.Services;
using TypelessCore;

namespace OpenTypeless.Input;

/// <summary>A key event as seen by the low-level hook (used while recording a new shortcut).</summary>
public readonly record struct KeyEvent(int VirtualKey, bool IsDown, bool IsInjected);

/// <summary>
/// A key going down, for following an edit after a paste (see EditWatcher): the text it types with the current keyboard
/// layout (null for keys that type nothing), the modifiers held, and whether an input method such as Pinyin is active,
/// whose keys spell a word before it's chosen.
/// </summary>
public readonly record struct TypedKey(int VirtualKey, string? Text, bool Ctrl, bool Alt, bool Shift, bool Win, bool InputMethod, bool IsInjected);

/// <summary>A mouse button going down or up (<c>WM_*BUTTON*</c>), where on screen, and when (ms, as in window messages).</summary>
public readonly record struct MouseButton(int Message, int X, int Y, uint Time);

/// <summary>
/// What the Ask card's dismissal is told of (WO-80): a key-down let through to the focused app, by its virtual key, or a
/// mouse button going down (<paramref name="IsMouse"/>) at <paramref name="X"/>, <paramref name="Y"/> in physical pixels,
/// or a wheel turned there (<paramref name="IsWheel"/>, with <paramref name="IsMouse"/> false; WO-90).
/// </summary>
public readonly record struct CardInput(int VirtualKey, bool IsMouse, int X, int Y, bool IsWheel = false);

/// <summary>
/// Listens globally for the configured hotkey via a low-level keyboard hook (<c>WH_KEYBOARD_LL</c>), the
/// Windows counterpart of the macOS CGEventTap.
///
/// The hook runs on its own thread with its own message loop, so a busy UI thread can never make Windows
/// drop it for being slow. Everything is passed through untouched except the keystrokes of a key-combination
/// hotkey, which are swallowed so that e.g. Alt+Space doesn't also reach the focused app, Esc while a dictation
/// is under way, the keys of an action's shortcut or of a mode chord, the send key while recording, and the digits that
/// pick another mode while a dictation runs (WO-207, <see cref="ModeDigits.Takes"/>). A mouse button that is a shortcut
/// (4.12, <see cref="MouseButtons"/>) is heard through a mouse hook (<c>WH_MOUSE_LL</c>), there only while it's wanted, or
/// from <see cref="LogitechMouse"/>, and is kept from the focused app too.
///
/// The press, release and other-key callbacks get the key event's own time, in seconds on the
/// <see cref="Environment.TickCount64"/> clock (see <see cref="HotkeyPress"/>).
/// </summary>
public sealed class HotkeyMonitor
{
    public static HotkeyMonitor Shared { get; } = new();

    public Action<double>? OnPress;
    public Action<double>? OnRelease;
    /// <summary>
    /// Another key went down while the hotkey was held, by its virtual-key code: with a modifier-only hotkey any key
    /// (e.g. Right Ctrl + C), with a key combination only a mode chord (see <see cref="ModeChordKeys"/>). A modifier only
    /// counts as a mode chord.
    /// </summary>
    public Action<int, double>? OnOtherKey;
    public Action? OnEscape;
    /// <summary>
    /// An action's shortcut went down (see <see cref="Shortcuts"/>); not Ask's, which is held like the hotkey (see
    /// <see cref="OnAskPress"/>).
    /// </summary>
    public Action<ShortcutAction>? OnAction;
    /// <summary>The Ask shortcut went down, and was let go of (see <see cref="ShortcutAction.Ask"/>), by the key event's own time.</summary>
    public Action<double>? OnAskPress;
    public Action<double>? OnAskRelease;
    /// <summary>
    /// Another key went down while Ask's key, a modifier on its own (Right Ctrl…, WO-105), was held: a key combination
    /// with it (Right Ctrl + C), by the key event's own time (see <see cref="DictationSession.AskOtherKey"/>).
    /// </summary>
    public Action<double>? OnAskOtherKey;
    /// <summary>
    /// A custom mode's key went down, and was let go of, by its slot (1 to 6) and the key event's own time; another key
    /// went down while it, a modifier on its own, was held (WO-124: held as Ask's is).
    /// </summary>
    public Action<int, double>? OnModePress;
    public Action<int, double>? OnModeRelease;
    public Action<int, double>? OnModeOtherKey;
    /// <summary>A digit that picks a mode went down while a dictation runs (WO-207): 0 to 6, by the key event's own time.</summary>
    public Action<int, double>? OnModeDigit;
    /// <summary>The send key went down while recording (see <see cref="RecordingSendKey"/>).</summary>
    public Action? OnSendKey;

    /// <summary>
    /// The "Finish and send" key while a dictation is recording, off otherwise (see <see cref="SendKey"/>): it then ends
    /// the recording, and is kept from the focused app, which would send what's there before the text is in. Set on the
    /// UI thread.
    /// </summary>
    public volatile SendKey RecordingSendKey;

    /// <summary>
    /// The shortcuts of actions besides dictating. Their keys are always kept from the focused app, whatever the session
    /// makes of them. Replaced as a whole (it's immutable), so the hook thread always sees a complete one.
    /// </summary>
    public ShortcutMap Shortcuts
    {
        get => _shortcuts;
        set { _shortcuts = value; UpdateMouseHook(); }
    }
    private volatile ShortcutMap _shortcuts = ShortcutMap.Empty;

    /// <summary>Keys that switch the recording's mode while the hotkey is held (see <see cref="ModeChords{TMode}"/>); kept from the focused app then.</summary>
    public volatile IReadOnlySet<int> ModeChordKeys = new HashSet<int>();

    /// <summary>Whether 0 to 6 pick a mode while a dictation runs (WO-207, <see cref="ModeDigits.Offered"/>).</summary>
    public volatile bool ModeDigitsOffered;

    /// <summary>
    /// What the dictation is doing, as the session says it at every change (<see cref="DictationSession.DigitRun"/>): the
    /// digits are kept from the focused app only while it records. Set on the UI thread.
    /// </summary>
    public volatile ModeDigits.Run DictationRun;

    /// <summary>Presses of the hotkey the session hasn't had yet (see <see cref="ModeDigits.Press"/>'s IsStarting).</summary>
    private int _pressesWaiting;

    /// <summary>The same of Ask's key and the modes': another key pressed for the same then is as late as one pressed during it.</summary>
    private int _actionPressesWaiting;

    /// <summary>
    /// Keys whose key-down was swallowed as an action's shortcut or a mode chord: their auto-repeats and key-up go too.
    /// Hook thread only.
    /// </summary>
    private readonly HashSet<int> _swallowedKeys = new();

    /// <summary>The key of the Ask shortcut while it's held, -1 otherwise: its release ends the question's recording. Hook thread only.</summary>
    private int _askHeldKey = -1;

    /// <summary>The key of a custom mode's shortcut while it's held, -1 otherwise, and its slot (WO-124). Hook thread only.</summary>
    private int _modeHeldKey = -1;
    private int _modeHeldSlot;

    /// <summary>The key or mouse button of the second way to dictate (<see cref="ShortcutAction.Dictate"/>) while it's held, -1 otherwise. Hook thread only.</summary>
    private int _dictateHeldKey = -1;

    /// <summary>
    /// Which of the two ways to dictate pressed what the session was last told of: the other one, pressed meanwhile, is
    /// nothing new, and only the same one's release ends it.
    /// </summary>
    private enum Presser { None, Hotkey, Dictate, Former }
    private volatile Presser _presser;

    /// <summary>
    /// The key of a hotkey that was changed or switched off while it was held, -1 otherwise: its release still ends what its
    /// press began.
    /// </summary>
    private volatile int _formerKey = -1;

    /// <summary>Held while <see cref="_presser"/> changes: the hook thread does at a press or release, the UI thread when the hotkey changes.</summary>
    private readonly object _presserLock = new();

    private readonly MouseButtonTracker _buttons = new();
    /// <summary>Mouse buttons whose press was swallowed: their release goes too. Hook thread only.</summary>
    private readonly HashSet<int> _swallowedButtons = new();
    /// <summary>A Logitech mouse's buttons (see <see cref="LogitechMouse"/>), on their way to the hook thread.</summary>
    private readonly System.Collections.Concurrent.ConcurrentQueue<(int Code, bool Down, double Time)> _logitechButtons = new();

    /// <summary>
    /// The keys physically down, from every key event the hook sees, the ones it swallows too. Noted on the hook thread,
    /// asked on the UI thread (see <see cref="WaitForRelease"/>).
    /// </summary>
    private readonly HeldKeys _held = new();

    /// <summary>
    /// Set (on the UI thread) while a dictation is recording or processing, a question's card is up or a redo's capsule
    /// shows (<c>SessionController.KeepsEscape</c>): Esc then stops that and is kept from the focused app,
    /// where it would also interrupt a command-line AI tool or close a dialog.
    /// </summary>
    public volatile bool SwallowsEscape;
    /// <summary>
    /// An Esc key-down was swallowed: its auto-repeats and its key-up are swallowed too, even once the dictation has
    /// ended, so the focused app never sees half a key press. Hook thread only.
    /// </summary>
    private bool _escapeSwallowed;

    private volatile Hotkey _hotkey = Hotkey.Default;
    public Hotkey Hotkey
    {
        get => _hotkey;
        set
        {
            var former = _hotkey;
            _hotkey = value;
            ForgetHotkey(former);
        }
    }

    private volatile bool _isSuspended;
    /// <summary>Set while the settings window records a new hotkey.</summary>
    public bool IsSuspended
    {
        get => _isSuspended;
        set { _isSuspended = value; ForgetHotkey(_hotkey); }
    }

    /// <summary>
    /// The hotkey is another one, or off while a shortcut is recorded. What its press began goes on until its key
    /// (<paramref name="former"/>'s) is let go of.
    /// </summary>
    private void ForgetHotkey(Hotkey former)
    {
        _isDown = false;
        lock (_presserLock)
        {
            if (_presser != Presser.Hotkey) return;
            _formerKey = former.KeyCode;
            _presser = Presser.Former;
        }
    }

    /// <summary>
    /// While set, receives every key event (on the hook thread) and decides whether to swallow it; a mouse button going
    /// down too, but the left and the right one, by its <see cref="MouseButtons"/> code.
    /// </summary>
    public Func<KeyEvent, bool>? Recorder
    {
        get => _recorder;
        set { _recorder = value; UpdateMouseHook(); }
    }
    private volatile Func<KeyEvent, bool>? _recorder;

    /// <summary>While set, told of every key going down (on the hook thread), for following an edit.</summary>
    public volatile Action<TypedKey>? KeyObserver;

    public bool IsRunning { get; private set; }

    private volatile bool _isDown;
    /// <summary>When the hotkey last went down, by the key event's own time. Hook thread only.</summary>
    private double _pressedAt;
    private DispatcherQueue? _dispatcher;
    private Thread? _thread;
    private uint _threadId;
    private nint _hook;
    private Win32.LowLevelKeyboardProc? _proc; // kept alive for the lifetime of the hook

    /// <summary>Posted to the hook thread to send the menu mask once the hook has let a key-down through.</summary>
    private const uint WM_SEND_MENU_MASK = Win32.WM_APP + 1;
    /// <summary>Posted to the hook thread to install (wParam 1) or remove (0) the mouse hook.</summary>
    private const uint WM_WATCH_CLICKS = Win32.WM_APP + 2;
    /// <summary>Posted to the hook thread to install the hook again now (wParam: 1 after a resume, 2 after an unlock).</summary>
    private const uint WM_REINSTALL = Win32.WM_APP + 3;
    /// <summary>Posted to the hook thread when <see cref="_logitechButtons"/> has something.</summary>
    private const uint WM_LOGITECH_BUTTONS = Win32.WM_APP + 4;

    /// <summary>How often the hook is installed again while idle (see <see cref="Run"/>).</summary>
    private const uint ReinstallIntervalMs = 60 * 1000;
    /// <summary>
    /// How often a key held to dictate, to ask or for a mode is looked at (see <see cref="ClearStaleDown"/>). Only while one
    /// is: an idle app stays asleep.
    /// </summary>
    private const uint HeldCheckIntervalMs = 1500;
    /// <summary>The timer that does, 0 while nothing is held. Hook thread only.</summary>
    private nuint _heldTimer;
    /// <summary>Routine re-installs so far, for one log line an hour rather than one a minute. Hook thread only.</summary>
    private int _routineReinstalls;

    private nint _mouseHook;
    private Win32.LowLevelMouseProc? _mouseProc;
    private volatile Action<MouseButton>? _onClick;
    private volatile Action<CardInput>? _cardWatcher;
    private volatile bool _countsInput;
    private long _inputCount;

    /// <summary>
    /// Calls <paramref name="onClick"/> (on the UI thread) when a mouse button goes down anywhere, or the left one up;
    /// stops with null. The mouse hook is only installed while it's wanted.
    /// </summary>
    public void WatchClicks(Action<MouseButton>? onClick)
    {
        _onClick = onClick;
        UpdateMouseHook();
    }

    /// <summary>
    /// While the Ask card's whole answer shows (WO-80): calls <paramref name="watcher"/> (on the UI thread) for every
    /// key-down let through to the focused app, a modifier on its own and this app's own keys aside, and for every mouse
    /// button going down anywhere. Observed only: nothing is swallowed for it (Esc is, as ever, while
    /// <see cref="SwallowsEscape"/>, and goes to <see cref="OnEscape"/>). Stops with null. Apart from
    /// <see cref="WatchClicks"/> and <see cref="KeyObserver"/>, which the edit watcher may hold meanwhile.
    /// </summary>
    public void WatchForCard(Action<CardInput>? watcher)
    {
        _cardWatcher = watcher;
        UpdateMouseHook();
    }

    /// <summary>
    /// How many key-downs (auto-repeats too, modifiers on their own not) went through to the focused app, not counting the
    /// keys this app sends itself, and, while <see cref="CountInput"/> is on, how many mouse buttons went down: a click or key while a
    /// selection is being edited may have moved it (see <see cref="SelectionCommand.DeliveryOf"/>). Any thread.
    /// </summary>
    public long InputCount => Interlocked.Read(ref _inputCount);

    /// <summary>Counts mouse buttons going down in <see cref="InputCount"/> too (the mouse hook is on meanwhile), or stops.</summary>
    public void CountInput(bool on)
    {
        _countsInput = on;
        UpdateMouseHook();
    }

    /// <summary>The mouse hook is there exactly while something wants it, and Logitech's own reports while a button is a shortcut or is being recorded.</summary>
    private void UpdateMouseHook()
    {
        var buttons = _shortcuts.UsesMouse || _recorder != null;
        var wanted = buttons || _onClick != null || _countsInput || _cardWatcher != null;
        if (_threadId == 0) return; // once the hook is installed (see Run)
        Win32.PostThreadMessage(_threadId, WM_WATCH_CLICKS, wanted ? 1 : 0, 0);
        LogitechMouse.Shared.SetWanted(buttons);
    }

    /// <summary>Starts the hook thread. Callbacks are delivered on the calling (UI) thread.</summary>
    public void Start()
    {
        if (IsRunning) return;
        IsRunning = true;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _proc = HookProc;
        LogitechMouse.Shared.OnButton = (code, down, time) =>
        {
            _logitechButtons.Enqueue((code, down, time));
            if (_threadId != 0) Win32.PostThreadMessage(_threadId, WM_LOGITECH_BUTTONS, 0, 0);
        };
        _thread = new Thread(Run) { IsBackground = true, Name = "OpenTypeless hotkey hook", Priority = ThreadPriority.Highest };
        _thread.Start();
    }

    private void Run()
    {
        _threadId = Win32.GetCurrentThreadId();
        // Retry every 2 s if the hook can't be installed (the macOS app retries until Accessibility is granted).
        while (!Install()) Thread.Sleep(2000);
        // Windows silently removes a low-level hook that ever times out (e.g. after heavy paging, or while the app was
        // hung), with no notification. Re-installing it every minute while idle makes that self-healing; a hotkey still
        // marked down whose key isn't (its release went by while the hook was gone) is let go of first, or the re-install
        // would wait for a release that never comes.
        Win32.SetTimer(0, 1, ReinstallIntervalMs, 0);
        // What was asked of the mouse before this thread was there.
        UpdateMouseHook();
        while (Win32.GetMessage(out var msg, 0, 0, 0) > 0)
        {
            if (msg.message == Win32.WM_TIMER && _heldTimer != 0 && unchecked((nuint)msg.wParam) == _heldTimer)
            {
                ClearStaleDown(Check.WhileHeld);
                if (_isDown || IsKey(_dictateHeldKey) || IsKey(_askHeldKey) || IsKey(_modeHeldKey) || IsKey(_formerKey)) continue;
                Win32.KillTimer(0, _heldTimer);
                _heldTimer = 0;
                continue;
            }
            if (msg.message == Win32.WM_TIMER)
            {
                ClearStaleDown(Check.Routine);
                ReinstallMouseHook();
                if (!_isDown && Install())
                {
                    _routineReinstalls++;
                    if (_routineReinstalls % 60 == 1)
                    {
                        Services.AppLog.Info("hotkey", $"hook re-installed (every 60 s while idle; {_routineReinstalls} so far)");
                    }
                }
                continue;
            }
            if (msg.message == WM_REINSTALL)
            {
                var after = msg.wParam == 1 ? "resume" : "unlock";
                ClearStaleDown(Check.AfterAway);
                ReinstallMouseHook();
                if (_isDown) Services.AppLog.Info("hotkey", $"hook not re-installed after {after}: the hotkey is held");
                else if (Install()) Services.AppLog.Info("hotkey", $"hook re-installed after {after}");
                continue;
            }
            if (msg.message == WM_SEND_MENU_MASK)
            {
                SendMenuMask();
                continue;
            }
            if (msg.message == WM_LOGITECH_BUTTONS)
            {
                while (_logitechButtons.TryDequeue(out var button)) HandleButton(button.Code, button.Down, MouseButtonTracker.Source.Logitech, button.Time);
                continue;
            }
            if (msg.message == WM_WATCH_CLICKS)
            {
                if (msg.wParam != 0 && _mouseHook == 0)
                {
                    InstallMouseHook();
                }
                // Not with a swallowed button still down: the app in front would get its release alone, which takes a browser
                // back (asked again once it's let go of, see MouseProc).
                else if (msg.wParam == 0 && _mouseHook != 0 && _swallowedButtons.Count == 0)
                {
                    Win32.UnhookWindowsHookEx(_mouseHook);
                    _mouseHook = 0;
                }
                continue;
            }
            Win32.TranslateMessage(ref msg);
            Win32.DispatchMessage(ref msg);
        }
    }

    private void InstallMouseHook()
    {
        _mouseProc ??= MouseProc;
        var hook = Win32.SetWindowsHookExMouse(Win32.WH_MOUSE_LL, _mouseProc, Win32.GetModuleHandle(null), 0);
        if (hook == 0) return;
        if (_mouseHook != 0) Win32.UnhookWindowsHookEx(_mouseHook);
        _mouseHook = hook;
    }

    /// <summary>The mouse hook, which Windows drops as it does the keys', again, unless a button it swallowed is down.</summary>
    private void ReinstallMouseHook()
    {
        if (_mouseHook != 0 && _swallowedButtons.Count == 0) InstallMouseHook();
    }

    /// <summary>
    /// Installs the hook again from the hook thread now, after the PC resumed (<paramref name="afterUnlock"/> false) or
    /// the session was unlocked (true): Windows may have dropped it meanwhile, with no notification. Any thread.
    /// </summary>
    public void Reinstall(bool afterUnlock)
    {
        if (_threadId != 0) Win32.PostThreadMessage(_threadId, WM_REINSTALL, afterUnlock ? 2 : 1, 0);
    }

    /// <summary>When the keys marked down are looked at.</summary>
    private enum Check
    {
        /// <summary>Every 1.5 s while one is held.</summary>
        WhileHeld,
        /// <summary>Every minute.</summary>
        Routine,
        /// <summary>The PC woke or was unlocked.</summary>
        AfterAway,
    }

    /// <summary>A key is marked as held, and it's one of the keyboard's: a mouse button's release can't be looked up (below).</summary>
    private static bool IsKey(int held) => held >= 0 && !MouseButtons.IsMouse(held);

    /// <summary>Hook thread: a key held to dictate, to ask or for a mode went down, so it's looked at from now on.</summary>
    private void WatchHeld()
    {
        if (_heldTimer == 0) _heldTimer = Win32.SetTimer(0, 0, HeldCheckIntervalMs, 0);
    }

    /// <summary>
    /// Hook thread: a key still marked down that isn't held any more had its release missed: the hook was gone for a while,
    /// or a UAC prompt or an administrator's window had the keyboard. It's let go of now, with its release, or the recording
    /// would go on as if the key were held. The hotkey, the other way to dictate, Ask's key and a mode's alike.
    /// <para>
    /// A modifier on its own goes through to the system, so <c>GetAsyncKeyState</c> knows it, unless a virtual machine's
    /// own hook keeps it for its guest: its auto-repeats count too. Any other key is swallowed, so only its auto-repeats
    /// tell (<see cref="HeldKeys"/>). They stop when another key is pressed with it: only
    /// <see cref="Check.AfterAway"/> ends a recording for that (F5 held, and 2 pressed to pick a mode). And
    /// <see cref="Check.WhileHeld"/> goes only by a key that had been repeating: one sent by a mouse's own software never does.
    /// </para>
    /// <para>
    /// Nothing tells of a mouse button: its press was swallowed, so the system never heard of it, and it doesn't repeat. Its
    /// next click ends what it holds; only after the PC was away is it taken to have been let go of.
    /// </para>
    /// </summary>
    private void ClearStaleDown(Check check)
    {
        var ticks = unchecked((uint)Environment.TickCount);
        var time = HotkeyPress.TickTime(ticks, Environment.TickCount64);
        if (_isDown && !IsHotkeyHeld(_hotkey, check, ticks))
        {
            _isDown = false;
            _swallowedKeys.Remove(_hotkey.KeyCode);
            AppLog.Info("hotkey", "release missed while the hook was off, released now");
            FireRelease(time, Presser.Hotkey);
        }
        foreach (var key in new[] { _dictateHeldKey, _askHeldKey, _modeHeldKey, _formerKey })
        {
            if (!IsKey(key) || IsActionKeyHeld(key, check, ticks)) continue;
            AppLog.Info("hotkey", "a shortcut's release missed while the hook was off, released now");
            _swallowedKeys.Remove(key);
            LetGo(key, time);
        }
        // A mode chord's modifier (Shift, to translate) still taken to be down keeps every other key from the app in front.
        _swallowedKeys.RemoveWhere(key => IsModifier(key) && !(check == Check.AfterAway ? _held.IsHeld(key, ticks) : _held.MayBeHeld(key, ticks)));
        if (check != Check.AfterAway) return;
        foreach (var button in _buttons.Lost(MouseButtonTracker.Source.System)) LetGo(button, time);
        if (_swallowedButtons.Count == 0) return;
        _swallowedButtons.Clear();
        UpdateMouseHook();
    }

    /// <summary>Whether the hotkey, marked down, is still held, as <see cref="ClearStaleDown"/> goes by.</summary>
    private bool IsHotkeyHeld(Hotkey hotkey, Check check, uint now)
    {
        if (hotkey.IsModifierOnly) return IsModifierHeld(hotkey.KeyCode, check, now);
        if (check == Check.WhileHeld) return !_held.StoppedRepeating(hotkey.KeyCode, now);
        var records = DictationRun is ModeDigits.Run.Held or ModeDigits.Run.HandsFree;
        return check == Check.Routine && records ? _held.MayBeHeld(hotkey.KeyCode, now) : _held.IsHeld(hotkey.KeyCode, now);
    }

    /// <summary>The same for the key of an action that's held: each only records while it is, so the routine check is as careful as the quick one.</summary>
    private bool IsActionKeyHeld(int key, Check check, uint now)
    {
        if (IsModifier(key)) return IsModifierHeld(key, check, now);
        // Its key-up came by just as the UI thread changed the hotkey, before the key was noted as the former one's.
        if (!_held.WentDownLast(key)) return false;
        return check == Check.AfterAway ? _held.IsHeld(key, now) : !_held.StoppedRepeating(key, now);
    }

    private bool IsModifierHeld(int key, Check check, uint now) =>
        IsDown(key) || (check == Check.WhileHeld ? _held.MayBeHeld(key, now) : _held.IsHeld(key, now));

    /// <summary>Whether the system has <paramref name="vk"/> down.</summary>
    private static bool IsDown(int vk) => (Win32.GetAsyncKeyState(vk) & 0x8000) != 0;

    /// <summary>Whether the hotkey's key is down as far as the system or the hook can tell (see <see cref="HeldKeys.MayBeHeld"/>).</summary>
    private bool HotkeyMayBeHeld(Hotkey hotkey) => hotkey.IsModifierOnly
        ? IsDown(hotkey.KeyCode)
        : _held.MayBeHeld(hotkey.KeyCode, unchecked((uint)Environment.TickCount));

    private bool Install()
    {
        var hook = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, _proc!, Win32.GetModuleHandle(null), 0);
        if (hook == 0)
        {
            var error = Marshal.GetLastWin32Error();
            HotkeyLog.Debug($"SetWindowsHookEx failed ({error}), retrying");
            Services.AppLog.Info("hotkey", $"hook install failed (error {error})");
            return false;
        }
        var old = _hook;
        _hook = hook;
        if (old != 0) Win32.UnhookWindowsHookEx(old);
        else
        {
            HotkeyLog.Debug($"hook installed; hotkey {_hotkey.DisplayName}");
            Services.AppLog.Info("hotkey", "hook installed");
        }
        return true;
    }

    private nint HookProc(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            var info = Marshal.PtrToStructure<Win32.KBDLLHOOKSTRUCT>(lParam);
            if (info.dwExtraInfo != Win32.InjectedSignature)
            {
                if (Handle((int)wParam, info)) return 1;
                // A modifier on its own (the hotkey's, say) moves no selection.
                if ((int)wParam is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN && !IsModifier((int)info.vkCode)) Interlocked.Increment(ref _inputCount);
                if (KeyObserver is { } observer && (int)wParam is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN) observer(Typed(info));
                if (_cardWatcher is { } card && (int)wParam is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN && !IsModifier((int)info.vkCode))
                {
                    var key = new CardInput((int)info.vkCode, false, 0, 0);
                    _dispatcher?.TryRun("hotkey.card", () => card(key));
                }
            }
        }
        return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private nint MouseProc(int nCode, nint wParam, nint lParam)
    {
        // First of all: a click that's a shortcut is nobody else's.
        if (nCode >= 0 && (int)wParam is Win32.WM_MBUTTONDOWN or Win32.WM_MBUTTONUP or Win32.WM_XBUTTONDOWN or Win32.WM_XBUTTONUP)
        {
            var info = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam);
            var isMiddle = (int)wParam is Win32.WM_MBUTTONDOWN or Win32.WM_MBUTTONUP;
            // The high word: 1 is the back button, 2 the forward one.
            var number = isMiddle ? 3 : (int)(info.mouseData >> 16) + 3;
            var down = (int)wParam is Win32.WM_MBUTTONDOWN or Win32.WM_XBUTTONDOWN;
            if (info.dwExtraInfo != Win32.InjectedSignature && MouseButtons.Code(number) is { } code
                && HandleButton(code, down, MouseButtonTracker.Source.System, HotkeyPress.TickTime(info.time, Environment.TickCount64)))
            {
                if (!down && _swallowedButtons.Count == 0) UpdateMouseHook();
                return 1;
            }
        }
        if (nCode >= 0 && _countsInput && (int)wParam is Win32.WM_LBUTTONDOWN or Win32.WM_RBUTTONDOWN or Win32.WM_MBUTTONDOWN)
        {
            Interlocked.Increment(ref _inputCount);
        }
        if (nCode >= 0 && (int)wParam is Win32.WM_LBUTTONDOWN or (int)Win32.WM_LBUTTONUP or Win32.WM_RBUTTONDOWN or Win32.WM_MBUTTONDOWN
            && _onClick is { } onClick)
        {
            var info = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam);
            var button = new MouseButton((int)wParam, info.pt.X, info.pt.Y, info.time);
            _dispatcher?.TryRun("hotkey.click", () => onClick(button));
        }
        if (nCode >= 0 && (int)wParam is Win32.WM_LBUTTONDOWN or Win32.WM_RBUTTONDOWN or Win32.WM_MBUTTONDOWN && _cardWatcher is { } card)
        {
            var point = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam).pt;
            var click = new CardInput(0, true, point.X, point.Y);
            _dispatcher?.TryRun("hotkey.card", () => card(click));
        }
        // A wheel or a trackpad scroll (WO-90): over the card, it counts as reading it. Only observed, as the clicks are.
        if (nCode >= 0 && (int)wParam is Win32.WM_MOUSEWHEEL or Win32.WM_MOUSEHWHEEL && _cardWatcher is { } reader)
        {
            var point = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam).pt;
            var wheel = new CardInput(0, false, point.X, point.Y, IsWheel: true);
            _dispatcher?.TryRun("hotkey.card", () => reader(wheel));
        }
        return Win32.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    /// <summary>What a key-down types in the foreground app's keyboard layout, with the modifiers held now.</summary>
    private static TypedKey Typed(Win32.KBDLLHOOKSTRUCT info)
    {
        static bool Held(int vk) => (Win32.GetAsyncKeyState(vk) & 0x8000) != 0;
        var thread = Win32.GetWindowThreadProcessId(Win32.GetForegroundWindow(), out _);
        var layout = Win32.GetKeyboardLayout(thread);
        // Chinese, Japanese and Korean layouts come with an input method.
        var inputMethod = ((int)layout & 0x3FF) is 0x04 or 0x11 or 0x12;
        var state = new byte[256];
        foreach (var vk in new[] { 0x10, 0xA0, 0xA1, 0x11, 0xA2, 0xA3, 0x12, 0xA4, 0xA5 })
        {
            if (Held(vk)) state[vk] = 0x80;
        }
        if ((Win32.GetKeyState(0x14) & 1) != 0) state[0x14] = 1; // Caps Lock on
        var buffer = new char[8];
        var count = Win32.ToUnicodeEx(info.vkCode, info.scanCode, state, buffer, buffer.Length, Win32.TOUNICODE_NO_STATE_CHANGE, layout);
        return new TypedKey((int)info.vkCode, count > 0 ? new string(buffer, 0, count) : null,
                            Held(0x11), Held(0x12), Held(0x10), Held(Hotkey.VK_LWIN) || Held(Hotkey.VK_RWIN), inputMethod,
                            (info.flags & Win32.LLKHF_INJECTED) != 0);
    }

    /// <summary>Returns true when the event should be swallowed.</summary>
    private bool Handle(int message, Win32.KBDLLHOOKSTRUCT info)
    {
        var down = message is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN;
        var up = message is Win32.WM_KEYUP or Win32.WM_SYSKEYUP;
        if (!down && !up) return false;
        var vk = (int)info.vkCode;
        var injected = (info.flags & Win32.LLKHF_INJECTED) != 0;
        // First of all, so the keys held are known while a shortcut is being recorded too. A low-level hook gets no
        // auto-repeat flag: a key-down for a key already down is one.
        var repeat = _held.Note(vk, down, info.time);

        // A held action's shortcut let go of: told whatever else happens to its key-up (swallowed below as the rest of its press).
        if (up) LetGo(vk, HotkeyPress.TickTime(info.time, Environment.TickCount64));

        if (Recorder is { } recorder) return recorder(new KeyEvent(vk, down, injected));

        // A key whose press was swallowed (an action's shortcut, a mode chord) stays swallowed until it's let go, its
        // auto-repeats and key-up alike, whatever is held with it by then: letting go of Shift while Shift + F5 is still
        // down mustn't turn F5's repeats into the F5 that starts a dictation. Suspended or not: the focused app mustn't
        // get half a key press because Settings changed meanwhile. (The key-combination hotkey's own release, while it's
        // down, is read below.)
        var hotkey = _hotkey;
        var hotkeyHeld = _isDown && !hotkey.IsModifierOnly && vk == hotkey.KeyCode;
        if (_swallowedKeys.Contains(vk) && !hotkeyHeld)
        {
            if (up) return _swallowedKeys.Remove(vk);
            if (repeat) return true;
            // A new press: the last one's key-up went by while a shortcut was being recorded (or the hook was off).
            _swallowedKeys.Remove(vk);
        }
        // While a new hotkey is recorded too: a key that would reach the app without a swallowed chord modifier.
        if (_isSuspended) return down && KeepsFromApp(vk, repeat);

        var time = HotkeyPress.TickTime(info.time, Environment.TickCount64);
        // Ask's key, a modifier on its own (WO-105), held like a modifier-only hotkey: its press starts a question, its
        // release (read above) ends it, and it's let through, as such a hotkey is. With the hotkey held it's a mode chord,
        // if it's one, as before. Not AltGr's made-up Left Ctrl.
        if (Shortcuts.AskModifierKey is { } askKey && vk == askKey && vk != hotkey.KeyCode
            && !(IsDictationHeld && ModeChordKeys.Contains(vk)) && info.scanCode != AltGrControlScanCode)
        {
            var askHotkey = new Hotkey(askKey, HotkeyModifiers.None, true);
            if (down && _askHeldKey != vk && IsFree(_askHeldKey, vk, time))
            {
                _askHeldKey = vk;
                WatchHeld();
                HotkeyLog.Debug($"ask key down{(injected ? " (injected)" : "")}");
                Services.AppLog.Info("hotkey", "ask press");
                // Alt and Win act on their own release (menu bar / Start menu): masked as the hotkey's are (see above).
                if (askHotkey.NeedsMenuMask) Win32.PostThreadMessage(_threadId, WM_SEND_MENU_MASK, 0, 0);
                FireActionPress(() => Fire(OnAskPress, time, "shortcut.ask.press"));
            }
            else if (up && askHotkey.NeedsMenuMask)
            {
                SendMenuMask();
            }
            return false;
        }
        // A custom mode's key, a modifier on its own (WO-124), read as Ask's is.
        if (Shortcuts.ModeModifierKeys.TryGetValue(vk, out var modeSlot) && vk != hotkey.KeyCode
            && !(IsDictationHeld && ModeChordKeys.Contains(vk)) && info.scanCode != AltGrControlScanCode)
        {
            var modeHotkey = new Hotkey(vk, HotkeyModifiers.None, true);
            if (down && _modeHeldKey != vk && IsFree(_modeHeldKey, vk, time))
            {
                _modeHeldKey = vk;
                WatchHeld();
                _modeHeldSlot = modeSlot;
                Services.AppLog.Info("hotkey", $"mode {modeSlot} press");
                if (modeHotkey.NeedsMenuMask) Win32.PostThreadMessage(_threadId, WM_SEND_MENU_MASK, 0, 0);
                FireActionPress(() => Fire(OnModePress, modeSlot, time, "shortcut.mode.press"));
            }
            else if (up && modeHotkey.NeedsMenuMask)
            {
                SendMenuMask();
            }
            return false;
        }
        if (down && !repeat && !injected && _modeHeldKey >= 0 && vk != _modeHeldKey && IsModifier(_modeHeldKey) && !IsModifier(vk)
            && info.scanCode != AltGrControlScanCode)
        {
            Services.AppLog.Info("hotkey", $"other key with mode {_modeHeldSlot}'s key held");
            Fire(OnModeOtherKey, _modeHeldSlot, time, "shortcut.mode.other");
        }
        // Ask's key, a modifier on its own, held: another key from the keyboard makes a combination with it, not a question.
        if (down && !repeat && !injected && _askHeldKey >= 0 && vk != _askHeldKey && IsModifier(_askHeldKey) && !IsModifier(vk)
            && info.scanCode != AltGrControlScanCode)
        {
            HotkeyLog.Debug($"combo key (vk {vk}) with Ask's key");
            Services.AppLog.Info("hotkey", "other key with Ask's key held");
            Fire(OnAskOtherKey, time, "shortcut.ask.other");
        }
        if (hotkey.IsModifierOnly)
        {
            if (vk == hotkey.KeyCode)
            {
                if (down && !_isDown)
                {
                    _isDown = true;
                    HotkeyLog.Debug($"{hotkey.DisplayName} down{(injected ? " (injected)" : "")}");
                    // Alt and Win act on their own release (menu bar / Start menu) unless another key is seen
                    // while they're held; a harmless unassigned key tells Windows they were part of a combo.
                    // Keys sent from inside the hook can reach the system *before* the key being hooked, so a mask
                    // sent right here would land ahead of the Alt-down and do nothing: the lone Alt release would
                    // still open the menu bar of a native app, which then swallows the Ctrl+V of the paste.
                    // Send it from the hook thread's message loop instead, once this key-down has gone through.
                    if (hotkey.NeedsMenuMask) Win32.PostThreadMessage(_threadId, WM_SEND_MENU_MASK, 0, 0);
                    Services.AppLog.Info("hotkey", injected ? "press (injected)" : "press");
                    FirePress(time, Presser.Hotkey);
                }
                else if (up && _isDown)
                {
                    _isDown = false;
                    HotkeyLog.Debug($"{hotkey.DisplayName} up");
                    // And once more from inside the hook, which lands ahead of the release while the key is still
                    // held, in case the tap was too quick for the posted mask. A spare mask is harmless.
                    if (hotkey.NeedsMenuMask) SendMenuMask();
                    Services.AppLog.Info("hotkey", "release");
                    FireRelease(time, Presser.Hotkey);
                }
                // Auto-repeat while held arrives as more key-downs: ignored.
                return false;
            }
            // Before a combination with the hotkey below, which could cancel the dictation instead.
            if (down && !injected && IsSendKey(vk, repeat, time, hotkey)) return SendKeyPressed(vk);
            if (down && !injected && ModeDigitOf(vk, repeat, time, hotkey) is { } picked) return ModeDigitPressed(vk, picked, time, hotkey);
            if (vk == Hotkey.VK_ESCAPE) return HandleEscape(down) || (down && KeepsFromApp(vk, repeat));
            if (!down) return false;
            // A mode chord pressed with the hotkey counts, a modifier too (Right Alt + Shift translates), and is kept
            // from the focused app, where Shift on its own would switch a Chinese or Japanese input method between its
            // own letters and English, and Alt + Shift the keyboard layout. Not AltGr's made-up Left Ctrl (below).
            if (IsDictationHeld && !injected && !repeat && ModeChordKeys.Contains(vk) && info.scanCode != AltGrControlScanCode)
            {
                HotkeyLog.Debug($"chord key (vk {vk}) with {hotkey.DisplayName}");
                Services.AppLog.Info("hotkey", $"chord key {vk}");
                Fire(OnOtherKey, vk, time);
                return Swallow(vk);
            }
            // Shift, Ctrl… pressed with the hotkey make no combo on their own (macOS doesn't count them either). AltGr
            // layouts also send a made-up Left Ctrl with every Right Alt event, auto-repeat included, which would
            // otherwise cancel a dictation held on Right Alt.
            if (IsModifier(vk) || info.scanCode == AltGrControlScanCode) return false;
            if (_isDown)
            {
                // A real combo (Right Ctrl + C…) comes from the keyboard. Keys injected by other software at
                // the same moment (e.g. a mouse utility sending its own shortcut) don't count and must not cancel.
                if (!injected)
                {
                    HotkeyLog.Debug($"combo key (vk {vk}) with {hotkey.DisplayName}");
                    Services.AppLog.Info("hotkey", "other key with the hotkey held");
                    Fire(OnOtherKey, vk, time);
                }
                else
                {
                    HotkeyLog.Debug($"ignored injected key (vk {vk}) while {hotkey.DisplayName} is held");
                    Services.AppLog.Info("hotkey", "ignored: a key sent by another app while the hotkey is held");
                }
            }
            // After the combo above, which cancels a dictation the shortcut's modifier may have just started.
            return HandleAction(vk, repeat, time) || KeepsFromApp(vk, repeat);
        }

        // Key combination.
        if (vk == hotkey.KeyCode)
        {
            // A new press only: one that went through with another modifier (Ctrl + F5) goes on repeating without it, and the
            // focused app has to see it come up.
            if (down && (_isDown || (!repeat && CurrentModifiers() == hotkey.Modifiers)))
            {
                if (!_isDown)
                {
                    _isDown = true;
                    // Also swallowed: its key-up, should the hotkey change or recording a new one start first.
                    _swallowedKeys.Add(vk);
                    HotkeyLog.Debug($"{hotkey.DisplayName} down");
                    if ((hotkey.Modifiers & (HotkeyModifiers.Alt | HotkeyModifiers.Win)) != 0) SendMenuMask();
                    Services.AppLog.Info("hotkey", "press");
                    FirePress(time, Presser.Hotkey);
                }
                return true;
            }
            if (up && _isDown)
            {
                _isDown = false;
                _swallowedKeys.Remove(vk);
                HotkeyLog.Debug($"{hotkey.DisplayName} up");
                Services.AppLog.Info("hotkey", "release");
                FireRelease(time, Presser.Hotkey);
                return true;
            }
            // Otherwise the same key with other modifiers, which may be an action's shortcut (F5 dictates, Shift + F5 pastes).
        }
        if (down && !injected && IsSendKey(vk, repeat, time, hotkey)) return SendKeyPressed(vk);
        if (down && !injected && ModeDigitOf(vk, repeat, time, hotkey) is { } digit) return ModeDigitPressed(vk, digit, time, hotkey);
        if (vk == Hotkey.VK_ESCAPE) return HandleEscape(down) || (down && KeepsFromApp(vk, repeat));
        if (!down) return false;
        // A new press only: the repeats of one that went through before the hotkey (Shift held, then ⌥Space) go through
        // too, or the focused app would see it go down and never come up. A swallowed one's repeats went above.
        if (IsDictationHeld && !injected && !repeat && ModeChordKeys.Contains(vk) && info.scanCode != AltGrControlScanCode)
        {
            // Other keys are left alone while a key-combination hotkey is held, as they always were, but a chord counts.
            HotkeyLog.Debug($"chord key (vk {vk}) with {hotkey.DisplayName}");
            Services.AppLog.Info("hotkey", $"chord key {vk}");
            Fire(OnOtherKey, vk, time);
            return Swallow(vk);
        }
        return HandleAction(vk, repeat, time) || KeepsFromApp(vk, repeat);
    }

    /// <summary>
    /// A key going down while a chord modifier whose press was swallowed is still held: swallowed too, its repeats and
    /// key-up with it, since it would reach the app without that modifier, as another shortcut (see
    /// <see cref="HotkeyPress.KeepsFromApp"/>). Only chords swallow a modifier: an action's shortcut is never one alone.
    /// </summary>
    private bool KeepsFromApp(int vk, bool repeat)
    {
        if (!HotkeyPress.KeepsFromApp(vk, repeat, IsModifier(vk), ModeChordKeys, _swallowedKeys.Any(IsModifier))) return false;
        HotkeyLog.Debug($"key (vk {vk}) kept from the app while a chord modifier is held");
        return Swallow(vk);
    }

    /// <summary>
    /// A key going down that is an action's shortcut fires the action, and is swallowed, like the rest of its press
    /// (<see cref="_swallowedKeys"/>).
    /// </summary>
    private bool HandleAction(int vk, bool repeat, double time)
    {
        var shortcuts = Shortcuts;
        // Every key typed comes through here: with no shortcut set, nothing more is asked of the system.
        // Nor of a repeat: the focused app saw that key go down (with Ctrl, say, let go of since) and has to see it come up.
        if (repeat || shortcuts.IsEmpty || shortcuts.ActionFor(vk, (int)CurrentModifiers()) is not { } action) return false;
        HotkeyLog.Debug($"{action.RawValue()} shortcut");
        Start(action, shortcuts.Chords[action], vk, time);
        return Swallow(vk);
    }

    /// <summary>
    /// A shortcut's key or mouse button went down: what's held (dictating, a question, a mode) starts, and its release is
    /// followed too; anything else is carried out.
    /// </summary>
    private void Start(ShortcutAction action, KeyChord chord, int key, double time)
    {
        Services.AppLog.Info("hotkey", $"shortcut {action.RawValue()}{(MouseButtons.IsMouse(key) ? " (mouse)" : "")}");
        // Alt and Win act on their own release (menu bar / Start menu, or Alt + Shift switching the keyboard layout)
        // unless another key is seen while they're held, and the shortcut's key is kept from the system.
        if ((chord.Modifiers & (int)(HotkeyModifiers.Alt | HotkeyModifiers.Win)) != 0) SendMenuMask();
        if (action == ShortcutAction.Dictate)
        {
            if (!IsFree(_dictateHeldKey, key, time)) return;
            _dictateHeldKey = key;
            FirePress(time, Presser.Dictate);
        }
        else if (action == ShortcutAction.Ask)
        {
            // Held like the hotkey: its release is followed too.
            if (!IsFree(_askHeldKey, key, time)) return;
            _askHeldKey = key;
            WatchHeld();
            FireActionPress(() => Fire(OnAskPress, time, "shortcut.ask.press"));
        }
        else if (action.CustomSlot() is { } slot)
        {
            // A custom mode's key: held as Ask's is (WO-124).
            if (!IsFree(_modeHeldKey, key, time)) return;
            _modeHeldKey = key;
            WatchHeld();
            _modeHeldSlot = slot;
            FireActionPress(() => Fire(OnModePress, slot, time, "shortcut.mode.press"));
        }
        else
        {
            Fire(OnAction, action);
        }
    }

    /// <summary>
    /// Whether <paramref name="key"/> may hold what <paramref name="held"/> (-1: nothing) holds so far. One press at a time,
    /// as with the hotkey: followed instead of the first, its release would be told and the first's wouldn't, and the
    /// recording would go on (one mode's key pressed with another's held, or a shortcut changed while it's held). Once that
    /// recording is over (Esc), the key held for it makes way.
    /// </summary>
    private bool IsFree(int held, int key, double time)
    {
        if (held < 0 || held == key) return true;
        if (DictationRun is not ModeDigits.Run.Idle || Volatile.Read(ref _pressesWaiting) > 0
            || Volatile.Read(ref _actionPressesWaiting) > 0)
        {
            Services.AppLog.Info("hotkey", "ignored: another key is held for the same");
            return false;
        }
        LetGo(held, time);
        return true;
    }

    /// <summary>A key or mouse button was let go of: what it holds, if anything, ends.</summary>
    private void LetGo(int key, double time)
    {
        if (key == _formerKey)
        {
            _formerKey = -1;
            Services.AppLog.Info("hotkey", "release of the hotkey as it was");
            FireRelease(time, Presser.Former);
        }
        if (key == _dictateHeldKey)
        {
            _dictateHeldKey = -1;
            Services.AppLog.Info("hotkey", "dictate release");
            FireRelease(time, Presser.Dictate);
        }
        if (key == _askHeldKey)
        {
            _askHeldKey = -1;
            HotkeyLog.Debug("ask shortcut up");
            Services.AppLog.Info("hotkey", "ask release");
            Fire(OnAskRelease, time, "shortcut.ask.release");
        }
        if (key == _modeHeldKey)
        {
            _modeHeldKey = -1;
            Services.AppLog.Info("hotkey", $"mode {_modeHeldSlot} release");
            Fire(OnModeRelease, _modeHeldSlot, time, "shortcut.mode.release");
        }
    }

    /// <summary>A mouse button went down or up. Returns whether its message, when it has one, should be swallowed. Hook thread.</summary>
    private bool HandleButton(int code, bool down, MouseButtonTracker.Source source, double time)
    {
        var outcome = _buttons.Note(code, down, source, time);
        var isSystem = source == MouseButtonTracker.Source.System;
        if (!down)
        {
            if (outcome == MouseButtonTracker.Outcome.Release) LetGo(code, time);
            return isSystem && _swallowedButtons.Remove(code);
        }
        if (_recorder is { } recorder)
        {
            // The same click seen the other way is told of once.
            var taken = outcome == MouseButtonTracker.Outcome.Ignore || recorder(new KeyEvent(code, true, false));
            if (taken && isSystem) _swallowedButtons.Add(code);
            return taken;
        }
        if (_isSuspended) return false;
        var shortcuts = _shortcuts;
        if (!shortcuts.UsesMouse || shortcuts.ActionFor(code, (int)CurrentModifiers()) is not { } action) return false;
        if (isSystem) _swallowedButtons.Add(code);
        if (outcome == MouseButtonTracker.Outcome.Press) Start(action, shortcuts.Chords[action], code, time);
        return true;
    }

    /// <summary>The dictation key, or the other way to dictate, is held.</summary>
    private bool IsDictationHeld => _isDown || _dictateHeldKey >= 0;

    /// <summary>The modifiers that come with what's held to dictate.</summary>
    private HotkeyModifiers HeldModifiers(Hotkey hotkey)
    {
        var held = _isDown ? hotkey.HeldModifiers : HotkeyModifiers.None;
        if (_dictateHeldKey >= 0 && _shortcuts.Chords.TryGetValue(ShortcutAction.Dictate, out var chord)) held |= (HotkeyModifiers)chord.Modifiers;
        return held;
    }

    /// <summary>
    /// Whether a key going down is the send key while recording (see <see cref="RecordingSendKey"/>): not an auto-repeat,
    /// and not right with the hotkey still held (Right Ctrl + Enter…), which is left as it was. Only from the keyboard (the
    /// caller checks): an Enter other software sends meanwhile is its own, and goes through.
    /// </summary>
    private bool IsSendKey(int vk, bool repeat, double time, Hotkey hotkey)
    {
        var key = RecordingSendKey;
        if (key == SendKey.Off || repeat) return false;
        // Every key typed while recording comes through here: the modifiers are only asked for Enter.
        if (!SendKeyText.Codes.ReturnKeys.Contains(vk)) return false;
        if (!key.Matches(vk, (int)CurrentModifiers(), (int)HeldModifiers(hotkey), SendKeyText.Codes)) return false;
        return !(IsDictationHeld && SendKeys.IsCombination(_pressedAt, time));
    }

    /// <summary>The send key ends the recording, and its key-down, auto-repeats and key-up are kept from the focused app.</summary>
    private bool SendKeyPressed(int vk)
    {
        HotkeyLog.Debug("send key");
        Services.AppLog.Info("hotkey", "send key");
        Fire(OnSendKey, "hotkey.send");
        return Swallow(vk);
    }

    /// <summary>
    /// The digit a key going down picks a mode with (WO-207), when it's the dictation's (see <see cref="ModeDigits.Takes"/>);
    /// null for any other key, and always between dictations. Not an auto-repeat: the focused app has seen that key go down,
    /// and must see it come up. Before a combination with the hotkey, which would cancel the dictation, and an action's
    /// shortcut on the same keys, which does nothing while a dictation runs.
    /// </summary>
    private int? ModeDigitOf(int vk, bool repeat, double time, Hotkey hotkey)
    {
        // Every key typed comes through here: nothing is asked of the system unless a digit could count.
        if (!ModeDigitsOffered || repeat || ModeDigits.DigitOf(vk) is not { } digit) return null;
        var run = DictationRun;
        var starting = Volatile.Read(ref _pressesWaiting) > 0;
        if (run is ModeDigits.Run.Idle && !starting) return null;
        // Its release may have been missed (the hook was off for a while): a digit typed on its own is the app's.
        var byHotkey = _isDown && HotkeyMayBeHeld(hotkey);
        var held = byHotkey || _dictateHeldKey >= 0;
        var modifiers = CurrentModifiers();
        // AltGr types characters with digits (AltGr + 2 on a French keyboard) and reads as Ctrl + Alt: never a hands-free
        // recording's Ctrl + Alt.
        if (!held && (Win32.GetAsyncKeyState(Hotkey.VK_RMENU) & 0x8000) != 0 && modifiers.HasFlag(HotkeyModifiers.Control)) return null;
        // Nor the keypad with Alt, which types a character by its code (Alt + 0233, é).
        if (!held && ModeDigits.IsKeypad(vk) && modifiers.HasFlag(HotkeyModifiers.Alt)) return null;
        var press = new ModeDigits.Press(run, starting, held, time - _pressedAt, !byHotkey || !hotkey.IsModifierOnly,
                                         (int)modifiers, (int)(byHotkey ? hotkey.HeldModifiers : HeldModifiers(hotkey)), (int?)hotkey.DigitModifiers);
        return ModeDigits.Takes(press, true) ? digit : null;
    }

    /// <summary>The digit goes to the dictation, and its key-down, auto-repeats and key-up are kept from the focused app.</summary>
    private bool ModeDigitPressed(int vk, int digit, double time, Hotkey hotkey)
    {
        HotkeyLog.Debug($"mode digit {digit} with {hotkey.DisplayName}");
        Services.AppLog.Info("hotkey", $"mode digit {digit}");
        // Alt and Win act on their own release unless another key is seen while they're held, and this one is kept back. A
        // modifier on its own as the hotkey was masked as it went down.
        if (!hotkey.IsModifierOnly && (hotkey.Modifiers & (HotkeyModifiers.Alt | HotkeyModifiers.Win)) != 0) SendMenuMask();
        Fire(OnModeDigit, digit, time, "hotkey.mode-digit");
        return Swallow(vk);
    }

    private bool Swallow(int vk)
    {
        _swallowedKeys.Add(vk);
        return true;
    }

    /// <summary>
    /// Waits until none of <paramref name="shortcut"/>'s keys is physically held any more (its key, and any of Ctrl, Alt,
    /// Shift and Win): a Ctrl+V sent meanwhile would be read together with them, as another shortcut altogether. Returns
    /// false when they're still held after <paramref name="timeout"/>, or once <paramref name="cancellationToken"/> is
    /// cancelled. The key itself is followed through the hook: its presses were swallowed, so <c>GetAsyncKeyState</c>
    /// never heard of them (modifiers always go through, except a mode chord's: <paramref name="alsoKeys"/>, followed the
    /// same way).
    /// </summary>
    public async Task<bool> WaitForRelease(Hotkey shortcut, TimeSpan timeout, IReadOnlyCollection<int>? alsoKeys = null,
                                           CancellationToken cancellationToken = default)
    {
        var clock = Stopwatch.StartNew();
        while (!cancellationToken.IsCancellationRequested)
        {
            var now = unchecked((uint)Environment.TickCount);
            var keyHeld = (!shortcut.IsModifierOnly && _held.IsHeld(shortcut.KeyCode, now))
                          || (alsoKeys?.Any(key => _held.IsHeld(key, now)) ?? false);
            if (CurrentModifiers() == HotkeyModifiers.None && !keyHeld) return true;
            if (clock.Elapsed >= timeout) return false;
            try { await Task.Delay(20, cancellationToken); } catch (OperationCanceledException) { return false; }
        }
        return false;
    }

    /// <summary>
    /// The same for Ctrl, Alt, Shift and Win alone: what a paste waits for when it can't be told which key, if any, is still
    /// held from the recording. Another key held changes nothing about a Ctrl+V.
    /// </summary>
    public Task<bool> WaitForModifiers(TimeSpan timeout, CancellationToken cancellationToken) =>
        WaitForRelease(new Hotkey(0, HotkeyModifiers.None, true), timeout, cancellationToken: cancellationToken);

    /// <summary>The scan code of the Left Ctrl that AltGr layouts send along with Right Alt.</summary>
    private const uint AltGrControlScanCode = 0x21D;

    /// <summary>Shift, Ctrl, Alt or Win, either side or the side-less code.</summary>
    private static bool IsModifier(int vk) => vk is >= 0x10 and <= 0x12 || Hotkey.ModifierKeys.ContainsKey(vk);

    /// <summary>Esc cancels a dictation under way; returns whether the key is swallowed (see <see cref="SwallowsEscape"/>).</summary>
    private bool HandleEscape(bool down)
    {
        if (!down)
        {
            var swallowed = _escapeSwallowed;
            _escapeSwallowed = false;
            return swallowed;
        }
        if (_escapeSwallowed) return true; // auto-repeat of a swallowed Esc
        // Only while a dictation is under way: every Esc typed otherwise isn't worth a line.
        // Read before it's passed on: the UI thread may have stopped what it stops, and turned it off, by the next line.
        var swallows = SwallowsEscape;
        if (swallows) Services.AppLog.Info("hotkey", "escape");
        Fire(OnEscape, "hotkey.escape");
        _escapeSwallowed = swallows;
        return _escapeSwallowed;
    }

    public static HotkeyModifiers CurrentModifiers()
    {
        static bool Held(int vk) => (Win32.GetAsyncKeyState(vk) & 0x8000) != 0;
        var mods = HotkeyModifiers.None;
        if (Held(0x11)) mods |= HotkeyModifiers.Control;
        if (Held(0x12)) mods |= HotkeyModifiers.Alt;
        if (Held(0x10)) mods |= HotkeyModifiers.Shift;
        if (Held(Hotkey.VK_LWIN) || Held(Hotkey.VK_RWIN)) mods |= HotkeyModifiers.Win;
        return mods;
    }

    /// <summary>VK 0xE8 is unassigned: apps ignore it, but Windows sees Alt / Win used in a combination.</summary>
    private static void SendMenuMask()
    {
        var inputs = new[] { Win32.Key(0xE8, up: false), Win32.Key(0xE8, up: true) };
        Win32.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Win32.INPUT>());
    }

    // The callbacks run on the UI thread a moment after the hook returns, each marked as the UI thread's step (see
    // AppLog.Step): a press that hangs the app (starting the microphone, say) is named by the hang watch.

    /// <summary>
    /// The press of the hotkey, or of the other way to dictate, and once the session has had it, that it has. Nothing while
    /// the other one is held: one press at a time.
    /// </summary>
    private void FirePress(double time, Presser by)
    {
        if (_dispatcher is not { } dispatcher) return;
        WatchHeld();
        lock (_presserLock)
        {
            if (_presser != Presser.None)
            {
                Services.AppLog.Info("hotkey", "ignored: already held the other way");
                return;
            }
            _presser = by;
        }
        _pressedAt = time;
        Interlocked.Increment(ref _pressesWaiting);
        Fire(OnPress, time, "hotkey.press");
        if (!dispatcher.TryEnqueue(DispatcherQueuePriority.High, () => Interlocked.Decrement(ref _pressesWaiting)))
        {
            Interlocked.Decrement(ref _pressesWaiting);
        }
    }

    /// <summary>The press of Ask's key or a mode's, and once the session has had it, that it has.</summary>
    private void FireActionPress(Action fire)
    {
        if (_dispatcher is not { } dispatcher) return;
        Interlocked.Increment(ref _actionPressesWaiting);
        fire();
        if (!dispatcher.TryEnqueue(DispatcherQueuePriority.High, () => Interlocked.Decrement(ref _actionPressesWaiting)))
        {
            Interlocked.Decrement(ref _actionPressesWaiting);
        }
    }

    private void FireRelease(double time, Presser by)
    {
        lock (_presserLock)
        {
            if (_presser != by) return;
            _presser = Presser.None;
        }
        Fire(OnRelease, time, "hotkey.release");
    }

    private void Fire(Action? callback, string step)
    {
        if (callback != null) Deliver(step, callback);
    }

    private void Fire(Action<double>? callback, double time, string step)
    {
        if (callback != null) Deliver(step, () => callback(time));
    }

    private void Fire(Action<int, double>? callback, int key, double time)
    {
        if (callback != null) Deliver("hotkey.other-key", () => callback(key, time));
    }

    private void Fire(Action<int, double>? callback, int slot, double time, string step)
    {
        if (callback != null) Deliver(step, () => callback(slot, time));
    }

    private void Fire(Action<ShortcutAction>? callback, ShortcutAction action)
    {
        if (callback != null) Deliver("shortcut." + action.RawValue(), () => callback(action));
    }

    /// <summary>A press that fails (a full disk as the recording starts, say) is logged, and the next one still works.</summary>
    private void Deliver(string step, Action callback) => _dispatcher?.TryRun(step, () =>
    {
        using (AppLog.During(step)) callback();
    }, DispatcherQueuePriority.High);
}

/// <summary>Debug log of hotkey events (see <see cref="Services.AppLog"/>).</summary>
public static class HotkeyLog
{
    public static void Debug(string text) => Services.AppLog.Debug("hotkey", text);
}
