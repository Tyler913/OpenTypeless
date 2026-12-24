// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - A sample on the stage, only to look at (WO-201, 4.0)

/// The `Stage` with a sample as it stands, whole, without a card of its own: the onboarding's. The modes' panes have theirs with
/// a trial in it (`ModeStage`).
struct FixedModeSample: View {
    let sample: ModeSample

    var body: some View {
        Stage(framed: false) {
            text(sample.said, .rowTitle, Sheet.secondary)
        } got: {
            text(sample.got, .reading, Sheet.primary)
        }
    }

    private func text(_ text: String, _ style: TextStyle, _ ink: Color) -> some View {
        Text(text)
            .textStyle(style)
            .foregroundStyle(ink)
            .fixedSize(horizontal: false, vertical: true)
            .fitProbe(text, style)
    }
}
