// A temporary probe (removed before the merge): how can a window lose its title bar without the Windows App SDK releasing
// its caption buttons' provider twice (microsoft/WindowsAppSDK#6981)? One variant a run, with page heap on.
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

internal static class Native
{
    public delegate nint Proc(nint hwnd, uint msg, nint w, nint l, nuint id, nuint data);
    [DllImport("comctl32")] public static extern bool SetWindowSubclass(nint hwnd, Proc proc, nuint id, nuint data);
    [DllImport("comctl32")] public static extern bool RemoveWindowSubclass(nint hwnd, Proc proc, nuint id);
    [DllImport("comctl32")] public static extern nint DefSubclassProc(nint hwnd, uint msg, nint w, nint l);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] public static extern nint Get(nint hwnd, int index);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] public static extern nint Set(nint hwnd, int index, nint value);
    [DllImport("user32")] public static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] public static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32")] public static extern bool GetClientRect(nint hwnd, out Rect rect);
    [DllImport("user32")] public static extern bool ClientToScreen(nint hwnd, ref Point point);
    [DllImport("user32")] public static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("gdi32")] public static extern nint CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref uint value, int size);
    public struct Rect { public int L, T, R, B; public override readonly string ToString() => $"{L},{T} {R - L}x{B - T}"; }
    public struct Point { public int X, Y; }
}

internal sealed class App : Application
{
    private readonly string _variant, _out;
    private readonly List<Native.Proc> _kept = [];
    private bool _swallow;

    public App(string variant, string output) { _variant = variant; _out = output; }

    private void Log(string line) => File.AppendAllText(Path.Combine(_out, _variant + ".txt"), line + "\n");

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var backdrop = new Window { Title = "backdrop", Content = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Magenta) } };
        backdrop.AppWindow.MoveAndResize(new(0, 0, 900, 600));
        backdrop.AppWindow.Show();
        await Task.Delay(500);
        for (var round = 0; round < 2; round++)
        {
            Log($"round {round}: make");
            var window = new Window { Title = "probe" };
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
            Log($"  fresh style {Native.Get(hwnd, -16):x} ex {Native.Get(hwnd, -20):x}");
            Apply(window, hwnd);
            Log($"  applied, style {Native.Get(hwnd, -16):x}");
            uint none = 0xFFFFFFFE, square = 1;
            Native.DwmSetWindowAttribute(hwnd, 34, ref none, 4);
            Native.DwmSetWindowAttribute(hwnd, 33, ref square, 4);
            Native.Set(hwnd, -20, Native.Get(hwnd, -20) | 0x08000000 | 0x80 | 0x8);
            window.Content = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Black),
                                        Children = { new Border { Background = new SolidColorBrush(Microsoft.UI.Colors.Lime), Margin = new Thickness(4) } } };
            window.AppWindow.MoveAndResize(new(200, 200, 240, 60));
            Native.SetWindowPos(hwnd, -1, 200, 200, 240, 60, 0x0050);
            await Task.Delay(700);
            Shot(hwnd, $"{round}-plain");
            Native.GetWindowRect(hwnd, out var rect);
            Native.SetWindowRgn(hwnd, Native.CreateRoundRectRgn(0, 0, 241, 61, 44, 44), true);
            await Task.Delay(400);
            Shot(hwnd, $"{round}-region");
            Native.SetWindowPos(hwnd, 0, 0, 0, 300, 90, 0x0016);
            Native.SetWindowRgn(hwnd, 0, true);
            await Task.Delay(400);
            Shot(hwnd, $"{round}-resized");
            backdrop.Activate();
            window.Activate();
            await Task.Delay(300);
            Shot(hwnd, $"{round}-active");
            File.WriteAllText(Path.Combine(_out, "hwnd.txt"), hwnd.ToString());
            await Task.Delay(round == 0 ? 6000 : 200);
            Log("  hide, show");
            window.AppWindow.Hide();
            await Task.Delay(200);
            window.AppWindow.Show(false);
            await Task.Delay(200);
            Log("  close");
            window.Close();
            await Task.Delay(300);
            Log("  closed");
        }
        Log("exit");
        Exit();
    }

    private void Shot(nint hwnd, string name)
    {
        Native.GetWindowRect(hwnd, out var r);
        Native.GetClientRect(hwnd, out var c);
        var p = new Native.Point();
        Native.ClientToScreen(hwnd, ref p);
        Log($"  {name}: window {r}, client {c.R}x{c.B} at {p.X - r.L},{p.Y - r.T}, style {Native.Get(hwnd, -16):x}");
        try
        {
            using var bitmap = new System.Drawing.Bitmap(r.R - r.L + 40, r.B - r.T + 40);
            using (var g = System.Drawing.Graphics.FromImage(bitmap)) g.CopyFromScreen(r.L - 20, r.T - 20, 0, 0, bitmap.Size);
            bitmap.Save(Path.Combine(_out, $"{_variant}-{name}.png"));
        }
        catch (Exception e) { Log("  no picture: " + e.Message); }
    }

    private nint Hook(nint hwnd, uint msg, nint w, nint l, nuint id, nuint data)
    {
        if (data == 1 && _swallow && msg is 0x7C or 0x7D) return 0;            // WM_STYLECHANGING, WM_STYLECHANGED
        if (data == 2 && msg == 0x83 && w != 0) return 0;                       // WM_NCCALCSIZE: the client is the window
        if (data == 2 && msg == 0x85) return 0;                                 // WM_NCPAINT
        if (data == 2 && msg == 0x86) return 1;                                 // WM_NCACTIVATE
        return Native.DefSubclassProc(hwnd, msg, w, l);
    }

    private void Subclass(nint hwnd, nuint kind)
    {
        Native.Proc proc = Hook;
        _kept.Add(proc);
        Native.SetWindowSubclass(hwnd, proc, 77, kind);
    }

    private void Apply(Window window, nint hwnd)
    {
        var presenter = (OverlappedPresenter)window.AppWindow.Presenter;
        void Rest() { presenter.IsResizable = false; presenter.IsMaximizable = false; presenter.IsMinimizable = false; presenter.IsAlwaysOnTop = true; }
        switch (_variant)
        {
            case "none": break;
            case "today": presenter.SetBorderAndTitleBar(false, false); Rest(); break;
            case "border": presenter.SetBorderAndTitleBar(true, false); Rest(); break;
            case "border-nc":
                presenter.SetBorderAndTitleBar(true, false); Rest();
                Subclass(hwnd, 2);
                Native.SetWindowPos(hwnd, 0, 0, 0, 0, 0, 0x0037);
                break;
            case "swallow":
                Subclass(hwnd, 1);
                _swallow = true; presenter.SetBorderAndTitleBar(false, false); _swallow = false; Rest();
                break;
            case "swallow-raw":
                Rest();
                Subclass(hwnd, 1);
                _swallow = true;
                Native.Set(hwnd, -16, (Native.Get(hwnd, -16) & ~0x00CF0000) | unchecked((int)0x80000000));
                _swallow = false;
                Native.SetWindowPos(hwnd, 0, 0, 0, 0, 0, 0x0037);
                break;
            case "context-menu": window.AppWindow.SetPresenter(OverlappedPresenter.CreateForContextMenu()); break;
            case "final":
                var menu = OverlappedPresenter.CreateForContextMenu();
                menu.IsAlwaysOnTop = true;
                window.AppWindow.SetPresenter(menu);
                window.AppWindow.IsShownInSwitchers = false;
                break;
            case "border-final": presenter.SetBorderAndTitleBar(true, false); Rest(); window.AppWindow.IsShownInSwitchers = false; break;
            case "rest-first": Rest(); presenter.SetBorderAndTitleBar(false, false); break;
            case "extend":
                window.ExtendsContentIntoTitleBar = true;
                window.AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Collapsed; Rest();
                break;
        }
    }
}

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(parameters =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App(args[0], args[1]);
        });
    }
}
