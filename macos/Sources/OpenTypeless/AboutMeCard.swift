// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - About me (WO-186)

/// The words of Style's About me, which the mode editor's link and the sync folder's kept versions say too. Windows:
/// `AboutMeText`.
enum AboutMeText {
    static var heading: String { L("个人信息", "Personal info") }

    /// Where it's used, under the card and as the link's tooltip once there's a name.
    static var caption: String { L("自定义模式和「提问」会用到，整理不会。", "Used by custom modes and Ask, not by clean-up.") }

    /// The mode editor's link to the card: "About me ›", or "Add your name ›" while there's neither a name nor a sign-off
    /// (WO-203), which its tooltip gives the reason for.
    static func link(_ about: AboutMe) -> (title: String, help: String) {
        if about.signs { return (title: heading + " ›", help: caption) }
        return (title: L("填写名字", "Add a name") + " ›",
                help: L("落款需要名字。自定义模式和「提问」会用到，整理不会。",
                        "A sign-off needs a name. Used by custom modes and Ask, not by clean-up."))
    }

    static func title(_ field: AboutMe.Field) -> String {
        switch field {
        case .name: return L("名字", "Your name")
        case .signOff: return L("落款", "Sign-off")
        case .work: return L("工作", "What you do")
        }
    }

    /// An example of the field, as its tooltip (4.6.1: was the empty field's prompt; Words keeps one "e.g." a screen).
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

/// A part's heading in the card, with a control at its end.
private struct YouHeading<Control: View>: View {
    let title: String
    var help: String? = nil
    /// The index's section, and its row when the heading is one.
    let section: String
    var row: String? = nil
    /// 4.4: no title (the section over the card says it); a short space stays for landings.
    var hidden = false
    @ViewBuilder var control: Control
    @Environment(\.settingsLanding) private var landing

    private static var height: CGFloat { 40 }

    private var landsHere: Bool {
        guard let anchor = landing?.anchor, anchor.section == section else { return false }
        return anchor.row == nil || anchor.row == row
    }

    var body: some View {
        let scrollID = landing?.anchor.row == nil ? SettingsLanding.sectionScrollID : SettingsLanding.rowScrollID
        if hidden {
            Color.clear
                .frame(maxWidth: .infinity)
                // Round 10: as far under the label as the vocabulary's field stands under its own (`VocabularyList`).
                .frame(height: Space.s)
                .accessibilityHidden(true)
                .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: scrollID))
        } else {
            shown(scrollID: scrollID)
        }
    }

    private func shown(scrollID: String) -> some View {
        HStack(spacing: Space.s) {
            Text(title)
                .textStyle(.rowTitle)
                .fontWeight(.semibold)
                .foregroundStyle(Sheet.primary)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityAddTraits(.isHeader)
                // 4.5: the explanation as the heading's tooltip, no "?".
                .help(help ?? "")
            Spacer(minLength: 0)
            control
        }
        .frame(minHeight: Self.height)
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: scrollID))
    }
}

/// The speaker's name, what they do and how they sign off (one line or two), each optional and kept as it's typed
/// (`AboutMe.typed`: no control characters, cut at the field's limit), a counter from three quarters of it.
private struct AboutMePart: View {
    @ObservedObject var settings: AppSettings

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            // 4.4: no "Personal info" over the fields: the section over the card says Personal.
            YouHeading(title: AboutMeText.heading, section: AboutMeText.heading, hidden: true) { EmptyView() }
            Grid(alignment: .topLeading, horizontalSpacing: Space.m, verticalSpacing: Space.s) {
                AboutMeField(field: .name, label: L("名字", "Your name"), text: $settings.aboutMeName)
                AboutMeField(field: .work, label: L("工作", "Your work"), text: $settings.aboutMeWork)
                AboutMeField(field: .signOff, label: L("落款", "Sign-off"), text: $settings.aboutMeSignOff)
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
    let label: String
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

    private var landsHere: Bool {
        landing?.anchor.section == AboutMeText.heading && landing?.anchor.row == title
    }

    var body: some View {
        let counter = CustomModeText.counter(text.count, limit: field.limit, from: field.limit * 3 / 4)
        GridRow {
            Text(label)
                .textStyle(.rowTitle)
                .foregroundStyle(Sheet.primary)
                .lineLimit(1)
                .fixedSize()
                .fitProbe(label, .rowTitle)
                .frame(height: Sheet.controlHeight)
                .accessibilityHidden(true)
            VStack(alignment: .trailing, spacing: Space.xs) {
                box.accessibilityLabel(title)
                if let counter {
                    Text(counter).textStyle(.detail, numeric: true).foregroundStyle(Sheet.secondary).fixedSize()
                }
            }
            .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))
            // On the cell: what a row of a grid is given goes to each of its cells.
            .onChange(of: text) { _, typed in
                let kept = AboutMe.typed(typed, self.field)
                if kept != typed { self.text = kept }
            }
        }
    }

    @ViewBuilder private var box: some View {
        if field == .signOff {
            NoteEditor(text: $text, placeholder: "", height: 0, fadesEdges: true, fitLines: Metrics.signOffLines)
                .help(AboutMeText.example(field))
        } else {
            TextField("", text: $text)
                .sheetField(lead: Metrics.lead)
                .help(AboutMeText.example(field))
        }
    }
}

/// The learned writing style (WO-25): its switch, and while it's on the note, which can be edited, with Learn now and Clear.
private struct StylePart: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject private var learner = StyleLearner.shared

    var body: some View {
        let title = L("学习写作风格", "Learn writing style")
        VStack(alignment: .leading, spacing: 0) {
            YouHeading(title: title,
                       help: L("根据历史记录里最近的听写和你粘贴后自己改过的文字，总结你的标点、大小写、中英混排、数字格式和语气习惯，写成几行说明，整理时照着做。每听写 50 次自动更新一次，也可以随时点「立即学习」。只学写法，不学内容。这些文字只发给你自己设置的文字整理服务商，费用计入花费。你手动改过的说明不会被自动更新覆盖。关闭后不再学习也不再使用，为此保存的修改记录会删除；说明会保留，点「清除」才会清空。",
                               "Your recent dictations in History, and the changes you make after a paste, are summed up in a few lines about your punctuation, capitalisation, mixing of languages, number formats and tone, and clean-up follows them. It's updated every 50 dictations, or whenever you press Learn Now. Only how you write is learned, never what you write about. The texts go only to your own clean-up provider, and the request counts toward your spend. A note you've edited isn't replaced automatically. Turned off, nothing is learned or used and the changes kept for it are deleted; the note stays until you press Clear."),
                       section: L("写作风格", "Writing style"), row: title) {
                RowSwitch(title: title, isOn: $settings.learnStyle)
            }
            if settings.learnStyle {
                NoteEditor(text: $settings.styleNote,
                           placeholder: L("学到的写作习惯显示在这里，可以修改。",
                                          "Learned writing habits show here, and can be edited."),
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
                Color.clear.frame(height: Space.s).accessibilityHidden(true)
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
                           placeholder: L("整理规则，每行一条", "Clean-up rules, one per line"),
                           height: 0, fadesEdges: true, fitLines: 2...6)
                    .accessibilityLabel(title)
                InstructionExamples(text: $settings.extraInstructions)
            }
            .padding(.bottom, Space.m)
        }
    }
}
