using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OpenTypeless.Services;
using OpenTypeless.Session;
using TypelessCore;

namespace OpenTypeless.UI;

/// <summary>TEMPORARY: what the screen shows of a progress bar while its progress moves steadily forward.</summary>
internal static class ProgressCheck
{
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int ht, uint flags);
    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint p, nint v, uint ini);
    [DllImport("user32.dll")] private static extern nint GetDC(nint h);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint h, ref Point p);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint h);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint h, ref Header i, uint u, out nint bits, nint s, uint o);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint h, nint o);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint d, int x, int y, int w, int h, nint s, int sx, int sy, uint op);
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Header { public int Size, W, H; public short Planes, Bits; public int C, Im, Xp, Yp, U, I, Pad; }

    public static async Task Run(string file)
    {
        var lines = new List<string>();
        try
        {
            SystemParametersInfo(0x1043, 0, 1, 0); // animations in controls, as on a PC (a server has them off)
            lines.Add($"animations: {new Windows.UI.ViewManagement.UISettings().AnimationsEnabled}");
            AppSettings.Shared.AppLanguage = AppLanguage.En;
            var controller = new SessionController();
            var loaded = new TaskCompletionSource();
            HistoryStore.Shared.WhenLoaded(() => loaded.TrySetResult());
            await loaded.Task;
            var window = new SettingsWindow(controller);
            window.Show(SettingsPage.General);
            SetWindowPos(window.Hwnd, -1, 0, 0, 1400, 850, 0x40);
            await Task.Delay(2000);

            var phase = typeof(Updater).GetProperty("Progress")!;
            var set = typeof(Updater).GetMethod("Set", BindingFlags.Instance | BindingFlags.NonPublic)!;
            void Update(double value)
            {
                phase.GetSetMethod(true)!.Invoke(Updater.Shared, [value]);
                set.Invoke(Updater.Shared, [Updater.UpdatePhase.Downloading]);
            }
            foreach (var pause in new[] { 30, 80 })
            {
                Update(0);
                await Task.Delay(600);
                await Watch($"update, {pause} ms a percent", window, (FrameworkElement)window.Content, Update, pause, lines);
                set.Invoke(Updater.Shared, [Updater.UpdatePhase.Idle]);
                await Task.Delay(300);
            }

            var record = HistoryStore.Shared.Create();
            record.Status = DictationStatus.Processing;
            record.Source = RecordSource.File;
            record.SourceName = "meeting.m4a";
            HistoryStore.Shared.Update(record);
            var files = controller.Files;
            var all = (Dictionary<string, FileTranscription.Progress>)typeof(FileTranscriber).GetField("_progress", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(files)!;
            all[record.Id] = new FileTranscription.Progress.Reading(0);
            var report = typeof(FileTranscriber).GetMethod("Report", BindingFlags.Instance | BindingFlags.NonPublic)!;
            window.Show(SettingsPage.History);
            await Task.Delay(1500);
            var list = Find<ListView>((DependencyObject)window.Content).First(l => Find<ProgressBar>(l).Any());
            await Watch("History's row, 80 ms a percent", window, list, value => report.Invoke(files, [record.Id, new FileTranscription.Progress.Reading(value)]), 80, lines);
        }
        catch (Exception error)
        {
            Program.SnapshotExitCode = 1;
            lines.Add("FAILED " + error);
        }
        await File.WriteAllLinesAsync(file, lines);
        Application.Current.Exit();
    }

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : class
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (var deeper in Find<T>(child)) yield return deeper;
        }
    }

    private static async Task Watch(string name, SettingsWindow window, FrameworkElement root, Action<double> move, int pause, List<string> lines)
    {
        var bar = Find<ProgressBar>(root).First(b => b.ActualWidth > 0);
        var scale = window.Content.XamlRoot.RasterizationScale;
        var at = bar.TransformToVisual(window.Content).TransformPoint(new Windows.Foundation.Point(0, 0));
        var corner = new Point { X = (int)Math.Round(at.X * scale), Y = (int)Math.Round(at.Y * scale) };
        ClientToScreen(window.Hwnd, ref corner);
        int width = (int)Math.Round(bar.ActualWidth * scale), height = (int)Math.Ceiling(bar.ActualHeight * scale);
        var percent = 0;
        var stop = false;
        string colours = "";
        var ready = new ManualResetEventSlim();
        var seen = new List<(long T, int Percent, int Left, int Right)>();
        var sampler = new Thread(() =>
        {
            var screen = GetDC(0);
            var memory = CreateCompatibleDC(screen);
            var header = new Header { Size = 40, W = width, H = -height, Planes = 1, Bits = 32 };
            SelectObject(memory, CreateDIBSection(memory, ref header, 0, out var bits, 0, 0));
            var pixels = new byte[width * height * 4];
            // The empty bar: what differs from it later is the filled part, whatever its colour.
            BitBlt(memory, 0, 0, width, height, screen, corner.X, corner.Y, 0x00CC0020);
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            var empty = (byte[])pixels.Clone();
            ready.Set();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!Volatile.Read(ref stop))
            {
                var now = Volatile.Read(ref percent);
                BitBlt(memory, 0, 0, width, height, screen, corner.X, corner.Y, 0x00CC0020);
                Marshal.Copy(bits, pixels, 0, pixels.Length);
                int left = -1, right = -1;
                for (var x = 0; x < width; x++)
                {
                    for (var y = 0; y < height; y++)
                    {
                        var i = (y * width + x) * 4;
                        if (Math.Abs(pixels[i] - empty[i]) + Math.Abs(pixels[i + 1] - empty[i + 1]) + Math.Abs(pixels[i + 2] - empty[i + 2]) < 60) continue;
                        if (left < 0) left = x;
                        right = x;
                        break;
                    }
                }
                seen.Add((clock.ElapsedMilliseconds, now, left, right));
                Thread.Sleep(5);
            }
            string At(byte[] from, int x) { var i = (height / 2 * width + x) * 4; return $"#{from[i + 2]:X2}{from[i + 1]:X2}{from[i]:X2}"; }
            colours = $"empty {At(empty, 5)} {At(empty, width / 2)}, full {At(pixels, 5)} {At(pixels, width / 2)}";
        });
        sampler.Start();
        ready.Wait();
        for (var p = 1; p <= 100; p++)
        {
            move(p / 100.0);
            Volatile.Write(ref percent, p);
            await Task.Delay(pause);
        }
        await Task.Delay(500);
        Volatile.Write(ref stop, true);
        sampler.Join();
        int back = 0, worst = 0, blank = 0, blanks = 0, low = 0;
        for (var i = 1; i < seen.Count; i++)
        {
            var step = seen[i - 1].Right - seen[i].Right;
            if (step > 1) back++;
            worst = Math.Max(worst, step);
            if (seen[i].Percent > 10 && seen[i].Right < 0) { blank++; if (seen[i - 1].Right >= 0) blanks++; }
            if (seen[i].Percent > 10) low = Math.Max(low, seen[i].Percent - 100 * (seen[i].Right + 1) / width);
        }
        lines.Add($"{name}: bar {width} x {height} px at ({corner.X}, {corner.Y}), {seen.Count} looks; went back {back} times, by {100 * worst / width}% of the bar at most; "
                  + $"empty in {blank} looks ({blanks} times); at most {low}% behind; ends at {100 * (seen[^1].Right + 1) / width}%");
        lines.Add("  " + colours);
        // Percent asked : percent drawn, a look every 1/60 of the run.
        lines.Add("  " + string.Join(" ", Enumerable.Range(0, 60).Select(i => seen[i * (seen.Count - 1) / 59]).Select(s => $"{s.Percent}:{100 * (s.Right + 1) / width}")));
        // Every look over a stretch of 400 ms.
        var middle = seen.First(s => s.Percent >= 50).T;
        lines.Add("  close " + string.Join(" ", seen.Where(s => s.T >= middle && s.T < middle + 400).Select(s => $"{s.Percent}:{100 * (s.Right + 1) / width}")));
    }
}
