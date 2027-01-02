using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TypelessCore;

public sealed record PolishOptions(
    string Model,
    IReadOnlyList<string>? Vocabulary = null,
    string ExtraInstructions = "",
    /// <summary>OpenRouter model metadata from <c>/models</c>, used to switch reasoning off (or to its minimum).</summary>
    ModelInfo? ModelInfo = null,
    /// <summary>Replaces the built-in system prompt (used by the prompt evaluation tool).</summary>
    string? SystemPromptOverride = null,
    /// <summary>Earlier recognition errors the user fixed by hand, shown to the model as hints.</summary>
    IReadOnlyList<Correction>? Misheard = null,
    /// <summary>
    /// The OpenRouter host (an endpoint tag such as "groq" or "deepinfra/fp8") the user wants this model served by;
    /// null lets OpenRouter pick the fastest.
    /// </summary>
    string? Host = null,
    /// <summary>Translate into this language instead of cleaning up (see <see cref="Prompts.TranslateSystemPrompt"/>).</summary>
    TranslationTarget? Translation = null,
    /// <summary>
    /// Edit this selected text by the transcript, a spoken instruction, instead of cleaning the transcript up (see
    /// <see cref="Prompts.CommandSystemPrompt"/>).
    /// </summary>
    string? Selection = null,
    /// <summary>
    /// The text around the speaker's cursor, sent after the transcript to spell names by (see <see cref="CursorContext"/>);
    /// null for none. A clean-up's only: a translation or an edit goes without it.
    /// </summary>
    string? Context = null,
    /// <summary>Called as a request that carries <c>Context</c> goes out (each attempt), so History can say it was sent.</summary>
    Action? OnContextSent = null,
    /// <summary>
    /// The transcripts' line breaks were dictated (see <see cref="SpokenLayout"/>): the prompt then asks to keep them, for a
    /// transcript (or part of one) that has any.
    /// </summary>
    bool DictatedLineBreaks = false,
    /// <summary>How much structure the text gets where it goes (see <see cref="TextLayout"/>); a clean-up's or a translation's.</summary>
    TextLayout Layout = TextLayout.Natural,
    /// <summary>
    /// The speech-to-text language ("" auto-detects): a clean-up in a language with examples of its own gets them (see
    /// <see cref="ExampleLanguage.Resolve"/>).
    /// </summary>
    string SpokenLanguage = "",
    /// <summary>
    /// For one part of a long transcript, the ends of the parts around it, as spoken, sent as reference (see
    /// <see cref="SegmentedPolish"/>); a clean-up's only.
    /// </summary>
    SurroundingParts? Surrounding = null,
    /// <summary>
    /// Lay the transcript, a cleaned-up text, out again by <see cref="Layout"/> instead of cleaning it up (see
    /// <see cref="Prompts.RelayoutSystemPrompt"/>): only its line breaks and list markers change.
    /// </summary>
    bool Relayout = false,
    /// <summary>
    /// How heavily a clean-up cleans up (see <see cref="PolishStrength"/>): its prompt's section, its reminder and the guards
    /// its answer gets. A clean-up's only; never <c>Off</c>, which sends no request.
    /// </summary>
    PolishStrength Strength = PolishStrength.Standard,
    /// <summary>
    /// Answer the transcript, a question asked by voice, instead of cleaning it up (see <see cref="Prompts.AskSystemPrompt"/>);
    /// about <see cref="Selection"/> when there is one, which an edit would rewrite instead.
    /// </summary>
    bool Ask = false,
    /// <summary>
    /// A follow-up's earlier questions and their answers, oldest first (see <see cref="AskCommand.EarlierTurns"/>), sent
    /// before the question as the conversation so far; a question's only.
    /// </summary>
    IReadOnlyList<AskTurn>? Earlier = null,
    /// <summary>
    /// A custom mode's instruction (WO-124, see <see cref="CustomModes"/>): the transcript is rewritten as the speaker's own
    /// text asks, through <see cref="CustomModePrompt"/>, instead of being cleaned up, answered, used as an edit or
    /// translated. Checked first.
    /// </summary>
    string? CustomInstruction = null,
    /// <summary>
    /// With <see cref="CustomInstruction"/>, the preferences of the app it's spoken in (WO-141: its profile's,
    /// <see cref="DictationSettings.AppPreferences"/>), sent in the mode's prompt as data after the instruction; null or ""
    /// sends none. Never logged.
    /// </summary>
    string? CustomAppPreferences = null,
    /// <summary>
    /// With <see cref="CustomInstruction"/>, the text the mode takes as context (WO-152: the selection or the clipboard,
    /// <see cref="CustomMode.Context"/>), sent in the mode's prompt as data after the app's preferences; null or "" sends
    /// none. Never logged.
    /// </summary>
    string? CustomContext = null,
    /// <summary>
    /// With <see cref="CustomInstruction"/>, <c>Model</c> is the mode's own, which the speaker chose, and not the clean-up's
    /// (WO-165): the backup then waits for it to fail instead of racing it (see <see cref="CustomModes.Run"/>).
    /// </summary>
    bool CustomOwnModel = false,
    /// <summary>
    /// Who is speaking (WO-186, Style's About me), sent as data in the system message of a custom mode's request
    /// (<see cref="CustomInstruction"/>) or a question's (<see cref="Ask"/>); nothing else sends it. Never logged.
    /// </summary>
    AboutMe? AboutMe = null,
    /// <summary>
    /// With <see cref="CustomInstruction"/>, the mode's examples (WO-195, <see cref="CustomMode.Examples"/>), sent in the
    /// mode's prompt as data right after the instruction; null or none sends nothing. Never logged.
    /// </summary>
    ExampleList? CustomExamples = null);

public static class ReasoningConfig
{
    internal static readonly string[] EffortOrder = ["none", "minimal", "low", "medium", "high", "xhigh"];

    /// <summary>Reasoning adds seconds of latency and nothing to text clean-up, so turn it off or to the minimum.</summary>
    public static JsonObject? Body(ModelInfo? info)
    {
        if (info is null) return new JsonObject { ["exclude"] = true };
        if (!info.SupportedParameters.Contains("reasoning")) return null;
        if (info.ReasoningMandatory)
        {
            static int Rank(string effort) { var i = Array.IndexOf(EffortOrder, effort); return i < 0 ? 99 : i; }
            string? lowest = null;
            foreach (var effort in info.Efforts)
            {
                if (lowest is null || Rank(effort) < Rank(lowest)) lowest = effort;
            }
            if (lowest != null) return new JsonObject { ["effort"] = lowest, ["exclude"] = true };
            return new JsonObject { ["exclude"] = true };
        }
        if (info.Efforts.Contains("none")) return new JsonObject { ["effort"] = "none", ["exclude"] = true };
        return new JsonObject { ["enabled"] = false, ["exclude"] = true };
    }

    /// <summary>
    /// The fields that switch reasoning off, or to its minimum, on a provider asked directly, by that provider's own
    /// documented parameter. A model that turns the field down (one that always reasons, say) answers 400 naming it, and
    /// the clean-up is sent again without it (see <see cref="ApiClient.Polish"/>). Empty where nothing is known to work.
    /// </summary>
    public static JsonObject Direct(ProviderId provider, string model)
    {
        model = model.Trim().ToLowerInvariant();
        static JsonObject Effort(string effort) => new() { ["reasoning_effort"] = effort };
        static JsonObject NoThinking() => new() { ["thinking"] = new JsonObject { ["type"] = "disabled" } };
        switch (provider)
        {
            case ProviderId.OpenAI:
                // GPT-5.6 thinks ("medium") unless told not to. Models that don't think turn the field down.
                return model.StartsWith("gpt-5.6", StringComparison.Ordinal) ? Effort("none") : new JsonObject();
            case ProviderId.Groq:
                // GPT-OSS always thinks: "low" is its least.
                return model.StartsWith("openai/gpt-oss", StringComparison.Ordinal) ? Effort("low") : new JsonObject();
            case ProviderId.Gemini:
                // Gemini 3 can't stop thinking: the lowest level each takes ("minimal" only on Flash-Lite; 2.5 Flash stops).
                if (model.StartsWith("gemini-2.5-flash", StringComparison.Ordinal)) return Effort("none");
                return Effort(model.Contains("flash-lite", StringComparison.Ordinal) ? "minimal" : "low");
            case ProviderId.DeepSeek or ProviderId.Anthropic or ProviderId.Volcengine:
                // DeepSeek's models, Claude 5 and Doubao Seed think unless told not to.
                return NoThinking();
            case ProviderId.Zhipu:
                // GLM 5.3 can't stop thinking, and turns the field down.
                return model.StartsWith("glm-5.3", StringComparison.Ordinal) ? new JsonObject() : NoThinking();
            case ProviderId.Mistral:
                // Mistral Small and Medium take "none"; Large 4 doesn't.
                return model.Contains("small", StringComparison.Ordinal) || model.Contains("medium", StringComparison.Ordinal)
                    ? Effort("none") : new JsonObject();
            case ProviderId.XAI:
                return model.StartsWith("grok-", StringComparison.Ordinal) && !model.Contains("non-reasoning", StringComparison.Ordinal)
                       && !model.Contains("multi-agent", StringComparison.Ordinal)
                    ? Effort("low") : new JsonObject();
            case ProviderId.DashScope:
                return new JsonObject { ["enable_thinking"] = false };
            case ProviderId.Moonshot:
                // Kimi K3 always thinks ("low" is its least); K2.6 can stop; the K2.7 coding models can't.
                if (model.StartsWith("kimi-k3", StringComparison.Ordinal)) return Effort("low");
                return model.StartsWith("kimi-k2", StringComparison.Ordinal) && !model.Contains("code", StringComparison.Ordinal)
                    ? NoThinking() : new JsonObject();
            case ProviderId.Ollama:
                return Effort("none");
            default:
                return new JsonObject();
        }
    }
}

public abstract record SseEvent
{
    public sealed record Content(string Text) : SseEvent;
    public sealed record Finished(string? Reason) : SseEvent;
    public sealed record Done : SseEvent;
    /// <summary>An error object in the stream, with the HTTP status its <c>code</c> gives, if any.</summary>
    public sealed record Error(string Message, int? Status = null) : SseEvent;
    /// <summary>The token counts (and on OpenRouter the cost), sent in the last chunk.</summary>
    public sealed record Usage(RequestUsage Value) : SseEvent;
}

/// <summary>Parses an OpenAI-style SSE stream for chat completions.</summary>
public sealed class SseParser
{
    public List<SseEvent> Parse(string rawLine)
    {
        var events = new List<SseEvent>();
        var line = rawLine.Trim(' ', '\t');
        // Empty lines separate events; ":" lines are keep-alive comments (": OPENROUTER PROCESSING").
        if (!line.StartsWith("data:", StringComparison.Ordinal)) return events;
        var payload = line[5..].Trim(' ', '\t');
        if (payload == "[DONE]")
        {
            events.Add(new SseEvent.Done());
            return events;
        }
        JsonObject? obj;
        try { obj = JsonNode.Parse(payload) as JsonObject; } catch (JsonException) { return events; }
        if (obj is null) return events;
        if (ApiClient.CarriesError(obj))
        {
            var bytes = Encoding.UTF8.GetBytes(payload);
            events.Add(new SseEvent.Error(ApiClient.ErrorMessage(bytes), ApiClient.ErrorStatus(bytes)));
            return events;
        }
        if (RequestUsage.Parse(obj["usage"]) is { } usage) events.Add(new SseEvent.Usage(usage));
        if (obj["choices"] is JsonArray { Count: > 0 } choices && choices[0] is JsonObject choice)
        {
            if (choice["delta"] is JsonObject delta && ApiClient.TryString(delta["content"], out var content) && content.Length > 0)
            {
                events.Add(new SseEvent.Content(content));
            }
            if (ApiClient.TryString(choice["finish_reason"], out var reason))
            {
                events.Add(reason == "error" ? new SseEvent.Error("provider returned finish_reason=error") : new SseEvent.Finished(reason));
            }
        }
        return events;
    }
}

/// <param name="Usage">What the request used: as reported, or estimated from the text when the server said nothing.</param>
/// <param name="BrokeOff">The stream ended without saying it had finished (see <see cref="ApiClient.IsTruncated"/>).</param>
public sealed record PolishResult(string Text, bool Truncated, RequestUsage? Usage = null, bool BrokeOff = false);

public sealed partial class ApiClient
{
    /// <summary>
    /// Clean-up output is short, so the wait is mostly time to first token: prefer the lowest-latency
    /// provider, but push ones that stream slowly (under 50 tokens/s at the median) to the back.
    /// </summary>
    internal static JsonObject PolishRouting() => new()
    {
        ["sort"] = "latency",
        ["preferred_min_throughput"] = new JsonObject { ["p50"] = 50 },
        ["allow_fallbacks"] = true,
    };

    /// <summary>
    /// <see cref="PolishRouting()"/>, with the user's chosen host tried first. Should that host be down or busy,
    /// OpenRouter still falls back to the others, fastest first, so a dictation never fails over the choice.
    /// </summary>
    internal static JsonObject PolishRouting(string? host)
    {
        var routing = PolishRouting();
        if (!string.IsNullOrWhiteSpace(host)) routing["order"] = new JsonArray(host.Trim());
        return routing;
    }

    /// <summary>
    /// The system prompt and the user message a clean-up (or translation) of <paramref name="transcript"/> sends, or an edit
    /// of the options' selection by it.
    /// </summary>
    internal static string[] PolishMessages(string transcript, PolishOptions options)
    {
        // A custom mode's (WO-124): its own prompt, the instruction in it as data; Prompts isn't asked.
        if (options.CustomInstruction is { } instruction)
        {
            return
            [
                CustomModePrompt.SystemPrompt(instruction, options.Vocabulary ?? [], options.Misheard, options.CustomAppPreferences,
                                              options.CustomContext, options.AboutMe, options.CustomExamples),
                CustomModePrompt.UserMessage(transcript),
            ];
        }
        if (options.Relayout)
        {
            return [Prompts.RelayoutSystemPrompt(options.Layout), Prompts.RelayoutUserMessage(transcript)];
        }
        if (options.Ask)
        {
            return
            [
                options.SystemPromptOverride ?? AskCommand.SystemPrompt(options.Vocabulary ?? [], options.ExtraInstructions, options.Misheard, options.AboutMe),
                AskCommand.UserMessage(transcript, options.Selection, options.AboutMe),
            ];
        }
        if (options.Selection is { } selection)
        {
            return
            [
                options.SystemPromptOverride ?? Prompts.CommandSystemPrompt(options.Vocabulary ?? [], options.ExtraInstructions, options.Misheard),
                Prompts.CommandUserMessage(selection, transcript),
            ];
        }
        if (options.Translation is { } target)
        {
            return
            [
                options.SystemPromptOverride ?? Prompts.TranslateSystemPrompt(target, options.Vocabulary ?? [], options.ExtraInstructions, options.Misheard,
                                                                              options.Layout),
                Prompts.TranslateUserMessage(transcript, target),
            ];
        }
        return
        [
            options.SystemPromptOverride ?? Prompts.PolishSystemPrompt(options.Vocabulary ?? [], options.ExtraInstructions, options.Misheard,
                                                                       options.DictatedLineBreaks && transcript.Contains('\n'), options.Layout,
                                                                       ExampleLanguage.Resolve(options.SpokenLanguage, transcript), options.Strength),
            Prompts.PolishUserMessage(transcript, options.Context, options.Surrounding, options.Strength),
        ];
    }

    /// <summary>
    /// Builds the chat request body. Optional tuning parameters are only sent where they're known to
    /// be accepted: OpenRouter normalises them for every model, while e.g. OpenAI's reasoning models
    /// reject <c>temperature</c>.
    /// </summary>
    internal JsonObject PolishBody(string transcript, PolishOptions options, bool includeOptional)
    {
        var messages = PolishMessages(transcript, options);
        var body = new JsonObject
        {
            ["model"] = Endpoint.ChatModel(options.Model),
            ["stream"] = true,
            ["messages"] = new JsonArray(
                [new JsonObject { ["role"] = "system", ["content"] = messages[0] },
                 .. EarlierMessages(options),
                 new JsonObject { ["role"] = "user", ["content"] = messages[1] }]),
        };
        var provider = Endpoint.Id;
        // Anthropic's API needs a limit on every request, the bare one included.
        if (provider.ChatNeedsMaxTokens()) body["max_tokens"] = MaxTokens(transcript, options);
        if (!includeOptional) return body;
        if (IsOpenRouter)
        {
            body["max_tokens"] = MaxTokens(transcript, options);
            body["provider"] = PolishRouting(options.Host);
            if (ReasoningConfig.Body(options.ModelInfo) is { } reasoning) body["reasoning"] = reasoning;
            if (options.ModelInfo?.SupportedParameters.Contains("temperature") ?? true) body["temperature"] = 0.2;
        }
        else
        {
            if (provider.ChatSendsTemperature()) body["temperature"] = 0.2;
            foreach (var (key, value) in ReasoningConfig.Direct(provider, options.Model).ToList()) body[key] = value?.DeepClone();
        }
        if (provider.ChatSendsStreamOptions())
        {
            // OpenAI-compatible servers only report token counts on a stream when asked (OpenRouter always does).
            body["stream_options"] = new JsonObject { ["include_usage"] = true };
        }
        return body;
    }

    /// <summary>
    /// Room for the answer: three tokens a character of what is to be rewritten (the transcript, or an edit's selection,
    /// which can be long and come back longer still: "translate this into Japanese"), within what models can write.
    /// </summary>
    /// <summary>
    /// A follow-up's conversation so far, as the turns before its question: each earlier question as the user's (in its
    /// block, without the reminder the question itself gets) and its answer as the assistant's. None for anything else.
    /// As macOS.
    /// </summary>
    internal static IEnumerable<JsonNode> EarlierMessages(PolishOptions options) =>
        !options.Ask ? [] : AskCommand.EarlierTurns(options.Earlier ?? []).SelectMany(turn => new JsonNode[]
        {
            new JsonObject { ["role"] = "user", ["content"] = Prompts.AskEarlierQuestion(turn.Question) },
            new JsonObject { ["role"] = "assistant", ["content"] = turn.Answer },
        });

    internal static int MaxTokens(string transcript, PolishOptions options)
    {
        if (options.CustomInstruction != null) return CustomModePrompt.MaxTokens(transcript);
        // An answer is short unless asked for more ("write an email"), but never in proportion to the question.
        if (options.Ask) return AskCommand.MaxTokens;
        if (options.Selection is not { } selection) return Math.Max(1024, TextMetrics.CharacterCount(transcript) * 3);
        return Math.Min(16_384, Math.Max(1024, (TextMetrics.CharacterCount(selection) + TextMetrics.CharacterCount(transcript)) * 3));
    }

    /// <summary>
    /// How long a clean-up may take in all: long enough for a slow provider to stream the whole answer out, and short
    /// enough that a stuck one gives the dictation back (as spoken) within a minute or two rather than four.
    /// </summary>
    public static double PolishTimeout(string transcript) => Math.Min(120, 20 + TextMetrics.CharacterCount(transcript) * 0.05);

    /// <summary>
    /// Clean-up models start answering within a second or two. OpenRouter sends keep-alive comments while a model is
    /// queued or slow to start, which keep the idle timeout from ever firing, so the first word has a deadline of its own.
    /// </summary>
    public const double PolishFirstTokenTimeout = 10;

    /// <summary>
    /// Streams a clean-up completion. Liveness is judged by an *idle* timeout (no bytes for
    /// <paramref name="idleTimeout"/> seconds) rather than a short total timeout, so long dictations that take a while
    /// to stream out are never killed mid-way. <paramref name="totalTimeout"/> (by default <see cref="PolishTimeout"/>) is
    /// only a runaway guard; the first content must arrive within <paramref name="firstTokenTimeout"/>. All three end in
    /// a <see cref="ApiErrorKind.Timeout"/>.
    /// </summary>
    public async Task<PolishResult> Polish(string transcript, PolishOptions options, double idleTimeout = 25, double? totalTimeout = null,
                                           Action<string>? onPartial = null, CancellationToken cancellationToken = default,
                                           double firstTokenTimeout = PolishFirstTokenTimeout) =>
        await OrSuccessor(options.Model, model => PolishAsked(transcript, options with { Model = model }, idleTimeout, totalTimeout,
                                                              onPartial, cancellationToken, firstTokenTimeout)).ConfigureAwait(false);

    /// <summary>
    /// Asks with <paramref name="model"/>, and with the one that took its place (<see cref="ProviderIdExtensions.Successor"/>)
    /// once the provider says it has no such model; from then on, until the app quits, with that one at once.
    /// </summary>
    internal async Task<T> OrSuccessor<T>(string model, Func<string, Task<T>> ask)
    {
        if (Endpoint.Id.Successor(model) is not { } next) return await ask(model).ConfigureAwait(false);
        var key = BareKey(model);
        if (Gone.ContainsKey(key)) return await ask(next).ConfigureAwait(false);
        try
        {
            return await ask(model).ConfigureAwait(false);
        }
        catch (ApiException error) when (error.IsModelMissing)
        {
            var result = await ask(next).ConfigureAwait(false);
            Gone.TryAdd(key, 0);
            return result;
        }
    }

    /// <summary>Endpoints and models the provider had no more, whose successor answered (see <see cref="OrSuccessor{T}"/>).</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> Gone = new();

    private async Task<PolishResult> PolishAsked(string transcript, PolishOptions options, double idleTimeout, double? totalTimeout,
                                                 Action<string>? onPartial, CancellationToken cancellationToken, double firstTokenTimeout)
    {
        // An edit streams out its selection rewritten, so that is what takes time.
        // Nothing at all may come before the first word (a provider that sends no keep-alive comments), so the idle timeout
        // never cuts a first-token deadline longer than the clean-up's short (WO-165): a mode's can be longer than it.
        var idle = firstTokenTimeout > PolishFirstTokenTimeout ? Math.Max(idleTimeout, firstTokenTimeout) : idleTimeout;
        var limits = new StreamLimits(idle, totalTimeout ?? PolishTimeout((options.Selection ?? "") + transcript), firstTokenTimeout);
        var key = BareKey(options.Model);
        var first = await PolishOnce(transcript, options, key, limits, onPartial, cancellationToken).ConfigureAwait(false);
        if (!first.BrokeOff)
        {
            EndsUnsaid.TryRemove(key, out _);
            return first;
        }
        // The connection broke off cleanly, as a proxy's does: asked once more, since the transcript would go in as spoken
        // otherwise. A server whose streams never say they have finished looks the same: after two in a row its model isn't
        // asked twice again, until one does.
        if (EndsUnsaid.ContainsKey(key) || cancellationToken.IsCancellationRequested) return first;
        try
        {
            var second = await PolishOnce(transcript, options, key, limits, onPartial, cancellationToken).ConfigureAwait(false);
            if (second.BrokeOff) EndsUnsaid.TryAdd(key, 0);
            return second;
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && !ApiException.From(error).IsCancelled)
        {
            return first;
        }
    }

    /// <summary>One clean-up, sent again without its optional parameters when the server turns one of them down.</summary>
    private async Task<PolishResult> PolishOnce(string transcript, PolishOptions options, string key, StreamLimits limits,
                                                Action<string>? onPartial, CancellationToken cancellationToken)
    {
        if (BareOnly.ContainsKey(key))
            return await StreamPolish(transcript, options, false, limits, onPartial, cancellationToken).ConfigureAwait(false);
        try
        {
            return await StreamPolish(transcript, options, true, limits, onPartial, cancellationToken).ConfigureAwait(false);
        }
        // A model's name may hold such a word ("…-thinking").
        catch (ApiException error) when (error.Kind == ApiErrorKind.Http && error.Status is 400 or 422 && !error.IsModelMissing
                                         && NamesOptionalParameter(error.Detail))
        {
            var result = await StreamPolish(transcript, options, false, limits, onPartial, cancellationToken).ConfigureAwait(false);
            // Only now is it known that the parameter was the trouble.
            BareOnly.TryAdd(key, 0);
            return result;
        }
    }

    /// <summary>
    /// Whether a 400's message (with the upstream provider's own, see <see cref="ErrorMessage"/>) is about a parameter only
    /// the full request carries. By the parameter's name alone: "unknown" and "unsupported" are said of a model or a
    /// language too, and OpenRouter starts whatever its hosts turn down with "Provider returned error". The cases are in
    /// <c>testdata/network-cases.json</c>, read by both test suites.
    /// </summary>
    internal static bool NamesOptionalParameter(string message)
    {
        var lower = message.ToLowerInvariant();
        if (new[] { "temperature", "max_tokens", "reasoning", "thinking", "stream_options", "include_usage" }.Any(lower.Contains)) return true;
        // An everyday word in these messages, and a key in the JSON some of them quote: only where it's named as a field.
        return Regex.IsMatch(lower, @"(parameter|argument|field|key|property|input)s?:? [""'`]?provider\b|[""'`]provider[""'`](?!\s*:)|\bbody\.provider\b",
                             RegexOptions.CultureInvariant);
    }

    /// <summary>
    /// Endpoints and models that turned an optional parameter down (a reasoning switch the model doesn't take, say): their
    /// later clean-ups go out bare at once, instead of each one paying for the refusal first. Kept until the app quits.
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> BareOnly = new();

    /// <summary>Endpoints and models whose last two streams in a row ended without saying they had finished (see <see cref="Polish"/>).</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> EndsUnsaid = new();

    private string BareKey(string model) => Endpoint.BaseUrl.AbsoluteUri.TrimEnd('/') + "\n" + model;

    private sealed record StreamLimits(double Idle, double Total, double FirstToken);

    private async Task<PolishResult> StreamPolish(string transcript, PolishOptions options, bool includeOptional, StreamLimits limits,
                                                  Action<string>? onPartial, CancellationToken cancellationToken)
    {
        var body = PolishBody(transcript, options, includeOptional);
        var request = Request("chat/completions", JsonContent(body));
        request.Headers.TryAddWithoutValidation("Accept", "text/event-stream");
        // Told as the request goes out (not when it's built, nor for one cancelled first), so History says so only when the
        // text around the cursor really went to the provider.
        var sentContext = !options.Relayout && options.Translation is null && options.Selection is null && !options.Ask
                          && Prompts.ContextBlock(options.Context) != null;
        if (sentContext && !cancellationToken.IsCancellationRequested) options.OnContextSent?.Invoke();

        // One line in the log per request (NetLog): a translation or an edit is a chat request too.
        var kind = options.Ask ? "ask" : options.Selection is not null ? "edit" : options.Translation is not null ? "translate" : "chat";
        return await NetLog.Timed(kind, Endpoint.Id.RawValue(), options.Model, () => Timeouts.WithTimeout(limits.Total, async ct =>
        {
            using var firstToken = CancellationTokenSource.CreateLinkedTokenSource(ct);
            firstToken.CancelAfter(TimeSpan.FromSeconds(limits.FirstToken));
            try
            {
                using (request)
                using (var idle = new IdleTimer(limits.Idle, firstToken.Token))
                {
                    using var response = await idle.Run(t => _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, t)).ConfigureAwait(false);
                    await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    if (!IsSuccess(response.StatusCode))
                    {
                        var buffer = new byte[4096];
                        var read = 0;
                        while (read < buffer.Length)
                        {
                            var n = await idle.Run(t => stream.ReadAsync(buffer.AsMemory(read), t).AsTask()).ConfigureAwait(false);
                            if (n == 0) break;
                            read += n;
                        }
                        throw Failure(response.StatusCode, buffer.AsSpan(0, read), RetryAfterHeader.Seconds(response));
                    }
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    var parser = new SseParser();
                    var text = new StringBuilder();
                    string? finishReason = null;
                    var receivedDone = false;
                    RequestUsage? usage = null;
                    while (await idle.Run(t => reader.ReadLineAsync(t).AsTask()).ConfigureAwait(false) is { } line)
                    {
                        foreach (var e in parser.Parse(line))
                        {
                            switch (e)
                            {
                                case SseEvent.Content c:
                                    // The answer has started: from here on only the idle and total timeouts apply.
                                    if (text.Length == 0) firstToken.CancelAfter(System.Threading.Timeout.InfiniteTimeSpan);
                                    text.Append(c.Text);
                                    onPartial?.Invoke(text.ToString());
                                    break;
                                case SseEvent.Finished f:
                                    finishReason = f.Reason;
                                    break;
                                case SseEvent.Done:
                                    receivedDone = true;
                                    break;
                                case SseEvent.Usage u:
                                    usage = u.Value;
                                    break;
                                case SseEvent.Error err:
                                    // The error's own code (401, 402, 429…) decides whether asking again can help; without one
                                    // it's the upstream provider failing.
                                    throw ApiException.Http(err.Status ?? 502, err.Message);
                            }
                            if (receivedDone) break;
                        }
                        if (receivedDone) break;
                    }
                    // An edit's answer is cleaned up as an edit's, and a question's as an answer. A custom mode's comes as it is:
                    // ModeAnswerCheck takes off what isn't part of it, by its instruction (WO-205).
                    var cleaned = options.CustomInstruction != null
                        ? text.ToString().Trim()
                        : options.Ask
                        ? Prompts.SanitizeAskOutput(text.ToString(), options.Selection)
                        : options.Selection is { } selection
                        ? Prompts.SanitizeCommandOutput(text.ToString(), selection, transcript)
                        : Prompts.SanitizePolishOutput(text.ToString(), options.Relayout ? Prompts.RelayoutReminder : Prompts.Reminder(options.Translation, options.Strength),
                                                       sentContext);
                    // What a model puts round a clean-up comes off, when it wasn't said (WO-213). The partial answers keep it: nothing
                    // shows them, they only move the bar.
                    if (options is { CustomInstruction: null, Ask: false, Selection: null, Translation: null, Relayout: false })
                    {
                        cleaned = CleanupAnswer.Tidied(cleaned, transcript);
                    }
                    if (cleaned.Length == 0) throw ApiException.BadResponse(L("模型返回了空内容", "the model returned nothing"));
                    if (usage is null || (usage.InputTokens == null && usage.OutputTokens == null && usage.Cost == null))
                    {
                        usage = EstimatedUsage(body, text.ToString());
                    }
                    return new PolishResult(cleaned, IsTruncated(finishReason, receivedDone), usage,
                                            BrokeOff: finishReason is null && !receivedDone);
                }
            }
            catch (Exception error) when ((error is OperationCanceledException or IOException)
                                          && firstToken.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                // Nothing but keep-alive comments until the first-token deadline.
                throw ApiException.TimedOut(limits.FirstToken);
            }
        }, cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>
    /// An answer stopped by the output limit or a content filter is incomplete, and so is a stream that ended without
    /// saying it had finished (neither a finish reason nor <c>[DONE]</c>): the connection broke off. Inserting it as the
    /// clean-up would silently lose the rest of the dictation.
    /// </summary>
    internal static bool IsTruncated(string? finishReason, bool receivedDone) => finishReason switch
    {
        "length" or "content_filter" => true,
        null => !receivedDone,
        _ => false,
    };
}

public sealed partial class ApiClient
{
    /// <summary>Token counts guessed from the messages sent and the text received, for servers that report none.</summary>
    internal static RequestUsage EstimatedUsage(JsonObject body, string output)
    {
        var input = 0;
        foreach (var message in body["messages"] as JsonArray ?? [])
        {
            if (TryString(message?["content"], out var content)) input += TokenEstimate.Count(content) + 4;
        }
        return new RequestUsage(input, TokenEstimate.Count(output), Estimated: true);
    }

    /// <summary>Token counts guessed for a clean-up of <paramref name="transcript"/> that had sent <paramref name="output"/>.</summary>
    internal static RequestUsage EstimatedPolishUsage(string transcript, PolishOptions options, string output) =>
        new(PolishMessages(transcript, options).Sum(m => TokenEstimate.Count(m) + 4), TokenEstimate.Count(output), Estimated: true);
}

/// <summary>
/// An inactivity timeout: each awaited step must make progress within <c>seconds</c>, like URLSession's
/// <c>timeoutInterval</c>. A stall surfaces as a timeout (<see cref="ApiErrorKind.Timeout"/>), which the clean-up doesn't retry.
/// A connection that couldn't be made in time isn't one (see <see cref="ApiException.From"/>).
/// </summary>
internal sealed class IdleTimer : IDisposable
{
    private readonly double _seconds;
    private readonly CancellationToken _outer;
    private readonly CancellationTokenSource _cts;

    public IdleTimer(double seconds, CancellationToken outer)
    {
        _seconds = seconds;
        _outer = outer;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
    }

    public async Task<T> Run<T>(Func<CancellationToken, Task<T>> step)
    {
        _cts.CancelAfter(TimeSpan.FromSeconds(_seconds));
        try
        {
            return await step(_cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException stopped) when (!_outer.IsCancellationRequested && stopped.InnerException is not TimeoutException)
        {
            throw ApiException.TimedOut(_seconds);
        }
        catch (IOException) when (_cts.IsCancellationRequested && !_outer.IsCancellationRequested)
        {
            throw ApiException.TimedOut(_seconds);
        }
    }

    public void Dispose() => _cts.Dispose();
}
