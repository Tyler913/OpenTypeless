import Foundation

/// Is this answer believable for this audio? Speech models answer wrongly in a few known ways: nothing at all for audible
/// speech, the vocabulary they were given as a hint instead of what was said, and on noise the credits of the videos they
/// learned from. Each rule needs the audio's word as well as the text's, since losing words that were said is far worse
/// than letting a wrong one through. The same on Windows; both run `testdata/answer-check-cases.json`.
enum AnswerCheck {
    /// How much of a chunk (as it was recorded, its silence included) is speech, counted in 30 ms frames.
    struct Evidence: Equatable {
        /// Surely speech: frames over the speech threshold and over twice the room's noise. Enough of it and a blank answer is
        /// wrong.
        var speechSeconds: Double
        /// Anything that could be speech, however soft. Too little of it and words can't have been said.
        var possibleSeconds: Double
    }

    /// A reason to ask for a chunk's text once more.
    enum Doubt: String {
        /// No text, though somebody spoke.
        case blank
        /// Only the vocabulary's terms, in the order they were sent.
        case hintEcho
    }

    /// Speech from which on a blank answer is asked for again: shorter sounds are often a cough or a chair.
    static let audibleSeconds = 1.0
    /// A second answer this similar to the first confirms it.
    static let agreement = 0.6
    private static let softestSpeech: Float = 0.002
    /// A room louder than this counts as possible speech as a whole: nothing is dropped there.
    private static let loudestRoom: Float = 0.012

    static func evidence(_ samples: [Int16]) -> Evidence {
        let levels = VoiceActivity.frameLevels(samples)
        let floor = VoiceActivity.floor(levels)
        let speech = max(VoiceActivity.threshold(levels), 2 * floor)
        let possible = min(max(softestSpeech, 1.5 * floor), loudestRoom)
        func seconds(over level: Float) -> Double {
            Double(levels.filter { $0 > level }.count * VoiceActivity.frameSamples) / Double(AudioFormat.sampleRate)
        }
        return Evidence(speechSeconds: seconds(over: speech), possibleSeconds: seconds(over: possible))
    }

    static func isBlank(_ text: String) -> Bool { text.allSatisfy(\.isWhitespace) }

    /// `answer`, or "" when it's one of the texts models are known to make up (`isKnownInvention`) and there isn't enough
    /// sound in the audio to have said it, however fast.
    static func withoutInvention(_ answer: String, evidence: Evidence) -> String {
        isKnownInvention(answer) && evidence.possibleSeconds < leastSeconds(toSay: answer) ? "" : answer
    }

    /// Why `answer` (as `withoutInvention` leaves it) should be asked for once more. `hints`: the terms that went with the
    /// request as a prompt.
    static func doubt(_ answer: String, hints: [String], evidence: Evidence) -> Doubt? {
        if isBlank(answer) { return evidence.speechSeconds >= audibleSeconds ? .blank : nil }
        return isHintEcho(answer, hints: hints) ? .hintEcho : nil
    }

    /// Whether the second answer is the one to use. A list that was really said comes back about the same without the hints,
    /// and the first has its names right; nothing in place of it only counts when nothing was said.
    static func takesSecond(_ second: String, over first: String, doubt: Doubt, evidence: Evidence) -> Bool {
        switch doubt {
        case .blank: return !isBlank(second)
        case .hintEcho:
            if isBlank(second) { return evidence.speechSeconds < audibleSeconds }
            return PolishMetrics.similarity(first, second) < agreement
        }
    }

    // MARK: - The vocabulary as the answer

    /// Whether `answer` is nothing but at least three of `hints`, in their order (some may be missing), give or take a tenth
    /// of its letters.
    static func isHintEcho(_ answer: String, hints: [String]) -> Bool {
        let text = letters(answer)
        let terms = hints.map(letters)
        guard terms.count >= 3, !text.isEmpty else { return false }
        var position = 0, next = 0, found = 0, others = 0
        while position < text.count {
            // The longest term that starts here, after the one before it.
            var best: Int?
            for index in next..<terms.count where !terms[index].isEmpty && terms[index].count > (best.map { terms[$0].count } ?? 0)
                && text[position...].starts(with: terms[index]) {
                best = index
            }
            if let best {
                found += 1
                next = best + 1
                position += terms[best].count
            } else {
                others += 1
                position += 1
            }
        }
        return found >= 3 && others * 10 <= text.count
    }

    // MARK: - Made-up texts

    /// Whether all of `answer` is a text models make up on noise and silence: the sign-off of a video, or a subtitler's
    /// credit (collected in github.com/openai/whisper/discussions/928). A plain "Thank you" is one too, but people say it.
    static func isKnownInvention(_ answer: String) -> Bool {
        let text = letters(answer)
        guard !text.isEmpty else { return false }
        if text.count <= 60, contains(text, community) { return true }
        if credits.contains(where: { text.starts(with: $0) && text.count - $0.count <= 40 }) { return true }
        // A sign-off, or several, one after the other.
        var rest = text[...]
        while !rest.isEmpty {
            guard let said = signOffs.first(where: { rest.starts(with: $0) }) else { return false }
            rest = rest.dropFirst(said.count)
        }
        return true
    }

    /// The least time the sounds of `text` take, said as fast as anybody can.
    static func leastSeconds(toSay text: String) -> Double {
        letters(text).reduce(0) { seconds, letter in
            switch letter.value {
            case 0x3040...0x30FF: return seconds + 0.05 // kana
            case 0xAC00...0xD7A3: return seconds + 0.07 // hangul
            case 0x3400...0x9FFF: return seconds + 0.08 // ideographs
            default: return seconds + 0.03
            }
        }
    }

    /// The letters and digits of `text` in lower case: what two answers are compared by.
    private static func letters(_ text: String) -> [Unicode.Scalar] {
        KeyFold.lower(text.precomposedStringWithCanonicalMapping).unicodeScalars.filter { scalar in
            switch scalar.properties.generalCategory {
            case .uppercaseLetter, .lowercaseLetter, .titlecaseLetter, .modifierLetter, .otherLetter,
                 .decimalNumber, .letterNumber, .otherNumber: return true
            default: return false
            }
        }
    }

    private static func contains(_ text: [Unicode.Scalar], _ part: [Unicode.Scalar]) -> Bool {
        text.count >= part.count && (0...(text.count - part.count)).contains { text[$0...].starts(with: part) }
    }

    private static let community = letters("Amara.org")

    /// The longest first, so that one isn't taken for the start of another.
    private static let signOffs: [[Unicode.Scalar]] = [
        "Thanks for watching", "Thank you for watching", "Thank you so much for watching", "Thank you very much for watching",
        "Thanks for watching and see you next time", "Please subscribe to my channel", "Please like and subscribe",
        "请不吝点赞 订阅 转发 打赏支持明镜与点点栏目", "請不吝點贊 訂閱 轉發 打賞支持明鏡與點點欄目", "请不吝点赞 订阅 转发 打赏支持",
        "請不吝點贊 訂閱 轉發 打賞支持", "谢谢观看", "謝謝觀看", "感谢观看", "感謝觀看", "谢谢大家观看", "謝謝大家觀看",
        "谢谢收看", "謝謝收看", "感谢您的观看", "感謝您的觀看",
        "ご視聴ありがとうございました", "ご視聴ありがとうございます", "ご清聴ありがとうございました",
        "最後までご視聴いただきありがとうございました", "チャンネル登録よろしくお願いします", "チャンネル登録をお願いします",
        "시청해주셔서 감사합니다", "시청해 주셔서 고맙습니다", "구독과 좋아요 부탁드립니다",
        "Vielen Dank fürs Zuschauen", "Vielen Dank für's Zuschauen", "Danke fürs Zuschauen",
        "Merci d'avoir regardé cette vidéo", "Merci d'avoir regardé la vidéo", "Merci d'avoir regardé",
        "Gracias por ver el video", "Gracias por ver el vídeo", "Gracias por ver",
        "Obrigado por assistir", "Obrigada por assistir",
        "Спасибо за просмотр", "Продолжение следует", "Подписывайтесь на канал",
    ].map(letters).sorted { $0.count > $1.count }

    /// How a credit starts; a name or a company follows.
    private static let credits: [[Unicode.Scalar]] = [
        "Subtitles by", "Subtitles made by", "Subtitled by", "Captions by", "Captioned by", "Transcribed by", "Transcription by",
        "字幕由", "小编字幕由", "小編字幕由", "字幕by", "字幕志愿者", "字幕志願者", "字幕制作", "字幕製作",
        "한글자막 by", "자막 by", "자막 제공",
        "Untertitel von", "Untertitel der", "Untertitel im Auftrag", "Untertitelung", "Copyright WDR", "SWR 20",
        "Sous-titres réalisés", "Sous-titres par", "Sous-titrage", "par SousTitreur",
        "Subtítulos por", "Subtítulos realizados", "Subtítulos en español de",
        "Legendas pela", "Legendas por", "Transcrição e Legendas",
        "Субтитры сделал", "Субтитры делал", "Субтитры создавал", "Субтитры создал", "Субтитры подогнал", "Субтитры предоставил",
        "Редактор субтитров",
    ].map(letters)
}
