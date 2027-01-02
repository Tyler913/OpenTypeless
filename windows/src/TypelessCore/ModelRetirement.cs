using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TypelessCore;

/// <summary>
/// Models their maker shuts down: what OpenRouter's model list says about when (<c>expiration_date</c>), and how a provider
/// that no longer has one answers. The cases are in testdata/model-retirement-cases.json, read by both test suites.
/// </summary>
public static class ModelRetirement
{
    /// <summary>A model in use is named this many days before it goes: time to choose another, and to measure a new default.</summary>
    public const int NoticeDays = 60;

    /// <summary>A model in use that goes soon, or is past its day.</summary>
    /// <param name="Model">Its ID.</param>
    /// <param name="Day">"2027-05-07"</param>
    public sealed record Notice(string Model, string Day)
    {
        /// <summary>How the log and the diagnostics name it.</summary>
        public string Text => Model + " (" + Day + ")";
    }

    /// <summary>
    /// The day each model goes, from a <c>/models</c> response: only those that have one. The list gives a day
    /// ("2027-05-07"); a time after it is left out.
    /// </summary>
    public static Dictionary<string, string> Expirations(ReadOnlySpan<byte> json)
    {
        var days = new Dictionary<string, string>();
        JsonArray? list;
        try
        {
            list = (JsonNode.Parse(json.ToArray()) as JsonObject)?["data"] as JsonArray;
        }
        catch (JsonException)
        {
            return days;
        }
        if (list is null) return days;
        foreach (var node in list)
        {
            if (node is not JsonObject model || !ApiClient.TryString(model["id"], out var id)
                || !ApiClient.TryString(model["expiration_date"], out var date)
                || UsageLedger.ParseKey(date.Length > 10 ? date[..10] : date) is not { } day) continue;
            days[id] = UsageLedger.Key(day);
        }
        return days;
    }

    /// <summary>
    /// Which of the OpenRouter models in <paramref name="models"/> go within <see cref="NoticeDays"/> of
    /// <paramref name="today"/> ("2027-03-08"), each once, in order.
    /// </summary>
    public static List<Notice> Notices(IEnumerable<string> models, IReadOnlyDictionary<string, string> expirations, string today)
    {
        var notices = new List<Notice>();
        if (UsageLedger.ParseKey(today) is not { } now) return notices;
        var seen = new HashSet<string>();
        foreach (var name in models)
        {
            var model = name.Trim();
            if (!expirations.TryGetValue(model, out var date) || UsageLedger.ParseKey(date) is not { } day
                || day > now.AddDays(NoticeDays) || !seen.Add(model)) continue;
            notices.Add(new Notice(model, UsageLedger.Key(day)));
        }
        return notices;
    }

    /// <summary>
    /// Whether a refusal says the provider has no such model (any more, or under that name). Providers say it as a 404 or a
    /// 400. A 404 may be about something else: a wrong address ("404 page not found"), or a model that's there but not for
    /// this account's settings or this request ("No endpoints found matching your data policy"); it keeps its own words.
    /// </summary>
    public static bool IsMissing(int status, string message)
    {
        var text = message.ToLowerInvariant();
        switch (status)
        {
            case 404:
                if (OtherReasons.Any(reason => text.Contains(reason, StringComparison.Ordinal))) return false;
                return text.Contains("model", StringComparison.Ordinal) || text.Contains("模型", StringComparison.Ordinal)
                       || text.Contains("no endpoints found for ", StringComparison.Ordinal);
            case 400:
                return Missing.IsMatch(text);
            default:
                return false;
        }
    }

    private static readonly string[] OtherReasons = ["data policy", "guardrail", "allowed providers", "no models loaded"];

    /// <summary>
    /// A 400 is usually about something else in the request, so it has to say it of the model, within one sentence (a full
    /// stop inside a name, "gemini-3.1", doesn't end one).
    /// </summary>
    private static readonly Regex Missing = new(
        @"\bnot a valid model\b|\binvalid model(?: id| name)?\s*(?:$|[:,.'""`(=])|\b(?:no such|unknown) model\b(?!/)|"
        + @"\bmodel_(?:not_found|decommissioned)\b|"
        + @"\bmodel\b(?:[^.\n]|\.(?!\s|$)){0,160}?\b(?:not found|not exist|no longer (?:available|supported|exists)|"
        + @"been (?:decommissioned|deprecated|retired|removed|discontinued|shut down))\b|"
        + @"模型[^。\n]{0,160}?(?:不存在|已下线)",
        RegexOptions.CultureInvariant);
}
