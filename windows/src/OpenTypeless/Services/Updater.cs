using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.UI.Dispatching;
using OpenTypeless.Native;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// Keeps the app up to date from GitHub Releases: the counterpart of the macOS Updater.
///
/// Checks shortly after launch and then once a day, downloads a newer zip in the background, and installs it when
/// the user clicks Restart to update. A running .exe can't replace itself, so the unpacked new version is started
/// with <c>--apply-update</c> (see <see cref="UpdateInstaller"/>): it waits for this copy to exit, swaps the install
/// folder and starts the result. Nothing is installed while a dictation is being recorded or processed.
///
/// With <b>Install automatically</b> on (4.13, off by default) it also installs by itself, without a window, at the moments
/// <see cref="SilentUpdate"/> allows: right after sign-in, or once the PC has been left alone. The release list is read
/// again just before, so a release withdrawn meanwhile isn't installed.
///
/// Before anything is replaced, the zip's SHA-256 must match the digest GitHub publishes and the unpacked app must
/// carry the expected version. One that needs a newer Windows than this PC has is passed over
/// (<see cref="NeedsNewerSystemException"/>): put in place, it couldn't start.
/// </summary>
public sealed class Updater
{
    public static Updater Shared { get; } = new();

    public enum UpdatePhase
    {
        Idle,
        Checking,
        UpToDate,
        /// <summary>A newer version exists but can't be installed from inside the app (see <see cref="ManualReason"/>).</summary>
        Available,
        Downloading,
        /// <summary>Downloaded and verified; installs on Restart to update.</summary>
        Ready,
        Installing,
        Failed,
    }

    /// <summary>The downloaded app is fine, but not for this PC's Windows.</summary>
    private sealed class NeedsNewerSystemException(AppVersion minimum) : Exception($"needs Windows {minimum}")
    {
        public AppVersion Minimum { get; } = minimum;
    }

    private static readonly AppVersion WindowsVersion = AppVersion.FromSystemVersion(Environment.OSVersion.Version);

    private readonly AppSettings _settings = AppSettings.Shared;
    private DispatcherQueueTimer? _timer;
    private bool _busy;
    private string? _stagedDirectory;

    /// <summary>Raised on the UI thread whenever anything below changes.</summary>
    public event Action? Changed;

    public UpdatePhase Phase { get; private set; } = UpdatePhase.Idle;
    public double Progress { get; private set; }
    public string? Error { get; private set; }
    public AvailableUpdate? Update { get; private set; }
    /// <summary>Why the found update has to be downloaded by hand, if it does.</summary>
    public string? ManualReason { get; private set; }
    /// <summary>Restart to update was clicked during a dictation; it installs as soon as that finishes.</summary>
    public bool InstallPending { get; private set; }

    /// <summary>Set by the app: true while no dictation is being recorded or processed.</summary>
    public Func<bool> CanInstallNow { get; set; } = () => true;
    /// <summary>Set by the app: a dictation, a question, a file being transcribed or a model being downloaded, which a silent install waits out.</summary>
    public Func<bool> IsBusy { get; set; } = () => false;
    /// <summary>Set by the app: one of its windows, or its panel, is open.</summary>
    public Func<bool> HasOpenWindow { get; set; } = () => false;

    /// <summary>The app was opened again by an install nobody asked for, so it opens no window.</summary>
    public bool RelaunchedSilently { get; private set; }
    /// <summary>The version such an install brought, until Home has said so once.</summary>
    public AppVersion? UpdatedTo { get; private set; }

    /// <summary>
    /// The first check, and the tries after sign-in. Kept in fields: a running timer nobody holds can go with the next
    /// garbage collection, and never tick.
    /// </summary>
    private DispatcherQueueTimer? _launchTimer, _loginTimer;
    private DispatcherQueueTimer? _silentTimer;
    /// <summary>When the app opened at sign-in; null when it was opened some other way.</summary>
    private DateTimeOffset? _loginLaunch;
    private DateTimeOffset _lastSilentTick = DateTimeOffset.Now;
    private DateTimeOffset? _lastSilentTry;
    /// <summary>A release list of this PC's own, in the test of a whole update.</summary>
    private readonly Uri? _testFeed = UpdateCheck.TestFeed(Environment.GetEnvironmentVariable("OPENTYPELESS_UPDATE_FEED"));

    /// <summary>Under test, the launch opens no window either: one would hold the install off.</summary>
    public bool IsUnderTest => _testFeed != null;

    private bool InstallsByItself => _settings.AutoCheckUpdates && _settings.AutoInstallUpdates;

    /// <summary>The update that's ready failed to install by itself as often as it's tried: it takes a click now.</summary>
    public bool GaveUpInstalling =>
        Update is { } update && SilentUpdate.Failures(_settings.SilentUpdateFailures, update.Version) >= SilentUpdate.MaxFailures;

    /// <summary>Set by the app: quits so the installer can replace the files.</summary>
    public Action? Quit { get; set; }

    public AppVersion CurrentVersion { get; } =
        AppVersion.FromSystemVersion(typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0));

    public DateTimeOffset? LastChecked => _settings.LastUpdateCheck;

    /// <summary>A build running straight out of the source tree has nothing to update.</summary>
    public bool IsDevelopmentBuild => LaunchAtLogin.IsDevelopmentBuild;

    public bool CanSkip => Update != null && Phase is UpdatePhase.Available or UpdatePhase.Ready;

    /// <summary>The folder this copy runs from, e.g. <c>%LOCALAPPDATA%\Programs\OpenTypeless</c>.</summary>
    public static string InstallDirectory => Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);

    /// <summary><c>%LOCALAPPDATA%\OpenTypeless\Updates</c>: one folder per downloaded version.</summary>
    private static string UpdatesDirectory => Path.Combine(AppPaths.Support, "Updates");

    private static string Platform => UpdateCheck.WindowsPlatform(RuntimeInformation.ProcessArchitecture == Architecture.Arm64);

    private static readonly HttpClient Http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(30) })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private Updater() { }

    // MARK: Schedule

    public void Start(bool atLogin)
    {
        if (IsDevelopmentBuild) return;
        ReportPreviousInstall();
        if (atLogin || _testFeed != null) _loginLaunch = DateTimeOffset.Now;
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        var launch = _launchTimer = dispatcher.CreateTimer();
        launch.Interval = TimeSpan.FromSeconds(10);
        launch.IsRepeating = false;
        launch.Tick += (_, _) =>
        {
            CleanUp();
            CheckIfDue(launch: true);
        };
        launch.Start();
        // The network may not be up yet at sign-in, or a dictation under way: tried again while it's still "at sign-in".
        var login = _loginTimer = dispatcher.CreateTimer();
        login.Interval = TimeSpan.FromSeconds(20);
        login.Tick += (_, _) =>
        {
            if (!AtLogin) login.Stop();
            else if (InstallsByItself && Phase == UpdatePhase.Failed) CheckIfDue(launch: true);
            else ConsiderSilentInstall();
        };
        if (AtLogin) login.Start();
        _silentTimer = dispatcher.CreateTimer();
        _silentTimer.Interval = TimeSpan.FromMinutes(5);
        _silentTimer.Tick += (_, _) => SilentTick();
        _silentTimer.Start();
        _timer = dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromHours(1);
        _timer.Tick += (_, _) => CheckIfDue(launch: false);
        _timer.Start();
    }

    private void CheckIfDue(bool launch)
    {
        if (!_settings.AutoCheckUpdates || _busy) return;
        // With Install automatically on, a newer version takes the place of one that's still waiting.
        if (Phase is not (UpdatePhase.Idle or UpdatePhase.UpToDate or UpdatePhase.Failed) && !(Phase == UpdatePhase.Ready && InstallsByItself)) return;
        var due = launch || LastChecked is not { } last || DateTimeOffset.Now - last >= TimeSpan.FromHours(24);
        if (due) _ = Check(userInitiated: false);
    }

    /// <summary>After an install restart: if the version didn't change, the installer couldn't swap the folder.</summary>
    private void ReportPreviousInstall()
    {
        if (AppVersion.Parse(_settings.SilentlyUpdatedTo) is { } updated && updated == CurrentVersion) UpdatedTo = updated;
        var silentSince = _settings.SilentUpdateSince;
        if (silentSince != null) _settings.SilentUpdateSince = null;
        var raw = _settings.InstallingUpdateVersion;
        if (raw.Length == 0) return;
        _settings.InstallingUpdateVersion = "";
        if (silentSince is { } since && AppVersion.Parse(raw) is { } silent)
        {
            RelaunchedSilently = DateTimeOffset.Now - since < SilentUpdate.QuietRelaunch;
            if (CurrentVersion < silent)
            {
                _settings.SilentUpdateFailures = SilentUpdate.AddingFailure(_settings.SilentUpdateFailures, silent);
                AppLog.Info("update", $"{silent} didn't install by itself, {SilentUpdate.Failures(_settings.SilentUpdateFailures, silent)} time(s)");
            }
            else
            {
                _settings.SilentUpdateFailures = "";
                _settings.SilentlyUpdatedTo = CurrentVersion.ToString();
                UpdatedTo = CurrentVersion;
                AppLog.Info("update", $"updated to {CurrentVersion} by itself");
            }
            return;
        }
        if (AppVersion.Parse(raw) is { } target && CurrentVersion < target)
        {
            Fail(L($"没能安装 {target}，已继续使用 {CurrentVersion}", $"Couldn't install {target}; still on {CurrentVersion}"));
        }
    }

    /// <summary>Removes the previous install folder and downloads that are no newer than this version.</summary>
    private void CleanUp()
    {
        try
        {
            var backup = InstallDirectory + ".old";
            if (Directory.Exists(backup)) Directory.Delete(backup, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        if (!Directory.Exists(UpdatesDirectory)) return;
        foreach (var folder in Directory.GetDirectories(UpdatesDirectory))
        {
            if (AppVersion.Parse(Path.GetFileName(folder)) is { } version && version > CurrentVersion) continue;
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Home has said which version came by itself: it isn't said again.</summary>
    public void UpdatedNoticeSeen()
    {
        _settings.SilentlyUpdatedTo = "";
        UpdatedTo = null;
    }

    // MARK: Installing by itself

    private bool AtLogin => _loginLaunch is { } launch && DateTimeOffset.Now - launch < SilentUpdate.LoginWindow;

    private void SilentTick()
    {
        var gap = DateTimeOffset.Now - _lastSilentTick;
        _lastSilentTick = DateTimeOffset.Now;
        // The PC slept: whoever woke it is about to use it, though no key has been pressed yet.
        if (gap < TimeSpan.FromMinutes(11)) ConsiderSilentInstall();
    }

    private SilentUpdate.Decision SilentDecision(AvailableUpdate update) =>
        SilentUpdate.Decide(InstallsByItself, update.PublishedAt, DateTimeOffset.Now, SilentUpdate.Failures(_settings.SilentUpdateFailures, update.Version),
                            IsBusy(), HasOpenWindow(), Win32.SinceLastInput(), _loginLaunch is { } launch ? DateTimeOffset.Now - launch : null);

    /// <summary>
    /// Installs the update that's ready if this is a moment for it. <paramref name="listed"/>: the release list, read just
    /// now, still has it; otherwise it's read first.
    /// </summary>
    private void ConsiderSilentInstall(bool listed = false)
    {
        if (Phase != UpdatePhase.Ready || _busy || Update is not { } update || SilentDecision(update) != SilentUpdate.Decision.Install) return;
        if (listed)
        {
            AppLog.Info("update", $"installing {update.Version} by itself");
            Install(silently: true);
        }
        else if (AtLogin || _lastSilentTry is not { } last || DateTimeOffset.Now - last >= TimeSpan.FromMinutes(30))
        {
            _lastSilentTry = DateTimeOffset.Now;
            _ = Check(userInitiated: false);
        }
    }

    // MARK: Check and download

    public void CheckNow() => _ = Check(userInitiated: true);

    private async Task Check(bool userInitiated)
    {
        if (_busy) return;
        _busy = true;
        // An update that's ready stays so while a later one is looked for and fetched, and when that fails.
        var quiet = Phase == UpdatePhase.Ready;
        if (!quiet) Set(UpdatePhase.Checking);
        var listed = false;
        try
        {
            listed = await LookForUpdate(userInitiated, quiet);
        }
        catch (Exception error)
        {
            AppLog.Debug("update", "failed: " + error);
            AppLog.Info("update", $"check failed: {AppLog.Kind(error)}");
            if (!quiet || Phase == UpdatePhase.Downloading) Fail(ApiException.From(error).Message);
        }
        finally
        {
            _busy = false;
        }
        if (listed && !userInitiated) ConsiderSilentInstall(listed: true);
    }

    /// <summary>Whether the release list was read and what it asks for done.</summary>
    private async Task<bool> LookForUpdate(bool userInitiated, bool quiet)
    {
        var releases = await UpdateCheck.FetchReleases(Http, _testFeed);
        _settings.LastUpdateCheck = DateTimeOffset.Now;
        var skipped = AppVersion.Parse(_settings.SkippedUpdateVersion);
        var needing = UpdateCheck.NeedingNewerSystem(_settings.UpdatesNeedingNewerSystem, WindowsVersion);
        AvailableUpdate? found;
        if (InstallsByItself && !userInitiated)
        {
            found = SilentUpdate.Pick(releases, Platform, CurrentVersion, skipped, DateTimeOffset.Now, needing);
        }
        else
        {
            found = UpdateCheck.Newest(releases, Platform, CurrentVersion, needing);
            if (!userInitiated && found != null && found.Version == skipped) found = null;
        }
        // Installed or skipped with a click meanwhile.
        if (quiet && Phase != UpdatePhase.Ready) return false;
        if (found == null)
        {
            Update = null;
            _stagedDirectory = null;
            InstallPending = false;
            Set(UpdatePhase.UpToDate);
            AppLog.Info("update", "check: up to date");
            return true;
        }
        if (quiet && found.Version == Update?.Version && found.Sha256 == Update?.Sha256)
        {
            Update = found;
            return true;
        }
        // The same version uploaded again takes the place of the one that's ready, so that one is let go first.
        if (quiet && found.Version != Update?.Version && InstallBlocker(found) == null)
        {
            AppLog.Info("update", $"check: {found.Version} instead of {Update?.Version}");
            if (!await Download(found, quiet: true))
            {
                // Installing the earlier version, or skipping it, was clicked meanwhile.
                return Phase == UpdatePhase.Ready && await LookForUpdate(userInitiated, quiet: true);
            }
            return Phase == UpdatePhase.Ready;
        }
        _stagedDirectory = null;
        Update = found;
        AppLog.Info("update", $"check: {found.Version} available");
        ManualReason = InstallBlocker(found);
        if (ManualReason != null)
        {
            Set(UpdatePhase.Available);
            return true;
        }
        // An earlier release may still be newer than this copy and run here.
        if (!await Download(found, quiet: false)) return await LookForUpdate(userInitiated, quiet: false);
        return true;
    }

    /// <summary>Why <paramref name="update"/> can't be installed in place, or null if it can.</summary>
    private string? InstallBlocker(AvailableUpdate update)
    {
        if (IsDevelopmentBuild) return L("开发版本不会自动更新", "Development builds don't update themselves");
        if (update.Sha256 == null) return L("GitHub 没有提供这个文件的校验值", "GitHub published no checksum for this download");
        var folder = InstallDirectory;
        if (!File.Exists(Path.Combine(folder, "OpenTypeless.exe"))) return L("找不到安装位置", "Can't find where OpenTypeless is installed");
        // The whole folder is replaced, so it must not hold (or be inside) the settings and history.
        if (UpdateInstaller.Overlaps(folder, AppPaths.Support))
        {
            return L($"OpenTypeless 装在了它的数据文件夹里（{folder}），请把它移到别处，比如 %LOCALAPPDATA%\\Programs",
                     $"OpenTypeless is installed in its own data folder ({folder}); move it elsewhere, such as %LOCALAPPDATA%\\Programs");
        }
        // The installer renames the install folder, so both it and its parent must be writable.
        if (!IsWritable(folder) || Path.GetDirectoryName(folder) is not { } parent || !IsWritable(parent))
        {
            return L($"没有权限替换 {folder} 中的 OpenTypeless", $"No permission to replace OpenTypeless in {folder}");
        }
        return null;
    }

    private static bool IsWritable(string folder)
    {
        try
        {
            var probe = Path.Combine(folder, $".opentypeless-write-test-{Guid.NewGuid():N}");
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <param name="quiet">An earlier version is ready and stays so until this one is, so no progress is shown.</param>
    private async Task<bool> Download(AvailableUpdate update, bool quiet)
    {
        var folder = Path.Combine(UpdatesDirectory, update.Version.ToString());
        Directory.CreateDirectory(folder);
        var zip = Path.Combine(folder, update.AssetName);
        Progress = 0;
        if (!quiet) Set(UpdatePhase.Downloading);

        // A zip downloaded by an earlier launch is reused if it's intact.
        var progress = new Progress<double>(value =>
        {
            if (Phase != UpdatePhase.Downloading) return;
            Progress = value;
            Changed?.Invoke();
        });
        var hash = File.Exists(zip) ? await Task.Run(() => HashFile(zip)) : null;
        if (hash != update.Sha256) hash = await Task.Run(() => Fetch(update, zip, progress));
        if (hash != update.Sha256)
        {
            File.Delete(zip);
            throw ApiException.BadResponse(L("下载的文件校验失败", "the download doesn't match its published checksum"));
        }

        string app;
        try
        {
            app = await Task.Run(() => Unpack(zip, Path.Combine(folder, "unpacked"), update.Version));
        }
        catch (NeedsNewerSystemException needs)
        {
            AppLog.Info("update", $"{update.Version} needs Windows {needs.Minimum}, this is {WindowsVersion}: not offered");
            _settings.UpdatesNeedingNewerSystem = UpdateCheck.AddingMinimum(needs.Minimum, hash!, _settings.UpdatesNeedingNewerSystem);
            DeleteDownload(update.Version);
            return false;
        }
        // Installing the earlier version, or skipping it, was clicked meanwhile.
        if (quiet && Phase != UpdatePhase.Ready) return true;
        var before = Update?.Version;
        Update = update;
        _stagedDirectory = app;
        Set(UpdatePhase.Ready);
        if (before != null && before != update.Version) DeleteDownload(before);
        return true;
    }

    /// <summary>Streams the zip to disk and returns its SHA-256.</summary>
    private static async Task<string> Fetch(AvailableUpdate update, string destination, IProgress<double> progress)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, update.DownloadUrl);
        request.Headers.TryAddWithoutValidation("User-Agent", "OpenTypeless");
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        try
        {
            return await Fetch(request, update, destination, progress, timeout.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            throw ApiException.TimedOut(TimeSpan.FromMinutes(15).TotalSeconds);
        }
    }

    private static async Task<string> Fetch(HttpRequestMessage request, AvailableUpdate update, string destination,
                                            IProgress<double> progress, CancellationToken token)
    {
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if (!response.IsSuccessStatusCode) throw ApiException.Http((int)response.StatusCode, update.AssetName);
        var total = response.Content.Headers.ContentLength ?? update.Size;

        var partial = destination + ".partial";
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var input = await response.Content.ReadAsStreamAsync(token))
        await using (var output = File.Create(partial))
        {
            var buffer = new byte[81920];
            long received = 0;
            var lastPercent = -1;
            int read;
            while ((read = await input.ReadAsync(buffer, token)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), token);
                sha.AppendData(buffer, 0, read);
                received += read;
                var percent = total > 0 ? (int)(received * 100 / total) : 0;
                if (percent == lastPercent) continue;
                lastPercent = percent;
                progress.Report(Math.Min(1, percent / 100.0));
            }
        }
        File.Move(partial, destination, overwrite: true);
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    /// <summary>Extracts the zip and returns the folder holding the new OpenTypeless.exe, after checking its version and the Windows it needs.</summary>
    private static string Unpack(string zip, string destination, AppVersion version)
    {
        if (Directory.Exists(destination)) Directory.Delete(destination, recursive: true);
        // Rejects entries that would land outside the destination.
        ZipFile.ExtractToDirectory(zip, destination);
        var exe = Directory.EnumerateFiles(destination, "OpenTypeless.exe", SearchOption.AllDirectories)
                      .OrderBy(path => path.Length).FirstOrDefault()
                  ?? throw ApiException.BadResponse(L("下载的文件里没有 OpenTypeless.exe", "the download has no OpenTypeless.exe"));
        // The managed assembly always carries the <Version> from Directory.Build.props; the native launcher usually does too.
        var assembly = Path.Combine(Path.GetDirectoryName(exe)!, "OpenTypeless.dll");
        var details = FileVersionInfo.GetVersionInfo(File.Exists(assembly) ? assembly : exe);
        var fileVersion = AppVersion.Parse(details.FileVersion);
        if (fileVersion != version)
        {
            throw ApiException.BadResponse(L($"下载的版本是 {fileVersion}，不是 {version}", $"the download is version {fileVersion}, not {version}"));
        }
        if (UpdateCheck.MinimumWindows(details.Comments) is { } minimum && minimum > WindowsVersion) throw new NeedsNewerSystemException(minimum);
        return Path.GetDirectoryName(exe)!;
    }

    // MARK: Install

    /// <summary>Starts the installer and quits. During a dictation, waits until it has finished.</summary>
    public void InstallAndRestart()
    {
        if (Phase != UpdatePhase.Ready || _stagedDirectory == null || Update == null) return;
        if (!CanInstallNow())
        {
            InstallPending = true;
            Changed?.Invoke();
            return;
        }
        Install(silently: false);
    }

    private void Install(bool silently)
    {
        if (_stagedDirectory == null || Update == null) return;
        InstallPending = false;
        var copied = SettingsBackups.CopyBeforeUpdate();
        try
        {
            var start = new ProcessStartInfo(Path.Combine(_stagedDirectory, "OpenTypeless.exe"))
            {
                UseShellExecute = false,
                WorkingDirectory = _stagedDirectory,
            };
            start.ArgumentList.Add(UpdateInstaller.Argument);
            start.ArgumentList.Add(Environment.ProcessId.ToString());
            start.ArgumentList.Add(InstallDirectory);
            Process.Start(start)?.Dispose();
        }
        catch (Exception error)
        {
            Fail(L("无法启动安装：", "Couldn't start the install: ") + error.Message);
            return;
        }
        _settings.InstallingUpdateVersion = Update.Version.ToString();
        _settings.SilentUpdateSince = silently ? DateTimeOffset.Now : null;
        Set(UpdatePhase.Installing);
        // A few milliseconds; a disk that hangs doesn't hold up the update.
        copied.Wait(TimeSpan.FromSeconds(2));
        Quit?.Invoke();
    }

    /// <summary>Called whenever a dictation finishes.</summary>
    public void SessionBecameIdle()
    {
        if (InstallPending) InstallAndRestart();
    }

    /// <summary>Stops offering this version; a manual check still shows it.</summary>
    public void SkipUpdate()
    {
        if (!CanSkip || Update == null) return;
        _settings.SkippedUpdateVersion = Update.Version.ToString();
        DeleteDownload(Update.Version);
        Update = null;
        ManualReason = null;
        InstallPending = false;
        _stagedDirectory = null;
        Set(UpdatePhase.UpToDate);
    }

    private static void DeleteDownload(AppVersion version)
    {
        try
        {
            var folder = Path.Combine(UpdatesDirectory, version.ToString());
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The release page, for the notes or a manual download.</summary>
    public static void OpenInBrowser(Uri url) => Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true })?.Dispose();

    private void Set(UpdatePhase phase)
    {
        Phase = phase;
        if (phase != UpdatePhase.Failed) Error = null;
        Changed?.Invoke();
    }

    /// <summary>A phase and a download's progress for the UI snapshots to draw, with no download running.</summary>
    internal void ShowSample(UpdatePhase phase, double progress = 0, AvailableUpdate? update = null, AppVersion? updatedTo = null)
    {
        Update = update;
        UpdatedTo = updatedTo;
        Progress = progress;
        Set(phase);
    }

    private void Fail(string message)
    {
        Error = message;
        Set(UpdatePhase.Failed);
    }
}
