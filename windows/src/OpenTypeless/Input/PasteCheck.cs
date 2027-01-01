using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Xaml;
using OpenTypeless.Native;
using OpenTypeless.UI;

namespace OpenTypeless.Input;

/// <summary>
/// <c>OpenTypeless.exe --check-paste &lt;file.json&gt; &lt;window title&gt;</c>: a few real pastes (<see cref="TextInserter"/>)
/// into another app's window, for scripts/ci/run_paste_check.py, which opens that window with or without a clipboard monitor
/// beside it. Told for each, after one to warm up: the text, how the paste ended, how long that took, and what the clipboard held before and after.
/// </summary>
internal static class PasteCheck
{
    private const int Runs = 4;

    public static async Task Run(string file, string target)
    {
        try
        {
            // The owner of the clipboard's entries, as in the app.
            var tray = new TrayIcon();
            TextInserter.ClipboardOwner = tray.Hwnd;
            var window = await InFront(target);
            var runs = new List<Dictionary<string, object?>>();
            for (var number = 0; number <= Runs; number++)
            {
                var before = $"copied before {number}";
                var text = $"[pasted {number} 听写]";
                TextInserter.CopyToClipboard(before);
                await Task.Delay(400); // a monitor has read that one by then
                var clock = Stopwatch.StartNew();
                var outcome = await TextInserter.Insert(text, restoreClipboard: true);
                var milliseconds = clock.ElapsedMilliseconds;
                await Task.Delay(300);
                // The first one warms up: on a machine just started, something may hold the clipboard longer than the app waits
                // to put it back.
                if (number == 0) continue;
                runs.Add(new()
                {
                    ["text"] = text,
                    ["outcome"] = outcome.ToString(),
                    ["milliseconds"] = milliseconds,
                    ["before"] = before,
                    ["after"] = ClipboardSnapshot.ReadText(),
                    ["in_front"] = Win32.GetForegroundWindow() == window,
                });
            }
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(runs));
        }
        catch (Exception error)
        {
            Program.SnapshotExitCode = 1;
            await File.WriteAllTextAsync(file + ".error.txt", error.ToString());
        }
        finally
        {
            await Task.Delay(200); // the log's last lines
            Application.Current.Exit();
        }
    }

    /// <summary>The window titled <paramref name="title"/>, once it's there and in front.</summary>
    private static async Task<nint> InFront(string title)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            var window = Win32.FindWindow(null, title);
            if (window != 0 && Win32.GetForegroundWindow() == window)
            {
                await Task.Delay(500); // its focus settles
                return window;
            }
            if (window != 0)
            {
                // Only the process that had the last input may bring a window to the front: a key that means nothing.
                Win32.INPUT[] key = [Win32.Key(0xFF, up: false), Win32.Key(0xFF, up: true)];
                Win32.SendInput((uint)key.Length, key, System.Runtime.InteropServices.Marshal.SizeOf<Win32.INPUT>());
                Win32.SetForegroundWindow(window);
            }
            await Task.Delay(250);
        }
        throw new TimeoutException($"no window \"{title}\" in front: {Win32.ClassName(Win32.GetForegroundWindow())} is");
    }
}
