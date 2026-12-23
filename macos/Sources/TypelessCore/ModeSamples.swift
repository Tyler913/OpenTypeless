import Foundation

/// What a mode's page shows at its top (WO-201): what's said, and what comes out of it. Never logged.
public struct ModeSample: Equatable, Sendable {
    /// The text selected before anything is said (Edit selection); nil where there's none.
    public let selected: String?
    public let said: String
    public let got: String

    public init(selected: String? = nil, said: String, got: String) {
        self.selected = selected
        self.said = said
        self.got = got
    }
}

/// The samples at the top of the modes' pages (WO-201): made up and fixed for the built-in modes, except Dictate's, which is
/// the clean-up strength's; for a mode of the speaker's own, its own example or trial. The same as Windows' `ModeSamples`;
/// both test suites read `testdata/mode-sample-cases.json`.
public enum ModeSamples {
    /// At most this many lines of a result, the last one ending with "…" when there's more.
    public static let resultLines = 3

    /// Ask: a question and its answer.
    public static var ask: ModeSample {
        ModeSample(said: L("鸡蛋煮几分钟是溏心的？", "How long do I boil an egg so it stays soft?"),
                   got: L("水开后煮六分钟左右。", "About six minutes, from when the water boils."))
    }

    /// Edit selection: the text selected, how to change it, and the text after.
    public static var edit: ModeSample {
        ModeSample(selected: L("今天把报告发我。", "Send me the report today."),
                   said: L("语气友好一点", "Make it friendlier"),
                   got: L("可以今天把报告发给我吗？谢谢！", "Could you send me the report today? Thank you!"))
    }

    /// Translate: a sentence in the UI's language `ui`, and the same in the language `target` names (a listed language's code,
    /// or a name typed in); English for one we have no sentence in. Where the two are the same language, what's said is in
    /// English, or in Spanish when that's the language.
    public static func translation(into target: String, ui: AppLanguage = .resolved) -> ModeSample {
        let into = TranslationTarget(target)?.language.map(language(of:)) ?? .en
        let from: AppLanguage = ui == .system ? .en : ui
        return ModeSample(said: sentence(in: from != into ? from : into == .en ? .es : .en), got: sentence(in: into))
    }

    /// The sample of the starter whose instruction `instruction` still is, in the app's language; nil for any other.
    public static func starter(for instruction: String) -> ModeSample? {
        let own = CustomModes.trimmedInstruction(instruction)
        guard let starter = CustomModes.starters.first(where: { $0.instruction == own }), !starter.said.isEmpty else { return nil }
        return ModeSample(said: starter.said, got: starter.wanted)
    }

    /// A mode of the speaker's own: its first complete example; without one its last trial while the page is open; without
    /// either `starter`, the sample of the starter it was made from. nil: nothing to show.
    public static func own(examples: [ModeExample]?, trial: ModeExample?, starter: ModeSample?) -> ModeSample? {
        for pair in ModeExamples.sent(examples ?? []) + ModeExamples.sent([trial].compactMap { $0 }) {
            let sample = shown(pair)
            if !sample.said.isEmpty, !sample.got.isEmpty { return sample }
        }
        return starter.map { shown(ModeExample(said: $0.said, wanted: $0.got)) }
    }

    /// `pair` as the page has room for it: what's said on one line, the result's first `resultLines` lines that have something
    /// on them.
    static func shown(_ pair: ModeExample) -> ModeSample {
        let lines = pair.wanted.split(whereSeparator: \.isNewline)
            .map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        let got = lines.prefix(resultLines).joined(separator: "\n") + (lines.count > resultLines ? " …" : "")
        return ModeSample(said: pair.said.split(whereSeparator: \.isWhitespace).joined(separator: " "), got: got)
    }

    private static func sentence(in language: AppLanguage) -> String {
        inLanguage(language) { L("会议改到周四下午三点了。", "The meeting is now on Thursday at three.") }
    }

    private static func language(of language: TranslationLanguage) -> AppLanguage {
        switch language {
        case .english: return .en
        case .chinese: return .zh
        case .japanese: return .ja
        case .korean: return .ko
        case .spanish: return .es
        case .french: return .fr
        case .german: return .de
        case .portuguese: return .pt
        case .russian: return .ru
        }
    }
}
