using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace TypelessCore;

/// <summary>
/// A mode of the speaker's own (WO-124): a name, an instruction, a key held like Ask's (bound by its slot in Settings,
/// <see cref="ShortcutAction.CustomMode1"/> … <see cref="ShortcutAction.CustomMode6"/>) and on or off. Held, it records
/// what's said; let go of, the transcript and the instruction go to the clean-up model in one request
/// (<see cref="CustomModePrompt"/>), and the answer goes in at the cursor, as a dictation's text does. The same as the
/// macOS app's, checked by <c>testdata/custom-mode-cases.json</c>.
/// </summary>
/// <param name="Id">A UUID string, kept for the mode's life: its slot and its History entries name it.</param>
/// <param name="Instruction">The speaker's own text, sent with what they say. Never written to the log.</param>
/// <param name="Context">
/// What the mode's request takes as context (WO-152): the selected text or the clipboard, read as the speaker dictates;
/// null (as an older settings file has it) is nothing.
/// </param>
/// <param name="Model">
/// The model the mode's request asks the clean-up provider for (WO-161); null (as an older settings file has it) is the
/// clean-up's own model. Saved under "model" only when set.
/// </param>
/// <param name="ModelProvider">
/// The provider <paramref name="Model"/> was chosen from (WO-166, a <see cref="ProviderId"/>'s raw value): the mode asks for
/// its model only while that's the clean-up's provider (<see cref="CustomModes.Model"/>). Null with no model, and in a file
/// 3.21.0 wrote (see <see cref="CustomModes.WithModelProviders"/>). One this version doesn't know is kept as it is. Saved
/// under "modelProvider" only with a model.
/// </param>
/// <param name="Examples">
/// What teaches the mode besides its instruction (WO-195): up to <see cref="ModeExamples.Limit"/> pairs of what's said and
/// what's wanted; null (as an older settings file has it) is none. Saved under "examples" only when there are some. Never
/// logged.
/// </param>
/// <param name="Starter">
/// The ready-made mode it was made from (WO-223, a <see cref="CustomModes.Starter"/>'s ID), noted once its instruction is
/// changed: its page keeps that one's sample until there's an example. Null for any other; one this version doesn't know is kept.
/// </param>
public sealed record CustomMode(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("instruction")] string Instruction,
    [property: JsonPropertyName("isOn")] bool IsOn = true,
    [property: JsonPropertyName("context")] ModeContext? Context = null,
    [property: JsonPropertyName("model")] string? Model = null,
    [property: JsonPropertyName("modelProvider")] string? ModelProvider = null,
    [property: JsonPropertyName("examples")] ExampleList? Examples = null,
    [property: JsonPropertyName("starter")] string? Starter = null)
{
    /// <summary>A new mode, with a new ID.</summary>
    public static CustomMode New(string name, string instruction, bool isOn = true) => new(Guid.NewGuid().ToString().ToUpperInvariant(), name, instruction, isOn);
}

/// <summary>What a mode's request takes as context besides what's said (WO-152), saved under "context" as macOS saves it.</summary>
public enum ModeContext
{
    /// <summary>Nothing ("none" in a settings file; kept as null).</summary>
    None,
    /// <summary>The text selected in the window in front as the recording starts.</summary>
    Selection,
    /// <summary>The clipboard's plain text, read as the recording starts (WO-157).</summary>
    Clipboard,
}

/// <summary>A mode's context's names in a settings file, the same as on macOS.</summary>
public static class ModeContexts
{
    public static string RawValue(this ModeContext context) => context switch
    {
        ModeContext.Selection => "selection",
        ModeContext.Clipboard => "clipboard",
        _ => "none",
    };

    /// <summary>The context named <paramref name="raw"/>; null for none, and for a name a later version wrote that this one doesn't know.</summary>
    public static ModeContext? Parse(string? raw) => raw switch
    {
        "selection" => ModeContext.Selection,
        "clipboard" => ModeContext.Clipboard,
        _ => null,
    };
}

/// <summary>Why a name and instruction can't be a mode (see <see cref="CustomModes.Validate"/>).</summary>
public enum CustomModeProblem
{
    /// <summary>There are <see cref="CustomModes.Limit"/> modes already.</summary>
    Full,
    NoName,
    NameTooLong,
    /// <summary>Another mode has this name, whatever the case of its letters.</summary>
    Duplicate,
    NoInstruction,
    InstructionTooLong,
}

public static class CustomModes
{
    /// <summary>At most this many modes (one per key slot).</summary>
    public const int Limit = 6;
    /// <summary>A name's most characters, trimmed.</summary>
    public const int NameLimit = 24;
    /// <summary>An instruction's most characters, trimmed.</summary>
    public const int InstructionLimit = 1_500;
    /// <summary>The capsule's badge's most characters (<see cref="Badge"/>).</summary>
    public const int BadgeLimit = 14;
    /// <summary>The fewest characters a badge cut at a word keeps (<see cref="Badge"/>): a boundary before this isn't used.</summary>
    public const int BadgeWordMinimum = 6;
    /// <summary>
    /// A custom mode's History entry's mode: it counts as a dictation (<see cref="HistoryKinds.Of"/>), and is billed as a
    /// clean-up.
    /// </summary>
    public const string RecordMode = "custom";
    /// <summary>
    /// A transcribed file's transcript a mode runs on (WO-145) has at most this many tokens, by <see cref="TokenEstimate"/>
    /// (WO-149): one request on the whole of it, which many fast models' context windows still take. About 96,000 English
    /// characters (90 minutes of speech) or 24,000 Chinese ones.
    /// </summary>
    public const int FileTokenLimit = 24_000;
    /// <summary>
    /// <see cref="FileTokenLimit"/> as an approximate count of English characters (four a token). <see cref="FitsFile"/>
    /// goes by tokens, so a Chinese transcript's limit is a quarter of this.
    /// </summary>
    public const int FileTranscriptLimit = FileTokenLimit * 4;

    /// <summary>
    /// About how many tokens <paramref name="text"/> is (WO-149): a CJK character (an ideograph, kana, hangul or CJK
    /// punctuation, as <see cref="TranscriptJoiner.IsCJK"/> has them) is one; any other run of Unicode scalars between them
    /// is a quarter token a scalar, rounded up for the run. The same as macOS'.
    /// </summary>
    public static int TokenEstimate(string text)
    {
        var tokens = 0;
        var run = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (TranscriptJoiner.IsCJK(rune))
            {
                tokens += (run + 3) / 4 + 1;
                run = 0;
            }
            else
            {
                run++;
            }
        }
        return tokens + (run + 3) / 4;
    }

    /// <summary>
    /// Whether a mode can run on a transcribed file's <paramref name="transcript"/> (WO-145): one with some text, trimmed,
    /// and at most <see cref="FileTokenLimit"/> tokens by <see cref="TokenEstimate"/> (WO-149).
    /// </summary>
    public static bool FitsFile(string transcript)
    {
        var trimmed = transcript.Trim();
        return trimmed.Length > 0 && TokenEstimate(trimmed) <= FileTokenLimit;
    }

    /// <summary>Why a mode can't run on a file's transcript that's too long, as the menu says it, in the speaker's terms.</summary>
    public static string FileTooLong => L("这段转写太长，模式最多处理约 90 分钟的英语或 24,000 个汉字",
                                          "This transcript is too long for a mode (about 90 minutes of English or 24,000 Chinese characters at most)");

    /// <summary>
    /// A mode's whole request's cap, in seconds (WO-149): long enough for its longest answer
    /// (<see cref="CustomModePrompt.MaxTokens"/>) at 40 tokens a second, plus 30, and at most 300. Every mode's request has
    /// it, a dictation's included; for a short dictation it's more than the clean-up's own cap, never less.
    /// </summary>
    public static double TotalTimeout(string transcript) => Math.Min(300, 30 + CustomModePrompt.MaxTokens(transcript) / 40.0);

    /// <summary>
    /// A mode's request's first-token deadline, in seconds (WO-158): the clean-up's 10, plus a second for every whole 1,000
    /// tokens of <paramref name="transcript"/> (<see cref="TokenEstimate"/>, integer division), and at most 45. A long
    /// file's prompt can take a queued or reasoning model a while to start answering; a dictation under 1,000 tokens keeps
    /// exactly 10. <paramref name="ownModel"/> (WO-165): the mode's own model was chosen, and may think first, so it has
    /// <see cref="OwnModelFirstToken"/> at least.
    /// </summary>
    public static double FirstTokenTimeout(string transcript, bool ownModel = false)
    {
        double seconds = Math.Min(45, 10 + TokenEstimate(transcript) / 1_000);
        return ownModel ? Math.Max(OwnModelFirstToken, seconds) : seconds;
    }

    /// <summary>The least a mode's own model has until its first token, in seconds (WO-165).</summary>
    public const double OwnModelFirstToken = 20;

    /// <summary>
    /// How long a mode's request on <paramref name="transcript"/> runs alone before the backup joins it, in seconds
    /// (WO-165): the clean-up's 0.55 up to 1,000 tokens, then more, since a long prompt starts slowly at any provider, and
    /// at most 5. A mode whose own model applies has no such race (see <see cref="Run"/>).
    /// </summary>
    public static double HedgeDelay(string transcript) => HedgeDelay(TokenEstimate(transcript));

    /// <summary><see cref="HedgeDelay(string)"/> for a prompt of <paramref name="tokens"/> tokens.</summary>
    internal static double HedgeDelay(int tokens) =>
        Math.Min(5, HedgedPolish.DefaultHedgeDelay + Math.Max(0, tokens - 1_000) / PromptTokensPerSecond);

    /// <summary>
    /// How many tokens of a long prompt a provider reads in a second before its first token, for <see cref="HedgeDelay(string)"/>.
    /// An estimate (WO-165), not a measurement: only the 0.55 s was measured, on short prompts.
    /// </summary>
    internal const double PromptTokensPerSecond = 4_000;

    /// <summary>
    /// What a redo as the mode <paramref name="modeName"/> says when its answer can't go in (WO-149): on a file whose
    /// request timed out (<paramref name="timedOut"/>, WO-158), that it took too long and what to try, which is the mode's
    /// own model when that's the one asked (<paramref name="ownModel"/>, WO-168); on a file whose answer was cut off, that
    /// it was too long for one request and what works better; otherwise that it couldn't run.
    /// </summary>
    public static string RedoFailure(string modeName, bool isFile, PolishFallback? fallback, bool timedOut = false, bool ownModel = false) =>
        isFile && timedOut
            ? ownModel
                ? L($"“{modeName}”回答得太慢，请重试，或给它换一个更快的模型",
                    $"“{modeName}” took too long to answer — try again, or choose a faster model for it")
                : L($"“{modeName}”回答得太慢，请重试，或换一个更快的整理模型",
                    $"“{modeName}” took too long to answer — try again, or choose a faster clean-up model")
        : isFile && fallback == PolishFallback.Truncated
            ? L($"“{modeName}”的结果太长，一次请求写不完。长文件适合用做总结的模式",
                $"“{modeName}”'s answer was too long for one request — a mode that summarises works best on a long file")
            : L($"未能运行“{modeName}”，记录没有改动", $"Couldn't run “{modeName}” — the entry is unchanged");

    /// <summary>
    /// At most this many of a mode's requests start ahead of time in one dictation (WO-155): a mode's answer is long, and a
    /// provider bills what it streamed before a cancel, which the ledger never sees.
    /// </summary>
    public const int SpeculationLimit = 3;

    /// <summary>
    /// Whether a mode's request may start while the speaker pauses (WO-144): not while this month's spend is near the
    /// monthly limit or past it (<paramref name="spend"/>: the month's spend and the limit, null without one), as
    /// <see cref="EarlyPolish.Allowed"/>, nor once <paramref name="started"/> (this dictation's requests started ahead of
    /// time so far, WO-155) has reached <see cref="SpeculationLimit"/>, nor while the context the mode takes isn't in yet
    /// (<paramref name="contextReady"/>, WO-157: true for a mode with none and for the clipboard, read as the recording
    /// starts; for the selection, once its read has finished, with or without text).
    /// </summary>
    public static bool Speculates((double Spent, double Limit)? spend, int started = 0, bool contextReady = true) =>
        contextReady && started < SpeculationLimit
        && (spend is not { } month || SpendLimit.LevelOf(month.Spent, month.Limit) == SpendLimit.Level.None);

    /// <summary>Whether a History entry's mode is a custom mode's.</summary>
    public static bool IsCustom(string? mode) => mode == RecordMode;

    /// <summary>Its name, the same as on macOS.</summary>
    public static string RawValue(this CustomModeProblem problem) => problem switch
    {
        CustomModeProblem.Full => "full",
        CustomModeProblem.NoName => "noName",
        CustomModeProblem.NameTooLong => "nameTooLong",
        CustomModeProblem.Duplicate => "duplicate",
        CustomModeProblem.NoInstruction => "noInstruction",
        _ => "instructionTooLong",
    };

    /// <summary>What the editor says, in a line.</summary>
    public static string Message(this CustomModeProblem problem) => problem switch
    {
        CustomModeProblem.Full => L("已有 6 个模式，删掉一个才能再添加", "Delete one to add another"),
        CustomModeProblem.NoName => L("给这个模式起个名字", "Give the mode a name"),
        CustomModeProblem.NameTooLong => L("名字最多 24 个字", "A name has at most 24 characters"),
        CustomModeProblem.Duplicate => L("已经有同名的模式", "Another mode has this name"),
        CustomModeProblem.NoInstruction => L("写下这个模式要做什么", "Say what the mode does"),
        _ => L("说明最多 1,500 个字", "An instruction has at most 1,500 characters"),
    };

    /// <summary><paramref name="name"/> as it's kept: without white space at its ends.</summary>
    public static string TrimmedName(string name) => name.Trim();

    /// <summary><paramref name="instruction"/> as it's kept: without white space at its ends.</summary>
    public static string TrimmedInstruction(string instruction) => instruction.Trim();

    /// <summary>
    /// Why <paramref name="name"/> and <paramref name="instruction"/> can't be a mode beside <paramref name="existing"/>,
    /// or null when they can. <paramref name="editing"/>: the ID of the mode being changed, which is in
    /// <paramref name="existing"/> and neither fills the list nor clashes with itself; null for a new one.
    /// </summary>
    public static CustomModeProblem? Validate(string name, string instruction, IReadOnlyList<CustomMode> existing, string? editing = null)
    {
        var others = existing.Where(mode => mode.Id != editing).ToList();
        if (editing == null && others.Count >= Limit) return CustomModeProblem.Full;
        return NameProblem(name, others) ?? InstructionProblem(instruction);
    }

    /// <summary>Why <paramref name="name"/> can't be a mode's beside <paramref name="others"/>; null when it can.</summary>
    private static CustomModeProblem? NameProblem(string name, IReadOnlyList<CustomMode> others)
    {
        var trimmed = TrimmedName(name);
        if (trimmed.Length == 0) return CustomModeProblem.NoName;
        if (TextMetrics.CharacterCount(trimmed) > NameLimit) return CustomModeProblem.NameTooLong;
        var lowered = trimmed.ToLowerInvariant();
        if (others.Any(mode => TrimmedName(mode.Name).ToLowerInvariant() == lowered)) return CustomModeProblem.Duplicate;
        return null;
    }

    /// <summary>Why <paramref name="instruction"/> can't be a mode's; null when it can.</summary>
    private static CustomModeProblem? InstructionProblem(string instruction)
    {
        var text = TrimmedInstruction(instruction);
        if (text.Length == 0) return CustomModeProblem.NoInstruction;
        if (TextMetrics.CharacterCount(text) > InstructionLimit) return CustomModeProblem.InstructionTooLong;
        return null;
    }

    // MARK: - An editor's fields (WO-177)

    /// <summary>What the fields of a mode's editor come to: the mode to keep, and why a field isn't in it.</summary>
    /// <param name="Mode">The mode with every field that's valid now, trimmed, and its own value for one that isn't.</param>
    /// <param name="NameProblem">Why the name typed isn't kept; null when it is.</param>
    /// <param name="InstructionProblem">Why the instruction typed isn't kept; null when it is.</param>
    public sealed record Edit(CustomMode Mode, CustomModeProblem? NameProblem, CustomModeProblem? InstructionProblem);

    /// <summary>
    /// <paramref name="mode"/>, one of <paramref name="existing"/>, with the <paramref name="name"/> and
    /// <paramref name="instruction"/> typed in its editor, each by itself: a name another mode has doesn't keep the
    /// instruction from being saved, nor the other way round. The same as macOS'.
    /// </summary>
    public static Edit Edited(CustomMode mode, string name, string instruction, IReadOnlyList<CustomMode> existing)
    {
        var nameProblem = NameProblem(name, existing.Where(other => other.Id != mode.Id).ToList());
        var instructionProblem = InstructionProblem(instruction);
        var kept = instructionProblem is null ? TrimmedInstruction(instruction) : mode.Instruction;
        // The ready-made mode it was, while its instruction still says so (WO-223).
        var starter = kept == mode.Instruction || KeptStarter(mode.Starter) is not null ? mode.Starter
            : Starters.FirstOrDefault(made => made.Instruction == TrimmedInstruction(mode.Instruction))?.Id;
        return new Edit(mode with
        {
            Name = nameProblem is null ? TrimmedName(name) : mode.Name,
            Instruction = kept,
            Starter = starter,
        }, nameProblem, instructionProblem);
    }

    /// <summary>
    /// The capsule's badge for a mode named <paramref name="name"/>, as Translate's "→ EN" is: the name, capped at
    /// <see cref="BadgeLimit"/> characters with "…" (Chinese, Japanese and Korean characters count one each). A cut keeps
    /// whole words (WO-134): it's at the last space that leaves at least <see cref="BadgeWordMinimum"/> characters, or
    /// failing one, the last such hyphen, so "Förmliche E-Mail-Antwort" is "Förmliche…". A name with neither (CJK, one
    /// long word) is cut at a character.
    /// </summary>
    public static string Badge(string name)
    {
        var trimmed = TrimmedName(name);
        var info = new System.Globalization.StringInfo(trimmed);
        if (info.LengthInTextElements <= BadgeLimit) return trimmed;
        // The most characters kept before "…"; a boundary at this index (just past them) counts too.
        const int room = BadgeLimit - 1;
        foreach (var boundary in new[] { " ", "-" })
        {
            for (var cut = room; cut >= BadgeWordMinimum; cut--)
            {
                if (info.SubstringByTextElements(cut, 1) != boundary) continue;
                var kept = info.SubstringByTextElements(0, cut).Trim();
                if (new System.Globalization.StringInfo(kept).LengthInTextElements >= BadgeWordMinimum) return kept + "…";
                break;
            }
        }
        return info.SubstringByTextElements(0, room).TrimEnd() + "…";
    }

    /// <summary>The lowest slot (1 to <see cref="Limit"/>) no mode is bound to in <paramref name="slots"/>; null when all are.</summary>
    public static int? FreeSlot(IReadOnlyDictionary<int, string> slots)
    {
        for (var slot = 1; slot <= Limit; slot++)
        {
            if (!slots.ContainsKey(slot)) return slot;
        }
        return null;
    }

    /// <summary>
    /// The modes of a list read from Settings or a settings file, in order: those that make a mode (each checked as
    /// <see cref="Validate"/> would, against the ones kept before it), at most <see cref="Limit"/>; and how many were left
    /// out.
    /// </summary>
    public static (List<CustomMode> Modes, int Dropped) Kept(IReadOnlyList<CustomMode> modes)
    {
        var kept = new List<CustomMode>();
        foreach (var mode in modes)
        {
            if (kept.Any(other => other.Id == mode.Id) || Validate(mode.Name, mode.Instruction, kept) != null) continue;
            kept.Add(Tidied(mode));
        }
        return (kept, modes.Count - kept.Count);
    }

    /// <summary>A mode's model as it's kept (WO-161): trimmed, and null when that leaves nothing (the clean-up's own model).</summary>
    public static string? KeptModel(string? model) => model?.Trim() is { Length: > 0 } trimmed ? trimmed : null;

    /// <summary>
    /// The provider kept with a mode's <paramref name="model"/> (WO-166): <paramref name="provider"/> as it is, one this
    /// version doesn't know included, and null for a blank one or without a model.
    /// </summary>
    public static string? KeptModelProvider(string? provider, string? model) =>
        KeptModel(model) is null || string.IsNullOrWhiteSpace(provider) ? null : provider;

    /// <summary>
    /// <paramref name="mode"/> as it's kept: its texts trimmed, and "none" for its context, a blank model, a provider without
    /// a model and empty examples as null.
    /// </summary>
    public static CustomMode Tidied(CustomMode mode) => mode with
    {
        Name = TrimmedName(mode.Name),
        Instruction = TrimmedInstruction(mode.Instruction),
        Context = mode.Context == ModeContext.None ? null : mode.Context,
        Model = KeptModel(mode.Model),
        ModelProvider = KeptModelProvider(mode.ModelProvider, mode.Model),
        Examples = ModeExamples.KeptList(mode.Examples),
        Starter = KeptStarter(mode.Starter),
    };

    /// <summary>The ready-made mode kept with a mode (WO-223): null for a blank one.</summary>
    public static string? KeptStarter(string? starter) => KeptModel(starter);

    // MARK: - A mode's own model and its provider (WO-166)

    /// <summary>
    /// The model <paramref name="mode"/>'s requests ask for instead of the clean-up's, with <paramref name="provider"/> as
    /// the clean-up's: its own, when it was chosen from that provider; null when it has none, or when its model is another
    /// provider's (kept, so switching back brings it back). One with no provider stored is taken as
    /// <paramref name="provider"/>'s, as <see cref="WithModelProviders"/> makes it. macOS' <c>model(of:provider:)</c>.
    /// </summary>
    public static string? Model(CustomMode mode, ProviderId provider) =>
        KeptModel(mode.Model) is not { } model ? null
        : KeptModelProvider(mode.ModelProvider, model) is { } own && own != provider.RawValue() ? null
        : model;

    /// <summary><paramref name="mode"/> with <paramref name="model"/> chosen for it from <paramref name="provider"/>'s models; null: the clean-up's, and no provider.</summary>
    public static CustomMode Choosing(string? model, ProviderId provider, CustomMode mode)
    {
        var chosen = KeptModel(model);
        return mode with { Model = chosen, ModelProvider = chosen is null ? null : provider.RawValue() };
    }

    /// <summary>
    /// <paramref name="mode"/> as Settings keeps it in place of <paramref name="was"/> (WO-166), tidied: a model that was
    /// changed without its provider was chosen from <paramref name="provider"/>, the clean-up's now.
    /// </summary>
    public static CustomMode Updated(CustomMode mode, CustomMode was, ProviderId provider)
    {
        var kept = Tidied(mode);
        var unnamed = kept.ModelProvider is null || (kept.Model != was.Model && kept.ModelProvider == was.ModelProvider);
        return kept.Model != null && unnamed ? Choosing(kept.Model, provider, kept) : kept;
    }

    /// <summary>
    /// <paramref name="modes"/>, read from Settings or an imported file, with every model that has no provider (3.21.0 wrote
    /// none) taken as <paramref name="provider"/>'s: the clean-up's as they're read (WO-166).
    /// </summary>
    public static List<CustomMode> WithModelProviders(IEnumerable<CustomMode> modes, ProviderId provider) =>
        modes.Select(mode => KeptModel(mode.Model) is { } model && KeptModelProvider(mode.ModelProvider, model) is null
                         ? Choosing(model, provider, mode)
                         : mode).ToList();

    /// <summary>
    /// The modes in <paramref name="array"/> (a JSON array, as <see cref="Encode"/> writes it), as <see cref="Kept"/> takes
    /// them; an entry this version can't read is left out too.
    /// </summary>
    public static (List<CustomMode> Modes, int Dropped) Decode(JsonNode? array)
    {
        if (array is not JsonArray entries) return ([], 0);
        var modes = new List<CustomMode>();
        var unreadable = 0;
        foreach (var entry in entries)
        {
            if (entry is JsonObject item && item["id"]?.GetValueKind() == JsonValueKind.String
                && item["name"]?.GetValueKind() == JsonValueKind.String && item["instruction"]?.GetValueKind() == JsonValueKind.String
                && item["isOn"]?.GetValueKind() is JsonValueKind.True or JsonValueKind.False)
            {
                // WO-152: its context, when it has one this version knows.
                var context = item["context"]?.GetValueKind() == JsonValueKind.String ? ModeContexts.Parse((string)item["context"]!) : null;
                // WO-161: its model; one that isn't a string, or is blank, is none (the clean-up's).
                var model = item["model"]?.GetValueKind() == JsonValueKind.String ? KeptModel((string)item["model"]!) : null;
                // WO-166: likewise its provider, and none without a model.
                var provider = item["modelProvider"]?.GetValueKind() == JsonValueKind.String ? (string)item["modelProvider"]! : null;
                modes.Add(new CustomMode((string)item["id"]!, (string)item["name"]!, (string)item["instruction"]!, (bool)item["isOn"]!, context, model,
                                         KeptModelProvider(provider, model), ModeExamples.Decode(item["examples"]),
                                         // WO-223: likewise.
                                         item["starter"]?.GetValueKind() == JsonValueKind.String ? KeptStarter((string)item["starter"]!) : null));
            }
            else
            {
                unreadable++;
            }
        }
        var (kept, dropped) = Kept(modes);
        return (kept, dropped + unreadable);
    }

    /// <summary><paramref name="modes"/> as Settings and the settings file keep them: a JSON array.</summary>
    public static JsonArray Encode(IEnumerable<CustomMode> modes) =>
        new(modes.Select(mode =>
        {
            var item = new JsonObject();
            // WO-152: only when it has one, so a mode without is saved as 3.20.0 saved it; in key order, as macOS.
            if (mode.Context is { } context && context != ModeContext.None) item["context"] = context.RawValue();
            // WO-195: likewise.
            if (ModeExamples.Encode(mode.Examples) is { } examples) item["examples"] = examples;
            item["id"] = mode.Id;
            item["instruction"] = mode.Instruction;
            item["isOn"] = mode.IsOn;
            // WO-161: likewise only when it has one.
            if (KeptModel(mode.Model) is { } model) item["model"] = model;
            // WO-166: and its provider, only with one.
            if (KeptModelProvider(mode.ModelProvider, mode.Model) is { } provider) item["modelProvider"] = provider;
            item["name"] = mode.Name;
            // WO-223: likewise.
            if (KeptStarter(mode.Starter) is { } starter) item["starter"] = starter;
            return (JsonNode)item;
        }).ToArray());

    /// <summary>The slots (1 to <see cref="Limit"/>) of <paramref name="slots"/> that name one of <paramref name="modes"/>: a slot whose mode is gone is free.</summary>
    public static Dictionary<int, string> BoundSlots(IReadOnlyDictionary<int, string> slots, IReadOnlyList<CustomMode> modes) =>
        slots.Where(pair => pair.Key >= 1 && pair.Key <= Limit && modes.Any(mode => mode.Id == pair.Value))
             .ToDictionary(pair => pair.Key, pair => pair.Value);

    // MARK: - Starters

    /// <summary>A ready-made mode, offered in the editor (WO-125); none is made by default.</summary>
    /// <param name="Id">What it's called in a mode made from it (<see cref="CustomMode.Starter"/>), the same in every language and on macOS. Never changed.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="Instruction">What it asks for.</param>
    /// <param name="Line">
    /// What it makes, in a few words (WO-202): the line under its name where it's offered, at most 40 characters in English and
    /// one line in every language.
    /// </param>
    /// <param name="Said">A sentence said (WO-201), for the top of its page.</param>
    /// <param name="Wanted">What the mode makes of it: made up, never a model's output.</param>
    public sealed record Starter(string Id, string Name, string Instruction, string Line = "", string Said = "", string Wanted = "");

    /// <summary>The ready-made modes, in the app's language.</summary>
    public static IReadOnlyList<Starter> Starters =>
    [
        new("email", L("邮件回复", "Email reply"),
            L("把我说的话写成一封回复邮件：称呼、简短的段落和落款。保留我的要点和顺序，语气友好而专业。",
              "Turn what I said into a reply email: a greeting, short paragraphs and a sign-off. Keep my points in their order, in a friendly, professional tone."),
            L("称呼、简短段落、落款", "Greeting, short paragraphs, sign-off"),
            L("跟小林说谢谢初稿，我周五前给意见", "tell Dana thanks for the draft, comments by Friday"),
            L("小林，你好：\n谢谢你的初稿，我会在周五前给你意见。\n祝好",
              "Hi Dana,\nThanks for the draft. You'll get my comments by Friday.\nBest, Sam")),
        new("bullets", L("要点笔记", "Bullet notes"),
            L("把我说的话整理成简短的要点：每行一条，以“- ”开头。去掉口头语，保留每个事实、名字和数字。",
              "Turn what I said into short bullet points, one a line, each starting with “- ”. Drop the filler; keep every fact, name and number."),
            L("每行一条简短要点", "One short point a line"),
            L("就是先订会议室，再要两份报价，然后把议程发出去", "so book the room, get two quotes and send the agenda"),
            L("- 订会议室\n- 要两份报价\n- 发议程",
              "- Book the room\n- Get two quotes\n- Send the agenda")),
        new("meeting", L("会议纪要", "Meeting notes"),
            L("把我说的话整理成会议纪要，分四部分：摘要、决定（只写已经定下来的）、讨论（提到但还没定的）、待办（谁做什么、什么时候，按我说的写）。没有内容的部分就不写。",
              "Turn what I said into meeting notes in four parts: Summary, Decisions (only what was decided), Discussed (what was brought up but not decided) and Action items (who does what, by when, as I said it). Leave out a part with nothing in it."),
            L("决定、讨论、待办", "Decisions, discussion, action items"),
            L("周五发布，也说到要多找几个人试用，不过还没定", "we ship on Friday, more testers came up but we left it open"),
            L("决定：周五发布\n讨论：多找几个人试用，还没定",
              "Decisions: ship on Friday\nDiscussed: more testers, still open")),
        new("formal", L("更正式", "More formal"),
            L("把我说的话改写得更正式、更礼貌，像写给客户或上级。保留意思和每个细节。",
              "Rewrite what I said in a more formal, polite register, as for a client or a manager. Keep the meaning and every detail."),
            L("更礼貌，适合客户或上级", "Polite, for a client or manager"),
            L("把数据发我一下，今天要用", "can you send me the numbers, I need them today"),
            L("麻烦您把数据发给我，我今天需要用到。",
              "Could you please send me the figures? I need them today.")),
        new("prompt", L("给 AI 的提示词", "Prompt for an AI"),
            L("把我说的话整理成给 AI 助手的清晰提示词：先写目标，再写背景、限制和想要的结果形式。不要回答它。",
              "Turn what I said into a clear prompt for an AI assistant: the goal first, then the context, the constraints and the form of the result I want. Don't answer it."),
            L("目标、背景、限制、结果形式", "Goal, context, limits, result"),
            L("帮我排一周的菜单，两个人吃，不要肉，做成表格", "a weekly meal plan for two, no meat, as a table please"),
            L("目标：一周的菜单\n限制：两个人，不要肉\n结果：一张表格",
              "Goal: a meal plan for one week\nLimits: two people, no meat\nResult: a table")),
        new("commit", L("提交说明", "Commit message"),
            L("把我说的话写成 Git 提交说明：第一行是 72 个字符以内的祈使句摘要，空一行，再简短写出改了什么、为什么。",
              "Turn what I said into a Git commit message: a summary line of at most 72 characters in the imperative, a blank line, then a short body on what changed and why."),
            L("一行摘要，再写改动和原因", "Short summary, then what and why"),
            L("空列表导出时会崩，我改成先检查一下", "export crashed on empty lists, so I check for that first now"),
            L("修复空列表导出时的崩溃\n\n导出前先检查列表是否为空。",
              "Fix export crash on empty lists\n\nCheck for an empty list before exporting.")),
    ];

    // MARK: - Running a mode

    /// <summary>
    /// <paramref name="route"/> as a mode's request goes (WO-144): with the mode's <paramref name="instruction"/>. The
    /// request started while the speaker pauses, the one sent at release and a redo's all go through here, so a request
    /// taken over at release is the one release would have sent. <paramref name="appPreferences"/> are the profile's own
    /// preferences for the app it's spoken in (WO-141, "" for none), sent after the instruction as data.
    /// </summary>
    /// <remarks><paramref name="context"/>: the text the mode takes as context (WO-152: the selection or the clipboard, ""
    /// for none), sent after the instruction and the app's preferences as data. <paramref name="model"/>: the mode's own
    /// model (WO-161), asked for instead of the route's; null (or blank) keeps the route's. <paramref name="aboutMe"/>: who is
    /// speaking (WO-186), as data too, and <paramref name="examples"/> the mode's (WO-195).</remarks>
    public static PolishRoute Route(PolishRoute route, string instruction, string appPreferences = "", string context = "",
                                    string? model = null, AboutMe? aboutMe = null, ExampleList? examples = null)
    {
        var options = route.Options with
        {
            CustomInstruction = instruction,
            CustomAppPreferences = string.IsNullOrEmpty(appPreferences) ? null : appPreferences,
            CustomContext = string.IsNullOrEmpty(context) ? null : context,
            AboutMe = aboutMe,
            CustomExamples = examples,
        };
        var own = KeptModel(model);
        options = options with { CustomOwnModel = own != null };
        if (own != null && own != options.Model)
        {
            // The route's OpenRouter metadata and host were for its own model: the session builds the mode's route with the
            // mode's model (and its own), so here they're only dropped.
            options = options with { Model = own, ModelInfo = null, Host = null };
        }
        return route with { Options = options };
    }

    /// <summary>
    /// The clean-up's <paramref name="primary"/> route and its <paramref name="backup"/> as <paramref name="mode"/>'s
    /// request goes by them (WO-161): both with the instruction, its examples, the app's preferences, the context and who is speaking (<see cref="Route"/>);
    /// the primary asks for the mode's own model when it has one from the primary's provider (WO-166, <see cref="Model"/>),
    /// and the backup keeps the backup's model.
    /// </summary>
    public static (PolishRoute Primary, PolishRoute? Backup) Routes(PolishRoute primary, PolishRoute? backup, CustomMode mode,
                                                                    string appPreferences = "", string context = "",
                                                                    AboutMe? aboutMe = null) =>
        (Route(primary, mode.Instruction, appPreferences, context, Model(mode, primary.Client.Endpoint.Id), aboutMe, mode.Examples),
         backup is null ? null : Route(backup, mode.Instruction, appPreferences, context, aboutMe: aboutMe, examples: mode.Examples));

    /// <summary>
    /// The text <paramref name="mode"/>'s request takes as context (WO-152): the selection read as its recording started,
    /// or the clipboard's text, whichever source the mode has turned on, capped (<see cref="CappedContext"/>); "" when it
    /// has none, or when what it reads was missing or empty (the mode runs all the same). A source the mode doesn't have
    /// is never used.
    /// </summary>
    public static string ContextText(CustomMode mode, string? selection, string? clipboard) => mode.Context switch
    {
        ModeContext.Selection => CappedContext(selection ?? ""),
        ModeContext.Clipboard => CappedContext(clipboard ?? ""),
        _ => "",
    };

    /// <summary>A mode's context's most characters (WO-152): a longer one keeps its head, with "…".</summary>
    public const int ContextLimit = 8_000;

    /// <summary>
    /// <paramref name="text"/> as a mode's context goes (WO-152): trimmed, and past <see cref="ContextLimit"/> characters
    /// (text elements, as macOS counts them) its head, trimmed, with "…". "" when there's nothing in it. Capping it again
    /// changes nothing.
    /// </summary>
    public static string CappedContext(string text)
    {
        var trimmed = text.Trim();
        var info = new System.Globalization.StringInfo(trimmed);
        if (info.LengthInTextElements <= ContextLimit) return trimmed;
        return info.SubstringByTextElements(0, ContextLimit).TrimEnd() + "…";
    }

    /// <summary>
    /// Why a mode's answer can't go in: none came back, or it was cut off. Anything else is the speaker's to judge: the
    /// instruction may restructure, summarise or translate, so the clean-up's guards don't apply.
    /// </summary>
    public static PolishFallback? Fallback(PolishResult result)
    {
        if (result.Text.Trim().Length == 0) return PolishFallback.Failed;
        return result.Truncated ? PolishFallback.Truncated : null;
    }

    /// <summary>
    /// The answer to <paramref name="transcript"/> with the routes' instruction (their options'
    /// <see cref="PolishOptions.CustomInstruction"/>, which must be set): one request on the whole transcript, never in
    /// parts (the instruction may restructure it), hedged between the routes (after <see cref="HedgeDelay(string)"/>) and
    /// sent a second time after a transient failure, as a clean-up is. The mode's own model
    /// (<see cref="PolishOptions.CustomOwnModel"/>) isn't raced: the speaker chose it, and it may think first, so the backup
    /// only answers once it has failed (WO-165). The result has one part; its text is empty and its fallback says why when
    /// the answer can't go in. Throws when no answer came back.
    /// </summary>
    /// <param name="deadline">The first-token deadline, for a test; <see cref="FirstTokenTimeout"/>'s otherwise.</param>
    /// <param name="meter">Told what each request is billed at, for a run that's stopped (WO-167).</param>
    public static async Task<SegmentedPolishResult> Run(string transcript, PolishRoute primary, PolishRoute? backup,
                                                        Action<string>? onPartial = null, CancellationToken cancellationToken = default,
                                                        double? deadline = null, RequestMeter? meter = null,
                                                        IEnumerable<string>? starred = null)
    {
        var clock = Stopwatch.StartNew();
        var policy = new RetryPolicy(MaxAttempts: 2, RetriesTimeouts: false, LongestWait: RetryPolicy.CleanUpLongestWait);
        HedgedPolishResult answer;
        try
        {
            // WO-149: its own cap, by the answer it may write; WO-158: its own first-token deadline, by its prompt.
            var total = TotalTimeout(transcript);
            var ownModel = primary.Options.CustomOwnModel;
            var firstToken = deadline ?? FirstTokenTimeout(transcript, ownModel);
            double? delay = ownModel ? null : HedgeDelay(transcript);
            answer = await policy.Run((_, ct) => HedgedPolish.Run(transcript, primary, backup, delay, ct, onPartial, totalTimeout: total,
                                                                  firstTokenTimeout: firstToken, meter: meter),
                                      cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            throw ApiException.From(error);
        }
        if (cancellationToken.IsCancellationRequested) throw ApiException.Cancelled();
        var unusable = Fallback(answer.Result);
        var (text, found) = unusable == null ? ModeAnswerCheck.Checked(answer.Result.Text, transcript, primary.Options, starred) : ("", null);
        if (text.Length == 0) unusable ??= PolishFallback.Failed;
        var part = new SegmentedPolishResult.Part(transcript, answer, unusable, null);
        return new SegmentedPolishResult(text, [part], answer.FirstTokenSeconds, clock.Elapsed.TotalSeconds) { Fault = found?.Fault, Missing = found?.Missing };
    }
}

/// <summary>
/// What was typed in the modes' editors and couldn't be kept (WO-177), by mode, for as long as the app runs: coming back to
/// an editor shows it again, with its reason. In memory only; never saved, never logged. UI thread only. As macOS'.
/// </summary>
public sealed class ModeDrafts
{
    /// <summary>The fields of one mode's editor that aren't valid, as they were typed; null for one that was kept.</summary>
    public sealed record Draft(string? Name, string? Instruction);

    private readonly Dictionary<string, Draft> _drafts = [];

    /// <summary>What's waiting for the mode <paramref name="id"/>; null when all of it was kept.</summary>
    public Draft? Of(string id) => _drafts.GetValueOrDefault(id);

    /// <summary>Keeps the <paramref name="name"/> and <paramref name="instruction"/> typed where <paramref name="edit"/> says they aren't valid, and forgets what's valid now.</summary>
    public void Note(CustomModes.Edit edit, string name, string instruction)
    {
        var draft = new Draft(edit.NameProblem is null ? null : name, edit.InstructionProblem is null ? null : instruction);
        if (draft is { Name: null, Instruction: null }) _drafts.Remove(edit.Mode.Id);
        else _drafts[edit.Mode.Id] = draft;
    }

    /// <summary>What the page says once when <paramref name="mode"/>'s editor is left with a field that couldn't be kept; null without one.</summary>
    public string? KeptLine(CustomMode mode)
    {
        if (Of(mode.Id) is not { } draft) return null;
        if (draft.Name is null) return L("指令没有改动", "Instruction kept as it was");
        return draft.Instruction is null
            ? L($"名称仍为“{mode.Name}”", $"Name kept as “{mode.Name}”")
            : L($"名称仍为“{mode.Name}”，指令没有改动", $"Name kept as “{mode.Name}”, instruction as it was");
    }
}

/// <summary>
/// Which modes have said that the backup answered for their own model (WO-165): once each for as long as the app runs, so an
/// outage doesn't say it at every dictation. UI thread only. As macOS'.
/// </summary>
public sealed class ModeBackupNotices
{
    private readonly HashSet<string> _told = [];

    /// <summary>
    /// The notice for <paramref name="mode"/>'s <paramref name="answer"/>, with <paramref name="provider"/> as the
    /// clean-up's: null when the mode has no model of its own there, when that model answered (the backup may be the same
    /// one), and once it has been said for this mode.
    /// </summary>
    public string? Notice(CustomMode mode, ProviderId provider, SegmentedPolishResult answer)
    {
        if (CustomModes.Model(mode, provider) is not { } own || answer.Answers.FirstOrDefault(a => a.UsedBackup) is not { } backup
            || (backup.Provider == provider && backup.Model == own) || !_told.Add(mode.Id)) return null;
        return L($"“{mode.Name}”用了备用模型：它自己的模型没有回答",
                 $"“{mode.Name}” ran on the backup model: its own didn't answer");
    }
}

/// <summary>What became of a mode's request started while the speaker paused, as release finds it (WO-148, <see cref="ModeSpeculation.Adopts"/>). As macOS'.</summary>
public enum SpeculationState
{
    /// <summary>Still out.</summary>
    Running,
    /// <summary>An answer came back, usable or not.</summary>
    Answered,
    /// <summary>It threw an error (a timeout, a 429, a dropped connection): not a cancel.</summary>
    Errored,
    /// <summary>It was cancelled.</summary>
    Cancelled,
}

/// <summary>
/// A mode's request started while the speaker paused (WO-144), or the one the dictation would send at release: what it
/// runs on and with. <see cref="Reuses"/> says whether release takes the one started over or drops it. As macOS'.
/// </summary>
/// <param name="Transcript">The laid-out transcript, line breaks said at its ends included (<see cref="SpokenLayout.LaidOut.Text"/>).</param>
/// <param name="ModeId">The mode's ID; null when no mode runs.</param>
/// <param name="Instruction">The mode's instruction as it's sent. Compared, never logged.</param>
/// <param name="Translation">The translation chord's language (<see cref="TranslationTarget.Id"/>) when one took the recording from the mode; null otherwise.</param>
/// <param name="Context">The context it's sent with (WO-152: the selection or the clipboard, capped; "" for none). Compared, never logged.</param>
/// <param name="Model">The mode's own model where it applies (WO-161, WO-166: <see cref="CustomModes.Model"/>); "" for the clean-up's.</param>
/// <param name="AboutMe">Who is speaking, as it's sent (WO-186); null is as good as empty. Compared, never logged.</param>
/// <param name="Examples">The mode's examples (WO-195), compared as they're sent (<see cref="ModeExamples.Sent"/>); never logged.</param>
public sealed record ModeSpeculation(string Transcript, string? ModeId, string Instruction, string? Translation = null, string Context = "",
                                     string Model = "", AboutMe? AboutMe = null, ExampleList? Examples = null)
{
    /// <summary>
    /// Whether release takes over the request <paramref name="speculated"/> started: the same mode, with the same
    /// instruction, context (a selection read only after the pause drops it, WO-152), model (WO-161), About me (WO-186)
    /// and examples (WO-195), on the same transcript (ordinal), and no translation chord on either. Otherwise it's dropped (and billed, if in).
    /// </summary>
    public static bool Reuses(ModeSpeculation speculated, ModeSpeculation released) =>
        speculated.ModeId is { Length: > 0 } id && id == released.ModeId
        && speculated.Translation == null && released.Translation == null
        && string.Equals(speculated.Transcript, released.Transcript, StringComparison.Ordinal)
        && string.Equals(speculated.Instruction, released.Instruction, StringComparison.Ordinal)
        && string.Equals(speculated.Context, released.Context, StringComparison.Ordinal)
        && string.Equals(speculated.Model, released.Model, StringComparison.Ordinal)
        && (speculated.AboutMe ?? TypelessCore.AboutMe.Empty) == (released.AboutMe ?? TypelessCore.AboutMe.Empty)
        && ModeExamples.Sent(speculated.Examples).Equals(ModeExamples.Sent(released.Examples));

    /// <summary>
    /// Whether release takes over the request <paramref name="speculated"/> started, in <paramref name="state"/> (WO-148):
    /// when it <see cref="Reuses"/> it and the request is still out or has answered (usable or not: the same request would
    /// most likely answer the same). One that threw an error (a first-token timeout, a 429) is dropped, with nothing to
    /// bill, and the mode is sent again; so is one that was cancelled.
    /// </summary>
    public static bool Adopts(ModeSpeculation speculated, ModeSpeculation released, SpeculationState state) =>
        (state is SpeculationState.Running or SpeculationState.Answered) && Reuses(speculated, released);

    /// <summary>
    /// The state of a mode's request started ahead of time, from its task (WO-148): answered once it has a result, errored
    /// when it threw anything but a cancel, cancelled when it was cancelled (or threw a cancel), running otherwise.
    /// </summary>
    public static SpeculationState StateOf(Task task)
    {
        if (task.IsCompletedSuccessfully) return SpeculationState.Answered;
        if (task.IsCanceled) return SpeculationState.Cancelled;
        if (task.IsFaulted)
        {
            var error = task.Exception?.GetBaseException();
            return error != null && ApiException.From(error).IsCancelled ? SpeculationState.Cancelled : SpeculationState.Errored;
        }
        return SpeculationState.Running;
    }

    /// <summary>The state's name, the same as on macOS.</summary>
    public static string RawValue(SpeculationState state) => state switch
    {
        SpeculationState.Running => "running",
        SpeculationState.Answered => "answered",
        SpeculationState.Errored => "errored",
        _ => "cancelled",
    };
}
