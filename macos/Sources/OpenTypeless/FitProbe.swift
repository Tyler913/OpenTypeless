import SwiftUI
import TypelessCore

/// Which texts a snapshot shows cut off, or broken inside a word (WO-66). This is the macOS counterpart of the Windows
/// run's `trimmed.txt` and `wordbreaks.txt` (UISnapshots.cs), and it is report only.
///
/// SwiftUI doesn't say whether a `Text` was truncated. Its frames can't be read back from an `NSHostingView` either,
/// except through the accessibility tree, which has no font and no line limit. So a probed text measures itself, using
/// SwiftUI's own layout, the way `RowLayout` already measures a row's title. `.fitProbe(text, style)` wraps the text in
/// `FitProbeLayout` with two hidden copies: the whole text with no line limit, and its widest word on one line
/// (`RowFit.widestWord`), both in the text's style. When the text is placed, the layout records the frame it got and
/// the height the whole text needs at that width. A text is **trimmed** when it needs more than its frame (more lines
/// than its limit, or a frame squeezed shorter than its lines). It is **broken** inside a word when its widest word is
/// wider than its frame (`RowFit.breaksWord`, the same rule as Windows).
///
/// Only texts that carry the probe are checked: settings rows' titles and descriptions, the panel's mode tiles and Recent
/// rows, Home's mode tiles and Recent rows, the Apps rows, the Models step details, History's list rows, the Scratchpad's
/// note titles and the HUD's notices (WO-72).
///
/// Some texts are meant to be cut: a dictation's preview in a list (Home's and the panel's Recent rows, History's rows,
/// the HUD's live preview) shows the start of something far longer. Those carry `expected: true` and are written with a
/// third column, `expected`, so run_snapshots.py lists them apart from the trims nobody meant (WO-72). Outside an off-screen snapshot run (`recording` is false), the modifier returns the
/// text untouched, so the app itself never lays out the extra copies.
enum FitProbe {
    /// Set by `UISnapshots.run` before any view exists, for off-screen runs only. Live captures don't go through
    /// `UISnapshots.save`'s bitmap path, so they aren't audited.
    nonisolated(unsafe) static var recording = false
    /// The scenario's folder, where `trimmed.txt` and `wordbreaks.txt` are written.
    nonisolated(unsafe) static var directory: URL?

    /// What a probed text got and needed the last time it was placed.
    struct Entry {
        let text: String
        let word: String
        /// A text that is meant to be cut (a dictation's preview), listed apart.
        var expected = false
        var width: CGFloat
        var height: CGFloat
        /// The height the whole text needs at `width` with no line limit.
        var whole: CGFloat
        /// The widest word's width on one line.
        var wordWidth: CGFloat
        /// The whole text on one line (WO-113): its width there and one line's height.
        var oneLine: CGSize = .zero
    }

    /// One probed text's place in `entries`, for as long as the view lives. It is SwiftUI `@State`, so it goes away
    /// with the view, and its entry goes with it. A text that is no longer shown isn't reported.
    final class Token {
        deinit {
            FitProbe.forget(ObjectIdentifier(self))
        }
    }

    nonisolated(unsafe) private static var entries: [ObjectIdentifier: (order: Int, entry: Entry)] = [:]
    nonisolated(unsafe) private static var nextOrder = 0
    nonisolated(unsafe) private static var trimmed: [String] = []
    nonisolated(unsafe) private static var broken: [String] = []
    nonisolated(unsafe) private static var squeezed: [String] = []
    nonisolated(unsafe) private static var clipped: [String] = []
    /// Where each probed text is in its hosting view, kept apart from its entry: a frame can come before the text's
    /// first placement or after it, and either keeps the other.
    nonisolated(unsafe) private static var frames: [ObjectIdentifier: CGRect] = [:]
    /// WO-118: whether each probed text is in the visible hierarchy: true from its `onAppear` to its `onDisappear`, and
    /// false under an ancestor marked `.fitProbeHidden(true)`. Only a shown text takes part in the side check. Kept
    /// across `reset()` (a hosting view moved to another window doesn't appear again), and forgotten with the view.
    nonisolated(unsafe) private static var shown: [ObjectIdentifier: Bool] = [:]

    /// A squeezed text (WO-113): this many lines or more, in a frame narrower than this (the same numbers as Windows).
    static let squeezedLines = 3
    static let squeezedWidth: CGFloat = 160
    /// How far past its frame or the picture's edge a text may reach before it counts as clipped: rounding.
    static let clipSlack: CGFloat = 1

    static func note(_ token: Token, _ entry: Entry) {
        let id = ObjectIdentifier(token)
        if let known = entries[id] {
            entries[id] = (known.order, entry)
        } else {
            entries[id] = (nextOrder, entry)
            nextOrder += 1
        }
    }

    /// Where a probed text is in its hosting view, as it's laid out again.
    static func place(_ token: Token, _ frame: CGRect) {
        frames[ObjectIdentifier(token)] = frame
    }

    /// Whether a probed text is shown (WO-118): its view appeared, or disappeared, or an ancestor hid it.
    static func show(_ token: Token, _ isShown: Bool) {
        shown[ObjectIdentifier(token)] = isShown
    }

    /// Forgets a probed text's frame along with its entry, once its view is gone.
    static func forget(_ id: ObjectIdentifier) {
        entries[id] = nil
        frames[id] = nil
        shown[id] = nil
    }

    /// Forgets what the last hosting view placed: called before a new one is laid out, so a view that was released
    /// late isn't reported in the next one's pictures.
    static func reset() {
        entries.removeAll()
        frames.removeAll()
    }

    /// Whether `entry` needs more room than it got: more than half a line of 11 pt text past its frame (so rounding
    /// never counts).
    static func isTrimmed(_ entry: Entry) -> Bool {
        entry.width > 0 && entry.height > 0 && entry.whole > entry.height + 6
    }

    static func isBroken(_ entry: Entry) -> Bool {
        entry.height > 0 && RowFit.breaksWord(word: Double(entry.wordWidth), lineWidth: Double(entry.width))
    }

    /// How many lines `entry` shows: the height it shows (its frame, or less where the text needs less) over one line's.
    static func lines(_ entry: Entry) -> Int {
        guard entry.oneLine.height > 0 else { return 1 }
        return Int((min(entry.height, entry.whole) / entry.oneLine.height).rounded())
    }

    /// Whether `entry` is wrapped into a narrow column (WO-113: Translate's line, one word a line beside its controls).
    static func isSqueezed(_ entry: Entry) -> Bool {
        entry.width > 0 && entry.width < squeezedWidth && lines(entry) >= squeezedLines
    }

    /// Why `entry` is clipped without an ellipsis (WO-113), or nil: one line narrower than its text that isn't already
    /// counted as trimmed, or a frame that runs past the left or right edge of a picture `width` wide. Not the top or
    /// bottom: a page scrolls, so a text below the fold is only further down. `frame` nil: no side check (a text that
    /// isn't shown, WO-118).
    static func clip(_ entry: Entry, frame: CGRect?, width: CGFloat?) -> String? {
        if entry.width > 0, lines(entry) <= 1, !isTrimmed(entry), entry.oneLine.width > entry.width + clipSlack {
            return "ideal \(Int(entry.oneLine.width.rounded())) > frame \(Int(entry.width.rounded()))"
        }
        if let frame, let width, crossesSide(minX: frame.minX, maxX: frame.maxX, width: width) {
            return "out of 0…\(Int(width.rounded())): \(Int(frame.minX.rounded()))…\(Int(frame.maxX.rounded()))"
        }
        return nil
    }

    /// WO-118: whether a frame from `minX` to `maxX` is cut by a side of a picture `width` wide. It must be in the
    /// picture (some of it between 0 and `width`) and reach past an edge by more than `clipSlack`. A frame wholly outside
    /// belongs to something not drawn there (a step sliding away, a page kept laid out at its last size), so it isn't a
    /// clip; one that crosses an edge is. check_snapshots.py's `wholly_outside` drops the former from either app.
    static func crossesSide(minX: CGFloat, maxX: CGFloat, width: CGFloat) -> Bool {
        guard width > 0, maxX > minX else { return false }
        let inPicture = maxX > 0 && minX < width
        return inPicture && (minX < -clipSlack || maxX > width + clipSlack)
    }

    /// Adds every probed text that `picture` shows cut off or broken inside a word, squeezed or clipped (WO-113), once
    /// per text, and writes the lists again (a run that stops halfway still leaves what it found). `width`: the
    /// picture's width, for a text out past its sides; nil checks no sides.
    static func audit(picture: String, width: CGFloat? = nil) {
        guard recording else { return }
        var seenTrimmed = Set<String>()
        var seenBroken = Set<String>()
        var seenSqueezed = Set<String>()
        var seenClipped = Set<String>()
        for (id, item) in entries.sorted(by: { $0.value.order < $1.value.order }) {
            let entry = item.entry
            let text = entry.text.replacingOccurrences(of: "\n", with: " ").trimmingCharacters(in: .whitespaces)
            guard !text.isEmpty else { continue }
            if isTrimmed(entry) {
                if seenTrimmed.insert(text).inserted {
                    trimmed.append("\(picture)\t\(text)" + (entry.expected ? "\texpected" : ""))
                }
            } else if !entry.expected, isBroken(entry) {
                if seenBroken.insert(text).inserted { broken.append("\(picture)\t\(text)\t\(entry.word)") }
            }
            guard !entry.expected else { continue }
            if isSqueezed(entry), seenSqueezed.insert(text).inserted {
                squeezed.append("\(picture)\t\(text)\t\(lines(entry))\t\(Int(entry.width.rounded()))")
            }
            // The picture's sides only for a text that is shown (WO-118): SwiftUI keeps pages and onboarding steps that
            // aren't shown laid out, at the size they last had, so their frames reach past a picture they aren't in
            // (3.17.0's first run: Words' rows in search-de, the next onboarding step in onboarding-en-1). A text that has
            // disappeared, or is under a hidden ancestor, has no frame here; one wholly outside the picture is no clip
            // either (`crossesSide`).
            let frame = shown[id] == true ? frames[id] : nil
            if let why = clip(entry, frame: frame, width: width), seenClipped.insert(text).inserted {
                clipped.append("\(picture)\t\(text)\t\(why)")
            }
        }
        write()
    }

    /// Writes both files, empty when nothing was found.
    static func write() {
        guard recording, let directory else { return }
        func save(_ lines: [String], _ name: String) {
            let text = lines.isEmpty ? "" : lines.joined(separator: "\n") + "\n"
            try? text.write(to: directory.appendingPathComponent(name), atomically: true, encoding: .utf8)
        }
        save(trimmed, "trimmed.txt")
        save(broken, "wordbreaks.txt")
        save(squeezed, "squeezed.txt")
        save(clipped, "clipped.txt")
    }
}

/// The probe's layout. Its first subview is the text as the page shows it, laid out and placed exactly as it would be
/// alone: its size, spacing and alignment guides are passed on. The two hidden copies after it are measured, never
/// shown.
struct FitProbeLayout: Layout {
    let token: FitProbe.Token
    let text: String
    let word: String
    let expected: Bool

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        subviews[0].sizeThatFits(proposal)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        subviews[0].place(at: bounds.origin, proposal: ProposedViewSize(bounds.size))
        guard subviews.count == 4 else { return }
        // The hidden copies are placed where the text is, at the sizes they are measured at; they draw nothing.
        let atWidth = ProposedViewSize(width: bounds.width, height: nil)
        subviews[1].place(at: bounds.origin, proposal: atWidth)
        subviews[2].place(at: bounds.origin, proposal: .unspecified)
        subviews[3].place(at: bounds.origin, proposal: .unspecified)
        let whole = subviews[1].sizeThatFits(atWidth).height
        let wordWidth = subviews[2].sizeThatFits(.unspecified).width
        let oneLine = subviews[3].sizeThatFits(.unspecified)
        FitProbe.note(self.token, FitProbe.Entry(text: self.text, word: self.word, expected: self.expected,
                                                 width: bounds.width, height: bounds.height, whole: whole,
                                                 wordWidth: wordWidth, oneLine: oneLine))
    }

    func spacing(subviews: Subviews, cache: inout ()) -> ViewSpacing {
        subviews[0].spacing
    }

    func explicitAlignment(of guide: VerticalAlignment, in bounds: CGRect, proposal: ProposedViewSize,
                           subviews: Subviews, cache: inout ()) -> CGFloat? {
        bounds.minY + subviews[0].dimensions(in: ProposedViewSize(bounds.size))[guide]
    }

    func explicitAlignment(of guide: HorizontalAlignment, in bounds: CGRect, proposal: ProposedViewSize,
                           subviews: Subviews, cache: inout ()) -> CGFloat? {
        bounds.minX + subviews[0].dimensions(in: ProposedViewSize(bounds.size))[guide]
    }
}

private struct FitProbeModifier: ViewModifier {
    let text: String
    /// nil: the font the text inherits (the HUD's notices take theirs from the capsule).
    let style: TextStyle?
    let expected: Bool
    @State private var token = FitProbe.Token()
    /// An ancestor that isn't shown (`.fitProbeHidden(true)`), WO-118.
    @Environment(\.fitProbeHidden) private var hiddenByAncestor

    func body(content: Content) -> some View {
        let word = RowFit.widestWord(self.text)
        return FitProbeLayout(token: self.token, text: self.text, word: word, expected: self.expected) {
            content
            self.styled(Text(self.text)).lineLimit(nil).fixedSize(horizontal: false, vertical: true)
                .hidden().accessibilityHidden(true)
            self.styled(Text(word)).lineLimit(1).fixedSize()
                .hidden().accessibilityHidden(true)
            // WO-113: the whole text on one line, for its ideal width and one line's height.
            self.styled(Text(self.text)).lineLimit(1).fixedSize()
                .hidden().accessibilityHidden(true)
        }
        // Where the text is in its hosting view, for a text out past the picture's sides (WO-113).
        .onGeometryChange(for: CGRect.self) { proxy in
            proxy.frame(in: .global)
        } action: { frame in
            FitProbe.place(self.token, frame)
        }
        // Whether it's in the visible hierarchy, for the side check (WO-118).
        .onAppear {
            FitProbe.show(self.token, !self.hiddenByAncestor)
        }
        .onDisappear {
            FitProbe.show(self.token, false)
        }
        .onChange(of: self.hiddenByAncestor) { _, hidden in
            FitProbe.show(self.token, !hidden)
        }
        // WO-118's deliberate test, off unless OPENTYPELESS_FITPROBE_SELFTEST=1. REMOVE BEFORE MERGING.
        .overlay(alignment: .leading) {
            FitProbeSelfTest(anchor: self.text)
        }
    }

    @ViewBuilder private func styled(_ text: Text) -> some View {
        if let style = self.style {
            text.textStyle(style)
        } else {
            text
        }
    }
}

/// WO-118's deliberate test (REMOVE BEFORE MERGING): with OPENTYPELESS_FITPROBE_SELFTEST=1, in a snapshot run, the
/// last onboarding step's English "More:" gets a 900-wide `Text` with `.fixedSize()` beside it, in the 640-wide window.
/// Its frame crosses the window's right edge, so `clipped.txt` must list it ("onboarding-en-4.png", "WO-118 self-test:
/// …", "out of 0…640: …"): proof that the side check sees a probe on screen. Draws nothing otherwise.
private struct FitProbeSelfTest: View {
    static let isOn = ProcessInfo.processInfo.environment["OPENTYPELESS_FITPROBE_SELFTEST"] == "1"
    static let line = "WO-118 self-test: a 900-wide line in a 640-wide window"
    let anchor: String

    var body: some View {
        if Self.isOn, self.anchor == "More:" {
            Text(Self.line).textStyle(.caption).lineLimit(1)
                .frame(width: 900, alignment: .leading)
                .fixedSize()
                .fitProbe(Self.line, .caption)
        }
    }
}

/// WO-118: whether an ancestor of a probed text isn't shown, though SwiftUI keeps it laid out (a page or a step drawn
/// at opacity 0, kept for a transition). Set with `.fitProbeHidden(_:)`.
private struct FitProbeHiddenKey: EnvironmentKey {
    static let defaultValue = false
}

extension EnvironmentValues {
    var fitProbeHidden: Bool {
        get { self[FitProbeHiddenKey.self] }
        set { self[FitProbeHiddenKey.self] = newValue }
    }
}

extension View {
    /// Marks this view's probed texts as not shown while `hidden` (WO-118): a page or step SwiftUI keeps laid out at
    /// opacity 0. They're still checked for trims and word breaks, but not against the picture's sides. Outside a
    /// snapshot run it changes nothing.
    @ViewBuilder func fitProbeHidden(_ hidden: Bool) -> some View {
        if FitProbe.recording {
            environment(\.fitProbeHidden, hidden)
        } else {
            self
        }
    }

    /// Records whether this text, `text` in `style`, is cut off or broken inside a word in a snapshot (`FitProbe`).
    /// Put it after the text's own line limit and `fixedSize`, and before any `layoutPriority`. Outside a snapshot run it
    /// changes nothing. `style` nil: the font the text inherits. `expected`: the text is meant to be cut (a dictation's
    /// preview), so a trim is listed apart and a word break isn't reported.
    @ViewBuilder func fitProbe(_ text: String, _ style: TextStyle?, expected: Bool = false) -> some View {
        if FitProbe.recording {
            modifier(FitProbeModifier(text: text, style: style, expected: expected))
        } else {
            self
        }
    }
}
