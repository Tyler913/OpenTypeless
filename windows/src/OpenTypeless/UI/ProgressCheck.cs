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
            void Idle() => set.Invoke(Updater.Shared, [Updater.UpdatePhase.Idle]);
            var root = (FrameworkElement)window.Content;
            // A bar that has just been made at 60%, twice, then one that jumps from 20% to 80% in place.
            for (var time = 0; time < 2; time++)
            {
                Update(0); await Task.Delay(700);
                var place = Place(window, root);
                Idle(); await Task.Delay(300);
                await Look($"a new bar at 60% ({time + 1})", window, place, async () => { Update(0.6); await Task.Delay(700); }, lines, all: true);
                Idle(); await Task.Delay(300);
            }
            Update(0.2); await Task.Delay(900);
            var kept = Find<ProgressBar>(root).First(b => b.ActualWidth > 0);
            await Look("the same bar from 20% to 80%", window, Place(window, root), async () => { kept.Value = 80; await Task.Delay(700); }, lines, all: true);
            Idle(); await Task.Delay(300);
            // The real thing: the release after this version, from GitHub.
            Update(0); await Task.Delay(700);
            var spot = Place(window, root);
            Idle();
            lines.Add($"version {Updater.Shared.CurrentVersion}, development build {Updater.Shared.IsDevelopmentBuild}");
            var told = new List<(long T, double P)>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Updater.Shared.Changed += () => told.Add((clock.ElapsedMilliseconds, Updater.Shared.Phase == Updater.UpdatePhase.Downloading ? Updater.Shared.Progress : -(int)Updater.Shared.Phase));
            await Look("a real download", window, spot, async () =>
            {
                Updater.Shared.CheckNow();
                while (Updater.Shared.Phase is Updater.UpdatePhase.Checking or Updater.UpdatePhase.Downloading && clock.Elapsed < TimeSpan.FromSeconds(60)) await Task.Delay(50);
            }, lines, all: false);
            lines.Add($"  ended {Updater.Shared.Phase} {Updater.Shared.Error} {Updater.Shared.ManualReason}; told " + string.Join(" ", told.Select(t => $"{t.T}:{t.P * 100:0}")));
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

    private readonly record struct Spot(int X, int Y, int Width, int Height, int RowX, int RowY, int RowWidth, int RowHeight);

    /// <summary>Where the bar is on the screen, and the row under it, which a download never changes.</summary>
    private static Spot Place(SettingsWindow window, FrameworkElement root)
    {
        var bar = Find<ProgressBar>(root).First(b => b.ActualWidth > 0);
        var rows = Find<CardRow>(root).ToList();
        var mine = rows.FindIndex(row => Find<ProgressBar>(row).Any());
        var (x, y, w, h) = Box(window, bar);
        var (rx, ry, rw, rh) = Box(window, rows[mine + 1]);
        return new(x, y, w, h, rx, ry, rw, rh);
    }

    private static (int, int, int, int) Box(SettingsWindow window, FrameworkElement element)
    {
        var scale = window.Content.XamlRoot.RasterizationScale;
        var at = element.TransformToVisual(window.Content).TransformPoint(new Windows.Foundation.Point(0, 0));
        var corner = new Point { X = (int)Math.Round(at.X * scale), Y = (int)Math.Round(at.Y * scale) };
        ClientToScreen(window.Hwnd, ref corner);
        return (corner.X, corner.Y, (int)Math.Round(element.ActualWidth * scale), (int)Math.Ceiling(element.ActualHeight * scale));
    }

    private static async Task Look(string name, SettingsWindow window, Spot spot, Func<Task> act, List<string> lines, bool all)
    {
        var stop = false;
        var seen = new List<(long T, int Left, int Right, int Row)>();
        var sampler = new Thread(() =>
        {
            var screen = GetDC(0);
            (Func<byte[]>, int) Grab(int x, int y, int width, int height)
            {
                var memory = CreateCompatibleDC(screen);
                var header = new Header { Size = 40, W = width, H = -height, Planes = 1, Bits = 32 };
                SelectObject(memory, CreateDIBSection(memory, ref header, 0, out var bits, 0, 0));
                var pixels = new byte[width * height * 4];
                return (() => { BitBlt(memory, 0, 0, width, height, screen, x, y, 0x00CC0020); Marshal.Copy(bits, pixels, 0, pixels.Length); return pixels; }, 0);
            }
            var (bar, _) = Grab(spot.X, spot.Y, spot.Width, spot.Height);
            var (row, _) = Grab(spot.RowX, spot.RowY, spot.RowWidth, spot.RowHeight);
            var before = (byte[])row().Clone();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!Volatile.Read(ref stop))
            {
                var pixels = bar();
                int left = -1, right = -1;
                for (var x = 0; x < spot.Width; x++)
                {
                    var i = (spot.Height / 2 * spot.Width + x) * 4;
                    // The fill is #2C2C30, the panel white and the track a line in the middle.
                    if (pixels[i] + pixels[i + 1] + pixels[i + 2] > 250) continue;
                    if (left < 0) left = x;
                    right = x;
                }
                var now = row();
                var changed = 0;
                for (var i = 0; i < now.Length; i += 4) if (Math.Abs(now[i + 1] - before[i + 1]) > 24) changed++;
                seen.Add((clock.ElapsedMilliseconds, left, right, changed));
                Thread.Sleep(3);
            }
        });
        sampler.Start();
        await Task.Delay(60);
        await act();
        Volatile.Write(ref stop, true);
        sampler.Join();
        int back = 0, worst = 0, gone = 0, apart = 0, rows = 0, top = -1;
        for (var i = 1; i < seen.Count; i++)
        {
            top = Math.Max(top, seen[i - 1].Right);
            if (seen[i - 1].Right - seen[i].Right > 1) back++;
            worst = Math.Max(worst, top - seen[i].Right);
            if (top >= 0 && seen[i].Right < 0) gone++;
            if (seen[i].Left > 1) apart++;
            if (seen[i].Row > 20) rows++;
        }
        lines.Add($"{name}: {seen.Count} looks over {seen[^1].T} ms; went back {back} times, {100 * worst / spot.Width}% at most; gone in {gone}; off its left end in {apart}; the row below changed in {rows} (up to {seen.Max(s => s.Row)} px)");
        var shown = all ? seen.Where((s, i) => i == 0 || s.Left != seen[i - 1].Left || s.Right != seen[i - 1].Right).Take(70) : Enumerable.Range(0, 150).Select(i => seen[i * (seen.Count - 1) / 149]);
        lines.Add("  ms:left-right% " + string.Join(" ", shown.Select(s => $"{s.T}:{100 * (s.Left + 1) / spot.Width}-{100 * (s.Right + 1) / spot.Width}")));
    }
}
