import Foundation

/// The numbers in a text, however they're written (WO-205): "1,500", "1.500", "1 500", "1.5k" and "fifteen hundred" are one
/// number, and so are "3:30 pm", "15.30 Uhr" and 三点半's parts. Read twice over by `ModeAnswerCheck`: strictly in what was
/// said, and as loosely as it goes in a mode's answer, where a number that might be meant counts as there. Numbers in words
/// are read in English, German, French, Spanish, Portuguese and Chinese (with Japanese' characters).
///
/// Texts are read as Unicode scalars, so the Windows app's `SpokenNumbers` takes the very same steps.
enum SpokenNumbers {
    typealias Scalar = Unicode.Scalar

    /// One number of a text.
    struct Number {
        /// What it may mean, each a list of values in thousandths that have to be there together: "3.30" is 3.3, or 3 and 30.
        var readings: [[Int64]] = []
        /// Where it stands in the scalars.
        var start = 0
        var end = 0
        /// Its digits as written, without what's between them; "" for one in words.
        var digits = ""
        /// In words.
        var spoken = false
        /// Part of a name ("GPT-5", "B2B"), or words that aren't one number for certain ("七八百").
        var loose = false
        var percent = false
    }

    static let unit: Int64 = 1000

    // MARK: Characters

    /// The scalars of `text`, lower-case, with full-width forms as ASCII and one kind of apostrophe.
    static func scalars(_ text: String) -> [Scalar] {
        text.lowercased().unicodeScalars.map { scalar in
            switch scalar.value {
            case 0xFF01...0xFF5E: return Scalar(scalar.value - 0xFEE0) ?? scalar
            case 0x2019, 0x02BC: return "'"
            default: return scalar
            }
        }
    }

    static func text(_ scalars: [Scalar], _ start: Int, _ end: Int) -> String {
        var view = String.UnicodeScalarView()
        view.append(contentsOf: scalars[start..<end])
        return String(view)
    }

    static func isDigit(_ c: Scalar) -> Bool { c >= "0" && c <= "9" }

    /// A letter of a script that puts spaces between its words.
    static func isLetter(_ c: Scalar) -> Bool {
        switch c.value {
        case 0x61...0x7A, 0x41...0x5A: return true
        case 0xD7, 0xF7: return false
        case 0xC0...0x24F, 0x370...0x52F, 0x1E00...0x1FFF, 0xAC00...0xD7A3: return true
        default: return false
        }
    }

    static func isCJK(_ c: Scalar) -> Bool {
        switch c.value {
        case 0x3040...0x30FF, 0x3400...0x4DBF, 0x4E00...0x9FFF: return true
        default: return false
        }
    }

    private static func isSpace(_ c: Scalar) -> Bool {
        switch c.value {
        case 0x20, 0xA0, 0x202F, 0x2009, 0x09: return true
        default: return false
        }
    }

    // MARK: Words

    /// What a word adds to a number: a value, or a factor of 100 and more.
    private static let values: [String: [String: Int64]] = [
        "en": [
            "zero": 0, "one": 1, "two": 2, "three": 3, "four": 4, "five": 5, "six": 6, "seven": 7, "eight": 8,
            "nine": 9, "ten": 10, "eleven": 11, "twelve": 12, "thirteen": 13, "fourteen": 14, "fifteen": 15,
            "sixteen": 16, "seventeen": 17, "eighteen": 18, "nineteen": 19, "twenty": 20, "thirty": 30, "forty": 40,
            "fifty": 50, "sixty": 60, "seventy": 70, "eighty": 80, "ninety": 90,
            "first": 1, "third": 3, "fourth": 4, "fifth": 5, "sixth": 6, "seventh": 7, "eighth": 8, "ninth": 9,
            "tenth": 10, "eleventh": 11, "twelfth": 12, "thirteenth": 13, "fourteenth": 14, "fifteenth": 15,
            "sixteenth": 16, "seventeenth": 17, "eighteenth": 18, "nineteenth": 19, "twentieth": 20, "thirtieth": 30,
            "hundred": 100, "thousand": 1000, "million": 1_000_000, "billion": 1_000_000_000,
        ],
        "de": [
            "null": 0, "ein": 1, "eins": 1, "zwei": 2, "zwo": 2, "drei": 3, "vier": 4, "fünf": 5, "sechs": 6,
            "sieben": 7, "acht": 8, "neun": 9, "zehn": 10, "elf": 11, "zwölf": 12, "dreizehn": 13, "vierzehn": 14,
            "fünfzehn": 15, "sechzehn": 16, "siebzehn": 17, "achtzehn": 18, "neunzehn": 19, "zwanzig": 20,
            "dreißig": 30, "dreissig": 30, "vierzig": 40, "fünfzig": 50, "sechzig": 60, "siebzig": 70, "achtzig": 80,
            "neunzig": 90, "erst": 1, "dritt": 3, "siebt": 7,
            "hundert": 100, "tausend": 1000, "million": 1_000_000, "millionen": 1_000_000, "milliarde": 1_000_000_000,
            "milliarden": 1_000_000_000,
        ],
        "fr": [
            "zéro": 0, "un": 1, "une": 1, "deux": 2, "trois": 3, "quatre": 4, "cinq": 5, "six": 6, "sept": 7,
            "huit": 8, "neuf": 9, "dix": 10, "onze": 11, "douze": 12, "treize": 13, "quatorze": 14, "quinze": 15,
            "seize": 16, "vingt": 20, "vingts": 20, "trente": 30, "quarante": 40, "cinquante": 50, "soixante": 60,
            "septante": 70, "huitante": 80, "nonante": 90, "premier": 1, "première": 1,
            "cent": 100, "cents": 100, "mille": 1000, "million": 1_000_000, "millions": 1_000_000,
            "milliard": 1_000_000_000, "milliards": 1_000_000_000,
        ],
        "es": [
            "cero": 0, "un": 1, "uno": 1, "una": 1, "dos": 2, "tres": 3, "cuatro": 4, "cinco": 5, "seis": 6,
            "siete": 7, "ocho": 8, "nueve": 9, "diez": 10, "once": 11, "doce": 12, "trece": 13, "catorce": 14,
            "quince": 15, "dieciséis": 16, "diecisiete": 17, "dieciocho": 18, "diecinueve": 19, "veinte": 20,
            "veintiuno": 21, "veintiún": 21, "veintiuna": 21, "veintidós": 22, "veintitrés": 23, "veinticuatro": 24,
            "veinticinco": 25, "veintiséis": 26, "veintisiete": 27, "veintiocho": 28, "veintinueve": 29, "treinta": 30,
            "cuarenta": 40, "cincuenta": 50, "sesenta": 60, "setenta": 70, "ochenta": 80, "noventa": 90,
            "doscientos": 200, "trescientos": 300, "cuatrocientos": 400, "quinientos": 500, "seiscientos": 600,
            "setecientos": 700, "ochocientos": 800, "novecientos": 900,
            "cien": 100, "ciento": 100, "mil": 1000, "millón": 1_000_000, "millones": 1_000_000,
        ],
        "pt": [
            "zero": 0, "um": 1, "uma": 1, "dois": 2, "duas": 2, "três": 3, "quatro": 4, "cinco": 5, "seis": 6,
            "sete": 7, "oito": 8, "nove": 9, "dez": 10, "onze": 11, "doze": 12, "treze": 13, "catorze": 14,
            "quatorze": 14, "quinze": 15, "dezesseis": 16, "dezasseis": 16, "dezessete": 17, "dezassete": 17,
            "dezoito": 18, "dezenove": 19, "dezanove": 19, "vinte": 20, "trinta": 30, "quarenta": 40, "cinquenta": 50,
            "sessenta": 60, "setenta": 70, "oitenta": 80, "noventa": 90, "duzentos": 200, "trezentos": 300,
            "quatrocentos": 400, "quinhentos": 500, "seiscentos": 600, "setecentos": 700, "oitocentos": 800,
            "novecentos": 900, "cem": 100, "cento": 100, "mil": 1000, "milhão": 1_000_000, "milhões": 1_000_000,
        ],
    ]

    /// The languages `values` has, in the order an answer is read in.
    static let languages = ["en", "de", "fr", "es", "pt"]

    /// What may stand between the words of one number.
    private static let joints: [String: String] = ["en": "and", "de": "und", "fr": "et", "es": "y", "pt": "e"]

    /// What a decimal is said with: "three point five".
    private static let points: Set<String> = ["point", "komma", "virgule", "coma", "vírgula"]

    /// The words that multiply the digits before them, attached or after a space.
    private static let multipliers: [String: Int64] = [
        "k": 1000, "tsd": 1000, "thousand": 1000, "tausend": 1000, "mille": 1000, "mil": 1000, "hundred": 100, "hundert": 100,
        "mio": 1_000_000, "mn": 1_000_000, "million": 1_000_000, "millions": 1_000_000, "millionen": 1_000_000, "millón": 1_000_000,
        "millones": 1_000_000, "milhão": 1_000_000, "milhões": 1_000_000, "mrd": 1_000_000_000, "bn": 1_000_000_000,
        "billion": 1_000_000_000, "milliarde": 1_000_000_000, "milliarden": 1_000_000_000, "milliard": 1_000_000_000,
        "milliards": 1_000_000_000,
    ]

    /// What may be attached to digits without making a name of them.
    private static let attached: Set<String> = [
        "st", "nd", "rd", "th", "er", "e", "ème", "eme", "re", "de", "ste", "ten", "te", "ter", "am", "pm", "h", "hr", "hrs",
        "min", "s", "sec", "ms", "km", "kg", "g", "m", "cm", "mm", "l", "ml", "kb", "mb", "gb", "tb", "x", "c", "f", "b",
        "º", "ª", "o", "a", "p", "w", "y", "d", "usd", "eur", "€", "uhr", "kwh", "kw", "v", "%", "fach", "mal", "ers", "시",
        "분", "월", "일", "년", "명", "개", "원",
    ]

    // MARK: Reading

    /// The numbers of `text` in their order: those in digits and Chinese characters, and those in `language`'s words.
    static func read(_ text: [Scalar], _ language: String?) -> [Number] {
        var numbers: [Number] = []
        var words: [Word] = []
        var percent = -1
        var i = 0
        while i < text.count {
            let c = text[i]
            if isDigit(c) {
                var number = literal(text, i)
                if percent == i { number.percent = true }
                numbers.append(number)
                i = number.end
            } else if c == "百", i + 2 < text.count, text[i + 1] == "分", text[i + 2] == "之" || text[i + 2] == "百" {
                if text[i + 2] == "百" {
                    numbers.append(Number(readings: [[100 * unit]], start: i, end: i + 3, spoken: true, percent: true))
                }
                i += 3
                percent = i
            } else if hanDigit(c) >= 0 || hanFactor(c) > 0 {
                var number = han(text, i)
                if percent == i { number.percent = true }
                numbers.append(number)
                i = number.end
            } else if isLetter(c) {
                let start = i
                while i < text.count, isLetter(text[i]) || (text[i] == "'" && i + 1 < text.count && isLetter(text[i + 1])) { i += 1 }
                // The letters attached to digits belong to them.
                if start == 0 || !isDigit(text[start - 1]) { words.append(Word(text: Self.text(text, start, i), start: start, end: i)) }
            } else {
                i += 1
            }
        }
        if let language, let known = values[language] {
            var reader = WordReader(text: text, words: words, language: language, values: known)
            numbers += reader.numbers()
        }
        return numbers.sorted { $0.start != $1.start ? $0.start < $1.start : $0.end < $1.end }
    }

    /// The value of the digits in `text`, in thousandths; nil for one too long to be a count of anything.
    private static func whole(_ text: [Scalar], _ start: Int, _ end: Int) -> Int64? {
        guard end - start <= 12 else { return nil }
        var value: Int64 = 0
        for i in start..<end { value = value * 10 + Int64(text[i].value - 0x30) }
        return value * unit
    }

    /// The digits from `start` as a fraction, in thousandths.
    private static func fraction(_ text: [Scalar], _ start: Int, _ end: Int) -> Int64 {
        var value: Int64 = 0, place: Int64 = 100
        var i = start
        while i < end, place > 0 {
            value += Int64(text[i].value - 0x30) * place
            i += 1
            place /= 10
        }
        return value
    }

    private static func digitsEnd(_ text: [Scalar], _ start: Int) -> Int {
        var end = start
        while end < text.count, isDigit(text[end]) { end += 1 }
        return end
    }

    /// Where the digits after the one separator at `at` end; -1 when there are none.
    private static func after(_ text: [Scalar], _ at: Int) -> Int {
        at + 1 < text.count && isDigit(text[at + 1]) ? digitsEnd(text, at + 1) : -1
    }

    /// The number in digits that starts at `start`, with its separators, its unit and its factor.
    private static func literal(_ text: [Scalar], _ start: Int) -> Number {
        var number = Number()
        number.start = start
        var end = digitsEnd(text, start)
        guard let value = whole(text, start, end) else {
            number.end = end
            number.digits = Self.text(text, start, end)
            return number
        }
        var parts: [(start: Int, end: Int)] = [(start, end)]
        let separator: Scalar = end < text.count ? text[end] : "\0"
        let next = after(text, end)
        let isMark = separator == "," || separator == "."
        let groups = isMark || separator == "'" || (separator != "\t" && isSpace(separator))
        if separator == ":" || separator == "h", next == end + 3, end - start <= 2 {
            // A time: "3:30", "15h30", with its seconds.
            parts.append((end + 1, next))
            end = next
            if end < text.count, text[end] == ":", after(text, end) == end + 3 {
                parts.append((end + 1, end + 3))
                end += 3
            }
            number.readings.append(components(text, parts))
        } else if groups, next == end + 4, end - start <= 3, text[start] != "0" {
            // Groups of three: "1,500", "1.500.000", "2 500".
            var total = value
            while parts.count < 4, end < text.count, text[end] == separator, after(text, end) == end + 4 {
                parts.append((end + 1, end + 4))
                total = total * 1000 + (whole(text, end + 1, end + 4) ?? 0)
                end += 4
            }
            var decimalEnd = -1
            if isMark || separator == "'", end < text.count, text[end] == "," || text[end] == ".", text[end] != separator {
                decimalEnd = after(text, end)
            }
            if decimalEnd > 0 {
                number.readings.append([total + fraction(text, end + 1, decimalEnd)])
                parts.append((end + 1, decimalEnd))
                end = decimalEnd
            } else {
                number.readings.append([total])
                if parts.count == 2, isMark { number.readings.append([value + fraction(text, parts[1].start, parts[1].end)]) }
                // "Chapter 3 120 pages": with a space it may be two numbers.
                if separator != ".", separator != "'" { number.readings.append(components(text, parts)) }
            }
        } else if isMark, next > 0 {
            while end < text.count, text[end] == separator {
                let more = after(text, end)
                guard more > 0 else { break }
                parts.append((end + 1, more))
                end = more
            }
            // "3.5", or the day and the month, the hour and the minutes; with more of them a date, a version or an address.
            if parts.count == 2 { number.readings.append([value + fraction(text, parts[1].start, parts[1].end)]) }
            if parts.count > 2 || (whole(text, parts[1].start, parts[1].end) ?? 0) < 60 * unit {
                number.readings.append(components(text, parts))
            }
        } else {
            number.readings.append([value])
        }
        for part in parts { number.digits += Self.text(text, part.start, part.end) }
        let single: Int64 = number.readings[0].count == 1 ? number.readings[0][0] : -1

        // What's attached: a unit, a factor, or the rest of a name.
        var suffixEnd = end
        while suffixEnd < text.count, isLetter(text[suffixEnd]) { suffixEnd += 1 }
        if suffixEnd > end {
            let suffix = Self.text(text, end, suffixEnd)
            if let factor = multipliers[suffix], single >= 0 {
                number.readings.insert([single &* factor], at: 0)
            } else if suffix == "m" || suffix == "b", single >= 0 {
                number.readings.append([single &* (suffix == "m" ? 1_000_000 : 1_000_000_000)])
            } else if !attached.contains(suffix) {
                number.loose = true
            }
            end = suffixEnd
        } else if end < text.count, hanFactor(text[end]) > 0, single >= 0 {
            let sum = hanSum(text, end, single)
            number.readings = [[sum.value]]
            end = sum.end
        } else if single >= 0, end + 1 < text.count, isSpace(text[end]), isLetter(text[end + 1]) {
            var wordEnd = end + 1
            while wordEnd < text.count, isLetter(text[wordEnd]) { wordEnd += 1 }
            if let factor = multipliers[Self.text(text, end + 1, wordEnd)], wordEnd - end > 2 {
                number.readings = [[single &* factor]]
                end = wordEnd
            }
        }
        if start > 0 {
            let before = text[start - 1]
            if isLetter(before) || before == "_" || ((before == "-" || before == ".") && start > 1 && isLetter(text[start - 2])) {
                number.loose = true
            }
        }
        number.end = end
        let mark = end < text.count && isSpace(text[end]) ? end + 1 : end
        number.percent = mark < text.count
            && (text[mark] == "%" || text[mark] == "‰" || percentWords.contains { startsWith(text, mark, $0) })
        return number
    }

    private static let percentWords = ["percent", "per cent", "prozent", "pour cent", "por ciento", "por cento", "パーセント", "퍼센트"]

    static func startsWith(_ text: [Scalar], _ at: Int, _ what: String) -> Bool {
        var i = at
        for scalar in what.unicodeScalars {
            guard i < text.count, text[i] == scalar else { return false }
            i += 1
        }
        return true
    }

    /// The parts as numbers of their own; one that's zero ("3:00", "05.01.") needn't be written.
    private static func components(_ text: [Scalar], _ parts: [(start: Int, end: Int)]) -> [Int64] {
        var result: [Int64] = []
        for (index, part) in parts.enumerated() {
            let value = whole(text, part.start, part.end) ?? 0
            if value > 0 || index == 0 { result.append(value) }
        }
        return result
    }

    // MARK: Chinese characters

    private static func hanDigit(_ c: Scalar) -> Int64 {
        switch c {
        case "零", "〇": return 0
        case "一", "幺": return 1
        case "二", "两", "兩": return 2
        case "三": return 3
        case "四": return 4
        case "五": return 5
        case "六": return 6
        case "七": return 7
        case "八": return 8
        case "九": return 9
        default: return -1
        }
    }

    private static func hanFactor(_ c: Scalar) -> Int64 {
        switch c {
        case "十": return 10
        case "百": return 100
        case "千": return 1000
        case "万", "萬": return 10_000
        case "亿", "億": return 100_000_000
        default: return 0
        }
    }

    /// "3万5千", "3万5", "3万5000": `single`, the digits before the factor at `from`, and what follows.
    private static func hanSum(_ text: [Scalar], _ from: Int, _ single: Int64) -> (value: Int64, end: Int) {
        var end = from
        var factor: Int64 = 1
        while end < text.count, hanFactor(text[end]) > 0 {
            factor = factor &* hanFactor(text[end])
            end += 1
        }
        var total = single &* factor
        while end < text.count, isDigit(text[end]) {
            let next = digitsEnd(text, end)
            guard let more = whole(text, end, next) else { break }
            let by = next < text.count ? hanFactor(text[next]) : 0
            if by > 0, by < factor {
                total = total &+ more &* by
                factor = by
                end = next + 1
                continue
            }
            if more < factor &* unit {
                total = total &+ (next - end == 1 ? more &* factor / 10 : more)
                end = next
            }
            break
        }
        return (total, end)
    }

    /// The number in Chinese characters that starts at `start`.
    private static func han(_ text: [Scalar], _ start: Int) -> Number {
        var end = start
        while end < text.count, hanDigit(text[end]) >= 0 || hanFactor(text[end]) > 0 { end += 1 }
        var number = Number(start: start, end: end, spoken: true)
        // 一三八零零一三八: a number read out one by one is its digits, however they're grouped.
        if end - start >= 2, isReadOut(text, start, end) {
            for i in start..<end { number.digits += String(hanDigit(text[i])) }
        }
        guard let value = hanValue(text, start, end) else {
            // 七八百, 三四个: about so many. Each of them counts as written, and none as said.
            for i in start..<end where hanDigit(text[i]) >= 0 { number.readings.append([hanDigit(text[i]) * unit]) }
            number.loose = true
            return number
        }
        number.readings.append([value &* unit])
        // 三点五: 3.5, or five past three.
        if end + 1 < text.count, text[end] == "点" || text[end] == "點", hanDigit(text[end + 1]) >= 0 {
            var last = end + 1
            while last < text.count, hanDigit(text[last]) >= 0 { last += 1 }
            if last == text.count || hanFactor(text[last]) == 0 {
                var part: Int64 = 0, place: Int64 = 100, minutes: Int64 = 0
                for i in (end + 1)..<last {
                    part += hanDigit(text[i]) * place
                    minutes = minutes &* 10 &+ hanDigit(text[i])
                    place /= 10
                }
                number.readings = [[value &* unit &+ part], [value &* unit, minutes &* unit]]
                number.loose = true
                number.end = last
            }
        }
        return number
    }

    private static func isReadOut(_ text: [Scalar], _ start: Int, _ end: Int) -> Bool {
        text[start..<end].allSatisfy { hanDigit($0) >= 0 }
    }

    /// The value of the characters: 三千五百, 一万二, 二〇二六; nil when they aren't one number (七八百, 七八九, 万一).
    private static func hanValue(_ text: [Scalar], _ start: Int, _ end: Int) -> Int64? {
        var zero = false, counts = end - start > 1
        for i in start..<end {
            if hanDigit(text[i]) == 0 { zero = true }
            if i > start, hanDigit(text[i]) != hanDigit(text[i - 1]) + 1 { counts = false }
        }
        if isReadOut(text, start, end) {
            // 七八九个 is seven to nine, and 一二三 is counting.
            if end - start > 12 || (end - start == 2 && !zero) || (counts && !zero) { return nil }
            var read: Int64 = 0
            for i in start..<end { read = read * 10 + hanDigit(text[i]) }
            return read
        }
        var total: Int64 = 0, section: Int64 = 0, digit: Int64 = -1, lowest = Int64.max
        var skipped = false
        for i in start..<end {
            let d = hanDigit(text[i])
            if d >= 0 {
                if digit >= 0 { return nil }
                if d == 0 { skipped = true } else { digit = d }
                continue
            }
            let factor = hanFactor(text[i])
            if factor >= 10_000 {
                if digit > 0 { section += digit }
                if section == 0 { return nil }
                total = factor > lowest ? (total &+ section) &* factor : total &+ section &* factor
                section = 0
                digit = -1
                lowest = factor
                skipped = false
                continue
            }
            // Only 十 stands without a digit before it.
            if digit < 0, factor != 10 { return nil }
            section += max(1, digit) * factor
            digit = -1
            lowest = factor
            skipped = false
        }
        if digit > 0 {
            // 一百二 is 120, 一百零二 is 102.
            section += !skipped && lowest >= 100 && lowest < Int64.max ? digit * lowest / 10 : digit
        }
        return total &+ section
    }

    // MARK: In words

    struct Word {
        let text: String
        let start: Int
        let end: Int
    }

    /// The values a word stands for: one, or a German compound's in order (0-90, 100, 1000…), with "und" as -1; empty when
    /// it's no number.
    private static func atoms(_ word: String, _ language: String, _ values: [String: Int64]) -> [Int64] {
        if let known = values[word] { return [known] }
        // "The nineties."
        if language == "en" {
            guard word.hasSuffix("ties"), let decade = values[String(word.dropLast(3)) + "y"] else { return [] }
            return [decade]
        }
        if language == "fr" {
            // "quinzième", "vingtième", "cinquième", "neuvième".
            let stem = word.hasSuffix("ièmes") ? String(word.dropLast(5)) : word.hasSuffix("ième") ? String(word.dropLast(4)) : ""
            guard stem.count >= 3 else { return [] }
            let shorter = String(stem.dropLast())
            for candidate in [stem, stem + "e", shorter, shorter + "f"] {
                if let ordinal = values[candidate] { return [ordinal] }
            }
            return []
        }
        // Most words are no number: one look at how it starts, before its endings are tried.
        guard language == "de", values.keys.contains(where: { word.hasPrefix($0) }) else { return [] }
        let strong = ["", "sten", "ster", "stes", "ste", "ten", "ter", "tes", "te"]
        for ending in strong + ["en", "er", "es", "e"] {
            guard word.hasSuffix(ending), word.count - ending.count >= 3 else { continue }
            let found = split(String(word.dropLast(ending.count)), values)
            guard let last = found.last else { continue }
            if strong.contains(ending) || last == 1 || last == 3 || last == 7 { return found }
        }
        return []
    }

    /// A German compound cut into its numbers, the longest first; empty when anything is left.
    private static func split(_ word: String, _ values: [String: Int64]) -> [Int64] {
        var atoms: [Int64] = []
        var rest = Substring(word)
        while !rest.isEmpty {
            var best = ""
            for name in values.keys where name.count > best.count && rest.hasPrefix(name) { best = name }
            if best.isEmpty {
                guard !atoms.isEmpty, rest.hasPrefix("und") else { return [] }
                atoms.append(-1)
                rest = rest.dropFirst(3)
                continue
            }
            atoms.append(values[best] ?? 0)
            rest = rest.dropFirst(best.count)
        }
        guard let last = atoms.last, last >= 0 else { return [] }
        return atoms
    }

    /// A number put together word by word.
    private struct Sum {
        var total: Int64 = 0
        var current: Int64 = -1
        var largest = Int64.max
        var any = false
        var joined = false

        var value: Int64 { total + max(0, current) }

        /// Takes `atom` in when it goes on with this number; false when it starts another.
        mutating func take(_ atom: Int64, _ language: String) -> Bool {
            any = true
            let wasJoined = joined
            joined = false
            if atom == -1 {
                joined = current > 0
                return joined
            }
            let has = current >= 0
            let rest: Int64 = has ? current % 100 : 0
            let room = has && rest == 0 && current >= 100
            if atom >= 1000 {
                if atom >= largest || current == 0 { return false }
                if atom == 1000 || total == 0 {
                    total += (has ? current : 1) * atom
                } else {
                    total = (total + max(0, current)) &* atom
                }
                current = -1
                largest = atom
                return true
            }
            if atom == 100 {
                if !has {
                    current = 100
                    return true
                }
                let one = current == 1 && (language == "de" || language == "en")
                if (current < 2 || current > 99) && !one || current % 10 == 0 { return false }
                current *= 100
                return true
            }
            guard goesOn(atom, rest: rest, has: has, room: room, joined: wasJoined, language) else { return false }
            if language == "fr", atom == 20, rest == 4 {
                current += 76
            } else {
                current = max(0, current) + atom
            }
            return true
        }

        private func goesOn(_ atom: Int64, rest: Int64, has: Bool, room: Bool, joined: Bool, _ language: String) -> Bool {
            if !has { return true }
            if atom >= 200 { return false }
            if room { return atom < 100 }
            if atom > 0, atom < 10, rest >= 20, rest % 10 == 0, language != "de", !(language == "fr" && (rest == 70 || rest == 90)) {
                return true
            }
            if language == "fr" {
                if atom >= 7, atom <= 9, rest == 10 || rest == 70 || rest == 90 { return true }
                if atom >= 10, atom <= 16, rest == 60 || rest == 80 { return true }
                if atom == 20, rest == 4 { return true }
            }
            return language == "de" && joined && atom >= 20 && atom < 100 && rest > 0 && rest < 10
        }
    }

    /// Goes through a text's words and puts together the numbers they make in one language.
    private struct WordReader {
        let text: [Scalar]
        let words: [Word]
        let language: String
        let values: [String: Int64]

        private var found: [Number] = []
        private var sum = Sum()
        private var start = 0
        private var end = 0
        private var pointed = -1

        init(text: [Scalar], words: [Word], language: String, values: [String: Int64]) {
            self.text = text
            self.words = words
            self.language = language
            self.values = values
        }

        private func touch(_ from: Int, _ to: Int) -> Bool {
            guard to - from <= 2 else { return false }
            var i = from
            while i < to {
                if !SpokenNumbers.isSpace(text[i]), text[i] != "-" { return false }
                i += 1
            }
            return true
        }

        private mutating func flush() {
            if sum.any {
                let value = sum.value
                var number = Number(readings: [[value * unit]], start: start, end: end, spoken: true)
                let isMarked = end + 1 < text.count && (text[end] == "%" || text[end + 1] == "%")
                number.percent = isMarked || (end < text.count && percentWords.contains { SpokenNumbers.startsWith(text, end + 1, $0) })
                let last = found.count - 1
                if last >= 0, pointed == last, value < 1000 {
                    // "Three point five": as a decimal, and as the two of them.
                    var scaled = value * unit
                    while scaled >= unit { scaled /= 10 }
                    let whole = found[last].readings[0][0]
                    found[last].readings = [[whole + scaled], [whole], number.readings[0]]
                    found[last].loose = true
                    found[last].end = end
                } else if last >= 0, !found[last].loose, found[last].readings.count == 1, touch(found[last].end, start),
                          found[last].readings[0][0] > 0, found[last].readings[0][0] < 100 * unit, value >= 10, value < 100 {
                    // "Twenty twenty-six", "three fifty", "fifteen thirty": the two together, or each, or the cents after the point.
                    let before = found[last].readings[0][0]
                    found[last].readings = [[before * 100 + value * unit], [before, value * unit], [before + value * unit / 100]]
                    found[last].end = end
                } else {
                    found.append(number)
                }
            }
            pointed = -1
            sum = Sum()
        }

        mutating func numbers() -> [Number] {
            for index in words.indices {
                let word = words[index]
                let next = index + 1 < words.count ? words[index + 1] : nil
                if sum.any, !touch(end, word.start) { flush() }
                if sum.any, word.text == joints[language], language != "de" {
                    // Only when the number goes on after it: "a hundred and fifty", "vingt et un", not "twenty and thirty".
                    if let next, touch(word.end, next.start) {
                        var ahead = sum
                        if let follows = SpokenNumbers.atoms(next.text, language, values).first, language != "en" || sum.value >= 100,
                           ahead.take(follows, language), follows < 100 {
                            end = word.end
                            continue
                        }
                    }
                    flush()
                    continue
                }
                if points.contains(word.text) {
                    flush()
                    let last = found.count - 1
                    if last >= 0, touch(found[last].end, word.start), found[last].readings.count == 1, let next, touch(word.end, next.start),
                       !SpokenNumbers.atoms(next.text, language, values).isEmpty {
                        pointed = last
                    }
                    continue
                }
                let atoms = SpokenNumbers.atoms(word.text, language, values)
                if atoms.isEmpty {
                    flush()
                    continue
                }
                for atom in atoms {
                    var pointing = pointed
                    if sum.any, !sum.take(atom, language) {
                        flush()
                        pointing = -1
                    } else if sum.any {
                        end = word.end
                        continue
                    }
                    if atom == -1 { continue }
                    start = word.start
                    _ = sum.take(atom, language)
                    pointed = pointing
                    end = word.end
                }
            }
            flush()
            return found
        }
    }

    // MARK: One number in other parts

    /// Whether the digits of the number at `index` are there in other groups, with those beside it: "138 0013 8000" is
    /// "13800138000" (WO-219). `group`: the numbers it's one of, itself alone when nothing beside it is.
    static func inGroups(_ numbers: [Number], _ index: Int, _ text: [Scalar], _ lookup: Lookup)
        -> (isThere: Bool, group: ClosedRange<Int>) {
        if numbers[index].digits.isEmpty { return (false, index...index) }
        var first = index, last = index
        while first > 0, index - first < 8, areBeside(numbers[first - 1], numbers[first], text) { first -= 1 }
        while last + 1 < numbers.count, last - index < 8, areBeside(numbers[last], numbers[last + 1], text) { last += 1 }
        for from in first...index {
            for to in index...last where to > from {
                if lookup.hasDigits(numbers[from...to].map(\.digits).joined()) { return (true, first...last) }
            }
        }
        // Too short for a number in groups: two of their own.
        let count = numbers[first...last].reduce(0) { $0 + $1.digits.count }
        return (false, count < 7 ? index...index : first...last)
    }

    private static func areBeside(_ one: Number, _ other: Number, _ text: [Scalar]) -> Bool {
        let gap = other.start - one.end
        guard !one.digits.isEmpty, !other.digits.isEmpty, gap >= 1, gap <= 3 else { return false }
        return text[one.end..<other.start].allSatisfy { isSpace($0) || betweenGroups.contains($0) }
    }

    private static let betweenGroups: [Scalar] = ["-", ".", ",", "/", "(", ")", "·", "、"]

    /// A unit's words, and those of one that has `ratio` of it.
    private struct Scale {
        let ratio: Int64
        let small: [String]
        let large: [String]
    }

    private static let scales: [Scale] = [
        Scale(ratio: 60, small: ["seconds", "second", "secs", "sec", "sekunden", "secondes", "segundos", "секунд", "秒", "초"],
              large: ["minutes", "minute", "mins", "min", "minuten", "minutos", "minuto", "минуты", "минут", "分钟", "分", "분"]),
        Scale(ratio: 60, small: ["minutes", "minute", "mins", "min", "minuten", "minutos", "минут", "分钟", "分", "분"],
              large: ["hours", "hour", "hrs", "hr", "h", "stunden", "stunde", "heures", "heure", "horas", "hora", "час",
                      "часа", "часов", "个小时", "小时", "个钟头", "钟头", "時間", "시간"]),
        Scale(ratio: 24, small: ["hours", "hour", "hrs", "stunden", "heures", "horas", "часов", "часа", "个小时", "小时", "時間",
                                  "시간"],
              large: ["days", "day", "tage", "tagen", "tag", "jours", "jour", "días", "día", "dias", "dia", "дня", "дней",
                      "день", "天", "日"]),
        Scale(ratio: 7, small: ["days", "tage", "tagen", "jours", "días", "dias", "дней", "天", "日"],
              large: ["weeks", "week", "wochen", "woche", "semaines", "semaine", "semanas", "semana", "недели", "недель",
                      "个星期", "星期", "周", "週間"]),
        Scale(ratio: 12, small: ["months", "month", "monate", "monaten", "mois", "meses", "месяцев", "个月", "か月", "ヶ月", "개월"],
              large: ["years", "year", "jahre", "jahren", "jahr", "ans", "an", "años", "año", "anos", "ano", "года", "лет",
                      "год", "年", "년"]),
    ]

    /// What's said in the place of the point: "19 dollars 99", 3块5, 1米75.
    private static let inPlaceOfPoint: [String] = [
        "dollars", "dollar", "bucks", "pounds", "euros", "euro", "francs", "franken", "pesos", "reais", "meters", "metres",
        "meter", "mètres", "mètre", "metros", "块", "塊", "元", "米",
    ]

    /// What's said before an hour that hasn't come yet: "quarter to 8" and "halb 8" are 7:45 and 7:30.
    private static let beforeHour: [String] = [
        "quarter to", "quarter till", "quarter of", "viertel vor", "dreiviertel", "halb", "para as", "差一刻", "差五分", "差十分",
        "差5分", "差10分",
    ]

    /// What's said after one: "9 heures moins le quart".
    private static let lessThanHour: [String] = ["moins", "heures moins", "h moins", "menos"]

    /// What makes a number half a one more.
    private static let andHalf: [String] = [
        "and a half", "einhalb", "et demi", "et demie", "y medio", "y media", "e meio", "e meia", "个半", "半", "年半", "天半",
        "小时半", "時間半",
    ]

    /// Whether the number at `index` is there in other units, with the one beside it that it goes with (WO-219): "1 hour 20"
    /// is "80 minutes", and the other way round; 3个半小时 is 210 分钟, "19 dollars 99" is $19.99, "quarter to 8" is 7:45.
    static func inOtherUnits(_ numbers: [Number], _ index: Int, _ text: [Scalar], _ lookup: Lookup) -> Bool {
        let number = numbers[index]
        guard let value = plain(number) else { return false }
        let unitAt = unitStart(number, text)
        if andHalf.contains(where: { followsAt(text, number.end, $0) != nil }), lookup.has(value * unit + unit / 2) { return true }
        if value <= 24, lookup.has((value - 1) * unit) {
            if after(text, unitAt, lessThanHour) != nil { return true }
            let from = max(0, number.start - 14)
            let isComing = beforeHour.contains { cue in
                guard let at = lastEnd(text, cue, from, number.start) else { return false }
                return number.start - at <= 1
            }
            if isComing { return true }
        }
        let before: Number? = index > 0 ? numbers[index - 1] : nil
        let next: Number? = index + 1 < numbers.count ? numbers[index + 1] : nil
        // "19 dollars 99": 19.99, for the 19 and for the 99.
        if let next, isWithPoint(number, next, text, lookup) { return true }
        if let before, isWithPoint(before, number, text, lookup) { return true }
        for scale in scales {
            let ratio = scale.ratio
            // "80 minutes": 1 hour and 20.
            if value > ratio, after(text, unitAt, scale.small) != nil,
               lookup.hasParts(value / ratio, value % ratio, scale.large) { return true }
            // "3 hours 20": 200 minutes, for the 3.
            if let next, let rest = plain(next), rest < ratio, let unitEnd = after(text, unitAt, scale.large),
               next.start - unitEnd <= 5, lookup.hasExactly(value * ratio + rest) { return true }
            // And for the 20.
            if value >= ratio { continue }
            if let before, let more = plain(before), let unitEnd = after(text, unitStart(before, text), scale.large),
               number.start - unitEnd >= 0, number.start - unitEnd <= 5, lookup.hasExactly(more * ratio + value) { return true }
            // "An hour and 20 minutes": the one is said without a number.
            guard lookup.hasExactly(ratio + value) else { continue }
            let from = max(before?.end ?? 0, number.start - 14)
            let isOneMore = scale.large.contains { word in
                guard let at = lastEnd(text, word, from, number.start) else { return false }
                return number.start - at <= 5
            }
            if isOneMore { return true }
        }
        return false
    }

    private static func isWithPoint(_ one: Number, _ other: Number, _ text: [Scalar], _ lookup: Lookup) -> Bool {
        guard let units = plain(one), let part = plain(other), part < 100,
              let end = after(text, unitStart(one, text), inPlaceOfPoint) else { return false }
        let gap = other.start - end
        guard gap >= 0, gap <= 5 else { return false }
        return lookup.has(units * unit + part * 10) || (part < 10 && lookup.has(units * unit + part * 100))
    }

    /// The number's value when it's a plain whole one.
    private static func plain(_ number: Number) -> Int64? {
        guard let reading = number.readings.first, reading.count == 1 else { return nil }
        let value = reading[0]
        return value > 0 && value % unit == 0 && value < 100_000 * unit ? value / unit : nil
    }

    /// Where its unit may start, attached ("80min") or not.
    private static func unitStart(_ number: Number, _ text: [Scalar]) -> Int {
        var at = number.end
        while !number.digits.isEmpty, at > number.start, isLetter(text[at - 1]) { at -= 1 }
        return at
    }

    /// Where one of `words` ends that follows `end`, after a space or a hyphen or none; nil without.
    private static func after(_ text: [Scalar], _ end: Int, _ words: [String]) -> Int? {
        words.compactMap { followsAt(text, end, $0) }.max()
    }

    private static func followsAt(_ text: [Scalar], _ end: Int, _ word: String) -> Int? {
        let at = end < text.count && (isSpace(text[end]) || text[end] == "-") ? end + 1 : end
        guard startsWith(text, at, word) else { return nil }
        let after = at + word.unicodeScalars.count
        return isLetter(text[at]) && after < text.count && isLetter(text[after]) ? nil : after
    }

    /// Where `word` last ends between the two places, a whole word; nil without.
    private static func lastEnd(_ text: [Scalar], _ word: String, _ from: Int, _ to: Int) -> Int? {
        let length = word.unicodeScalars.count
        var i = to - length
        while i >= from {
            defer { i -= 1 }
            guard startsWith(text, i, word) else { continue }
            if !isLetter(text[i]) { return i + length }
            let starts = i == 0 || !isLetter(text[i - 1])
            let ends = i + length >= text.count || !isLetter(text[i + length])
            if starts, ends { return i + length }
        }
        return nil
    }

    // MARK: A text's numbers, to look one up

    /// What stands for a number, or for a part of one, in the languages an answer may be in.
    private static let meanings: [String: [Int64]] = [
        "both": [2], "couple": [2], "pair": [2], "twice": [2], "double": [2], "second": [2], "once": [1], "dozen": [12],
        "single": [1], "fortnight": [14], "noon": [12], "midday": [12], "midnight": [0, 12, 24], "none": [0], "no": [0], "triple": [3],
        "doubled": [2], "doubling": [2], "tripled": [3], "tripling": [3], "quadrupled": [4], "tenfold": [10],
        "verdoppelt": [2], "verdreifacht": [3], "verzehnfacht": [10], "doublé": [2], "triplé": [3], "duplicado": [2], "triplicado": [3],
        "beide": [2], "beiden": [2], "paar": [2], "doppelt": [2], "zweimal": [2], "zweite": [2], "dutzend": [12], "mittag": [12],
        "mittags": [12], "mitternacht": [0, 12, 24], "dreimal": [3], "viermal": [4], "anderthalb": [1],
        "deuxième": [2], "paire": [2], "douzaine": [12], "quinzaine": [15, 14], "vingtaine": [20], "trentaine": [30],
        "cinquantaine": [50], "centaine": [100], "midi": [12], "minuit": [0, 12, 24], "ambos": [2], "mediodía": [12], "medianoche": [0, 12, 24],
        "docena": [12], "par": [2], "meio-dia": [12], "dúzia": [12], "quincena": [15],
    ]

    private static let months: [[String]] = [
        ["january", "jan", "januar", "janvier", "enero", "janeiro"], ["february", "feb", "februar", "février", "févr", "febrero", "fevereiro"],
        ["march", "mar", "märz", "mars", "marzo", "março"], ["april", "apr", "avril", "abril"], ["may", "mai", "mayo", "maio"],
        ["june", "jun", "juni", "juin", "junio", "junho"], ["july", "jul", "juli", "juillet", "julio", "julho"],
        ["august", "aug", "août", "agosto"], ["september", "sep", "sept", "septembre", "septiembre", "setembro"],
        ["october", "oct", "oktober", "okt", "octobre", "octubre", "outubro"], ["november", "nov", "novembre", "noviembre", "novembro"],
        ["december", "dec", "dezember", "dez", "décembre", "déc", "diciembre", "dezembro"],
    ]

    private static let halves: Set<String> = [
        "half", "halves", "halb", "halbe", "halben", "halber", "halbes", "anderthalb", "eineinhalb", "zweieinhalb", "demi", "demie",
        "moitié", "media", "medio", "mitad", "meia", "meio", "metade"
    ]

    private static let quarters: Set<String> = [
        "quarter", "quarters", "viertel", "dreiviertel", "viertelstunde", "quart", "quarts", "cuarto", "cuartos", "quarto", "quartos"
    ]

    /// The words that mean one of a unit without saying so ("next week"), with how many of the smaller one it has.
    private static let units: [(count: Int64, words: [String])] = [
        (60, ["hour", "hours", "stunde", "stunden", "heure", "heures", "hora", "horas", "minute", "小时", "钟头", "時間", "分钟"]),
        (24, ["day", "days", "tag", "tage", "tages", "jour", "jours", "journée", "día", "días", "dia", "dias", "clock", "天", "日", "全天"]),
        (7, ["week", "weeks", "weekly", "woche", "wochen", "semaine", "semaines", "semana", "semanas", "周", "星期", "礼拜", "週"]),
        (14, ["weeks", "wochen", "semaines", "semanas", "两周", "两个星期", "二週間"]),
        (30, ["month", "monat", "mois", "mes", "mês", "月"]), (4, ["month", "monat", "mois", "mes", "mês", "月"]),
        (12, ["year", "jahr", "an", "année", "año", "ano", "年"]), (52, ["year", "jahr", "an", "année", "año", "ano", "年"]),
        (365, ["year", "jahr", "an", "année", "año", "ano", "年"]), (3, ["quarter", "quartal", "trimestre", "季度"]),
        (100, ["all", "completely", "fully", "entire", "whole", "full", "alle", "ganz", "ganze", "voll", "tous", "tout", "toute", "entier", "全部", "完全", "所有", "全"]),
        (50, ["half", "halb", "hälfte", "moitié", "mitad", "metade", "半", "一半"]), (2, ["两", "双", "俩", "倆"]), (12, ["正午", "中午"]), (0, ["午夜", "半夜", "零点"]),
    ]

    /// All the numbers of a text, for asking whether one is there.
    struct Lookup {
        private var values: Set<Int64> = []
        private let half: Bool
        private let quarter: Bool
        private let digits: String
        /// From one number to another ("101–103"), when there aren't many between them.
        private let ranges: [(from: Int64, to: Int64)]
        private let words: Set<String>
        private let all: String

        init(_ text: [Scalar]) {
            var found: Set<Int64> = []
            let numbers = SpokenNumbers.read(text, nil)
            for number in numbers {
                for reading in number.readings { found.formUnion(reading) }
            }
            ranges = Self.ranges(of: numbers, in: text)
            for language in SpokenNumbers.languages {
                for number in SpokenNumbers.read(text, language) where number.spoken {
                    for reading in number.readings { found.formUnion(reading) }
                }
            }
            var words: Set<String> = []
            var written = ""
            var i = 0
            while i < text.count {
                if SpokenNumbers.isDigit(text[i]) {
                    written.unicodeScalars.append(text[i])
                } else if SpokenNumbers.hanDigit(text[i]) >= 0, Self.isDigitBeside(text, i, -1) || Self.isDigitBeside(text, i, 1) {
                    // 一三八 零零一三: read out one by one, in groups or not.
                    written += String(SpokenNumbers.hanDigit(text[i]))
                }
                // 三成 is 30 %.
                if text[i] == "成", i > 0 {
                    let before = text[i - 1]
                    let tenths = SpokenNumbers.isDigit(before) ? Int64(before.value - 0x30) : SpokenNumbers.hanDigit(before)
                    if tenths > 0 { found.insert(tenths * 10 * unit) }
                }
                if SpokenNumbers.isLetter(text[i]) {
                    let start = i
                    while i + 1 < text.count, SpokenNumbers.isLetter(text[i + 1]) { i += 1 }
                    words.insert(SpokenNumbers.text(text, start, i + 1))
                }
                i += 1
            }
            for word in words {
                for value in SpokenNumbers.meanings[word] ?? [] { found.insert(value * unit) }
                for (month, names) in SpokenNumbers.months.enumerated() where names.contains(word) { found.insert(Int64(month + 1) * unit) }
            }
            let whole = SpokenNumbers.text(text, 0, text.count)
            let half = !SpokenNumbers.halves.isDisjoint(with: words) || text.contains("半")
            let quarter = !SpokenNumbers.quarters.isDisjoint(with: words) || text.contains("刻")
            for (count, names) in SpokenNumbers.units {
                if names.contains(where: { Self.has($0, words, whole) }) { found.insert(count * unit) }
            }
            // "An hour and a half": the one goes without saying.
            if half { found.formUnion([unit, unit / 2, 30 * unit, 50 * unit, 6 * unit]) }
            if quarter {
                found.formUnion([unit / 4, 3 * unit / 4, 3 * unit, 4 * unit, 15 * unit, 25 * unit, 45 * unit, 75 * unit])
            }
            values = found
            digits = written
            self.words = words
            all = whole
            self.half = half
            self.quarter = quarter
        }

        private static func has(_ word: String, _ words: Set<String>, _ all: String) -> Bool {
            guard let first = word.unicodeScalars.first, SpokenNumbers.isCJK(first) else { return words.contains(word) }
            return all.contains(word)
        }

        private static func isDigitBeside(_ text: [Scalar], _ at: Int, _ step: Int) -> Bool {
            var i = at + step
            if i >= 0, i < text.count, SpokenNumbers.isSpace(text[i]) || text[i] == "-" { i += step }
            return i >= 0 && i < text.count && (SpokenNumbers.hanDigit(text[i]) >= 0 || SpokenNumbers.isDigit(text[i]))
        }

        private static func ranges(of numbers: [Number], in text: [Scalar]) -> [(from: Int64, to: Int64)] {
            let dashes: [Scalar] = ["-", "–", "—", "~"]
            var found: [(from: Int64, to: Int64)] = []
            for (one, other) in zip(numbers, numbers.dropFirst()) {
                let gap = other.start - one.end
                guard gap >= 1, gap <= 3, let from = SpokenNumbers.plain(one), let to = SpokenNumbers.plain(other),
                      to > from, to - from <= 20 else { continue }
                if text[one.end..<other.start].contains(where: { dashes.contains($0) }) {
                    found.append((from: from * unit, to: to * unit))
                }
            }
            return found
        }

        /// How many of one unit make another, so "90 minutes" is there in "1.5 hours".
        private static let ratios: [Int64] = [7, 12, 24, 60, 100, 1000]

        /// Whether `number` is in the text, in any way of writing it.
        func has(_ number: Number) -> Bool {
            for reading in number.readings {
                if reading.allSatisfy({ has($0) }) { return true }
                // "1h20" is 80 minutes.
                if reading.count == 2, reading[1] < 60 * unit, values.contains(reading[0] &* 60 &+ reading[1]) { return true }
            }
            return hasDigits(number.digits)
        }

        /// Whether `run`, four digits and more, is in the text one after another, however they're grouped.
        func hasDigits(_ run: String) -> Bool {
            guard run.count >= 4 else { return false }
            let bare = String(run.drop { $0 == "0" })
            return bare.isEmpty || digits.contains(bare)
        }

        func hasExactly(_ whole: Int64) -> Bool { values.contains(whole * unit) }

        /// Whether `whole` of a unit of `names` and `rest` of the smaller one are there; one may be "an hour".
        func hasParts(_ whole: Int64, _ rest: Int64, _ names: [String]) -> Bool {
            let isThere = values.contains(whole * unit) || (whole == 1 && names.contains { Self.has($0, words, all) })
            return isThere && (rest == 0 || has(rest * unit))
        }

        /// Whether `value`, in thousandths, is there in any way of writing it.
        func has(_ value: Int64) -> Bool {
            if values.contains(value) || ranges.contains(where: { value > $0.from && value < $0.to }) { return true }
            // "Half a million."
            if half, value >= 1000 * unit, values.contains(value &* 2) { return true }
            // "An hour and a half" is 1.5.
            if half, value % unit == unit / 2, values.contains(value - unit / 2) { return true }
            if quarter, value % unit % (unit / 4) == 0, values.contains(value - value % unit) { return true }
            if value % unit == 0, hasWhole(value) { return true }
            for ratio in Self.ratios {
                if values.contains(value &* ratio) { return true }
                guard value % ratio == 0 else { continue }
                if values.contains(value / ratio) { return true }
                if half, value / ratio % unit == unit / 2, values.contains(value / ratio - unit / 2) { return true }
            }
            return false
        }

        private func hasWhole(_ value: Int64) -> Bool {
            let whole = value / unit
            // The hour in the other clock, the year in the other length.
            if whole >= 0, whole <= 12, values.contains(value &+ 12 * unit) { return true }
            if whole >= 12, whole <= 24, values.contains(value - 12 * unit) { return true }
            // "Halb vier" is 3:30, "a quarter to four" 3:45.
            if whole >= 0, whole <= 24, half || quarter {
                if values.contains(value + unit) { return true }
                if whole >= 12, values.contains(value - 11 * unit) { return true }
            }
            if whole >= 0, whole < 100, values.contains(value &+ 2000 * unit) || values.contains(value &+ 1900 * unit) { return true }
            return whole >= 1900 && whole < 2100 && values.contains(whole % 100 * unit)
        }
    }
}
