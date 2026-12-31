import AppKit
import SwiftUI
import TypelessCore

/// What the Ask card shows (see `AskCommand`): the question, and its answer as it streams in, then Insert, Copy and Open
/// in Scratchpad. Nothing is inserted until the user picks Insert.
@MainActor
final class AskCardModel: ObservableObject {
    enum Stage: Equatable {
        case hidden
        /// The answer is on its way (or streaming in).
        case answering
        /// The whole answer is in: its buttons show.
        case answered
    }

    @Published var stage: Stage = .hidden
    /// The question as transcribed.
    @Published var question = ""
    /// The answer so far, as the card shows it (see `Prompts.sanitizeAskOutput`).
    @Published var answer = ""
    /// The selection's length when the question was about one, for the line under the question.
    @Published var selectionLength: Int?
    /// A follow-up's first question (WO-88), for the line above the question; nil for a question of its own.
    @Published var followUpTo: String?
    /// Which question of its conversation a follow-up is (WO-96): "Following up · question 2". The first is 1.
    @Published var followUpNumber = 2
    /// While a follow-up is recorded and transcribed over the answer on the card (WO-96): "" says "Listening…", then the
    /// words heard so far take the question's place. The earlier answer stays, dimmed, and its buttons are off. nil
    /// otherwise.
    @Published var listening: String?
    /// The card hangs below the capsule (at the top of the screen, or under the text cursor) rather than above it.
    @Published var growsDown = false
    /// A long answer shows its end rather than its start: for the UI snapshot of one scrolled to the end only.
    var showsEnd = false
    /// While the answer streams in, the card keeps its end in view (WO-90), until the user scrolls up; scrolling back
    /// down to the end follows again. Every question starts following.
    var followsEnd = true

    var onInsert: @MainActor () -> Void = {}
    var onCopy: @MainActor () -> Void = {}
    var onScratchpad: @MainActor () -> Void = {}
    var onClose: @MainActor () -> Void = {}
}

/// The card above the capsule that a question's answer streams into, in a panel of its own: the capsule's pictures and
/// placement stay as they were. Like the capsule it never takes focus, so Insert pastes into the app in front, but it
/// takes clicks (its buttons) and scrolling (a long answer) while it shows. Esc closes it (`SessionController`). Once the
/// whole answer shows, it also goes on its own when the user moves on (WO-80, see `AskCardDismissal`): a key typed into
/// another app or a click outside it, from a second after the answer, or two minutes of nothing. Those are watched with
/// listen-only monitors, so that key or click still goes where it was going; and with the card gone, Esc isn't kept
/// from the app in front any more.
@MainActor
final class AskCardController {
    let model = AskCardModel()
    private var panel: NSPanel?
    private var host: NSHostingView<AskCardView>?
    /// The capsule's panel, which the card sits above (or below, when the capsule hangs from the top).
    private var anchor: (frame: NSRect, growsDown: Bool)?
    /// When the card goes on its own.
    private var dismissal = AskCardDismissal()
    /// The listen-only monitors of keys and clicks while the whole answer shows.
    private var monitors: [Any] = []
    /// Ticks the dismissal's idle clock while the whole answer shows.
    private var idleTimer: Timer?
    /// The Ask shortcut's key code (nil when it's modifiers only or not set): its keys never close the card.
    var askKeyCode: () -> Int64? = { nil }

    var isShown: Bool { model.stage != .hidden }

    /// The card's own panel while it shows: for the live UI snapshot (`hud-answer-live.png`, WO-90).
    var snapshotPanel: NSPanel? { isShown ? panel : nil }

    /// The card as it was when a follow-up started over it (WO-96): put back if the follow-up ends with no answer.
    private struct Held {
        var question: String
        var answer: String
        var selectionLength: Int?
        var followUpTo: String?
        var followUpNumber: Int
        var showsEnd: Bool
    }
    private var held: Held?
    /// Called when the card goes for good (not when a follow-up replaces its question): the conversation ends then.
    var onClosed: @MainActor () -> Void = {}

    /// Whether a follow-up is under way over the answer the card showed, which comes back if it ends with no answer.
    var isHeld: Bool { held != nil }

    /// Shows the card for `question` (about a selection of `selectionLength` characters, if any), waiting for its answer,
    /// over the capsule whose panel is at `anchor`. A follow-up (`followUpTo`, its number in the conversation
    /// `followUpNumber`) keeps the answer it replaces until its own comes (see `holdForFollowUp`).
    func begin(question: String, selectionLength: Int?, followUpTo: String? = nil, followUpNumber: Int = 2,
               anchor: (frame: NSRect, growsDown: Bool)?) {
        model.listening = nil
        model.question = question
        model.answer = ""
        model.selectionLength = selectionLength
        model.followUpTo = followUpTo
        model.followUpNumber = followUpNumber
        model.followsEnd = true
        model.growsDown = anchor?.growsDown ?? false
        self.anchor = anchor
        stopWatching()
        dismissal.begin()
        model.stage = .answering
        show()
    }

    /// The answer so far, shown as it streams in.
    func stream(_ answer: String) {
        guard model.stage == .answering, answer != model.answer else { return }
        model.answer = answer
        layout()
    }

    /// The whole answer: its buttons show, and VoiceOver reads it. The answer it followed up on is gone for good.
    func finish(_ answer: String) {
        guard model.stage != .hidden else { return }
        held = nil
        model.listening = nil
        model.answer = answer
        model.stage = .answered
        layout()
        dismissal.answerComplete(at: Self.now)
        startWatching()
        NSAccessibility.post(element: NSApplication.shared, notification: .announcementRequested,
                             userInfo: [.announcement: L("答案：", "Answer: ") + answer,
                                        .priority: NSAccessibilityPriorityLevel.high.rawValue])
    }

    func close() {
        stopWatching()
        dismissal.closed()
        held = nil
        model.listening = nil
        guard model.stage != .hidden else { return }
        model.stage = .hidden
        model.answer = ""
        panel?.orderOut(nil)
        onClosed()
    }

    // MARK: A follow-up over the answer (WO-96)

    /// Ask was pressed while the whole answer showed: the card stays while the follow-up is recorded and transcribed. The
    /// answer is dimmed under a "Listening…" line in the question's place (the follow-up line says which question it
    /// is), its buttons are off, and the idle clock and the keys and clicks that close it are paused.
    func holdForFollowUp(number: Int, firstQuestion: String) {
        guard model.stage == .answered, held == nil else { return }
        held = Held(question: model.question, answer: model.answer, selectionLength: model.selectionLength,
                    followUpTo: model.followUpTo, followUpNumber: model.followUpNumber, showsEnd: model.showsEnd)
        stopWatching()
        dismissal.begin()
        model.followUpTo = firstQuestion
        model.followUpNumber = number
        model.selectionLength = nil
        model.listening = ""
        layout()
    }

    /// The words of the follow-up heard so far (the live preview), in the question's place while it's recorded.
    func hear(_ words: String) {
        guard held != nil, model.listening != nil, model.listening != words else { return }
        model.listening = words
        layout()
    }

    /// The follow-up ended with no answer (too short, nothing heard, Esc, a selection too long, a failure): the card is
    /// back as it was, its buttons on and its idle clock started again. False when there was nothing to put back.
    @discardableResult func restore() -> Bool {
        guard let held else { return false }
        self.held = nil
        model.listening = nil
        model.question = held.question
        model.answer = held.answer
        model.selectionLength = held.selectionLength
        model.followUpTo = held.followUpTo
        model.followUpNumber = held.followUpNumber
        model.showsEnd = held.showsEnd
        model.stage = .answered
        show()
        dismissal.begin()
        dismissal.answerComplete(at: Self.now)
        startWatching()
        return true
    }

    /// A question ended with no answer: the answer it followed up on comes back, or, for one of its own, the card goes.
    func endWithoutAnswer() {
        if !restore() { close() }
    }

    /// Esc, between dictations: the card goes (the hotkey's tap keeps that one Esc from the app in front).
    func escape() {
        if dismissal.keyElsewhere(at: Self.now, isEscape: true, isAskKey: false).close { close() }
    }

    // MARK: Going on its own (WO-80)

    private static var now: TimeInterval { ProcessInfo.processInfo.systemUptime }

    /// Watches keys and clicks in other apps (the global monitor) and in this one (the local monitor: a click on the
    /// card keeps it, one on Settings doesn't), and ticks the idle clock. A scroll over the card (the local monitor
    /// only: it goes to the card's panel) counts as reading it (WO-90). Listen-only: nothing is kept from anyone.
    private func startWatching() {
        stopWatching()
        let mask: NSEvent.EventTypeMask = [.keyDown, .leftMouseDown, .rightMouseDown]
        if let global = NSEvent.addGlobalMonitorForEvents(matching: mask, handler: { [weak self] event in
            MainActor.assumeIsolated { self?.observe(event) }
        }) {
            monitors.append(global)
        }
        if let local = NSEvent.addLocalMonitorForEvents(matching: mask.union(.scrollWheel), handler: { [weak self] event in
            MainActor.assumeIsolated { self?.observe(event) }
            return event
        }) {
            monitors.append(local)
        }
        idleTimer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self else { return }
                if self.dismissal.tick(at: Self.now).close { self.dismissed("2 minutes with no input") }
            }
        }
    }

    private func stopWatching() {
        for monitor in monitors { NSEvent.removeMonitor(monitor) }
        monitors.removeAll()
        idleTimer?.invalidate()
        idleTimer = nil
    }

    /// A key or a click, anywhere: the card goes when the user has clearly moved on.
    private func observe(_ event: NSEvent) {
        guard isShown else { return }
        let outcome: AskCardDismissal.Outcome
        let reason: String
        switch event.type {
        case .scrollWheel:
            // Reading a long answer with a trackpad or a wheel: the idle clock starts again. Never closes the card.
            if panel != nil && event.window === panel { dismissal.activity(at: Self.now) }
            return
        case .keyDown:
            // Esc never gets here while the card shows (the tap swallows it and calls `escape`), nor do the Ask
            // shortcut's keys; both are told apart anyway.
            let code = Int64(event.keyCode)
            outcome = dismissal.keyElsewhere(at: Self.now, isEscape: code == 53, isAskKey: code == self.askKeyCode())
            reason = "a key typed elsewhere"
        default:
            let inside = panel != nil && event.window === panel
            outcome = dismissal.mouseDown(at: Self.now, insideCard: inside)
            reason = "a click outside it"
        }
        if outcome.close { dismissed(reason) }
    }

    /// Goes quietly: no notice, the answer is in History.
    private func dismissed(_ reason: String) {
        AppLog.info("ask", "card closed: \(reason)")
        close()
    }

    private func show() {
        if panel == nil { panel = makePanel() }
        layout()
        panel?.orderFrontRegardless()
    }

    /// Sizes the panel to the card and puts it over the capsule, on the capsule's screen.
    private func layout() {
        guard let panel, let host else { return }
        let size = host.fittingSize
        let gap: CGFloat = 8
        let capsuleEdge = HUDController.edge + HUDView.height
        var origin: NSPoint
        if let anchor {
            let x = anchor.frame.midX - size.width / 2
            // AppKit's y goes up: above a capsule standing on the panel's bottom edge, or below one hanging from its top.
            let y = anchor.growsDown ? anchor.frame.maxY - capsuleEdge - gap - size.height
                : anchor.frame.minY + capsuleEdge + gap
            origin = NSPoint(x: x, y: y)
        } else {
            let screen = NSScreen.main?.visibleFrame ?? .zero
            origin = NSPoint(x: screen.midX - size.width / 2, y: screen.minY + 46 + HUDView.height + gap)
        }
        if let screen = NSScreen.screens.first(where: { $0.frame.contains(NSPoint(x: origin.x + size.width / 2, y: origin.y)) })?
            .visibleFrame ?? NSScreen.main?.visibleFrame {
            origin.x = min(max(origin.x, screen.minX), screen.maxX - size.width)
            origin.y = min(max(origin.y, screen.minY), screen.maxY - size.height)
        }
        panel.setFrame(NSRect(origin: origin, size: size), display: true)
    }

    private func makePanel() -> NSPanel {
        let panel = NSPanel(contentRect: NSRect(x: 0, y: 0, width: AskCardView.width, height: 120),
                            styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.level = .statusBar
        panel.hidesOnDeactivate = false
        panel.becomesKeyOnlyIfNeeded = true
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
        let host = AskCardHostingView(rootView: AskCardView(model: model))
        host.frame = panel.contentRect(forFrameRect: panel.frame)
        panel.contentView = host
        self.host = host
        return panel
    }
}

/// Takes the first click: the panel is never key, and a click on Insert shouldn't only make it so.
private final class AskCardHostingView<Content: View>: NSHostingView<Content> {
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
}

/// The card: the question (up to 2 lines) with a small `esc` key ("Esc to close") and ✕ beside it, the answer under it (at least 3 lines
/// tall, growing to 12, then scrolling through all of it), and Insert, Copy and Open in Scratchpad once it's all in.
struct AskCardView: View {
    @ObservedObject var model: AskCardModel

    static let width: CGFloat = 420

    /// A 30-line answer, for the UI snapshot of a long one scrolled to its end (`hud-answer-long.png`, WO-81). The same
    /// text as the Windows app's.
    static let sampleLongAnswer = [
        "1. Save every open document.", "2. Close the files you shared.", "3. Push your work in progress.",
        "4. Write down where you stopped.", "5. Answer the messages that can't wait.",
        "6. Set an out-of-office reply if you're away tomorrow.", "7. Check tomorrow's first meeting.",
        "8. Put the notes for it on top.", "9. Empty the downloads folder.", "10. Lock the screen.",
        "11. Unplug the charger.", "12. Take the laptop or lock it away.", "13. Clear the desk.",
        "14. Throw away the cups.", "15. Water the plant.", "16. Take the umbrella.",
        "17. Switch off the desk lamp.", "18. Close the window.", "19. Turn off the monitor.",
        "20. Put the headphones in the drawer.", "21. Take your keys.", "22. Take your badge.",
        "23. Check the train times.", "24. Say goodbye to the team.", "25. Switch off the coffee machine.",
        "26. Check the printer for your pages.", "27. Put the chair under the desk.", "28. Turn off the lights.",
        "29. Set the alarm.", "30. Lock the door behind you.",
    ].joined(separator: "\n")

    /// A follow-up's answer, for the UI snapshot of one (`hud-answer-followup.png`, WO-88). The same text as the Windows
    /// app's.
    static let sampleFollowUpAnswer = "git revert HEAD\nThis adds a new commit that undoes it, so nobody's history is rewritten. Then push as usual."

    /// The answer's line height at 13 pt, for its place's height: 3 lines at least, 12 at most (`AskCommand`).
    static let lineHeight: CGFloat = 17

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            header
            answer
            footer
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 12)
        .frame(width: Self.width, alignment: .leading)
        // A plain window-coloured panel with a hairline edge; the panel's own shadow sets it off.
        .background(Color(nsColor: .windowBackgroundColor), in: .rect(cornerRadius: 10))
        .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(Color(nsColor: .separatorColor), lineWidth: 0.5))
        .accessibilityElement(children: .contain)
        .accessibilityLabel(L("答案", "Answer"))
    }

    private var header: some View {
        HStack(alignment: .firstTextBaseline, spacing: 7) {
            Image(systemName: "questionmark.bubble.fill")
                .font(.icon(IconSize.regular))
                .foregroundStyle(Brand.ink)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 2) {
                // A follow-up (WO-88): which question of the conversation it is, in a short line of its own above
                // the question, never cut (WO-96). The first question is its tooltip and its VoiceOver name.
                if let first = model.followUpTo {
                    let number = model.followUpNumber
                    Text(L("追问 · 第 \(number) 个问题", "Following up · question \(number)"))
                        .textStyle(.caption)
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                        .fitProbe(L("追问 · 第 \(number) 个问题", "Following up · question \(number)"), .caption)
                        .help(L("追问：\(first)", "Following up: \(first)"))
                        .accessibilityLabel(L("追问：\(first)", "Following up: \(first)"))
                }
                if let heard = model.listening {
                    // A follow-up being recorded (WO-96): "Listening…", then the words heard so far, where its question
                    // will go.
                    Text(heard.isEmpty ? L("正在听…", "Listening…") : heard)
                        .textStyle(.headline)
                        .foregroundStyle(heard.isEmpty ? Color.secondary : Color.primary)
                        .lineLimit(2)
                        .truncationMode(.head)
                        .fixedSize(horizontal: false, vertical: true)
                } else {
                    // Up to 2 lines (WO-90): the question is what tells the user which answer this is. Only a question
                    // longer than that is cut.
                    Text(model.question)
                        .textStyle(.headline)
                        .lineLimit(2)
                        .truncationMode(.tail)
                        .fixedSize(horizontal: false, vertical: true)
                        .fitProbe(model.question, .headline)
                }
                if let length = model.selectionLength {
                    Text(L("关于选中的文字（\(length) 字符）", "About the selected text (\(length) characters)"))
                        .textStyle(.caption)
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }
            }
            Spacer(minLength: 8)
            // In the header (WO-81), so the foot has room for its three buttons in every language: a small `esc` key,
            // the Shortcut page's keycap (WO-90), so the question keeps the room. Its words are its tooltip and its
            // VoiceOver name.
            KeyCap(text: "esc")
                .fixedSize()
                .help(L("Esc 关闭", "Esc to close"))
                .accessibilityElement(children: .ignore)
                .accessibilityLabel(L("Esc 关闭", "Esc to close"))
            Button { model.onClose() } label: {
                Image(systemName: "xmark")
                    .font(.icon(IconSize.small, weight: .bold))
                    .frame(width: 20, height: 20)
                    .contentShape(Circle())
            }
            .buttonStyle(.plain)
            .foregroundStyle(.secondary)
            .accessibilityLabel(L("关闭", "Close"))
            .help(L("关闭（Esc）", "Close (Esc)"))
        }
    }

    /// The answer: as tall as it is (at least 3 lines), up to 12 lines, then scrolling through the whole of it.
    @ViewBuilder private var answer: some View {
        if model.answer.isEmpty {
            HStack(spacing: 6) {
                ProgressView().controlSize(.small)
                Text(L("正在回答…", "Answering…")).foregroundStyle(.secondary)
            }
            .textStyle(.body)
            .frame(height: Self.lineHeight, alignment: .leading)
        } else {
            AnswerBox(minHeight: Self.lineHeight * CGFloat(AskCommand.visibleLines),
                      maxHeight: Self.lineHeight * CGFloat(AskCommand.maxLines)) {
                // Measured only: how tall the whole answer is at the card's width.
                Text(Self.styled(model.answer))
                    .textStyle(.body)
                    .fixedSize(horizontal: false, vertical: true)
                    .hidden()
                    .accessibilityHidden(true)
                ScrollView(.vertical) { answerText }
                    .scrollIndicators(.automatic)
                    .defaultScrollAnchor(model.showsEnd ? .bottom : .top)
                    .scrollPosition($position)
                    // WO-122: a line half out of view fades rather than being cut flat.
                    .mask { self.answerFade }
                    .onScrollGeometryChange(for: AnswerScroll.self) { geometry in
                        AnswerScroll(offset: geometry.contentOffset.y, contentHeight: geometry.contentSize.height,
                                     visibleHeight: geometry.containerSize.height)
                    } action: { old, new in
                        self.followScrolled(from: old, to: new)
                        let edges = AnswerEdges(top: !new.atStart, bottom: !new.atEnd)
                        if self.answerEdges != edges { self.answerEdges = edges }
                    }
                    .onChange(of: model.answer) { old, _ in
                        // A new chunk (or the last one) of an answer that was already streaming: keep its end in
                        // view, unless the user scrolled up. An answer that arrives whole starts at its top.
                        if !old.isEmpty && model.followsEnd { position.scrollTo(edge: .bottom) }
                    }
            }
        }
    }

    /// Where the answer's scroll view is: followed to the end while it streams (WO-90). Nothing set at first, so
    /// `defaultScrollAnchor` decides where an answer starts.
    @State private var position = ScrollPosition(idType: Int.self)

    /// Which edges of the answer's scroll view fade (WO-122): the top while it's scrolled away from its start, the bottom
    /// while there's more below. Neither on an answer that fits.
    @State private var answerEdges = AnswerEdges()

    /// How far a fading edge fades (WO-122).
    static let fadeHeight: CGFloat = Space.m

    /// The answer's mask (WO-122): opaque, with `fadeHeight` running out to clear at each edge that fades.
    private var answerFade: some View {
        VStack(spacing: 0) {
            LinearGradient(colors: [self.answerEdges.top ? Color.clear : Color.black, Color.black],
                           startPoint: .top, endPoint: .bottom)
                .frame(height: Self.fadeHeight)
            Color.black
            LinearGradient(colors: [Color.black, self.answerEdges.bottom ? Color.clear : Color.black],
                           startPoint: .top, endPoint: .bottom)
                .frame(height: Self.fadeHeight)
        }
    }

    /// The answer's scroll view moved: the user scrolled up (the offset went back, with the content and the box the same height),
    /// which stops following the end, or came back to the end, which starts it again. A chunk only ever grows the
    /// content, and following only ever moves down, so neither looks like scrolling up.
    private func followScrolled(from old: AnswerScroll, to new: AnswerScroll) {
        if new.atEnd {
            model.followsEnd = true
        } else if new.offset < old.offset - 1 && abs(new.contentHeight - old.contentHeight) < 1
                    && abs(new.visibleHeight - old.visibleHeight) < 1 {
            model.followsEnd = false
        }
    }

    /// The whole answer, never cut: its flags and hyphenated words kept whole, a command's line monospaced
    /// (`AskCommand.displayLines`). Not selectable: the panel never becomes key, so a selection couldn't be copied; Copy
    /// is the way, and it copies the answer as it came.
    private var answerText: some View {
        let shown = AskCommand.displayText(model.answer)
        return Text(Self.styled(model.answer))
            .textStyle(.body)
            // The answer a follow-up is being recorded over (WO-96): still there, dimmed.
            .foregroundStyle(model.listening == nil ? Color.primary : Color.secondary)
            .fixedSize(horizontal: false, vertical: true)
            .frame(maxWidth: .infinity, alignment: .leading)
            .textSelection(.disabled)
            .fitProbe(shown, nil)
    }

    /// `answer`'s lines as the card draws them, each command line in the monospaced face of `style` (the card's body;
    /// History's reading text, WO-90).
    static func styled(_ answer: String, style: TextStyle = .body) -> AttributedString {
        var styled = AttributedString()
        for (index, line) in AskCommand.displayLines(answer).enumerated() {
            if index > 0 { styled.append(AttributedString("\n")) }
            var run = AttributedString(line.text)
            if line.isCommand { run[AttributeScopes.SwiftUIAttributes.FontAttribute.self] = style.font().monospaced() }
            styled.append(run)
        }
        return styled
    }

    @ViewBuilder private var footer: some View {
        if model.stage == .answered {
            HStack(spacing: Space.m) {
                // Drawn by the app, not `.borderedProminent` (WO-90): the panel is never key, and AppKit drew the accent of
                // a window that isn't key as grey, so Insert looked like Copy. The other two are text actions (4.3).
                Button(L("插入", "Insert")) { model.onInsert() }
                    .buttonStyle(InkButtonStyle(prominent: true, large: false))
                    .help(L("把答案插入到光标处", "Puts the answer at the cursor"))
                Button(L("复制", "Copy")) { model.onCopy() }
                    .buttonStyle(SheetLinkButtonStyle())
                Button(L("在草稿本中打开", "Open in Scratchpad")) { model.onScratchpad() }
                    .buttonStyle(SheetLinkButtonStyle())
                Spacer(minLength: 0)
            }
            .controlSize(.small)
            // Off while a follow-up is recorded over the answer (WO-96): they'd act on an answer about to be replaced.
            .disabled(model.listening != nil)
        }
    }
}

/// What the answer's scroll view shows, for following its end while it streams (WO-90).
private struct AnswerScroll: Equatable {
    var offset: CGFloat
    var contentHeight: CGFloat
    var visibleHeight: CGFloat

    /// Showing the end of the answer, give or take a point (or all of it).
    var atEnd: Bool { offset + visibleHeight >= contentHeight - 1 }

    /// Showing the start of the answer, give or take a point.
    var atStart: Bool { offset <= 1 }
}

/// The answer's edges that fade (WO-122): the top while it's scrolled away from its start, the bottom while there's more
/// below.
private struct AnswerEdges: Equatable {
    var top = false
    var bottom = false
}

/// The answer's place in the card: as tall as the whole answer at the width it gets (its first subview, measured and
/// never drawn), at least `minHeight` and at most `maxHeight`, with the scroll view (its second) in it. Worked out in
/// one pass, so the panel's `fittingSize` is right the first time, and a long answer scrolls rather than being cut.
private struct AnswerBox: Layout {
    let minHeight: CGFloat
    let maxHeight: CGFloat

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width ?? (AskCardView.width - 32)
        guard subviews.count == 2 else { return CGSize(width: width, height: minHeight) }
        let needed = subviews[0].sizeThatFits(ProposedViewSize(width: width, height: nil)).height
        return CGSize(width: width, height: min(max(needed, self.minHeight), self.maxHeight))
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == 2 else { return }
        subviews[0].place(at: bounds.origin, proposal: ProposedViewSize(width: bounds.width, height: nil))
        subviews[1].place(at: bounds.origin, proposal: ProposedViewSize(bounds.size))
    }
}
