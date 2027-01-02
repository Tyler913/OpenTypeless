import AppKit
import Combine
import SwiftUI
import TypelessCore

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private let settings = AppSettings.shared
    private let controller = SessionController()
    private let hotkey = HotkeyMonitor.shared
    private let updater = Updater.shared
    private lazy var settingsWindow = SettingsWindowController(controller: controller)
    private lazy var onboarding = OnboardingWindowController(controller: controller) { [weak self] in self?.showSetupOrHome() }
    private var statusItem: NSStatusItem!
    private var popover: StatusPopover!
    private var cancellables: Set<AnyCancellable> = []
    private var menuLanguage: AppLanguage?
    private var launchedAtLogin = false

    func applicationWillFinishLaunching(_ notification: Notification) {
        // The open-application event that says "login item" is only current while launching.
        launchedAtLogin = LaunchAtLogin.wasLaunchedAtLogin()
        // app.log's launch line, and the previous run's marker if it didn't quit normally (see AppLog).
        AppLog.launched()
        // A line per provider request (TypelessCore has no log of its own).
        NetLog.sink = { AppLog.info("net", $0) }
        AppLog.showCopied = { [weak self] in self?.controller.hud.show(.copied, autoHideAfter: 1.6) }
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        // The speakers a crash left muted mid-recording are turned back on.
        OutputMute.restoreLeftover()
        setUpMainMenu()
        setUpStatusItem()
        _ = PanelFrontApp.shared // WO-160: the panel's "In Mail: …" follows the app in front from launch, not first open.

        hotkey.hotkey = settings.hotkey
        hotkey.shortcuts = settings.shortcutMap
        hotkey.modeChordKeys = controller.updateModeChords()
        hotkey.modeDigitsOffered = controller.updateModeDigits()
        controller.onDigitRun = { [weak self] run in self?.hotkey.dictationRun = run }
        hotkey.onModeDigit = { [weak self] digit, _ in self?.controller.modeDigitPressed(digit) }
        hotkey.onPress = { [weak self] time in self?.controller.hotkeyPressed(at: time) }
        hotkey.onRelease = { [weak self] time in self?.controller.hotkeyReleased(at: time) }
        hotkey.onOtherKey = { [weak self] key, time in self?.controller.otherKeyPressed(key, at: time) }
        hotkey.onEscape = { [weak self] in self?.controller.escapePressed() }
        hotkey.onSendKey = { [weak self] in self?.controller.sendKeyPressed() }
        hotkey.onAskPress = { [weak self] time in self?.controller.askPressed(at: time) }
        hotkey.onAskRelease = { [weak self] time in self?.controller.askReleased(at: time) }
        hotkey.onAskOtherKey = { [weak self] time in self?.controller.askOtherKeyPressed(at: time) }
        hotkey.onModePress = { [weak self] slot, time in self?.controller.modePressed(slot, at: time) }
        hotkey.onModeRelease = { [weak self] slot, time in self?.controller.modeReleased(slot, at: time) }
        hotkey.onModeOtherKey = { [weak self] slot, time in self?.controller.modeOtherKeyPressed(slot, at: time) }
        hotkey.onAction = { [weak self] action in
            guard let self else { return }
            self.controller.perform(action, shortcut: self.settings.shortcut(for: action))
        }
        hotkey.start()
        // The sync folder, if one is picked (WO-76): synced now, then on every change.
        FolderSync.shared.start()
        // Copies of the settings on this Mac, one a day at most.
        if !SoakMeasure.measuresLaunch { SettingsBackups.start() }

        settings.objectWillChange
            .receive(on: RunLoop.main)
            .sink { [weak self] in
                guard let self else { return }
                if self.hotkey.hotkey != self.settings.hotkey { self.hotkey.hotkey = self.settings.hotkey }
                let shortcuts = self.settings.shortcutMap
                if self.hotkey.shortcuts != shortcuts { self.hotkey.shortcuts = shortcuts }
                // Translation or command mode turned on or off, a chord changed, or the hotkey became one of a chord's keys.
                let chordKeys = self.controller.updateModeChords()
                if self.hotkey.modeChordKeys != chordKeys { self.hotkey.modeChordKeys = chordKeys }
                // A mode made, deleted, or switched on or off, or the digits themselves (WO-207).
                let digits = self.controller.updateModeDigits()
                if self.hotkey.modeDigitsOffered != digits { self.hotkey.modeDigitsOffered = digits }
                self.updateSendKey(self.controller.state)
                if self.menuLanguage != AppLanguage.resolved { self.setUpMainMenu() }
                self.controller.updateWarmMicrophone()
            }
            .store(in: &cancellables)

        // A question's card shows or goes: Esc closes it, and isn't typed into the app in front meanwhile. The card goes
        // on its own once the user moves on (WO-80), and Esc goes through again from then.
        controller.askCard.model.$stage
            .receive(on: RunLoop.main)
            .sink { [weak self] _ in self?.updateSwallowsEscape() }
            .store(in: &cancellables)
        // So does a redo's capsule (WO-167): it goes up, or something else takes its place.
        controller.hud.model.$phase
            .receive(on: RunLoop.main)
            .sink { [weak self] _ in self?.updateSwallowsEscape() }
            .store(in: &cancellables)

        controller.$state
            .receive(on: RunLoop.main)
            .sink { [weak self] state in
                // Esc cancels a dictation under way, and then shouldn't reach the focused app too.
                // So does Esc closing a question's card (WO-75).
                self?.updateSwallowsEscape()
                self?.updateStatusIcon(state)
                guard state == .idle else { return }
                self?.updater.sessionBecameIdle()
                // A warm microphone that failed, or that the chosen input came back for, during the dictation.
                self?.controller.updateWarmMicrophone()
            }
            .store(in: &cancellables)
        // Not a run-loop turn later, like the above: a Return pressed just after the recording ended would still be
        // taken for the send key then, and kept from the app for nothing. Nor is Esc let through for that turn once a
        // dictation is under way, whatever else there is for it to stop.
        controller.$state
            .sink { [weak self] state in
                self?.updateSendKey(state)
                if state != .idle, self?.hotkey.swallowsEscape == false { self?.hotkey.swallowsEscape = true }
            }
            .store(in: &cancellables)

        // Permission changes go in app.log (granted or not, nothing else).
        PermissionsMonitor.shared.$microphoneGranted.removeDuplicates().dropFirst()
            .sink { AppLog.info("permissions", "microphone \($0 ? "granted" : "not granted")") }
            .store(in: &cancellables)
        PermissionsMonitor.shared.$accessibilityGranted.removeDuplicates().dropFirst()
            .sink { AppLog.info("permissions", "accessibility \($0 ? "granted" : "not granted")") }
            .store(in: &cancellables)
        PermissionsMonitor.shared.logProtectionOverride()

        NotificationCenter.default.addObserver(forName: .openSettings, object: nil, queue: .main) { [weak self] note in
            let raw = note.userInfo?["page"] as? String
            let page = SettingsPage.parse(raw)
            // With a section (the capsule's "No sound · Change"), it lands there instead of on the page's setup issue.
            let section = note.userInfo?["section"] as? String
            let row = note.userInfo?["row"] as? String
            // With a dictation (the capsule's "Check: … · Show", WO-219), History opens on it.
            let record = note.userInfo?["record"] as? String
            Task { @MainActor in
                guard let self else { return }
                if let record { self.settingsWindow.navigation.historyEntry = HistoryEntryRequest(record: record) }
                // A link to a mode (`modes/ask`, WO-217) lands on it.
                let landing = page.flatMap { page in section.map { SettingsAnchor(page: page, section: $0, row: row) } }
                    ?? SettingsAnchor.pane(raw, settings: self.settings)
                self.settingsWindow.show(page: page, landsOnIssue: landing == nil, from: .link)
                if let landing { self.settingsWindow.navigation.land(on: landing) }
            }
        }

        // Keys whose file couldn't be read just now.
        settings.retryKeys()
        controller.refreshModelInfo()
        _ = UsageStore.shared // counts the dictations History already has, the first time
        controller.updateWarmMicrophone()
        // Read now, off the main thread, so the Recording & text page has its microphone list the first time it opens.
        SystemStatus.shared.refresh()
        PriceStore.shared.refreshIfStale()
        // Measuring on CI's runner (`IdleMeasure`): no login item there.
        if !SoakMeasure.measuresLaunch { LaunchAtLogin.enableByDefaultOnce() }
        // Speech-to-text on this Mac: the spoken language's model is fetched now if it isn't there yet.
        if settings.speechEngine == .onDevice {
            let language = settings.sttLanguage
            Task { @MainActor in
                if let locale = await OnDeviceModels.locale(for: language) { OnDeviceModels.shared.install(locale) }
            }
        }
        updater.canInstallNow = { [weak self] in self?.controller.state == .idle }
        updater.isBusy = { [weak self] in
            guard let self else { return true }
            return self.controller.state != .idle || self.controller.keepsEscape || self.controller.isRecovering
                || !self.controller.files.progress.isEmpty
        }
        updater.hasOpenWindow = { [weak self] in
            guard let self else { return true }
            // The capsule and the menu bar's own item are windows too, without a title bar.
            return self.popover.isShown || self.onboarding.isShown
                || NSApp.windows.contains { $0.styleMask.contains(.titled) && ($0.isVisible || $0.isMiniaturized) }
        }
        // Nor an update check, which could install one.
        if !SoakMeasure.measuresLaunch { updater.start(atLogin: launchedAtLogin || LaunchAtLogin.wasLaunchedAtLogin()) }
        // From a few seconds on, so the launch itself (the first window drawn) isn't reported.
        StallWatch.shared.start()
        // Launching reads every dictation (most of it decoded off the main thread and dropped) and draws the first window:
        // what of that is freed goes back to the system once the app has settled, as on Windows, instead of staying with
        // malloc for a later that a launch at login may never bring. Not mid-dictation, which is using it.
        DispatchQueue.main.asyncAfter(deadline: .now() + 30) { [weak self] in
            guard self?.controller.state == .idle else { return }
            MemoryUse.giveBack()
        }
        // What the app holds once it has settled, in app.log, for a report about its memory.
        DispatchQueue.main.asyncAfter(deadline: .now() + 60) { MemoryUse.log("a minute after launch") }
        // Sleep, wake, lock and unlock, and the audio devices coming and going, in the log.
        SystemEvents.start()
        Microphones.logChanges()

        // Ready for the hotkey: how long that took from the process's start, and the memory then, in app.log.
        let launch = IdleMeasure.sinceProcessStart
        let launchMemory = MemoryUse.megabytes
        if let launch, let launchMemory {
            AppLog.info("launch", "ready \(Int((launch * 1000).rounded())) ms after the process started, memory \(launchMemory) MB")
        }
        if let file = IdleMeasure.file {
            IdleMeasure.run(to: file, launch: launch, memory: launchMemory) { [weak self] in
                self?.settingsWindow.show(page: .home, from: .launch)
            }
            return
        }
        if let file = SoakMeasure.file {
            SoakMeasure.run(to: file, controller: controller)
            return
        }

        // Dictations that failed for want of a network or a provider are sent again by themselves, those of the last day too.
        controller.autoRetry.start()

        // The very first launch shows the guide, which asks for the microphone and Accessibility on its "Try it" step.
        if Onboarding.shouldShow(settings) {
            onboarding.show()
            return
        }
        // Updated by itself (4.13): nobody asked, so nothing opens. The panel says what's missing, if anything is.
        if updater.relaunchedSilently {
            AppLog.info("launch", "after an update that installed by itself: no window")
            return
        }
        if updater.isUnderTest { return }
        // Otherwise ask for what we need up front, so the first dictation just works.
        if !Permissions.microphoneGranted { Permissions.requestMicrophone { _ in } }
        // Given for chosen apps only (macOS 27.3), it's the user's choice: Home says what it lacks, not a window at every login.
        if !Permissions.accessibilityGranted, Permissions.inputAccess == .none {
            Permissions.promptAccessibility()
            settingsWindow.show(page: .recording, from: .launch)
        } else if !settings.speechReady, !settings.keysAreUnread {
            settingsWindow.show(page: .ai, from: .launch)
        } else if !(launchedAtLogin || LaunchAtLogin.wasLaunchedAtLogin()) || settings.showHomeAtLogin {
            // A manual launch opens Home; starting at login stays in the menu bar unless the user asked for Home then too.
            settingsWindow.show(page: .home, from: .launch)
        }
    }

    /// Esc is kept from the app in front while it stops something here: a dictation under way, a question's card, a redo
    /// whose capsule shows (`SessionController.keepsEscape`).
    private func updateSwallowsEscape() {
        let keeps = controller.keepsEscape
        if hotkey.swallowsEscape != keeps { hotkey.swallowsEscape = keeps }
    }

    /// The send key only means "finish and send" while a dictation is recording; otherwise it's the focused app's.
    private func updateSendKey(_ state: SessionController.State) {
        let key = state == .recording ? settings.sendKey : .off
        if hotkey.recordingSendKey != key { hotkey.recordingSendKey = key }
        if hotkey.sendKey != settings.sendKey { hotkey.sendKey = settings.sendKey }
    }

    /// After the guide: the page for whatever is still missing, or Home.
    private func showSetupOrHome() {
        if !Permissions.accessibilityGranted {
            settingsWindow.show(page: .recording, from: .launch)
        } else if !settings.speechReady {
            settingsWindow.show(page: .ai, from: .launch)
        } else {
            settingsWindow.show(page: .home, from: .launch)
        }
    }

    /// opentypeless:// links (see `AppLink`), and audio and video files opened with the app (Finder's Open With, or
    /// dropped on its icon): History offers to transcribe them.
    func application(_ application: NSApplication, open urls: [URL]) {
        // AppKit may take the report's path on the command line for a file to open: nothing is, while measuring.
        guard !SoakMeasure.measuresLaunch else { return }
        let links = urls.filter { $0.scheme?.lowercased() == AppLink.scheme }
        for url in links {
            if let link = AppLink(url.absoluteString) {
                controller.open(link, settingsPage: AppLink.settingsPage(url.absoluteString))
            } else {
                AppLog.info("links", "unknown link ignored")
            }
        }
        let files = urls.filter { $0.isFileURL }
        guard !files.isEmpty else { return }
        settingsWindow.show(page: .history, from: .link)
        controller.files.offer(files)
    }

    func applicationWillTerminate(_ notification: Notification) {
        // Quitting takes the main thread for a moment on purpose: that isn't a stall to log.
        StallWatch.shared.stop()
        // Quitting mid-recording keeps what was said, retryable from History; so does a file being transcribed.
        controller.stopForQuit()
        controller.files.stopForQuit()
        // History's records (the one just saved above included) and the usage ledger still waiting to be written.
        AppDataWrites.queue.flush()
        // A key that couldn't be saved, or that waited for the saved ones to be read: the last chance.
        settings.saveKeys()
        // A delete in History whose Undo hadn't expired yet is final now (WO-69).
        DeletedDictations.trash.empty()
        // The Scratchpad's last keystrokes, saved a second after typing stops, are written now.
        ScratchpadStore.shared.flush()
        // And mustn't leave the speakers muted.
        OutputMute.restoreLeftover()
        // Last: a quit that gets this far was a normal one.
        AppLog.quit()
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        // Opening the app again from Finder/Spotlight shows Home (or the guide, while it's open).
        if onboarding.isShown { onboarding.bringToFront() } else { settingsWindow.show(page: .home, from: .dock) }
        return false
    }

    // MARK: - Main menu

    /// Text fields get ⌘C/⌘V/⌘X/⌘A/⌘Z from the Edit menu's key equivalents. A menu-bar-only app has
    /// no main menu by default, so without this, paste doesn't work in the settings window.
    private func setUpMainMenu() {
        menuLanguage = AppLanguage.resolved
        let main = NSMenu()

        let appItem = NSMenuItem()
        let appMenu = NSMenu()
        appMenu.addItem(withTitle: L("设置…", "Settings…"), action: #selector(openSettingsAction), keyEquivalent: ",").target = self
        appMenu.addItem(.separator())
        appMenu.addItem(withTitle: L("关闭窗口", "Close Window"), action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        appMenu.addItem(withTitle: L("退出 OpenTypeless", "Quit OpenTypeless"), action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        appItem.submenu = appMenu
        main.addItem(appItem)

        let editItem = NSMenuItem()
        let edit = NSMenu(title: L("编辑", "Edit"))
        edit.addItem(withTitle: L("撤销", "Undo"), action: Selector(("undo:")), keyEquivalent: "z")
        let redo = edit.addItem(withTitle: L("重做", "Redo"), action: Selector(("redo:")), keyEquivalent: "z")
        redo.keyEquivalentModifierMask = [.command, .shift]
        edit.addItem(.separator())
        edit.addItem(withTitle: L("剪切", "Cut"), action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        edit.addItem(withTitle: L("复制", "Copy"), action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        edit.addItem(withTitle: L("粘贴", "Paste"), action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        edit.addItem(withTitle: L("全选", "Select All"), action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        edit.addItem(.separator())
        // ⌘F: the settings window's search field (History's own search box on History). Sent to the key window's
        // delegate, so it does nothing (and is dimmed) in the app's other windows.
        edit.addItem(withTitle: L("查找…", "Find…"), action: #selector(SettingsWindowController.focusSettingsSearch(_:)),
                     keyEquivalent: "f")
        // ⌘K: the sidebar's search of the settings, on every page (WO-217).
        edit.addItem(withTitle: L("查找设置", "Find a setting"), action: #selector(SettingsWindowController.searchSettings(_:)),
                     keyEquivalent: "k")
        editItem.submenu = edit
        main.addItem(editItem)

        // The sidebar's places in its order, ⌘1…⌘6 (WO-217), opening the window on the place if it's closed.
        let viewItem = NSMenuItem()
        let view = NSMenu(title: L("显示", "View"))
        for (index, place) in SettingsPlace.allCases.enumerated() {
            let item = view.addItem(withTitle: place.title, action: #selector(showPlaceAction(_:)), keyEquivalent: "\(index + 1)")
            item.target = self
            item.representedObject = place.rawValue
        }
        viewItem.submenu = view
        main.addItem(viewItem)

        NSApp.mainMenu = main
    }

    @objc private func showPlaceAction(_ sender: NSMenuItem) {
        guard let raw = sender.representedObject as? String, let place = SettingsPlace(rawValue: raw) else { return }
        settingsWindow.show(place: place)
    }

    /// Settings… (⌘,): the sidebar's Settings, on the tab shown there already, or its first.
    @objc private func openSettingsAction() { settingsWindow.show(place: .settings) }

    // MARK: - Status item + popover

    private func setUpStatusItem() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.button?.target = self
        statusItem.button?.action = #selector(togglePopover)
        statusItem.button?.sendAction(on: [.leftMouseUp, .rightMouseUp])
        updateStatusIcon(.idle)

        popover = StatusPopover(rootView: MenuPopoverView(
            controller: controller,
            openSettings: { [weak self] page in self?.openSettingsFromPopover(page) },
            close: { [weak self] in self?.popover.close() },
            openSettingsAt: { [weak self] anchor in
                guard let self else { return }
                self.settingsWindow.showFromPopover(anchor.page, landingOn: anchor, closing: self.popover)
            }
        ))
    }

    /// The panel's Settings, History and Fix (WO-28): the panel goes at once, without its fade, and the window opens on
    /// the next turn of the run loop, once the panel's window has given up the key status, so the app is activated and
    /// the window made key once. The same call CI's flicker burst makes (`SettingsWindowController.showFromPopover`).
    private func openSettingsFromPopover(_ page: SettingsPage?) {
        settingsWindow.showFromPopover(page, closing: popover)
    }

    /// A left click opens or closes the panel; a right click, or a left click with Control held, shows the command menu
    /// instead (closing the panel first if it's open), as menu-bar extras do.
    @objc private func togglePopover() {
        guard let button = statusItem.button else { return }
        if let event = NSApp.currentEvent,
           event.type == .rightMouseUp || (event.type == .leftMouseUp && event.modifierFlags.contains(.control)) {
            if popover.isShown { popover.close() }
            showCommandMenu(from: button)
            return
        }
        if popover.isShown {
            popover.close()
        } else {
            popover.show(from: button)
        }
    }

    /// The panel's commands as a native menu, built fresh each time so its titles follow the language and its enabling
    /// the state. Shown the documented way for a status item's action: set as the item's menu for one click, then taken
    /// off again, so the next left click still opens the panel.
    private func showCommandMenu(from button: NSStatusBarButton) {
        statusItem.menu = commandMenu()
        button.performClick(nil)
        statusItem.menu = nil
    }

    /// The panel's footer in its order and with its titles (`MenuPopoverView.footer`), and Paste last and Undo last
    /// disabled under its rules. No key equivalents: the shortcuts are global, and the panel shows them.
    private func commandMenu() -> NSMenu {
        let menu = NSMenu()
        menu.autoenablesItems = false
        func add(_ title: String, _ action: Selector, enabled: Bool = true) {
            let item = NSMenuItem(title: title, action: action, keyEquivalent: "")
            item.target = self
            item.isEnabled = enabled
            menu.addItem(item)
        }
        let idle = controller.state == .idle
        add(L("设置", "Settings"), #selector(menuOpenSettings))
        add(L("历史", "History"), #selector(menuOpenHistory))
        add(L("草稿本", "Scratchpad"), #selector(menuOpenScratchpad))
        add(ShortcutAction.pasteLastDictation.title, #selector(menuPasteLast), enabled: idle && !HistoryStore.shared.records.isEmpty)
        add(ShortcutAction.undoLastInsertion.title, #selector(menuUndoLast), enabled: idle && controller.lastInsertion != nil)
        menu.addItem(.separator())
        add(L("退出 OpenTypeless", "Quit OpenTypeless"), #selector(menuQuit))
        return menu
    }

    @objc private func menuOpenSettings() { settingsWindow.show(page: nil, from: .menu) }
    @objc private func menuOpenHistory() { settingsWindow.show(page: .history, from: .menu) }
    @objc private func menuOpenScratchpad() { ScratchpadWindowController.shared.show() }
    /// Into the app in front, which a status item's menu doesn't take focus from (see `SessionController.pasteLastDictation`).
    @objc private func menuPasteLast() { controller.pasteLastDictation(releasing: nil) }
    @objc private func menuUndoLast() { controller.undoLastInsertion(releasing: nil) }
    @objc private func menuQuit() { NSApp.terminate(nil) }

    private func updateStatusIcon(_ state: SessionController.State) {
        // The mark in all three states (`Logo.menuBarImage(state:)`): template images, so the menu bar tints them.
        statusItem.button?.image = Logo.menuBarImage(state: state)
    }
}
