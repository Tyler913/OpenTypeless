using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenTypeless.Native;
using TypelessCore;

namespace OpenTypeless.Input;

/// <summary>
/// Inserts text at the cursor of the foreground app by pasting it.
///
/// The text goes on the clipboard with *delayed rendering*: Windows asks this app for it (WM_RENDERFORMAT)
/// only when some app actually reads it. That tells us whether Ctrl+V landed, even in browsers, Electron apps
/// and elevated windows that UI Automation can't see into. If it landed, the previous clipboard is restored;
/// if nothing asked for the text, it's left on the clipboard for the user to paste themselves. Reads by clipboard
/// monitors are told from the paste's by <see cref="PasteReads"/>.
/// </summary>
public static class TextInserter
{
    public enum Outcome
    {
        /// <summary>
        /// The foreground app read the text in response to Ctrl+V, or was sent Ctrl+V with the text on the clipboard where
        /// its read can't be seen (see <see cref="PasteReads.Unseen"/>).
        /// </summary>
        Pasted,
        /// <summary>Ctrl+V was sent but nothing read the text; it's on the clipboard.</summary>
        NotPasted,
        /// <summary>Nothing was pasted, and the text isn't on the clipboard either: another app holds it, or put its own content there.</summary>
        NotCopied,
        /// <summary>
        /// The paste was no longer wanted when Ctrl+V was due, so it wasn't sent; the clipboard is as it was (or holds
        /// the text, when it wasn't to be restored).
        /// </summary>
        Skipped,
    }

    /// <summary>The window that owns our clipboard writes (the tray's message window), and receives WM_RENDERFORMAT.</summary>
    public static nint ClipboardOwner { get; set; }

    /// <summary>How long to wait for the target app to read the clipboard after Ctrl+V.</summary>
    private static readonly TimeSpan PasteTimeout = TimeSpan.FromMilliseconds(1200);

    /// <summary>The text on offer while a paste is in flight. UI thread only (the owner window lives there).</summary>
    private sealed class Promise(string text, PasteReads reads)
    {
        /// <summary>What a read gets: the text, or its plain version once it no longer suits the cursor.</summary>
        public string Text { get; set; } = text;
        /// <summary>Who has read it, and so whether the paste landed.</summary>
        public PasteReads Reads { get; } = reads;
        /// <summary>The clipboard's sequence number once our entry is in place (rendering the data may bump it).</summary>
        public uint Sequence { get; set; }
    }

    private static Promise? _promise;

    /// <summary>Whether the clipboard still holds what <paramref name="promise"/> put there.</summary>
    private static bool IsOurs(Promise promise) => _promise == promise && Win32.GetClipboardSequenceNumber() == promise.Sequence;

    private const string LeftAlone = "changed by another app, left alone";

    /// <summary>
    /// Tries <paramref name="attempt"/>, which fails while another app has the clipboard open, until it works or about two
    /// seconds have gone, with the UI thread free in between. Stops once <paramref name="wanted"/>, asked before each try,
    /// says no. Returns whether it worked. The first try is made at once: nothing else runs before it.
    /// </summary>
    private static async Task<bool> Persist(string step, Func<bool> attempt, Func<bool>? wanted = null)
    {
        var clock = Stopwatch.StartNew();
        while (wanted == null || wanted())
        {
            bool done;
            using (Services.AppLog.During(step)) done = attempt();
            if (done) return true;
            if (!ClipboardKeep.TriesAgain(ClipboardKeep.Gap.Busy, clock.Elapsed)) return false;
            await Task.Delay(ClipboardKeep.RetryDelay);
        }
        return false;
    }

    /// <summary>
    /// The user's clipboard, to put back later. Tried again while another app has it open, or its owner is still making
    /// what it holds (what it made for the last try is there at once for the next). Ask <see cref="ClipboardSnapshot.Gap"/>
    /// before counting on it.
    /// </summary>
    private static async Task<ClipboardSnapshot> TakeSnapshot()
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            ClipboardSnapshot snapshot;
            using (Services.AppLog.During("clipboard.snapshot")) snapshot = ClipboardSnapshot.Take();
            if (!ClipboardKeep.TriesAgain(snapshot.Gap, clock.Elapsed)) return snapshot;
            await Task.Delay(ClipboardKeep.RetryDelay);
        }
    }

    /// <summary>
    /// Puts back what the user had (<paramref name="saved"/>), or else leaves <paramref name="plain"/> there, in place of
    /// the text on offer. The offer stands until that has worked, so a clipboard another app holds open loses nothing:
    /// still held after two seconds, the text stays on offer. Returns what became of it, for the log:
    /// <paramref name="done"/> when it worked.
    /// </summary>
    private static async Task<string> TakeBack(Promise promise, ClipboardSnapshot? saved, string plain, string done)
    {
        // Emptying the clipboard takes the offer off it (WM_DESTROYCLIPBOARD); until then it's ours.
        if (await Persist("clipboard.restore", () => saved?.Restore() ?? ClipboardSnapshot.SetText(plain, transient: false, attempts: 1),
                          () => IsOurs(promise)))
        {
            if (_promise == promise) _promise = null;
            return done;
        }
        if (!IsOurs(promise)) return LeftAlone;
        promise.Text = plain;
        return "still offers the text: another app holds it open";
    }

    /// <param name="shouldPaste">
    /// Asked before the clipboard is touched, and again right before Ctrl+V goes out (the dictation may have been
    /// cancelled, or focus moved, while the clipboard was being prepared).
    /// </param>
    /// <param name="fallback">
    /// The plain version of <paramref name="text"/>, when that was fitted to the text around the cursor (see
    /// InsertionJoiner): what's left on the clipboard whenever the text stays there, and what's pasted after all when
    /// <paramref name="stillFits"/>, asked right before Ctrl+V, says the cursor has moved since.
    /// </param>
    /// <remarks>
    /// Each insertion is one line in the log: how it ended, how long it took, and what became of the clipboard (never
    /// the text). The clipboard's snapshot, its write and its restore are marked as the UI thread's step
    /// (<see cref="Services.AppLog.Step"/>), since a huge clipboard or a slow clipboard monitor can hold the UI thread there.
    /// </remarks>
    public static async Task<Outcome> Insert(string text, bool restoreClipboard, Func<bool>? shouldPaste = null,
                                             string? fallback = null, Func<Task<bool>>? stillFits = null)
    {
        var clock = Stopwatch.StartNew();
        var reads = new PasteReads();
        var (outcome, clipboard) = await Paste(text, reads, restoreClipboard, shouldPaste, fallback, stillFits);
        var name = outcome.ToString();
        var others = (reads.TurnedAway ? ", a monitor's read turned away" : "") + (reads.Unseen ? ", read before the paste could be seen" : "");
        Services.AppLog.Info("insert", $"paste {char.ToLowerInvariant(name[0])}{name[1..]} in {(long)clock.Elapsed.TotalMilliseconds} ms, clipboard {clipboard}{others}");
        return outcome;
    }

    /// <summary><see cref="Insert"/>'s work: its outcome, and what became of the clipboard, for the log.</summary>
    private static async Task<(Outcome, string)> Paste(string text, PasteReads reads, bool restoreClipboard, Func<bool>? shouldPaste,
                                                      string? fallback, Func<Task<bool>>? stillFits)
    {
        var plain = fallback ?? text;
        if (shouldPaste?.Invoke() == false) return (Outcome.Skipped, "untouched");
        if (ClipboardOwner == 0)
        {
            // No owner window (never in the app itself): paste eagerly and assume it landed.
            if (!await Copy(plain != text && stillFits != null && !await stillFits() ? plain : text)) return (Outcome.NotCopied, "held by another app");
            await Task.Delay(60);
            if (shouldPaste?.Invoke() == false) return (Outcome.Skipped, "holds the text");
            PostControlV();
            return (Outcome.Pasted, "holds the text (no owner window)");
        }

        // What can't be kept whole isn't put back: the text stays there instead, as with "Restore clipboard" off.
        ClipboardSnapshot? saved = null;
        var afterwards = "holds the text (restore is off)";
        if (restoreClipboard)
        {
            var snapshot = await TakeSnapshot();
            if (shouldPaste?.Invoke() == false) return (Outcome.Skipped, "untouched");
            if (snapshot.Gap == ClipboardKeep.Gap.None) saved = snapshot;
            afterwards = saved != null ? "restored" : $"holds the text (what was there couldn't be kept: {snapshot.Gap})";
        }
        if (!await Persist("clipboard.write", () => ClipboardSnapshot.OfferText(ClipboardOwner), () => shouldPaste?.Invoke() != false))
        {
            if (shouldPaste?.Invoke() == false) return (Outcome.Skipped, "held by another app");
            return CopyToClipboard(plain) ? (Outcome.NotPasted, "holds the text (couldn't offer it)") : (Outcome.NotCopied, "held by another app");
        }
        // Set only after offering: emptying the clipboard tells its previous owner (often this app) it's gone.
        var promise = new Promise(text, reads) { Sequence = Win32.GetClipboardSequenceNumber() };
        _promise = promise;

        await Task.Delay(60);
        if (plain != text && stillFits != null && !await stillFits()) promise.Text = plain;
        if (shouldPaste?.Invoke() == false)
        {
            return (Outcome.Skipped, IsOurs(promise) ? await TakeBack(promise, saved, plain, afterwards) : LeftAlone);
        }
        // Another app may have put its own entry there by now. With the same text (a clipboard tool that writes back what it
        // read), Ctrl+V still pastes it, only unseen.
        var replaced = !IsOurs(promise);
        var holdsText = !replaced || ClipboardSnapshot.ReadText() == promise.Text;
        reads.Armed = true;
        using (Services.AppLog.During("paste.post")) PostControlV();

        // With no read to go by, the whole timeout passes before the clipboard is touched, so a slow app still finds the text.
        var clock = Stopwatch.StartNew();
        while (!reads.Landed && clock.Elapsed < PasteTimeout && _promise == promise)
        {
            await Task.Delay(20);
        }
        var pasted = reads.Landed || holdsText && (reads.Unseen || replaced);
        // Someone else changed the clipboard meanwhile: leave their content alone.
        if (!IsOurs(promise)) return (pasted ? Outcome.Pasted : Unpasted(), LeftAlone);

        if (pasted)
        {
            // Let the app finish reading any other formats before swapping the clipboard.
            await Task.Delay(150);
            return (Outcome.Pasted, IsOurs(promise) ? await TakeBack(promise, saved, plain, afterwards) : LeftAlone);
        }
        // Nothing pasted: replace the promise with a plain copy so the text stays available (and
        // clipboard history may record it) after this app stops serving it.
        var left = await TakeBack(promise, null, plain, "holds the text");
        return (left == LeftAlone ? Unpasted() : Outcome.NotPasted, left);

        // With another app's entry in place of ours, the text is there only if that entry is the same text.
        Outcome Unpasted() => ClipboardSnapshot.ReadText() is { } now && (now == promise.Text || now == plain) ? Outcome.NotPasted : Outcome.NotCopied;
    }

    /// <summary>
    /// Puts <paramref name="text"/> on the clipboard now, for a button that copies. Returns whether it's there: another app
    /// holding the clipboard open is waited for only briefly (the UI thread waits); <see cref="Copy"/> tries for longer.
    /// </summary>
    public static bool CopyToClipboard(string text) => ClipboardSnapshot.SetText(text, transient: false);

    /// <summary>
    /// Puts <paramref name="text"/> on the clipboard, trying for about two seconds while another app holds it open, or until
    /// <paramref name="wanted"/> says no. Returns whether it's there: only then may the capsule say "Copied". Done by the
    /// time it returns when nothing holds the clipboard.
    /// </summary>
    public static async Task<bool> Copy(string text, Func<bool>? wanted = null)
    {
        var copied = await Persist("clipboard.write", () => ClipboardSnapshot.SetText(text, transient: false, attempts: 1), wanted);
        if (!copied) Services.AppLog.Info("insert", "copy failed: another app holds the clipboard, or it's no longer wanted");
        return copied;
    }

    /// <summary>
    /// Presses Enter in the foreground app, with <paramref name="modifiers"/> held (Shift + Enter, Ctrl + Enter; only those
    /// two), after a paste, to send what was inserted, unless <paramref name="shouldPress"/> says it's no longer wanted by
    /// then. Returns whether it was pressed.
    /// </summary>
    public static async Task<bool> PressEnter(Func<bool>? shouldPress = null, HotkeyModifiers modifiers = HotkeyModifiers.None)
    {
        // Let the app take in the pasted text first (web apps update their state asynchronously).
        await Task.Delay(120);
        if (shouldPress?.Invoke() == false)
        {
            Services.AppLog.Info("insert", "enter not pressed: no longer wanted");
            return false;
        }
        Services.AppLog.Info("insert", "enter pressed");
        // The modifiers go down around Enter, as a keyboard sends them: a key event here carries none of its own.
        var held = new List<ushort>();
        if (modifiers.HasFlag(HotkeyModifiers.Control)) held.Add(Win32.VK_CONTROL);
        if (modifiers.HasFlag(HotkeyModifiers.Shift)) held.Add(Win32.VK_SHIFT);
        var inputs = new List<Win32.INPUT>();
        foreach (var vk in held) inputs.Add(Win32.Key(vk, up: false));
        inputs.Add(Win32.Key(Win32.VK_RETURN, up: false));
        inputs.Add(Win32.Key(Win32.VK_RETURN, up: true));
        for (var i = held.Count - 1; i >= 0; i--) inputs.Add(Win32.Key(held[i], up: true));
        Win32.SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<Win32.INPUT>());
        return true;
    }

    /// <summary>
    /// A snippet's <c>{cursor}</c> (WO-94): presses ← <paramref name="count"/> times in the app in front once the paste is
    /// in, unless <paramref name="shouldMove"/> says it's no longer wanted by then. Not while a modifier is still held (the
    /// hotkey's Ctrl would make it Ctrl+←, a word at a time), nor past <see cref="MaxCaretMoves"/>: then the caret is left
    /// at the end. Returns whether it moved.
    /// </summary>
    public static async Task<bool> MoveCaretLeft(int count, Func<bool>? shouldMove = null)
    {
        if (count <= 0 || count > MaxCaretMoves) return false;
        await Task.Delay(80);
        if (shouldMove?.Invoke() == false) return false;
        foreach (var modifier in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }) // Shift, Ctrl, Alt, the Windows keys
        {
            if ((Win32.GetAsyncKeyState(modifier) & 0x8000) != 0)
            {
                Services.AppLog.Info("insert", "caret left at the end: a modifier is held");
                return false;
            }
        }
        var inputs = new List<Win32.INPUT>(count * 2);
        for (var i = 0; i < count; i++)
        {
            inputs.Add(Win32.Key(Win32.VK_LEFT, up: false, extended: true));
            inputs.Add(Win32.Key(Win32.VK_LEFT, up: true, extended: true));
        }
        Win32.SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<Win32.INPUT>());
        Services.AppLog.Info("insert", "caret moved back for a snippet's cursor");
        return true;
    }

    public const int MaxCaretMoves = 1000;

    /// <summary>Ctrl+Z in the app in front: its own Undo, which takes back what was just pasted.</summary>
    public static void PressUndo()
    {
        Services.AppLog.Info("insert", "undo pressed");
        Win32.INPUT[] inputs =
        [
            Win32.Key(Win32.VK_CONTROL, up: false),
            Win32.Key(Win32.VK_Z, up: false),
            Win32.Key(Win32.VK_Z, up: true),
            Win32.Key(Win32.VK_CONTROL, up: true),
        ];
        Win32.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Win32.INPUT>());
    }

    /// <summary>
    /// A native app whose menu bar is active (after a lone Alt tap) swallows Ctrl+V and reports the menu as focused.
    /// Leaves that mode the way the user would, with Esc (twice at most: an open menu, then the menu bar). Context
    /// menus are left alone.
    /// </summary>
    public static async Task LeaveMenuMode()
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var foreground = Win32.GetForegroundWindow();
            if (foreground == 0) return;
            var thread = Win32.GetWindowThreadProcessId(foreground, out var pid);
            if (pid == (uint)Environment.ProcessId) return;
            var gui = new Win32.GUITHREADINFO { cbSize = Marshal.SizeOf<Win32.GUITHREADINFO>() };
            if (!Win32.GetGUIThreadInfo(thread, ref gui)
                || (gui.flags & Win32.GUI_INMENUMODE) == 0 || (gui.flags & Win32.GUI_POPUPMENUMODE) != 0) return;
            Services.AppLog.Debug("paste", "foreground app is in menu mode; sending Esc");
            var inputs = new[] { Win32.Key(Win32.VK_ESCAPE, up: false), Win32.Key(Win32.VK_ESCAPE, up: true) };
            Win32.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Win32.INPUT>());
            await Task.Delay(50);
        }
    }

    /// <summary>
    /// Clipboard messages for the owner window. Returns true when handled. WM_RENDERFORMAT arrives while the
    /// reading app holds the clipboard open, so the data is set without opening it. Not set, the read gets nothing and the
    /// entry stays on offer: the next read asks again.
    /// </summary>
    public static bool HandleClipboardMessage(nint hwnd, uint msg, nint wParam)
    {
        switch (msg)
        {
            case Win32.WM_RENDERFORMAT:
                if (_promise is { } promise && (uint)wParam == Win32.CF_UNICODETEXT)
                {
                    var (reader, process) = WhoReads();
                    if (!promise.Reads.Serves(reader, process)) return true;
                    if (ClipboardSnapshot.PutText(promise.Text)) promise.Reads.Served(reader, process);
                    promise.Sequence = Win32.GetClipboardSequenceNumber();
                }
                return true;
            case Win32.WM_RENDERALLFORMATS:
                // The owner window is going away (the app is quitting) while our entry is still offered.
                if (_promise is { } pending && Win32.OpenClipboard(hwnd))
                {
                    try
                    {
                        if (Win32.GetClipboardOwner() == hwnd) ClipboardSnapshot.PutText(pending.Text);
                    }
                    finally
                    {
                        Win32.CloseClipboard();
                    }
                }
                return true;
            case Win32.WM_DESTROYCLIPBOARD:
                // Someone emptied the clipboard, so our offer is gone.
                _promise = null;
                return true;
        }
        return false;
    }

    /// <summary>Whose window has the clipboard open, while a read waits for its text: by program, beside the app in front.</summary>
    private static (ClipboardReader Reader, uint Process) WhoReads()
    {
        var window = Win32.GetOpenClipboardWindow();
        var foreground = Win32.GetForegroundWindow();
        uint process = 0, target = 0;
        if (window != 0) Win32.GetWindowThreadProcessId(window, out process);
        if (foreground != 0) Win32.GetWindowThreadProcessId(foreground, out target);
        var path = process == 0 || process == target ? null : Win32.ProcessImagePath(process);
        var reader = PasteReads.Classify(process, path, target, path == null ? null : Win32.ProcessImagePath(target));
        Services.AppLog.Debug("paste", $"clipboard read by {reader} ({Path.GetFileName(path) ?? "-"}, pid {process}, {Win32.ClassName(window)})");
        return (reader, process);
    }

    /// <summary>
    /// The text selected in the foreground app, read by pressing Ctrl+C; the clipboard is put back as it was. Null when
    /// nothing was copied within 400 ms (no selection, or the app didn't answer), when the clipboard can't be kept whole
    /// (nothing is pressed then), or when <paramref name="stillWanted"/>, asked right before Ctrl+C, says no.
    /// </summary>
    public static async Task<string?> CopySelection(Func<bool>? stillWanted = null)
    {
        var clock = Stopwatch.StartNew();
        var (text, what) = await CopyingSelection(stillWanted);
        Services.AppLog.Info("insert", $"selection read: {what} in {(long)clock.Elapsed.TotalMilliseconds} ms");
        return text;
    }

    /// <summary><see cref="CopySelection"/>'s work: the text, and how it went, for the log (never the text).</summary>
    private static async Task<(string?, string)> CopyingSelection(Func<bool>? stillWanted)
    {
        var saved = await TakeSnapshot();
        if (saved.Gap != ClipboardKeep.Gap.None) return (null, $"Ctrl+C not pressed, the clipboard couldn't be kept ({saved.Gap})");
        if (stillWanted?.Invoke() == false) return (null, "Ctrl+C not pressed, no longer wanted");
        var before = Win32.GetClipboardSequenceNumber();
        var inputs = new[]
        {
            Win32.Key(Win32.VK_CONTROL, up: false),
            Win32.Key(Win32.VK_C, up: false),
            Win32.Key(Win32.VK_C, up: true),
            Win32.Key(Win32.VK_CONTROL, up: true),
        };
        Win32.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Win32.INPUT>());
        var clock = Stopwatch.StartNew();
        while (Win32.GetClipboardSequenceNumber() == before && clock.ElapsedMilliseconds < 400) await Task.Delay(20);
        if (Win32.GetClipboardSequenceNumber() == before)
        {
            // An app that copies only just after that still has the clipboard put back (a moment later), so its copy is
            // never left there to be taken for the user's own clipboard.
            await Task.Delay(250);
            if (Win32.GetClipboardSequenceNumber() == before) return (null, "nothing copied");
            return (null, "copied too late, " + await PutBack());
        }
        await Task.Delay(30); // let the app finish writing its formats
        var text = ClipboardSnapshot.ReadText();
        return (text, (text == null ? "no text copied, " : "copied, ") + await PutBack());

        // Tried again while a clipboard monitor is reading the copy, as long as it's still that app's: not over what
        // another one puts there meanwhile.
        async Task<string> PutBack()
        {
            var owner = Win32.GetClipboardOwner();
            return await Persist("clipboard.restore", saved.Restore, () => Win32.GetClipboardOwner() == owner)
                ? "clipboard restored" : "clipboard not restored: another app holds it";
        }
    }

    private static void PostControlV()
    {
        var inputs = new[]
        {
            Win32.Key(Win32.VK_CONTROL, up: false),
            Win32.Key(Win32.VK_V, up: false),
            Win32.Key(Win32.VK_V, up: true),
            Win32.Key(Win32.VK_CONTROL, up: true),
        };
        Win32.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Win32.INPUT>());
    }
}

/// <summary>A copy of every memory-backed clipboard format, so the user's clipboard survives a paste.</summary>
public sealed class ClipboardSnapshot
{
    private readonly List<(uint Format, byte[] Data)> _items = new();

    /// <summary>What's missing from it. Only a whole one (<see cref="ClipboardKeep.Gap.None"/>) may be put back.</summary>
    public ClipboardKeep.Gap Gap { get; private set; }

    private static readonly uint ExcludeFromMonitors = Win32.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private static readonly uint CanIncludeInHistory = Win32.RegisterClipboardFormat("CanIncludeInClipboardHistory");
    private static readonly uint CanUploadToCloud = Win32.RegisterClipboardFormat("CanUploadToCloudClipboard");

    /// <summary>
    /// Copies what's on the clipboard now, in one try (see <c>TextInserter.TakeSnapshot</c> for more). An app may make
    /// its data only when asked (Excel, a remote desktop), with this thread waiting: one that doesn't answer isn't asked,
    /// and no more is asked for once <see cref="ClipboardKeep.ReadBudget"/> has gone. A single answer can still take longer.
    /// </summary>
    public static ClipboardSnapshot Take()
    {
        var snapshot = new ClipboardSnapshot();
        if (!Open(attempts: 1))
        {
            snapshot.Gap = ClipboardKeep.Gap.Busy;
            return snapshot;
        }
        try
        {
            snapshot.Gap = snapshot.Read();
        }
        finally
        {
            Win32.CloseClipboard();
        }
        return snapshot;
    }

    /// <summary>Reads the clipboard, which is open. Returns what couldn't be read of it.</summary>
    private ClipboardKeep.Gap Read()
    {
        var clock = Stopwatch.StartNew();
        var listed = new List<uint>();
        uint next = 0;
        while ((next = Win32.EnumClipboardFormats(next)) != 0) listed.Add(next);
        if (listed.Count == 0) return ClipboardKeep.Gap.None; // empty, and empty it is again afterwards
        var owner = Win32.GetClipboardOwner();
        if (owner != 0 && owner != TextInserter.ClipboardOwner && Win32.IsHungAppWindow(owner)) return ClipboardKeep.Gap.OwnerHung;
        long total = 0;
        foreach (var format in ClipboardKeep.FormatsToRead(listed))
        {
            if (clock.Elapsed > ClipboardKeep.ReadBudget) return ClipboardKeep.Gap.OutOfTime;
            var handle = Win32.GetClipboardData(format);
            if (handle == 0)
            {
                if (ClipboardKeep.IsContent(format)) return ClipboardKeep.Gap.Unreadable;
                continue;
            }
            var size = (long)Win32.GlobalSize(handle);
            if (size <= 0) continue;
            if (total + size > ClipboardKeep.MaxBytes) return ClipboardKeep.Gap.TooLarge;
            var pointer = Win32.GlobalLock(handle);
            if (pointer == 0) continue;
            try
            {
                var bytes = new byte[size];
                Marshal.Copy(pointer, bytes, 0, (int)size);
                _items.Add((format, bytes));
                total += size;
            }
            finally
            {
                Win32.GlobalUnlock(handle);
            }
        }
        // Something was there, and none of it could be had: put back, it would be an empty clipboard.
        return _items.Count == 0 ? ClipboardKeep.Gap.Unreadable : ClipboardKeep.Gap.None;
    }

    /// <summary>
    /// Puts it back, in one try. Returns false when another app has the clipboard open: nothing has changed then, and it
    /// can be tried again.
    /// </summary>
    public bool Restore()
    {
        if (!Open(attempts: 1)) return false;
        try
        {
            Win32.EmptyClipboard();
            foreach (var (format, data) in _items) Put(format, data);
            return true;
        }
        finally
        {
            Win32.CloseClipboard();
        }
    }

    /// <summary>The clipboard's text, or null.</summary>
    public static string? ReadText()
    {
        if (!Open()) return null;
        try
        {
            var handle = Win32.GetClipboardData(Win32.CF_UNICODETEXT);
            if (handle == 0) return null;
            var pointer = Win32.GlobalLock(handle);
            if (pointer == 0) return null;
            try
            {
                return Marshal.PtrToStringUni(pointer);
            }
            finally
            {
                Win32.GlobalUnlock(handle);
            }
        }
        finally
        {
            Win32.CloseClipboard();
        }
    }

    /// <param name="transient">Tells clipboard history and clipboard managers not to record this temporary entry.</param>
    /// <param name="attempts">How often to try a clipboard another app has open, with this thread waiting in between.</param>
    /// <returns>Whether the text is there.</returns>
    public static bool SetText(string text, bool transient, int attempts = BriefAttempts)
    {
        if (!Open(attempts: attempts)) return false;
        try
        {
            Win32.EmptyClipboard();
            if (!PutText(text)) return false;
            if (transient) MarkTransient();
            return true;
        }
        finally
        {
            Win32.CloseClipboard();
        }
    }

    /// <summary>
    /// Puts a delayed-rendering text entry on the clipboard: <paramref name="owner"/> gets WM_RENDERFORMAT when an app
    /// reads it. Marked transient, so clipboard history and clipboard managers skip it rather than reading it
    /// eagerly (which would look like a paste). One try: false when another app has the clipboard open.
    /// </summary>
    public static bool OfferText(nint owner)
    {
        if (!Open(owner, attempts: 1)) return false;
        try
        {
            Win32.EmptyClipboard();
            MarkTransient();
            // A null handle means "render on request" (the call returns null either way, so check the result).
            Win32.SetClipboardData(Win32.CF_UNICODETEXT, 0);
            return Win32.IsClipboardFormatAvailable(Win32.CF_UNICODETEXT);
        }
        finally
        {
            Win32.CloseClipboard();
        }
    }

    /// <summary>Sets CF_UNICODETEXT on a clipboard that is already open.</summary>
    public static bool PutText(string text)
    {
        var bytes = new byte[(text.Length + 1) * 2];
        System.Text.Encoding.Unicode.GetBytes(text, 0, text.Length, bytes, 0);
        return Put(Win32.CF_UNICODETEXT, bytes);
    }

    private static void MarkTransient()
    {
        Put(ExcludeFromMonitors, BitConverter.GetBytes(0));
        Put(CanIncludeInHistory, BitConverter.GetBytes(0));
        Put(CanUploadToCloud, BitConverter.GetBytes(0));
    }

    private static bool Put(uint format, byte[] data)
    {
        if (format == 0) return false;
        var handle = Win32.GlobalAlloc(Win32.GMEM_MOVEABLE, (nuint)Math.Max(1, data.Length));
        if (handle == 0) return false;
        var pointer = Win32.GlobalLock(handle);
        if (pointer == 0)
        {
            Win32.GlobalFree(handle);
            return false;
        }
        Marshal.Copy(data, 0, pointer, data.Length);
        Win32.GlobalUnlock(handle);
        if (Win32.SetClipboardData(format, handle) == 0)
        {
            Win32.GlobalFree(handle);
            return false;
        }
        return true; // the system owns the memory now
    }

    /// <summary>Some 150 ms of tries.</summary>
    private const int BriefAttempts = 10;

    /// <summary>Another app may hold the clipboard for a moment; retry briefly.</summary>
    private static bool Open(nint? owner = null, int attempts = BriefAttempts)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (Win32.OpenClipboard(owner ?? TextInserter.ClipboardOwner)) return true;
            if (attempt >= attempts) return false;
            Thread.Sleep(15);
        }
    }
}
