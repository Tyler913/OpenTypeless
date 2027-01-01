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
            ClipboardSnapshot.SetText(plain != text && stillFits != null && !await stillFits() ? plain : text, transient: false);
            await Task.Delay(60);
            if (shouldPaste?.Invoke() == false) return (Outcome.Skipped, "holds the text");
            PostControlV();
            return (Outcome.Pasted, "holds the text (no owner window)");
        }

        ClipboardSnapshot? saved;
        using (Services.AppLog.During("clipboard.snapshot")) saved = restoreClipboard ? ClipboardSnapshot.Take() : null;
        // Set only after offering: emptying the clipboard tells its previous owner (often this app) it's gone.
        _promise = null;
        bool offered;
        using (Services.AppLog.During("clipboard.write")) offered = ClipboardSnapshot.OfferText(ClipboardOwner);
        if (!offered)
        {
            using (Services.AppLog.During("clipboard.write")) CopyToClipboard(plain);
            return (Outcome.NotPasted, "holds the text (couldn't offer it)");
        }
        var promise = new Promise(text, reads) { Sequence = Win32.GetClipboardSequenceNumber() };
        _promise = promise;

        await Task.Delay(60);
        if (plain != text && stillFits != null && !await stillFits()) promise.Text = plain;
        if (shouldPaste?.Invoke() == false)
        {
            if (IsOurs(promise))
            {
                _promise = null;
                using (Services.AppLog.During("clipboard.restore"))
                {
                    if (saved != null) saved.Restore(); else CopyToClipboard(plain);
                }
                return (Outcome.Skipped, saved != null ? "restored" : "holds the text (restore is off)");
            }
            return (Outcome.Skipped, "changed by another app, left alone");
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
        if (!IsOurs(promise)) return (pasted ? Outcome.Pasted : Outcome.NotPasted, "changed by another app, left alone");

        if (pasted)
        {
            // Let the app finish reading any other formats before swapping the clipboard.
            await Task.Delay(150);
            if (!IsOurs(promise)) return (Outcome.Pasted, "changed by another app, left alone");
            _promise = null;
            using (Services.AppLog.During("clipboard.restore"))
            {
                if (saved != null) saved.Restore(); else CopyToClipboard(plain);
            }
            return (Outcome.Pasted, saved != null ? "restored" : "holds the text (restore is off)");
        }
        // Nothing pasted: replace the promise with a plain copy so the text stays available (and
        // clipboard history may record it) after this app stops serving it.
        _promise = null;
        using (Services.AppLog.During("clipboard.write")) CopyToClipboard(plain);
        return (Outcome.NotPasted, "holds the text");
    }

    public static void CopyToClipboard(string text) => ClipboardSnapshot.SetText(text, transient: false);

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
    /// nothing was copied within 400 ms (no selection, or the app didn't answer).
    /// </summary>
    public static async Task<string?> CopySelection()
    {
        var clock = Stopwatch.StartNew();
        var (text, what) = await CopyingSelection();
        Services.AppLog.Info("insert", $"selection read: {what} in {(long)clock.Elapsed.TotalMilliseconds} ms");
        return text;
    }

    /// <summary><see cref="CopySelection"/>'s work: the text, and how it went, for the log (never the text).</summary>
    private static async Task<(string?, string)> CopyingSelection()
    {
        ClipboardSnapshot saved;
        using (Services.AppLog.During("clipboard.snapshot")) saved = ClipboardSnapshot.Take();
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
            using (Services.AppLog.During("clipboard.restore")) saved.Restore();
            return (null, "copied too late, clipboard restored");
        }
        await Task.Delay(30); // let the app finish writing its formats
        var text = ClipboardSnapshot.ReadText();
        using (Services.AppLog.During("clipboard.restore")) saved.Restore();
        return (text, text == null ? "no text copied, clipboard restored" : "copied, clipboard restored");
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

    // GDI-handle formats can't be copied as bytes; their memory-backed siblings (CF_DIB…) carry the same data.
    private static readonly HashSet<uint> HandleFormats = [2 /* BITMAP */, 3 /* METAFILEPICT */, 9 /* PALETTE */, 14 /* ENHMETAFILE */,
                                                          0x80 /* OWNERDISPLAY */, 0x82, 0x83, 0x8E /* DSP* */];
    private const long MaxBytes = 64L * 1024 * 1024;

    private static readonly uint ExcludeFromMonitors = Win32.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private static readonly uint CanIncludeInHistory = Win32.RegisterClipboardFormat("CanIncludeInClipboardHistory");
    private static readonly uint CanUploadToCloud = Win32.RegisterClipboardFormat("CanUploadToCloudClipboard");

    public static ClipboardSnapshot Take()
    {
        var snapshot = new ClipboardSnapshot();
        if (!Open()) return snapshot;
        try
        {
            long total = 0;
            uint format = 0;
            while ((format = Win32.EnumClipboardFormats(format)) != 0)
            {
                if (HandleFormats.Contains(format)) continue;
                var handle = Win32.GetClipboardData(format);
                if (handle == 0) continue;
                var size = (long)Win32.GlobalSize(handle);
                if (size <= 0 || total + size > MaxBytes) continue;
                var pointer = Win32.GlobalLock(handle);
                if (pointer == 0) continue;
                try
                {
                    var bytes = new byte[size];
                    Marshal.Copy(pointer, bytes, 0, (int)size);
                    snapshot._items.Add((format, bytes));
                    total += size;
                }
                finally
                {
                    Win32.GlobalUnlock(handle);
                }
            }
        }
        finally
        {
            Win32.CloseClipboard();
        }
        return snapshot;
    }

    public void Restore()
    {
        if (!Open()) return;
        try
        {
            Win32.EmptyClipboard();
            foreach (var (format, data) in _items) Put(format, data);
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
    public static bool SetText(string text, bool transient)
    {
        if (!Open()) return false;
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
    /// eagerly (which would look like a paste).
    /// </summary>
    public static bool OfferText(nint owner)
    {
        if (!Open(owner)) return false;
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

    /// <summary>Another app may hold the clipboard for a moment; retry briefly.</summary>
    private static bool Open(nint? owner = null)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            if (Win32.OpenClipboard(owner ?? TextInserter.ClipboardOwner)) return true;
            Thread.Sleep(15);
        }
        return false;
    }
}
