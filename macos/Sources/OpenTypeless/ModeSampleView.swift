// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - What you say, what you get (WO-201)

/// The words of a mode's sample.
enum ModeSampleText {
    static var said: String { L("你说的", "What you say") }
    static var got: String { L("你得到的", "What you get") }
    /// Edit selection's first part, which starts with the text selected.
    static var selected: String { L("选中的文字和你说的", "What you select and say") }
}

/// The face of a mode's page, the first thing under "What it does" on all five kinds of page: what's said, quiet, beside the
/// voice's amber bars, and under it what comes out, larger and in full ink, at the caret; a hairline runs from one mark down to
/// the other. The marks are the app's own (`Brand.voiceFill`, `Brand.caret`), in what they mean everywhere: a voice, and
/// text landing. Windows: `ModeSampleView`.
struct ModeSampleView<Said: View, Got: View>: View {
    let saidLabel: String
    let said: Said
    let got: Got

    init(saidLabel: String = ModeSampleText.said, @ViewBuilder said: () -> Said, @ViewBuilder got: () -> Got) {
        self.saidLabel = saidLabel
        self.said = said()
        self.got = got()
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Space.m) {
            ModeSamplePart(label: saidLabel, mark: { VoiceMark() }, text: { said })
                .background { thread }
            ModeSamplePart(label: ModeSampleText.got, mark: { CaretMark() }, text: { got })
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.vertical, Space.m)
    }

    /// From under the voice's mark to just over the caret's, through the gap between the parts.
    private var thread: some View {
        HStack(spacing: 0) {
            Rectangle()
                .fill(Sheet.secondary.opacity(0.3))
                .frame(width: 1)
                .frame(width: ModeSampleMetrics.markWidth)
            Spacer(minLength: 0)
        }
        .padding(.top, ModeSampleMetrics.labelHeight + Space.xs)
        .padding(.bottom, Space.xs - Space.m)
        .accessibilityHidden(true)
    }
}

private enum ModeSampleMetrics {
    static let markWidth: CGFloat = 16
    /// A label's line, and the marks beside it.
    static let labelHeight: CGFloat = 16
}

/// A part: its mark in a column of its own, its label and its text beside it. VoiceOver reads it as one.
private struct ModeSamplePart<Mark: View, Content: View>: View {
    let label: String
    @ViewBuilder var mark: Mark
    @ViewBuilder var text: Content

    var body: some View {
        HStack(alignment: .top, spacing: Space.m) {
            mark
                .frame(width: ModeSampleMetrics.markWidth, height: ModeSampleMetrics.labelHeight)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: Space.xs) {
                Text(label)
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .frame(minHeight: ModeSampleMetrics.labelHeight)
                text
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .accessibilityElement(children: .combine)
    }
}

/// The logo's three bars of a voice, in amber.
private struct VoiceMark: View {
    private static let bars: [CGFloat] = [6, 12, 8]

    var body: some View {
        HStack(spacing: 2) { // spacing-exempt: a glyph, not a layout
            ForEach(Self.bars, id: \.self) { height in
                Capsule().fill(Brand.voiceFill).frame(width: 2, height: height)
            }
        }
    }
}

/// The logo's caret, in crimson.
private struct CaretMark: View {
    var body: some View {
        Capsule().fill(Brand.caret).frame(width: 2, height: 14)
    }
}

// MARK: - A fixed sample, and a mode's own

/// `ModeSampleView` for a sample as it stands (`ModeSamples`): the built-in modes' whole, on as many lines as it takes; a mode
/// of the speaker's own (`isOwn`) with what's said on one line and the result on a few, each line cut with "…" by itself
/// (`ModeSamples.lines`), so the top of its page stays a face and a sign-off shows.
struct FixedModeSample: View {
    let sample: ModeSample
    var isOwn = false

    var body: some View {
        ModeSampleView(saidLabel: sample.selected == nil ? ModeSampleText.said : ModeSampleText.selected) {
            if let selected = sample.selected {
                Text(selected)
                    .textStyle(.rowTitle)
                    .foregroundStyle(Sheet.primary)
                    .fixedSize(horizontal: false, vertical: true)
                    .background {
                        RoundedRectangle(cornerRadius: Space.xs, style: .continuous)
                            .fill(Brand.selection)
                            .padding(.horizontal, -Space.xs)
                    }
            }
            Text(sample.said)
                .textStyle(.rowTitle)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(isOwn ? 1 : nil)
                .truncationMode(.tail)
                .fixedSize(horizontal: false, vertical: true)
                .fitProbe(sample.said, .rowTitle, expected: isOwn)
        } got: {
            if isOwn {
                // As far apart as the lines of one text in this style.
                VStack(alignment: .leading, spacing: 6) { // spacing-exempt: the reading style's line spacing
                    ForEach(Array(ModeSamples.lines(of: sample.got).enumerated()), id: \.offset) { _, line in
                        self.result(line.text, limit: line.limit)
                    }
                }
            } else {
                result(sample.got, limit: nil)
            }
        }
    }

    private func result(_ text: String, limit: Int?) -> some View {
        Text(text)
            .textStyle(.reading)
            .foregroundStyle(Sheet.primary)
            .lineLimit(limit)
            .truncationMode(.tail)
            .fixedSize(horizontal: false, vertical: true)
            .fitProbe(text, .reading, expected: isOwn)
    }
}

/// The top of a page of the speaker's own mode: its sample, or nothing while there's none. It changes under the hands that
/// type an example or run a trial further down, so the page is scrolled by as much as its height changed and what they work on
/// stays where it is.
struct OwnModeSample: View {
    let sample: ModeSample?
    let scroll: PageScroll

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            if let sample {
                FixedModeSample(sample: sample, isOwn: true)
                CardDivider()
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .onGeometryChange(for: CGSize.self) { $0.size } action: { old, new in
            // A page's first layout, and a window that's resized, aren't a sample that changed.
            guard old.width > 0, abs(old.width - new.width) < 1, abs(old.height - new.height) >= 1 else { return }
            self.scroll.shift(by: new.height - old.height)
        }
    }
}
