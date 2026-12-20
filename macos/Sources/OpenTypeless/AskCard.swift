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
    /// The card hangs below the capsule (at the top of the screen, or under the text cursor) rather than above it.
    @Published var growsDown = false

    var onInsert: @MainActor () -> Void = {}
    var onCopy: @MainActor () -> Void = {}
    var onScratchpad: @MainActor () -> Void = {}
    var onClose: @MainActor () -> Void = {}
}

/// The card above the capsule that a question's answer streams into, in a panel of its own: the capsule's pictures and
/// placement stay as they were. Like the capsule it never takes focus, so Insert pastes into the app in front, but it
/// takes clicks (its buttons) and scrolling (a long answer) while it shows. Esc closes it (`SessionController`).
@MainActor
final class AskCardController {
    let model = AskCardModel()
    private var panel: NSPanel?
    private var host: NSHostingView<AskCardView>?
    /// The capsule's panel, which the card sits above (or below, when the capsule hangs from the top).
    private var anchor: (frame: NSRect, growsDown: Bool)?

    var isShown: Bool { model.stage != .hidden }

    /// Shows the card for `question` (about a selection of `selectionLength` characters, if any), waiting for its answer,
    /// over the capsule whose panel is at `anchor`.
    func begin(question: String, selectionLength: Int?, anchor: (frame: NSRect, growsDown: Bool)?) {
        model.question = question
        model.answer = ""
        model.selectionLength = selectionLength
        model.growsDown = anchor?.growsDown ?? false
        self.anchor = anchor
        model.stage = .answering
        show()
    }

    /// The answer so far, shown as it streams in.
    func stream(_ answer: String) {
        guard model.stage == .answering, answer != model.answer else { return }
        model.answer = answer
        layout()
    }

    /// The whole answer: its buttons show, and VoiceOver reads it.
    func finish(_ answer: String) {
        guard model.stage != .hidden else { return }
        model.answer = answer
        model.stage = .answered
        layout()
        NSAccessibility.post(element: NSApplication.shared, notification: .announcementRequested,
                             userInfo: [.announcement: L("答案：", "Answer: ") + answer,
                                        .priority: NSAccessibilityPriorityLevel.high.rawValue])
    }

    func close() {
        guard model.stage != .hidden else { return }
        model.stage = .hidden
        model.answer = ""
        panel?.orderOut(nil)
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

/// The card: the question on a quiet line, the answer under it (3 lines, scrolling to 12), and Insert, Copy and Open in
/// Scratchpad once it's all in.
struct AskCardView: View {
    @ObservedObject var model: AskCardModel

    static let width: CGFloat = 420
    /// The answer's line height at 13 pt, for its 3 visible lines.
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
        .glassEffect(HUDView.glass, in: .rect(cornerRadius: 16))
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
                Text(model.question)
                    .textStyle(.headline)
                    .lineLimit(1)
                    .truncationMode(.tail)
                if let length = model.selectionLength {
                    Text(L("关于选中的文字（\(length) 字符）", "About the selected text (\(length) characters)"))
                        .textStyle(.caption)
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }
            }
            Spacer(minLength: 8)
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

    /// The answer: as tall as it is up to 3 lines, then scrolling, up to 12 lines; a longer one is all in Insert, Copy
    /// and Open in Scratchpad.
    @ViewBuilder private var answer: some View {
        if model.answer.isEmpty {
            HStack(spacing: 6) {
                ProgressView().controlSize(.small)
                Text(L("正在回答…", "Answering…")).foregroundStyle(.secondary)
            }
            .textStyle(.body)
            .frame(height: Self.lineHeight, alignment: .leading)
        } else {
            ViewThatFits(in: .vertical) {
                answerText
                ScrollView(.vertical) { answerText }
                    .scrollIndicators(.automatic)
            }
            .frame(maxHeight: Self.lineHeight * CGFloat(AskCommand.visibleLines), alignment: .top)
        }
    }

    private var answerText: some View {
        Text(model.answer)
            .textStyle(.body)
            .lineLimit(AskCommand.maxLines)
            .truncationMode(.tail)
            .fixedSize(horizontal: false, vertical: true)
            .frame(maxWidth: .infinity, alignment: .leading)
            .textSelection(.enabled)
            // A long answer is cut at 12 lines on purpose: all of it is a button away.
            .fitProbe(model.answer, nil, expected: true)
    }

    @ViewBuilder private var footer: some View {
        if model.stage == .answered {
            HStack(spacing: 8) {
                Button(L("插入", "Insert")) { model.onInsert() }
                    .buttonStyle(.borderedProminent)
                    .help(L("把答案插入到光标处", "Puts the answer at the cursor"))
                Button(L("复制", "Copy")) { model.onCopy() }
                    .buttonStyle(.bordered)
                Button(L("在草稿本中打开", "Open in Scratchpad")) { model.onScratchpad() }
                    .buttonStyle(.bordered)
                Spacer(minLength: 0)
                Text(L("Esc 关闭", "Esc to close"))
                    .textStyle(.caption)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }
            .controlSize(.small)
        }
    }
}
