using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using OpenTypeless.Native;
using TypelessCore;

namespace OpenTypeless.Input;

/// <summary>
/// <c>OpenTypeless.exe --mouse-probe &lt;file.txt&gt; [seconds]</c>: writes what each mouse button pressed sends, as the app would
/// record it, for a mouse whose button can't be recorded. With <c>--simulate</c> it sends presses itself, through the system to
/// the app's own hooks, and checks what comes of them (CI runs it). As macOS' <c>MouseProbe</c>.
/// </summary>
internal static class MouseProbe
{
    private static readonly object Gate = new();

    public static async Task Run(string file, double seconds, bool simulate)
    {
        var lines = new List<string>();
        void Say(string line)
        {
            lock (Gate)
            {
                lines.Add(line);
                File.WriteAllLines(file, lines);
            }
        }
        try
        {
            if (simulate) Program.SnapshotExitCode = await Simulate(Say);
            else await Listen(seconds, Say);
        }
        catch (Exception error)
        {
            Program.SnapshotExitCode = 1;
            Say(error.ToString());
        }
        finally
        {
            await Task.Delay(200); // the log's last lines
            Application.Current.Exit();
        }
    }

    private static async Task Listen(double seconds, Action<string> say)
    {
        var monitor = HotkeyMonitor.Shared;
        LogitechMouse.Shared.OnStatus = text => say("  Logitech: " + text);
        monitor.Recorder = key =>
        {
            var isMouse = MouseButtons.IsMouse(key.VirtualKey);
            if (isMouse)
            {
                say($"  {Hotkey.MouseName(key.VirtualKey)} ({(MouseButtons.LogitechControl(key.VirtualKey) is { } control ? $"Logitech control 0x{control:X}" : "a mouse button")})");
            }
            // A mouse's software may make a button press a key instead. Keys that type something aren't written down.
            else if (key.IsDown && Hotkey.IsFunctionKey(key.VirtualKey))
            {
                say($"  a key: {Hotkey.Label(key.VirtualKey)}{(key.IsInjected ? ", sent by software" : "")}");
            }
            return isMouse;
        };
        monitor.Start();
        say($"OpenTypeless mouse probe — {Environment.OSVersion}");
        say($"Press the mouse's buttons, one at a time, for {seconds:0} s…");
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        monitor.Recorder = null;
        say("A button that wrote nothing is kept by the mouse's own software: set it to “Do nothing” there, or to a key such as F13.");
    }

    /// <summary>0 when everything came out as it should, 1 when not, 2 when the system lets no input through.</summary>
    private static async Task<int> Simulate(Action<string> say)
    {
        // What the app in front would get: a hook from before the app's own hears only what those let through.
        var passed = new List<string>();
        using var front = new Front(what => { lock (passed) passed.Add(what); });
        await front.Ready;
        // What's sent at all, before anything could keep it.
        await Press(6, false);
        if (passed.Count == 0)
        {
            say("mouse simulation: this desktop takes no input");
            return 2;
        }

        var heard = new List<string>();
        var monitor = HotkeyMonitor.Shared;
        monitor.OnPress = _ => heard.Add("press");
        monitor.OnRelease = _ => heard.Add("release");
        monitor.OnAskPress = _ => heard.Add("ask press");
        monitor.OnAskRelease = _ => heard.Add("ask release");
        monitor.OnAction = action => heard.Add(action.RawValue());
        monitor.Shortcuts = Map((ShortcutAction.Dictate, Hotkey.Mouse(MouseButtons.Back)), (ShortcutAction.Ask, Hotkey.Mouse(MouseButtons.Forward)),
                                (ShortcutAction.PasteLastDictation, Hotkey.Mouse(MouseButtons.Middle, HotkeyModifiers.Control)));
        monitor.Start();
        await Task.Delay(1000);

        var failures = 0;
        async Task Check(string name, string[] wantedHeard, string[] wantedPassed, Func<Task> steps)
        {
            heard.Clear();
            lock (passed) passed.Clear();
            await steps();
            await Task.Delay(200);
            string[] through;
            lock (passed) through = passed.ToArray();
            var good = heard.SequenceEqual(wantedHeard) && through.SequenceEqual(wantedPassed);
            if (!good) failures++;
            say($"{(good ? "ok  " : "FAIL")} {name}: heard [{string.Join(", ", heard)}], the app in front got [{string.Join(", ", through)}]");
        }
        await Check("the back button held", ["press", "release"], [], () => Press(4, true));
        await Check("the forward button, Ask's", ["ask press", "ask release"], [], () => Press(5, true));
        await Check("the middle button, no shortcut alone", [], ["button 3 down", "button 3 up"], () => Press(3, false));
        await Check("Ctrl and the middle button", ["pasteLastDictation"], [], async () =>
        {
            Key(0x11, true);
            await Press(3, false);
            Key(0x11, false);
        });

        // A button that the mouse's software makes press F13.
        monitor.Shortcuts = Map((ShortcutAction.Dictate, new Hotkey(0x7C, HotkeyModifiers.None, false, "F13")));
        await Task.Delay(300);
        await Check("F13 from the mouse's software", ["press", "release"], [], async () =>
        {
            Key(0x7C, true);
            await Task.Delay(300);
            Key(0x7C, false);
        });
        await Check("the back button, no shortcut any more", [], ["button 4 down", "button 4 up"], () => Press(4, false));
        say(failures == 0 ? "mouse simulation: all as it should be" : $"mouse simulation: {failures} wrong");
        return failures == 0 ? 0 : 1;
    }

    private static ShortcutMap Map(params (ShortcutAction Action, Hotkey Keys)[] shortcuts) =>
        new(shortcuts.ToDictionary(pair => pair.Action, pair => pair.Keys.Chord));

    private static async Task Press(int number, bool held)
    {
        // Button 6 isn't one Windows knows: the wheel's sideways notch instead, which no shortcut takes.
        if (number == 6)
        {
            Mouse(0x1000, 120);
            await Task.Delay(300);
            return;
        }
        var (down, up, data) = number == 3 ? (0x0020u, 0x0040u, 0u) : (0x0080u, 0x0100u, (uint)(number - 3));
        Mouse(down, data);
        await Task.Delay(held ? 400 : 50);
        Mouse(up, data);
    }

    private static void Mouse(uint flags, uint data) => Send(new Win32.INPUT
    {
        type = 0, // INPUT_MOUSE
        u = new Win32.InputUnion { mi = new Win32.MOUSEINPUT { dwFlags = flags, mouseData = data } },
    });

    private static void Key(ushort vk, bool down)
    {
        var key = Win32.Key(vk, up: !down);
        key.u.ki.dwExtraInfo = 0; // not one of the app's own, which its hook passes by
        Send(key);
    }

    private static void Send(Win32.INPUT input) => Win32.SendInput(1, [input], Marshal.SizeOf<Win32.INPUT>());

    /// <summary>A mouse hook on a thread of its own, older than the app's, so Windows calls it last.</summary>
    private sealed class Front : IDisposable
    {
        private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Win32.LowLevelMouseProc _proc;
        private uint _threadId;

        public Task Ready => _ready.Task;

        public Front(Action<string> onButton)
        {
            _proc = (code, message, data) =>
            {
                if (code >= 0)
                {
                    var high = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(data).mouseData >> 16;
                    string? what = (int)message switch
                    {
                        Win32.WM_MBUTTONDOWN => "button 3 down",
                        Win32.WM_MBUTTONUP => "button 3 up",
                        Win32.WM_XBUTTONDOWN => $"button {high + 3} down",
                        Win32.WM_XBUTTONUP => $"button {high + 3} up",
                        Win32.WM_MOUSEHWHEEL => "wheel",
                        _ => null,
                    };
                    if (what != null) onButton(what);
                }
                return Win32.CallNextHookEx(0, code, message, data);
            };
            new Thread(() =>
            {
                _threadId = Win32.GetCurrentThreadId();
                var hook = Win32.SetWindowsHookExMouse(Win32.WH_MOUSE_LL, _proc, Win32.GetModuleHandle(null), 0);
                _ready.SetResult();
                while (Win32.GetMessage(out var message, 0, 0, 0) > 0 && message.message != Win32.WM_APP) { }
                Win32.UnhookWindowsHookEx(hook);
            }) { IsBackground = true, Name = "mouse probe" }.Start();
        }

        public void Dispose() => Win32.PostThreadMessage(_threadId, Win32.WM_APP, 0, 0);
    }
}
