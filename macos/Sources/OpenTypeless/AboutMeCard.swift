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
    static var anchor: SettingsAnchor { SettingsAnchor(page: .you, section: heading) }
}

/// You (4.0): what the clean-up and the modes know of the writer, three parts of one card with a hairline between them:
/// About me (WO-186), the learned writing style and the clean-up preferences. On the right of Words where both have room,
/// the tab You where they haven't. Each part is what a search or a link lands on, by the names the settings index has
/// always had for them. Windows: `YouCard`.
struct YouCard: View {
    @ObservedObject var settings: AppSettings

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            AboutMePart(settings: settings)
            CardDivider()
            StylePart(settings: settings)
            CardDivider()
            PreferencesPart(settings: settings)
        }
    }
}

/// A part's heading in the card, with a control at its end: a settings row's line, in the same weight. The card's label is the
/// one strong line over all three.
private struct YouHeading<Control: View>: View {
    let title: String
    var help: String? = nil
    /// The index's section, and its row when the heading is one.
    let section: String
    var row: String? = nil
    @ViewBuilder var control: Control
    @Environment(\.settingsLanding) private var landing

    private var landsHere: Bool {
        guard let anchor = landing?.anchor, anchor.section == section else { return false }
        return anchor.row == nil || anchor.row == row
    }

    var body: some View {
        let scrollID = landing?.anchor.row == nil ? SettingsLanding.sectionScrollID : SettingsLanding.rowScrollID
        HStack(spacing: Space.s) {
            Text(title)
                .textStyle(.rowTitle)
                .foregroundStyle(Sheet.primary)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityAddTraits(.isHeader)
            if let help { HelpTip(text: help, topic: title) }
            Spacer(minLength: 0)
            control
        }
        .frame(minHeight: RowMetrics.sheetMinHeight)
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: scrollID))
    }
}

/// The speaker's name, what they do and how they sign off (one line or two), each optional and kept as it's typed
/// (`AboutMe.typed`: no control characters, cut at the field's limit), a counter from three quarters of it.
private struct AboutMePart: View {
    @ObservedObject var settings: AppSettings

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            YouHeading(title: AboutMeText.heading, section: AboutMeText.heading) { EmptyView() }
            VStack(alignment: .leading, spacing: Space.s) {
                AboutMeField(field: .name, text: $settings.aboutMeName)
                AboutMeField(field: .work, text: $settings.aboutMeWork)
                AboutMeField(field: .signOff, text: $settings.aboutMeSignOff)
            }
            Text(AboutMeText.caption)
                .textStyle(.detail)
                .foregroundStyle(Sheet.secondary)
                .fixedSize(horizontal: false, vertical: true)
                .padding(.top, Space.s)
                .padding(.bottom, Space.m)
        }
    }
}

/// A line of About me: its label, short beside the field, and the field; the counter under it near its limit.
private struct AboutMeField: View {
    let field: AboutMe.Field
    @Binding var text: String
    @Environment(\.settingsLanding) private var landing

    private enum Metrics {
        /// The sign-off's text view sets its first character 5 pt in (its line fragment padding, as `NoteEditor` says); the
        /// two fields of one line start their text on that line too (WO-204).
        static let lead: CGFloat = 5
        /// The sign-off's box, in lines, before it scrolls.
        static let signOffLines: ClosedRange<Int> = 2...4
    }

    private var title: String { AboutMeText.title(field) }

    /// The fields' short names, in the column they share.
    private static func label(_ field: AboutMe.Field) -> String {
        switch field {
        case .name: return L("名字", "Your name")
        case .work: return L("工作", "Your work")
        case .signOff: return L("落款", "Sign-off")
        }
    }

    /// The name, level with the first line in the field, in a column as wide as the widest of the three. (A `Grid` gave them
    /// one too, but set each field 6 lower than its row, off its name and close on what's under it.)
    private var name: some View {
        let label = Self.label(field)
        return ZStack(alignment: .leading) {
            ForEach([AboutMe.Field.name, .work, .signOff], id: \.self) { other in
                Text(Self.label(other)).textStyle(.detail).lineLimit(1).fixedSize().hidden()
            }
            Text(label)
                // Quieter than the part's own title over them.
                .textStyle(.detail)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .fixedSize()
                .fitProbe(label, .detail)
        }
        .frame(height: Sheet.controlHeight)
        // The sign-off's text view starts its first line a little lower.
        .padding(.top, field == .signOff ? 2 : 0)
        .accessibilityHidden(true)
    }

    private var landsHere: Bool {
        landing?.anchor.section == AboutMeText.heading && landing?.anchor.row == title
    }

    var body: some View {
        let counter = CustomModeText.counter(text.count, limit: field.limit, from: field.limit * 3 / 4)
        HStack(alignment: .top, spacing: Space.m) {
            name
            VStack(alignment: .trailing, spacing: Space.xs) {
                box.accessibilityLabel(title)
                if let counter {
                    Text(counter).textStyle(.detail, numeric: true).foregroundStyle(Sheet.secondary).fixedSize()
                }
            }
            .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))
            .onChange(of: text) { _, typed in
                let kept = AboutMe.typed(typed, self.field)
                if kept != typed { self.text = kept }
            }
        }
    }

    @ViewBuilder private var box: some View {
        if field == .signOff {
            NoteEditor(text: $text, placeholder: AboutMeText.example(field), height: 0, fadesEdges: true,
                       fitLines: Metrics.signOffLines)
        } else {
            TextField("", text: $text)
                .fieldPrompt(AboutMeText.example(field), isEmpty: text.isEmpty)
                .sheetField(lead: Metrics.lead)
        }
    }
}

/// The learned writing style (WO-25): its switch, and while it's on the note, which can be edited, with Learn now and Clear.
private struct StylePart: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject private var learner = StyleLearner.shared

    var body: some View {
        let title = L("学习我的写作风格", "Learn my writing style")
        VStack(alignment: .leading, spacing: 0) {
            YouHeading(title: title,
                       help: L("根据历史记录里最近的听写和你粘贴后自己改过的文字，总结你的标点、大小写、中英混排、数字格式和语气习惯，写成几行说明，整理时照着做。每听写 50 次自动更新一次，也可以随时点「立即学习」。只学写法，不学内容。这些文字只发给你自己设置的文字整理服务商，费用计入花费。你手动改过的说明不会被自动更新覆盖。关闭后不再学习也不再使用，为此保存的修改记录会删除；说明会保留，点「清除」才会清空。",
                               "Your recent dictations in History, and the changes you make after a paste, are summed up in a few lines about your punctuation, capitalisation, mixing of languages, number formats and tone, and clean-up follows them. It's updated every 50 dictations, or whenever you press Learn Now. Only how you write is learned, never what you write about. The texts go only to your own clean-up provider, and the request counts toward your spend. A note you've edited isn't replaced automatically. Turned off, nothing is learned or used and the changes kept for it are deleted; the note stays until you press Clear."),
                       section: L("写作风格", "Writing style"), row: title) {
                RowSwitch(title: title, isOn: $settings.learnStyle)
            }
            if settings.learnStyle {
                NoteEditor(text: $settings.styleNote,
                           placeholder: L("学到的写作习惯会显示在这里，你也可以自己修改。",
                                          "What's learned about how you write shows here. You can edit it too."),
                           height: 0, fadesEdges: true, fitLines: 2...6)
                HStack(spacing: Space.l) {
                    if learner.isLearning { ProgressView().controlSize(.small) }
                    Spacer(minLength: 0)
                    Button(L("立即学习", "Learn now")) { self.learner.learnNow() }
                        .disabled(learner.isLearning)
                    Button(L("清除", "Clear")) { self.learner.clear() }
                        .disabled(learner.isLearning || settings.styleNote.isEmpty)
                }
                .buttonStyle(SheetLinkButtonStyle())
                .frame(minHeight: Sheet.controlHeight)
                .padding(.top, Space.xs)
                if let problem = learner.problem {
                    Text(problem)
                        .textStyle(.detail)
                        .foregroundStyle(Sheet.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
                Color.clear.frame(height: Space.m).accessibilityHidden(true)
            }
        }
        .onChange(of: settings.learnStyle) { _, on in
            if !on { self.learner.switchedOff() }
        }
    }
}

/// The user's own rules for the clean-up: a field, short while it's empty and not being typed in, with examples under it as
/// chips that add their line.
private struct PreferencesPart: View {
    @ObservedObject var settings: AppSettings

    var body: some View {
        let title = L("整理偏好（可选）", "Clean-up preferences (optional)")
        VStack(alignment: .leading, spacing: 0) {
            YouHeading(title: title, section: title) { EmptyView() }
            VStack(alignment: .leading, spacing: Space.m) {
                NoteEditor(text: $settings.extraInstructions,
                           placeholder: L("你自己的整理规则，每行一条", "Your own rules for clean-up, one per line"),
                           height: 0, fadesEdges: true, fitLines: 2...6)
                    .accessibilityLabel(title)
                InstructionExamples(text: $settings.extraInstructions)
            }
            .padding(.bottom, Space.m)
        }
    }
}
