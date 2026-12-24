// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - About me (WO-186)

/// The words of Style's About me, which the mode editor's link and the sync folder's kept versions say too. Windows:
/// `AboutMeText`.
enum AboutMeText {
    static var heading: String { L("关于我", "About me") }

    /// Where it's used, under the card and as the link's tooltip once there's a name.
    static var caption: String { L("你的模式和「提问」会用到这些，整理不会。", "Your modes and Ask use this. Clean-up doesn't.") }

    /// The mode editor's link to the card: "About me ›", or "Add your name ›" while there's neither a name nor a sign-off
    /// (WO-203), which its tooltip gives the reason for.
    static func link(_ about: AboutMe) -> (title: String, help: String) {
        if about.signs { return (title: heading + " ›", help: caption) }
        return (title: L("填写你的名字", "Add your name") + " ›",
                help: L("落款需要你的名字。你的模式和「提问」会用到，整理不会。",
                        "A sign-off needs your name. Your modes and Ask use it, clean-up doesn't."))
    }

    static func title(_ field: AboutMe.Field) -> String {
        switch field {
        case .name: return L("你的名字", "Your name")
        case .signOff: return L("你的落款", "How you sign off")
        case .work: return L("你的工作", "What you do")
        }
    }

    /// An example in the empty field; the name needs none.
    static func example(_ field: AboutMe.Field) -> String {
        switch field {
        case .name: return ""
        case .signOff: return L("例如：祝好，小林", "For example: Best, Sam")
        case .work: return L("例如：产品设计", "For example: product design")
        }
    }

    /// Where the card is, for the mode editor's link.
    static var anchor: SettingsAnchor { SettingsAnchor(page: .style, section: heading) }
}

/// Style's About me: the speaker's name, how they sign off (one line or two) and what they do, each optional and kept as
/// it's typed (`AboutMe.typed`: no control characters, cut at the field's limit), a counter from three quarters of it. The
/// three fields are as wide as each other, so the card reads as a form. Windows: `AboutMeCard`.
struct AboutMeCard: View {
    @ObservedObject var settings: AppSettings

    private enum Metrics {
        static let fieldMin: CGFloat = 200
        static let fieldMax: CGFloat = 320
        /// The sign-off's text view sets its first character 5 pt in (its line fragment padding, as `NoteEditor` says); the
        /// two fields of one line start their text on that line too (WO-204).
        static let lead: CGFloat = 5
        /// The sign-off's box, in lines, before it scrolls.
        static let signOffLines: ClosedRange<Int> = 2...4
    }

    var body: some View {
        CardSection(title: AboutMeText.heading, footer: AboutMeText.caption) {
            row(.name, text: $settings.aboutMeName) { line(.name, text: $settings.aboutMeName) }
            CardDivider()
            row(.signOff, text: $settings.aboutMeSignOff) {
                NoteEditor(text: $settings.aboutMeSignOff, placeholder: AboutMeText.example(.signOff), height: 0,
                           fadesEdges: true, fitLines: Metrics.signOffLines)
            }
            CardDivider()
            row(.work, text: $settings.aboutMeWork) { line(.work, text: $settings.aboutMeWork) }
        }
    }

    /// A field of one line.
    private func line(_ field: AboutMe.Field, text: Binding<String>) -> some View {
        TextField("", text: text)
            .fieldPrompt(AboutMeText.example(field), isEmpty: text.wrappedValue.isEmpty)
            .sheetField(lead: Metrics.lead)
    }

    private func row<Box: View>(_ field: AboutMe.Field, text: Binding<String>, @ViewBuilder box: () -> Box) -> some View {
        let title = AboutMeText.title(field)
        let counter = CustomModeText.counter(text.wrappedValue.count, limit: field.limit, from: field.limit * 3 / 4)
        let content = box()
        return CardRow(title: title, growsTrailing: true) {
            HStack(spacing: Sheet.controlGap) {
                if let counter {
                    Text(counter).textStyle(.detail, numeric: true).foregroundStyle(Sheet.secondary).fixedSize()
                }
                content
                    .frame(minWidth: Metrics.fieldMin, idealWidth: Metrics.fieldMin, maxWidth: Metrics.fieldMax)
                    .accessibilityLabel(title)
            }
        }
        .onChange(of: text.wrappedValue) { _, typed in
            let kept = AboutMe.typed(typed, field)
            if kept != typed { text.wrappedValue = kept }
        }
    }
}
