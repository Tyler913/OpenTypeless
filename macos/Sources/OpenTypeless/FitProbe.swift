import AppKit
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
    /// Where each probed text is in its hosting view, the page or step it's part of (WO-126), and how many pictures had
    /// been audited when it was placed there, kept apart from its entry: a frame can come before the text's first
    /// placement or after it, and either keeps the other.
    nonisolated(unsafe) private static var frames: [ObjectIdentifier: (frame: CGRect, scope: Scope?, audits: Int)] = [:]
    /// WO-176: where the texts are drawn that must be seen (check_snapshots.py's INK_TEXTS) or stand on one line (its
    /// ONE_LINE, WO-223), for the pictures whose names start so; the same as Windows' `TrimAudit.RectPictures`.
    /// `textrects.txt` gets every probed text of the page (`.fitProbe`) and every marked one (`.textRect`) that's in them,
    /// and in every picture what its contrast is measured of (WO-223, `Measured`, in a ninth column), as "picture, text,
    /// left, top, right, bottom, width, height" in points from the top left.
    static let rectPictures = ["modes-own-", "modes-custom-mode-context-", "history-redone-", "onboarding-", "default-en-settings-recording",
                               "popover-", "modes-custom-modes-full-"]
    nonisolated(unsafe) private static var rects: [String] = []
    /// What check_snapshots.py measures the drawn contrast of, in every picture it's in (WO-223).
    enum Measured: String {
        /// What an empty field says (`FieldPrompt`).
        case prompt
        /// A "?" (`HelpTip`).
        case help
    }

    /// The marks of the views alive now; one goes with its view.
    @MainActor static let marks = NSHashTable<FitProbeMark>.weakObjects()

    /// Adds `picture`'s texts and their rectangles, for a picture of `size`.
    @MainActor private static func recordRects(_ picture: String, pictureScope: String?, size: CGSize) {
        let named = rectPictures.contains { picture.hasPrefix($0) }
        func add(_ text: String, _ rect: CGRect, _ measured: Measured? = nil) {
            let line = text.replacingOccurrences(of: "\n", with: " ").replacingOccurrences(of: "\t", with: " ")
                .trimmingCharacters(in: .whitespaces)
            guard !line.isEmpty, rect.width > 0, rect.height > 0 else { return }
            let numbers = [rect.minX, rect.minY, rect.maxX, rect.maxY, size.width, size.height]
                .map { String(format: "%.1f", Double($0)) }
            rects.append(([picture, line] + numbers + (measured.map { [$0.rawValue] } ?? [])).joined(separator: "\t"))
        }
        if named {
            for (id, item) in entries.sorted(by: { $0.value.order < $1.value.order }) {
                if let frame = sideFrame(id, pictureScope: pictureScope, width: size.width) { add(item.entry.text, frame) }
            }
        }
        for mark in marks.allObjects where (named || mark.measured != nil) && (mark.scope == nil || mark.scope?.name == pictureScope) {
            // One measured is in every picture's list, so it has to be in this picture's window: as large as the picture.
            if mark.measured != nil, let shown = mark.window?.contentView?.bounds.size,
               abs(shown.width - size.width) > 1 || abs(shown.height - size.height) > 1 { continue }
            if let rect = mark.rect { add(mark.text, rect, mark.measured) }
        }
    }

    /// How many pictures `audit` has gone through (WO-126). A frame placed before the last one is stale: one view goes
    /// through a picture at each size, and a row a lazy container no longer lays out keeps the frame it had at the size
    /// before.
    nonisolated(unsafe) private static var audits = 0
    /// How many pictures had been audited when each probed text was last laid out (its layout placed it), WO-126: a text
    /// whose frame didn't change is laid out again without being placed again.
    nonisolated(unsafe) private static var laidOut: [ObjectIdentifier: Int] = [:]

    /// WO-126: the page or onboarding step a probed text is part of, set by the view that hosts it
    /// (`.fitProbeScope(_:)`: Settings' detail view, the onboarding step), nil outside one (the sidebar, the HUD, the
    /// panel). SwiftUI keeps pages and steps that aren't drawn laid out, at the size they last had (WO-118's
    /// onAppear/onDisappear couldn't tell them apart), and a hosting view captured earlier can lay itself out again
    /// later (a change of the UI language rebuilds every Settings view). So a probe doesn't say whether it appeared, but
    /// which page or step it belongs to, and a picture says which one it shows (`scope(ofPicture:)`).
    struct Scope: Equatable {
        let name: String
        /// The view that set the scope: one per page or step shown, so the same page in another hosting view (an
        /// earlier picture's, laid out again at its own size) is told apart by its window.
        let host: Host

        static func == (lhs: Scope, rhs: Scope) -> Bool {
            lhs.name == rhs.name && lhs.host === rhs.host
        }
    }

    /// A scope's host (WO-126): a plain view in the page's or step's background, for the window it's in. SwiftUI
    /// `@State` of the view that sets the scope, so it goes with that view. A picture is taken of a window that's
    /// ordered in, and every earlier picture's window has been ordered out (`UISnapshots.save`, `captureLanded`), so
    /// only the picture's own page has a visible window.
    final class Host: @unchecked Sendable {
        weak var view: NSView?
    }

    /// A squeezed text (WO-113): this many lines or more, in a frame narrower than this (the same numbers as Windows).
    static let squeezedLines = 3
    static let squeezedWidth: CGFloat = 160
    /// How far past its frame or the picture's edge a text may reach before it counts as clipped: rounding.
    static let clipSlack: CGFloat = 1

    static func note(_ token: Token, _ entry: Entry) {
        let id = ObjectIdentifier(token)
        laidOut[id] = audits
        if let known = entries[id] {
            entries[id] = (known.order, entry)
        } else {
            entries[id] = (nextOrder, entry)
            nextOrder += 1
        }
    }

    /// Where a probed text is in its hosting view, as it's laid out again, and the page or step it's part of (WO-126).
    static func place(_ token: Token, _ frame: CGRect, scope: Scope?) {
        frames[ObjectIdentifier(token)] = (frame, scope, audits)
    }

    /// A probed text's page or step, when it changes after its frame was placed (WO-126).
    static func rescope(_ token: Token, _ scope: Scope?) {
        let id = ObjectIdentifier(token)
        if let placed = frames[id] { frames[id] = (placed.frame, scope, placed.audits) }
    }

    /// Forgets a probed text's frame along with its entry, once its view is gone.
    static func forget(_ id: ObjectIdentifier) {
        entries[id] = nil
        frames[id] = nil
        laidOut[id] = nil
    }

    /// The pages a picture's name can name (WO-126): `SettingsPage`'s ids.
    static let pages = Set(SettingsPage.allCases.map(\.id))
    /// Pictures named after what they show rather than after a page (WO-126): their first word, and the page.
    static let pictureAliases = ["landed": "settings-recording", "links": "settings-general", "general": "settings-general",
                                 "providers": "settings-ai", "shortcut": "modes"]
    /// Pictures whose page follows the language: `default-en-modes.png`, `wide-de-settings-ai.png`,
    /// `narrow-de-history-long.png`.
    static let sizedPrefixes: Set<String> = ["default", "settings", "wide", "narrow", "bottom", "crowded", "warning",
                                             "opening"]

    /// WO-126: the page or step `picture` shows, the scope its probes must have to take part in the side check, or nil
    /// for a picture of no page (the HUD, the panel, the Scratchpad, search's results), which checks only probes with
    /// no scope. The same table as check_snapshots.py's `picture_scope`:
    /// - `onboarding-<lang>-<n>.png` (and `…-<n>-permission`): `onboarding-<n>`;
    /// - `<size>-<lang>-<page>….png` (`default`, `settings`, `wide`, `narrow`, `bottom`, `crowded`, `warning`): the page,
    ///   the longest there is (`words-you` before `words`, WO-217);
    /// - `<page>-….png` (`history-long-en.png`, `modes-own-en.png`): the page;
    /// - `landed-*` Recording & text, `links-*` and `general-*` General, `providers-removed-*` AI providers,
    ///   `shortcut-ask-set-*` Modes.
    static func scope(ofPicture picture: String) -> String? {
        let stem = picture.hasSuffix(".png") ? String(picture.dropLast(4)) : picture
        let words = stem.split(separator: "-", omittingEmptySubsequences: false).map(String.init)
        guard let first = words.first else { return nil }
        if first == "onboarding" {
            return words.count >= 3 ? "onboarding-\(words[2])" : nil
        }
        if sizedPrefixes.contains(first) {
            guard words.count >= 3 else { return nil }
            if words.count >= 4, pages.contains("\(words[2])-\(words[3])") { return "\(words[2])-\(words[3])" }
            return pages.contains(words[2]) ? words[2] : nil
        }
        if pages.contains(first) { return first }
        return pictureAliases[first]
    }

    /// WO-126: the frame of a probed text that takes part in the side check of a picture of `pictureScope`
    /// (`scope(ofPicture:)`), or nil:
    /// - only a text placed or laid out since the last picture was audited: one view is captured at each size in turn,
    ///   and a row that a lazy container (a grouped form, History's list) no longer lays out keeps the frame it had at
    ///   the size before;
    /// - a text with no scope (the sidebar, the HUD, the panel) always;
    /// - one with a scope only in a picture of that page or step, while its page or step is in a visible window (the
    ///   same page in an earlier picture's hosting view, ordered out but laid out again when the UI language changes, is
    ///   at that picture's size), and only where it's in the window's height: a text below the fold isn't in the
    ///   picture.
    @MainActor static func sideFrame(_ id: ObjectIdentifier, pictureScope: String?, width: CGFloat?) -> CGRect? {
        guard width != nil, let placed = frames[id], placed.audits == audits || laidOut[id] == audits else { return nil }
        guard let owner = placed.scope else { return placed.frame }
        guard owner.name == pictureScope, let window = owner.host.view?.window, window.isVisible,
              let height = window.contentView?.bounds.height,
              placed.frame.maxY > 0, placed.frame.minY < height else { return nil }
        return placed.frame
    }

    /// Forgets what the last hosting view placed: called before a new one is laid out, so a view that was released
    /// late isn't reported in the next one's pictures.
    static func reset() {
        entries.removeAll()
        frames.removeAll()
        laidOut.removeAll()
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
    /// bottom: a page scrolls, so a text below the fold is only further down. `frame` nil: no side check (a text of
    /// another page or step than the picture's, WO-126).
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
    /// picture's width, for a text out past its sides; nil checks no sides. `height`: the picture's, for the texts'
    /// rectangles (WO-176); nil records none.
    @MainActor static func audit(picture: String, width: CGFloat? = nil, height: CGFloat? = nil) {
        guard recording else { return }
        var seenTrimmed = Set<String>()
        var seenBroken = Set<String>()
        var seenSqueezed = Set<String>()
        var seenClipped = Set<String>()
        let pictureScope = scope(ofPicture: picture)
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
            // The picture's sides only for a text of the page or step the picture shows (WO-126): SwiftUI keeps pages and
            // onboarding steps that aren't drawn laid out, at the size they last had, so their frames reach past a
            // picture they aren't in (3.17.0: Words' rows in search-de; 3.18.0: onboarding-en-1, and
            // narrow-de-history-long the Keys page's texts). A frame wholly outside the picture is no clip either
            // (`crossesSide`). A side clip names its text's scope in a fourth column, which check_snapshots.py holds to
            // the same table.
            let frame = sideFrame(id, pictureScope: pictureScope, width: width)
            if let why = clip(entry, frame: frame, width: width), seenClipped.insert(text).inserted {
                let owner = why.hasPrefix("out of ") ? frames[id]?.scope?.name : nil
                clipped.append("\(picture)\t\(text)\t\(why)" + (owner.map { "\tscope=\($0)" } ?? ""))
            }
        }
        if let width, let height {
            recordRects(picture, pictureScope: pictureScope, size: CGSize(width: width, height: height))
        }
        audits += 1
        write()
    }

    /// Writes the files, empty when nothing was found.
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
        save(rects, "textrects.txt")
    }
}

/// A text marked with `.textRect` (WO-176): a plain view behind it, asked where it is as the picture is taken, so a page
/// that scrolled meanwhile doesn't leave an old place behind. Draws nothing and takes no clicks.
final class FitProbeMark: NSView {
    var text = ""
    /// What's between the view's edges and the text: a pop-up's padding and its chevron.
    var insets = EdgeInsets()
    /// Only this much of the text's height, from its top: a field's first line, however tall the field is.
    var line: CGFloat?
    /// Its contrast is measured (WO-223): written for every picture it's in, whole and not scrolled out of sight.
    var measured: FitProbe.Measured?
    var scope: FitProbe.Scope?

    override var isFlipped: Bool { true }
    override func hitTest(_ point: NSPoint) -> NSView? { nil }

    /// Where the text is in its window's content, from the top left; nil when the window isn't showing it.
    var rect: CGRect? {
        guard let window, window.isVisible, let content = window.contentView, !isHiddenOrHasHiddenAncestor else { return nil }
        let room = bounds.height - insets.top - insets.bottom
        let inside = CGRect(x: insets.leading, y: insets.top, width: bounds.width - insets.leading - insets.trailing,
                            height: min(room, line ?? room))
        guard inside.width > 0, inside.height > 0 else { return nil }
        if measured != nil, !visibleRect.insetBy(dx: -0.5, dy: -0.5).contains(inside) { return nil }
        var placed = convert(inside, to: content)
        if !content.isFlipped { placed.origin.y = content.bounds.height - placed.maxY }
        return placed
    }
}

private struct FitProbeMarkView: NSViewRepresentable {
    let text: String
    let insets: EdgeInsets
    let line: CGFloat?
    let measured: FitProbe.Measured?
    @Environment(\.fitProbeScope) private var scope

    func makeNSView(context: Context) -> FitProbeMark {
        let mark = FitProbeMark()
        update(mark)
        FitProbe.marks.add(mark)
        return mark
    }

    func updateNSView(_ mark: FitProbeMark, context: Context) {
        update(mark)
    }

    private func update(_ mark: FitProbeMark) {
        mark.text = text
        mark.insets = insets
        mark.line = line
        mark.measured = measured
        mark.scope = scope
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

    /// Only a guide the text sets itself: a plain text sets none, and a stack then lines up its padded edge. Always giving
    /// one lined up the text's own edge instead, so in the pictures alone the panel's padded "In Mail: Email reply" pushed
    /// the rows under it 36 out past the panel (3.21.0).
    func explicitAlignment(of guide: HorizontalAlignment, in bounds: CGRect, proposal: ProposedViewSize,
                           subviews: Subviews, cache: inout ()) -> CGFloat? {
        subviews[0].dimensions(in: ProposedViewSize(bounds.size))[explicit: guide].map { bounds.minX + $0 }
    }
}

private struct FitProbeModifier: ViewModifier {
    let text: String
    /// nil: the font the text inherits (the HUD's notices take theirs from the capsule).
    let style: TextStyle?
    let numeric: Bool
    let expected: Bool
    @State private var token = FitProbe.Token()
    /// The page or step the text is part of (WO-126), nil outside one.
    @Environment(\.fitProbeScope) private var scope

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
            FitProbe.place(self.token, frame, scope: self.scope)
        }
        // A scope that comes after the frame keeps it (WO-126).
        .onChange(of: self.scope) { _, scope in
            FitProbe.rescope(self.token, scope)
        }
    }

    @ViewBuilder private func styled(_ text: Text) -> some View {
        if let style = self.style {
            text.textStyle(style, numeric: self.numeric)
        } else {
            text
        }
    }
}

/// WO-126: the page or onboarding step the probed texts under a view are part of (`FitProbe.Scope`), nil by default.
/// Set with `.fitProbeScope(_:)`.
private struct FitProbeScopeKey: EnvironmentKey {
    static let defaultValue: FitProbe.Scope? = nil
}

extension EnvironmentValues {
    var fitProbeScope: FitProbe.Scope? {
        get { self[FitProbeScopeKey.self] }
        set { self[FitProbeScopeKey.self] = newValue }
    }
}

/// Sets the scope (WO-126), with a plain view behind its content for the window it's in, so the same page laid out in
/// an earlier picture's hosting view is told apart from the one in the picture.
private struct FitProbeScopeModifier: ViewModifier {
    let name: String
    @State private var host = FitProbe.Host()

    func body(content: Content) -> some View {
        content
            .environment(\.fitProbeScope, FitProbe.Scope(name: self.name, host: self.host))
            .background(FitProbeHostView(host: self.host).accessibilityHidden(true))
    }
}

/// The scope's host view (WO-126): draws nothing, takes no events, and is as large as what it's behind.
private struct FitProbeHostView: NSViewRepresentable {
    let host: FitProbe.Host

    func makeNSView(context: Context) -> NSView {
        let view = NSView()
        self.host.view = view
        return view
    }

    func updateNSView(_ nsView: NSView, context: Context) {
        self.host.view = nsView
    }
}

extension View {
    /// Names the page or onboarding step this view hosts (WO-126): `SettingsPage.id`, or `onboarding-<n>` for the
    /// guide's n-th step, as the pictures name them (`FitProbe.scope(ofPicture:)`). Its probed texts then take part in
    /// the side check only in a picture of that page or step. Outside a snapshot run it changes nothing.
    @ViewBuilder func fitProbeScope(_ name: String) -> some View {
        if FitProbe.recording {
            modifier(FitProbeScopeModifier(name: name))
        } else {
            self
        }
    }

    /// Records where this view draws `text` in a snapshot (WO-176, `FitProbe.rectPictures`), for a text without a
    /// `fitProbe`: a pop-up's value, a field's text. `insets`: what's round the text in the view; `line`: only this much of
    /// its height; `measured`: its contrast is checked, as what (`FitProbe.Measured`). Outside a snapshot run it changes nothing.
    @ViewBuilder func textRect(_ text: String, insets: EdgeInsets = EdgeInsets(), line: CGFloat? = nil,
                               measured: FitProbe.Measured? = nil) -> some View {
        if FitProbe.recording {
            background(FitProbeMarkView(text: text, insets: insets, line: line, measured: measured).accessibilityHidden(true))
        } else {
            self
        }
    }

    /// Records whether this text, `text` in `style`, is cut off or broken inside a word in a snapshot (`FitProbe`).
    /// Put it after the text's own line limit and `fixedSize`, and before any `layoutPriority`. Outside a snapshot run it
    /// changes nothing. `style` nil: the font the text inherits. `expected`: the text is meant to be cut (a dictation's
    /// preview), so a trim is listed apart and a word break isn't reported. `numeric`: as the text's own `.textStyle`; without
    /// it a time in figures of one width was measured with a wider 4, and said to be cut off at some hours of the day.
    @ViewBuilder func fitProbe(_ text: String, _ style: TextStyle?, numeric: Bool = false, expected: Bool = false) -> some View {
        if FitProbe.recording {
            modifier(FitProbeModifier(text: text, style: style, numeric: numeric, expected: expected))
        } else {
            self
        }
    }
}
