namespace TypelessCore;

/// <summary>
/// What an <c>opentypeless://</c> link asks for: from a launcher, a script, a Stream Deck button, the Run box or a browser.
/// Both apps take the same links (testdata/app-link-cases.json). A link that would open the microphone (<c>start</c>,
/// <c>toggle</c>) only works while the user lets links start dictation, since any web page can offer one.
/// </summary>
public abstract record AppLink
{
    /// <summary>Starts a dictation that runs until it's finished (the hotkey, <c>stop</c>, the capsule's ↑), as a tap of the hotkey does.</summary>
    public sealed record Start : AppLink;
    /// <summary>Starts a dictation between dictations, or finishes the one recording.</summary>
    public sealed record Toggle : AppLink;
    /// <summary>Finishes the dictation that's recording; its text goes in as usual.</summary>
    public sealed record Stop : AppLink;
    /// <summary>Cancels the dictation under way, as Esc does.</summary>
    public sealed record Cancel : AppLink;
    /// <summary>"Paste last dictation" (see <see cref="LastDictation"/>).</summary>
    public sealed record PasteLast : AppLink;
    /// <summary>"Undo last insertion" (see <see cref="InsertionUndo"/>).</summary>
    public sealed record UndoLast : AppLink;
    /// <summary>Cleans up the last dictation's transcript again, or translates it (see <see cref="RedoChoice"/>).</summary>
    public sealed record RedoLast(RedoChoice Choice) : AppLink;
    public sealed record Scratchpad : AppLink;
    public sealed record Settings : AppLink;

    public const string Scheme = "opentypeless";

    /// <summary>Longer than any link anyone writes: a link past this is taken for nothing.</summary>
    public const int MaxLength = 2000;

    /// <summary>
    /// Whether this link opens the microphone, so it waits for the user's "let links start dictation" (a toggle only opens
    /// it between dictations, but the link can't say which it will find).
    /// </summary>
    public bool OpensMicrophone => this is Start or Toggle;

    /// <summary>
    /// Whether this link waits for the user's "let links start dictation": a link that opens the microphone, and one that
    /// pastes, takes back or redoes the last dictation, since any web page can offer a link and paste-last would put the
    /// last dictation into that page. Stop, cancel, the Scratchpad and Settings always work.
    /// </summary>
    public bool NeedsPermission => this is Start or Toggle or PasteLast or UndoLast or RedoLast;

    /// <summary>
    /// The link read from <paramref name="link"/> ("opentypeless://redo-last?cleanup=light"); null for another scheme, an
    /// action this version doesn't know, or a redo that says none of how to clean up, what to translate into and which of the
    /// speaker's modes to run (or says more than one). The action and the names of its parameters are read without regard to case.
    /// </summary>
    public static AppLink? Parse(string? link)
    {
        if (Split(link) is not { } parts) return null;
        var (action, query) = parts;
        switch (action)
        {
            case "start": return new Start();
            case "toggle": return new Toggle();
            case "stop": return new Stop();
            case "cancel": return new Cancel();
            case "paste-last": return new PasteLast();
            case "undo-last": return new UndoLast();
            case "scratchpad": return new Scratchpad();
            case "settings": return new Settings();
            case "redo-last":
                var cleanup = query.GetValueOrDefault("cleanup");
                var translate = query.GetValueOrDefault("translate");
                var mode = query.GetValueOrDefault("mode");
                if (cleanup != null && translate == null && mode == null)
                {
                    return PolishStrengths.From(cleanup.Trim().ToLowerInvariant()) is { } strength
                        ? new RedoLast(new RedoChoice.CleanUp(strength)) : null;
                }
                if (translate != null && cleanup == null && mode == null)
                {
                    return TranslationTarget.From(translate) is { } target ? new RedoLast(new RedoChoice.Translate(target)) : null;
                }
                if (mode != null && cleanup == null && translate == null)
                {
                    // One of the speaker's own modes (WO-136), by its ID or its name (see RedoChoice.CustomModeIn).
                    var key = mode.Trim();
                    return key.Length > 0 ? new RedoLast(new RedoChoice.Mode(key)) : null;
                }
                return null;
            default:
                return null;
        }
    }

    /// <summary>
    /// Where an <c>opentypeless://settings?page=…</c> link opens (WO-100, WO-217): the page's raw value or
    /// <c>modes/&lt;pane&gt;</c>, the names 3.25 and earlier used mapped to today's (<see cref="SettingsPages.Target"/>); null for any other link, a settings link
    /// with no page, or a page this version doesn't know (the window then opens on the page it showed last).
    /// </summary>
    public static string? SettingsPage(string? link) =>
        Split(link) is { Action: "settings" } parts && parts.Query.TryGetValue("page", out var page) ? SettingsPages.Target(page) : null;

    /// <summary>The action (lower case) and the query (names in lower case, values decoded) of an opentypeless: link; null for another scheme or a link that's too long.</summary>
    private static (string Action, Dictionary<string, string> Query)? Split(string? link)
    {
        var text = (link ?? "").Trim();
        const string prefix = Scheme + ":";
        if (text.Length > MaxLength || !text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var rest = text[prefix.Length..];
        var hash = rest.IndexOf('#');
        if (hash >= 0) rest = rest[..hash];
        rest = rest.TrimStart('/');
        var question = rest.IndexOf('?');
        var action = (question >= 0 ? rest[..question] : rest).TrimEnd('/').ToLowerInvariant();
        var query = new Dictionary<string, string>();
        if (question >= 0)
        {
            foreach (var pair in rest[(question + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var equals = pair.IndexOf('=');
                var name = Decode(equals >= 0 ? pair[..equals] : pair).ToLowerInvariant();
                if (name.Length == 0 || query.ContainsKey(name)) continue;
                query[name] = equals >= 0 ? Decode(pair[(equals + 1)..]) : "";
            }
        }
        return (action, query);
    }

    /// <summary>A query value: "+" is a space, then percent escapes are decoded (left as they are when they aren't valid).</summary>
    private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));

    /// <summary>The links, as Settings lists them for copying.</summary>
    public static readonly string[] Examples =
    [
        "opentypeless://start", "opentypeless://toggle", "opentypeless://stop", "opentypeless://cancel",
        "opentypeless://paste-last", "opentypeless://undo-last", "opentypeless://redo-last?cleanup=polished",
        "opentypeless://redo-last?translate=en", "opentypeless://scratchpad", "opentypeless://settings",
    ];
}

/// <summary>
/// How "Redo last dictation" makes the new text from the transcript it kept: cleaned up at another strength (Off is the
/// transcript as it was heard), translated, or run through one of the speaker's own modes.
/// </summary>
public abstract record RedoChoice
{
    public sealed record CleanUp(PolishStrength Strength) : RedoChoice;
    public sealed record Translate(TranslationTarget Target) : RedoChoice;
    /// <summary>
    /// One of the speaker's own modes (WO-136): its <see cref="CustomMode.Id"/> from History's menu, or its ID or name from
    /// a link (<c>redo-last?mode=Email+reply</c>). The record's raw transcript goes through the mode's own request
    /// (<see cref="CustomModePrompt"/>), billed as a clean-up.
    /// </summary>
    public sealed record Mode(string Id) : RedoChoice;

    /// <summary>
    /// The mode a <see cref="Mode"/> choice names among <paramref name="modes"/>: the one with that ID, else the one with
    /// that name (trimmed, whatever the case of its letters), while it's on; null for any other choice, or when no such
    /// mode is on.
    /// </summary>
    public CustomMode? CustomModeIn(IEnumerable<CustomMode> modes)
    {
        if (this is not Mode mode) return null;
        var on = modes.Where(m => m.IsOn).ToList();
        if (on.FirstOrDefault(m => m.Id == mode.Id) is { } byId) return byId;
        var name = CustomModes.TrimmedName(mode.Id).ToLowerInvariant();
        return name.Length == 0 ? null : on.FirstOrDefault(m => CustomModes.TrimmedName(m.Name).ToLowerInvariant() == name);
    }

    /// <summary>Whether it needs the clean-up model (a request, which costs): everything but the plain transcript.</summary>
    public bool UsesCleanUpModel => this is not CleanUp { Strength: PolishStrength.Off };

    /// <summary>The language it translates into; null for a clean-up.</summary>
    public TranslationTarget? TranslatesInto => this is Translate translate ? translate.Target : null;
}

/// <summary>
/// "Undo last insertion": takes back the newest text the app put at a cursor, with the app's own Undo (Ctrl+Z, ⌘Z), which
/// takes a paste back as one step. Only in the window it went into, while it's in front, for five minutes, and only while
/// the text just before the cursor still ends with it, where that text can be read (where it can't, the app's Undo is
/// trusted).
/// </summary>
public static class InsertionUndo
{
    /// <summary>How long an insertion can be taken back.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(300);

    /// <summary>
    /// Text the app put at the cursor: <paramref name="App"/> names where (Windows: the window; macOS: the process ID),
    /// <paramref name="At"/> is when, in seconds of the system's uptime.
    /// </summary>
    public sealed record Insertion(string Text, string App, double At);

    public enum Verdict
    {
        /// <summary>Press the app's Undo.</summary>
        Undo,
        /// <summary>Nothing was put in since the app started, or it was taken back already.</summary>
        Nothing,
        /// <summary>Longer ago than <see cref="Window"/>.</summary>
        Expired,
        /// <summary>Another window is in front.</summary>
        OtherApp,
        /// <summary>The text before the cursor no longer ends with what went in: it was edited, or the cursor moved.</summary>
        Changed,
    }

    /// <summary>The name a verdict goes by in the shared test cases, the same as the macOS app's.</summary>
    public static string RawValue(this Verdict verdict) => verdict switch
    {
        Verdict.Undo => "undo",
        Verdict.Nothing => "nothing",
        Verdict.Expired => "expired",
        Verdict.OtherApp => "otherApp",
        _ => "changed",
    };

    /// <summary>Whether <paramref name="last"/> can be taken back now.</summary>
    /// <param name="textBeforeCursor">
    /// The text just before the cursor in the focused field, at least as long as the insertion, or null where it can't be read.
    /// </param>
    public static Verdict Check(Insertion? last, string? frontApp, double now, string? textBeforeCursor)
    {
        if (last is null) return Verdict.Nothing;
        if (now < last.At || now - last.At > Window.TotalSeconds) return Verdict.Expired;
        if (frontApp != last.App) return Verdict.OtherApp;
        if (textBeforeCursor != null && !EndsWith(textBeforeCursor, last.Text)) return Verdict.Changed;
        return Verdict.Undo;
    }

    /// <summary>
    /// Whether <paramref name="text"/> ends with <paramref name="insertion"/>, with runs of white space (line breaks
    /// included) counted as one space, and any at either end left out: fields turn line breaks into their own, and some
    /// trim or add a space as text goes in. Only the last 2,000 characters are compared.
    /// </summary>
    internal static bool EndsWith(string text, string insertion)
    {
        var want = Collapsed(insertion);
        if (want.Length == 0) return true;
        if (want.Length > 2000) want = want[^2000..];
        return Collapsed(text).EndsWith(want, StringComparison.Ordinal);
    }

    private static string Collapsed(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
