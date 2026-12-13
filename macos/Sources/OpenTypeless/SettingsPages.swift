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
        PageScaffold(page: .general) {
            CardSection(title: L("权限", "Permissions")) {
                CardRow(icon: "mic", title: L("麦克风", "Microphone"), help: L("用来录下你的语音", "To record your voice")) {
                    PermissionControl(granted: permissions.microphoneGranted) {
                        Permissions.requestMicrophone { _ in permissions.refresh() }
                        if AVAuthorizationDenied.isDenied { Permissions.openMicrophoneSettings() }
                    }
                }
                CardDivider()
                CardRow(icon: "accessibility", title: L("辅助功能", "Accessibility"),
                        help: L("用来监听快捷键，并把文字粘贴到光标处", "To listen for the shortcut and paste text at the cursor")) {
                    PermissionControl(granted: permissions.accessibilityGranted) {
                        Permissions.promptAccessibility()
                        Permissions.openAccessibilitySettings()
                    }
                }
            }

            // What happens to the text, then what happens while you talk: one list of ten was a wall of switches.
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
                CardRow(icon: "textformat", title: L("贴合前后文", "Fit to surrounding text"),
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
                        help: L("说话时在录音条上方显示识别到的文字，由这台 Mac 本地识别。只是预览：插入的文字仍然来自语音转文字服务商。第一次使用会下载对应语言的语音模型。",
                                "Shows what you're saying above the capsule as you talk, recognised on this Mac. Only a preview: the inserted text still comes from your speech-to-text provider. The first time, macOS downloads a speech model for your language."),
                        isOn: $settings.livePreview)
                CardDivider()
                CardRow(icon: "rectangle.bottomthird.inset.filled", title: L("录音条位置", "Capsule position"),
                        help: L("录音条显示在你正在用的窗口所在的屏幕上。选「光标附近」时，它出现在正在输入的那一行下方（下方放不下就在上方），不会挡住这一行；读不到光标位置的应用里显示在屏幕底部。",
                                "The capsule shows on the screen of the window you're working in. Near the text cursor puts it just below the line you're typing in (above it when there's no room below), never over it; in apps that don't say where the cursor is, it shows at the bottom of the screen.")) {
                    Picker(L("录音条位置", "Capsule position"), selection: $settings.hudPosition) {
                        ForEach(HUDPosition.allCases, id: \.self) { position in
                            Text(position.title).tag(position)
                        }
                    }
                    .labelsHidden()
                    .fixedSize()
                }
                CardDivider()
                CardRow(icon: "timer", title: L("单次最长录音", "Maximum recording"),
                        help: L("到时间会自动结束并处理", "Stops and processes automatically at the limit")) {
                    ValueStepper(text: L("\(settings.maxRecordingMinutes) 分钟", "\(settings.maxRecordingMinutes) min"),
                                 value: $settings.maxRecordingMinutes, range: 1...60)
                }
            }

            CardSection(title: L("麦克风", "Microphone"), footer: microphoneFooter) {
                CardRow(icon: "mic", title: L("输入设备", "Input device"),
                        help: L("有的电脑默认用的是虚拟麦克风，可以在这里选真正的麦克风",
                                "Some Macs default to a virtual device; pick your real microphone here")) {
                    Picker(L("输入设备", "Input device"), selection: $settings.microphoneUID) {
                        Text(L("跟随系统", "System default") + (defaultMicrophone.map { L("（\($0.name)）", " (\($0.name))") } ?? "")).tag("")
                        ForEach(microphones) { Text($0.label).tag($0.uid) }
                        if !settings.microphoneUID.isEmpty, !microphones.contains(where: { $0.uid == settings.microphoneUID }) {
                            // Until the first read is in, the chosen one isn't known to be missing.
                            Text(status.isLoaded ? L("未连接的设备", "Disconnected device") : "").tag(settings.microphoneUID)
                        }
                    }
                    .labelsHidden()
                    .frame(maxWidth: 240)
                }
                CardDivider()
                CardRow(icon: "waveform", title: L("测试麦克风", "Test microphone"),
                        subtitle: tester.isRunning ? L("说几句话，音量条应该随你的声音起伏", "Say something: the bar should rise and fall with your voice") : nil) {
                    HStack(spacing: Space.s) {
                        if tester.isRunning { LevelMeter(level: tester.level, peak: tester.peak).frame(width: 130) }
                        Button(tester.isRunning ? L("停止", "Stop") : L("测试", "Test")) {
                            if tester.isRunning { tester.stop() } else { tester.start(deviceUID: selectedMicrophoneUID) }
                        }
                        .rowButton()
                    }
                }
                CardDivider()
                CardRow(icon: "bolt", title: L("预热麦克风", "Keep microphone ready"),
                        help: L("按下快捷键立刻开始录音，并带上按键前的一小段，第一个字不会被吞掉（AirPods 这类耳机尤其明显）。麦克风会一直开着，蓝牙耳机会切到通话模式，音乐音质会下降。",
                                "Recording starts the instant you press the key and includes the moment before it, so the first word isn't clipped (noticeable with AirPods). The microphone stays on, and Bluetooth headphones switch to call mode, which lowers music quality."),
                        isOn: $settings.keepMicrophoneWarm)
            }
            .onChange(of: settings.microphoneUID) {
                if tester.isRunning { tester.start(deviceUID: selectedMicrophoneUID) }
            }

            CardSection(title: L("偏好", "Preferences"), footer: launchFooter) {
                CardRow(icon: "globe", title: L("界面语言", "Language")) {
                    Picker(L("界面语言", "Language"), selection: $settings.appLanguage) {
                        Text(L("跟随系统", "System")).tag(AppLanguage.system)
                        ForEach(AppLanguage.supported) { language in
                            Text(language.nativeName).tag(language)
                        }
                    }
                    .labelsHidden()
                    .fixedSize()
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
                        help: L("用来计算节省的时间（默认每分钟 100 字）", "Used to work out the time saved (100 wpm by default)") + "\n\n"
                            + L("「节省的时间」= 按这个速度打出同样的字所需的时间 − 一次听写的全部用时：先说话，再等文字出来。",
                                "“Time saved” is how long typing the same words at this speed would take, minus the whole time a dictation took: speaking, then waiting for the text.")) {
                    ValueStepper(text: L("\(settings.typingWordsPerMinute) 字/分钟", "\(settings.typingWordsPerMinute) wpm"),
                                 value: $settings.typingWordsPerMinute, range: 10...300, step: 5)
                }
            }

            SettingsFileSection(settings: settings)

            UpdatesSection(settings: settings)

            AboutSection()
        }
        .onAppear { status.setWatching(true) }
        .onDisappear {
            status.setWatching(false)
            tester.stop()
        }
    }

    private var selectedMicrophoneUID: String? { settings.microphoneUID.isEmpty ? nil : settings.microphoneUID }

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

/// Current version, update status and the one action that fits it, the automatic-check switch, and diagnostics.
private struct UpdatesSection: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var updater = Updater.shared
    @ObservedObject var diagnostics = DiagnosticsState.shared

    var body: some View {
        CardSection(title: L("更新", "Updates"), footer: footer) {
            CardRow(icon: "arrow.down.circle", title: "OpenTypeless \(updater.currentVersionText)", subtitle: status) {
                action
            }
            if let update = updater.update {
                CardDivider()
                CardRow(icon: "newspaper", title: L("\(update.version) 更新内容", "What’s new in \(update.version)"),
                        subtitle: update.notes.isEmpty ? nil : String(update.notes.prefix(280))) {
                    HStack(spacing: Space.s) {
                        if updater.canSkip {
                            Button(L("跳过此版本", "Skip this version")) { updater.skipUpdate() }.rowButton()
                        }
                        Button(L("发布说明", "Release notes")) { NSWorkspace.shared.open(update.pageURL) }.rowButton()
                    }
                }
            }
            CardDivider()
            CardRow(icon: "arrow.triangle.2.circlepath", title: L("自动检查更新", "Check automatically"),
                    help: L("每天一次，在后台下载，由你决定何时安装", "Once a day. Downloads in the background; installs when you choose"),
                    isOn: $settings.autoCheckUpdates)
            CardDivider()
            CardRow(icon: "waveform.path.ecg", title: L("诊断信息", "Diagnostics"),
                    help: L("设置、最近听写的耗时和应用日志，不含听写内容和密钥。可以粘贴到问题报告里",
                            "Settings, recent timings and the app’s log, with no dictated text and no keys. Paste it into a bug report")) {
                HStack(spacing: Space.s) {
                    Button(L("显示日志", "Show log")) { diagnostics.showLog() }
                        .rowButton()
                        .buttonStyle(.borderless)
                        .foregroundStyle(.secondary)
                    Button(L("复制诊断信息", "Copy diagnostics")) { diagnostics.copyReport() }.rowButton()
                }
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
                .rowButton()
                .buttonStyle(.borderedProminent)
                .disabled(updater.installPending)
        case .available:
            if let update = updater.update {
                Button(L("前往下载…", "Download…")) { NSWorkspace.shared.open(update.pageURL) }.rowButton()
            }
        case .idle, .upToDate, .failed:
            if !updater.isDevelopmentBuild {
                Button(L("检查更新", "Check now")) { updater.checkNow() }.rowButton()
            }
        }
    }
}

/// Where the app comes from (WO-24), last on General as in settings-window apps: the repository and its licence, every
/// release, and where to report a problem. The addresses are `ProjectLinks`'.
private struct AboutSection: View {
    var body: some View {
        CardSection(title: L("关于", "About")) {
            AboutRow(icon: "chevron.left.forwardslash.chevron.right", title: L("项目主页", "Project page"),
                     help: L("开源，MIT 许可证", "Open source, MIT licence"),
                     action: L("打开项目主页", "Open the project page"),
                     url: ProjectLinks.repository)
            CardDivider()
            AboutRow(icon: "list.bullet", title: L("所有版本", "All releases"),
                     help: L("每个版本及其改动", "Every version and what changed"),
                     action: L("打开所有版本", "Open all releases"),
                     url: ProjectLinks.releases)
            CardDivider()
            AboutRow(icon: "exclamationmark.bubble", title: L("报告问题", "Report an issue"),
                     help: L("先在「更新」里复制诊断信息", "Copy diagnostics first, under Updates"),
                     action: L("报告问题", "Report an issue"),
                     url: ProjectLinks.newIssue)
        }
    }
}

/// A row of About: what the page is, a word about it behind the row's "?" (WO-32: the title says enough on its own),
/// and an icon-only button that opens it in the browser, named (and with a tooltip saying) what it does.
private struct AboutRow: View {
    let icon: String
    let title: String
    let help: String
    let action: String
    let url: URL

    var body: some View {
        CardRow(icon: icon, title: title, help: help) {
            Button { NSWorkspace.shared.open(url) } label: {
                Image(systemName: "arrow.up.right.square").frame(width: IconSize.medium)
            }
            // Bordered, as the links' copy buttons: a bare glyph read as decoration, not a button.
            .buttonStyle(.bordered)
            .rowButton()
            .help(action)
            .accessibilityLabel(action)
        }
    }
}

/// A number and the stepper that changes it, side by side (a form would otherwise put the number at the row's start).
private struct ValueStepper: View {
    let text: String
    @Binding var value: Int
    let range: ClosedRange<Int>
    var step = 1

    var body: some View {
        HStack(spacing: Space.xs) {
            Text(text).monospacedDigit()
            Stepper(text, value: $value, in: range, step: step).labelsHidden()
        }
        .fixedSize()
    }
}

private enum AVAuthorizationDenied {
    static var isDenied: Bool { !Permissions.microphoneGranted && Permissions.microphoneAsked }
}

private struct PermissionControl: View {
    let granted: Bool
    let action: () -> Void

    /// Granted: a quiet "Allowed" with a check, in the secondary colour (no green: fine is the resting state), so the row
    /// never looks as if its control failed to load. Missing: the button that asks for it.
    var body: some View {
        if granted {
            HStack(spacing: Space.xs) {
                Image(systemName: "checkmark.circle")
                    .font(.icon(IconSize.regular))
                    .accessibilityHidden(true)
                Text(L("已允许", "Allowed")).textStyle(.body)
            }
            .foregroundStyle(.secondary)
            .fixedSize()
            .accessibilityElement(children: .combine)
        } else {
            Button(L("授权…", "Grant…"), action: action).rowButton()
        }
    }
}

// MARK: - Shortcut

/// Records a new hotkey from the settings window. Local event monitors run on the main thread.
final class HotkeyRecorder: ObservableObject {
    @Published var isRecording = false
    @Published var message: String?
    var onRecorded: ((Hotkey) -> Void)?
    /// False for an action's shortcut, which fires as its keys go down: a modifier on its own would fire with every
    /// other shortcut that uses it.
    var allowsModifierOnly = true

    private var monitor: Any?
    private var observers: [NSObjectProtocol] = []
    private var pendingModifier: Int64?
    private var sawKeyDown = false

    func start() {
        guard !isRecording else { return }
        isRecording = true
        message = nil
        pendingModifier = nil
        HotkeyMonitor.shared.isSuspended = true
        monitor = NSEvent.addLocalMonitorForEvents(matching: [.keyDown, .flagsChanged]) { [weak self] event in
            self?.handle(event) ?? event
        }
        // The dictation shortcut is off while recording, so recording mustn't outlive the settings window (whose page
        // also stops it on disappearing), nor go on while another app is in front, where no key would ever reach it.
        let center = NotificationCenter.default
        observers = [center.addObserver(forName: NSApplication.didResignActiveNotification, object: nil, queue: .main) { [weak self] _ in
            self?.stop()
        }]
        if let window = NSApp.keyWindow {
            observers.append(center.addObserver(forName: NSWindow.willCloseNotification, object: window, queue: .main) { [weak self] _ in
                self?.stop()
            })
        }
    }

    func stop() {
        // A page has two recorders (the dictation hotkey's, the actions'): stopping the idle one mustn't switch the
        // dictation shortcut back on while the other is recording.
        guard isRecording else { return }
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = nil
        observers.forEach(NotificationCenter.default.removeObserver)
        observers = []
        isRecording = false
        HotkeyMonitor.shared.isSuspended = false
    }

    private static func nsFlag(for keyCode: Int64) -> NSEvent.ModifierFlags {
        switch keyCode {
        case 54, 55: return .command
        case 58, 61: return .option
        case 59, 62: return .control
        case 56, 60: return .shift
        case 63: return .function
        default: return []
        }
    }

    private func handle(_ event: NSEvent) -> NSEvent? {
        let code = Int64(event.keyCode)
        if event.type == .flagsChanged {
            guard Hotkey.modifierKeys[code] != nil else { return nil }
            if event.modifierFlags.contains(Self.nsFlag(for: code)) {
                pendingModifier = code
                sawKeyDown = false
            } else if pendingModifier == code, !sawKeyDown {
                if allowsModifierOnly {
                    finish(Hotkey(keyCode: code, isModifierOnly: true))
                } else {
                    message = ShortcutConflict.modifierOnly.message
                }
            }
            return nil
        }

        sawKeyDown = true
        let mods = event.modifierFlags.intersection([.command, .option, .control, .shift])
        if code == 53, mods.isEmpty { stop(); return nil }
        if mods.isEmpty, Hotkey.functionKeys[code] == nil {
            message = allowsModifierOnly
                ? L("单独的字母键会影响正常打字，请搭配 ⌃ ⌥ ⇧ ⌘ 使用，或者只按一个修饰键 / F1–F20。",
                    "A plain key would break normal typing — combine it with ⌃ ⌥ ⇧ ⌘, or press a single modifier / F1–F20.")
                : L("单独的字母键会影响正常打字，请搭配 ⌃ ⌥ ⇧ ⌘ 使用，或者用 F1–F20。",
                    "A plain key would break normal typing — combine it with ⌃ ⌥ ⇧ ⌘, or use F1–F20.")
            return nil
        }
        var flags: CGEventFlags = []
        if mods.contains(.command) { flags.insert(.maskCommand) }
        if mods.contains(.option) { flags.insert(.maskAlternate) }
        if mods.contains(.control) { flags.insert(.maskControl) }
        if mods.contains(.shift) { flags.insert(.maskShift) }
        finish(Hotkey(keyCode: code, modifiers: flags.rawValue, isModifierOnly: false,
                      keyLabel: Hotkey.label(forKeyCode: code, characters: event.charactersIgnoringModifiers)))
        return nil
    }

    private func finish(_ hotkey: Hotkey) {
        stop()
        onRecorded?(hotkey)
    }
}

struct ShortcutPage: View {
    @ObservedObject var settings: AppSettings
    @StateObject private var recorder = HotkeyRecorder()
    /// Records the actions' shortcuts; `recordingAction` says whose.
    @StateObject private var actionRecorder = HotkeyRecorder()
    @State private var recordingAction: ShortcutAction?

    /// A warning when the dictation hotkey takes the send key's presses (see `SendKey.isTaken`).
    private var sendKeyWarning: String? {
        let hotkey = settings.hotkey
        guard settings.sendKey.isTaken(byHotkeyKey: hotkey.keyCode, isModifierOnly: hotkey.isModifierOnly, codes: SendKey.codes) else {
            return nil
        }
        return L("听写快捷键也用到了这个键，录音时会先被当作听写快捷键，发送键就不起作用了。请换一个发送键或快捷键。",
                 "Your dictation shortcut uses this key too, and while recording it's read as the shortcut first, so the send key won't work. Pick another send key or shortcut.")
    }

    /// How the shortcut works, and what it can be.
    private var hotkeyHelp: String {
        [L("按住快捷键说话，松开后自动整理并插入到光标处", "Hold the shortcut while you speak; release to clean up and insert"),
         L("轻点一下：免手持", "Tap once: hands-free") + "\n" + L("适合长段口述，说完再按一次结束", "For long dictation — press again when done"),
         L("Esc 取消", "Esc to cancel") + "\n" + L("录音或处理过程中随时取消", "Cancel any time while recording or processing"),
         L("可以是单个修饰键（如 Fn、右 ⌘），也可以是组合键（如 ⌥ Space、F5）", "A single modifier (Fn, right ⌘…) or a combination (⌥ Space, F5…)")]
            .joined(separator: "\n\n")
    }

    var body: some View {
        let hotkey = settings.hotkey
        PageScaffold(page: .shortcut) {
            CardSection(title: L("听写快捷键", "Dictation shortcut"), help: hotkeyHelp) {
                HStack(spacing: Space.m) {
                    if recorder.isRecording {
                        RecordingPlaceholder()
                    } else {
                        KeyCaps(caps: hotkey.keyCaps, large: true)
                    }
                    VStack(alignment: .leading, spacing: 2) {
                        Text(recorder.isRecording ? L("请按下新的快捷键…", "Press the new shortcut…") : L("按住说话", "Hold to talk"))
                            .textStyle(.body)
                        if !recorder.isRecording {
                            Text(L("轻点一下进入免手持 · Esc 取消", "Tap once for hands-free · Esc to cancel"))
                                .textStyle(.caption)
                                .foregroundStyle(.secondary)
                        }
                    }
                    Spacer(minLength: 8)
                    if recorder.isRecording {
                        Button(L("取消", "Cancel")) { recorder.stop() }.rowButton()
                    } else {
                        Button(L("录制快捷键", "Record shortcut")) {
                            actionRecorder.stop()
                            recorder.onRecorded = { recorded in
                                // An action's keys would start a dictation instead, and the action would never fire.
                                if !recorded.isModifierOnly,
                                   let taken = settings.shortcutMap.action(keyCode: recorded.chord.keyCode,
                                                                           modifiers: recorded.chord.modifiers) {
                                    recorder.message = ShortcutConflict.action(taken).message
                                } else {
                                    settings.hotkey = recorded
                                }
                            }
                            recorder.start()
                        }
                        .rowButton()
                    }
                }
                .rowPadding(.all, Space.l)
                if let message = recorder.message {
                    Text(message)
                        .textStyle(.caption)
                        .foregroundStyle(.orange)
                        .fixedSize(horizontal: false, vertical: true)
                        .rowPadding(.horizontal, Space.l)
                        .rowPadding(.bottom, Space.s)
                }
                CardDivider(inset: RowMetrics.inset)
                // The common choices, one click each; a recorded shortcut selects none of them.
                Picker(L("听写快捷键", "Dictation shortcut"), selection: Binding<Int>(
                    get: { Hotkey.presets.firstIndex(of: hotkey) ?? -1 },
                    set: { index in
                        guard Hotkey.presets.indices.contains(index) else { return }
                        recorder.stop()
                        settings.hotkey = Hotkey.presets[index]
                    }
                )) {
                    ForEach(Hotkey.presets.indices, id: \.self) { index in
                        Text(Hotkey.presets[index].displayName).tag(index)
                    }
                }
                .pickerStyle(.segmented)
                .labelsHidden()
                .rowPadding(.all, Space.m)
            }

            CommandModeSection(settings: settings)

            CardSection(title: L("说完即发送", "Finish and send"), footer: sendKeyWarning) {
                CardRow(icon: "paperplane", title: L("发送键", "Send key"),
                        help: L("录音时按下它会结束听写，文字插入后再在同一个应用里按一次这个键把它发出去。免手持时可以一步说完并发送。",
                                "Press it while recording to end the dictation; once the text is in, the same key is pressed in that app to send it. Hands-free, that ends and sends in one go.")
                            + "\n\n" + L("只在文字粘贴进录音时所在的应用后才按；文字只复制到剪贴板、按了 Esc 或锁屏时不会发送。",
                                          "Only pressed once the text is pasted into the app you were dictating in: not when it only goes to the clipboard, after Esc, or once the screen locks.")) {
                    Picker(L("发送键", "Send key"), selection: $settings.sendKey) {
                        ForEach(SendKey.allCases, id: \.self) { key in
                            Text(key.title).tag(key)
                        }
                    }
                    .labelsHidden()
                    .fixedSize()
                }
            }

            CardSection(title: L("更多快捷键", "More shortcuts"),
                        help: L("在两次听写之间按下时生效。可以是 ⌃ ⌥ ⇧ ⌘ 组合键（如 ⌃⌘V），也可以是 F1–F20。",
                                "They work between dictations. Use a combination with ⌃ ⌥ ⇧ ⌘ (⌃⌘V…) or F1–F20.")) {
                ForEach(Array(ShortcutAction.allCases.enumerated()), id: \.element) { index, action in
                    if index > 0 { CardDivider() }
                    actionRow(action)
                }
            }
            if let message = actionRecorder.message {
                Banner(symbol: "exclamationmark.triangle.fill", color: .orange, text: message) { EmptyView() }
            }

            LinksSection(settings: settings)

            if hotkey == .fn {
                // A hint, not a state: the neutral banner with an ink symbol.
                Banner(symbol: "globe", color: Brand.ink, text: L("轻点 Fn 可能会弹出表情面板", "Tapping Fn may open the emoji picker")) {
                    HStack(spacing: 8) {
                        HelpTip(text: L("建议把「系统设置 → 键盘 → 按下 🌐 键时」设为「不执行任何操作」，避免轻点 Fn 时弹出表情面板。",
                                        "Set System Settings → Keyboard → “Press 🌐 key to” → “Do Nothing”, so tapping Fn doesn’t open the emoji picker."))
                        Button(L("打开键盘设置", "Keyboard Settings")) { Permissions.openKeyboardSettings() }.rowButton()
                    }
                }
            }
            if hotkey.shadowsCommonShortcut
                || ShortcutAction.allCases.contains(where: { settings.shortcut(for: $0)?.shadowsCommonShortcut == true }) {
                Banner(symbol: "exclamationmark.triangle.fill", color: .orange,
                       text: L("这个组合会在所有应用里覆盖同名的系统快捷键。", "This combination overrides the same shortcut in every app.")) {
                    EmptyView()
                }
            }
        }
        .onDisappear {
            recorder.stop()
            actionRecorder.stop()
        }
    }

    /// The symbol an action's row leads with (Windows: the same meaning in `ShortcutPage.ActionGlyph`).
    private static func symbol(for action: ShortcutAction) -> String {
        switch action {
        case .pasteLastDictation: return "doc.on.clipboard"
        case .openScratchpad: return "note.text"
        case .undoLastInsertion: return "arrow.uturn.backward"
        }
    }

    /// An action, its shortcut, and buttons to record or clear it.
    private func actionRow(_ action: ShortcutAction) -> some View {
        CardRow(icon: Self.symbol(for: action), title: action.title, help: action.subtitle) {
            HStack(spacing: Space.s) {
                if actionRecorder.isRecording, recordingAction == action {
                    Text(L("请按下新的快捷键…", "Press the new shortcut…")).textStyle(.caption).foregroundStyle(.secondary)
                    Button(L("取消", "Cancel")) { actionRecorder.stop() }.rowButton()
                } else if let shortcut = settings.shortcut(for: action) {
                    KeyCaps(caps: shortcut.keyCaps)
                    Button(L("更改", "Change")) { record(action) }.rowButton()
                    Button { settings.setShortcut(nil, for: action) } label: { Image(systemName: "xmark.circle.fill") }
                        .buttonStyle(.plain)
                        .foregroundStyle(.secondary)
                        .help(L("清除快捷键", "Clear shortcut"))
                        .accessibilityLabel(L("清除快捷键", "Clear shortcut"))
                } else {
                    Button(L("录制快捷键", "Record shortcut")) { record(action) }.rowButton()
                }
            }
        }
    }

    /// Records `action`'s shortcut; one that clashes (see `ShortcutConflict`) is refused, with the reason shown.
    private func record(_ action: ShortcutAction) {
        recorder.stop()
        recordingAction = action
        actionRecorder.allowsModifierOnly = false
        actionRecorder.onRecorded = { recorded in
            if let conflict = settings.shortcutMap.conflict(recorded.chord, for: action, dictation: settings.hotkey.chord,
                                                            escapeKeyCode: 53) {
                actionRecorder.message = conflict.message
            } else {
                settings.setShortcut(recorded, for: action)
            }
        }
        actionRecorder.start()
    }
}

/// opentypeless:// links (see `AppLink`): whether they may open the microphone, and, folded away under one row, each
/// one with what it does, to copy into Shortcuts, a launcher, a script or a Stream Deck. The fold is a row like the
/// Models page's groups (WO-32): its icon and title, the links' count and a chevron at its end that opens and closes it;
/// Windows folds the same rows the same way (`FoldGroup`).
struct LinksSection: View {
    @ObservedObject var settings: AppSettings
    @State private var copied: String?
    /// The links' list, closed until opened (open in the UI snapshots, so CI sees it).
    @State private var linksOpen = UISnapshots.active
    @Environment(\.inSettingsForm) private var inForm
    /// How long a copy button shows its ✓ (the shared motion.feedback token, as Windows').
    private static let copiedFeedback: TimeInterval = Motion.feedback

    /// Spelled out, since the UI snapshots (another file) make one too: a memberwise init can't be relied on to be
    /// visible there with private state in the struct.
    init(settings: AppSettings) {
        self.settings = settings
    }

    var body: some View {
        let title = L("用于快捷指令和脚本的链接", "Links for Shortcuts and scripts")
        CardSection(title: L("链接", "Links"),
                    help: L("在快捷指令、启动器、脚本或 Stream Deck 里打开这些链接，OpenTypeless 就会做对应的事。",
                            "Open these links from Shortcuts, a launcher, a script or a Stream Deck, and OpenTypeless does what they say.")) {
            CardRow(icon: "mic", title: L("允许链接开始听写", "Let links start dictation"),
                    help: L("打开后，链接可以开始听写，也可以粘贴、撤销或重做上一条。任何网页都能放这样的链接，所以默认关闭；停止、取消、草稿本和设置始终可用。",
                            "Lets links start a dictation, and paste, undo or redo the last one. Any web page can offer such a link, so it's off until you turn it on. Stop, cancel, Scratchpad and Settings always work."),
                    isOn: $settings.linksStartDictation)
            CardDivider()
            CardRow(icon: "chevron.left.forwardslash.chevron.right", title: title) {
                HStack(spacing: Space.m) {
                    Text(String(AppLink.examples.count))
                        .textStyle(.body)
                        .monospacedDigit()
                        .foregroundStyle(.secondary)
                    Button {
                        withAnimation(Motion.reduced ? nil : Motion.quick) { linksOpen.toggle() }
                    } label: {
                        Image(systemName: "chevron.right")
                            .font(.icon(IconSize.small, weight: .semibold))
                            .foregroundStyle(.secondary)
                            .rotationEffect(.degrees(linksOpen ? 90 : 0))
                            .frame(width: IconSize.medium, height: IconSize.medium)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .help(linksOpen ? L("收起", "Collapse") : L("展开", "Expand"))
                    .accessibilityLabel(title)
                    .accessibilityValue(linksOpen ? L("已展开", "Expanded") : L("已收起", "Collapsed"))
                }
            }
            if linksOpen {
                CardDivider()
                // Set in under the fold's title, a hairline between them; in a grouped form (which lays this out as one
                // row of its own, with no separators or padding between the views in it) the rows draw a card's.
                VStack(alignment: .leading, spacing: 0) {
                    ForEach(Array(AppLink.examples.enumerated()), id: \.element) { index, link in
                        if index > 0 { CardDivider(inset: 0) }
                        row(link)
                    }
                }
                .environment(\.inSettingsForm, false)
                .padding(.leading, inForm ? Space.l : RowMetrics.textInset)
                .padding(.trailing, inForm ? 0 : RowMetrics.inset)
            }
        }
    }

    /// A link: what it does, the link under it (monospaced, selectable, wrapping anywhere it must), and its copy button,
    /// named after what it does so VoiceOver tells the ten apart.
    private func row(_ link: String) -> some View {
        let summary = Self.summary(of: link)
        return HStack(alignment: .center, spacing: Space.m) {
            VStack(alignment: .leading, spacing: 2) {
                Text(summary)
                    .textStyle(.body)
                    .fixedSize(horizontal: false, vertical: true)
                Text(link)
                    .textStyle(.caption)
                    .monospaced()
                    .foregroundStyle(.secondary)
                    .textSelection(.enabled)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: Space.m)
            Button {
                NSPasteboard.general.clearContents()
                NSPasteboard.general.setString(link, forType: .string)
                copied = link
                DispatchQueue.main.asyncAfter(deadline: .now() + Self.copiedFeedback) {
                    if copied == link { copied = nil }
                }
            } label: {
                Image(systemName: copied == link ? "checkmark" : "doc.on.doc").frame(width: IconSize.medium)
            }
            // Bordered, as About's open buttons: a bare glyph read as decoration, not a button.
            .buttonStyle(.bordered)
            .rowButton()
            .help(L("复制链接", "Copy link"))
            .accessibilityLabel(L("复制链接：\(summary)", "Copy link: \(summary)"))
        }
        // CardRow's own padding and height outside a form.
        .padding(.vertical, RowMetrics.verticalPadding)
        .frame(minHeight: RowMetrics.minHeightWithSubtitle)
    }

    /// What `link` does, in a few words.
    static func summary(of link: String) -> String {
        switch AppLink(link) {
        case .start: return L("开始听写", "Start dictating")
        case .toggle: return L("开始或结束听写", "Start or finish dictating")
        case .stop: return L("结束听写并插入", "Finish and insert")
        case .cancel: return L("取消听写", "Cancel the dictation")
        case .pasteLast: return ShortcutAction.pasteLastDictation.title
        case .undoLast: return ShortcutAction.undoLastInsertion.title
        case let .redoLast(.cleanUp(strength)):
            return L("用「\(strength.displayName)」重新整理上一条", "Clean up the last dictation again: \(strength.displayName)")
        case let .redoLast(.translate(target)):
            return L("把上一条翻译成\(target.displayName)", "Translate the last dictation into \(target.displayName)")
        case .scratchpad: return L("打开草稿本", "Open the Scratchpad")
        case .settings: return L("打开设置", "Open Settings")
        case nil: return link
        }
    }
}

/// Command mode: on or off, and the key that, pressed while the dictation shortcut is held, makes the recording an
/// instruction for the text selected in the app in front (see `SelectionCommand`).
private struct CommandModeSection: View {
    @ObservedObject var settings: AppSettings

    var body: some View {
        let chord = settings.commandChord
        CardSection(title: L("用语音编辑选中的文字", "Edit selected text by voice"),
                    help: L("选中任意应用里的文字，按住听写快捷键时再按一下 \(chord.label)，说出怎么改（“正式一点”“翻译成英文”“修正语法”），松开后选中的文字就会被替换，可以用撤销恢复。问关于它的问题（“这是什么意思”），答案会显示并复制。没有选中文字时什么都不会改；密码框和终端不会被读取。",
                            "Select text in any app, hold the dictation shortcut and press \(chord.label) too, and say how to change it (“more formal”, “translate to English”, “fix the grammar”): when you let go, the selection is replaced, and Undo brings it back. Ask about it (“what does this mean”) and the answer is shown and copied. Nothing changes when no text is selected; password fields and terminals are never read.")) {
            CardRow(icon: "wand.and.stars", title: L("编辑模式", "Command mode"), isOn: $settings.commandModeEnabled)
            if settings.commandModeEnabled {
                CardDivider()
                CardRow(icon: "shift", title: L("切换键", "Switch key"),
                        subtitle: settings.commandChordClashes ? L("和翻译模式的切换键相同，请换一个", "Translation mode uses this key too — pick another") : nil,
                        help: L("按住听写快捷键时按下它（左右两边都可以）", "Pressed while you hold the dictation shortcut (either side)")) {
                    Picker(L("切换键", "Switch key"), selection: $settings.commandChord) {
                        ForEach(TranslationChord.allCases, id: \.self) { Text($0.label).tag($0) }
                    }
                    .labelsHidden()
                    .fixedSize()
                }
            }
        }
    }
}

private struct RecordingPlaceholder: View {
    @State private var pulse = false

    var body: some View {
        RoundedRectangle(cornerRadius: 10, style: .continuous)
            .strokeBorder(Brand.ink, style: StrokeStyle(lineWidth: 2, dash: [6, 4]))
            .frame(width: 96, height: 38)
            .overlay(Circle().fill(.red).frame(width: 10, height: 10).opacity(pulse ? 1 : 0.3))
            .onAppear { withAnimation(.easeInOut(duration: 0.7).repeatForever()) { pulse = true } }
    }
}

/// Lets a view switch between two button styles at runtime.
struct AnyPrimitiveButtonStyle: PrimitiveButtonStyle {
    private let make: (Configuration) -> AnyView

    init<S: PrimitiveButtonStyle>(_ style: S) {
        make = { AnyView(style.makeBody(configuration: $0)) }
    }

    func makeBody(configuration: Configuration) -> some View { make(configuration) }
}

// MARK: - Providers

/// The providers that are set up (in use, or with a key or address of their own), then the rest under their groups (what
/// they do), a row each with Add, as Internet Accounts lists what you could add; Add provider at the end of the title
/// has the same, for a long page.
struct ProvidersPage: View {
    @ObservedObject var settings: AppSettings
    @State private var expanded: Set<ProviderID> = []
    /// Shown since the page opened, so a provider whose key was just cleared doesn't vanish under the pointer.
    @State private var shown: Set<ProviderID> = []

    var body: some View {
        PageScaffold(page: .providers,
                     help: L("填写 API Key。语音转文字和文字整理可以使用不同的服务商。",
                             "Add API keys. Speech-to-text and clean-up can use different providers.")
                         + "\n\n" + L("上面的卡片是已经设置的服务商：点开可以填写 Key 和接口地址、测试或移除。下面按用途列出其他服务商，点「添加」即可加入，也可以用顶部的「添加服务商」。",
                                       "The cards are the providers you've set up: open one to enter its key and address, test it or remove it. The others are listed under them by what they do: Add puts one on the page, as does Add provider at the top.")
                         + "\n\n" + L("Key 只保存在这台 Mac 上，存放在只有你的账户能读取的文件里。",
                                       "Keys stay on this Mac, in a file only your account can read.")) {
            if !available.isEmpty { addMenu }
        } content: {
            // The providers set up, a card each, closer together than the sections under them (WO-35): one group.
            if !listed.isEmpty {
                VStack(alignment: .leading, spacing: Space.m) {
                    ForEach(listed) { id in
                        ProviderCard(settings: settings, id: id, expanded: Binding(
                            get: { expanded.contains(id) },
                            set: { if $0 { expanded.insert(id) } else { expanded.remove(id) } }
                        ), onRemove: {
                            shown.remove(id)
                            expanded.remove(id)
                        })
                        // Home's Fix lands on a provider's card by this identity (`SetupIssue`).
                        .id(id.id)
                    }
                }
            }
            // The providers not set up yet, under the ones that are: a section for each group with any left, in the Add
            // menu's order, each provider a row with its mark and Add. The group's title says what they do.
            ForEach(ProviderGroup.allCases, id: \.self) { group in
                let ids = available.filter { $0.group == group }
                if !ids.isEmpty {
                    CardSection(title: group.title) {
                        ForEach(Array(ids.enumerated()), id: \.element) { index, id in
                            if index > 0 { CardDivider() }
                            ProviderAddRow(id: id) { add(id) }
                        }
                    }
                }
            }
        }
        .onAppear {
            expanded = [settings.sttProvider, settings.polishProvider]
            shown = Set(ProviderID.allCases.filter(settings.isSetUp))
        }
    }

    private var listed: [ProviderID] {
        ProviderID.allCases.filter { shown.contains($0) || settings.isSetUp($0) }
    }

    /// The providers not on the page yet, in the Add menu's order: by what they do, then as listed.
    private var available: [ProviderID] {
        ProviderGroup.allCases.flatMap { group in
            ProviderID.allCases.filter { $0.group == group && !listed.contains($0) }
        }
    }

    private var addMenu: some View {
        Menu {
            ForEach(ProviderGroup.allCases, id: \.self) { group in
                let ids = available.filter { $0.group == group }
                if !ids.isEmpty {
                    Section(group.title) {
                        ForEach(ids) { id in
                            Button(id.displayName) { add(id) }
                        }
                    }
                }
            }
        } label: {
            Label(L("添加服务商", "Add provider"), systemImage: "plus")
        }
        .fixedSize()
    }

    private func add(_ id: ProviderID) {
        settings.addProvider(id)
        shown.insert(id)
        expanded.insert(id)
    }
}

/// A provider's mark (WO-35): the name's first character on a row's icon tile (`RowIcon`'s size, radius and fill, the
/// letter in the secondary ink as a row's symbol is), so a provider's card and row line up with every other settings row.
/// Hidden from VoiceOver: the name beside it is read.
private struct ProviderMark: View {
    let id: ProviderID

    var body: some View {
        Text(Self.letter(id.displayName))
            .textStyle(.headline)
            .foregroundStyle(.secondary)
            .frame(width: RowMetrics.iconSide, height: RowMetrics.iconSide)
            .background(RoundedRectangle(cornerRadius: Radius.tile, style: .continuous).fill(Brand.tile))
            .accessibilityHidden(true)
    }

    /// The name's first character, upper-cased where that stays one character (as the Apps page's monogram takes it).
    static func letter(_ name: String) -> String {
        guard let first = name.trimmingCharacters(in: .whitespacesAndNewlines).first else { return "?" }
        let letter = String(first)
        let upper = letter.uppercased()
        return upper.count == 1 ? upper : letter
    }
}

/// A provider not set up yet, as a settings row (`CardRow`'s measures): its mark on the icon tile, its name (with a line
/// for the local ones, which need no key) and Add.
private struct ProviderAddRow: View {
    let id: ProviderID
    let add: () -> Void

    var body: some View {
        HStack(spacing: 0) {
            ProviderMark(id: id).padding(.trailing, RowMetrics.iconGap)
            VStack(alignment: .leading, spacing: 2) {
                Text(id.displayName).textStyle(.body)
                // The group says what the others do; "no key" is what sets a local one apart.
                if id.isLocal {
                    Text(L("运行在这台电脑上，不需要 API Key", "Runs on this computer; no API key needed"))
                        .textStyle(.caption)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            Spacer(minLength: Space.m)
            Button(L("添加", "Add"), action: add)
                .rowButton()
                .accessibilityLabel(L("添加 \(id.displayName)", "Add \(id.displayName)"))
        }
        .padding(.horizontal, RowMetrics.inset)
        .padding(.vertical, RowMetrics.verticalPadding)
        .frame(minHeight: id.isLocal ? RowMetrics.minHeightWithSubtitle : RowMetrics.minHeight)
    }
}

extension ProviderGroup {
    /// The heading of the providers of this group, in the Add menu and over their rows on the page.
    var title: String {
        switch self {
        case .both: return L("语音转文字和文字整理", "Speech-to-text and clean-up")
        case .chat: return L("文字整理", "Clean-up")
        case .speech: return L("语音转文字", "Speech to text")
        case .local: return L("本机或自建服务", "On this computer or your own server")
        }
    }
}

/// A provider that's set up (WO-35): its header row (the mark on its tile, the name, what it's used for, a pill while it
/// has no key, the chevron) and, open, its fields on one label column under the name, then a footer row with the link to
/// its keys and Remove and Test, a hairline at the text's edge between the three.
private struct ProviderCard: View {
    @ObservedObject var settings: AppSettings
    let id: ProviderID
    @Binding var expanded: Bool
    /// Called once Remove has taken the provider off the page.
    var onRemove: () -> Void = {}
    @State private var testResult: (ok: Bool, text: String, color: Color)?
    @State private var testing = false

    var body: some View {
        Card {
            Button { withAnimation(Motion.reduced ? nil : Motion.quick) { expanded.toggle() } } label: {
                HStack(spacing: 0) {
                    ProviderMark(id: id).padding(.trailing, RowMetrics.iconGap)
                    VStack(alignment: .leading, spacing: 2) {
                        Text(id.displayName).textStyle(.headline)
                        Text(usage).textStyle(.caption).foregroundStyle(.secondary)
                    }
                    Spacer(minLength: Space.m)
                    // Nothing to say once the provider works; only a missing key gets a pill.
                    if !settings.isConfigured(id) {
                        StatusPill(text: L("未配置", "Not set"), color: .secondary)
                            .padding(.trailing, Space.m)
                    }
                    // The fold's chevron, as Models' groups draw theirs.
                    Image(systemName: "chevron.right")
                        .font(.icon(IconSize.small, weight: .semibold))
                        .foregroundStyle(.secondary)
                        .rotationEffect(.degrees(expanded ? 90 : 0))
                        .frame(width: IconSize.medium, height: IconSize.medium)
                }
                .padding(.horizontal, RowMetrics.inset)
                .padding(.vertical, RowMetrics.verticalPadding)
                .frame(minHeight: RowMetrics.minHeightWithSubtitle)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityValue(expanded ? L("已展开", "Expanded") : L("已收起", "Collapsed"))

            if expanded {
                CardDivider()
                fields
                    .padding(.leading, RowMetrics.textInset)
                    .padding(.trailing, RowMetrics.inset)
                    .padding(.vertical, Space.m)
                CardDivider()
                footer
                    .padding(.leading, RowMetrics.textInset)
                    .padding(.trailing, RowMetrics.inset)
                    .padding(.vertical, RowMetrics.verticalPadding)
                    .frame(minHeight: RowMetrics.minHeight)
            }
        }
    }

    /// The key and the address, their labels on one column, and the environment variable's note under the key's field.
    private var fields: some View {
        VStack(alignment: .leading, spacing: Space.m) {
            FieldRow(label: L("API Key", "API Key")) {
                SecureField(id.keyPlaceholder, text: Binding(
                    get: { settings.savedAPIKey(for: id) },
                    set: { settings.setAPIKey($0, for: id) }
                ), prompt: Text(id.keyPlaceholder))
                .labelsHidden()
                .multilineTextAlignment(.leading)
                .textFieldStyle(.roundedBorder)
                Button(L("粘贴", "Paste")) {
                    if let text = NSPasteboard.general.string(forType: .string) { settings.setAPIKey(text, for: id) }
                }
                .rowButton()
            }
            if id == .openrouter, AppSettings.openRouterKeyFromEnvironment != nil {
                FieldRow(label: nil) {
                    Text(L("正在使用环境变量 OPENROUTER_API_KEY 中的 Key；没有设置这个变量时才用这里保存的 Key",
                           "Using the key in the OPENROUTER_API_KEY environment variable; the key saved here is used when it isn't set"))
                        .textStyle(.caption)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            FieldRow(label: L("接口地址", "Base URL")) {
                TextField(id == .custom ? "http://localhost:8000/v1" : id.defaultBaseURL, text: Binding(
                    get: { settings.baseURL(for: id) },
                    set: { settings.setBaseURL($0, for: id) }
                ), prompt: Text(id == .custom ? "http://localhost:8000/v1" : id.defaultBaseURL))
                .labelsHidden()
                .multilineTextAlignment(.leading)
                .textFieldStyle(.roundedBorder)
                .font(TextStyle.body.font().monospaced())
                if id != .custom, settings.baseURL(for: id) != id.defaultBaseURL {
                    Button(L("恢复默认", "Reset")) { settings.setBaseURL(id.defaultBaseURL, for: id) }
                        .rowButton()
                }
            }
        }
    }

    /// Where to get a key (or what the provider needs instead), the test's result, Remove and Test.
    private var footer: some View {
        HStack(spacing: Space.m) {
            if let url = id.keysURL {
                Link(destination: url) {
                    Label(L("获取 API Key", "Get an API key"), systemImage: "arrow.up.right.square")
                        .textStyle(.body)
                        .foregroundStyle(Brand.ink)
                }
                // An ink link (not the system accent), recognisable by its ↗ glyph, as in the onboarding.
                .tint(Brand.ink)
            } else {
                Text(id.isLocal
                     ? L("运行在这台电脑上，不需要 API Key", "Runs on this computer; no API key needed")
                     : L("任何兼容 OpenAI 接口的服务：/audio/transcriptions 与 /chat/completions",
                         "Any OpenAI-compatible server: /audio/transcriptions and /chat/completions"))
                    .textStyle(.caption).foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: Space.s)
            if let testResult {
                Label(testResult.text, systemImage: testResult.ok ? "checkmark.circle.fill" : "xmark.octagon.fill")
                    .textStyle(.caption)
                    .foregroundStyle(testResult.color)
                    .lineLimit(2)
                    .help(testResult.text)
            }
            // A provider a step uses stays: switch the step to another one first.
            Button(L("移除", "Remove"), role: .destructive) {
                settings.removeProvider(id)
                onRemove()
            }
            .rowButton()
            .disabled(settings.isInUse(id))
            .help(settings.isInUse(id)
                  ? L("正在使用，先在「模型」里换成别的服务商", "In use: choose another provider under Models first")
                  : L("移除这个服务商和它的 API Key", "Removes this provider and its API key"))
            Button(testing ? L("测试中…", "Testing…") : L("测试连接", "Test")) { test() }
                .rowButton()
                .help(L("检查 API Key，并测三次往返延迟取中位数", "Checks the API key and times three round trips (median)"))
                .disabled(testing || settings.endpoint(for: id) == nil)
        }
    }

    /// The line under the name: what the provider is used for now, or else what it can do here.
    private var usage: String {
        let stt = settings.speechEngine == .provider && settings.sttProvider == id
        let chat = settings.polishEnabled && settings.polishProvider == id
        switch (stt, chat) {
        case (true, true): return L("用于语音转文字和文字整理", "Used for speech-to-text and clean-up")
        case (true, false): return L("用于语音转文字", "Used for speech-to-text")
        case (false, true): return L("用于文字整理", "Used for clean-up")
        case (false, false):
            if id.supportsSTT && id.supportsChat { return L("可用于语音转文字和文字整理", "Can do speech-to-text and clean-up") }
            return id.supportsSTT ? L("仅语音转文字", "Speech-to-text only") : L("仅文字整理", "Clean-up only")
        }
    }

    private func test() {
        guard let endpoint = settings.endpoint(for: id) else { return }
        testing = true
        testResult = nil
        Task {
            defer { testing = false }
            do {
                // Three round trips; the median latency shows how quickly this provider answers from here.
                let check = try await APIClient(endpoint: endpoint).checkConnection()
                let color: Color = switch check.speed {
                case .fast: .green
                case .fine: .orange
                case .slow: .red
                }
                testResult = (true, check.summary, color)
            } catch {
                testResult = (false, APIError.from(error).localizedDescription, .red)
            }
        }
    }
}

/// A provider's field and what goes with it (Paste, Reset) beside its label; nil `label` keeps the label column empty, for
/// a note under the field above.
private struct FieldRow<Content: View>: View {
    let label: String?
    @ViewBuilder var content: Content

    /// Every FieldRow's label: each row's label column is as wide as the widest of them in the current language, never
    /// under 96, so the fields start in line and no label is cut.
    static var labels: [String] { [L("API Key", "API Key"), L("接口地址", "Base URL")] }

    var body: some View {
        HStack(spacing: Space.s) {
            ZStack(alignment: .leading) {
                ForEach(Self.labels, id: \.self) { Text($0).hidden() }
                if let label { Text(label).foregroundStyle(.secondary) }
            }
            .textStyle(.body)
            .lineLimit(1)
            .fixedSize()
            .frame(minWidth: 96, alignment: .leading)
            .accessibilityHidden(label == nil)
            content
        }
    }
}

// MARK: - Models

struct ModelsPage: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    let controller: SessionController
    /// Read for the price under each OpenRouter model (`PriceText`), so it follows a refreshed price list.
    @ObservedObject var prices = PriceStore.shared
    @State private var sttModels: [APIClient.ModelInfo] = []
    @State private var chatModels: [APIClient.ModelInfo] = []
    @State private var backupChatModels: [APIClient.ModelInfo] = []
    @State private var backupSTTModels: [APIClient.ModelInfo] = []
    /// The on-device recognizer's locale for the spoken language (see `OnDeviceModelRow`).
    @State private var onDeviceLocale: String?
    /// The same for on-device recognition standing in while offline, and whether its model still has to be downloaded.
    @State private var offlineLocale: String?
    @State private var offlineModelMissing = false
    /// Whether speech to text's Fallbacks and clean-up's backup are open (WO-29): nil follows the backup's switch (open
    /// while it's on) until the chevron, or a landing on a row inside, sets it.
    @State private var sttFallbacksOpen: Bool? = nil
    @State private var polishBackupOpen: Bool? = nil

    private var sttFallbacksShown: Bool { sttFallbacksOpen ?? settings.sttBackupEnabled }
    private var polishBackupShown: Bool { polishBackupOpen ?? settings.polishBackupEnabled }

    var body: some View {
        PageScaffold(page: .models) {
            CardSection(title: L("语音转文字", "Speech to text"),
                        help: L("长语音会在停顿处自动切成 ≤28 秒的片段，边录边转，每片失败会自动重试。",
                                "Long recordings are split at pauses into ≤28 s segments that are transcribed while you talk, each retried on failure.")) {
                CardRow(icon: "waveform.circle", title: L("转写方式", "Engine"),
                        subtitle: settings.speechEngine == .onDevice
                            ? L("免费、离线；准确率不如云端模型。", "Free and offline; less accurate than cloud models.") : nil,
                        help: L("「设备端」用 macOS 自带的语音识别在这台 Mac 上转写：不需要 API Key，录音不会离开电脑。第一次用某种语言时会先下载它的语音模型。文字整理仍然用下面的服务商；没有配置时，文字按识别结果直接插入。",
                                "On-device uses the speech recognition built into macOS, on this Mac: no API key, and your recording never leaves it. A language's speech model is downloaded the first time you use it. Clean-up still uses its provider below; without one, the text goes in as recognised.")) {
                    Picker(L("转写方式", "Engine"), selection: $settings.speechEngine) {
                        Text(L("服务商", "Provider")).tag(SpeechEngine.provider)
                        Text(L("设备端", "On-device")).tag(SpeechEngine.onDevice)
                    }
                    .pickerStyle(.segmented)
                    .labelsHidden()
                    .fixedSize()
                }
                CardDivider()
                if settings.speechEngine == .onDevice {
                    // Only while it needs noticing, a hairline under it then.
                    OnDeviceModelRow(locale: onDeviceLocale, icon: "arrow.down.circle", dividerBelow: true)
                } else {
                    // The provider and the model in one row, the price under the model (WO-29).
                    CardRow(icon: "brain", title: L("模型", "Model"),
                            subtitle: PriceText.caption(prices.catalog, provider: settings.sttProvider, model: settings.sttModel, speech: true),
                            help: PriceText.joined(
                                VocabularyHints.style(provider: settings.sttProvider, model: settings.sttModel) != nil
                                    ? L("你的词汇表会作为拼写提示一起发给这个模型", "Your vocabulary is sent to this model as spelling hints")
                                    : L("这个模型不接收词汇提示，词汇表只用于文字整理", "This model takes no vocabulary hints; your vocabulary is used in clean-up only"),
                                PriceText.help(prices.catalog, provider: settings.sttProvider))) {
                        ProviderAndModel(provider: settings.sttProvider, options: ProviderID.allCases.filter(\.supportsSTT),
                                         settings: settings, model: $settings.sttModel, models: sttModels) { settings.selectSTTProvider($0) }
                    }
                    if settings.sttProvider == .openrouter {
                        SpeechHostRow(settings: settings, model: settings.sttModel)
                    } else {
                        CardDivider()
                        PriceRow(settings: settings, provider: settings.sttProvider, model: settings.sttModel, speech: true,
                                 icon: PriceRow.symbol)
                    }
                    CardDivider()
                }
                CardRow(icon: "character.bubble", title: L("说话语言", "Spoken language"),
                        help: L("固定语言可以提高准确率；中英混说请选自动", "Fixing it can help accuracy; use Auto for mixed speech")) {
                    Picker(L("说话语言", "Spoken language"), selection: $settings.sttLanguage) {
                        Text(L("自动检测", "Auto-detect")).tag("")
                        ForEach(AppLanguage.supported) { language in
                            Text(language == .zh ? "中文" : language.nativeName).tag(language.rawValue)
                        }
                    }
                    .labelsHidden()
                    .fixedSize()
                }
                if settings.speechEngine == .provider {
                    CardDivider()
                    sttFallbacks
                }
            }
            if settings.speechEngine == .onDevice {
                // Nothing to set up for speech-to-text.
            } else if !settings.isConfigured(settings.sttProvider) {
                setupBanner(for: settings.sttProvider)
            } else if settings.sttBackupEnabled, !settings.isConfigured(settings.sttBackupProvider) {
                setupBanner(for: settings.sttBackupProvider)
            }

            CardSection(title: L("文字整理", "Clean-up")) {
                CardRow(icon: "sparkles", title: L("用 AI 整理文字", "Clean up with AI"), subtitle: Self.strengthSubtitle(settings.polishStrength),
                        help: Self.strengthHelp) {
                    Picker(L("用 AI 整理文字", "Clean up with AI"), selection: $settings.polishStrength) {
                        ForEach(PolishStrength.allCases) { Text($0.displayName).tag($0) }
                    }
                    .labelsHidden()
                    .fixedSize()
                }
                // Off: the provider, the model and the backup are hidden, and keep their values.
                if settings.polishEnabled {
                    CardDivider()
                    CardRow(icon: "brain", title: L("模型", "Model"),
                            subtitle: PriceText.caption(prices.catalog, provider: settings.polishProvider, model: settings.polishModel, speech: false),
                            help: PriceText.joined(
                                settings.polishProvider.minimisesReasoning
                                    ? L("推理会自动关闭或降到最低，以减少延迟", "Reasoning is turned off or minimised for speed") : nil,
                                PriceText.help(prices.catalog, provider: settings.polishProvider))) {
                        ProviderAndModel(provider: settings.polishProvider, options: ProviderID.allCases.filter(\.supportsChat),
                                         settings: settings, model: $settings.polishModel, models: chatModels) { settings.selectPolishProvider($0) }
                    }
                    if settings.polishProvider == .openrouter {
                        HostRow(settings: settings, model: settings.polishModel, icon: HostRow.symbol)
                    } else {
                        CardDivider()
                        PriceRow(settings: settings, provider: settings.polishProvider, model: settings.polishModel, speech: false,
                                 icon: PriceRow.symbol)
                    }
                    CardDivider()
                    polishBackup
                }
            }
            if settings.polishEnabled, !settings.isConfigured(settings.polishProvider) {
                setupBanner(for: settings.polishProvider)
            } else if settings.polishEnabled, settings.polishBackupEnabled, settings.polishBackupProvider != settings.polishProvider,
                      !settings.isConfigured(settings.polishBackupProvider) {
                setupBanner(for: settings.polishBackupProvider)
            }

            SpendLimitSection(settings: settings)
        }
        .task(id: "\(settings.sttProvider.rawValue)|\(settings.apiKey(for: settings.sttProvider).count)") {
            sttModels = await loadModels(settings.sttProvider, speech: true)
        }
        .task(id: "\(settings.sttBackupProvider.rawValue)|\(settings.apiKey(for: settings.sttBackupProvider).count)|\(settings.sttBackupEnabled)") {
            if settings.sttBackupEnabled { backupSTTModels = await loadModels(settings.sttBackupProvider, speech: true) }
        }
        .task(id: "\(settings.polishProvider.rawValue)|\(settings.apiKey(for: settings.polishProvider).count)") {
            chatModels = await loadModels(settings.polishProvider, speech: false)
        }
        .task(id: "\(settings.polishBackupProvider.rawValue)|\(settings.apiKey(for: settings.polishBackupProvider).count)") {
            backupChatModels = await loadModels(settings.polishBackupProvider, speech: false)
        }
        .task { PriceStore.shared.refreshIfStale() }
        // As soon as on-device is picked, or the language changes: fetch its model (nothing to do once it's there).
        .task(id: settings.speechEngine == .onDevice ? settings.sttLanguage : nil) {
            guard settings.speechEngine == .onDevice else { return }
            let found = await OnDeviceModels.locale(for: settings.sttLanguage)
            onDeviceLocale = found ?? ""
            if let found { OnDeviceModels.shared.install(found) }
        }
        // Standing in while offline: the model is only looked up here, and fetched when the user asks.
        .task(id: settings.speechEngine == .provider && settings.onDeviceWhenOffline ? settings.sttLanguage : nil) {
            guard settings.speechEngine == .provider, settings.onDeviceWhenOffline else { return }
            let found = await OnDeviceModels.locale(for: settings.sttLanguage)
            var missing = false
            if let found { missing = !(await OnDeviceModels.isInstalled(found)) }
            offlineModelMissing = missing
            offlineLocale = found ?? ""
        }
        .task(id: settings.sttProvider == .openrouter ? settings.sttModel : "") {
            if settings.sttProvider == .openrouter { await OpenRouterHosts.shared.load(settings.sttModel, settings: settings) }
        }
        .task(id: settings.polishProvider == .openrouter ? settings.polishModel : "") {
            if settings.polishProvider == .openrouter { await OpenRouterHosts.shared.load(settings.polishModel, settings: settings) }
        }
        .task(id: settings.polishBackupProvider == .openrouter ? settings.polishBackupModel : "") {
            if settings.polishBackupProvider == .openrouter { await OpenRouterHosts.shared.load(settings.polishBackupModel, settings: settings) }
        }
        .onChange(of: settings.polishModel) { controller.refreshModelInfo() }
        .onChange(of: settings.polishProvider) { controller.refreshModelInfo() }
        .onChange(of: settings.polishBackupProvider) { controller.refreshModelInfo() }
        .onChange(of: settings.polishBackupEnabled) {
            controller.refreshModelInfo()
            // Turning the backup on opens it, to show what it will use.
            if settings.polishBackupEnabled { polishBackupOpen = true }
        }
        .onChange(of: settings.sttBackupEnabled) {
            if settings.sttBackupEnabled { sttFallbacksOpen = true }
        }
        .onAppear { openForLanding() }
        .onChange(of: navigation.landing?.serial) { openForLanding() }
    }

    // MARK: Fallbacks and backups (WO-29)

    /// Speech to text's fallbacks, folded under one row: the backup asked when a segment is slow or fails, and on-device
    /// recognition standing in while offline, with its model's download.
    @ViewBuilder private var sttFallbacks: some View {
        FoldRow(icon: "checkmark.shield", title: Self.fallbacksTitle, summary: sttFallbacksSummary,
                help: L("请求太慢或失败时，同时请求备用服务商；断网时，在本机识别。", "A backup provider for when a request is slow or fails, and on-device recognition while the network is down."),
                isOpen: Binding(get: { sttFallbacksShown }, set: { sttFallbacksOpen = $0 })) {
            EmptyView()
        }
        if sttFallbacksShown {
            Group {
                CardDivider(inset: FoldIndent.divider)
                CardRow(title: Self.backupTitle,
                        help: L("某一段比平时慢很多（按音频长度和最近的速度估算）或者失败时，同时请求备用服务商，用先返回的那个",
                                "If a segment takes much longer than usual (judged by its length and recent speed) or fails, the backup is asked too and the first answer wins"),
                        isOn: $settings.sttBackupEnabled)
                if settings.sttBackupEnabled {
                    CardDivider(inset: FoldIndent.divider)
                    CardRow(title: L("备用服务商", "Backup provider")) {
                        ProviderPicker(selection: settings.sttBackupProvider, options: ProviderID.allCases.filter(\.supportsSTT),
                                       settings: settings) { settings.selectSTTBackupProvider($0) }
                    }
                    CardDivider(inset: FoldIndent.divider)
                    CardRow(title: L("备用模型 ID", "Backup model ID"),
                            subtitle: PriceText.caption(prices.catalog, provider: settings.sttBackupProvider, model: settings.sttBackupModel, speech: true),
                            help: PriceText.joined(L("选一个不同厂商的模型，两边不容易同时变慢", "Pick a model from another vendor so both are rarely slow at once"),
                                                   PriceText.help(prices.catalog, provider: settings.sttBackupProvider))) {
                        ModelField(text: $settings.sttBackupModel, models: backupSTTModels)
                    }
                    if settings.sttBackupProvider != .openrouter {
                        CardDivider(inset: FoldIndent.divider)
                        PriceRow(settings: settings, provider: settings.sttBackupProvider, model: settings.sttBackupModel, speech: true)
                    }
                }
                CardDivider(inset: FoldIndent.divider)
                CardRow(title: L("离线时用设备端识别", "Use on-device recognition when offline"),
                        help: L("网络断开时，用 macOS 自带的语音识别在这台 Mac 上转写，听写照样出字。准确率不如云端模型，并且要先下载说话语言的语音模型。文字整理也需要网络：离线时文字按识别结果直接插入。",
                                "When the network is down, speech is recognised on this Mac with the speech recognition built into macOS, so dictation still gives you text. It's less accurate than cloud models and needs the speech model for your spoken language downloaded first. Clean-up needs the network too: offline, the text goes in as recognised."),
                        isOn: $settings.onDeviceWhenOffline)
                if settings.onDeviceWhenOffline, let locale = offlineLocale, !locale.isEmpty {
                    OfflineModelRow(locale: locale, missing: offlineModelMissing, dividerInset: FoldIndent.divider)
                }
            }
            .padding(.leading, FoldIndent.rows)
        }
    }

    /// Clean-up's backup model, folded under its switch: opening it (or turning it on) shows what it uses.
    @ViewBuilder private var polishBackup: some View {
        FoldRow(icon: "repeat", title: Self.backupTitle, summary: polishBackupSummary,
                help: L("首选模型 \(hedgeDelayLabel) 内还没开始输出、或请求失败时，同时请求备用模型，用先出字的那个",
                        "If the main model hasn't started answering within \(hedgeDelayLabel), or fails, the backup is asked too and the first to answer wins"),
                isOpen: Binding(get: { polishBackupShown }, set: { polishBackupOpen = $0 })) {
            RowSwitch(title: Self.backupTitle, isOn: $settings.polishBackupEnabled)
        }
        if polishBackupShown {
            Group {
                CardDivider(inset: FoldIndent.divider)
                CardRow(title: L("备用服务商", "Backup provider")) {
                    ProviderPicker(selection: settings.polishBackupProvider, options: ProviderID.allCases.filter(\.supportsChat),
                                   settings: settings) { settings.selectPolishBackupProvider($0) }
                }
                CardDivider(inset: FoldIndent.divider)
                CardRow(title: L("备用模型 ID", "Backup model ID"),
                        subtitle: PriceText.caption(prices.catalog, provider: settings.polishBackupProvider, model: settings.polishBackupModel, speech: false),
                        help: PriceText.joined(L("选一个不同厂商的快速模型，两边不容易同时变慢", "Pick a fast model from another vendor so both are rarely slow at once"),
                                               PriceText.help(prices.catalog, provider: settings.polishBackupProvider))) {
                    ModelField(text: $settings.polishBackupModel, models: backupChatModels)
                }
                if settings.polishBackupProvider == .openrouter {
                    HostRow(settings: settings, model: settings.polishBackupModel, dividerInset: FoldIndent.divider)
                } else {
                    CardDivider(inset: FoldIndent.divider)
                    PriceRow(settings: settings, provider: settings.polishBackupProvider, model: settings.polishBackupModel, speech: false)
                }
            }
            .padding(.leading, FoldIndent.rows)
        }
    }

    static var fallbacksTitle: String { L("备用与离线", "Fallbacks") }
    static var backupTitle: String { L("太慢或失败时用备用", "Backup when slow or failing") }

    /// Fallbacks' line while closed: the backup's model or "No backup", then on-device recognition while offline.
    private var sttFallbacksSummary: String {
        var parts = [settings.sttBackupEnabled
            ? L("备用：\(Self.modelName(settings.sttBackupProvider, settings.sttBackupModel))",
                "Backup: \(Self.modelName(settings.sttBackupProvider, settings.sttBackupModel))")
            : L("无备用", "No backup")]
        if settings.onDeviceWhenOffline {
            parts.append(offlineModelMissing
                ? L("离线识别需下载语音模型", "Offline needs the speech model")
                : L("离线时用设备端识别", "On-device when offline"))
        }
        return parts.joined(separator: " · ")
    }

    /// The backup's line while closed: "On · model" or "Off".
    private var polishBackupSummary: String {
        settings.polishBackupEnabled
            ? L("开 · \(Self.modelName(settings.polishBackupProvider, settings.polishBackupModel))",
                "On · \(Self.modelName(settings.polishBackupProvider, settings.polishBackupModel))")
            : L("关", "Off")
    }

    /// The model's ID, or the provider's name while there's none.
    private static func modelName(_ provider: ProviderID, _ model: String) -> String {
        let trimmed = model.trimmingCharacters(in: .whitespaces)
        return trimmed.isEmpty ? provider.displayName : trimmed
    }

    /// The rows inside each group, by title: a landing on one of them opens its group first, then lights the row.
    private static var sttFallbackRows: Set<String> {
        [backupTitle, L("备用服务商", "Backup provider"), L("备用模型 ID", "Backup model ID"),
         L("离线时用设备端识别", "Use on-device recognition when offline"), L("语音模型", "Speech model")]
    }

    private static var polishBackupRows: Set<String> {
        [L("备用服务商", "Backup provider"), L("备用模型 ID", "Backup model ID")]
    }

    /// Opens the group a landing's row is in (WO-29): a search result inside a closed group shows its row.
    private func openForLanding() {
        guard let anchor = navigation.landing?.anchor, anchor.page == .models, let row = anchor.row else { return }
        if anchor.section == L("语音转文字", "Speech to text"), Self.sttFallbackRows.contains(row) { sttFallbacksOpen = true }
        if anchor.section == L("文字整理", "Clean-up"), Self.polishBackupRows.contains(row) { polishBackupOpen = true }
    }

    private var hedgeDelayLabel: String {
        HedgedPolish.defaultHedgeDelay.formatted(.number.precision(.fractionLength(0...2))) + L(" 秒", " s")
    }

    /// What the clean-up does at `strength`, in a line.
    static func strengthSubtitle(_ strength: PolishStrength) -> String {
        switch strength {
        case .off: return L("按识别结果直接插入", "Text goes in as recognised")
        case .light: return L("只修标点、口头禅和明确的口误", "Only punctuation, fillers and clear slips")
        case .standard: return L("去掉口头禅和自我修正，自动分段、整理成列表", "Removes fillers and false starts, adds paragraphs and lists")
        case .polished: return L("把口语顺成书面文字，意思不变", "Smooths speech into written prose, same meaning")
        }
    }

    static var strengthHelp: String {
        L("轻度：改标点和大小写，去掉口头禅、结巴和明确的自我修正，修正有把握的识别错误，其余照你说的。标准：还会处理没说「不对」的改口和说话时的赘词，补好因此断开的句子，分段、整理成列表。润色：还会把啰嗦的口语改得简洁通顺、修正语法，读起来像写的一样；意思、事实、数字和名字不变，也不添内容。在「应用」页可以给某个应用单独设置。",
          "Light: punctuation and capitalisation, fillers, stutters and explicit self-corrections, and recognition errors it's sure of; the rest as you said it. Standard: also corrections without a “no wait” and verbal padding, mends what that leaves broken, and adds paragraphs and lists. Polished: also tightens wordy speech and fixes grammar so it reads as written, keeping your meaning and every fact, number and name, and adding nothing. Apps can have their own on the Apps page.")
    }

    private func setupBanner(for id: ProviderID) -> some View {
        Banner(symbol: "exclamationmark.triangle.fill", color: .orange,
               text: L("\(id.displayName) 还没有配置 API Key", "\(id.displayName) has no API key yet")) {
            Button(L("去填写", "Add key")) { navigation.page = .providers }.rowButton()
        }
    }

    private func loadModels(_ id: ProviderID, speech: Bool) async -> [APIClient.ModelInfo] {
        // The snapshots' key is a placeholder (scripts/ci/run_snapshots.py) that must never be sent, and the list isn't drawn.
        guard !UISnapshots.active, let endpoint = settings.endpoint(for: id) else { return [] }
        let client = APIClient(endpoint: endpoint)
        let models = (try? await client.listModels(outputModality: speech && id == .openrouter ? "transcription" : nil)) ?? []
        guard id != .openrouter else { return models.sorted { $0.id < $1.id } }
        // Other providers list every model together; split them by name.
        let filtered = models.filter { $0.looksLikeSpeechModel == speech }
        return (filtered.isEmpty ? models : filtered).sorted { $0.id < $1.id }
    }
}

/// The speech model of the recognizer on this Mac for the spoken language: shown only while it needs noticing (being
/// downloaded, failed to download, or no model for the language); fetched as soon as on-device is picked. A row of the
/// card (WO-35), "Speech model" with what's happening under it and the progress or Retry at its end, and its hairline
/// with it, only while it shows: above it inside a fold, below it under Engine.
private struct OnDeviceModelRow: View {
    /// The spoken language's locale: nil until looked up, "" when there's no model for the language.
    let locale: String?
    /// The row's icon at the top of the card; none inside a fold, whose rows have none.
    var icon: String? = nil
    /// The hairline goes below the row (at the top of the card, before Spoken language) rather than above it.
    var dividerBelow = false
    var dividerInset: CGFloat? = nil
    @ObservedObject private var models = OnDeviceModels.shared

    static var title: String { L("语音模型", "Speech model") }

    private enum Shown {
        case unsupported
        case downloading(Double)
        case failed(String)
    }

    private var shown: Shown? {
        if locale == "" { return .unsupported }
        guard let locale, let status = models.statuses[locale] else { return nil }
        switch status {
        case let .downloading(fraction): return .downloading(fraction)
        case let .failed(message): return .failed(message)
        case .ready: return nil
        }
    }

    var body: some View {
        if let shown {
            if !dividerBelow { CardDivider(inset: dividerInset) }
            row(shown)
            if dividerBelow { CardDivider(inset: dividerInset) }
        }
    }

    @ViewBuilder private func row(_ shown: Shown) -> some View {
        switch shown {
        case .unsupported:
            CardRow(icon: icon, title: Self.title, subtitle: OnDeviceRoute.unsupportedLanguageMessage) {
                Image(systemName: "exclamationmark.triangle.fill")
                    .symbolRenderingMode(.multicolor)
                    .foregroundStyle(.orange)
                    .accessibilityHidden(true)
            }
        case let .downloading(fraction):
            CardRow(icon: icon, title: Self.title,
                    subtitle: L("正在下载语音模型… \(Int(fraction * 100))%", "Downloading the speech model… \(Int(fraction * 100))%")) {
                ProgressView(value: fraction).frame(width: 120)
            }
        case let .failed(message):
            CardRow(icon: icon, title: Self.title, subtitle: L("语音模型下载失败", "Couldn't download the speech model"), help: message) {
                Button(L("重试", "Retry")) {
                    if let locale { models.install(locale) }
                }
                .rowButton()
            }
        }
    }
}

/// The speech model on-device recognition needs to stand in while offline (see `OfflineFallback`): a Download button
/// while it isn't on this Mac (`missing`), then its download as `OnDeviceModelRow` shows it, and nothing once it's here.
/// Inside Fallbacks' fold, so without an icon, its hairline above it.
private struct OfflineModelRow: View {
    let locale: String
    let missing: Bool
    var dividerInset: CGFloat? = nil
    @ObservedObject private var models = OnDeviceModels.shared

    var body: some View {
        if models.statuses[locale] != nil {
            OnDeviceModelRow(locale: locale, dividerInset: dividerInset)
        } else if missing {
            CardDivider(inset: dividerInset)
            CardRow(title: OnDeviceModelRow.title) {
                Button(L("下载", "Download")) { models.install(locale) }
                    .rowButton()
            }
        }
    }
}

/// How a folded group's rows sit under its header (WO-35): their text where the header's title starts, past its icon
/// tile (`RowMetrics.textInset`), with no icon of their own, and a hairline between them from there to the card's inset.
private enum FoldIndent {
    /// The rows' leading padding, on top of their own inset.
    static let rows = RowMetrics.textInset - RowMetrics.inset
    /// A hairline's inset inside the padded rows: it starts where their text does.
    static let divider = RowMetrics.inset
}

/// The header of a group of settings folded under one row (WO-29): its icon and title, a one-line summary while it's
/// closed, what else the row holds (a switch), and a chevron that opens and closes the group, turning as a disclosure's
/// does.
private struct FoldRow<Trailing: View>: View {
    var icon: String? = nil
    let title: String
    let summary: String
    var help: String? = nil
    @Binding var isOpen: Bool
    @ViewBuilder var trailing: Trailing

    var body: some View {
        CardRow(icon: icon, title: title, subtitle: isOpen ? nil : summary, help: help) {
            HStack(spacing: Space.m) {
                trailing
                Button {
                    withAnimation(Motion.reduced ? nil : Motion.quick) { isOpen.toggle() }
                } label: {
                    Image(systemName: "chevron.right")
                        .font(.icon(IconSize.small, weight: .semibold))
                        .foregroundStyle(.secondary)
                        .rotationEffect(.degrees(isOpen ? 90 : 0))
                        .frame(width: IconSize.medium, height: IconSize.medium)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .help(isOpen ? L("收起", "Collapse") : L("展开", "Expand"))
                .accessibilityLabel(title)
                .accessibilityValue(isOpen ? L("已展开", "Expanded") : L("已收起", "Collapsed"))
            }
        }
    }
}

/// A step's provider and model together (WO-29): the provider's pop-up over the model's field and its browse menu.
private struct ProviderAndModel: View {
    let provider: ProviderID
    let options: [ProviderID]
    @ObservedObject var settings: AppSettings
    @Binding var model: String
    let models: [APIClient.ModelInfo]
    let onSelect: (ProviderID) -> Void

    var body: some View {
        // The pop-up over the model's field (WO-29). WO-35 put them on one line, but at the window's minimum that row
        // squeezed the title and its price to a letter a line and held the window wider than its minimum.
        VStack(alignment: .trailing, spacing: Space.s) {
            ProviderPicker(selection: provider, options: options, settings: settings, onSelect: onSelect)
            ModelField(text: $model, models: models)
        }
    }
}

/// An OpenRouter model's price as the caption under it, and where that price comes from (WO-29). Other providers' prices
/// are entered in a row of their own (`PriceRow`), so they have no caption.
private enum PriceText {
    static func caption(_ catalog: PriceCatalog, provider: ProviderID, model: String, speech: Bool) -> String? {
        guard provider == .openrouter else { return nil }
        if speech { return L("按实际扣费", "As billed") }
        let trimmed = model.trimmingCharacters(in: .whitespaces)
        guard let price = catalog.price(trimmed) else {
            return trimmed.isEmpty ? nil : L("OpenRouter 没有列出这个模型", "Not listed on OpenRouter")
        }
        let input = UsageFormat.rate(price.inputPerMillion ?? 0)
        let output = UsageFormat.rate(price.outputPerMillion ?? 0)
        return L("输入 \(input) · 输出 \(output) / 百万 token", "In \(input) · Out \(output) / 1M tokens")
    }

    static func help(_ catalog: PriceCatalog, provider: ProviderID) -> String? {
        guard provider == .openrouter else { return nil }
        if catalog.isEmpty { return L("正在从 OpenRouter 获取最新价格…", "Getting the latest prices from OpenRouter…") }
        return L("OpenRouter 实时价格，更新于 \(catalog.fetchedAt.shortStamp)。实际按每次请求的扣费计算。",
                 "Live from OpenRouter, updated \(catalog.fetchedAt.shortStamp). Each request counts what OpenRouter billed.")
    }

    /// Two explanations as one "?", a blank line between them.
    static func joined(_ first: String?, _ second: String?) -> String? {
        let parts = [first, second].compactMap { $0 }
        return parts.isEmpty ? nil : parts.joined(separator: "\n\n")
    }
}

private struct ProviderPicker: View {
    let selection: ProviderID
    let options: [ProviderID]
    @ObservedObject var settings: AppSettings
    let onSelect: (ProviderID) -> Void

    var body: some View {
        // The providers set up on the Providers page first; the others, which need a key, after them.
        let setUp = options.filter { $0 == selection || settings.isSetUp($0) }
        let others = options.filter { !setUp.contains($0) }
        // A pop-up like every other choice on the page, rather than a pull-down menu.
        Picker(L("服务商", "Provider"), selection: Binding(get: { selection }, set: onSelect)) {
            ForEach(setUp) { id in item(id) }
            if !others.isEmpty {
                Divider()
                ForEach(others) { id in item(id) }
            }
        }
        .labelsHidden()
        .pickerStyle(.menu)
        .fixedSize()
    }

    private func item(_ id: ProviderID) -> some View {
        Text(id == selection || settings.isConfigured(id) ? id.displayName : id.displayName + L("（未配置）", " (not set)"))
            .tag(id)
    }
}

/// The hosts OpenRouter serves each model from, looked up by the Models page as its models change.
@MainActor
final class OpenRouterHosts: ObservableObject {
    static let shared = OpenRouterHosts()
    @Published private(set) var hosts: [String: [APIClient.ModelHost]] = [:]

    func load(_ model: String, settings: AppSettings) async {
        guard let endpoint = settings.endpoint(for: .openrouter) else { return }
        hosts[model] = (try? await APIClient(endpoint: endpoint).listHosts(model: model)) ?? []
    }
}

/// Which company serves an OpenRouter clean-up model: whichever answers fastest, or one the user picks. Shown only when
/// the model has more than one host (or one was picked before).
private struct HostRow: View {
    @ObservedObject var settings: AppSettings
    let model: String
    /// The row's icon at the top of the card (`HostRow.symbol`); none inside a fold.
    var icon: String? = nil
    /// Its hairline's inset: the default, or a fold's (`FoldIndent.divider`).
    var dividerInset: CGFloat? = nil
    @ObservedObject private var cache = OpenRouterHosts.shared

    static let symbol = "server.rack"
    private var hosts: [APIClient.ModelHost] { cache.hosts[model] ?? [] }

    var body: some View {
        // Nothing at all without a choice to show, so a settings form has no empty row for it. The page loads the hosts.
        Group {
            if hosts.count > 1 || chosen != nil {
                CardDivider(inset: dividerInset)
                CardRow(icon: icon, title: L("托管方", "Host"), help: subtitle) {
                    Picker(L("托管方", "Host"), selection: Binding(
                        get: { chosen },
                        set: { settings.setOpenRouterHost($0, for: model) }
                    )) {
                        Text(automatic).tag(String?.none)
                        Divider()
                        if let chosen, !hosts.contains(where: { $0.tag == chosen }) {
                            Text(chosen).tag(String?.some(chosen))
                        }
                        ForEach(hosts) { host in
                            Text(detail(host)).tag(String?.some(host.tag))
                        }
                    }
                    .labelsHidden()
                    .pickerStyle(.menu)
                    .fixedSize()
                }
            }
        }
    }

    private var chosen: String? { settings.openRouterHost(for: model) }
    private var automatic: String { L("自动（最快）", "Automatic (fastest)") }

    private var subtitle: String {
        guard let chosen else {
            return L("OpenRouter 选当下延迟最低的托管方", "OpenRouter uses whichever host is answering fastest")
        }
        return L("先请求 \(label(chosen))；它出错或不可用时，OpenRouter 自动换最快的另一家",
                 "\(label(chosen)) is asked first; if it errors or is down, OpenRouter falls back to the fastest other host")
    }

    /// "DeepInfra · turbo" for the tag "deepinfra/turbo".
    private func label(_ tag: String) -> String {
        guard let host = hosts.first(where: { $0.tag == tag }) else { return tag }
        let variant = tag.split(separator: "/", maxSplits: 1).dropFirst().first.map { " · \($0)" } ?? ""
        return host.name + variant
    }

    /// "DeepInfra · turbo — $0.15 / 1M in · 98% up"
    private func detail(_ host: APIClient.ModelHost) -> String {
        var parts: [String] = []
        if let price = host.inputPrice { parts.append(L("输入 \(UsageFormat.rate(price * 1_000_000)) / 百万", "\(UsageFormat.rate(price * 1_000_000)) / 1M in")) }
        if let uptime = host.uptime, uptime < 99.5 { parts.append(L("可用率 \(Int(uptime))%", "\(Int(uptime))% up")) }
        return label(host.tag) + (parts.isEmpty ? "" : " — " + parts.joined(separator: " · "))
    }
}

/// Why an OpenRouter speech model served by several hosts has no host choice: OpenRouter ignores routing on
/// /audio/transcriptions and picks by price (tested Oct 2026: `order`, `only` and `ignore` all made no difference).
private struct SpeechHostRow: View {
    @ObservedObject var settings: AppSettings
    let model: String
    @ObservedObject private var cache = OpenRouterHosts.shared
    private var hosts: [APIClient.ModelHost] { cache.hosts[model] ?? [] }

    var body: some View {
        // Nothing at all without a choice to show, so a settings form has no empty row for it. The page loads the hosts.
        Group {
            if hosts.count > 1 {
                CardDivider()
                CardRow(icon: HostRow.symbol, title: L("托管方", "Host"), help: subtitle) {
                    Text(L("自动（按价格）", "Automatic (by price)")).textStyle(.caption).foregroundStyle(.secondary)
                }
            }
        }
    }

    private var subtitle: String {
        let names = ListFormatter.localizedString(byJoining: Array(NSOrderedSet(array: hosts.map(\.name))) as? [String] ?? [])
        var text = L("由 \(names) 提供。语音转文字由 OpenRouter 按价格挑选，不能指定。",
                     "Served by \(names). For speech to text OpenRouter picks by price and can't be told which.")
        if hosts.contains(where: { $0.tag.hasPrefix("groq") }) {
            text += L("想一直用 Groq，就把服务商换成 Groq 并填上它的 Key。", " To always use Groq, choose Groq as the provider and add a Groq key.")
        }
        return text
    }
}

/// A model's price, next to where it's chosen: fields to enter the price for any provider but OpenRouter, so the Home
/// page can count what it costs. OpenRouter's live price is the caption under its model instead (`PriceText`); the row
/// still shows it read-only if given an OpenRouter model.
private struct PriceRow: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var prices = PriceStore.shared
    let provider: ProviderID
    let model: String
    let speech: Bool
    /// The row's icon at the top of the card (`PriceRow.symbol`); none inside a fold.
    var icon: String? = nil

    static let symbol = "dollarsign.circle"

    var body: some View {
        CardRow(icon: icon, title: L("价格", "Price"), help: subtitle) {
            if provider == .openrouter {
                Text(openRouterPrice).textStyle(.caption).foregroundStyle(.secondary)
            } else if speech {
                HStack(spacing: Space.xs) {
                    field(\.perMinute)
                    Text(L("美元/分钟", "$/min")).textStyle(.caption).foregroundStyle(.secondary)
                }
                .disabled(trimmedModel.isEmpty)
            } else {
                HStack(spacing: Space.xs) {
                    Text(L("输入", "In")).textStyle(.caption).foregroundStyle(.secondary)
                    field(\.inputPerMillion)
                    Text(L("输出", "Out")).textStyle(.caption).foregroundStyle(.secondary)
                    field(\.outputPerMillion)
                }
                .disabled(trimmedModel.isEmpty)
            }
        }
    }

    private var trimmedModel: String { model.trimmingCharacters(in: .whitespaces) }

    private var subtitle: String {
        if let help = PriceText.help(prices.catalog, provider: provider) { return help }
        return speech
            ? L("按录音时长计费，美元 / 分钟。留空则不计入花费。", "Per minute of audio, in USD. Leave empty to leave it out of the spend.")
            : L("美元 / 百万 token（服务商不返回用量时按字数估算）。留空则不计入花费。",
                "USD per million tokens (estimated from the text when the server doesn't say). Leave empty to leave it out of the spend.")
    }

    private var openRouterPrice: String {
        PriceText.caption(prices.catalog, provider: provider, model: model, speech: speech) ?? "—"
    }

    private func field(_ keyPath: WritableKeyPath<ModelPrice, Double?>) -> some View {
        TextField("$", value: Binding<Double?>(
            get: { settings.customPrice(provider, model)?[keyPath: keyPath] },
            set: { value in
                var price = settings.customPrice(provider, model) ?? ModelPrice()
                price[keyPath: keyPath] = value.map { max(0, $0) }
                settings.setCustomPrice(provider, model, price)
            }
        ), format: .number.precision(.fractionLength(0...6)), prompt: Text(verbatim: "$"))
        .labelsHidden()
        .textFieldStyle(.roundedBorder)
        .multilineTextAlignment(.trailing)
        .frame(width: 80)
    }
}

/// The monthly spending limit: off by default; when on, a reminder in the capsule as this month's spend nears it and
/// when it reaches it (see `SpendLimit`). It never stops a dictation.
private struct SpendLimitSection: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var usage = UsageStore.shared

    var body: some View {
        CardSection(title: L("花费", "Spending")) {
            // What it does is in its "?": a reminder only, never a stop.
            CardRow(icon: PriceRow.symbol, title: L("每月花费上限", "Monthly spending limit"),
                    help: Self.help, isOn: $settings.spendLimitEnabled)
            if settings.spendLimitEnabled {
                CardDivider()
                CardRow(icon: "chart.bar", title: L("上限", "Limit"), subtitle: spentLine) {
                    HStack(spacing: Space.xs) {
                        TextField("$", value: Binding<Double>(
                            get: { settings.monthlySpendLimit },
                            set: { settings.monthlySpendLimit = $0.isFinite ? max(0, $0) : 0 }
                        ), format: .number.precision(.fractionLength(0...2)), prompt: Text(verbatim: "$"))
                        .labelsHidden()
                        .textFieldStyle(.roundedBorder)
                        .multilineTextAlignment(.trailing)
                        .frame(width: 80)
                        Text(L("美元/月", "$/month")).textStyle(.caption).foregroundStyle(.secondary)
                    }
                }
            }
        }
    }

    /// What this month has cost so far, against the limit.
    private var spentLine: String {
        let spent = UsageFormat.money(usage.ledger.month(CalendarDay(Date())).cost)
        return L("本月已花费 \(spent)", "\(spent) spent this month")
    }

    static var help: String {
        let percent = Int((SpendLimit.warningFraction * 100).rounded())
        return L("本月花费到上限的 \(percent)% 时提醒一次，到上限时再提醒一次，在听写后的录音浮窗里。只是提醒，不会停止或取消听写。只计入知道价格的请求：OpenRouter 的请求，以及在本页填了价格的其他服务商的模型。按本地时间的自然月计算，每月 1 日重新开始；调高上限后，提醒也会重新开始。",
                 "You're reminded in the capsule after a dictation once this month's spend reaches \(percent)% of the limit, and again when it reaches the limit. It's only a reminder: no dictation is stopped or cancelled. Only requests with a known price count: OpenRouter's, and other providers' models you've entered a price for on this page. Months follow your local time and start over on the 1st, and so do the reminders when you raise the limit.")
    }
}

/// Free-text model ID with a browse menu of the provider's models (grouped by vendor when long).
private struct ModelField: View {
    @Binding var text: String
    let models: [APIClient.ModelInfo]
    /// The field's width at the narrowest page and from the default page up (`WindowLayout.fieldWidth`).
    var minimum: Double = 180
    var maximum: Double = 270

    var body: some View {
        HStack(spacing: Space.s) {
            TextField(L("模型 ID", "Model ID"), text: $text, prompt: Text(L("模型 ID", "Model ID")))
                .labelsHidden()
                .multilineTextAlignment(.leading)
                .textFieldStyle(.roundedBorder)
                // `maximum` from the default window up; narrower by what the page loses below it, down to `minimum`. The
                // container is the page's scroll view, so the title keeps the room it has at the default size.
                .containerRelativeFrame(.horizontal) { page, _ in
                    CGFloat(WindowLayout.fieldWidth(pageWidth: Double(page), minimum: minimum, maximum: maximum))
                }
            ModelMenu(models: models, language: AppLanguage.resolved) { text = $0 }
                .equatable()
        }
    }
}

/// The browse menu. OpenRouter lists hundreds of models, and the Models page redraws on every key typed into any of
/// its fields: compared by the models it lists, the menu is only built again when they change.
private struct ModelMenu: View, Equatable {
    let models: [APIClient.ModelInfo]
    /// Its one string is in the UI language.
    let language: AppLanguage
    let pick: (String) -> Void

    static func == (a: ModelMenu, b: ModelMenu) -> Bool {
        a.language == b.language && a.models.count == b.models.count
            && zip(a.models, b.models).allSatisfy { $0.id == $1.id }
    }

    var body: some View {
        Menu {
            if models.isEmpty {
                Text(L("填写 API Key 后可浏览模型", "Add an API key to browse models"))
            } else if models.count > 40 {
                ForEach(groups, id: \.0) { vendor, items in
                    Menu(vendor) {
                        ForEach(items) { model in Button(model.id) { pick(model.id) } }
                    }
                }
            } else {
                ForEach(models) { model in Button(model.id) { pick(model.id) } }
            }
        } label: {
            Image(systemName: "list.bullet")
        }
        .menuStyle(.borderlessButton)
        .menuIndicator(.hidden)
        .fixedSize()
        .help(L("浏览可用模型", "Browse models"))
    }

    private var groups: [(String, [APIClient.ModelInfo])] {
        let grouped = Dictionary(grouping: models) { $0.id.split(separator: "/").first.map(String.init) ?? $0.id }
        return grouped.keys.sorted().map { ($0, grouped[$0]!) }
    }
}

// MARK: - Style

struct StylePage: View {
    @ObservedObject var settings: AppSettings
    /// An imported file's terms, waiting for the user to confirm what it adds.
    @State private var pendingImport: VocabularyImport?
    @State private var notice: Notice?
    @State private var exported = false
    @State private var showAllLearned = false
    /// How many learned terms show before "Show all": the newest ones.
    private static let learnedShown = 5

    private struct VocabularyImport {
        let terms: [String]
        let plan: VocabularyTransfer.ImportPlan
    }

    private struct Notice {
        let title: String
        let message: String
    }

    var body: some View {
        PageScaffold(page: .style) {
            CardSection(title: L("专有名词 / 词汇表", "Vocabulary"),
                        help: L("用逗号或换行分隔，比如人名、产品名、项目名。支持的语音模型会把它们当作拼写提示，整理时也会按这里的写法纠正识别错误。",
                                "Comma- or line-separated: names, products, projects. Speech-to-text models that take them get these as spelling hints, and clean-up uses these spellings to fix recognition errors.")) {
                // One item: how many terms there are with Import and Export, and the terms as chips under its title.
                VStack(alignment: .leading, spacing: 0) {
                    CardRow(icon: "textformat.abc", title: Self.termCount(settings.vocabularyList.count)) {
                        transferButtons
                    }
                    VocabularyChips(settings: settings)
                }
            }
            CardSection(title: L("拼写", "Spelling")) {
                CardRow(icon: "text.viewfinder", title: L("参考光标附近的文字拼写名字", "Use text around the cursor to spell names"),
                        help: L("开始录音时，读取你正在输入的文本框里光标前后最多 1500 个字符，连同转写一起发给文字整理模型，只用来把你说到的名字和术语拼成那里的写法，不会把其中的内容抄进你的文字。密码框永远不会读取，这些文字也不会保存在历史记录里。",
                                "When recording starts, up to 1,500 characters around your cursor in the field you're dictating into are read and sent with the transcript to your clean-up models, only so that the names and terms you say are spelled the way they appear there. Nothing from it is copied into your text. Password fields are never read, and the text isn't kept in History."),
                        isOn: $settings.useCursorContext)
                CardDivider()
                CardRow(icon: "lightbulb", title: L("从我的修改中学习", "Learn from my corrections"),
                        help: L("粘贴后如果你改了某个识别错的词（比如把 TypeList 改成 Typeless），离开输入框或发送后会自动把它加进词汇表。能读取的输入框直接比较前后内容；读不到的（微信、Firefox、Electron 应用等）会跟随你粘贴后的按键，但用中文、日文、韩文输入法打的字跟随不了。只学发音相近的改动，不学改写、改数字和普通词替换。一切都在本机完成。",
                                "If you fix a misrecognised word after pasting (say TypeList → Typeless), it's added to the vocabulary once you leave the field or send. Where the field can be read, its text is compared; where it can't (WeChat, Firefox, Electron apps…), the keys you press after the paste are followed, though not text typed with a Chinese, Japanese or Korean input method. Only sound-alike fixes are learned, never rewrites, changed numbers or ordinary word swaps. All of it stays on this Mac."),
                        isOn: $settings.learnFromEdits)
                let learned = Array(settings.learnedTerms.reversed())
                ForEach(showAllLearned ? learned : Array(learned.prefix(Self.learnedShown))) { term in
                    CardDivider()
                    LearnedTermRow(learned: term) { settings.forget(term) }
                }
                if !showAllLearned, learned.count > Self.learnedShown {
                    CardDivider()
                    CardRow(icon: "list.bullet", title: L("还有 \(learned.count - Self.learnedShown) 个", "\(learned.count - Self.learnedShown) more")) {
                        Button(L("显示全部", "Show all")) { showAllLearned = true }
                            .rowButton()
                    }
                }
            }
            CardSection(title: L("整理偏好（可选）", "Clean-up preferences (optional)")) {
                // The field alone in its card, set in by the rows' inset all round.
                NoteEditor(text: $settings.extraInstructions,
                           placeholder: L("例如：「不要使用列表」「保留我的口语语气」「英文术语保持小写」。",
                                          "e.g. “Never use bullet lists”, “Keep my casual tone”, “Keep technical terms lowercase”."),
                           height: 88)
                    .rowPadding(.all, RowMetrics.inset)
            }
            StyleSection(settings: settings)
            CardSection(title: L("快捷短语", "Snippets"),
                        help: L("说出触发词，插入时会换成你写好的内容，一字不改，句子中间说也行。触发词会作为词汇提示交给语音识别和整理，让它原样保留。最好选一个平时不会说的说法，免得误替换。",
                                "Say a trigger and the text you wrote goes in instead, word for word, even mid-sentence. Triggers go to speech-to-text and clean-up as vocabulary, so they come through intact. Pick a phrase you wouldn't otherwise say, so it isn't replaced by accident.")) {
                SnippetList(settings: settings)
            }
            TranslationSection(settings: settings)
        }
        .alert(pendingImport.map { Self.importTitle($0.plan.added.count) } ?? "",
               isPresented: Binding(get: { pendingImport != nil }, set: { if !$0 { pendingImport = nil } }),
               presenting: pendingImport) { pending in
            Button(L("导入", "Import")) { settings.importVocabulary(pending.terms) }
            Button(L("取消", "Cancel"), role: .cancel) {}
        } message: { pending in
            Text(Self.importSummary(pending.plan))
        }
    }

    // MARK: Import and export

    /// Import and Export, at the end of the vocabulary's first row.
    private var transferButtons: some View {
        HStack(spacing: Space.s) {
            Button { importVocabulary() } label: {
                Label(L("导入…", "Import…"), systemImage: "square.and.arrow.down")
            }
            .help(L("从 CSV（第一列）或文本文件添加词汇，已有的词不会重复添加。导出的 CSV 里的误听写法仅供参考，不会导入。",
                    "Add terms from a CSV (its first column) or text file; ones you already have aren't added twice. The misheard forms in an exported CSV are for reference and aren't imported."))
            Menu {
                Button(L("CSV（含学到的误听写法）…", "CSV (with how learned terms were misheard)…")) { exportVocabulary(csv: true) }
                Button(L("纯文本（每行一个词）…", "Plain text (one term per line)…")) { exportVocabulary(csv: false) }
            } label: {
                Label(exported ? L("已导出", "Exported") : L("导出", "Export"), systemImage: exported ? "checkmark" : "square.and.arrow.up")
            }
            .fixedSize()
            .disabled(settings.vocabularyList.isEmpty)
        }
        .rowButton()
        // On the buttons rather than the page, which already has the import confirmation: one alert per view.
        .alert(notice?.title ?? "", isPresented: Binding(get: { notice != nil }, set: { if !$0 { notice = nil } }), presenting: notice) { _ in
            Button(L("好", "OK")) {}
        } message: { notice in
            Text(notice.message)
        }
    }

    /// The vocabulary's first row: how many terms it holds.
    static func termCount(_ count: Int) -> String {
        switch count {
        case 0: return L("还没有词", "No terms yet")
        case 1: return L("1 个词", "1 term")
        default: return L("\(count) 个词", "\(count) terms")
        }
    }

    /// Reads the file, then asks before adding what's new to the vocabulary.
    private func importVocabulary() {
        Exports.chooseFile(types: VocabularyTransfer.importExtensions.compactMap { UTType(filenameExtension: $0) }) { url in
            Task {
                switch await Exports.readVocabulary(url) {
                case let .failure(error):
                    notice = Notice(title: L("无法导入", "Couldn't import"), message: error.message)
                case let .success(terms):
                    let plan = VocabularyTransfer.plan(terms, existing: settings.vocabularyList)
                    if terms.isEmpty {
                        notice = Notice(title: L("文件里没有词", "No terms in this file"),
                                        message: L("每行一个词，或用逗号分隔；CSV 文件取第一列。",
                                                   "Put one term per line or separate them with commas; from a CSV file, the first column is used."))
                    } else if plan.added.isEmpty {
                        // Nothing to add, but importing still means the user wants these terms (see importVocabulary).
                        settings.importVocabulary(terms)
                        let message: String
                        if plan.tooLong + plan.overLimit > 0 {
                            message = Self.importSummary(plan)
                        } else if plan.known == 1 {
                            message = L("文件里的词已经在词汇表里了。", "The term in the file is already in your vocabulary.")
                        } else {
                            message = L("文件里的 \(plan.known) 个词都已经在词汇表里了。", "All \(plan.known) terms in the file are already in your vocabulary.")
                        }
                        notice = Notice(title: L("没有新词可导入", "Nothing new to import"), message: message)
                    } else {
                        pendingImport = VocabularyImport(terms: terms, plan: plan)
                    }
                }
            }
        }
    }

    private func exportVocabulary(csv: Bool) {
        let terms = settings.vocabularyForExport
        let name = Exports.fileName(L("OpenTypeless 词汇表", "OpenTypeless Vocabulary"), extension: csv ? "csv" : "txt")
        Exports.chooseDestination(name: name, type: csv ? .commaSeparatedText : .plainText) { url in
            Task {
                if let failure = await Exports.write(to: url, { VocabularyTransfer.data(terms, csv: csv) }) {
                    notice = Notice(title: L("导出失败", "Couldn't export"), message: failure)
                    return
                }
                exported = true
                try? await Task.sleep(nanoseconds: 1_500_000_000)
                exported = false
            }
        }
    }

    private static func importTitle(_ count: Int) -> String {
        count == 1 ? L("导入 1 个新词？", "Import 1 new term?") : L("导入 \(count) 个新词？", "Import \(count) new terms?")
    }

    /// The first few new terms, what's left out and why, and how many of the file's terms are already in the vocabulary.
    static func importSummary(_ plan: VocabularyTransfer.ImportPlan) -> String {
        var parts: [String] = []
        if !plan.added.isEmpty {
            parts.append(plan.added.prefix(10).joined(separator: L("、", ", ")) + (plan.added.count > 10 ? "…" : ""))
        }
        let length = VocabularyTransfer.maxTermLength, limit = VocabularyTransfer.maxTerms
        if plan.tooLong == 1 {
            parts.append(L("有 1 个条目超过 \(length) 个字符，没有导入。", "1 entry longer than \(length) characters is left out."))
        } else if plan.tooLong > 1 {
            parts.append(L("有 \(plan.tooLong) 个条目超过 \(length) 个字符，没有导入。", "\(plan.tooLong) entries longer than \(length) characters are left out."))
        }
        if plan.overLimit == 1 {
            parts.append(L("词汇表最多 \(limit) 个词，另有 1 个没有导入。", "The vocabulary holds up to \(limit) terms, so 1 more is left out."))
        } else if plan.overLimit > 1 {
            parts.append(L("词汇表最多 \(limit) 个词，另有 \(plan.overLimit) 个没有导入。", "The vocabulary holds up to \(limit) terms, so \(plan.overLimit) more are left out."))
        }
        if plan.known == 1 {
            parts.append(L("另有 1 个已经在词汇表里。", "1 more is already in your vocabulary."))
        } else if plan.known > 1 {
            parts.append(L("另有 \(plan.known) 个已经在词汇表里。", "\(plan.known) more are already in your vocabulary."))
        }
        return parts.joined(separator: "\n\n")
    }
}

/// Learning how the user writes: the switch, the note (learned, or edited by hand), and Learn now and Clear. Why a run
/// gave no new note shows under the section until the next one.
private struct StyleSection: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject private var learner = StyleLearner.shared

    var body: some View {
        CardSection(title: L("写作风格", "Writing style"), footer: settings.learnStyle ? learner.problem : nil) {
            CardRow(icon: "textformat", title: L("学习我的写作风格", "Learn my writing style"),
                    help: L("根据历史记录里最近的听写和你粘贴后自己改过的文字，总结你的标点、大小写、中英混排、数字格式和语气习惯，写成几行说明，整理时照着做。每听写 50 次自动更新一次，也可以随时点「立即学习」。只学写法，不学内容。这些文字只发给你自己设置的文字整理服务商，费用计入花费。你手动改过的说明不会被自动更新覆盖。关闭后不再学习也不再使用，为此保存的修改记录会删除；说明会保留，点「清除」才会清空。",
                            "Your recent dictations in History, and the changes you make after a paste, are summed up in a few lines about your punctuation, capitalisation, mixing of languages, number formats and tone, and clean-up follows them. It's updated every 50 dictations, or whenever you press Learn Now. Only how you write is learned, never what you write about. The texts go only to your own clean-up provider, and the request counts toward your spend. A note you've edited isn't replaced automatically. Turned off, nothing is learned or used and the changes kept for it are deleted; the note stays until you press Clear."),
                    isOn: $settings.learnStyle)
            if settings.learnStyle {
                // The note and its buttons belong to the switch above them: no line between, set in to its title.
                VStack(alignment: .leading, spacing: Space.s) {
                    NoteEditor(text: $settings.styleNote,
                               placeholder: L("学到的写作习惯会显示在这里，你也可以自己修改。",
                                              "What's learned about how you write shows here. You can edit it too."),
                               height: 120)
                    HStack(spacing: Space.s) {
                        Button(L("立即学习", "Learn Now")) { learner.learnNow() }
                            .disabled(learner.isLearning)
                        Button(L("清除", "Clear")) { learner.clear() }
                            .disabled(learner.isLearning || settings.styleNote.isEmpty)
                        if learner.isLearning { ProgressView().controlSize(.small) }
                        Spacer()
                    }
                    .rowButton()
                }
                .rowPadding(.leading, RowMetrics.textInset)
                .rowPadding(.trailing, RowMetrics.inset)
                .rowPadding(.bottom, Space.m)
            }
        }
        .onChange(of: settings.learnStyle) { _, on in
            if !on { learner.switchedOff() }
        }
    }
}

/// Translation mode: on or off, the language dictations are translated into, and the key that switches a recording to
/// translation while the dictation shortcut is held.
private struct TranslationSection: View {
    @ObservedObject var settings: AppSettings

    var body: some View {
        let chord = settings.translationChord
        CardSection(title: L("翻译", "Translation"),
                    help: L("说什么语言都可以，插入的是翻译。只需一次模型请求，和整理一样快；翻译不可用时，会改为插入整理后的原文。",
                            "Speak in any language; what goes in is the translation. It takes one model request, as quick as a clean-up. When the translation can't be used, the cleaned-up original goes in instead.")) {
            CardRow(icon: "translate", title: L("翻译模式", "Translation mode"),
                    subtitle: L("按住听写快捷键时再按一下 \(chord.label)，这次听写会翻译后再插入",
                                "Hold the dictation shortcut and press \(chord.label) too: that dictation goes in translated"),
                    isOn: $settings.translationEnabled)
            if settings.translationEnabled {
                CardDivider()
                CardRow(icon: "globe", title: L("翻译成", "Translate into")) {
                    Picker(L("翻译成", "Translate into"), selection: $settings.translationLanguage) {
                        ForEach(TranslationLanguage.allCases, id: \.self) { Text($0.nativeName).tag($0.rawValue) }
                        Text(L("其他…", "Other…")).tag(AppSettings.otherTranslationLanguage)
                    }
                    .labelsHidden()
                    .fixedSize()
                }
                if settings.translationLanguage == AppSettings.otherTranslationLanguage {
                    CardDivider()
                    CardRow(icon: "character.bubble", title: L("语言", "Language"),
                            help: L("用它的名字，比如 Italiano、繁體中文、Tiếng Việt",
                                    "By its name: Italiano, 繁體中文, Tiếng Việt…")) {
                        TextField(L("语言", "Language"), text: $settings.translationOtherLanguage, prompt: Text(L("语言", "Language")))
                            .labelsHidden()
                            .multilineTextAlignment(.leading)
                            .textFieldStyle(.roundedBorder)
                            // As the model ID field: 180 from the default window up, down to 140 below it.
                            .containerRelativeFrame(.horizontal) { page, _ in
                                CGFloat(WindowLayout.fieldWidth(pageWidth: page, minimum: 140, maximum: 180))
                            }
                    }
                }
                CardDivider()
                CardRow(icon: "shift", title: L("切换键", "Switch key"),
                        help: L("按住听写快捷键时按下它（左右两边都可以）",
                                "Pressed while you hold the dictation shortcut (either side)")) {
                    Picker(L("切换键", "Switch key"), selection: $settings.translationChord) {
                        ForEach(TranslationChord.allCases, id: \.self) { Text($0.label).tag($0) }
                    }
                    .labelsHidden()
                    .fixedSize()
                }
            }
        }
    }
}

/// A multi-line field in a card's row, with a hint inside it while it's empty (none when `placeholder` is empty). The
/// field look Home's Try-it box has: a 1 pt hairline at rest; while it has the focus, a 1.5 pt ink ring at 35 % and a
/// 3 pt halo of ink at 8 % outside it. No scroller until the text overflows (`OverlayScrollers`). Its place in the card is
/// the caller's (WO-34): the rows' inset all round when it's alone in a card, the rows' text inset under the row it
/// belongs to.
struct NoteEditor: View {
    @Binding var text: String
    let placeholder: String
    let height: CGFloat
    @FocusState private var focused: Bool

    var body: some View {
        let field = RoundedRectangle(cornerRadius: Radius.control, style: .continuous)
        TextEditor(text: $text)
            .textStyle(.body)
            .scrollContentBackground(.hidden)
            .focused($focused)
            .background(OverlayScrollers(focused: focused).accessibilityHidden(true))
            .padding(Space.s)
            .frame(height: height)
            .background(field.fill(Color(nsColor: .textBackgroundColor)))
            .overlay(alignment: .topLeading) {
                if text.isEmpty && !placeholder.isEmpty {
                    // The text view sets its first character 5 pt in from its edge (the line fragment padding).
                    Text(placeholder)
                        .textStyle(.body)
                        .foregroundStyle(.tertiary)
                        .padding(.leading, Space.s + 5) // spacing-exempt: lines up with the text view's first character, 5 pt in (its line fragment padding)
                        .padding(.trailing, Space.s)
                        .padding(.top, Space.s)
                        .allowsHitTesting(false)
                }
            }
            .overlay(field.strokeBorder(focused ? Brand.ink.opacity(0.35) : Color.primary.opacity(0.10),
                                        lineWidth: focused ? 1.5 : 1))
            .overlay(
                // The halo, just outside the field.
                RoundedRectangle(cornerRadius: Radius.control + 3, style: .continuous)
                    .strokeBorder(Brand.ink.opacity(focused ? 0.08 : 0), lineWidth: 3)
                    .padding(-3) // spacing-exempt: the halo's 3 pt stroke, just outside the field
                    .allowsHitTesting(false)
            )
            .animation(Motion.reduced ? nil : Motion.quick, value: focused)
    }
}

/// Shows a text editor's scroller only while there's something to scroll to. SwiftUI's `TextEditor` sits in an
/// `NSScrollView` that, for a mouse user (legacy scrollers), draws a scroller's track all the time, even round an empty
/// box. Used as the editor's background, so it has the editor's frame: the text view's scroll view under its centre is
/// the editor's, and is set to hide its scrollers when the text fits and to use overlay scrollers when it doesn't.
private struct OverlayScrollers: NSViewRepresentable {
    /// The editor's focus: a change sets the scroll view again, after SwiftUI's own update of it.
    let focused: Bool

    func makeNSView(context: Context) -> Probe { Probe() }

    func updateNSView(_ probe: Probe, context: Context) { probe.apply() }

    final class Probe: NSView {
        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            apply()
        }

        override func setFrameSize(_ newSize: NSSize) {
            super.setFrameSize(newSize)
            apply()
        }

        /// On the next turn of the run loop, once the editor is laid out.
        func apply() {
            DispatchQueue.main.async { [weak self] in
                guard let self, let window = self.window, self.bounds.width > 0, self.bounds.height > 0 else { return }
                let frame = self.convert(self.bounds, to: nil)
                guard let scroll = Self.textScrollView(in: window.contentView, at: NSPoint(x: frame.midX, y: frame.midY))
                else { return }
                if !scroll.autohidesScrollers { scroll.autohidesScrollers = true }
                if scroll.scrollerStyle != .overlay { scroll.scrollerStyle = .overlay }
            }
        }

        /// The first scroll view of a text view whose frame holds `point` (in window coordinates).
        private static func textScrollView(in view: NSView?, at point: NSPoint) -> NSScrollView? {
            guard let view else { return nil }
            for subview in view.subviews where !subview.isHidden {
                if let scroll = subview as? NSScrollView, scroll.documentView is NSTextView,
                   scroll.convert(scroll.bounds, to: nil).contains(point) {
                    return scroll
                }
                if let found = textScrollView(in: subview, at: point) { return found }
            }
            return nil
        }
    }
}

/// The vocabulary as chips, each with a ✕ to remove it, wrapping in rows, and a field at the end that adds what's typed
/// on Return (a pasted list is split at commas, 、 and line breaks). The stored value stays the comma-separated string
/// the prompts and `VocabularyHints` read; adding goes through `importVocabulary`, so duplicates and over-long terms are
/// left out as an import leaves them out. Under the vocabulary's first row, set in to its title (WO-34).
private struct VocabularyChips: View {
    @ObservedObject var settings: AppSettings
    @State private var entry = ""
    @State private var message: String?
    @FocusState private var fieldFocused: Bool

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            ChipFlow {
                ForEach(Array(settings.vocabularyList.enumerated()), id: \.offset) { index, term in
                    VocabularyChip(term: term) { remove(at: index) }
                }
                addField
            }
            if let message {
                Text(message).textStyle(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            }
        }
        .rowPadding(.leading, RowMetrics.textInset)
        .rowPadding(.trailing, RowMetrics.inset)
        .rowPadding(.bottom, Space.m)
    }

    /// The add field, the size of a chip: a + and the text in a dashed outline, solid ink while it has the focus.
    private var addField: some View {
        HStack(spacing: Space.xs) {
            Image(systemName: "plus")
                .font(.icon(IconSize.small, weight: .semibold))
                .foregroundStyle(.secondary)
                .accessibilityHidden(true)
            TextField(L("添加词条", "Add a term"), text: $entry, prompt: Text(L("添加词条", "Add a term")))
                .labelsHidden()
                .textFieldStyle(.plain)
                .textStyle(.body)
                .multilineTextAlignment(.leading)
                .focused($fieldFocused)
                .frame(width: 140)
                .onSubmit(add)
                .onChange(of: entry) {
                    // A typed separator ends the term, as a chip field does, and a pasted list goes in at once.
                    if entry.contains(where: Self.isSeparator) { add() }
                }
        }
        .padding(.horizontal, Space.m)
        .padding(.vertical, Space.xs)
        .overlay(
            Capsule().strokeBorder(fieldFocused ? Brand.ink.opacity(0.35) : Color.primary.opacity(0.18),
                                   style: StrokeStyle(lineWidth: 1, dash: fieldFocused ? [CGFloat]() : [3, 2]))
        )
        .contentShape(Capsule())
        .onTapGesture { fieldFocused = true }
        .animation(Motion.reduced ? nil : Motion.quick, value: fieldFocused)
    }

    static func isSeparator(_ character: Character) -> Bool {
        character == "," || character == "，" || character == "、" || character.isNewline
    }

    /// The terms in what was typed or pasted, split the way the vocabulary is plus the ideographic comma.
    static func terms(in text: String) -> [String] {
        text.split(whereSeparator: isSeparator)
            .map { $0.trimmingCharacters(in: .whitespaces) }
            .filter { !$0.isEmpty }
    }

    private func add() {
        let terms = Self.terms(in: entry)
        guard !terms.isEmpty else { entry = ""; return }
        let plan = settings.importVocabulary(terms)
        // What couldn't go in is said under the chips; the field keeps nothing either way.
        var leftOut = plan
        leftOut.added = []
        leftOut.known = 0
        message = plan.tooLong + plan.overLimit > 0 ? StylePage.importSummary(leftOut) : nil
        entry = ""
    }

    private func remove(at index: Int) {
        var list = settings.vocabularyList
        guard list.indices.contains(index) else { return }
        list.remove(at: index)
        settings.vocabulary = list.joined(separator: ", ")
        message = nil
    }
}

/// A vocabulary term: the term on the rows' neutral tile fill (`Brand.tile`, as a row's icon sits on), in a capsule, with
/// a ✕ that removes it (WO-34).
private struct VocabularyChip: View {
    let term: String
    let onRemove: () -> Void

    var body: some View {
        HStack(spacing: Space.xs) {
            Text(term).textStyle(.body).lineLimit(1).truncationMode(.middle)
            Button(action: onRemove) {
                Image(systemName: "xmark").font(.icon(IconSize.small, weight: .semibold))
                    .frame(width: 16, height: 16)
                    .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .foregroundStyle(.secondary)
            .help(L("移除 \(term)", "Remove \(term)"))
            .accessibilityLabel(L("移除 \(term)", "Remove \(term)"))
        }
        .padding(.leading, Space.m)
        .padding(.trailing, Space.xs)
        .padding(.vertical, Space.xs)
        .background(Capsule().fill(Brand.tile))
        .accessibilityElement(children: .contain)
    }
}

/// The snippets: a first row with how many there are and Add Snippet, then a row for each, opening into an editor in
/// place, and a new one's editor at the end (WO-34).
private struct SnippetList: View {
    @ObservedObject var settings: AppSettings
    /// The snippet open in the editor; a new one isn't in the list until it's saved.
    @State private var editing: Snippet?

    /// A new snippet is being written (it isn't in the list yet).
    private var addingNew: Bool {
        guard let editing else { return false }
        return !settings.snippets.contains { $0.id == editing.id }
    }

    var body: some View {
        CardRow(icon: "text.insert", title: Self.count(settings.snippets.count),
                subtitle: settings.snippets.isEmpty
                    ? L("例如：说「我的邮箱」，插入 name@example.com", "For example, say “my email” to insert name@example.com") : nil) {
            Button(L("添加快捷短语", "Add Snippet")) { editing = Snippet(trigger: "", expansion: "") }
                .rowButton()
                .disabled(addingNew)
        }
        ForEach(settings.snippets, id: \.id) { snippet in
            if editing?.id == snippet.id {
                // An editor is a panel of its own, not a row: its line starts at the rows' inset.
                CardDivider(inset: RowMetrics.inset)
                SnippetEditor(settings: settings, snippet: snippet) { editing = nil }
            } else {
                CardDivider()
                SnippetRow(snippet: snippet, onEdit: { editing = snippet }, onDelete: {
                    if editing?.id == snippet.id { editing = nil }
                    settings.deleteSnippet(snippet)
                })
            }
        }
        if let editing, addingNew {
            CardDivider(inset: RowMetrics.inset)
            SnippetEditor(settings: settings, snippet: editing) { self.editing = nil }
        }
    }

    /// The first row's title.
    static func count(_ count: Int) -> String {
        switch count {
        case 0: return L("还没有快捷短语", "No snippets yet")
        case 1: return L("1 个快捷短语", "1 snippet")
        default: return L("\(count) 个快捷短语", "\(count) snippets")
        }
    }
}

/// A snippet as a row: its trigger as the title, the start of what it inserts under it, and Edit and Delete. Clicking the
/// row edits it too.
private struct SnippetRow: View {
    let snippet: Snippet
    let onEdit: () -> Void
    let onDelete: () -> Void

    var body: some View {
        CardRow(icon: "note.text", title: snippet.trigger, subtitle: Self.preview(snippet.expansion)) {
            HStack(spacing: Space.xs) {
                Button(action: onEdit) { Image(systemName: "pencil") }
                    .buttonStyle(.borderless).foregroundStyle(.secondary)
                    .help(L("编辑快捷短语", "Edit snippet"))
                    .accessibilityLabel(L("编辑快捷短语", "Edit snippet"))
                Button(action: onDelete) { Image(systemName: "xmark.circle.fill") }
                    .buttonStyle(.borderless).foregroundStyle(.secondary)
                    .help(L("删除", "Delete"))
                    .accessibilityLabel(L("删除", "Delete"))
            }
        }
        .onTapGesture(perform: onEdit)
    }

    /// The expansion on one line (its line breaks as ↵), cut after 60 characters, so a long one doesn't fill the row.
    static func preview(_ expansion: String) -> String {
        let line = expansion.split(whereSeparator: \.isNewline).joined(separator: " ↵ ")
        return line.count > 60 ? String(line.prefix(60)) + "…" : line
    }
}

/// A snippet being written: its trigger, its expansion (several lines if need be), and why it can't be saved yet.
private struct SnippetEditor: View {
    @ObservedObject var settings: AppSettings
    let original: Snippet
    let onDone: () -> Void
    @State private var trigger: String
    @State private var expansion: String

    init(settings: AppSettings, snippet: Snippet, onDone: @escaping () -> Void) {
        self.settings = settings
        original = snippet
        self.onDone = onDone
        _trigger = State(initialValue: snippet.trigger)
        _expansion = State(initialValue: snippet.expansion)
    }

    /// Another snippet already has this trigger (compared the way dictations are searched for it).
    private var isTaken: Bool {
        let key = SnippetExpander.key(trigger)
        return !key.isEmpty && settings.snippets.contains { $0.id != original.id && SnippetExpander.key($0.trigger) == key }
    }

    private var canSave: Bool {
        !SnippetExpander.key(trigger).isEmpty && !expansion.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && !isTaken
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.s) {
            TextField(L("触发词，比如：我的邮箱", "Trigger, e.g. my email"), text: $trigger, prompt: Text(L("触发词，比如：我的邮箱", "Trigger, e.g. my email")))
                .labelsHidden()
                .multilineTextAlignment(.leading)
                .textFieldStyle(.roundedBorder)
                .onChange(of: trigger) {
                    if trigger.count > SnippetExpander.maxTriggerLength { trigger = String(trigger.prefix(SnippetExpander.maxTriggerLength)) }
                }
            // The page's one field look for text of several lines (the clean-up preferences' and the style note's).
            NoteEditor(text: $expansion, placeholder: L("替换成的内容，可以多行", "What goes in instead (can be several lines)"), height: 100)
                .onChange(of: expansion) {
                    if expansion.count > SnippetExpander.maxExpansionLength {
                        expansion = String(expansion.prefix(SnippetExpander.maxExpansionLength))
                    }
                }
            HStack(spacing: Space.s) {
                if isTaken {
                    Text(L("已经有这个触发词了", "That trigger is already in use"))
                        .textStyle(.caption).foregroundStyle(.orange)
                }
                Spacer()
                Button(L("取消", "Cancel"), action: onDone)
                Button(L("保存", "Save")) {
                    // The expansion exactly as written, indentation and final line break included.
                    settings.saveSnippet(Snippet(id: original.id, trigger: trigger.trimmingCharacters(in: .whitespacesAndNewlines),
                                                 expansion: expansion))
                    onDone()
                }
                // The accent, as Windows' Save.
                .buttonStyle(.borderedProminent)
                .disabled(!canSave)
            }
            .rowButton()
        }
        .rowPadding(.horizontal, RowMetrics.inset)
        .rowPadding(.vertical, Space.m) // as Windows (WO-27)
    }
}

/// A term learned from a correction, as a row: the term, how it was misheard under it, when, and a ✕ that forgets it.
private struct LearnedTermRow: View {
    let learned: LearnedTerm
    let onForget: () -> Void

    var body: some View {
        CardRow(icon: "character.book.closed", title: learned.term,
                subtitle: L("听成了 ", "heard as ") + learned.heardAs.map { "“\($0)”" }.joined(separator: L("、", ", "))) {
            HStack(spacing: Space.s) {
                Text(learned.date.appFormatted(date: .abbreviated)).textStyle(.caption).foregroundStyle(.tertiary)
                Button(action: onForget) { Image(systemName: "xmark.circle.fill") }
                    .buttonStyle(.borderless).foregroundStyle(.secondary)
                    .help(L("从词汇表删除，以后不再自动学习", "Remove from the vocabulary and never learn it again"))
                    .accessibilityLabel(L("从词汇表删除，以后不再自动学习", "Remove from the vocabulary and never learn it again"))
            }
        }
    }
}

extension DictationRecord.Status {
    var label: String {
        switch self {
        case .done: return L("完成", "Done")
        case .polishFailed: return L("未整理", "Not cleaned up")
        case .failed: return L("失败", "Failed")
        case .cancelled: return L("已取消", "Cancelled")
        case .recording, .processing: return L("进行中", "In progress")
        }
    }

    var color: Color {
        switch self {
        case .done: return .green
        case .polishFailed: return .orange
        case .failed: return .red
        case .cancelled: return .gray
        // The brand's state roles (DESIGN.md): amber while the voice is taken, crimson while it's being worked on,
        // as the menu-bar pill.
        case .recording: return Brand.voice
        case .processing: return Brand.caret
        }
    }
}

extension Double {
    var durationLabel: String {
        let seconds = Int(self.rounded())
        return seconds >= 60 ? String(format: "%d:%02d", seconds / 60, seconds % 60) : "\(seconds)s"
    }
}
