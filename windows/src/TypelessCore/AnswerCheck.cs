using System.Globalization;
using System.Text;

namespace TypelessCore;

/// <summary>
/// Is this answer believable for this audio? Speech models answer wrongly in a few known ways: nothing at all for audible
/// speech, the vocabulary they were given as a hint instead of what was said, and on noise the credits of the videos they
/// learned from. Each rule needs the audio's word as well as the text's, since losing words that were said is far worse
/// than letting a wrong one through. The same on macOS; both run <c>testdata/answer-check-cases.json</c>.
/// </summary>
internal static class AnswerCheck
{
    /// <summary>How much of a chunk (as it was recorded, its silence included) is speech, counted in 30 ms frames.</summary>
    /// <param name="SpeechSeconds">
    /// Surely speech: frames over the speech threshold and over twice the room's noise. Enough of it and a blank answer is
    /// wrong.
    /// </param>
    /// <param name="PossibleSeconds">Anything that could be speech, however soft. Too little of it and words can't have been said.</param>
    internal readonly record struct Evidence(double SpeechSeconds, double PossibleSeconds);

    /// <summary>A reason to ask for a chunk's text once more.</summary>
    internal enum Doubt
    {
        /// <summary>No text, though somebody spoke.</summary>
        Blank,
        /// <summary>Only the vocabulary's terms, in the order they were sent.</summary>
        HintEcho,
    }

    /// <summary>Speech from which on a blank answer is asked for again: shorter sounds are often a cough or a chair.</summary>
    internal const double AudibleSeconds = 1.0;
    /// <summary>A second answer this similar to the first confirms it.</summary>
    internal const double Agreement = 0.6;
    private const float SoftestSpeech = 0.002f;
    /// <summary>A room louder than this counts as possible speech as a whole: nothing is dropped there.</summary>
    private const float LoudestRoom = 0.012f;

    internal static Evidence EvidenceIn(ReadOnlySpan<short> samples)
    {
        var levels = VoiceActivity.FrameLevels(samples);
        var floor = VoiceActivity.Floor(levels);
        var speech = Math.Max(VoiceActivity.Threshold(levels), 2 * floor);
        var possible = Math.Min(Math.Max(SoftestSpeech, 1.5f * floor), LoudestRoom);
        double Over(float level) => (double)(levels.Count(l => l > level) * VoiceActivity.FrameSamples) / AudioFormat.SampleRate;
        return new Evidence(Over(speech), Over(possible));
    }

    internal static bool IsBlank(string text) => string.IsNullOrWhiteSpace(text);

    /// <summary>
    /// <paramref name="answer"/>, or "" when it's one of the texts models are known to make up (<see cref="IsKnownInvention"/>)
    /// and there isn't enough sound in the audio to have said it, however fast.
    /// </summary>
    internal static string WithoutInvention(string answer, Evidence evidence) =>
        IsKnownInvention(answer) && evidence.PossibleSeconds < LeastSecondsToSay(answer) ? "" : answer;

    /// <summary>
    /// Why <paramref name="answer"/> (as <see cref="WithoutInvention"/> leaves it) should be asked for once more.
    /// <paramref name="hints"/>: the terms that went with the request as a prompt.
    /// </summary>
    internal static Doubt? DoubtOf(string answer, IReadOnlyList<string> hints, Evidence evidence)
    {
        if (IsBlank(answer)) return evidence.SpeechSeconds >= AudibleSeconds ? Doubt.Blank : null;
        return IsHintEcho(answer, hints) ? Doubt.HintEcho : null;
    }

    /// <summary>
    /// Whether the second answer is the one to use. A list that was really said comes back about the same without the hints,
    /// and the first has its names right; nothing in place of it only counts when nothing was said.
    /// </summary>
    internal static bool TakesSecond(string second, string first, Doubt doubt, Evidence evidence)
    {
        if (doubt == Doubt.Blank) return !IsBlank(second);
        if (IsBlank(second)) return evidence.SpeechSeconds < AudibleSeconds;
        return PolishMetrics.Similarity(first, second) < Agreement;
    }

    // MARK: - The vocabulary as the answer

    /// <summary>
    /// Whether <paramref name="answer"/> is nothing but at least three of <paramref name="hints"/>, in their order (some may
    /// be missing), give or take a tenth of its letters.
    /// </summary>
    internal static bool IsHintEcho(string answer, IReadOnlyList<string> hints)
    {
        if (hints.Count < 3) return false;
        var text = Letters(answer);
        if (text.Length == 0) return false;
        var terms = hints.Select(Letters).ToList();
        int position = 0, next = 0, found = 0, others = 0;
        while (position < text.Length)
        {
            // The longest term that starts here, after the one before it.
            int best = -1, length = 0;
            for (var index = next; index < terms.Count; index++)
            {
                if (terms[index].Length <= length || !text.AsSpan(position).StartsWith(terms[index])) continue;
                best = index;
                length = terms[index].Length;
            }
            if (best >= 0)
            {
                found++;
                next = best + 1;
                position += length;
            }
            else
            {
                others++;
                position++;
            }
        }
        return found >= 3 && others * 10 <= text.Length;
    }

    // MARK: - Made-up texts

    /// <summary>
    /// Whether all of <paramref name="answer"/> is a text models make up on noise and silence: the sign-off of a video, or a
    /// subtitler's credit (collected in github.com/openai/whisper/discussions/928). A plain "Thank you" is one too, but
    /// people say it.
    /// </summary>
    internal static bool IsKnownInvention(string answer)
    {
        var text = Letters(answer);
        if (text.Length == 0) return false;
        if (text.Length <= 60 && text.AsSpan().IndexOf(Community) >= 0) return true;
        foreach (var credit in Credits)
        {
            if (text.AsSpan().StartsWith(credit) && text.Length - credit.Length <= 40) return true;
        }
        // A sign-off, or several, one after the other.
        var position = 0;
        while (position < text.Length)
        {
            var said = 0;
            foreach (var signOff in SignOffs)
            {
                if (!text.AsSpan(position).StartsWith(signOff)) continue;
                said = signOff.Length;
                break;
            }
            if (said == 0) return false;
            position += said;
        }
        return true;
    }

    /// <summary>The least time the sounds of <paramref name="text"/> take, said as fast as anybody can.</summary>
    internal static double LeastSecondsToSay(string text) => Letters(text).Sum(letter => letter switch
    {
        >= 0x3040 and <= 0x30FF => 0.05, // kana
        >= 0xAC00 and <= 0xD7A3 => 0.07, // hangul
        >= 0x3400 and <= 0x9FFF => 0.08, // ideographs
        _ => 0.03,
    });

    /// <summary>The letters and digits of <paramref name="text"/> in lower case: what two answers are compared by.</summary>
    private static int[] Letters(string text)
    {
        try { text = text.Normalize(NormalizationForm.FormC); }
        catch (ArgumentException) { } // half a surrogate pair: as it is
        return KeyFold.Lower(text).EnumerateRunes().Where(rune => Rune.GetUnicodeCategory(rune)
            is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
            or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber
            or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber).Select(rune => rune.Value).ToArray();
    }

    private static readonly int[] Community = Letters("Amara.org");

    /// <summary>The longest first, so that one isn't taken for the start of another.</summary>
    private static readonly int[][] SignOffs = new[]
    {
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
    }.Select(Letters).OrderByDescending(letters => letters.Length).ToArray();

    /// <summary>How a credit starts; a name or a company follows.</summary>
    private static readonly int[][] Credits = new[]
    {
        "Subtitles by", "Subtitles made by", "Subtitled by", "Captions by", "Captioned by", "Transcribed by", "Transcription by",
        "字幕由", "小编字幕由", "小編字幕由", "字幕by", "字幕志愿者", "字幕志願者", "字幕制作", "字幕製作",
        "한글자막 by", "자막 by", "자막 제공",
        "Untertitel von", "Untertitel der", "Untertitel im Auftrag", "Untertitelung", "Copyright WDR", "SWR 20",
        "Sous-titres réalisés", "Sous-titres par", "Sous-titrage", "par SousTitreur",
        "Subtítulos por", "Subtítulos realizados", "Subtítulos en español de",
        "Legendas pela", "Legendas por", "Transcrição e Legendas",
        "Субтитры сделал", "Субтитры делал", "Субтитры создавал", "Субтитры создал", "Субтитры подогнал", "Субтитры предоставил",
        "Редактор субтитров",
    }.Select(Letters).ToArray();
}
