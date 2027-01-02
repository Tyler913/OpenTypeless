using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using OpenTypeless.Audio;
using OpenTypeless.Input;
using OpenTypeless.Services;
using OpenTypeless.Session;
using OpenTypeless.UI;

namespace OpenTypeless;

/// <summary>
/// A tray app with no main window: the counterpart of the macOS AppDelegate. Owns the session controller,
/// the hotkey hook, the tray icon and popover, and the settings window.
/// </summary>
public partial class App : Application
{
    private readonly AppSettings _settings = AppSettings.Shared;
    private readonly HotkeyMonitor _hotkey = HotkeyMonitor.Shared;
    private SessionController _controller = null!;
    private TrayIcon _tray = null!;
    /// <summary>The tray panel, built on its first opening, as the tray's menu and the capsule are.</summary>
    private PopoverWindow? _popover;
    private TrayMenu _trayMenu = null!;
    private SettingsWindow? _settingsWindow;
    private OnboardingWindow? _onboarding;
    private DispatcherQueue? _dispatcher;

    public App()
    {
        InitializeComponent();
        if (Program.SnapshotDirectory != null)
        {
            var arguments = Environment.GetCommandLineArgs();
            if (arguments.Contains("--dark")) RequestedTheme = ApplicationTheme.Dark;
            else if (arguments.Contains("--light")) RequestedTheme = ApplicationTheme.Light;
        }
        // Hidden windows are all we have most of the time; only Quit ends the app.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        UnhandledException += (_, e) =>
        {
            AppLog.Debug("app", "unhandled: " + e.Exception);
            AppLog.Crash("app", e.Exception);
            if (Program.SnapshotDirectory is { } directory)
            {
                Program.SnapshotExitCode = 1;
                try
                {
                    Directory.CreateDirectory(directory);
                    File.WriteAllText(Path.Combine(directory, "error.txt"), e.Exception.ToString());
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                Exit();
            }
            // A run whose numbers can't be trusted gives none.
            if (Program.MeasureFile is { } file)
            {
                Program.SnapshotExitCode = 1;
                try
                {
                    File.WriteAllText(file + ".error.txt", e.Exception.ToString());
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                Exit();
            }
            e.Handled = true;
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (Program.SnapshotDirectory is { } directory)
        {
            _ = UISnapshots.Run(directory);
            return;
        }
        if (Program.MeasureFile is { } measurements)
        {
            _ = UIMeasure.Run(measurements);
            return;
        }
        if (Program.PasteCheck is { } paste)
        {
            _ = PasteCheck.Run(paste.File, paste.Target);
            return;
        }
        if (Program.MouseProbe is { } mouse)
        {
            _ = MouseProbe.Run(mouse.File, mouse.Seconds, mouse.Simulate);
            return;
        }

        // The speakers a crash left muted mid-recording are turned back on.
        OutputMute.RestoreLeftover();
        _controller = new SessionController();
        AppLog.ShowCopied = () => _controller.Hud.Show(new HudPhase.Copied(), 1.6);
        _tray = new TrayIcon();
        TextInserter.ClipboardOwner = _tray.Hwnd;
        PanelClock.Follow(_controller);
        _trayMenu = new TrayMenu(_controller, page => ShowSettings(page, SettingsOpenSource.Menu), Quit);
        _tray.Clicked += rect => Popover().Toggle(rect);
        // The secondary click (and Shift+F10 or the Menu key) shows the command menu; an open panel closes first.
        _tray.ContextMenuRequested += point =>
        {
            _popover?.Dismiss();
            _trayMenu.Show(point);
        };
        // No pings while the PC sleeps, so the wait across it isn't taken for a stall.
        _tray.Suspending += StallWatch.Shared.Pause;
        _tray.Resumed += StallWatch.Shared.Resume;
        _tray.Resumed += _controller.ForgetConnections;
        _tray.Locked += _controller.SystemLocked;
        _tray.Unlocked += _controller.SystemUnlocked;
        // Windows may drop the keyboard hook across a sleep or a lock, with no notification: installed again then.
        _tray.Resumed += () => _hotkey.Reinstall(afterUnlock: false);
        _tray.Unlocked += () => _hotkey.Reinstall(afterUnlock: true);

        _hotkey.Hotkey = _settings.Hotkey;
        _hotkey.Shortcuts = _settings.Shortcuts;
        _hotkey.ModeChordKeys = _controller.UpdateModeChords();
        _hotkey.ModeDigitsOffered = _controller.UpdateModeDigits();
        _controller.DigitRunChanged += run => _hotkey.DictationRun = run;
        _hotkey.OnModeDigit = (digit, _) => _controller.ModeDigitPressed(digit);
        _hotkey.OnPress = _controller.HotkeyPressed;
        _hotkey.OnRelease = _controller.HotkeyReleased;
        _hotkey.OnOtherKey = _controller.OtherKeyPressed;
        _hotkey.OnEscape = _controller.EscapePressed;
        _hotkey.OnSendKey = _controller.SendKeyPressed;
        _hotkey.OnAskPress = _controller.AskPressed;
        _hotkey.OnAskRelease = _controller.AskReleased;
        _hotkey.OnAskOtherKey = _controller.AskOtherKeyPressed;
        _hotkey.OnModePress = _controller.ModePressed;
        _hotkey.OnModeRelease = _controller.ModeReleased;
        _hotkey.OnModeOtherKey = _controller.ModeOtherKeyPressed;
        _hotkey.OnAction = action => _controller.Perform(action, _settings.Shortcut(action));
        _hotkey.Start();

        _settings.PropertyChanged += OnSettingsChanged;
        _controller.StateChanged += () =>
        {
            // Esc cancels a dictation under way, and then shouldn't reach the focused app too.
            // So does Esc closing a question's card (WO-75).
            _hotkey.SwallowsEscape = _controller.KeepsEscape;
            UpdateSendKey();
            _tray.SetState(_controller.State);
            if (_controller.State != TypelessCore.SessionPhase.Idle) return;
            // Once the dictation that just ended is in History: a pending "Restart to update" quits the app there and then.
            _dispatcher?.TryEnqueue(DispatcherQueuePriority.Low, Updater.Shared.SessionBecameIdle);
            _dispatcher?.TryEnqueue(ScheduleIdleTrim);
            // A warm microphone that failed during the dictation is opened again.
            _dispatcher?.TryEnqueue(_controller.UpdateWarmMicrophone);
        };
        // A question's card shows or goes: Esc closes it, and isn't typed into the app in front meanwhile. The card goes
        // on its own once the user moves on (WO-80), and Esc goes through again from then.
        _controller.AskCard.ShownChanged += () => _hotkey.SwallowsEscape = _controller.KeepsEscape;
        // So does a redo's capsule (WO-167): it goes up, or something else takes its place.
        _controller.Hud.Model.PhaseChanged += () => _hotkey.SwallowsEscape = _controller.KeepsEscape;
        // A link to a mode (modes/ask, WO-217) lands on it.
        _controller.OpenSettingsRequested += page =>
        {
            if (SettingsAnchor.Pane(page, _settings) is { } mode) ShowSettingsAt(mode, SettingsOpenSource.Link);
            else ShowSettings(SettingsPageInfo.Parse(page), SettingsOpenSource.Link);
        };
        // The capsule's "No sound · Change": on its section, instead of the page's setup issue.
        _controller.LandSettingsRequested += (pageName, section, row) =>
        {
            if (SettingsPageInfo.Parse(pageName) is not { } target) return;
            var window = Settings();
            window.Show(target, landsOnIssue: false, from: SettingsOpenSource.Link);
            window.Land(new SettingsAnchor(target, section, row));
        };
        // The capsule's "Check: … · Show" (WO-219): History, on that dictation.
        _controller.ShowInHistoryRequested += record =>
        {
            var window = Settings();
            window.Show(SettingsPage.History, landsOnIssue: false, from: SettingsOpenSource.Link);
            window.ShowInHistory(record);
        };
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        _dispatcher = dispatcher;
        // The sync folder, if one is picked (WO-76): synced now, then on every change.
        FolderSync.Shared.Start(dispatcher);
        // Copies of the settings on this PC, one a day at most.
        if (!Program.MeasuresLaunch) SettingsBackups.Start();
        // Settings or keys that were in use just now.
        _settings.KeepReading(action => dispatcher.TryEnqueue(() => action()));
        // Launching the app again (Start menu, Explorer) shows Home, like reopening it on macOS.
        Program.ActivationRequested += () => dispatcher.TryEnqueue(() =>
        {
            if (_onboarding != null) _onboarding.Show(); else ShowSettings(SettingsPage.Home, SettingsOpenSource.Dock);
        });
        // An opentypeless:// link opened while the app runs (see LinkProtocol).
        Program.LinkRequested += link => dispatcher.TryEnqueue(() => FollowLink(link));

        _controller.RefreshModelInfo();
        LaunchAtLogin.RefreshPathIfRegistered();
        if (!LaunchAtLogin.IsDevelopmentBuild) InstallerRegistration.SyncVersion(Updater.Shared.CurrentVersion.ToString());
        LinkProtocol.Register();
        // Measuring on CI's runner (IdleMeasure): no login entry there.
        // Nor by stand-ins for settings that couldn't be read: the saved ones may say it's been done, and it since turned off.
        if (!Program.MeasuresLaunch && !_settings.AreStandIns) LaunchAtLogin.EnableByDefaultOnce(_settings);
        _ = UsageStore.Shared; // counts the dictations History already has, the first time
        // History's records and the usage ledger still waiting to be written when the process ends some other way than
        // Quit (Quit and Windows ending the session flush them first).
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            AppDataWrites.Queue.Flush();
            // A delete in History whose Undo hadn't expired yet is final now (WO-69).
            DeletedDictations.Trash.Empty();
        };
        _controller.UpdateWarmMicrophone();
        AudioDevices.Changed += () => _dispatcher?.TryEnqueue(_controller.DevicesChanged);
        AudioDevices.Start();
        // Read now, off the UI thread, so the General page has its microphone list the first time it opens.
        _ = MicrophoneList.ReadAsync();
        PriceStore.Shared.RefreshIfStale();
        Updater.Shared.CanInstallNow = () => _controller.State == TypelessCore.SessionPhase.Idle;
        Updater.Shared.IsBusy = () => _controller.IsBusy || SpeechModel.Shared.Store.IsDownloading;
        Updater.Shared.HasOpenWindow = () =>
            _settingsWindow is { IsVisible: true } || _onboarding != null || _popover is { IsOpen: true } || ScratchpadWindow.IsShown;
        Updater.Shared.Quit = Quit;
        // Nor an update check, which could install one.
        if (!Program.MeasuresLaunch) Updater.Shared.Start(Program.LaunchedAtLogin);
        // From a few seconds on, so the launch itself (the first window drawn) isn't reported.
        StallWatch.Shared.Start(dispatcher);
        // Launching touches far more than waiting for the hotkey needs (the history read, the first window): given back
        // once the app has settled, if nothing is open by then.
        ScheduleIdleTrim();

        // Ready for the hotkey: how long that took from the process's start, and the memory then, in app.log.
        var launch = IdleMeasure.SinceProcessStart();
        var launchMemory = MemoryUse.Now();
        AppLog.Info("launch", $"ready {launch.TotalMilliseconds:F0} ms after the process started, memory {launchMemory.WorkingSet} MB working set, {launchMemory.Private} MB private");
        if (Program.IdleMeasureFile is { } idleFile)
        {
            _ = IdleMeasure.Run(idleFile, launch, launchMemory, () => ShowSettings(SettingsPage.Home, SettingsOpenSource.Launch), Quit);
            return;
        }
        if (Program.SoakMeasureFile is { } soakFile)
        {
            _ = SoakMeasure.Run(soakFile, _controller, Quit);
            return;
        }

        // Dictations that failed for want of a network or a provider are sent again by themselves, those of the last day too.
        _controller.Retrier.Start();
        // From here on a crash isn't the end of the hotkey.
        CrashRestarter.Start(Program.RestartedAfterCrash);

        // The very first launch shows the guide; it marks itself as seen as soon as it appears.
        if (!_settings.AreStandIns && Onboarding.ShouldShow(_settings))
        {
            _settings.DidShowOnboarding = true;
            _onboarding = new OnboardingWindow(_controller, () =>
            {
                _onboarding = null;
                ShowSetupOrHome();
            });
            _onboarding.Show();
        }
        // Updated by itself (4.13): nobody asked, so nothing opens. The panel says what's missing, if anything is.
        else if (Updater.Shared.RelaunchedSilently) AppLog.Info("launch", "after an update that installed by itself: no window");
        // Nor after a crash, whoever is at the keyboard is in the middle of something else.
        else if (Program.RestartedAfterCrash) AppLog.Info("launch", "opened again by Windows after a crash or a hang: no window");
        else if (Updater.Shared.IsUnderTest) { }
        // Otherwise ask for what we need up front, so the first dictation just works.
        else if (!Permissions.MicrophoneGranted) ShowSettings(SettingsPage.Recording, SettingsOpenSource.Launch);
        else if (!_settings.AreStandIns && !_settings.KeysAreUnread && SpeechModel.SetupIssue(_settings) is { } issue) ShowSettings(SettingsPageInfo.Parse(issue.Page), SettingsOpenSource.Launch);
        // Started by a link: the link is what was asked for, not Home.
        else if (Program.LaunchLink is { } link) FollowLink(link);
        // A manual launch opens Home (new tray icons start hidden in the overflow area, so it also shows the app is
        // running); starting at sign-in stays in the tray unless the user asked for Home then too.
        else if (!Program.LaunchedAtLogin || _settings.ShowHomeAtLogin) ShowSettings(SettingsPage.Home, SettingsOpenSource.Launch);
    }

    /// <summary>Follows an opentypeless:// link (see <see cref="TypelessCore.AppLink"/>); anything else is ignored.</summary>
    private void FollowLink(string text)
    {
        if (TypelessCore.AppLink.Parse(text) is { } link) _controller.Open(link, TypelessCore.AppLink.SettingsPage(text));
        else AppLog.Info("links", "unknown link ignored");
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppSettings.KeepMicrophoneWarm) or nameof(AppSettings.MicrophoneId))
        {
            _dispatcher?.TryEnqueue(_controller.UpdateWarmMicrophone);
        }
        if (e.PropertyName == nameof(AppSettings.Hotkey))
        {
            var hotkey = _settings.Hotkey;
            if (_hotkey.Hotkey != hotkey) _hotkey.Hotkey = hotkey;
        }
        if (e.PropertyName is nameof(AppSettings.Shortcuts) or nameof(AppSettings.CustomModes) or nameof(AppSettings.CustomModeSlots) or "")
            _hotkey.Shortcuts = _settings.Shortcuts;
        // Translation or command mode turned on or off, a chord changed, or the hotkey became one of a chord's keys.
        if (e.PropertyName is nameof(AppSettings.Hotkey) or nameof(AppSettings.TranslationEnabled) or nameof(AppSettings.TranslationLanguage)
            or nameof(AppSettings.TranslationOtherLanguage) or nameof(AppSettings.TranslationChord)
            or nameof(AppSettings.CommandModeEnabled) or nameof(AppSettings.CommandChord))
        {
            _dispatcher?.TryEnqueue(() => _hotkey.ModeChordKeys = _controller.UpdateModeChords());
        }
        // A mode made, deleted, or switched on or off, the digits themselves, or the key they're pressed with (WO-207).
        if (e.PropertyName is nameof(AppSettings.ModeDigits) or nameof(AppSettings.CustomModes) or nameof(AppSettings.Hotkey) or "")
        {
            _dispatcher?.TryEnqueue(() => _hotkey.ModeDigitsOffered = _controller.UpdateModeDigits());
        }
        if (e.PropertyName == nameof(AppSettings.SendKey)) UpdateSendKey();
    }

    /// <summary>The send key only means "finish and send" while a dictation is recording; otherwise it's the focused app's.</summary>
    private void UpdateSendKey()
    {
        _hotkey.RecordingSendKey = _controller.State == TypelessCore.SessionPhase.Recording ? _settings.SendKey : TypelessCore.SendKey.Off;
    }

    /// <summary>After the guide: the page for whatever is still missing, or Home.</summary>
    private void ShowSetupOrHome()
    {
        if (!Permissions.MicrophoneGranted) ShowSettings(SettingsPage.Recording, SettingsOpenSource.Launch);
        else if (SpeechModel.SetupIssue(_settings) is { } issue) ShowSettings(SettingsPageInfo.Parse(issue.Page), SettingsOpenSource.Launch);
        else ShowSettings(SettingsPage.Home, SettingsOpenSource.Launch);
    }

    private void ShowSettings(SettingsPage? page, SettingsOpenSource from)
    {
        Settings().Show(page, from: from);
    }

    /// <summary>The settings window landed on <paramref name="anchor"/> (WO-104: the tray panel's Fix and Ask's "Set a key").</summary>
    private void ShowSettingsAt(SettingsAnchor anchor, SettingsOpenSource from)
    {
        Settings().Show(anchor, from);
    }

    /// <summary>How long a hidden settings window is kept, so that opening it again right away is as quick as before.</summary>
    private static readonly TimeSpan SettingsReleaseDelay = TimeSpan.FromSeconds(20);
    /// <summary>How long the app waits, idle with no window, before it gives back what a dictation used.</summary>
    private static readonly TimeSpan IdleTrimDelay = TimeSpan.FromMinutes(2);
    private DispatcherQueueTimer? _releaseSettings;
    private DispatcherQueueTimer? _idleTrim;

    /// <summary>The settings window, made again if it was released.</summary>
    private SettingsWindow Settings()
    {
        _releaseSettings?.Stop();
        if (_settingsWindow is { } shown) return shown;
        var window = new SettingsWindow(_controller);
        window.Hidden += ScheduleSettingsRelease;
        _settingsWindow = window;
        return window;
    }

    private void ScheduleSettingsRelease()
    {
        if (_dispatcher is null) return;
        if (_releaseSettings is null)
        {
            _releaseSettings = _dispatcher.CreateTimer();
            _releaseSettings.Interval = SettingsReleaseDelay;
            _releaseSettings.IsRepeating = false;
            _releaseSettings.Tick += (timer, _) =>
            {
                timer.Stop();
                ReleaseSettings();
            };
        }
        _releaseSettings.Stop();
        _releaseSettings.Start();
    }

    /// <summary>
    /// The hidden settings window is closed for good, its whole visual tree with it, and the memory goes back (the owner saw
    /// 150 MB with no window open). The next opening builds it again, on the page asked for or Home.
    /// </summary>
    private void ReleaseSettings()
    {
        if (_settingsWindow is not { IsVisible: false } window) return;
        _settingsWindow = null;
        window.Hidden -= ScheduleSettingsRelease;
        window.CloseForExit();
        _ = MemoryUse.Trim("settings window released");
    }

    /// <summary>Some minutes after a dictation, with no window open, what it used is given back too.</summary>
    private void ScheduleIdleTrim()
    {
        if (_dispatcher is null) return;
        if (_idleTrim is null)
        {
            _idleTrim = _dispatcher.CreateTimer();
            _idleTrim.Interval = IdleTrimDelay;
            _idleTrim.IsRepeating = false;
            _idleTrim.Tick += (timer, _) =>
            {
                timer.Stop();
                if (_controller.State == TypelessCore.SessionPhase.Idle && _settingsWindow is not { IsVisible: true })
                    _ = MemoryUse.Trim("idle");
            };
        }
        _idleTrim.Stop();
        _idleTrim.Start();
        ScheduleModelUnload();
    }

    /// <summary>How long the on-device model stays loaded after a dictation: it holds some 250 MB.</summary>
    private static readonly TimeSpan ModelIdleUnload = TimeSpan.FromMinutes(15);
    private DispatcherQueueTimer? _modelUnload;

    /// <summary>
    /// The on-device speech model, once loaded, stayed for as long as the app ran. A quarter of an hour without a dictation
    /// lets it go; the next hotkey press loads it again in the background as the recording starts (SessionController's
    /// Warm), so only a very short first dictation can wait for it.
    /// </summary>
    private void ScheduleModelUnload()
    {
        if (_dispatcher is null || !SpeechModel.Shared.Transcriber.IsLoaded) return;
        if (_modelUnload is null)
        {
            _modelUnload = _dispatcher.CreateTimer();
            _modelUnload.Interval = ModelIdleUnload;
            _modelUnload.IsRepeating = false;
            _modelUnload.Tick += async (timer, _) =>
            {
                timer.Stop();
                if (_controller.State != TypelessCore.SessionPhase.Idle) return;
                await SpeechModel.Shared.Transcriber.Unload();
                AppLog.Info("model", "on-device model unloaded after 15 min without a dictation");
                _ = MemoryUse.Trim("model unloaded");
            };
        }
        _modelUnload.Stop();
        _modelUnload.Start();
    }

    private PopoverWindow Popover() => _popover ??= new PopoverWindow(_controller,
        page => ShowSettings(page, SettingsOpenSource.Popover), Quit, anchor => ShowSettingsAt(anchor, SettingsOpenSource.Popover));

    private void Quit()
    {
        // Quitting takes the UI thread for a moment on purpose: that isn't a stall to log.
        StallWatch.Shared.Stop();
        CrashRestarter.Stop();
        _popover?.Dismiss();
        // Quitting mid-recording keeps what was said, retryable from History; so does a file being transcribed.
        _controller.StopRecovery("quitting");
        if (_controller.State != TypelessCore.SessionPhase.Idle) _controller.StopForQuit();
        _controller.StopFilesForQuit();
        // And mustn't leave the speakers muted or lowered, nor the apps a recording paused waiting to be resumed.
        OutputMute.RestoreLeftover();
        _tray.Dispose();
        _onboarding?.CloseForExit();
        _settingsWindow?.CloseForExit();
        // The Scratchpad's last keystrokes, saved a second after typing stops, are written now.
        ScratchpadWindow.CloseForQuit();
        _settings.Flush();
        // History's records (the one StopForQuit just saved included) and the usage ledger still waiting to be written.
        AppDataWrites.Queue.Flush();
        // A delete in History whose Undo hadn't expired yet is final now (WO-69).
        DeletedDictations.Trash.Empty();
        // Last: a quit that gets this far was a normal one.
        AppLog.Quit("quit");
        WindowHelpers.CloseFloating();
        Exit();
    }
}
