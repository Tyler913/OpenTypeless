import AppKit
import SwiftUI
import TypelessCore

/// Whether the settings pages' folds are open in a snapshot (WO-104): closed in every picture, and in layout.txt, as a
/// user first sees them, but in the ones taken to show what's inside, a long page scrolled to its end (`bottom-*`) and
/// the links at the minimum size (`links-*`). The folds that follow it: General's Links (`LinksSection`, moved there
/// from Modes by WO-105). General isn't one of the `bottomPages`, so today it opens only for `links-*`.
@MainActor
final class SnapshotFolds: ObservableObject {
    static let shared = SnapshotFolds()
    @Published var open = false
}

/// `OpenTypeless --snapshot-ui <dir>` renders the settings tabs and HUD states to PNGs, for checking
/// the UI without screen-recording permission.
@MainActor
enum UISnapshots {
    /// Set first thing in `run`, before any view exists: pages show fixed samples instead of asking the system (the Apps
    /// page doesn't look up running apps or icons, which can stall on a CI machine).
    nonisolated(unsafe) static var active = false
    /// The Apps page opens with no app open (`apps-closed-<lang>.png`, WO-173), as it does for the user.
    nonisolated(unsafe) static var appsClosed = false
    /// What Apps' Add website field was given (`apps-website-error-<lang>.png`, WO-209); nil: the field is closed, as it is
    /// for the user.
    nonisolated(unsafe) static var websiteTyped: String?
    /// History's detail opens its earlier versions (`history-redone-<lang>.png`); everywhere else they're closed, as they
    /// are for the user (WO-174).
    nonisolated(unsafe) static var historyVersionsOpen = false

    /// The profiles the Apps page shows in the snapshots, instead of the saved ones. WO-135: in the seeded scenarios, which
    /// have the sample modes, Mail runs Email reply, so its summary names the mode.
    static var sampleAppProfiles: [AppProfile] {
        [
            AppProfile(id: "sample-slack", app: "com.tinyspeck.slackmacgap", name: "Slack", pressEnter: true),
            AppProfile(id: "sample-mail", app: "com.apple.mail", name: "Mail", instructions: "Use a more formal tone",
                       strength: .standard, language: "en", modeID: seededRun && !live ? sampleModes[0].id : nil),
            AppProfile(id: "sample-terminal", app: "com.apple.Terminal", name: "Terminal", strength: .off),
        ]
    }

    /// The website of `apps-website-<lang>.png` (WO-209): webmail in a more formal tone.
    private static var sampleWebsite: AppProfile {
        var website = WebSite.newProfile(host: "mail.google.com", id: "sample-website")
        website.instructions = "Use a more formal tone"
        website.language = "en"
        website.layout = .email
        return website
    }

    static func run(outputDirectory: String) throws {
        active = true
        AppSettings.shared.showSampleAppProfiles(sampleAppProfiles)
        // WO-125: the seeded scenarios (dark, en-light-used: the ones with a key) have the sample modes on every page
        // (Modes, Home's tiles, the panel's "Your modes · 3"); the first-run ones have none but in their own
        // pictures (`captureCustomModes`). Never saved.
        let restoreModes = seededRun && !live
            ? AppSettings.shared.showSnapshotModes(sampleModes, keys: sampleModeKeys) : nil
        defer { restoreModes?() }
        // `--demo`: pretend permissions are granted (pair with OPENTYPELESS_SUPPORT_DIR pointing at sample history).
        Permissions.assumeGranted = CommandLine.arguments.contains("--demo")
        // `--dark`: dark appearance whatever the system uses, so README screenshots match each other.
        if CommandLine.arguments.contains("--dark") { NSApp.appearance = NSAppearance(named: .darkAqua) }
        else if CommandLine.arguments.contains("--light") { NSApp.appearance = NSAppearance(named: .aqua) }
        if live { prepareLiveApp() }
        let dir = URL(fileURLWithPath: outputDirectory)
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        // WO-66: the off-screen pictures' texts that are cut off or broken inside a word, in trimmed.txt and
        // wordbreaks.txt (report only, as on Windows). Before any view exists, so every probed text records itself.
        if !live && !CommandLine.arguments.contains("--flicker") {
            FitProbe.recording = true
            FitProbe.directory = dir
            FitProbe.write()
        }
        let controller = SessionController()
        let original = UserDefaults.standard.string(forKey: AppLanguage.defaultsKey)
        defer { UserDefaults.standard.set(original, forKey: AppLanguage.defaultsKey) }
        if CommandLine.arguments.contains("--popover-only") {
            try checkPopover(controller: controller, dir: dir)
            return
        }

        let requested = CommandLine.arguments.firstIndex(of: "--lang").flatMap { index in
            CommandLine.arguments.indices.contains(index + 1) ? AppLanguage(rawValue: CommandLine.arguments[index + 1]) : nil
        }
        // The General page's microphones are read in the background in the app; a snapshot is drawn at once.
        SystemStatus.shared.readNow()
        // `--flicker` (WO-36): the settings window opened from the real menu-bar panel, its sidebar recorded in a burst of
        // frames (`FlickerBurst`), instead of the pictures. Report only: it never fails the run.
        if CommandLine.arguments.contains("--flicker") {
            UserDefaults.standard.set((requested ?? .en).rawValue, forKey: AppLanguage.defaultsKey)
            FlickerBurst.run(dir: dir, controller: controller)
            return
        }
        for language in requested.map { [$0] } ?? (live ? [AppLanguage.zh] : [AppLanguage.zh, .en]) {
            UserDefaults.standard.set(language.rawValue, forKey: AppLanguage.defaultsKey)
            for page in SettingsPage.allCases {
                let navigation = SettingsNavigation()
                navigation.page = page
                let url = dir.appendingPathComponent("settings-\(language.rawValue)-\(page.id).png")
                if live {
                    let window = SettingsWindowController.makeWindow(navigation: navigation, controller: controller)
                    window.center()
                    try showAndCapture(window, to: url)
                    // Every page also at the size the window opens at (`SettingsWindowSize.opening`), two columns where
                    // the page has them, from the same real window: the README's pictures. Best effort.
                    captureLive(window, to: dir.appendingPathComponent("opening-\(language.rawValue)-\(page.id).png")) {
                        window.setContentSize(SettingsWindowSize.opening)
                        window.center()
                    }
                    // WO-100: the README's models.png is taken from `opening-<lang>-models.png`, which is now AI providers.
                    if let alias = readmeAliases[page] {
                        captureLive(window, to: dir.appendingPathComponent("opening-\(language.rawValue)-\(alias).png")) {
                            window.setContentSize(SettingsWindowSize.opening)
                            window.center()
                        }
                    }
                    // Home and History also at the other sizes (round 9, WO-42), from the same real window: wide, then
                    // the minimum, as a user drags it. Best effort.
                    if liveResizedPages.contains(page) {
                        let name = "\(language.rawValue)-\(page.id).png"
                        for (size, prefix) in [(settingsWide, "wide-"), (settingsMinimum, "narrow-")] {
                            // WO-72: no taller or wider than the screen's visible frame lets it be (the CI screen is
                            // shorter than 1000 pt), and that size logged, which check_snapshots.py checks against.
                            let fitted = UISnapshots.fittedToScreen(size, window)
                            captureLive(window, to: dir.appendingPathComponent(prefix + name)) {
                                window.setContentSize(fitted)
                                window.center()
                                UISnapshots.logLiveSize(prefix + name, asked: fitted, size: size, window: window, dir: dir)
                            }
                        }
                    }
                } else {
                    // The sidebar beside the page, at the window's size, on the window's background as in the app: a
                    // dark page is white text over it, and over a transparent image the smoke test (which lays
                    // images on white) sees nothing.
                    let view = HStack(spacing: 0) {
                        SettingsSidebar(navigation: navigation, settings: AppSettings.shared).frame(width: SidebarMetrics.width)
                        Surface.sidebar.frame(width: 1)
                        SettingsDetailView(navigation: navigation, controller: controller)
                    }
                    .background(Color(nsColor: .windowBackgroundColor))
                    .environment(\.controlActiveState, .key)
                    // One view in one window goes through the sizes a user drags it through: wide, then the default,
                    // then the minimum, captured after each resize. A view that measured itself and never shrank (the
                    // activity grid before 306b88c) shows up in the default and narrow pictures.
                    let name = "\(language.rawValue)-\(page.id).png"
                    // Every page wide too (round 11: the settings pages go to two columns there).
                    let wide = true
                    // `--bottom`: the long pages at the default size scrolled to their end too, right after their
                    // first screen (check_snapshots.py checks that the two differ).
                    let end = bottom && bottomPages.contains(page) ? dir.appendingPathComponent("bottom-" + name) : nil
                    // WO-55: at the size the window really opens at (1180 × 760) too, between wide and the one-column
                    // size: the two columns the owner sees first. Its columns' heights go to layout.txt (WO-101).
                    layoutPage = page
                    // Reset before the page's window is made: its first layout may already be the one at this size,
                    // and nothing lays it out again (only side-by-side placings are kept, so a later narrower pass
                    // doesn't wipe it).
                    SheetColumnsLayout.lastPlaced = nil
                    defer { layoutPage = nil }
                    try save(NSHostingView(rootView: view), sizes: [
                        (settingsWide, wide ? dir.appendingPathComponent("wide-" + name) : nil),
                        (settingsOpening, dir.appendingPathComponent("default-" + name)),
                        (settingsDefault, url),
                        (settingsMinimum, dir.appendingPathComponent("narrow-" + name)),
                    ], scrolledToEnd: end.map { (settingsDefault, $0) })
                    // `--links`: General's links (WO-105; they were on Modes) at the minimum size, the
                    // disclosure's header (with its count) at the top and its rows under it, opened for this picture
                    // (WO-19 R3, WO-104). The grouped form lays out only what it shows, so the page isn't scrolled to
                    // them: the page's scaffold holds the Links section alone, at the page's own width beside the
                    // sidebar, which is the form that section is in.
                    if links && page == .general {
                        let section = HStack(spacing: 0) {
                            SettingsSidebar(navigation: navigation, settings: AppSettings.shared).frame(width: SidebarMetrics.width)
                            Surface.sidebar.frame(width: 1)
                            VStack(spacing: 0) {
                                PlaceHead(page: .general, settings: AppSettings.shared) { _ in }
                                PageScaffold(page: .general) { LinksSection(settings: AppSettings.shared) }
                                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                            }
                        }
                        .background(Color(nsColor: .windowBackgroundColor))
                        .environment(\.controlActiveState, .key)
                        // Open for this picture alone (WO-104).
                        SnapshotFolds.shared.open = true
                        defer { SnapshotFolds.shared.open = false }
                        try save(NSHostingView(rootView: section), size: settingsMinimum,
                                 to: dir.appendingPathComponent("links-\(language.rawValue).png"))
                    }
                }
            }
            if crowded { try captureCrowded(language: language, controller: controller, dir: dir) }
            // WO-84: Ask and sync switched on, in every scenario that lists the pages.
            if !live { try captureAskAndSync(language: language, controller: controller, dir: dir) }
            // WO-94: snippets with variables, in every scenario that lists the pages.
            if !live { try captureSnippetVariables(language: language, controller: controller, dir: dir) }
            // WO-125: the speaker's own modes on their page, in every scenario that lists the pages.
            if !live { try captureCustomModes(language: language, controller: controller, dir: dir) }
            if !live { try captureTrials(language: language, controller: controller, dir: dir) }
            if historyLong {
                try captureHistoryLong(language: language, controller: controller, dir: dir)
                try captureHistoryDeleted(language: language, controller: controller, dir: dir)
                try captureHistoryLongNarrow(controller: controller, dir: dir)
                try captureHistoryConversation(language: language, controller: controller, dir: dir)
                try captureHistoryCustom(language: language, controller: controller, dir: dir)
                try captureHistoryRedone(language: language, controller: controller, dir: dir)
                try captureAppsMode(language: language, controller: controller, dir: dir)
                try captureCustomModeContext(language: language, controller: controller, dir: dir)
                try captureNewMode(language: language, controller: controller, dir: dir)
                try captureModeExamples(language: language, controller: controller, dir: dir)
                try captureModePages(controller: controller, dir: dir)
                try captureHomeTeach(controller: controller, dir: dir)
            }
            if live {
                // From the real window (WO-26), best effort: a picture that can't be taken is left out and reported
                // missing, and the rest of the live run goes on.
                captureLiveSearch(language: language, controller: controller, dir: dir)
                captureLiveLanded(language: language, controller: controller, dir: dir)
            } else {
                try captureSearch(searchQuery(language), as: "search-\(language.rawValue).png", controller: controller, dir: dir)
                // A search no setting matches: what it says, and the way on to History.
                if language == .en { try captureSearch(settingsIndexMiss, as: "search-none-en.png", controller: controller, dir: dir) }
                try captureLanded(language: language, controller: controller, dir: dir)
                try captureModelsWarning(language: language, controller: controller, dir: dir)
            }
            for step in OnboardingStep.allCases {
                let url = dir.appendingPathComponent("onboarding-\(language.rawValue)-\(step.rawValue + 1).png")
                let view = OnboardingView(controller: controller, step: step, finish: {})
                if live {
                    let window = OnboardingWindowController.makeWindow(view)
                    window.center()
                    try showAndCapture(window, to: url)
                } else {
                    let page = view.background(Color(nsColor: .windowBackgroundColor)).environment(\.controlActiveState, .key)
                    try save(NSHostingView(rootView: page), size: OnboardingView.size, to: url)
                }
            }
            // WO-183: the try step while the permissions are missing, which stand before the box.
            if language == .en, !live {
                let view = OnboardingView(controller: controller, step: .tryIt, permissionsMissing: true, finish: {})
                    .background(Color(nsColor: .windowBackgroundColor)).environment(\.controlActiveState, .key)
                try save(NSHostingView(rootView: view), size: OnboardingView.size,
                         to: dir.appendingPathComponent("onboarding-en-3-permission.png"))
            }
            // The Scratchpad with sample notes (never saved), the newest selected.
            let store = ScratchpadStore.sample()
            let model = ScratchpadModel()
            model.selection = store.notes.notes.first?.id
            let scratchpadURL = dir.appendingPathComponent("scratchpad-\(language.rawValue).png")
            if live {
                let scratchpad = ScratchpadWindowController.makeWindow(store: store, model: model)
                scratchpad.center()
                try showAndCapture(scratchpad, to: scratchpadURL)
            } else {
                try captureScratchpad(store: store, model: model, to: scratchpadURL)
            }
            // WO-185: a dozen notes, searched, the one with the match on its third line selected.
            if language == .en, !live {
                let many = ScratchpadStore.sampleToSearch()
                let searching = ScratchpadModel()
                searching.query = ScratchpadStore.sampleQuery
                searching.selection = many.notes.notes[2].id
                try captureScratchpad(store: many, model: searching, to: dir.appendingPathComponent("scratchpad-search-en.png"))
                // And without a note.
                try captureScratchpad(store: ScratchpadStore(file: nil), model: ScratchpadModel(),
                                      to: dir.appendingPathComponent("scratchpad-empty-en.png"))
            }

            let popover = MenuPopoverView(controller: controller, openSettings: { _ in }, close: {})
                .background(Color(nsColor: .windowBackgroundColor))
            let host = NSHostingView(rootView: activeLook(popover))
            try save(host, size: host.fittingSize, to: dir.appendingPathComponent("popover-\(language.rawValue).png"))
            // The panel while recording (amber bars at rest) and processing (the crimson ring at its starting angle),
            // held still as with Reduce Motion so the pictures are the same every run.
            for state in [SessionController.State.recording, .processing] {
                let busy = MenuPopoverView(controller: controller, openSettings: { _ in }, close: {}, snapshotState: state)
                    .background(Color(nsColor: .windowBackgroundColor))
                let busyHost = NSHostingView(rootView: activeLook(busy))
                let name = state == .recording ? "recording" : "processing"
                try save(busyHost, size: busyHost.fittingSize, to: dir.appendingPathComponent("popover-\(language.rawValue)-\(name).png"))
            }
        }

        let model = HUDModel()
        model.levels.values = (0..<18).map { i in Float(abs(sin(Double(i) * 0.7))) * 0.8 + 0.1 }
        model.bar.show(0.55)
        // What the live preview shows (the speaker's words, so not translated).
        let words = "Let's move the launch review to Thursday afternoon"
        let phases: [(String, HUDModel.Phase, String, Bool)] = [
            ("hud-recording", .recording, "", false),
            ("hud-working", .working, "", false),
            ("hud-copied", .copied, "", false),
            ("hud-learned", .learned("Typeless、罗技"), "", false),
            ("hud-recovered", .recovered(2), "", false),
            ("hud-spending", .spending(SpendReminder(level: .warning, spent: 8.12, limit: 10)), "", false),
            // A long, real error, to check that it wraps instead of losing its end.
            ("hud-error", .error(L("需要麦克风权限：系统设置 → 隐私与安全性 → 麦克风",
                                   "Microphone access needed: System Settings → Privacy & Security → Microphone")), "", false),
            // WO-219: what may be wrong with a mode's answer, the missing word cut in its middle; a click opens History.
            ("hud-check", .check(ModeFault.word.note(missing: "Donaudampfschifffahrtsgesellschaft"), record: ""), "", false),
            // The live preview above the capsule at the bottom of the screen, and below it at the top (or under the cursor).
            ("hud-preview", .recording, words, false),
            ("hud-top", .recording, words, true),
        ]
        func saveHUD(_ name: String, height: CGFloat = 110) throws {
            // A busy backdrop, to judge the glass against real content.
            let hud = HUDView(model: model)
            let view = live ? AnyView(hud) : AnyView(hud.background(
                LinearGradient(colors: [.orange, .pink, .blue], startPoint: .leading, endPoint: .trailing))
                .environment(\.controlActiveState, .key))
            try save(NSHostingView(rootView: view), size: NSSize(width: 420, height: height), to: dir.appendingPathComponent("\(name).png"))
        }
        for (name, phase, preview, growsDown) in phases {
            model.phase = phase
            model.preview = preview
            model.growsDown = growsDown
            try saveHUD(name)
        }
        // WO-66 (13b SF-10): in a live run, the capsule's real Liquid Glass over a fixed busy backdrop, which the other
        // live hud-* pictures (over the bare desktop) and the off-screen ones (no glass at all) can't show.
        if live {
            model.phase = .recording
            model.preview = words
            model.growsDown = false
            captureLiveGlass(model: model, to: dir.appendingPathComponent("hud-glass.png"))
        }
        // A recording that hears nothing: "No sound from … · Change" in the live preview's place (WO-59). Taller, as the
        // panel is (`HUDController.size`): the line has the notices' padding.
        model.phase = .recording
        model.preview = ""
        model.growsDown = false
        model.showSilentDevice("MacBook Pro Microphone")
        try saveHUD("hud-nosound", height: 124)
        // WO-115: the last second of a hands-free pause: the ring closing round ↑, and "Finishing…" in the preview's place.
        // As tall as the "No sound" picture: the line has the notices' padding.
        model.stopWatchingSound()
        model.showFinishing(0.6)
        try saveHUD("hud-finishing", height: 124)
        model.showFinishing(nil)
        // A minute before the longest recording.
        model.showEndsSoon(true)
        try saveHUD("hud-ends-soon", height: 124)
        model.showEndsSoon(false)
        // WO-125: a custom mode recording, its badge the long German sample name capped (`CustomModes.badge`).
        model.phase = .recording
        model.preview = ""
        model.badge = CustomModes.badge(sampleModes[2].name)
        try saveHUD("hud-custom")
        // WO-207: another mode picked while speaking, its name whole.
        model.badge = CustomModes.badge(sampleModes[0].name)
        try saveHUD("hud-mode")
        model.badge = nil
        // WO-75: a question's answer in its card, with Insert, Copy and Open in Scratchpad (made-up text, no request).
        let ask = AskCardModel()
        ask.question = "What's the git command to undo the last commit?"
        ask.answer = "git reset --soft HEAD~1\nThis undoes the commit and keeps its changes staged. Use --hard instead to drop them too."
        ask.stage = .answered
        let card = AskCardView(model: ask).padding(Space.l)
        let cardView = live ? AnyView(card) : AnyView(card.background(
            LinearGradient(colors: [.orange, .pink, .blue], startPoint: .leading, endPoint: .trailing))
            .environment(\.controlActiveState, .key))
        let cardHost = NSHostingView(rootView: cardView)
        try save(cardHost, size: NSSize(width: AskCardView.width + 2 * Space.l, height: cardHost.fittingSize.height),
                 to: dir.appendingPathComponent("\("hud-answer").png"))
        // WO-81: a long answer isn't cut at 12 lines any more; the card scrolls through all of it. Here, scrolled to its end.
        let long = AskCardModel()
        long.question = "Write a short checklist for leaving the office"
        long.answer = AskCardView.sampleLongAnswer
        long.stage = .answered
        long.showsEnd = true
        let longCard = AskCardView(model: long).padding(Space.l)
        let longView = live ? AnyView(longCard) : AnyView(longCard.background(
            LinearGradient(colors: [.orange, .pink, .blue], startPoint: .leading, endPoint: .trailing))
            .environment(\.controlActiveState, .key))
        let longHost = NSHostingView(rootView: longView)
        try save(longHost, size: NSSize(width: AskCardView.width + 2 * Space.l, height: longHost.fittingSize.height),
                 to: dir.appendingPathComponent("\("hud-answer-long").png"))
        // WO-88: a follow-up, asked while the first answer showed: the conversation's first question above it.
        let followUp = AskCardModel()
        followUp.followUpTo = ask.question
        followUp.question = "And what if I already pushed it?"
        followUp.answer = AskCardView.sampleFollowUpAnswer
        followUp.stage = .answered
        let followUpCard = AskCardView(model: followUp).padding(Space.l)
        let followUpView = live ? AnyView(followUpCard) : AnyView(followUpCard.background(
            LinearGradient(colors: [.orange, .pink, .blue], startPoint: .leading, endPoint: .trailing))
            .environment(\.controlActiveState, .key))
        let followUpHost = NSHostingView(rootView: followUpView)
        try save(followUpHost, size: NSSize(width: AskCardView.width + 2 * Space.l, height: followUpHost.fittingSize.height),
                 to: dir.appendingPathComponent("\("hud-answer-followup").png"))
        // WO-96: a follow-up being recorded over the answer: the card stays, the answer dimmed and its buttons off, with
        // "Listening…" where the follow-up's question will go.
        let listening = AskCardModel()
        listening.question = ask.question
        listening.answer = ask.answer
        listening.followUpTo = ask.question
        listening.followUpNumber = 2
        listening.listening = ""
        listening.stage = .answered
        let listeningCard = AskCardView(model: listening).padding(Space.l)
        let listeningView = live ? AnyView(listeningCard) : AnyView(listeningCard.background(
            LinearGradient(colors: [.orange, .pink, .blue], startPoint: .leading, endPoint: .trailing))
            .environment(\.controlActiveState, .key))
        let listeningHost = NSHostingView(rootView: listeningView)
        try save(listeningHost, size: NSSize(width: AskCardView.width + 2 * Space.l, height: listeningHost.fittingSize.height),
                 to: dir.appendingPathComponent("\("hud-answer-followup-listening").png"))
        if live {
            captureLiveAnswer(question: ask.question, answer: ask.answer, to: dir.appendingPathComponent("hud-answer-live.png"))
            try checkPopover(controller: controller, dir: dir)
        }
        print("✓ snapshots in \(dir.path)")
    }

    /// Opens the real popover from a real status item and checks it sits under the icon, on screen.
    private static func checkPopover(controller: SessionController, dir: URL) throws {
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        item.button?.image = Logo.menuBarImage(recording: false)
        let popover = StatusPopover(rootView: MenuPopoverView(controller: controller, openSettings: { _ in }, close: {}))
        RunLoop.main.run(until: Date().addingTimeInterval(0.5))
        guard let button = item.button, let buttonWindow = button.window else {
            throw failure("No status button for the live popover")
        }
        popover.show(from: button)
        defer {
            popover.close()
            NSStatusBar.system.removeStatusItem(item)
        }
        // The popover takes the menu bar's appearance, not the app's.
        if let forced = NSApp.appearance { popover.window?.appearance = forced }
        RunLoop.main.run(until: Date().addingTimeInterval(1.0))
        // A live run promises popover-live.png: no window to capture is a failure here, not a picture found missing later.
        guard let window = popover.window else { throw failure("The live popover has no window") }
        let icon = buttonWindow.convertToScreen(button.convert(button.bounds, to: nil))
        let frame = window.frame
        if let screen = buttonWindow.screen {
            print(String(format: "icon midX %.0f, bottom %.0f | popover x %.0f–%.0f, y %.0f–%.0f | screen top %.0f, menu bar bottom %.0f",
                         icon.midX, icon.minY, frame.minX, frame.maxX, frame.minY, frame.maxY,
                         screen.frame.maxY, screen.visibleFrame.maxY))
            print("popover under icon:", frame.minX <= icon.midX && icon.midX <= frame.maxX,
                  "| below menu bar:", frame.maxY <= icon.minY + 1,
                  "| fully on screen:", screen.frame.contains(frame))
        }
        try capture(window, to: dir.appendingPathComponent("popover-live.png"))
    }

    /// The sidebar beside the page, as the settings pictures draw it off screen.
    private static func settingsView(_ navigation: SettingsNavigation, controller: SessionController) -> some View {
        HStack(spacing: 0) {
            SettingsSidebar(navigation: navigation, settings: AppSettings.shared).frame(width: SidebarMetrics.width)
            Surface.sidebar.frame(width: 1)
            SettingsDetailView(navigation: navigation, controller: controller)
        }
        .background(Color(nsColor: .windowBackgroundColor))
        .environment(\.controlActiveState, .key)
    }

    /// What the search pictures type: the start of the Microphone section's title (3 characters, 2 in Chinese, Japanese
    /// and Korean).
    private static func searchQuery(_ language: AppLanguage) -> String {
        String(L("麦克风", "Microphone").prefix([.zh, .ja, .ko].contains(language) ? 2 : 3))
    }

    /// A word of someone's dictations that no setting is found by; the same on Windows.
    private static let settingsIndexMiss = "invoice"

    /// The landing the `landed-*` pictures show: Microphone › Input device, in the middle of Recording & text (WO-100;
    /// General's Preferences › Language before, now at the top of a short page).
    private static var landedAnchor: SettingsAnchor {
        SettingsAnchor(page: .recording, section: L("麦克风", "Microphone"), row: L("输入设备", "Input device"))
    }

    /// `search-<lang>.png` (WO-22) and `search-none-en.png`: Recording & text behind, the sidebar's search field holding
    /// `query`, its results in place of the pages.
    private static func captureSearch(_ query: String, as name: String, controller: SessionController, dir: URL) throws {
        let navigation = SettingsNavigation()
        navigation.page = .recording
        navigation.search.query = query
        try save(NSHostingView(rootView: settingsView(navigation, controller: controller)), size: settingsDefault,
                 to: dir.appendingPathComponent(name))
    }

    /// The provider clean-up is moved to for `warning-<lang>-settings-ai.png`: one the snapshots never have a key for (the
    /// seeded scenarios give OpenRouter one), so its step shows the pipeline's warning. Groq, or SiliconFlow when clean-up
    /// is already on Groq.
    static let warningProvider = ProviderID.groq

    /// `warning-<lang>-settings-ai.png` (round 9, WO-42; Models' steps are on AI providers since WO-100): at the default size with clean-up on a provider that has no
    /// key (`warningProvider`), so the pipeline's warning shows beside a step that is set up (in the seeded scenarios;
    /// in the first-run ones both steps have none). The clean-up provider and model are put back afterwards: they are
    /// the app's saved settings.
    private static func captureModelsWarning(language: AppLanguage, controller: SessionController, dir: URL) throws {
        let settings = AppSettings.shared
        let provider = settings.polishProvider
        let model = settings.polishModel
        defer {
            settings.polishProvider = provider
            settings.polishModel = model
        }
        settings.selectPolishProvider(provider == warningProvider ? .siliconflow : warningProvider)
        let navigation = SettingsNavigation()
        navigation.page = .ai
        try save(NSHostingView(rootView: settingsView(navigation, controller: controller)), size: settingsDefault,
                 to: dir.appendingPathComponent("warning-\(language.rawValue)-settings-ai.png"))
    }

    /// `--live`: `search-<lang>.png` from the real Settings window on Recording & text (WO-26). The sidebar's search field takes
    /// the focus and the query is typed into it through the window's field editor, as a keyboard types it, so the
    /// picture shows the key window's focused field as someone typing sees it (the off-screen picture's field is never
    /// in a key window).
    private static func captureLiveSearch(language: AppLanguage, controller: SessionController, dir: URL) {
        let navigation = SettingsNavigation()
        navigation.page = .recording
        let window = SettingsWindowController.makeWindow(navigation: navigation, controller: controller)
        window.center()
        let name = "search-\(language.rawValue).png"
        captureLive(window, to: dir.appendingPathComponent(name)) {
            guard let field = descendant(SidebarSearchInput.Field.self, of: window.contentView) else {
                print("\(name): no search field in the Settings window")
                return
            }
            _ = window.makeFirstResponder(field)
            pumpEvents(for: 0.3)
            guard let editor = window.firstResponder as? NSTextView else {
                print("\(name): the search field didn't take the focus")
                return
            }
            editor.insertText(searchQuery(language), replacementRange: NSRange(location: NSNotFound, length: 0))
        }
    }

    /// `landed-<lang>.png` (WO-22): Recording & text landed on Microphone › Input device, in the middle of the page, its
    /// highlight held: far enough down that the page has to scroll to it, with enough below it that centring it isn't
    /// clamped at the page's end (check_snapshots.py checks the picture is neither the page's first screen nor its end). Should the
    /// page's own scrolling not have reached the row (a grouped form's rows are laid out as they come into view), the
    /// page is stepped down half a screen at a time until the row is there and its probe has centred it.
    private static func captureLanded(language: AppLanguage, controller: SessionController, dir: URL) throws {
        let navigation = SettingsNavigation()
        navigation.page = .recording
        navigation.land(on: landedAnchor)
        try captureLanded(navigation, controller: controller, size: settingsDefault,
                          to: dir.appendingPathComponent("landed-\(language.rawValue).png"))
    }

    /// Settings landed on `anchor` as a search lands, at `size`, off screen: the page scrolled to the row, its highlight
    /// held. `landed-<lang>.png`, and the custom modes' pictures (WO-125).
    private static func captureLanded(on anchor: SettingsAnchor, controller: SessionController, size: NSSize, to url: URL) throws {
        let navigation = SettingsNavigation()
        navigation.page = anchor.page
        navigation.land(on: anchor)
        try captureLanded(navigation, controller: controller, size: size, to: url)
    }

    /// Settings with `navigation`, just landed, at `size`, off screen, once the page has scrolled to the row.
    private static func captureLanded(_ navigation: SettingsNavigation, controller: SessionController, size: NSSize, to url: URL) throws {
        let serial = navigation.landing?.serial ?? 0
        LandingProbe.centred = 0
        FitProbe.reset()
        let view = NSHostingView(rootView: settingsView(navigation, controller: controller))
        let window = NSWindow(contentRect: NSRect(origin: NSPoint(x: -10000, y: -10000), size: size),
                              styleMask: [.borderless], backing: .buffered, defer: false)
        window.isOpaque = false
        window.backgroundColor = .clear
        window.contentView = view
        window.orderFrontRegardless()
        defer { retire(window) }
        view.frame = NSRect(origin: .zero, size: size)
        // The page scrolls 0.15 s after it appears, the row's probe 0.3 s after the row does.
        settle(view)
        settle(view)
        reachLanding(serial, in: pageScrollView(in: view), name: url.lastPathComponent) { settle(view) }
        try writeBitmap(of: view, to: url)
    }

    /// `--live`: `landed-<lang>.png` from the real Settings window (WO-26), landed on the same row as the off-screen
    /// picture, in the middle of Recording & text with its highlight held, the page's title over the scrolled form.
    private static func captureLiveLanded(language: AppLanguage, controller: SessionController, dir: URL) {
        let navigation = SettingsNavigation()
        navigation.page = .recording
        navigation.land(on: landedAnchor)
        let serial = navigation.landing?.serial ?? 0
        LandingProbe.centred = 0
        let window = SettingsWindowController.makeWindow(navigation: navigation, controller: controller)
        window.center()
        let name = "landed-\(language.rawValue).png"
        captureLive(window, to: dir.appendingPathComponent(name)) {
            // The page scrolls 0.15 s after it appears, the row's probe 0.3 s after the row does.
            pumpEvents(for: 1.0)
            // The page's own scroll view, in the split view's page pane (whose content may reach under the sidebar).
            let page = (window.contentViewController as? NSSplitViewController)?.splitViewItems.last?.viewController.view
            reachLanding(serial, in: page.flatMap { pageScrollView(in: $0, from: -CGFloat.greatestFiniteMagnitude) },
                         name: name) { pumpEvents(for: 0.4) }
        }
    }

    /// When neither the page's own scrolling nor the row's probe has centred the landing `serial` (a grouped form's
    /// rows are laid out as they come into view), steps `scrollView` down half a screen at a time until the row is
    /// there and its probe has centred it. `settle` lets the page lay out and the probe have its turn.
    private static func reachLanding(_ serial: Int, in scrollView: NSScrollView?, name: String, settle: () -> Void) {
        guard LandingProbe.centred != serial, let scrollView else { return }
        print("\(name): the row wasn't scrolled to; stepping down the page to it")
        var steps = 0
        while LandingProbe.centred != serial, steps < 40, scroll(scrollView, down: scrollView.contentView.bounds.height / 2) {
            steps += 1
            settle()
        }
        settle()
        if LandingProbe.centred != serial {
            print("\(name): the row's probe never centred it")
        }
    }

    /// `--bottom` (run_snapshots.py passes it in the English and German scenarios): `bottomPages` are also captured at
    /// the default size scrolled to their end, as `bottom-<lang>-<page>.png`. Not in a `--live` run.
    static var bottom: Bool { CommandLine.arguments.contains("--bottom") && !live }

    /// `--links` (run_snapshots.py passes it in the German and French scenarios): General's links (WO-105) are also
    /// captured at the minimum size, as `links-<lang>.png`. Not in a `--live` run.
    static var links: Bool { CommandLine.arguments.contains("--links") && !live }

    /// The pages long enough to have something below the fold (check_snapshots.py's BOTTOM_PAGES).
    static let bottomPages: [SettingsPage] = [.recording, .apps, .ai]

    /// The README's live pictures that WO-100 renamed: AI providers (`settings-ai`) is also captured as `opening-<lang>-models.png`
    /// (check_snapshots.py's README_ALIASES), the name scripts/readme_images.py takes models.png from.
    static let readmeAliases: [SettingsPage: String] = [.ai: "models"]

    /// The page `save(_:sizes:scrolledToEnd:)` is capturing, for layout.txt (WO-101); nil otherwise.
    nonisolated(unsafe) private static var layoutPage: SettingsPage?
    /// layout.txt's lines (WO-101), "<picture>\t<twoColumn|single>\t<left>\t<right>": each settings page at the size the
    /// window opens at, with its two columns' heights as `SheetColumnsLayout` last placed them (0 and 0 in one column).
    nonisolated(unsafe) private static var layoutLines: [String] = []

    /// Adds `picture`'s line to layout.txt (written again each time, as trimmed.txt is). Home and History aren't listed.
    private static func recordLayout(_ page: SettingsPage, picture: String, dir: URL) {
        let kind: String
        switch page.layout {
        case .own: return
        case .twoColumn: kind = "twoColumn"
        case .single: kind = "single"
        }
        let heights = SheetColumnsLayout.lastPlaced
        let left = Int((heights?.left ?? 0).rounded()), right = Int((heights?.right ?? 0).rounded())
        layoutLines.append("\(picture)\t\(kind)\t\(left)\t\(right)")
        try? (layoutLines.joined(separator: "\n") + "\n")
            .write(to: dir.appendingPathComponent("layout.txt"), atomically: true, encoding: .utf8)
    }

    /// `--crowded` (WO-51; run_snapshots.py passes it in the English scenarios): `crowdedPages` are also captured wide
    /// with far more in their lists than anyone starts with, as `crowded-<lang>-<page>.png`, so a judge sees that every
    /// list stays bounded. Not in a `--live` run.
    static var crowded: Bool { CommandLine.arguments.contains("--crowded") && !live }

    /// The pages with lists that grow with the user's data (check_snapshots.py's CROWDED_PAGES).
    static let crowdedPages: [SettingsPage] = [.words, .apps, .ai]

    /// The providers the crowded Providers picture lists as the user's (with OpenRouter, eleven: past the list's
    /// search threshold, and open rows among them), as if each had been added; nothing is saved. Empty otherwise.
    nonisolated(unsafe) static var crowdedProviders: Set<ProviderID> = []

    /// The provider a snapshot's Providers page shows as just removed, "Removed “OpenAI” · Undo" in its row's place
    /// (`providers-removed-<lang>.png`, WO-78). Nothing is removed: no pending removal, no key touched. Nil otherwise.
    nonisolated(unsafe) static var removedProvider: ProviderID?

    /// The snippet a snapshot's Words page shows open in its editor, with its Variables listed
    /// (`words-snippets-<lang>.png`, WO-94). Nil otherwise.
    nonisolated(unsafe) static var snippetEditing: Snippet?

    /// Made-up snippets whose texts hold variables (WO-94), the first open in its editor. As Windows' `SampleSnippets`.
    static let sampleSnippets = [
        Snippet(id: "sample-snippet-today", trigger: "today line", expansion: "Today is {date}. {cursor}"),
        Snippet(id: "sample-snippet-meeting", trigger: "meeting note", expansion: "Meeting with {clipboard} on {weekday} at {time}"),
        Snippet(id: "sample-snippet-heading", trigger: "daily heading", expansion: "## {date:yyyy-MM-dd}\n- "),
        Snippet(id: "sample-snippet-email", trigger: "my email", expansion: "tyler@example.com"),
    ]

    /// `words-snippets-<lang>.png` (WO-94): Words wide with the sample snippets, their variables as tokens,
    /// the first open in its editor with the variables listed, scrolled to the page's end, where Snippets is. Nothing is
    /// saved. As Windows.
    private static func captureSnippetVariables(language: AppLanguage, controller: SessionController, dir: URL) throws {
        let restore = AppSettings.shared.showSampleSnippets(sampleSnippets)
        snippetEditing = sampleSnippets[0]
        defer {
            snippetEditing = nil
            restore()
        }
        let navigation = SettingsNavigation()
        navigation.page = .words
        // Laid out at the top first (no picture of that), then scrolled to the end for the one that is kept.
        try save(NSHostingView(rootView: settingsView(navigation, controller: controller)), sizes: [(settingsWide, nil)],
                 scrolledToEnd: (settingsWide, dir.appendingPathComponent("words-snippets-\(language.rawValue).png")))
    }

    /// The Undo foot a snapshot's Words page shows (WO-68's `crowded-<lang>-words-undo.png`): the list whose
    /// foot it's in, and the name of what was removed from it. Nil otherwise.
    nonisolated(unsafe) static var undoSample: (list: String, name: String)?

    /// The word a snapshot's Words page draws with its star's outline, as with the keyboard on it (WO-200's
    /// `crowded-<lang>-words*.png`), by its row's ID. Nil otherwise.
    nonisolated(unsafe) static var focusedStar: String?

    /// `crowded-<lang>-<page>.png` (WO-51): the pages whose lists grow with the user's data, wide (two columns), with
    /// 60 vocabulary terms, 15 learned ones (one not in the vocabulary), 14 snippets, 24 apps and eleven providers. Everything is put back after.
    /// Then `crowded-<lang>-words-undo.png` (WO-68): Words after "Neovim" was removed, with its Undo foot.
    private static func captureCrowded(language: AppLanguage, controller: SessionController, dir: URL) throws {
        let settings = AppSettings.shared
        let terms = ["Typeless", "OpenRouter", "SwiftUI", "GitHub", "Claude", "Kubernetes", "PostgreSQL", "Figma", "Notion",
                     "Linear", "Vercel", "Supabase", "Tailwind", "TypeScript", "WebAssembly", "Grafana", "Prometheus",
                     "Terraform", "Datadog", "Sentry", "Cloudflare", "Redis", "Kafka", "GraphQL", "Svelte", "Next.js",
                     "Xcode", "WinUI", "Rust", "Zig", "Elixir", "Phoenix", "Deno", "Bun", "pnpm", "Vite", "esbuild",
                     "Playwright", "Cypress", "Storybook", "Jira", "Confluence", "Miro", "Loom", "Zoom", "Slack",
                     "WeChat", "Feishu", "DingTalk", "Obsidian", "Raycast", "Alfred", "Homebrew", "Neovim", "JetBrains",
                     "Mira Lindqvist", "欧阳小晴", "小红书", "TypeList → Typeless", "克劳德 → Claude"]
        let now = Date()
        // Every third word was learned, the newest last as they're stored; one more isn't in the vocabulary, so its row
        // has Add back (WO-179).
        var learned = (0..<14).map { index in
            LearnedTerm(term: terms[16 + index * 3], heardAs: ["\(terms[16 + index * 3].lowercased()) one"],
                        date: now.addingTimeInterval(-Double(13 - index) * 86_400))
        }
        learned.insert(LearnedTerm(term: "Excalidraw", heardAs: ["excalibur draw"], date: now.addingTimeInterval(-86_400)), at: 13)
        // The first with a variable (WO-94), shown as a token.
        let snippets = (1...14).map { index in
            Snippet(id: "crowded-snippet-\(index)", trigger: "snippet \(index)",
                    expansion: index == 1 ? "Today is {date}, on one line or several."
                        : "The text snippet \(index) puts in, on one line or several.")
        }
        let apps = ["Slack", "Mail", "Terminal", "Messages", "WeChat", "Notion", "Linear", "Figma", "Xcode", "Safari",
                    "Chrome", "Arc", "Telegram", "Discord", "Zoom", "Teams", "Outlook", "Obsidian", "Cursor", "VS Code",
                    "Pages", "Keynote", "Notes", "Reminders"]
        let profiles = apps.enumerated().map { index, name in
            AppProfile(id: "crowded-app-\(index)", app: "com.example.\(name.lowercased().replacingOccurrences(of: " ", with: ""))",
                       name: name, pressEnter: index % 3 == 0)
        }
        // Two words to always get right (WO-196), the second a name: first in the list, with their stars.
        let restore = settings.showCrowdedSamples(vocabulary: terms, starred: ["kubernetes", "mira lindqvist"], learned: learned, snippets: snippets, profiles: profiles)
        crowdedProviders = [.openai, .groq, .deepseek, .gemini, .anthropic, .mistral, .xai, .dashscope, .zhipu, .moonshot]
        // The outline of a star that has the keyboard (WO-200).
        focusedStar = "jetbrains"
        defer {
            restore()
            focusedStar = nil
            crowdedProviders = []
            settings.showSampleAppProfiles(sampleAppProfiles)
        }
        for page in crowdedPages {
            let navigation = SettingsNavigation()
            navigation.page = page
            try save(NSHostingView(rootView: settingsView(navigation, controller: controller)), size: settingsWide,
                     to: dir.appendingPathComponent("crowded-\(language.rawValue)-\(page.id).png"))
            if page == .ai { try captureProviderRemoved(language: language, controller: controller, dir: dir) }
        }
        settings.vocabulary = terms.filter { $0 != "Neovim" }.joined(separator: ", ")
        undoSample = (list: "vocabulary", name: "Neovim")
        defer { undoSample = nil }
        let navigation = SettingsNavigation()
        navigation.page = .words
        try save(NSHostingView(rootView: settingsView(navigation, controller: controller)), size: settingsWide,
                 to: dir.appendingPathComponent("crowded-\(language.rawValue)-words-undo.png"))
    }

    /// `providers-removed-<lang>.png` (WO-78, after `crowded-<lang>-providers.png`): the crowded Providers page with
    /// OpenAI shown as just removed, the app's one Undo look in its row's place. Only the snapshot's flag says so: no
    /// removal is pending and no key is read or deleted. As Windows.
    private static func captureProviderRemoved(language: AppLanguage, controller: SessionController, dir: URL) throws {
        removedProvider = .openai
        defer { removedProvider = nil }
        let navigation = SettingsNavigation()
        navigation.page = .ai
        try save(NSHostingView(rootView: settingsView(navigation, controller: controller)), size: settingsWide,
                 to: dir.appendingPathComponent("providers-removed-\(language.rawValue).png"))
    }

    /// `--history-long` (WO-64; run_snapshots.py passes it in en-light-used, whose data has a dictation of about 3,000
    /// characters that clean-up rewrote): History is also captured wide on that dictation, as `history-long-<lang>.png`,
    /// with its detail scrolled to the end, where the comparison is, as `history-long-end-<lang>.png`, and after Next
    /// (WO-85) as `history-long-next-<lang>.png`. Not in a `--live` run.
    static var historyLong: Bool { CommandLine.arguments.contains("--history-long") && !live }

    /// The dictation History shows in a snapshot in place of the newest (`--history-long`); nil otherwise.
    nonisolated(unsafe) static var historySelection: String?

    /// `history-long-<lang>.png` and `history-long-end-<lang>.png` (WO-64): History wide on the longest dictation that
    /// clean-up changed, its first screen, then its detail (the largest scroll view with more to show) at its end. What was
    /// said is open (as every snapshot opens it) and compared at once.
    private static func captureHistoryLong(language: AppLanguage, controller: SessionController, dir: URL) throws {
        guard let long = longDictation() else {
            // check_snapshots.py reports the pictures missing.
            print("history-long: no dictation of 2,000 characters or more that clean-up changed")
            return
        }
        historySelection = long.id
        defer { historySelection = nil }
        let navigation = SettingsNavigation()
        navigation.page = .history
        try save(NSHostingView(rootView: settingsView(navigation, controller: controller)),
                 sizes: [(settingsWide, dir.appendingPathComponent("history-long-\(language.rawValue).png"))],
                 scrolledToEnd: (settingsWide, dir.appendingPathComponent("history-long-end-\(language.rawValue).png")))
        // WO-85: "You said" after Next, scrolled to the change it lights. Laid out once to let the
        // comparison appear and go to the change (0.15 s after), then captured.
        historyNext = true
        defer { historyNext = false }
        let next = SettingsNavigation()
        next.page = .history
        try save(NSHostingView(rootView: settingsView(next, controller: controller)),
                 sizes: [(settingsWide, nil), (settingsWide, dir.appendingPathComponent("history-long-next-\(language.rawValue).png"))])
    }

    /// A long comparison goes to its second change as if Next had been pressed twice, and holds the light
    /// (`history-long-next-<lang>.png`, WO-85).
    nonisolated(unsafe) static var historyNext = false

    /// A long comparison scrolls what was said, from its line on, to the top of the detail (`narrow-de-history-long.png`, WO-93).
    nonisolated(unsafe) static var historySummary = false

    /// The longest dictation of 2,000 characters or more that clean-up changed (`--history-long`'s), if there is one.
    private static func longDictation() -> DictationRecord? {
        HistoryStore.shared.records
            .filter { record in
                guard let cleaned = record.polishedText else { return false }
                return record.rawText.count >= 2000 && cleaned != record.rawText
            }
            .max { $0.rawText.count < $1.rawText.count }
    }

    /// `narrow-de-history-long.png` (WO-93, with `--history-long`, en-light-used): History at the window's minimum on the
    /// long dictation, in German, "You said" scrolled to the top: its line holds "‹ 1 of 5 ›", and the longest summary wraps
    /// under it. Laid out once to let the comparison appear and scroll, then
    /// captured. The language is put back after. As Windows.
    private static func captureHistoryLongNarrow(controller: SessionController, dir: URL) throws {
        guard let long = longDictation() else {
            // check_snapshots.py reports the picture missing.
            print("narrow-de-history-long: no dictation of 2,000 characters or more that clean-up changed")
            return
        }
        let language = UserDefaults.standard.string(forKey: AppLanguage.defaultsKey)
        UserDefaults.standard.set(AppLanguage.de.rawValue, forKey: AppLanguage.defaultsKey)
        historySelection = long.id
        historySummary = true
        defer {
            UserDefaults.standard.set(language, forKey: AppLanguage.defaultsKey)
            historySummary = false
            historySelection = nil
        }
        let navigation = SettingsNavigation()
        navigation.page = .history
        try save(NSHostingView(rootView: settingsView(navigation, controller: controller)),
                 sizes: [(settingsMinimum, nil), (settingsMinimum, dir.appendingPathComponent("narrow-de-history-long.png"))])
    }

    /// The filter chip History opens with in a snapshot (`history-filter-questions-<lang>.png`, WO-99); nil for All.
    nonisolated(unsafe) static var historyKindFilter: HistoryKind?

    /// A made-up conversation of three questions (WO-99), oldest first, as History saves one: the follow-ups point to the
    /// first by `askThread`. Never asked, never saved. The same on Windows.
    static func sampleConversation(now: Date = Date()) -> [DictationRecord] {
        let turns: [(question: String, answer: String, seconds: Double)] = [
            ("What's the git command to see the last five commits on one line each?",
             "git log --oneline -5\nEach line is a commit's short hash and its message.", 3.1),
            ("How do I see what changed in the second one?",
             "git show HEAD~1\nThis prints that commit's message and its changes.", 2.4),
            ("And only the names of the files?",
             "git show --name-only HEAD~1\nThis lists the files the commit changed, without the changes.", 1.8),
        ]
        var records: [DictationRecord] = []
        for (index, turn) in turns.enumerated() {
            var record = DictationRecord(id: "snapshot-ask-\(index + 1)", date: now.addingTimeInterval(Double(index - 3) * 60))
            record.status = .done
            record.duration = turn.seconds
            record.mode = AskCommand.recordMode
            record.rawText = turn.question
            record.answer = turn.answer
            record.askThread = index == 0 ? nil : "snapshot-ask-1"
            records.append(record)
        }
        return records
    }

    /// WO-99 (with `--history-long`, en-light-used): `history-conversation-<lang>.png`, History wide on the second turn of
    /// a made-up three-turn conversation, its "Conversation" under the answer; then `history-filter-questions-<lang>.png`,
    /// History with the Questions chip on, on the newest question. Nothing is asked or saved. As Windows.
    private static func captureHistoryConversation(language: AppLanguage, controller: SessionController, dir: URL) throws {
        let turns = sampleConversation()
        // Oldest first, each put first in History, so the newest ends on top.
        let removals = turns.map { HistoryStore.shared.showSnapshotSample($0) }
        historySelection = turns[1].id
        defer {
            historySelection = nil
            historyKindFilter = nil
            for remove in removals.reversed() { remove() }
        }
        let conversation = SettingsNavigation()
        conversation.page = .history
        try save(NSHostingView(rootView: settingsView(conversation, controller: controller)), size: settingsWide,
                 to: dir.appendingPathComponent("history-conversation-\(language.rawValue).png"))
        historySelection = nil
        historyKindFilter = .question
        let filtered = SettingsNavigation()
        filtered.page = .history
        try save(NSHostingView(rootView: settingsView(filtered, controller: controller)), size: settingsWide,
                 to: dir.appendingPathComponent("history-filter-questions-\(language.rawValue).png"))
    }

    /// History shows "Deleted dictation · Undo" over its detail as if one had just been deleted (`history-deleted-<lang>`,
    /// WO-69); nothing is deleted.
    nonisolated(unsafe) static var historyDeleted = false

    /// `history-deleted-<lang>.png` (WO-69, with `--history-long`, en-light-used): History wide with the Undo note a
    /// delete shows at the detail's foot. As Windows.
    private static func captureHistoryDeleted(language: AppLanguage, controller: SessionController, dir: URL) throws {
        historyDeleted = true
        defer { historyDeleted = false }
        let navigation = SettingsNavigation()
        navigation.page = .history
        try save(NSHostingView(rootView: settingsView(navigation, controller: controller)), size: settingsWide,
                 to: dir.appendingPathComponent("history-deleted-\(language.rawValue).png"))
    }

    /// The sample modes (WO-125): what a speaker might make, in their own languages (data, so not translated). The third
    /// has the longest name a mode can have, 24 characters, so the HUD's badge is capped and rows cut it if anything does.
    static let sampleModes: [CustomMode] = [
        CustomMode(id: "snapshot-mode-email", name: "Email reply", instruction: """
            Turn what I said into a reply email: a greeting, short paragraphs and a sign-off.
            Keep my points in their order, in a friendly, professional tone. Don't add facts I didn't say, and keep every name, date and number exactly as I said them.
            If I mention an attachment, say it's attached. If I ask a question, put it in its own paragraph near the end.
            Sign off with “Best,” and my first name.
            """, starter: "email"),
        CustomMode(id: "snapshot-mode-notes", name: "Notes de réunion",
                   instruction: "Transforme ce que j’ai dit en notes de réunion : résumé, décisions, puis actions (qui, quoi, quand).", starter: "meeting"),
        CustomMode(id: "snapshot-mode-formal", name: "Förmliche E-Mail-Antwort",
                   instruction: "Schreib das Gesagte als förmliche E-Mail-Antwort: Anrede, kurze Absätze, Grußformel. Behalte jeden Punkt.", starter: "formal"),
    ]

    /// The sample modes' keys: ⌃⌥1, ⌃⌥2 and ⌃⌥3.
    static let sampleModeKeys: [Hotkey?] = [(Int64(18), "1"), (Int64(19), "2"), (Int64(20), "3")].map { key in
        Optional(Hotkey(keyCode: key.0, modifiers: CGEventFlags([.maskControl, .maskAlternate]).rawValue,
                        isModifierOnly: false, keyLabel: key.1))
    }

    /// Six modes, the most there can be (`modes-custom-modes-full-en.png`): the samples and three more, without keys.
    static let fullModes: [CustomMode] = sampleModes + [
        CustomMode(id: "snapshot-mode-bullets", name: "Bullet notes",
                   instruction: "Turn what I said into short bullet points, one a line, each starting with “- ”."),
        CustomMode(id: "snapshot-mode-commit", name: "Commit message",
                   instruction: "Turn what I said into a Git commit message: a summary line, a blank line, then the body."),
        CustomMode(id: "snapshot-mode-prompt", name: "Prompt for an AI",
                   instruction: "Turn what I said into a clear prompt for an AI assistant. Don't answer it.", isOn: false),
    ]

    /// A run with sample data and a key (run_snapshots.py's seeded scenarios: dark, and en-light-used).
    static var seededRun: Bool { !(ProcessInfo.processInfo.environment["OPENROUTER_API_KEY"] ?? "").isEmpty }

    /// WO-125, WO-216: the speaker's own modes in Modes, with the sample modes where the scenario has none of its own. As Windows.
    /// - `modes-own-<lang>.png` at the size the window opens at: the list, "Your modes · 3 / 6", beside the first one's pane.
    /// - At the minimum, where the two show one at a time, `narrow-<lang>-modes-list.png` and `narrow-<lang>-modes-own.png`, Email
    ///   reply's pane, the stage's sides stacked.
    /// - English: `modes-mode-model-picker-en.png` (WO-171), its model's picker on a made-up list of 60; and
    ///   `modes-custom-modes-full-en.png`, six modes and "6 / 6".
    private static func captureCustomModes(language: AppLanguage, controller: SessionController, dir: URL) throws {
        let settings = AppSettings.shared
        let restore = settings.customModes.isEmpty ? settings.showSnapshotModes(sampleModes, keys: sampleModeKeys) : nil
        defer { restore?() }
        let yours = SettingsAnchor(page: .modes, section: HomeMode.sectionTitle, row: L("你的模式", "Your modes"))
        try captureLanded(on: yours, controller: controller, size: settingsOpening,
                          to: dir.appendingPathComponent("modes-own-\(language.rawValue).png"))
        try captureModes(on: SettingsAnchor(page: .modes, section: HomeMode.sectionTitle), controller: controller, size: settingsMinimum,
                         to: dir.appendingPathComponent("narrow-\(language.rawValue)-modes-list.png"))
        let email = sampleModes[0]
        let restoreEmail = settings.customMode(id: email.id) == nil ? settings.showSnapshotModes(sampleModes, keys: sampleModeKeys) : nil
        do {
            defer { restoreEmail?() }
            try captureOwnMode(email, controller: controller, size: settingsMinimum,
                               to: dir.appendingPathComponent("narrow-\(language.rawValue)-modes-own.png"))
            if language == .en {
                ModelLists.sample = sampleModels
                ModeEditorMetrics.showsPickerInSnapshots = true
                defer {
                    ModelLists.sample = nil
                    ModeEditorMetrics.showsPickerInSnapshots = false
                }
                try captureOwnMode(email, controller: controller, size: settingsOpening,
                                   to: dir.appendingPathComponent("modes-mode-model-picker-\(language.rawValue).png"))
            }
        }
        guard language == .en else { return }
        let restoreFull = settings.showSnapshotModes(fullModes, keys: sampleModeKeys)
        defer { restoreFull() }
        try captureLanded(on: yours, controller: controller, size: settingsOpening,
                          to: dir.appendingPathComponent("modes-custom-modes-full-\(language.rawValue).png"))
        // WO-193: the panel with six modes, three of them listed and the rest behind "All modes ›"; of the built-in ones Edit
        // selection is on and the other two off, so one picture has both looks of a row.
        let switches = (settings.commandModeEnabled, settings.translationEnabled, settings.livePreview)
        (settings.commandModeEnabled, settings.translationEnabled, settings.livePreview) = (true, false, false)
        defer { (settings.commandModeEnabled, settings.translationEnabled, settings.livePreview) = switches }
        let panel = MenuPopoverView(controller: controller, openSettings: { _ in }, close: {})
            .background(Color(nsColor: .windowBackgroundColor))
        let panelHost = NSHostingView(rootView: activeLook(panel))
        try save(panelHost, size: panelHost.fittingSize, to: dir.appendingPathComponent("popover-\(language.rawValue)-modes.png"))
    }

    /// Modes on what `anchor` is on, as a click on its row shows it.
    private static func captureModes(on anchor: SettingsAnchor, controller: SessionController, size: NSSize, to url: URL) throws {
        let keys = SettingsNavigation()
        keys.land(on: anchor)
        try save(NSHostingView(rootView: settingsView(keys, controller: controller)), size: size, to: url)
    }

    /// The pane of one of the speaker's own (WO-170).
    private static func ownModeAnchor(_ mode: CustomMode) -> SettingsAnchor {
        SettingsAnchor(page: .modes, section: HomeMode.sectionTitle, row: mode.name, opens: true)
    }

    private static func captureOwnMode(_ mode: CustomMode, controller: SessionController, size: NSSize, to url: URL) throws {
        try captureModes(on: ownModeAnchor(mode), controller: controller, size: size, to: url)
    }

    /// WO-178: "Try it" with a made-up result, once a custom mode's pictures are taken; nothing is sent. As Windows.
    /// - English: `modes-try-en.png`, Email reply's pane at the size the window opens at, its context on "Selected text": the
    ///   result stands in its stage, at the pane's top.
    /// - German: `narrow-de-modes-try.png`, the same at the minimum, the stage's sides stacked.
    private static func captureTrials(language: AppLanguage, controller: SessionController, dir: URL) throws {
        guard language == .en || language == .de else { return }
        var email = sampleModes[0]
        email.context = .selection
        let restore = AppSettings.shared.showSnapshotModes([email] + Array(sampleModes.dropFirst()), keys: sampleModeKeys)
        defer { restore() }
        let answer = Trial.Answer(text: trialSampleReply, model: "google/gemini-3.1-flash-lite", provider: .openrouter, seconds: 1.2,
                                  cost: 0.0004)
        TrialModel.picture = (text: trialSampleText, shown: TrialModel.Shown(answer: answer, recipe: nil, context: .selection))
        defer { TrialModel.picture = nil }
        let isEnglish = language == .en
        let name = isEnglish ? "modes-try-\(language.rawValue).png" : "narrow-\(language.rawValue)-modes-try.png"
        try captureOwnMode(email, controller: controller, size: isEnglish ? settingsOpening : settingsMinimum,
                           to: dir.appendingPathComponent(name))
    }

    /// WO-194, WO-216 (with `--history-long`, en-light-used): the built-in modes' panes, as a click on their rows shows them, at the
    /// size the window opens at: `modes-dictate-en.png`, with a made-up result of its trial and what clean-up changed,
    /// `modes-ask-en.png` (Ask on right ⌥, four questions asked lately), `modes-edit-en.png`, `modes-translate-en.png` and
    /// `modes-keys-en.png`, the keys; then Dictate, Ask and the keys in German (`modes-dictate-de.png`…), there and at the minimum,
    /// the stage's sides stacked (`narrow-de-modes-dictate.png`…). Ask in German has nothing asked yet. Nothing is sent. As Windows.
    private static func captureModePages(controller: SessionController, dir: URL) throws {
        let settings = AppSettings.shared
        let previous = settings.shortcut(for: .ask)
        settings.setShortcut(.rightOption, for: .ask)
        defer { settings.setShortcut(previous, for: .ask) }
        func capture(_ anchor: SettingsAnchor, size: NSSize, as name: String) throws {
            try captureModes(on: anchor, controller: controller, size: size, to: dir.appendingPathComponent(name + ".png"))
        }
        // The keys' row in the list, in the language of the moment.
        func keys() -> SettingsAnchor { SettingsAnchor(page: .modes, section: HomeMode.sectionTitle, row: L("按键", "Keys")) }
        try captureDictateTried { try capture(HomeMode.anchor(.dictate), size: settingsOpening, as: "modes-dictate-en") }
        AskedLatelyCard.picture = askedSample
        defer { AskedLatelyCard.picture = [] }
        try capture(HomeMode.anchor(.ask), size: settingsOpening, as: "modes-ask-en")
        AskedLatelyCard.picture = []
        try capture(HomeMode.anchor(.editSelection), size: settingsOpening, as: "modes-edit-en")
        try capture(HomeMode.anchor(.translate), size: settingsOpening, as: "modes-translate-en")
        try capture(keys(), size: settingsOpening, as: "modes-keys-en")
        let language = UserDefaults.standard.string(forKey: AppLanguage.defaultsKey)
        UserDefaults.standard.set(AppLanguage.de.rawValue, forKey: AppLanguage.defaultsKey)
        defer { UserDefaults.standard.set(language, forKey: AppLanguage.defaultsKey) }
        try capture(HomeMode.anchor(.dictate), size: settingsOpening, as: "modes-dictate-de")
        try capture(HomeMode.anchor(.ask), size: settingsOpening, as: "modes-ask-de")
        try capture(keys(), size: settingsOpening, as: "modes-keys-de")
        try capture(HomeMode.anchor(.dictate), size: settingsMinimum, as: "narrow-de-modes-dictate")
        try capture(HomeMode.anchor(.ask), size: settingsMinimum, as: "narrow-de-modes-ask")
        try capture(keys(), size: settingsMinimum, as: "narrow-de-modes-keys")
    }

    /// What was asked lately in `modes-ask-en.png` (WO-216), made up, with the times as they'd stand there. As Windows'.
    private static let askedSample = [
        AskedLatelyCard.Sample(question: "How long does a soft-boiled egg take?",
                               answer: "About six minutes, from the moment the water boils.", stamp: "10:42 AM"),
        AskedLatelyCard.Sample(question: "What’s the difference between a merge and a rebase?",
                               answer: "A merge joins two branches with a new commit; a rebase moves your commits onto the other branch, so the history stays a line.",
                               stamp: "9:15 AM"),
        AskedLatelyCard.Sample(question: "Is this email too long?",
                               answer: "A little. The second paragraph repeats the first; without it, the question at the end is easier to find.",
                               stamp: "Yesterday"),
        AskedLatelyCard.Sample(question: "What’s the capital of Australia?", answer: "Canberra.", stamp: "Mon"),
    ]

    /// Set for the pictures of Home's "Teach a mode" (WO-210); no other picture of Home shows it.
    nonisolated(unsafe) static var teachesMode = false

    /// WO-210 (with `--history-long`, en-light-used): Home offering "Teach a mode", which needs no mode of the speaker's own:
    /// `default-en-home-teach.png` at the size the window opens at, and `narrow-de-home-teach.png` in German at the minimum, scrolled to the row. As Windows.
    /// Then Home after an update that installed by itself (4.13): `default-en-home-updated.png`, `narrow-de-home-updated.png`;
    /// and General's Install automatically, on: `default-en-settings-general-updates.png`, `narrow-de-settings-general-updates.png`.
    private static func captureHomeTeach(controller: SessionController, dir: URL) throws {
        let restore = AppSettings.shared.showSnapshotModes([], keys: [])
        teachesMode = true
        defer {
            teachesMode = false
            restore()
        }
        let home = SettingsNavigation()
        home.page = .home
        try save(NSHostingView(rootView: settingsView(home, controller: controller)), size: settingsOpening,
                 to: dir.appendingPathComponent("default-en-home-teach.png"))
        let language = UserDefaults.standard.string(forKey: AppLanguage.defaultsKey)
        UserDefaults.standard.set(AppLanguage.de.rawValue, forKey: AppLanguage.defaultsKey)
        defer { UserDefaults.standard.set(language, forKey: AppLanguage.defaultsKey) }
        try saveScrolled(NSHostingView(rootView: settingsView(home, controller: controller)), size: settingsMinimum,
                         down: 660, to: dir.appendingPathComponent("narrow-de-home-teach.png"))

        teachesMode = false
        let updater = Updater.shared
        // Each page built anew says it, and has it taken back as it goes.
        func showUpdated(_ language: AppLanguage, size: NSSize, to name: String) throws {
            UserDefaults.standard.set(language.rawValue, forKey: AppLanguage.defaultsKey)
            updater.showSample(.idle, updatedTo: AppVersion("4.13.0"))
            defer { updater.showSample(.idle) }
            try save(NSHostingView(rootView: settingsView(home, controller: controller)), size: size, to: dir.appendingPathComponent(name))
        }
        try showUpdated(.en, size: settingsOpening, to: "default-en-home-updated.png")
        try showUpdated(.de, size: settingsMinimum, to: "narrow-de-home-updated.png")

        // General landed on Install automatically, switched on, with an update waiting for its moment.
        let installs = AppSettings.shared.autoInstallUpdates
        AppSettings.shared.autoInstallUpdates = true
        let version = AppVersion("4.14.0")!
        let page = UpdateCheck.pageURL(of: version)
        updater.showSample(.ready, update: AvailableUpdate(version: version, title: "", notes: "", pageURL: page, assetName: "",
                                                           downloadURL: page, size: 0, sha256: nil))
        defer {
            AppSettings.shared.autoInstallUpdates = installs
            updater.showSample(.idle)
        }
        for (language, size, name) in [(AppLanguage.en, settingsOpening, "default-en"), (.de, settingsMinimum, "narrow-de")] {
            UserDefaults.standard.set(language.rawValue, forKey: AppLanguage.defaultsKey)
            try captureLanded(on: SettingsAnchor(page: .general, section: L("更新", "Updates"), row: L("自动安装更新", "Install automatically")),
                              controller: controller, size: size, to: dir.appendingPathComponent("\(name)-settings-general-updates.png"))
        }
    }

    /// What Standard makes of the trial's own sentence (`UiLines.trialSampleRaw`), in English.
    static let dictateTriedReply = "Could you send me the slides before lunch?"

    /// Runs `capture` with a made-up trial of the clean-up, on the trial's own sentence.
    private static func captureDictateTried(_ capture: () throws -> Void) throws {
        let answer = Trial.Answer(text: dictateTriedReply, model: "google/gemini-3.1-flash-lite", provider: .openrouter,
                                  seconds: 1.2, cost: 0.0004)
        let changes = CleanupDiff.diff(raw: UiLines.trialSampleRaw, cleaned: dictateTriedReply, ignoringCase: true) ?? []
        TrialModel.picture = (text: UiLines.trialSampleRaw,
                              shown: TrialModel.Shown(answer: answer, recipe: nil, context: .nothing, changes: changes))
        defer { TrialModel.picture = nil }
        try capture()
    }

    /// What was said, and the reply the sample Email reply makes of it, in the trial's pictures. As Windows'.
    static let trialSampleText = "um tell Dana thanks for the draft I'll send comments by Friday and uh can we move the call to Monday"
    static let trialSampleReply = "Hi Dana,\n\nThanks for the draft. I'll send my comments by Friday.\n\nCould we move our call to Monday?\n\nBest,\nSam"

    /// `view` laid out at `size` and captured with its page scrolled `distance` points down.
    private static func saveScrolled(_ view: NSView, size: NSSize, down distance: CGFloat, to url: URL) throws {
        FitProbe.reset()
        let window = NSWindow(contentRect: NSRect(origin: NSPoint(x: -10000, y: -10000), size: size),
                              styleMask: [.borderless], backing: .buffered, defer: false)
        window.isOpaque = false
        window.backgroundColor = .clear
        window.contentView = view
        window.orderFrontRegardless()
        defer { retire(window) }
        view.frame = NSRect(origin: .zero, size: size)
        settle(view)
        if let scrollView = pageScrollView(in: view) {
            _ = scroll(scrollView, down: distance)
            settle(view)
        } else {
            print("\(url.lastPathComponent): no scroll view with more to show right of the sidebar")
        }
        try writeBitmap(of: view, to: url)
    }

    /// Sixty made-up models (WO-171), long names among them: what a provider with everybody's models lists. As Windows'.
    static let sampleModels: [APIClient.ModelInfo] = (1...20).flatMap { number in
        ["anthropic/claude-sample-\(number)", "google/gemini-sample-\(number)-flash-lite", "openai/gpt-sample-\(number)-mini"]
            .map { APIClient.ModelInfo(id: $0, name: $0) }
    }

    /// Set for `narrow-en-history-list.png` (WO-125): History at its minimum opens on its list, not on the detail.
    nonisolated(unsafe) static var historyListAlone = false

    /// WO-125 (with `--history-long`, en-light-used): `history-custom-<lang>.png`, History wide on a made-up dictation in
    /// the sample mode Email reply, its chip with the mode's name; then `narrow-<lang>-history-list.png`, History at its
    /// minimum on its list (17a issue 7). Nothing is run or saved. As Windows.
    private static func captureHistoryCustom(language: AppLanguage, controller: SessionController, dir: URL) throws {
        var record = DictationRecord(id: "snapshot-custom", date: Date().addingTimeInterval(-60))
        record.status = .done
        record.duration = 6.2
        record.mode = CustomModes.recordMode
        record.customModeName = sampleModes[0].name
        record.customModeID = sampleModes[0].id
        record.rawText = "tell Dana thanks for the draft I'll send comments by Friday and can we move the call to Monday"
        record.polishedText = "Hi Dana,\n\nThanks for the draft. I'll send my comments by Friday.\n\nCould we move our call to Monday?\n\nBest,\nSam"
        let removeRecord = HistoryStore.shared.showSnapshotSample(record)
        historySelection = record.id
        defer {
            historySelection = nil
            removeRecord()
        }
        let history = SettingsNavigation()
        history.page = .history
        try save(NSHostingView(rootView: settingsView(history, controller: controller)), size: settingsWide,
                 to: dir.appendingPathComponent("history-custom-\(language.rawValue).png"))
        historySelection = nil
        historyListAlone = true
        defer { historyListAlone = false }
        let list = SettingsNavigation()
        list.page = .history
        try save(NSHostingView(rootView: settingsView(list, controller: controller)),
                 sizes: [(settingsMinimum, nil), (settingsMinimum, dir.appendingPathComponent("narrow-\(language.rawValue)-history-list.png"))])
    }

    /// WO-146 (with `--history-long`, en-light-used): `history-redone-<lang>.png`, History wide on a made-up dictation
    /// redone twice, a clean-up again and then Email reply over it, with "Earlier versions · 2" open (WO-142) under what the
    /// mode changed (WO-174): each with its label, its time, Copy and Use this version. Nothing is run or saved. As Windows.
    private static func captureHistoryRedone(language: AppLanguage, controller: SessionController, dir: URL) throws {
        let now = Date()
        var record = DictationRecord(id: "snapshot-redone", date: now.addingTimeInterval(-300))
        record.status = .done
        record.duration = 5.4
        record.mode = CustomModes.recordMode
        record.customModeName = sampleModes[0].name
        record.customModeID = sampleModes[0].id
        record.rawText = "tell Sam the launch moved to Thursday and ask if the slides can be ready by Wednesday"
        record.polishedText = "Hi Sam,\n\nThe launch has moved to Thursday. Could the slides be ready by Wednesday?\n\nBest,\nDana"
        record.versionLabel = sampleModes[0].name
        let light = "Tell Sam the launch moved to Thursday, and ask whether the slides can be ready by Wednesday."
        let standard = "Tell Sam the launch moved to Thursday and ask if the slides can be ready by Wednesday."
        record.earlierVersions = [
            EarlierVersion(text: light, label: RedoVersions.label(modeName: nil, translation: nil, asSaid: false, strength: .light),
                           at: now.addingTimeInterval(-60), polishedText: light),
            EarlierVersion(text: standard,
                           label: RedoVersions.label(modeName: nil, translation: nil, asSaid: false, strength: .standard),
                           at: now.addingTimeInterval(-120), polishedText: standard),
        ]
        let removeRecord = HistoryStore.shared.showSnapshotSample(record)
        historySelection = record.id
        historyVersionsOpen = true
        defer {
            historyVersionsOpen = false
            historySelection = nil
            removeRecord()
        }
        let history = SettingsNavigation()
        history.page = .history
        try save(NSHostingView(rootView: settingsView(history, controller: controller)), size: settingsWide,
                 to: dir.appendingPathComponent("history-redone-\(language.rawValue).png"))
    }

    /// WO-146 (with `--history-long`, en-light-used): `apps-mode-<lang>.png`, the Apps page at the size the window opens
    /// at with Mail first and open, its Mode on Email reply (WO-135), so the fold under a mode shows, then
    /// `apps-closed-<lang>.png`, every app closed (WO-173). The sample profiles in another order for these alone. Then
    /// WO-209's: `apps-website-<lang>.png`, a website first and open, and `apps-website-error-<lang>.png`, every one
    /// closed and Add website's field with a word no website is called.
    private static func captureAppsMode(language: AppLanguage, controller: SessionController, dir: URL) throws {
        let samples = sampleAppProfiles
        let mailFirst = samples.filter { $0.id == "sample-mail" } + samples.filter { $0.id != "sample-mail" }
        AppSettings.shared.showSampleAppProfiles(mailFirst)
        defer {
            appsClosed = false
            websiteTyped = nil
            AppSettings.shared.showSampleAppProfiles(samples)
        }
        for name in ["apps-mode-", "apps-closed-", "apps-website-", "apps-website-error-"] {
            appsClosed = name == "apps-closed-" || name == "apps-website-error-"
            websiteTyped = name == "apps-website-error-" ? "gmail" : nil
            if name == "apps-website-" { AppSettings.shared.showSampleAppProfiles([sampleWebsite] + mailFirst) }
            let apps = SettingsNavigation()
            apps.page = .apps
            try save(NSHostingView(rootView: settingsView(apps, controller: controller)), size: settingsOpening,
                     to: dir.appendingPathComponent(name + language.rawValue + ".png"))
        }
    }

    /// The first line of the sample Email reply's instruction, its whole instruction in
    /// `modes-custom-mode-context-<lang>.png` (WO-156).
    static let contextSampleInstruction = "Turn what I said into a reply email: a greeting, short paragraphs and a sign-off."

    /// WO-156 (with `--history-long`, en-light-used): `modes-custom-mode-context-<lang>.png`, the sample Email reply's
    /// pane at the size the window opens at, on a short instruction, with its Context on "Selected text" (WO-152) and the
    /// app it runs in as a chip. Nothing is saved. As Windows.
    private static func captureCustomModeContext(language: AppLanguage, controller: SessionController, dir: URL) throws {
        var email = sampleModes[0]
        email.instruction = contextSampleInstruction
        email.context = .selection
        // What the mode does, shown on its stage by its own example (WO-201).
        email.examples = [ModeExample(said: "ask Priya if the invoice went out", wanted: "Hi Priya,\n\nHas the invoice gone out?\n\nBest,\nSam")]
        let restore = AppSettings.shared.showSnapshotModes([email] + Array(sampleModes.dropFirst()), keys: sampleModeKeys)
        defer { restore() }
        try captureOwnMode(email, controller: controller, size: settingsOpening,
                           to: dir.appendingPathComponent("modes-custom-mode-context-\(language.rawValue).png"))
    }

    /// WO-188 (with `--history-long`, en-light-used): `modes-new-<lang>.png`, Modes at the size the window opens at
    /// with the sample modes and New mode's chooser open, Email reply already a mode. Nothing is made. As Windows.
    private static func captureNewMode(language: AppLanguage, controller: SessionController, dir: URL) throws {
        let restore = AppSettings.shared.showSnapshotModes(sampleModes, keys: sampleModeKeys)
        defer { restore() }
        ModeRowMetrics.choosesInSnapshots = true
        defer { ModeRowMetrics.choosesInSnapshots = false }
        let keys = SettingsNavigation()
        keys.page = .modes
        try save(NSHostingView(rootView: settingsView(keys, controller: controller)), size: settingsOpening,
                 to: dir.appendingPathComponent("modes-new-\(language.rawValue).png"))
    }

    /// WO-195 (with `--history-long`, en-light-used): `modes-mode-examples-<lang>.png`, the sample Email reply's pane at the
    /// size the window opens at, scrolled to its two examples under the instruction, their fold open; the second has one
    /// field filled and says so (WO-203). Nothing is saved. As Windows.
    private static func captureModeExamples(language: AppLanguage, controller: SessionController, dir: URL) throws {
        var email = sampleModes[0]
        email.instruction = contextSampleInstruction
        email.examples = [
            ModeExample(said: "um tell Jo I'm running ten minutes late, sorry",
                        wanted: "Hi Jo,\n\nI'm running ten minutes late. Sorry about that.\n\nBest,\nSam"),
            ModeExample(said: "ask Priya if the invoice went out"),
        ]
        let restore = AppSettings.shared.showSnapshotModes([email] + Array(sampleModes.dropFirst()), keys: sampleModeKeys)
        defer { restore() }
        ModeExamplesMetrics.opensInSnapshots = true
        defer { ModeExamplesMetrics.opensInSnapshots = false }
        let keys = SettingsNavigation()
        keys.land(on: ownModeAnchor(email))
        try saveScrolled(NSHostingView(rootView: settingsView(keys, controller: controller)), size: settingsOpening,
                         down: 460, to: dir.appendingPathComponent("modes-mode-examples-\(language.rawValue).png"))
    }

    /// The sync row's folder and status in `general-sync-on-<lang>.png` (WO-84), in place of `FolderSync`'s: a folder
    /// that is never read or written, and a canned "Synced 2 min ago: 3 added, 1 updated". Nil otherwise.
    nonisolated(unsafe) static var syncSample: (folder: URL, status: FolderSync.Status)?

    /// WO-84: what the Ask and sync features look like once switched on, which no other picture shows. Each is set
    /// through the app's own settings (and put back) or a snapshot flag; nothing is asked, recorded or synced.
    /// - `shortcut-ask-set-<lang>.png`: Modes on Ask, its key right ⌥, one of its ready-made keys (WO-105).
    /// - `modes-keys-mouse-<lang>.png`: the keys' pane, the back button dictating beside the key (4.12).
    /// - `popover-<lang>-ask.png`: the menu-bar panel's Ask with its key (without one it says "Set a key", WO-98, WO-104).
    /// - `history-question-<lang>.png`: History on a sample question (never saved), its badge and Answer section.
    /// - `general-sync-on-<lang>.png`: General with the sync row on a sample iCloud Drive folder, synced 2 min ago.
    private static func captureAskAndSync(language: AppLanguage, controller: SessionController, dir: URL) throws {
        let settings = AppSettings.shared
        let previous = settings.shortcut(for: .ask)
        // One of Ask's ready-made keys (WO-105), as its key's menu sets it.
        settings.setShortcut(.rightOption, for: .ask)
        defer { settings.setShortcut(previous, for: .ask) }
        let shortcut = SettingsNavigation()
        shortcut.land(on: HomeMode.anchor(.ask))
        try save(NSHostingView(rootView: settingsView(shortcut, controller: controller)), size: settingsWide,
                 to: dir.appendingPathComponent("shortcut-ask-set-\(language.rawValue).png"))

        do {
            let mouse = settings.shortcut(for: .dictate)
            settings.setShortcut(.mouse(MouseButton.back), for: .dictate)
            defer { settings.setShortcut(mouse, for: .dictate) }
            let keys = SettingsNavigation()
            keys.land(on: SettingsAnchor(page: .modes, section: L("听写快捷键", "Dictation shortcut")))
            try save(NSHostingView(rootView: settingsView(keys, controller: controller)), size: settingsWide,
                     to: dir.appendingPathComponent("modes-keys-mouse-\(language.rawValue).png"))
        }
        let popover = MenuPopoverView(controller: controller, openSettings: { _ in }, close: {})
            .background(Color(nsColor: .windowBackgroundColor))
        let host = NSHostingView(rootView: activeLook(popover))
        try save(host, size: host.fittingSize, to: dir.appendingPathComponent("popover-\(language.rawValue)-ask.png"))

        // A made-up question and answer, as the card showed it (no request), first in History and never saved.
        var question = DictationRecord(id: "snapshot-question", date: Date().addingTimeInterval(-90))
        question.status = .done
        question.duration = 3.4
        question.mode = AskCommand.recordMode
        question.rawText = "What's the git command to undo the last commit?"
        question.answer = "git reset --soft HEAD~1\nThis undoes the commit and keeps its changes staged. Use --hard instead to drop them too."
        let removeQuestion = HistoryStore.shared.showSnapshotSample(question)
        historySelection = question.id
        defer {
            historySelection = nil
            removeQuestion()
        }
        let history = SettingsNavigation()
        history.page = .history
        try save(NSHostingView(rootView: settingsView(history, controller: controller)), size: settingsWide,
                 to: dir.appendingPathComponent("history-question-\(language.rawValue).png"))

        // A folder under iCloud Drive that is only shown, never opened.
        let folder = FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/Mobile Documents/com~apple~CloudDocs/OpenTypeless", isDirectory: true)
        syncSample = (folder, .synced(Date().addingTimeInterval(-120), SyncFolder.Changes(added: 3, updated: 1)))
        defer { syncSample = nil }
        let general = SettingsNavigation()
        general.page = .general
        try save(NSHostingView(rootView: settingsView(general, controller: controller)), size: settingsWide,
                 to: dir.appendingPathComponent("general-sync-on-\(language.rawValue).png"))

        // WO-86: `general-sync-kept-<lang>.png`, the same row once the last sync kept older versions ("… · 4 older
        // versions kept", and Review… among the buttons, WO-89), with the list Review… opens over the page, as a sheet.
        // Made-up versions, never synced.
        syncKeptSample = keptSample()
        defer { syncKeptSample = nil }
        let keptPage = SettingsNavigation()
        keptPage.page = .general
        let withSheet = ZStack(alignment: .top) {
            settingsView(keptPage, controller: controller)
            Color.black.opacity(0.12)
            KeptVersionsSheet {}
                .background(Color(nsColor: .windowBackgroundColor), in: RoundedRectangle(cornerRadius: Radius.card))
                .shadow(color: .black.opacity(0.25), radius: 16, y: 6)
                .padding(.top, Space.xxxl)
        }
        try save(NSHostingView(rootView: activeLook(withSheet)), size: settingsWide,
                 to: dir.appendingPathComponent("general-sync-kept-\(language.rawValue).png"))
    }

    /// The kept versions, device names and this Mac's ID in `general-sync-kept-<lang>.png` (WO-86), in place of
    /// `FolderSync`'s; nil otherwise.
    struct KeptSample {
        var versions: [SyncFolder.KeptVersion]
        var names: [String: String]
        var device: String
    }

    nonisolated(unsafe) static var syncKeptSample: KeptSample?

    /// Four made-up kept versions, newest first: a snippet and a mode (WO-199) from a PC, a style note from another Mac,
    /// and a learned term removed here that the PC still had.
    private static func keptSample() -> KeptSample {
        let now = Int64((Date().timeIntervalSince1970 * 1000).rounded())
        let minute: Int64 = 60_000
        func version(_ collection: String, _ key: String, current: SyncJSON?, kept: SyncJSON, from device: String,
                     ago: Int64) -> SyncFolder.KeptVersion {
            SyncFolder.KeptVersion(collection: collection, key: key,
                                   name: SyncFolder.keptName(collection, current ?? kept, key: key), current: current,
                                   kept: kept, device: device, keptAt: now - (ago + 30) * minute, updatedAt: now - ago * minute)
        }
        let mode: (String) -> SyncJSON = { instruction in
            SyncFolder.modeValue(CustomMode(id: "sample-mode", name: "Email reply", instruction: instruction))
        }
        let versions = [
            version("snippets", "addr", current: SyncFolder.snippetValue(trigger: "addr", expansion: "12 Oak St"),
                    kept: SyncFolder.snippetValue(trigger: "addr", expansion: "12 Oak Street"), from: "sample-pc", ago: 2),
            version("modes", "sample-mode", current: mode("A short, friendly reply."), kept: mode("A short, formal reply."),
                    from: "sample-pc", ago: 40),
            version("settings", "styleNote", current: SyncFolder.settingValue(name: "styleNote", value: "Short sentences. Plain words."),
                    kept: SyncFolder.settingValue(name: "styleNote", value: "Short sentences."), from: "sample-imac", ago: 180),
            version("learned", "lovelace", current: nil,
                    kept: SyncFolder.learnedValue(term: "Lovelace", heardAs: ["love lace"], learnedAt: Date()), from: "sample-pc", ago: 600),
        ]
        return KeptSample(versions: versions, names: ["sample-pc": "Office-PC", "sample-imac": "Studio iMac"], device: "sample-mac")
    }

    /// The pages a `--live` run also captures wide and at the minimum, resizing the real window (round 9, WO-42;
    /// check_snapshots.py's WIDE_PAGES): `wide-<lang>-<page>.png`, `narrow-<lang>-<page>.png`.
    static let liveResizedPages: [SettingsPage] = [.home, .history]

    /// `--live`: show windows on screen briefly and capture them with the window server, so Liquid
    /// Glass (which offscreen rendering can't draw) shows up as it really looks.
    static var live: Bool { CommandLine.arguments.contains("--live") }

    /// Off screen no window is ever key, so controls draw as in a window in the background (grey switches, grey
    /// prominent buttons). Tell SwiftUI the window is key, as it is while someone uses it. A `--live` capture is of a
    /// real window, and is left as it is.
    private static func activeLook<V: View>(_ view: V) -> AnyView {
        live ? AnyView(view) : AnyView(view.environment(\.controlActiveState, .key))
    }

    private static func failure(_ message: String) -> NSError {
        NSError(domain: "OpenTypeless.UISnapshots", code: 1, userInfo: [NSLocalizedDescriptionKey: message])
    }

    private typealias WindowImageFn = @convention(c) (CGRect, UInt32, UInt32, UInt32) -> Unmanaged<CGImage>?
    private static let windowImage: WindowImageFn? = {
        guard let handle = dlopen(nil, RTLD_NOW), let symbol = dlsym(handle, "CGWindowListCreateImage") else { return nil }
        return unsafeBitCast(symbol, to: WindowImageFn.self)
    }()

    /// The window alone; with `below`, the window and everything on screen under it, cropped to the window's frame
    /// (`captureLiveGlass`: the glass with what it is drawn over).
    private static func capture(_ window: NSWindow, to url: URL, below: Bool = false) throws {
        // kCGWindowListOptionIncludingWindow = 1 << 3, kCGWindowListOptionOnScreenBelowWindow = 1 << 2,
        // kCGWindowImageBoundsIgnoreFraming = 1 << 0
        var bounds = CGRect.null
        if below {
            // Global display coordinates have their origin at the top left of the first screen, AppKit's at its bottom left.
            let top = NSScreen.screens.first?.frame.maxY ?? window.frame.maxY
            let frame = window.frame
            bounds = CGRect(x: frame.minX, y: top - frame.maxY, width: frame.width, height: frame.height)
        }
        let options: UInt32 = below ? (1 << 3) | (1 << 2) : 1 << 3
        guard let fn = windowImage,
              let image = fn(bounds, options, UInt32(window.windowNumber), 1 << 0)?.takeRetainedValue() else {
            throw failure("Capture failed for \(url.lastPathComponent)")
        }
        let rep = NSBitmapImageRep(cgImage: image)
        guard let data = rep.representation(using: .png, properties: [:]) else {
            throw failure("PNG encoding failed for \(url.lastPathComponent)")
        }
        try data.write(to: url)
    }

    /// The Scratchpad's real window, its title bar and toolbar (New note, Copy, Delete) in the picture (WO-55); when the
    /// window server can't capture it, its two panes side by side, built like the settings pages: the split view
    /// controller's own view, moved into another window, drew nothing but a gradient. The sidebar at the width the window
    /// opens with (`makeWindow`'s minimumThickness).
    private static func captureScratchpad(store: ScratchpadStore, model: ScratchpadModel, to url: URL) throws {
        if captureScratchpadWindow(store: store, model: model, to: url) { return }
        let view = HStack(spacing: 0) {
            ScratchpadSidebar(store: store, model: model).frame(width: ScratchpadMetrics.sidebar)
            Surface.sidebar.frame(width: 1)
            ScratchpadDetail(store: store, model: model)
        }
        .background(Color(nsColor: .windowBackgroundColor))
        .environment(\.controlActiveState, .key)
        try save(NSHostingView(rootView: view), size: NSSize(width: 780, height: 520), to: url)
    }

    /// The off-screen run's Scratchpad picture (WO-55): the real window (`ScratchpadWindowController.makeWindow`) with its
    /// chrome, the title bar and the toolbar's New note, Copy and Delete, which a view drawn off screen leaves out. The
    /// window is shown on screen for a moment and captured by the window server without its shadow
    /// (`CGWindowListCreateImage`, as the live run does). The app is asked to be active so the window looks as it does
    /// in use, but the picture is taken either way. False, with nothing written, when the window server can't capture
    /// it: the caller then draws the two panes off screen, as before.
    private static func captureScratchpadWindow(store: ScratchpadStore, model: ScratchpadModel, to url: URL) -> Bool {
        // WO-72: its note titles and previews carry the fit probe, audited once the window is captured.
        FitProbe.reset()
        let window = ScratchpadWindowController.makeWindow(store: store, model: model)
        if let forced = NSApp.appearance { window.appearance = forced }
        window.center()
        window.makeKeyAndOrderFront(nil)
        defer { window.orderOut(nil) }
        if !NSApp.isActive { NSApp.activate() }
        pumpEvents(for: 1.5, until: { NSApp.isActive && window.isKeyWindow })
        pumpEvents(for: 0.6)
        print("\(url.lastPathComponent): the real window, app active: \(NSApp.isActive), window key: \(window.isKeyWindow)")
        do {
            try capture(window, to: url)
            FitProbe.audit(picture: url.lastPathComponent)
            return true
        } catch {
            print("\(url.lastPathComponent): \(error.localizedDescription); drawn off screen without the window's chrome")
            return false
        }
    }

    /// What a live run's error says when a window wasn't key: run_snapshots.py looks for it in the app's output, since
    /// a capture of a window in the background must fail the run, unlike a runner that can't capture at all.
    static let notKeyMarker = "[not-key]"

    /// `--live`, before the first window: a regular app that has finished launching and asks to be active. The snapshots
    /// run before (instead of) `app.run()`, so nothing else would finish launching, and an accessory app that never did
    /// is left in the background: its windows are captured grey, as windows of an inactive app.
    static func prepareLiveApp() {
        NSApp.setActivationPolicy(.regular)
        NSApp.finishLaunching()
        requestActivation()
    }

    /// Asks to be the active app: the cooperative `activate()` first (macOS 14+), the old forced request if that
    /// isn't granted within a second.
    static func requestActivation() {
        NSApp.activate()
        if !pumpEvents(for: 1, until: { NSApp.isActive }) {
            NSApp.activate(ignoringOtherApps: true)
        }
    }

    /// Runs the event loop for up to `seconds`, or until `done` holds, dispatching events as `app.run()` does: the
    /// window server reports activation and key-window changes as events, which a bare `RunLoop.run` leaves queued.
    /// Returns whether `done` held in time.
    @discardableResult
    static func pumpEvents(for seconds: TimeInterval, until done: () -> Bool = { false }) -> Bool {
        let deadline = Date().addingTimeInterval(seconds)
        while !done() {
            let now = Date()
            guard now < deadline else { return false }
            // A pool per event, as `NSApp.run()` drains one: what the event let go of is freed then, not at the run's end.
            autoreleasepool {
                if let event = NSApp.nextEvent(matching: .any, until: min(deadline, now.addingTimeInterval(0.05)),
                                               inMode: .default, dequeue: true) {
                    NSApp.sendEvent(event)
                }
            }
        }
        return true
    }

    /// A live capture of a Settings window after `prepare` has done what the picture shows (typed a query, reached a
    /// landing), once the window is the key window of the active app (WO-26). Best effort, unlike `showAndCapture`: a
    /// window that doesn't become key within 3 s, or a capture that fails, is reported here (without the not-key marker
    /// run_snapshots.py fails the run on) and the picture left out, which check_snapshots.py then reports missing under
    /// "Live (best effort)".
    private static func captureLive(_ window: NSWindow, to url: URL, prepare: () -> Void) {
        if !NSApp.isActive { requestActivation() }
        window.makeKeyAndOrderFront(nil)
        defer { window.orderOut(nil) }
        guard pumpEvents(for: 3, until: { NSApp.isActive && window.isKeyWindow }) else {
            print("\(url.lastPathComponent): the Settings window didn't become the key window within 3 s; left out")
            return
        }
        pumpEvents(for: 0.5)
        prepare()
        pumpEvents(for: 0.9)
        do {
            try capture(window, to: url)
        } catch {
            print("\(url.lastPathComponent): \(error.localizedDescription); left out")
        }
    }

    /// `size` made to fit the visible frame of the screen `window` is on (WO-72): a live window asked for more than that
    /// is held to it by AppKit, so the wide pictures came out 677 pt tall where 1000 was asked, and the check said a
    /// view had pushed the window taller. Width and height in whole points, the window's frame around the content kept.
    static func fittedToScreen(_ size: NSSize, _ window: NSWindow) -> NSSize {
        guard let visible = (window.screen ?? NSScreen.main)?.visibleFrame else { return size }
        let frame = window.frameRect(forContentRect: NSRect(origin: .zero, size: size))
        let chrome = NSSize(width: frame.width - size.width, height: frame.height - size.height)
        return NSSize(width: min(size.width, (visible.width - chrome.width).rounded(.down)),
                      height: min(size.height, (visible.height - chrome.height).rounded(.down)))
    }

    /// The live run's resized windows, one line each, in `window-sizes.txt` (as the Windows run writes it):
    /// "wide-zh-home.png: asked 1600 × 677 pt (1600 × 1000 fitted to the screen's visible frame 1920 × 677 pt); content
    /// 1600 × 677 pt". check_snapshots.py compares each picture with the size asked.
    nonisolated(unsafe) private static var liveSizes: [String] = []

    private static func logLiveSize(_ picture: String, asked: NSSize, size: NSSize, window: NSWindow, dir: URL) {
        func pt(_ value: NSSize) -> String { "\(Int(value.width.rounded())) × \(Int(value.height.rounded())) pt" }
        var line = "\(picture): asked \(pt(asked))"
        if asked != size, let visible = (window.screen ?? NSScreen.main)?.visibleFrame {
            line += " (\(Int(size.width)) × \(Int(size.height)) fitted to the screen's visible frame \(pt(visible.size)))"
        }
        line += "; content \(pt(window.contentRect(forFrameRect: window.frame).size))"
        liveSizes.append(line)
        try? (liveSizes.joined(separator: "\n") + "\n")
            .write(to: dir.appendingPathComponent("window-sizes.txt"), atomically: true, encoding: .utf8)
    }

    /// The HUD in a real borderless window over a window of the off-screen HUD pictures' gradient, with lines of text
    /// across it, both at the screen's centre, captured with what is under it (WO-66). The window server draws the
    /// glass, so it blurs and tints what is really behind it. Best effort: a picture that can't be taken is left out and
    /// reported missing.
    /// WO-90 (15a SF-8): in a live run, the Ask card in its own real panel (`AskCardController`), which never becomes
    /// key and belongs to an app the user isn't in: what its Insert button looks like then, over the desktop. Best effort,
    /// as `hud-glass.png`: a picture that can't be taken is left out and reported missing.
    private static func captureLiveAnswer(question: String, answer: String, to url: URL) {
        let card = AskCardController()
        card.begin(question: question, selectionLength: nil, anchor: nil)
        card.finish(answer)
        defer { card.close() }
        pumpEvents(for: 0.9)
        guard let panel = card.snapshotPanel else {
            print("\(url.lastPathComponent): the card's panel didn't show; left out")
            return
        }
        do {
            try capture(panel, to: url, below: true)
        } catch {
            print("\(url.lastPathComponent): \(error.localizedDescription); left out")
        }
    }

    private static func captureLiveGlass(model: HUDModel, to url: URL) {
        let size = NSSize(width: 420, height: 110)
        guard let screen = NSScreen.main else {
            print("\(url.lastPathComponent): no screen; left out")
            return
        }
        let frame = NSRect(x: screen.frame.midX - size.width / 2, y: screen.frame.midY - size.height / 2,
                           width: size.width, height: size.height)
        let busy = ZStack {
            LinearGradient(colors: [.orange, .pink, .blue], startPoint: .leading, endPoint: .trailing)
            VStack(spacing: Space.xs) {
                ForEach(0..<6) { index in
                    Text("Weekly sync notes: the onboarding flow is done, the billing migration is on track.")
                        .textStyle(index.isMultiple(of: 2) ? .headline : .body)
                        .foregroundStyle(index.isMultiple(of: 2) ? Color.black : Color.white)
                        .lineLimit(1)
                        .fixedSize()
                }
            }
        }
        .frame(width: size.width, height: size.height)
        .clipped()
        let backdrop = NSWindow(contentRect: frame, styleMask: [.borderless], backing: .buffered, defer: false)
        backdrop.contentView = NSHostingView(rootView: busy)
        backdrop.level = .floating
        let window = NSWindow(contentRect: frame, styleMask: [.borderless], backing: .buffered, defer: false)
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = false
        window.level = .floating
        window.contentView = NSHostingView(rootView: HUDView(model: model))
        backdrop.orderFrontRegardless()
        window.orderFrontRegardless()
        defer {
            window.orderOut(nil)
            backdrop.orderOut(nil)
        }
        pumpEvents(for: 0.9)
        do {
            try capture(window, to: url, below: true)
        } catch {
            print("\(url.lastPathComponent): \(error.localizedDescription); left out")
        }
    }

    /// The first view of `type` in `root`'s subtree, depth first.
    private static func descendant<T: NSView>(_ type: T.Type, of root: NSView?) -> T? {
        guard let root else { return nil }
        if let found = root as? T { return found }
        for subview in root.subviews {
            if let found = descendant(type, of: subview) { return found }
        }
        return nil
    }

    /// A live capture of a window as someone using it sees it. A titled window (Settings, onboarding, the Scratchpad)
    /// must be key in the active app within 3 s, or the run fails naming it: a picture of a window in the background
    /// (grey traffic lights, dim sidebar, grey selection) isn't what it claims to be. Borderless windows (the HUD) never
    /// become key, and are captured as they are.
    private static func showAndCapture(_ window: NSWindow, to url: URL) throws {
        let titled = window.styleMask.contains(.titled)
        if titled && !NSApp.isActive { requestActivation() }
        window.makeKeyAndOrderFront(nil)
        if titled && !pumpEvents(for: 3, until: { NSApp.isActive && window.isKeyWindow }) {
            let state = "app active: \(NSApp.isActive), window key: \(window.isKeyWindow)"
            window.orderOut(nil)
            throw failure("\(notKeyMarker) \(url.lastPathComponent): the \(window.title) window didn't become the key "
                          + "window of the active app within 3 s (\(state))")
        }
        pumpEvents(for: 0.9)
        try capture(window, to: url)
        window.orderOut(nil)
    }

    /// The Settings window's sizes the off-screen pictures go through (`SettingsWindowController.makeWindow`): wide (a
    /// maximised large display), the size it opens at (`default-*`, WO-55), the one-column size the older pictures call
    /// the default (`settings-*`; the live run's real windows open at it), and its minimum (`contentMinSize`).
    /// check_snapshots.py checks the pictures' widths against these.
    static let settingsWide = NSSize(width: 1600, height: 1000)
    static let settingsOpening = SettingsWindowSize.opening
    static let settingsDefault = NSSize(width: 960, height: 660)
    static let settingsMinimum = NSSize(width: 860, height: 540)

    private static func save(_ view: NSView, size: NSSize, to url: URL, titled: Bool = false) throws {
        try save(view, sizes: [(size, url)], titled: titled)
    }

    /// Lays one view out at each size in turn, in one window, and captures it where a URL is given (nil: only laid out,
    /// a step the window goes through). `scrolledToEnd`: at that size, after its capture, the page's scroll view is
    /// scrolled to its end and captured again to that URL, then scrolled back to the top for the sizes after it. A
    /// `--live` run captures the real window once, at its own size.
    private static func save(_ view: NSView, sizes: [(size: NSSize, url: URL?)], titled: Bool = false,
                             scrolledToEnd: (size: NSSize, url: URL)? = nil) throws {
        try autoreleasepool { try draw(view, sizes: sizes, titled: titled, scrolledToEnd: scrolledToEnd) }
    }

    /// Takes a finished picture's view out of its window (WO-197). Views left in windows that were only ordered out go on
    /// following the settings, and a change of the UI's language builds a whole page again (`SettingsDetailView`'s id).
    /// `narrow-de-history-long.png` turns the UI to German and back, so every page drawn before it was built again twice:
    /// in that picture's time (10 s on Apple silicon, 26 s on Intel) and in the next one's.
    private static func retire(_ window: NSWindow) {
        window.orderOut(nil)
        window.contentView = NSView()
    }

    /// `save`'s work, with a pool of its own, so what AppKit kept for the picture goes with it.
    private static func draw(_ view: NSView, sizes: [(size: NSSize, url: URL?)], titled: Bool,
                             scrolledToEnd: (size: NSSize, url: URL)?) throws {
        guard let size = sizes.first?.size else { return }
        // What the views laid out before this one placed isn't in its pictures.
        FitProbe.reset()
        let origin = live
            ? NSPoint(x: (NSScreen.main?.frame.midX ?? 800) - size.width / 2, y: (NSScreen.main?.frame.midY ?? 500) - size.height / 2)
            : NSPoint(x: -10000, y: -10000)
        let window = NSWindow(contentRect: NSRect(origin: origin, size: size),
                              styleMask: titled ? [.titled, .closable, .miniaturizable, .fullSizeContentView] : [.borderless],
                              backing: .buffered, defer: false)
        if titled {
            window.titlebarAppearsTransparent = true
            window.titleVisibility = .hidden
            window.toolbar = NSToolbar(identifier: "snapshot")
            window.toolbarStyle = .unified
        } else {
            window.isOpaque = false
            window.backgroundColor = .clear
        }
        window.contentView = view
        if live {
            view.frame = NSRect(origin: .zero, size: window.contentRect(forFrameRect: window.frame).size)
            if let url = sizes.compactMap(\.url).first { try showAndCapture(window, to: url) }
            return
        }
        window.orderFrontRegardless()
        defer { retire(window) }
        for (size, url) in sizes {
            let layoutPicture = layoutPage != nil && url?.lastPathComponent.hasPrefix("default-") == true
            window.setContentSize(size)
            view.frame = NSRect(origin: .zero, size: size)
            settle(view)
            // A size with no picture of its own may still be the one scrolled to its end (`words-snippets-<lang>.png`).
            if let url { try writeBitmap(of: view, to: url) }
            if layoutPicture, let page = layoutPage, let url {
                recordLayout(page, picture: url.lastPathComponent, dir: url.deletingLastPathComponent())
            }
            guard let end = scrolledToEnd, end.size == size else { continue }
            // The folds open for the page's end (WO-104), so what's in them is seen there; closed again after it.
            SnapshotFolds.shared.open = true
            settle(view)
            defer {
                SnapshotFolds.shared.open = false
                settle(view)
            }
            // The page's own scroll view: right of the sidebar, the largest one there that has more to show.
            if let scrollView = pageScrollView(in: view) {
                scroll(scrollView, toEnd: true)
                settle(view)
                try writeBitmap(of: view, to: end.url)
                scroll(scrollView, toEnd: false)
                settle(view)
            } else {
                // Captured anyway: check_snapshots.py then reports a picture no different from the first screen.
                print("\(end.url.lastPathComponent): no scroll view with more to show right of the sidebar")
                try writeBitmap(of: view, to: end.url)
            }
        }
    }

    /// Lays `view` out, lets the run loop turn, and lays it out again: a view that recounts from its measured width
    /// (the activity grid) settles then.
    private static func settle(_ view: NSView) {
        view.layoutSubtreeIfNeeded()
        RunLoop.main.run(until: Date().addingTimeInterval(0.4))
        view.layoutSubtreeIfNeeded()
    }

    private static func writeBitmap(of view: NSView, to url: URL) throws {
        guard let rep = view.bitmapImageRepForCachingDisplay(in: view.bounds) else {
            throw failure("No bitmap for \(url.lastPathComponent)")
        }
        view.cacheDisplay(in: view.bounds, to: rep)
        guard let data = rep.representation(using: .png, properties: [:]) else {
            throw failure("PNG encoding failed for \(url.lastPathComponent)")
        }
        try data.write(to: url)
        FitProbe.audit(picture: url.lastPathComponent, width: view.bounds.width, height: view.bounds.height)
        recordSidebar(in: view, picture: url.lastPathComponent, dir: url.deletingLastPathComponent())
    }

    /// sidebar.txt's lines (WO-103), "<picture>\t<lastRowBottom>\t<footerTop>", in points from the picture's top: the
    /// sidebar's last row (`SidebarProbe`) and its footer, its top, in each picture with a sidebar. A last
    /// row that isn't drawn (scrolled away, never laid out) is "none". check_snapshots.py fails a picture whose rows run
    /// under the footer.
    nonisolated(unsafe) private static var sidebarLines: [String] = []

    private static func recordSidebar(in root: NSView, picture: String, dir: URL) {
        var rows: [NSView] = [], footers: [NSView] = []
        func visit(_ view: NSView) {
            if let marker = view as? SidebarProbe.Marker, marker.window != nil {
                if marker.part == .lastRow { rows.append(marker) } else { footers.append(marker) }
            }
            view.subviews.forEach(visit)
        }
        visit(root)
        // From the picture's top, whichever way the root is drawn.
        func top(_ view: NSView) -> CGFloat {
            let frame = root.convert(view.bounds, from: view)
            return root.isFlipped ? frame.minY : root.bounds.height - frame.maxY
        }
        guard let footer = footers.first else { return }
        let bottom = rows.map { top($0) + $0.bounds.height }.max().map { String(Int($0.rounded())) } ?? "none"
        sidebarLines.append("\(picture)\t\(bottom)\t\(Int(top(footer).rounded()))")
        try? (sidebarLines.joined(separator: "\n") + "\n")
            .write(to: dir.appendingPathComponent("sidebar.txt"), atomically: true, encoding: .utf8)
    }

    /// The Settings page's scroll view in a snapshot of the sidebar beside the page: of the scroll views right of
    /// the sidebar (`from`, 200 pt in; any, in the live window's page pane alone) whose content is taller than what
    /// they show, the one that shows the most. A text editor inside the page is smaller than the page's own.
    private static func pageScrollView(in root: NSView, from minX: CGFloat = 200) -> NSScrollView? {
        var found: [NSScrollView] = []
        func visit(_ view: NSView) {
            if let scrollView = view as? NSScrollView { found.append(scrollView) }
            view.subviews.forEach(visit)
        }
        visit(root)
        return found
            .filter { scrollView in
                let frame = scrollView.convert(scrollView.bounds, to: root)
                guard frame.minX >= minX, let document = scrollView.documentView else { return false }
                return document.frame.height > scrollView.contentView.bounds.height + 1
            }
            .max { a, b in a.bounds.width * a.bounds.height < b.bounds.width * b.bounds.height }
    }

    /// Scrolls down the content by `distance` points, as far as the clip view allows. False when it was at the end.
    private static func scroll(_ scrollView: NSScrollView, down distance: CGFloat) -> Bool {
        let clip = scrollView.contentView
        guard let document = scrollView.documentView else { return false }
        let before = clip.bounds.origin
        var target = clip.bounds
        // A flipped document (SwiftUI's) goes down with y, an unflipped one against it.
        target.origin.y += document.isFlipped ? distance : -distance
        let origin = clip.constrainBoundsRect(target).origin
        guard origin != before else { return false }
        clip.setBoundsOrigin(origin)
        scrollView.reflectScrolledClipView(clip)
        return true
    }

    /// Scrolls to the end of the content (`toEnd`) or back to its top, as far as the clip view allows.
    private static func scroll(_ scrollView: NSScrollView, toEnd: Bool) {
        let clip = scrollView.contentView
        guard let document = scrollView.documentView else { return }
        var target = clip.bounds
        let far = document.frame.height + target.height
        // A flipped document (SwiftUI's) ends at its greatest y, an unflipped one at its least; the clip view keeps the
        // origin within the document and its insets.
        target.origin.y = document.isFlipped == toEnd ? far : -far
        clip.setBoundsOrigin(clip.constrainBoundsRect(target).origin)
        scrollView.reflectScrolledClipView(clip)
    }
}
