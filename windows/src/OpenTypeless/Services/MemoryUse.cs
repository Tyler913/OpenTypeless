using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

namespace OpenTypeless.Services;

/// <summary>
/// How much memory the app holds, and handing back what it no longer uses. Task Manager's Memory column is the private
/// working set: what of the app's own memory is in RAM right now.
/// <para>
/// A tray app spends nearly all its time waiting for the hotkey. The settings window is its biggest part by far (WinUI's
/// visual tree, its pages, the composition surfaces), so it's closed for good some time after it's hidden (App), and
/// then <see cref="Trim"/> runs: a full, compacting collection, the finalizers that release the WinRT objects, another
/// collection, and the pages nothing touches while the app waits go out of the working set. They're still the app's and
/// come back from RAM's standby list if they're used again, without reading the disk.
/// </para>
/// </summary>
internal static class MemoryUse
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSizeEx(nint process, nint minimum, nint maximum, uint flags);

    private static int _trimming;

    /// <summary>The working set and the private bytes in MB, one decimal each.</summary>
    public static (double WorkingSet, double Private) Now()
    {
        using var process = Process.GetCurrentProcess();
        return (Megabytes(process.WorkingSet64), Megabytes(process.PrivateMemorySize64));
    }

    /// <summary>The working set, the private bytes, and the managed heap's live size and what the GC has committed, in MB.</summary>
    public static Dictionary<string, double> Snapshot()
    {
        var (workingSet, privateBytes) = Now();
        var gc = GC.GetGCMemoryInfo();
        return new()
        {
            ["working_set"] = workingSet, ["private"] = privateBytes,
            ["managed_heap"] = Megabytes(gc.HeapSizeBytes), ["managed_committed"] = Megabytes(gc.TotalCommittedBytes),
        };
    }

    private static double Megabytes(long bytes) => Math.Round(bytes / 1_048_576.0, 1);

    /// <summary>Gives back what the app freed (on a background thread, so the UI thread never waits for finalizers).</summary>
    public static Task Trim(string why)
    {
        if (Interlocked.Exchange(ref _trimming, 1) == 1) return Task.CompletedTask;
        return Task.Run(() =>
        {
            try
            {
                var before = Now();
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                // -1, -1: as much of the working set as Windows can take out goes out of it.
                using (var process = Process.GetCurrentProcess()) SetProcessWorkingSetSizeEx(process.Handle, -1, -1, 0);
                var after = Now();
                AppLog.Info("memory", $"{why}: working set {before.WorkingSet} → {after.WorkingSet} MB, private {before.Private} → {after.Private} MB");
            }
            catch (Exception error)
            {
                AppLog.Info("memory", $"{why}: trim failed: {error.GetType().Name}");
            }
            finally
            {
                Volatile.Write(ref _trimming, 0);
            }
        });
    }
}
