import AppKit
import Combine
import SwiftUI
import TypelessCore

// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

/// The guide on the very first launch: welcome, an API key, a first dictation, done. It is shown once; whether it
/// was finished, skipped or closed, later launches start as usual.
enum Onboarding {
    static let shownKey = "didShowOnboarding"

    /// Whether this launch shows the guide. Someone updating from a version without it already has a working
    /// setup, so for them it's marked as seen instead.
    static func shouldShow(_ settings: AppSettings) -> Bool {
        guard !UserDefaults.standard.bool(forKey: shownKey) else { return false }
        if settings.speechReady {
            markShown()
            return false
        }
        return true
    }

    static func markShown() { UserDefaults.standard.set(true, forKey: shownKey) }

    /// Starts without a key: speech-to-text on this Mac, its model fetched now for the spoken language. The clean-up
    /// stays as it is, and runs once its provider has a key.
    @MainActor static func useOnDevice(_ settings: AppSettings) {
        settings.speechEngine = .onDevice
        let language = settings.sttLanguage
        Task { @MainActor in
            if let locale = await OnDeviceModels.locale(for: language) { OnDeviceModels.shared.install(locale) }
        }
    }

    /// The providers offered, recommended first. Each of them does both steps; the rest are in Settings → AI providers.
    static let providers: [ProviderID] = [.openrouter, .openai, .groq, .siliconflow]

    /// The provider's own defaults, the same ones Settings starts from (with an OpenRouter key: Microsoft
    /// MAI-Transcribe for speech-to-text, Gemini 3.1 Flash Lite for clean-up).
    static func models(for id: ProviderID) -> (stt: String, chat: String) {
        (id.defaultSTTModel, id.defaultChatModel)
    }

    /// Uses this provider and key for both speech-to-text and clean-up.
    static func apply(_ id: ProviderID, key: String, to settings: AppSettings) {
        let models = models(for: id)
        settings.setAPIKey(key, for: id)
        settings.speechEngine = .provider
        settings.sttProvider = id
        settings.sttModel = models.stt
        settings.polishProvider = id
        settings.polishModel = models.chat
    }

    /// The shortcut as one large key: a combination's last key with the others under it ("Space" over "⌥ +"), a
    /// one-sided modifier's key with its side under it ("⌘" over "Right"), or the key alone ("Fn").
    static func largeKey(_ caps: [String]) -> (text: String, detail: String?) {
        guard let last = caps.last else { return ("?", nil) }
        if caps.count > 1 { return (last, caps.dropLast().joined(separator: " ") + " +") }
        for side in [L("左", "Left "), L("右", "Right ")] where last.hasPrefix(side) && last.count > side.count {
            return (String(last.dropFirst(side.count)), side.trimmingCharacters(in: .whitespaces))
        }
        return (last, nil)
    }
}

enum OnboardingStep: Int, CaseIterable {
    case welcome, provider, tryIt, done
}

/// The guide's own window; closing it at any step ends the guide.
@MainActor
final class OnboardingWindowController: NSObject, NSWindowDelegate {
    private var window: NSWindow?
    private let controller: SessionController
    private let onClose: () -> Void

    init(controller: SessionController, onClose: @escaping () -> Void) {
        self.controller = controller
        self.onClose = onClose
    }

    var isShown: Bool { window != nil }

    func bringToFront() {
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
    }

    func show() {
        // Marked as soon as it appears, so it never comes back, however this launch ends.
        Onboarding.markShown()
        let view = OnboardingView(controller: controller, finish: { [weak self] in self?.window?.close() })
        let window = Self.makeWindow(view)
        window.delegate = self
        window.center()
        self.window = window
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
    }

    static func makeWindow(_ view: OnboardingView) -> NSWindow {
        let window = NSWindow(
            contentRect: NSRect(origin: .zero, size: OnboardingView.size),
            styleMask: [.titled, .closable, .fullSizeContentView],
            backing: .buffered,
            defer: false
        )
        window.titlebarAppearsTransparent = true
        window.titleVisibility = .hidden
        window.title = "OpenTypeless"
        window.isMovableByWindowBackground = true
        window.contentViewController = NSHostingController(rootView: view)
        window.setContentSize(OnboardingView.size)
        window.isReleasedWhenClosed = false
        return window
    }

    func windowWillClose(_ notification: Notification) {
        window = nil
        controller.triesOnDevice = false
        onClose()
    }
}

struct OnboardingView: View {
    static let size = NSSize(width: 640, height: 580)

    @ObservedObject private var settings = AppSettings.shared
    private let controller: SessionController
    @State private var step: OnboardingStep
    @State private var provider: ProviderID = .openrouter
    /// The On-device tile is chosen instead of a provider: no key, the recognizer on this Mac.
    @State private var onDevice = false
    @State private var key = ""
    /// The try step dictates with the recognizer on this Mac, without a key and without changing the setting (WO-183).
    @State private var triesOnDevice = false
    /// Snapshots only (`onboarding-en-3-permission.png`): the try step as it is while the permissions are missing.
    private let permissionsMissing: Bool
    private let finish: () -> Void

    init(controller: SessionController, step: OnboardingStep = .welcome, permissionsMissing: Bool = false,
         finish: @escaping () -> Void) {
        self.controller = controller
        _step = State(initialValue: step)
        self.permissionsMissing = permissionsMissing
        self.finish = finish
    }

    private var trimmedKey: String { key.trimmingCharacters(in: .whitespacesAndNewlines) }

    /// Nothing to try with: no key, and the recognizer on this Mac isn't standing in for one.
    private var needsKey: Bool { !settings.speechReady && !triesOnDevice && !permissionsMissing }

    var body: some View {
        VStack(spacing: 0) {
            StepDots(current: step).padding(.top, Space.xxl + Space.xs)
            // Every step scrolls, as on Windows, and the footer (Continue) stays outside it: a long language or both
            // permission rows on the try step make a step taller than the room, which would otherwise be clipped.
            ScrollView(.vertical) {
                Group {
                    switch step {
                    case .welcome: WelcomeStep()
                    case .provider: ProviderStep(settings: settings, provider: $provider, onDevice: $onDevice, key: $key, save: saveKey)
                    case .tryIt: TryStep(settings: settings, controller: controller, needsKey: needsKey,
                                           permissionsMissing: permissionsMissing, addKey: { go(.provider) },
                                           tryOnDevice: tryOnDevice)
                    case .done: DoneStep(settings: settings, openModes: openModes, openYourModes: openYourModes)
                    }
                }
                .frame(maxWidth: .infinity)
            }
            .scrollBounceBehavior(.basedOnSize)
            // WO-126: its probed texts are this step's, as `onboarding-<lang>-<n>.png` names it (`FitProbe.Scope`).
            .fitProbeScope("onboarding-\(step.rawValue + 1)")
            .id(step)
            .transition(.asymmetric(insertion: .move(edge: .trailing).combined(with: .opacity),
                                    removal: .move(edge: .leading).combined(with: .opacity)))
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            footer
        }
        .frame(width: Self.size.width, height: Self.size.height)
        .background { StepsWash() }
        .ignoresSafeArea()
    }

    @ViewBuilder private var footer: some View {
        HStack {
            switch step {
            case .welcome:
                SkipButton(title: L("跳过引导", "Skip the tour"), action: finish)
                Spacer()
                Button(L("继续", "Continue")) { go(.provider) }
                    .buttonStyle(InkButtonStyle())
                    .keyboardShortcut(.defaultAction)
            case .provider:
                SkipButton(title: L("稍后设置", "Set up later"), action: { go(.tryIt) })
                Spacer()
                // As on Windows: with the On-device tile chosen, the button says what it does.
                Button(onDevice ? L("使用设备端识别", "Use on-device recognition") : L("继续", "Continue"), action: proceed)
                    .buttonStyle(InkButtonStyle())
                    .keyboardShortcut(.defaultAction)
                    .disabled(!onDevice && trimmedKey.isEmpty)
            case .tryIt:
                // One way on (WO-193): a Skip beside it did the same.
                Spacer()
                Button(needsKey ? L("不试了，继续", "Continue without trying") : L("继续", "Continue")) { go(.done) }
                    .buttonStyle(InkButtonStyle())
            case .done:
                Spacer()
                Button(L("开始使用", "Start dictating"), action: finish).buttonStyle(InkButtonStyle())
            }
        }
        .padding(.horizontal, StepFrame.side)
        .padding(.bottom, Space.xl)
        .frame(height: 76)
    }

    /// The last step's "Set them up in Keys & modes ›" (WO-108): the guide closes, as Start dictating closes it, and
    /// Settings opens on Keys & modes' Modes (the `.openSettings` notification, as the capsule's links open a page).
    private func openModes() {
        finish()
        NotificationCenter.default.post(name: .openSettings, object: nil,
                                        userInfo: ["page": SettingsPage.keys.rawValue, "section": HomeMode.sectionTitle])
    }

    /// The last step's "Your modes" (WO-138): the guide closes, and Settings lands on Keys & modes › Your modes, as the
    /// panel's Your modes tile lands.
    private func openYourModes() {
        finish()
        NotificationCenter.default.post(name: .openSettings, object: nil, userInfo: [
            "page": SettingsPage.keys.rawValue, "section": HomeMode.sectionTitle, "row": L("你的模式", "Your modes"),
        ])
    }

    /// The provider step's Continue: the key for the chosen provider, or recognition on this Mac.
    private func proceed() {
        if onDevice {
            Onboarding.useOnDevice(settings)
            go(.tryIt)
        } else {
            saveKey()
        }
    }

    private func saveKey() {
        guard !trimmedKey.isEmpty else { return }
        Onboarding.apply(provider, key: trimmedKey, to: settings)
        controller.refreshModelInfo()
        go(.tryIt)
    }

    /// The try step's "Try on this Mac" (WO-183): dictations made on that step are recognised here. Nothing is stored: it
    /// ends as the step is left or the guide closes.
    private func tryOnDevice() {
        controller.triesOnDevice = true
        triesOnDevice = true
    }

    private func go(_ next: OnboardingStep) {
        controller.triesOnDevice = false
        triesOnDevice = false
        withAnimation(Motion.reduced ? nil : Motion.emphasized) { step = next }
    }
}

/// Where the guide is: the current step an ink capsule, the others small dots.
private struct StepDots: View {
    let current: OnboardingStep

    var body: some View {
        HStack(spacing: Space.s) {
            ForEach(OnboardingStep.allCases, id: \.self) { step in
                Capsule()
                    .fill(step == current ? AnyShapeStyle(Brand.ink) : AnyShapeStyle(Color.primary.opacity(0.15)))
                    .frame(width: step == current ? 18 : 6, height: 6)
            }
        }
        .animation(Motion.reduced ? nil : Motion.standard, value: current)
        .accessibilityElement()
        .accessibilityLabel(L("第 \(current.rawValue + 1) 步，共 \(OnboardingStep.allCases.count) 步",
                              "Step \(current.rawValue + 1) of \(OnboardingStep.allCases.count)"))
    }
}

private struct SkipButton: View {
    let title: String
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Text(title)
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
                .padding(.horizontal, Space.m)
                .padding(.vertical, Space.xs)
        }
        .buttonStyle(HoverButtonStyle())
        // Its text, not its padding, at the steps' side, as far in as Continue is at the other (WO-193).
        .padding(.leading, -Space.m)
    }
}

/// The frame every step keeps (WO-183): this much at each side, and every title at the same height.
private enum StepFrame {
    static let side: CGFloat = 44
    static let titleTop: CGFloat = 20
}

/// Title and subtitle at the top of a step, the title at the same height on every one (WO-183).
private struct StepHeader: View {
    let title: String
    let subtitle: String

    var body: some View {
        VStack(spacing: Space.s) {
            Text(title).textStyle(.title).accessibilityAddTraits(.isHeader).fitProbe(title, .title)
            Text(subtitle)
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
                .multilineTextAlignment(.center)
                .fixedSize(horizontal: false, vertical: true)
                .fitProbe(subtitle, .body)
                .frame(maxWidth: 520)
        }
        .padding(.top, StepFrame.titleTop)
    }
}

// MARK: - The wash behind the steps

/// Behind every step (round 9, "Ember Stage"): the stage's amber wash (`stage.tint`) at the top, clear by 45 % of the way
/// down. The mark's watermark that stood behind the top-right is gone (round 9b judge, must-fix 1): with the steps centred
/// in a 520-pt column no size or place of it cleared the title, the tagline and the hints, and without the caret's colour
/// its bars read as grey blobs. Step 1's tile already shows the mark.
private struct StepsWash: View {
    var body: some View {
        LinearGradient(stops: [Gradient.Stop(color: Brand.stageTint, location: 0),
                               Gradient.Stop(color: Brand.stageTint.opacity(0), location: 0.45)],
                       startPoint: .top, endPoint: .bottom)
            .allowsHitTesting(false)
            .accessibilityHidden(true)
    }
}

// MARK: - Welcome

/// The first step shows rather than tells (round 9 §4.11): the name with the app's tile beside it, at the height of every
/// step's title (WO-183: over the name, the tile put it 110 lower than the next step's), the promise, then a dictation as
/// it was said and as it lands, and three chips for what the app is.
private struct WelcomeStep: View {
    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: Space.s) {
                AppTile(size: 32)
                Text("OpenTypeless")
                    .textStyle(.title)
                    .accessibilityAddTraits(.isHeader)
                    .fitProbe("OpenTypeless", .title)
            }
            .padding(.top, StepFrame.titleTop)
            Text(L("按住一个键说话，松开后整理好的文字就出现在光标处。", "Hold a key and speak. Let go, and clean text appears at your cursor."))
                .textStyle(.title2)
                .foregroundStyle(Sheet.secondary)
                .multilineTextAlignment(.center)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: BeforeAfterCard.width)
                .padding(.top, Space.s)
            BeforeAfterCard()
                .padding(.top, Space.xxxl)
            HStack(spacing: Space.s) {
                MetaChip(text: L("按住说话", "Hold to talk"), symbol: "mic")
                MetaChip(text: UiLines.aiCleanUp, symbol: "sparkles")
                MetaChip(text: UiLines.openSourceShort, symbol: "chevron.left.forwardslash.chevron.right")
            }
            .padding(.top, Space.xl)
            Spacer(minLength: Space.l)
        }
        .padding(.horizontal, StepFrame.side)
    }
}

/// A dictation before and after clean-up, on one card: what was said (the clean-up strength sample's raw line), its
/// fillers struck through one by one, 120 ms apart, and under it the cleaned line sliding in, in reading ink. The
/// strikes are `CleanupDiff`'s removed runs, as History draws them. The result is Standard's, the strength the app starts
/// with (WO-183: Polished's says it a little differently, which the app wouldn't); the words that stay are in the primary
/// colour, only the dropped ones are grey. With Reduce Motion, and in the snapshots, it is
/// drawn finished.
private struct BeforeAfterCard: View {
    static let width: CGFloat = 520
    static let height: CGFloat = 132

    @State private var struck = 0
    @State private var cleanedShown = false

    private let raw = UiLines.strengthSampleRaw
    private let cleaned = UiLines.strengthSampleStandard

    /// The raw line's runs, each with the step at which it's struck (0: never): each step strikes a removed run's words
    /// or mark, and the whitespace round them stays plain.
    private var runs: [(text: String, step: Int)] {
        let segments = CleanupDiff.diff(raw: raw, cleaned: cleaned) ?? [CleanupDiff.Segment(.same, raw)]
        var runs: [(text: String, step: Int)] = []
        var step = 0
        for segment in segments where segment.kind != .added {
            if segment.kind == .removed {
                // The words struck, the spaces round them never (round 13a: "~~um so ~~I").
                let parts = CleanupDiff.strikeParts(segment.text)
                if !parts.body.isEmpty { step += 1 }
                if !parts.lead.isEmpty { runs.append((parts.lead, 0)) }
                if !parts.body.isEmpty { runs.append((parts.body, step)) }
                if !parts.trail.isEmpty { runs.append((parts.trail, 0)) }
            } else {
                runs.append((segment.text, 0))
            }
        }
        return runs
    }

    private var steps: Int { runs.reduce(0) { max($0, $1.step) } }

    private var rawLine: Text {
        runs.reduce(Text(verbatim: "")) { line, run in
            let isStruck = run.step > 0 && run.step <= struck
            return line + Text(verbatim: run.text)
                .strikethrough(isStruck)
                .foregroundColor(isStruck ? Sheet.secondary : Color.primary)
        }
    }

    var body: some View {
        FeatureCard {
            HStack(alignment: .firstTextBaseline, spacing: Space.m) {
                Image(systemName: "waveform")
                    .font(.icon(IconSize.medium))
                    .foregroundStyle(Brand.voiceFill)
                    .frame(width: IconSize.hero)
                rawLine
                    .textStyle(.body)
                    .fixedSize(horizontal: false, vertical: true)
            }
            HStack(alignment: .firstTextBaseline, spacing: Space.m) {
                Image(systemName: "text.cursor")
                    .font(.icon(IconSize.medium))
                    .foregroundStyle(Brand.caret)
                    .frame(width: IconSize.hero)
                Text(cleaned)
                    .textStyle(.reading)
                    .foregroundStyle(.primary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            .opacity(cleanedShown ? 1 : 0)
            .offset(y: cleanedShown ? 0 : Space.s)
        }
        .frame(width: Self.width)
        .frame(minHeight: Self.height)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(Text(verbatim: "\(raw) → \(cleaned)"))
        .task { await play() }
    }

    private func play() async {
        guard !Motion.reduced, !UISnapshots.active else {
            struck = steps
            cleanedShown = true
            return
        }
        try? await Task.sleep(nanoseconds: 600_000_000)
        for step in 0..<steps {
            struck = step + 1
            try? await Task.sleep(nanoseconds: 120_000_000)
        }
        withAnimation(Motion.emphasized) { cleanedShown = true }
    }
}

// MARK: - Provider

private struct ProviderStep: View {
    @ObservedObject var settings: AppSettings
    @Binding var provider: ProviderID
    @Binding var onDevice: Bool
    @Binding var key: String
    let save: () -> Void
    @FocusState private var keyFocused: Bool

    var body: some View {
        VStack(spacing: Space.xl) {
            StepHeader(title: L("连接服务商", "Connect a provider"),
                       subtitle: L("录音会用你自己的 API Key 发给你选的服务商转写和整理。推荐 OpenRouter：一个 Key 就能同时用于两步。",
                                   "Your recording goes to a provider you choose, with your own API key. OpenRouter is recommended: one key covers both transcription and clean-up."))

            // The providers, recommended first, and last the recognizer on this Mac: no key at all.
            HStack(spacing: Space.s) {
                ForEach(Onboarding.providers) { id in
                    ProviderTile(provider: id, name: id == .siliconflow ? L("硅基流动", "SiliconFlow") : id.displayName,
                                 caption: id == .openrouter ? L("推荐", "Recommended") : nil,
                                 selected: !onDevice && provider == id) {
                        provider = id
                        onDevice = false
                    }
                }
                ProviderTile(provider: nil, name: L("设备端", "On-device"), caption: L("不用 Key", "No key"), selected: onDevice) {
                    onDevice = true
                }
            }
            .fixedSize(horizontal: false, vertical: true)
            // One group for VoiceOver, named like the Windows tiles' RadioButtons (WO-14 review).
            .accessibilityElement(children: .contain)
            .accessibilityLabel(L("连接服务商", "Connect a provider"))

            if onDevice {
                OnDeviceCard(settings: settings)
            } else {
                Card {
                    HStack(spacing: Space.s) {
                        // The app's field look (a hairline at rest, a soft ink ring when focused), not the system's
                        // rounded border, whose focus ring is the near-black accent.
                        SecureField("", text: $key)
                            .fieldPrompt(provider.keyPlaceholder, isEmpty: key.isEmpty, isLabel: true)
                            .textFieldStyle(.plain)
                            .focused($keyFocused)
                            .onSubmit(save)
                            .textStyle(.body)
                            .padding(.horizontal, Space.s)
                            .padding(.vertical, Space.xs)
                            .background(RoundedRectangle(cornerRadius: Radius.control, style: .continuous)
                                .fill(Sheet.controlFill))
                            .onboardingFieldRing(focused: keyFocused, cornerRadius: Radius.control)
                        Button(L("粘贴", "Paste")) {
                            if let text = NSPasteboard.general.string(forType: .string) { key = text }
                        }
                    }
                    .padding(Space.m)
                    if let url = provider.keysURL {
                        CardDivider(inset: 0)
                        HStack(spacing: Space.xs) {
                            Text(L("还没有 Key？", "No key yet?")).foregroundStyle(Sheet.secondary)
                            Link(destination: url) {
                                Label(L("去 \(provider.displayName) 创建一个", "Create one at \(provider.displayName)"), systemImage: "arrow.up.right.square")
                                    .foregroundStyle(Brand.ink)
                            }
                            // An ink link (not the system accent), recognisable by its ↗ glyph.
                            .tint(Brand.ink)
                            Spacer()
                        }
                        .textStyle(.caption)
                        .padding(.horizontal, Space.m)
                        .padding(.vertical, Space.s)
                    }
                }

                ModelSummary(provider: provider)
            }
        }
        .padding(.horizontal, StepFrame.side)
        .frame(maxHeight: .infinity, alignment: .top)
        // A key saved earlier (coming back from the next step) is filled in again.
        .onChange(of: provider, initial: true) { key = settings.savedAPIKey(for: provider) }
    }
}

/// A choice on the provider step (round 9 §4.11): the provider's monogram (32, on its hue; a shield on the neutral tile for
/// On-device), the name and a line under it (a non-breaking space keeps the height when there's none), on the card's
/// fill, about 104 × 72. Chosen, it gets a 2 pt ink ring and its line turns ink; the fill stays.
private struct ProviderTile: View {
    static let markSide: CGFloat = 32
    static let minHeight: CGFloat = 72

    /// Nil: the On-device tile.
    let provider: ProviderID?
    let name: String
    let caption: String?
    let selected: Bool
    let action: () -> Void

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.keycapLarge, style: .continuous)
        Button(action: action) {
            VStack(spacing: 2) {
                mark.padding(.bottom, Space.xs)
                Text(name)
                    .textStyle(.headline)
                    .foregroundStyle(.primary)
                    .multilineTextAlignment(.center)
                    .lineLimit(2)
                    .fixedSize(horizontal: false, vertical: true)
                Text(caption ?? "\u{00A0}")
                    .textStyle(.caption)
                    .foregroundStyle(selected ? AnyShapeStyle(Brand.ink) : AnyShapeStyle(Sheet.secondary))
                    .lineLimit(1)
            }
            .frame(maxWidth: .infinity, minHeight: Self.minHeight, maxHeight: .infinity)
            .padding(.horizontal, Space.xs)
            .padding(.vertical, Space.s)
            .background(shape.fill(Theme.cardFill))
            .overlay(shape.strokeBorder(selected ? Brand.ink : Theme.hairline, lineWidth: selected ? 2 : 1))
            .contentShape(shape)
        }
        .buttonStyle(.plain)
        .accessibilityLabel(caption.map { "\(name), \($0)" } ?? name)
        .accessibilityAddTraits(selected ? [.isSelected] : [])
    }

    @ViewBuilder private var mark: some View {
        if let provider {
            ProviderMark.view(provider, size: Self.markSide)
        } else {
            Image(systemName: "lock.shield")
                .font(.icon(IconSize.medium))
                .foregroundStyle(Sheet.secondary)
                .frame(width: Self.markSide, height: Self.markSide)
                .background(RoundedRectangle(cornerRadius: Radius.tile, style: .continuous).fill(Brand.tile))
                .accessibilityHidden(true)
        }
    }
}

/// In place of the key and the models while the On-device tile is chosen: what it is, and its speech model. As on
/// Windows, there's no clean-up row: clean-up stays as it is, and runs once its provider has a key.
private struct OnDeviceCard: View {
    @ObservedObject var settings: AppSettings

    var body: some View {
        Card {
            CardRow(icon: "lock.shield", title: L("设备端", "On-device"),
                    subtitle: L("免费、离线；准确率不如云端模型。", "Free and offline; less accurate than cloud models."),
                    help: L("语音在这台 Mac 上识别，录音不会离开电脑。文字整理仍然需要一个服务商；没有的话，文字会按原话插入。",
                            "Speech is recognised on this Mac; your recordings never leave it. Clean-up still needs a provider; without one, your words go in as spoken.")) {
                EmptyView()
            }
            CardDivider(inset: RowMetrics.textInset)
            CardRow(icon: "arrow.down.circle", title: L("语音模型", "Speech model"),
                    subtitle: L("macOS 自带，第一次使用时下载。", "Built into macOS; downloaded the first time you use it.")) {
                Text(languageName).textStyle(.caption).foregroundStyle(Sheet.secondary)
            }
        }
    }

    /// The spoken language, whose model is fetched.
    private var languageName: String {
        guard let language = AppLanguage.supported.first(where: { $0.rawValue == settings.sttLanguage }) else {
            return L("自动检测", "Auto-detect")
        }
        return language == .zh ? "中文" : language.nativeName
    }
}

/// The two models the chosen provider will be set up with.
private struct ModelSummary: View {
    let provider: ProviderID

    var body: some View {
        let models = Onboarding.models(for: provider)
        VStack(alignment: .leading, spacing: Space.s) {
            Card {
                row(icon: "waveform", title: L("语音转文字", "Speech to text"), model: models.stt)
                CardDivider(inset: Self.textInset)
                row(icon: "text.badge.checkmark", title: L("文字整理", "Clean-up"), model: models.chat)
            }
            Text(L("之后可以随时在「设置 → AI 服务商」里更换。", "You can change them any time in Settings → AI providers."))
                .textStyle(.caption)
                .foregroundStyle(Sheet.secondary)
                .padding(.horizontal, Space.xs)
        }
    }

    /// Where a row's title starts: the padding, the badge and the gap after it.
    private static let textInset: CGFloat = Space.m + 24 + Space.m

    /// A step, and its model behind the mark of who makes it (3.0: its logo, `ProviderMark`).
    private func row(icon: String, title: String, model: String) -> some View {
        return HStack(spacing: Space.m) {
            IconBadge(symbol: icon, size: 24)
            Text(title).textStyle(.body)
            Spacer()
            HStack(spacing: Space.s) {
                ProviderMark.view(model: model, provider: provider, size: RowMetrics.iconSide)
                Text(model).textStyle(.caption).foregroundStyle(Sheet.secondary).textSelection(.enabled)
            }
        }
        .padding(.horizontal, Space.m)
        .padding(.vertical, Space.s)
    }
}

// MARK: - Try it

/// The first dictation (WO-183): what stands in its way first, a missing permission, then either the way to a key (with
/// none, a key and a box would invite someone to try what can't work) over an example of what will come of it (WO-210), or
/// the shortcut as one large key and the box the words land in.
private struct TryStep: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var controller: SessionController
    let needsKey: Bool
    let permissionsMissing: Bool
    let addKey: () -> Void
    let tryOnDevice: () -> Void
    @ObservedObject private var history = HistoryStore.shared
    @State private var text = ""
    @State private var error: String?
    @State private var started = Date()
    @State private var micGranted = Permissions.microphoneGranted
    @State private var axGranted = Permissions.accessibilityGranted
    /// The spoken language's model is on this Mac already, so a try without a key works at once.
    @State private var onDeviceReady = false
    @FocusState private var focused: Bool
    private let timer = Timer.publish(every: 1, on: .main, in: .common).autoconnect()

    private var needsMicrophone: Bool { permissionsMissing || !micGranted }
    private var needsAccessibility: Bool { permissionsMissing || !axGranted }

    var body: some View {
        VStack(spacing: Space.l) {
            StepHeader(title: L("试一试", "Try it out"), subtitle: subtitle)
            if needsMicrophone || needsAccessibility { permissionsCard }
            if needsKey {
                keyNotice
                example
            } else {
                shortcut
                box
                status.frame(height: 18)
            }
        }
        .padding(.horizontal, StepFrame.side)
        .frame(maxHeight: .infinity, alignment: .top)
        .onAppear {
            started = Date()
            focused = true
            if !Permissions.microphoneAsked { Permissions.requestMicrophone { _ in micGranted = Permissions.microphoneGranted } }
        }
        .task {
            // Never in the snapshots, whose picture would depend on the machine's models.
            guard !UISnapshots.active, let locale = await OnDeviceModels.locale(for: settings.sttLanguage) else { return }
            onDeviceReady = await OnDeviceModels.isInstalled(locale)
        }
        .onReceive(timer) { _ in
            micGranted = Permissions.microphoneGranted
            axGranted = Permissions.accessibilityGranted
        }
        .onChange(of: needsKey) {
            // The box has just come in the notice's place: the words go into it.
            if !needsKey { DispatchQueue.main.async { focused = true } }
        }
        .onChange(of: history.changeCount) { checkLatest() }
    }

    private var subtitle: String {
        if needsKey {
            return L("先填写一个 API Key，就能在这里说一句话试试。", "Add an API key first, then say something here and watch it land.")
        }
        return L("点一下下面的框，按住 \(settings.hotkey.displayName) 说一句话，松开后文字就会出现在这里。",
                 "Click in the box below, hold \(settings.hotkey.displayName) and say something. Let go, and your words appear here.")
    }

    /// The shortcut as one large key, lit amber while it's held (round 9 §4.11, as on Shortcut), and right under it,
    /// centred, the one caveat about it (not while a permission is missing: that comes first, and needs the room).
    private var shortcut: some View {
        VStack(spacing: Space.s) {
            LargeKey(caps: settings.hotkey.keyCaps, held: controller.state == .recording)
            if settings.hotkey == .fn, !needsMicrophone, !needsAccessibility {
                (Text(L("轻点 Fn 会弹出表情面板？", "Tapping Fn opens the emoji picker?"))
                    .font(TextStyle.caption.font())
                    .foregroundStyle(Sheet.secondary)
                + Text(" ")
                + Text(L("在「键盘设置」里把「按下 🌐 键时」设为「不执行任何操作」。",
                         "In Keyboard Settings, set “Press 🌐 key to” to “Do Nothing”."))
                    .font(TextStyle.caption.font())
                    .foregroundStyle(Sheet.secondary))
                    .multilineTextAlignment(.center)
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: BeforeAfterCard.width)
            }
        }
    }

    /// Where the first dictation lands.
    private var box: some View {
        TextEditor(text: $text)
            .textStyle(.body)
            .scrollContentBackground(.hidden)
            .scrollIndicators(.never)
            .focused($focused)
            .padding(Space.s)
            // Lined up with the text view's first character, 5 pt in (its line fragment padding).
            .modifier(FieldPrompt(prompt: L("你说的话会出现在这里…", "Your words will appear here…"), isEmpty: text.isEmpty,
                                  alignment: .topLeading,
                                  insets: EdgeInsets(top: Space.s, leading: Space.s + 5, bottom: 0, trailing: Space.s),
                                  style: .body, wraps: true))
        .frame(height: needsMicrophone || needsAccessibility ? 88 : 120)
        .background(RoundedRectangle(cornerRadius: Radius.banner, style: .continuous).fill(Sheet.controlFill))
        .onboardingFieldRing(focused: focused, cornerRadius: Radius.banner)
    }

    /// What nothing works without, before the box (WO-183).
    private var permissionsCard: some View {
        Card {
            if needsMicrophone {
                CardRow(icon: "mic", title: L("麦克风", "Microphone"),
                        subtitle: L("用来录下你的语音", "To record your voice")) {
                    Button(L("授权…", "Grant…")) {
                        if Permissions.microphoneAsked { Permissions.openMicrophoneSettings() }
                        Permissions.requestMicrophone { _ in micGranted = Permissions.microphoneGranted }
                    }
                    .controlSize(.small)
                }
            }
            if needsMicrophone && needsAccessibility { CardDivider(inset: RowMetrics.textInset) }
            if needsAccessibility {
                CardRow(icon: "accessibility", title: L("辅助功能", "Accessibility"),
                        subtitle: L("用来监听快捷键，并把文字粘贴到光标处", "To listen for the shortcut and paste text at the cursor")) {
                    Button(L("授权…", "Grant…")) {
                        Permissions.promptAccessibility()
                        Permissions.openAccessibilitySettings()
                    }
                    .controlSize(.small)
                }
            }
        }
    }

    /// In the box's place while there's no key: what's missing and the ways on (WO-183), on the warning tint, as the
    /// menu-bar panel's notices and the same as Windows'.
    private var keyNotice: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.card, style: .continuous)
        let message = L("还没有填写 API Key，听写暂时用不了。", "There's no API key yet, so dictation can't work.")
        return HStack(alignment: .firstTextBaseline, spacing: Space.m) {
            Image(systemName: "key.fill")
                .font(.icon(IconSize.medium))
                .foregroundStyle(Brand.warning)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: Space.m) {
                Text(message)
                    .textStyle(.body)
                    .fixedSize(horizontal: false, vertical: true)
                    .fitProbe(message, .body)
                HStack(spacing: Space.s) {
                    Button(L("填写 API Key", "Add a key"), action: addKey)
                        .buttonStyle(InkButtonStyle(prominent: true, large: false))
                    if onDeviceReady {
                        Button(L("在这台 Mac 上试试", "Try on this Mac"), action: tryOnDevice)
                            .buttonStyle(InkButtonStyle(prominent: false, large: false))
                            .help(L("用这台 Mac 上的识别试一次，不改变任何设置", "Tries it with the recognition on this Mac; no setting changes"))
                    }
                }
            }
            Spacer(minLength: 0)
        }
        .padding(Space.l)
        .background(shape.fill(Brand.warning.opacity(0.12)))
        .accessibilityElement(children: .contain)
    }

    /// Under the way to a key, what this page will do once there is one (WO-210): the clean-up's sample as a mode's page shows
    /// one, under a heading that says it's an example.
    private var example: some View {
        Card {
            VStack(alignment: .leading, spacing: 0) {
                Text(L("示例", "Example"))
                    .textStyle(.sectionLabel)
                    .foregroundStyle(Sheet.secondary)
                    .accessibilityAddTraits(.isHeader)
                    .padding(.top, Space.m)
                FixedModeSample(sample: ModeSample(said: UiLines.strengthSampleRaw, got: UiLines.strengthSampleStandard), framed: false)
            }
            .padding(.horizontal, Space.l)
        }
    }

    /// The status line, in caption; medium weight is a weight variant of caption, never another size.
    @ViewBuilder private var status: some View {
        switch controller.state {
        case .recording:
            Label(L("正在听…", "Listening…"), systemImage: "waveform").foregroundStyle(.red)
                .font(TextStyle.caption.font().weight(.medium))
        case .processing:
            Label(L("正在整理…", "Writing…"), systemImage: "ellipsis").foregroundStyle(Sheet.secondary)
                .font(TextStyle.caption.font().weight(.medium))
        case .idle:
            if let error {
                Label(error, systemImage: "exclamationmark.triangle.fill").foregroundStyle(.red)
                    .font(TextStyle.caption.font()).lineLimit(1).help(error)
            } else if !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                Label(L("成功了！在任何能打字的地方都可以这样用。", "It works! Use it anywhere you can type."), systemImage: "checkmark.circle.fill")
                    .foregroundStyle(.green)
                    .font(TextStyle.caption.font().weight(.medium))
            }
        }
    }

    /// The paste normally lands in the box; if it didn't, the dictation is shown from History instead.
    private func checkLatest() {
        guard let latest = history.records.first, latest.date >= started else { return }
        switch latest.status {
        case .done, .polishFailed:
            error = nil
            if text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { text = latest.outputText }
        case .failed:
            error = latest.error
        default:
            break
        }
    }
}

// MARK: - Done

/// The last step (round 9 §4.11): the title and where the app waits, then the three gestures of the dictation key as
/// three rows of one card, the key at the left and what it does beside it (WO-183: as three cards side by side they
/// needed more of the window than the other steps, and a German or French line still wrapped into a narrow column). Under
/// them, one line that hands over to the other modes (WO-108): Ask, Translate and Edit selection, each by its glyph and
/// name, then Your modes (WO-138), a link to Keys & modes › Your modes, and a link to Keys & modes' Modes.
private struct DoneStep: View {
    @ObservedObject var settings: AppSettings
    let openModes: () -> Void
    let openYourModes: () -> Void

    /// The modes the line names, in that order.
    private static let modes: [HomeMode] = [.ask, .translate, .editSelection]

    var body: some View {
        VStack(spacing: Space.xl) {
            StepHeader(title: L("一切就绪", "You're all set"),
                       subtitle: L("OpenTypeless 在菜单栏里待命。在任何应用里按住 \(settings.hotkey.displayName) 就能听写。",
                                   "OpenTypeless waits in the menu bar. Hold \(settings.hotkey.displayName) in any app to dictate."))
            Card {
                GestureRow(title: L("按住说话", "Hold to talk"),
                           detail: L("按住快捷键说话，松开后自动整理并插入到光标处",
                                     "Hold the shortcut while you speak; release to clean up and insert")) {
                    LargeKey(caps: settings.hotkey.keyCaps, held: true)
                }
                CardDivider(inset: GestureMetrics.textInset)
                // Pressed once: the key in a 2-pt ink ring at 30 %, where the held key has its amber one (round 9b judge:
                // a hand cursor on the cap's corner read as a captured mouse pointer).
                GestureRow(title: L("轻点一下：免手持", "Tap once: hands-free"),
                           detail: L("适合长段口述，说完再按一次结束", "For long dictation — press again when done")) {
                    LargeKey(caps: settings.hotkey.keyCaps, held: false, tapped: true)
                }
                CardDivider(inset: GestureMetrics.textInset)
                GestureRow(title: L("Esc 取消", "Esc to cancel"),
                           detail: L("录音或处理过程中随时取消", "Cancel any time while recording or processing")) {
                    LargeKey(caps: ["esc"], held: false)
                }
            }
            moreModes
        }
        .padding(.horizontal, StepFrame.side)
    }

    /// "More: Ask · Translate · Edit selection · Your modes — set them up in Keys & modes ›" (WO-112, WO-138): one line
    /// where it fits; where a language makes it longer than the step's text width, it wraps, centred, between whole
    /// pieces ("More: Ask", "· Translate", "· Edit selection", "· Your modes —", the link), so it's never wider than the
    /// step. The link wraps inside itself only if it alone is wider than the step, and its "›" stays with its last word.
    private var moreModes: some View {
        CenteredFlow(spacing: Space.s, lineSpacing: Space.xs) {
            ForEach(Array(Self.modes.enumerated()), id: \.element) { index, mode in
                HStack(spacing: Space.s) {
                    if index == 0 {
                        Text(L("更多：", "More:")).textStyle(.caption).foregroundStyle(Sheet.secondary)
                            .fitProbe(L("更多：", "More:"), .caption)
                    } else {
                        Text("·").textStyle(.caption).foregroundStyle(Sheet.secondary).accessibilityHidden(true)
                    }
                    HStack(spacing: Space.xs) {
                        Image(systemName: ModeRowMetrics.symbol(mode))
                            .font(.icon(IconSize.small))
                            .foregroundStyle(PageHue.color(mode.page))
                            .accessibilityHidden(true)
                        Text(mode.title).textStyle(.caption).lineLimit(1).fitProbe(mode.title, .caption)
                    }
                }
                .fixedSize()
                .accessibilityElement(children: .combine)
            }
            yourModes
            link
        }
        .frame(maxWidth: .infinity)
    }

    /// "· ✦ Your modes —" (WO-138): your own modes, by the sparkles of their rows, a link to Keys & modes › Your modes.
    private var yourModes: some View {
        let title = L("你的模式", "Your modes")
        return HStack(spacing: Space.s) {
            Text("·").textStyle(.caption).foregroundStyle(Sheet.secondary).accessibilityHidden(true)
            Button(action: openYourModes) {
                HStack(spacing: Space.xs) {
                    Image(systemName: "sparkles")
                        .font(.icon(IconSize.small))
                        .foregroundStyle(PageHue.color(.keys))
                        .accessibilityHidden(true)
                    Text(title).textStyle(.caption).lineLimit(1).fitProbe(title, .caption)
                }
            }
            .buttonStyle(.link)
            .accessibilityLabel(title)
            Text("—").textStyle(.caption).foregroundStyle(Sheet.secondary).accessibilityHidden(true)
        }
        .fixedSize()
    }

    private var link: some View {
        // A no-break space before "›", so it never starts a line on its own.
        Button(L("在「按键与模式」中设置 ›", "Set them up in Keys & modes ›").replacingOccurrences(of: " ›", with: "\u{00A0}›"),
               action: openModes)
            .buttonStyle(.link)
            .font(TextStyle.caption.font())
            .multilineTextAlignment(.center)
            .fixedSize(horizontal: false, vertical: true)
    }
}

/// Pieces laid out in rows, each row centred, a new row starting where the next piece doesn't fit (the onboarding's
/// last line, WO-112). A piece wider than the whole width is offered that width, so it wraps inside itself.
private struct CenteredFlow: Layout {
    var spacing: CGFloat
    var lineSpacing: CGFloat

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        arrange(width: proposal.width ?? .infinity, subviews: subviews).size
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let laid = arrange(width: bounds.width, subviews: subviews)
        for (subview, frame) in zip(subviews, laid.frames) {
            subview.place(at: CGPoint(x: bounds.minX + frame.minX, y: bounds.minY + frame.minY),
                          proposal: ProposedViewSize(frame.size))
        }
    }

    /// Each piece's frame, and the size of them all.
    private func arrange(width: CGFloat, subviews: Subviews) -> (frames: [CGRect], size: CGSize) {
        var sizes: [CGSize] = []
        for subview in subviews {
            var size = subview.sizeThatFits(.unspecified)
            if width.isFinite, size.width > width {
                size = subview.sizeThatFits(ProposedViewSize(width: width, height: nil))
                size.width = min(size.width, width)
            }
            sizes.append(size)
        }
        var rows: [[Int]] = []
        var x: CGFloat = 0
        for (index, size) in sizes.enumerated() {
            if rows.isEmpty || (x > 0 && x + size.width > width) {
                rows.append([])
                x = 0
            }
            rows[rows.count - 1].append(index)
            x += size.width + spacing
        }
        var rowWidths: [CGFloat] = []
        for row in rows {
            let pieces = row.map { sizes[$0].width }.reduce(0, +)
            rowWidths.append(pieces + spacing * CGFloat(max(row.count - 1, 0)))
        }
        let widest = rowWidths.max() ?? 0
        let total = width.isFinite ? width : widest
        var frames = [CGRect](repeating: .zero, count: sizes.count)
        var y: CGFloat = 0
        for (rowIndex, row) in rows.enumerated() {
            let height = row.map { sizes[$0].height }.max() ?? 0
            var left = max(0, (total - rowWidths[rowIndex]) / 2)
            for index in row {
                let size = sizes[index]
                frames[index] = CGRect(x: left, y: y + (height - size.height) / 2, width: size.width, height: size.height)
                left += size.width + spacing
            }
            y += height + lineSpacing
        }
        let height = rows.isEmpty ? 0 : y - lineSpacing
        return (frames, CGSize(width: total, height: height))
    }
}

private enum GestureMetrics {
    /// The key's column: a key with its ring, and as much again round it as the card has at its edge.
    static let keySide: CGFloat = KeyCapLargeMetrics.width + 2 * Space.xs
    /// Where a row's text, and the hairline over it, start.
    static let textInset: CGFloat = Space.l + keySide + Space.l
}

/// One gesture of the dictation key (WO-183): the key as it's used, and its name with a line under it beside the key. As
/// Windows' `GestureRow`.
private struct GestureRow<Illustration: View>: View {
    let title: String
    let detail: String
    @ViewBuilder var illustration: Illustration

    var body: some View {
        HStack(spacing: Space.l) {
            illustration
                .frame(width: GestureMetrics.keySide, height: KeyCapLargeMetrics.height + 2 * Space.xs)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                    .textStyle(.headline)
                    .fixedSize(horizontal: false, vertical: true)
                    .fitProbe(title, .headline)
                Text(detail)
                    .textStyle(.body)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .fitProbe(detail, .body)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .padding(.horizontal, Space.l)
        .padding(.vertical, Space.xs)
        .accessibilityElement(children: .combine)
    }
}

/// The dictation shortcut as one `KeyCapLarge` (`Onboarding.largeKey`). Held, the key sits down on its lip inside an
/// amber ring with an amber glow: the voice colour, as the capsule shows it while recording. Tapped ("pressed once"),
/// the key stays up inside a 2-pt ink ring at 30 %.
private struct LargeKey: View {
    let caps: [String]
    let held: Bool
    var tapped = false

    var body: some View {
        let key = Onboarding.largeKey(caps)
        KeyCapLarge(text: key.text, detail: key.detail, state: held ? .pressed : .idle)
            .overlay {
                if held || tapped {
                    RoundedRectangle(cornerRadius: Radius.keycapLarge + Space.xs, style: .continuous)
                        .strokeBorder(held ? Brand.voiceFill : Brand.ink.opacity(0.3), lineWidth: 2)
                        .padding(-Space.xs)
                        .allowsHitTesting(false)
                }
            }
            .shadow(color: held ? Brand.voiceFill.opacity(0.45) : .clear, radius: Space.s)
            .animation(Motion.reduced ? nil : Motion.standard, value: held)
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(caps.joined(separator: " "))
    }
}

// MARK: - Field look

/// The onboarding's text fields (the key field, the try-it box), drawn like the rest of the app's (WO-16/17/18): a 1 pt
/// hairline of the text colour at 10 % at rest; focused, a 1.5 pt ink ring at 35 % with a 3 pt halo of ink at 8 % just
/// outside it. Calm in both states, where the system's focus ring is the near-black accent.
private struct OnboardingFieldRing: ViewModifier {
    let focused: Bool
    let cornerRadius: CGFloat

    func body(content: Content) -> some View {
        content
            .overlay {
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .strokeBorder(focused ? Brand.ink.opacity(0.35) : Color.primary.opacity(0.10), lineWidth: focused ? 1.5 : 1)
            }
            .overlay {
                if focused {
                    RoundedRectangle(cornerRadius: cornerRadius + 3, style: .continuous)
                        .strokeBorder(Brand.ink.opacity(0.08), lineWidth: 3)
                        .padding(-3) // spacing-exempt: the halo's 3 pt stroke, just outside the field
                        .allowsHitTesting(false)
                }
            }
    }
}

private extension View {
    func onboardingFieldRing(focused: Bool, cornerRadius: CGFloat) -> some View {
        modifier(OnboardingFieldRing(focused: focused, cornerRadius: cornerRadius))
    }
}
