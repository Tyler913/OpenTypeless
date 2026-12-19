// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import AppKit
import Combine
import SwiftUI
import TypelessCore
import UniformTypeIdentifiers

// MARK: - General

struct GeneralPage: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject private var permissions = PermissionsMonitor.shared
    /// The microphones and the login item, read off the main thread (see `SystemStatus`). Not `@State` initialised
    /// from CoreAudio and the login-item service: that ran every time the page was rebuilt, on every click.
    @ObservedObject private var status = SystemStatus.shared
    @State private var launchError: String?
    @StateObject private var tester = MicrophoneTester()

    private var launchAtLogin: Bool { status.snapshot.launchAtLogin }
    private var launchNeedsApproval: Bool { status.snapshot.launchNeedsApproval }
    private var microphones: [Microphone] { status.snapshot.microphones }
    private var defaultMicrophone: Microphone? { status.snapshot.defaultMicrophone }

    var body: some View {
        // Round 11: a quiet sheet in two columns on a wide window (left: what dictation needs and where text goes; right:
        // how it behaves and the app itself), one column below `Sheet.twoColumnsFrom`, left first. About closes the page:
        // under the left column in two columns, after Updates in one (round 11a: it stood mid-page there).
        PageScaffold(page: .general, masthead: PageHue.subtitle(.general), wide: true) {
            SheetColumns {
                permissionsSection
                insertingSection
                microphoneSection
            } right: {
                recordingSection
                preferencesSection
                SettingsFileSection(settings: settings)
                UpdatesSection(settings: settings)
            } last: {
                AboutSection()
            }
        }
        .onAppear { status.setWatching(true) }
        .onDisappear {
            status.setWatching(false)
            tester.stop()
        }
    }

    /// The two permissions dictation needs, a row each: "✓ Allowed" when fine, "Needed for dictation" and Grant… when not.
    private var permissionsSection: some View {
        CardSection(title: L("权限", "Permissions")) {
            PermissionRow(title: L("麦克风", "Microphone"),
                          help: L("用来录下你的语音", "To record your voice"),
                          granted: permissions.microphoneGranted) {
                Permissions.requestMicrophone { _ in permissions.refresh() }
                if AVAuthorizationDenied.isDenied { Permissions.openMicrophoneSettings() }
            }
            CardDivider()
            PermissionRow(title: L("辅助功能", "Accessibility"),
                          help: L("用来监听快捷键，并把文字粘贴到光标处", "To listen for the shortcut and paste text at the cursor"),
                          granted: permissions.accessibilityGranted) {
                Permissions.promptAccessibility()
                Permissions.openAccessibilitySettings()
            }
        }
    }

    /// What happens to the text, then (on the right) what happens while you talk: one list of ten was a wall of switches.
    private var insertingSection: some View {
        CardSection(title: L("插入文字", "Inserting text")) {
            CardRow(icon: "doc.on.clipboard", title: L("恢复剪贴板", "Restore clipboard"),
                    help: L("插入文字后，把剪贴板恢复成原来的内容", "Put your previous clipboard back after inserting"),
                    isOn: $settings.restoreClipboard)
            CardDivider()
            CardRow(icon: "note.text", title: L("没有地方输入时存进草稿本", "Save to Scratchpad when there's nowhere to type"),
                    help: L("没有能输入文字的地方（比如没有选中输入框，或者已经切到别的应用）时，听写的文字照常复制到剪贴板，同时加进草稿本里当天的笔记。从菜单栏打开草稿本。",
                            "When a dictation has nowhere to go (no text field has focus, or you switched apps), it's copied to the clipboard as usual and also added to today's note in the Scratchpad. Open the Scratchpad from the menu bar."),
                    isOn: $settings.saveToScratchpad)
            CardDivider()
            CardRow(icon: "character.cursor.ibeam", title: L("贴合前后文", "Fit to surrounding text"),
                    subtitle: L("自动调整空格、大小写和标点", "Match spacing, capitals and punctuation"),
                    help: L("插入到已有文字中间时，按光标前后的文字补上缺的空格、把句中的首字母改成小写、去掉会提前结束句子的句号。读不到光标附近的文字时（比如密码框），按原样插入。",
                            "When you dictate into existing text, adds a missing space, lowercases a capital in mid-sentence and drops a full stop that would end the sentence early, going by the text around the cursor. Where that can't be read (a password field, some apps), the text goes in as it is."),
                    isOn: $settings.fitToSurroundingText)
            CardDivider()
            CardRow(icon: "return", title: L("插入后自动回车", "Press Return after inserting"),
                    help: L("文字粘贴进去后自动按一次回车，在聊天框或给 AI 写提示词时直接发送。文字只复制到剪贴板时不会按。",
                            "Presses Return once the text is pasted, so a chat message or AI prompt is sent right away. Not pressed when the text only goes to the clipboard."),
                    isOn: $settings.pressEnterAfterInsert)
            CardDivider()
            CardRow(icon: "paragraphsign", title: L("说“换行”另起一行", "Say “new line” for a line break"),
                    help: L("单独说“换行”或“新段落”（前后稍作停顿），会换成换行或空一行；其他语言的说法也可以，比如 new line、new paragraph。在一句话中间说到这些词时照原样保留；但在列举里单独说出（“空格，换行，制表符”）时也会变成换行。",
                            "Say “new line” or “new paragraph” on its own, with a short pause before and after, for a line break or a blank line; 换行 / 新段落 and the other languages’ words work too. Said within a sentence, the words stay as they are; said on their own in a list (“spaces, new line, tabs”), they become a break too."),
                    isOn: $settings.spokenLayoutCommands)
        }
    }

    private var recordingSection: some View {
        CardSection(title: L("录音时", "While recording")) {
            CardRow(icon: "speaker.wave.2", title: L("提示音", "Sounds"),
                    help: L("开始和结束录音时播放轻提示音", "Soft chime when recording starts and stops"),
                    isOn: $settings.playSounds)
            CardDivider()
            CardRow(icon: "speaker.slash", title: L("录音时静音", "Mute audio while recording"),
                    help: L("录音期间把扬声器静音，音乐和视频不会打扰你说话，结束后自动恢复。",
                            "Mutes your speakers while you're recording, so music or a video doesn't get in the way, and turns them back on when you stop."),
                    isOn: $settings.muteWhileRecording)
            CardDivider()
            CardRow(icon: "eye", title: L("实时预览（测试版）", "Live preview (beta)"),
                    subtitle: L("说话时在录音条里显示识别到的文字", "Show words in the capsule as you speak"),
                    help: L("说话时在录音条上方显示识别到的文字，由这台 Mac 本地识别。只是预览：插入的文字仍然来自语音转文字服务商。第一次使用会下载对应语言的语音模型。",
                            "Shows what you're saying above the capsule as you talk, recognised on this Mac. Only a preview: the inserted text still comes from your speech-to-text provider. The first time, macOS downloads a speech model for your language."),
                    isOn: $settings.livePreview)
            CardDivider()
            // Where the capsule sits, as a pop-up of its three places (round 11; round 9 drew them as pictures).
            CardRow(icon: "rectangle.bottomthird.inset.filled", title: L("录音条位置", "Capsule position"),
                    help: L("录音条显示在你正在用的窗口所在的屏幕上。选「光标附近」时，它出现在正在输入的那一行下方（下方放不下就在上方），不会挡住这一行；读不到光标位置的应用里显示在屏幕底部。",
                            "The capsule shows on the screen of the window you're working in. Near the text cursor puts it just below the line you're typing in (above it when there's no room below), never over it; in apps that don't say where the cursor is, it shows at the bottom of the screen.")) {
                SheetPopUp(title: L("录音条位置", "Capsule position"), selection: $settings.hudPosition,
                           value: settings.hudPosition.title) {
                    ForEach(HUDPosition.allCases, id: \.self) { Text($0.title).tag($0) }
                }
            }
            CardDivider()
            CardRow(icon: "timer", title: L("单次最长录音", "Maximum recording"),
                    help: L("到时间会自动结束并处理", "Stops and processes automatically at the limit")) {
                SheetNumberField(title: L("单次最长录音", "Maximum recording"), value: $settings.maxRecordingMinutes,
                                 range: 1...60, unit: L("分钟", "min"))
            }
        }
    }

    private var microphoneSection: some View {
        CardSection(title: L("麦克风", "Microphone"), footer: microphoneFooter) {
            // "System default" alone in the menu (round-9 judge: with the device's name after it, it was cut off), and
            // the device it stands for under the row's title.
            CardRow(icon: "mic", title: L("输入设备", "Input device"),
                    subtitle: defaultMicrophoneLine,
                    help: L("有的电脑默认用的是虚拟麦克风，可以在这里选真正的麦克风",
                            "Some Macs default to a virtual device; pick your real microphone here")) {
                SheetPopUp(title: L("输入设备", "Input device"), selection: $settings.microphoneUID,
                           value: microphoneValue) {
                    Text(L("跟随系统", "System default")).tag("")
                    ForEach(microphones) { Text($0.label).tag($0.uid) }
                    if !settings.microphoneUID.isEmpty, !microphones.contains(where: { $0.uid == settings.microphoneUID }) {
                        // Until the first read is in, the chosen one isn't known to be missing.
                        Text(status.isLoaded ? L("未连接的设备", "Disconnected device") : "").tag(settings.microphoneUID)
                    }
                }
            }
            CardDivider()
            CardRow(icon: "waveform", title: L("测试麦克风", "Test microphone"),
                    subtitle: tester.isRunning ? L("说几句话，音量条应该随你的声音起伏", "Say something: the bar should rise and fall with your voice") : nil) {
                HStack(spacing: Sheet.controlGap) {
                    // Always in the row (round-9 judge), flat at rest, so the row shows what Test does before it's
                    // pressed; it moves only while testing.
                    LevelMeter(level: tester.isRunning ? tester.level : 0, peak: tester.isRunning ? tester.peak : 0)
                        .frame(width: Space.xxxl * 2)
                        .accessibilityHidden(!tester.isRunning)
                    Button(tester.isRunning ? L("停止", "Stop") : L("测试", "Test")) {
                        if tester.isRunning { tester.stop() } else { tester.start(deviceUID: selectedMicrophoneUID) }
                    }
                }
            }
            CardDivider()
            CardRow(icon: "bolt", title: L("预热麦克风", "Keep microphone ready"),
                    subtitle: L("录音开始得更快", "Starts recording faster"),
                    help: L("按下快捷键立刻开始录音，并带上按键前的一小段，第一个字不会被吞掉（AirPods 这类耳机尤其明显）。麦克风会一直开着，蓝牙耳机会切到通话模式，音乐音质会下降。",
                            "Recording starts the instant you press the key and includes the moment before it, so the first word isn't clipped (noticeable with AirPods). The microphone stays on, and Bluetooth headphones switch to call mode, which lowers music quality."),
                    isOn: $settings.keepMicrophoneWarm)
        }
        .onChange(of: settings.microphoneUID) {
            if tester.isRunning { tester.start(deviceUID: selectedMicrophoneUID) }
        }
    }

    private var preferencesSection: some View {
        CardSection(title: L("偏好", "Preferences"), footer: launchFooter) {
            CardRow(icon: "globe", title: L("界面语言", "Language")) {
                SheetPopUp(title: L("界面语言", "Language"), selection: $settings.appLanguage, value: languageValue) {
                    Text(L("跟随系统", "System")).tag(AppLanguage.system)
                    ForEach(AppLanguage.supported) { language in
                        Text(language.nativeName).tag(language)
                    }
                }
            }
            CardDivider()
            CardRow(icon: "power", title: L("登录时自动启动", "Open at login"),
                    help: L("开机后在菜单栏待命", "Waits in the menu bar after you log in"),
                    isOn: Binding(
                        get: { launchAtLogin },
                        set: { newValue in
                            // Registering asks the background-task service, which can take a while: not on the main thread.
                            status.assumeLaunchAtLogin(newValue)
                            Task {
                                let failure = await Task.detached(priority: .userInitiated) { () -> String? in
                                    do {
                                        try LaunchAtLogin.set(newValue)
                                        return nil
                                    } catch {
                                        return error.localizedDescription
                                    }
                                }.value
                                launchError = failure
                                status.launchAtLoginChanged()
                            }
                        }
                    ))
            if launchAtLogin {
                CardDivider()
                CardRow(icon: "house", title: L("自动启动时打开主页", "Show Home when opened at login"),
                        help: L("关闭时开机后只在菜单栏待命；手动打开应用总会显示主页",
                                "Off: it waits in the menu bar after you log in. Opening the app yourself always shows Home"),
                        isOn: $settings.showHomeAtLogin)
            }
            CardDivider()
            CardRow(icon: "gauge.with.dots.needle.67percent", title: L("你的打字速度", "Your typing speed"),
                    subtitle: L("用来计算节省的时间", "Used to work out time saved"),
                    help: L("用来计算节省的时间（默认每分钟 100 字）", "Used to work out the time saved (100 wpm by default)") + "\n\n"
                        + L("「节省的时间」= 按这个速度打出同样的字所需的时间 − 一次听写的全部用时：先说话，再等文字出来。",
                            "“Time saved” is how long typing the same words at this speed would take, minus the whole time a dictation took: speaking, then waiting for the text.")) {
                SheetNumberField(title: L("你的打字速度", "Your typing speed"), value: $settings.typingWordsPerMinute,
                                 range: 10...300, step: 5, unit: L("字/分钟", "wpm"))
            }
        }
    }

    /// The input device's pop-up shows: "System default", the chosen microphone's name, or that it isn't connected.
    private var microphoneValue: String {
        if settings.microphoneUID.isEmpty { return L("跟随系统", "System default") }
        if let chosen = microphones.first(where: { $0.uid == settings.microphoneUID }) { return chosen.label }
        return status.isLoaded ? L("未连接的设备", "Disconnected device") : ""
    }

    /// The language pop-up shows: "System (English)" while it follows the system, else the language's own name.
    private var languageValue: String {
        settings.appLanguage == .system
            ? L("跟随系统", "System") + " (" + AppLanguage.resolved.nativeName + ")"
            : settings.appLanguage.nativeName
    }

    private var selectedMicrophoneUID: String? { settings.microphoneUID.isEmpty ? nil : settings.microphoneUID }

    /// With "System default" picked, the microphone that is now (Windows: `GeneralPage.RefreshInputSubtitle`).
    private var defaultMicrophoneLine: String? {
        guard settings.microphoneUID.isEmpty, let name = defaultMicrophone?.name else { return nil }
        return L("当前：\(name)", "Now: \(name)")
    }

    private var microphoneFooter: String? {
        if let error = tester.error { return error }
        guard status.isLoaded else { return nil }
        guard !settings.microphoneUID.isEmpty else {
            return defaultMicrophone?.isVirtual == true
                ? L("系统默认的输入是虚拟设备，如果听写没有声音，请在上面选择真正的麦克风。",
                    "The system default input is a virtual device. If dictations come out empty, pick your real microphone above.")
                : nil
        }
        guard let chosen = microphones.first(where: { $0.uid == settings.microphoneUID }) else {
            return L("选中的麦克风没有连接，暂时使用系统默认输入。", "The chosen microphone isn't connected, so the system default is used until it's back.")
        }
        return chosen.isVirtual
            ? L("这是虚拟设备，如果听写没有声音，请换成真正的麦克风。", "This is a virtual device. If dictations come out empty, pick a real microphone.")
            : nil
    }

    private var launchFooter: String? {
        if let launchError { return L("无法修改：", "Couldn't change it: ") + launchError }
        if launchNeedsApproval {
            return L("需要在「系统设置 → 通用 → 登录项」中允许 OpenTypeless。",
                     "Allow OpenTypeless in System Settings → General → Login Items.")
        }
        return nil
    }
}


/// The update status and the one action that fits it beside the automatic-check switch, what's new when there is an
/// update, and diagnostics.
private struct UpdatesSection: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var updater = Updater.shared
    @ObservedObject var diagnostics = DiagnosticsState.shared

    var body: some View {
        CardSection(title: L("更新", "Updates"), footer: footer) {
            // The status ("Last checked 14:32", "Version 2.16 is available") under the switch's title; the action that
            // fits it (Check now, Download…, Restart to update) before the switch.
            CardRow(icon: "arrow.triangle.2.circlepath", title: L("自动检查更新", "Check automatically"), subtitle: status,
                    help: L("每天一次，在后台下载，由你决定何时安装", "Once a day. Downloads in the background; installs when you choose")) {
                HStack(spacing: Sheet.controlGap) {
                    action
                    RowSwitch(title: L("自动检查更新", "Check automatically"), isOn: $settings.autoCheckUpdates)
                }
            }
            if let update = updater.update {
                CardDivider()
                CardRow(icon: "newspaper", title: L("\(update.version) 更新内容", "What’s new in \(update.version)"),
                        subtitle: update.notes.isEmpty ? nil : String(update.notes.prefix(280))) {
                    HStack(spacing: Sheet.controlGap) {
                        if updater.canSkip {
                            Button(L("跳过此版本", "Skip this version")) { updater.skipUpdate() }
                                .buttonStyle(SheetLinkButtonStyle())
                        }
                        Button(L("发布说明", "Release notes")) { NSWorkspace.shared.open(update.pageURL) }
                    }
                }
            }
            CardDivider()
            CardRow(icon: "waveform.path.ecg", title: L("诊断信息", "Diagnostics"),
                    help: L("设置、最近听写的耗时和应用日志，不含听写内容和密钥。可以粘贴到问题报告里",
                            "Settings, recent timings and the app’s log, with no dictated text and no keys. Paste it into a bug report")) {
                HStack(spacing: Sheet.controlGap) {
                    Button(L("显示日志", "Show log")) { diagnostics.showLog() }
                        .buttonStyle(SheetLinkButtonStyle(style: .body))
                    Button(L("复制诊断信息", "Copy diagnostics")) { diagnostics.copyReport() }
                }
                .fixedSize()
            }
        }
        .onAppear { diagnostics.refresh() }
    }

    /// Why an update must be installed by hand, and whether the app quit unexpectedly last time (until it's reported).
    private var footer: String? {
        let lines = [updater.manualReason,
                     diagnostics.uncleanExit.map { L("OpenTypeless 意外退出：\($0.shortStamp)", "OpenTypeless quit unexpectedly: \($0.shortStamp)") }]
            .compactMap { $0 }
        return lines.isEmpty ? nil : lines.joined(separator: "\n")
    }

    private var status: String {
        let version = updater.update?.version.description ?? ""
        switch updater.phase {
        case .idle:
            if updater.isDevelopmentBuild { return L("开发版本不会检查更新", "Development builds don’t check for updates") }
            return updater.lastChecked.map { L("上次检查：", "Last checked ") + $0.shortStamp } ?? L("还没有检查过", "Not checked yet")
        case .checking: return L("正在检查…", "Checking…")
        case .upToDate: return L("已是最新版本", "You’re up to date")
        case .available: return L("有新版本 \(version)", "Version \(version) is available")
        case let .downloading(progress): return L("正在下载 \(version)… \(Int(progress * 100))%", "Downloading \(version)… \(Int(progress * 100))%")
        case .ready:
            return updater.installPending
                ? L("这次听写结束后自动重启并更新", "Restarts to update when this dictation finishes")
                : L("\(version) 已下载，重启即可完成更新", "\(version) is downloaded. Restart to finish updating")
        case .installing: return L("正在重启…", "Restarting…")
        case let .failed(message): return message
        }
    }

    @ViewBuilder private var action: some View {
        switch updater.phase {
        case .checking, .downloading, .installing:
            ProgressView().controlSize(.small)
        case .ready:
            Button(L("重启并更新", "Restart to update")) { updater.installAndRelaunch() }
                .buttonStyle(SheetButtonStyle(prominent: true))
                .disabled(updater.installPending)
        case .available:
            if let update = updater.update {
                Button(L("前往下载…", "Download…")) { NSWorkspace.shared.open(update.pageURL) }
            }
        case .idle, .upToDate, .failed:
            if !updater.isDevelopmentBuild {
                Button(L("检查更新", "Check now")) { updater.checkNow() }
                    .buttonStyle(SheetLinkButtonStyle(style: .body))
            }
        }
    }
}

/// Where the app comes from (WO-24), closing General: one row, the app's name and version, its licence under it, and
/// under that the repository, every release and where to report a problem as text links (round 11a: at the row's end
/// they were cut off in a column, "Report an iss…"). Each link keeps its title as the settings search knows it and lights
/// for a landing on it; what each opens is in its tooltip. The addresses are `ProjectLinks`'.
private struct AboutSection: View {
    @ObservedObject private var updater = Updater.shared

    var body: some View {
        CardSection(title: L("关于", "About")) {
            VStack(alignment: .leading, spacing: 0) {
                Text("OpenTypeless \(updater.currentVersionText)")
                    .textStyle(.body)
                    .foregroundStyle(Sheet.primary)
                Text(UiLines.openSourceLicence)
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                HStack(spacing: Space.l) {
                    AboutLink(title: L("项目主页", "Project page"),
                              help: L("开源，MIT 许可证", "Open source, MIT licence"),
                              action: L("打开项目主页", "Open the project page"),
                              url: ProjectLinks.repository)
                    AboutLink(title: L("所有版本", "All releases"),
                              help: L("每个版本及其改动", "Every version and what changed"),
                              action: L("打开所有版本", "Open all releases"),
                              url: ProjectLinks.releases)
                    AboutLink(title: L("报告问题", "Report an issue"),
                              help: L("先在「更新」里复制诊断信息", "Copy diagnostics first, under Updates"),
                              action: L("报告问题", "Report an issue"),
                              url: ProjectLinks.newIssue)
                }
                .fixedSize()
            }
            .frame(maxWidth: .infinity, minHeight: RowMetrics.sheetMinHeight, alignment: .leading)
            .padding(.vertical, RowMetrics.sheetVerticalPadding)
            .accessibilityElement(children: .contain)
        }
    }
}

/// One of About's links: its title as a text link that opens `url` in the browser, `help` and what it does in its
/// tooltip and for VoiceOver. A landing on its title (settings search: About › Project page) lights it as it lights a
/// row, and scrolls to it.
private struct AboutLink: View {
    let title: String
    let help: String
    let action: String
    let url: URL
    @Environment(\.settingsLanding) private var landing
    @Environment(\.landingSection) private var section

    private var landsHere: Bool { landing?.anchor.row == title && landing?.anchor.section == section }

    var body: some View {
        Button(title) { NSWorkspace.shared.open(url) }
            .buttonStyle(SheetLinkButtonStyle())
            .help(action + " · " + help)
            .accessibilityHint(help)
            .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))
    }
}

/// A permission as a plain row (round 11): its title, and at its end "✓ Allowed" in the secondary colour when granted
/// (fine is the resting state), or a warning dot, "Needed for dictation" and Grant… when not. The full why is behind the
/// row's "?". A landing on it (settings search, Home's setup issues) lights it as any row.
private struct PermissionRow: View {
    let title: String
    let help: String
    let granted: Bool
    let grant: () -> Void

    var body: some View {
        CardRow(icon: granted ? "checkmark.circle" : "exclamationmark.circle", title: title, help: help) {
            if granted {
                SheetStatus(text: L("已允许", "Allowed"))
            } else {
                HStack(spacing: Sheet.controlGap) {
                    HStack(spacing: Space.s) {
                        Circle().fill(Brand.warning).frame(width: 6, height: 6).accessibilityHidden(true)
                        Text(L("听写需要它", "Needed for dictation"))
                            .textStyle(.body)
                            .foregroundStyle(Sheet.secondary)
                            .lineLimit(1)
                    }
                    .accessibilityElement(children: .combine)
                    Button(L("授权…", "Grant…"), action: grant)
                }
            }
        }
    }
}

private enum AVAuthorizationDenied {
    static var isDenied: Bool { !Permissions.microphoneGranted && Permissions.microphoneAsked }
}
