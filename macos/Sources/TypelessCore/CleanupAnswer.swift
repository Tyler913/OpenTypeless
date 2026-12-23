import Foundation

/// A clean-up's answer, once `Prompts.sanitizePolishOutput` has tidied it, without what the model put round the text (WO-213):
/// a first line that only hands it over ("Here is the cleaned text:"), and one pair of quotation marks round the whole of it.
/// A word that was said is never lost: that's worse than an extra line, so both stay whenever they may have been said. The
/// same on both platforms (`testdata/cleanup-answer-cases.json`).
///
/// Three things have to be true of a line that comes off. It stands alone, with the text after it. Every word of it is one such
/// a line is made of, in one of the nine languages (`words`, `pieces`): a name, a number or any other word keeps it. And nothing
/// like it was said: each of its telling words, and all words of that kind together, come at least as often in the text after it
/// as in what was said, so the line isn't the place where one of them went.
public enum CleanupAnswer {
    typealias Scalar = Unicode.Scalar

    /// `answer`, the clean-up of what was `said`, as it goes in; as it came when there's nothing to take off.
    public static func tidied(_ answer: String, said: String) -> String {
        // Lines are only told apart by "\n" from here on (the Windows app's too).
        var text = trimmed(answer.replacingOccurrences(of: "\r\n", with: "\n"))
        let original = trimmed(said)
        var changed = false
        if let rest = withoutOpening(text, said: said) {
            text = rest
            changed = true
            // A fence round what the line handed over: the one `Prompts` takes off when it comes first.
            if text.hasPrefix("```") { text = ModeAnswerCheck.withoutFence(text, original: original, wanted: []) }
        }
        if !saidQuotes(said) {
            let bare = ModeAnswerCheck.withoutQuotes(text, original: original, wanted: [])
            if bare != text {
                text = bare
                changed = true
            }
        }
        return changed ? text : answer
    }

    private static func trimmed(_ text: String) -> String { text.trimmingCharacters(in: .whitespacesAndNewlines) }

    /// Whether the speaker said, or the speech model wrote, any quotation mark; an apostrophe isn't one.
    private static func saidQuotes(_ said: String) -> Bool {
        let marked = said.contains { character in
            character != "'" && character != "’"
                && ModeAnswerCheck.quotes.contains { $0.left == character || $0.right == character }
        }
        if marked { return true }
        let spoken = scalars(said)
        return ModeAnswerCheck.asks(spoken, ModeAnswerCheck.saidWrapping) || ModeAnswerCheck.asks(spoken, quoteWords)
    }

    /// More words of a speaker who wants quotation marks, or quotes someone (besides `ModeAnswerCheck.saidWrapping`).
    private static let quoteWords: [String] = [
        "quot", "inverted comma", "speech mark", "zitat", "zitier", "anführung", "gänsefüßchen", "citation", "je cite", "cito",
        "cita textual", "fin de la cita", "citação", "кавыч", "цитат", "цитир", "引用", "双引", "括弧", "カッコ", "かぎかっこ",
        "인용",
    ]

    // MARK: The line before the text

    /// What a word of such a line is there for. All but the short ones of `fill` are telling: had the line been said, they'd be
    /// there.
    private enum Kind {
        /// "Sure", 好的.
        case polite
        /// "Here", 以下是.
        case opener
        /// "Cleaned", 整理.
        case quality
        /// "Text", "version".
        case subject
        /// "Transcript": what only a dictation is called.
        case record
        /// "Is", "the", "your".
        case fill

        /// What the text is called, or what's said to be done to it.
        var isName: Bool {
            switch self {
            case .quality, .subject, .record: return true
            case .polite, .opener, .fill: return false
            }
        }
    }

    // The words of such a line in the languages with spaces; one with * takes any ending.

    private static let politeWords: [String] = [
        "sure", "certainly", "okay", "ok", "absolutely", "alright", "understood", "course", "gerne", "gern", "klar",
        "natürlich", "selbstverständlich", "sicher", "sûr", "certainement", "accord", "claro", "supuesto", "certo",
        "certeza", "конечно", "хорошо", "разумеется",
    ]

    private static let openerWords: [String] = [
        "here", "this", "below", "following", "follows", "hier", "dies", "unten", "anbei", "folgend*", "nachfolgend*",
        "voici", "voilà", "dessous", "aquí", "este", "esta", "continuación", "aqui", "segue", "abaixo", "ниже", "это",
    ]

    private static let qualityWords: [String] = [
        "clean", "cleaned", "tidy", "tidied", "corrected", "polished", "edited", "revised", "formatted", "reformatted",
        "rewritten", "refined", "punctuated", "improved", "final", "processed", "proofread", "transcribed", "dictated",
        "sauber*", "bereinigt*", "gereinigt*", "korrigiert*", "überarbeitet*", "aufbereitet*", "geglättet*", "verbessert*",
        "bearbeitet*", "formatiert*", "endgültig*", "fertig*", "corrigé*", "nettoyé*", "révisé*", "relu*", "reformulé*",
        "amélioré*", "édité*", "formaté*", "ponctué*", "transcrit*", "dicté*", "finale", "propre", "corregid*", "limpi*",
        "revisad*", "editad*", "pulid*", "mejorad*", "depurad*", "formatead*", "dictad*", "corrigid*", "limp*", "polid*",
        "melhorad*", "formatad*", "ditad*", "исправлен*", "очищен*", "отредактирован*", "обработан*", "отформатирован*",
        "приведён*", "приведен*", "вычитан*", "итогов*", "готов*",
    ]

    private static let subjectWords: [String] = [
        "text", "version", "result", "output", "message", "fassung", "ergebnis", "texte", "résultat", "texto", "versión",
        "resultado", "versão", "текст", "текста", "версия", "вариант", "результат",
    ]

    private static let recordWords: [String] = [
        "transcript", "transcription", "dictation", "transkript", "transkripts", "transkription", "diktat", "diktats",
        "abschrift", "dictée", "transcripción", "dictado", "transcrição", "ditado", "расшифровка", "расшифровки",
        "транскрипция", "транскрипции", "транскрипт", "диктовка", "стенограмма",
    ]

    private static let fillWords: [String] = [
        "is", "are", "the", "a", "an", "up", "of", "your", "you", "for", "with", "and", "s", "i", "ve", "have", "as",
        "requested", "from", "in", "it", "be", "out", "without", "remove", "removed", "removing", "filler", "fillers",
        "words", "punctuation", "added", "spoken", "speech", "voice", "audio", "grammar", "fully", "lightly", "properly",
        "ist", "der", "die", "das", "den", "dein", "deine", "deines", "ihr", "ihre", "ihres", "ihren", "des", "vom", "von",
        "für", "dich", "sie", "mit", "und", "ohne", "wie", "gewünscht", "folgt", "füllwörter", "zeichensetzung", "bien",
        "le", "la", "les", "l", "de", "du", "d", "votre", "vos", "vous", "ton", "ta", "pour", "avec", "sans", "et", "en",
        "au", "ci", "mis", "mise", "forme", "mots", "ponctuation", "hésitations", "está", "tienes", "tiene", "el", "los",
        "las", "del", "tu", "su", "para", "usted", "con", "sin", "y", "es", "se", "te", "dejo", "por", "muletillas",
        "puntuación", "o", "os", "do", "da", "e", "é", "em", "seu", "sua", "você", "com", "sem", "vícios", "linguagem",
        "pontuação", "вот", "ваш", "ваша", "ваше", "вашего", "твой", "в", "и", "без", "с", "от", "для", "вас", "слов",
        "паразитов", "порядок", "по", "запросу", "вид",
    ]

    private static let words: [(kind: Kind, list: [String])] = [
        (.polite, politeWords), (.opener, openerWords), (.quality, qualityWords), (.subject, subjectWords),
        (.record, recordWords), (.fill, fillWords),
    ]

    // The pieces of such a line in Chinese (in simplified characters, see `traditional`), Japanese and Korean.

    private static let politePieces: [String] = [
        "好的", "当然", "没问题", "明白", "收到", "はい", "承知しました", "承知いたしました", "かしこまりました",
        "もちろんです", "네", "알겠습니다", "물론입니다", "물론이죠",
    ]

    private static let openerPieces: [String] = [
        "以下是", "以下为", "以下", "下面是", "下面为", "下面", "这是", "这里是", "如下", "以下は", "以下が", "以下の",
        "以下に", "こちらが", "こちらは", "こちら", "次の", "下記", "これが", "これは", "다음은", "아래는",
        "다음과 같습니다", "이것은", "여기", "다음", "아래",
    ]

    private static let qualityPieces: [String] = [
        "整理", "清理", "修正", "校正", "更正", "纠正", "润色", "优化", "修改", "处理", "精简", "编辑", "改写", "排版",
        "校对", "规范", "最终", "整形", "清書", "編集", "推敲", "整えた", "添削", "校閲", "정리", "수정", "교정", "다듬은",
        "다듬어진", "편집", "보정", "정돈", "깔끔하게", "최종",
    ]

    private static let subjectPieces: [String] = [
        "文本", "文字", "内容", "版本", "结果", "文稿", "稿子", "テキスト", "文章", "本文", "原稿", "バージョン", "文面",
        "텍스트", "문장", "내용", "버전", "결과", "본문", "글",
    ]

    private static let recordPieces: [String] = [
        "转录稿", "转录", "转写稿", "转写", "听写", "口述", "语音", "录音", "逐字稿", "文字起こし", "書き起こし",
        "書き起こした", "音声入力", "전사본", "전사문", "전사", "받아쓰기", "녹취록", "녹취",
    ]

    private static let fillPieces: [String] = [
        "之后", "后", "过", "的", "您", "你", "为", "已", "经", "版", "是", "好", "は", "が", "の", "に", "を", "も", "で",
        "した", "し", "しました", "いたしました", "された", "済み", "です", "ます", "になります", "となります",
        "でございます", "ございます", "とおり", "通り", "示します", "きれいに", "読みやすく", "된", "한", "하신", "입니다",
        "있습니다", "은", "는", "이", "가", "을", "를", "의", "에", "로", "으로", "본", "요청하신", "말씀하신", "드립니다",
        "후",
    ]

    private static let pieces: [(kind: Kind, list: [String])] = [
        (.polite, politePieces), (.opener, openerPieces), (.quality, qualityPieces), (.subject, subjectPieces),
        (.record, recordPieces), (.fill, fillPieces),
    ]

    /// The characters of `pieces` as they're written in traditional Chinese, each with its simplified one.
    private static let simplified: [Scalar: Scalar] = {
        let traditional = "後這裡裏經過轉錄寫內為爲聽語結處潤優簡當沒問題糾編輯對規範號雙終"
        let simple = "后这里里经过转录写内为为听语结处润优简当没问题纠编辑对规范号双终"
        return Dictionary(uniqueKeysWithValues: zip(traditional.unicodeScalars, simple.unicodeScalars))
    }()

    /// A text as it's compared: `SpokenNumbers.scalars`, in simplified characters.
    private static func scalars(_ text: String) -> [Scalar] {
        SpokenNumbers.scalars(text).map { simplified[$0] ?? $0 }
    }

    private static let exact: [String: Kind] = {
        var result: [String: Kind] = [:]
        for (kind, list) in words {
            for word in list where !word.hasSuffix("*") { result[word] = kind }
        }
        return result
    }()

    private static let stems: [(stem: String, kind: Kind)] = {
        var result: [(stem: String, kind: Kind)] = []
        for (kind, list) in words {
            for word in list where word.hasSuffix("*") { result.append((stem: String(word.dropLast()), kind: kind)) }
        }
        return result
    }()

    /// `pieces` as compared, the longest first.
    private static let ordered: [(text: [Scalar], kind: Kind)] = {
        var result: [(text: [Scalar], kind: Kind)] = []
        for (kind, list) in pieces {
            for piece in list { result.append((text: scalars(piece), kind: kind)) }
        }
        return result.sorted { $0.text.count > $1.text.count }
    }()

    /// What `words` calls the text or says was done to it, as `stem` has it.
    private static let named: Set<String> = {
        var result: Set<String> = []
        for (kind, list) in words where kind.isName {
            for word in list { result.insert(stem(word.hasSuffix("*") ? String(word.dropLast()) : word)) }
        }
        return result
    }()

    private static let namedPieces: [[Scalar]] = ordered.filter { $0.kind.isName }.map { $0.text }

    /// What a line was read as.
    private struct Line {
        var kinds: Set<Kind> = []
        var tellingWords: Set<String> = []
        var tellingPieces: [[Scalar]] = []
        var colon = false

        /// Whether it hands a text over, and doesn't only sound like it: "Here is the text", without a colon, may go on in the
        /// next line.
        var handsOver: Bool {
            let opens = kinds.contains(.opener)
            let record = kinds.contains(.record)
            let quality = kinds.contains(.quality)
            guard record || kinds.contains(.subject) else { return false }
            return colon ? opens || quality || record : opens && (quality || record)
        }

        /// "Sure!"
        var isOnlyPolite: Bool { kinds.contains(.polite) && !kinds.contains { $0 != .polite && $0 != .fill } }
    }

    /// `text` without the line that hands it over, or nil when there's none, or it may have been said.
    private static func withoutOpening(_ text: String, said: String) -> String? {
        let lines = text.components(separatedBy: "\n")
        var next = 1
        guard var line = parsed(lines[0]) else { return nil }
        if line.isOnlyPolite {
            // "Sure!" on a line of its own, and then the line.
            while next < lines.count, trimmed(lines[next]).isEmpty { next += 1 }
            guard next < lines.count, var second = parsed(lines[next]) else { return nil }
            second.tellingWords.formUnion(line.tellingWords)
            second.tellingPieces += line.tellingPieces
            line = second
            next += 1
        }
        guard line.handsOver else { return nil }
        let rest = trimmed(lines[next...].joined(separator: "\n"))
        guard rest.contains(where: { $0.isLetter || $0.isNumber }),
              !mayHaveBeenSaid(line, said: scalars(said), rest: scalars(rest)) else { return nil }
        return said.contains(rule) ? rest : withoutRules(rest)
    }

    private static let rule = "---"

    /// A line of dashes sets the text off from such a line, and at times from its end.
    private static func withoutRules(_ text: String) -> String {
        var lines = text.components(separatedBy: "\n")
        guard lines.count >= 2, trimmed(lines[0]) == rule else { return text }
        lines.removeFirst()
        if lines.count > 1, let last = lines.last, trimmed(last) == rule { lines.removeLast() }
        return trimmed(lines.joined(separator: "\n"))
    }

    /// What may stand between the words of such a line, as compared: Markdown's marks for bold and headings too.
    private static let between: Set<Scalar> = [
        " ", "\u{A0}", "\u{202F}", "*", "_", "#", ",", ".", "!", "-", "'", "(", ")", "\u{A1}", "\u{2011}", "\u{2013}", "\u{2014}",
        "\u{3001}", "\u{3002}",
    ]
    private static let afterLine: Set<Scalar> = [" ", "\u{A0}", "\u{202F}", "*", "_"]

    /// What `text`, one line, is as one that hands a text over; nil when any of it is something else.
    private static func parsed(_ text: String) -> Line? {
        let all = scalars(text)
        var end = all.count
        while end > 0, afterLine.contains(all[end - 1]) { end -= 1 }
        guard end > 0, end <= 100 else { return nil }
        var line = Line()
        if all[end - 1] == ":" {
            line.colon = true
            end -= 1
        }
        var i = 0
        while i < end {
            let c = all[i]
            if ModeAnswerCheck.isSpacedLetter(c) {
                let start = i
                while i < end, ModeAnswerCheck.isSpacedLetter(all[i]) { i += 1 }
                let word = SpokenNumbers.text(all, start, i)
                guard let kind = Self.kind(of: word) else { return nil }
                line.kinds.insert(kind)
                if kind != .fill || word.count >= 5 { line.tellingWords.insert(stem(word)) }
            } else if SpokenNumbers.isLetter(c) || SpokenNumbers.isCJK(c) {
                let at = i
                guard let found = ordered.first(where: { piece in
                    at + piece.text.count <= end && all[at..<(at + piece.text.count)].elementsEqual(piece.text)
                }) else { return nil }
                line.kinds.insert(found.kind)
                if found.kind != .fill { line.tellingPieces.append(found.text) }
                i += found.text.count
            } else if between.contains(c) {
                i += 1
            } else {
                return nil
            }
        }
        return line
    }

    private static func kind(of word: String) -> Kind? {
        exact[word] ?? stems.first(where: { word.hasPrefix($0.stem) })?.kind
    }

    // MARK: Whether it was said

    /// A word's first five letters, by which its forms count as one ("cleaned" and "clean up", "heres").
    private static func stem(_ word: String) -> String { String(word.prefix(5)) }

    /// Whether `line` may be where something went that was `said`: a telling word of it, what a text is called or what's done to
    /// one in any words, or a phrase that hands something over, said more often than it stands in the `rest` of the answer.
    private static func mayHaveBeenSaid(_ line: Line, said: [Scalar], rest: [Scalar]) -> Bool {
        let spoken = spacedWords(of: said)
        let written = spacedWords(of: rest)
        func more(_ isOne: (String) -> Bool) -> Bool { spoken.filter(isOne).count > written.filter(isOne).count }
        for start in line.tellingWords where more({ $0.hasPrefix(start) }) { return true }
        for piece in line.tellingPieces where count(piece, in: said) > count(piece, in: rest) { return true }
        if more({ word in named.contains { word.hasPrefix($0) } }) { return true }
        if total(namedPieces, in: said) > total(namedPieces, in: rest) { return true }
        // "вот" fills a Russian sentence more often than it hands something over.
        let phrases = ModeAnswerCheck.presenting.filter { $0 != "вот" }.map { scalars($0) }
        return total(phrases, in: said) > total(phrases, in: rest)
    }

    /// The words of the languages with spaces between them.
    private static func spacedWords(of text: [Scalar]) -> [String] {
        text.split { !ModeAnswerCheck.isSpacedLetter($0) }.map { SpokenNumbers.text(Array($0), 0, $0.count) }
    }

    private static func total(_ phrases: [[Scalar]], in text: [Scalar]) -> Int {
        phrases.reduce(0) { $0 + count($1, in: text) }
    }

    /// How often `what` stands in the text, from the start of a word.
    private static func count(_ what: [Scalar], in text: [Scalar]) -> Int {
        var count = 0
        var from = 0
        while true {
            let at = ModeAnswerCheck.find(text, what, from, text.count, toItsEnd: false)
            if at < 0 { return count }
            count += 1
            from = at + what.count
        }
    }
}
