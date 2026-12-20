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
    }

    /// One probed text's place in `entries`, for as long as the view lives. It is SwiftUI `@State`, so it goes away
    /// with the view, and its entry goes with it. A text that is no longer shown isn't reported.
    final class Token {
        deinit {
            FitProbe.entries[ObjectIdentifier(self)] = nil
        }
    }

    nonisolated(unsafe) private static var entries: [ObjectIdentifier: (order: Int, entry: Entry)] = [:]
    nonisolated(unsafe) private static var nextOrder = 0
    nonisolated(unsafe) private static var trimmed: [String] = []
    nonisolated(unsafe) private static var broken: [String] = []

    static func note(_ token: Token, _ entry: Entry) {
        let id = ObjectIdentifier(token)
        if let known = entries[id] {
            entries[id] = (known.order, entry)
        } else {
            entries[id] = (nextOrder, entry)
            nextOrder += 1
        }
    }

    /// Forgets what the last hosting view placed: called before a new one is laid out, so a view that was released
    /// late isn't reported in the next one's pictures.
    static func reset() {
        entries.removeAll()
    }

    /// Whether `entry` needs more room than it got: more than half a line of 11 pt text past its frame (so rounding
    /// never counts).
    static func isTrimmed(_ entry: Entry) -> Bool {
        entry.width > 0 && entry.height > 0 && entry.whole > entry.height + 6
    }

    static func isBroken(_ entry: Entry) -> Bool {
        entry.height > 0 && RowFit.breaksWord(word: Double(entry.wordWidth), lineWidth: Double(entry.width))
    }

    /// Adds every probed text that `picture` shows cut off or broken inside a word, once per text, and writes both
    /// lists again (a run that stops halfway still leaves what it found).
    static func audit(picture: String) {
        guard recording else { return }
        var seenTrimmed = Set<String>()
        var seenBroken = Set<String>()
        for item in entries.values.sorted(by: { $0.order < $1.order }) {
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
        guard subviews.count == 3 else { return }
        // The hidden copies are placed where the text is, at the sizes they are measured at; they draw nothing.
        let atWidth = ProposedViewSize(width: bounds.width, height: nil)
        subviews[1].place(at: bounds.origin, proposal: atWidth)
        subviews[2].place(at: bounds.origin, proposal: .unspecified)
        let whole = subviews[1].sizeThatFits(atWidth).height
        let wordWidth = subviews[2].sizeThatFits(.unspecified).width
        FitProbe.note(self.token, FitProbe.Entry(text: self.text, word: self.word, expected: self.expected,
                                                 width: bounds.width, height: bounds.height, whole: whole,
                                                 wordWidth: wordWidth))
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

    func body(content: Content) -> some View {
        let word = RowFit.widestWord(self.text)
        return FitProbeLayout(token: self.token, text: self.text, word: word, expected: self.expected) {
            content
            self.styled(Text(self.text)).lineLimit(nil).fixedSize(horizontal: false, vertical: true)
                .hidden().accessibilityHidden(true)
            self.styled(Text(word)).lineLimit(1).fixedSize()
                .hidden().accessibilityHidden(true)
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

extension View {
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
