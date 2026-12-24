// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - A mode's sample on the stage (WO-201, 4.0)

/// The `Stage` with a sample as it stands (`ModeSamples`), the first thing on all five kinds of mode page: the built-in modes'
/// whole, on as many lines as it takes; a mode of the speaker's own (`isOwn`) with what's said on three lines at most and the
/// result on a few, each line cut with "…" by itself (`ModeSamples.lines`), so the top of its page stays a face and a
/// sign-off shows. `framed`: as `Stage`'s; without a card of its own the two texts are a size smaller.
struct FixedModeSample: View {
    let sample: ModeSample
    var isOwn = false
    var framed = true

    private var saidStyle: TextStyle { framed ? .reading : .rowTitle }
    private var gotStyle: TextStyle { framed ? .stage : .reading }

    var body: some View {
        Stage(framed: framed, saidLabel: sample.selected == nil ? StageLabel.said : StageLabel.selected) {
            if let selected = sample.selected {
                Text(selected)
                    .textStyle(saidStyle)
                    .foregroundStyle(Sheet.primary)
                    .fixedSize(horizontal: false, vertical: true)
                    .background {
                        RoundedRectangle(cornerRadius: Space.xs, style: .continuous)
                            .fill(Brand.selection)
                            .padding(.horizontal, -Space.xs)
                    }
            }
            Text(sample.said)
                .textStyle(saidStyle)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(isOwn ? 3 : nil)
                .truncationMode(.tail)
                .fixedSize(horizontal: false, vertical: true)
                .fitProbe(sample.said, saidStyle, expected: isOwn)
        } got: {
            if isOwn {
                // As far apart as the lines of one text in this style.
                VStack(alignment: .leading, spacing: Space.s) {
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
            .textStyle(gotStyle)
            .foregroundStyle(Sheet.primary)
            .lineLimit(limit)
            .truncationMode(.tail)
            .fixedSize(horizontal: false, vertical: true)
            .fitProbe(text, gotStyle, expected: isOwn)
    }
}

/// The top of a page of the speaker's own mode: its sample and the room under it, or nothing while there's none. It changes
/// under the hands that type an example or run a trial further down, so the page is scrolled by as much as its height changed
/// and what they work on stays where it is.
struct OwnModeSample: View {
    let sample: ModeSample?
    let scroll: PageScroll

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            if let sample {
                FixedModeSample(sample: sample, isOwn: true)
                    .padding(.bottom, Space.l)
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
