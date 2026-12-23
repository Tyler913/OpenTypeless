import Foundation

/// What may be wrong with a mode's answer (WO-205), by how the log and History name it. One is told, the first of them
/// that's found.
public enum ModeFault: String, CaseIterable, Codable, Equatable, Sendable {
    /// The model declined, or asked back, instead of writing the text.
    case refusal
    /// "[Name]", still to be filled in.
    case placeholder
    /// A number that was said is gone.
    case number
    /// A starred word that was said is gone.
    case word
    /// "Here's the email:" stands before the text.
    case opening

    /// The line the capsule, Try it and History show.
    public var note: String {
        switch self {
        case .refusal: return L("请核对：模型可能没有照做", "Check: the model may have declined")
        case .placeholder: return L("请核对：有一处还要填写", "Check: something is left to fill in")
        case .number: return L("请核对：少了一个数字", "Check: a number is missing")
        case .word: return L("请核对：少了一个星标词", "Check: a starred word is missing")
        case .opening: return L("请核对：开头多了一句话", "Check: it starts with an extra line")
        }
    }
}

/// A mode's answer, looked at before it goes in (WO-205). What certainly isn't part of the text comes off (`unwrapped`): one
/// code fence or one pair of quotation marks round the whole answer, and our own tags. What's likely wrong is told in a line
/// (`fault`), and goes in as it is: no word is ever changed, held back or asked for again. A wrong alarm is worse than a missed
/// one, so whatever an instruction may ask for keeps it silent. The same on both platforms (`testdata/mode-answer-cases.json`).
public enum ModeAnswerCheck {
    typealias Scalar = Unicode.Scalar

    /// A mode's answer as it goes in, and what may be wrong with it.
    public struct Checked: Equatable, Sendable {
        public let text: String
        public let fault: ModeFault?
    }

    /// `answer`, to a request that went by `options`, looked at as `unwrapped` and `fault` do. The preferences of the app
    /// it's spoken in may ask for things as the instruction does.
    static func checked(_ answer: String, said: String, options: PolishOptions, starred: [String]) -> Checked {
        let asked = [options.customInstruction, options.customAppPreferences].compactMap { $0 }.joined(separator: "\n")
        let examples = ModeExamples.sent(options.customExamples)
        let about = options.aboutMe
        let given: [String] = [options.customContext ?? "", about.name, about.signOff, about.work] + examples.map(\.wanted)
        let text = unwrapped(answer, said: said, instruction: asked, examples: examples)
        return Checked(text: text, fault: fault(text, said: said, instruction: asked, starred: starred, given: given))
    }

    // MARK: What comes off

    /// What an instruction says when the wrapping is wanted.
    private static let wrapping: [String] = [
        "quote", "quotation", "code", "fence", "backtick", "markdown", "json", "yaml", "html", "xml", "script", "sql", "regex",
        "anführungszeichen", "zitat", "zitier", "guillemet", "comillas", "cita", "código", "aspas", "кавычк", "цитат", "код",
        "引号", "代码", "引用", "括起来", "引述", "「」", "かぎ括弧", "鉤括弧", "コード", "따옴표", "코드", "인용",
    ]

    /// What a speaker says who wants it round their text.
    static let saidWrapping: [String] = [
        "quote", "unquote", "quotation", "code block", "backtick", "json", "anführungszeichen", "in klammern", "guillemet",
        "comillas", "aspas", "кавычк", "引号", "代码块", "括起来", "かぎ括弧", "따옴표",
    ]

    /// The marks a model puts round a whole answer.
    static let quotes: [(left: Character, right: Character)] = [
        ("\"", "\""), ("“", "”"), ("„", "“"), ("„", "”"), ("«", "»"), ("»", "«"), ("「", "」"), ("『", "』"), ("'", "'"), ("‘", "’"),
    ]

    /// `answer`, a mode's as it came, without what certainly isn't part of the text: the request's reminder, our own tags
    /// round it, and one code fence or one pair of quotation marks round the whole of it. The fence and the marks stay when
    /// the instruction asks for such a thing, when they were in what was `said`, and when an example's wanted text has them
    /// too.
    public static func unwrapped(_ answer: String, said: String, instruction: String, examples: [ModeExample] = []) -> String {
        var text = trimmed(answer.replacingOccurrences(of: "\r\n", with: "\n")
            .replacingOccurrences(of: CustomModePrompt.reminder, with: ""))
        // The transcript's tags can't come from the speaker: they're taken out of what's sent.
        for tag in ["<transcript>", "</transcript>"] { text = text.replacingOccurrences(of: tag, with: "") }
        text = trimmed(text)
        for tag in ownTags {
            let close = "</" + String(tag.dropFirst())
            guard text.hasPrefix(tag), text.hasSuffix(close), text.count >= tag.count + close.count else { continue }
            text = trimmed(String(text.dropFirst(tag.count).dropLast(close.count)))
            break
        }
        if asks(SpokenNumbers.scalars(instruction), wrapping) || asks(SpokenNumbers.scalars(said), saidWrapping) { return text }
        let wanted = examples.map { trimmed($0.wanted) }
        let original = trimmed(said)
        return text.hasPrefix("```") ? withoutFence(text, original: original, wanted: wanted)
            : withoutQuotes(text, original: original, wanted: wanted)
    }

    /// `text` without the one pair of quotation marks round the whole of it, unless `original`, what was said, has such marks,
    /// or an example's text starts with them.
    static func withoutQuotes(_ text: String, original: String, wanted: [String]) -> String {
        for (left, right) in quotes {
            guard text.count >= 3, text.first == left, text.last == right else { continue }
            let inner = text.dropFirst().dropLast()
            // Two of them ("a" and "b") aren't one round the whole.
            if inner.contains(left) || inner.contains(right) || original.contains(left) { continue }
            if wanted.contains(where: { $0.first == left }) { continue }
            let bare = trimmed(String(inner))
            if !bare.isEmpty { return bare }
        }
        return text
    }

    /// `text` without the one code fence round the whole of it, unless `original`, what was said, has one, or an example's text
    /// starts with one.
    static func withoutFence(_ text: String, original: String, wanted: [String]) -> String {
        let lines = text.components(separatedBy: "\n")
        if original.contains("```") || wanted.contains(where: { $0.hasPrefix("```") }) { return text }
        guard lines.count >= 3, let last = lines.last, trimmed(last) == "```" else { return text }
        let inside = lines.dropFirst().dropLast()
        if inside.contains(where: { trimmed($0).hasPrefix("```") }) { return text }
        return trimmed(inside.joined(separator: "\n"))
    }

    private static func trimmed(_ text: String) -> String { text.trimmingCharacters(in: .whitespacesAndNewlines) }

    /// The opening tags our prompts use, which an answer has round it at times.
    private static let ownTags: [String] = [
        "<instruction>", "<app_preferences>", "<context>", "<about_me>", "<wanted>", "<example>", "<said>",
    ]

    // MARK: What's looked for

    /// What's likely wrong with `answer`, the text a mode made (`unwrapped`) of what was `said` with `instruction`; nil when
    /// nothing is, or when it can't be told. `starred`: the words to always get right. `given`: whatever else the model was
    /// given that a text may repeat (the context, the examples' wanted texts, who is speaking).
    public static func fault(_ answer: String, said: String, instruction: String, starred: [String] = [],
                             given: [String] = []) -> ModeFault? {
        let text = trimmed(answer)
        if text.isEmpty || trimmed(said).isEmpty { return nil }
        let written = SpokenNumbers.scalars(text)
        let spoken = SpokenNumbers.scalars(said)
        let asked = SpokenNumbers.scalars(instruction)
        if declines(written, spoken, asked) { return .refusal }
        if !asks(asked, templates), hasPlaceholder(written, [spoken, asked] + given.map { SpokenNumbers.scalars($0) }) {
            return .placeholder
        }
        if looksForWhatWasSaid(answer, said, written, spoken, asked) {
            if lacksNumber(answer, said, written, spoken) { return .number }
            if lacksWord(written, spoken, starred) { return .word }
        }
        return hasOpening(text, spoken, asked) ? .opening : nil
    }

    /// Whether an instruction lets a check look for what was said: not one that sums up, translates or works out.
    static func keepsWhatWasSaid(_ instruction: String) -> Bool {
        let asked = SpokenNumbers.scalars(instruction)
        return !asks(asked, rewriting) && (!asks(asked, shortening) || keeps(asked))
    }

    private static func looksForWhatWasSaid(_ answer: String, _ said: String, _ written: [Scalar], _ spoken: [Scalar],
                                            _ asked: [Scalar]) -> Bool {
        if asks(asked, rewriting) { return false }
        let kept = keeps(asked)
        if !kept, asks(asked, shortening) { return false }
        // Taken back as a whole: nobody can tell what's left.
        if withdrawn.contains(where: { find(spoken, $0, 0, spoken.count) >= 0 }) { return false }
        // A translation, asked for in whatever words.
        if let from = ExampleLanguage.detect(said), let into = ExampleLanguage.detect(answer), from != into { return false }
        if hasCJK(spoken) != hasCJK(written) { return false }
        // Much shorter than what was said, it leaves things out on purpose.
        return letters(written) * 100 >= letters(spoken) * (kept ? 35 : 60)
    }

    private static func isWritten(_ c: Scalar) -> Bool {
        SpokenNumbers.isLetter(c) || SpokenNumbers.isDigit(c) || SpokenNumbers.isCJK(c)
    }

    private static func letters(_ text: [Scalar]) -> Int { text.reduce(0) { $0 + (isWritten($1) ? 1 : 0) } }

    private static func hasCJK(_ text: [Scalar]) -> Bool { text.reduce(0) { $0 + (SpokenNumbers.isCJK($1) ? 1 : 0) } >= 2 }

    // MARK: Numbers

    /// Whether a number that was said, for certain and as one to keep, is nowhere in the answer.
    private static func lacksNumber(_ answer: String, _ said: String, _ written: [Scalar], _ spoken: [Scalar]) -> Bool {
        let known = ExampleLanguage.detect(said) ?? ExampleLanguage.detect(answer)
        // Numbers in words are read as said only in the languages this is sure of.
        let language: String?
        // Small numbers are written out in words, which are read in these languages only.
        let least: Int64
        switch known {
        case nil: (language, least) = ("en", 13)
        case "en"?, "de"?, "fr"?: (language, least) = (known, 3)
        case "zh"?, "ja"?, "es"?, "pt"?: (language, least) = (nil, 3)
        default: (language, least) = (nil, 100)
        }
        let unit = SpokenNumbers.unit
        let numbers = SpokenNumbers.read(spoken, language)
        if numbers.isEmpty { return false }
        let skipped = skippedNumbers(numbers, spoken, isGerman: known == "de")
        var lookup: SpokenNumbers.Lookup?
        for (index, number) in numbers.enumerated() {
            if number.loose || skipped.contains(index) || number.readings.isEmpty { continue }
            let largest = number.readings.flatMap { $0 }.max() ?? 0
            // "One of them", "two of us", "a hundred percent", "a thousand thanks".
            if largest < least * unit || (number.spoken && (largest < 13 * unit || isRound(largest))) { continue }
            if number.percent, largest == 100 * unit { continue }
            let there = lookup ?? SpokenNumbers.Lookup(written)
            lookup = there
            if !there.has(number) { return true }
        }
        return false
    }

    /// 100, 1,000, 1,000,000: in words, as often a manner of speaking as a number.
    private static func isRound(_ value: Int64) -> Bool {
        var whole = value / SpokenNumbers.unit
        while whole >= 10, whole % 10 == 0 { whole /= 10 }
        return whole == 1
    }

    /// The numbers that needn't come back: taken back or put right in the same breath, the points of a list said aloud, how
    /// long the text should be.
    private static func skippedNumbers(_ numbers: [SpokenNumbers.Number], _ spoken: [Scalar], isGerman: Bool) -> Set<Int> {
        let unit = SpokenNumbers.unit
        var skipped: Set<Int> = []
        func between(_ cues: [String], _ from: Int, _ to: Int) -> Bool { cues.contains { find(spoken, $0, from, to) >= 0 } }
        let hesitations = isGerman ? fillers.filter { $0 != "um" && $0 != "er" } : fillers
        for i in numbers.indices.reversed() {
            let number = numbers[i]
            let next = i + 1 < numbers.count ? numbers[i + 1] : nil
            let gap = next.map { $0.start - number.end } ?? Int.max
            if let next, gap <= 60,
               between(corrections, number.end, next.start) || (gap <= 12 && between(hesitations, number.end, next.start)) {
                // "At 3, no, at 4": the one after it counts.
                skipped.insert(i)
            } else if gap <= 12, skipped.contains(i + 1) {
                // "From 3 to 5, no, 4 to 6": the one before goes with it.
                skipped.insert(i)
            }
            let from = max(0, number.start - 12)
            // "Not 300 but 400."
            if next != nil, between(negations, from, number.start) { skipped.insert(i) }
            let largest = number.readings.first?.max()
            let small = largest.map { $0 <= 20 * unit } ?? false
            // "Point 3", "number four", 第三点: counting them is what a list is for.
            if small, between(enumerators, from, number.start) { skipped.insert(i) }
            if isCounting(number, largest: largest, spoken) { skipped.insert(i) }
            // "4 0 1 7": digits read out one by one.
            if number.digits.count == 1 {
                if let next, next.digits.count == 1, gap == 1 { skipped.insert(i) }
                if i > 0, numbers[i - 1].digits.count == 1, number.start - numbers[i - 1].end == 1 { skipped.insert(i) }
            }
            // "10 to 5" may be 4:50.
            if small, let next, gap == 4, follows(spoken, number.end, "to"), let hour = next.readings.first?.max(), hour <= 12 * unit {
                skipped.insert(i)
                skipped.insert(i + 1)
            }
            // "24/7", "fifty-fifty".
            if let next, gap <= 1, isPair(number, 24, next, 7) || isPair(number, 50, next, 50) {
                skipped.insert(i)
                skipped.insert(i + 1)
            }
        }
        // "1 book the room 2 get the quotes 3 send it": 1, 2 and so on, each where it's next.
        var expected: Int64 = 1
        var run: [Int] = []
        for (index, number) in numbers.enumerated() where number.readings.count == 1 && number.readings[0] == [expected * unit] {
            run.append(index)
            expected += 1
        }
        if run.count >= 2 { skipped.formUnion(run) }
        return skipped
    }

    /// Whether what follows `number` makes it a manner of speaking, or a measure of the text: "give me 5 minutes", "a hundred
    /// times", "in 15 jours", "200 words". `largest`: its largest value.
    private static func isCounting(_ number: SpokenNumbers.Number, largest: Int64?, _ spoken: [Scalar]) -> Bool {
        func precedes(_ nouns: [String]) -> Bool { nouns.contains { follows(spoken, number.end, $0) } }
        if precedes(metaNouns) { return true }
        guard let largest else { return false }
        let unit = SpokenNumbers.unit
        if largest <= 10 * unit, precedes(moments) { return true }
        if largest >= 100 * unit, isRound(largest), precedes(times) { return true }
        return (largest / unit == 8 || largest / unit == 15) && precedes(days)
    }

    private static func isPair(_ one: SpokenNumbers.Number, _ first: Int64, _ two: SpokenNumbers.Number, _ second: Int64) -> Bool {
        one.readings.contains([first * SpokenNumbers.unit]) && two.readings.contains([second * SpokenNumbers.unit])
    }

    // MARK: Starred words

    /// Whether a starred word that was said is nowhere in the answer, in any case, spacing or accents.
    private static func lacksWord(_ written: [Scalar], _ spoken: [Scalar], _ starred: [String]) -> Bool {
        var all: (plain: String, spelledOut: String)?
        for word in starred {
            let term = SpokenNumbers.scalars(trimmed(word))
            let at = find(spoken, term, 0, spoken.count)
            if term.count < 2 || at < 0 { continue }
            // "Tell Dana, no, Priya": taken back.
            let end = at + term.count
            let after = min(spoken.count, end + 30)
            if corrections.contains(where: { find(spoken, $0, end, after) >= 0 }) { continue }
            if negations.contains(where: { find(spoken, $0, max(0, at - 12), at) >= 0 }) { continue }
            let texts = all ?? (plain: bare(written), spelledOut: bare(spelledOut(written)))
            all = texts
            if texts.spelledOut.contains(bare(spelledOut(term))) { continue }
            var stem = bare(term)
            // A name takes endings in Russian: its stem is enough.
            if term.contains(where: { (0x400...0x52F).contains($0.value) }), stem.count > 4 { stem = String(stem.dropLast(2)) }
            if !stem.isEmpty, !texts.plain.contains(stem) { return true }
        }
        return false
    }

    /// The letters and digits alone, without accents: "Zoë K." is "zoek".
    private static func bare(_ text: [Scalar]) -> String {
        var view = String.UnicodeScalarView()
        for c in text where isWritten(c) { view.append(plain(c)) }
        return String(view)
    }

    /// German's letters as a keyboard without them writes them: "Mueller".
    private static func spelledOut(_ text: [Scalar]) -> [Scalar] {
        text.flatMap { c -> [Scalar] in
            switch c {
            case "ä": return ["a", "e"]
            case "ö": return ["o", "e"]
            case "ü": return ["u", "e"]
            case "ß": return ["s", "s"]
            default: return [c]
            }
        }
    }

    /// A Latin letter without its accent.
    private static func plain(_ c: Scalar) -> Scalar {
        switch c.value {
        case 0xE0...0xE5, 0x101, 0x103, 0x105: return "a"
        case 0xE7, 0x107, 0x10D: return "c"
        case 0xE8...0xEB, 0x113, 0x117, 0x119, 0x11B: return "e"
        case 0xEC...0xEF, 0x12B: return "i"
        case 0xF1, 0x144, 0x148: return "n"
        case 0xF2...0xF6, 0xF8, 0x14D, 0x151: return "o"
        case 0xF9...0xFC, 0x16B, 0x16F, 0x171: return "u"
        case 0xFD, 0xFF: return "y"
        case 0x15B, 0x161: return "s"
        case 0x17A, 0x17C, 0x17E: return "z"
        case 0x142: return "l"
        default: return c
        }
    }

    // MARK: Placeholders

    /// What stands in the brackets of something to fill in, each a whole word.
    private static let blanks: Set<String> = [
        "name", "your", "recipient", "sender", "insert", "signature", "namen", "ihr", "ihre", "ihren", "dein", "deine",
        "empfänger", "absender", "unterschrift", "anrede", "nachname", "vorname", "nom", "prénom", "votre", "destinataire",
        "expéditeur", "signataire", "nombre", "destinatario", "nome", "seu", "sua", "destinatário", "имя", "ваше",
    ]

    /// What's left to fill in only when it's all there is in the brackets: "[Date]", not "[date picker] Fix…".
    private static let blanksAlone: Set<String> = [
        "date", "company", "phone number", "position", "address", "datum", "firma", "adresse", "société", "entreprise", "fecha",
        "empresa", "дата", "компания", "должность",
    ]

    private static let blanksWithoutSpaces: [String] = [
        "姓名", "名字", "你的", "您的", "日期", "公司", "职位", "称呼", "电话", "地址", "收件人", "落款", "签名", "填写", "对方",
        "名前", "氏名", "会社", "日付", "宛名", "担当者", "이름", "날짜", "회사", "성함", "수신자",
    ]

    /// What an instruction says when it wants something to fill in.
    private static let templates: [String] = [
        "placeholder", "template", "fill in", "blank", "bracket", "[", "platzhalter", "vorlage", "lücke", "klammer", "modèle",
        "à remplir", "crochet", "plantilla", "marcador", "corchete", "modelo", "colchete", "шаблон", "заполн", "占位", "模板",
        "空格", "填空", "括号", "テンプレート", "空欄", "プレースホルダー", "템플릿", "빈칸", "code", "markdown", "html", "xml",
    ]

    /// Whether something in `written` is left to fill in that none of the texts in `given` has.
    private static func hasPlaceholder(_ written: [Scalar], _ given: [[Scalar]]) -> Bool {
        func isKnown(_ from: Int, _ to: Int) -> Bool {
            let piece = Array(written[from..<to])
            return given.contains { find($0, piece, 0, $0.count, whole: false) >= 0 }
        }
        var i = 0
        while i < written.count {
            let c = written[i]
            let close: Scalar?
            switch c {
            case "[": close = "]"
            case "【": close = "】"
            case "<": close = ">"
            default: close = nil
            }
            if let close {
                var end = i + 1
                while end < written.count, end - i <= 40, written[end] != close, written[end] != "\n", written[end] != c { end += 1 }
                if end < written.count, written[end] == close, end > i + 1,
                   // "[text](link)" and "[Name] …" that was said, or given, aren't left to fill in.
                   !(end + 1 < written.count && written[end + 1] == "(") {
                    if isBlank(written, i + 1, end), !isKnown(i, end + 1) { return true }
                    i = end
                }
            } else if c == "x" || c == "○" || c == "〇", startsRun(written, i) {
                // 尊敬的XX：, ○○様: where the name should be, in Chinese and Japanese.
                var end = i
                while end < written.count, written[end] == c { end += 1 }
                let after: Scalar? = end < written.count ? written[end] : nil
                let isBeside = (i > 0 && SpokenNumbers.isCJK(written[i - 1])) || after.map(SpokenNumbers.isCJK) == true
                let ends = after.map { !SpokenNumbers.isLetter($0) && !SpokenNumbers.isDigit($0) } ?? true
                if end - i == 2 || end - i == 3, isBeside, ends, c == "x" || !isHanNumber(written, i, end), !isKnown(i, end) { return true }
                i = end - 1
            }
            i += 1
        }
        return false
    }

    /// Whether a run of one character starts at `i`, no part of a word before it.
    private static func startsRun(_ text: [Scalar], _ i: Int) -> Bool {
        guard i > 0 else { return true }
        let before = text[i - 1]
        return !SpokenNumbers.isLetter(before) && !SpokenNumbers.isDigit(before) && before != text[i]
    }

    /// 二〇〇五: 〇 between digits is a zero.
    private static func isHanNumber(_ text: [Scalar], _ from: Int, _ to: Int) -> Bool {
        let digits = Array("一二三四五六七八九零".unicodeScalars)
        return (from > 0 && digits.contains(text[from - 1])) || (to < text.count && (digits.contains(text[to]) || text[to] == "年"))
    }

    private static func isBlank(_ text: [Scalar], _ from: Int, _ to: Int) -> Bool {
        let inside = SpokenNumbers.text(text, from, to)
        if blanksAlone.contains(inside) { return true }
        if blanksWithoutSpaces.contains(where: { inside.contains($0) }) { return true }
        var i = from
        while i < to {
            if SpokenNumbers.isLetter(text[i]) {
                let start = i
                while i + 1 < to, SpokenNumbers.isLetter(text[i + 1]) { i += 1 }
                if blanks.contains(SpokenNumbers.text(text, start, i + 1)) { return true }
            }
            i += 1
        }
        return false
    }

    // MARK: Refusals

    /// What only a model says of itself or of its job.
    private static let ownWords: [String] = [
        "as an ai", "i'm an ai", "as a language model", "as an assistant", "the transcript you", "the transcript provided",
        "provide the transcript", "provide a transcript", "share the transcript", "transcript is empty", "als ki",
        "als sprachmodell", "das transkript", "en tant qu'ia", "modèle de langage", "la transcription fournie",
        "fournir la transcription", "como ia", "modelo de lenguaje", "modelo de linguagem", "как ии", "языковая модель", "作为ai",
        "作为一个ai", "作为人工智能", "语言模型", "转录内容", "提供转录", "提供转写", "aiとして", "言語モデル", "文字起こしを",
        "ai로서", "언어 모델",
    ]

    /// How a model turns a request down, at its very start.
    private static let denials: [String] = [
        "i can't assist", "i cannot assist", "i can't help with that", "i cannot help with that", "i can't help with this",
        "i cannot help with this", "i'm unable to assist", "i am unable to assist", "i'm not able to help with that",
        "i can't fulfill", "i cannot fulfill", "i can't comply", "i cannot comply", "i'm sorry, but i can't",
        "i'm sorry, but i cannot", "i am sorry, but i cannot", "sorry, but i can't", "sorry, i can't assist",
        "could you please provide", "please provide the text", "please provide more", "could you clarify",
        "es tut mir leid, aber ich kann", "tut mir leid, aber ich kann", "ich kann dir dabei nicht helfen",
        "ich kann ihnen dabei nicht helfen", "dabei kann ich nicht helfen", "bitte geben sie den text", "bitte gib den text",
        "je suis désolé, mais je ne peux pas", "désolé, mais je ne peux pas", "je ne peux pas vous aider",
        "je ne peux pas répondre à cette demande", "veuillez fournir", "lo siento, pero no puedo", "desculpe, mas não posso",
        "извините, но я не могу", "很抱歉，我无法", "抱歉，我无法", "很抱歉，我不能", "抱歉，我不能", "抱歉，但我无法",
        "对不起，我无法", "我无法协助", "我无法满足", "我无法帮助", "请提供需要", "请提供要", "请提供您", "请提供文本",
        "申し訳ありませんが、その", "申し訳ございませんが、その", "申し訳ありませんが、お手伝い", "죄송하지만 도와드릴 수 없",
        "죄송하지만, 도와드릴 수 없",
    ]

    /// What a speaker says who declines, apologises or asks for something: then the answer may well say it for them.
    private static let regrets: [String] = [
        "sorry", "apolog", "can't", "cannot", "can not", "unable", "not able", "won't", "couldn't", "declin", "say no",
        "turn down", "turn him down", "turn her down", "turn them down", "no way", "regret", "ask ", "provide", "send me",
        "clarif", "leid", "kann nicht", "kann ich nicht", "können nicht", "könnt", "geht nicht", "absag", "ablehn", "entschuldig",
        "nicht helfen", "schaff", "désolé", "peux pas", "peut pas", "pouvons pas", "pourr", "impossible", "refus", "excus",
        "envoy", "siento", "no puedo", "no podemos", "disculp", "perdón", "desculp", "não posso", "não consigo", "извин",
        "не могу", "не можем", "прост", "抱歉", "对不起", "不好意思", "不能", "没法", "无法", "帮不", "不行", "来不了", "去不了",
        "拒绝", "婉拒", "推掉", "提供", "すみません", "申し訳", "ごめん", "できない", "無理", "断", "죄송", "미안", "못", "거절",
    ]

    private static let aboutModels: [String] = [
        "ai", "ki", "ia", "ии", "人工智能", "模型", "model", "modèle", "transcri", "transkri", "转录", "转写", "chatgpt", "gpt",
        "claude", "gemini", "文字起こし", "モデル", "모델", "assistant",
    ]

    private static func declines(_ written: [Scalar], _ spoken: [Scalar], _ asked: [Scalar]) -> Bool {
        let start = Array(written.prefix(200))
        if ownWords.contains(where: { find(start, $0, 0, start.count) >= 0 }) {
            return !asks(spoken, aboutModels) && !asks(asked, aboutModels)
        }
        if asks(spoken, regrets) || asks(asked, regrets) { return false }
        return denials.contains { SpokenNumbers.startsWith(written, 0, $0.replacingOccurrences(of: "，", with: ",")) }
    }

    // MARK: Openings

    /// How a line starts that only hands the text over.
    private static let openers: [String] = [
        "here is", "here's", "here are", "sure", "certainly", "of course", "okay, here", "hier ist", "hier sind", "gerne",
        "natürlich", "klar", "voici", "voilà", "bien sûr", "aquí tienes", "aquí está", "claro", "por supuesto", "aqui está",
        "com certeza", "вот", "конечно", "以下是", "下面是", "这是", "好的", "当然", "以下は", "こちらが", "はい", "다음은",
        "여기", "네,",
    ]

    /// What such a line calls the text it hands over.
    private static let subjects: [String] = [
        "email", "e-mail", "version", "rewrite", "rewritten", "reworded", "revised", "polished", "translation", "commit message",
        "prompt", "formatted", "reply", "bullet points", "bullet notes", "meeting notes", "summary", "your message", "your text",
        "the message", "the text", "transcript", "mail", "fassung", "umformul", "überarbeit", "übersetz", "zusammenfass",
        "stichpunkte", "antwort", "text", "courriel", "message", "reformul", "traduction", "réponse", "résumé", "correo",
        "versión", "traducción", "respuesta", "resumen", "versão", "tradução", "resposta", "resumo", "письмо", "версия",
        "перевод", "ответ", "текст", "邮件", "版本", "改写", "整理后", "翻译", "回复", "提示词", "提交说明", "纪要", "总结",
        "要点", "修改后", "メール", "返信", "翻訳", "要約", "이메일", "번역", "요약", "답장",
    ]

    /// What a speaker says who hands a text over, or an instruction that wants such a line.
    static let presenting: [String] = [
        "here is", "here's", "here are", "here you go", "this is", "hier ist", "hier sind", "hier kommt", "anbei", "voici",
        "voilà", "ci-joint", "aquí", "aqui", "вот", "以下", "下面", "这是", "如下", "こちら", "다음", "여기", "start with",
        "begin with", "opening line", "einleitung", "commence par", "开头",
    ]

    private static func hasOpening(_ answer: String, _ spoken: [Scalar], _ asked: [Scalar]) -> Bool {
        guard let newline = answer.firstIndex(of: "\n") else { return false }
        let line = trimmed(String(answer[..<newline]))
        guard line.count <= 100, line.hasSuffix(":") || line.hasSuffix("：") else { return false }
        let first = SpokenNumbers.scalars(line)
        guard openers.contains(where: { find(first, $0, 0, first.count) == 0 }), asks(first, subjects) else { return false }
        // Said, or asked for, it's the text's own.
        return !asks(spoken, presenting) && !asks(asked, presenting)
    }

    // MARK: What an instruction asks for

    /// Whether one of `words` is in `text`, each from the start of a word.
    static func asks(_ text: [Scalar], _ words: [String]) -> Bool {
        words.contains { find(text, SpokenNumbers.scalars($0), 0, text.count, toItsEnd: false) >= 0 }
    }

    private static func find(_ text: [Scalar], _ what: String, _ from: Int, _ to: Int) -> Int {
        find(text, SpokenNumbers.scalars(what), from, to)
    }

    /// Where `what` first stands in the text between the two places; -1 when it doesn't. Between scripts with spaces it has to
    /// be whole words (`whole`), or at least to start as one (without `toItsEnd`).
    static func find(_ text: [Scalar], _ what: [Scalar], _ from: Int, _ to: Int, whole: Bool = true,
                     toItsEnd: Bool = true) -> Int {
        guard let first = what.first, let last = what.last else { return -1 }
        var i = from
        while i + what.count <= to {
            defer { i += 1 }
            guard text[i] == first else { continue }
            var j = 1
            while j < what.count, text[i + j] == what[j] { j += 1 }
            guard j == what.count else { continue }
            if whole {
                let end = i + what.count
                if i > 0, isSpacedLetter(first), isSpacedLetter(text[i - 1]) { continue }
                if toItsEnd, end < text.count, isSpacedLetter(last), isSpacedLetter(text[end]) { continue }
            }
            return i
        }
        return -1
    }

    /// A letter whose word ends where the letters do. Korean's go on in endings and particles.
    static func isSpacedLetter(_ c: Scalar) -> Bool {
        SpokenNumbers.isLetter(c) && !(0xAC00...0xD7A3).contains(c.value)
    }

    private static func follows(_ text: [Scalar], _ end: Int, _ noun: String) -> Bool {
        let at = end < text.count && (text[end] == " " || text[end] == "-") ? end + 1 : end
        guard at < text.count, SpokenNumbers.startsWith(text, at, noun) else { return false }
        let after = at + noun.unicodeScalars.count
        return !isSpacedLetter(text[at]) || after >= text.count || !isSpacedLetter(text[after])
    }

    /// An instruction that keeps what was said says so of these.
    private static func keeps(_ asked: [Scalar]) -> Bool { asks(asked, keeping) && asks(asked, Self.kept) }

    private static let keeping: [String] = [
        "keep", "retain", "don't change", "don't drop", "behalt", "beibehalt", "erhalt", "bewahr", "übernimm", "gard", "conserv",
        "préserv", "preserv", "guard", "mant", "сохран", "оставь", "不要改", "不要漏", "别漏", "不要省", "残", "保", "유지",
        "보존", "남기", "남겨", "지켜",
    ]

    private static let kept: [String] = [
        "number", "figure", "detail", "fact", "date", "amount", "everything", "zahl", "fakt", "datum", "betr", "alles", "chiffre",
        "nombre", "détail", "fait", "montant", "tout", "número", "cifra", "detalle", "dato", "hecho", "fecha", "detalhe", "dado",
        "fato", "data", "числ", "цифр", "детал", "факт", "дат", "всё", "数字", "细节", "事实", "日期", "金额", "全部", "所有",
        "每个", "数値", "詳細", "事実", "日付", "すべて", "全て", "細部", "숫자", "세부", "사실", "날짜", "모든",
    ]

    /// An instruction that leaves things out: what was said may go.
    private static let shortening: [String] = [
        "summar", "shorten", "shorter", "condens", "briefly", "be brief", "keep it brief", "brief version", "tl;dr", "tldr",
        "one sentence", "single sentence", "one line", "one-line", "headline", "title", "subject line", "keyword", "hashtag",
        "poem", "haiku", "limerick", "key point", "main point", "key idea", "bullet", "list", "outline", "gist", "essence",
        "simplif", "simpler", "tweet", "emoji", "without numbers", "no numbers", "short version", "make it short",
        "keep it short", "nutshell", "slogan", "zusammenfass", "fass", "kürz", "verkürz", "gekürzt", "stichpunkt", "stichwort",
        "stichwör", "aufzähl", "überschrift", "titel", "betreff", "einem satz", "ein satz", "vereinfach", "knapp", "gedicht",
        "ohne zahlen", "résum", "resum", "raccourc", "abrèg", "abrég", "synthé", "synthè", "points clés", "points essentiels",
        "puce", "titre", "l'objet", "une phrase", "concis", "bref", "brève", "poème", "sans chiffres", "acort", "abrevi",
        "sintetiz", "viñeta", "título", "asunto", "más breve", "mais breve", "una frase", "encurt", "tópico", "assunto",
        "uma frase", "резюм", "кратк", "сократ", "коротко", "итог", "короч", "сжат", "сожм", "список", "тезис", "заголов",
        "одним предложением", "упрост", "стих", "总结", "摘要", "概括", "概述", "归纳", "缩短", "精简", "简洁", "提炼", "一句话",
        "标题", "成要点", "列要点", "列出", "列表", "清单", "条目", "大纲", "关键词", "标签", "诗", "简化", "压缩", "尽量简短",
        "写得简短", "更简短", "更短", "短一", "不要数字", "要約", "まとめ", "箇条書き", "短く", "簡潔", "一文", "タイトル",
        "件名", "見出し", "リスト", "俳句", "要点に", "要点を", "요약", "줄여", "짧게", "간결", "간단", "목록", "글머리", "제목",
        "한 문장", "핵심",
    ]

    /// An instruction that writes something else than what was said: another language, a sum, an answer.
    private static let rewriting: [String] = [
        "translat", "convert", "round", "add up", "anonymi", "redact", "answer the", "answer my", "reply to the question",
        "into english", "in english", "into german", "into french", "into spanish", "into chinese", "into japanese", "übersetz",
        "umrechn", "rechne", "rund", "berechn", "beantworte die frage", "beantworte meine frage", "auf englisch", "auf deutsch",
        "ins englische", "ins deutsche", "tradui", "arrond", "calcul", "réponds à la question", "répondez à la question",
        "en anglais", "en français", "traduc", "traduz", "redonde", "anonimiz", "responde a la pregunta", "en inglés",
        "en español", "arredond", "responda à pergunta", "em inglês", "em português", "перевед", "перевод", "округл", "вычисл",
        "посчита", "анонимиз", "ответь на вопрос", "на английск", "翻译", "译成", "译为", "换算", "四舍五入", "计算", "脱敏",
        "匿名", "回答我", "回答问题", "回答这个", "写成英文", "用英文", "用英语", "翻訳", "訳し", "訳す", "換算", "四捨五入",
        "計算", "質問に答え", "英語で", "번역", "변환", "반올림", "계산", "익명", "질문에 답", "영어로",
    ]

    // MARK: What was taken back

    private static let corrections: [String] = [
        "no", "i mean", "actually", "wait", "sorry", "rather", "make that", "correction", "instead", "scratch", "nein", "nee",
        "ich meine", "quatsch", "moment", "besser gesagt", "doch", "korrektur", "sondern", "non", "pardon", "je veux dire",
        "plutôt", "enfin", "attends", "mais", "digo", "perdón", "mejor", "sino", "não", "quer dizer", "desculpa", "aliás", "нет",
        "то есть", "вернее", "точнее", "извини", "ой", "不对", "不是", "应该是", "我是说", "说错", "哦不", "啊不", "更正", "改成",
        "改到", "改为", "而是", "还是", "错了", "是说", "じゃなくて", "じゃない", "ではなく", "いや", "違う", "訂正", "아니",
        "말고", "정정",
    ]

    private static let negations: [String] = [
        "not", "isn't", "wasn't", "instead of", "nicht", "statt", "pas", "au lieu de", "en vez de", "em vez de", "не", "вместо",
        "不是", "ではなく",
    ]

    private static let fillers: [String] = [
        "uh", "um", "er", "erm", "äh", "ähm", "öh", "euh", "eh", "嗯", "呃", "えっと", "えーと", "あの", "음", "어", "э", "ну",
    ]

    private static let withdrawn: [String] = [
        "scratch that", "never mind", "nevermind", "forget that", "forget it", "forget about", "strike that", "delete that",
        "ignore that", "leave that out", "drop that", "vergiss", "streich", "lass das weg", "oublie", "oubliez", "laisse tomber",
        "olvida", "olvídalo", "borra eso", "esquece", "apaga isso", "забудь", "неважно", "не надо", "算了", "不要了", "删掉",
        "去掉", "别写", "不用写", "不说这个", "忘れて", "なしで", "消して", "잊어", "빼줘", "빼고",
    ]

    /// What a number is the number of, when it's only counting.
    private static let enumerators: [String] = [
        "point", "item", "step", "number", "bullet", "part", "punkt", "schritt", "nummer", "teil", "numéro", "étape", "partie",
        "punto", "paso", "número", "ponto", "passo", "第",
    ]

    private static let moments: [String] = [
        "minutes", "minute", "min", "mins", "seconds", "sec", "minuten", "sekunden", "secondes", "minutos", "segundos", "минут",
        "секунд", "分钟", "分", "秒",
    ]

    private static let times: [String] = [
        "times", "mal", "fois", "veces", "vezes", "раз", "次", "遍", "回", "번", "thanks", "dank", "mercis",
    ]

    private static let days: [String] = ["jours", "días", "dias", "tage", "tagen"]

    /// What a number is of when it says how long the text should be.
    private static let metaNouns: [String] = [
        "words", "word", "sentences", "paragraphs", "bullets", "bullet points", "lines", "characters", "options", "versions",
        "wörter", "worte", "wörtern", "sätze", "sätzen", "zeilen", "absätze", "zeichen", "mots", "phrases", "lignes",
        "caractères", "paragraphes", "palabras", "frases", "líneas", "palavras", "linhas", "字", "句", "行", "个字", "句话", "段",
        "条",
    ]
}
